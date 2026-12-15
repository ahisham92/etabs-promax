using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>reverse_frames then align_joints on one beam, saved in one go (every-command rerun on the run copy 2026-12-15:
/// the file's B667 on 20951-20949 was the Engine's 20953-20951, refused as "the Engine's line POINT 20953 ... has no
/// step"): the beam is reversed (ETABS 23.2's X01, X02), then its end goes to the new point (joint-moves M03). Needs
/// ETABS 23.2's 00-base (tonight's bases, or the samples' edits/00-base.EDB).</summary>
static class EdbReversedEndMoveTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static string? Base() => new[] { "/mnt/project-files/pc-captures/tonight/bases/00-base.EDB", "/tmp/models/etabs-small-00-base.EDB",
        Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is { Length: > 0 } s ? Path.Combine(s, "edits", "00-base.EDB") : "" }.FirstOrDefault(File.Exists);

    public static IEnumerable<(string, Action)> All()
    {
        if (Base() is null) yield break;
        foreach (var moveI in new[] { true, false })
            yield return ($"edb save: a beam reversed with its {(moveI ? "new I" : "new J")} end on a new point, in one save, is written (00-base)", () =>
            {
                var source = Base()!;
                // A beam of its own on Story1 (B99 on new points 97-98), saved first: the program reverses a beam on one story.
                var start = Path.Combine(Path.GetTempPath(), "cpm-reversed-start-" + Guid.NewGuid().ToString("N")[..8] + ".EDB");
                var text = E2kWriter.Write(EdbSave.Open(source)).Split('\n').Select(l => l.TrimEnd('\r')).ToList();
                void After(string starts, params string[] add) { var i = text.FindLastIndex(l => l.TrimStart().StartsWith(starts, StringComparison.Ordinal)); Check(i >= 0, "no " + starts); text.InsertRange(i + 1, add); }
                After("POINT ", "  POINT  \"97\"  30000  0", "  POINT  \"98\"  36000  0");
                After("LINE ", "  LINE  \"B99\"  BEAM  \"97\"  \"98\"  0");
                var assign = text.Last(l => l.TrimStart().StartsWith("LINEASSIGN ", StringComparison.Ordinal) && l.Contains("\"Story1\"") && l.Contains("  \"B"));
                After("LINEASSIGN ", System.Text.RegularExpressions.Regex.Replace(assign, @"LINEASSIGN\s+""[^""]+""", "LINEASSIGN  \"B99\""));
                var first = EdbSave.Save(source, E2kReader.Read(string.Join("\r\n", text)), start);
                Check(first.Written, "B99 not written: " + string.Join(" | ", first.Refused));
                source = start;
                var file = EdbSave.Open(source);
                var beam = file.Line("B99")!;
                var (pi, pj) = (beam.PointI, beam.PointJ);
                var p = file.Point(moveI ? pj : pi)!;
                text = E2kWriter.Write(file).Split('\n').Select(l => l.TrimEnd('\r')).ToList();
                After("POINT ", $"  POINT  \"99\"  {E2kText.Number(p.X + 500)}  {E2kText.Number(p.Y + 500)}");
                var line = text.FindIndex(l => l.TrimStart().StartsWith($"LINE  \"{beam.Label}\"", StringComparison.Ordinal));
                // Reversed (J, I), then the end that was the file's J (now I) or I (now J) moved to 99.
                text[line] = moveI ? $"  LINE  \"{beam.Label}\"  BEAM  \"99\"  \"{pi}\"  0" : $"  LINE  \"{beam.Label}\"  BEAM  \"{pj}\"  \"99\"  0";
                var target = E2kReader.Read(string.Join("\r\n", text));
                var output = Path.Combine(Path.GetTempPath(), "cpm-reversed-end-" + Guid.NewGuid().ToString("N")[..8] + ".EDB");
                try
                {
                    var r = EdbSave.Save(source, target, output);
                    Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                    Check(r.Edits.Any(e => e.StartsWith("reverse beam", StringComparison.Ordinal)) && r.Edits.Any(e => e.StartsWith("move end", StringComparison.Ordinal)), "not a reverse and an end move: " + string.Join(" | ", r.Edits));
                    var back = EdbSave.Open(output);
                    var b = back.Line(beam.Label)!;
                    Check(moveI ? b.PointI == "99" && b.PointJ == pi : b.PointI == pj && b.PointJ == "99", $"{beam.Label} is {b.PointI}-{b.PointJ} in the file");
                    var left = EdbSave.Differences(back, target).Where(d => !d.Contains("File saved as")).ToList();
                    Check(left.Count == 0, "differs: " + string.Join(" | ", left.Take(6)));
                }
                finally { File.Delete(output); File.Delete(start); }
            });
    }
}
