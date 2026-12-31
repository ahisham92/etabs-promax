using CsiProMax.Model;
using CsiProMax.ProgramFiles;

namespace CsiProMax.E2k;

/// <summary>
/// Words ETABS's text has of the definitions in an .EDB that the Engine's own model does not follow: a material's, a section's and a slab's or
/// deck's notes, the fillet of a steel I, a concrete trapezoid's bars, joints that stand on their own, and the lateral targets of the design optimization (ETABS 23.2's own
/// D0396-s.e2k, 2026-12-31). They go into an exported .e2k only, so that a save never compares them.
/// </summary>
static class FileWordsText
{
    const string Steel = "STEEL DESIGN PREFERENCES", Bars = "CONCRETE SECTIONS", Frames = "FRAME SECTIONS";

    /// <summary>A joist of its own sizes has a second line after the concrete sections, without which ETABS's import has no depth or inertia for it (NPZ9's V05, 2026-12-31). // ETABS itself</summary>
    static string Joists(StructuralModel m, string text)
    {
        const string Heading = "$ USER STEEL JOIST SECTIONS";
        if (text.Contains(Heading, StringComparison.Ordinal)) return text;
        var rows = m.FrameSections.Where(f => f.Get("JOISTSHAPE") == "USER").Select(f => (f.Name, Row: PropertyDefs.FrameExtras(f))).Where(x => x.Row.ContainsKey("Depth") && x.Row.ContainsKey("AnalysisI33"))
            .Select(x => E2kText.Line(["JOISTSECTION", E2kText.Quote(x.Name)], ["DESIGNTYPE", E2kText.Quote(x.Row.GetValueOrDefault("DesignType") ?? "Standard"), "DEPTH", x.Row["Depth"], .. x.Row.TryGetValue("UnitWeight", out var weight) ? new[] { "UNITWT", weight } : [], "ANALYSISI33", x.Row["AnalysisI33"]])).ToList();
        if (rows.Count == 0) return text;
        var after = text.IndexOf("\r\n$ " + Bars + "\r\n", StringComparison.Ordinal) is >= 0 and var at ? at : text.IndexOf("\r\n$ " + Frames + "\r\n", StringComparison.Ordinal);
        if (after < 0) return text;
        var next = text.IndexOf("\r\n$ ", after + 4, StringComparison.Ordinal);
        return text.Insert(next < 0 ? text.Length : next, "\r\n" + Heading + "\r\n" + string.Join("\r\n", rows) + "\r\n");
    }

