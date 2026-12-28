"""Population-aware resource monitoring for the Windows ecology queue."""
import csv
import ctypes as c
from ctypes import wintypes as w
import json
from pathlib import Path
import time


class QueueMonitor:
    def __init__(self, root, kernel):
        self.kernel = kernel
        self.kernel.GetProcessTimes.argtypes = [w.HANDLE] + [c.POINTER(w.FILETIME)] * 4
        self.start = time.monotonic()
        self.last = -1.0
        self.last_cpu = None
        self.pressure_start = None
        self.cursor = {}
        self.events = []
        self.root = root
        self.session = time.time_ns()
        self.path = root / f"resources-{self.session}.csv"
        self.fields = ("elapsed_s", "event_time_s", "limit", "active", "system_cpu_pct", "available_ram_mib",
                       "combined_working_set_mib", "arm", "attempt", "pid", "population", "world_age_s",
                       "sample_runtime_s", "process_cpu_s", "working_set_mib", "peak_working_set_mib")

    def snapshot(self, children, limit, cpu, memory, processes):
        now = time.monotonic()
        elapsed = now - self.start
        if elapsed - self.last < 1:
            return limit
        self.last = elapsed
        idle, total = cpu()
        system_cpu = None
        if self.last_cpu and total > self.last_cpu[1]:
            system_cpu = 100 * (1 - (idle - self.last_cpu[0]) / (total - self.last_cpu[1]))
        self.last_cpu = (idle, total)
        system_ram, available = memory()
        rows = []
        for child in children:
            if child.process.poll() is not None:
                continue
            working_set, peak = processes(child.process)
            sample = self.last_sample(child.directory)
            rows.append(dict(arm=child.job_id, attempt=child.directory.name, pid=child.process.pid,
                             population=sample.get("population"), world_age_s=sample.get("age"),
                             sample_runtime_s=sample.get("runtimeWallSeconds"),
                             process_cpu_s=self.process_cpu(child.process),
                             working_set_mib=working_set, peak_working_set_mib=peak))
        base = dict(elapsed_s=elapsed, event_time_s=time.time(), limit=limit, active=len(rows),
                    system_cpu_pct=system_cpu, available_ram_mib=available,
                    combined_working_set_mib=sum(row["working_set_mib"] for row in rows))
        initial = not self.path.exists()
        with self.path.open("a", encoding="utf-8", newline="") as stream:
            writer = csv.DictWriter(stream, fieldnames=self.fields)
            if initial:
                writer.writeheader()
            writer.writerows({**base, **row} for row in (rows or [{}]))
        # High CPU alone is expected. Reduce admission on sustained low physical headroom.
        if available < max(3072, system_ram * 0.10) and children:
            if self.pressure_start is None:
                self.pressure_start = now
            elif now - self.pressure_start >= 15:
                self.pressure_start = now
                return self.reduce(limit, f"sustained low available RAM ({available:.0f} MiB)")
        else:
            self.pressure_start = None
        return limit

    def reduce(self, limit, reason):
        target = max(1, limit - 2)
        if target != limit:
            event = {"elapsed_s": time.monotonic() - self.start, "old_limit": limit,
                     "new_limit": target, "reason": reason}
            self.events.append(event)
            with (self.root / f"concurrency-{self.session}.jsonl").open("a", encoding="utf-8") as stream:
                stream.write(json.dumps(event) + "\n")
            print(f"Concurrency {limit} -> {target}: {reason}", flush=True)
        return target

    def last_sample(self, directory):
        offset, sample = self.cursor.get(directory, (0, {}))
        try:
            with (directory / "samples.jsonl").open("rb") as stream:
                stream.seek(offset)
                for line in stream:
                    if not line.endswith(b"\n"):
                        break
                    sample = json.loads(line)
                    offset += len(line)
        except (OSError, ValueError):
            pass
        self.cursor[directory] = (offset, sample)
        return sample

    def process_cpu(self, process):
        times = [w.FILETIME() for _ in range(4)]
        if not self.kernel.GetProcessTimes(int(process._handle), *(c.byref(value) for value in times)):
            return None
        return sum((value.dwHighDateTime << 32) + value.dwLowDateTime for value in times[2:]) / 1e7
