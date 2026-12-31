using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using CsiProMax.Lateral;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>SAP2000 26.3's auto seismic loads as the rows of its own tables ("AUTO SEISMIC - ..."), both ways. Ehab's SAP2000
/// list, item S03 to S05: saves of 2026-12-22 (pc-captures/tonight/results/SAPSAVES26). Every auto seismic record keeps the
/// values of every code at once, so a code at its defaults is the same bytes with that code's number and word: S03 has 17
/// codes so (UBC97 Isolated among them), P1 (2026-12-14) the others. S04 and S05 moved one option each, against those
/// defaults, which is where <see cref="Places"/> comes from. A value no save moved has no place and is refused by name.</summary>
static class SdbSeismic
{
    /// <summary>One code: its table's name after "AUTO SEISMIC - ", the pattern's AutoLoad word, the record's number and
    /// word, and SAP2000's own row of the code at its defaults (without LoadPat).</summary>
    internal sealed record Code(string Table, string AutoLoad, int Number, string Word, string Row)
    {
        public Dictionary<string, string> Defaults { get; } = CsiTables.CsiTableText.Parse("TABLE:  \"X\"\n   LoadPat=X   " + Row + "\n")["X"][0]
            .Where(p => p.Key != "LoadPat").ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Where a field sits: the block, the byte, and its words by number (null for a decimal number).</summary>
    internal sealed record Place(string Field, string Block, int At, params (int Number, string Word)[] Words)
    {
        /// <summary>No SAP2000 save has moved it: its place comes from something else, and the save says it is not proven when it is given
        /// another value than the code's default (Ahmed 2026-12-23: build what has no save).</summary>
        public bool Guess { get; init; }
    }

    const string Start = "Dir=X   PercentEcc=0.05   PeriodCalc=\"Prog Calc\"   ";
    const string Ibc = Start + "CtAndX=\"0.028ft, 0.8\"   UserZ=No   R=8   Omega=3   Cd=5.5   I=1   AccOption=User   Ss=2.29   S1=0.869   TL=8   SiteClass=B   Fa=1   Fv=1";
    const string Is = Start + "Ct=0.035   UserZ=No   ZCode=0.36   SoilType=II   I=1   R=5";
    const string Nbcc = "Dir=X   PercentEcc=0.05   StructType=\"Steel MF\"   PeriodCalc=\"Prog Calc\"   UserZ=No   ";
    const string NtcEnd = "UserZ=No   AccOption=User   agOverg=0.1972   F0=2.4438   Tcs=0.3332   SpectrumType=\"Design Horizontal\"   SoilType=B   Topography=T1   hOverH=1   Tb=0.1522   Tc=0.4566   Td=9.3368   q=1   Lambda=0.85";

