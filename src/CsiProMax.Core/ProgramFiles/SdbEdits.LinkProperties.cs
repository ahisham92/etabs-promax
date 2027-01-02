using System.Buffers.Binary;
using System.Globalization;
using Kind = CsiProMax.ProgramFiles.RecordLayouts.Kind;

namespace CsiProMax.ProgramFiles;

/// <summary>Link properties of every kind the program has, from SAP2000's own table rows and back to them. Gap, hook, plastic (Wen), sliding
/// (friction) isolator, multilinear elastic and multilinear plastic links, rotational inertias, the length and area for springs, shear
/// distances, fixed directions and the stiffness options come from SC1a, SC1b and SC1k (SAP2000 26.3, 2026-12-23); linear, damper and
/// rubber isolator links from P1, P7, P9 and P15; T/C friction, triple pendulum and high damping rubber isolators, the linear exponential,
/// bilinear, friction spring and Sumitomo dampers and every other hysteresis from SC3a to SC3d (2026-12-24, Ahmed: build what is left). A record is only read when these fields give the same bytes again
/// (<see cref="ReadLink"/>), so nothing a link holds is passed over.</summary>
public sealed partial class SdbEdits
{
    /// <summary>One direction of a link: U1 to R3 by number.</summary>
    public sealed record LinkDof(int Dof)
    {
        public bool Fixed { get; init; }
        public bool Nonlinear { get; init; }
        public double KE { get; init; }
        public double CE { get; init; }
        /// <summary>The nonlinear stiffness.</summary>
        public double K { get; init; }
        /// <summary>The type's own values, in the order of <see cref="LinkValues"/>.</summary>
        public double[] Values { get; init; } = [];
        /// <summary>A multilinear direction's points, force then deformation, as its rows give them.</summary>
        public IReadOnlyList<(double Force, double Displ)> Points { get; init; } = [];
        /// <summary>A multilinear plastic direction's hysteresis, by its number in <see cref="LinkHysteresis"/>, and the pivot's Alpha1, Alpha2, Beta1, Beta2 and Eta.</summary>
        public int Hysteresis { get; init; }
        public double[]? Pivot { get; init; }
        /// <summary>A concrete, BRB hardening or degrading direction's values, in the order of <see cref="LinkHysteresisTables"/>.</summary>
        public double[]? Hysteretic { get; init; }
    }

    /// <summary>A link property as its rows give it.</summary>
    public sealed record LinkShape(int Type)
    {
        public double Mass { get; init; }
        public double Weight { get; init; }
        public double[] Inertia { get; init; } = [0, 0, 0];
        public double DefLength { get; init; } = 1;
        public double DefArea { get; init; } = 1;
        public double[] PDelta { get; init; } = [0, 0, 0, 0];
        /// <summary>The distances to shear of U2 and U3.</summary>
        public double[] Shear { get; init; } = [0, 0];
        public int StiffL { get; init; } = 2;
        public int StiffD { get; init; } = 1;
        public double DampingFactor { get; init; } = 1;
        public long Color { get; init; } = 8421504;
        /// <summary>A damper's choice of a fixed length one, its length, modulus and area.</summary>
        public double[] Fluid { get; init; } = [];
        public IReadOnlyList<LinkDof> Dofs { get; init; } = [];
        /// <summary>A linear link's stiffness and damping between two directions, by their place in the 6x6 upper triangle.</summary>
        public IReadOnlyList<(int Place, double K, double C)> Coupled { get; init; } = [];
    }

    /// <summary>The link types by the number the record starts with, as LinkType says them, and the table of their directions.</summary>
    public static readonly (int Type, string Word, string Table)[] LinkTypes =
    [
        (1, "Linear", "LINK PROPERTY DEFINITIONS 02 - LINEAR"), (2, "Damper - Exponential", "LINK PROPERTY DEFINITIONS 04 - DAMPER"),
        (3, "Gap", "LINK PROPERTY DEFINITIONS 05 - GAP"), (4, "Hook", "LINK PROPERTY DEFINITIONS 06 - HOOK"),
        (5, "Plastic (Wen)", "LINK PROPERTY DEFINITIONS 10 - PLASTIC (WEN)"), (6, "Rubber Isolator", "LINK PROPERTY DEFINITIONS 07 - RUBBER ISOLATOR"),
        (7, "Friction Isolator", "LINK PROPERTY DEFINITIONS 08 - SLIDING ISOLATOR"), (8, "MultiLinear Elastic", "LINK PROPERTY DEFINITIONS 03 - MULTILINEAR"),
        (9, "MultiLinear Plastic", "LINK PROPERTY DEFINITIONS 11 - MULTILINEAR PLASTIC"),
        (10, "T/C Friction Isolator", "LINK PROPERTY DEFINITIONS 09 - TC SLIDING ISOLATOR"), (11, "Triple Pendulum Isolator", "LINK PROPERTY DEFINITIONS 12 - TRIPLE PENDULUM ISOLATOR"),
        (12, "Damper - Linear Exponential", "LINK PROPERTY DEFINITIONS 13 - LINEAR EXPONENTIAL DAMPER"), (13, "Damper - Bilinear", "LINK PROPERTY DEFINITIONS 14 - BILINEAR DAMPER"),
        (14, "Damper - Friction Spring", "LINK PROPERTY DEFINITIONS 15 - FRICTION SPRING DAMPER"), (15, "High Damping Rubber Isolator", "LINK PROPERTY DEFINITIONS 16 - HIGH DAMPING RUBBER ISOLATOR"),
        (16, "Damper - Sumitomo Rubber GR4", "LINK PROPERTY DEFINITIONS 17 - SUMITOMO DAMPER"),
    ];

    public const string LinkHysteresisPrefix = "LINK PROPERTY DEFINITIONS - HYSTERESIS - ";

