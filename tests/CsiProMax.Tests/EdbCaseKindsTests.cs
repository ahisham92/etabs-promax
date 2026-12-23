using CsiProMax.E2k;
using CsiProMax.ProgramFiles;

/// <summary>More load cases in ETABS's own file (every-option rerun 2026-12-16: define_load_case min_modes, was,
/// loads[].accel=U2/U3, loads[].angle, geometric=P-Delta and Large Displacements): the writer's record against ETABS 23.2
/// Ultimate's own save of the same change through its API on VD02-spandrel (FINALSAVES FS02 a second Modal - Eigen case,
/// FS03 a spectrum on it, FS04 a spectrum at angle 30, FS06 P-Delta plus large displacements), and the reader's text of
/// those saves. The saves are on the project's share only, so these run where it is mounted.</summary>
static class EdbCaseKindsTests
{
    const string Saves = "/mnt/project-files/pc-captures/tonight/results/FINALSAVES";
    const string Base = "/mnt/project-files/pc-captures/tonight/verify/demcbl/VD02-spandrel.EDB";

    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static string Save(string n) => Path.Combine(Saves, n, n + ".EDB");

    static List<(string Path, string Text)> Fields(Value v, string path = "")
    {
        var list = new List<(string, string)>();
        if (v.Items is null) { list.Add((path, v.Kind is RecordLayouts.Kind.Double or RecordLayouts.Kind.Text or RecordLayouts.Kind.Raw ? Convert.ToHexString(v.Bytes) : v.Number.ToString())); return list; }
        list.Add((path + "#", v.Items.Count.ToString()));
        for (var i = 0; i < v.Items.Count; i++) list.AddRange(Fields(v.Items[i], path + "/" + (v.Items[i].Name ?? i.ToString())));
        return list;
    }

    /// <summary>The writer's last case, after <paramref name="edit"/> on <paramref name="from"/>, field by field against
    /// the program's last case in <paramref name="save"/>: only the GUID and what <paramref name="skip"/> names may differ.</summary>
    static void Same(string from, string save, Action<EdbEdits> edit, Func<string, bool>? skip = null)
    {
        var model = ProgramModel.Open(from);
        edit(new EdbEdits(model));
        var mine = model.Section(6).Items![3].Items![^1];
        var theirs = ProgramModel.Open(save).Section(6).Items![3].Items![^1];
        // The case kind (46.8) and field 61 as the writer's other new cases have them from the saves through the form (C01-C05:
        // the kind filled, 61 the template's), where the API's FS saves left both 0 until a run (as EdbCaseStartTests says).
        bool Kept((string Path, string Text) f) => f.Path is not ("/Guid" or "/61") && !f.Path.EndsWith("/CaseKind") && skip?.Invoke(f.Path) != true;
        var a = Fields(mine).Where(Kept).ToList();
        var b = Fields(theirs).Where(Kept).ToList();
        var differ = a.Zip(b).Where(p => p.First != p.Second).Select(p => $"{p.First.Path}: {p.First.Text} | {p.Second.Text}").ToList();
        Check(a.Count == b.Count && differ.Count == 0, $"{a.Count} and {b.Count} fields; " + string.Join("; ", differ.Take(8)));
    }

