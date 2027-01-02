using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using static CsiProMax.Assistant.FieldParts;

namespace CsiProMax.Assistant.Sap2000;

/// <summary>
/// The Engine's SAP2000 forms, proved in SAP2000 itself (Ahmed 2026-11-27: every form must work exactly as SAP2000's):
/// in the Modeler's part, values are set as the forms set them (SAP2000's own definition-table rows, through
/// define_table_rows), the .s2k is written, and in the scratch SAP2000 each table is read back from SAP2000's database
/// and every field must hold the value the form set. A form thread adds its tables to <see cref="Forms"/>.
/// </summary>
public static class SapFormRoundTrip
{
    /// <summary>(form, table, definition name, rows): what each form writes, as the form writes it. A link's 01 - General
    /// row (its type) comes before its directions, as the form gives them (0.4.113 SAP2000 report bug 2, Ehab 2026-12-07).</summary>
    public static readonly (string Form, string Table, string Name, Dictionary<string, string>[] Rows)[] Forms =
    [
        ("Link/Support Property Data (Linear)", "Link Property Definitions 01 - General", "CPM-SLLIN",
            [R(("LinkType", "Linear"), ("Mass", "0.5"), ("Weight", "4.9"), ("RotInert1", "0"), ("RotInert2", "0"), ("RotInert3", "0"), ("DefLength", "1"), ("DefArea", "1"), ("PDM2I", "0"), ("PDM2J", "0"), ("PDM3I", "0"), ("PDM3J", "0"))]),
        ("Link/Support Property Data (Linear)", "Link Property Definitions 02 - Linear", "CPM-SLLIN",
            [R(("DOF", "U1"), ("Fixed", "No"), ("TransKE", "1000"), ("TransCE", "5")), R(("DOF", "R3"), ("Fixed", "No"), ("RotKE", "200"), ("RotCE", "0"))]),
        ("Link/Support Property Data (Rubber Isolator)", "Link Property Definitions 01 - General", "CPM-SLRUB",
            [R(("LinkType", "Rubber Isolator"), ("Mass", "0"), ("Weight", "0"), ("DefLength", "1"), ("DefArea", "1"), ("PDM2I", "0"), ("PDM2J", "0"), ("PDM3I", "0"), ("PDM3J", "0"))]),
        ("Link/Support Property Data (Rubber Isolator)", "Link Property Definitions 07 - Rubber Isolator", "CPM-SLRUB",
            [R(("DOF", "U1"), ("Fixed", "No"), ("NonLinear", "No"), ("TransKE", "100000")), R(("DOF", "U2"), ("Fixed", "No"), ("NonLinear", "Yes"), ("TransKE", "1200"), ("TransCE", "0"), ("DJ", "0"), ("TransK", "12000"), ("TransYield", "150"), ("Ratio", "0.1"))]),
        ("Link/Support Property Data (Damper - Exponential)", "Link Property Definitions 01 - General", "CPM-SLDMP",
            [R(("LinkType", "Damper - Exponential"), ("Mass", "0"), ("Weight", "0"), ("DefLength", "1"), ("DefArea", "1"), ("PDM2I", "0.5"), ("PDM2J", "0.5"), ("PDM3I", "0.5"), ("PDM3J", "0.5"))]),
        ("Link/Support Property Data (Damper - Exponential)", "Link Property Definitions 04 - Damper", "CPM-SLDMP",
            [R(("DOF", "U1"), ("Fixed", "No"), ("NonLinear", "Yes"), ("TransKE", "0"), ("TransCE", "0"), ("TransK", "50000"), ("TransC", "300"), ("CExp", "0.5"))]),
        // In SAP2000's own words, as P9's .$2k gives CPM-H9 (pc-captures/sap-forms 2026-12-14).
        ("Frame Hinge Property Data (Moment M3)", "Hinges Def 01 - Overview", "CPM-FH1",
            [R(("AssignHinge", "No"), ("DOFType", "Moment M3"), ("Behavior", "Deformation Controlled"))]),
        ("Frame Hinge Property Data (Moment M3)", "Hinges Def 02 - Noninteracting - Deform Control - General", "CPM-FH1",
            [R(("AssignHinge", "No"), ("DOFType", "Moment M3"), ("Symmetric", "Yes"), ("BeyondE", "To Zero"), ("FDType", "Moment-Rot"), ("UseYldForce", "Yes"), ("UseYldDispl", "Yes"), ("LengthType", "Absolute"), ("SSAbsLen", "1"), ("HysType", "Isotropic"))]),
        ("Frame Hinge Property Data (Moment M3)", "Hinges Def 03 - Noninteracting - Deform Control - Force-Deform", "CPM-FH1",
            [.. new[] { ("-E", "-0.2", "-8"), ("-D", "-0.2", "-6"), ("-C", "-1.25", "-6"), ("-B", "-1", "0"), ("A", "0", "0"), ("B", "1", "0"), ("C", "1.25", "6"), ("D", "0.2", "6"), ("E", "0.2", "8") }
                .Select(p => R(("AssignHinge", "No"), ("DOFType", "Moment M3"), ("FDPoint", p.Item1), ("Force", p.Item2), ("Displ", p.Item3)))]),
        ("Frame Hinge Property Data (Moment M3)", "Hinges Def 04 - Noninteracting - Deform Control - Acceptance", "CPM-FH1",
            [.. new[] { ("IO", "2"), ("LS", "4"), ("CP", "6") }.Select(p => R(("AssignHinge", "No"), ("DOFType", "Moment M3"), ("ACPoint", p.Item1), ("ACPos", p.Item2), ("ACNeg", "-" + p.Item2)))]),
        ("Frequency Dependent Link Property Data", "Link Frequency Dependent Properties 01 - General", "CPM-FD1", [R(("Color", "Cyan"))]),
        ("Frequency Dependent Link Property Data", "Link Frequency Dependent Properties 02 - Details", "CPM-FD1",
            [R(("DOF", "U1"), ("Frequency", "0"), ("TransK", "1000"), ("TransC", "10")), R(("DOF", "U1"), ("Frequency", "5"), ("TransK", "1200"), ("TransC", "12"))]),
        ("Define Pattern Names", "Joint Pattern Definitions", "CPM-JPAT", [R(("Pattern", "CPM-JPAT"))]),
        ("Solid Property Data", "Solid Property Definitions", "CPM-SOLID",
            [R(("Material", "CPM-C35"), ("MatAngleA", "0"), ("MatAngleB", "0"), ("MatAngleC", "0"), ("InComp", "Yes"))]),
        // Auto Selection Sections (pictured Define/frame-sections/auto-select-list.jpg, P5 2026-12-14): its sections first,
        // then its "01 - General" row, as the form writes them; the Modeler's steel pipe and angle (ModelerFieldSteps.Shapes).
        ("Auto Selection Sections", "Frame Section Properties 04 - Auto Select", "CPM-AUTO", [R(("SectionName", "CPM-PIPE")), R(("SectionName", "CPM-ANGLE"))]),
        ("Auto Selection Sections", "Frame Section Properties 01 - General", "CPM-AUTO", [R(("Shape", "Auto Select"), ("AutoType", "Steel"))]),
        ("Shell Section Data (Plate - Thick)", "Area Section Properties", "CPM-PLATE",
            [R(("Material", "CPM-C35"), ("MatAngle", "0"), ("AreaType", "Shell"), ("Type", "Plate-Thick"), ("Thickness", "0.25"), ("BendThick", "0.25"))]),
    ];

