using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Model;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// The Engine's ETABS objects beyond frames and shells (Ahmed 2026-12-04: "nothing is impossible as it is done in etabs
/// ... the modelling itself and going into the csi program should be complete"): Draw Links, Assign > Link, Edit Links,
/// curved beams and floor edges (Line Drawing Type, Modify/Show Frame Type, Slab Edge Type), Draw Reference Points and
/// Planes, Draw Dimension Lines, Draw Developed Elevation Definition, Draw Wall Stacks, Auto Draw Cladding and the user
/// mesh of shells. Each is kept in the model as ETABS writes it in its .e2k (<see cref="EtabsObjects"/>), so it reaches
/// ETABS on every route. Engine only; each call is one undo step.
/// </summary>
public static class EtabsObjectTools
{
    private static OfflineEtabs Offline(ICsiLink e, string? tool = null)
    {
        var o = e as OfflineEtabs ?? throw new ToolInputException("This is the Engine's own Draw, Assign or Edit item (no CSI program behind it). In a live program use its own menus.");
        // SAP2000 26.3 has links, curved frames and Quick Draw Area of its own: each answers in SAP2000's words, not as
        // another program's objects (add_links, set_curve, quick_area_around_point on P01 and Model-B, 0.4.113 SAP2000 report
        // bug 13, Ehab 2026-12-07). A quick area is a plain area, which the .SDB save writes as any other.
        if (o.Model.Target == ProgramOptions.Sap2000 && SapWords(tool) is { } why) throw new ToolInputException(why);
        if (o.Model.Target == ProgramOptions.Sap2000 && tool is "quick_area_around_point" or "set_curve") return o;
        // SAFE's Draw menu has it too, and the area is a plain slab there as well (menu sweep, 2027-01-02: it was drawn by nothing).
        if (o.Model.Target == ProgramOptions.Safe && tool is "quick_area_around_point") return o;
        // SAFE's Draw menu has Dimension Lines, Reference Points and Reference Planes too (Ehab's pictures of SAFE 20.1), and its
        // file keeps them as ETABS's does. The menu offered them and the tool said no (every-button run, Ahmed 2026-12-30).
        if (o.Model.Target == ProgramOptions.Safe && tool is "add_dimension_lines" or "delete_dimension_lines" or "set_reference_geometry") return o;
        // SAFE's curved beams, walls and floor edges are ETABS's, in the same record of its file (Ahmed 2027-01-02).
        if (o.Model.Target == ProgramOptions.Safe && tool is "set_curve") return o;
        // File > Import of a drawing: SAFE's floor plan and SAP2000's AutoCAD .dxf file (2026-12-31).
        if (tool is "add_dxf_model") return o;
        // These are one program's own objects (its .e2k has them); SAP2000's and SAFE's models have their own tools.
        if (o.Model.Target is "sap2000" or "safe")
            throw new ToolInputException($"These objects are {StructuralModel.TargetName("etabs")}'s own; this model is a {StructuralModel.TargetName(o.Model.Target)} model: use its own Draw and Assign items.");
        return o;
    }

    /// <summary>What a SAP2000 model answers to an item SAP2000 has in its own way; null for the others.</summary>
    private static string? SapWords(string? tool)
    {
        var sap = StructuralModel.TargetName(ProgramOptions.Sap2000);
        return tool switch
        {
            "add_links" or "assign_links" or "edit_links" => $"{sap} draws its links with Draw > Draw 2 Joint Link and Draw 1 Joint Link: use draw_sap_object (kind link, with a link property from define_link), and assign_sap_object_data or reverse_objects (kind link) to change them.",
            _ => null,
        };
    }

    private static T Core<T>(Func<T> work)
    {
        try { return work(); }
        catch (ArgumentException ex) { throw new ToolInputException(ex.Message); }
        catch (EtabsException ex) { throw new ToolInputException(ex.Message); }
    }

    // Numbers read from the call, bent input refused in words rather than thrown (a list that is not one, a value
    // that is no number, a count that is no whole number).
    private static double[] Nums(JsonElement x) => x.ValueKind == JsonValueKind.Array ? x.EnumerateArray().Select(Num).ToArray() : [double.NaN];
    private static double Num(JsonElement v) => v.ValueKind == JsonValueKind.Number ? v.GetDouble() : double.NaN;
    private static int Int(JsonElement a, string k, int d) => a.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : d;
    private static bool Finite(IEnumerable<double[]> rows) => rows.All(r => r.All(double.IsFinite));

    private const string Links = "\"links\":{\"type\":\"array\",\"items\":{\"type\":\"string\"},\"description\":\"Link labels (K1, ...).\"}";

