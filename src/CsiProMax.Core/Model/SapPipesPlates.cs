using System.Globalization;
using System.Text;
using CsiProMax.S2k;

namespace CsiProMax.Model;

/// <summary>
/// SAP2000 26.3's File > New Model > Pipes and Plates (its "Plates and Pipes Templates" form, which SAP2000 runs in a
/// second window of its own). What was captured on Ahmed's PC is a Straight pipe (2026-12-04,
/// pc-captures/templates/batch3/tpl-pipesplates.s2k and the form pictures beside it). The pipe runs along X from 0 to
/// its length; its rings are in the Y-Z plane, starting at the top (0, 0, D/2) and turning towards +Y; each ring has the
/// radial meshes, each length the mesh size along it; one shell section T{thickness} of A992Fy50, load pattern DEAD,
/// no supports. Added to a model (SF1-pipe, 2026-12-23) it is the same joints and areas, its section Cyan, and no grid
/// lines or coordinate system of its own. The other pipe types, tubes, transitions, plates and connections are built from their
/// own sizes (SapPipeMesh) and named as not compared with SAP2000, whose form stops answering on them. Lengths in m.
/// </summary>
public static class SapPipesPlates
{
    public const string Kind = "sap_pipes_plates";
    public static readonly string[] Types = ["Straight Pipe", .. SapPipeMesh.Types];

    /// <summary>What an answer says of a component SAP2000 has no model of: nothing for the Straight pipe with open ends.</summary>
    public static string? NotProven(SapTemplates.Form f) => string.IsNullOrWhiteSpace(f.Type) || f.Type.Equals(Types[0], StringComparison.OrdinalIgnoreCase) && f.N("close_ends", 0) == 0 ? null
        : "Its sizes are the form's; its mesh is the Engine's own and has not been compared with SAP2000, whose own form stopped answering on this component.";

