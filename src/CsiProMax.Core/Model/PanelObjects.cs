using System.Globalization;
using CsiProMax.E2k;

namespace CsiProMax.Model;

/// <summary>
/// What ETABS Ultimate's Draw menu draws and the Engine keeps as its own rows: line and quad strain gauges, slab
/// panels and support lines (Ahmed 2026-12-23, "try to find solutions without saves"). Each is kept with the Engine's
/// model as rows, one per point, and drawn in its views. The gauges' names, points, property and angle, and the slab
/// panels' points, are the columns of ETABS 23.2's own tables (Line/Quad Gauge Object Connectivity, Assignments -
/// Properties and - Local Axes, Slab Panel Geometry; field/table-keys, etabs-23.2-table-keys.txt). The gauges are
/// in the .EDB (EdbEdits.Gauges.cs) and the .e2k (PanelObjectsText), and so are the panels and support lines since ETABS Ultimate's own
/// saves of 2026-12-30 showed their records (EdbEdits.Panels.cs). SAFE's are still a guess (PanelsKept, docs/NOT-PROVEN.md).
/// </summary>
public static class PanelObjects
{
    /// <param name="Prefix">What a new one's number follows; a slab panel and a support line have the number alone, as in ETABS (its C1 and D1, 2026-12-31).</param>
    public sealed record Kind(string Key, string Kept, string Word, string Prefix, int Least, int Most, string? PropertyTable, bool Plan);

    public const string LineGaugeProperties = "Line Gauge Property Definitions", QuadGaugeProperties = "Quad Gauge Property Definitions";

    public static readonly IReadOnlyList<Kind> Kinds =
    [
        new("line_gauge", "model|LINE GAUGE", "line strain gauge", "LG", 2, 2, LineGaugeProperties, false),
        new("quad_gauge", "model|QUAD GAUGE", "quad strain gauge", "QG", 4, 4, QuadGaugeProperties, false),
        new("slab_panel", "model|SLAB PANEL", "slab panel", "", 3, 100, null, true),
        new("support_line", "model|SUPPORT LINE", "support line", "", 2, 100, null, true),
    ];

    /// <summary>The two gauge property tables by ETABS 23.2's own field keys and names (table-keys file, 2026-12-14).</summary>
    public static readonly IReadOnlyDictionary<string, (string Key, string Label)[]> Tables = new Dictionary<string, (string, string)[]>(StringComparer.OrdinalIgnoreCase)
    {
        [LineGaugeProperties] = [("Name", "Name"), ("Direction", "Direction"), .. Acceptance],
        [QuadGaugeProperties] = [("Name", "Name"), ("Type", "Type"), ("Direction", "Direction"), .. Acceptance],
    };

    private static (string, string)[] Acceptance =>
    [
        ("Enable", "Enable Acceptance"), ("IOPos", "IO Positive"), ("LSPos", "LS Positive"), ("CPPos", "CP Positive"),
        ("IONeg", "IO Negative"), ("LSNeg", "LS Negative"), ("CPNeg", "CP Negative"), ("Color", "Color"), ("Notes", "Notes"),
    ];

    /// <summary>One object: its corners or points in space, the gauge's property and its local axis angle.</summary>
    /// <param name="Layer">A support line's layer: A, B or Other, as ETABS's Support Line Layer list (pictures Draw/Support line layer list, Edit/Add Support Lines layer list).</param>
    public sealed record Item(string Name, string Story, IReadOnlyList<double[]> Points, string Property, double Angle, string Layer = "A");

    /// <summary>The layers of a support line, in the order of ETABS's Add Support Lines form.</summary>
    public static readonly string[] Layers = ["A", "B", "Other"];