    public static IReadOnlyList<Tool> All { get; } =
    [
        new("etabs_objects",
            "The model's link objects, curved beams and floor edges, user meshes, reference points and planes, dimension lines and developed elevations, as ETABS keeps them.", // ETABS itself
            """{"type":"object","properties":{}}""",
            Ask.Never, List, _ => "List the links, curves and drawing objects"),
        new("add_links",
            "Draw > Draw Links: two-joint links, each [x1, y1, x2, y2] in plan on each story given (both ends on that story), or [x1, y1, z1, x2, y2, z2] in space (each end at a story level or between two, a joint set below the story above). ETABS has no one-joint link object: a support at one joint is a point spring.", // ETABS itself
            """{"type":"object","required":["links"],"properties":{"links":{"type":"array","items":{"type":"array","items":{"type":"number"}},"description":"[x1, y1, x2, y2] with stories, or [x1, y1, z1, x2, y2, z2]"},"stories":{"type":"array","items":{"type":"string"}},"property":{"type":"string","description":"Link property; the first defined when left out."},"angle":{"type":"number"}}}""",
            Ask.Changes, AddLinks, a => $"Draw {a.Items("links").Count()} links"),
        new("assign_links",
            "Assign > Link > Link Properties and Local Axes: the property and/or the local axis angle (degrees) of the links named. unique_name: another name for one link, as its Information form gives.",
            "{\"type\":\"object\",\"required\":[\"links\"],\"properties\":{" + Links + ",\"property\":{\"type\":\"string\"},\"angle\":{\"type\":\"number\"},\"unique_name\":{\"type\":\"string\"}}}",
            Ask.Changes, AssignLinks, a => $"Assign {a.Texts("links").Count} links"),
        new("edit_links",
            "Edit > Edit Links: 'reverse' (Reverse Link Connectivity: end I becomes end J) or 'delete'. ETABS 23.2's Edit Links has no Divide Links, so 'divide' is refused on an ETABS model.", // ETABS itself
            "{\"type\":\"object\",\"required\":[\"links\",\"action\"],\"properties\":{" + Links + ",\"action\":{\"type\":\"string\",\"enum\":[\"reverse\",\"divide\",\"delete\"]},\"parts\":{\"type\":\"integer\"}}}",
            Ask.Changes, EditLinks, a => $"{a.Text("action")} {a.Texts("links").Count} links"),
        new("set_curve",
            "Draw Beam (Line Drawing Type), Assign > Frame > Modify/Show Frame Type, Assign > Shell > Modify/Show Slab Edge Type: makes a beam ('object' label@story), a wall (Wall Object Curve Data: its plan line, top and bottom) or a floor's edge ('edge' n, from corner n to n + 1) curved, as ETABS: 'type' Straight Line, Circular Curve (one 'through' point on the arc), Multilinear Curve, Spline Curve or Bezier Curve ('through' points in order from I to J), in plan at the level. On a SAP2000 model (Edit > Edit Lines > Edit Curved Frame Geometry): any frame, 'type' Circular Arc - 3rd Point Coords or Parabolic Arc - 3rd Point Coords through one 'through' point [x, y, z] in global coordinates, or Circular Arc - Planar Point & Radius with 'radius' and a 'through' point in the arc's plane on the side of its centre, 'segments' straight segments (10, SAP2000's default); Straight Frame, with nothing else, makes a curved one straight again.", // ETABS itself
            """{"type":"object","required":["object","type"],"properties":{"object":{"type":"string"},"edge":{"type":"integer"},"type":{"type":"string","enum":["Straight Line","Straight Frame","Circular Curve","Multilinear Curve","Spline Curve","Bezier Curve","Circular Arc - 3rd Point Coords","Circular Arc - Planar Point & Radius","Parabolic Arc - 3rd Point Coords"]},"through":{"type":"array","items":{"type":"array","items":{"type":"number"}}},"tension":{"type":"number"},"radius":{"type":"number","description":"SAP2000's Circular Arc - Planar Point & Radius only."},"segments":{"type":"integer","description":"SAP2000 only: the curve's straight segments."}}}""",
            Ask.Changes, SetCurve, a => $"Make {a.Text("object")} a {a.Text("type")}"),
        new("set_reference_geometry",
            "Draw > Draw Reference Points and Draw Reference Planes, and their Modify/Show forms: the model's whole list of reference 'points' ({x, y, visible}) and/or 'planes' ({z, label, visible}). A list given replaces the one there.",
            """{"type":"object","properties":{"points":{"type":"array","items":{"type":"object","properties":{"x":{"type":"number"},"y":{"type":"number"},"visible":{"type":"boolean"}}}},"planes":{"type":"array","items":{"type":"object","properties":{"z":{"type":"number"},"label":{"type":"string"},"visible":{"type":"boolean"}}}}}}""",
            Ask.Changes, SetReference, _ => "Set the reference points and planes"),
        new("add_dimension_lines",
            "Draw > Draw Dimension Lines: each [x1, y1, x2, y2], the two points measured, drawn 'offset' to the left of the line between them (Plan Offset Normal).",
            """{"type":"object","required":["lines"],"properties":{"lines":{"type":"array","items":{"type":"array","items":{"type":"number"}}},"offset":{"type":"number"}}}""",
            Ask.Changes, AddDimensions, a => $"Draw {a.Items("lines").Count()} dimension lines"),
        new("delete_dimension_lines",
            "Deletes the user's dimension lines by their number in etabs_objects (from 1); ETABS's default lines of a grid system stay.", // ETABS itself
            """{"type":"object","required":["numbers"],"properties":{"numbers":{"type":"array","items":{"type":"integer"}}}}""",
            Ask.Changes, DeleteDimensions, a => $"Delete {a.Items("numbers").Count()} dimension lines"),
        new("set_developed_elevation",
            "Draw > Draw Developed Elevation Definition: the developed elevation 'name' along the plan points 'points' ([x, y] in order); with 'rename', gives it that name; with 'delete', takes it away (View > Set Elevation View's Change Name and Delete Elevation).",
            """{"type":"object","required":["name"],"properties":{"name":{"type":"string"},"points":{"type":"array","items":{"type":"array","items":{"type":"number"}}},"rename":{"type":"string"},"delete":{"type":"boolean"}}}""",
            Ask.Changes, SetElevation, a => $"Developed elevation {a.Text("name")}"),
        new("add_dxf_model",
            "File > Import > .DXF File of Floor Plan ('plan') or of 3D Model ('3d'), as ETABS 23.2 Ultimate imports them (FP1 and 3D1 saves, 2026-12-14): frames [[x1, y1, z1, x2, y2, z2], ...] in the model's length " +
            "become beams (beam section, insertion point 8, top center), columns (column section) or braces (brace section) by their slope (a line on a frame already there: a floor plan's makes a second frame on it, FP1; a 3D model's keeps the frame and its section, a beam then at insertion point 8, W32); " +
            "areas [[[x, y, z], ...], ...] become floors of the floor section at the top insertion point and on no diaphragm, or walls of the wall section. On '3d', the joints of the lines at the base are restrained UX UY UZ, fixed ones too (W32). " +
            "On 'plan', at 'story': joints [[x, y], ...]; columns [[x, y, turn], ...] (blocks, from the story below, turn in degrees); openings [[[x, y], ...], ...]; strips [{layer: A or B, points, left, right}] (no save shows these four yet).",
            """{"type":"object","required":["kind"],"properties":{"kind":{"type":"string","enum":["plan","3d"]},"frames":{"type":"array","items":{"type":"array","items":{"type":"number"}}},"areas":{"type":"array","items":{"type":"array","items":{"type":"array","items":{"type":"number"}}}},""" +
            """ "frame_layers":{"type":"array","items":{"type":"string"},"description":"SAP2000 only: the layer of each frame, in their order; each layer becomes a group"},"area_layers":{"type":"array","items":{"type":"string"}},"links":{"type":"array","items":{"type":"array","items":{"type":"number"}},"description":"SAP2000 only: two ends, or one point for a link of one joint"},"link_layers":{"type":"array","items":{"type":"string"}},"curves":{"type":"array","items":{"type":"array","items":{"type":"number"}},"description":"SAP2000 only: [number of the frame from 0, x, y, z on the arc, segments]"},"solids":{"type":"array","items":{"type":"array","items":{"type":"array","items":{"type":"number"}}},"description":"SAP2000 only: eight corners each"},"solid_layers":{"type":"array","items":{"type":"string"}},"joint_layers":{"type":"array","items":{"type":"string"}},"beam":{"type":"string"},"column":{"type":"string"},"brace":{"type":"string"},"floor":{"type":"string"},"wall":{"type":"string"},"story":{"type":"string"},"joints":{"type":"array","items":{"type":"array","items":{"type":"number"}}},"columns":{"type":"array","items":{"type":"array","items":{"type":"number"}}},""" +
            """ "openings":{"type":"array","items":{"type":"array","items":{"type":"array","items":{"type":"number"}}}},"strips":{"type":"array","items":{"type":"object","properties":{"layer":{"type":"string","enum":["A","B"]},"points":{"type":"array","items":{"type":"array","items":{"type":"number"}}},"left":{"type":"number"},"right":{"type":"number"}}}}}}""",
            Ask.Changes, ImportDxfModel, a => $"Import the DXF's {a.Items("frames").Count()} lines and {a.Items("areas").Count()} areas"),
        new("user_mesh",
            "Edit > Edit Shells: 'merge' (Merge Shells to Create User Mesh: the floors named, on one story and sharing edges, become one floor whose user mesh is those floors), 'explode' (Explode User Mesh to Shells: each element of the floor's user mesh becomes a floor) 'remove' (Remove User Mesh From Shell Object) or 'convert' (Convert Current Mesh to User Mesh: meshes has, for each of objects, the elements the last analysis divided it into). " +
            "'import' is Draw > Import User Mesh as Shell Object: faces (each [[x, y, z], ...] of 3 or 4 corners, on one story level, sharing edges) become one floor of the section whose user mesh they are, at the top insertion point and on no diaphragm.",
            "{\"type\":\"object\",\"required\":[\"action\"],\"properties\":{\"action\":{\"type\":\"string\",\"enum\":[\"merge\",\"explode\",\"remove\",\"convert\",\"import\"]},\"objects\":{\"type\":\"array\",\"items\":{\"type\":\"string\"},\"description\":\"Floors as label@story.\"},\"faces\":{\"type\":\"array\",\"items\":{\"type\":\"array\",\"items\":{\"type\":\"array\",\"items\":{\"type\":\"number\"}}}},\"meshes\":{\"type\":\"array\",\"items\":{\"type\":\"array\",\"items\":{\"type\":\"array\",\"items\":{\"type\":\"array\",\"items\":{\"type\":\"number\"}}}}},\"section\":{\"type\":\"string\"}}}",
            Ask.Changes, UserMeshTool, a => $"{a.Text("action")} user mesh of {a.Texts("objects").Count} floors"),
        new("wall_stack_shapes",
            "Draw > Draw Wall Stacks: the New Wall Stack form's shapes (key, number, Name) with their Layout Data fields (symbol, label, default, unit: m, mm, a count or yes/no), and each shape's walls in its own axes ([x1, y1, x2, y2] in m from the stack's origin, the thickness in mm, and for a panel over an opening the opening's height in m). With 'shape' and 'fields', the walls of that shape so dimensioned.",
            """{"type":"object","properties":{"shape":{"type":"string"},"fields":{"type":"object","additionalProperties":{"type":["number","string"]}}}}""",
            Ask.Never, StackShapes, _ => "List the wall stack shapes"),
        new("add_wall_stack",
            "Draw > Draw Wall Stacks: a wall stack of one of the New Wall Stack form's shapes (wall_stack_shapes lists them and their fields), its local origin at 'at' [x, y], turned 'angle' degrees, from 'bottom_story' to 'top_story' (the whole building when left out), mirrored about axis 2 or 3 when asked. 'fields' are the form's Layout Data by symbol (L, LX1, T2, HO, N, Uniform Width ...): lengths in m, thicknesses in mm, as the form shows them; a field left out takes the form's default. The shape general (General Wall Section) takes 'walls' instead, each [x1, y1, x2, y2, thickness], the ends in m from the origin and the thickness in mm. Made as ETABS 23.2 makes it: wall panels on each story, cut at the openings' heads, a wall section Wall<n> per thickness, a pier label of its own, the group Wallstack<n>, supports at the base.", // ETABS itself
            """{"type":"object","required":["shape","at"],"properties":{"shape":{"type":"string","enum":["straight","end-zones","opening","C","C-lips","C-middle","L","I","E","F","single-cell","multi-cell","multi-cell-2","double-cell","double-cell-4","double-C","C-zones","C-zones-closed","general"]},"walls":{"type":"array","items":{"type":"array","items":{"type":"number"}}},"at":{"type":"array","items":{"type":"number"}},"angle":{"type":"number"},"bottom_story":{"type":"string"},"top_story":{"type":"string"},"fields":{"type":"object","additionalProperties":{"type":["number","string"]}},"mirror2":{"type":"boolean"},"mirror3":{"type":"boolean"}}}""",
            Ask.Changes, AddWallStack, a => $"Draw a {a.Text("shape")} wall stack"),
        new("auto_draw_cladding",
            "Draw > Auto Draw Cladding: null areas (section None, no stiffness or mass) round the outermost perimeter of every story, one per edge: along the outline of its floors ('use' floors, the default) or beams ('beams'), each panel in a group of its own (Cladding -A1, ...), or round the outer columns ('columns', no groups); with 'selected', only the objects named count.",
            """{"type":"object","properties":{"use":{"type":"string","enum":["floors","beams","columns"]},"selected":{"type":"array","items":{"type":"string"}}}}""",
            Ask.Changes, AutoCladding, a => $"Auto draw cladding using {a.Text("use", "floors")}"),
        new("quick_area_around_point",
            "Draw > Draw Floor/Wall Objects > Quick Draw Area Around Point (Plan): a rectangular floor 'x' by 'y' centred on 'at' [x, y] on each story given, of the slab 'section' (or None). As ETABS 23.2 does it, the rectangle stays square to the global axes; 'angle' (Local Axis) only turns the floor's local axes (ANG on its assignment). With 'trim' (Trim at Slab Edges?, Yes by default in the form), on a story where 'at' is inside a floor the rectangle is cut back to that floor's edges; where it is on no floor the whole rectangle is drawn.",
            """{"type":"object","required":["at","x","y","stories","section"],"properties":{"at":{"type":"array","items":{"type":"number"}},"x":{"type":"number"},"y":{"type":"number"},"angle":{"type":"number"},"stories":{"type":"array","items":{"type":"string"}},"section":{"type":"string"},"trim":{"type":"boolean"}}}""",
            Ask.Changes, QuickArea, a => "Quick draw an area around a point"),
    ];

