using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
public sealed partial class GeodesicRiverSystem {
    class Owner {
        public int DerivedVisualSeed;
        public GeodesicRiverShoreline RiverShoreline;
        public GeodesicOceanConnectivity OceanConnectivity;
        public IcosphereDirectionMapping GeodesicCurrentRenderMapping;
        public float BasePlanetRadius=8;
        public bool enableOcean=true,enableGeodesicRivers=true,generateHydrologicalLakes=true;
    }
    Owner planet=new();
    float surfaceOffset=.0003f,widthAtThreshold=.0006f,maximumWidthMultiplier=6,majorRiverThreshold=64,riverFlowThreshold;
    int visibleReaches;
    double meanCellArea;
    Color riverColor=Color.cyan;
    bool integrateTinLakeRivers=true,collectDelivery=true,drawRawTrianglePaths=false,logDrainageDelivery=false;
    Mesh sourceTerrainMesh;
    Mesh Instantiate(Mesh m)=>m.Copy();
    GeodesicRiverTerrain terrain,corridorTerrain;
    GeodesicTinHydrology TinDrainage;
    TinHydrologyDiagnostics TinDiagnostics=>TinDrainage.Diagnostics;
    GeodesicTinLakeRouting TinLakeRouting;
    GeodesicTinLakeGeometry routingLakeGeometry,TinLakeGeometry;
    GeodesicTinBasins routingLakeBasins,TinLakeBasins;
    GeodesicTinLakeSediment lakeSediment;
    GeodesicTinLakeCrossings crossings;
    GeodesicTinSedimentCorridors SedimentCorridors;
    GeodesicDrainageDelivery DrainageDelivery;
    GeodesicHydrologyTopology carvingTopology,corridorTopology;
    GeodesicRiverVisibleGradeAudit VisibleGradeAudit=new();
    int[] deliveryOceanComponentByVertex;
    float[] routingHeights;
    int DeliveryOceanComponent(TinPoint p)=>GeodesicVisibleHydrology.OceanComponentAt(TinDrainage,deliveryOceanComponentByVertex,p);
    int[] LabelOceanComponents(Owner o,GeodesicHydrologyTopology t,bool[] m)=>GeodesicVisibleHydrology.LabelRetainedComponents(t,m,o.GeodesicCurrentRenderMapping,o.OceanConnectivity);
    bool PresentationCentrelineValid(Vector3[] p)=>terrain.IsCentrelineValid(p,TinDrainage.Epsilon,TinDrainage.VisibleBumpTolerance);
    void RecordPresentationColour(List<Color> c,bool major,int count){}
    void RecordRiverColour(string s,int a,int b){}
    void ObservePresentationBreak(GeodesicDrainageDelivery d,int i,byte reason){}
    void CaptureRejectedPath(int i,Vector3[] p,RiverDebugRejection reason){}
}

