using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Model;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// The Modeler's Define and Assign items that ETABS's .e2k has no place for: SAP2000's joint constraints and moving
/// loads (lanes, vehicles, vehicle classes, moving load cases) and SAFE's hand-drawn design strips. Kept in the .cpm,
/// written into the .s2k (save_s2k) and the .f2k (save_safe_file). Modeler only.
/// </summary>
public static class ExtraTools
{
    private static OfflineEtabs Offline(ICsiLink e) => e as OfflineEtabs
        ?? throw new ToolInputException("This is the Modeler's own Define or Assign item (no CSI program behind it). In a live program, use its own Define menu, or call_api.");

    private const string Del = ""","delete":{"type":"boolean"}""";

    public static IReadOnlyList<Tool> All { get; } =
    [
        new("define_constraint",
            "Adds, changes or deletes a joint constraint (SAP2000 Define > Joint Constraints): Body, Diaphragm, Plate, Rod, Beam, Equal, Local, Weld or Line. axis (X, Y, Z or Auto) is for diaphragm, plate, rod and beam; dofs (UX..RZ, or U1..R3 for local; default all) for body, equal, local and weld; tolerance for weld. Goes into the .s2k.",
            """{"type":"object","required":["name"],"properties":{"name":{"type":"string"},"type":{"type":"string"},"axis":{"type":"string"},"dofs":{"type":"array","items":{"type":"string"}},"tolerance":{"type":"number"},"coord_sys":{"type":"string","description":"The coordinate system of the axis and degrees of freedom; default the one it has, or GLOBAL."},"semi_rigid":{"type":"boolean","description":"Diaphragm: Semi-rigid."},"multi_level":{"type":"boolean","description":"Diaphragm: a different diaphragm constraint for each Z level."}""" + Del + "}}",
            Ask.Changes, (a, e) => SapCore(e, m =>
            {
                var name = a.Need("name");
                if (a.Flag("delete")) { ExtrasDefs.DeleteConstraint(m, name); return new JsonObject { ["deleted"] = name }; }
                var c = ExtrasDefs.SetConstraint(m, name, a.Text("type", "Body"), a.Text("axis"), a.Texts("dofs"), a.Number("tolerance", 0), a.Text("coord_sys") is { Length: > 0 } system ? system : null);
                if (c.Type == "Diaphragm") { c.SemiRigid = a.Flag("semi_rigid"); c.MultiLevel = a.Flag("multi_level"); }
                return new JsonObject { ["constraint"] = c.Name, ["type"] = c.Type, ["joints"] = c.Joints.Count };
            }), a => $"{(a.Flag("delete") ? "Delete" : "Define")} the constraint {a.Text("name")}"),
        new("assign_joint_constraint",
            "Puts joints (point@story) in a joint constraint (Assign > Joint > Constraints); \"\" takes them out of every constraint.",
            """{"type":"object","required":["objects","constraint"],"properties":{"objects":{"type":"array","items":{"type":"string"}},"constraint":{"type":"string"}}}""",
            Ask.Changes, (a, e) => SapCore(e, m =>
            {
                var joints = a.Texts("objects");
                if (joints.Count == 0) throw new ToolInputException("Name the joints, as point@story.");
                return new JsonObject { ["assigned"] = ExtrasDefs.AssignConstraint(m, joints, a.Text("constraint")) };
            }), a => a.Text("constraint").Length > 0 ? $"Assign the constraint {a.Text("constraint")}" : "Take joints out of their constraints"),
        new("define_lane",
            "Adds, changes or deletes a lane for moving loads (SAP2000 Define > Moving Loads > Lanes): along frames (label@story, in order), at an offset from them, of a width. disc_along: the maximum discretization length (along and across); disc_lane and disc_span: not longer than 1/this of the lane or span length (0: not used).",
            """{"type":"object","required":["name"],"properties":{"name":{"type":"string"},"frames":{"type":"array","items":{"type":"string"}},"offset":{"type":"number"},"width":{"type":"number"},"disc_along":{"type":"number"},"disc_lane":{"type":"number"},"disc_span":{"type":"number"}""" + Del + "}}",
            Ask.Changes, (a, e) => SapCore(e, m =>
            {
                var name = a.Need("name");
                if (a.Flag("delete")) { ExtrasDefs.DeleteMoving(m, "lane", name); return new JsonObject { ["deleted"] = name }; }
                var data = new Dictionary<string, string>();
                string Num(double v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
                if (Has(a, "disc_along"))
                {
                    if (a.Number("disc_along") <= 0) throw new ToolInputException("disc_along is a length above 0.");
                    data["DiscAlong"] = data["DiscAcross"] = Num(a.Number("disc_along"));
                }
                foreach (var (key, field) in new[] { ("disc_lane", "DiscLane"), ("disc_span", "DiscSpan") })
                    if (Has(a, key))
                    {
                        if (a.Number(key) < 0) throw new ToolInputException($"{key} is 0 or more.");
                        data[field] = a.Number(key) > 0 ? "Yes" : "No";
                        data[field + "Fac"] = a.Number(key) > 0 ? Num(a.Number(key)) : "";
                    }
                var l = ExtrasDefs.SetLane(m, name, a.Texts("frames"), a.Number("offset", 0), a.Number("width", 0), data);
                return new JsonObject { ["lane"] = l.Name, ["frames"] = l.Frames.Count };
            }), a => $"{(a.Flag("delete") ? "Delete" : "Define")} the lane {a.Text("name")}"),
        new("define_vehicle",
            "Adds, changes or deletes a vehicle (Define > Moving Loads > Vehicles): a standard one (standard: HL-93K, HL-93M, HL-93S, HS20-44, HS15-44, H20-44, H15-44, P5..P13, AML, and by the scale as n, 20 for an HS20-44: HSn-44, Hn-44 and their lane loads HSn-44L, Hn-44L) or a general one by its axles, front to back, each {load, spacing from the axle before}, and a uniform load along it; or by SAP2000's own loads when each has a type (Leading Load, Trailing Load, Fixed Length, Variable Length) with load, spacing (minimum distance), max and uniform. scale multiplies a standard one. dyn_allow is the dynamic load allowance of an HL-93K, HL-93M or HL-93S in percent: its axle loads go up by it, the lane load stays.",
            """{"type":"object","required":["name"],"properties":{"name":{"type":"string"},"standard":{"type":"string"},"scale":{"type":"number"},"dyn_allow":{"type":"number"},"axles":{"type":"array","items":{"type":"object","properties":{"load":{"type":"number"},"spacing":{"type":"number"},"type":{"type":"string"},"max":{"type":"number"},"uniform":{"type":"number"}}}},"uniform":{"type":"number"},"stay_in_lane":{"type":"boolean"}""" + Del + "}}",
            Ask.Changes, (a, e) => SapCore(e, m =>
            {
                var name = a.Need("name");
                if (a.Flag("delete")) { ExtrasDefs.DeleteMoving(m, "vehicle", name); return new JsonObject { ["deleted"] = name }; }
                var axles = Has(a, "axles") ? a.Items("axles").Select(x => new Axle { Load = x.Number("load", 0), Spacing = x.Number("spacing", 0), Type = x.Text("type"), Max = x.Number("max", 0), Uniform = x.Number("uniform", 0) }).ToList() : [];
                var v = ExtrasDefs.SetVehicle(m, name, a.Text("standard"), a.Number("scale", 1), axles, a.Number("uniform", 0), a.Flag("stay_in_lane"), Has(a, "dyn_allow") ? a.Number("dyn_allow") : null);
                return new JsonObject { ["vehicle"] = v.Name, ["standard"] = v.Standard, ["axles"] = v.Axles.Count };
            }), a => $"{(a.Flag("delete") ? "Delete" : "Define")} the vehicle {a.Text("name")}"),
        new("define_vehicle_class",
            "Adds, changes or deletes a vehicle class (Define > Moving Loads > Vehicle Classes): vehicles, each {vehicle, scale}.",
            """{"type":"object","required":["name"],"properties":{"name":{"type":"string"},"vehicles":{"type":"array","items":{"type":"object","properties":{"vehicle":{"type":"string"},"scale":{"type":"number"}}}}""" + Del + "}}",
            Ask.Changes, (a, e) => SapCore(e, m =>
            {
                var name = a.Need("name");
                if (a.Flag("delete")) { ExtrasDefs.DeleteMoving(m, "vehicle class", name); return new JsonObject { ["deleted"] = name }; }
                var list = Has(a, "vehicles") ? a.Items("vehicles").Select(x => new ClassVehicle { Vehicle = x.Text("vehicle"), Scale = x.Number("scale", 1) }).ToList() : [];
                var c = ExtrasDefs.SetVehicleClass(m, name, list);
                return new JsonObject { ["vehicle_class"] = c.Name, ["vehicles"] = c.Vehicles.Count };
            }), a => $"{(a.Flag("delete") ? "Delete" : "Define")} the vehicle class {a.Text("name")}"),
        new("define_moving_case",
            "Adds, changes or deletes a moving load case (Define > Load Cases > Moving Load): assignments, each {class, lanes, scale, min_loaded, max_loaded (0: all its lanes)}.",
            """{"type":"object","required":["name"],"properties":{"name":{"type":"string"},"assignments":{"type":"array","items":{"type":"object","properties":{"class":{"type":"string"},"lanes":{"type":"array","items":{"type":"string"}},"scale":{"type":"number"},"min_loaded":{"type":"integer"},"max_loaded":{"type":"integer"}}}}""" + Del + "}}",
            Ask.Changes, (a, e) => SapCore(e, m =>
            {
                var name = a.Need("name");
                if (a.Flag("delete")) { ExtrasDefs.DeleteMoving(m, "moving load case", name); return new JsonObject { ["deleted"] = name }; }
                var list = Has(a, "assignments") ? a.Items("assignments").Select(x => new MovingAssign
                {
                    Class = x.Text("class"), Lanes = x.Texts("lanes"), Scale = x.Number("scale", 1), MinLoaded = x.Whole("min_loaded", 1), MaxLoaded = x.Whole("max_loaded", 0),
                }).ToList() : [];
                var c = ExtrasDefs.SetMovingCase(m, name, list);
                return new JsonObject { ["moving_case"] = c.Name, ["assignments"] = c.Assignments.Count };
            }), a => $"{(a.Flag("delete") ? "Delete" : "Define")} the moving load case {a.Text("name")}"),
        new("define_strip",
            "Adds, changes or deletes a design strip for ETABS or SAFE slab design (Draw > Draw Design Strips, with Design > Concrete Slab Design > Strip Overwrites): on a story (default: the one with the most slab), layer A or B, through points [[x, y], ...] on the slab, with its width to the left and right (end_width_left and end_width_right at its end, when they are not the start's); design_type Column, Middle or No Design; design (default true), ignore_pt, rebar_material and llrf (live load reduction factor, default 1); cover_top and cover_bottom for user specified covers, cover_type From Preferences to go back; a strip that has covers of its own keeps them when none are given. It goes into the .e2k as ETABS writes strips, and into the .f2k beside the grid strips (replacing a grid strip of the same name).", // ETABS itself
            """{"type":"object","required":["name"],"properties":{"name":{"type":"string"},"story":{"type":"string"},"layer":{"type":"string","enum":["A","B","OTHER"]},"points":{"type":"array","items":{"type":"array","items":{"type":"number"}}},"width_left":{"type":"number"},"width_right":{"type":"number"},"end_width_left":{"type":"number"},"end_width_right":{"type":"number"},"design_type":{"type":"string","enum":["Column","Middle","No Design"]},"design":{"type":"boolean"},"ignore_pt":{"type":"boolean"},"rebar_material":{"type":"string"},"llrf":{"type":"number"},"cover_type":{"type":"string","enum":["From Preferences","User Specified"]},"cover_top":{"type":"number"},"cover_bottom":{"type":"number"}""" + Del + "}}",
            Ask.Changes, (a, e) => Core(e, m =>
            {
                var name = a.Need("name");
                if (a.Flag("delete")) { SlabDefs.DeleteStrip(m, name); return new JsonObject { ["deleted"] = name }; }
                var points = Has(a, "points") ? a.Items("points").Select(p => { var (x, y) = p.Point(); return new[] { x, y }; }).ToList() : [];
                var story = a.Text("story");
                if (story.Length == 0) story = SlabDefs.Strips(m).Find(x => x.Name == name && x.Story.Length > 0)?.Story ?? F2k.F2kWriter.BusiestStory(m);
                var had = SlabDefs.Strips(m).Find(x => x.Name == name)?.Covers;
                var covers = a.Text("cover_type") == "From Preferences" ? null
                    : Has(a, "cover_top") || Has(a, "cover_bottom") || a.Text("cover_type") == "User Specified" ? (a.Number("cover_top", had?.Top ?? 0), a.Number("cover_bottom", had?.Bottom ?? 0)) : had;
                if (covers is not null && m.Target == ProgramOptions.Sap2000) throw new ArgumentException("User specified strip covers are for an ETABS or a SAFE model."); // ETABS itself
                var s = SlabDefs.SetStrip(m, name, story, a.Text("layer", "A"), points, a.Number("width_left", 0), a.Number("width_right", 0),
                    a.Text("design_type", "Column"), a.Flag("design", true), a.Flag("ignore_pt"), a.Text("rebar_material"), a.Number("llrf", 1),
                    Has(a, "end_width_left") ? a.Number("end_width_left") : null, Has(a, "end_width_right") ? a.Number("end_width_right") : null, covers);
                return new JsonObject { ["strip"] = s.Name, ["story"] = s.Story, ["layer"] = s.Layer, ["points"] = s.Plan.Count, ["design_type"] = s.DesignType };
            }), a => $"{(a.Flag("delete") ? "Delete" : "Define")} the strip {a.Text("name")}"),
        new("define_tendon_section",
            "Adds, changes or deletes a tendon section (Define > Section Properties > Tendon Sections): its Tendon material (define_material_data type Tendon first) and the area of one strand, in the model's units; its notes; was, the name it had, to rename it. ETABS, SAFE and SAP2000.", // ETABS itself
            """{"type":"object","required":["name"],"properties":{"name":{"type":"string"},"material":{"type":"string"},"strand_area":{"type":"number"},"notes":{"type":"string"},"was":{"type":"string"}""" + Del + "}}",
            Ask.Changes, (a, e) => Core(e, m =>
            {
                var name = a.Need("name");
                if (a.Flag("delete")) { SlabDefs.DeleteTendonSection(m, name); SafeKept.TendonSectionNow(m, name, name); return new JsonObject { ["deleted"] = name }; }
                var t = SlabDefs.SetTendonSection(m, name, a.Need("material"), a.Number("strand_area"), Has(a, "notes") ? a.Text("notes") : null, a.Text("was"));
                if (a.Text("was") is { Length: > 0 } was && was != name) SafeKept.TendonSectionNow(m, was, name);
                return new JsonObject { ["tendon_section"] = t.Name, ["material"] = t.Material, ["strand_area"] = t.StrandArea };
            }), a => $"{(a.Flag("delete") ? "Delete" : "Define")} the tendon section {a.Text("name")}"),
        new("draw_tendon",
            "Adds, changes or deletes a post-tensioning tendon in a slab (Draw > Draw Tendons, Assign > Tendon Loads), for ETABS, SAFE and SAP2000. " + // ETABS itself
            "story: the slab's story (the tendon's datum is the slab top there). points: its plan [[x, y], ...] (points and spans left out: only the other values of a tendon that is there change). spans: its vertical profile, span by span along it: " +
            "length (0 or left out: the rest of the tendon, shared out), depth_left, depth_low and depth_right (the tendon's centroid below the slab top at the span's left end, low point and right end), " +
            "and a, b, c (default 0.1, 0.1, 0.5: the inflection points from each end and the low point, as fractions of the span; a = b = 0 is a simple parabola), type (Reverse Parabola when left out): Linear (level over A and B, straight between), Parabola, Partial Parabola, Partial Reverse Parabola or Partial Harp (- Left or - Right: no low point), Harped One Point (straight to the low point and on), Harped Two Points (a second point at d, default 0.7, and depth_d). " +
            "section (a tendon section), strands (default 1), bonded (default false), layer (Tendon Layer: Other, A or B; what it has when left out, and for a new one A in SAFE and Other in ETABS). jacking: {transfer_pattern, final_pattern (load patterns of type Prestress-Transfer and Prestress-Final), stress, end: I, J or Both}. " + // ETABS itself
            "losses: {method: Fixed (stressing and long_term are stresses lost), Percent (stressing and long_term in % of the jacking stress) or Detailed " +
            "(curvature and wobble friction coefficients, anchor_slip, and the long-term stresses lost to elastic_shortening, creep, shrinkage and relaxation)}.",
            """{"type":"object","required":["name"],"properties":{"name":{"type":"string"},"story":{"type":"string"},"points":{"type":"array","items":{"type":"array","items":{"type":"number"}}},""" +
            """ "spans":{"type":"array","items":{"type":"object","properties":{"length":{"type":"number"},"depth_left":{"type":"number"},"depth_low":{"type":"number"},"depth_right":{"type":"number"},"a":{"type":"number"},"b":{"type":"number"},"c":{"type":"number"},"type":{"type":"string","enum":["Linear","Parabola","Reverse Parabola","Partial Parabola - Left","Partial Parabola - Right","Partial Reverse Parabola - Left","Partial Reverse Parabola - Right","Harped One Point","Harped Two Points","Partial Harp - Left","Partial Harp - Right"]},"d":{"type":"number"},"depth_d":{"type":"number"}}}},""" +
            """ "section":{"type":"string"},"strands":{"type":"integer"},"bonded":{"type":"boolean"},"steps":{"type":"boolean","description":"true only when a span is meant to start off the end of the one before it"},"min_radius":{"type":"number","description":"the least radius of the profile, model length; 1 m (36 in) when left out"},"layer":{"type":"string","enum":["Other","A","B"]},""" +
            """ "jacking":{"type":"object","properties":{"transfer_pattern":{"type":"string"},"final_pattern":{"type":"string"},"stress":{"type":"number"},"end":{"type":"string","enum":["I","J","Both"]}}},""" +
            """ "losses":{"type":"object","properties":{"method":{"type":"string","enum":["Fixed","Percent","Detailed"]},"stressing":{"type":"number"},"long_term":{"type":"number"},""" +
            """ "curvature":{"type":"number"},"wobble":{"type":"number"},"anchor_slip":{"type":"number"},"elastic_shortening":{"type":"number"},"creep":{"type":"number"},"shrinkage":{"type":"number"},"relaxation":{"type":"number"}}}""" + Del + "}}",
            Ask.Changes, (a, e) => Core(e, m =>
            {
                var name = a.Need("name");
                if (a.Flag("delete")) { SlabDefs.DeleteTendon(m, name, a.Text("story") is { Length: > 0 } st ? st : null); return new JsonObject { ["deleted"] = name }; }
                var points = Has(a, "points") ? a.Items("points").Select(p => { var (x, y) = p.Point(); return new[] { x, y }; }).ToList() : [];
                var spans = Has(a, "spans") ? a.Items("spans").Select(s => new SlabDefs.SpanInput(s.Number("length", 0), s.Number("depth_left"), !SlabDefs.SpanColumns(s.Text("type", "Reverse Parabola")).Contains('C') ? s.Number("depth_low", (s.Number("depth_left") + s.Number("depth_right")) / 2) : s.Number("depth_low"), s.Number("depth_right"),
                    s.Number("a", 0.1), s.Number("b", 0.1), s.Number("c", 0.5), s.Text("type", "Reverse Parabola"), s.Number("d", 0.7), Has(s, "depth_d") ? s.Number("depth_d") : null)).ToList() : [];
                var (jack, loss) = JackAndLoss(a);
                var story = a.Text("story");
                if (story.Length == 0) story = SlabDefs.Tendons(m).Find(x => x.Name == name)?.Story ?? F2k.F2kWriter.BusiestStory(m);
                var layer = a.Text("layer");
                if (m.Target == ProgramOptions.Safe) { if (layer.Length == 0) layer = SlabDefs.Tendons(m).Find(x => x.Name == name && x.Story == story)?.Layer ?? "A"; }
                else if (layer.Length == 0) layer = SlabDefs.Tendons(m).Find(x => x.Name == name && x.Story == story)?.Layer ?? "Other";
                // No plan and no profile: the rest of a tendon that is there (SAFE's Assign > Tendon and Tendon Loads); what is left out stays.
                var t = points.Count == 0 && spans.Count == 0 && SlabDefs.Tendons(m).Find(x => x.Name == name && x.Story == story) is { } had
                    ? SlabDefs.SetTendonAssigns(m, name, story, a.Text("section", had.Section), a.Whole("strands", had.Strands), Has(a, "bonded") ? a.Flag("bonded") : had.Bonded, jack ?? had.Jack, loss ?? had.Loss, layer.Length > 0 ? layer : had.Layer)
                    : SlabDefs.SetTendon(m, name, story, points, spans, a.Need("section"), a.Whole("strands", 1), a.Flag("bonded"), jack, loss, layer, Has(a, "min_radius") ? a.Number("min_radius") : null, a.Flag("steps"));
                return new JsonObject
                {
                    ["tendon"] = t.Name, ["story"] = t.Story, ["length"] = Math.Round(t.Length, 6), ["spans"] = t.Spans.Count, ["strands"] = t.Strands,
                    ["steps_at_supports"] = Enumerable.Range(1, Math.Max(0, t.Spans.Count - 1)).Where(i => Math.Abs(t.Spans[i].ZL - t.Spans[i - 1].ZR) > 1e-9).Select(i => $"span {i + 1} starts {Math.Abs(t.Spans[i].ZL - t.Spans[i - 1].ZR):0.######} off the end of span {i}").ToList() is { Count: > 0 } off ? Strings(off) : null,
                    ["jacking"] = t.Jack is null ? "none" : $"{t.Jack.Stress} from {t.Jack.End}", ["losses"] = t.Loss is null ? "none" : t.Loss.Method + ": " + SlabDefs.Describe(t.Loss),
                };
            }), a => $"{(a.Flag("delete") ? "Delete" : "Draw")} the tendon {a.Text("name")}"),
        new("define_hyperstatic_case",
            "Adds or changes a hyperstatic load case (Define > Load Cases > Hyperstatic): the secondary forces of post-tensioning, from a linear static case that runs a prestress load pattern. Slab and beam design need it for PT. SAFE takes any linear static case, and support: Springs (Distributed Springs) or Restraints (Statically Determinant Restraints). was: the case's name before a rename. ETABS and SAFE.", // ETABS itself
            """{"type":"object","required":["name"],"properties":{"name":{"type":"string"},"base_case":{"type":"string"},"scale":{"type":"number"},"support":{"type":"string","enum":["Springs","Restraints"]},"was":{"type":"string"}""" + Del + """}}""",
            Ask.Changes, (a, e) => Core(e, m =>
            {
                if (a.Flag("delete"))
                {
                    var name = a.Need("name");
                    var hp = m.LoadCases.Find(c => c.Name == name && AnalysisDefs.CaseType(c) == "Hyperstatic") ?? throw new ArgumentException($"There is no hyperstatic case '{name}'.");
                    var combo = m.Combos.Find(c => c.Lines.Any(l => l.Count >= 2 && l[0] == "LOADCASE" && E2k.E2kText.Unquote(l[1]) == name));
                    if (combo is not null) throw new ArgumentException($"The case '{name}' is in the combination {combo.Name}; take it out first.");
                    m.LoadCases.Remove(hp);
                    return new JsonObject { ["deleted"] = name };
                }
                // SAP2000's hyperstatic case has no scale factor (P17a's own save, SdbSave): its model takes none, as the
                // program has none, rather than a save that refuses it later (cloud .SDB option run on P01, 2026-12-17).
                if (m.Target == ProgramOptions.Sap2000 && Math.Abs(a.Number("scale", 1) - 1) > 1e-12)
                    throw new ToolInputException($"{StructuralModel.TargetName(ProgramOptions.Sap2000)}'s hyperstatic case has no scale factor: leave scale out (or 1).");
                var c = SlabDefs.SetHyperstatic(m, a.Need("name").Trim(), a.Need("base_case"), a.Number("scale", 1), a.Text("support") is { Length: > 0 } sup ? sup : null, a.Text("was") is { Length: > 0 } was ? was : null);
                if (a.Text("was") is { Length: > 0 } before) { SafeKept.RenameCase(m, before, c.Name); SafeRenameFollow.Now(m, "case", before, c.Name); }
                return new JsonObject { ["load_case"] = c.Name, ["type"] = "Hyperstatic", ["base_case"] = a.Need("base_case") };
            }), a => $"{(a.Flag("delete") ? "Delete" : "Define")} the hyperstatic case {a.Text("name")}"),
        new("set_punching_overwrite",
            "Adds, changes or deletes a punching shear overwrite at a point of a slab (Design > Concrete Slab Design > Punching Shear Overwrites), for ETABS and SAFE: " + // ETABS itself
            "point and story (the column or load point on the slab's story); check: Program Determined or No; location: Auto, Interior, Edge 1 to Edge 4 or Corner 1 to Corner 4; " +
            "perimeter: the critical perimeter's corners about the point [[x, y] or [x, y, corner radius] or [x, y, corner radius, 1 when the segment from it is null], ...], left out for the program's own; or support_size: the specified support/load size [x, y, angle in degrees]; effective_depth: the user effective depth, left out for the program's own; " +
            "openings: the openings the check takes instead of the program's own, their centres about the point [{shape: Rectangle or Circle, x, y, width, height, angle in degrees, or diameter}]; " +
            "reinforcement: {type: None, Rebar Ties or Stud Rails, pattern: Radial or Orthogonal, fy, diameter, spacing}.",
            """{"type":"object","required":["point","story"],"properties":{"point":{"type":"string"},"story":{"type":"string"},"check":{"type":"string","enum":["Program Determined","No"]},""" +
            """ "location":{"type":"string","enum":["Auto","Interior","Edge 1","Edge 2","Edge 3","Edge 4","Corner 1","Corner 2","Corner 3","Corner 4"]},"perimeter":{"type":"array","items":{"type":"array","items":{"type":"number"}}},"support_size":{"type":"array","items":{"type":"number"}},"effective_depth":{"type":"number"},"openings":{"type":"array","items":{"type":"object","required":["shape","x","y"],"properties":{"shape":{"type":"string","enum":["Rectangle","Circle"]},"x":{"type":"number"},"y":{"type":"number"},"width":{"type":"number"},"height":{"type":"number"},"angle":{"type":"number"},"diameter":{"type":"number"}}}},""" +
            """ "reinforcement":{"type":"object","properties":{"type":{"type":"string","enum":["None","Rebar Ties","Stud Rails"]},"pattern":{"type":"string","enum":["Radial","Orthogonal"]},"fy":{"type":"number"},"diameter":{"type":"number"},"spacing":{"type":"number"}}}""" + Del + "}}",
            Ask.Changes, (a, e) => Core(e, m =>
            {
                var point = a.Need("point"); var story = a.Need("story");
                if (a.Flag("delete")) { SlabDefs.DeletePunching(m, point, story); return new JsonObject { ["deleted"] = point + "@" + story }; }
                if (ToolPrograms.SafePunchingCheckRefusal(m, a.Text("check", "Program Determined")) is { } noCheck) throw new ToolInputException(noCheck);
                var r = Has(a, "reinforcement") ? a.GetProperty("reinforcement") : default;
                var p = SlabDefs.SetPunching(m, new SlabDefs.Punching(point, story, a.Text("check", "Program Determined"), a.Text("location", "Auto"),
                    Has(a, "perimeter") ? a.Items("perimeter").Select(c => c.EnumerateArray().Select(v => v.GetDouble()).ToArray()).ToList() : null,
                    Has(a, "reinforcement") ? r.Text("type", "None") : "None", Has(a, "reinforcement") ? r.Text("pattern", "Radial") : "Radial",
                    Has(a, "reinforcement") ? r.Number("fy", 0) : 0, Has(a, "reinforcement") ? r.Number("diameter", 0) : 0, Has(a, "reinforcement") ? r.Number("spacing", 0) : 0,
                    Has(a, "effective_depth") ? a.Number("effective_depth", 0) : null, Has(a, "support_size") ? a.Items("support_size").Select(v => v.GetDouble()).ToArray() : null,
                    Has(a, "openings") ? a.Items("openings").Select(o => o.Text("shape", "Rectangle").Equals("Circle", StringComparison.OrdinalIgnoreCase)
                        ? new SlabDefs.PunchOpening(true, o.Number("x", 0), o.Number("y", 0), o.Number("diameter", 0))
                        : new SlabDefs.PunchOpening(false, o.Number("x", 0), o.Number("y", 0), o.Number("width", 0), o.Number("height", 0), o.Number("angle", 0))).ToList() : null));
                return new JsonObject
                {
                    ["punching_overwrite"] = p.Name, ["check"] = p.Check, ["location"] = p.Location, ["perimeter"] = p.Perimeter is not null ? $"{p.Perimeter.Count} corners" : p.Size is { } s ? $"support size {s[0]} x {s[1]} at {s[2]} degrees" : "program's own", ["effective_depth"] = p.Depth is { } d ? d : "program's own", ["openings"] = p.Openings is { } holes ? $"{holes.Count} given" : "program's own",
                    ["reinforcement"] = p.Reinforcement == "None" ? "none" : $"{p.Reinforcement}, {p.Pattern}, fy {p.Fy}, diameter {p.Diameter} at {p.Spacing}",
                };
            }), a => $"{(a.Flag("delete") ? "Delete" : "Set")} the punching overwrite at {a.Text("point")}"),
        new("draw_opening",
            "Adds, changes or deletes an opening in a floor (Draw > Draw Floor/Wall Openings), for ETABS and SAFE: story (the slab's story) and its plan corners [[x, y], ...]. " + // ETABS itself
            "The slab design and the punching check see it.",
            """{"type":"object","required":["name"],"properties":{"name":{"type":"string"},"story":{"type":"string"},"points":{"type":"array","items":{"type":"array","items":{"type":"number"}}}""" + Del + "}}",
            Ask.Changes, (a, e) => Core(e, m =>
            {
                var name = a.Need("name");
                if (a.Flag("delete")) { SlabDefs.DeleteOpening(m, name); return new JsonObject { ["deleted"] = name }; }
                var story = a.Text("story");
                if (story.Length == 0) story = SlabDefs.Openings(m).Find(x => x.Name == name)?.Story ?? F2k.F2kWriter.BusiestStory(m);
                var o = SlabDefs.SetOpening(m, name, story, Has(a, "points") ? a.Items("points").Select(p => { var (x, y) = p.Point(); return new[] { x, y }; }).ToList() : []);
                return new JsonObject { ["opening"] = o.Name, ["story"] = o.Story, ["corners"] = o.Plan.Count };
            }), a => $"{(a.Flag("delete") ? "Delete" : "Draw")} the opening {a.Text("name")}"),
        new("set_slab_line_release",
            "Adds, changes or deletes a slab line release (Assign > Shell > Slab Line Releases), for ETABS and SAFE: a null line on the slab's story from points[0] to points[1] " + // ETABS itself
            "(drawn as Draw > Draw Null Lines does; left out to keep the line already there), and which of shear_left, moment_left, shear_right and moment_right are released. " +
            "ETABS keeps no line release in its .e2k: the Modeler keeps it in its own file, writes it into the .f2k, and puts it into ETABS or SAFE through their table when it runs the model.", // ETABS itself
            """{"type":"object","required":["name"],"properties":{"name":{"type":"string"},"story":{"type":"string"},"points":{"type":"array","items":{"type":"array","items":{"type":"number"}}},""" +
            """ "shear_left":{"type":"boolean"},"moment_left":{"type":"boolean"},"shear_right":{"type":"boolean"},"moment_right":{"type":"boolean"}""" + Del + "}}",
            Ask.Changes, (a, e) => Core(e, m =>
            {
                var name = a.Need("name");
                if (a.Flag("delete")) { SlabDefs.DeleteNullLine(m, name); return new JsonObject { ["deleted"] = name }; }
                if (Has(a, "points"))
                {
                    var pts = a.Items("points").Select(p => { var (x, y) = p.Point(); return new[] { x, y }; }).ToList();
                    if (pts.Count != 2) throw new ArgumentException("A null line has two points: [[x, y], [x, y]].");
                    var story = a.Text("story");
                    if (story.Length == 0) story = SlabDefs.NullLines(m).Find(x => x.Name == name)?.Story ?? F2k.F2kWriter.BusiestStory(m);
                    SlabDefs.SetNullLine(m, name, story, pts[0], pts[1]);
                }
                var r = SlabDefs.SetLineRelease(m, new SlabDefs.LineRelease(name, "", a.Flag("shear_left"), a.Flag("moment_left"), a.Flag("shear_right"), a.Flag("moment_right")));
                var released = new[] { (r.ShearLeft, "shear left"), (r.MomentLeft, "moment left"), (r.ShearRight, "shear right"), (r.MomentRight, "moment right") }.Where(x => x.Item1).Select(x => x.Item2);
                return new JsonObject
                {
                    ["slab_line_release"] = r.Line, ["story"] = r.Story, ["released"] = string.Join(", ", released),
                    ["note"] = "Kept in the Modeler's file and the .f2k; ETABS's .e2k has no line release, so it goes into ETABS or SAFE through their table when the Modeler runs the model.", // ETABS itself
                };
            }), a => $"{(a.Flag("delete") ? "Delete" : "Set")} the slab line release {a.Text("name")}"),
        new("draw_slab_rebar",
            "Adds, changes or deletes a slab rebar object (Draw > Draw Slab Rebar), for SAFE and ETABS: a band of bars on the slab's story from from[x, y] to to[x, y], " + // ETABS itself
            "width_left and width_right of that line, vertical_offset (from the slab top to the middle of the bars: negative below it, as -50 mm), layer, bar_size, material (a rebar material), and total_bars or max_spacing. " +
            "It goes into the .f2k, and into SAFE or ETABS through their tables when the Modeler runs the model. " + SlabTables.RebarRefused, // ETABS itself
            """{"type":"object","required":["name"],"properties":{"name":{"type":"string"},"story":{"type":"string"},"from":{"type":"array","items":{"type":"number"}},"to":{"type":"array","items":{"type":"number"}},""" +
            """ "width_left":{"type":"number"},"width_right":{"type":"number"},"vertical_offset":{"type":"number"},"layer":{"type":"string"},"bar_size":{"type":"string"},"material":{"type":"string"},""" +
            """ "total_bars":{"type":"integer"},"max_spacing":{"type":"number"}""" + Del + "}}",
            Ask.Changes, (a, e) => Core(e, m =>
            {
                var name = a.Need("name");
                if (a.Flag("delete")) { SlabDefs.DeleteSlabRebar(m, name); return new JsonObject { ["deleted"] = name }; }
                double[] P(string k) => Has(a, k) ? a.GetProperty(k).EnumerateArray().Select(v => v.GetDouble()).ToArray() : [];
                var story = a.Text("story");
                if (story.Length == 0) story = SlabDefs.SlabRebars(m).Find(x => x.Name == name)?.Story ?? F2k.F2kWriter.BusiestStory(m);
                var b = SlabDefs.SetSlabRebar(m, new SlabDefs.SlabRebar(name, story, P("from"), P("to"), a.Number("width_left", 0), a.Number("width_right", 0), a.Number("vertical_offset", 0),
                    a.Text("layer", "A"), a.Text("bar_size"), a.Text("material"), (int)a.Number("total_bars", 0), a.Number("max_spacing", 0)));
                return new JsonObject
                {
                    ["slab_rebar"] = b.Name, ["story"] = b.Story, ["bars"] = b.TotalBars > 0 ? $"{b.TotalBars} x {b.BarSize}" : $"{b.BarSize} at most {b.MaxSpacing} apart",
                    ["note"] = SlabTables.RebarRefused,
                };
            }), a => $"{(a.Flag("delete") ? "Delete" : "Draw")} the slab rebar {a.Text("name")}"),
        new("draw_panel_object",
            "Draws, changes or deletes one of the Draw menu's line strain gauges (kind line_gauge: two joints), quad strain gauges (quad_gauge: four joints), slab panels (slab_panel: its corners in plan) or support lines (support_line: its points in plan), " +
            "by points [x, y] on the story, or [x, y, z] for a gauge that runs up a wall. property: a gauge's property (define_table_rows, 'Line Gauge Property Definitions' or 'Quad Gauge Property Definitions'); angle: a line gauge's local axis angle; layer: a support line's layer, A (a new one's), B or Other. No name takes the next free one. " +
            "A gauge goes into the program's own file; a slab panel or support line goes into an .EDB as ETABS keeps it. In a .FDB its record is a guess, as no save of SAFE's shows it: SAFE may refuse to open the file, so each save keeps a copy without them beside it, '<name> (no slab panels)', and says so. Tell a SAFE user this. The .e2k has them as a comment.", // ETABS itself
            """{"type":"object","required":["kind"],"properties":{"kind":{"type":"string","enum":["line_gauge","quad_gauge","slab_panel","support_line"]},"name":{"type":"string"},"story":{"type":"string"},"points":{"type":"array","items":{"type":"array","items":{"type":"number"}}},"property":{"type":"string"},"angle":{"type":"number"},"layer":{"type":"string","enum":["A","B","Other"]}""" + Del + "}}",
            Ask.Changes, (a, e) => Core(e, m =>
            {
                var kind = PanelObjects.Of(a.Need("kind"));
                if (kind.PropertyTable is not null && m.Target == ProgramOptions.Safe) throw new ArgumentException($"{StructuralModel.TargetName(ProgramOptions.Safe)} has no strain gauges.");
                if (a.Flag("delete")) { PanelObjects.Delete(m, kind, a.Need("name")); return new JsonObject { ["deleted"] = a.Text("name") }; }
                var o = PanelObjects.Set(m, kind, a.Text("name"), a.Need("story"), a.Items("points").Select(p => p.EnumerateArray().Select(v => v.GetDouble()).ToArray()).ToList(), a.Text("property"), a.Number("angle", 0), a.Text("layer"));
                return new JsonObject { ["kind"] = kind.Key, ["name"] = o.Name, ["story"] = o.Story, ["points"] = o.Points.Count, ["note"] = kind.Plan && m.Target == ProgramOptions.Safe ? "Not proven: its record in the program's own file is a guess, so a save keeps a copy without it too." : "It goes into the program's own file with a save." };
            }), a => $"{(a.Flag("delete") ? "Delete" : "Draw")} the {a.Text("kind").Replace('_', ' ')} {a.Text("name")}".TrimEnd()),
        new("lay_out_slab",
            "Edit > Add/Edit Design Strips, Slab Panels, Support Lines and Tendons: many at once from the grid lines or from support lines. what: strips (column strips on the lines and, with middle, middle strips between them; width: a column strip's whole width, left out for Auto by the spans), " +
            "support_lines (along the grid lines), panels (a slab panel in each bay), tendons (number along each line, spread over band or, left out, over the line's width; section, strands, bonded, top and bottom: the distance of the tendon's centre from the slab's top over supports and from its underside between them, profile Parabola or Reverse Parabola, jacking and losses as draw_tendon; or with strips or support_lines and quick Banded or Distributed: the Quick Tendon Layout, by band or spacing, section, profile, max_precompression, min_precompression, max_balance and min_balance; or with beams and quick Beams: a tendon along each concrete beam, its values the program's own), " +
            "strip_widths (strips, widths: start left and right, end left and right, of the whole strip or of one segment, counted from 1; left out for Auto), reset_profile (tendons get the default supports and spans) or paste_profile (tendons get the profile of from). " +
            "The lines: grid_system and direction X or Y (panels take both directions) on story, or support_lines, strips or (tendons only) beams by name. default_spans answers the spans reset_profile would give one tendon and changes nothing. layer A, B or Other.",
            """{"type":"object","required":["what"],"properties":{"what":{"type":"string","enum":["strips","support_lines","panels","tendons","strip_widths","reset_profile","paste_profile","default_spans"]},"beams":{"type":"array","items":{"type":"string"}},"story":{"type":"string"},"grid_system":{"type":"string"},"direction":{"type":"string","enum":["X","Y"]},"support_lines":{"type":"array","items":{"type":"string"}},"strips":{"type":"array","items":{"type":"string"}},"tendons":{"type":"array","items":{"type":"string"}},""" +
            """ "layer":{"type":"string","enum":["A","B","Other"]},"middle":{"type":"boolean"},"width":{"type":"number"},"widths":{"type":"array","items":{"type":"number"}},"segment":{"type":"integer"},"number":{"type":"integer"},"quick":{"type":"string","enum":["Banded","Distributed","Beams"]},"spacing":{"type":"number"},"max_precompression":{"type":"number"},"min_precompression":{"type":"number"},"max_balance":{"type":"number"},"min_balance":{"type":"number"},"band":{"type":"number"},"top":{"type":"number"},"bottom":{"type":"number"},"profile":{"type":"string","enum":["Parabola","Reverse Parabola"]},"section":{"type":"string"},"strands":{"type":"integer"},"bonded":{"type":"boolean"},"from":{"type":"string"},"jacking":{"type":"object"},"losses":{"type":"object"}}}""",
            Ask.Changes, (a, e) => Core(e, m => LayOut(a, m)), a => a.Text("what") switch { "strip_widths" => "Set the strips' widths", "reset_profile" => "Reset the tendons' supports and spans", "paste_profile" => $"Paste the profile of tendon {a.Text("from")}", var w => $"Lay out {w.Replace('_', ' ')}" }),
        new("extra_definitions",
            "What the joint constraint, moving load, design strip, tendon, punching and opening forms show: the constraint types, axes and standard vehicles, and the model's constraints (with their joints), lanes, vehicles, vehicle classes, moving load cases, strips, tendon sections, tendons (with each tendon's 3D shape), punching overwrites, openings, slab line releases and slab rebar.",
            """{"type":"object","properties":{}}""", Ask.Never, (_, e) => Definitions(Offline(e).Model)),
    ];

    private static bool Has(JsonElement a, string name) => a.ValueKind == JsonValueKind.Object && a.TryGetProperty(name, out var v) && v.ValueKind != JsonValueKind.Null;

    private static (SlabDefs.TendonJack?, SlabDefs.TendonLoss?) JackAndLoss(JsonElement a)
    {
        SlabDefs.TendonJack? jack = null;
        if (Has(a, "jacking"))
        {
            var j = a.GetProperty("jacking");
            jack = new SlabDefs.TendonJack(j.Need("transfer_pattern"), j.Need("final_pattern"), j.Number("stress"), j.Text("end", "Both"));
        }
        SlabDefs.TendonLoss? loss = null;
        if (Has(a, "losses"))
        {
            var l = a.GetProperty("losses");
            loss = new SlabDefs.TendonLoss(l.Text("method", "Fixed"), l.Number("stressing", 0), l.Number("long_term", 0), l.Number("curvature", 0), l.Number("wobble", 0),
                l.Number("anchor_slip", 0), l.Number("elastic_shortening", 0), l.Number("creep", 0), l.Number("shrinkage", 0), l.Number("relaxation", 0));
        }
        return (jack, loss);
    }

    private static JsonNode LayOut(JsonElement a, StructuralModel m)
    {
        var what = a.Text("what");
        static JsonArray Names(IEnumerable<string> n) => new([.. n.Select(x => (JsonNode)x)]);
        double Top() => a.Number("top", 0); double Bottom() => a.Number("bottom", 0);
        if (what == "strip_widths") return new JsonObject { ["changed"] = SlabLayout.StripWidths(m, a.Texts("strips"), Has(a, "widths") ? [.. a.Items("widths").Select(v => v.GetDouble())] : null, a.Whole("segment", 0)) };
        if (what is "reset_profile" or "paste_profile") return new JsonObject { ["changed"] = SlabLayout.Profile(m, a.Texts("tendons"), what == "paste_profile" ? a.Need("from") : null, Top(), Bottom()) };

        if (what == "default_spans")
        {
            var name = a.Texts("tendons").FirstOrDefault() ?? throw new ToolInputException("Name the tendon.");
            return new JsonObject { ["spans"] = new JsonArray(SlabLayout.DefaultSpans(m, name, Top(), Bottom()).Select(s => (JsonNode)new JsonObject
            {
                ["type"] = s.Type, ["length"] = s.Length, ["a"] = s.A, ["b"] = s.B, ["c"] = s.C, ["depth_left"] = s.DepthLeft, ["depth_low"] = s.DepthLow, ["depth_right"] = s.DepthRight,
            }).ToArray()) };
        }

        var story = a.Text("story"); var picked = a.Texts("support_lines"); List<PanelObjects.Item> own = [];
        if (picked.Count > 0) (story, own) = SlabLayout.SupportLines(m, picked);
        List<SlabLayout.Run> Lines() => own.Count > 0 ? [.. own.Select(SlabLayout.Of)] : SlabLayout.GridRuns(m, a.Text("grid_system"), a.Text("direction", "X"));
        var layer = a.Text("layer", own.Count > 0 ? own[0].Layer : "A");
        var beams = a.Texts("beams").Select(b => ModelOps.Find(m, b)).ToList();
        if (what != "tendons" || a.Texts("strips").Count + beams.Count == 0) { if (m.StoryIndex(story) <= 0) throw new ArgumentException(story.Length == 0 ? "Give the story." : $"Pick a floor's story: '{story}' is not one."); }
        List<string> made;
        switch (what)
        {
            case "strips" when own.Count > 0 && !a.Flag("middle") && !Has(a, "width"):
                made = [.. SlabLayout.AlongLines(m, story, own, Has(a, "layer") ? layer : null).Select(s => s.Name)]; break;
            case "strips": made = [.. SlabLayout.AddStrips(m, story, Lines(), layer, a.Flag("middle"), Has(a, "width") ? a.Number("width") : null).Select(s => s.Name)]; break;
            case "support_lines":
                if (own.Count > 0) throw new ArgumentException("Support lines are laid out along grid lines: give direction.");
                made = [.. SlabLayout.AddSupportLines(m, story, Lines(), layer).Select(s => s.Name)]; break;
            case "panels":
                var (one, other) = own.Count > 0 ? SlabLayout.TwoWays(own) : (SlabLayout.GridRuns(m, a.Text("grid_system"), "X"), SlabLayout.GridRuns(m, a.Text("grid_system"), "Y"));
                made = [.. SlabLayout.AddPanels(m, story, one, other).Select(s => s.Name)]; break;
            case "tendons":
                List<(SlabLayout.Run, double, double, string)> along; var given = Has(a, "layer") ? a.Text("layer") : null;
                if (a.Texts("strips") is { Count: > 0 } strips)
                {
                    var list = strips.Distinct().Select(n => SlabDefs.Strips(m).Find(s => s.Name == n) ?? throw new ArgumentException($"There is no strip '{n}'.")).ToList();
                    if (list.Select(s => s.Story).Distinct().Count() > 1) throw new ArgumentException("The strips are on different stories: work on one story at a time.");
                    story = list[0].Story; along = [.. list.Select(s => (new SlabLayout.Run(s.Name, s.Plan), s.WidthLeft, s.WidthRight, given ?? s.Layer))];
                }
                else if (beams.Count > 0)
                {
                    var frames = Physical.Frames(m).ToList();
                    var list = beams.Select(b => frames.Find(f => f.Label == b.Label && f.Story == b.Story && f.Kind == LineKind.Beam) ?? throw new ArgumentException($"{b} is not a beam.")).ToList();
                    if (a.Text("quick") == "Beams") { made = [.. SlabLayout.BeamTendons(m, list, a.Text("section") is { Length: > 0 } s ? s : SlabDefs.TendonSectionList(m).FirstOrDefault()?.Name ?? throw new ArgumentException("Define a tendon section first.")).Select(t => t.Name)]; story = list[0].Story; break; }
                    if (list.Select(b => b.Story).Distinct().Count() > 1) throw new ArgumentException("The beams are on different stories: work on one story at a time.");
                    story = list[0].Story; along = [.. list.Select(f => (new SlabLayout.Run(f.Label, [[f.I.X, f.I.Y], [f.J.X, f.J.Y]]), 0.0, 0.0, given ?? "Other"))];
                }
                else
                {
                    var runs = Lines();
                    along = [.. runs.Select((r, i) =>
                    {
                        // A support line's width is the least it has on each side, as ETABS laid its tendons (B2, 2026-12-31).
                        var (l, rt) = own.Count > 0 ? (SlabLayout.Beside(runs, r).Min(w => w.Left), SlabLayout.Beside(runs, r).Min(w => w.Right)) : SlabLayout.Sides(runs, i);
                        return (r, l, rt, given ?? (own.Count > 0 ? own[i].Layer : layer));
                    })];
                }
                if (a.Text("quick") is { Length: > 0 } quick)
                {
                    if (a.Texts("strips").Count + own.Count == 0) throw new ArgumentException("A quick layout goes along strips or support lines: name them.");
                    if (quick is not ("Banded" or "Distributed")) throw new ArgumentException("quick is Banded or Distributed, or Beams with beams.");
                    made = [.. SlabLayout.QuickTendons(m, story, along, new(quick == "Banded", a.Number(quick == "Banded" ? "band" : "spacing"), a.Need("section"), a.Text("profile", "Parabola"),
                        a.Number("max_precompression"), a.Number("min_precompression"), a.Number("max_balance"), a.Number("min_balance"))).Select(t => t.Name)]; break;
                }
                var (jack, loss) = JackAndLoss(a);
                made = [.. SlabLayout.AddTendons(m, story, along, new(a.Whole("number", 1), Has(a, "band") ? a.Number("band") : null, Top(), Bottom(), a.Text("profile", "Reverse Parabola"), a.Need("section"), a.Whole("strands", 1), a.Flag("bonded"), jack, loss)).Select(t => t.Name)]; break;
            default: throw new ToolInputException("what is strips, support_lines, panels, tendons, strip_widths, reset_profile or paste_profile.");
        }
        if (made.Count == 0) throw new ArgumentException(what == "panels" ? $"Every bay between the lines has a panel on {story} already." : $"{story} has them along these lines already.");
        return new JsonObject { ["made"] = Names(made), ["story"] = story };
    }

    /// <summary>
    /// Joint constraints and moving loads are SAP2000's own: an ETABS model takes only ETABS's input (Ahmed 2026-12-05,
    /// "exactly the ETABS input as is"), so they are refused on it; a model made for SAP2000 (set_model_program) takes them.
    /// </summary>
    private static JsonNode SapCore(ICsiLink e, Func<StructuralModel, JsonNode> work)
    {
        if (Offline(e).Model.Target is ProgramOptions.Etabs or "")
            throw new ToolInputException($"{StructuralModel.TargetName(ProgramOptions.Etabs)} has no joint constraints or moving loads: they are {StructuralModel.TargetName(ProgramOptions.Sap2000)}'s. Make the model for it first (set_model_program).");
        return Core(e, work);
    }

    private static JsonNode Core(ICsiLink e, Func<StructuralModel, JsonNode> work)
    {
        var link = Offline(e);
        try { return link.Edit(work); }
        catch (EtabsException ex) { throw new ToolInputException(ex.Message); }
        catch (ArgumentException ex) { throw new ToolInputException(ex.Message); }
    }

    private static JsonArray Strings(IEnumerable<string> list) => new(list.Select(s => (JsonNode)s).ToArray());

    private static JsonNode Definitions(StructuralModel m)
    {
        var x = m.Extras ?? new ProgramExtras();
        return new JsonObject
        {
            ["constraint_types"] = Strings(ExtrasDefs.ConstraintTypes),
            ["axes"] = Strings(ExtrasDefs.Axes),
            ["global_dofs"] = Strings(ExtrasDefs.GlobalDofs),
            ["local_dofs"] = Strings(ExtrasDefs.LocalDofs),
            ["standard_vehicles"] = Strings(ExtrasDefs.StandardVehicles),
            ["constraints"] = new JsonArray(x.Constraints.Select(c => (JsonNode)new JsonObject
            {
                ["name"] = c.Name, ["type"] = c.Type, ["axis"] = c.Axis, ["dofs"] = Strings(c.Dofs), ["tolerance"] = c.Tolerance, ["semi_rigid"] = c.SemiRigid, ["multi_level"] = c.MultiLevel, ["coord_sys"] = c.CoordSys is { Length: > 0 } system ? system : "GLOBAL", ["joints"] = Strings(c.Joints),
            }).Concat(m.Target != ProgramOptions.Sap2000 ? [] : m.Diaphragms.Where(d => !x.Constraints.Exists(c => c.Name == d.Name)).Select(d => (JsonNode)new JsonObject
            {
                // An opened file's diaphragms, which the Engine holds as its floors' and joints' (ExtrasDefs.OwnDiaphragm).
                ["name"] = d.Name, ["type"] = "Diaphragm", ["axis"] = "Z", ["dofs"] = new JsonArray(), ["tolerance"] = 0, ["semi_rigid"] = d.Type.Contains("SEMI", StringComparison.OrdinalIgnoreCase), ["multi_level"] = false, ["coord_sys"] = "GLOBAL", ["joints"] = Strings(ExtrasDefs.DiaphragmJoints(m, d.Name)),
            })).ToArray()),
            ["lanes"] = new JsonArray(x.Lanes.Select(l => (JsonNode)new JsonObject { ["name"] = l.Name, ["frames"] = Strings(l.Frames), ["offset"] = l.Offset, ["width"] = l.Width, ["data"] = new JsonObject(l.Data.Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)kv.Value))) }).ToArray()),
            ["vehicles"] = new JsonArray(x.Vehicles.Select(v => (JsonNode)new JsonObject
            {
                ["name"] = v.Name, ["standard"] = v.Standard, ["scale"] = v.Scale, ["dyn_allow"] = v.DynAllow, ["uniform"] = v.Uniform, ["stay_in_lane"] = v.StayInLane,
                ["axles"] = new JsonArray(v.Axles.Select(a => (JsonNode)(a.Type.Length == 0 ? new JsonObject { ["load"] = a.Load, ["spacing"] = a.Spacing }
                    : new JsonObject { ["type"] = a.Type, ["load"] = a.Load, ["spacing"] = a.Spacing, ["max"] = a.Max, ["uniform"] = a.Uniform })).ToArray()),
            }).ToArray()),
            ["vehicle_classes"] = new JsonArray(x.VehicleClasses.Select(c => (JsonNode)new JsonObject
            {
                ["name"] = c.Name, ["vehicles"] = new JsonArray(c.Vehicles.Select(v => (JsonNode)new JsonObject { ["vehicle"] = v.Vehicle, ["scale"] = v.Scale }).ToArray()),
            }).ToArray()),
            ["moving_cases"] = new JsonArray(x.MovingCases.Select(c => (JsonNode)new JsonObject
            {
                ["name"] = c.Name,
                ["assignments"] = new JsonArray(c.Assignments.Select(a => (JsonNode)new JsonObject { ["class"] = a.Class, ["lanes"] = Strings(a.Lanes), ["scale"] = a.Scale, ["min_loaded"] = a.MinLoaded, ["max_loaded"] = a.MaxLoaded }).ToArray()),
            }).ToArray()),
            ["strips"] = new JsonArray(SlabDefs.Strips(m).Select(s => (JsonNode)new JsonObject
            {
                ["name"] = s.Name, ["story"] = s.Story, ["layer"] = s.Layer, ["width_left"] = s.WidthLeft, ["width_right"] = s.WidthRight,
                ["cover_top"] = s.Covers?.Top, ["cover_bottom"] = s.Covers?.Bottom,
                ["end_width_left"] = s.AtEndLeft, ["end_width_right"] = s.AtEndRight, ["segments"] = s.Plan.Count < 3 ? null : new JsonArray([.. s.Parts().Select(w => (JsonNode)new JsonArray(w.Left, w.Right, w.EndLeft, w.EndRight))]),
                ["design_type"] = s.DesignType, ["design"] = s.Design, ["ignore_pt"] = s.IgnorePT, ["rebar_material"] = s.RebarMaterial, ["llrf"] = s.Llrf,
                ["points"] = new JsonArray(s.Plan.Select(p => (JsonNode)new JsonArray(p[0], p[1])).ToArray()),
            }).ToArray()),
            ["stories"] = Strings(m.Stories.Skip(1).Select(st => st.Name).Reverse()),
            ["rebar_materials"] = Strings(m.Materials.Where(x => x.Type.Equals("Rebar", StringComparison.OrdinalIgnoreCase)).Select(x => x.Name)),
            ["bar_sizes"] = Strings(DefineTables.RebarSizes(m).Select(x => x.Name)),
            ["slab_story"] = m.Areas.Exists(x => x.Kind == AreaKind.Floor) ? F2k.F2kWriter.BusiestStory(m) : m.Stories.Count > 1 ? m.Stories[^1].Name : "",
            ["tendon_materials"] = Strings(m.Materials.Where(x => x.Type.Equals("Tendon", StringComparison.OrdinalIgnoreCase)).Select(x => x.Name)),
            ["rebar_materials"] = Strings(m.Materials.Where(x => x.Type.Equals("Rebar", StringComparison.OrdinalIgnoreCase)).Select(x => x.Name)),
            ["prestress_transfer_patterns"] = Strings(m.LoadPatterns.Where(x => x.Type.Equals("Prestress-Transfer", StringComparison.OrdinalIgnoreCase)).Select(x => x.Name)),
            ["prestress_final_patterns"] = Strings(m.LoadPatterns.Where(x => x.Type.Equals("Prestress-Final", StringComparison.OrdinalIgnoreCase)).Select(x => x.Name)),
            ["hyperstatic_cases"] = new JsonArray(m.LoadCases.Where(c => AnalysisDefs.CaseType(c) == "Hyperstatic").Select(c => (JsonNode)new JsonObject
            {
                ["name"] = c.Name, ["base_case"] = c.Lines.Select(l => E2k.E2kText.Value(l, "HYPERSTATICCASE")).FirstOrDefault(v => v is not null) ?? "",
                ["support"] = c.Lines.Select(l => E2k.E2kText.Value(l, "HYPERSTATICSUPPORT")).FirstOrDefault(v => v is not null) is { } sup ? E2k.E2kText.Unquote(sup) : "Springs",
                ["scale"] = c.Lines.Select(l => E2k.E2kText.TryNumber(E2k.E2kText.Value(l, "HYPERSTATICSF"), out var f) ? f : (double?)null).FirstOrDefault(v => v is not null) ?? 1,
            }).ToArray()),
            ["prestress_cases"] = Strings(m.LoadCases.Where(c => AnalysisDefs.CaseType(c) == "Linear Static" && c.Lines.Any(l => l.Count >= 2 && l[0] == "LOADPAT" && m.LoadPatterns.Find(pp => pp.Name == E2k.E2kText.Unquote(l[1]))?.Type.StartsWith("Prestress", StringComparison.OrdinalIgnoreCase) == true)).Select(c => c.Name)),
            ["tendon_sections"] = new JsonArray(SlabDefs.TendonSectionList(m).Select(t => (JsonNode)new JsonObject { ["name"] = t.Name, ["material"] = t.Material, ["strand_area"] = t.StrandArea, ["notes"] = t.Notes }).ToArray()),
            ["tendons"] = new JsonArray(SlabDefs.Tendons(m).Select(t => (JsonNode)new JsonObject
            {
                ["name"] = t.Name, ["story"] = t.Story, ["section"] = t.Section, ["strands"] = t.Strands, ["bonded"] = t.Bonded, ["length"] = Math.Round(t.Length, 6), ["layer"] = t.Layer, ["datum"] = t.Datum, ["min_radius"] = t.MinRadius ?? SlabDefs.DefaultMinRadius(m.Units), ["slab_thickness"] = SlabDefs.SlabThicknessAt(m, t.Story, t.Plan),
                ["points"] = new JsonArray(t.Plan.Select(p => (JsonNode)new JsonArray(p[0], p[1])).ToArray()),
                ["spans"] = new JsonArray(t.Spans.Select(sp => (JsonNode)new JsonObject
                {
                    ["type"] = sp.Type, ["length"] = Math.Round(sp.Length, 6), ["a"] = sp.A, ["b"] = sp.B, ["c"] = sp.C, ["d"] = sp.D, ["depth_d"] = Math.Round(t.Datum - (sp.ZD ?? (sp.ZC + sp.ZR) / 2), 6),
                    ["depth_left"] = Math.Round(t.Datum - sp.ZL, 6), ["depth_low"] = Math.Round(t.Datum - sp.ZC, 6), ["depth_right"] = Math.Round(t.Datum - sp.ZR, 6),
                }).ToArray()),
                ["jacking"] = t.Jack is null ? null : new JsonObject { ["transfer_pattern"] = t.Jack.TransferPattern, ["final_pattern"] = t.Jack.FinalPattern, ["stress"] = t.Jack.Stress, ["end"] = t.Jack.End },
                ["losses"] = t.Loss is null ? null : new JsonObject
                {
                    ["method"] = t.Loss.Method, ["stressing"] = t.Loss.Stressing, ["long_term"] = t.Loss.LongTerm, ["curvature"] = t.Loss.Curvature, ["wobble"] = t.Loss.Wobble,
                    ["anchor_slip"] = t.Loss.AnchorSlip, ["elastic_shortening"] = t.Loss.ElasticShortening, ["creep"] = t.Loss.Creep, ["shrinkage"] = t.Loss.Shrinkage, ["relaxation"] = t.Loss.Relaxation,
                },
                ["shape"] = new JsonArray(t.Shape().Select(p => (JsonNode)new JsonArray(Math.Round(p[0], 6), Math.Round(p[1], 6), Math.Round(p[2], 6))).ToArray()),
            }).ToArray()),
            ["punching_overwrites"] = new JsonArray(SlabDefs.PunchingList(m).Select(p => (JsonNode)new JsonObject
            {
                ["name"] = p.Name, ["point"] = p.Point, ["story"] = p.Story, ["check"] = p.Check, ["location"] = p.Location,
                ["perimeter"] = p.Perimeter is null ? null : new JsonArray(p.Perimeter.Select(c => (JsonNode)new JsonArray(c.Select(v => (JsonNode)v).ToArray())).ToArray()),
                ["openings"] = p.Openings is null ? null : new JsonArray(p.Openings.Select(o => (JsonNode)(o.Circle ? new JsonObject { ["shape"] = "Circle", ["x"] = o.X, ["y"] = o.Y, ["diameter"] = o.Width }
                    : new JsonObject { ["shape"] = "Rectangle", ["x"] = o.X, ["y"] = o.Y, ["width"] = o.Width, ["height"] = o.Height, ["angle"] = o.Angle })).ToArray()),
                ["support_size"] = p.Size is { } s ? new JsonArray(s[0], s[1], s[2]) : null, ["effective_depth"] = p.Depth,
                ["reinforcement"] = new JsonObject { ["type"] = p.Reinforcement, ["pattern"] = p.Pattern, ["fy"] = p.Fy, ["diameter"] = p.Diameter, ["spacing"] = p.Spacing },
            }).ToArray()),
            ["punching_checks"] = Strings(SlabDefs.PunchingChecks.Where(c => ToolPrograms.SafePunchingCheckRefusal(m, c) is null)), ["punching_locations"] = Strings(SlabDefs.PunchingLocations),
            ["punching_reinforcements"] = Strings(SlabDefs.PunchingReinforcements), ["punching_patterns"] = Strings(SlabDefs.PunchingPatterns),
            ["openings"] = new JsonArray(SlabDefs.Openings(m).Select(o => (JsonNode)new JsonObject
            {
                ["name"] = o.Name, ["story"] = o.Story, ["points"] = new JsonArray(o.Plan.Select(p => (JsonNode)new JsonArray(p[0], p[1])).ToArray()),
            }).ToArray()),
            ["slab_line_releases"] = new JsonArray(SlabDefs.LineReleases(m).Select(r => (JsonNode)new JsonObject
            {
                ["name"] = r.Line, ["story"] = r.Story, ["shear_left"] = r.ShearLeft, ["moment_left"] = r.MomentLeft, ["shear_right"] = r.ShearRight, ["moment_right"] = r.MomentRight,
                ["points"] = SlabDefs.NullLines(m).Find(l => l.Name == r.Line) is { } l ? new JsonArray(new JsonArray(l.I[0], l.I[1]), new JsonArray(l.J[0], l.J[1])) : null,
            }).ToArray()),
            ["default_jacking"] = ProgramFiles.EdbSave.DefaultJacking(m.Units) is { } dj ? new JsonObject { ["stress"] = dj.Stress, ["stressing"] = dj.Stressing, ["long_term"] = dj.LongTerm } : null,
            ["object_guids"] = new JsonObject(PropertyTools.OtherGuids(m).Select(x => KeyValuePair.Create(x.Key, (JsonNode?)x.Value))),
            ["panel_objects"] = new JsonArray(PanelObjects.Kinds.SelectMany(k => PanelObjects.All(m, k).Select(o => (JsonNode)new JsonObject
            {
                ["kind"] = k.Key, ["name"] = o.Name, ["story"] = o.Story, ["property"] = o.Property, ["angle"] = o.Angle, ["layer"] = k.Key == "support_line" ? o.Layer : null,
                ["points"] = new JsonArray(o.Points.Select(p => (JsonNode)new JsonArray(p[0], p[1], p[2])).ToArray()),
            })).ToArray()),
            ["slab_rebar"] = new JsonArray(SlabDefs.SlabRebars(m).Select(b => (JsonNode)new JsonObject
            {
                ["name"] = b.Name, ["story"] = b.Story, ["from"] = new JsonArray(b.From[0], b.From[1]), ["to"] = new JsonArray(b.To[0], b.To[1]), ["width_left"] = b.WidthLeft, ["width_right"] = b.WidthRight,
                ["vertical_offset"] = b.VerticalOffset, ["layer"] = b.Layer, ["bar_size"] = b.BarSize, ["material"] = b.Material, ["total_bars"] = b.TotalBars, ["max_spacing"] = b.MaxSpacing,
            }).ToArray()),
        };
    }
}
