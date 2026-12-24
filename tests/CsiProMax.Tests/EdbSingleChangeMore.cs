using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.E2k;
using CsiProMax.Model;

/// <summary>
/// The rest of the single-change list (the coordinator, 2026-12-23: SAFE's list has about 700 changes a file, ETABS's had no
/// materials, sections, assignments, object loads, design settings, stories, grids, mass source, groups or hinges). Objects of
/// our own stand far from the model, each with a first assignment of every kind saved, so that a change is one to something
/// the file has. Hinges and design preferences are changed field by field from the Engine's own forms.
/// </summary>
static partial class EdbSingleChangeMore
{
    const string Materials = "materials", Sections = "sections", Assigns = "assigns", Loads = "loads", Design = "design", Layout = "layout", Hinges = "hinges";
    const double X = 9000, Y = 9000;

    /// <summary>The list is written in kN and m; a model in mm (00-base) gets the same sizes and places in its own unit.
    /// Each word with its power of length: a depth 1, an area 2, a strength -2, a weight -3.</summary>
    static readonly Dictionary<string, int> Lengths = new(StringComparer.Ordinal)
    {
        ["lines"] = 1, ["points"] = 1, ["outlines"] = 1, ["quads"] = 1, ["depth"] = 1, ["width"] = 1, ["D"] = 1, ["B"] = 1, ["TF"] = 1, ["TW"] = 1, ["diameter"] = 1, ["area"] = 2, ["strand_area"] = 2,
        ["offset_i"] = 1, ["offset_j"] = 1, ["height"] = 1, ["splice_height"] = 1, ["base_elevation"] = 1, ["coordinate"] = 1, ["origin_x"] = 1, ["origin_y"] = 1, ["bubble_size"] = 1, ["width_left"] = 1, ["width_right"] = 1,
        ["COVER"] = 1, ["COVERTOP"] = 1, ["COVERBOTTOM"] = 1, ["CONFINEBARSPACING"] = 1, ["ATI"] = 2, ["ABI"] = 2, ["ATJ"] = 2, ["ABJ"] = 2, ["fc"] = -2, ["elastic_modulus"] = -2, ["unit_weight"] = -3,
        ["E"] = -2, ["FY"] = -2, ["FU"] = -2, ["Fy"] = -2, ["Fu"] = -2, ["WEIGHTPERVOLUME"] = -3, ["x"] = 1, ["y"] = 1, ["z"] = 1, ["MaxSpacing"] = 1, ["SegLength"] = 1, ["SpliceHt"] = 1, ["Thickness"] = 1, ["ZI"] = 1, ["ZJ"] = 1,
    };

    static double Metre(StructuralModel m) => m.Units.Length.ToUpperInvariant() switch { "MM" => 1000, "CM" => 100, _ => 1 };

    public static JsonNode InUnits(StructuralModel m, object args)
    {
        var node = JsonSerializer.SerializeToNode(args)!;
        if (Metre(m) is var metre && metre != 1) Scale(node, 0);
        return node;

        void Scale(JsonNode? n, int power)
        {
            if (n is JsonObject o)
                foreach (var (key, value) in o.ToList())
                {
                    // A story's height comes from the model in metres (Stories), so it is scaled as the new ones are.
                    var at = Lengths.GetValueOrDefault(key, power);
                    if (value is JsonValue v && at != 0 && Number(v) is { } x) o[key] = v.GetValueKind() == JsonValueKind.String ? E2kText.Number(x * Math.Pow(metre, at)) : x * Math.Pow(metre, at);
                    else Scale(value, at);
                }
            else if (n is JsonArray a)
                for (var i = 0; i < a.Count; i++)
                    if (a[i] is JsonValue v && power != 0 && Number(v) is { } x) a[i] = x * Math.Pow(metre, power); else Scale(a[i], power);
        }
        static double? Number(JsonValue v) => v.GetValueKind() == JsonValueKind.Number ? JsonSerializer.Deserialize<double>(v) : v.GetValueKind() == JsonValueKind.String && E2kNumber(v.GetValue<string>(), out var x) ? x : null;
    }

    static string Story(StructuralModel m) => m.Stories.Where(s => s.Height > 0).ToList() is var up && up.Count > 1 ? up[^2].Name : up[0].Name;
    static string LineAt(StructuralModel m, LineKind kind) =>
        m.LineAssigns.Where(a => m.Lines.Find(l => l.Label == a.Label) is { } l && l.Kind == kind && m.Points.Find(p => p.Name == l.PointI) is { } p && Math.Abs(p.X / Metre(m) - X) < 60 && Math.Abs(p.Y / Metre(m) - Y) < 60)
            .Select(a => $"{a.Label}@{a.Story}").FirstOrDefault() ?? throw new Exception($"no {kind} of our own");
    static string AreaAt(StructuralModel m, AreaKind kind) =>
        m.AreaAssigns.Where(a => m.Areas.Find(l => l.Label == a.Label) is { } l && l.Kind == kind && m.Points.Find(p => p.Name == l.PointNames[0]) is { } p && Math.Abs(p.X / Metre(m) - X) < 60 && Math.Abs(p.Y / Metre(m) - Y) < 60)
            .Select(a => $"{a.Label}@{a.Story}").FirstOrDefault() ?? throw new Exception($"no {kind} of our own");
    static string Joint(StructuralModel m) => m.Points.Where(p => Math.Abs(p.X / Metre(m) - X) < 1e-6 && Math.Abs(p.Y / Metre(m) - Y) < 1e-6).Select(p => $"{p.Name}@{Story(m)}").FirstOrDefault() ?? throw new Exception("no joint of our own");

    static object[] Stories(StructuralModel m, string? of = null, object? change = null) =>
        [.. m.Stories.Where(s => s.Height > 0).Select(s => s.Name == of ? change! : new { name = s.Name, height = s.Height / Metre(m), was = s.Name })];

