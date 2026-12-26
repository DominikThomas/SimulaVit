using System;
using System.Reflection;
using System.Linq;
using NUnit.Framework;
using UnityEngine.TestTools;

static partial class Program {
    static int Main(string[] args) {
        System.Globalization.CultureInfo.CurrentCulture=System.Globalization.CultureInfo.InvariantCulture;
        if(args.Length>0){Study.Run(args);return 0;}
        int ok=0,bad=0;
        foreach(var type in Assembly.GetExecutingAssembly().GetTypes())
        foreach(var m in type.GetMethods()) {
            var cases=m.GetCustomAttributes<TestCaseAttribute>().Select(c=>c.Arguments).ToList();
            if(m.GetCustomAttribute<TestAttribute>()!=null)cases.Add(Array.Empty<object>());
            foreach(var values in cases) {
                using var scope = new NUnit.Framework.Internal.TestExecutionContext.IsolatedContext();
                var name=$"{type.Name}.{m.Name}({string.Join(",",values)})";
                LogAssert.Expected=null;
                try {
                    m.Invoke(Activator.CreateInstance(type),values);
                    if(LogAssert.Expected!=null)throw new Exception("Missing expected log");
                    ok++;Console.WriteLine($"PASS {name}");
                } catch(Exception e) {
                    Console.WriteLine($"FAIL {name} {e.GetBaseException().Message.Trim()}");bad++;
                }
            }
        }
        Console.WriteLine($"passed={ok} failed={bad}");
        Probes();
        return bad;
    }
}

static partial class Program {
    static void Probes() {
        var g=IcosphereRenderGeometryCache.GetOrBuild(2);
        var s=g.UnitVertices.Select(d=>d*8).ToArray();
        var audit=new GeodesicRiverVisibleGradeAudit();
        audit.ObserveEmittedPath(0,new(){s[g.Triangles[0]],s[g.Triangles[1]]},0,2,true,0,
            new GeodesicRiverTerrain(g,s),8);
        audit.Resolve(8);
        Console.WriteLine("Equal-radius probe "+audit.Summary());
        foreach(var x in audit.Samples)
            Console.WriteLine($"interpolated={x.VisibleDeltaH:R} radial={x.CompletedRadialDeltaH:R}");
        var t=GeodesicGridTopology.Build(3);
        var up=new GeodesicInlandUplift(t,t.CellDirections.Select(d=>d.y<0).ToArray());
        var offsets=IcosphereRenderGeometryCache.GetOrBuild(5).UnitVertices.Select(d=>up.SampleOffset(d,.02f)).ToArray();
        Console.WriteLine($"Uplift probe limit={.02f:R} high={offsets.Max():R} violations={offsets.Count(x=>x>.02f)}/{offsets.Length}");
    }
}
