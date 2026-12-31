using System.Globalization;
using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

namespace CsiProMax.Assistant;

/// <summary>
/// The program's own file a model started new in the Engine is saved from (BlankFiles), made on the engineer's PC by the
/// field test. PR 737 (Ehab 2026-12-07) saves a new model as .EDB/.SDB from a small generic model the program saved
/// itself, kept in %LOCALAPPDATA%\CsiProMax\New model files, and ships none (every save at hand has a PC's folders in
/// it). Nothing put one there, so on an engineer's PC a new model still saved as the text file (Ahmed 2026-12-07: "when
/// I am creating a model it does not save as edb sdb or fdb"; 2026-12-13: go on without the PC).
/// So the field test, in its own scratch window, builds the same kind of small model the writer's own tests start from
/// (the small sample 00-base: a 3 x 3 grid at 6 m, two 3 m stories, columns, beams, slabs, fixed bases; built with
/// generate_building), saves it as the program's own file, and puts it there. Only when none is there (an engineer's own
/// file is never replaced), and only once the Engine has proven it: a new model made of the commands below saves from it
/// and reads back whole. Otherwise it is taken away again and the reason said. ETABS and SAP2000; SAFE's .FDB writer is
/// Ehab's and not part of this.
/// </summary>
public static class NewModelBase
{
    /// <summary>The programs this is made for.</summary>
    public static bool For(CsiProgram program) => program.Key is "etabs" or "sap2000";

    /// <summary>The scratch file the generic model is saved as, in the item's own folder.</summary>
    internal static string FileName(CsiProgram program) => "cpm-field-test new model base" + BlankFiles.Extension(program.Key).ToUpperInvariant();

    /// <summary>The reference-data item: builds, saves and offers the program's generic model. Never throws.</summary>
    public static string Gather(ReferenceData.Gather g)
    {
        // The same guard as the other items that save: only in the test's own scratch window.
        if (g.ModelPath.Length == 0 || !Path.GetFileName(g.ModelPath).Contains("cpm-field-test", StringComparison.OrdinalIgnoreCase))
            return "not made: only in the test's own scratch window";
        var target = g.Program.Key;
        if (Existing(target) is { } there) return $"kept: {there} is there already (a file there is never replaced)";
        var info = g.Link.Info();
        var unit = CsiProMax.Assistant.Tools.Units.LengthToM(info.Length);
        string L(double metres) => (metres / unit).ToString("R", CultureInfo.InvariantCulture);
        // The small sample 00-base's building, in the model's units.
        var args = $$"""{"spans_x":[{{L(6)}},{{L(6)}}],"spans_y":[{{L(6)}},{{L(6)}}],"stories":2,"story_height":{{L(3)}},"column":[{{L(0.4)}},{{L(0.4)}}],"beam":[{{L(0.5)}},{{L(0.3)}}],"slab_thickness":{{L(0.2)}},"new_model":true}""";
        try
        {
            using var doc = JsonDocument.Parse(args);
            CsiTools.For(g.Program).First(t => t.Name == "generate_building").Invoke(doc.RootElement.Clone(), g.Link);
        }
        catch (Exception ex) when (ex is EtabsException or ToolInputException) { return "not made: the building was not built: " + ex.Message; }
        Directory.CreateDirectory(g.Folder);
        var file = Path.Combine(g.Folder, FileName(g.Program));
        try
        {
            var answer = Convert.ToInt32(g.Link.Raw("save the new model base", m => m.File.Save(file)), CultureInfo.InvariantCulture);
            if (answer != 0 || !File.Exists(file)) return $"not made: {g.Program.Name} answered {answer} to the save{(File.Exists(file) ? "" : ", and wrote no file")}";
        }
        catch (EtabsException ex) { return "not made: the save was refused: " + ex.Message; }
        return Offer(target, file);
    }

    /// <summary>The engineer's file already in BlankFiles.Folder for <paramref name="target"/>, or null.</summary>
    internal static string? Existing(string target) =>
        Directory.Exists(BlankFiles.Folder)
            ? Directory.EnumerateFiles(BlankFiles.Folder).FirstOrDefault(f => Path.GetFileName(f).Equals(BlankFiles.FileName(target), StringComparison.OrdinalIgnoreCase))
            : null;