    /// <summary>The tables of a multilinear plastic direction's hysteresis values (SC3c): concrete, BRB hardening and degrading, each with its
    /// columns in the order the record holds them. Pivot's are in the type's own table.</summary>
    public static readonly (int Hysteresis, string Table, string[] Columns)[] LinkHysteresisTables =
    [
        (4, LinkHysteresisPrefix + "CONCRETE", ["EnrgyDegFac"]),
        (5, LinkHysteresisPrefix + "BRB HARDENING", ["IsSymmetric", "TensHardFac", "TensMaxPdef", "TensAccPDef", "TensProAcc", "CompHardFac", "CompMaxPDef", "CompAccPDef", "CompProAcc"]),
        (6, LinkHysteresisPrefix + "DEGRADING", ["IsSymmetric", "Tensf0", "Tensf1", "Tensf2", "Tensx1", "Tensx2", "TensADWtFac", "Compf0", "Compf1", "Compf2", "Compx1", "Compx2", "CompADWtFac", "StiffWtFac", "LrgSmlWtFac"]),
    ];

    public static readonly string[] LinkDirections = ["U1", "U2", "U3", "R1", "R2", "R3"];

    /// <summary>What a nonlinear direction of a type has beside its stiffness: the word of its column (Trans* or Rot* where it starts so)
    /// and its place in the record's list of 30.</summary>
    public static IReadOnlyList<(string Word, int Place)> LinkValues(int type, int dof) => type switch
    {
        2 => [("*C", dof), ("CExp", 6 + dof)],
        3 or 4 => [("*Open", dof)],
        5 => [("*Yield", dof), ("Ratio", 6 + dof), ("YieldExp", 12 + dof)],
        6 when dof is 1 or 2 => [("*Yield", dof - 1), ("Ratio", dof + 1)],
        7 when dof == 0 => [("*C", 17)],
        7 when dof is 1 or 2 => [("Slow", dof - 1), ("Fast", dof + 1), ("Rate", dof + 3), ("Radius", dof + 5)],
        10 when dof == 0 => [("*KTens", 16), ("GapComp", 14), ("GapTens", 15), ("*C", 17)],
        10 when dof is 1 or 2 => [("SlowComp", dof - 1), ("SlowTens", dof + 1), ("FastComp", dof + 3), ("FastTens", dof + 5), ("RateComp", dof + 7), ("RateTens", dof + 9), ("Radius", dof + 11)],
        11 when dof == 0 => [("*C", 0)],
        11 when dof is 1 or 2 => PendulumValues,
        12 => [("*C", dof), ("CExp", 6 + dof), (dof < 3 ? "ForceLimit" : "MomLimit", 12 + dof)],
        13 => [("*C", dof), ("*Cy", 6 + dof), (dof < 3 ? "ForceLimit" : "MomLimit", 12 + dof)],
        14 => [("*K1", dof), ("*K2", 6 + dof), ("*U0", 12 + dof), ("*Us", 18 + dof), ("ActiveDir", 24 + dof)],
        15 when dof is 1 or 2 => [.. RubberValues.Select((w, i) => (w, i))],
        16 when dof < 3 => [.. SumitomoValues.Select((w, i) => (w, 7 * dof + i))],
        _ => [],
    };

    // The one set U2 and U3 share on the program's form (SC3a): the heights, whether the outer surfaces differ, then six values for each of the
    // outer top, outer bottom, inner top and inner bottom surface; the last is always the same as the inner top.
    static readonly (string Word, int Place)[] PendulumValues = [("HeightOut", 1), ("HeightIn", 2), ("SymOut", 3),
        .. new[] { "K", "Slow", "Fast", "Rate", "Rad", "Stop" }.SelectMany((w, i) => new[] { (w + "OutTop", 4 + i), (w + "OutBot", 10 + i), (w + "InTop", 16 + i) })];
    static readonly string[] RubberValues = ["Area", "EffHeight", "AddStiff", "NumHysTerms", "CoStrain1", "CoStrength1", "CoStrain2", "CoStrength2", "CoStrain3", "CoStrength3", "Resistance", "CoStrainDam", "StiffIter"];
    static readonly string[] SumitomoValues = ["ProdModel", "ShearArea", "Thickness", "Temp", "ExcitFreq", "RigidFluctCoeff", "DampFluctCoeff"];
    static readonly double[] SumitomoDefaults = [0, 0.32, 0.015, 20, 1, 1, 1];

    /// <summary>The columns that hold a word, and the number each word is written as; the first is what a row without one means.</summary>
    public static readonly Dictionary<string, (int Number, string Word)[]> LinkWords = new()
    {
        ["SymOut"] = [(0, "Yes"), (10000, "No")], ["StiffIter"] = [(0, "Elastic"), (1, "Incremental Secant")], ["ActiveDir"] = [(1, "Compression"), (2, "Both"), (0, "Tension")], ["ProdModel"] = [(0, "User Defined"), (1, "SR4008-GR4"), (2, "SR4015-GR4"), (3, "SR4020-GR4"), (4, "SR4025-GR4")],
    };

    /// <summary>Whether a nonlinear direction has a stiffness column of its own: a multilinear one has points, a pendulum's U2 and U3 one for each surface.</summary>
    static bool LinkHasK(int type, int dof) => type is not (8 or 9 or 15 or 16) && !(type == 11 && dof > 0);

    /// <summary>Whether a direction of a type may be nonlinear: an isolator's rotations have no such choice in the program's form, nor a rubber one's U1.</summary>
    public static bool MayBeNonlinear(int type, int dof) => type switch { 1 => false, 2 or 3 or 4 or 5 or 8 or 9 or 12 or 13 or 14 => true, 6 or 15 => dof is 1 or 2, 7 or 10 or 11 or 16 => dof < 3, _ => false };

    public static string LinkColumn(string word, int dof) => word.Replace("*", dof < 3 ? "Trans" : "Rot", StringComparison.Ordinal);

