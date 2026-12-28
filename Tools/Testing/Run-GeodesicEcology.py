"""Run independent SimulaVit ecology Players with Windows process accounting."""
import argparse
import contextlib
import csv
import ctypes as c
from ctypes import wintypes as w
import hashlib
import json
import math
import msvcrt
import os
from pathlib import Path
import re
import signal
import statistics
import subprocess
import time
from uuid import uuid4

KERNEL = c.WinDLL("kernel32", use_last_error=True)
PSAPI = c.WinDLL("psapi", use_last_error=True)
MAX_REQUEST_SECONDS = 86400
POLL_SECONDS = 0.25
GRACE_SECONDS = 8
MIB = 1024**2
TIMINGS = {"runtimeWallSeconds", "schedulerWallSeconds", "telemetryWallSeconds", "simulatedSecondsPerWallSecond"}


class MemoryCounters(c.Structure):
    _fields_ = [
        ("cb", w.DWORD), ("PageFaultCount", w.DWORD), ("PeakWorkingSetSize", c.c_size_t),
        ("WorkingSetSize", c.c_size_t), ("QuotaPeakPagedPoolUsage", c.c_size_t),
        ("QuotaPagedPoolUsage", c.c_size_t), ("QuotaPeakNonPagedPoolUsage", c.c_size_t),
        ("QuotaNonPagedPoolUsage", c.c_size_t), ("PagefileUsage", c.c_size_t),
        ("PeakPagefileUsage", c.c_size_t),
    ]


class SystemMemory(c.Structure):
    _fields_ = [("length", w.DWORD), ("load", w.DWORD)] + [
        (name, c.c_uint64) for name in (
            "totalPhysical", "availablePhysical", "totalPageFile", "availablePageFile",
            "totalVirtual", "availableVirtual", "availableExtendedVirtual",
        )
    ]


KERNEL.GetSystemTimes.argtypes = [c.POINTER(w.FILETIME)] * 3
KERNEL.GlobalMemoryStatusEx.argtypes = [c.POINTER(SystemMemory)]
PSAPI.GetProcessMemoryInfo.argtypes = [w.HANDLE, c.POINTER(MemoryCounters), w.DWORD]


def read_system_cpu():
    idle, kernel, user = w.FILETIME(), w.FILETIME(), w.FILETIME()
    if not KERNEL.GetSystemTimes(c.byref(idle), c.byref(kernel), c.byref(user)):
        raise c.WinError(c.get_last_error())

    def ticks(value):
        return (value.dwHighDateTime << 32) + value.dwLowDateTime

    return ticks(idle), ticks(kernel) + ticks(user)


def read_system_memory():
    state = SystemMemory(length=c.sizeof(SystemMemory))
    if not KERNEL.GlobalMemoryStatusEx(c.byref(state)):
        raise c.WinError(c.get_last_error())
    return state.totalPhysical / MIB, state.availablePhysical / MIB


def read_process_memory(process):
    counters = MemoryCounters(cb=c.sizeof(MemoryCounters))
    if PSAPI.GetProcessMemoryInfo(int(process._handle), c.byref(counters), counters.cb):
        return counters.WorkingSetSize / MIB, counters.PeakWorkingSetSize / MIB
    return 0.0, 0.0


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def write(path, value):
    temporary = path.with_suffix(path.suffix + ".tmp")
    temporary.write_text(json.dumps(value, indent=2, allow_nan=False) + "\n", encoding="utf-8")
    temporary.replace(path)


def build_fingerprint(player):
    digest = hashlib.sha256()
    data = player.with_name(player.stem + "_Data")
    files = [player, player.with_name("UnityPlayer.dll"), *[path for path in data.rglob("*") if path.is_file()]]
    for path in sorted(files):
        digest.update(str(path.relative_to(player.parent)).encode())
        with path.open("rb") as stream:
            for chunk in iter(lambda: stream.read(1024 * 1024), b""):
                digest.update(chunk)
    return digest.hexdigest()