    /// <summary>
    /// Puts <paramref name="file"/> (the program's own save) in BlankFiles.Folder as <paramref name="target"/>'s file a
    /// new model is saved from, when none is there and the Engine proves it (<see cref="Check"/>); takes it away again
    /// when not. Says in one line what was done.
    /// </summary>
    internal static string Offer(string target, string file)
    {
        if (Existing(target) is { } there) return $"kept: {there} is there already (a file there is never replaced)";
        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(file);
            var read = ProgramFile.Read(bytes);
            var program = (target == "sap2000" ? CsiProgram.Sap2000 : CsiProgram.Etabs).Name;
            if (!read.Program.StartsWith(program, StringComparison.Ordinal)) return $"not put there: {Path.GetFileName(file)} is a {read.Program} file, not {program}'s";
            ProgramModel.Open(read);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return $"not put there: the Engine does not read {Path.GetFileName(file)} whole: {ex.Message}";
        }
        var into = Path.Combine(BlankFiles.Folder, BlankFiles.FileName(target));
        try
        {
            Directory.CreateDirectory(BlankFiles.Folder);
            File.WriteAllBytes(into, bytes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return $"not put there: {into} could not be written: {ex.Message}"; }
        if (Check(target) is { } why)
        {
            try { File.Delete(into); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return $"not proven ({why}), and {into} could not be taken away again: {ex.Message}"; }
            return $"not put there: a new model did not save from it: {why}";
        }
        return $"put at {into}: a new model saved from it as {BlankFiles.Extension(target).ToUpperInvariant()} and read back whole";
    }

