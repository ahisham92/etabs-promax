using CsiProMax.ProgramFiles;

/// <summary>A null line deleted from the .EDB (set_slab_line_release delete, 0.4.115 every-option test: the line stayed in
/// the file). R26 is R00 with one null line L1 (frame 1722, a bay of list 4, two new joints and plan points) that ETABS
/// drew and saved; deleting it again must give R00 back. Needs CPM_BIG_TEST (etabs-saves/run-copy R00 and R26).</summary>
static class EdbNullLineDeleteTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_BIG_TEST") is not { Length: > 0 } big) yield break;
        var saves = Path.Combine(big, "etabs-saves", "run-copy");
        if (!File.Exists(Path.Combine(saves, "R26-null-line.EDB"))) yield break;
        yield return ("edb edits: a null line deleted from R26 gives ETABS's R00 back", () =>
        {
            var model = ProgramModel.Open(Path.Combine(saves, "R26-null-line.EDB"));
            new EdbEdits(model).DeleteFrame("1722");
            AnalysisResults.ModelChanged(model);
            var written = Path.Combine(Path.GetTempPath(), "cpm-null-line-delete.EDB");
            model.Write(written);
            model = ProgramModel.Open(written);
            File.Delete(written);
            var theirs = ProgramModel.Open(Path.Combine(saves, "R00-resave-unchanged.EDB"));
            // The mesh and the save's own project information aside, as the other R tests leave them.
            var mesh = new[] { "/Shell@30/96", "/Shell@30/98", "/Shell@30/100", "/NumMeshPoints", "/NumMeshElements", "/S_FrameAutoMesh@1/" };
            var left = ProgramFileDiff.Of(model, theirs, new HashSet<int> { 9, 10, 11 })
                .Where(d => !(d.Section == 1 && d.Path.EndsWith("/ProjectInformation@6/14")) && !mesh.Any(d.Path.Contains))
                // R26 carries the 557 shear wall design section changes of that PC session that R23-R41 all carry.
                .Where(d => !(d.Section == 8 && d.Path.Contains("/WallSection/"))).ToList();
            if (left.Count > 0) throw new Exception($"{left.Count} differences, first {string.Join("; ", left.Take(6).Select(d => $"{d.Section}{d.Path}: {d.Ours} | {d.Theirs}"))}");
        });
    }
}
