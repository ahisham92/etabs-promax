namespace CsiProMax.Model;

/// <summary>
/// Story Data > right-click > Delete Story > Keep Existing Structure at Story, as ETABS 23.2 did it (script ST1, 2026-12-23:
/// ST2K, Story2 of four kept onto Story3, and ST3K, Story1, the lowest, kept onto Story2; Ahmed asked for both deletes).
/// Nothing moves: every other story keeps its elevation, so the story above takes the deleted one's height, and everything on the
/// deleted story becomes the story above's. Its joints stand on new plan points, at the same place in plan and as far below the
/// story above as the two were apart; every line and area that has a corner there, or that runs past the deleted story, stands on
/// a line or area of its own under the next free label. Labels and plan points nothing uses any more go. The top story's goes to
/// the story below it the same way, its joints as far above that one (F03, 2026-12-31).
/// </summary>
public static class StoryKeep
{
    /// <summary>What a delete of a story with its structure kept changed: the names of what moved, before and after.</summary>
    public sealed class Kept
    {
        public string Gone = "", Above = "", Below = "";
        /// <summary>The deleted story's plan points, and the new one each joint there stands on.</summary>
        public Dictionary<string, string> Points = new(StringComparer.Ordinal);
        public Dictionary<(string Label, string Story), (string Label, string Story)> Lines = [], Areas = [];
        public int Objects;
    }

