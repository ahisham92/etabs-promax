using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// New steel I, concrete trapezoid and concrete circle frame sections in SAFE 20.1's own file, from Ehab's four saves of
/// RC-PN (issue 784, 2026-12-22): sec-steel-i.FDB (18 x 10 x 1 x 0.5), sec-steel-i-fillet.FDB (the same with a fillet radius
/// of 0.5), sec-trapezoid.FDB (36 x 24 / 18) and sec-circle.FDB (36). SAFE keeps them in FrameSection format 14: the web
/// is written again in fields 16 and 17, so the bottom flange, the fillet radius and every value from the area on are one
/// place later than in ETABS 23.2's format 19. What the saves gave, each to rounding:
/// - the shear areas by the rule ETABS follows (OutlineShearArea) from SAFE's own outline, and a corner that a slice line's
///   running sum falls short of counts as past the line (the fillet save's corner at 5.5 in);
/// - a steel I's torsion constant (2 b tf^3 + (d - tf) tw^3) / 3, the same with a fillet, which has no mesh;
/// - a fillet drawn as three chords of 30 degrees, every property from that outline;
/// - a circle drawn with 24 sides, its torsion constant 2 I and its shear areas 0.9 of its area.
/// A trapezoid's torsion constant follows no exact rule known yet, so sizes in the proportion of one of the three
/// saves have the save's times the size to the fourth power, and the others the closest rule found, within 0.12% of the
/// three saves (Safe20TrapezoidTorsionNear), said to be not proven.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>A file with the frame section record of SAFE 22.7, which is also ETABS 22.7's and 23.2's own.</summary>
    bool Sections19 => !IsSafe20 && Model.Section(PropertiesSection).Field("FrameSections")?.Items?.FirstOrDefault()?.Format == 19;

    /// <summary>The colour SAFE 20.1 gave FSec1 in each of the four saves.</summary>
    const int Safe20SectionColour = 16711935;

    /// <summary>The torsion constants of the trapezoids of the saves: sec-trapezoid.FDB's 36 x 24 / 18 and
    /// sec-trapezoid-2.FDB's 30 x 24 / 12, and sec-trapezoid-3.FDB's 24 x 20 / 18 of 2026-12-23 (depth, top, bottom).</summary>
    static readonly (double D, double Top, double Bottom, double J)[] Safe20Trapezoids = [(36, 24, 18, 71361.97997090341), (30, 24, 12, 37376.114679747974), (24, 20, 18, 28759.47687890103)];

    /// <summary>The torsion constant of a trapezoid in the proportion of one of the saves, or null.</summary>
    static double? Safe20TrapezoidTorsion(double depth, double top, double bottom) =>
        Safe20Trapezoids.Where(t => Math.Abs(top / depth - t.Top / t.D) < 1e-9 && Math.Abs(bottom / depth - t.Bottom / t.D) < 1e-9).Select(t => (double?)(t.J * Math.Pow(depth / t.D, 4))).FirstOrDefault();

    /// <summary>
    /// The torsion constant of any other trapezoid by the closest rule found to SAFE 20.1's three (2026-12-23): ETABS's
    /// warping mesh (TrapezoidTorsion) with about 90 elements instead of 400 and every cut corner split along, plus the area
    /// times the square of the distance from the centroid to the middle of the depth. It is 0.06% over the save of 36 x 24 / 18,
    /// 0.12% over 30 x 24 / 12 and 0.06% under 24 x 20 / 18, where ETABS's own value is 1.3%, 3.9% and 1.0% under. The number
    /// of elements was chosen to fit the three, so it is not SAFE's exact rule: no mesh or closed formula tried gives them to
    /// the digit.
    /// </summary>
    public static double Safe20TrapezoidTorsionNear(double depth, double top, double bottom)
    {
        double area = depth * (top + bottom) / 2, off = depth * (bottom + 2 * top) / (3 * (top + bottom)) - depth / 2;
        return TrapezoidTorsion(depth, top, bottom, 90, true, out _, out _) + area * off * off;
    }

    /// <summary>Why SAFE 20.1's file does not get a steel I of these sizes, or null: only sizes that are no steel I.</summary>
    public static string? Safe20SteelIUnknown(double d, double b, double tf, double tw, double? bottomWidth = null, double? bottomThickness = null) =>
        (bottomWidth ?? b) is var bb && (bottomThickness ?? tf) is var tfb
            && (d <= 0 || Math.Min(b, bb) <= 0 || Math.Min(tf, tfb) <= 0 || tw <= 0 || tf + tfb >= d || tw >= Math.Min(b, bb)) ? $"a steel I {Safe20SteelISize(d, b, tf, tw, bb, tfb)}" : null;

    static string Safe20SteelISize(double d, double b, double tf, double tw, double bb, double tfb) =>
        $"{N(d)} x {N(b)} x {N(tf)} x {N(tw)}" + (bb == b && tfb == tf ? "" : $" with a bottom flange {N(bb)} x {N(tfb)}");

    /// <summary>Why a section's values are written by the saves' rules but not proven, or null: his saves are all in inches (the
    /// rules hold a section's proportions only, so any unit follows them), and have no part this thin and no corner on a slice
    /// line of the shear area. Refused until Ahmed's "try to find solutions without saves" (2026-12-23).</summary>
    public static string? Safe20SectionDoubt(double lengthM, double d = 0, double b = 0, double tf = 0, double tw = 0, double bb = 0, double tfb = 0, (double X, double Y)[]? clockwise = null) =>
        Math.Abs(lengthM - 0.0254) > 1e-9 ? "in a file whose length unit is not the inch"
        : clockwise is null ? null
        : tf < 0.0075 * b || tfb < 0.0075 * bb || tw < Math.Max(d, Math.Max(b, bb)) / 500 || (Math.Min(b, bb) - tw) / 2 < 0.0075 * b ? "with parts this thin"
        : OutlineRounding(PastLines(clockwise)) ? "with a corner on a slice line of its shear area"
        : null;

    void SayDoubt(string what, string? doubt) { if (doubt is not null) NotProven($"{what} {doubt}"); }

    /// <summary>Why SAFE 20.1's file does not get this fillet radius, or null.</summary>
    public static string? Safe20FilletUnknown(double d, double b, double tf, double tw, double r, double? bottomWidth = null, double? bottomThickness = null) =>
        r < 0 || r > (Math.Min(b, bottomWidth ?? b) - tw) / 2 || 2 * r > d - tf - (bottomThickness ?? tf) ? $"a fillet radius of {N(r)}" : null;

    /// <summary>Why SAFE 20.1's file does not get a trapezoid of these sizes, or null.</summary>
    public static string? Safe20TrapezoidUnknown(double depth, double top, double bottom) =>
        depth <= 0 || top <= 0 || bottom <= 0 ? $"a trapezoid {N(depth)} x {N(top)} x {N(bottom)}" : null;

    /// <summary>Why SAFE 20.1's file does not get a circle of this diameter, or null.</summary>
    public static string? Safe20CircleUnknown(double diameter) => diameter <= 0 ? $"a circle of diameter {N(diameter)}" : null;

    /// <summary>Adds a steel I (sec-steel-i.FDB; with a bottom flange of its own, sec-steel-i-2.FDB of 2026-12-23, top 10 x 1
    /// and bottom 14 x 1.5) to SAFE 20.1's file, on a copy of one of its concrete column rectangles; a fillet radius comes
    /// after it (SetSafe20Fillet).</summary>
    public void AddSafe20SteelI(string name, string like, string material, double d, double b, double tf, double tw, double lengthM, double? bottomWidth = null, double? bottomThickness = null)
    {
        double bb = bottomWidth ?? b, tfb = bottomThickness ?? tf;
        if (Safe20SteelIUnknown(d, b, tf, tw, bb, tfb) is { } unknown) throw Refused($"frame section {name}: {unknown}");
        SayDoubt($"steel I {name}", Safe20SectionDoubt(lengthM, d, b, tf, tw, bb, tfb, IOutline(d, b, tf, tw, bb, tfb)));
        var section = Safe20Section(name, like, material, steel: true);
        var s = section.Items!;
        s[8].Number = 1;
        foreach (var (k, v) in new[] { (12, d), (13, b), (14, tf), (15, tw), (16, tw), (17, tw), (18, bb), (19, tfb) }) SetDouble(s[k], v);
        // The warping constant: the distance between the flanges' middles squared, times their two inertias one after the other.
        double top = tf * b * b * b / 12, bottom = tfb * bb * bb * bb / 12, between = d - (tf + tfb) / 2;
        SetDouble(s[69], bb == b && tfb == tf ? tf * b * b * b / 24 * (d - tf) * (d - tf) : between * between * top * bottom / (top + bottom));
        // The concrete values the form gives a steel section, and no bars.
        var c = s[7].Items!;
        c[14].Number = c[15].Number = 3;
        c[13].Number = 8;
        section.Field("Rebars")!.Items = null;
        s[86].Number = 0;
        if (section.Field("TimeDependent") is { Items: { Count: > 4 } time } && EdbSafeValues.Tail(time) is { } creep)
        {
            SetDouble(time[1], 1);
            // Lengths in the file's own unit: 20, 40 and 10 in Ehab's inch file, 0.6 and 1.2 in the metre files of SAFE 22.7.
            foreach (var (k, v) in new[] { (1, 20.0), (2, 20.0), (3, 20.0), (7, 40.0), (8, 40.0), (16, 10.0) }) SetDouble(creep[k], Math.Abs(lengthM - 0.0254) < 1e-9 ? v : v * 0.0254 / lengthM);
        }
        Safe20SteelValues(section, d, b, tf, tw, bb, tfb, 0);
        Model.Section(PropertiesSection).Field("FrameSections")!.Items!.Add(section);
        Changed();
    }

    /// <summary>Gives a steel I of SAFE 20.1's file its fillet radius (sec-steel-i-fillet.FDB). One whose flanges differ has it by
    /// the two saves' rules together, the fillets' and the two flanges', which no save shows (Ahmed 2026-12-23).</summary>
    public void SetSafe20Fillet(string name, double r, double lengthM)
    {
        if (!IsSafe20) throw Refused($"frame section {name}: {FilletRefusal}");
        var section = FrameSectionRecord(name);
        if (!Is(section, "FrameSection", 14) || section.Items![8].Number != 1) throw Refused($"a fillet radius on {name}, which is not a steel I");
        var s = section.Items;
        var (d, b, tf, tw, bb, tfb) = (s[12].Double, s[13].Double, s[14].Double, s[15].Double, s[18].Double, s[19].Double);
        if (Safe20FilletUnknown(d, b, tf, tw, r, bb, tfb) is { } unknown) throw Refused($"frame section {name}: {unknown}");
        SayDoubt($"the fillet of steel I {name}", bb != b || tfb != tf ? "with two different flanges" : Safe20SectionDoubt(lengthM, d, b, tf, tw, bb, tfb, Safe20FilletClockwise(d, b, tf, tw, bb, tfb, r)));
        Safe20SteelValues(section, d, b, tf, tw, bb, tfb, r);
        Changed();
    }

    // The fillet radius, outline and properties of a steel I. With two different flanges, fields 29, 31 and 33 are the centroid,
    // the plastic axis and the shear centre up from the middle of the depth: -2.2274, -7.6161 and -4.9760 in sec-steel-i-2.FDB.
    void Safe20SteelValues(Value section, double d, double b, double tf, double tw, double bb, double tfb, double r)
    {
        var equal = bb == b && tfb == tf;
        SetDouble(section.Items![21], r);
        var p = equal ? Safe20IOutline(d, b, tf, tw, r) : r > 0 ? Safe20UnequalFillets(d, b, tf, tw, bb, tfb, r) : Safe20UnequalOutline(d, b, tf, tw, bb, tfb);
        var (area, xc, yc, i33, i22, _) = OutlineProperties(p);
        var clockwise = r > 0 ? Safe20FilletClockwise(d, b, tf, tw, bb, tfb, r) : IOutline(d, b, tf, tw, bb, tfb);
        double as2 = Safe20ShearArea(clockwise, false, i33), as3 = Safe20ShearArea(clockwise, true, i22);
        if (equal)
            Safe20Values(section, area, area, (2 * b * tf * tf * tf + (d - tf) * tw * tw * tw) / 3, i33, i22, as2, as3, d / 2, d / 2, b / 2, Plastic(p, 1, yc), Plastic(p, 0, xc), i33, i22);
        else
        {
            var yp = PlasticAxis(y => AreaBelow(p, y), area, d, yc);   // by the program's own search, 2.5e-6 off the exact axis in the save
            double top = tf * b * b * b / 12, bottom = tfb * bb * bb * bb / 12;
            SetDouble(section.Items[29], yc - d / 2);
            SetDouble(section.Items[31], yp - d / 2);
            SetDouble(section.Items[33], tfb / 2 + (d - (tf + tfb) / 2) * top / (top + bottom) - d / 2);
            var j = (b * tf * tf * tf + bb * tfb * tfb * tfb + (d - (tf + tfb) / 2) * tw * tw * tw) / 3;
            Safe20Values(section, area, area, j, i33, i22, as2, as3, d - yc, yc, Math.Max(b, bb) / 2, Plastic(p, 1, yp), Plastic(p, 0, xc), i33, i22);
        }
        Safe20Outline(section, p, steel: true);
    }

    // The area of an outline under a level.
    static double AreaBelow((double X, double Y)[] p, double level)
    {
        double twice = 0;
        for (var i = 0; i < p.Length; i++)
        {
            var (a, b) = (p[i], p[(i + 1) % p.Length]);
            // Each side's strip to the left of it, from the lowest level up to this one.
            double low = Math.Min(a.Y, level), high = Math.Min(b.Y, level);
            if (low == high) continue;
            double At(double y) => a.X + (y - a.Y) / (b.Y - a.Y) * (b.X - a.X);
            twice += (At(low) + At(high)) * (high - low);
        }
        return Math.Abs(twice) / 2;
    }

    // The outline from the top left on, the narrower flange in the middle of the wider one's width.
    static (double X, double Y)[] Safe20UnequalOutline(double d, double b, double tf, double tw, double bb, double tfb)
    {
        double w = Math.Max(b, bb), left = (w - tw) / 2, right = (w + tw) / 2, t0 = (w - b) / 2, b0 = (w - bb) / 2;
        return [(t0, d), (t0 + b, d), (t0 + b, d - tf), (right, d - tf), (right, tfb), (b0 + bb, tfb), (b0 + bb, 0), (b0, 0), (b0, tfb), (left, tfb), (left, d - tf), (t0, d - tf)];
    }

    // The same with fillets, in the order of Safe20IOutline.
    static (double X, double Y)[] Safe20UnequalFillets(double d, double b, double tf, double tw, double bb, double tfb, double r)
    {
        double w = Math.Max(b, bb), left = (w - tw) / 2, right = (w + tw) / 2, t0 = (w - b) / 2, b0 = (w - bb) / 2;
        return [(t0, d), (t0 + b, d), (t0 + b, d - tf), .. Fillet(right + r, d - tf - r, r, 90), .. Fillet(right + r, tfb + r, r, 180), (b0 + bb, tfb), (b0 + bb, 0), (b0, 0), (b0, tfb),
            .. Fillet(left - r, tfb + r, r, 270), .. Fillet(left - r, d - tf - r, r, 0), (t0, d - tf)];
    }

    // A fillet of SAFE 20.1: a 90 degree arc in 30 degree steps from an angle on.
    static IEnumerable<(double, double)> Fillet(double cx, double cy, double r, double from) =>
        r == 0 ? [(cx, cy)] : Enumerable.Range(0, 4).Select(k => (cx + r * Math.Cos((from + 30 * k) * Math.PI / 180), cy + r * Math.Sin((from + 30 * k) * Math.PI / 180)));

    /// <summary>Adds a concrete trapezoid (sec-trapezoid.FDB) to SAFE 20.1's file, its bars as ETABS's form places them
    /// (AddTrapezoidSection), which the save's twelve bars follow.</summary>
    public void AddSafe20Trapezoid(string name, string like, string material, double depth, double top, double bottom, double lengthM)
    {
        if (Safe20TrapezoidUnknown(depth, top, bottom) is { } unknown) throw Refused($"frame section {name}: {unknown}");
        SayDoubt($"trapezoid {name}", Safe20SectionDoubt(lengthM));
        var section = Safe20Section(name, like, material, steel: false);
        var s = section.Items!;
        double d = depth, b = top, bb = bottom, w = Math.Max(b, bb), slope = (b - bb) / d;
        s[8].Number = TrapezoidShape;
        foreach (var (k, v) in new[] { (12, d), (13, b), (18, bb) }) SetDouble(s[k], v);
        var area = d * (b + bb) / 2;
        var yc = d * (bb + 2 * b) / (3 * (b + bb));
        var i33 = d * d * d * (b * b + 4 * b * bb + bb * bb) / (36 * (b + bb));
        var i22 = d * (b + bb) * (b * b + bb * bb) / 48;
        double Below(double p) => bb * p + slope * p * p / 2;
        double Moment(double a, double c) => bb * (c * c - a * a) / 2 + slope * (c * c * c - a * a * a) / 3;
        var yp = PlasticAxis(Below, area, d, yc);
        var z33 = Moment(yp, d) - yp * (area - Below(yp)) - (Moment(0, yp) - yp * Below(yp));
        SetDouble(s[29], yc - d / 2);
        SetDouble(s[31], yp - d / 2);
        var outline = TrapezoidOutline(d, b, bb);
        // The torsion constant follows no exact rule found yet: the saves' own proportions have SAFE's, the others the closest
        // rule, within 0.12% of the three saves (Ahmed 2026-12-23: tried without a save, and said).
        var known = Safe20TrapezoidTorsion(d, b, bb);
        var torsion = known ?? Safe20TrapezoidTorsionNear(d, b, bb);
        if (known is null) NotProven($"the torsion constant of trapezoid {name}, {N(torsion)} by the closest rule found (within 0.12% of SAFE's own on its three saves)");
        Safe20Values(section, area, area, torsion, i33, i22, Safe20ShearArea(outline, false, i33), Safe20ShearArea(outline, true, i22),
            d - yc, yc, w / 2, z33, d * (b * b + b * bb + bb * bb) / 12, i33, i22);
        Safe20Outline(section, outline, steel: false);
        if (section.Field("TimeDependent") is { Items: { Count: > 1 } time }) SetDouble(time[1], 1);

        var c = s[7].Items!;
        if (c[14].Number < 2 || c[15].Number < 2) throw Refused($"bars of {like} ({c[14].Number} along the top, {c[15].Number} along the sides)");
        Safe20Bars(section, SideBars(c, d, b, bb));
        Model.Section(PropertiesSection).Field("FrameSections")!.Items!.Add(section);
        Changed();
    }

    /// <summary>The torsion constant of a circle over its diameter to the fourth, in ETABS 22.7's own circles.</summary>
    const double Circle227Torsion = 0.095695112654, Circle227TorsionLarge = 0.0969135933022;

    /// <summary>Adds a concrete circle (sec-circle.FDB) to SAFE 20.1's file: a column section, its bars evenly round the
    /// cover line from the right side on. SAFE 22.7's (format 19) follows the six circles of a real model saved by ETABS 22.7,
    /// 0.8 to 1.5 m: the same outline, areas and moduli, and ETABS's own torsion constant.</summary>
    /// <param name="rebar">The section's bars in the .e2k's words (PATTERN C-8, COVER...), or null for the copied column's.</param>
    public void AddSafe20Circle(string name, string like, string material, double diameter, IReadOnlyDictionary<string, string>? rebar, double lengthM)
    {
        if (Safe20CircleUnknown(diameter) is { } unknown) throw Refused($"frame section {name}: {unknown}");
        SayDoubt($"circle {name}", IsSafe20 ? Safe20SectionDoubt(lengthM) : IsSafe227 ? null : "by the circles of a model ETABS 22.7 saved");
        var section = Safe20Section(name, like, material, steel: false);
        var s = section.Items!;
        double d = diameter, r = d / 2;
        s[8].Number = 9;
        foreach (var (k, v) in new[] { (12, d), (13, d), (18, 0.0) }) SetDouble(s[k], v);
        var c = s[7].Items!;
        c[10].Number = 2;                                                   // the bars in a circle
        c[13].Number = 8;
        c[14].Number = c[15].Number = 3;
        // ETABS 22.7 draws its circle of 1.5 m with 32 sides and those of 0.8 to 1.2 m with 24.
        var sides = Sections19 && d * lengthM >= 1.5 - 1e-9 ? 32 : 24;
        var outline = Enumerable.Range(0, sides).Select(k => (Math.PI * (1 - 2.0 * k / sides)) is var a ? (r + r * Math.Cos(a), r + r * Math.Sin(a)) : default).ToArray();
        double area = Math.PI * d * d / 4, inertia = Math.PI * d * d * d * d / 64, drawn = OutlineProperties(outline).I33;
        Safe20Values(section, area, OutlineProperties(outline).A, Sections19 ? (sides == 32 ? Circle227TorsionLarge : Circle227Torsion) * d * d * d * d : 2 * inertia, inertia, inertia, 0.9 * area, 0.9 * area, r, r, r, d * d * d / 6, d * d * d / 6, drawn, drawn);
        SetDouble(section.Field("PrincipalAngle")!, 0);                     // of a round shape only the program's own rounding
        Safe20Outline(section, outline, steel: false);
        if (section.Field("TimeDependent") is { Items: { Count: > 1 } time }) SetDouble(time[1], r);
        Model.Section(PropertiesSection).Field("FrameSections")!.Items!.Add(section);
        if (rebar is not null) SetConcreteRebar(name, rebar);
        if (c[13].Number < 3 || r - Safe20BarInset(c) <= 0) throw Refused($"{c[13].Number} bars in circle {name}");
        Safe20Bars(section, RingBars(c, d));
        Changed();
    }

    // A copy of a concrete column rectangle of SAFE 20.1's file under a new name and material, with what every one of the four saves has.
    Value Safe20Section(string name, string like, string material, bool steel)
    {
        if (!IsSafe20 && !Sections19) throw Refused($"frame section {name} in a file of this version");
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        if (sections.Any(x => x.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        var sibling = sections.FirstOrDefault(x => x.Field("Name")?.Text == like) ?? throw new InvalidDataException($"The model has no frame section {like}.");
        if (!Is(sibling, "FrameSection", Sections19 ? 19 : 14) || sibling.Field("Shape")!.Number != 8 || sibling.Items![7] is not { Class: "ConcreteProperties", Items: { Count: > 22 } c } || c[3].Number != 1
            || sibling.Field("Polygons")?.Items is not [{ Items: { Count: > 9 } } polygon] || polygon.Field("Points")?.Items is not { Count: > 0 } || polygon.Field("Curves")?.Items is not { Count: > 0 }
            || sibling.Field("Rebars")?.Items is not { Count: > 0 })
            throw Refused($"a section like {like}, which is not a concrete column rectangle with an outline and bars");
        var (number, type) = MaterialOf(material);
        if (type != (steel ? SteelType : ConcreteType)) throw Refused($"frame section {name} in {material}, which is not a {(steel ? "steel" : "concrete")}");
        var section = Fresh(sibling);
        SetText(section.Items![0], name);
        section.Items[FrameSectionMaterial].Number = number;
        polygon = section.Field("Polygons")!.Items![0];
        polygon.Items![0].Number = number;
        if (IsSafe20) section.Items[63].Number = 0;
        section.Field("Color")!.Number = Safe20SectionColour;
        return section;
    }

    // The properties, one place after ETABS's: area 34 to principal angle 53.
    void Safe20Values(Value section, double area, double drawnArea, double j, double i33, double i22, double as2, double as3, double toTop, double toBottom, double toSide, double z33, double z22, double drawn33, double drawn22)
    {
        var s = section.Items!;
        foreach (var (index, value) in new (int, double)[]
        {
            (34, area), (35, drawnArea), (36, j), (37, i33), (38, i22), (39, 0), (40, as2), (41, as3), (42, i33 / toTop), (43, i33 / toBottom), (44, i22 / toSide), (45, i22 / toSide),
            (46, z33), (47, z22), (48, Math.Sqrt(i33 / area)), (49, Math.Sqrt(i22 / area)), (51, Math.Max(drawn33, drawn22)), (52, Math.Min(drawn33, drawn22)), (53, i33 >= i22 ? 90 : 0),
        })
            SetDouble(s[Sections19 ? index - 1 : index], value); // SAFE 22.7's FrameSection@19 has them where ETABS does
    }

    // The outline's corners and sides, each a straight line from one corner to the next.
    static void Safe20Outline(Value section, (double X, double Y)[] corners, bool steel)
    {
        var polygon = section.Field("Polygons")!.Items![0];
        polygon.Items![5].Number = corners.Length;
        polygon.Items[9].Number = steel ? 0 : 1;
        var (point, curve) = (polygon.Field("Points")!.Items![0], polygon.Field("Curves")!.Items![0]);
        polygon.Field("Points")!.Items = corners.Select(p =>
        {
            var v = Fresh(point);
            SetDouble(v.Field("X")!, p.X);
            SetDouble(v.Field("Y")!, p.Y);
            return v;
        }).ToList();
        polygon.Field("Curves")!.Items = corners.Select((p, k) =>
        {
            var (v, q) = (Fresh(curve), corners[(k + 1) % corners.Length]);
            SetDouble(v.Items![4].Items![0], p.X); SetDouble(v.Items[4].Items![1], q.X);
            SetDouble(v.Items[5].Items![0], p.Y); SetDouble(v.Items[5].Items![1], q.Y);
            return v;
        }).ToList();
    }

    void Safe20Bars(Value section, List<(double X, double Y)> bars)
    {
        var template = section.Field("Rebars")!.Items![0];
        var area = Safe20Area(section.Items![7].Items![20]);
        section.Field("Rebars")!.Items = bars.Select(p =>
        {
            var bar = Fresh(template);
            SetDouble(bar.Field("X")!, p.X);
            SetDouble(bar.Field("Y")!, p.Y);
            SetDouble(bar.Field("Area")!, area);
            SetDouble(bar.Field("Diameter")!, Math.Sqrt(4 * area / Math.PI));
            return bar;
        }).ToList();
        section.Items![IsSafe20 ? 86 : 90].Number = bars.Count;
    }

    static double Safe20Area(Value v) => v.Kind == Kind.Single ? BitConverter.ToSingle(v.Bytes) : v.Double;

    // The bars of a rectangle or trapezoid from the top left on, clockwise: along the top, the right side, the bottom and the
    // left side, on the cover line, evenly.
    static List<(double X, double Y)> SideBars(List<Value> c, double d, double b, double bb)
    {
        int alongTop = (int)c[14].Number, alongSide = (int)c[15].Number;
        double inset = Safe20BarInset(c), w = Math.Max(b, bb), cos = d / Math.Sqrt(d * d + (b - bb) * (b - bb) / 4);
        double Left(double y) => (w - bb) / 2 - (b - bb) / 2 * y / d + inset * cos;
        double Right(double y) => w - Left(y);
        var (yTop, yBottom) = (d - inset, inset);
        var bars = new List<(double X, double Y)>();
        for (var k = 0; k < alongTop; k++) bars.Add((Left(yTop) + k * (Right(yTop) - Left(yTop)) / (alongTop - 1), yTop));
        for (var k = 1; k < alongSide - 1; k++) { var y = yTop - k * (yTop - yBottom) / (alongSide - 1); bars.Add((Right(y), y)); }
        for (var k = 0; k < alongTop; k++) bars.Add((Right(yBottom) - k * (Right(yBottom) - Left(yBottom)) / (alongTop - 1), yBottom));
        for (var k = 1; k < alongSide - 1; k++) { var y = yBottom + k * (yTop - yBottom) / (alongSide - 1); bars.Add((Left(y), y)); }
        return bars;
    }

    // The bars of a circle, evenly round the cover line from the right side on.
    static List<(double X, double Y)> RingBars(List<Value> c, double d)
    {
        var (count, r, ring) = ((int)c[13].Number, d / 2, d / 2 - Safe20BarInset(c));
        return Enumerable.Range(0, count).Select(k => (r + ring * Math.Cos(2 * Math.PI * k / count), r + ring * Math.Sin(2 * Math.PI * k / count))).ToList();
    }

    // From the face to the middle of a bar: the cover, the tie and half the bar.
    static double Safe20BarInset(List<Value> c) =>
        c[12].Double + Math.Sqrt(4 * Safe20Area(c[22]) / Math.PI) + Math.Sqrt(4 * Safe20Area(c[20]) / Math.PI) / 2;

    // A steel I's outline as SAFE 20.1 writes it, from the top left on; each fillet a 90 degree arc in 30 degree steps.
    static (double X, double Y)[] Safe20IOutline(double d, double b, double tf, double tw, double r)
    {
        double right = b / 2 + tw / 2, left = b / 2 - tw / 2;
        return [(0, d), (b, d), (b, d - tf), .. Fillet(right + r, d - tf - r, r, 90), .. Fillet(right + r, tf + r, r, 180), (b, tf), (b, 0), (0, 0), (0, tf),
            .. Fillet(left - r, tf + r, r, 270), .. Fillet(left - r, d - tf - r, r, 0), (0, d - tf)];
    }

    // The outline with fillets from the corner its triangles start at, the third point of the first fillet: the one start
    // of the 24 that gives both of the save's shear areas.
    static (double X, double Y)[] Safe20FilletClockwise(double d, double b, double tf, double tw, double bb, double tfb, double r)
    {
        var p = bb == b && tfb == tf ? Safe20IOutline(d, b, tf, tw, r) : Safe20UnequalFillets(d, b, tf, tw, bb, tfb, r);
        return [.. p[5..], .. p[..5]];
    }

    static double Safe20ShearArea((double X, double Y)[] clockwise, bool acrossWidth, double inertia) =>
        OutlineShearArea(PastLines(clockwise, !acrossWidth, acrossWidth), acrossWidth, inertia);

    // The outline for OutlineShearArea: a corner the slice lines' running sum falls just short of is put past the line, by
    // two millionths of a slice, which is where the save's shear area counts it.
    static (double X, double Y)[] PastLines((double X, double Y)[] outline, bool up = true, bool across = true)
    {
        double Past(double v, double low, double size)
        {
            var lines = SliceLines(size);
            double s = v - low, share = s / size * 100;
            var k = (int)Math.Round(share);
            return k is > 0 and < 100 && Math.Abs(share - k) < 1e-6 && lines[k] < s ? v + 2e-6 * size / 100 : v;
        }
        double x = outline.Min(p => p.X), y = outline.Min(p => p.Y), w = outline.Max(p => p.X) - x, h = outline.Max(p => p.Y) - y;
        return outline.Select(p => (across ? Past(p.X, x, w) : p.X, up ? Past(p.Y, y, h) : p.Y)).ToArray();
    }
}
