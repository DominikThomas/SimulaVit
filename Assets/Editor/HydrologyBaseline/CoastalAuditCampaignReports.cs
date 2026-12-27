using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using Audit = GeodesicCoastalAuditResult;
using Component = GeodesicCoastalAuditResult.Component;
using Endpoint = GeodesicCoastalAuditResult.Endpoint;
using Job = CoastalAuditCampaign.Experiment;
using Run = CoastalAuditCampaign.Measurement;
using CorrectionSite = GeodesicCoastalCorrection.Site;
using Trace = GeodesicCoastalCorrection.TraceEvidence;

internal static class CoastalAuditCampaignReports
{
    [Serializable]
    internal sealed class Thresholds
    {
        public float maxDiameterPercentOfRadius, maxPrimaryDistance, maxDepth, maxBarrier;
        public int maxPrimaryEdges;
        public float minInlandDiameterPercentOfRadius;
        public int minInlandPrimaryEdges;

        internal bool CoastalWindow => maxDiameterPercentOfRadius > 0 && (maxPrimaryDistance > 0 || maxPrimaryEdges > 0);
        internal bool InlandWindow => minInlandDiameterPercentOfRadius > 0 && minInlandPrimaryEdges > 0;
        internal bool Coastal(Audit audit, Component site) => CoastalWindow && site.primaryEdges >= 0 &&
            site.diameter <= maxDiameterPercentOfRadius * .01d * audit.radius &&
            (maxPrimaryDistance <= 0 || site.primaryDistance >= 0 && site.primaryDistance <= maxPrimaryDistance) &&
            (maxPrimaryEdges <= 0 || site.primaryEdges <= maxPrimaryEdges) &&
            (maxDepth <= 0 || site.depth <= maxDepth) && (maxBarrier <= 0 || site.primaryBarrier >= 0 && site.primaryBarrier <= maxBarrier);
        internal bool Inland(Audit audit, Component site) => InlandWindow && !Coastal(audit, site) &&
            site.primaryEdges >= minInlandPrimaryEdges && site.diameter >= minInlandDiameterPercentOfRadius * .01d * audit.radius;
        internal string Classify(Audit audit, Component site) => Coastal(audit, site) ? "coastal-candidate" :
            Inland(audit, site) ? "substantial-inland" : "unscreened";
    }

    internal static string ThresholdPath(string directory) => Path.Combine(directory, "analysis-settings.json");
    internal static Thresholds Settings(string directory) => File.Exists(ThresholdPath(directory))
        ? CoastalAuditCampaign.Read<Thresholds>(ThresholdPath(directory)) ?? new Thresholds() : new Thresholds();

    private static Audit.Surface Final(Audit audit) => audit.stages[audit.stages.Length - 1];
    private static Audit.Surface Original(Audit audit) => audit.stages[0];
    private static readonly Thresholds SensitivityWindow = new Thresholds { maxDiameterPercentOfRadius = 2f, maxPrimaryEdges = 4 };
    private static IEnumerable<Component> Isolated(Audit.Surface surface) =>
        surface.retainedWitnesses > 0 ? surface.components : Enumerable.Empty<Component>();
    internal static Component Representative(Audit audit, Thresholds thresholds) => Rank(audit, thresholds).FirstOrDefault();

    private static IEnumerable<Component> Rank(Audit audit, Thresholds thresholds) =>
        Isolated(Final(audit)).Where(c => c.primaryEdges >= 0 && (!thresholds.CoastalWindow || thresholds.Coastal(audit, c)))
            .OrderByDescending(c => c.networkTerminals > 0).ThenBy(c => c.primaryEdges)
            .ThenBy(c => c.primaryBarrier >= 0 ? c.primaryBarrier : double.PositiveInfinity)
            .ThenBy(c => c.diameter).ThenByDescending(c => c.catchment).ThenBy(c => c.floor);

    private sealed class Csv
    {
        private readonly StringBuilder output = new StringBuilder();
        internal Csv(string header) => output.AppendLine(header);

        internal void Row(params object[] entries)
        {
            for (int i = 0; i < entries.Length; i++)
            {
                if (i > 0) output.Append(',');
                string text = entries[i] is IFormattable number
                    ? number.ToString(null, CultureInfo.InvariantCulture) : entries[i]?.ToString() ?? "";
                if (text.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0) output.Append('"').Append(text.Replace("\"", "\"\"")).Append('"');
                else output.Append(text);
            }
            output.AppendLine();
        }

        internal void Save(string directory, string name) => CoastalAuditCampaign.Write(Path.Combine(directory, name + ".csv"), output.ToString());
    }

    internal static void Build(string directory)
    {
        var manifest = CoastalAuditCampaign.LoadManifest(directory);
        var limits = Settings(directory);
        CoastalAuditCampaign.WriteJson(ThresholdPath(directory), limits);
        var completed = new Dictionary<Job, Run>();
        var errors = new Csv("seed,variant,status,attempts,last_stage,error");
        foreach (var job in manifest.experiments)
        {
            Run run = null;
            string error = job.error;
            try { run = CoastalAuditCampaign.ReadComplete(directory, manifest, job); }
            catch (Exception ex) { error = ex.Message; }
            if (run != null) completed.Add(job, run);
            else errors.Row(job.seed, job.variant, job.status, job.attempts, job.stage, error);
        }
        errors.Save(directory, "incomplete");
        ExportExperiments(directory, completed, limits);
        ExportGlobalTerrain(directory, completed);
        var pairSummary = Compare(directory, completed, limits);
        var sensitivitySummary = ExportNetworkImpact(directory, completed);
        WriteSummary(directory, manifest, completed, pairSummary, sensitivitySummary, limits);
        CoastalAuditCampaignPlots.Write(directory, completed, limits);
    }

