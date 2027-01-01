using System.Buffers.Binary;
using CsiProMax.E2k;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The user hinge properties of an .EDB as ETABS's own text file has them ($ FRAME HINGE PROPERTIES), so an .e2k exported
/// from one keeps them (2026-12-31). The words and their places are those of ETABS 23.2's text beside its .EDB of the same
/// hinges (GP9a to GP9f, 2026-12-23: a value of its own in every field). A hinge with a choice no text of ETABS's has shown
/// gives no lines, and the export names it.
/// </summary>
public static class EdbHingeText
{
    static readonly Dictionary<long, string> Dofs = new()
    {
        [1] = "P", [2] = "V2", [3] = "V3", [4] = "T", [5] = "M2", [6] = "M3", [7] = "PM2", [8] = "PM3", [9] = "M2M3", [10] = "PM2M3",
        [11] = "FiberPM2M3", [12] = "FiberPM3", [13] = "Parametric Concrete PM2M3", [14] = "Parametric Steel PM2M3",
    };
    // By the number the record keeps, the order of the form's list (EdbSave.HingesInteracting).
    static readonly string[] Surfaces = ["USER", "LRFD", "ASCE4113", "ACI", "MATERIAL", "ASCE4117"], Symmetries = ["Circular", "Doubly Symmetric", "None"];

    /// <summary>A choice ETABS's text has not shown: the hinge is named, not written.</summary>
    sealed class NoWord : Exception;

    sealed class Writer(string name)
    {
        public readonly List<string> Lines = [];
        string line = "";
        public Writer Start() { End(); line = $"  HINGE {E2kText.Quote(name)}  "; return this; }
        public Writer Say(string key, string word) { line += $"{key} {E2kText.Quote(word)}  "; return this; }
        public Writer Bare(string word) { line += word + " "; return this; }
        public Writer Num(string key, double x) { line += $"{key} {E2kText.Number(x)} "; return this; }
        public Writer Nums(string[] keys, IReadOnlyList<Value> from, int at) { for (var i = 0; i < keys.Length; i++) Num(keys[i], from[at + i].Double); return this; }
        public Writer Values(params double[] x) { line += string.Concat(x.Select(v => E2kText.Number(v) + " ")); return this; }
        public void End() { if (line.Length > 0) Lines.Add(line); line = ""; }
    }

    /// <summary>The lines of one hinge property, or null when something of it has no known word.</summary>
    public static List<string>? Lines(Func<long, string?> material, Value hinge)
    {
        try
        {
            var w = new Writer(hinge.Field("Name")!.Text!);
            var type = hinge.Items![2].Number;
            if (!Dofs.TryGetValue(type, out var dof)) return null;
            w.Start();
            if (hinge.Items[3].Number == 1) ForceControlled(w, hinge, type, dof);
            else if (type is 11 or 12) Fiber(w, material, hinge, type, dof);
            else if (type == 13) Concrete(w, hinge, dof);
            else if (type == 14) Steel(w, hinge, dof);
            else if (type >= 7) Interacting(w, hinge, type, dof);
            else Single(w, hinge, type, dof);
            w.End();
            return w.Lines;
        }
        catch (NoWord) { return null; }
    }

    static int High(Value v) => BinaryPrimitives.ReadInt32LittleEndian(v.Bytes.AsSpan(4));
    static List<double> List(Value v) => v.Items?.Select(x => x.Double).ToList() ?? [];

    static bool Curved(Value n) => n.Field("CurveType")!.Number == 2;
    static void Type(Writer w, Value n, bool moment) => w.Say("TYPE", Curved(n) ? moment ? "Moment-Curvature" : "Stress-Strain" : moment ? "Moment-Rotation" : "Force-Displacement");
    static void Length(Writer w, Value n) { if (Curved(n)) w.Num(n.Items![11].Number == 0 ? "HINGELENGTH" : "HINGERELLENGTH", n.Items[10].Double); }
    static void Between(Writer w, Value n)
    {
        if (n.Items![0].Number != 0) w.Say("BCPOINTSEXPOSED", "Yes");
        if (n.Items[1].Number != 0) w.Say("CDPOINTSEXPOSED", "Yes");
    }

