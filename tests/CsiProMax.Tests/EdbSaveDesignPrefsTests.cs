using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Steel frame design preferences and shear wall pier design overwrites saved straight into the .EDB from the form's rows
/// (every-button test 2026-12-05), each against ETABS 23.2's own save of the same change (defs-J: J01-steel-patllf on
/// edits/00-base, J05-pier-llrf on the run copy J05-resave). Needs the samples beside the big-test folder (CPM_BIG_TEST),
/// which are not in the public repo.
/// </summary>
static class EdbSaveDesignPrefsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        var folder = Environment.GetEnvironmentVariable("CPM_BIG_TEST");
        if (string.IsNullOrEmpty(folder)) yield break;
        var samples = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(folder)!)!, "edb-older-versions", "samples");

        List<ProgramFileDiff.Difference> Written(string source, string table, Dictionary<string, string> row, string etabs)
        {
            var model = EdbSave.Open(source);
            model.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
            model.DefinitionTables[table] = [row];
            var output = Path.Combine(Path.GetTempPath(), "cpm-design-prefs-" + Path.GetFileNameWithoutExtension(etabs) + ".EDB");
            var r = EdbSave.Save(source, model, output);
            Check(r.Written, table + " not written: " + string.Join(" | ", r.Refused));
            var diffs = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(etabs), new HashSet<int> { 9, 10, 11 }).Where(d => d.Section == 8).ToList();
            File.Delete(output);
            return diffs;
        }

        // J01: the AISC 360-16 table applied with PatLLF 0.75. ETABS also swapped fields 60 and 62 (0.9 and 0.85, in no
        // table) and changed a concrete preference flag and item 4 of the 2001 group on its save; the rest is equal.
        yield return ("edb save: steel design preferences from the form's rows as ETABS saved J01", () =>
        {
            var etabs = Path.Combine(samples, "defs-J", "J01-steel-patllf.EDB");
            if (!File.Exists(etabs)) return;
            var diffs = Written(Path.Combine(samples, "edits", "00-base.EDB"), "Steel Frame Design Preferences - AISC 360-16", new() { ["PatLLF"] = "0.75" }, etabs)
                .Where(d => d.Path.Contains("SteelPreferences") && !d.Path.EndsWith("Guid") && !d.Path.EndsWith("/60") && !d.Path.EndsWith("/62")).ToList();
            Check(diffs.Count == 0, string.Join(" | ", diffs.Take(6).Select(d => $"{d.Path}: {d.Ours} / {d.Theirs}")));
        });

        // J05: the ACI 318-19 pier overwrite table applied with C1 at ST-00-GF-TOC LLRF 0.9: all 137 pier overwrite records
        // as ETABS rewrote them (names are new GUIDs). The pier sections' design data (WallSection) are the writer's
        // results clearing, which ETABS's save kept; they are not the overwrites.
        yield return ("edb save: pier design overwrites from the form's rows as ETABS saved J05", () =>
        {
            var etabs = Path.Combine(samples, "defs-J", "J05-pier-llrf.EDB");
            if (!File.Exists(etabs)) return;
            var diffs = Written(Path.Combine(samples, "defs-J", "J05-resave.EDB"), "Shear Wall Pier Design Overwrites - ACI 318-19",
                new() { ["Story"] = "ST-00-GF-TOC", ["Pier"] = "C1", ["LLRF"] = "0.9" }, etabs)
                .Where(d => d.Path.Contains("WallOverwrite") && !d.Path.EndsWith("/Name")).ToList();
            Check(diffs.Count == 0, string.Join(" | ", diffs.Take(6).Select(d => $"{d.Path}: {d.Ours} / {d.Theirs}")));
        });

        // A word of the steel form, or a pier overwrite field other than LLRF, is refused by name (no save shows its code).
        yield return ("edb save: an unproven steel preference word is refused by name", () =>
        {
            var source = Path.Combine(samples, "edits", "00-base.EDB");
            if (!File.Exists(source)) return;
            var model = EdbSave.Open(source);
            model.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
            model.DefinitionTables["Steel Frame Design Preferences - AISC 360-16"] = [new() { ["FrameType"] = "OMF" }];
            var r = EdbSave.Save(source, model, Path.Combine(Path.GetTempPath(), "cpm-design-prefs-refused.EDB"));
            Check(!r.Written && r.Refused.Any(x => x.Contains("FrameType")), string.Join(" | ", r.Refused));
        });
    }
}
