using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A joint's panel zone and an area's edge release, given by the rows the Engine keeps under SAP2000's table names
/// ("Joint Panel Zone Assignments", "Area Edge Release Assignments": assign_joint_data and assign_shell_data), written
/// into the .EDB as ETABS 23.2 saved them in E1 of pc-captures/tonight (2026-12-14: PointObj.SetPanelZone on 5@Story1
/// gave POINTASSIGN "5" "Story1" PANELZONE "PZone2"; edge 1 of CPM-F2 released for moment). The every-command test on
/// 00-base dropped both silently (they were taken for SAP2000's own tables only). Only what E1 and series 3 prove is
/// written: a panel zone with elastic properties from the column, no doubler, beams to other objects, axes from the
/// column (EdbEdits.AddPanelZone). An edge's release, each direction with its spring or without (AS1a, 2026-12-23), is given by
/// SAP2000's rows or by the ones of ETABS's and SAFE's own form ("Area Assignments - Edge Releases"), which a file's releases are
/// read into. Another panel zone, or one taken off, is refused by name.
/// </summary>
public static partial class EdbSave
{
    const string PanelZoneTable = "Joint Panel Zone Assignments";

    static List<Dictionary<string, string>> RowsOf(Assign? a, string table) =>
        a?.Tables?.FirstOrDefault(t => t.Key.Equals(table, StringComparison.OrdinalIgnoreCase)).Value ?? [];

    static string Rows(List<Dictionary<string, string>> rows) => System.Text.Json.JsonSerializer.Serialize(rows);

    static bool Zero(Dictionary<string, string> row, string key) =>
        row.GetValueOrDefault(key) is not { Length: > 0 } v || E2kText.TryNumber(v, out var x) && x == 0;

    /// <summary>The panel zones and edge releases the Engine gave that the file does not hold yet, as steps.</summary>
    static void PanelEdgePlan(StructuralModel before, StructuralModel planned, ProgramFile file, EdbModel.ObjectNames names,
        List<(string What, Action<EdbEdits> Step)> plan, List<string> edits, List<string> refused)
    {
        var opened = new Lazy<ProgramModel>(() => ProgramModel.Open(file));
        foreach (var a in planned.PointAssigns)
        {
            var rows = RowsOf(a, PanelZoneTable);
            var was = RowsOf(before.PointAssigns.FirstOrDefault(b => b.Point == a.Point && b.Story == a.Story), PanelZoneTable);
            if (Rows(rows) == Rows(was)) continue;
            var label = $"joint {a.Point} at {a.Story}: panel zone";
            if (rows is not [var row] || was.Count > 0) { refused.Add($"{label} {Rows(rows)} (only a new one is written)"); continue; }
            var fromColumn = (row.GetValueOrDefault("PZFrom") ?? "").Equals("Elastic", StringComparison.OrdinalIgnoreCase)
                && Zero(row, "DoublerPl") && Zero(row, "MajorStiff") && Zero(row, "MinorStiff") && (row.GetValueOrDefault("LinkProp") ?? "").Length == 0
                && (row.GetValueOrDefault("PZConnect") is not { Length: > 0 } c || c.Equals("Beams to Other Objects", StringComparison.OrdinalIgnoreCase))
                && (row.GetValueOrDefault("AxesFrom") is not { Length: > 0 } x || x.Equals("Column", StringComparison.OrdinalIgnoreCase))
                && (row.GetValueOrDefault("Angle") is not { Length: > 0 } || Zero(row, "Angle"));
            if (!fromColumn) { refused.Add($"{label} {Rows(rows)} (only elastic properties from the column, no doubler, beams to other objects and axes from the column are proven)"); continue; }
            if (!names.Joints.TryGetValue((a.Point, a.Story), out var unique)) { refused.Add($"{label} (a joint the file has not got yet)"); continue; }
            if (EdbEdits.PanelZoneOf(opened.Value, unique) is not null) continue;
            plan.Add((label + " from the column", e => e.AddPanelZone(unique)));
            edits.Add(label + " from the column");
        }
        var wasAreas = before.AreaAssigns.GroupBy(a => (a.Label, a.Story)).ToDictionary(g => g.Key, g => g.First());
        foreach (var a in planned.AreaAssigns)
        {
            var ((now, odd), had) = (EdgesOf(a), EdgesOf(wasAreas.GetValueOrDefault((a.Label, a.Story))).Edges);
            var label = $"area {a.Label} at {a.Story}: edge release";
            if (odd.Count > 0) { refused.Add($"{label} {string.Join("; ", odd)} (a row with no edge number, or a direction or stiffness ETABS has not got)"); continue; } // ETABS itself
            var known = names.Areas.GetValueOrDefault((a.Label, a.Story));
            // What the file itself holds counts, not only the rows: a release given by SAP2000's form in an earlier save is in its record.
            if (known is not null && (now.Count > 0 || had.Count > 0)) had = EdbEdits.EdgeReleasesOf(opened.Value, known);
            // A floor in the other order of corners (Reverse Local 3 Axis) keeps each release on its edge as its record is turned, so the
            // edges are set as they are wanted then, whatever the turn made of them.
            if (known is not null && SameEdges(now, had)) continue;
            foreach (var edge in now.Keys.Union(had.Keys).Order())
            {
                var on = now.GetValueOrDefault(edge) ?? new double?[5];
                if (known is not null && SameEdge(on, had.GetValueOrDefault(edge))) continue;
                var what = $"{label} edge {edge} {EdgeText(on)}";
                plan.Add((what, e => e.SetEdgeRelease(known ?? e.AreaNamed(a.Label, a.Story), edge, on)));
                edits.Add(what);
            }
        }
    }

