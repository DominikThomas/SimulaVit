using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Serializable observation only. Vertex and triangle IDs refer to the topology fingerprint.
[Serializable]
internal sealed class GeodesicCoastalAuditResult
{
    internal const byte ParcelSampled = 1, RawTinOcean = 2, LogicalOcean = 4, ViaCorridor = 8, ViaLake = 16, LogicalClosed = 32;

    public int seed, renderSubdivision, simulationSubdivision, corridorCandidates, corridorConnections;
    public float radius, sea;
    public string displacedHash, topologyHash, oceanMaskHash, cacheProvenance;
    public bool drainageAvailable, renderedContactAvailable, parcelReplay;
    public double auditMs, parcelAccountingMs, totalCatchment, totalRunoff;
    public int connectedTinLand, connectedSimulationLand, isolatedTinOcean, dryTinOcean;
    public double connectedTinLandArea, connectedSimulationLandArea, isolatedTinOceanArea, dryTinOceanArea;
    public Edits infill, coastalCorrection, carving, corridors, convertedLakeBeds;
    public string coastalMode, coastalSkipReason;
    public double coastalCorrectionMs;
    public int retainedInlandSeas, correctionConnectedWaterChanges, correctionProtectedPocketChanges, correctionProposedNewIsolated;
    public GeodesicCoastalCorrection.Site[] coastalSites;
    public Surface[] stages;
    public Endpoint[] terminals;
    public byte[] sourceOutcomes;
#if UNITY_EDITOR
    public GeodesicGlobalTerrainAudit.Result globalTerrain;
#endif

    [Serializable]
    internal struct Edits
    {
        public int raisedVertices, loweredVertices, formerComponentsTouched, formerComponentsGone, newComponents;
        public double raisedArea, loweredArea, fillVolume, cutVolume, maxRaise, maxCut, newlySubmergedArea, newlyDryArea;
    }

    [Serializable]
    internal sealed class Surface
    {
        public string stage;
        public int retainedWitnesses, primaryWitnesses, connectedVertices;
        public bool terminalEvidenceAvailable;
        public double area, volume;
        public Component[] components;

        internal static Surface From(string name, GeodesicCoastalTerrainAudit.Stage stage,
            GeodesicCoastalTerrainAudit survey, GeodesicOceanConnectivity authority, float[] displaced, float[] infilled,
            bool terminalEvidenceAvailable)
        {
            var components = new Component[stage.Regions.Count];
            var indices = new int[components.Length];
            var simulationMemberships = new HashSet<int>[components.Length];
            for (int i = 0; i < components.Length; i++)
            {
                var region = stage.Regions[i];
                components[i] = new Component
                {
                    floor = region.Floor, direction = survey.Graph.CellDirections[region.Floor], vertices = new int[region.Vertices],
                    footprint = region.Area, diameter = region.Diameter, depth = survey.Sea - region.Minimum, volume = region.Volume,
                    meanRelativeElevation = region.WeightedRadius / region.Area - survey.Sea,
                    primaryDistance = Available(region.PrimaryDistance), anyOceanDistance = Available(region.Distance),
                    primaryEdges = region.PrimaryEdges == int.MaxValue ? -1 : region.PrimaryEdges,
                    primaryCrest = Available(region.PrimaryCrest), anyOceanCrest = Available(region.Crest),
                    primaryBarrier = Available(Math.Max(0d, region.PrimaryCrest - survey.Sea)),
                    rimRelief = Available(region.RimMax - region.RimMin),
                    terminals = terminalEvidenceAvailable ? region.Terminals : -1,
                    networkTerminals = terminalEvidenceAvailable ? region.NetworkTerminals : -1,
                    catchment = terminalEvidenceAvailable ? region.Catchment : -1d,
                    runoff = terminalEvidenceAvailable ? region.Runoff : -1d
                };
            }
            for (int v = 0; v < stage.Labels.Length; v++)
            {
                int label = stage.Labels[v];
                if (label < 0) continue;
                var component = components[label];
                component.vertices[indices[label]++] = v;
                int simulation = survey.Cells[v], id = authority.ComponentId[simulation];
                if (id >= 0)
                {
                    (simulationMemberships[label] ??= new HashSet<int>()).Add(id);
                    component.excludedSimulationBasin |= authority.PotentialLakeBasin[simulation];
                }
                float lift = infilled[v] - displaced[v];
                if (lift <= survey.Tolerance) continue;
                double area = survey.Area(v);
                component.infillFootprint += area;
                component.infillVolume += area * lift;
            }
            for (int i = 0; i < components.Length; i++)
            {
                components[i].simulationComponents = simulationMemberships[i]?.OrderBy(id => id).ToArray() ?? Array.Empty<int>();
                components[i].renderOnly = components[i].simulationComponents.Length == 0;
            }
            return new Surface
            {
                stage = name, retainedWitnesses = stage.Seeds, primaryWitnesses = stage.PrimarySeeds,
                terminalEvidenceAvailable = terminalEvidenceAvailable,
                connectedVertices = stage.ConnectedVertices, components = components,
                area = components.Sum(r => r.footprint), volume = components.Sum(r => r.volume)
            };
        }
    }

