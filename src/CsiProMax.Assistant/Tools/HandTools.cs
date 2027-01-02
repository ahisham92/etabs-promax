using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// What the Modeler's Define forms do that the chat's tools don't: change or delete a definition after it was made
/// (stories, grids, materials, sections, load patterns, combinations), the way SAP2000's and ETABS's Define forms do
/// with Add, Modify and Delete. Each takes the whole definition, so a form sends what it shows. Modeler only.
/// </summary>
public static class HandTools
{
    private static OfflineEtabs Offline(ICsiLink e) => e as OfflineEtabs
        ?? throw new ToolInputException("Defining by hand is in the Modeler (no CSI program behind it).");

    private static string N(double v) => E2kText.Number(v);

    public static IReadOnlyList<Tool> All { get; } =
    [
        new("define_stories",
            "Sets the model's stories, bottom first (the base level is kept), as Story Data shows them: each with a name and a height, master story or similar to one, splice story with its splice height, and its colour; 'was' for a story that is renamed or kept. Objects on a story left out are deleted with it (Delete Existing Structure at Story), unless it is named in 'keep_structure' (Keep Existing Structure at Story): then they stay where they are, on the story above, whose height must be given with the deleted story's height in it, so that no other story moves. On a SAP2000 model the levels are its Z grid lines: one left out below another goes alone, and what stands there stays.",
            """{"type":"object","required":["stories"],"properties":{"tower":{"type":"string","description":"In a model with several towers: the tower whose stories these are. The others keep theirs. Names may be given with the tower (T2-Story1) or without it."},"base_name":{"type":"string"},"base_elevation":{"type":"number"},"base_was":{"type":"string","description":"The level that is the lowest one now, when it is not the lowest any more or a new one is below it (empty for a new one): SAP2000's Z grid lines only."},"keep_structure":{"type":"array","items":{"type":"string"},"description":"Stories left out whose objects stay, on the story above (building models with stories only)."},"stories":{"type":"array","items":{"type":"object","required":["name","height"],"properties":{"name":{"type":"string"},"height":{"type":"number"},"was":{"type":"string"},"master":{"type":"boolean","description":"Master Story."},"similar_to":{"type":"string","description":"Similar To: a master story, or None."},"splice":{"type":"boolean","description":"Splice Story."},"splice_height":{"type":"number"},"color":{"type":"string","description":"Story Color, a name or #rrggbb."}}}}}}""",
            Ask.Changes, DefineStories, a => "Change the story data"),
        new("define_grids",
            "Sets the model's grid lines as Grid System Data shows them: each with its Grid ID (label), direction (X: a line at x = coordinate; Y: a line at y = coordinate), ordinate, visible and bubble location; the system's name and bubble size. Lines left out are deleted.",
            """{"type":"object","required":["grids"],"properties":{"grids":{"type":"array","items":{"type":"object","required":["label","direction","coordinate"],"properties":{"label":{"type":"string"},"direction":{"type":"string","enum":["X","Y"]},"coordinate":{"type":"number"},"visible":{"type":"boolean","description":"Default true."},"bubble":{"type":"string","enum":["End","Start"],"description":"Bubble Location; default End for X lines, Start for Y lines."}}}},"system_name":{"type":"string","description":"The grid system's name."},"bubble_size":{"type":"number"}}}""",
            Ask.Changes, DefineGrids, a => "Change the grid data"),
        new("define_grid_system",
            "Adds, copies, changes or deletes a grid system as Define > Grid System Data does (Add New, Add Copy, Modify, Delete): a cartesian or cylindrical system with its origin (origin_x, origin_y in the model's length), rotation (degrees, counterclockwise), bubble size and the stories it shows on (top_story and bottom_story; both left out or null: all stories). 'copy_of' copies another system's settings and grid lines. 'grids' sets the system's lines as define_grids does; 'general_grids' sets its lines at an angle; 'reference_planes' and 'reference_points' set its reference planes (z, label) and points (x, y). The model's first grid system cannot be deleted; its lines are also define_grids'.",
            """{"type":"object","required":["name"],"properties":{"name":{"type":"string"},"type":{"type":"string","enum":["Cartesian","Cylindrical"],"description":"For a new system; default Cartesian. A cylindrical system's lines are R (radius) and T (angle, degrees)."},"copy_of":{"type":"string","description":"Add Copy: the system to copy (settings and grid lines)."},"delete":{"type":"boolean"},"origin_x":{"type":"number"},"origin_y":{"type":"number"},"rotation":{"type":"number","description":"Degrees, counterclockwise."},"bubble_size":{"type":"number"},"top_story":{"type":["string","null"]},"bottom_story":{"type":["string","null"]},"grids":{"type":"array","items":{"type":"object","required":["label","direction","coordinate"],"properties":{"label":{"type":"string"},"direction":{"type":"string","enum":["X","Y","R","T"],"description":"X and Y in a cartesian system; R (radius) and T (angle in degrees) in a cylindrical one."},"coordinate":{"type":"number"},"visible":{"type":"boolean","description":"Default true."},"bubble":{"type":"string","enum":["End","Start"],"description":"Default Start for Y lines, End for the others."}}}},"general_grids":{"type":"array","description":"The system's grid lines at an angle, all of them (Grid System Data's General Grids), each from x1,y1 to x2,y2 in the system's own axes.","items":{"type":"object","required":["label","x1","y1","x2","y2"],"properties":{"label":{"type":"string"},"x1":{"type":"number"},"y1":{"type":"number"},"x2":{"type":"number"},"y2":{"type":"number"},"visible":{"type":"boolean","description":"Default true."},"bubble":{"type":"string","enum":["End","Start"],"description":"Default End."}}}},"reference_planes":{"type":"array","items":{"type":"object","required":["z"],"properties":{"z":{"type":"number"},"label":{"type":"string"},"visible":{"type":"boolean"}}}},"reference_points":{"type":"array","items":{"type":"object","required":["x","y"],"properties":{"x":{"type":"number"},"y":{"type":"number"},"visible":{"type":"boolean"}}}}}}""",
            Ask.Changes, DefineGridSystem, a => a.TryGetProperty("delete", out var d) && d.ValueKind == JsonValueKind.True ? $"Delete the grid system {Text(a, "name")}" : $"Define the grid system {Text(a, "name")}"),
        new("define_material",
            "Adds a concrete material, or changes one ('was': its name now): fc, modulus of elasticity, unit weight and Poisson's ratio in the model's units.",
            """{"type":"object","required":["name","fc","elastic_modulus"],"properties":{"name":{"type":"string"},"was":{"type":"string"},"fc":{"type":"number"},"elastic_modulus":{"type":"number"},"unit_weight":{"type":"number"},"poisson":{"type":"number"}}}""",
            Ask.Changes, DefineMaterial, a => $"Define the material {Text(a, "name")}"),
        new("define_frame_section",
            "Adds a rectangular concrete column or beam section, or changes one ('was': its name now; members keep it under the new name).",
            """{"type":"object","required":["name","kind","depth","width"],"properties":{"name":{"type":"string"},"was":{"type":"string"},"kind":{"type":"string","enum":["column","beam"]},"depth":{"type":"number"},"width":{"type":"number"},"material":{"type":"string"}}}""",
            Ask.Changes, DefineFrameSection, a => $"Define the frame section {Text(a, "name")}"),
        new("define_shell_section",
            "Adds a slab or wall section, or changes one ('was': its name now; floors and walls keep it under the new name).",
            """{"type":"object","required":["name","kind","thickness"],"properties":{"name":{"type":"string"},"was":{"type":"string"},"kind":{"type":"string","enum":["slab","wall"]},"thickness":{"type":"number"},"material":{"type":"string"}}}""",
            Ask.Changes, DefineShellSection, a => $"Define the section {Text(a, "name")}"),
        new("define_load_pattern",
            "Adds a load pattern (with its load case), or changes one ('was': its name now; its loads, case and combinations follow a new name).",
            """{"type":"object","required":["name","type"],"properties":{"name":{"type":"string"},"was":{"type":"string"},"type":{"type":"string"},"self_weight":{"type":"number"},"position":{"type":"integer","description":"Where the pattern goes in the list, from 0 (the arrows of SAP2000's Define Load Patterns)."}}}""",
            Ask.Changes, DefineLoadPattern, a => $"Define the load pattern {Text(a, "name")}"),
        new("define_combination",
            "Adds a load combination, or changes one ('was': its name now): its type (Linear Add, Envelope, Absolute Add, SRSS, Range Add) and each load case or combination with its scale factor.",
            """{"type":"object","required":["name","cases"],"properties":{"name":{"type":"string"},"was":{"type":"string"},"type":{"type":"string"},"notes":{"type":"string","description":"The Load Combination Notes."},"auto":{"type":"boolean","description":"A default design combination (Auto Combination: Yes, not editable)."},"cases":{"type":"array","items":{"type":"object","required":["case","factor"],"properties":{"case":{"type":"string"},"factor":{"type":"number"}}}}}}""",
            Ask.Changes, DefineCombination, a => $"Define the combination {Text(a, "name")}"),
        new("define_work_plane",
            "Adds a work plane to draw on in the Modeler's 3-D view (Define > Work Planes), or renames or moves one ('was': its name now). The plane is given by three points not on one line ('points', [x, y, z] each), by two frames in one plane that are not on one line ('frames', their names as Label@Story), by a frame and a point off its line ('frame' and 'point'), or by a flat area ('area', its name as Label@Story). Renaming alone needs no plane. Work planes are the Modeler's own: kept in its file, not in the programs' text files.",
            """{"type":"object","required":["name"],"properties":{"name":{"type":"string"},"was":{"type":"string"},"points":{"type":"array","items":{"type":"array","items":{"type":"number"}},"description":"Three [x, y, z] points."},"frames":{"type":"array","items":{"type":"string"},"description":"Two frame names."},"frame":{"type":"string","description":"A frame's name, with 'point'."},"point":{"type":"array","items":{"type":"number"},"description":"[x, y, z], off the frame's line, with 'frame'."},"area":{"type":"string","description":"An area's name."}}}""",
            Ask.Changes, DefineWorkPlane, a => $"Define the work plane {Text(a, "name")}"),
        new("delete_definition",
            "Deletes a material, frame section, slab or wall section, load pattern (with its loads and case), load case, function, combination, work plane or (SAP2000) a mass source other than the default. A load pattern or load case in use is taken out of the combinations, load cases, mass source and P-Delta option that use it, and the answer (also_changed) says which: tell the engineer. Any other one still in use is not deleted, and the answer says what uses it.",
            """{"type":"object","required":["kind","name"],"properties":{"kind":{"type":"string","enum":["material","frame_section","shell_section","load_pattern","load_case","function","combination","work_plane","mass_source"]},"name":{"type":"string"}}}""",
            Ask.Changes, DeleteDefinition, a => $"Delete {Text(a, "kind").Replace('_', ' ')} {Text(a, "name")}"),
        new("model_definitions",
            "Everything the Define forms show: stories, grids, materials, frame and slab/wall sections, load patterns, load cases and combinations with their cases and factors.",
            """{"type":"object","properties":{}}""",
            Ask.Never, (_, e) => Definitions(Offline(e).Model)),
        ProgramChecklist.Tool, // what the program's file does not take, as steps (Engine Commands > Checklist)
        .. CleanUpTools.All, // compare two models, unused definitions, renaming many at once (Engine Commands)
        .. ArchPlan.All, // an architectural plan (.dxf/.dwg) for the background of the views
    ];

