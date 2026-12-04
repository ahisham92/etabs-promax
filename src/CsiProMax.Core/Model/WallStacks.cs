using CsiProMax.E2k;

namespace CsiProMax.Model;

/// <summary>A field of the New Wall Stack form's Layout Data: its symbol (L, LX1, T2, HO, N, ...), the label the form
/// shows, the default the form opens with, and its unit ("m" a length, "mm" a thickness, "" a count, "yes/no").</summary>
public sealed record StackField(string Key, string Label, double Default, string Unit);

/// <summary>A shape button of the New Wall Stack form: its number (1 to 18, in the form's order), a key, the Name the
/// form gives it and its fields in the form's order.</summary>
public sealed record StackShape(int Number, string Key, string Name, StackField[] Fields);

/// <summary>One wall of a stack in its own axes, millimetres, the click at 0: from A to B, its thickness in mm, and for a
/// spandrel over an opening the opening's height in mm (null for a wall).</summary>
public sealed record StackWall(double Ax, double Ay, double Bx, double By, double Thickness, double? Opening = null);

/// <summary>
/// ETABS's Draw > Draw Wall Stacks and Draw > Auto Draw Cladding. Neither has a line of its own in the .e2k (captured on
/// ETABS 23.2, Ahmed's PC 2026-12-04): a wall stack is ordinary walls on each story plus a group named after the stack
/// ("Wallstack1"), and cladding is ordinary null areas (section None) round the outside. So both are made here as those
/// walls, and go to the program and back like any other wall.
/// </summary>
public static class WallStacks
{
    static StackField Len(string key, string label, double d) => new(key, label, d, "m");
    static StackField Thk(string key, double d, string word = "Thickness") => new(key, $"{word}, {key} (mm)", d, "mm");
    static StackField L(string key, double d) => Len(key, $"Length, {key} (m)", d);