    internal static readonly Code[] Codes =
    [
        // S03 (2026-12-22): each code added at its form's defaults.
        new("UBC94", "UBC94", 1, "UBC94", Start + "Ct=0.035   UserZ=No   Rw=12   Z=0.4   S=1.2   I=1"),
        // SAP2000's own export of S03 left this code's row out; the fields are its table's (SapLoadTables), the values the form's.
        new("UBC97 ISOLATED", "UBC97I", 3, "UBC97I", "Dir=X   PercentEcc=0.05   UserZ=No   Ri=2   Bd=1.2   Kmax=1   Kmin=1   SoilType=SC   Z=0.4   Cvd=0.56   SourceType=B   SourceDist=15   Nv=1"),
        new("BOCA96", "BOCA 96", 4, "BOCA 96", Start + "Ct=0.035   UserZ=No   R=8   Aa=0.4   Av=0.4   S=1.5"),
        new("NBCC95", "NBCC95", 5, "NBCC95", "Dir=X   PercentEcc=0.05   StructType=\"Mom Frame\"   PeriodCalc=\"Prog Calc\"   UserZ=No   R=4   Za=4   Zv=4   VType=\"Based on Zv\"   I=1   F=1.3"),
        new("IBC2003", "IBC2003", 6, "IBC2003", Start + "Ct=0.035   UserZ=No   R=8   Omega=3   Cd=5.5   SeisGroup=I   SiteClass=C   Ss=1   S1=0.4   Fa=1   Fv=1.4"),
        new("NEHRP97", "NEHRP97", 7, "NEHRP97", Start + "Ct=0.035   UserZ=No   R=8   SeisGroup=I   SiteClass=C   Ss=1   S1=0.4   Fa=1   Fv=1.4"),
        new("CHINESE 2010", "CHINESE2010", 8, "CHINESE2010", Start + "UserZ=No   AlphaMax=0.16   SI=\"8 (0.20g)\"   DampRatio=0.05   Tg=0.4   PTDF=1   EnhanceFact=1"),
        new("AS 1170 2007", "AS1170 2007", 16, "AS1170 2007", Start + "kt=0.075   UserZ=No   SiteClass=C   ProbFact=1.3   HazFact=0.09   StPerFact=0.77   StDucFact=2"),
        new("NZS 1170 2004", "NZS1170 2004", 17, "NZS1170 2004", Start + "UserZ=No   SiteClass=C   Z=0.4   R=1.3   D=20   StPerFact=0.7   StDucFact=3   ConsTSite=No   ConsSStory=No"),
        new("ITALIAN NTC 2008", "ITALIAN NTC 2008", 21, "ITALIAN NTC 2008", Start + "Ct=0.085   " + NtcEnd),
        new("TSC 2007", "TSC 2007", 22, "TSC 2007", Start + "UserZ=No   ZCode=0.36   SeismicZone=\"Zone 1\"   SiteClass=Z2   A0=0.4   I=1   R=8"),
        new("KBC 2009", "KBC 2009", 23, "KBC 2009", Start + "CtAndX=\"0.085m, 0.75\"   UserZ=No   R=8   Omega=3   Cd=5.5   I=1   Ss=2.29   S1=0.869   SiteClass=SB   Fa=1   Fv=1"),
        new("DOMINICAN REPUBLIC R-001", "Dominican Republic R-001", 24, "Dominican Republic R-001", Start + "Ss=1.55   S1=0.75   Fa=1   Fv=1.3   UseCoeff=1"),
        new("ITALIAN NTC 2018", "ITALIAN NTC 2018", 29, "ITALIAN NTC 2018", Start + NtcEnd),
        new("TSC-2018", "TSC-2018", 30, "TSC-2018", Start + "CtAndX=\"0.10m, 0.75\"   UserZ=No   R=8   D=3   I=1   Ss=2.29   S1=0.869   TL=8   SiteClass=ZB   Fs=1   F1=1"),
        new("TCVN 9386-2012", "TCVN 9386-2012", 31, "TCVN 9386-2012", Start + "UserZ=No   Ag=0.4   GroundType=B   SoilFact=1.2   Tb=0.15   Tc=0.5   Td=2   LBFact=0.2   BehaveFact=2   CorrFact=1"),
        new("KDS 41 17 00-2019", "KDS 41 17 00-2019", 32, "KDS 41 17 00-2019", Start + "CtAndX=\"0.0466m, 0.9\"   UserZ=No   R=8   Omega=3   Cd=5.5   I=1   SeismicZone=I   SWave=Yes   S=2.29   SiteClass=S2   Fa=1   Fv=1"),
        // P1 (2026-12-14).
        new("UBC97", "UBC97", 2, "UBC97", Start + "Ct=0.035   UserZ=No   R=8.5   SoilType=SC   Z=0.4   Ca=0.4   Cv=0.56   SourceType=B   SourceDist=15   Na=1   Nv=1   I=1"),
        new("USER COEFFICIENT", "USER COEFF", 9, "USER COEFF", "Dir=X   PercentEcc=0.05   UserZ=No   C=0.1   K=1"),
        new("IS1893:2002", "IS1893 2002", 12, "IS1893 2002", Is),
        new("IBC2006", "IBC2006", 13, "IBC2006", Ibc),
        new("NBCC 2005", "NBCC2005", 14, "NBCC2005", Nbcc + "PGA=0.5   Sa02=1   Sa05=0.68   Sa1=0.34   Sa2=0.18   SiteClass=C   Fa=1   Fv=1   Ie=1   Mv=1   Rd=5   Ro=1.5"),
        new("EUROCODE8 2004", "EUROCODE8 2004", 15, "EUROCODE8 2004", Start + "UserZ=No   Country=\"CEN Default\"   Ag=0.4   SpecType=1   GroundType=B   SoilFact=1.2   Tb=0.15   Tc=0.5   Td=2   LBFact=0.2   BehaveFact=2   CorrFact=1"),
        new("IBC2009", "IBC2009", 18, "IBC2009", Ibc),
        new("NBCC 2010", "NBCC2010", 19, "NBCC2010", Nbcc + "PGA=0.5   Sa02=1   Sa05=0.68   Sa1=0.34   Sa2=0.18   Sa4=0.1   SiteClass=C   Fa=1   Fv=1   Ie=1   Mv=1   Rd=5   Ro=1.5"),
        new("IBC2012", "IBC2012", 20, "IBC2012", Ibc),
        new("NBCC 2015", "NBCC2015", 25, "NBCC2015", Nbcc + "PGA=0.5   Sa02=1   Sa05=0.68   Sa1=0.34   Sa2=0.18   Sa5=0.1   Sa10=0.1   SiteClass=C   F02=1   F05=1   F1=1   F2=1   F5=1   F10=1   Ie=1   Mv=1   Rd=5   Ro=1.5"),
        new("IS 1893:2016", "IS 1893-2016", 26, "IS 1893-2016", Is),
        new("ASCE 7-16", "ASCE 7-16", 27, "ASCE 7-16", Start + "CtAndX=\"0.028ft, 0.8\"   UserZ=No   R=8   Omega=3   Cd=5.5   I=1   Ss=2.29   S1=0.869   TL=8   SiteClass=B   Fa=0.9   Fv=0.8"),
        new("KBC 2016", "KBC 2016", 28, "KBC 2016", Start + "CtAndX=\"0.085m, 0.75\"   UserZ=No   R=8   Omega=3   Cd=5.5   I=1   SoilDepth=\">= 20 m\"   Ss=2.29   S1=0.869   SiteClass=SB   Fa=1   Fv=1"),
        new("NBCC 2020", "NBCC2020", 33, "NBCC2020", Nbcc + "Sa02=1   Sa05=0.68   Sa1=0.34   Sa2=0.18   Sa5=0.1   Sa10=0.1   Ie=1   Mv=1   Rd=5   Ro=1.5"),
        new("ASCE 7-22", "ASCE 7-22", 34, "ASCE 7-22", Start + "CtAndX=\"0.028ft, 0.8\"   UserZ=No   MethodType=\"Method 2\"   R=8   Omega=3   Cd=5.5   I=1   Sds=1.93   Sd1=1.45   S1=0.869   TL=1   SiteClass=DEFAULT"),
    ];

    /// <summary>The general block's places, the same for every code: S04 moved Dir on UBC97 (Y) and Chinese 2010 (Z), P20g on
    /// ASCE 7-22; the period on ASCE 7-16 (Approximate) and ASCE 7-22 (User, with its T); the elevation range on ASCE 7-16.</summary>
    static readonly Place[] General =
    [
        new("Dir", "2", 6, (1, "X"), (2, "Y"), (3, "Z")), new("PeriodCalc", "2", 10, (1, "Approximate"), (2, "Prog Calc"), (3, "User")), new("PercentEcc", "2", 63),
    ];