    private static string Text(JsonElement a, string key) => a.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    private static string? Opt(JsonElement a, string key) => Text(a, key) is { Length: > 0 } s ? s.Trim() : null;
    private static double? Num(JsonElement a, string key) => a.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
    // A name of spaces only is no name: the programs' files cannot carry it (random edits, 2026-12-04).
    private static string Need(JsonElement a, string key) => Opt(a, key) is { } v && !string.IsNullOrWhiteSpace(v) ? v : throw new ToolInputException($"'{key}' is needed.");
    private static double NeedNum(JsonElement a, string key) => Num(a, key) ?? throw new ToolInputException($"'{key}' is needed, as a number.");

    private static JsonObject Done(string what) => new() { ["done"] = what };

    // ---- what the forms show ----

    // SAFE's temperature forms show the model's own unit, F or C.
    static JsonObject UnitsOf(StructuralModel m)
    {
        var units = new JsonObject { ["force"] = m.Units.Force, ["length"] = m.Units.Length };
        if (m.Target == ProgramOptions.Safe) units["temperature"] = m.Units.Temperature;
        return units;
    }

    public static JsonObject Definitions(StructuralModel m)
    {
        var used = m.LineAssigns.Select(a => a.Section).Concat(m.LineAssigns.SelectMany(a => a.Seconds ?? []).Select(b => b.Section)).Concat(m.AreaAssigns.Select(a => a.Section)).Where(s => s is not null).GroupBy(s => s!).ToDictionary(g => g.Key, g => g.Count());
        var concrete = m.Passthrough.Find(s => s.Heading == "CONCRETE SECTIONS")?.Lines ?? [];
        bool IsBeam(string name) => concrete.Any(l => l.Contains("\"" + name + "\"", StringComparison.Ordinal) && l.Contains("\"Beam\"", StringComparison.Ordinal));
        return new JsonObject
        {
            ["units"] = UnitsOf(m),
            ["base"] = new JsonObject { ["name"] = m.Base.Name, ["elevation"] = m.Base.Elevation },
            ["towers"] = TowerTools.List(m), // null while Options > Allow Multiple Towers is off
            ["stories"] = new JsonArray(Enumerable.Range(0, m.Stories.Count).Where(i => !m.IsBase(i)).Select(i =>
            {
                var s = m.Stories[i];
                var sp = StoryGridOptions.Splice(m, s.Name);
                return (JsonNode)new JsonObject { ["name"] = s.Name, ["height"] = s.Height, ["elevation"] = m.Elevation(i), ["tower"] = s.Tower, ["master"] = StoryGridOptions.IsMaster(s), ["similar_to"] = StoryGridOptions.SimilarTo(s), ["splice"] = sp.Splice, ["splice_height"] = sp.Height, ["color"] = sp.Color };
            }).ToArray()),
            ["grids"] = new JsonArray(m.Grids.Select(g => (JsonNode)new JsonObject { ["label"] = g.Label, ["direction"] = g.Direction, ["coordinate"] = g.Coordinate, ["visible"] = StoryGridOptions.Visible(g), ["bubble"] = StoryGridOptions.Bubble(g), ["system"] = g.System ?? m.GridSystem }).ToArray()),
            ["grid_system"] = new JsonObject { ["name"] = m.GridSystem, ["bubble_size"] = StoryGridOptions.BubbleSize(m) },
            // Every grid system by name, the first one first (Edit Stories and Grid Systems lists them, E4/E7 2026-12-14).
            ["grid_systems"] = new JsonArray(new[] { m.GridSystem }.Concat(m.MoreGridSystems.Select(g => g.Name)).Select(n => (JsonNode)JsonValue.Create(n)!).ToArray()),
            // Each grid system as Edit > Edit Stories and Grid Systems > Modify/Show Grid System shows it (Grid System Data:
            // System Origin, Story Range Option, Bubble Size, Reference Points and Planes; Ahmed 2026-12-15, every form identical).
            ["grid_system_data"] = new JsonArray(new[] { (Name: m.GridSystem, Extra: m.GridSystemExtra) }.Concat(m.MoreGridSystems.Select(g => (g.Name, g.Extra))).Select(s => (JsonNode)GridSystemData(m, s.Name, s.Extra, s.Name == m.GridSystem)).ToArray()),
            ["work_planes"] = new JsonArray((m.WorkPlanes ?? []).Select(w => (JsonNode)new JsonObject
            {
                ["name"] = w.Name, ["points"] = new JsonArray(w.Points.Select(p => (JsonNode)new JsonArray(p.Select(v => (JsonNode)v).ToArray())).ToArray()),
                ["normal"] = new JsonArray(WorkPlanes.Normal(w).Select(v => (JsonNode)Math.Round(v, 9)).ToArray()),
            }).ToArray()),
            // Options > Tolerances: what a frame or area drawn by its points comes out as (ModelEdit.Inclinations).
            ["inclinations"] = new JsonObject { ["from_vertical"] = m.Inclinations().FromVertical, ["from_horizontal"] = m.Inclinations().FromHorizontal },
            ["materials"] = new JsonArray(m.Materials.Select(x => (JsonNode)new JsonObject
            {
                ["name"] = x.Name, ["type"] = x.Type, ["fc"] = x.Number("FC"), ["fy"] = x.Number("FY"), ["elastic_modulus"] = x.Number("E"), ["unit_weight"] = x.Number("WEIGHTPERVOLUME"), ["poisson"] = x.Number("U"),
            }).ToArray()),
            ["frame_sections"] = new JsonArray(m.FrameSections.Select(x => (JsonNode)new JsonObject
            {
                ["name"] = x.Name, ["shape"] = x.Shape, ["material"] = x.Material, ["depth"] = x.Number("D"), ["width"] = x.Number("B"), ["tf"] = x.Number("TF"), ["tw"] = x.Number("TW"),
                ["kind"] = IsBeam(x.Name) ? "beam" : "column", ["used"] = used.GetValueOrDefault(x.Name),
                ["editable"] = x.Shape.Equals("Concrete Rectangular", StringComparison.OrdinalIgnoreCase),
            }).ToArray()),
            ["shell_sections"] = new JsonArray(m.ShellSections.Select(x => (JsonNode)new JsonObject
            {
                ["name"] = x.Name, ["kind"] = x.IsWall ? "wall" : x.IsDeck ? "deck" : "slab", ["material"] = x.Material, ["thickness"] = x.Thickness, ["used"] = used.GetValueOrDefault(x.Name),
                ["type"] = x.Get("SLABTYPE") ?? x.Get("PROPTYPE") ?? "",
            }).ToArray()),
            ["load_patterns"] = new JsonArray(m.LoadPatterns.Select(p => (JsonNode)new JsonObject
            {
                ["name"] = p.Name, ["type"] = p.Type, ["self_weight"] = p.SelfWeight, ["auto_lateral"] = p.Extra.Count > 0 || p.Auto is not null, ["lateral"] = LateralTools.Lateral(p),
                ["loads"] = m.LineLoads.Count(l => l.Pattern == p.Name) + m.AreaLoads.Count(l => l.Pattern == p.Name) + m.PointLoads.Count(l => l.Pattern == p.Name),
            }).ToArray()),
            ["pattern_types"] = new JsonArray(ProgramOptions.PatternTypes(m.Target).Select(t => (JsonNode)t).ToArray()),
            // The shell uniform load sets the .e2k holds (Assign > Shell Loads > Uniform Load Sets lists them).
            ["load_sets"] = new JsonArray(LoadSets.Sets(m).Keys.Select(k => (JsonNode)k).ToArray()),
            ["load_cases"] = new JsonArray(m.LoadCases.Select(c => (JsonNode)new JsonObject { ["name"] = c.Name, ["type"] = Value(c.Lines, "TYPE") ?? "" }).ToArray()),
            ["combinations"] = new JsonArray(m.Combos.Select(c => (JsonNode)new JsonObject
            {
                ["name"] = c.Name, ["type"] = Value(c.Lines, "TYPE") ?? "Linear Add", ["notes"] = c.Notes ?? DesignSelections.SapSaid(m, c, "Notes"), ["auto"] = c.Auto || DesignSelections.SapSaid(m, c, "AutoDesign") == "Yes",
                ["cases"] = new JsonArray(c.Lines.Where(l => l.Count >= 2 && l[0] is "LOADCASE" or "LOADCOMBO").Select(l => (JsonNode)new JsonObject
                {
                    ["case"] = E2kText.Unquote(l[1]), ["factor"] = E2kText.TryNumber(E2kText.Value(l, "SF"), out var f) ? f : 1,
                }).ToArray()),
            }).ToArray()),
        };
    }

    private static string? Value(List<List<string>> lines, string key)
    {
        foreach (var line in lines) if (E2kText.Value(line, key) is { } v) return v;
        return null;
    }

    // ---- stories and grids ----

    private static JsonNode DefineStories(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        // The stories of one tower (Edit Towers, Stories and Grid Systems): by their full names from here on.
        var tower = Opt(a, "tower") ?? (link.Model.Towers is [var only] ? only.Name : null);
        if (link.Model.Towers is { } towers && towers.Find(t => t.Name == tower) is null) throw new ToolInputException($"Give 'tower', one of {string.Join(", ", towers.Select(t => t.Name))}.");
        if (link.Model.Towers is null && tower is not null) throw new ToolInputException("The model does not allow several towers.");
        string Full(string name) => tower is null || Towers.Plain(link.Model, tower, name) != name ? name : Towers.Full(link.Model, tower, name);
        var rows = a.GetProperty("stories").EnumerateArray().Select(s => (Name: Full(Need(s, "name")), Height: NeedNum(s, "height"), Was: Opt(s, "was") is { } w ? Full(w) : null)).ToList();
        if (rows.Count == 0) throw new ToolInputException("A model needs one story above the base at least.");
        var names = rows.Select(r => r.Name).ToList();
        var lowest = tower is null ? link.Model.Stories[0] : Towers.StoriesOf(link.Model, tower)[0];
        var baseName = Opt(a, "base_name") is { } called ? Full(called) : lowest.Name;
        if (names.Concat([baseName]).GroupBy(n => n, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } twice) throw new ToolInputException($"Two stories are named '{twice.Key}'.");
        if (rows.FirstOrDefault(r => r.Height <= 0) is { Name.Length: > 0 } flat) throw new ToolInputException($"Story '{flat.Name}' needs a height above 0.");
        if (link.Model.Target == ProgramOptions.Sap2000) SapStoryFields(link.Model, a);
        if (link.Model.Target == ProgramOptions.Safe) SafeStoryFields(link.Model, a);
        var keep = Kept(link.Model, a, rows);
        var given = a.GetProperty("stories").EnumerateArray().ToList();
        if (link.Model.Target != ProgramOptions.Sap2000) return link.Edit(m => SetStories(m, rows, given, keep, baseName, Num(a, "base_elevation"), tower));
        return link.EditWhole(m => SetSapLevels(m, rows, (baseName, Num(a, "base_elevation") ?? m.Stories[0].Elevation, a.TryGetProperty("base_was", out _) ? Opt(a, "base_was") : m.Stories[0].Name)));
    }