    public static StructuralModel Build(SapTemplates.Form f, string type)
    {
        var meshed = type == Types[0] ? null : SapPipeMesh.Make(f, type);
        double d = f.Len("diameter", 0.3), length = f.Len("length", 0.6), t = f.Len("thickness", 0.01), size = f.Len("mesh_size", 0.06);
        var radial = f.Count("radial_meshes", 24, 3);
        // The pipe is cut into whole spaces of the mesh size (0.6 / 0.06 = 10 in the export); a length that is not a whole
        // number of them was not captured, so it is refused rather than rounded a guessed way.
        var along = length / size;
        if (meshed is null && Math.Abs(along - Math.Round(along)) > 1e-6 || meshed is null && along < 0.5) throw new ArgumentException("The pipe's length must be a whole number of mesh sizes along it.");
        var n = (int)Math.Round(along);
        var r = d / 2;

        var joints = new Dictionary<(long, long, long), (int N, double X, double Y, double Z)>();
        int J(double x, double y, double z)
        {
            var key = ((long)Math.Round(x * 1e9), (long)Math.Round(y * 1e9), (long)Math.Round(z * 1e9));
            if (!joints.TryGetValue(key, out var j)) joints[key] = j = (joints.Count + 1, x, y, z);
            return j.N;
        }
        (double Y, double Z) Ring(int k) { var a = 2 * Math.PI * (k % radial) / radial; return (r * Math.Sin(a), r * Math.Cos(a)); }
        // Locate in Model... (the component along its own axes 1, 2, 3), then Locate... (everything along X, Y, Z).
        var o = f.Origin ?? new double[6];
        if (o.Length != 6 || o.Any(v => !double.IsFinite(v))) throw new ArgumentException("The origin is [X, Y, Z, about Z, about Y, about X].");
        var own = Located(f, [f.N("own_move_1", 0), f.N("own_move_2", 0), f.N("own_move_3", 0)], [f.N("own_turn_1", 0), f.N("own_turn_2", 0), f.N("own_turn_3", 0)], ["own_scale_1", "own_scale_2", "own_scale_3"], ["own_mirror_12", "own_mirror_13", "own_mirror_23"]);
        var all = Located(f, [o[0], o[1], o[2]], [o[5], o[4], o[3]], ["scale_x", "scale_y", "scale_z"], ["mirror_xy", "mirror_xz", "mirror_yz"]);
        (double X, double Y, double Z) Place((double X, double Y, double Z) p) { if (own is not null) p = own(p); return all is not null ? all(p) : p; }
        double X(int i) => i == n ? length : i * (length / n);
        // Each area as SAP2000 orders its corners: along the pipe, then round the ring.
        var areas = new List<int[]>();
        var thick = new List<double>();
        foreach (var (c, own1) in meshed ?? []) { areas.Add([.. c.Select(p => J(p.X, p.Y, p.Z)).Distinct()]); thick.Add(own1); }
        for (var i = 0; meshed is null && i < n; i++)
            for (var k = 0; k < radial; k++)
            {
                var (y0, z0) = Ring(k);
                var (y1, z1) = Ring(k + 1);
                areas.Add([J(X(i), y0, z0), J(X(i + 1), y0, z0), J(X(i + 1), y1, z1), J(X(i), y1, z1)]);
                thick.Add(t);
            }
        // Close Ends: a plate over each end, in rings of the mesh size round its middle. No save of SAP2000's has one (NotProven).
        if (meshed is null && f.N("close_ends", 0) != 0)
            for (var (e, rings) = (0, Math.Max(1, (int)Math.Ceiling(r / size - 1e-6))); e < 2; e++)
                for (var i = 0; i < rings; i++)
                    for (var k = 0; k < radial; k++)
                    {
                        int At(int q, int s) { var (y, z) = Ring(s); return J(X(e * n), y * q / rings, z * q / rings); }
                        int[] c = [At(i, k), At(i + 1, k), At(i + 1, k + 1), At(i, k + 1)];
                        areas.Add([.. c.Distinct()]); thick.Add(t);
                    }

        // The section's name is its thickness in the units the form shows; a model it is added to has its own.
        string Section(double t) => "T" + Num(f.Host is { } host ? Math.Round(host.FromMetres(t), 9) : t);
        var tb = new Tables();
        tb.Add("PROGRAM CONTROL", "ProgramName=SAP2000   Version=26.3.0   CurrUnits=\"KN, m, C\"");
        tb.Add("ACTIVE DEGREES OF FREEDOM", "UX=Yes   UY=Yes   UZ=Yes   RX=Yes   RY=Yes   RZ=Yes");
        tb.Add("COORDINATE SYSTEMS", "Name=GLOBAL   Type=Cartesian   X=0   Y=0   Z=0   AboutZ=0   AboutY=0   AboutX=0");
        var places = joints.Values.OrderBy(j => j.N).Select(j => { var (x, y, z) = Place((j.X, j.Y, j.Z)); return (j.N, X: x, Y: y, Z: z); }).ToList();
        if (f.Gridlines)
        {
            // Its grid, without grid IDs: the first and the last joint along each axis, and 0 when the pipe passes it, in GLOBAL however
            // it is located (CK4-pipe-located and CK4-pipe-A2 to G, 2026-12-31).
            var g = new List<string>();
            void Line(string axis, double v) => g.Add($"CoordSys=GLOBAL   AxisDir={axis}   XRYZCoord={Num(v)}   LineType=Primary   LineColor=Gray8Dark   Visible=Yes   BubbleLoc=End");
            foreach (var (axis, at) in new (string, List<double>)[] { ("X", [.. places.Select(p => p.X)]), ("Y", [.. places.Select(p => p.Y)]), ("Z", [.. places.Select(p => p.Z)]) })
                foreach (var v in at.Min() < -1e-9 && at.Max() > 1e-9 ? new[] { at.Min(), 0, at.Max() } : [at.Min(), at.Max()]) Line(axis, v);
            tb.Add("GRID LINES", [.. g]);
        }
        tb.Add("MATERIAL PROPERTIES 01 - GENERAL",
            "Material=4000Psi   Type=Concrete   Grade=\"f'c 4000 psi\"   SymType=Isotropic   TempDepend=No   Color=Gray8Dark",
            "Material=A992Fy50   Type=Steel   Grade=\"Grade 50\"   SymType=Isotropic   TempDepend=No   Color=Yellow");
        tb.Add("MATERIAL PROPERTIES 02 - BASIC MECHANICAL PROPERTIES",
            "Material=4000Psi   UnitWeight=23.563121616185445   UnitMass=2.402769605589257   E1=24855578.06005177   G12=10356490.858354904   U12=0.2   A1=9.899999527931235E-06",
            "Material=A992Fy50   UnitWeight=76.97286394226482   UnitMass=7.849047379959921   E1=199947978.79595757   G12=76903068.76767598   U12=0.3   A1=1.1699999442100551E-05");
        tb.Add("MATERIAL PROPERTIES 03A - STEEL DATA",
            "Material=A992Fy50   Fy=344737.8944757889   Fu=448159.2628185256   EffFy=379211.6839233678   EffFu=492975.1891003782   SSCurveOpt=Simple   SSHysType=Kinematic   SHard=0.015   SMax=0.11   SRup=0.17   FinalSlope=-0.1   CoupModType=\"Von Mises\"");
        tb.Add("MATERIAL PROPERTIES 03B - CONCRETE DATA",
            "Material=4000Psi   Fc=27579.031558063114   eFc=27579.031558063114   LtWtConc=No   SSCurveOpt=Mander   SSHysType=Takeda   SFc=0.00221914   SCap=0.005   FinalSlope=-0.1   FAngle=0   DAngle=0   CoupModType=\"Modified Darwin-Pecknold\"");
        tb.Add("AREA SECTION PROPERTIES", [.. thick.Distinct().Select(t => $"Section={Section(t)}   Material=A992Fy50   MatAngle=0   AreaType=Shell   Type=Shell-Thin   DrillDOF=Yes   Thickness={Num(t)}   BendThick={Num(t)}   Color={(f.Host is null ? "Blue" : "Cyan")}   F11Mod=1   F22Mod=1   F12Mod=1   M11Mod=1   M22Mod=1   M12Mod=1   V13Mod=1   V23Mod=1   MMod=1   WMod=1")]);
        tb.Add("LOAD PATTERN DEFINITIONS", "LoadPat=DEAD   DesignType=Dead   SelfWtMult=1");
        tb.Add("LOAD CASE DEFINITIONS",
            "Case=DEAD   Type=LinStatic   InitialCond=Zero   DesTypeOpt=\"Prog Det\"   DesignType=Dead   DesActOpt=\"Prog Det\"   DesignAct=Non-Composite   AutoType=None   RunCase=Yes   CaseStatus=\"Not Run\"",
            "Case=MODAL   Type=LinModal   InitialCond=Zero   DesTypeOpt=\"Prog Det\"   DesignType=Other   DesActOpt=\"Prog Det\"   DesignAct=Other   AutoType=None   RunCase=Yes   CaseStatus=\"Not Run\"");
        tb.Add("CASE - STATIC 1 - LOAD ASSIGNMENTS", "Case=DEAD   LoadType=\"Load pattern\"   LoadName=DEAD   LoadSF=1");
        tb.Add("CASE - MODAL 1 - GENERAL", "Case=MODAL   ModeType=Eigen   MaxNumModes=12   MinNumModes=1   EigenShift=0   EigenCutoff=0   EigenTol=1E-09   AutoShift=Yes");
        tb.Add("GROUPS 1 - DEFINITIONS", "GroupName=ALL   Selection=Yes   SectionCut=Yes   Steel=Yes   Concrete=Yes   Aluminum=Yes   ColdFormed=Yes   Stage=Yes   Bridge=Yes   AutoSeismic=No   AutoWind=No   SelDesSteel=No   SelDesAlum=No   SelDesCold=No   MassWeight=Yes   Color=Red");
        tb.Add("MASS SOURCE", "MassSource=MSSSRC1   Elements=Yes   Masses=Yes   Loads=No   IsDefault=Yes");
        tb.Add("JOINT PATTERN DEFINITIONS", "Pattern=Default");
        tb.Add("JOINT COORDINATES", [.. places.Select(j => $"Joint={j.N}   CoordSys=GLOBAL   CoordType=Cartesian   XorR={Num(j.X)}   Y={Num(j.Y)}   Z={Num(j.Z)}   SpecialJt=No   GlobalX={Num(j.X)}   GlobalY={Num(j.Y)}   GlobalZ={Num(j.Z)}")]);
        tb.Add("CONNECTIVITY - AREA", [.. areas.Select((c, i) => $"Area={i + 1}   NumJoints={c.Length}   " + string.Join("   ", c.Select((j, k) => $"Joint{k + 1}={j}")))]);
        tb.Add("AREA SECTION ASSIGNMENTS", [.. areas.Select((_, i) => $"Area={i + 1}   Section={Section(thick[i])}   MatProp=Default")]);

        var m = S2kReader.Read(tb.Text(), string.IsNullOrWhiteSpace(f.Title) ? "Model" : f.Title.Trim()).Model;
        m.Source = null;
        m.Target = "sap2000";
        return m;
    }

