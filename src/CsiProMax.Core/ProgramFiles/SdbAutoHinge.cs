using System.Buffers.Binary;
using System.Globalization;

namespace CsiProMax.ProgramFiles;

/// <summary>One automatic frame hinge of SAP2000 (Assign > Frame > Hinges, Auto): the row its export has for it, and the bytes its record has. Both
/// sides were learnt from SAP2000 26.3's own saves of every table and nearly every choice, HA1a to HA1d and HA2a to HA2d (2026-12-24), and P20e.
/// SAP2000 26.3 keeps no FEMA 356 hinge: it made each one given the ASCE 41-13 hinge of the same kind (HA2a to HA2c), and so does the Engine.</summary>
public sealed record SdbAutoHinge
{
    /// <summary>The number of the code in a hinge's record: Caltrans, ASCE 41-13 and ASCE 41-17.</summary>
    const int Caltrans = 2, Asce13 = 4, Asce17 = 6;
    /// <summary>The number of the kind of member: its table.</summary>
    const int ConcreteBeam = 1, ConcreteColumn = 2, SteelBeam = 3, SteelColumn = 4, SteelBrace = 5;

    static readonly (string Table, int Code, int Kind)[] Kinds =
    [
        ("FRAME HINGE ASSIGNS 03 - AUTO CALTRANS - FLEXURAL HINGE", Caltrans, 0),
        ("FRAME HINGE ASSIGNS 10 - AUTO ASCE 41-13 - CONCRETE BEAM", Asce13, ConcreteBeam), ("FRAME HINGE ASSIGNS 11 - AUTO ASCE 41-13 - CONCRETE COLUMN", Asce13, ConcreteColumn),
        ("FRAME HINGE ASSIGNS 12 - AUTO ASCE 41-13 - STEEL BEAM", Asce13, SteelBeam), ("FRAME HINGE ASSIGNS 13 - AUTO ASCE 41-13 - STEEL COLUMN", Asce13, SteelColumn),
        ("FRAME HINGE ASSIGNS 14 - AUTO ASCE 41-13 - STEEL BRACE", Asce13, SteelBrace),
        ("FRAME HINGE ASSIGNS 17 - AUTO ASCE 41-17 - CONCRETE BEAM", Asce17, ConcreteBeam), ("FRAME HINGE ASSIGNS 18 - AUTO ASCE 41-17 - CONCRETE COLUMN", Asce17, ConcreteColumn),
        ("FRAME HINGE ASSIGNS 19 - AUTO ASCE 41-17 - STEEL BEAM", Asce17, SteelBeam), ("FRAME HINGE ASSIGNS 20 - AUTO ASCE 41-17 - STEEL COLUMN", Asce17, SteelColumn),
        ("FRAME HINGE ASSIGNS 21 - AUTO ASCE 41-17 - STEEL BRACE", Asce17, SteelBrace),
    ];

    /// <summary>The tables of automatic hinges, by name.</summary>
    public static readonly string[] Tables = [.. Kinds.Select(k => k.Table)];

    /// <summary>The FEMA 356 tables and the ASCE 41-13 ones SAP2000 26.3 puts their rows in.</summary>
    public static readonly (string Fema, string Asce)[] Fema =
    [
        ("FRAME HINGE ASSIGNS 04 - AUTO FEMA 356 - CONCRETE BEAM", Kinds[1].Table), ("FRAME HINGE ASSIGNS 05 - AUTO FEMA 356 - CONCRETE COLUMN", Kinds[2].Table),
        ("FRAME HINGE ASSIGNS 06 - AUTO FEMA 356 - STEEL BEAM", Kinds[3].Table), ("FRAME HINGE ASSIGNS 07 - AUTO FEMA 356 - STEEL COLUMN", Kinds[4].Table),
        ("FRAME HINGE ASSIGNS 08 - AUTO FEMA 356 - STEEL BRACE", Kinds[5].Table),
    ];

    static readonly string[] Directions = ["", "M2", "M3", "M2-M3", "P-M2", "P-M3", "P-M2-M3", "", "Parametric P-M2-M3"], Failures = ["", "i", "ii", "iii", "iv"],
        Demands = ["Program Calculated", "User", "User Ratio"], Bilinear = ["No", "Caltrans", "JTG/T"];