    private static void ExportGlobalTerrain(string directory, Dictionary<Job, Run> completed)
    {
        if (!completed.Values.Any(run => run.audit.globalTerrain != null)) return;
        var surfaces = new Csv("seed,variant,stage,subdivision,elevation_min,elevation_mean,elevation_max,elevation_sd,slope_mean,slope_sd,roughness_mean,curvature_mean,curvature_sd,land_samples,land_area,mean_land_edge,basins,above_sea_basin_floors,near_sea_basin_floors,below_sea_basin_floors,field_hash,ocean_mask_hash");
        var basins = new Csv("seed,variant,stage,subdivision,floor,parent,x,y,z,category,first_observed_at_floor,relative_sea_band,floor_relative_sea,spill_relative_sea,depth,area,volume,rim_relief,primary_edges_at_floor,primary_distance_at_floor,final_submerged_region_floor,visible_lake,numerical_shelf,local_chord_sag,final_floor_ocean_disagreement,terminal_count,network_terminal_count,catchment,runoff");
        var networks = new Csv("seed,variant,network_length,drainage_density,area_threshold,network_rows,short_rows,isolated_rows,routing_failure_triangles,maximum_strahler_order,unmatched_network_junctions,shared_land_directions,sim_minus_render_mean,sim_minus_render_sd,retained_inland_seas,retained_inland_sea_area");
        var contrasts = new Csv("seed,variant,stage,baseline_subdivision,variant_subdivision,absolute_sea_radius_delta,relative_sea_band,category,baseline_count,variant_count,count_delta,baseline_per_unit_land_area,variant_per_unit_land_area");
        var controls = completed.Where(pair => pair.Key.variant == "T0" && pair.Value.audit.globalTerrain != null)
            .ToDictionary(pair => pair.Key.seed, pair => pair.Value.audit.globalTerrain);
        foreach (var pair in completed)
        {
            var global = pair.Value.audit.globalTerrain;
            if (global == null) continue;
            int seed = pair.Key.seed;
            string variant = pair.Key.variant;
            foreach (var stage in global.surfaces)
            {
                surfaces.Row(seed, variant, stage.stage, stage.subdivision,
                    stage.elevation.minimum, stage.elevation.mean, stage.elevation.maximum, stage.elevation.standardDeviation,
                    stage.slope.mean, stage.slope.standardDeviation, stage.roughness.mean, stage.curvature.mean,
                    stage.curvature.standardDeviation, stage.landSamples, stage.landArea, stage.meanEdge, stage.basins.Length,
                    stage.basins.Count(b => b.seaBand == "above"), stage.basins.Count(b => b.seaBand == "near"),
                    stage.basins.Count(b => b.seaBand == "below"), stage.hash, stage.oceanMaskHash);
                foreach (var b in stage.basins)
                    basins.Row(seed, variant, stage.stage, stage.subdivision, b.floor, Optional(b.parent), b.direction.x,
                        b.direction.y, b.direction.z, b.category, b.firstObservedAtFloor, b.seaBand, b.floorRelativeSea,
                        b.hasSpill ? b.spillRelativeSea : (double?)null, b.hasSpill ? b.depth : (double?)null, b.area,
                        b.hasSpill ? b.volume : (double?)null, b.hasRim ? b.rimRelief : (double?)null, Optional(b.primaryEdges),
                        b.hasPrimaryDistance ? b.primaryDistance : (double?)null, Optional(b.coastalRegionFloor), b.visibleLake,
                        b.numericalShelf, b.hasSpill ? b.localChordSag : (double?)null, b.oceanMaskDisagreement,
                        b.hasTerminalEvidence ? b.terminalCount : (int?)null,
                        b.hasTerminalEvidence ? b.networkTerminalCount : (int?)null, b.hasTerminalEvidence ? b.catchment : (double?)null,
                        b.hasTerminalEvidence ? b.runoff : (double?)null);
            }
            if (variant != "T0" && controls.TryGetValue(seed, out var control))
                foreach (var stage in global.surfaces)
                {
                    var baseline = control.surfaces.FirstOrDefault(s => s.stage == stage.stage);
                    if (baseline == null) continue;
                    var before = BasinsByCategory(baseline);
                    var after = BasinsByCategory(stage);
                    foreach (var key in before.Keys.Union(after.Keys).OrderBy(key => key.seaBand).ThenBy(key => key.category))
                    {
                        before.TryGetValue(key, out int a);
                        after.TryGetValue(key, out int b);
                        contrasts.Row(seed, variant, stage.stage, baseline.subdivision, stage.subdivision,
                            global.seaRadius - control.seaRadius, key.seaBand, key.category, a, b, b - a,
                            baseline.landArea > 0d ? a / baseline.landArea : (double?)null,
                            stage.landArea > 0d ? b / stage.landArea : (double?)null);
                    }
                }
            bool routing = global.surfaces.Any(s => s.stage == "production-routing");
            networks.Row(seed, variant, routing ? global.networkLength : (double?)null, routing ? global.drainageDensity : (double?)null,
                routing ? global.riverAreaThreshold : (double?)null, routing ? global.networks.Length : (int?)null,
                routing ? global.shortNetworks : (int?)null, routing ? global.unjoinedNetworks : (int?)null,
                routing ? global.routingFailureTriangles : (int?)null,
                routing && global.unmatchedNetworkJunctions == 0 ? global.networks.Select(n => n.outletStrahlerOrder).DefaultIfEmpty().Max() : (int?)null,
                routing ? global.unmatchedNetworkJunctions : (int?)null, global.sharedSampleCount,
                global.sharedSampleCount > 0 ? global.simulationMinusRenderAtSharedDirections.mean : (double?)null,
                global.sharedSampleCount > 0 ? global.simulationMinusRenderAtSharedDirections.standardDeviation : (double?)null,
                global.retainedInlandSeas.Length, global.retainedInlandSeas.Sum(sea => sea.area));
        }
        surfaces.Save(directory, "global-terrain-surfaces");
        basins.Save(directory, "global-terrain-basins");
        networks.Save(directory, "global-terrain-networks");
        contrasts.Save(directory, "global-terrain-contrasts");

        static Dictionary<(string seaBand, string category), int> BasinsByCategory(GeodesicGlobalTerrainAudit.Surface surface) =>
            surface.basins.GroupBy(basin => (basin.seaBand, basin.category)).ToDictionary(group => group.Key, group => group.Count());
    }

