using CsiProMax.ProgramFiles;

/// <summary>
/// Design strips stand on joints by their place in the joint list: deleting a beam that takes its joints out moves the
/// strips' joint numbers down with the others, so every strip still reads back (SAFE 20.1's RC-PN lost CSA5 to CSA10 in the
/// every-option test, Ehab 2026-12-14). Runs on SAFE 20.1's own files when CPM_SAFE20_FDB names a folder of them.
/// </summary>
static class Safe20StripTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static List<string> StripLines(ProgramFile file) =>
        EdbModel.E2k(file).Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("STRIP ", StringComparison.Ordinal)).ToList();

    public static IEnumerable<(string, Action)> All()
    {
        var folder = Environment.GetEnvironmentVariable("CPM_SAFE20_FDB");
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) yield break;
        var files = Directory.GetFiles(folder, "*.FDB").Concat(Directory.GetFiles(folder, "*.fdb")).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(f => f).ToList();
        if (files.Count == 0) yield break;
        yield return ("SAFE 20.1 .FDB: deleting a frame keeps every design strip on its own joints", () =>
        {
            var path = files.OrderByDescending(f => new FileInfo(f).Length).First();
            var model = ProgramModel.Open(path);
            var before = StripLines(model.File);
            Check(before.Count > 0, "the file has strips");
            // The file's first frame by its own name (RC-PN, a flat slab, has columns and no beam): its joints that
            // nothing else uses go with it, and the joints after them move down one.
            var frame = EdbModel.E2kWithNames(model.File).Names.Frames.Values.OrderBy(n => int.TryParse(n, out var i) ? i : int.MaxValue).First();
            new EdbEdits(model).DeleteFrame(frame);
            var back = ProgramFile.Read(model.Write());
            Check(RecordCoverage.Check(back, RecordLayouts.Shipped("SAFE")).All(r => r.Same), "the changed file does not read back whole");
            var after = StripLines(back);
            Check(after.Count == before.Count, $"{before.Count} strip lines before the delete, {after.Count} after");
        });
    }
}