@contextlib.contextmanager
def output_lock(root):
    root.mkdir(parents=True, exist_ok=True)
    with (root / "queue.lock").open("a+b") as lock:
        if lock.tell() == 0:
            lock.write(b"0")
            lock.flush()
        lock.seek(0)
        msvcrt.locking(lock.fileno(), msvcrt.LK_NBLCK, 1)
        try:
            yield
        finally:
            lock.seek(0)
            msvcrt.locking(lock.fileno(), msvcrt.LK_UNLCK, 1)


def validated_result(directory, request, workers):
    metadata = load(directory / "metadata.json")
    resolved = load(directory / "resolved-startup.json")
    recorded = metadata["request"]
    matched_request = all(
        math.isclose(recorded[key], value, rel_tol=1e-7, abs_tol=1e-9)
        if key in ("locomotionMutation", "locomotionUpgrade") else recorded[key] == value
        for key, value in request.items()
    )
    if (metadata["status"] != "complete" or metadata["device"] != "Null"
            or not matched_request or not metadata["startupFilesPreserved"]
            or resolved["planetSeed"] != request["planetSeed"]
            or resolved["geodesicBiologicalStepSeconds"] != 0.5
            or metadata["steps"] != 2 * request["durationSeconds"]
            or workers and metadata["workerCount"] != workers):
        raise ValueError("Incomplete metadata or resolved configuration differs from the request.")
    release = resolved["geodesicBiologySpawnDelaySeconds"]
    duration, interval = request["durationSeconds"], request["sampleSeconds"]
    ages = [release + delta for delta in range(0, duration, interval)] + [release + duration]
    digest = hashlib.sha256()
    with (directory / "samples.jsonl").open(encoding="utf-8-sig") as stream:
        samples = []
        for line in stream:
            row = json.loads(line)
            age, population = row["age"], row["population"]
            samples.append(age)
            if (row["steps"] != 2 * age or population != 1000 + row["births"] - row["deaths"]
                    or any(sum(row[key]) != population for key in ("byMetabolism", "byLocomotion", "byMetabolismLocomotionLayer"))
                    or sum(row["deathCausesByMetabolism"]) != row["deaths"]
                    or not all(math.isfinite(x) and x >= 0 for x in row["oceanInventory"] + row["atmosphereInventory"])):
                raise ValueError(f"Incorrect telemetry accounting at age {age}.")
            digest.update(json.dumps({key: value for key, value in row.items() if key not in TIMINGS}, sort_keys=True).encode())
    if samples != ages or len(samples) != metadata["physicsStateSamples"]:
        raise ValueError(f"Unexpected sample ages {samples[:5]} or count {len(samples)}.")
    with (directory / "photosynthesis-sites.csv").open(newline="", encoding="utf-8-sig") as stream:
        sites = csv.DictReader(stream)
        if not sites.fieldnames or "successful_gate_events_since_previous_sample" not in sites.fieldnames:
            raise ValueError("Missing or incomplete photosynthesis geography.")
        count = 0
        for site in sites:
            if float(site["sample_age"]) not in ages:
                raise ValueError("A photosynthesis site has an unexpected age.")
            count += int(site["successful_gate_events_since_previous_sample"])
            digest.update(json.dumps(site, sort_keys=True).encode())
        if count != row["photosynthesisByGate"][0]:
            raise ValueError("Successful photosynthesis site totals disagree with telemetry.")
    return metadata, digest.hexdigest()