    private static void ExportExperiments(string directory, Dictionary<Job, Run> completed, Thresholds limits)
    {
        var experiments = new Csv("seed,variant,displaced_hash,topology_hash,ocean_mask_hash,cache_provenance,parcel_replay,sea_radius,sim_level,render_level,generation_ms,audit_ms,combined_ms,drainage_available,contact_available,connected_tin_land,connected_sim_land,isolated_tin_ocean,dry_tin_ocean,connected_tin_land_area,connected_sim_land_area,isolated_tin_ocean_area,dry_tin_ocean_area,infill_area,infill_volume,corridor_fill_area,corridor_cut_area,corridor_fill_volume,corridor_cut_volume,corridor_candidates,corridors_accepted,catchment_denominator,runoff_denominator,missing_rendered_contacts,ambiguous_contacts,coastal_regions,coastal_interrupted_terminals,substantial_inland_regions");
        var stages = new Csv("seed,variant,stage,water_witnesses,primary_witnesses,connected_vertices,isolated_components,unseeded_components,footprint,volume,diameter_p10_p50_p90,primary_distance_p10_p50_p90,depth_p10_p50_p90,primary_barrier_p10_p50_p90");
        var components = new Csv("seed,variant,stage,floor,geography,ocean_witnesses,x,y,z,samples,footprint,diameter,depth,volume,mean_relative_elevation,primary_distance,primary_edges,other_ocean_distance,primary_crest,any_ocean_crest,primary_barrier,rim_relief,simulation_components,excluded_simulation_basin,render_only,terminal_count,network_terminal_count,catchment,runoff,infill_footprint,infill_volume");
        var terminals = new Csv("seed,variant,id,kind,destination,evidence,corridor,contact,render_gap,route,contact_reason,located,x,y,z,facet,basin,basin_footprint,region_floor,primary_distance,primary_edges,exposed_ocean_distance,first_spill,primary_crest,ocean_crest,terrain_relative_sea,routing_relative_sea,final_relative_sea,infilled,carved,classification_disagreement,radial_only,network_terminal,catchment,runoff,parcels,network_source_triangles");
        var sites = new Csv("seed,variant,rank,geography,floor,x,y,z,diameter,depth,primary_edges,primary_distance,primary_barrier,catchment,runoff,network_terminals,inspection_terminal,render_only");
        var inland = new Csv("seed,variant,source,id,footprint,primary_edges,primary_distance,catchment,runoff,infill_footprint,infill_volume,infilled");
        var correction = new Csv("seed,variant,floor,eligible,accepted,reason,render_only,initial_footprint,post_correction_footprint,depth,primary_edges,primary_distance,barrier_above_sea,rim_minimum,rim_relief,proposed_affected_area,proposed_fill_volume,proposed_cut_volume,proposed_max_lift,proposed_max_cut,route_length,breached,local_probes,witness_facet,production_floor,production_primary,production_source,source_delivered,direct_protection,adjacent_protection,depth_limit,barrier_limit,numerical_depth_limit,rim_minimum_required,patch_vertices");
        var attempts = new Csv("seed,variant,floor,attempt,allowed_cut,reason,edge_budget,arc_budget,approach_edges,approach_arc,verified_arc,primary_roots,edge_stops,arc_stops,patch_stops,wet_stops,head_stops,dry_floor_stops,crest_stops,crest_cut_limited,crest_head_limited,crest_dry_floor_limited,crest_uncut,dominated_labels,protected_crest_vertices,crest_protection,grade_vertex,grade_neighbor,grade_edge_role,original_grade,proposed_grade,permitted_grade,grade_excess");
        var traces = new Csv("seed,variant,floor,attempt,probe,termination,trace_failure,contact_result,path_samples,endpoint_facet,endpoint_on_patch_boundary,endpoint_relative_sea,retained_boundary,primary_render_witness,retained_component,primary_component,corner_vertex_component_mask_retained_exposed_primary,failure_start_facet,failure_end_facet,last_accepted_hydrology,last_accepted_visible");
        var correctionSummary = new Csv("seed,variant,mode,skip_reason,ms,eligible,accepted,rejected,fill_area,cut_area,fill_volume,cut_volume,new_isolated,connected_water_changes,retained_inland_seas,verified_production_primary_paths,coastal_stranded_runoff,protected_pocket_validation_changes,proposed_new_isolated_validation");
        foreach (var pair in completed)
        {
            int seed = pair.Key.seed;
            string variant = pair.Key.variant;
            var run = pair.Value;
            var a = run.audit;
            var final = Isolated(Final(a)).ToArray();
            correctionSummary.Row(seed, variant, a.coastalMode, a.coastalSkipReason, a.coastalCorrectionMs,
                a.coastalSites?.Count(s => s.eligible), a.coastalSites?.Count(s => s.accepted),
                a.coastalSites?.Count(s => s.eligible && !s.accepted),
                a.coastalCorrection.raisedArea, a.coastalCorrection.loweredArea, a.coastalCorrection.fillVolume, a.coastalCorrection.cutVolume,
                a.coastalMode != null ? Optional(a.coastalCorrection.newComponents) : null,
                a.coastalMode != null ? (object)a.correctionConnectedWaterChanges : null,
                a.coastalMode != null ? (object)a.retainedInlandSeas : null, a.coastalSites?.Count(s => s.productionPrimary), CoastalRunoff(a, limits),
                a.coastalMode != null ? (object)a.correctionProtectedPocketChanges : null,
                a.coastalMode != null ? (object)a.correctionProposedNewIsolated : null);
            if (a.coastalSites != null)
                foreach (var s in a.coastalSites)
                {
                    bool detailed = s.depthLimit > 0f || s.barrierLimit > 0f || s.rimMinimumRequired != 0f;
                    correction.Row(seed, variant, s.floor, s.eligible, s.accepted, s.reason, s.renderOnly, s.beforeArea, s.afterArea,
                        s.depth, s.primaryEdges, s.distance, s.barrier, s.rimMinimum, s.rimRelief, s.affectedArea, s.fillVolume,
                        s.cutVolume, s.maxLift, s.maxCut, s.routeLength, s.breached, s.localProbes, Optional(s.witnessFacet),
                        s.floorTin, s.productionPrimary, s.sourceTin, Optional(s.deliveredParcel), s.protection, s.adjacentProtection,
                        detailed ? (float?)s.depthLimit : null, detailed ? (float?)s.barrierLimit : null,
                        s.numericalDepthLimit > 0 ? (float?)s.numericalDepthLimit : null, detailed ? (float?)s.rimMinimumRequired : null,
                        s.patchVertices > 0 ? (int?)s.patchVertices : null);
                    TraceRow(s.initialTrace, null, "original-floor", s.floor);
                    if (s.attempts == null) continue;
                    for (int i = 0; i < s.attempts.Count; i++)
                    {
                        var p = s.attempts[i];
                        var grade = string.IsNullOrEmpty(p.grade?.edgeRole) ? null : p.grade;
                        attempts.Row(seed, variant, s.floor, i + 1, p.allowedCut, p.reason, p.edgeBudget, p.arcBudget,
                            p.approachEdges > 0 ? (int?)p.approachEdges : null, p.approachEdges > 0 ? (float?)p.approachArc : null,
                            p.floorTrace?.contact == "primary-ocean" ? (double?)p.verifiedArc : null, p.primaryRoots, p.edgeStops, p.arcStops,
                            p.patchStops, p.wetStops, p.headStops, p.dryFloorStops, p.crestStops, p.crestCutLimited,
                            p.crestHeadLimited, p.crestDryFloorLimited, p.crestUncut, p.dominatedLabels,
                            p.blockedCutVertices, p.blockedCutProtection, grade?.vertex, grade?.neighbor, grade?.edgeRole,
                            grade?.original, grade?.proposed, grade?.permitted, grade?.excess);
                        TraceRow(p.floorTrace, i + 1, "proposed-floor", s.floor);
                        TraceRow(p.nearbyTrace, i + 1, "rejected-nearby-probe", s.floor);
                    }
                }
            experiments.Row(seed, variant, a.displacedHash, a.topologyHash, a.oceanMaskHash, a.cacheProvenance, a.parcelReplay,
                a.sea, a.simulationSubdivision, a.renderSubdivision, run.generationMs, a.auditMs, run.generationIncludingAuditMs,
                a.drainageAvailable, a.renderedContactAvailable, a.connectedTinLand, a.connectedSimulationLand, a.isolatedTinOcean, a.dryTinOcean,
                a.connectedTinLandArea, a.connectedSimulationLandArea, a.isolatedTinOceanArea, a.dryTinOceanArea,
                a.infill.raisedArea, a.infill.fillVolume, a.corridors.raisedArea, a.corridors.loweredArea, a.corridors.fillVolume, a.corridors.cutVolume,
                a.corridorCandidates, a.corridorConnections, a.totalCatchment, a.totalRunoff,
                a.renderedContactAvailable ? (object)Missing(a) : null,
                a.renderedContactAvailable ? (object)a.terminals.Count(t => t.contact == "ExtractionAmbiguity") : null,
                limits.CoastalWindow && Final(a).primaryWitnesses > 0 ? (object)final.Count(c => limits.Coastal(a, c)) : null,
                limits.CoastalWindow && Final(a).primaryWitnesses > 0 && a.drainageAvailable
                    ? (object)final.Where(c => limits.Coastal(a, c)).Sum(c => c.networkTerminals) : null,
                limits.InlandWindow && Final(a).primaryWitnesses > 0 ? (object)final.Count(c => limits.Inland(a, c)) : null);
            foreach (var stage in a.stages)
            {
                stages.Row(seed, variant, stage.stage, stage.retainedWitnesses, stage.primaryWitnesses, stage.connectedVertices,
                    stage.retainedWitnesses > 0 ? (object)stage.components.Length : null,
                    stage.retainedWitnesses == 0 ? (object)stage.components.Length : null, stage.area, stage.volume,
                    Distribution(stage.components.Select(c => c.diameter)), Distribution(stage.components.Select(c => c.primaryDistance)),
                    Distribution(stage.components.Select(c => c.depth)), Distribution(stage.components.Select(c => c.primaryBarrier)));
                foreach (var c in stage.components)
                    components.Row(seed, variant, stage.stage, c.floor, stage.retainedWitnesses > 0 ? limits.Classify(a, c) : "unseeded",
                        stage.retainedWitnesses, c.direction.x, c.direction.y, c.direction.z, c.vertices.Length, c.footprint, c.diameter,
                        c.depth, c.volume, c.meanRelativeElevation, Optional(c.primaryDistance), Optional(c.primaryEdges), Optional(c.anyOceanDistance),
                        Optional(c.primaryCrest), Optional(c.anyOceanCrest), Optional(c.primaryBarrier), Optional(c.rimRelief),
                        string.Join(";", c.simulationComponents), c.excludedSimulationBasin, c.renderOnly,
                        Optional(c.terminals), Optional(c.networkTerminals), Optional(c.catchment), Optional(c.runoff),
                        c.infillFootprint, c.infillVolume);
            }
            foreach (var t in a.terminals)
                terminals.Row(seed, variant, t.id, t.kind, t.destination, t.evidence, t.corridor, t.contact, Optional(t.renderGap),
                    t.route, t.contactReason, t.located, t.position.x, t.position.y, t.position.z, Optional(t.facet),
                    Optional(t.firstBasin), t.basinFootprint, Optional(t.regionFloor), Optional(t.primaryDistance), Optional(t.primaryEdges),
                    Optional(t.exposedDistance), Optional(t.firstSpill), Optional(t.primaryCrest), Optional(t.oceanCrest),
                    t.located && string.IsNullOrEmpty(t.contact) ? (object)t.terrainRelativeSea : null,
                    t.located && string.IsNullOrEmpty(t.contact) ? (object)t.routingRelativeSea : null,
                    t.located && string.IsNullOrEmpty(t.contact) ? (object)t.finalSampleRelativeSea : null,
                    t.infilled, t.carved, t.maskDisagreement, t.radialOnly, t.inNetwork, t.catchment, t.runoff, t.parcels,
                    string.Join(";", t.sourceTriangles ?? Array.Empty<int>()));
            foreach (var c in Isolated(Original(a)).Where(c => limits.Inland(a, c)).OrderByDescending(c => c.footprint))
                inland.Row(seed, variant, "original-screened-inland", c.floor, c.footprint, Optional(c.primaryEdges),
                    Optional(c.primaryDistance), null, null, c.infillFootprint, c.infillVolume, c.infillFootprint > 0);
            foreach (var t in a.terminals.Where(t => t.destination == "InlandClosed" && t.basinFootprint > 0d)
                .OrderByDescending(t => t.basinFootprint).ThenBy(t => t.id, StringComparer.Ordinal).Take(10))
                inland.Row(seed, variant, "largest-closed-tin-footprints", t.id, t.basinFootprint, Optional(t.primaryEdges),
                    Optional(t.primaryDistance), t.catchment, t.runoff, null, null, t.infilled);
            int rank = 0;
            var terminalLookup = a.terminals.ToLookup(t => t.regionFloor);
            foreach (var c in Rank(a, limits).Take(10))
                sites.Row(seed, variant, ++rank, limits.Classify(a, c), c.floor, c.direction.x, c.direction.y, c.direction.z,
                    c.diameter, c.depth, c.primaryEdges, c.primaryDistance, Optional(c.primaryBarrier), Optional(c.catchment), Optional(c.runoff),
                    Optional(c.networkTerminals), terminalLookup[c.floor].OrderByDescending(t => t.inNetwork).ThenByDescending(t => t.catchment).FirstOrDefault()?.id, c.renderOnly);

            void TraceRow(Trace trace, int? attempt, string probe, int floor)
            {
                if (string.IsNullOrEmpty(trace?.termination)) return;
                traces.Row(seed, variant, floor, attempt, probe, trace.termination, trace.failure, trace.contact,
                    trace.samples, Optional(trace.endpointFacet), trace.endpointOnPatchBoundary,
                    trace.endpointFacet >= 0 ? (double?)trace.endpointRelativeSea : null, trace.retainedBoundary,
                    trace.primaryRenderWitness, Optional(trace.retainedComponent), Optional(trace.primaryComponent),
                    trace.cornerWitnesses, Optional(trace.failureStartFacet), Optional(trace.failureEndFacet),
                    trace.failure != null ? (double?)trace.lastAcceptedHydrology : null, trace.failure != null ? (double?)trace.lastAcceptedVisible : null);
            }
        }
        experiments.Save(directory, "experiments");
        stages.Save(directory, "stages");
        components.Save(directory, "components");
        terminals.Save(directory, "terminals");
        sites.Save(directory, "sites");
        inland.Save(directory, "inland-basins");
        correction.Save(directory, "coastal-corrections");
        attempts.Save(directory, "coastal-correction-attempts");
        traces.Save(directory, "coastal-correction-traces");
        correctionSummary.Save(directory, "coastal-correction-summary");
    }

