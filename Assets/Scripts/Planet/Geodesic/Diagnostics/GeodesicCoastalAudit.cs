using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Outcome = GeodesicDrainageDelivery.Outcome;
using Destination = GeodesicDrainageDelivery.Destination;
using OutletStatus = GeodesicRiverOutletAudit.Status;
using Stage = GeodesicCoastalTerrainAudit.Stage;
using Region = GeodesicCoastalTerrainAudit.Region;

internal static class GeodesicCoastalAudit
{
    internal sealed class Terminal
    {
        internal Outcome End;
        internal GeodesicRiverOutletAudit.Result Contact;
        internal double Area, Runoff;
        internal int Parcels;
        internal bool InNetwork, ConflictingOutcomes;
        internal List<int> SourceTriangles;
    }

    internal sealed class Drainage
    {
        internal readonly Dictionary<string, Terminal> Terminals = new Dictionary<string, Terminal>(StringComparer.Ordinal);
        internal double TotalArea, TotalRunoff, OceanArea, OceanRunoff, CaptureMilliseconds;
        internal bool Replayed, HasContactAudit;
        internal readonly byte[] SourceOutcomes;
        private readonly GeodesicTinHydrology sourceTin;
        private readonly Dictionary<string, TerminalSite> sites = new Dictionary<string, TerminalSite>(StringComparer.Ordinal);

        internal Drainage(GeodesicRiverOutletAudit audit, GeodesicTinHydrology sourceTin)
        {
            this.sourceTin = sourceTin;
            if (sourceTin != null) SourceOutcomes = new byte[sourceTin.TriangleCount];
            if (audit == null) return;
            HasContactAudit = true;
            foreach (var route in audit.Links)
            {
                var link = route.Value;
                if (link.Next != null || !Ocean(link.End) || !audit.Results.TryGetValue(route.Key, out var contact)) continue;
                var terminal = At(link.End);
                // A verified mouth takes precedence if two emitted routes share this physical terminal.
                if (terminal.Contact == null || contact.State == OutletStatus.Contact ||
                    terminal.Contact.State != OutletStatus.Contact && contact.State == OutletStatus.Gap)
                    terminal.Contact = contact;
            }
        }

        internal void ObserveParcel(int triangle, Outcome end, double area, double runoff)
        {
            if (SourceOutcomes != null)
            {
                var raw = sourceTin.ParcelDestinations[triangle];
                byte evidence = GeodesicCoastalAuditResult.ParcelSampled;
                if (raw.Termination == TinTermination.OceanCoast && sourceTin.IsRetainedOceanBoundary(raw.Point))
                    evidence |= GeodesicCoastalAuditResult.RawTinOcean;
                if (Ocean(end)) evidence |= GeodesicCoastalAuditResult.LogicalOcean;
                if (end.ViaCorridor) evidence |= GeodesicCoastalAuditResult.ViaCorridor;
                if (end.ViaLake) evidence |= GeodesicCoastalAuditResult.ViaLake;
                if (end.Destination == Destination.InlandClosed) evidence |= GeodesicCoastalAuditResult.LogicalClosed;
                SourceOutcomes[triangle] = evidence;
            }
            if (Ocean(end))
            {
                OceanArea += area;
                OceanRunoff += runoff;
                if (!Terminals.ContainsKey(end.TerminalId)) return;
            }
            var terminal = At(end);
            terminal.Area += area;
            terminal.Runoff += runoff;
            terminal.Parcels++;
        }

        internal void ObserveNetwork(Outcome end, int sourceTriangle)
        {
            if (Ocean(end)) return;
            var terminal = At(end);
            terminal.InNetwork = true;
            if (SourceOutcomes != null) (terminal.SourceTriangles ??= new List<int>()).Add(sourceTriangle);
        }

        private Terminal At(Outcome end)
        {
            string key = Key(end);
            if (!Terminals.TryGetValue(key, out var terminal))
                Terminals.Add(key, terminal = new Terminal { End = end });
            else if (!Ocean(end) && terminal.End.Destination != end.Destination)
            {
                terminal.ConflictingOutcomes = true;
                if (end.Destination == Destination.Unresolved) terminal.End = end;
            }
            return terminal;
        }

        private static string Key(Outcome end) => Ocean(end) ? end.TerminalId : end.Basin != null ? "basin:" + end.Basin.Id :
            end.Point.HasValue ? end.TerminalId.Substring(end.TerminalId.IndexOf(':') + 1) : "unknown:" + end.Type;

        internal void DescribeTerminals(IEnumerable<TerminalSite> located)
        {
            foreach (var site in located) sites[Key(site.Terminal.End)] = site;
        }

        internal string Describe(Outcome end, float sea) =>
            end != null && sites.TryGetValue(Key(end), out var site) ? TerminalDetails(site, sea) : null;
    }

    internal sealed class TerminalSite
    {
        internal Terminal Terminal;
        internal Region Region;
        internal Vector3 Position;
        internal double RoutingRadius, TerrainRadius, FinalSampleRadius;
        internal float Distance = float.PositiveInfinity, PrimaryDistance = float.PositiveInfinity;
        internal float Crest = float.PositiveInfinity, PrimaryCrest = float.PositiveInfinity;
        internal int PrimaryEdges = int.MaxValue;
        internal bool Infilled, Carved, WetLand, MaskDisagreement, FacetAmbiguous, RadialOnly;
        internal string Category, Corridor;
    }

    internal static float[] Radii(Vector3[] positions)
    {
        var radii = new float[positions.Length];
        for (int v = 0; v < radii.Length; v++) radii[v] = positions[v].magnitude;
        return radii;
    }

