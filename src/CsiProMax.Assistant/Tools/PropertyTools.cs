using CsiProMax.ProgramFiles;
using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Model;
using CsiProMax.E2k;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// The Modeler's Define and Assign items for properties: materials of every type, frame sections of every shape,
/// slab and wall types, property modifiers, member end releases, local axes, insertion points, end offsets and
/// springs (point, line, area). Modeler only; written into the .e2k and .s2k.
/// </summary>
public static class PropertyTools
{
    /// <summary>Puts a form's other fields (extras) in the program's table row of the definition; blank takes a field off.</summary>
    private static void SetRowExtras(StructuralModel m, JsonElement a, string table, string name)
    {
        if (!a.TryGetProperty("extras", out var x) || x.ValueKind != JsonValueKind.Object) return;
        var now = new Dictionary<string, string>(StructureExtras.Get(m, table, name));
        foreach (var p in x.EnumerateObject())
        {
            var v = (p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() ?? "" : p.Value.ToString()).Trim();
            var key = StructureExtras.Fields[table].First(f => f.Equals(p.Name, StringComparison.OrdinalIgnoreCase));
            if (v.Length == 0) now.Remove(key); else now[key] = v;
        }
        StructureExtras.Remove(m, table, name);
        if (now.Count > 0) StructureExtras.Set(m, table, name, now);
    }

    /// <summary>Refuses extras the form has no field for before anything changes (a refusal leaves the model as it was).</summary>
    /// <summary>The answer with what else was changed along with it (AlongWith), which the assistant and the page say.</summary>
    internal static JsonObject Also(JsonObject answer, IReadOnlyCollection<string> also)
    {
        if (also.Count > 0) answer["also_changed"] = new JsonArray([.. also.Select(x => (JsonNode)x)]);
        return answer;
    }

    private static void CheckExtras(JsonElement a, string[] fields, string what)
    {
        if (!a.TryGetProperty("extras", out var x) || x.ValueKind != JsonValueKind.Object) return;
        foreach (var p in x.EnumerateObject())
            if (!fields.Contains(p.Name, StringComparer.OrdinalIgnoreCase))
                throw new ToolInputException($"{what} has no field '{p.Name}'. It has: {string.Join(", ", fields)}.");
    }

    private static OfflineEtabs Offline(ICsiLink e) => e as OfflineEtabs
        ?? throw new ToolInputException("This is the Modeler's own Define or Assign item (no CSI program behind it). In a live program use its own tools or edit_table.");

    private static T Core<T>(Func<T> work)
    {
        try { return work(); }
        catch (ArgumentException ex) { throw new ToolInputException(ex.Message); }
        catch (EtabsException ex) { throw new ToolInputException(ex.Message); }
    }

    private const string Numbers = """{"type":"object","additionalProperties":{"type":"number"}}""";

