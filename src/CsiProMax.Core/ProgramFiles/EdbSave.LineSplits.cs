using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>A label parted in two because a story deleted or inserted runs past some of its frames only (StorySpans.Keep).</summary>
public static partial class EdbSave
{
    /// <summary>The frames the Engine gave a label of their own when the stories changed: on the same two plan points and story as
    /// a line of the file, which no longer has them. The file's own model is read as after the split, and the splits go first, so
    /// each frame keeps its record, name and assignments. ETABS does the same past a deleted story (ST2D, ST3D: C10 became C11); past an
    /// inserted one no save shows it.</summary>
    static List<(string What, Action<EdbEdits> Step)> LineSplits(StructuralModel before, StructuralModel now, EdbModel.ObjectNames names)
    {
        var steps = new List<(string, Action<EdbEdits>)>();
        if (before.Stories.Select(s => s.Name).SequenceEqual(now.Stories.Select(s => s.Name))) return steps;
        var had = before.Lines.Select(l => l.Label).ToHashSet(StringComparer.Ordinal);
        var stays = now.LineAssigns.Select(a => (a.Label, a.Story)).ToHashSet();
        foreach (var made in now.Lines.Where(l => l.StoriesBelowI > 0 && !had.Contains(l.Label)).ToList())
        {
            var on = now.LineAssigns.Where(a => a.Label == made.Label).Select(a => a.Story).ToHashSet(StringComparer.Ordinal);
            var from = before.Lines.Where(l => l.Kind == made.Kind && l.PointI == made.PointI && l.PointJ == made.PointJ && l.StoriesBelowI > 0 && now.Lines.Exists(n => n.Label == l.Label)
                && on.All(s => names.Frames.ContainsKey((l.Label, s)) && !stays.Contains((l.Label, s)))).ToList();
            if (on.Count == 0 || from.Count != 1) continue;
            var (old, label) = (from[0].Label, made.Label);
            var unique = on.SelectMany(s => new[] { names.Frames[(old, s)] }.Concat(names.Seconds.GetValueOrDefault((old, s)) ?? [])).ToList();
            StorySpans.SplitLine(before, old, label, on);
            foreach (var s in on)
            {
                if (names.Frames.Remove((old, s), out var u)) names.Frames[(label, s)] = u;
                if (names.Seconds.Remove((old, s), out var along)) names.Seconds[(label, s)] = along;
            }
            steps.Add(($"label {label} for the frames of {old} on {string.Join(", ", on)}{(now.Stories.Count < before.Stories.Count ? "" : NotProvenMark)}", e => e.SplitLabel(unique, label)));
        }
        return steps;
    }
}
