using CsiProMax.S2k;
using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Model;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// The Modeler's Draw and Edit items beyond columns, beams, floors and walls (Ahmed 2026-11-26: every button ETABS
/// has): braces and joints, and Edit > Replicate, Move and Divide Frames. Modeler only; a copy keeps all the original
/// has (section, assignments, loads, hinges), and each call is one undo step.
/// </summary>
public static class EditTools
{
    private static OfflineEtabs Offline(ICsiLink e) => e as OfflineEtabs
        ?? throw new ToolInputException("This is the Modeler's own Draw or Edit item (no CSI program behind it). In a live program use its own Draw and Edit menus.");

    private static T Core<T>(Func<T> work)
    {
        try { return work(); }
        catch (ArgumentException ex) { throw new ToolInputException(ex.Message); }
        catch (EtabsException ex) { throw new ToolInputException(ex.Message); }
    }

    private const string Objects = "\"objects\":{\"type\":\"array\",\"items\":{\"type\":\"string\"},\"description\":\"Frames, slabs and walls as label@story; area:label@story for a slab or wall where a frame has the same label.\"}";

    public static IReadOnlyList<Tool> All { get; } =
    [
        new("add_braces",
            "Draw > Draw Braces: braces, each from (x1, y1) on the story below to (x2, y2) on the story, on each story given.",
            """{"type":"object","required":["braces","stories","section"],"properties":{"braces":{"type":"array","items":{"type":"array","items":{"type":"number"},"description":"[x1, y1, x2, y2]"}},"stories":{"type":"array","items":{"type":"string"}},"section":{"type":"string"}}}""",
            Ask.Changes, AddBraces, a => $"Draw {a.Items("braces").Count()} braces"),
        new("add_joints",
            "Draw > Draw Joints: joints at plan points on each story given, for supports, springs, loads and links where no member ends.",
            """{"type":"object","required":["points","stories"],"properties":{"points":{"type":"array","items":{"type":"array","items":{"type":"number"},"description":"[x, y]"}},"stories":{"type":"array","items":{"type":"string"}}}}""",
            Ask.Changes, AddJoints, a => $"Draw {a.Items("points").Count()} joints"),
        new("add_frames_by_points",
            "Draw Beam/Column/Brace in the 3-D view: a frame between two points in space, each [x1, y1, z1, x2, y2, z2]. In an ETABS or SAFE model an end may be between two levels, above the top story or under the base, and the section may be None (a line with no section). Its type follows its inclination, by Options > Tolerances (within 1 degree of vertical a column, within 20 degrees of horizontal a beam, else a brace, by default); each is one object however many stories it spans. With 'brace' (Quick Draw Braces) each is a brace whatever its inclination, one with both ends on one level too (bracing in a floor's plane).", // ETABS itself
            """{"type":"object","required":["frames","section"],"properties":{"frames":{"type":"array","items":{"type":"array","items":{"type":"number"}},"description":"[x1, y1, z1, x2, y2, z2]"},"section":{"type":"string"},"brace":{"type":"boolean"}}}""",
            Ask.Changes, AddFramesByPoints, a => a.TryGetProperty("brace", out var b) && b.ValueKind == JsonValueKind.True ? $"Draw {a.Items("frames").Count()} braces" : $"Draw {a.Items("frames").Count()} frames"),
        new("add_areas_by_points",
            "Draw Floor/Wall in the 3-D view: an area on its corners in space, each [[x, y, z], ...] in order round its edge, all in one plane. In an ETABS or SAFE model a corner may be between two levels, a wall or ramp has three or four corners, and the section may be None. Its type follows its inclination, by Options > Tolerances (within 20 degrees of level a floor, within 1 degree of upright a wall, else a ramp, by default); each is one object however many stories it spans.", // ETABS itself
            """{"type":"object","required":["areas","section"],"properties":{"areas":{"type":"array","items":{"type":"array","items":{"type":"array","items":{"type":"number"}}},"description":"[[x, y, z], ...], three corners or more"},"section":{"type":"string","description":"The section, for a floor or ramp (and a wall when no wall_section is given)."},"wall_section":{"type":"string","description":"The section an area that comes out a wall takes."}}}""",
            Ask.Changes, AddAreasByPoints, a => $"Draw {a.Items("areas").Count()} areas"),
        new("replicate_objects",
            "Edit > Replicate: copies frames, slabs, walls and links ('links', by label) with their sections, assignments, loads and hinges. mode 'linear': 'number' copies, each dx, dy on from the last; mode 'radial': 'number' copies turned about (cx, cy), each 'angle' degrees on; mode 'mirror': one copy mirrored about the plan line (x1, y1)-(x2, y2); mode 'story': onto each of 'stories', in the same place. delete_original takes the originals off after (Delete Original Objects).",
            "{\"type\":\"object\",\"required\":[\"mode\"],\"properties\":{" + Objects + ",\"links\":{\"type\":\"array\",\"items\":{\"type\":\"string\"},\"description\":\"Link objects, by label.\"},\"mode\":{\"type\":\"string\",\"enum\":[\"linear\",\"radial\",\"mirror\",\"story\"]},\"dx\":{\"type\":\"number\"},\"dy\":{\"type\":\"number\"},\"dz\":{\"type\":\"number\",\"description\":\"linear: up by this each copy, to another story's level (Paste).\"},\"number\":{\"type\":\"integer\"},\"cx\":{\"type\":\"number\"},\"cy\":{\"type\":\"number\"},\"angle\":{\"type\":\"number\"},\"x1\":{\"type\":\"number\"},\"y1\":{\"type\":\"number\"},\"x2\":{\"type\":\"number\"},\"y2\":{\"type\":\"number\"},\"stories\":{\"type\":\"array\",\"items\":{\"type\":\"string\"}},\"delete_original\":{\"type\":\"boolean\"},\"skip\":{\"type\":\"array\",\"items\":{\"type\":\"string\"},\"description\":\"Replicate Assigns options left off the copies, as 'Frames:Hinges', 'Shells:Diaphragms', 'Frames:Distributed' (loads) ...\"}}}",
            Ask.Changes, Replicate, a => $"Replicate {a.Texts("objects").Count + a.Texts("links").Count} objects"),
        new("move_objects",
            "Edit > Move Joints/Frames/Shells: moves frames, slabs, walls and links ('links', by label) by dx, dy in plan and dz up (dz must reach another story's level; an ETABS beam may also stop between two levels), with their sections, assignments, loads and hinges.", // ETABS itself
            "{\"type\":\"object\",\"required\":[],\"properties\":{" + Objects + ",\"links\":{\"type\":\"array\",\"items\":{\"type\":\"string\"},\"description\":\"Link objects, by label.\"},\"dx\":{\"type\":\"number\"},\"dy\":{\"type\":\"number\"},\"dz\":{\"type\":\"number\"}}}",
            Ask.Changes, MoveObjects, a => $"Move {a.Texts("objects").Count + a.Texts("links").Count} objects"),
        new("add_wall_openings",
            "Draw > Draw Floor/Wall Objects > Draw Wall Openings: openings in walls (an area in the wall's plane marked an opening). Each is either 'corners' [[x, y, z], ...] in one upright plane, or in a wall: 'wall' (label@story) with 'from' (along the wall from its first corner), 'sill' (up from its bottom), 'width' and 'height'. Edit > Edit Shells > Divide Walls for Openings then meshes the wall round them.",
            """{"type":"object","required":["openings"],"properties":{"openings":{"type":"array","items":{"type":"object","properties":{"corners":{"type":"array","items":{"type":"array","items":{"type":"number"}}},"wall":{"type":"string"},"from":{"type":"number"},"sill":{"type":"number"},"width":{"type":"number"},"height":{"type":"number"}}}}}}""",
            Ask.Changes, AddWallOpenings, a => $"Draw {a.Items("openings").Count()} wall openings"),
        new("divide_walls_for_openings",
            "Edit > Edit Shells > Divide Walls for Openings: each wall named becomes the pieces round the openings in its plane, each keeping the wall's section, assignments and loads; the opening objects stay. A wall with no opening is left as it is.",
            "{\"type\":\"object\",\"required\":[\"objects\"],\"properties\":{" + Objects + "}}",
            Ask.Changes, DivideWallsForOpenings, a => $"Divide {a.Texts("objects").Count} walls for their openings"),
        new("reverse_frames",
            "Edit > Edit Frames > Reverse Frame Connectivity: each frame named runs from its J end to its I end; end releases, end offsets and hinges change ends with it.",
            "{\"type\":\"object\",\"required\":[\"objects\"],\"properties\":{" + Objects + "}}",
            Ask.Changes, ReverseFrames, a => $"Reverse {a.Texts("objects").Count} frames"),
        new("join_frames",
            "Edit > Edit Frames > Join Frames: beams on one story that run on in a straight line, end to end, with the same loads and nothing else at the joint between, become one beam with the first one's section and assignments.",
            "{\"type\":\"object\",\"required\":[\"objects\"],\"properties\":{" + Objects + "}}",
            Ask.Changes, JoinFrames, a => $"Join {a.Texts("objects").Count} frames"),
        new("beams_to_slabs",
            "Edit > Edit Frames > Convert Beams to Slab Areas: each rectangular concrete beam named becomes a floor as wide as the beam along its line, with a slab property as thick as the beam is deep, in its material; the beam stays with no section, its other assignments and loads kept. Answers the floors made and the beams left as they were, each with why.",
            "{\"type\":\"object\",\"required\":[\"objects\"],\"properties\":{" + Objects + "}}",
            Ask.Changes, BeamsToSlabs, a => $"Convert {a.Texts("objects").Count} beams to slab areas"),
        new("align_joints",
            "Edit > Align Joints/Frames/Edges: mode 'x' or 'y' puts each joint ([x, y, story]) on the ordinate 'value', the frames, slabs and walls ending there following; mode 'trim' or 'extend' takes the beams named ('objects') to where they cross the 'boundary' beam. With no boundary, as the program's own form takes the selection: 'objects' are the frames and shells selected, 'ends' the joints selected ([x, y, z]), 'strips' and 'tendons' by name; an end of a frame goes only where its joint is among 'ends', a strip's or a tendon's both ends when neither is, each along its own line to the nearest frame or shell edge of 'objects'.",
            "{\"type\":\"object\",\"required\":[\"mode\"],\"properties\":{\"mode\":{\"type\":\"string\",\"enum\":[\"x\",\"y\",\"nearest\",\"trim\",\"extend\"]},\"joints\":{\"type\":\"array\",\"items\":{\"type\":\"array\"},\"description\":\"[x, y, story] each.\"},\"value\":{\"type\":\"number\"}," + Objects + ",\"boundary\":{\"type\":\"string\"},\"ends\":{\"type\":\"array\",\"items\":{\"type\":\"array\",\"items\":{\"type\":\"number\"}}},\"strips\":{\"type\":\"array\",\"items\":{\"type\":\"string\"}},\"tendons\":{\"type\":\"array\",\"items\":{\"type\":\"string\"}}}}",
            Ask.Changes, AlignJoints, a => $"Align ({a.Text("mode")})"),
        new("replace_floors",
            "Edit > Edit Shells (Divide Shells, Merge Shells, Expand/Shrink, Split Shell Edges, Remove Joints from Shells, Chamfer Slab Corners, Slab Edge Type): the floors named ('objects', one story) become the floors of 'outlines' (each [[x, y], ...]), each keeping the first floor's section, assignments and loads.",
            "{\"type\":\"object\",\"required\":[\"objects\",\"outlines\"],\"properties\":{" + Objects + ",\"outlines\":{\"type\":\"array\",\"items\":{\"type\":\"array\",\"items\":{\"type\":\"array\",\"items\":{\"type\":\"number\"}}}}}}",
            Ask.Changes, ReplaceFloors, a => $"Reshape {a.Texts("objects").Count} floors into {a.Items("outlines").Count()}"),
        new("relabel_objects",
            "Edit > Auto Relabel All: frames, floors and walls get the program's labels again (B, C, D, F, W by kind, from the lowest plan point up). What names an object (a group, an overwrite, a table row) takes its new label too. With 'frames' or 'areas' (each {\"B1\": \"F1\"}, label to new label) only those get those names (SAP2000's Edit > Change Labels). On a model read from a SAP2000 file 'joints', 'solids', 'frame_sections', 'area_sections', 'functions', 'load_cases', 'load_patterns' and 'materials' are renamed the same way, whatever names one follows, and 'auto' (joint, frame, area, solid) numbers all of a kind as SAP2000's Auto Relabel does: prefix, next, increment, digits, in the order of 'first' then 'second' (X, Y or Z).",
            "{\"type\":\"object\",\"properties\":{" + string.Join(",", SapNames.Select(k => $"\"{k.Field}\":{{\"type\":\"object\",\"additionalProperties\":{{\"type\":\"string\"}}}}"))
                + ",\"auto\":{\"type\":\"array\",\"items\":{\"type\":\"string\",\"enum\":[\"joint\",\"frame\",\"area\",\"solid\"]}},\"prefix\":{\"type\":\"string\"},\"next\":{\"type\":\"integer\"},\"increment\":{\"type\":\"integer\"},\"digits\":{\"type\":\"integer\"}"
                + ",\"first\":{\"type\":\"string\",\"enum\":[\"X\",\"Y\",\"Z\"]},\"second\":{\"type\":\"string\",\"enum\":[\"X\",\"Y\",\"Z\"]}}}",
            Ask.Changes, RelabelObjects, a => a.TryGetProperty("auto", out _) || !SapNames.Any(k => a.TryGetProperty(k.Field, out _)) ? "Auto Relabel All" : "Change Labels"),
        new("add_template",
            "Edit > Add to Model from Template: adds a 2D Frame (type portal, concentric or eccentric), 2D Truss (sloped, vertical or pratt), 2D Wall (with 'opening' {l,h,b,d} or without) laid along a line from x, y at 'angle' degrees about Z, or a 3D structure (steel_deck, staggered_truss, flat_slab, flat_slab_perimeter_beams, waffle_slab, two_way_or_ribbed_slab) over the model's grid lines, on the stories from 'bottom_story' up to 'top_story' ('story' for a truss). Sections are the model's own: 2D columns/beams/braces, chords/diagonals/verticals or section; 3D 'use' maps column, beam, slab, drop (steel deck: lat_col, lat_bm, grav_col, grav_bm, sec_bm, deck; staggered truss t1..t12) to sections, with the rest in 'quick' as new_model takes it. Lengths in model units. On a SAP2000 model, kind sap_... is one of SAP2000's own templates with 'sap' as new_model takes it (type, values, rows, restraints, gridlines, origin), its sections the model's own.",
            """{"type":"object","required":["kind"],"properties":{"kind":{"type":"string","enum":["2d_frame","2d_truss","2d_wall","steel_deck","staggered_truss","flat_slab","flat_slab_perimeter_beams","waffle_slab","two_way_or_ribbed_slab","sap_beam","sap_2d_trusses","sap_3d_trusses","sap_2d_frames","sap_3d_frames","sap_wall","sap_flat_slab","sap_shells","sap_staircases","sap_storage","sap_solid_models"]},"sap":{"type":"object"},"type":{"type":"string"},"top_story":{"type":"string"},"bottom_story":{"type":"string"},"story":{"type":"string"},"bays":{"type":"integer"},"bay_width":{"type":"number"},"gap_width":{"type":"number"},"divisions":{"type":"integer"},"length":{"type":"number"},"height":{"type":"number"},"columns":{"type":"string"},"beams":{"type":"string"},"braces":{"type":"string"},"chords":{"type":"string"},"diagonals":{"type":"string"},"verticals":{"type":"string"},"section":{"type":"string"},"opening":{"type":"object"},"restraints":{"type":"string","enum":["none","pinned","fixed"]},"x":{"type":"number"},"y":{"type":"number"},"angle":{"type":"number"},"use":{"type":"object"},"quick":{"type":"object"}}}""",
            Ask.Changes, AddTemplate, a => $"Add a {a.Text("kind")} from a template"),
        new("merge_joints",
            "Edit > Merge Joints: the joints named that lie within 'tolerance' of each other in plan become one; frames, slabs, walls, joint assignments and loads follow it, and a frame left with both ends at one joint is taken off.",
            """{"type":"object","required":["joints","tolerance"],"properties":{"joints":{"type":"array","items":{"type":"string"},"description":"Joint (point) names."},"tolerance":{"type":"number"}}}""",
            Ask.Changes, MergeJoints, a => $"Merge {a.Texts("joints").Count} joints"),
        new("reshape_object",
            "Draw > Reshape Object: moves the end or corner of one frame, slab or wall that stands at 'from' [x, y] in plan to 'to' [x, y], on its own story, keeping its section, assignments, loads and hinges. A column moves whole. " +
            "With 'kind' (" + string.Join(", ", ObjectReshape.Kinds) + ") 'object' is another drawn object's name (a dimension line's place in the list, from 1) and its point at 'from' moves; 'from' may be [x, y, z] where two of its points share a place in plan.",
            "{\"type\":\"object\",\"required\":[\"object\",\"from\",\"to\"],\"properties\":{\"kind\":{\"type\":\"string\",\"enum\":[\"" + string.Join("\",\"", ObjectReshape.Kinds) + "\"]},\"object\":{\"type\":\"string\",\"description\":\"label@story, or the name with kind\"},\"from\":{\"type\":\"array\",\"items\":{\"type\":\"number\"}},\"to\":{\"type\":\"array\",\"items\":{\"type\":\"number\"}}}}",
            Ask.Changes, Reshape, a => $"Reshape {a.Text("object")}"),
        new("divide_frames",
            "Edit > Edit Frames > Divide Frames: beams into 'parts' equal beams (2 to 20), or, with 'points', broken at each plan point [x, y] that lies on a beam between its ends (Break at Intersections); with 'levels', each column, brace, wall or ramp named that spans more than one story broken at every story level between its ends (Divide Frames' Break at Intersections with Story Levels, Divide Shells' Walls and Ramps at Story Levels); each part keeps the section and assignments; uniform loads go on every part, end releases and offsets stay at the frame's ends.",
            "{\"type\":\"object\",\"required\":[\"objects\"],\"properties\":{" + Objects + ",\"parts\":{\"type\":\"integer\"},\"points\":{\"type\":\"array\",\"items\":{\"type\":\"array\",\"items\":{\"type\":\"number\"}}},\"levels\":{\"type\":\"boolean\"}}}",
            Ask.Changes, Divide, a => a.TryGetProperty("levels", out var l) && l.ValueKind == JsonValueKind.True ? $"Divide {a.Texts("objects").Count} objects at story levels" : $"Divide {a.Texts("objects").Count} beams into {a.Text("parts")}"),
    ];