    private sealed class SpatialIndex
    {
        private readonly Dictionary<int, Component> byVertex = new Dictionary<int, Component>();
        internal SpatialIndex(IEnumerable<Component> components)
        {
            foreach (var site in components)
                foreach (int vertex in site.vertices)
                    byVertex.Add(vertex, site);
        }

        internal (Component Site, int Count, int Alternatives) Match(Component source)
        {
            var counts = new Dictionary<Component, int>();
            foreach (int vertex in source.vertices)
            {
                if (!byVertex.TryGetValue(vertex, out var site)) continue;
                counts.TryGetValue(site, out int shared);
                counts[site] = shared + 1;
            }
            var best = counts.OrderByDescending(p => p.Value)
                .ThenByDescending(p => Array.BinarySearch(p.Key.vertices, source.floor) >= 0)
                .ThenBy(p => (p.Key.direction - source.direction).sqrMagnitude).ThenBy(p => p.Key.floor).FirstOrDefault();
            return (best.Key, best.Value, counts.Count);
        }
    }

    private sealed class NetworkEvidence
    {
        internal Endpoint Terminal;
        internal int BaselineSources, Comparable, ClosedSources, Raw, RawDelivered, LakeOnly, CorridorOnly, ClosedAfter;
        internal int RawFromClosed, LakeFromClosed, CorridorFromClosed;
        internal int OtherLogicalGains, LogicalWithExistingRaw;
        internal bool Delivered => RawDelivered > 0 || LakeOnly > 0 || CorridorOnly > 0 || OtherLogicalGains > 0 || LogicalWithExistingRaw > 0;
        internal bool Gained => Raw > 0 || Delivered;
    }

    private static NetworkEvidence CompareNetworkSources(Audit a, Audit b, Endpoint terminal)
    {
        var result = new NetworkEvidence { Terminal = terminal };
        var sources = (terminal.sourceTriangles ?? Array.Empty<int>()).Distinct().ToArray();
        result.BaselineSources = sources.Length;
        if (a.sourceOutcomes == null || b.sourceOutcomes == null || a.sourceOutcomes.Length != b.sourceOutcomes.Length)
            return result;
        foreach (int source in sources)
        {
            if (!IsSet(a, source, Audit.ParcelSampled) || !IsSet(b, source, Audit.ParcelSampled)) continue;
            result.Comparable++;
            bool closed = IsSet(a, source, Audit.LogicalClosed);
            if (closed) result.ClosedSources++;
            if (IsSet(b, source, Audit.LogicalClosed)) result.ClosedAfter++;
            bool rawNow = IsSet(b, source, Audit.RawTinOcean);
            bool logicalGain = !IsSet(a, source, Audit.LogicalOcean) && IsSet(b, source, Audit.LogicalOcean);
            if (rawNow && !IsSet(a, source, Audit.RawTinOcean))
            {
                result.Raw++;
                if (closed) result.RawFromClosed++;
                if (logicalGain) result.RawDelivered++;
            }
            if (!logicalGain) continue;
            if (rawNow)
            {
                if (IsSet(a, source, Audit.RawTinOcean)) result.LogicalWithExistingRaw++;
                continue;
            }
            bool lake = IsSet(b, source, Audit.ViaLake), corridor = IsSet(b, source, Audit.ViaCorridor);
            // Both flags can occur on one source. Preserve counts for each mechanism.
            if (lake) { result.LakeOnly++; if (closed) result.LakeFromClosed++; }
            if (corridor) { result.CorridorOnly++; if (closed) result.CorridorFromClosed++; }
            if (!lake && !corridor) result.OtherLogicalGains++;
        }
        return result;
    }

