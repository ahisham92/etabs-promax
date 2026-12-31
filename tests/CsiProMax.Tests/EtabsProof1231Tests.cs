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