    /// <summary>The New Wall Stack form's 18 shapes that place walls, each with the fields and defaults ETABS 23.2's form
    /// shows (pictures wall-stacks/01 to 18 in pc-captures/etabs-objects, Ahmed's PC 2026-12-04). The 19th button,
    /// General Wall Section, opens a custom section editor and places nothing, so it is not here. Where the form cuts a
    /// name ("Straight Wall with Ope...") the name is the README's.</summary>
    public static readonly IReadOnlyList<StackShape> Shapes =
    [
        new(1, "straight", "Straight Wall", [L("L", 3), Thk("T", 300)]),
        new(2, "end-zones", "Wall with End Zones", [L("L", 4.5), L("L1", 1.5), L("L2", 0.9), Thk("T", 300), Thk("T1", 600), Thk("T2", 600)]),
        new(3, "opening", "Straight Wall with Opening", [L("L", 4.75), L("L1", 1.5), L("L2", 0.9), Thk("T1", 300), Thk("T2", 300), Len("HO", "Opening Height, HO (m)", 1.95)]),
        new(4, "C", "C-Shaped Wall", [Len("LY", "Height, LY (m)", 3), L("LX", 1.8), Thk("T1", 300), Thk("T2", 300)]),
        new(5, "C-lips", "C-Shape Wall With Lip(s)", [L("LX1", 3), L("LX2", 1.8), L("LY1", 3.6), L("LY2", 1.2), L("LY3", 1.5), L("LY4", 1.2), L("LY5", 0.9),
            Thk("T1", 300), Thk("T2", 300), Thk("T3", 300), Thk("T4", 300), Thk("T5", 300)]),
        new(6, "C-middle", "C-Shaped with Middle", [Len("LY1", "Height, LY1 (m)", 1.8), Len("LY2", "Height, LY2 (m)", 1.8), L("LX1", 1.5), L("LX2", 1.8), L("LX3", 3.6),
            Thk("T1", 600), Thk("T2", 450), Thk("T3", 600), Thk("T4", 600)]),
        new(7, "L", "L-Shaped Wall", [L("LX", 3.3), L("LY", 3.3), Thk("T1", 300), Thk("T2", 300)]),
        new(8, "I", "I-Shaped Wall", [L("L1", 1.2), L("LX", 3), L("LY", 6), Thk("T1", 600), Thk("T2", 600), Thk("T3", 300)]),
        new(9, "E", "E-shaped Wall", [L("LX", 3.6), L("LY1", 3.6), L("LY2", 3.6), Thk("T1", 600), Thk("T2", 300), Thk("T3", 600), Thk("T4", 600)]),
        new(10, "F", "F-Shaped Wall", [L("LX", 3), L("LY1", 3), L("LY2", 1.2), Thk("T1", 450), Thk("T2", 300), Thk("T3", 450)]),
        new(11, "single-cell", "Single Cell Wall", [L("LX", 3.3), L("LY", 3.3), Thk("T", 300, "Wall Thickness"),
            Len("HO", "Opening Height, HO (m)", 2), Len("WO", "Opening Width, WO (m)", 1.2)]),
        new(12, "multi-cell", "Multi Cell Wall", [Len("LY", "Core Height, LY (m)", 3.3), Len("Lx", "Core Width, Lx (m)", 3.3), new("N", "Number of Cores, N", 2, ""),
            new("Uniform Width", "Uniform Width", 1, "yes/no"), Thk("T1", 300), Thk("T2", 300), Thk("T3", 300), Thk("T4", 300),
            Len("H1", "Opening Height, H1 (m)", 2), Len("W", "Opening Width, W (m)", 1.2)]),
        new(13, "multi-cell-2", "Multi Cell Wall", [Len("Lx", "Core Width, Lx (m)", 3.3), L("LY1", 3.3), L("LY2", 3.3), new("N", "Number of Cores, N", 2, ""),
            new("Uniform Width", "Uniform Width", 1, "yes/no"), Thk("T1", 300), Thk("T2", 300), Thk("T3", 300), Thk("T4", 300),
            Len("H1", "Opening Height, H1 (m)", 1.95), Len("W", "Opening Width, W (m)", 0.9)]),
        new(14, "double-cell", "Double Cell Wall Type", [L("LX1", 3.3), L("LX2", 3.3), L("Ly", 3.3), Thk("T1", 300), Thk("T2", 300),
            Len("HO", "Opening Height, HO (m)", 1.95), Len("W1", "Opening Width, W1 (m)", 0.9), Len("W2", "Opening Width, W2 (m)", 0.9)]),
        new(15, "double-cell-4", "Double Cell Wall Type", [L("LX1", 3.3), L("LX2", 3.3), L("LY", 3.3), Thk("T1", 300), Thk("T2", 300),
            Len("H1", "Height, H1 (m)", 1.95), Len("H2", "Height, H2 (m)", 1.95), Len("H3", "Height, H3 (m)", 1.95), Len("H4", "Height, H4 (m)", 1.95),
            Len("W1", "Opening Width, W1 (m)", 0.9), Len("W2", "Opening Width, W2 (m)", 0.9), Len("W3", "Opening Width, W3 (m)", 0.9), Len("W4", "Opening Width, W4 (m)", 0.9)]),
        new(16, "double-C", "Double C-shaped Wall", [L("LX", 3.6), L("LX1", 1.65), L("LX2", 0.9), L("LY", 1.65), Thk("T", 300, "Wall Thickness"),
            Len("HO1", "Opening Height, HO1 (m)", 1.95), Len("HO2", "Opening Height, HO2 (m)", 1.95), Len("WO1", "Opening Width, WO1 (m)", 0.9), Len("WO2", "Opening Width, WO2 (m)", 1.65)]),
        new(17, "C-zones", "C-Shaped Wall Zones", [L("LX", 3.6), L("LX1", 1.2), L("LX2", 1.2), L("LY", 3.6), L("LY1", 1.2), L("LY2", 1.2),
            Thk("T1", 600), Thk("T11", 300), Thk("T2", 600), Thk("T22", 300), Thk("T3", 600), Thk("T33", 300)]),
        new(18, "C-zones-closed", "C-Shaped Wall Zones", [L("LX", 3.6), L("LX1", 1.2), L("LX2", 1.2), L("LY", 3.6), L("LY1", 1.2), L("Ly11", 1.2), L("Ly2", 1.2), L("Ly22", 1.2),
            Thk("T1", 600), Thk("T11", 300), Thk("T2", 600), Thk("T22", 300), Thk("T3", 600), Thk("T33", 300), Thk("T4", 600), Thk("T44", 300),
            Len("HO", "Opening Height, HO (m)", 1.95), Len("W1", "Opening Width, W1 (m)", 0.9)]),
    ];

    /// <summary>The shape by its key, its number (1 to 18) or the Name the form gives it.</summary>
    public static StackShape Shape(string shape) =>
        Shapes.FirstOrDefault(s => s.Key.Equals(shape, StringComparison.OrdinalIgnoreCase))
        ?? Shapes.FirstOrDefault(s => s.Number.ToString(System.Globalization.CultureInfo.InvariantCulture) == shape.Trim())
        ?? Shapes.FirstOrDefault(s => s.Name.Equals(shape.Trim(), StringComparison.OrdinalIgnoreCase))
        ?? throw new ArgumentException($"Wall stack shapes: {string.Join(", ", Shapes.Select(s => s.Key))}.");