    /// <summary>Each code's own places, by its table's name.</summary>
    static readonly Dictionary<string, Place[]> Places = new(StringComparer.OrdinalIgnoreCase)
    {
        // S05 Q-UBC94Z: Z 0.35, user defined.
        ["UBC94"] = [new("Z", "2", 82)],
        // S05 Q-UBCS (soil SD, Z 0.3, Ct 0.03) and Q-UBCU (user Ca, Cv, Na and Nv).
        ["UBC97"] = [new("Ct", "2", 22), new("SoilType", "2", 118, (3, "SC"), (4, "SD")), new("Z", "2", 122), new("Ca", "2", 130), new("Cv", "2", 138), new("Na", "2", 162), new("Nv", "2", 170)],
        // S05 Q-IBCU: Fa 1.1 and Fv 1.5.
        ["IBC2003"] = [new("Fa", "IBC2003", 28), new("Fv", "IBC2003", 36)],
        // S05 Q-ISZ: a user Z of 0.2.
        ["IS1893:2002"] = [new("ZUser", "IBC2003", 168)],
        // S05 Q-NBCU: a user V of 0.3.
        // The structure type and its Ds, the zones and the factors stand in ETABS's order of the same code (type, Za, V's type, Zv, V, I, F, R, Ds:
        // EdbModel.SeismicSpecs), which SAP2000's own defaults fit one by one (1, 4, 1, 4, 0.2, 1, 1.3, 4 and 1).
        ["NBCC95"] = [new("VType", "NBCC95", 8, (1, "Based on Zv"), (2, "User")), new("V", "NBCC95", 16),
            new("StructType", "NBCC95", 0, (1, "Mom Frame"), (2, "Other")), new("Ds", "NBCC95", 48), new("I", "NBCC95", 24) { Guess = true }, new("F", "NBCC95", 32) { Guess = true }, new("R", "NBCC95", 40) { Guess = true }],
        // S05 Q-LL (latitude and longitude, with the Ss and S1 SAP2000 found there), Q-ZIP and Q-IBCS (site class D). TL, Fa, R,
        // Omega, Cd and I sit in the same run as ASCE 7-16's own block keeps them, which P20g moved one by one.
        ["IBC2012"] = [new("AccOption", "IBC2012", 6, (0, "Latitude/Longitude"), (1, "Zip Code"), (2, "User")), new("SiteClass", "IBC2012", 10, (2, "B"), (4, "D")),
            new("Latitude", "IBC2012", 18), new("Longitude", "IBC2012", 26), new("Ss", "IBC2012", 34), new("S1", "IBC2012", 42), new("TL", "IBC2012", 50), new("Fa", "IBC2012", 58), new("Fv", "IBC2012", 66),
            new("R", "IBC2012", 74), new("Omega", "IBC2012", 82), new("Cd", "IBC2012", 90), new("I", "IBC2012", 98)],
        // SetAutoSeismicAsce716's places (D04, P1, x005, x006).
        ["ASCE 7-16"] = [new("SiteClass", "ASCE716", 0, (2, "B"), (4, "D")), new("CtAndX", "ASCE716", 4, (0, "0.028ft, 0.8"), (1, "0.016ft, 0.9")), new("Ss", "ASCE716", 8), new("S1", "ASCE716", 16),
            new("TL", "ASCE716", 24), new("Fa", "ASCE716", 32), new("Fv", "ASCE716", 40), new("R", "ASCE716", 48), new("Omega", "ASCE716", 56), new("Cd", "ASCE716", 64), new("I", "ASCE716", 72)],
        // SetAutoSeismic722's places (P20g); S05 Q-22M1: Method 1 with a response spectrum function, by its place in the functions.
        ["ASCE 7-22"] = [new("MethodType", "ASCE716", 80, (1, "Method 1"), (2, "Method 2")), new("R", "ASCE716", 48), new("Omega", "ASCE716", 56), new("Cd", "ASCE716", 64), new("I", "ASCE716", 72),
            new("Sds", "ASCE716", 88), new("Sd1", "ASCE716", 96), new("S1", "ASCE716", 104), new("TL", "ASCE716", 112), new("SiteClass", "ASCE716", 120, (1, "DEFAULT"), (7, "D"))],
    };

    internal static IEnumerable<Place> PlacesOf(Code c) => General.Where(p => c.Defaults.ContainsKey(p.Field)).Concat(Places.GetValueOrDefault(c.Table) ?? []);

    static string Norm(string s) => new(s.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    /// <summary>A code by its table's name or its AutoLoad word ("BOCA96", "BOCA 96", "UBC97I", "AUTO SEISMIC - UBC94").</summary>
    internal static Code? Find(string name)
    {
        var n = Norm(name.StartsWith("AUTO SEISMIC - ", StringComparison.OrdinalIgnoreCase) ? name[15..] : name);
        return Codes.FirstOrDefault(c => Norm(c.Table) == n || Norm(c.AutoLoad) == n);
    }

    internal static string TableOf(Code c) => "AUTO SEISMIC - " + c.Table;

    internal static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase)
        || double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out var y) && Math.Abs(x - y) <= 1e-9 * Math.Max(1, Math.Abs(x));

    /// <summary>One of the record's blocks as one array: the general block is its fields 2 to 7 (SdbEdits.PutSeismicBlock).</summary>
    internal static byte[]? Block(List<Value> f, string name) => name switch
    {
        "2" => f[2].Kind == Kind.Raw && f[2].Bytes.Length == 71 && f[7].Kind == Kind.Raw ? [.. f[2].Bytes, .. new byte[7], .. f[7].Bytes] : null,
        "10" => f[15].Bytes,
        // User Loads' own block (X7, 2026-12-22): 51 zero bytes in every other code's record.
        "User" => f.FirstOrDefault(v => v.Name == "User")?.Items is { Count: 9 } u && NoUserLoads(u) ? [.. new byte[11], .. u[8].Bytes] : null,
        _ => f.FirstOrDefault(v => v.Name == name)?.Items is [{ Kind: Kind.Raw } raw] ? raw.Bytes : null,
    };