    internal static GeodesicCoastalOverlayView Run(PlanetGenerator planet, IcosphereRenderGeometry geometry,
        IcosphereDirectionMapping mapping, IcosphereRenderGeometry ocean, float[] displaced, float[] infilled, float[] corrected,
        Vector3[] basePositions, GeodesicRiverSystem rivers, bool restoredPhysical)
    {
        var watch = Stopwatch.StartNew();
        var settings = planet.CoastalAuditSettings;
        var carved = Radii(basePositions);
        var corridorEdits = rivers?.SedimentCorridors?.Elevations;
        var corridorSurface = (float[])carved.Clone();
        if (corridorEdits != null)
            foreach (var edit in corridorEdits)
                corridorSurface[edit.Key] = (geometry.UnitVertices[edit.Key] * edit.Value).magnitude;
        var sediment = (float[])corridorSurface.Clone();
        rivers?.SampleCoastalLakeSediment(sediment);

        var survey = new GeodesicCoastalTerrainAudit(planet, geometry, mapping, ocean, displaced, infilled, corrected, carved, corridorSurface, sediment);
        var pre = survey.Survey(displaced);
        var postInfill = displaced == infilled ? pre : survey.Survey(infilled);
        var postCorrection = corrected == infilled ? postInfill : survey.Survey(corrected);
        var postCarve = corrected.SequenceEqual(carved) ? postCorrection : survey.Survey(carved);
        var postCorridors = carved.SequenceEqual(corridorSurface) ? postCarve : survey.Survey(corridorSurface);
        var final = corridorSurface.SequenceEqual(sediment) ? postCorridors : survey.Survey(sediment);
        survey.MeasureRoutes(final);
        foreach (var stage in new[] { pre, postInfill, postCorrection, postCarve, postCorridors, final }.Distinct())
            survey.MeasureRegions(stage);

        var tin = rivers?.TinDrainage;
        var productionOcean = tin == null ? planet.ConditionedOceanMask ??
            planet.MapGeodesicRenderOcean(survey.Graph, basePositions, mapping) : null;
        var authority = planet.OceanConnectivity;
        bool TinOcean(int vertex) => tin != null ? tin.BasinVertexRetained(vertex) : productionOcean[vertex];
        bool CellOcean(int vertex) => authority.OceanMask[survey.Cells[vertex]];
        var disagreement = new bool[geometry.VertexCount];
        int wetTinLand = 0, wetCellLand = 0, connectedTinLand = 0, connectedCellLand = 0, wetTinWithoutConnection = 0, dryTinOcean = 0;
        double connectedTinLandArea = 0d, connectedCellLandArea = 0d, isolatedTinOceanArea = 0d, dryTinOceanArea = 0d;
        for (int v = 0; v < disagreement.Length; v++)
        {
            bool wet = survey.Submerged(sediment[v]);
            bool connected = final.Labels[v] == GeodesicCoastalTerrainAudit.Connected;
            bool tinOcean = TinOcean(v), simulationOcean = CellOcean(v);
            if (wet && !tinOcean) wetTinLand++;
            if (wet && !simulationOcean) wetCellLand++;
            if (connected && !tinOcean) { connectedTinLand++; connectedTinLandArea += survey.Area(v); }
            if (connected && !simulationOcean) { connectedCellLand++; connectedCellLandArea += survey.Area(v); }
            if (final.Seeds > 0 && wet && tinOcean && !connected) { wetTinWithoutConnection++; isolatedTinOceanArea += survey.Area(v); }
            bool dryOutsideTolerance = sediment[v] > survey.Sea + survey.Tolerance;
            if (dryOutsideTolerance && tinOcean) { dryTinOcean++; dryTinOceanArea += survey.Area(v); }
            disagreement[v] = connected && (!tinOcean || !simulationOcean) ||
                tinOcean && (dryOutsideTolerance || final.Seeds > 0 && wet && !connected);
            FlagRegion(pre, v);
            FlagRegion(final, v);
        }

        var drainage = rivers?.CoastalAuditDrainage;
        var sites = new List<TerminalSite>();
        if (drainage != null && tin != null)
        {
            foreach (var terminal in drainage.Terminals.Values)
                if (!Ocean(terminal.End))
                    sites.Add(LocateTerminal(terminal, tin, survey, pre, postInfill, postCorrection, postCarve, final, rivers.SedimentCorridors, settings));
            drainage.DescribeTerminals(sites);
        }

        var limits = planet.basinInfillLimits.Normalized();
        Log($"setup schema=1 seaRadius={survey.Sea:R} seaMode={planet.geodesicSeaLevelControlMode} radius={survey.Radius:R} simL={planet.GeodesicTopology.SubdivisionLevel} renderL={geometry.SubdivisionLevel} oceanL={ocean.SubdivisionLevel} oceanEnabled={planet.enableOcean} excludeSeas={planet.excludeSmallDisconnectedSeas} minimumOceanFraction={authority.MinimumAreaFraction:R} retainedSeas={authority.RetainedComponents} primarySea={authority.PrimaryRetainedComponent}");
        Log($"settings infill={planet.infillExcludedInlandBasins} infillAreaCap={limits.totalArea:R} infillLiftCap={limits.liftFraction:R} infillGradeCap={limits.transitionGrade:R} inlandUplift={planet.inlandElevationMagnitude:R} carving={planet.enableTerminationValleyCarving} carvePasses={planet.valleyCarvingPasses} carveDepth={planet.maximumValleyCarveDepth:R} carveWidth={planet.valleyCarveWidth:R} carveRunoff={planet.minimumValleyCarveRunoff:R} hydrology={planet.hydrologyTerrainMode} tinFilter={rivers?.TinDiagnostics?.FilterStrength} rivers={planet.enableGeodesicRivers} riverThreshold={rivers?.riverFlowThreshold} lakes={planet.generateHydrologicalLakes} lakeIntegration={rivers?.integrateTinLakeRivers} lakeDepth={planet.minimumLakeDepth:R} lakeAreaFraction={planet.minimumLakeBasinAreaFraction:R}");
        Log($"provenance physical={(restoredPhysical ? "restored" : "generated")} {rivers?.CoastalAuditCacheState ?? "hydrology=unavailable"} parcelSource={(drainage == null ? "unavailable" : drainage.Replayed ? "observational-replay" : "available-traces")} displacedHash={GeodesicGenerationFingerprint.Heights(displaced)} oceanMaskHash={GeodesicGenerationFingerprint.Mask(planet.GeodesicOceanMaskData)}");
        Log($"method=render-vertices wetTolerance={survey.Tolerance:R} areaDenominator=4piBaseRadiusSquared stageCoastDistanceReference=final maximumDiameterPercentOfRadius={settings.maximumDiameterPercent:R} maximumPrimaryOceanEdges={settings.maximumPrimaryOceanEdges} candidateWindow={(HasWindow(settings) ? "configured" : "distribution-only")}");
        LogStage("displaced", pre, survey, settings, Log);
        LogStage("after-infill", postInfill, survey, settings, Log);
        LogStage("after-coastal-correction", postCorrection, survey, settings, Log);
        LogStage("after-carving", postCarve, survey, settings, Log);
        LogStage("after-corridors", postCorridors, survey, settings, Log);
        LogStage("after-sediment", final, survey, settings, Log);
        var infillEdits = LogEdits("infill", pre, postInfill, survey, Log);
        var coastalEdits = LogEdits("coastal-correction", postInfill, postCorrection, survey, Log);
        var carvingEdits = LogEdits("carving", postCorrection, postCarve, survey, Log);
        var corridorChanges = LogEdits("corridors", postCarve, postCorridors, survey, Log);
        var lakeBedEdits = LogEdits("converted-lake-beds", postCorridors, final, survey, Log);
        Log($"classification submergedTinLand={wetTinLand} submergedSimulationLand={wetCellLand} connectedTinLand={connectedTinLand} connectedTinLandArea={connectedTinLandArea:G9} connectedSimulationLand={connectedCellLand} connectedSimulationLandArea={connectedCellLandArea:G9} unconnectedWetTinOcean={wetTinWithoutConnection} unconnectedWetTinOceanArea={isolatedTinOceanArea:G9} dryTinOcean={dryTinOcean} dryTinOceanArea={dryTinOceanArea:G9} sampledVertices={geometry.VertexCount} witnessAvailable={final.Seeds > 0}");
        Log($"corridorLinks planAvailable={rivers?.SedimentCorridors != null} candidates={rivers?.SedimentCorridors?.CandidateCount ?? 0} accepted={rivers?.SedimentCorridors?.Connections.Count ?? 0} editVertices={corridorEdits?.Count ?? 0} shoreOnly={rivers?.SedimentCorridors?.Connections.Values.Count(c => c.ShorePath != null) ?? 0}");
        if (rivers?.SedimentCorridors != null)
            LogCorridors(rivers.SedimentCorridors, carved, corridorSurface, survey, Log);
        LogRegions(final, survey, settings, Log);
        LogTerminals(drainage, sites, survey, Log);
        var view = BuildOverlays();
        if (planet.CaptureCoastalAuditResult != null)
        {
            var report = new GeodesicCoastalAuditResult
            {
                seed = planet.randomSeed, radius = survey.Radius, sea = survey.Sea,
                renderSubdivision = geometry.SubdivisionLevel, simulationSubdivision = planet.GeodesicTopology.SubdivisionLevel,
                displacedHash = GeodesicGenerationFingerprint.Heights(displaced),
                topologyHash = GeodesicGenerationFingerprint.Positions(geometry.UnitVertices) + ":" + GeodesicGenerationFingerprint.Indices(geometry.Triangles),
                oceanMaskHash = GeodesicGenerationFingerprint.Mask(planet.GeodesicOceanMaskData),
                cacheProvenance = (restoredPhysical ? "physical=restored " : "physical=generated ") + (rivers?.CoastalAuditCacheState ?? "hydrology=unavailable"),
                drainageAvailable = drainage != null, renderedContactAvailable = drainage?.HasContactAudit == true,
                parcelReplay = drainage?.Replayed == true, parcelAccountingMs = drainage?.CaptureMilliseconds ?? 0d,
                totalCatchment = drainage?.TotalArea ?? 0d, totalRunoff = drainage?.TotalRunoff ?? 0d,
                connectedTinLand = connectedTinLand, connectedSimulationLand = connectedCellLand,
                isolatedTinOcean = wetTinWithoutConnection, dryTinOcean = dryTinOcean,
                connectedTinLandArea = connectedTinLandArea, connectedSimulationLandArea = connectedCellLandArea,
                isolatedTinOceanArea = isolatedTinOceanArea, dryTinOceanArea = dryTinOceanArea,
                infill = infillEdits, coastalCorrection = coastalEdits, carving = carvingEdits, corridors = corridorChanges, convertedLakeBeds = lakeBedEdits,
                coastalMode = planet.CoastalCorrection.mode.ToString(),
                coastalSkipReason = planet.CoastalCorrectionResult?.Unavailable,
                coastalCorrectionMs = planet.CoastalCorrectionResult?.Milliseconds ?? 0d,
                coastalSites = planet.CoastalCorrectionResult?.Sites.ToArray() ?? Array.Empty<GeodesicCoastalCorrection.Site>(),
                retainedInlandSeas = Math.Max(0, authority.RetainedComponents - 1),
                correctionConnectedWaterChanges = planet.CoastalCorrectionResult?.ConnectedWaterChanges ?? 0,
                correctionProtectedPocketChanges = planet.CoastalCorrectionResult?.ProtectedPocketChanges ?? 0,
                correctionProposedNewIsolated = planet.CoastalCorrectionResult?.NewIsolatedComponents ?? 0,
                corridorCandidates = rivers?.SedimentCorridors?.CandidateCount ?? 0,
                corridorConnections = rivers?.SedimentCorridors?.Connections.Count ?? 0,
                sourceOutcomes = drainage?.SourceOutcomes ?? Array.Empty<byte>(),
                terminals = GeodesicCoastalAuditResult.Terminals(drainage, sites, survey.Sea)
            };
            report.stages = new[]
            {
                ExportStage("displaced", pre), ExportStage("after-infill", postInfill),
                ExportStage("after-coastal-correction", postCorrection), ExportStage("after-carving", postCarve),
                ExportStage("after-corridors", postCorridors), ExportStage("after-sediment", final)
            };
#if UNITY_EDITOR
            if (planet.CaptureGlobalTerrainAudit)
                report.globalTerrain = GeodesicGlobalTerrainAudit.Run(planet, geometry, mapping, survey, rivers, report.terminals,
                    displaced, infilled, corrected, carved, corridorSurface, final, TinOcean);
#endif
            report.auditMs = watch.Elapsed.TotalMilliseconds + report.parcelAccountingMs;
            planet.CaptureCoastalAuditResult(report);
        }
        Log($"completed analysisAndOverlayMs={watch.Elapsed.TotalMilliseconds:F1} parcelAccountingMs={Number(drainage?.CaptureMilliseconds ?? double.NaN)}");
        return view;

        void FlagRegion(Stage stage, int vertex)
        {
            int label = stage.Labels[vertex];
            if (label < 0) return;
            var region = stage.Regions[label];
            region.HasSimulationBasin |= authority.PotentialLakeBasin[survey.Cells[vertex]];
            region.Infilled |= Edited(displaced, infilled, vertex) != 0;
            region.Carved |= Edited(corrected, carved, vertex) != 0;
            region.CorridorEdited |= Edited(carved, corridorSurface, vertex) != 0;
        }

        GeodesicCoastalAuditResult.Surface ExportStage(string name, Stage stage) =>
            GeodesicCoastalAuditResult.Surface.From(name, stage, survey, authority, displaced, infilled,
                name == "after-sediment" && drainage != null);

        int Edited(float[] before, float[] after, int vertex)
        {
            float delta = after[vertex] - before[vertex];
            return delta > survey.Tolerance ? 1 : delta < -survey.Tolerance ? -1 : 0;
        }

        GeodesicCoastalOverlayView BuildOverlays()
        {
            if (settings.overlays == GeodesicCoastalOverlay.None) return null;
            Shader shader = Shader.Find("SimulaVit/GeodesicVertexColorURP");
            if (shader == null) { Log($"overlays=unavailable reason=missing-shader"); return null; }
            var overlays = new GeodesicCoastalOverlayView(planet, shader, settings.overlays);
            try
            {
                if (final.Seeds > 0)
                    overlays.Terrain(GeodesicCoastalOverlay.Isolated, survey.Graph, sediment, v => final.Labels[v] >= 0 ? 1 : 0, survey.Sea);
                overlays.Terrain(GeodesicCoastalOverlay.Classification, survey.Graph, sediment, v => disagreement[v] ? 1 : 0, survey.Sea);
                overlays.Terrain(GeodesicCoastalOverlay.Infill, survey.Graph, sediment, v => Math.Abs(Edited(displaced, infilled, v)));
                overlays.Terrain(GeodesicCoastalOverlay.Carving, survey.Graph, sediment, v => Math.Abs(Edited(corrected, carved, v)));
                overlays.Terrain(GeodesicCoastalOverlay.CoastalFill, survey.Graph, sediment, v => Edited(infilled, corrected, v) > 0 ? 1 : 0);
                overlays.Terrain(GeodesicCoastalOverlay.CoastalCut, survey.Graph, sediment, v => Edited(infilled, corrected, v) < 0 ? 1 : 0);
                overlays.Terrain(GeodesicCoastalOverlay.Corridors, survey.Graph, sediment, v => Edited(carved, corridorSurface, v));
                overlays.Markers(GeodesicCoastalOverlay.Unresolved, sites.Where(s => s.Terminal.End.Destination == Destination.Unresolved)
                    .Select(s => s.Position).Where(p => p.sqrMagnitude > 0f), geometry.SubdivisionLevel, survey.Sea);
                if (drainage != null)
                    overlays.Markers(GeodesicCoastalOverlay.MissingContact, drainage.Terminals.Values
                        .Where(IsGap).Select(t => t.Contact.Expected ?? t.Contact.End ?? t.Contact.Logical ?? Vector3.zero)
                        .Where(p => p.sqrMagnitude > 0f), geometry.SubdivisionLevel, survey.Sea);
                return overlays;
            }
            catch
            {
                overlays.Dispose();
                throw;
            }
        }

        void Log(FormattableString message) =>
            Debug.Log(FormattableString.Invariant($"[GeodesicCoastalAudit] seed={planet.randomSeed} {FormattableString.Invariant(message)}"), planet);
    }

