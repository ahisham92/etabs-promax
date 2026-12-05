using CsiProMax.ProgramFiles;

/// <summary>
/// Writer cases the big test on Ahmed's real run copy needed (2026-12-05) and the sample series never had: a frame
/// section of a new shape, a wall that already has a pier label or a creep ratio. The torsion check runs everywhere;
/// the rest needs the run copy and ETABS 23.2's own saves (CPM_BIG_TEST = the big-test capture folder, with
/// models/run-copy.EDB and etabs-saves/run-copy/R03, R08, R09), which are not in the public repo.
/// </summary>
static class EdbEditsBigTestTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static bool Close(double a, double b, double digits = 1e-13) => Math.Abs(a - b) <= digits * Math.Max(Math.Abs(a), Math.Abs(b));

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edb edits: rectangle torsion constant as ETABS 23.2 works it out", () =>
        {
            // J / (short^3 long) of rectangles ETABS 23.2 wrote in Ahmed's run copy, by long over short side.
            foreach (var (r, ratio) in new[] { (1.0, 0.140885387474), (1.0555555555555556, 0.148494605778), (1.5, 0.196144216383), (1.7, 0.211321901670),
                (2.0, 0.229085232966), (2.5, 0.249794619211), (3.0, 0.263744170635), (4.5, 0.287065320626) })
                Check(Close(EdbEdits.RectangleTorsion(r, 1) / r, ratio, 1e-11), $"J of a 1 x {r} rectangle");
            Check(Close(EdbEdits.RectangleTorsion(0.9, 0.9), 0.09243490272196926), "C900x900");
            Check(Close(EdbEdits.RectangleTorsion(0.65, 0.35), 0.006166832771597795), "BT-SEC 0.65 x 0.35 (R03)");
            Check(EdbEdits.RectangleTorsion(0.35, 0.65) == EdbEdits.RectangleTorsion(0.65, 0.35), "either way round");
        });

        var folder = Environment.GetEnvironmentVariable("CPM_BIG_TEST");
        if (string.IsNullOrEmpty(folder)) yield break;
        string Save(string name) => Path.Combine(folder, "etabs-saves", "run-copy", name + ".EDB");
        ProgramModel Edited(Action<EdbEdits> edit)
        {
            var m = ProgramModel.Open(Path.Combine(folder, "models", "run-copy.EDB"));
            edit(new EdbEdits(m));
            return ProgramModel.Open(ProgramFile.Read(m.Write()));
        }
        static Value Section(ProgramModel m, string name) => m.Section(2).Field("FrameSections")!.Items!.Single(s => s.Field("Name")?.Text == name);
        static Value Wall(ProgramModel m, int index) => m.Section(4).Items![2].Items![index];

        yield return ("edb edits: a frame section of a new shape matches ETABS 23.2 (R03)", () =>
        {
            var ours = Section(Edited(e => e.AddFrameSection("BT-SEC", "B1000x1700-T", 0.65, 0.35)), "BT-SEC");
            var etabs = Section(ProgramModel.Open(Save("R03-section")), "BT-SEC");
            foreach (var field in new[] { "T3", "T2", "Area", "J", "I33", "I22", "As2", "As3", "S33_1", "S22_1", "Z33", "Z22", "R33", "R22", "IMajor", "IMinor" })
                Check(Close(ours.Field(field)!.Double, etabs.Field(field)!.Double), $"BT-SEC {field}: {ours.Field(field)!.Double} against {etabs.Field(field)!.Double}");
        });

        yield return ("edb edits: a new pier label on a wall that has one matches ETABS 23.2 (R08)", () =>
        {
            var ours = Wall(Edited(e => { e.AddPierLabel("BT-P"); e.SetAreaPier("240", "BT-P"); }), 239);
            Check(ours.Field("Pier")!.Number == Wall(ProgramModel.Open(Save("R08-pier-label")), 239).Field("Pier")!.Number, "wall 240's pier label");
        });

        yield return ("edb edits: a user creep ratio on a wall that has a ratio record matches ETABS 23.2 (R09)", () =>
        {
            var ours = Wall(Edited(e => e.SetWallCreepRebarRatio("240", 0.004)), 239).Field("RebarRatio")!.Items!;
            var etabs = Wall(ProgramModel.Open(Save("R09-creep-ratio")), 239).Field("RebarRatio")!.Items!;
            Check(ours[6].Number == 1 && etabs[6].Number == 1, "User Ratio");
            Check(ours[31].Items![0].Double == etabs[31].Items![0].Double, "the ratio");
        });
    }
}