    private static List<double[]> Numbers(JsonElement a, string name, int count)
    {
        var list = a.Items(name).Select(x => x.ValueKind == JsonValueKind.Array ? x.EnumerateArray().Select(v => v.GetDouble()).ToArray() : []).ToList();
        if (list.Count == 0) throw new ToolInputException($"Give {name}.");
        if (list.Any(x => x.Length != count)) throw new ToolInputException($"Each of {name} is {count} numbers.");
        return list;
    }

    private static List<string> Stories(JsonElement a, StructuralModel m)
    {
        var stories = a.Texts("stories");
        if (stories.Count == 0) throw new ToolInputException("Give the stories.");
        foreach (var s in stories) if (m.StoryIndex(s) < 0) throw new ToolInputException($"There is no story '{s}'.");
        return stories;
    }

    private static JsonNode AddBraces(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var braces = Numbers(a, "braces", 4);
        var stories = Stories(a, link.Model);
        var section = a.Need("section");
        if (!NoFrameSection(link.Model, section) && !link.Model.FrameSections.Exists(s => s.Name == section)) throw new ToolInputException($"There is no frame section '{section}'.");
        return Core(() => link.Edit(m =>
        {
            var made = new List<string>();
            foreach (var s in stories)
                foreach (var b in braces)
                {
                    if (Math.Abs(b[0] - b[2]) < ModelEdit.Tolerance && Math.Abs(b[1] - b[3]) < ModelEdit.Tolerance) throw new ArgumentException("A brace has two ends apart in plan (one at the same place is a column).");
                    var held = m.NewAtBase(m.StoryIndex(s), (b[0], b[1])); // its lower end
                    var x = m.AddBrace(b[0], b[1], b[2], b[3], s, section);
                    m.PinAtBase(m.StoryIndex(s), held);
                    made.Add(x.Label + "@" + x.Story);
                }
            return (JsonNode)new JsonObject { ["braces"] = new JsonArray(made.Select(x => (JsonNode)x).ToArray()) };
        }));
    }

