using CsiProMax.E2k;

namespace CsiProMax.Model;

/// <summary>
/// ETABS 23.2's Section Designer sections as its .e2k has them, under "$ SECTION DESIGNER SECTIONS": a header line
/// (SDSECTION "SD1" TYPE "FRAME" DESIGNTYPE ... NUMSHAPES n ANGLE a), then each shape's lines (SHAPE i MATERIAL ...
/// SHAPETYPE ..., its EDGE, CORNER and TIEBARSIZE lines). The lines are kept as ETABS wrote them, so a section the
/// Engine does not change goes back exactly; the Section Designer window rewrites a section's lines as a whole.
/// </summary>
public static class SectionDesigner
{
    public const string Heading = "SECTION DESIGNER SECTIONS";

    static bool Of(string line, string name) => E2kText.Tokenize(line) is { Count: >= 2 } t && t[0] == "SDSECTION" && E2kText.Unquote(t[1]) == name;

    /// <summary>The section's lines without SDSECTION and its name, each as its tokens.</summary>
    public static List<List<string>> Lines(StructuralModel m, string name) =>
        m.Passthrough.Find(s => s.Heading == Heading)?.Lines.Where(l => Of(l, name)).Select(l => E2kText.Tokenize(l).Skip(2).ToList()).ToList() ?? [];

    public static bool Has(StructuralModel m, string name) => Lines(m, name).Count > 0;

    /// <summary>The drawn shapes of the sections of <paramref name="from"/> for the same model read back from SAP2000's tables, which have none: an edit that goes by the
    /// tables (a level moved, a footing drawn, tables taken in) lost every drawn section's shapes, and the next save was refused for it (the full test of 0.5.3, 2027-01-02).</summary>
    public static void Carry(StructuralModel from, StructuralModel made, Func<string, string>? section = null, Func<string, string>? material = null)
    {
        foreach (var s in from.FrameSections)
        {
            if (Lines(from, s.Name) is not { Count: > 0 } lines) continue;
            var name = section?.Invoke(s.Name) ?? s.Name;
            if (made.FrameSections.Find(x => x.Name == name) is not { } own || Has(made, name)) continue;
            // A SAP2000 text gives a drawn section back as General with its values (S2kReader): it is the drawn one again. Left General, every save after
            // a changed label said that the section's shapes are not written (full test, 2027-01-02).
            if (own.Shape == "General" && s.Shape == "SD Section")
                own.Lines = [["MATERIAL", E2kText.Quote(own.Material), "SHAPE", E2kText.Quote("SD Section")], .. own.Lines.Where(l => l.Count > 0 && PropertyDefs.FrameModifiers.Contains(l[0]))];
            if (own.Shape != "SD Section") continue;
            if (material is not null)
                foreach (var l in lines)
                    for (var i = 0; i + 1 < l.Count; i++) if (l[i] is "MATERIAL" or "REBARMATERIAL") l[i + 1] = E2kText.Quote(material(E2kText.Unquote(l[i + 1])));
            Set(made, name, lines);
        }
    }

    /// <summary>Puts the section's lines in place of the ones it had (none takes them away), where it had them.</summary>
    public static void Set(StructuralModel m, string name, IReadOnlyList<IReadOnlyList<string>> lines, string? was = null)
    {
        foreach (var l in lines)
        {
            if (l.Count == 0) throw new ArgumentException("A Section Designer line is empty.");
            for (var i = 0; i + 1 < l.Count; i++)
                if (l[i] is "MATERIAL" or "REBARMATERIAL" && !m.Materials.Exists(x => x.Name == E2kText.Unquote(l[i + 1])))
                    throw new ArgumentException($"There is no material '{E2kText.Unquote(l[i + 1])}'.");
        }
        var section = m.Passthrough.Find(s => s.Heading == Heading);
        if (section is null)
        {
            if (lines.Count == 0) return;
            section = new RawSection { Heading = Heading, After = "FRAME SECTIONS" };
            m.Passthrough.Add(section);
        }
        var at = section.Lines.FindIndex(l => Of(l, was ?? name));
        section.Lines.RemoveAll(l => Of(l, was ?? name) || Of(l, name));
        if (at < 0 || at > section.Lines.Count) at = section.Lines.Count;
        section.Lines.InsertRange(at, lines.Select(l => "  SDSECTION " + E2kText.Quote(name) + "  " + string.Join("  ", l)));
        if (section.Lines.Count == 0) m.Passthrough.Remove(section);
    }
}
