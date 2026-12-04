using System.Globalization;

namespace CsiProMax.Model;

/// <summary>
/// SAP2000 26.3's File > New Model templates past Blank, Grid Only and Beam: 2D Trusses, 3D Trusses, 2D Frames, 3D Frames,
/// Wall, Flat Slab, Shells, Staircases and Storage Structures. Each builds its joints, frames, shells and restraints in
/// 3D (SAP2000 has no stories) and puts them into the model the way the .s2k reader does: the Z levels are Z grid lines
/// (Z1, Z2, ...), a joint between two levels sits below the one above it, and each member goes on the level of its top
/// end, so a template's model goes out to SAP2000 and comes back the same (Ahmed 2026-12-04: "the modelling itself and
/// going into the csi program should be complete").
/// The types and boxes are those CSI's SAP2000 help lists for each template form. The help does not draw the geometry,
/// so where a pattern (which way a diagonal runs, where the restraints go) is the usual one rather than one checked in
/// SAP2000, the code says so. Lengths are in metres, angles in degrees.
/// </summary>
public static class SapTemplates
{
    /// <summary>The template keys, as the new_model tool takes them.</summary>
    public static readonly string[] Kinds =
        ["sap_2d_trusses", "sap_3d_trusses", "sap_2d_frames", "sap_3d_frames", "sap_wall", "sap_flat_slab", "sap_shells", "sap_staircases", "sap_storage"];

    /// <summary>Each template's types, as its form's type list has them.</summary>
    public static readonly Dictionary<string, string[]> Types = new()
    {
        ["sap_2d_trusses"] = ["Sloped Truss", "Vertical Truss", "Pratt Truss"],
        ["sap_3d_trusses"] = ["Roof Truss", "Transmission Tower 1", "Transmission Tower 2", "Transmission Tower 3", "Transmission Tower 4"],
        ["sap_2d_frames"] = ["Portal", "Braced (Concentric)", "Braced (Eccentric)"],
        ["sap_3d_frames"] = ["Open Frame Building", "Perimeter Frame Building", "Beam-Slab Building", "Flat Plate Building"],
        ["sap_wall"] = ["Shear Wall"],
        ["sap_flat_slab"] = ["Slab"],
        ["sap_shells"] = ["Cylinder", "Barrel Shell", "Multi-Bay Cylindrical Shell", "Hyperbolic Paraboloid", "Partial Sphere", "Spherical Dome", "Parabolic Dome"],
        ["sap_staircases"] = ["Staircase 1", "Staircase 2", "Spiral Staircase"],
        ["sap_storage"] = ["Water Tower Type 1", "Water Tower Type 2", "Circular Silo"],
    };

