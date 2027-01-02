using System.Globalization;
using System.Text;
using CsiProMax.S2k;

namespace CsiProMax.Model;

/// <summary>
/// SAP2000 26.3's File > New Model > Underground Concrete (Top Slab, Bottom Slab, Riser, Top Section, Bottom Section and
/// 3-Sided Bridge), built as SAP2000 builds it: the plates, their restraints, the shell sections TOP, WALL and FLOOR of
/// 4000Psi concrete, the load patterns, cases and COMB1, the soil and water pressures as joint patterns with surface
/// pressure loads, the traffic and cover soil loads and the floor's soil springs. Everything here was read from SAP2000
/// 26.3's own export of each type's default model on Ahmed's PC (2026-12-04, pc-captures/templates/tpl-ug*.s2k and the
/// form pictures beside them), not from memory (Ahmed 2026-12-04: "make sure the modelling already options are done for
/// each program"). The model is written as SAP2000's own tables and read by <see cref="S2kReader"/>, so it is the model
/// SAP2000's file of the same template would open as, and it goes back to SAP2000 the same.
/// The 3-Sided Bridge's haunch and Y opening and the Truck Load tab's trucks come from SAP2000 26.3's exports with each
/// switched on (2026-12-04, pc-captures/templates/batch3). Holes follow SAP2000's layout round a hole (batch4) with the
/// Engine's own element counts, as Ahmed chose on 2026-12-04 (see <see cref="Holes"/>).
/// Added to a model that is open it is the same structure (S9ug, SAP2000 26.3's own save of a Riser added, 2026-12-22), and there
/// the Riser takes the traffic, top structure and cover soil loads on its top edge too. Locate Origin... puts it elsewhere with
/// its loads; no save of SAP2000's shows one placed away from the origin.
/// Lengths in m, forces in kN.
/// </summary>
public static class SapUnderground
{
    public const string Kind = "sap_underground";
    public static readonly string[] Types = ["Top Slab", "Bottom Slab", "Riser", "Top Section", "Bottom Section", "3-Sided Bridge"];

    // SAP2000's form defaults in kN and m (its US defaults converted: 12 ft by 6 ft by 4 ft, 6 in plates, 12 ft of
    // 120 pcf soil, ka 0.33, water at 10 ft, 80 psf surcharges, 1 kip/ft from the structure above), and the Truck Load
    // tab's two trucks, inactive.
    private static readonly Dictionary<string, double> Defaults = new(StringComparer.OrdinalIgnoreCase)
    {
        ["length"] = 3.6576, ["width"] = 1.8288, ["height"] = 1.2192, ["spaces_x"] = 12, ["spaces_y"] = 6, ["spaces_z"] = 4,
        ["top_thickness"] = 0.1524, ["bottom_thickness"] = 0.1524, ["wall_thickness"] = 0.1524, ["k_spring"] = 15708.748,
        ["soil_unit_weight"] = 18.8505, ["overburden"] = 3.6576, ["ka"] = 0.33, ["water_unit_weight"] = 9.8023, ["water_depth"] = 3.048,
        ["water_table"] = 1, ["traffic_q"] = 3.8304, ["surcharge_p"] = 3.8304, ["top_structure_w"] = 14.5939, ["haunch"] = 0, ["holes"] = 2, ["trucks"] = 2,
    };

    /// <summary>The form's boxes for a type, as SAP2000 26.3 shows them, with their defaults.</summary>
    public static IReadOnlyDictionary<string, double> DefaultsFor(string type) => Defaults;

    private const double Tol = 1e-9;

