using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

static partial class Study {
    internal record World(int seed,int level,GeodesicGridTopology sim,IcosphereRenderGeometry mesh,
        GeodesicHydrologyTopology top,IcosphereDirectionMapping map,GeodesicOceanConnectivity conn,
        float sea,float[] simRaw,bool[] ocean,int[] labels,Vector3[] frozen,IcosphereRenderGeometry shell) {
        internal double mean=>4*Math.PI*R*R/sim.CellCount;
        internal GeodesicTinHydrology Solve(Vector3[] surface,float cells,bool carving=false) {
            var v=surface.Select(x=>x.magnitude).ToArray();
            return GeodesicTinHydrology.BuildAdaptive(mesh.UnitVertices,mesh.Triangles,v,ocean,sea,R,2e-6,
                (v.Max()-(double)v.Min())*.001f,0,cells*mean,1,level,completedSurface:surface,
                captureParcelDestinations:true,requireSeaSphereCrossing:carving);
        }
    }

    static World Create(int seed,int level) {
        var sim=GeodesicGridTopology.Build(6);
        var mesh=IcosphereRenderGeometryCache.GetOrBuild(level);
        var top=GeodesicHydrologyTopology.Build(mesh);
        var map=IcosphereDirectionMappingBuilder.Build(sim,mesh);
        int terrainSeed=PlanetSeedUtility.DeriveSeed(seed,PlanetSeedDomain.Terrain,2);
        var v=mesh.UnitVertices;
        var raw=v.Select(d=>R+PlanetTerrainSampler.EvaluateHeight(d,terrainSeed,scene)).ToArray();
        var simRaw=raw.Take(sim.CellCount).ToArray();
        float sea=PlanetGenerator.Sea(sim,simRaw);
        var conn=GeodesicOceanConnectivity.Build(sim,simRaw,sea,true,true,.01f);
        var uplift=new GeodesicInlandUplift(sim,conn.OceanMask);
        var surface=v.Select((d,i)=>d*(raw[i]+uplift.SampleOffset(d,.1f,map.Samples[i].NearestCell))).ToArray();
        bool[] ocean=GeodesicVisibleHydrology.MapRetainedOcean(top,surface,sea,null,map,conn.OceanMask,
            i=>conn.PotentialLakeBasin[i]);
        int[] labels=GeodesicVisibleHydrology.LabelRetainedComponents(top,ocean,map,conn);
        var shell=GeodesicMaskedOceanGeometry.Build(sim,conn.OceanMask,5,out _);
        var w=new World(seed,level,sim,mesh,top,map,conn,sea,simRaw,ocean,labels,surface,shell);
        for(int pass=0;pass<3;pass++) {
            var temp=w.Solve(surface,8,true);
            var plan=GeodesicValleyCarving.Plan(temp,top,ocean,null,null,R,sea,.1f,2*w.mean,.01f,
                GeodesicTinBasins.Build(temp,0,double.MaxValue),surface,.001f);
            for(int i=0;i<surface.Length;i++)if(plan.Heights[i]<surface[i].magnitude)
                surface[i]=surface[i].normalized*plan.Heights[i];
        }
        return w;
    }