    /// <summary>Define Stories on a SAP2000 model, whose stories are its Z grid lines: the joints on a line go with it, all else keeps
    /// its name, loads and joints. Moving a level the way a story moves gave a frame another name and lost joint loads where a joint
    /// lay a hair off the level (Model-B's joints at 11.599999999999998; found on P01 and Model-B, 2026-12-24). A line deleted goes
    /// alone, as in SAP2000's Grids form; only one above all that are kept goes with what stands on it, for the joints up there would make a level again.</summary>
    private static (StructuralModel, JsonNode) SetSapLevels(StructuralModel m, List<(string Name, double Height, string? Was)> rows, (string Name, double At, string? Was) lowest)
    {
        double At(string name) => m.Elevation(m.Stories.FindIndex(s => s.Name == name));
        var levels = new List<(string Name, double To, string? Was)> { lowest };
        foreach (var r in rows) levels.Add((r.Name, Math.Round(levels[^1].To + r.Height, 10), r.Was));
        for (var i = 0; i < levels.Count; i++) if (!m.Stories.Exists(s => s.Name == levels[i].Was)) levels[i] = levels[i] with { Was = null };
        if (levels.Where(l => l.Was is not null).GroupBy(l => l.Was).FirstOrDefault(g => g.Count() > 1) is { } twice) throw new ToolInputException($"'{twice.Key}' is the 'was' of two stories.");
        JsonNode? said = null;
        var top = m.Stories.FindLastIndex(s => levels.Exists(l => l.Was == s.Name));
        if (top < m.Stories.Count - 1)
        {
            var stay = m.Stories.Take(Math.Max(top, 0) + 1).Skip(1).Select(s => s.Name).ToList();
            var heights = stay.Select(At).Prepend(m.Stories[0].Elevation).ToList();
            var none = JsonDocument.Parse("{}").RootElement;
            said = SetStories(m, stay.Select((n, i) => (n, heights[i + 1] - heights[i], (string?)n)).ToList(), stay.Select(_ => none).ToList(), [], m.Stories[0].Name, null);
        }
        var moves = levels.Where(l => l.Was is not null).Select(l => (At(l.Was!), (double?)l.To, l.Name == l.Was ? null : l.Name)).ToList();
        moves.AddRange(m.Stories.Where(s => !levels.Exists(l => l.Was == s.Name)).Select(s => (At(s.Name), (double?)null, (string?)null)));
        m = CsiProMax.S2k.SapLabels.MoveLevels(m, moves, levels.Where(l => l.Was is null).Select(l => (l.Name, l.To)).ToList());
        return (m, said ?? Done($"{rows.Count} stories above {lowest.Name}"));
    }

    private static JsonNode SetStories(StructuralModel m, List<(string Name, double Height, string? Was)> rows, List<JsonElement> given, HashSet<string> keep, string baseName, double? baseAt, string? tower = null)
    {
        // The levels of the tower alone; the others' stay as they are, before and after them in the list.
        var first = tower is null ? 0 : m.Stories.FindIndex(s => s.Tower == tower);
        bool Own(Story s) => tower is null || s.Tower == tower;
        var oldBase = m.Stories[first];
        // Lowest first, as the save does them (EdbSave.KeptStories.cs).
        var stay = m.Stories.Select(s => s.Name).Where(keep.Contains).ToList().Select(n => CsiProMax.Model.StoryKeep.Apply(m, n)!).ToList();
        var kept = rows.Where(r => r.Was is not null).Select(r => r.Was!).ToHashSet(StringComparer.Ordinal);
        var gone = m.Stories.Skip(first + 1).Where(Own).Select(s => s.Name).Where(n => !kept.Contains(n)).ToHashSet(StringComparer.Ordinal);
        var rename = rows.Where(r => r.Was is not null && r.Was != r.Name).ToDictionary(r => r.Was!, r => r.Name, StringComparer.Ordinal);
        if (baseName != oldBase.Name) rename[oldBase.Name] = baseName;
        // What stood on a story that is gone goes with it, as it does in ETABS.
        var (removed, supports) = CsiProMax.Model.StorySpans.DropStories(m, gone);
        string R(string s) => rename.TryGetValue(s, out var n) ? n : s;
        foreach (var x in m.LineAssigns) x.Story = R(x.Story);
        foreach (var x in m.AreaAssigns) x.Story = R(x.Story);
        foreach (var x in m.PointAssigns) x.Story = R(x.Story);
        foreach (var x in m.LineLoads) x.Story = R(x.Story);
        foreach (var x in m.AreaLoads) x.Story = R(x.Story);
        foreach (var x in m.PointLoads) x.Story = R(x.Story);
        CsiProMax.Model.EtabsObjects.StoriesChanged(m, rename, gone);
        var old = m.Stories.ToDictionary(s => s.Name, StringComparer.Ordinal);
        var list = new List<Story> { new() { Name = baseName, Tower = oldBase.Tower, Elevation = baseAt ?? oldBase.Elevation, Extra = oldBase.Extra } };
        var splices = new List<(string, bool, double, string?)>();
        for (var i = 0; i < rows.Count; i++)
        {
            var r = rows[i]; var g = given[i];
            var was = r.Was is not null && old.TryGetValue(r.Was, out var s) ? s : null;
            var story = new Story { Name = r.Name, Tower = oldBase.Tower, Height = r.Height, Extra = was?.Extra.ToList() ?? [] };
            if (g.TryGetProperty("master", out _) || g.TryGetProperty("similar_to", out _))
                StoryGridOptions.SetMaster(story, g.Flag("master", StoryGridOptions.IsMaster(story)), Opt(g, "similar_to") is { } sim && !sim.Equals("None", StringComparison.OrdinalIgnoreCase) ? tower is null || Towers.Plain(m, tower, sim) != sim ? sim : Towers.Full(m, tower, sim) : null);
            else if (StoryGridOptions.SimilarTo(story) is { } sim2 && rename.TryGetValue(sim2, out var to)) StoryGridOptions.SetMaster(story, false, to);
            // A story similar to one that is gone is similar to none, as the file says once it is deleted (00-base, 2026-12-23).
            else if (StoryGridOptions.SimilarTo(story) is { } sim3 && gone.Contains(sim3)) StoryGridOptions.SetMaster(story, false, null);
            var before = was is null ? (false, 0d, (string?)null) : StoryGridOptions.Splice(m, was.Name);
            splices.Add((r.Name, g.Flag("splice", before.Item1), Num(g, "splice_height") ?? before.Item2, g.TryGetProperty("color", out _) ? Opt(g, "color") : before.Item3));
            list.Add(story);
        }
        var number = list.Count - 1;
        list = [.. m.Stories.Take(first), .. list, .. m.Stories.Skip(first).SkipWhile(s => Own(s))];
        // Columns and walls over more than one story keep their ends where they are, as ETABS does (S02, Ahmed 2026-12-05).
        CsiProMax.Model.StorySpans.Keep(m, m.Stories.Select(x => x.Name).ToList(), list.Select(x => x.Name).ToList(), rename);
        // Each story's level before the change, under its name after it, so a curve point on a story below stays there.
        var levels = new Dictionary<string, double>(StringComparer.Ordinal);
        for (var i = 0; i < m.Stories.Count; i++) if (!gone.Contains(m.Stories[i].Name)) levels[R(m.Stories[i].Name)] = m.Elevation(i);
        m.Stories = list;
        PanelObjects.FollowStories(m, levels, rename, gone);
        CsiProMax.Model.EtabsObjects.FollowLevels(m, levels);
        StoryGridOptions.SetSplices(m, splices);
        return Done($"{number} stories above {baseName}" + (gone.Count > 0 ? $"; {gone.Count} deleted with {removed} objects on them" : "")
            + string.Concat(stay.Select(s => $"; {s.Gone} deleted and its {s.Objects} objects kept where they are, on the story above it, under new labels"))
            + (supports > 0 ? $"; {supports} supports went with the objects that stood on them, as {Csi.Name} does it: assign supports to what stands there now" : ""));
    }

    /// <summary>The stories deleted with Keep Existing Structure at Story (ETABS 23.2's saves ST2K and ST3K, 2026-12-23). The top story's
    /// objects go to the story below, above its level (F03, 2026-12-31); the model's only story is refused. So is a height for the story above that leaves the
    /// deleted one's out: the stories above would come down onto what is kept.</summary>
    private static HashSet<string> Kept(StructuralModel m, JsonElement a, List<(string Name, double Height, string? Was)> rows)
    {
        var keep = a.TryGetProperty("keep_structure", out var k) && k.ValueKind == JsonValueKind.Array ? k.EnumerateArray().Select(x => x.GetString() ?? "").ToHashSet(StringComparer.Ordinal) : [];
        if (keep.Count == 0) return keep;
        if (m.Target is ProgramOptions.Sap2000 or ProgramOptions.Safe) throw new ToolInputException($"{StructuralModel.TargetName(m.Target)} has no Keep Existing Structure at Story: leave keep_structure out.");
        var names = m.Stories.Select(s => s.Name).ToList();
        foreach (var n in keep)
        {
            var at = names.IndexOf(n);
            if (at < 1 || m.IsBase(at)) throw new ToolInputException($"The model has no story '{n}' above the base to delete.");
            if (rows.Exists(r => r.Was == n)) throw new ToolInputException($"Story '{n}' is in keep_structure, so it is deleted: leave it out of stories.");
            var up = at + 1;
            while (up < names.Count && !m.IsBase(up) && keep.Contains(names[up])) up++;
            if (up >= names.Count || m.IsBase(up))
            {
                var down = at - 1;
                while (!m.IsBase(down) && keep.Contains(names[down])) down--;
                if (m.IsBase(down)) throw new ToolInputException($"No other story is left to keep the objects of '{n}' on. Move them to another story first, or delete them with it.");
                if (!rows.Exists(r => r.Was == names[down])) throw new ToolInputException($"The objects of '{n}' go to '{names[down]}', which is deleted too. Delete one of the two first.");
                continue;
            }
            var above = rows.FindIndex(r => r.Was == names[up]);
            if (above < 0) throw new ToolInputException($"The objects of '{n}' go to '{names[up]}', which is deleted too. Delete one of the two first.");
            var (was, sum) = (m.Stories[up].Height, Enumerable.Range(at, up - at + 1).Sum(i => m.Stories[i].Height));
            if (Math.Abs(rows[above].Height - was) < 1e-9) throw new ToolInputException($"'{names[up]}' takes the height of '{n}' when its structure is kept: give it the height {N(sum)}.");
        }
        return keep;
    }

