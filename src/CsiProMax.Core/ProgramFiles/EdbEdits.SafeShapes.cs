using CsiProMax.E2k;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Concrete Tee, L and General frame sections in SAFE's own file, 20.1 (FrameSection format 14) and 22.7 (format 19), and Concrete
/// Tee and L in ETABS 23.2's, whose record is SAFE 22.7's format 19.
/// - ETABS's own: a tee and an L made through its API and ones of the Engine's it opened and saved again, plain, resized, with a web that tapers,
///   mirrored, as a beam and as a column of 3 x 3 bars (pc-captures' TEEL, TL1 to TL4, 2026-12-23). The Mirror ticks are the first
///   two bytes of field 83, about axis 2 and axis 3 (0.4.121 read the bytes before it as a joist's spans, so the places moved there; put right 2026-12-24). SAFE 22.7 has the same record and gets the same; no save of its own shows one.
/// - The tee: SAFE 20.1's own TEE1 and TEE2 (Ehab's last-values-1, 2026-12-23; the test "a concrete tee is the record SAFE 20.1
///   itself saved" gives the record field for field). Its shape number is 40, its flange is at the top, and with Ignore Flange for
///   Area, Weight and Mass its two areas are the web's below the flange. Not seen in a save, so said to be not proven: other sizes'
///   torsion constant, a web that tapers, Ignore Flange off, a tee as a column, and all of it in SAFE 22.7 (all but the first are ETABS's own).
/// - The outline's values: ETABS 23.2's steel tee (SWEEP5's E01), the same outline, which SAFE's own tee agrees with.
/// - General: the only one in a save (CP1 of ETABS 16's Example01, saved by 23.2: no outline, no rebar), and SAFE's table fields
///   in the order the steel angle's record has the same values. Not proven.
/// - The L and the Mirror ticks: SAFE 20.1's own L-none, L-m2 and T-m3 (Ehab's safe20-sections-l-tee, made through its API, 2026-12-23).
///   The L's shape number is 26, its horizontal leg at the bottom and its corner at the left; the ticks are the sixth and seventh bytes of
///   field 78, about axis 2 and axis 3, and the outline and every value are those of the mirrored shape.
/// SAFE 20.1 has one value more before the area, so everything from the bottom flange on is one place later.
/// </summary>
public sealed partial class EdbEdits
{
    internal const int GeneralShape = 10, ConcreteTeeShape = (int)EdbSafeValues.TeeShape, ConcreteLShape = (int)EdbSafeValues.EllShape;

    /// <summary>A Concrete Tee or L with its form's values, in the file's units.</summary>
    public sealed record FlangedShape(string Shape, double D, double B, double Tf, double Tw, double Tip, bool IgnoreFlange, bool Mirror2, bool Mirror3);

    // The field and the byte in it of each Mirror tick, about axis 2 and axis 3: SAFE 20.1's record, ETABS 23.2's and SAFE 22.7's, and ETABS 20.0 to 22.0's own (2027-01-02).
    static ((int At, int Byte) Two, (int At, int Byte) Three)? MirrorPlaces(Value section) => section.Format switch { 14 or 15 => ((78, 5), (78, 6)), 16 or 17 => ((84, 0), (84, 1)), 18 or 19 => ((83, 0), (83, 1)), _ => null };

    /// <summary>The Mirror ticks of a section, about its axis 2 and its axis 3.</summary>
    internal static (bool Two, bool Three) MirrorsOf(Value section)
    {
        bool On((int At, int Byte) place) => section.Items is { } s && s.Count > place.At && s[place.At].Bytes is var b && b.Length > place.Byte && b[place.Byte] == 1;
        return MirrorPlaces(section) is var (two, three) ? (On(two), On(three)) : (false, false);
    }

    static void SetMirrors(Value section, bool about2, bool about3)
    {
        if (MirrorPlaces(section) is not var (two, three)) return;
        foreach (var (place, on) in new[] { (two, about2), (three, about3) })
        {
            var bytes = section.Items![place.At].Bytes.ToArray();
            bytes[place.Byte] = (byte)(on ? 1 : 0);
            section.Items[place.At].Bytes = bytes;
        }
    }

