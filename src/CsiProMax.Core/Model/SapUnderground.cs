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
/// Lengths in m, forces in kN.
/// </summary>
public static class SapUnderground
{
    public const string Kind = "sap_underground";
    public static readonly string[] Types = ["Top Slab", "Bottom Slab", "Riser", "Top Section", "Bottom Section", "3-Sided Bridge"];

    // SAP2000's form defaults in kN and m (its US defaults converted: 12 ft by 6 ft by 4 ft, 6 in plates, 12 ft of
    // 120 pcf soil, ka 0.33, water at 10 ft, 80 psf surcharges, 1 kip/ft from the structure above).
    private static readonly Dictionary<string, double> Defaults = new(StringComparer.OrdinalIgnoreCase)
    {
        ["length"] = 3.6576, ["width"] = 1.8288, ["height"] = 1.2192, ["spaces_x"] = 12, ["spaces_y"] = 6, ["spaces_z"] = 4,
        ["top_thickness"] = 0.1524, ["bottom_thickness"] = 0.1524, ["wall_thickness"] = 0.1524, ["k_spring"] = 15708.748,
        ["soil_unit_weight"] = 18.8505, ["overburden"] = 3.6576, ["ka"] = 0.33, ["water_unit_weight"] = 9.8023, ["water_depth"] = 3.048,
        ["water_table"] = 1, ["traffic_q"] = 3.8304, ["surcharge_p"] = 3.8304, ["top_structure_w"] = 14.5939, ["haunch"] = 0, ["holes"] = 0, ["trucks"] = 0,
    };

    /// <summary>The form's boxes for a type, as SAP2000 26.3 shows them, with their defaults.</summary>
    public static IReadOnlyDictionary<string, double> DefaultsFor(string type) => Defaults;

    private const double Tol = 1e-9;

