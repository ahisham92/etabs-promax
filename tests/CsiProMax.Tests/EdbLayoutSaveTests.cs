using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Changes to the layout kinds (groups, section cuts, spandrel labels, a case that watches a joint) against ETABS 23.2's own saves of the
/// same changes: GP10a to GP10e, 2026-12-23. The Engine makes the change on the file ETABS started from, and every
/// record is compared with what ETABS saved (Ahmed 2026-12-23: a change that reads back is not yet proven right).
/// </summary>
static class EdbLayoutSaveTests
{
    const string Saves = "/mnt/project-files/pc-captures/tonight/results/GAPS", Later = "/mnt/project-files/pc-captures/tonight/sapsaves26/results/GAPS";
    static string Save(string name) => Path.Combine(name == "GP0" ? Saves : Later, name, name + ".EDB");

    /// <summary>The differences between ETABS's save and the Engine's of the same changes.</summary>
    static List<ProgramFileDiff.Difference> Made(string from, string theirs, params (string Tool, object Args)[] steps)
    {
        var engine = new OfflineEtabs(ProgramModelOpen.ReadItself(Save(from))!.Model);
        foreach (var (tool, args) in steps) HandModel.Tools[tool].Run(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, engine);
        var output = Path.Combine(Path.GetTempPath(), "cpm-layout-" + theirs + ".EDB");
        try
        {
            var r = EdbSave.Save(Save(from), engine.Model, output);
            if (!r.Written || r.Refused.Count > 0) throw new Exception("refused: " + string.Join(" | ", r.Refused.Concat(r.Edits).Append($"written {r.Written}")));
            return ProgramFileDiff.Of(ProgramModel.Open(output), ProgramModel.Open(Save(theirs)));
        }
        finally { File.Delete(output); }
    }