    private sealed class PocketImpact
    {
        internal Component Before, After, Planner;
        internal CorrectionSite Correction;
        internal int PlannerOverlap, PlannerAlternatives, FinalOverlap, FinalAlternatives;
        internal NetworkEvidence[] Terminals;
        internal bool BaselineNetworkAvailable;
        internal int Tier => Terminals.Any(t => t.RawDelivered > 0) ? 4 : Terminals.Any(t => t.Delivered) ? 3 :
            Terminals.Any(t => t.Raw > 0) ? 2 : Terminals.Length > 0 ? 1 : 0;
        internal double BaselineNetworkRunoff => Terminals.Sum(t => t.Terminal.runoff);
        internal double GainedNetworkRunoff => Terminals.Where(t => t.Gained).Sum(t => t.Terminal.runoff);
        internal string FootprintResult => Before == null ? "no-baseline-final-footprint" : After == null ? "disappeared" : "survives";
        internal string NetworkResult => Tier >= 4 ? "raw-tin-and-logical-gain" :
            Tier == 3 ? "logical-delivery-gain" : Tier == 2 ? "raw-tin-gain" :
            Before == null || !BaselineNetworkAvailable ? "baseline-network-unattributed" :
            Tier == 0 ? "no-baseline-network-terminal" :
            Terminals.Any(t => t.Comparable == 0 || t.Comparable < t.BaselineSources) ? "incomplete-source-evidence" : "no-network-gain-observed";
    }

    private static List<string> ExportNetworkImpact(string directory, Dictionary<Job, Run> completed)
    {
        var pockets = new Csv("seed,variant,rank,baseline_floor,planner_floor,final_floor,planner_overlap,planner_overlaps,final_overlap,final_overlaps,planner_accepted,planner_reason,planner_production_primary,baseline_footprint,final_footprint,footprint_result,network_result,baseline_network_terminals,baseline_network_runoff,baseline_pocket_runoff,matched_final_pocket_runoff,terminals_with_raw_gain,terminals_with_raw_and_logical_gain,terminals_with_lake_gain_without_raw,terminals_with_corridor_gain_without_raw,terminals_with_other_logical_gain_without_raw,terminals_with_logical_gain_and_existing_raw,baseline_runoff_of_gain_terminals,footprint_gone_without_observed_network_gain");
        var terminals = new Csv("seed,variant,rank,baseline_floor,planner_floor,baseline_terminal,baseline_destination,baseline_catchment,baseline_runoff,baseline_sources,comparable_sources,comparable_baseline_closed_sources,raw_gain_sources,raw_and_logical_gain_sources,lake_gain_sources_without_raw,corridor_gain_sources_without_raw,other_logical_gain_sources_without_raw,logical_gain_sources_with_existing_raw,sources_closed_after,raw_gain_from_closed_sources,lake_gain_from_closed_sources,corridor_gain_from_closed_sources");
        var rejections = new Csv("seed,variant,phase,attempt,allowed_cut,reason,baseline_network_pockets,distinct_terminals,baseline_network_runoff,baseline_floors");
        var summary = new Csv("seed,variant,status,accepted_with_baseline_network,accepted_without_baseline_network,accepted_network_unattributed,baseline_coastal_components,variant_coastal_components,baseline_coastal_network_terminals,variant_coastal_network_terminals,baseline_stranded_coastal_runoff,variant_stranded_coastal_runoff,stranded_runoff_delta,comparable_network_terminals,terminals_with_raw_gain_from_closed_sources,terminals_with_lake_gain_from_closed_sources_without_raw,terminals_with_corridor_gain_from_closed_sources_without_raw,footprints_gone_without_observed_network_gain");
        var notes = new List<string>();
        foreach (var group in completed.GroupBy(p => p.Key.seed).OrderBy(g => g.Key))
        {
            var a = group.FirstOrDefault(p => p.Key.variant == "A").Value?.audit;
            foreach (var pair in group.Where(p => p.Value.audit.coastalMode is "FillOnly" or "FillAndLimitedBreach")
                .OrderBy(p => p.Key.variant, StringComparer.Ordinal))
            {
                int seed = group.Key;
                string variant = pair.Key.variant;
                var b = pair.Value.audit;
                string status = a == null ? "missing-A" :
                    !Matches(a.displacedHash, b.displacedHash) || !Matches(a.topologyHash, b.topologyHash) ||
                    !Matches(a.oceanMaskHash, b.oceanMaskHash) ? "different-initial-fingerprints" :
                    Final(a).primaryWitnesses == 0 || Final(b).primaryWitnesses == 0 ? "missing-primary-witnesses" : "comparable";
                if (status != "comparable")
                {
                    summary.Row(seed, variant, status);
                    notes.Add($"- Seed {seed} A→{variant} has no river comparison ({status}).");
                    continue;
                }

                var baseline = Isolated(Final(a)).ToArray();
                var aIndex = new SpatialIndex(baseline);
                var bIndex = new SpatialIndex(Isolated(Final(b)));
                var beforePlanning = Isolated(b.stages.FirstOrDefault(s => s.stage == "after-infill") ?? b.stages[1]).ToArray();
                var planIndex = new SpatialIndex(beforePlanning);
                var byFloor = beforePlanning.ToDictionary(c => c.floor);
                var corrections = (b.coastalSites ?? Array.Empty<CorrectionSite>()).ToDictionary(s => s.floor);
                var aNetwork = a.terminals.Where(t => t.inNetwork).ToLookup(t => t.regionFloor);
                var hits = new List<PocketImpact>();
                foreach (var site in baseline.Where(c => SensitivityWindow.Coastal(a, c)))
                {
                    var match = planIndex.Match(site);
                    corrections.TryGetValue(match.Site?.floor ?? -1, out var correction);
                    hits.Add(MakeImpact(site, match.Site, correction, match.Count, match.Alternatives));
                }
                var represented = new HashSet<int>(hits.Where(h => h.Correction != null).Select(h => h.Correction.floor));
                foreach (var correction in corrections.Values.Where(s => s.accepted && !represented.Contains(s.floor)))
                {
                    byFloor.TryGetValue(correction.floor, out var planner);
                    if (planner == null) { hits.Add(MakeImpact(null, null, correction, 0, 0)); continue; }
                    var match = aIndex.Match(planner);
                    hits.Add(MakeImpact(match.Site, planner, correction, match.Count, match.Alternatives));
                }

                int rank = 0;
                foreach (var hit in hits.OrderByDescending(h => h.Tier).ThenByDescending(h => h.Correction?.accepted == true)
                    .ThenByDescending(h => h.GainedNetworkRunoff).ThenByDescending(h => h.BaselineNetworkRunoff)
                    .ThenBy(h => h.Before?.floor ?? h.Correction?.floor))
                {
                    ++rank;
                    int Count(Func<NetworkEvidence, bool> condition) => hit.Terminals.Count(condition);
                    pockets.Row(seed, variant, rank, hit.Before?.floor, hit.Correction?.floor ?? hit.Planner?.floor, hit.After?.floor,
                        hit.PlannerOverlap, hit.PlannerAlternatives, hit.FinalOverlap, hit.FinalAlternatives,
                        hit.Correction?.accepted, hit.Correction?.reason ?? "no-planner-record", hit.Correction?.productionPrimary,
                        hit.Before?.footprint, hit.After?.footprint, hit.FootprintResult, hit.NetworkResult,
                        hit.BaselineNetworkAvailable && hit.Before != null ? (int?)hit.Terminals.Length : null,
                        hit.BaselineNetworkAvailable && hit.Before != null ? (double?)hit.BaselineNetworkRunoff : null,
                        Optional(hit.Before?.runoff ?? -1d), Optional(hit.After?.runoff ?? -1d), Count(t => t.Raw > 0),
                        Count(t => t.RawDelivered > 0), Count(t => t.LakeOnly > 0), Count(t => t.CorridorOnly > 0),
                        Count(t => t.OtherLogicalGains > 0), Count(t => t.LogicalWithExistingRaw > 0), hit.GainedNetworkRunoff, FootprintOnly(hit));
                    foreach (var evidence in hit.Terminals.OrderByDescending(t => t.Terminal.runoff).ThenBy(t => t.Terminal.id, StringComparer.Ordinal))
                        terminals.Row(seed, variant, rank, hit.Before.floor, hit.Correction?.floor ?? hit.Planner?.floor,
                            evidence.Terminal.id, evidence.Terminal.destination, evidence.Terminal.catchment, evidence.Terminal.runoff,
                            evidence.BaselineSources, evidence.Comparable, evidence.ClosedSources, evidence.Raw, evidence.RawDelivered,
                            evidence.LakeOnly, evidence.CorridorOnly, evidence.OtherLogicalGains, evidence.LogicalWithExistingRaw, evidence.ClosedAfter,
                            evidence.RawFromClosed, evidence.LakeFromClosed, evidence.CorridorFromClosed);
                }
                var associated = hits.Where(h => h.Terminals.Length > 0).ToArray();
                foreach (var rejected in associated.Where(h => h.Correction?.accepted != true)
                    .GroupBy(h => h.Correction?.reason ?? "no-planner-record").OrderBy(g => g.Key, StringComparer.Ordinal))
                    RejectionRow("site", null, null, rejected.Key, rejected);
                var rejectedAttempts = associated.Where(h => h.Correction?.attempts != null)
                    .SelectMany(h => h.Correction.attempts.Select((p, index) => (Hit: h, p.reason, p.allowedCut, Number: index + 1)))
                    .Where(p => p.reason != "verified-local-primary-ocean")
                    .GroupBy(p => (p.Number, p.allowedCut, p.reason));
                foreach (var rejected in rejectedAttempts.OrderBy(g => g.Key.Number).ThenBy(g => g.Key.reason, StringComparer.Ordinal))
                    RejectionRow("attempt", rejected.Key.Number, rejected.Key.allowedCut, rejected.Key.reason, rejected.Select(p => p.Hit));

                void RejectionRow(string phase, int? attempt, float? allowedCut, string reason, IEnumerable<PocketImpact> rejected)
                {
                    var distinct = rejected.SelectMany(h => h.Terminals).Select(t => t.Terminal).Distinct().ToArray();
                    var floors = rejected.Select(h => h.Before.floor).Distinct().OrderBy(f => f).ToArray();
                    rejections.Row(seed, variant, phase, attempt, allowedCut, reason, floors.Length, distinct.Length, distinct.Sum(t => t.runoff),
                        string.Join(";", floors));
                }

                var accepted = hits.Where(h => h.Correction?.accepted == true).GroupBy(h => h.Correction.floor).ToArray();
                int acceptedNetwork = accepted.Count(g => g.Any(h => h.Terminals.Length > 0));
                int acceptedWithout = accepted.Count(g => g.All(h => h.Before != null && h.BaselineNetworkAvailable && h.Terminals.Length == 0));
                int unattributed = accepted.Length - acceptedNetwork - acceptedWithout;
                var aCohort = baseline.Where(c => SensitivityWindow.Coastal(a, c)).ToArray();
                var bCohort = Isolated(Final(b)).Where(c => SensitivityWindow.Coastal(b, c)).ToArray();
                double? aRunoff = CoastalRunoff(a, SensitivityWindow), bRunoff = CoastalRunoff(b, SensitivityWindow);
                var gained = hits.SelectMany(h => h.Terminals).ToArray();
                int comparable = gained.Where(t => t.Comparable > 0).Select(t => t.Terminal).Distinct().Count();
                int? Gains(Func<NetworkEvidence, bool> gain) => a.drainageAvailable && b.drainageAvailable && (comparable > 0 || gained.Length == 0)
                    ? (int?)gained.Where(gain).Select(t => t.Terminal).Distinct().Count() : null;
                int? raw = Gains(t => t.RawFromClosed > 0), lake = Gains(t => t.LakeFromClosed > 0), corridor = Gains(t => t.CorridorFromClosed > 0);
                int footprintOnly = hits.Where(FootprintOnly).Select(h => h.Before.floor).Distinct().Count();
                summary.Row(seed, variant, status, acceptedNetwork, acceptedWithout, unattributed, aCohort.Length, bCohort.Length,
                    a.drainageAvailable ? (int?)aCohort.Sum(c => c.networkTerminals) : null,
                    b.drainageAvailable ? (int?)bCohort.Sum(c => c.networkTerminals) : null,
                    aRunoff, bRunoff, bRunoff - aRunoff, comparable, raw, lake, corridor, footprintOnly);
                notes.Add(FormattableString.Invariant($"- Seed {seed} A→{variant} accepted {acceptedNetwork} pockets with baseline network terminals, {acceptedWithout} without, and {unattributed} with no firm attribution. Previously closed terminals with raw TIN, lake or corridor gains respectively {Shown(raw)}, {Shown(lake)}, {Shown(corridor)}. Stranded runoff change {Shown(bRunoff - aRunoff)}."));

                PocketImpact MakeImpact(Component before, Component planner, CorrectionSite correction, int planOverlap, int planAlternatives)
                {
                    var anchor = before ?? planner;
                    (Component Site, int Count, int Alternatives) final = anchor == null ? default : bIndex.Match(anchor);
                    return new PocketImpact
                    {
                        Before = before, After = final.Site, Planner = planner, Correction = correction, PlannerOverlap = planOverlap,
                        PlannerAlternatives = planAlternatives, FinalOverlap = final.Count, FinalAlternatives = final.Alternatives,
                        BaselineNetworkAvailable = a.drainageAvailable && Final(a).terminalEvidenceAvailable,
                        Terminals = before == null ? Array.Empty<NetworkEvidence>() :
                            aNetwork[before.floor].Select(t => CompareNetworkSources(a, b, t)).ToArray()
                    };
                }
            }
        }
        pockets.Save(directory, "coastal-network-impact");
        terminals.Save(directory, "coastal-network-terminals");
        rejections.Save(directory, "coastal-network-rejections");
        summary.Save(directory, "coastal-network-summary");
        return notes;

        static bool FootprintOnly(PocketImpact hit) => hit.Before != null && hit.After == null &&
            (hit.NetworkResult == "no-baseline-network-terminal" || hit.NetworkResult == "no-network-gain-observed");
        static string Shown(double? value) => value?.ToString("G6", CultureInfo.InvariantCulture) ?? "unavailable";
    }

