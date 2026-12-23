using CsiProMax.E2k;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Concrete Tee, Concrete L and General frame sections in SAFE's own file, 20.1 (FrameSection format 14) and 22.7 (format 19).
/// No save of SAFE or ETABS holds a concrete tee or L (Ahmed 2026-12-23: find their place from the nearest evidence), so all
/// of it is said to be not proven:
/// - the shape number: CSI's published list of frame section types (eFramePropType, ETABS API 2016) says General 10, Concrete_L
///   28 and ConcreteTee 35, and the file's number is that list's on every shape of it a save holds (1 to 4, 7 to 10, 12 to 14);
/// - the sizes, centroid, plastic axis, shear centre and outline: ETABS 23.2's steel tee (SWEEP5's E01) and steel angle
///   (EdbEdits.SteelAngle.cs), the same outlines, and SAFE's own trapezoid and circle for what a concrete section has of its own;
/// - a beam's rebar: the file's own beam rectangles (field 3 is 2, no drawn bars);
/// - General: the only one in a save (CP1 of ETABS 16's Example01, saved by 23.2: no outline, no rebar), and SAFE's table fields
///   in the order the angle's record has the same values.
/// SAFE 20.1 has one value more before the area, so everything from the bottom flange on is one place later.
/// </summary>
public sealed partial class EdbEdits
{
    internal const int GeneralShape = 10, ConcreteLShape = 28, ConcreteTeeShape = 35;

    /// <summary>A General section's fields by the table's names, with their place in ETABS 23.2's record.</summary>
    internal static readonly (string Field, int At)[] GeneralFields =
    [
        ("t3", 12), ("t2", 13), ("CGOffset3", 27), ("CGOffset2", 28), ("PNAOffset3", 29), ("PNAOffset2", 30), ("SCOffset3", 31), ("SCOffset2", 32), ("Area", 33), ("J", 35), ("I33", 36), ("I22", 37), ("I23", 38),
        ("As2", 39), ("As3", 40), ("S33Pos", 41), ("S33Neg", 42), ("S22Pos", 43), ("S22Neg", 44), ("Z33", 45), ("Z22", 46), ("R33", 47), ("R22", 48),
    ];

    /// <summary>A field's place in a record of either format, from its place in ETABS 23.2's.</summary>
    internal static int SectionAt(Value section, int place) => section.Format == 14 && place >= 17 ? place + 1 : place;

    /// <summary>The outline of a tee, clockwise from the top left as ETABS 23.2 draws its steel one; the web may be thinner or thicker at its tip.</summary>
    public static (double X, double Y)[] TeeOutline(double d, double b, double tf, double tw, double tip)
    {
        var w = Math.Max(b, Math.Max(tw, tip));
        double At(double width, int side) => (w + side * width) / 2;
        return [(At(b, -1), d), (At(b, 1), d), (At(b, 1), d - tf), (At(tw, 1), d - tf), (At(tip, 1), 0), (At(tip, -1), 0), (At(tw, -1), d - tf), (At(b, -1), d - tf)];
    }

    /// <summary>The properties of a tee or L by their places in ETABS 23.2's record.</summary>
    /// <param name="shear">The program's own shear area rule, from an outline, whether across the width, and the inertia.</param>
    public static List<(int At, double Value)> TeeValues(bool tee, double d, double b, double tf, double tw, double tip, Func<(double X, double Y)[], bool, double, double> shear)
    {
        (double X, double Y)[] p = tee ? TeeOutline(d, b, tf, tw, tip) : [(0, d), (tip, d), (tw, tf), (b, tf), (b, 0), (0, 0)];
        double w = p.Max(q => q.X);
        var (area, xc, yc, i33, i22, i23) = OutlineProperties(p);
        // The plastic axes as the program's search leaves them, the one across the width on the outline turned over.
        var across = p.Select(q => (X: q.Y, Y: q.X)).ToArray();
        double py = PlasticAxis(y => AreaBelow(p, y), area, d, yc), px = tee ? w / 2 : PlasticAxis(x => AreaBelow(across, x), area, w, xc);
        // The torsion constant on the program's mesh of rectangles; a web that tapers has its mean thickness.
        var mean = (tw + tip) / 2;
        var square = tee ? TeeOutline(d, b, tf, mean, mean) : AngleOutline(d, b, tf, mean);
        var j = MeshTorsion([.. square.Select(q => q.X).Distinct().Order()], [0, tee ? d - tf : tf, d], square, b * tf + mean * (d - tf));
        double s3, s2;
        if (tee)
        {
            // Its shear centre is the mean of the flange's and the web's middles, each weighted by its inertia about axis 2.
            double flange = tf * b * b * b / 12, web = (d - tf) * mean * mean * mean / 12;
            (s3, s2) = (0, ((d - tf / 2) * flange + (d - tf) / 2 * web) / (flange + web) - d / 2);
        }
        else (s3, s2) = AngleShearCentre(d, b, tf, mean);
        double middle = (i33 + i22) / 2, half = Math.Sqrt(Sq((i33 - i22) / 2) + i23 * i23);
        i23 = tee ? 0 : -i23; // the program's sign
        return
        [
            (27, tee ? 0 : w / 2 - xc), (28, yc - d / 2), (29, w / 2 - px), (30, py - d / 2), (31, s3), (32, s2), (33, area), (34, area), (35, j), (36, i33), (37, i22), (38, i23),
            (39, shear(p, false, i33)), (40, shear(p, true, i22)), (41, i33 / (d - yc)), (42, i33 / yc), (43, i22 / xc), (44, i22 / (w - xc)), (45, Plastic(p, 1, py)), (46, Plastic(p, 0, px)),
            (47, Math.Sqrt(i33 / area)), (48, Math.Sqrt(i22 / area)), (50, middle + half), (51, middle - half), (52, tee ? i33 >= i22 ? 90 : 0 : Math.Atan2(2 * i23, i33 - i22) * 90 / Math.PI - 90),
        ];
    }

