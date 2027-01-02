using CsiProMax.E2k;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The shapes of a drawn section designer section, from its SDSECTION lines, and the section values that follow from them
/// (Ahmed 2026-12-23: no modelling item closed as "can't do"). Every shape's record was seen in a file of ETABS 23.2: E9 (concrete
/// rectangle, arc, steel I, reference point, line and circle) and SDALL (2026-12-23: 25 sections, one for each other shape, turned,
/// with bars of its own, and of the composite column and Other design types) and SDBAR (2026-12-23: every side's bars unlike). EdbEdits.SdShapes.cs writes them.
/// </summary>
public sealed partial class SdShapes
{
    public enum Kind
    {
        SteelI = 1, Channel = 2, SteelTee = 3, Angle = 4, DoubleAngle = 5, Tube = 6, Pipe = 7, Plate = 8, Rectangle = 9, Circle = 10, Arc = 11, Segment = 22, Sector = 23, Polygon = 24,
        Bar = 30, BarLine = 31, BarRectangle = 32, BarCircle = 33, BarArc = 34, RefPoint = 40, RefLine = 41, RefCircle = 42, Wall = 51,
        Tee = 61, Ell = 62, Box = 63, ConcretePipe = 64, Cross = 65, Rod = 71,
    }

    /// <summary>One shape: its sizes in the order of its line's words (Keys), its outline about the section's origin (none for bars and
    /// reference shapes) and the box it takes (which reference shapes count in, E9).</summary>
    public sealed record Shape(Kind Kind, string Material, double[] Size, double X, double Y, (double X, double Y)[] Outline, (double Left, double Right, double Bottom, double Top) Box)
    {
        public bool Solid => Outline.Length > 0;
        /// <summary>The outline its values are worked on: ETABS draws a sector's arc with corners every 11.25 degrees of the circle but
        /// works on equal parts of the arc no longer than that (S14 of SDALL).</summary>
        public (double X, double Y)[] Worked { get => worked ?? Outline; init => worked = value; }
        readonly (double X, double Y)[]? worked;
        /// <summary>Counter-clockwise, in degrees (S02 of SDALL).</summary>
        public double Turn { get; init; }
        public bool Steel => Kind is <= Kind.Plate or Kind.Rod;
        /// <summary>The bars of a bar shape, or a concrete shape's own (BarMaterial then): each side's size with its number between the
        /// corners (Counts) or its spacing (Spacings) and cover, each corner's size, the ties'.</summary>
        public string BarMaterial { get; init; } = "";
        public string[] Bars { get; init; } = [];
        public int[] Counts { get; init; } = [];
        public double[] Spacings { get; init; } = [];
        public double[] Covers { get; init; } = [];
        public string[] Corners { get; init; } = [];
        public string Tie { get; init; } = "";
        public bool EndBars { get; init; }
        /// <summary>Where a ring's first bar stands, in degrees (SAP2000's SD23 and SD27, 2026-12-24).</summary>
        public double StartAngle { get; init; }
    }

    // Each kind's words after SHAPE, MATERIAL and SHAPETYPE; those before the bar are its sizes, all over 0.
    static readonly Dictionary<string, (Kind Kind, string[] Sizes, string[] Others)> Words = new(StringComparer.OrdinalIgnoreCase)
    {
        ["CONCRETE RECTANGULAR"] = (Kind.Rectangle, ["D", "B"], []), ["CONCRETE CIRCLE"] = (Kind.Circle, ["D"], []), ["CONC TEE"] = (Kind.Tee, ["D", "B", "TF", "TW"], []),
        ["CONC L"] = (Kind.Ell, ["D", "B", "TF", "TW"], []), ["CONC BOX"] = (Kind.Box, ["D", "B", "TF", "TW"], []), ["CONC PIPE"] = (Kind.ConcretePipe, ["D", "T"], []),
        ["CONC CROSS"] = (Kind.Cross, ["D", "B", "TF", "TW"], []), ["WALL STRAIGHT"] = (Kind.Wall, ["B", "T"], []), ["SECTOR"] = (Kind.Sector, ["R", "SA"], ["ROTN"]), ["POLYGON"] = (Kind.Polygon, [], ["NUMCORNERPTS"]),
        ["STEEL I/WIDE FLANGE"] = (Kind.SteelI, ["D", "B", "TF", "TW"], []), ["STEEL CHANNEL"] = (Kind.Channel, ["D", "B", "TF", "TW"], []), ["STEEL TEE"] = (Kind.SteelTee, ["D", "B", "TF", "TW"], []),
        ["STEEL ANGLE"] = (Kind.Angle, ["D", "B", "TF", "TW"], []), ["STEEL TUBE"] = (Kind.Tube, ["D", "B", "TF", "TW"], []), ["STEEL PIPE"] = (Kind.Pipe, ["D", "T"], []), ["PLATE"] = (Kind.Plate, ["B", "T"], []),
        ["STEEL ROD"] = (Kind.Rod, ["D"], []), ["ARC"] = (Kind.Arc, ["R", "T", "SA"], ["ROTN"]),
        ["REBAR"] = (Kind.Bar, [], ["BARSIZE"]), ["LINE REBAR"] = (Kind.BarLine, ["SPACING"], ["BARSIZE", "ENDBAR", "X1", "Y1", "X2", "Y2"]), ["RECT REBAR"] = (Kind.BarRectangle, ["D", "B"], []),
        ["CIRCULAR REBAR"] = (Kind.BarCircle, ["D"], []), ["CIRCULAR ARC REBAR"] = (Kind.BarArc, ["R", "SA", "SPACING"], ["ROTN", "BARSIZE", "ENDBAR"]),
        ["REF POINT"] = (Kind.RefPoint, [], []), ["REF LINE"] = (Kind.RefLine, [], ["X1", "Y1", "X2", "Y2"]), ["REF CIRCLE"] = (Kind.RefCircle, ["D"], []),
    };

