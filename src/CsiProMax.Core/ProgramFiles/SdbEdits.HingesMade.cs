using System.Buffers.Binary;
namespace CsiProMax.ProgramFiles;

/// <summary>The hinge SAP2000 generates for a frame from a hinge property that is not a deformation controlled hinge of one direction: force
/// controlled, interacting, fibre and parametric (Ahmed 2026-12-23: no refusals left). Learnt from NL4b and NL6 of the PC slot of
/// 2026-12-23 (pc-captures/tonight/results/SAPSAVES26), where SAP2000 26.3 made one of each on a steel I frame: every byte of the
/// property is kept but the values that come from the section, and those are worked out here as SAP2000 has them.</summary>
public sealed partial class SdbEdits
{
    /// <summary>The generated hinge's bytes of a property's on this frame, or a refusal that names what no save shows.</summary>
    byte[] MadeForFrame(byte[] property, string hinge, Value record, string frame, HingeAt at)
    {
        if (HingeBody.Read(property) is not { } h || RowsOf(h, MaterialName) is null) throw Refused($"hinge {hinge} on frame {frame}: a hinge of a type SAP2000 was not seen to save");
        var what = $"hinge {hinge} on frame {frame}";
        if (at.Over != 1)
        {
            h.Nl[56] = (byte)(at.Over == 3 ? 1 : 0); HingeBody.Put(h.Nl, 48, at.Length);
            NotProven($"{what}: a hinge length of its own, written as a Moment M3 hinge's");
        }
        if (h.Type <= 6) ForceControlledOn(h, what, record, frame);
        else if (h.Interacting) InteractingOn(h, what, record, frame);
        else if (h.Type is 11 or 12) FibersOn(h, what, record, frame);
        else ParametricOn(h, what, record, frame);
        if (h.Type > 6) h.Nl[14] = h.Nl[15] = 0; // the yield values are given from here on (a force controlled hinge has none, and keeps its marks)
        return h.Bytes();
    }

    /// <summary>Force controlled (NL4b's B-M3 and B-P): the most force is the ratio of the section's yield force, no longer a ratio (2 where the
    /// property has 1). One that is not symmetric has its negative one without its sign.</summary>
    void ForceControlledOn(HingeBody h, string what, Value record, string frame)
    {
        var t = h.AfterGroups;
        if (HingeBody.Int(t, 4) == 2) return; // a user specified force goes on the frame as it is (SAP2000 kept it, 2026-12-31)
        var yields = SteelOf(record, frame);
        var (force, negative, _, _) = YieldIn(h.Type, yields, frame);
        HingeBody.Put(t, 4, 2);
        HingeBody.Put(t, 24, h.Type == 4 ? 1 : HingeBody.Dbl(t, 8) * force); // SAP2000 has 1 for T whatever the ratio (NQ4Z1: 0.9)
        HingeBody.Put(t, 32, h.Symmetric ? -HingeBody.Dbl(t, 24) : HingeBody.Dbl(t, 16) * (negative ?? force));
    }