    private static bool Ocean(Outcome end) => end.Destination == Destination.DirectOcean || end.Destination == Destination.OceanViaLakes;
    private static bool IsGap(Terminal terminal) => terminal.Contact?.State == OutletStatus.Gap;
    private static bool HasWindow(GeodesicCoastalAuditSettings settings) =>
        settings.maximumDiameterPercent > 0f && settings.maximumPrimaryOceanEdges > 0;
    private static bool Small(Region region, float radius, GeodesicCoastalAuditSettings settings) =>
        region.Diameter <= settings.maximumDiameterPercent * .01d * radius;
    private static bool Near(Region region, GeodesicCoastalAuditSettings settings) =>
        settings.maximumPrimaryOceanEdges > 0 && region.PrimaryEdges != int.MaxValue && region.PrimaryEdges <= settings.maximumPrimaryOceanEdges;
    private static bool InWindow(Region region, float radius, GeodesicCoastalAuditSettings settings) =>
        (settings.maximumDiameterPercent <= 0f || Small(region, radius, settings)) &&
        (settings.maximumPrimaryOceanEdges <= 0 || Near(region, settings));

    private static TerminalSite LocateTerminal(Terminal terminal, GeodesicTinHydrology tin, GeodesicCoastalTerrainAudit survey,
        Stage pre, Stage postInfill, Stage postCorrection, Stage postCarve, Stage final, GeodesicTinSedimentCorridors corridors,
        GeodesicCoastalAuditSettings settings)
    {
        var end = terminal.End;
        var site = new TerminalSite { Terminal = terminal, Category = "unknown-location" };
        int basin = end.Basin?.Id ?? end.TerminalVertex;
        site.Corridor = corridors == null ? "unavailable" : basin < 0 ? "no-basin-key" : corridors.AuditDecision(basin);
        if (!end.Point.HasValue) return site;
        TinPoint point = end.Point.Value;
        Vector3 direction = tin.Direction(point);
        site.RoutingRadius = tin.Height(point);
        site.TerrainRadius = tin.CompletedVisibleRadius(point);
        site.Position = direction * (float)site.TerrainRadius;
        bool editedFacet = false;
        int label = GeodesicCoastalTerrainAudit.Dry;
        bool labelConflict = false;
        for (int k = 0; k < 3; k++)
        {
            int v = tin.BasinVertex(point.Triangle, k);
            double weight = k == 0 ? point.A : k == 1 ? point.B : point.C;
            editedFacet |= final.Heights[v] != postCarve.Heights[v];
            if (weight <= 1e-10) continue;
            int current = final.Labels[v];
            if (current != GeodesicCoastalTerrainAudit.Dry)
            {
                labelConflict |= label != GeodesicCoastalTerrainAudit.Dry && label != current;
                label = current;
            }
            site.Infilled |= postInfill.Heights[v] - pre.Heights[v] > survey.Tolerance ||
                pre.Labels[v] >= 0 && pre.Regions[pre.Labels[v]].Infilled;
            site.Carved |= postCorrection.Heights[v] - postCarve.Heights[v] > survey.Tolerance;
        }
        // A changed facet is reconstructed from surveyed corners. A clipped sediment
        // bed may be smaller than this facet, so keep that sample separate from the TIN.
        site.FinalSampleRadius = editedFacet ? SampleFacet() : site.TerrainRadius;
        site.Position = direction * (float)site.FinalSampleRadius;
        bool wet = survey.Submerged((float)site.FinalSampleRadius);
        site.RadialOnly = !editedFacet && wet && tin.Height(point, visible: true) >= survey.Sea - survey.Tolerance;
        site.FacetAmbiguous = wet && (labelConflict || label == GeodesicCoastalTerrainAudit.Dry);
        site.WetLand = wet && !tin.IsOcean(point);
        site.MaskDisagreement = wet && !site.FacetAmbiguous &&
            (label == GeodesicCoastalTerrainAudit.Connected && !tin.IsOcean(point) ||
             label >= 0 && final.Seeds > 0 && tin.IsOcean(point));
        if (wet && !site.FacetAmbiguous && label >= 0 && final.Seeds > 0)
        {
            site.Region = final.Regions[label];
            site.Region.Terminals++;
            site.Region.Catchment += terminal.Area;
            site.Region.Runoff += terminal.Runoff;
            site.Region.NetworkTerminals += terminal.InNetwork ? 1 : 0;
            site.Infilled |= site.Region.Infilled;
            site.Carved |= site.Region.Carved;
        }
        for (int k = 0; k < 3; k++)
        {
            double weight = k == 0 ? point.A : k == 1 ? point.B : point.C;
            if (weight <= 1e-10) continue;
            int v = tin.BasinVertex(point.Triangle, k);
            float offset = survey.ArcDistance(direction, survey.Graph.CellDirections[v]);
            site.Distance = Math.Min(site.Distance, offset + survey.Distance[v]);
            site.PrimaryDistance = Math.Min(site.PrimaryDistance, offset + survey.PrimaryDistance[v]);
            int hops = survey.PrimaryHops[v];
            if (hops != int.MaxValue) site.PrimaryEdges = Math.Min(site.PrimaryEdges, hops + (weight < 1d - 1e-10 ? 1 : 0));
            site.Crest = Math.Min(site.Crest, Math.Max(survey.Crest[v], (float)site.FinalSampleRadius));
            site.PrimaryCrest = Math.Min(site.PrimaryCrest, Math.Max(survey.PrimaryCrest[v], (float)site.FinalSampleRadius));
        }
        bool largeInland = end.Destination == Destination.InlandClosed && HasWindow(settings) &&
            (site.Region != null ? site.Region.PrimaryEdges != int.MaxValue &&
                !Near(site.Region, settings) && !Small(site.Region, survey.Radius, settings) :
                site.PrimaryEdges != int.MaxValue && site.PrimaryEdges > settings.maximumPrimaryOceanEdges && end.Basin != null &&
                2d * Math.Sqrt(end.Basin.Area / Math.PI) > settings.maximumDiameterPercent * .01d * survey.Radius);
        site.Category = terminal.ConflictingOutcomes ? "mixed-delivery-evidence" :
            site.FacetAmbiguous && site.RadialOnly ? "radial-only-submergence" :
            site.FacetAmbiguous ? "facet-ambiguous" : site.MaskDisagreement ? "classification-witness" :
            site.Region != null && HasWindow(settings) && InWindow(site.Region, survey.Radius, settings)
                ? "coastal-depression-candidate" :
            largeInland ? "large-inland-basin" :
            site.Region != null ? "isolated-depression" :
            end.Destination == Destination.InlandClosed ? "other-closed-basin" :
            end.Type == nameof(TinTermination.RoutingFailure) || end.Type == nameof(TinTermination.FlatRequiringRouting)
                ? "unresolved-routing" : "unknown-cause";
        return site;

        double SampleFacet()
        {
            Vector3 a = Corner(0), b = Corner(1), c = Corner(2);
            Vector3 normal = Vector3.Cross(b - a, c - a);
            float denominator = Vector3.Dot(normal, direction);
            return Mathf.Abs(denominator) > 1e-12f ? Vector3.Dot(normal, a) / denominator : site.TerrainRadius;

            Vector3 Corner(int corner)
            {
                int vertex = tin.BasinVertex(point.Triangle, corner);
                return survey.Graph.CellDirections[vertex] * final.Heights[vertex];
            }
        }
    }