public sealed partial class GeodesicRiverSystem {
    static string Hash(params Array[] items) {
        using var sha=System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        void Add<T>(T[] data) where T:struct=>sha.AppendData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(data.AsSpan()));
        foreach(var item in items)switch(item) {
            case float[] f:Add(f);break;
            case double[] d:Add(d);break;
            case int[] i:Add(i);break;
            case bool[] b:Add(b);break;
            case Vector3[] v:Add(v);break;
            default:throw new InvalidDataException();
        }
        return Convert.ToHexString(sha.GetHashAndReset());
    }
    static string XYZ(Vector3 v)=>$"{v.x:R},{v.y:R},{v.z:R}";
    internal void Screen(Study.World w,Study.Trial trial,float cells,string stem) {
        var surface=trial.surface;
        meanCellArea=w.mean;riverFlowThreshold=cells;
        planet.OceanConnectivity=w.conn;
        planet.DerivedVisualSeed=PlanetSeedUtility.DeriveSeed(w.seed,PlanetSeedDomain.SurfaceVisuals,2);
        planet.GeodesicCurrentRenderMapping=w.map;
        planet.RiverShoreline=new GeodesicRiverShoreline(w.sim,w.conn,w.shell,w.sea,true);
        carvingTopology=corridorTopology=w.top;
        deliveryOceanComponentByVertex=w.labels;
        sourceTerrainMesh=new Mesh{vertices=surface,triangles=w.mesh.Triangles};
        var t=TinDrainage=w.Solve(surface,cells);
        routingHeights=t.HydrologyHeight;
        if(!routingHeights.SequenceEqual(t.VisibleHeight))throw new InvalidDataException("routing mismatch");
        terrain=new GeodesicRiverTerrain(w.mesh,surface,routingHeights,true);
        var basins=routingLakeBasins=GeodesicTinBasins.Build(t,0,0);
        using(var file=File.CreateText(stem+".basin"))
        foreach(var b in basins.Basins) {
            int[] ids=b.MemberTriangles.SelectMany(j=>Enumerable.Range(0,3).Select(k=>w.mesh.Triangles[3*j+k])).Distinct().ToArray();
            // The identical clipped integral follows from identical membership, areas, heights and spill.
            var hash=Hash(b.MemberTriangles.ToArray(),ids,ids.Select(i=>surface[i]).ToArray(),b.MemberTriangles.Select(j=>t.LocalArea[j]).ToArray());
            file.WriteLine($"{b.Id},{b.ParentBasinId},{b.FloorElevation:R},{b.SpillElevation:R},{b.DownstreamVertex},{b.DownstreamTriangle},{b.Spill?.Triangle},{b.Spill?.A},{b.Spill?.B},{b.Spill?.C},{b.Area:R},{hash}");
        }
        using(var log=File.CreateText(stem+".trace"))
        foreach(var b in trial.edits) {
            var path=t.Trace(b.Floor,out var term);
            bool ok=path.Length>1&&t.Validate(path)&&t.Height(path[^1])<b.SpillElevation-2e-6&&
                term is TinTermination.OceanCoast or TinTermination.TrueClosedBasin or TinTermination.TinyNoiseDepression;
            log.WriteLine($"{b.Id},{ok},{term},{path.Length},{b.FloorElevation},{b.SpillElevation},{routingHeights[b.Id]},{t.Height(path[^1])},{path[^1].Triangle}");
        }
        var geo=routingLakeGeometry=GeodesicTinLakeGeometry.Build(t,basins);
        var lakes=TinLakeRouting=GeodesicTinLakeRouting.Build(t,basins,geo,ResolvedDrainageAreaThreshold);
        int[] first=Enumerable.Repeat(-1,t.TriangleCount).ToArray();
        using(var file=File.CreateText(stem+".lake"))
        foreach(var l in lakes.Lakes) {
            foreach(int i in l.DirectParcels)first[i]=l.BasinId;
            file.WriteLine($"{l.BasinId},{l.DownstreamLakeId},{l.Terminal},{l.Discharge:R},{Hash(l.ContributingParcels.Order().ToArray())},{l.JoinNetwork},{l.OutletTermination},{l.OutletPath.Length}");
        }
        int primary=w.conn.PrimaryRetainedComponent;
        GeodesicDrainageDelivery Analyze(string stage,GeodesicTinSedimentCorridors corridors=null) {
            using var log=File.CreateText(stem+"."+stage);
            return GeodesicDrainageDelivery.Analyze(t,basins,lakes.Lakes,lakes.RiverReaches,false,DeliveryOceanComponent,
                primary,corridors?.Connections,(i,o,a,q)=>{
                    log.WriteLine($"{i},{first[i]},{o.Destination},{o.TerminalId},{o.TerminalLakeId},{o.OceanComponent},{o.ViaCorridor},{a:R},{XYZ(t.Direction(t.Centroid(i)))}");
                });
        }
        var before=Analyze("before");
        var plan=SedimentCorridors=GeodesicTinSedimentCorridors.Build(t,w.top,basins,geo,lakes,before,DeliveryOceanComponent,
            primary,8,2*ResolvedDrainageAreaThreshold,fitShore:FitSupplementalShore);
        var selected=plan.Connections.Values.ToArray();
        var proposed=Analyze("proposed",plan);
        double run=selected.Sum(c=>c.Runoff),tol=before.Tolerance;
        var errors=new List<string>();
        void Require(bool ok,string s){if(!ok)errors.Add(s);}
        var f=proposed;
        Require(f.CycleNodes==0,"cycles");Require(f.InvalidMemberships==0,"invalid");Require(f.DuplicateMemberships==0,"duplicate");
        Require(Math.Abs(f.Residual)<=tol,"residual");
        Require(Math.Abs(f.TotalRunoff-before.TotalRunoff)<=tol,"total");
        Require(Math.Abs(f.CorridorOcean-run)<=tol,"corridor");
        Require(f.PrimaryOcean>=before.PrimaryOcean-tol,"primary");Require(f.SecondaryOcean>=before.SecondaryOcean-tol,"secondary");
        double oceanError=f.PrimaryOcean+f.SecondaryOcean-before.PrimaryOcean-before.SecondaryOcean-run;
        double inlandError=before.InlandClosed-f.InlandClosed-run;
        Require(Math.Abs(oceanError)<=tol,"oceanDelta");Require(Math.Abs(inlandError)<=tol,"inlandDelta");
        var final=DrainageDelivery=plan.Verify(proposed);
        if(selected.Length>0&&(errors.Count>0)!=(plan.Failure!=null))throw new InvalidDataException("predicate drift");
        TinLakeBasins=basins.WithVisibility(.05f,0);
        TinLakeGeometry=GeodesicTinLakeGeometry.Build(t,TinLakeBasins);
        lakeSediment=new GeodesicTinLakeSediment(t,geo,TinLakeGeometry);
        var baseMesh=BuildCorridorSurface()??sourceTerrainMesh;
        var bed=lakeSediment.BuildSurface(baseMesh)??baseMesh;
        var vertices=new List<Vector3>();var indices=new List<int>();
        BeginOutletAudit();
        Draw(vertices,indices,new());
        CompleteOutletAudit();
        VisibleGradeAudit.Resolve(8);
        var audit=OutletAudit;
        byte[] Snapshot(GeodesicRiverOutletAudit a) {
            using var stream=new MemoryStream();
            using(var writer=new BinaryWriter(stream))a.WritePresentation(writer);
            return stream.ToArray();
        }
        byte[] snapshot=Snapshot(audit);
        using var reader=new BinaryReader(new MemoryStream(snapshot));
        var restored=GeodesicRiverOutletAudit.ReadPresentation(reader,final,
            lakeSediment.Lakes.Keys.Select(id=>"bed:"+id).ToHashSet(),vertices.Count);
        if(!Snapshot(restored).SequenceEqual(snapshot))throw new InvalidDataException("outlet snapshot mismatch");
        using(var file=File.CreateText(stem+".source"))
        for(int i=0;i<t.Networks.Count;i++) {
            var n=t.Networks[i];
            var r=lakes.RiverReaches[i];
            var post=r.Changed||lakes.HasAddedDischarge(i)?lakes.Directions(r.Samples):n.Centreline;
            double length=0;
            for(int j=1;j<post.Length;j++)length+=GeodesicRiverVisibleGradeAudit.SurfaceDistance(post[j-1],post[j],8);
            file.WriteLine($"{n.SourceTriangle},{n.Length},{n.Centreline.Length},{r.ReceivingLakeId},{post.Length},{length},{audit.Centerlines("network:"+i).Any()}");
        }
        using(var file=File.CreateText(stem+".links"))
        foreach(var pair in audit.Results) {
            var x=pair.Value;var link=audit.Links[pair.Key];
            var n=pair.Key.StartsWith("network:")?t.Networks[int.Parse(pair.Key.Split(':')[1])]:null;
            file.WriteLine($"{x.Route},{link.Next},{x.State},{x.Reason},{x.Distance},{n?.SourceTriangle},{n?.Samples.Max(p=>t.AccumulatedRunoff[p.Triangle])},{link.End?.TerminalId}");
        }
        using(var file=File.CreateText(stem+".paths"))
        foreach(string key in audit.EmittedRoutes)foreach(var path in audit.Centerlines(key)) {
            file.Write(key);
            foreach(var p in path)file.Write(","+XYZ(p));
            file.WriteLine();
        }
        using(var file=File.CreateText(stem+".issues")) {
            foreach(int i in t.RoutingFailureTriangles)file.WriteLine("gap,"+i);
            foreach(var n in t.Networks.Where(n=>n.Termination==TinTermination.FlatRequiringRouting))file.WriteLine("flat,"+n.SourceTriangle);
            foreach(var s in VisibleGradeAudit.Samples.Where(s=>s.VisibleDeltaH>t.VisibleBumpTolerance))
                file.WriteLine($"climb,{s.SourceTriangle},{XYZ(s.Start)},{XYZ(s.End)},{s.VisibleDeltaH}");
            foreach(var p in lakeSediment.GeometryFailures)file.WriteLine($"bed,{p.Key},{p.Value}");
            foreach(var x in crossings.Failures)file.WriteLine("crossing,"+x);
        }
        using(var file=new BinaryWriter(File.Create(stem+".height")))
            foreach(var h in routingHeights)file.Write(h);
        if(stem.EndsWith("_A")) {
            using var mesh=new BinaryWriter(File.Create(stem+".mesh"));
            foreach(var d in w.mesh.UnitVertices){mesh.Write(d.x);mesh.Write(d.y);mesh.Write(d.z);}
        }
        var meta=new {
            w.seed,w.level,cells,w.sea,trialCount=trial.edits.Count,
            simulation=Hash(w.simRaw,w.sim.UnitCellAreas),marine=Hash(new[]{w.sea},w.conn.OceanMask,w.conn.PotentialLakeBasin,w.conn.ComponentId,w.shell.UnitVertices,w.shell.Triangles),
            mapping=Hash(w.ocean,w.labels),carved=Hash(w.frozen),input=Hash(surface),tin=Hash(routingHeights,t.AccumulatedRunoff,t.TriangleReceiver),
            corridorMesh=Hash(baseMesh.vertices),sediment=Hash(bed.vertices,bed.triangles),ribbon=Hash(vertices.ToArray(),indices.ToArray()),
            snapshot=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(snapshot)),
            raw=t.Networks.Sum(n=>n.Length),networks=t.Networks.Count,basins=basins.Basins.Count,lakes=lakes.Lakes.Count,lakes.FlowConservationErrors,
            retained=TinLakeGeometry.Bodies.Count,beds=lakeSediment.LakeCount,bedFailures=lakeSediment.GeometryFailures.Count,
            crossings.Gaps,crossings.LogicalConnections,crossings.MeanderedCrossings,
            t.VisibleBumpTolerance,t.Diagnostics.FlatTerminations,t.Diagnostics.HydrologyUphillSegments,
            radial=VisibleGradeAudit.Samples.Count(s=>s.CompletedRadialDeltaH>t.VisibleBumpTolerance),
            interpolated=VisibleGradeAudit.Samples.Count(s=>s.VisibleDeltaH>t.VisibleBumpTolerance),
            audit.Summary,selection=selected.Select(c=>c.BasinId),run,tol,errors,oceanError,inlandError,proposed.CorridorOcean,
            plan.Failure,verified=plan.Connections.Count,summaryPlan=plan.Summary(final,0).Split(" planningMs=")[0],
            final.Residual,final.TotalRunoff,final.DuplicateMemberships,final.InvalidMemberships,final.CycleNodes,final.Unresolved,
            final.InlandClosed,final.ExtractionAmbiguities,final.PrimaryOcean,final.SecondaryOcean
        };
        File.WriteAllText(stem+".json",System.Text.Json.JsonSerializer.Serialize(meta));
    }
}