    // ---- list ----

    private static JsonNode List(JsonElement a, ICsiLink e)
    {
        var m = Offline(e).Model;
        static JsonArray P(double[] p) => new(p.Select(v => (JsonNode)Math.Round(v, 6)).ToArray());
        var dims = (m.DimensionLines ?? []).Where(d => d.DefaultSystem is null).ToList();
        return new JsonObject
        {
            ["links"] = new JsonArray(EtabsObjects.Links(m).Select(k => (JsonNode)new JsonObject
            {
                ["label"] = k.Label, ["i"] = k.PointI + "@" + k.StoryI, ["j"] = k.PointJ + "@" + k.StoryJ, ["property"] = k.Property, ["angle"] = k.Angle,
            }).ToArray()),
            ["curves"] = new JsonArray((m.Curves ?? []).Select(c => (JsonNode)new JsonObject
            {
                ["object"] = c.Label + "@" + c.Story, ["kind"] = c.Kind == "line" ? "beam" : "floor edge " + c.Edge, ["type"] = c.Type,
                ["points"] = new JsonArray(c.Points.Select(p => (JsonNode)P(p)).ToArray()), ["length"] = Math.Round(EtabsObjects.Length(c), 6),
            }).ToArray()),
            ["user_meshes"] = new JsonArray((m.UserMeshes ?? []).Select(u => (JsonNode)new JsonObject { ["object"] = u.Label + "@" + u.Story, ["points"] = u.Points.Count, ["elements"] = u.Quads.Count }).ToArray()),
            ["reference_points"] = new JsonArray((m.ReferencePoints ?? []).Select(r => (JsonNode)new JsonObject { ["x"] = r.X, ["y"] = r.Y, ["visible"] = r.Visible }).ToArray()),
            ["reference_planes"] = new JsonArray((m.ReferencePlanes ?? []).Select(r => (JsonNode)new JsonObject { ["label"] = r.Label, ["z"] = r.Z, ["visible"] = r.Visible }).ToArray()),
            ["dimension_lines"] = new JsonArray(dims.Select((d, i) => (JsonNode)new JsonObject
            {
                ["number"] = i + 1, ["from"] = P([d.X1, d.Y1]), ["to"] = P([d.X2, d.Y2]), ["length"] = Math.Round(Math.Sqrt((d.X2 - d.X1) * (d.X2 - d.X1) + (d.Y2 - d.Y1) * (d.Y2 - d.Y1)), 6),
            }).ToArray()),
            ["developed_elevations"] = new JsonArray((m.DevelopedElevations ?? []).Select(x => (JsonNode)new JsonObject { ["name"] = x.Name, ["points"] = new JsonArray(x.Points.Select(p => (JsonNode)P(p)).ToArray()) }).ToArray()),
        };
    }

    // ---- links ----

    private static JsonNode AddLinks(JsonElement a, ICsiLink e)
    {
        var link = Offline(e, "add_links");
        var rows = a.Items("links").Select(Nums).ToList();
        if (!Finite(rows)) throw new ToolInputException("Each link is [x1, y1, x2, y2] (with stories) or [x1, y1, z1, x2, y2, z2], in numbers.");
        if (rows.Count == 0) throw new ToolInputException("Give links.");
        if (rows.Any(r => r.Length is not (4 or 6))) throw new ToolInputException("Each link is [x1, y1, x2, y2] (with stories) or [x1, y1, z1, x2, y2, z2].");
        var stories = a.Texts("stories");
        var angle = a.TryGetProperty("angle", out var an) && an.ValueKind == JsonValueKind.Number ? an.GetDouble() : 0;
        return Core(() => link.Edit(m =>
        {
            var property = a.Text("property") is { Length: > 0 } p ? p : PropertyDefs.Links(m).Select(l => l.Name).FirstOrDefault()
                ?? throw new ArgumentException("Define a link property first (Define > Link/Support Properties).");
            if (!EtabsObjects.PropertyExists(m, property)) throw new ArgumentException($"There is no link property '{property}'.");
            var made = new List<string>();
            foreach (var r in rows)
            {
                if (r.Length == 6)
                {
                    var (pi, si) = EtabsObjects.JointAt(m, r[0], r[1], r[2]);
                    var (pj, sj) = EtabsObjects.JointAt(m, r[3], r[4], r[5]);
                    if (pi == pj && si == sj) throw new ArgumentException("A link joins two joints: its two ends are at one place. (ETABS has no one-joint link object; a support at one joint is a point spring.)"); // ETABS itself
                    var k = EtabsObjects.Add(m, m.Point(pi)!.X, m.Point(pi)!.Y, si, m.Point(pj)!.X, m.Point(pj)!.Y, sj, property, angle);
                    // A joint below a story level keeps its own plan point.
                    k.PointI = pi; k.PointJ = pj;
                    made.Add(k.Label);
                    continue;
                }
                if (stories.Count == 0) throw new ArgumentException("Give the stories for links drawn in plan.");
                foreach (var s in stories) made.Add(EtabsObjects.Add(m, r[0], r[1], s, r[2], r[3], s, property, angle).Label);
            }
            return (JsonNode)new JsonObject { ["links"] = new JsonArray(made.Select(x => (JsonNode)x).ToArray()), ["property"] = property };
        }));
    }

    private static List<string> Named(JsonElement a, StructuralModel m)
    {
        var names = a.Texts("links");
        if (names.Count == 0) throw new ToolInputException("Select links first.");
        foreach (var n in names) if (EtabsObjects.Link(m, n) is null) throw new ToolInputException($"There is no link '{n}'.");
        return names;
    }

    private static JsonNode AssignLinks(JsonElement a, ICsiLink e)
    {
        var link = Offline(e, "assign_links");
        var names = Named(a, link.Model);
        var property = a.Text("property") is { Length: > 0 } p ? p : null;
        double? angle = a.TryGetProperty("angle", out var an) && an.ValueKind == JsonValueKind.Number ? an.GetDouble() : null;
        var named = a.TryGetProperty("unique_name", out _) ? a.Text("unique_name", "") : null;
        if (property is null && angle is null && named is null) throw new ToolInputException("Give a property, an angle or a unique_name.");
        if (named is not null && names.Count != 1) throw new ToolInputException("A unique name is given to one link at a time.");
        return Core(() => link.Edit(m =>
        {
            if (property is not null && property != "None" && !EtabsObjects.PropertyExists(m, property)) throw new ArgumentException($"There is no link property '{property}'.");
            foreach (var n in names)
            {
                var k = EtabsObjects.Link(m, n)!;
                if (property is not null) k.Property = property == "None" ? null : property;
                if (angle is { } g) k.Angle = g;
                if (named is not null) EtabsObjects.Rename(m, n, named);
            }
            return (JsonNode)new JsonObject { ["assigned"] = names.Count };
        }));
    }

