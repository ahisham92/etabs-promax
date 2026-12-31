using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// The section shapes of ETABS's list that no ETABS file we have holds (FrameStandIns.cs, 2026-12-30): a save writes a section of the same parts or
/// properties, and the shape itself comes back with all its values. The real file: CPM_COMMANDS_MODEL (.EDB).
/// </summary>
static class FrameStandInTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static void Ok(ICsiLink link, string tool, object args)
    {
        var a = HandModel.Handle(link, JsonDocument.Parse(JsonSerializer.Serialize(new { tool, args })).RootElement);
        Check(a["ok"]!.GetValue<bool>(), $"{tool} failed: {a["error"]}");
    }

    const string Blank = """
        $ PROGRAM INFORMATION
          PROGRAM  "ETABS"  VERSION "23.2.0"

        $ CONTROLS
          UNITS  "N"  "MM"  "C"

        $ STORIES - IN SEQUENCE FROM TOP
          STORY "Story1"  HEIGHT 3000
          STORY "Base"  ELEV 0

        $ MATERIAL PROPERTIES
          MATERIAL  "4000Psi"    TYPE "Concrete"    WEIGHTPERVOLUME 2.356E-05
          MATERIAL  "4000Psi"    SYMTYPE "Isotropic"  E 24855.58  U 0.2  A 9.9E-06
          MATERIAL  "A992Fy50"    TYPE "Steel"    WEIGHTPERVOLUME 7.697E-05
          MATERIAL  "A992Fy50"    SYMTYPE "Isotropic"  E 199947.98  U 0.3  A 1.17E-05
        """;

    const string Steel = "A992Fy50", Concrete = "4000Psi";

    // In mm, with the area each section has at the material of its own.
    static readonly (string Name, string Shape, string? Material, Dictionary<string, string> Values, double? Area)[] Shapes =
    [
        ("S-CROSS", "Concrete Cross", Concrete, new() { ["t3"] = "600", ["t2"] = "500", ["tf"] = "200", ["tw"] = "150" }, 600 * 150 + 500 * 200 - 200 * 150),
        ("S-BOX", "Concrete Box", Concrete, new() { ["t3"] = "600", ["t2"] = "500", ["tf"] = "100", ["tw"] = "80" }, 600 * 500 - 400 * 340),
        ("S-PIPE", "Concrete Pipe", Concrete, new() { ["t3"] = "600", ["tw"] = "100" }, null),
        ("S-PREC", "Precast I", Concrete, new() { ["B1"] = "300", ["B2"] = "400", ["B3"] = "150", ["B4"] = "0", ["D1"] = "900", ["D2"] = "150", ["D3"] = "75", ["D4"] = "0", ["D5"] = "100", ["D6"] = "150", ["SketchType"] = "I Girder" },
            300 * 150 + 400 * 150 + 150 * (900 - 300) + 75 * (300 - 150) / 2.0 + 100 * (400 - 150) / 2.0),
        ("S-PLATE", "Steel Plate", Steel, new() { ["t3"] = "300", ["t2"] = "20" }, 6000),
        ("S-TUBE", "Filled Steel Tube", Steel, new() { ["t3"] = "300", ["t2"] = "250", ["tf"] = "10", ["tw"] = "12", ["FillMat"] = Concrete }, null),
        ("S-FPIPE", "Filled Steel Pipe", Steel, new() { ["t3"] = "300", ["tw"] = "10", ["FillMat"] = Concrete }, null),
        ("S-ENCR", "Concrete Encasement Rectangle", Concrete, new() { ["t3"] = "600", ["t2"] = "500", ["EmbedISect"] = "S-I", ["EncaseMat"] = Concrete }, null),
        ("S-ENCC", "Concrete Encasement Circle", Concrete, new() { ["t3"] = "700", ["EmbedISect"] = "S-I", ["EncaseMat"] = Concrete }, null),
        ("S-COVER", "BU I Cover Plate", null, new() { ["ISection"] = "S-I", ["IsTopPlate"] = "Yes", ["TPMaterial"] = Steel, ["TPWidth"] = "220", ["TPThickness"] = "12", ["IsBotPlate"] = "No" }, 2 * 200 * 15 + 370 * 10 + 220 * 12),
        ("S-CAST", "Steel Castellated", null, new() { ["TopRootISection"] = "S-I", ["BottomRootISection"] = "S-I", ["HoleSpacing"] = "400", ["HoleWidth"] = "150", ["HoleHeight"] = "250" }, 2 * 200 * 15 + 10 * (400 + 125 - 30 - 250)),
        ("S-CELL", "Steel Cellular", null, new() { ["TopRootISection"] = "S-I", ["BottomRootISection"] = "S-I", ["HoleSpacing"] = "400", ["HoleDiameter"] = "300" }, null),
        ("S-CJ", "Custom Steel Joist", null, new() { ["TopChord"] = "S-2L", ["BottomChord"] = "S-2L", ["WebMembers"] = "S-ROD", ["TrussType"] = "Warren", ["Depth"] = "1200", ["PanelWidth"] = "600" }, null),
        ("S-SJ", "Standard Joist Section", Steel, new() { ["DesignType"] = "Uniform Load", ["Depth"] = "500", ["AnalysisI33"] = "50000000" }, null),
        ("S-BRB", "Buckling Restrained Brace", Steel, new() { ["Weight"] = "5", ["t3"] = "200", ["t2"] = "200", ["AreaYC"] = "3000" }, 3000),
        ("S-CC", "Cold Formed C", Steel, new() { ["t3"] = "200", ["t2"] = "70", ["tw"] = "2", ["Radius"] = "4", ["LipDepth"] = "15" }, null),
        ("S-CZ", "Cold Formed Z", Steel, new() { ["t3"] = "200", ["t2"] = "70", ["tw"] = "2", ["Radius"] = "4", ["LipDepth"] = "15", ["AngleOfLip"] = "90" }, null),
        ("S-CH", "Cold Formed Hat", Steel, new() { ["t3"] = "200", ["t2"] = "70", ["tw"] = "2", ["Radius"] = "4", ["LipDepth"] = "15" }, null),
        ("S-CW", "Composite Shear Wall", null, new() { ["ConcMat"] = Concrete, ["SteelMat"] = Steel, ["Lw"] = "3000", ["tsc"] = "500", ["tpw"] = "12", ["tpf"] = "12" }, null),
    ];

    static void Define(ICsiLink link)
    {
        Ok(link, "define_frame_shape", new { name = "S-I", shape = "Steel I/Wide Flange", material = Steel, dims = new { D = 400, B = 200, TF = 15, TW = 10 } });
        Ok(link, "define_frame_shape", new { name = "S-2L", shape = "Steel Double Angle", material = Steel, dims = new { D = 80, B = 160, TF = 10, TW = 10, DIS = 0 } });
        Ok(link, "define_frame_shape", new { name = "S-ROD", shape = "Steel Rod", material = Steel, dims = new { D = 25 } });
        foreach (var s in Shapes) Ok(link, "define_frame_shape", new { name = s.Name, shape = s.Shape, material = s.Material, extras = s.Values });
    }

    static void Same(StructuralModel m, string where)
    {
        foreach (var s in Shapes)
        {
            var f = m.FrameSections.Find(x => x.Name == s.Name) ?? throw new Exception($"{where}: {s.Name} is not there");
            Check(f.Shape == s.Shape, $"{where}: {s.Name} is a {f.Shape}, not a {s.Shape}");
            var has = PropertyDefs.FrameExtras(f);
            foreach (var (k, v) in s.Values)
                Check(has.GetValueOrDefault(k) is { } got && (got == v || E2kText.TryNumber(got, out var a) && E2kText.TryNumber(v, out var b) && Math.Abs(a - b) <= 1e-9 * Math.Abs(b)), $"{where}: {s.Name}'s {k} is {has.GetValueOrDefault(k)}, not {v}");
            Check(!SectionDesigner.Has(m, s.Name), $"{where}: {s.Name} still has its drawing");
        }
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("section shapes no save shows: each goes in as a section of the same parts or properties, and comes back as itself, in other units too", () =>
        {
            var m = E2kReader.Read(Blank);
            m.Target = "etabs";
            var link = new OfflineEtabs(m);
            Define(link);
            var no = new List<string>();
            FrameStandIns.Composites(link.Model, ownRecords: false); // as for a file with no concrete section to make their own records from
            var made = FrameStandIns.Into(link.Model, [], no);
            Check(no.Count == 0, string.Join("; ", no));
            Check(link.Model.FrameSections.Find(f => f.Name == "S-CROSS")!.Shape == "Concrete Cross", "the Engine's own model keeps the shape");
            foreach (var s in Shapes)
            {
                var f = made.FrameSections.Find(x => x.Name == s.Name)!;
                Check(f.Shape is "SD Section" or "General", $"{s.Name} went in as a {f.Shape}");
                if (s.Area is not { } area) continue;
                var got = f.Shape == "General" ? double.Parse(PropertyDefs.FrameExtras(f)["Area"], System.Globalization.CultureInfo.InvariantCulture)
                    : SdShapes.Work(SdShapes.Read(SectionDesigner.Lines(made, s.Name).Skip(1).ToList(), out _)!, _ => 1).Area;
                Check(Math.Abs(got - area) < 1e-6 * area, $"{s.Name}'s area is {got}, not {area}");
            }
            // A second save of the same model (a rename makes one of two halves) keeps the lines.
            DesignKept.IntoLog(made);
            var back = ModelFile.FromJson(ModelFile.ToJson(made));
            Check(DesignKept.Read(back, "none.EDB").Contains("section S-CROSS"), "it says what it read");
            Same(back, "read back");
            // ETABS saved the file in metres.
            var metres = ModelUnits.Convert(made, new CsiProMax.Model.Units { Force = "KN", Length = "M", Temperature = "C" });
            DesignKept.Read(metres, "none.EDB");
            Same(ModelUnits.Convert(metres, new CsiProMax.Model.Units { Force = "N", Length = "MM", Temperature = "C" }), "read back in metres");
            // Changed in ETABS since: it stays what it is there.
            var changed = ModelFile.FromJson(ModelFile.ToJson(made));
            SectionDesigner.Set(changed, "S-CROSS", [.. SectionDesigner.Lines(changed, "S-CROSS").Select(l => l.Select(w => w == "600" ? "700" : w).ToList())]);
            DesignKept.Read(changed, "none.EDB");
            Check(changed.FrameSections.Find(f => f.Name == "S-CROSS")!.Shape == "SD Section", "a section changed in ETABS stays ETABS's");
            var rows = DesignKept.Rows(link.Model);
            Check(rows.Count == Shapes.Length - 2 && rows.All(r => r.Kind == "Section" && !r.Values.Keys.Any(k => k.StartsWith("Sizes", StringComparison.Ordinal))), "a row for each shape ETABS has a table for: " + rows.Count);
        });

        yield return ("composite columns: the outlines and values of a filled pipe and tube and of an encased rectangle and circle are ETABS's own (SHAPES, CG-form, U07)", () =>
        {
            // E over the section's own: 7 in U07, A992 over 4000 psi in the others. Sizes in mm.
            const double psi = 24855.578060051776 / 199947.97879595764;
            (double X, double Y)[] I(double d, double b, double id, double ib, double tf, double tw)
            {
                double x = (b - ib) / 2, y = (d - id) / 2, w = b / 2 - tw / 2;
                return [(x, y + id), (x + ib, y + id), (x + ib, y + id - tf), (w + tw, y + id - tf), (w + tw, y + tf), (x + ib, y + tf), (x + ib, y), (x, y), (x, y + tf), (w, y + tf), (w, y + id - tf), (x, y + id - tf)];
            }
            foreach (var (name, shape, d, b, tf, tw, steel, first, second, counts, area, i33, i22, z33) in new (string, string, double, double, double, double, (double, double)[]?, double, double, int[], double, double, double, double)[]
            {
                ("RFP", "Filled Steel Pipe", 400, 400, 0, 12, null, 1, 1 / 7.0, [34, 34, 32], 30294.071123400438, 410367589.7224834, 410367589.7224839, 3043234.7388891354),
                ("FST300", "Filled Steel Tube", 300, 300, 12, 12, null, 1, psi, [8, 8, 4], 23293.455633931033, 251546856.36419427, 251546856.36419398, 2147248.438741241),
                ("RER", "Concrete Encasement Rectangle", 700, 500, 0, 0, I(700, 500, 500, 200, 16, 10), 1 / 7.0, 1, [16, 4, 12], 59497.14285714285, 2436265660.9523764, 1059985809.523808, 10546880),
                ("T-ECIRC", "Concrete Encasement Circle", 710, 710, 0, 0, I(710, 710, 310, 205, 17.1, 11.1), psi, 1, [33, 7, 12], 57476.79884453372, 1664392223.2555838, 1537101144.4025793, 8372963.651075138),
            })
            {
                var (drawn, parts) = EdbEdits.CompositeOutlines(EdbEdits.CompositeShape(shape), d, b, tf, tw, steel);
                Check(drawn.Select(o => o.Length).SequenceEqual(counts), $"{name}'s outlines have {string.Join(", ", drawn.Select(o => o.Length))} points");
                var both = parts.Select(p => SdShapes.Outlined("", p)).ToList();
                var v = SdShapes.Work(both, s => ReferenceEquals(s, both[0]) ? first : second);
                foreach (var (what, got, own) in new[] { ("area", v.Area, area), ("I33", v.I33, i33), ("I22", v.I22, i22), ("Z33", v.Z33, z33) })
                    Check(Math.Abs(got - own) < 1e-5 * own, $"{name}'s {what} is {got}, ETABS's {own}");
            }
            // NPZ8 (2026-12-31): the rounded corners of FT3, the inner circle of FP3 (28 sides), and the gap over EC1's steel, 75 degrees up.
            var tube = EdbEdits.CompositeOutlines(EdbEdits.CompositeShape("Filled Steel Tube"), 500, 300, 20, 20, null, 30).Drawn;
            Check(tube[0].Length == 32 && tube[1].Length == 32 && tube[2].Length == 28 && Math.Abs(tube[0][2].Y - 477.7645713530756) < 1e-9 && Math.Abs(tube[0][18].X - 279.65925826289066) < 1e-9, "a tube's rounded corners");
            Check(EdbEdits.CompositeOutlines(EdbEdits.CompositeShape("Filled Steel Pipe"), 150, 150, 0, 20, null).Drawn[0].Length == 32, "a small pipe's inner circle has fewer sides");
            var gap = EdbEdits.CompositeOutlines(EdbEdits.CompositeShape("Concrete Encasement Circle"), 700, 700, 0, 0, I(700, 700, 500, 200, 16, 10)).Drawn;
            Check(gap[0].Length == 35 && gap[1].Length == 5 && Math.Abs(gap[0][12].X - 440.59) < 0.01, "the gap over the steel of a circle");
        });

        yield return ("section shapes no save shows: ETABS that does not come back from one of their tables ends the Run by name, and the next Run leaves those out", () =>
        {
            var m = E2kReader.Read(Blank);
            m.Target = "etabs";
            var engine = new OfflineEtabs(m);
            Define(engine); FrameStandIns.Composites(engine.Model, ownRecords: false); // as for a file with no concrete section
            var link = DispatchProxy.Create<ICsiLink, StuckOn>();
            var stuck = (StuckOn)(object)link;
            stuck.Api = new ShapeTables(DesignKept.Rows(engine.Model)) { Refuses = "every" };
            stuck.Names = [.. DesignKept.Rows(engine.Model).Select(r => r.Table).Distinct().Select(t => new TableName(t, t, false))];
            stuck.Table = FrameTableShapes.Table("Buckling Restrained Brace")!;
            var (was, said) = (EtabsDesignAtRun.TableLimit, new List<string>());
            try
            {
                EtabsDesignAtRun.TableLimit = TimeSpan.FromSeconds(2);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                try { EtabsDesignAtRun.PutInto(link, engine.Model, said.Add); throw new Exception("it went on past a table ETABS did not come back from"); }
                catch (EtabsException ex) { Check(ex.NoAnswer && ex.Message.Contains("S-BRB") && ex.Message.Contains("Run again"), ex.Message); }
                Check(clock.Elapsed < TimeSpan.FromSeconds(60), $"it waited {clock.Elapsed}");
                Check(said.Count == 1 && said[0].Contains("S-BRB"), "the Run Report's last line names the sections: " + string.Join(" | ", said));
                said.Clear();
                var report = EtabsDesignAtRun.PutInto(link, engine.Model, said.Add);
                Check(said.Count == 0 && report.Count == 1 && report[0].Contains("S-CROSS") && report[0].Contains("did not come back"), "the next Run leaves them as they are in the file: " + string.Join(" | ", report));

                // One section on its own, and the link's own limit, say the same.
                Ok(engine, "define_frame_shape", new { name = "ONE", shape = "Standard Joist Section", material = Steel, extras = new { DesignType = "Standard", Depth = "500", UnitWeight = "0.15", AnalysisI33 = "50000000" } });
                stuck.Table = FrameTableShapes.Table("Standard Joist Section")!; stuck.Says = true; said.Clear();
                try { EtabsDesignAtRun.PutInto(link, engine.Model, said.Add); throw new Exception("it went on"); }
                catch (EtabsException ex) { Check(ex.NoAnswer && ex.Message.Contains("section ONE (" + stuck.Table), ex.Message); }
            }
            finally { EtabsDesignAtRun.TableLimit = was; EtabsDesignAtRun.NeverCameBack.Clear(); stuck.Free.Set(); }
        });

        yield return ("section shapes in the .e2k: ETABS's own lines of 17 shapes are read into their forms and written again word for word (SHAPES, NPZ8, NPZ9)", () =>
        {
            // ETABS 23.2's own lines, as it writes them, under the names of this test's materials.
            string[] frames = [
                """FRAMESECTION "RI" MATERIAL "A992Fy50" SHAPE "Steel I/Wide Flange" D 500 B 200 TF 16 TW 10""",
                """FRAMESECTION "FT" MATERIAL "A992Fy50" SHAPE "Filled Steel Tube" D 500 B 300 TF 20 TW 20 R 30 FILLMATERIAL "4000Psi" """,
                """FRAMESECTION "FT1" MATERIAL "A992Fy50" SHAPE "Filled Steel Tube" D 350 B 300 TF 12 TW 12 FILLMATERIAL "4000Psi" """,
                """FRAMESECTION "FP" MATERIAL "A992Fy50" SHAPE "Filled Steel Pipe" D 450 T 16.1 FILLMATERIAL "4000Psi" """,
                """FRAMESECTION "ER" MATERIAL "A992Fy50" SHAPE "Concrete Encasement Rectangle" D 900 B 450 ENCASEMENTMATERIAL "4000Psi" """,
                """FRAMESECTION "EC" MATERIAL "A992Fy50" SHAPE "Concrete Encasement Circle" D 700 ENCASEMENTMATERIAL "4000Psi" """,
                """FRAMESECTION "BX" MATERIAL "4000Psi" SHAPE "Concrete Box" D 820 B 620 TF 130 TW 140""",
                """FRAMESECTION "XX" MATERIAL "4000Psi" SHAPE "Concrete Cross" D 830 B 730 TF 230 TW 240""",
                """FRAMESECTION "PP" MATERIAL "4000Psi" SHAPE "Concrete Pipe" D 810 T 120""",
                """FRAMESECTION "PL" MATERIAL "A992Fy50" SHAPE "Steel Plate" D 430 B 19""",
                """FRAMESECTION "PI" MATERIAL "4000Psi" SHAPE "Precast I" B1 300 B2 400 B3 150 B4 0 D1 900 D2 150 D3 75 D4 0 D5 100 D6 150""",
                """FRAMESECTION "CC" MATERIAL "A992Fy50" SHAPE "Cold Formed C" D 200 B 70 T 2 RAD 4 LIP 15 MIRROR2 "Yes" """,
                """FRAMESECTION "CC3" MATERIAL "A992Fy50" SHAPE "Cold Formed C" D 150 B 50 T 1.5 RAD 3""",
                """FRAMESECTION "CZ" MATERIAL "A992Fy50" SHAPE "Cold Formed Z" D 200 B 70 T 2 RAD 4 LIP 15 ANG 90""",
                """FRAMESECTION "CH" MATERIAL "A992Fy50" SHAPE "Cold Formed Hat" D 200 B 70 T 2 RAD 4 LIP 15""",
                """FRAMESECTION "BR" MATERIAL "A992Fy50" SHAPE "Buckling Restrained Brace" D 200 B 200""",
                """FRAMESECTION "SJ" MATERIAL "A992Fy50" SHAPE "Standard Joist Section" JOISTSHAPE "USER" """,
                """FRAMESECTION "CV" MATERIAL "4000Psi" SHAPE "BU I Cover Plate" """,
                """FRAMESECTION "CA" MATERIAL "4000Psi" SHAPE "Steel Castellated" """,
                """FRAMESECTION "CE" MATERIAL "4000Psi" SHAPE "Steel Cellular" """,
                """FRAMESECTION "ER" EMBEDDEDSECTION "RI" """, """FRAMESECTION "EC" EMBEDDEDSECTION "RI" """,
                """BUILTUPISECTION "CV" ISECTION "RI" """, """BUILTUPISECTION "CV" TOPPLATEMATERIAL "A992Fy50" TOPPLATEWIDTH 220 TOPPLATETHICK 12""",
                """CASTELLATEDSECTION "CA" TOPROOTSECTION "RI" BOTTOMROOTSECTION "RI" HOLESPACING 600 HOLEWIDTH 200 HOLEHEIGHT 300""",
                """CELLULARSECTION "CE" TOPROOTSECTION "RI" BOTTOMROOTSECTION "RI" HOLESPACING 600 HOLEWIDTH 350 HOLEHEIGHT 350""",
            ];
            string[] joists = ["""JOISTSECTION "SJ" DESIGNTYPE "Standard" DEPTH 500 UNITWT 0.15 ANALYSISI33 50000000"""];
            string[] braces = ["""BRBSECTION "BR" BRBWEIGHT 5000 AREAYIELDINGCORE 3000 STIFFNESSELASTICSEGMENT 400000 LENGTHYIELDINGCORE 4267.2 LENGTHELASTICSEGMENT 1441.3484""", """BRBSECTION "BR" INELASTICDATATYPE "Default" """];
            var text = Blank + "\n\n$ FRAME SECTIONS\n" + string.Join("\n", frames) + "\n\n$ USER STEEL JOIST SECTIONS\n" + string.Join("\n", joists) + "\n\n$ BUCKLING RESTRAINED BRACE SECTIONS\n" + string.Join("\n", braces) + "\n";
            var m = E2kReader.Read(text);
            m.Target = "etabs";
            string Form(string section, string field) => PropertyDefs.FrameExtras(m.FrameSections.Find(f => f.Name == section)!).GetValueOrDefault(field) ?? "";
            Check(Form("ER", "EmbedISect") == "RI" && Form("FT", "CornerRad") == "30" && Form("CV", "IsTopPlate") == "Yes" && Form("CV", "IsBotPlate") == "No" && Form("CV", "TPWidth") == "220" && Form("CE", "HoleDiameter") == "350"
                && Form("SJ", "Depth") == "500" && Form("BR", "AreaYC") == "3000" && Form("CC", "MirrorAbt2") == "Yes" && Form("PI", "D6") == "150", "the forms have the values: " + string.Join(" | ", m.FrameSections.Select(f => f.Name + " " + string.Join(",", PropertyDefs.FrameExtras(f)))));
            static string One(string line) => string.Join(' ', E2kText.Tokenize(line));
            foreach (var whole in new[] { E2kWriter.Write(m), E2kWriter.Write(E2kReader.Read(E2kWriter.Write(m))) })
            {
                var lines = whole.Split('\n').Select(One).ToList();
                foreach (var line in frames.Concat(joists).Concat(braces).Select(One)) Check(lines.Count(l => l == line) == 1, $"{lines.Count(l => l == line)} times: {line}");
                Check(lines.IndexOf(One(frames[^1])) < lines.IndexOf(One(joists[0])) && lines.IndexOf(One(joists[0])) < lines.IndexOf(One(braces[0])), "the order of the blocks");
            }
            // One made in the Engine says the same words, and a changed one its new size.
            Define(new OfflineEtabs(m));
            m.FrameSections.Find(f => f.Name == "CC")!.Tables!["Cold Formed C"][0]["LipDepth"] = "20";
            var made = E2kWriter.Write(m).Split('\n').Select(One).ToList();
            Check(made.Contains(One("""FRAMESECTION "S-CC" MATERIAL "A992Fy50" SHAPE "Cold Formed C" D 200 B 70 T 2 RAD 4 LIP 15""")) && made.Contains(One("""CELLULARSECTION "S-CELL" TOPROOTSECTION "S-I" BOTTOMROOTSECTION "S-I" HOLESPACING 400 HOLEWIDTH 300 HOLEHEIGHT 300"""))
                && made.Contains(One("""FRAMESECTION "CC" MATERIAL "A992Fy50" SHAPE "Cold Formed C" D 200 B 70 T 2 RAD 4 LIP 20 MIRROR2 "Yes" """)), "made in the Engine: " + string.Join(" / ", made.Where(l => l.Contains("\"S-CC\"") || l.Contains("\"S-CELL\"") || l.Contains("\"CC\""))));
        });

        yield return ("composite columns: the Run has ETABS work out their torsion itself, by a plain section's row sent back as it is (NPZ10)", () =>
        {
            var m = E2kReader.Read(Blank);
            m.Target = "etabs";
            var engine = new OfflineEtabs(m);
            EtabsDesignAtRun.NeverCameBack.Clear();
            var link = DispatchProxy.Create<ICsiLink, StuckOn>();
            var stuck = (StuckOn)(object)link;
            stuck.Table = "none";
            const string plain = "Frame Section Property Definitions - Concrete Rectangular";
            stuck.Names = [new TableName(plain, plain, false)];
            ShapeTables Tables() { var t = new ShapeTables([new(plain, "Section", "C1", "", new() { ["Material"] = "C30", ["t3"] = "500" })]); t.Rows[plain] = [new() { ["Name"] = "C1", ["Material"] = "C30", ["t3"] = "500" }]; return t; }
            var api = Tables(); stuck.Api = api;
            Check(EtabsDesignAtRun.PutInto(link, engine.Model).Count == 0 && api.Applies == 0, "a model without such a section is left alone");
            Ok(engine, "define_frame_shape", new { name = "FP", shape = "Filled Steel Pipe", material = Steel, extras = new { t3 = "300", tw = "10", FillMat = Concrete } });
            Check(EdbSave.WorkedOutClose(engine.Model) is ["FP"], "the section is one of them");
            // A plain size too, only where the rules do not give ETABS's own values.
            var plainly = E2kReader.Read(Blank);
            plainly.Units = new CsiProMax.Model.Units { Force = "N", Length = "MM", Temperature = "C" };
            FrameSection Sized(string name, string shape, string sizes) { var f = new FrameSection { Name = name }; f.Lines.Add([.. E2kText.Tokenize($"MATERIAL \"{Steel}\" SHAPE \"{shape}\" {sizes}")]); return f; }
            plainly.FrameSections.AddRange([Sized("I1", "Steel I/Wide Flange", "D 400 B 200 TF 15 TW 10"), Sized("I2", "Steel I/Wide Flange", "D 300 B 200 TF 10 TW 199"), Sized("T1", "Concrete Trapezoid", "D 600 B 400 BB 300"), Sized("T2", "Concrete Trapezoid", "D 500 B 300 BB 301")]);
            Check(EdbSave.WorkedOutClose(plainly) is ["I2", "T2"], string.Join(", ", EdbSave.WorkedOutClose(plainly)));
            var said = new List<string>();
            var report = EtabsDesignAtRun.PutInto(link, engine.Model, said.Add);
            Check(api.Applies == 1 && api.Rows[plain] is [{ } row] && row["t3"] == "500" && said.Count == 1, "one plain row, as it was");
            Check(report.Count == 1 && report[0].Contains("section FP itself") && report[0].Contains("FP by 2%"), string.Join(" | ", report));
            stuck.Api = api = Tables(); api.Refuses = plain;
            report = EtabsDesignAtRun.PutInto(link, engine.Model);
            Check(report.Count == 1 && report[0].Contains("did not work") && report[0].Contains("FP"), string.Join(" | ", report));
        });

        yield return ("section shapes no save shows: the Run puts them all into ETABS with one apply, and only one it did not take goes in again on its own", () =>
        {
            var m = E2kReader.Read(Blank);
            m.Target = "etabs";
            var engine = new OfflineEtabs(m);
            Define(engine); FrameStandIns.Composites(engine.Model, ownRecords: false); // as for a file with no concrete section
            EtabsDesignAtRun.NeverCameBack.Clear();
            engine.Model.FrameSections.Find(f => f.Name == "S-SJ")!.Lines.Add([.. PropertyDefs.FrameModifiers.SelectMany(k => new[] { k, "1" })]);
            var rows = DesignKept.Rows(engine.Model);
            Check(rows.Find(r => r.Name == "S-SJ")!.Values.GetValueOrDefault("AMod") == "1", "the joist has modifiers");
            var link = DispatchProxy.Create<ICsiLink, StuckOn>();
            var stuck = (StuckOn)(object)link;
            stuck.Names = [.. rows.Select(r => r.Table).Distinct().Select(t => new TableName(t, t, false))];
            stuck.Table = "none";
            var api = new ShapeTables(rows); stuck.Api = api;
            var said = new List<string>();
            var report = EtabsDesignAtRun.PutInto(link, engine.Model, said.Add);
            Check(api.Applies == 1 && said.Count == 1 && said[0].Contains("S-SJ") && said[0].Contains("S-BRB"), $"{api.Applies} applies: " + string.Join(" | ", said.Concat(report)));
            Check(api.Rows.Count == rows.Count && report.Count == 1 && !report[0].Contains("did not take"), string.Join(" | ", report));
            // The joist's word in ETABS's table, and the castellated beam's hole that the table does not read back.
            Check(api.Rows[FrameTableShapes.Table("Standard Joist Section")!][0]["DesignType"] == "Standard", "the joist's design type");
            Check(EtabsDesignAtRun.NotTaken(new(FrameTableShapes.Table("Steel Castellated")!, "Section", "S-CAST", "", new() { ["HoleSpacing"] = "400", ["HoleWidth"] = "150", ["TopRootISection"] = "S-I" }), new() { ["Name"] = "S-CAST" }, []).Count > 2, "a castellated beam that is not there at all is not taken");

            // Modifiers of the user's that the joist's table cannot take are named; the joist still goes in.
            engine.Model.FrameSections.Find(f => f.Name == "S-SJ")!.Lines[^1] = ["AMOD", "0.5", "JMOD", "1"];
            stuck.Api = api = new ShapeTables(rows);
            report = EtabsDesignAtRun.PutInto(link, engine.Model);
            Check(api.Applies == 1 && api.Rows.Count == rows.Count && report.Count == 2 && report[1].Contains("not take 1 design setting,") && report[1].Contains("section S-SJ AMod 0.5"), string.Join(" | ", report));

            engine.Model.FrameSections.Find(f => f.Name == "S-SJ")!.Lines.RemoveAt(engine.Model.FrameSections.Find(f => f.Name == "S-SJ")!.Lines.Count - 1);

            // One apply for all is refused by one table: each goes in on its own, and that one is named.
            stuck.Api = api = new ShapeTables(rows) { Refuses = FrameTableShapes.Table("Buckling Restrained Brace")! };
            said.Clear();
            report = EtabsDesignAtRun.PutInto(link, engine.Model, said.Add);
            Check(api.Rows.Count == rows.Count - 1 && report.Count == 2 && report[1].Contains("section S-COVER ISection S-I") && !report[1].Contains("S-SJ") && report[1].Contains("not this one"), string.Join(" | ", report));
            Check(said.Exists(l => l.Contains("section S-COVER into ETABS (" + api.Refuses)), "its own line: " + string.Join(" | ", said));

            const string log = "Table name:  FRAME SECTION PROPERTY DEFINITIONS - BUCKLING RESTRAINED BRACE Record:  1 The UserInElast field was not found; default values will be used | Table name:  FRAME SECTION PROPERTY DEFINITIONS - BUCKLING RESTRAINED BRACE Record:  1 The FDType field was not found; default values will be used";
            Check(EditableTables.OnlyFieldsIgnored(log, 2) && !EditableTables.OnlyFieldsIgnored(log, 3) && !EditableTables.OnlyFieldsIgnored(log + " record skipped", 2), "a field left at its default is not a refusal");
        });

        yield return ("section shapes no save shows: saved into the .EDB, read back, resized and deleted (real file)", () =>
        {
            if (Environment.GetEnvironmentVariable("CPM_COMMANDS_MODEL") is not { Length: > 0 } file) return;
            var copy = Path.Combine(Path.GetTempPath(), $"cpm-shapes-{Guid.NewGuid():N}.EDB");
            File.Copy(file, copy);
            try
            {
                OfflineEtabs Open() => new(ProgramModelOpen.ReadItself(copy)!.Model, copy);
                var link = Open();
                Define(link);
                Ok(link, "define_frame_shape", new { name = "S-GEN", shape = "General", material = Steel, extras = new { t3 = "300", t2 = "300", Area = "9000", As2 = "5000", As3 = "5000", I33 = "90000000", I22 = "80000000", J = "1000000", S33Pos = "600000", S33Neg = "600000", S22Pos = "500000", S22Neg = "500000", R33 = "100", R22 = "94", Z33 = "700000", Z22 = "600000" } });
                Check(link.SaveIntoOpenedFile() is not null, "saved");
                Same(link.Model, "after the save");
                link = Open();
                Same(link.Model, "opened again");
                Check(link.Model.FrameSections.Find(f => f.Name == "S-GEN") is { Shape: "General" } g && PropertyDefs.FrameExtras(g)["Area"] == "9000", "the General section");
                Ok(link, "define_frame_shape", new { name = "S-CROSS", was = "S-CROSS", shape = "Concrete Cross", material = Concrete, extras = new { t3 = "700", t2 = "500", tf = "200", tw = "150" } });
                Ok(link, "define_frame_shape", new { name = "S-CC", was = "S-CC", shape = "Cold Formed C", material = Steel, extras = new { t3 = "220", t2 = "70", tw = "2", Radius = "4", LipDepth = "15" } });
                Ok(link, "delete_definition", new { kind = "frame_section", name = "S-PLATE" });
                link.SaveIntoOpenedFile();
                link = Open();
                Check(PropertyDefs.FrameExtras(link.Model.FrameSections.Find(f => f.Name == "S-CROSS")!)["t3"] == "700" && PropertyDefs.FrameExtras(link.Model.FrameSections.Find(f => f.Name == "S-CC")!)["t3"] == "220", "the new sizes");
                Check(!link.Model.FrameSections.Exists(f => f.Name == "S-PLATE") && !ProjectInformation.LogLines(link.Model).Exists(l => l.Contains("S-PLATE")), "the deleted one and its line are gone");
                Check(!ProjectInformation.Log(link.Model).Contains("S-CROSS"), "the Engine's log form does not show the lines");

                // The composite columns are ETABS's own shapes in the file: one changed, the steel inside two changed, and that steel not deleted.
                string Shapes() => string.Join(" ", new[] { "S-TUBE", "S-FPIPE", "S-ENCR", "S-ENCC" }.Select(n => EdbModel.Read(ProgramFile.Read(copy)).FrameSections.Find(f => f.Name == n)?.Shape));
                Check(Shapes() == "Filled Steel Tube Filled Steel Pipe Concrete Encasement Rectangle Concrete Encasement Circle", "in the file: " + Shapes());
                double Area(string n) => ProgramModel.Open(ProgramFile.Read(copy)).Section(2).Field("FrameSections")!.Items!.First(f => f.Field("Name")!.Text == n).Items![33].Double;
                var (tube, round) = (Area("S-TUBE"), Area("S-ENCC"));
                Ok(link, "define_frame_shape", new { name = "S-TUBE", was = "S-TUBE", shape = "Filled Steel Tube", material = Steel, extras = new { t3 = "350", t2 = "250", tf = "10", tw = "12", FillMat = Concrete } });
                Ok(link, "define_frame_shape", new { name = "S-I", was = "S-I", shape = "Steel I/Wide Flange", material = Steel, dims = new { D = 400, B = 200, TF = 20, TW = 10 } });
                link.SaveIntoOpenedFile();
                Check(Area("S-TUBE") > tube * 1.05 && Area("S-ENCC") > round * 1.01, $"the areas follow the new sizes: {tube} to {Area("S-TUBE")}, {round} to {Area("S-ENCC")}");
                link = Open();
                Check(PropertyDefs.FrameExtras(link.Model.FrameSections.Find(f => f.Name == "S-ENCC")!)["EmbedISect"] == "S-I", "the steel in it");
                link.Model.FrameSections.RemoveAll(f => f.Name is "S-I" or "S-COVER" or "S-CAST" or "S-CELL" or "S-CJ");
                var output = copy + ".2.EDB";
                var refused = EdbSave.Save(copy, link.Model, output);
                Check(!refused.Written && refused.Refused.Any(r => r.Contains("S-I")), "the steel inside is not deleted: " + string.Join("; ", refused.Refused.Concat(refused.Edits)));

                // A file an Engine of 0.4.128 to 0.4.130 saved has the drawn parts: the next save gives it the shapes.
                link = Open();
                FrameStandIns.Composites(link.Model, ownRecords: false);
                var no = new List<string>();
                var old = FrameStandIns.Into(link.Model, [], no);
                try
                {
                    var drawn = EdbSave.Save(copy, old, output);
                    Check(drawn.Written, "drawn parts: " + string.Join("; ", drawn.Refused.Concat(no)));
                    File.Copy(output, copy, true);
                    Check(Shapes() == "SD Section SD Section SD Section SD Section", "drawn: " + Shapes());
                    link = Open();
                    Check(link.Model.FrameSections.Find(f => f.Name == "S-ENCR")!.Shape == "Concrete Encasement Rectangle", "the shape comes back");
                    var again = EdbSave.Save(copy, link.Model, output);
                    Check(again.Written && again.Refused.Count == 0, "the shapes in their place: " + string.Join("; ", again.Refused));
                    File.Copy(output, copy, true);
                    Check(Shapes() == "Filled Steel Tube Filled Steel Pipe Concrete Encasement Rectangle Concrete Encasement Circle", "after it: " + Shapes());
                }
                finally { File.Delete(output); }
            }
            finally { File.Delete(copy); }
        });
    }

    /// <summary>A program that stands still at one table, or whose link says it did (Says).</summary>
    public class StuckOn : DispatchProxy
    {
        public string Table = "";
        public bool Says;
        public object? Api;
        public IReadOnlyList<TableName> Names = [];
        public readonly ManualResetEventSlim Free = new();

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (method!.Name == "get_Program") return CsiProgram.Etabs;
            if (method.Name == "Tables") return Names;
            if (args is [string what, ..] && what.Contains($"'{Table}'", StringComparison.Ordinal))
            {
                if (Says) throw new EtabsException("ETABS did not come back.") { NoAnswer = true };
                Free.Wait();
            }
            if (method.Name == "Raw" && Api is not null) return ((Func<dynamic, object?>)args![1]!)(Api);
            throw new EtabsException("not in this test");
        }
    }
}