    /// <summary>Deletes <paramref name="gone"/> and keeps its structure on the story above. <paramref name="like"/>, when given, is a model
    /// that has it done already: new points and labels take the names they have there. Null for the model's only story.</summary>
    public static Kept? Apply(StructuralModel m, string gone, StructuralModel? like = null)
    {
        var g = m.StoryIndex(gone);
        var top = g + 1 >= m.Stories.Count || m.IsBase(g + 1);
        if (g < 1 || m.IsBase(g) || top && m.IsBase(g - 1)) return null;
        // The story its objects go to, and how far that one is above it (below it, under the top story).
        var (old, above) = (m.Stories[g], m.Stories[top ? g - 1 : g + 1]);
        var rise = top ? -old.Height : above.Height;
        var kept = new Kept { Gone = gone, Above = above.Name, Below = m.Stories[g - 1].Name };
        var lines = m.Lines.GroupBy(l => l.Label, StringComparer.Ordinal).ToDictionary(x => x.Key, x => x.First(), StringComparer.Ordinal);
        var areas = m.Areas.GroupBy(a => a.Label, StringComparer.Ordinal).ToDictionary(x => x.Key, x => x.First(), StringComparer.Ordinal);
        var openings = StorySpans.Openings(m).GroupBy(o => o.Label, StringComparer.Ordinal).ToDictionary(x => x.Key, x => x.First().Points, StringComparer.Ordinal);

        // The joints on the story, each on a new plan point as far below the story above as this one is, in the plan points' order.
        var on = new HashSet<string>(StringComparer.Ordinal);
        foreach (var a in m.LineAssigns)
            if (lines.TryGetValue(a.Label, out var l) && m.StoryIndex(a.Story) is var s)
            {
                if (s - l.BelowJ == g) on.Add(l.PointJ);
                if (s - l.BelowI == g) on.Add(l.PointI);
            }
        foreach (var a in m.AreaAssigns)
        {
            var s = m.StoryIndex(a.Story);
            if (areas.TryGetValue(a.Label, out var x)) on.UnionWith(x.PointNames.Where((_, c) => s - x.StoriesBelow.ElementAtOrDefault(c) == g));
            else if (s == g && openings.TryGetValue(a.Label, out var points)) on.UnionWith(points);
        }
        on.UnionWith(m.PointAssigns.Where(p => p.Story == gone).Select(p => p.Point));
        on.UnionWith(m.PointLoads.Where(p => p.Story == gone).Select(p => p.Object));
        foreach (var k in m.Links ?? []) { if (k.StoryI == gone) on.Add(k.PointI); if (k.StoryJ == gone) on.Add(k.PointJ); }
        // The joints' order in the file, which gives the new points their numbers: a wall's own corners as it was drawn (F03: the far one first).
        var order = new List<PlanPoint>();
        foreach (var p in m.Points.Where(p => on.Contains(p.Name)))
        {
            if (order.Contains(p)) continue;
            var wall = m.Areas.Find(a => a.Kind == AreaKind.Wall && a.PointNames.Contains(p.Name) && !m.Lines.Exists(l => a.PointNames.Contains(l.PointI) || a.PointNames.Contains(l.PointJ)));
            if (wall is null) order.Add(p);
            else order.AddRange(wall.PointNames.Where((n, c) => wall.StoriesBelow.ElementAtOrDefault(c) == 0 && on.Contains(n)).Distinct().Select(n => m.Point(n)!).Where(q => !order.Contains(q)).ToList() is { Count: > 0 } drawn && drawn.Contains(p) ? drawn : [p]);
        }
        foreach (var p in order)
        {
            var below = Math.Round(p.Below + rise, 9);
            bool There(PlanPoint x) => Math.Abs(x.X - p.X) < 1e-9 && Math.Abs(x.Y - p.Y) < 1e-9 && Math.Abs(x.Below - below) < 1e-6;
            if (m.Points.Find(There) is not { } at)
            {
                var name = like?.Points.Find(x => There(x) && m.Point(x.Name) is null)?.Name;
                if (name is null) { var n = 1; while (m.Point(n.ToString()) is not null) n++; name = n.ToString(System.Globalization.CultureInfo.InvariantCulture); }
                m.Points.Add(at = new PlanPoint { Name = name, X = p.X, Y = p.Y, Below = below, Extra = p.Extra.ToList() });
            }
            kept.Points[p.Name] = at.Name;
        }

        // Where an end d stories under a top on story s is afterwards: its plan point, and the stories it is below the top's.
        int Place(int s) => s < g || s == g && !top ? s : s - 1; // the deleted story's place is the story above's once it is gone
        (string Point, int Below) End(string point, int s, int d) => (s - d == g ? kept.Points.GetValueOrDefault(point, point) : point, Place(s) - Place(s - d));

        // A label's lines and areas on one story each, in the file's order: what is no longer the label's takes one of its own.
        string Label(string old, Func<string, bool> taken)
        {
            var prefix = old.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
            var n = 1;
            while (taken(prefix + n)) n++;
            return prefix + n;
        }
        bool Taken(string label) => lines.ContainsKey(label) || areas.ContainsKey(label) || openings.ContainsKey(label);
        foreach (var a in m.LineAssigns)
        {
            if (!lines.TryGetValue(a.Label, out var l) || m.StoryIndex(a.Story) is not (>= 0 and var s) || s < g) continue;
            var (i, j) = (End(l.PointI, s, l.BelowI), End(l.PointJ, s, l.BelowJ));
            var story = s == g ? above.Name : a.Story;
            if (i.Point == l.PointI && j.Point == l.PointJ && i.Below - j.Below == l.StoriesBelowI && s != g) continue;
            bool Same(LineObject x) => x.Kind == l.Kind && x.PointI == i.Point && x.PointJ == j.Point && x.StoriesBelowI == i.Below - j.Below;
            if (lines.Values.FirstOrDefault(Same) is not { } to)
            {
                var label = like?.Lines.Find(x => Same(x) && !Taken(x.Label) && like.LineOn(x.Label, story) is not null)?.Label ?? Label(l.Label, Taken);
                m.Lines.Add(lines[label] = to = new LineObject { Label = label, Kind = l.Kind, PointI = i.Point, PointJ = j.Point, StoriesBelowI = i.Below - j.Below, Extra = l.Extra.ToList() });
            }
            kept.Lines[(a.Label, a.Story)] = (to.Label, story);
        }
        var openingLines = m.UnparsedLines.GetValueOrDefault(E2k.E2kSections.Areas);
        foreach (var a in m.AreaAssigns)
        {
            if (m.StoryIndex(a.Story) is not (>= 0 and var s) || s < g) continue;
            var story = s == g ? above.Name : a.Story;
            if (areas.TryGetValue(a.Label, out var x))
            {
                var ends = x.PointNames.Select((p, c) => End(p, s, x.StoriesBelow.ElementAtOrDefault(c))).ToList();
                var (points, below) = (ends.Select(e => e.Point).ToList(), ends.Select(e => e.Below).ToList());
                bool Same(AreaObject o) => o.Kind == x.Kind && o.PointNames.SequenceEqual(points) && o.StoriesBelow.SequenceEqual(below);
                if (s != g && Same(x)) continue;
                if (areas.Values.FirstOrDefault(Same) is not { } to)
                {
                    var label = like?.Areas.Find(o => Same(o) && !Taken(o.Label) && like.AreaOn(o.Label, story) is not null)?.Label ?? Label(x.Label, Taken);
                    m.Areas.Add(areas[label] = to = new AreaObject { Label = label, Kind = x.Kind, PointNames = points, StoriesBelow = below, Extra = x.Extra.ToList() });
                }
                kept.Areas[(a.Label, a.Story)] = (to.Label, story);
            }
            else if (s == g && openingLines is not null && openings.TryGetValue(a.Label, out var corners))
            {
                var points = corners.Select(p => kept.Points.GetValueOrDefault(p, p)).ToList();
                var label = openings.FirstOrDefault(o => o.Value.SequenceEqual(points)).Key;
                if (label is null)
                {
                    label = (like is null ? null : StorySpans.Openings(like).FirstOrDefault(o => o.Points.SequenceEqual(points) && !Taken(o.Label)).Label) ?? Label(a.Label, Taken);
                    openings[label] = points;
                    var t = E2k.E2kText.Tokenize(openingLines.First(line => E2k.E2kText.Tokenize(line.Trim()) is { Count: > 3 } w && w[0] == "AREA" && E2k.E2kText.Unquote(w[1]) == a.Label).Trim());
                    t[1] = E2k.E2kText.Quote(label);
                    for (var c = 0; c < points.Count; c++) t[4 + c] = E2k.E2kText.Quote(points[c]);
                    openingLines.Add("  " + E2k.E2kText.Line(t));
                }
                kept.Areas[(a.Label, a.Story)] = (label, story);
            }
        }
        kept.Objects = kept.Lines.Keys.Concat(kept.Areas.Keys).Count(k => k.Story == gone);
        Follow(m, kept);

        // The story goes; the one above reaches down over it. A story similar to it is similar to none (ST2K: Story1).
        if (!top) above.Height = Math.Round(above.Height + old.Height, 9);
        foreach (var s in m.Stories.Where(s => StoryGridOptions.SimilarTo(s) == gone)) StoryGridOptions.SetMaster(s, false, null);
        m.DefinitionTables?.GetValueOrDefault(StoryGridOptions.StoryTable)?.RemoveAll(r => r.GetValueOrDefault("Story") == gone);
        m.Stories.Remove(old);
        m.Lines.RemoveAll(l => !m.LineAssigns.Exists(a => a.Label == l.Label));
        SlabDefs.DropNullLines(m);
        m.Areas.RemoveAll(x => !m.AreaAssigns.Exists(a => a.Label == x.Label));
        StorySpans.DropOpenings(m);
        StorySpans.DropPoints(m, kept.Points.Keys);
        return kept;
    }