    /// <summary>What the file gets first; one that is refused is left out and named.</summary>
    public static IEnumerable<(string Name, string Tool, Func<StructuralModel, object> Args)> Start(string concrete, string steel, string dead, string live)
    {
        yield return ("a beam", "add_beams", m => new { lines = new[] { new[] { X, Y, X + 6, Y } }, stories = new[] { Story(m) }, section = Beam(m) });
        yield return ("a column", "add_columns", m => new { points = new[] { new[] { X, Y } }, stories = new[] { Story(m) }, section = Beam(m) });
        yield return ("a slab", "add_slabs", m => new { outlines = new[] { new[] { new[] { X + 10, Y }, new[] { X + 16, Y }, new[] { X + 16, Y + 6 }, new[] { X + 10, Y + 6 } } }, stories = new[] { Story(m) }, section = "E-SLAB" });
        yield return ("a wall", "add_walls", m => new { lines = new[] { new[] { X + 20, Y, X + 26, Y } }, stories = new[] { Story(m) }, section = "E-WALL" });
        yield return ("concrete E-CON", "define_material", _ => new { name = "E-CON", fc = 30000, elastic_modulus = 3e7, unit_weight = 25 });
        yield return ("steel E-STL", "define_material_data", _ => new { name = "E-STL", type = "Steel", grade = "E-STL", values = new { WEIGHTPERVOLUME = 77, E = 210000000, U = 0.3, FY = 355000, FU = 510000 } });
        yield return ("rebar E-BAR", "define_material_data", _ => new { name = "E-BAR", type = "Rebar", grade = "E-BAR", values = new { WEIGHTPERVOLUME = 77, E = 200000000, U = 0.3, FY = 420000, FU = 620000 } });
        yield return ("tendon E-TEN", "define_material_data", _ => new { name = "E-TEN", type = "Tendon", values = new { E = 196500000, Fy = 1675000, Fu = 1860000 } });
        yield return ("bar size E-20", "define_rebar_size", _ => new { name = "E-20", area = 0.000314, diameter = 0.02 });
        yield return ("tendon section E-TS", "define_tendon_section", _ => new { name = "E-TS", material = "E-TEN", strand_area = 0.00014 });
        yield return ("column section E-COL", "define_frame_section", _ => new { name = "E-COL", kind = "column", depth = 0.6, width = 0.6, material = "E-CON" });
        yield return ("beam section E-BM", "define_frame_section", _ => new { name = "E-BM", kind = "beam", depth = 0.7, width = 0.3, material = "E-CON" });
        yield return ("steel section E-I", "define_frame_shape", _ => new { name = "E-I", shape = "Steel I/Wide Flange", material = "E-STL", dims = new { D = 0.5, B = 0.2, TF = 0.016, TW = 0.01 } });
        yield return ("circle E-CIR", "define_frame_shape", _ => new { name = "E-CIR", shape = "Concrete Circle", material = "E-CON", dims = new { D = 0.6 } });
        yield return ("tee E-TEE", "define_frame_shape", _ => new { name = "E-TEE", shape = "Concrete Tee", material = "E-CON", dims = new { D = 0.7, B = 1.2, TF = 0.2, TW = 0.3 } });
        yield return ("group E-GR", "define_group", _ => new { name = "E-GR", color = "Blue" });
        yield return ("group of the beam", "assign_group_data", m => new { group = "E-GR", objects = new[] { LineAt(m, LineKind.Beam) } });
        yield return ("section cut E-SC", "define_section_cut", _ => new { name = "E-SC", group = "E-GR" });
        yield return ("mass source E-MS", "define_mass_source", _ => new { name = "E-MS", add = true, elements = true, loads = new[] { new { pattern = dead, factor = 0.5 } }, lateral = true });
        yield return ("pier E-P", "define_pier_spandrel", _ => new { kind = "pier", name = "E-P" });
        yield return ("spandrel E-S", "define_pier_spandrel", _ => new { kind = "spandrel", name = "E-S" });
        yield return ("pier E-P on the wall", "assign_pier_spandrel_data", m => new { objects = new[] { AreaAt(m, AreaKind.Wall) }, pier = "E-P" });
        yield return ("grid system E-G", "define_grid_system", _ => new { name = "E-G", type = "Cartesian", origin_x = 5, origin_y = 6, rotation = 0, grids = new[] { new { label = "E1", direction = "X", coordinate = 0.0 }, new { label = "E2", direction = "X", coordinate = 6.0 }, new { label = "EA", direction = "Y", coordinate = 0.0 } } });
        yield return ("strip E-ST", "define_strip", m => new { name = "E-ST", story = Story(m), layer = "A", points = new[] { new[] { X + 10, Y + 3 }, new[] { X + 16, Y + 3 } }, width_left = 1, width_right = 1 });
        yield return ("load set E-SET", "define_table_rows", _ => new { table = "Shell Uniform Load Sets", name = "E-SET", rows = new[] { new { LoadPattern = dead, LoadValue = "1" } } });
        // The first assignment of each kind.
        yield return ("the beam's releases, angle, modifiers and offsets", "assign_frame_data", m => new { objects = new[] { LineAt(m, LineKind.Beam) }, release_i = new[] { "M3" }, release_j = new[] { "M3" }, angle = 10, modifiers = new { I3MOD = 0.35, JMOD = 0.01 }, offset_i = 0.2, offset_j = 0.2, rigid_zone = 0.5 });
        yield return ("the slab's modifiers and spring", "assign_shell_data", m => new { objects = new[] { AreaAt(m, AreaKind.Floor) }, modifiers = new { M11MOD = 0.25, M22MOD = 0.25 }, spring = "E-Sarea" });
        yield return ("the wall's modifiers", "assign_shell_data", m => new { objects = new[] { AreaAt(m, AreaKind.Wall) }, modifiers = new { F11MOD = 0.35, F22MOD = 0.35 } });
        yield return ("the joint's restraint", "assign_joint_data", m => new { objects = new[] { Joint(m) }, restraint = new[] { "UX", "UY" } });
        yield return ("the slab's diaphragm", "assign_diaphragm_data", m => new { objects = new[] { AreaAt(m, AreaKind.Floor) }, diaphragm = "E-D" });
        foreach (var (table, on, rows) in Tables()) yield return (table, on == "joint" ? "assign_joint_data" : on is "floor" or "wall" ? "assign_shell_data" : "assign_frame_data", m => new { objects = new[] { On(m, on) }, tables = new Dictionary<string, object> { [table] = new[] { rows[0] } } });
        foreach (var (kind, on, values, _, dir) in ObjectLoads()) yield return ("load " + kind + " " + string.Join(" ", values.Keys), "assign_object_loads", m => Load(m, kind, dead, on, values, dir));
        foreach (var (table, name, rows) in EtabsHingeRoundTrip.All()) yield return ("hinge " + name, "define_table_rows", _ => new { table, name, rows = Of(rows, concrete) });
    }

