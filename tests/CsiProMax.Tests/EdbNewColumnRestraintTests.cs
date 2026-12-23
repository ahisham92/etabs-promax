using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// A new column drawn at a new plan point with its base joint restrained, as ETABS 23.2 Ultimate saved G07a (all six
/// fixed) and G07b (UZ only) on 2026-12-14: POINT "10" 50000 0, LINE "C10" COLUMN "10" "10" 1, its Story1 section
/// COL400 and POINTASSIGN "10" "Base" RESTRAINT. The plain test runs on the test model; the G07 comparison needs the saves.
/// </summary>
static class EdbNewColumnRestraintTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    const string Tonight = "/mnt/project-files/pc-captures/tonight";

    /// <summary>The model with G07's lines added after the last line of their kind (as the Engine's add_columns and
    /// set_restraints leave them).</summary>
    internal static StructuralModel WithColumn(StructuralModel m, string point, double x, double y, string column, string story, string bottom, string section, string restraint)
    {
        var lines = E2kWriter.Write(m).Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        void After(string starts, string line)
        {
            var at = lines.FindLastIndex(l => l.TrimStart().StartsWith(starts, StringComparison.Ordinal));
            if (at < 0) throw new Exception("no " + starts + " line");
            lines.Insert(at + 1, line);
        }
        After("POINT ", $"  POINT \"{point}\"  {E2kText.Number(x)} {E2kText.Number(y)} ");
        After("LINE ", $"  LINE  \"{column}\"  COLUMN  \"{point}\"  \"{point}\"  1");
        if (restraint.Length > 0) After("POINTASSIGN ", $"  POINTASSIGN  \"{point}\"  \"{bottom}\"  RESTRAINT \"{restraint}\"  ");
        After("LINEASSIGN ", $"  LINEASSIGN  \"{column}\"  \"{story}\"  SECTION \"{section}\"  MINNUMSTA 3 AUTOMESH \"YES\"  MESHATINTERSECTIONS \"YES\"  ");
        return E2kReader.Read(string.Join("\r\n", lines));
    }

    static List<string> Differences(string source, StructuralModel target, string output)
    {
        var r = EdbSave.Save(source, target, output);
        Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
        return EdbSave.Differences(EdbSave.Open(output), target).Where(d => !d.Contains("File saved as")).ToList();
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edb edits: a joint restrained UZ only is G07b's record (flags 0 0 1 0 0 0, code 35) (the reader takes RESTRAINT from the flags); fixed and pinned keep 32 and 33", () =>
        {
            var m = ProgramModel.Open(ProgramFile.Read(EdbEditsTests.Model()));
            static List<Value> Joints(ProgramModel m) => m.Section(4).Items![0].Items!.Where(j => j.Class == "Joint").ToList();
            var joint = Joints(m).First(j => j.Items![35].Class is null).Items![0].Text!;
            var e = new EdbEdits(m);
            foreach (var (dofs, code) in new[] { (new[] { "UZ" }, 35), (["UX", "UY", "UZ"], 33), (["UX", "UY", "UZ", "RX", "RY", "RZ"], 32), (["UZ"], 35), (["RX", "RY"], 31), (["UX", "UY"], 31), (["UX", "UY", "UZ", "RZ"], 33), (["RX", "RY", "RZ"], 34), (["UX", "RX", "RY", "RZ"], 34), (["UX", "UY", "RX", "RY", "RZ"], 34) })
            {
                e.SetRestraint(joint, dofs.ToHashSet());
                var back = ProgramModel.Open(ProgramFile.Read(m.Write()));
                var r = Joints(back).First(j => j.Items![0].Text == joint).Items![35];
                Check(r.Items![3].Number == code, $"{string.Join(" ", dofs)}: code {r.Items[3].Number}, not {code}");
                var flags = string.Join("", r.Items[2].Items!.Select(f => f.Number));
                Check(flags == string.Concat(new[] { "UX", "UY", "UZ", "RX", "RY", "RZ" }.Select(d => dofs.Contains(d) ? "1" : "0")), $"{string.Join(" ", dofs)}: flags {flags}");
            }
            // ETABS's own save of all 63 sets (AS1a, 2026-12-23) shows the rule, so none is said; taking the restraint off leaves no record.
            Check(e.Unproven.All(u => !u.Contains("restraint")), "every set is ETABS's own");
            Check(EdbEdits.RestraintCode(new HashSet<string>()) is null, "no direction has a code");
            e.RemoveRestraint(joint);
            Check(Joints(ProgramModel.Open(ProgramFile.Read(m.Write()))).First(j => j.Items![0].Text == joint).Items![35].Class is null, "the restraint is still on");
        });

        var g07 = Path.Combine(Tonight, "results", "G07");
        var vd02 = Path.Combine(Tonight, "verify", "demcbl", "VD02-spandrel.EDB");
        if (File.Exists(Path.Combine(g07, "G07a.e2k")) && File.Exists(vd02))
            foreach (var (which, restraint, vd) in new[] { ("a", "UX UY UZ RX RY RZ", "VD16-g07a-column-fixed-base"), ("b", "UZ", "VD17-g07b-column-roller-base") })
                yield return ($"edb save: C10 at new point 10 (50000,0) with base restraint {restraint} on VD02 is ETABS's G07{which} (2026-12-14)", () =>
                {
                    var target = WithColumn(EdbSave.Open(vd02), "10", 50000, 0, "C10", "Story1", "Base", "COL400", restraint);
                    var output = Path.Combine(Path.GetTempPath(), vd + ".EDB");
                    var left = Differences(vd02, target, output);
                    Check(left.Count == 0, "differs: " + string.Join(" | ", left.Take(6)));
                    // The lines ETABS wrote for G07 are all in the written file's .e2k.
                    static string N(string l) => string.Join(" ", l.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
                    var ours = EdbModel.E2k(ProgramFile.Read(output)).Split('\n').Select(N).ToHashSet();
                    foreach (var l in File.ReadAllLines(Path.Combine(g07, $"G07{which}.e2k")).Select(N).Where(l => l.Contains("\"10\"") || l.Contains("\"C10\"")))
                        Check(ours.Contains(l), "not as G07" + which + ".e2k: " + l);
                    if (Environment.GetEnvironmentVariable("CPM_G07_KEEP") is { Length: > 0 } keep) File.Copy(output, Path.Combine(keep, vd + ".EDB"), overwrite: true);
                });
    }
}
