using System.Buffers.Binary;
using System.Globalization;
using Kind = CsiProMax.ProgramFiles.RecordLayouts.Kind;
namespace CsiProMax.ProgramFiles;

/// <summary>Hinge properties other than SAP2000's default Moment M3, from the saves of 2026-12-22 (Ahmed's PC,
/// pc-captures/tonight/results/SAPSAVES26): S14a and S14b (a Moment M3 hinge by its tables, then not symmetric with another
/// curve and acceptance), S10 (the window's other hinge types with their defaults, and the fibre and force controlled ones by
/// table). A Moment M3 hinge is read and written field by field; the other types only as S10 saved them, a changed value
/// refused by name.</summary>
public sealed partial class SdbEdits
{
    /// <summary>What a deformation controlled Moment M3 hinge says in Hinges Def 02 to 04: symmetric, the yield moment and
    /// rotation used or the scale factors given, the hinge length (absolute or relative), the nine points -E to E and the
    /// three acceptance values of each side.</summary>
    public sealed record HingeM3(bool Symmetric, bool YieldForce, bool YieldDispl, double ForceSF, double DisplSF, bool Relative, double Length,
        double[] Force, double[] Displ, double[] Positive, double[] Negative)
    {
        /// <summary>Its direction, 1 to 6: axial P, shear V2 and V3, torsion T, moment M2 and M3. The same fields for each (Z1's
        /// ZH-V2, ZH-V3, ZH-T and ZH-M2 against S10's FH7, 2026-12-23).</summary>
        public int Direction { get; init; } = 6;
        /// <summary>Force and displacement in place of moment and rotation.</summary>
        public bool ByForce => Direction <= 3;
        /// <summary>The direction in SAP2000's words.</summary>
        public string DofType => HingeTypes[Direction];
        /// <summary>Past point E the hinge keeps its last slope (Extrapolated) in place of dropping to zero (V4b's CPM-HG2).</summary>
        public bool Extrapolated { get; init; }
        /// <summary>The hysteresis type's place in <see cref="Hystereses"/>: isotropic, kinematic (V4b's CPM-HG5) and five others, by ETABS's numbers for the
        /// same record (K01-hinges; not proven in SAP2000, 2027-01-02).</summary>
        public int Hysteresis { get; init; }
        /// <summary>Each type's own values: pivot's alpha 1 and 2, beta 1 and 2 and eta; the concrete energy factor; BRB hardening's four a side; the
        /// degrading type's six a side; whether both sides are the same; the degrading stiffness and larger-smaller weights.</summary>
        public double[] Pivot { get; init; } = [10, 10, 0.7, 0.7, 0];
        public double Concrete { get; init; }
        public double[] Brb { get; init; } = [1, 25, 50, 0, 1, 25, 50, 0];
        public bool BrbSymmetric { get; init; } = true;
        public double[] Degrading { get; init; } = [1, 1, 1, 5, 10, 0, 1, 1, 1, 5, 10, 0];
        public bool DegradingSymmetric { get; init; } = true;
        public double DegradingStiffness { get; init; }
        public double DegradingLargerSmaller { get; init; }
        /// <summary>Moment and curvature in place of moment and rotation (V4b's CPM-HG6).</summary>
        public bool Curvature { get; init; }
        /// <summary>The negative side's scale factors when they are not the positive side's (X3a, 2026-12-22: moment 11 and 12,
        /// rotation 0.01 and 0.02).</summary>
        public double? NegForceSF { get; init; }
        public double? NegDisplSF { get; init; }
    }

    // Where the fields are in the 7410 bytes (S14a against S14b and P9; S10 FH7 for the rotation scale factor; P12 and X3a for the
    // four scale factors, moment and rotation, positive then negative).
    const int HYieldForce = 37, HYieldDispl = 38, HScale = 39, HLength = 71, HRelative = 79, HCurve = 80, HDispl = 114, HForce = 191, HPositive = 350, HNegative = 379, HSymmetric = 461, HExtrapolated = 602, HHysteresis = 646,
        HPivot = 692, HBrb = 770, HBrbSame = 834, HConcrete = 835, HDegrading = 878, HDegradingSame = 974, HDegradingWeights = 975;
    /// <summary>The hysteresis types of a hinge in SAP2000's words, by their numbers in the file.</summary>
    internal static readonly string[] Hystereses = ["Isotropic", "Kinematic", "Takeda", "Pivot", "Concrete", "BRB Hardening", "Degrading"];
    // One whole number of each interaction surface says how the hinge was made: 2 and 3 by the window (P9, S10 FH6 to FH8), 4 by a table or the API.
    static readonly int[] HingeMadeBy = [3847, 4691, 5535, 5923];

