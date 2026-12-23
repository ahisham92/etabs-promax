using CsiProMax.E2k;

namespace CsiProMax.Model;

/// <summary>
/// What names a SAFE model's renamed material, load pattern, load case or combination, in the lines the tools did not
/// carry along: a deck's concrete and steel, a column's bars, a tendon section; the load cases and the mass source that take
/// a pattern; the table sets of the Show Tables form. Left under the old name they named something the model no longer
/// had, and the save was refused (Ehab's SAFE 20.1 file and Ahmed's SAFE 22.7 file, 2026-12-23).
/// </summary>
public static class SafeRenameFollow
{
    /// <summary>After a rename (<paramref name="kind"/>: material, pattern, case or combo) on a SAFE model; other programs' models are left alone.</summary>
    public static void Now(StructuralModel m, string kind, string? was, string name)
    {
        if (m.Target != "safe" || was is not { Length: > 0 } || was == name) return;
        var (old, made) = (E2kText.Quote(was), E2kText.Quote(name));
        bool Names(List<string> t, int i) => t[i] == old && i > 0 && kind switch // the word before the name says what it names
        {
            "material" => t[i - 1].EndsWith("MATERIAL", StringComparison.Ordinal) || t[i - 1] == "REBARMAT", // the strips' design overwrites (Ehab's RC-PN, 2026-12-23)
            "pattern" => i == 2 && t[0] is "DBTABLESETLOADPATTERN" or "MASSSOURCELOAD" || i == 1 && t[0] is "SEISMIC" or "WIND" or "WINDEXPOSURE"
                || t[i - 1] == "LOADPAT" || t[i - 1] == "LOADNAME" && E2kText.Value(t, "LOADTYPE") == "\"Load Pattern\"",
            "case" => i == 2 && t[0] == "DBTABLESETLOADCASE" || t[i - 1] is "INITCOND" or "MODALCASE" or "USERMODALCASE" or "HYPERSTATICCASE",
            "combo" => i == 2 && t[0] == "DBTABLESETCOMBO",
            _ => false,
        };
        bool Swap(List<string> t)
        {
            var hit = false;
            for (var i = 1; i < t.Count; i++) if (Names(t, i)) { t[i] = made; hit = true; }
            return hit;
        }
        foreach (var line in m.Materials.Cast<Definition>().Concat(m.FrameSections).Concat(m.ShellSections).SelectMany(d => d.Lines).Concat(m.LoadCases.SelectMany(c => c.Lines))) Swap(line);
        foreach (var section in m.Passthrough)
            for (var i = 0; i < section.Lines.Count; i++)
                if (section.Lines[i].Contains(old, StringComparison.Ordinal) && E2kText.Tokenize(section.Lines[i]) is var t && Swap(t)) section.Lines[i] = "  " + string.Join("  ", t);
    }
}
