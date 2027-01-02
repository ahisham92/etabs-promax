using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Checks;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// The Modeler's own tools, on top of the modelling tools shared with ETABS: start, open and save a model file, and
/// define what ETABS's dialogs define (stories, grids, materials, sections). The Modeler writes ETABS text files; it
/// has no analysis and no design, and never stands in for ETABS.
/// </summary>
public static class ModelerTools
{
    private static OfflineEtabs Offline(ICsiLink e) => e as OfflineEtabs
        ?? throw new ToolInputException("This tool works in the Modeler (no ETABS). With ETABS open, make the same change in ETABS or with run_etabs_code.");

    public static IReadOnlyList<Tool> All { get; } =
    [
        new("new_model",
            "Starts a new, empty model in the Modeler with ETABS 23's own defaults (kN, m; its materials and the Dead and Live patterns). The model in the Modeler now is replaced: save it first if it is wanted. With 'template' concrete_frame it builds a regular concrete frame at once from x_spans, y_spans, stories and story_height (columns on every grid crossing, beams on every grid line, a slab per bay, fixed supports, SDL and live load).",
            """
            {"type":"object","required":["title"],"properties":{
              "title":{"type":"string"},
              "program":{"type":"string","enum":["etabs","sap2000","safe"],"description":"The CSI program the model is for (default etabs): the Modeler then offers what that program has, and saving writes its file (.e2k, .s2k or .f2k) beside the Modeler's own file (.cpme, .cpms or .cpmf)."},
              "start_from":{"type":"string","description":"SAP2000: a .sdb model or a saved .sdbi settings file (list_model_settings) whose units and definitions the new model takes, as New Model's Initialize Model from an Existing File or from Saved Settings; its objects are left behind, and its grid lines but the first each way. With template empty, blank, grid_only or a sap_ one."},
              "template":{"type":"string","enum":["empty","concrete_frame","blank","grid_only","beam","steel_deck","staggered_truss","flat_slab","flat_slab_perimeter_beams","waffle_slab","two_way_or_ribbed_slab","single_footing","combined_footing","base_mat","sap_2d_trusses","sap_3d_trusses","sap_2d_frames","sap_3d_frames","sap_wall","sap_flat_slab","sap_shells","sap_staircases","sap_storage","sap_underground","sap_pipes_plates","sap_solid_models"],"description":"empty or concrete_frame; or one of the program's New Model Quick Templates (blank ... two_way_or_ribbed_slab), built from x_grids, y_grids, story_data and 'quick'; or one of SAP2000's New Model templates (sap_...), built in 3D from 'sap' (the model is for SAP2000)."},
              "sap":{"type":"object","description":"SAP2000 templates: {type, values, sections, restraints, gridlines, rows, origin, grid, new_sections}. grid (Edit Grid...; beam, 2D and 3D frames, wall, slab, sloped, vertical and roof truss): {x, y, z}, where the template's own lines stand instead, in m, as many as it has. new_sections (new_model only): sections to define first, {kind frame, name, shape, material, dims} or {kind area, name, material, thickness}, in m, or {kind solid, name, material, angle_a, angle_b, angle_c, incompatible} or {kind material, name, type, grade, values {E, U, A, WEIGHTPERVOLUME, FC, FY, FU}} in kN, m, C, then named in sections. origin: Locate Origin..., [X, Y, Z, about Z, about Y, about X] in m and degrees. type is one of the template form's types (2D Trusses: Sloped Truss, Vertical Truss, Pratt Truss; 3D Trusses: Roof Truss, Transmission Tower 1-4; 2D Frames: Portal, Braced (Concentric), Braced (Eccentric); 3D Frames: Open Frame Building, Perimeter Frame Building, Beam-Slab Building, Flat Plate Building; Shells: Cylinder, Barrel Shell, Multi-Bay Cylindrical Shell, Hyperbolic Paraboloid, Partial Sphere, Spherical Dome, Parabolic Dome; Staircases: Staircase 1, Staircase 2, Spiral Staircase; Storage Structures: Water Tower Type 1, Water Tower Type 2, Circular Silo; Underground Concrete: Top Slab, Bottom Slab, Riser, Top Section, Bottom Section, 3-Sided Bridge; Pipes and Plates: Straight Pipe, or Category: Type as in the form (Pipes: Bent Arc; Tubes: Straight; Transitions: Pipe to Pipe; Rectangular Plates: With Circular Hole; Circular Plates: Without Hole; Connections: Pipe and Circular Plate; ...), whose values are the boxes' names in small letters with _ (diameter_d, length_l1, angle_t) and whose mesh is not compared with SAP2000; Solid Models: Thick Arch, Variable Arch, Prism 1, Block, its section list solids; boxes height thickness t1 t2 radius divisions_radial divisions_angular divisions_z, h1 h2 w1 w2 divisions_top_z, bottom_x bottom_y top_x top_y offset_x offset_y divisions_x divisions_y). values: the form's boxes in m and degrees, by key (divisions, division_length, height, l1 n1 l2 n2 h1 h2 h3, bays_x bays_y span_x span_y divisions_x divisions_y, stories story_height bays bay_width gap_width bay_width_x bay_width_y, width_x width_z divisions_z middle_strip_x middle_strip_y, radius divisions_angular length divisions_axial roll_down_angle ty1 ty2 tz1 tz2 start_x end_x c, left_width stair_length right_width opening width_1 width_2 max_mesh t1 t2 inner_radius outer_radius total_height divisions_radial, max_spacing_z; Underground Concrete in kN and m: length width height spaces_x spaces_y spaces_z top_thickness bottom_thickness wall_thickness k_spring soil_unit_weight overburden ka water_table (1 or 0) water_unit_weight water_depth traffic_q surcharge_p top_structure_w haunch opening_axis_y (3-Sided Bridge: 1 for an opening along Y), trucks (Number of Trucks, 2) and per truck N truckN_x truckN_y truckN_size_x truckN_size_y truckN_load (total, kN) truckN_pattern (Load, 1: its pattern number, TRAFFIC-N) truckN_active (1 or 0, 0 by default); holes (Number of Holes, 2) and per hole N holeN_x holeN_y holeN_size_x holeN_size_y holeN_circular (1 or 0) holeN_active (1 or 0, 0 by default), on Top Slab, Bottom Slab, Top Section and Bottom Section; Pipes and Plates in m: diameter length thickness radial_meshes mesh_size). sections: chords, braces, beams, columns, areas (the model's section names). rows: [[elevation, width or diameter]] for storage structures; towers [[elevation, width, a, b]] as SAP2000's Elevation / Width / a[H] / b[W] table (a: where on the leg the panel's braces start, as a part of its height; b: where on the side above they end, as a part of the width)."},
              "x_grids":{"type":"array","items":{"type":"object","properties":{"label":{"type":"string"},"at":{"type":"number"},"visible":{"type":"boolean"},"bubble":{"type":"string"}}},"description":"Quick templates: the grid lines spaced along X (a line at x = at), in m."},
              "y_grids":{"type":"array","items":{"type":"object","properties":{"label":{"type":"string"},"at":{"type":"number"},"visible":{"type":"boolean"},"bubble":{"type":"string"}}}},
              "story_data":{"type":"array","items":{"type":"object","properties":{"name":{"type":"string"},"height":{"type":"number"}}},"description":"Quick templates: the stories from the lowest up, heights in m."},
              "quick":{"type":"object","description":"Quick templates: the template form's values in m and kN/m2: left_edge right_edge top_edge bottom_edge, slab_thickness column_size stiff_at_columns, drop_panels drop_size drop_thickness, beam_x_depth beam_x_width beam_y_depth beam_y_width, ribbed rib_depth rib_width_top rib_width_bottom rib_spacing rib_direction (X/Y), secondary_beams secondary_direction secondary_max_spacing secondary_number moment_frame (none/perimeter/intersecting) special_moment_beams (true, ETABS) with moment_beam_type (the moment frame beams' row of Frame Assignments - Moment Frame Beam Connection Type: Type, ConnLoc, SidePlOpt, RBSOption, x1 x2 x3 or a b c in m; none is the standard connection), vierendeel_width panels_before panels_after first_bay_truss_at_top, dead_pattern dead_load live_pattern live_load, restraints (none/pinned/fixed), diaphragm (rigid/semi-rigid/none); SAFE's Story Dimensions: base_name (Name of Story Below), base_elevation (m), floor_story (Model Datum Name: only that story gets the floor, the others hold columns); flat_slab with add_pt (true; ETABS and SAFE): pt_a_layout and pt_b_layout (None/Distributed/Banded), pt_a_spacing pt_a_band pt_b_spacing pt_b_band, pt_profile (Reverse Parabola/Parabola), pt_min_precompression pt_max_precompression pt_balance pt_strand_area pt_jack_stress pt_stressing_loss pt_long_term_loss pt_cgs_top pt_cgs_bottom (kN, m); SAFE's footings and base_mat: edges, footing_thickness, subgrade (kN/m3), load_size, dead_p dead_mx dead_my live_p live_mx live_my (kN, kN-m; l1_ and l2_ before each for combined_footing, with load_direction X/Y and load_spacing)."},
              "use":{"type":"object","description":"Quick templates: a section the model already has for a pick of the template form's Structural System Properties, by key (lat_col lat_bm grav_col grav_bm sec_bm deck; t1..t12 for the staggered truss), e.g. {\"grav_col\":\"SteelCol\"}. A key not given makes the template's own section."},
              "x_spans":{"type":"array","items":{"type":"number"},"description":"Bay sizes along X, in m."},
              "y_spans":{"type":"array","items":{"type":"number"}},
              "stories":{"type":"integer"},"story_height":{"type":"number"},
              "sdl":{"type":"number","description":"Superimposed dead load on the slabs, kN/m2 (default 2)."},
              "live":{"type":"number","description":"Live load on the slabs, kN/m2 (default 3)."}}}
            """, Ask.Always, NewModel, a => $"Start a new model '{a.Text("title")}' (replaces the one open in the Modeler)"),

        new("set_model_program",
            "Changes the CSI program the Modeler's model is for (etabs, sap2000 or safe): the Modeler then offers what that program has, and saving writes its file beside the Modeler's own file, which takes that program's extension (.cpme, .cpms or .cpmf). Nothing in the model is removed: what the new program has no place for stays in the Modeler's file and is said in the answer.",
            """{"type":"object","required":["program"],"properties":{"program":{"type":"string","enum":["etabs","sap2000","safe"]}}}""",
            Ask.Changes, SetProgram, a => $"Make the model for {StructuralModel.TargetName(a.Text("program"))}"),

        new("set_display_units",
            "Shows the Modeler's model in other units, as the CSI programs' units control at the bottom right does: every form, table, load and result then reads in these units, and the model is still saved in its own units. 'force' one of lb, kip, N, kN, kgf, tonf; 'length' one of in, ft, mm, cm, m; 'temperature' C or F. 'own' true: back to the model's own units.",
            """{"type":"object","properties":{"force":{"type":"string"},"length":{"type":"string"},"temperature":{"type":"string","enum":["C","F"]},"own":{"type":"boolean"}}}""",
            Ask.Never, SetDisplayUnits),

        new("open_model_file",
            "Opens a model file in the Modeler: a program's own model file (.EDB for ETABS, .SDB for SAP2000, .FDB for SAFE, which the Modeler then saves into), an ETABS text file (.e2k, .$et), a SAP2000 text file (.s2k, .$2k), a SAFE text file (.f2k, .$fk) or a Modeler file (.cpme for ETABS, .cpms for SAP2000, .cpmf for SAFE, or an old .cpm). A .s2k or .f2k the Modeler saved opens exactly as it was saved; one SAP2000 or SAFE wrote is read from its tables (levels from the Z grid lines, members on the level of their top end), and what has no place in the Modeler yet comes back in not_read. Everything in an .e2k is kept, also what the Modeler does not show, and is written back on save. The model in the Modeler now is replaced. With 'for_program', a file made for another program is not opened: the answer says so (needs_choice), and the call is made again with 'convert' true (the model is made for for_program) or false (it stays for the file's program). A file another Engine window has open is not opened: the answer says so (open_elsewhere); ask the user first, then call again with 'here_too' true.",
            """{"type":"object","required":["path"],"properties":{"path":{"type":"string","description":"The file's full path."},"for_program":{"type":"string","enum":["etabs","sap2000","safe"],"description":"The program the Modeler's window works in. Leave it out to keep the file's own program."},"here_too":{"type":"boolean","description":"true opens a file that another Engine window has open in this window as well."},"convert":{"type":"boolean","description":"With for_program: true makes a file of another program a model for for_program, false keeps the file's program."}}}""",
            Ask.Always, Open, a => $"Open {a.Text("path")} (replaces the model open in the Modeler)"),

        new("save_model_as",
            "Saves the Modeler's model under a name: an ETABS text file (.e2k) that licensed ETABS imports with File > Import > ETABS .e2k text file, and the Modeler's own file beside it with the extension of the model's program (.cpme, .cpms or .cpmf). Default folder: Documents\\CSI ProMax\\Models. The model is checked first and the findings come back with the answer.",
            """{"type":"object","properties":{"name":{"type":"string","description":"File name without extension. Default: the model's title."},"folder":{"type":"string"},"file":{"type":"string","description":"The whole path instead of name and folder. Ending in the program's own model file (.EDB for ETABS, .SDB for SAP2000, .FDB for SAFE), the model is saved as that file with no program, also a model started new; the program then opens it as its own."}}}""",
            Ask.Always, SaveAs, a => $"Save the model as {(a.Text("file").Length > 0 ? Path.GetFileName(a.Text("file")) : (a.Text("name").Length > 0 ? a.Text("name") : "its title") + ".e2k")}"),

        new("list_model_settings",
            "SAP2000's saved model settings (.sdbi files, Options > Save Model Settings): their names, paths and folder. new_model's start_from takes one.",
            """{"type":"object","properties":{}}""", Ask.Never, (_, _) => ListSettings()),

        new("save_model_settings",
            "SAP2000's Options > Save Model Settings: saves a named .sdbi file new models can start from. As SAP2000's own, it holds the whole model; a new model takes only its units and definitions. The model itself is not changed.",
            """{"type":"object","required":["name"],"properties":{"name":{"type":"string"},"replace":{"type":"boolean","description":"true writes over settings of the same name."}}}""",
            Ask.Always, SaveSettings, a => $"Save the model's settings as {a.Text("name")}.sdbi"),

        new("add_stories",
            "Adds stories on top of the model, in order from the lowest: each with a name and a height.",
            """{"type":"object","required":["stories"],"properties":{"stories":{"type":"array","items":{"type":"object","required":["name","height"],"properties":{"name":{"type":"string"},"height":{"type":"number"}}}}}}""",
            Ask.Changes, AddStories, a => $"Add {a.Items("stories").Count()} stories"),

        new("add_grids",
            "Adds grid lines: each with a label, the direction it is spaced along (X: a line at x = coordinate; Y: a line at y = coordinate) and the coordinate.",
            """{"type":"object","required":["grids"],"properties":{"grids":{"type":"array","items":{"type":"object","required":["label","direction","coordinate"],"properties":{"label":{"type":"string"},"direction":{"type":"string","enum":["X","Y"]},"coordinate":{"type":"number"}}}}}}""",
            Ask.Changes, AddGrids, a => $"Add {a.Items("grids").Count()} grid lines"),

        new("add_concrete",
            "Adds a concrete material: name, cylinder strength fc and modulus of elasticity in the model's units (kN/m2 in kN, m), and unit weight (default 25 kN/m3).",
            """{"type":"object","required":["name","fc","elastic_modulus"],"properties":{"name":{"type":"string"},"fc":{"type":"number"},"elastic_modulus":{"type":"number"},"unit_weight":{"type":"number"}}}""",
            Ask.Changes, AddConcrete, a => $"Add the concrete {a.Text("name")}"),

        new("add_section",
            "Adds a section: a rectangular concrete column or beam (depth and width), a slab or a wall (thickness), in the model's length unit. 'material' is a material name from get_model_context (default: ETABS's own concrete).",
            """
            {"type":"object","required":["name","kind"],"properties":{
              "name":{"type":"string"},"kind":{"type":"string","enum":["column","beam","slab","wall"]},
              "depth":{"type":"number"},"width":{"type":"number"},"thickness":{"type":"number"},"material":{"type":"string"}}}
            """, Ask.Changes, AddSection, a => $"Add the {a.Text("kind")} section {a.Text("name")}"),

        new("check_model",
            "Checks the Modeler's model before it goes to ETABS: members with no section or an unknown one, beams with a free end, columns with nothing under them, stories with nothing on them, loads on objects or patterns that are not there. No analysis.",
            """{"type":"object","properties":{}}""", Ask.Never, (_, e) => Check(Offline(e))),

        new("model_quantities",
            "Quantities of the Modeler's model: count, length, area and concrete volume by kind and section.",
            """{"type":"object","properties":{}}""", Ask.Never, (_, e) => Quantity(Offline(e))),
    ];