    private static List<string> Compare(string directory, Dictionary<Job, Run> completed, Thresholds limits)
    {
        var pairs = new Csv("seed,comparison,geography,anchor_stage,original_floor,x,y,z,baseline_floor,comparison_floor,after_infill_floor,baseline_overlap,comparison_overlap,comparison_overlaps,baseline_footprint,comparison_footprint,infill_area_on_anchor,infill_volume_on_anchor,render_only,baseline_terminals,comparison_terminals,source_witnesses,raw_downhill_gains,logical_ocean_gains,logical_closed_after,terrain_result,after_coastal_correction_floor,coastal_correction_reason,production_primary");
        var summary = new Csv("seed,comparison,displaced_match,topology_match,ocean_mask_match,comparable,coastal_disappeared,coastal_raised_closed,coastal_downhill_witnesses,substantial_inland_modified,new_isolated,unresolved_delta,contact_gap_delta,tin_land_delta,simulation_land_delta,corridor_fill_volume_delta,corridor_cut_volume_delta,coastal_stranded_runoff_delta,correction_accepted,verified_production_primary_paths,retained_inland_sea_delta,connected_water_changes,generation_ms_delta");
        var mouths = new Csv("seed,comparison,baseline_id,comparison_id,baseline_contact,comparison_contact,comparison_evidence");
        var notes = new List<string>();
        foreach (var group in completed.GroupBy(p => p.Key.seed).OrderBy(g => g.Key))
        {
            var available = group.ToDictionary(p => p.Key.variant, p => p.Value.audit);
            var configs = available.Keys.OrderBy(v => v, StringComparer.Ordinal).ToArray();
            var comparisons = configs.Where(v => v != "A").Select(v => (From: "A", To: v))
                .Concat(new[] { (From: "B", To: "C"), (From: "D", To: "E") })
                .Concat(configs.Where(v => v != "A" && v != "B" && v != "C" && v != "D" && v != "E").Select(v => (From: "E", To: v)));
            foreach (var comparison in comparisons)
            {
                string label = comparison.From + "→" + comparison.To;
                if (!available.TryGetValue(comparison.From, out var a) || !available.TryGetValue(comparison.To, out var b)) continue;
                bool sameHeight = Matches(a.displacedHash, b.displacedHash), sameTopology = Matches(a.topologyHash, b.topologyHash),
                    sameMask = Matches(a.oceanMaskHash, b.oceanMaskHash);
                bool witnesses = a.stages[0].retainedWitnesses > 0 && b.stages[0].retainedWitnesses > 0 &&
                    Final(a).retainedWitnesses > 0 && Final(b).retainedWitnesses > 0;
                bool comparable = sameHeight && sameTopology && sameMask && witnesses;
                if (!comparable)
                {
                    summary.Row(group.Key, label, sameHeight, sameTopology, sameMask, false);
                    notes.Add($"- **Seed {group.Key} {label}** {(sameHeight && sameTopology && sameMask ? "lacks retained-water witnesses" : "has different initial fingerprints")}. Spatial comparisons were withheld.");
                    continue;
                }

                var originals = Isolated(Original(a)).ToArray();
                var startIndex = new SpatialIndex(originals);
                var aFinal = Isolated(Final(a)).ToArray();
                var bFinal = Isolated(Final(b)).ToArray();
                var aIndex = new SpatialIndex(aFinal);
                var bIndex = new SpatialIndex(bFinal);
                var bInfill = new SpatialIndex(Isolated(b.stages[1]));
                var bCoastalStage = b.stages.FirstOrDefault(s => s.stage == "after-coastal-correction");
                var bCoastal = bCoastalStage == null ? null : new SpatialIndex(Isolated(bCoastalStage));
                var correctionSites = (b.coastalSites ?? Array.Empty<GeodesicCoastalCorrection.Site>()).ToDictionary(s => s.floor);
                var bOriginal = new SpatialIndex(Isolated(Original(b)));
                var aTerminals = a.terminals.Where(t => t.regionFloor >= 0).ToLookup(t => t.regionFloor);
                var seenB = new HashSet<int>();
                int disappeared = 0, raisedClosed = 0, downhill = 0, inlandModified = 0;
                foreach (var anchor in originals.Select(c => (Site: c, Stage: "displaced"))
                    .Concat(aFinal.Where(c => startIndex.Match(c).Site == null).Select(c => (Site: c, Stage: "baseline-final"))))
                {
                    var site = anchor.Site;
                    var before = aIndex.Match(site);
                    var after = bIndex.Match(site);
                    var atInfill = bInfill.Match(site).Site;
                    var postCorrection = bCoastal == null ? null : bCoastal.Match(site).Site;
                    correctionSites.TryGetValue(atInfill?.floor ?? site.floor, out var correction);
                    var initialB = bOriginal.Match(site).Site;
                    if (after.Site != null) seenB.Add(after.Site.floor);
                    var cohort = before.Site ?? site;
                    var geography = limits.Classify(a, cohort);
                    var sources = before.Site == null ? Array.Empty<int>() : aTerminals[before.Site.floor]
                        .SelectMany(t => t.sourceTriangles).Distinct().Where(id => IsSet(a, id, Audit.ParcelSampled) && IsSet(b, id, Audit.ParcelSampled)).ToArray();
                    int rawGains = sources.Count(id => !IsSet(a, id, Audit.RawTinOcean) && IsSet(b, id, Audit.RawTinOcean));
                    int logicalGains = sources.Count(id => !IsSet(a, id, Audit.LogicalOcean) && IsSet(b, id, Audit.LogicalOcean));
                    int closedAfter = sources.Count(id => IsSet(b, id, Audit.LogicalClosed));
                    // Counts are comparable on the shared original footprint. A new
                    // post-displacement feature may have no corresponding infill anchor.
                    double liftArea = anchor.Stage == "displaced" && initialB != null ? initialB.infillFootprint - site.infillFootprint : 0d;
                    double liftVolume = anchor.Stage == "displaced" && initialB != null ? initialB.infillVolume - site.infillVolume : 0d;
                    bool raised = liftVolume > 0d || correction?.accepted == true;
                    bool gone = before.Site != null && after.Site == null && Final(b).retainedWitnesses > 0;
                    string terrain = gone ? "submerged-footprint-disappeared" :
                        raised ? "raised" : liftVolume < 0d ? "less-infill" : "no-net-infill-change-on-anchor";
                    if (geography == "coastal-candidate")
                    {
                        if (gone) disappeared++;
                        if (raised && closedAfter > 0) raisedClosed++;
                        if (rawGains > 0) downhill++;
                    }
                    if (geography == "substantial-inland" && (liftVolume != 0d || gone ||
                        before.Site != null && after.Site != null &&
                        (before.Site.footprint != after.Site.footprint || before.Site.depth != after.Site.depth))) inlandModified++;
                    pairs.Row(group.Key, label, geography, anchor.Stage, site.floor, site.direction.x, site.direction.y, site.direction.z,
                        before.Site?.floor, after.Site?.floor, atInfill?.floor, before.Count, after.Count, after.Alternatives,
                        before.Site?.footprint, after.Site?.footprint, liftArea, liftVolume, site.renderOnly,
                        Optional(before.Site?.networkTerminals ?? -1), Optional(after.Site?.networkTerminals ?? -1),
                        sources.Length, rawGains, logicalGains, closedAfter, terrain,
                        postCorrection?.floor, correction?.reason, correction?.productionPrimary);
                }
                // A relict extending beyond its original footprint is not a new basin.
                var fresh = bFinal.Where(c => !seenB.Contains(c.floor) && aIndex.Match(c).Site == null &&
                    startIndex.Match(c).Site == null).ToArray();
                foreach (var site in fresh)
                    pairs.Row(group.Key, label, limits.Classify(b, site), "comparison-final", site.floor,
                        site.direction.x, site.direction.y, site.direction.z, null, site.floor, null, 0, 0, 0, null,
                        site.footprint, site.infillFootprint, site.infillVolume, site.renderOnly, null, site.networkTerminals, 0, 0, 0, 0, "new-isolated");
                PairMouths(a, b, label, mouths);
                int? gapDelta = a.renderedContactAvailable && b.renderedContactAvailable ? Missing(b) - Missing(a) : (int?)null;
                int? unresolvedDelta = a.drainageAvailable && b.drainageAvailable ? Unresolved(b) - Unresolved(a) : (int?)null;
                summary.Row(group.Key, label, true, true, true, true,
                    limits.CoastalWindow ? (object)disappeared : null, limits.CoastalWindow ? (object)raisedClosed : null,
                    limits.CoastalWindow ? (object)downhill : null, limits.InlandWindow ? (object)inlandModified : null,
                    fresh.Length, unresolvedDelta, gapDelta, b.connectedTinLand - a.connectedTinLand,
                    b.connectedSimulationLand - a.connectedSimulationLand, b.corridors.fillVolume - a.corridors.fillVolume,
                    b.corridors.cutVolume - a.corridors.cutVolume, CoastalRunoff(b, limits) - CoastalRunoff(a, limits),
                    b.coastalSites?.Count(s => s.accepted), b.coastalSites?.Count(s => s.productionPrimary),
                    b.coastalMode != null && a.coastalMode != null ? (object)(b.retainedInlandSeas - a.retainedInlandSeas) : null,
                    b.coastalMode != null ? (object)b.correctionConnectedWaterChanges : null,
                    group.First(p => p.Key.variant == comparison.To).Value.generationMs - group.First(p => p.Key.variant == comparison.From).Value.generationMs);
                notes.Add(FormattableString.Invariant($"- Seed {group.Key} {label} matched initial fingerprints. New isolated areas {fresh.Length}, unresolved terminal change {unresolvedDelta?.ToString() ?? "unavailable"}, rendered mouth gap change {gapDelta?.ToString() ?? "unavailable"}, corridor fill change {b.corridors.fillVolume - a.corridors.fillVolume:G6}, corridor cut change {b.corridors.cutVolume - a.corridors.cutVolume:G6}."));
                if (limits.CoastalWindow || limits.InlandWindow)
                    notes.Add($"  Screened coastal footprints gone {(limits.CoastalWindow ? disappeared.ToString() : "unavailable")}, raised with closed witnesses {(limits.CoastalWindow ? raisedClosed.ToString() : "unavailable")}, gained raw TIN ocean witnesses {(limits.CoastalWindow ? downhill.ToString() : "unavailable")}, substantial inland footprints changed {(limits.InlandWindow ? inlandModified.ToString() : "unavailable")}.");
            }
        }
        pairs.Save(directory, "paired-components");
        summary.Save(directory, "paired-comparisons");
        mouths.Save(directory, "paired-mouths");
        return notes;
    }

