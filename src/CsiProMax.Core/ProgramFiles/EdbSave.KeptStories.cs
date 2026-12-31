using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>Stories deleted with Keep Existing Structure at Story (StoryKeep; ETABS 23.2's saves ST2K and ST3K, 2026-12-23).</summary>
public static partial class EdbSave
{
    /// <summary>The stories the Engine deleted and kept the structure of. A story that is gone was kept when the Engine's model has the
    /// new plan points its joints would stand on. The file's own model becomes the one after it, objects under their new labels and
    /// stories, so the rest of the save sees only what else changed. Lowest first, as define_stories does it.</summary>
    static List<(string What, Action<EdbEdits> Step)> KeptStories(StructuralModel before, StructuralModel now, EdbModel.ObjectNames names)
    {
        var steps = new List<(string, Action<EdbEdits>)>();
        foreach (var gone in before.AboveBase.Select(s => s.Name).Where(n => now.StoryIndex(n) < 0).ToList())
        {
            var g = before.StoryIndex(gone);
            var top = g + 1 >= before.Stories.Count || before.IsBase(g + 1);
            if (top && before.IsBase(g - 1)) continue;
            var height = top ? -before.Stories[g].Height : before.Stories[g + 1].Height;
            var had = before.Points.ToLookup(p => (Math.Round(p.X, 6), Math.Round(p.Y, 6)));
            bool Kept(PlanPoint p) => (top ? p.Below <= height + 1e-6 : p.Below >= height - 1e-6) && had[(Math.Round(p.X, 6), Math.Round(p.Y, 6))] is var there
                && there.Any(w => Math.Abs(w.Below + height - p.Below) < 1e-6) && there.All(w => Math.Abs(w.Below - p.Below) > 1e-6);
            if (!now.Points.Any(Kept) || StoryKeep.Apply(before, gone, now) is not { } kept) continue;

            void Move<T>(Dictionary<(string, string), T> of, Func<(string, string), (string, string)?> to)
            {
                var moved = of.Select(x => (x.Key, To: to(x.Key), x.Value)).Where(x => x.To is not null).ToList();
                foreach (var x in moved) of.Remove(x.Key);
                foreach (var x in moved) of[x.To!.Value] = x.Value;
            }
            List<EdbEdits.KeptBay> Bays(Dictionary<(string Label, string Story), (string Label, string Story)> moved, Func<(string, string), IEnumerable<string>> unique, Func<string, (List<string>, List<int>)> shape) =>
                moved.GroupBy(x => x.Value.Label).Select(x => { var (p, b) = shape(x.Key); return new EdbEdits.KeptBay(x.Key, x.SelectMany(y => unique(y.Key)).ToList(), p, b); }).ToList();
            var openings = StorySpans.Openings(before).GroupBy(o => o.Label).ToDictionary(o => o.Key, o => o.First().Points, StringComparer.Ordinal);
            var lines = Bays(kept.Lines, k => names.Frames.TryGetValue(k, out var u) ? new[] { u }.Concat(names.Seconds.GetValueOrDefault(k) ?? []) : [],
                label => before.Line(label) is { } l ? ([l.PointI, l.PointJ], [l.StoriesBelowI, 0]) : throw new InvalidDataException($"The Engine has no line {label}."));
            var areas = Bays(kept.Areas, k => names.Areas.TryGetValue(k, out var u) ? [u] : [],
                label => before.Areas.Find(a => a.Label == label) is { } a ? (a.PointNames, a.StoriesBelow) : (openings[label], openings[label].Select(_ => 0).ToList()));
            Move(names.Frames, k => kept.Lines.TryGetValue(k, out var to) ? to : null);
            Move(names.Seconds, k => kept.Lines.TryGetValue(k, out var to) ? to : null);
            Move(names.Areas, k => kept.Areas.TryGetValue(k, out var to) ? to : null);
            Move(names.Joints, k => k.Item2 == gone ? (kept.Points.GetValueOrDefault(k.Item1, k.Item1), kept.Above) : null);
            steps.Add(($"delete story {gone}, its structure kept on {kept.Above}", e => e.KeepStory(gone, kept.Points, now.Points, lines, areas)));
        }
        return steps;
    }
}