    /// <summary>Interacting, deformation controlled (NL6's ZI-PM2, ZI-PM3U, ZI-MMU and ZI-PMM): the yield moment and rotation of the axis (3 where
    /// both bend), the curves and the surface of the first quarter given all the way round, and SAP2000's own steel surface worked out.</summary>
    void InteractingOn(HingeBody h, string what, Value record, string frame)
    {
        if (h.ForceControlled) throw Refused($"{what}: a force controlled interacting hinge, which SAP2000 itself deletes from a frame (\"Error in regenerating hinges\", NQ4Z1 and NQ4S10)");
        // A circular hinge has one curve, the same every way round (NQ4S10's FH3 and FH4: sixteen of it, 22.5 degrees apart).
        var circular = h.Type is 9 or 10 && h.Symmetry == 0;
        var yields = SteelOf(record, frame);
        var (moment, rotation) = h.Type == 7 ? (yields.Moment2, yields.Rotation2) : (yields.Moment3, yields.Rotation3);
        if (Curved(h) && h.Nl[15] == 1)
        {
            rotation = h.Type == 7 ? yields.Curvature2 : yields.Curvature3;
            NotProven($"{what}: the yield curvature, the yield moment over E I");
        }
        if (h.Nl[14] == 1) { HingeBody.Put(h.Nl, 16, moment); HingeBody.Put(h.Nl, 32, moment); }
        if (h.Nl[15] == 1) { HingeBody.Put(h.Nl, 24, rotation); HingeBody.Put(h.Nl, 40, rotation); }

        // The curves: a hinge of one axis gets the other side of it, one of two axes the three other quarters.
        var (axial, angles) = h.Groups[h.Group];
        if (circular || (h.Type is 7 or 8 ? h.Symmetry == 0 : h.Symmetry == 1))
        {
            // P-M3's own angles are 90 and 270; one made by table at 0 keeps its 0 (ZI-PM3U).
            List<double> all = h.Type == 7 ? [angles[0], 180] : h.Type == 8 ? [angles[0], 270]
                : circular ? [.. Enumerable.Range(0, 16).Select(k => k * 22.5)]
                : [.. angles.SelectMany(a => new[] { a, 180 - a, 180 + a, 360 - a }).Select(a => a % 360).Distinct().Order()];
            var of = all.Select((a, i) => h.Type is 7 or 8 || circular ? 0 : angles.FindIndex(g => Math.Abs(g - (a <= 90 ? a : a <= 180 ? 180 - a : a <= 270 ? a - 180 : 360 - a)) < 1e-9)).ToList();
            if (of.Contains(-1)) throw Refused($"{what}: angles outside the first quarter in a doubly symmetric hinge");
            var curves = new List<byte[]>();
            for (var a = 0; a < axial.Count; a++)
                for (var g = 0; g < all.Count; g++) curves.Add((byte[])h.Curves[a * angles.Count + of[g]].Clone());
            h.Curves.Clear(); h.Curves.AddRange(curves);
            h.Groups[h.Group] = (axial, all);
        }
        h.Symmetry = h.Type is 7 or 8 ? 1 : 2;

        var s = h.Surfaces[h.Group];
        var source = HingeBody.Int(s.End, 72);
        if (source == 0)
        {
            // The user's surface: the scale of the moment is on both places in a hinge of one axis.
            if (h.Type is 7 or 8) HingeBody.Put(s.End, h.Type == 7 ? 64 : 56, HingeBody.Dbl(s.End, h.Type == 7 ? 56 : 64));
            if (h.Type is 7 or 10) NotProven($"{what}: its own surface, written as a P-M3 and an M2-M3 hinge's");
            var expand = h.Type is 7 or 8 ? s.Head[18] == 1 : circular || s.Head[16] == 1;
            if (expand) s.Points = [.. s.Points.Select(p => h.Type is 7 or 8 ? BothSides(p[0], h.Type == 7) : circular || p.Length == 1 ? AllRound(Quarter(p[0][0], Math.Max(p[0][1], p[0][2]))) : AllRound(p))];
            // A circle has the first point's moment all the way round, whatever the other points say, and its last point is that moment about 3
            // (NPQ8 H5, 2026-12-31). One with an axial force of its own is in no save.
            if (circular && h.Type == 9) { HingeBody.Put(s.End, 24, 0.0); HingeBody.Put(s.End, 32, 0.0); HingeBody.Put(s.End, 40, s.Points[0][0][1]); }
            if (circular && h.Type == 10) NotProven($"{what}: a circular hinge's own surface");
        }
        else if (source is 1 or 2)
        {
            if (source == 2) NotProven($"{what}: ASCE 41-13's surface, written as a parametric hinge's");
            SteelSurface(s, yields, source == 2, h.Type, full: true);
        }
        else throw Refused($"{what}: its surface is {SurfaceTypes[source]}, and SAP2000 itself deletes such a hinge from a steel frame (NQ4Z2's ZI-PMC)");
        s.Head[16] = (byte)(h.Type is 7 or 8 ? 1 : 0); s.Head[17] = 0; s.Head[18] = 0;
    }

    /// <summary>One axis' curve (P, moment) and its mirror image.</summary>
    static double[][] BothSides(double[] p, bool about2) => [p, about2 ? [p[0], -p[1], p[2]] : [p[0], p[1], -p[2]]];

    /// <summary>The points of the first quarter, from moment 2 alone to moment 3 alone, given all the way round.</summary>
    static double[][] AllRound(double[][] q)
    {
        var n = q.Length - 1;
        var all = new List<double[]>(q);
        for (var i = n - 1; i >= 0; i--) all.Add([q[i][0], -q[i][1], q[i][2]]);
        for (var i = 1; i <= n; i++) all.Add([q[i][0], -q[i][1], -q[i][2]]);
        for (var i = n - 1; i >= 1; i--) all.Add([q[i][0], q[i][1], -q[i][2]]);
        return [.. all];
    }

    /// <summary>SAP2000's own steel surface: eleven steps of axial force from the buckling force to the yield force, five curves in a quarter. The
    /// moment at each is AISC-LRFD's 9/8 (1 - P) or ASCE 41-13's 1.18 (1 - P), P of its own end's force, never over 1 (NL6: ZI-PM2, ZI-PMM and ZP-SC).</summary>
    static double[][] Quarter(double p, double m) => [.. QuarterTurn.Select(a => new[] { p, m * a.Cos, m * a.Sin })];

