using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// A new beam in SAFE 20.1's own .FDB takes the Engine's output station spacing: SAFE's beam it copies has 24 in, the
/// Engine's beam asks 0.5 m (19.685 in), and the save's read back refused 17 every-option cases on SAFE 20.1's RC-PN for
/// it (Ehab 2026-12-14). Runs on SAFE 20.1's own files when CPM_SAFE20_FDB names a folder of them, as Safe20FdbTests.
/// </summary>
static class Safe20SpacingTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        var folder = Environment.GetEnvironmentVariable("CPM_SAFE20_FDB");
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) yield break;
        var files = Directory.GetFiles(folder, "*.FDB").Concat(Directory.GetFiles(folder, "*.fdb")).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(f => f).ToList();
        if (files.Count == 0) yield break;
        yield return ("SAFE 20.1 .FDB: a new beam takes the Engine's output station spacing, its stations counted as SAFE 20.1 counts them", () =>
        {
            var path = files.OrderByDescending(f => new FileInfo(f).Length).First();
            var model = ProgramModel.Open(path);
            var read = EdbModel.Read(model.File);
            var z = read.Elevation(read.Stories.Count - 1);
            var edits = new EdbEdits(model);
            var section = read.FrameSections.First().Name;
            var (a, b) = (edits.AddJoint(-1000, -1000, z), edits.AddJoint(-1000 + 240, -1000, z));
            var frame = edits.AddFrame(a, b, section);
            var copied = edits.MaxStationSpacingOf(frame);
            Check(copied is > 0, "the beam copied has its stations by spacing");
            edits.SetNewFrameStationSpacing(frame, 19.685039370079);
            Check(Math.Abs(edits.MaxStationSpacingOf(frame)!.Value - 19.685039370079) < 1e-9, "the spacing set");
            var bytes = model.Write();
            var back = ProgramFile.Read(bytes);
            Check(RecordCoverage.Check(back, RecordLayouts.Shipped("SAFE")).All(r => r.Same), "the changed file does not read back whole");
            var again = new EdbEdits(ProgramModel.Open(back));
            Check(Math.Abs(again.MaxStationSpacingOf(frame)!.Value - 19.685039370079) < 1e-9, "the spacing read back from the file");
        });
    }
}
