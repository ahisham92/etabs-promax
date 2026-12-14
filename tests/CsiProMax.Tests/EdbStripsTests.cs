using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>Design strips as ETABS 23.2 saved them in tonight's chain (2026-12-14): E2 made strips CPM-ST2..ST5 on
/// Story2 of 00-base, CPM-ST2 a Middle Strip, CPM-ST3 Design No (with Ignore PT Yes, which its line does not keep),
/// CPM-ST4 layer B with LLRF 0.71; E4 took off CPM-ST3, third of five. The every-option test refused design_type=Middle,
/// design=No and delete of a strip before others (CHECKLIST of 2026-12-14). The Engine's own lines need no file; the
/// .EDB cases need 00-base and tonight's E2/E4 text exports.</summary>
static class EdbStripsTests
{
    const string Tonight = "/mnt/project-files/pc-captures/tonight";

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("strips: a strip not designed has no IGNOREPT word, as ETABS 23.2 wrote CPM-ST3 (E2)", () =>
        {
            var m = Model();
            SlabDefs.SetStrip(m, "CPM-ST3", "Story2", "A", [[0, 7000], [12000, 7000]], 900, 900, "Column", false, true, "", 1);
            var line = OverwriteLines(m).Single();
            Check(line == "SLABSTRIPDESIGNOVERWRITES \"CPM-ST3\" \"Story2\" LAYER \"A\" DESIGNTYPE \"Column\" RLLF 1 DESIGN \"No\" COVERTYPE \"Preferences\"", line);
            var s = SlabDefs.Strips(m).Single();
            Check(!s.Design && !s.IgnorePT, $"design {s.Design}, ignore PT {s.IgnorePT}");
        });

        // S1 (2026-12-14): ETABS 23.2's own lines for CPM-SA (No Design) and CPM-SB (Column, Design Yes, Ignore PT Yes).
        const string S1Sa = "SLABSTRIPDESIGNOVERWRITES \"CPM-SA\" \"Story2\" LAYER \"A\" RLLF 1 DESIGN \"No\" REBARMAT \"A615Gr60\" COVERTYPE \"Preferences\"";
        const string S1Sb = "SLABSTRIPDESIGNOVERWRITES \"CPM-SB\" \"Story2\" LAYER \"A\" DESIGNTYPE \"Column\" RLLF 1 DESIGN \"Yes\" IGNOREPT \"Yes\" REBARMAT \"A615Gr60\" COVERTYPE \"Preferences\"";

        yield return ("strips: No Design and Ignore PT Yes written as ETABS 23.2 wrote CPM-SA and CPM-SB (S1), and read back", () =>
        {
            var m = Model();
            m.Materials.Add(new Material { Name = "A615Gr60" });
            SlabDefs.SetStrip(m, "CPM-SA", "Story2", "A", [[0, 0], [12000, 0]], 1000, 1000, "No Design", true, true, "A615Gr60", 1);
            SlabDefs.SetStrip(m, "CPM-SB", "Story2", "A", [[0, 6000], [12000, 6000]], 1000, 1000, "Column", true, true, "A615Gr60", 1);
            var lines = OverwriteLines(m);
            Check(lines.SequenceEqual([S1Sa, S1Sb]), string.Join(" | ", lines));
            var (sa, sb) = (SlabDefs.Strips(m)[0], SlabDefs.Strips(m)[1]);
            Check(sa.DesignType == "No Design" && !sa.Design && !sa.IgnorePT, $"CPM-SA {sa.DesignType} {sa.Design} {sa.IgnorePT}");
            Check(sb.DesignType == "Column" && sb.Design && sb.IgnorePT, $"CPM-SB {sb.DesignType} {sb.Design} {sb.IgnorePT}");
        });