    private static void LogStage(string name, Stage stage, GeodesicCoastalTerrainAudit survey,
        GeodesicCoastalAuditSettings settings, Action<FormattableString> log)
    {
        double area = stage.Regions.Sum(r => r.Area), volume = stage.Regions.Sum(r => r.Volume);
        var near = stage.Regions.Where(r => Near(r, settings)).ToArray();
        bool measured = stage.Seeds > 0;
        string nearCount = settings.maximumPrimaryOceanEdges > 0 && measured && survey.HasPrimaryWitnesses
            ? near.Length.ToString() : "unavailable";
        log($"stage={name} wetVertices={stage.Wet} oceanConnectedVertices={stage.ConnectedVertices} retainedWaterWitnesses={stage.Seeds} primaryWaterWitnesses={stage.PrimarySeeds} regionKind={(measured ? "isolated" : "unseeded")} components={stage.Regions.Count} area={area:G9} areaPercentOfPlanet={100d * area / (4d * Math.PI * survey.Radius * survey.Radius):G7} volumeApprox={volume:G9} nearPrimaryComponents={nearCount} nearPrimaryArea={(nearCount == "unavailable" ? "unavailable" : Number(near.Sum(r => r.Area)))}");
    }

    private static GeodesicCoastalAuditResult.Edits LogEdits(string mechanism, Stage before, Stage after, GeodesicCoastalTerrainAudit survey,
        Action<FormattableString> log)
    {
        int raised = 0, lowered = 0, newlyWet = 0, newlyDry = 0;
        double raisedArea = 0d, loweredArea = 0d, fill = 0d, cut = 0d, newWetArea = 0d, newDryArea = 0d;
        float maxRaise = 0f, maxLower = 0f;
        var touched = new HashSet<int>();
        var surviving = new HashSet<int>();
        var newComponents = new HashSet<int>(Enumerable.Range(0, after.Regions.Count));
        bool match = before.Seeds > 0 && after.Seeds > 0;
        for (int v = 0; v < survey.Graph.CellCount; v++)
        {
            float delta = after.Heights[v] - before.Heights[v];
            double area = survey.Area(v);
            int oldLabel = before.Labels[v], newLabel = after.Labels[v];
            if (match && oldLabel >= 0)
            {
                if (Math.Abs(delta) > survey.Tolerance) touched.Add(oldLabel);
                if (newLabel >= 0) { surviving.Add(oldLabel); newComponents.Remove(newLabel); }
            }
            if (delta > survey.Tolerance) { raised++; raisedArea += area; fill += area * delta; maxRaise = Math.Max(maxRaise, delta); }
            else if (delta < -survey.Tolerance) { lowered++; loweredArea += area; cut -= area * delta; maxLower = Math.Max(maxLower, -delta); }
            bool wasWet = survey.Submerged(before.Heights[v]), nowWet = survey.Submerged(after.Heights[v]);
            if (!wasWet && nowWet) { newlyWet++; newWetArea += area; }
            if (wasWet && !nowWet) { newlyDry++; newDryArea += area; }
        }
        log($"edits={mechanism} raisedVertices={raised} loweredVertices={lowered} raisedArea={raisedArea:G9} loweredArea={loweredArea:G9} fillVolumeApprox={fill:G9} cutVolumeApprox={cut:G9} maxRaise={maxRaise:G7} maxCut={maxLower:G7} newlySubmergedVertices={newlyWet} newlySubmergedArea={newWetArea:G9} newlyDryVertices={newlyDry} newlyDryArea={newDryArea:G9} formerIsolatedTouched={(match ? touched.Count.ToString() : "unavailable")} formerIsolatedNoLongerIsolated={(match ? (before.Regions.Count - surviving.Count).ToString() : "unavailable")} isolatedWithoutPriorOverlap={(match ? newComponents.Count.ToString() : "unavailable")}");
        return new GeodesicCoastalAuditResult.Edits
        {
            raisedVertices = raised, loweredVertices = lowered, raisedArea = raisedArea, loweredArea = loweredArea,
            fillVolume = fill, cutVolume = cut, maxRaise = maxRaise, maxCut = maxLower,
            newlySubmergedArea = newWetArea, newlyDryArea = newDryArea,
            formerComponentsTouched = match ? touched.Count : -1,
            formerComponentsGone = match ? before.Regions.Count - surviving.Count : -1,
            newComponents = match ? newComponents.Count : -1
        };
    }