    /// <summary>
    /// SAP2000 has no stories: the Engine keeps a SAP2000 model's levels as stories (Z grid lines and groups in the file),
    /// and its .SDB has no place for Story Data's master story, similar to, splice story, splice height or story colour.
    /// define_stories with one of them changed the Engine's model on P01 and Model-B and nothing reached the .SDB (silent
    /// drops, every-command test 2026-12-14; Ahmed: a change is written or refused by name). A changed field is refused;
    /// the values the story has now (as model_definitions gives them) sent back pass, so a form sends what it shows.
    /// </summary>
    private static void SapStoryFields(StructuralModel m, JsonElement a)
    {
        foreach (var g in a.GetProperty("stories").EnumerateArray())
        {
            var name = Opt(g, "was") ?? Opt(g, "name") ?? "";
            var old = m.Stories.Skip(1).FirstOrDefault(s => s.Name == name);
            var master = old is not null && StoryGridOptions.IsMaster(old);
            var similar = old is null ? null : StoryGridOptions.SimilarTo(old);
            var splice = old is null ? (false, 0d, (string?)null) : StoryGridOptions.Splice(m, old.Name);
            void Refuse(string what, string field) =>
                throw new ToolInputException($"SAP2000 has no {what}: it has no stories (the Engine keeps a SAP2000 model's levels as Z grid lines), so story {name}'s {field} has no place in its model file. Leave {field} out on a SAP2000 model.");
            if (g.TryGetProperty("master", out _) && g.Flag("master", master) != master) Refuse("master stories", "master");
            if (g.TryGetProperty("similar_to", out _) && (Opt(g, "similar_to") is { } sim && !sim.Equals("None", StringComparison.OrdinalIgnoreCase) ? sim : null) != similar) Refuse("similar stories", "similar_to");
            if (g.TryGetProperty("splice", out _) && g.Flag("splice", splice.Item1) != splice.Item1) Refuse("splice stories", "splice");
            if (Num(g, "splice_height") is { } h && Math.Abs(h - splice.Item2) > 1e-9) Refuse("splice stories", "splice_height");
            if (g.TryGetProperty("color", out _) && (Opt(g, "color") ?? "") != (splice.Item3 ?? "")) Refuse("story colours", "color");
        }
    }

    /// <summary>
    /// SAFE's story is its grid system's datum (its own .f2k has no Story Definitions table: Grid Definitions - General's
    /// Datum Name, Story Name Below and Story Height Below), so it has no master or similar stories. A changed master or
    /// similar_to on a SAFE model is refused, the values the story has now pass (the SAFE every-command test counted them
    /// as failures, Ahmed 2026-12-17: hide what SAFE has not).
    /// </summary>
    private static void SafeStoryFields(StructuralModel m, JsonElement a)
    {
        var safe = StructuralModel.TargetName(ProgramOptions.Safe);
        foreach (var g in a.GetProperty("stories").EnumerateArray())
        {
            var name = Opt(g, "was") ?? Opt(g, "name") ?? "";
            var old = m.Stories.Skip(1).FirstOrDefault(s => s.Name == name);
            var master = old is not null && StoryGridOptions.IsMaster(old);
            var similar = old is null ? null : StoryGridOptions.SimilarTo(old);
            if (g.TryGetProperty("master", out _) && g.Flag("master", master) != master)
                throw new ToolInputException($"{safe} has no master stories: its story is its grid system's datum, so story {name}'s master has no place in its model. Leave master out on a {safe} model.");
            if (g.TryGetProperty("similar_to", out _) && (Opt(g, "similar_to") is { } sim && !sim.Equals("None", StringComparison.OrdinalIgnoreCase) ? sim : null) != similar)
                throw new ToolInputException($"{safe} has no similar stories: its story is its grid system's datum, so story {name}'s similar_to has no place in its model. Leave similar_to out on a {safe} model.");
        }
    }