        yield return ("strips: a strip defined again keeps its place, its lines and its overwrites line", () =>
        {
            var m = Model();
            SlabDefs.SetStrip(m, "CPM-ST2", "Story2", "A", [[0, 5000], [12000, 5000]], 900, 900);
            SlabDefs.SetStrip(m, "CPM-ST3", "Story2", "A", [[0, 7000], [12000, 7000]], 900, 900);
            SlabDefs.SetStrip(m, "CPM-ST2", "Story2", "A", [[0, 5000], [12000, 5000]], 900, 900, "Middle");
            Check(string.Join(",", SlabDefs.Strips(m).Select(x => x.Name)) == "CPM-ST2,CPM-ST3", string.Join(",", SlabDefs.Strips(m).Select(x => x.Name)));
            var ow = OverwriteLines(m);
            Check(ow[0].Contains("\"CPM-ST2\"") && ow[0].Contains("DESIGNTYPE \"Middle\"") && ow[1].Contains("\"CPM-ST3\""), string.Join(" | ", ow));
            var geometry = m.Passthrough.Single(x => x.Heading == "STRIP GEOMETRY").Lines.Select(l => E2kText.Tokenize(l)[1]).ToList();
            Check(string.Join(",", geometry) == "\"CPM-ST2\",\"CPM-ST2\",\"CPM-ST3\",\"CPM-ST3\"", string.Join(",", geometry));
        });

        var base0 = Path.Combine(Tonight, "bases", "00-base.EDB");
        foreach (var t in S1(base0)) yield return t;
        var e2 = Path.Combine(Tonight, "results", "E2", "E2.e2k");
        var e4 = Path.Combine(Tonight, "results", "E4", "E4.e2k");
        if (!File.Exists(base0) || !File.Exists(e2) || !File.Exists(e4)) yield break;

        // CPM-ST2..ST5 of E2 on lone joints of Story2 (Z 6000 mm), with E2's overwrites.
        (ProgramModel Model, List<string> Joints) Made()
        {
            var model = ProgramModel.Open(base0);
            var e = new EdbEdits(model);
            var joints = new List<string>();
            foreach (var y in new[] { 5000.0, 7000, 9000, 11000 })
            {
                var a = e.AddJoint(0, y, 6000); var b = e.AddJoint(12000, y, 6000);
                joints.Add(a); joints.Add(b);
                e.AddStrip("CPM-ST" + (joints.Count / 2 + 1), a, b, 900, 900);
            }
            e.SetStripOverwrites("CPM-ST2", false, 1, "A615Gr60", "Middle", true);
            e.SetStripOverwrites("CPM-ST3", false, 1, "A615Gr60", "Column", false);
            e.SetStripOverwrites("CPM-ST4", true, 0.71, "A615Gr60", "Column", true);
            return (model, joints);
        }

        yield return ("edb edits: strip overwrites Middle, Design No and layer B read back as ETABS 23.2 wrote them (E2)", () =>
        {
            var (model, _) = Made();
            var ours = ReadBack(model, out _);
            var etabs = OverwriteLines(File.ReadAllLines(e2)).Where(l => l.Contains("\"CPM-ST") && !l.Contains("\"CPM-STRIP\"")).ToList();
            Check(ours.SequenceEqual(etabs), "ours: " + string.Join(" | ", ours) + " / ETABS: " + string.Join(" | ", etabs));
        });

