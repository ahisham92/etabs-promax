using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Notional load patterns from the forms' row (Define > Load Patterns > Notional, "Load Pattern Definitions - Auto
/// Notional Loads") written into the .EDB as ETABS 23.2 saved the same row itself (batch J, 2026-12-05, on
/// samples/edits/00-base.EDB, the README's deletes\\00-base): J02 a new pattern on Dead, 0.002, X; J02b a new pattern on Live, 0.003, Y; J02c J02's
/// ratio changed to 0.005. The loads section must match ETABS's save field for field, GUIDs aside. Needs the big-test
/// folder (CPM_BIG_TEST) beside the samples, which are not in the public repo.
/// </summary>
static class EdbSaveNotionalTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        var folder = Environment.GetEnvironmentVariable("CPM_BIG_TEST");
        if (string.IsNullOrEmpty(folder)) yield break;
        var samples = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(folder)!)!, "edb-older-versions", "samples");
        var baseFile = Path.Combine(samples, "edits", "00-base.EDB");
        var j = Path.Combine(samples, "defs-J");

        // The form's row as the Engine keeps it: the form says Global X / Global Y, ETABS's table X / Y.
        static void Row(StructuralModel m, string pattern, string basePattern, string ratio, string dir)
        {
            m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
            var rows = m.DefinitionTables.TryGetValue(EdbSave.NotionalTable, out var r) ? r : m.DefinitionTables[EdbSave.NotionalTable] = [];
            rows.RemoveAll(x => x.GetValueOrDefault("LoadPattern") == pattern);
            rows.Add(new() { ["LoadPattern"] = pattern, ["BasePattern"] = basePattern, ["LoadRatio"] = ratio, ["LoadDir"] = dir });
        }

        // ETABS's J02/J02b base (deletes\00-base on the PC) has its cases marked run where edits/00-base has not, so a
        // new pattern is compared by its own pattern and case records; a change on J02 itself by the whole loads section.
        void Same(string name, string from, Action<StructuralModel> change, string etabs, params string[] only)
        {
            var model = EdbSave.Open(from);
            change(model);
            var output = Path.Combine(Path.GetTempPath(), "cpm-notional-" + name + ".EDB");
            var r = EdbSave.Save(from, model, output);
            Check(r.Written, name + " not written: " + string.Join(" | ", r.Refused));
            var d = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(Path.Combine(j, etabs + ".EDB")), new HashSet<int> { 9, 10, 11 })
                .Where(x => x.Section == 6 && (only.Length == 0 || only.Any(x.Path.StartsWith))).ToList();
            Check(d.Count == 0, $"{d.Count} differences in the loads section, first {string.Join("; ", d.Take(6).Select(x => $"{x.Path}: {x.Ours} | {x.Theirs}"))}");
            var line = EdbModel.E2k(ProgramFile.Read(output)).Split('\n').Select(l => System.Text.RegularExpressions.Regex.Replace(l.Trim(), @"\s+", " ")).Where(l => l.Contains("TYPE \"Notional\"")).ToList();
            var theirs = File.ReadAllLines(Path.Combine(j, etabs + ".e2k")).Select(l => System.Text.RegularExpressions.Regex.Replace(l.Trim(), @"\s+", " ")).Where(l => l.Contains("TYPE \"Notional\"")).ToList();
            Check(line.SequenceEqual(theirs), string.Join(" | ", line) + " against ETABS's " + string.Join(" | ", theirs));
            File.Delete(output);
        }

        yield return ("edb save notional: a new pattern on Dead, 0.002, X from the form's row, as ETABS saved it (J02)", () =>
            Same("j02", baseFile, m => { m.AddLoadPattern("CPM-NOTX", "Notional", 0); Row(m, "CPM-NOTX", "Dead", "0.002", "Global X"); }, "J02-notional", "/0/2/", "/3/3/"));

        yield return ("edb save notional: a new pattern on Live, 0.003, Y from ETABS's table row, as ETABS saved it (J02b)", () =>
            Same("j02b", baseFile, m => { m.AddLoadPattern("CPM-NOTY", "Notional", 0); Row(m, "CPM-NOTY", "Live", "0.003", "Y"); }, "J02b-notional-live-y", "/0/2/", "/3/3/"));

        yield return ("edb save notional: an existing pattern's ratio changed to 0.005, as ETABS saved it (J02c)", () =>
            Same("j02c", Path.Combine(j, "J02-notional.EDB"), m => Row(m, "CPM-NOTX", "Dead", "0.005", "X"), "J02c-notional-edit"));

        yield return ("edb save notional: a row on a pattern that is not notional, or a direction ETABS has no save of, is named", () =>
        {
            var m = EdbSave.Open(baseFile);
            m.AddLoadPattern("CPM-NOTZ", "Notional", 0);
            Row(m, "CPM-NOTZ", "Dead", "0.002", "Z");
            var r = EdbSave.Save(baseFile, m, Path.Combine(Path.GetTempPath(), "cpm-notional-z.EDB"));
            Check(!r.Written && r.Refused.Any(x => x.Contains(EdbSave.NotionalTable)), string.Join(" | ", r.Refused));
        });
    }
}