    /// <summary>Why SAFE's file does not get a tee or L of these sizes, or null: only sizes that are none.</summary>
    public static string? TeeUnknown(string shape, double d, double b, double tf, double tw, double tip) =>
        d > 0 && b > 0 && tf > 0 && tw > 0 && tip > 0 && tf < d && tw < b && tip < b ? null : $"a {shape} {N(d)} x {N(b)} x {N(tf)} x {N(tw)}{(tip == tw ? "" : $" ({N(tip)} at its tip)")}";

    /// <summary>Adds a Concrete Tee or Concrete L, a beam section, to SAFE's file, on a copy of one of its concrete sections with an outline.</summary>
    public void AddSafeTee(string name, string like, string material, bool tee, double d, double b, double tf, double tw, double tip)
    {
        var shape = tee ? "Concrete Tee" : "Concrete L";
        if (TeeUnknown(shape, d, b, tf, tw, tip) is { } unknown) throw Refused($"frame section {name}: {unknown}");
        var section = SafeShapeCopy(name, like, material);
        if (section.Field("Polygons")?.Items is not [{ Items: { Count: > 9 } } polygon] || polygon.Field("Points")?.Items is not { Count: > 0 } || polygon.Field("Curves")?.Items is not { Count: > 0 })
            throw Refused($"a section like {like}, which has no outline");
        var s = section.Items!;
        polygon.Items![0].Number = s[FrameSectionMaterial].Number;
        s[8].Number = tee ? ConcreteTeeShape : ConcreteLShape;
        foreach (var (at, v) in new[] { (12, d), (13, b), (14, tf), (15, tw), (16, tip), (17, 0.0), (18, tf) }) SetDouble(s[SectionAt(section, at)], v);
        // SAFE 20.1 has the web once more after it; which of the two is the tip's is not known, so both are.
        if (section.Format == 14) SetDouble(s[17], tip);
        foreach (var (at, v) in TeeValues(tee, d, b, tf, tw, tip, IsSafe20 ? Safe20ShearArea : OutlineShearArea)) SetDouble(s[SectionAt(section, at)], v);
        Safe20Outline(section, tee ? TeeOutline(d, b, tf, tw, tip) : [(0, d), (tip, d), (tw, tf), (b, tf), (b, 0), (0, 0)], steel: false);
        s[7].Items![3].Number = 2;
        NoDrawnBars(section);
        if (section.Field("TimeDependent") is { Items: { Count: > 1 } time }) SetDouble(time[1], 1); // as SAFE's own trapezoid
        Model.Section(PropertiesSection).Field("FrameSections")!.Items!.Add(section);
        NotProven($"{shape} {name}");
        Changed();
    }