    /// <summary>A General section's fields by the table's names, with their place in ETABS 23.2's record.</summary>
    internal static readonly (string Field, int At)[] GeneralFields =
    [
        ("t3", 12), ("t2", 13), ("CGOffset3", 27), ("CGOffset2", 28), ("PNAOffset3", 29), ("PNAOffset2", 30), ("SCOffset3", 31), ("SCOffset2", 32), ("Area", 33), ("J", 35), ("I33", 36), ("I22", 37), ("I23", 38),
        ("As2", 39), ("As3", 40), ("S33Pos", 41), ("S33Neg", 42), ("S22Pos", 43), ("S22Neg", 44), ("Z33", 45), ("Z22", 46), ("R33", 47), ("R22", 48),
    ];

    /// <summary>A field's place in a record of either format, from its place in ETABS 23.2's.</summary>
    public static int SectionAt(Value section, int place) => section.Format is >= 14 and <= 17 && place >= 17 ? place + 1 : place;

    /// <summary>The outline of a tee, clockwise from the top left as ETABS 23.2 draws its steel one; the web may be thinner or thicker at its tip.</summary>
    public static (double X, double Y)[] TeeOutline(double d, double b, double tf, double tw, double tip)
    {
        var w = Math.Max(b, Math.Max(tw, tip));
        double At(double width, int side) => (w + side * width) / 2;
        return [(At(b, -1), d), (At(b, 1), d), (At(b, 1), d - tf), (At(tw, 1), d - tf), (At(tip, 1), 0), (At(tip, -1), 0), (At(tw, -1), d - tf), (At(b, -1), d - tf)];
    }

    /// <summary>The outline of a tee or L as it stands in the file, in SAFE's own order of corners (TEE1, L-none, L-m2, T-m3); a mirrored one has the same corners mirrored.</summary>
    static (double X, double Y)[] StandingOutline(bool tee, double d, double b, double tf, double tw, double tip, bool two, bool three)
    {
        (double X, double Y)[] p = tee ? TeeOutline(d, b, tf, tw, tip) : [(0, d), (tip, d), (tw, tf), (b, tf), (b, 0), (0, 0), (0, tf)];
        var w = p.Max(q => q.X);
        return [.. p.Select(q => (two ? w - q.X : q.X, three ? d - q.Y : q.Y))];
    }

    /// <summary>The properties of a tee or L by their places in ETABS 23.2's record.</summary>
    /// <param name="shear">The program's own shear area rule, from an outline, whether across the width, and the inertia.</param>
    /// <param name="two">Mirrored about axis 2, left and right.</param>
    /// <param name="three">Mirrored about axis 3, top and bottom.</param>
    public static List<(int At, double Value)> TeeValues(bool tee, double d, double b, double tf, double tw, double tip, Func<(double X, double Y)[], bool, double, double> shear, bool two = false, bool three = false)
    {
        var p = StandingOutline(tee, d, b, tf, tw, tip, two, three);
        // The program slices a mirrored outline in its own order of corners, which then runs the other way round, so the overlap of its triangles
        // is on the other side: the same as the outline turned half round where the slices are mirrored, and as it was where they are not.
        var (slicedUp, slicedAcross) = (StandingOutline(tee, d, b, tf, tw, tip, three, three), StandingOutline(tee, d, b, tf, tw, tip, two, two));
        double w = p.Max(q => q.X);
        var (area, xc, yc, i33, i22, i23) = OutlineProperties(p);
        // The plastic axes as the program's search leaves them, the one across the width on the outline turned over.
        var across = p.Select(q => (X: q.Y, Y: q.X)).ToArray();
        double py = PlasticAxis(y => AreaBelow(p, y), area, d, yc), px = tee ? w / 2 : PlasticAxis(x => AreaBelow(across, x), area, w, xc);
        // The torsion constant on the program's mesh; an L's shear centre has the mean thickness of a web that tapers, a tee's the one at its flange.
        var mean = (tw + tip) / 2;
        var square = tee ? TeeOutline(d, b, tf, tw, tw) : AngleOutline(d, b, tf, tw);
        var j = tip != tw ? TaperedWebTorsion(tee, d, b, tf, tw, tip, out _) : MeshTorsion([.. square.Select(q => q.X).Distinct().Order()], [0, tee ? d - tf : tf, d], square, b * tf + tw * (d - tf));
        double s3, s2;
        if (tee)
        {
            // Its shear centre is the mean of the flange's and the web's middles, each weighted by its inertia about axis 2.
            double flange = tf * b * b * b / 12, web = (d - tf) * tw * tw * tw / 12;
            (s3, s2) = (0, ((d - tf / 2) * flange + (d - tf) / 2 * web) / (flange + web) - d / 2);
        }
        else (s3, s2) = AngleShearCentre(d, b, tf, mean);
        if (two && s3 != 0) s3 = -s3;
        if (three) s2 = -s2;
        double middle = (i33 + i22) / 2, half = Math.Sqrt(Sq((i33 - i22) / 2) + i23 * i23);
        i23 = tee ? 0 : -i23; // the program's sign
        var angle = tee ? i33 >= i22 ? 90 : 0 : Math.Atan2(2 * i23, i33 - i22) * 90 / Math.PI - 90;
        if (angle < -90) angle += 180;
        return
        [
            (27, tee ? 0 : w / 2 - xc), (28, yc - d / 2), (29, w / 2 - px), (30, py - d / 2), (31, s3), (32, s2), (33, area), (34, area), (35, j), (36, i33), (37, i22), (38, i23),
            (39, shear(slicedUp, false, i33)), (40, shear(slicedAcross, true, i22)), (41, i33 / (d - yc)), (42, i33 / yc), (43, i22 / xc), (44, i22 / (w - xc)), (45, Plastic(p, 1, py)), (46, Plastic(p, 0, px)),
            (47, Math.Sqrt(i33 / area)), (48, Math.Sqrt(i22 / area)), (50, middle + half), (51, middle - half), (52, angle),
        ];
    }