    /// <summary>User Loads' block with no loads: its seven lists are empty, or hold one zero each once a diaphragm of the model was deleted
    /// (DGD, 2026-12-23: SAP2000 leaves that in every auto seismic load, whatever its code).</summary>
    internal static bool NoUserLoads(List<Value> u) => u[0].Number == 0 && u[8].Kind == Kind.Raw
        && u.Skip(1).Take(7).All(l => l.Items is null || l.Items is [var one] && (one.Kind == Kind.Double ? one.Double == 0 : one.Number == 0));

    /// <summary>A record's row in SAP2000's own words, or null when a byte of it is one no save explains (the reader then
    /// names the load instead of showing half of it).</summary>
    internal static (Code Code, List<(string Field, string Value)> Row)? Read(Value record, Func<int, string?> function)
    {
        if (record.Items is not { Count: 19 } f || Codes.FirstOrDefault(c => c.Number == f[0].Number) is not { } code) return null;
        var blocks = new Dictionary<string, byte[]>();
        foreach (var (name, hex) in SdbEdits.SeismicTemplate(code.Table))
        {
            if (Block(f, name) is not { } b || b.Length != hex.Length) return null;
            blocks[name] = b;
        }
        var known = blocks.ToDictionary(b => b.Key, _ => new HashSet<int>());
        void Know(string block, int at, int count) { for (var i = 0; i < count; i++) known[block].Add(at + i); }
        // The two bytes before the record's number are 1 in every save; the number, the user period, the elevation range and its flag.
        Know("2", 2, 4); Know("2", 30, 8); Know("2", 46, 17);
        var row = new Dictionary<string, string>(code.Defaults, StringComparer.OrdinalIgnoreCase);
        static string N(double v) => v.ToString("R", CultureInfo.InvariantCulture);
        foreach (var p in PlacesOf(code))
        {
            var b = blocks[p.Block];
            if (p.Words.Length > 0)
            {
                if (p.Words.FirstOrDefault(w => w.Number == BitConverter.ToInt32(b, p.At)).Word is not { } word) return null;
                row[p.Field] = word; Know(p.Block, p.At, 4);
            }
            else { row[p.Field] = N(BitConverter.ToDouble(b, p.At)); Know(p.Block, p.At, 8); }
        }
        var g = blocks["2"];
        // What a choice leaves out of the row, as SAP2000's own export does (S04, S05).
        switch (code.Table)
        {
            case "UBC94":
                if (BitConverter.ToInt32(g, 78) is not (1 or 2)) return null;
                Know("2", 78, 4); break;
            case "UBC97":
                foreach (var (at, fields) in new[] { (114, new[] { "SoilType", "Z" }), (146, ["SourceType", "SourceDist"]) })
                {
                    var how = BitConverter.ToInt32(g, at);
                    if (how is not (1 or 2)) return null;
                    if (how == 2) foreach (var x in fields) row.Remove(x);
                    Know("2", at, 4);
                }
                break;
            case "IS1893:2002":
                var z = BitConverter.ToInt32(blocks["IBC2003"], 164);
                if (z is not (1 or 2)) return null;
                row.Remove(z == 1 ? "ZUser" : "ZCode"); Know("IBC2003", 164, 4); break;
            case "NBCC95": if (row["VType"] != "User") row.Remove("V"); if (row["StructType"] == "Mom Frame") row.Remove("Ds"); break;
            case "IBC2012":
                var ibc = blocks["IBC2012"];
                if (ibc[0] != 5) return null;
                var by = row["AccOption"];
                if (by == "Zip Code") row["ZipCode"] = Encoding.ASCII.GetString(ibc, 1, 5);
                if (by != "Latitude/Longitude") { row.Remove("Latitude"); row.Remove("Longitude"); }
                Know("IBC2012", 1, 5); break;
            case "ASCE 7-22":
                if (row["MethodType"] == "Method 1")
                {
                    if (function(BitConverter.ToInt32(blocks["ASCE716"], 84)) is not { } fn) return null;
                    row["RSFunc"] = fn;
                    foreach (var x in new[] { "Sd1", "TL", "SiteClass" }) row.Remove(x);
                    Know("ASCE716", 84, 4);
                }
                break;
        }
        if (g[46] is not (0 or 1)) return null;
        if (g[46] == 1) { row["UserZ"] = "Yes"; row["MaxZ"] = N(BitConverter.ToDouble(g, 47)); row["MinZ"] = N(BitConverter.ToDouble(g, 55)); }
        if (row.GetValueOrDefault("PeriodCalc") == "User") row["UserT"] = N(BitConverter.ToDouble(g, 30));
        foreach (var (name, saved) in SdbEdits.SeismicTemplate(code.Table))
            for (var i = 0; i < saved.Length; i++) if (blocks[name][i] != saved[i] && !known[name].Contains(i)) return null;
        // SAP2000's order of the fields: the default row's, each extra field behind the one it goes with.
        var order = new List<string>();
        foreach (var key in code.Defaults.Keys)
        {
            order.Add(key);
            if (key == "PeriodCalc" && !code.Defaults.ContainsKey("Ct") && !code.Defaults.ContainsKey("CtAndX") && !code.Defaults.ContainsKey("kt") || key is "Ct" or "CtAndX" or "kt") order.Add("UserT");
            if (key == "PeriodCalc" && code.Table == "NBCC95") order.Insert(order.IndexOf("PeriodCalc") + 1, "Ds");
            if (key == "UserZ") order.AddRange(["MaxZ", "MinZ"]);
            if (key == "ZCode") order.Add("ZUser");
            if (key == "VType") order.Add("V");
            if (key == "AccOption") order.AddRange(["Latitude", "Longitude", "ZipCode"]);
            if (key == "MethodType") order.Add("RSFunc");
        }
        return (code, order.Where(row.ContainsKey).Select(k => (k, row[k])).ToList());
    }