    /// <summary>Adds a General section to SAFE's file: its values as typed, no outline and no rebar.</summary>
    public void AddSafeGeneral(string name, string like, string material, IReadOnlyDictionary<string, string> values)
    {
        double V(string field) => E2kText.TryNumber(values.GetValueOrDefault(field), out var v) ? v : 0;
        if (V("Area") <= 0 || V("t3") <= 0 || V("t2") <= 0) throw Refused($"General section {name} without a depth, a width and an area");
        var section = SafeShapeCopy(name, like, material);
        var s = section.Items!;
        s[8].Number = GeneralShape;
        for (var at = 14; at <= 18; at++) SetDouble(s[SectionAt(section, at)], 0);
        if (section.Format == 14) SetDouble(s[17], 0);
        SetDouble(s[SectionAt(section, 17)], V("t2")); // CP1's 1, its width
        foreach (var (field, at) in GeneralFields) SetDouble(s[SectionAt(section, at)], V(field));
        double i33 = V("I33"), i22 = V("I22"), i23 = V("I23"), middle = (i33 + i22) / 2, half = Math.Sqrt(Sq((i33 - i22) / 2) + i23 * i23);
        foreach (var (at, v) in new[] { (34, V("Area")), (50, middle + half), (51, middle - half), (52, i23 != 0 ? Math.Atan2(2 * i23, i33 - i22) * 90 / Math.PI - 90 : i33 >= i22 ? 90 : 0) }) SetDouble(s[SectionAt(section, at)], v);
        section.Field("Polygons")!.Items = null;
        s[IsSafe20 ? 84 : 88].Number = 0;
        s[7].Items![3].Number = 0;
        NoDrawnBars(section);
        if (section.Field("TimeDependent") is { Items: { Count: > 1 } time }) SetDouble(time[1], 1);
        Model.Section(PropertiesSection).Field("FrameSections")!.Items!.Add(section);
        NotProven($"General section {name}");
        Changed();
    }

    /// <summary>
    /// Gives a section the file has another shape or other sizes: the record <paramref name="add"/> makes for a new one, put in the
    /// old one's place under its name, GUID and colour (<see cref="ResizeFrameSection"/>).
    /// </summary>
    public void ReplaceFrameSection(string name, Action<string> add)
    {
        var sections = Model.Section(PropertiesSection).Field("FrameSections")!.Items!;
        var at = sections.FindIndex(s => s.Field("Name")?.Text == name);
        if (at < 0) throw new InvalidDataException($"The model has no frame section {name}.");
        add("CPM~" + name);
        var (made, old) = (sections[^1], sections[at]);
        sections.RemoveAt(sections.Count - 1);
        SetText(made.Field("Name")!, name);
        if (old.Field("Guid") is { } id && made.Field("Guid") is { } mine) SetText(mine, id.Text);
        if (old.Field("Color") is { } colour) made.Field("Color")!.Number = colour.Number;
        for (var k = 0; k < unproven.Count; k++) unproven[k] = unproven[k].Replace("CPM~" + name, name, StringComparison.Ordinal);
        sections[at] = made;
        Changed();
    }

    // A copy of a concrete section of the file under a new name and material.
    Value SafeShapeCopy(string name, string like, string material)
    {
        if (!IsSafe20 && !IsSafe227) throw Refused($"frame section {name} in a file other than SAFE's own");
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        if (sections.Any(x => x.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        var sibling = sections.FirstOrDefault(x => x.Field("Name")?.Text == like) ?? throw new InvalidDataException($"The model has no frame section {like}.");
        if (!Is(sibling, "FrameSection", IsSafe227 ? 19 : 14) || sibling.Items![7] is not { Class: "ConcreteProperties", Items.Count: > 22 }) throw Refused($"a section like {like}, which has no concrete data");
        var section = Fresh(sibling);
        SetText(section.Items![0], name);
        section.Items[FrameSectionMaterial].Number = MaterialOf(material).Number;
        if (IsSafe20) section.Items[63].Number = 0; // as each of SAFE 20.1's own new sections
        section.Field("Color")!.Number = Safe20SectionColour;
        return section;
    }

    // A section with no bars drawn in it, as the file's own beams.
    void NoDrawnBars(Value section) { section.Field("Rebars")!.Items = null; section.Items![IsSafe20 ? 86 : 90].Number = 0; }

    /// <summary>
    /// A SAFE concrete section's Section Type changed between Column and Beam: field 3 of its rebar, 1 or 2. A beam keeps the
    /// column's bars, as ETABS's own change does (153 of series 3); a column's bars are drawn from its cover, ties and counts.
    /// </summary>
    void SetSafeSectionType(Value section, List<Value> c, bool column)
    {
        var name = section.Items![0].Text;
        if (!IsSafe20 && !IsSafe227) throw Refused($"section {name}'s rebar changed between beam and column");
        if (column && section.Field("Shape")!.Number is not (8 or 9 or TrapezoidShape)) throw Refused($"section {name} as a column: no save shows a column's bars in this shape");
        c[3].Number = column ? 1 : 2;
        NotProven($"section {name} made a {(column ? "column" : "beam")}");
        if (!column || section.Field("Rebars")?.Items is { Count: > 0 }) return;
        var bar = Model.Section(PropertiesSection).Field("FrameSections")!.Items!.Select(x => x.Field("Rebars")?.Items?.FirstOrDefault()).FirstOrDefault(b => b is not null)
            ?? throw Refused($"section {name} as a column: the file has no column section whose bars show how they are kept");
        bar = Fresh(bar);
        bar.Items![0].Number = c[1].Number; // the bars' material
        section.Field("Rebars")!.Items = [bar];
    }
}
