using CsiProMax.Model;
using CsiProMax.ProgramFiles;


/// <summary>Section designer sections drawn from any shapes a save of ETABS showed (SdShapes, EdbEdits.SdShapes.cs; Ahmed 2026-12-23).</summary>
static class EdbSdShapesTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    // E9 of 2026-12-14, as ETABS 23.2's own .e2k says it.
    const string E9 = """
        TYPE "FRAME" DESIGNTYPE "CONCRETE" DESIGNCHECK "DESIGN" NUMSHAPES 6 ANGLE 90
        SHAPE 1 MATERIAL "4000Psi" SHAPETYPE "CONCRETE RECTANGULAR" D 500 B 375 XC 0 YC 0
        SHAPE 2 MATERIAL "A992Fy50" SHAPETYPE "ARC" R 300 T 25 SA 120 ROTN 90 XC 320.35715 YC 150.2146
        SHAPE 3 MATERIAL "A992Fy50" SHAPETYPE "STEEL I/WIDE FLANGE" D 500 B 166.66667 TF 12.5 TW 6.25 XC 459.652 YC -331.77887
        SHAPE 4 SHAPETYPE "REF POINT" XC -438.9158 YC 145.15326
        SHAPE 5 SHAPETYPE "REF LINE" X1 -573.701 Y1 -6.9120603 X2 -343.875 Y2 -331.77887
        SHAPE 6 SHAPETYPE "REF CIRCLE" D 600 XC 459.652 YC 298.9466
        """;

    const string Mixed = """
        TYPE "FRAME" DESIGNTYPE "CONCRETE" DESIGNCHECK "CHECK" NUMSHAPES 5 ANGLE 90
        SHAPE 1 MATERIAL "4000Psi" SHAPETYPE "POLYGON" NUMCORNERPTS 5
        SHAPE 1 POLYCORNER 1 X -250 Y 250
        SHAPE 1 POLYCORNER 2 X 350 Y 250
        SHAPE 1 POLYCORNER 3 X 350 Y -250
        SHAPE 1 POLYCORNER 4 X 0 Y -400
        SHAPE 1 POLYCORNER 5 X -250 Y -250
        SHAPE 2 MATERIAL "A615Gr60" SHAPETYPE "REBAR" BARSIZE "#8" XC 200 YC 150
        SHAPE 3 MATERIAL "A992Fy50" SHAPETYPE "STEEL ANGLE" D 100 B 80 TF 10 TW 8 XC 0 YC 0
        SHAPE 4 MATERIAL "A992Fy50" SHAPETYPE "STEEL PIPE" D 200 T 10 XC 150 YC -100
        SHAPE 5 MATERIAL "A615Gr60" SHAPETYPE "RECT REBAR" D 400 B 300 XC 50 YC 0
        SHAPE 5 EDGE 1 EDGEBARSIZE "#8" EDGEBARNUMBER 1
        SHAPE 5 EDGE 2 EDGEBARSIZE "#8" EDGEBARNUMBER 3
        SHAPE 5 EDGE 3 EDGEBARSIZE "#8" EDGEBARNUMBER 1
        SHAPE 5 EDGE 4 EDGEBARSIZE "#8" EDGEBARNUMBER 3
        SHAPE 5 CORNER 1 CORNERBARSIZE "#8"
        SHAPE 5 CORNER 2 CORNERBARSIZE "#8"
        SHAPE 5 CORNER 3 CORNERBARSIZE "#8"
        SHAPE 5 CORNER 4 CORNERBARSIZE "#8"
        SHAPE 5 TIEBARSIZE "#4"
        """;

    const string Steel = """
        TYPE "FRAME" DESIGNTYPE "STEEL" NUMSHAPES 2 ANGLE 90
        SHAPE 1 MATERIAL "A992Fy50" SHAPETYPE "STEEL I/WIDE FLANGE" D 400 B 200 TF 16 TW 10 XC -150 YC 0
        SHAPE 2 MATERIAL "A992Fy50" SHAPETYPE "STEEL I/WIDE FLANGE" D 400 B 200 TF 16 TW 10 XC 150 YC 0
        """;

    static List<List<string>> Lines(string text) => [.. text.Split('\n').Select(l => System.Text.RegularExpressions.Regex.Matches(l, "\"[^\"]*\"|\\S+").Select(m => m.Value).ToList())];

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("edb section designer: the values of a mixed section are ETABS's own (E9)", () =>
        {
            var shapes = SdShapes.Read(Lines(E9).Skip(1).ToList(), 0.001, out var why) ?? throw new InvalidOperationException(why);
            double e = 199947.98 / 24855.578, g = e * 1.2 / 1.3;
            var v = SdShapes.Work(shapes, s => s.Material == "4000Psi" ? 1 : e, s => s.Material == "4000Psi" ? 1 : 344.7379 / 27.57903);
            // ETABS's own frame record of E9's FSec1. Its shear areas, by its own slices, are 0.5% and 3% from ours.
            foreach (var (what, ours, theirs, close) in new[]
            {
                ("area", v.Area, 375728.9129, 1e-6), ("x", v.X, 181.7693855, 1e-6), ("y", v.Y, 91.3633645, 1e-6), ("I33", v.I33, 3.159708278e10, 1e-6), ("I22", v.I22, 1.914904678e10, 1e-6),
                ("I23", v.I23, -2104671434, 2e-6), ("Z33", v.Z33, 127284208.3, 1e-6), ("Z22", v.Z22, 95237704.05, 1e-6), ("As2", v.As2, 254150.323, 0.031), ("As3", v.As3, 211666.5157, 0.006),
                ("J", SdShapes.Torsion(shapes, s => s.Material == "4000Psi" ? 1 : g), 4795507862, 3e-4),
            }) Check(Math.Abs(ours / theirs - 1) < close, $"{what}: {ours} for ETABS's {theirs}");
        });

        yield return ("edb section designer: torsion of touching rectangles and of a square as a polygon", () =>
        {
            string Square(string at, string x) => $"SHAPE {at} MATERIAL \"C\" SHAPETYPE \"CONCRETE RECTANGULAR\" D 300 B 300 XC {x} YC 0";
            var two = SdShapes.Read(Lines(Square("1", "-150") + "\n" + Square("2", "150")), 0.001, out _)!;
            Check(Math.Abs(SdShapes.Torsion(two, _ => 1) / EdbEdits.RectangleTorsion(300, 600) - 1) < 0.005, "two squares side by side are not one 300 x 600");
            var apart = SdShapes.Read(Lines(Square("1", "-200") + "\n" + Square("2", "200")), 0.001, out _)!;
            Check(Math.Abs(SdShapes.Torsion(apart, _ => 1) / (2 * EdbEdits.RectangleTorsion(300, 300)) - 1) < 0.005, "two squares apart are not twice one");
            // Steel on concrete counts once, in place of the concrete.
            var on = SdShapes.Read(Lines(Square("1", "0") + "\nSHAPE 2 MATERIAL \"S\" SHAPETYPE \"STEEL I/WIDE FLANGE\" D 200 B 100 TF 10 TW 10 XC 0 YC 0"), 0.001, out _)!;
            Check(Math.Abs(SdShapes.Work(on, s => s.Material == "S" ? 8 : 1).Area - (90000 + 7 * 3800)) < 1e-3, "the steel's area");
        });

        yield return ("edb section designer: a shape with no record seen is named, not written", () =>
        {
            foreach (var (line, says) in new[]
            {
                ("SHAPE 1 MATERIAL \"C\" SHAPETYPE \"CONC TEE\" D 600 B 500 TF 150 TW 200 XC 0 YC 0", "CONC TEE"), ("SHAPE 1 MATERIAL \"C\" SHAPETYPE \"CONCRETE RECTANGULAR\" D 600 B 300 XC 0 YC 0 ROT 30", "ROT"),
                ("SHAPE 1 MATERIAL \"C\" SHAPETYPE \"CONCRETE RECTANGULAR\" D 0 B 300 XC 0 YC 0", "sizes"), ("SHAPE 1 SHAPETYPE \"REF POINT\" XC 0 YC 0", "area"),
            })
                Check(SdShapes.Read(Lines(line), 0.001, out var why) is null && why.Contains(says), $"{line}: {why}");
        });

        const string small = "/tmp/models/etabs-small-00-base.EDB", e9 = "/mnt/project-files/pc-captures/tonight/results/E9/E9.EDB";
        if (File.Exists(e9))
            yield return ("edb section designer: E9's six shapes read as ETABS's own .e2k says them (needs the capture)", () => Same(EdbSave.Open(e9), "FSec1", E9));

        if (File.Exists(small))
            yield return ("edb section designer: sections of any shapes are written, said as not proven, and read back whole (needs the model)", () =>
            {
                var output = Path.Combine(Path.GetTempPath(), "cpm-sd-shapes.EDB");
                var model = EdbSave.Open(small);
                (string Name, string Material, string Text)[] drawn = [("SD-E9", "4000Psi", E9), ("SD-MIX", "4000Psi", Bars(model, Mixed)), ("SD-STEEL", "A992Fy50", Steel)];
                // A steel section to copy, where the file has none.
                if (model.FrameSections.All(f => f.Shape != "Steel I/Wide Flange"))
                {
                    model.FrameSections.Add(new FrameSection { Name = "SD-LIKE", Lines = [["MATERIAL", "\"A992Fy50\"", "SHAPE", "\"Steel I/Wide Flange\"", "D", "400", "B", "200", "TF", "16", "TW", "10"]] });
                    var with = output + ".like.EDB";
                    Check(EdbSave.Save(small, model, with).Written, "the steel section");
                    model = EdbSave.Open(with);
                }
                var source = File.Exists(output + ".like.EDB") ? output + ".like.EDB" : small;
                foreach (var (name, material, text) in drawn)
                {
                    model.FrameSections.Add(new FrameSection { Name = name, Lines = [["MATERIAL", $"\"{material}\"", "SHAPE", "\"SD Section\""]] });
                    SectionDesigner.Set(model, name, Lines(text));
                }
                var r = EdbSave.Save(source, model, output);
                Check(r.Written && r.Refused.Count == 0, "not written: " + string.Join(" | ", r.Refused));
                Check(EdbSave.NotProven(r.Edits).Count == 3, string.Join("; ", r.Edits));
                var back = EdbSave.Open(output);
                foreach (var (name, _, text) in drawn) Same(back, name, text);

                var sections = ProgramModel.ReadOnly(ProgramFile.Read(output)).Section(2).Field("FrameSections")!.Items!;
                double Of(string name, string field) => sections.Find(x => x.Field("Name")!.Text == name)!.Field(field)!.Double;
                Check(Math.Abs(Of("SD-E9", "I33") / 3.159708278e10 - 1) < 1e-5 && Math.Abs(Of("SD-E9", "PrincipalAngle") - 80.65843539) < 1e-3 && Math.Abs(Of("SD-E9", "S33_1") / 82315966.19 - 1) < 1e-5
                    && Math.Abs(Of("SD-E9", "S22_2") / 45587970.8 - 1) < 1e-5 && Math.Abs(Of("SD-E9", "T3") - 1180.7254) < 1e-2, "SD-E9 is not ETABS's FSec1");
                // Two I sections side by side: twice the area and I33, and I22 with the distance between them.
                Check(Math.Abs(Of("SD-STEEL", "Area") - 2 * (6400 + 3680)) < 1e-6 && Math.Abs(Of("SD-STEEL", "I22") / (2 * (16 * 8e6 / 6 + 368 * 1000 / 12.0) + 20160 * 22500) - 1) < 1e-9, "SD-STEEL");

                var again = EdbSave.Open(output);
                Check(EdbSave.Save(output, again, output + ".2.EDB").Edits.Count == 0, "written again with no change");
                foreach (var f in new[] { output, output + ".2.EDB", output + ".like.EDB" }) File.Delete(f);
            });
    }

    // The file's own bar names in place of the .e2k's.
    static string Bars(StructuralModel m, string text)
    {
        var names = m.Passthrough.Where(s => s.Heading == "REBAR DEFINITIONS").SelectMany(s => s.Lines).Select(l => CsiProMax.E2k.E2kText.Tokenize(l)[1].Trim('"')).ToList();
        return names.Contains("#8") ? text : text.Replace("#8", names.Contains("20") ? "20" : names[^1]).Replace("#4", names.Contains("10") ? "10" : names[0]);
    }

    static void Same(StructuralModel m, string name, string text)
    {
        var (got, want) = (SectionDesigner.Lines(m, name), Lines(text));
        Check(got.Count == want.Count, $"{name}: {got.Count} lines for {want.Count}");
        foreach (var (a, b) in got.Zip(want))
            Check(a.Count == b.Count && a.Zip(b).All(p => p.First == p.Second || double.TryParse(p.First, System.Globalization.CultureInfo.InvariantCulture, out var x) && double.TryParse(p.Second, System.Globalization.CultureInfo.InvariantCulture, out var y) && Math.Abs(x - y) < 1e-3),
                $"{name}: {string.Join(" ", a)} for {string.Join(" ", b)}");
    }
}