    public static StructuralModel Build(SapTemplates.Form f, string type)
    {
        double N(string k) => f.N(k, Defaults[k]);
        double Pos(string k) { var v = N(k); if (!(v > 0)) throw new ArgumentException($"{k.Replace('_', ' ')} must be above 0."); return v; }
        int Count(string k) => f.Count(k, (int)Defaults[k]);
        // What the default exports do not show yet is refused rather than guessed (Ahmed 2026-12-04: no formats from memory).
        if (Math.Abs(N("haunch")) > Tol) throw new ArgumentException("A 3-Sided Bridge haunch is not matched to SAP2000 yet; leave Haunch Size at 0.");
        if (f.Values.TryGetValue("opening_axis_y", out var oy) && oy != 0) throw new ArgumentException("A 3-Sided Bridge opening along Y is not matched to SAP2000 yet; use the X opening.");
        // Holes make SAP2000 grade its mesh round them (its export with both default holes active, 2026-12-04); that mesh
        // is not matched yet, so a hole is refused, as are the Truck Load tab's trucks (inactive by default).
        if (N("holes") != 0) throw new ArgumentException("Active holes are not matched to SAP2000 yet: SAP2000 grades the mesh round them. Leave the holes inactive (its default).");
        if (N("trucks") != 0) throw new ArgumentException("Active trucks are not matched to SAP2000 yet; leave them inactive (its default).");

        double l = Pos("length"), w = Pos("width"), h = Pos("height");
        int nx = Count("spaces_x"), ny = Count("spaces_y"), nz = Count("spaces_z");
        double tTop = Pos("top_thickness"), tBot = Pos("bottom_thickness"), tWall = Pos("wall_thickness");
        double gamma = Pos("soil_unit_weight"), depth = N("overburden"), ka = N("ka"), gw = N("water_unit_weight"), dw = N("water_depth");
        var water = N("water_table") != 0;
        double q = N("traffic_q"), p = N("surcharge_p"), wTop = N("top_structure_w"), k = Pos("k_spring");

        var t = new Tables();
        // The plates' centre lines: a box's plan grows by one wall thickness (its walls' centres); its height by half the
        // top or bottom plate. Read from the exports: Riser 3.81 x 1.9812 x 1.2192, Top/Bottom Section 3.81 x 1.9812 x
        // 1.2954, 3-Sided Bridge 3.6576 (open along X) x 1.9812 x 1.2954, the slabs 3.6576 x 1.8288.
        bool slab = type is "Top Slab" or "Bottom Slab", walls = !slab, top = type is "Top Slab" or "Top Section" or "3-Sided Bridge",
            floor = type is "Bottom Slab" or "Bottom Section", endWalls = type is "Riser" or "Top Section" or "Bottom Section";
        double lc = slab || type == "3-Sided Bridge" ? l : l + tWall, wc = slab ? w : w + tWall;
        double hc = slab ? 0 : type == "Riser" ? h : type == "Bottom Section" ? h + tBot / 2 : h + tTop / 2;
        double dx = lc / nx, dy = wc / ny, dz = slab ? 0 : hc / nz;
        int zn = slab ? 0 : nz;

        // Grade: the overburden is measured from the top face of the top plate, or from the top of the walls when there is
        // none (the exports' joint pattern values, 2026-12-04).
        double above = depth + (type is "Top Section" or "3-Sided Bridge" ? tTop / 2 : 0);

        string X(int i) => i == nx ? Num(lc) : Num(i * dx);
        double Xv(int i) => i == nx ? lc : i * dx;
        double Yv(int j) => j == ny ? wc : j * dy;
        double Zv(int m) => m == zn ? hc : m * dz;

        // The plates, each area's corners in SAP2000's order (its local 3 axis points into the box on a wall, up on a slab).
        var areas = new List<((double, double, double)[] C, string Section)>();
        if (walls)
            for (var m = 0; m < zn; m++)
            {
                for (var i = 0; i < nx; i++)
                {
                    areas.Add(([(Xv(i + 1), 0, Zv(m)), (Xv(i), 0, Zv(m)), (Xv(i), 0, Zv(m + 1)), (Xv(i + 1), 0, Zv(m + 1))], "WALL"));
                    areas.Add(([(Xv(i), wc, Zv(m)), (Xv(i + 1), wc, Zv(m)), (Xv(i + 1), wc, Zv(m + 1)), (Xv(i), wc, Zv(m + 1))], "WALL"));
                }
                if (endWalls)
                    for (var j = 0; j < ny; j++)
                    {
                        areas.Add(([(0, Yv(j), Zv(m)), (0, Yv(j + 1), Zv(m)), (0, Yv(j + 1), Zv(m + 1)), (0, Yv(j), Zv(m + 1))], "WALL"));
                        areas.Add(([(lc, Yv(j + 1), Zv(m)), (lc, Yv(j), Zv(m)), (lc, Yv(j), Zv(m + 1)), (lc, Yv(j + 1), Zv(m + 1))], "WALL"));
                    }
            }
        if (top || floor)
        {
            var z = top ? hc : 0;
            for (var i = 0; i < nx; i++)
                for (var j = 0; j < ny; j++)
                    areas.Add(([(Xv(i), Yv(j), z), (Xv(i + 1), Yv(j), z), (Xv(i + 1), Yv(j + 1), z), (Xv(i), Yv(j + 1), z)], top ? "TOP" : "FLOOR"));
        }

        var joints = new Dictionary<(long, long, long), (int N, double X, double Y, double Z)>();
        int J(double x, double y, double z)
        {
            var key = ((long)Math.Round(x * 1e6), (long)Math.Round(y * 1e6), (long)Math.Round(z * 1e6));
            if (!joints.TryGetValue(key, out var j)) joints[key] = j = (joints.Count + 1, x, y, z);
            return j.N;
        }
        var conn = areas.Select(a => a.C.Select(c => J(c.Item1, c.Item2, c.Item3)).ToArray()).ToList();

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

        // Load patterns, in SAP2000's order, and the combination it makes.
        var patterns = type switch
        {
            "Top Slab" => new[] { "SELF", "TRAFFIC", "COVSOIL" },
            "Bottom Slab" => ["SELF", "TRAFFIC", "TOP", "COVSOIL"],
            "Riser" => ["SELF", "WATER", "LAT_SUBM_SOIL", "LATSOIL", "LAT_UNI"],
            _ => ["SELF", "WATER", "LAT_SUBM_SOIL", "TRAFFIC", "LATSOIL", "LAT_UNI", "COVSOIL"],
        };
        (string, double)[] combo = type switch
        {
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
        t.Add("COORDINATE SYSTEMS", "Name=GLOBAL   Type=Cartesian   X=0   Y=0   Z=0   AboutZ=0   AboutY=0   AboutX=0");
        if (f.Gridlines)
        {
            var g = new List<string>();
            for (var i = 0; i <= nx; i++) g.Add($"CoordSys=GLOBAL   AxisDir=X   GridID={Letters(i)}   XRYZCoord={X(i)}   LineType=Primary   LineColor=Gray8Dark   Visible=Yes   BubbleLoc=End");
            for (var j = 0; j <= ny; j++) g.Add($"CoordSys=GLOBAL   AxisDir=Y   GridID={j + 1}   XRYZCoord={Num(Yv(j))}   LineType=Primary   LineColor=Gray8Dark   Visible=Yes   BubbleLoc=Start");
            for (var m = 0; m <= zn; m++) g.Add($"CoordSys=GLOBAL   AxisDir=Z   GridID=Z{m + 1}   XRYZCoord={Num(Zv(m))}   LineType=Primary   LineColor=Gray8Dark   Visible=Yes   BubbleLoc=End");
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
        t.Add("LOAD PATTERN DEFINITIONS", [.. patterns.Select(n => $"LoadPat={n}   DesignType={(n == "SELF" ? "Dead" : "Live")}   SelfWtMult={(n == "SELF" ? 1 : 0)}")]);
        if (combo.Length > 0)
            t.Add("COMBINATION DEFINITIONS", [.. combo.Select((c, i) => i == 0
                ? $"ComboName=COMB1   ComboType=\"Linear Add\"   AutoDesign=No   CaseType=\"Linear Static\"   CaseName={c.Item1}   ScaleFactor={Num(c.Item2)}   SteelDesign=None   ConcDesign=None   AlumDesign=None   ColdDesign=None"
                : $"ComboName=COMB1   CaseType=\"Linear Static\"   CaseName={c.Item1}   ScaleFactor={Num(c.Item2)}")]);
        string Case(string n, string type2, string design, string act) =>
            $"Case={n}   Type={type2}   InitialCond=Zero   DesTypeOpt=\"Prog Det\"   DesignType={design}   DesActOpt=\"Prog Det\"   DesignAct={act}   AutoType=None   RunCase=Yes   CaseStatus=\"Not Run\"";
        t.Add("LOAD CASE DEFINITIONS", [Case("SELF", "LinStatic", "Dead", "Non-Composite"), Case("MODAL", "LinModal", "Other", "Other"),
            .. patterns.Skip(1).Select(n => Case(n, "LinStatic", "Live", "\"Short-Term Composite\""))]);
        t.Add("CASE - STATIC 1 - LOAD ASSIGNMENTS", [.. patterns.Select(n => $"Case={n}   LoadType=\"Load pattern\"   LoadName={n}   LoadSF=1")]);
        t.Add("CASE - MODAL 1 - GENERAL", "Case=MODAL   ModeType=Eigen   MaxNumModes=12   MinNumModes=1   EigenShift=0   EigenCutoff=0   EigenTol=1E-09   AutoShift=Yes");
        t.Add("GROUPS 1 - DEFINITIONS", "GroupName=ALL   Selection=Yes   SectionCut=Yes   Steel=Yes   Concrete=Yes   Aluminum=Yes   ColdFormed=Yes   Stage=Yes   Bridge=Yes   AutoSeismic=No   AutoWind=No   SelDesSteel=No   SelDesAlum=No   SelDesCold=No   MassWeight=Yes   Color=Red");
        t.Add("MASS SOURCE", "MassSource=MSSSRC1   Elements=Yes   Masses=Yes   Loads=No   IsDefault=Yes");
        t.Add("JOINT PATTERN DEFINITIONS", !walls ? ["Pattern=Default"] : water ? ["Pattern=Default", "Pattern=LatWater", "Pattern=LatSubmSoil", "Pattern=LatSoil"] : ["Pattern=Default", "Pattern=LatSoil"]);

        var ordered = joints.Values.OrderBy(j => j.N).ToList();
        t.Add("JOINT COORDINATES", [.. ordered.Select(j => $"Joint={j.N}   CoordSys=GLOBAL   CoordType=Cartesian   XorR={Num(j.X)}   Y={Num(j.Y)}   Z={Num(j.Z)}   SpecialJt=No   GlobalX={Num(j.X)}   GlobalY={Num(j.Y)}   GlobalZ={Num(j.Z)}")]);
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
            foreach (var j in ordered)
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
                case "WALL":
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
        if (floor)
        {
            var ringZ = type == "Bottom Section" ? hc : 0;
            var perimeter = 2 * (lc + wc);
            var ring = ordered.Where(j => Math.Abs(j.Z - ringZ) < Tol && OnRing(j.X, j.Y)).ToList();
            var loads = type == "Bottom Slab"
                ? new[] { ("TRAFFIC", q * l * w), ("TOP", wTop * perimeter), ("COVSOIL", cover * l * w) }
                : [("TRAFFIC", q * lc * wc), ("COVSOIL", cover * (lc + tWall) * (wc + tWall))];
            foreach (var (pattern, total) in loads)
                foreach (var j in ring)
                {
                    var share = Share(j.X, j.Y, lc, wc, dx, dy);
                    forces.Add($"Joint={j.N}   LoadPat={pattern}   CoordSys=GLOBAL   F1=0   F2=0   F3={Num(-total * share / perimeter)}   M1=0   M2=0   M3=0");
                }
        }
        if (forces.Count > 0) t.Add("JOINT LOADS - FORCE", [.. forces]);
        if (springs.Count > 0) t.Add("AREA SPRING ASSIGNMENTS", [.. springs]);
        if (uniform.Count > 0) t.Add("AREA LOADS - UNIFORM", [.. uniform]);
        if (pressure.Count > 0) t.Add("AREA LOADS - SURFACE PRESSURE", [.. pressure]);
        t.Add("AREA DESIGN PROCEDURES", [.. areas.Select((_, i) => $"Area={i + 1}   DesignProc=\"Concrete Shell Design\"")]);

        var m2 = S2kReader.Read(t.Text(), string.IsNullOrWhiteSpace(f.Title) ? "Model" : f.Title.Trim()).Model;
        m2.Source = null;
        m2.Target = "sap2000";
        return m2;
    }

    /// <summary>A joint's share of the top edge's length: half of each edge space beside it (a corner half a space from
    /// each side). Read from the Bottom Section export: 0.3175 m on the long sides, 0.3302 m on the short ones, their
    /// half-sum at a corner, each times the total over the perimeter.</summary>
    private static double Share(double x, double y, double lc, double wc, double dx, double dy)
    {
        bool xEnd = Math.Abs(x) < Tol || Math.Abs(x - lc) < Tol, yEnd = Math.Abs(y) < Tol || Math.Abs(y - wc) < Tol;
        return (yEnd ? (xEnd ? dx / 2 : dx) : 0) + (xEnd ? (yEnd ? dy / 2 : dy) : 0);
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