    /// <summary>The model is made for ETABS: its target, or the .edb it was opened from.</summary>
    static bool OnEtabs(StructuralModel m) => m.Target == "etabs" || m.Target == "" && m.OpenedFrom?.Path is { } opened && opened.EndsWith(".edb", StringComparison.OrdinalIgnoreCase);

    private static JsonNode EditLinks(JsonElement a, ICsiLink e)
    {
        var link = Offline(e, "edit_links");
        var action = a.Need("action");
        // ETABS 23.2's Edit > Edit Links holds only Reverse Link Connectivity (etabs-objects/misc, Ahmed's PC
        // 2026-12-04): the Engine has no option the program lacks (0.4.113 run bug 2, Ehab 2026-12-07). Said before the
        // links are looked up, so the answer is the same whatever links are named (every-option rerun, Ehab 2026-12-07).
        if (action == "divide" && OnEtabs(link.Model))
            throw new ToolInputException("ETABS's Edit > Edit Links has no Divide Links; only Reverse Link Connectivity and delete."); // ETABS itself
        var names = Named(a, link.Model);
        return Core(() => link.Edit(m =>
        {
            switch (action)
            {
                case "reverse":
                    foreach (var n in names) EtabsObjects.Reverse(EtabsObjects.Link(m, n)!);
                    return (JsonNode)new JsonObject { ["reversed"] = names.Count };
                case "delete":
                    return new JsonObject { ["deleted"] = EtabsObjects.Delete(m, names) };
                case "divide" when OnEtabs(m):
                    throw new ArgumentException("ETABS's Edit > Edit Links has no Divide Links; only Reverse Link Connectivity and delete."); // ETABS itself
                case "divide":
                    var parts = a.TryGetProperty("parts", out var pp) && pp.ValueKind == JsonValueKind.Number && pp.TryGetInt32(out var pn) ? pn : 2;
                    var made = names.SelectMany(n => EtabsObjects.Divide(m, EtabsObjects.Link(m, n)!, parts)).Select(k => (JsonNode)k.Label).ToArray();
                    return new JsonObject { ["links"] = new JsonArray(made) };
                default:
                    throw new ArgumentException("The action is reverse, divide or delete.");
            }
        }));
    }

    // ---- curves ----

    private static (string Label, string Story) LabelAt(string name)
    {
        var at = name.LastIndexOf('@');
        return at > 0 ? (name[..at], name[(at + 1)..]) : throw new ToolInputException($"'{name}' is not label@story.");
    }

    /// <summary>set_curve on a SAP2000 model: a frame made one of SAP2000 26.3's three curve types by one point in
    /// space (sap-kinds-am V01, Ahmed's PC 2026-12-06, and P1, 2026-12-12), so the .SDB save writes it. ETABS's types, floor edges and spline
    /// tension are refused in SAP2000's words.</summary>
    private static JsonNode SetSapCurve(JsonElement a, OfflineEtabs link)
    {
        var sap = StructuralModel.TargetName(ProgramOptions.Sap2000);
        var type = a.Need("type").Trim();
        if (a.TryGetProperty("edge", out _)) throw new ToolInputException($"{sap} has no floor edge curves ('edge'): it curves frames (Edit > Edit Lines > Edit Curved Frame Geometry).");
        if (a.TryGetProperty("tension", out _)) throw new ToolInputException($"{sap} has no spline tension: its curved frames are circular or parabolic arcs.");
        // SAP2000's own word for a curve taken off (its form's Line Object Type; F1b, 2026-12-22).
        if (type.Equals(SapCurve.Straight, StringComparison.OrdinalIgnoreCase))
        {
            if (a.TryGetProperty("through", out _) || a.TryGetProperty("radius", out _) || a.TryGetProperty("segments", out _)) throw new ToolInputException($"A {SapCurve.Straight} takes no 'through' point, radius or segments.");
            var (l, s) = LabelAt(a.Need("object"));
            return Core(() => link.Edit(m =>
            {
                if ((m.Curves?.RemoveAll(x => x.Kind == "line" && x.Label == l && x.Story == s) ?? 0) == 0) throw new ArgumentException($"There is no curved frame {l}@{s}.");
                if (m.Curves!.Count == 0) m.Curves = null;
                return (JsonNode)new JsonObject { ["object"] = l + "@" + s, ["type"] = SapCurve.Straight };
            }));
        }
        type = SapCurve.Type(type)
            ?? throw new ToolInputException($"{sap} has no '{type}' curve type: its curved frames (Edit > Edit Lines > Edit Curved Frame Geometry) are {string.Join(", ", SapCurve.Types.Select(t => t.Name))}.");
        var radius = 0.0;
        if (a.TryGetProperty("radius", out var rv) != (type == SapCurve.PlanarRadius) || type == SapCurve.PlanarRadius && (rv.ValueKind != JsonValueKind.Number || !(radius = rv.GetDouble()).Equals(Math.Abs(radius)) || radius == 0))
            throw new ToolInputException($"A 'radius' above 0 goes with a {SapCurve.PlanarRadius} curve, and with no other.");
        var through = (a.TryGetProperty("through", out _) ? a.Items("through") : []).Select(Nums).ToList();
        if (through.Count != 1 || through[0].Length != 3 || !Finite(through)) throw new ToolInputException($"A {type} curve takes one 'through' point [x, y, z], in global coordinates.");
        var segments = Int(a, "segments", SapCurve.DefaultSegments);
        if (segments < 1 || a.TryGetProperty("segments", out var sg) && (sg.ValueKind != JsonValueKind.Number || !sg.TryGetInt32(out _))) throw new ToolInputException("'segments' is a whole number of 1 or more.");
        var (label, story) = LabelAt(a.Need("object"));
        return Core(() => link.Edit(m =>
        {
            var f = Physical.Frames(m).FirstOrDefault(x => x.Label == label && x.Story == story) ?? throw new ArgumentException($"There is no frame {label}@{story}.");
            double[] i = [f.I.X, f.I.Y, f.I.Z], j = [f.J.X, f.J.Y, f.J.Z];
            var points = SapCurve.Points(type, i, through[0], j, segments, radius);
            var c = new CurveData { Kind = "line", Label = label, Story = story, Type = type, Points = [i, j, through[0]], Extra = ["NUMSEGS", segments.ToString(System.Globalization.CultureInfo.InvariantCulture)] };
            if (radius > 0) c.Extra.AddRange(["RADIUS", radius.ToString("R", System.Globalization.CultureInfo.InvariantCulture)]);
            m.Curves?.RemoveAll(x => x.Kind == "line" && x.Label == label && x.Story == story);
            (m.Curves ??= []).Add(c);
            return (JsonNode)new JsonObject { ["object"] = label + "@" + story, ["type"] = c.Type, ["segments"] = segments, ["length"] = Math.Round(SapCurve.Length(points), 6) };
        }));
    }

    private static JsonNode SetCurve(JsonElement a, ICsiLink e)
    {
        var link = Offline(e, "set_curve");
        if (link.Model.Target == ProgramOptions.Sap2000) return SetSapCurve(a, link);
        // SAP2000's own curve types and its segment count are not this program's (its types start with the same word).
        if (a.Need("type").Trim() is var sapType && SapCurve.Type(sapType) is not null)
            throw new ToolInputException($"'{sapType}' is a {StructuralModel.TargetName(ProgramOptions.Sap2000)} curve type; this model's are Straight Line, {string.Join(", ", CurveData.Types)}.");
        if (a.TryGetProperty("segments", out _)) throw new ToolInputException($"'segments' is a {StructuralModel.TargetName(ProgramOptions.Sap2000)} curved frame's; this model's circular curves take only their 'through' point.");
        var (label, story) = LabelAt(a.Need("object"));
        var edge = Int(a, "edge", 0);
        var through = (a.TryGetProperty("through", out _) ? a.Items("through") : []).Select(Nums).ToList();
        if (!Finite(through)) throw new ToolInputException("Each 'through' point is [x, y], in numbers.");
        if (through.Any(p => p.Length is < 2 or > 3)) throw new ToolInputException("Each 'through' point is [x, y].");
        var tension = a.TryGetProperty("tension", out var t) && t.ValueKind == JsonValueKind.Number ? E2k.E2kText.Number(t.GetDouble()) : null;
        return Core(() => link.Edit(m =>
        {
            var kind = edge > 0 ? "area" : m.Area(label) is { Kind: AreaKind.Wall } && m.LineOn(label, story) is null ? "wall" : "line";
            var c = EtabsObjects.SetCurve(m, kind, label, story, edge, a.Need("type"), through, tension);
            return (JsonNode)(c is null
                ? new JsonObject { ["object"] = label + "@" + story, ["type"] = "Straight Line" }
                : new JsonObject { ["object"] = label + "@" + story, ["type"] = c.Type, ["length"] = Math.Round(EtabsObjects.Length(c), 6) });
        }));
    }

    // ---- reference geometry, dimension lines, developed elevations ----