    internal const string UserTable = "AUTO SEISMIC - USER LOADS", UserWord = "USER LOADS";
    const int UserNumber = 10, AtCentreOfMass = 140;

    /// <summary>A User Loads record (X7 and X7b of P1, 2026-12-22): the forces on each diaphragm, at its centre of mass with an
    /// eccentricity (byte 140 of ASCE 7-16's block 1) or at a point; null when the record is another code's or a byte of it is one
    /// no save explains.</summary>
    internal static List<List<(string Field, string Value)>>? ReadUserLoads(Value record, Func<int, string?> diaphragm)
    {
        if (record.Items is not { Count: 19 } f || f[0].Number != UserNumber || f.FirstOrDefault(v => v.Name == "User")?.Items is not { Count: 9 } u) return null;
        foreach (var (name, saved) in SdbEdits.SeismicTemplate("User Loads"))
        {
            if (name == "User") continue;
            if (Block(f, name) is not { } b || b.Length != saved.Length) return null;
            for (var i = 0; i < saved.Length; i++)
                if (b[i] != saved[i] && !(name == "2" && (i is >= 2 and < 6 or >= 47 and < 71) || name == "ASCE716" && i == AtCentreOfMass && b[i] <= 1)) return null;
        }
        var count = (int)u[0].Number;
        if (!NoUserLoads(u) && (new[] { 1, 2, 3, 5, 6, 7 }.Any(k => (u[k].Items?.Count ?? 0) != count) || u[4].Items is not null) || u[8].Bytes.Any(x => x != 0)) return null;
        static string N(double v) => v.ToString("R", CultureInfo.InvariantCulture);
        var mass = Block(f, "ASCE716")![AtCentreOfMass] == 1;
        var rows = new List<List<(string, string)>>();
        for (var i = 0; i < count; i++)
        {
            if (diaphragm((int)u[1].Items![i].Number) is not { } name) return null;
            string At(int k) => N(u[k].Items![i].Double);
            List<(string, string)> row = [("Diaphragm", name), ("AppPoint", mass ? "CM" : "User")];
            if (mass) row.Add(("AddEcc", N(BitConverter.ToDouble(Block(f, "2")!, 63))));
            row.AddRange([("FX", At(5)), ("FY", At(6)), ("MZ", At(7))]);
            if (!mass) row.AddRange([("X", At(2)), ("Y", At(3))]);
            rows.Add(row);
        }
        return rows;
    }

