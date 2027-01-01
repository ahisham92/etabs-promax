namespace CsiProMax.Model;

/// <summary>
/// Objects that run over more than one story keep their two ends where they are when a story is inserted between them:
/// ETABS 23.2 kept the 110 columns of Ahmed's run copy from the base up to ST-00-GF-TOC as one column each, then over three
/// stories, when a story was inserted above Tunnel ROOF (S02, 2026-12-05), and moved the bottoms of the columns standing on
/// Tunnel ROOF up onto the new story. The Engine does the same with a line's number of stories below.
/// </summary>
public static class StorySpans
{
    /// <summary>The joints (plan point and story) on the stories that stay which only the objects of the deleted ones stand on.</summary>
    /// <param name="stays">Whether an object, by its label and story, is still there; null for all that are not on a deleted story.</param>
    public static HashSet<(string Point, string Story)> JointsThatGo(StructuralModel m, IReadOnlySet<string> gone, Func<string, string, bool>? stays = null)
    {
        var names = m.Stories.Select(st => st.Name).ToList();
        var lines = m.Lines.ToDictionary(l => l.Label, StringComparer.Ordinal);
        var areas = m.Areas.ToDictionary(a => a.Label, StringComparer.Ordinal);
        var openings = Openings(m).GroupBy(o => o.Label).ToDictionary(g => g.Key, g => g.First().Points, StringComparer.Ordinal);
        bool Goes(string label, string story) => gone.Contains(story) || stays?.Invoke(label, story) == false;
        var (left, went) = (new HashSet<(string, int)>(), new HashSet<(string, int)>());
        foreach (var a in m.LineAssigns)
            if (lines.TryGetValue(a.Label, out var l) && names.IndexOf(a.Story) is var s)
                (Goes(a.Label, a.Story) ? went : left).UnionWith([(l.PointI, s - l.BelowI), (l.PointJ, s - l.BelowJ)]);
        foreach (var a in m.AreaAssigns)
        {
            var (s, set) = (names.IndexOf(a.Story), Goes(a.Label, a.Story) ? went : left);
            if (areas.TryGetValue(a.Label, out var x)) set.UnionWith(x.PointNames.Select((p, c) => (p, s - x.StoriesBelow.ElementAtOrDefault(c))));
            else if (openings.TryGetValue(a.Label, out var points)) set.UnionWith(points.Select(p => (p, s)));
        }
        var linked = (m.Links ?? []).SelectMany(k => new[] { k.PointI, k.PointJ }).ToHashSet(StringComparer.Ordinal);
        went.RemoveWhere(j => left.Contains(j) || linked.Contains(j.Item1) || j.Item2 < 0 || gone.Contains(names[j.Item2]));
        return went.Select(j => (j.Item1, names[j.Item2])).ToHashSet();
    }

    /// <summary>Before the objects of deleted stories go: the joints on the stories that stay which only those objects stand on go with
    /// them, with their supports, loads and group places, as ETABS's Delete Existing Structure does. With the lowest story deleted the
    /// base joints of its columns went, and the ones that came down in their place had no support (ST3D, ETABS 23.2, 2026-12-23).
    /// Returns how many supports went.</summary>
    public static int DropJoints(StructuralModel m, IReadOnlySet<string> gone)
    {
        var went = JointsThatGo(m, gone);
        if (went.Count == 0) return 0;
        bool Went(string point, string story) => went.Contains((point, story));
        var supports = m.PointAssigns.Count(p => p.Restraint is { Length: > 0 } && Went(p.Point, p.Story));
        m.PointAssigns.RemoveAll(p => Went(p.Point, p.Story));
        m.PointLoads.RemoveAll(p => Went(p.Object, p.Story));
        foreach (var raw in m.Passthrough.Where(r => r.Heading == GroupDefs.Heading))
            raw.Lines.RemoveAll(line => E2k.E2kText.Tokenize(line.Trim()) is { Count: 5 } t && t[0] == "GROUP" && t[2] == "POINT" && Went(E2k.E2kText.Unquote(t[3]), E2k.E2kText.Unquote(t[4])));
        return supports;
    }