    static void Single(Writer w, Value hinge, long type, string dof)
    {
        var n = hinge.Field("Nonlinear")!;
        var f = n.Items!;
        var h = n.Field("Hysteresis")!.Items!;
        var moment = type >= 4;
        w.Say("BEHAVIOR", "Deformation Controlled").Say("DOF", dof);
        Type(w, n, moment);
        Length(w, n);
        if (h[5].Number == 1) w.Say("BEYONDPOINTE", "Extrapolate");
        switch (High(h[11]))
        {
            case 0: break; // isotropic, which ETABS leaves unsaid
            case 1: w.Say("HYSTYPE", "Kinematic"); break; // H1 and H2 of 2026-12-31, as Takeda, Concrete and the unsymmetric BRB Hardening
            case 2: w.Say("HYSTYPE", "Takeda"); break;
            case 4: w.Say("HYSTYPE", "Concrete").Num("ENERGYDEGFACT", h[19].Double); break;
            case 5 when h[18].Number == 0:
                w.Say("HYSTYPE", "BRB Hardening").Say("BRBSYM", "No");
                foreach (var (side, from) in new[] { ("TEN", 0), ("COMP", 4) }) w.Nums(["BRBHARDFACT" + side, "BRBMAXSTRAIN" + side, "BRBACCUMSTRAIN" + side, "BRBPROPORTION" + side], h[17].Items!, from);
                break;
            case 3: w.Say("HYSTYPE", "Pivot").Nums(["ALPHA1", "ALPHA2", "BETA1", "BETA2", "ETA"], h, 12); break;
            case 5 when h[18].Number == 1: w.Say("HYSTYPE", "BRB Hardening").Say("BRBSYM", "Yes").Nums(["BRBHARDFACTTEN", "BRBMAXSTRAINTEN", "BRBACCUMSTRAINTEN", "BRBPROPORTIONTEN"], h[17].Items!, 0); break;
            case 6 when h[21].Number == 1:
                w.Say("HYSTYPE", "Degrading").Say("DEGRADINGSYM", "Yes").Nums(["DEGRADINGENERFACTYIELDTEN", "DEGRADINGENERFACTMODDEFTEN", "DEGRADINGENERFACTMAXDEFTEN", "DEGRADINGMODDEFLEVELTEN", "DEGRADINGMAXDEFLEVELTEN", "DEGRADINGACCDEFWTFACTTEN"], h[20].Items!, 0)
                    .Num("DEGRADINGSTIFFWTFACT", h[22].Double).Num("DEGRADINGLARGESMALLWTFACT", h[23].Double);
                break;
            default: throw new NoWord();
        }
        Between(w, n);
        var curve = n.Field("Curves")!.Items![0];
        List<double> d = List(curve.Field("Displacement")!), force = List(curve.Field("Force")!);
        if (d.Count != 13 || force.Count != 13) throw new NoWord();
        foreach (var (at, point) in new[] { (0, "-E"), (1, "-D"), (2, "-CD"), (3, "-C"), (4, "-BC"), (5, "-B"), (7, "B"), (8, "BC"), (9, "C"), (10, "CD"), (11, "D"), (12, "E") })
            if (point.Length < 2 || point is not ("BC" or "-BC" or "CD" or "-CD") || f[point.EndsWith("BC", StringComparison.Ordinal) ? 0 : 1].Number != 0)
                w.Start().Bare($"\"{point}\" ").Values(d[at], force[at]);
        var (forceWord, dispWord) = moment ? ("MOMENTSF", Curved(n) ? "CURVATURESF" : "ROTATIONSF") : Curved(n) ? ("STRESSSF", "STRAINSF") : ("FORCESF", "DISPSF");
        bool ownForce = f[4].Number == 0, ownDisp = f[5].Number == 0;
        if (ownForce || ownDisp)
        {
            w.Start();
            foreach (var (side, at) in new[] { ("P", 6), ("N", 8) })
            {
                if (ownForce) w.Num(forceWord + side, f[at].Double);
                if (ownDisp) w.Num(dispWord + side, f[at + 1].Double);
            }
        }
        Accept(w.Start(), curve, true);
    }

    // A force controlled hinge has acceptance values of its own, the curve's fields 6 and 7 (GP9e).
    static void Accept(Writer w, Value curve, bool both, bool force = false)
    {
        w.Nums(["IO", "LS", "CP"], (force ? curve.Items![6] : curve.Field("PositiveAcceptance")!).Items!, 0);
        if (both) w.Nums(["-IO", "-LS", "-CP"], (force ? curve.Items![7] : curve.Field("NegativeAcceptance")!).Items!, 0);
    }

    static Value Surface(Value hinge, long type) => hinge.Field("Interaction" + (type switch { 10 => 1, 7 => 2, 8 => 3, _ => 4 }).ToString(System.Globalization.CultureInfo.InvariantCulture))!;