    /// <summary>SAP2000's Locate Component: scaled and mirrored about its axes, turned about the first axis, then the second, then the third,
    /// which turns the other way round (-Z), then moved. CK4-pipe-located (2026-12-31: turned 10, 20 and 30, moved 3, 5 and 2) stands at
    /// SAP2000's own 264 joints to 3E-15 m. No save shows a scale or a mirror yet. Null when nothing is asked.</summary>
    static Func<(double X, double Y, double Z), (double X, double Y, double Z)>? Located(SapTemplates.Form f, double[] move, double[] turn, string[] scales, string[] mirrors)
    {
        var s = scales.Select(k => f.N(k, 1)).ToArray();
        if (s.Any(v => !(v > 0))) throw new ArgumentException("Locate Component: each scale is above 0.");
        // About plane 12 the third axis turns over, about 13 the second, about 23 the first.
        for (var i = 0; i < 3; i++) if (f.N(mirrors[i], 0) != 0) s[2 - i] = -s[2 - i];
        if (move.All(v => v == 0) && turn.All(v => v == 0) && s.All(v => v == 1)) return null;
        var (sx, cx) = Math.SinCos(turn[0] * Math.PI / 180);
        var (sy, cy) = Math.SinCos(turn[1] * Math.PI / 180);
        var (sz, cz) = Math.SinCos(-turn[2] * Math.PI / 180);
        return p =>
        {
            var (x, y, z) = (p.X * s[0], p.Y * s[1], p.Z * s[2]);
            (y, z) = (y * cx - z * sx, y * sx + z * cx);
            (x, z) = (x * cy + z * sy, -x * sy + z * cy);
            (x, y) = (x * cz - y * sz, x * sz + y * cz);
            return (x + move[0], y + move[1], z + move[2]);
        };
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