    private static JsonNode SetReference(JsonElement a, ICsiLink e)
    {
        var link = Offline(e, "set_reference_geometry");
        static bool Vis(JsonElement x) => !x.TryGetProperty("visible", out var v) || v.ValueKind != JsonValueKind.False;
        static double N(JsonElement x, string k) => x.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && double.IsFinite(v.GetDouble()) ? v.GetDouble() : throw new ToolInputException($"Each item needs '{k}'.");
        // A list of objects, checked before the model is touched: bent input is refused in words.
        static List<JsonElement> Objects(JsonElement a, string k) => a.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Array && v.EnumerateArray().All(x => x.ValueKind == JsonValueKind.Object)
            ? v.EnumerateArray().ToList() : throw new ToolInputException($"'{k}' is a list of {{{(k == "points" ? "x, y" : "z, label")}, visible}}.");
        var points = a.TryGetProperty("points", out _) ? Objects(a, "points") : null;
        var planes = a.TryGetProperty("planes", out _) ? Objects(a, "planes") : null;
        return Core(() => link.Edit(m =>
        {
            var sys = m.GridSystem.Length > 0 ? m.GridSystem : "G1";
            if (points is { } pts)
            {
                var list = pts.Select(x => new ReferencePoint { System = sys, X = N(x, "x"), Y = N(x, "y"), Visible = Vis(x) }).ToList();
                m.ReferencePoints = list.Count > 0 ? list : null;
            }
            if (planes is { } pls)
            {
                var list = new List<ReferencePlane>();
                foreach (var x in pls)
                {
                    var label = x.TryGetProperty("label", out var l) && l.ValueKind == JsonValueKind.String && l.GetString() is { Length: > 0 } s ? s : "RP" + (list.Count + 1);
                    if (list.Exists(p => p.Label == label)) throw new ArgumentException($"Two reference planes are labelled '{label}'.");
                    list.Add(new ReferencePlane { System = sys, Z = N(x, "z"), Label = label, Visible = Vis(x) });
                }
                m.ReferencePlanes = list.Count > 0 ? list : null;
            }
            return (JsonNode)new JsonObject { ["points"] = m.ReferencePoints?.Count ?? 0, ["planes"] = m.ReferencePlanes?.Count ?? 0 };
        }));
    }

    private static JsonNode AddDimensions(JsonElement a, ICsiLink e)
    {
        var link = Offline(e, "add_dimension_lines");
        var rows = a.Items("lines").Select(Nums).ToList();
        if (rows.Count == 0 || rows.Any(r => r.Length != 4) || !Finite(rows)) throw new ToolInputException("Each dimension line is [x1, y1, x2, y2].");
        var offset = a.TryGetProperty("offset", out var o) && o.ValueKind == JsonValueKind.Number ? o.GetDouble() : 0;
        return Core(() => link.Edit(m =>
        {
            foreach (var r in rows) EtabsObjects.AddDimensionLine(m, r[0], r[1], r[2], r[3], offset);
            return (JsonNode)new JsonObject { ["added"] = rows.Count };
        }));
    }

    private static JsonNode DeleteDimensions(JsonElement a, ICsiLink e)
    {
        var link = Offline(e, "delete_dimension_lines");
        var numbers = a.Items("numbers").Select(x => x.ValueKind == JsonValueKind.Number && x.TryGetInt32(out var n) ? n : 0).ToHashSet();
        return Core(() => link.Edit(m =>
        {
            var user = (m.DimensionLines ?? []).Where(d => d.DefaultSystem is null).ToList();
            if (numbers.Any(n => n < 1 || n > user.Count)) throw new ArgumentException($"The model has dimension lines 1 to {user.Count}.");
            var gone = user.Where((_, i) => numbers.Contains(i + 1)).ToHashSet();
            m.DimensionLines!.RemoveAll(gone.Contains);
            if (m.DimensionLines.Count == 0) m.DimensionLines = null;
            return (JsonNode)new JsonObject { ["deleted"] = gone.Count };
        }));
    }

    private static JsonNode SetElevation(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var name = a.Need("name");
        var delete = a.TryGetProperty("delete", out var d) && d.ValueKind == JsonValueKind.True;
        var rename = a.Text("rename").Trim();
        var pts = delete || rename.Length > 0 ? [] : a.Items("points").Select(x => x.ValueKind == JsonValueKind.Array ? x.EnumerateArray().Select(v => v.ValueKind == JsonValueKind.Number ? v.GetDouble() : double.NaN).ToArray() : []).ToList();
        if (pts.Any(p => p.Length != 2 || !p.All(double.IsFinite))) throw new ToolInputException("Each point of a developed elevation is [x, y].");
        return Core(() => link.Edit(m =>
        {
            if (delete)
            {
                var n = m.DevelopedElevations?.RemoveAll(x => x.Name == name) ?? 0;
                if (n == 0) throw new ArgumentException($"There is no developed elevation '{name}'.");
                if (m.DevelopedElevations!.Count == 0) m.DevelopedElevations = null;
                return (JsonNode)new JsonObject { ["deleted"] = name };
            }
            if (rename.Length > 0)
            {
                var one = m.DevelopedElevations?.Find(x => x.Name == name) ?? throw new ArgumentException($"There is no developed elevation '{name}'.");
                if (m.DevelopedElevations.Any(x => x != one && x.Name.Equals(rename, StringComparison.OrdinalIgnoreCase))) throw new ArgumentException($"There is a developed elevation '{rename}' already.");
                one.Name = rename;
                return new JsonObject { ["elevation"] = rename };
            }
            var x = EtabsObjects.SetDevelopedElevation(m, name, pts);
            return new JsonObject { ["elevation"] = x.Name, ["points"] = x.Points.Count };
        }));
    }

    // ---- user mesh ----