    /// <summary>What the template form holds: its type, its boxes by key (lengths in m, angles in degrees), its section
    /// lists by key (chords, braces, beams, columns, areas), the Restraints and Gridlines boxes, and for Storage
    /// Structures the Elevation/Diameter rows, for transmission towers the Elevation/Width rows.</summary>
    public sealed class Form
    {
        public string Kind { get; set; } = "";
        public string Type { get; set; } = "";
        public string Title { get; set; } = "Model";
        public Dictionary<string, double> Values { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> Sections { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public bool Restraints { get; set; } = true;
        public bool Gridlines { get; set; } = true;
        public List<(double Elevation, double Size)> Profile { get; set; } = [];

        internal double N(string key, double fallback) => Values.TryGetValue(key, out var v) && double.IsFinite(v) ? v : fallback;
        internal int Count(string key, int fallback, int least = 1)
        {
            var v = N(key, fallback);
            if (Math.Abs(v - Math.Round(v)) > 1e-9 || v < least) throw new ArgumentException($"{Label(key)} is a whole number, {least} or more.");
            return (int)Math.Round(v);
        }
        internal double Len(string key, double fallback)
        {
            var v = N(key, fallback);
            if (!(v > 0)) throw new ArgumentException($"{Label(key)} must be above 0.");
            return v;
        }
        private static string Label(string key) => char.ToUpperInvariant(key[0]) + key[1..].Replace('_', ' ');
    }

    public static StructuralModel Build(Form f)
    {
        var kind = Kinds.FirstOrDefault(k => k.Equals(f.Kind, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException($"The SAP2000 template is one of {string.Join(", ", Kinds)}, not '{f.Kind}'.");
        var types = Types[kind];
        var type = types.FirstOrDefault(t => t.Equals(f.Type, StringComparison.OrdinalIgnoreCase)) ?? (string.IsNullOrWhiteSpace(f.Type) ? types[0]
            : throw new ArgumentException($"The {kind[4..].Replace('_', ' ')} type is one of {string.Join(", ", types)}, not '{f.Type}'."));
        var m = ModelEdit.New(string.IsNullOrWhiteSpace(f.Title) ? "Model" : f.Title.Trim());
        m.Target = "sap2000";
        var g = new Geo();
        string Sec(string key, string fallback, bool shell)
        {
            var name = f.Sections.TryGetValue(key, out var s) && !string.IsNullOrWhiteSpace(s) && !s.Equals("Default", StringComparison.OrdinalIgnoreCase) ? s.Trim() : fallback;
            if (shell ? !m.ShellSections.Exists(x => x.Name == name) : !m.FrameSections.Exists(x => x.Name == name))
                throw new ArgumentException($"The model has no {(shell ? "area" : "frame")} section '{name}'.");
            return name;
        }
        switch (kind)
        {
            case "sap_2d_trusses": Truss2D(g, f, type, Sec("chords", "SteelBm", false), Sec("braces", "SteelCol", false)); break;
            case "sap_3d_trusses": Truss3D(g, f, type, Sec("chords", "SteelCol", false), Sec("braces", "SteelBm", false)); break;
            case "sap_2d_frames": Frame2D(g, f, type, Sec("beams", "SteelBm", false), Sec("columns", "SteelCol", false), type == "Portal" ? "" : Sec("braces", "SteelBm", false)); break;
            case "sap_3d_frames":
                Frame3D(g, f, type, type == "Flat Plate Building" ? "" : Sec("beams", "SteelBm", false), Sec("columns", "SteelCol", false),
                    type is "Beam-Slab Building" or "Flat Plate Building" ? Sec("areas", "Slab1", true) : ""); break;
            case "sap_wall": Wall(g, f, Sec("areas", "Wall1", true)); break;
            case "sap_flat_slab": FlatSlab(g, f, Sec("areas", "Slab1", true)); break;
            case "sap_shells": Shells(g, f, type, Sec("areas", "Slab1", true), type == "Hyperbolic Paraboloid" ? Sec("columns", "SteelCol", false) : ""); break;
            case "sap_staircases": Stairs(g, f, type, Sec("areas", "Slab1", true)); break;
            case "sap_storage": Storage(g, f, type, Sec("areas", "Wall1", true)); break;
        }
        if (!f.Restraints) g.Restraints.Clear();
        g.Into(m, f.Gridlines);
        return m;
    }

    // ---- 2D Trusses (in the X-Z plane) ----

    private static void Truss2D(Geo g, Form f, string type, string chords, string braces)
    {
        if (type == "Pratt Truss")
        {
            // Two spans (L1 with N1 divisions, L2 with N2), the top chord straight between H1 at the left end, H2 over
            // the middle support line and H3 at the right end; the bottom chord level; Pratt diagonals slope down toward
            // the line between the spans, verticals at every division.
            double l1 = f.Len("l1", 12), l2 = f.Len("l2", 12), h1 = f.Len("h1", 2), h2 = f.Len("h2", 3), h3 = f.Len("h3", 2);
            int n1 = f.Count("n1", 4), n2 = f.Count("n2", 4);
            var xs = new List<double>(); var hs = new List<double>();
            for (var k = 0; k <= n1; k++) { xs.Add(l1 * k / n1); hs.Add(h1 + (h2 - h1) * k / n1); }
            for (var k = 1; k <= n2; k++) { xs.Add(l1 + l2 * k / n2); hs.Add(h2 + (h3 - h2) * k / n2); }
            // In each span the diagonals slope down toward the span's middle (a Pratt truss's tension diagonals).
            Chorded(g, xs, hs, chords, braces, k => xs[k] < l1 - 1e-9 ? xs[k] + 1e-9 < l1 / 2 : xs[k] + 1e-9 < l1 + l2 / 2, true);
            return;
        }
        int n = f.Count("divisions", 6);
        double len = f.Len("division_length", 2), h = f.Len("height", 2);
        var at = Enumerable.Range(0, n + 1).Select(k => k * len).ToList();
        if (type == "Sloped Truss")
        {
            // A gable truss: the bottom chord level, the top chord rising from both ends to the height at mid span,
            // verticals at the inner divisions, the diagonals running from the top down toward the supports' sides.
            var span = n * len;
            var hs = at.Select(x => h * (1 - Math.Abs(2 * x / span - 1))).ToList();
            Chorded(g, at, hs, chords, braces, k => at[k] + 1e-9 < span / 2, false);
            return;
        }
        // Vertical Truss: chords both level, verticals at every division (the ends too), the diagonals alternating.
        Chorded(g, at, at.Select(_ => h).ToList(), chords, braces, k => k % 2 == 0, true);
    }

    /// <summary>A planar truss along X: bottom chord at z 0, top chord at z = heights; down(k) picks, for division k
    /// (between node k and k + 1), whether the diagonal runs from the top at k down to the bottom at k + 1.</summary>
    private static void Chorded(Geo g, List<double> xs, List<double> heights, string chords, string braces, Func<int, bool> down, bool endPosts)
    {
        var bot = xs.Select(x => g.J(x, 0, 0)).ToList();
        var top = xs.Select((x, k) => heights[k] > 1e-9 ? g.J(x, 0, heights[k]) : bot[k]).ToList();
        for (var k = 0; k + 1 < xs.Count; k++)
        {
            g.F(bot[k], bot[k + 1], chords);
            g.F(top[k], top[k + 1], chords);
            var (a, b) = down(k) ? (top[k], bot[k + 1]) : (bot[k], top[k + 1]);
            if (a != b) g.F(a, b, braces, pinned: true);
        }
        for (var k = 0; k < xs.Count; k++)
            if (top[k] != bot[k] && (endPosts || k > 0 && k + 1 < xs.Count)) g.F(bot[k], top[k], braces, pinned: true);
        g.Pin(bot[0]); g.Pin(bot[^1]);
        g.GridX(xs);
    }

    // ---- 3D Trusses ----

    private static void Truss3D(Geo g, Form f, string type, string chords, string braces)
    {
        if (type == "Roof Truss")
        {
            // A two-layer space truss: the top layer on every division line of every bay at the height, the bottom
            // layer at the middle of each division, each bottom joint braced up to the four top joints around it; the
            // supports at the bays' corners under the top layer.
            int bx = f.Count("bays_x", 2), by = f.Count("bays_y", 2), dx = f.Count("divisions_x", 4), dy = f.Count("divisions_y", 4);
            double lx = f.Len("span_x", 12), ly = f.Len("span_y", 12), h = f.Len("height", 1.5);
            int nx = bx * dx, ny = by * dy; double sx = lx / dx, sy = ly / dy;
            var top = new int[nx + 1, ny + 1];
            for (var i = 0; i <= nx; i++) for (var j = 0; j <= ny; j++) top[i, j] = g.J(i * sx, j * sy, h);
            var bot = new int[nx, ny];
            for (var i = 0; i < nx; i++) for (var j = 0; j < ny; j++) bot[i, j] = g.J((i + 0.5) * sx, (j + 0.5) * sy, 0);
            for (var i = 0; i <= nx; i++) for (var j = 0; j <= ny; j++)
            {
                if (i < nx) g.F(top[i, j], top[i + 1, j], chords);
                if (j < ny) g.F(top[i, j], top[i, j + 1], chords);
            }
            for (var i = 0; i < nx; i++) for (var j = 0; j < ny; j++)
            {
                if (i + 1 < nx) g.F(bot[i, j], bot[i + 1, j], chords);
                if (j + 1 < ny) g.F(bot[i, j], bot[i, j + 1], chords);
                foreach (var t in new[] { top[i, j], top[i + 1, j], top[i, j + 1], top[i + 1, j + 1] }) g.F(bot[i, j], t, braces, pinned: true);
            }
            for (var i = 0; i <= bx; i++) for (var j = 0; j <= by; j++) g.Pin(top[i * dx, j * dy]);
            g.GridX(Enumerable.Range(0, bx + 1).Select(i => i * lx)); g.GridY(Enumerable.Range(0, by + 1).Select(j => j * ly));
            return;
        }
        // Transmission Tower 1 to 4: a square lattice tower, centred on the origin, through the Elevation/Width rows
        // (the base first). Four legs (chords); a horizontal ring at each row; each face braced: 1 X bracing,
        // 2 K bracing (to the middle of the ring above), 3 single diagonals turning round the tower, 4 X bracing with
        // a mid-height ring. The help names the types only; these four patterns are the usual tower patterns.
        var rows = f.Profile.Count > 0 ? f.Profile.OrderBy(p => p.Elevation).ToList() : [(0, 8), (10, 5), (20, 3), (30, 2)];
        if (rows.Count < 2) throw new ArgumentException("A tower needs two Elevation/Width rows or more.");
        for (var r = 0; r < rows.Count; r++)
        {
            if (!(rows[r].Size > 0)) throw new ArgumentException("Each width must be above 0.");
            if (r > 0 && !(rows[r].Elevation > rows[r - 1].Elevation + 1e-9)) throw new ArgumentException("The elevations rise from row to row.");
        }
        var pattern = type[^1] - '0';
        int[] Ring(double z, double w) => [g.J(-w / 2, -w / 2, z), g.J(w / 2, -w / 2, z), g.J(w / 2, w / 2, z), g.J(-w / 2, w / 2, z)];
        void Hoop(int[] ring) { for (var c = 0; c < 4; c++) g.F(ring[c], ring[(c + 1) % 4], braces, pinned: true); }
        var low = Ring(rows[0].Elevation, rows[0].Size);
        foreach (var j in low) g.Pin(j);
        Hoop(low);
        for (var r = 1; r < rows.Count; r++)
        {
            var up = Ring(rows[r].Elevation, rows[r].Size);
            if (pattern == 4)
            {
                double zm = (rows[r - 1].Elevation + rows[r].Elevation) / 2, wm = (rows[r - 1].Size + rows[r].Size) / 2;
                var mid = Ring(zm, wm);
                for (var c = 0; c < 4; c++) { g.F(low[c], mid[c], chords); g.F(mid[c], up[c], chords); }
                Hoop(mid);
                for (var c = 0; c < 4; c++) { var d = (c + 1) % 4; Cross(low[c], low[d], mid[c], mid[d]); Cross(mid[c], mid[d], up[c], up[d]); }
            }
            else
            {
                for (var c = 0; c < 4; c++) g.F(low[c], up[c], chords);
                for (var c = 0; c < 4; c++)
                {
                    var d = (c + 1) % 4;
                    if (pattern == 1) Cross(low[c], low[d], up[c], up[d]);
                    else if (pattern == 2)
                    {
                        var a = g.Point(up[c]); var b = g.Point(up[d]);
                        var m = g.J((a.X + b.X) / 2, (a.Y + b.Y) / 2, a.Z);
                        g.Split(up[c], up[d], m);
                        g.F(low[c], m, braces, pinned: true); g.F(low[d], m, braces, pinned: true);
                    }
                    else g.F(r % 2 == 1 ? low[c] : low[d], r % 2 == 1 ? up[d] : up[c], braces, pinned: true);
                }
            }
            Hoop(up);
            low = up;
        }
        g.Levels.AddRange(rows.Select(r => r.Elevation));

        void Cross(int a, int b, int c, int d) { g.F(a, d, braces, pinned: true); g.F(b, c, braces, pinned: true); }
    }

    // ---- 2D Frames (in the X-Z plane) ----

    private static void Frame2D(Geo g, Form f, string type, string beams, string columns, string braces)
    {
        int stories = f.Count("stories", 3), bays = f.Count("bays", 3);
        double h = f.Len("story_height", 3), w = f.Len("bay_width", 6), gap = f.N("gap_width", 1);
        if (type == "Braced (Eccentric)" && !(gap >= 0 && gap < w)) throw new ArgumentException("The gap width is 0 or more and less than the bay width.");
        var at = new int[bays + 1, stories + 1];
        for (var i = 0; i <= bays; i++) for (var s = 0; s <= stories; s++) at[i, s] = g.J(i * w, 0, s * h);
        for (var s = 1; s <= stories; s++)
        {
            for (var i = 0; i <= bays; i++) g.F(at[i, s - 1], at[i, s], columns);
            for (var i = 0; i < bays; i++)
            {
                if (type == "Portal") { g.F(at[i, s], at[i + 1, s], beams); continue; }
                // Chevron braces from the bay's bottom corners up to the beam: to its middle, or either side of the gap
                // (as the Engine's ETABS 2D frame template draws them).
                double half = type == "Braced (Eccentric)" ? gap / 2 : 0, mid = (i + 0.5) * w;
                int l = g.J(mid - half, 0, s * h), r = half > 1e-9 ? g.J(mid + half, 0, s * h) : l;
                g.F(at[i, s], l, beams); if (r != l) g.F(l, r, beams); g.F(r, at[i + 1, s], beams);
                g.F(at[i, s - 1], l, braces, pinned: true); g.F(at[i + 1, s - 1], r, braces, pinned: true);
            }
        }
        for (var i = 0; i <= bays; i++) g.Fix(at[i, 0]);
        g.GridX(Enumerable.Range(0, bays + 1).Select(i => i * w));
        g.Levels.AddRange(Enumerable.Range(0, stories + 1).Select(s => s * h));
    }

    // ---- 3D Frames ----

    private static void Frame3D(Geo g, Form f, string type, string beams, string columns, string areas)
    {
        int stories = f.Count("stories", 3), bx = f.Count("bays_x", 3), by = f.Count("bays_y", 3);
        double h = f.Len("story_height", 3), wx = f.Len("bay_width_x", 6), wy = f.Len("bay_width_y", 6);
        bool slabs = areas.Length > 0;
        int dx = slabs ? f.Count("divisions_x", 4) : 1, dy = slabs ? f.Count("divisions_y", 4) : 1;
        bool perimeter = type == "Perimeter Frame Building";
        bool Edge(int i, int j) => i == 0 || j == 0 || i == bx || j == by;
        for (var s = 1; s <= stories; s++)
        {
            double z0 = (s - 1) * h, z = s * h;
            for (var i = 0; i <= bx; i++) for (var j = 0; j <= by; j++)
                if (!perimeter || Edge(i, j)) g.F(g.J(i * wx, j * wy, z0), g.J(i * wx, j * wy, z), columns);
            if (beams.Length > 0)
            {
                // Beams on every grid line (perimeter: the outer ones), split where the slab mesh meets them.
                for (var j = 0; j <= by; j++) if (!perimeter || j == 0 || j == by)
                    for (var i = 0; i < bx; i++) for (var k = 0; k < dx; k++) g.F(g.J((i + (double)k / dx) * wx, j * wy, z), g.J((i + (k + 1.0) / dx) * wx, j * wy, z), beams);
                for (var i = 0; i <= bx; i++) if (!perimeter || i == 0 || i == bx)
                    for (var j = 0; j < by; j++) for (var k = 0; k < dy; k++) g.F(g.J(i * wx, (j + (double)k / dy) * wy, z), g.J(i * wx, (j + (k + 1.0) / dy) * wy, z), beams);
            }
            if (slabs)
                for (var i = 0; i < bx * dx; i++) for (var j = 0; j < by * dy; j++)
                {
                    double x0 = i * wx / dx, x1 = (i + 1) * wx / dx, y0 = j * wy / dy, y1 = (j + 1) * wy / dy;
                    g.A([g.J(x0, y0, z), g.J(x1, y0, z), g.J(x1, y1, z), g.J(x0, y1, z)], areas);
                }
        }
        for (var i = 0; i <= bx; i++) for (var j = 0; j <= by; j++) if (!perimeter || Edge(i, j)) g.Fix(g.J(i * wx, j * wy, 0));
        g.GridX(Enumerable.Range(0, bx + 1).Select(i => i * wx)); g.GridY(Enumerable.Range(0, by + 1).Select(j => j * wy));
        g.Levels.AddRange(Enumerable.Range(0, stories + 1).Select(s => s * h));
    }

    // ---- Wall (X-Z plane) and Flat Slab (X-Y plane) ----

    private static void Wall(Geo g, Form f, string areas)
    {
        int nx = f.Count("divisions_x", 4), nz = f.Count("divisions_z", 4);
        double wx = f.Len("width_x", 1), wz = f.Len("width_z", 1);
        for (var i = 0; i < nx; i++) for (var k = 0; k < nz; k++)
            g.A([g.J(i * wx, 0, k * wz), g.J((i + 1) * wx, 0, k * wz), g.J((i + 1) * wx, 0, (k + 1) * wz), g.J(i * wx, 0, (k + 1) * wz)], areas);
        for (var i = 0; i <= nx; i++) g.Fix(g.J(i * wx, 0, 0));
        g.GridX(Enumerable.Range(0, nx + 1).Select(i => i * wx));
        g.Levels.AddRange(Enumerable.Range(0, nz + 1).Select(k => k * wz));
    }

    private static void FlatSlab(Geo g, Form f, string areas)
    {
        // Each division (a span between column lines) split into a column strip, the middle strip and a column strip,
        // so the strips have shell edges along them; pinned at the column lines' crossings.
        int nx = f.Count("divisions_x", 3), ny = f.Count("divisions_y", 3);
        double wx = f.Len("width_x", 6), wy = f.Len("width_y", 6), mx = f.N("middle_strip_x", 3), my = f.N("middle_strip_y", 3);
        if (!(mx >= 0 && mx < wx) || !(my >= 0 && my < wy)) throw new ArgumentException("A middle strip is 0 or more and narrower than its division.");
        static List<double> Lines(int n, double w, double mid)
        {
            var o = new List<double>();
            for (var i = 0; i < n; i++)
            {
                o.Add(i * w);
                if (mid > 1e-9) { o.Add(i * w + (w - mid) / 2); o.Add(i * w + (w + mid) / 2); }
            }
            o.Add(n * w);
            return o;
        }
        var xs = Lines(nx, wx, mx); var ys = Lines(ny, wy, my);
        for (var i = 0; i + 1 < xs.Count; i++) for (var j = 0; j + 1 < ys.Count; j++)
            g.A([g.J(xs[i], ys[j], 0), g.J(xs[i + 1], ys[j], 0), g.J(xs[i + 1], ys[j + 1], 0), g.J(xs[i], ys[j + 1], 0)], areas);
        for (var i = 0; i <= nx; i++) for (var j = 0; j <= ny; j++) g.Pin(g.J(i * wx, j * wy, 0));
        g.GridX(Enumerable.Range(0, nx + 1).Select(i => i * wx)); g.GridY(Enumerable.Range(0, ny + 1).Select(j => j * wy));
    }

    // ---- Shells ----

    private static void Shells(Geo g, Form f, string type, string areas, string columns)
    {
        const double D = Math.PI / 180;
        switch (type)
        {
            case "Cylinder":
            {
                double h = f.Len("height", 10), r = f.Len("radius", 5); int nz = f.Count("divisions_z", 8), na = f.Count("divisions_angular", 16, 3);
                Revolve(g, Enumerable.Range(0, nz + 1).Select(k => (r, h * k / nz)).ToList(), 0, 360, na, areas);
                break;
            }
            case "Barrel Shell":
            case "Multi-Bay Cylindrical Shell":
            {
                // The barrel runs along X; its arc, in the Y-Z plane, rolls down the angle T from the crown each side to
                // its edges at z 0; more bays sit side by side along Y. Pinned along the edges.
                double l = f.Len("length", 12), t = f.Len("roll_down_angle", 40), r = f.Len("radius", 8);
                int nl = f.Count("divisions_axial", 8), na = f.Count("divisions_angular", 8), bays = type == "Barrel Shell" ? 1 : f.Count("bays_y", 3);
                if (t > 90) throw new ArgumentException("The roll down angle is 90 or less.");
                double half = r * Math.Sin(t * D), rise = r * Math.Cos(t * D);
                for (var b = 0; b < bays; b++)
                {
                    double cy = half + b * 2 * half;
                    var arc = Enumerable.Range(0, na + 1).Select(k => { var a = (-t + 2 * t * k / na) * D; return (Y: cy + r * Math.Sin(a), Z: r * Math.Cos(a) - rise); }).ToList();
                    for (var i = 0; i < nl; i++) for (var k = 0; k < na; k++)
                        g.A([g.J(l * i / nl, arc[k].Y, arc[k].Z), g.J(l * (i + 1) / nl, arc[k].Y, arc[k].Z), g.J(l * (i + 1) / nl, arc[k + 1].Y, arc[k + 1].Z), g.J(l * i / nl, arc[k + 1].Y, arc[k + 1].Z)], areas);
                    for (var i = 0; i <= nl; i++) { g.Pin(g.J(l * i / nl, arc[0].Y, 0)); g.Pin(g.J(l * i / nl, arc[^1].Y, 0)); }
                }
                break;
            }
            case "Hyperbolic Paraboloid":
            {
                // z = H1 at two opposite corners and H2 at the other two, straight along every line parallel to an
                // edge; a column from z 0 up to each corner, fixed at its foot.
                double lx = f.Len("span_x", 10), ly = f.Len("span_y", 10), h1 = f.Len("h1", 3), h2 = f.Len("h2", 5);
                int nx = f.Count("divisions_x", 8), ny = f.Count("divisions_y", 8);
                double Z(double u, double v) => h1 + (h2 - h1) * (u + v - 2 * u * v);
                for (var i = 0; i < nx; i++) for (var j = 0; j < ny; j++)
                {
                    double u0 = (double)i / nx, u1 = (i + 1.0) / nx, v0 = (double)j / ny, v1 = (j + 1.0) / ny;
                    g.A([g.J(u0 * lx, v0 * ly, Z(u0, v0)), g.J(u1 * lx, v0 * ly, Z(u1, v0)), g.J(u1 * lx, v1 * ly, Z(u1, v1)), g.J(u0 * lx, v1 * ly, Z(u0, v1))], areas);
                }
                foreach (var (u, v) in new[] { (0.0, 0.0), (1.0, 0.0), (1.0, 1.0), (0.0, 1.0) })
                {
                    var foot = g.J(u * lx, v * ly, 0);
                    g.F(foot, g.J(u * lx, v * ly, Z(u, v)), columns);
                    g.Fix(foot);
                }
                g.GridX([0, lx]); g.GridY([0, ly]);
                break;
            }
            case "Partial Sphere":
            {
                // Ty from the Z axis (0 at the top), Tz from X counter-clockwise; the centre at the origin.
                double ty1 = f.N("ty1", 30), ty2 = f.N("ty2", 90), tz1 = f.N("tz1", 0), tz2 = f.N("tz2", 180), r = f.Len("radius", 8);
                int na = f.Count("divisions_angular", 12), nz = f.Count("divisions_z", 6);
                if (!(ty1 >= 0 && ty2 > ty1 && ty2 <= 180)) throw new ArgumentException("The start and end angles from Z are 0 to 180, the end above the start.");
                if (!(tz2 > tz1 && tz2 - tz1 <= 360)) throw new ArgumentException("The end angle from X is above the start, by 360 or less.");
                var profile = Enumerable.Range(0, nz + 1).Select(k => { var a = (ty1 + (ty2 - ty1) * k / nz) * D; return (r * Math.Sin(a), r * Math.Cos(a)); }).Reverse().ToList();
                Revolve(g, profile, tz1, tz2, na, areas);
                break;
            }
            case "Spherical Dome":
            {
                // The crown on the Z axis; the dome rolls down T from the crown to its edge at z 0.
                double r = f.Len("radius", 10), t = f.Len("roll_down_angle", 60); int na = f.Count("divisions_angular", 16, 3), nz = f.Count("divisions_z", 6);
                if (t > 180) throw new ArgumentException("The roll down angle is 180 or less.");
                var drop = r * Math.Cos(t * D);
                Revolve(g, Enumerable.Range(0, nz + 1).Select(k => { var a = t * D * (nz - k) / nz; return (r * Math.Sin(a), r * Math.Cos(a) - drop); }).ToList(), 0, 360, na, areas);
                break;
            }
            case "Parabolic Dome":
            {
                // The curve C.z = x² turned about Z between Start X and End X, so the dome stands with its edge at
                // End X on z 0 and rises toward the axis.
                double x1 = f.N("start_x", 0), x2 = f.Len("end_x", 10), tz1 = f.N("tz1", 0), tz2 = f.N("tz2", 360), c = f.Len("c", 10);
                int na = f.Count("divisions_angular", 16, 3), nz = f.Count("divisions_z", 6);
                if (!(x1 >= 0 && x1 < x2)) throw new ArgumentException("Start X is 0 or more and below End X.");
                if (!(tz2 > tz1 && tz2 - tz1 <= 360)) throw new ArgumentException("The end angle is above the start, by 360 or less.");
                Revolve(g, Enumerable.Range(0, nz + 1).Select(k => { var x = x2 - (x2 - x1) * k / nz; return (x, (x2 * x2 - x * x) / c); }).ToList(), tz1, tz2, na, areas);
                break;
            }
        }
    }

    /// <summary>Shells of a surface turned about Z: the profile (radius, z) from its supported end (pinned) onward,
    /// swept from angle a1 to a2 in n steps. A profile point on the axis makes triangles there.</summary>
    private static void Revolve(Geo g, List<(double R, double Z)> profile, double a1, double a2, int n, string areas)
    {
        var full = Math.Abs(a2 - a1 - 360) < 1e-9;
        int Pt(int k, int s)
        {
            var (r, z) = profile[k];
            if (r < 1e-9) return g.J(0, 0, z);
            var a = (a1 + (a2 - a1) * (full ? s % n : s) / n) * Math.PI / 180;
            return g.J(r * Math.Cos(a), r * Math.Sin(a), z);
        }
        for (var k = 0; k + 1 < profile.Count; k++)
            for (var s = 0; s < n; s++)
                g.A([Pt(k, s), Pt(k, s + 1), Pt(k + 1, s + 1), Pt(k + 1, s)], areas);
        for (var s = 0; s <= (full ? n - 1 : n); s++) g.Pin(Pt(0, s));
        g.Levels.AddRange(profile.Select(p => p.Z));
    }

    // ---- Staircases ----

    private static void Stairs(Geo g, Form f, string type, string areas)
    {
        if (type == "Spiral Staircase")
        {
            // A helicoid: from T1 to T2 about Z, between the inner and outer radius, rising the total height; pinned
            // along its bottom edge.
            double t1 = f.N("t1", 0), t2 = f.N("t2", 270), ri = f.N("inner_radius", 0.5), ro = f.Len("outer_radius", 2), rise = f.N("total_height", 3.5);
            int na = f.Count("divisions_angular", 12), nr = f.Count("divisions_radial", 2);
            if (!(t2 > t1)) throw new ArgumentException("The end angle T2 is above the start angle T1.");
            if (!(ri >= 0 && ri < ro)) throw new ArgumentException("The inner radius is 0 or more and below the outer radius.");
            if (Math.Abs(rise) < 1e-9) throw new ArgumentException("The total height is not 0.");
            int Pt(int a, int r)
            {
                var ang = (t1 + (t2 - t1) * a / na) * Math.PI / 180; var rad = ri + (ro - ri) * r / nr;
                return g.J(rad * Math.Cos(ang), rad * Math.Sin(ang), rise * a / na);
            }
            for (var a = 0; a < na; a++) for (var r = 0; r < nr; r++) g.A([Pt(a, r), Pt(a, r + 1), Pt(a + 1, r + 1), Pt(a + 1, r)], areas);
            for (var r = 0; r <= nr; r++) g.Pin(Pt(0, r));
            return;
        }
        // Staircase 1: one flight a story, the flights turning back each story (the next one beside it). Staircase 2:
        // two flights a story, along +X in the -Y lane up to a half landing at +X, then back along -X in the +Y lane. The landings at the floor
        // levels reach Left Level Width toward -X; the half landings Right Level Width toward +X. Story Height can be
        // negative (the stair goes down). Every flight and landing is meshed at Max Mesh Spacing or finer; the first
        // landing's outer edge is pinned.
        int n = f.Count("stories", 2);
        double h = f.N("story_height", 3), left = f.N("left_width", 1.5), run = f.Len("stair_length", 3), right = f.N("right_width", 1.5),
            gap = f.N("opening", 0.2), w1 = f.Len("width_1", 1.2), w2 = f.Len("width_2", 1.2), mesh = f.Len("max_mesh", 0.5);
        if (Math.Abs(h) < 1e-9) throw new ArgumentException("The story height is not 0.");
        if (left < 0 || right < 0 || gap < 0) throw new ArgumentException("The level widths and the opening are 0 or more.");
        double ya0 = -gap / 2 - w1, ya1 = -gap / 2, yb0 = gap / 2, yb1 = gap / 2 + w2;
        for (var s = 0; s < n; s++)
        {
            double z0 = s * h, z1 = (s + 1) * h;
            if (type == "Staircase 1")
            {
                // Even stories go up along +X in the -Y lane to the landing at +X; odd ones come back along -X in the
                // +Y lane to the landing at -X.
                if (s == 0 && left > 1e-9) Plate(g, -left, ya0, 0, yb1, z0, mesh, areas);
                if (s % 2 == 0)
                {
                    Flight(g, 0, ya0, z0, run, ya1, z1, mesh, areas);
                    if (right > 1e-9) Plate(g, run, ya0, run + right, yb1, z1, mesh, areas);
                }
                else
                {
                    Flight(g, run, yb0, z0, 0, yb1, z1, mesh, areas);
                    if (left > 1e-9) Plate(g, -left, ya0, 0, yb1, z1, mesh, areas);
                }
            }
            else
            {
                double zm = (z0 + z1) / 2;
                if (left > 1e-9 && s == 0) Plate(g, -left, ya0, 0, yb1, z0, mesh, areas);
                Flight(g, 0, ya0, z0, run, ya1, zm, mesh, areas);
                if (right > 1e-9) Plate(g, run, ya0, run + right, yb1, zm, mesh, areas);
                Flight(g, run, yb0, zm, 0, yb1, z1, mesh, areas);
                if (left > 1e-9) Plate(g, -left, ya0, 0, yb1, z1, mesh, areas);
            }
        }
        var edge = left > 1e-9 ? -left : 0;
        foreach (var y in Steps(ya0, yb1, mesh)) g.Pin(g.J(edge, y, 0));
        g.Levels.AddRange(Enumerable.Range(0, n + 1).Select(s => s * h));
    }

    /// <summary>A sloped flight from (x0, y0) at z0 to (x1, y1) at z1, its slope along X, meshed.</summary>
    private static void Flight(Geo g, double x0, double y0, double z0, double x1, double y1, double z1, double mesh, string areas)
    {
        var len = Math.Sqrt((x1 - x0) * (x1 - x0) + (z1 - z0) * (z1 - z0));
        int nu = Math.Max(1, (int)Math.Ceiling(len / mesh - 1e-9));
        var vs = Steps(y0, y1, mesh);
        for (var i = 0; i < nu; i++) for (var j = 0; j + 1 < vs.Count; j++)
        {
            double xa = x0 + (x1 - x0) * i / nu, xb = x0 + (x1 - x0) * (i + 1) / nu, za = z0 + (z1 - z0) * i / nu, zb = z0 + (z1 - z0) * (i + 1) / nu;
            g.A([g.J(xa, vs[j], za), g.J(xb, vs[j], zb), g.J(xb, vs[j + 1], zb), g.J(xa, vs[j + 1], za)], areas);
        }
    }

    /// <summary>A level plate from (x0, y0) to (x1, y1) at z, meshed.</summary>
    private static void Plate(Geo g, double x0, double y0, double x1, double y1, double z, double mesh, string areas)
    {
        var xs = Steps(x0, x1, mesh); var ys = Steps(y0, y1, mesh);
        for (var i = 0; i + 1 < xs.Count; i++) for (var j = 0; j + 1 < ys.Count; j++)
            g.A([g.J(xs[i], ys[j], z), g.J(xs[i + 1], ys[j], z), g.J(xs[i + 1], ys[j + 1], z), g.J(xs[i], ys[j + 1], z)], areas);
    }

    private static List<double> Steps(double a, double b, double max)
    {
        int n = Math.Max(1, (int)Math.Ceiling(Math.Abs(b - a) / max - 1e-9));
        return Enumerable.Range(0, n + 1).Select(k => a + (b - a) * k / n).ToList();
    }

    // ---- Storage Structures ----

    private static void Storage(Geo g, Form f, string type, string areas)
    {
        // A shell turned about Z through the Elevation/Diameter rows (the lowest first), each stretch between two rows
        // meshed at Max Spacing, Surface Z or finer; pinned round the lowest ring. The rows SAP2000 fills in are not
        // in its help, so the Engine's own rows stand in until they are read from SAP2000.
        var rows = f.Profile.Count > 0 ? f.Profile.OrderBy(p => p.Elevation).ToList() : type switch
        {
            "Water Tower Type 1" => [(0, 3), (20, 3), (23, 10), (29, 10), (30, 0)],
            "Water Tower Type 2" => [(0, 8), (4, 3), (20, 3), (23, 10), (29, 10), (30, 0)],
            _ => [(0, 0.6), (4, 8), (24, 8), (25, 0)],
        };
        if (rows.Count < 2) throw new ArgumentException("Give two Elevation/Diameter rows or more.");
        for (var r = 0; r < rows.Count; r++)
        {
            if (rows[r].Size < 0) throw new ArgumentException("A diameter is 0 or more.");
            if (r > 0 && !(rows[r].Elevation > rows[r - 1].Elevation + 1e-9)) throw new ArgumentException("The elevations rise from row to row.");
        }
        int na = f.Count("divisions_angular", 16, 3); double max = f.Len("max_spacing_z", 2);
        var profile = new List<(double R, double Z)> { (rows[0].Size / 2, rows[0].Elevation) };
        for (var r = 1; r < rows.Count; r++)
        {
            var (z0, d0) = rows[r - 1]; var (z1, d1) = rows[r];
            var len = Math.Sqrt((z1 - z0) * (z1 - z0) + (d1 - d0) * (d1 - d0) / 4);
            int n = Math.Max(1, (int)Math.Ceiling(len / max - 1e-9));
            for (var k = 1; k <= n; k++) profile.Add(((d0 + (d1 - d0) * k / n) / 2, z0 + (z1 - z0) * k / n));
        }
        if (profile[0].R < 1e-9) throw new ArgumentException("The lowest diameter is above 0 (the structure stands on it).");
        Revolve(g, profile, 0, 360, na, areas);
        g.Levels.Clear(); g.Levels.AddRange(rows.Select(r => r.Elevation));
    }

    // ---- the joints, frames and shells, put into the model as the .s2k reader puts a SAP2000 model ----

    private sealed class Geo
    {
        public readonly List<(double X, double Y, double Z)> Joints = [];
        private readonly Dictionary<(long, long, long), int> index = [];
        public readonly List<(int I, int J, string Section, bool Pinned)> Frames = [];
        public readonly List<(int[] Corners, string Section)> Areas = [];
        public readonly Dictionary<int, bool> Restraints = [];
        public readonly List<double> Levels = [];
        private readonly List<double> gridX = [], gridY = [];

        private static long Key(double v) => (long)Math.Round(v / 1e-6);

        public int J(double x, double y, double z)
        {
            x = Clean(x); y = Clean(y); z = Clean(z);
            var k = (Key(x), Key(y), Key(z));
            if (index.TryGetValue(k, out var i)) return i;
            Joints.Add((x, y, z));
            return index[k] = Joints.Count - 1;
        }
        private static double Clean(double v) { var r = Math.Round(v, 9); return r == 0 ? 0 : r; }
        public (double X, double Y, double Z) Point(int j) => Joints[j];

        public void F(int i, int j, string section, bool pinned = false)
        {
            if (i == j) return;
            if (Frames.Exists(f => f.I == i && f.J == j || f.I == j && f.J == i)) return;
            Frames.Add((i, j, section, pinned));
        }

        /// <summary>Splits the frame i-j at joint m once all frames are in (a K brace meets the middle of a ring above).</summary>
        public void Split(int i, int j, int m) => Splits.Add((i, j, m));
        public readonly List<(int I, int J, int M)> Splits = [];

        public void A(int[] corners, string section)
        {
            var c = corners.Distinct().ToArray();
            if (c.Length >= 3) Areas.Add((c, section));
        }
        public void Pin(int j) { if (!Restraints.ContainsKey(j)) Restraints[j] = false; }
        public void Fix(int j) => Restraints[j] = true;
        public void GridX(IEnumerable<double> at) => gridX.AddRange(at);
        public void GridY(IEnumerable<double> at) => gridY.AddRange(at);

        public void Into(StructuralModel m, bool gridlines)
        {
            // A hoop the K bracing split: the frames of a hoop made after the split go through its middle.
            foreach (var (i, j, mid) in Splits)
            {
                var k = Frames.FindIndex(f => f.I == i && f.J == j || f.I == j && f.J == i);
                if (k < 0) continue;
                var (_, _, section, pinned) = Frames[k];
                Frames.RemoveAt(k);
                F(i, mid, section, pinned); F(mid, j, section, pinned);
            }
            if (Joints.Count == 0) throw new ArgumentException("The template made nothing: check its numbers.");
            // The levels: the template's own (story levels, rings) where it has them, else every height a joint is at;
            // always the lowest and the highest joint.
            var zs = (Levels.Count > 0 ? Levels : Joints.Select(j => j.Z)).Append(Joints.Min(j => j.Z)).Append(Joints.Max(j => j.Z)).OrderBy(z => z).ToList();
            var levels = new List<double>();
            foreach (var z in zs) if (levels.Count == 0 || z - levels[^1] > 1e-4) levels.Add(Math.Round(z, 9));
            m.Stories = [new Story { Name = "Z1", Elevation = levels[0] }];
            for (var i = 1; i < levels.Count; i++) m.Stories.Add(new Story { Name = "Z" + (i + 1).ToString(CultureInfo.InvariantCulture), Height = Math.Round(levels[i] - levels[i - 1], 9) });
            var names = m.Stories.Select(s => s.Name).ToList();
            if (gridlines)
            {
                var n = 0;
                foreach (var x in gridX.Distinct().OrderBy(v => v)) m.AddGrid("X" + (++n).ToString(CultureInfo.InvariantCulture), "X", x);
                n = 0;
                foreach (var y in gridY.Distinct().OrderBy(v => v)) m.AddGrid("Y" + (++n).ToString(CultureInfo.InvariantCulture), "Y", y);
            }

            var plan = new Dictionary<(long, long, long), PlanPoint>();
            var at = new (int Level, PlanPoint Point)[Joints.Count];
            for (var j = 0; j < Joints.Count; j++)
            {
                var (x, y, z) = Joints[j];
                var level = levels.FindIndex(l => l >= z - 1e-4);
                if (level < 0) level = levels.Count - 1;
                var below = Math.Abs(levels[level] - z) <= 1e-4 ? 0 : Math.Round(levels[level] - z, 9);
                var key = (Key(x), Key(y), Key(below));
                if (!plan.TryGetValue(key, out var p))
                {
                    p = new PlanPoint { Name = (plan.Count + 1).ToString(CultureInfo.InvariantCulture), X = x, Y = y, Below = below };
                    plan[key] = p; m.Points.Add(p);
                }
                at[j] = (level, p);
            }

            var lineCount = 0;
            foreach (var (fi, fj, section, pinned) in Frames)
            {
                var (a, b) = (Joints[fi], Joints[fj]);
                var kind = Math.Abs(a.Z - b.Z) <= 1e-4 ? LineKind.Beam : Math.Abs(a.X - b.X) <= 1e-6 && Math.Abs(a.Y - b.Y) <= 1e-6 ? LineKind.Column : LineKind.Brace;
                var (i, j) = kind != LineKind.Beam && a.Z > b.Z ? (fj, fi) : (fi, fj);
                var (wi, wj) = (at[i], at[j]);
                if (kind == LineKind.Beam && wi.Level != wj.Level) kind = LineKind.Brace;
                var label = (kind == LineKind.Beam ? "B" : kind == LineKind.Column ? "C" : "D") + (++lineCount).ToString(CultureInfo.InvariantCulture);
                m.Lines.Add(new LineObject { Label = label, Kind = kind, PointI = wi.Point.Name, PointJ = wj.Point.Name, StoriesBelowI = kind == LineKind.Beam ? 0 : wj.Level - wi.Level });
                var assign = new LineAssign { Label = label, Story = names[wj.Level], Section = section, Extra = [ModelEdit.LineAssignDefaults(kind)] };
                if (pinned) PropertyDefs.SetReleases(assign, ["M2", "M3"], ["M2", "M3"]);
                m.LineAssigns.Add(assign);
            }

            var areaCount = 0;
            foreach (var (corners, section) in Areas)
            {
                var kind = KindOf(corners.Select(c => Joints[c]).ToList());
                var where = corners.Select(c => at[c]).ToList();
                var level = where.Max(w => w.Level);
                var label = (kind == AreaKind.Wall ? "W" : kind == AreaKind.Ramp ? "R" : "F") + (++areaCount).ToString(CultureInfo.InvariantCulture);
                m.Areas.Add(new AreaObject { Label = label, Kind = kind, PointNames = where.Select(w => w.Point.Name).ToList(), StoriesBelow = where.Select(w => level - w.Level).ToList() });
                m.AreaAssigns.Add(new AreaAssign { Label = label, Story = names[level], Section = section, Extra = [ModelEdit.AreaAssignDefaults(kind == AreaKind.Wall ? AreaKind.Wall : AreaKind.Floor)] });
            }

            foreach (var (j, fix) in Restraints.OrderBy(r => r.Key))
                m.PointAssigns.Add(new PointAssign { Point = at[j].Point.Name, Story = names[at[j].Level], Restraint = fix ? "UX UY UZ RX RY RZ" : "UX UY UZ" });
        }

        /// <summary>As the .s2k reader names an area: level a floor, upright a wall, else a ramp.</summary>
        private static AreaKind KindOf(List<(double X, double Y, double Z)> c)
        {
            double x = 0, y = 0, z = 0;
            for (var i = 0; i < c.Count; i++)
            {
                var a = c[i]; var b = c[(i + 1) % c.Count];
                x += a.Y * b.Z - a.Z * b.Y; y += a.Z * b.X - a.X * b.Z; z += a.X * b.Y - a.Y * b.X;
            }
            var n = Math.Sqrt(x * x + y * y + z * z);
            if (n < 1e-12) return AreaKind.Floor;
            return Math.Abs(z) / n > 0.999 ? AreaKind.Floor : Math.Abs(z) / n < 0.001 ? AreaKind.Wall : AreaKind.Ramp;
        }
    }
}