    /// <summary>The bytes of a row, by block, from the code's defaults; each value no save has a place for is named in
    /// <paramref name="why"/>. <paramref name="function"/> gives a response spectrum function's 1-based place, 0 for none.</summary>
    internal static Dictionary<string, byte[]> Write(Code code, IReadOnlyDictionary<string, string> given, Func<string, int> function, List<string> why, List<string>? guessed = null)
    {
        var blocks = SdbEdits.SeismicTemplate(code.Table).ToDictionary(b => b.Block, b => (byte[])b.Bytes.Clone());
        var row = given.Where(p => p.Key is not ("LoadPat" or "TUsed" or "CoeffUsed" or "WeightUsed" or "BaseShear" or "FtUsed" or "VeOverWUsed" or "EccOverride" or "Smax" or "Tmax") && p.Value.Length > 0)
            .ToDictionary(p => p.Key, p => p.Value.Trim(), StringComparer.OrdinalIgnoreCase);
        string Get(string key) => row.GetValueOrDefault(key) ?? code.Defaults.GetValueOrDefault(key) ?? "";
        double? Num(string key) => double.TryParse(Get(key), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;
        void Int(string block, int at, int v) => BinaryPrimitives.WriteInt32LittleEndian(blocks[block].AsSpan(at), v);
        void Double(string block, int at, double v) => BinaryPrimitives.WriteDoubleLittleEndian(blocks[block].AsSpan(at), v);
        double Table(Func<double> look, string key) { try { return look(); } catch (ArgumentException ex) { why.Add($"{key}: {ex.Message}"); return 0; } }
        void Out(string key, double v) => row[key] = v.ToString("R", CultureInfo.InvariantCulture);
        var done = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "UserZ", "MaxZ", "MinZ", "UserT" };

        // SAP2000's form works these out, and S03's came from its table import, which did not (KDS: S 2.29 where the form shows
        // 0.22 for zone I): never written unless given, so a pattern is not left with the import's value unseen.
        foreach (var k in code.Table switch { "KDS 41 17 00-2019" => ["S", "Fa", "Fv"], "TSC-2018" => ["Fs", "F1"], "ITALIAN NTC 2018" or "ITALIAN NTC 2008" => ["Td"], _ => Array.Empty<string>() })
            if (!row.ContainsKey(k)) why.Add($"{k} not given (SAP2000's form works it out; open the pattern's Modify Lateral Load form)");

        // What a choice brings with it.
        switch (code.Table)
        {
            case "UBC94":
                // SAP2000 kept 0.4 as the zone's own and 0.35 as the user's; any Z but 0.4 is written as the user's.
                Int("2", 78, Num("Z") is 0.4 ? 1 : 2); break;
            case "UBC97":
            {
                // Per code with a soil type or a zone (or neither Ca nor Cv given), else the user's Ca and Cv; the same for Na and Nv.
                var user = !row.ContainsKey("SoilType") && !row.ContainsKey("Z") && (row.ContainsKey("Ca") || row.ContainsKey("Cv"));
                var near = !row.ContainsKey("SourceType") && !row.ContainsKey("SourceDist") && (row.ContainsKey("Na") || row.ContainsKey("Nv"));
                Int("2", 114, user ? 2 : 1); Int("2", 146, near ? 2 : 1);
                if (!near) foreach (var k in new[] { "Na", "Nv" }) if (!Same(Get(k), code.Defaults[k])) why.Add($"{k} {Get(k)} with a source type and distance (the saves had 1)");
                if (!user && Num("Z") is { } z)
                {
                    // UBC 97 Tables 16-Q and 16-R, as SAP2000 worked them out for SC at 0.4 (P1) and SD at 0.3 (S05).
                    double ca = Table(() => LateralLoads.UbcCa(Get("SoilType"), z), "Ca") * (z >= 0.4 ? Num("Na") ?? 1 : 1), cv = Table(() => LateralLoads.UbcCv(Get("SoilType"), z), "Cv") * (z >= 0.4 ? Num("Nv") ?? 1 : 1);
                    foreach (var (k, v) in new[] { ("Ca", ca), ("Cv", cv) })
                        if (row.TryGetValue(k, out var g) && !(double.TryParse(g, NumberStyles.Float, CultureInfo.InvariantCulture, out var gv) && Math.Abs(gv - v) <= 1e-4)) why.Add($"{k} {g} with soil {Get("SoilType")} and Z {Get("Z")} (the code gives {v:0.####}; leave SoilType and Z out for a user defined {k})");
                        else if (!row.ContainsKey(k)) Out(k, v);
                }
                break;
            }
            case "IS1893:2002":
                Int("IBC2003", 164, row.ContainsKey("ZUser") ? 2 : 1);
                if (row.ContainsKey("ZUser")) done.Add("ZCode"); else done.Add("ZUser");
                break;
            case "NBCC95":
                if (Get("VType") == "User") { if (Num("V") is null) why.Add("V (a user V needs it)"); } else { row.Remove("V"); done.Add("V"); }
                // SAP2000 keeps no Ds with a moment frame (S05).
                if (Same(Get("StructType"), "Mom Frame")) { row.Remove("Ds"); done.Add("Ds"); } else if (Num("Ds") is null) why.Add("Ds (the structure type Other needs it)");
                break;
            case "IBC2012" or "ASCE 7-16":
            {
                if (code.Table == "IBC2012")
                {
                    var by = Get("AccOption");
                    if (by != "User" && (!row.ContainsKey("Ss") || !row.ContainsKey("S1"))) why.Add($"Ss and S1 by {by} (SAP2000 looks them up; give the values it shows)");
                    if (by == "Latitude/Longitude" && (Num("Latitude") is null || Num("Longitude") is null)) why.Add("Latitude and Longitude (the choice needs both)");
                    if (by != "Latitude/Longitude") { foreach (var k in new[] { "Latitude", "Longitude" }) { row.Remove(k); done.Add(k); } }
                    if (by == "Zip Code")
                    {
                        if (Get("ZipCode") is { Length: 5 } zip && zip.All(char.IsAsciiDigit)) Encoding.ASCII.GetBytes(zip).CopyTo(blocks["IBC2012"], 1); else why.Add($"ZipCode {Get("ZipCode")} (five digits)");
                    }
                    done.Add("ZipCode");
                }
                // Fa and Fv left out: the site class's, as SAP2000's form works them out.
                var edition = code.Table == "IBC2012" ? "IBC 2012" : "ASCE 7-16";
                var moved = new[] { "SiteClass", "Ss", "S1" }.Any(k => !Same(Get(k), code.Defaults[k]));
                if (moved && !row.ContainsKey("Fa") && Num("Ss") is { } ss) Out("Fa", Table(() => SiteCoefficients.Fa(edition, Get("SiteClass"), ss), "Fa"));
                if (moved && !row.ContainsKey("Fv") && Num("S1") is { } s1) Out("Fv", Table(() => SiteCoefficients.Fv(edition, Get("SiteClass"), s1), "Fv"));
                break;
            }
            case "ASCE 7-22":
                if (Get("MethodType") == "Method 1")
                {
                    var at = row.TryGetValue("RSFunc", out var fn) ? function(fn) : 0;
                    if (at > 0) Int("ASCE716", 84, at); else why.Add($"RSFunc {Get("RSFunc")} (Method 1 needs a response spectrum function of the model)");
                    foreach (var k in new[] { "Sd1", "TL", "SiteClass" }) if (row.TryGetValue(k, out var v) && !Same(v, code.Defaults[k])) why.Add($"{k} {v} (Method 1 has none)");
                }
                else if (row.ContainsKey("RSFunc")) why.Add($"RSFunc {Get("RSFunc")} (Method 1's only)");
                done.Add("RSFunc"); break;
        }
        foreach (var p in PlacesOf(code))
        {
            if (!done.Add(p.Field)) continue;
            var v = Get(p.Field);
            if (v.Length == 0) continue;
            if (p.Guess && !(code.Defaults.TryGetValue(p.Field, out var usual) && Same(v, usual))) guessed?.Add($"{p.Field} {v}");
            if (p.Field == "Dir" && v == "Z" && code.Table != "CHINESE 2010") { why.Add("Dir Z (Chinese 2010 only)"); continue; }
            if (p.Words.Length > 0)
            {
                var word = p.Words.FirstOrDefault(w => Same(w.Word, v));
                if (word.Word is null) why.Add($"{p.Field} {v} (the saves had {string.Join(" and ", p.Words.Select(w => w.Word))})"); else Int(p.Block, p.At, word.Number);
            }
            else if (Num(p.Field) is { } d) Double(p.Block, p.At, d);
            else why.Add($"{p.Field} {v} (not a number)");
        }
        foreach (var (k, v) in row)
            if (!done.Contains(k) && !(code.Defaults.TryGetValue(k, out var d) && Same(v, d))) why.Add($"{k} {v} ({(d is null ? "the code's own row has no such field in the saves" : "the saves had " + d)})");
        if (Get("PeriodCalc") == "User") { if (Num("UserT") is > 0 and { } t) Double("2", 30, t); else why.Add($"UserT {Get("UserT")} (a User period needs it)"); }
        if (Get("UserZ").Equals("Yes", StringComparison.OrdinalIgnoreCase))
        {
            if (Num("MaxZ") is { } max && Num("MinZ") is { } min && max > min) { blocks["2"][46] = 1; Double("2", 47, max); Double("2", 55, min); }
            else why.Add($"UserZ with MaxZ {Get("MaxZ")} and MinZ {Get("MinZ")} (the top above the bottom)");
        }
        return blocks;
    }
}

public sealed partial class SdbEdits
{
    /// <summary>The bytes of a code's record at SAP2000's defaults, by block: P1's own record of the code, and for the codes of
    /// S03 UBC97's, which S03 showed equal for all of them.</summary>
    internal static IEnumerable<(string Block, byte[] Bytes)> SeismicTemplate(string table) =>
        table == "ASCE 7-16" ? Asce716Record.Select(b => (b.Field, Convert.FromHexString(b.Hex)))
        : (SeismicSaved.FirstOrDefault(s => s.Key.Equals(table, StringComparison.OrdinalIgnoreCase)).Value is { Fields: { } own } ? own : SeismicSaved["UBC97"].Fields).Select(b => (b.Item1, Convert.FromHexString(b.Item3!)));