    public int Code { get; init; }
    public int Kind { get; init; }
    public int Direction { get; init; } = 2;
    /// <summary>The loads are typed, not a load case's.</summary>
    public bool Typed { get; init; }
    public string Case { get; init; } = "";
    /// <summary>The case of the gravity load with lateral load, of an ASCE 41-17 concrete column.</summary>
    public string LateralCase { get; init; } = "";
    public double P { get; init; } = -100;
    public double LateralP { get; init; } = -100;
    public double V2 { get; init; } = 100;
    public double V3 { get; init; } = 100;
    public bool RatioTyped { get; init; }
    public double Ratio { get; init; }
    public bool Conforming { get; init; } = true;
    public bool Extrapolated { get; init; }
    public bool DropLoad { get; init; }
    public int Failure { get; init; } = 2;
    public bool Controlled { get; init; }
    public int Demand { get; init; }
    public double Demand2 { get; init; } = 100;
    public double Demand3 { get; init; } = 100;
    public double Ratio2 { get; init; } = 0.2;
    public double Ratio3 { get; init; } = 0.2;
    public bool SpacingTyped { get; init; }
    public double Spacing { get; init; } = 0.5;
    public double Length { get; init; } = 1;
    public int Idealized { get; init; } = 1;
    public int Curves { get; init; } = 16;
    public int Points { get; init; } = 11;
    /// <summary>Where it is on its frame, and whether its fibres' response is saved.</summary>
    public SdbEdits.HingeAt At { get; init; } = new(1, 0);

    public string Table => Kinds.First(k => k.Code == Code && k.Kind == Kind).Table;
    bool Concrete => Kind is ConcreteBeam or ConcreteColumn;
    bool Axial => Direction > 3;
    /// <summary>True on a concrete section, false on a steel one, null on either.</summary>
    public bool? OnConcrete => Code == Caltrans ? null : Concrete;

    static string N(double v) => v.ToString("R", CultureInfo.InvariantCulture);
    static string YesNo(bool v) => v ? "Yes" : "No";

    /// <summary>The row SAP2000 exports for the hinge, without its frame. A frame whose hinges the program places has no place in it.</summary>
    public List<(string Field, string Value)> Row(bool placed)
    {
        var r = new List<(string, string)>();
        if (Kind != SteelBrace) r.Add(("DOF", Directions[Direction]));
        void Loads(string from, string load, params (string Field, double Value)[] typed)
        {
            r.Add((from, Typed ? "User" : "Case"));
            if (Typed) r.AddRange(typed.Select(t => (t.Field, N(t.Value)))); else r.Add((load, Case));
        }
        switch (Code, Kind)
        {
            case (Caltrans, _):
                if (Direction > 3) r.Add(("NumCurves", Curves.ToString(CultureInfo.InvariantCulture)));
                if (Direction > 2) r.Add(("NumPoints", (Direction == 3 ? Curves : Points).ToString(CultureInfo.InvariantCulture)));
                if (!Axial) Loads("PFrom", "PCase", ("PUser", P));
                r.Add(("HingeLength", N(Length)));
                r.Add(("Idealized", Bilinear[Idealized]));
                break;
            case (_, ConcreteBeam):
                Loads("VFrom", "VCase", ("VUser", Direction == 1 ? V3 : V2));
                r.Add(("Conforming", YesNo(Conforming)));
                r.Add(("RatioFrom", RatioTyped ? "User" : "Design"));
                if (RatioTyped) r.Add(("RatioUser", N(Ratio)));
                break;
            case (Asce13, ConcreteColumn):
                Loads("PandVFrom", "PandVCase", Axial ? [("V2User", V2), ("V3User", V3)] : [("PUser", P), ("V2User", V2), ("V3User", V3)]);
                r.Add(("FailureCond", Failures[Failure]));
                r.Add(("RatioFrom", RatioTyped ? "User" : "Design"));
                if (RatioTyped) r.Add(("RatioUser", N(Ratio)));
                break;
            case (Asce17, ConcreteColumn):
                Loads("PFrom", "PCaseGrav", ("PUserGrav", P), ("PUserGravLt", LateralP));
                if (!Typed) r.Add(("PCaseGravLt", LateralCase));
                r.Add(("ColBehavior", Controlled ? "Controlled" : "Not Controlled"));
                if (!Controlled)
                {
                    r.Add(("ShrDmdOpt", Demands[Demand]));
                    if (Demand == 1) r.AddRange([("VyE2", N(Demand2)), ("VyE3", N(Demand3))]);
                    if (Demand == 2) r.AddRange([("VyE2Ratio", N(Ratio2)), ("VyE3Ratio", N(Ratio3))]);
                }
                r.Add(("ShrRRatOpt", RatioTyped ? "User" : "Design"));
                if (RatioTyped) r.Add(("UserShrRRat", N(Ratio)));
                if (!Controlled && Demand == 0)
                {
                    r.Add(("ShrRSpcOpt", SpacingTyped ? "User" : "Design"));
                    if (SpacingTyped) r.Add(("UserShrRSpc", N(Spacing)));
                }
                break;
            case (_, SteelColumn):
                if (!Axial) Loads("PFrom", "PCase", ("PUser", P));
                r.Add(("DropLoad", YesNo(DropLoad)));
                break;
        }
        r.Add(("BeyondE", Extrapolated ? "Extrapolated" : "To Zero"));
        r.Add(("SaveFibResp", YesNo(At.Fibres)));
        if (placed)
        {
            r.Add(("DistType", SdbEdits.HingeEnds[At.Kind]));
            r.Add((At.Kind == 1 ? "RelDist" : "DistFromEnd", N(At.Distance)));
            r.Add(("LenOWType", SdbEdits.HingeLengths[At.Over]));
            if (At.Over > 1) r.Add((At.Over == 2 ? "LenOWAbs" : "LenOWRel", N(At.Length)));
        }
        return r;
    }