def normalized_request(values):
    request = {
        "durationSeconds": 120, "sampleSeconds": 15, "subdivision": 6,
        "locomotionMutation": 0.1, "locomotionUpgrade": 0.5, "passiveOnly": False,
        "planetSeed": 123456, "chunkSteps": 128, "pacing": "unrestricted",
    }
    unknown = values.keys() - request.keys()
    if unknown:
        raise ValueError(f"Unknown settings: {sorted(unknown)}")
    request.update(values)
    for key in ("durationSeconds", "sampleSeconds", "subdivision", "planetSeed", "chunkSteps"):
        if type(request[key]) is not int:
            raise ValueError(f"{key} must be an integer.")
    if not 1 <= request["sampleSeconds"] <= request["durationSeconds"] <= MAX_REQUEST_SECONDS:
        raise ValueError("Invalid sample interval or duration.")
    if not 2 <= request["subdivision"] <= 6 or not 1 <= request["chunkSteps"] <= 1024:
        raise ValueError("Invalid subdivision or chunk step count.")
    if not -(2**31) <= request["planetSeed"] < 2**31 or type(request["passiveOnly"]) is not bool:
        raise ValueError("Invalid planet seed or passiveOnly value.")
    for key in ("locomotionMutation", "locomotionUpgrade"):
        if type(request[key]) not in (int, float) or not 0 <= request[key] <= 1:
            raise ValueError(f"Invalid {key}.")
    if request["pacing"] not in ("unrestricted", "demand", "budgeted"):
        raise ValueError("Invalid pacing mode.")
    return request


class ExistingPlayer:
    """Hold only an already-running ecology Player identified by the operator's handoff."""
    def __init__(self, pid, player):
        KERNEL.OpenProcess.argtypes = [w.DWORD, w.BOOL, w.DWORD]
        KERNEL.OpenProcess.restype = w.HANDLE
        KERNEL.CloseHandle.argtypes = [w.HANDLE]
        KERNEL.QueryFullProcessImageNameW.argtypes = [w.HANDLE, w.DWORD, w.LPWSTR, c.POINTER(w.DWORD)]
        KERNEL.GetExitCodeProcess.argtypes = [w.HANDLE, c.POINTER(w.DWORD)]
        KERNEL.TerminateProcess.argtypes = [w.HANDLE, w.UINT]
        self.pid = pid
        # SYNCHRONIZE plus the minimum query, memory accounting and termination rights.
        self._handle = KERNEL.OpenProcess(0x00100411, False, pid)
        if not self._handle:
            raise c.WinError(c.get_last_error())
        path = c.create_unicode_buffer(32768)
        capacity = w.DWORD(len(path))
        if (not KERNEL.QueryFullProcessImageNameW(self._handle, 0, path, c.byref(capacity))
                or Path(path.value).resolve() != player):
            self.close()
            raise ValueError(f"PID {pid} does not identify the validated Ecology Player.")

    def poll(self):
        code = w.DWORD()
        if not KERNEL.GetExitCodeProcess(self._handle, c.byref(code)):
            raise c.WinError(c.get_last_error())
        return None if code.value == 259 else code.value

    def kill(self):
        if not KERNEL.TerminateProcess(self._handle, 1) and self.poll() is None:
            raise c.WinError(c.get_last_error())

    def close(self):
        KERNEL.CloseHandle(self._handle)