    private static void PairMouths(Audit a, Audit b, string comparison, Csv rows)
    {
        if (!a.renderedContactAvailable || !b.renderedContactAvailable) return;
        var before = a.terminals.Where(t => !string.IsNullOrEmpty(t.contact)).ToDictionary(t => t.id);
        var after = b.terminals.Where(t => !string.IsNullOrEmpty(t.contact)).ToDictionary(t => t.id);
        foreach (string id in before.Keys.Union(after.Keys).OrderBy(id => id, StringComparer.Ordinal))
        {
            before.TryGetValue(id, out var x);
            after.TryGetValue(id, out var y);
            if (x != null && y != null && x.contact == y.contact) continue;
            string evidence = x == null || y == null ? "unmatched-mouth" :
                x.contact == "Gap" && y.contact == "Contact" ? "presentation-contact-gained" :
                x.contact == "Contact" && y.contact == "Gap" ? "presentation-contact-lost" : "contact-evidence-changed";
            rows.Row(a.seed, comparison, x?.id, y?.id, x?.contact, y?.contact, evidence);
        }
    }

    private static bool IsSet(Audit a, int source, byte flag) =>
        a.sourceOutcomes != null && source >= 0 && source < a.sourceOutcomes.Length && (a.sourceOutcomes[source] & flag) != 0;
    private static bool Matches(string a, string b) => !string.IsNullOrEmpty(a) && StringComparer.Ordinal.Equals(a, b);
    internal static int Missing(Audit a) => a.terminals.Count(t => t.contact == "Gap");
    private static int Unresolved(Audit a) => a.terminals.Count(t => t.located && t.destination == "Unresolved");
    private static double? CoastalRunoff(Audit audit, Thresholds limits) =>
        limits.CoastalWindow && audit.drainageAvailable && Final(audit).primaryWitnesses > 0
            ? (double?)Isolated(Final(audit)).Where(c => limits.Coastal(audit, c)).Sum(c => c.runoff) : null;
    private static object Optional(double measurement) => measurement >= 0d ? (object)measurement : null;

