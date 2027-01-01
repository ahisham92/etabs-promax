using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>What ETABS 23.2 Ultimate showed on 2026-12-31 of the edits no save had shown until then (docs/NOT-PROVEN.md), and
/// the faults found while its files were made.</summary>
static class EtabsProof1231Tests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static Dictionary<string, string> WallSections(ProgramModel m) => m.Section(8).All("WallSection").ToDictionary(
                s => $"{s.Items![4].Number} {s.Items[5].Number} {s.Items[7].Number}",
                s => string.Join(" ", s.Items!.Skip(1).Take(28).Select((v, i) => $"{i + 1}:" + string.Join(",", (v.Items ?? [v]).Select(x => x.Kind == RecordLayouts.Kind.Double ? (x.Double + 0.0).ToString("G6", System.Globalization.CultureInfo.InvariantCulture).Replace("-0,", "0,") is var d && d == "-0" ? "0" : d : x.Number.ToString())))));

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("etabs proof 1231: a concrete made a steel starts at a steel's own curve, not at the concrete's Mander one", () =>
        {
            var m = new StructuralModel();
            var concrete = new Dictionary<string, double> { ["E"] = 3e7, ["U"] = 0.2, ["WEIGHTPERVOLUME"] = 25, ["FC"] = 30000, ["STRAINATFC"] = 0.0022 };
            PropertyDefs.SetMaterial(m, "M1", null, "Concrete", null, concrete, new Dictionary<string, string> { ["SSTYPE"] = "Mander" });
            Check(m.Materials[0].Get("SSTYPE") == "Mander" && m.Materials[0].Number("STRAINATFC") == 0.0022, "the concrete's own curve");
            PropertyDefs.SetMaterial(m, "M1", "M1", "Steel", null, new Dictionary<string, double> { ["E"] = 2.1e8, ["U"] = 0.3, ["WEIGHTPERVOLUME"] = 77, ["FY"] = 355000, ["FU"] = 510000 }, new Dictionary<string, string>());
            var steel = m.Materials[0];
            Check(m.Materials.Count == 1 && steel.Get("SSTYPE") == "Simple" && steel.Get("HYSTYPE") == "Kinematic" && steel.Get("STRAINATFC") is null, $"{steel.Get("SSTYPE")} {steel.Get("HYSTYPE")}");
        });
        yield return ("etabs proof 1231: a null line goes with the only story it stands on, and stays while another has it", () =>
        {
            var m = new StructuralModel();
            m.UnparsedLines["LINE CONNECTIVITIES"] = ["  LINE  \"LR1\"  LINE  \"1\"  \"2\"  0", "  LINE  \"LR2\"  LINE  \"3\"  \"4\"  0"];
            m.LineAssigns.Add(new LineAssign { Label = "LR2", Story = "Story1" });
            SlabDefs.DropNullLines(m);
            Check(m.UnparsedLines["LINE CONNECTIVITIES"] is [var left] && left.Contains("LR2"), string.Join(" | ", m.UnparsedLines["LINE CONNECTIVITIES"]));
        });
        yield return ("etabs proof 1231: the .e2k says the masses, partial fixity, offsets, limits, meshing and edge releases of the forms' rows in ETABS's words", () =>
        {
            static Dictionary<string, List<Dictionary<string, string>>> T(params (string Table, (string, string)[] Row)[] rows) =>
                rows.GroupBy(r => r.Table).ToDictionary(g => g.Key, g => g.Select(r => r.Row.ToDictionary(x => x.Item1, x => x.Item2)).ToList());
            var m = new StructuralModel();
            LineAssign F(string label, params (string, (string, string)[])[] rows) => new() { Label = label, Story = "Story1", Section = "S", Tables = T(rows), Extra = [["MAXSTASPC", "500", "AUTOMESH", "\"YES\"", "MESHATINTERSECTIONS", "\"YES\""]] };
            m.LineAssigns.AddRange([
                F("B31", ("Frame Assignments - Additional Mass", [("AddedMass", "5.000000000000001E-05")]), ("Frame Assignments - Material Overwrites", [("Material", "4000Psi")])),
                F("B15", ("Frame Assignments - Frame Auto Mesh Options", [("AtIntJoints", "No"), ("AtIntersect", "No"), ("AutoMesh", "Yes"), ("MinNumber", "Yes"), ("NumSegments", "3")])),
                F("B25", ("Frame Assignments - Insertion Point", [("OffsetCSys", "Local"), ("XI", "31"), ("ZJ", "42.99999999999999"), ("Mirror3", "Yes")])),
                F("B27", ("Frame Assignments - Releases and Partial Fixity", [("M3ISpring", "51000000.000000015"), ("M3JSpring", "52000000")])),
                F("C12", ("Frame Assignments - Tension and Compression Limits", [("IncludeTens", "Yes"), ("TensLimit", "33000"), ("IncludeComp", "Yes"), ("CompLimit", "-44000.00000000001")])),
            ]);
            m.AreaAssigns.Add(new AreaAssign { Label = "F10", Story = "Story1", Section = "S", Extra = [["OBJMESHTYPE", "\"DEFAULT\"", "CARDINALPOINT", "\"MIDDLE\""]], Tables = T(
                ("Area Assignments - Additional Mass", [("AddedMass", "2E-08")]), ("Area Assignments - Edge Releases", [("EdgeNumber", "4"), ("RBending", "Yes"), ("SBending", "44000"), ("RInShear", "Yes")]),
                ("Area Assignments - Thickness Overwrites", [("PointNumber", "1"), ("Thickness", "301")])) });
            m.PointAssigns.Add(new PointAssign { Point = "10", Story = "Story1", Restraint = "UX UY", Tables = T(("Joint Assignments - Additional Mass", [("MassXY", "1.5")])) });
            m.LoadCases.Add(new LoadCase { Name = "TH", Lines = [["TYPE", "\"Linear Direct History\"", "INITCOND", "\"PRESET\""]] });
            m.HingesOfFile = new([("H1", null)], [], m.Units.Force, m.Units.Length);
            m.Points.Add(new PlanPoint { Name = "10", X = 0, Y = 0 });
            m.LoneJointsForText = [("151", "  POINT  \"151\"  7000  1000", "  POINTASSIGN  \"151\"  \"Base\"  RESTRAINT  \"UX\"  USERJOINT  \"Yes\"")];
            var left = new List<string>();
            var text = System.Text.RegularExpressions.Regex.Replace(CsiProMax.E2k.E2kWriter.Write(m, null, left).Replace("\r", ""), " +", " ");
            // Each line as ETABS 23.2 wrote it for the same choice (AS1a, AS1c, S00002).
            foreach (var line in (string[])[
                "LINEASSIGN \"B31\" \"Story1\" SECTION \"S\" MAXSTASPC 500 MASS 0.00005 AUTOMESH \"YES\" MESHATINTERSECTIONS \"YES\" MATERIALOVERWRITE \"4000Psi\"",
                "LINEASSIGN \"B15\" \"Story1\" SECTION \"S\" MAXSTASPC 500 AUTOMESH \"YES\" MESHATJOINTS \"NO\" MESHMINSEGMENTS \"YES\" MINMESHSEGMENTS 3",
                "LINEASSIGN \"B25\" \"Story1\" OFFSETXI 31 OFFSETZJ 43 OFFSETSYS LOCAL", "MIRROR3 \"Yes\" MAXSTASPC", "LINEASSIGN \"B27\" \"Story1\" PARFIXM3I 51000000 PARFIXM3J 52000000",
                "LIMITTENSION 33000 LIMITCOMPRESSION -44000 AUTOMESH", "MASS 0.00000002 OBJMESHTYPE", "AREAEDGERELEASE \"F10\" \"Story1\" 4 INPLANE\n", "AREAEDGERELEASE \"F10\" \"Story1\" 4 MOMENT 44000\n",
                "POINTASSIGN \"10\" \"Story1\" RESTRAINT \"UX UY\" MASSUXUY 1.5", "TYPE \"Linear Direct Integration History\"" ])
                Check(text.Contains(line), line + " is not in\n" + string.Join("\n", text.Split('\n').Where(l => l.Contains("ASSIGN") || l.Contains("EDGE") || l.Contains("LOADCASE"))));
            Check(left.Count == 2 && text.Contains("POINT \"151\" 7000 1000") && text.Contains("\"151\" \"Base\" RESTRAINT \"UX\"") && left.Exists(l => l.Contains("F10") && l.Contains("Thickness 301")) && left.Exists(l => l.Contains("H1")), string.Join(" | ", left));
            Check(CsiProMax.E2k.E2kReader.Read(CsiProMax.E2k.E2kWriter.Write(m, null, [])).LoadCases[0].Lines[0][1] == "\"Linear Direct History\"", "the case read back in the Engine's words");
        });
        yield return ("etabs proof 1231: what only the exported .e2k needs is put on the file's own lines: a changed line, a word instead of another, lines after it and lines at the end of a heading", () =>
        {
            var m = new StructuralModel();
            m.LineAssigns.Add(new LineAssign { Label = "B1", Story = "Story1", Section = "S" });
            m.Passthrough.Add(new() { Heading = "LINK PROPERTIES", After = "", Lines = ["  LINKPROP  \"K1\"  TYPE \"LINEAR\"", "  LINKPROP  \"K1\"  DOF \"U1\"  KE 5", "  LINKPROP  \"K2\"  DOF \"U1\"  KE 5"] });
            m.TextChanges = [
                new("LINKPROP", "K1", "DOF", "U1", Set: [("KE", "7"), ("CE", "2")]),
                new("$ LINE ASSIGNS", "", After: ["  LINEASSIGN  \"B1\"  \"Story1\"  NUMBEROPENINGS 1"]),
            ];
            var text = System.Text.RegularExpressions.Regex.Replace(CsiProMax.E2k.E2kWriter.Write(m, null, []).Replace("\r", ""), " +", " ");
            Check(text.Contains("LINKPROP \"K1\" DOF \"U1\" KE 7 CE 2"), text);
            Check(text.Contains("LINKPROP \"K2\" DOF \"U1\" KE 5\n") && text.Contains("LINKPROP \"K1\" TYPE \"LINEAR\"\n"), text);
            Check(text.IndexOf("NUMBEROPENINGS 1") > text.IndexOf("$ LINE ASSIGNS") && text.IndexOf("NUMBEROPENINGS 1") > text.IndexOf("SECTION \"S\""), text);
            Check(!System.Text.Json.JsonSerializer.Serialize(m).Contains("NUMBEROPENINGS"), "the words of the .e2k went into the saved model");
        });
        yield return ("etabs proof 1231: concrete shell overwrites go to the .e2k by the area's own label, the design section and the layers in ETABS's words", () =>
        {
            var m = new StructuralModel { Target = "etabs" };
            m.AreaAssigns.Add(new AreaAssign { Label = "F7", Story = "Story1", Section = "S", Tables = new() { ["Concrete Shell Overwrites - Eurocode 2-2004"] = [new() { ["DesignSect"] = "Slab1", ["LongBarLayer"] = "1", ["CShrDes"] = "No" }] } });
            var left = new List<string>();
            var text = System.Text.RegularExpressions.Regex.Replace(CsiProMax.E2k.E2kWriter.Write(m, null, left).Replace("\r", ""), " +", " ");
            Check(left.Count == 0, string.Join(" | ", left));
            foreach (var words in new[] { "SECTION \"Slab1\"", "NUMBERREBARLAYERS 1", "CONSIDERSHEARDESIGN \"NO\"" })
                Check(text.Split('\n').Any(l => l.Contains("CONCRETESHELLDATA \"F7\" \"Story1\"") && l.Contains(words)), words + " is not in\n" + text);
        });
        // Set CPM_ETABS_PAIRS to a folder of ETABS 23.2's own X.EDB and X.e2k of the same model (tonight/etabs-pairs-1231).
        var pairs = Environment.GetEnvironmentVariable("CPM_ETABS_PAIRS") ?? "";
        yield return ("etabs proof 1231: the .e2k exported from ETABS's own .EDB leaves out no word of ETABS's own .e2k but the ones known (CPM_ETABS_PAIRS)", () =>
        {
            if (!Directory.Exists(pairs)) { Console.Write("(no folder) "); return; }
            // ETABS's text says these otherwise than its own .EDB, or works them out itself.
            string[] known = ["DLDEFLECTIONLIMITABS", "SLDEFLECTIONLIMITABS", "LLDEFLECTIONLIMITABS", "TLDEFLECTIONLIMITABS", "TLMCDEFLECTIONLIMITABS", "P065", "Q168", "CPLATEPRESENT", "CPLATEWIDTH", "CPLATETHICK", "CPLATEFY", "NEFFBEAMS", "ADDLDEADLOAD", "ADDLLIVELOAD", "CRITICALSECT", "COUNTRY", "COUNTRY23", "DUCTILITY", "PHI-VS", "NONE", "NTCGAMMAS08", "NTCGAMMAC08", "PHICONCCSA", "PHISTEELCSA",
                "MIN%COMPOSITE", "MAX%COMPOSITE", "DLLIMITABS", "SDLLLLIMITABS", "LLLIMITABS", "TLLIMITABS", "CAMBERLIMITABS", "DESIGNCHECK", "STRANDAREA", "COVERTYPE", "DESIGN", "IGNOREPT"];
            static Dictionary<string, HashSet<string>> Words(string text)
            {
                var to = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
                foreach (var line in text.Split('\n'))
                    if (CsiProMax.E2k.E2kText.Tokenize(line.Trim()) is { Count: > 2 } t && t[0] is "FRAMESECTION" or "CONCRETESECTION" or "LINKPROP" or "WALLPROP" or "MATERIAL" or "GROUP" or "HINGE" or "FUNCTION" or "LOADCASE" or "STEELPREFERENCE" or "CONCRETEPREFERENCE"
                        or "COMPOSITEPREFERENCE" or "WALLPREFERENCE" or "STEELDATA" or "CONCRETEDATA" or "COMPOSITEDATA" or "SPANDRELDATA" or "PIERDATA")
                    {
                        var i = 1;
                        while (i < t.Count && t[i].StartsWith('"')) i++;
                        if (!to.TryGetValue(string.Join(" ", t.Take(i)), out var set)) to[string.Join(" ", t.Take(i))] = set = [];
                        foreach (var w in t.Skip(i)) if (char.IsLetter(w[0])) set.Add(w);
                    }
                return to;
            }
            var wrong = new List<string>();
            foreach (var edb in Directory.GetFiles(pairs, "*.EDB"))
            {
                if (!File.Exists(Path.ChangeExtension(edb, ".e2k"))) continue;
                var text = CsiProMax.E2k.E2kWriter.Write(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(edb)!.Model, null, []);
                var ours = Words(text);
                // ETABS draws the grids' dimension lines itself: a second set of them is not written.
                if (text.Split("DIMLINE").Length > File.ReadAllText(Path.ChangeExtension(edb, ".e2k")).Split("DIMLINE").Length) wrong.Add($"{Path.GetFileName(edb)}: dimension lines");
                foreach (var (what, words) in Words(File.ReadAllText(Path.ChangeExtension(edb, ".e2k"))))
                    if (words.Where(w => !known.Contains(w) && !w.StartsWith("P060.48") && !ours.GetValueOrDefault(what, []).Contains(w)).ToList() is { Count: > 0 } gone) wrong.Add($"{Path.GetFileName(edb)}: {what} {string.Join(" ", gone)}");
            }
            Check(wrong.Count == 0, $"{wrong.Count}: " + string.Join("\n", wrong.Take(20)));
        });
        yield return ("etabs proof 1231: new walls of three corners and with a sloped top or bottom are ETABS's own in size, place, axes and corners (CPM_ETABS_WALLS)", () =>
        {
            // J0.EDB is the model before the seven walls of W0.EDB.
            var walls = Environment.GetEnvironmentVariable("CPM_ETABS_WALLS") ?? "";
            if (!File.Exists(Path.Combine(walls, "J0.EDB"))) { Console.Write("(no folder) "); return; }
            var to = Path.Combine(Path.GetTempPath(), "cpm-walls-" + Guid.NewGuid().ToString("N")[..8] + ".EDB");
            try
            {
                var theirs = Path.Combine(walls, "W0.EDB");
                var r = EdbSave.Save(Path.Combine(walls, "J0.EDB"), EdbSave.Open(theirs), to);
                Check(r.Written && r.Refused.Count == 0, string.Join("; ", r.Refused));
                // Where a wall's corners start is the only thing that may differ: the numbers of its joints, and the list each edge is in.
                static List<string> Of(string file)
                {
                    static string N(Value v) => v.Double.ToString("G7", System.Globalization.CultureInfo.InvariantCulture).Replace("-0", "0");
                    return [.. ProgramModel.Open(file).Section(4).All("Shell").Where(s => int.Parse(s.Field("Name")!.Text) >= 13).Select(s => $"{s.Field("Name")!.Text}: {s.Field("NumPoints")!.Number} corners, kind {s.Field("Kind")!.Number}, "
                        + string.Join(" ", s.Items!.Skip(20).Take(1).Concat(s.Items!.Skip(22).Take(5)).Select(v => v.Items is { } l ? string.Join(",", l.Select(x => x.Double == 0 ? "0" : N(x))) : N(v))))];
                }
                var (ours, own) = (Of(to), Of(theirs));
                Check(ours.Count == 7 && ours.SequenceEqual(own), "ETABS " + string.Join(" / ", own.Except(ours)) + "\nEngine " + string.Join(" / ", ours.Except(own)));
            }
            finally { File.Delete(to); }
        });
        // Ahmed 2027-01-01: "everything ETABS does we do". A wall that leans by a little was known from J05 (0.06 mm); these lean by 300 to 600 mm of 4 m.
        yield return ("etabs proof 1231: the first overwrites of piers whose walls lean have ETABS's own sections (CPM_ETABS_LEAN)", () =>
        {
            // Set CPM_ETABS_LEAN to the folder of LEAN0.EDB (walls of six labels) and LEAN1.EDB (their first overwrites set in ETABS 23.2).
            var lean = Environment.GetEnvironmentVariable("CPM_ETABS_LEAN") ?? "";
            if (!File.Exists(Path.Combine(lean, "LEAN1.EDB"))) { Console.Write("(no folder) "); return; }
            var model = ProgramModel.Open(Path.Combine(lean, "LEAN0.EDB"));
            var edits = new EdbEdits(model);
            // The pier itself: given to the two walls ETABS gave one, and to none of the five that lean out of their plane
            string Said(string wall, string pier) { try { edits.SetAreaPier(wall, pier); return ""; } catch (Exception e) { return e.Message; } }
            foreach (var (wall, pier) in new[] { ("13", "WA"), ("17", "WE") }) Check(Said(wall, pier) == "", $"{wall}: {Said(wall, pier)}");
            foreach (var wall in new[] { "14", "15", "16", "18", "19" }) Check(Said(wall, "WB").Contains("leans out of its own plane"), $"{wall}: {Said(wall, "WB")}");
            // ETABS took all six labels, and its own file and .e2k hold a pier only on a wall that stands upright or leans in its own plane: WA, and the upright one of WE's
            // two. A wall that leans out of its plane is given none, whatever is asked
            foreach (var pier in new[] { "WA", "WE" }) edits.SetWallOverwrites(true, "L1", pier, new Dictionary<string, string?> { ["LLRF"] = "0.8" });
            var (ours, theirs) = (WallSections(ProgramModel.Open(ProgramFile.Read(model.Write()))), WallSections(ProgramModel.Open(Path.Combine(lean, "LEAN1.EDB"))));
            // Only the two that are made here: the walls with a section before keep it as it was, with the views it stood in (ten flags ETABS set back to 0 as it applied its table)
            foreach (var old in WallSections(ProgramModel.Open(Path.Combine(lean, "LEAN0.EDB"))).Keys) ours.Remove(old);
            Check(ours.Count == 2, $"{ours.Count} sections");
            foreach (var (label, section) in ours) Check(theirs.GetValueOrDefault(label) == section, $"{label}\n  ETABS  {theirs.GetValueOrDefault(label)}\n  Engine {section}");
        });
        yield return ("etabs proof 1231: the first overwrites of piers and spandrels on walls with a sloped top or bottom or three corners have ETABS's own sections (CPM_ETABS_WALLS)", () =>
        {
            // Set CPM_ETABS_WALLS to the folder of ER's W1.EDB (seven such walls with their labels) and W2.EDB (their design tables worked out by ETABS 23.2).
            var walls = Environment.GetEnvironmentVariable("CPM_ETABS_WALLS") ?? "";
            if (!File.Exists(Path.Combine(walls, "W2.EDB"))) { Console.Write("(no folder) "); return; }
            var model = ProgramModel.Open(Path.Combine(walls, "W1.EDB"));
            var edits = new EdbEdits(model);
            for (var k = 1; k <= 5; k++) edits.SetWallOverwrites(true, "L1", "WP" + k, new Dictionary<string, string?> { ["LLRF"] = "0.8" });
            for (var k = 1; k <= 2; k++) edits.SetWallOverwrites(false, "L1", "WS" + k, new Dictionary<string, string?> { ["LLRF"] = "0.8" });
            var (ours, theirs) = (WallSections(ProgramModel.Open(ProgramFile.Read(model.Write()))), WallSections(ProgramModel.Open(Path.Combine(walls, "W2.EDB"))));
            Check(ours.Count >= 7, $"{ours.Count} sections");
            foreach (var (label, section) in ours) Check(theirs.GetValueOrDefault(label) == section, $"{label}\n  ETABS  {theirs.GetValueOrDefault(label)}\n  Engine {section}");
        });
        yield return ("etabs proof 1231: a load case another starts from is deleted, the later cases keep theirs, and a nonlinear case without loads is saved (CPM_ETABS_PAIRS)", () =>
        {
            var f = Path.Combine(pairs, "CG-back.EDB");
            if (!File.Exists(f)) { Console.Write("(no file) "); return; }
            StructuralModel Own(string path) => CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(path)!.Model;
            StructuralModel Saved(string from, StructuralModel m, string to)
            {
                var saved = EdbSave.Save(from, m, to);
                Check(saved.Written && saved.Refused.Count == 0, string.Join("; ", saved.Refused));
                return Own(to);
            }
            string One = Path.Combine(Path.GetTempPath(), "cpm-start-" + Guid.NewGuid().ToString("N")[..8] + ".EDB"), Two = One[..^4] + "b.EDB";
            string Start(StructuralModel m, string name) => string.Join(" ", m.LoadCases.First(c => c.Name == name).Lines.Select(l => string.Join(" ", l)));
            try
            {
                var m = Own(f);
                LoadCase Nl(string name, string start) => new() { Name = name, Lines = [["TYPE", "\"Nonlinear Static\"", "INITCOND", start]] };
                m.LoadCases.AddRange([Nl("CPM-N1", "\"PRESET\""), Nl("CPM-N2", "\"PRESET\""), Nl("CPM-N3", "\"CPM-N2\"")]);
                var back = Saved(f, m, One);
                Check(Start(back, "CPM-N3").Contains("CPM-N2"), Start(back, "CPM-N3"));
                back.LoadCases.RemoveAll(c => c.Name == "CPM-N1");
                var kept = Saved(One, back, Two);
                Check(Start(kept, "CPM-N3").Contains("CPM-N2"), "the case it starts from moved: " + Start(kept, "CPM-N3"));
            }
            finally { File.Delete(One); File.Delete(Two); }
        });
        // Q12 (ETABS 23.2, 2026-12-31): five steel I sizes, each with a fillet of its own.
        if (Environment.GetEnvironmentVariable("CPM_ETABS_FILLETS") is { Length: > 0 } filletFile)
            yield return ("etabs proof 1231: a steel I given the fillet ETABS gave it has ETABS's own section values (CPM_ETABS_FILLETS)", () =>
            {
                static List<Value> Sections(ProgramModel m) => [.. m.Section(2).Field("FrameSections")!.Items!.Where(x => x.Class == "FrameSection" && x.Items![8].Number == 1 && x.Items[20].Double > 0 && x.Field("Name")!.Text!.StartsWith("QI", StringComparison.Ordinal))]; // a library size has its table's values
                var model = ProgramModel.Open(filletFile);
                var theirs = Sections(ProgramModel.Open(filletFile));
                Check(theirs.Count > 0, "no steel I with a fillet in the file");
                var off = new List<string>();
                foreach (var f in theirs)
                {
                    double V(int k) => f.Items![k].Double;
                    var name = f.Field("Name")!.Text!;
                    new EdbEdits(model).SetSteelFillet(name, V(12), V(13), V(14), V(15), V(20));
                    var ours = Sections(model).Single(x => x.Field("Name")!.Text == name).Items!;
                    foreach (var (k, limit) in new[] { (33, 1e-6), (34, 1e-6), (35, 0.013), (36, 1e-6), (37, 1e-6), (39, 0.012), (40, 0.017), (41, 1e-6), (43, 1e-6), (45, 1e-6), (46, 1e-6), (47, 1e-6), (48, 1e-6) })
                        if (Math.Abs(ours[k].Double / V(k) - 1) > limit) off.Add($"{name} field {k}: {ours[k].Double} against ETABS's {V(k)}"); // ETABS itself
                }
                Check(off.Count == 0, string.Join(" | ", off));
            });
        // F16: eleven steel connection preferences typed in ETABS 23.2's form (2026-12-31), against F08, the file before it.
        if (Environment.GetEnvironmentVariable("CPM_STORY_KEEP") is { Length: > 0 } forms && File.Exists(Path.Combine(forms, "F16.EDB")))
            yield return ("etabs proof 1231: steel connection preferences typed in ETABS's form, read and written at the same places (F16)", () =>
            {
                (string Group, string Item, double Mm)[] typed =
                [
                    ("Beam-Beam|Partial Depth", "Bolt Spacing, S", 85), ("Beam-Beam|Partial Depth", "Weld Thickness, [1/16]D", 120), ("Beam-Beam|Partial Depth", "Plate Thickness, T", 12),
                    ("Beam-Column|Beam Column Shear Major Axis", "Bolt Column Gap, g", 90), ("Beam-Column|Beam Column Shear Major Axis", "Bolt Spacing, S", 80),
                    ("Beam-Column|Beam Column Shear Major Axis", "Weld Thickness, [1/16]D", 130), ("Beam-Column|Beam Column Shear Major Axis", "Plate Thickness, T", 15),
                    ("Column-Footing", "Plate Thickness, T", 30), ("Column-Footing", "Offset, a", 60), ("Column-Footing", "Bolts Clearance, c", 45), ("Column-Footing", "Weld Thickness, [1/16]D", 175),
                ];
                var (model, theirs) = (ProgramModel.Open(ProgramFile.Read(Path.Combine(forms, "F08.EDB"))), ProgramModel.Open(ProgramFile.Read(Path.Combine(forms, "F16.EDB"))));
                var e = new EdbEdits(model);
                foreach (var (group, item, mm) in typed)
                {
                    var value = CsiProMax.E2k.E2kText.Number(Math.Round(mm / (item.StartsWith("Weld") ? 25 : 25.4), 9));
                    Check(!EdbEdits.ConnectionHolds(model, group, item, value, 0.001) && EdbEdits.ConnectionHolds(theirs, group, item, value, 0.001), $"{group} {item} is not {mm} in ETABS's file only"); // ETABS itself
                    e.SetConnectionPreference(group, item, value, 0.001);
                }
                static string Block(ProgramModel m) => string.Join("\n", m.Section(10).Field("AutoDB")!.Field("Model")!.Items!.Select((v, i) => Guid.TryParse(v.Text, out _) || v.Text?.Contains("DateCreated") == true ? "" : $"{i} {v.Kind} {v.Text} {v.Number} {v.Double:R}"));
                var off = Block(model).Split('\n').Except(Block(theirs).Split('\n')).ToList();
                Check(off.Count == 0, "the preferences differ: " + string.Join(" | ", off.Take(10)));
            });
        // A folder of files ETABS 23.2 saved one after another, each after one more edit of its own (the NPZ scripts of 2026-12-31).
        var steps = Environment.GetEnvironmentVariable("CPM_ETABS_STEPS") ?? "";
        foreach (var file in Directory.Exists(steps) ? Directory.GetFiles(steps, "*.EDB").Order(StringComparer.Ordinal).Skip(1).ToArray() : [])
            yield return ($"etabs proof 1231: step {Path.GetFileNameWithoutExtension(file)} of ETABS's own, saved by the Engine onto the file before it, reads the same (CPM_ETABS_STEPS)", () =>
            {
                var before = Directory.GetFiles(steps, "*.EDB").Order(StringComparer.Ordinal).TakeWhile(f => f != file).Last();
                var to = Path.Combine(Path.GetTempPath(), "cpm-step-" + Guid.NewGuid().ToString("N")[..8] + ".EDB");
                try
                {
                    // A drawn section with nothing drawn in it (SDL and SDLC of F15) is nothing to save.
                    var target = EdbSave.Open(file);
                    var blank = target.FrameSections.Where(f => f.Shape == "SD Section" && SectionDesigner.Lines(target, f.Name).Count == 0).Select(f => f.Name).ToHashSet();
                    target.FrameSections.RemoveAll(f => blank.Contains(f.Name));
                    var saved = EdbSave.Save(before, target, to);
                    Check(saved.Written && saved.Refused.Count == 0, "refused: " + string.Join("; ", saved.Refused));
                    static HashSet<string> Text(string f) => [.. CsiProMax.E2k.E2kWriter.Write(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(f)!.Model, null, [])
                        .Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != '$')
                        // Words the Engine's model does not follow and only the exported text says (FileWordsText): a material's notes, a steel I's fillet, an Italian steel frame's kw.
                        .Select(l => System.Text.RegularExpressions.Regex.Replace(l, l.StartsWith("MATERIAL ") ? " +NOTES +\"[^\"]*\"" : l.StartsWith("FRAMESECTION ") && l.Contains("Steel I/Wide Flange") ? " +R +[-0-9.E+]+$" : l.StartsWith("STEELDATA ") ? " +kw +[-0-9.E+]+" : "$^", ""))
                        .Select(l => string.Join(" ", CsiProMax.E2k.E2kText.Tokenize(l).Select(w => CsiProMax.E2k.E2kText.TryNumber(w, out var v) ? v.ToString("G9", System.Globalization.CultureInfo.InvariantCulture) : w)))];
                    var (ours, theirs) = (Text(to), Text(file));
                    theirs.RemoveWhere(l => (l.StartsWith("FRAMESECTION ") || l.StartsWith("CONCRETESECTION ")) && blank.Contains(CsiProMax.E2k.E2kText.Unquote(CsiProMax.E2k.E2kText.Tokenize(l)[1])));
                    // A pattern made through ETABS's API without its load case (U16c, U24): the Engine gives a new pattern its case, as
                    // ETABS's own Define > Load Patterns form does.
                    var noCase = theirs.Where(l => l.StartsWith("LOADPATTERN ")).Select(l => CsiProMax.E2k.E2kText.Tokenize(l)[1]).Where(p => !theirs.Any(l => l.StartsWith($"LOADCASE {p} "))).ToList();
                    ours.RemoveWhere(l => noCase.Exists(p => l.StartsWith($"LOADCASE {p} ")));
                    var wrong = theirs.Except(ours).Take(6).Select(l => "ETABS: " + l).Concat(ours.Except(theirs).Where(l => l is not ("PIERNAME \"P1\"" or "SPANDRELNAME \"S1\"" or "DIAPHRAGM \"D1\" TYPE RIGID")).Take(6).Select(l => "Engine: " + l)).ToList();
                    Check(wrong.Count == 0, string.Join("\n", wrong));
                    // What has no word in the text: slab ribs, and the colours of soil profiles, column footings and springs (NPZ12).
                    static HashSet<string> Rows(string f)
                    {
                        var m = EdbSave.Open(f);
                        static string Row(Dictionary<string, string> r) => string.Join("|", r.Where(kv => kv.Value.Length > 0).OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + (CsiProMax.E2k.E2kText.TryNumber(kv.Value, out var v) ? v.ToString("G9", System.Globalization.CultureInfo.InvariantCulture) : kv.Value)));
                        return [.. m.AreaAssigns.Where(x => x.Tables?.ContainsKey(SafeKept.RibTable) == true).Select(x => $"rib {x.Label}@{x.Story} {Row(x.Tables![SafeKept.RibTable][0])}"),
                            .. (m.WorkPlanes ?? []).Select(w => $"plane {w.Name} {string.Join(" / ", w.Points.Select(p => string.Join(",", p.Select(CsiProMax.E2k.E2kText.Number))))}"),
                            .. new[] { DefineTables.SoilProfiles, DefineTables.ColumnFootings, StructureExtras.SpringTable("point") }.SelectMany(t => (m.DefinitionTables?.GetValueOrDefault(t) ?? []).Select(r => t + " " + Row(r)))];
                    }
                    var (rowsOurs, rowsTheirs) = (Rows(to), Rows(file));
                    // A number read a byte beside its place is an absurd one, and the same absurd one on both sides.
                    Check(EdbSave.Open(file).AreaAssigns.SelectMany(x => x.Tables?.GetValueOrDefault(SafeKept.RibTable) ?? []).SelectMany(r => r.Values).All(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture) is 0 or (> 1e-6 and < 1e7) or (> -1e7 and < -1e-6)), "a rib location read from the wrong place");
                    Check(rowsOurs.SetEquals(rowsTheirs), "rows: ETABS " + string.Join(" / ", rowsTheirs.Except(rowsOurs)) + " ours " + string.Join(" / ", rowsOurs.Except(rowsTheirs)));
                }
                finally { File.Delete(to); }
            });
        yield return ("etabs proof 1231: a floor's bar material alone gives the whole design line of ETABS's text, a wall's own none", () =>
        {
            var m = new StructuralModel();
            m.Areas.AddRange([new AreaObject { Label = "F1", Kind = AreaKind.Floor }, new AreaObject { Label = "W1", Kind = AreaKind.Wall }]);
            foreach (var label in new[] { "F1", "W1" })
                m.AreaAssigns.Add(new AreaAssign { Label = label, Story = "Story2", Tables = new() { [ProgramForms.SlabOverwrites] = [new() { ["RebarMat"] = "RREB" }] } });
            var lines = CsiProMax.E2k.E2kWriter.Write(m, null, []).Split('\n').Where(l => l.Contains("SLABFEMDESIGNOVERWRITES")).Select(l => string.Join(" ", CsiProMax.E2k.E2kText.Tokenize(l))).ToList();
            Check(lines is ["SLABFEMDESIGNOVERWRITES \"F1\" \"Story2\" REBARMAT \"RREB\" COVERTYPE \"Preferences\" RLLF 1 DESIGN \"Yes\" IGNOREPT \"No\""], string.Join(" | ", lines));
        });
        yield return ("etabs proof 1231: a floor's concrete shell design section and layers are written, read back and taken off (CPM_ETABS_PAIRS)", () =>
        {
            var f = Path.Combine(pairs, "UL3-section-layers.EDB");
            if (!File.Exists(f)) { Console.Write("(no file) "); return; }
            StructuralModel Own(string path) => CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(path)!.Model;
            string Said(StructuralModel m) => string.Join(";", m.AreaAssigns.SelectMany(a => (a.Tables ?? []).Where(t => t.Key.StartsWith(AssignTables.ShellOverwrites)).Select(t => $"{a.Label}:{t.Value[0].GetValueOrDefault("DesignSect")}/{t.Value[0].GetValueOrDefault("LongBarLayer")}")));
            var m = Own(f);
            Check(Said(m).Length > 0, "no shell overwrites read");
            var row = m.AreaAssigns.SelectMany(a => a.Tables ?? []).First(t => t.Key.StartsWith(AssignTables.ShellOverwrites) && t.Value[0].ContainsKey("DesignSect")).Value[0];
            var other = m.ShellSections.First(p => p.Name != row["DesignSect"]).Name;
            (row["DesignSect"], row["LongBarLayer"]) = (other, "Two");
            var want = Said(m);
            var to = Path.Combine(Path.GetTempPath(), "cpm-shell-" + Guid.NewGuid().ToString("N")[..8] + ".EDB");
            try
            {
                var saved = EdbSave.Save(f, m, to);
                Check(saved.Written && saved.Refused.Count == 0, string.Join("; ", saved.Refused));
                Check(Said(Own(to)).Replace("/2", "/Two") == want.Replace("/2", "/Two"), $"{Said(Own(to))}, not {want}");
            }
            finally { File.Delete(to); }
        });
        yield return ("etabs proof 1231: ETABS's own .EDB and .e2k of the same model say the same frames, floors and nonlinear cases (CPM_AS1)", () =>
        {
            // Set CPM_AS1 to a folder with AS1a.EDB and AS1a.e2k of the PC's captures (GAPS, 2026-12-23).
            if (Environment.GetEnvironmentVariable("CPM_AS1") is not { Length: > 0 } folder || !File.Exists(Path.Combine(folder, "AS1a.EDB"))) { Console.WriteLine("  (skipped: CPM_AS1 is not set)"); return; }
            var m = EdbSave.Open(Path.Combine(folder, "AS1a.EDB"));
            m.OpenedFrom ??= new() { Path = Path.Combine(folder, "AS1a.EDB") };
            var bare = E(CsiProMax.E2k.E2kWriter.Write(m, null, [])); var own = E(File.ReadAllText(Path.Combine(folder, "AS1a.e2k")));
            static HashSet<string> E(string text) => text.Split('\n').Select(l => CsiProMax.E2k.E2kText.Tokenize(l.Trim())).Where(t => t.Count > 3 && t[0] is "POINT" or "POINTASSIGN" or "LINEASSIGN" or "AREAASSIGN" or "AREAEDGERELEASE" || t.Contains("LOADCONTROL") || t.Contains("\"Linear Direct Integration History\""))
                .Select(t => string.Join(" ", t.Select(w => double.TryParse(w, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d.ToString("G6", System.Globalization.CultureInfo.InvariantCulture) : w).Order(StringComparer.Ordinal))).ToHashSet();
            var differ = own.Except(bare).Concat(bare.Except(own)).ToList();
            Check(own.Count > 100 && differ.Count == 0, $"{own.Count} lines, {differ.Count} differ: " + string.Join("\n", differ.Take(8)));
        });
        yield return ("etabs proof 1231: notes, a fillet, a trapezoid's bars and the lateral targets of an .EDB are in the export only", () =>
        {
            var m = new StructuralModel { Target = "etabs" };
            m.Materials.Add(new Material { Name = "S355", Lines = [["TYPE", "\"Steel\""]] });
            m.FrameSections.Add(new FrameSection { Name = "W", Lines = [["MATERIAL", "\"S355\"", "SHAPE", "\"Steel I/Wide Flange\""]] });
            m.FrameSections.Add(new FrameSection { Name = "TR", Lines = [["MATERIAL", "\"S355\"", "SHAPE", "\"Concrete Trapezoid\""]] });
            m.Passthrough.Add(new RawSection { Heading = "STEEL DESIGN PREFERENCES", After = "FRAME SECTIONS", Lines = ["  STEELPREFERENCE  SRLIMIT 0.93"] });
            m.WordsOfDefinitions = [("MATERIAL", "S355", "NOTES", "\"mill\""), ("FRAMESECTION", "W", "R", "12"), ("FRAMESECTION", "W", "NOTES", "\"field\""), ("FRAMESECTION", "TR", "R", "9")];
            m.BarsForText = [("TR", "  CONCRETESECTION  \"TR\"  COVER 40"), ("GONE", "  CONCRETESECTION  \"GONE\"  COVER 40")];
            (m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))[DefineTables.PeriodTargets] = [new() { ["ModalCase"] = "Modal", ["ModeNum"] = "1", ["TargetPeriod"] = "0.75" }, new() { ["ModalCase"] = "M2", ["Active"] = "No" }];
            var left = new List<string>();
            var text = CsiProMax.E2k.E2kWriter.Write(m, null, left);
            Check(text.Contains("R 12  NOTES \"field\"") && !text.Contains("R 9") && text.Split('\n').Count(l => l.Contains("NOTES \"mill\"")) == 1, text);
            Check(text.Contains("$ CONCRETE SECTIONS\r\n  CONCRETESECTION  \"TR\"  COVER 40") && !text.Contains("GONE"), text);
            Check(text.Contains("SRLIMIT 0.93\r\n  LATERALOPTIMIZATION  MODECASE \"Modal\"  MODE 1  PERIOD 0.75\r\n") && left.Exists(l => l.Contains("M2")), text + string.Join("|", left));
            Check(!CsiProMax.E2k.E2kWriter.Write(m).Contains("NOTES"), "a save's comparison sees the notes");
        });
        yield return ("etabs proof 1231: an Italian steel frame's kw is in the export only, on its line or on one of its own, and named with no such section", () =>
        {
            StructuralModel Make(params string[] lines)
            {
                var m = new StructuralModel { Target = "etabs" };
                foreach (var l in new[] { "B1", "B2" }) m.LineAssigns.Add(new LineAssign { Label = l, Story = "Story1" });
                m.Passthrough.Add(new RawSection { Heading = "STEEL DESIGN PREFERENCES", After = "FRAME SECTIONS", Lines = ["  STEELPREFERENCE  CODE \"Italian NTC 2018\""] });
                if (lines.Length > 0) m.Passthrough.Add(new RawSection { Heading = "STEEL DESIGN OVERWRITES", After = "STEEL DESIGN PREFERENCES", Lines = [.. lines] });
                m.WordsOfDefinitions = [("STEELDATA", "B1\nStory1", "kw", "0.61"), ("STEELDATA", "B2\nStory1", "kw", "0.62"), ("STEELDATA", "GONE\nStory1", "kw", "0.63")];
                return m;
            }
            var left = new List<string>();
            var text = CsiProMax.E2k.E2kWriter.Write(Make("  STEELDATA  \"B1\"  \"Story1\"  Mcr 5"), null, left);
            Check(text.Contains("\"B1\"  \"Story1\"  Mcr 5  kw 0.61\r\n  STEELDATA  \"B2\"  \"Story1\"  kw  0.62") && !text.Contains("0.63") && !left.Exists(l => l.Contains("kw")), text + string.Join("|", left));
            left.Clear();
            text = CsiProMax.E2k.E2kWriter.Write(Make(), null, left);
            Check(!text.Contains("kw") && left.Count(l => l.Contains("overwrite kw")) == 2, text + string.Join("|", left));
        });
        yield return ("etabs proof 1231: a user hinge of an .EDB is in ETABS's own words in the .e2k, and what has no word is named", () =>
        {
            // ETABS's own records of the app's list (Seeds/records-etabs.txt), one of each kind.
            var layouts = CsiProMax.ProgramFiles.RecordLayouts.Shipped("ETABS");
            var records = File.ReadLines(Path.Combine(SourceText.Root(), "src/CsiProMax.Core/Seeds/records-etabs.txt")).Where(l => l.StartsWith("HingeProperty@3 ", StringComparison.Ordinal)).Select(l => l.Split(' ', 3))
                .ToDictionary(p => p[1], p => layouts.ReadRecord(Convert.FromHexString(p[2].Trim())));
            var texts = records.ToDictionary(r => r.Key, r => string.Join("\n", EdbHingeText.Lines(_ => "C30", r.Value) ?? []));
            foreach (var (key, line) in new[]
            {
                ("6", "BEHAVIOR \"Deformation Controlled\"  DOF \"M3\"  TYPE \"Moment-Rotation\""), ("6", "\"-E\"  "), ("6", "IO "), ("13", "DOF \"Parametric Concrete PM2M3\"  TYPE \"Moment-Rotation\""), ("13", "CYCLICDEGRADATIONTYPE \"None\""),
                ("14", "USEYIELDDEFORMATIONASSF \"Yes\""), ("FC-M3", "BEHAVIOR \"Force Controlled\"  DOF \"M3\"  SYMMETRIC \"Yes\"  FCPROPORTIONP"), ("FC-PMM", "CAPACITYFACTOR"), ("interacting-9", "ACCEPTANCE 1 "), ("interacting-7", "FORCES "),
                ("12", "DOF \"FiberPM3\"  FROMSECTION \"No\""), ("11", "MATERIAL \"C30\"  SSCURVE \" \"") })
                Check(texts[key].Contains(line), $"{key}: {line} is not in\n{texts[key]}");
            var degrading = records["1"].Clone();
            degrading.Field("Nonlinear")!.Field("Hysteresis")!.Items![11].Bytes = [0, 0, 0, 0, 99, 0, 0, 0]; // a type no list of ETABS's has (Takeda has its words since H1 to H3 of 2026-12-31)
            Check(EdbHingeText.Lines(_ => null, degrading) is null, "a hinge with an unknown word is written");

            var m = new StructuralModel { Target = "etabs" };
            m.HingesOfFile = new([("A", ["  HINGE \"A\"  DOF \"P\"  "]), ("B", null), ("C", ["  HINGE \"C\"  DOF \"P\"  "])], ["frame B1 at Story1"], m.Units.Force, m.Units.Length);
            (m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))["Hinge Definitions - Axial P"] = [new() { ["Name"] = "C" }];
            var left = new List<string>();
            var text = CsiProMax.E2k.E2kWriter.Write(m, null, left);
            Check(text.Contains("$ FRAME HINGE PROPERTIES\r\n  HINGE \"A\"") && !text.Contains("HINGE \"C\""), text);
            Check(string.Join("|", left) == "hinges of frame B1 at Story1|hinge property B|hinge property C", string.Join("|", left));
            m.Units.Length = "MM";
            CsiProMax.E2k.E2kWriter.Write(m, null, left = []);
            Check(left.Contains("hinge property A"), "a hinge in other units than the model's is not named");
        });
        yield return ("etabs proof 1231: ETABS's own hinges and our text of them say the same (CPM_HINGES)", () =>
        {
            // Set CPM_HINGES to a folder with GP9a to GP9f, .EDB and .e2k, of the PC's captures (GAPS, 2026-12-23).
            if (Environment.GetEnvironmentVariable("CPM_HINGES") is not { Length: > 0 } folder) { Console.WriteLine("  (skipped: CPM_HINGES is not set)"); return; }
            static List<List<string>> Of(string text) => text.Split('\n').Select(l => CsiProMax.E2k.E2kText.Tokenize(l.Trim()).ToList()).Where(t => t.Count > 2 && t[0] == "HINGE").ToList();
            static bool Same(string a, string b) => a == b || double.TryParse(a, System.Globalization.CultureInfo.InvariantCulture, out var x) && double.TryParse(b, System.Globalization.CultureInfo.InvariantCulture, out var y) && Math.Abs(x - y) <= 1e-6 * Math.Max(Math.Abs(x), Math.Abs(y)) + 1e-12;
            var (lines, wrong) = (0, new List<string>());
            foreach (var file in Directory.GetFiles(folder, "*.EDB").Order(StringComparer.Ordinal))
            {
                var left = new List<string>();
                List<List<string>> ours = Of(CsiProMax.E2k.E2kWriter.Write(EdbSave.Open(file), null, left)), theirs = Of(File.ReadAllText(Path.ChangeExtension(file, ".e2k")));
                lines += theirs.Count;
                wrong.AddRange(left.Where(l => l.Contains("hinge")).Select(l => Path.GetFileName(file) + " left out: " + l));
                for (var i = 0; i < Math.Max(ours.Count, theirs.Count); i++)
                {
                    var (a, b) = (ours.ElementAtOrDefault(i) ?? [], theirs.ElementAtOrDefault(i) ?? []);
                    if (a.Count != b.Count || !a.Zip(b).All(p => Same(p.First, p.Second))) wrong.Add($"{Path.GetFileName(file)}\n   ours   {string.Join(" ", a)}\n   ETABS  {string.Join(" ", b)}");
                }
            }
            Console.WriteLine($"  {lines} lines of ETABS's, {wrong.Count} differ");
            Check(lines > 100 && wrong.Count == 0, string.Join("\n", wrong.Take(12)));
        });
        yield return ("etabs proof 1231: the three texts of each level are counted, added and dropped at their place", () =>
        {
            byte[] T(string t) => [(byte)t.Length, .. System.Text.Encoding.ASCII.GetBytes(t)];
            byte[] own = [.. T("{ \"$type\": \"A\" }"), .. T("{}"), .. T("{}"), 0, 0, 0, 0];
            byte[] bytes = [0, 0, 0, 0, 0, .. T("~NothingString~"), .. own];
            Check(LevelTexts.Starts(bytes, 2) is [0, 3, 21] && LevelTexts.Starts(bytes, 1) is null && LevelTexts.Starts(bytes, 3) is null, "the levels are not counted");
            var starts = LevelTexts.Starts(bytes, 2)!;
            var added = LevelTexts.Add(bytes, starts, 1);
            Check(LevelTexts.Starts(added, 3) is [0, 3, 6, 24], "a level between is not added");
            Check(LevelTexts.Starts(LevelTexts.Add(bytes, starts, 2), 3) is [0, 3, 21, 24], "a level on top is not added");
            Check(LevelTexts.Drop(added, LevelTexts.Starts(added, 3)!, 1).SequenceEqual(bytes), "a level added and deleted does not leave the bytes as they were");
        });
        yield return ("etabs proof 1231: a story added or deleted takes its three level texts along, or ETABS refuses the file", () =>
        {
            byte[] Edited(byte[] file, Action<EdbEdits> edit) { var m = ProgramModel.Open(ProgramFile.Read(file)); edit(new EdbEdits(m)); return m.Write(); }
            // How many bytes stand before the program's own design texts, and the tower's levels.
            (int Before, long Levels) Notes(byte[] file)
            {
                var m = ProgramModel.Open(ProgramFile.Read(file));
                var bytes = m.Section(10).All("AutoDeskModel").First().Items![^1].Bytes;
                var brace = Array.IndexOf(bytes, (byte)'{');
                var size = brace; while (size > 0 && bytes[size - 1] != 0) size--;
                return (size, m.Section(1).All("Tower").Single().Items![6].Number);
            }
            // A real file, as no ETABS one is in the repository: CPM_COMMANDS_MODEL or the small model.
            var file = new[] { Environment.GetEnvironmentVariable("CPM_COMMANDS_MODEL") ?? "", "/tmp/models/etabs-small-00-base.EDB" }.FirstOrDefault(File.Exists);
            if (file is null) return;
            var blank = File.ReadAllBytes(file);
            var (before, levels) = Notes(blank);
            Check(before == 3 * levels, $"the file holds {before} bytes for {levels} levels");
            var top = Edited(blank, e => e.InsertStory("CPM-T", 3, null));
            Check(Notes(top) == (before + 3, levels + 1), $"on top: {Notes(top)}");
            var between = Edited(top, e => e.InsertStory("CPM-M", 3, ProgramModel.Open(ProgramFile.Read(blank)).Section(1).All("Tower").Single().Items![10].Items![0].Field("Name")!.Text));
            Check(Notes(between) == (before + 6, levels + 2), $"between: {Notes(between)}");
            var gone = Edited(between, e => e.DeleteStory("CPM-M"));
            Check(Notes(gone) == (before + 3, levels + 1), $"deleted: {Notes(gone)}");
        });
    }
}
