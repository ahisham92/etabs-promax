using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using CsiProMax.E2k;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>Drawn sections (Section Designer) in the .sdb (2026-12-24): a frame section of shape 13 and its own entry in the list of drawn sections, which holds
/// every shape. A new one starts from SAP2000 26.3's own records of one (Seeds/drawn-sap2000.txt), so the fields a shape does not use are SAP2000's own; its
/// sizes, places, materials and worked values are put in, where SAP2000's saves of 25 sections (SDS, one of each shape and arrangement of bars) keep them.</summary>
public sealed partial class SdbEdits
{
    static readonly Lazy<Dictionary<int, byte[]>> DrawnSeeds = new(() =>
    {
        const string seed = "drawn-sap2000.txt";
        using var stream = typeof(SdbEdits).Assembly.GetManifestResourceStream(seed) ?? throw new InvalidOperationException(seed + " is missing.");
        using var reader = new StreamReader(stream);
        var all = new Dictionary<int, byte[]>();
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var space = line.IndexOf(' ');
            using var gzip = new GZipStream(new MemoryStream(Convert.FromBase64String(line[(space + 1)..])), CompressionMode.Decompress);
            using var bytes = new MemoryStream();
            gzip.CopyTo(bytes);
            all[int.Parse(line[..space], System.Globalization.CultureInfo.InvariantCulture)] = bytes.ToArray();
        }
        return all;
    });

    const int DrawnShape = 13;

    static Value DrawnSeed(int kind, RecordLayouts layouts, int version) => layouts.ReadRecord(DrawnSeeds.Value[kind], version);

    /// <summary>A drawn section as the save plans it: its shapes in SAP2000's kinds, its material, what it is designed as (0 no check or design, 1 general steel,
    /// 2 concrete column), its angle, and for a concrete column whether its bars are designed or checked.</summary>
    public sealed record Drawn(IReadOnlyList<SdShapes.Shape> Shapes, string Material, int Design, double Angle, bool Designed = false);

    // The concrete data SAP2000 gives a drawn section it designs as a concrete column (Q-DT2 and Q-DT3 of NPQ5 U04, 2026-12-31): the default column's.
    Value DrawnConcrete(bool designed)
    {
        var made = Blank("S_CP", 1);
        var c = new Value { Kind = Kind.Record, Name = "Concrete", Class = made.Class, Format = made.Format, Items = made.Items };
        var o = c.Items!;
        var metre = TwoFeet / 0.6096;
        foreach (var (at, number) in new[] { (0, 1), (3, 1), (10, 1), (11, 1), (13, 8), (14, 3), (15, 3), (16, designed ? 1 : 0), (17, 8), (18, 3), (20, 3), (21, 3), (22, 8) }) o[at].Number = number;
        foreach (var (at, length) in new[] { (4, 0.06), (5, 0.06), (12, 0.04), (19, 0.15) }) SetDouble(o[at], length * metre);
        return c;
    }

    /// <summary>Adds a frame section drawn in Section Designer.</summary>
    public void AddDrawnSection(string name, Drawn drawn, long? color = null)
    {
        Unlocked();
        var sections = List("FrameSections");
        if (sections.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        if (sections.Any(s => s.Class == "SECTIONARRAY" && s.Format != 7)) throw Refused($"a drawn section {name} in a file whose sections are not SAP2000 26.3's record (SDS's)");
        var (materials, bars, shapes) = (List("Materials"), List("RebarSizes"), drawn.Shapes);
        int Material(string n) => materials.FindIndex(m => m.Field("Name")?.Text == n) is var at and >= 0 ? at + 1 : throw Refused($"{name} with a shape of {n}, which the file has no material of");
        Value Of(string n) => materials[Material(n) - 1];
        double Modulus(string n, string which) => MaterialNumber(Of(n), which) is > 0 and var v ? v : throw Refused($"{name} with a shape of {n}, which has no {which}");
        double Strength(string n) => MaterialNumber(Of(n), "Strength") is > 0 and var v ? v : 1;
        bool Concrete(string n) => Of(n).Field("Type")!.Number == 2;
        // A shape's own bars are kept by their size alone, a bar drawn by itself with its area and diameter too (SD21 and SD25).
        Value Bar(string size, bool whole)
        {
            var at = bars.FindIndex(b => b.Field("Name")?.Text == size);
            if (at < 0) throw Refused($"{name} with bars {size}, a size the file does not have");
            var bar = Clone(DrawnSeed(1, Model.Layouts, Model.Version).Field("Shapes")!.Items![0].Field("Solid")!.Items![7].Items![0]);
            bar.Items![1].Number = at + 1;
            if (!whole) return bar;
            // Single precision numbers in inches there (SD25).
            SetDouble(bar.Items[2], (float)(bars[at].Field("Area")!.Double / (0.0254 * 0.0254)) * (0.0254 * 0.0254));
            SetDouble(bar.Items[3], (float)(bars[at].Field("Diameter")!.Double / 0.0254) * 0.0254);
            return bar;
        }
        double Area(string size) => bars.Find(b => b.Field("Name")?.Text == size)?.Field("Area")!.Double ?? 0;

        var solids = shapes.Where(s => s.Solid).ToList();
        var worked = Worked(drawn, Modulus, Strength);
        var (v, own) = (worked.Values, worked.Row);
        var (up, main) = (v.Upright, v.Principal);
        double depth = v.Top - v.Bottom, width = v.Right - v.Left, middleX = (v.Left + v.Right) / 2, middleY = (v.Bottom + v.Top) / 2;
        double j = own["TorsConst"], top = own["S33Top"], bottom = own["S33Bot"], left = own["S22Left"], right = own["S22Right"], r33 = own["R33"], r22 = own["R22"];

        // The area of the section's own material that weighs, and that has the mass of, the whole (a steel I in a concrete section, Q-MIX of NPQ5 U07).
        double By(string field)
        {
            double Per(string n) => Of(n).Field("Temperatures")?.Items is [{ } first, ..] && first.Field(field) is { } d ? d.Double : 0;
            return Per(drawn.Material) is > 0 and var own1 && solids.Exists(s => s.Material != drawn.Material) ? SdShapes.ForSap2000(shapes, s => Per(s.Material) / own1, _ => 1).Upright.Area : up.Area;
        }

        // The section designer's entry.
        var entry = DrawnSeed(1, Model.Layouts, Model.Version);
        var s1 = entry.Items!;
        SetText(s1[0], name);
        s1[2].Number = Material(drawn.Material); // its place in the list, not its type (Q-DT1 to Q-DT3, 2026-12-31)
        s1[3].Number = drawn.Design;
        entry.Field("NumShapes")!.Number = shapes.Count;
        if (drawn is { Design: 2, Designed: true })
        {
            // A column to design: SAP2000 works its interaction out for eight ratios of steel, 0.2% to 10% (Q-DT3).
            double[] steels = [0.002, 0.009000000000000001, 0.018333333333333333, 0.030000000000000006, 0.044000000000000004, 0.060333333333333336, 0.079, 0.1];
            (s1[11].Number, s1[12].Number, s1[18].Number) = (1, steels.Length, steels.Length);
            Fill(s1[13], steels.Select(r => { var n = new Value { Kind = Kind.Double, Bytes = new byte[8] }; SetDouble(n, r); return n; }).ToList());
        }
        SetDouble(s1[6], drawn.Angle);
        SetDouble(s1[23], up.X); SetDouble(s1[24], up.Y);
        var p = s1[25].Items!;
        foreach (var (at, value) in new[]
        {
            (0, depth), (1, width), (2, up.Y - middleY), (3, middleX - up.X), (4, up.Area), (5, j), (6, up.I22), (7, up.I33), (8, up.I23), (9, v.Angle), (10, v.BetaMajor), (11, up.I22 + up.I33), (12, up.As3), (13, up.As2),
            (14, left), (15, top), (16, right), (17, bottom), (18, up.Z22), (19, up.Z33), (20, r22), (21, r33), (22, Math.Sqrt((up.I22 + up.I33) / up.Area)), (23, up.X), (24, up.Y), (25, v.Up), (26, v.Across), (27, By("UnitWeight")), (28, By("UnitMass")),
            (29, v.BetaMinor), (30, main.Z33), (31, main.Z22), (32, v.PrincipalAcross), (33, v.PrincipalUp), (34, main.I22), (35, main.I33),
        }) SetDouble(p[at], value);
        // Its hinge: the pull of the steel and the bars, the squash load with 0.85 f'c of the concrete they leave, and the concrete's notional size.
        double pull = 0, squash = 0;
        void Pull(double area, string of, (double X, double Y) at)
        {
            var under = solids.LastOrDefault(c => Concrete(c.Material) && SdShapes.Inside(c.Outline, at));
            pull += area * Strength(of);
            squash += area * (Strength(of) - (under is null ? 0 : 0.85 * Strength(under.Material)));
        }
        foreach (var x in shapes)
        {
            if (x.Solid && Concrete(x.Material)) squash += 0.85 * Strength(x.Material) * SdShapes.OutlineArea(x); else if (x.Solid) Pull(SdShapes.OutlineArea(x), x.Material, (x.X, x.Y));
            if (x.Bars.Length == 0) continue;
            double Diameter(string size) => bars.Find(b => b.Field("Name")?.Text == size)?.Field("Diameter")!.Double ?? 0;
            int[] sides = x.Counts.Length > 0 ? x.Counts : x.Solid && x.Tie.Length > 0 ? SdShapes.OwnCounts(x, Diameter) : [.. x.Spacings.Select((at, i) => SdShapes.Between(x.Size[i % 2 == 0 ? 1 : 0], at))];
            Pull(sides.Select((n, i) => n * Area(x.Bars[i])).Sum() + x.Corners.Sum(Area), x.BarMaterial.Length > 0 ? x.BarMaterial : x.Material, (x.X, x.Y));
        }
        var hinge = entry.Field("FiberHinge")!.Items!;
        SetDouble(hinge[6], pull); SetDouble(hinge[7], -squash); SetDouble(hinge[12], -squash / 2);
        SetDouble(hinge[13], v.Perimeter > 0 ? 2 * solids.Where(x => Concrete(x.Material)).Sum(SdShapes.OutlineArea) / v.Perimeter : 0);
        var one = entry.Field("Shapes")!.Items![0];
        entry.Field("Shapes")!.Items = [.. shapes.Select((shape, i) => DrawnRecord(Clone(one), shape, i + 1, name, Material, Bar, Concrete))];
        entry.Field("Shapes")!.Rows = 1;
        entry.Field("Shapes")!.Columns = shapes.Count;

        // The frame section.
        var section = DrawnSeed(0, Model.Layouts, Model.Version);
        var f = section.Items!;
        SetText(f[0], name);
        if (drawn.Design == 2) f[f.IndexOf(section.Field("Concrete")!)] = DrawnConcrete(drawn.Designed);
        SetMaterialOf(section, drawn.Material);
        foreach (var (field, value) in new[] { ("T3", depth), ("T2", width), ("Area", up.Area), ("J", j), ("I33", up.I33), ("I22", up.I22), ("As2", up.As2), ("As3", up.As3), ("Z33", up.Z33), ("Z22", up.Z22), ("R33", r33), ("R22", r22),
            ("S33Top", top), ("S33Bot", bottom), ("S22Left", left), ("S22Right", right) }) SetDouble(section.Field(field)!, value);
        SetDouble(f[22], own["CGOffset3"]); SetDouble(f[23], own["CGOffset2"]); SetDouble(f[47], up.I23);
        if (color is { } c) section.Field("Color")!.Number = c;
        var drawings = root.Field("SDSections") ?? throw NoTemplate("the list of drawn sections");
        drawings.Items ??= [];
        drawings.Items.Add(entry);
        Recount("SDSections");
        SetDrawnPlace(section, drawings.Items.Count);
        sections.Add(section);
        Recount("FrameSections");
        if (solids.Select(x => x.Material).Distinct().Count() > 1) NotProven($"drawn section {name} (Section Designer): the section values of shapes of different materials");
        // A polygon, sector and segment turned 0 to 90 degrees are within 0.25% of SAP2000's own constant, a plate within 1.1% (NPQ10 SD, 2026-12-31). A double angle was not made there.
        if (shapes.Any(x => x.Turn != 0 && x.Kind == SdShapes.Kind.DoubleAngle)) NotProven($"drawn section {name} (Section Designer): the torsion constant of a turned double angle, up to 2.2% under SAP2000's own (NPQ12)");
    }

    /// <summary>A drawn section's values by the columns of SAP2000's frame section table, worked out as it does (SdShapes.ForSap2000).</summary>
    internal static (SdShapes.SapValues Values, Dictionary<string, double> Row) Worked(Drawn drawn, Func<string, string, double> modulus, Func<string, double> strength)
    {
        var v = SdShapes.ForSap2000(drawn.Shapes, s => modulus(s.Material, "E") / modulus(drawn.Material, "E"), s => strength(s.Material) / strength(drawn.Material));
        var up = v.Upright;
        return (v, new(StringComparer.Ordinal)
        {
            ["Area"] = up.Area, ["TorsConst"] = SdShapes.Torsion([.. drawn.Shapes.DistinctBy(s => s.Outline.Length == 0 ? s.GetHashCode().ToString(CultureInfo.InvariantCulture) : string.Join(" ", s.Outline))], s => modulus(s.Material, "G") / modulus(drawn.Material, "G"), sap2000: true), ["I33"] = up.I33, ["I22"] = up.I22, ["I23"] = up.I23, ["AS2"] = up.As2, ["AS3"] = up.As3,
            ["S33Top"] = up.I33 / (v.Top - up.Y), ["S33Bot"] = up.I33 / (up.Y - v.Bottom), ["S22Left"] = up.I22 / (up.X - v.Left), ["S22Right"] = up.I22 / (v.Right - up.X), ["Z33"] = up.Z33, ["Z22"] = up.Z22,
            ["R33"] = Math.Sqrt(up.I33 / up.Area), ["R22"] = Math.Sqrt(up.I22 / up.Area), ["CGOffset3"] = (v.Left + v.Right) / 2 - up.X, ["CGOffset2"] = up.Y - (v.Bottom + v.Top) / 2,
        });
    }

    // A material's modulus, shear modulus or strength (a steel's and a bar's yield, a concrete's f'c), from its own record.
    static double MaterialNumber(Value material, string which)
    {
        if (which == "Strength") return material.Field("Type")!.Number switch
        {
            1 => material.Field("Steel")!.Field("Fy")!.Double, 2 => material.Field("Concrete")!.Field("Fc")!.Double, 4 => material.Field("Aluminum")!.Field("Fty")!.Double, 5 => material.Field("ColdFormed")!.Field("Fy")!.Double,
            6 => material.Field("Rebar")!.Field("Fy")!.Double, 7 => material.Field("Tendon")!.Field("Fy")!.Double, _ => 0,
        };
        double At(string list) => material.Field("Temperatures")?.Items is [{ } first, ..] && first.Field(list)?.Items is [{ } own, ..] ? own.Double : 0;
        return which == "G" ? At("E") / (2 * (1 + At("U"))) : At("E");
    }

    // One shape: SD01's rectangle with its kind, place, materials and sizes put in (each kind's own fields: SDS).
    Value DrawnRecord(Value record, SdShapes.Shape shape, int number, string section, Func<string, int> material, Func<string, bool, Value> bar, Func<string, bool> concrete)
    {
        var o = record.Items!;
        var z = shape.Size;
        var reference = shape.Kind is SdShapes.Kind.RefLine or SdShapes.Kind.RefCircle;
        if (reference || shape.Solid || shape.Kind is SdShapes.Kind.Bar or SdShapes.Kind.BarLine or SdShapes.Kind.BarRectangle or SdShapes.Kind.BarCircle) { }
        else throw Refused($"{section} with a {shape.Kind}, a shape SAP2000's Section Designer draws another way");
        SetText(o[1], shape.Kind switch { SdShapes.Kind.Rectangle => "Rectangle", SdShapes.Kind.SteelI => "ISection", SdShapes.Kind.BarRectangle => "RectBar", var k => k.ToString() } + number.ToString(CultureInfo.InvariantCulture));
        o[2].Number = (int)shape.Kind;
        if (!shape.Solid) o[4].Number = 0;
        // The turn is a double over two whole numbers (SD02), and a polygon's corners say its place.
        var turn = BitConverter.DoubleToInt64Bits(shape.Turn);
        (o[11].Number, o[12].Number) = ((int)turn, (int)(turn >> 32));
        SetDouble(o[13], shape.Kind == SdShapes.Kind.Polygon ? 0 : shape.X);
        SetDouble(o[14], shape.Kind == SdShapes.Kind.Polygon ? 0 : shape.Y);
        o[16].Number = number;
        // The concrete is in the second list and the bars in the first; steel in the first (SD13, SD21), also of a rectangle (Q-DT1, NPQ5 U04).
        var plain = shape.Kind is SdShapes.Kind.Rectangle or SdShapes.Kind.Circle or SdShapes.Kind.Segment or SdShapes.Kind.Sector or SdShapes.Kind.Polygon;
        var (first, second) = (o[8].Items![0].Items!, o[9].Items![0].Items!);
        (first[0].Number, second[0].Number) = reference ? (0, 0) : plain && concrete(shape.Material) ? (shape.Bars.Length > 0 ? material(shape.BarMaterial) : 0, material(shape.Material)) : (material(shape.Material), -1);
        List<Value> steel = o[20].Items!, bars = o[21].Items!, solid = o[22].Items!, pie = o[23].Items!, guide = o[24].Items!;
        List<Value> Numbers(IEnumerable<double> v) => [.. v.Select(d => { var n = new Value { Kind = Kind.Double, Bytes = new byte[8] }; SetDouble(n, d); return n; })];
        void Put(Value list, List<Value> items) { list.Items = items; list.Rows = 1; list.Columns = items.Count; }
        if (shape.Solid && shape.Kind != SdShapes.Kind.Rectangle) { SetDouble(solid[0], 0.5); SetDouble(solid[1], 0.5); if (shape.Kind != SdShapes.Kind.Polygon) solid[2].Number = 3; }
        if (!shape.Solid) { SetDouble(solid[0], 0.5); SetDouble(solid[1], 0.5); solid[2].Number = 3; }
        switch (shape.Kind)
        {
            case SdShapes.Kind.Rectangle: SetDouble(solid[0], z[0]); SetDouble(solid[1], z[1]); break;
            case SdShapes.Kind.Circle: SetDouble(solid[0], z[0]); break;
            case SdShapes.Kind.Segment or SdShapes.Kind.Sector: SetDouble(pie[0], 2 * z[0]); SetDouble(pie[1], z[1]); SetDouble(pie[2], z[2]); break;
            case SdShapes.Kind.Polygon:
                solid[2].Number = shape.Outline.Length;
                Put(solid[3], Numbers(shape.Outline.Select(p => p.X)));
                Put(solid[4], Numbers(shape.Outline.Select(p => p.Y)));
                Put(solid[5], Numbers(shape.Outline.Select(_ => 0.0)));
                break;
            case SdShapes.Kind.Pipe: SetDouble(steel[0], z[0]); SetDouble(steel[3], z[1]); break;
            case SdShapes.Kind.Plate: SetDouble(steel[1], z[0]); SetDouble(steel[2], z[1]); break;
            case SdShapes.Kind.SteelI:
                for (var k = 0; k < 4; k++) SetDouble(steel[k], z[k]);
                SetDouble(steel[4], z.Length > 5 ? z[4] : z[1]); SetDouble(steel[5], z.Length > 5 ? z[5] : z[2]);
                break;
            case SdShapes.Kind.Channel or SdShapes.Kind.SteelTee or SdShapes.Kind.Angle or SdShapes.Kind.Tube: for (var k = 0; k < 4; k++) SetDouble(steel[k], z[k]); break;
            case SdShapes.Kind.DoubleAngle: for (var k = 0; k < 4; k++) SetDouble(steel[k], z[k]); SetDouble(steel[6], z[4]); break;
            case SdShapes.Kind.Bar:
                Put(bars[3], Numbers([shape.X])); Put(bars[4], Numbers([shape.Y])); Put(bars[6], [bar(shape.Bars[0], true)]);
                break;
            case SdShapes.Kind.BarLine:
                Put(bars[3], Numbers([z[0], z[2]])); Put(bars[4], Numbers([z[1], z[3]])); Put(bars[7], [bar(shape.Bars[0], true)]); Put(bars[8], Numbers(shape.Spacings));
                bars[5].Number = shape.EndBars ? 0 : 1;
                break;
            case SdShapes.Kind.BarRectangle:
                SetDouble(bars[0], z[0]); SetDouble(bars[1], z[1]);
                bars[2].Number = 4;
                Put(bars[6], [.. shape.Corners.Select(b => bar(b, false))]); Put(bars[7], [.. shape.Bars.Select(b => bar(b, false))]); Put(bars[8], Numbers(shape.Spacings));
                o[15].Number = 0;
                break;
            case SdShapes.Kind.BarCircle:
                SetDouble(bars[0], z[0]);
                Put(bars[7], [bar(shape.Bars[0], true)]);
                bars[9].Number = shape.Counts[0];
                // Where the first bar stands, a double over eight single bytes (SD27: 20 degrees).
                var start = BitConverter.GetBytes(shape.StartAngle);
                for (var k = 0; k < 8; k++) bars[10 + k].Number = start[k];
                break;
            case SdShapes.Kind.RefLine: SetDouble(guide[0], z[3] - z[1]); SetDouble(guide[1], z[2] - z[0]); break;
            case SdShapes.Kind.RefCircle: SetDouble(guide[0], z[0]); break;
        }
        // Bars of its own: each side's cover, bar and spacing and each corner's bar; a circle's ring by its number, with the angle it starts at.
        if (!plain || shape.Bars.Length == 0) return record;
        o[15].Number = 0;
        second[8].Number = material(shape.BarMaterial);
        Put(solid[6], Numbers(shape.Covers));
        Put(solid[8], [.. shape.Bars.Select(b => bar(b, false))]);
        if (shape.Kind == SdShapes.Kind.Circle) { solid[10].Number = shape.Counts[0]; SetDouble(solid[11], shape.StartAngle); return record; }
        if (shape.Corners.Length > 0) Put(solid[7], [.. shape.Corners.Select(b => bar(b, false))]);
        Put(solid[9], Numbers(shape.Spacings));
        return record;
    }

    /// <summary>The drawn sections of a file in the Engine's SDSECTION lines (each without SDSECTION and the name), by the frame section's name. One with a shape the
    /// Engine has no words for is left out: it stays in the file as it is.</summary>
    internal static Dictionary<string, List<List<string>>> DrawnLines(Value root)
    {
        var all = new Dictionary<string, List<List<string>>>(StringComparer.Ordinal);
        List<Value> Of(string list) => root.Field(list)?.Items ?? [];
        var (drawings, materials, bars) = (Of("SDSections"), Of("Materials"), Of("RebarSizes"));
        foreach (var f in Of("FrameSections"))
        {
            if (f.Field("Shape")?.Number != DrawnShape || f.Items is not { Count: > 56 } || DrawnPlace(f) is var at && (at < 1 || at > drawings.Count)) continue;
            var name = f.Field("Name")!.Text;
            if (drawings[at - 1] is { Class: "S_SDSection", Format: 5 } d && d.Field("Name")!.Text == name && LinesOf(d, f.Field("Concrete")?.Items is { Count: > 16 } c && c[16].Number != 0) is { } lines) all[name] = lines;
        }
        return all;

        List<List<string>>? LinesOf(Value d, bool designed)
        {
            var shapes = d.Field("Shapes")!.Items ?? [];
            if (shapes.Count == 0) return null;
            var lines = new List<List<string>> { new(["TYPE", Q("FRAME"), "DESIGNTYPE", Q(d.Items![3].Number switch { 1 => "STEEL", 2 => "CONCRETE", _ => "OTHER" }), .. (d.Items![3].Number == 2 ? new[] { "DESIGNCHECK", Q(designed ? "DESIGN" : "CHECK") } : []), "NUMSHAPES", W(shapes.Count), "ANGLE", N(d.Items[6].Double)]) };
            for (var i = 0; i < shapes.Count; i++) if (ShapeOf(shapes[i], i + 1) is { } own) lines.AddRange(own); else return null;
            // What the reader of these lines does not take is not given.
            return SdShapes.Read(lines.Skip(1).ToList(), out _, true) is null ? null : lines;
        }

        static string Q(string text) => E2kText.Quote(text);
        static string W(long n) => n.ToString(CultureInfo.InvariantCulture);
        static string N(double v) => E2kText.Number(v);

        List<List<string>>? ShapeOf(Value record, int number)
        {
            if (record is not { Class: "S_SDSectionObject", Format: 2, Items: { } o }) return null;
            var kind = (SdShapes.Kind)o[2].Number;
            var n = W(number);
            string? Material(Value list) => list.Items is [{ Items: { } m }, ..] && m[0].Number is >= 1 and var at && at <= materials.Count ? Q(materials[(int)at - 1].Field("Name")!.Text) : null;
            string? Size(Value? bar) => bar?.Items is { Count: > 1 } b && b[1].Number is >= 1 and var at && at <= bars.Count ? Q(bars[(int)at - 1].Field("Name")!.Text) : null;
            List<Value> steel = o[20].Items!, bar = o[21].Items!, solid = o[22].Items!, pie = o[23].Items!, guide = o[24].Items!;
            string D(List<Value> of, int k) => N(of[k].Double);
            List<string> place = ["XC", N(o[13].Double), "YC", N(o[14].Double)];
            var turn = BitConverter.Int64BitsToDouble((o[12].Number << 32) | (o[11].Number & 0xFFFFFFFFL));
            if (turn != 0) place.AddRange(["ROT", N(turn)]);
            List<string> start = ["SHAPE", n];
            if (kind == SdShapes.Kind.RefCircle) return [[.. start, "SHAPETYPE", Q("REF CIRCLE"), "D", D(guide, 0), .. place]];
            if (kind == SdShapes.Kind.RefLine)
            {
                double dy = guide[0].Double / 2, dx = guide[1].Double / 2, x = o[13].Double, y = o[14].Double;
                return [[.. start, "SHAPETYPE", Q("REF LINE"), "X1", N(x - dx), "Y1", N(y - dy), "X2", N(x + dx), "Y2", N(y + dy)]];
            }
            var plain = kind is SdShapes.Kind.Rectangle or SdShapes.Kind.Circle or SdShapes.Kind.Segment or SdShapes.Kind.Sector or SdShapes.Kind.Polygon;
            if ((plain ? Material(o[9]) ?? Material(o[8]) : Material(o[8])) is not { } material) return null;
            start.AddRange(["MATERIAL", material]);
            if (!plain)
            {
                List<List<string>> ties = [["SHAPE", n, "TIEBARSIZE", Size(o[9].Items![0].Items![11]) ?? Q("#3")]];
                switch (kind)
                {
                    case SdShapes.Kind.SteelI:
                        List<string> own = steel[4].Double == steel[1].Double && steel[5].Double == steel[2].Double ? [] : ["BBOTTOM", D(steel, 4), "TFBOTTOM", D(steel, 5)];
                        return [[.. start, "SHAPETYPE", Q("STEEL I/WIDE FLANGE"), "D", D(steel, 0), "B", D(steel, 1), "TF", D(steel, 2), "TW", D(steel, 3), .. own, .. place]];
                    // The byte after the sizes would be a channel's or an angle's Flipped, which no save shows.
                    case SdShapes.Kind.Channel or SdShapes.Kind.SteelTee or SdShapes.Kind.Angle or SdShapes.Kind.Tube when steel[7].Number == 0:
                        return [[.. start, "SHAPETYPE", Q(kind switch { SdShapes.Kind.Channel => "STEEL CHANNEL", SdShapes.Kind.SteelTee => "STEEL TEE", SdShapes.Kind.Angle => "STEEL ANGLE", _ => "STEEL TUBE" }),
                            "D", D(steel, 0), "B", D(steel, 1), "TF", D(steel, 2), "TW", D(steel, 3), .. place]];
                    case SdShapes.Kind.DoubleAngle: return [[.. start, "SHAPETYPE", Q("STEEL DOUBLE ANGLE"), "D", D(steel, 0), "B", D(steel, 1), "TF", D(steel, 2), "TW", D(steel, 3), "DIS", D(steel, 6), .. place]];
                    case SdShapes.Kind.Pipe: return [[.. start, "SHAPETYPE", Q("STEEL PIPE"), "D", D(steel, 0), "T", D(steel, 3), .. place]];
                    case SdShapes.Kind.Plate: return [[.. start, "SHAPETYPE", Q("PLATE"), "B", D(steel, 1), "T", D(steel, 2), .. place]];
                    case SdShapes.Kind.Bar when Size((bar[6].Items ?? []).FirstOrDefault()) is { } single: return [[.. start, "SHAPETYPE", Q("REBAR"), "BARSIZE", single, .. place]];
                    case SdShapes.Kind.BarLine when bar[3].Items is [{ } x1, { } x2] && bar[4].Items is [{ } y1, { } y2] && bar[8].Items is [{ } every, ..] && Size((bar[7].Items ?? []).FirstOrDefault()) is { } line:
                        return [[.. start, "SHAPETYPE", Q("LINE REBAR"), "BARSIZE", line, "SPACING", N(every.Double), "ENDBAR", Q(bar[5].Number == 1 ? "NO" : "YES"), "X1", N(x1.Double), "Y1", N(y1.Double), "X2", N(x2.Double), "Y2", N(y2.Double)]];
                    case SdShapes.Kind.BarCircle when Size((bar[7].Items ?? []).FirstOrDefault()) is { } ring:
                        var from = BitConverter.ToDouble([.. bar.Skip(10).Take(8).Select(b => (byte)b.Number)]);
                        return [[.. start, "SHAPETYPE", Q("CIRCULAR REBAR"), "D", D(bar, 0), .. place], ["SHAPE", n, "EDGE", "1", "EDGEBARSIZE", ring, "NBARS", W(bar[9].Number), "STARTANGLE", N(from)], .. ties];
                    case SdShapes.Kind.BarRectangle when Sides(bar[7].Items, bar[6].Items, bar[8].Items, null, 4) is { } four:
                        return [[.. start, "SHAPETYPE", Q("RECT REBAR"), "D", D(bar, 0), "B", D(bar, 1), .. place], .. four, .. ties];
                    default: return null;
                }
            }
            List<string>? type = kind switch
            {
                SdShapes.Kind.Rectangle => ["SHAPETYPE", Q("CONCRETE RECTANGULAR"), "D", D(solid, 0), "B", D(solid, 1)],
                SdShapes.Kind.Circle => ["SHAPETYPE", Q("CONCRETE CIRCLE"), "D", D(solid, 0)],
                SdShapes.Kind.Segment or SdShapes.Kind.Sector => ["SHAPETYPE", Q(kind == SdShapes.Kind.Sector ? "SECTOR" : "SEGMENT"), "R", N(pie[0].Double / 2), "SA", D(pie, 1), "ROTN", D(pie, 2)],
                // A corner rounded by a radius has no words here.
                _ => solid[3].Items is { Count: > 2 } xs && turn == 0 && (solid[5].Items ?? []).All(r => r.Double == 0) ? ["SHAPETYPE", Q("POLYGON"), "NUMCORNERPTS", W(xs.Count)] : null,
            };
            if (type is null) return null;
            List<List<string>> corners = kind == SdShapes.Kind.Polygon ? [.. solid[3].Items!.Zip(solid[4].Items!).Select((p, k) => new List<string> { "SHAPE", n, "POLYCORNER", W(k + 1), "X", N(p.First.Double), "Y", N(p.Second.Double) })] : [];
            List<string> where = kind == SdShapes.Kind.Polygon ? [] : place;
            if (o[15].Number == 1) return [[.. start, .. type, .. where], .. corners];
            if (Material(o[8]) is not { } rebar) return null;
            var tie = new List<string> { "SHAPE", n, "TIEBARSIZE", Size(o[9].Items![0].Items![11]) ?? Q("#3") };
            var head = new List<string>([.. start, "REBARMATERIAL", rebar, .. type, .. where]);
            if (kind == SdShapes.Kind.Circle)
                return Size((solid[8].Items ?? []).FirstOrDefault()) is { } round && solid[6].Items is [{ } cover, ..]
                    ? [head, ["SHAPE", n, "EDGE", "1", "EDGEBARSIZE", round, "EDGEBARCOVER", N(cover.Double), "NBARS", W(solid[10].Number), "STARTANGLE", D(solid, 11)], tie] : null;
            return Sides(solid[8].Items, solid[7].Items, solid[9].Items, solid[6].Items, kind == SdShapes.Kind.Polygon ? corners.Count : 4) is { } around ? [head, .. corners, .. around, tie] : null;

            List<List<string>>? Sides(List<Value>? edges, List<Value>? ends, List<Value>? spacings, List<Value>? covers, int count)
            {
                if (edges?.Count != count || ends?.Count != count || spacings?.Count != count || covers is not null && covers.Count != count) return null;
                var o = new List<List<string>>();
                for (var k = 0; k < count; k++)
                {
                    if (Size(edges[k]) is not { } size) return null;
                    o.Add(["SHAPE", n, "EDGE", W(k + 1), "EDGEBARSIZE", size, "EDGEBARSPACING", N(spacings[k].Double)]);
                    if (covers is not null) o[^1].AddRange(["EDGEBARCOVER", N(covers[k].Double)]);
                }
                for (var k = 0; k < count; k++)
                {
                    if (Size(ends[k]) is not { } size) return null;
                    o.Add(["SHAPE", n, "CORNER", W(k + 1), "CORNERBARSIZE", size]);
                }
                return o;
            }
        }
    }

    /// <summary>Takes a drawn section off the list of drawn sections; the later ones move up, and their frame sections with them. A plain circle SAP2000 drew a section
    /// of its own for (HA2b's pile) keeps its place there the same way.</summary>
    void DropDrawn(Value section)
    {
        // A file with no drawn section has an empty list (P01: a steel section given a fillet was refused for it, 2026-12-24).
        if (root.Field("SDSections")?.Items is not { Count: > 0 } list) return;
        if (section.Items is not { Count: > 56 } || section.Field("Shape")?.Number == 12 || DrawnPlace(section) is var place && (place < 1 || place > list.Count)) return;
        if (list[place - 1].Field("Name")?.Text != section.Field("Name")?.Text) return;
        foreach (var s in List("FrameSections").Where(s => s.Items is { Count: > 56 } && s.Field("Shape")?.Number != 12))
            if (DrawnPlace(s) is var at && at > place && at <= list.Count && list[at - 1].Field("Name")?.Text == s.Field("Name")?.Text) SetDrawnPlace(s, at - 1);
        list.RemoveAt(place - 1);
        Recount("SDSections");
    }

    // The place in the list is a whole number in the first half of the section's field 56.
    static int DrawnPlace(Value section) => section.Items![56].Bytes.Length == 8 ? BinaryPrimitives.ReadInt32LittleEndian(section.Items[56].Bytes) : 0;
    static void SetDrawnPlace(Value section, int place)
    {
        var field = section.Items![56];
        field.Bytes = (byte[])field.Bytes.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(field.Bytes, place);
    }
}