    private static JsonNode Summary(OfflineEtabs o)
    {
        var m = o.Model;
        var openings = SlabDefs.Openings(m).Count;
        var nullLines = SlabDefs.NullLines(m).Count;
        return new JsonObject
        {
            ["title"] = m.Title, ["program"] = StructuralModel.TargetName(m.Target), ["file"] = o.Path, ["stories"] = m.Stories.Count - 1, ["grids"] = m.Grids.Count,
            ["frames"] = m.LineAssigns.Count - nullLines, ["null_lines"] = nullLines, ["areas"] = m.AreaAssigns.Count - openings, ["openings"] = openings,
            ["frame_sections"] = m.FrameSections.Count, ["slab_and_wall_sections"] = m.ShellSections.Count,
        };
    }

    private static JsonNode NewModel(JsonElement a, ICsiLink e)
    {
        var o = Offline(e);
        var title = a.Need("title");
        StructuralModel model;
        try
        {
            var template = a.Text("template", "empty");
            // The new model is for the program given, else the one of the model open now (a SAP2000 model: SAP2000's).
            var program = a.TryGetProperty("program", out _) ? Target(a.Text("program", "etabs")) : ToolPrograms.TargetOf(e);
            if (QuickTemplates.NotIn(template, program) is { } notIn) throw new ToolInputException(notIn);
            if (a.Text("start_from").Trim().Trim('"') is { Length: > 0 } start) { StartFrom(o, a, start, title, template, program); return Summary(o); }
            // SAP2000's new model is its own file's too (Ahmed 2026-12-07; shipped since 2027-01-01): every template goes on that file's
            // definitions, so Save writes the .SDB. Underground Concrete brings a whole model of its own.
            if (program == "sap2000" && BlankFiles.For("sap2000") is { } blank && template is not ("concrete_frame" or SapUnderground.Kind) && (template == "empty" || template is "blank" or "grid_only" || SapTemplates.Kinds.Contains(template)))
            {
                StartOn(o, a, SdbModel.Read(ProgramFile.Read(blank), title), title, template);
                return Summary(o);
            }
            if (QuickTemplates.Kinds.Contains(template))
            {
                var quick = Quick(a, title, template, program);
                if (program == "safe") quick.Start = BlankFiles.SafeStart(title);
                model = QuickTemplates.Build(quick);
                // SAP2000's Beam template too: the tee ConcBm1's bars of ETABS's new model stopped its save as .SDB (Ahmed's test of 0.5.3, 2027-01-02).
                if (program == "sap2000") OnlyUsed(model);
            }
            else if (SapTemplates.Kinds.Contains(template))
            {
                var form = SapForm(a, title, template); form.Define = m => NewSections(a, m);
                model = SapTemplates.Build(form);
            }
            else if (template == "concrete_frame")
            {
                var xs = a.Items("x_spans").Select(v => v.GetDouble()).ToArray();
                var ys = a.Items("y_spans").Select(v => v.GetDouble()).ToArray();
                model = Templates.ConcreteFrame(title, xs, ys, a.Whole("stories", 1), a.Number("story_height", 3.2), a.Number("sdl", 2.0), a.Number("live", 3.0));
                // SAP2000's model takes the template's own sections only: ETABS's tee ConcBm1 and the others of its new model are not SAP2000's.
                if (program == "sap2000") OnlyUsed(model);
            }
            // A new empty model starts from the definitions of the program's own file it saves into (Ehab 2026-12-07), so
            // Save writes .EDB/.SDB/.FDB with nothing made from nothing; the Engine's own new model when there is none.
            else if (Target(a.Text("program", "etabs")) == "safe") model = BlankFiles.SafeStart(title) ?? ModelEdit.New(title); // in kN and m, as the Engine's own
            else model = BlankFiles.NewModel(Target(a.Text("program", "etabs")), title) ?? ModelEdit.New(title);
        }
        catch (Exception ex) when (ex is ArgumentException or KeyNotFoundException or InvalidOperationException or FormatException) { throw new ToolInputException(ex.Message); }
        model.Target = SapTemplates.Kinds.Contains(a.Text("template", "empty")) ? "sap2000" : Target(a.Text("program", "etabs"));
        o.Replace(model, "");
        return Summary(o);
    }

