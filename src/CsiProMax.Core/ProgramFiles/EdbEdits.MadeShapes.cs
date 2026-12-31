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

    /// <summary>The numbers of a brace's form: in the hysteresis record, its part and its place there, and the unit the file keeps them in. The first five are proven by BR1 and BR2; the
    /// others stand where the defaults of ETABS's table are, in its order.</summary>
    internal static readonly (string Field, int Part, int At, bool Proven)[] BraceFields =
    [
        ("Weight", 7, 13, true), ("AreaYC", 7, 14, true), ("StiffES", 7, 15, true), ("LengthYC", 7, 16, true), ("LengthES", 7, 17, true),
        ("InitStiff", 4, 5, false), ("FinalStiff", 4, 6, false), ("TensFy", 4, 7, false), ("TensFu0", 4, 8, false), ("CompFy", 4, 10, false), ("CompFu0", 4, 11, false),
        ("TensDu", 4, 13, false), ("TensDx", 4, 14, false), ("CompDu", 4, 15, false), ("CompDx", 4, 16, false),
        ("TensIO", 6, 3, false), ("TensLS", 6, 4, false), ("TensCP", 6, 5, false), ("CompIO", 6, 6, false), ("CompLS", 6, 7, false), ("CompCP", 6, 8, false),
        ("TensHF", 7, 3, false), ("TensMaxDef", 7, 4, false), ("TensAccDef", 7, 5, false), ("TensProDef", 7, 6, false), ("CompHF", 7, 7, false), ("CompMaxDef", 7, 8, false), ("CompAccDef", 7, 9, false), ("CompProDef", 7, 10, false),
    ];

    const int FsBrace = 100;

    /// <summary>
    /// Adds a buckling restrained brace. ETABS works its area, inertias and moduli out of a trapezoid as deep and as wide at the top as the root of the yielding core's area,
    /// 600 mm wide at the bottom (a new section's own size); its stiffness comes from the values of the form.
    /// </summary>
    public void AddRestrainedBrace(string name, string material, double d, double b, IReadOnlyDictionary<string, double> values, double lengthM)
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
        // A new brace's own: 280 kN and 0.8 mm, where every other section has 240 and 6 (BR1 beside SJ1 and CW1).
        var force = brace[4].Items![8].Double / 280;
        SetDoubles(brace[4].Items!, (7, 280 * force), (10, -280 * force), (13, brace[4].Items![14].Double / 60 * 0.0008), (15, -brace[4].Items![14].Double / 60 * 0.0008));
        foreach (var (field, part, at, proven) in BraceFields)
        {
            if (!values.TryGetValue(field, out var x) || brace[part].Items![at].Double is var now && Math.Abs(now - x) <= 1e-9 * Math.Abs(x)) continue;
            SetDouble(brace[part].Items![at], x);
            if (!proven) NoSaveShows($"the {field} of buckling restrained brace {name}");
        }
        sections.Add(section);
        Changed();
    }

    /// <summary>
    /// Adds a standard steel joist: its depth, its inertia for the analysis and its weight per length, from which its area comes. ETABS leaves the other values of a new section's
    /// own rectangle in it, 900 by 600 mm.
    /// </summary>
    public void AddStandardJoist(string name, string material, double depth, double weight, double inertia, double moment, double shear, double shortest, double longest, double lengthM)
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
        // The defaults ETABS gave SJ1 and SJ2: spans of 10 and 20 ft, 2 kips, 14.33 kip-ft.
        var kip = s[FsBrace].Items?[4].Items?[8].Double is { } f280 ? f280 / 280 * 4.4482220 : throw NoTemplate("the hysteresis data of a brace");
        double[] row = [weight, shortest > 0 ? shortest : 3.048 / lengthM, longest > 0 ? longest : 6.096 / lengthM, moment > 0 ? moment : 172.0 * kip * 0.0254 / lengthM, shear > 0 ? shear : 2 * kip];
        spans.Items = [.. row.Select(x => new Value { Kind = Kind.Double, Bytes = BitConverter.GetBytes(x) })];
        s[s.IndexOf(spans) - 1].Number = 5;
        s[95].Number = 1;
        if (moment > 0 || shear > 0 || shortest > 0 || longest > 0) NoSaveShows($"the moment and shear capacity and the span range of standard joist {name}");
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
