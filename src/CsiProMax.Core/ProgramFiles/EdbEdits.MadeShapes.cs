using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The last three shapes that went into an ETABS file by a stand-in (E1 of 0.5.0, Ahmed 2026-12-31: "Find ways of these refuses definitely everything is having a
/// solution"), each as ETABS 23.2 made its own: the composite shear wall (CW1 and CW2 of F23, clicked in its form), the buckling restrained brace (BR1 and BR2) and the
/// standard steel joist (SJ1 and SJ2, both by its tables in NPZ9). // ETABS itself
/// </summary>
public sealed partial class EdbEdits
{
    public const int CompositeWallShape = 70;

    /// <summary>
    /// Adds a composite shear wall section: a filled steel tube Lw deep and tsc wide, its flange plates at the ends, without bars, and the form's own values in the
    /// record's CompositeWallData, where a composite wall property has them too.
    /// </summary>
    public void AddCompositeWallSection(string name, string steel, string concrete, bool beam, double length, double thick, double web, double flange, double tie, double spacing, double axial, double bending, double lengthM)
    {
        AddCompositeColumn(name, "Composite Shear Wall", steel, length, thick, flange, web, 0, concrete, "", lengthM);
        var section = Model.Section(PropertiesSection).Field("FrameSections")!.Items![^1];
        NewColumnBars(section, section, false, lengthM, (_, _) => []);
        var d = section.Field("CompositeWall")?.Items is { Count: > 10 } data ? data : throw Refused($"composite shear wall {name}: a file whose sections have no Composite Shear Wall Data");
        SetDoubles(d, (0, web), (1, flange), (2, thick), (3, tie), (4, spacing), (8, length), (9, axial), (10, bending));
        (d[5].Number, d[6].Number, d[7].Number) = (beam ? 1 : 0, MaterialOf(concrete).Number, MaterialOf(steel).Number);
    }

    /// <summary>The numbers of a brace's form: in the hysteresis record, its part and its place there. The five first are BR1's and BR2's of NPZ9, the others U-EY, U-EN, U-TY and U-TN of NPZ15 (2026-12-31).
    /// The compression ones up to CP are kept under zero.</summary>
    internal static readonly (string Field, int Part, int At)[] BraceFields =
    [
        ("Weight", 7, 13), ("AreaYC", 7, 14), ("StiffES", 7, 15), ("LengthYC", 7, 16), ("LengthES", 7, 17),
        ("InitStiff", 4, 5), ("FinalStiff", 4, 6), ("TensFy", 4, 7), ("TensFu0", 4, 8), ("CompFy", 4, 10), ("CompFu0", 4, 11), ("TensDu", 4, 13), ("TensDx", 4, 14), ("CompDu", 4, 15), ("CompDx", 4, 16),
        ("TensIO", 6, 3), ("TensLS", 6, 4), ("TensCP", 6, 5), ("CompIO", 6, 6), ("CompLS", 6, 7), ("CompCP", 6, 8),
        ("TensHF", 7, 3), ("TensMaxDef", 7, 4), ("TensAccDef", 7, 5), ("TensProDef", 7, 6), ("CompHF", 7, 7), ("CompMaxDef", 7, 8), ("CompAccDef", 7, 9), ("CompProDef", 7, 10),
    ];

    /// <summary>Whether a section has a brace's own inelastic data (User) or ETABS's default.</summary>
    internal const int FsBraceData = 101;

    /// <summary>The words and numbers of a brace's form as its record has them.</summary>
    internal static void ReadBrace(Value section, Dictionary<string, string> row, Func<double, string> number)
    {
        if (section.Items is not { Count: > FsBraceData } s || s[FsBrace].Items is not { Count: > 7 } brace || brace[4].Items is not { Count: > 16 } curve || brace[6].Items is not { Count: > 8 } || brace[7].Items is not { Count: > 17 }) return;
        (row["UserInElast"], row["FDType"], row["Symmetric"]) = (s[FsBraceData].Number == 2 ? "Yes" : "No", curve[3].Number == 2 ? "Trilinear" : "EPP", curve[4].Number == 0 ? "No" : "Yes");
        foreach (var (field, part, at) in BraceFields)
            if (FrameTableShapes.Keeps("Buckling Restrained Brace", field, row)) row[field] = number(part != 7 && field.StartsWith("Comp", StringComparison.Ordinal) ? -brace[part].Items![at].Double : brace[part].Items![at].Double);
    }

    const int FsBrace = 100;

    /// <summary>
    /// Adds a buckling restrained brace. ETABS works its area, inertias and moduli out of a trapezoid as deep and as wide at the top as the root of the yielding core's area,
    /// 600 mm wide at the bottom (a new section's own size); its stiffness comes from the values of the form.
    /// </summary>
    public void AddRestrainedBrace(string name, string material, double d, double b, IReadOnlyDictionary<string, double> values, bool own, bool trilinear, bool symmetric, double lengthM)
    {
        if (!(values.GetValueOrDefault("AreaYC") is var core && core > 0)) throw Refused($"buckling restrained brace {name} without the area of its yielding core");
        var sections = NewSections(name);
        double side = Math.Sqrt(core), bottom = 0.6 / lengthM;
        var outline = TrapezoidOutline(side, side, bottom);
        var v = SdShapes.Work([SdShapes.Outlined("0", outline)], _ => 1);
        var section = Blank(name, RestrainedBraceShape, MaterialOf(material).Number, lengthM);
        var s = section.Items!;
        var plastic = PlasticAxis(y => AreaBelow(outline, y), v.Area, side, v.Y);
        SetDoubles(s, (FsT3, d > 0 ? d : side), (FsT2, b > 0 ? b : side), (14, 0.15 / lengthM), (15, 0.2 / lengthM), (16, 0.2 / lengthM), (FsWidth, bottom), (18, 0.15 / lengthM), (19, 0.02 / lengthM), (28, v.Y - side / 2), (30, plastic - side / 2),
            (33, v.Area), (34, v.Area), (35, TrapezoidTorsion(side, side, bottom)), (36, v.I33), (37, v.I22), (39, OutlineShearArea([outline], false, v.I33)), (40, OutlineShearArea([outline], true, v.I22)),
            (41, v.I33 / (side - v.Y)), (42, v.I33 / v.Y), (43, v.I22 / (bottom / 2)), (44, v.I22 / (bottom / 2)), (45, v.Z33), (46, v.Z22), (47, Math.Sqrt(v.I33 / v.Area)), (48, Math.Sqrt(v.I22 / v.Area)), (50, Math.Max(v.I33, v.I22)), (51, Math.Min(v.I33, v.I22)), (52, 0));
        NoOutline(section);
        if (s[FsBrace].Items is not { Count: > 7 } brace) throw NoTemplate("the hysteresis data of a brace");
        // A brace's own start is 280 with 280 / 350000 = 0.0008, where every other section has 240 and 6 (BR1 beside SJ1 and CW1). Without a Fy of its own the first corner is the second, at its force over the stiffness;
        // symmetric, compression is tension under zero (NPZ15).
        List<Value> curve = brace[4].Items!, limits = brace[6].Items!, core4 = brace[7].Items!;
        double V(string field, double other) => values.TryGetValue(field, out var x) ? x : other;
        foreach (var (field, part, at) in BraceFields.Where(x => x.Part == 7 && x.At > 12)) if (values.TryGetValue(field, out var x)) SetDouble(core4[at], x);
        double stiff = V("InitStiff", curve[5].Double), top = V("TensFu0", curve[8].Double), low = symmetric ? top : V("CompFu0", top);
        double Fy(string side, double of) => trilinear ? V(side + "Fy", of) : of;
        double Du(string side, double of) => trilinear ? V(side + "Du", of / stiff) : of / stiff;
        double Comp(string field, double tension) => symmetric ? tension : V("Comp" + field, tension);
        double fy = Fy("Tens", top), du = Du("Tens", top), dx = V("TensDx", curve[14].Double);
        (curve[3].Number, curve[4].Number, s[FsBraceData].Number) = (trilinear ? 2 : 1, symmetric ? 1 : 0, own ? 2 : 1);
        SetDoubles(curve, (5, stiff), (6, V("FinalStiff", curve[6].Double)), (7, fy), (8, top), (9, top), (10, -(symmetric ? fy : Fy("Comp", low))), (11, -low), (12, -low), (13, du), (14, dx), (15, -(symmetric ? du : Du("Comp", low))), (16, -Comp("Dx", dx)));
        foreach (var (field, at) in new[] { ("IO", 3), ("LS", 4), ("CP", 5) }) { var x = V("Tens" + field, limits[at].Double); SetDoubles(limits, (at, x), (at + 3, -Comp(field, x))); }
        foreach (var (field, at) in new[] { ("HF", 3), ("MaxDef", 4), ("AccDef", 5), ("ProDef", 6) }) { var x = V("Tens" + field, core4[at].Double); SetDoubles(core4, (at, x), (at + 4, Comp(field, x))); }
        sections.Add(section);
        Changed();
    }

    /// <summary>
    /// Adds a standard steel joist, or one by its envelope (V-EN1 and V-EN2 of NPZ15): its depth, its inertia for the analysis and its weight per length, from which its area comes. ETABS leaves the other values of a new section's
    /// own rectangle in it, 900 by 600 mm.
    /// </summary>
    public void AddStandardJoist(string name, string material, double depth, double weight, double inertia, double moment, double shear, double shortest, double longest, bool envelope, double lengthM, double forceKn)
    {
        if (!(depth > 0 && inertia > 0)) throw Refused($"standard joist {name} without its depth or its moment of inertia");
        var sections = NewSections(name);
        var of = MaterialOf(material);
        var steel = Model.Section(PropertiesSection).Items![0].Items![(int)of.Number - 1].Field("WeightPerVolume")!.Double;
        var section = Blank(name, JoistShape, of.Number, lengthM);
        var s = section.Items!;
        double h = 0.9 / lengthM, b = 0.6 / lengthM, m2 = 1 / (lengthM * lengthM);
        SetDoubles(s, (FsT3, depth), (FsT2, b), (14, 0.15 / lengthM), (15, 0.2 / lengthM), (16, 0.2 / lengthM), (FsWidth, b), (18, 0.15 / lengthM), (19, 0.02 / lengthM),
            (33, weight > 0 && steel > 0 ? weight / steel : 4 * inertia / (depth * depth)), (34, 0.003096767999841445 * m2), (36, inertia), (41, b * h * h / 6), (42, b * h * h / 6), (43, h * b * b / 6), (44, h * b * b / 6), (45, b * h * h / 4), (46, h * b * b / 4),
            (47, h / Math.Sqrt(12)), (48, b / Math.Sqrt(12)));
        NoOutline(section);
        var spans = section.Field("JoistSpans")!;
        // The defaults ETABS gave SJ1, SJ2 and V-EN1: spans of 10 and 20 ft, 2 kips, 14.33 kip-ft.
        var kip = 4.448222 / forceKn;
        double[] row = [weight, shortest > 0 ? shortest : 3.048 / lengthM, longest > 0 ? longest : 6.096 / lengthM, moment > 0 ? moment : 172.0 * kip * 0.0254 / lengthM, shear > 0 ? shear : 2 * kip];
        spans.Items = [.. row.Select(x => new Value { Kind = Kind.Double, Bytes = BitConverter.GetBytes(x) })];
        s[s.IndexOf(spans) - 1].Number = 5;
        s[95].Number = envelope ? 2 : 1;
        sections.Add(section);
        Changed();
    }

    List<Value> NewSections(string name)
    {
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        return sections.Any(x => x.Field("Name")?.Text == name) ? throw Refused($"a second frame section named {name}") : sections;
    }

    static void NoOutline(Value section)
    {
        section.Field("Polygons")!.Items = null;
        section.Items![FsPolygonCount].Number = 0;
    }
}
