using CsiProMax.Model;

namespace CsiProMax.E2k;

/// <summary>
/// Words ETABS's text has of the definitions in an .EDB that the Engine's own model does not follow: a material's, a section's and a slab's or
/// deck's notes, the fillet of a steel I, a concrete trapezoid's bars, joints that stand on their own, and the lateral targets of the design optimization (ETABS 23.2's own
/// D0396-s.e2k, 2026-12-31). They go into an exported .e2k only, so that a save never compares them.
/// </summary>
static class FileWordsText
{
    const string Steel = "STEEL DESIGN PREFERENCES", Bars = "CONCRETE SECTIONS", Frames = "FRAME SECTIONS";

    /// <summary>The text with those words, each on the first line of its definition and only where that line has none of its own.</summary>
    internal static string Add(StructuralModel m, string text, List<string> leftOut)
    {
        var words = (m.WordsOfDefinitions ?? []).GroupBy(w => (w.Kind, w.Name)).ToDictionary(g => g.Key, g => g.ToList());
        var bars = (m.BarsForText ?? []).ToDictionary(b => b.Name, b => b.Line, StringComparer.Ordinal);
        var targets = Targets(m, leftOut);
        // A point drawn since under the same name is another one.
        var drawn = m.Points.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        var lone = (m.LoneJointsForText ?? []).Where(j => !drawn.Contains(j.Point)).ToList();
        leftOut.AddRange((m.LoneJointsForText ?? []).Where(j => drawn.Contains(j.Point)).Select(j => $"joint {j.Point} standing on its own, whose name a new point has"));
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
                if (words.Remove((t[0], E2kText.Unquote(t[1])), out var its))
                    foreach (var w in its)
                        // The fillet belongs to the shape ETABS was given it for: a section made another since has none.
                        if (E2kText.Value(t, w.Word) is null && (w.Word != "R" || E2kText.Value(t, "SHAPE") == "Steel I/Wide Flange")) line = line.TrimEnd() + $"  {w.Word} {w.Value}";
                if (t[0] == "FRAMESECTION" && E2kText.Value(t, "SHAPE") == "Concrete Trapezoid" && bars.TryGetValue(E2kText.Unquote(t[1]), out var own)) trapezoids.Add(own);
                if (t[0] == "CONCRETESECTION") trapezoids.RemoveAll(l => E2kText.Tokenize(l)[1] == t[1]);
            }
            lines.Add(line);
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