    /// <summary>Gives a Quake pattern the auto seismic load of a row of SAP2000's own "AUTO SEISMIC - ..." table (SdbSeismic): a
    /// field left out keeps the code's default, and a value no save has shown a place for is refused by name.
    /// <paramref name="eccentricities"/>: the pattern's rows of "AUTO SEISMIC ECCENTRICITY OVERRIDES" (S04 Q-ECC).</summary>
    public void SetAutoSeismicRow(string pattern, string code, IReadOnlyDictionary<string, string> row, IReadOnlyList<(string Diaphragm, double Eccen)>? eccentricities = null)
    {
        Unlocked();
        var c = SdbSeismic.Find(code) ?? throw Refused($"an auto seismic load of the code {code} on {pattern}; no SAP2000 26.3 save shows its record");
        var p = List("LoadPatterns").FirstOrDefault(x => x.Field("Name")?.Text == pattern) ?? throw new InvalidDataException($"The model has no load pattern {pattern}.");
        if (!Is(p, "LOADPATTERNARRAY", 3) || p.Field("DesignType")!.Number != 5) throw Refused($"an auto seismic load on {pattern}, which is not a Quake pattern");
        if (p.Items is not { Count: > 5 } pf || pf[5].Kind != Kind.Double || pf[5].Bytes.Length != 8) throw NoTemplate($"load pattern {pattern}'s auto load field");
        var why = new List<string>();
        var functions = List("Functions");
        var guessed = new List<string>();
        var blocks = SdbSeismic.Write(c, row, n => functions.FindIndex(f => f.Field("Name")?.Text == n && f.Field("Type")?.Number == 1) + 1, why, guessed);
        if (why.Count > 0) throw Refused($"the {c.AutoLoad} auto seismic load on {pattern} with {string.Join(", ", why)}");
        if (guessed.Count > 0) NotProven($"the {c.AutoLoad} auto seismic load on {pattern}: {string.Join(", ", guessed)}");
        if (blocks["2"][46] == 0)
        {
            var points = List("Points");
            if (points.Count == 0) throw NoTemplate("the model's top and bottom (it has no joints)");
            var zs = points.Select(j => (j.Field("Z") ?? throw NoTemplate("a joint's Z")).Double).ToList();
            BinaryPrimitives.WriteDoubleLittleEndian(blocks["2"].AsSpan(47), zs.Max());
            BinaryPrimitives.WriteDoubleLittleEndian(blocks["2"].AsSpan(55), zs.Min());
        }
        var record = Blank("AutoSeismic", 8);
        var fields = record.Items!;
        if (fields.Count != 19 || fields[0].Kind != Kind.Int32 || fields[1].Kind != Kind.Text) throw NoTemplate("the auto seismic record's layout as the saves showed it");
        fields[0].Number = c.Number;
        SetText(fields[1], c.Word);
        foreach (var (name, bytes) in blocks)
            if (AutoSeismicParts.TryGetValue(name, out var cls))
            {
                var at = fields.FindIndex(v => v.Name == name);
                if (at < 0) throw NoTemplate($"the auto seismic record's field {name}");
                fields[at] = new Value { Kind = Kind.Record, Name = name, Class = cls, Format = 1, Items = [new Value { Kind = Kind.Raw, Bytes = bytes }] };
            }
            else PutSeismicBlock(fields, name, bytes);
        PutEccentricities(pattern, fields, eccentricities ?? []);
        PutAutoLoad(pattern, pf, record, wind: false);
    }

    /// <summary>Gives a Quake pattern SAP2000's User Loads with a force on each diaphragm named (X7 and X7b of P1, 2026-12-22): at
    /// the centre of mass with an eccentricity (<paramref name="eccentricity"/>), or each at a point of its own when that is null.</summary>
    public void SetUserSeismicLoads(string pattern, IReadOnlyList<SdbUserWind> forces, double? eccentricity)
    {
        var constraints = root.Field("Constraints") is { Items.Count: > 0 } ? List("Constraints") : [];
        var places = forces.Select(x => constraints.FindIndex(c => c.Field("Name")!.Text == x.Diaphragm && c.Field("Type")?.Number == 2) is var at and >= 0 ? at + 1
            : throw Refused($"the user seismic load of {pattern} on {x.Diaphragm}, which is not a diaphragm of the model")).ToList();
        if (places.Distinct().Count() != places.Count) throw Refused($"the user seismic load of {pattern} with two loads on one diaphragm");
        SetAutoSeismicSaved(pattern, "User Loads", eccentricity, f =>
        {
            if (forces.Count == 0) return;
            var at = f.FindIndex(v => v.Name == "User");
            var user = new Value { Kind = Kind.Record, Name = "User", Class = "UserSeismicLoads", Format = 1, Items = Blank("UserSeismicLoads", 1).Items };
            var u = user.Items!;
            u[0].Number = forces.Count;
            u[1].Items = places.Select(p => new Value { Kind = Kind.Int32, Number = p }).ToList(); u[1].Rows = 1; u[1].Columns = places.Count;
            foreach (var (k, of) in new (int, Func<SdbUserWind, double>)[] { (2, x => eccentricity is null ? x.X : 0), (3, x => eccentricity is null ? x.Y : 0), (5, x => x.Fx), (6, x => x.Fy), (7, x => x.Mz) })
                SetDoubles(u[k], forces.Select(of).ToList());
            f[at] = user;
            f.First(x => x.Name == "ASCE716").Items![0].Bytes[140] = (byte)(eccentricity is null ? 0 : 1);
        });
    }

