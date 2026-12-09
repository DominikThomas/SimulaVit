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
        var pairSummary = Compare(directory, completed, limits);
        WriteSummary(directory, manifest, completed, pairSummary, limits);
        CoastalAuditCampaignPlots.Write(directory, completed, limits);
    }

    private static void ExportExperiments(string directory, Dictionary<Job, Run> completed, Thresholds limits)
    {
        var experiments = new Csv("seed,variant,displaced_hash,topology_hash,ocean_mask_hash,cache_provenance,parcel_replay,sea_radius,sim_level,render_level,generation_ms,audit_ms,combined_ms,drainage_available,contact_available,connected_tin_land,connected_sim_land,isolated_tin_ocean,dry_tin_ocean,connected_tin_land_area,connected_sim_land_area,isolated_tin_ocean_area,dry_tin_ocean_area,infill_area,infill_volume,corridor_fill_area,corridor_cut_area,corridor_fill_volume,corridor_cut_volume,corridor_candidates,corridors_accepted,catchment_denominator,runoff_denominator,missing_rendered_contacts,ambiguous_contacts,coastal_regions,coastal_interrupted_terminals,substantial_inland_regions");
        var stages = new Csv("seed,variant,stage,water_witnesses,primary_witnesses,connected_vertices,isolated_components,unseeded_components,footprint,volume,diameter_p10_p50_p90,primary_distance_p10_p50_p90,depth_p10_p50_p90,primary_barrier_p10_p50_p90");
        var components = new Csv("seed,variant,stage,floor,geography,ocean_witnesses,x,y,z,samples,footprint,diameter,depth,volume,mean_relative_elevation,primary_distance,primary_edges,other_ocean_distance,primary_crest,any_ocean_crest,primary_barrier,rim_relief,simulation_components,excluded_simulation_basin,render_only,terminal_count,network_terminal_count,catchment,runoff,infill_footprint,infill_volume");
        var terminals = new Csv("seed,variant,id,kind,destination,evidence,corridor,contact,render_gap,route,contact_reason,located,x,y,z,facet,basin,basin_footprint,region_floor,primary_distance,primary_edges,exposed_ocean_distance,first_spill,primary_crest,ocean_crest,terrain_relative_sea,routing_relative_sea,final_relative_sea,infilled,carved,classification_disagreement,radial_only,network_terminal,catchment,runoff,parcels,network_source_triangles");
        var sites = new Csv("seed,variant,rank,geography,floor,x,y,z,diameter,depth,primary_edges,primary_distance,primary_barrier,catchment,runoff,network_terminals,inspection_terminal,render_only");
        var inland = new Csv("seed,variant,source,id,footprint,primary_edges,primary_distance,catchment,runoff,infill_footprint,infill_volume,infilled");
        foreach (var pair in completed)
        {
            int seed = pair.Key.seed;
            string variant = pair.Key.variant;
            var run = pair.Value;
            var a = run.audit;
            var final = Isolated(Final(a)).ToArray();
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
        }
        experiments.Save(directory, "experiments");
        stages.Save(directory, "stages");
        components.Save(directory, "components");
        terminals.Save(directory, "terminals");
        sites.Save(directory, "sites");
        inland.Save(directory, "inland-basins");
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

    private static List<string> Compare(string directory, Dictionary<Job, Run> completed, Thresholds limits)
    {
        var pairs = new Csv("seed,comparison,geography,anchor_stage,original_floor,x,y,z,baseline_floor,comparison_floor,after_infill_floor,baseline_overlap,comparison_overlap,comparison_overlaps,baseline_footprint,comparison_footprint,infill_area_on_anchor,infill_volume_on_anchor,render_only,baseline_terminals,comparison_terminals,source_witnesses,raw_downhill_gains,logical_ocean_gains,logical_closed_after,terrain_result");
        var summary = new Csv("seed,comparison,displaced_match,topology_match,ocean_mask_match,comparable,coastal_disappeared,coastal_raised_closed,coastal_downhill_witnesses,substantial_inland_modified,new_isolated,unresolved_delta,contact_gap_delta,tin_land_delta,simulation_land_delta,corridor_fill_volume_delta,corridor_cut_volume_delta");
        var mouths = new Csv("seed,comparison,baseline_id,comparison_id,baseline_contact,comparison_contact,comparison_evidence");
        var notes = new List<string>();
        foreach (var group in completed.GroupBy(p => p.Key.seed).OrderBy(g => g.Key))
        {
            var available = group.ToDictionary(p => p.Key.variant, p => p.Value.audit);
            foreach (var comparison in new[] { (From: "A", To: "B"), (From: "A", To: "C"), (From: "B", To: "C") })
            {
                string label = comparison.From + "→" + comparison.To;
                if (!available.TryGetValue(comparison.From, out var a) || !available.TryGetValue(comparison.To, out var b)) continue;
                bool sameHeight = a.displacedHash == b.displacedHash, sameTopology = a.topologyHash == b.topologyHash,
                    sameMask = a.oceanMaskHash == b.oceanMaskHash;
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
                    bool raised = liftVolume > 0d, gone = before.Site != null && after.Site == null && Final(b).retainedWitnesses > 0;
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
                        sources.Length, rawGains, logicalGains, closedAfter, terrain);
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
                    b.corridors.cutVolume - a.corridors.cutVolume);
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
        source >= 0 && source < a.sourceOutcomes.Length && (a.sourceOutcomes[source] & flag) != 0;
    internal static int Missing(Audit a) => a.terminals.Count(t => t.contact == "Gap");
    private static int Unresolved(Audit a) => a.terminals.Count(t => t.located && t.destination == "Unresolved");
    private static object Optional(double measurement) => measurement >= 0d ? (object)measurement : null;

    private static string Distribution(IEnumerable<double> source)
    {
        var values = source.Where(v => v >= 0d).OrderBy(v => v).ToArray();
        if (values.Length == 0) return "";
        return string.Join("/", new[] { .1, .5, .9 }.Select(q => values[(int)(q * (values.Length - 1))].ToString("G8", CultureInfo.InvariantCulture)));
    }

    private static void WriteSummary(string directory, CoastalAuditCampaign.Manifest manifest, Dictionary<Job, Run> completed,
        List<string> pairs, Thresholds limits)
    {
        var text = new StringBuilder("# Coastal terrain audit campaign\n\n");
        text.AppendLine($"Completed {completed.Count}/{manifest.experiments.Length} experiments. Git revision `{manifest.revision}`. Unity `{manifest.unityVersion}`.");
        if (!string.IsNullOrEmpty(manifest.warning)) text.AppendLine().AppendLine(manifest.warning);
        text.AppendLine().AppendLine("Coastal candidates are screened by geography. Retained runoff is an impact measurement. Large inland basins are reported separately.");
        text.AppendLine(limits.CoastalWindow ? "The coastal window is active." : "Coastal counts are unclassified until a diameter and primary-ocean proximity limit are supplied.");
        text.AppendLine(limits.InlandWindow ? "The substantial inland window is active." : "Substantial inland modification counts need both inland thresholds.");
        text.AppendLine("See `analysis-settings.json` for the exact limits and regenerate reports without generating planets.");
        text.AppendLine().AppendLine("## Paired results").AppendLine();
        foreach (string row in pairs) text.AppendLine(row);
        if (pairs.Count == 0) text.AppendLine("No completed pair is available.");
        text.AppendLine().AppendLine("Exact initial heights, indexed topology and initial ocean masks must match before overlap comparisons. Component matches use shared render vertices with floor and location tie-breaks. Small overlaps and splits are review evidence.");
        text.AppendLine("A raw TIN ocean gain follows the same sampled source triangle in the production TIN. Lake or corridor delivery can change independently. Rendered contact changes use exact logical mouth identities and are reported separately.");
        text.AppendLine("Earlier stages contain terrain observations. Final terminal results use the authoritative post-carving TIN and the existing lake, corridor and presentation results.");
        text.AppendLine("Areas and volumes are render-vertex estimates. Unseeded regions and unavailable evidence are distinct from measured isolated regions. Check `sites.csv` for representative locations and `incomplete.csv` for unfinished or failed jobs.");
        CoastalAuditCampaign.Write(Path.Combine(directory, "summary.md"), text.ToString());
    }
}