    /// <summary>The text with those words, each on the first line of its definition and only where that line has none of its own.</summary>
    internal static string Add(StructuralModel m, string text, List<string> leftOut)
    {
        var words = (m.WordsOfDefinitions ?? []).GroupBy(w => (w.Kind, w.Name)).ToDictionary(g => g.Key, g => g.ToList());
        // Another steel code picked since, or a frame drawn away, has no kw.
        var italian = ProgramForms.Code(m, "steel").StartsWith("Italian", StringComparison.Ordinal);
        var frames = m.LineAssigns.Select(a => a.Label + "\n" + a.Story).ToHashSet(StringComparer.Ordinal);
        foreach (var k in words.Keys.Where(k => k.Kind == EdbModel.SteelDataLine && !(italian && frames.Contains(k.Name))).ToList()) words.Remove(k);
        var bars = (m.BarsForText ?? []).ToDictionary(b => b.Name, b => b.Line, StringComparer.Ordinal);
        leftOut.AddRange(m.AutoLoadsLeftOut ?? []);
        var targets = Targets(m, leftOut);
        text = Changed(m, text, leftOut);
        // A point drawn since under the same name is another one.
        var drawn = m.Points.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        var lone = (m.LoneJointsForText ?? []).Where(j => !drawn.Contains(j.Point)).ToList();
        leftOut.AddRange((m.LoneJointsForText ?? []).Where(j => drawn.Contains(j.Point)).Select(j => $"joint {j.Point} standing on its own, whose name a new point has"));
        text = Joists(m, text);
        if (words.Count + bars.Count + targets.Count + lone.Count == 0) return text;
        var (lines, heading, trapezoids) = (new List<string>(), "", new List<string>());
        var (put, barsHaveAPlace) = (targets.Count == 0, text.Contains("\r\n$ " + Bars + "\r\n", StringComparison.Ordinal));
        foreach (var given in text.Split("\r\n"))
        {
            var line = given;
            if (line.StartsWith("$ ", StringComparison.Ordinal))
            {
                End();
                heading = line[2..].Trim();
            }
            else if (E2kText.Tokenize(line) is { Count: > 2 } t)
            {
                // An assignment by its object and its story, on the first of its lines.
                if (words.Remove((t[0], E2kText.Unquote(t[1])), out var its) || t.Count > 3 && t[0] is "LINEASSIGN" or EdbModel.SteelDataLine && words.Remove((t[0], E2kText.Unquote(t[1]) + "\n" + E2kText.Unquote(t[2])), out its))
                    foreach (var w in its)
                        // The fillet belongs to the shape ETABS was given it for: a section made another since has none.
                        if (E2kText.Value(t, w.Word) is null && (w.Word != "R" || E2kText.Value(t, "SHAPE") == "Steel I/Wide Flange")) line = line.TrimEnd() + $"  {w.Word} {w.Value}";
                if (t[0] == "FRAMESECTION" && E2kText.Value(t, "SHAPE") is { } shape && shape.StartsWith("Concrete ", StringComparison.Ordinal) && bars.TryGetValue(E2kText.Unquote(t[1]), out var own)) trapezoids.Add(own);
                if (t[0] == "CONCRETESECTION") trapezoids.RemoveAll(l => E2kText.Tokenize(l)[1] == t[1]);
            }
            lines.Add(line);
        }
        // What no STEELDATA line was there for: the first such line of the frame, after its section's others.
        foreach (var (k, its) in words.Where(w => w.Key.Kind == EdbModel.SteelDataLine).ToList())
        {
            var (at, on) = (lines.FindLastIndex(l => l.TrimStart().StartsWith(EdbModel.SteelDataLine + " ", StringComparison.Ordinal)), k.Name.Split('\n'));
            if (at < 0) leftOut.Add($"steel overwrite kw {its[0].Value} of {on[0]} at {on[1]}");
            else lines.Insert(at + 1, E2kText.Line([EdbModel.SteelDataLine, E2kText.Quote(on[0]), E2kText.Quote(on[1])], its.SelectMany(w => new[] { w.Word, w.Value })));
        }
        if (lone.Count > 0) leftOut.Add($"{lone.Count} joints standing on their own");
        if (!put) leftOut.Add("the design optimization's targets");
        return string.Join("\r\n", lines);

        // What goes at the end of a section, before the blank line that ends it.
        void End()
        {
            if (heading == Frames && !barsHaveAPlace && trapezoids.Count > 0) trapezoids.InsertRange(0, ["", "$ " + Bars]);
            var more = heading == (barsHaveAPlace ? Bars : Frames) ? trapezoids : heading == Steel && !put ? targets : heading == E2kSections.Points ? lone.Select(j => j.Place).ToList() : heading == E2kSections.PointAssigns ? lone.Select(j => j.Assign).ToList() : null;
            if (more is not { Count: > 0 }) return;
            lines.InsertRange(lines.Count > 0 && lines[^1].Length == 0 ? lines.Count - 1 : lines.Count, more);
            if (heading == Steel) put = true;
            if (heading == E2kSections.PointAssigns) lone = [];
        }
    }