    /// <summary>The pattern the Assign > ... Loads forms' rows are set in, so they are found again in SAP2000's tables.</summary>
    public const string LoadPattern = "CPM-ASGL";

    /// <summary>(form, table, object kind, rows): what each Assign > Joint/Frame Loads form sets on one object (assign_sap_loads).</summary>
    public static readonly (string Form, string Table, string Kind, Dictionary<string, string>[] Rows)[] Loads =
    [
        ("Assign Joint Forces", "Joint Loads - Force", "joint", [R(("CoordSys", "GLOBAL"), ("F1", "0"), ("F2", "0"), ("F3", "-12"), ("M1", "0"), ("M2", "0"), ("M3", "1.5"))]),
        ("Assign Joint Ground Displacements", "Joint Loads - Ground Displacement", "joint", [R(("CoordSys", "GLOBAL"), ("U1", "0.002"), ("U2", "0"), ("U3", "0"), ("R1", "0"), ("R2", "0"), ("R3", "0"))]),
        ("Assign Frame Gravity Loads", "Frame Loads - Gravity", "frame", [R(("CoordSys", "GLOBAL"), ("MultiplierX", "0"), ("MultiplierY", "0"), ("MultiplierZ", "-1.2"))]),
        ("Assign Frame Point Loads", "Frame Loads - Point", "frame", [R(("CoordSys", "GLOBAL"), ("Type", "Moment"), ("Dir", "Y"), ("DistType", "RelDist"), ("RelDist", "0.25"), ("Moment", "4"))]),
        ("Assign Frame Distributed Loads", "Frame Loads - Distributed", "frame",
            [R(("CoordSys", "Local"), ("Type", "Force"), ("Dir", "2"), ("DistType", "RelDist"), ("RelDistA", "0.25"), ("RelDistB", "0.75"), ("FOverLA", "2"), ("FOverLB", "6")),
             R(("CoordSys", "GLOBAL"), ("Type", "Moment"), ("Dir", "Z"), ("DistType", "RelDist"), ("RelDistA", "0"), ("RelDistB", "1"), ("MOverLA", "1.5"), ("MOverLB", "1.5"))]),
        ("Assign Frame Temperature Loads", "Frame Loads - Temperature", "frame", [R(("Type", "Temperature"), ("Temp", "25"))]),
        ("Assign Frame Strain Loads", "Frame Loads - Strain", "frame", [R(("Component", "Strain11"), ("Strain", "0.0002"))]),
        ("Assign Frame Deformation Loads", "Frame Loads - Deformation", "frame", [R(("IncludeU1", "Yes"), ("U1", "0.001"))]),
        ("Assign Frame Target Force Loads", "Frame Loads - Target Force", "frame", [R(("IncludeP", "Yes"), ("P", "40"), ("RelLocP", "0.5"))]),
        ("Assign Frame Auto Wind Load (Open Structure) Overwrites", "Overwrites - Auto Wind Loads - Frame", "frame", [R(("LoadByWind", "No"))]),
        ("Assign Area Gravity Loads", "Area Loads - Gravity", "area", [R(("CoordSys", "GLOBAL"), ("MultiplierX", "0"), ("MultiplierY", "0"), ("MultiplierZ", "-1"))]),
        ("Assign Area Uniform Loads", "Area Loads - Uniform", "area", [R(("CoordSys", "GLOBAL"), ("Dir", "Z Projected"), ("UnifLoad", "1.5"))]),
        ("Assign Area Uniform Loads to Frames", "Area Loads - Uniform To Frame", "area", [R(("CoordSys", "GLOBAL"), ("Dir", "Gravity"), ("UnifLoad", "2"), ("DistType", "Two Way"))]),
        ("Assign Area Temperature Loads", "Area Loads - Temperature", "area", [R(("Type", "Temperature"), ("Temp", "15"))]),
    ];