    static void SurfaceWords(Writer w, Value hinge, long type)
    {
        var s = Surface(hinge, type).Items!;
        if (s[18].Number < 0 || s[18].Number >= Surfaces.Length || type == 9 && s[18].Number == 0) throw new NoWord();
        w.Say("INTSURFACE", Surfaces[s[18].Number]);
        if (type == 9) w.Num("PFORM2M3", s[19].Double);
        else w.Say("PCURVE", s[0].Number == 0 ? "Proportional" : "Plastic");
    }

    /// <summary>The user's own interaction surface: its size, symmetry and scale factors, then point after point of each curve.</summary>
    static void UserSurface(Writer w, Value hinge, long type)
    {
        var s = Surface(hinge, type).Items!;
        if (s[18].Number != 0) return;
        var (curves, points) = ((int)s[1].Number, (int)s[2].Number);
        List<double> p = List(s[6]), m2 = List(s[7]), m3 = List(s[8]);
        if (p.Count != curves * points || m2.Count != p.Count || m3.Count != p.Count) throw new NoWord();
        w.Start();
        if (type is 7 or 8) w.Num("NPOINTS", points).Say("INTSYMMETRIC", s[5].Number == 1 ? "Yes" : throw new NoWord());
        else w.Num("NCURVES", curves).Num("NPOINTS", points).Say("INTSYMMETRYCONDITION", Symmetries[s[4].Number == 1 ? 0 : s[3].Number == 1 ? 1 : 2]);
        w.Num("INTPSCALE", s[15].Double);
        if (type != 8) w.Num("INTM2SCALE", s[16].Double);
        if (type != 7) w.Num("INTM3SCALE", s[17].Double);
        for (var c = 0; c < curves; c++)
            for (var k = 0; k < points; k++)
            {
                w.Start().Bare("INTPOINT").Values(c + 1, k + 1).Num("P", p[k * curves + c]);
                if (type != 8) w.Num("M2", m2[k * curves + c]);
                if (type != 7) w.Num("M3", m3[k * curves + c]);
            }
    }

    static void Interacting(Writer w, Value hinge, long type, string dof)
    {
        var n = hinge.Field("Nonlinear")!;
        var f = n.Items!;
        var h = n.Field("Hysteresis")!.Items!;
        w.Say("BEHAVIOR", "Deformation Controlled").Say("DOF", dof);
        SurfaceWords(w, hinge, type);
        Type(w, n, true);
        Length(w, n);
        if (h[5].Number == 1) w.Say("BEYONDPOINTE", "Extrapolate");
        if (f[5].Number == 0) w.Num(Curved(n) ? throw new NoWord() : "ROTATIONSF", f[7].Double);
        Between(w, n);
        var symmetry = h[0].Number;
        if (type is 7 or 8) w.Say("SYMMETRIC", symmetry == 0 ? "Yes" : "No"); else w.Say("SYMMETRYCONDITION", Symmetries[symmetry]);
        var at = h[type switch { 10 => 1, 7 => 2, 8 => 3, _ => 4 }].Items!;
        if (type != 9) w.Start().Bare("FORCES").Values([.. List(at[2])]);
        if (type is not (7 or 8) && symmetry != 0) w.Start().Bare("ANGLES").Values([.. List(at[3])]);
        var curves = n.Field("Curves")!.Items!;
        for (var c = 0; c < curves.Count; c++)
        {
            List<double> d = List(curves[c].Field("Displacement")!), m = List(curves[c].Field("Force")!);
            // Point B is always 1 at no rotation: the text has no word for another.
            if (d.Count != 13 || m.Count != 13 || (m[7], d[7]) != (1, 0)) throw new NoWord();
            foreach (var (k, point) in new[] { (8, "BC"), (9, "C"), (10, "CD"), (11, "D"), (12, "E") })
                if (point.Length == 1 || f[k == 8 ? 0 : 1].Number != 0) w.Start().Bare($"\"{point}\" ").Values(c + 1, d[k], m[k]);
        }
        for (var c = 0; c < curves.Count; c++) w.Start().Bare("ACCEPTANCE").Values([c + 1, .. List(curves[c].Field("PositiveAcceptance")!)]);
        UserSurface(w, hinge, type);
    }