    // SAP2000's own: two angles back to back and a part of a circle cut off by a straight line (SD36 and SD15 of SDS, 2026-12-24).
    static readonly Dictionary<string, (Kind Kind, string[] Sizes, string[] Others)> SapWords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["STEEL DOUBLE ANGLE"] = (Kind.DoubleAngle, ["D", "B", "TF", "TW", "DIS"], []), ["SEGMENT"] = (Kind.Segment, ["R", "SA"], ["ROTN"]),
        ["STEEL I/WIDE FLANGE"] = (Kind.SteelI, ["D", "B", "TF", "TW"], ["BBOTTOM", "TFBOTTOM"]),
    };

    /// <summary>The shapes of a section's lines after its header, or null with why one is not written.</summary>
    /// <param name="sap2000">SAP2000's Section Designer, which has a few shapes and values of its own.</param>
    public static List<Shape>? Read(IReadOnlyList<List<string>> lines, out string why, bool sap2000 = false)
    {
        why = "";
        var shapes = new List<Shape>();
        foreach (var group in lines.GroupBy(l => Word(l, "SHAPE")))
        {
            var rows = group.ToList();
            if (group.Key != (shapes.Count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)) { why = $"shape {group.Key}, out of order"; return null; }
            var first = rows[0];
            var type = Word(first, "SHAPETYPE");
            if (!(sap2000 && SapWords.TryGetValue(type, out var word)) && !Words.TryGetValue(type, out word)) { why = $"shape {group.Key}, a {type}"; return null; }
            var kind = word.Kind;
            if (KeysOf(first).Except([.. word.Sizes, .. word.Others, "SHAPE", "MATERIAL", "SHAPETYPE", "XC", "YC", "ROT", "REBARMATERIAL"]).FirstOrDefault() is { } other) { why = $"shape {group.Key}, a {type} with {other}"; return null; }
            double N(string key) => Number(first, key) ?? 0;
            var (x, y, material, turn, size) = (N("XC"), N("YC"), Word(first, "MATERIAL"), N("ROT"), word.Sizes.Select(N).ToArray());
            Shape? shape = null;
            // An I with a bottom flange of its own.
            if (sap2000 && kind == Kind.SteelI && N("BBOTTOM") > 0 && N("TFBOTTOM") > 0) size = [.. size, N("BBOTTOM"), N("TFBOTTOM")];
            if (size.All(v => v > 0) && Outline(kind, size, N("ROTN")) is { } about)
            {
                shape = Drawn(kind, material, (kind is Kind.Sector or Kind.Arc or Kind.Segment) ? [.. size, N("ROTN")] : size, x, y, about, turn);
                if (kind == Kind.Sector)
                {
                    // SAP2000 takes the nearest whole number of parts (80 degrees: 7, SD14).
                    var parts = sap2000 ? Math.Max(1, Math.Round(size[1] / 11.25)) : Math.Ceiling(size[1] / 11.25 - 1e-9);
                    var arc = Enumerable.Range(0, (int)parts + 1).Select(k => (N("ROTN") + size[1] * (0.5 - k / parts)) * Math.PI / 180);
                    shape = shape with { Worked = Drawn(kind, material, size, x, y, [.. arc.Select(a => (size[0] * Math.Cos(a), size[0] * Math.Sin(a))), (0, 0)], turn).Outline };
                }
                if (Word(first, "REBARMATERIAL") is { Length: > 0 } bars)
                {
                    // Bars of its own (SDALL, SDBAR). ETABS drops the sides' and corners' bars of a tee, an L, a box, a cross and a
                    // sector as it reads its own .e2k, and keeps the material and the ties: these are written, bars are not.
                    if (kind is Kind.Tee or Kind.Ell or Kind.Box or Kind.Cross or Kind.Sector)
                    {
                        if (rows.Skip(1).Any(r => KeysOf(r).Any(k => k is "EDGEBARSIZE" or "CORNERBARSIZE"))) { why = $"shape {group.Key}, a {type} with bars along its sides (ETABS drops them on such a shape as it reads them; draw them as bars, REBAR or LINE REBAR, which it keeps)"; return null; }
                        if (rows.Count != 2 || Word(rows[1], "TIEBARSIZE") is not { Length: > 0 } ties) { why = $"shape {group.Key}, a {type} with no tie size"; return null; }
                        shape = shape with { BarMaterial = bars, Tie = ties };
                    }
                    else if (OwnBars(rows, sap2000, kind switch { Kind.Rectangle or Kind.Wall => 4, Kind.ConcretePipe => 2, _ => 1 }, kind is not (Kind.Circle or Kind.ConcretePipe), true, kind == Kind.Wall) is not { } own) { why = $"shape {group.Key}, a {type} with bars of these sizes"; return null; }
                    else if (kind == Kind.ConcretePipe && own.Counts[0] != own.Counts[1]) { why = $"shape {group.Key}, a {type} with {own.Counts[0]} bars outside and {own.Counts[1]} inside (ETABS keeps one number for both)"; return null; }
                    else shape = shape with { BarMaterial = bars, Bars = own.Bars, Counts = own.Counts, Spacings = own.Spacings, Covers = own.Covers, Corners = kind == Kind.Wall ? [] : own.Corners, Tie = own.Tie, StartAngle = own.Start };
                }
                // A wall's or a flange's empty edge lines say nothing (cpm-forms-scratch-sd2.e2k's wall).
                else if (rows.Skip(1).Any(r => KeysOf(r).Any(k => k is "EDGEBARSIZE" or "CORNERBARSIZE" or "TIEBARSIZE"))) { why = $"shape {group.Key}, a {type} with bars of its own"; return null; }
            }
            else if (size.All(v => v > 0))
                switch (kind)
                {
                    case Kind.Polygon when N("NUMCORNERPTS") is >= 3 and var count && rows.Count >= count + 1 && (rows.Count == count + 1 || Word(first, "REBARMATERIAL").Length > 0) && turn == 0:
                        var points = rows.Skip(1).Take((int)count).Select(r => (X: Number(r, "X"), Y: Number(r, "Y"), At: Number(r, "POLYCORNER"))).ToList();
                        if (points.Select((p, i) => p.X is null || p.Y is null || p.At != i + 1).Any(bad => bad)) break;
                        var outline = points.Select(p => (p.X!.Value, p.Y!.Value)).ToArray();
                        if (Crosses(outline)) { why = $"shape {group.Key}, a polygon whose sides cross"; return null; }
                        var (area, cx, cy) = Middle(outline);
                        if (area != 0) shape = Drawn(kind, material, [], 0, 0, outline) with { X = cx, Y = cy };
                        if (Word(first, "REBARMATERIAL") is { Length: > 0 } steel)
                        {
                            if (OwnBars([first, .. rows.Skip(1 + (int)count)], sap2000, (int)count, true, true, none: !sap2000) is not { } kept) { why = $"shape {group.Key}, a {type} with bars of these sizes"; return null; }
                            if (shape is not null) shape = shape with { BarMaterial = steel, Bars = kept.Bars, Counts = kept.Counts, Spacings = kept.Spacings, Covers = kept.Covers, Corners = kept.Corners, Tie = kept.Tie };
                        }
                        break;
                    case Kind.Bar when rows.Count == 1 && Word(first, "BARSIZE") is { Length: > 0 } bar:
                        shape = new Shape(kind, material, [], x, y, [], (x, x, y, y)) { Bars = [bar], Counts = [1] };
                        break;
                    case Kind.BarLine or Kind.BarArc when rows.Count == 1 && Word(first, "BARSIZE") is { Length: > 0 } bar && Word(first, "ENDBAR") is "YES" or "NO" or "Yes" or "No" && turn == 0:
                        var ends = Word(first, "ENDBAR").Equals("YES", StringComparison.OrdinalIgnoreCase);
                        var line = kind == Kind.BarLine;
                        var (x1, y1, x2, y2) = (N("X1"), N("Y1"), N("X2"), N("Y2"));
                        // Bars between the ends, no further apart than the spacing: 600 at 150 is 3, 628 at 150 is 4 (S25).
                        var length = line ? Math.Sqrt((x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1)) : N("R") * N("SA") * Math.PI / 180;
                        if (length <= 0) break;
                        var box = line ? Around([(x1, y1), (x2, y2)]) : Around(Facets(N("R"), N("ROTN") - N("SA") / 2, N("ROTN") + N("SA") / 2).Select(p => (p.X + x, p.Y + y)));
                        shape = new Shape(kind, material, line ? [x1, y1, x2, y2] : [N("R"), N("SA"), N("ROTN")], line ? (x1 + x2) / 2 : x, line ? (y1 + y2) / 2 : y, [], box)
                            { Bars = [bar], Spacings = [N("SPACING")], Counts = [Between(length, N("SPACING")) + (ends ? 2 : 0)], EndBars = ends };
                        break;
                    case Kind.BarRectangle or Kind.BarCircle when OwnBars(rows, sap2000, kind == Kind.BarRectangle ? 4 : 1, kind == Kind.BarRectangle, false) is { } own:
                        var frame = kind == Kind.BarRectangle ? Box(size[1], size[0]) : [.. Facets(size[0] / 2, 0, 360)];
                        shape = Drawn(kind, material, size, x, y, frame, turn) with { Outline = [], Bars = own.Bars, Counts = own.Counts, Spacings = own.Spacings, Corners = own.Corners, Tie = own.Tie, StartAngle = own.Start };
                        break;
                    case Kind.RefPoint when rows.Count == 1: shape = new Shape(kind, "", [], x, y, [], (x, x, y, y)); break;
                    case Kind.RefLine when rows.Count == 1:
                        var (a1, b1, a2, b2) = (N("X1"), N("Y1"), N("X2"), N("Y2"));
                        shape = new Shape(kind, "", [a1, b1, a2, b2], (a1 + a2) / 2, (b1 + b2) / 2, [], Around([(a1, b1), (a2, b2)]));
                        break;
                    case Kind.RefCircle when rows.Count == 1:
                        shape = new Shape(kind, "", size, x, y, [], (x - size[0] / 2, x + size[0] / 2, y - size[0] / 2, y + size[0] / 2));
                        break;
                }
            if (shape is null) { why = $"shape {group.Key}, a {type} of these sizes"; return null; }
            shapes.Add(shape);
        }
        if (!shapes.Any(s => s.Solid)) { why = "no shape with an area"; return null; }
        return shapes;
    }

    /// <summary>Whether ETABS's own saves (E9, SDALL, SDBAR, SDN, and NP04 it opened and kept) show such a section: its record, and its values as
    /// ours (docs/NOT-PROVEN.md). Not: a turned steel shape (ETABS's torsion constant of an I turned 10 degrees is 0.3% over ours, of one turned 5 0.03%, of the others seen within 0.013%: EdbEdits.TurnedTorsion) or an L of a size not seen (EllsSeen).</summary>
    public static bool Seen(IReadOnlyList<Shape> shapes) => shapes.All(s => (s.Turn == 0 || !s.Steel) && (s.Kind != Kind.Ell || EllsSeen.Any(l => l.Zip(s.Size).All(p => p.First == p.Second)) || EllsMade.Value.ContainsKey(EllKey(s.Size))));

    // The Ls ETABS leaves the left column of its torsion mesh out of: D, B, TF, TW.
    static readonly double[][] EllsCut = [[600, 500, 150, 200], [1000, 600, 300, 200], [700, 500, 150, 250]];

    // The Ls ETABS was seen to make (S09, L01 to L06, SDN), in mm: it left part of its torsion mesh out of the first, by no rule found (Own).
    static readonly double[][] EllsSeen = [[600, 500, 150, 200], [600, 600, 200, 200], [600, 500, 200, 200], [800, 500, 150, 200], [500, 600, 150, 200], [600, 500, 150, 100], [1000, 1000, 250, 250],
        [700, 500, 150, 250], [800, 400, 120, 160], [500, 500, 100, 100], [1000, 600, 300, 200], [600, 900, 200, 300], [900, 900, 250, 150], [650, 450, 80, 120], [400, 1200, 150, 150]];

    // 220 Ls drawn in ETABS 23.2's Section Designer on 2027-01-02 (gap 4; results/FINE3-ETABS.zip), D B TF TW in mm with the one that varies as a star, and ! where ETABS left the left column of its torsion
    // mesh out. Which ones it does that to follows the last digits of its own sums, by no rule found; all of them but one are ETABS's value to 1e-7 this way.
    const string EllsMadeText = """
        * 500 150 200: 300 310 320 330 350 360 370 380 390 400 410 420 430 440 450! 460 470! 480! 490! 500! 510! 520! 530 540! 550 560 570! 580! 590 600! 610! 620! 630! 640! 650 660 670 680 690 700 710 720 730 740 750! 760 770! 780! 790 800 810! 820 830 840! 850! 860 870 880 890! 900!;
        600 * 150 200: 250 260 270 280 290! 300! 310! 320! 330! 340! 350! 360! 370! 380! 390! 400! 410 420! 430 440! 450 460! 470 480! 490! 510 520 530! 540 550 560! 570 580! 590! 600! 610 620 630 640 650 660 670 680 690 700 710 720 730 740 750 760 770 780 790 800;
        600 500 150 *: 80 90 100 110 120 130! 140 150! 160! 170! 180 190! 210! 220! 230! 240! 250! 260! 270! 280! 290! 300 310! 320! 330! 340! 350!;
        600 500 * 200: 60! 70 80! 90! 100! 110! 120! 130! 140! 160! 170 180 190 200 210 220 230 240! 250 260 270 280 290 300;
        * 1000 300 400: 1200!;
        * 250 75 100: 300;
        * 500 120 120: 500;
        * 2000 600 800: 2400!;
        * 590 290 300: 720!;
        * 390 70 80: 580;
        * 580 230 200: 470;
        * 530 190 180: 750;
        * 740 170 220: 740!;
        * 470 250 170: 750!;
        * 260 80 100: 400;
        * 590 130 250: 620!;
        * 880 80 320: 200;
        * 360 80 170: 190;
        * 680 250 230: 590;
        * 430 130 80: 640;
        * 570 230 220: 850;
        * 810 130 220: 820;
        * 710 90 160: 380;
        * 420 180 260: 750!;
        * 330 230 100: 740;
        * 510 260 210: 470;
        * 550 190 200: 460;
        * 670 280 190: 620;
        * 720 260 180: 730;
        * 580 90 190: 770;
        * 280 70 100: 530;
        * 390 80 290: 500;
        * 300 110 80: 590;
        * 680 150 250: 250!;
        * 810 160 230: 300;
        * 350 170 80: 600;
        * 780 190 270: 590;
        * 890 270 320: 810;
        * 590 70 280: 290;
        * 390 290 140: 770;
        * 250 110 80: 500;
        * 750 90 160: 270;
        * 890 280 300: 580;
        * 490 60 90: 510;
        * 410 110 210: 500!;
        * 380 230 240: 410;
        * 570 220 210: 630;
        * 510 190 130: 560;
        * 770 230 290: 900!;
        * 720 150 340: 290;
        * 760 180 180: 870;
        * 690 240 230: 860!;
        * 290 190 210: 870!;
        * 440 150 210: 680;
        * 490 140 100: 650;
        * 470 200 240: 770!;
        * 440 230 200: 450!;
        * 220 250 90: 730
        """;

    static (long, long, long, long) EllKey(IReadOnlyList<double> z) => ((long)Math.Round(z[0] * 1000), (long)Math.Round(z[1] * 1000), (long)Math.Round(z[2] * 1000), (long)Math.Round(z[3] * 1000));

    static readonly Lazy<Dictionary<(long, long, long, long), bool>> EllsMade = new(() => EllsMadeText.Split(';', StringSplitOptions.TrimEntries).Select(row => row.Split(':')).SelectMany(row => row[1].Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select(v => (Key: EllKey([.. row[0].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(t => double.Parse(t == "*" ? v.TrimEnd('!') : t, System.Globalization.CultureInfo.InvariantCulture))]), Cut: v.Contains('!')))).ToDictionary(e => e.Key, e => e.Cut));

    static bool Clockwise((double X, double Y)[] p) => p.Select((a, i) => (A: a, B: p[(i + 1) % p.Length])).Sum(e => e.A.X * e.B.Y - e.B.X * e.A.Y) < 0;

    /// <summary>
    /// The bars on each side of a shape of its own bars by spacing, between its corners' (SDBAR: a rectangle's 2, 4, 2 and 3, a wall's 12, 1, 10
    /// and 1, a polygon's 1, 2, 3, 3 and 2 bars). A side runs between the middles of its two corners' bars, which stand
    /// inside both sides' covers and the tie, and holds a bar at every whole spacing, one at least. The sides of a polygon drawn clockwise are numbered
    /// from its last corner back, those of one drawn the other way as they are drawn (N03 and N05 of SDN, 2026-12-31: 4, 2, 3, 2 and 0, 3, 5, 0, 0).
    /// </summary>
    public static int[] OwnCounts(Shape shape, Func<string, double> diameter)
    {
        var p = shape.Outline.ToList();
        var n = p.Count;
        // Counter-clockwise, as ETABS takes a polygon drawn clockwise.
        if (Clockwise(shape.Outline)) p.Reverse();
        // A wall's first side is a long one.
        if (shape.Kind == Kind.Wall) p = [.. p.Skip(1), p[0]];
        double tie = diameter(shape.Tie);
        return [.. Enumerable.Range(0, n).Select(k =>
        {
            if (shape.Bars[k].Length == 0) return 0;
            // A side's line through the middle of the bar at a corner; a rectangle's corners are numbered one before its sides.
            (double X, double Y, double Dx, double Dy) Line(int side, int corner)
            {
                side = (side + n) % n;
                corner = (corner + (shape.Kind == Kind.Rectangle ? 1 : 0)) % n;
                var half = shape.Corners.Length == n && shape.Corners[corner].Length > 0 ? diameter(shape.Corners[corner]) / 2 : 0;
                var (a, b) = (p[side], p[(side + 1) % n]);
                double dx = b.X - a.X, dy = b.Y - a.Y, length = Math.Sqrt(dx * dx + dy * dy), at = shape.Covers[side] + tie + half;
                return (a.X - dy / length * at, a.Y + dx / length * at, dx / length, dy / length);
            }
            var (sx, sy, dx, dy) = Line(k, 0);
            double At(int side, int corner)
            {
                var (own, o) = (Line(k, corner), Line(side, corner));
                var along = ((o.X - own.X) * o.Dy - (o.Y - own.Y) * o.Dx) / (own.Dx * o.Dy - own.Dy * o.Dx);
                return (own.X + own.Dx * along - sx) * dx + (own.Y + own.Dy * along - sy) * dy;
            }
            return Math.Max(1, (int)Math.Floor((At(k + 1, k + 1) - At(k - 1, k)) / shape.Spacings[k] + 1e-9));
        })];
    }

    /// <summary>The bars between two ends of a length, no further apart than the spacing (S25 and S04 of SDALL).</summary>
    public static int Between(double length, double spacing) => Math.Max(0, (int)Math.Ceiling(length / spacing - 1e-9) - 1);

    // The bars of a shape with corners (each side's and corner's, a tie) or a round one (a ring, two on a pipe, and a tie), by number or by
    // spacing. Null when a size is missing, or a ring's bars start at an angle, which no save showed.
    static (string[] Bars, int[] Counts, double[] Spacings, double[] Covers, string[] Corners, string Tie, double Start)? OwnBars(List<List<string>> rows, bool angles, int sides, bool cornered, bool covers, bool cornersOptional = false, bool none = false)
    {
        if (cornersOptional && rows.Count == 2 + sides) cornered = false;
        else if (rows.Count != 2 + sides * (cornered ? 2 : 1)) return null;
        var angled = cornered || cornersOptional;
        List<string>? Part(string part, int at) => rows.Skip(1).FirstOrDefault(r => Number(r, part) == at);
        var edges = Enumerable.Range(1, sides).Select(i => Part("EDGE", i)).ToList();
        var corners = Enumerable.Range(1, cornered ? sides : 0).Select(i => Part("CORNER", i) is { } r ? Word(r, "CORNERBARSIZE") is { Length: > 0 } size ? size : none && Number(r, "CORNERBARAREA") == 0 ? "" : null : null).ToArray();
        var tie = Word(rows[^1], "TIEBARSIZE");
        // A side of a polygon with no bars has the number 0 and no size, a corner with none the area 0 (SDP of F15, 2026-12-31).
        bool Bare(List<string> e) => none && Word(e, "EDGEBARSIZE").Length == 0 && Number(e, "EDGEBARNUMBER") == 0;
        if (edges.Any(e => e is null || Word(e, "EDGEBARSIZE").Length == 0 && !Bare(e)) || edges.All(e => Bare(e!)) || corners.Any(c => c is null) || tie.Length == 0 && Word(rows[^1], "TIEBARAREA").Length == 0) return null;
        var counts = edges.Select(e => Number(e!, angled ? "EDGEBARNUMBER" : "NBARS")).ToList();
        var spacings = edges.Select(e => Bare(e!) ? 0 : Number(e!, "EDGEBARSPACING")).ToList();
        var cover = edges.Select(e => Number(e!, "EDGEBARCOVER")).ToList();
        var byNumber = counts.All(c => c is >= 0);
        if (!byNumber && !(angled && spacings.Select((s, k) => s is > 0 || Bare(edges[k]!)).All(s => s)) || covers && cover.Any(c => c is null) || !angles && edges.Any(e => Number(e!, "STARTANGLE") is not (null or 0))) return null;
        return ([.. edges.Select(e => Word(e!, "EDGEBARSIZE"))], byNumber ? [.. counts.Select(c => (int)c!.Value)] : [], byNumber ? [] : [.. spacings.Select(s => s!.Value)], covers ? [.. cover.Select(c => c!.Value)] : [], [.. corners.Select(c => c!)], tie, Number(edges[0]!, "STARTANGLE") ?? 0);
    }

    // A shape's outline about its own place, clockwise from the top left, as ETABS drew it (SDALL); null for one with none or of sizes that do not fit.
    static (double X, double Y)[]? Outline(Kind kind, double[] z, double turned)
    {
        double d = z.Length > 0 ? z[0] / 2 : 0, b = z.Length > 1 ? z[1] / 2 : 0;
        var (tf, tw) = z.Length > 3 ? (z[2], z[3]) : (0, 0);
        switch (kind)
        {
            case Kind.Rectangle: return Box(z[1], z[0]);
            case Kind.Wall: return Box(z[1], z[0]);
            case Kind.Plate: return Box(z[0], z[1]);
            case Kind.Circle or Kind.Rod: return [.. Facets(d, 0, 360).SkipLast(1)];
            case Kind.Tee or Kind.SteelTee when 2 * d > tf && 2 * b > tw: return [(-b, d), (b, d), (b, d - tf), (tw / 2, d - tf), (tw / 2, -d), (-tw / 2, -d), (-tw / 2, d - tf), (-b, d - tf)];
            // The L's flange is at the top and its web at the left; the channel's web at the left.
            case Kind.Ell when 2 * d > tf && 2 * b > tw: return [(-b, -d), (tw - b, -d), (tw - b, d - tf), (b, d - tf), (b, d), (-b, d)];
            case Kind.Channel when 2 * d > 2 * tf && 2 * b > tw: return [(-b, d), (b, d), (b, d - tf), (tw - b, d - tf), (tw - b, tf - d), (b, tf - d), (b, -d), (-b, -d)];
            case Kind.Cross when 2 * d > tf && 2 * b > tw:
                return [(-tw / 2, d), (tw / 2, d), (tw / 2, tf / 2), (b, tf / 2), (b, -tf / 2), (tw / 2, -tf / 2), (tw / 2, -d), (-tw / 2, -d), (-tw / 2, -tf / 2), (-b, -tf / 2), (-b, tf / 2), (-tw / 2, tf / 2)];
            // The bottom flange of its own (SD31 of SDS).
            case Kind.SteelI when z.Length > 5 && 2 * d > tf + z[5] && 2 * b > tw && z[4] > tw:
                double low = z[4] / 2, rise = z[5];
                return [(-b, d), (b, d), (b, d - tf), (tw / 2, d - tf), (tw / 2, rise - d), (low, rise - d), (low, -d), (-low, -d), (-low, rise - d), (-tw / 2, rise - d), (-tw / 2, d - tf), (-b, d - tf)];
            // Two angles back to back, B over both and the gap between them (SD36): their flanges at the top, joined by a seam.
            case Kind.DoubleAngle when 2 * d > tf && b > tw + z[4] / 2:
                var gap = z[4] / 2;
                return [(-b, d), (-gap, d), (gap, d), (b, d), (b, d - tf), (gap + tw, d - tf), (gap + tw, -d), (gap, -d), (gap, d), (-gap, d), (-gap, -d), (-gap - tw, -d), (-gap - tw, d - tf), (-b, d - tf)];
            // Cut off by the line between the arc's ends; equal parts, the nearest whole number of 11.25 degrees (SD15).
            case Kind.Segment when z[1] < 360:
                var pieces = Math.Max(1, (int)Math.Round(z[1] / 11.25));
                return [.. Enumerable.Range(0, pieces + 1).Select(k => (turned + z[1] * (0.5 - (double)k / pieces)) * Math.PI / 180).Select(a => (z[0] * Math.Cos(a), z[0] * Math.Sin(a)))];
            case Kind.SteelI when 2 * d > 2 * tf && 2 * b > tw:
                return [(-b, d), (b, d), (b, d - tf), (tw / 2, d - tf), (tw / 2, tf - d), (b, tf - d), (b, -d), (-b, -d), (-b, tf - d), (-tw / 2, tf - d), (-tw / 2, d - tf), (-b, d - tf)];
            case Kind.Angle when 2 * d > tf && 2 * b > tw: return [.. EdbEdits.AngleOutline(z[0], z[1], tf, tw).Select(p => (p.X - b, p.Y - d))];
            // One outline: round the outside, in along a seam, and round the inside the other way.
            case Kind.Box or Kind.Tube when d > tf && b > tw:
                return [(-tf / 2, d), (b, d), (b, -d), (-b, -d), (-b, d), (-tf / 2, d), (tf / 2, d - tf), (tw - b, d - tf), (tw - b, tf - d), (b - tw, tf - d), (b - tw, d - tf), (tf / 2, d - tf)];
            // The seam is half a degree either side of the right hand end (S11, S21).
            case Kind.Pipe or Kind.ConcretePipe when d > z[1]:
                (double X, double Y) At(double r, double a) => (r * Math.Cos(a * Math.PI / 180), r * Math.Sin(a * Math.PI / 180));
                return [At(d, 0.5), .. Facets(d, 0, 360).Skip(1).SkipLast(1), At(d, 0.5), At(d - z[1], -0.5), .. Facets(d - z[1], 0, 360).Skip(1).SkipLast(1).Reverse(), At(d - z[1], -0.5)];
            // R is the inside; SA about ROTN; corners on a full circle's own (E9: every 11.25 degrees) and at the two ends.
            case Kind.Arc when z[2] < 360: return [.. Facets(z[0] + z[1], turned - z[2] / 2, turned + z[2] / 2).Reverse(), .. Facets(z[0], turned - z[2] / 2, turned + z[2] / 2)];
            case Kind.Sector when z[1] < 360: return [.. Facets(z[0], turned - z[1] / 2, turned + z[1] / 2).Reverse(), (0, 0)];
            default: return null;
        }
    }

    static (double Left, double Right, double Bottom, double Top) Around(IEnumerable<(double X, double Y)> points)
    {
        var p = points.ToList();
        return (p.Min(q => q.X), p.Max(q => q.X), p.Min(q => q.Y), p.Max(q => q.Y));
    }

    static Shape Drawn(Kind kind, string material, double[] size, double x, double y, (double X, double Y)[] about, double turn = 0)
    {
        double c = turn == 0 ? 1 : Math.Cos(turn * Math.PI / 180), s = turn == 0 ? 0 : Math.Sin(turn * Math.PI / 180);
        var o = about.Select(p => (X: p.X * c - p.Y * s + x, Y: p.X * s + p.Y * c + y)).ToArray();
        return new(kind, material, size, x, y, o, Around(o)) { Turn = turn };
    }

    /// <summary>A shape known by its outline alone.</summary>
    public static Shape Outlined(string material, (double X, double Y)[] outline) => new(Kind.Polygon, material, [], 0, 0, outline, Around(outline));

    /// <summary>A shape of these sizes about its own middle; null for sizes that make none.</summary>
    internal static Shape? Plain(Kind kind, params double[] size) => size.All(v => v > 0) && Outline(kind, size, 0) is { } o ? Drawn(kind, "", size, 0, 0, o) : null;

    /// <summary>A steel channel or tube about its own middle, for a frame section of that shape; null for sizes that make none.</summary>
    internal static Shape? SteelProfile(bool tube, double d, double b, double tf, double tw) =>
        d > 0 && b > 0 && tf > 0 && tw > 0 && 2 * tf < d && (tube ? 2 : 1) * tw < b && Outline(tube ? Kind.Tube : Kind.Channel, [d, b, tf, tw], 0) is { } o ? Drawn(tube ? Kind.Tube : Kind.Channel, "", [d, b, tf, tw], 0, 0, o) : null;

    // Top left first, clockwise (E9's rectangle).
    static (double X, double Y)[] Box(double b, double d) => [(-b / 2, d / 2), (b / 2, d / 2), (b / 2, -d / 2), (-b / 2, -d / 2)];

    static IEnumerable<(double X, double Y)> Facets(double radius, double from, double to)
    {
        const double step = 11.25;
        (double, double) At(double a) => (radius * Math.Cos(a * Math.PI / 180), radius * Math.Sin(a * Math.PI / 180));
        yield return At(from);
        for (var k = Math.Floor(from / step) + 1; k * step < to - 1e-9; k++) if (k * step > from + 1e-9) yield return At(k * step);
        yield return At(to);
    }

    static string Word(List<string> line, string key) => E2kText.Value(line, key) is { } v ? E2kText.Unquote(v) : "";
    static double? Number(List<string> line, string key) => E2kText.TryNumber(E2kText.Value(line, key), out var v) ? v : null;
    static IEnumerable<string> KeysOf(List<string> line) => line.Where((_, i) => i % 2 == 0);

    internal static (double Area, double X, double Y) Middle((double X, double Y)[] p)
    {
        double a = 0, x = 0, y = 0;
        for (var i = 0; i < p.Length; i++)
        {
            var (s, t) = (p[i], p[(i + 1) % p.Length]);
            var c = s.X * t.Y - t.X * s.Y;
            a += c / 2; x += (s.X + t.X) * c / 6; y += (s.Y + t.Y) * c / 6;
        }
        return a == 0 ? (0, 0, 0) : (Math.Abs(a), x / a, y / a);
    }

    static bool Crosses((double X, double Y)[] p)
    {
        for (var i = 0; i < p.Length; i++)
            for (var k = i + 2; k < p.Length; k++)
                if ((k + 1) % p.Length != i && Cut(p[i], p[i + 1], p[k], p[(k + 1) % p.Length]) is not null) return true;
        return false;
    }

    // Where two sides cross between their ends, or null.
    static (double X, double Y)? Cut((double X, double Y) a, (double X, double Y) b, (double X, double Y) c, (double X, double Y) d)
    {
        double ux = b.X - a.X, uy = b.Y - a.Y, vx = d.X - c.X, vy = d.Y - c.Y, cross = ux * vy - uy * vx;
        if (Math.Abs(cross) < 1e-12 * (Math.Abs(ux) + Math.Abs(uy)) * (Math.Abs(vx) + Math.Abs(vy))) return null;
        double s = ((c.X - a.X) * vy - (c.Y - a.Y) * vx) / cross, t = ((c.X - a.X) * uy - (c.Y - a.Y) * ux) / cross;
        return s is > 1e-9 and < 1 - 1e-9 && t is > 1e-9 and < 1 - 1e-9 ? (a.X + s * ux, a.Y + s * uy) : null;
    }

    /// <summary>What the frame record holds of the section, about its own middle; 3 is across (x), 2 is up (y); I23 has ETABS's sign (E9).</summary>
    public sealed record Values(double Area, double X, double Y, double I33, double I22, double I23, double As2, double As3, double Z33, double Z22);

    /// <summary>
    /// The section values of the shapes, each counted by <paramref name="ratio"/> times its area (E9: the shape's E over the
    /// section material's; every value agrees to 1e-6 there). Where two shapes lie on each other the later one
    /// counts, and a steel one before a concrete one (S24 of SDALL: an I in a rectangle). Bars are not counted (E2, S25). A steel pipe
    /// and a rod have a true circle's area and inertia, a concrete one its outline's (S06, S11, S21, S23).
    /// The shear areas are ETABS's own (ShearArea).
    /// </summary>
    /// <param name="strength">What each counts by in the plastic moduli: its yield stress or f'c over the section material's (E9: 344.74 / 27.58).</param>
    public static Values Work(IReadOnlyList<Shape> shapes, Func<Shape, double> ratio, Func<Shape, double>? strength = null)
    {
        if (strength is not null)
        {
            var strong = Work(shapes, strength);
            return Work(shapes, ratio) with { Z33 = strong.Z33, Z22 = strong.Z22 };
        }
        var solids = shapes.Where(s => s.Solid).SelectMany(s => Pieces(s).Select(p => (Outline: p, Ratio: ratio(s), s.Steel))).ToList();
        solids = [.. solids.Where(s => !s.Steel), .. solids.Where(s => s.Steel)];
        List<((double X, double Y)[] Outline, double Ratio)> upright = [.. solids.Select(s => (s.Outline, s.Ratio))], turned = [.. solids.Select(s => (s.Outline.Select(p => (p.Y, p.X)).ToArray(), s.Ratio))];
        var up = Strips(upright);
        var across = Strips(turned);
        double area = 0, ax = 0, ay = 0, axx = 0, ayy = 0, axy = up.Sum(s => s.Axy);
        foreach (var s in up) { area += s.A; ax += s.Ax; ay += s.Ay; axx += s.Axx; ayy += s.Ayy; }
        foreach (var round in shapes.Where(s => s.Kind is Kind.Pipe or Kind.Rod))
        {
            // What the true circle has over its outline.
            double outside = round.Size[0] / 2, inside = round.Kind == Kind.Pipe ? outside - round.Size[1] : 0, k = ratio(round);
            var own = Strips([(round.Outline, 1.0)]);
            double a = Math.PI * (outside * outside - inside * inside), i = Math.PI / 4 * (Math.Pow(outside, 4) - Math.Pow(inside, 4));
            area += k * (a - own.Sum(s => s.A)); ax += k * (a * round.X - own.Sum(s => s.Ax)); ay += k * (a * round.Y - own.Sum(s => s.Ay));
            axx += k * (i + a * round.X * round.X - own.Sum(s => s.Axx)); ayy += k * (i + a * round.Y * round.Y - own.Sum(s => s.Ayy));
            axy += k * (a * round.X * round.Y - own.Sum(s => s.Axy));
        }
        double x = ax / area, y = ay / area, i33 = ayy - area * y * y, i22 = axx - area * x * x, i23 = axy - area * x * y;
        return new(area, x, y, i33, i22, Math.Abs(i23) < 1e-9 * (i33 + i22) ? 0 : -i23, ShearArea(upright, false), ShearArea(turned, true),
            Plastic(up, up.Sum(s => s.A)), Plastic(across, across.Sum(s => s.A)));
    }

    // The area several shapes cover, where two lie on each other once (the steel I in the concrete of W-MIX, SAP2000's SDRUN, 2027-01-01), and its middle.
    internal static (double Area, double X, double Y) Covered(IReadOnlyList<((double X, double Y)[] Outline, double Ratio)> shapes)
    {
        var strips = Strips([.. shapes.Select(s => (s.Outline, 1.0))]);
        var area = strips.Sum(s => s.A);
        return area > 0 ? (area, strips.Sum(s => s.Ax) / area, strips.Sum(s => s.Ay) / area) : default;
    }

    // A double angle is two shapes to both programs, though its outline is one with a seam (DBLA0 to DBLA90 of SDRUN, 2027-01-01).
    static IEnumerable<(double X, double Y)[]> Pieces(Shape s) => s.Kind == Kind.DoubleAngle && s.Outline is { Length: 14 } o ? [[o[0], o[1], .. o[9..]], o[2..8]] : [s.Worked];

    // A strip between two heights: its area and moments about the origin.
    readonly record struct Strip(double Low, double High, double A, double Ax, double Ay, double Axx, double Ayy, double Axy);

    // Every corner's height, and where the sides of two shapes cross.
    static List<double> Heights(List<((double X, double Y)[] Outline, double Ratio)> shapes)
    {
        var sides = shapes.SelectMany((s, i) => s.Outline.Select((p, k) => (Shape: i, A: p, B: s.Outline[(k + 1) % s.Outline.Length]))).ToList();
        var heights = new List<double>(sides.Select(s => s.A.Y));
        for (var i = 0; i < sides.Count; i++)
            for (var k = i + 1; k < sides.Count; k++)
                if (sides[i].Shape != sides[k].Shape && Cut(sides[i].A, sides[i].B, sides[k].A, sides[k].B) is { } cut) heights.Add(cut.Y);
        heights.Sort();
        return heights;
    }

    static List<Strip> Strips(List<((double X, double Y)[] Outline, double Ratio)> shapes)
    {
        var heights = Heights(shapes);
        var size = heights[^1] - heights[0];
        var strips = new List<Strip>();
        for (var h = 0; h < heights.Count - 1; h++)
        {
            if (heights[h + 1] - heights[h] < 1e-10 * size) continue;
            var parts = Math.Max(1, (int)Math.Ceiling((heights[h + 1] - heights[h]) / size * 400));
            for (var part = 0; part < parts; part++)
            {
                double low = heights[h] + (heights[h + 1] - heights[h]) * part / parts, high = heights[h] + (heights[h + 1] - heights[h]) * (part + 1) / parts;
                double a = 0, ax = 0, ay = 0, axx = 0, ayy = 0, axy = 0;
                // Widths change evenly in a strip, so three Gauss points give every moment exactly.
                foreach (var (at, weight) in new[] { (-Math.Sqrt(0.6), 5.0 / 18), (0.0, 8.0 / 18), (Math.Sqrt(0.6), 5.0 / 18) })
                {
                    var y = (low + high) / 2 + at * (high - low) / 2;
                    foreach (var (from, to, ratio) in Widths(shapes, y))
                    {
                        var w = weight * (high - low) * ratio;
                        double l = to - from, l2 = (to * to - from * from) / 2;
                        a += w * l; ax += w * l2; ay += w * l * y; axx += w * (to * to * to - from * from * from) / 3; ayy += w * l * y * y; axy += w * l2 * y;
                    }
                }
                strips.Add(new(low, high, a, ax, ay, axx, ayy, axy));
            }
        }
        return strips;
    }

    // What lies across one height, left to right: the last shape that covers each stretch, and its ratio.
    static List<(double From, double To, double Ratio)> Widths(List<((double X, double Y)[] Outline, double Ratio)> shapes, double y)
    {
        var cover = shapes.Select(s =>
        {
            var cuts = new List<double>();
            for (var i = 0; i < s.Outline.Length; i++)
            {
                var (a, b) = (s.Outline[i], s.Outline[(i + 1) % s.Outline.Length]);
                if (a.Y > y != b.Y > y) cuts.Add(a.X + (y - a.Y) / (b.Y - a.Y) * (b.X - a.X));
            }
            cuts.Sort();
            return cuts;
        }).ToList();
        var marks = cover.SelectMany(c => c).Distinct().Order().ToList();
        var widths = new List<(double, double, double)>();
        for (var i = 0; i < marks.Count - 1; i++)
        {
            var middle = (marks[i] + marks[i + 1]) / 2;
            for (var s = shapes.Count - 1; s >= 0; s--)
                if (cover[s].Count(c => c < middle) % 2 == 1) { widths.Add((marks[i], marks[i + 1], shapes[s].Ratio)); break; }
        }
        return widths;
    }

    /// <summary>
    /// ETABS 23.2's own shear area of a section designer section: I^2 over the integral of Q^2 / width (found 2026-12-23 from the 46
    /// sections of SDALL and SDBAR, whose As2 and As3 it gives to the last digits, upright and turned). Each part between two corner heights
    /// is cut into 100 strips by Simpson's rule, with two habits of ETABS's that have to be counted the same way:
    /// - the width at a height is the mean of the width there and the width at the part's far end (so a part that narrows to a point counts up
    ///   to twice its energy: a rectangle turned 30 degrees has 26% less As3 than the exact integral gives);
    /// - in the middle of a part's first strip Q is half of Q at the part's start, and the width the start's.
    /// </summary>
    /// <param name="fromTop">The parts run from the bottom up for As2, and from the right to the left for As3.</param>
    internal static double ShearArea(List<((double X, double Y)[] Outline, double Ratio)> shapes, bool fromTop)
    {
        const int strips = 100;
        var heights = Heights(shapes);
        var size = heights[^1] - heights[0];
        // Each part's ends, its widths at them, and what lies in it: the widths change evenly between two corners.
        var parts = new List<(double Low, double High, double From, double To, double Area, double First, double Second)>();
        var low = heights[0];
        foreach (var high in heights)
        {
            if (high - low <= 1e-9 * size) continue;
            // Of several shapes, each part is cut again, to the nearest whole number of tenths of the whole (S03, S24 and E9).
            var cuts = shapes.Count == 1 ? 1 : Math.Max(1, (int)Math.Round((high - low) / size * 10));
            for (var (cut, step) = (0, (high - low) / cuts); cut < cuts; cut++) Part(low + cut * step, low + (cut + 1) * step);
            low = high;
        }
        void Part(double low, double high)
        {
            double Across(double y) => Widths(shapes, y).Sum(w => (w.To - w.From) * w.Ratio);
            double a = Across(low + (high - low) / 4), b = Across(high - (high - low) / 4), from = a - (b - a) / 2, to = b + (b - a) / 2, length = high - low;
            var area = length * (from + to) / 2;
            var first = low * area + length * length * (from / 2 + (to - from) / 3);
            parts.Add((low, high, from, to, area, first, low * low * area + 2 * low * (first - low * area) + length * length * length * (from / 3 + (to - from) / 4)));
        }
        double total = parts.Sum(p => p.Area), middle = parts.Sum(p => p.First) / total, inertia = parts.Sum(p => p.Second) - total * middle * middle;
        double below = 0, energy = 0;
        foreach (var p in parts)
        {
            double length = p.High - p.Low, slope = (p.To - p.From) / length, arm = p.Low - middle;
            double WidthAt(double s) => p.From + slope * s;
            double Moment(double s) => below + p.From * arm * s + (p.From + slope * arm) * s * s / 2 + slope * s * s * s / 3;
            // Along the part from its start; a width of nothing, at a point or between two shapes, carries nothing.
            double end = WidthAt(fromTop ? 0 : length), none = 1e-9 * Math.Max(p.From, p.To);
            double At(double k) => (fromTop ? strips - k : k) * length / strips;
            double Energy(double q, double at) => (WidthAt(at) + end) / 2 is var w && w > none ? q * q / w : 0;
            if (Math.Max(p.From, p.To) > 1e-9 * total / size)
                for (var k = 0; k < strips; k++)
                {
                    double start = At(k), half = At(k + 0.5), next = At(k + 1);
                    energy += (Energy(Moment(start), start) + 4 * (k == 0 ? Energy(Moment(start) / 2, start) : Energy(Moment(half), half)) + Energy(Moment(next), next)) * length / strips / 6;
                }
            below += p.First - middle * p.Area;
        }
        return inertia * inertia / energy;
    }

    static double Plastic(List<Strip> strips, double area)
    {
        double below = 0, moment = 0, total = strips.Sum(s => s.Ay);
        foreach (var s in strips)
        {
            if (below + s.A < area / 2) { below += s.A; moment += s.Ay; continue; }
            // The strip the half area falls in, at an even width.
            var part = s.A == 0 ? 0 : (area / 2 - below) / s.A;
            moment += s.A * part * (s.Low + (s.High - s.Low) * part / 2);
            break;
        }
        return total - 2 * moment;
    }

    /// <summary>
    /// The torsion constant: one shape by its own rule (Own), several by one mesh of them all, each by <paramref name="ratio"/>, its G over the section
    /// material's. S03's two rectangles and S24's steel in concrete are ETABS's own to the last digits.
    /// </summary>
    public static double Torsion(IReadOnlyList<Shape> shapes, Func<Shape, double> ratio, bool sap2000 = false)
    {
        var solid = shapes.Where(s => s.Solid).ToList();
        return solid is [var only] ? ratio(only) * Own(only, sap2000) : SdTorsion.Of([.. solid.SelectMany(s => Pieces(s).Select(p => (p, ratio(s))))]);
    }

    // One shape alone: ETABS's own mesh for one made of rectangles, the outline's polar moment for a round one.
    static double Own(Shape s, bool sap2000 = false)
    {
        var z = s.Size;
        // Both programs mesh what is drawn as it stands (EdbEdits.TurnedTorsion, 2027-01-01). Left to the rules below: an upright shape made of rectangles,
        // whose mesh is the same; an arc; and ETABS's sector, of which its one save (S14) is 0.07% off this mesh.
        if (s.Kind == Kind.DoubleAngle) return SdTorsion.Of([.. Pieces(s).Select(p => (p, 1.0))]);
        if (s.Turn % 90 != 0 && s.Kind is not (Kind.Arc or Kind.Sector) || s.Kind is Kind.Polygon or Kind.Segment or Kind.Box or Kind.Tube or Kind.Circle or Kind.Rod or Kind.Pipe or Kind.ConcretePipe || sap2000 && s.Kind == Kind.Sector)
            return SdTorsion.Of([(s.Worked, 1.0)]);
        double Mesh(double[] xs, double[] ys)
        {
            var flat = s.Turn == 0 ? s : Drawn(s.Kind, s.Material, z, 0, 0, Outline(s.Kind, z, 0)!);
            var (left, bottom) = (flat.Box.Left, flat.Box.Bottom);
            var corners = flat.Outline.Select(p => (p.X - left, p.Y - bottom));
            // The L's corners go the other way round.
            return EdbEdits.MeshTorsion(xs, ys, [.. s.Kind == Kind.Ell ? corners.Reverse() : corners], Middle(flat.Outline).Area);
        }
        switch (s.Kind)
        {
            case Kind.Rectangle: return EdbEdits.RectangleTorsion(z[0], z[1]);
            case Kind.Wall or Kind.Plate: return EdbEdits.RectangleTorsion(z[0], z[1]);
            // One flange another size than the other (SD31).
            case Kind.SteelI when z.Length > 5 && (z[4] != z[1] || z[5] != z[2]):
                var most = Math.Max(z[1], z[4]);
                return Mesh([.. new[] { 0, Math.Abs(z[1] - z[4]) / 2, (most - z[3]) / 2, (most + z[3]) / 2, (z[1] + z[4]) / 2, most }.Distinct().Order()], [0, z[5], z[0] - z[2], z[0]]);
            case Kind.SteelI: return EdbEdits.IShapeTorsion(z[0], z[1], z[2], z[3]);
            case Kind.Angle: return Mesh([0, z[3], z[1]], [0, z[2], z[0]]);
            case Kind.Tee or Kind.SteelTee: return Mesh([0, (z[1] - z[3]) / 2, (z[1] + z[3]) / 2, z[1]], [0, z[0] - z[2], z[0]]);
            // ETABS leaves the left column of its mesh out of the 600 x 500 x 150 x 200 L, and of none of the six other sizes seen (S09, R02,
            // L01 to L06): its constant of that one is a fifth less. So too for 2 of the 8 sizes of SDN (2026-12-31). No rule found, so only those sizes (and them made larger or smaller) have it.
            // It leaves the bottom row out where the height under the flange, cut into its steps and added up again, comes out longer in the last digit (gap 4, 2027-01-02: 6 of 239 sizes, every one of them).
            case Kind.Ell:
                double legs = z[0] * z[3] + z[2] * (z[1] - z[3]), cell = Math.Sqrt(legs / 400), under = z[0] - z[2], rows = Math.Ceiling(under / cell - 1e-9);
                var cut = EllsMade.Value.TryGetValue(EllKey(z), out var made) ? made : EllsCut.Any(l => l.Zip(z).All(p => Math.Abs(p.First / l[0] - p.Second / z[0]) < 1e-9));
                double first = cut ? z[3] / Math.Ceiling(z[3] / cell - 1e-9) : 0, lowest = under / rows * rows > under ? under / rows : 0;
                if (first == 0 && lowest == 0) return Mesh([0, z[3], z[1]], [0, under, z[0]]);
                return EdbEdits.MeshTorsion([first, z[3], z[1]], [lowest, under, z[0]], [(first, lowest), (first, z[0]), (z[1], z[0]), (z[1], under), (z[3], under), (z[3], lowest)], legs);
            case Kind.Channel: return Mesh([0, z[3], z[1]], [0, z[2], z[0] - z[2], z[0]]);
            case Kind.Cross: return Mesh([0, (z[1] - z[3]) / 2, (z[1] + z[3]) / 2, z[1]], [0, (z[0] - z[2]) / 2, (z[0] + z[2]) / 2, z[0]]);
            case Kind.Arc: return Middle(s.Outline).Area * z[1] * z[1] / 3;
            default: return SdTorsion.Slanted(s.Worked) ?? SdTorsion.Of([(s.Worked, 1.0)]);
        }
    }

    /// <summary>A shape's area by its corners (a steel pipe's hinge has it so: S21).</summary>
    public static double OutlineArea(Shape s) => Middle(s.Worked).Area;

    internal static bool Inside((double X, double Y)[] outline, (double X, double Y) p)
    {
        var inside = false;
        for (var i = 0; i < outline.Length; i++)
        {
            var (a, b) = (outline[i], outline[(i + 1) % outline.Length]);
            if (a.Y > p.Y != b.Y > p.Y && p.X < a.X + (p.Y - a.Y) / (b.Y - a.Y) * (b.X - a.X)) inside = !inside;
        }
        return inside;
    }
}

