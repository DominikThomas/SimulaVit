using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using Audit = GeodesicCoastalAuditResult;
using Component = GeodesicCoastalAuditResult.Component;
using Job = CoastalAuditCampaign.Experiment;
using Run = CoastalAuditCampaign.Measurement;

internal static class CoastalAuditCampaignPlots
{
    private static readonly string[] Variants = { "A", "B", "C" };
    private static readonly string[] Colours = { "#236aa6", "#a35428", "#368365" };
    private const int Left = 78, Top = 30, Width = 480, Height = 190;

    internal static void Write(string directory, Dictionary<Job, Run> runs, CoastalAuditCampaignReports.Thresholds limits)
    {
        var html = new StringBuilder("<!doctype html><html lang='en'><meta charset='utf-8'><title>Coastal audit plots</title>")
            .Append("<style>body{font:16px system-ui;color:#162536;margin:2rem;background:#fbfcfe}main{display:grid;grid-template-columns:repeat(auto-fit,minmax(360px,1fr));gap:1rem}section{border:1px solid #d5dfe6;padding:1rem;background:white}svg{width:100%;height:auto}h2{font-size:1.05rem}</style>")
            .Append("<h1>Coastal audit plots</h1><p>Blue A · brown B · green C. Bars are means across available experiments. See paired-comparisons.csv for same-seed comparisons.</p><main>");
        Scatter("Depression diameter and distance to the primary ocean", "Primary ocean distance (planet units)", "Diameter (planet units)",
            c => c.primaryDistance, c => c.diameter);
        Scatter("Depression depth and footprint", "Footprint (planet units²)", "Depth (planet units)",
            c => c.footprint, c => c.depth);
        Bars("Screened coastal depressions", "Regions per experiment", r =>
            limits.CoastalWindow && r.audit.stages.Last().primaryWitnesses > 0
                ? (double?)Final(r.audit).Count(c => limits.Coastal(r.audit, c)) : null);
        Bars("Coastal river interruptions", "Distinct network terminals per experiment", r =>
            limits.CoastalWindow && r.audit.drainageAvailable && r.audit.stages.Last().primaryWitnesses > 0
                ? (double?)Final(r.audit).Where(c => limits.Coastal(r.audit, c)).Sum(c => c.networkTerminals) : null);
        Bars("Geological infill", "Original isolated footprints touched", r =>
            r.audit.stages[0].retainedWitnesses > 0 ? (double?)r.audit.stages[0].components.Count(c => c.infillFootprint > 0) : null);
        Bars("Sediment corridor terrain modification", "Fill plus cut volume (planet units³)", r => r.audit.corridors.fillVolume + r.audit.corridors.cutVolume);
        Bars("Substantial inland footprints modified by infill", "Original inland regions per experiment", r =>
            limits.InlandWindow && r.audit.stages[0].primaryWitnesses > 0 ? (double?)r.audit.stages[0].components
                .Count(c => limits.Inland(r.audit, c) && c.infillFootprint > 0) : null);
        Bars("Generation time excluding coastal audit", "Milliseconds", r => r.generationMs);
        Bars("Coastal audit time", "Milliseconds", r => r.audit.auditMs);
        CoastalAuditCampaign.Write(Path.Combine(directory, "plots.html"), html.Append("</main></html>").ToString());

        void Scatter(string title, string xLabel, string yLabel, Func<Component, double> x, Func<Component, double> y)
        {
            var groups = Variants.Select(v => runs.Where(r => r.Key.variant == v).SelectMany(r => Final(r.Value.audit))
                .Where(c => x(c) >= 0d && y(c) >= 0d).OrderBy(x).ThenBy(y).ToArray()).ToArray();
            double maxX = groups.SelectMany(g => g).Select(x).DefaultIfEmpty(1d).Max();
            double maxY = groups.SelectMany(g => g).Select(y).DefaultIfEmpty(1d).Max();
            maxX = maxX > 0d ? maxX : 1d;
            maxY = maxY > 0d ? maxY : 1d;
            Panel(title, xLabel, yLabel, maxX, maxY, showXScale: true);
            for (int group = 0; group < groups.Length; group++)
            {
                int take = Math.Min(1200, groups[group].Length);
                for (int i = 0; i < take; i++)
                {
                    var c = groups[group][i * (groups[group].Length - 1) / Math.Max(1, take - 1)];
                    html.Append(FormattableString.Invariant($"<circle cx='{Left + Width * x(c) / maxX:F2}' cy='{Top + Height * (1d - y(c) / maxY):F2}' r='2.3' fill='{Colours[group]}' opacity='.55'/>"));
                }
            }
            html.Append("</svg><p>Up to 1,200 points per configuration, sampled across the ordered x-axis. Full data in components.csv.</p></section>");
        }

        void Bars(string title, string yLabel, Func<Run, double?> measure)
        {
            var values = Variants.Select(v => runs.Where(p => p.Key.variant == v).Select(p => measure(p.Value))
                .Where(n => n.HasValue).Select(n => n.Value).ToArray()).ToArray();
            var means = values.Select(group => group.Length == 0 ? 0d : group.Average()).ToArray();
            double max = Math.Max(1e-12d, means.Max() * 1.15d);
            if (means.Max() == 0d) max = 1d;
            Panel(title, "Infill configuration", yLabel, 1, max, showXScale: false);
            for (int i = 0; i < means.Length; i++)
            {
                int center = Left + (i * 2 + 1) * Width / 6;
                double height = Height * means[i] / max;
                if (values[i].Length > 0)
                    html.Append(FormattableString.Invariant($"<rect x='{center - 35}' y='{Top + Height - height:F2}' width='70' height='{height:F2}' fill='{Colours[i]}'/>"));
                Label(center, Top + Height + 17, Variants[i] + " (n=" + values[i].Length + ")");
                Label(center, Top + Height - height - 5, values[i].Length > 0 ? Number(means[i]) : "Unavailable");
            }
            html.Append("</svg></section>");
        }

        void Panel(string title, string x, string y, double maxX, double maxY, bool showXScale)
        {
            html.Append("<section><h2>").Append(WebUtility.HtmlEncode(title)).Append("</h2><svg role='img' aria-label='")
                .Append(WebUtility.HtmlEncode(title)).Append("' viewBox='0 0 590 268'>");
            for (int i = 0; i <= 4; i++)
            {
                int line = Top + Height - i * Height / 4;
                html.Append(FormattableString.Invariant($"<path d='M{Left} {line}h{Width}' stroke='#d5dfe6'/>"));
                Label(Left - 7, line + 4, Number(maxY * i / 4d), "end");
                if (showXScale) Label(Left + Width * i / 4, Top + Height + 17, Number(maxX * i / 4d));
            }
            Label(Left + Width / 2, 255, x);
            Label(Left, 15, y, "start");
        }

        void Label(int x, double y, string value, string anchor = "middle") =>
            html.Append(FormattableString.Invariant($"<text x='{x}' y='{y:F2}' text-anchor='{anchor}' font-size='12' fill='#263949'>{WebUtility.HtmlEncode(value)}</text>"));
    }

    private static IEnumerable<Component> Final(Audit audit)
    {
        var stage = audit.stages.Last();
        return stage.retainedWitnesses > 0 ? stage.components : Enumerable.Empty<Component>();
    }

    private static string Number(double value) => value.ToString("G4", CultureInfo.InvariantCulture);
}
