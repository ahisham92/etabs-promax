using CsiProMax.E2k;
using CsiProMax.ProgramFiles;

/// <summary>
/// A point's punching shear overwrite in SAFE 20.1's own file: Ehab's punching-ow.FDB, SAFE 20.1's Design > Concrete
/// Slab/Beam Design > View/Revise Slab Punching Check Overwrites on joint 1 of RC-PN, Location Type Interior, the rest at
/// SAFE's defaults (issue 784, 2026-12-17). Needs CPM_SAFE20_OWN = the saves folder.
/// </summary>
static class Safe20PunchingTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    const string Line = "PUNCHINGSHEAROVERWRITES  \"1\"  \"Base\"  CHECK  \"Program Determined\"  LOCTYPE  \"Interior\"  PERIMETER  \"Auto\"  EFFDEPTH  \"Auto\"  REINFTYPE  \"None\"";

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is not { Length: > 0 } folder) yield break;
        var start = Path.Combine(folder, "safe20-RC-PN-asis.FDB");
        var theirs = Path.Combine(folder, "punching-ow.FDB");
        if (!File.Exists(start) || !File.Exists(theirs)) yield break;

        yield return ("safe20 punching: punching-ow.FDB reads joint 1 as Interior, RC-PN none", () =>
        {
            Check(E2kWriter.Write(EdbSave.Open(theirs)).Contains(Line, StringComparison.Ordinal), "joint 1's Interior is not read");
            Check(!E2kWriter.Write(EdbSave.Open(start)).Contains("PUNCHINGSHEAROVERWRITES", StringComparison.Ordinal), "RC-PN reads an overwrite it has not got");
        });

        yield return ("safe20 punching: joint 1 at the base made Interior in RC-PN as SAFE 20.1 saved it", () =>
        {
            var lines = E2kWriter.Write(EdbSave.Open(start)).Split('\n').ToList();
            var at = lines.FindIndex(l => l.StartsWith("$ GROUPS", StringComparison.Ordinal));
            lines.InsertRange(at, ["$ CONCRETE SLAB DESIGN PUNCHING OVERWRITES - GENERAL", "   " + Line, ""]);
            var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-punching.FDB");
            try
            {
                var r = EdbSave.Save(start, E2kReader.Read(string.Join("\n", lines)), output);
                Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                var diffs = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(theirs), new HashSet<int> { 1, 6, 8, 9, 10, 11 });
                Check(diffs.Count == 0, string.Join(" | ", diffs.Take(8).Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}")));
            }
            finally { File.Delete(output); }
        });

        // His punch-edge.FDB of 2026-12-22: the same form with Location Type Edge 1.
        var edge = Path.Combine(folder, "punch-edge.FDB");
        if (File.Exists(edge))
            yield return ("safe20 punching: joint 1 at the base made Edge 1 in RC-PN as SAFE 20.1 saved it", () =>
            {
                var lines = E2kWriter.Write(EdbSave.Open(start)).Split('\n').ToList();
                lines.InsertRange(lines.FindIndex(l => l.StartsWith("$ GROUPS", StringComparison.Ordinal)), ["$ CONCRETE SLAB DESIGN PUNCHING OVERWRITES - GENERAL", "   " + Line.Replace("Interior", "Edge 1", StringComparison.Ordinal), ""]);
                var output = Path.Combine(Path.GetTempPath(), "cpm-safe20-punching-edge.FDB");
                try
                {
                    var r = EdbSave.Save(start, E2kReader.Read(string.Join("\n", lines)), output);
                    Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                    var diffs = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(edge), new HashSet<int> { 1, 6, 8, 9, 10, 11 });
                    Check(diffs.Count == 0, string.Join(" | ", diffs.Take(8).Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}")));
                }
                finally { File.Delete(output); }
            });

        yield return ("safe20 punching: a user perimeter on SAFE 20.1 is refused by name", () =>
        {
            var e = new EdbEdits(ProgramModel.Open(start));
            var refused = "";
            try { e.SetPunching("1", new EdbEdits.Punching(0, 1, [(0, 0), (1, 0), (1, 1)], 0, 0, 0, 0, 0)); } catch (Exception ex) { refused = ex.Message; }
            Check(refused.Contains("SAFE 20.1", StringComparison.Ordinal), "not refused by name: " + refused);
        });
    }
}