    private static string Distribution(IEnumerable<double> source)
    {
        var values = source.Where(v => v >= 0d).OrderBy(v => v).ToArray();
        if (values.Length == 0) return "";
        return string.Join("/", new[] { .1, .5, .9 }.Select(q => values[(int)(q * (values.Length - 1))].ToString("G8", CultureInfo.InvariantCulture)));
    }

    private static void WriteSummary(string directory, CoastalAuditCampaign.Manifest manifest, Dictionary<Job, Run> completed,
        List<string> pairs, List<string> sensitivity, Thresholds limits)
    {
        bool global = manifest.experiments.Any(job => job.globalTerrain);
        var text = new StringBuilder(global ? "# Global terrain audit campaign\n\n" : "# Coastal terrain audit campaign\n\n");
        text.AppendLine($"Completed {completed.Count}/{manifest.experiments.Length} experiments. Git revision `{manifest.revision}`. Unity `{manifest.unityVersion}`.");
        if (!string.IsNullOrEmpty(manifest.warning)) text.AppendLine().AppendLine(manifest.warning);
        if (global)
        {
            text.AppendLine().AppendLine("Terrain variants use T0 as the same-seed control. See `global-terrain-contrasts.csv` for changes by stage, sea band and basin class.");
            text.AppendLine("See `global-terrain-surfaces.csv`, `global-terrain-basins.csv` and `global-terrain-networks.csv` for measured values. Profiles and effective settings are in each stored `audit.json`.");
        }
        text.AppendLine().AppendLine("Coastal candidates are screened by geography. Retained runoff is an impact measurement. Large inland basins are reported separately.");
        text.AppendLine(limits.CoastalWindow ? "The coastal window is active." : "Coastal counts are unclassified until a diameter and primary-ocean proximity limit are supplied.");
        text.AppendLine(limits.InlandWindow ? "The substantial inland window is active." : "Substantial inland modification counts need both inland thresholds.");
        text.AppendLine("See `analysis-settings.json` for the exact limits and regenerate reports without generating planets.");
        text.AppendLine().AppendLine("## Paired results").AppendLine();
        foreach (string row in pairs) text.AppendLine(row);
        if (pairs.Count == 0) text.AppendLine("No completed pair is available.");
        text.AppendLine().AppendLine("## Existing coastal river networks").AppendLine();
        text.AppendLine("These comparisons use A and a fixed geography window of 2% equivalent diameter relative to radius and at most four primary-ocean render edges.");
        foreach (string row in sensitivity) text.AppendLine(row);
        if (sensitivity.Count == 0) text.AppendLine("No coastal-correction comparison is available.");
        text.AppendLine("See `coastal-network-impact.csv` for ranked pockets, `coastal-network-terminals.csv` for paired source evidence, and `coastal-network-rejections.csv` for rejection reasons on baseline network pockets. A terminal can have different outcomes across its sampled network sources.");
        text.AppendLine().AppendLine("Exact initial heights, indexed topology and initial ocean masks must match before overlap comparisons. Component matches use shared render vertices with floor and location tie-breaks. Small overlaps and splits are review evidence.");
        text.AppendLine("A raw TIN ocean gain follows the same sampled source triangle in the production TIN. Lake or corridor delivery can change independently. Rendered contact changes use exact logical mouth identities and are reported separately.");
        text.AppendLine("Earlier stages contain terrain observations. Final terminal results use the authoritative post-carving TIN and the existing lake, corridor and presentation results.");
        text.AppendLine("Coastal correction has its own stage and proposal reports. Grade values are rise over arc length. Search counters describe visited states and rejected edges. The trace report records endpoint corners as render vertex, coarse component, coarse ocean mask, frozen retained witness and exposed primary witness. Archived audits may lack attempt and trace details.");
        text.AppendLine("Areas and volumes are render-vertex estimates. Unseeded regions and unavailable evidence are distinct from measured isolated regions. Check `sites.csv` for representative locations and `incomplete.csv` for unfinished or failed jobs.");
        CoastalAuditCampaign.Write(Path.Combine(directory, "summary.md"), text.ToString());
    }
}
