using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

public static partial class EdbSave
{
    /// <summary>A wall the Engine reversed (Edit > Edit Shells > Reverse Wall Local 3 Axis, reverse_objects): the file's
    /// label on one story, its four corners the same corners the other way round. Label is filled in with ETABS's new
    /// label once the step has run.</summary>
    sealed class WallReversal
    {
        public required string Label, Story, Unique;
        public required List<string> Corners;
        public required List<int> Below;
        public string? NewLabel;
    }

    /// <summary>The walls reversed, found before the plan: the file's own model is then read as after the reverse (the
    /// Engine's corners), so the rest of the plan sees nothing changed on them, and the reverses go first
    /// (EdbEdits.ReverseWall, ETABS 23.2's saves G03 and E6, 2026-12-14).</summary>
    static List<WallReversal> WallReverses(ProgramFile file, StructuralModel before, StructuralModel target, EdbModel.ObjectNames names)
    {
        var found = new List<WallReversal>();
        // SAFE 22.7's records are ETABS 22.7's: a wall is reversed the same way there, said as not proven at the save (wall W2 of
        // Ahmed's Model-A 061520, 2026-12-23). SAFE 20.1's are not, so it stays refused by name there.
        if (file.Program.StartsWith("SAFE", StringComparison.Ordinal) && !Safe227Records.Is(file.Program, RecordCoverage.FormatVersion(file))) return found;
        foreach (var a in target.Areas)
        {
            if (a.Kind != AreaKind.Wall || before.Areas.Find(x => x.Label == a.Label) is not { Kind: AreaKind.Wall } w) continue;
            if (a.PointNames.Count != 4 || w.PointNames.Count != 4 || a.StoriesBelow.Count != 4 || w.StoriesBelow.Count != 4) continue;
            if (a.PointNames.SequenceEqual(w.PointNames) && a.StoriesBelow.SequenceEqual(w.StoriesBelow)) continue;
            if (!Reversed(w, a)) continue;
            var stories = target.AreaAssigns.Where(x => x.Label == a.Label).Select(x => x.Story).ToList();
            var wasStories = before.AreaAssigns.Where(x => x.Label == a.Label).Select(x => x.Story).ToList();
            // A wall label on several stories is one bay under several walls: no save shows one of them reversed, so it is
            // left to AreaReshapes, which says so by name.
            if (stories is not [var story] || wasStories is not [var was] || was != story || !names.Areas.TryGetValue((a.Label, story), out var unique)) continue;
            found.Add(new WallReversal { Label = a.Label, Story = story, Unique = unique, Corners = [.. a.PointNames], Below = [.. a.StoriesBelow] });
            w.PointNames = [.. a.PointNames];
            w.StoriesBelow = [.. a.StoriesBelow];
        }
        return found;
    }

    /// <summary>The same corners (plan point and story offset) the other way round, from any corner.</summary>
    static bool Reversed(AreaObject was, AreaObject now)
    {
        var w = Enumerable.Range(0, 4).Select(k => (was.PointNames[k], was.StoriesBelow[k])).Reverse().ToArray();
        var n = Enumerable.Range(0, 4).Select(k => (now.PointNames[k], now.StoriesBelow[k])).ToArray();
        return Enumerable.Range(0, 4).Any(r => Enumerable.Range(0, 4).All(k => w[(k + r) % 4] == n[k]));
    }

    static void WallReversePlan(List<WallReversal> reverses, List<(string, Action<EdbEdits>)> plan, List<string> edits)
    {
        foreach (var r in Enumerable.Reverse(reverses))
        {
            var what = $"reverse wall {r.Label} at {r.Story} (its local 3 axis)";
            plan.Insert(0, (what, e => r.NewLabel = e.ReverseWall(r.Unique)));
            edits.Insert(0, what);
        }
    }

    /// <summary>After the steps: the Engine takes the wall as ETABS keeps it, under the bay's new label (W1 to W2 in G03)
    /// with its bottom corners swapped and its top ones swapped (3 6 6 3 to 6 3 3 6), so the read-back is its model.</summary>
    static void WallReverseLabels(List<WallReversal> reverses, StructuralModel target)
    {
        foreach (var r in reverses)
        {
            if (r.NewLabel is not { } label || target.Area(r.Label) is not { } a) continue;
            var w = Enumerable.Range(0, 4).Select(k => (r.Corners[k], r.Below[k])).ToArray();
            // ETABS's order: bottom, bottom, top, top, from the wall's old second corner.
            var bottoms = Enumerable.Range(0, 4).Where(k => w[k].Item2 == w.Max(x => x.Item2)).ToList();
            var start = bottoms.Count == 2 && (bottoms[0] + 1) % 4 == bottoms[1] ? bottoms[0] : bottoms.Count == 2 && (bottoms[1] + 1) % 4 == bottoms[0] ? bottoms[1] : 0;
            var order = Enumerable.Range(0, 4).Select(k => w[(start + k) % 4]).ToArray();
            a.PointNames = order.Select(x => x.Item1).ToList();
            a.StoriesBelow = order.Select(x => x.Item2).ToList();
            if (label != r.Label) ModelOps.RenameLabels(target, new Dictionary<string, string>(), new Dictionary<string, string> { [r.Label] = label });
        }
    }
}