    static bool SameEdge(double?[]? a, double?[]? b)
    {
        for (var k = 0; k < 5; k++)
            if (a?[k] is null != b?[k] is null || Math.Abs((a?[k] ?? 0) - (b?[k] ?? 0)) > 1e-9 * Math.Abs(a?[k] ?? 0)) return false;
        return true;
    }

    static bool SameEdges(IDictionary<int, double?[]> a, IDictionary<int, double?[]> b) => a.Keys.Union(b.Keys).All(e => SameEdge(a.TryGetValue(e, out var x) ? x : null, b.TryGetValue(e, out var y) ? y : null));

    static readonly string[] EdgeWords = ["direct", "in plane", "moment", "out of plane", "twisting"];

    static string EdgeText(double?[]? release) =>
        release?.Any(r => r is not null) == true ? string.Join(", ", release.Select((r, k) => r is { } spring ? EdgeWords[k] + (spring != 0 ? " " + N(spring) : "") : "").Where(t => t.Length > 0)) : "taken off";

    /// <summary>What an area's rows release along each edge, by either table (ETABS's and SAFE's form, or SAP2000's), and the rows that
    /// say it in a way neither program does.</summary>
    static (SortedDictionary<int, double?[]> Edges, List<string> Odd) EdgesOf(Assign? a)
    {
        var (edges, odd) = (new SortedDictionary<int, double?[]>(), new List<string>());
        void One(Dictionary<string, string> row, string key, int k, string? spring)
        {
            var stiff = 0.0;
            if (k < 0 || !int.TryParse(row.GetValueOrDefault(key), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var edge)
                || spring is { Length: > 0 } && !spring.Equals("None", StringComparison.OrdinalIgnoreCase) && (!E2kText.TryNumber(spring, out stiff) || stiff < 0)) { odd.Add(Rows([row])); return; }
            if (!edges.TryGetValue(edge, out var release)) edges[edge] = release = new double?[5];
            release[k] = stiff;
        }
        foreach (var row in RowsOf(a, AssignTables.SapEdgeReleases))
        {
            var k = Array.FindIndex(SdbEdits.EdgeReleases, x => x.Name.Equals(row.GetValueOrDefault("ReleasedDOF") ?? "", StringComparison.OrdinalIgnoreCase));
            One(row, "Edge", k, k < 0 ? null : row.GetValueOrDefault(SdbEdits.EdgeReleases[k].Spring));
        }
        foreach (var row in RowsOf(a, AssignTables.EdgeReleases))
            for (var k = 0; k < 5; k++)
                if (SaysYes(row.GetValueOrDefault("R" + EdbEdits.EdgeDofs[k]))) One(row, "EdgeNumber", k, row.GetValueOrDefault("S" + EdbEdits.EdgeDofs[k]));
        return (edges, odd);
    }