    static void ForceControlled(Writer w, Value hinge, long type, string dof)
    {
        var n = hinge.Field("Nonlinear")!;
        var h = n.Field("Hysteresis")!.Items!;
        var curve = n.Field("Curves")!.Items![0];
        var drops = BinaryPrimitives.ReadInt32LittleEndian(h[11].Bytes) != 0;
        w.Say("BEHAVIOR", "Force Controlled").Say("DOF", dof);
        if (type >= 7)
        {
            SurfaceWords(w, hinge, type);
            w.Num("CAPACITYFACTOR", h[7].Double);
            if (drops) w.Say("FCLOSESCAPACITY", "Yes");
            Accept(w, curve, false, true);
            UserSurface(w, hinge, type);
            return;
        }
        var symmetric = n.Items![14].Number == 1;
        w.Say("SYMMETRIC", symmetric ? "Yes" : "No");
        if (h[6].Number == 2) { w.Num("FCFORCEP", h[9].Double); if (!symmetric) w.Num("FCFORCEN", h[10].Double); }
        else if (symmetric) w.Num("FCPROPORTIONP", h[7].Double);
        else throw new NoWord(); // no text has shown a proportion of the negative side
        if (drops) w.Say("FCLOSESCAPACITY", "Yes");
        Accept(w, curve, !symmetric, true);
    }

    /// <summary>A fiber hinge's length in ETABS's words.</summary>
    internal static string LengthOf(Value hinge) => hinge.Field("Nonlinear")!.Items is { Count: > 11 } n ? $"{(n[11].Number == 0 ? "HINGELENGTH" : "HINGERELLENGTH")} {E2kText.Number(n[10].Double)}" : "HINGERELLENGTH 1";

    static void Fiber(Writer w, Func<long, string?> material, Value hinge, long type, string dof)
    {
        var n = hinge.Field("Nonlinear")!.Items!;
        var own = hinge.Field("FiberHinge")!;
        var section = own.Items![0].Number == 1;
        w.Say("DOF", dof).Say("FROMSECTION", section ? "Yes" : "No").Num(n[11].Number == 0 ? "HINGELENGTH" : "HINGERELLENGTH", n[10].Double);
        foreach (var fiber in section ? [] : own.Field("Fibers")!.Items ?? [])
        {
            // The number after the coordinates counts the parts that follow: none on a fiber typed in, one on one ETABS made (WH3, 2026-12-31),
            // and its text says the same of both.
            if (fiber.Items![5].Number != (fiber.Field("Stresses")?.Items?.Count ?? 0) || material(fiber.Field("Material")!.Number) is not { } its) throw new NoWord();
            w.Start().Bare("FIBERDATA").Num("AREA", fiber.Field("Area")!.Double);
            if (type == 11) w.Num("COORD3", fiber.Field("Coord3")!.Double);
            w.Num("COORD2", fiber.Field("Coord2")!.Double).Say("MATERIAL", its).Say("SSCURVE", " ");
        }
    }

    static string[] Four(string head) => [head + "TENSION", head + "COMPRESSION", head + "BENDING2", head + "BENDING3"];
    static readonly string[] Yield = ["YIELDSURFALPHATENSION2", "YIELDSURFALPHACOMPRESSION2", "YIELDSURFALPHATENSION3", "YIELDSURFALPHACOMPRESSION3", "YIELDSURFBETA", "YIELDSURFGAMMA"];

    static void Degradation(Writer w, List<Value> own, int option, int levels, int energies)
    {
        w.Say("CYCLICDEGRADATIONTYPE", own[option].Number switch { 0 => "None", 1 => "BUCDE Points", 2 => "User Points", _ => throw new NoWord() });
        if (own[option].Number == 0) return;
        w.Nums(["CYCDEGPOINT1BENDING2DEFORM", "CYCDEGPOINT2BENDING2DEFORM", "CYCDEGPOINT3BENDING2DEFORM", "CYCDEGPOINT1BENDING3DEFORM", "CYCDEGPOINT2BENDING3DEFORM", "CYCDEGPOINT3BENDING3DEFORM"], own, levels)
            .Nums(["CYCDEGPOINTBENERGY", "CYCDEGPOINTUOR1ENERGY", "CYCDEGPOINTCOR2ENERGY", "CYCDEGPOINTDOR3ENERGY", "CYCDEGPOINTEENERGY"], own, energies);
    }