    /// <summary>Before a story's objects go: the joints of it that objects above still end on come down to the story
    /// under it, as ETABS's Delete Existing Structure did (S05 of the run copy, 2026-12-05: LVL 03-TOC's columns stood on
    /// LVL 02-TOC; after it their joints, their point assignments and group places are LVL 01-TOC's, one joint where LVL
    /// 01-TOC had one at the same plan point). Stories are bottom first, as the model keeps them.</summary>
    public static void KeepJoints(StructuralModel m, string gone, string below, IReadOnlySet<string>? all = null)
    {
        bool Stays(string story) => all is null || !all.Contains(story); // several stories deleted together: only what stays keeps a joint
        var names = m.Stories.Select(st => st.Name).ToList();
        var gi = names.IndexOf(gone);
        if (gi < 0) return;
        var kept = new HashSet<string>(StringComparer.Ordinal);
        foreach (var a in m.LineAssigns)
            if (names.IndexOf(a.Story) is var si && si > gi && Stays(a.Story) && m.Lines.Find(l => l.Label == a.Label) is { } l && Math.Abs(l.StoriesBelowI) == si - gi) kept.Add(l.StoriesBelowI > 0 ? l.PointI : l.PointJ);
        foreach (var a in m.AreaAssigns)
            if (names.IndexOf(a.Story) is var si && si > gi && Stays(a.Story) && m.Areas.Find(x => x.Label == a.Label) is { } ar)
                for (var c = 0; c < ar.PointNames.Count && c < ar.StoriesBelow.Count; c++) if (ar.StoriesBelow[c] == si - gi) kept.Add(ar.PointNames[c]);
        foreach (var p in m.PointAssigns.Where(x => x.Story == gone && kept.Contains(x.Point)).ToList())
        {
            if (m.PointOn(p.Point, below) is not null) m.PointAssigns.Remove(p);
            else p.Story = below;
        }
        foreach (var lines in m.Passthrough.Where(r => r.Heading == GroupDefs.Heading).Select(r => r.Lines))
            for (var n = lines.Count - 1; n >= 0; n--)
            {
                var t = E2k.E2kText.Tokenize(lines[n].Trim());
                if (t.Count != 5 || t[0] != "GROUP" || E2k.E2kText.Unquote(t[4]) != gone) continue;
                var moved = t[2] == "POINT" && kept.Contains(E2k.E2kText.Unquote(t[3]))
                    ? $"  GROUP {t[1]}  POINT {t[3]}  {E2k.E2kText.Quote(below)}  " : null;
                if (moved is not null && !lines.Any(l => E2k.E2kText.Tokenize(l.Trim()).SequenceEqual(E2k.E2kText.Tokenize(moved.Trim())))) lines[n] = moved;
                else if (moved is not null) lines.RemoveAt(n);
            }
    }

    /// <summary>Takes these stories' objects away with everything on them, as ETABS does when a story or a tower is deleted with what
    /// is on it. Returns the objects and the supports that went.</summary>
    public static (int Objects, int Supports) DropStories(StructuralModel m, IReadOnlySet<string> gone)
    {
        var supports = gone.Count == 0 ? 0 : DropJoints(m, gone);
        for (var i = 0; i < m.Stories.Count; i++)
        {
            if (!gone.Contains(m.Stories[i].Name)) continue;
            var under = i;
            while (under >= 0 && gone.Contains(m.Stories[under].Name) && !m.IsBase(under)) under--;
            if (under >= 0 && !gone.Contains(m.Stories[under].Name)) KeepJoints(m, m.Stories[i].Name, m.Stories[under].Name, gone);
        }
        var standing = PointsOn(m, gone);
        var removed = m.LineAssigns.RemoveAll(x => gone.Contains(x.Story)) + m.AreaAssigns.RemoveAll(x => gone.Contains(x.Story));
        m.PointAssigns.RemoveAll(x => gone.Contains(x.Story));
        m.LineLoads.RemoveAll(x => gone.Contains(x.Story)); m.AreaLoads.RemoveAll(x => gone.Contains(x.Story)); m.PointLoads.RemoveAll(x => gone.Contains(x.Story));
        m.Lines.RemoveAll(l => !m.LineAssigns.Exists(x => x.Label == l.Label));
        SlabDefs.DropNullLines(m);
        m.Areas.RemoveAll(l => !m.AreaAssigns.Exists(x => x.Label == l.Label));
        DropOpenings(m);
        DropPoints(m, standing);
        return (removed, supports);
    }