    /// <summary>
    /// Null when a new model started from the file in BlankFiles.Folder, given stories (ETABS), grids, a material,
    /// frame, slab and wall sections, columns, beams, a brace, a wall, a slab, two patterns, a frame load, a load case and
    /// fixed bases, saves as the program's file and reads back with every object; otherwise why not. Written in a folder
    /// of its own in the temp folder, taken away after.
    /// </summary>
    internal static string? Check(string target)
    {
        var dir = Path.Combine(Path.GetTempPath(), "cpm-new-model-check-" + Guid.NewGuid().ToString("N"));
        try
        {
            var model = BlankFiles.NewModel(target, "CSI ProMax new model check");
            if (model is null) return "the Engine did not take it as a new model's start";
            var engine = new OfflineEtabs(model);
            foreach (var (tool, json) in Steps(engine))
            {
                using var doc = JsonDocument.Parse(json);
                var found = Tools.FirstOrDefault(t => t.Name == tool) ?? throw new EtabsException($"there is no tool {tool}");
                found.Invoke(doc.RootElement.Clone(), engine);
            }
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, "check" + BlankFiles.Extension(target).ToUpperInvariant());
            engine.SaveAsProgramFile(path);
            var back = ProgramModelOpen.Open(path).Model;
            var made = engine.ForSave;
            if (back.Lines.Count != made.Lines.Count || back.Areas.Count != made.Areas.Count || back.Points.Count != made.Points.Count)
                return $"read back with {back.Lines.Count} frames, {back.Areas.Count} areas and {back.Points.Count} joints, not {made.Lines.Count}, {made.Areas.Count} and {made.Points.Count}";
            return null;
        }
        catch (Exception ex) when (ex is EtabsException or ToolInputException or InvalidDataException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return ex.Message;
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    private static IEnumerable<Tool> Tools =>
        new[] { EtabsTools.All, ModelerTools.All, ProgramTools.Modeler, HandTools.All, TowerTools.All, EditTools.All, CaseTools.All, StructureTools.All, PropertyTools.All, ExtraTools.All }.SelectMany(x => x);

    /// <summary>The commands of the check, in the new model's own units. ETABS gets two stories of its own; SAP2000's
    /// levels are its file's (it has no stories), so the brace and wall go on its first level.</summary>
    internal static List<(string Tool, string Json)> Steps(OfflineEtabs engine)
    {
        var info = engine.Info();
        var unit = CsiProMax.Assistant.Tools.Units.LengthToM(info.Length);
        string L(double metres) => (metres / unit).ToString("R", CultureInfo.InvariantCulture);
        string P(double mpa) => CsiProMax.Assistant.Tools.Units.FromMpa(info, mpa).ToString("R", CultureInfo.InvariantCulture);
        var m = engine.Model;
        var etabs = m.Target is "etabs" or "";
        List<(string, string)> steps = [];
        string first, second;
        if (etabs)
        {
            steps.Add(("add_stories", $$"""{"stories":[{"name":"L1","height":{{L(3.5)}}},{"name":"L2","height":{{L(3.2)}}}]}"""));
            steps.Add(("add_grids", $$"""{"grids":[{"label":"A","direction":"X","coordinate":0},{"label":"B","direction":"X","coordinate":{{L(8)}}},{"label":"1","direction":"Y","coordinate":0},{"label":"2","direction":"Y","coordinate":{{L(7)}}}]}"""));
            (first, second) = ("L1", "L2");
        }
        else
        {
            if (m.Stories.Count < 3) throw new EtabsException($"the file has {Math.Max(m.Stories.Count - 1, 0)} levels above its base; the check needs two");
            (first, second) = (m.Stories[1].Name, m.Stories[2].Name);
        }
        var (x, y) = (L(8), L(7));
        steps.AddRange([
            ("add_concrete", $$"""{"name":"CPM-CHECK-C35","fc":{{P(35)}},"elastic_modulus":{{P(30000)}}}"""),
            ("add_section", $$"""{"name":"CPM-CHECK-C500","kind":"column","depth":{{L(0.5)}},"width":{{L(0.5)}},"material":"CPM-CHECK-C35"}"""),
            ("add_section", $$"""{"name":"CPM-CHECK-B300","kind":"beam","depth":{{L(0.6)}},"width":{{L(0.3)}},"material":"CPM-CHECK-C35"}"""),
            ("add_section", $$"""{"name":"CPM-CHECK-S180","kind":"slab","thickness":{{L(0.18)}},"material":"CPM-CHECK-C35"}"""),
            ("add_section", $$"""{"name":"CPM-CHECK-W250","kind":"wall","thickness":{{L(0.25)}},"material":"CPM-CHECK-C35"}"""),
            ("add_columns", $$"""{"points":[[0,0],[{{x}},0],[{{x}},{{y}}],[0,{{y}}]],"section":"CPM-CHECK-C500"}"""),
            ("add_beams", $$"""{"lines":[[0,0,{{x}},0],[{{x}},0,{{x}},{{y}}],[{{x}},{{y}},0,{{y}}],[0,{{y}},0,0]],"section":"CPM-CHECK-B300"}"""),
            ("add_braces", $$"""{"braces":[[0,0,{{x}},0]],"stories":["{{first}}"],"section":"CPM-CHECK-B300"}"""),
            ("add_walls", $$"""{"lines":[[0,{{L(3)}},0,{{L(5)}}]],"stories":["{{first}}"],"section":"CPM-CHECK-W250"}"""),
            ("add_slabs", $$"""{"outlines":[[[0,0],[{{x}},0],[{{x}},{{y}}],[0,{{y}}]]],"stories":["{{second}}"],"section":"CPM-CHECK-S180"}"""),
            ("add_load_pattern", """{"name":"CPM-CHECK-SDL","type":"Super Dead"}"""),
            ("add_load_pattern", """{"name":"CPM-CHECK-LL","type":"Live"}"""),
            ("set_loads", $$"""{"frames":["B1@{{first}}"],"pattern":"CPM-CHECK-SDL","value":{{(4 / CsiProMax.Assistant.Tools.Units.ForceToKn(info.Force) * unit).ToString("R", CultureInfo.InvariantCulture)}}}"""),
            ("define_load_case", """{"name":"CPM-CHECK-SDLC","type":"Linear Static","loads":[{"pattern":"CPM-CHECK-SDL","factor":1}]}"""),
            ("set_supports", """{"type":"fixed","at_base":true}"""),
        ]);
        return steps;
    }
}