    private static JsonNode ImportDxfModel(JsonElement a, ICsiLink e)
    {
        var link = Offline(e, "add_dxf_model");
        var threeD = a.Need("kind") == "3d";
        // What the ETABS saves show (insertion point 8, a second frame on a frame, supports at the base) is ETABS's and SAFE's own.
        // On a SAP2000 model a line is a plain frame and a closed line a plain area, one that is there stays as it is, no support is made,
        // and each layer is a group with what came from it, as SAP2000's own import of L418-frames.dxf saved them (2026-12-31).
        var sap = link.Model.Target == ProgramOptions.Sap2000;
        static Xyz P(double[] v, int at) => new(v[at], v[at + 1], v[at + 2]);
        // The layer of each frame, area and link, in their order; only SAP2000's import makes groups of them.
        var (frameLayers, areaLayers, linkLayers) = sap ? (a.Texts("frame_layers"), a.Texts("area_layers"), a.Texts("link_layers")) : ([], [], []);
        var links = sap && a.ValueKind == JsonValueKind.Object && a.TryGetProperty("links", out _) ? a.Items("links").Select(f => f.EnumerateArray().Select(v => v.GetDouble()).ToArray()).ToList() : [];
        if (links.Any(f => f.Length is not (3 or 6))) throw new ToolInputException("Each link is [x1, y1, z1, x2, y2, z2], or [x, y, z] for one joint.");
        var linkProperty = links.Count > 0 ? SapOtherObjects.Properties(link.Model, "link").FirstOrDefault() ?? throw new ToolInputException("The model has no link property for the lines ticked under NL Links: define one first (Define > Section Properties > Link/Support Properties).") : "";
        List<double[][]> Given(string key) => sap && a.ValueKind == JsonValueKind.Object && a.TryGetProperty(key, out _) ? a.Items(key).Select(x => x.EnumerateArray().Select(c => c.ValueKind == JsonValueKind.Array ? c.EnumerateArray().Select(v => v.GetDouble()).ToArray() : [c.GetDouble()]).ToArray()).ToList() : [];
        var (solids, curves, points) = (Given("solids"), Given("curves").Select(c => c.Select(v => v[0]).ToArray()).ToList(), Given("joints").Select(c => c.Select(v => v[0]).ToArray()).ToList());
        if (solids.Any(s => s.Length != 8 || s.Any(c => c.Length != 3)) || curves.Any(c => c.Length != 5) || points.Any(c => c.Length != 3)) throw new ToolInputException("A solid has eight corners [x, y, z], a curve is [frame, x, y, z, segments] and a joint [x, y, z].");
        var solidProperty = solids.Count > 0 ? SapOtherObjects.Properties(link.Model, "solid").FirstOrDefault() ?? throw new ToolInputException("The model has no solid property for the meshes ticked under Solids: define one first (Define > Section Properties > Solid Properties).") : "";
        var frames = a.Items("frames").Select(f => f.EnumerateArray().Select(v => v.GetDouble()).ToArray()).ToList();
        if (frames.Any(f => f.Length != 6)) throw new ToolInputException("Each frame is [x1, y1, z1, x2, y2, z2].");
        var areas = a.Items("areas").Select(x => x.EnumerateArray().Select(c => c.GetArrayLength() == 3 ? new Xyz(c[0].GetDouble(), c[1].GetDouble(), c[2].GetDouble()) : throw new ToolInputException("Each corner is [x, y, z].")).ToList()).ToList();
        string Section(string key, bool frame)
        {
            var name = a.Text(key);
            if (name.Length == 0) throw new ToolInputException($"Give the {key} property.");
            if (frame ? !link.Model.FrameSections.Exists(s => s.Name == name) : !link.Model.ShellSections.Exists(s => s.Name == name)) throw new ToolInputException($"There is no {key} property '{name}'.");
            return name;
        }
        // FP1 (ETABS 23.2 Ultimate, 2026-12-14): a DXF line on an existing beam is a second frame on that beam's line, with the
        // beam's own label. A line drawn the other way along the beam, or on a column or brace, goes the same way; no save shows
        // those, so saving says they are not proven (Ahmed 2026-12-23).
        return Core(() => link.Edit(m =>
        {
            var had = m.Points.Select(p => p.Name).ToHashSet();
            var made = new JsonArray();
            var atBase = new List<Xyz>();
            bool OnBase(Xyz p) => m.Stories.Count > 0 && Math.Abs(p.Z - m.Elevation(m.Levels().First())) <= 1e-6 * Math.Max(1, Math.Abs(p.Z));
            void Layer(List<string> layers, int n, string type, string label, string story) { if (n < layers.Count && layers[n].Length > 0) StructureTools.PutInGroup(m, layers[n], type, label, story); }
            for (var n = 0; n < frames.Count; n++)
            {
                var f = frames[n];
                var (i, j) = (P(f, 0), P(f, 3));
                var plan = Math.Sqrt((i.X - j.X) * (i.X - j.X) + (i.Y - j.Y) * (i.Y - j.Y));
                var level = Math.Abs(i.Z - j.Z) <= 1e-6 * Math.Max(1, Math.Abs(i.Z));
                var (fromVertical, _) = m.Inclinations();
                var column = !level && Math.Atan2(plan, Math.Abs(j.Z - i.Z)) * 180 / Math.PI <= fromVertical + 1e-9;
                if (threeD && !sap) atBase.AddRange(new[] { i, j }.Where(OnBase));
                if (OnFrame(m, i, j) is { } under)
                {
                    if (sap) continue;
                    // W32 (ETABS 23.2, 2026-12-23): a 3D model's line on a frame that is there makes no second one. The frame keeps its
                    // section, and a beam goes to insertion point 8.
                    if (threeD)
                    {
                        // A brace drawn twice is back at its own point (W32), though one drawn once is at 8 (F20).
                        CsiProMax.Model.PropertyDefs.Put(under.Assign.Extra, "CARDINALPT", under.Kind == LineKind.Beam ? "8" : null);
                        made.Add(under.Assign.Label + "@" + under.Assign.Story);
                        continue;
                    }
                    var words = new List<List<string>> { ModelEdit.LineAssignDefaults(under.Kind, m.Units) };
                    if (under.Kind == LineKind.Beam) CsiProMax.Model.PropertyDefs.Put(words, "CARDINALPT", "8");
                    (under.Assign.Seconds ??= []).Add(new SecondFrame { Section = Section(under.Kind switch { LineKind.Beam => "beam", LineKind.Column => "column", _ => "brace" }, true), Extra = words, Turned = under.Turned });
                    made.Add(under.Assign.Label + "@" + under.Assign.Story);
                    continue;
                }
                var x = m.AddFrame(i, j, Section(level ? "beam" : column ? "column" : "brace", true));
                // FP1, 3D1: a beam from the DXF is at insertion point 8 (top center), and so is a brace (F20, 2026-12-31).
                if (sap) CsiProMax.Model.PropertyDefs.Put(x.Extra, "CARDINALPT", null); // SAP2000's own, the centroid
                else if (!column) CsiProMax.Model.PropertyDefs.Put(x.Extra, "CARDINALPT", "8");
                Layer(frameLayers, n, "LINE", x.Label, x.Story);
                // An arc is one curved frame through the middle of the arc, in so many pieces (D7.dxf, SAP2000 26.3, 2027-01-01).
                if (curves.Find(c => c[0] == n) is { } curve && Physical.Frames(m).FirstOrDefault(g => g.Label == x.Label && g.Story == x.Story) is { } g)
                    (m.Curves ??= []).Add(new CurveData { Kind = "line", Label = x.Label, Story = x.Story, Type = SapCurve.CircularArc3rdPoint, Points = [[g.I.X, g.I.Y, g.I.Z], [g.J.X, g.J.Y, g.J.Z], curve[1..4]], Extra = ["NUMSEGS", ((int)curve[4]).ToString(System.Globalization.CultureInfo.InvariantCulture)] });
                made.Add(x.Label + "@" + x.Story);
            }
            for (var n = 0; n < areas.Count; n++)
            {
                var c = areas[n];
                if (threeD && !sap) atBase.AddRange(c.Where(OnBase)); // a wall's foot too (F20, 2026-12-31)
                var x = m.AddArea(c, Section("floor", false), null, a.Text("wall") is { Length: > 0 } ? Section("wall", false) : null);
                if (!sap && m.Area(x.Label)?.Kind == AreaKind.Floor && CsiProMax.Model.PropertyDefs.Value(x.Extra, "CARDINALPOINT") is not null) CsiProMax.Model.PropertyDefs.Put(x.Extra, "CARDINALPOINT", "\"TOP\"");
                Layer(areaLayers, n, "AREA", x.Label, x.Story);
                made.Add(x.Label + "@" + x.Story);
            }
            for (var n = 0; n < links.Count; n++)
            {
                var name = SapOtherObjects.Draw(m, "link", links[n].Length == 3 ? [links[n]] : [links[n][..3], links[n][3..]], linkProperty);
                Layer(linkLayers, n, "LINK", name, "");
                made.Add("link " + name);
            }
            for (var n = 0; n < solids.Count; n++)
            {
                var name = SapOtherObjects.Draw(m, "solid", solids[n], solidProperty);
                Layer(a.Texts("solid_layers"), n, "SOLID", name, "");
                made.Add("solid " + name);
            }
            // a point is a joint of its own, in its layer's group
            for (var n = 0; n < points.Count; n++)
            {
                var (level, below) = m.PlacesOf([points[n][2]])[0];
                var (at, on) = (m.PointAt(points[n][0], points[n][1], below), m.Stories[level].Name);
                if (m.PointOn(at.Name, on) is null) m.PointAssigns.Add(new PointAssign { Point = at.Name, Story = on });
                Layer(a.Texts("joint_layers"), n, "POINT", at.Name, on);
                made.Add("joint " + at.Name + "@" + on);
            }
            if (!sap) PlanItems(m, made);
            // 3D1: the new joints at the base were restrained UX UY UZ, as the others there.
            if (threeD && !sap && m.Stories.Count > 0)
                foreach (var p in m.Points.Where(p => !had.Contains(p.Name)).ToList())
                    if (m.LineAssigns.Concat<Assign>(m.AreaAssigns).Any(x => x.Story == m.Stories[m.Levels().First()].Name) && UsedAtBase(m, p.Name)) m.AddSupport(p.X, p.Y, m.Stories[m.Levels().First()].Name, false);
            // W32: so was a joint there before, at the foot of a line of the DXF, that had been fixed.
            foreach (var p in atBase) m.AddSupport(p.X, p.Y, m.Stories[m.Levels().First()].Name, false);
            return (JsonNode)new JsonObject { ["objects"] = made };
        }));

        // The floor plan's other layers (Ahmed 2026-12-23: nothing left as "can't do"). No save of ETABS's shows them: joints, columns up to
        // the story from the one below, openings and strips are made as the Draw menu makes them (docs/NOT-PROVEN.md).
        void PlanItems(StructuralModel m, JsonArray made)
        {
            double[][] Rows(JsonElement list, int least) => [.. list.EnumerateArray().Select(r => r.EnumerateArray().Select(v => v.GetDouble()).ToArray() is var n && n.Length >= least ? n : throw new ToolInputException("Each point is [x, y]."))];
            List<JsonElement> Listed(string key) => a.TryGetProperty(key, out var list) && list.ValueKind == JsonValueKind.Array ? [.. list.EnumerateArray()] : [];
            double[][] Of(string key, int least) => a.TryGetProperty(key, out var list) && list.ValueKind == JsonValueKind.Array ? Rows(list, least) : [];
            var (joints, columns, openings, strips) = (Of("joints", 2), Of("columns", 2), Listed("openings").Select(o => Rows(o, 2)).ToList(), Listed("strips"));
            if (joints.Length + columns.Length + openings.Count + strips.Count == 0) return;
            var story = a.Need("story");
            var at = m.Stories.FindIndex(x => x.Name == story);
            if (at < 1) throw new ToolInputException($"There is no story '{story}' above the base.");
            foreach (var p in joints)
            {
                var point = m.PointAt(p[0], p[1]);
                var assign = m.PointOn(point.Name, story);
                if (assign is null) m.PointAssigns.Add(assign = new PointAssign { Point = point.Name, Story = story });
                // A joint of the plan is one the user drew, also where an object had its joint already (F11, ETABS 23.2, 2026-12-31).
                CsiProMax.Model.PropertyDefs.Put(assign.Extra, "USERJOINT", "\"Yes\"");
                made.Add(point.Name + "@" + story);
            }
            foreach (var p in columns)
            {
                var (low, high) = (new Xyz(p[0], p[1], m.Elevation(at - 1)), new Xyz(p[0], p[1], m.Elevation(at)));
                // On a column that is there it is a second frame, as a line on a beam is (F11).
                if (OnFrame(m, low, high) is { } there)
                {
                    var words = new List<List<string>> { ModelEdit.LineAssignDefaults(there.Kind, m.Units) };
                    if (p.Length > 2 && p[2] % 360 != 0) CsiProMax.Model.PropertyDefs.Put(words, "ANG", CsiProMax.E2k.E2kText.Number(p[2]));
                    (there.Assign.Seconds ??= []).Add(new SecondFrame { Section = Section("column", true), Extra = words, Turned = there.Turned });
                    made.Add(there.Assign.Label + "@" + there.Assign.Story);
                    continue;
                }
                var x = m.AddFrame(low, high, Section("column", true));
                if (p.Length > 2 && p[2] % 360 != 0) CsiProMax.Model.PropertyDefs.Put(x.Extra, "ANG", CsiProMax.E2k.E2kText.Number(p[2]));
                made.Add(x.Label + "@" + x.Story);
            }
            foreach (var o in openings)
            {
                var taken = m.Areas.Select(x => x.Label).Concat(SlabDefs.OpeningLineLabels(m)).ToHashSet(StringComparer.OrdinalIgnoreCase);
                made.Add(SlabDefs.SetOpening(m, Enumerable.Range(1, 1000000).Select(n => $"A{n}").First(n => !taken.Contains(n)), story, [.. o]).Name + "@" + story);
            }
            foreach (var g in strips)
            {
                var layer = g.Text("layer", "A") == "B" ? "B" : "A";
                var names = SlabDefs.Strips(m).Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var name = Enumerable.Range(1, 100000).Select(n => $"CS{layer}{n}").First(n => !names.Contains(n));
                SlabDefs.SetStrip(m, name, story, layer, [.. g.Items("points").Select(q => { var (x, y) = q.Point(); return new[] { x, y }; })], g.Number("left", 0), g.Number("right", 0), "Column", true, false, "", 1);
                made.Add(name);
            }
        }
    }