    /// <summary>The hinge a row asks for, in SAP2000's words or the form's; a choice left out is SAP2000's own first one. <paramref name="why"/> says what
    /// can't be read.</summary>
    public static SdbAutoHinge? Read(string table, Dictionary<string, string> row, string firstCase, out string why)
    {
        var (_, code, kind) = Kinds.First(k => k.Table.Equals(table, StringComparison.OrdinalIgnoreCase));
        string S(string k) => row.GetValueOrDefault(k, "").Trim();
        string? bad = null;
        double D(string k, double normal)
        {
            if (S(k).Length == 0) return normal;
            if (double.TryParse(S(k), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v)) return v;
            bad ??= $"{k} {S(k)}, which is no number";
            return normal;
        }
        int Word(string k, string[] words, int normal)
        {
            if (S(k).Length == 0) return normal;
            if (Array.FindIndex(words, w => w.Length > 0 && w.Equals(S(k), StringComparison.OrdinalIgnoreCase)) is >= 0 and var at) return at;
            bad ??= $"{k} {S(k)}, which is none of {string.Join(", ", words.Where(w => w.Length > 0))}";
            return normal;
        }
        bool Yes(string k, bool normal) => S(k).Length == 0 ? normal : S(k).Equals("Yes", StringComparison.OrdinalIgnoreCase);
        bool IsTyped(string k) => S(k).Equals("User", StringComparison.OrdinalIgnoreCase);
        string Load(string k) => S(k).Length > 0 ? S(k) : firstCase;
        var column = kind == ConcreteColumn || code == Caltrans || kind == SteelColumn;
        var direction = kind == SteelBrace ? 2 : Word("DOF", column ? code == Caltrans ? Directions[..7] : Directions : Directions[..3], column && code != Caltrans ? 6 : 2);
        var h = new SdbAutoHinge { Code = code, Kind = kind, Direction = direction, Extrapolated = S("BeyondE").Contains("Extrap", StringComparison.OrdinalIgnoreCase) };
        var at = Math.Max(1, S("DistType").StartsWith("Rel", StringComparison.OrdinalIgnoreCase) ? 1 : Word("DistType", SdbEdits.HingeEnds, 1));
        var over = Math.Max(1, Word("LenOWType", SdbEdits.HingeLengths, 1));
        h = h with { At = new(at, at == 1 ? D("RelDist", 0) : D(S("DistFromEnd").Length > 0 ? "DistFromEnd" : "AbsDist", 0), over, over == 1 ? 0 : D(over == 2 ? "LenOWAbs" : "LenOWRel", 0), Yes("SaveFibResp", true)) };
        switch (code, kind)
        {
            case (Caltrans, _):
                h = h with { Typed = IsTyped("PFrom") && !h.Axial, Case = Load("PCase"), P = D("PUser", -100), Length = D("HingeLength", 1), Idealized = Word("Idealized", Bilinear, 1) };
                // Moment about one axis has its four curves; about both, the points around are a multiple of 4; with axial force, curves and points.
                h = h with { Curves = direction < 3 ? 4 : direction == 3 ? (int)D("NumPoints", 16) : (int)D("NumCurves", 16), Points = direction < 3 ? 4 : direction == 3 ? 1 : (int)D("NumPoints", 11) };
                if (direction == 3 && (h.Curves < 4 || h.Curves % 4 != 0)) bad ??= $"NumPoints {h.Curves}, which must be a multiple of 4";
                if (!(h.Length > 0)) bad ??= $"HingeLength {S("HingeLength")}";
                break;
            case (_, ConcreteBeam):
                h = h with { Typed = IsTyped("VFrom"), Case = Load("VCase"), Conforming = Yes("Conforming", true), RatioTyped = IsTyped("RatioFrom"), Ratio = D("RatioUser", 0.1) };
                h = direction == 1 ? h with { V3 = D("VUser", 100) } : h with { V2 = D("VUser", 100) };
                break;
            case (Asce13, ConcreteColumn):
                h = h with { Typed = IsTyped("PandVFrom"), Case = Load("PandVCase"), P = D("PUser", -100), V2 = D("V2User", 100), V3 = D("V3User", 100), Failure = Word("FailureCond", Failures, 2), RatioTyped = IsTyped("RatioFrom"), Ratio = D("RatioUser", 0.01) };
                break;
            case (Asce17, ConcreteColumn):
                h = h with
                {
                    Typed = IsTyped("PFrom"), Case = Load("PCaseGrav"), LateralCase = Load("PCaseGravLt"), P = D("PUserGrav", -100), LateralP = D("PUserGravLt", -100), Controlled = S("ColBehavior").Equals("Controlled", StringComparison.OrdinalIgnoreCase),
                    Demand = Word("ShrDmdOpt", Demands, 0), Demand2 = D("VyE2", 100), Demand3 = D("VyE3", 100), Ratio2 = D("VyE2Ratio", 0.2), Ratio3 = D("VyE3Ratio", 0.2), RatioTyped = IsTyped("ShrRRatOpt"), Ratio = D("UserShrRRat", 0.01),
                    SpacingTyped = IsTyped("ShrRSpcOpt"), Spacing = D("UserShrRSpc", 0.5),
                };
                break;
            case (_, SteelColumn):
                h = h with { Typed = IsTyped("PFrom") && !h.Axial, Case = Load("PCase"), P = D("PUser", -100), DropLoad = Yes("DropLoad", false) };
                break;
        }
        if (at == 1 && h.At.Distance is < 0 or > 1) bad ??= $"a relative distance of {N(h.At.Distance)}";
        if (over > 1 && !(h.At.Length > 0)) bad ??= $"a hinge length of {N(h.At.Length)}";
        why = bad ?? "";
        return bad is null ? h : null;
    }