    public static IEnumerable<(string, Action)> All()
    {
        if (!File.Exists(Base) || !File.Exists(Save("FS06"))) yield break;
        yield return ("edb cases: a second Modal - Eigen case is written as ETABS 23.2 saved CPM-MOD (FS02)", () =>
        {
            Same(Base, Save("FS02"), e => e.AddModalEigenCase("CPM-MOD", 12, 1));
            // Other modes go into MaxModes and MinModes, and 0 modes are refused by name.
            var model = ProgramModel.Open(Base);
            new EdbEdits(model).AddModalEigenCase("CPM-MODM", 15, 3);
            var control = model.Section(6).Items![3].Items![^1].Items![29];
            Check(control.Field("MaxModes")!.Number == 15 && control.Field("MinModes")!.Number == 3, "modes not written");
            try { new EdbEdits(ProgramModel.Open(Base)).AddModalEigenCase("CPM-M0", 0, 0); throw new Exception("0 modes were not refused"); }
            catch (InvalidDataException) { }
        });
        yield return ("edb cases: a response spectrum case on the second modal case is written as ETABS 23.2 saved CPM-RSW1 (FS03 on FS02)", () =>
            Same(Save("FS02"), Save("FS03"), e => e.AddSpectrumCase("CPM-RSW1", [("U1", "UnifRS", 9.80665, 0.0)], 0, 0.05, "CPM-MOD")));
        yield return ("edb cases: a response spectrum load at an angle is written as ETABS 23.2 saved CPM-RSA at 30 (FS04)", () =>
            Same(Base, Save("FS04"), e => e.AddSpectrumCase("CPM-RSA", [("U1", "UnifRS", 9.80665, 30.0)], 0, 0.05, "Modal")));
        yield return ("edb cases: a nonlinear static case with P-Delta and large displacements is written as ETABS 23.2 saved CPM-NLG2 (FS06)", () =>
            // The joint monitored is the writer's highest (C01 of the run copy) where the API's case took joint 19.
            Same(Base, Save("FS06"), e => e.AddNonlinearStaticCase("CPM-NLG2", [("Dead", 1)], "P-Delta and Large Displacements", null), p => p.Contains("/Point")));
        yield return ("edb model: the text of FS03, FS04 and FS06 says the modal case, ANGLE 30 and NLGEOMTYPE LargeDispl as ETABS 23.2's own export", () =>
        {
            string Text(string n) => E2kWriter.Write(EdbSave.Open(Save(n)));
            Check(Text("FS03").Contains("LOADCASE  \"CPM-RSW1\"  TYPE  \"Response Spectrum\"  MODALCASE  \"CPM-MOD\"", StringComparison.Ordinal), "FS03's modal case");
            var fs04 = Text("FS04");
            Check(fs04.Split('\n').Any(l => l.Contains("\"CPM-RSA\"") && l.Contains("SF  9.80665") && l.Contains("ANGLE  30")), "FS04's angle: " + string.Join(" / ", fs04.Split('\n').Where(l => l.Contains("CPM-RSA"))));
            Check(!Text("FS03").Contains("ANGLE", StringComparison.Ordinal) || !Text("FS03").Split('\n').Any(l => l.Contains("\"CPM-RSW1\"") && l.Contains("ANGLE")), "an angle of 0 written");
            Check(Text("FS06").Contains("LOADCASE  \"CPM-NLG2\"  NLGEOMTYPE  \"LargeDispl\"", StringComparison.Ordinal), "FS06's large displacements");
        });
        yield return ("edb save: a modal case, a spectrum on it at an angle and a large-displacement case are written and read back (VD02)", () =>
        {
            var text = E2kWriter.Write(EdbSave.Open(Base));
            var lines = text.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
            var at = lines.FindLastIndex(l => l.TrimStart().StartsWith("LOADCASE ", StringComparison.Ordinal));
            lines.InsertRange(at + 1, [
                "  LOADCASE \"CPM-MODM\"  TYPE  \"Modal - Eigen\"  INITCOND  \"NONE\"  ",
                "  LOADCASE \"CPM-MODM\"  MAXMODES  12 MINMODES  3 EIGENSHIFTFREQ  0 EIGENCUTOFF  0 EIGENTOL  1E-09 ",
                "  LOADCASE \"CPM-RSU2\"  TYPE  \"Response Spectrum\"  MODALCASE  \"CPM-MODM\"  ",
                "  LOADCASE \"CPM-RSU2\"  ACCEL  \"U2\"  FUNC  \"UnifRS\"  SF  9.80665 ANGLE  30 ",
                "  LOADCASE \"CPM-RSU2\"  MODALDAMPTYPE  \"Constant\"  CONSTDAMP  0.05 ",
                "  LOADCASE \"CPM-NLG2\"  TYPE  \"Nonlinear Static\"  INITCOND  \"NONE\"  MODALCASE  \"Modal\"  MASSSOURCE  \"Previous\"  ",
                "  LOADCASE \"CPM-NLG2\"  LOADPAT  \"Dead\"  SF  1 ",
                "  LOADCASE \"CPM-NLG2\"  NLGEOMTYPE  \"LargeDispl\"  ",
            ]);
            var target = E2kReader.Read(string.Join("\r\n", lines));
            var output = Path.Combine(Path.GetTempPath(), "cpm-case-kinds-" + Guid.NewGuid().ToString("N")[..8] + ".EDB");
            try
            {
                var r = EdbSave.Save(Base, target, output);
                Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                var back = E2kWriter.Write(EdbSave.Open(output)).Split('\n').Select(l => string.Join(" ", l.Split(' ', StringSplitOptions.RemoveEmptyEntries))).ToArray();
                foreach (var want in new[] { "MAXMODES 12 MINMODES 3", "MODALCASE \"CPM-MODM\"", "ACCEL \"U2\" FUNC \"UnifRS\" SF 9.80665 ANGLE 30", "NLGEOMTYPE \"LargeDispl\"" })
                    Check(back.Any(l => l.Contains(want, StringComparison.Ordinal)), $"read back without {want}: " + string.Join(" / ", back.Where(l => l.Contains("CPM-"))));
            }
            finally { File.Delete(output); }
        });
    }
}
