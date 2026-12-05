namespace CsiProMax.Model;

/// <summary>
/// Objects that run over more than one story keep their two ends where they are when a story is inserted between them:
/// ETABS 23.2 kept the 110 columns of Ahmed's run copy from the base up to ST-00-GF-TOC as one column each, then over three
/// stories, when a story was inserted above Tunnel ROOF (S02, 2026-12-05), and moved the bottoms of the columns standing on
/// Tunnel ROOF up onto the new story. The Engine does the same with a line's number of stories below.
/// </summary>
public static class StorySpans
{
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
        int Span(string now, int d)
        {
            var top = Old(now);
            if (d <= 0 || top < d) return d;
            var bottom = New(before[top - d]);
            var newTop = IndexOf(after, now);
            if (bottom < 0 || newTop < 0) return -1;
            while (bottom + 1 < newTop && added.Contains(after[bottom + 1])) bottom++;
            return newTop - bottom;
        }
        foreach (var line in m.Lines.Where(l => l.StoriesBelowI > 0))
        {
            var spans = m.LineAssigns.Where(a => a.Label == line.Label).Select(a => Span(a.Story, line.StoriesBelowI)).Distinct().ToList();
            if (spans is [> 0 and var span]) line.StoriesBelowI = span;
        }
        // An auto seismic or wind load's top or bottom story that is deleted becomes the nearest story kept, down from a top
        // and up from a bottom: ETABS gave N_X, Wind and the others LVL 05-TOC for ROOF-TOC when ROOF-TOC was deleted (S04).
        string? Near(string gone, int step)
        {
            for (var i = IndexOf(before, gone) + step; i >= 0 && i < before.Count; i += step)
                if (IndexOf(after, R(before[i])) >= 0) return R(before[i]);
            return null;
        }
        string Follow(string line) => System.Text.RegularExpressions.Regex.Replace(line, "(TOPSTORY|BOTTOMSTORY)(\\s+)\"([^\"]*)\"", x =>
            IndexOf(before, x.Groups[3].Value) >= 0 && IndexOf(after, R(x.Groups[3].Value)) < 0 && Near(x.Groups[3].Value, x.Groups[1].Value == "TOPSTORY" ? -1 : 1) is { } to
                ? $"{x.Groups[1].Value}{x.Groups[2].Value}\"{to}\"" : x.Value);
        foreach (var section in m.Passthrough.Where(x => x.Heading.Trim().Equals("LOAD PATTERNS", StringComparison.OrdinalIgnoreCase)))
            for (var i = 0; i < section.Lines.Count; i++) section.Lines[i] = Follow(section.Lines[i]);
        foreach (var (heading, lines) in m.UnparsedLines)
            if (heading.Trim().Equals("LOAD PATTERNS", StringComparison.OrdinalIgnoreCase))
                for (var i = 0; i < lines.Count; i++) lines[i] = Follow(lines[i]);
        // Areas keep their stories below as they were: ETABS 23.2 left the bays of the 86 walls from the base up to
        // ST-00-GF-TOC at 2 stories in S02, though their bottoms stayed at the base.
    }

    static int IndexOf(IReadOnlyList<string> list, string name)
    {
        for (var i = 0; i < list.Count; i++) if (list[i] == name) return i;
        return -1;
    }
}