    private static JsonNode AddJoints(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var points = Numbers(a, "points", 2);
        var stories = Stories(a, link.Model);
        return Core(() => link.Edit(m =>
        {
            var made = new List<string>();
            foreach (var s in stories)
                foreach (var p in points)
                {
                    var point = m.PointAt(p[0], p[1]);
                    // A joint of its own on the story: an assignment line, as ETABS writes a joint drawn by itself.
                    if (m.PointOn(point.Name, s) is null) m.PointAssigns.Add(new PointAssign { Point = point.Name, Story = s });
                    made.Add(point.Name + "@" + s);
                }
            return (JsonNode)new JsonObject { ["joints"] = new JsonArray(made.Select(x => (JsonNode)x).ToArray()) };
        }));
    }

    /// <summary>A frame drawn with Property None, as SAP2000 keeps one (Ahmed 2027-01-01).</summary>
    private static bool NoFrameSection(StructuralModel m, string section) => section == "None" && m.Target == ProgramOptions.Sap2000;

    private static JsonNode AddFramesByPoints(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var frames = Numbers(a, "frames", 6);
        var section = a.Need("section");
        var brace = a.TryGetProperty("brace", out var b) && b.ValueKind == JsonValueKind.True;
        // No section at all, a null line (Draw > Draw Beam/Column/Brace, Property None).
        if (EtabsTools.NoSection(a, e)) section = "None";
        else if (!NoFrameSection(link.Model, section) && !link.Model.FrameSections.Exists(s => s.Name == section)) throw new ToolInputException($"There is no frame section '{section}'.");
        return Core(() => link.Edit(m =>
        {
            var made = frames.Select(f => m.AddFrame(new Xyz(f[0], f[1], f[2]), new Xyz(f[3], f[4], f[5]), section, brace)).Select(x => (JsonNode)(x.Label + "@" + x.Story)).ToArray();
            return (JsonNode)new JsonObject { ["frames"] = new JsonArray(made) };
        }));
    }