    public static IReadOnlyList<Tool> All { get; } =
    [
        new("define_material_data",
            "Adds or changes a material of any type (Define > Material Properties, with its Design, Nonlinear, Damping and Time Dependent forms): Concrete, Steel, Rebar, Tendon, Aluminum, ColdFormed, Masonry, Other or (SAP2000 only) Soil, with its grade and values in the model's units: WEIGHTPERVOLUME, E, U (Poisson), A (thermal), FC for concrete, FY FU FYE FUE for steel, rebar, tendon, cold formed and aluminum; the nonlinear strains and acceptance criteria STRAINATFC STRAINATULTIMATE STRAINATHARDENING STRAINATMAXSTRESS STRAINATRUPTURE FINALSLOPE ENERGYDEGFACT IOTENSION LSTENSION CPTENSION IOCOMPRESSION LSCOMPRESSION CPCOMPRESSION. texts: HYSTYPE (hysteresis), SSTYPE (stress-strain curve), TIMEDEPCONCCODE. tables: everything else the forms hold, as rows of the program's own material tables by name (property_definitions lists them with their fields), e.g. {\"Damping Parameters\":[{\"ModalRatio\":\"0.05\"}], \"General\":[{\"Notes\":\"...\",\"Color\":\"Yellow\"}], \"Concrete Data\":[{\"LtWtConc\":\"Yes\",\"LtWtFact\":\"0.85\"}], \"Time Dependence - CEB-FIP 90\":[{...}]}; [] takes a table off. 'was': its name now; sections keep it under a new name.",
            """{"type":"object","required":["name","type","values"],"properties":{"name":{"type":"string"},"was":{"type":"string"},"type":{"type":"string"},"grade":{"type":"string"},"values":""" + Numbers + ""","texts":{"type":"object","additionalProperties":{"type":"string"}},"tables":{"type":"object","additionalProperties":{"type":"array","items":{"type":"object","additionalProperties":{"type":["string","number","boolean"]}}}}}}""",
            Ask.Changes, (a, e) =>
            {
                var link = Offline(e);
                var also = new List<string>();
                var mat = Core(() => link.Edit(m => { var kept = AlongWith.Kept(m, Was(a) ?? a.Need("name")); var made = PropertyDefs.SetMaterial(m, a.Need("name"), Was(a), a.Need("type"), a.Text("grade") is { Length: > 0 } g ? g : null, Values(a, "values", true), Texts(a), RowsOf(a)); also = AlongWith.MaterialType(m, kept, made); return made; }));
                return Also(new JsonObject { ["material"] = mat.Name, ["type"] = mat.Type }, also);
            }, a => $"Define the material {a.Text("name")}"),
        new("frame_section_to_sd",
            "Define > Frame Sections > Convert to SD Section (convert true: the section itself becomes a Section Designer section, its members keep it) or Copy to SD Section (convert false: a new Section Designer section named SD + its name).",
            """{"type":"object","required":["name"],"properties":{"name":{"type":"string"},"convert":{"type":"boolean"}}}""",
            Ask.Changes, (a, e) =>
            {
                var link = Offline(e);
                // SAP2000 26.3's Frame Properties form has no Convert to SD Section or Copy to SD Section (PC operator,
                // 2026-12-06, kind H of the button test): those are ETABS's own.
                if (link.Model.Target == "sap2000")
                    throw new ToolInputException("SAP2000 has no Convert to SD Section or Copy to SD Section: its Frame Properties form has Import New, Add New, Add Copy, Modify/Show and Delete.");
                var convert = a.TryGetProperty("convert", out var c) && c.ValueKind == JsonValueKind.True;
                var s = Core(() => link.Edit(m => FrameTableShapes.ToSd(m, a.Need("name"), convert)));
                return new JsonObject { ["name"] = s.Name, ["shape"] = s.Shape };
            }, a => $"Section Designer section from {a.Text("name")}"),
        new("define_frame_shape",
            "Adds or changes a frame section of any shape (Define > Section Properties > Frame Sections): Concrete Rectangular, Circle, Tee, L; Steel I/Wide Flange, Channel, Tee, Angle, Double Angle, Double Channel, Tube, Pipe, Rod (with .e2k dims), and every other shape of the program's list by its table fields in extras (Filled Steel Tube/Pipe, BU I Cover Plate, Standard Joist Section, Custom Steel Joist, Steel Plate, Steel Castellated, Steel Cellular, Concrete Trapezoid, Concrete Encasement Rectangle/Circle, Precast I, Concrete Cross, Box, Pipe, Cold Formed C/Z/Hat, Buckling Restrained Brace, General, Nonprismatic (rows: one per segment), Auto Select (rows: IncludedSec one per section), SD Section, Composite Shear Wall). dims are the shape's dimensions (D, B, TF, TW, ... as section_shapes lists them). modifiers (AMOD A2MOD A3MOD JMOD I2MOD I3MOD MMOD WMOD) are the section's property modifiers. extras: the form's other fields, by the program's table field names (Color, Notes; concrete NotSizeType NotAutoFact NotUserSize RigidZone; steel FilletRad, tube CornerRad; MirrorAbt2 MirrorAbt3); given, they replace the ones it has. 'was': its name now; members keep it under a new name. An SD Section takes sd_lines: its Section Designer shapes, one string per line as the .e2k has it after SDSECTION and the name (header TYPE/DESIGNTYPE/DESIGNCHECK/NUMSHAPES/ANGLE, then SHAPE i ... lines); an empty list takes them away.",
            """{"type":"object","required":["name","shape"],"properties":{"name":{"type":"string"},"was":{"type":"string"},"shape":{"type":"string"},"material":{"type":"string"},"dims":""" + Numbers + ""","modifiers":""" + Numbers + ""","extras":{"type":"object","additionalProperties":{"type":"string"}},"rows":{"type":"array","items":{"type":"object","additionalProperties":{"type":"string"}}},"sd_lines":{"type":"array","items":{"type":"string"}}}}""",
            Ask.Changes, (a, e) =>
            {
                var link = Offline(e);
                if (ToolPrograms.SafeShapeRefusal(link.Model, Was(a) ?? a.Need("name"), a.Need("shape")) is { } noShape) throw new ToolInputException(noShape);
                var dims = Values(a, "dims", true); var mods = Values(a, "modifiers", true);
                Core(() => { PropertyDefs.CheckModifiers(PropertyDefs.FrameModifiers, mods); return 0; });
                CheckExtras(a, [.. PropertyDefs.FrameExtraFields(a.Need("shape")), .. a.Need("shape") == "Auto Select" ? new[] { "Color" } : []], "A " + a.Need("shape") + " section");
                var shape = a.Need("shape");
                var fields = a.TryGetProperty("extras", out var ex0) && ex0.ValueKind == JsonValueKind.Object
                    ? ex0.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() ?? "" : p.Value.ToString()) : new Dictionary<string, string>();
                if (link.Model.Target == ProgramOptions.Sap2000 && (fields.GetValueOrDefault("FilletRad") ?? fields.GetValueOrDefault("CornerRad")) is { } round && E2kText.TryNumber(round, out var radius))
                {
                    var had = link.Model.FrameSections.Find(x => x.Name == (Was(a) ?? a.Need("name")));
                    if (CsiProMax.ProgramFiles.SdbSave.FilletProblem(shape, k => dims.TryGetValue(k, out var v) ? v : had?.Shape == shape ? had.Number(k) ?? 0 : 0, radius) is { } big) throw new ToolInputException(big);
                }
                if (FrameTableShapes.Is(shape))
                {
                    var rows = a.TryGetProperty("rows", out var rs) && rs.ValueKind == JsonValueKind.Array
                        ? rs.EnumerateArray().Where(r => r.ValueKind == JsonValueKind.Object).Select(r => (IReadOnlyDictionary<string, string>)r.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() ?? "" : p.Value.ToString())).ToList() : null;
                    var also = new List<string>();
                    var t = Core(() => link.Edit(m =>
                    {
                        // SAP2000's lists take their sections in a form and table of their own.
                        var unlisted = shape == "Auto Select" && rows is not { Count: > 0 } && !fields.ContainsKey("IncludedSec") && m.Target != ProgramOptions.Sap2000;
                        if (unlisted && AlongWith.NoAutoSelect(m) is { } why) throw new ArgumentException(why);
                        var sec = FrameTableShapes.Set(m, a.Need("name"), Was(a), shape, a.Text("material"), fields, rows);
                        if (unlisted) also = AlongWith.AutoSelectSizes(m, sec);
                        if (mods.Count > 0) PropertyDefs.SetModifiers(sec.Lines, PropertyDefs.FrameModifiers, mods);
                        // A Section Designer section's shapes, as its SDSECTION lines (each without SDSECTION and the name).
                        if (shape == "SD Section" && a.TryGetProperty("sd_lines", out var sd) && sd.ValueKind == JsonValueKind.Array)
                        {
                            var lines = sd.EnumerateArray().Select(x => (IReadOnlyList<string>)E2kText.Tokenize(x.GetString() ?? "")).ToList();
                            SectionDesigner.Set(m, sec.Name, lines, Was(a));
                            if (lines.Count > 0) sec.Tables?.Remove(FrameTableShapes.SdSourceTable);
                        }
                        return sec;
                    }));
                    return Also(new JsonObject { ["section"] = t.Name, ["shape"] = t.Shape }, also);
                }
                var library = new List<string>();
                var s = Core(() => link.Edit(m =>
                {
                    // A size of the program's library (W14X455) the section does not have yet.
                    var size = dims.Count == 0 && m.FrameSections.Find(x => x.Name == (Was(a) ?? a.Need("name")))?.Shape != shape ? AlongWith.LibraryShape(m, shape) : null;
                    if (size is { } own) library = [own.Said];
                    var sec = PropertyDefs.SetShape(m, a.Need("name"), Was(a), size is null ? shape : "Steel I/Wide Flange", a.Need("material"), size?.Dims ?? dims);
                    if (mods.Count > 0) PropertyDefs.SetModifiers(sec.Lines, PropertyDefs.FrameModifiers, mods);
                    if (a.TryGetProperty("extras", out var x) && x.ValueKind == JsonValueKind.Object)
                        PropertyDefs.SetFrameExtras(sec, x.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() ?? "" : p.Value.ToString()));
                    if (size is { Fillet: > 0 } rounded) PropertyDefs.SetFrameExtras(sec, new Dictionary<string, string>(PropertyDefs.FrameExtras(sec)) { ["FilletRad"] = E2kText.Number(rounded.Fillet) });
                    return sec;
                }));
                return Also(new JsonObject { ["section"] = s.Name, ["shape"] = s.Shape, ["area"] = s.Area }, library);
            }, a => $"Define the frame section {a.Text("name")}"),
        new("define_shell_type",
            "Adds or changes a slab or wall section with its type (Define > Section Properties > Slab or Wall Sections): kind slab or wall; slab_type Slab, Drop, Stiff, Ribbed, Waffle, Mat, Footing; modeling ShellThin, ShellThick, Membrane, Layered (a wall also Composite where the model's program has it, with composite: concrete, steel, length (Wall / Pier; left out for Beam / Spandrel), total_thick, plate_thick (web), flange_thick, tie_diameter, tie_spacing, in_plane and out_of_plane cracked modifiers, spandrel); one_way load distribution; a Ribbed slab also takes overall_depth, rib_width_top, rib_width_bottom, rib_spacing and rib_direction (local axis 1 or 2 the ribs run along); a Waffle slab takes the same with rib_spacing for the ribs parallel to the 1 axis and rib_spacing_2 for those parallel to the 2 axis; a Layered section may leave material empty (its layers carry the materials); modifiers F11MOD F22MOD F12MOD M11MOD M22MOD M12MOD V13MOD V23MOD MMOD WMOD (e.g. cracked slabs M11MOD 0.25). extras: the form's other fields (NotSizeType NotAutoFact NotUserSize Color Notes; a wall's RigidZone; MatAngle and BendThick for SAP2000); given, they replace the ones it has.",
            """{"type":"object","required":["name","kind","thickness"],"properties":{"name":{"type":"string"},"was":{"type":"string"},"kind":{"type":"string","enum":["slab","wall"]},"slab_type":{"type":"string"},"modeling":{"type":"string"},"thickness":{"type":"number"},"material":{"type":"string"},"one_way":{"type":"boolean"},"overall_depth":{"type":"number"},"rib_width_top":{"type":"number"},"rib_width_bottom":{"type":"number"},"rib_spacing":{"type":"number"},"rib_spacing_2":{"type":"number"},"rib_direction":{"type":"integer"},"composite":{"type":"object","properties":{"concrete":{"type":"string"},"steel":{"type":"string"},"length":{"type":"number"},"total_thick":{"type":"number"},"plate_thick":{"type":"number"},"flange_thick":{"type":"number"},"tie_diameter":{"type":"number"},"tie_spacing":{"type":"number"},"in_plane":{"type":"number"},"out_of_plane":{"type":"number"},"spandrel":{"type":"boolean"}}},"modifiers":""" + Numbers + ""","extras":{"type":"object","additionalProperties":{"type":"string"}}}}""",
            Ask.Changes, (a, e) =>
            {
                var link = Offline(e);
                var mods = Values(a, "modifiers", true);
                Core(() => { PropertyDefs.CheckModifiers(PropertyDefs.ShellModifiers, mods); return 0; });
                var wall = a.Need("kind").Equals("wall", StringComparison.OrdinalIgnoreCase);
                CheckExtras(a, PropertyDefs.ShellExtraFields(wall), wall ? "A wall section" : "A slab section");
                var also = new List<string>();
                var s = Core(() => link.Edit(m =>
                {
                    var sec = PropertyDefs.SetShellType(m, a.Need("name"), Was(a), wall, a.Text("slab_type", "Slab"), a.Text("modeling", wall ? "ShellThin" : "ShellThin"), a.Number("thickness"), a.Text("material", ""), a.Flag("one_way"),
                        a.TryGetProperty("overall_depth", out _) ? new PropertyDefs.Ribs(a.Number("overall_depth"), a.Number("rib_width_top"), a.Number("rib_width_bottom", a.Number("rib_width_top")), a.Number("rib_spacing"), a.Whole("rib_direction", 1),
                            a.TryGetProperty("rib_spacing_2", out _) ? a.Number("rib_spacing_2") : null) : null,
                        a.TryGetProperty("composite", out var cw) && cw.ValueKind == JsonValueKind.Object ? CompositeOf(cw) : null);
                    if (mods.Count > 0) PropertyDefs.SetModifiers(sec.Lines, PropertyDefs.ShellModifiers, mods);
                    if (a.TryGetProperty("extras", out var x) && x.ValueKind == JsonValueKind.Object)
                        PropertyDefs.SetShellExtras(sec, x.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() ?? "" : p.Value.ToString()));
                    also = AlongWith.OneLayer(m, sec, a.Number("thickness"), a.Text("material", ""));
                    return sec;
                }));
                return Also(new JsonObject { ["section"] = s.Name, ["wall"] = s.IsWall, ["thickness"] = s.Thickness }, also);
            }, a => $"Define the section {a.Text("name")}"),
        new("define_deck",
            "Adds or changes a deck section (Define > Section Properties > Deck Sections, the Deck Property Data form): deck_type Filled, Unfilled or Solid Slab; slab_material (concrete) and deck_material (steel); slab_depth (tc, above the ribs), rib_depth (hr), rib_width_top (wrt), rib_width_bottom (wrb), rib_spacing (sr), shear_thickness and unit_weight of the deck; stud_diameter, stud_height and stud_fu of the shear studs; modifiers as a slab's; extras Color and Notes.",
            """{"type":"object","required":["name","deck_type"],"properties":{"name":{"type":"string"},"was":{"type":"string"},"deck_type":{"type":"string","enum":["Filled","Unfilled","Solid Slab"]},"slab_material":{"type":"string"},"deck_material":{"type":"string"},"slab_depth":{"type":"number"},"rib_depth":{"type":"number"},"rib_width_top":{"type":"number"},"rib_width_bottom":{"type":"number"},"rib_spacing":{"type":"number"},"shear_thickness":{"type":"number"},"unit_weight":{"type":"number"},"stud_diameter":{"type":"number"},"stud_height":{"type":"number"},"stud_fu":{"type":"number"},"modifiers":""" + Numbers + ""","extras":{"type":"object","additionalProperties":{"type":"string"}}}}""",
            Ask.Changes, (a, e) =>
            {
                var link = Offline(e);
                var mods = Values(a, "modifiers", true);
                Core(() => { PropertyDefs.CheckModifiers(PropertyDefs.ShellModifiers, mods); return 0; });
                CheckExtras(a, PropertyDefs.DeckExtraFields, "A deck section");
                var d = new PropertyDefs.Deck(a.Need("deck_type"), a.Text("slab_material"), a.Text("deck_material"), a.Number("slab_depth", 0), a.Number("rib_depth", 0), a.Number("rib_width_top", 0), a.Number("rib_width_bottom", 0),
                    a.Number("rib_spacing", 0), a.Number("shear_thickness", 0), a.Number("unit_weight", 0), a.Number("stud_diameter", 0), a.Number("stud_height", 0), a.Number("stud_fu", 0));
                var s = Core(() => link.Edit(m =>
                {
                    var sec = PropertyDefs.SetDeck(m, a.Need("name"), Was(a), d);
                    if (mods.Count > 0) PropertyDefs.SetModifiers(sec.Lines, PropertyDefs.ShellModifiers, mods);
                    if (a.TryGetProperty("extras", out var x) && x.ValueKind == JsonValueKind.Object)
                        PropertyDefs.SetShellExtras(sec, x.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() ?? "" : p.Value.ToString()));
                    return sec;
                }));
                return new JsonObject { ["section"] = s.Name, ["deck"] = true, ["slab_depth"] = s.Number("DECKSLABDEPTH") };
            }, a => $"Define the deck {a.Text("name")}"),
        new("define_spring",
            "Adds or changes a spring property (Define > Spring Properties): kind point (UX UY UZ RX RY RZ, force per length or moment per radian), line (U1 U2 U3 R1, per length of member) or area (U1 U2 U3, per area, e.g. a soil subgrade modulus). delete: take it away (refused while assigned).",
            """{"type":"object","required":["kind","name"],"properties":{"kind":{"type":"string","enum":["point","line","area"]},"name":{"type":"string"},"was":{"type":"string","description":"Its present name, when it is renamed: what it is assigned to follows."},"values":""" + Numbers + ""","delete":{"type":"boolean"},"extras":{"type":"object","additionalProperties":{"type":"string"},"description":"The form's other fields: point NonlinOpt (None, Compression Only, Tension Only), line NonlinOpt2 and NonlinOpt3, area NonlinOpt3; Color, Notes."}}}""",
            Ask.Changes, (a, e) =>
            {
                var link = Offline(e);
                // SAP2000 26.3 has no named spring properties: its table list (sap26-editable-fields) has joint, frame, area
                // and solid spring assignments only, so a property would reach no SAP2000 file (button test, 2026-12-05).
                if (link.Model.Target == "sap2000")
                    throw new ToolInputException("SAP2000 has no Spring Properties form; springs are given on the objects themselves (Assign > Joint > Springs, Frame > Line Springs, Area > Area Springs).");
                var kind = a.Need("kind").ToLowerInvariant(); var name = a.Need("name");
                var table = StructureExtras.SpringTable(kind);
                if (a.Flag("delete")) { Core(() => link.Edit(m => { PropertyDefs.DeleteSpring(m, kind, name); StructureExtras.Remove(m, table, name); if (kind == "line") SafeKept.LineSpringNow(m, name, name); return 0; })); return new JsonObject { ["deleted"] = name }; }
                var values = Values(a, "values", false);
                CheckExtras(a, StructureExtras.Fields[table].ToArray(), (kind == "area" ? "An " : "A ") + kind + " spring");
                var elsewhere = a.TryGetProperty("extras", out var ex) && ex.ValueKind == JsonValueKind.Object
                    && ((ex.TryGetProperty("Stiffness Option", out var so) && so.ValueKind == JsonValueKind.String && !so.GetString()!.Equals("User", StringComparison.OrdinalIgnoreCase))
                        || (ex.TryGetProperty("Nonlinearity Specification", out var ns) && ns.ValueKind == JsonValueKind.String && ns.GetString()!.StartsWith("From Link", StringComparison.OrdinalIgnoreCase)));
                Core(() => link.Edit(m => { if (Was(a) is { } was) PropertyDefs.RenameSpring(m, kind, was, name); PropertyDefs.SetSpring(m, kind, name, values, elsewhere); SetRowExtras(m, a, table, name); return 0; }));
                return new JsonObject { ["spring"] = name, ["kind"] = kind };
            }, a => a.Flag("delete") ? $"Delete the spring {a.Text("name")}" : $"Define the spring {a.Text("name")}"),
        new("define_link",
            "Adds, changes or deletes a link property (Define > Section Properties > Link/Support Properties): type LINEAR, DAMPER, GAP, HOOK, PLASTIC (WEN), RUBBER ISOLATOR, FRICTION ISOLATOR, MULTILINEAR ELASTIC or MULTILINEAR PLASTIC, and per direction (U1 U2 U3 R1 R2 R3) its effective stiffness and damping, which the linear analysis uses. A nonlinear type's own curve goes in by Edit > Model Text.",
            """{"type":"object","required":["name"],"properties":{"name":{"type":"string"},"type":{"type":"string"},"dofs":{"type":"object","additionalProperties":{"type":"object","properties":{"stiffness":{"type":"number"},"damping":{"type":"number"}}}},"delete":{"type":"boolean"},"extras":{"type":"object","additionalProperties":{"type":"string"},"description":"Mass, Weight, RotInert1, RotInert2, RotInert3 (Total Mass and Weight), DefLength, DefArea (Factors For Line and Area Springs), Notes."}}}""",
            Ask.Changes, (a, e) =>
            {
                var link = Offline(e);
                var name = a.Need("name");
                if (a.Flag("delete")) { Core(() => link.Edit(m => { PropertyDefs.DeleteLink(m, name); StructureExtras.RemoveLink(m, name); return 0; })); return new JsonObject { ["deleted"] = name }; }
                if (PropertyDefs.UnreadLink(link.Model, name) is { } unread) throw new ToolInputException(unread);
                CheckExtras(a, StructureExtras.LinkFields, "A link property");
                var dofs = new Dictionary<string, (double, double)>();
                if (a.TryGetProperty("dofs", out var d) && d.ValueKind == JsonValueKind.Object)
                    foreach (var x in d.EnumerateObject())
                        dofs[x.Name.ToUpperInvariant()] = (x.Value.Number("stiffness", 0), x.Value.Number("damping", 0));
                Core(() => link.Edit(m =>
                {
                    PropertyDefs.SetLink(m, name, a.Text("type", "LINEAR"), dofs);
                    DefineTables.SapLinkFollows(m, name, a.Text("type", "LINEAR"), dofs);
                    // The link's own fields (mass, weight, inertias, spring factors, notes) go with it to its type's table; a row of
                    // the Link/Support Property Data form also holds its direction's fields, which this tool's directions replace.
                    var kept = (StructureExtras.Fields.Keys.Where(StructureExtras.IsLinkTable).Select(t => StructureExtras.Get(m, t, name)).FirstOrDefault(r => r.Count > 0) ?? new Dictionary<string, string>())
                        .Where(kv => StructureExtras.LinkFields.Contains(kv.Key, StringComparer.OrdinalIgnoreCase)).ToDictionary(kv => kv.Key, kv => kv.Value);
                    StructureExtras.RemoveLink(m, name);
                    var table = StructureExtras.LinkTable(a.Text("type", "LINEAR"));
                    if (kept.Count > 0) StructureExtras.Set(m, table, name, kept);
                    SetRowExtras(m, a, table, name);
                    return 0;
                }));
                return new JsonObject { ["link"] = name, ["directions"] = dofs.Count };
            }, a => a.Flag("delete") ? $"Delete the link {a.Text("name")}" : $"Define the link {a.Text("name")}"),
        new("assign_frame_data",
            "Assigns to frames (label@story) what Assign > Frame offers: release_i and release_j (any of P V2 V3 T M2 M3; [] takes them off), partial_fixity (Frame Partial Fixity Springs on released ends, e.g. {\"M3I\": 5000, \"M3J\": 5000}, stiffness in the model's units; 0 takes one off), angle (local axis 2 rotation, degrees), cardinal (insertion point 1 to 11: 10 centroid, 8 top center), offset_i, offset_j and rigid_zone (end length offsets, rigid zone factor 0 to 1), modifiers (AMOD A2MOD A3MOD JMOD I2MOD I3MOD MMOD WMOD), spring (a line spring property; \"\" takes it off) hinges (Assign > Frame > Hinges: auto hinges from the code's tables, each {at: relative distance 0 to 1, dof: M3 M2 P V2 V3 T P-M2-M3 P-M3 M3-V2}; [] takes them off; for a pushover), hinge_lines (the frame's hinges in the program's own .e2k words after HINGEASSIGN label story, e.g. [\"HINGEDISTRTYPE \\\"User Defined\\\"\", \"AUTOHINGETYPE \\\"ASCE41-17\\\"  TABLEITEM \\\"Steel Beams\\\"  DOF \\\"M3\\\"  LOCATIONTYPE \\\"RelDist\\\"  RDISTANCE 0.05\"]; [] takes them off) and reverse (Assign > Frame > Reverse Connectivity: global keeps the assigns in the same global orientation, local in the same local orientation)." +
            " tables: rows of the program's own assignment tables the other fields do not cover, by full table name, e.g. {\"Frame Assignments - Output Stations\": [{\"StationOpt\": \"Min Stations\", \"MinStations\": \"5\"}]} (property_definitions lists them under assign_tables; [] takes a table off). unique_name: a new unique name for one object, as typed over in its Information form. Only what is given changes.",
            """{"type":"object","required":["objects"],"properties":{"objects":{"type":"array","items":{"type":"string"}},"release_i":{"type":"array","items":{"type":"string"}},"release_j":{"type":"array","items":{"type":"string"}},"partial_fixity":{"type":"object","additionalProperties":{"type":"number"}},"angle":{"type":"number"},"cardinal":{"type":"integer"},"offset_i":{"type":"number"},"offset_j":{"type":"number"},"rigid_zone":{"type":"number"},"modifiers":""" + Numbers + ""","spring":{"type":"string"},"hinges":{"type":"array","items":{"type":"object","required":["at","dof"],"properties":{"at":{"type":"number"},"dof":{"type":"string"}}}},"hinge_lines":{"type":"array","items":{"type":"string"}},"tables":{"type":"object"},"unique_name":{"type":"string"},"reverse":{"type":"string","enum":["global","local"]}}}""",
            Ask.Changes, AssignFrames, a => "Assign frame data"),
        new("assign_shell_data",
            "Assigns to slabs and walls (label@story) what Assign > Shell offers: modifiers (F11MOD F22MOD F12MOD M11MOD M22MOD M12MOD V13MOD V23MOD MMOD WMOD) and spring (an area spring property, e.g. soil under a mat; \"\" takes it off); opening (Assign > Shell > Opening: true makes the area an opening, false a slab or wall again); tables: rows of the program's own assignment tables the other fields do not cover, by full table name, e.g. {\"Area Assignments - Additional Mass\": [{\"AddedMass\": \"0.1\"}]} (property_definitions lists them under assign_tables; [] takes a table off). unique_name: a new unique name for one object, as typed over in its Information form.",
            """{"type":"object","required":["objects"],"properties":{"objects":{"type":"array","items":{"type":"string"}},"modifiers":""" + Numbers + ""","spring":{"type":"string"},"opening":{"type":"boolean"},"tables":{"type":"object"},"unique_name":{"type":"string"}}}""",
            Ask.Changes, AssignShells, a => "Assign shell data"),
        new("reverse_objects",
            "SAP2000's Assign > Area > Reverse Local 3 and Assign > Cable/Link > Reverse Connectivity: reverses the corner order of areas (label@story; kind area, the default), so the local 3 axis points the other way, or the I and J ends of cables and links (kind cable or link, objects by SAP2000 name). keep: \"global\" (default) keeps the assignments in the same global orientation (an area load along local 3 changes sign), \"local\" keeps them in the same local orientation.",
            """{"type":"object","required":["objects"],"properties":{"kind":{"type":"string","enum":["area","cable","link"]},"objects":{"type":"array","items":{"type":"string"}},"keep":{"type":"string","enum":["global","local"]}}}""",
            Ask.Changes, ReverseObjects, a => "Reverse local 3"),
        new("assign_sap_object_data",
            "SAP2000's Assign > Cable, Tendon, Solid and Link/Support items on those objects of a model opened from a .s2k (kind cable, tendon, solid or link; objects by SAP2000 name): tables, rows of SAP2000's own assignment tables by full table name, e.g. {\"Cable Section Assignments\": [{\"CableSect\": \"CAB1\"}]} (sap_object_data lists the tables and each object's rows; [] takes a table off).",
            """{"type":"object","required":["kind","objects","tables"],"properties":{"kind":{"type":"string","enum":["cable","tendon","solid","link"]},"objects":{"type":"array","items":{"type":"string"}},"tables":{"type":"object"}}}""",
            Ask.Changes, AssignSapObjects, a => $"Assign {a.Text("kind", "object")} data"),
        new("sap_object_data",
            "SAP2000's cables, tendons, solids and links (opened from a .s2k or drawn with draw_sap_object): each with its joints and where they are, the properties each kind can be drawn with, SAP2000's assignment tables of each kind with their fields, and with objects (and kind) each object's rows.",
            """{"type":"object","properties":{"kind":{"type":"string","enum":["cable","tendon","solid","link"]},"objects":{"type":"array","items":{"type":"string"}}}}""",
            Ask.Never, (a, e) => SapObjectData(Offline(e).Model, a)),
        new("draw_sap_object",
            DrawSapObjectText,
            DrawSapObjectSchema,
            Ask.Changes, DrawSapObject, DrawSapObjectSays),
        new("set_cable_tendon_shape", CableTendonShapeText, CableTendonShapeSchema, Ask.Changes, CableTendonShape, CableTendonShapeSays),
        new("extrude_areas_to_solids",
            "SAP2000's Edit > Extrude > Extrude Areas to Solids: each four-sided area (label@story) becomes 'number' solids with 'property' (a solid property; default the first). " +
            "mode linear (the Linear tab, User Defined): each solid's top is its bottom moved by dx, dy, dz. mode normal (the Linear tab, Normal to Area Surface): plus_number solids of plus_thickness along the area's local +3 axis and minus_number of minus_thickness along -3 (defaults 0.125 and 1 each). mode radial (the Radial tab): each step turns 'angle' degrees about a line parallel to 'axis' (X, Y or Z) through (cx, cy, cz), rising total_rise along it over all the steps. mode path (the Advanced tab): one solid per step of 'path' [[x, y, z], ...], each point after the first being where the area moves to, less the first; a point can also be [x, y, z, twist about 1, skew about 2, skew about 3 (degrees), scale 2, scale 3], about the middle of the areas given. " +
            "delete_source (Delete Source) takes the areas off after. The solids go into the .s2k as SAP2000's.",
            """{"type":"object","required":["areas"],"properties":{"areas":{"type":"array","items":{"type":"string"}},"mode":{"type":"string","enum":["linear","normal","radial","path"]},"path":{"type":"array","items":{"type":"array","items":{"type":"number"}}},"plus_thickness":{"type":"number"},"plus_number":{"type":"integer"},"minus_thickness":{"type":"number"},"minus_number":{"type":"integer"},"dx":{"type":"number"},"dy":{"type":"number"},"dz":{"type":"number"},"number":{"type":"integer"},"axis":{"type":"string","enum":["X","Y","Z"]},"cx":{"type":"number"},"cy":{"type":"number"},"cz":{"type":"number"},"angle":{"type":"number"},"total_rise":{"type":"number"},"property":{"type":"string"},"delete_source":{"type":"boolean"}}}""",
            Ask.Changes, ExtrudeAreasToSolids, a => $"Extrude {a.Texts("areas").Count} areas to solids"),
        new("convert_areas_to_solids",
            "SAP2000's Edit > Extrude > Convert Areas To Solids: each four-sided area (label@story) becomes two solids through its section's thickness, split at its mid-surface, with 'property' (a solid property; default the first, as SAP2000 asks none) and edges constrained; the area goes.",
            """{"type":"object","required":["areas"],"properties":{"areas":{"type":"array","items":{"type":"string"}},"property":{"type":"string"}}}""",
            Ask.Changes, ConvertAreasToSolids, a => $"Convert {a.Texts("areas").Count} areas to solids"),
        new("add_solids_between_areas",
            "SAP2000's Edit > Extrude > Add Solids between Areas (Area to Area Extrusion): solids filling the space between two four-sided areas (label@story), n1 by n2 along the first area's edges 1-2 and 1-4 and n3 across to the second (defaults 2, 2, 2), with 'property' (a solid property; default the first). The areas stay. best_shape (Make Best Shape) pairs the corners so that the solids are twisted the least; block (Regular Shape (Block): X, Y or Z, the way its faces look) fills the upright block whose two faces the areas are; for areas that are not, SAP2000 makes nothing and so does this.",
            """{"type":"object","required":["areas"],"properties":{"areas":{"type":"array","items":{"type":"string"}},"n1":{"type":"integer"},"n2":{"type":"integer"},"n3":{"type":"integer"},"property":{"type":"string"},"best_shape":{"type":"boolean"},"block":{"type":"string","enum":["X","Y","Z"]}}}""",
            Ask.Changes, AddSolidsBetweenAreas, a => "Add solids between two areas"),
        new("add_areas_between_lines",
            "SAP2000's Edit > Extrude > Add Areas between Lines (Line To Line Extrusion): the frames (label@story) sorted along 'sort' (X, Y or Z; default Y), and an area between each and the next, on the first one's I and J ends and the next one's J and I ends, with 'section' (default the first slab section). The frames stay.",
            """{"type":"object","required":["frames"],"properties":{"frames":{"type":"array","items":{"type":"string"}},"section":{"type":"string"},"sort":{"type":"string","enum":["X","Y","Z"]}}}""",
            Ask.Changes, AddAreasBetweenLines, a => $"Add areas between {a.Texts("frames").Count} lines"),
        new("general_reference_line",
            "SAP2000's Draw > Draw/Edit General Reference Line: a named reference line through plan points [[x, y], ...] (two or more), with coord_sys (GLOBAL), max_segment_length (Maximum Segment Length; default 3 m), max_angle (Maximum Subtended Angle; 5), color (Magenta) and visible. curves gives each plan point its curve ({CurveType: None, Circular Curve (Radius), Highway Curve (Radius, CurveLength), Parabolic Curve (AngleSym, SlopeRate), Bezier Curve (NumContPts, NumDiscPts), BSpline Curve (NumContPts, NumDiscPts, CurveOrder), Bezier Child (BezierPar) or BSpline Child (BSplinePar)}), one per point; elevation the points along it ({S, Z, and a curve the same way}; without it the line is at Z 0). The same name again replaces it; delete takes it off. With no name, lists the lines. Kept in SAP2000's General Reference Line tables, so it goes into the .s2k and comes back.",
            """{"type":"object","properties":{"name":{"type":"string"},"points":{"type":"array","items":{"type":"array","items":{"type":"number"}}},"coord_sys":{"type":"string"},"max_segment_length":{"type":"number"},"max_angle":{"type":"number"},"color":{"type":"string"},"visible":{"type":"boolean"},"curves":{"type":"array","items":{"type":"object","additionalProperties":{"type":["string","number"]}}},"elevation":{"type":"array","items":{"type":"object","additionalProperties":{"type":["string","number"]}}},"rename_to":{"type":"string","description":"Another name for the line; everything else of it stays."},"delete":{"type":"boolean"}}}""",
            Ask.Changes, GeneralReferenceLine, a => a.Flag("delete") ? $"Delete reference line {a.Text("name")}" : $"Draw reference line {a.Text("name")}"),
        new("draw_sap_foundation",
            "SAP2000's Draw > Draw Isolated Foundation (kind isolated: a footing at each point [x, y, z], turned 'rotation' degrees about Z) and Draw > Draw Strip Foundation (kind strip: one footing through the column points in order, on one straight line). " +
            "The footing is the property's values: material (default 4000Psi), lx and ly (isolated: total length and width, default 4 m and 4 m), ly, l1 and l2 (strip: total width, left and right cantilevers, default 4.5, 2.5 and 2.5 m), thickness (1 m), mesh_size (Max Mesh Size, 1 m) and ks (the first soil layer's Ks, 18000 kN/m3), in the model's units. " +
            "Or name a 'property' of Define > Foundation Properties. It becomes the objects SAP2000 generates: shells T<thickness> half the thickness below the point, compression-only area springs, spider frames FOUND_RECT-n and an FFIX-1 link from the point down; they go into the .s2k as SAP2000's.",
            """{"type":"object","required":["kind","points"],"properties":{"kind":{"type":"string","enum":["isolated","strip"]},"property":{"type":"string","description":"A foundation property (sap_foundation_properties) whose values are used; values given here win."},"points":{"type":"array","items":{"type":"array","items":{"type":"number"}}},"material":{"type":"string"},"lx":{"type":"number"},"ly":{"type":"number"},"l1":{"type":"number"},"l2":{"type":"number"},"thickness":{"type":"number"},"mesh_size":{"type":"number"},"ks":{"type":"number"},"rotation":{"type":"number"}}}""",
            Ask.Changes, DrawSapFoundation, a => a.Text("kind") == "strip" ? "Draw a strip foundation" : $"Draw {a.Items("points").Count()} isolated footings"),
        new("sap_foundation_properties",
            "SAP2000's Define > Foundation Properties: lists the foundation properties; 'set' adds or changes one ({name, type, material, soil_cover, layers: [[thickness, Ks, shear factor], ...]} and, by type, Isolated Footing: lx, ly, t, mesh_size; Combined Footing: ly, l1, l2, t, mesh_size; Pile Group: t, ox, oy, mesh_size, pile_material, nx, ny, d, h, sx, sy, ax, ay (degrees), end_spring; Pile Pier: d, h, end_spring; Pile Shaft: d, hollow ('True'/'False'), wall_t, h, db, hb, end_spring; in m and kN; end_spring is six words for Ux;Uy;Uz;Rx;Ry;Rz, each Fixed, Free or a stiffness; 'was' renames), 'delete' takes one off by name. SAP2000's .s2k holds no rows of them, so the Engine keeps them with its model.",
            """{"type":"object","properties":{"set":{"type":"object"},"was":{"type":"string"},"delete":{"type":"string"},"assembly":{"type":"object","description":"Define > Foundation Assemblies: {name, action: rename (to), update (its objects made again from its property, with rotation in degrees), unlink (the objects stay), delete (with its objects)}"}}}""",
            Ask.Changes, SapFoundationProperties, a => a.TryGetProperty("delete", out _) ? $"Delete foundation property {a.Text("delete")}" : a.TryGetProperty("set", out _) ? "Set a foundation property" : "List the foundation properties"),
        new("extrude_along_path",
            "SAP2000's Edit > Extrude, Advanced tab (Define Extrusion Path): what points (each [x, y, z]) to frames, or lines (each [x1, y1, z1, x2, y2, z2]) to areas, along 'path' [[x, y, z], ...]: each path point after the first is where the object moves to, less the first, and each step makes one frame or area with 'section' (a frame section for points, an area section for lines). A path point can be [x, y, z, twist about 1, skew about 2, skew about 3 (degrees), scale 2, scale 3], about the middle of what is given.",
            """{"type":"object","required":["what","path","section"],"properties":{"what":{"type":"string","enum":["points","lines"]},"points":{"type":"array","items":{"type":"array","items":{"type":"number"}}},"lines":{"type":"array","items":{"type":"array","items":{"type":"number"}}},"path":{"type":"array","items":{"type":"array","items":{"type":"number"}}},"section":{"type":"string"}}}""",
            Ask.Changes, ExtrudeAlongPath, a => $"Extrude {a.Text("what")} along a path"),
        new("switch_solid_faces",
            "SAP2000's Assign > Solid > Switch Faces (Modify Solid Faces): two faces (1 to 6) of the solids switched as SAP2000 26.3 does it (its corner order for each pair, P24); move (default true) keeps the surface springs' face numbers, false leaves them on the same corners under the face number those corners now make.",
            """{"type":"object","required":["objects","face","with"],"properties":{"objects":{"type":"array","items":{"type":"string"}},"face":{"type":"integer"},"with":{"type":"integer"},"move":{"type":"boolean"}}}""",
            Ask.Changes, SwitchSolidFaces, a => "Switch solid faces"),
        new("merge_duplicates",
            "SAP2000's Edit > Merge Duplicates: of frames or areas on the same points the first of each group stays and the others are deleted. 'merge' lists what is added to the one that stays: point (frame point loads), distributed (frame distributed loads), mass (added mass); its other assignments stay its own.",
            """{"type":"object","properties":{"frames":{"type":"array","items":{"type":"array","items":{"type":"string"}},"description":"groups of label@story, the one that stays first"},"areas":{"type":"array","items":{"type":"array","items":{"type":"string"}}},"merge":{"type":"array","items":{"type":"string","enum":["point","distributed","mass"]}}}}""",
            Ask.Always, MergeDuplicates, a => "Merge duplicate objects"),
        new("divide_solids",
            "SAP2000's Edit > Edit Solids > Divide Solids: each solid cut into pieces along its own edges, 'between_2_and_4', 'between_1_and_3' and 'between_5_and_6' of them between those faces (2 each when left out). Every piece keeps the solid's property, assignments, loads and groups; a spring or pressure on a face stays on the pieces at that face.",
            """{"type":"object","required":["objects"],"properties":{"objects":{"type":"array","items":{"type":"string"}},"between_2_and_4":{"type":"integer"},"between_1_and_3":{"type":"integer"},"between_5_and_6":{"type":"integer"}}}""",
            Ask.Changes, DivideSolids, a => $"Divide {a.Texts("objects").Count} solids"),
        new("assign_joint_data",
            "Assigns to joints (point@story) what Assign > Joint offers: restraint (any of UX UY UZ RX RY RZ; [] frees the joint) and spring (a point spring property; \"\" takes it off); tables: rows of the program's own assignment tables the other fields do not cover, by full table name, e.g. {\"Joint Assignments - Additional Mass\": [{\"MassXY\": \"2\"}]} (property_definitions lists them under assign_tables; [] takes a table off). unique_name: a new unique name for one object, as typed over in its Information form. special true keeps a joint nothing stands on (the Information form's Special Joint).",
            """{"type":"object","required":["objects"],"properties":{"objects":{"type":"array","items":{"type":"string"}},"restraint":{"type":"array","items":{"type":"string"}},"spring":{"type":"string"},"tables":{"type":"object"},"unique_name":{"type":"string"},"special":{"type":"boolean"}}}""",
            Ask.Changes, AssignJoints, a => "Assign joint data"),
        new("property_definitions",
            "What the property forms show: material types and each material's values, every section shape with its dimensions, the frame and shell sections with their modifiers, slab and modeling types, the spring properties with where they are used; with objects (label@story), what is assigned to each. kind (frame, area or joint) says which of them is meant where the program numbers each kind on its own (SAP2000's frame 4, area 4 and joint 4).",
            """{"type":"object","properties":{"objects":{"type":"array","items":{"type":"string"}},"kind":{"type":"string","enum":["frame","area","joint"]},"brief":{"type":"boolean","description":"every object of the model with only its unique name, pier, spandrel, spring, restraint, groups and panel zone"}}}""",
            Ask.Never, (a, e) => Has(a, "brief") ? Brief(Offline(e).Model) : Definitions(Offline(e).Model, a.Texts("objects"), a.Text("kind"))),
        new("section_properties",
            "The section properties of a frame shape and its dimensions in the model's units (Frame Section Property Data > Show Section Properties): area, torsional constant, moments and product of inertia, shear areas, section and plastic moduli, radii of gyration.",
            """{"type":"object","required":["shape","dims"],"properties":{"shape":{"type":"string"},"dims":""" + Numbers + "}}",
            Ask.Never, (a, e) =>
            {
                // SAP2000's cold formed shapes go by its own size names (t3, t2, tw, t2b, Radius, LipDepth, LipAngle).
                if (CsiProMax.ProgramFiles.SdbSave.ColdFormedCodes.ContainsKey(a.Need("shape")))
                {
                    var sizes = new Dictionary<string, string>(Values(a, "dims", true).ToDictionary(x => x.Key, x => CsiProMax.E2k.E2kText.Number(x.Value)), StringComparer.OrdinalIgnoreCase);
                    var c = CsiProMax.ProgramFiles.SdbSave.ColdFormedFields(a.Need("shape"), sizes) ?? throw new ToolInputException("These dimensions do not make a section of that shape.");
                    return new JsonObject
                    {
                        ["A"] = c["Area"], ["J"] = c["J"], ["I33"] = c["I33"], ["I22"] = c["I22"], ["I23"] = c.GetValueOrDefault("47"), ["As2"] = c["As2"], ["As3"] = c["As3"],
                        ["S33Top"] = c["S33Top"], ["S33Bot"] = c["S33Bot"], ["S22Left"] = c["S22Left"], ["S22Right"] = c["S22Right"], ["Z33"] = c["Z33"], ["Z22"] = c["Z22"], ["R33"] = c["R33"], ["R22"] = c["R22"],
                    };
                }
                var p = CsiProMax.S2k.S2kWriter.PropsOf(a.Need("shape"), Values(a, "dims", true)) ?? throw new ToolInputException("These dimensions do not make a section of that shape.");
                var v = p;
                return new JsonObject
                {
                    ["A"] = v.A, ["J"] = v.J, ["I33"] = v.I33, ["I22"] = v.I22, ["I23"] = v.I23, ["As2"] = v.As2, ["As3"] = v.As3,
                    ["S33Top"] = v.S33Top > 0 ? v.S33Top : v.S33, ["S33Bot"] = v.S33Bot > 0 ? v.S33Bot : v.S33, ["S22Left"] = v.S22Left > 0 ? v.S22Left : v.S22, ["S22Right"] = v.S22Right > 0 ? v.S22Right : v.S22,
                    ["Z33"] = v.Z33, ["Z22"] = v.Z22, ["R33"] = Math.Sqrt(v.I33 / v.A), ["R22"] = Math.Sqrt(v.I22 / v.A),
                };
            }),
    ];

    /// <summary>A section taken from a section library (its shape is the size, as W14X500 of AISC14): the library it is from, which
    /// the file says once for the sections after it too, and its sizes where they are known; null for any other section.</summary>
    private static JsonObject? Library(StructuralModel m, FrameSection s)
    {
        if (m.Target == ProgramOptions.Sap2000 || s.Shape.Length == 0 || PropertyDefs.Shape(s.Shape) is not null || FrameTableShapes.Is(s.Shape)) return null;
        var source = s.Get("FILE") ?? m.FrameSections.TakeWhile(x => x != s).Select(x => x.Get("FILE")).LastOrDefault(f => f is not null) ?? "";
        var size = AlongWith.LibraryShape(m, s.Shape);
        return new JsonObject
        {
            ["source"] = source,
            ["dims"] = size is { } known ? new JsonObject(known.Dims.Select(d => KeyValuePair.Create(d.Key, (JsonNode?)JsonValue.Create(d.Value)))) : null, ["fillet"] = size?.Fillet,
        };
    }

    private static JsonNode WithLibrary(JsonObject? library, JsonObject section) { if (library is not null) section["library"] = library; return section; }

    private static Dictionary<string, string>? Texts(JsonElement a)
    {
        if (!a.TryGetProperty("texts", out var t) || t.ValueKind != JsonValueKind.Object) return null;
        return t.EnumerateObject().ToDictionary(x => x.Name.Trim().ToUpperInvariant(), x => x.Value.ValueKind == JsonValueKind.String ? x.Value.GetString()!.Trim() : x.Value.ToString(), StringComparer.Ordinal);
    }

    /// <summary>The 'tables' argument: rows of the program's own tables, by table name; every value as the tables hold it (text).</summary>
    private static Dictionary<string, List<Dictionary<string, string>>>? RowsOf(JsonElement a)
    {
        if (!a.TryGetProperty("tables", out var t) || t.ValueKind == JsonValueKind.Null) return null;
        if (t.ValueKind != JsonValueKind.Object) throw new ToolInputException("tables is {table name: [rows]}.");
        var o = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
        foreach (var table in t.EnumerateObject())
        {
            var rows = table.Value.ValueKind switch
            {
                JsonValueKind.Array => table.Value.EnumerateArray().ToList(),
                JsonValueKind.Object => [table.Value],
                _ => throw new ToolInputException($"The rows of '{table.Name}' are a list of {{field: value}}."),
            };
            o[table.Name.Trim()] = rows.Select(r => r.ValueKind != JsonValueKind.Object ? throw new ToolInputException($"A row of '{table.Name}' is {{field: value}}.")
                : r.EnumerateObject().ToDictionary(f => f.Name.Trim(), f => f.Value.ValueKind switch
                {
                    JsonValueKind.String => f.Value.GetString() ?? "",
                    JsonValueKind.True => "Yes", JsonValueKind.False => "No",
                    JsonValueKind.Null => "",
                    _ => f.Value.GetRawText(),
                }, StringComparer.Ordinal)).ToList();
        }
        return o;
    }

    private static string? Was(JsonElement a) => a.Text("was") is { Length: > 0 } w ? w : null;

    private static PropertyDefs.CompositeWall CompositeOf(JsonElement c) => new(c.Text("concrete", ""), c.Text("steel", ""), c.TryGetProperty("length", out var l) && l.ValueKind == JsonValueKind.Number ? l.GetDouble() : null,
        c.Number("total_thick"), c.Number("plate_thick"), c.Number("flange_thick"), c.Number("tie_diameter"), c.Number("tie_spacing"), c.Number("in_plane", 1), c.Number("out_of_plane", 1), c.Flag("spandrel"));

    private static Dictionary<string, double> Values(JsonElement a, string name, bool upper)
    {
        var o = new Dictionary<string, double>(StringComparer.Ordinal);
        if (a.ValueKind != JsonValueKind.Object || !a.TryGetProperty(name, out var v) || v.ValueKind != JsonValueKind.Object) return o;
        foreach (var x in v.EnumerateObject())
        {
            var key = x.Name.Trim().ToUpperInvariant();
            if (x.Value.ValueKind == JsonValueKind.Number) o[key] = x.Value.GetDouble();
            else if (x.Value.ValueKind == JsonValueKind.String && double.TryParse(x.Value.GetString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d)) o[key] = d;
            else throw new ToolInputException($"'{x.Name}' in {name} needs a number.");
        }
        return o;
    }

    private static List<(string Label, string Story)> Objects(JsonElement a, Func<string, string, bool> exists, string what)
    {
        var list = new List<(string, string)>();
        foreach (var o in a.Texts("objects"))
        {
            var at = o.LastIndexOf('@');
            if (at <= 0) throw new ToolInputException($"'{o}' is not label@story.");
            var (label, story) = (o[..at], o[(at + 1)..]);
            if (!exists(label, story)) throw new ToolInputException($"There is no {what} {o}.");
            list.Add((label, story));
        }
        if (list.Count == 0) throw new ToolInputException("Name the objects, as label@story.");
        return list;
    }

    private static bool Has(JsonElement a, string name) => a.ValueKind == JsonValueKind.Object && a.TryGetProperty(name, out var v) && v.ValueKind != JsonValueKind.Null;

    private static string? Spring(JsonElement a, StructuralModel m, string kind)
    {
        if (!Has(a, "spring")) return null;
        var s = a.Text("spring");
        if (s.Length > 0 && !PropertyDefs.Springs(m).Exists(x => x.Kind == kind && x.Name == s)) throw new ToolInputException($"There is no {kind} spring '{s}'. Define it with define_spring first.");
        return s;
    }

    static bool HasHinge(StructuralModel m, string label, string story) => PropertyDefs.HingesOf(m, label, story).Count > 0
        || m.LineOn(label, story)?.Tables?.Any(t => t.Value.Count > 0 && t.Key.StartsWith("Frame Hinge Assigns ", StringComparison.OrdinalIgnoreCase) && !t.Key.Contains("Overwrites", StringComparison.OrdinalIgnoreCase)) == true;

    private static JsonNode AssignFrames(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var m0 = link.Model;
        var objects = Objects(a, (l, s) => m0.LineOn(l, s) is not null, "frame");
        List<string>? ri = Has(a, "release_i") ? a.Texts("release_i").Select(x => x.ToUpperInvariant()).ToList() : null;
        List<string>? rj = Has(a, "release_j") ? a.Texts("release_j").Select(x => x.ToUpperInvariant()).ToList() : null;
        double? angle = Has(a, "angle") ? a.Number("angle") : null;
        int? cardinal = Has(a, "cardinal") ? a.Whole("cardinal", 10) : null;
        if (cardinal is < 1 or > 11) throw new ToolInputException("cardinal is an insertion point from 1 to 11 (10 is the centroid).");
        double? oi = Has(a, "offset_i") ? a.Number("offset_i") : null, oj = Has(a, "offset_j") ? a.Number("offset_j") : null, rz = Has(a, "rigid_zone") ? a.Number("rigid_zone") : null;
        if (oi < 0 || oj < 0) throw new ToolInputException("End offsets are lengths, 0 or more.");
        if (rz is < 0 or > 1) throw new ToolInputException("The rigid zone factor is from 0 to 1.");
        var mods = Values(a, "modifiers", true);
        var spring = Spring(a, m0, "line");
        var hinges = Hinges(a);
        List<string>? hingeLines = a.TryGetProperty("hinge_lines", out var hl) && hl.ValueKind == JsonValueKind.Array ? hl.EnumerateArray().Select(x => x.GetString() ?? "").ToList() : null;
        // SAP2000 26.3 has no FEMA 356 auto hinge: its Assign > Frame > Hinges window offers ASCE 41-17, ASCE 41-13 and Idealized
        // Flexural (P20e, the PC 2026-12-16). An M3 hinge of 'hinges' on a concrete beam is saved as its ASCE 41-17 one (SdbSave.FollowedValues,
        // Ahmed 2026-12-24); these lines are another program's own.
        // SAFE has no nonlinear hinges (no hinge form or table in SAFE 20.1; Ahmed 2026-12-17: hide what SAFE has not).
        if ((hinges is not null || hingeLines is not null) && m0.Target == ProgramOptions.Safe)
            throw new ToolInputException($"{StructuralModel.TargetName(ProgramOptions.Safe)} has no nonlinear hinges: frame hinges are another program's, so they are hidden on a {StructuralModel.TargetName(ProgramOptions.Safe)} model.");
        if (hingeLines is not null && m0.Target == "sap2000" && hingeLines.Any(x => x.TrimStart().StartsWith("AUTOHINGETYPE", StringComparison.OrdinalIgnoreCase)))
            throw new ToolInputException("SAP2000 26.3 has no FEMA 356 auto hinge (Assign > Frame > Hinges offers ASCE 41-17, ASCE 41-13 and Idealized Flexural), so these lines are not its own: give 'hinges' (M3 on a concrete beam is saved as ASCE 41-17's), its own hinge table in 'tables', or a user defined hinge (HINGEPROP).");
        var tables = AssignRows(a);
        // A composite beam's or column's and a joist's overwrites are kept in the design the frame has: one designed another way was refused
        // at the save, with no word of what to do (the form test, 2027-01-02).
        if (m0.Target == ProgramOptions.Etabs)
            foreach (var (words, design) in new[] { ("Composite Beam Design Overwrites - ", "Composite Beam Design"), ("Composite Column Design Overwrites - ", "Composite Column Design"), ("Steel Joist Design Overwrites - ", "Steel Joist Design") })
                if (tables?.Any(t => t.Value.Count > 0 && t.Key.StartsWith(words, StringComparison.OrdinalIgnoreCase)) == true)
                    foreach (var (label, story) in objects)
                        if (m0.LineOn(label, story) is { } line && (DesignChoices.ProcedureOf(line) ?? (ObjectIds(m0).GetValueOrDefault(new(EdbObjectIds.Kind.Frame, label, story))?.Guid is { Length: > 0 } guid ? EdbModel.WorkedOut(guid, line.Section)?.Procedure : null)) is { } has && has != design)
                            throw new ToolInputException($"{label} at {story} has {has}, so {design} has no overwrites for it: give it that design first in Design > Overwrite Frame Design Procedure.");
        var unique = UniqueName(a, m0, objects, EdbObjectIds.Kind.Frame);
        Dictionary<string, double>? fixity = Has(a, "partial_fixity") ? Values(a, "partial_fixity", true).ToDictionary(kv => kv.Key.Trim().ToUpperInvariant(), kv => kv.Value, StringComparer.Ordinal) : null;
        var reverse = a.Text("reverse", "").Trim().ToLowerInvariant();
        if (reverse is not ("" or "global" or "local")) throw new ToolInputException("reverse is global (keep assigns in the same global orientation) or local (keep them in the same local orientation).");
        if (ri is null && rj is null && fixity is null && angle is null && cardinal is null && oi is null && oj is null && rz is null && mods.Count == 0 && spring is null && hinges is null && hingeLines is null && unique is null && tables is null && reverse.Length == 0)
            throw new ToolInputException("Give what to assign: release_i, release_j, partial_fixity, angle, cardinal, offset_i, offset_j, rigid_zone, modifiers, spring, hinges, tables or reverse.");
        // SAP2000's frames go through the one place that turns a frame: its loads and angle turn with it, and a column or brace is turned too.
        if (reverse.Length > 0 && m0.Target != ProgramOptions.Sap2000)
            foreach (var (label, story) in objects)
            {
                var line = m0.Line(label);
                if (line is null) continue;
                if (line.StoriesBelowI != 0) throw new ToolInputException($"{label}@{story} runs between stories: its start is kept on the lower story, so its connectivity cannot be reversed.");
                if (m0.LineAssigns.Count(y => y.Label == label) > 1) throw new ToolInputException($"{label} is on more than one story: reversing it would reverse every one of them. Select it on every story, or give it its own label first.");
            }
        if (tables is not null) Core(() => { AssignTables.Set(new LineAssign(), tables); return 0; });
        // The programs keep these for a frame of a nonprismatic section only: ETABS took the row for another and kept nothing (forms-054, N1 and N2).
        if (m0.Target != ProgramOptions.Sap2000 && tables?.Any(t => t.Value.Count > 0 && t.Key.Equals(AssignTables.Nonprismatic, StringComparison.OrdinalIgnoreCase)) == true
            && objects.FirstOrDefault(o => m0.FrameSections.Find(s => s.Name == m0.LineOn(o.Item1, o.Item2)?.Section)?.Shape != "Nonprismatic") is { Item1: { } plain })
            throw new ToolInputException($"{plain} has no nonprismatic section: nonprismatic parameters are for frames of a nonprismatic section. Assign one first.");
        // Hinge overwrites are about a frame's hinges: on a frame without one they were refused only at the save (form test, 2027-01-02).
        if (m0.Target == ProgramOptions.Sap2000 && tables?.Any(t => t.Value.Count > 0 && t.Key.Equals("Frame Hinge Assigns 09 - Hinge Overwrites", StringComparison.OrdinalIgnoreCase)) == true && hinges is not { Count: > 0 } && hingeLines is not { Count: > 0 }
            && !tables.Any(t => t.Value.Count > 0 && t.Key.StartsWith("Frame Hinge Assigns 0", StringComparison.OrdinalIgnoreCase) && !t.Key.Contains("Overwrites", StringComparison.OrdinalIgnoreCase))
            && objects.FirstOrDefault(o => !HasHinge(m0, o.Item1, o.Item2)) is { Item1: { } bare } none)
            throw new ToolInputException($"{bare}@{none.Item2} has no hinge: hinge overwrites are for frames with hinges. Assign its hinges first (Assign > Frame > Hinges).");
        // The programs keep this ratio for columns only, so on a beam or brace it was refused at the save (Model-A's B1, 2026-12-24).
        if (m0.Target != ProgramOptions.Sap2000 && tables?.FirstOrDefault(t => t.Key.Equals("Frame Assignments - Rebar Ratio For Creep Analysis", StringComparison.OrdinalIgnoreCase)).Value is [var creep]
            && (creep.GetValueOrDefault("RebarOpt") ?? "").StartsWith("User", StringComparison.OrdinalIgnoreCase) && objects.FirstOrDefault(o => m0.Line(o.Item1)?.Kind != LineKind.Column) is { Item1: { } other })
            throw new ToolInputException($"{other} is not a column: the rebar ratio for creep analysis is a column's only.");
        Core(() => { PropertyDefs.CheckModifiers(PropertyDefs.FrameModifiers, mods); if (hinges is not null) PropertyDefs.CheckHinges(hinges); if (hingeLines is not null) PropertyDefs.CheckHingeLines(hingeLines); return 0; });
        foreach (var (label, story) in objects)
        {
            var (i0, j0) = PropertyDefs.ReleasesOf(m0.LineAssigns.First(y => y.Label == label && y.Story == story));
            Core(() => { PropertyDefs.CheckReleases(ri ?? i0, rj ?? j0); if (fixity is not null) PropertyDefs.CheckPartialFixity(fixity, ri ?? i0, rj ?? j0); return 0; });
            var line = m0.Line(label);
            if (line is null) continue;
            var len = Physical.Frames(m0).FirstOrDefault(f => f.Label == label && f.Story == story)?.Length ?? double.MaxValue;
            if ((oi ?? 0) + (oj ?? 0) >= len) throw new ToolInputException($"The end offsets of {label}@{story} are longer than the member ({len:0.###}).");
        }
        return Core(() => link.Edit(m =>
        {
            foreach (var (label, story) in objects)
            {
                var x = m.LineAssigns.First(y => y.Label == label && y.Story == story);
                if (ri is not null || rj is not null)
                {
                    var (i0, j0) = PropertyDefs.ReleasesOf(x);
                    PropertyDefs.SetReleases(x, ri ?? i0, rj ?? j0);
                }
                // The springs stay only on released ends: a release taken off takes its spring with it.
                if (fixity is not null || ri is not null || rj is not null) PropertyDefs.SetPartialFixity(x, fixity);
                if (angle is { } ang) PropertyDefs.Put(x.Extra, "ANG", Math.Abs(ang % 360) < 1e-12 ? null : E2k.E2kText.Number(ang));
                if (cardinal is { } c) PropertyDefs.Put(x.Extra, "CARDINALPT", c.ToString(System.Globalization.CultureInfo.InvariantCulture));
                if (oi is { } a1) PropertyDefs.Put(x.Extra, "LENGTHOFFI", E2k.E2kText.Number(a1));
                if (oj is { } a2) PropertyDefs.Put(x.Extra, "LENGTHOFFJ", E2k.E2kText.Number(a2));
                if (rz is { } r) PropertyDefs.Put(x.Extra, "RIGIDZONE", E2k.E2kText.Number(r));
                // User end offsets are both ends at once in the program (Assign > Frame > End Length Offsets, its User
                // Defined Lengths): one end or the rigid zone factor given, the other end is kept as it was or 0, as the
                // program's own text then says LENGTHOFFI 1 LENGTHOFFJ 0 (0.4.115 every-option test: offset_i, offset_j and
                // rigid_zone read back with the other end's 0 and were refused).
                if ((oi ?? oj ?? rz) is not null)
                    foreach (var w in new[] { "LENGTHOFFI", "LENGTHOFFJ" })
                        if (PropertyDefs.Value(x.Extra, w) is null) PropertyDefs.Put(x.Extra, w, "0");
                // SAP2000's own end offset row kept from the file is written in place of the one made from the model
                // (SapObjectTables.AlsoNative): an end offset assigned here goes in the model's row, so the kept one goes
                // (assign_frame_data on Model-B frame 41 wrote nothing, every-command test 2026-12-06).
                if ((oi ?? oj ?? rz) is not null && x.Tables?.Remove("Frame Offset Along Length Assignments") == true && x.Tables.Count == 0) x.Tables = null;
                if (mods.Count > 0) PropertyDefs.SetModifiers(x.Extra, PropertyDefs.FrameModifiers, mods);
                if (spring is not null) PropertyDefs.Put(x.Extra, "SPRINGPROP", spring.Length == 0 ? null : E2k.E2kText.Quote(spring));
                if (hinges is not null) PropertyDefs.SetHinges(m, label, story, hinges);
                if (hingeLines is not null) PropertyDefs.SetHingeLines(m, label, story, hingeLines);
                if (tables is not null) AssignTables.Set(x, tables);
                if (unique is not null) x.UniqueName = unique;
                if (reverse.Length > 0 && m.Target == ProgramOptions.Sap2000) ModelOps.Reverse(m, new ModelOps.Obj(true, label, story), local: reverse == "local");
                else if (reverse.Length > 0 && m.Line(label) is { } ln)
                {
                    // Assign > Frame > Reverse Connectivity: end I becomes end J. Keeping the assigns in the same global
                    // orientation leaves each end's release, partial fixity and length offset where it was in space.
                    (ln.PointI, ln.PointJ) = (ln.PointJ, ln.PointI);
                    if (reverse == "global")
                    {
                        var (i1, j1) = PropertyDefs.ReleasesOf(x);
                        var springs = PropertyDefs.PartialFixity(x);
                        PropertyDefs.SetReleases(x, j1, i1);
                        PropertyDefs.SetPartialFixity(x, springs.Keys.ToDictionary(k => k, _ => 0.0));
                        PropertyDefs.SetPartialFixity(x, springs.ToDictionary(kv => kv.Key[..^1] + (kv.Key[^1] == 'I' ? "J" : "I"), kv => kv.Value));
                        var (li, lj) = (PropertyDefs.Value(x.Extra, "LENGTHOFFI"), PropertyDefs.Value(x.Extra, "LENGTHOFFJ"));
                        PropertyDefs.Put(x.Extra, "LENGTHOFFI", lj);
                        PropertyDefs.Put(x.Extra, "LENGTHOFFJ", li);
                    }
                }
            }
            return (JsonNode)new JsonObject { ["assigned"] = objects.Count };
        }));
    }

    private static List<PropertyDefs.HingeDef>? Hinges(JsonElement a)
    {
        if (!a.TryGetProperty("hinges", out var h) || h.ValueKind == JsonValueKind.Null) return null;
        if (h.ValueKind != JsonValueKind.Array) throw new ToolInputException("hinges is a list of {at, dof}.");
        var list = new List<PropertyDefs.HingeDef>();
        foreach (var x in h.EnumerateArray())
        {
            if (x.ValueKind != JsonValueKind.Object || !x.TryGetProperty("at", out var at) || at.ValueKind != JsonValueKind.Number || !x.TryGetProperty("dof", out var dof) || dof.ValueKind != JsonValueKind.String)
                throw new ToolInputException("Each hinge is {at: 0 to 1, dof: e.g. M3}.");
            list.Add(new PropertyDefs.HingeDef(at.GetDouble(), dof.GetString()!.Trim().ToUpperInvariant()));
        }
        return list;
    }

    static readonly HashSet<string> WallAssigns = new(StringComparer.OrdinalIgnoreCase)
        { "Area Assignments - Wall Hinge Reinforcement", "Area Assignments - Wall Auto Mesh Options", "Area Assignments - Wall Rebar Ratio for Creep Analysis" };

    private static JsonNode AssignShells(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var m0 = link.Model;
        var objects = Objects(a, (l, s) => m0.AreaOn(l, s) is not null, "slab or wall");
        var mods = Values(a, "modifiers", true);
        var spring = Spring(a, m0, "area");
        var tables = AssignRows(a);
        var unique = UniqueName(a, m0, objects, EdbObjectIds.Kind.Shell);
        bool? opening = Has(a, "opening") ? a.Flag("opening") : null;
        if (mods.Count == 0 && spring is null && tables is null && opening is null && unique is null) throw new ToolInputException("Give what to assign: modifiers, spring, opening or tables.");
        if (tables is not null) Core(() => { AssignTables.Set(new AreaAssign(), tables); return 0; });
        if (m0.Target == ProgramOptions.Safe && tables?.Keys.Any(t => t.Equals(SafeKept.RibTable, StringComparison.OrdinalIgnoreCase)) == true
            && objects.FirstOrDefault(o => m0.Area(o.Item1)?.Kind != AreaKind.Floor) is { Item1: { } wall })
            throw new ToolInputException($"{wall} is not a slab: rib locations are a slab's only.");
        // What only a wall has: the programs keep it for walls, so on a floor it was refused at the save (F28, 2027-01-02).
        if (tables?.FirstOrDefault(t => t.Value.Count > 0 && WallAssigns.Contains(t.Key)) is { Key: { } wallOnly } && objects.FirstOrDefault(o => m0.Area(o.Item1)?.Kind != AreaKind.Wall) is { Item1: { } floor })
            throw new ToolInputException($"{floor} is not a wall: {wallOnly["Area Assignments - ".Length..].ToLowerInvariant()} are a wall's only.");
        Core(() => { PropertyDefs.CheckModifiers(PropertyDefs.ShellModifiers, mods); return 0; });
        return Core(() => link.Edit(m =>
        {
            foreach (var (label, story) in objects)
            {
                var x = m.AreaAssigns.First(y => y.Label == label && y.Story == story);
                if (mods.Count > 0) PropertyDefs.SetModifiers(x.Extra, PropertyDefs.ShellModifiers, mods);
                if (spring is not null) PropertyDefs.Put(x.Extra, "SPRINGPROP", spring.Length == 0 ? null : E2k.E2kText.Quote(spring));
                // A wall of a stack or a floor repeated on other stories: the one made an opening gets a label of its own (SAFE, 2027-01-01).
                if (opening == true && m.Target == ProgramOptions.Safe) SlabDefs.OwnLabel(m, x);
                if (opening is { } op) PropertyDefs.Put(x.Extra, "OPENING", op ? "\"Yes\"" : null);
                // An opening keeps no section, so one made an area again has none until it is given one.
                if (opening == false && string.IsNullOrEmpty(x.Section))
                {
                    x.Section = "None";
                    var words = ModelEdit.AreaAssignDefaults(AreaKind.Null);
                    for (var k = 0; k < words.Count; k += 2) if (PropertyDefs.Value(x.Extra, words[k]) is null) PropertyDefs.Put(x.Extra, words[k], words[k + 1]);
                }
                if (tables is not null) { AssignTables.Set(x, tables); if (m.Target is "" or "etabs" or "safe") SurfaceLoads.Take(m, x, tables.Keys); }
                if (unique is not null) x.UniqueName = unique;
            }
            return (JsonNode)new JsonObject { ["assigned"] = objects.Count };
        }));
    }

    private static JsonNode ReverseObjects(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var m0 = link.Model;
        if (a.Text("kind", "area") is "cable" or "link")
        {
            var kind = a.Text("kind");
            var names = a.Texts("objects");
            if (names.Count == 0) throw new ToolInputException("Give the objects.");
            var have = SapOtherObjects.List(m0).Where(o => o.Kind == kind).Select(o => o.Name).ToHashSet(StringComparer.Ordinal);
            if (names.FirstOrDefault(n => !have.Contains(n)) is { } missing) throw new ToolInputException($"There is no {kind} '{missing}'.");
            return Core(() => link.Edit(m => { SapOtherObjects.Reverse(m, kind, names); return (JsonNode)new JsonObject { ["reversed"] = names.Count }; }));
        }
        var objects = Objects(a, (l, s) => m0.AreaOn(l, s) is not null, "area");
        // ETABS 23.2 has no floor reverse: Edit > Edit Shells has Reverse Wall Local 3 Axis only, greyed for a floor (F1 of
        // tonight's saves, Ahmed's PC 2026-12-14), and a floor's local 3 axis is always up. So a floor of a model for it is
        // refused here, by name, instead of reaching a save that cannot write it (every-option run 2026-12-15).
        if (m0.Target is "etabs" or "" && objects.Select(o => o.Item1).Distinct().FirstOrDefault(l => m0.Area(l)?.Kind == AreaKind.Floor) is { } floor)
            throw new ToolInputException($"{floor} is a floor: ETABS has no floor reverse (Edit > Edit Shells has Reverse Wall Local 3 Axis only, for walls); a floor's local 3 axis is always up."); // ETABS itself
        var global = a.Text("keep", "global") != "local";
        // An area object is shared by every story that has its label: reversing it on some stories only would reverse it on all.
        foreach (var label in objects.Select(o => o.Item1).Distinct())
        {
            var on = m0.AreaAssigns.Where(x => x.Label == label).Select(x => x.Story).ToList();
            var picked = objects.Where(o => o.Item1 == label).Select(o => o.Item2).ToHashSet();
            if (on.Exists(s => !picked.Contains(s))) throw new ToolInputException($"The area {label} is the same object on stories {string.Join(", ", on)}: select it on each of them to reverse it.");
        }
        return Core(() => link.Edit(m =>
        {
            foreach (var label in objects.Select(o => o.Item1).Distinct())
            {
                var area = m.Area(label) ?? throw new ArgumentException($"There is no area {label}.");
                // SAP2000 keeps corner 1 and runs the others the other way round.
                area.PointNames = [area.PointNames[0], .. Enumerable.Reverse(area.PointNames.Skip(1))];
                if (area.StoriesBelow.Count == area.PointNames.Count) area.StoriesBelow = [area.StoriesBelow[0], .. Enumerable.Reverse(area.StoriesBelow.Skip(1))];
                // An edge keeps its release: the first is the last now.
                foreach (var x in m.AreaAssigns.Where(x => x.Label == label)) AssignTables.RenumberEdges(x, e => area.PointNames.Count + 1 - e);
                if (!global) continue;
                foreach (var load in m.AreaLoads.Where(x => x.Object == label))
                {
                    var dir = E2k.E2kText.Value(load.Tokens, "DIR") ?? "";
                    if (!dir.Trim('"').Equals("Local-3", StringComparison.OrdinalIgnoreCase) && !dir.Trim('"').Equals("3", StringComparison.Ordinal)) continue;
                    for (var i = 0; i + 1 < load.Tokens.Count; i++)
                        if (load.Tokens[i] is "FVAL" or "UNIFLOAD" && double.TryParse(load.Tokens[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v))
                            load.Tokens[i + 1] = (-v).ToString("R", System.Globalization.CultureInfo.InvariantCulture);
                }
            }
            return (JsonNode)new JsonObject { ["reversed"] = objects.Count };
        }));
    }

    private static JsonNode AssignSapObjects(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var kind = a.Need("kind");
        if (!SapOtherObjects.Kinds.Contains(kind)) throw new ToolInputException("kind is cable, tendon, solid or link.");
        var names = a.Texts("objects");
        if (names.Count == 0) throw new ToolInputException("Give the objects.");
        var tables = AssignRows(a) ?? throw new ToolInputException("Give the tables to set.");
        var have = SapOtherObjects.List(link.Model).Where(o => o.Kind == kind).Select(o => o.Name).ToHashSet(StringComparer.Ordinal);
        if (names.FirstOrDefault(n => !have.Contains(n)) is { } missing) throw new ToolInputException($"There is no {kind} '{missing}' (only a model opened from a SAP2000 file has them).");
        Core(() => { SapOtherObjects.Check(kind, tables); return 0; });
        return Core(() => link.Edit(m => { SapOtherObjects.Set(m, kind, names, tables); return (JsonNode)new JsonObject { ["assigned"] = names.Count }; }));
    }

    private static JsonNode SapObjectData(StructuralModel m, JsonElement a)
    {
        var all = SapOtherObjects.List(m);
        var o = new JsonObject
        {
            ["objects_by_kind"] = new JsonObject(SapOtherObjects.Kinds.Select(k => KeyValuePair.Create(k, (JsonNode?)new JsonArray(all.Where(x => x.Kind == k).Select(x => (JsonNode)new JsonObject
            {
                ["name"] = x.Name, ["joints"] = new JsonArray(x.Joints.Select(j => (JsonNode)j).ToArray()),
                ["points"] = new JsonArray(x.Points.Select(p => (JsonNode)new JsonArray(p[0], p[1], p[2])).ToArray()),
            }).ToArray())))),
            // The properties each kind can be drawn with (Draw Frame/Cable/Tendon, Draw 1/2 Joint Link, solids).
            ["properties"] = new JsonObject(SapOtherObjects.Kinds.Select(k => KeyValuePair.Create(k, (JsonNode?)new JsonArray(SapOtherObjects.Properties(m, k).Select(n => (JsonNode)n).ToArray())))),
            ["tables"] = new JsonObject(SapOtherObjects.Tables.Select(t => KeyValuePair.Create(t.Key, (JsonNode?)new JsonObject
            {
                ["kind"] = t.Value.Kind, ["many"] = t.Value.Many, ["fields"] = new JsonArray(t.Value.Fields.Select(f => (JsonNode)f).ToArray()),
            }))),
        };
        if (a.ValueKind == JsonValueKind.Object && a.TryGetProperty("objects", out _) && a.Text("kind", "") is { Length: > 0 } kind)
            o["objects"] = new JsonArray(a.Texts("objects").Select(n => (JsonNode)new JsonObject
            {
                ["object"] = n, ["kind"] = kind, ["groups"] = GroupsOf(m, kind.ToUpperInvariant(), n, ""),
                ["tables"] = new JsonObject(SapOtherObjects.RowsOf(m, kind, n).Select(t => KeyValuePair.Create(t.Key, (JsonNode?)new JsonArray(t.Value.Select(r => (JsonNode)new JsonObject(r.Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)kv.Value)))).ToArray())))),
            }).ToArray());
        return o;
    }

    internal const string DrawSapObjectText =
        "SAP2000's Draw > Draw Frame/Cable/Tendon (as a cable or tendon), Draw 1 Joint Link and Draw 2 Joint Link, and a solid by its 8 corners (Edit > Extrude Areas to Solids, SolidObj.AddByCoord): " +
        "kind cable or tendon with points [[xi, yi, zi], [xj, yj, zj]]; kind link with one point (1 Joint Link) or two (2 Joint Link); kind solid with 8 corners in SAP2000's order (corner = 1 + x + 2y + 4z: 1 2 along local 1, 1 3 along 2, 1 5 along 3). " +
        "property: a cable section, tendon section, solid property or link/support property the model has. name: optional (the next number). An end on a joint takes that joint. " +
        "delete with objects (names) takes them off with their assignments and loads. In the Engine it goes into the .s2k; in a live SAP2000 through its API.";
    internal const string DrawSapObjectSchema = """{"type":"object","required":["kind"],"properties":{"kind":{"type":"string","enum":["cable","tendon","link","solid"]},"points":{"type":"array","items":{"type":"array","items":{"type":"number"}}},"property":{"type":"string"},"name":{"type":"string"},"delete":{"type":"boolean"},"objects":{"type":"array","items":{"type":"string"}}}}""";
    internal static string DrawSapObjectSays(JsonElement a) => a.Flag("delete") ? $"Delete {a.Texts("objects").Count} {a.Text("kind")} objects" : $"Draw a {a.Text("kind")}";

    internal const string CableTendonShapeText =
        "SAP2000's cable shape (Cable Data) and tendon profile (Tendon Data). kind cable: cable_type, one of SAP2000's 9 words (Minimum Tension At I-End, Minimum Tension At J-End, Tension At I-End, Tension At J-End, Horizontal Tension Component, Maximum Vertical Sag, Low-Point Vertical Sag, Undeformed Length, Undeformed Relative Length) or its number 1 to 9, " +
        "with value (the tension, sag or length that type takes), and optional segments, added_weight, projected_load, deformed_geometry (Use Deformed Geometry for Cable Object), straight_frames (Model Cable Using Straight Frame Objects) (Engine only; SAP2000 works out the other values when it opens the model). " +
        "kind tendon: points [[x, y, z], ...] from joint I to joint J with seg_types, one per point: the first 'Start of Tendon', then Linear, or a parabola ('Parabola Intermediate Point' then 'Parabola End Point') or a circle ('Circle Intermediate Point' then 'Circle End Point'); optional max_disc_length and load_group. " +
        "objects: the cables or tendons. In the Engine it goes into the .s2k; a tendon in a live SAP2000 through TendonObj.SetTendonData.";
    internal const string CableTendonShapeSchema = """{"type":"object","required":["kind","objects"],"properties":{"kind":{"type":"string","enum":["cable","tendon"]},"objects":{"type":"array","items":{"type":"string"}},"cable_type":{"type":"string"},"value":{"type":"number"},"segments":{"type":"integer"},"added_weight":{"type":"number"},"projected_load":{"type":"number"},"deformed_geometry":{"type":"boolean"},"straight_frames":{"type":"boolean"},"points":{"type":"array","items":{"type":"array","items":{"type":"number"}}},"seg_types":{"type":"array","items":{"type":"string"}},"max_disc_length":{"type":"number"},"load_group":{"type":"string"}}}""";
    internal static string CableTendonShapeSays(JsonElement a) => $"Set the shape of {a.Texts("objects").Count} {a.Text("kind")}s";

    /// <summary>set_cable_tendon_shape: SapOtherObjects.SetCableShape/SetTendonProfile on the Engine's model, or TendonObj.SetTendonData in a live SAP2000.</summary>
    internal static JsonNode CableTendonShape(JsonElement a, ICsiLink e)
    {
        var kind = a.Need("kind");
        if (kind is not ("cable" or "tendon")) throw new ToolInputException("kind is cable or tendon.");
        var names = a.Texts("objects");
        if (names.Count == 0) throw new ToolInputException($"Give the {kind}s.");
        var points = a.TryGetProperty("points", out var pts) && pts.ValueKind == JsonValueKind.Array
            ? pts.EnumerateArray().Select(p => p.ValueKind == JsonValueKind.Array ? p.EnumerateArray().Select(v => v.GetDouble()).ToArray() : []).ToList() : [];
        var segs = a.Texts("seg_types");
        if (kind == "tendon" && (points.Count < 2 || segs.Count != points.Count || points.Exists(p => p.Length < 3)))
            throw new ToolInputException("A tendon's profile is its points [x, y, z] from joint I to joint J and seg_types, one per point.");
        if (e is OfflineEtabs link)
            return Core(() => link.Edit(m =>
            {
                foreach (var n in names)
                    if (kind == "cable")
                        SapOtherObjects.SetCableShape(m, n, a.Need("cable_type"), a.Number("value"), a.TryGetProperty("segments", out _) ? a.Whole("segments", 1) : null,
                            a.TryGetProperty("added_weight", out _) ? a.Number("added_weight") : null, a.TryGetProperty("projected_load", out _) ? a.Number("projected_load") : null,
                            a.TryGetProperty("deformed_geometry", out _) ? a.Flag("deformed_geometry") : null, a.TryGetProperty("straight_frames", out _) ? a.Flag("straight_frames") : null);
                    else
                        SapOtherObjects.SetTendonProfile(m, n, segs.Zip(points).ToList(), a.TryGetProperty("max_disc_length", out _) ? a.Number("max_disc_length") : null,
                            a.Text("load_group") is { Length: > 0 } g ? g : null);
                return (JsonNode)new JsonObject { ["set"] = names.Count, ["kind"] = kind };
            }));
        if (e.Program.Key != CsiProgram.Sap2000.Key) throw new ToolInputException($"Cables and tendons are SAP2000's; {e.Program.Name} has its own.");
        if (kind == "cable") throw new ToolInputException("In a live SAP2000 a cable's shape is set in its own Assign > Cable data form; the Engine sets it in the model it writes.");
        // SAP2000 26.3's MyType numbers for the SegType words (captured on Ahmed's PC 2026-12-04).
        var types = segs.Select(w => SapOtherObjects.TendonSegments.FirstOrDefault(kv => kv.Value.Equals(w, StringComparison.OrdinalIgnoreCase)).Key).ToArray();
        if (Array.IndexOf(types, 0) is var bad and >= 0) throw new ToolInputException($"'{segs[bad]}' is not one of SAP2000's tendon segment types: {string.Join(", ", SapOtherObjects.TendonSegments.Values)}.");
        foreach (var n in names)
            e.Raw($"set the profile of tendon {n}", m => ApiCall.Must((object)m, "TendonObj.SetTendonData", CsiTools.D(("Name", n), ("NumberPoints", points.Count), ("MyType", types),
                ("X", points.Select(p => p[0]).ToArray()), ("Y", points.Select(p => p[1]).ToArray()), ("Z", points.Select(p => p[2]).ToArray()), ("CSys", "Global")), $"set the profile of tendon {n}"));
        e.Refresh();
        return new JsonObject { ["set"] = names.Count, ["kind"] = kind };
    }

    /// <summary>draw_sap_object: SapOtherObjects.Draw/Delete on the Engine's model, or the program's own AddByCoord in a live SAP2000.</summary>
    internal static JsonNode DrawSapObject(JsonElement a, ICsiLink e)
    {
        var kind = a.Need("kind");
        if (!SapOtherObjects.Kinds.Contains(kind)) throw new ToolInputException("kind is cable, tendon, link or solid.");
        var points = a.ValueKind == JsonValueKind.Object && a.TryGetProperty("points", out var pts) && pts.ValueKind == JsonValueKind.Array
            ? pts.EnumerateArray().Select(p => p.ValueKind == JsonValueKind.Array ? p.EnumerateArray().Select(v => v.GetDouble()).ToArray() : []).ToList() : [];
        if (e is OfflineEtabs link)
        {
            if (a.Flag("delete"))
            {
                var names = a.Texts("objects");
                if (names.Count == 0) throw new ToolInputException("Give the objects to delete.");
                var have = SapOtherObjects.List(link.Model).Where(o => o.Kind == kind).Select(o => o.Name).ToHashSet(StringComparer.Ordinal);
                if (names.FirstOrDefault(n => !have.Contains(n)) is { } missing) throw new ToolInputException($"There is no {kind} '{missing}'.");
                return Core(() => link.Edit(m => (JsonNode)new JsonObject { ["deleted"] = SapOtherObjects.Delete(m, kind, names), ["kind"] = kind }));
            }
            var property = a.Text("property");
            if (property.Length == 0) property = SapOtherObjects.Properties(link.Model, kind).FirstOrDefault() ?? "";
            return Core(() => link.Edit(m =>
            {
                var name = SapOtherObjects.Draw(m, kind, points, property, a.Text("name") is { Length: > 0 } n ? n : null);
                var row = SapOtherObjects.Kept(m, SapOtherObjects.Connectivity(kind)).Last();
                return (JsonNode)new JsonObject
                {
                    ["drawn"] = name, ["kind"] = kind, ["property"] = property,
                    ["joints"] = new JsonArray(SapOtherObjects.JointsOf(kind, row).Select(j => (JsonNode)(SapOtherObjects.IsPlaceholder(j) ? "new joint" : j)).ToArray()),
                };
            }));
        }
        if (e.Program.Key != CsiProgram.Sap2000.Key) throw new ToolInputException($"Cables, tendons, links and solids drawn this way are SAP2000's; {e.Program.Name} has its own Draw menu.");
        // A live SAP2000: its own calls, as its Draw menu makes them.
        string Call(string what, string path, params (string Name, object? Value)[] values) =>
            (string?)ApiCall.Value((JsonObject)e.Raw(what, m => ApiCall.Must((object)m, path, CsiTools.D(values), what))!, "Name") ?? "";
        var obj = kind switch { "cable" => "CableObj", "tendon" => "TendonObj", "link" => "LinkObj", _ => "SolidObj" };
        if (a.Flag("delete"))
        {
            var names = a.Texts("objects");
            if (names.Count == 0) throw new ToolInputException("Give the objects to delete.");
            // An object the program does not have is refused by name before any Delete: SAP2000 24 answered 1 to
            // CableObj.Delete, TendonObj.Delete and SolidObj.Delete for a cable, tendon and solids it had not read from the
            // .s2k, and the report said only "answered 1" (Ehab's SAP2000 24 field test, issue 802, 2026-12-15).
            if (LiveNames(e, kind, obj) is { } live && names.FirstOrDefault(n => !live.Contains(n)) is { } absent)
                throw new ToolInputException($"{e.Program.Name} has no {kind} '{absent}'" + (live.Count > 0 ? $" (its {kind}s: {string.Join(", ", live.Take(20))})." : $": it has no {kind}s."));
            foreach (var n in names) e.Raw($"delete the {kind} {n}", m => ApiCall.Must((object)m, obj + ".Delete", CsiTools.D(("Name", n)), $"delete the {kind} {n}"));
            e.Refresh();
            return new JsonObject { ["deleted"] = names.Count, ["kind"] = kind };
        }
        var prop = a.Need("property");
        var need = kind == "solid" ? 8 : kind == "link" ? points.Count is 1 or 2 ? points.Count : 2 : 2;
        if (points.Count != need || points.Exists(p => p.Length < 3)) throw new ToolInputException(kind == "solid" ? "A solid is drawn by its 8 corners, each [x, y, z]." : kind == "link" ? "A link is drawn by one point or two, each [x, y, z]." : $"A {kind} is drawn by its two ends, each [x, y, z].");
        var user = a.Text("name");
        string made;
        if (kind == "solid")
            made = Call("draw a solid", "SolidObj.AddByCoord", ("x", points.Select(p => p[0]).ToArray()), ("y", points.Select(p => p[1]).ToArray()), ("z", points.Select(p => p[2]).ToArray()), ("Name", ""), ("PropName", prop), ("UserName", user), ("CSys", "Global"));
        else
        {
            var (i, j) = (points[0], points.Count > 1 ? points[1] : points[0]);
            var ends = new (string, object?)[] { ("XI", i[0]), ("YI", i[1]), ("ZI", i[2]), ("XJ", j[0]), ("YJ", j[1]), ("ZJ", j[2]), ("Name", "") };
            made = kind == "link"
                ? Call("draw a link", "LinkObj.AddByCoord", [.. ends, ("IsSingleJoint", points.Count == 1), ("PropName", prop), ("UserName", user), ("CSys", "Global")])
                : Call($"draw a {kind}", obj + ".AddByCoord", [.. ends, ("PropName", prop), ("UserName", user), ("CSys", "Global")]);
        }
        e.Refresh();
        return new JsonObject { ["drawn"] = made, ["kind"] = kind, ["property"] = prop };
    }

    /// <summary>
    /// The names of the program's objects of a kind (its own GetNameList: the one string list it gives back, whatever the
    /// version names it), or null when they could not be read (the Delete then answers for itself).
    /// </summary>
    private static HashSet<string>? LiveNames(ICsiLink e, string kind, string obj)
    {
        if (CsiTools.Try(e, $"list the {kind}s", obj + ".GetNameList") is not { } call || !ApiCall.Worked(call) || call["values"] is not JsonObject values) return null;
        var lists = values.Select(kv => kv.Value).OfType<JsonArray>().ToList();
        if (lists.Count != 1) return null;
        return lists[0].Select(n => n?.ToString()?.Trim() ?? "").Where(n => n.Length > 0).ToHashSet(StringComparer.Ordinal);
    }

    private static List<double[]> Path(JsonElement a) =>
        a.TryGetProperty("path", out var p) && p.ValueKind == JsonValueKind.Array
            ? p.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.Array ? x.EnumerateArray().Select(v => v.GetDouble()).ToArray() : []).ToList()
            : throw new ToolInputException("Give the extrusion path: [[x, y, z], ...], two points or more.");

    private static List<double[]> Triples(JsonElement a, string key, int size) =>
        a.TryGetProperty(key, out var p) && p.ValueKind == JsonValueKind.Array
            ? p.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.Array ? x.EnumerateArray().Select(v => v.GetDouble()).ToArray() : []).Select(x => x.Length == size ? x : throw new ToolInputException($"Each of {key} has {size} numbers.")).ToList()
            : [];

    private static OfflineEtabs SapEngine(ICsiLink e, string what)
    {
        var link = e as OfflineEtabs ?? throw new ToolInputException($"This is the Engine's {what}; in a live SAP2000 use its own menu.");
        if (link.Model.Target != "sap2000") throw new ToolInputException($"{what} is SAP2000's: the model is for {link.Model.Target}.");
        return link;
    }

    private static JsonNode DrawSapFoundation(JsonElement a, ICsiLink e)
    {
        var kind = a.Text("kind");
        var link = SapEngine(e, kind == "strip" ? "Draw Strip Foundation" : "Draw Isolated Foundation");
        var points = Triples(a, "points", 3);
        // SAP2000 26.3's form defaults are in kN and m (pictures A0b, B0a); in the model's units here.
        var u = link.Model.Units;
        double lm = ModelUnits.LengthM(u.Length) ?? 1, fk = ModelUnits.ForceKn(u.Force) ?? 1;
        // The property's values (kept in m and kN), else SAP2000's defaults of a new property of the type.
        var type = kind == "strip" ? "Combined Footing" : "Isolated Footing";
        var name = a.Text("property");
        var prop = name.Length == 0 ? SapFoundations.Default(type)
            : SapFoundations.Properties(link.Model).Find(r => r.GetValueOrDefault("Name") == name) ?? throw new ToolInputException($"There is no foundation property '{name}' (Define > Foundation Properties).");
        if (prop.GetValueOrDefault("Type") != type) throw new ToolInputException($"{name} is a {prop.GetValueOrDefault("Type")} property: Draw {(kind == "strip" ? "Strip" : "Isolated")} Foundation takes a{(kind == "strip" ? " Combined" : "n Isolated")} Footing one.");
        static double Si(Dictionary<string, string> r, string k, double d) => double.TryParse(r.GetValueOrDefault(k), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : d;
        double L(string key, string field, double metres) => a.TryGetProperty(key, out _) ? a.Number(key) : Si(prop, field, metres) / lm;
        var layer1 = (prop.GetValueOrDefault("Layers") ?? "").Split(';')[0].Split(',');
        var ksSi = layer1.Length > 1 && double.TryParse(layer1[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var k1) ? k1 : 18000;
        var ks = a.TryGetProperty("ks", out _) ? a.Number("ks") : ksSi / fk * lm * lm * lm;
        var material = a.Text("material", prop.GetValueOrDefault("Material") ?? "4000Psi");
        // A model without SAP2000's 4000Psi (an older file, one in metric units): its own first concrete, as a footing can't be saved without its material (2027-01-02). // SAP2000 itself
        if (a.Text("material").Length == 0 && name.Length == 0 && !link.Model.Materials.Exists(x => x.Name.Equals(material, StringComparison.OrdinalIgnoreCase)) && link.Model.Materials.Find(x => x.IsConcrete) is { } concrete) material = concrete.Name;
        return Core(() => link.Edit(m =>
        {
            var (now, said) = kind == "strip"
                ? SapFoundations.DrawStrip(m, points, new SapFoundations.Strip(material, L("ly", "Ly", 4.5), L("l1", "L1", 2.5), L("l2", "L2", 2.5), L("thickness", "T", 1), L("mesh_size", "MeshSize", 1), ks), name)
                : SapFoundations.DrawIsolated(m, points, new SapFoundations.Isolated(material, L("lx", "Lx", 4), L("ly", "Ly", 4), L("thickness", "T", 1), L("mesh_size", "MeshSize", 1), ks), a.Number("rotation", 0), name);
            SapFoundations.Take(m, now);
            return (JsonNode)new JsonObject { ["made"] = said };
        }));
    }

    /// <summary>Define > Foundation Assemblies: Update makes the objects again from the property as it is now, another rotation too; Delete takes
    /// the objects with it, Unlink leaves them.</summary>
    private static JsonNode FoundationAssembly(StructuralModel m, JsonElement a)
    {
        var (name, action) = (a.Need("name"), a.Need("action"));
        var place = SapFoundationAssemblies.Of(m).FindIndex(r => r["Name"] == name);
        if (place < 0) throw new ToolInputException($"There is no foundation assembly '{name}'.");
        var row = SapFoundationAssemblies.Of(m)[place];
        switch (action)
        {
            case "rename": SapFoundationAssemblies.Rename(m, name, a.Need("to")); break;
            case "unlink": SapFoundationAssemblies.Unlink(m, name); break;
            case "delete": SapFoundations.Take(m, SapFoundationAssemblies.Delete(m, name)); break;
            case "update":
                var prop = SapFoundations.Properties(m).Find(r => r["Name"] == row["Property"]) ?? throw new ToolInputException($"There is no foundation property '{row["Property"]}' any more.");
                double lm = ModelUnits.LengthM(m.Units.Length) ?? 1, fk = ModelUnits.ForceKn(m.Units.Force) ?? 1;
                double V(string k) => double.TryParse(prop.GetValueOrDefault(k), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v / lm : 0;
                var ks = double.Parse((prop.GetValueOrDefault("Layers") ?? "").Split(';')[0].Split(',')[1], System.Globalization.CultureInfo.InvariantCulture) / fk * lm * lm * lm;
                var at = SapFoundationAssemblies.At(m, name);
                var turn = a.Number("rotation", double.Parse(row["Rotation"], System.Globalization.CultureInfo.InvariantCulture));
                var bare = SapFoundationAssemblies.Delete(m, name);
                var (now, _) = row["Type"] == "Combined Footing"
                    ? SapFoundations.DrawStrip(bare, at, new SapFoundations.Strip(prop["Material"], V("Ly"), V("L1"), V("L2"), V("T"), V("MeshSize"), ks), row["Property"])
                    : SapFoundations.DrawIsolated(bare, at, new SapFoundations.Isolated(prop["Material"], V("Lx"), V("Ly"), V("T"), V("MeshSize"), ks), turn, row["Property"]);
                SapFoundationAssemblies.TakesPlace(now, name, place);
                SapFoundations.Take(m, now);
                break;
            default: throw new ToolInputException("action is rename, update, unlink or delete.");
        }
        return new JsonObject { ["assembly"] = name, ["done"] = action, ["assemblies"] = SapFoundationAssemblies.Of(m).Count };
    }

    private static JsonNode SapFoundationProperties(JsonElement a, ICsiLink e)
    {
        var link = SapEngine(e, "Define > Foundation Properties");
        if (a.TryGetProperty("assembly", out var assembly)) return Core(() => link.Edit(m => FoundationAssembly(m, assembly)));
        JsonNode List(StructuralModel m) => new JsonObject { ["assemblies"] = new JsonArray(SapFoundationAssemblies.Of(m).Select(r => (JsonNode)new JsonObject(r.Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)JsonValue.Create(kv.Value.Replace('\t', ',')))))).ToArray()), ["properties"] = new JsonArray(SapFoundations.Properties(m).Select(r => (JsonNode)new JsonObject(r.Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)JsonValue.Create(kv.Value))))).ToArray()) };
        var del = a.Text("delete");
        if (!a.TryGetProperty("set", out var set) && del.Length == 0) return List(link.Model);
        // A model opened from a .SDB is saved straight into it (in 0.4.115 these properties were lost there with no word,
        // the every-command test on P01 and Model-B). The save writes a new property and a delete as SAP2000 26.3 saved
        // them (SdbEdits.Foundations, sap2000-objects part 3); what those saves do not show is refused here, named.
        var sdb = link.Model.OpenedFrom?.Path is { } opened && System.IO.Path.GetExtension(opened).Equals(".sdb", StringComparison.OrdinalIgnoreCase) ? System.IO.Path.GetFileName(opened) : null;
        return Core(() => link.Edit(m =>
        {
            var rows = (m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase)).TryGetValue(SapFoundations.PropertyTable, out var have) ? have : m.DefinitionTables[SapFoundations.PropertyTable] = [];
            if (del.Length > 0) { if (rows.RemoveAll(r => r.GetValueOrDefault("Name") == del) == 0) throw new ToolInputException($"There is no foundation property '{del}'."); return List(m); }
            if (set.ValueKind != JsonValueKind.Object) throw new ToolInputException("set is the property's values: {name, type, ...}.");
            var type = set.Text("type", "Isolated Footing");
            if (!SapFoundations.PropertyTypes.Contains(type)) throw new ToolInputException($"The foundation types are {string.Join(", ", SapFoundations.PropertyTypes)}.");
            var row = SapFoundations.Default(type);
            var name = set.Text("name", row["Name"]).Trim();
            if (name.Length == 0) throw new ToolInputException("Give the property a name.");
            row["Name"] = name;
            static string N(double v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            foreach (var (key, field) in new[] { ("lx", "Lx"), ("ly", "Ly"), ("l1", "L1"), ("l2", "L2"), ("t", "T"), ("mesh_size", "MeshSize"), ("soil_cover", "SoilCover"),
                ("ox", "Ox"), ("oy", "Oy"), ("nx", "Nx"), ("ny", "Ny"), ("d", "D"), ("h", "H"), ("sx", "Sx"), ("sy", "Sy"), ("ax", "Ax"), ("ay", "Ay"), ("wall_t", "WallT"), ("db", "Db"), ("hb", "Hb") })
                if (set.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number)
                {
                    if (!row.ContainsKey(field)) continue;
                    var x = v.GetDouble();
                    if (!(x > 0) && field is not ("L1" or "L2" or "SoilCover" or "Ox" or "Oy" or "Ax" or "Ay" or "Hb")) throw new ToolInputException($"{field} is more than 0.");
                    if (field is "Nx" or "Ny" && x != Math.Round(x)) throw new ToolInputException($"{field} is a whole number of piles.");
                    row[field] = N(x);
                }
            if (set.Text("material").Length > 0) row["Material"] = set.Text("material");
            if (set.Text("pile_material").Length > 0 && row.ContainsKey("PileMaterial")) row["PileMaterial"] = set.Text("pile_material");
            if (set.Text("hollow").Length > 0 && row.ContainsKey("Hollow")) { row["Hollow"] = set.Text("hollow").Equals("False", StringComparison.OrdinalIgnoreCase) ? "False" : "True"; if (row["Hollow"] == "False") row.Remove("WallT"); }
            if (set.Text("end_spring").Length > 0 && row.ContainsKey("EndSpring"))
            {
                var ends = set.Text("end_spring").Split(';');
                if (ends.Length != 6 || ends.Any(x => x is not ("Fixed" or "Free") && !(double.TryParse(x, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var k) && k >= 0)))
                    throw new ToolInputException("end_spring is six words for Ux;Uy;Uz;Rx;Ry;Rz, each Fixed, Free or a stiffness.");
                row["EndSpring"] = string.Join(";", ends);
            }
            if (set.TryGetProperty("layers", out var ls) && ls.ValueKind == JsonValueKind.Array)
            {
                var layers = ls.EnumerateArray().Select(l => l.EnumerateArray().Select(x => x.GetDouble()).ToArray()).ToList();
                if (layers.Count == 0 || layers.Any(l => l.Length != 3 || !(l[0] > 0) || !(l[1] > 0))) throw new ToolInputException("Each soil layer is [thickness, Ks, shear factor], with a thickness and Ks more than 0.");
                row["Layers"] = string.Join(";", layers.Select(l => string.Join(",", l.Select(N))));
            }
            var was = a.Text("was", name);
            var at = rows.FindIndex(r => r.GetValueOrDefault("Name") == was);
            if (was != name && rows.Any(r => r.GetValueOrDefault("Name") == name)) throw new ToolInputException($"There is a foundation property '{name}' already.");
            if (sdb is not null)
            {
                if (at >= 0) throw new ToolInputException($"Foundation property '{was}' is not changed in {sdb}: no SAP2000 26.3 save shows a foundation property changed (sap2000-objects part 3 only adds them). Delete it and add it again, or change it in SAP2000.");
                if (CsiProMax.ProgramFiles.SdbEdits.FoundationRefusal(row) is { } why) throw new ToolInputException($"Not written into {sdb}: {why}. Define it in SAP2000 (Define > Foundation Properties), or give the footing's sizes to draw_sap_foundation itself.");
            }
            if (at >= 0) rows[at] = row; else rows.Add(row);
            return List(m);
        }));
    }

    private static JsonNode ExtrudeAlongPath(JsonElement a, ICsiLink e)
    {
        var link = SapEngine(e, "Extrude along a path");
        var path = Path(a);
        var section = a.Text("section");
        if (section.Length == 0) throw new ToolInputException("Give the section of the objects made.");
        var lines = a.Text("what") == "lines";
        var from = Triples(a, lines ? "lines" : "points", lines ? 6 : 3);
        if (from.Count == 0) throw new ToolInputException(lines ? "Give the lines, each [x1, y1, z1, x2, y2, z2]." : "Give the points, each [x, y, z].");
        return Core(() => link.Edit(m =>
        {
            var (now, made) = lines
                ? SapPathExtrude.Areas(m, from.Select(l => (new[] { l[0], l[1], l[2] }, new[] { l[3], l[4], l[5] })).ToList(), path, section)
                : SapPathExtrude.Frames(m, from, path, section);
            SapFoundations.Take(m, now);
            return (JsonNode)new JsonObject { [lines ? "areas" : "frames"] = made };
        }));
    }

    private static JsonNode ExtrudeAreasToSolids(JsonElement a, ICsiLink e)
    {
        var link = e as OfflineEtabs ?? throw new ToolInputException("This is the Engine's Extrude Areas to Solids; in a live SAP2000 use its own Edit > Extrude > Extrude Areas to Solids, or draw each solid by its corners with draw_sap_object.");
        var names = a.Texts("areas");
        if (names.Count == 0) throw new ToolInputException("Give the areas, as label@story.");
        var all = Physical.Areas(link.Model).ToList();
        var corners = new List<(string Name, double[][] Corners)>();
        foreach (var n in names)
        {
            var at = n.LastIndexOf('@');
            var area = at > 0 ? all.Find(x => x.Label == n[..at] && x.Story == n[(at + 1)..]) : null;
            if (area is null) throw new ToolInputException($"There is no area {n} (give label@story).");
            corners.Add((n, area.Corners.Select(c => new[] { c.X, c.Y, c.Z }).ToArray()));
        }
        var property = a.Text("property");
        if (property.Length == 0) property = SapOtherObjects.Properties(link.Model, "solid").FirstOrDefault() ?? "";
        var mode = a.Text("mode", "linear");
        var radial = mode == "radial";
        var number = a.Whole("number", 1);
        var made = Core(() => link.Edit(m =>
        {
            var middle = SapPathExtrude.Middle(corners.SelectMany(c => c.Corners));
            var solids = new JsonArray();
            foreach (var (_, c) in corners)
                foreach (var s in radial
                    ? SapOtherObjects.ExtrudeRadial(c, a.Text("axis", "Z"), a.Number("cx", 0), a.Number("cy", 0), a.Number("cz", 0), a.Number("angle", 0), number, a.Number("total_rise", 0))
                    : mode == "path"
                    ? SapPathExtrude.Solids(c, Path(a), middle)
                    : mode == "normal"
                    ? SapOtherObjects.ExtrudeNormal(c, a.Number("plus_thickness", 0.125), a.Whole("plus_number", 1), a.Number("minus_thickness", 0.125), a.Whole("minus_number", 1))
                    : SapOtherObjects.ExtrudeLinear(c, a.Number("dx", 0), a.Number("dy", 0), a.Number("dz", 0), number))
                {
                    var solid = SapOtherObjects.Draw(m, "solid", s, property);
                    // SAP2000 constrains an extruded solid's edges (Solid Edge Constraint Assignments: Constrained=Yes, from its
                    // extrude on Ahmed's PC 2026-12-04); a solid drawn by its corners has no such row.
                    SapOtherObjects.Set(m, "solid", [solid], new Dictionary<string, List<Dictionary<string, string>>> { ["Solid Edge Constraint Assignments"] = [new() { ["Constrained"] = "Yes" }] });
                    solids.Add(solid);
                }
            return (JsonNode)new JsonObject { ["solids"] = solids, ["property"] = property };
        }));
        if (a.Flag("delete_source"))
            foreach (var (n, _) in corners) Core(() => { link.Delete("area", n); return 0; });
        made["deleted_source"] = a.Flag("delete_source") ? corners.Count : 0;
        return made;
    }

    /// <summary>The four-sided areas named label@story, with their corners and their section's thickness.</summary>
    private static List<(string Name, double[][] Corners, double? Thickness)> SapAreas(OfflineEtabs link, IReadOnlyList<string> names)
    {
        if (names.Count == 0) throw new ToolInputException("Give the areas, as label@story.");
        var all = Physical.Areas(link.Model).ToList();
        return names.Select(n =>
        {
            var at = n.LastIndexOf('@');
            var area = at > 0 ? all.Find(x => x.Label == n[..at] && x.Story == n[(at + 1)..]) : null;
            if (area is null) throw new ToolInputException($"There is no area {n} (give label@story).");
            return (n, area.Corners.Select(c => new[] { c.X, c.Y, c.Z }).ToArray(), link.Model.ShellSections.Find(x => x.Name == area.Section)?.Thickness);
        }).ToList();
    }

    private static string SolidProperty(OfflineEtabs link, JsonElement a)
    {
        var property = a.Text("property");
        return property.Length > 0 ? property : SapOtherObjects.Properties(link.Model, "solid").FirstOrDefault() ?? "";
    }

    private static JsonArray DrawSolids(StructuralModel m, IEnumerable<double[][]> solids, string property, bool constrained)
    {
        var made = new JsonArray();
        foreach (var s in solids)
        {
            var solid = SapOtherObjects.Draw(m, "solid", s, property);
            if (constrained) SapOtherObjects.Set(m, "solid", [solid], new Dictionary<string, List<Dictionary<string, string>>> { ["Solid Edge Constraint Assignments"] = [new() { ["Constrained"] = "Yes" }] });
            made.Add(solid);
        }
        return made;
    }

    private static JsonNode ConvertAreasToSolids(JsonElement a, ICsiLink e)
    {
        var link = e as OfflineEtabs ?? throw new ToolInputException("This is the Engine's Convert Areas To Solids; in a live SAP2000 use its own Edit > Extrude > Convert Areas To Solids.");
        var areas = SapAreas(link, a.Texts("areas"));
        if (areas.Find(x => x.Thickness is not > 0) is { Name: { } thin }) throw new ToolInputException($"Area {thin}'s section has no thickness to make solids of.");
        var property = SolidProperty(link, a);
        var made = Core(() => link.Edit(m => (JsonNode)new JsonObject { ["solids"] = DrawSolids(m, areas.SelectMany(x => SapOtherObjects.ConvertToSolids(x.Corners, x.Thickness!.Value)), property, true), ["property"] = property }));
        // SAP2000 takes the area off (Ahmed's PC 2026-12-04: area 2 was replaced by solids 4 and 5).
        foreach (var (n, _, _) in areas) Core(() => { link.Delete("area", n); return 0; });
        made["deleted_source"] = areas.Count;
        return made;
    }

    private static JsonNode AddSolidsBetweenAreas(JsonElement a, ICsiLink e)
    {
        var link = e as OfflineEtabs ?? throw new ToolInputException("This is the Engine's Add Solids between Areas; in a live SAP2000 use its own Edit > Extrude > Add Solids between Areas.");
        var areas = SapAreas(link, a.Texts("areas"));
        if (areas.Count != 2) throw new ToolInputException("Select two areas: solids go between them.");
        var property = SolidProperty(link, a);
        var block = "XYZ".IndexOf(a.Text("block").ToUpperInvariant() is { Length: 1 } b ? b : "-", StringComparison.Ordinal);
        if (a.Text("block").Length > 0 && block < 0) throw new ToolInputException("block is X, Y or Z.");
        IReadOnlyList<double[]> one = areas[0].Corners, two = areas[1].Corners;
        if (block >= 0) (one, two) = Core(() => SapOtherObjects.Block(one, two, block));
        else if (a.Flag("best_shape")) two = Core(() => SapOtherObjects.BestPairing(one, two));
        return Core(() => link.Edit(m => (JsonNode)new JsonObject
        {
            ["solids"] = DrawSolids(m, SapOtherObjects.BetweenAreas(one, two, a.Whole("n1", 2), a.Whole("n2", 2), a.Whole("n3", 2)), property, false),
            ["property"] = property,
        }));
    }

    private static JsonNode AddAreasBetweenLines(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var names = a.Texts("frames");
        if (names.Count < 2) throw new ToolInputException("Select two lines or more: an area goes between each and the next.");
        var all = Physical.Frames(link.Model).ToList();
        var lines = names.Select(n =>
        {
            var at = n.LastIndexOf('@');
            return (at > 0 ? all.Find(x => x.Label == n[..at] && x.Story == n[(at + 1)..]) : null) ?? throw new ToolInputException($"There is no frame {n} (give label@story).");
        }).ToList();
        var axis = a.Text("sort", "Y").ToUpperInvariant();
        if (axis is not ("X" or "Y" or "Z")) throw new ToolInputException("sort is X, Y or Z.");
        double Mid(PhysicalFrame f) => axis == "X" ? (f.I.X + f.J.X) / 2 : axis == "Y" ? (f.I.Y + f.J.Y) / 2 : (f.I.Z + f.J.Z) / 2;
        lines = lines.OrderBy(Mid).ToList();
        var section = a.Text("section") is { Length: > 0 } s ? s : link.Model.ShellSections.FirstOrDefault(x => !x.IsWall)?.Name ?? link.Model.ShellSections.FirstOrDefault()?.Name
            ?? throw new ToolInputException("Define an area section first.");
        if (!link.Model.ShellSections.Exists(x => x.Name == section)) throw new ToolInputException($"There is no area section '{section}'.");
        return Core(() => link.Edit(m =>
        {
            var diaphragm = m.NewFloorDiaphragm();
            var made = new JsonArray();
            for (var i = 0; i + 1 < lines.Count; i++)
            {
                var (f, g) = (lines[i], lines[i + 1]);
                // SAP2000 26.3 made area 103 on F1's I and J and F2's J and I (Ahmed's PC 2026-12-04).
                // Two lines drawn in opposite directions: the second is taken the other way round, or the area's sides cross (full test, 2027-01-02).
                var opposite = (f.J.X - f.I.X) * (g.J.X - g.I.X) + (f.J.Y - f.I.Y) * (g.J.Y - g.I.Y) + (f.J.Z - f.I.Z) * (g.J.Z - g.I.Z) < 0;
                var x = m.AddArea(opposite ? [f.I, f.J, g.I, g.J] : [f.I, f.J, g.J, g.I], section, diaphragm, null);
                made.Add(x.Label + "@" + x.Story);
            }
            return (JsonNode)new JsonObject { ["areas"] = made, ["section"] = section };
        }));
    }

    private static JsonNode GeneralReferenceLine(JsonElement a, ICsiLink e)
    {
        var link = e as OfflineEtabs ?? throw new ToolInputException("This is the Engine's Draw/Edit General Reference Line; in a live SAP2000 use its own Draw menu.");
        var name = a.Text("name");
        JsonNode List(StructuralModel m) => new JsonObject { ["lines"] = new JsonArray(SapOtherObjects.ReferenceLines(m).Select(l => (JsonNode)new JsonObject
            { ["name"] = l.Name, ["points"] = new JsonArray(l.Plan.Select(p => (JsonNode)new JsonArray(p[0], p[1])).ToArray()), ["general"] = RowsOf(m, 0, l.Name).FirstOrDefault()?.DeepClone(), ["plan"] = RowsOf(m, 1, l.Name), ["elevation"] = RowsOf(m, 2, l.Name) }).ToArray()) };
        JsonArray RowsOf(StructuralModel m, int table, string line) => new(SapOtherObjects.ReferenceRows(m, SapOtherObjects.ReferenceLineTables[table], line)
            .Select(r => (JsonNode)new JsonObject(r.Where(kv => kv.Key != "GRLName").Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)kv.Value)))).ToArray());
        List<Dictionary<string, string>>? Given(string k) => !a.TryGetProperty(k, out var v) || v.ValueKind != JsonValueKind.Array ? null
            : v.EnumerateArray().Select(r => r.ValueKind == JsonValueKind.Object ? r.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ToString(), StringComparer.OrdinalIgnoreCase) : []).ToList();
        if (name.Length == 0) return List(link.Model);
        var points = a.TryGetProperty("points", out var pts) && pts.ValueKind == JsonValueKind.Array
            ? pts.EnumerateArray().Select(p => p.ValueKind == JsonValueKind.Array ? p.EnumerateArray().Select(v => v.GetDouble()).ToArray() : []).ToList() : [];
        if (a.Text("rename_to") is { Length: > 0 } to) return Core(() => link.Edit(m => { SapOtherObjects.RenameReferenceLine(m, name, to); return List(m); }));
        if (a.Flag("delete")) points = [];
        else if (points.Count < 2) throw new ToolInputException("A general reference line has two points or more, each [x, y].");
        return Core(() => link.Edit(m =>
        {
            SapOtherObjects.SetReferenceLine(m, name, points, a.Text("coord_sys", "GLOBAL"), a.TryGetProperty("max_segment_length", out _) ? a.Number("max_segment_length") : null,
                a.Number("max_angle", 5), a.Text("color", "Magenta"), !a.TryGetProperty("visible", out var v) || v.ValueKind != JsonValueKind.False, Given("curves"), Given("elevation"));
            return List(m);
        }));
    }

    private static JsonNode SwitchSolidFaces(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var names = a.Texts("objects");
        if (names.Count == 0) throw new ToolInputException("Give the solids.");
        var have = SapOtherObjects.List(link.Model).Where(o => o.Kind == "solid").Select(o => o.Name).ToHashSet(StringComparer.Ordinal);
        if (names.FirstOrDefault(n => !have.Contains(n)) is { } missing) throw new ToolInputException($"There is no solid '{missing}' (only a model opened from a SAP2000 file has them).");
        var face = (int)a.Number("face"); var with = (int)a.Number("with");
        if (face is < 1 or > 6 || with is < 1 or > 6) throw new ToolInputException("A solid has faces 1 to 6.");
        var move = !a.TryGetProperty("move", out var mv) || mv.ValueKind != JsonValueKind.False;
        return Core(() => link.Edit(m => { SapOtherObjects.SwitchFaces(m, names, face, with, move); return (JsonNode)new JsonObject { ["switched"] = names.Count }; }));
    }

    private static JsonNode MergeDuplicates(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        List<IReadOnlyList<string>> Groups(string key) => a.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Select(g => g.ValueKind == JsonValueKind.Array ? (IReadOnlyList<string>)g.EnumerateArray().Select(x => x.ToString()).ToList() : throw new ToolInputException($"'{key}' is a list of groups, each a list of label@story.")).ToList() : [];
        var (frames, areas, merge) = (Groups("frames"), Groups("areas"), a.Texts("merge"));
        if (frames.Concat(areas).All(g => g.Count < 2)) throw new ToolInputException("Give the groups of objects on the same points.");
        bool On(string k) => merge.Contains(k);
        // Checked on a copy first: a refusal leaves the model as it was.
        int Do(StructuralModel m) => SapObjectLoads.Merge(m, false, frames, On("point"), On("distributed"), On("mass")) + SapObjectLoads.Merge(m, true, areas, false, false, On("mass"));
        Core(() => Do(ModelFile.FromJson(ModelFile.ToJson(link.Model))));
        return new JsonObject { ["merged"] = link.Edit(Do) };
    }

    private static JsonNode DivideSolids(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var names = a.Texts("objects");
        if (names.Count == 0) throw new ToolInputException("Give the solids.");
        int[] n = [a.Whole("between_2_and_4", 2), a.Whole("between_1_and_3", 2), a.Whole("between_5_and_6", 2)];
        if (n.Any(x => x is < 1 or > 100)) throw new ToolInputException("The numbers of solids are whole numbers from 1 to 100.");
        return Core(() => link.Edit(m => (JsonNode)new JsonObject { ["solids"] = new JsonArray(SapOtherObjects.Divide(m, names, n[0], n[1], n[2]).Select(s => (JsonNode)s).ToArray()) }));
    }

    /// <summary>The tables argument: rows by table name; true and false become Yes and No, as the tables hold them.</summary>
    internal static Dictionary<string, List<Dictionary<string, string>>>? AssignRows(JsonElement a)
    {
        if (!a.TryGetProperty("tables", out var t) || t.ValueKind == JsonValueKind.Null) return null;
        if (t.ValueKind != JsonValueKind.Object) throw new ToolInputException("tables is {table name: [rows]}.");
        var all = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
        foreach (var table in t.EnumerateObject())
        {
            var rows = table.Value.ValueKind switch
            {
                JsonValueKind.Array => table.Value.EnumerateArray().ToList(),
                JsonValueKind.Object => [table.Value],
                _ => throw new ToolInputException($"'{table.Name}' is a list of rows, each {{field: value}}."),
            };
            all[table.Name] = rows.Select(r => r.ValueKind != JsonValueKind.Object ? throw new ToolInputException($"Each row of '{table.Name}' is {{field: value}}.")
                : r.EnumerateObject().ToDictionary(f => f.Name, f => f.Value.ValueKind switch
                {
                    JsonValueKind.True => "Yes", JsonValueKind.False => "No", JsonValueKind.String => f.Value.GetString()!, JsonValueKind.Null => "",
                    _ => f.Value.GetRawText(),
                }, StringComparer.Ordinal)).ToList();
        }
        return all;
    }

    private static readonly string[] Dofs = ["UX", "UY", "UZ", "RX", "RY", "RZ"];

    private static JsonNode AssignJoints(JsonElement a, ICsiLink e)
    {
        var link = Offline(e);
        var m0 = link.Model;
        var objects = Objects(a, (p, s) => m0.Point(p) is not null && m0.StoryIndex(s) >= 0, "joint");
        List<string>? restraint = Has(a, "restraint") ? a.Texts("restraint").Select(x => x.ToUpperInvariant()).ToList() : null;
        if (restraint?.FirstOrDefault(r => !Dofs.Contains(r)) is { } bad) throw new ToolInputException($"'{bad}' is not one of {string.Join(", ", Dofs)}.");
        var spring = Spring(a, m0, "point");
        var tables = AssignRows(a);
        var unique = UniqueName(a, m0, objects, EdbObjectIds.Kind.Joint);
        bool? special = Has(a, "special") ? a.Flag("special") : null;
        // SAFE has no panel zones: SAFE 20.1's Assign > Joint offers restraints, springs, additional mass and floor meshing
        // only (Ehab's pictures, issue 784, 2026-12-15), so a panel zone row is hidden on a SAFE model (Ahmed 2026-12-21).
        if (m0.Target == ProgramOptions.Safe && tables?.Keys.FirstOrDefault(t => t.Contains("Panel Zone", StringComparison.OrdinalIgnoreCase)) is { } pz)
            throw new ToolInputException($"{StructuralModel.TargetName(ProgramOptions.Safe)} has no panel zones: table '{pz}' is another program's, so it is hidden on a {StructuralModel.TargetName(ProgramOptions.Safe)} model.");
        if (restraint is null && spring is null && tables is null && unique is null && special is null) throw new ToolInputException("Give what to assign: restraint, spring or tables.");
        if (tables is not null) Core(() => { AssignTables.Set(new PointAssign(), tables); return 0; });
        return Core(() => link.Edit(m =>
        {
            foreach (var (point, story) in objects)
            {
                var x = m.PointOn(point, story);
                if (x is null) m.PointAssigns.Add(x = new PointAssign { Point = point, Story = story });
                if (restraint is not null) x.Restraint = restraint.Count == 0 ? null : string.Join(" ", Dofs.Where(restraint.Contains));
                if (spring is not null) PropertyDefs.Put(x.Extra, "SPRINGPROP", spring.Length == 0 ? null : E2k.E2kText.Quote(spring));
                if (tables is not null) AssignTables.Set(x, tables);
                if (unique is not null) x.UniqueName = unique;
                if (special is { } own) { x.Special = own; PropertyDefs.Put(x.Extra, "USERJOINT", own ? "\"Yes\"" : null); }
            }
            return (JsonNode)new JsonObject { ["assigned"] = objects.Count };
        }));
    }

    /// <summary>What the model's objects are called in the program's own file: ETABS's and SAFE's (.EDB, .FDB) unique name and GUID
    /// (SAP2000's label is its name). A file that is gone or cannot be read gives the numbers a new file would have.</summary>
    private static Dictionary<EdbObjectIds.Key, EdbObjectIds.Id> ObjectIds(StructuralModel m)
    {
        var path = m.OpenedFrom?.Path ?? "";
        IReadOnlyDictionary<EdbObjectIds.Key, EdbObjectIds.Id> known = new Dictionary<EdbObjectIds.Key, EdbObjectIds.Id>();
        if (System.IO.Path.GetExtension(path).ToLowerInvariant() is ".edb" or ".fdb" && File.Exists(path))
            try { known = EdbObjectIds.OfFile(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or InvalidOperationException) { return []; }
        return EdbObjectIds.Of(m, known);
    }

    /// <summary>The GUIDs of the model file's links, gauges, slab panels and the like, by the class of the record and the name.</summary>
    internal static IReadOnlyDictionary<string, string> OtherGuids(StructuralModel m)
    {
        var path = m.OpenedFrom?.Path ?? "";
        if (System.IO.Path.GetExtension(path).ToLowerInvariant() is not (".edb" or ".fdb" or ".sdb") || !File.Exists(path)) return new Dictionary<string, string>();
        try { return EdbObjectIds.OthersOfFile(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or InvalidOperationException) { return new Dictionary<string, string>(); }
    }

    /// <summary>The unique name asked for, checked: one object only, and no other of its kind has it.</summary>
    private static string? UniqueName(JsonElement a, StructuralModel m, List<(string, string)> objects, EdbObjectIds.Kind kind)
    {
        if (!Has(a, "unique_name")) return null;
        var name = a.Text("unique_name", "").Trim();
        if (name.Length == 0) throw new ToolInputException("A unique name cannot be empty.");
        if (m.Target == ProgramOptions.Sap2000) throw new ToolInputException($"{StructuralModel.TargetName(m.Target)} has no unique names: an object's label is its name.");
        if (objects is not [var (label, story)]) throw new ToolInputException("A unique name is one object's: give one object.");
        var mine = new EdbObjectIds.Key(kind, label, story);
        if (ObjectIds(m).FirstOrDefault(x => x.Key.Kind == kind && x.Key != mine && x.Value.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { Value: not null } other)
            throw new ToolInputException($"{other.Key.Label} at {other.Key.Story} has the unique name {name} already.");
        return name;
    }

    /// <summary>The words of an object's own lines with their values (CARDINALPOINT TOP, OBJMESHTYPE DEFAULT): what its Information
    /// form shows is read from them, never assumed. A word said more than once (MESHAT) has its values with a comma between.</summary>
    private static JsonObject WordsOf(Assign a)
    {
        var words = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in a.Extra)
            for (var i = 0; i + 1 < line.Count; i += 2)
                words[line[i]] = (words.TryGetValue(line[i], out var had) ? had + "," : "") + E2k.E2kText.Unquote(line[i + 1]);
        return new(words.Select(w => KeyValuePair.Create(w.Key, (JsonNode?)w.Value)));
    }

    // The rows an area's loads make, beside those of its assignments.
    private static JsonNode WithLoads(Dictionary<string, List<Dictionary<string, string>>> loads, JsonNode tables)
    {
        foreach (var (table, rows) in loads) tables[table] = JsonSerializer.SerializeToNode(rows);
        return tables;
    }

    private static JsonNode TablesOf(Assign a) => JsonSerializer.SerializeToNode(AssignTables.Shown(a)) ?? new JsonObject();

    private static JsonObject Numbers_(Dictionary<string, double> d) => new(d.Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)JsonValue.Create(kv.Value))));

    /// <summary>The groups an object is in, for its information window (Assignments > Groups).</summary>
    private static JsonArray GroupsOf(StructuralModel m, string type, string label, string story) =>
        new(GroupDefs.Groups(m).Where(g => g.Members.Contains((type, label, story))).Select(g => (JsonNode)g.Name).ToArray());

    /// <summary>What the Select forms ask of every object of the model. The full answer for each object of a tower took over 5 s, so
    /// Select > Labels > Frame Unique Names opened after that (the window timing run, 2026-12-31).</summary>
    private static JsonNode Brief(StructuralModel m)
    {
        var ids = m.Target == ProgramOptions.Sap2000 ? [] : ObjectIds(m);
        var groups = new Dictionary<(string, string, string), JsonArray>();
        foreach (var g in GroupDefs.Groups(m)) foreach (var k in g.Members) { if (!groups.TryGetValue(k, out var l)) groups[k] = l = []; l.Add((JsonNode)g.Name); }
        var list = new JsonArray();
        void Add(EdbObjectIds.Kind kind, string type, string word, string label, string story, Assign? a)
        {
            var o = new JsonObject { ["object"] = label + "@" + story, ["kind"] = word };
            void Say(string key, string? v) { if (!string.IsNullOrEmpty(v)) o[key] = v; }
            Say("unique_name", ids.GetValueOrDefault(new(kind, label, story))?.Name);
            if (a is not null)
            {
                Say("spring", PropertyDefs.Value(a.Extra, "SPRINGPROP"));
                Say("pier", PropertyDefs.Value(a.Extra, "PIER")?.Trim('"')); Say("spandrel", PropertyDefs.Value(a.Extra, "SPANDREL")?.Trim('"'));
                Say("restraint", (a as PointAssign)?.Restraint);
                if (kind == EdbObjectIds.Kind.Joint && AssignTables.Shown(a) is { Count: > 0 } t && t.Where(x => x.Key.Contains("Panel Zone", StringComparison.OrdinalIgnoreCase)).ToDictionary(x => x.Key, x => x.Value) is { Count: > 0 } zones)
                    o["tables"] = JsonSerializer.SerializeToNode(zones);
            }
            if (groups.TryGetValue((type, label, story), out var gl)) o["groups"] = gl.DeepClone();
            list.Add(o);
        }
        foreach (var l in m.LineAssigns) Add(EdbObjectIds.Kind.Frame, "LINE", "frame", l.Label, l.Story, l);
        foreach (var x in m.AreaAssigns) Add(EdbObjectIds.Kind.Shell, "AREA", "shell", x.Label, x.Story, x);
        var said = new HashSet<(string, string)>();
        foreach (var x in m.PointAssigns) if (said.Add((x.Point, x.Story))) Add(EdbObjectIds.Kind.Joint, "POINT", "joint", x.Point, x.Story, x);
        // The joints with nothing assigned have a name of their own too, and may be in a group.
        foreach (var k in ids.Keys.Where(k => k.Kind == EdbObjectIds.Kind.Joint).Select(k => (k.Label, k.Story)).Concat(groups.Keys.Where(k => k.Item1 == "POINT").Select(k => (k.Item2, k.Item3))))
            if (said.Add(k)) Add(EdbObjectIds.Kind.Joint, "POINT", "joint", k.Item1, k.Item2, null);
        return new JsonObject { ["objects"] = list };
    }

    private static JsonNode Definitions(StructuralModel m, List<string> objects, string kind = "")
    {
        var springs = PropertyDefs.Springs(m);
        var current = ProgramForms.CurrentOverwriteTables(m);
        var o = new JsonObject
        {
            ["program"] = m.Target,
            ["material_types"] = new JsonArray(ProgramOptions.MaterialTypes(m.Target).Select(t => (JsonNode)t).ToArray()),
            ["material_values"] = new JsonArray(PropertyDefs.MaterialValues.Select(v => (JsonNode)new JsonObject { ["key"] = v.Key, ["label"] = v.Label }).ToArray()),
            ["material_texts"] = JsonSerializer.SerializeToNode(PropertyDefs.MaterialTexts),
            ["material_nonlinear"] = new JsonObject(PropertyDefs.MaterialTypes.Select(t => KeyValuePair.Create(t, (JsonNode?)new JsonObject
            {
                ["keys"] = new JsonArray(PropertyDefs.NonlinearKeys(t).Select(k => (JsonNode)k).ToArray()),
                ["defaults"] = JsonSerializer.SerializeToNode(PropertyDefs.NonlinearKeys(t).Length > 0 ? PropertyDefs.NonlinearDefaults(t) : new()),
            }))),
            ["material_tables"] = JsonSerializer.SerializeToNode(ProgramTables.MaterialTablesOf(m.Target)),
            // The design overwrite tables only for the codes the designs have now (each code has its own).
            ["assign_tables"] = new JsonObject(AssignTables.Tables.Where(t => ProgramOptions.HasAssignTable(m.Target, t.Key) && (!ProgramForms.IsOverwrite(t.Key) || current.Contains(t.Key))).Select(t => KeyValuePair.Create(t.Key, (JsonNode?)new JsonObject
            {
                ["starts"] = JsonSerializer.SerializeToNode(m.Target == ProgramOptions.Etabs ? EdbModel.OverwriteStarts(m, t.Key) : []),
                ["kind"] = t.Value.Kind, ["many"] = AssignTables.ManyRows.Contains(t.Key) || AssignTables.IsDesignRows(t.Key) && !ProgramForms.IsOverwrite(t.Key),
                ["fields"] = new JsonArray(t.Value.Fields.Select(f => (JsonNode)new JsonArray(f.Key, f.Label)).ToArray()),
                // A design overwrite picked from a list: the list, as the program has it (2026-12-23).
                ["choices"] = (m.Target == ProgramOptions.Sap2000 ? CsiProMax.ProgramFiles.SapDesign.Choices('O', t.Key) : CsiProMax.ProgramFiles.EdbModel.OverwriteChoices(t.Key)) is { Count: > 0 } picks ? JsonSerializer.SerializeToNode(picks) : null,
                // The kind of number each design overwrite is, by the form's display unit of it (ETABS's overwrites grid, 2026-12-31).
                ["units"] = !ProgramForms.IsOverwrite(t.Key) ? null : new JsonObject(t.Value.Fields.Select(f => (f.Key, Unit: DesignUnits.FieldDim(t.Key, f.Key) is not { } dim ? null
                    : dim == ModelUnits.Dim.Len ? "secLen" : dim == ModelUnits.Dim.Area ? "secArea" : dim == ModelUnits.Dim.Force ? "force" : dim == ModelUnits.Dim.Moment ? "moment" : dim == ModelUnits.Dim.Stress ? "stress" : null)).Where(f => f.Unit is not null).Select(f => KeyValuePair.Create(f.Key, (JsonNode?)f.Unit))),
            }))),
            ["materials"] = new JsonArray(m.Materials.Select(x => (JsonNode)new JsonObject
            {
                ["name"] = x.Name, ["type"] = x.Type, ["grade"] = x.Get("GRADE"),
                ["values"] = new JsonObject(PropertyDefs.MaterialValues.Select(v => v.Key).Concat(PropertyDefs.MaterialNonlinearValues).Where(k => x.Number(k) is not null).Select(k => KeyValuePair.Create(k, (JsonNode?)JsonValue.Create(x.Number(k)!.Value)))),
                ["texts"] = new JsonObject(PropertyDefs.MaterialTexts.Keys.Where(k => x.Get(k) is not null).Select(k => KeyValuePair.Create(k, (JsonNode?)x.Get(k)))),
                ["tables"] = JsonSerializer.SerializeToNode(x.Tables ?? new()),
            }).ToArray()),
            ["shapes"] = new JsonArray(PropertyDefs.Shapes.Where(s => ProgramOptions.HasShape(m.Target, s)).Select(s => (JsonNode)new JsonObject { ["shape"] = s.Name, ["dims"] = new JsonArray(s.Dims.Select(d => (JsonNode)d).ToArray()), ["concrete"] = s.Concrete, ["about"] = s.About }).ToArray()),
            ["frame_sections"] = new JsonArray(m.FrameSections.Select(s => WithLibrary(Library(m, s), new JsonObject
            {
                ["name"] = s.Name, ["shape"] = s.Shape, ["material"] = s.Material,
                ["dims"] = new JsonObject((PropertyDefs.Shape(s.Shape)?.Dims ?? ["D", "B"]).Where(d => s.Number(d) is not null).Select(d => KeyValuePair.Create(d, (JsonNode?)JsonValue.Create(s.Number(d)!.Value)))),
                ["modifiers"] = Numbers_(PropertyDefs.Modifiers(s.Lines, PropertyDefs.FrameModifiers)),
                ["extras"] = new JsonObject(PropertyDefs.FrameExtras(s).Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)kv.Value))),
                ["sd_lines"] = s.Shape == "SD Section" ? new JsonArray(SectionDesigner.Lines(m, s.Name).Select(l => (JsonNode)string.Join(" ", l)).ToArray()) : null,
                ["rows"] = FrameTableShapes.Is(s.Shape) && s.Tables is not null && s.Tables.TryGetValue(s.Shape, out var fr) && fr.Count > 1 ? JsonSerializer.SerializeToNode(fr) : null,
            })).ToArray()),
            ["frame_extra_fields"] = new JsonObject(PropertyDefs.Shapes.Select(x => x.Name).Concat(FrameTableShapes.All.Keys).Select(x => KeyValuePair.Create(x, (JsonNode?)new JsonArray(PropertyDefs.FrameExtraFields(x).Select(f => (JsonNode)f).ToArray())))),
            ["shell_sections"] = new JsonArray(m.ShellSections.Select(s => (JsonNode)new JsonObject
            {
                ["name"] = s.Name, ["wall"] = s.IsWall, ["material"] = s.Material, ["thickness"] = s.Thickness,
                ["deck"] = s.IsDeck ? new JsonObject
                {
                    ["deck_type"] = s.Get("DECKTYPE") == "SolidSlab" ? "Solid Slab" : s.Get("DECKTYPE"), ["slab_material"] = s.Get("CONCMATERIAL"), ["deck_material"] = s.Get("DECKMATERIAL"), ["slab_depth"] = s.Number("DECKSLABDEPTH"),
                    ["rib_depth"] = s.Number("DECKRIBDEPTH"), ["rib_width_top"] = s.Number("DECKRIBWIDTHTOP"), ["rib_width_bottom"] = s.Number("DECKRIBWIDTHBOTTOM"), ["rib_spacing"] = s.Number("DECKRIBSPACING"),
                    ["shear_thickness"] = s.Number("DECKSHEARTHICKNESS"), ["unit_weight"] = s.Number("DECKUNITWEIGHT"), ["stud_diameter"] = s.Number("SHEARSTUDDIAM"), ["stud_height"] = s.Number("SHEARSTUDHEIGHT"), ["stud_fu"] = s.Number("SHEARSTUDFU"),
                } : null,
                ["slab_type"] = s.Get("SLABTYPE"), ["modeling"] = s.Get("MODELINGTYPE"), ["one_way"] = s.Get("ONEWAYLOADDIST") == "Yes",
                ["composite"] = s.Get("MODELINGTYPE") == "Composite" ? new JsonObject
                {
                    ["concrete"] = s.Get("CONCMATERIALCOMP"), ["steel"] = s.Get("STEELMATERIALCOMP"), ["length"] = s.Number("WALLLENGTH"), ["total_thick"] = s.Number("TOTALTHICK"), ["plate_thick"] = s.Number("PLATETHICK"),
                    ["flange_thick"] = s.Number("FLANGEPLATETHICK"), ["tie_diameter"] = s.Number("TIEBARDIAMETER"), ["tie_spacing"] = s.Number("TIEBARSPACING"),
                    ["in_plane"] = s.Number("CSTIFFNESSMODIFIER1"), ["out_of_plane"] = s.Number("CSTIFFNESSMODIFIER2"), ["spandrel"] = s.Get("ISPANDREL") == "Yes",
                } : null,
                ["overall_depth"] = s.Number("OVERALLDEPTH"), ["rib_width_top"] = s.Number("SLABRIBWIDTHTOP"), ["rib_width_bottom"] = s.Number("SLABRIBWIDTHBOTTOM"),
                ["rib_spacing"] = s.Number("SLABRIBSPACING") ?? s.Number("SLABRIBSPACING1"), ["rib_spacing_2"] = s.Number("SLABRIBSPACING2"), ["rib_direction"] = s.Number("SLABRIBPARALLELTOAXIS"),
                ["modifiers"] = Numbers_(PropertyDefs.Modifiers(s.Lines, PropertyDefs.ShellModifiers)),
                ["extras"] = new JsonObject(PropertyDefs.ShellExtras(s).Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)kv.Value))),
            }).ToArray()),
            ["shell_extra_fields"] = new JsonObject { ["slab"] = new JsonArray(PropertyDefs.ShellExtraFields(false).Select(f => (JsonNode)f).ToArray()), ["wall"] = new JsonArray(PropertyDefs.ShellExtraFields(true).Select(f => (JsonNode)f).ToArray()) },
            ["slab_types"] = new JsonArray(ProgramOptions.SlabTypes(m.Target).Select(t => (JsonNode)t).ToArray()),
            ["modeling_types"] = new JsonArray(ProgramOptions.ModelingTypes(m.Target).Select(t => (JsonNode)t).ToArray()),
            ["frame_modifiers"] = new JsonArray(PropertyDefs.FrameModifiers.Select(t => (JsonNode)t).ToArray()),
            ["shell_modifiers"] = new JsonArray(PropertyDefs.ShellModifiers.Select(t => (JsonNode)t).ToArray()),
            ["hinge_dofs"] = new JsonArray(PropertyDefs.HingeDofs.Select(t => (JsonNode)t).ToArray()),
            ["link_types"] = new JsonArray(PropertyDefs.LinkTypes.Select(t => (JsonNode)t).ToArray()),
            ["links"] = new JsonArray(PropertyDefs.Links(m).Select(l => (JsonNode)new JsonObject
            {
                ["name"] = l.Name, ["type"] = l.Type, ["says_more"] = PropertyDefs.LinkSaysMore(m, l.Name), ["extras"] = new JsonObject(StructureExtras.Get(m, StructureExtras.LinkTable(l.Type), l.Name).Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)kv.Value))),
                ["dofs"] = new JsonObject(l.Dofs.Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)new JsonObject { ["stiffness"] = kv.Value.Stiff, ["damping"] = kv.Value.Damp }))),
            }).ToArray()),
            ["springs"] = new JsonArray(springs.Select(s => (JsonNode)new JsonObject
            {
                ["kind"] = s.Kind, ["name"] = s.Name, ["values"] = Numbers_(s.Values), ["used_by"] = PropertyDefs.SpringUsers(m, s.Kind, s.Name).Count(),
                ["extras"] = new JsonObject(StructureExtras.Get(m, StructureExtras.SpringTable(s.Kind), s.Name).Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)kv.Value))),
            }).ToArray()),
        };
        if (objects.Count > 0)
        {
            var list = new JsonArray();
            var ids = m.Target == ProgramOptions.Sap2000 ? [] : ObjectIds(m);
            var sap = m.Target == ProgramOptions.Sap2000 ? OtherGuids(m) : null;
            // SAP2000's own name of a joint, by its place in the file: the Engine numbers joints by their place in plan (2026-12-31).
            var filed = sap is null ? [] : SapOtherObjects.Joints(m);
            string SapJoint(string point, string story)
            {
                if (filed.Count == 0 || m.Point(point) is not { } p || m.StoryIndex(story) is not (>= 0 and var level)) return "";
                return SapOtherObjects.FileJointAt(filed, [p.X, p.Y, m.Elevation(level) - p.Below], 1e-4) ?? "";
            }
            // The object's own name and GUID, its words, and the names of the joints it stands on, for its Information form.
            JsonObject With(JsonObject o, EdbObjectIds.Kind kind, string label, string story, Assign? own)
            {
                var id = ids.GetValueOrDefault(new(kind, label, story));
                var joint = sap is not null && kind == EdbObjectIds.Kind.Joint ? SapJoint(label, story) : "";
                o["unique_name"] = sap is null ? id?.Name ?? "" : joint;
                if (joint.Length > 0) label = joint;
                o["guid"] = sap is null ? id?.Guid ?? "" : sap.GetValueOrDefault((kind == EdbObjectIds.Kind.Frame ? "S_LINEOBJECTS|" : kind == EdbObjectIds.Kind.Shell ? "S_AREAOBJECTS|" : "S_POINTOBJECTS|") + label, "");
                if (kind == EdbObjectIds.Kind.Joint) o["special"] = (own as PointAssign)?.Special ?? (id?.Special == true || own is not null && PropertyDefs.Value(own.Extra, "USERJOINT") is not null);
                o["words"] = own is null ? new JsonObject() : WordsOf(own);
                if (own is not null && kind != EdbObjectIds.Kind.Joint)
                {
                    // What the program itself worked out for the object's design, for its overwrites form (from the .EDB last read).
                    if (own is LineAssign or AreaAssign && id?.Guid is { Length: > 0 } guid && m.Target == ProgramOptions.Etabs)
                        o["designed"] = new JsonObject(current.Where(t => t.Contains("Overwrites - ", StringComparison.Ordinal)).Select(t => KeyValuePair.Create(t, (JsonNode?)JsonSerializer.SerializeToNode(EdbModel.DesignedValues(guid, (own as LineAssign)?.Section ?? (own as AreaAssign)?.Section, t)))).Where(x => ((JsonObject)x.Value!).Count > 0));
                    string? chosen = m.Target == ProgramOptions.Etabs && own is LineAssign its ? DesignChoices.ProcedureOf(its) : null;
                    // Its automatic end offsets (shares of its length) and the rebar ratio of its design, as ETABS keeps them in that .EDB. // ETABS itself
                    if (m.Target == ProgramOptions.Etabs && id?.Guid is { Length: > 0 } of && EdbModel.WorkedOut(of, (own as LineAssign)?.Section ?? (own as AreaAssign)?.Section) is var (endI, endJ, rebar, procedure, size))
                    {
                        var kept = new JsonObject { ["rebar_ratio"] = rebar };
                        if (endI is { } atI && endJ is { } atJ) (kept["offset_i"], kept["offset_j"]) = (atI, atJ);
                        if (size is not null) kept["size"] = size; // of an auto select list, the size in use (COMP1's B19, 2027-01-02)
                        o["worked_out"] = kept;
                        chosen ??= procedure;
                    }
                    if (chosen is not null) o["procedure"] = chosen; // the user's, else the one the program gave it in that .EDB
                    o["joints"] = new JsonObject(EdbObjectIds.JointsOf(m, own).Distinct().Select(j => KeyValuePair.Create(j.Point + "@" + j.Story, (JsonNode?)(sap is not null ? SapJoint(j.Point, j.Story) : ids.GetValueOrDefault(new(EdbObjectIds.Kind.Joint, j.Point, j.Story))?.Name ?? ""))));
                }
                return o;
            }
            foreach (var x in objects)
            {
                var at = x.LastIndexOf('@'); if (at <= 0) continue;
                var (label, story) = (x[..at], x[(at + 1)..]);
                // SAP2000 numbers frames, areas and joints each on their own: without the kind, area 4 was answered with frame 4 (2026-12-31).
                if (kind is "" or "frame" && m.LineOn(label, story) is { } l)
                {
                    var (i, j) = PropertyDefs.ReleasesOf(l);
                    list.Add(With(new JsonObject
                    {
                        ["object"] = x, ["kind"] = "frame", ["section"] = l.Section, ["loads"] = m.LineLoads.Count(q => q.Object == label && q.Story == story),
                        ["release_i"] = new JsonArray(i.Select(r => (JsonNode)r).ToArray()), ["release_j"] = new JsonArray(j.Select(r => (JsonNode)r).ToArray()),
                        ["partial_fixity"] = new JsonObject(PropertyDefs.PartialFixity(l).Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)kv.Value))),
                        ["angle"] = double.TryParse(PropertyDefs.Value(l.Extra, "ANG"), System.Globalization.CultureInfo.InvariantCulture, out var ang) ? ang : 0,
                        ["cardinal"] = int.TryParse(PropertyDefs.Value(l.Extra, "CARDINALPT"), out var c) ? c : 10,
                        ["offset_i"] = Num(PropertyDefs.Value(l.Extra, "LENGTHOFFI")), ["offset_j"] = Num(PropertyDefs.Value(l.Extra, "LENGTHOFFJ")), ["rigid_zone"] = Num(PropertyDefs.Value(l.Extra, "RIGIDZONE")),
                        ["offset_user"] = PropertyDefs.Value(l.Extra, "LENGTHOFFI") is not null || PropertyDefs.Value(l.Extra, "LENGTHOFFJ") is not null,
                        ["modifiers"] = Numbers_(PropertyDefs.Modifiers(l.Extra, PropertyDefs.FrameModifiers)), ["spring"] = PropertyDefs.Value(l.Extra, "SPRINGPROP") ?? "",
                        ["hinges"] = new JsonArray(PropertyDefs.HingesOf(m, label, story).Select(h => (JsonNode)new JsonObject { ["at"] = h.At, ["dof"] = h.Dof }).ToArray()),
                        ["hinge_lines"] = new JsonArray(PropertyDefs.HingeLinesOf(m, label, story).Select(x => (JsonNode)x).ToArray()),
                        ["pier"] = PropertyDefs.Value(l.Extra, "PIER")?.Trim('"') ?? "", ["spandrel"] = PropertyDefs.Value(l.Extra, "SPANDREL")?.Trim('"') ?? "", ["groups"] = GroupsOf(m, "LINE", label, story),
                        ["tables"] = TablesOf(l),
                    }, EdbObjectIds.Kind.Frame, label, story, l));
                }
                else if (kind is "" or "area" && m.AreaOn(label, story) is { } ar)
                    list.Add(With(new JsonObject
                    {
                        ["object"] = x, ["kind"] = "shell", ["section"] = ar.Section, ["modifiers"] = Numbers_(PropertyDefs.Modifiers(ar.Extra, PropertyDefs.ShellModifiers)), ["spring"] = PropertyDefs.Value(ar.Extra, "SPRINGPROP") ?? "",
                        ["diaphragm"] = ar.Diaphragm ?? "", ["opening"] = PropertyDefs.Value(ar.Extra, "OPENING") is { } op && op.Trim('"').Equals("Yes", StringComparison.OrdinalIgnoreCase),
                        ["angle"] = Num(PropertyDefs.Value(ar.Extra, "ANG")), ["mesh"] = PropertyDefs.Value(ar.Extra, "OBJMESHTYPE")?.Trim('"') ?? "",
                        ["pier"] = PropertyDefs.Value(ar.Extra, "PIER")?.Trim('"') ?? "", ["spandrel"] = PropertyDefs.Value(ar.Extra, "SPANDREL")?.Trim('"') ?? "", ["groups"] = GroupsOf(m, "AREA", label, story),
                        ["tables"] = m.Target is "" or "etabs" or "safe" ? WithLoads(SurfaceLoads.Rows(m, ar), TablesOf(ar)) : TablesOf(ar),
                    }, EdbObjectIds.Kind.Shell, label, story, ar));
                else if (kind is "" or "joint" && m.PointOn(label, story) is { } p)
                    list.Add(With(new JsonObject { ["object"] = x, ["kind"] = "joint", ["restraint"] = p.Restraint ?? "", ["spring"] = PropertyDefs.Value(p.Extra, "SPRINGPROP") ?? "", ["diaphragm"] = p.Diaphragm ?? "", ["groups"] = GroupsOf(m, "POINT", label, story), ["tables"] = TablesOf(p) }, EdbObjectIds.Kind.Joint, label, story, p));
                else if (kind is "" or "joint" && m.Point(label) is not null)
                    list.Add(With(new JsonObject { ["object"] = x, ["kind"] = "joint", ["restraint"] = "", ["spring"] = "", ["diaphragm"] = "", ["groups"] = GroupsOf(m, "POINT", label, story), ["tables"] = new JsonObject() }, EdbObjectIds.Kind.Joint, label, story, null));
            }
            o["objects"] = list;
        }
        return o;
    }

    private static double Num(string? s) => double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0;
}