    // The cosine and sine of 0, 22.5, 45, 67.5 and 90 degrees to SAP2000's last digit, which a PC's own may miss.
    static readonly (double Cos, double Sin)[] QuarterTurn = [(1, 0), (0.9238795325112867, 0.3826834323650898), (0.7071067811865476, 0.7071067811865476), (0.38268343236508984, 0.9238795325112867), (6.123233995736766E-17, 1)];

    static void SteelSurface(HingeBody.Surface s, SteelYields y, bool asce, int type, bool full)
    {
        if (type == 9) s.Points = [AllRound(Quarter(0, 1))]; // no axial force: the two moments alone (NQ4S10's FH3)
        else s.Points = new double[11][][];
        for (var i = 0; i < 11 && type != 9; i++)
        {
            var part = Math.Abs(i - 5) / 5.0;
            var p = i <= 5 ? -y.Compression * (5 - i) / 5 / y.Axial : y.Axial * (i - 5) / 5 / y.Axial;
            part = i <= 5 ? -p / y.Buckling : p;
            var m = part == 0 ? 1 : Math.Min(1, asce ? 1.18 * (1 - part) : 9 * (1 - part) / 8);
            if (type is 7 or 8) { s.Points[i] = BothSides(type == 7 ? [p, m, 0] : [p, 0, m], type == 7); continue; }
            var quarter = Quarter(p, m);
            s.Points[i] = full ? AllRound(quarter) : quarter;
        }
        if (type != 9) { HingeBody.Put(s.End, 0, -y.Buckling); HingeBody.Put(s.End, 48, y.Axial); }
        HingeBody.Put(s.End, 56, type == 8 ? y.Moment3 : y.Moment2);
        HingeBody.Put(s.End, 64, type == 7 ? y.Moment2 : y.Moment3);
        HingeBody.Put(s.End, 72, 0);
    }

    /// <summary>Fibre (NL6's ZF-PMMU): the hinge has its length, and each fibre one stress with the part of it that goes to the axial force (1)
    /// and to each moment (its coordinates). A P-M3 hinge, with fibres of its own or not, and a P-M2-M3 one From Section get the section's
    /// (NQ4Z2's ZF-PM3 and ZF-PM3U, NQ4S10's H-FPMM).</summary>
    void FibersOn(HingeBody h, string what, Value record, string frame)
    {
        if (h.Type == 12 || HingeBody.Int(h.FiberHead, 4) != 0) h.Fibers = SectionFibers(record, frame, what);
        if (h.Fibers is not { Count: > 0 }) throw Refused($"{what}: a fibre hinge with no fibres");
        h.FiberCount = h.Fibers.Count;
        var length = HingeBody.Dbl(h.Nl, 48);
        if (h.Nl[56] == 1) length *= record.Items![FLength].Double;
        HingeBody.Put(h.FiberHead, 5, length);
        h.Fibers = [.. h.Fibers.Select(f =>
        {
            using var s = new MemoryStream();
            void I(int v) => s.Write(BitConverter.GetBytes(v));
            void Mark(string cls) { s.WriteByte(1); s.WriteByte((byte)cls.Length); s.Write(System.Text.Encoding.ASCII.GetBytes(cls)); }
            s.Write(f.AsSpan(0, 36)); I(1); s.WriteByte(1); I(1);
            Mark("TYFiberStressComp"); I(1); I(1); I(3); s.WriteByte(1); I(3);
            foreach (var (part, by) in new[] { (1, 1.0), (5, HingeBody.Dbl(f, 28)), (6, HingeBody.Dbl(f, 20)) })
            { Mark("TYFiberDistFactor"); I(1); I(part); s.Write(BitConverter.GetBytes(by)); }
            I(0);
            return s.ToArray();
        })];
    }

    /// <summary>SAP2000's seven fibres of a steel I: a flange in three parts, a quarter, a half and a quarter of it, and the web in one, with the areas
    /// and places that give the section's own A, I33 and I22 (NQ4Z2 and NQ4S10).</summary>
    List<byte[]> SectionFibers(Value record, string frame, string what)
    {
        var (section, _, _) = SteelSectionOf(record, frame);
        double V(string f) => section.Field(f)!.Double;
        if (section.Field("Shape")!.Number != 1 || V("T2") != V("T2b") || V("Tf") != V("Tfb")) throw Refused($"{what}: SAP2000's fibres of section {section.Field("Name")?.Text}: only those of an I with two equal flanges were in a save");
        var y = (V("T3") - V("Tf")) / 2;
        var flange = V("I33") / (2 * y * y);
        var x = Math.Sqrt(V("I22") / flange);
        byte[] Fiber(double area, double at3, double at2)
        {
            var b = new byte[36];
            HingeBody.Put(b, 0, 2); HingeBody.Put(b, 4, 1);
            HingeBody.Put(b, 12, area); HingeBody.Put(b, 20, at3); HingeBody.Put(b, 28, at2);
            return b;
        }
        IEnumerable<byte[]> Flange(double at) => [Fiber(flange / 4, at, -x), Fiber(flange / 2, at, 0), Fiber(flange / 4, at, x)];
        return [.. Flange(y), Fiber(V("Area") - 2 * flange, 0, 0), .. Flange(-y)];
    }