        yield return ("edb edits: a strip before others taken off, the later strips renumbered in their joints (E4)", () =>
        {
            var (model, joints) = Made();
            new EdbEdits(model).RemoveStrip("CPM-ST3");
            var ours = ReadBack(model, out var back);
            var etabs = OverwriteLines(File.ReadAllLines(e4)).Where(l => l.Contains("\"CPM-ST") && !l.Contains("\"CPM-STRIP\"")).ToList();
            Check(ours.SequenceEqual(etabs), "ours: " + string.Join(" | ", ours) + " / ETABS: " + string.Join(" | ", etabs));
            var list = back.Section(4).Items![0].Items!;
            string Links(string name)
            {
                var j = list.Single(x => x.Items![0].Text == name).Items!;
                var last = j[51].Items![44].Items!;
                return $"{j[14].Number}:{(last[276].Items is { } t ? string.Join(",", t.Select(v => v.Number)) : "none")}/{(last[277].Items is { } n ? string.Join(",", n.Select(v => v.Number)) : "none")}";
            }
            // E4: CPM-SA3/SB3 keep standing with nothing; CPM-SA4 43/4 -> 43/3, CPM-SA5 43/5 -> 43/4 (here ST4 and ST5 are 2 and 3).
            var got = string.Join(" ", joints.Select(Links));
            Check(got == "1:43/1 1:43/1 0:none/none 0:none/none 1:43/2 1:43/2 1:43/3 1:43/3", got);
        });
    }

    /// <summary>S1's two strips made by the writer on 00-base (CPM-SA No Design, CPM-SB Ignore PT Yes) read back as
    /// ETABS 23.2's own S1 text export, and S1's .EDB itself read as the same lines.</summary>
    static IEnumerable<(string, Action)> S1(string base0)
    {
        var s1 = Path.Combine(Tonight, "results", "S1", "S1-strips-nodesign-ignorept");
        if (!File.Exists(base0) || !File.Exists(s1 + ".EDB") || !File.Exists(s1 + ".e2k")) yield break;
        List<string> Etabs() => OverwriteLines(File.ReadAllLines(s1 + ".e2k")).Where(l => l.Contains("\"CPM-S")).ToList();

        yield return ("edb edits: strip No Design and Ignore PT Yes read back as ETABS 23.2 wrote them (S1)", () =>
        {
            var model = ProgramModel.Open(base0);
            var e = new EdbEdits(model);
            foreach (var (name, y) in new[] { ("CPM-SA", 5000.0), ("CPM-SB", 7000.0) })
                e.AddStrip(name, e.AddJoint(0, y, 6000), e.AddJoint(12000, y, 6000), 1000, 1000);
            e.SetStripOverwrites("CPM-SA", false, 1, "A615Gr60", "No Design", false);
            e.SetStripOverwrites("CPM-SB", false, 1, "A615Gr60", "Column", true, true);
            var ours = ReadBack(model, out _);
            Check(ours.SequenceEqual(Etabs()), "ours: " + string.Join(" | ", ours) + " / ETABS: " + string.Join(" | ", Etabs()));
        });

        yield return ("edb reader: S1's strips No Design and Ignore PT Yes give ETABS 23.2's own lines", () =>
        {
            var ours = OverwriteLines(EdbModel.E2k(ProgramFile.Read(s1 + ".EDB")).Split('\n')).Where(l => l.Contains("\"CPM-S")).ToList();
            Check(ours.SequenceEqual(Etabs()), "ours: " + string.Join(" | ", ours) + " / ETABS: " + string.Join(" | ", Etabs()));
        });
    }

    static List<string> ReadBack(ProgramModel model, out ProgramModel back)
    {
        var output = Path.Combine(Path.GetTempPath(), "cpm-strips-" + Guid.NewGuid().ToString("N") + ".EDB");
        model.Write(output);
        try
        {
            back = ProgramModel.Open(output);
            return OverwriteLines(EdbModel.E2k(ProgramFile.Read(output)).Split('\n'));
        }
        finally { File.Delete(output); }
    }

    static StructuralModel Model()
    {
        var m = new StructuralModel();
        m.Stories.Add(new Story { Name = "Base", Elevation = 0 });
        m.Stories.Add(new Story { Name = "Story2", Height = 3000 });
        return m;
    }

    static List<string> OverwriteLines(StructuralModel m) =>
        OverwriteLines(m.Passthrough.Where(s => s.Heading.StartsWith("CONCRETE SLAB DESIGN OVERWRITES - STRIP", StringComparison.Ordinal)).SelectMany(s => s.Lines));

    static List<string> OverwriteLines(IEnumerable<string> lines) =>
        lines.Select(l => string.Join(" ", E2kText.Tokenize(l))).Where(l => l.StartsWith("SLABSTRIPDESIGNOVERWRITES ", StringComparison.Ordinal)).ToList();

    static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
}