    // The frame already on the line from i to j, and whether the line runs the other way.
    private static (LineAssign Assign, LineKind Kind, bool Turned)? OnFrame(StructuralModel m, Xyz i, Xyz j)
    {
        static bool Near(double a, double b) => Math.Abs(a - b) <= 1e-6 * Math.Max(1, Math.Max(Math.Abs(a), Math.Abs(b)));
        int Level(double z) => m.Levels().FirstOrDefault(n => Near(m.Elevation(n), z), -1);
        PlanPoint? At(Xyz v) => m.Points.Find(p => Near(p.X, v.X) && Near(p.Y, v.Y));
        var (ki, kj) = (Level(i.Z), Level(j.Z));
        if (ki < 0 || kj < 0 || At(i) is not { } a || At(j) is not { } b) return null;
        var story = m.Stories[Math.Max(ki, kj)].Name;
        var below = Math.Abs(ki - kj);
        // The line's first point is the lower one when the two are on different stories.
        var (low, high) = ki <= kj ? (a, b) : (b, a);
        foreach (var l in m.Lines.Where(l => l.StoriesBelowI == below))
        {
            var same = l.PointI == low.Name && l.PointJ == high.Name;
            if (!same && !(below == 0 && l.PointI == high.Name && l.PointJ == low.Name)) continue;
            if (m.LineOn(l.Label, story) is { } assign) return (assign, l.Kind, !same);
        }
        return null;
    }

    // A joint that an object at the base level uses.
    private static bool UsedAtBase(StructuralModel m, string point)
    {
        var b = m.Stories[m.Levels().First()].Name;
        return m.LineAssigns.Any(x => x.Story == b && m.Lines.Find(l => l.Label == x.Label) is { } l && (l.PointI == point || l.PointJ == point))
            || m.AreaAssigns.Any(x => x.Story == b && m.Area(x.Label) is { } ar && ar.PointNames.Contains(point));
    }

    private static JsonNode UserMeshTool(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var action = a.Need("action");
        if (action == "import")
        {
            // ETABS 23.2 Ultimate's UM1 (2026-12-14): the DXF's faces became one floor F2 of the chosen slab, TOP, no diaphragm,
            // with AREAUSERMESH points and quads.
            var section = a.Need("section");
            if (!link.Model.ShellSections.Exists(s => s.Name == section)) throw new ToolInputException($"There is no slab section '{section}'.");
            var faces = a.Items("faces").Select(f => f.EnumerateArray().Select(c => c.GetArrayLength() == 3 ? new Xyz(c[0].GetDouble(), c[1].GetDouble(), c[2].GetDouble()) : throw new ToolInputException("Each corner is [x, y, z].")).ToList()).ToList();
            if (faces.Count == 0 || faces.Any(f => f.Count is < 3 or > 4)) throw new ToolInputException("Give faces of three or four corners.");
            return Core(() => link.Edit(m => (JsonNode)new JsonObject { ["floor"] = UserMeshes.Merge(m, faces.Select(f => { var x = m.AddArea(f, section, null); return (x.Label, x.Story); }).ToList(), one: true) }));
        }
        var objects = a.Texts("objects").Select(LabelAt).ToList();
        if (objects.Count == 0) throw new ToolInputException("Select floors first.");
        return Core(() => link.Edit(m => action switch
        {
            "merge" => (JsonNode)new JsonObject { ["floor"] = UserMeshes.Merge(m, objects) },
            "explode" => new JsonObject { ["floors"] = new JsonArray(objects.SelectMany(o => UserMeshes.Explode(m, o.Label, o.Story)).Select(x => (JsonNode)x).ToArray()) },
            "remove" => new JsonObject { ["removed"] = objects.Count(o => UserMeshes.Remove(m, o.Label, o.Story)) },
            "convert" => Convert(m),
            _ => throw new ArgumentException("The action is merge, explode, remove, convert or import."),
        }));

        JsonNode Convert(StructuralModel m)
        {
            var meshes = a.Items("meshes").Select(e => e.EnumerateArray().Select(f => (IReadOnlyList<Xyz>)f.EnumerateArray().Select(c => c.GetArrayLength() == 3 ? new Xyz(c[0].GetDouble(), c[1].GetDouble(), c[2].GetDouble()) : throw new ArgumentException("Each corner is [x, y, z].")).ToList()).ToList()).ToList();
            if (meshes.Count != objects.Count) throw new ArgumentException("Give one mesh for each floor.");
            return new JsonObject { ["elements"] = objects.Select((o, i) => UserMeshes.Convert(m, o.Label, o.Story, meshes[i])).Sum() };
        }
    }

    // ---- wall stacks and cladding ----

    // The form's fields from the call: numbers, and Yes or No for a yes/no field.
    private static Dictionary<string, double> StackFields(JsonElement a)
    {
        var fields = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        if (a.ValueKind != JsonValueKind.Object || !a.TryGetProperty("fields", out var f) || f.ValueKind == JsonValueKind.Null) return fields;
        if (f.ValueKind != JsonValueKind.Object) throw new ToolInputException("'fields' is an object of the form's fields by symbol.");
        foreach (var p in f.EnumerateObject())
            fields[p.Name] = p.Value.ValueKind switch
            {
                JsonValueKind.Number => p.Value.GetDouble(),
                JsonValueKind.True => 1,
                JsonValueKind.False => 0,
                JsonValueKind.String when p.Value.GetString() is { } t && t.Equals("Yes", StringComparison.OrdinalIgnoreCase) => 1,
                JsonValueKind.String when p.Value.GetString() is { } t && t.Equals("No", StringComparison.OrdinalIgnoreCase) => 0,
                JsonValueKind.String when double.TryParse(p.Value.GetString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) => v,
                _ => throw new ToolInputException($"The field {p.Name} is a number."),
            };
        return fields;
    }

