namespace CsiProMax.ProgramFiles;

/// <summary>Cold formed C, Z and Hat sections as ETABS 23.2 made its own in NPZ9 (2026-12-31).</summary>
public sealed partial class EdbEdits
{
    /// <summary>
    /// Adds a cold formed C, Z or Hat (CC1 to CC4, CZ1 to CZ4, CH1 to CH3 of NPZ9), with a lip or, a C or a Z, without. Its area, inertias, shear areas, section moduli and shear centre are ETABS's to
    /// ten figures; the plastic moduli and the drawn area come from the outline ETABS draws, whose corners have the form's radius outside. The warping constant of a Z whose lip is not upright is up to 8%
    /// under ETABS's. A Z without a lip ETABS draws with a piece of its lip's corner still there; here it is drawn without.
    /// </summary>
    public void AddColdFormed(string name, string shape, string material, double d, double b, double t, double radius, double lip, double angle, bool mirrored, double lengthM)
    {
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        if (sections.Any(x => x.Field("Name")?.Text == name)) throw Refused($"a second frame section named {name}");
        var number = OwnShape(shape);
        var (z, hat) = (number == ColdFormedZShape, number == ColdFormedHatShape);
        static string N(double v) => E2k.E2kText.Number(v);
        var row = new Dictionary<string, string> { ["t3"] = N(d), ["t2"] = N(b), ["tw"] = N(t), ["Radius"] = N(radius), ["LipDepth"] = N(lip), ["LipAngle"] = N(angle) };
        if (SdbSave.ColdFormedFields(shape, row) is not { } f || radius < t) throw Refused($"{shape} {name}, whose sizes do not make a section");
        double V(string key) => f.GetValueOrDefault(key);

        var outline = ColdFormedOutline(z, hat, d, b, t, radius, lip, angle * Math.PI / 180);
        double wide = outline.Max(p => p.X), high = outline.Max(p => p.Y);
        if (mirrored) outline = [.. Enumerable.Reverse(outline).Select(p => (wide - p.X, p.Y))];
        var drawn = SdShapes.Work([SdShapes.Outlined("", outline)], _ => 1);
        // Turned a quarter, so that a height is a distance from the left.
        (double X, double Y)[] turned = [.. outline.Select(p => (-p.Y, p.X))];
        double plastic2 = z ? wide / 2 : PlasticAxis(x => AreaBelow(turned, x), drawn.Area, wide, turned.Length > 0 ? CentreAlong(turned, wide) : 0);

        var section = Blank(name, number, MaterialOf(material).Number, lengthM);
        SetMirrors(section, mirrored, false);
        double side = mirrored ? -1 : 1, i33 = V("I33"), i22 = V("I22");
        SetDoubles(section.Items!, (FsT3, d), (FsT2, b), (14, t), (15, t), (16, 0.2 / lengthM), (FsWidth, z ? wide : 0), (18, 0.15 / lengthM), (19, 0.02 / lengthM), (21, radius), (22, lip), (23, z ? angle : 0),
            (27, z ? 0 : side * V("22")), (29, wide / 2 - plastic2), (31, z ? 0 : side * (V("41") + (b - t) / 2)), (33, V("Area")), (34, drawn.Area), (35, V("J")), (36, i33), (37, i22), (38, V("47")),
            (39, V("As2")), (40, V("As3")), (41, V("S33Top")), (42, V("S33Bot")), (43, V(mirrored ? "S22Right" : "S22Left")), (44, V(mirrored ? "S22Left" : "S22Right")), (45, drawn.Z33),
            (46, FirstMoment(turned, wide, plastic2)), (47, V("R33")), (48, V("R22")), (49, z ? 0 : V("42")), (50, V("48")), (51, V("49")),
            (52, z ? 90 / Math.PI * Math.Atan2(-2 * V("47"), i33 - i22) : 0), (68, V("Cw")));
        DrawPieces(section, CompositeTemplate(Model)!.Field("Polygons")!.Items![0], [outline], MaterialOf(material).Number);
        sections.Add(section);
        Changed();
    }

    // The middle of an outline's area along the height, and the sum of its area times its distance from a level: the width between two corners' levels is straight, so Simpson's rule is exact.
    static double CentreAlong((double X, double Y)[] p, double top) => top - Along(p, top, 0, top) / AreaBelow(p, top);

    static double FirstMoment((double X, double Y)[] p, double top, double level) => Along(p, top, 0, level) + (top - level) * AreaBelow(p, top) - Along(p, top, level, top);

    static double Along((double X, double Y)[] p, double top, double from, double to)
    {
        double[] at = [.. p.Select(q => q.Y).Append(from).Append(to).Where(y => y >= from && y <= to).Distinct().Order()];
        // At a corner's own level the area is one value, so the ends of each piece need no care.
        return at.Zip(at.Skip(1)).Sum(s => (s.Second - s.First) / 6 * (AreaBelow(p, s.First) + 4 * AreaBelow(p, (s.First + s.Second) / 2) + AreaBelow(p, s.Second)));
    }

    /// <summary>The outline as ETABS draws it, clockwise from the web's upper outside corner: a point every sixth of a corner, the lower half the upper one's mirror image (C, Hat) or half a turn of it (Z).</summary>
    static (double X, double Y)[] ColdFormedOutline(bool z, bool hat, double d, double b, double t, double radius, double lip, double angle)
    {
        double sin = Math.Sin(angle), cos = Math.Abs(angle - Math.PI / 2) < 1e-12 ? 0 : Math.Cos(angle), inside = radius - t;
        if (!z) (sin, cos) = (1, 0);
        var web = z ? b - t + lip * cos : 0;
        // A corner's points: its middle, its radius, from one angle to another.
        static IEnumerable<(double X, double Y)> Arc(double x, double y, double r, double from, double to) =>
            Enumerable.Range(0, 7).Select(k => (from + (to - from) * k / 6) * Math.PI / 180).Select(a => (x + r * Math.Cos(a), y + r * Math.Sin(a)));
        // The upper half, its height from the flange's outside: 0 there, the web going down.
        List<(double X, double Y)> up = [.. Arc(web + radius, -radius, radius, 180, 90)];
        if (lip <= 0) up.AddRange([(web + b, 0), (web + b, -t)]);
        else if (hat)
            // The lip turns outward: its corner has the inner radius over the flange.
            up.AddRange([.. Arc(b - radius, inside, inside, -90, 0), (b - t, lip), (b, lip), .. Arc(b - radius, inside, radius, 0, -90)]);
        else
        {
            double turn = z && cos != 0 ? angle * 180 / Math.PI : 90, x = web + b - radius * Math.Tan(turn * Math.PI / 360);
            // ETABS draws a C's lip longer than its depth by the thickness, a Z's as it is.
            (double X, double Y) end = (web + b + lip * cos, -lip * sin - (z ? 0 : t));
            up.AddRange([.. Arc(x, -radius, radius, 90, 90 - turn), end, (end.X - t * sin, end.Y - t * cos), .. Arc(x, -radius, inside, 90 - turn, 90)]);
        }
        up.AddRange(Arc(web + radius, -radius, inside, 90, 180));
        if (hat) return [.. up.Select(p => (p.X, p.Y + d + lip)), .. Enumerable.Reverse(up).Select(p => (p.X, lip - p.Y))];
        var all = 2 * web + t;
        return z ? [.. up.Select(p => (p.X, p.Y + d)), .. up.Select(p => (all - p.X, -p.Y))] : [.. up.Select(p => (p.X, p.Y + d)), .. Enumerable.Reverse(up).Select(p => (p.X, -p.Y))];
    }
}