    [Serializable]
    internal sealed class Component
    {
        public int floor, primaryEdges, terminals, networkTerminals;
        public Vector3 direction;
        public int[] vertices, simulationComponents;
        public bool renderOnly, excludedSimulationBasin;
        public double footprint, diameter, depth, volume, meanRelativeElevation, primaryDistance, anyOceanDistance,
            primaryCrest, anyOceanCrest, primaryBarrier, rimRelief, catchment, runoff, infillFootprint, infillVolume;
    }

    [Serializable]
    internal sealed class Endpoint
    {
        public string id, kind, destination, evidence, corridor, contact, route, contactReason;
        public bool located, inNetwork, maskDisagreement, radialOnly, infilled, carved;
        public int regionFloor = -1, facet = -1, firstBasin = -1, primaryEdges = -1, parcels;
        public Vector3 position;
        public int[] sourceTriangles;
        public double catchment, runoff, basinFootprint, primaryDistance = -1, exposedDistance = -1, firstSpill = -1,
            primaryCrest = -1, oceanCrest = -1, terrainRelativeSea, routingRelativeSea, finalSampleRelativeSea, renderGap = -1;
    }

    internal static Endpoint[] Terminals(GeodesicCoastalAudit.Drainage drainage, List<GeodesicCoastalAudit.TerminalSite> sites, float sea)
    {
        if (drainage == null) return Array.Empty<Endpoint>();
        var records = new List<Endpoint>(drainage.Terminals.Count);
        foreach (var site in sites)
        {
            var end = site.Terminal.End;
            records.Add(new Endpoint
            {
                id = end.TerminalId, kind = end.Type, destination = end.Destination.ToString(),
                evidence = site.Category, corridor = site.Corridor, located = end.Point.HasValue,
                position = site.Position, facet = end.Point?.Triangle ?? -1, firstBasin = end.Basin?.Id ?? -1,
                regionFloor = site.Region?.Floor ?? -1, inNetwork = site.Terminal.InNetwork,
                maskDisagreement = site.MaskDisagreement, radialOnly = site.RadialOnly, infilled = site.Infilled, carved = site.Carved,
                primaryEdges = site.PrimaryEdges == int.MaxValue ? -1 : site.PrimaryEdges,
                primaryDistance = Available(site.PrimaryDistance), exposedDistance = Available(site.Distance),
                firstSpill = Available(end.Basin?.SpillElevation ?? double.NaN),
                primaryCrest = Available(site.PrimaryCrest), oceanCrest = Available(site.Crest),
                terrainRelativeSea = end.Point.HasValue ? site.TerrainRadius - sea : 0d,
                routingRelativeSea = end.Point.HasValue ? site.RoutingRadius - sea : 0d,
                finalSampleRelativeSea = end.Point.HasValue ? site.FinalSampleRadius - sea : 0d,
                catchment = site.Terminal.Area, runoff = site.Terminal.Runoff, parcels = site.Terminal.Parcels,
                basinFootprint = end.Basin?.Area ?? 0d,
                sourceTriangles = site.Terminal.SourceTriangles?.Distinct().OrderBy(id => id).ToArray() ?? Array.Empty<int>()
            });
        }
        foreach (var terminal in drainage.Terminals.Values)
        {
            var contact = terminal.Contact;
            if (contact == null) continue;
            Vector3? position = contact.Logical ?? contact.Expected ?? contact.End;
            records.Add(new Endpoint
            {
                id = terminal.End.TerminalId, kind = terminal.End.Type, destination = terminal.End.Destination.ToString(),
                contact = contact.State.ToString(), route = contact.Route, contactReason = contact.Reason,
                located = position.HasValue, position = position.GetValueOrDefault(), facet = terminal.End.Point?.Triangle ?? -1,
                catchment = terminal.Area, runoff = terminal.Runoff, parcels = terminal.Parcels,
                renderGap = Available(contact.Distance), sourceTriangles = Array.Empty<int>()
            });
        }
        return records.OrderBy(r => r.id, StringComparer.Ordinal).ToArray();
    }

    private static double Available(double value) => double.IsFinite(value) ? value : -1d;
}