class Child:
    def __init__(self, player, root, job_id, request, workers, timeout):
        self.job_id, self.request, self.workers = job_id, request, workers
        self.directory = root / job_id / ("a-" + uuid4().hex[:8])
        self.directory.mkdir(parents=True)
        config = self.directory / "request.json"
        write(config, request)
        local_temp = self.directory / "temp"
        local_temp.mkdir()
        args = [str(player), "-batchmode", "-nographics", "-logFile", str(self.directory / "player.log"),
                "-ecology-output", str(self.directory), "-ecology-request", str(config)]
        if workers:
            args += ["-job-worker-count", str(workers)]
        self.start = time.monotonic()
        self.process = subprocess.Popen(
            args, cwd=player.parent, env={**os.environ, "TEMP": str(local_temp), "TMP": str(local_temp)},
            stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
            creationflags=subprocess.CREATE_NO_WINDOW,
        )
        self.deadline = self.start + timeout
        self.stopping = None
        self.stop_deadline = None
        self.peak = 0.0

    @classmethod
    def adopt(cls, player, entry, request, workers, timeout):
        child = cls.__new__(cls)
        child.job_id, child.request, child.workers = entry["id"], request, workers
        child.directory = Path(entry["path"]).resolve()
        prior = load(child.directory / "request.json")
        if (child.directory.parent.name != child.job_id or prior != request or not (child.directory / "player.lock").is_file()
                or (child.directory / "stop.requested").exists() or (child.directory / "receipt.json").exists()):
            raise ValueError(f"Invalid handoff of {child.job_id}.")
        child.process = ExistingPlayer(entry["pid"], player)
        child.start = time.monotonic() - max(0, time.time() - entry["first_seen_epoch"])
        child.deadline = child.start + timeout
        child.stopping = None
        child.stop_deadline = None
        child.peak = 0.0
        return child

    def stop(self, reason):
        if self.stopping is None:
            self.stopping = reason
            self.stop_deadline = time.monotonic() + GRACE_SECONDS
            (self.directory / "stop.requested").touch()

    def poll(self):
        now = time.monotonic()
        code = self.process.poll()
        if code is None:
            if now >= self.deadline:
                self.stop("timeout")
            if self.stop_deadline is not None and now >= self.stop_deadline:
                self.process.kill()
            return None
        receipt = {"id": self.job_id, "status": self.stopping or "failed", "exitCode": code,
                   "path": str(self.directory), "wallSeconds": now - self.start, "peakWorkingSetMiB": self.peak}
        if code == 0 and not self.stopping:
            try:
                metadata, science_digest = validated_result(self.directory, self.request, self.workers)
                receipt.update(status="complete", authorityHash=metadata["authorityHash"], telemetryHash=science_digest)
            except (OSError, ValueError, KeyError) as error:
                receipt["error"] = str(error)
        write(self.directory / "receipt.json", receipt)
        if isinstance(self.process, ExistingPlayer):
            self.process.close()
        return receipt


def run_queue(player, root, jobs, concurrency, workers, timeout, build_id, monitor=None, adoption=None):
    pending, running, receipts = [], [], []
    ids = set()
    for entry in jobs:
        job_id = entry["id"]
        if not re.fullmatch(r"[a-zA-Z0-9][a-zA-Z0-9_-]{0,47}", job_id) or job_id.casefold() in ids:
            raise ValueError(f"Invalid or duplicate ID: {job_id}")
        ids.add(job_id.casefold())
        pending.append((job_id, normalized_request(entry["request"])))
    with output_lock(root):
        queue_path = root / "queue.json"
        manifest = {"build": build_id, "workers": workers, "jobs": pending}
        manifest = json.loads(json.dumps(manifest))
        if queue_path.exists() and load(queue_path) != manifest:
            raise ValueError("Existing queue differs in build, worker setting or experiment requests.")
        write(queue_path, manifest)
        queued = []
        for job_id, request in pending:
            completed = root / job_id / "completed.json"
            if completed.exists():
                receipt = load(completed)
                try:
                    metadata, science_digest = validated_result(Path(receipt["path"]), request, workers)
                    if metadata["authorityHash"] == receipt["authorityHash"] and science_digest == receipt["telemetryHash"]:
                        receipts.append(receipt)
                        continue
                except (OSError, ValueError, KeyError):
                    pass
            current_root = root / job_id
            for lock in current_root.glob("a-*/player.lock"):
                try:
                    with lock.open("rb"):
                        pass
                except PermissionError as error:
                    raise RuntimeError(f"A previous Player still owns {lock.parent}. Wait for it to exit.") from error
            queued.append((job_id, request))
        pending = queued
        if adoption:
            by_id = {entry["id"]: entry for entry in adoption}
            if len(by_id) != len(adoption) or not by_id.keys() <= {job_id for job_id, _ in pending} or len(by_id)>concurrency:
                raise ValueError("Invalid handoff set or concurrency for adopted Players.")
            for job_id in by_id:
                (root / job_id).mkdir(exist_ok=True)
            running.extend(Child.adopt(player, by_id[job_id], request, workers, timeout)
                           for job_id,request in pending if job_id in by_id)
            pending = [(job_id, request) for job_id,request in pending if job_id not in by_id]
        cpu_before = read_system_cpu()
        start = time.monotonic()
        cpu_weighted = 0.0
        peak_children = 0.0
        total_ram, minimum_free_memory = read_system_memory()
        interrupted = False
        limit = concurrency
        try:
            while pending or running:
                while pending and len(running) < limit:
                    job_id, request = pending.pop(0)
                    running.append(Child(player, root, job_id, request, workers, timeout))
                if monitor:
                    limit = monitor.snapshot(running, limit, read_system_cpu, read_system_memory, read_process_memory)
                current_working_sets = []
                for child in list(running):
                    working_set, peak = read_process_memory(child.process)
                    child.peak = max(child.peak, peak)
                    current_working_sets.append(working_set)
                    result = child.poll()
                    if result is None:
                        continue
                    running.remove(child)
                    receipts.append(result)
                    if result["status"] == "complete":
                        write(root / child.job_id / "completed.json", result)
                    elif monitor:
                        limit = monitor.reduce(limit, f'{child.job_id} {result["status"]}')
                    if monitor:
                        print(f'{child.job_id}: {result["status"]} ({len(receipts)}/{len(jobs)})', flush=True)
                peak_children = max(peak_children, sum(current_working_sets))
                minimum_free_memory = min(minimum_free_memory, read_system_memory()[1])
                if running:
                    time.sleep(POLL_SECONDS)
        except KeyboardInterrupt:
            interrupted = True
        finally:
            for child in running:
                child.stop("cancelled")
            while running:
                for child in list(running):
                    result = child.poll()
                    if result is not None:
                        running.remove(child)
                        receipts.append(result)
                if running:
                    time.sleep(POLL_SECONDS)
        wall = time.monotonic() - start
        idle, total = read_system_cpu()
        if total > cpu_before[1]:
            cpu_weighted = 100.0 * (1.0 - (idle - cpu_before[0]) / (total - cpu_before[1]))
        completed_ids = {item["id"] for item in receipts if item["status"] == "complete"}
        return {
            "requested": len(jobs), "completed": len(completed_ids), "wallSeconds": wall,
            "concurrency": concurrency, "finalConcurrencyLimit": limit,
            "adjustments": monitor.events if monitor else [], "jobWorkers": workers, "systemCpuPercent": cpu_weighted,
            "peakCombinedWorkingSetMiB": peak_children, "systemRamMiB": total_ram,
            "minimumAvailableRamMiB": minimum_free_memory, "interrupted": interrupted, "results": receipts,
        }