    /// <summary>
    /// SAFE 20.1's torsion constant of a concrete tee or L: the textbook sum for two rectangles that meet (Roark's Formulas for Stress and
    /// Strain, the table of torsion constants: 1/3 - 0.21 b/a (1 - b4/12a4) of the flange, 1/3 - 0.105 of the web, and a part for the
    /// corner, 0.15 for a tee and 0.07 for an L). It gives SAFE's own two to the last digits, 8199.2283041063 and 7871.5483041063 on
    /// 30 x 30 x 8 x 8 in. There both thicknesses are 8, so how the corner's part goes with two different ones is not proven.
    /// </summary>
    public static double Safe20TeeTorsion(bool tee, double d, double b, double tf, double tw)
    {
        double Part(double length, double t, double end, double power) => length * t * t * t * (1.0 / 3 - end * t / length * (1 - Math.Pow(t / length, 4) / power));
        double thin = Math.Min(tf, tw), thick = Math.Max(tf, tw);
        return Part(b, tf, 0.21, 12) + Part(d - tf, tw, 0.105, 192) + (tee ? 0.15 : 0.07) * thin * thick * thick * thick;
    }

    // The design flange of a section's record. SAFE's layout names its fields; ETABS's reads the same bytes as a block of its own, whose first
    // number has the Ignore Flange byte as its last one, and the width and depth at its end.
    const long EtabsFlangeByte = 1L << 24;
    static (bool Ignored, Value Width, Value Depth)? FlangeOf(Value time) =>
        time.Field("Flange") is { } tick ? (tick.Number == 1, time.Field("FlangeWidth")!, time.Field("FlangeDepth")!)
        : time.Items is { Count: 5 } t && t[4].Items is { Count: 18 } block ? ((block[0].Number & EtabsFlangeByte) != 0, block[16], block[17]) : null;

    /// <summary>Whether a section of either program's file has Ignore Flange for Area, Weight and Mass.</summary>
    internal static bool FlangeIgnored(Value section) => section.Field("TimeDependent") is { } time && FlangeOf(time) is { Ignored: true };

    static void SetFlange(Value time, bool ignored, double width, double depth)
    {
        if (FlangeOf(time) is not { } flange) return;
        if (time.Field("Flange") is { } tick) tick.Number = ignored ? 1 : 0;
        else time.Items![4].Items![0].Number = time.Items[4].Items![0].Number & ~EtabsFlangeByte | (ignored ? EtabsFlangeByte : 0);
        SetDouble(flange.Width, width);
        SetDouble(flange.Depth, depth);
    }