    static double Get(byte[] b, int at) => BinaryPrimitives.ReadDoubleLittleEndian(b.AsSpan(at));
    static int Int(byte[] b, int at) => BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(at));

    /// <summary>The hinge of a record, or null for a hinge given by a property and for a value no save explains.</summary>
    public static SdbAutoHinge? Read(Value hinge, IReadOnlyList<string> cases)
    {
        if (hinge.Items?[0].Bytes is not { Length: 56 } place || Int(place, 0) != 0) return null;
        var code = Int(place, 8);
        var at = SdbEdits.PlaceOf(hinge);
        if (at.Kind is < 1 or > 3 || at.Over is < 1 or > 3) return null;
        string CaseAt(int k) => k >= 1 && k <= cases.Count ? cases[k - 1] : "";
        if (code == Caltrans)
        {
            if (hinge.Field("Caltrans")?.Items?[0].Bytes is not { Length: 88 } c || Int(c, 0) is < 1 or > 6 || Int(c, 12) is < 0 or > 2) return null;
            return new() { Code = code, Direction = Int(c, 0), Length = Get(c, 4), Idealized = Int(c, 12), Typed = Int(c, 0) <= 3 && Int(c, 16) == 1, Case = CaseAt(Int(c, 20)), P = Get(c, 44), Curves = Int(c, 52), Points = Int(c, 56), Extrapolated = c[60] != 0, At = at };
        }
        if ((code switch { Asce17 => hinge.Field("ASCE4117"), Asce13 => hinge.Field("ASCE4113"), _ => null })?.Items?[0].Bytes is not { } b || b.Length != (code == Asce17 ? 242 : 162)) return null;
        var kind = Int(b, 0);
        if (kind is < 1 or > 5 || Int(b, 4) is var direction && (direction < 1 || direction >= Directions.Length || Directions[direction].Length == 0)) return null;
        var h = new SdbAutoHinge
        {
            Code = code, Kind = kind, Direction = direction, Typed = Int(b, 8) == 1 && !(kind == SteelColumn && direction > 3), Case = CaseAt(Int(b, 12)), P = Get(b, 68), V2 = Get(b, 76), V3 = Get(b, 84), Conforming = b[104] == 0, Extrapolated = b[105] != 0, DropLoad = Int(b, 109) != 0, At = at,
        };
        if (kind == ConcreteBeam) return h with { RatioTyped = Int(b, 92) == 1, Ratio = Get(b, 96) };
        if (kind != ConcreteColumn) return h;
        h = h with { RatioTyped = Int(b, 117) == 1, Ratio = Get(b, 121) };
        if (code == Asce13) return Int(b, 113) is >= 1 and <= 4 and var f ? h with { Failure = f } : null;
        if (Int(b, 161) is not (>= 0 and <= 2 and var demand)) return null;
        return h with { Controlled = Int(b, 113) == 2, LateralCase = CaseAt(Int(b, 129)), LateralP = Get(b, 153), Demand = demand, Demand2 = Get(b, 165), Demand3 = Get(b, 173), Ratio2 = Get(b, 181), Ratio3 = Get(b, 189), SpacingTyped = Int(b, 197) == 1, Spacing = Get(b, 201) };
    }

    static byte[] Filled(int length, params (int At, object Value)[] values)
    {
        var b = new byte[length];
        foreach (var (at, value) in values) Put(b, at, value);
        return b;
    }

    static void Put(byte[] b, int at, object value)
    {
        if (value is double d) BinaryPrimitives.WriteDoubleLittleEndian(b.AsSpan(at), d); else if (value is byte one) b[at] = one; else BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(at), (int)value);
    }

    // What every frame's own default hinge has in SAP2000 26.3's saves.
    static byte[] Default17() => Filled(242, (0, 3), (4, 2), (68, -100.0), (76, 100.0), (84, 100.0), (96, 0.1), (113, 1), (121, 0.01), (153, -100.0), (165, 100.0), (173, 100.0), (181, 0.2), (189, 0.2), (201, 0.5), (209, 1), (213, 1), (217, 1), (222, 0.1), (234, 4.0));
    static byte[] Default13() => Filled(162, (0, 3), (4, 2), (68, -100.0), (76, 100.0), (84, 100.0), (96, 0.1), (113, 2), (121, 0.01), (129, 1), (133, 1), (137, 1), (142, 0.1), (154, 4.0));
    static byte[] DefaultFema() => Filled(125, (0, 3), (8, 2), (72, -100.0), (80, 100.0), (88, 100.0), (100, 0.1), (109, 16), (113, 11));
    static byte[] DefaultCaltrans() => Filled(88, (4, 1.0), (12, 1), (52, 16), (56, 11), (60, (byte)1), (87, (byte)1));

    /// <summary>The five blocks of the hinge's record; the generated hinge's place is <paramref name="generated"/>, 0 before SAP2000 made one.</summary>
    public (byte[] Place, byte[] Asce17, byte[] Asce13, byte[] Fema, byte[] Caltrans) Bytes(Func<string, int> caseAt, int generated)
    {
        var place = Filled(56, (4, generated), (8, Code), (At.Kind == 1 ? 16 : 24, At.Distance), (32, At.Kind), (36, At.Over), (40, 0.1), (48, 0.3));
        if (At.Over > 1) Put(place, At.Over == 2 ? 48 : 40, At.Length);
        var (a17, a13, fema, caltrans) = (Default17(), Default13(), DefaultFema(), DefaultCaltrans());
        caltrans[87] = (byte)(At.Fibres ? 1 : 0);
        if (Code == SdbAutoHinge.Caltrans)
        {
            foreach (var (at, value) in new (int, object)[] { (0, Direction), (4, Length), (12, Idealized), (16, Typed || Axial ? 1 : 0), (20, Typed || Axial ? 0 : caseAt(Case)), (52, Curves), (56, Points), (60, (byte)(Extrapolated ? 1 : 0)) }) Put(caltrans, at, value);
            if (Typed) Put(caltrans, 44, P);
            return (place, a17, a13, fema, caltrans);
        }
        // The first 113 bytes are the same in both editions' records, whichever the hinge is of (HA2).
        foreach (var b in new[] { a17, a13 })
        {
            Put(b, 0, Kind);
            Put(b, 4, Direction);
            var loads = Kind is ConcreteBeam or ConcreteColumn || Kind == SteelColumn && !Axial;
            Put(b, 8, loads && Typed ? 1 : 0);
            Put(b, 12, loads && !Typed ? caseAt(Case) : 0);
            if (loads && Typed) { Put(b, 68, P); if (Concrete) { Put(b, 76, V2); Put(b, 84, V3); } }
            if (Kind == ConcreteBeam) { Put(b, 92, RatioTyped ? 1 : 0); if (RatioTyped) Put(b, 96, Ratio); b[104] = (byte)(Conforming ? 0 : 1); }
            b[105] = (byte)(Extrapolated ? 1 : 0);
            Put(b, 109, DropLoad ? -1 : 0);
        }
        if (Kind == ConcreteColumn)
            foreach (var b in new[] { a17, a13 }) { Put(b, 117, RatioTyped ? 1 : 0); if (RatioTyped) Put(b, 121, Ratio); }
        if (Kind == ConcreteColumn && Code == Asce13) Put(a13, 113, Failure);
        if (Kind == ConcreteColumn && Code == Asce17)
        {
            Put(a17, 113, Controlled ? 2 : 1);
            if (Typed) Put(a17, 153, LateralP); else Put(a17, 129, caseAt(LateralCase));
            Put(a17, 161, Controlled ? 0 : Demand);
            if (Demand == 1 && !Controlled) { Put(a17, 165, Demand2); Put(a17, 173, Demand3); }
            if (Demand == 2 && !Controlled) { Put(a17, 181, Ratio2); Put(a17, 189, Ratio3); }
            if (SpacingTyped && !Controlled && Demand == 0) { Put(a17, 197, 1); Put(a17, 201, Spacing); }
        }
        return (place, a17, a13, fema, caltrans);
    }

    /// <summary>The choices whose place in the record is worked out from the ones beside it, because no save has them apart from their defaults; null when
    /// every value of this hinge is where a SAP2000 save has it.</summary>
    public string? Guessed() =>
        Code == Asce17 && Kind == ConcreteColumn && !Controlled && Demand == 1 ? "its shear demand typed (VyE2, VyE3)"
        : Code == Asce17 && Kind == ConcreteColumn && SpacingTyped && !Controlled && Demand == 0 ? "its shear reinforcement spacing typed"
        : Code == Caltrans && Direction is 4 or 5 ? $"the number of curves of a {Directions[Direction]} Caltrans hinge" : null;
}