    /// <summary>Parametric steel (NL6's ZP-ST with values of its own, ZP-SC with the yield forces used): the yield forces, compression's the
    /// buckling force, and ASCE 41-13's surface of a quarter with them. One that has its own values is kept as it is.</summary>
    void ParametricOn(HingeBody h, string what, Value record, string frame)
    {
        var (force, displ) = (!OwnForce(h), !OwnDispl(h));
        if (!force && !displ) return;
        var y = SteelOf(record, frame);
        var own = h.Parametric;
        if (displ)
        {
            // NQ4S10's FH5: each yield force's displacement.
            own[37] = 0;
            var (_, _, tension, compression) = YieldIn(1, y, frame);
            HingeBody.Put(own, 38, tension); HingeBody.Put(own, 46, compression!.Value);
            HingeBody.Put(own, 54, y.Rotation2); HingeBody.Put(own, 62, y.Rotation3);
        }
        if (!force) return;
        own[4] = 0;
        HingeBody.Put(own, 5, y.Axial); HingeBody.Put(own, 13, y.Compression);
        HingeBody.Put(own, 21, y.Moment2); HingeBody.Put(own, 29, y.Moment3);
        if (h.Type == 13) HingeBody.Put(own, 146, 0.0); // a steel section has no balanced point (NQ4S10's FH6)
        HingeBody.Put(h.Surfaces[0].Head, 4, 1);
        SteelSurface(h.Surfaces[0], y, true, h.Type, full: false);
    }

    /// <summary>What a straight steel frame's hinge takes of its section: the axial yield force EffFy A, the buckling force as a part of it, the
    /// yield moment and rotation of each axis, the yield force of each shear area, and the frame's length and the material's E.</summary>
    readonly record struct SteelYields(double Axial, double Compression, double Buckling, double Moment2, double Rotation2, double Moment3, double Rotation3, double Shear2, double Shear3, double Length, double Stiffness, double Curvature2, double Curvature3);

    /// <summary>A direction's yield force and displacement, and its negative ones where they are not the same (NQ2a to NQ2f, 2026-12-23): P yields at
    /// EffFy A and buckles in compression, V2 and V3 yield at 0.55 EffFy times the shear area, and SAP2000 works nothing out for T.</summary>
    (double Force, double? Negative, double Displ, double? NegativeDispl) YieldIn(int direction, SteelYields y, string frame)
    {
        switch (direction)
        {
            case 1: return (y.Axial, y.Compression, y.Axial * y.Length / y.Stiffness, y.Compression * y.Length / y.Stiffness);
            case 2 or 3:
                // A hundredth of the frame's length: the same as SAP2000 26.3's on frames of 3, 5 and 8 m (NPQ8 H1, 2026-12-31).
                return (direction == 2 ? y.Shear2 : y.Shear3, null, 0.01 * y.Length, null);
            case 4: return (1, null, 1, null);
            case 5: return (y.Moment2, null, y.Rotation2, null);
            default: return (y.Moment3, null, y.Rotation3, null);
        }
    }

    SteelYields SteelOf(Value record, string frame)
    {
        var (section, fye, e) = SteelSectionOf(record, frame);
        double V(string f) => section.Field(f)!.Double is > 0 and var v ? v : throw Refused($"a hinge on frame {frame}: its section has no {f}");
        var length = record.Items![FLength].Double;
        double area = V("Area"), i22 = V("I22"), i33 = V("I33"), moment2 = fye * V("Z22"), moment3 = fye * V("Z33");
        // AISC's column of the frame's length about its weaker axis: 0.877 / l2 past l = 1.5 (NL6), 0.658 ^ l2 before it (E3): both the same as SAP2000 26.3's on 1, 2.5 and 5 m (NPQ8 H2, 2026-12-31).
        var l = length / Math.Min(V("R22"), V("R33")) / (Math.PI * Math.Sqrt(e / fye));
        var compression = (l <= 1.5 ? Math.Pow(0.658, l * l) : 0.877 / (l * l)) * fye * area;
        return new(fye * area, compression, compression / (fye * area), moment2, moment2 * length / (6 * e * i22), moment3, moment3 * length / (6 * e * i33), 0.55 * section.Field("As2")!.Double * fye, 0.55 * section.Field("As3")!.Double * fye, length, e * area, moment2 / (e * i22), moment3 / (e * i33));
    }
}