    private static JsonNode DefineGrids(JsonElement a, ICsiLink e)
    {
        var sap = Offline(e).Model.Target == "sap2000";
        var rows = a.GetProperty("grids").EnumerateArray().Select(g => (Label: sap ? Opt(g, "label") ?? "" : Need(g, "label"), Dir: Need(g, "direction").ToUpperInvariant(), At: NeedNum(g, "coordinate"),
            Visible: g.TryGetProperty("visible", out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : (bool?)null, Bubble: Opt(g, "bubble"))).ToList();
        // SAP2000's own new models have lines with no label, and one label on an X and on a Y line (its Beam template): its form's OK was refused on
        // them (found with the saves of every template, Ahmed 2027-01-02). Lines sent with no label are the model's own such ones, in turn.
        var blanks = rows.Where(r => r.Label.Length == 0).ToList();
        rows.RemoveAll(r => r.Label.Length == 0);
        if (rows.FirstOrDefault(r => r.Dir is not ("X" or "Y")) is { Label.Length: > 0 } bad) throw new ToolInputException($"Grid {bad.Label}: the direction is X or Y.");
        if (rows.GroupBy(r => sap ? r.Label + "|" + r.Dir : r.Label, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } twice) throw new ToolInputException($"Two grid lines are labelled '{twice.First().Label}'.");
        // The program files hold a label in double quotes, so one with a double quote in it cannot be written (edit carry, 2026-12-04).
        if (rows.FirstOrDefault(r => r.Label.Contains('"')) is { Label.Length: > 0 } quoted) throw new ToolInputException($"Grid {quoted.Label}: a grid label cannot hold a double quote.");
        // SAP2000 keeps the bubble size on each grid line (GRID LINES BubbleSize), so with no lines it has nowhere to go
        // (edit carry, 2026-12-04).
        if (Num(a, "bubble_size") is > 0 && Offline(e).Model.Target == "sap2000" && rows.Count + blanks.Count == 0)
            throw new ToolInputException("SAP2000 keeps the bubble size on each grid line; with no grid lines there is no bubble size to set.");
        return Offline(e).Edit(m =>
        {
            // The model's first grid system only: the lines of its other systems stay as they are (define_grid_system's).
            var others = m.Grids.Where(g => !IsFirstSystem(m, g)).ToList();
            var mine = m.Grids.Where(g => IsFirstSystem(m, g)).ToList();
            // A grid line with no label (SAP2000 allows one: Model-B's GLOBAL has a Y line at 0 with a blank GridID) cannot be
            // named in the list, so it is kept as it is, in its place; dropped, the save planned deleting it (every-option
            // test on Model-B, 2026-12-16).
            var unnamed = mine.Where(g => string.IsNullOrEmpty(g.Label)).ToList();
            // A second line at the place of another was refused only at the save (one-file test, 2027-01-02): said here, where it is typed. Two that the
            // file itself has stay.
            if (sap)
                foreach (var g in rows.Concat(blanks).GroupBy(r => (r.Dir, r.At)).Where(g => g.Count() > 1 && g.Count() > mine.Count(x => x.Direction == g.Key.Dir && x.Coordinate == g.Key.At)))
                    throw new ToolInputException($"Two {g.Key.Dir} grid lines are at {g.Key.At.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture)} ({string.Join(" and ", g.Select(r => r.Label.Length > 0 ? r.Label : "one with no label"))}): give each a place of its own.");
            if (blanks.Count > 0)
            {
                var (had, sent) = (unnamed.ToList(), new List<GridLine>());
                foreach (var b in blanks)
                {
                    var g = had.Find(x => x.Direction == b.Dir);
                    if (g is not null) had.Remove(g);
                    else { var end = mine.FindLastIndex(x => x.Direction == b.Dir); g = new GridLine { Direction = b.Dir }; mine.Insert(end >= 0 ? end + 1 : b.Dir == "X" ? 0 : mine.Count, g); }
                    g.Coordinate = b.At;
                    if (b.Visible is not null || b.Bubble is not null) StoryGridOptions.SetGrid(g, b.Visible ?? StoryGridOptions.Visible(g), b.Bubble ?? StoryGridOptions.Bubble(g));
                    sent.Add(g);
                }
                foreach (var gone in had) mine.Remove(gone);
                unnamed = [.. mine.Where(sent.Contains)];
            }
            var old = mine.Where(g => !string.IsNullOrEmpty(g.Label)).ToDictionary(g => g.Label + "|" + g.Direction, StringComparer.Ordinal);
            var place = mine.Select((g, i) => (g, i)).Where(x => !string.IsNullOrEmpty(x.g.Label)).ToDictionary(x => x.g.Label + "|" + x.g.Direction, x => x.i, StringComparer.Ordinal);
            m.Grids = [];
            // Lines the model has keep their place in the file's order, so lines sent back as they are change nothing (the
            // every-command test 2026-12-06 sent the run copy's own lines back: sorted afresh they differed from the .EDB in
            // order alone, which the .EDB writer does not count, a silent drop). A new line goes in among its direction's
            // lines by ordinate (X before Y when the model has none).
            var ordered = new List<(string Label, string Dir, double At, bool? Visible, string? Bubble)>();
            foreach (var (r, _) in rows.Where(r => place.ContainsKey(r.Label + "|" + r.Dir)).Select(r => (r, place[r.Label + "|" + r.Dir]))
                .Concat(unnamed.Select(g => (("", g.Direction, g.Coordinate, (bool?)null, (string?)null), mine.IndexOf(g)))).OrderBy(x => x.Item2))
                ordered.Add(r);
            foreach (var r in rows.Where(r => !place.ContainsKey(r.Label + "|" + r.Dir)).OrderBy(r => r.Dir, StringComparer.Ordinal).ThenBy(r => r.At))
            {
                var after = ordered.FindIndex(o => o.Dir == r.Dir && o.At > r.At);
                var last = ordered.FindLastIndex(o => o.Dir == r.Dir);
                ordered.Insert(after >= 0 ? after : last >= 0 ? last + 1 : r.Dir == "X" ? (ordered.FindIndex(o => o.Dir != "X") is var y && y >= 0 ? y : ordered.Count) : ordered.Count, r);
            }
            var keep = new Queue<GridLine>(unnamed);
            foreach (var r in ordered)
            {
                if (r.Label.Length == 0) { m.Grids.Add(keep.Dequeue()); continue; } // an unlabelled line, as the model had it
                m.AddGrid(r.Label, r.Dir, r.At);
                if (old.TryGetValue(r.Label + "|" + r.Dir, out var was)) m.Grids[^1].Extra = was.Extra;
                if (r.Visible is not null || r.Bubble is not null)
                    StoryGridOptions.SetGrid(m.Grids[^1], r.Visible ?? StoryGridOptions.Visible(m.Grids[^1]), r.Bubble ?? StoryGridOptions.Bubble(m.Grids[^1]));
            }
            m.Grids.AddRange(others);
            // SAP2000's Define Grid System Data shows GLOBAL as the name: naming it is no rename (every-button run, Ahmed 2026-12-30).
            // A name of blanks is no name: the text file loses it (edit carry, 2026-12-31), and the forms ask for one.
            if (Opt(a, "system_name") is { } typed && string.IsNullOrWhiteSpace(typed)) throw new ToolInputException("A grid system needs a name.");
            if (Opt(a, "system_name") is { } sys && sys != m.GridSystem && !(m.Target == "sap2000" && sys.Equals("GLOBAL", StringComparison.OrdinalIgnoreCase)))
            {
                // SAP2000's grids belong to a coordinate system (GLOBAL), which has no grid system name to keep.
                if (m.Target == "sap2000") throw new ToolInputException("SAP2000 has no grid system name: its grid lines belong to the GLOBAL coordinate system.");
                // ETABS 23.2 renames the system wherever it is named: its grid lines and the default dimension lines
                // (DIMLINE DEFAULTSYSTEM), as its export of FS19 shows (2026-12-16).
                var wasSystem = m.GridSystem;
                foreach (var g in m.Grids) if (g.System == wasSystem) g.System = sys;
                foreach (var d in m.DimensionLines ?? []) if (d.DefaultSystem == wasSystem) d.DefaultSystem = sys;
                foreach (var g in m.GeneralGrids ?? []) if (g.System == wasSystem) g.System = sys;
                // Its reference points and planes too (00-base, every option in a row, 2026-12-23).
                foreach (var g in m.ReferencePoints ?? []) if (g.System == wasSystem) g.System = sys;
                foreach (var g in m.ReferencePlanes ?? []) if (g.System == wasSystem) g.System = sys;
                m.GridSystem = sys;
            }
            if (Num(a, "bubble_size") is double size && size > 0) StoryGridOptions.Set(m.GridSystemExtra, "BUBBLESIZE", E2kText.Number(size), quoted: false);
            return Done($"{rows.Count(r => r.Dir == "X")} X and {rows.Count(r => r.Dir == "Y")} Y grid lines");
        });
    }

    private static bool IsFirstSystem(StructuralModel m, GridLine g) => string.IsNullOrEmpty(g.System) || g.System == m.GridSystem;

    // One grid system's GRIDSYSTEM words and its reference points and planes, in the model's length (define_grid_system's
    // own words, so the form writes back what it read). The first system's reference geometry may carry no system name.
    private static JsonObject GridSystemData(StructuralModel m, string name, List<string> extra, bool first)
    {
        double Word(string key) => E2kText.TryNumber(StoryGridOptions.Get(extra, key), out var v) ? v : 0;
        bool Mine(string? system) => system == name || (first && string.IsNullOrEmpty(system));
        return new JsonObject
        {
            ["name"] = name, ["type"] = StoryGridOptions.Get(extra, "TYPE") ?? "CARTESIAN",
            ["origin_x"] = Word("UX"), ["origin_y"] = Word("UY"), ["rotation"] = Word("RZ"), ["bubble_size"] = Word("BUBBLESIZE"),
            ["top_story"] = StoryGridOptions.Get(extra, "TOPSTORY"), ["bottom_story"] = StoryGridOptions.Get(extra, "BOTTOMSTORY"),
            ["general_grids"] = new JsonArray((m.GeneralGrids ?? []).Where(g => Mine(g.System)).Select(g => (JsonNode)new JsonObject { ["label"] = g.Label, ["x1"] = g.X1, ["y1"] = g.Y1, ["x2"] = g.X2, ["y2"] = g.Y2, ["visible"] = g.Visible, ["bubble"] = g.BubbleAtEnd ? "End" : "Start" }).ToArray()),
            ["reference_points"] = new JsonArray((m.ReferencePoints ?? []).Where(r => Mine(r.System)).Select(r => (JsonNode)new JsonObject { ["x"] = r.X, ["y"] = r.Y, ["visible"] = r.Visible }).ToArray()),
            ["reference_planes"] = new JsonArray((m.ReferencePlanes ?? []).Where(r => Mine(r.System)).Select(r => (JsonNode)new JsonObject { ["z"] = r.Z, ["label"] = r.Label, ["visible"] = r.Visible }).ToArray()),
        };
    }

    /// <summary>A grid system as Define > Grid System Data holds it (forms thread 2026-12-14; ETABS's E4 save: G2 new at
    /// 10000,5000 mm turned 30 degrees, G3 a copy of G1, G1 with a reference plane, a point and a story range). Its
    /// GRIDSYSTEM line is written in ETABS's order: TYPE, UX UY RZ (left out when all 0), BUBBLESIZE, TOPSTORY BOTTOMSTORY.</summary>
    private static JsonNode DefineGridSystem(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        if (link.Model.Target is ProgramOptions.Sap2000)
            throw new ToolInputException("Grid systems with an origin, rotation and story range are ETABS's (Define > Grid System Data)."); // ETABS itself
        var name = Need(a, "name");
        if (name.Contains('"')) throw new ToolInputException("A grid system's name cannot hold a double quote.");
        var wanted = Opt(a, "type")?.ToUpperInvariant();
        if (wanted is not (null or "CARTESIAN" or "CYLINDRICAL")) throw new ToolInputException($"A grid system is Cartesian or Cylindrical, not {Opt(a, "type")}.");
        var delete = a.TryGetProperty("delete", out var del) && del.ValueKind == JsonValueKind.True;
        return link.Edit(m =>
        {
            var first = name == m.GridSystem;
            var def = m.MoreGridSystems.Find(g => g.Name == name);
            if (delete)
            {
                if (first) throw new ToolInputException($"{name} is the model's first grid system, which ETABS keeps."); // ETABS itself
                if (def is null) throw new ToolInputException($"The model has no grid system {name}.");
                m.MoreGridSystems.Remove(def);
                m.Grids.RemoveAll(g => g.System == name);
                m.GeneralGrids?.RemoveAll(g => g.System == name);
                m.ReferencePlanes?.RemoveAll(r => r.System == name);
                m.ReferencePoints?.RemoveAll(r => r.System == name);
                return Done($"grid system {name} deleted");
            }
            List<string> extra;
            if (first) extra = m.GridSystemExtra;
            else if (def is not null) extra = def.Extra;
            else
            {
                List<string> from = m.GridSystemExtra;
                if (Opt(a, "copy_of") is { } like)
                {
                    from = like == m.GridSystem ? m.GridSystemExtra : m.MoreGridSystems.Find(g => g.Name == like)?.Extra ?? throw new ToolInputException($"The model has no grid system {like} to copy.");
                    foreach (var g in m.Grids.Where(g => like == m.GridSystem ? IsFirstSystem(m, g) : g.System == like).ToList())
                        m.Grids.Add(new GridLine { Label = g.Label, Direction = g.Direction, Coordinate = g.Coordinate, System = name, Extra = [.. g.Extra] });
                    foreach (var g in (m.GeneralGrids ?? []).Where(g => g.System == like).ToList()) m.GeneralGrids!.Add(g.In(name));
                }
                def = new GridSystemDef { Name = name, Extra = [.. from] };
                if (Opt(a, "copy_of") is null)
                {
                    foreach (var k in new[] { "UX", "UY", "RZ", "TOPSTORY", "BOTTOMSTORY" }) StoryGridOptions.Set(def.Extra, k, null);
                    StoryGridOptions.Set(def.Extra, "TYPE", wanted ?? "CARTESIAN");
                }
                m.MoreGridSystems.Add(def);
                extra = def.Extra;
            }
            double Word(string key) => E2kText.TryNumber(StoryGridOptions.Get(extra, key), out var v) ? v : 0;
            var (ux, uy, rz) = (Num(a, "origin_x") ?? Word("UX"), Num(a, "origin_y") ?? Word("UY"), Num(a, "rotation") ?? Word("RZ"));
            var bubble = Num(a, "bubble_size") is double b && b > 0 ? b : Word("BUBBLESIZE");
            string? top = StoryGridOptions.Get(extra, "TOPSTORY"), bottom = StoryGridOptions.Get(extra, "BOTTOMSTORY");
            if (a.TryGetProperty("top_story", out _) || a.TryGetProperty("bottom_story", out _)) (top, bottom) = (Opt(a, "top_story"), Opt(a, "bottom_story"));
            var stories = m.Stories.Select(st => st.Name).ToList();
            if (top is not null || bottom is not null)
            {
                top ??= stories[^1]; bottom ??= stories[0];
                int t = stories.IndexOf(top), u = stories.IndexOf(bottom);
                if (t < 0 || u < 0) throw new ToolInputException($"The model has no story {(t < 0 ? top : bottom)}.");
                if (t < u) throw new ToolInputException($"The top story {top} is below the bottom story {bottom}.");
                if (t == stories.Count - 1 && u == 0) top = bottom = null;
            }
            var typeWords = (StoryGridOptions.Get(extra, "TYPE") ?? "CARTESIAN").ToUpperInvariant();
            if (wanted is not null && wanted != typeWords) throw new ToolInputException($"{name} is {typeWords.ToLowerInvariant()}: a system keeps its type, so add a new one.");
            var cylindrical = typeWords == "CYLINDRICAL";
            var words = new List<string> { "TYPE", E2kText.Quote(typeWords) };
            if (ux != 0 || uy != 0 || rz != 0) words.AddRange(["UX", N(ux), "UY", N(uy), "RZ", N(rz)]);
            if (bubble > 0) words.AddRange(["BUBBLESIZE", N(bubble)]);
            if (top is not null) words.AddRange(["TOPSTORY", E2kText.Quote(top), "BOTTOMSTORY", E2kText.Quote(bottom!)]);
            extra.Clear();
            extra.AddRange(words);
            if (a.TryGetProperty("grids", out var gridsEl) && gridsEl.ValueKind == JsonValueKind.Array)
            {
                var rows = gridsEl.EnumerateArray().Select(g => (Label: Need(g, "label"), Dir: Need(g, "direction").ToUpperInvariant(), At: NeedNum(g, "coordinate"),
                    Visible: g.TryGetProperty("visible", out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : true, Bubble: Opt(g, "bubble"))).ToList();
                if (rows.FirstOrDefault(r => cylindrical ? r.Dir is not ("R" or "T") : r.Dir is not ("X" or "Y")) is { Label.Length: > 0 } bad)
                    throw new ToolInputException($"Grid {bad.Label}: the direction is {(cylindrical ? "R or T in a cylindrical" : "X or Y in a cartesian")} system.");
                if (rows.GroupBy(r => r.Label + "|" + r.Dir, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } twice) throw new ToolInputException($"Two grid lines are labelled '{twice.Key.Split('|')[0]}'.");
                if (rows.FirstOrDefault(r => r.Label.Contains('"')) is { Label.Length: > 0 } quoted) throw new ToolInputException($"Grid {quoted.Label}: a grid label cannot hold a double quote.");
                m.Grids.RemoveAll(g => first ? IsFirstSystem(m, g) : g.System == name);
                foreach (var r in rows.OrderBy(r => r.Dir is "X" or "R" ? 0 : 1))
                {
                    var line = new GridLine { Label = r.Label, Direction = r.Dir, Coordinate = r.At, System = first ? null : name };
                    StoryGridOptions.SetGrid(line, r.Visible, r.Bubble ?? (r.Dir == "Y" ? "Start" : "End"));
                    m.Grids.Add(line);
                }
            }
            if (a.TryGetProperty("general_grids", out var generalEl) && generalEl.ValueKind == JsonValueKind.Array)
            {
                // Grid System Data's General Grids, lines at any angle in the system's own axes (Ahmed 2026-12-23).
                var lines = generalEl.EnumerateArray().Select(g => new GeneralGridLine
                {
                    System = name, Label = Need(g, "label"), X1 = NeedNum(g, "x1"), Y1 = NeedNum(g, "y1"), X2 = NeedNum(g, "x2"), Y2 = NeedNum(g, "y2"),
                    Visible = !(g.TryGetProperty("visible", out var v) && v.ValueKind == JsonValueKind.False), BubbleAtEnd = !string.Equals(Opt(g, "bubble"), "Start", StringComparison.OrdinalIgnoreCase),
                }).ToList();
                if (lines.Count > 0 && cylindrical) throw new ToolInputException($"{name} is a cylindrical grid system, which has no general grid lines.");
                if (lines.Find(l => l.Label.Contains('"')) is { } quoted) throw new ToolInputException($"Grid {quoted.Label}: a grid label cannot hold a double quote.");
                if (lines.Find(l => l.X1 == l.X2 && l.Y1 == l.Y2) is { } dot) throw new ToolInputException($"Grid {dot.Label}: its two ends are at one place.");
                var taken = m.Grids.Where(g => first ? IsFirstSystem(m, g) : g.System == name).Select(g => g.Label).ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var l in lines) if (!taken.Add(l.Label)) throw new ToolInputException($"Two grid lines are labelled '{l.Label}'.");
                m.GeneralGrids?.RemoveAll(g => g.System == name);
                if (lines.Count > 0) (m.GeneralGrids ??= []).AddRange(lines);
                if (m.GeneralGrids is { Count: 0 }) m.GeneralGrids = null;
            }
            if (a.TryGetProperty("reference_planes", out var planes) && planes.ValueKind == JsonValueKind.Array)
            {
                (m.ReferencePlanes ??= []).RemoveAll(r => r.System == name);
                foreach (var p in planes.EnumerateArray())
                    m.ReferencePlanes.Add(new ReferencePlane { System = name, Z = NeedNum(p, "z"), Label = Opt(p, "label") ?? "", Visible = !(p.TryGetProperty("visible", out var v) && v.ValueKind == JsonValueKind.False) });
            }
            if (a.TryGetProperty("reference_points", out var points) && points.ValueKind == JsonValueKind.Array)
            {
                (m.ReferencePoints ??= []).RemoveAll(r => r.System == name);
                foreach (var p in points.EnumerateArray())
                    m.ReferencePoints.Add(new ReferencePoint { System = name, X = NeedNum(p, "x"), Y = NeedNum(p, "y"), Visible = !(p.TryGetProperty("visible", out var v) && v.ValueKind == JsonValueKind.False) });
            }
            return Done($"grid system {name}: {string.Join(" ", words)}");
        });
    }

    // ---- materials and sections ----

    // ---- work planes ----

    /// <summary>
    /// Why a work plane is refused on this model, or null. A model opened from SAP2000's own .SDB is saved back into it,
    /// and that file keeps no work plane: the plane stayed in the Engine and was lost at the save, which the save said as
    /// "already holds the model" (0.4.113 report bug 4, Ehab 2026-12-07). ETABS has them (Draw > Working Planes, pictured
    /// in 23.2), so there they are taken and go into the .EDB as ETABS's own (EdbWorkPlanes, 2026-12-31).
    /// </summary>
    public static string? WorkPlaneRefusal(StructuralModel m)
    {
        var path = m.OpenedFrom?.Path ?? "";
        if (m.Target == ProgramOptions.Sap2000 && path.EndsWith(".sdb", StringComparison.OrdinalIgnoreCase))
        {
            var sap = StructuralModel.TargetName(ProgramOptions.Sap2000);
            return $"{sap} has no work planes, and this model is saved into {sap}'s own .SDB, which keeps none: a work plane is the Modeler's own, kept only in its file (.cpm). Draw on {sap}'s grids or a general reference line (general_reference_line) instead.";
        }
        return null;
    }

    private static JsonNode DefineWorkPlane(JsonElement a, ICsiLink e)
    {
        var (name, was) = (Need(a, "name"), Opt(a, "was"));
        var link = Offline(e);
        // A model opened from SAP2000's own .SDB is saved back into it, and the .SDB keeps no work planes (SAP2000 26.3 has
        // none: its Draw and Define menus, pc-captures/sap-kinds-am): the plane was kept in the Engine and lost at the save
        // (define_work_plane on P01 and Model-B, 0.4.113 SAP2000 report bug 4, Ehab 2026-12-07). Refused by name there.
        if (WorkPlaneRefusal(link.Model) is { } why) throw new ToolInputException(why);
        bool Has(string k) => a.TryGetProperty(k, out var v) && v.ValueKind != JsonValueKind.Null;
        if (new[] { Has("points"), Has("frames"), Has("frame") || Has("point"), Has("area") }.Count(x => x) > 1)
            throw new ToolInputException("Give the plane one way: three points, two frames, a frame and a point, or an area.");
        List<double[]>? points;
        try { points = PlaneOf(a, link.Model); }
        catch (ArgumentException ex) { throw new ToolInputException(ex.Message); }
        return link.Edit<JsonNode>(m =>
        {
            m.WorkPlanes ??= [];
            FreeName(m.WorkPlanes.Select(w => w.Name), name, was, "work plane");
            var plane = Existing(m.WorkPlanes, was, w => w.Name, "work plane");
            if (plane is null)
            {
                if (points is null) throw new ToolInputException("Give the plane: three points, two frames or an area.");
                m.WorkPlanes.Add(plane = new WorkPlane { Name = name, Points = points });
            }
            else
            {
                plane.Name = name;
                if (points is not null) plane.Points = points;
            }
            return new JsonObject { ["work_plane"] = name, ["normal"] = new JsonArray(WorkPlanes.Normal(plane).Select(v => (JsonNode)Math.Round(v, 9)).ToArray()) };
        });
    }

    /// <summary>The plane given to define_work_plane, or null when none is (a rename).</summary>
    private static List<double[]>? PlaneOf(JsonElement a, StructuralModel m)
    {
        static Xyz Point(JsonElement p) =>
            p.ValueKind == JsonValueKind.Array && p.GetArrayLength() == 3 && p.EnumerateArray().All(v => v.ValueKind == JsonValueKind.Number)
                ? new Xyz(p[0].GetDouble(), p[1].GetDouble(), p[2].GetDouble())
                : throw new ToolInputException("Each point of a work plane is [x, y, z].");
        var frames = new Lazy<List<PhysicalFrame>>(() => Physical.Frames(m).ToList());
        PhysicalFrame Frame(string n) => frames.Value.Find(f => f.Label + "@" + f.Story == n) ?? throw new ToolInputException($"There is no frame named '{n}'.");
        if (a.TryGetProperty("points", out var pts) && pts.ValueKind == JsonValueKind.Array)
            return WorkPlanes.FromPoints(pts.EnumerateArray().Select(Point).ToList());
        if (a.TryGetProperty("frames", out var fr) && fr.ValueKind == JsonValueKind.Array)
        {
            var names = fr.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.String ? x.GetString() ?? "" : "").ToList();
            if (names.Count != 2) throw new ToolInputException("A work plane takes two frames.");
            var (f1, f2) = (Frame(names[0]), Frame(names[1]));
            return WorkPlanes.FromFrames(f1.I, f1.J, f2.I, f2.J);
        }
        if (Opt(a, "frame") is { } one)
        {
            if (!a.TryGetProperty("point", out var pt)) throw new ToolInputException("With a frame, give the point off its line ('point', [x, y, z]).");
            var f = Frame(one);
            return WorkPlanes.FromPointAndFrame(Point(pt), f.I, f.J);
        }
        if (a.TryGetProperty("point", out _)) throw new ToolInputException("With a point, give the frame ('frame', its name).");
        if (Opt(a, "area") is { } area)
        {
            var found = Physical.Areas(m).FirstOrDefault(x => x.Label + "@" + x.Story == area) ?? throw new ToolInputException($"There is no area named '{area}'.");
            return WorkPlanes.FromCorners(found.Corners);
        }
        return null;
    }