/// <summary>How a frame's hinges are spread along it (Hinge Distribution Type), as SAP2000 26.3 saved each kind in HA2d (2026-12-24).</summary>
public sealed record SdbHingeSpread(int Type, bool Relative = false, double Length = 0.3, int Rule = 1, bool ByNumber = false, double Spacing = 1.2, int Number = 5, bool AtEnds = false)
{
    public const string Table = "FRAME HINGE ASSIGNS 00 - HINGE DISTRIBUTION TYPE";
    static readonly string[] Types = ["", "Nonlinear Beam Column", "Distributed Plasticity", "Equal Spacing", "Continuous Spring Support", "User Defined"],
        Rules = ["", "5 point Gauss-Lobatto", "5 point Gauss-Legendre", "7 point Gauss-Lobatto", "7 point Gauss-Legendre"];

    public bool Placed => Type == 5;
    public bool IsDefault => this == new SdbHingeSpread(1);

    static string N(double v) => v.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>The row SAP2000 exports, without its frame.</summary>
    public List<(string Field, string Value)> Row() =>
    [
        ("HgeDistrTyp", Types[Type]),
        .. Type switch
        {
            1 => new[] { ("IsHgeLenRel", Relative ? "Yes" : "No"), (Relative ? "HgeLenRel" : "HgeLenAbs", N(Length)) },
            2 => [("IntgrType", Rules[Rule])],
            3 => [("SpacingType", ByNumber ? "Number of Hinges" : "Maximum Spacing"), ByNumber ? ("NumHgeSpace", Number.ToString(CultureInfo.InvariantCulture)) : ("MaxSpacing", N(Spacing)), ("HingeAtEnds", AtEnds ? "Yes" : "No")],
            _ => [],
        },
    ];