    private static void LogRegions(Stage final, GeodesicCoastalTerrainAudit survey, GeodesicCoastalAuditSettings settings, Action<FormattableString> log)
    {
        var regions = final.Regions;
        log($"distribution population={(final.Seeds > 0 ? "isolated" : "unseeded")} count={regions.Count} singleVertex={regions.Count(r => r.Vertices == 1)} quantiles=P10/P50/P90/max samples={Distribution(regions.Select(r => (double)r.Vertices))} area={Distribution(regions.Select(r => r.Area))} diameter={Distribution(regions.Select(r => r.Diameter))} depth={Distribution(regions.Select(r => (double)survey.Sea - r.Minimum))} primaryDistance={Distribution(regions.Select(r => (double)r.PrimaryDistance))} primaryEdges={Distribution(regions.Where(r => r.PrimaryEdges != int.MaxValue).Select(r => (double)r.PrimaryEdges))} primaryBarrierAboveSea={Distribution(regions.Select(r => Math.Max(0d, r.PrimaryCrest - survey.Sea)))} rimRelief={Distribution(regions.Select(r => (double)r.RimMax - r.RimMin))} upstreamArea={Distribution(regions.Select(r => r.Catchment))}");
        if (final.Seeds == 0) return;

        var screened = regions.Where(r => InWindow(r, survey.Radius, settings)).ToArray();
        if (HasWindow(settings) && final.PrimarySeeds > 0)
        {
            var inland = regions.Where(r => !Small(r, survey.Radius, settings) && !Near(r, settings)).ToArray();
            log($"geography localCoastal={screened.Length} localCoastalArea={screened.Sum(r => r.Area):G9} largeInland={inland.Length} largeInlandArea={inland.Sum(r => r.Area):G9} largeInlandCatchment={inland.Sum(r => r.Catchment):G9} largeInlandRetainedRunoff={inland.Sum(r => r.Runoff):G9} otherIsolated={regions.Count - screened.Length - inland.Length}");
            Rank("large-inland-by-footprint", inland, r => r.Area);
        }
        Rank(HasWindow(settings) ? "coastal-candidates-by-runoff" : "screened-terminal-regions-by-runoff",
            screened.Where(r => r.NetworkTerminals > 0), r => r.Runoff);
        Rank(HasWindow(settings) ? "coastal-candidates-by-footprint" : "screened-regions-by-footprint", screened, r => r.Area);

        void Rank(string name, IEnumerable<Region> source, Func<Region, double> metric)
        {
            int rank = 0;
            foreach (var region in source.OrderByDescending(metric).ThenBy(r => r.Floor).Take(10))
            {
                Vector3 p = survey.Graph.CellDirections[region.Floor];
                log($"regions={name} rank={++rank} floorVertex={region.Floor} direction=({p.x:G7},{p.y:G7},{p.z:G7}) samples={region.Vertices} area={region.Area:G9} equivalentDiameter={region.Diameter:G9} maxDepth={survey.Sea - region.Minimum:G7} meanRelativeElevation={region.WeightedRadius / region.Area - survey.Sea:G7} volumeApprox={region.Volume:G9} primaryEdges={Hops(region.PrimaryEdges)} primaryDistance={Number(region.PrimaryDistance)} anyOceanDistance={Number(region.Distance)} oceanCrest={Number(region.Crest)} primaryCrest={Number(region.PrimaryCrest)} primaryBarrierAboveSea={Number(Math.Max(0d, region.PrimaryCrest - survey.Sea))} barrierAboveFloor={Number(region.Crest - region.Minimum)} rimRelief={Number(region.RimMax - region.RimMin)} catchmentArea={region.Catchment:G9} runoff={region.Runoff:G9} terminals={region.Terminals} networkTerminals={region.NetworkTerminals} simulationExcludedBasin={region.HasSimulationBasin} infilled={region.Infilled} carved={region.Carved} corridorEdited={region.CorridorEdited}");
            }
        }
    }

