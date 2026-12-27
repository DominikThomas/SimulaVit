"""Generate a separate two-start harness in a fresh build directory."""
from pathlib import Path
import subprocess,sys
subprocess.run([sys.executable,Path(__file__).with_name('build.py'),*sys.argv[1:]],check=True)
file=Path(sys.argv[2])/'Study2.cs'
s=file.read_text()
file.write_text(s[:s.index('    public static void Run')]+'''
    public static void Run(string[] args) {
        string dir=args[0],arm=args[1];
        Directory.CreateDirectory(dir);
        foreach(string start in new[]{"cold","warm"}) {
            long bytes=GC.GetTotalAllocatedBytes(true);
            var clock=Stopwatch.StartNew();
            var w=Create(123456,7);
            double carved=clock.Elapsed.TotalSeconds;
            string stem=$"{dir}/{arm}_{start}";
            var trial=new Trial(w.frozen,new());
            if(arm=="B") {
                var coarse=Create(123456,6);
                var peers=GeodesicTinBasins.Build(coarse.Solve(coarse.frozen,8),0,0).Basins
                    .Select(b=>coarse.mesh.UnitVertices[b.Id]).ToArray();
                trial=Guard(w,GeodesicTinBasins.Build(w.Solve(w.frozen,8),0,0),peers,stem);
            }
            double guarded=clock.Elapsed.TotalSeconds;
            new GeodesicRiverSystem().Screen(w,trial,8,stem);
            double total=clock.Elapsed.TotalSeconds;
            long allocated=GC.GetTotalAllocatedBytes(true)-bytes;
            Console.WriteLine($"{arm},{start},{carved:F4},{guarded-carved:F4},{total-guarded:F4},{total:F4},{allocated},{Process.GetCurrentProcess().PeakWorkingSet64}");
        }
    }
}
''')