    static void Concrete(Writer w, Value hinge, string dof)
    {
        var n = hinge.Field("Nonlinear")!;
        var v = hinge.Field("ParametricConcrete")!.Items!;
        w.Say("DOF", dof);
        Type(w, n, true);
        Length(w, n);
        w.Start().Say("USEYIELDFORCEASSF", v[0].Number == 1 ? "Yes" : "No");
        if (v[0].Number != 1) w.Nums(Four("FORCESF"), v, 1);
        w.Nums(Four("DEFORMSF"), v, 5);
        w.Start().Nums(Yield, v, 9);
        bool three = v[15].Number == 3, loss = v[16].Number != 0;
        w.Start().Say("CURVESHAPE", three ? "Trilinear" : "EPP").Say("ISSTRENGTHLOSS", loss ? "Yes" : "No");
        if (three) w.Num("FORCEUOVERB", v[17].Double);
        if (loss) w.Nums(["FORCEDOVERBAXIAL", "FORCEDOVERBBENDING"], v, 18);
        w.Num("AXIALFORCEBALANCEDOVERCOMPSF", v[20].Double);
        if (three) w.Nums(Four("DEFORMU"), v, 21);
        if (loss) w.Nums(["DEFORMCBENDING2", "DEFORMCBENDING3"], v, 25);
        w.Nums(Four("DEFORME"), v, 27);
        if (loss) w.Num("DEFORMDOVERCBENDING", v[31].Double);
        Degradation(w.Start(), v, 32, 33, 39);
        var dependent = v[44].Number == 3;
        w.Start().Say("DEFORMATIONCAPACITYTYPE", dependent ? "Dependent on P and V" : "Independent of P and V");
        if (dependent) w.Nums(["DEFCAPPU", "DEFCAPPL", "DEFCAPVU", "DEFCAPVL"], v, 45);
        foreach (var (level, at) in new[] { ("IO", 49), ("LS", 53), ("CP", 57) })
            if (dependent) w.Nums(["DEFCAPBENDING3PUVULEVEL" + level, "DEFCAPBENDING3PUVLLEVEL" + level, "DEFCAPBENDING3PLVULEVEL" + level, "DEFCAPBENDING3PLVLLEVEL" + level], v, at);
            else w.Num("DEFCAPBENDING3LEVEL" + level, v[at].Double);
        w.Num("DEFCAPBENDING2OVERBENDING3", v[61].Double);
    }

    static void Steel(Writer w, Value hinge, string dof)
    {
        var n = hinge.Field("Nonlinear")!;
        var v = hinge.Field("ParametricSteel")!.Items!;
        w.Say("DOF", dof);
        Type(w, n, true);
        Length(w, n);
        w.Say("USEYIELDFORCEASSF", v[0].Number == 1 ? "Yes" : "No");
        if (v[0].Number != 1) w.Nums(Four("FORCESF"), v, 1);
        w.Say("USEYIELDDEFORMATIONASSF", v[5].Number == 1 ? "Yes" : "No");
        if (v[5].Number != 1) w.Nums(Four("DEFORMSF"), v, 6);
        bool three = v[16].Number == 3, byP = v[17].Number == 2, loss = v[17].Number != 0;
        w.Start().Nums(Yield, v, 10).Say("CURVESHAPE", three ? "Trilinear" : "EPP").Say("STRENGTHLOSSTYPE", v[17].Number switch { 0 => "None", 1 => "Independent of P", 2 => "Dependent on P", _ => throw new NoWord() });
        if (byP) w.Nums(["PUOVERCOMPSF", "PLOVERCOMPSF"], v, 21);
        if (three) w.Num("FORCEUOVERB", v[23].Double);
        if (loss) w.Nums(byP ? ["FORCEATPUDOVERBAXIAL", "FORCEATPUDOVERBBENDING", "FORCEATPLDOVERBAXIAL", "FORCEATPLDOVERBBENDING"] : ["FORCEDOVERBAXIAL", "FORCEDOVERBBENDING"], v, 24);
        if (three) w.Nums(Four("DEFORMU"), v, 28);
        if (loss) w.Nums(byP ? ["DEFORMATPUCBENDING2", "DEFORMATPUCBENDING3", "DEFORMATPLCBENDING2", "DEFORMATPLCBENDING3"] : ["DEFORMCBENDING2", "DEFORMCBENDING3"], v, 32);
        w.Nums(Four("DEFORME"), v, 36);
        if (loss) w.Nums(byP ? ["DEFORMATPUDOVERCBENDING", "DEFORMATPLDOVERCBENDING"] : ["DEFORMDOVERCBENDING"], v, 40);
        Degradation(w, v, 42, 43, 49);
        var dependent = v[54].Number == 2;
        w.Start().Say("DEFORMATIONCAPACITYTYPE", dependent ? "Dependent on P" : "Independent of P");
        if (dependent) w.Nums(["DEFCAPPU", "DEFCAPPL"], v, 55);
        foreach (var (level, at) in new[] { ("IO", 57), ("LS", 59), ("CP", 61) })
            if (dependent) w.Nums(["DEFCAPBENDING3PULEVEL" + level, "DEFCAPBENDING3PLLEVEL" + level], v, at);
            else w.Num("DEFCAPBENDING3LEVEL" + level, v[at].Double);
        w.Num("DEFCAPBENDING2OVERBENDING3", v[63].Double);
    }
}