    // What an older version leaves in the parts such a hinge does not use (interaction surfaces, fibres, parametric values), the same in every one of
    // the 16 seen (2 models, 2027-01-02). Only when all of it is there is it read as 26.3's own; any other value keeps the hinge left out and named.
    public static readonly (int At, string Hex)[] OlderHingeOwn =
    [
        (1443, "0A"), (1527, "CDCCCCCCCC3C"), (1691, "0A"), (1775, "CDCCCCCCCC3C"), (1831, "99"), (1877, "99"), (1923, "99"), (1939, "8F"),
        (1969, "99"), (2015, "99"), (2023, "9A99999999"), (2187, "0A"), (2271, "CDCCCCCCCC3C"), (2381, "46"), (2389, "63"), (2435, "CC"),
        (2481, "46"), (2519, "0000000000"), (2575, "9C"), (2621, "9C"), (2667, "9C"), (2683, "0A"), (2713, "9C"), (2759, "9C"),
        (2767, "CDCCCCCCCC3C"), (2823, "9B"), (2869, "9B"), (2915, "9B"), (2931, "8F"), (2961, "9B"), (3007, "9B"), (3015, "9A99999999"),
        (3179, "0A"), (3263, "CDCCCCCCCC3C"), (3427, "0A"), (3511, "CDCCCCCCCC3C"), (3847, "04"), (3894, "00"), (4147, "99"), (4339, "9C"),
        (4403, "9B"), (4691, "04"), (4738, "00"), (4991, "99"), (5183, "9C"), (5247, "9B"), (5535, "04"), (5751, "CC"),
        (5835, "0000000000"), (5857, "0000"), (5881, "0000"), (5923, "04"), (6335, "00000000000049400000000000002440000000000000494000000000000024"), (6888, "000000000000494000000000000024"), (7353, "0000"),
    ];

    /// <summary>The bytes of a new Moment M3 hinge.</summary>
    public static byte[] NewHingeBytes() => HingeM3Bytes();

    /// <summary>A hinge property as 26.3 writes it. Format 2 (older versions, 2027-01-02) is the same 7410 bytes without two pieces: 24 at 465 and 344 at 7003,
    /// filled here as in a new hinge. For reading only: the file keeps its own record.</summary>
    public static Value WidenedHinge(Value h)
    {
        if (h.Items is not { Count: > 0 } items || items[^1] is not { Kind: Kind.Raw, Bytes.Length: 7410 - 24 - 344 } last) return h;
        var (own, all) = (last.Bytes, HingeM3Bytes());
        own.AsSpan(0, 465).CopyTo(all);
        own.AsSpan(465, 7003 - 489).CopyTo(all.AsSpan(489));
        own.AsSpan(7003 - 24).CopyTo(all.AsSpan(7003 + 344));
        if (OlderHingeOwn.All(r => all.AsSpan(r.At, r.Hex.Length / 2).SequenceEqual(Convert.FromHexString(r.Hex))))
        {
            var now = HingeM3Bytes();
            foreach (var (at, hex) in OlderHingeOwn) now.AsSpan(at, hex.Length / 2).CopyTo(all.AsSpan(at));
        }
        var wide = Clone(h);
        wide.Items![^1].Bytes = all;
        return wide;
    }