    static List<Dictionary<string, string>> Of(List<Dictionary<string, string>> rows, string concrete) =>
        [.. rows.Select(r => r.ToDictionary(k => k.Key, k => k.Key == "Material" && k.Value.Length == 0 ? concrete : k.Value))];
    static string Beam(StructuralModel m) => m.FrameSections.First(s => m.Materials.Find(x => x.Name == s.Material)?.IsConcrete == true).Name;
    static string On(StructuralModel m, string on) => on switch { "joint" => Joint(m), "floor" => AreaAt(m, AreaKind.Floor), "wall" => AreaAt(m, AreaKind.Wall), "column" => LineAt(m, LineKind.Column), _ => LineAt(m, LineKind.Beam) };
    static object Load(StructuralModel m, string kind, string pattern, string on, Dictionary<string, double> values, string? dir, string how = "replace") =>
        dir is null ? new { kind, pattern, objects = new[] { On(m, on) }, values, how } : new { kind, pattern, objects = new[] { On(m, on) }, values, dir, how };

    static Dictionary<string, string> R(params string[] pairs) => Enumerable.Range(0, pairs.Length / 2).ToDictionary(k => pairs[2 * k], k => pairs[2 * k + 1]);

    /// <summary>ETABS's assignment tables the Engine's forms write, each with the row the file gets and the rows it is changed to.</summary>
    static IEnumerable<(string Table, string On, Dictionary<string, string>[] Rows)> Tables()
    {
        yield return ("Frame Assignments - Additional Mass", "beam", [R("AddedMass", "0.05"), R("AddedMass", "0.08")]);
        yield return ("Frame Assignments - Output Stations", "beam", [R("StationOpt", "Min Stations", "MinStations", "7"), R("StationOpt", "Min Stations", "MinStations", "9"), R("StationOpt", "Max Spacing", "MaxSpacing", "0.5")]);
        yield return ("Frame Assignments - Insertion Point", "beam", [R("Mirror2", "Yes", "OffsetCSys", "Global", "ZI", "0.05", "ZJ", "0.05"), R("Mirror2", "No", "OffsetCSys", "Global", "ZI", "-0.1", "ZJ", "-0.1")]);
        yield return ("Frame Assignments - Floor Cracking", "beam", [R("Consider", "Yes"), R("Consider", "No")]);
        yield return ("Frame Assignments - Frame Auto Mesh Options", "beam", [R("AutoMesh", "Yes", "AtIntJoints", "Yes", "AtIntersect", "No", "MinNumber", "Yes", "NumSegments", "3", "MaxLength", "No"), R("AutoMesh", "Yes", "AtIntJoints", "Yes", "AtIntersect", "Yes", "MinNumber", "No", "MaxLength", "Yes", "SegLength", "1.5"), R("AutoMesh", "No")]);
        yield return ("Frame Assignments - Material Overwrites", "beam", [R("Material", "E-CON"), R("Material", "E-STL")]);
        yield return (AssignTables.PartialFixity, "column", [R("M3ISpring", "100"), R("M3ISpring", "200")]);
        yield return ("Frame Assignments - Tension and Compression Limits", "column", [R("IncludeTens", "Yes", "TensLimit", "0", "IncludeComp", "No"), R("IncludeTens", "No", "IncludeComp", "Yes", "CompLimit", "-50")]);
        yield return ("Frame Assignments - Column Splice Overwrites", "column", [R("SpliceOpt", "User", "SpliceHt", "1"), R("SpliceOpt", "User", "SpliceHt", "1.2")]);
        yield return ("Frame Assignments - Rebar Ratio For Creep Analysis", "column", [R("RebarOpt", "User Defined", "UserRatio", "0.01"), R("RebarOpt", "User Defined", "UserRatio", "0.02"), R("RebarOpt", "From Section")]);
        yield return ("Area Assignments - Additional Mass", "floor", [R("AddedMass", "0.02"), R("AddedMass", "0.05")]);
        yield return ("Area Assignments - Auto Edge Constraints", "floor", [R("Constraint", "Yes"), R("Constraint", "No")]);
        yield return ("Area Assignments - Local Axes", "floor", [R("Angle", "30"), R("Angle", "45"), R("Angle", "0")]);
        yield return ("Area Assignments - Material Overwrites", "floor", [R("Material", "E-CON")]);
        yield return ("Area Assignments - Floor Cracking", "floor", [R("Consider", "Yes"), R("Consider", "No")]);
        yield return ("Area Assignments - Edge Releases", "floor", [R("EdgeNumber", "2", "RBending", "Yes", "SBending", "0", "RInShear", "No"), R("EdgeNumber", "3", "RBending", "Yes", "SBending", "5", "RInShear", "Yes", "SInShear", "0")]);
        yield return ("Area Assignments - Insertion Point", "floor", [R("CardinalPt", "Top"), R("CardinalPt", "Bottom"), R("CardinalPt", "Middle")]);
        yield return ("Area Assignments - Thickness Overwrites", "wall", [R("PointNumber", "1", "Thickness", "0.3"), R("PointNumber", "1", "Thickness", "0.35")]);
        yield return ("Area Assignments - Wall Auto Mesh Options", "wall", [R("MeshOption", "User Defined", "Nv", "3", "Nh", "2"), R("MeshOption", "User Defined", "Nv", "4", "Nh", "4")]);
        yield return ("Area Assignments - Wall Rebar Ratio for Creep Analysis", "wall", [R("RebarOption", "User Defined", "UserRatio", "0.004"), R("RebarOption", "User Defined", "UserRatio", "0.008")]);
        yield return ("Joint Assignments - Additional Mass", "joint", [R("MassXY", "1.5", "MassZ", "0"), R("MassXY", "2.5", "MassZ", "1", "MMIZ", "3")]);
        yield return ("Joint Assignments - Floor Meshing Option", "joint", [R("IncludeInMesh", "Yes"), R("IncludeInMesh", "No")]);
    }

