using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>A group, a pier, a spandrel and a diaphragm deleted while the model uses them, written into ETABS's own .EDB in one save with
/// everything that was on them, and a wall put under the composite wall code (Ahmed 2026-12-24: "fix the gaps close them").
/// They need a model of ours with walls and floors (the run copy); CPM_COMMANDS_MODEL names another.</summary>
static class EdbInUseDeleteTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static JsonNodeLike Run(OfflineEtabs e, string tool, object args) => new(HandModel.Tools[tool].Run(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, e)?.ToJsonString() ?? "");

    readonly record struct JsonNodeLike(string Text);

    static OfflineEtabs Open(string path) => new(ProgramModelOpen.ReadItself(path)!.Model);

    static StructuralModel Save(string from, StructuralModel m, string to)
    {
        var r = EdbSave.Save(from, m, to);
        Check(r.Written && r.Refused.Count == 0, "refused: " + string.Join(" | ", r.Refused));
        return Open(to).Model;
    }

    /// <summary>Prepares a model and saves it, makes the change, saves it again, and gives the model read back to the check.</summary>
    static void Case(string source, Action<OfflineEtabs>? prepare, Action<OfflineEtabs> change, Action<StructuralModel> check)
    {
        var stem = Path.Combine(Path.GetTempPath(), "cpm-in-use-" + Guid.NewGuid().ToString("N")[..8]);
        var (start, done) = (stem + "-0.EDB", stem + "-1.EDB");
        try
        {
            if (prepare is null) File.Copy(source, start);
            else
            {
                var e = Open(source);
                prepare(e);
                Save(source, e.Model, start);
            }
            var again = Open(start);
            change(again);
            check(Save(start, again.Model, done));
        }
        finally { File.Delete(start); File.Delete(done); }
    }

    static List<string> Areas(StructuralModel m, AreaKind kind) => m.AreaAssigns.Where(a => m.Area(a.Label)?.Kind == kind).Select(a => a.Label + "@" + a.Story).ToList();
    static string? Pier(StructuralModel m, string at) => PropertyDefs.Value(m.AreaAssigns.First(a => a.Label + "@" + a.Story == at).Extra, "PIER");
    static List<Dictionary<string, string>> Overwrites(StructuralModel m) => (m.DefinitionTables ?? []).Where(t => t.Key.StartsWith("Shear Wall Pier Design Overwrites", StringComparison.Ordinal)).SelectMany(t => t.Value).ToList();

    public static IEnumerable<(string, Action)> All()
    {
        var source = new[] { Environment.GetEnvironmentVariable("CPM_COMMANDS_MODEL") ?? "", "/tmp/models/etabs-run-copy.EDB", "/mnt/project-files/pc-captures/big-test/models/run-copy.EDB" }.FirstOrDefault(File.Exists);
        if (source is null) yield break;

        yield return ("edb in use: a pier before others is deleted off its wall, and the others keep their walls and overwrites", () =>
        {
            var walls = Areas(Open(source).Model, AreaKind.Wall).Take(3).ToList();
            List<Dictionary<string, string>> had = [];
            Case(source, e =>
            {
                for (var i = 0; i < walls.Count; i++) Run(e, "assign_pier_spandrel_data", new { objects = new[] { walls[i] }, pier = "U-P" + i });
            }, e =>
            {
                had = Overwrites(e.Model).Where(r => r["Pier"] != "U-P0").ToList();
                Check(Run(e, "define_pier_spandrel", new { kind = "pier", name = "U-P0", delete = true }).Text.Contains(walls[0]), "the answer does not name the wall");
            }, m =>
            {
                Check(Pier(m, walls[0]) is null, "the wall still has " + Pier(m, walls[0]));
                for (var i = 1; i < walls.Count; i++) Check(Pier(m, walls[i]) == "U-P" + i, $"wall {i} has pier {Pier(m, walls[i])}");
                Check(JsonSerializer.Serialize(Overwrites(m)) == JsonSerializer.Serialize(had), "another pier's overwrites changed");
            });
        });

        yield return ("edb in use: the model's own first pier with walls is deleted, with its overwrites", () =>
        {
            var m0 = Open(source).Model;
            var pier = m0.AreaAssigns.Select(a => PropertyDefs.Value(a.Extra, "PIER")).FirstOrDefault(p => p is not null);
            if (pier is null) return;
            var others = m0.AreaAssigns.Select(a => (At: a.Label + "@" + a.Story, P: PropertyDefs.Value(a.Extra, "PIER"))).Where(x => x.P is not null && x.P != pier).ToList();
            var kept = JsonSerializer.Serialize(Overwrites(m0).Where(r => r["Pier"] != pier));
            Case(source, null, e => Run(e, "define_pier_spandrel", new { kind = "pier", name = pier, delete = true }), m =>
            {
                Check(m.AreaAssigns.All(a => PropertyDefs.Value(a.Extra, "PIER") != pier) && !StructureTools.Labels(m).Contains(("pier", pier)), pier + " is still there");
                foreach (var (at, p) in others) Check(Pier(m, at) == p, $"{at} has {Pier(m, at)}, not {p}");
                Check(JsonSerializer.Serialize(Overwrites(m)) == kept, "another pier's overwrites changed");
            });
        });

        yield return ("edb in use: a diaphragm before another is deleted off its floor and joint, with its user loads", () =>
        {
            var m0 = Open(source).Model;
            var floors = Areas(m0, AreaKind.Floor).Take(2).ToList();
            var (area, story) = (m0.Area(floors[0].Split('@')[0])!, floors[0].Split('@')[1]);
            var joint = area.PointNames[0] + "@" + story;
            static Dictionary<string, string> Row(string pattern, string story, string d, string fx) => new() { ["Name"] = pattern, ["NumberSets"] = "1", ["SetNumber"] = "1", ["LoadAtCM"] = "Yes", ["EccRatio"] = "0.05", ["Story"] = story, ["Diaphragm"] = d, ["Fx"] = fx, ["Fy"] = "0", ["Mz"] = "0" };
            Case(source, e =>
            {
                foreach (var d in new[] { "U-DA", "U-DB" }) Run(e, "define_diaphragm", new { name = d });
                for (var i = 0; i < 2; i++) Run(e, "assign_diaphragm_data", new { objects = new[] { floors[i] }, diaphragm = "U-D" + "AB"[i] });
                Run(e, "assign_diaphragm_data", new { objects = new[] { joint }, joints = true, diaphragm = "U-DA" });
                foreach (var p in new[] { "U-E1", "U-E2" })
                {
                    Run(e, "define_load_pattern", new { name = p, type = "Seismic", self_weight = 0 });
                    Run(e, "define_table_rows", new { table = "Load Pattern Definitions - Auto Seismic - User Loads", name = p, rows = p == "U-E1" ? new[] { Row(p, story, "U-DA", "10"), Row(p, story, "U-DB", "20") } : [Row(p, story, "U-DA", "30")] });
                }
            }, e =>
            {
                var said = Run(e, "define_diaphragm", new { name = "U-DA", delete = true }).Text;
                Check(said.Contains(floors[0]) && said.Contains(joint) && said.Contains("user loads of U-E1") && said.Contains("U-E2 left with no automatic load"), said);
            }, m =>
            {
                Check(!m.Diaphragms.Exists(d => d.Name == "U-DA") && m.Diaphragms.Exists(d => d.Name == "U-DB"), "the diaphragms are " + string.Join(", ", m.Diaphragms.Select(d => d.Name)));
                string? On(string at) => m.AreaAssigns.First(a => a.Label + "@" + a.Story == at).Diaphragm;
                Check(On(floors[0]) is null or "None" && On(floors[1]) == "U-DB", $"the floors have {On(floors[0])} and {On(floors[1])}");
                Check(!m.PointAssigns.Exists(a => a.Diaphragm == "U-DA"), "the joint has it");
                var loads = m.UnparsedLines.Values.SelectMany(l => l).Where(l => l.Contains("USERLOAD") && l.Contains("\"U-E")).ToList();
                Check(loads.Count == 1 && loads[0].Contains("U-DB") && System.Text.RegularExpressions.Regex.IsMatch(loads[0], "FX +20 "), "the user loads are " + string.Join(" / ", loads));
            });
        });

        yield return ("edb in use: a group before another is deleted with its section cut and performance check", () =>
        {
            var m0 = Open(source).Model;
            var beams = m0.LineAssigns.Where(a => m0.Line(a.Label)?.Kind == LineKind.Beam).Select(a => a.Label + "@" + a.Story).Take(2).ToArray();
            Case(source, e =>
            {
                foreach (var g in new[] { "U-GA", "U-GB" }) { Run(e, "assign_group_data", new { group = g, objects = beams }); Run(e, "define_section_cut", new { name = "U-C" + g[^1], group = g }); }
                e.Edit(m =>
                {
                    if (m.Passthrough.Find(r => r.Heading == EdbPerformanceChecks.Heading) is not { } raw) m.Passthrough.Add(raw = new RawSection { Heading = EdbPerformanceChecks.Heading, After = "LOAD CASES" });
                    foreach (var g in new[] { "U-GA", "U-GB" }) raw.Lines.AddRange([$"  PERFORMANCECHECKNEW  \"U-K{g[^1]}\"  GROUP \"{g}\"  DEMANDCOMBOMETHOD \"Maximum\"", $"  PERFORMANCECHECKNEWDEMANDSET  \"U-K{g[^1]}\"  \"DSet1\"  \"Maximum\"", $"  PERFORMANCECHECKNEWDEMANDSETLOAD  \"U-K{g[^1]}\"  \"DSet1\"  {E2kText.Quote(m.LoadCases[0].Name)}  1"]);
                    return 0;
                });
            }, e =>
            {
                var said = Run(e, "define_group", new { name = "U-GA", delete = true }).Text;
                Check(said.Contains("U-CA") && said.Contains("U-KA"), said);
            }, m =>
            {
                Check(StructureTools.Cuts(m).Where(c => c.Name.StartsWith("U-", StringComparison.Ordinal)).SequenceEqual([("U-CB", "U-GB")]), "the cuts are " + string.Join(", ", StructureTools.Cuts(m)));
                Check(EdbPerformanceChecks.Of(m).Where(c => c.Name.StartsWith("U-", StringComparison.Ordinal)).Select(c => c.Name + c.Group).SequenceEqual(["U-KBU-GB"]), "the checks are " + string.Join(", ", EdbPerformanceChecks.Of(m)));
            });
        });

        // Refused until 2026-12-30: "deleting frame section C, which frame 14 uses", though the frame had another section in the same save.
        yield return ("edb in use: sections go in the save that gives their frames and floors other ones, or deletes them", () =>
        {
            var m0 = Open(source).Model;
            var bySection = m0.LineAssigns.Where(a => a.Section is { Length: > 0 } s && m0.FrameSections.Exists(f => f.Name == s && !f.Shape.Contains("Auto", StringComparison.Ordinal))).GroupBy(a => a.Section!).OrderBy(g => g.Count()).ToList();
            var (moved, kept) = (bySection[0], bySection[^1].Key);
            var floors = m0.AreaAssigns.Where(a => m0.Area(a.Label)?.Kind == AreaKind.Floor && a.Section is { Length: > 0 } s && m0.ShellSections.Exists(x => x.Name == s)).GroupBy(a => a.Section!).OrderBy(g => g.Count()).FirstOrDefault();
            var frames = moved.Select(a => a.Label + "@" + a.Story).ToArray();
            var spare = m0.LineAssigns.First(a => a.Section == kept);
            Case(source, e =>
            {
                Run(e, "define_shell_section", new { name = "U-S0", kind = "slab", material = m0.Materials.First(x => x.IsConcrete).Name, thickness = 0.25 });
                Run(e, "define_frame_section", new { name = "U-F0", kind = "beam", material = m0.Materials.First(x => x.IsConcrete).Name, depth = 0.55, width = 0.35 });
                Run(e, "set_section", new { frames = new[] { spare.Label + "@" + spare.Story }, section = "U-F0" });
            }, e =>
            {
                // A new section on the frames of one, none left on another (its frame deleted), and the floors on a property of the file.
                Run(e, "define_frame_section", new { name = "U-F1", kind = "beam", material = m0.Materials.First(x => x.IsConcrete).Name, depth = 0.65, width = 0.35 });
                Run(e, "set_section", new { frames, section = "U-F1" });
                Run(e, "delete_definition", new { kind = "frame_section", name = moved.Key });
                Run(e, "delete_objects", new { frames = new[] { spare.Label + "@" + spare.Story } });
                Run(e, "delete_definition", new { kind = "frame_section", name = "U-F0" });
                if (floors is null) return;
                Run(e, "set_section", new { areas = floors.Select(a => a.Label + "@" + a.Story).ToArray(), section = "U-S0" });
                Run(e, "delete_definition", new { kind = "shell_section", name = floors.Key });
            }, m =>
            {
                Check(!m.FrameSections.Exists(f => f.Name == moved.Key || f.Name == "U-F0"), "a deleted frame section is still there");
                Check(frames.All(x => m.LineAssigns.First(a => a.Label + "@" + a.Story == x).Section == "U-F1"), "a frame is not on the new section");
                Check(m.LineAssigns.Count == m0.LineAssigns.Count - 1 && m.LineAssigns.All(a => a.Section is null or "None" || m.FrameSections.Exists(f => f.Name == a.Section)), "a frame names a section that went");
                foreach (var a in m.LineAssigns.Where(a => !frames.Contains(a.Label + "@" + a.Story))) Check(a.Section == m0.LineAssigns.First(b => b.Label == a.Label && b.Story == a.Story).Section, $"{a.Label} at {a.Story} changed to {a.Section}");
                if (floors is not null) Check(!m.ShellSections.Exists(x => x.Name == floors.Key) && floors.All(f => m.AreaAssigns.First(a => a.Label == f.Label && a.Story == f.Story).Section == "U-S0"), "the floors are not on the other property");
            });
        });

        yield return ("edb in use: the composite wall code is picked, and a wall given a composite section goes by it", () =>
        {
            var m0 = Open(source).Model;
            var wall = Areas(m0, AreaKind.Wall)[0];
            var (concrete, steel) = (m0.Materials.First(x => x.IsConcrete).Name, m0.Materials.First(x => x.Type == "Steel").Name);
            var own = ProgramForms.Code(m0, "shear_wall");
            Case(source, null, e =>
            {
                Run(e, "define_shell_type", new { name = "U-CW", kind = "wall", modeling = "Composite", material = concrete, thickness = 0.4, composite = new { concrete, steel, length = 3.0, total_thick = 0.4, plate_thick = 0.012, flange_thick = 0.012, tie_diameter = 0.02, tie_spacing = 0.2, in_plane = 0.35, out_of_plane = 0.35 } });
                e.Edit(m => { m.AreaAssigns.First(a => a.Label + "@" + a.Story == wall).Section = "U-CW"; return 0; });
                var said = Run(e, "set_program_form", new { design = "shear_wall", code = ProgramForms.CompositeWallCode }).Text;
                Check(said.Contains("1 wall in this model") && said.Contains("stay on " + own), said);
            }, m => Check(m.AreaAssigns.First(a => a.Label + "@" + a.Story == wall).Section == "U-CW" && ProgramForms.Code(m, "shear_wall") == own, "the wall or the other walls' code is not as set"));
        });
    }
}