    /// <summary>The spread a row gives, in the words of SAP2000's export or of its form's fields; null with the reason for one it can't be.</summary>
    public static SdbHingeSpread? Read(Dictionary<string, string> row, out string why)
    {
        string S(params string[] keys) => keys.Select(k => row.GetValueOrDefault(k, "").Trim()).FirstOrDefault(v => v.Length > 0) ?? "";
        double D(double normal, params string[] keys) => double.TryParse(S(keys), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : normal;
        bool Yes(params string[] keys) => S(keys).Equals("Yes", StringComparison.OrdinalIgnoreCase);
        var type = Array.FindIndex(Types, t => t.Length > 0 && t.Equals(S("HgeDistrTyp"), StringComparison.OrdinalIgnoreCase));
        why = "";
        SdbHingeSpread? spread = type switch
        {
            1 => Yes("IsHgeLenRel") ? new(1, true, D(0, "HgeLenRel")) : new(1, false, D(0.3, "HgeLenAbs")),
            2 when Array.FindIndex(Rules, r => r.Length > 0 && r.Equals(S("IntgrType"), StringComparison.OrdinalIgnoreCase)) is > 0 and var rule => new(2, Rule: rule),
            3 => S("SpacingType", "SpaceType").StartsWith("Number", StringComparison.OrdinalIgnoreCase) ? new(3, ByNumber: true, Number: (int)D(5, "NumHgeSpace", "NumHinges"), AtEnds: Yes("HingeAtEnds", "HngAtEnds")) : new(3, Spacing: D(1.2, "MaxSpacing", "MaxSpace"), AtEnds: Yes("HingeAtEnds", "HngAtEnds")),
            4 or 5 => new(type),
            _ => null,
        };
        if (spread is null) why = $"{S("HgeDistrTyp")} {S("IntgrType")}".Trim() + " is none of SAP2000's distributions";
        else if (!(spread.Length > 0) || spread.Relative && spread.Length > 1 || !(spread.Spacing > 0) || spread.Number < 1) (spread, why) = (null, "its length, spacing or number of hinges is not more than 0");
        return spread;
    }

    /// <summary>The spread a frame's hinge record has, or null for one no save explains.</summary>
    public static SdbHingeSpread? Read(Value assign)
    {
        if (assign.Field("DistType")?.Number is not (>= 0 and <= 5 and var type) || assign.Items?[^1].Bytes is not { Length: 38 } b) return null;
        double At(int k) => BinaryPrimitives.ReadDoubleLittleEndian(b.AsSpan(k));
        int Int(int k) => BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(k));
        return type switch
        {
            0 => null,
            // A frame the Engine or a new model has is all zeros here until SAP2000 fills in its defaults.
            1 => (b[16] != 0 ? At(8) : At(0)) is > 0 and var length ? new(1, b[16] != 0, length) : new(1),
            2 => Int(17) is >= 1 and <= 4 and var rule ? new(2, Rule: rule) : null,
            3 => Int(21) switch { 1 => new(3, Spacing: At(25), AtEnds: b[37] != 0), 2 => new(3, ByNumber: true, Number: Int(33), AtEnds: b[37] != 0), _ => null },
            _ => new((int)type),
        };
    }