    static Dictionary<string, double> V(params (string, double)[] v) => v.ToDictionary(x => x.Item1, x => x.Item2);

    /// <summary>One load of each kind on an object, and the values it is changed to.</summary>
    static IEnumerable<(string Kind, string On, Dictionary<string, double> First, Dictionary<string, double> Then, string? Dir)> ObjectLoads()
    {
        yield return ("joint_force", "joint", V(("fz", -10)), V(("fx", 5), ("fz", -20), ("mz", 2)), null);
        yield return ("joint_displacement", "joint", V(("uz", -0.01)), V(("uz", -0.02), ("rx", 0.001)), null);
        yield return ("joint_temperature", "joint", V(("temperature", 10)), V(("temperature", 25)), null);
        yield return ("frame_point", "beam", V(("value", 10), ("distance", 0.5)), V(("value", 15), ("distance", 0.25)), "GRAV");
        yield return ("frame_trapezoid", "beam", V(("start", 2), ("end", 4), ("from", 0), ("to", 1)), V(("start", 3), ("end", 1), ("from", 0.25), ("to", 0.75)), "GRAV");
        yield return ("frame_uniform", "column", V(("value", 2)), V(("value", 5)), "X");
        yield return ("frame_temperature", "beam", V(("temperature", 20)), V(("temperature", 35)), null);
        yield return ("shell_uniform", "floor", V(("value", 2)), V(("value", 3.5)), "GRAV");
        yield return ("shell_temperature", "floor", V(("temperature", 20)), V(("temperature", 35)), null);
        yield return ("shell_uniform", "wall", V(("value", 1)), V(("value", 1.5)), "3");
    }