    /// <summary>StiffLOpt and StiffDOpt: 2 Effective from Zero and 1 Initial (SC1a), 3 Nonlinear and 2 Tangent (SC1k). The last word of each,
    /// Effective, is the one before in the form's list: no save has it. The form's longer words are taken too.</summary>
    public static readonly (int Number, string Word, string Form)[] StiffLWords = [(1, "Effective", "Effective Stiffness"), (2, "Effective from Zero", "Effective Stiffness from Zero, Else Nonlinear"), (3, "Nonlinear", "Nonlinear Stiffness")];
    public static readonly (int Number, string Word, string Form)[] StiffDWords = [(0, "Effective", "Effective Stiffness"), (1, "Initial", "Initial Stiffness"), (2, "Tangent", "Tangent Stiffness")];
    /// <summary>A multilinear plastic direction's hysteresis: 1 to 3 from SC1a, the others from SC3c.</summary>
    public static readonly (int Number, string Word)[] LinkHysteresis = [(0, "Isotropic"), (1, "Kinematic"), (2, "Takeda"), (3, "Pivot"), (4, "Concrete"), (5, "BRB Hardening"), (6, "Degrading")];

    /// <summary>Where a damper's fixed length choice, length, modulus and area start in the list of 30, or -1 for a type without them.</summary>
    static int LinkFluidAt(int type) => type switch { 2 => 12, 13 => 18, _ => -1 };

    // The parts of the record: after the notes, the type, mass, three inertias, weight, two shear distances and lists of six (effective
    // stiffness and damping, nonlinear stiffness, fixed directions); after the damping, the list of 30 and the P-delta list; at its end the
    // length and area for springs, the two stiffness options and the damping factor.
    const int LinkInertiaAt = 17, LinkShearAt = 49, LinkFixedAt = 229, LinkLengthAt = 6, LinkAreaAt = 14, LinkStiffLAt = 46, LinkStiffDAt = 50, LinkFactorAt = 54;

    static int LinkPlace(int i, int j) => j * (j + 1) / 2 + i;

    static void PutDouble(byte[] b, int at, double v) => BinaryPrimitives.WriteDoubleLittleEndian(b.AsSpan(at), v);
    static double GetDouble(byte[] b, int at) => BinaryPrimitives.ReadDoubleLittleEndian(b.AsSpan(at));

    /// <summary>The record of a link property, made on SAP2000's own record of a new linear one.</summary>
    static Value LinkRecord(string name, LinkShape s)
    {
        var link = Clone(LinkTemplate());
        SetText(link.Field("Name")!, name);
        link.Field("Color")!.Number = s.Color;
        var (a, b, d) = (link.Items![3].Bytes, link.Items[6].Bytes, link.Items[^1].Bytes);
        BinaryPrimitives.WriteInt32LittleEndian(a, s.Type);
        PutDouble(a, LinkMassAt, s.Mass);
        for (var i = 0; i < 3; i++) PutDouble(a, LinkInertiaAt + 8 * i, s.Inertia[i]);
        PutDouble(a, LinkWeightAt, s.Weight);
        for (var i = 0; i < 2; i++) PutDouble(a, LinkShearAt + 8 * i, s.Shear[i]);
        for (var i = 0; i < 4; i++) PutDouble(b, LinkPDeltaAt + 8 * i, s.PDelta[i]);
        void Thirty(int place, double v) => PutDouble(b, LinkB30At + 8 * place, v);
        // A plastic (Wen) link starts at a ratio of 0 and an exponent of 2, as the same program family's own does.
        if (s.Type == 5) for (var i = 0; i < 6; i++) { Thirty(6 + i, 0); Thirty(12 + i, 2); }
        // What a direction with no values of its own holds in each type (SC3a to SC3d).
        for (var i = 0; i < 30; i++)
            switch (s.Type)
            {
                case 11: Thirty(i, 0); break;
                case 12: Thirty(i, i is >= 12 and < 18 ? 1 : 0); break;
                case 13: Thirty(i, i is < 6 or >= 12 and < 18 ? 1 : 0); break;
                case 14: Thirty(i, i >= 24 ? 1 : 0); break;
                case 16: Thirty(i, i < 21 ? SumitomoDefaults[i % 7] : 0); break;
            }
        if (s.Type == 10) foreach (var x in s.Dofs.Where(x => x.Dof is 1 or 2)) foreach (var (_, place) in LinkValues(10, x.Dof)) Thirty(place, 0);
        for (var i = 0; i < s.Fluid.Length; i++) Thirty(LinkFluidAt(s.Type) + i, s.Fluid[i]);
        var (stiffness, damping) = (link.Field("Stiffness")!.Items!, link.Field("Damping")!.Items!);
        var points = new List<Value>();
        foreach (var x in s.Dofs.OrderBy(x => x.Dof))
        {
            link.Field("Dofs")!.Items![x.Dof].Number = 1;
            if (x.Fixed) { a[LinkFixedAt + x.Dof] = 1; continue; }
            if (s.Type == 1) { SetDouble(stiffness[LinkPlace(x.Dof, x.Dof)], x.KE); SetDouble(damping[LinkPlace(x.Dof, x.Dof)], x.CE); continue; }
            PutDouble(a, LinkEffectiveKAt + 8 * x.Dof, x.KE);
            PutDouble(a, LinkEffectiveCAt + 8 * x.Dof, x.CE);
            if (!x.Nonlinear) continue;
            link.Field("Fixed")!.Items![x.Dof].Number = 1; // the layout's name for the list of nonlinear directions
            PutDouble(a, LinkNonlinearKAt + 8 * x.Dof, x.K);
            var values = LinkValues(s.Type, x.Dof);
            for (var i = 0; i < values.Count; i++) Thirty(values[i].Place, x.Values[i]);
            // A pendulum's outer bottom surface is its outer top one when they are alike (Values gives it so), its inner bottom one always the inner top.
            if (s.Type == 11 && x.Dof > 0) for (var i = 0; i < 6; i++) Thirty(22 + i, GetDouble(b, LinkB30At + 8 * (16 + i)));
            if (s.Type == 9) link.Field("Nonlinear")!.Items![x.Dof].Number = x.Hysteresis;
            if (x.Pivot is { Length: 5 } pivot) for (var i = 0; i < 5; i++) SetDouble(link.Items[10 + x.Dof].Items![i], pivot[i]);
            if (x.Hysteretic is { } own) { var at = HystereticPlaces(link.Items[10 + x.Dof], x.Hysteresis); for (var i = 0; i < own.Length; i++) if (at[i].Kind == Kind.Double) SetDouble(at[i], own[i]); else at[i].Number = (long)own[i]; }
            foreach (var (force, displ) in x.Points)
                points.Add(new Value
                {
                    Kind = Kind.Record, Class = "NLLINKMULTILINEARPOINTS", Format = 1,
                    Items = [new Value { Kind = Kind.Byte, Number = 1 }, new Value { Kind = Kind.Int32, Name = "Dof", Number = x.Dof + 1 }, Number(force, "Force"), Number(displ, "Displ")],
                });
        }
        foreach (var (place, k, c) in s.Coupled) { SetDouble(stiffness[place], k); SetDouble(damping[place], c); }
        if (points.Count > 0)
        {
            link.Field("NumPoints")!.Number = points.Count;
            var list = link.Field("Points")!;
            (list.Items, list.Rows, list.Columns) = (points, 1, points.Count);
        }
        PutDouble(d, LinkLengthAt, s.DefLength);
        PutDouble(d, LinkAreaAt, s.DefArea);
        BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(LinkStiffLAt), s.StiffL);
        BinaryPrimitives.WriteInt32LittleEndian(d.AsSpan(LinkStiffDAt), s.StiffD);
        PutDouble(d, LinkFactorAt, s.DampingFactor);
        return link;