/// <summary>The torsion constant of solid shapes that may touch or lie on each other, on the programs' own mesh (EdbEdits.TurnedTorsion).</summary>
public static class SdTorsion
{
    public static double Of(IReadOnlyList<((double X, double Y)[] Outline, double Ratio)> shapes)
    {
        var covered = shapes is [var only] ? SdShapes.Middle(only.Outline) : SdShapes.Covered(shapes);
        return covered.Area > 0 ? EdbEdits.TurnedTorsion([.. shapes], covered, 1e-6) : 0;
    }

    // Conjugate gradients; the constants left free in each part cancel out of the answer.
    static double[] Solved(double[] load, double[] diagonal, Action<double[], double[]> times)
    {
        var (u, r) = (new double[load.Length], (double[])load.Clone());
        var z = r.Select((v, i) => diagonal[i] > 0 ? v / diagonal[i] : 0).ToArray();
        var p = (double[])z.Clone();
        double rz = Dot(r, z), start = rz;
        for (var step = 0; step < 4000 && rz > 1e-18 * start; step++)
        {
            var q = new double[load.Length];
            times(p, q);
            var alpha = rz / Dot(p, q);
            for (var i = 0; i < u.Length; i++) { u[i] += alpha * p[i]; r[i] -= alpha * q[i]; z[i] = diagonal[i] > 0 ? r[i] / diagonal[i] : 0; }
            var next = Dot(r, z);
            for (var i = 0; i < p.Length; i++) p[i] = z[i] + next / rz * p[i];
            rz = next;
        }
        return u;
    }