    // Everything that names a moved object by its label (or plan point) and story follows it.
    static void Follow(StructuralModel m, Kept kept)
    {
        (string, string)? Point(string name, string story) => story == kept.Gone ? (kept.Points.GetValueOrDefault(name, name), kept.Above) : null;
        (string, string)? Line(string name, string story) => kept.Lines.TryGetValue((name, story), out var to) ? to : null;
        (string, string)? Area(string name, string story) => kept.Areas.TryGetValue((name, story), out var to) ? to : null;
        Follow(m, story => story == kept.Gone ? (kept.Above, kept.Below) : null, Point, Line, Area);
    }

    /// <summary>Everything that names a frame or an area by its label and story takes the new label: its assignments and loads, and
    /// its line in a group, a design overwrite or a table row (Edit > Change Labels, asked for a column a group names, 2026-12-24).</summary>
    public static void FollowLabels(StructuralModel m, IReadOnlyDictionary<string, string> frames, IReadOnlyDictionary<string, string> areas)
    {
        var stories = m.Stories.Select(s => s.Name).Concat(m.LineAssigns.Select(a => a.Story)).Concat(m.AreaAssigns.Select(a => a.Story)).ToHashSet(StringComparer.Ordinal);
        Follow(m, _ => null, (_, _) => null,
            (name, story) => stories.Contains(story) && frames.TryGetValue(name, out var to) ? (to, story) : null,
            (name, story) => stories.Contains(story) && areas.TryGetValue(name, out var to) ? (to, story) : null);
    }