    private static void LogTerminals(Drainage drainage, List<TerminalSite> sites, GeodesicCoastalTerrainAudit survey,
        Action<FormattableString> log)
    {
        if (drainage == null) { log($"terminals=unavailable"); return; }
        int unresolvedKnown = sites.Count(s => s.Terminal.End.Destination == Destination.Unresolved && s.Terminal.End.Point.HasValue);
        var unknown = sites.Where(s => !s.Terminal.End.Point.HasValue).ToArray();
        var mouths = drainage.Terminals.Values.Where(t => t.Contact != null).ToArray();
        log($"terminals distinctLocated={sites.Count - unknown.Length} networkLocated={sites.Count(s => s.Terminal.InNetwork && s.Terminal.End.Point.HasValue)} unresolvedLocated={unresolvedKnown} closedLocated={sites.Count - unknown.Length - unresolvedKnown} isolatedLocated={sites.Count(s => s.Region != null)} unresolvedInIsolated={sites.Count(s => s.Region != null && s.Terminal.End.Destination == Destination.Unresolved)} classificationWitnesses={sites.Count(s => s.MaskDisagreement)} unresolvedWithClassificationWitness={sites.Count(s => s.MaskDisagreement && s.Terminal.End.Destination == Destination.Unresolved)} facetAmbiguous={sites.Count(s => s.FacetAmbiguous)} radialOnlySamples={sites.Count(s => s.RadialOnly)} tinyNoiseTerminals={sites.Count(s => s.Terminal.End.Type == nameof(TinTermination.TinyNoiseDepression))} unknownLocationGroups={unknown.Length} unknownLocationParcels={unknown.Sum(s => s.Terminal.Parcels)} oceanContactAudit={drainage.HasContactAudit} auditedDistinctOceanOutlets={mouths.Length} missingRenderedContact={mouths.Count(IsGap)} ambiguousRenderedContact={mouths.Count(t => t.Contact.State != OutletStatus.Contact && !IsGap(t))} catchmentDenominator={drainage.TotalArea:G10} runoffDenominator={drainage.TotalRunoff:G10}");
        foreach (var group in sites.GroupBy(s => (s.Terminal.End.Destination, s.Category)).OrderBy(g => g.Key.Destination)
            .ThenBy(g => g.Key.Category, StringComparer.Ordinal))
            LogOutcome(group.Key.Destination + "/" + group.Key.Category, group.Select(s => s.Terminal), drainage, log);
        foreach (var group in mouths.GroupBy(t => t.Contact.State).OrderBy(g => g.Key))
            LogOutcome("ocean-render/" + group.Key, group, drainage, log);
        double otherArea = Math.Max(0d, drainage.OceanArea - mouths.Sum(t => t.Area));
        double otherRunoff = Math.Max(0d, drainage.OceanRunoff - mouths.Sum(t => t.Runoff));
        log($"outcome=ocean-without-matching-audited-mouth uniqueArea={otherArea:G9} areaPercentOfModeledCatchment={Percent(otherArea, drainage.TotalArea)} uniqueRunoff={otherRunoff:G9} runoffPercentOfModeledTotal={Percent(otherRunoff, drainage.TotalRunoff)}");
        foreach (var site in sites.Where(s => s.Terminal.End.Point.HasValue)
            .OrderByDescending(s => s.Category == "coastal-depression-candidate" || s.MaskDisagreement)
            .ThenByDescending(s => s.Terminal.Area).ThenBy(s => s.Terminal.End.TerminalId, StringComparer.Ordinal).Take(10))
            log($"{TerminalDetails(site, survey.Sea)}");
        foreach (var site in sites.Where(s => s.Terminal.End.Destination == Destination.InlandClosed && s.Terminal.End.Basin != null)
            .OrderByDescending(s => s.Terminal.End.Basin.Area).ThenBy(s => s.Terminal.End.Basin.Id).Take(10))
            log($"closedBasinsByFootprint basin={site.Terminal.End.Basin.Id} terrainFootprint={site.Terminal.End.Basin.Area:G9} primaryEdges={Hops(site.PrimaryEdges)} primaryDistance={Number(site.PrimaryDistance)} terrainRelativeSea={site.TerrainRadius - survey.Sea:G9} catchmentArea={site.Terminal.Area:G9} runoff={site.Terminal.Runoff:G9} evidence={site.Category}");
        foreach (var outlet in mouths.Where(IsGap).OrderByDescending(t => t.Area).ThenBy(t => t.End.TerminalId, StringComparer.Ordinal).Take(10))
            log($"outlet={outlet.End.TerminalId} route={outlet.Contact.Route} reason=\"{outlet.Contact.Reason}\" renderedGap={Number(outlet.Contact.Distance)} catchmentArea={outlet.Area:G9} runoff={outlet.Runoff:G9}");
    }