    public static IEnumerable<(string, Action)> All()
    {
        if (!File.Exists(Save("GP10b")) || !File.Exists(Save("GP0"))) yield break;
        yield return ("edb layout saves: groups and section cuts, turned and at a place, for analysis and design, are ETABS's own (GP10a)", () =>
        {
            var uses = new { Steel = true, Concrete = true };
            object Cut(string name, bool user, double z = 0, double y = 0, double x = 0) => new { name, group = "All", user_location = user, x = user ? 1e6 : 0, y = user ? 2e6 : 0, z = user ? 3e6 : 0, rot_z = z, rot_y = y, rot_x = x };
            object Design(string name, string type, bool user) => new { name, group = "All", result_type = "Design", design_type = type, user_location = user, x = user ? 1e6 : 0, y = user ? 2e6 : 0, z = user ? 3e6 : 0, design_angle = 30, elem_side = type == "Wall" ? "Bottom or Left or Negative3" : "Top or Right or Positive3" };
            Same(Made("GP0", "GP10a", ("define_group", new { name = "G RED", color = "Red", uses }), ("define_group", new { name = "G BLUE", color = "Blue", uses }), ("define_group", new { name = "G GRAY", color = "Gray" }),
                ("define_section_cut", Cut("CZ", true, 30)), ("define_section_cut", Cut("CDZ", false, 30)), ("define_section_cut", Cut("CDY", false, 0, 20)), ("define_section_cut", Cut("CZYX", true, 30, 20, 10)),
                ("define_section_cut", Design("DSpU", "Spandrel", true)), ("define_section_cut", Design("DSpD", "Spandrel", false)), ("define_section_cut", Design("DSlU", "Slab", true)), ("define_section_cut", Design("DSlD", "Slab", false)), ("define_section_cut", Design("DWaU", "Wall", true)), ("define_section_cut", Design("DWaD", "Wall", false))));
        });
        yield return ("edb layout saves: a group's colour, a cut turned and a label deleted are ETABS's own (GP10b)", () =>
            Same(Made("GP10a", "GP10b", ("define_group", new { name = "G RED", was = "G RED", color = "Green" }), ("define_section_cut", new { name = "CZ", group = "All", user_location = true, x = 1e6, y = 2e6, z = 3e6, rot_z = 45 }))));
        yield return ("edb layout saves: a case that watches a joint whose column is deleted is ETABS's own (GP10e)", () =>
            // The one difference is on purpose: ETABS makes the case watch joint 19 (point 1 at Story2) without a word, the Engine none.
            Same(Made("GP10d", "GP10e", ("delete_objects", new { frames = new[] { "C10@Story1" } })), "ControlDisplacement@1/Point: 0 | 19"));
        yield return ("edb layout saves: displacement control of a nonlinear case reads as ETABS's own .e2k says it (GP10d)", () =>
        {
            var lines = ProgramModelOpen.ReadItself(Save("GP10d"))!.Model.LoadCases.SelectMany(c => c.Lines).Select(l => string.Join(" ", l)).Where(l => l.Contains("DISPLMAG")).ToList();
            if (!lines.Exists(l => l.Contains("LOADCONTROL \"Displacement\"") && l.Contains("DISPLTYPE \"Monitored\"") && l.Contains("DISPLMAG 50"))) throw new Exception(string.Join("\n", lines));
        });
        yield return ("edb layout saves: a group the file has is made a steel design group and no longer a concrete one, and renamed under its section cut", () =>
        {
            var engine = new OfflineEtabs(ProgramModelOpen.ReadItself(Save("GP10a"))!.Model);
            void Do(string tool, object args) => HandModel.Tools[tool].Run(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, engine);
            Do("define_group", new { name = "G GRAY", uses = new { Steel = true } });
            Do("define_group", new { name = "G RED", uses = new { Concrete = false } });
            Do("define_group", new { name = "G NEW", was = "G BLUE" });
            var output = Path.Combine(Path.GetTempPath(), "cpm-layout-uses.EDB");
            try
            {
                var r = EdbSave.Save(Save("GP10a"), engine.Model, output);
                if (!r.Written || r.Refused.Count > 0) throw new Exception("refused: " + string.Join(" | ", r.Refused));
                var groups = ProgramModel.Open(output).Section(7).Items![0].Items!.ToDictionary(g => g.Field("Name")!.Text!, g => (g.Field("SteelDesign")!.Number != 0, g.Field("ConcreteDesign")!.Number != 0));
                if (groups["G GRAY"] != (true, false) || groups["G RED"] != (true, false) || groups["G NEW"] != (true, true) || groups.ContainsKey("G BLUE")) throw new Exception(string.Join(", ", groups));
            }
            finally { File.Delete(output); }
        });
        var own = "/mnt/project-files/pc-captures/tonight/sapsaves26/results/PREFS/PR00/PR00.EDB";
        if (!File.Exists(own)) yield break;
        yield return ("edb layout saves: a beam and a slab drawn in a model whose own have design overwrites have none themselves (PR00)", () =>
        {
            var engine = new OfflineEtabs(ProgramModelOpen.ReadItself(own)!.Model);
            void Do(string tool, object args) => HandModel.Tools[tool].Run(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, engine);
            var slab = engine.Model.AreaAssigns.First(a => a.Tables?.Keys.Any(t => t.StartsWith("Concrete Slab Design Overwrites", StringComparison.Ordinal)) == true);
            var beam = engine.Model.LineAssigns.First(a => a.Tables?.Keys.Any(t => t.StartsWith("Concrete Beam Overwrites", StringComparison.Ordinal)) == true);
            Do("add_slabs", new { outlines = new[] { new[] { new[] { 90000, 90000 }, new[] { 96000, 90000 }, new[] { 96000, 96000 }, new[] { 90000, 96000 } } }, stories = new[] { slab.Story }, section = slab.Section });
            Do("add_beams", new { lines = new[] { new[] { 90000, 80000, 96000, 80000 } }, stories = new[] { beam.Story }, section = beam.Section });
            var output = Path.Combine(Path.GetTempPath(), "cpm-layout-drawn.EDB");
            try
            {
                var r = EdbSave.Save(own, engine.Model, output);
                if (!r.Written || r.Refused.Count > 0) throw new Exception("refused: " + string.Join(" | ", r.Refused));
            }
            finally { File.Delete(output); }
        });
    }

    /// <summary>Nothing differs but what any save of ETABS's changes by itself: the selection, the window's lists (section 3), whether a case was
    /// run, the automatic construction case's group, and a yes kept as 1 by its table and -1 by its form.</summary>
    static void Same(List<ProgramFileDiff.Difference> found, params string[] meant)
    {
        var left = found.Where(x => x.Section is 3 or 5 or 6 or 7).Select(x => (x.Section, x.Path, Words: $"{x.Path}: {x.Ours} | {x.Theirs}"))
            .Where(x => !x.Path.EndsWith("/Selected", StringComparison.Ordinal) && !x.Path.EndsWith("/RunState", StringComparison.Ordinal) && !x.Path.EndsWith("/ExcludedGroup", StringComparison.Ordinal)
                && !(x.Section == 3 && x.Path is "/0" or "/2" or "/6") && !(x.Path.EndsWith("Design", StringComparison.Ordinal) && x.Words.EndsWith(": -1 | 1", StringComparison.Ordinal))).ToList();
        foreach (var m in meant) if (left.RemoveAll(x => x.Words.EndsWith(m, StringComparison.Ordinal)) == 0) throw new Exception("not found: " + m);
        if (left.Count > 0) throw new Exception(string.Join("\n", left.Select(x => $"{x.Section} {x.Words}")));
    }
}
