"""Exploratory post-fit replay and additional tests in a separate build."""
from pathlib import Path
import shutil, subprocess, sys
root,build,dll=map(Path,sys.argv[1:])
subprocess.run([sys.executable,Path(__file__).with_name('build.py'),root,build,dll],check=True)
for suite in ['GeodesicRiverShorelineTests','GeodesicTinLakeSedimentTests','GeodesicTinSedimentCorridorTests']:
    shutil.copy(root/'Assets/Tests/EditMode'/(suite+'.cs'), build)
p=build/'Geometry.cs'
p.write_text(p.read_text().replace('public void RecalculateNormals(){}','''public void RecalculateNormals(){
            normals=new Vector3[data.Length];
            for(int i=0;i<triangles.Length;i+=3){
                int a=triangles[i],b=triangles[i+1],c=triangles[i+2];
                var n=Vector3.Cross(data[b]-data[a],data[c]-data[a]);
                normals[a]+=n;normals[b]+=n;normals[c]+=n;
            }
            for(int i=0;i<data.Length;i++)normals[i].Normalize();
        }''')+'''
namespace UnityEngine {
    public partial struct Vector3 {public Vector3(float x,float y):this(x,y,0){}}
    public static partial class Mathf {public static float LerpUnclamped(float a,float b,float t)=>a+(b-a)*t;}
    public static class Object {public static void DestroyImmediate(object o){}}
    public partial record struct Color {public static Color blue=>new(0,0,1);}
}
''')
p=build/'Study2.cs'
p.write_text(p.read_text().split('    public static void Run')[0]+'''
    public static void Run(string[] args) {
        Directory.CreateDirectory(args[0]);
        foreach(int seed in args.Skip(1).Select(int.Parse)){
            var w=Create(seed,7);
            new GeodesicRiverSystem().Screen(w,new Trial(w.frozen,new()),8,$"{args[0]}/{seed}_7_A");
            Console.WriteLine(seed);
        }
    }
}
''')
p=build/'GeodesicRiverOutletRuntime.cs'
p.write_text(p.read_text().replace('        path = fitted.ToArray();',
   '        if(route!=null) preFit.Add(route,path);\n        path = fitted.ToArray();'))
p=build/'Screen.cs'
p.write_text(p.read_text().replace('        CompleteOutletAudit();','''        CompleteOutletAudit();
        InspectMouths(stem);''')+'''
public sealed partial class GeodesicRiverSystem {
    Dictionary<string,Vector3[]> preFit=new();
    void InspectMouths(string stem) {
        var shoreline=planet.RiverShoreline;
        using var log=File.CreateText(stem+".mouths");
        foreach(var k in OutletAudit.EmittedRoutes) {
            if(k.StartsWith("bed:"))continue;
            var link=OutletAudit.Links[k];
            if(link.Next!=null||link.End.Type!="OceanCoast")continue;
            var post=OutletAudit.Centerlines(k).Single();
            var dir=post.Last().normalized;
            int c=link.End.OceanComponent;
            bool shell=shoreline.TryWaterRadius(dir,c,out float water);
            var prior=preFit.GetValueOrDefault(k);
            double Rise(Vector3[] p) {
                var audit=new GeodesicRiverVisibleGradeAudit();
                audit.ObserveEmittedPath(0,p.ToList(),0,p.Length,true,0,terrain,8);
                return audit.Samples.Select(s=>s.VisibleDeltaH).DefaultIfEmpty().Max();
            }
            var fitted=prior==null?null:prior.Select(d=>d*(terrain.Radius(d)+surfaceOffset)).ToArray();
            string before=fitted==null?"":Rise(fitted).ToString("R");
            string margin=shell?(water-RenderRadius(dir)).ToString("R"):"";
            int source=k.StartsWith("network:")?TinDrainage.Networks[int.Parse(k.Substring(8))].SourceTriangle:-1;
            log.WriteLine($"{planet.DerivedVisualSeed},{k},{source},{OutletAudit.Results[k].State},{shell},{margin},{prior!=null},{before},{Rise(post):R},{TinDrainage.VisibleBumpTolerance:R}");
        }
    }
}
''')
