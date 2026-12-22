using CsiProMax.E2k;
using CsiProMax.Model;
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

        // His punching saves of 2026-12-22 on joint 1: Location Type Corner 1, Check Punching Shear No, the form's own four
        // corners as a Specified Perimeter, and Rebar Ties with the form's own values.
        const string perimeter = "PUNCHINGSHEARPERIMETER  \"1\"  \"Base\"  POINTNUM  ";
        foreach (var (name, line) in new[]
        {
            ("punch-corner", Line.Replace("Interior", "Corner 1", StringComparison.Ordinal)),
            ("punch-check-no", Line.Replace("Interior", "Auto", StringComparison.Ordinal).Replace("Program Determined", "No", StringComparison.Ordinal)),
            ("punch-perimeter", Line.Replace("Interior", "Auto", StringComparison.Ordinal).Replace("PERIMETER  \"Auto\"", "PERIMETER  \"User Perimeter\"", StringComparison.Ordinal)),
            ("punch-reinf", Line.Replace("Interior", "Auto", StringComparison.Ordinal).Replace("REINFTYPE  \"None\"", "REINFTYPE  \"Rebar Ties\"  REINFPAT  \"Orthogonal\"  REINFFY  50000  REINFDIA  0.5  REINFSPCG  3", StringComparison.Ordinal)),
        })
        {
            var saved = Path.Combine(folder, name + ".FDB");
            if (!File.Exists(saved)) continue;
            string[] corners = name == "punch-perimeter"
                ? ["$ CONCRETE SLAB DESIGN PUNCHING OVERWRITES - USER PERIMETER", .. new[] { (-12, -12), (12, -12), (12, 12), (-12, 12) }.Select((c, k) => $"   {perimeter}{k + 1}  X  {c.Item1}  Y  {c.Item2}  RADIUS  0  ISNULL  \"No\""), ""] : [];
            yield return ($"safe20 punching: {name} read and written as SAFE 20.1 saved it", () =>
            {
                var read = E2kWriter.Write(EdbSave.Open(saved));
                Check(read.Contains(line, StringComparison.Ordinal) && corners.All(c => read.Contains(c.Trim(), StringComparison.Ordinal)), "not read: " + string.Join(" | ", read.Split('\n').Where(l => l.Contains("PUNCHING", StringComparison.Ordinal))));
                var lines = E2kWriter.Write(EdbSave.Open(start)).Split('\n').ToList();
                lines.InsertRange(lines.FindIndex(l => l.StartsWith("$ GROUPS", StringComparison.Ordinal)), ["$ CONCRETE SLAB DESIGN PUNCHING OVERWRITES - GENERAL", "   " + line, "", .. corners]);
                var output = Path.Combine(Path.GetTempPath(), $"cpm-safe20-{name}.FDB");
                try
                {
                    var r = EdbSave.Save(start, E2kReader.Read(string.Join("\n", lines)), output);
                    Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                    var diffs = ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(saved), new HashSet<int> { 1, 6, 8, 9, 10, 11 });
                    Check(diffs.Count == 0, string.Join(" | ", diffs.Take(8).Select(d => $"{d.Section} {d.Path}: {d.Ours} / {d.Theirs}")));
                }
                finally { File.Delete(output); }
            });
        }

        yield return ("safe20 punching: a rounded corner is refused by name, and SAFE has no check Yes", () =>
        {
            Check(EdbSave.PunchingOf(new SlabDefs.Punching("1", "Story1", Perimeter: [[0, 0, 1], [1, 0], [1, 1]]), out _)?.Contains("rounded corner", StringComparison.Ordinal) == true, "a rounded corner is not refused");
            Check(EdbSave.PunchingOf(new SlabDefs.Punching("1", "Story1", "Yes"), out _)?.Contains("only Program Determined and No", StringComparison.Ordinal) == true, "Yes is not refused");
            // In no SAFE save yet: Stud Rails and the Radial pattern.
            foreach (var (type, pattern, word) in new[] { (2, 0, "Stud Rails"), (1, 1, "Radial") })
            {
                var refused = "";
                try { new EdbEdits(ProgramModel.Open(start)).SetPunching("1", new EdbEdits.Punching(0, 0, null, type, pattern, 50000, 0.5, 3)); } catch (Exception ex) { refused = ex.Message; }
                Check(refused.Contains(word, StringComparison.Ordinal) && refused.Contains("SAFE 20.1", StringComparison.Ordinal), word + " is not refused by name: " + refused);
            }
        });
    }
}