def benchmark(args, build_id):
    root = args.output
    root.mkdir(parents=True, exist_ok=True)
    common = {"durationSeconds": args.duration, "sampleSeconds": min(args.duration, 60), "chunkSteps": 128}
    stages = [
        ("demand-budget", 1, 1, {"pacing": "budgeted", "chunkSteps": 128}),
        ("demand-no-budget", 1, 1, {"pacing": "demand", "chunkSteps": 128}),
        ("serial-default-workers", 1, 0, {}),
        *[(f"parallel-{count}", count, 1, {}) for count in args.levels],
        ("workers-2-at-4", 4, 2, {}),
    ]
    reference = None
    report_path = root / "benchmark.json"
    if report_path.exists():
        raise ValueError("Use a fresh benchmark output directory for end-to-end measurement.")
    summaries = []
    for name, count, workers, overrides in stages:
        if count == 10:
            previous = next((stage for stage in summaries if stage["case"] == "parallel-8"), None)
            if previous is None or previous["minimumAvailableRamMiB"] < 2 * max(
                    result["peakWorkingSetMiB"] for result in previous["results"]) + 2048:
                print("Skipping 10 workers because the 8-process run leaves insufficient measured RAM headroom.", flush=True)
                continue
        jobs = [{"id": f"rep-{index+1:02d}", "request": {**common, **overrides}} for index in range(count)]
        stage = run_queue(args.player, root / name, jobs, count, workers, args.timeout, build_id)
        stage["case"] = name
        results = stage["results"]
        good = [item for item in results if item["status"] == "complete"]
        if good and reference is None:
            reference = (good[0]["authorityHash"], good[0]["telemetryHash"])
        equivalent = stage["completed"] == count and all(
            (item["authorityHash"], item["telemetryHash"]) == reference for item in good)
        stage["reproducible"] = equivalent
        stage["aggregateSimSecondsPerWallSecond"] = len(good) * args.duration / stage["wallSeconds"]
        metadata = [load(Path(item["path"]) / "metadata.json") for item in good]
        stage["individualSimSecondsPerWallSecond"] = [run["simulatedSecondsPerWallSecond"] for run in metadata]
        stage["medianStartupSeconds"] = statistics.median(run["startupWallSeconds"] for run in metadata) if metadata else None
        stage["medianPrebioticSeconds"] = statistics.median(run["prebioticWallSeconds"] for run in metadata) if metadata else None
        stage["medianPeakSampledPopulation"] = statistics.median(run["peakSampledPopulation"] for run in metadata) if metadata else None
        stage["actualJobWorkers"] = sorted({run["workerCount"] for run in metadata})
        stage["discardedDemandSteps"] = [run["discardedDemandSteps"] for run in metadata]
        summaries.append(stage)
        write(report_path, {"playerBuild": build_id, "secondsPerRun": args.duration, "cases": summaries})
        print(f"{name}: {stage['completed']}/{count}, {stage['aggregateSimSecondsPerWallSecond']:.1f} simulated s/s, "
              f"CPU {stage['systemCpuPercent']:.0f}%, parity {equivalent}", flush=True)
        if not equivalent:
            return 1
    return 0


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--player", type=lambda value: Path(value).resolve(), required=True)
    parser.add_argument("--output", type=lambda value: Path(value).resolve(), required=True)
    parser.add_argument("--timeout", type=float, default=600, help="Wall seconds per attempt.")
    commands = parser.add_subparsers(dest="command", required=True)
    queue = commands.add_parser("queue", help="Run or resume a JSON list of {id, request} entries.")
    queue.add_argument("manifest", type=Path)
    queue.add_argument("--concurrency", type=int, default=1)
    queue.add_argument("--adopt", type=Path, help="Adopt matching live Players in a verified operator handoff.")
    queue.add_argument("--monitor", action="store_true", help="Record live CPU and RAM and reduce admission under sustained pressure.")
    queue.add_argument("--workers", type=int, default=1, help="Unity jobs per process, zero for Unity's default.")
    scaling = commands.add_parser("benchmark", help="Compare equivalent replicated workloads without launching the research matrix.")
    scaling.add_argument("--duration", type=int, default=600)
    scaling.add_argument("--levels", nargs="+", type=int, choices=[1, 2, 4, 6, 8, 10], default=[1, 2, 4, 6, 8, 10])
    args = parser.parse_args()
    if not args.player.is_file() or not math.isfinite(args.timeout) or args.timeout <= 0:
        parser.error("Provide an existing Player and a positive timeout.")
    identity = args.player.with_name(args.player.stem + "_Data") / "app.info"
    if not identity.is_file() or identity.read_text(encoding="utf-8-sig").splitlines()[1:] != ["SimulaVit Ecology"]:
        parser.error("Use a dedicated SimulaVit Ecology Player built with Build-GeodesicEcologyPlayer.ps1.")
    build_id = build_fingerprint(args.player)
    if args.command == "benchmark":
        return benchmark(args, build_id)
    if not 1 <= args.concurrency or not 0 <= args.workers <= (os.cpu_count() or 1):
        parser.error("Invalid process concurrency or worker count.")
    jobs = load(args.manifest)
    monitor = None
    if args.monitor:
        from GeodesicEcologyMonitor import QueueMonitor
        monitor = QueueMonitor(args.output, KERNEL)
    adoption = load(args.adopt) if args.adopt else None
    results = run_queue(args.player, args.output, jobs, args.concurrency, args.workers, args.timeout, build_id, monitor, adoption)
    write(args.output / "summary.json", results)
    print(f"{results['completed']}/{results['requested']} complete. {args.output}")
    return 130 if results["interrupted"] else (0 if results["completed"] == results["requested"] else 1)


if __name__ == "__main__":
    signal.signal(signal.SIGBREAK, signal.default_int_handler)
    raise SystemExit(main())
