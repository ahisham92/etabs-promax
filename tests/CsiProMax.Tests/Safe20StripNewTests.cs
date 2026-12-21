using CsiProMax.E2k;
using CsiProMax.ProgramFiles;

/// <summary>
/// A new design strip in SAFE 20.1's own file: Ehab's strip-new.FDB, SAFE 20.1's Draw > Design Strips on RC-PN with its
/// defaults (Layer A, Column Strip, 72 in each side), CSA1 from grid A to grid D midway between grids 2 and 3 (issue 784,
/// 2026-12-17). The strip read from his save, drawn into RC-PN by the Engine, gives his file. Needs CPM_SAFE20_OWN.
/// </summary>
static class Safe20StripNewTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is not { Length: > 0 } folder) yield break;
        var start = Path.Combine(folder, "safe20-RC-PN-asis.FDB");
        var theirs = Path.Combine(folder, "strip-new.FDB");
        if (!File.Exists(start) || !File.Exists(theirs)) yield break;

        yield return ("safe20 strip new: CSA1 drawn into RC-PN as SAFE 20.1 saved it", () =>
        {
            // Every line his save adds to RC-PN's text (the strip, its two plan points and its design overwrites row).
            var (was, his) = (E2kWriter.Write(EdbSave.Open(start)).Split('\n').ToList(), E2kWriter.Write(EdbSave.Open(theirs)).Split('\n').ToList());
            var added = his.Where(l => (l.Contains("\"CSA1\"") || l.StartsWith("  POINT  \"101\"") || l.StartsWith("  POINT  \"102\"")) && !was.Contains(l)).ToList();
            Check(added.Count == 5, "his save adds " + string.Join(" / ", added));
            var lines = new List<string>(was);
            foreach (var l in added)
            {
                var head = l.TrimStart().Split("  ")[0];
                var at = lines.FindLastIndex(x => x.TrimStart().StartsWith(head + "  ", StringComparison.Ordinal) && (head != "POINT" || x.StartsWith("  POINT")));
                lines.Insert(at + 1, l);
            }
            var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-strip-new.FDB");
            try
            {
                var r = EdbSave.Save(start, E2kReader.Read(string.Join("\n", lines)), output);
                Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                var diffs = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(theirs), new HashSet<int> { 1, 6, 8, 9, 10, 11 });
                Check(diffs.Count == 0, string.Join(" | ", diffs.Take(8).Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}")));
            }
            finally { File.Delete(output); }
        });
    }
}
