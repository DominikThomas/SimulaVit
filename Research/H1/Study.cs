using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

static class Study {
    const float R=8;
    static readonly PlanetTerrainSettings scene = new() {
        continentAmplitude=.30f,continentScale=.85f,continentBias=-.08f,
        mountainAmplitude=.45f,mountainScale=12,mountainCoverageThreshold=.059f,
        mountainMaskSoftness=.08f,ridgeSharpness=2,domainWarpScale=1.35f,domainWarpStrength=.28f,
        fineDetailScale=18,fineDetailAmplitude=.018f,minimumTerrainOffset=0,maximumTerrainOffset=.941f,
        octaves=7,persistence=.48f,lacunarity=2,heightContrast=4
    };
    public static void Run(string[] args) {
        bool downstream=args[0]=="--downstream";
        if(downstream)args=args.Skip(1).ToArray();
        string dir=args[0];
        Directory.CreateDirectory(dir);
        var sim=GeodesicGridTopology.Build(6);
        foreach(int level in downstream?new[]{7}:new[]{6,7}) {
            var mesh=IcosphereRenderGeometryCache.GetOrBuild(level);
            var top=GeodesicHydrologyTopology.Build(mesh);
            var map=IcosphereDirectionMappingBuilder.Build(sim,mesh);
            using(var g=new BinaryWriter(File.Create($"{dir}/mesh{level}"))) {
                foreach(var d in mesh.UnitVertices){g.Write(d.x);g.Write(d.y);g.Write(d.z);}
                foreach(int i in mesh.Triangles)g.Write(i);
            }
            foreach(int seed in args.Skip(1).Select(int.Parse)) {
                var variants=downstream?new[]{"base","lift","carve","carveLift"}:level==6?new[]{"base","oct3"}:
                    new[]{"base","interp","fine0","oct5","oct3","smooth","lift","route","halfQ"};
                float[] raised=null;
                foreach(string variant in variants) {
                    var clock=Stopwatch.StartNew();
                    int terrainSeed=PlanetSeedUtility.DeriveSeed(seed,PlanetSeedDomain.Terrain,2);
                    var settings=scene;
                    if(variant=="fine0")settings.fineDetailAmplitude=0;
                    if(variant=="oct5")settings.octaves=5;
                    if(variant=="oct3")settings.octaves=3;
                    var v=mesh.UnitVertices;
                    float[] raw=v.Select(d=>R+PlanetTerrainSampler.EvaluateHeight(d,terrainSeed,settings)).ToArray();
                    float sea=PlanetGenerator.Sea(sim,raw.Take(sim.CellCount).ToArray());
                    var conn=GeodesicOceanConnectivity.Build(sim,raw.Take(sim.CellCount).ToArray(),sea,true,true,.01f);
                    var uplift=new GeodesicInlandUplift(sim,conn.OceanMask);
                    var h=new float[v.Length];
                    for(int i=0;i<v.Length;i++)
                        h[i]=raw[i]+uplift.SampleOffset(v[i],.1f,map.Samples[i].NearestCell);
                    if(variant=="interp") {
                        // L7 new vertices are midpoints of exactly two old vertices.
                        for(int i=sim.CellCount;i<v.Length;i++) {
                            int[] ends=Adjacent(top,i).Where(j=>j<sim.CellCount).ToArray();
                            if(ends.Length!=2)throw new InvalidDataException();
                            h[i]=(h[ends[0]]+h[ends[1]])*.5f;
                        }
                    }
                    if(variant=="smooth") {
                        var old=(float[])h.Clone();
                        for(int i=0;i<h.Length;i++) if(old[i]>sea && Adjacent(top,i).All(j=>old[j]>sea))
                            h[i]=(float)(.5*old[i]+.5*Adjacent(top,i).Average(j=>(double)old[j]));
                    }
                    if(variant=="lift"||variant=="carveLift")h=raised;
                    var surface=v.Select((d,i)=>d*h[i]).ToArray();
                    var visible=surface.Select(x=>x.magnitude).ToArray();
                    bool[] ocean=GeodesicVisibleHydrology.MapRetainedOcean(top,surface,sea,null,map,conn.OceanMask,
                        i=>conn.PotentialLakeBasin[i]);
                    int[] labels=GeodesicVisibleHydrology.LabelRetainedComponents(top,ocean,map,conn);
                    float[] routing=variant=="route"?GeodesicHydrologyTerrain.Build(v,visible,ocean,terrainSeed,settings,R,
                        HydrologyTerrainMode.ReducedRidgeAndFineDetail):null;
                    double q=(variant=="halfQ"?4:8)*4*Math.PI*R*R/sim.CellCount;
                    double setup=clock.Elapsed.TotalSeconds;
                    var cuts=new List<int>();
                    if(variant.StartsWith("carve"))for(int pass=0;pass<3;pass++) {
                        var temp=GeodesicTinHydrology.BuildAdaptive(v,mesh.Triangles,visible,ocean,sea,R,2e-6,
                            (visible.Max()-(double)visible.Min())*.001f,0,q,1,level,completedSurface:surface,
                            captureParcelDestinations:true,requireSeaSphereCrossing:true);
                        var plan=GeodesicValleyCarving.Plan(temp,top,ocean,null,null,R,sea,.1f,q/4,.01f,
                            GeodesicTinBasins.Build(temp,0,double.MaxValue),surface,.001f);
                        cuts.Add(plan.Accepted);
                        for(int i=0;i<visible.Length;i++)if(plan.Heights[i]<visible[i])
                            surface[i]=surface[i].normalized*plan.Heights[i];
                        visible=surface.Select(x=>x.magnitude).ToArray();
                    }
                    double carved=clock.Elapsed.TotalSeconds;
                    var tin=GeodesicTinHydrology.BuildAdaptive(v,mesh.Triangles,visible,ocean,sea,R,2e-6,
                        (visible.Max()-(double)visible.Min())*.001f,0,q,1,level,completedSurface:surface,
                        hydrologyTerrainHeights:routing,captureParcelDestinations:true);
                    double routed=clock.Elapsed.TotalSeconds;
                    var basins=GeodesicTinBasins.Build(tin,0,0);
                    var geo=GeodesicTinLakeGeometry.Build(tin,basins);
                    GeodesicTinLakeRouting lakes=null;
                    try { lakes=GeodesicTinLakeRouting.Build(tin,basins,geo,q); }
                    catch(InvalidOperationException e) when(e.Message.Contains("unresolved overflowing outlet")) {
                        File.WriteAllText($"{dir}/{seed}_{level}_{variant}.error",e.Message);
                    }
                    var delivery=GeodesicDrainageDelivery.Analyze(tin,basins,lakes?.Lakes,lakes?.RiverReaches,false,
                        p=>GeodesicVisibleHydrology.OceanComponentAt(tin,labels,p),conn.PrimaryRetainedComponent);
                    double total=clock.Elapsed.TotalSeconds;
                    if(downstream && lakes!=null) {
                        var plan=GeodesicTinSedimentCorridors.Build(tin,top,basins,geo,lakes,delivery,
                            p=>GeodesicVisibleHydrology.OceanComponentAt(tin,labels,p),conn.PrimaryRetainedComponent,
                            R,2*q,maximumSupplementalConnections:0);
                        int selected=plan.Connections.Count;
                        var final=selected==0?delivery:plan.Verify(GeodesicDrainageDelivery.Analyze(tin,basins,lakes.Lakes,
                            lakes.RiverReaches,false,p=>GeodesicVisibleHydrology.OceanComponentAt(tin,labels,p),
                            conn.PrimaryRetainedComponent,plan.Connections));
                        var seconds=clock.Elapsed.TotalSeconds-total;
                        File.WriteAllText($"{dir}/{seed}_{level}_{variant}.extra",System.Text.Json.JsonSerializer.Serialize(new{
                            cuts=string.Join("/",cuts),carve_s=carved-setup,corridor_s=seconds,
                            lakeArea=geo.Bodies.Sum(b=>b.Area),plan.CandidateCount,selected,verified=plan.Connections.Count,
                            plan.Failure,final.CorridorOcean,final.PrimaryOcean,final.SecondaryOcean,final.UnattributedOcean,
                            final.InlandClosed,final.Unresolved,final.Residual,final.CycleNodes,final.InvalidMemberships,final.DuplicateMemberships
                        }));
                        using var dest=new BinaryWriter(File.Create($"{dir}/{seed}_{level}_{variant}.dest"));
                        for(int i=0;i<tin.TriangleCount;i++) {
                            dest.Write(delivery.IsConfirmedOceanParcel(i));
                            dest.Write(final.IsConfirmedOceanParcel(i));
                        }
                    }
                    if(variant=="base" && level==7) {
                        raised=(float[])h.Clone();
                        // Single-vertex, first-spill leaf only. Require a lower exit across the saddle.
                        var parents=basins.Basins.Select(b=>b.ParentBasinId).ToHashSet();
                        foreach(var b in basins.Basins) {
                            int i=b.Id;
                            if(!b.HasEscape||b.MaximumDepth>.001||b.FloorElevation<=sea+.001||
                               b.NumericalShelf||parents.Contains(i)||b.TouchesRetainedOcean)continue;
                            int j=Adjacent(top,i).OrderBy(n=>visible[n]).First();
                            if(visible[j]!=b.SpillElevation||!Adjacent(top,j).Any(n=>n!=i&&visible[n]<visible[j]-1e-5))continue;
                            raised[i]=(float)b.SpillElevation+1e-5f;
                        }
                    }
                    string stem=$"{dir}/{seed}_{level}_{variant}";
                    var dgn=tin.Diagnostics;
                    File.WriteAllText(stem+".json", System.Text.Json.JsonSerializer.Serialize(new{
                        seed,level,variant,terrainSeed,sea,q,setup,tin_s=routed-carved,lake_s=total-routed,total,
                        simSeas=conn.RetainedComponents,simExcluded=conn.ExcludedComponents,
                        simArea=sim.UnitCellAreas.Sum(x=>(double)x),simMin=sim.UnitCellAreas.Min(),simMax=sim.UnitCellAreas.Max(),
                        networks=tin.Networks.Count,joins=dgn.Confluences,ambiguities=dgn.UnexpectedBrokenNetworks-dgn.UnexpectedInlandBreaks,
                        uncovered=tin.RoutingFailureTriangles.Count,active=dgn.RiverTriangles,rejected=dgn.RejectedVisibleSteps,
                        radial=dgn.CompletedRadialRiseSegments,uphill=dgn.HydrologyUphillSegments,
                        lakeFailed=lakes==null,lakes=lakes?.Lakes.Count,blocked=lakes?.Lakes.Count(l=>l.Terminal),flowErrors=lakes?.FlowConservationErrors,
                        delivery.TotalRunoff,delivery.DirectOcean,delivery.ViaLakesOcean,delivery.InlandClosed,delivery.Unresolved,
                        delivery.Residual,delivery.CycleNodes,delivery.DuplicateMemberships,delivery.InvalidMemberships
                    }));
                    using(var w=new BinaryWriter(File.Create(stem+".bin"))) {
                        foreach(float x in visible)w.Write(x);
                        foreach(float x in tin.HydrologyHeight)w.Write(x);
                        foreach(bool b in ocean)w.Write(b);
                        foreach(int label in labels)w.Write(label==conn.PrimaryRetainedComponent);
                        foreach(bool b in conn.OceanMask)w.Write(b);
                        foreach(double x in tin.LocalArea)w.Write(x);
                        foreach(double x in tin.AccumulatedRunoff)w.Write(x);
                        for(int i=0;i<tin.TriangleCount;i++) {
                            var p=tin.ParcelDestinations[i];
                            w.Write(tin.IsOcean(tin.Centroid(i))?-1:(int)p.Termination);
                            w.Write(p.Point.Triangle);
                            w.Write(p.Termination is TinTermination.TrueClosedBasin or TinTermination.TinyNoiseDepression
                                ?basins.Find(p.Point)?.Id??-1:-1);
                        }
                    }
                    using(var bfile=File.CreateText(stem+".basins"))
                    foreach(var b in basins.Basins) {
                        // Integrate area and positive depth over sublevel part of member facets.
                        double a=0,vol=0;
                        if(b.HasEscape)foreach(int t in b.MemberTriangles) {
                            double x=b.SpillElevation-tin.HydrologyHeight[mesh.Triangles[3*t]],
                                y=b.SpillElevation-tin.HydrologyHeight[mesh.Triangles[3*t+1]],
                                z=b.SpillElevation-tin.HydrologyHeight[mesh.Triangles[3*t+2]];
                            if(x<y)(x,y)=(y,x); if(x<z)(x,z)=(z,x); if(y<z)(y,z)=(z,y);
                            double area=tin.LocalArea[t];
                            if(x<=0)continue;
                            if(y<=0){double f=x*x/((x-y)*(x-z));a+=area*f;vol+=area*f*x/3;}
                            else {double f=z>=0?0:z*z/((z-x)*(z-y));a+=area*(1-f);vol+=area*(x+y+z-f*z)/3;}
                        }
                        bfile.WriteLine($"{b.Id},{b.ParentBasinId},{b.MaximumDepth},{b.SpillElevation},{a},{vol},{(b.NumericalShelf?1:0)}");
                    }
                    using(var paths=File.CreateText(stem+".paths"))
                    foreach(var n in tin.Networks) {
                        paths.Write($"{n.JunctionNetwork} {(int)n.Termination} {n.Length} {n.SourceTriangle}");
                        foreach(var p in n.Centreline)paths.Write($" {p.x} {p.y} {p.z}");
                        paths.WriteLine();
                    }
                    Console.WriteLine($"{stem} {total:F2}s basins={basins.Basins.Count} streams={tin.Networks.Count} unresolved={delivery.Unresolved:F4}");
                }
            }
        }
    }
    static IEnumerable<int> Adjacent(GeodesicHydrologyTopology t,int i) {
        for(int k=0;k<t.NeighborCounts[i];k++)yield return t.Neighbors6[i*6+k];
    }
}
