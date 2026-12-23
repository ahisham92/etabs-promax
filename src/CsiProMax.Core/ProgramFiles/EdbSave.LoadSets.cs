using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Shell uniform load sets the Engine defines by ETABS's own table rows (Define > Shell Uniform Load Sets, "Shell Uniform
/// Load Sets": Name, LoadPattern, LoadValue) and gives to slabs by its assignment table (Assign > Shell Loads > Uniform
/// Load Sets, "Area Load Assignments - Uniform Load Sets"). A model with no set yet (the small sample 00-base,
/// every-command test 2026-12-06) has nothing in its text for them, so the rows were refused. They are put in ETABS's
/// .e2k words (SHELLUNIFORMLOADSET "name" LOADPAT "p" VALUE v; AREALOAD ... TYPE "UNIFLOADSET" "name", as ETABS's own
/// .e2k of J05 says them), written as ETABS 23.2 saved a new set and its assignment (edits3 130 and 131,
/// EdbEdits.AddUniformLoadSet / SetAreaLoadSet) and read back. A set the file has, given other loads by its rows, keeps its
/// record and its place, with the new loads in it (single changes on 00-base, 2026-12-23: another value, a second pattern).
/// </summary>
public static partial class EdbSave
{
    const string LoadSetTable = "Shell Uniform Load Sets";

    /// <summary>The Engine's set rows for a set the text does not hold yet or holds with other loads, and its assignment rows, in .e2k words.</summary>
    static void LoadSetLines(StructuralModel m)
    {
        var rows = m.DefinitionTables?.FirstOrDefault(kv => kv.Key.Equals(LoadSetTable, StringComparison.OrdinalIgnoreCase)).Value;
        var inText = LoadSets.Sets(m);
        if (rows is { Count: > 0 })
        {
            var lines = new List<string>();
            foreach (var g in rows.GroupBy(r => r.GetValueOrDefault("Name") ?? "", StringComparer.OrdinalIgnoreCase))
            {
                if (g.Key.Length == 0) continue;
                // The value in full (R), so the file keeps the Engine's double as it is. Only whole rows of patterns the model has; anything else stays a row the text does not say (refused).
                var words = g.Select(r => (Pattern: r.GetValueOrDefault("LoadPattern") ?? "", Ok: E2kText.TryNumber(r.GetValueOrDefault("LoadValue"), out var v), Value: v)).ToList();
                if (words.Any(w => !w.Ok || m.LoadPatterns.All(p => p.Name != w.Pattern))) continue;
                if (inText.TryGetValue(g.Key, out var said))
                {
                    if (SameLoads(said, words.Select(w => (w.Pattern, w.Value)))) continue;
                    foreach (var held in m.Passthrough.Where(s => s.Heading.Trim().Equals(LoadSets.Heading, StringComparison.OrdinalIgnoreCase)))
                        held.Lines.RemoveAll(l => E2kText.Tokenize(l) is { Count: > 1 } t && t[0].Equals("SHELLUNIFORMLOADSET", StringComparison.OrdinalIgnoreCase) && E2kText.Unquote(t[1]).Equals(g.Key, StringComparison.OrdinalIgnoreCase));
                }
                lines.AddRange(words.Select(w => $"SHELLUNIFORMLOADSET {E2kText.Quote(g.Key)}  LOADPAT {E2kText.Quote(w.Pattern)}  VALUE {w.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture)}"));
            }
            if (lines.Count > 0)
            {
                // Where ETABS's .e2k has the heading: after the frame object loads (J05).
                var raw = m.Passthrough.Find(s => s.Heading.Trim().Equals(LoadSets.Heading, StringComparison.OrdinalIgnoreCase));
                if (raw is null) m.Passthrough.Add(raw = new RawSection { Heading = LoadSets.Heading, After = "FRAME OBJECT LOADS" });
                raw.Lines.AddRange(lines);
            }
        }
        // An assignment row: the slab's set as the AREALOAD line, in place of the one it had ("" or None takes it off).
        var sets = LoadSets.Sets(m);
        foreach (var a in m.AreaAssigns)
        {
            if (a.Tables?.GetValueOrDefault(AssignTables.AreaLoadSet) is not [var row]) continue;
            var set = row.GetValueOrDefault("LoadSet") ?? "";
            var none = set.Length == 0 || set.Equals("None", StringComparison.OrdinalIgnoreCase);
            if (!none && !sets.ContainsKey(set)) continue;
            a.Tables.Remove(AssignTables.AreaLoadSet);
            if (a.Tables.Count == 0) a.Tables = null;
            m.AreaLoads.RemoveAll(x => x.Object == a.Label && x.Story == a.Story && LoadSets.SetOf(x) is not null);
            if (!none) m.AreaLoads.Add(new AreaLoad { Object = a.Label, Story = a.Story, Tokens = ["TYPE", "\"UNIFLOADSET\"", E2kText.Quote(sets.Keys.First(k => k.Equals(set, StringComparison.OrdinalIgnoreCase)))] });
        }
    }

    /// <summary>The same patterns with the same values, a value typed again as the text shows it counting as the same.</summary>
    static bool SameLoads(IEnumerable<(string Pattern, double Value)> a, IEnumerable<(string Pattern, double Value)> b) =>
        a.Select(x => (x.Pattern, N(x.Value))).SequenceEqual(b.Select(x => (x.Pattern, N(x.Value))));

    /// <summary>New sets (by name) with their loads, and sets whose loads changed, between the file and the Engine.</summary>
    static void LoadSetPlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do, Action<string> No)
    {
        var (a, b) = (LoadSets.Sets(was), LoadSets.Sets(now));
        foreach (var (name, loads) in b)
        {
            if (!a.TryGetValue(name, out var old)) { var l = loads.ToList(); Do($"add shell uniform load set {name}", e => e.AddUniformLoadSet(name, l)); }
            else if (!SameLoads(old, loads)) { var l = loads.ToList(); Do($"shell uniform load set {name}: {string.Join(", ", l.Select(x => $"{x.Pattern} {N(x.Value)}"))}", e => e.ChangeUniformLoadSet(name, l)); }
        }
        foreach (var name in a.Keys.Where(k => !b.ContainsKey(k))) No($"deleting shell uniform load set {name}");
    }
}