    /// <summary>The Moment M3 fields of a hinge property, or null when its bytes are not a Moment M3 hinge's of those fields.</summary>
    public static HingeM3? ReadHingeM3(Value h)
    {
        if (h.Items?[^1].Bytes is not { Length: 7410 } b) return null;
        double At(int k) => BinaryPrimitives.ReadDoubleLittleEndian(b.AsSpan(k));
        double[] Some(int k, int n) => [.. Enumerable.Range(0, n).Select(i => At(k + 8 * i) + 0.0)]; // + 0.0: SAP2000 keeps -0 at -B
        if (b[0] is not (>= 1 and <= 6) || b[HYieldForce] > 1 || b[HYieldDispl] > 1 || b[HRelative] > 1 || b[HSymmetric] > 1 || b[HExtrapolated] > 1 || b[HHysteresis] >= Hystereses.Length || b[HBrbSame] > 1 || b[HDegradingSame] > 1 || b[HCurve] is not (1 or 2)) return null;
        var hinge = new HingeM3(b[HSymmetric] == 1, b[HYieldForce] == 1, b[HYieldDispl] == 1, At(HScale), At(HScale + 8), b[HRelative] == 1, At(HLength),
            Some(HForce, 9), Some(HDispl, 9), Some(HPositive, 3), Some(HNegative, 3)) { Direction = b[0], Extrapolated = b[HExtrapolated] == 1, Hysteresis = b[HHysteresis],
            Pivot = Some(HPivot, 5), Concrete = At(HConcrete), Brb = Some(HBrb, 8), BrbSymmetric = b[HBrbSame] == 1, Degrading = Some(HDegrading, 12), DegradingSymmetric = b[HDegradingSame] == 1,
            DegradingStiffness = At(HDegradingWeights), DegradingLargerSmaller = At(HDegradingWeights + 8), Curvature = b[HCurve] == 2,
            NegForceSF = At(HScale) == At(HScale + 16) ? null : At(HScale + 16), NegDisplSF = At(HScale + 8) == At(HScale + 24) ? null : At(HScale + 24) };
        var mine = (byte[])b.Clone();
        foreach (var k in HingeMadeBy) if (mine[k] is 3 or 4) mine[k] = 2;
        HingeUnits(mine, true);
        var want = HingeM3Bytes();
        PutHingeM3(want, hinge);
        // The sign of the 0 at -B is not a field.
        if (BinaryPrimitives.ReadDoubleLittleEndian(mine.AsSpan(HDispl + 24)) == 0) BinaryPrimitives.WriteDoubleLittleEndian(mine.AsSpan(HDispl + 24), -0.0);
        return mine.AsSpan().SequenceEqual(want) ? hinge : null;
    }

    /// <summary>The fields of a hinge generated for a frame: a property's but for the four whole numbers that say whose it is.</summary>
    static HingeM3? ReadGeneratedM3(Value h)
    {
        var copy = Clone(h);
        if (copy.Items?[^1].Bytes is not { Length: 7410 } b) return null;
        b = copy.Items[^1].Bytes = (byte[])b.Clone();
        HingeM3Bytes().AsSpan(7387, 16).CopyTo(b.AsSpan(7387));
        return ReadHingeM3(copy);
    }

