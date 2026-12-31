namespace CsiProMax.Model;

/// <summary>
/// What a model can hold that ETABS's .e2k has no place for, so that nothing the CSI programs take as input is out of
/// reach: SAP2000's joint constraints and moving loads (lanes, vehicles, vehicle classes, moving load cases) and SAFE's
/// user-drawn design strips. Kept in CSI ProMax's own .cpm file, written into the .s2k and the .f2k, and never into
/// the .e2k (ETABS has no equal for them; its diaphragms are the Define > Diaphragms item).
/// </summary>
public sealed class ProgramExtras
{
    public List<JointConstraint> Constraints { get; set; } = [];
    public List<Lane> Lanes { get; set; } = [];
    public List<Vehicle> Vehicles { get; set; } = [];
    public List<VehicleClass> VehicleClasses { get; set; } = [];
    public List<MovingCase> MovingCases { get; set; } = [];
    public List<DesignStrip> Strips { get; set; } = [];

    public bool IsEmpty => Constraints.Count + Lanes.Count + Vehicles.Count + VehicleClasses.Count + MovingCases.Count + Strips.Count == 0;
}

/// <summary>A joint constraint (SAP2000 Define > Joint Constraints) and the joints (point@story) it ties together.</summary>
public sealed class JointConstraint
{
    public string Name { get; set; } = "";
    public string Type { get; set; } = "Body";
    /// <summary>Diaphragm, plate, rod and beam: the axis (X, Y, Z or Auto).</summary>
    public string Axis { get; set; } = "Z";
    /// <summary>Body, equal, local and weld: the degrees of freedom tied (UX..RZ; U1..R3 for local).</summary>
    public List<string> Dofs { get; set; } = [];
    /// <summary>Weld: how close joints must be to be welded.</summary>
    public double Tolerance { get; set; }
    /// <summary>Diaphragm: SAP2000's Semi-rigid option, and a different diaphragm for each Z level (MultiLevel).</summary>
    public bool SemiRigid { get; set; }
    public bool MultiLevel { get; set; }
    /// <summary>The coordinate system the axis and degrees of freedom are in; empty is GLOBAL. A local constraint has none.</summary>
    public string CoordSys { get; set; } = "";
    public List<string> Joints { get; set; } = [];
}

