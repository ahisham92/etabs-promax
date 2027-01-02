using System.Buffers.Binary;
using System.Globalization;
using System.Text;
namespace CsiProMax.ProgramFiles;

/// <summary>SAP2000's hinge properties that are not a deformation controlled hinge of one direction: force controlled, interacting
/// (P-M2, P-M3, M2-M3, P-M2-M3), fibre and parametric, with values of their own (Ahmed 2026-12-23: no item closed as "can't do").
/// Learnt from S10 (the window's defaults) and from Z1 and Z2 of the PC slot of 2026-12-23 (pc-captures/tonight/results/SAPSAVES26):
/// 34 hinges made by table, each field with a value of its own, read against SAP2000's own text file of the same save.
/// A hinge is one curve for each axial force and angle, four interaction surfaces, fibres, and the two parametric hinges, each a
/// record that starts with its own name, so this takes a hinge apart at those names and puts it together again.
/// What no save shows stays refused by name: a typed surface that is not symmetric, a most force given as a force, and the like.
/// A typed surface of P-M2 and of P-M2-M3 is written as Z1's of P-M3 and M2-M3 are kept, not yet seen in a save of its own
/// (Ahmed 2026-12-23: move forward without waiting for the saves).</summary>
public sealed partial class SdbEdits
{
    /// <summary>The rows of a hinge: each table (SAP2000's own name) and its rows, each a list of fields without the hinge's name.</summary>
    public sealed record HingeRows(List<(string Table, List<List<(string Key, string Value)>> Rows)> Tables);

    const string
        T05 = "HINGES DEF 05 - NONINTERACTING - FORCE CONTROL",
        T06 = "HINGES DEF 06 - INTERACTING - DEFORM CONTROL - GENERAL",
        T07 = "HINGES DEF 07 - INTERACTING - DEFORM CONTROL - FS AND ANGS",
        T08 = "HINGES DEF 08 - INTERACTING - DEFORM CONTROL - FORCE-DEFORM",
        T09 = "HINGES DEF 09 - INTERACTING - DEFORM CONTROL - ACCEPTANCE",
        T10 = "HINGES DEF 10 - INTERACTING - FORCE CONTROL",
        T11 = "HINGES DEF 11 - INTERACTING - INTERACTION SURFACE - GENERAL",
        T12 = "HINGES DEF 12 - INTERACTING - INTERACTION SURFACE - DATA",
        T13 = "HINGES DEF 13 - FIBER - GENERAL",
        T14 = "HINGES DEF 14 - FIBER - FIBER DATA",
        T18 = "HINGES DEF 18", T19 = "HINGES DEF 19";
    static readonly string[] ParametricTables = ["A", "B", "C", "D", "E"];
    static readonly string[] ParametricNames = ["FACTORS", "YIELD SURFACE", "FORCE DEFORMATION", "CYCLIC DEGRADATION", "DEFORMATION CAPACITY"];

    static readonly string[] HingeTypes = ["", "Axial P", "Shear V2", "Shear V3", "Torsion T", "Moment M2", "Moment M3", "Interacting P-M2", "Interacting P-M3", "Interacting M2-M3", "Interacting P-M2-M3", "Fiber P-M2-M3", "Fiber P-M3", "Parametric Concrete P-M2-M3", "Parametric Steel P-M2-M3"];
    /// <summary>The tables of a force controlled hinge, of one direction and interacting.</summary>
    internal const string ForceAlone = T05, ForceInteracting = T10;
    /// <summary>The six directions of a hinge that acts in one, by their numbers in the file.</summary>
    internal static readonly string[] HingeDirections = HingeTypes[..7];
    static readonly string[] SurfaceTypes = ["User", "Steel: AISC-LRFD", "Steel: ASCE 41-13", "Conc: ACI 318-02", "From Material"];

    /// <summary>One number, yes or no, or word of a parametric hinge: its table, field, place in the record of its hinge, and when
    /// SAP2000 shows it.</summary>
    sealed record Slot(string Table, string Field, int At, string[]? Words = null, Func<HingeBody, bool>? When = null, bool Byte = false, bool First = false);

    /// <summary>A hinge property's bytes after its name, taken apart.</summary>
    internal sealed class HingeBody
    {
        // The names its records start with.
        static readonly string[] Classes = ["S_HingeNLProp", "S_HingeSSCurve", "MaterialPropertyHysteresisParameters", "BRBHardeningHysteresisParameters", "DegradingHysteresisParameters", "S_HingeIntSurface", "Array4D", "Array3D", "Array2D", "TYFiberHinge", "TYFiberFiber", "HingeParametricPM2M3Concrete", "HingeParametricPM2M3Steel", "S_HingeCurveData"];
        internal const int CurveSize = 356, SurfaceEnd = 84;

        internal byte[] Head = [], Nl = [], Hysteresis = [], Concrete = [], Steel = [], Rest = [];
        internal List<byte[]> Curves = [];
        internal bool Symmetric; internal int Symmetry; internal byte[] AfterGroups = [];
        /// <summary>The axial forces and angles of P-M2-M3, P-M2, P-M3 and M2-M3.</summary>
        internal readonly List<(List<double> Axial, List<double> Angles)> Groups = [];
        internal readonly List<Surface> Surfaces = [];
        internal byte[] FiberHead = []; internal int FiberCount; internal List<byte[]>? Fibers;

        /// <summary>An interaction surface: its first bytes (format, P curve), its points of each curve, its last 84 bytes (the first and
        /// last point, the scales, where it comes from).</summary>
        internal sealed class Surface { internal byte[] Head = []; internal double[][][] Points = []; internal byte[] End = []; }

        internal int Type => Int(Head, 0);
        internal bool ForceControlled => Int(Head, 4) == 1;
        internal bool Interacting => Type is >= 7 and <= 10;
        /// <summary>The place of this type's forces, angles and surface among the four.</summary>
        internal int Group => Type switch { 10 => 0, 7 => 1, 8 => 2, _ => 3 };
        internal byte[] Parametric => Type == 13 ? Concrete : Steel;