    /// <summary>SAP2000's New Model started from another file's units and definitions: that model with its objects and grid
    /// lines taken out, then the template's own put in on its sections.</summary>
    private static void StartFrom(OfflineEtabs o, JsonElement a, string path, string title, string template, string program)
    {
        if (program != "sap2000") throw new ToolInputException("'start_from' is SAP2000's New Model option.");
        if (Path.GetExtension(path).ToLowerInvariant() is not (".sdb" or ".sdbi")) throw new ToolInputException($"{Path.GetFileName(path)}: a new model starts from a SAP2000 .sdb model or a saved .sdbi settings file.");
        if (!Path.IsPathRooted(path) || !File.Exists(path)) throw new ToolInputException($"There is no file {path}.");
        byte[] bytes; StructuralModel m;
        try { bytes = File.ReadAllBytes(path); m = SdbModel.Read(ProgramFile.Read(bytes), title); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { throw new ToolInputException($"{Path.GetFileName(path)} could not be read as a SAP2000 file: {ex.Message}"); }
        // A new object is a copy of one the file has: a file with none (saved settings) leaves them to the program's generic file.
        var objects = m.LineAssigns.Count > 0 || m.AreaAssigns.Count > 0;
        StartOn(o, a, m, title, template);
        if (objects || BlankFiles.For("sap2000") is not null) o.StartFile = bytes;
    }

    private static void OnlyUsed(StructuralModel m)
    {
        var used = m.LineAssigns.Select(x => x.Section).Concat(m.AreaAssigns.Select(x => x.Section)).ToHashSet();
        foreach (var gone in m.FrameSections.Where(x => !used.Contains(x.Name)).Select(x => E2k.E2kText.Quote(x.Name)).ToList())
            foreach (var p in m.Passthrough.Where(x => x.Heading == "CONCRETE SECTIONS")) p.Lines.RemoveAll(l => E2k.E2kText.Tokenize(l) is { Count: > 1 } t && t[1] == gone);
        // The hysteresis of SAP2000's own concretes (its new model's 4000Psi); ETABS's word for its own is Concrete.
        foreach (var l in m.Materials.Where(x => x.IsConcrete).SelectMany(x => x.Lines).Where(l => l is ["HYSTYPE", _, ..])) { l[1] = E2k.E2kText.Quote("Takeda"); if (l.IndexOf("ENERGYDEGFACT") is var at and > 0) l.RemoveRange(at, 2); }
        m.FrameSections.RemoveAll(x => !used.Contains(x.Name)); m.ShellSections.RemoveAll(x => !used.Contains(x.Name));
    }

    /// <summary>A new SAP2000 model on the definitions of <paramref name="m"/>, its objects taken out and the template's put in.</summary>
    private static void StartOn(OfflineEtabs o, JsonElement a, StructuralModel m, string title, string template)
    {
        m.Target = "sap2000";
        BlankFiles.Empty(m, title);
        BlankFiles.FirstGrids(m);
        if (template is "blank" or "grid_only")
        {
            var plan = ModelUnits.Convert(QuickTemplates.Build(Quick(a, title, template, m.Target)), m.Units);
            if (plan.Grids.Count > 0) (m.Grids, m.Stories) = (plan.Grids, plan.Stories);
        }
        else if (SapTemplates.Kinds.Contains(template))
        {
            var form = SapForm(a, title, template);
            (form.Host, form.Fresh) = (m, true);
            NewSections(a, m);
            var built = ModelUnits.Convert(SapTemplates.Build(form), m.Units);
            var grids = form.Gridlines ? built.Grids : [];
            m.Stories = built.Stories; // the template's own levels, not the start file's
            // The template's lines are the new model's own grid, not a coordinate system beside it.
            form.Gridlines = false;
            SapFoundations.Take(m, SapTemplates.AddTo(m, form).Model);
            if (grids.Count > 0) m.Grids = grids;
            // An arch of Solid Models makes GLOBAL itself cylindrical, its lines along R and T in place of X and Y (2027-01-02).
            if (built.DefinitionTables?.GetValueOrDefault("Grid Lines")?.FindAll(DefineTables.IsGlobalRound) is { Count: > 0 } round)
            {
                m.Grids = [];
                (m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))["Grid Lines"] = [.. round, .. m.DefinitionTables?.GetValueOrDefault("Grid Lines") ?? []];
            }
        }
        else if (template != "empty") throw new ToolInputException($"'start_from' does not go with the {template} template.");
        m.Target = "sap2000"; m.Title = title;
        o.Replace(m, "");
    }

