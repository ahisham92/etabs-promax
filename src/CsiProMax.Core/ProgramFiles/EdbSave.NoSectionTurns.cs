using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>A wall, slab or deck the Engine gave no section, and an area with none it gave one (NoSectionAreas.SetSection).</summary>
public static partial class EdbSave
{
    /// <summary>The areas that stand where one of the file's stands, on the same points and story, one of the two with no section: the
    /// same object under a label of the other kind (N3 to M14 of refused-4, 2027-01-01). The file's own model is read as with the new
    /// label, and the labels go first, so each keeps its record, name, loads and assignments; its section follows as any other's.</summary>
    static List<(string What, Action<EdbEdits> Step)> NoSectionTurns(StructuralModel before, StructuralModel now, EdbModel.ObjectNames names)
    {
        var steps = new List<(string, Action<EdbEdits>)>();
        static string Place(AreaObject o) => string.Join(",", o.PointNames) + "|" + string.Join(",", o.StoriesBelow);
        static ILookup<(string, string), (AreaAssign On, AreaObject Of)> Areas(StructuralModel m, HashSet<(string, string)> not)
        {
            var of = m.Areas.GroupBy(a => a.Label).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
            return m.AreaAssigns.Where(a => !not.Contains((a.Label, a.Story)) && !SlabDefs.IsOpening(a) && of.ContainsKey(a.Label))
                .Select(a => (On: a, Of: of[a.Label])).ToLookup(x => (Place(x.Of), x.On.Story));
        }
        var (had, has) = (before.AreaAssigns.Select(a => (a.Label, a.Story)).ToHashSet(), now.AreaAssigns.Select(a => (a.Label, a.Story)).ToHashSet());
        if (had.SetEquals(has)) return steps;
        var gone = Areas(before, has);
        var moves = new List<(string From, string To, string Story, string Unique, AreaObject Like)>();
        foreach (var g in Areas(now, had))
            if (g.Count() == 1 && gone[g.Key].Count() == 1 && (g.First(), gone[g.Key].First()) is var (n, w) && (n.On.Section == "None") != (w.On.Section == "None")
                && (n.Of.Kind == AreaKind.Null || w.Of.Kind == AreaKind.Null) && names.Areas.TryGetValue((w.On.Label, w.On.Story), out var unique))
                moves.Add((w.On.Label, n.On.Label, w.On.Story, unique, n.Of));
        foreach (var (from, to, story, unique, like) in moves)
        {
            names.Areas.Remove((from, story));
            names.Areas[(to, story)] = unique;
            CsiProMax.Model.NoSectionAreas.Relabel(before, from, [story], to, like);
        }
        foreach (var g in moves.GroupBy(m => (m.From, m.To)))
        {
            var (all, label) = (g.Select(m => m.Unique).ToList(), g.Key.To);
            steps.Add(($"label {label} for area {g.Key.From} on {string.Join(", ", g.Select(m => m.Story))}", e => e.LabelAreas(all, label)));
        }
        return steps;
    }
}