    /// <summary>Why SAFE's file does not get a tee or L of these sizes, or null: only sizes that are none.</summary>
    public static string? TeeUnknown(string shape, double d, double b, double tf, double tw, double tip) =>
        d > 0 && b > 0 && tf > 0 && tw > 0 && tip > 0 && tf < d && tw < b && tip < b ? null : $"a {shape} {N(d)} x {N(b)} x {N(tf)} x {N(tw)}{(tip == tw ? "" : $" ({N(tip)} at its tip)")}";

    /// <summary>Adds a Concrete Tee or L, a beam section, to SAFE's or ETABS's file, on a copy of one of its concrete sections with an outline.</summary>
    /// <param name="it">Its sizes, Mirror ticks and Ignore Flange for Area, Weight and Mass, which SAFE's form ticks for a new one.</param>
    /// <param name="lengthM">The file's length unit in metres.</param>
    public void AddSafeTee(string name, string like, string material, FlangedShape it, double lengthM)
    {
        var (shape, d, b, tf, tw, tip, ignoreFlange, two, three) = it;
        var tee = shape == "Concrete Tee";
        if (TeeUnknown(shape, d, b, tf, tw, tip) is { } unknown) throw Refused($"frame section {name}: {unknown}");
        var section = SafeShapeCopy(name, like, material);
        if (section.Field("Polygons")?.Items is not [{ Items: { Count: > 9 } } polygon] || polygon.Field("Points")?.Items is not { Count: > 0 } || polygon.Field("Curves")?.Items is not { Count: > 0 })
            throw Refused($"a section like {like}, which has no outline");
        var s = section.Items!;
        polygon.Items![0].Number = s[FrameSectionMaterial].Number;
        s[8].Number = tee ? ConcreteTeeShape : ConcreteLShape;
        // The bottom flange of a tee is what the form had before it, 24 x 6 in or 600 x 150 mm, and an L's 0 x 6; neither has a use for it.
        double inch = 0.0254 / lengthM, six = Math.Abs(lengthM - 0.0254) < 1e-9 || Math.Abs(lengthM - 0.3048) < 1e-9 ? 6 * inch : 0.15 / lengthM;
        foreach (var (at, v) in new[] { (12, d), (13, b), (14, tf), (15, tw), (16, tip), (17, tee ? 4 * six : 0), (18, six) }) SetDouble(s[SectionAt(section, at)], v);
        // SAFE 20.1 has the web once more after it; which of the two is the tip's is not known, so both are.
        if (section.Format == 14) SetDouble(s[17], tip);
        SetMirrors(section, two, three);
        foreach (var (at, v) in TeeValues(tee, d, b, tf, tw, tip, IsSafe20 ? Safe20ShearArea : OutlineShearArea, two, three)) SetDouble(s[SectionAt(section, at)], v);
        var outline = StandingOutline(tee, d, b, tf, tw, tip, two, three);
        Safe20Outline(section, outline, steel: false);
        polygon.Items[9].Number = 0;
        double mean = (tw + tip) / 2, area = b * tf + mean * (d - tf);
        if (IsSafe20) SetDouble(s[SectionAt(section, 35)], Safe20TeeTorsion(tee, d, b, tf, mean));
        if (ignoreFlange) foreach (var at in new[] { 33, 34 }) SetDouble(s[SectionAt(section, at)], area - b * tf);
        // The warping constant: the flange's and the web's, each about its own middle; an L's leg is as long as from the other's middle. ETABS has the
        // web's thickness at the flange also where it tapers, and an L's flange thickness for both its legs (TL2, TL4).
        SetDouble(s[SectionAt(section, 68)], (tee ? Math.Pow(b * tf, 3) / 144 : Math.Pow(tf * (b - tw / 2), 3) / 36) + Math.Pow((tee ? tw : tf) * (d - tf / 2), 3) / 36);
        s[7].Items![3].Number = 2;
        s[7].Items![14].Number = s[7].Items![15].Number = IsSafe20 ? 4 : 3;
        NoDrawnBars(section);
        var time = section.Field("TimeDependent") is { } t && FlangeOf(t) is not null ? t : throw NoTemplate($"the design data of frame section {like}");
        // The notional size: twice the whole area over the outline's length. The design flange is the section's own until its form says another.
        SetDouble(time.Items![1], 2 * area / outline.Select((p, k) => Math.Sqrt(Sq(p.X - outline[(k + 1) % outline.Length].X) + Sq(p.Y - outline[(k + 1) % outline.Length].Y))).Sum());
        // ETABS leaves that one's sizes as the section it copies has them (TL3, TL4).
        if (IsEtabsFile && FlangeOf(time) is { } design) SetFlange(time, ignoreFlange, design.Width.Double, design.Depth.Double); else SetFlange(time, ignoreFlange, b, tf);
        Model.Section(PropertiesSection).Field("FrameSections")!.Items!.Add(section);
        // SAFE's own: TEE1 and T-m3, and an L with no tick or the one about axis 2, in inches.
        var seen = Math.Abs(inch - 1) < 1e-6 && (d, b, tf, tw, tip) == (30, 30, 8, 8, 8) && (tee ? ignoreFlange != three : !ignoreFlange && !three);
        if (!IsEtabsFile && !(IsSafe20 && seen)) NoSaveShows($"{shape} {name}");
        // ETABS joins points of its mesh that are too close, as a trapezoid's (TrapezoidUnknown).
        else if (IsEtabsFile && tip != tw) { TaperedWebTorsion(tee, d, b, tf, tw, tip, out var closest); if (closest < 0.02) NoSaveShows($"the torsion constant of {shape} {name}"); }
        // Its two with both (TL4) had the tick set later in a table, which left their areas whole.
        if (IsEtabsFile && tip != tw && ignoreFlange) NoSaveShows($"the area of {shape} {name}, whose web tapers, with Ignore Flange");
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
        NoSaveShows($"General section {name}");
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
        if (!IsSafe20 && !IsSafe227 && !IsEtabsFile) throw Refused($"frame section {name} in this program's file");
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        if (sections.Any(x => x.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        var sibling = sections.FirstOrDefault(x => x.Field("Name")?.Text == like) ?? throw new InvalidDataException($"The model has no frame section {like}.");
        if (!Is(sibling, "FrameSection", IsSafe20 ? 14 : 19) || sibling.Items![7] is not { Class: "ConcreteProperties", Items.Count: > 22 }) throw Refused($"a section like {like}, which has no concrete data");
        var section = Fresh(sibling);
        SetText(section.Items![0], name);
        section.Items[FrameSectionMaterial].Number = MaterialOf(material).Number;
        if (IsSafe20) section.Items[63].Number = 0; // as each of SAFE 20.1's own new sections
        section.Field("Color")!.Number = Safe20SectionColour;
        SetMirrors(section, false, false);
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
        if (!IsSafe20 && !IsSafe227 && section.Field("Shape")!.Number is not (ConcreteTeeShape or ConcreteLShape)) throw Refused($"section {name}'s rebar changed between beam and column");
        var flanged = section.Field("Shape")!.Number is ConcreteTeeShape or ConcreteLShape;
        if (column && !flanged && section.Field("Shape")!.Number is not (8 or 9 or TrapezoidShape)) throw Refused($"section {name} as a column: no save shows a column's bars in this shape");
        c[3].Number = column ? 1 : 2;
        // ETABS's own tee and L columns show theirs (TL4).
        if (!(IsEtabsFile && flanged && column)) NoSaveShows($"section {name} made a {(column ? "column" : "beam")}");
        if (!column || section.Field("Rebars")?.Items is { Count: > 0 }) return;
        var bar = Model.Section(PropertiesSection).Field("FrameSections")!.Items!.Select(x => x.Field("Rebars")?.Items?.FirstOrDefault()).FirstOrDefault(b => b is not null);
        if (bar is null && flanged) { NoSaveShows($"section {name} made a column, with no bars drawn"); return; }
        bar = bar
            ?? throw Refused($"section {name} as a column: the file has no column section whose bars show how they are kept");
        bar = Fresh(bar);
        bar.Items![0].Number = c[1].Number; // the bars' material
        section.Field("Rebars")!.Items = [bar];
    }
}
