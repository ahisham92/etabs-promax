using System.Buffers.Binary;
using System.Globalization;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>SAP2000 26.3's auto wind loads as the rows of its own tables ("AUTO WIND - ..."), both ways, as SdbSeismic has the
/// seismic ones. Every auto wind record keeps the values of every code at once, so a code at its defaults is ASCE 7-16's
/// record with that code's number and word and a few bytes of its own (P12, 2026-12-14, one pattern for each code). The
/// places come from the saves that moved every value of every code to a number of its own: W14a (2026-12-22) against P12, W14b
/// (the elevation range, the exposures and the ASCE cases), P14 and P14b (terrains, limit states, ASCE 7-22 and NBCC 2020) and W14c
/// (a user wind with forces on a diaphragm), and X12a to X12c (2026-12-22: the terrains, exposures and cases left, two diaphragms). A choice no save has shown is refused by name.</summary>
static class SdbWind
{
    /// <summary>One code: its table's name after "AUTO WIND - ", the record's number and word (the pattern's AutoLoad too),
    /// SAP2000's own row of the code at its defaults, and where each value sits.</summary>
    internal sealed record Code(string Table, int Number, string Word, string Row, params Place[] Places)
    {
        public Dictionary<string, string> Defaults { get; } = CsiTables.CsiTableText.Parse("TABLE:  \"X\"\n   LoadPat=X   " + Row + "\n")["X"][0]
            .Where(p => p.Key != "LoadPat").ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);
        /// <summary>AASHTO, CSA S6 and IRC 6: a wind on a bridge, with its skew angles and no diaphragm exposure.</summary>
        public bool Bridge => Table is "AASHTO 2020" or "AASHTO 2018" or "CSA S6-14" or "IRC 6-2017";
        public bool User => Table == "USER";
    }

    /// <summary>Where a field sits: the block (G general, E exposure past its ten diaphragm lists, B bridge values past the angles),
    /// the byte, and its words by number (none for a decimal number).</summary>
    internal sealed record Place(string Field, char Block, int At, params (int Number, string Word)[] Words)
    {
        /// <summary>Words no save has shown, numbered by their place in the form's list (Ahmed 2026-12-23: build what has no save from the
        /// nearest ones). They are written, and the save says that they are not proven.</summary>
        public string[] Guessed { get; init; } = [];
    }

    const string Start = "ExposeFrom=Diaphragms   Angle=0   WindwardCp=0.8   LeewardCp=0.5   ", End = "   ExpWidth=\"From diaphs\"";
    const string StartCq = "ExposeFrom=Diaphragms   Angle=0   WindwardCq=0.8   LeewardCq=0.5   ";
    // What the wind is on: 1 the diaphragms (every other save), 3 the frames of an open structure (Y6c, 2026-12-23), 2 the areas and 4 both, by CSI's own
    // API help. No export shows the words for the last three, so they are the Engine's own.
    static readonly Place From = new("ExposeFrom", 'G', 43, (1, "Diaphragms"), (2, "Area Objects"), (3, "Frame Objects"), (4, "Area and Frame Objects")) { Guessed = ["Area Objects", "Area and Frame Objects"] };
    static readonly Place[] Common = [From, new("Angle", 'G', 10), new("WindwardCp", 'G', 47), new("LeewardCp", 'G', 55)];
    static readonly Place[] CommonCq = [From, new("Angle", 'G', 10), new("WindwardCq", 'G', 47), new("LeewardCq", 'G', 55)];

    // The ASCE codes share their places. The exposure is numbered from A in the codes that had one (7-88, 7-95 and 7-02), from B after.
    static readonly Place Speed = new("WindSpeed", 'E', 141), Imp = new("I", 'E', 153), Kzt = new("Kzt", 'E', 169), Kd = new("Kd", 'E', 177), Gust = new("GustFactor", 'E', 185);
    static readonly Place ExposureA = new("Exposure", 'E', 149, (1, "A"), (2, "B"), (3, "C"), (4, "D")), Exposure = new("Exposure", 'E', 149, (1, "B"), (2, "C"), (3, "D"));
    static readonly Place Case = new("ASCECase", 'E', 201, (1, "1"), (2, "2"), (3, "3"), (4, "4"), (5, "5")), E1 = new("E1", 'E', 205), E2 = new("E2", 'E', 213);
    // ASCE 7-22's cases in the order of its form's list: Create All Cases (P14), 2x(+e1) (P14b), 2y(+e1) (Y6b) and 1x (Y6c, 2026-12-23) are at 13, 3, 5
    // and 1; the others are numbered by that order.
    static readonly string[] Cases22 = ["1x", "1y", "2x(+e1)", "2x(-e1)", "2y(+e1)", "2y(-e1)", "3x", "3y", "4x(+e1, +e2)", "4x(-e1, -e2)", "4y(+e1, +e2)", "4y(-e1, -e2)", "Create All Cases"];
    static readonly Place Case22 = new("ASCECase", 'E', 201, [.. Cases22.Select((w, i) => (i + 1, w))]) { Guessed = [.. Cases22.Where(w => w is not ("1x" or "2x(+e1)" or "2y(+e1)" or "Create All Cases"))] };
    // Canada's cases: a and b of NBCC 2020 (Y6b, Y6c), 1 and 2 of NBCC 2015; the later ones by the form's order, as the ASCE codes' are.
    static readonly Place Case2020 = new("ASCECase", 'E', 201, (1, "a"), (2, "b"), (3, "c"), (4, "d"), (5, "Create All Cases")) { Guessed = ["c", "d", "Create All Cases"] };
    static readonly Place Case2015 = new("ASCECase", 'E', 201, (1, "1"), (2, "2"), (3, "3"), (4, "4"), (5, "5")) { Guessed = ["3", "4", "5"] };
    static readonly Place[] Asce = [.. Common, Case, E1, E2, Speed, Exposure, Imp, Kzt, Gust, Kd];
    const string AsceRow = Start + "ASCECase=5   E1=0.15   E2=0.15   UserZ=No   WindSpeed=70   Exposure=B   I=1   Kzt=1   GustFactor=0.85   Kd=0.85" + End;
    static readonly Place[] As1170 = [.. Common, new("Ka", 'E', 523), new("Kc", 'E', 531), new("Kl", 'E', 539), new("Kp", 'E', 547), new("WindSpeed", 'E', 471),
        new("TerrainCat", 'E', 487, (1, "1"), (2, "2"), (3, "3"), (4, "4")), new("Md", 'E', 479), new("Ms", 'E', 499), new("Mt", 'E', 507), new("Cdyn", 'E', 515)];
    static readonly Place[] Is875 = [.. Common, new("WindSpeed", 'E', 363), new("TerrainCat", 'E', 379, (1, "1"), (2, "2"), (3, "3"), (4, "4")), new("k1", 'E', 371), new("k3", 'E', 395)];
    static readonly Place[] Ntc = [.. Common, new("WindSpeed", 'E', 435), new("ExposureCat", 'E', 443, (0, "I"), (1, "II"), (2, "III"), (3, "IV"), (4, "V")) { Guessed = ["V"] }, new("TopoFact", 'E', 447), new("DynCoeff", 'E', 455)];
    static readonly Place Terrain = new("Terrain", 'E', 64, (1, "Open"), (2, "Rough"), (3, "User"), (4, "Open(Dynamic)"), (5, "Rough(Dynamic)")) { Guessed = ["Open(Dynamic)"] }, Q = new("VelPressure", 'E', 48), Cg = new("Cg", 'E', 56), Ct = new("Ct", 'E', 12), Iw = new("Iw", 'E', 40);
    static readonly Place[] Aashto = [new("LimitState", 'E', 634, (1, "Strength III"), (2, "Strength V"), (3, "Service I"), (4, "Service IV")) { Guessed = ["Service I", "Service IV"] }, new("GrndElev", 'E', 662), new("WindSpeed", 'B', 1), new("ExpCat", 'B', 18, (1, "B"), (2, "C"), (3, "D")) { Guessed = ["D"] },
        new("G", 'B', 22), new("CdSuper", 'B', 30), new("CdSub", 'B', 38)];
    // SP 20.13330.2016's wind districts in its table 11.1's order, with their pressures in kPa: SAP2000 numbers them from Ia, and its
    // saves have Ia, II (P14), III and VII (X12a, X12b) at the table's own pressures.
    static readonly (string Word, double Pressure)[] SpDistricts = [("Ia", 0.17), ("I", 0.23), ("II", 0.30), ("III", 0.38), ("IV", 0.48), ("V", 0.60), ("VI", 0.73), ("VII", 0.85)];
    static double SpPressure(string district) => SpDistricts.FirstOrDefault(x => x.Word.Equals(district, StringComparison.OrdinalIgnoreCase)) is { Word: not null } d ? d.Pressure : 0.17;
    const string AashtoRow = "LimitState=\"Strength III\"   Superstructure=Yes   Substructure=Yes   Vertical=Yes   GrndElev=0   SuperZProg=Yes   SubZProg=Yes   WindSpeed=100   ExpCat=C   G=1   CdSuper=1.3   CdSub=1.6";

    internal static readonly Code[] Codes =
    [
        new("AASHTO 2020", 37, "AASHTO 2020", AashtoRow, Aashto),
        new("AASHTO 2018", 30, "AASHTO 2018", AashtoRow, Aashto),
        new("ASCE7-88", 6, "ASCE7-88", Start + "UserZ=No   WindSpeed=70   Exposure=B   I=1   GustFactor=0.85" + End, [.. Common, Speed, ExposureA, Imp, Gust]),
        new("ASCE7-95", 7, "ASCE7-95", Start + "UserZ=No   WindSpeed=70   Exposure=B   I=1   Kzt=1   GustFactor=0.85" + End, [.. Common, Speed, ExposureA, Imp, Kzt, Gust]),
        new("ASCE7-02", 8, "ASCE7-02", AsceRow, [.. Common, Case, E1, E2, Speed, ExposureA, Imp, Kzt, Gust, Kd]),
        new("ASCE7-05", 14, "ASCE7-05", AsceRow, Asce),
        new("ASCE7-10", 19, "ASCE7-10", AsceRow, Asce),
        new("ASCE 7-16", 27, "ASCE 7-16", AsceRow, Asce),
        new("ASCE 7-22", 36, "ASCE 7-22", "ExposeFrom=Diaphragms   Angle=0   WindwardCpAlongWind=0.8   LeewardCpAlongWind=0.5   WindwardCpAcrossWind=0.8   LeewardCpAcrossWind=0.5   ASCECase=\"Create All Cases\"   E1=0.15   E2=0.15   UserZ=No   WindSpeed=70   Exposure=B   Ke=1   Kzt=1   GustFactor=0.85   Kd=0.85" + End,
            From, new("Angle", 'G', 10), new("WindwardCpAlongWind", 'G', 63), new("LeewardCpAlongWind", 'G', 71), new("WindwardCpAcrossWind", 'G', 79), new("LeewardCpAcrossWind", 'G', 87),
            Case22, E1, E2, Speed, new("Exposure", 'E', 149, (1, "B"), (2, "C"), (3, "D")) { Guessed = ["D"] }, new("Ke", 'E', 153), Kzt, Gust, Kd),
        new("AS-NZS 1170 2 2002", 18, "AS/NZS 1170.2:2002", Start + "Ka=1   Kc=1   Kl=1   Kp=1   UserZ=No   WindSpeed=50   TerrainCat=2   CycloneReg=No   Md=1   Ms=1   Mt=1   Cdyn=1" + End, As1170),
        new("AS-NZS 1170 2 2011", 21, "AS/NZS 1170.2:2011", Start + "Ka=1   Kc=1   Kl=1   Kp=1   ASCECase=\"No Torsion\"   UserZ=No   WindSpeed=50   TerrainCat=2   Md=1   Ms=1   Mt=1   Cdyn=1" + End, As1170),
        new("BOCA96", 3, "BOCA96", Start + "UserZ=No   WindSpeed=70   Exposure=B   I=1   GhType=\"Per code\"" + End, [.. Common, new("WindSpeed", 'E', 84), new("Exposure", 'E', 92, (1, "A"), (2, "B"), (3, "C"), (4, "D")), new("I", 'E', 96)]),
        new("BS6399-95", 4, "BS6399-95", Start + "UserZ=No   Ve=30   Ca=1   Cr=0.25" + End, [.. Common, new("Ve", 'E', 221), new("Ca", 'E', 229), new("Cr", 'E', 237)]),
        // China's: C1b (its defaults) and C1c to C1e (every value moved, phi z by the modal analysis, a user T1), SAP2000 26.3, 2026-12-23. Its own
        // values are read by Chinese below: the tower's depth and the across and torsion winds' are said only where they are on.
        new("Chinese 2010", 10, "CHINESE2010", "ExposeFrom=Diaphragms   Angle=0   BldgWidth=1   ShapeCoeff=1   ComboType=1   IsTower=No   UserZ=No   WindSpeed=0.45   GrndRough=B   AcrossWind=No   TorsionWind=No   PhiZSource=\"Z/H Ratio\"   T1Source=\"Modal Analysis\"   DampRatio=0.05" + End,
            From, new("Angle", 'G', 10), new("BldgWidth", 'E', 261), new("ShapeCoeff", 'E', 269), new("WindSpeed", 'E', 253), new("GrndRough", 'E', 277, (1, "A"), (2, "B"), (3, "C"), (4, "D")),
            new("ComboType", 'E', 201, (1, "1"), (2, "2"), (3, "3"), (4, "4")) { Guessed = ["2", "4"] },
            new("PhiZSource", 'E', 289, (0, "Modal Analysis"), (1, "Z/H Ratio")), new("T1Source", 'E', 293, (0, "Modal Analysis"), (1, "User")), new("DampRatio", 'E', 281)),
        new("CSA S6-14", 31, "CSA S6-14", "Superstructure=Yes   Substructure=Yes   Vertical=Yes   GrndElev=0   SuperZProg=Yes   q=0.7   Cg=2   CeProg=Yes   ChStruct=2   ChLiveLoad=1.2   Cv=1",
            new("GrndElev", 'E', 662), new("q", 'E', 48), new("Cg", 'B', 46), new("ChStruct", 'B', 63), new("ChLiveLoad", 'B', 71), new("Cv", 'B', 79)),
        new("EUROCODE1 2005", 17, "EUROCODE1 2005", Start + "UserZ=No   WindSpeed=35   TerrainCat=II   OroFact=1   TurbFact=1   AirDensity=1.25   StructFact=1" + End,
            [.. Common, new("WindSpeed", 'E', 435), new("TerrainCat", 'E', 443, (0, "0"), (1, "I"), (2, "II"), (3, "III"), (4, "IV")), new("OroFact", 'E', 447), new("TurbFact", 'E', 455), new("AirDensity", 'E', 427), new("StructFact", 'E', 463)]),
        new("IRC 6-2017", 34, "IRC:6-2017", "Superstructure=Yes   Substructure=Yes   Vertical=Yes   GrndElev=0   SuperZProg=Yes   SubZProg=Yes   vb=33   Terrain=Plain   G=2   CDSuper=1.5   CDSub=1.5   CL=0.75",
            // The terrain is where IS 875 keeps its category: Plain 0, Obstructions 1 (C1g, 2026-12-23).
            new("GrndElev", 'E', 662), new("vb", 'E', 435), new("Terrain", 'E', 379, (0, "Plain"), (1, "Obstructions")), new("G", 'B', 22), new("CDSuper", 'B', 30), new("CDSub", 'B', 38), new("CL", 'B', 79)),
        new("IS875-1987", 13, "IS875 1987", Start + "UserZ=No   WindSpeed=50   TerrainCat=2   k1=1   k3=1" + End, Is875),
        // The importance factor by its place in SAP2000's list (1.00, 1.15, 1.30): 2 in P12, 3 for 1.30 in P14b.
        new("IS 875-2015", 26, "IS 875-2015", Start + "UserZ=No   WindSpeed=50   TerrainCat=2   ImportanceFac=1.15   k1=1   k3=1" + End, [.. Is875, new("ImportanceFac", 'E', 383, (1, "1"), (2, "1.15"), (3, "1.3")) { Guessed = ["1"] }]),
        new("ITALIAN NTC 2018", 29, "ITALIAN NTC 2018", Start + "UserZ=No   WindSpeed=35   ExposureCat=III   TopoFact=1   DynCoeff=1" + End, Ntc),
        new("ITALIAN NTC 2008", 22, "ITALIAN NTC 2008", Start + "UserZ=No   WindSpeed=35   ExposureCat=III   TopoFact=1   DynCoeff=1" + End, Ntc),
        // P14b moved the two middle factors to one number, so they take Eurocode's places, whose names SAP2000's export gives them.
        new("KBC 2016", 28, "KBC 2016", Start + "UserZ=No   WindSpeed=35   TerrainCat=C   OroFact=1   TurbFact=1   StructFact=1" + End,
            [.. Common, new("WindSpeed", 'E', 435), new("TerrainCat", 'E', 443, (0, "A"), (1, "B"), (2, "C"), (3, "D")) { Guessed = ["A", "D"] }, new("OroFact", 'E', 447), new("TurbFact", 'E', 455), new("StructFact", 'E', 463)]),
        // SAP2000's own export leaves the angle and the Cps out; its form and its table have them.
        new("MEXICAN", 9, "Mexican", "ExposeFrom=Diaphragms   Angle=0   WindwardCp=0.8   LeewardCp=0.4   UserZ=No   WindVel=35" + End, [.. Common, new("WindVel", 'E', 245)]),
        new("NBCC 2020", 35, "NBCC2020", "ExposeFrom=Diaphragms   Angle=0   Terrain=Open   WindwardCp=0.8   LeewardCp=0.5   ASCECase=a   E1=0.15   E2=0.15   UserZ=No   VelPressure=0.7   Cg=2   Ct=1   Iw=1" + End, [.. Common, Terrain, Case2020, E1, E2, Q, Cg, Ct, Iw]),
        new("NBCC 2015", 25, "NBCC2015", "ExposeFrom=Diaphragms   Angle=0   Terrain=Open   WindwardCp=0.8   LeewardCp=0.5   ASCECase=1   E1=0.15   E2=0.15   UserZ=No   VelPressure=0.7   Cg=2   Ct=1   Iw=1" + End, [.. Common, Terrain, Case2015, E1, E2, Q, Cg, Ct, Iw]),
        new("NBCC 2010", 20, "NBCC2010", "ExposeFrom=Diaphragms   Angle=0   Terrain=Open   WindwardCp=0.8   LeewardCp=0.5   UserZ=No   VelPressure=0.7   Cg=2   Iw=1" + End, [.. Common, Terrain, Q, Cg, Iw]),
        new("NBCC 2005", 15, "NBCC2005", Start + "UserZ=No   VelPressure=0.7   Cg=2   Iw=1" + End, [.. Common, Q, Cg, Iw]),
        new("NBCC95", 5, "NBCC95", Start + "UserZ=No   VelPressure=0.7   Cg=2" + End, [.. Common, Q, Cg]),
        // The pressure goes with the district (0.17 in Ia, 0.3 in II; SAP2000 keeps it in the model's units).
        new("SP 20.13330.2016", 32, "SP 20.13330.2016", "LoadType=Static   ExposeFrom=Diaphragms   Angle=0   WindwardCp=0.8   UserZ=No   WindDist=Ia   WindPres=0.17   Terrain=A",
            From, new("Angle", 'G', 10), new("WindDist", 'E', 564, [.. SpDistricts.Select((x, i) => (i, x.Word))]), new("Terrain", 'E', 568, (1, "A"), (2, "B"), (3, "C"))),
        // P14b, saved from the form, put the speed in two places; SAP2000's export reads this one.
        new("TS 498-97", 23, "TS 498-97", Start + "UserZ=No   WindSpeed=30   CoeffDyn=1" + End, [.. Common, new("WindSpeed", 'E', 221), new("CoeffDyn", 'E', 229)]),
        new("UBC94", 1, "UBC94", StartCq + "UserZ=No   WindSpeed=70   Exposure=B   I=1" + End, [.. CommonCq, new("WindSpeed", 'E', 0), new("Exposure", 'E', 8, (1, "B"), (2, "C"), (3, "D")), new("I", 'E', 12)]),
        new("UBC97", 2, "UBC97", StartCq + "UserZ=No   WindSpeed=70   Exposure=B   I=1" + End, [.. CommonCq, new("WindSpeed", 'E', 20), new("Exposure", 'E', 28, (1, "B"), (2, "C"), (3, "D")), new("I", 'E', 32)]),
        new("USER", 11, "USER", ""),
    ];

    /// <summary>The byte of the general block that is 1 when a wind's exposure widths are the user's own (C1f of P1, 2026-12-23: ASCE 7-16, ExpWidth User).</summary>
    const int UserWidth = 95;

    /// <summary>China's yes and no choices, each before the number that goes with it, by the row's order: the field the number comes after in
    /// SAP2000's export, and which choices bring it (C1c, 2026-12-23).</summary>
    static readonly (string Field, int At, string Value, string After, string[] UsedBy)[] Chinese =
    [
        ("IsTower", 327, "BldgDepth", "BldgWidth", ["IsTower", "AcrossWind", "TorsionWind"]), ("IsCircular", 345, "CornerRatio", "AcrossWind", ["AcrossWind"]),
        ("AcrossWind", 336, "LatPeriod", "AcrossWind", ["AcrossWind"]), ("TorsionWind", 354, "TorsPeriod", "TorsionWind", ["TorsionWind"]),
    ];

    internal const string AnglesTable = "AUTO WIND ANGLES", ExposureTable = "AUTO WIND EXPOSURE FOR HORIZONTAL DIAPHRAGMS";
    // The skew angles of a bridge wind with their two coefficients, as every save has them.
    internal static readonly double[][] Skew = [[0, 15, 30, 45, 60, 90], [1, 0.88, 0.82, 0.66, 0.34, 0], [0, 0.12, 0.24, 0.32, 0.38, 0.45]];

    static string Norm(string s) => new(s.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    /// <summary>A code by its table's name or its AutoLoad word ("ASCE7-05", "AS/NZS 1170.2:2011", "AUTO WIND - UBC94").</summary>
    internal static Code? Find(string name)
    {
        var n = Norm(name.StartsWith("AUTO WIND - ", StringComparison.OrdinalIgnoreCase) ? name[12..] : name);
        return Codes.FirstOrDefault(c => Norm(c.Table) == n || Norm(c.Word) == n);
    }

    internal static string TableOf(Code c) => "AUTO WIND - " + c.Table;

    /// <summary>A code's record at SAP2000's defaults: the general block (96 bytes), the exposure block (679) and the bridge values (115).</summary>
    static (byte[] G, byte[] E, byte[] B) Template(Code c)
    {
        var (g, e, b) = SdbEdits.WindTemplate();
        void Int(byte[] x, int at, int v) => BinaryPrimitives.WriteInt32LittleEndian(x.AsSpan(at), v);
        void Double(byte[] x, int at, double v) => BinaryPrimitives.WriteDoubleLittleEndian(x.AsSpan(at), v);
        // D05's record is case 1, with no eccentricity; the defaults are case 5 with 0.15 and 0.15 (x001, P12).
        Int(e, 201, 5); Double(e, 205, 0.15); Double(e, 213, 0.15);
        // Which auto wind record is ASCE's: every other code has exposure 2 and case 1 in ASCE's places (P12).
        if (c.Table is not ("ASCE7-05" or "ASCE7-10" or "ASCE 7-16" or "ASCE 7-22")) Int(e, 149, 2);
        if (!c.Table.StartsWith("ASCE", StringComparison.Ordinal) || c.Table is "ASCE7-88" or "ASCE7-95") Int(e, 201, 1);
        if (c.Table == "ASCE 7-22") Int(e, 201, 13);
        // SAP2000's form wrote ASCE 7-16's with 0 here (D05), its table import every code's with 1; the user wind has byte 95 (P1).
        g[22] = (byte)(c.Table == "ASCE 7-16" ? 0 : 1);
        if (c.User) g[95] = 1;
        if (c.Table == "MEXICAN") Double(g, 55, 0.4);
        if (c.Bridge)
        {
            // Exposed as a bridge, with its superstructure, substructure and vertical wind, and the ground's 30 ft or 10 m.
            Int(g, 6, 6);
            e[633] = 1; e[638] = 1; e[639] = 1; e[640] = 1;
            var height = c.Table.StartsWith("AASHTO", StringComparison.Ordinal) ? 9.144 : 10;
            Double(b, 10, height); Double(e, 671, height);
        }
        if (c.Table == "IRC 6-2017") { Int(e, 379, 0); Double(e, 435, 33); foreach (var (at, v) in new[] { (22, 2.0), (30, 1.5), (38, 1.5), (79, 0.75) }) Double(b, at, v); }
        return (g, e, b);
    }

    static string N(double v) => v.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>A record's row in SAP2000's own words with its other rows (a user wind's forces and a wind's exposure by
    /// diaphragm, a bridge wind's skew angles), or null when a byte of it is one no save explains.</summary>
    internal static (Code Code, List<(string Table, List<(string Field, string Value)> Row)> Rows)? Read(Value record, Func<int, string?> diaphragm)
    {
        if (record.Items is not { Count: 5 } f || Codes.FirstOrDefault(c => c.Number == f[0].Number) is not { } code) return null;
        if (f[2].Bytes is not { Length: 96 } g || f[3].Items is not { Count: 12 } ex || ex[11].Bytes is not { Length: 679 } e || f[4].Items is not { Count: 5 } ba || ba[4].Bytes is not { Length: 115 } b || ba[0].Bytes.Any(x => x != 0)) return null;
        if (Fields(code, g, e, b) is not { } fields) return null;
        var rows = new List<(string, List<(string, string)>)>();
        if (!code.User) rows.Add((TableOf(code), fields));
        // The ten lists by diaphragm: its place, its width across X (0 for a single joint), X, Y, its height, a zero, FX, FY, MZ, the height that is its own.
        // One that says it lists none may still hold the numbers of a diaphragm that was deleted (DGD, 2026-12-23): SAP2000 shows none of them.
        var count = ex[0].Number == 0 ? 0 : ex[1].Items?.Count ?? 0;
        if (count > 0 && (ex[0].Number != count || ex.Skip(1).Take(10).Any(l => (l.Items?.Count ?? 0) != count))) return null;
        for (var i = 0; i < count; i++)
        {
            if (diaphragm((int)ex[1].Items![i].Number) is not { } name) return null;
            string At(int list) => N(ex[list].Items![i].Double);
            if (code.User && ex[6].Items![i].Double != 0) return null;
            if (code.User) rows.Add((TableOf(code), [("Diaphragm", name), ("FX", At(7)), ("FY", At(8)), ("MZ", At(9)), ("X", At(3)), ("Y", At(4))]));
            else if (At(7) != "0" || At(8) != "0" || At(9) != "0") return null;
            else rows.Add((ExposureTable, [("Diaphragm", name), ("X", At(3)), ("Y", At(4)), ("TribWidth", At(2)), ("TribDepth", At(6)), ("TribHeight", At(10))]));
        }
        if (code.User && count == 0) rows.Add((TableOf(code), []));
        var skew = ba.Skip(1).Take(3).Select(l => (l.Items ?? []).Select(v => v.Double).ToArray()).ToArray();
        if (skew.Any(l => l.Length != skew[0].Length) || skew[0].Length > 0 && !code.Bridge) return null;
        for (var i = 0; i < skew[0].Length; i++)
            rows.Add((AnglesTable, [.. i == 0 ? new[] { ("SymTran", "No"), ("SymLong", "No"), ("UserDef", "No") } : [], ("Angle", N(skew[0][i])), ("TranCoeff", N(skew[1][i])), ("LongCoeff", N(skew[2][i]))]));
        return (code, rows);
    }

    /// <summary>A record's own row in SAP2000's words from its three blocks, or null when a byte of it is one no save explains.</summary>
    static List<(string, string)>? Fields(Code code, byte[] g, byte[] e, byte[] b)
    {
        var saved = Template(code);
        var blocks = new Dictionary<char, (byte[] Now, byte[] Saved, HashSet<int> Known)> { ['G'] = (g, saved.G, []), ['E'] = (e, saved.E, []), ['B'] = (b, saved.B, []) };
        void Know(char block, int at, int count) { for (var i = 0; i < count; i++) blocks[block].Known.Add(at + i); }
        // The pattern's number, where the record came from, the elevation range and its flag; and SP 20's pressure (in the model's units).
        Know('G', 2, 4); Know('G', 22, 1); Know('G', 26, 17); Know('E', 572, 8);
        // Whether the widths, depths and heights the wind meets are the user's own (C1f, 2026-12-23); a user wind's record always has it.
        if (!code.User) { if (g[UserWidth] > 1) return null; Know('G', UserWidth, 1); }
        if (code.Table == "TS 498-97") Know('E', 363, 8);
        if (code.Table is "IS875-1987" or "IS 875-2015") { Know('E', 177, 8); Know('E', 383, 4); }
        var row = new Dictionary<string, string>(code.Defaults, StringComparer.OrdinalIgnoreCase);
        foreach (var p in code.Places)
        {
            var now = blocks[p.Block].Now;
            if (p.Words.Length > 0)
            {
                if (p.Words.FirstOrDefault(w => w.Number == BitConverter.ToInt32(now, p.At)).Word is not { } word) return null;
                row[p.Field] = word; Know(p.Block, p.At, 4);
            }
            else { row[p.Field] = N(BitConverter.ToDouble(now, p.At)); Know(p.Block, p.At, 8); }
        }
        if (code.Table == "SP 20.13330.2016") row["WindPres"] = N(SpPressure(row["WindDist"]));
        // A BOCA gust factor given by the user is behind its byte (X12a), and Canada's user terrain keeps Cew and then Cel behind its
        // number (Y6a, 2026-12-23: 1.1 and 1.2).
        if (code.Table == "BOCA96")
        {
            if (e[104] > 1) return null;
            row["GhType"] = e[104] == 1 ? "User defined" : "Per code";
            Know('E', 104, 9);
        }
        if (code.Places.Contains(Terrain)) Know('E', 68, 16);
        if (code.Table == "Chinese 2010")
        {
            Know('E', 297, 8); // the user's T1
            foreach (var x in Chinese) { if (e[x.At] > 1) return null; row[x.Field] = e[x.At] == 1 ? "Yes" : "No"; Know('E', x.At, 1); if (x.Value.Length > 0) Know('E', x.At + 1, 8); }
        }
        foreach (var (now, was, known) in blocks.Values)
            for (var i = 0; i < was.Length; i++) if (now[i] != was[i] && !known.Contains(i)) return null;
        if (g[26] is not (0 or 1)) return null;
        var fields = new List<(string, string)>();
        foreach (var key in code.Defaults.Keys)
        {
            if (key == "UserZ" && g[26] == 1) fields.AddRange([("UserZ", "Yes"), ("MaxZ", N(BitConverter.ToDouble(g, 27))), ("MinZ", N(BitConverter.ToDouble(g, 35)))]);
            // As SAP2000's own export, a Mexican wind's angle and Cps are left out where they are the defaults.
            else if (key == "ExpWidth") fields.Add((key, g[UserWidth] == 1 ? "User" : row[key]));
            else if (!(code.Table == "MEXICAN" && key is "Angle" or "WindwardCp" or "LeewardCp") || !SdbSeismic.Same(row[key], code.Defaults[key])) fields.Add((key, row[key]));
            if (key == "GhType" && e[104] == 1) fields.Add(("Gh", N(BitConverter.ToDouble(e, 105))));
            // The tower's depth, and the across and the torsion wind's own numbers, where they are used (C1c).
            foreach (var x in Chinese) if (x.After == key && x.UsedBy.Any(u => row.GetValueOrDefault(u) == "Yes"))
            {
                if (x.Field == "IsCircular") fields.Add((x.Field, row[x.Field]));
                if (x.Value.Length > 0) fields.Add((x.Value, N(BitConverter.ToDouble(e, x.At + 1))));
            }
            if (key == "T1Source" && row[key] == "User") fields.Add(("UserT1", N(BitConverter.ToDouble(e, 297))));
            if (key == "Terrain" && row[key] == "User") fields.AddRange([("Cew", N(BitConverter.ToDouble(e, 68))), ("Cel", N(BitConverter.ToDouble(e, 76)))]);
        }
        return fields;
    }

    /// <summary>A row given by a person or the Engine as SAP2000 exports it once it is saved: its own words and every field the
    /// row left out at SAP2000's default. Null when no save shows a value of it (writing it says which).</summary>
    internal static Dictionary<string, string>? AsExported(Code code, IReadOnlyDictionary<string, string> given)
    {
        var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (given.TryGetValue("LoadPat", out var pattern)) row["LoadPat"] = pattern;
        if (code.User)
        {
            if (!given.TryGetValue("Diaphragm", out var diaphragm) || diaphragm.Length == 0) return null;
            row["Diaphragm"] = diaphragm;
            foreach (var key in new[] { "FX", "FY", "MZ", "X", "Y" }) row[key] = given.TryGetValue(key, out var v) && v.Length > 0 ? v : "0";
            return row;
        }
        var why = new List<string>();
        var (g, e, b) = Write(code, given, why);
        if (why.Count > 0 || Fields(code, g, e, b) is not { } fields) return null;
        foreach (var (field, value) in fields) row[field] = value;
        return row;
    }

    /// <summary>The three blocks of a row, from the code's defaults; each value no save has a place for is named in <paramref name="why"/>.</summary>
    internal static (byte[] G, byte[] E, byte[] B) Write(Code code, IReadOnlyDictionary<string, string> given, List<string> why, List<string>? guessed = null)
    {
        var (g, e, b) = Template(code);
        var row = given.Where(p => p.Key != "LoadPat" && p.Value.Trim().Length > 0).ToDictionary(p => p.Key, p => p.Value.Trim(), StringComparer.OrdinalIgnoreCase);
        // SAP2000's tables have some of these under a second name (its form's own, P14).
        void Also(string other, string own) { if (row.Remove(other, out var v) && !row.ContainsKey(own)) row[own] = v; }
        if (code.Table == "SP 20.13330.2016") Also("Cp", "WindwardCp");
        if (code.Table == "KBC 2016")
        {
            Also("ExposureCat", "TerrainCat"); Also("Importance", "StructFact");
            // P14b gave both 1.1. Apart, the topographic factor goes where Eurocode's orography is and the gust factor where its turbulence is, not proven.
            if (row.ContainsKey("GustFactor") || row.ContainsKey("Topographic"))
            {
                var (gust, topo) = (row.GetValueOrDefault("GustFactor") ?? "1", row.GetValueOrDefault("Topographic") ?? "1");
                if (!SdbSeismic.Same(gust, topo)) guessed?.Add($"GustFactor {gust} and Topographic {topo} apart");
                row.Remove("GustFactor"); row.Remove("Topographic"); (row["OroFact"], row["TurbFact"]) = (topo, gust);
            }
        }
        string Get(string key) => row.GetValueOrDefault(key) ?? code.Defaults.GetValueOrDefault(key) ?? "";
        double? Num(string key) => double.TryParse(Get(key), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;
        void Double(byte[] x, int at, double v) => BinaryPrimitives.WriteDoubleLittleEndian(x.AsSpan(at), v);
        var done = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "UserZ", "MaxZ", "MinZ" };
        foreach (var p in code.Places)
        {
            done.Add(p.Field);
            if (!row.TryGetValue(p.Field, out var v)) continue;
            var block = p.Block switch { 'G' => g, 'E' => e, _ => b };
            if (p.Words.Length > 0)
            {
                var word = p.Words.FirstOrDefault(w => SdbSeismic.Same(w.Word, v));
                if (word.Word is null) why.Add($"{p.Field} {v} (the saves had {string.Join(" and ", p.Words.Select(w => w.Word))})"); 
                else
                {
                    BinaryPrimitives.WriteInt32LittleEndian(block.AsSpan(p.At), word.Number);
                    if (p.Guessed.Contains(word.Word)) guessed?.Add($"{p.Field} {word.Word}");
                }
            }
            else if (Num(p.Field) is { } d) Double(block, p.At, d);
            else why.Add($"{p.Field} {v} (not a number)");
        }
        // SAP2000 keeps 0 for an eccentricity the ASCE case has not: e1 and e2 in cases 1 and 3, e2 in case 2 (D05; ASCE 7-22's 2x, P14b).
        // P14 kept a case 3's e1 and e2 as its table gave them, so a value given stays.
        if (code.Places.Contains(Case) || code.Table == "ASCE 7-22")
        {
            var @case = Get("ASCECase");
            if (@case is "1" or "3" or "1x" or "1y" or "3x" or "3y" && !row.ContainsKey("E1")) Double(e, E1.At, 0);
            if (@case is "1" or "2" or "3" or "1x" or "1y" or "3x" or "3y" or ['2', ..] && !row.ContainsKey("E2")) Double(e, E2.At, 0);
        }
        if (code.Table == "BOCA96")
        {
            done.Add("GhType"); done.Add("Gh");
            var user = Get("GhType").Equals("User defined", StringComparison.OrdinalIgnoreCase) || row.ContainsKey("Gh");
            if (!user && !SdbSeismic.Same(Get("GhType"), "Per code")) why.Add($"GhType {Get("GhType")} (the saves had Per code and User defined)");
            e[104] = (byte)(user ? 1 : 0);
            if (row.ContainsKey("Gh")) { if (Num("Gh") is { } gh) Double(e, 105, gh); else why.Add($"Gh {Get("Gh")} (not a number)"); }
        }
        if (code.Places.Contains(Terrain))
        {
            done.Add("Cew"); done.Add("Cel");
            if (Get("Terrain").Equals("User", StringComparison.OrdinalIgnoreCase))
            {
                double? cew = row.ContainsKey("Cew") ? Num("Cew") : 1, cel = row.ContainsKey("Cel") ? Num("Cel") : 1;
                if (cew is not { } c || cel is not { } l) why.Add($"Cew {Get("Cew")} and Cel {Get("Cel")} (not numbers)"); else { Double(e, 68, c); Double(e, 76, l); }
            }
            else if (row.ContainsKey("Cew") || row.ContainsKey("Cel")) why.Add("Cew and Cel (the User terrain's only)");
        }
        done.Add("ExpWidth");
        if (Get("ExpWidth") is { Length: > 0 } width)
        {
            var own = width.Equals("User", StringComparison.OrdinalIgnoreCase) || width.Equals("From User", StringComparison.OrdinalIgnoreCase);
            if (code.User || code.Bridge || !own && !width.Equals("From diaphs", StringComparison.OrdinalIgnoreCase)) why.Add($"ExpWidth {width} (the saves had From diaphs and User)");
            else g[UserWidth] = (byte)(own ? 1 : 0);
        }
        if (code.Table == "Chinese 2010")
        {
            foreach (var x in Chinese)
            {
                done.Add(x.Field); done.Add(x.Value);
                if (row.TryGetValue(x.Field, out var on))
                {
                    if (on.ToUpperInvariant() is not ("YES" or "NO")) why.Add($"{x.Field} {on} (Yes or No)");
                    else e[x.At] = (byte)(on.Equals("Yes", StringComparison.OrdinalIgnoreCase) ? 1 : 0);
                }
                if (x.Value.Length > 0 && row.ContainsKey(x.Value)) { if (Num(x.Value) is { } d) Double(e, x.At + 1, d); else why.Add($"{x.Value} {Get(x.Value)} (not a number)"); }
            }
            // C1c turned the tower, the across and the torsion wind on together: apart, which byte is whose is by their order beside their numbers. No save has a circular one.
            if (new[] { e[327], e[336], e[354] }.Distinct().Count() > 1) guessed?.Add("the tower, the across wind and the torsion wind not all on or off together");
            if (e[345] == 1) guessed?.Add("IsCircular Yes");
            done.Add("UserT1");
            if (row.ContainsKey("UserT1")) { if (Num("UserT1") is { } t1) { Double(e, 297, t1); BinaryPrimitives.WriteInt32LittleEndian(e.AsSpan(293), 1); } else why.Add($"UserT1 {Get("UserT1")} (not a number)"); }
        }
        if (code.Table == "TS 498-97" && row.ContainsKey("WindSpeed") && Num("WindSpeed") is { } speed) Double(e, 363, speed);
        if (code.Table == "SP 20.13330.2016")
        {
            var pressure = SpPressure(Get("WindDist"));
            done.Add("WindPres");
            if (row.ContainsKey("WindPres") && Num("WindPres") is not 0.17 && Num("WindPres") != pressure) why.Add($"WindPres {Get("WindPres")} (the district {Get("WindDist")} has {N(pressure)})");
            Double(e, 572, pressure);
        }
        foreach (var (k, v) in row)
            if (!done.Contains(k) && !(code.Defaults.TryGetValue(k, out var d) && SdbSeismic.Same(v, d))) why.Add($"{k} {v} ({(d is null ? "the code's own row has no such field in the saves" : "the saves had " + d)})");
        if (Get("UserZ").Equals("Yes", StringComparison.OrdinalIgnoreCase))
        {
            if (Num("MaxZ") is { } max && Num("MinZ") is { } min && max > min) { g[26] = 1; Double(g, 27, max); Double(g, 35, min); }
            else why.Add($"UserZ with MaxZ {Get("MaxZ")} and MinZ {Get("MinZ")} (the top above the bottom)");
        }
        return (g, e, b);
    }
}

/// <summary>The forces of a user wind on one diaphragm, at a point of it (the row of SAP2000's "AUTO WIND - USER" table).</summary>
public sealed record SdbUserWind(string Diaphragm, double Fx, double Fy, double Mz, double X, double Y);

/// <summary>The exposure of one diaphragm to a wind whose widths are the user's own; a value left out keeps SAP2000's from the diaphragm.</summary>
public sealed record SdbWindWidth(string Diaphragm, double? X, double? Y, double? Width, double? Depth, double? Height);

public sealed partial class SdbEdits
{
    // SAP2000 26.3's own ASCE 7-16 auto wind record (AutoWind@14), as the Load Patterns form saved it on the big-test pile
    // model: sap-cmd2 D05 (Ahmed's PC, 2026-12-06), its first record CPM-WA (case 1, angle 0, the form's defaults). Field 2
    // is the general block, Exposure every code's own values, BridgeAngles the bridge wind angles (the same bytes in every
    // save). What changes between the saves, and where (Ehab 2026-12-07, record by record):
    //   field 2 bytes 2-5: a number SAP2000 gives each auto lateral record, 2 for the first (D04, D05, D06, w005), the last
    //     one's plus one for the next (D05 2 to 13, x004 3 and 4);
    //   field 2 bytes 10-17: the direction angle (x004 WIND2 90, D05's records at 90);
    //   field 2 bytes 22: 1 in a record SAP2000 took from its tables (x001, x004 WIND1, x007), 0 from the form or the API
    //     (D05, w005, x002, x003, x004 WIND2);
    //   field 2 bytes 27-42: the model's top and bottom, the highest and lowest joint Z (D05 20.000000000000004 and -25 on
    //     the pile, x001 6 and 0 on the sap-vars model), as in the auto seismic record;
    //   Exposure bytes 155-162: the ASCE 7-16 wind speed in mph (x001 70, x002 60, w005 51.4);
    //   Exposure bytes 163-166: the exposure, B 1 and C 2 (x002);
    //   Exposure bytes 215-218, 219-226, 227-234: the ASCE case and its e1 and e2 (D05's twelve records: cases 1 to 4,
    //     e1 and e2 kept 0 in a case that has none; x001 case 5 with 0.15 and 0.15);
    //   Exposure bytes 586-593: 0.17 in kN, so 0.17 / 9.80665019960652 in Tonf (x001 kN and m, D05 Tonf and m).
    static readonly byte[] WindGeneral = Convert.FromHexString("010002000000010000000000000000000000000000000000000000010000000000344000000000000039C0010000009A9999999999E93F000000000000E03F9A9999999999E93F000000000000E03F9A9999999999E93F000000000000E03F00");
    static readonly byte[] WindExposure = Convert.FromHexString(
        "0000000000000000000000000000000000000080514001000000000000000000F03F000000000080514001000000000000000000F03F000000000000F03F666666666666E63F000000000000004001000000000000000000F03F000000000000F03F000000000080514002000000000000000000F03F00000000000000F03F00000000000000000100000000000000000000000000000000000000000000000080514001000000000000000000F03F0000000000000000000000000000F03F333333333333EB3F333333333333EB3F9A9999999999C93F01000000000000000000000000000000000000000000000000003E40000000000000F03F000000000000D03F0000000000804140CDCCCCCCCCCCDC3F0000000000000000000000000000F03F020000009A9999999999A93F010000000000000000000000000000000000000000000000000000000000000000000000F03F00000000000000000000666666666666F63F0000000000000000000000000000000008400000000000004940000000000000F03F0200000002000000000000000000F03F000000000000F03F0000000000405740000000000000F03F333333333333EB3F000000000000F43F000000000080414002000000000000000000F03F000000000000F03F000000000000F03F0000000000004940000000000000F03F02000000000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F00010000000100000000000000010000005CD761EB4FC0913F02000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000F03F000000000000010000000000000000000000000000000000000000000000000000000000000000000000010000000000000000");
    static readonly byte[] WindBridgeAngles = Convert.FromHexString("00000000000000000000000000594001000000000000000002000000000000000000F03FCDCCCCCCCCCCF43F9A9999999999F93F000000000000004001000000000000F03F0000000000000040333333333333F33F000000000000F03F01000000CDCCCCCCCCCCF43FCDCCCCCCCCCCEC3FCDCCCCCCCCCCEC3F");

    /// <summary>ASCE 7-16's record at its defaults, the exposure block past its ten empty lists and
    /// the bridge values past the three switches and the three empty lists.</summary>
    internal static (byte[] G, byte[] E, byte[] B) WindTemplate() => ((byte[])WindGeneral.Clone(), WindExposure[14..], WindBridgeAngles[6..]);

    /// <summary>Gives a Wind pattern the auto wind load of a row of SAP2000's own "AUTO WIND - ..." table (SdbWind): a field left
    /// out keeps the code's default, and a value no save has shown a place for is refused by name. SAP2000 adds one record
    /// to the model's auto wind list and puts its place (1-based) in the second whole number of the pattern's field 5 (x004:
    /// WIND1 1, WIND2 2; D05: 1 to 12), where an auto seismic load has its own in the first. A pattern that has one keeps
    /// what its record says of each diaphragm. <paramref name="forces"/>: a user wind's (W14c, 2026-12-22).</summary>
    public void SetAutoWindRow(string pattern, string code, IReadOnlyDictionary<string, string> row, IReadOnlyList<SdbUserWind>? forces = null, IReadOnlyList<SdbWindWidth>? widths = null)
    {
        Unlocked();
        var c = SdbWind.Find(code) ?? throw Refused($"an auto wind load of the code {code} on {pattern}; no SAP2000 26.3 save shows its record");
        var p = List("LoadPatterns").FirstOrDefault(x => x.Field("Name")?.Text == pattern) ?? throw new InvalidDataException($"The model has no load pattern {pattern}.");
        if (!Is(p, "LOADPATTERNARRAY", 3) || p.Field("DesignType")!.Number != 6) throw Refused($"an auto wind load on {pattern}, which is not a Wind pattern");
        if (p.Items is not { Count: > 5 } pf || pf[5].Kind != Kind.Double || pf[5].Bytes.Length != 8) throw NoTemplate($"load pattern {pattern}'s auto load field");
        var units = root.Field("StartUp")?.Items?[0].Number;
        var pressure = units switch { 6 => 1.0, 12 => 1 / MaterialGravity, _ => throw Refused($"an auto wind load in a model whose units are {units}; kN, m (6) and Tonf, m (12) were in the saves") };
        var why = new List<string>();
        var guessed = new List<string>();
        var (g, e, b) = SdbWind.Write(c, row, why, guessed);
        if (why.Count > 0) throw Refused($"the {c.Word} auto wind load on {pattern} with {string.Join(", ", why)}");
        foreach (var what in guessed) NotProven($"the {c.Word} auto wind load on {pattern}: {what}");
        var points = List("Points");
        if (points.Count == 0) throw NoTemplate("the model's top and bottom (it has no joints)");
        var zs = points.Select(j => (j.Field("Z") ?? throw NoTemplate("a joint's Z")).Double).ToList();
        if (g[26] == 0)
        {
            BinaryPrimitives.WriteDoubleLittleEndian(g.AsSpan(27), zs.Max());
            BinaryPrimitives.WriteDoubleLittleEndian(g.AsSpan(35), zs.Min());
        }
        // SP 20's pressure, 0.17 kN/m2 or its district's, which every code's record keeps in the model's force unit (x001 kN, D05 Tonf).
        BinaryPrimitives.WriteDoubleLittleEndian(e.AsSpan(572), (c.Table == "SP 20.13330.2016" ? BinaryPrimitives.ReadDoubleLittleEndian(e.AsSpan(572)) : 0.17) * pressure);

        var record = Blank("AutoWind", 14);
        var f = record.Items!;
        if (f.Count != 5 || f[0].Kind != Kind.Int32 || f[1].Kind != Kind.Text || f[2].Kind != Kind.Raw || f[2].Bytes.Length != g.Length) throw NoTemplate("the auto wind record's layout as the saves showed it");
        f[0].Number = c.Number;
        SetText(f[1], c.Word);
        f[2].Bytes = g;
        var exposure = new Value { Kind = Kind.Record, Name = "Exposure", Class = "AutoExposure", Format = 1, Items = Blank("AutoExposure", 1).Items };
        var bridge = new Value { Kind = Kind.Record, Name = "BridgeAngles", Class = "S_WindBridgeAngles", Format = 2, Items = Blank("S_WindBridgeAngles", 2).Items };
        var ex = exposure.Items!;
        ex[11].Bytes = e;
        bridge.Items![4].Bytes = b;
        if (c.Bridge) for (var i = 0; i < 3; i++) SetDoubles(bridge.Items[i + 1], SdbWind.Skew[i]);
        // What the pattern's record had of each diaphragm.
        var at = (int)(BitConverter.ToInt64(pf[5].Bytes) >> 32);
        var loads = root.Field("AutoWindLoads")?.Items ?? [];
        var had = at > 0 && at <= loads.Count && loads[at - 1].Items is { Count: 5 } old && old[3].Items is { Count: 12 } h ? h : null;
        // Widths that were the user's own and are the diaphragms' again are worked out anew.
        if (had is not null && loads[at - 1].Items![2].Bytes[UserWidthAt] == 1 && g[UserWidthAt] == 0 && !c.User) { had = null; ListDiaphragms(ex, zs.Max() - zs.Min()); }
        if (had is not null)
            for (var i = 1; i <= 10 && had[0].Number > 0; i++) ex[i] = i is 7 or 8 or 9 && !c.User ? Zeros(had[i]) : Clone(had[i]);
        else if (g[UserWidthAt] == 0 && !c.User) ListDiaphragms(ex, zs.Max() - zs.Min());
        if (widths is { Count: > 0 }) PutWidths(pattern, ex, widths, zs.Max() - zs.Min());
        if (forces is { Count: > 0 }) PutUserWind(pattern, ex, forces, zs.Max() - zs.Min());
        // The first number is how many diaphragms the lists have (0 on P01, 1 on P1).
        ex[0].Number = ex[1].Items?.Count ?? 0;
        f[3] = exposure;
        f[4] = bridge;
        PutAutoLoad(pattern, pf, record, wind: true);
    }

    /// <summary>The mean height of a diaphragm's joints, or null when it has none.</summary>
    double? HeightOf(int constraint)
    {
        var points = List("Points");
        var zs = (root.Field("ConstraintJoints")?.Items ?? []).Where(r => r.Field("Constraint")?.Number == constraint)
            .Select(r => (int)r.Field("Point")!.Number).Where(n => n >= 1 && n <= points.Count).Select(n => points[n - 1].Field("Z")!.Double).ToList();
        return zs.Count == 0 ? null : zs.Average();
    }

    /// <summary>How far a diaphragm's joints reach along Y, the width a wind along X meets (X12c: 27.255 m for D2, 0 for the single joint of D1).</summary>
    double Across(int constraint)
    {
        var points = List("Points");
        var ys = (root.Field("ConstraintJoints")?.Items ?? []).Where(r => r.Field("Constraint")?.Number == constraint)
            .Select(r => (int)r.Field("Point")!.Number).Where(n => n >= 1 && n <= points.Count).Select(n => points[n - 1].Field("Y")!.Double).ToList();
        return ys.Count == 0 ? 0 : ys.Max() - ys.Min();
    }

    static Value Zeros(Value list) { var z = Clone(list); foreach (var v in z.Items ?? []) v.Bytes = new byte[8]; return z; }

    /// <summary>Lists the diaphragms an auto wind's record does not have yet, as SAP2000 does in every wind when a diaphragm is made
    /// (X12c on P1, 2026-12-22): the middle of its joints, its width across a wind along X, its height, and the height of building it
    /// takes: half way to the next one above and below, or to the model's top and bottom (D2 0.5 m below D1 at the pile's foot,
    /// 0.25), the whole model's when it is the only one. What the ones listed before have stays.</summary>
    void ListDiaphragms(List<Value> ex, double height)
    {
        var constraints = root.Field("Constraints") is { Items.Count: > 0 } ? List("Constraints") : [];
        var points = List("Points");
        var all = constraints.Select((x, i) => (Constraint: x, Place: i + 1)).Where(x => x.Constraint.Field("Type")?.Number == 2 && HeightOf(x.Place) is not null)
            .Select(d => (d.Place, Z: HeightOf(d.Place)!.Value, Width: Across(d.Place), Middle: MiddleOf(d.Place))).ToList();
        var missing = all.Where(d => ex[1].Items?.Exists(v => v.Number == d.Place) != true).ToList();
        if (missing.Count == 0) return;
        var (top, bottom) = (points.Max(p => p.Field("Z")!.Double), points.Min(p => p.Field("Z")!.Double));
        for (var list = 1; list <= 10; list++) ex[list].Items ??= [];
        foreach (var d in missing)
        {
            var up = all.Where(o => o.Z > d.Z).Select(o => (o.Z - d.Z) / 2).DefaultIfEmpty(top - d.Z).Min();
            var down = all.Where(o => o.Z < d.Z).Select(o => (d.Z - o.Z) / 2).DefaultIfEmpty(d.Z - bottom).Min();
            ex[1].Items!.Add(new Value { Kind = Kind.Int32, Number = d.Place });
            foreach (var (list, value) in new[] { (2, d.Width), (3, d.Middle.X), (4, d.Middle.Y), (5, d.Z), (6, 0), (7, 0), (8, 0), (9, 0), (10, all.Count == 1 ? height : up + down) })
            {
                var v = new Value { Kind = Kind.Double, Bytes = new byte[8] };
                SetDouble(v, value);
                ex[list].Items!.Add(v);
            }
        }
        for (var list = 1; list <= 10; list++) (ex[list].Rows, ex[list].Columns) = (1, ex[list].Items!.Count);
        ex[0].Number = ex[1].Items!.Count;
    }

    /// <summary>Every auto wind of the model takes the diaphragms made since (X12c): the caller has given them their joints.</summary>
    public void WindsTakeDiaphragms()
    {
        Unlocked();
        var zs = List("Points").Select(p => p.Field("Z")!.Double).ToList();
        foreach (var w in root.Field("AutoWindLoads")?.Items ?? [])
            if (w.Items is { Count: 5 } f && f[3].Items is { Count: 12 } ex)
            {
                // What a deleted diaphragm left in a wind that lists none goes first (DGD, 2026-12-23).
                if (ex[0].Number == 0) foreach (var l in ex.Skip(1).Take(10)) { l.Items = null; l.Rows = l.Columns = 0; }
                ListDiaphragms(ex, zs.Max() - zs.Min());
            }
    }

    /// <summary>The middle of a diaphragm's joints in plan.</summary>
    (double X, double Y) MiddleOf(int constraint)
    {
        var points = List("Points");
        var own = (root.Field("ConstraintJoints")?.Items ?? []).Where(r => r.Field("Constraint")?.Number == constraint)
            .Select(r => (int)r.Field("Point")!.Number).Where(n => n >= 1 && n <= points.Count).Select(n => points[n - 1]).ToList();
        return own.Count == 0 ? (0, 0) : (own.Average(p => p.Field("X")!.Double), own.Average(p => p.Field("Y")!.Double));
    }

    const int UserWidthAt = 95;

    /// <summary>A wind's own exposure widths by diaphragm (C1f, 2026-12-23): width, X, Y, depth and height in lists 2, 3, 4, 6 and 10.</summary>
    void PutWidths(string pattern, List<Value> ex, IReadOnlyList<SdbWindWidth> widths, double height)
    {
        var constraints = root.Field("Constraints") is { Items.Count: > 0 } ? List("Constraints") : [];
        int PlaceOf(string name) => constraints.FindIndex(x => x.Field("Type")?.Number == 2 && x.Field("Name")!.Text == name) is >= 0 and var at ? at + 1 : throw Refused($"the exposure of wind {pattern} on {name}, which is not a diaphragm of the model");
        if (widths.Any(x => ex[1].Items?.Exists(v => v.Number == PlaceOf(x.Diaphragm)) != true)) ListDiaphragms(ex, height);
        foreach (var x in widths)
        {
            var place = PlaceOf(x.Diaphragm);
            var i = ex[1].Items?.FindIndex(v => v.Number == place) ?? -1;
            if (i < 0) throw NoTemplate($"the height of the diaphragm {x.Diaphragm} (it has no joints)");
            foreach (var (list, value) in new[] { (2, x.Width), (3, x.X), (4, x.Y), (6, x.Depth), (10, x.Height) }) if (value is { } v) SetDouble(ex[list].Items![i], v);
        }
    }

    /// <summary>A user wind's forces in the exposure block's lists (W14c on P1's diaphragm D1): the diaphragm's place among the
    /// constraints, X and Y (lists 3 and 4), FX, FY and MZ (7 to 9). A diaphragm the record does not list yet
    /// is added first (<see cref="ListDiaphragms"/>).</summary>
    void PutUserWind(string pattern, List<Value> ex, IReadOnlyList<SdbUserWind> forces, double height)
    {
        var constraints = root.Field("Constraints") is { Items.Count: > 0 } ? List("Constraints") : [];
        var diaphragms = constraints.Select((x, i) => (Constraint: x, Place: i + 1)).Where(x => x.Constraint.Field("Type")?.Number == 2).ToList();
        int PlaceOf(string name) => diaphragms.FirstOrDefault(x => x.Constraint.Field("Name")!.Text == name) is { Place: > 0 } x ? x.Place : throw Refused($"the user wind of {pattern} on {name}, which is not a diaphragm of the model");
        if (forces.Any(x => ex[1].Items?.Exists(v => v.Number == PlaceOf(x.Diaphragm)) != true)) ListDiaphragms(ex, height);
        if (forces.FirstOrDefault(x => ex[1].Items?.Exists(v => v.Number == PlaceOf(x.Diaphragm)) != true) is { } empty) throw NoTemplate($"the height of the diaphragm {empty.Diaphragm} (it has no joints)");
        foreach (var x in forces)
        {
            var place = PlaceOf(x.Diaphragm);
            var i = ex[1].Items!.FindIndex(v => v.Number == place);
            if (i < 0) throw Refused($"the user wind of {pattern} on {x.Diaphragm}, which its record does not list");
            foreach (var (list, value) in new[] { (3, x.X), (4, x.Y), (7, x.Fx), (8, x.Fy), (9, x.Mz) }) SetDouble(ex[list].Items![i], value);
        }
    }
}