    private static JsonNode AddAreasByPoints(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        static Xyz Corner(JsonElement c) => c.ValueKind == JsonValueKind.Array && c.GetArrayLength() == 3
            ? new Xyz(c[0].GetDouble(), c[1].GetDouble(), c[2].GetDouble()) : throw new ToolInputException("Each corner is [x, y, z].");
        var areas = a.Items("areas").Select(x => x.ValueKind == JsonValueKind.Array ? x.EnumerateArray().Select(Corner).ToList() : throw new ToolInputException("Each area is a list of [x, y, z] corners.")).ToList();
        if (areas.Count == 0) throw new ToolInputException("Give areas.");
        var section = a.Need("section");
        var wall = a.Text("wall_section") is { Length: > 0 } w ? w : null;
        foreach (var name in new[] { section, wall }.OfType<string>())
            if (!(name == "None" && link.Model.Target is "" or "etabs" or "safe" or "sap2000") && !link.Model.ShellSections.Exists(s => s.Name == name)) throw new ToolInputException($"There is no slab or wall section '{name}'.");
        return Core(() => link.Edit(m =>
        {
            var diaphragm = m.NewFloorDiaphragm(); // a floor's, as Draw Floor gives it
            var made = areas.Select(c => m.AddArea(c, section, diaphragm, wall)).Select(x => (JsonNode)(x.Label + "@" + x.Story)).ToArray();
            return (JsonNode)new JsonObject { ["areas"] = new JsonArray(made) };
        }));
    }

    private static List<ModelOps.Obj> Find(JsonElement a, StructuralModel m, bool areasFirst = false)
    {
        var names = a.Texts("objects");
        if (names.Count == 0) throw new ToolInputException("Name the objects, as label@story.");
        // The same object named twice is one object: divide_frames with B1@Story1 twice crashed on the second (fuzz seed 2381598).
        return Core(() => names.Distinct(StringComparer.OrdinalIgnoreCase).Select(n => ModelOps.Find(m, n, areasFirst)).Distinct().ToList());
    }

    private static JsonArray Names(IEnumerable<ModelOps.Obj> list) => new(list.Select(x => (JsonNode)x.ToString()).ToArray());

    /// <summary>The 'links' of Replicate and Move, by label; none given is none.</summary>
    private static List<LinkObject> FindLinks(JsonElement a, StructuralModel m) => Core(() => a.Texts("links").Distinct(StringComparer.OrdinalIgnoreCase)
        .Select(n => EtabsObjects.Link(m, n) ?? throw new ArgumentException($"There is no link {n}.")).ToList());

    /// <summary>The objects of a call that may name only links.</summary>
    private static List<ModelOps.Obj> FindBeside(JsonElement a, StructuralModel m, List<LinkObject> links) => links.Count > 0 && a.Texts("objects").Count == 0 ? [] : Find(a, m);