/// <summary>A lane (Define > Moving Loads > Lanes) along frames (label@story), at an offset from them, of a width.</summary>
public sealed class Lane
{
    public string Name { get; set; } = "";
    public List<string> Frames { get; set; } = [];
    public double Offset { get; set; }
    public double Width { get; set; }
    /// <summary>SAP2000's other Lane Definition Data fields by name (LoadGroup, DiscAlong, DiscAcross, DiscSpan, DiscSpanFac,
    /// DiscLane, DiscLaneFac, LeftType, RightType, Color), as the file had them; empty for a lane made here.</summary>
    public Dictionary<string, string> Data { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>A vehicle: a standard one by name (HL-93K and the like), or a general one by its axles.</summary>
public sealed class Vehicle
{
    public string Name { get; set; } = "";
    /// <summary>The standard vehicle it is (one of <see cref="ExtrasDefs.StandardVehicles"/>), or "" for a general vehicle.</summary>
    public string Standard { get; set; } = "";
    public double Scale { get; set; } = 1;
    /// <summary>A standard vehicle's dynamic load allowance: the percentage its truck and tandem axle loads go up by, the lane load staying (SAP2000's DynAllow). Null: not given.</summary>
    public double? DynAllow { get; set; }
    /// <summary>A general vehicle's axles, front to back: each its load and its distance from the axle before it.</summary>
    public List<Axle> Axles { get; set; } = [];
    /// <summary>A general vehicle's uniform load along its length (force per length), 0 for none.</summary>
    public double Uniform { get; set; }
    /// <summary>A general vehicle's Vehicle Remains Fully in Path.</summary>
    public bool StayInLane { get; set; }
}

public sealed class Axle
{
    public double Load { get; set; }
    /// <summary>The distance from the load before it (SAP2000's Minimum Distance).</summary>
    public double Spacing { get; set; }
    /// <summary>SAP2000's Load Length Type (<see cref="ExtrasDefs.LoadLengthTypes"/>), or "" for a plain axle: the first one
    /// leads and the others follow at fixed distances.</summary>
    public string Type { get; set; } = "";
    /// <summary>Variable Length: the Maximum Distance.</summary>
    public double Max { get; set; }
    /// <summary>The uniform load over this load's length, when it has a type.</summary>
    public double Uniform { get; set; }
}

/// <summary>A vehicle class: the vehicles a moving load case moves, each with its scale factor.</summary>
public sealed class VehicleClass
{
    public string Name { get; set; } = "";
    public List<ClassVehicle> Vehicles { get; set; } = [];
}

public sealed class ClassVehicle
{
    public string Vehicle { get; set; } = "";
    public double Scale { get; set; } = 1;
}

/// <summary>A moving load case: each assignment moves a vehicle class over lanes.</summary>
public sealed class MovingCase
{
    public string Name { get; set; } = "";
    public List<MovingAssign> Assignments { get; set; } = [];
}

public sealed class MovingAssign
{
    public string Class { get; set; } = "";
    public List<string> Lanes { get; set; } = [];
    public double Scale { get; set; } = 1;
    public int MinLoaded { get; set; } = 1;
    public int MaxLoaded { get; set; }
}

/// <summary>A design strip drawn by the user (SAFE Draw > Draw Design Strips): layer A or B, through points on the
/// slab, with its width to the left and right of its line.</summary>
public sealed class DesignStrip
{
    public string Name { get; set; } = "";
    public string Layer { get; set; } = "A";
    public List<double[]> Points { get; set; } = [];
    public double WidthLeft { get; set; }
    public double WidthRight { get; set; }
}

/// <summary>The checks and edits behind the Define and Assign items for <see cref="ProgramExtras"/>.</summary>
public static class ExtrasDefs
{
    public static readonly string[] ConstraintTypes = ["Body", "Diaphragm", "Plate", "Rod", "Beam", "Equal", "Local", "Weld", "Line"];
    public static readonly string[] Axes = ["X", "Y", "Z", "Auto"];
    public static readonly string[] GlobalDofs = ["UX", "UY", "UZ", "RX", "RY", "RZ"];
    public static readonly string[] LocalDofs = ["U1", "U2", "U3", "R1", "R2", "R3"];
    /// <summary>The last five are SAP2000's own names (its table Vehicles 1): n is the scale factor, 20 for an HS20-44, and L is the lane load. A file with one lost its
    /// vehicle and the classes that name it here (NPQ8 V1, 2026-12-31).</summary>
    public static readonly string[] StandardVehicles = ["HL-93K", "HL-93M", "HL-93S", "HS20-44", "HS15-44", "H20-44", "H15-44", "P5", "P7", "P9", "P11", "P13", "HSn-44", "Hn-44", "HSn-44L", "Hn-44L", "AML"];

    /// <summary>Those of them SAP2000 gives a dynamic allowance (its field list, 2026-12-30: also HL-93LB, HL-93F, P9-F and P15, which are not in the list above).</summary>
    public static readonly string[] DynamicVehicles = ["HL-93K", "HL-93M", "HL-93S"];

    public static ProgramExtras Of(StructuralModel m) => m.Extras ??= new ProgramExtras();

    /// <summary>Drops an empty <see cref="StructuralModel.Extras"/>, so a model without any writes as before.</summary>
    public static void Tidy(StructuralModel m) { if (m.Extras is { IsEmpty: true }) m.Extras = null; }

    public static bool HasAxis(string type) => type is "Diaphragm" or "Plate" or "Rod" or "Beam";
    public static bool HasDofs(string type) => type is "Body" or "Equal" or "Local" or "Weld" or "Line";

    private static void Name(string name, string what)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException($"Give the {what} a name.");
        if (name.Contains('"')) throw new ArgumentException("A name cannot have a double quote in it.");
    }

    private static string Pick(string[] list, string value, string what) =>
        list.FirstOrDefault(x => x.Equals(value.Trim(), StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException($"The {what} is one of {string.Join(", ", list)}, not '{value}'.");

    private static (string Label, string Story) At(string o, string what)
    {
        var at = o.LastIndexOf('@');
        if (at <= 0 || at == o.Length - 1) throw new ArgumentException($"'{o}' is not {what}@story.");
        return (o[..at], o[(at + 1)..]);
    }

    private static void Replace<T>(List<T> list, Func<T, string> name, T item)
    {
        var i = list.FindIndex(x => name(x) == name(item));
        if (i < 0) list.Add(item); else list[i] = item;
    }

    private static void Positive(double v, string what, bool zero = true)
    {
        if (!double.IsFinite(v) || v < 0 || !zero && v == 0) throw new ArgumentException($"The {what} is {(zero ? "0 or more" : "more than 0")}.");
    }

    /// <summary>The joints (point@story) of a diaphragm an opened SAP2000 file has: those given it and its floors' corners.</summary>
    public static List<string> DiaphragmJoints(StructuralModel m, string name)
    {
        var joints = m.PointAssigns.Where(a => a.Diaphragm == name).Select(a => a.Point + "@" + a.Story).ToList();
        foreach (var a in m.AreaAssigns.Where(a => a.Diaphragm == name))
            if (m.Area(a.Label) is { } area)
                for (var i = 0; i < area.PointNames.Count; i++)
                    if (m.StoryIndex(a.Story) - (i < area.StoriesBelow.Count ? area.StoriesBelow[i] : 0) is >= 0 and var at) joints.Add(area.PointNames[i] + "@" + m.Stories[at].Name);
        return joints.Distinct().ToList();
    }

    /// <summary>A diaphragm of an opened SAP2000 file is held as its floors' and joints' diaphragm. Changed in Define >
    /// Joint Constraints, or given or losing joints there, it becomes a constraint of its own with the same joints (the
    /// form left out every diaphragm of a file, C1f's D1, form check 2026-12-23).</summary>
    private static void OwnDiaphragm(StructuralModel m, string name)
    {
        if (m.Target != ProgramOptions.Sap2000 || !m.Diaphragms.Exists(d => d.Name == name) || m.Extras?.Constraints.Exists(c => c.Name == name) == true) return;
        var joints = DiaphragmJoints(m, name);
        m.Diaphragms.RemoveAll(d => d.Name == name);
        foreach (var a in m.PointAssigns.Where(a => a.Diaphragm == name)) a.Diaphragm = null;
        foreach (var a in m.AreaAssigns.Where(a => a.Diaphragm == name)) a.Diaphragm = null;
        Of(m).Constraints.Add(new JointConstraint { Name = name, Type = "Diaphragm", Axis = "Z", Joints = joints });
    }


    // ---- joint constraints ----

    public static JointConstraint SetConstraint(StructuralModel m, string name, string type, string? axis, IReadOnlyList<string>? dofs, double tolerance, string? system = null)
    {
        Name(name, "constraint");
        OwnDiaphragm(m, name);
        type = Pick(ConstraintTypes, type, "constraint type");
        var c = new JointConstraint { Name = name, Type = type };
        if (HasAxis(type)) c.Axis = Pick(Axes, axis is { Length: > 0 } ? axis : type == "Diaphragm" || type == "Plate" ? "Z" : "Auto", "axis");
        else c.Axis = "";
        if (HasDofs(type))
        {
            var allowed = type == "Local" ? LocalDofs : GlobalDofs;
            var given = (dofs is { Count: > 0 } ? dofs : allowed).Select(d => Pick(allowed, d, "degree of freedom")).Distinct().ToList();
            c.Dofs = allowed.Where(given.Contains).ToList();
        }
        if (type == "Weld") { Positive(tolerance, "weld tolerance", false); c.Tolerance = tolerance; }
        var x = Of(m);
        var had = x.Constraints.Find(o => o.Name == name);
        // The system given, or the one it has: a constraint of a file in a system of its own was written GLOBAL once
        // changed (form check 2026-12-23).
        system ??= had?.CoordSys ?? "";
        if (type != "Local" && system.Length > 0 && !system.Equals("GLOBAL", StringComparison.OrdinalIgnoreCase))
            c.CoordSys = (m.DefinitionTables?.GetValueOrDefault("Coordinate Systems") ?? []).Select(r => r.GetValueOrDefault("Name")).FirstOrDefault(n => n is not null && n.Equals(system, StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException($"There is no coordinate system '{system}'. Define it first.");
        c.Joints = had?.Joints ?? [];
        Replace(x.Constraints, o => o.Name, c);
        return c;
    }

    public static void DeleteConstraint(StructuralModel m, string name)
    {
        OwnDiaphragm(m, name);
        if (m.Extras?.Constraints.RemoveAll(c => c.Name == name) is not > 0) throw new ArgumentException($"There is no constraint '{name}'.");
        Tidy(m);
    }

    /// <summary>Puts joints (point@story) in a constraint, or takes them out of every constraint with "".</summary>
    public static int AssignConstraint(StructuralModel m, IReadOnlyList<string> joints, string constraint)
    {
        foreach (var j in joints)
        {
            var (p, s) = At(j, "point");
            if (m.Point(p) is null) throw new ArgumentException($"There is no point '{p}'.");
            if (m.StoryIndex(s) < 0) throw new ArgumentException($"There is no story '{s}'.");
        }
        var keys = joints.Select(j => { var (p, s) = At(j, "point"); return p + "@" + m.Stories[m.StoryIndex(s)].Name; }).Distinct().ToList();
        if (constraint.Length > 0)
        {
            OwnDiaphragm(m, constraint);
            var c = m.Extras?.Constraints.Find(o => o.Name == constraint) ?? throw new ArgumentException($"There is no constraint '{constraint}'. Define it first.");
            foreach (var k in keys) if (!c.Joints.Contains(k)) c.Joints.Add(k);
            return keys.Count;
        }
        foreach (var c in m.Extras?.Constraints ?? []) c.Joints.RemoveAll(keys.Contains);
        return keys.Count;
    }

    // ---- moving loads ----

    public static Lane SetLane(StructuralModel m, string name, IReadOnlyList<string> frames, double offset, double width, IReadOnlyDictionary<string, string>? data = null)
    {
        Name(name, "lane");
        if (frames.Count == 0) throw new ArgumentException("A lane runs along frames: name them, as label@story, in order.");
        var named = new List<string>();
        foreach (var f in frames)
        {
            var (l, s) = At(f, "frame");
            var x = m.LineAssigns.Find(x => x.Label == l && string.Equals(x.Story, s, StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException($"There is no frame {f}.");
            named.Add(x.Label + "@" + x.Story);
        }
        if (!double.IsFinite(offset)) throw new ArgumentException("The lane's offset is a number.");
        Positive(width, "lane width");
        // A lane changed keeps the rest of what SAP2000 has for it.
        var kept = m.Extras?.Lanes.Find(x => x.Name == name)?.Data;
        var lane = new Lane { Name = name, Frames = named, Offset = offset, Width = width };
        foreach (var (k, v) in kept ?? []) lane.Data[k] = v;
        foreach (var (k, v) in data ?? new Dictionary<string, string>()) lane.Data[k] = v;
        Replace(Of(m).Lanes, x => x.Name, lane);
        return lane;
    }

    /// <summary>SAP2000's Load Length Types of a general vehicle (Vehicles 3 - General Vehicles 2 - Loads, LoadType).</summary>
    public static readonly string[] LoadLengthTypes = ["Leading Load", "Trailing Load", "Fixed Length", "Variable Length"];

    /// <summary>A general vehicle by SAP2000's own loads, each with its Load Length Type (its Vehicle Data form).</summary>
    static Vehicle ByLoads(StructuralModel m, string name, IReadOnlyList<Axle> loads, bool stay)
    {
        var v = new Vehicle { Name = name, StayInLane = stay };
        foreach (var a in loads)
        {
            var type = Pick(LoadLengthTypes, a.Type, "load length type");
            Positive(a.Load, "axle load");
            Positive(a.Uniform, "uniform load");
            var length = type is "Fixed Length" or "Variable Length";
            if (length) Positive(a.Spacing, "minimum distance");
            if (type == "Variable Length" && a.Max != 0 && a.Max < a.Spacing) throw new ArgumentException("A load's maximum distance is not less than its minimum distance.");
            v.Axles.Add(new Axle { Type = type, Load = type == "Trailing Load" ? 0 : a.Load, Spacing = length ? a.Spacing : 0, Max = type == "Variable Length" ? a.Max : 0, Uniform = a.Uniform });
        }
        Replace(Of(m).Vehicles, x => x.Name, v);
        return v;
    }

    public static Vehicle SetVehicle(StructuralModel m, string name, string standard, double scale, IReadOnlyList<Axle> axles, double uniform, bool stay = false, double? dynAllow = null)
    {
        Name(name, "vehicle");
        var v = new Vehicle { Name = name, Scale = scale };
        Positive(scale, "vehicle's scale factor", false);
        if (dynAllow is { } allowance)
        {
            Positive(allowance, "dynamic allowance (a percentage)");
            if (!DynamicVehicles.Contains(standard, StringComparer.OrdinalIgnoreCase)) throw new ArgumentException($"SAP2000 has a dynamic allowance for {string.Join(", ", DynamicVehicles)} only.");
            v.DynAllow = allowance;
        }
        if (standard.Length > 0) v.Standard = Pick(StandardVehicles, standard, "standard vehicle");
        else
        {
            if (axles.Any(a => a.Type.Length > 0))
            {
                if (Math.Abs(scale - 1) > 1e-12) throw new ArgumentException("A general vehicle has no scale factor in SAP2000; give its loads as they are.");
                return ByLoads(m, name, axles, stay);
            }
            v.StayInLane = stay;
            if (axles.Count == 0) throw new ArgumentException("A general vehicle needs axles (each a load and its distance from the axle before it); a uniform load goes between them.");
            // SAP2000's general vehicle has its uniform load between axles and no scale factor of its own, so anything else
            // would not reach SAP2000 (Ahmed 2026-12-04: every Engine edit reaches the program).
            if (uniform > 0 && axles.Count < 2) throw new ArgumentException("A general vehicle's uniform load is carried between two axles; give at least two axles.");
            if (Math.Abs(scale - 1) > 1e-12) throw new ArgumentException("A general vehicle has no scale factor in SAP2000; give its axle loads as they are (a scale factor is for a standard vehicle).");
            for (var i = 0; i < axles.Count; i++)
            {
                Positive(axles[i].Load, "axle load");
                Positive(axles[i].Spacing, "axle spacing", i == 0);
            }
            Positive(uniform, "uniform load");
            v.Axles = axles.Select((a, i) => new Axle { Load = a.Load, Spacing = i == 0 ? 0 : a.Spacing }).ToList();
            v.Uniform = uniform;
        }
        Replace(Of(m).Vehicles, x => x.Name, v);
        return v;
    }

    public static VehicleClass SetVehicleClass(StructuralModel m, string name, IReadOnlyList<ClassVehicle> vehicles)
    {
        Name(name, "vehicle class");
        if (vehicles.Count == 0) throw new ArgumentException("A vehicle class has at least one vehicle.");
        foreach (var v in vehicles)
        {
            if (m.Extras?.Vehicles.Exists(x => x.Name == v.Vehicle) != true) throw new ArgumentException($"There is no vehicle '{v.Vehicle}'. Define it first.");
            Positive(v.Scale, "scale factor", false);
        }
        var c = new VehicleClass { Name = name, Vehicles = vehicles.Select(v => new ClassVehicle { Vehicle = v.Vehicle, Scale = v.Scale }).ToList() };
        Replace(Of(m).VehicleClasses, x => x.Name, c);
        return c;
    }

    public static MovingCase SetMovingCase(StructuralModel m, string name, IReadOnlyList<MovingAssign> assignments, bool fromFile = false)
    {
        Name(name, "moving load case");
        if (m.LoadCases.Exists(c => c.Name == name)) throw new ArgumentException($"There is already a load case '{name}'.");
        if (assignments.Count == 0) throw new ArgumentException("A moving load case moves at least one vehicle class over lanes.");
        foreach (var a in assignments)
        {
            if (m.Extras?.VehicleClasses.Exists(x => x.Name == a.Class) != true) throw new ArgumentException($"There is no vehicle class '{a.Class}'. Define it first.");
            // SAP2000's own new model from a file keeps a moving case whose lanes went with the frames (13-new, 2026-12-31).
            if (a.Lanes.Count == 0 && fromFile) continue;
            if (a.Lanes.Count == 0) throw new ArgumentException($"Name the lanes {a.Class} moves over.");
            foreach (var l in a.Lanes) if (m.Extras.Lanes.Exists(x => x.Name == l) != true) throw new ArgumentException($"There is no lane '{l}'. Define it first.");
            Positive(a.Scale, "scale factor", false);
            var most = a.MaxLoaded == 0 ? a.Lanes.Count : a.MaxLoaded;
            if (a.MinLoaded < 0 || most < a.MinLoaded || most > a.Lanes.Count) throw new ArgumentException($"The lanes loaded at once are from {a.MinLoaded} to {most}, of {a.Lanes.Count}: that cannot be.");
        }
        var c = new MovingCase { Name = name, Assignments = assignments.Select(a => new MovingAssign { Class = a.Class, Lanes = [.. a.Lanes], Scale = a.Scale, MinLoaded = a.MinLoaded, MaxLoaded = a.MaxLoaded }).ToList() };
        Replace(Of(m).MovingCases, x => x.Name, c);
        return c;
    }

    /// <summary>Deletes a lane, vehicle or vehicle class, refusing while something uses it.</summary>
    public static void DeleteMoving(StructuralModel m, string kind, string name)
    {
        var x = m.Extras ?? throw new ArgumentException($"There is no {kind} '{name}'.");
        // SAP2000 26.3 makes a class of each vehicle's name holding only it (P1, pc-captures/tonight 2026-12-14): that class
        // goes with its vehicle when no moving load case uses it.
        if (kind == "vehicle" && x.VehicleClasses.FirstOrDefault(c => c.Name == name && c.Vehicles is [{ } only] && only.Vehicle == name) is { } own
            && !x.MovingCases.Any(c => c.Assignments.Any(a => a.Class == name)))
            x.VehicleClasses.Remove(own);
        string? user = kind switch
        {
            "lane" => x.MovingCases.FirstOrDefault(c => c.Assignments.Any(a => a.Lanes.Contains(name)))?.Name,
            "vehicle" => x.VehicleClasses.FirstOrDefault(c => c.Vehicles.Any(v => v.Vehicle == name))?.Name,
            "vehicle class" => x.MovingCases.FirstOrDefault(c => c.Assignments.Any(a => a.Class == name))?.Name,
            _ => null,
        };
        if (user is not null) throw new ArgumentException($"The {kind} '{name}' is used by {user}; change that first.");
        var removed = kind switch
        {
            "lane" => x.Lanes.RemoveAll(o => o.Name == name),
            "vehicle" => x.Vehicles.RemoveAll(o => o.Name == name),
            "vehicle class" => x.VehicleClasses.RemoveAll(o => o.Name == name),
            "moving load case" => x.MovingCases.RemoveAll(o => o.Name == name),
            _ => throw new ArgumentException($"Nothing of the kind '{kind}'."),
        };
        if (removed == 0) throw new ArgumentException($"There is no {kind} '{name}'.");
        Tidy(m);
    }

    // ---- design strips ----

    public static DesignStrip SetStrip(StructuralModel m, string name, string layer, IReadOnlyList<double[]> points, double left, double right)
    {
        Name(name, "strip");
        layer = Pick(["A", "B"], layer, "strip layer");
        if (points.Count < 2) throw new ArgumentException("A strip runs through at least two points (x, y).");
        if (points.Any(p => p.Length != 2 || !double.IsFinite(p[0]) || !double.IsFinite(p[1]))) throw new ArgumentException("Each strip point is [x, y].");
        for (var i = 1; i < points.Count; i++)
            if (Math.Abs(points[i][0] - points[i - 1][0]) + Math.Abs(points[i][1] - points[i - 1][1]) < 1e-9) throw new ArgumentException("Two strip points in a row are the same point.");
        Positive(left, "strip's width to the left"); Positive(right, "strip's width to the right");
        if (left + right <= 0) throw new ArgumentException("A strip has a width.");
        var s = new DesignStrip { Name = name, Layer = layer, Points = points.Select(p => new[] { p[0], p[1] }).ToList(), WidthLeft = left, WidthRight = right };
        Replace(Of(m).Strips, x => x.Name, s);
        return s;
    }

    public static void DeleteStrip(StructuralModel m, string name)
    {
        if (m.Extras?.Strips.RemoveAll(s => s.Name == name) is not > 0) throw new ArgumentException($"There is no strip '{name}'.");
        Tidy(m);
    }
}