    /// <summary>The torsion constant of one outline with a slanted side, on triangles that follow its sides: a grid's steps along a slanted side gave
    /// 0.3 to 1.7% less than SAP2000 26.3 has for a polygon, a sector and a segment turned 0, 20, 45 and 90 degrees; this is within 0.25% of all twelve
    /// (NPQ10 SD, 2026-12-31). Null for an outline with straight sides only, or one that its middle does not see the whole of.</summary>
    public static double? Slanted((double X, double Y)[] outline)
    {
        var n = outline.Length;
        if (n < 3) return null;
        var size = Math.Max(outline.Max(p => p.X) - outline.Min(p => p.X), outline.Max(p => p.Y) - outline.Min(p => p.Y));
        double cx = outline.Average(p => p.X), cy = outline.Average(p => p.Y);
        // About the middle and of size 1, so the numbers stay small; anticlockwise.
        var points = outline.Select(p => (X: (p.X - cx) / size, Y: (p.Y - cy) / size)).ToList();
        static double Cross((double X, double Y) a, (double X, double Y) b, (double X, double Y) c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        if (Enumerable.Range(0, n).Sum(i => Cross((0, 0), points[i], points[(i + 1) % n])) < 0) points.Reverse();
        var sides = Enumerable.Range(0, n).Select(i => (A: points[i], B: points[(i + 1) % n])).ToList();
        if (sides.All(s => Math.Abs(s.A.X - s.B.X) < 1e-9 || Math.Abs(s.A.Y - s.B.Y) < 1e-9)) return null;
        if (sides.Any(s => Cross((0, 0), s.A, s.B) < 1e-9)) return null;
        points.Add((0, 0));
        var triangles = Enumerable.Range(0, n).Select(i => (A: i, B: (i + 1) % n, C: n)).ToList();
        double coarse = 0;
        // Every triangle in four, until there are 5,000 or so; the last two together give the answer of a mesh without end.
        while (true)
        {
            var fine = triangles.Count * 4 > 12000;
            if (triangles.Count * 16 > 12000)
            {
                var j = OnTriangles(points, triangles);
                if (fine) return (j + (j - coarse) / 3) * Math.Pow(size, 4);
                coarse = j;
            }
            var halves = new Dictionary<(int, int), int>();
            int Half(int a, int b)
            {
                var key = (Math.Min(a, b), Math.Max(a, b));
                if (halves.TryGetValue(key, out var at)) return at;
                points.Add(((points[a].X + points[b].X) / 2, (points[a].Y + points[b].Y) / 2));
                return halves[key] = points.Count - 1;
            }
            triangles = [.. triangles.SelectMany(t => { int x = Half(t.A, t.B), y = Half(t.B, t.C), z = Half(t.C, t.A); return new[] { (t.A, x, z), (x, t.B, y), (z, y, t.C), (x, y, z) }; })];
        }
    }

    // The warping function on triangles, as Of has it on rectangles.
    static double OnTriangles(List<(double X, double Y)> at, List<(int A, int B, int C)> triangles)
    {
        var parts = triangles.Select(t =>
        {
            var (a, b, c) = (at[t.A], at[t.B], at[t.C]);
            double area = ((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X)) / 2;
            return (Nodes: new[] { t.A, t.B, t.C }, Dx: new[] { b.Y - c.Y, c.Y - a.Y, a.Y - b.Y }, Dy: new[] { c.X - b.X, a.X - c.X, b.X - a.X }, Area: area, X: (a.X + b.X + c.X) / 3, Y: (a.Y + b.Y + c.Y) / 3);
        }).ToList();
        double total = parts.Sum(p => p.Area), cx = parts.Sum(p => p.Area * p.X) / total, cy = parts.Sum(p => p.Area * p.Y) / total;
        var (load, diagonal) = (new double[at.Count], new double[at.Count]);
        double polar = 0;
        foreach (var part in parts)
        {
            var corners = part.Nodes.Select(k => (X: at[k].X - cx, Y: at[k].Y - cy)).ToArray();
            polar += part.Area / 12 * (corners.Sum(q => q.X * q.X + q.Y * q.Y) + 9 * ((part.X - cx) * (part.X - cx) + (part.Y - cy) * (part.Y - cy)));
            for (var i = 0; i < 3; i++)
            {
                load[part.Nodes[i]] += ((part.Y - cy) * part.Dx[i] - (part.X - cx) * part.Dy[i]) / 2;
                diagonal[part.Nodes[i]] += (part.Dx[i] * part.Dx[i] + part.Dy[i] * part.Dy[i]) / (4 * part.Area);
            }
        }
        var u = Solved(load, diagonal, (p, q) =>
        {
            foreach (var part in parts)
            {
                double gx = 0, gy = 0;
                for (var i = 0; i < 3; i++) { gx += part.Dx[i] * p[part.Nodes[i]]; gy += part.Dy[i] * p[part.Nodes[i]]; }
                for (var i = 0; i < 3; i++) q[part.Nodes[i]] += (part.Dx[i] * gx + part.Dy[i] * gy) / (4 * part.Area);
            }
        });
        return polar - Dot(load, u);
    }

    static double Dot(double[] a, double[] b) { var s = 0.0; for (var i = 0; i < a.Length; i++) s += a[i] * b[i]; return s; }
}