    /// <summary>Where SAP2000 keeps its saved model settings: Model Settings in the newest SAP2000's own folder (its form
    /// names SAP2000 26's), or CPM_SAP_SETTINGS.</summary>
    internal static string SettingsFolder()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_SETTINGS") is { Length: > 0 } set) return set;
        var csi = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Computers and Structures");
        var own = Directory.Exists(csi) ? Directory.GetDirectories(csi, "SAP2000 *").Where(d => int.TryParse(Path.GetFileName(d)[8..], out _)).MaxBy(d => int.Parse(Path.GetFileName(d)[8..], System.Globalization.CultureInfo.InvariantCulture)) : null;
        return Path.Combine(own ?? Path.Combine(csi, "SAP2000 26"), "Model Settings");
    }

    private static JsonNode ListSettings()
    {
        var folder = SettingsFolder();
        var files = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.sdbi").Order(StringComparer.OrdinalIgnoreCase) : Enumerable.Empty<string>();
        return new JsonObject { ["folder"] = folder, ["settings"] = new JsonArray(files.Select(f => (JsonNode)new JsonObject { ["name"] = Path.GetFileNameWithoutExtension(f), ["path"] = f }).ToArray()) };
    }

    private static JsonNode SaveSettings(JsonElement a, ICsiLink e)
    {
        var o = Offline(e);
        var name = a.Need("name").Trim();
        if (o.Model.Target != "sap2000") throw new ToolInputException("Model settings (.sdbi) are SAP2000's: this model is for another program.");
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.IndexOfAny(['\\', '/', ':', '*', '?', '"', '<', '>', '|']) >= 0) throw new ToolInputException($"'{name}' cannot be a file's name.");
        var path = Path.Combine(SettingsFolder(), name + ".sdbi");
        if (File.Exists(path) && !a.Flag("replace", false)) throw new ToolInputException($"There are settings named {name} already. Give 'replace' true to write over them.");
        o.SaveSettings(path);
        return new JsonObject { ["saved"] = path };
    }

    /// <summary>The sections defined with a template form's "+" for the model being made (Ahmed's small gaps, 2027-01-02): they are in
    /// the new model before the template picks them. Lengths in m.</summary>
    private static void NewSections(JsonElement a, StructuralModel m)
    {
        if (!a.TryGetProperty("sap", out var s) || s.ValueKind != JsonValueKind.Object || !s.TryGetProperty("new_sections", out var list) || list.ValueKind != JsonValueKind.Array) return;
        foreach (var x in list.EnumerateArray())
        {
            if (x.Text("kind", "frame") == "material")
            {
                if (m.Materials.Exists(y => y.Name.Equals(x.Need("name"), StringComparison.OrdinalIgnoreCase))) throw new ToolInputException($"The new model has a material '{x.Need("name")}' already: give another name.");
                var values = x.TryGetProperty("values", out var vs) && vs.ValueKind == JsonValueKind.Object ? vs.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.Number).ToDictionary(p => p.Name, p => p.Value.GetDouble()) : [];
                var from = new CsiProMax.Model.Units { Force = "kN", Length = "m", Temperature = "C" };
                foreach (var k in values.Keys.ToList())
                    values[k] *= ModelUnits.Factor(k switch { "U" => ModelUnits.Dim.None, "A" => ModelUnits.Dim.PerTemp, "WEIGHTPERVOLUME" => ModelUnits.Dim.UnitWeight, _ => ModelUnits.Dim.Stress }, from, m.Units);
                try { PropertyDefs.SetMaterial(m, x.Need("name"), null, x.Need("type"), x.Text("grade", "") is { Length: > 0 } g ? g : null, values); }
                catch (ArgumentException ex) { throw new ToolInputException(ex.Message); }
                continue;
            }
            var (name, material) = (x.Need("name"), x.Need("material"));
            if (x.Text("kind", "frame") == "solid")
            {
                SapSolids.Property(m, new SapTemplates.Form()); // the one a new model always has stays first, the form's Default
                if (SapOtherObjects.Properties(m, "solid").Contains(name, StringComparer.OrdinalIgnoreCase)) throw new ToolInputException($"The new model has a solid property '{name}' already: give another name.");
                if (!m.Materials.Exists(y => y.Name == material)) throw new ToolInputException($"There is no material '{material}'.");
                string Angle(string k) => x.Number(k, 0).ToString("R", System.Globalization.CultureInfo.InvariantCulture);
                var compatible = x.TryGetProperty("incompatible", out var inc) && inc.ValueKind == JsonValueKind.False;
                m.DefinitionTables!["Solid Property Definitions"].Add(new() { ["SolidProp"] = name, ["Material"] = material, ["MatAngleA"] = Angle("angle_a"), ["MatAngleB"] = Angle("angle_b"), ["MatAngleC"] = Angle("angle_c"), ["InComp"] = compatible ? "No" : "Yes", ["Color"] = "Gray8Dark" });
                continue;
            }
            if (x.Text("kind", "frame") == "area")
            {
                if (m.ShellSections.Exists(y => y.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) throw new ToolInputException($"The new model has an area section '{name}' already: give another name.");
                if (!m.Materials.Exists(y => y.Name == material)) throw new ToolInputException($"There is no material '{material}'.");
                if (!(x.Number("thickness", 0) > 0)) throw new ToolInputException("The thickness is above 0.");
                m.AddSlabSection(name, material, m.FromMetres(x.Number("thickness", 0)));
                continue;
            }
            if (m.FrameSections.Exists(y => y.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) throw new ToolInputException($"The new model has a frame section '{name}' already: give another name.");
            var dims = x.TryGetProperty("dims", out var d) && d.ValueKind == JsonValueKind.Object ? d.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.Number).ToDictionary(p => p.Name, p => m.FromMetres(p.Value.GetDouble())) : [];
            PropertyDefs.SetShape(m, name, null, x.Need("shape"), material, dims);
        }
    }

    /// <summary>A SAP2000 template form's values from the tool's 'sap' object.</summary>
    internal static SapTemplates.Form SapForm(JsonElement a, string title, string kind)
    {
        var f = new SapTemplates.Form { Kind = kind, Title = title };
        if (!a.TryGetProperty("sap", out var s) || s.ValueKind != JsonValueKind.Object) return f;
        if (s.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String) f.Type = t.GetString() ?? "";
        if (s.TryGetProperty("values", out var v) && v.ValueKind == JsonValueKind.Object)
            foreach (var p in v.EnumerateObject())
                if (p.Value.ValueKind == JsonValueKind.Number) f.Values[p.Name] = p.Value.GetDouble();
                else throw new ToolInputException($"'{p.Name}' is a number.");
        if (s.TryGetProperty("sections", out var sec) && sec.ValueKind == JsonValueKind.Object)
            foreach (var p in sec.EnumerateObject()) if (p.Value.ValueKind == JsonValueKind.String) f.Sections[p.Name] = p.Value.GetString() ?? "";
        if (s.TryGetProperty("restraints", out var r) && r.ValueKind is JsonValueKind.True or JsonValueKind.False) f.Restraints = r.GetBoolean();
        if (s.TryGetProperty("gridlines", out var gl) && gl.ValueKind is JsonValueKind.True or JsonValueKind.False) f.Gridlines = gl.GetBoolean();
        // Locate Origin... of the template forms: [X, Y, Z, about Z, about Y, about X].
        if (s.TryGetProperty("origin", out var o) && o.ValueKind == JsonValueKind.Array)
            f.Origin = o.GetArrayLength() == 6 && o.EnumerateArray().All(v => v.ValueKind == JsonValueKind.Number) ? [.. o.EnumerateArray().Select(v => v.GetDouble())] : throw new ToolInputException("'origin' is [X, Y, Z, about Z, about Y, about X].");
        // Use Custom Grid Spacing and Locate, Edit Grid...: {x, y, z}, the lines' places in m.
        if (s.TryGetProperty("grid", out var g) && g.ValueKind == JsonValueKind.Object)
        {
            double[]? Lines(string axis) => !g.TryGetProperty(axis, out var l) ? null : l.ValueKind == JsonValueKind.Array && l.EnumerateArray().All(v => v.ValueKind == JsonValueKind.Number) ? [.. l.EnumerateArray().Select(v => v.GetDouble())] : throw new ToolInputException($"grid.{axis} is the list of its lines' places.");
            f.Grid = (Lines("x"), Lines("y"), Lines("z"));
        }
        if (s.TryGetProperty("rows", out var rows) && rows.ValueKind == JsonValueKind.Array)
            foreach (var row in rows.EnumerateArray())
            {
                if (row.ValueKind != JsonValueKind.Array || row.GetArrayLength() < 2 || row[0].ValueKind != JsonValueKind.Number || row[1].ValueKind != JsonValueKind.Number)
                    throw new ToolInputException("Each row is [elevation, width or diameter] (towers: [elevation, width, a, b]).");
                f.Profile.Add((row[0].GetDouble(), row[1].GetDouble()));
                if (row.GetArrayLength() >= 4 && row[2].ValueKind == JsonValueKind.Number && row[3].ValueKind == JsonValueKind.Number)
                    f.Fractions.Add((row[2].GetDouble(), row[3].GetDouble()));
            }
        return f;
    }

    internal static QuickTemplate Quick(JsonElement a, string title, string kind, string program)
    {
        // Edit > Add to Model from Template gives no grids or stories: it builds over the model's own.
        static List<QuickGrid> Grids(JsonElement a, string key) => !a.TryGetProperty(key, out _) ? [] : a.Items(key).Select(g => new QuickGrid(
            g.TryGetProperty("label", out var l) ? l.GetString() ?? "" : "", g.GetProperty("at").GetDouble(),
            !g.TryGetProperty("visible", out var v) || v.ValueKind != JsonValueKind.False,
            g.TryGetProperty("bubble", out var b) ? b.GetString() : null)).ToList();
        var t = new QuickTemplate
        {
            Kind = kind, Title = title, XGrids = Grids(a, "x_grids"), YGrids = Grids(a, "y_grids"),
            Stories = !a.TryGetProperty("story_data", out _) ? [] : a.Items("story_data").Select(s => (s.GetProperty("name").GetString() ?? "", s.GetProperty("height").GetDouble())).ToList(),
        };
        // The form's picks of sections the model already has (ETABS's Steel Deck and Staggered Truss default to SteelCol and
        // SteelBm, pictures New Model 7 and 8, 2026-11-27).
        if (a.TryGetProperty("use", out var use) && use.ValueKind == JsonValueKind.Object)
            foreach (var p in use.EnumerateObject()) if (p.Value.ValueKind == JsonValueKind.String && p.Value.GetString() is { Length: > 0 } v) t.Use[p.Name] = v;
        if (!a.TryGetProperty("quick", out var q) || q.ValueKind != JsonValueKind.Object) return t;
        double N(string k, double d) => q.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : d;
        bool B(string k, bool d) => q.TryGetProperty(k, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : d;
        string S(string k, string d) => q.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : d;
        t.LeftEdge = N("left_edge", 0); t.RightEdge = N("right_edge", 0); t.TopEdge = N("top_edge", 0); t.BottomEdge = N("bottom_edge", 0);
        t.SlabThickness = N("slab_thickness", t.SlabThickness); t.ColumnSize = N("column_size", t.ColumnSize); t.StiffAtColumns = B("stiff_at_columns", false);
        t.DropPanels = B("drop_panels", false); t.DropSize = N("drop_size", t.DropSize); t.DropThickness = N("drop_thickness", t.DropThickness);
        t.BeamXDepth = N("beam_x_depth", t.BeamXDepth); t.BeamXWidth = N("beam_x_width", t.BeamXWidth); t.BeamYDepth = N("beam_y_depth", t.BeamYDepth); t.BeamYWidth = N("beam_y_width", t.BeamYWidth);
        t.Ribbed = B("ribbed", true); t.RibDepth = N("rib_depth", t.RibDepth); t.RibWidthTop = N("rib_width_top", t.RibWidthTop); t.RibWidthBottom = N("rib_width_bottom", t.RibWidthBottom);
        t.RibSpacing = N("rib_spacing", t.RibSpacing); t.RibDirection = S("rib_direction", "X");
        t.SecondaryBeams = B("secondary_beams", true); t.SecondaryDirection = S("secondary_direction", "X");
        t.SecondaryMaxSpacing = q.TryGetProperty("secondary_max_spacing", out var ms) && ms.ValueKind == JsonValueKind.Number ? ms.GetDouble() : null;
        t.SecondaryNumber = q.TryGetProperty("secondary_number", out var sn) && sn.ValueKind == JsonValueKind.Number ? sn.TryGetInt32(out var whole) ? whole : throw new ToolInputException("'secondary_number' is a whole number.") : null;
        if (t.SecondaryMaxSpacing is null && t.SecondaryNumber is null) t.SecondaryMaxSpacing = 3;
        t.MomentFrame = S("moment_frame", "intersecting");
        if (kind == "steel_deck" && B("special_moment_beams", false))
        {
                        if (t.MomentFrame == "none") throw new ToolInputException("Special Moment Beams are the beams of moment frames: the Moment Frame Type is None.");
            // With no type picked the beams stay on the standard connection, as ETABS makes them (capture B2, 2026-12-31).
            if (q.TryGetProperty("moment_beam_type", out var mb) && mb.ValueKind == JsonValueKind.Object) t.MomentBeams = mb.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ToString(), StringComparer.OrdinalIgnoreCase);
        }
        t.VierendeelWidth = N("vierendeel_width", t.VierendeelWidth); t.PanelsBefore = (int)N("panels_before", 3); t.PanelsAfter = (int)N("panels_after", 3);
        t.FirstBayTrussAtTop = B("first_bay_truss_at_top", true);
        t.DeadPattern = S("dead_pattern", "Dead"); t.DeadLoad = N("dead_load", 0); t.LivePattern = S("live_pattern", "Live"); t.LiveLoad = N("live_load", 0);
        t.Restraints = S("restraints", "pinned"); t.Diaphragm = S("diaphragm", "rigid");
        t.BaseName = S("base_name", "Base"); t.BaseElevation = N("base_elevation", 0);
        if (S("floor_story", "") is { Length: > 0 } floor) t.FloorStory = floor;
        // SAFE's footing and mat forms, and the Flat Slab form's Add P/T.
        if (QuickTemplates.SafeOnly.Contains(kind))
        {
            FootingLoad Load(string p) => new(N(p + "dead_p", 0), N(p + "dead_mx", 0), N(p + "dead_my", 0), N(p + "live_p", 0), N(p + "live_mx", 0), N(p + "live_my", 0));
            t.PointLoads = kind == "combined_footing" ? [Load("l1_"), Load("l2_")] : [Load("")];
            t.SlabThickness = N("footing_thickness", 0.6); t.Subgrade = N("subgrade", 0); t.LoadSize = N("load_size", 0);
            t.LoadDirection = S("load_direction", "X"); t.LoadSpacing = N("load_spacing", 0);
        }
        // SAP2000's own Flat Slab template has no post tensioning (its form, tpl-flatslab-form of 2026-12), so a SAP2000 model gets none from it either.
        if (kind == "flat_slab" && program == "sap2000" && B("add_pt", false)) throw new ToolInputException("SAP2000's Flat Slab template has no post tensioning. Make the slab, then draw its tendons.");
        if (kind == "flat_slab" && B("add_pt", false))
        {
            QuickTendonLayer Layer(string p, string d) => new(S(p + "layout", d), N(p + "spacing", 0.9144), N(p + "band", 1.524));
            t.Tendons = new(Layer("pt_a_", "Banded"), Layer("pt_b_", "Distributed"), S("pt_profile", "Parabola"), N("pt_min_precompression", 860), N("pt_max_precompression", 1900), N("pt_balance", 0.8),
                N("pt_strand_area", 0.000098709), N("pt_jack_stress", 1489269), N("pt_stressing_loss", 186159), N("pt_long_term_loss", 93079), N("pt_cgs_top", 0.0254), N("pt_cgs_bottom", 0.0254));
        }
        return t;
    }

    private static string Target(string program) => StructuralModel.Targets.Contains(program.ToLowerInvariant())
        ? program.ToLowerInvariant() : throw new ToolInputException($"'program' is one of {string.Join(", ", StructuralModel.Targets)}, not '{program}'.");

    private static JsonNode SetDisplayUnits(JsonElement a, ICsiLink e)
    {
        var o = Offline(e);
        if (a.Flag("own", false)) o.ShowIn(null);
        else
        {
            var force = a.Text("force"); var length = a.Text("length");
            if (force.Length == 0 || length.Length == 0) throw new ToolInputException("Give 'force' and 'length' (or 'own': true).");
            if (ModelUnits.ForceKn(force) is null) throw new ToolInputException($"'force' is one of lb, kip, N, kN, kgf, tonf, not '{force}'.");
            if (ModelUnits.LengthM(length) is null) throw new ToolInputException($"'length' is one of in, ft, mm, cm, m, not '{length}'.");
            var t = a.Text("temperature");
            o.ShowIn(new CsiProMax.Model.Units { Force = force, Length = length, Temperature = t.Length > 0 ? t.ToUpperInvariant() : o.Model.Units.Temperature });
        }
        var own = o.SavedUnits ?? o.Model.Units;
        return new JsonObject
        {
            ["shown_in"] = $"{o.Model.Units.Force}, {o.Model.Units.Length}, {o.Model.Units.Temperature}",
            ["saved_in"] = $"{own.Force}, {own.Length}, {own.Temperature}",
        };
    }

    private static JsonNode SetProgram(JsonElement a, ICsiLink e)
    {
        var o = Offline(e);
        var target = Target(a.Need("program"));
        var was = o.Model.Target;
        o.StartEmpty(target);
        o.Edit(m => m.Target = target);
        o.ChooseProgram = false;
        var kept = new List<string>();
        var x = o.Model.Extras;
        if (target != "sap2000" && x is not null && (x.Constraints.Count + x.Lanes.Count + x.Vehicles.Count + x.MovingCases.Count) > 0) kept.Add("joint constraints and moving loads (SAP2000 only)");
        if (target != "safe" && x is { Strips.Count: > 0 }) kept.Add("design strips (SAFE only)");
        return new JsonObject
        {
            ["program"] = StructuralModel.TargetName(target), ["was"] = StructuralModel.TargetName(was),
            ["kept_but_not_used"] = new JsonArray(kept.Select(k => (JsonNode)k).ToArray()),
            ["saves"] = target switch { "sap2000" => ".cpms, .e2k and .s2k", "safe" => ".cpmf, .e2k and .f2k", _ => ".cpme and .e2k" },
        };
    }

    private static JsonNode Open(JsonElement a, ICsiLink e)
    {
        var o = Offline(e);
        var path = a.Need("path").Trim().Trim('"');
        if (!File.Exists(path)) throw new ToolInputException($"There is no file at {path}.");
        // Open in another Engine window: said first, so two windows never work on one file without the engineer knowing (2027-01-02).
        if (!a.Flag("here_too", false) && CsiProMax.Host.EngineWindows.HeldBy(path) is not null)
            return new JsonObject { ["opened"] = false, ["open_elsewhere"] = true, ["path"] = path, ["note"] = $"{Path.GetFileName(path)} is open in another CSI ProMax Engine window. Opened here too, each window has its own copy of the model: the one saved second is told that the file was changed, and its changes then need another name." };
        OfflineEtabs.Opened opened;
        // ETABS's own model file: read through a hidden ETABS, with what its .e2k does not carry kept (ProgramModelOpen).
        if (ProgramModelOpen.Takes(path))
        {
            try { var r = ProgramModelOpen.Open(path); opened = new OfflineEtabs.Opened(r.Model, false, r.Notes); }
            catch (Exception ex) when (ex is EtabsException or FieldCheckException or IOException or UnauthorizedAccessException) { throw new ToolInputException($"The model could not be opened: {ex.Message}"); }
        }
        else
        try { opened = OfflineEtabs.Open(path); }
        catch (Exception ex) when (ex is E2k.E2kFormatException or JsonException or IOException or InvalidDataException) { throw new ToolInputException($"The file could not be read: {ex.Message}"); }
        // The window works in one program: a file made for another is converted only when the person says so, and
        // with no window asking (the chat, the CLI, the tests) the file keeps its own program.
        var mine = a.Text("for_program").ToLowerInvariant();
        var theirs = opened.Model.Target is { Length: > 0 } t ? t : "etabs";
        if (mine.Length > 0 && mine != theirs)
        {
            if (!a.TryGetProperty("convert", out var c) || c.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                return new JsonObject
                {
                    ["opened"] = false, ["needs_choice"] = true, ["path"] = path,
                    ["file_program"] = StructuralModel.TargetName(theirs), ["file_program_key"] = theirs,
                    ["window_program"] = StructuralModel.TargetName(Target(mine)), ["window_program_key"] = mine,
                };
        }
        o.Replace(opened.Model, OfflineEtabs.SavesTo(path, opened));
        // The windows as they were at its last save, kept in its own file (or the one beside an .e2k): the page asks for them.
        o.Workspace = ModelFile.ReadWorkspaceFor(path);
        // Converted: the model is now for the window's program, which its file does not say yet, so it is unsaved.
        if (mine.Length > 0 && mine != theirs && a.Flag("convert", false)) o.Edit(m => m.Target = Target(mine));
        var result = Summary(o).AsObject();
        if (o.Model.Target != theirs) result["converted_from"] = StructuralModel.TargetName(theirs);
        if (o.Path.Length == 0) result["note"] = o.FilePath.Length > 0 ? $"Saving writes into {Path.GetFileName(o.FilePath)} itself." : "Opened as a copy: saving writes a new .e2k, the file you opened is not changed.";
        // What another program's file had that the Modeler has no place for yet: for the chat to say if asked, never a pop-up.
        if (opened.Notes.Count > 0) result["not_read"] = new JsonArray(opened.Notes.Take(40).Select(n => (JsonNode)n).ToArray());
        return result;
    }

    private static JsonNode SaveAs(JsonElement a, ICsiLink e)
    {
        var o = Offline(e);
        // The program's own model file (Ahmed 2026-12-07): written with no program, from the file the model came from or
        // from the program's own empty file for a model started new.
        if (a.Text("file").Trim().Trim('"') is { Length: > 0 } file && ProgramModelOpen.Takes(file))
        {
            var written = o.SaveAsProgramFile(file);
            return new JsonObject { ["file"] = written, ["program"] = StructuralModel.TargetName(o.Model.Target), ["note"] = o.LastSave };
        }
        if (a.Text("file").Trim().Trim('"') is { Length: > 0 } text)
            return SaveAsIn(o, Path.GetFileNameWithoutExtension(text), Path.GetDirectoryName(text) ?? "");
        return SaveAsIn(o, a.Text("name"), a.Text("folder"));
    }

    private static JsonNode SaveAsIn(OfflineEtabs o, string name, string folder)
    {
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw new ToolInputException("'name' is a file name without a folder. Give the folder in 'folder'.");
        var path = Path.Combine(folder.Length > 0 ? folder.Trim().Trim('"') : OfflineEtabs.DefaultFolder, (name.Length > 0 ? name : o.Model.Title.Length > 0 ? o.Model.Title : "Untitled") + ".e2k");
        var findings = ModelChecks.Run(o.Model);
        var saved = o.SaveAs(path);
        var program = o.Model.Target;
        var said = new JsonObject
        {
            ["file"] = o.ProgramFile.Length > 0 ? o.ProgramFile : saved, ["e2k"] = saved, ["modeler_file"] = ModelFile.PathFor(saved, o.Model.Target),
            ["program"] = StructuralModel.TargetName(program),
            ["errors"] = findings.Count(f => f.Severity == Severity.Error), ["warnings"] = findings.Count(f => f.Severity == Severity.Warning),
            ["findings"] = new JsonArray(findings.Take(30).Select(f => (JsonNode)$"{f.Severity}: {f.Message}").ToArray()),
            ["next"] = program switch
            {
                "sap2000" => o.ProgramFile.Length > 0 ? "In licensed SAP2000: File > Import > SAP2000 .s2k Text File, then run the analysis there. The Modeler does not analyse." : "The .s2k could not be written; the .cpms and .e2k hold the model.",
                "safe" => o.ProgramFile.Length > 0 ? "In licensed SAFE: File > Import > SAFE .F2K file, then run the analysis and design there. The Modeler does not analyse." : "No floor here has slabs SAFE can take, so no .f2k was written; the .cpmf and .e2k hold the model.",
                _ => "In licensed ETABS: File > Import > ETABS .e2k text file, then run the analysis there. The Modeler does not analyse.",
            },
        };
        if (E2k.DesignOverwriteText.Note(o.LeftOut) is { Length: > 0 } left) said["note"] = left;
        return said;
    }

    private static JsonNode AddStories(JsonElement a, ICsiLink e)
    {
        var o = Offline(e);
        var items = a.Items("stories").Select(s => (Name: s.Need("name"), Height: s.Number("height"))).ToList();
        o.Edit(m => { foreach (var (name, height) in items) m.AddStory(name, height); return 0; });
        return new JsonObject { ["added"] = items.Count, ["stories"] = new JsonArray(e.Stories().Select(s => (JsonNode)$"{s.Name} at {Args.Round(s.Elevation)}").ToArray()) };
    }

    private static JsonNode AddGrids(JsonElement a, ICsiLink e)
    {
        var o = Offline(e);
        var items = a.Items("grids").Select(g => (Label: g.Need("label"), Direction: g.Need("direction").ToUpperInvariant(), At: g.Number("coordinate"))).ToList();
        if (items.Any(g => g.Direction is not ("X" or "Y"))) throw new ToolInputException("A grid's direction is X or Y.");
        // A name is written in double quotes in the program's text file, so it cannot hold one.
        if (items.FirstOrDefault(g => g.Label.Contains('"')) is { Label: { } bad }) throw new ToolInputException($"A grid's label cannot hold a double quote: {bad}.");
        var have = o.Model.Grids.Select(g => g.Label).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var twice = items.Where(g => !have.Add(g.Label)).Select(g => g.Label).ToList();
        if (twice.Count > 0) throw new ToolInputException($"There is already a grid named {string.Join(", ", twice)}.");
        // As define_grids: SAP2000's save takes one line at a place (one-file test, 2027-01-02).
        if (o.Model.Target == "sap2000" && items.FirstOrDefault(g => items.Count(x => x.Direction == g.Direction && x.At == g.At) > 1 || o.Model.Grids.Exists(x => x.System is null && x.Direction == g.Direction && x.Coordinate == g.At)) is { Label: { } same } at)
            throw new ToolInputException($"There is already a grid line in {at.Direction} at {at.At.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture)}, the place of {same}: give it a place of its own.");
        o.Edit(m => { foreach (var g in items) m.AddGrid(g.Label, g.Direction, g.At); return 0; });
        return new JsonObject { ["added"] = items.Count, ["grids"] = o.Model.Grids.Count };
    }

    private static void Fresh(IEnumerable<string> names, string name, string what)
    {
        // a name of blanks alone is lost in the programs' text files (random edits of 2027-01-01)
        if (string.IsNullOrWhiteSpace(name)) throw new ToolInputException($"The {what} needs a name.");
        if (names.Contains(name, StringComparer.OrdinalIgnoreCase)) throw new ToolInputException($"There is already a {what} named '{name}'.");
    }

    private static JsonNode AddConcrete(JsonElement a, ICsiLink e)
    {
        var o = Offline(e);
        var name = a.Need("name");
        Fresh(e.Materials(), name, "material");
        double fc = a.Number("fc"), modulus = a.Number("elastic_modulus");
        if (fc <= 0 || modulus <= 0) throw new ToolInputException("fc and elastic_modulus are above 0, in the model's units.");
        o.Edit(m => m.AddConcrete(name, fc, modulus, a.Number("unit_weight", m.ConcreteUnitWeight())));
        return new JsonObject { ["added"] = name };
    }

    private static JsonNode AddSection(JsonElement a, ICsiLink e)
    {
        var o = Offline(e);
        var name = a.Need("name");
        var kind = a.Need("kind");
        var material = a.Text("material", ModelEdit.ConcreteOf(o.Model));
        material = e.Materials().FirstOrDefault(m => string.Equals(m, material, StringComparison.OrdinalIgnoreCase))
            ?? throw new ToolInputException($"There is no material '{material}'. The model has: {string.Join(", ", e.Materials())}.");
        switch (kind)
        {
            case "column" or "beam":
                Fresh(e.FrameSections(), name, "frame section");
                double depth = a.Number("depth"), width = a.Number("width");
                if (depth <= 0 || width <= 0) throw new ToolInputException("depth and width are above 0.");
                o.Edit(m => m.AddRectangularSection(name, material, depth, width, kind == "beam"));
                break;
            case "slab" or "wall":
                Fresh(e.AreaSections(), name, "slab or wall section");
                var thickness = a.Number("thickness");
                if (thickness <= 0) throw new ToolInputException("thickness is above 0.");
                o.Edit(m => kind == "slab" ? m.AddSlabSection(name, material, thickness) : m.AddWallSection(name, material, thickness));
                break;
            default: throw new ToolInputException("kind is column, beam, slab or wall.");
        }
        return new JsonObject { ["added"] = name, ["kind"] = kind, ["material"] = material };
    }

    private static JsonNode Check(OfflineEtabs o)
    {
        var findings = ModelChecks.Run(o.Model);
        return new JsonObject
        {
            ["errors"] = findings.Count(f => f.Severity == Severity.Error), ["warnings"] = findings.Count(f => f.Severity == Severity.Warning),
            ["findings"] = new JsonArray(findings.Take(200).Select(f => (JsonNode)new JsonObject { ["severity"] = f.Severity.ToString().ToLowerInvariant(), ["check"] = f.Check, ["message"] = f.Message, ["object"] = f.Object, ["story"] = f.Story }).ToArray()),
        };
    }

    private static JsonNode Quantity(OfflineEtabs o) => new JsonObject
    {
        ["units"] = $"{o.Info().Force}, {o.Info().Length}",
        ["rows"] = new JsonArray(Quantities.Run(o.Model).Select(q => (JsonNode)new JsonObject
        {
            ["kind"] = q.Kind, ["section"] = q.Section, ["material"] = q.Material, ["count"] = q.Count,
            ["length"] = Args.Round(q.Length), ["area"] = Args.Round(q.Area), ["volume"] = q.Volume is { } v ? Args.Round(v) : null,
        }).ToArray()),
    };
}