    /// <summary>The plan points the objects on these stories stand on (its lines' ends, its areas' corners, its points).</summary>
    public static HashSet<string> PointsOn(StructuralModel m, IReadOnlySet<string> stories)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var a in m.LineAssigns.Where(x => stories.Contains(x.Story)))
            if (m.Lines.Find(l => l.Label == a.Label) is { } l) { set.Add(l.PointI); set.Add(l.PointJ); }
        foreach (var a in m.AreaAssigns.Where(x => stories.Contains(x.Story)))
            if (m.Areas.Find(x => x.Label == a.Label) is { } ar) set.UnionWith(ar.PointNames);
        foreach (var p in m.PointAssigns.Where(x => stories.Contains(x.Story))) set.Add(p.Point);
        foreach (var (label, points) in Openings(m))
            if (m.AreaAssigns.Any(a => a.Label == label && stories.Contains(a.Story))) set.UnionWith(points);
        return set;
    }

    // Openings stay the AREA lines they were read as (E2kReader keeps them under AREA CONNECTIVITIES): label and corners.
    internal static IEnumerable<(string Label, List<string> Points)> Openings(StructuralModel m)
    {
        foreach (var line in m.UnparsedLines.GetValueOrDefault(E2k.E2kSections.Areas) ?? [])
        {
            var t = E2k.E2kText.Tokenize(line.Trim());
            if (t.Count < 4 || t[0] != "AREA" || !int.TryParse(t[3], out var n) || t.Count < 4 + n) continue;
            yield return (E2k.E2kText.Unquote(t[1]), t.Skip(4).Take(n).Select(E2k.E2kText.Unquote).ToList());
        }
    }

    /// <summary>Takes away the openings no story holds any more (their AREA lines), as ETABS's Delete Existing Structure
    /// at a story takes the story's openings (S05: A135 on LVL 02-TOC).</summary>
    public static void DropOpenings(StructuralModel m)
    {
        if (m.UnparsedLines.GetValueOrDefault(E2k.E2kSections.Areas) is not { } lines) return;
        lines.RemoveAll(line => E2k.E2kText.Tokenize(line.Trim()) is { Count: > 3 } t && t[0] == "AREA" && t[2] == "AREA"
            && !m.AreaAssigns.Exists(a => a.Label == E2k.E2kText.Unquote(t[1])));
    }

    /// <summary>Takes away those of <paramref name="candidates"/> that nothing stands on any more, as ETABS's Delete
    /// Existing Structure at a story does (S05 of the run copy, 2026-12-05: the plan points only LVL 02-TOC used went).</summary>
    public static void DropPoints(StructuralModel m, IEnumerable<string> candidates)
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var l in m.Lines) { used.Add(l.PointI); used.Add(l.PointJ); }
        foreach (var a in m.Areas) used.UnionWith(a.PointNames);
        foreach (var (_, points) in Openings(m)) used.UnionWith(points);
        foreach (var p in m.PointAssigns) used.Add(p.Point);
        foreach (var p in m.PointLoads) used.Add(p.Object);
        foreach (var k in m.Links ?? []) { used.Add(k.PointI); used.Add(k.PointJ); }
        var gone = candidates.Where(c => !used.Contains(c)).ToHashSet(StringComparer.Ordinal);
        m.Points.RemoveAll(p => gone.Contains(p.Name));
    }

    /// <summary>The lowest free label for a line of this kind, as ETABS names a new one (R02 of the run copy: C114, the first gap).</summary>
    static string FreeLabel(StructuralModel m, LineKind kind)
    {
        var prefix = kind == LineKind.Beam ? "B" : kind == LineKind.Column ? "C" : "D";
        var taken = m.Lines.Select(l => l.Label).Concat(m.Areas.Select(a => a.Label)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var n = 1;
        while (taken.Contains(prefix + n)) n++;
        return prefix + n;
    }

    /// <summary>Gives a line's frames on these stories a label of their own, on the same two plan points, with all that names
    /// them by label and story: assignments, loads, groups, hinges, design overwrites and table rows.</summary>
    public static LineObject SplitLine(StructuralModel m, string label, string to, IReadOnlySet<string> stories)
    {
        var line = m.Lines.First(l => l.Label == label);
        var made = new LineObject { Label = to, Kind = line.Kind, PointI = line.PointI, PointJ = line.PointJ, StoriesBelowI = line.StoriesBelowI, Extra = line.Extra.ToList() };
        m.Lines.Insert(m.Lines.IndexOf(line) + 1, made);
        foreach (var a in m.LineAssigns.Where(a => a.Label == label && stories.Contains(a.Story))) a.Label = to;
        foreach (var l in m.LineLoads.Where(l => l.Object == label && stories.Contains(l.Story))) l.Object = to;
        void Follow(List<string> lines)
        {
            for (var i = 0; i < lines.Count; i++)
            {
                if (!lines[i].Contains('"' + label + '"', StringComparison.Ordinal)) continue;
                var t = E2k.E2kText.Tokenize(lines[i]);
                var changed = false;
                for (var k = 1; k + 1 < t.Count; k++)
                    if (E2k.E2kText.IsQuoted(t[k]) && E2k.E2kText.Unquote(t[k]) == label && E2k.E2kText.IsQuoted(t[k + 1]) && stories.Contains(E2k.E2kText.Unquote(t[k + 1])) && t[k - 1] is not ("AREA" or "POINT"))
                        (t[k], changed) = (E2k.E2kText.Quote(to), true);
                if (changed) lines[i] = "  " + E2k.E2kText.Line(t);
            }
        }
        foreach (var raw in m.Passthrough) Follow(raw.Lines);
        foreach (var lines in m.UnparsedLines.Values) Follow(lines);
        if (m.Areas.All(a => a.Label != label))
            foreach (var row in (m.DefinitionTables?.Values ?? Enumerable.Empty<List<Dictionary<string, string>>>()).Concat(m.Kept?.Values ?? Enumerable.Empty<List<Dictionary<string, string>>>()).SelectMany(rows => rows))
                if (row.TryGetValue("Label", out var named) && named == label && row.TryGetValue("Story", out var on) && stories.Contains(on)) row["Label"] = to;
        return made;
    }

    /// <param name="before">The story names before the change, bottom first (the base first).</param>
    /// <param name="after">The story names after it, bottom first.</param>
    /// <param name="rename">Old name to new name for the stories renamed.</param>
    public static void Keep(StructuralModel m, IReadOnlyList<string> before, IReadOnlyList<string> after, IReadOnlyDictionary<string, string> rename)
    {
        string R(string s) => rename.TryGetValue(s, out var n) ? n : s;
        var back = rename.ToDictionary(p => p.Value, p => p.Key, StringComparer.Ordinal);
        int Old(string now) => IndexOf(before, back.TryGetValue(now, out var o) ? o : now);
        int New(string old) => IndexOf(after, R(old));
        var added = after.Where(a => IndexOf(before, back.TryGetValue(a, out var o) ? o : a) < 0).ToHashSet(StringComparer.Ordinal);
        // The number of stories below for an end that was d stories under a top on story 'now', or -1 when it cannot follow.
        // An end on the story directly under a new one goes up onto the new story (S02: the 44 columns from Tunnel ROOF to
        // ST-00-GF-TOC hang from CPM-S2, one story each); an end lower down stays, and the span grows (the 110 from the base).
        // An end on a story that goes comes down to the nearest one kept under it (S05).
        int Span(string now, int d)
        {
            var top = Old(now);
            if (d <= 0 || top < d) return d;
            var newTop = IndexOf(after, now);
            var (at, bottom) = (top - d, New(before[top - d]));
            if (bottom >= 0) while (bottom + 1 < newTop && added.Contains(after[bottom + 1])) bottom++;
            while (bottom < 0 && at > 0) bottom = New(before[--at]);
            return bottom < 0 || newTop <= bottom ? -1 : newTop - bottom;
        }
        foreach (var line in m.Lines.Where(l => l.StoriesBelowI != 0).ToList())
        {
            var spans = m.LineAssigns.Where(a => a.Label == line.Label).Select(a => (a.Story, Span: Span(a.Story, Math.Abs(line.StoriesBelowI)))).ToList();
            if (spans.Count == 0 || spans.Any(x => x.Span < 1)) continue;
            // Frames of one label that now reach down by different numbers of stories (a column over two stories that runs past
            // the deleted one, and another of the same label above it): a label has one number, so the changed ones get a label of
            // their own, as ETABS gave the columns it stretched (S02: C3 became C199). Ahmed's fault hunt, 2026-12-23.
            var groups = spans.GroupBy(x => x.Span).OrderByDescending(g => g.Key == Math.Abs(line.StoriesBelowI)).ThenByDescending(g => g.Count()).ThenByDescending(g => g.Key).ToList();
            var way = Math.Sign(line.StoriesBelowI);
            line.StoriesBelowI = way * groups[0].Key;
            foreach (var g in groups.Skip(1)) SplitLine(m, line.Label, FreeLabel(m, line.Kind), g.Select(x => x.Story).ToHashSet(StringComparer.Ordinal)).StoriesBelowI = way * g.Key;
        }
        // An auto seismic or wind load's top or bottom story that is deleted becomes the nearest story kept, down from a top
        // and up from a bottom: ETABS gave N_X, Wind and the others LVL 05-TOC for ROOF-TOC when ROOF-TOC was deleted (S04).
        string? Near(string gone, int step)
        {
            for (var i = IndexOf(before, gone) + step; i >= 0 && i < before.Count; i += step)
                if (IndexOf(after, R(before[i])) >= 0) return R(before[i]);
            return null;
        }
        // A renamed story takes its new name there too (define_stories rename of ROOF-TOC on the run copy left N_X's top
        // story under the old name, and the save's read-back refused it: 0.4.113 every-option test, Ehab 2026-12-07).
        string Follow(string line) => System.Text.RegularExpressions.Regex.Replace(line, "(TOPSTORY|BOTTOMSTORY)(\\s+)\"([^\"]*)\"", x =>
            IndexOf(before, x.Groups[3].Value) < 0 ? x.Value
            : IndexOf(after, R(x.Groups[3].Value)) >= 0 ? $"{x.Groups[1].Value}{x.Groups[2].Value}\"{R(x.Groups[3].Value)}\""
            : Near(x.Groups[3].Value, x.Groups[1].Value == "TOPSTORY" ? -1 : 1) is { } to ? $"{x.Groups[1].Value}{x.Groups[2].Value}\"{to}\"" : x.Value);
        foreach (var section in m.Passthrough.Where(x => x.Heading.Trim().Equals("LOAD PATTERNS", StringComparison.OrdinalIgnoreCase)))
            for (var i = 0; i < section.Lines.Count; i++) section.Lines[i] = Follow(section.Lines[i]);
        foreach (var (heading, lines) in m.UnparsedLines)
            if (heading.Trim().Equals("LOAD PATTERNS", StringComparison.OrdinalIgnoreCase))
                for (var i = 0; i < lines.Count; i++) lines[i] = Follow(lines[i]);
        // The joint a nonlinear case watches (LOADCASE "Case-1" LOADCONTROL ... JOINT "197" "Story1") is on the renamed story too
        // (SAFE 22.7's every-option test on a real model, 2026-12-23). One on a story that is deleted is left as it was.
        foreach (var line in m.LoadCases.SelectMany(c => c.Lines))
            if (line.Contains("MONITOREDDISPL") && line.IndexOf("JOINT") is > 0 and var at && at + 2 < line.Count) line[at + 2] = E2k.E2kText.Quote(R(E2k.E2kText.Unquote(line[at + 2])));
        // Areas keep their stories below as they were: ETABS 23.2 left the bays of the 86 walls from the base up to
        // ST-00-GF-TOC at 2 stories in S02, though their bottoms stayed at the base.
    }

    static int IndexOf(IReadOnlyList<string> list, string name)
    {
        for (var i = 0; i < list.Count; i++) if (list[i] == name) return i;
        return -1;
    }
}
