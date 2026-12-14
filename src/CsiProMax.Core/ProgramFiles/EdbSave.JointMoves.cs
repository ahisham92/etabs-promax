using System.Text.RegularExpressions;
using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

public static partial class EdbSave
{
    /// <summary>One story's joint the Engine moved in plan with what meets there (G02b, ETABS 23.2 Ultimate 2026-12-14):
    /// the joint, its old and new plan point, each beam and column on it with the label it now has on that story, and the
    /// walls whose top corner it is.</summary>
    sealed record StoryJointMove(string Joint, string From, string To, double X, double Y, string Story,
        Dictionary<string, string> Frames, List<string> Walls);

    /// <summary>Finds each story joint the Engine moved to a new plan point where a wall's top corner, beams and a column's top
    /// met, as ETABS 23.2's G02b saved such a move: on that story the wall's corner takes the new point, each beam is a new
    /// line from its other end to the new point, and the column a brace from the old point one story down to the new one;
    /// the other stories keep the old lines. The file's own model is read as after the move (returned), so the rest of the
    /// plan sees nothing more to do. A move with anything else on the joint is left to the plan's own refusals.</summary>
    static (StructuralModel Before, List<StoryJointMove> Moves) StoryJointMoves(StructuralModel before, StructuralModel planned, EdbModel.ObjectNames names)
    {
        var moves = new List<StoryJointMove>();
        var stories = before.Stories.Select(s => s.Name).ToList();
        string[] StoriesOf(StructuralModel m, string label) => m.LineAssigns.Where(a => a.Label == label).Select(a => a.Story).ToArray();
        foreach (var wall in planned.Areas.Where(a => a.Kind == AreaKind.Wall && a.PointNames.Count == 4))
        {
            if (before.Areas.Find(a => a.Label == wall.Label) is not { Kind: AreaKind.Wall } was || was.PointNames.Count != 4) continue;
            var changed = Enumerable.Range(0, 4).Where(k => was.PointNames[k] != wall.PointNames[k]).ToList();
            if (changed.Count != 1) continue;
            var k0 = changed[0];
            var (from, to) = (was.PointNames[k0], wall.PointNames[k0]);
            if (before.Point(to) is not null || planned.Point(to) is not { } at || moves.Any(m => m.To == to)) continue;
            if (was.StoriesBelow.ElementAtOrDefault(k0) != 0 || wall.StoriesBelow.ElementAtOrDefault(k0) != 0) continue;
            var wallStories = before.AreaAssigns.Where(a => a.Label == wall.Label).Select(a => a.Story).ToList();
            if (wallStories.Count != 1 || !planned.AreaAssigns.Where(a => a.Label == wall.Label).Select(a => a.Story).SequenceEqual(wallStories)) continue;
            var story = wallStories[0];
            if (!names.Joints.TryGetValue((from, story), out var joint)) continue;
            // The model's stories go from the base up.
            var below = stories.IndexOf(story) > 0 ? stories[stories.IndexOf(story) - 1] : null;
            var above = stories.IndexOf(story) + 1 < stories.Count ? stories[stories.IndexOf(story) + 1] : null;
            var frames = new Dictionary<string, string>(StringComparer.Ordinal);
            var ok = true;
            foreach (var l in before.Lines.Where(l => l.PointI == from || l.PointJ == from))
            {
                var on = StoriesOf(before, l.Label);
                var here = l.Kind switch
                {
                    LineKind.Beam => l.StoriesBelowI == 0 && on.Contains(story),
                    LineKind.Column => on.Contains(story) || (above is not null && on.Contains(above)),
                    _ => on.Contains(story) || (above is not null && on.Contains(above)),
                };
                if (!here) continue;
                if (l.Kind == LineKind.Column && above is not null && on.Contains(above)) { ok = false; break; }
                if (l.Kind is not (LineKind.Beam or LineKind.Column) || StoriesOf(planned, l.Label).Contains(story)) { ok = false; break; }
                var (pi, pj, kind, belowI) = l.Kind == LineKind.Beam
                    ? (l.PointI == from ? to : l.PointI, l.PointJ == from ? to : l.PointJ, LineKind.Beam, 0)
                    : (from, to, LineKind.Brace, 1);
                var section = before.LineAssigns.First(a => a.Label == l.Label && a.Story == story).Section;
                var nu = planned.Lines.FirstOrDefault(n => n.Kind == kind && n.PointI == pi && n.PointJ == pj && n.StoriesBelowI == belowI
                    && before.Line(n.Label) is null && StoriesOf(planned, n.Label).SequenceEqual([story])
                    && planned.LineAssigns.First(a => a.Label == n.Label).Section == section && !frames.ContainsValue(n.Label));
                if (nu is null || !names.Frames.ContainsKey((l.Label, story))) { ok = false; break; }
                frames[l.Label] = nu.Label;
            }
            // Nothing else on the joint: no floor corner on that story, nothing from the story above standing on it.
            if (ok && before.Areas.Any(a => a.Label != wall.Label && Enumerable.Range(0, a.PointNames.Count).Any(k => a.PointNames[k] == from
                    && before.AreaAssigns.Any(x => x.Label == a.Label && (a.StoriesBelow.ElementAtOrDefault(k) == 0 ? x.Story == story : x.Story == above)))))
                ok = false;
            if (!ok || below is null) continue;
            moves.Add(new StoryJointMove(joint, from, to, at.X, at.Y, story, frames, [wall.Label]));
        }
        if (moves.Count == 0) return (before, moves);

        // The file's model as after the move: the old labels' rows on that story under the new labels, the new lines and
        // point, and the wall's corner.
        var text = E2kWriter.Write(before);
        foreach (var m in moves)
            foreach (var (old, nu) in m.Frames)
                text = Regex.Replace(text, @"""" + Regex.Escape(old) + @"""(\s+)""" + Regex.Escape(m.Story) + @"""", x => $"\"{nu}\"{x.Groups[1].Value}\"{m.Story}\"");
        var after = WithTables(E2kReader.Read(text), before);
        foreach (var m in moves)
        {
            after.Points.Add(new PlanPoint { Name = m.To, X = m.X, Y = m.Y });
            foreach (var (old, nu) in m.Frames)
            {
                var l = after.Line(old)!;
                after.Lines.Add(l.Kind == LineKind.Beam
                    ? new LineObject { Label = nu, Kind = LineKind.Beam, PointI = l.PointI == m.From ? m.To : l.PointI, PointJ = l.PointJ == m.From ? m.To : l.PointJ, Extra = [.. l.Extra] }
                    : new LineObject { Label = nu, Kind = LineKind.Brace, PointI = m.From, PointJ = m.To, StoriesBelowI = 1, Extra = [.. l.Extra] });
                if (names.Frames.Remove((old, m.Story), out var unique)) names.Frames[(nu, m.Story)] = unique;
            }
            foreach (var w in m.Walls)
            {
                var a = after.Areas.Find(x => x.Label == w)!;
                for (var k = 0; k < a.PointNames.Count; k++) if (a.PointNames[k] == m.From && a.StoriesBelow.ElementAtOrDefault(k) == 0) a.PointNames[k] = m.To;
            }
            if (names.Joints.Remove((m.From, m.Story), out var j)) names.Joints[(m.To, m.Story)] = j;
        }
        return (after, moves);
    }
}