    private static JsonNode Replicate(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var links = FindLinks(a, link.Model);
        var objects = FindBeside(a, link.Model, links);
        var mode = a.Need("mode");
        var delete = a.TryGetProperty("delete_original", out var d) && d.ValueKind == JsonValueKind.True;
        return Core(() => link.Edit(m =>
        {
            double dx = a.Number("dx", 0), dy = a.Number("dy", 0), dz = a.Number("dz", 0), cx = a.Number("cx", 0), cy = a.Number("cy", 0), angle = a.Number("angle", 90);
            double x1 = a.Number("x1", 0), y1 = a.Number("y1", 0), x2 = a.Number("x2", 0), y2 = a.Number("y2", 1);
            var number = a.Whole("number", 1);
            var made = mode switch
            {
                "linear" when objects.Count == 0 => Count(number),
                "linear" => Math.Abs(dz) > 0 ? ModelOps.ReplicateLinear(m, objects, dx, dy, dz, number) : ModelOps.ReplicateLinear(m, objects, dx, dy, number),
                "radial" => ModelOps.ReplicateRadial(m, objects, cx, cy, angle, number),
                "mirror" => ModelOps.ReplicateMirror(m, objects, x1, y1, x2, y2),
                "story" when objects.Count == 0 => [],
                "story" => ModelOps.ReplicateStories(m, objects, Stories(a, m)),
                _ => throw new ArgumentException("mode is linear, radial, mirror or story."),
            };
            var skip = a.Texts("skip");
            foreach (var o in made) ModelOps.StripCopy(m, o, skip);
            var madeLinks = new List<LinkObject>();
            foreach (var k in links)
                switch (mode)
                {
                    case "linear":
                        for (var n = 1; n <= number; n++) madeLinks.Add(EtabsObjects.CopyTo(m, k, (x, y) => (x + dx * n, y + dy * n), dz * n));
                        break;
                    case "radial":
                        for (var n = 1; n <= number; n++)
                        {
                            var (s, c) = Math.SinCos(angle * n * Math.PI / 180);
                            madeLinks.Add(EtabsObjects.CopyTo(m, k, (x, y) => (cx + (x - cx) * c - (y - cy) * s, cy + (x - cx) * s + (y - cy) * c), 0));
                        }
                        break;
                    case "mirror":
                        double ux = x2 - x1, uy = y2 - y1, l2 = ux * ux + uy * uy;
                        madeLinks.Add(EtabsObjects.CopyTo(m, k, (x, y) => { var t = ((x - x1) * ux + (y - y1) * uy) / l2; return (2 * (x1 + t * ux) - x, 2 * (y1 + t * uy) - y); }, 0));
                        break;
                    case "story":
                        // A link is on the story of its upper end.
                        var top = Math.Max(m.StoryIndex(k.StoryI), m.StoryIndex(k.StoryJ));
                        foreach (var to in Stories(a, m).Where(x => m.StoryIndex(x) != top)) madeLinks.Add(EtabsObjects.CopyTo(m, k, (x, y) => (x, y), m.Elevation(m.StoryIndex(to)) - m.Elevation(top)));
                        break;
                }
            if (made.Count + madeLinks.Count == 0) throw new ArgumentException("Each object is already on the stories given: name other stories to replicate to.");
            // Replicate Assigns > Links: Properties and Local Axes (Edit/Replicate/Replicate Assigns 6 Links.jpg).
            foreach (var k in madeLinks)
            {
                if (skip.Contains("Links:Properties", StringComparer.OrdinalIgnoreCase)) k.Property = null;
                if (skip.Contains("Links:Local Axes", StringComparer.OrdinalIgnoreCase)) k.Angle = 0;
            }
            // Delete Original Objects: the copies stay, the objects copied go.
            if (delete) { foreach (var o in objects) ModelOps.Remove(m, o); EtabsObjects.Delete(m, links.Select(k => k.Label)); }
            var answer = new JsonObject { ["made"] = Names(made) };
            if (madeLinks.Count > 0) answer["links"] = LinkNames(madeLinks);
            return (JsonNode)answer;
        }));

        static List<ModelOps.Obj> Count(int n) => n is >= 1 and <= 100 ? [] : throw new ArgumentException("The number of copies is from 1 to 100.");
    }

    private static JsonArray LinkNames(IEnumerable<LinkObject> list) => new(list.Select(k => (JsonNode)k.Label).ToArray());

    private static JsonNode MoveObjects(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var links = FindLinks(a, link.Model);
        var objects = FindBeside(a, link.Model, links);
        double dx = a.Number("dx", 0), dy = a.Number("dy", 0), dz = a.Number("dz", 0);
        return Core(() => link.Edit(m =>
        {
            var answer = new JsonObject { ["moved"] = new JsonArray([.. (objects.Count == 0 ? [] : ModelOps.Move(m, objects, dx, dy, dz)).Select(x => (JsonNode)ModelOps.NameOf(m, x))]) };
            if (links.Count == 0) return (JsonNode)answer;
            // A moved link keeps its label: only its joints change.
            foreach (var k in links)
            {
                var at = EtabsObjects.CopyTo(m, k, (x, y) => (x + dx, y + dy), dz);
                (k.PointI, k.StoryI, k.PointJ, k.StoryJ) = (at.PointI, at.StoryI, at.PointJ, at.StoryJ);
                EtabsObjects.Links(m).Remove(at);
            }
            answer["links"] = LinkNames(links);
            return answer;
        }));
    }

    private static JsonNode AddWallOpenings(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        // SAP2000 has no wall opening object (its areas have no opening kind, and its Draw menu no Draw Wall Openings): the
        // opening was kept only in the Engine and never reached the .SDB (every-command test on P01, 2026-12-06).
        if (link.Model.Target == ProgramOptions.Sap2000)
            throw new ToolInputException("SAP2000 has no wall openings: draw the wall as the areas round the opening (add_walls / draw areas), as in SAP2000 itself.");
        var list = a.Items("openings").ToList();
        if (list.Count == 0) throw new ToolInputException("Give the openings.");
        var saved = ModelFile.ToJson(link.Model);
        try
        {
            return Core(() => link.Edit(m =>
            {
                var made = new JsonArray();
                foreach (var o in list)
                {
                    if (o.TryGetProperty("corners", out var c) && c.ValueKind == JsonValueKind.Array)
                        made.Add(WallOpenings.AddOpening(m, c.EnumerateArray().Select(p => p.ValueKind == JsonValueKind.Array && p.GetArrayLength() == 3
                            ? (p[0].GetDouble(), p[1].GetDouble(), p[2].GetDouble()) : throw new ArgumentException("Each corner is [x, y, z].")).ToList()));
                    else
                    {
                        var wall = o.TryGetProperty("wall", out var w) ? w.GetString() ?? "" : "";
                        var at = wall.IndexOf('@');
                        if (at <= 0) throw new ArgumentException("Give each opening its 'corners', or a 'wall' as label@story with from, sill, width and height.");
                        double N(string k) => o.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : throw new ArgumentException($"Give the opening's '{k}'.");
                        made.Add(WallOpenings.AddOpeningIn(m, wall[..at], wall[(at + 1)..], N("from"), N("sill"), N("width"), N("height")));
                    }
                }
                return (JsonNode)new JsonObject { ["openings"] = made };
            }));
        }
        catch (Exception ex) when (ex is ToolInputException or InvalidOperationException or FormatException)
        {
            // One step: a refused opening or wall leaves the model as it was.
            link.Restore(ModelFile.FromJson(saved), link.Path);
            throw;
        }
    }