    /// <summary>The text with ETABS's own lines and words of the .EDB's definitions where the Engine's say less (EdbModel.TextLines).</summary>
    static string Changed(StructuralModel m, string text, List<string> leftOut)
    {
        leftOut.AddRange((m.TextChanges ?? []).Where(c => c.Kind.Length == 0).Select(c => c.Name));
        foreach (var c in (m.TextChanges ?? []).Where(c => c.Kind.StartsWith("$ ", StringComparison.Ordinal)))
        {
            // At the end of its section, before the blank line there. A joint the text has a line of its own for keeps that one.
            if (text.IndexOf("\r\n" + c.Kind + "\r\n", StringComparison.Ordinal) is not (>= 0 and var at)) { if (c.Name != "?") leftOut.Add($"{c.After!.Count} lines of {c.Kind[2..]}"); continue; }
            var end = text.IndexOf("\r\n\r\n", at + 2, StringComparison.Ordinal) is >= 0 and var stop ? stop : text.TrimEnd().Length;
            text = text.Insert(end, "\r\n" + string.Join("\r\n", c.After!));
        }
        var taken = (m.TextChanges ?? []).Where(c => c.Kind == "-").Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        if (taken.Count > 0) text = string.Join("\r\n", text.Split("\r\n").Where(l => !l.TrimStart().StartsWith(taken.First().Split(' ')[0], StringComparison.Ordinal) || !taken.Contains(string.Join(" ", E2kText.Tokenize(l)))));
        var changes = (m.TextChanges ?? []).Where(c => c.Kind.Length > 0 && c.Kind[0] is not ('$' or '-')).GroupBy(c => (c.Kind, c.Name)).ToDictionary(g => g.Key, g => g.ToList());
        if (changes.Count == 0) return text;
        var kinds = changes.Keys.Select(k => k.Kind).ToHashSet(StringComparer.Ordinal);
        var given = text.Split("\r\n");
        var of = given.Select(l => E2kText.Tokenize(l) is { Count: > 1 } t && kinds.Contains(t[0]) ? (Key: (t[0], E2kText.Unquote(t[1])), Words: t) : (Key: ("", ""), Words: null)).ToList();
        var last = new Dictionary<(string, string), int>();
        for (var i = 0; i < of.Count; i++) if (of[i].Words is not null) last[of[i].Key] = i;
        var (lines, stands) = (new List<string>(), new HashSet<TextChange>(ReferenceEqualityComparer.Instance));
        for (var i = 0; i < given.Length; i++)
        {
            if (of[i].Words is not { } t || !changes.TryGetValue(of[i].Key, out var its)) { lines.Add(given[i]); continue; }
            var (line, gone) = (given[i], false);
            foreach (var c in its.Where(c => c.After is null && Is(c, t)))
            {
                if (c.Set is { } set)
                {
                    foreach (var (word, value) in set) line = Set(line, word, value);
                    continue;
                }
                gone = true;
                if (stands.Add(c)) lines.AddRange(c.Instead!);
            }
            if (!gone) lines.Add(line);
            if (last[of[i].Key] != i) continue;
            foreach (var c in its) lines.AddRange(c.After ?? (c.Instead is not null && c.Having.StartsWith('!') && stands.Add(c) ? c.Instead : []));
        }
        return string.Join("\r\n", lines);

        static bool Is(TextChange c, List<string> t) =>
            c.Having.StartsWith('!') ? !t.Contains(c.Having[1..]) : c.Having.Length == 0 || t.IndexOf(c.Having) is > 1 and var at && (c.HavingValue is null || at + 1 < t.Count && E2kText.Unquote(t[at + 1]) == c.HavingValue);

        static string Set(string line, string word, string? value)
        {
            var t = E2kText.Tokenize(line);
            if (t.IndexOf(word) is not (> 1 and var at) || at + 1 >= t.Count) return value is null ? line : line.TrimEnd() + $"  {word} {value}";
            if (value is null) t.RemoveRange(at, 2);
            else t[at + 1] = value;
            return "  " + string.Join("  ", t.Take(2)) + "  " + string.Join(" ", t.Skip(2));
        }
    }

    static List<string> Targets(StructuralModel m, List<string> leftOut)
    {
        var lines = new List<string>();
        foreach (var r in m.DefinitionTables?.GetValueOrDefault(DefineTables.DisplacementTargets) ?? [])
            if (On(r) && r.GetValueOrDefault("Label") is { Length: > 0 } label && r.GetValueOrDefault("Story") is { Length: > 0 } story)
                lines.Add($"  LATERALOPTIMIZATION  LOAD {E2kText.Quote(r.GetValueOrDefault("StaticCase") ?? "")}  DISP {r.GetValueOrDefault("MaxDispl")}  POINT {E2kText.Quote(label)}  STORY {E2kText.Quote(story)}");
            else leftOut.Add($"displacement target of {r.GetValueOrDefault("StaticCase")}{(On(r) ? "" : ", which is not active")}");
        foreach (var r in m.DefinitionTables?.GetValueOrDefault(DefineTables.PeriodTargets) ?? [])
            if (On(r)) lines.Add($"  LATERALOPTIMIZATION  MODECASE {E2kText.Quote(r.GetValueOrDefault("ModalCase") ?? "")}  MODE {r.GetValueOrDefault("ModeNum")}  PERIOD {r.GetValueOrDefault("TargetPeriod")}");
            else leftOut.Add($"time period target of {r.GetValueOrDefault("ModalCase")}, which is not active");
        return lines;
        static bool On(Dictionary<string, string> r) => !(r.GetValueOrDefault("Active") ?? "").Equals("No", StringComparison.OrdinalIgnoreCase);
    }
}