    /// <summary>The written panel zones and edge releases read back against the Engine's rows. The file's own lines for
    /// a new panel zone (POINTASSIGN ... PANELZONE and the new PANELZONE property, as E1's .e2k has them) are the rows in
    /// ETABS's words, not a difference.</summary>
    static List<string> PanelEdgeDifferences(StructuralModel before, StructuralModel planned, EdbModel.ObjectNames names, byte[] written, List<string> differ)
    {
        var zones = planned.PointAssigns.Where(a => RowsOf(a, PanelZoneTable).Count == 1 && RowsOf(before.PointAssigns.FirstOrDefault(b => b.Point == a.Point && b.Story == a.Story), PanelZoneTable).Count == 0).ToList();
        // No release before and none wanted: there is none to look for, and a large file is not opened once more.
        if (zones.Count == 0 && !before.AreaAssigns.Concat(planned.AreaAssigns).Any(a => RowsOf(a, AssignTables.EdgeReleases).Count + RowsOf(a, AssignTables.SapEdgeReleases).Count > 0)) return differ;
        var file = ProgramModel.Open(ProgramFile.Read(written));
        var said = new List<string>();
        var own = new HashSet<string>(StringComparer.Ordinal);
        foreach (var a in zones)
        {
            var zone = names.Joints.TryGetValue((a.Point, a.Story), out var unique) ? EdbEdits.PanelZoneOf(file, unique) : null;
            if (zone is null) { said.Add($"joint {a.Point} at {a.Story}: the panel zone does not read back"); continue; }
            own.Add($"POINTASSIGN {E2kText.Quote(a.Point)} {E2kText.Quote(a.Story)} PANELZONE {E2kText.Quote(zone)}");
            own.Add("PANELZONE " + E2kText.Quote(zone));
        }
        var drawn = new Lazy<Dictionary<(string, string), string>>(() => EdbModel.E2kWithNames(ProgramFile.Read(written)).Names.Areas);
        // Every area, one with no release too: a new floor is a copy of another one and must not have that one's.
        var shells = (file.Section(4).Items?[2].Items ?? []).GroupBy(v => v.Field("Name")?.Text ?? "").ToDictionary(g => g.Key, g => g.First());
        foreach (var a in planned.AreaAssigns)
        {
            var want = EdgesOf(a).Edges;
            // An area this save drew has its name in the written file only.
            if (!(names.Areas.TryGetValue((a.Label, a.Story), out var unique) && shells.ContainsKey(unique))) unique = drawn.Value.GetValueOrDefault((a.Label, a.Story));
            if (unique is null || !shells.TryGetValue(unique, out var shell)) { if (want.Count > 0) said.Add($"area {a.Label} at {a.Story}: the area of its edge releases does not read back"); continue; }
            var got = EdbEdits.EdgesReleased(shell);
            string Said(IDictionary<int, double?[]> edges) => string.Join("; ", edges.Select(e => $"{e.Key} {EdgeText(e.Value)}"));
            if (!SameEdges(want, got)) said.Add($"area {a.Label} at {a.Story}: edge releases read back as {Said(got)}, the Engine has {Said(want)}");
        }
        const string fileOnly = "only in the file: ", engineOnly = "only in the Engine: ";
        // The file says the panel zone on the joint's POINTASSIGN line, beside its other words (INCLUDEINANALYSISMESH on
        // the run copy's joint 546): that line without PANELZONE "PZone2" is the Engine's line, or nothing when it is alone.
        var kept = new List<string>(differ);
        foreach (var d in differ.Where(d => d.StartsWith(fileOnly, StringComparison.Ordinal)))
        {
            var t = E2kText.Tokenize(d[fileOnly.Length..]);
            if (t.Count >= 2 && t[0] == "PANELZONE" && own.Contains("PANELZONE " + t[1])) { kept.Remove(d); continue; }
            var at = t.IndexOf("PANELZONE");
            if (t.Count < 5 || t[0] != "POINTASSIGN" || at < 3 || at + 1 >= t.Count || !own.Contains($"POINTASSIGN {t[1]} {t[2]} PANELZONE {t[at + 1]}")) continue;
            var rest = t.Take(at).Concat(t.Skip(at + 2)).ToList();
            if (rest.Count == 3) { kept.Remove(d); continue; }
            var twin = kept.FirstOrDefault(x => x.StartsWith(engineOnly, StringComparison.Ordinal) && E2kText.Tokenize(x[engineOnly.Length..]).SequenceEqual(rest));
            if (twin is not null) { kept.Remove(d); kept.Remove(twin); }
        }
        return [.. kept, .. said];
    }
}