    private static JsonNode DivideWallsForOpenings(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var names = a.Texts("objects").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (names.Count == 0) throw new ToolInputException("Name the walls, as label@story.");
        var walls = names.Select(n => n.IndexOf('@') is var i and > 0 ? (n[..i], n[(i + 1)..]) : throw new ToolInputException($"'{n}' is not label@story.")).ToList();
        var saved = ModelFile.ToJson(link.Model);
        try
        {
            return Core(() => link.Edit(m =>
            {
                var pieces = WallOpenings.Divide(m, walls);
                if (pieces.Count == 0) throw new ArgumentException("None of the selected walls has an opening in its plane: draw one with Draw Wall Openings first.");
                return (JsonNode)new JsonObject { ["pieces"] = new JsonArray(pieces.Select(p => (JsonNode)p).ToArray()) };
            }));
        }
        catch (Exception ex) when (ex is ToolInputException or InvalidOperationException or FormatException)
        {
            // One step: a refused opening or wall leaves the model as it was.
            link.Restore(ModelFile.FromJson(saved), link.Path);
            throw;
        }
    }

    private static JsonNode ReverseFrames(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var objects = Find(a, link.Model);
        // A point force stays as its record is, as ETABS 23.2 keeps it (W16, 2026-12-17); other programs' reverse is not seen.
        var pointForcesStay = link.Model.Target == StructuralModel.Targets[0];
        return Core(() => link.Edit(m => (JsonNode)new JsonObject { ["reversed"] = Names(objects.Select(o => ModelOps.Reverse(m, o, pointForcesStay)).ToList()) }));
    }

    private static JsonNode BeamsToSlabs(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var objects = Find(a, link.Model);
        return Core(() => link.Edit(m =>
        {
            var (made, left) = BeamSlabs.Convert(m, objects);
            if (made.Count == 0) throw new ArgumentException("None of the selected objects is a beam this converts: " + string.Join("; ", left.Take(5)) + ".");
            return (JsonNode)new JsonObject { ["floors"] = Names(made), ["left"] = new JsonArray(left.Select(x => (JsonNode)x).ToArray()) };
        }));
    }

    private static JsonNode JoinFrames(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var objects = Find(a, link.Model);
        return Core(() => link.Edit(m =>
        {
            var before = objects.Count;
            var left = ModelOps.Join(m, objects);
            if (left.Count >= before) throw new ArgumentException("None of the selected beams run on from each other in a straight line, end to end on one story, with nothing else at the joint between.");
            return (JsonNode)new JsonObject { ["frames"] = Names(left) };
        }));
    }

    private static JsonNode AlignJoints(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var mode = a.Need("mode");
        if (mode is "trim" or "extend" && a.Text("boundary").Length == 0)
        {
            var (strips, tendons, ends) = (a.Texts("strips"), a.Texts("tendons"), (a.TryGetProperty("ends", out _) ? a.Items("ends") : []).Select(p => p.EnumerateArray().Select(v => v.GetDouble()).ToArray()).ToList());
            if (ends.Any(p => p.Length != 3)) throw new ToolInputException("Each of 'ends' is [x, y, z].");
            var picked = a.Texts("objects").Count == 0 ? [] : Find(a, link.Model);
            if (strips.Count + tendons.Count == 0 && (ends.Count == 0 || !picked.Any(o => o.Line))) throw new ToolInputException($"Select what to {mode}: a frame with the joint at the end to {mode}, a design strip or a tendon.");
            if (picked.Count < (strips.Count + tendons.Count > 0 ? 1 : 2)) throw new ToolInputException($"Also select the frames or shells to {(mode == "trim" ? "trim at" : "extend to")}.");
            return Core(() => link.Edit(m =>
            {
                var r = TrimExtend.Run(m, picked, ends, strips, tendons, mode == "extend");
                if (r.Frames + r.Strips + r.Tendons == 0) throw new ArgumentException(r.OffLevel.Count > 0 ? $"{string.Join(", ", r.OffLevel)}: the new end would be between two levels, and the model's joints stand on its levels."
                    : mode == "trim" ? "Nothing selected crosses what was picked between its ends, so nothing was trimmed." : "Nothing selected lies ahead of the ends that were picked, so nothing was extended.");
                return (JsonNode)new JsonObject { ["changed"] = r.Frames + r.Strips + r.Tendons, ["frames"] = r.Frames, ["strips"] = r.Strips, ["tendons"] = r.Tendons, ["off_level"] = new JsonArray([.. r.OffLevel.Select(x => (JsonNode)x)]) };
            }));
        }
        if (mode is "trim" or "extend")
        {
            var objects = Find(a, link.Model);
            var boundary = Core(() => ModelOps.Find(link.Model, a.Need("boundary")));
            return Core(() => link.Edit(m =>
            {
                var n = ModelOps.TrimExtend(m, objects, boundary, mode == "extend");
                if (n == 0) throw new ArgumentException(mode == "trim" ? "No selected beam crosses the boundary beam's line between its ends." : "No selected beam stops short of the boundary beam's line.");
                return (JsonNode)new JsonObject { ["changed"] = n };
            }));
        }
        var rows = a.Items("joints").Select(x => x.ValueKind == JsonValueKind.Array ? x.EnumerateArray().ToList() : []).ToList();
        if (rows.Count == 0) throw new ToolInputException("Select the joints to align.");
        if (rows.Any(x => x.Count is not (3 or 5) || x[2].ValueKind != JsonValueKind.String || x.Where((_, i) => i != 2).Any(y => y.ValueKind != JsonValueKind.Number))) throw new ToolInputException("Each joint is [x, y, story], or [x, y, story, new x, new y] for mode 'nearest'.");
        if (mode == "nearest")
            return Core(() => link.Edit(m =>
            {
                var n = 0;
                foreach (var r in rows.Where(r => r.Count == 5)) n += ModelOps.AlignJoints(m, [(r[0].GetDouble(), r[1].GetDouble(), r[2].GetString()!)], r[3].GetDouble(), r[4].GetDouble());
                if (n == 0) throw new ArgumentException("Each selected joint is already on the nearest selected frame or edge.");
                return (JsonNode)new JsonObject { ["aligned"] = n };
            }));
        if (mode is not ("x" or "y")) throw new ToolInputException("mode is x, y, nearest, trim or extend.");
        if (!a.TryGetProperty("value", out var v) || v.ValueKind != JsonValueKind.Number) throw new ToolInputException("Give the ordinate to align to.");
        var joints = rows.Select(x => (x[0].GetDouble(), x[1].GetDouble(), x[2].GetString()!)).ToList();
        return Core(() => link.Edit(m =>
        {
            var n = ModelOps.AlignJoints(m, joints, mode == "x" ? v.GetDouble() : null, mode == "y" ? v.GetDouble() : null);
            // Nothing aligned is said, as mode 'nearest' says it (0.4.115 every-command test: a joint the model has not got
            // was taken as aligned).
            if (n == 0) throw new ArgumentException("No selected joint moved: each is on that ordinate already, or the model has no joint there.");
            return (JsonNode)new JsonObject { ["aligned"] = n };
        }));
    }