    public static Kind Of(string key) => Kinds.FirstOrDefault(k => k.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
        ?? throw new ArgumentException($"There is no object kind '{key}'. The kinds: {string.Join(", ", Kinds.Select(k => k.Key))}.");

    public static List<Item> All(StructuralModel m, Kind kind) =>
        (m.Kept?.GetValueOrDefault(kind.Kept) ?? []).GroupBy(r => r.GetValueOrDefault("Name", "")).Select(g => new Item(g.Key, g.First().GetValueOrDefault("Story", ""),
            g.OrderBy(r => Num(r, "PointNum")).Select(r => new[] { Num(r, "GlobalX"), Num(r, "GlobalY"), Num(r, "GlobalZ") }).ToList(),
            g.First().GetValueOrDefault("Property", ""), Num(g.First(), "Angle"), g.First().GetValueOrDefault("Layer", "A"))).ToList();

    /// <summary>Draws one, or puts the new values on the one of that name; no name takes the kind's next free one.</summary>
    /// <param name="layer">A support line's layer; none keeps the one it has, and a new one goes on Layer A, as in ETABS.</param>
    public static Item Set(StructuralModel m, Kind kind, string name, string story, IReadOnlyList<double[]> points, string property, double angle, string? layer = null)
    {
        if (string.IsNullOrEmpty(layer)) layer = null;
        if (layer is not null && kind.Key != "support_line") throw new ArgumentException($"A {kind.Word} has no layer.");
        if (layer is not null) layer = Array.Find(Layers, l => l.Equals(layer, StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException($"A support line's layer is {string.Join(", ", Layers)}, not '{layer}'.");
        var level = m.StoryIndex(story);
        if (level < 0 || level == 0 && kind.Plan) throw new ArgumentException(level < 0 ? $"There is no story '{story}'." : $"A {kind.Word} is on a floor: pick its story, not the base.");
        if (points.Count < kind.Least || points.Count > kind.Most)
            throw new ArgumentException(kind.Least == kind.Most ? $"A {kind.Word} has {kind.Least} points." : $"A {kind.Word} has {kind.Least} points at least.");
        var z = m.Elevation(level);
        var at = points.Select(p => p.Length is 2 or 3 && p.All(double.IsFinite) ? new[] { p[0], p[1], p.Length == 3 && !kind.Plan ? p[2] : z } : throw new ArgumentException("A point is [x, y] or [x, y, z].")).ToList();
        for (var i = 1; i < at.Count; i++)
            if (Enumerable.Range(0, 3).All(k => Math.Abs(at[i][k] - at[i - 1][k]) < 1e-9)) throw new ArgumentException($"Two points of the {kind.Word} after each other are the same.");
        if (property.Length > 0 && (kind.PropertyTable is null || m.DefinitionTables?.GetValueOrDefault(kind.PropertyTable)?.Exists(r => r.GetValueOrDefault("Name") == property) != true))
            throw new ArgumentException(kind.PropertyTable is null ? $"A {kind.Word} has no property." : $"There is no {kind.Word} property '{property}': define it first.");
        var rows = (m.Kept ??= new(StringComparer.Ordinal)).TryGetValue(kind.Kept, out var have) ? have : m.Kept[kind.Kept] = [];
        if (name.Length == 0) for (var n = 1; ; n++) if (!rows.Exists(r => r.GetValueOrDefault("Name") == kind.Prefix + n)) { name = kind.Prefix + n; break; }
        layer ??= rows.Find(r => r.GetValueOrDefault("Name") == name)?.GetValueOrDefault("Layer") ?? "A";
        rows.RemoveAll(r => r.GetValueOrDefault("Name") == name);
        for (var i = 0; i < at.Count; i++)
        {
            var row = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Name"] = name, ["Story"] = m.Stories[level].Name, ["PointNum"] = (i + 1).ToString(CultureInfo.InvariantCulture),
                ["GlobalX"] = E2kText.Number(at[i][0]), ["GlobalY"] = E2kText.Number(at[i][1]), ["GlobalZ"] = E2kText.Number(at[i][2]),
            };
            if (property.Length > 0) row["Property"] = property;
            if (angle != 0) row["Angle"] = E2kText.Number(angle);
            if (layer != "A") row["Layer"] = layer;
            rows.Add(row);
        }
        return new Item(name, m.Stories[level].Name, at, property, angle, layer);
    }

    public static void Delete(StructuralModel m, Kind kind, string name)
    {
        var rows = m.Kept?.GetValueOrDefault(kind.Kept);
        if (rows is null || rows.RemoveAll(r => r.GetValueOrDefault("Name") == name) == 0) throw new ArgumentException($"There is no {kind.Word} '{name}'.");
        if (rows.Count == 0) m.Kept!.Remove(kind.Kept);
    }

    /// <summary>The objects follow the stories, as the joints they stand on do: each point keeps its distance under its story when
    /// the story's level changes, a story's new name is theirs, and what is on a story that is gone goes with it.
    /// <paramref name="levels"/> are the levels before the change by the stories' new names.</summary>
    public static void FollowStories(StructuralModel m, IReadOnlyDictionary<string, double> levels, IReadOnlyDictionary<string, string> rename, IReadOnlyCollection<string> gone)
    {
        foreach (var kind in Kinds)
        {
            if (m.Kept?.GetValueOrDefault(kind.Kept) is not { } rows) continue;
            rows.RemoveAll(r => gone.Contains(r.GetValueOrDefault("Story", "")));
            foreach (var r in rows)
            {
                if (rename.TryGetValue(r.GetValueOrDefault("Story", ""), out var name)) r["Story"] = name;
                var z = Num(r, "GlobalZ");
                if (levels.Where(l => l.Value >= z - ModelEdit.Tolerance).OrderBy(l => l.Value).Select(l => l.Key).FirstOrDefault() is { } story && m.StoryIndex(story) is var at and >= 0)
                    r["GlobalZ"] = E2kText.Number(m.Elevation(at) - (levels[story] - z));
            }
            if (rows.Count == 0) m.Kept.Remove(kind.Kept);
        }
    }

    private static double Num(Dictionary<string, string> r, string k) => E2kText.TryNumber(r.GetValueOrDefault(k), out var d) ? d : 0;
}