    /// <summary>The same for any change of what an object is called (a tower renamed or its objects given to another one too):
    /// <paramref name="Story"/> gives the story a story named alone becomes, and the one it becomes where a load starts at it.</summary>
    internal static void Follow(StructuralModel m, Func<string, (string Above, string Below)?> Story, Func<string, string, (string, string)?> Point, Func<string, string, (string, string)?> Line, Func<string, string, (string, string)?> Area)
    {
        foreach (var a in m.LineAssigns) if (Line(a.Label, a.Story) is var (l, s)) (a.Label, a.Story) = (l, s);
        foreach (var a in m.AreaAssigns) if (Area(a.Label, a.Story) is var (l, s)) (a.Label, a.Story) = (l, s);
        foreach (var a in m.PointAssigns) if (Point(a.Point, a.Story) is var (p, s)) (a.Point, a.Story) = (p, s);
        foreach (var a in m.LineLoads) if (Line(a.Object, a.Story) is var (l, s)) (a.Object, a.Story) = (l, s);
        foreach (var a in m.AreaLoads) if (Area(a.Object, a.Story) is var (l, s)) (a.Object, a.Story) = (l, s);
        foreach (var a in m.PointLoads) if (Point(a.Object, a.Story) is var (p, s)) (a.Object, a.Story) = (p, s);
        foreach (var k in m.Links ?? [])
        {
            if (Point(k.PointI, k.StoryI) is var (p, s)) (k.PointI, k.StoryI) = (p, s);
            if (Point(k.PointJ, k.StoryJ) is var (q, t)) (k.PointJ, k.StoryJ) = (q, t);
        }
        foreach (var c in m.Curves ?? []) if ((c.Kind == "area" ? Area(c.Label, c.Story) : Line(c.Label, c.Story)) is var (l, s)) (c.Label, c.Story) = (l, s);
        foreach (var u in m.UserMeshes ?? []) if (Area(u.Label, u.Story) is var (l, s)) (u.Label, u.Story) = (l, s);

        // Lines kept as text: groups, hinges, design overwrites, strips, auto loads. An object is named by its label and story, one
        // after the other; a story alone comes after STORY, TOPSTORY, BOTTOMSTORY or the label of a pier, a strip or a tendon.
        bool Words(List<string> t)
        {
            var changed = false;
            // A strip, support line, slab panel or gauge names its story once and its points after it: they are the points the kept
            // structure now stands on (F13 of ETABS 23.2, 2026-12-31: strip RST1 on "1" and "2" at Story1 is on "22" and "23" at Story2).
            if (t.Count > 3 && t[0] is "STRIP" or "SUPPORTLINE" or "SLABPANEL" or "LINEGAUGEOBJECT" or "AREAGAUGEOBJECT" && (t[0] == "STRIP" ? t.IndexOf("STORY") + 1 : 2) is var on and > 1 && E2k.E2kText.Unquote(t[on]) is var at && Story(at) is var (up, _))
            {
                for (var k = on + 1; k < t.Count; k++)
                {
                    if (E2k.E2kText.IsQuoted(t[k]) && (t[0] == "STRIP" ? t[k - 1] == "POINT" : !t[0].EndsWith("GAUGEOBJECT", StringComparison.Ordinal) || k % 2 == 1) && Point(E2k.E2kText.Unquote(t[k]), at) is var (p, _)) t[k] = E2k.E2kText.Quote(p);
                }
                t[on] = E2k.E2kText.Quote(up);
                return true;
            }
            for (var k = 1; k < t.Count; k++)
            {
                if (!E2k.E2kText.IsQuoted(t[k])) continue;
                var name = E2k.E2kText.Unquote(t[k]);
                if (k + 1 < t.Count && E2k.E2kText.IsQuoted(t[k + 1]) && E2k.E2kText.Unquote(t[k + 1]) is var story)
                {
                    var word = k > 1 ? t[k - 1] : t[0];
                    // A pier or a spandrel may have a frame's label (pier C11 of the run copy) and is named with its story too.
                    if (word.StartsWith("PIER", StringComparison.Ordinal) || word.StartsWith("SPANDREL", StringComparison.Ordinal)) continue;
                    var to = word.StartsWith("POINT", StringComparison.Ordinal) || word.StartsWith("PUNCHING", StringComparison.Ordinal) || word == "JOINT" ? Point(name, story)
                        : word.StartsWith("AREA", StringComparison.Ordinal) ? Area(name, story) : Line(name, story) ?? Area(name, story);
                    if (to is var (l, s)) { (t[k], t[k + 1], changed) = (E2k.E2kText.Quote(l), E2k.E2kText.Quote(s), true); k++; continue; }
                }
                if ((t[k - 1] is "STORY" or "TOPSTORY" or "BOTTOMSTORY" || k == 2 && (t[0].EndsWith("DATA", StringComparison.Ordinal) || t[0].EndsWith("OVERWRITES", StringComparison.Ordinal) || t[0].StartsWith("TENDON", StringComparison.Ordinal))) && Story(name) is var (above, below)) (t[k], changed) = (E2k.E2kText.Quote(t[k - 1] == "BOTTOMSTORY" ? below : above), true); // an auto load that starts there starts at the story below (F21 of ETABS 23.2, 2026-12-31)
            }
            return changed;
        }
        void Text(List<string> lines)
        {
            for (var i = 0; i < lines.Count; i++)
                if (lines[i].Contains('"', StringComparison.Ordinal) && E2k.E2kText.Tokenize(lines[i]) is { Count: > 1 } t && Words(t)) lines[i] = "  " + E2k.E2kText.Line(t);
        }
        foreach (var raw in m.Passthrough) Text(raw.Lines);
        foreach (var lines in m.UnparsedLines.Values) Text(lines);
        foreach (var line in m.LoadCases.SelectMany(c => c.Lines)) if (line.Contains("JOINT")) Words(line);
        foreach (var (table, rows) in (m.DefinitionTables ?? []).Concat(m.Kept ?? []))
            if (table != StoryGridOptions.StoryTable)
                foreach (var row in rows)
                    if (row.TryGetValue("Story", out var on))
                    {
                        // The table's own name says which kind its labels are of: a joint or a floor may have a frame's label.
                        var (joints, shells) = (table.Contains("Joint", StringComparison.Ordinal) || table.Contains("Point", StringComparison.Ordinal),
                            table.Contains("Area", StringComparison.Ordinal) || table.Contains("Slab", StringComparison.Ordinal) || table.Contains("Floor Assign", StringComparison.Ordinal));
                        if (row.TryGetValue("Label", out var label) && (joints ? Point(label, on) : shells ? Area(label, on) : Line(label, on) ?? Area(label, on)) is var (l, s)) (row["Label"], row["Story"]) = (l, s);
                        else if (Story(on) is var (above, _)) row["Story"] = above;
                    }
    }
}