/// <summary>ETABS's table calls for the section shapes: rows wait until one apply puts them all in, or none when one is refused.</summary>
public sealed class ShapeTables(List<DesignKept.Row> rows)
{
    public string Refuses = "";
    public int Applies;
    public readonly Dictionary<string, List<Dictionary<string, string>>> Rows = [];
    readonly Dictionary<string, List<Dictionary<string, string>>> staged = [];
    // ETABS 23.2's joist table has no property modifiers.
    string[] Of(string key) => ["Name", .. rows.Where(r => r.Table == key).SelectMany(r => r.Values.Keys).Distinct().Where(k => !key.EndsWith("Steel Joist") || !k.EndsWith("Mod")).Where(k => k != "SketchType")];
    public ShapeTables DatabaseTables => this;
    public ShapeTables PropFrame => this;
    /// <summary>The torsion constant is 2% more once the sections have been worked out again.</summary>
    public int GetSectProps(string name, ref double a, ref double as2, ref double as3, ref double j, ref double i22, ref double i33, ref double s22, ref double s33, ref double z22, ref double z33, ref double r22, ref double r33)
    { j = Applies > 0 ? 102 : 100; return 0; }
    public int GetAllFieldsInTable(string key, ref int version, ref int n, ref string[] keys, ref string[] names, ref string[] about, ref string[] units, ref bool[] importable)
    { keys = names = about = Of(key); units = [.. keys.Select(_ => "")]; importable = [.. keys.Select(_ => true)]; n = keys.Length; return 0; }
    public int GetTableForEditingArray(string key, string group, ref int version, ref string[] fields, ref int records, ref string[] data)
    {
        var f = fields = Of(key); var has = Rows.GetValueOrDefault(key) ?? [];
        // As ETABS 23.2 does: the castellated beam's hole does not read back.
        records = has.Count; data = [.. has.SelectMany(r => f.Select(k => key.EndsWith("Castellated") && k is "HoleWidth" or "HoleHeight" ? "0" : r.GetValueOrDefault(k) ?? ""))];
        return 0;
    }
    public int SetTableForEditingArray(string key, ref int version, ref string[] fields, int records, ref string[] data)
    { var f = fields; staged[key] = [.. data.Chunk(f.Length).Select(c => f.Zip(c).ToDictionary(x => x.First, x => x.Second))]; return 0; }
    public int ApplyEditedTables(bool fill, ref int fatal, ref int errors, ref int warnings, ref int info, ref string log)
    {
        Applies++;
        if (Refuses == "every" || staged.ContainsKey(Refuses)) { errors = 1; log = "not this one; record skipped"; return 1; }
        foreach (var (k, v) in staged) if (v.Count > 0) Rows[k] = v;
        return 0;
    }
    public int CancelTableEditing() { staged.Clear(); return 0; }
}
