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
        foreach (var test in Copies()) yield return test;

        yield return ("edb section designer: the values of a mixed section are ETABS's own (E9)", () =>
        {
            var shapes = SdShapes.Read(Lines(E9).Skip(1).ToList(), out var why) ?? throw new InvalidOperationException(why);
            double e = 199947.98 / 24855.578, g = e * 1.2 / 1.3;
            var v = SdShapes.Work(shapes, s => s.Material == "4000Psi" ? 1 : e, s => s.Material == "4000Psi" ? 1 : 344.7379 / 27.57903);
            // ETABS's own frame record of E9's FSec1.
            foreach (var (what, ours, theirs, close) in new[]
            {
                ("area", v.Area, 375728.9129, 1e-6), ("x", v.X, 181.7693855, 1e-6), ("y", v.Y, 91.3633645, 1e-6), ("I33", v.I33, 3.159708278e10, 1e-6), ("I22", v.I22, 1.914904678e10, 1e-6),
                ("I23", v.I23, -2104671434, 2e-6), ("Z33", v.Z33, 127284208.3, 1e-6), ("Z22", v.Z22, 95237704.05, 1e-6), ("As2", v.As2, 254150.323, 1e-6), ("As3", v.As3, 211666.5157, 1e-6),
                ("J", SdShapes.Torsion(shapes, s => s.Material == "4000Psi" ? 1 : g), 4795507862, 1e-8),
            }) Check(Math.Abs(ours / theirs - 1) < close, $"{what}: {ours} for ETABS's {theirs}");
        });

        yield return ("edb section designer: a polygon with bars along one side only, as ETABS 23.2 has it (F15)", () =>
        {
            var lines = Lines("""
                SHAPE 1 MATERIAL "4000Psi" REBARMATERIAL "A615Gr60" SHAPETYPE "POLYGON" NUMCORNERPTS 4
                SHAPE 1 POLYCORNER 1 X -300 Y -200
                SHAPE 1 POLYCORNER 2 X 300 Y -200
                SHAPE 1 POLYCORNER 3 X 200 Y 250
                SHAPE 1 POLYCORNER 4 X -300 Y 200
                SHAPE 1 EDGE 1 EDGEBARSIZE "20" EDGEBARSPACING 120 EDGEBARCOVER 40
                SHAPE 1 EDGE 2 EDGEBARNUMBER 0 EDGEBARCOVER 0
                SHAPE 1 EDGE 3 EDGEBARNUMBER 0 EDGEBARCOVER 0
                SHAPE 1 EDGE 4 EDGEBARNUMBER 0 EDGEBARCOVER 0
                SHAPE 1 CORNER 1 CORNERBARAREA 0
                SHAPE 1 CORNER 2 CORNERBARAREA 0
                SHAPE 1 CORNER 3 CORNERBARAREA 0
                SHAPE 1 CORNER 4 CORNERBARAREA 0
                SHAPE 1 TIEBARAREA 0
                """.Trim());
            var shapes = SdShapes.Read(lines, out var why) ?? throw new InvalidOperationException(why);
            Check(string.Join(",", shapes[0].Bars) == "20,,," && shapes[0].Corners.All(c => c.Length == 0) && string.Join(",", shapes[0].Spacings) == "120,0,0,0", string.Join(",", shapes[0].Bars) + " " + string.Join(",", shapes[0].Spacings));
            var v = SdShapes.Work(shapes, _ => 1);
            foreach (var (what, ours, theirs) in new[] { ("area", v.Area, 235000), ("As2", v.As2, 189183.80466), ("As3", v.As3, 193183.67304), ("I22", v.I22, 6011761229.31), ("I33", v.I33, 3553915484.63) })
                Check(Math.Abs(ours / theirs - 1) < 1e-6, $"{what}: {ours} for ETABS's {theirs}"); // ETABS itself
            // With no bars on any side it is named, not written.
            lines[5] = lines[6].Select((w, k) => k == 3 ? "1" : w).ToList();
            Check(SdShapes.Read(lines, out _) is null, "a polygon with a bar material and no bars was taken");
        });

        yield return ("edb section designer: torsion of touching rectangles and of a square as a polygon", () =>
        {
            string Square(string at, string x) => $"SHAPE {at} MATERIAL \"C\" SHAPETYPE \"CONCRETE RECTANGULAR\" D 300 B 300 XC {x} YC 0";
            var two = SdShapes.Read(Lines(Square("1", "-150") + "\n" + Square("2", "150")), out _)!;
            Check(Math.Abs(SdShapes.Torsion(two, _ => 1) / EdbEdits.RectangleTorsion(300, 600) - 1) < 0.005, "two squares side by side are not one 300 x 600");
            var apart = SdShapes.Read(Lines(Square("1", "-200") + "\n" + Square("2", "200")), out _)!;
            Check(Math.Abs(SdShapes.Torsion(apart, _ => 1) / (2 * EdbEdits.RectangleTorsion(300, 300)) - 1) < 0.005, "two squares apart are not twice one");
            // Steel on concrete counts once, in place of the concrete.
            var on = SdShapes.Read(Lines(Square("1", "0") + "\nSHAPE 2 MATERIAL \"S\" SHAPETYPE \"STEEL I/WIDE FLANGE\" D 200 B 100 TF 10 TW 10 XC 0 YC 0"), out _)!;
            Check(Math.Abs(SdShapes.Work(on, s => s.Material == "S" ? 8 : 1).Area - (90000 + 7 * 3800)) < 1e-3, "the steel's area");
        });

        yield return ("edb section designer: a shape with no record seen is named, not written", () =>
        {
            foreach (var (line, says) in new[]
            {
                ("SHAPE 1 MATERIAL \"C\" REBARMATERIAL \"R\" SHAPETYPE \"CONC TEE\" D 600 B 500 TF 150 TW 200 XC 0 YC 0\nSHAPE 1 EDGE 1 EDGEBARSIZE \"20\" EDGEBARSPACING 100 EDGEBARCOVER 40\nSHAPE 1 TIEBARSIZE \"10\"", "ETABS drops them"), ("SHAPE 1 MATERIAL \"C\" SHAPETYPE \"CONC TEE\" D 100 B 500 TF 150 TW 200 XC 0 YC 0", "sizes"),
                ("SHAPE 1 MATERIAL \"C\" SHAPETYPE \"CALTRANS\" D 600", "CALTRANS"), ("SHAPE 1 MATERIAL \"C\" SHAPETYPE \"CONCRETE CIRCLE\" D 600 XC 0 YC 0 SKEW 3", "SKEW"),
                ("SHAPE 1 MATERIAL \"C\" SHAPETYPE \"CONCRETE RECTANGULAR\" D 0 B 300 XC 0 YC 0", "sizes"), ("SHAPE 1 SHAPETYPE \"REF POINT\" XC 0 YC 0", "area"),
            })
                Check(SdShapes.Read(Lines(line), out var why) is null && why.Contains(says), $"{line}: {why}");
        });

        yield return ("edb section designer: every shape's area, inertias, plastic moduli and torsion are ETABS's own (SDALL)", () =>
        {
            // ETABS 23.2's own section properties of SDALL's sections, 2026-12-23: area, I33, I22, Z33, Z22, J.
            foreach (var (line, theirs) in new (string, double[])[]
            {
                ("\"CONCRETE RECTANGULAR\" D 600 B 300 XC 0 YC 0 ROT 30", [180000, 4.3875e+09, 2.3625e+09, 24032205, 16875000, 3.70869833e+09]),
                ("\"CONCRETE CIRCLE\" D 500 XC 0 YC 0", [195090.322, 3.02876229e+09, 3.02876229e+09, 20633180, 20633180, 6.05710169e+09]),
                ("\"CONC TEE\" D 600 B 500 TF 150 TW 200 XC 0 YC 0", [165000, 5.34119318e+09, 1.8625e+09, 25593750, 13875000, 1.76652927e+09]),
                ("\"CONC L\" D 600 B 500 TF 150 TW 200 XC 0 YC 0", [165000, 5.34119318e+09, 2.78295455e+09, 25593750, 16406250, 1.34881771e+09]),
                ("\"CONC L\" D 600 B 600 TF 200 TW 200 XC 0 YC 0", [200000, 5.78666667e+09, 5.78666667e+09, 27333333.3, 27333333.3, 2.45824595e+09]),
                ("\"CONC L\" D 600 B 500 TF 200 TW 200 XC 0 YC 0", [180000, 5.4e+09, 3.35e+09, 25800000, 19500000, 2.18904391e+09]),
                ("\"CONC L\" D 800 B 500 TF 150 TW 200 XC 0 YC 0", [205000, 1.23274645e+10, 3.06595528e+09, 44093750, 18617187.5, 2.21674854e+09]),
                ("\"CONC L\" D 500 B 600 TF 150 TW 200 XC 0 YC 0", [160000, 3.34427083e+09, 4.50833333e+09, 18833333.3, 21200000, 1.5278124e+09]),
                ("\"CONC L\" D 600 B 500 TF 150 TW 100 XC 0 YC 0", [120000, 3.43125e+09, 2.725e+09, 15300000, 15000000, 626514904.5]),
                ("\"CONC L\" D 1000 B 1000 TF 250 TW 250 XC 0 YC 0", [437500, 3.68768601e+10, 3.68768601e+10, 100585938, 100585938, 8.61374e+09]),
                ("\"CONC BOX\" D 800 B 600 TF 150 TW 200 XC 0 YC 0", [380000, 2.35166667e+10, 1.40666667e+10, 83500000, 67000000, 2.89824167e+10]),
                ("\"CONC PIPE\" D 600 T 150 XC 0 YC 0", [210697.048, 5.88791395e+09, 5.88785831e+09, 31197367.6, 31197194.1, 1.17736225e+10]),
                ("\"CONC CROSS\" D 700 B 600 TW 200 TF 150 XC 0 YC 0", [200000, 5.82916667e+09, 3.06666667e+09, 26750000, 19000000, 2.42056681e+09]),
                ("\"WALL STRAIGHT\" B 1500 T 200 XC 0 YC 0", [300000, 5.625e+10, 1e+09, 112500000, 15000000, 3.66874482e+09]),
                ("\"SECTOR\" R 300 SA 120 ROTN 90 XC 0 YC 0", [93679.366, 414085748, 1.22880209e+09, 5171959.4, 8918862.83, 1.15432369e+09]),
                ("\"STEEL I/WIDE FLANGE\" D 500 B 200 TF 16 TW 10 XC 0 YC 0", [11080, 460365493, 21372333.3, 2096360, 331700, 692307.723]),
                ("\"STEEL CHANNEL\" D 300 B 100 TF 16 TW 10 XC 0 YC 0", [5880, 80633760, 5642469.39, 633960, 144588, 342485.629]),
                ("\"STEEL TEE\" D 250 B 200 TF 16 TW 10 XC 0 YC 0", [5540, 31864820.2, 10686166.7, 298455.5, 165850, 344410.768]),
                ("\"STEEL ANGLE\" D 150 B 100 TF 12 TW 12 XC 0 YC 0", [2856, 6556337.55, 2366937.55, 117132, 56341.44, 134663.16]),
                ("\"STEEL TUBE\" D 300 B 200 TF 12 TW 10 XC 0 YC 0", [10320, 134631360, 65864000, 1072080, 764400, 137448652]),
                ("\"STEEL PIPE\" D 300 T 10 XC 0 YC 0", [9110.6187, 95889261.8, 95889261.8, 833281.442, 833238.997, 189036736]),
                ("\"PLATE\" B 300 T 20 XC 0 YC 0", [6000, 200000, 45000000, 30000, 450000, 767298.967]),
                ("\"STEEL ROD\" D 50 XC 0 YC 0", [1963.49541, 306796.158, 306796.158, 20633.18, 20633.18, 605710.169]),
            })
            {
                var shapes = SdShapes.Read(Lines("SHAPE 1 MATERIAL \"C\" SHAPETYPE " + line), out var why) ?? throw new InvalidOperationException(line + ": " + why);
                var v = SdShapes.Work(shapes, _ => 1);
                double[] ours = [v.Area, v.I33, v.I22, v.Z33, v.Z22, SdShapes.Torsion(shapes, _ => 1)];
                for (var i = 0; i < 6; i++) Check(Math.Abs(ours[i] / theirs[i] - 1) < (i == 5 ? 5.1e-3 : 1e-4), $"{line}: value {i} is {ours[i]} for ETABS's {theirs[i]}");
            }
            // S24: an I in a rectangle, each counted by its E.
            var mixed = SdShapes.Work(SdShapes.Read(Lines("SHAPE 1 MATERIAL \"C\" SHAPETYPE \"CONCRETE RECTANGULAR\" D 600 B 600 XC 0 YC 0\nSHAPE 2 MATERIAL \"S\" SHAPETYPE \"STEEL I/WIDE FLANGE\" D 300 B 200 TF 16 TW 10 XC 0 YC 0"), out _)!, s => s.Material == "S" ? 199947.98 / 24855.578 : 1);
            Check(Math.Abs(mixed.I33 / 1.18230345e10 - 1) < 1e-6 && Math.Abs(mixed.I22 / 1.09504377e10 - 1) < 1e-6, $"S24: {mixed.I33}, {mixed.I22}");
        });

        yield return ("edb section designer: every shape's shear areas are ETABS's own, upright, turned and several together (SDALL, SDBAR)", () =>
        {
            // ETABS 23.2's own As2 and As3, 2026-12-23. The tee turned and the pipe are 2e-8 off, by the rounding of ETABS's own outline (its area is too);
            // the steel pipe 6e-5.
            foreach (var (line, as2, as3) in new (string, double, double)[]
            {
                ("\"CONCRETE RECTANGULAR\" D 400 B 400 XC 100 YC 50", 133333.9930199305, 133333.9930199305),
                ("\"CONCRETE RECTANGULAR\" D 600 B 300 XC 0 YC 0 ROT 30", 154948.07089110036, 129629.56570924105),
                ("\"CONCRETE CIRCLE\" D 500 XC 0 YC 0", 176120.63708769792, 176120.6370876979),
                ("\"CONC TEE\" D 600 B 500 TF 150 TW 200 XC 0 YC 0", 111647.75255379794, 140699.202194702),
                ("\"CONC L\" D 600 B 500 TF 150 TW 200 XC 0 YC 0", 111647.75255379794, 96263.04569789927),
                ("\"CONC BOX\" D 800 B 600 TF 150 TW 200 XC 0 YC 0", 285617.5146758441, 210743.08237522523),
                ("\"CONC PIPE\" D 600 T 150 XC 0 YC 0", 160591.76235746767, 160601.20209659688),
                ("\"CONC CROSS\" D 700 B 600 TW 200 TF 150 XC 0 YC 0", 161066.13853479404, 155032.95152435717),
                ("\"WALL STRAIGHT\" B 1500 T 200 XC 0 YC 0", 250001.23691236938, 250001.2369123698),
                ("\"SECTOR\" R 300 SA 120 ROTN 90 XC 0 YC 0", 92476.64239510082, 88267.39071103984),
                ("\"STEEL I/WIDE FLANGE\" D 500 B 200 TF 16 TW 10 XC 0 YC 0", 4922.37806125245, 5893.670048187852),
                ("\"STEEL CHANNEL\" D 300 B 100 TF 16 TW 10 XC 0 YC 0", 2920.752862436737, 2851.864617704233),
                ("\"STEEL TEE\" D 250 B 200 TF 16 TW 10 XC 0 YC 0", 2196.222279582829, 2946.8350240939294),
                ("\"STEEL ANGLE\" D 150 B 100 TF 12 TW 12 XC 0 YC 0", 1602.1176664551115, 1086.0209405706316),
                ("\"STEEL TUBE\" D 300 B 200 TF 12 TW 10 XC 0 YC 0", 5804.714734623077, 4707.659395166556),
                ("\"STEEL PIPE\" D 300 T 10 XC 0 YC 0", 6071.690335492099, 6077.010281421577),
                ("\"PLATE\" B 300 T 20 XC 0 YC 0", 5000.0247382473935, 5000.024738247395),
                ("\"STEEL ROD\" D 50 XC 0 YC 0", 1761.2063708769797, 1761.2063708769783),
                ("\"CONCRETE RECTANGULAR\" D 600 B 300 XC 0 YC 0 ROT 15", 152212.72495902187, 147890.90795344563),
                ("\"CONCRETE RECTANGULAR\" D 600 B 300 XC 0 YC 0 ROT 45", 149727.75998012905, 149727.7599801291),
                ("\"CONCRETE RECTANGULAR\" D 600 B 300 XC 0 YC 0 ROT 90", 150000.74214742202, 150000.7421474219),
                ("\"CONC TEE\" D 600 B 500 TF 150 TW 200 XC 0 YC 0 ROT 30", 143191.30349213927, 117555.51903334046),
                ("\"STEEL I/WIDE FLANGE\" D 500 B 200 TF 16 TW 10 XC 0 YC 0 ROT 30", 5833.878968771696, 8860.438756769994),
                ("\"CONC L\" D 600 B 600 TF 200 TW 200 XC 0 YC 0", 125884.64793067392, 125884.64793067392),
                ("\"CONC L\" D 600 B 500 TF 200 TW 200 XC 0 YC 0", 121364.68663731372, 117193.30469983506),
                ("\"CONC L\" D 800 B 500 TF 150 TW 200 XC 0 YC 0", 143071.50113252798, 106208.63407992183),
                ("\"CONC L\" D 500 B 600 TF 150 TW 200 XC 0 YC 0", 100259.81810520394, 96439.15826061966),
                ("\"CONC L\" D 600 B 500 TF 150 TW 100 XC 0 YC 0", 60087.536134872214, 69689.279612913),
                ("\"CONC L\" D 1000 B 1000 TF 250 TW 250 XC 0 YC 0", 244537.18355120113, 244537.18355120125),
                ("\"POLYGON\" NUMCORNERPTS 5\nSHAPE 1 POLYCORNER 1 X -250 Y 250\nSHAPE 1 POLYCORNER 2 X 350 Y 250\nSHAPE 1 POLYCORNER 3 X 350 Y -250\nSHAPE 1 POLYCORNER 4 X 0 Y -400\nSHAPE 1 POLYCORNER 5 X -250 Y -250", 297326.13473142835, 296762.59499669354),
                ("\"CONCRETE RECTANGULAR\" D 300 B 300 XC -150 YC 0\nSHAPE 2 MATERIAL \"C\" SHAPETYPE \"CONCRETE RECTANGULAR\" D 300 B 300 XC 150 YC 0", 150753.69316355852, 150753.6931635585),
                ("\"CONCRETE RECTANGULAR\" D 600 B 600 XC 0 YC 0\nSHAPE 2 MATERIAL \"S\" SHAPETYPE \"STEEL I/WIDE FLANGE\" D 300 B 200 TF 16 TW 10 XC 0 YC 0", 332826.207659006, 364871.2347831417),
            })
            {
                var shapes = SdShapes.Read(Lines("SHAPE 1 MATERIAL \"C\" SHAPETYPE " + line), out var why) ?? throw new InvalidOperationException(line + ": " + why);
                var v = SdShapes.Work(shapes, s => s.Material == "S" ? 199947.98 / 24855.578 : 1);
                var close = line.Contains("STEEL PIPE") ? 1e-4 : line.Contains("CONC PIPE") || line.Contains("CONC TEE") && line.Contains("ROT") ? 3e-8 : 1e-12;
                Check(Math.Abs(v.As2 / as2 - 1) < close && Math.Abs(v.As3 / as3 - 1) < close, $"{line}: {v.As2:r} and {v.As3:r} for ETABS's {as2:r} and {as3:r}");
            }
        });

        yield return ("edb section designer: the bars along each side are as many as ETABS counts (SDBAR, SDN)", () =>
        {
            foreach (var (first, corners, bars) in new (string, string, int[])[]
            {
                ("\"CONCRETE RECTANGULAR\" D 600 B 400 XC 0 YC 0", "", [2, 4, 2, 3]), ("\"WALL STRAIGHT\" B 1500 T 200 XC 0 YC 0", "", [12, 1, 10, 1]),
                ("\"POLYGON\" NUMCORNERPTS 5", "-250 250|350 250|350 -250|0 -400|-250 -250", [1, 2, 3, 3, 2]),
                // Drawn counter-clockwise (N03), and with bare sides and no corner bars (N05): ETABS's file has 15 and 8 bars of 4,477 and 2,174 mm2.
                ("\"POLYGON\" NUMCORNERPTS 4", "-300 -200|300 -200|200 250|-300 200", [4, 2, 3, 2]), ("\"POLYGON\" NUMCORNERPTS 5 ", "-250 250|350 250|350 -250|0 -400|-250 -250", [0, 3, 5, 0, 0]),
            })
            {
                string[] sizes = ["20", "16", "25", "12"], ends = ["16", "25", "12", "20", "16"];
                var bare = bars[0] == 0;
                var shape = SdShapes.Read(Lines(string.Join("\n", (string[])[$"SHAPE 1 MATERIAL \"C\" REBARMATERIAL \"R\" SHAPETYPE {first}",
                    .. corners.Split('|').Where(c => c.Length > 0).Select((c, i) => $"SHAPE 1 POLYCORNER {i + 1} X {c.Replace(" ", " Y ")}"),
                    .. bars.Select((_, i) => bare && bars[i] == 0 ? $"SHAPE 1 EDGE {i + 1} EDGEBARNUMBER 0 EDGEBARCOVER 0"
                        : bare ? $"SHAPE 1 EDGE {i + 1} EDGEBARSIZE \"{(i == 1 ? 16 : 20)}\" EDGEBARSPACING {(i == 1 ? 120 : 90)} EDGEBARCOVER {(i == 1 ? 42 : 45)}"
                        : $"SHAPE 1 EDGE {i + 1} EDGEBARSIZE \"{sizes[i % 4]}\" EDGEBARSPACING {110 + 10 * i} EDGEBARCOVER {41 + i}"),
                    .. bars.Select((_, i) => bare ? $"SHAPE 1 CORNER {i + 1} CORNERBARAREA 0" : $"SHAPE 1 CORNER {i + 1} CORNERBARSIZE \"{ends[i]}\""), "SHAPE 1 TIEBARSIZE \"10\""])), out var why);
                Check(shape is not null, $"{first}: {why}");
                var counts = SdShapes.OwnCounts(shape![0], n => n.Length == 0 ? 0 : double.Parse(n, System.Globalization.CultureInfo.InvariantCulture));
                Check(counts.SequenceEqual(bars), $"{first}: {string.Join(", ", counts)}");
            }
        });

        const string small = "/tmp/models/etabs-small-00-base.EDB", e9 = "/mnt/project-files/pc-captures/tonight/results/E9/E9.EDB";
        if (File.Exists(e9))
            yield return ("edb section designer: E9's six shapes read as ETABS's own .e2k says them (needs the capture)", () => Same(EdbSave.Open(e9), "FSec1", E9));

        const string all = "/mnt/project-files/pc-captures/tonight/results/SDALL/SDALL-1.EDB", allLines = "/mnt/project-files/pc-captures/tonight/notproven/SDALL.e2k";
        if (File.Exists(all) && File.Exists(allLines))
            yield return ("edb section designer: all 25 sections of SDALL read as their .e2k says them (needs the capture)", () =>
            {
                var m = EdbSave.Open(all);
                foreach (var (name, text) in Sections(allLines)) Same(m, name, text);
            });

        // SDTURN, ETABS 23.2, 2027-01-01: each steel shape turned in Section Designer, and the torsion constant ETABS gives it.
        yield return ("edb section designer: a turned steel shape's torsion constant is by ETABS's own mesh of it as it stands", () =>
        {
            static (double X, double Y)[] I(double d, double b, double tf, double tw) => [(-b / 2, d / 2), (b / 2, d / 2), (b / 2, d / 2 - tf), (tw / 2, d / 2 - tf), (tw / 2, tf - d / 2), (b / 2, tf - d / 2), (b / 2, -d / 2), (-b / 2, -d / 2), (-b / 2, tf - d / 2), (-tw / 2, tf - d / 2), (-tw / 2, d / 2 - tf), (-b / 2, d / 2 - tf)];
            (double X, double Y)[] tee = [(-100, 125), (100, 125), (100, 109), (5, 109), (5, -125), (-5, -125), (-5, 109), (-100, 109)], channel = [(-50, 150), (50, 150), (50, 134), (-40, 134), (-40, -134), (50, -134), (50, -150), (-50, -150)],
                angle = [(-50, 75), (-38, 75), (-38, -63), (50, -63), (50, -75), (-50, -75)], plate = [(-150, 10), (150, 10), (150, -10), (-150, -10)];
            foreach (var (kind, size, about, turn, theirs, within) in new (SdShapes.Kind, double[], (double X, double Y)[], double, double, double)[]
            {
                (SdShapes.Kind.Plate, [300, 20], plate, 30, 773864.9405064597, 1e-9), (SdShapes.Kind.SteelI, [500, 200, 16, 10], I(500, 200, 16, 10), 15, 697599.3275250575, 1e-9),
                (SdShapes.Kind.Angle, [150, 100, 12, 12], angle, 30, 135771.9456860065, 3e-6), (SdShapes.Kind.Channel, [300, 100, 16, 10], channel, 30, 347007.3631357917, 3e-6),
                // Lines near each other, which ETABS joins by a rule not found.
                (SdShapes.Kind.SteelI, [500, 200, 16, 10], I(500, 200, 16, 10), 20, 700571.8126595896, 1e-4), (SdShapes.Kind.SteelI, [500, 200, 16, 10], I(500, 200, 16, 10), 45, 720385.6575056743, 1e-4),
                (SdShapes.Kind.SteelTee, [250, 200, 16, 10], tee, 30, 348840.8683067774, 2e-4), (SdShapes.Kind.SteelI, [500, 200, 16, 10], I(500, 200, 16, 10), 60, 709015.9394071524, 2e-4), (SdShapes.Kind.SteelI, [500, 200, 16, 10], I(500, 200, 16, 10), 10, 695994.4129439864, 4e-3),
            })
            {
                var (c, n) = (Math.Cos(turn * Math.PI / 180), Math.Sin(turn * Math.PI / 180));
                var shape = new SdShapes.Shape(kind, "S", size, 0, 0, [.. about.Select(p => (p.X * c - p.Y * n, p.X * n + p.Y * c))], default) { Turn = turn };
                var ours = SdShapes.Torsion([shape], _ => 1);
                Check(Math.Abs(ours / theirs - 1) < within, $"{kind} {turn}: {ours} for {theirs} ({ours / theirs - 1:E2})");
            }
        });

        // SDALL, SDBAR, SDTURN and F15 of ETABS 23.2; SAP2000 26.3's of NPQ10 and NPQ12, in metres: one mesh for all that is drawn (2027-01-01).
        yield return ("edb section designer: the torsion constant of what is drawn is ETABS's and SAP2000's own, one shape or several", () =>
        {
            const string rectangle = "\"CONCRETE RECTANGULAR\" ";
            foreach (var (text, theirs, within) in new (string, double, double)[]
            {
                (rectangle + "D 600 B 300 XC 0 YC 0 ROT 30", 3708698329.0363507, 1e-9), (rectangle + "D 600 B 300 XC 0 YC 0 ROT 45", 3714213342.5018077, 1e-4),
                (rectangle + "D 300 B 300 XC -150 YC 0\nSHAPE 2 MATERIAL \"C\" SHAPETYPE " + rectangle + "D 300 B 300 XC 150 YC 0", 3709581563.230268, 1e-9),
                // Ls whose mesh ETABS leaves a row or a column out of (gap 4, 2027-01-02): the bottom row, the left column, both, and neither.
                ("\"CONC L\" D 600 B 500 TF 150 TW 80 XC 0 YC 0", 542180370.7417486, 1e-7), ("\"CONC L\" D 450 B 500 TF 150 TW 200 XC 0 YC 0", 1075156395.9345398, 1e-7), ("\"CONC L\" D 600 B 500 TF 150 TW 350 XC 0 YC 0", 4652245175.589027, 1e-7),
                ("\"CONC L\" D 400 B 500 TF 150 TW 200 XC 0 YC 0", 1102027171.7542305, 1e-7),
                ("\"CONC L\" D 600 B 600 TF 200 TW 200 XC 0 YC 0 ROT 20", 2456280440.2922487, 1e-6), ("\"CONC PIPE\" D 600 T 150 XC 0 YC 0", 11773622484.974714, 1e-5), ("\"CONCRETE CIRCLE\" D 500 XC 0 YC 0", 6057101694.186715, 1e-9),
                ("\"POLYGON\" NUMCORNERPTS 5\nSHAPE 1 POLYCORNER 1 X -250 Y 250\nSHAPE 1 POLYCORNER 2 X 350 Y 250\nSHAPE 1 POLYCORNER 3 X 350 Y -250\nSHAPE 1 POLYCORNER 4 X 0 Y -400\nSHAPE 1 POLYCORNER 5 X -250 Y -250", 17434854476.083607, 1e-9),
            })
            {
                var shapes = SdShapes.Read(Lines("SHAPE 1 MATERIAL \"C\" SHAPETYPE " + text), out var why) ?? throw new InvalidOperationException(text + ": " + why);
                var ours = SdShapes.Torsion(shapes, _ => 1);
                Check(Math.Abs(ours / theirs - 1) < within, $"{text}: {ours} for {theirs} ({ours / theirs - 1:E2})");
            }
            foreach (var (type, turn, theirs, within) in new (string, double, double, double)[]
            {
                ("PLATE", 20, 7.708842503781639E-07, 1e-9), ("PLATE", 45, 7.751896956936718E-07, 1e-9), ("RECTANGLE", 20, 0.00752565989290884, 1e-9), ("RECTANGLE", 45, 0.0075309177088218925, 1e-9),
                ("DOUBLE", 0, 2.018778780820804E-07, 1e-9), ("DOUBLE", 20, 2.035330873904663E-07, 2e-5), ("DOUBLE", 45, 2.05630008969461E-07, 1e-9), ("DOUBLE", 90, 2.0189043446111352E-07, 1e-9),
            })
            {
                var (c, n) = (Math.Cos(turn * Math.PI / 180), Math.Sin(turn * Math.PI / 180));
                (double X, double Y)[] Box(double b, double h) => [(-b / 2, h / 2), (b / 2, h / 2), (b / 2, -h / 2), (-b / 2, -h / 2)];
                var (kind, size, about) = type switch
                {
                    "PLATE" => (SdShapes.Kind.Plate, (double[])[0.3, 0.02], Box(0.3, 0.02)),
                    "RECTANGLE" => (SdShapes.Kind.Rectangle, [0.6, 0.4], Box(0.4, 0.6)),
                    _ => (SdShapes.Kind.DoubleAngle, [0.15, 0.21, 0.012, 0.01, 0.01], [(-0.105, 0.075), (-0.005, 0.075), (0.005, 0.075), (0.105, 0.075), (0.105, 0.063), (0.015, 0.063), (0.015, -0.075), (0.005, -0.075), (0.005, 0.075), (-0.005, 0.075), (-0.005, -0.075), (-0.015, -0.075), (-0.015, 0.063), (-0.105, 0.063)]),
                };
                var ours = SdShapes.Torsion([new SdShapes.Shape(kind, "S", size, 0, 0, [.. about.Select(p => (p.X * c - p.Y * n, p.X * n + p.Y * c))], default) { Turn = turn }], _ => 1, sap2000: true);
                Check(Math.Abs(ours / theirs - 1) < within, $"SAP2000's {type} {turn}: {ours} for {theirs} ({ours / theirs - 1:E2})");
            }
        });

        // SAP2000 26.3's own Run of SDRUN (2027-01-01): a steel I in a concrete rectangle, whose mesh goes by the area covered once, and the shear areas of a drawn double angle.
        yield return ("sap2000 section designer: a section of two materials and a double angle have SAP2000's own torsion constant and shear areas (SDRUN)", () =>
        {
            SdShapes.Shape One(SdShapes.Kind kind, double[] size, (double X, double Y)[] about, double turn = 0)
            {
                var (c, n) = (Math.Cos(turn * Math.PI / 180), Math.Sin(turn * Math.PI / 180));
                return new SdShapes.Shape(kind, kind == SdShapes.Kind.Rectangle ? "C" : "S", size, 0, 0, [.. about.Select(p => (p.X * c - p.Y * n, p.X * n + p.Y * c))], default) { Turn = turn };
            }
            void Near(string what, double ours, double theirs) => Check(Math.Abs(ours / theirs - 1) < 1e-9, $"{what}: {ours:r} for SAP2000's {theirs:r}");
            SdShapes.Shape[] mixed = [One(SdShapes.Kind.Rectangle, [0.6, 0.4], [(-0.2, 0.3), (0.2, 0.3), (0.2, -0.3), (-0.2, -0.3)]),
                One(SdShapes.Kind.SteelI, [0.4, 0.2, 0.016, 0.01], [(-0.1, 0.2), (0.1, 0.2), (0.1, 0.184), (0.005, 0.184), (0.005, -0.184), (0.1, -0.184), (0.1, -0.2), (-0.1, -0.2), (-0.1, -0.184), (-0.005, -0.184), (-0.005, 0.184), (-0.1, 0.184)])];
            Near("W-MIX", SdShapes.Torsion(mixed, s => s.Material == "S" ? 7841930.445399351 / 1447869.5284318093 : 1, sap2000: true), 0.007837623421860868);
            var m = SdShapes.Work(mixed, s => s.Material == "S" ? 20389019.158038314 / 3474886.868236342 : 1);
            Near("W-MIX AS2", m.As2, 0.22199110517562634); Near("W-MIX AS3", m.As3, 0.2463619797767795);
            foreach (var (turn, as2) in new[] { (0.0, 0.002667259582975007), (20, 0.003960521341001542), (45, 0.003939538370704956), (90, 0.0029842738898316523) })
                Near($"double angle {turn} AS2", SdShapes.Work([One(SdShapes.Kind.DoubleAngle, [0.15, 0.21, 0.012, 0.01, 0.01], [(-0.105, 0.075), (-0.005, 0.075), (0.005, 0.075), (0.105, 0.075), (0.105, 0.063), (0.015, 0.063), (0.015, -0.075), (0.005, -0.075), (0.005, 0.075), (-0.005, 0.075), (-0.005, -0.075), (-0.015, -0.075), (-0.015, 0.063), (-0.105, 0.063)], turn)], _ => 1).As2, as2);
        });

        // SDBAR: each side and corner with bars of its own size, spacing and cover, shapes turned, more Ls. What ETABS drops as it reads the
        // lines is left out: a tee's, an L's, a box's, a cross's and a sector's bars, a wall's corners, a pipe's first number.
        const string barred = "/mnt/project-files/pc-captures/tonight/results/SDBAR/SDBAR-1.EDB", barredLines = "/mnt/project-files/pc-captures/tonight/notproven/SDBAR.e2k";
        foreach (var (saved, written, count, unproven) in new[] { (all, allLines, 25, 0), (barred, barredLines, 21, 1) })
            if (File.Exists(small) && File.Exists(saved) && File.Exists(written))
                yield return ($"edb section designer: all {count} sections of {Path.GetFileNameWithoutExtension(written)} written with ETABS's own shape records (needs the captures)", () =>
            {
                var output = Path.Combine(Path.GetTempPath(), "cpm-sd-all.EDB");
                var (model, source) = WithSteel(small, output);
                var sections = Sections(written).Where(s => !s.Name.StartsWith("NP-")).Select(s => (s.Name, Text: string.Join("\n", s.Text.Split('\n').Where(l => !(s.Name is "R01-TEE" or "R02-L" or "R03-BOX" or "R05-CROSS" or "R07-SECTOR" && l.Contains(" EDGE ") || s.Name is "R01-TEE" or "R02-L" or "R03-BOX" or "R05-CROSS" or "R07-SECTOR" or "R06-WALL" && l.Contains(" CORNER "))).Select(l => s.Name == "R04-PIPE" ? l.Replace("NBARS 8", "NBARS 10") : l)))).ToList();
                Check(sections.Count == count, $"{sections.Count} sections");
                foreach (var (name, text) in sections)
                {
                    model.FrameSections.Add(new FrameSection { Name = name, Lines = [["MATERIAL", text.Contains("DESIGNTYPE \"STEEL\"") ? "\"A992Fy50\"" : "\"4000Psi\"", "SHAPE", "\"SD Section\""]] });
                    SectionDesigner.Set(model, name, Lines(text));
                }
                var r = EdbSave.Save(source, model, output);
                Check(r.Written && r.Refused.Count == 0, "not written: " + string.Join(" | ", r.Refused));
                // The turned steel I is said as not proven, the others are ETABS's own.
                Check(EdbSave.NotProven(r.Edits).Count == unproven, string.Join("; ", EdbSave.NotProven(r.Edits)));
                var back = EdbSave.Open(output);
                foreach (var (name, text) in sections) Same(back, name, text);

                Value Entry(string file, string name) => ProgramModel.ReadOnly(ProgramFile.Read(file)).Section(2).All("S_SDSection").First(s => s.Field("Name")!.Text == name);
                Value Shapes(string file, string name) => Entry(file, name).Field("Shapes")!;
                // Its hinge's tension and squash load, by the bars it counts.
                foreach (var (name, _) in sections)
                    foreach (var k in new[] { 5, 6 })
                        Check(Entry(output, name).Items![38].Items![k].Double is var a && Entry(saved, name).Items![38].Items![k].Double is var b && Math.Abs(a - b) <= 1e-5 * Math.Max(1, Math.Abs(b)), $"{name}: {k} is {a} for {b}");
                foreach (var (name, _) in sections)
                    foreach (var (ours, theirs) in Shapes(output, name).Items!.Zip(Shapes(saved, name).Items!))
                    {
                        var differ = new List<string>();
                        foreach (var field in new[] { "ShapeType", "X", "Y", "ZOrder", "StructSteel", "RebarObject", "Solid", "PieArc", "Ref", "NumParts", "Parts" }) Differ(field, ours.Field(field)!, theirs.Field(field)!, differ);
                        // An angle's and a pipe's sizes are as V03 and V03b hold them; the plain rectangle of the Other section has no bar lists there.
                        differ.RemoveAll(d => name is "S19-ANG" or "S21-SP" or "T30-I" && d.StartsWith("StructSteel") || name == "S25-BARS" && d.StartsWith("Solid") && d.EndsWith("4 for 0"));
                        Check(differ.Count == 0, $"{name}: {string.Join(", ", differ)}");
                    }
                foreach (var f in new[] { output, output + ".like.EDB" }) File.Delete(f);
            });

        if (File.Exists(small))
            yield return ("edb section designer: sections of any shapes are written and read back whole (needs the model)", () =>
            {
                var output = Path.Combine(Path.GetTempPath(), "cpm-sd-shapes.EDB");
                var (model, source) = WithSteel(small, output);
                (string Name, string Material, string Text)[] drawn = [("SD-E9", "4000Psi", E9), ("SD-MIX", "4000Psi", Bars(model, Mixed)), ("SD-STEEL", "A992Fy50", Steel)];
                foreach (var (name, material, text) in drawn)
                {
                    model.FrameSections.Add(new FrameSection { Name = name, Lines = [["MATERIAL", $"\"{material}\"", "SHAPE", "\"SD Section\""]] });
                    SectionDesigner.Set(model, name, Lines(text));
                }
                var r = EdbSave.Save(source, model, output);
                Check(r.Written && r.Refused.Count == 0, "not written: " + string.Join(" | ", r.Refused));
                Check(EdbSave.NotProven(r.Edits).Count == 0, string.Join("; ", r.Edits));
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

    static IEnumerable<(string Name, Action Body)> Copies()
    {
        const string small = "/tmp/models/etabs-small-00-base.EDB", example = "/mnt/project-files/edb-older-versions/older-pairs/etabs16.0-Example01-saved-23.2.EDB",
            steelModel = "/mnt/project-files/edb-older-versions/older-pairs/etabs20.2-Default-saved-23.2.EDB";
        if (File.Exists(steelModel))
            yield return ("edb steel sections: a copy of a section from a property file, or of an auto select list, keeps neither (needs the capture)", () =>
            {
                var m = ProgramModel.Open(ProgramFile.Read(steelModel));
                var e = new EdbEdits(m);
                e.AddSteelSection("CPM-W", "W14X90", "A992Fy50", false, 20, 10, 1, 0.5, 0.0254);
                e.AddSteelAngle("CPM-L", "A-LatBm", "A992Fy50", 4, 4, 0.5, 0.5, 0.0254);
                foreach (var s in m.Section(2).Field("FrameSections")!.Items!.TakeLast(2))
                    Check(s.Field("FileSection")!.Text == "" && s.Field("LibraryFile")!.Text == "" && s.Field("ImportName")!.Text == "" && (s.Field("AutoSelectList")!.Items?.Count ?? 0) == 0 && s.Items![58].Number == 0 && s.Items[59].Number == 0,
                        s.Field("Name")!.Text + " keeps the section it was copied from");
            });
        const string run = "/tmp/models/etabs-run-copy.EDB";
        if (File.Exists(run))
            yield return ("edb steel sections: a frame gets the design of its section's material, wherever that is in the list (needs the model)", () =>
            {
                // The run copy's concretes are its materials 2 and 4 and its steels 6 and 7; every frame of it has 2, concrete design.
                var m = ProgramModel.Open(ProgramFile.Read(run));
                var e = new EdbEdits(m);
                var sections = m.Section(2).Field("FrameSections")!.Items!;
                var frame = m.Section(4).Items!.First(l => l.Items is { Count: > 0 } i && i[0].Class == "Frame").Items!.First(f => f.Field("Section")!.Number > 0);
                var (name, concrete) = (frame.Items![1].Text!, sections[(int)frame.Field("Section")!.Number - 1].Field("Name")!.Text!);
                Check(frame.Items[11].Number == 2, "the frame is not designed as concrete");
                e.AddSteelSection("CPM-W", concrete, "A992Fy50", false, 0.4, 0.2, 0.016, 0.01, 1);
                e.SetFrameSection(name, "CPM-W");
                Check(frame.Items[11].Number == 1, "a steel section leaves it concrete");
                e.SetFrameSection(name, concrete);
                Check(frame.Items[11].Number == 2, "a concrete section leaves it steel");
            });
        if (File.Exists(example))
            yield return ("edb steel sections: a new steel I is saved in a model whose sections have a notional size of the user's (needs the capture)", () =>
            {
                var output = Path.Combine(Path.GetTempPath(), "cpm-notional-user.EDB");
                var model = EdbSave.Open(example);
                model.FrameSections.Add(new FrameSection { Name = "CPM-W", Lines = [["MATERIAL", "\"STEEL\"", "SHAPE", "\"Steel I/Wide Flange\"", "D", "20", "B", "10", "TF", "1", "TW", "0.5"]] });
                var r = EdbSave.Save(example, model, output);
                Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                File.Delete(output);
            });
        if (File.Exists(small))
        {
            yield return ("edb section designer: a drawn steel section has no fillet, shear centre or warping constant of the section it is copied from (needs the model)", () =>
            {
                var m = ProgramModel.Open(ProgramFile.Read(small));
                var e = new EdbEdits(m);
                var steel = m.Section(2).Field("Materials")!.Items!.First(x => x.Field("Type")!.Number == 1).Field("Name")!.Text!;
                e.AddSteelAngle("CPM-L", m.Section(2).Field("FrameSections")!.Items![0].Field("Name")!.Text!, steel, 100, 100, 10, 10, 0.001);
                e.AddSdShapes("CPM-SD", "CPM-L", steel, SdShapes.Read(Lines($"SHAPE 1 MATERIAL \"{steel}\" SHAPETYPE \"PLATE\" B 300 T 20 XC 0 YC 0"), out _)!, true, false, 0.001);
                var s = m.Section(2).Field("FrameSections")!.Items![^1].Items!;
                // 0 on every steel section of SDALL.
                foreach (var k in new[] { 20, 31, 32, 68 }) Check(s[k].Double == 0, $"field {k} is {s[k].Double}");
            });
            yield return ("edb section designer: a rectangle of another material than its section's, and the materials and bars of drawn shapes (needs the model)", () =>
            {
                var m = ProgramModel.Open(ProgramFile.Read(small));
                var e = new EdbEdits(m);
                e.AddConcreteMaterial("CX", "4000Psi", 30); e.AddConcreteMaterial("CY", "4000Psi", 50);
                e.AddRebarSize("B99", 700, 30);
                string start = Path.Combine(Path.GetTempPath(), "cpm-sd-mat.EDB"), output = start + ".2.EDB";
                File.WriteAllBytes(start, m.Write());
                var model = EdbSave.Open(start);
                foreach (var (name, text) in new[] { ("CPM-ONE", "SHAPE 1 MATERIAL \"CY\" SHAPETYPE \"CONCRETE RECTANGULAR\" D 500 B 375 XC 0 YC 0"),
                    ("CPM-BAR", "SHAPE 1 MATERIAL \"4000Psi\" SHAPETYPE \"CONCRETE RECTANGULAR\" D 500 B 375 XC 0 YC 0\nSHAPE 2 MATERIAL \"A615Gr60\" SHAPETYPE \"REBAR\" BARSIZE \"B99\" XC 100 YC 100") })
                {
                    model.FrameSections.Add(new FrameSection { Name = name, Lines = [["MATERIAL", "\"4000Psi\"", "SHAPE", "\"SD Section\""]] });
                    SectionDesigner.Set(model, name, Lines($"TYPE \"FRAME\" DESIGNTYPE \"CONCRETE\" DESIGNCHECK \"CHECK\" NUMSHAPES {text.Split('\n').Length} ANGLE 90\n" + text));
                }
                var r = EdbSave.Save(start, model, output);
                Check(r.Written, "not written: " + string.Join(" | ", r.Refused));

                void Named(string what, Action<EdbEdits> edit, string says)
                {
                    try { edit(new EdbEdits(ProgramModel.Open(ProgramFile.Read(output)))); }
                    catch (Exception x) when (x.Message.Contains(says)) { return; }
                    throw new Exception(what + " is not refused by name");
                }
                Named("deleting a shape's material", x => x.DeleteMaterial("CY"), "CPM-ONE");
                // Written since 2026-12-23: every shape and bar keeps its own material, whose place comes down one.
                var fewer = ProgramModel.Open(ProgramFile.Read(output));
                static string Shapes(ProgramModel x)
                {
                    var read = EdbModel.Read(ProgramFile.Read(x.Write()));
                    return string.Join("\n", new[] { "CPM-ONE", "CPM-BAR" }.SelectMany(n => SectionDesigner.Lines(read, n)).Select(l => string.Join(" ", l)));
                }
                var drawn = Shapes(fewer);
                new EdbEdits(fewer).DeleteMaterial("CX");
                Check(drawn.Contains("\"CY\"", StringComparison.Ordinal) && Shapes(fewer) == drawn, "a shape has another material once one before it is deleted: " + Shapes(fewer));
                Named("deleting a shape's bar", x => x.DeleteRebarSize("B99"), "CPM-BAR");
                foreach (var f in new[] { start, output }) File.Delete(f);
            });
        }
    }

    // The model with a steel section to copy, and the file it is in, where the model has none.
    static (StructuralModel Model, string File) WithSteel(string file, string output)
    {
        var model = EdbSave.Open(file);
        if (model.FrameSections.Any(f => f.Shape == "Steel I/Wide Flange")) return (model, file);
        model.FrameSections.Add(new FrameSection { Name = "SD-LIKE", Lines = [["MATERIAL", "\"A992Fy50\"", "SHAPE", "\"Steel I/Wide Flange\"", "D", "400", "B", "200", "TF", "16", "TW", "10"]] });
        Check(EdbSave.Save(file, model, output + ".like.EDB").Written, "the steel section");
        return (EdbSave.Open(output + ".like.EDB"), output + ".like.EDB");
    }

    // Each section of an .e2k, by its SDSECTION lines.
    static List<(string Name, string Text)> Sections(string e2k) => [.. File.ReadAllLines(e2k).Select(l => l.Trim()).Where(l => l.StartsWith("SDSECTION")).Select(l => l["SDSECTION".Length..].Trim())
        .Select(l => (Name: l[1..l.IndexOf('"', 1)], Text: l[(l.IndexOf('"', 1) + 1)..].Trim())).GroupBy(l => l.Name).Select(g => (g.Key, string.Join("\n", g.Select(l => l.Text))))];

    static void Differ(string at, Value a, Value b, List<string> differ)
    {
        if (a.Items is { Count: > 0 } x && b.Items is { Count: > 0 } y && x.Count == y.Count) for (var i = 0; i < x.Count; i++) Differ($"{at}.{i}", x[i], y[i], differ);
        else if ((a.Items?.Count ?? 0) != (b.Items?.Count ?? 0)) differ.Add($"{at}: {a.Items?.Count ?? 0} for {b.Items?.Count ?? 0}");
        else if (a.Items is null && (a.Kind.ToString() == "Double" ? Math.Abs(a.Double - b.Double) > 1e-7 * Math.Max(1, Math.Abs(b.Double)) : a.Number != b.Number)) differ.Add($"{at}: {a.Number}, {a.Double} for {b.Number}, {b.Double}");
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