    private static T Existing<T>(List<T> list, string? name, Func<T, string> named, string what) where T : class =>
        name is null ? null! : list.Find(x => named(x) == name) ?? throw new ToolInputException($"There is no {what} named '{name}'.");

    private static void FreeName(IEnumerable<string> names, string name, string? was, string what)
    {
        if (name != was && names.Contains(name, StringComparer.Ordinal)) throw new ToolInputException($"There is already a {what} named '{name}'.");
    }

    private static void Set(List<List<string>> lines, string key, string value)
    {
        foreach (var line in lines)
            for (var i = 0; i + 1 < line.Count; i += 2)
                if (line[i] == key) { line[i + 1] = value; return; }
        if (lines.Count == 0) lines.Add([]);
        lines[^1].Add(key); lines[^1].Add(value);
    }

    private static void RenameIn(StructuralModel m, string heading, string was, string name)
    {
        if (m.Passthrough.Find(s => s.Heading == heading) is not { } raw) return;
        for (var i = 0; i < raw.Lines.Count; i++) raw.Lines[i] = raw.Lines[i].Replace("\"" + was + "\"", "\"" + name + "\"", StringComparison.Ordinal);
    }

    private static JsonNode DefineMaterial(JsonElement a, ICsiLink e)
    {
        var (name, was) = (Need(a, "name"), Opt(a, "was"));
        double fc = NeedNum(a, "fc"), modulus = NeedNum(a, "elastic_modulus");
        if (fc <= 0 || modulus <= 0) throw new ToolInputException("fc and the modulus of elasticity are above 0.");
        return Offline(e).Edit(m =>
        {
            FreeName(m.Materials.Select(x => x.Name), name, was, "material");
            var material = Existing(m.Materials, was, x => x.Name, "material");
            if (material is null)
            {
                m.AddConcrete(name, fc, modulus, Num(a, "unit_weight") ?? m.ConcreteUnitWeight());
                material = m.Materials[^1];
            }
            else
            {
                if (!material.IsConcrete) throw new ToolInputException($"'{was}' is {material.Type}: the Modeler changes concrete materials only.");
                Set(material.Lines, "FC", N(fc)); Set(material.Lines, "E", N(modulus));
                if (Num(a, "unit_weight") is { } w) Set(material.Lines, "WEIGHTPERVOLUME", N(w));
            }
            if (Num(a, "poisson") is { } u) Set(material.Lines, "U", N(u));
            if (was is not null && was != name)
            {
                material.Name = name;
                // The grade is the material's own word: only one that was the name (add_material's) follows it (Ahmed's run copy, 2026-12-23).
                if (material.Get("GRADE") == was) Set(material.Lines, "GRADE", E2kText.Quote(name));
                PropertyDefs.MaterialRenamed(m, was, name);
                SafeRenameFollow.Now(m, "material", was, name);
            }
            return Done(was is null ? $"added {name}" : $"changed {name}");
        });
    }

