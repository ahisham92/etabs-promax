using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>What ETABS 23.2 Ultimate showed on 2026-12-31 of the edits no save had shown until then (docs/NOT-PROVEN.md), and
/// the faults found while its files were made.</summary>
static class EtabsProof1231Tests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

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
            m.HingesNotRead = ["H1"];
            m.JointsNotRead = ["151 at Base"];
            m.WordsForText = [("B31", "Story1", "RIGIDZONE", "0.6"), ("F10", "Story1", "ADDRESTRAINT", "\"No\"")];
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
            Check(left.Count == 3 && left.Exists(l => l.StartsWith("1 joint with a support") && l.Contains("151 at Base")) && left.Exists(l => l.Contains("F10") && l.Contains("Thickness 301")) && left.Exists(l => l.Contains("H1")), string.Join(" | ", left));
            Check(text.Split('\n').Any(l => l.Contains("\"B31\"") && l.Contains("RIGIDZONE 0.6")) && text.Split('\n').Any(l => l.Contains("\"F10\"") && l.Contains("ADDRESTRAINT \"No\"")), "the .EDB's own words are not in the export");
            Check(!CsiProMax.E2k.E2kWriter.Write(m).Contains("RIGIDZONE 0.6"), "a save's comparison sees words the Engine does not follow");
            Check(CsiProMax.E2k.E2kReader.Read(CsiProMax.E2k.E2kWriter.Write(m, null, [])).LoadCases[0].Lines[0][1] == "\"Linear Direct History\"", "the case read back in the Engine's words");
        });
        yield return ("etabs proof 1231: ETABS's own .EDB and .e2k of the same model say the same frames, floors and nonlinear cases (CPM_AS1)", () =>
        {
            // Set CPM_AS1 to a folder with AS1a.EDB and AS1a.e2k of the PC's captures (GAPS, 2026-12-23).
            if (Environment.GetEnvironmentVariable("CPM_AS1") is not { Length: > 0 } folder || !File.Exists(Path.Combine(folder, "AS1a.EDB"))) { Console.WriteLine("  (skipped: CPM_AS1 is not set)"); return; }
            var m = EdbSave.Open(Path.Combine(folder, "AS1a.EDB"));
            m.OpenedFrom ??= new() { Path = Path.Combine(folder, "AS1a.EDB") };
            var bare = E(CsiProMax.E2k.E2kWriter.Write(m, null, [])); var own = E(File.ReadAllText(Path.Combine(folder, "AS1a.e2k")));
            static HashSet<string> E(string text) => text.Split('\n').Select(l => CsiProMax.E2k.E2kText.Tokenize(l.Trim())).Where(t => t.Count > 3 && t[0] is "LINEASSIGN" or "AREAASSIGN" or "AREAEDGERELEASE" || t.Contains("LOADCONTROL"))
                .Select(t => string.Join(" ", t.Select(w => double.TryParse(w, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d.ToString("G6", System.Globalization.CultureInfo.InvariantCulture) : w).Order(StringComparer.Ordinal))).ToHashSet();
            var differ = own.Except(bare).Concat(bare.Except(own)).ToList();
            Check(own.Count > 100 && differ.Count == 0, $"{own.Count} lines, {differ.Count} differ: " + string.Join("\n", differ.Take(8)));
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