    /// <summary>
    /// The stack's walls in its own axes (mm, the click point at 0), in the order ETABS 23.2 makes them and each from
    /// the end it starts at, from the form's fields (<paramref name="fields"/> by symbol, lengths in m, thicknesses in
    /// mm; a field left out takes the form's default). Each shape's layout is read from what ETABS 23.2 wrote for it
    /// with its defaults (stacks-1-16-e2k-lines.txt and stacks-17-18-e2k-lines.txt, Ahmed's PC 2026-12-04): where a
    /// length is measured to a centre line and where to a face, and where the click point sits, differ from shape to
    /// shape, and each is kept as ETABS has it. Where two readings give the same defaults (two thicknesses of 300 mm,
    /// say), the one written here is the plainer; only the defaults were captured.
    /// </summary>
    public static List<StackWall> Layout(string shape, IReadOnlyDictionary<string, double>? fields = null)
    {
        var s = Shape(shape);
        foreach (var k in (fields ?? new Dictionary<string, double>()).Keys)
            if (!s.Fields.Any(f => f.Key.Equals(k, StringComparison.OrdinalIgnoreCase)) && !(s.Key.StartsWith("multi-cell", StringComparison.Ordinal) && k.StartsWith("LX", StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException($"A {s.Name} has no field '{k}'. Its fields: {string.Join(", ", s.Fields.Select(f => f.Key))}.");
        double Raw(string key)
        {
            var f = s.Fields.FirstOrDefault(x => x.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
            foreach (var (k, v) in fields ?? new Dictionary<string, double>())
                if (k.Equals(key, StringComparison.OrdinalIgnoreCase)) return double.IsFinite(v) ? v : throw new ArgumentException($"{key} is a number.");
            return f?.Default ?? double.NaN;
        }
        // Lengths and opening heights in mm, thicknesses as given (mm).
        double D(string key)
        {
            var f = s.Fields.First(x => x.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
            var v = Raw(key);
            if (!(v > 0)) throw new ArgumentException($"{f.Label} is above 0.");
            return f.Unit == "m" ? Math.Round(v * 1000, 9) : v;
        }
        void Fit(bool fits, string what) { if (!fits) throw new ArgumentException($"The {s.Name}'s {what}."); }
        var w = new List<StackWall>();
        void W(double ax, double ay, double bx, double by, double t, double? opening = null) => w.Add(new StackWall(ax, ay, bx, by, t, opening));
        switch (s.Number)
        {
            case 1: { var l = D("L"); W(-l / 2, 0, l / 2, 0, D("T")); break; }
            case 2:
            {
                double l = D("L"), x0 = -l / 2;
                Fit(D("L1") + D("L2") < l, "end zones L1 and L2 together are shorter than L");
                W(x0, 0, x0 + D("L1"), 0, D("T1")); W(x0 + D("L1"), 0, l / 2 - D("L2"), 0, D("T")); W(l / 2 - D("L2"), 0, l / 2, 0, D("T2"));
                break;
            }
            case 3:
            {
                double l = D("L"), x0 = -l / 2, a = x0 + D("L1"), b = l / 2 - D("L2");
                Fit(a < b, "piers L1 and L2 together are shorter than L");
                W(x0, 0, a, 0, D("T1")); W(b, 0, l / 2, 0, D("T2")); W(a, 0, b, 0, D("T1"), D("HO"));
                break;
            }
            case 4:
            {
                double x = D("LX") / 2, y = D("LY") / 2;
                W(x, -y, -x, -y, D("T2")); W(-x, -y, -x, y, D("T1")); W(-x, y, x, y, D("T2"));
                break;
            }
            case 5:
            {
                // LX1, LX2 and LY1 are clear (face to face); the lips are measured from the flange's centre line.
                double top = D("LX1") + (D("T4") + D("T1")) / 2, bottom = D("LX2") + (D("T4") + D("T5")) / 2, web = D("LY1") + (D("T2") + D("T3")) / 2;
                double xw = -top / 2, xl = xw + top, xb = xw + bottom, yt = (D("LY1") - D("T2")) / 2, yb = yt - web;
                W(xw, yb, xw, yt, D("T4")); W(xw, yt, xl, yt, D("T2")); W(xl, yt, xl, yt + D("LY2"), D("T1")); W(xl, yt, xl, yt - D("LY3"), D("T1"));
                W(xw, yb, xb, yb, D("T3")); W(xb, yb, xb, yb + D("LY4"), D("T5")); W(xb, yb - D("LY5"), xb, yb, D("T5"));
                break;
            }
            case 6:
            {
                double xw = (D("LX1") - Math.Max(D("LX2"), D("LX3"))) / 2, ys = (D("LY2") - D("LY1")) / 2, yt = ys + D("LY1"), yb = ys - D("LY2");
                W(xw - D("LX1"), ys, xw, ys, D("T1")); W(xw, yt, xw + D("LX2"), yt, D("T3")); W(xw, yb, xw + D("LX3"), yb, D("T4"));
                W(xw, yb, xw, ys, D("T2")); W(xw, ys, xw, yt, D("T2"));
                break;
            }
            case 7:
            {
                double cx = -(D("LX") - D("T1") / 2) / 2, cy = -(D("LY") + D("T2") / 2) / 2;
                W(cx, cy, cx, cy + D("LY"), D("T1")); W(cx + D("LX"), cy, cx, cy, D("T2"));
                break;
            }
            case 8:
            {
                double x = D("LX") / 2, y = D("LY") / 2, xw = -x + D("L1");
                Fit(D("L1") < D("LX"), "web at L1 is inside the flange LX");
                W(-x, y, xw, y, D("T1")); W(xw, y, x, y, D("T1")); W(xw, y, xw, -y, D("T3")); W(xw, -y, -x, -y, D("T2")); W(x, -y, xw, -y, D("T2"));
                break;
            }
            case 9:
            {
                double xw = -(D("LX") - D("T4") / 2) / 2, xe = xw + D("LX"), ym = (D("LY2") - D("LY1")) / 2 + (D("T3") - D("T1")) / 4, yt = ym + D("LY1"), yb = ym - D("LY2");
                W(xw, yt, xe, yt, D("T1")); W(xw, ym, xw, yt, D("T4")); W(xw, ym, xe, ym, D("T2")); W(xw, yb, xw, ym, D("T4")); W(xe, yb, xw, yb, D("T3"));
                break;
            }
            case 10:
            {
                double xw = -(D("LX") - D("T3") / 2) / 2, xe = xw + D("LX"), yt = (D("LY1") + D("LY2") - D("T1") / 2) / 2, ym = yt - D("LY1"), yb = ym - D("LY2");
                W(xw, yt, xe, yt, D("T1")); W(xw, ym, xw, yt, D("T3")); W(xw, ym, xe, ym, D("T2")); W(xw, yb, xw, ym, D("T3"));
                break;
            }
            case 11:
            {
                double t = D("T"), x = (D("LX") + t) / 2, y = (D("LY") + t) / 2, o = D("WO") / 2;
                Fit(o < x, "opening WO is narrower than the wall");
                W(-o, -y, -x, -y, t); W(-x, -y, -x, y, t); W(-x, y, x, y, t); W(x, y, x, -y, t); W(x, -y, o, -y, t); W(o, -y, -o, -y, t, D("HO"));
                break;
            }
            case 12 or 13:
            {
                var n = (int)Math.Round(Raw("N"));
                if (n < 1 || n > 50 || Math.Abs(n - Raw("N")) > 1e-9) throw new ArgumentException("Number of Cores, N is a whole number from 1 to 50.");
                var uniform = Raw("Uniform Width") != 0;
                double Tv(int i) => i == 0 || i == n ? D("T1") : D("T2");
                var xs = new List<double> { 0 };
                for (var i = 0; i < n; i++)
                {
                    var clear = uniform ? D("Lx") : (Raw("LX" + (i + 1)) is var v && double.IsFinite(v) ? (v > 0 ? v * 1000 : throw new ArgumentException($"LX{i + 1} is above 0.")) : D("Lx"));
                    xs.Add(xs[^1] + clear + (Tv(i) + Tv(i + 1)) / 2);
                }
                var shift = xs[^1] / 2;
                for (var i = 0; i < xs.Count; i++) xs[i] -= shift;
                double half = D("W") / 2, h1 = D("H1");
                double C(int i) => (xs[i] + xs[i + 1]) / 2;
                for (var i = 0; i < n; i++) Fit(2 * half < xs[i + 1] - xs[i], "opening W is narrower than each core");
                if (s.Number == 12)
                {
                    var y = (D("LY") + (D("T3") + D("T4")) / 2) / 2;
                    for (var i = 0; i <= n; i++) W(xs[i], -y, xs[i], y, Tv(i));
                    for (var i = 0; i < n; i++) W(xs[i], y, xs[i + 1], y, D("T3"));
                    for (var i = 0; i < n; i++) { W(xs[i], -y, C(i) - half, -y, D("T4")); W(xs[i + 1], -y, C(i) + half, -y, D("T4")); }
                    for (var i = 0; i < n; i++) W(C(i) - half, -y, C(i) + half, -y, D("T4"), h1);
                }
                else
                {
                    // The middle wall takes T3, the outer two T4.
                    double r1 = D("LY1") + (D("T4") + D("T3")) / 2, r2 = D("LY2") + (D("T3") + D("T4")) / 2, yt = (r1 + r2) / 2, ym = yt - r1, yb = ym - r2;
                    for (var i = 0; i <= n; i++) { W(xs[i], yt, xs[i], ym, Tv(i)); W(xs[i], yb, xs[i], ym, Tv(i)); }
                    for (var i = 0; i < n; i++) W(xs[i], ym, xs[i + 1], ym, D("T3"));
                    for (var i = 0; i < n; i++)
                    {
                        W(xs[i], yt, C(i) - half, yt, D("T4")); W(xs[i], yb, C(i) - half, yb, D("T4"));
                        W(xs[i + 1], yt, C(i) + half, yt, D("T4")); W(xs[i + 1], yb, C(i) + half, yb, D("T4"));
                    }
                    for (var i = 0; i < n; i++) { W(C(i) - half, yt, C(i) + half, yt, D("T4"), h1); W(C(i) - half, yb, C(i) + half, yb, D("T4"), h1); }
                }
                break;
            }
            case 14 or 15:
            {
                double t1 = D("T1"), t2 = D("T2"), w1 = D("LX1") + (t1 + t2) / 2, w2 = D("LX2") + (t2 + t1) / 2, x0 = -(w1 + w2) / 2, x1 = x0 + w1, x2 = x1 + w2;
                var ly = D(s.Number == 14 ? "Ly" : "LY");
                var y = (ly + t1) / 2;
                W(x0, y, x1, y, t1); W(x1, y, x2, y, t1); W(x1, -y, x0, -y, t1); W(x2, -y, x1, -y, t1); W(x1, -y, x1, y, t2);
                if (s.Number == 14)
                {
                    double a = D("W1") / 2, b = D("W2") / 2;
                    Fit(a < y && b < y, "openings W1 and W2 are narrower than the walls");
                    W(x0, a, x0, y, t1); W(x0, -y, x0, -a, t1); W(x2, y, x2, b, t1); W(x2, -b, x2, -y, t1);
                    W(x0, a, x0, -a, t1, D("HO")); W(x2, b, x2, -b, t1, D("HO"));
                }
                else
                {
                    // Two openings a side, centred a quarter of LY above and below the middle.
                    double q = ly / 4, a1 = D("W1") / 2, a2 = D("W2") / 2, a3 = D("W3") / 2, a4 = D("W4") / 2;
                    Fit(q + Math.Max(a1, a3) < y && -q + a2 < q - a1 && -q + a4 < q - a3 && q + Math.Max(a2, a4) < y, "openings W1 to W4 fit their walls without meeting");
                    W(x0, q + a1, x0, y, t1); W(x0, -q + a2, x0, q - a1, t1); W(x0, -y, x0, -q - a2, t1);
                    W(x2, y, x2, q + a3, t1); W(x2, q - a3, x2, -q + a4, t1); W(x2, -q - a4, x2, -y, t1);
                    W(x0, q + a1, x0, q - a1, t1, D("H1")); W(x0, -q + a2, x0, -q - a2, t1, D("H2"));
                    W(x2, q + a3, x2, q - a3, t1, D("H3")); W(x2, -q + a4, x2, -q - a4, t1, D("H4"));
                }
                break;
            }
            case 16:
            {
                // ETABS 23.2 leaves both openings open to full height (no panel above them), whatever HO1 and HO2 say.
                double t = D("T"), x = (D("LX") + t) / 2, y = (D("LY") + t) / 2, xi = -D("LX") / 2;
                double a1 = xi + D("LX1"), a2 = a1 + D("WO1"), b1 = xi + D("LX2"), b2 = b1 + D("WO2");
                _ = D("HO1"); _ = D("HO2");
                Fit(a2 < x && b2 < x, "LX1 with WO1 and LX2 with WO2 fit in LX");
                W(a2, y, x, y, t); W(x, y, x, -y, t); W(x, -y, b2, -y, t); W(b1, -y, -x, -y, t); W(-x, -y, -x, y, t); W(-x, y, a1, y, t);
                break;
            }
            case 17:
            {
                double x = D("LX") / 2, y = D("LY") / 2;
                Fit(D("LX1") + D("LX2") < D("LX") && D("LY1") + D("LY2") < D("LY"), "zones together are shorter than LX and LY");
                W(x - D("LX2"), y, x, y, D("T1")); W(x - D("LX2"), y, -x + D("LX1"), y, D("T11")); W(-x, y, -x + D("LX1"), y, D("T1"));
                W(-x, y - D("LY1"), -x, y, D("T3")); W(-x, y - D("LY1"), -x, -y + D("LY2"), D("T33")); W(-x, -y, -x, -y + D("LY2"), D("T3"));
                W(-x + D("LX1"), -y, -x, -y, D("T2")); W(-x + D("LX1"), -y, x - D("LX2"), -y, D("T22")); W(x, -y, x - D("LX2"), -y, D("T2"));
                break;
            }
            case 18:
            {
                // The zones of the top, bottom and left walls are measured from the inside face of the wall across; those
                // of the right wall, which holds the opening, from the corner's centre line.
                double t1 = D("T1"), t2 = D("T2"), t3 = D("T3"), t4 = D("T4");
                double x = (D("LX") + (t3 + t4) / 2) / 2, y = (D("LY") + (t1 + t2) / 2) / 2, o = D("W1") / 2;
                double tl = -x + t3 / 2 + D("LX1"), tr = x - t4 / 2 - D("LX2"), lt = y - t1 / 2 - D("LY1"), lb = -y + t2 / 2 + D("Ly2"), rt = y - D("Ly11"), rb = -y + D("Ly22");
                Fit(tl < tr && lb < lt && o < rt && -o > rb, "zones and opening W1 fit their walls");
                W(x, rt, x, o, D("T44")); W(x, y, x, rt, t4); W(tr, y, x, y, t1); W(tl, y, tr, y, D("T11")); W(tl, y, -x, y, t1);
                W(-x, lt, -x, y, t3); W(-x, lt, -x, lb, D("T33")); W(-x, -y, -x, lb, t3);
                W(tl, -y, -x, -y, t2); W(tl, -y, tr, -y, D("T22")); W(x, -y, tr, -y, t2); W(x, rb, x, -y, t4); W(x, rb, x, -o, D("T44"));
                W(x, o, x, -o, D("T44"), D("HO"));
                break;
            }
        }
        foreach (var x in w)
            if (Math.Abs(x.Ax - x.Bx) + Math.Abs(x.Ay - x.By) <= 1e-6 || (x.Ax - x.Bx) * (x.Ax - x.Bx) + (x.Ay - x.By) * (x.Ay - x.By) <= 1e-6)
                throw new ArgumentException($"The {s.Name}'s lengths leave a wall of no length: make the openings or the zones shorter.");
        return w;
    }

    /// <summary>
    /// A wall stack as ETABS 23.2's Draw > Draw Wall Stacks makes it (captured on Ahmed's PC 2026-12-04): the shape's
    /// walls with the stack's local origin at (x, y), turned by the angle (degrees), on every story from the bottom story
    /// to the top story (both default to the whole building). On each story each wall is a panel from the level below to
    /// the story; with openings every wall is cut at each opening's head, so a panel runs from the level below to the
    /// head (corners below the story by the story height less the opening height) and another from there to the story,
    /// and a panel spans each opening above its head. Each thickness is a wall section ETABS names Wall&lt;n&gt; (n one more
    /// than the shell sections there are), one of the same thickness serving again; the stack has a pier label of its
    /// own (P&lt;n&gt;) on every panel, ADDRESTRAINT "Yes", and a group "Wallstack&lt;n&gt;" of its panels story by story; the
    /// joints at the base get supports UX UY UZ. Mirror About 2 turns the stack over its 2 axis (x), Mirror About 3
    /// over its 3 axis (y), before the angle (not captured).
    /// </summary>
    public static (string Group, string Pier, List<string> Sections, List<string> Walls) Add(StructuralModel m, string shape, double x, double y, double angle,
        IReadOnlyDictionary<string, double>? fields, string? bottomStory, string? topStory, bool mirror2, bool mirror3)
    {
        if (m.Stories.Count < 2) throw new ArgumentException("The model has no story above the base.");
        int Story(string? name, int fallback)
        {
            if (string.IsNullOrWhiteSpace(name)) return fallback;
            var i = m.StoryIndex(name);
            if (i < 0) throw new ArgumentException($"There is no story named '{name}'.");
            if (i == 0) throw new ArgumentException($"'{name}' is the base level: a wall stands on the story below it.");
            return i;
        }
        int bottom = Story(bottomStory, 1), top = Story(topStory, m.Stories.Count - 1);
        if (bottom > top) throw new ArgumentException("The bottom story is above the top story.");
        var layout = Layout(shape, fields);
        if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(angle)) throw new ArgumentException("The point and the angle are numbers.");

        var mm = m.FromMetres(0.001);
        var sections = new Dictionary<double, string>();
        foreach (var t in layout.Select(w => w.Thickness).Distinct()) sections[t] = WallSection(m, t * mm);
        var pier = PierLabel(m);
        var (c, s) = angle == 0 ? (1.0, 0.0) : (Math.Cos(angle * Math.PI / 180), Math.Sin(angle * Math.PI / 180));
        (double X, double Y) Put(double px, double py)
        {
            if (mirror3) px = -px;
            if (mirror2) py = -py;
            (px, py) = (px * mm, py * mm);
            return (Math.Round(x + px * c - py * s, 9), Math.Round(y + px * s + py * c, 9));
        }
        PlanPoint Point((double X, double Y) p, double below)
        {
            var point = m.Points.Find(q => Math.Abs(q.Below - below) <= ModelEdit.Tolerance && Math.Abs(q.X - p.X) <= ModelEdit.Tolerance && Math.Abs(q.Y - p.Y) <= ModelEdit.Tolerance);
            if (point is not null) return point;
            m.Points.Add(point = new PlanPoint { Name = ModelEdit.NextName(m.Points.Select(q => q.Name), ""), X = p.X, Y = p.Y, Below = below });
            return point;
        }
        var group = ModelEdit.NextName(GroupDefs.Groups(m).Select(g => g.Name), "Wallstack");
        var made = new List<string>();
        var supports = new List<string>();
        List<string> Extra() => ["PIER", E2kText.Quote(pier), "OBJMESHTYPE", "\"DEFAULT\"", "ADDRESTRAINT", "\"Yes\"", "CARDINALPOINT", "\"MIDDLE\"", "TRANSFORMSTIFFNESSFOROFFSETS", "\"No\""];
        for (var si = bottom; si <= top; si++)
        {
            var story = m.Stories[si].Name;
            var height = m.Stories[si].Height;
            // The opening heads below this story's top cut every wall of it; an opening as tall as the story is open to the top.
            var cuts = layout.Where(w => w.Opening is { } o && o * mm < height - ModelEdit.Tolerance).Select(w => Math.Round(w.Opening!.Value * mm, 9)).Distinct().OrderBy(h => h).ToList();
            var levels = new List<double> { 0 };
            levels.AddRange(cuts);
            levels.Add(height);
            void Panel(StackWall w, double lo, double hi)
            {
                var (a, b) = (Put(w.Ax, w.Ay), Put(w.Bx, w.By));
                var low = lo <= 0 ? 0 : height - lo;
                var flag = lo <= 0 ? 1 : 0;
                var high = height - hi;
                var corners = new[] { Point(a, low), Point(b, low), Point(b, high), Point(a, high) };
                var assign = m.AddWallPanel(corners.Select(p => p.Name).ToList(), [flag, flag, 0, 0], story, sections[w.Thickness]);
                assign.Extra = [Extra()];
                made.Add(assign.Label + "@" + story);
                if (flag == 1 && si == 1)
                    foreach (var p in corners.Take(2)) if (!supports.Contains(p.Name)) supports.Add(p.Name);
            }
            for (var band = 0; band + 1 < levels.Count; band++)
                foreach (var w in layout.Where(w => w.Opening is null)) Panel(w, levels[band], levels[band + 1]);
            foreach (var w in layout.Where(w => w.Opening is not null))
                for (var band = 0; band + 1 < levels.Count; band++)
                    if (levels[band] >= w.Opening!.Value * mm - ModelEdit.Tolerance) Panel(w, levels[band], levels[band + 1]);
        }
        foreach (var p in supports)
        {
            var assign = m.PointAssigns.Find(a => a.Point == p && a.Story == m.Base.Name);
            if (assign is null) m.PointAssigns.Add(assign = new PointAssign { Point = p, Story = m.Base.Name });
            assign.Restraint ??= "UX UY UZ";
        }
        var raw = m.Passthrough.Find(r => r.Heading == GroupDefs.Heading);
        if (raw is null) m.Passthrough.Add(raw = new RawSection { Heading = GroupDefs.Heading, After = "AREA ASSIGNS" });
        raw.Lines.Add($"  GROUP {E2kText.Quote(group)}");
        foreach (var w in made.Distinct())
        {
            var at = w.LastIndexOf('@');
            raw.Lines.Add($"  GROUP {E2kText.Quote(group)} AREA {E2kText.Quote(w[..at])} {E2kText.Quote(w[(at + 1)..])}");
        }
        return (group, pier, sections.Values.Distinct().ToList(), made);
    }

    /// <summary>The heading of the .e2k section that lists the pier and spandrel labels.</summary>
    public const string PierHeading = "PIER/SPANDREL NAMES";

    // A new pier label P<n>, n one more than the labels there are (ETABS 23.2: P1 there, the stacks took P2 to P17).
    private static string PierLabel(StructuralModel m)
    {
        var raw = m.Passthrough.Find(r => r.Heading == PierHeading);
        if (raw is null) m.Passthrough.Add(raw = new RawSection { Heading = PierHeading, After = "WALL PROPERTIES" });
        var piers = raw.Lines.Select(E2kText.Tokenize).Where(t => t.Count >= 2 && t[0] == "PIERNAME").Select(t => E2kText.Unquote(t[1])).ToHashSet();
        var n = piers.Count + 1;
        while (piers.Contains("P" + n)) n++;
        // After the last pier label, ahead of the spandrel labels, as ETABS lists them.
        var after = raw.Lines.FindLastIndex(l => E2kText.Tokenize(l) is { Count: >= 2 } t && t[0] == "PIERNAME");
        raw.Lines.Insert(after < 0 ? 0 : after + 1, "  " + E2kText.Line(["PIERNAME", E2kText.Quote("P" + n)]));
        return "P" + n;
    }

    // The wall section of that thickness (model units), else a new one ETABS names Wall<n>, n one more than the shell
    // sections there are (ETABS 23.2: Slab1, Plank1, Deck1 and Wall1 there, the stacks made Wall5, Wall6 and Wall7).
    private static string WallSection(StructuralModel m, double thickness)
    {
        var same = m.ShellSections.Find(s => s.IsWall && s.Thickness is { } t && Math.Abs(t - thickness) <= ModelEdit.Tolerance);
        if (same is not null) return same.Name;
        var material = m.Materials.Find(x => x.IsConcrete)?.Name ?? m.Materials.FirstOrDefault()?.Name ?? throw new ArgumentException("Define a concrete material first.");
        var n = m.ShellSections.Count + 1;
        while (m.ShellSections.Any(s => s.Name == "Wall" + n)) n++;
        m.AddWallSection("Wall" + n, material, thickness);
        return "Wall" + n;
    }

    /// <summary>Auto Draw Cladding: null walls (section None) round the outside of each story, from the level below up
    /// to the story, along the outer edges of its floors ("floors"), along its outside beams ("beams"), or between its
    /// outside columns ("columns"). With <paramref name="selected"/> (labels, or label@story), only those objects count.
    /// A panel already there is not made twice.</summary>
    public static List<string> Cladding(StructuralModel m, string use, IReadOnlyCollection<string>? selected)
    {
        use = use.ToLowerInvariant();
        if (use is not ("floors" or "beams" or "columns")) throw new ArgumentException("Cladding uses 'floors', 'beams' or 'columns'.");
        bool Picked(string label, string story) => selected is null || selected.Contains(label) || selected.Contains(label + "@" + story);
        var made = new List<string>();
        for (var si = 1; si < m.Stories.Count; si++)
        {
            var story = m.Stories[si].Name;
            var edges = new List<((double X, double Y) A, (double X, double Y) B)>();
            if (use == "floors")
            {
                var floors = Physical.Areas(m).Where(a => a.Story == story && a.Kind == AreaKind.Floor && Picked(a.Label, story)).ToList();
                var count = new Dictionary<(long, long, long, long), (int N, (double, double) A, (double, double) B)>();
                foreach (var f in floors)
                    for (var i = 0; i < f.Corners.Count; i++)
                    {
                        var (a, b) = ((f.Corners[i].X, f.Corners[i].Y), (f.Corners[(i + 1) % f.Corners.Count].X, f.Corners[(i + 1) % f.Corners.Count].Y));
                        var k = Key(a, b);
                        count[k] = count.TryGetValue(k, out var v) ? (v.N + 1, v.A, v.B) : (1, a, b);
                    }
                edges.AddRange(count.Values.Where(v => v.N == 1).Select(v => (v.A, v.B)));
            }
            else
            {
                var kind = use == "beams" ? LineKind.Beam : LineKind.Column;
                var frames = Physical.Frames(m).Where(f => f.Story == story && f.Kind == kind && Picked(f.Label, story)).ToList();
                var pts = frames.SelectMany(f => new[] { (f.I.X, f.I.Y), (f.J.X, f.J.Y) }).Distinct().ToList();
                var hull = Hull(pts);
                if (hull.Count < 3) continue;
                if (use == "columns")
                    for (var i = 0; i < hull.Count; i++) edges.Add((hull[i], hull[(i + 1) % hull.Count]));
                else
                    edges.AddRange(frames.Select(f => ((f.I.X, f.I.Y), (f.J.X, f.J.Y))).Where(e => OnHull(hull, e.Item1, e.Item2)));
            }
            foreach (var (a, b) in edges)
            {
                if (Math.Abs(a.X - b.X) <= ModelEdit.Tolerance && Math.Abs(a.Y - b.Y) <= ModelEdit.Tolerance) continue;
                if (WallThere(m, a, b, story)) continue; // never turn a real wall into a null one
                var w = m.AddWall(a.X, a.Y, b.X, b.Y, story, "None");
                made.Add(w.Label + "@" + story);
            }
        }
        return made;
    }

    private static bool WallThere(StructuralModel m, (double X, double Y) a, (double X, double Y) b, string story)
    {
        var k = Key(a, b);
        return Physical.Areas(m).Any(w => w.Story == story && w.Kind == AreaKind.Wall && w.Corners.Count == 4 &&
            Key((w.Corners[0].X, w.Corners[0].Y), (w.Corners[1].X, w.Corners[1].Y)) == k);
    }

    private static (long, long, long, long) Key((double X, double Y) a, (double X, double Y) b)
    {
        long R(double v) => (long)Math.Round(v / Math.Max(ModelEdit.Tolerance, 1e-9));
        var (p, q) = ((R(a.X), R(a.Y)), (R(b.X), R(b.Y)));
        return p.CompareTo(q) <= 0 ? (p.Item1, p.Item2, q.Item1, q.Item2) : (q.Item1, q.Item2, p.Item1, p.Item2);
    }

    /// <summary>The convex hull, anticlockwise, of the points (monotone chain).</summary>
    private static List<(double X, double Y)> Hull(List<(double X, double Y)> pts)
    {
        var p = pts.OrderBy(v => v.X).ThenBy(v => v.Y).ToList();
        if (p.Count < 3) return p;
        double Cross((double X, double Y) o, (double X, double Y) a, (double X, double Y) b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
        var h = new List<(double X, double Y)>();
        foreach (var v in p) { while (h.Count >= 2 && Cross(h[^2], h[^1], v) <= 1e-9) h.RemoveAt(h.Count - 1); h.Add(v); }
        var lower = h.Count + 1;
        for (var i = p.Count - 2; i >= 0; i--) { var v = p[i]; while (h.Count >= lower && Cross(h[^2], h[^1], v) <= 1e-9) h.RemoveAt(h.Count - 1); h.Add(v); }
        h.RemoveAt(h.Count - 1);
        return h;
    }

    /// <summary>Whether the segment lies along one of the hull's sides.</summary>
    private static bool OnHull(List<(double X, double Y)> hull, (double X, double Y) a, (double X, double Y) b)
    {
        for (var i = 0; i < hull.Count; i++)
        {
            var (p, q) = (hull[i], hull[(i + 1) % hull.Count]);
            var len = Math.Sqrt((q.X - p.X) * (q.X - p.X) + (q.Y - p.Y) * (q.Y - p.Y));
            if (len <= 0) continue;
            double Off((double X, double Y) v) => Math.Abs((q.X - p.X) * (v.Y - p.Y) - (q.Y - p.Y) * (v.X - p.X)) / len;
            if (Off(a) <= ModelEdit.Tolerance && Off(b) <= ModelEdit.Tolerance) return true;
        }
        return false;
    }
}