    public static StructuralModel Build(SapTemplates.Form f, string type)
    {
        double N(string k) => f.N(k, Defaults[k]);
        double Pos(string k) { var v = N(k); if (!(v > 0)) throw new ArgumentException($"{k.Replace('_', ' ')} must be above 0."); return v; }
        int Count(string k) => f.Count(k, (int)Defaults[k]);
        var openY = f.Values.TryGetValue("opening_axis_y", out var oy) && oy != 0;
        if (type != "3-Sided Bridge" && openY) throw new ArgumentException("Only the 3-Sided Bridge has an opening axis.");
        var haunch = N("haunch");
        if (haunch < 0) throw new ArgumentException("haunch must be 0 or more.");
        if (haunch > Tol && type != "3-Sided Bridge") throw new ArgumentException("Only the 3-Sided Bridge has a haunch.");

        double l = Pos("length"), w = Pos("width"), h = Pos("height");
        int nx = Count("spaces_x"), ny = Count("spaces_y"), nz = Count("spaces_z");
        double tTop = Pos("top_thickness"), tBot = Pos("bottom_thickness"), tWall = Pos("wall_thickness");
        double gamma = Pos("soil_unit_weight"), depth = N("overburden"), ka = N("ka"), gw = N("water_unit_weight"), dw = N("water_depth");
        var water = N("water_table") != 0;
        double q = N("traffic_q"), p = N("surcharge_p"), wTop = N("top_structure_w"), k = Pos("k_spring");

        var t = new Tables();
        // The plates' centre lines: a box's plan grows by one wall thickness (its walls' centres); its height by half the
        // top or bottom plate. Read from the exports: Riser 3.81 x 1.9812 x 1.2192, Top/Bottom Section 3.81 x 1.9812 x
        // 1.2954, 3-Sided Bridge 3.6576 (open along X) x 1.9812 x 1.2954, the slabs 3.6576 x 1.8288. A 3-Sided Bridge
        // open along Y has its two walls at the X ends instead: 3.81 x 1.8288 (its export, 2026-12-04).
        bool slab = type is "Top Slab" or "Bottom Slab", walls = !slab, top = type is "Top Slab" or "Top Section" or "3-Sided Bridge",
            floor = type is "Bottom Slab" or "Bottom Section", endWalls = type is "Riser" or "Top Section" or "Bottom Section" || openY,
            sideWalls = walls && !openY;
        double lc = slab || (type == "3-Sided Bridge" && !openY) ? l : l + tWall, wc = slab || openY ? w : w + tWall;
        double hc = slab ? 0 : type == "Riser" ? h : type == "Bottom Section" ? h + tBot / 2 : h + tTop / 2;
        double dx = lc / nx, dy = wc / ny;
        // Each line of joints, as SAP2000 spaces them: evenly, or with a haunch (Haunch Size 0.3048, its export
        // 2026-12-04) the haunch first: it reaches haunch + half a wall into the top plate and haunch + half the top plate
        // down the walls, the rest spaced evenly between, and a sloped plate (of the WALL section, without loads) joins
        // the two across each corner.
        static double[] Even(double a, double b, int n) => [.. Enumerable.Range(0, n + 1).Select(i => i == n ? b : a + i * ((b - a) / n))];
        double hy = haunch > Tol ? haunch + tWall / 2 : 0, hz = haunch > Tol ? haunch + tTop / 2 : 0;
        // Open along Y the walls stand at the X ends, so the haunch splits the top plate along X instead (its export
        // with Opening Axis Y and Haunch Size 0.3048, batch5, 2026-12-04: 0.381 then 0.254 spaces to 3.429, 3.81).
        if (haunch > Tol && (2 * hy >= (openY ? lc : wc) - Tol || hz >= hc - Tol)) throw new ArgumentException("The haunch is too big for the bridge.");
        var xs = haunch > Tol && openY ? [0, .. Even(hy, lc - hy, nx), lc] : Even(0, lc, nx);
        var ys = haunch > Tol && !openY ? [0, .. Even(hy, wc - hy, ny), wc] : Even(0, wc, ny);
        var zs = slab ? [0.0] : haunch > Tol ? [.. Even(0, hc - hz, nz), hc] : Even(0, hc, nz);

        // Grade: the overburden is measured from the top face of the top plate, or from the top of the walls when there is
        // none (the exports' joint pattern values, 2026-12-04).
        double above = depth + (type is "Top Section" or "3-Sided Bridge" ? tTop / 2 : 0);

        // The plates, each area's corners in SAP2000's order (its local 3 axis points into the box on a wall, up on a
        // slab), and whether it carries the wall loads (a haunch's sloped plate does not).
        var areas = new List<((double, double, double)[] C, string Section, bool Loaded)>();
        if (walls)
            for (var m = 0; m + 1 < zs.Length; m++)
            {
                if (sideWalls)
                    for (var i = 0; i + 1 < xs.Length; i++)
                    {
                        areas.Add(([(xs[i + 1], 0, zs[m]), (xs[i], 0, zs[m]), (xs[i], 0, zs[m + 1]), (xs[i + 1], 0, zs[m + 1])], "WALL", true));
                        areas.Add(([(xs[i], wc, zs[m]), (xs[i + 1], wc, zs[m]), (xs[i + 1], wc, zs[m + 1]), (xs[i], wc, zs[m + 1])], "WALL", true));
                    }
                if (endWalls)
                    for (var j = 0; j + 1 < ys.Length; j++)
                    {
                        areas.Add(([(0, ys[j], zs[m]), (0, ys[j + 1], zs[m]), (0, ys[j + 1], zs[m + 1]), (0, ys[j], zs[m + 1])], "WALL", true));
                        areas.Add(([(lc, ys[j + 1], zs[m]), (lc, ys[j], zs[m]), (lc, ys[j], zs[m + 1]), (lc, ys[j + 1], zs[m + 1])], "WALL", true));
                    }
            }
        if (haunch > Tol)
        {
            var zh = hc - hz;
            if (openY)
                for (var j = 0; j + 1 < ys.Length; j++)
                {
                    areas.Add(([(0, ys[j], zh), (0, ys[j + 1], zh), (hy, ys[j + 1], hc), (hy, ys[j], hc)], "WALL", false));
                    areas.Add(([(lc, ys[j + 1], zh), (lc, ys[j], zh), (lc - hy, ys[j], hc), (lc - hy, ys[j + 1], hc)], "WALL", false));
                }
            else
            for (var i = 0; i + 1 < xs.Length; i++)
            {
                areas.Add(([(xs[i + 1], 0, zh), (xs[i], 0, zh), (xs[i], hy, hc), (xs[i + 1], hy, hc)], "WALL", false));
                areas.Add(([(xs[i], wc, zh), (xs[i + 1], wc, zh), (xs[i + 1], wc - hy, hc), (xs[i], wc - hy, hc)], "WALL", false));
            }
        }
        // The Hole Data table (Top Slab, Bottom Slab, Top Section and Bottom Section; not on Riser or 3-Sided Bridge).
        var holes = Holes(f, type, lc, wc);
        if (top || floor)
        {
            var z = top ? hc : 0;
            if (holes.Count == 0)
                for (var i = 0; i + 1 < xs.Length; i++)
                    for (var j = 0; j + 1 < ys.Length; j++)
                        areas.Add(([(xs[i], ys[j], z), (xs[i + 1], ys[j], z), (xs[i + 1], ys[j + 1], z), (xs[i], ys[j + 1], z)], top ? "TOP" : "FLOOR", true));
            else
                foreach (var c in HolePlate(holes, lc, wc, dx, dy))
                    areas.Add(([.. c.Select(v => (v.X, v.Y, z))], top ? "TOP" : "FLOOR", true));
        }

        var joints = new Dictionary<(long, long, long), (int N, double X, double Y, double Z)>();
        int J(double x, double y, double z)
        {
            var key = ((long)Math.Round(x * 1e6), (long)Math.Round(y * 1e6), (long)Math.Round(z * 1e6));
            if (!joints.TryGetValue(key, out var j)) joints[key] = j = (joints.Count + 1, x, y, z);
            return j.N;
        }
        var conn = areas.Select(a => a.C.Select(c => J(c.Item1, c.Item2, c.Item3)).ToArray()).ToList();
        var plateJoints = joints.Count;

        // Restraints, as each export has them.
        var restraints = new Dictionary<int, string>();
        bool OnRing(double x, double y) => Math.Abs(x) < Tol || Math.Abs(x - lc) < Tol || Math.Abs(y) < Tol || Math.Abs(y - wc) < Tol;
        if (f.Restraints)
            foreach (var (_, (n, x, y, z)) in joints)
            {
                if (Math.Abs(z) > Tol) continue;
                bool x0 = Math.Abs(x) < Tol, x1 = Math.Abs(x - lc) < Tol, y0 = Math.Abs(y) < Tol, y1 = Math.Abs(y - wc) < Tol;
                switch (type)
                {
                    case "Top Slab": if (OnRing(x, y)) restraints[n] = "Yes Yes Yes No No No"; break;
                    case "3-Sided Bridge": restraints[n] = "Yes Yes Yes No No No"; break;
                    case "Riser" or "Top Section":
                        // Every foot held down; the corners also held one way along the plan, crosswise.
                        if (!OnRing(x, y)) break;
                        restraints[n] = (x0 && y0) || (x1 && y1) ? "Yes No Yes No No No" : (x1 && y0) || (x0 && y1) ? "No Yes Yes No No No" : "No No Yes No No No";
                        break;
                    case "Bottom Slab" or "Bottom Section":
                        // On its soil springs: only the corners, held one way each.
                        if ((x0 && y0) || (x1 && y1)) restraints[n] = "Yes No No No No No";
                        else if ((x1 && y0) || (x0 && y1)) restraints[n] = "No Yes No No No No";
                        break;
                }
            }

        // The Truck Load tab: each active truck is its total load spread evenly over its patch of the top plate, given
        // to the plate's joints. For each top plate under the patch, the part of the load on it goes to its four corners
        // by the plate's bilinear shape averaged over the overlap, one JOINT LOADS - FORCE row a corner, so a joint under
        // several plates gets several rows. The patch's corners and the points where the grid lines inside it cross its
        // edges become joints of their own (SpecialJt=Yes, in no plate), as do the grid joints inside it. As SAP2000 26.3
        // exported Top Slab and Top Section with truck 1 and both default trucks active (2026-12-04); a truck's rows
        // also carry, on a box with walls, M1 equal to the walls' largest LatSoil value (its value at the foot), which
        // is what SAP2000 writes there (the Top Section export, every row), copied as it is.
        var truckRows = new List<string>();
        var special = new HashSet<int>();
        var truckPatterns = new List<string>();
        var trucksN = N("trucks");
        if (trucksN < 0 || trucksN != Math.Floor(trucksN)) throw new ArgumentException("Number of Trucks is a whole number, 0 or more.");
        var trucks = (int)trucksN;
        for (var i = 1; i <= trucks; i++)
        {
            double? Row(double first, double second) => i == 1 ? first : i == 2 ? second : null;
            double TruckN(string name, double? fallback)
            {
                if (f.Values.TryGetValue($"truck{i}_{name}", out var v) && double.IsFinite(v)) return v;
                return fallback ?? throw new ArgumentException($"Truck {i} needs truck{i}_{name}: only the two trucks SAP2000 starts with have defaults.");
            }
            if (TruckN("active", 0) == 0) continue;
            if (!top) throw new ArgumentException($"A {type} has no top plate for a truck; leave the trucks inactive.");
            double xc = TruckN("x", Row(0.9144, 2.7432)), yc = TruckN("y", Row(0.9144, 0.9144)), sx = TruckN("size_x", Row(0.508, 0.508)),
                sy = TruckN("size_y", Row(0.254, 0.254)), load = TruckN("load", Row(106.7573, 106.7573)), pat = TruckN("pattern", 1);
            if (!(sx > 0) || !(sy > 0)) throw new ArgumentException($"Truck {i}'s X and Y sizes must be above 0.");
            // Load is the pattern's number: Load 2 makes TRAFFIC-2 (its export, batch5, 2026-12-04).
            if (pat < 1 || pat != Math.Floor(pat)) throw new ArgumentException($"Truck {i}'s Load is a pattern number, 1 or more.");
            var truckPattern = $"TRAFFIC-{(int)pat}";
            if (!truckPatterns.Contains(truckPattern)) truckPatterns.Add(truckPattern);
            double x0 = xc - sx / 2, x1 = xc + sx / 2, y0 = yc - sy / 2, y1 = yc + sy / 2;
            if (x0 < -Tol || x1 > lc + Tol || y0 < -Tol || y1 > wc + Tol) throw new ArgumentException($"Truck {i} reaches past the top plate ({Num(lc)} by {Num(wc)}).");
            var m1 = walls ? ka * gamma * (above + hc) : 0;
            foreach (var (a, c) in areas.Zip(conn))
            {
                if (a.Section != "TOP") continue;
                double ax0 = a.C.Min(v => v.Item1), ax1 = a.C.Max(v => v.Item1), ay0 = a.C.Min(v => v.Item2), ay1 = a.C.Max(v => v.Item2);
                double ox0 = Math.Max(x0, ax0), ox1 = Math.Min(x1, ax1), oy0 = Math.Max(y0, ay0), oy1 = Math.Min(y1, ay1);
                if (ox1 - ox0 < Tol || oy1 - oy0 < Tol) continue;
                var part = load * (ox1 - ox0) * (oy1 - oy0) / (sx * sy);
                double wx = ((ox0 + ox1) / 2 - ax0) / (ax1 - ax0), wy = ((oy0 + oy1) / 2 - ay0) / (ay1 - ay0);
                for (var n = 0; n < 4; n++)
                {
                    var (cx, cy, _) = a.C[n];
                    var share = (Math.Abs(cx - ax1) < Tol ? wx : 1 - wx) * (Math.Abs(cy - ay1) < Tol ? wy : 1 - wy);
                    truckRows.Add($"Joint={c[n]}   LoadPat={truckPattern}   CoordSys=GLOBAL   F1=0   F2=0   F3={Num(-part * share)}   M1={Num(m1)}   M2=0   M3=0");
                }
            }
            var z = hc;
            // The plate's lines under the patch: its plates' edges (the grid, or a slab with holes its zones' own lines,
            // as the Top Slab export with a hole and a truck has them, batch5).
            var under = areas.Where(a => a.Section == "TOP" && a.C.Min(v => v.Item1) < x1 - Tol && a.C.Max(v => v.Item1) > x0 + Tol && a.C.Min(v => v.Item2) < y1 - Tol && a.C.Max(v => v.Item2) > y0 + Tol).ToList();
            var tx = under.SelectMany(a => a.C.Select(v => v.Item1)).Where(x => x > x0 + Tol && x < x1 - Tol).Distinct().ToList();
            var ty = under.SelectMany(a => a.C.Select(v => v.Item2)).Where(y => y > y0 + Tol && y < y1 - Tol).Distinct().ToList();
            foreach (var (px, py) in new[] { (x0, y0), (x0, y1), (x1, y0), (x1, y1) }
                .Concat(tx.SelectMany(x => new[] { (x, y0), (x, y1) }))
                .Concat(ty.SelectMany(y => new[] { (x0, y), (x1, y) }))
                .Concat(tx.SelectMany(x => ty.Select(y => (x, y)))))
                special.Add(J(px, py, z));
        }

        // Load patterns, in SAP2000's order, and the combination it makes.
        // Added to a model, or put elsewhere with Locate Origin... in a new one (F134: SAP2000 26.3's Riser at X 10 m turned 90 degrees, 2027-01-02). // SAP2000 itself
        var laden = type == "Riser" && (f.Host is not null || SapTemplates.Placed(f.Origin));
        var patterns = type switch
        {
            "Riser" when laden => ["SELF", "WATER", "LAT_SUBM_SOIL", "TRAFFIC", "TOP", "LATSOIL", "LAT_UNI", "COVSOIL"],
            "Top Slab" => new[] { "SELF", "TRAFFIC", "COVSOIL" },
            "Bottom Slab" => ["SELF", "TRAFFIC", "TOP", "COVSOIL"],
            "Riser" => ["SELF", "WATER", "LAT_SUBM_SOIL", "LATSOIL", "LAT_UNI"],
            _ => ["SELF", "WATER", "LAT_SUBM_SOIL", "TRAFFIC", "LATSOIL", "LAT_UNI", "COVSOIL"],
        };
        (string, double)[] combo = type switch
        {
            "Riser" when laden => [("SELF", 1.4), ("WATER", 1.7), ("TRAFFIC", 1.7), ("TOP", 1.7), ("LATSOIL", 1.7), ("LAT_SUBM_SOIL", 0), ("LAT_UNI", 1.7), ("COVSOIL", 1.7)],
            "Top Slab" => [("SELF", 1.4), ("TRAFFIC", 1.7), ("COVSOIL", 1.7)],
            "Bottom Slab" => [("SELF", 1.4), ("TRAFFIC", 1.7), ("TOP", 1.7), ("COVSOIL", 1.7)],
            "Riser" => [("SELF", 1.4), ("WATER", 1.7), ("LATSOIL", 1.7), ("LAT_SUBM_SOIL", 0), ("LAT_UNI", 1.7)],
            _ => [("SELF", 1.4), ("WATER", 1.7), ("TRAFFIC", 1.7), ("LATSOIL", 1.7), ("LAT_SUBM_SOIL", 0), ("LAT_UNI", 1.7), ("COVSOIL", 1.7)],
        };

        // Soil over a plate at the overburden depth, the part below the water table at the soil's submerged weight.
        var cover = water ? gamma * Math.Min(depth, dw) + (gamma - gw) * Math.Max(0, depth - dw) : gamma * depth;
        // Without the water table (Consider Water Table off) there is no WATER or LAT_SUBM_SOIL (the Bottom Section
        // export without it, 2026-12-04).
        if (!water)
        {
            patterns = [.. patterns.Where(n => n is not ("WATER" or "LAT_SUBM_SOIL"))];
            combo = [.. combo.Where(c => c.Item1 is not ("WATER" or "LAT_SUBM_SOIL"))];
        }

        t.Add("PROGRAM CONTROL", "ProgramName=SAP2000   Version=26.3.0   CurrUnits=\"KN, m, C\"");
        t.Add("ACTIVE DEGREES OF FREEDOM", "UX=Yes   UY=Yes   UZ=Yes   RX=Yes   RY=Yes   RZ=Yes");
        // Locate Origin... in a new model: the joints moved and turned, the grid lines in the system CSYS1 the form names, as the
        // other templates. Added to a model, AddTo places them.
        var at = f.Host is null && SapTemplates.Placed(f.Origin) ? SapTemplates.At(f.Origin!) : null;
        var o = f.Origin ?? [];
        string[] own = at is null || !f.Gridlines ? [] : [$"Name=CSYS1   Type=Cartesian   X={Num(o[0])}   Y={Num(o[1])}   Z={Num(o[2])}   AboutZ={Num(o[3])}   AboutY={Num(o[4])}   AboutX={Num(o[5])}"];
        t.Add("COORDINATE SYSTEMS", ["Name=GLOBAL   Type=Cartesian   X=0   Y=0   Z=0   AboutZ=0   AboutY=0   AboutX=0", .. own]);
        var system = own.Length > 0 ? "CSYS1" : "GLOBAL";
        if (f.Gridlines)
        {
            var g = new List<string>();
            // With holes SAP2000 draws only the plan's outer grid lines (A, B, 1, 2), its Z lines as before (batch4).
            var gx = holes.Count > 0 ? [0, lc] : xs;
            var gy = holes.Count > 0 ? [0, wc] : ys;
            for (var i = 0; i < gx.Length; i++) g.Add($"CoordSys={system}   AxisDir=X   GridID={Letters(i)}   XRYZCoord={Num(gx[i])}   LineType=Primary   LineColor=Gray8Dark   Visible=Yes   BubbleLoc=End");
            for (var j = 0; j < gy.Length; j++) g.Add($"CoordSys={system}   AxisDir=Y   GridID={j + 1}   XRYZCoord={Num(gy[j])}   LineType=Primary   LineColor=Gray8Dark   Visible=Yes   BubbleLoc=Start");
            for (var m = 0; m < zs.Length; m++) g.Add($"CoordSys={system}   AxisDir=Z   GridID=Z{m + 1}   XRYZCoord={Num(zs[m])}   LineType=Primary   LineColor=Gray8Dark   Visible=Yes   BubbleLoc=End");
            t.Add("GRID LINES", [.. g]);
        }
        // The two materials SAP2000's US template starts with, as its export lists them.
        t.Add("MATERIAL PROPERTIES 01 - GENERAL",
            "Material=4000Psi   Type=Concrete   Grade=\"f'c 4000 psi\"   SymType=Isotropic   TempDepend=No   Color=Cyan",
            "Material=A992Fy50   Type=Steel   Grade=\"Grade 50\"   SymType=Isotropic   TempDepend=No   Color=Green");
        t.Add("MATERIAL PROPERTIES 02 - BASIC MECHANICAL PROPERTIES",
            "Material=4000Psi   UnitWeight=23.563121616185445   UnitMass=2.402769605589257   E1=24855578.06005177   G12=10356490.858354904   U12=0.2   A1=9.899999527931235E-06",
            "Material=A992Fy50   UnitWeight=76.97286394226482   UnitMass=7.849047379959921   E1=199947978.79595757   G12=76903068.76767598   U12=0.3   A1=1.1699999442100551E-05");
        t.Add("MATERIAL PROPERTIES 03A - STEEL DATA",
            "Material=A992Fy50   Fy=344737.8944757889   Fu=448159.2628185256   EffFy=379211.6839233678   EffFu=492975.1891003782   SSCurveOpt=Simple   SSHysType=Kinematic   SHard=0.015   SMax=0.11   SRup=0.17   FinalSlope=-0.1   CoupModType=\"Von Mises\"");
        t.Add("MATERIAL PROPERTIES 03B - CONCRETE DATA",
            "Material=4000Psi   Fc=27579.031558063114   eFc=27579.031558063114   LtWtConc=No   SSCurveOpt=Mander   SSHysType=Takeda   SFc=0.00221914   SCap=0.005   FinalSlope=-0.1   FAngle=0   DAngle=0   CoupModType=\"Modified Darwin-Pecknold\"");
        var sections = new List<string>();
        void Section(string name, double th, string color) => sections.Add($"Section={name}   Material=4000Psi   MatAngle=0   AreaType=Shell   Type=Shell-Thin   DrillDOF=Yes   Thickness={Num(th)}   BendThick={Num(th)}   Color={color}   F11Mod=1   F22Mod=1   F12Mod=1   M11Mod=1   M22Mod=1   M12Mod=1   V13Mod=1   V23Mod=1   MMod=1   WMod=1");
        if (top) Section("TOP", tTop, "Yellow");
        if (floor) Section("FLOOR", tBot, "Blue");
        if (walls) Section("WALL", tWall, "Red");
        t.Add("AREA SECTION PROPERTIES", [.. sections]);
        // An active truck adds its load pattern after SAP2000's own ones, of design type Other, and is not in COMB1.
        patterns = [.. patterns, .. truckPatterns];
        static string Design(string n) => n == "SELF" ? "Dead" : n.StartsWith("TRAFFIC-", StringComparison.Ordinal) ? "Other" : "Live";
        t.Add("LOAD PATTERN DEFINITIONS", [.. patterns.Select(n => $"LoadPat={n}   DesignType={Design(n)}   SelfWtMult={(n == "SELF" ? 1 : 0)}")]);
        if (combo.Length > 0)
            t.Add("COMBINATION DEFINITIONS", [.. combo.Select((c, i) => i == 0
                ? $"ComboName=COMB1   ComboType=\"Linear Add\"   AutoDesign=No   CaseType=\"Linear Static\"   CaseName={c.Item1}   ScaleFactor={Num(c.Item2)}   SteelDesign=None   ConcDesign=None   AlumDesign=None   ColdDesign=None"
                : $"ComboName=COMB1   CaseType=\"Linear Static\"   CaseName={c.Item1}   ScaleFactor={Num(c.Item2)}")]);
        string Case(string n, string type2, string design, string act) =>
            $"Case={n}   Type={type2}   InitialCond=Zero   DesTypeOpt=\"Prog Det\"   DesignType={design}   DesActOpt=\"Prog Det\"   DesignAct={act}   AutoType=None   RunCase=Yes   CaseStatus=\"Not Run\"";
        t.Add("LOAD CASE DEFINITIONS", [Case("SELF", "LinStatic", "Dead", "Non-Composite"), Case("MODAL", "LinModal", "Other", "Other"),
            .. patterns.Skip(1).Select(n => n.StartsWith("TRAFFIC-", StringComparison.Ordinal) ? Case(n, "LinStatic", "Other", "Other") : Case(n, "LinStatic", "Live", "\"Short-Term Composite\""))]);
        t.Add("CASE - STATIC 1 - LOAD ASSIGNMENTS", [.. patterns.Select(n => $"Case={n}   LoadType=\"Load pattern\"   LoadName={n}   LoadSF=1")]);
        t.Add("CASE - MODAL 1 - GENERAL", "Case=MODAL   ModeType=Eigen   MaxNumModes=12   MinNumModes=1   EigenShift=0   EigenCutoff=0   EigenTol=1E-09   AutoShift=Yes");
        t.Add("GROUPS 1 - DEFINITIONS", "GroupName=ALL   Selection=Yes   SectionCut=Yes   Steel=Yes   Concrete=Yes   Aluminum=Yes   ColdFormed=Yes   Stage=Yes   Bridge=Yes   AutoSeismic=No   AutoWind=No   SelDesSteel=No   SelDesAlum=No   SelDesCold=No   MassWeight=Yes   Color=Red");
        t.Add("MASS SOURCE", "MassSource=MSSSRC1   Elements=Yes   Masses=Yes   Loads=No   IsDefault=Yes");
        t.Add("JOINT PATTERN DEFINITIONS", !walls ? ["Pattern=Default"] : water ? ["Pattern=Default", "Pattern=LatWater", "Pattern=LatSubmSoil", "Pattern=LatSoil"] : ["Pattern=Default", "Pattern=LatSoil"]);

        var ordered = joints.Values.OrderBy(j => j.N).ToList();
        t.Add("JOINT COORDINATES", [.. ordered.Select(j => at is null ? j : Put(j.N, at((j.X, j.Y, j.Z)))).Select(j => $"Joint={j.N}   CoordSys=GLOBAL   CoordType=Cartesian   XorR={Num(j.X)}   Y={Num(j.Y)}   Z={Num(j.Z)}   SpecialJt={(special.Contains(j.N) ? "Yes" : "No")}   GlobalX={Num(j.X)}   GlobalY={Num(j.Y)}   GlobalZ={Num(j.Z)}")]);
        t.Add("CONNECTIVITY - AREA", [.. conn.Select((c, i) => $"Area={i + 1}   NumJoints={c.Length}   " + string.Join("   ", c.Select((n, k) => $"Joint{k + 1}={n}")))]);
        if (restraints.Count > 0)
            t.Add("JOINT RESTRAINT ASSIGNMENTS", [.. restraints.OrderBy(r => r.Key).Select(r =>
            {
                var d = r.Value.Split(' ');
                return $"Joint={r.Key}   U1={d[0]}   U2={d[1]}   U3={d[2]}   R1={d[3]}   R2={d[4]}   R3={d[5]}";
            })]);
        t.Add("AREA SECTION ASSIGNMENTS", [.. areas.Select((a, i) => $"Area={i + 1}   Section={a.Section}   MatProp=Default")]);

        // Lateral soil and water on the walls: a joint pattern of the pressure at each joint's depth below grade, put on
        // the walls as surface pressure 1 times the pattern; and the live load surcharge p as a uniform load on them.
        if (walls)
        {
            var rows = new List<string>();
            foreach (var j in ordered.Where(j => j.N <= plateJoints))
            {
                var d = above + (hc - j.Z);
                var below = Math.Max(0, d - dw);
                var pw = gw * below;
                if (water)
                {
                    rows.Add($"Joint={j.N}   Pattern=LatWater   Value={Num(pw)}");
                    rows.Add($"Joint={j.N}   Pattern=LatSubmSoil   Value={Num(ka * (gamma * Math.Min(d, dw) + (gamma - gw) * below) + pw)}");
                }
                rows.Add($"Joint={j.N}   Pattern=LatSoil   Value={Num(ka * gamma * d)}");
            }
            t.Add("JOINT PATTERN ASSIGNMENTS", [.. rows]);
        }

        var uniform = new List<string>();
        var pressure = new List<string>();
        var springs = new List<string>();
        for (var i = 0; i < areas.Count; i++)
        {
            var a = i + 1;
            switch (areas[i].Section)
            {
                case "WALL" when areas[i].Loaded:
                    uniform.Add($"Area={a}   LoadPat=LAT_UNI   CoordSys=Local   Dir=3   UnifLoad={Num(p)}");
                    if (water)
                    {
                        pressure.Add($"Area={a}   LoadPat=WATER   Face=Bottom   Pressure=1   JtPattern=LatWater");
                        pressure.Add($"Area={a}   LoadPat=LAT_SUBM_SOIL   Face=Bottom   Pressure=1   JtPattern=LatSubmSoil");
                    }
                    pressure.Add($"Area={a}   LoadPat=LATSOIL   Face=Bottom   Pressure=1   JtPattern=LatSoil");
                    break;
                case "TOP":
                    uniform.Add($"Area={a}   LoadPat=TRAFFIC   CoordSys=Local   Dir=3   UnifLoad={Num(-q)}");
                    uniform.Add($"Area={a}   LoadPat=COVSOIL   CoordSys=Local   Dir=3   UnifLoad={Num(-cover)}");
                    break;
                case "FLOOR":
                    springs.Add($"Area={a}   Type=Simple   Stiffness={Num(k)}   SimpleType=\"Tension and Compression\"   Face=Bottom   Dir1Type=\"Object Axes\"   Dir=3");
                    break;
            }
        }

        // A bottom plate carries what is above it as forces on the joints round its top edge, each joint its share of
        // the edge length: the traffic over the plan, the cover soil, and (Bottom Slab) the structure's line load.
        // Bottom Slab: traffic and cover soil (submerged below the water table) over the plan L x W, w along the edge.
        // Bottom Section: traffic over the centre-line plan, cover soil over the outside plan (centre line plus a wall).
        // As SAP2000 26.3 exported them (2026-12-04: the defaults, a 4 m 10-space Bottom Slab, a Bottom Section with
        // 0.3 m walls, a 0.25 m floor and 5 m of cover, and one without the water table).
        var forces = new List<string>();
        if (floor || laden)
        {
            var ringZ = type == "Bottom Slab" ? 0 : hc;
            var perimeter = 2 * (lc + wc);
            var ring = ordered.Where(j => Math.Abs(j.Z - ringZ) < Tol && OnRing(j.X, j.Y)).ToList();
            var loads = type == "Bottom Slab"
                ? new[] { ("TRAFFIC", q * l * w), ("TOP", wTop * perimeter), ("COVSOIL", cover * l * w) }
                : laden ? [("TRAFFIC", q * lc * wc), ("TOP", wTop * perimeter), ("COVSOIL", cover * (lc + tWall) * (wc + tWall))]
                : [("TRAFFIC", q * lc * wc), ("COVSOIL", cover * (lc + tWall) * (wc + tWall))];
            foreach (var (pattern, total) in loads)
                foreach (var j in ring)
                {
                    var share = Share(j.X, j.Y, lc, wc, ring);
                    forces.Add($"Joint={j.N}   LoadPat={pattern}   CoordSys=GLOBAL   F1=0   F2=0   F3={Num(-total * share / perimeter)}   M1=0   M2=0   M3=0");
                }
        }
        forces.AddRange(truckRows);
        if (forces.Count > 0) t.Add("JOINT LOADS - FORCE", [.. forces]);
        if (springs.Count > 0) t.Add("AREA SPRING ASSIGNMENTS", [.. springs]);
        if (uniform.Count > 0) t.Add("AREA LOADS - UNIFORM", [.. uniform]);
        if (pressure.Count > 0) t.Add("AREA LOADS - SURFACE PRESSURE", [.. pressure]);
        // With holes the zones meet without sharing joints; SAP2000 constrains every area's edges so they stay joined.
        if (holes.Count > 0) t.Add("AREA EDGE CONSTRAINT ASSIGNMENTS", [.. areas.Select((_, i) => $"Area={i + 1}   Constrained=Yes")]);
        t.Add("AREA DESIGN PROCEDURES", [.. areas.Select((_, i) => $"Area={i + 1}   DesignProc=\"Concrete Shell Design\"")]);

        var m2 = S2kReader.Read(t.Text(), string.IsNullOrWhiteSpace(f.Title) ? "Model" : f.Title.Trim()).Model;
        m2.Source = null;
        m2.Target = "sap2000";
        return m2;
    }