    static void PutHingeM3(byte[] b, HingeM3 h)
    {
        void At(int k, double v) => BinaryPrimitives.WriteDoubleLittleEndian(b.AsSpan(k), v);
        void Some(int k, double[] v) { for (var i = 0; i < v.Length; i++) At(k + 8 * i, v[i]); }
        b[HYieldForce] = (byte)(h.YieldForce ? 1 : 0); b[HYieldDispl] = (byte)(h.YieldDispl ? 1 : 0);
        Some(HScale, [h.ForceSF, h.DisplSF, h.NegForceSF ?? h.ForceSF, h.NegDisplSF ?? h.DisplSF]);
        b[0] = (byte)h.Direction;
        At(HLength, h.Length); b[HRelative] = (byte)(h.Relative ? 1 : 0);
        Some(HDispl, h.Displ); Some(HForce, h.Force); Some(HPositive, h.Positive); Some(HNegative, h.Negative);
        if (h.Displ[3] == 0) At(HDispl + 24, -0.0);
        b[HSymmetric] = (byte)(h.Symmetric ? 1 : 0);
        b[HExtrapolated] = (byte)(h.Extrapolated ? 1 : 0); BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(HHysteresis), h.Hysteresis); b[HCurve] = (byte)(h.Curvature ? 2 : 1);
        Some(HPivot, h.Pivot); At(HConcrete, h.Concrete); Some(HBrb, h.Brb); b[HBrbSame] = (byte)(h.BrbSymmetric ? 1 : 0);
        Some(HDegrading, h.Degrading); b[HDegradingSame] = (byte)(h.DegradingSymmetric ? 1 : 0); At(HDegradingWeights, h.DegradingStiffness); At(HDegradingWeights + 8, h.DegradingLargerSmaller);
    }

    void Check(string name, HingeM3 h)
    {
        if (h.Pivot.Append(h.Concrete).Concat(h.Brb).Concat(h.Degrading).Append(h.DegradingStiffness).Append(h.DegradingLargerSmaller).Any(v => !double.IsFinite(v))) throw Refused($"hinge property {name} with a hysteresis value that is not a number");
        if (h.Hysteresis > 1) NotProven($"the {Hystereses[h.Hysteresis]} hysteresis of hinge property {name}");
        if (h.Force.Length != 9 || h.Displ.Length != 9 || h.Positive.Length != 3 || h.Negative.Length != 3) throw Refused($"hinge property {name} without its nine points and three acceptance values a side");
        if (h.Curvature && h.Direction is not (5 or 6)) throw Refused($"hinge property {name} of {h.DofType} by curvature");
        if (h.Symmetric && (h.NegForceSF is not null || h.NegDisplSF is not null)) throw Refused($"symmetric hinge property {name} with other scale factors on its negative side");
        if (h.Symmetric && (Enumerable.Range(0, 4).Any(i => h.Force[i] != -h.Force[8 - i] || h.Displ[i] != -h.Displ[8 - i]) || Enumerable.Range(0, 3).Any(i => h.Negative[i] != -h.Positive[i])))
            throw Refused($"symmetric hinge property {name} whose negative side is not its positive side's");
        if (!h.Force.Concat(h.Displ).Concat(h.Positive).Concat(h.Negative).Append(h.Length).Append(h.ForceSF).Append(h.DisplSF).Append(h.NegForceSF ?? 1).Append(h.NegDisplSF ?? 1).All(double.IsFinite) || h.Length <= 0) throw Refused($"hinge property {name} with a length or value that is not a number");
    }

    /// <summary>Adds a Moment M3 hinge property with the fields given, at the end of the list.</summary>
    public void AddHingeM3(string name, HingeM3 hinge)
    {
        Check(name, hinge);
        AddDefaultHingeM3(name);
        PutHingeM3(HingeProperties().First(h => h.Field("Name")?.Text == name).Items![^1].Bytes, hinge);
    }

    /// <summary>Gives a Moment M3 hinge property other fields, as S14b did to S14a's H1. The hinges generated from it for frames
    /// take the same values, their own yield values kept (Y1b and Y1d, 2026-12-23).</summary>
    public void SetHingeM3(string name, HingeM3 hinge)
    {
        Unlocked();
        Check(name, hinge);
        var list = HingeProperties();
        var p = list.FindIndex(h => h.Field("Name")?.Text == name);
        if (p < 0) throw new InvalidDataException($"The file has no hinge property {name}.");
        if (ReadHingeM3(list[p]) is null) throw Refused($"a change to hinge property {name}, which is not a Moment M3 hinge of known fields");
        var had = ReadHingeM3(list[p])!;
        var frames = List("Frames");
        var changes = new List<(byte[] Bytes, HingeM3 Hinge)>();
        foreach (var b in HingesOnFrames().Where(b => BinaryPrimitives.ReadInt32LittleEndian(b) == p + 1))
        {
            // 0: SAP2000 generated none for this frame (W14a2's concrete frames).
            if (BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(4)) == 0) continue;
            var g = Item(list, BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(4)), "generated hinge");
            var bytes = g.Items![^1].Bytes;
            if (ReadGeneratedM3(g) is not { } own) throw Refused($"a change to hinge property {name}: the hinge {g.Field("Name")?.Text} generated from it is not of known fields");
            var frame = Item(frames, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(7399)), "frame");
            changes.Add((bytes, ForFrame(hinge, frame, frame.Items![FName].Text, (had, own), MayNotDrop(HingeList()[frames.IndexOf(frame)]))));
        }
        foreach (var (bytes, h) in changes) PutHingeM3(bytes, h);
        PutHingeM3(list[p].Items![^1].Bytes, hinge);
    }

    /// <summary>One of S10's other hinge types: its name, the bytes that differ from the default Moment M3 hinge's, and the rows
    /// SAP2000 26.3 exports for it, each "field=value ..." without its hinge name.</summary>
    public sealed record HingeKind(string What, (int At, string Hex)[] Bytes, (string Table, string[] Rows)[] Tables)
    {
        /// <summary>The rows of a table as fields and values.</summary>
        public static List<(string Key, string Value)> Fields(string row) =>
            [.. System.Text.RegularExpressions.Regex.Matches(row, "(\\w+)=(?:\"([^\"]*)\"|(\\S+))").Select(m => (m.Groups[1].Value, m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value))];
    }

    /// <summary>The hinge types of S10, with the values SAP2000 26.3 gives them.</summary>
    public static readonly HingeKind[] HingeKinds =
    [
        // FH1
        new("Interacting P-M2", [(0, "07"), (71, "9a9999999999b9"), (79, "01"), (145, "00"), (274, "f03f"), (282, "f03f")],
        [
            ("HINGES DEF 06 - INTERACTING - DEFORM CONTROL - GENERAL", ["DOFType=\"Interacting P-M2\" FDType=Moment-Rot LengthType=Relative SSRelLen=0.1 SFType=Yield BeyondE=\"To Zero\" PMSym=Yes"]),
            ("HINGES DEF 07 - INTERACTING - DEFORM CONTROL - FS AND ANGS", ["AxForce=0 Angle=0"]),
            ("HINGES DEF 08 - INTERACTING - DEFORM CONTROL - FORCE-DEFORM", ["AxForce=0 Angle=0 FDPoint=A MomRatio=0 RCRatio=0", "AxForce=0 Angle=0 FDPoint=B MomRatio=1 RCRatio=0", "AxForce=0 Angle=0 FDPoint=C MomRatio=1.25 RCRatio=6", "AxForce=0 Angle=0 FDPoint=D MomRatio=0.2 RCRatio=6", "AxForce=0 Angle=0 FDPoint=E MomRatio=0.2 RCRatio=8"]),
            ("HINGES DEF 09 - INTERACTING - DEFORM CONTROL - ACCEPTANCE", ["AxForce=0 Angle=0 ACPoint=IO AC=2", "AxForce=0 Angle=0 ACPoint=LS AC=4", "AxForce=0 Angle=0 ACPoint=CP AC=6"]),
            ("HINGES DEF 11 - INTERACTING - INTERACTION SURFACE - GENERAL", ["DOFType=\"Interacting P-M2\" IntType=\"Steel: ASCE 41-13\" PCurve=Elastic-Plastic"]),
        ]),
        // FH2
        new("Interacting P-M3", [(0, "08"), (71, "9a9999999999b9"), (79, "01"), (145, "00")],
        [
            ("HINGES DEF 06 - INTERACTING - DEFORM CONTROL - GENERAL", ["DOFType=\"Interacting P-M3\" FDType=Moment-Rot LengthType=Relative SSRelLen=0.1 SFType=Yield BeyondE=\"To Zero\" PMSym=Yes"]),
            ("HINGES DEF 07 - INTERACTING - DEFORM CONTROL - FS AND ANGS", ["AxForce=0 Angle=90"]),
            ("HINGES DEF 08 - INTERACTING - DEFORM CONTROL - FORCE-DEFORM", ["AxForce=0 Angle=90 FDPoint=A MomRatio=0 RCRatio=0", "AxForce=0 Angle=90 FDPoint=B MomRatio=1 RCRatio=0", "AxForce=0 Angle=90 FDPoint=C MomRatio=1.25 RCRatio=6", "AxForce=0 Angle=90 FDPoint=D MomRatio=0.2 RCRatio=6", "AxForce=0 Angle=90 FDPoint=E MomRatio=0.2 RCRatio=8"]),
            ("HINGES DEF 09 - INTERACTING - DEFORM CONTROL - ACCEPTANCE", ["AxForce=0 Angle=90 ACPoint=IO AC=2", "AxForce=0 Angle=90 ACPoint=LS AC=4", "AxForce=0 Angle=90 ACPoint=CP AC=6"]),
            ("HINGES DEF 11 - INTERACTING - INTERACTION SURFACE - GENERAL", ["DOFType=\"Interacting P-M3\" IntType=\"Steel: ASCE 41-13\" PCurve=Elastic-Plastic"]),
        ]),
        // FH3
        new("Interacting M2-M3", [(0, "09"), (71, "9a9999999999b9"), (79, "01"), (145, "00")],
        [
            ("HINGES DEF 06 - INTERACTING - DEFORM CONTROL - GENERAL", ["DOFType=\"Interacting M2-M3\" FDType=Moment-Rot LengthType=Relative SSRelLen=0.1 SFType=Yield BeyondE=\"To Zero\" PMMorMMSym=Circular"]),
            ("HINGES DEF 07 - INTERACTING - DEFORM CONTROL - FS AND ANGS", ["Angle=0"]),
            ("HINGES DEF 08 - INTERACTING - DEFORM CONTROL - FORCE-DEFORM", ["AxForce=0 Angle=0 FDPoint=A MomRatio=0 RCRatio=0", "AxForce=0 Angle=0 FDPoint=B MomRatio=1 RCRatio=0", "AxForce=0 Angle=0 FDPoint=C MomRatio=1.25 RCRatio=6", "AxForce=0 Angle=0 FDPoint=D MomRatio=0.2 RCRatio=6", "AxForce=0 Angle=0 FDPoint=E MomRatio=0.2 RCRatio=8"]),
            ("HINGES DEF 09 - INTERACTING - DEFORM CONTROL - ACCEPTANCE", ["AxForce=0 Angle=0 ACPoint=IO AC=2", "AxForce=0 Angle=0 ACPoint=LS AC=4", "AxForce=0 Angle=0 ACPoint=CP AC=6"]),
            ("HINGES DEF 11 - INTERACTING - INTERACTION SURFACE - GENERAL", ["DOFType=\"Interacting M2-M3\" IntType=\"Steel: ASCE 41-13\" PForM2M3=0"]),
        ]),
        // FH4
        new("Interacting P-M2-M3", [(0, "0a"), (71, "9a9999999999b9"), (79, "01"), (145, "00")],
        [
            ("HINGES DEF 06 - INTERACTING - DEFORM CONTROL - GENERAL", ["DOFType=\"Interacting P-M2-M3\" FDType=Moment-Rot LengthType=Relative SSRelLen=0.1 SFType=Yield BeyondE=\"To Zero\" PMMorMMSym=Circular"]),
            ("HINGES DEF 07 - INTERACTING - DEFORM CONTROL - FS AND ANGS", ["AxForce=0 Angle=0"]),
            ("HINGES DEF 08 - INTERACTING - DEFORM CONTROL - FORCE-DEFORM", ["AxForce=0 Angle=0 FDPoint=A MomRatio=0 RCRatio=0", "AxForce=0 Angle=0 FDPoint=B MomRatio=1 RCRatio=0", "AxForce=0 Angle=0 FDPoint=C MomRatio=1.25 RCRatio=6", "AxForce=0 Angle=0 FDPoint=D MomRatio=0.2 RCRatio=6", "AxForce=0 Angle=0 FDPoint=E MomRatio=0.2 RCRatio=8"]),
            ("HINGES DEF 09 - INTERACTING - DEFORM CONTROL - ACCEPTANCE", ["AxForce=0 Angle=0 ACPoint=IO AC=2", "AxForce=0 Angle=0 ACPoint=LS AC=4", "AxForce=0 Angle=0 ACPoint=CP AC=6"]),
            ("HINGES DEF 11 - INTERACTING - INTERACTION SURFACE - GENERAL", ["DOFType=\"Interacting P-M2-M3\" IntType=\"Steel: ASCE 41-13\" PCurve=Elastic-Plastic"]),
        ]),
        // FH5
        new("Parametric Steel P-M2-M3", [(0, "0e"), (71, "9a9999999999b9"), (79, "01"), (145, "00")],
        [
            ("HINGES DEF 19A - STEEL PARAMETRIC PM2M3 - FACTORS", ["FDType=Moment-Rot UseYldForce=Yes UseYldDispl=Yes"]),
            ("HINGES DEF 19B - STEEL PARAMETRIC PM2M3 - YIELD SURFACE", ["AlphaT2=2 AlphaC2=2 AlphaT3=2 AlphaC3=2 Beta=1.1 Gamma=1.4"]),
            ("HINGES DEF 19C - STEEL PARAMETRIC PM2M3 - FORCE DEFORMATION", ["CurveShape=EPP StrngthLoss=None DETens=9 DEComp=9 DEBend2=9 DEBend3=9"]),
            ("HINGES DEF 19D - STEEL PARAMETRIC PM2M3 - CYCLIC DEGRADATION", ["CycDegType=None"]),
            ("HINGES DEF 19E - STEEL PARAMETRIC PM2M3 - DEFORMATION CAPACITY", ["DefCapType=\"Independent of P\" IOInd=2 LSInd=4 CPInd=6 RatioAxis2=1"]),
        ]),
        // FH6
        new("Parametric Concrete P-M2-M3", [(0, "0d"), (38, "00"), (71, "9a9999999999b9"), (79, "01"), (114, "9a999999999999bfb81e85eb51b88ebfb81e85eb51b88ebf"), (145, "00"), (162, "b81e85eb51b88e3fb81e85eb51b88e3f9a9999999999993f"), (207, "9a9999999999f1"), (239, "9a9999999999f1"), (350, "fa7e6abc7493683ffa7e6abc7493883fb81e85eb51b88e3f"), (379, "fa7e6abc749368bffa7e6abc749388bfb81e85eb51b88ebf"), (3847, "03"), (4691, "03"), (5535, "03"), (5923, "03")],
        [
            ("HINGES DEF 18A - CONC PARAMETRIC PM2M3 - FACTORS", ["FDType=Moment-Rot UseYldForce=Yes DispSFTens=1 DispSFComp=1 DispSFBd2MR=1 DispSFBd3MR=1"]),
            ("HINGES DEF 18B - CONC PARAMETRIC PM2M3 - YIELD SURFACE", ["AlphaT2=2 AlphaC2=2 AlphaT3=2 AlphaC3=2 Beta=1.1 Gamma=1.4"]),
            ("HINGES DEF 18C - CONC PARAMETRIC PM2M3 - FORCE DEFORMATION", ["CurveShape=EPP StrngthLoss=No FBalance=0.25 DETens=9 DEComp=9 DEBend2=9 DEBend3=9"]),
            ("HINGES DEF 18D - CONC PARAMETRIC PM2M3 - CYCLIC DEGRADATION", ["CycDegType=None"]),
            ("HINGES DEF 18E - CONC PARAMETRIC PM2M3 - DEFORMATION CAPACITY", ["DefCapType=\"Independent of P and V\" IOInd=2 LSInd=4 CPInd=6 RatioAxis2=1"]),
        ]),
        // FH8
        new("Force Controlled Interacting P-M2-M3", [(0, "0a"), (4, "01"), (38, "00"), (71, "9a9999999999b9"), (79, "01"), (114, "9a999999999999bfb81e85eb51b88ebfb81e85eb51b88ebf"), (145, "00"), (162, "b81e85eb51b88e3fb81e85eb51b88e3f9a9999999999993f"), (207, "9a9999999999f1"), (239, "9a9999999999f1"), (350, "fa7e6abc7493683ffa7e6abc7493883fb81e85eb51b88e3f"), (379, "fa7e6abc749368bffa7e6abc749388bfb81e85eb51b88ebf"), (3847, "03"), (4691, "03"), (5535, "03"), (5923, "03")],
        [
            ("HINGES DEF 10 - INTERACTING - FORCE CONTROL", ["DOFType=\"Interacting P-M2-M3\" CapFactor=1 DropLoad=No IO=0.5 LS=0.8 CP=1"]),
            ("HINGES DEF 11 - INTERACTING - INTERACTION SURFACE - GENERAL", ["DOFType=\"Interacting P-M2-M3\" IntType=\"Conc: ACI 318-02\" PCurve=Elastic-Plastic"]),
        ]),
        // P1's CPM-FH1 (2026-12-12)
        new("Axial P", [(0, "01"), (71, "9a9999999999b9"), (79, "01"), (145, "00")],
        [
            ("HINGES DEF 02 - NONINTERACTING - DEFORM CONTROL - GENERAL", ["DOFType=\"Axial P\" Symmetric=Yes BeyondE=\"To Zero\" FDType=Force-Displ UseYldForce=Yes UseYldDispl=Yes LengthType=Relative SSRelLen=0.1 HysType=Isotropic"]),
            ("HINGES DEF 03 - NONINTERACTING - DEFORM CONTROL - FORCE-DEFORM", ["FDPoint=-E Force=-0.2 Displ=-8", "FDPoint=-D Force=-0.2 Displ=-6", "FDPoint=-C Force=-1.25 Displ=-6", "FDPoint=-B Force=-1 Displ=0", "FDPoint=A Force=0 Displ=0", "FDPoint=B Force=1 Displ=0", "FDPoint=C Force=1.25 Displ=6", "FDPoint=D Force=0.2 Displ=6", "FDPoint=E Force=0.2 Displ=8"]),
            ("HINGES DEF 04 - NONINTERACTING - DEFORM CONTROL - ACCEPTANCE", ["ACPoint=IO ACPos=2 ACNeg=-2", "ACPoint=LS ACPos=4 ACNeg=-4", "ACPoint=CP ACPos=6 ACNeg=-6"]),
        ]),
        // H-FCM3
        new("Force Controlled Moment M3", [(4, "01"), (71, "9a9999999999b9"), (79, "01"), (145, "00"), (642, "01"), (3847, "04"), (4691, "04"), (5535, "04"), (5923, "04")],
        [
            ("HINGES DEF 05 - NONINTERACTING - FORCE CONTROL", ["DOFType=\"Moment M3\" Symmetric=Yes DropLoad=Yes MaxType=Ratio RatioPos=1 IOPos=0.5 LSPos=0.8 CPPos=1"]),
        ]),
        // H-FPMM
        new("Fiber P-M2-M3", [(0, "0b"), (71, "9a9999999999b9"), (79, "01"), (145, "00"), (3847, "04"), (4691, "04"), (5535, "04"), (5923, "04")],
        [
            ("HINGES DEF 13 - FIBER - GENERAL", ["HingeType=\"Fiber P-M2-M3\" DefType=\"From Section\" LengthType=Relative SSRelLen=0.1"]),
        ]),
        // H-FPM3
        new("Fiber P-M3", [(0, "0c"), (71, "9a9999999999b9"), (79, "01"), (145, "00"), (3847, "04"), (4691, "04"), (5535, "04"), (5923, "04")],
        [
            ("HINGES DEF 13 - FIBER - GENERAL", ["HingeType=\"Fiber P-M3\""]),
        ]),
    ];

    static byte[] KindBytes(HingeKind kind)
    {
        var b = HingeM3Bytes();
        foreach (var (at, hex) in kind.Bytes) Convert.FromHexString(hex).CopyTo(b, at);
        return b;
    }

    /// <summary>Which of S10's hinge types a hinge property is, or null.</summary>
    internal static HingeKind? KindOf(Value h)
    {
        if (h.Items?[^1].Bytes is not { Length: 7410 } b) return null;
        b = (byte[])b.Clone();
        HingeUnits(b, true);
        return HingeKinds.FirstOrDefault(k => b.AsSpan().SequenceEqual(KindBytes(k)));
    }

    /// <summary>Adds a hinge property of one of S10's types with SAP2000's values, at the end of the list.</summary>
    public void AddHingeOfKind(string name, HingeKind kind)
    {
        AddDefaultHingeM3(name);
        var b = HingeProperties().First(h => h.Field("Name")?.Text == name).Items![^1].Bytes;
        KindBytes(kind).CopyTo(b, 0);
        if (InKn) HingeUnits(b, false);
    }
}