    private static JsonNode ReplaceFloors(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var objects = Find(a, link.Model, areasFirst: true);
        var outlines = a.Items("outlines").Select(o => o.ValueKind == JsonValueKind.Array ? o.EnumerateArray().Select(p => p.ValueKind == JsonValueKind.Array && p.GetArrayLength() == 2 ? (p[0].GetDouble(), p[1].GetDouble()) : throw new ToolInputException("Each corner is [x, y].")).ToList() : throw new ToolInputException("Each outline is a list of [x, y].")).ToList();
        return Core(() => link.Edit(m => (JsonNode)new JsonObject { ["floors"] = Names(ModelOps.ReplaceFloors(m, objects, outlines.Select(o => (IReadOnlyList<(double, double)>)o).ToList())) }));
    }

    /// <summary>The names SAP2000's Change Labels can give, by the field of relabel_objects.</summary>
    private static (string Field, string Kind)[] SapNames =>
        [("joints", "joint"), ("frames", "frame"), ("areas", "area"), ("solids", "solid"), ("frame_sections", "frame section"), ("area_sections", "area section"),
         ("functions", "function"), ("load_cases", "case"), ("load_patterns", "pattern"), ("materials", "material")];

    private static JsonNode RelabelObjects(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        Dictionary<string, string> Map(string name) => a.TryGetProperty(name, out var o) && o.ValueKind == JsonValueKind.Object
            ? o.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString()!.Trim() : throw new ToolInputException($"'{name}' gives each label a new label.")) : [];
        var frames = Map("frames");
        var areas = Map("areas");
        // A SAP2000 model with SAP2000's own tables: every kind of name, and all that names it follows (S2k/SapLabels.cs).
        if (link.Model.Target == ProgramOptions.Sap2000 && link.Model.Source is { Program: "sap2000" })
        {
            var maps = SapNames.Select(k => (k.Kind, Map: Map(k.Field))).Where(k => k.Map.Count > 0).ToDictionary(k => k.Kind, k => k.Map);
            var auto = a.Texts("auto");
            if (auto.Count == 0 && maps.Count == 0) auto = ["joint", "frame", "area"];
            var control = new SapLabels.Control(a.Text("prefix"), (int)a.Number("next", 1), (int)a.Number("increment", 1), a.Text("first", "Z"), a.Text("second", "Y"), (int)a.Number("digits", 0));
            return Core(() => link.EditWhole(m =>
            {
                var tables = auto.Count > 0 ? CsiTables.CsiTableText.Parse(S2kWriter.Write(m).Text) : null;
                foreach (var kind in auto) maps[kind] = SapLabels.Auto(tables!, kind, control);
                var (made, n) = SapLabels.Rename(m, maps);
                return (made, (JsonNode)new JsonObject { ["relabelled"] = n, ["kept"] = new JsonArray() });
            }));
        }
        if (SapNames.FirstOrDefault(k => k.Field is not ("frames" or "areas") && Map(k.Field).Count > 0) is { Field: not null } other)
            throw new ToolInputException($"'{other.Field}' are renamed on a model with SAP2000's own tables: save this one as a SAP2000 file first."); // SAP2000 itself
        return Core(() => link.Edit(m =>
        {
            if (frames.Count + areas.Count > 0) return (JsonNode)new JsonObject { ["relabelled"] = ModelOps.ChangeLabels(m, frames, areas), ["kept"] = new JsonArray() };
            var (n, kept) = ModelOps.Relabel(m);
            return (JsonNode)new JsonObject { ["relabelled"] = n, ["kept"] = new JsonArray(kept.Select(k => (JsonNode)k).ToArray()) };
        }));
    }

    private static JsonNode AddTemplate(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var kind = a.Need("kind").ToLowerInvariant();
        // SAP2000's own templates, on a SAP2000 model (its New Model forms, pictured 2026-12-22).
        if (SapTemplates.Kinds.Contains(kind))
        {
            if (link.Model.Target != "sap2000") throw new ToolInputException($"The {kind} template is SAP2000's: the model is for {link.Model.Target}.");
            var form = ModelerTools.SapForm(a, link.Model.Title, kind);
            return Core(() => link.Edit(m =>
            {
                var made = SapTemplates.AddTo(m, form);
                SapFoundations.Take(m, made.Model);
                var said = new JsonObject { ["joints"] = made.Joints, ["frames"] = made.Frames, ["areas"] = made.Areas, ["coordinate_system"] = made.System };
                if (kind == SapPipesPlates.Kind && SapPipesPlates.NotProven(form) is { } note) said["note"] = note;
                return (JsonNode)said;
            }));
        }
        return Core(() => link.Edit(m =>
        {
            List<string> Range()
            {
                var top = m.StoryIndex(a.Need("top_story")); var bottom = m.StoryIndex(a.Need("bottom_story"));
                if (top < 1 || bottom < 1) throw new ArgumentException("Pick a top and a bottom story above the base.");
                if (bottom > top) throw new ArgumentException("The bottom story is above the top story.");
                return m.Stories.Skip(bottom).Take(top - bottom + 1).Select(s => s.Name).ToList();
            }
            var at = new AddTemplates2D.Place { X = a.Number("x", 0), Y = a.Number("y", 0), Angle = a.Number("angle", 0) };
            AddTemplates2D.Made made;
            switch (kind)
            {
                case "2d_frame":
                    made = AddTemplates2D.Frame(m, a.Text("type", "portal"), Range(), a.Whole("bays", 1), a.Number("bay_width"), a.Number("gap_width", 0),
                        a.Need("columns"), a.Need("beams"), a.Text("braces"), a.Text("restraints", "pinned"), at);
                    break;
                case "2d_truss":
                    made = AddTemplates2D.Truss(m, a.Text("type", "sloped"), a.Need("story"), a.Whole("divisions", 1), a.Number("length"), a.Number("height"),
                        a.Need("chords"), a.Need("diagonals"), a.Text("verticals"), at);
                    break;
                case "2d_wall":
                    AddTemplates2D.Opening? op = null;
                    if (a.TryGetProperty("opening", out var o) && o.ValueKind == JsonValueKind.Object)
                        op = new(o.Number("l", 0), o.Number("h", 0), o.Number("b", 0), o.Number("d", 0));
                    made = AddTemplates2D.Wall(m, Range(), a.Whole("bays", 1), a.Number("bay_width"), a.Need("section"), op, a.Text("restraints", "pinned"), at);
                    break;
                default:
                {
                    var t = ModelerTools.Quick(a, m.Title, kind, m.Target);
                    if (a.TryGetProperty("use", out var u) && u.ValueKind == JsonValueKind.Object)
                        foreach (var p in u.EnumerateObject()) if (p.Value.ValueKind == JsonValueKind.String && p.Value.GetString() is { Length: > 0 } v) t.Use[p.Name] = v;
                    var areas = m.AreaAssigns.Count; var frames = m.LineAssigns.Count;
                    QuickTemplates.AddTo(m, t, Range(), m.Grids.Where(g => g.Direction == "X").Select(g => g.Coordinate).ToArray(), m.Grids.Where(g => g.Direction == "Y").Select(g => g.Coordinate).ToArray());
                    return (JsonNode)new JsonObject { ["frames"] = m.LineAssigns.Count - frames, ["floors"] = m.AreaAssigns.Count - areas };
                }
            }
            return (JsonNode)new JsonObject
            {
                ["frames"] = new JsonArray(made.Frames.Select(f => (JsonNode)f).ToArray()),
                ["walls"] = new JsonArray(made.Walls.Select(f => (JsonNode)f).ToArray()), ["supports"] = made.Supports,
            };
        }));
    }

    private static JsonNode MergeJoints(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var joints = a.Texts("joints");
        if (joints.Count < 2) throw new ToolInputException("Select two joints or more to merge.");
        return Core(() => link.Edit(m =>
        {
            var (merged, removed) = ModelOps.MergePoints(m, joints, a.Number("tolerance", 0));
            return (JsonNode)new JsonObject { ["merged"] = merged, ["removed"] = Names(removed) };
        }));
    }

    private static JsonNode Reshape(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        if (a.Text("kind") is { Length: > 0 } kind)
        {
            var at = a.Items("from").Select(x => x.ValueKind == JsonValueKind.Number ? x.GetDouble() : double.NaN).ToArray();
            if (at.Length is not (2 or 3) || at.Any(double.IsNaN)) throw new ToolInputException("Give from as [x, y] or [x, y, z].");
            var put = Pair(a, "to"); var name = a.Need("object");
            return Core(() => link.Edit(m => { ObjectReshape.Move(m, kind, name, at, put); return (JsonNode)new JsonObject { ["reshaped"] = name, ["kind"] = kind }; }));
        }
        var o = Core(() => ModelOps.Find(link.Model, a.Need("object")));
        var f = Pair(a, "from"); var t = Pair(a, "to");
        // A frame and an area of one number and no kind said: the one that has an end or corner there.
        if (o.Line && link.Model.AreaOn(o.Label, o.Story) is not null && ModelOps.KindOf(link.Model, a.Need("object")).Kind.Length == 0 && !ModelOps.HasCorner(link.Model, o, f[0], f[1])) o = o with { Line = false };
        return Core(() => link.Edit(m => (JsonNode)new JsonObject { ["reshaped"] = ModelOps.Reshape(m, o, f[0], f[1], t[0], t[1]).ToString() }));
    }

    private static double[] Pair(JsonElement a, string name)
    {
        var v = a.Items(name).Select(x => x.ValueKind == JsonValueKind.Number ? x.GetDouble() : double.NaN).ToArray();
        if (v.Length != 2 || v.Any(double.IsNaN)) throw new ToolInputException($"Give {name} as [x, y].");
        return v;
    }

    private static JsonNode Divide(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var objects = Find(a, link.Model);
        var hinged = objects.Where(o => ModelOps.LosesHinges(link.Model, o)).ToList();
        // Named only when the frame was divided: one that nothing crosses stays whole, hinges and all.
        JsonNode Done(StructuralModel m, List<ModelOps.Obj> made)
        {
            var r = new JsonObject { ["parts"] = Names(made) };
            var gone = hinged.Where(o => !m.LineAssigns.Exists(x => x.Label == o.Label && x.Story == o.Story) || made.Contains(o)).ToList();
            if (gone.Count > 0) r["note"] = $"{e.Program.Name} takes the hinges off a frame that is divided, and so did this: {string.Join(", ", gone)}. Assign them again to the parts that need them.";
            return r;
        }
        if (a.TryGetProperty("levels", out var lv) && lv.ValueKind == JsonValueKind.True)
            return Core(() => link.Edit(m =>
            {
                // Only the frames, walls and ramps that span more than one story are broken; one selected with them that does not stays.
                bool Many(ModelOps.Obj o) => o.Line ? Math.Abs(m.Line(o.Label)!.StoriesBelowI) > 1 : m.Area(o.Label)!.StoriesBelow is { Count: > 0 } b && b.Max() - b.Min() > 1;
                var many = objects.Where(Many).ToList();
                if (many.Count == 0) throw new ArgumentException("None of the selected objects spans more than one story: no story level lies between their ends.");
                return Done(m, many.SelectMany(o => o.Line ? ModelOps.DivideAtLevels(m, o) : ModelOps.DivideAreaAtLevels(m, o)).ToList());
            }));
        if (a.TryGetProperty("points", out var pv) && pv.ValueKind == JsonValueKind.Array)
        {
            var pts = Numbers(a, "points", 2);
            return Core(() => link.Edit(m =>
            {
                var made = new List<ModelOps.Obj>();
                foreach (var o in objects)
                {
                    if (!o.Line) continue;
                    var line = m.Line(o.Label)!; var (i, j) = (m.Point(line.PointI)!, m.Point(line.PointJ)!);
                    var (dx, dy) = (j.X - i.X, j.Y - i.Y); var l2 = dx * dx + dy * dy; if (l2 <= 0) continue;
                    var at = pts.Select(p => (t: ((p[0] - i.X) * dx + (p[1] - i.Y) * dy) / l2, p))
                        .Where(x => Math.Abs((x.p[0] - i.X) * dy - (x.p[1] - i.Y) * dx) / Math.Sqrt(l2) <= ModelEdit.Tolerance * 10).Select(x => x.t).ToList();
                    if (at.Any(t => t > 1e-6 && t < 1 - 1e-6)) made.AddRange(ModelOps.DivideAt(m, o, at));
                }
                if (made.Count == 0) throw new ArgumentException("Nothing crosses the selected beams between their ends: they stay whole.");
                return Done(m, made);
            }));
        }
        var parts = a.Whole("parts", 2);
        return Core(() => link.Edit(m => Done(m, objects.SelectMany(o => ModelOps.Divide(m, o, parts)).ToList())));
    }
}