    private static (int N, double X, double Y, double Z) Put(int n, (double X, double Y, double Z) p) => (n, Math.Round(p.X, 9), Math.Round(p.Y, 9), Math.Round(p.Z, 9));

    /// <summary>A joint's share of the top edge's length: half of each edge space beside it (a corner half a space from
    /// each side). Read from the Bottom Section export: 0.3175 m on the long sides, 0.3302 m on the short ones, their
    /// half-sum at a corner, each times the total over the perimeter. The spaces are the edge's own (a slab with holes
    /// has its own spacing along the edge).</summary>
    private static double Share(double x, double y, double lc, double wc, List<(int N, double X, double Y, double Z)> ring)
    {
        bool xEnd = Math.Abs(x) < Tol || Math.Abs(x - lc) < Tol, yEnd = Math.Abs(y) < Tol || Math.Abs(y - wc) < Tol;
        double Half(IEnumerable<double> along, double at)
        {
            var v = along.Distinct().OrderBy(a => a).ToList();
            var i = v.FindIndex(a => Math.Abs(a - at) < Tol);
            return ((i > 0 ? at - v[i - 1] : 0) + (i >= 0 && i + 1 < v.Count ? v[i + 1] - at : 0)) / 2;
        }
        // Along a side the joint has both neighbours; at a corner only one on each side.
        var alongX = yEnd ? Half(ring.Where(j => Math.Abs(j.Y - y) < Tol).Select(j => j.X), x) : 0;
        var alongY = xEnd ? Half(ring.Where(j => Math.Abs(j.X - x) < Tol).Select(j => j.Y), y) : 0;
        return alongX + alongY;
    }