    private static string Material(StructuralModel m, JsonElement a)
    {
        var material = Opt(a, "material") ?? ModelEdit.ConcreteOf(m);
        if (!m.Materials.Exists(x => x.Name == material)) throw new ToolInputException($"There is no material named '{material}'.");
        return material;
    }

    private static JsonNode DefineFrameSection(JsonElement a, ICsiLink e)
    {
        var (name, was, kind) = (Need(a, "name"), Opt(a, "was"), Need(a, "kind"));
        double depth = NeedNum(a, "depth"), width = NeedNum(a, "width");
        if (depth <= 0 || width <= 0) throw new ToolInputException("The depth and width are above 0.");
        return Offline(e).Edit(m =>
        {
            FreeName(m.FrameSections.Select(x => x.Name), name, was, "frame section");
            var material = Material(m, a);
            var section = Existing(m.FrameSections, was, x => x.Name, "frame section");
            if (section is null) { m.AddRectangularSection(name, material, depth, width, kind == "beam"); return Done($"added {name}"); }
            if (!section.Shape.Equals("Concrete Rectangular", StringComparison.OrdinalIgnoreCase))
                throw new ToolInputException($"'{was}' is a {section.Shape} section: the Modeler changes rectangular concrete sections only.");
            Set(section.Lines, "MATERIAL", E2kText.Quote(material)); Set(section.Lines, "D", N(depth)); Set(section.Lines, "B", N(width));
            if (was != name)
            {
                section.Name = name;
                foreach (var x in m.LineAssigns.Where(x => x.Section == was)) x.Section = name;
                foreach (var x in m.LineAssigns.SelectMany(x => x.Seconds ?? []).Where(x => x.Section == was)) x.Section = name;
                RenameIn(m, "CONCRETE SECTIONS", was!, name);
                SafeKept.SectionNow(m, was!, name);
            }
            // The form's Design Type: a beam's bars and a column's are two kinds, so another type takes that kind's own defaults
            // (the save took the section as unchanged, 2026-12-23).
            if (DefineTables.Rebar(m, name)?.GetValueOrDefault("TYPE") is { } type && type != (kind == "beam" ? "Beam" : "Column")) DefineTables.SetRebarType(m, name, kind == "beam");
            return Done($"changed {name}");
        });
    }

    private static JsonNode DefineShellSection(JsonElement a, ICsiLink e)
    {
        var (name, was, kind) = (Need(a, "name"), Opt(a, "was"), Need(a, "kind"));
        var thickness = NeedNum(a, "thickness");
        if (thickness <= 0) throw new ToolInputException("The thickness is above 0.");
        return Offline(e).Edit(m =>
        {
            FreeName(m.ShellSections.Select(x => x.Name), name, was, "slab or wall section");
            var material = Material(m, a);
            var section = Existing(m.ShellSections, was, x => x.Name, "slab or wall section");
            if (section is null)
            {
                if (kind == "wall") m.AddWallSection(name, material, thickness); else m.AddSlabSection(name, material, thickness);
                return Done($"added {name}");
            }
            Set(section.Lines, "MATERIAL", E2kText.Quote(material));
            Set(section.Lines, section.IsWall ? "WALLTHICKNESS" : section.Get("DECKSLABDEPTH") is not null ? "DECKSLABDEPTH" : "SLABTHICKNESS", N(thickness));
            if (was != name)
            {
                section.Name = name;
                foreach (var x in m.AreaAssigns.Where(x => x.Section == was)) x.Section = name;
                SafeKept.SlabNow(m, was!, name);
            }
            return Done($"changed {name}");
        });
    }

    // ---- loads ----

    private static void RenameCase(StructuralModel m, string was, string name)
    {
        foreach (var c in m.Combos)
            foreach (var line in c.Lines)
                if (line.Count >= 2 && line[0] is "LOADCASE" or "LOADCOMBO" && E2kText.Unquote(line[1]) == was) line[1] = E2kText.Quote(name);
    }

    private static void Retag(List<string> tokens, string was, string name)
    {
        for (var i = 0; i + 1 < tokens.Count; i += 2)
            if (tokens[i] == "LC" && E2kText.Unquote(tokens[i + 1]) == was) tokens[i + 1] = E2kText.Quote(name);
    }

    private static JsonNode DefineLoadPattern(JsonElement a, ICsiLink e)
    {
        var (name, was) = (Need(a, "name"), Opt(a, "was"));
        var type = ModelEdit.LoadPatternTypes.FirstOrDefault(t => t.Equals(Need(a, "type"), StringComparison.OrdinalIgnoreCase))
                   ?? throw new ToolInputException($"Load pattern types: {string.Join(", ", ModelEdit.LoadPatternTypes)}.");
        var selfWeight = Num(a, "self_weight") ?? 0;
        var position = Num(a, "position") is { } pos ? (int)pos : (int?)null;
        void Place(StructuralModel m)
        {
            if (position is not { } at || m.LoadPatterns.Find(x => x.Name == name) is not { } p) return;
            m.LoadPatterns.Remove(p);
            m.LoadPatterns.Insert(Math.Clamp(at, 0, m.LoadPatterns.Count), p);
        }
        return Offline(e).Edit(m =>
        {
            FreeName(m.LoadPatterns.Select(x => x.Name).Concat(m.Combos.Select(c => c.Name)), name, was, "load pattern or combination");
            var pattern = Existing(m.LoadPatterns, was, x => x.Name, "load pattern");
            if (pattern is null) { m.AddLoadPattern(name, type, selfWeight); Place(m); return Done($"added {name}"); }
            pattern.Type = type; pattern.SelfWeight = selfWeight;
            if (was != name)
            {
                pattern.Name = name;
                SapLoadTables.Rename(m, "pattern", was!, name);
                SapLoadTables.Rename(m, "case", was!, name);
                EtabsLoadTables.Rename(m, "pattern", was!, name);
                EtabsLoadTables.Rename(m, "case", was!, name);
                foreach (var l in m.LineLoads) Retag(l.Tokens, was!, name);
                foreach (var l in m.AreaLoads) Retag(l.Tokens, was!, name);
                foreach (var l in m.PointLoads) Retag(l.Tokens, was!, name);
                // Every case that loads the pattern follows, not only the one of its name: SAFE's own case of LIVE is named
                // Live, and lost its load once the pattern was renamed (random edits, 2026-12-23).
                foreach (var line in m.LoadCases.SelectMany(c => c.Lines))
                    for (var i = 0; i + 1 < line.Count; i += 2)
                        if (line[i] == "LOADPAT" && E2kText.Unquote(line[i + 1]) == was) line[i + 1] = E2kText.Quote(name);
                PropertyDefs.PatternRenamed(m, was!, name);
                if (m.LoadCases.Find(c => c.Name == was) is { } loadCase)
                {
                    loadCase.Name = name;
                    RenameCase(m, was!, name);
                    SafeRenameFollow.Now(m, "case", was, name);
                }
                SafeRenameFollow.Now(m, "pattern", was, name);
            }
            // The program's own pattern row the model keeps follows the change: a new type in the program's word, the new
            // self weight (a SAFE pattern changed from Prestress-Transfer to Dead kept its old row, random edits 2026-12-06).
            foreach (var (table, rows) in m.DefinitionTables ?? [])
                if (string.Equals(table, "Load Pattern Definitions", StringComparison.OrdinalIgnoreCase))
                    foreach (var row in rows.Where(r => r.GetValueOrDefault("LoadPat") == name))
                    {
                        if (!row.TryGetValue("DesignType", out var word) || !string.Equals(CsiProMax.S2k.S2kReader.PatternType(word), type, StringComparison.OrdinalIgnoreCase))
                            row["DesignType"] = CsiProMax.S2k.S2kWriter.DesignType(type);
                        row["SelfWtMult"] = CsiProMax.CsiTables.CsiTableText.Number(selfWeight);
                    }
            Place(m);
            return Done($"changed {name}");
        });
    }

    private static readonly string[] ComboTypes = ["Linear Add", "Envelope", "Absolute Add", "SRSS", "Range Add"];

