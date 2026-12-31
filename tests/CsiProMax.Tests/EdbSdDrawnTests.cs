using CsiProMax.Assistant.Etabs;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Section designer sections written with no save left to wait for (Ahmed 2026-12-23), against ETABS 23.2's own: Copy to SD
/// Section of a column with its bars to be designed (W10 of FINALSAVES2: BM300x500 to FSec1), and one concrete rectangle
/// drawn in the section designer (W11: FSec1, 600 x 600, to be checked).
/// </summary>
static class EdbSdDrawnTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    const string Folder = "/mnt/project-files/pc-captures/tonight/results/";

    // The fields of one section in its two lists, as text, the name left out.
    static List<string> Entry(ProgramModel m, string list, string name)
    {
        var lines = ProgramFileDiff.Dump(m, 2).ToList();
        var head = lines.First(l => l.StartsWith(list, StringComparison.Ordinal) && l.EndsWith("/Name: \"" + name + "\"", StringComparison.Ordinal) && l.Split('/').Length == 5);
        var prefix = list + head.Split('/')[2] + "/";
        return lines.Where(l => l.StartsWith(prefix, StringComparison.Ordinal)).Select(l => l[prefix.Length..].Replace("\"" + name + "\"", "\"N\"")).ToList();
    }

    // Two fields are the same when they are equal, or two numbers equal to the 15th digit (the torsion mesh's own rounding).
    static List<string> Off(List<string> saved, List<string> ours, params string[] skip) =>
        saved.Count != ours.Count ? [$"{saved.Count} against {ours.Count} lines", .. saved.Except(ours).Take(5), "ours", .. ours.Except(saved).Take(5)]
        : saved.Zip(ours).Where(p => p.First != p.Second && !skip.Any(s => p.First.Contains(s)) && !(p.First.Split(": ") is [var a, var x] && p.Second.Split(": ") is [var b, var y] && a == b
            && E2kText.TryNumber(x, out var u) && E2kText.TryNumber(y, out var v) && Math.Abs(u - v) <= 4e-15 * Math.Abs(u))).Select(p => p.First + " / " + p.Second).ToList();

    static void Same(string file, string what, Action<EdbEdits> make, params string[] skip)
    {
        var m = ProgramModel.ReadOnly(ProgramFile.Read(file));
        make(new EdbEdits(m));
        foreach (var list in new[] { "/SDSections/", "/FrameSections/" })
        {
            var off = Off(Entry(m, list, "FSec1"), Entry(m, list, "CPM-COPY"), [.. skip, "/57:", "Guid:"]);
            Check(off.Count == 0, $"{what} {list}: {off.Count} off: " + string.Join("; ", off.Take(12)));
        }
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("SD drawn: a copy of a column to be designed is W10's FSec1, field by field (needs the capture)", () =>
        {
            var file = Folder + "FINALSAVES2/W10/W10.EDB";
            if (File.Exists(file)) Same(file, "W10", e => e.CopyConcreteColumnToSdSection("CPM-COPY", "BM300x500"),
                "S_SDSectionObject@2/Properties/S_SDProperties@3/8:"); // the rectangle's product of inertia, 1.19e-7 of rounding where ours is 0
        });
        yield return ("SD drawn: one concrete rectangle is W11's FSec1, field by field (needs the capture)", () =>
        {
            var file = Folder + "FINALSAVES2/W11/W11.EDB";
            if (File.Exists(file)) Same(file, "W11", e => e.AddSdConcreteRectangle("CPM-COPY", "BM300x500", "4000Psi", 600, 600, false, 0.001));
        });
        yield return ("SD drawn: the bars' lines are read as ETABS's own .e2k writes them (SWEEP, SD2; needs the captures)", () =>
        {
            foreach (var (edb, e2k) in new[] { ("SWEEP/SWEEP.EDB", "SWEEP/SWEEP.e2k"), ("SD2/SD2-colbars.EDB", "SD2/SD2-colbars.e2k") })
            {
                if (!File.Exists(Folder + edb)) continue;
                var (ours, theirs) = (EdbSave.Open(Folder + edb), E2kReader.Read(File.ReadAllText(Folder + e2k)));
                foreach (var f in theirs.FrameSections.Where(f => f.Shape == "SD Section"))
                {
                    static string Say(StructuralModel m, string n) => string.Join("\n", SectionDesigner.Lines(m, n).Select(l => string.Join(" ", l)));
                    Check(Say(ours, f.Name) == Say(theirs, f.Name) && Say(theirs, f.Name).Length > 0, $"{edb} {f.Name}:\n{Say(ours, f.Name)}\nagainst\n{Say(theirs, f.Name)}");
                }
            }
        });
        yield return ("SD drawn: the Engine's Copy to SD Section of BM300x500 and a drawn rectangle are saved and read back, none said as not proven (needs the capture)", () =>
        {
            var file = Folder + "FINALSAVES2/W10/W10.EDB";
            if (!File.Exists(file)) return;
            var output = Path.Combine(Path.GetTempPath(), "cpm-sd-drawn.EDB");
            var m = EdbSave.Open(file);
            var copy = FrameTableShapes.ToSd(m, "BM300x500", false);
            string Say(string n) => string.Join("\n", SectionDesigner.Lines(m, n).Select(l => string.Join(" ", l)));
            Check(copy.Name == "FSec2" && Say("FSec2") == Say("FSec1"), "the Engine's copy has ETABS's lines:\n" + Say("FSec2") + "\nagainst\n" + Say("FSec1"));
            foreach (var (name, check, b) in new[] { ("CPM-SD1", "CHECK", 600), ("CPM-SD2", "DESIGN", 400) })
            {
                m.FrameSections.Add(new FrameSection { Name = name, Lines = [["MATERIAL", "\"4000Psi\"", "SHAPE", "\"SD Section\""]] });
                SectionDesigner.Set(m, name, [E2kText.Tokenize($"TYPE \"FRAME\" DESIGNTYPE \"CONCRETE\" DESIGNCHECK \"{check}\" NUMSHAPES 1 ANGLE 90"),
                    E2kText.Tokenize($"SHAPE 1 MATERIAL \"4000Psi\" SHAPETYPE \"CONCRETE RECTANGULAR\" D 600 B {b} XC 0 YC 0")]);
            }
            var r = EdbSave.Save(file, m, output);
            Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
            Check(EdbSave.NotProven(r.Edits).Count == 0, "not proven: " + string.Join("; ", EdbSave.NotProven(r.Edits)));
            var back = EdbSave.Open(output);
            foreach (var n in new[] { "FSec2", "CPM-SD1", "CPM-SD2" })
                Check(string.Join("\n", SectionDesigner.Lines(back, n).Select(l => string.Join(" ", l))) == Say(n), n + " read back");
            File.Delete(output);
        });

        // ETABS's Polygon form has no turn: a turned polygon is its corners turned. Its LineBar form has a Rotation, which moves the two
        // ends: its tables and its file hold X1, Y1, X2, Y2 alone (pictures of ETABS 23.2; Ahmed 2026-12-31: nothing left open in 0.5.0).
        yield return ("edb section designer: a line of bars on a slope and a polygon with its corners turned keep their places (needs the capture)", () =>
        {
            var file = Folder + "FINALSAVES2/W10/W10.EDB";
            if (!File.Exists(file)) return;
            var output = Path.Combine(Path.GetTempPath(), "cpm-sd-slope.EDB");
            var m = EdbSave.Open(file);
            string[] shapes =
            [
                "SHAPE 1 MATERIAL \"4000Psi\" SHAPETYPE \"POLYGON\" NUMCORNERPTS 4", "SHAPE 1 POLYCORNER 1 X -100 Y -373.20508", "SHAPE 1 POLYCORNER 2 X 373.20508 Y -100",
                "SHAPE 1 POLYCORNER 3 X 100 Y 373.20508", "SHAPE 1 POLYCORNER 4 X -373.20508 Y 100",
                "SHAPE 2 MATERIAL \"A615Gr60\" SHAPETYPE \"LINE REBAR\" BARSIZE \"20\" SPACING 150 ENDBAR \"YES\" X1 -50 Y1 -300 X2 300 Y2 -100",
                "SHAPE 3 MATERIAL \"A615Gr60\" SHAPETYPE \"LINE REBAR\" BARSIZE \"20\" SPACING 150 ENDBAR \"NO\" X1 100 Y1 300 X2 -300 Y2 50",
                "SHAPE 4 MATERIAL \"A615Gr60\" SHAPETYPE \"LINE REBAR\" BARSIZE \"20\" SPACING 100 ENDBAR \"YES\" X1 -200 Y1 100 X2 150 Y2 -200",
            ];
            m.FrameSections.Add(new FrameSection { Name = "CPM-SLOPE", Lines = [["MATERIAL", "\"4000Psi\"", "SHAPE", "\"SD Section\""]] });
            SectionDesigner.Set(m, "CPM-SLOPE", [E2kText.Tokenize("TYPE \"FRAME\" DESIGNTYPE \"CONCRETE\" DESIGNCHECK \"CHECK\" NUMSHAPES 4 ANGLE 90"), .. shapes.Select(E2kText.Tokenize)]);
            string Say(StructuralModel of) => string.Join("\n", SectionDesigner.Lines(of, "CPM-SLOPE").Select(l => string.Join(" ", l)));
            var asked = Say(m);
            var r = EdbSave.Save(file, m, output);
            Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
            Check(EdbSave.NotProven(r.Edits).Count == 0, "not proven: " + string.Join("; ", EdbSave.NotProven(r.Edits)));
            Check(Say(EdbSave.Open(output)) == asked, "read back:\n" + Say(EdbSave.Open(output)) + "\nasked:\n" + asked);
            File.Delete(output);
        });
    }
}