    /// <summary>A hole of the Hole Data table: its centre, X and Y size (a circle's diameter is its X size) and type.</summary>
    private sealed record Hole(double X, double Y, double Sx, double Sy, bool Circle)
    {
        // SAP2000's band round a hole: a quarter of the hole's shorter side all round (batch4: 0.0762 round a 0.3048 hole,
        // 0.05 round 0.2 x 0.3, 0.1524 round 0.6096), and its ring elements half of that.
        public double E => Math.Min(Sx, Sy) / 4;
        public double X0 => X - Sx / 2 - E;
        public double X1 => X + Sx / 2 + E;
        public double Y0 => Y - Sy / 2 - E;
        public double Y1 => Y + Sy / 2 + E;
    }

    private static List<Hole> Holes(SapTemplates.Form f, string type, double lc, double wc)
    {
        var count = f.N("holes", 2);
        if (count < 0 || count != Math.Floor(count)) throw new ArgumentException("Number of Holes is a whole number, 0 or more.");
        var list = new List<Hole>();
        for (var i = 1; i <= (int)count; i++)
        {
            double? Row(double first, double second) => i == 1 ? first : i == 2 ? second : null;
            double H(string name, double? fallback)
            {
                if (f.Values.TryGetValue($"hole{i}_{name}", out var v) && double.IsFinite(v)) return v;
                return fallback ?? throw new ArgumentException($"Hole {i} needs hole{i}_{name}: only the two holes SAP2000 starts with have defaults.");
            }
            if (H("active", 0) == 0) continue;
            if (type is "Riser" or "3-Sided Bridge") throw new ArgumentException($"A {type} has no Hole Data; leave the holes inactive.");
            // SAP2000's two default rows (its Top Slab form, 2026-12-04): Rectangular 0.3048 square at x 0.2286 and 3.429, y 0.9144.
            var circle = H("circular", 0) != 0;
            double x = H("x", Row(0.2286, 3.429)), y = H("y", Row(0.9144, 0.9144)), sx = H("size_x", Row(0.3048, 0.3048)), sy = circle ? sx : H("size_y", Row(0.3048, 0.3048));
            if (!(sx > 0) || !(sy > 0)) throw new ArgumentException($"Hole {i}'s sizes must be above 0.");
            var h = new Hole(x, y, sx, sy, circle);
            // The band may reach the plate's edge (SAP2000's default hole at x 0.2286 does, batch3 tpl-ugtopslab-hole1), not pass it.
            if (h.X0 < -1e-6 || h.Y0 < -1e-6 || h.X1 > lc + 1e-6 || h.Y1 > wc + 1e-6)
                throw new ArgumentException($"Hole {i} and the band SAP2000 meshes round it ({Num(h.E)} wide) must stay inside the plate ({Num(lc)} by {Num(wc)}).");
            foreach (var o in list)
                if (h.X0 < o.X1 - Tol && o.X0 < h.X1 - Tol && h.Y0 < o.Y1 - Tol && o.Y0 < h.Y1 - Tol)
                    throw new ArgumentException($"Hole {i} is too close to another hole: the bands SAP2000 meshes round them would overlap.");
            list.Add(h);
        }
        return list;
    }