    private static JsonArray StackLines(IEnumerable<StackWall> walls) => new(walls.Select(w =>
    {
        var row = new JsonArray(Math.Round(w.Ax / 1000, 9), Math.Round(w.Ay / 1000, 9), Math.Round(w.Bx / 1000, 9), Math.Round(w.By / 1000, 9), w.Thickness);
        if (w.Opening is { } o) row.Add(Math.Round(o / 1000, 9));
        return (JsonNode)row;
    }).ToArray());

    private static JsonNode StackShapes(JsonElement a, ICsiLink e)
    {
        if (a.ValueKind == JsonValueKind.Object && a.Text("shape") is { Length: > 0 } shape)
            return Core(() => (JsonNode)new JsonObject { ["shape"] = WallStacks.Shape(shape).Key, ["walls"] = StackLines(WallStacks.Layout(shape, StackFields(a))) });
        return new JsonObject
        {
            ["shapes"] = new JsonArray(WallStacks.Shapes.Select(s => (JsonNode)new JsonObject
            {
                ["number"] = s.Number, ["key"] = s.Key, ["name"] = s.Name,
                ["fields"] = new JsonArray(s.Fields.Select(f => (JsonNode)new JsonObject { ["key"] = f.Key, ["label"] = f.Label, ["default"] = f.Default, ["unit"] = f.Unit }).ToArray()),
                ["walls"] = StackLines(WallStacks.Layout(s.Key)),
            }).ToArray()),
        };
    }

    private static JsonNode AddWallStack(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var at = a.Items("at").Select(EtabsObjectTools.Num).ToArray();
        if (at.Length != 2 || !at.All(double.IsFinite)) throw new ToolInputException("'at' is [x, y].");
        double Num(string k, double d) => a.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : d;
        bool Flag(string k) => a.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
        var fields = StackFields(a);
        var drawn = (a.TryGetProperty("walls", out var own) && own.ValueKind == JsonValueKind.Array ? own.EnumerateArray().ToList() : []).Select(Nums).Select(w => w.Length == 5 ? new StackWall(w[0] * 1000, w[1] * 1000, w[2] * 1000, w[3] * 1000, w[4]) : throw new ToolInputException("Each of 'walls' is [x1, y1, x2, y2, thickness].")).ToList();
        return Core(() => link.Edit(m =>
        {
            var r = WallStacks.Add(m, a.Need("shape"), at[0], at[1], Num("angle", 0), fields, a.Text("bottom_story"), a.Text("top_story"), Flag("mirror2"), Flag("mirror3"), drawn);
            return (JsonNode)new JsonObject
            {
                ["group"] = r.Group, ["pier"] = r.Pier, ["sections"] = new JsonArray(r.Sections.Select(x => (JsonNode)x).ToArray()),
                ["walls"] = new JsonArray(r.Walls.Select(x => (JsonNode)x).ToArray()),
            };
        }));
    }

    // Captured on Ahmed's PC 2026-12-04 (pc-captures/etabs-objects/quick-area): X 2000, Y 1000 clicked at (3000, 3000)
    // gives corners (2000 2500) (4000 2500) (4000 3500) (2000 3500) whatever the Local Axis; 30 adds ANG 30 after SECTION.
    private static JsonNode QuickArea(JsonElement a, ICsiLink e)
    {
        var link = Offline(e, "quick_area_around_point");
        var at = a.TryGetProperty("at", out var av) ? Nums(av) : [double.NaN];
        if (at.Length != 2 || !at.All(double.IsFinite)) throw new ToolInputException("'at' is [x, y].");
        double Num(string k, double d) => a.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : d;
        var (x, y, angle) = (Num("x", 0), Num("y", 0), Num("angle", 0));
        if (!(x > 0 && y > 0 && double.IsFinite(x) && double.IsFinite(y))) throw new ToolInputException("X and Y Dimension are above 0.");
        if (!double.IsFinite(angle)) throw new ToolInputException("The local axis angle is a number.");
        var stories = a.Texts("stories");
        if (stories.Count == 0) throw new ToolInputException("Give the stories.");
        var section = a.Need("section");
        var trim = a.TryGetProperty("trim", out var tv) && tv.ValueKind == JsonValueKind.True;
        return Core(() => link.Edit(m =>
        {
            if (section != "None" && !m.ShellSections.Any(s => s.Name == section)) throw new ArgumentException($"There is no slab section '{section}'.");
            var made = new List<string>();
            List<(double X, double Y)> rect = [(at[0] - x / 2, at[1] - y / 2), (at[0] + x / 2, at[1] - y / 2), (at[0] + x / 2, at[1] + y / 2), (at[0] - x / 2, at[1] + y / 2)];
            foreach (var story in stories)
            {
                var floor = m.AddSlab(trim ? TrimToFloor(m, story, at[0], at[1], rect) : rect, story, section);
                if (Math.Abs(angle % 360) > 1e-12)
                {
                    PropertyDefs.Put(floor.Extra, "ANG", null);
                    if (floor.Extra.Count == 0) floor.Extra.Add([]);
                    floor.Extra[0].InsertRange(0, ["ANG", E2k.E2kText.Number(angle)]);
                }
                made.Add(floor.Label + "@" + story);
            }
            return (JsonNode)new JsonObject { ["floors"] = new JsonArray(made.Select(n => (JsonNode)n).ToArray()) };
        }));
    }

    /// <summary>
    /// Trim at Slab Edges? Yes (ETABS 23.2's default, picture Draw/Properties of Object/Quick Draw Area Around Point,
    /// Ahmed's PC 2026-11-27): the rectangle cut back to the edges of the floor on the story that the point is in. The
    /// floor's outline is clipped by the rectangle (the rectangle is convex, so Sutherland-Hodgman holds for any floor
    /// shape). With no floor under the point, or nothing left, the whole rectangle.
    /// </summary>
    internal static List<(double X, double Y)> TrimToFloor(StructuralModel m, string story, double px, double py, List<(double X, double Y)> rect)
    {
        var points = m.Points.GroupBy(p => p.Name).ToDictionary(g => g.Key, g => g.First());
        foreach (var asg in m.AreaAssigns.Where(x => x.Story == story))
        {
            var area = m.Areas.FirstOrDefault(x => x.Label == asg.Label);
            if (area is null || area.Kind != AreaKind.Floor || area.StoriesBelow.Any(b => b != 0) || !area.PointNames.All(points.ContainsKey)) continue;
            var poly = area.PointNames.Select(n => (points[n].X, points[n].Y)).ToList();
            if (poly.Count < 3 || !Inside(poly, px, py)) continue;
            var cut = poly;
            for (var k = 0; k < rect.Count && cut.Count > 0; k++)
            {
                var (a0, a1) = (rect[k], rect[(k + 1) % rect.Count]);
                double Side((double X, double Y) p) => (a1.X - a0.X) * (p.Y - a0.Y) - (a1.Y - a0.Y) * (p.X - a0.X);
                var next = new List<(double X, double Y)>();
                for (var i = 0; i < cut.Count; i++)
                {
                    var (p, q) = (cut[i], cut[(i + 1) % cut.Count]);
                    double sp = Side(p), sq = Side(q);
                    if (sp >= 0) next.Add(p);
                    if ((sp >= 0) != (sq >= 0)) { var t = sp / (sp - sq); next.Add((p.X + (q.X - p.X) * t, p.Y + (q.Y - p.Y) * t)); }
                }
                cut = next;
            }
            // Corners that fall on one another (a floor edge on the rectangle's) are kept once.
            var tol = 1e-9 * Math.Max(1, rect.Max(r => Math.Max(Math.Abs(r.X), Math.Abs(r.Y))));
            var clean = new List<(double X, double Y)>();
            foreach (var c in cut)
                if (clean.Count == 0 || Math.Abs(clean[^1].X - c.X) > tol || Math.Abs(clean[^1].Y - c.Y) > tol) clean.Add((Math.Round(c.X, 9), Math.Round(c.Y, 9)));
            while (clean.Count > 1 && Math.Abs(clean[0].X - clean[^1].X) <= tol && Math.Abs(clean[0].Y - clean[^1].Y) <= tol) clean.RemoveAt(clean.Count - 1);
            return clean.Count >= 3 ? clean : rect;
        }
        return rect;

        static bool Inside(List<(double X, double Y)> poly, double x, double y)
        {
            var inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
                if ((poly[i].Y > y) != (poly[j].Y > y) && x < (poly[j].X - poly[i].X) * (y - poly[i].Y) / (poly[j].Y - poly[i].Y) + poly[i].X) inside = !inside;
            return inside;
        }
    }

    private static JsonNode AutoCladding(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var use = a.Text("use", "floors");
        var selected = a.Texts("selected");
        return Core(() => link.Edit(m =>
        {
            var made = Cladding.Draw(m, use, selected.Count > 0 ? selected : null);
            return (JsonNode)new JsonObject { ["panels"] = made.Count, ["names"] = new JsonArray(made.Take(50).Select(x => (JsonNode)x).ToArray()) };
        }));
    }
}