    internal record Trial(Vector3[] surface,List<TinBasinDescriptor> edits);
    static Trial Guard(World w,GeodesicTinBasins basins,Vector3[] peers,string stem) {
        var h=w.frozen.Select(p=>p.magnitude).ToArray();
        var parents=basins.Basins.Select(b=>b.ParentBasinId).ToHashSet();
        var protectedVertices=new HashSet<int>();
        var candidates=new List<TinBasinDescriptor>();
        using var log=File.CreateText(stem+".policy");
        IEnumerable<int> Ring(int i)=>Adjacent(w.top,i);
        IEnumerable<int> Foot(TinBasinDescriptor b)=>b.MemberTriangles.SelectMany(t=>
            Enumerable.Range(0,3).Select(k=>w.mesh.Triangles[3*t+k])).Distinct();
        string Reason(TinBasinDescriptor b) {
            int i=b.Id;
            if(!b.HasEscape||b.NumericalShelf||b.TouchesRetainedOcean)return "uncertain";
            if(b.FloorElevation<=w.sea+.001)return "sea";
            if(b.MaximumDepth>.001)return "deep";
            if(parents.Contains(i))return "ancestor";
            var n=Ring(i).OrderBy(j=>h[j]).ToArray();
            int j=n[0];
            if(h[j]!=b.SpillElevation||!Ring(j).Any(k=>k!=i&&h[k]<h[j]-1e-5))return "noExit";
            if(b.ParentBasinId>=0)return "nested";
            if(Foot(b).Count(k=>h[k]<b.SpillElevation)!=1)return "multi";
            if(n.Length<2||h[n[1]]<=b.SpillElevation+1.5e-5)return "tie";
            if(Foot(b).Concat(Ring(j)).Any(k=>w.ocean[k]||w.conn.BelowSeaLevel[w.map.Samples[k].NearestCell]))return "water";
            if(peers.Any(p=>Vector3.Distance(p,w.mesh.UnitVertices[i])*R<=Math.Sqrt(w.mean)))return "persistent";
            if(w.seed==42&&w.level==7&&Foot(b).Any(k=>k==90742||k==22753))return "designated";
            return null;
        }
        foreach(var b in basins.Basins) {
            string reason=Reason(b);
            if(reason==null){candidates.Add(b);continue;}
            protectedVertices.UnionWith(Foot(b));
            log.WriteLine($"{b.Id},{reason}");
        }
        // Simultaneous disjoint trials only. Propagate protection after every exclusion.
        var clashes=candidates.SelectMany(Foot).GroupBy(i=>i).Where(g=>g.Count()>1).Select(g=>g.Key).ToHashSet();
        protectedVertices.UnionWith(clashes);
        bool changed;
        do {
            changed=false;
            foreach(var b in candidates.ToArray())if(Foot(b).Any(protectedVertices.Contains)) {
                log.WriteLine($"{b.Id},rim");
                protectedVertices.UnionWith(Foot(b)); candidates.Remove(b);changed=true;
            }
        }while(changed);
        var surface=(Vector3[])w.frozen.Clone();
        foreach(var b in candidates) {
            surface[b.Id]=surface[b.Id].normalized*((float)b.SpillElevation+1e-5f);
            log.WriteLine($"{b.Id},trial");
        }
        return new Trial(surface,candidates);
    }

    public static void Run(string[] args) {
        string dir=args[0];
        Directory.CreateDirectory(dir);
        foreach(int seed in args.Skip(2).Select(int.Parse)) {
            var inputClock=Stopwatch.StartNew();
            var worlds=new[]{Create(seed,6),Create(seed,7)};
            var floors=worlds.Select(w=>GeodesicTinBasins.Build(w.Solve(w.frozen,8),0,0).Basins
                .Select(b=>w.mesh.UnitVertices[b.Id]).ToArray()).ToArray();
            Console.WriteLine($"{seed} pair inputs + persistence {inputClock.Elapsed.TotalSeconds:F2}s");
            foreach(var w in worlds) {
                string prefix=$"{dir}/{seed}_{w.level}_";
                var policy=Stopwatch.StartNew();
                var trial=Guard(w,GeodesicTinBasins.Build(w.Solve(w.frozen,8),0,0),floors[7-w.level],prefix+"B");
                Console.WriteLine($"{prefix} guard + solve {policy.Elapsed.TotalSeconds:F2}s edits={trial.edits.Count}");
                void Case(string name,float cells) {
                    var clock=Stopwatch.StartNew();
                    long allocated=GC.GetTotalAllocatedBytes(true);
                    try {
                        new GeodesicRiverSystem().Screen(w,name=="B"?trial:new Trial(w.frozen,new()),cells,prefix+name);
                    }catch(InvalidOperationException e) {
                        File.WriteAllText(prefix+name+".failure",e.ToString());
                        Console.WriteLine(e.Message);
                    }
                    var line=$"{clock.Elapsed.TotalSeconds:F4},{GC.GetTotalAllocatedBytes(true)-allocated},{Process.GetCurrentProcess().PeakWorkingSet64}";
                    File.WriteAllText(prefix+name+".time",line);
                    Console.WriteLine(prefix+name+" "+line);
                }
                Case("A",8);Case("repeat",8);Case("B",8);
                if(args[1]=="dev") {
                    if(w.level==7)foreach(float c in new[]{7.75f,8.25f,7.5f,8.5f})Case("C"+c,c);
                }else Case("C",float.Parse(args[1]));
            }
        }
    }
}