    /// <summary>A number a tenth larger (a whole one, one more), Yes for No; null for what has no other value we know.</summary>
    static string? Other(string value) => value switch
    {
        "Yes" => "No", "No" => "Yes",
        _ when int.TryParse(value, out var n) => (n + 1).ToString(),
        _ when E2kNumber(value, out var x) => (x * 1.1).ToString("R", System.Globalization.CultureInfo.InvariantCulture),
        _ => null,
    };
    static bool E2kNumber(string v, out double x) => double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out x);

    public static IEnumerable<(string Part, string Name, string Tool, object Args)> Changes(StructuralModel m, string concrete, string steel, string dead, string live)
    {
        // Materials.
        foreach (var (what, args) in new (string, object)[]
        {
            ("E-CON given another strength", new { name = "E-CON", was = "E-CON", fc = 40000, elastic_modulus = 3e7, unit_weight = 25 }), ("E-CON given another E", new { name = "E-CON", was = "E-CON", fc = 30000, elastic_modulus = 3.3e7, unit_weight = 25 }),
            ("E-CON given another weight", new { name = "E-CON", was = "E-CON", fc = 30000, elastic_modulus = 3e7, unit_weight = 24 }), ("E-CON given another Poisson's ratio", new { name = "E-CON", was = "E-CON", fc = 30000, elastic_modulus = 3e7, unit_weight = 25, poisson = 0.18 }),
        }) yield return (Materials, what, "define_material", args);
        foreach (var (name, type, values) in new[] { ("E-STL", "Steel", new[] { "WEIGHTPERVOLUME", "E", "U", "FY", "FU" }), ("E-BAR", "Rebar", ["WEIGHTPERVOLUME", "E", "FY", "FU"]), ("E-TEN", "Tendon", ["E", "Fy", "Fu"]) })
            foreach (var k in values)
                yield return (Materials, $"{name} given another {k}", "define_material_data", new { name, was = name, type, values = new Dictionary<string, double> { [k] = k.ToUpperInvariant() switch { "E" => 2.05e8, "U" => 0.28, "WEIGHTPERVOLUME" => 78, "FY" => name == "E-TEN" ? 1700000 : 390000, _ => name == "E-TEN" ? 1900000 : 640000 } } });
        foreach (var (what, table, row) in new[] { ("damping", "Damping Parameters", R("ModalRatio", "0.02")), ("notes", "General", R("Notes", "changed")), ("colour", "General", R("Color", "Red")) })
            foreach (var name in new[] { "E-CON", "E-STL" })
                yield return (Materials, $"{name} given {what}", "define_material_data", new { name, was = name, type = name == "E-CON" ? "Concrete" : "Steel", values = new { }, tables = new Dictionary<string, object> { [table] = new[] { row } } });
        yield return (Materials, "E-STL kinematic to isotropic", "define_material_data", new { name = "E-STL", was = "E-STL", type = "Steel", values = new { }, texts = new { HYSTYPE = "Isotropic" } });
        yield return (Materials, "bar size E-20 given another area", "define_rebar_size", new { name = "E-20", area = 0.00038, diameter = 0.022 });
        yield return (Materials, "bar size E-20 deleted", "define_rebar_size", new { name = "E-20", delete = true });
        yield return (Materials, "tendon section E-TS given another area", "define_tendon_section", new { name = "E-TS", material = "E-TEN", strand_area = 0.00015 });
        yield return (Materials, "tendon section E-TS deleted", "define_tendon_section", new { name = "E-TS", delete = true });

        // Frame sections, their modifiers and rebar.
        foreach (var (name, kind) in new[] { ("E-COL", "column"), ("E-BM", "beam") })
        {
            yield return (Sections, $"{name} resized", "define_frame_section", new { name, was = name, kind, depth = 0.8, width = 0.4, material = "E-CON" });
            yield return (Sections, $"{name} of another material", "define_frame_section", new { name, was = name, kind, depth = 0.6, width = 0.6, material = concrete });
            yield return (Sections, $"{name} made a {(kind == "beam" ? "column" : "beam")}", "define_frame_section", new { name, was = name, kind = kind == "beam" ? "column" : "beam", depth = 0.6, width = 0.6, material = "E-CON" });
        }
        foreach (var (key, value) in new (string, object)[] { ("COVER", 0.05), ("PATTERN", "R-5-4"), ("PATTERN", "R-6-5"), ("TRANSREINF", "SPIRAL"), ("DESIGNCHECK", "CHECK"), ("CONFINEBARSPACING", 0.1), ("NUMCONFINEBARS3", 4), ("NUMCONFINEBARS2", 4), ("LONGBARMATERIAL", "E-BAR"), ("CONFINEBARMATERIAL", "E-BAR") })
            yield return (Sections, $"E-COL rebar {key} {value}", "define_frame_rebar", new { section = "E-COL", values = new Dictionary<string, object> { [key] = value } });
        yield return (Sections, "E-COL rebar bar size", "define_frame_rebar", new { section = "E-COL", values = new { COVER = 0.045 }, sizes = new { BarSizeLong = "E-20", BarSizeCorn = "E-20" } });
        foreach (var (key, value) in new (string, object)[] { ("COVERTOP", 0.05), ("COVERBOTTOM", 0.05), ("ATI", 0.001), ("ABI", 0.001), ("ATJ", 0.001), ("ABJ", 0.001), ("LONGBARMATERIAL", "E-BAR") })
            yield return (Sections, $"E-BM rebar {key} {value}", "define_frame_rebar", new { section = "E-BM", values = new Dictionary<string, object> { [key] = value } });
        object Shape(string name, string shape, string material, object dims, object? modifiers = null, object? extras = null) => new { name, was = name, shape, material, dims, modifiers = modifiers ?? new { }, extras = extras ?? new { } };
        var i = new { D = 0.5, B = 0.2, TF = 0.016, TW = 0.01 };
        yield return (Sections, "E-I resized", "define_frame_shape", Shape("E-I", "Steel I/Wide Flange", "E-STL", new { D = 0.6, B = 0.22, TF = 0.019, TW = 0.012 }));
        yield return (Sections, "E-I given modifiers", "define_frame_shape", Shape("E-I", "Steel I/Wide Flange", "E-STL", i, new { I3MOD = 0.9 }));
        yield return (Sections, "E-I given notes and a colour", "define_frame_shape", Shape("E-I", "Steel I/Wide Flange", "E-STL", i, null, new { Color = "Cyan", Notes = "changed" }));
        yield return (Sections, "E-I made a channel", "define_frame_shape", Shape("E-I", "Steel Channel", "E-STL", new { D = 0.3, B = 0.1, TF = 0.016, TW = 0.01 }));
        yield return (Sections, "E-I made a tube", "define_frame_shape", Shape("E-I", "Steel Tube", "E-STL", new { D = 0.3, B = 0.3, TF = 0.012, TW = 0.012 }));
        yield return (Sections, "E-CIR resized", "define_frame_shape", Shape("E-CIR", "Concrete Circle", "E-CON", new { D = 0.8 }));
        yield return (Sections, "E-CIR made a rectangle", "define_frame_shape", Shape("E-CIR", "Concrete Rectangular", "E-CON", new { D = 0.8, B = 0.5 }));
        yield return (Sections, "E-TEE resized", "define_frame_shape", Shape("E-TEE", "Concrete Tee", "E-CON", new { D = 0.8, B = 1.5, TF = 0.25, TW = 0.4 }));

        // Assignments to objects.
        string[] beam = [LineAt(m, LineKind.Beam)], column = [LineAt(m, LineKind.Column)], floor = [AreaAt(m, AreaKind.Floor)], wall = [AreaAt(m, AreaKind.Wall)], joint = [Joint(m)];
        foreach (var (what, args) in new (string, object)[]
        {
            ("releases changed", new { objects = beam, release_i = new[] { "M2", "M3" }, release_j = new[] { "T", "M3" } }), ("releases taken off", new { objects = beam, release_i = Array.Empty<string>(), release_j = Array.Empty<string>() }),
            ("P released", new { objects = beam, release_i = new[] { "P" }, release_j = Array.Empty<string>() }), ("angle changed", new { objects = beam, angle = 30 }), ("angle taken off", new { objects = beam, angle = 0 }),
            ("insertion point 2", new { objects = beam, cardinal = 2 }), ("insertion point 10", new { objects = beam, cardinal = 10 }), ("modifiers changed", new { objects = beam, modifiers = new { I3MOD = 0.5, I2MOD = 0.5, AMOD = 0.8 } }),
            ("end offsets changed", new { objects = beam, offset_i = 0.3, offset_j = 0.1, rigid_zone = 1 }), ("end offsets taken off", new { objects = beam, offset_i = 0, offset_j = 0, rigid_zone = 0 }), ("given a line spring", new { objects = beam, spring = "E-Sline" }),
        }) yield return (Assigns, "beam " + what, "assign_frame_data", args);
        yield return (Assigns, "column given another section", "set_section", new { frames = column, section = "E-COL" });
        yield return (Assigns, "beam given another section", "set_section", new { frames = beam, section = "E-BM" });
        yield return (Assigns, "slab given another section", "set_section", new { areas = floor, section = "E-RIB" });
        yield return (Assigns, "slab given a deck", "set_section", new { areas = floor, section = "E-DECK" });
        foreach (var (what, args) in new (string, object)[]
        {
            ("slab modifiers changed", new { objects = floor, modifiers = new { M11MOD = 0.5, M22MOD = 0.5, M12MOD = 0.1 } }), ("slab spring taken off", new { objects = floor, spring = "" }), ("slab made an opening", new { objects = floor, opening = true }),
            ("wall modifiers changed", new { objects = wall, modifiers = new { F11MOD = 0.7, F22MOD = 0.7, M22MOD = 0.1 } }), ("wall made an opening", new { objects = wall, opening = true }),
        }) yield return (Assigns, what, "assign_shell_data", args);
        yield return (Assigns, "joint restraint changed", "assign_joint_data", new { objects = joint, restraint = new[] { "UX", "UY", "UZ", "RZ" } });
        yield return (Assigns, "joint restraint taken off", "assign_joint_data", new { objects = joint, restraint = Array.Empty<string>() });
        yield return (Assigns, "joint given a point spring", "assign_joint_data", new { objects = joint, spring = "E-Spoint" });
        yield return (Assigns, "slab taken off its diaphragm", "assign_diaphragm_data", new { objects = floor, diaphragm = "" });
        yield return (Assigns, "joint given a diaphragm", "assign_diaphragm_data", new { objects = joint, joints = true, diaphragm = "E-D" });
        yield return (Assigns, "wall pier taken off", "assign_pier_spandrel_data", new { objects = wall, pier = "None" });
        yield return (Assigns, "wall given a spandrel", "assign_pier_spandrel_data", new { objects = wall, spandrel = "E-S" });
        yield return (Assigns, "slab given a load set", "assign_shell_load_set", new { objects = floor, set = "E-SET" });
        foreach (var (table, on, rows) in Tables())
        {
            var tool = on == "joint" ? "assign_joint_data" : on is "floor" or "wall" ? "assign_shell_data" : "assign_frame_data";
            foreach (var row in rows.Skip(1)) yield return (Assigns, $"{on}: {table} {string.Join(" ", row.Values)}", tool, new { objects = new[] { On(m, on) }, tables = new Dictionary<string, object> { [table] = new[] { row } } });
            yield return (Assigns, $"{on}: {table} taken off", tool, new { objects = new[] { On(m, on) }, tables = new Dictionary<string, object> { [table] = Array.Empty<object>() } });
        }

        // Object loads: other values, one more, another pattern, taken off.
        foreach (var (kind, on, first, then, dir) in ObjectLoads())
        {
            yield return (Loads, $"{kind} on the {on} changed", "assign_object_loads", Load(m, kind, dead, on, then, dir));
            yield return (Loads, $"{kind} on the {on} added to", "assign_object_loads", Load(m, kind, dead, on, then, dir, "add"));
            yield return (Loads, $"{kind} on the {on} in another pattern", "assign_object_loads", Load(m, kind, live, on, then, dir));
            yield return (Loads, $"{kind} on the {on} deleted", "assign_object_loads", Load(m, kind, dead, on, first, dir, "delete"));
        }
        yield return (Loads, "load set E-SET given another value", "define_table_rows", new { table = "Shell Uniform Load Sets", name = "E-SET", rows = new[] { new { LoadPattern = dead, LoadValue = "2" } } });
        yield return (Loads, "load set E-SET given a second pattern", "define_table_rows", new { table = "Shell Uniform Load Sets", name = "E-SET", rows = new[] { new { LoadPattern = dead, LoadValue = "1" }, new { LoadPattern = live, LoadValue = "3" } } });

        // Design: each preference of each design's code, field by field, then every other code.
        foreach (var kind in ProgramForms.Designs(m.Target))
        {
            var code = ProgramForms.Code(m, kind.Kind);
            var table = kind.TablePrefix + code;
            if (code.Length > 0 && ProgramForms.HasForm(m.Target, table))
                foreach (var (field, value) in ProgramForms.Values(m, table))
                    if ((field.Key == "BarSize" ? "E-20" : Other(value)) is { } other) yield return (Design, $"{table}: {field.Label} {value} to {other}", "set_program_form", new { table, values = new Dictionary<string, string> { [field.Key] = other } });
            foreach (var c in ProgramForms.Codes(m.Target, kind.Kind).Where(c => c != code && !(kind.Kind == "shear_wall" && c == ProgramForms.CompositeWallCode))) yield return (Design, $"{kind.Kind} design code {c}", "set_program_form", new { design = kind.Kind, code = c });
        }
        yield return (Design, "strip E-ST widened", "define_strip", new { name = "E-ST", story = Story(m), layer = "A", points = new[] { new[] { X + 10, Y + 3 }, new[] { X + 16, Y + 3 } }, width_left = 1.5, width_right = 1.2 });
        yield return (Design, "strip E-ST on layer B", "define_strip", new { name = "E-ST", story = Story(m), layer = "B", points = new[] { new[] { X + 10, Y + 3 }, new[] { X + 16, Y + 3 } }, width_left = 1, width_right = 1 });
        yield return (Design, "strip E-ST a middle strip", "define_strip", new { name = "E-ST", story = Story(m), layer = "A", design_type = "Middle", points = new[] { new[] { X + 10, Y + 3 }, new[] { X + 16, Y + 3 } }, width_left = 1, width_right = 1 });
        yield return (Design, "strip E-ST deleted", "define_strip", new { name = "E-ST", story = Story(m), delete = true });
        foreach (var method in new[] { "None", "User", "Curves", "Stories" })
            yield return (Design, $"live load reduction {method}", "set_live_load_reduction", method switch { "Curves" => new { method, curves = new[] { new { points = new[] { new[] { 0.0, 1.0 }, [40.0, 0.8] } } } }, "Stories" => new { method, stories = new[] { new[] { 1.0, 1.0 }, [2.0, 0.9] } }, "User" => (object)new { method, single = 0.5, multiple = 0.4 }, _ => new { method } });

        // Stories, grids, groups, cuts, labels, mass source, P-Delta.
        var (top, below) = (m.Stories.First(s => s.Height > 0), m.Stories[1]);
        yield return (Layout, "story made higher", "define_stories", new { stories = Stories(m, below.Name, new { name = below.Name, height = below.Height / Metre(m) + 0.5, was = below.Name }) });
        yield return (Layout, "top story made lower", "define_stories", new { stories = Stories(m, top.Name, new { name = top.Name, height = top.Height / Metre(m) * 0.9, was = top.Name }) });
        yield return (Layout, "story renamed", "define_stories", new { stories = Stories(m, below.Name, new { name = "E-LEVEL", height = below.Height / Metre(m), was = below.Name }) });
        yield return (Layout, "story made a master story", "define_stories", new { stories = Stories(m, below.Name, new { name = below.Name, height = below.Height / Metre(m), was = below.Name, master = true }) });
        yield return (Layout, "story coloured", "define_stories", new { stories = Stories(m, below.Name, new { name = below.Name, height = below.Height / Metre(m), was = below.Name, color = "#ff8000" }) });
        yield return (Layout, "story spliced", "define_stories", new { stories = Stories(m, below.Name, new { name = below.Name, height = below.Height / Metre(m), was = below.Name, splice = true, splice_height = 1 }) });
        yield return (Layout, "story added on top", "define_stories", new { stories = Stories(m).Concat([new { name = "E-ROOF", height = 3.0 }]).ToArray() });
        yield return (Layout, "story added above the base", "define_stories", new { stories = new object[] { new { name = "E-LOW", height = 3.0 } }.Concat(Stories(m)).ToArray() });
        yield return (Layout, "story added between", "define_stories", new { stories = Stories(m).Take(1).Append(new { name = "E-MID", height = 3.0 }).Concat(Stories(m).Skip(1)).ToArray() });
        yield return (Layout, "top story deleted", "define_stories", new { stories = Stories(m).Skip(1).ToArray() });
        yield return (Layout, "second story deleted", "define_stories", new { stories = Stories(m).Where((_, k) => k != 1).ToArray() });
        yield return (Layout, "base renamed", "define_stories", new { stories = Stories(m), base_name = "E-BASE" });
        yield return (Layout, "base elevation changed", "define_stories", new { stories = Stories(m), base_elevation = -1 });

        object Grid(string label, string direction, double coordinate, bool visible = true, string bubble = "End") => new { label, direction, coordinate, visible, bubble };
        object System(object[] grids, double x = 5, double y = 6, double turn = 0, double bubble = 1.25) => new { name = "E-G", type = "Cartesian", origin_x = x, origin_y = y, rotation = turn, bubble_size = bubble, grids };
        object[] own = [Grid("E1", "X", 0), Grid("E2", "X", 6), Grid("EA", "Y", 0)];
        foreach (var (what, args) in new (string, object)[]
        {
            ("line moved", System([Grid("E1", "X", 0), Grid("E2", "X", 7.5), Grid("EA", "Y", 0)])), ("line renamed", System([Grid("E1", "X", 0), Grid("E9", "X", 6), Grid("EA", "Y", 0)])), ("line deleted", System([Grid("E1", "X", 0), Grid("EA", "Y", 0)])),
            ("line hidden", System([Grid("E1", "X", 0), Grid("E2", "X", 6, false), Grid("EA", "Y", 0)])), ("bubble at the start", System([Grid("E1", "X", 0), Grid("E2", "X", 6, true, "Start"), Grid("EA", "Y", 0)])), ("line added", System([.. own, Grid("EB", "Y", 5)])),
            ("origin moved", System(own, 8, 9)), ("turned", System(own, turn: 30)), ("bubbles larger", System(own, bubble: 2)),
        }) yield return (Layout, "grid system E-G: " + what, "define_grid_system", args);
        yield return (Layout, "grid system E-G deleted", "define_grid_system", new { name = "E-G", delete = true });

        yield return (Layout, "group E-GR renamed", "define_group", new { name = "E-GR2", was = "E-GR", color = "Blue" });
        yield return (Layout, "group E-GR coloured", "define_group", new { name = "E-GR", was = "E-GR", color = "Red" });
        yield return (Layout, "group E-GR deleted", "define_group", new { name = "E-GR", delete = true });
        yield return (Layout, "group E-GR given the column", "assign_group_data", new { group = "E-GR", objects = column });
        yield return (Layout, "group E-GR given the joint", "assign_group_data", new { group = "E-GR", objects = joint, joints = true });
        yield return (Layout, "group E-GR without the beam", "assign_group_data", new { group = "E-GR", objects = beam, remove = true });
        foreach (var (what, args) in new (string, object)[]
        {
            ("turned", new { name = "E-SC", group = "E-GR", rot_z = 30 }), ("at another place", new { name = "E-SC", group = "E-GR", user_location = true, x = 1, y = 2, z = 3 }), ("for design", new { name = "E-SC", group = "E-GR", result_type = "Design", design_type = "Wall" }),
            ("by a quadrilateral", new { name = "E-SC", group = "All", defined_by = "Quadrilateral", quads = new[] { new[] { new[] { 0.0, 0, 1 }, [5.0, 0, 1], [5.0, 5, 1], [0.0, 5, 1] } } }), ("deleted", new { name = "E-SC", delete = true }),
        }) yield return (Layout, "section cut E-SC " + what, "define_section_cut", args);
        foreach (var kind in new[] { ("pier", "E-P"), ("spandrel", "E-S") })
        {
            yield return (Layout, $"{kind.Item1} {kind.Item2} renamed", "define_pier_spandrel", new { kind = kind.Item1, name = kind.Item2 + "2", was = kind.Item2 });
            yield return (Layout, $"{kind.Item1} {kind.Item2} deleted", "define_pier_spandrel", new { kind = kind.Item1, name = kind.Item2, delete = true });
        }
        yield return (Layout, "spandrel E-S multistory", "define_pier_spandrel", new { kind = "spandrel", name = "E-S", multistory = true });
        object[] mass = [new { pattern = dead, factor = 0.5 }];
        foreach (var (what, args) in new (string, object)[]
        {
            ("other factors", new { name = "E-MS", was = "E-MS", elements = true, loads = new[] { new { pattern = dead, factor = 1.0 }, new { pattern = live, factor = 0.25 } }, lateral = true }), ("without elements", new { name = "E-MS", was = "E-MS", elements = false, loads = mass, lateral = true }),
            ("without added mass", new { name = "E-MS", was = "E-MS", elements = true, added_mass = false, loads = mass, lateral = true }), ("vertical too", new { name = "E-MS", was = "E-MS", elements = true, loads = mass, lateral = true, vertical = true }),
            ("not lumped at stories", new { name = "E-MS", was = "E-MS", elements = true, loads = mass, lateral = true, lump = false }), ("moved", new { name = "E-MS", was = "E-MS", elements = true, loads = mass, lateral = true, move = true, move_x = 0.05, move_y = 0.05 }),
            ("made the default", new { name = "E-MS", was = "E-MS", elements = true, loads = mass, lateral = true, @default = true }), ("renamed", new { name = "E-MS2", was = "E-MS", elements = true, loads = mass, lateral = true }),
        }) yield return (Layout, "mass source E-MS " + what, "define_mass_source", args);
        yield return (Layout, "mass source E-MS deleted", "delete_definition", new { kind = "mass_source", name = "E-MS" });
        yield return (Layout, "P-Delta none", "define_pdelta", new { method = "none" });
        yield return (Layout, "P-Delta from mass", "define_pdelta", new { method = "non-iterative" });
        yield return (Layout, "P-Delta from loads", "define_pdelta", new { method = "iterative", loads = new[] { new { pattern = dead, factor = 1.2 }, new { pattern = live, factor = 0.5 } } });
        yield return (Layout, "diaphragm E-D deleted", "define_diaphragm", new { name = "E-D", delete = true });

        // Hinges: each field of the first row and of one later row, as the Engine's own form gives them. The form shows no negative side
        // of a symmetric hinge and writes it as the mirror of the positive one, gives a scale factor with a yield value switched off,
        // and offers the length only for a hinge by curvature or strain (ETABS's own words on its table's length fields).
        foreach (var (table, name, raw) in EtabsHingeRoundTrip.All())
        {
            var rows = Of(raw, concrete);
            foreach (var at in new[] { 0, rows.Count - 1 }.Distinct())
                foreach (var (key, value) in rows[at])
                {
                    if (key is "FiberNum" or "Point" || Other(value) is not { } other) continue;
                    var changed = rows.Select(r => new Dictionary<string, string>(r)).ToList();
                    changed[at][key] = other;
                    var symmetric = rows[0].GetValueOrDefault("IsSymmetric") == "Yes" && key != "IsSymmetric";
                    // The form shows no negative factor of a symmetric hinge either; and ETABS keeps no mark for one that is not symmetric but in
                    // its values (GP9a), so that change comes with a value of the negative side.
                    if (symmetric && key is "FDNegForSF" or "FDNegDispSF") continue;
                    if (symmetric && key is "FDPosForSF" or "FDPosDispSF" && changed[at].ContainsKey(key.Replace("Pos", "Neg"))) changed[at][key.Replace("Pos", "Neg")] = other;
                    if (key == "IsSymmetric" && other == "No" && changed[at].TryGetValue("CPNeg", out var cp) && Other(cp) is { } further) changed[at]["CPNeg"] = further;
                    if (symmetric && (key.EndsWith("Neg", StringComparison.Ordinal) || rows[at].GetValueOrDefault("Point")?.EndsWith('-') == true && key is "Force" or "Displ")) continue;
                    if (symmetric && key.EndsWith("Pos", StringComparison.Ordinal) && changed[at].ContainsKey(key[..^3] + "Neg")) changed[at][key[..^3] + "Neg"] = "-" + other;
                    if (symmetric && key is "Force" or "Displ" && changed.Find(r => r.GetValueOrDefault("Point") == rows[at]["Point"] + "-") is { } mirror) mirror[key] = "-" + other;
                    // ETABS takes a degrading energy factor above 0 and up to 1 (its own words, GP9a of 2026-12-23).
                    if (key is "DegTensf0" or "DegTensf1" or "DegTensf2") changed[at][key] = other = "0.9";
                    if (rows[0].GetValueOrDefault("DegSym") == "Yes" && key.StartsWith("DegComp", StringComparison.Ordinal)) continue;
                    if (rows[0].GetValueOrDefault("DegSym") == "Yes" && key.StartsWith("DegTens", StringComparison.Ordinal)) changed[at][key.Replace("Tens", "Comp")] = other;
                    if (key == "UseYldForce") foreach (var k in table.Contains("Parametric") ? ["FSFTens", "FSFComp", "FSFBend2", "FSFBend3"] : new[] { "FDPosForSF", "FDNegForSF" }) if (other == "No") changed[0][k] = "0.0001"; else changed[0].Remove(k);
                    if (key == "UseYldDispl") foreach (var k in new[] { "FDPosDispSF", "FDNegDispSF" }) if (other == "No") changed[0][k] = "1"; else changed[0].Remove(k);
                    if (key == "SSRelLen" && changed[0].TryGetValue("FDType", out var by)) changed[0]["FDType"] = by == "Force-Displacement" ? "Stress-Strain" : "Moment-Curvature";
                    if (!HingeKeyTogether(table, changed, at, key, ref other)) continue;
                    yield return (Hinges, $"{table["Hinge Definitions - ".Length..]} row {at + 1} {key} {value} to {other}", "define_table_rows", new { table, name, rows = changed });
                }
        }
        foreach (var (table, name, what, rows) in HingeOptionChanges(concrete)) yield return (Hinges, $"{table["Hinge Definitions - ".Length..]} {what}", "define_table_rows", new { table, name, rows });
    }
}