    private static string TerminalDetails(TerminalSite site, float sea)
    {
        var end = site.Terminal.End;
        if (!end.Point.HasValue) return $"terminal={end.TerminalId} kind={end.Type} evidence=unknown-location";
        return FormattableString.Invariant($"terminal={end.TerminalId} actualFacet={end.Point.Value.Triangle} kind={end.Type} outcome={end.Destination} evidence={site.Category} catchmentArea={site.Terminal.Area:G9} runoff={site.Terminal.Runoff:G9} primaryEdges={Hops(site.PrimaryEdges)} primaryDistance={Number(site.PrimaryDistance)} exposedOceanDistance={Number(site.Distance)} tinTerrainRelativeSea={site.TerrainRadius - sea:G9} routingRelativeSea={site.RoutingRadius - sea:G9} finalSampleRelativeSea={site.FinalSampleRadius - sea:G9} submergedTinLand={site.WetLand} radialOnly={site.RadialOnly} regionFloor={site.Region?.Floor.ToString() ?? "none"} regionArea={Number(site.Region?.Area ?? double.NaN)} regionDepth={Number(site.Region == null ? double.NaN : sea - site.Region.Minimum)} firstLocalSpill={Number(end.Basin?.SpillElevation ?? double.NaN)} oceanCrest={Number(site.Crest)} primaryCrest={Number(site.PrimaryCrest)} oceanBarrierAboveTerminal={Number(Math.Max(0d, site.Crest - site.FinalSampleRadius))} infilled={site.Infilled} carved={site.Carved} corridor={site.Corridor}");
    }