    /// <summary>In the Modeler's part: each Assign > ... Loads form's rows set on a beam or a joint, as the form sets them.</summary>
    public static void DefineLoads(FieldContext ctx)
    {
        if (ctx.Link is not OfflineEtabs off) return;
        var m = off.Model;
        var beam = m.LineAssigns.FirstOrDefault(x => m.Line(x.Label)?.Kind == CsiProMax.Model.LineKind.Beam);
        var joint = beam is not null ? m.Line(beam.Label)?.PointI : null;
        if (beam is null || string.IsNullOrEmpty(joint)) return;
        if (!m.LoadPatterns.Exists(p => p.Name == LoadPattern))
            ctx.Tool("define_load_pattern", new JsonObject { ["name"] = LoadPattern, ["type"] = "Other", ["self_weight"] = 0 }.ToJsonString(), null, "tool define_load_pattern, the pattern of the SAP2000 load forms");
        var area = m.AreaAssigns.FirstOrDefault();
        foreach (var (form, table, kind, rows) in Loads)
        {
            if (kind == "area" && area is null) continue;
            var json = new JsonObject
            {
                ["table"] = table, ["pattern"] = LoadPattern, ["option"] = "replace",
                ["objects"] = new JsonArray(kind == "joint" ? joint + "@" + beam.Story : kind == "area" ? area!.Label + "@" + area.Story : beam.Label + "@" + beam.Story),
                ["rows"] = new JsonArray(rows.Select(r => (JsonNode)new JsonObject(r.Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)kv.Value)))).ToArray()),
            };
            ctx.Tool("assign_sap_loads", json.ToJsonString(), a => FieldContext.Expect(Int(a["objects"]) == 1, $"{table}: set on {a["objects"]} objects"), $"tool assign_sap_loads, SAP2000 form {form}: {table} set as the form sets it");
        }
    }

    /// <summary>In the scratch SAP2000: every load form's row is in SAP2000's table, in its pattern, field by field.</summary>
    public static void CheckLoads(FieldContext ctx)
    {
        var link = ctx.Link;
        foreach (var (form, table, _, rows) in Loads)
            ctx.Step($"SAP2000 form {form}: SAP2000 holds every value the Engine's form set", () =>
            {
                if (!FieldTest.IsLive(link)) throw new FieldSkipException("no CSI program is behind this stand-in, so there is no SAP2000 table to read back");
                TableData? data;
                string? blank;
                try { data = SapReadBack.Read(link, table, out blank); }
                catch (EtabsException ex) { throw new FieldCheckException($"{table}: SAP2000 did not read it back ({ex.Message})"); }
                // No field names read back is said as that, not as a row the form set that SAP2000 does not have (Ehab's SAP2000 24, #802).
                if (data is null) throw new FieldCheckException(blank!);
                // SAP2000 24 writes "Z Proj" where 26.3 writes "Z Projected": the same choice (Ehab's rerun, issue #802, 2026-12-22).
                var older = OlderProgram.IsOlder(link);
                var fields = data.Fields.ToArray();
                var pat = Array.FindIndex(fields, f => f.Equals("LoadPat", StringComparison.OrdinalIgnoreCase));
                var mine = data.Rows.Where(r => pat < 0 || (pat < r.Length && r[pat] == LoadPattern)).ToList();
                var wrong = new List<string>();
                foreach (var want in rows)
                    if (!mine.Any(r => want.All(kv => Array.FindIndex(fields, f => f.Equals(kv.Key, StringComparison.OrdinalIgnoreCase)) is var at && at >= 0 && at < r.Length && OlderProgram.Same(kv.Value, r[at], older))))
                        wrong.Add($"no row with {string.Join(", ", want.Select(kv => kv.Key + "=" + kv.Value))}; SAP2000 has {(mine.Count == 0 ? "none" : string.Join(" | ", mine.Take(3).Select(r => string.Join(", ", fields.Zip(r, (f, v) => f + "=" + v)))))}");
                // None in the pattern: what the read said with it (the rows it gave, the patterns SAP2000 would not show).
                var read = mine.Count == 0 && ComEtabs.LastRead is { } last && last.Contains("'" + table + "'", StringComparison.OrdinalIgnoreCase) ? $" (the read: {last})" : "";
                FieldContext.Expect(wrong.Count == 0, $"{table}: " + string.Join("; ", wrong) + read);
                return $"{rows.Length} row{(rows.Length == 1 ? "" : "s")}, every field the same";
            });
    }

    /// <summary>
    /// (form, the table SAP2000 reads back, assign_shell_data's arguments as the form sends them, what SAP2000 must hold):
    /// SAP2000's Assign > Area forms, set on one area of the field model. {mat} is a concrete material of the model.
    /// </summary>
    // SAP2000's own words, from its table field list (live-bridge/program-tables/sap26-editable-fields.txt) and what
    // SAP2000 24 took or refused in Ehab's field test (issue 802, 2026-12-15): ThickOver/OffsetOver None, Pattern or
    // Object (24 refused "User"); spring Face Bottom, Top or an edge number (24 refused -1); MeshType "Number of
    // Elements" (24 read "Number" back so); edge constraints one row per area with no Edge field.
    public static readonly (string Form, string Table, string Args, Dictionary<string, string> Row)[] AreaAssigns =
    [
        ("Assign Area Stiffness Modifiers", "Area Stiffness Modifiers", """{"modifiers":{"F11MOD":0.5,"F22MOD":0.6,"F12MOD":0.7,"M11MOD":0.25,"M22MOD":0.3,"M12MOD":0.35,"V13MOD":0.8,"V23MOD":0.9,"MMOD":1,"WMOD":1}}""",
            R(("f11", "0.5"), ("f22", "0.6"), ("f12", "0.7"), ("m11", "0.25"), ("m22", "0.3"), ("m12", "0.35"), ("v13", "0.8"), ("v23", "0.9"), ("MassMod", "1"), ("WeightMod", "1"))),
        ("Assign Area Material Overwrites", "Area Section Assignments", """{"tables":{"Area Assignments - Material Overwrites":[{"Material":"{mat}"}]}}""", R(("MatProp", "{mat}"))),
        ("Assign Area Thickness and Joint Offset Overwrites", "Area Overwrites - Thickness", """{"tables":{"Area Overwrites - Thickness":[{"ThickOver":"Object","Thick1":"0.3","Thick2":"0.3","Thick3":"0.35","Thick4":"0.35"}]}}""",
            R(("ThickOver", "Object"), ("Thick1", "0.3"), ("Thick2", "0.3"), ("Thick3", "0.35"), ("Thick4", "0.35"))),
        ("Assign Area Thickness and Joint Offset Overwrites", "Area Overwrites - Joint Offsets", """{"tables":{"Area Overwrites - Joint Offsets":[{"OffsetOver":"Object","Offset1":"0.05","Offset2":"0.05","Offset3":"0","Offset4":"0"}]}}""",
            R(("OffsetOver", "Object"), ("Offset1", "0.05"), ("Offset2", "0.05"), ("Offset3", "0"), ("Offset4", "0"))),
        ("Assign Area Local Axes", "Area Local Axes Assignments 1 - Typical", """{"tables":{"Area Assignments - Local Axes":[{"Angle":"30"}]}}""", R(("Angle", "30"))),
        ("Assign Springs to Area Object Face", "Area Spring Assignments", """{"tables":{"Area Spring Assignments":[{"Type":"Simple","Stiffness":"15.5","SimpleType":"Compression Only","Face":"Bottom","Dir1Type":"Normal To Face","NormalDir":"Inward"}]}}""",
            R(("Type", "Simple"), ("Stiffness", "15.5"), ("SimpleType", "Compression Only"), ("Face", "Bottom"), ("Dir1Type", "Normal To Face"), ("NormalDir", "Inward"))),
        ("Assign Area Mass", "Area Added Mass Assignments", """{"tables":{"Area Assignments - Additional Mass":[{"AddedMass":"0.03"}]}}""", R(("MassPerArea", "0.03"))),
        ("Assign Area Material Temperature", "Area Material Temperatures", """{"tables":{"Area Material Temperatures":[{"Temp":"20"}]}}""", R(("Temp", "20"))),
        ("Assign Automatic Area Mesh", "Area Auto Mesh Assignments", """{"tables":{"Area Auto Mesh Assignments":[{"MeshType":"Number of Elements","Number1":"3","Number2":"2","LocalEdge":"No","LocalFace":"No","SuppEdge":"No","SuppFace":"No","SubMesh":"No"}]}}""",
            R(("MeshType", "Number of Elements"), ("Number1", "3"), ("Number2", "2"))),
        ("Assign Area Edge Constraints", "Area Edge Constraint Assignments", """{"tables":{"Area Edge Constraint Assignments":[{"Constrained":"Yes"}]}}""",
            R(("Constrained", "Yes"))),
        ("Assign Area Rebar Ratio for Creep Analysis", "Area Rebar Ratio For Creep Analysis Assignments", """{"tables":{"Area Rebar Ratio For Creep Analysis Assignments":[{"UserRatio":"0.004"}]}}""", R(("UserRatio", "0.004"))),
    ];

    /// <summary>The area the Assign > Area forms were set on (its SAP2000 name) and the material put in {mat}.</summary>
    private static (string Area, string Material)? areaUsed;

    /// <summary>In the Modeler's part: each Assign > Area form's values set on the last floor area, as the form sets them.</summary>
    public static void AssignAreas(FieldContext ctx)
    {
        if (ctx.Link is not OfflineEtabs modeler) return;
        var m = modeler.Model;
        var floor = m.AreaAssigns.LastOrDefault(x => m.Area(x.Label)?.Kind == CsiProMax.Model.AreaKind.Floor && m.Area(x.Label)?.PointNames.Count == 4);
        var mat = m.Materials.FirstOrDefault(x => x.IsConcrete)?.Name;
        if (floor is null || mat is null) return;
        areaUsed = (CsiProMax.S2k.S2kWriter.Name(floor.Label, floor.Story), mat);
        foreach (var (form, table, args, _) in AreaAssigns)
        {
            var json = JsonNode.Parse(args.Replace("{mat}", mat))!.AsObject();
            json["objects"] = new JsonArray(floor.Label + "@" + floor.Story);
            ctx.Tool("assign_shell_data", json.ToJsonString(), null, $"SAP2000 form {form}: set on area {floor.Label}@{floor.Story} as the form sets it");
        }
        // Assign > Area > Reverse Local 3, twice: corner 1 stays and the others run the other way, then back as they were.
        var corners = m.Area(floor.Label)!.PointNames.ToList();
        var all = m.AreaAssigns.Where(x => x.Label == floor.Label).Select(x => x.Label + "@" + x.Story).ToList();
        var objects = new JsonObject { ["objects"] = new JsonArray(all.Select(x => (JsonNode)x).ToArray()), ["keep"] = "local" }.ToJsonString();
        ctx.Tool("reverse_objects", objects, _ => FieldContext.Expect(m.Area(floor.Label)!.PointNames[1] == corners[^1], "the corners did not run the other way"), "SAP2000 form Assign Area Reverse Local 3 Axis: the corners run the other way");
        ctx.Tool("reverse_objects", objects, _ => FieldContext.Expect(m.Area(floor.Label)!.PointNames.SequenceEqual(corners), "reversing twice did not give the corners back"), "SAP2000 form Assign Area Reverse Local 3 Axis, again: the corners are back");
        // Assign > Cable, Tendon, Solid and Link/Support: the Modeler's model was not opened from a SAP2000 file, so it has
        // none of them; the tools list SAP2000's tables and say no, in words, to objects that are not there.
        ctx.Tool("sap_object_data", "{}", a => FieldContext.Expect(a["tables"]?["Cable Section Assignments"] is not null && a["tables"]?["Link Property Assignments"] is not null,
            "SAP2000's cable and link assignment tables are not listed"), "SAP2000 forms Assign Cable, Tendon, Solid and Link/Support: their tables are listed");
        ctx.Refused("assign_sap_object_data", """{"kind":"cable","objects":["CPM_NO_CABLE"],"tables":{"Cable Section Assignments":[{"CableSect":"CAB1"}]}}""", "There is no cable",
            "SAP2000 form Assign Cable Sections: a cable that is not in the model is refused in words");
        ctx.Refused("switch_solid_faces", """{"objects":["CPM_NO_SOLID"],"face":1,"with":2}""", "There is no solid",
            "SAP2000 form Assign Solid Switch Faces: a solid that is not in the model is refused in words");
        ctx.Refused("divide_solids", """{"objects":["CPM_NO_SOLID"],"between_2_and_4":2}""", "There is no solid",
            "SAP2000 form Edit Solids Divide Solids: a solid that is not in the model is refused in words");
        ctx.Refused("merge_duplicates", """{"frames":[["CPM_NO_FRAME@Base"]]}""", "Give the groups of objects on the same points",
            "SAP2000 form Merge Duplicates: one object alone is refused in words");
    }

    private static Dictionary<string, string> R(params (string Key, string Value)[] fields) => fields.ToDictionary(f => f.Key, f => f.Value, StringComparer.Ordinal);

    /// <summary>In the Modeler's part, before the .s2k is written: each form's values set as the form sets them.</summary>
    public static void Define(FieldContext ctx)
    {
        foreach (var (form, table, name, rows) in Forms)
        {
            // The sections an auto select list names are made first where the model does not hold them, as SAP2000's form
            // lists only sections the model has: on a model saved into ETABS's .EDB after each change, a save that refused
            // the steel pipe and angle by name leaves them out of the model read back, and the list then named none (every-
            // command test on 00-base, 2026-12-17).
            if (table == CsiProMax.Model.DefineTables.SapAutoSelect && ctx.Link is OfflineEtabs off)
                foreach (var section in rows.Select(r => r.GetValueOrDefault("SectionName")).OfType<string>())
                    if (!off.Model.FrameSections.Exists(f => f.Name == section) && ModelerFieldSteps.SteelShape.TryGetValue(section, out var shape))
                        ctx.Tool("define_frame_shape", shape, null, $"SAP2000 form {form}: {section}, a section of the list, made first");
            var json = new JsonObject { ["table"] = table, ["name"] = name, ["rows"] = new JsonArray(rows.Select(r => (JsonNode)new JsonObject(r.Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)kv.Value)))).ToArray()) };
            ctx.Tool("define_table_rows", json.ToJsonString(), a => FieldContext.Expect(Int(a["rows"]) == rows.Length,
                $"{table}: {name} holds {a["rows"]} rows, the form set {rows.Length}"), $"SAP2000 form {form}: {table} set as the form sets it");
        }
    }

    /// <summary>In the scratch SAP2000 that opened the .s2k: every table read back from SAP2000, field by field. On a
    /// SAP2000 older than the 26.3 the forms were copied from, what it has not is named as not in that version, beside
    /// the step that compared all it has (<see cref="OlderOnly"/>).</summary>
    public static void Check(FieldContext ctx)
    {
        var link = ctx.Link;
        foreach (var group in Forms.GroupBy(f => f.Form))
        {
            var step = $"SAP2000 form {group.Key}: SAP2000 holds every value the Engine's form set";
            var absent = new List<string>();
            var older = false;
            ctx.Step(step, () =>
            {
                if (!FieldTest.IsLive(link)) throw new FieldSkipException("no CSI program is behind this stand-in, so there is no SAP2000 table to read back");
                older = OlderProgram.IsOlder(link);
                var wrong = new List<string>();
                foreach (var (_, table, name, rows0) in group)
                {
                    TableData? data;
                    string? blank;
                    try { data = SapReadBack.Read(link, table, out blank); }
                    catch (EtabsException ex) { wrong.Add($"{table}: SAP2000 did not read it back ({ex.Message})"); continue; }
                    // No field names read back is said as that, not as values that differ (Ehab's SAP2000 24, #802).
                    if (data is null) { wrong.Add(blank!); continue; }
                    var fields = data.Fields.ToArray();
                    var (rows, leftOut) = older ? OlderOnly(group, table, rows0) : (rows0, []);
                    absent.AddRange(leftOut.Select(x => $"{table} {name}: {x}"));
                    var key = Array.FindIndex(fields, f => f.Equals(DefineKey(table), StringComparison.OrdinalIgnoreCase));
                    var mine = data.Rows.Where(r => key >= 0 && key < r.Length && r[key] == name).ToList();
                    // SAP2000 24 skips a symmetric hinge's negative points when it reads them and works them out itself: all nine are there to compare
                    // (Ehab's field test, issue #802, 2026-12-21; the two reads of 2026-12-17 had five).
                    if (older && mine.Count == rows0.Length && rows.Length < rows0.Length && leftOut.Count > 0)
                    {
                        rows = rows0;
                        absent.RemoveAll(x => leftOut.Any(l => x.EndsWith(l, StringComparison.Ordinal)));
                    }
                    if (mine.Count != rows.Length) { wrong.Add($"{table}: SAP2000 has {mine.Count} rows for {name}, the form set {rows.Length}"); continue; }
                    for (var i = 0; i < rows.Length; i++)
                        foreach (var (field, value) in rows[i])
                        {
                            var at = Array.FindIndex(fields, f => f.Equals(field, StringComparison.OrdinalIgnoreCase));
                            if (at < 0 && older) { absent.Add($"{table}: field {field}"); continue; }
                            var got = at >= 0 && at < mine[i].Length ? mine[i][at] : null;
                            if (!OlderProgram.Same(value, got, older)) wrong.Add($"{table} {name} row {i + 1} {field}: form {value}, SAP2000 {got ?? "(no field)"}");
                        }
                }
                FieldContext.Expect(wrong.Count == 0, string.Join("; ", wrong.Take(12)) + (wrong.Count > 12 ? $"; and {wrong.Count - 12} more" : ""));
                return $"{group.Count()} tables, every field the same";
            });
            if (older) OlderProgram.Name(ctx, link, step, group.Key, absent);
        }
    }

    /// <summary>
    /// What a SAP2000 older than 26.3 keeps of a form's rows, and what it does not by its own word, each as SAP2000
    /// 24.0.0 (Ultimate) answered Ehab's direct probes (issue #802, 2026-12-17, a new portal model):
    /// <list type="bullet">
    /// <item>a symmetric hinge's negative points: Def 03 read "5 of 9 records", "Hinge property CPM-FH1 is symmetric;
    /// FDPoint 1 is ignored; record skipped" for -E to -B, so only the points A to E are compared;</item>
    /// <item>a Moment-Rot hinge's SSAbsLen: SAP2000 24 read back 0.1 whatever was written (the full row and the row of
    /// four fields alike), so it is not compared there.</item>
    /// </list>
    /// </summary>
    internal static (Dictionary<string, string>[] Rows, List<string> LeftOut) OlderOnly(IEnumerable<(string Form, string Table, string Name, Dictionary<string, string>[] Rows)> form, string table, Dictionary<string, string>[] rows)
    {
        var general = form.FirstOrDefault(f => f.Table.StartsWith("Hinges Def 02", StringComparison.OrdinalIgnoreCase)).Rows?.FirstOrDefault();
        if (general is null) return (rows, []);
        var leftOut = new List<string>();
        if (table.StartsWith("Hinges Def 03", StringComparison.OrdinalIgnoreCase) && general.GetValueOrDefault("Symmetric")?.Equals("Yes", StringComparison.OrdinalIgnoreCase) == true)
        {
            var negative = rows.Where(r => r.GetValueOrDefault("FDPoint")?.StartsWith('-') == true).ToList();
            if (negative.Count > 0)
            {
                leftOut.Add($"the negative points {string.Join(", ", negative.Select(r => r["FDPoint"]))} of a symmetric hinge (it skips them)");
                rows = [.. rows.Except(negative)];
            }
        }
        if (table.StartsWith("Hinges Def 02", StringComparison.OrdinalIgnoreCase) && general.GetValueOrDefault("FDType")?.Equals("Moment-Rot", StringComparison.OrdinalIgnoreCase) == true && general.ContainsKey("SSAbsLen"))
        {
            leftOut.Add($"SSAbsLen {general["SSAbsLen"]} on a Moment-Rot hinge (it keeps 0.1)");
            rows = [.. rows.Select(r => r.Where(kv => kv.Key != "SSAbsLen").ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal))];
        }
        return (rows, leftOut);
    }

    /// <summary>In the scratch SAP2000: each Assign > Area form's table read back for that area, field by field.</summary>
    public static void CheckAssigns(FieldContext ctx)
    {
        var link = ctx.Link;
        if (areaUsed is not { } used) return;
        foreach (var group in AreaAssigns.GroupBy(f => f.Form))
            ctx.Step($"SAP2000 form {group.Key}: SAP2000 holds every value the Engine's form set on area {used.Area}", () =>
            {
                if (!FieldTest.IsLive(link)) throw new FieldSkipException("no CSI program is behind this stand-in, so there is no SAP2000 table to read back");
                var older = OlderProgram.IsOlder(link);
                var wrong = new List<string>();
                foreach (var (_, table, _, row) in group)
                {
                    TableData? data;
                    string? blank;
                    try { data = SapReadBack.Read(link, table, out blank); }
                    catch (EtabsException ex) { wrong.Add($"{table}: SAP2000 did not read it back ({ex.Message})"); continue; }
                    // No field names read back is said as that, not as values that differ (Ehab's SAP2000 24, #802).
                    if (data is null) { wrong.Add(blank!); continue; }
                    var key = Array.FindIndex(data.Fields.ToArray(), f => f.Equals("Area", StringComparison.OrdinalIgnoreCase));
                    var mine = data.Rows.Where(r => key >= 0 && key < r.Length && r[key] == used.Area).ToList();
                    if (mine.Count == 0) { wrong.Add($"{table}: SAP2000 has no row for area {used.Area}"); continue; }
                    // The row of the area that matches best (an edge or face table has several).
                    var first = mine.OrderByDescending(r => row.Count(kv => OlderProgram.Same(kv.Value.Replace("{mat}", used.Material), Array.FindIndex(data.Fields.ToArray(), f => f.Equals(kv.Key, StringComparison.OrdinalIgnoreCase)) is var at && at >= 0 && at < r.Length ? r[at] : null, older))).First();
                    foreach (var (field, value0) in row)
                    {
                        var value = value0.Replace("{mat}", used.Material);
                        var at = Array.FindIndex(data.Fields.ToArray(), f => f.Equals(field, StringComparison.OrdinalIgnoreCase));
                        var got = at >= 0 && at < first.Length ? first[at] : null;
                        if (!OlderProgram.Same(value, got, older)) wrong.Add($"{table} {used.Area} {field}: form {value}, SAP2000 {got ?? "(no field)"}");
                    }
                }
                FieldContext.Expect(wrong.Count == 0, string.Join("; ", wrong.Take(12)) + (wrong.Count > 12 ? $"; and {wrong.Count - 12} more" : ""));
                return $"{group.Count()} tables, every field the same";
            });
    }

    private static string DefineKey(string table) => CsiProMax.Model.DefineTables.Tables.TryGetValue(table, out var f) ? f[0].Key : "Name";
}