    /// <summary>
    /// A plate with holes, laid out as SAP2000 26.3 lays it out (its exports with holes, 2026-12-04,
    /// pc-captures/templates/batch4): the band round each hole cuts the plate into zones along X and Y; each zone is
    /// meshed evenly on its own, the band round a rectangular hole into a ring two elements deep (corners square, the
    /// sides cut evenly), round a circle into 12 quads from the circle out to the band's square with a triangle at
    /// each corner; the zones meet without sharing joints and every plate gets SAP2000's edge constraint so they stay
    /// joined. SAP2000's counts in each zone change with float rounding and with where the hole sits (6 or 7 along the
    /// side of the same hole), so the Engine uses its own: no element longer than the plate's own spacing, and round a
    /// hole no longer than the ring's depth (Ahmed 2026-12-04 chose "SAP2000's layout, Engine's counts").
    /// </summary>
    private static List<(double X, double Y)[]> HolePlate(List<Hole> holes, double lc, double wc, double dx, double dy)
    {
        static double[] Even(double a, double b, int n) => [.. Enumerable.Range(0, n + 1).Select(i => i == n ? b : a + i * ((b - a) / n))];
        static int Cut(double length, double size) => Math.Max(1, (int)Math.Ceiling(length / size - 1e-9));
        // The zone lines: the plate's edges and each band's, a band line on an edge taken as the edge.
        static List<double> Lines(double end, IEnumerable<double> band)
        {
            var v = new List<double> { 0, end };
            foreach (var b in band.OrderBy(b => b)) if (v.All(o => Math.Abs(o - b) > 1e-6)) v.Add(b);
            return [.. v.OrderBy(o => o)];
        }
        var xl = Lines(lc, holes.SelectMany(h => new[] { h.X0, h.X1 }));
        var yl = Lines(wc, holes.SelectMany(h => new[] { h.Y0, h.Y1 }));
        var areas = new List<(double, double)[]>();
        for (var i = 0; i + 1 < xl.Count; i++)
            for (var j = 0; j + 1 < yl.Count; j++)
            {
                double a = xl[i], b = xl[i + 1], c = yl[j], d = yl[j + 1];
                var h = holes.FirstOrDefault(o => Math.Abs(o.X0 - a) < 1e-6 && Math.Abs(o.X1 - b) < 1e-6 && Math.Abs(o.Y0 - c) < 1e-6 && Math.Abs(o.Y1 - d) < 1e-6);
                if (h is null)
                {
                    var xs = Even(a, b, Cut(b - a, dx));
                    var ys = Even(c, d, Cut(d - c, dy));
                    for (var p = 0; p + 1 < xs.Length; p++)
                        for (var q = 0; q + 1 < ys.Length; q++)
                            areas.Add([(xs[p], ys[q]), (xs[p + 1], ys[q]), (xs[p + 1], ys[q + 1]), (xs[p], ys[q + 1])]);
                }
                else if (!h.Circle)
                {
                    var s = h.E / 2;
                    double hx0 = h.X - h.Sx / 2, hx1 = h.X + h.Sx / 2, hy0 = h.Y - h.Sy / 2, hy1 = h.Y + h.Sy / 2;
                    double[] xs = [a, a + s, .. Even(hx0, hx1, Cut(h.Sx, s)), hx1 + s, b];
                    double[] ys = [c, c + s, .. Even(hy0, hy1, Cut(h.Sy, s)), hy1 + s, d];
                    for (var p = 0; p + 1 < xs.Length; p++)
                        for (var q = 0; q + 1 < ys.Length; q++)
                        {
                            if (xs[p] > hx0 - Tol && xs[p + 1] < hx1 + Tol && ys[q] > hy0 - Tol && ys[q + 1] < hy1 + Tol) continue;
                            areas.Add([(xs[p], ys[q]), (xs[p + 1], ys[q]), (xs[p + 1], ys[q + 1]), (xs[p], ys[q + 1])]);
                        }
                }
                else
                {
                    // Twelve 30 degree segments, each from the circle out to the band's square (batch4: 12 for both the
                    // 0.3048 and the 0.6096 circle), and the square's corners as triangles.
                    double r = h.Sx / 2, b2 = r + h.E;
                    (double, double) On(double t) => (h.X + r * Math.Cos(t), h.Y + r * Math.Sin(t));
                    (double, double) Out(double t) { double co = Math.Cos(t), si = Math.Sin(t), m = Math.Max(Math.Abs(co), Math.Abs(si)); return (h.X + b2 * Snap(co / m), h.Y + b2 * Snap(si / m)); }
                    static double Snap(double v) => Math.Abs(v) < 1e-12 ? 0 : Math.Abs(Math.Abs(v) - 1) < 1e-12 ? Math.Sign(v) : v;
                    for (var k = 0; k < 12; k++)
                    {
                        double t0 = k * Math.PI / 6, t1 = (k + 1) * Math.PI / 6;
                        areas.Add([On(t1), On(t0), Out(t0), Out(t1)]);
                        // A corner of the square lies between the two outer points (at 45, 135, 225 and 315 degrees).
                        if (k % 3 == 1) areas.Add([Out(t1), Out(t0), (h.X + b2 * Math.Sign(Math.Cos((t0 + t1) / 2)), h.Y + b2 * Math.Sign(Math.Sin((t0 + t1) / 2)))]);
                    }
                }
            }
        return areas;
    }

    private static string Letters(int i)
    {
        var s = "";
        for (i++; i > 0; i = (i - 1) / 26) s = (char)('A' + (i - 1) % 26) + s;
        return s;
    }

    private static string Num(double v) => (Math.Abs(v) < 1e-15 ? 0 : v).ToString("R", CultureInfo.InvariantCulture);

    private sealed class Tables
    {
        private readonly StringBuilder sb = new("File CSI ProMax template\r\n \r\n");
        public void Add(string name, params string[] rows)
        {
            sb.Append("TABLE:  \"").Append(name).Append("\"\r\n");
            foreach (var r in rows) sb.Append("   ").Append(r).Append("\r\n");
            sb.Append(" \r\n");
        }
        public string Text() => sb.ToString() + "END TABLE DATA\r\n";
    }
}