        static Value Number(double v, string name) { var x = new Value { Kind = Kind.Double, Name = name, Bytes = new byte[8] }; SetDouble(x, v); return x; }
    }

    /// <summary>Where a direction's hysteresis record holds the values of <see cref="LinkHysteresisTables"/>, in the same order: the five of a pivot,
    /// the BRB ones, whether those are symmetric, concrete's, the degrading ones, whether those are symmetric and two weights.</summary>
    static List<Value> HystereticPlaces(Value h, int hysteresis) => hysteresis switch
    {
        4 => [h.Items![7]],
        5 => [h.Items![6], .. h.Items[5].Items!],
        6 => [h.Items![9], .. h.Items[8].Items!, h.Items[10], h.Items[11]],
        _ => [],
    };

    /// <summary>A link property's fields, or null when its record holds anything they do not say (a type no save shows, another hysteresis).</summary>
    public static LinkShape? ReadLink(Value link)
    {
        // SAP2000 up to 26.2 writes format 3, the same but for the last 20 bytes, which 26.3 gives a link nobody chose them for (SapOlderRecords).
        // Up to 2027-01-02 a link property of an older file was left out when the file was opened.
        if (link.Class == "NLLINKPROPARRAY" && 3 == (link.FileFormat ?? link.Format) && link.Items is { Count: > 0 } held && held[^1] is { Kind: Kind.Raw, Bytes.Length: 62 } end)
        {
            var bytes = (byte[])end.Bytes.Clone();
            Convert.FromHexString(SapOlderRecords.LinkEnd).CopyTo(bytes, 42);
            link = Clone(new Value { Kind = link.Kind, Name = link.Name, Class = link.Class, Format = 5, Items = [.. held.Take(held.Count - 1), new Value { Kind = Kind.Raw, Name = end.Name, Bytes = bytes }] });
            SaidOnce(link);
        }
        if (!Is(link, "NLLINKPROPARRAY", 5)) return null;
        var (a, b, d) = (link.Items![3].Bytes, link.Items[6].Bytes, link.Items[^1].Bytes);
        var type = BinaryPrimitives.ReadInt32LittleEndian(a);
        if (LinkTypes.All(t => t.Type != type)) return null;
        double Thirty(int place) => GetDouble(b, LinkB30At + 8 * place);
        double[] Several(byte[] from, int at, int count) => [.. Enumerable.Range(0, count).Select(i => GetDouble(from, at + 8 * i))];
        var points = (link.Field("Points")!.Items ?? []).Where(p => p.Items is not null).ToLookup(p => (int)p.Field("Dof")!.Number - 1, p => (p.Field("Force")!.Double, p.Field("Displ")!.Double));
        var (stiffness, damping) = (link.Field("Stiffness")!.Items!, link.Field("Damping")!.Items!);
        var dofs = new List<LinkDof>();
        for (var i = 0; i < 6; i++)
        {
            if (link.Field("Dofs")!.Items![i].Number == 0) continue;
            if (a[LinkFixedAt + i] != 0) { dofs.Add(new LinkDof(i) { Fixed = true }); continue; }
            var nonlinear = link.Field("Fixed")!.Items![i].Number != 0;
            dofs.Add(new LinkDof(i)
            {
                Nonlinear = nonlinear,
                KE = type == 1 ? stiffness[LinkPlace(i, i)].Double : GetDouble(a, LinkEffectiveKAt + 8 * i),
                CE = type == 1 ? damping[LinkPlace(i, i)].Double : GetDouble(a, LinkEffectiveCAt + 8 * i),
                K = nonlinear ? GetDouble(a, LinkNonlinearKAt + 8 * i) : 0,
                Values = nonlinear ? [.. LinkValues(type, i).Select(v => Thirty(v.Place))] : [],
                Points = [.. points[i]],
                Hysteresis = nonlinear ? (int)link.Field("Nonlinear")!.Items![i].Number : 0,
                Pivot = nonlinear && link.Field("Nonlinear")!.Items![i].Number == 3 ? [.. link.Items[10 + i].Items!.Take(5).Select(v => v.Double)] : null,
                Hysteretic = nonlinear && type == 9 && link.Field("Nonlinear")!.Items![i].Number is >= 4 and <= 6 and var own ? [.. HystereticPlaces(link.Items[10 + i], (int)own).Select(v => v.Kind == Kind.Double ? v.Double : v.Number)] : null,
            });
        }
        var coupled = new List<(int, double, double)>();
        for (var j = 1; j < 6; j++)
            for (var i = 0; i < j; i++)
                if (LinkPlace(i, j) is var p && (stiffness[p].Double != 0 || damping[p].Double != 0)) coupled.Add((p, stiffness[p].Double, damping[p].Double));
        var shape = new LinkShape(type)
        {
            Mass = GetDouble(a, LinkMassAt), Weight = GetDouble(a, LinkWeightAt), Inertia = Several(a, LinkInertiaAt, 3), Shear = Several(a, LinkShearAt, 2), PDelta = Several(b, LinkPDeltaAt, 4),
            DefLength = GetDouble(d, LinkLengthAt), DefArea = GetDouble(d, LinkAreaAt), StiffL = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(LinkStiffLAt)), StiffD = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(LinkStiffDAt)),
            DampingFactor = GetDouble(d, LinkFactorAt), Color = link.Field("Color")!.Number, Fluid = LinkFluidAt(type) is >= 0 and var fluidAt ? Several(b, LinkB30At + 8 * fluidAt, 4) : [], Dofs = dofs, Coupled = coupled,
        };
        if (dofs.Exists(x => x.Nonlinear && (!MayBeNonlinear(type, x.Dof) || type == 9 && LinkHysteresis.All(h => h.Number != x.Hysteresis)
                || LinkValues(type, x.Dof).Where((v, i) => LinkWords.TryGetValue(v.Word, out var words) && words.All(w => w.Number != x.Values[i])).Any()))
            || StiffLWords.All(w => w.Number != shape.StiffL) || StiffDWords.All(w => w.Number != shape.StiffD)) return null;
        // The same bytes again but for the name, the GUID and the notes, or the record holds more than was read.
        var again = LinkRecord(link.Field("Name")!.Text, shape);
        SetText(again.Field("Guid")!, link.Field("Guid")!.Text);
        SetText(again.Field("Notes")!, link.Field("Notes")!.Text);
        var mine = Clone(link);
        ShortPoints(mine); ShortPoints(again);
        // A place of the list of 30 no nonlinear direction uses holds the 0, 1 or 2 its maker left there (P15b: a damper made by table has 0 where
        // the window writes 1): it says nothing of the link.
        if (type == 15 && dofs.Find(x => x.Nonlinear) is { } rubber) for (var i = Math.Max(4, 4 + 2 * (int)rubber.Values[3]); i < 10; i++) PutDouble(again.Items![6].Bytes, LinkB30At + 8 * i, Thirty(i)); // terms not in use
        var used = dofs.Where(x => x.Nonlinear).SelectMany(x => LinkValues(type, x.Dof)).Select(v => v.Place).Concat(LinkFluidAt(type) is >= 0 and var fluid ? Enumerable.Range(fluid, 4) : []).ToHashSet();
        // -1 is what older versions leave in such a place (2027-01-02).
        for (var i = 0; i < 30; i++) if (!used.Contains(i) && (Thirty(i) is 0 or 1 or 2 or -1 || type == 16)) // a Sumitomo direction not in use holds a size in the units the link was made in (SC4b)
            PutDouble(again.Items![6].Bytes, LinkB30At + 8 * i, Thirty(i));
        return Written(mine).AsSpan().SequenceEqual(Written(again)) ? shape : null;
    }

    /// <summary>Whether a link of an older file holds the 1 before its colour that 26.3 never writes (every nonlinear type in 2 files of 20 to 22, 2027-01-02).</summary>
    internal static bool OlderLinkMark(Value link) => link.Class == "NLLINKPROPARRAY" && 3 == (link.FileFormat ?? link.Format) && link.Items is { Count: > 18 } i && i[18] is { Kind: Kind.Raw, Bytes: [1] };

    /// <summary>Older versions write a direction's stiffness and damping in both of the record's places, 26.3 only in the one its type uses: the
    /// other one is cleared when it says the same, and so is <see cref="OlderLinkMark"/>'s byte. On the copy that is read, never in the file.</summary>
    static void SaidOnce(Value link)
    {
        var a = link.Items![3].Bytes;
        var linear = BinaryPrimitives.ReadInt32LittleEndian(a) == 1;
        for (var i = 0; i < 6; i++)
            foreach (var (list, at) in new[] { (link.Field("Stiffness")!.Items!, LinkEffectiveKAt + 8 * i), (link.Field("Damping")!.Items!, LinkEffectiveCAt + 8 * i) })
                if (list[LinkPlace(i, i)] is var own && own.Double == GetDouble(a, at)) { if (linear) PutDouble(a, at, 0); else SetDouble(own, 0); }
        if (link.Items[18] is { Kind: Kind.Raw, Bytes: [1] } mark) mark.Bytes = [0];
    }

    /// <summary>A link with no points has a list of one empty record when a table made it, and no list once the program changes it (P15a to
    /// P15b, 2026-12-15): the second is written.</summary>
    static void ShortPoints(Value link)
    {
        if (link.Field("Points") is { Items: [{ Items: null }] } list) (list.Items, list.Rows, list.Columns) = (null, 0, 0);
    }

    /// <summary>A link property from its general row and its directions' rows, or why it cannot be written.</summary>
    public static (LinkShape? Shape, string? Why, List<string> NotProven) LinkOf(IReadOnlyDictionary<string, string> general, IReadOnlyList<IReadOnlyDictionary<string, string>> rows, long color)
    {
        var unproven = new List<string>();
        string T(IReadOnlyDictionary<string, string> r, string k) => r.TryGetValue(k, out var v) ? v.Trim() : "";
        double N(IReadOnlyDictionary<string, string> r, string k, double or = 0) => double.TryParse(T(r, k), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : or;
        bool Yes(IReadOnlyDictionary<string, string> r, string k) => T(r, k).Equals("Yes", StringComparison.OrdinalIgnoreCase);
        var word = T(general, "LinkType");
        var type = LinkTypes.FirstOrDefault(t => t.Word.Equals(word, StringComparison.OrdinalIgnoreCase)).Type;
        if (type == 0) return (null, $"{word}; Define > Section Properties > Link/Support Properties: no SAP2000 26.3 save shows a {word} link's .SDB records yet", unproven);
        int? Option(string field, (int Number, string Word, string Form)[] words, int or) => T(general, field) is not { Length: > 0 } v ? or
            : words.Where(w => w.Word.Equals(v, StringComparison.OrdinalIgnoreCase) || w.Form.Equals(v, StringComparison.OrdinalIgnoreCase)).Select(w => (int?)w.Number).FirstOrDefault();
        if (Option("StiffLOpt", StiffLWords, 2) is not { } stiffL || Option("StiffDOpt", StiffDWords, 1) is not { } stiffD)
            return (null, $"{word}: {T(general, "StiffLOpt")} and {T(general, "StiffDOpt")} are not stiffness options the program has", unproven);
        // The hysteresis values stand in tables of their own, one row a direction.
        var hysteretic = rows.Where(r => r.ContainsKey("EnrgyDegFac") || r.ContainsKey("IsSymmetric")).ToList();
        rows = [.. rows.Except(hysteretic)];
        // A pendulum's and a high damping rubber's U2 and U3 have one set of values: a direction that gives none has the other's.
        var first = type == 11 ? "HeightOut" : "Area";
        var shared = type is 11 or 15 ? rows.FirstOrDefault(r => Yes(r, "NonLinear") && T(r, first).Length > 0) : null;
        var dofs = new List<LinkDof>();
        var coupled = new List<(int, double, double)>();
        foreach (var group in rows.GroupBy(r => T(r, "DOF").ToUpperInvariant()))
        {
            var r = group.First();
            var dof = Array.IndexOf(LinkDirections, group.Key);
            if (dof < 0)
            {
                // A linear link's term between two directions, U1R2 as the program says it (Y3b, a frequency dependent link's).
                var (i, j) = group.Key.Length == 4 ? (Array.IndexOf(LinkDirections, group.Key[..2]), Array.IndexOf(LinkDirections, group.Key[2..])) : (-1, -1);
                if (type != 1 || i < 0 || j <= i) return (null, $"{word}: a row for direction {group.Key}", unproven);
                var field = FdField(group.Key);
                if ((N(r, field + "KE"), N(r, field + "CE")) is var (k, c) && (k != 0 || c != 0)) { coupled.Add((LinkPlace(i, j), k, c)); } // all 15 as SAP2000 26.3 saved them (T06 of 2026-12-31)
                continue;
            }
            if (Yes(r, "Fixed")) { dofs.Add(new LinkDof(dof) { Fixed = true }); continue; }
            var start = dof < 3 ? "Trans" : "Rot";
            var nonlinear = type != 1 && (Yes(r, "NonLinear") || type == 10 && dof == 0); // SAP2000 itself keeps a T/C friction isolator's U1 nonlinear (SC3a)
            if (nonlinear && !MayBeNonlinear(type, dof)) return (null, $"{word}: a nonlinear {group.Key}, which the program's form does not have", unproven);
            var hysteresis = nonlinear && type == 9 ? T(r, "HysType") is { Length: > 0 } h ? LinkHysteresis.FirstOrDefault(x => x.Word.Equals(h, StringComparison.OrdinalIgnoreCase), (Number: -1, Word: "")).Number : 1 : 0;
            if (nonlinear && type == 9 && hysteresis < 0) return (null, $"{word}: {group.Key}'s {T(r, "HysType")} hysteresis, which the program's list does not have ({string.Join(", ", LinkHysteresis.Select(x => x.Word))})", unproven);
            if (nonlinear && dof > 0 && shared is not null && T(r, first).Length == 0)
                r = r.Where(x => x.Value.Length > 0).Concat(shared).GroupBy(x => x.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(x => x.Key, x => x.First().Value, StringComparer.OrdinalIgnoreCase);
            if (nonlinear && LinkValues(type, dof).Select(v => v.Word).FirstOrDefault(w => LinkWords.TryGetValue(w, out var list) && T(r, w).Length > 0 && list.All(x => !x.Word.Equals(T(r, w), StringComparison.OrdinalIgnoreCase))) is { } odd)
                return (null, $"{word}: {group.Key}'s {odd} {T(r, odd)}, which is not one of {string.Join(", ", LinkWords[odd].Select(x => x.Word))}", unproven);
            var (force, displ) = dof < 3 ? ("Force", "Displ") : ("Moment", "Rotation");
            var points = nonlinear && type is 8 or 9 ? group.Where(x => T(x, force).Length > 0 || T(x, displ).Length > 0).Select(x => (N(x, force), N(x, displ))).ToList() : [];
            if (nonlinear && type is 8 or 9 && points.Count < 2) return (null, $"{word}: {group.Key} is nonlinear and has no force-deformation points", unproven);
            dofs.Add(new LinkDof(dof)
            {
                Nonlinear = nonlinear, KE = N(r, start + "KE"), CE = N(r, start + "CE"), K = nonlinear && LinkHasK(type, dof) ? N(r, start + "K") : 0,
                Values = nonlinear ? [.. LinkValues(type, dof).Select((v, i) => LinkWords.TryGetValue(v.Word, out var words) ? words.FirstOrDefault(w => w.Word.Equals(T(r, v.Word), StringComparison.OrdinalIgnoreCase), words[0]).Number
                    : N(r, LinkColumn(type == 11 && !T(r, "SymOut").Equals("No", StringComparison.OrdinalIgnoreCase) ? v.Word.Replace("OutBot", "OutTop", StringComparison.Ordinal) : v.Word, dof), type == 16 ? v.Word == "DampFluctCoeff" ? N(r, "CoStrain2", 1) : SumitomoDefaults[i]
                        : v.Word switch { "CExp" or "Radius" or "ForceLimit" or "MomLimit" or "NumHysTerms" => 1, "YieldExp" => 2, "CoStrain2" or "CoStrain3" => 0.1, "CoStrength2" or "CoStrength3" => 509.8580961112103, _ => 0 }))] : [],
                Hysteretic = hysteresis >= 4 ? Hysteretic(hysteresis, hysteretic.Find(x => T(x, "DOF").Equals(group.Key, StringComparison.OrdinalIgnoreCase))) : null,
                Hysteresis = hysteresis, Points = points,
                Pivot = hysteresis == 3 ? [N(r, "PivotAlpha1", 10), N(r, "PivotAlpha2", 10), N(r, "PivotBeta1", 0.7), N(r, "PivotBeta2", 0.7), N(r, "PivotEta")] : null,
            });
        }
        // A Sumitomo damper: the four product models are SAP2000's own (NPQ8 S1, 2026-12-31), and it kept a damping fluctuation
        // coefficient of 1.2, listed as CoStrain2 (NPQ12 T6, 2026-12-31).
        foreach (var x in dofs.Where(x => x.Hysteresis == 6))
            if (x.Hysteretic is { } w && (w[1] < w[2] || w[2] < w[3] || w[7] < w[8] || w[8] < w[9])) return (null, $"{word}: {LinkDirections[x.Dof]}'s degrading factors f0, f1 and f2 must not rise, or the program does not take them", unproven);
        // The program takes no row where these are the other way round (SC3d).
        foreach (var x in dofs.Where(x => x.Nonlinear))
        {
            if (type == 13 && x.Values[0] < x.Values[1]) return (null, $"{word}: {LinkDirections[x.Dof]}'s yielded damping is more than its initial one, which the program does not take", unproven);
            if (type == 14 && !(x.K >= x.Values[0] && x.Values[0] >= x.Values[1])) return (null, $"{word}: {LinkDirections[x.Dof]}'s initial stiffness must be the largest and the slipping one for unloading the smallest, or the program does not take it", unproven);
            if (type == 15 && x.Values[3] is not (1 or 2 or 3)) return (null, $"{word}: {x.Values[3]} hysteretic terms, where the program has 1, 2 or 3", unproven);
        }
        if (type is 11 or 15 && dofs.Where(x => x.Nonlinear && x.Dof > 0).Select(x => string.Join(";", x.Values)).Distinct().Count() > 1)
            return (null, $"{word}: U2 and U3 with different values, where the program has one set for both", unproven);
        // A fluid damper's choice is 2 with one and 1 without (P7, P9); its length, modulus and area stand after it either way.
        var damper = rows.FirstOrDefault(r => T(r, "FLDamper").Length > 0);
        double[] fluid = LinkFluidAt(type) < 0 ? [] : [damper is not null && Yes(damper, "FLDamper") ? 2 : 1, damper is null ? 2 : N(damper, "FLDLength", 2), damper is null ? 20394323.84444841 : N(damper, "FLDModulus", 20394323.84444841), damper is null ? 0.00065 : N(damper, "FLDArea", 0.00065)];
        double[] Hysteretic(int number, IReadOnlyDictionary<string, string>? r)
        {
            var columns = LinkHysteresisTables.First(t => t.Hysteresis == number).Columns;
            double[] start = number == 4 ? [0] : number == 5 ? [1, 1, 25, 50, 0, 1, 25, 50, 0] : [1, 1, 1, 1, 5, 10, 0, 1, 1, 1, 5, 10, 0, 0, 0]; // the program's own (SC3c)
            if (r is null) return start;
            var symmetric = columns[0] == "IsSymmetric" && !T(r, "IsSymmetric").Equals("No", StringComparison.OrdinalIgnoreCase);
            return [.. columns.Select((c, i) => c == "IsSymmetric" ? symmetric ? 1 : 0 : N(r, symmetric && c.StartsWith("Comp", StringComparison.Ordinal) ? columns[i - (number == 5 ? 4 : 6)] : c, start[i]))];
        }
        double Shear(string dof) => rows.FirstOrDefault(r => T(r, "DOF").Equals(dof, StringComparison.OrdinalIgnoreCase)) is { } r ? N(r, "DJ") : 0;
        return (new LinkShape(type)
        {
            Mass = N(general, "Mass"), Weight = N(general, "Weight"), Inertia = [N(general, "RotInert1"), N(general, "RotInert2"), N(general, "RotInert3")],
            DefLength = N(general, "DefLength", 1), DefArea = N(general, "DefArea", 1), PDelta = [N(general, "PDM2I"), N(general, "PDM2J"), N(general, "PDM3I"), N(general, "PDM3J")],
            Shear = [Shear("U2"), Shear("U3")], StiffL = stiffL, StiffD = stiffD, DampingFactor = N(general, "StiffDFact", 1), Color = color, Fluid = fluid, Dofs = dofs, Coupled = coupled,
        }, null, unproven);
    }

    /// <summary>A link property's rows as SAP2000 exports them: the general row, then each direction's in its type's own table, each field with
    /// where it stands in the record.</summary>
    public static List<(string Table, List<(string Field, string Value, string At)> Fields)> LinkRows(string name, LinkShape link, string? color)
    {
        var all = new List<(string, List<(string, string, string)>)>();
        List<(string Field, string Value, string At)> r = [];
        void Row(string table) => all.Add((table, r = []));
        void Text(string field, string value, string at) => r.Add((field, value, at));
        void Field(string field, double v, string at) => r.Add((field, v.ToString("R", CultureInfo.InvariantCulture), at));
        var (_, word, own) = LinkTypes.First(t => t.Type == link.Type);
        Row("LINK PROPERTY DEFINITIONS 01 - GENERAL");
        Text("Link", name, "Name");
        Text("LinkType", word, "3 (type number)");
        Field("Mass", link.Mass, $"3 bytes {LinkMassAt}");
        Field("Weight", link.Weight, $"3 bytes {LinkWeightAt}");
        for (var q = 0; q < 3; q++) Field("RotInert" + (q + 1), link.Inertia[q], $"3 bytes {LinkInertiaAt + 8 * q}");
        Field("DefLength", link.DefLength, $"end bytes {LinkLengthAt}");
        Field("DefArea", link.DefArea, $"end bytes {LinkAreaAt}");
        foreach (var (field, q) in new[] { ("PDM2I", 0), ("PDM2J", 1), ("PDM3I", 2), ("PDM3J", 3) }) Field(field, link.PDelta[q], $"6 bytes {LinkPDeltaAt + 8 * q}");
        // SAP2000 names them only for a link with a nonlinear direction (NP5 and every save so far, 2026-12-24).
        if (link.Type != 1 && link.Dofs.Any(d => d.Nonlinear))
        {
            Text("StiffLOpt", StiffLWords.First(w => w.Number == link.StiffL).Word, $"end bytes {LinkStiffLAt}");
            Text("StiffDOpt", StiffDWords.First(w => w.Number == link.StiffD).Word, $"end bytes {LinkStiffDAt}");
        }
        Field("StiffDFact", link.DampingFactor, $"end bytes {LinkFactorAt}");
        if (color is not null) Text("Color", color, "Color");
        foreach (var d in link.Dofs)
        {
            Row(own);
            Text("Link", name, "Name");
            Text("DOF", LinkDirections[d.Dof], "Dofs");
            Text("Fixed", d.Fixed ? "Yes" : "No", $"3 byte {LinkFixedAt + d.Dof}");
            if (d.Fixed) continue; // a fixed direction's row says nothing else (SC1k)
            if (link.Type != 1) Text("NonLinear", d.Nonlinear ? "Yes" : "No", "Fixed (the list of nonlinear directions)");
            var t = d.Dof < 3 ? "Trans" : "Rot";
            Field(t + "KE", d.KE, link.Type == 1 ? "Stiffness" : "3 effective stiffness");
            Field(t + "CE", d.CE, link.Type == 1 ? "Damping" : "3 effective damping");
            if (d.Dof is 1 or 2) Field("DJ", link.Shear[d.Dof - 1], $"3 bytes {LinkShearAt + 8 * (d.Dof - 1)}");
            if (!d.Nonlinear) continue;
            if (LinkHasK(link.Type, d.Dof)) Field(t + "K", d.K, "3 nonlinear stiffness");
            var values = LinkValues(link.Type, d.Dof);
            for (var q = 0; q < values.Count; q++)
            {
                // Alike outer surfaces are given once, and so are only the hysteretic terms in use.
                if (link.Type == 11 && values[q].Word.EndsWith("OutBot", StringComparison.Ordinal) && d.Values[2] == 0 || link.Type == 15 && q is >= 4 and < 10 && (q - 4) / 2 >= d.Values[3]) continue;
                if (LinkWords.TryGetValue(values[q].Word, out var words)) Text(values[q].Word, words.First(w => w.Number == d.Values[q]).Word, $"6 list of 30 [{values[q].Place}]");
                else Field(LinkColumn(values[q].Word, d.Dof), d.Values[q], $"6 list of 30 [{values[q].Place}]");
            }
            if (LinkFluidAt(link.Type) >= 0 && d.Dof == 0)
            {
                // 2 with a fluid damper, 1 without (P7, P9); one made by table holds 0 and is exported as Yes, with no values (P1).
                Text("FLDamper", link.Fluid[0] is 2 or 0 ? "Yes" : "No", $"6 list of 30 [{LinkFluidAt(link.Type)}]");
                if (link.Fluid[0] is 2 or 0 && link.Fluid[1] != 0) { Field("FLDLength", link.Fluid[1], $"6 list of 30 [{LinkFluidAt(link.Type) + 1}]"); Field("FLDModulus", link.Fluid[2], $"6 list of 30 [{LinkFluidAt(link.Type) + 2}]"); Field("FLDArea", link.Fluid[3], $"6 list of 30 [{LinkFluidAt(link.Type) + 3}]"); }
            }
            if (link.Type == 9) Text("HysType", LinkHysteresis.First(h => h.Number == d.Hysteresis).Word, "Nonlinear");
            if (d.Pivot is { } pivot) foreach (var (field, q) in new[] { ("PivotAlpha1", 0), ("PivotAlpha2", 1), ("PivotBeta1", 2), ("PivotBeta2", 3), ("PivotEta", 4) }) Field(field, pivot[q], $"{10 + d.Dof}.{q}");
            // The first point is in the direction's own row, each other one in a row of its own (SC1a).
            for (var q = 0; q < d.Points.Count; q++)
            {
                if (q > 0) { Row(own); Text("Link", name, "Name"); Text("DOF", LinkDirections[d.Dof], "Points"); }
                Field(d.Dof < 3 ? "Force" : "Moment", d.Points[q].Force, "Points");
                Field(d.Dof < 3 ? "Displ" : "Rotation", d.Points[q].Displ, "Points");
            }
        }
        foreach (var d in link.Dofs.Where(d => d.Hysteretic is not null))
        {
            var (_, table, columns) = LinkHysteresisTables.First(t => t.Hysteresis == d.Hysteresis);
            Row(table);
            Text("Link", name, "Name");
            Text("DOF", LinkDirections[d.Dof], "Nonlinear");
            var symmetric = columns[0] == "IsSymmetric" && d.Hysteretic![0] != 0;
            for (var q = 0; q < columns.Length; q++)
                if (columns[q] == "IsSymmetric") Text(columns[q], symmetric ? "Yes" : "No", $"{10 + d.Dof}");
                else if (!symmetric || !columns[q].StartsWith("Comp", StringComparison.Ordinal)) Field(columns[q], d.Hysteretic![q], $"{10 + d.Dof}");
        }
        foreach (var (place, k, c) in link.Coupled)
        {
            // Between two directions, named as a frequency dependent link's terms are (Y3b).
            var second = Enumerable.Range(1, 5).Last(x => LinkPlace(0, x) <= place);
            var dof = LinkDirections[place - LinkPlace(0, second)] + LinkDirections[second];
            Row(own);
            Text("Link", name, "Name");
            Text("DOF", dof, $"Stiffness[{place}]");
            Field(FdField(dof) + "KE", k, $"Stiffness[{place}]");
            Field(FdField(dof) + "CE", c, $"Damping[{place}]");
        }
        return all;
    }

    /// <summary>Adds a link property at the end of the file's list.</summary>
    public void AddLinkProperty(string name, LinkShape shape, IReadOnlyList<string>? notProven = null)
    {
        Unlocked();
        var list = List("LinkProperties", create: true);
        if (list.Exists(l => l.Field("Name")?.Text.Equals(name, StringComparison.OrdinalIgnoreCase) == true)) throw new InvalidDataException($"The model already has a link property {name}.");
        list.Add(LinkRecord(name, shape));
        Recount("LinkProperties");
        foreach (var what in notProven ?? []) NotProven($"link property {name.TrimStart('\u0001')}: {what}");
    }
}