    private static void LogCorridors(GeodesicTinSedimentCorridors corridors, float[] before, float[] after,
        GeodesicCoastalTerrainAudit survey, Action<FormattableString> log)
    {
        var altered = corridors.Connections.Values.OrderByDescending(c => c.Volume).ThenBy(c => c.BasinId).Take(10);
        foreach (var route in altered)
        {
            double fill = 0d, cut = 0d, area = 0d;
            float highest = 0f, deepest = 0f;
            int raised = 0, lowered = 0;
            foreach (int vertex in route.Vertices)
            {
                if (!corridors.Elevations.ContainsKey(vertex)) continue;
                float delta = after[vertex] - before[vertex];
                if (delta > survey.Tolerance)
                { raised++; highest = Math.Max(highest, delta); fill += survey.Area(vertex) * delta; }
                else if (delta < -survey.Tolerance)
                { lowered++; deepest = Math.Max(deepest, -delta); cut -= survey.Area(vertex) * delta; }
                else continue;
                area += survey.Area(vertex);
            }
            // The equivalent edited width is a footprint estimate, derived from the same
            // vertex areas used by the stage totals. It is not a ribbon width.
            log($"corridor=accepted basin={route.BasinId} shoreOnly={route.ShorePath != null} raisedVertices={raised} loweredVertices={lowered} length={route.Length:G9} editedAreaApprox={area:G9} equivalentEditedWidth={Number(route.Length > 0f ? area / route.Length : double.NaN)} maxRaise={highest:G7} maxCut={deepest:G7} fillVolumeApprox={fill:G9} cutVolumeApprox={cut:G9}");
        }
    }

    private static void LogOutcome(string name, IEnumerable<Terminal> terminals, Drainage drainage, Action<FormattableString> log)
    {
        double area = 0d, runoff = 0d;
        int located = 0, unknown = 0;
        foreach (var terminal in terminals)
        {
            area += terminal.Area;
            runoff += terminal.Runoff;
            if (terminal.End.Point.HasValue) located++;
            else unknown++;
        }
        log($"outcome={name} located={located} unknownLocationGroups={unknown} uniqueArea={area:G9} areaPercentOfModeledCatchment={Percent(area, drainage.TotalArea)} uniqueRunoff={runoff:G9} runoffPercentOfModeledTotal={Percent(runoff, drainage.TotalRunoff)}");
    }

    private static string Percent(double value, double total) => Number(total > 0d ? 100d * value / total : double.NaN);
    private static string Number(double value) => double.IsFinite(value) ? FormattableString.Invariant($"{value:G9}") : "unavailable";
    private static string Hops(int value) => value == int.MaxValue ? "unavailable" : value.ToString();

    private static string Distribution(IEnumerable<double> source)
    {
        var values = source.Where(double.IsFinite).OrderBy(v => v).ToArray();
        if (values.Length == 0) return "unavailable";
        int last = values.Length - 1;
        return string.Join("/", Number(values[(int)(.10 * last)]), Number(values[(int)(.50 * last)]),
            Number(values[(int)(.90 * last)]), Number(values[last]));
    }
}