    /// <summary>The 38 bytes at the end of a frame's hinge record: every kind's own numbers, the others at SAP2000's defaults.</summary>
    public byte[] Bytes()
    {
        var b = new byte[38];
        BinaryPrimitives.WriteDoubleLittleEndian(b, Type == 1 && !Relative ? Length : 0.3);
        BinaryPrimitives.WriteDoubleLittleEndian(b.AsSpan(8), Type == 1 && Relative ? Length : 0.1);
        b[16] = (byte)(Type == 1 && Relative ? 1 : 0);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(17), Type == 2 ? Rule : 1);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(21), Type == 3 && ByNumber ? 2 : 1);
        BinaryPrimitives.WriteDoubleLittleEndian(b.AsSpan(25), Type == 3 && !ByNumber ? Spacing : 1.2);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(33), Type == 3 && ByNumber ? Number : 5);
        b[37] = (byte)(Type == 3 && AtEnds ? 1 : 0);
        return b;
    }

    // The places and half weights of the integration points, as SAP2000's own hinges have them (HA2d); the rest mirror them.
    static readonly (double At, double Weight)[][] Points =
    [
        [],
        [(0, 0.05), (0.17267316464, 0.27222222222), (0.5, 0.35555555556)],
        [(0.04691007703, 0.11846344253), (0.23076534494, 0.23931433525), (0.5, 0.28444444444)],
        [(0, 0.0238095239), (0.08488805186, 0.13841302368), (0.26557560326, 0.2158726906), (0.5, 0.24380952382)],
        [(0.02544604382, 0.06474248309), (0.1292344072, 0.13985269574), (0.29707742431, 0.19091502525), (0.5, 0.20897959184)],
    ];

    /// <summary>Where the program puts the hinges of a frame this long, and the length of each; null for hinges placed one by one.</summary>
    public List<SdbEdits.HingeAt>? Places(double frameLength, bool fibres)
    {
        switch (Type)
        {
            case 1 when Relative: return [new(1, Length / 2, 3, Length, fibres), new(1, 1 - Length / 2, 3, Length, fibres)];
            case 1: return [new(2, Length / 2, 2, Length, fibres), new(3, Length / 2, 2, Length, fibres)];
            case 2:
                var half = Points[Rule];
                return [.. half.Select(p => new SdbEdits.HingeAt(1, p.At, 3, p.Weight, fibres)), .. Enumerable.Reverse(half[..^1]).Select(p => new SdbEdits.HingeAt(1, 1 - p.At, 3, p.Weight, fibres))];
            case 3:
                var n = ByNumber ? Number : Math.Max(1, (int)Math.Ceiling(frameLength / Spacing - 1e-9));
                if (!AtEnds || n == 1 && ByNumber) return [.. Enumerable.Range(0, n).Select(i => new SdbEdits.HingeAt(1, (i + 0.5) / n, 3, 1.0 / n, fibres))];
                var spaces = ByNumber ? n - 1 : n;
                return [.. Enumerable.Range(0, spaces + 1).Select(i => new SdbEdits.HingeAt(1, (double)i / spaces, 3, (i == 0 || i == spaces ? 0.5 : 1.0) / spaces, fibres))];
            case 4: return [new(1, 0.5, 3, 1, fibres)];
            default: return null;
        }
    }
}