    /// <summary>The eccentricity overrides. S04's model had one diaphragm: every load keeps a value for it, 0 without an override,
    /// and Q-ECC the number of overrides (1), the diaphragm's place (1) and its 0.5. Three diaphragms with an override each hold 3,
    /// their three places and values (Q11, 2026-12-31). With an override on some only, no save tells a value for each diaphragm from a
    /// value for each override, so an override is written only where every diaphragm has one.</summary>
    void PutEccentricities(string pattern, List<Value> f, IReadOnlyList<(string Diaphragm, double Eccen)> rows)
    {
        var constraints = root.Field("Constraints") is { Items.Count: > 0 } ? List("Constraints") : [];
        var diaphragms = constraints.Where(c => c.Field("Type")?.Number == 2).ToList();
        Value Field(string name) => f.FirstOrDefault(v => v.Name == name) ?? throw NoTemplate($"the auto seismic record's {name}");
        if (rows.Count == 0)
        {
            if (diaphragms.Count > 0) SetDoubles(Field("EccValues"), diaphragms.Select(_ => 0.0).ToList());
            return;
        }
        foreach (var (name, _) in rows)
            if (!diaphragms.Any(c => c.Field("Name")!.Text == name)) throw Refused($"the eccentricity override of {pattern} on {name}, which is not a diaphragm of the model");
        if (diaphragms.Any(c => rows.Count(r => r.Diaphragm == c.Field("Name")!.Text) != 1) || constraints.Take(diaphragms.Count).Any(c => c.Field("Type")?.Number != 2))
            throw Refused($"the eccentricity override of {pattern} on {string.Join(" and ", rows.Select(r => r.Diaphragm))} only: a save with more than one diaphragm, or one behind another constraint, is missing");
        Field("EccOverrides").Number = diaphragms.Count;
        var on = Field("EccDiaphragms");
        on.Items = diaphragms.Select((_, i) => new Value { Kind = Kind.Int32, Number = i + 1 }).ToList(); on.Rows = 1; on.Columns = diaphragms.Count;
        SetDoubles(Field("EccValues"), diaphragms.Select(c => rows.First(r => r.Diaphragm == c.Field("Name")!.Text).Eccen).ToList());
    }

    /// <summary>The table of a response spectrum case's own diaphragm eccentricities.</summary>
    public const string SpectrumOverrides = "CASE - RESPONSE SPECTRUM 6 - ECCENTRICITY OVERRIDES";

    /// <summary>A response spectrum case's Override Eccentricities, as SAP2000 26.3 saved F7's RS-NRC (Ahmed's PC, 2026-12-22): in
    /// the case's settings block the number of them (byte 63, as an auto seismic load's, Q11), the diaphragm's place among the constraints and its 0.5; a case with none has
    /// the block without them. With more than one diaphragm, or one behind another constraint, the save does not tell the
    /// places, so an override is written only where every diaphragm has one, as an auto seismic load's.</summary>
    public void SetSpectrumOverrides(string name, IReadOnlyList<(string Diaphragm, double Eccen)> rows)
    {
        Unlocked();
        var c = List("LoadCases").FirstOrDefault(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no load case {name}.");
        var block = c.Field("HystereticDamping")?.Items is { Count: > 0 } h && h[0] is { Kind: Kind.Raw, Bytes.Length: 142 } b ? b : throw Refused($"the eccentricity overrides of {name}, whose settings are not as the save showed");
        if (rows.Count > 0)
        {
            var constraints = root.Field("Constraints") is { Items.Count: > 0 } ? List("Constraints") : [];
            var diaphragms = constraints.Where(x => x.Field("Type")?.Number == 2).ToList();
            foreach (var (on, _) in rows)
                if (!diaphragms.Any(x => x.Field("Name")!.Text == on)) throw Refused($"the eccentricity override of {name} on {on}, which is not a diaphragm of the model");
            if (diaphragms.Any(x => rows.Count(r => r.Diaphragm == x.Field("Name")!.Text) != 1) || constraints.Take(diaphragms.Count).Any(x => x.Field("Type")?.Number != 2))
                throw Refused($"the eccentricity override of {name} on {string.Join(" and ", rows.Select(r => r.Diaphragm))} only: a save with more than one diaphragm, or one behind another constraint, is missing");
            rows = [.. diaphragms.Select(x => rows.First(r => r.Diaphragm == x.Field("Name")!.Text))];
        }
        block.Bytes = (byte[])block.Bytes.Clone();
        block.Bytes[63] = (byte)rows.Count;
        Value List6(string list, int at, Func<int, Value> item) => new() { Kind = Kind.List, Name = list, Number = at, Rows = 1, Columns = rows.Count, Items = [.. Enumerable.Range(0, rows.Count).Select(item)] };
        Value Double6(double v) { var d = new Value { Kind = Kind.Double, Bytes = new byte[8] }; SetDouble(d, v); return d; }
        block.Items = rows.Count == 0 ? null : [List6("EccDiaphragms", 68, i => new Value { Kind = Kind.Int32, Number = i + 1 }), List6("EccValues", 69, i => Double6(rows[i].Eccen))];
    }
}