    private static JsonNode DefineCombination(JsonElement a, ICsiLink e)
    {
        var (name, was) = (Need(a, "name"), Opt(a, "was"));
        var type = ComboTypes.FirstOrDefault(t => t.Equals(Opt(a, "type") ?? "Linear Add", StringComparison.OrdinalIgnoreCase))
                   ?? throw new ToolInputException($"Combination types: {string.Join(", ", ComboTypes)}.");
        var cases = a.GetProperty("cases").EnumerateArray().Select(c => (Case: Need(c, "case"), Factor: NeedNum(c, "factor"))).ToList();
        if (cases.Count == 0) throw new ToolInputException("A combination needs one load case or combination at least.");
        return Offline(e).Edit(m =>
        {
            FreeName(m.Combos.Select(c => c.Name).Concat(m.LoadCases.Select(c => c.Name)), name, was, "load case or combination");
            var lines = new List<List<string>> { new() { "TYPE", E2kText.Quote(type) } };
            foreach (var (loadCase, factor) in cases)
            {
                if (loadCase == name || loadCase == was) throw new ToolInputException("A combination can't include itself.");
                var isCase = m.LoadCases.Exists(c => c.Name == loadCase);
                if (!isCase && !m.Combos.Exists(c => c.Name == loadCase)) throw new ToolInputException($"There is no load case or combination named '{loadCase}'.");
                lines.Add([isCase ? "LOADCASE" : "LOADCOMBO", E2kText.Quote(loadCase), "SF", N(factor)]);
            }
            var combo = Existing(m.Combos, was, c => c.Name, "combination");
            var notes = a.TryGetProperty("notes", out var nv) && nv.ValueKind == JsonValueKind.String ? nv.GetString() : null;
            var auto = a.TryGetProperty("auto", out var av) && av.ValueKind == JsonValueKind.True;
            // SAP2000 keeps both in its own row of the combination: typed here they never reached its file (2026-12-31).
            var sap = m.Target == ProgramOptions.Sap2000;
            if (combo is null)
            {
                var made = new LoadCombo { Name = name, Lines = lines, Notes = !sap && notes is { Length: > 0 } ? notes : null, Auto = !sap && auto };
                m.Combos.Add(made);
                // One deleted under this name before leaves its row; the new one starts without it.
                if (sap && m.DefinitionTables?.GetValueOrDefault("Combination Definitions") is { } rows) rows.RemoveAll(r => r.GetValueOrDefault("ComboName") == name);
                if (sap) DesignSelections.SapSay(m, made, notes, auto);
                return Done($"added {name}");
            }
            if (combo.Auto && !auto) throw new ToolInputException($"'{was}' is a default design combination (Auto Combination: Yes, Not Editable).");
            if (sap) DesignSelections.SapSay(m, combo, notes, auto);
            else if (notes is not null) combo.Notes = notes.Length > 0 ? notes : null;
            if (auto && !sap) combo.Auto = true; // Add Default Design Combos over one of the same name
            // What ETABS keeps on a combination beyond its type and cases (design use, ...) stays.
            combo.Lines = lines.Concat(combo.Lines.Skip(1).Where(l => l.Count > 0 && l[0] is not ("LOADCASE" or "LOADCOMBO" or "TYPE"))).ToList();
            if (was != name) { combo.Name = name; RenameCase(m, was!, name); SapLoadTables.Rename(m, "combo", was!, name); SafeRenameFollow.Now(m, "combo", was, name); }
            return Done($"changed {name}");
        });
    }

    private static JsonNode DeleteDefinition(JsonElement a, ICsiLink e)
    {
        var (kind, name) = (Need(a, "kind"), Need(a, "name"));
        // SAFE has no functions (define_function is hidden on a SAFE model), so none to delete (Ahmed 2026-12-17).
        if (kind == "function" && ToolPrograms.Refusal("define_function", Offline(e).Model.Target) is { } noFunctions) throw new ToolInputException(noFunctions);
        return Offline(e).Edit<JsonNode>(m =>
        {
            void InUse(int count, string by) { if (count > 0) throw new ToolInputException($"'{name}' is used by {count} {by}, so it was not deleted."); }
            // The table sets of the Show Tables form no longer show it.
            void LeaveTableSets(string word) { foreach (var r in m.Passthrough) r.Lines.RemoveAll(l => l.Contains(word, StringComparison.Ordinal) && E2kText.Tokenize(l) is { Count: > 2 } t && t[0] == word && E2kText.Unquote(t[2]) == name); }
            List<string> also = [];
            switch (kind)
            {
                case "material":
                    InUse(m.FrameSections.Count(s => s.Material == name) + m.ShellSections.Count(s => s.Material == name), "sections");
                    // A section's bars are of a material too, in its own words (LONGBARMATERIAL, REBARMATERIAL, ...): the save
                    // refused what the form had let go (FY 550 on Ahmed's run copy, 2026-12-23).
                    InUse(m.Passthrough.SelectMany(r => r.Lines).Select(E2kText.Tokenize).Concat(m.FrameSections.SelectMany(x => x.Lines)).Concat(m.ShellSections.SelectMany(x => x.Lines))
                        .Count(l => Enumerable.Range(1, Math.Max(0, l.Count - 1)).Any(i => l[i - 1].EndsWith("MATERIAL", StringComparison.Ordinal) && E2kText.Unquote(l[i]) == name)), "sections, as their bars or shapes");
                    if (CsiProMax.ProgramFiles.EdbSave.ConnectionUsesMaterial(m, name)) throw new ToolInputException($"'{name}' is used by the steel connection design, so it was not deleted.");
                    if (!UnusedDefinitions.Remove(m, NameKind.Material, name)) throw new ToolInputException($"There is no material named '{name}'.");
                    break;
                case "frame_section":
                    InUse(m.LineAssigns.Count(x => x.Section == name) + m.LineAssigns.Sum(x => x.Seconds?.Count(s => s.Section == name) ?? 0), "members");
                    // An auto select list takes sections by name (W14X500 in A-LatCol of 00-base, 2026-12-23).
                    InUse(m.Passthrough.Where(r => r.Heading == "AUTO SELECT SECTION LISTS").SelectMany(r => r.Lines).Select(E2kText.Tokenize)
                        .Where(l => l.Count > 2 && E2kText.Unquote(l[1]) != name && l.Skip(2).Any(t => E2kText.Unquote(t) == name)).Select(l => l[1]).Distinct().Count(), "auto select lists");
                    if (!UnusedDefinitions.Remove(m, NameKind.Frame, name)) throw new ToolInputException($"There is no frame section named '{name}'.");
                    break;
                case "shell_section":
                    InUse(m.AreaAssigns.Count(x => x.Section == name), "floors and walls");
                    InUse(SafeKept.DropPanelsOf(m, name), "drop panels of column sections");
                    if (!UnusedDefinitions.Remove(m, NameKind.Shell, name)) throw new ToolInputException($"There is no slab or wall section named '{name}'.");
                    break;
                case "load_pattern":
                    if (!m.LoadPatterns.Exists(p => p.Name == name)) throw new ToolInputException($"There is no load pattern named '{name}'.");
                    if (m.LoadPatterns.Count == 1) throw new ToolInputException("A model keeps one load pattern at least.");
                    also = AlongWith.LoadGone(m, name, pattern: true); // out of what uses it, and the answer says so (Ahmed 2026-12-24)
                    m.LoadPatterns.RemoveAll(p => p.Name == name);
                    m.LoadCases.RemoveAll(c => c.Name == name);
                    LeaveTableSets("DBTABLESETLOADPATTERN"); LeaveTableSets("DBTABLESETLOADCASE");
                    EtabsLoadTables.Drop(m, "pattern", name); EtabsLoadTables.Drop(m, "case", name);
                    m.LineLoads.RemoveAll(l => l.Pattern == name); m.AreaLoads.RemoveAll(l => l.Pattern == name); m.PointLoads.RemoveAll(l => l.Pattern == name);
                    break;
                case "mass_source":
                {
                    // SAP2000's Mass Source form deletes any but the Default Mass Source (pictured Define/Mass Source 1: Delete
                    // greyed on the default); one a load case names stays.
                    var sources = CsiProMax.Lateral.MassSource.All(m);
                    var gone = sources.Find(x => x.Name == name) ?? throw new ToolInputException($"There is no mass source named '{name}'.");
                    if (gone.IsDefault) throw new ToolInputException($"'{name}' is the default mass source: make another the default first.");
                    InUse((m.DefinitionTables?.GetValueOrDefault("Load Case Definitions") ?? []).Count(r => r.GetValueOrDefault("MassSource") == name), "load cases");
                    CsiProMax.Lateral.MassSource.WriteAll(m, sources.Where(x => x.Name != name).ToList());
                    break;
                }
                case "combination":
                    // SAP2000 deletes a combination other combinations use and takes it out of them (its writer does the
                    // same: SdbEdits.DeleteCombination, PR 542); a combination read from SAP2000 names another as LOADCASE
                    // when no load case has that name (button test, Model-B, 2026-12-05). ETABS refuses it while in use.
                    if (m.Target == "sap2000")
                    {
                        var isCase = m.LoadCases.Exists(c => c.Name == name) || m.LoadPatterns.Exists(p => p.Name == name);
                        foreach (var other in m.Combos.Where(c => c.Name != name))
                            other.Lines.RemoveAll(l => l.Count >= 2 && (l[0] == "LOADCOMBO" || l[0] == "LOADCASE" && !isCase) && E2kText.Unquote(l[1]) == name);
                    }
                    InUse(m.Combos.Count(c => c.Lines.Any(l => l.Count >= 2 && l[0] == "LOADCOMBO" && E2kText.Unquote(l[1]) == name)), "other combinations");
                    if (m.Combos.RemoveAll(c => c.Name == name) == 0) throw new ToolInputException($"There is no combination named '{name}'.");
                    LeaveTableSets("DBTABLESETCOMBO");
                    break;
                case "load_case":
                    if (!m.LoadCases.Exists(c => c.Name == name)) throw new ToolInputException($"There is no load case named '{name}'.");
                    if (AlongWith.OnlyModesOf(m, name) is { Count: > 0 } modes) throw new ToolInputException($"'{name}' gives its modes to {string.Join(", ", modes)}, and the model has no other modal case for them. Add another modal case, or delete those cases, then delete '{name}'.");
                    also = AlongWith.LoadGone(m, name, pattern: false);
                    if (m.LoadCases.RemoveAll(c => c.Name == name) == 0) throw new ToolInputException($"There is no load case named '{name}'.");
                    LeaveTableSets("DBTABLESETLOADCASE");
                    EtabsLoadTables.Drop(m, "case", name);
                    break;
                case "function":
                    InUse(AnalysisDefs.UsersOfFunction(m, name).Count(), "load cases");
                    if (!AnalysisDefs.DeleteFunction(m, name)) throw new ToolInputException($"There is no function named '{name}'.");
                    break;
                case "work_plane":
                    if ((m.WorkPlanes?.RemoveAll(w => w.Name == name) ?? 0) == 0) throw new ToolInputException($"There is no work plane named '{name}'.");
                    if (m.WorkPlanes is { Count: 0 }) m.WorkPlanes = null;
                    break;
                default:
                    throw new ToolInputException("kind is material, frame_section, shell_section, load_pattern, load_case, function, combination or work_plane.");
            }
            return PropertyTools.Also(Done($"deleted {kind.Replace('_', ' ')} {name}"), also);
        });
    }
}