        internal static int Int(byte[] b, int at) => BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(at));
        internal static double Dbl(byte[] b, int at) => BinaryPrimitives.ReadDoubleLittleEndian(b.AsSpan(at));
        internal static void Put(byte[] b, int at, int v) => BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(at), v);
        internal static void Put(byte[] b, int at, double v) => BinaryPrimitives.WriteDoubleLittleEndian(b.AsSpan(at), v);

        static List<(string Class, byte[] Data)> Parts(byte[] b)
        {
            var parts = new List<(string, byte[])>();
            var (from, cls) = (0, "");
            for (var i = 0; i < b.Length - 2; i++)
            {
                if (b[i] != 1 || Classes.FirstOrDefault(c => c.Length == b[i + 1] && i + 2 + c.Length <= b.Length && b.AsSpan(i + 2, c.Length).SequenceEqual(Encoding.ASCII.GetBytes(c))) is not { } next) continue;
                parts.Add((cls, b[from..i]));
                (from, cls) = (i + 2 + next.Length, next);
                i = from - 1;
            }
            parts.Add((cls, b[from..]));
            return parts;
        }

        /// <summary>The hinge of these bytes, or null when they are not put together as the saves' are.</summary>
        internal static HingeBody? Read(byte[] b)
        {
            try
            {
                var h = Take(b);
                return h.Bytes().AsSpan().SequenceEqual(b) ? h : null;
            }
            catch (Exception e) when (e is InvalidDataException or ArgumentOutOfRangeException or IndexOutOfRangeException or OverflowException) { return null; }
        }

        static HingeBody Take(byte[] b)
        {
            var parts = Parts(b);
            var p = 0;
            byte[] Next(string cls, int size = -1) => p < parts.Count && parts[p].Class == cls && (size < 0 || parts[p].Data.Length == size) ? parts[p++].Data : throw new InvalidDataException(cls);
            var h = new HingeBody { Head = Next("", 8), Nl = Next("S_HingeNLProp", 66) };
            var curves = Int(h.Nl, 62);
            if (curves is < 1 or > 1000 || Int(h.Nl, 8) != curves) throw new InvalidDataException("curves");
            for (var i = 0; i < curves - 1; i++) h.Curves.Add(Next("S_HingeSSCurve", CurveSize));
            var last = Next("S_HingeSSCurve");
            h.Curves.Add(last[..CurveSize]);
            var at = CurveSize;
            h.Symmetric = last[at++] == 1;
            h.Symmetry = Int(last, at); at += 4;
            for (var g = 0; g < 4; g++)
            {
                var (axial, angles) = (Int(last, at), Int(last, at + 4)); at += 8;
                List<double> Some(int n)
                {
                    if (n == 0 && last[at] == 0) { at++; return []; } // none yet, in an older version's file
                    if (n == 0 || last[at] != 1 || Int(last, at + 1) != n) throw new InvalidDataException("forces and angles");
                    at += 5;
                    var l = Enumerable.Range(0, n).Select(i => Dbl(last, at + 8 * i)).ToList();
                    at += 8 * n;
                    return l;
                }
                h.Groups.Add((Some(axial), Some(angles)));
            }
            h.AfterGroups = last[at..];
            if (h.AfterGroups.Length != 48) throw new InvalidDataException("the end of the curves");
            using (var s = new MemoryStream())
            {
                foreach (var cls in new[] { "MaterialPropertyHysteresisParameters", "BRBHardeningHysteresisParameters", "DegradingHysteresisParameters" }) { Mark(s, cls); s.Write(Next(cls)); }
                h.Hysteresis = s.ToArray();
            }
            for (var k = 0; k < 4; k++)
            {
                var head = Next("S_HingeIntSurface", 19);
                var (nc, np) = (Int(head, 8), Int(head, 12));
                // A force controlled hinge made by table has no points of its own surface (Z1).
                if (p < parts.Count && parts[p].Class == "Array4D" && parts[p].Data.Length == 5 + SurfaceEnd)
                {
                    var none = Next("Array4D");
                    if (none[4] != 0) throw new InvalidDataException("points");
                    h.Surfaces.Add(new Surface { Head = head, End = none[5..] });
                    continue;
                }
                if (Int(Next("Array4D", 9), 5) != np) throw new InvalidDataException("points");
                var s = new Surface { Head = head, Points = new double[np][][] };
                for (var i = 0; i < np; i++)
                {
                    if (Int(Next("Array3D", 9), 5) != nc) throw new InvalidDataException("points");
                    s.Points[i] = new double[nc][];
                    for (var j = 0; j < nc; j++)
                    {
                        var end = i == np - 1 && j == nc - 1;
                        var x = Next("Array2D", end ? 37 + SurfaceEnd : 37);
                        if (Int(x, 5) != 3 || Int(x, 9) != 1) throw new InvalidDataException("points");
                        s.Points[i][j] = [Dbl(x, 13), Dbl(x, 21), Dbl(x, 29)];
                        if (end) s.End = x[37..];
                    }
                }
                h.Surfaces.Add(s);
            }
            var f = Next("TYFiberHinge");
            h.FiberHead = f[..13];
            h.FiberCount = Int(f, 13);
            if (f.Length == 22)
            {
                h.Fibers = [];
                for (var i = Int(f, 18); i > 0; i--) h.Fibers.Add(Next("TYFiberFiber", 45));
            }
            h.Concrete = Next("HingeParametricPM2M3Concrete", 474);
            h.Steel = Next("HingeParametricPM2M3Steel", 462);
            using (var s = new MemoryStream())
            {
                Mark(s, "S_HingeCurveData"); s.Write(Next("S_HingeCurveData")); Mark(s, "S_HingeSSCurve"); s.Write(Next("S_HingeSSCurve"));
                h.Rest = s.ToArray();
            }
            if (p != parts.Count) throw new InvalidDataException("more");
            return h;
        }

        static void Mark(Stream s, string cls) { s.WriteByte(1); s.WriteByte((byte)cls.Length); s.Write(Encoding.ASCII.GetBytes(cls)); }

        internal byte[] Bytes()
        {
            using var s = new MemoryStream();
            void I(int v) => s.Write(BitConverter.GetBytes(v));
            void D(double v) => s.Write(BitConverter.GetBytes(v));
            Put(Nl, 8, Curves.Count); Put(Nl, 62, Curves.Count);
            s.Write(Head); Mark(s, "S_HingeNLProp"); s.Write(Nl);
            foreach (var c in Curves) { Mark(s, "S_HingeSSCurve"); s.Write(c); }
            s.WriteByte((byte)(Symmetric ? 1 : 0)); I(Symmetry);
            foreach (var (axial, angles) in Groups)
            {
                I(axial.Count); I(angles.Count);
                foreach (var l in new[] { axial, angles }) { if (l.Count == 0) { s.WriteByte(0); continue; } s.WriteByte(1); I(l.Count); l.ForEach(D); }
            }
            s.Write(AfterGroups); s.Write(Hysteresis);
            foreach (var f in Surfaces)
            {
                if (f.Points.Length > 0) { Put(f.Head, 8, f.Points[0].Length); Put(f.Head, 12, f.Points.Length); }
                Mark(s, "S_HingeIntSurface"); s.Write(f.Head);
                Mark(s, "Array4D"); I(1); s.WriteByte((byte)(f.Points.Length > 0 ? 1 : 0)); if (f.Points.Length > 0) I(f.Points.Length);
                foreach (var point in f.Points)
                {
                    Mark(s, "Array3D"); I(1); s.WriteByte(1); I(point.Length);
                    foreach (var x in point) { Mark(s, "Array2D"); I(1); s.WriteByte(1); I(3); I(1); D(x[0]); D(x[1]); D(x[2]); }
                }
                s.Write(f.End);
            }
            Mark(s, "TYFiberHinge"); s.Write(FiberHead); I(FiberCount);
            if (Fibers is null) s.WriteByte(0);
            else { s.WriteByte(1); I(Fibers.Count); foreach (var f in Fibers) { Mark(s, "TYFiberFiber"); s.Write(f); } }
            Mark(s, "HingeParametricPM2M3Concrete"); s.Write(Concrete);
            Mark(s, "HingeParametricPM2M3Steel"); s.Write(Steel);
            s.Write(Rest);
            return s.ToArray();
        }
    }

    // ---- The two parametric hinges: each field's place, found with values of its own in Z2's ZP-ST, ZP-SC and ZP-CO.
    static readonly string[] YesNo = ["No", "Yes"], HingeShapes = ["", "EPP", "", "Trilinear"];
    static bool Curved(HingeBody h) => HingeBody.Int(h.Nl, 57) == 2;
    static bool Trilinear(HingeBody h) => HingeBody.Int(h.Parametric, ShapeAt(h)) == 3;
    static int ShapeAt(HingeBody h) => h.Type == 13 ? 117 : 118;
    static int Loss(HingeBody h) => h.Type == 13 ? h.Concrete[121] : HingeBody.Int(h.Steel, 122);
    static int Cycle(HingeBody h) => HingeBody.Int(h.Parametric, h.Type == 13 ? 242 : 294);
    static int Capacity(HingeBody h) => HingeBody.Int(h.Parametric, h.Type == 13 ? 334 : 386);
    static bool OwnForce(HingeBody h) => h.Parametric[4] == 0;
    static bool OwnDispl(HingeBody h) => h.Type == 13 || h.Steel[37] == 0;

    static IEnumerable<Slot> Slots(string table, Func<HingeBody, bool>? when, params (string Field, int At)[] fields) => fields.Select(f => new Slot(table, f.Field, f.At, null, when));

    static readonly Slot[] SteelSlots =
    [
        new("A", "UseYldForce", 4, YesNo, Byte: true, First: true), .. Slots("A", OwnForce, ("ForcSFTens", 5), ("ForcSFComp", 13), ("ForcSFBend2", 21), ("ForcSFBend3", 29)),
        new("A", "UseYldDispl", 37, YesNo, Byte: true, First: true), .. Slots("A", OwnDispl, ("DispSFTens", 38), ("DispSFComp", 46)),
        .. Slots("A", h => OwnDispl(h) && !Curved(h), ("DispSFBd2MR", 54), ("DispSFBd3MR", 62)), .. Slots("A", h => OwnDispl(h) && Curved(h), ("DispSFBd2MC", 54), ("DispSFBd3MC", 62)),
        .. Slots("B", null, ("AlphaT2", 70), ("AlphaC2", 78), ("AlphaT3", 86), ("AlphaC3", 94), ("Beta", 102), ("Gamma", 110)),
        new("C", "CurveShape", 118, HingeShapes, First: true), new("C", "StrngthLoss", 122, ["None", "Independent of P", "Dependent on P"], First: true),
        .. Slots("C", h => Loss(h) == 2, ("PUpper", 126), ("PLower", 134)), .. Slots("C", Trilinear, ("FUOverB", 142)),
        .. Slots("C", h => Loss(h) > 0, ("FDOverBAxPu", 150), ("FDOvBBendPu", 158)), .. Slots("C", h => Loss(h) == 2, ("FDOverBAxPl", 166), ("FDOvBBendPl", 174)),
        .. Slots("C", Trilinear, ("DUTens", 182), ("DUComp", 190), ("DUBend2", 198), ("DUBend3", 206)),
        .. Slots("C", h => Loss(h) > 0, ("DCPuBend2", 214), ("DCPuBend3", 222)), .. Slots("C", h => Loss(h) == 2, ("DCPlBend2", 230), ("DCPlBend3", 238)),
        .. Slots("C", null, ("DETens", 246), ("DEComp", 254), ("DEBend2", 262), ("DEBend3", 270)),
        .. Slots("C", h => Loss(h) > 0, ("DOvCBendPu", 278)), .. Slots("C", h => Loss(h) == 2, ("DOvCBendPl", 286)),
        new("D", "CycDegType", 294, ["None", "BUCDE", "User"], First: true), .. Slots("D", h => Cycle(h) > 0, ("BDegFact", 346)), .. Slots("D", h => Cycle(h) == 2, ("OneBend2", 298), ("OneBend3", 322)),
        .. Slots("D", h => Cycle(h) == 2 || Cycle(h) == 1 && Trilinear(h), ("Uor1DegFact", 354)),
        .. Slots("D", h => Cycle(h) == 2, ("Cor2Bend2", 306), ("Cor2Bend3", 330)), .. Slots("D", h => Cycle(h) > 0, ("Cor2DegFact", 362)),
        .. Slots("D", h => Cycle(h) == 2, ("Dor3Bend2", 314), ("Dor3Bend3", 338)), .. Slots("D", h => Cycle(h) > 0, ("Dor3DegFact", 370), ("EDegFact", 378)),
        new("E", "DefCapType", 386, ["", "Independent of P", "Dependent on P"], First: true), .. Slots("E", h => Capacity(h) == 2, ("PUpper", 390), ("PLower", 398)),
        .. Slots("E", h => Capacity(h) == 1, ("IOInd", 406), ("LSInd", 422), ("CPInd", 438)),
        .. Slots("E", h => Capacity(h) == 2, ("IOatPUDep", 406), ("LSatPUDep", 422), ("CPatPUDep", 438), ("IOatPLDep", 414), ("LSatPLDep", 430), ("CPatPLDep", 446)),
        .. Slots("E", null, ("RatioAxis2", 454)),
    ];

    static readonly Slot[] ConcreteSlots =
    [
        new("A", "UseYldForce", 4, YesNo, Byte: true, First: true), .. Slots("A", OwnForce, ("ForcSFTens", 5), ("ForcSFComp", 13), ("ForcSFBend2", 21), ("ForcSFBend3", 29)),
        .. Slots("A", null, ("DispSFTens", 37), ("DispSFComp", 45)), .. Slots("A", h => !Curved(h), ("DispSFBd2MR", 53), ("DispSFBd3MR", 61)), .. Slots("A", Curved, ("DispSFBd2MC", 53), ("DispSFBd3MC", 61)),
        .. Slots("B", null, ("AlphaT2", 69), ("AlphaC2", 77), ("AlphaT3", 85), ("AlphaC3", 93), ("Beta", 101), ("Gamma", 109)),
        new("C", "CurveShape", 117, HingeShapes, First: true), new("C", "StrngthLoss", 121, YesNo, Byte: true, First: true),
        .. Slots("C", Trilinear, ("FUOverB", 122)), .. Slots("C", h => Loss(h) > 0, ("FDOverBAx", 130), ("FDOverBBend", 138)), .. Slots("C", null, ("FBalance", 146)),
        .. Slots("C", Trilinear, ("DUTens", 154), ("DUComp", 162), ("DUBend2", 170), ("DUBend3", 178)), .. Slots("C", h => Loss(h) > 0, ("DCBend2", 186), ("DCBend3", 194)),
        .. Slots("C", null, ("DETens", 202), ("DEComp", 210), ("DEBend2", 218), ("DEBend3", 226)), .. Slots("C", h => Loss(h) > 0, ("DOverCBend", 234)),
        new("D", "CycDegType", 242, ["None", "BUCDE", "User"], First: true), .. Slots("D", h => Cycle(h) > 0, ("BDegFact", 294)), .. Slots("D", h => Cycle(h) == 2, ("Uor1Bend2", 246), ("Uor1Bend3", 270)),
        .. Slots("D", h => Cycle(h) == 2 || Cycle(h) == 1 && Trilinear(h), ("Uor1DegFact", 302)),
        .. Slots("D", h => Cycle(h) == 2, ("Cor2Bend2", 254), ("Cor2Bend3", 278)), .. Slots("D", h => Cycle(h) > 0, ("Cor2DegFact", 310)),
        .. Slots("D", h => Cycle(h) == 2, ("Dor3Bend2", 262), ("Dor3Bend3", 286)), .. Slots("D", h => Cycle(h) > 0, ("Dor3DegFact", 318), ("EDegFact", 326)),
        new("E", "DefCapType", 334, ["", "Independent of P and V", "", "Dependent on P and V"], First: true), .. Slots("E", h => Capacity(h) == 3, ("PUpper", 338), ("PLower", 346), ("VUpper", 354), ("VLower", 362)),
        .. Slots("E", h => Capacity(h) == 1, ("IOInd", 370), ("LSInd", 402), ("CPInd", 434)),
        .. Slots("E", h => Capacity(h) == 3, ("IOatPUVUDep", 370), ("LSatPUVUDep", 402), ("CPatPUVUDep", 434), ("IOatPUVLDep", 378), ("LSatPUVLDep", 410), ("CPatPUVLDep", 442),
            ("IOatPLVUDep", 386), ("LSatPLVUDep", 418), ("CPatPLVUDep", 450), ("IOatPLVLDep", 394), ("LSatPLVLDep", 426), ("CPatPLVLDep", 458)),
        .. Slots("E", null, ("RatioAxis2", 466)),
    ];

    static string ParametricTable(int type, int k) => type == 13 ? $"{T18}{ParametricTables[k]} - CONC PARAMETRIC PM2M3 - {ParametricNames[k]}" : $"{T19}{ParametricTables[k]} - STEEL PARAMETRIC PM2M3 - {ParametricNames[k]}";

    /// <summary>The rows SAP2000 exports for a hinge, or null when a value is one no save shows.</summary>
    internal static HingeRows? RowsOf(HingeBody h, Func<int, string?> material)
    {
        static string N(double v) => E2k.E2kText.Number(v + 0.0);
        static string W(string[] words, int k) => k >= 0 && k < words.Length && words[k].Length > 0 ? words[k] : throw new InvalidDataException("a word no save shows");
        var tables = new List<(string, List<List<(string, string)>>)>();
        List<List<(string, string)>> Table(string name) { var l = new List<List<(string, string)>>(); tables.Add((name, l)); return l; }
        List<(string, string)> Length() => h.Nl[56] == 1 ? [("LengthType", "Relative"), ("SSRelLen", N(HingeBody.Dbl(h.Nl, 48)))] : [("LengthType", "Absolute"), ("SSAbsLen", N(HingeBody.Dbl(h.Nl, 48)))];
        try
        {
            var dof = W(HingeTypes, h.Type);
            var c0 = h.Curves[0];
            var tail = h.AfterGroups;
            if (h.Type is >= 1 and <= 6 && h.ForceControlled)
            {
                List<(string, string)> r = [("DOFType", dof), ("Symmetric", h.Symmetric ? "Yes" : "No"), ("DropLoad", W(YesNo, tail[40]))];
                // The most force is a ratio of the yield force (1) or a value the engineer gives (2, FH1 of 2026-12-23: 123 and -124).
                var (most, first) = HingeBody.Int(tail, 4) == 2 ? (h.Type >= 4 ? "Moment" : "Force", 24) : ("Ratio", 8);
                r.Add(("MaxType", first == 24 ? "Value" : "Ratio")); r.Add((most + "Pos", N(HingeBody.Dbl(tail, first))));
                if (!h.Symmetric) r.Add((most + "Neg", N(HingeBody.Dbl(tail, first + 8))));
                for (var i = 0; i < 3; i++) r.Add((new[] { "IOPos", "LSPos", "CPPos" }[i], N(HingeBody.Dbl(c0, 303 + 8 * i))));
                if (!h.Symmetric) for (var i = 0; i < 3; i++) r.Add((new[] { "IONeg", "LSNeg", "CPNeg" }[i], N(HingeBody.Dbl(c0, 332 + 8 * i))));
                Table(T05).Add(r);
            }
            else if (h.Interacting)
            {
                var (axial, angles) = h.Groups[h.Group];
                if (h.ForceControlled)
                    Table(T10).Add([("DOFType", dof), ("CapFactor", N(HingeBody.Dbl(tail, 8))), ("DropLoad", W(YesNo, tail[40])), ("IO", N(HingeBody.Dbl(c0, 303))), ("LS", N(HingeBody.Dbl(c0, 311))), ("CP", N(HingeBody.Dbl(c0, 319)))]);
                else
                {
                    var user = h.Nl[15] == 0;
                    List<(string, string)> r = [("DOFType", dof), ("FDType", W(["", "Moment-Rot", "Moment-Curve"], HingeBody.Int(h.Nl, 57))), .. Length(), ("SFType", user ? "User Defined" : "Yield")];
                    if (user) r.Add((Curved(h) ? "UserSFCur" : "UserSFRot", N(HingeBody.Dbl(h.Nl, 24))));
                    r.Add(("BeyondE", tail[0] == 1 ? "Extrapolated" : "To Zero"));
                    r.Add(h.Type is 7 or 8 ? ("PMSym", W(["Yes", "No"], h.Symmetry)) : ("PMMorMMSym", W(["Circular", "Double", "None"], h.Symmetry)));
                    Table(T06).Add(r);
                    var fs = Table(T07);
                    for (var i = 0; i < Math.Max(axial.Count, angles.Count); i++)
                    {
                        List<(string, string)> x = [];
                        if (i < axial.Count && h.Type != 9) x.Add(("AxForce", N(axial[i])));
                        if (i < angles.Count) x.Add(("Angle", N(angles[i])));
                        if (x.Count > 0) fs.Add(x);
                    }
                    if (axial.Count * angles.Count != h.Curves.Count) return null;
                    var (points, limits) = (Table(T08), Table(T09));
                    for (var i = 0; i < h.Curves.Count; i++)
                    {
                        List<(string, string)> at = [("AxForce", N(axial[i / angles.Count])), ("Angle", N(angles[i % angles.Count]))];
                        for (var p = 0; p < 5; p++) points.Add([.. at, ("FDPoint", "ABCDE"[p].ToString()), ("MomRatio", N(HingeBody.Dbl(h.Curves[i], 86 + 8 * (p + 4)))), ("RCRatio", N(HingeBody.Dbl(h.Curves[i], 9 + 8 * (p + 4))))]);
                        for (var p = 0; p < 3; p++) limits.Add([.. at, ("ACPoint", new[] { "IO", "LS", "CP" }[p]), ("AC", N(HingeBody.Dbl(h.Curves[i], 245 + 8 * p)))]);
                    }
                }
                var s = h.Surfaces[h.Group];
                var source = HingeBody.Int(s.End, 72);
                List<(string, string)> g = [("DOFType", dof), ("IntType", W(SurfaceTypes, source))];
                if (h.Type == 9) g.Add(("PForM2M3", "0")); // table-made ones keep no force either (Z1)
                else g.Add(("PCurve", HingeBody.Int(s.Head, 4) switch { -1 => "Elastic-Plastic", 0 => "Proportional", _ => throw new InvalidDataException("P curve") }));
                if (source == 0)
                {
                    var scale = (int k) => N(HingeBody.Dbl(s.End, 48 + 8 * k));
                    if (h.Type == 9)
                    {
                        if (s.Points.Length != 1) return null;
                        g.AddRange([("SymMMandPMM", s.Head[17] == 1 ? "Circular" : "Double"), ("NumPoints", s.Points[0].Length.ToString(CultureInfo.InvariantCulture)), ("ScaleM2", scale(1)), ("ScaleM3", scale(2))]);
                        Table(T11).Add(g);
                        Table(T12).AddRange(s.Points[0].Select((x, i) => new List<(string, string)> { ("DOFType", dof), ("PointNum", (i + 1).ToString(CultureInfo.InvariantCulture)), ("M2", N(x[1])), ("M3", N(x[2])) }));
                    }
                    else if (h.Type is 7 or 8)
                    {
                        // P-M3 as Z1's ZI-PM3U; P-M2 the same with its own moment.
                        if (s.Points.Length == 0 || s.Points[0].Length != 1) return null;
                        var m = h.Type - 6;
                        g.AddRange([("SymPM", "Yes"), ("NumCurves", "1"), ("NumPoints", s.Points.Length.ToString(CultureInfo.InvariantCulture)), ("ScaleP", scale(0)), ($"ScaleM{m + 1}", scale(m))]);
                        Table(T11).Add(g);
                        Table(T12).AddRange(s.Points.Select((x, i) => new List<(string, string)> { ("DOFType", dof), ("CurveNum", "1"), ("PointNum", (i + 1).ToString(CultureInfo.InvariantCulture)), ("P", N(x[0][0])), ($"M{m + 1}", N(x[0][m])) }));
                    }
                    else
                    {
                        // P-M2-M3, doubly symmetric: SAP2000's own five curves of eleven points are kept the same way in every hinge (S10).
                        if (s.Points.Length == 0 || s.Points[0].Length < 3) return null;
                        var curves = s.Points[0].Length;
                        g.AddRange([("SymMMandPMM", "Double"), ("NumCurves", curves.ToString(CultureInfo.InvariantCulture)), ("NumPoints", s.Points.Length.ToString(CultureInfo.InvariantCulture)), ("ScaleP", scale(0)), ("ScaleM2", scale(1)), ("ScaleM3", scale(2))]);
                        Table(T11).Add(g);
                        var data = Table(T12);
                        for (var c = 0; c < curves; c++)
                            for (var i = 0; i < s.Points.Length; i++)
                                data.Add([("DOFType", dof), ("CurveNum", (c + 1).ToString(CultureInfo.InvariantCulture)), ("PointNum", (i + 1).ToString(CultureInfo.InvariantCulture)), ("P", N(s.Points[i][c][0])), ("M2", N(s.Points[i][c][1])), ("M3", N(s.Points[i][c][2]))]);
                    }
                }
                else Table(T11).Add(g);
            }
            else if (h.Type is 11 or 12)
            {
                List<(string, string)> r = [("HingeType", dof)];
                if (h.Type == 11) { r.Add(("DefType", W(["User Defined", "From Section"], HingeBody.Int(h.FiberHead, 4)))); r.AddRange(Length()); }
                Table(T13).Add(r);
                if (h.Fibers is { Count: > 0 } fibers)
                    Table(T14).AddRange(fibers.Select(f =>
                    {
                        List<(string, string)> x = [("Area", N(HingeBody.Dbl(f, 12)))];
                        if (h.Type == 11) x.Add(("Coord3", N(HingeBody.Dbl(f, 28))));
                        x.Add(("Coord2", N(HingeBody.Dbl(f, 20))));
                        x.Add(("Material", material(HingeBody.Int(f, 4)) ?? throw new InvalidDataException("material")));
                        return x;
                    }));
            }
            else if (h.Type is 13 or 14)
            {
                var b = h.Parametric;
                for (var k = 0; k < 5; k++)
                {
                    List<(string, string)> r = [];
                    if (k == 0) { r.Add(("FDType", Curved(h) ? "Moment-Curve" : "Moment-Rot")); if (Curved(h)) r.AddRange(Length()); }
                    foreach (var s in (h.Type == 13 ? ConcreteSlots : SteelSlots).Where(s => s.Table == ParametricTables[k] && (s.When is null || s.When(h))))
                        r.Add((s.Field, s.Words is null ? N(HingeBody.Dbl(b, s.At)) : W(s.Words, s.Byte ? b[s.At] : HingeBody.Int(b, s.At))));
                    Table(ParametricTable(h.Type, k)).Add(r);
                }
            }
            else return null;
            return new HingeRows(tables);
        }
        catch (InvalidDataException) { return null; }
    }

    /// <summary>The hinge that these rows make: the one there is with the values the rows give, or for a new one (or another type)
    /// SAP2000's own defaults of its type with them. Null with the reason when they say something no save shows.</summary>
    internal static (HingeBody? Hinge, string Why) HingeOf(HingeRows given, HingeBody? was, Func<string, int> material, Func<int, string?> materialName, bool kn = false)
    {
        List<List<(string Key, string Value)>> Of(string t) => given.Tables.FirstOrDefault(x => x.Table.StartsWith(t, StringComparison.OrdinalIgnoreCase)).Rows ?? [];
        static string V(List<(string Key, string Value)> r, string k) => r.FirstOrDefault(x => x.Key.Equals(k, StringComparison.OrdinalIgnoreCase)).Value ?? "";
        string Any(string t, string k) => Of(t).Select(r => V(r, k)).FirstOrDefault(v => v.Length > 0) ?? "";
        var force = Of(T05).Count > 0 || Of(T10).Count > 0;
        var word = new[] { Any(T05, "DOFType"), Any(T10, "DOFType"), Any(T06, "DOFType"), Any(T11, "DOFType"), Any(T13, "HingeType") }.FirstOrDefault(w => w.Length > 0)
            ?? (given.Tables.Any(t => t.Table.StartsWith(T18, StringComparison.OrdinalIgnoreCase)) ? HingeTypes[13] : given.Tables.Any(t => t.Table.StartsWith(T19, StringComparison.OrdinalIgnoreCase)) ? HingeTypes[14] : "");
        var type = Array.FindIndex(HingeTypes, w => w.Length > 0 && w.Equals(word, StringComparison.OrdinalIgnoreCase));
        if (type < 0) return (null, "of a type its rows do not name");
        if (was is null || was.Type != type || was.ForceControlled != force)
        {
            var kind = type switch { <= 6 => "Force Controlled Moment M3", >= 7 and <= 10 when force => "Force Controlled Interacting P-M2-M3", _ => HingeTypes[type] };
            if (type <= 6 && !force) return (null, "of a type its rows do not name");
            var seed = KindBytes(HingeKinds.First(k => k.What == kind));
            if (kn) HingeUnits(seed, false);
            was = HingeBody.Read(seed)!;
        }
        var h = HingeBody.Read(was.Bytes())!;
        HingeBody.Put(h.Head, 0, type);
        string? why = null;
        void Num(List<(string Key, string Value)> r, string k, byte[] b, int at)
        {
            if (V(r, k) is not { Length: > 0 } v) return;
            if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && double.IsFinite(x)) HingeBody.Put(b, at, x); else why ??= $"whose {k} is {v}";
        }
        double Value(List<(string Key, string Value)> r, string k, double d)
        {
            if (V(r, k) is not { Length: > 0 } v) return d;
            if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && double.IsFinite(x)) return x;
            why ??= $"whose {k} is {v}";
            return d;
        }
        int Pick(List<(string Key, string Value)> r, string k, string[] words, int d)
        {
            if (V(r, k) is not { Length: > 0 } v) return d;
            var i = Array.FindIndex(words, w => w.Length > 0 && w.Equals(v, StringComparison.OrdinalIgnoreCase));
            if (i < 0) { why ??= $"whose {k} is {v}"; return d; }
            return i;
        }
        void LengthOf(List<(string Key, string Value)> r)
        {
            h.Nl[56] = (byte)Pick(r, "LengthType", ["Absolute", "Relative"], h.Nl[56]);
            Num(r, h.Nl[56] == 1 ? "SSRelLen" : "SSAbsLen", h.Nl, 48);
        }
        var tail = h.AfterGroups;
        foreach (var r in Of(T05))
        {
            h.Symmetric = Pick(r, "Symmetric", YesNo, h.Symmetric ? 1 : 0) == 1;
            tail[40] = (byte)Pick(r, "DropLoad", YesNo, tail[40]);
            Num(r, "RatioPos", tail, 8);
            if (h.Symmetric) HingeBody.Put(tail, 16, HingeBody.Dbl(tail, 8)); else Num(r, "RatioNeg", tail, 16);
            var most = h.Type >= 4 ? "Moment" : "Force";
            var byValue = Pick(r, "MaxType", ["", "Ratio", "Value"], HingeBody.Int(tail, 4)) == 2;
            if (!byValue && HingeBody.Int(tail, 4) == 2) { HingeBody.Put(tail, 24, 1.0); HingeBody.Put(tail, 32, -1.0); } // what a ratio one has there
            HingeBody.Put(tail, 4, byValue ? 2 : 1);
            if (byValue)
            {
                Num(r, most + "Pos", tail, 24);
                if (h.Symmetric) HingeBody.Put(tail, 32, -HingeBody.Dbl(tail, 24)); else Num(r, most + "Neg", tail, 32);
            }
            for (var i = 0; i < 3; i++)
            {
                Num(r, new[] { "IOPos", "LSPos", "CPPos" }[i], h.Curves[0], 303 + 8 * i);
                if (!h.Symmetric) Num(r, new[] { "IONeg", "LSNeg", "CPNeg" }[i], h.Curves[0], 332 + 8 * i);
            }
        }
        foreach (var r in Of(T10))
        {
            Num(r, "CapFactor", tail, 8); tail[40] = (byte)Pick(r, "DropLoad", YesNo, tail[40]);
            Num(r, "IO", h.Curves[0], 303); Num(r, "LS", h.Curves[0], 311); Num(r, "CP", h.Curves[0], 319);
        }
        foreach (var r in Of(T06))
        {
            HingeBody.Put(h.Nl, 57, Pick(r, "FDType", ["", "Moment-Rot", "Moment-Curve"], HingeBody.Int(h.Nl, 57)));
            LengthOf(r);
            h.Nl[15] = (byte)Pick(r, "SFType", ["User Defined", "Yield"], h.Nl[15]);
            if (h.Nl[15] == 0) Num(r, Curved(h) ? "UserSFCur" : "UserSFRot", h.Nl, 24);
            tail[0] = (byte)Pick(r, "BeyondE", ["To Zero", "Extrapolated"], tail[0]);
            h.Symmetry = type is 7 or 8 ? Pick(r, "PMSym", ["Yes", "No"], h.Symmetry) : Pick(r, "PMMorMMSym", ["Circular", "Double", "None"], h.Symmetry);
        }
        if (h.Interacting && !force)
        {
            var (axial, angles) = h.Groups[h.Group];
            if (Of(T07) is { Count: > 0 } fs)
            {
                List<double> Some(string k, List<double> d) => fs.Any(r => V(r, k).Length > 0) ? [.. fs.Where(r => V(r, k).Length > 0).Select(r => Value(r, k, 0))] : d;
                (axial, angles) = (type == 9 ? axial : Some("AxForce", axial), Some("Angle", angles));
                if (axial.Distinct().Count() != axial.Count || angles.Distinct().Count() != angles.Count) return (null, "with an axial force or an angle twice");
                // SAP2000's own form (p3-hinge-pm2.png): one curve at 0 (P-M2) or 90 (P-M3), the one 180 further too when not symmetric. By
                // table SAP2000 26.3 made a P-M3 hinge at 0 (Z1), which is read.
                var a0 = type == 8 ? 90.0 : 0.0;
                if (type is 7 or 8 && !(angles is [0] || angles.SequenceEqual([a0]) || h.Symmetry == 1 && angles.SequenceEqual([a0, a0 + 180]))) return (null, "with angles its form does not have");
                h.Groups[h.Group] = (axial, angles);
                var first = h.Curves[0];
                while (h.Curves.Count > axial.Count * angles.Count) h.Curves.RemoveAt(h.Curves.Count - 1);
                while (h.Curves.Count < axial.Count * angles.Count) h.Curves.Add((byte[])first.Clone());
                if (h.Curves.Count > 1)
                    for (var i = 0; i < h.Curves.Count; i++) { HingeBody.Put(h.Curves[i], 163, i / angles.Count + 1.0); HingeBody.Put(h.Curves[i], 171, i % angles.Count + 1.0); }
            }
            byte[]? CurveOf(List<(string Key, string Value)> r)
            {
                var (a, g) = (axial.FindIndex(v => Near(v, Value(r, "AxForce", axial[0]))), angles.FindIndex(v => Near(v, Value(r, "Angle", angles[0]))));
                if (a < 0 || g < 0) why ??= "with a curve at an axial force or an angle it does not have";
                return a < 0 || g < 0 ? null : h.Curves[a * angles.Count + g];
            }
            foreach (var r in Of(T08))
                if (CurveOf(r) is { } c)
                {
                    var p = Pick(r, "FDPoint", ["A", "B", "C", "D", "E"], -1);
                    if (p < 0) return (null, "with a point no curve has");
                    Num(r, "MomRatio", c, 86 + 8 * (p + 4)); Num(r, "RCRatio", c, 9 + 8 * (p + 4));
                }
            foreach (var r in Of(T09))
                if (CurveOf(r) is { } c)
                {
                    var p = Pick(r, "ACPoint", ["IO", "LS", "CP"], -1);
                    if (p < 0) return (null, "with an acceptance point no curve has");
                    Num(r, "AC", c, 245 + 8 * p);
                }
        }
        foreach (var r in Of(T11))
        {
            var s = h.Surfaces[h.Group];
            var before = HingeBody.Int(s.End, 72);
            var source = Pick(r, "IntType", SurfaceTypes, before);
            if (type != 9) HingeBody.Put(s.Head, 4, Pick(r, "PCurve", ["Elastic-Plastic", "Proportional"], HingeBody.Int(s.Head, 4) + 1) - 1);
            // The window gives the four surfaces one source (S10); a typed one leaves the other three "From Material" (Z1).
            if (source != before) foreach (var other in h.Surfaces.Where(x => x == s || HingeBody.Int(x.End, 72) == before)) HingeBody.Put(other.End, 72, other == s ? source : source == 0 ? 4 : source);
            if (source != 0) continue;
            // The surface's own symmetry: double in one byte, circular in the next (NPQ8 H5, 2026-12-31).
            if (type == 9 && Pick(r, "SymMMandPMM", ["Double", "Circular"], s.Head[17]) is var round) (s.Head[16], s.Head[17]) = ((byte)(1 - round), (byte)round);
            HingeBody.Put(s.End, 48, Value(r, "ScaleP", HingeBody.Dbl(s.End, 48))); HingeBody.Put(s.End, 56, Value(r, "ScaleM2", HingeBody.Dbl(s.End, 56))); HingeBody.Put(s.End, 64, Value(r, "ScaleM3", HingeBody.Dbl(s.End, 64)));
            if (Of(T12) is not { Count: > 0 } typed) { if (before != 0) return (null, "with an interaction surface typed in without its points"); continue; }
            if (typed.Count < 2 || type != 10 && typed.Where((x, i) => Value(x, "PointNum", i + 1) != i + 1).Any()) return (null, "with interaction points out of their order");
            var points = typed.Select(x => new[] { Value(x, "P", 0), Value(x, "M2", 0), Value(x, "M3", 0) }).ToArray();
            var curves = type == 10 ? (int)Value(r, "NumCurves", 0) : 1;
            if (type == 10 && (curves < 3 || typed.Count % curves != 0 || typed.Where((x, i) => Value(x, "CurveNum", 0) != i / (typed.Count / curves) + 1).Any())) return (null, "with interaction curves out of their order");
            var each = points.Length / curves;
            s.Points = type == 9 ? [points] : [.. Enumerable.Range(0, each).Select(i => Enumerable.Range(0, curves).Select(c => points[c * each + i]).ToArray())];
            for (var i = 0; i < 3; i++) { HingeBody.Put(s.End, 8 * i, points[0][i]); HingeBody.Put(s.End, 24 + 8 * i, type == 9 && s.Head[17] == 1 ? i == 2 ? Math.Max(points[0][1], points[0][2]) : 0 : points[^1][i]); } // a circle's last point is its first about 3
        }
        foreach (var r in Of(T13))
        {
            if (type == 11) HingeBody.Put(h.FiberHead, 4, Pick(r, "DefType", ["User Defined", "From Section"], HingeBody.Int(h.FiberHead, 4)));
            LengthOf(r);
        }
        if (type is 11 or 12)
        {
            var fibers = Of(T14);
            if (type == 11 && HingeBody.Int(h.FiberHead, 4) == 1 && fibers.Count > 0) return (null, "from its section with fibres of its own");
            if (fibers.Count == 0 && h.Fibers is not null && Of(T13).Count > 0) (h.Fibers, h.FiberCount) = (null, 0);
            if (fibers.Count > 0)
            {
                h.Fibers = []; h.FiberCount = fibers.Count;
                foreach (var r in fibers)
                {
                    var place = material(V(r, "Material"));
                    if (place < 1) return (null, $"with a fibre of material {V(r, "Material")}, which the model does not have");
                    var f = new byte[45];
                    HingeBody.Put(f, 0, 2); HingeBody.Put(f, 4, place);
                    HingeBody.Put(f, 12, Value(r, "Area", 0)); HingeBody.Put(f, 20, Value(r, "Coord2", 0)); HingeBody.Put(f, 28, Value(r, "Coord3", 0));
                    h.Fibers.Add(f);
                }
            }
        }
        if (type is 13 or 14)
        {
            var slots = type == 13 ? ConcreteSlots : SteelSlots;
            for (var k = 0; k < 5; k++)
                foreach (var r in Of((type == 13 ? T18 : T19) + ParametricTables[k]))
                {
                    if (k == 0)
                    {
                        HingeBody.Put(h.Nl, 57, Pick(r, "FDType", ["", "Moment-Rot", "Moment-Curve"], HingeBody.Int(h.Nl, 57)));
                        LengthOf(r);
                    }
                    // The words first: they say which numbers there are.
                    foreach (var first in new[] { true, false })
                        foreach (var s in slots.Where(s => s.Table == ParametricTables[k] && s.First == first && (first || s.When is null || s.When(h))))
                            if (s.Words is null) Num(r, s.Field, h.Parametric, s.At);
                            else if (V(r, s.Field).Length > 0)
                            {
                                var w = Pick(r, s.Field, s.Words, s.Byte ? h.Parametric[s.At] : HingeBody.Int(h.Parametric, s.At));
                                if (s.Byte) h.Parametric[s.At] = (byte)w; else HingeBody.Put(h.Parametric, s.At, w);
                            }
                }
        }
        if (why is not null) return (null, why);
        // Every value given has to be one the file gives back, so nothing is dropped without a word.
        if (RowsOf(h, materialName) is not { } back) return (null, "with values no save shows");
        foreach (var (table, rows) in given.Tables)
        {
            if (table.StartsWith("HINGES DEF 01", StringComparison.OrdinalIgnoreCase)) continue;
            var mine = back.Tables.FirstOrDefault(t => t.Table.Equals(table, StringComparison.OrdinalIgnoreCase)).Rows;
            if (mine is null || mine.Count != rows.Count) return (null, $"with rows of {table} no save shows");
            for (var i = 0; i < rows.Count; i++)
                foreach (var (k, v) in rows[i])
                    if (v.Length > 0 && !k.Equals("AssignHinge", StringComparison.OrdinalIgnoreCase) && !(k.Equals("DOFType", StringComparison.OrdinalIgnoreCase) && V(mine[i], k).Length == 0)
                        && !(k is "Fiber" or "CurveNum" && V(mine[i], k).Length == 0) && !(k is "NumAxForce" or "NumAngle") && !Same(v, V(mine[i], k)))
                        return (null, $"whose {k} is {v}, which no save shows");
        }
        return (h, "");
        static bool Near(double a, double b) => Math.Abs(a - b) <= 1e-9 * Math.Max(1, Math.Abs(a));
        static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase)
            || double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out var y) && Near(x, y);
    }

    /// <summary>True for a hinge property SAP2000 made itself for one frame, from the property assigned to it.</summary>
    internal static bool Generated(Value h) => h.Items?[^1].Bytes is { Length: >= 7410 - 2000 } b && HingeBody.Int(b, b.Length - 15) == 2;
    /// <summary>The place, from 1, of the property a generated hinge comes from.</summary>
    internal static int GeneratedFrom(Value h) => h.Items![^1].Bytes is var b ? HingeBody.Int(b, b.Length - 19) : 0;

    Func<string, int> HingeMaterialPlace => name => List("Materials").FindIndex(m => m.Field("Name")?.Text.Equals(name, StringComparison.OrdinalIgnoreCase) == true) + 1;
    Func<int, string?> MaterialName => MaterialNames(List("Materials"));
    internal static Func<int, string?> MaterialNames(List<Value> materials) => k => k >= 1 && k <= materials.Count ? materials[k - 1].Field("Name")?.Text : null;

    /// <summary>The rows of a hinge property of this kind, or null for one whose fields are not known.</summary>
    internal static HingeRows? ReadHingeRows(Value h, List<Value> materials) => h.Items?[^1].Bytes is { } b && HingeBody.Read(b) is { } body ? RowsOf(body, MaterialNames(materials)) : null;

    /// <summary>Adds a hinge property with these rows, or gives one these values (Z1 and Z2, 2026-12-23).</summary>
    public void PutHingeRows(string name, HingeRows rows)
    {
        Unlocked();
        var list = HingeProperties();
        var p = list.FindIndex(h => h.Field("Name")?.Text == name);
        var (hinge, why) = HingeOf(rows, p >= 0 ? HingeBody.Read(list[p].Items![^1].Bytes) : null, HingeMaterialPlace, MaterialName, InKn);
        if (hinge is null) throw Refused($"hinge property {name} {why}");
        // A new one stands before the hinges generated for frames, not last (Y1d).
        if (p < 0) { AddDefaultHingeM3(name); p = list.FindIndex(h => h.Field("Name")?.Text == name); }
        list[p].Items![^1].Bytes = hinge.Bytes();
        MakeAgain(list, p, name);
        // A P-M2-M3 surface of the user's own, double symmetric: SAP2000 kept the property and the frame's hinge as written (NPQ14 G2, 2026-12-31).
        if (hinge.Type == 7 && rows.Tables.Any(t => t.Table.StartsWith(T12, StringComparison.OrdinalIgnoreCase) && t.Rows.Count > 0))
            NotProven($"hinge property {name} with a typed {HingeTypes[hinge.Type]} surface: only P-M3 and M2-M3 ones were in a save");
    }

    /// <summary>The hinges generated for frames from a property that changed, made again from it as SAP2000 26.3 did when an interacting
    /// hinge was given a third angle (NPQ8 D2-angles-1, 2026-12-31): each keeps its name, its frame and its place on it.</summary>
    void MakeAgain(List<Value> list, int p, string name)
    {
        var frames = List("Frames");
        if (!root.Field("BR")!.Items!.Any(v => v.Field("FrameHinges") is not null)) return;
        var assigns = HingeList();
        var again = new List<(Value Hinge, byte[] Bytes)>();
        for (var i = 0; i < assigns.Count; i++)
            foreach (var on in assigns[i].Field("Hinges")?.Items ?? [])
            {
                var b = on.Items![0].Bytes;
                if (System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(b) != p + 1 || System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(4)) is not (> 0 and var made)) continue;
                var own = Item(list, made, "generated hinge");
                var frame = Item(frames, i + 1, "frame");
                var label = frame.Items![FName].Text;
                var bytes = MadeForFrame(list[p].Items![^1].Bytes, name, frame, label, PlaceOf(on));
                own.Items![^1].Bytes[^19..].CopyTo(bytes, bytes.Length - 19); // which property, generated, and the frame
                if (MayNotDrop(assigns[i]))
                {
                    var whole = Clone(own);
                    whole.Items![^1].Bytes = bytes;
                    bytes = DropChanged(list[p], whole, true, label);
                }
                again.Add((own, bytes));
            }
        foreach (var (h, bytes) in again) h.Items![^1].Bytes = bytes;
    }

    /// <summary>All of a hinge's rows with the ones given in them, SAP2000's defaults in the rest; null when no save shows them.</summary>
    internal static HingeRows? WholeHinge(HingeRows given)
    {
        // Any material will do here: the place each has in the model is looked up when the hinge is written.
        var names = given.Tables.SelectMany(t => t.Rows).SelectMany(r => r).Where(x => x.Key == "Material").Select(x => x.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        string? Name(int k) => k >= 1 && k <= names.Count ? names[k - 1] : null;
        return HingeOf(given, null, m => names.FindIndex(n => n.Equals(m, StringComparison.OrdinalIgnoreCase)) + 1, Name).Hinge is { } h ? RowsOf(h, Name) : null;
    }
}
