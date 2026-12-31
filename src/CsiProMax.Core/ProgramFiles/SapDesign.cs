using CsiProMax.CsiTables;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// SAP2000's design codes with the items of their preferences and overwrites, and where each item is in the model file
/// (Ahmed 2026-12-24: design settings of every code; build from the nearest evidence, said not proven).
///
/// What each code has is SAP2000 26.3's own table field list (Seeds/design-sap2000.txt). Where an item is comes from three saves:
/// - sap-vars v150 to v204 and w006 to w012: one code of each design (AISC 360-16, ACI 318-19, AA 2015, AISI-16);
/// - Model-B, a real model under AISC 360-10, ACI 318-14 and AISI-ASD96: its export gives the same values at the same places;
/// - ETABS 23.2's saves OW00 to OW19: every code keeps an item at the same place, a code change writes the code's name alone,
///   and a user's overwrite is kept with its sign turned (a choice as minus its number in the code's own list).
/// So an item of another code goes where the learnt code keeps the item of that name. Factors are not so: the file keeps a run
/// of its own for each code or family (ETABS's LRFD 93 and BS 8110 factors are proven to be), so a code's factors go only
/// to the run whose values are that code's own defaults in the order of its table (<see cref="FactorRuns"/>).
/// SAP2000's own saves of the same day, every item of the 58 codes it takes given a value of its own (PC script DS), then showed where each
/// code keeps each item: Seeds/design-places-sap2000.txt, which goes before the rules above. An item no save shows is refused by name.
/// </summary>
public static class SapDesign
{
    /// <summary>An item of a code: its table field, and its words in SAP2000's order (their numbers count from 1).</summary>
    public sealed record Item(string Name, string[] Words);

    /// <summary>Where an item is: the raw block of its record, the byte, and D a number, U a number whose sign says nothing (it can be below 0), I a whole number, W a word of the item's list, S a section, B a bar (its place in the model's list of rebar sizes).</summary>
    public readonly record struct Place(int Block, int At, char Type);

    /// <summary>The design kinds: SAP2000's word in the table names, the record of the preferences, its format and length, and the overwrites' list.</summary>
    public static readonly (string Kind, string Record, int Format, int Length, string Overwrites)[] Kinds =
        [("Steel", "SteelPreferences", 10, 1206, "SteelOverwrites"), ("Concrete", "ConcretePreferences", 17, 1093, "ConcreteOverwrites"), ("Aluminum", "AluminumPreferences", 5, 461, "AluminumOverwrites"), ("Cold Formed", "ColdFormedPreferences", 4, 481, "ColdFormedOverwrites"), ("Concrete Shell", "ConcreteShellPreferences", 0, 0, "")];

    static readonly Lazy<Dictionary<(string Kind, char Part, string Code), Item[]>> All = new(() =>
    {
        using var stream = typeof(SapDesign).Assembly.GetManifestResourceStream("design-sap2000.txt") ?? throw new InvalidOperationException("The design list design-sap2000.txt is missing.");
        using var reader = new StreamReader(stream);
        var all = new Dictionary<(string, char, string), Item[]>();
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var p = line.Split('|');
            all[(p[0], p[1][0], p[2])] = p.Skip(3).Select(x => x.IndexOf('=') is > 0 and var e ? new Item(x[..e], x[(e + 1)..].Split(';')) : new Item(x, [])).ToArray();
        }
        return all;
    });

    static IEnumerable<string[]> Lines(string seed)
    {
        using var stream = typeof(SapDesign).Assembly.GetManifestResourceStream(seed) ?? throw new InvalidOperationException($"The design list {seed} is missing.");
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line) if (line.Length > 0 && line[0] != '#') yield return line.Split('|');
    }

    /// <summary>What SAP2000's saves of each code show (Seeds/design-places-sap2000.txt says what a line is).</summary>
    sealed class Seen
    {
        public readonly Dictionary<(string Kind, char Part, string Code, string Item), Place> Of = new(Folded);
        public readonly Dictionary<(string Kind, char Part, string Code, string Item), Place> Everywhere = new(Folded);
        /// <summary>Places no save shows an own value at: ETABS's order of the same items, or SAP2000's default standing there.</summary>
        public readonly Dictionary<(string Kind, char Part, string Code, string Item), Place> Near = new(Folded);
        public readonly HashSet<(string Kind, char Part, string Code, string Word)> Words = new(Folded);
        public readonly Dictionary<(string Kind, char Part, string Code, string Item), string[]> Lists = new(Folded);
        public readonly Dictionary<(string Kind, string Code), string> Names = [];
        public readonly HashSet<(string Kind, string Code)> Gone = [];

        static readonly IEqualityComparer<(string, char, string, string)> Folded = new Fold();
        sealed class Fold : IEqualityComparer<(string A, char B, string C, string D)>
        {
            static readonly StringComparer Any = StringComparer.OrdinalIgnoreCase;
            public bool Equals((string A, char B, string C, string D) x, (string A, char B, string C, string D) y) => x.B == y.B && Any.Equals(x.A, y.A) && Any.Equals(x.C, y.C) && Any.Equals(x.D, y.D);
            public int GetHashCode((string A, char B, string C, string D) x) => HashCode.Combine(Any.GetHashCode(x.A), x.B, Any.GetHashCode(x.C), Any.GetHashCode(x.D));
        }

        public Seen()
        {
            foreach (var p in Lines("design-places-sap2000.txt"))
                switch (p[0])
                {
                    case "place":
                        var place = new Place(p[5][0] - '0', int.Parse(p[6], System.Globalization.CultureInfo.InvariantCulture), p[4][0]);
                        foreach (var code in p[8].Split(';')) Of[(p[1], p[2][0], code, p[3])] = place;
                        if (p[7] == "*") Everywhere[(p[1], p[2][0], "", p[3])] = place;
                        break;
                    case "near": foreach (var code in p[7].Split(';')) Near[(p[1], p[2][0], code, p[3])] = new Place(p[5][0] - '0', int.Parse(p[6], System.Globalization.CultureInfo.InvariantCulture), p[4][0]); break;
                    case "words": foreach (var w in p[5].Split('~')) Words.Add((p[1], p[2][0], p[3], p[4] + "=" + w[(w.IndexOf('=') + 1)..])); break;
                    case "list": Lists[(p[1], ' ', p[2], p[3])] = p[4].Length == 0 ? [] : p[4].Split('~'); break;
                    case "name": Names[(p[1], p[2])] = p[3]; break;
                    case "gone": foreach (var code in p[2].Split('~')) Gone.Add((p[1], code)); break;
                }
        }
    }

    static readonly Lazy<Seen> Saves = new(() => new Seen());

    /// <summary>The code's name in the tables' names ("CSA-A233-19") for the one the program and its files use ("CSA A23.3-19"); any other as it is.</summary>
    public static string TableCode(string kind, string code) =>
        Saves.Value.Names.FirstOrDefault(n => n.Key.Kind == kind && n.Value.Equals(code, StringComparison.OrdinalIgnoreCase)).Key.Code ?? code;

    /// <summary>The code's name as SAP2000 writes it in the file, for either name.</summary>
    public static string FileCode(string kind, string code) =>
        Saves.Value.Names.FirstOrDefault(n => n.Key.Kind == kind && n.Key.Code.Equals(code, StringComparison.OrdinalIgnoreCase)).Value ?? code;

    /// <summary>SAP2000 26.3 has tables for the code and does not take it: an older edition, which only a file that has it keeps.</summary>
    public static bool NoLonger(string kind, string code) => Saves.Value.Gone.Any(g => g.Kind == kind && g.Code.Equals(TableCode(kind, code), StringComparison.OrdinalIgnoreCase));

    /// <summary>A save of this code shows the item at its place and, for a choice, with this word.</summary>
    public static bool Shown(string kind, char part, string code, string item, string text) =>
        Saves.Value.Of.TryGetValue((kind, part, TableCode(kind, code), item), out var p)
        && (p.Type != 'W' || new[] { 'P', 'O' }.Any(x => Saves.Value.Words.Contains((kind, x, TableCode(kind, code), item + "=" + text))));

    public static IEnumerable<string> Codes(string kind) => All.Value.Keys.Where(k => k.Kind == kind && k.Part == 'P').Select(k => k.Code);

    /// <summary>The item can be written into the file: its place is known, and a choice's words too. One that cannot is kept beside the file and put in
    /// through SAP2000's own tables when the Engine runs the model (SapKept; Ahmed 2026-12-24: nothing left open).</summary>
    public static bool InFile(string kind, char part, string code, string item) =>
        PlaceOf(kind, part, code, item) is { } p && (p.Type != 'W' || Words(kind, part, code, item).Count(w => w.Length > 0) > 1);

    /// <summary>A code's items: 'P' its preferences, 'O' its overwrites; none for a code SAP2000 26.3 does not have.</summary>
    public static Item[] Items(string kind, char part, string code) => ItemsOf(kind, part, TableCode(kind, code));
    static Item[] ItemsOf(string kind, char part, string code) =>
        All.Value.GetValueOrDefault((kind, part, code)) ?? All.Value.FirstOrDefault(k => k.Key.Kind == kind && k.Key.Part == part && k.Key.Code.Equals(code, StringComparison.OrdinalIgnoreCase)).Value ?? [];

    /// <summary>The items that are No or Yes, whose field description gives no list (sap-vars v173, v174, v181, v191).</summary>
    static readonly HashSet<string> Toggles = new(StringComparer.OrdinalIgnoreCase) { "MinEccen", "BCCDesign", "CTorsion", "UseLatFact", "Bridge" };

    /// <summary>An item's words in SAP2000's order: its own list, the one the code's other table gives for the same item, or No and Yes; none when no list is known.</summary>
    public static string[] Words(string kind, char part, string code, string item)
    {
        if (Saves.Value.Lists.TryGetValue((kind, ' ', TableCode(kind, code), item), out var known)) return known;
        string[] Of(char p) => Items(kind, p, code).FirstOrDefault(i => i.Name.Equals(item, StringComparison.OrdinalIgnoreCase))?.Words ?? [];
        return Of(part) is { Length: > 0 } own ? own : Of(part == 'P' ? 'O' : 'P') is { Length: > 0 } other ? other : Toggles.Contains(item) ? ["No", "Yes"] : [];
    }

    /// <summary>The word of a choice SAP2000 gives one word for and has no place for in its file (Chinese 2010 concrete's ColDesign, "Appendix E" in every export of 2026-12-31): there is nothing to
    /// choose, to keep or to send. Null for every other item.</summary>
    public static string? OnlyWord(string kind, char part, string code, string item) => PlaceOf(kind, part, code, item) is null && Words(kind, part, code, item) is [{ Length: > 0 } only] ? only : null;

    /// <summary>The lists of one preferences ('P') or overwrites ('O') table, by its fields.</summary>
    public static Dictionary<string, string[]> Choices(char part, string table)
    {
        var picks = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (Of(table) is var (kind, code))
            foreach (var item in Items(kind, part, code))
                if (Words(kind, part, code, item.Name) is { Length: > 1 } words || OnlyWord(kind, part, code, item.Name) is { } only && (words = [only]).Length == 1) picks.TryAdd(item.Name, words);
        return picks;
    }

    /// <summary>The overwrites SAP2000 shows as the program's own word, not "Program Determined", while the user has not set them (the unset rows of DS03, DS08 and DS71).</summary>
    public static readonly HashSet<string> ShowsOwn = new(StringComparer.OrdinalIgnoreCase) { "TransferObj", "CornerCol", "Rolled", "FastToDeck", "WithHole", "ZaProgDet", "ZsProgDet", "C1C2C3Option", "CombinedBendingShearAxial" };

    /// <summary>Whether SAP2000 shows this overwrite by its own word while it is not set. Under SP 16 the plastic strains and the top loading are too: every unset frame says Yes (DSA5, 2026-12-24; SP 16 2011 and 2017 saved again, 2026-12-31).</summary>
    public static bool ShowsOwnWord(string code, string item) => ShowsOwn.Contains(item) || item is "PlasticStr" or "TopLoaded" && code.StartsWith("SP 16", StringComparison.OrdinalIgnoreCase);

    /// <summary>SAP2000's name for its own choice where it has another once the user has set it (RMEC and K2, SAP2000 26.3, 2026-12-30).</summary>
    public static string? OwnWord(string kind, string item, long number) => number == 1 && item.Equals("C1C2C3Option", StringComparison.OrdinalIgnoreCase)
        ? kind switch { "Steel" => "Method 1 - EC3", "Aluminum" => "Method 1 - EC9", _ => null } : null;

    static Dictionary<string, Place> Places(int block, char type, params (string Name, int At)[] at) => at.ToDictionary(x => x.Name, x => new Place(block, x.At, type), StringComparer.OrdinalIgnoreCase);
    static Dictionary<string, Place> Join(params Dictionary<string, Place>[] parts) => parts.SelectMany(p => p).ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);

    /// <summary>The preferences' places (block 0, the record's one raw block). The safety factors (Omega) are where the learnt code keeps
    /// them beside its resistance factors (Phi).</summary>
    static readonly Dictionary<string, Dictionary<string, Place>> PreferencePlaces = new()
    {
        ["Steel"] = Join(
            Places(0, 'W', ("THDesign", 0), ("FrameType", 12), ("SDC", 20), ("SeisCode", 190), ("SeisLoad", 194), ("PlugWeld", 198), ("Provision", 202), ("AMethod", 206), ("SOMethod", 210), ("SRMethod", 214), ("HSSWelding", 338), ("HSSReduceT", 342), ("CheckDefl", 874)),
            Places(0, 'I', ("MaxIter", 1018)),
            Places(0, 'D', ("PatLLF", 1010), ("SRatioLimit", 1022), ("ImpFactor", 24), ("SystemRho", 32), ("SystemSds", 40), ("SystemR", 48), ("Omega0", 56), ("SystemCd", 64), ("NLCoeff", 218),
                ("PhiB", 226), ("PhiC", 234), ("PhiTY", 242), ("PhiTF", 250), ("PhiV", 258), ("PhiVRolledI", 266), ("PhiVT", 274), ("OmegaB", 282), ("OmegaC", 290), ("OmegaTY", 298), ("OmegaTF", 306), ("OmegaV", 314), ("OmegaVRolledI", 322), ("OmegaVT", 330),
                ("DLRat", 882), ("SDLAndLLRat", 890), ("LLRat", 898), ("TotalRat", 906), ("NetRat", 914))),
        ["Concrete"] = Join(
            Places(0, 'W', ("THDesign", 0), ("SeisCat", 112), ("MinEccen", 36), ("BCCDesign", 40), ("CTorsion", 52)), Places(0, 'I', ("NumCurves", 12), ("NumPoints", 16)),
            Places(0, 'D', ("PatLLF", 857), ("UFLimit", 865), ("Rho", 120), ("Sds", 128), ("PhiT", 136), ("PhiCTied", 144), ("PhiCSpiral", 152), ("PhiV", 160), ("PhiVSeismic", 168), ("PhiVJoint", 176), ("TanTheta", 56))),
        ["Aluminum"] = Join(
            Places(0, 'I', ("MaxIter", 428)), Places(0, 'W', ("THDesign", 0), ("FrameType", 12), ("UseLatFact", 24), ("Bridge", 28), ("Provision", 56), ("AMethod", 448), ("SOMethod", 452), ("SRMethod", 456)),
            Places(0, 'D', ("PatLLF", 420), ("SRatioLimit", 432), ("DCLimit", 432), ("LatFact", 16), ("PhiTy", 60), ("PhiTr", 68), ("PhiC", 76), ("PhiBo", 84), ("PhiBr", 92), ("PhiVo", 100), ("PhiVr", 108), ("OmegaTy", 116), ("OmegaTr", 124), ("OmegaC", 132), ("OmegaBo", 140), ("OmegaBr", 148), ("OmegaVo", 156), ("OmegaVr", 164))),
        ["Cold Formed"] = Join(
            Places(0, 'W', ("THDesign", 0), ("FrameType", 12), ("Provision", 284), ("UseLatFact", 296), ("SOMethod", 396)),
            Places(0, 'I', ("MaxIter", 272)), Places(0, 'D', ("PatLLF", 264), ("SRatioLimit", 276), ("DCLimit", 276), ("LatFact", 288))),
    };

    /// <summary>The overwrites' places. Concrete: sap-vars w006 to w008. Steel: the record of Model-B's sixteen steel frames, whose first
    /// block is ETABS's own steel record field for field (DLRat to NetRat 120, 120, 360, 240, 240) and whose second block goes on
    /// with its factors in the same order. SAP2000's own saves with every number set to a value of its own (DS00 AISC 360-16, DS01 ACI 318-19,
    /// DS03 AISI-16, DS15 EN 1999, 2026-12-24) show every number of these four codes here. Of those codes WithHole,
    /// C1C2C3Option, ZaProgDet, Za, and ACI 318-19's CTorsion, TanTheta and TorsCover were not taken from the table.</summary>
    static readonly Dictionary<string, Dictionary<string, Place>> OverwritePlaces = new()
    {
        ["Concrete"] = Join(Places(0, 'S', ("DesignSect", 4)), Places(0, 'W', ("FrameType", 8), ("CTorsion", 120)), // CTorsion: ETABS's Torsion, the third after DsMinor
            Places(0, 'D', ("RLLF", 24), ("XLMajor", 32), ("XLMinor", 40), ("XKMajor", 48), ("XKMinor", 56), ("CmMajor", 64), ("CmMinor", 72), ("DnsMajor", 80), ("DnsMinor", 88), ("DsMajor", 96), ("DsMinor", 104),
                ("TanTheta", 124), ("TorsCover", 164))), // SAP2000 puts the preference's TanTheta in 124, and a cover (0.03175 m, 1.25 in; DS01) in 164
        ["Steel"] = Join(Places(0, 'S', ("DesignSect", 56)), Places(0, 'W', ("FrameType", 60), ("CheckDefl", 140), ("DeflType", 144)), Places(1, 'W', ("HSSReduceT", 467), ("HSSWelding", 471)),
            Places(0, 'D', ("Omega0", 68), ("DLRat", 148), ("SDLAndLLRat", 156), ("LLRat", 164), ("TotalRat", 172), ("NetRat", 180), ("DLAbs", 188), ("SDLAndLLAbs", 196), ("LLAbs", 204), ("TotalAbs", 212), ("NetAbs", 220), ("SpecCamber", 232), ("AreaRatio", 240), ("RLLF", 256)),
            Places(1, 'D', ("XLMajor", 27), ("XLMinor", 35), ("XLLTB", 43), ("K2Major", 51), ("K2Minor", 59), ("K1Major", 67), ("K1Minor", 75), ("KLTB", 83), ("CmMajor", 91), ("CmMinor", 99), ("Cb", 107), ("B1Minor", 131), ("B1Major", 139), ("B2Minor", 147), ("B2Major", 155),
                ("Fy", 475), ("Ry", 483), ("Pnc", 523), ("Pnt", 531), ("Mn3", 539), ("Mn2", 547), ("Vn2", 563), ("Vn3", 571), ("DCLimit", 659))),
        ["Aluminum"] = Join(Places(0, 'S', ("DesignSect", 8)), Places(0, 'W', ("FlexCurve", 296), ("TorFlexCurve", 300), ("LTBCurve", 304), ("MaterialBucklingClass", 568), ("LTBFixedEnd", 572)),
            Places(0, 'D', ("NetAreaRatio", 24), ("LLRF", 176), ("Ky", 184), ("Kz", 192), ("Ly", 200), ("Lz", 208), ("C1", 232), ("C2", 280), ("LLTB", 388), ("KLTB", 396), ("DCLimit", 428), ("kw", 472), ("Mcr", 480), ("NcrT", 488), ("NcrTF", 496), ("NtRd", 504), ("NRk", 512), ("MyRk", 520), ("MzRk", 528), ("V2Rd", 536), ("V3Rd", 544), ("TRd", 552), ("TauwEd", 560))),
        ["Cold Formed"] = Join(Places(0, 'S', ("DesignSect", 8)), Places(0, 'W', ("FrameType", 12), ("FastToDeck", 208)), // each beside its neighbour of the table, its number the word SAP2000 shows
            Places(0, 'D', ("RLLF", 112), ("XLMajor", 120), ("XLMinor", 128), ("XKMajor", 136), ("XKMinor", 144), ("CmMajor", 152), ("CmMinor", 160), ("CtfMajor", 168), ("CtfMinor", 176), ("AlphaMinor", 192), ("AlphaMajor", 200), ("FastEcc", 212), ("HoleDiaWeb", 236), ("Mn33LTB", 292), ("Mn22LTB", 300), ("SRLimit", 324), ("XLLTB", 332), ("XKLTB", 340), ("HoleLengthWeb", 364), ("HoleSpacing", 372), ("AsymIntRatioMajor", 380), ("AsymIntRatioMinor", 388), ("CbMajor", 408), ("CbMinor", 416), ("B1Major", 424), ("B1Minor", 432), ("B2Major", 440), ("B2Minor", 448), ("XLDIST", 496), ("XKDIST", 504), ("kPhiDistortional", 512))),
    };

    static readonly string[] Aisc360 = ["AISC 360", "AISC360", "API 4F", "KBC"], Aci = ["ACI ", "KBC"];

    /// <summary>The preferences only one family keeps where the learnt code of that family has them.</summary>
    static readonly Dictionary<string, (string[] Codes, string[] Items)> FamilyItems = new()
    {
        ["Steel"] = (Aisc360, ["Provision", "AMethod", "SOMethod", "SRMethod", "NLCoeff", "SDC", "ImpFactor", "SystemRho", "SystemSds", "SystemR", "Omega0", "SystemCd",
            "PhiB", "PhiC", "PhiTY", "PhiTF", "PhiV", "PhiVRolledI", "PhiVT", "OmegaB", "OmegaC", "OmegaTY", "OmegaTF", "OmegaV", "OmegaVRolledI", "OmegaVT"]),
        ["Concrete"] = (Aci, ["SeisCat", "Rho", "Sds", "PhiT", "PhiCTied", "PhiCSpiral", "PhiV", "PhiVSeismic", "PhiVJoint", "TanTheta"]),
        ["Aluminum"] = (["AA 20"], ["LatFact", "UseLatFact", "Bridge", "Provision", "AMethod", "SOMethod", "SRMethod", "PhiTy", "PhiTr", "PhiC", "PhiBo", "PhiBr", "PhiVo", "PhiVr", "OmegaTy", "OmegaTr", "OmegaC", "OmegaBo", "OmegaBr", "OmegaVo", "OmegaVr"]),
        ["Cold Formed"] = (["AISI-16"], ["Provision", "UseLatFact", "SOMethod", "LatFact"]),
    };

    static Dictionary<string, Place> Run(int from, params string[] items) => items.Select((n, k) => (n, from + 8 * k)).ToArray() is var at ? Places(0, 'D', at) : [];

    /// <summary>The factors and choices a code keeps in a run of its own, seen as that code's default values one after another in
    /// SAP2000's saves (sap-vars and Model-B, 2026-12-24). LRFD 93's and BS 8110's runs are where ETABS has them.</summary>
    static readonly (string Kind, string[] Codes, Dictionary<string, Place> At)[] FactorRuns =
    [
        ("Steel", ["AISC-LRFD99"], Run(346, "PhiB", "PhiC", "PhiTY", "PhiTF", "PhiV", "PhiVT", "PhiCA")), // 0.9 0.85 0.9 0.75 0.9 0.75 0.9
        ("Steel", ["AISC-LRFD93"], Run(402, "PhiB", "PhiC", "PhiT", "PhiV", "PhiCA")), // 0.9 0.85 0.9 0.9 0.9
        ("Steel", ["AASHTO-LRFD"], Places(0, 'D', ("PhiF", 442), ("PhiV", 450), ("PhiU", 466))), // 1 1 0.8; PhiC and PhiY are both 0.95, so which is which is not known
        ("Steel", ["EUROCODE 3-1993"], Run(738, "GammaM0", "GammaM1")), // 1.1 1.1
        ("Steel", ["EN 1993", "Italian NTC"], Join(Places(0, 'W', ("Country", 754), ("CombosEq", 758), ("RelClass", 762), ("KFactorMethod", 790)), Run(766, "GammaM0", "GammaM1", "GammaM2"))), // 1 1 1.25
        ("Steel", ["SP 16"], Run(802, "GammaM", "GammaC", "GammaU", "GammaC1")), // 1.025 1 1.3 1
        ("Concrete", ["ACI 318-99", "UBC97"], Run(80, "PhiB", "PhiCTied", "PhiCSpiral", "PhiV")), // 0.9 0.7 0.75 0.85
        ("Concrete", ["AS 3600-01", "AS 3600-09"], Run(189, "PhiT", "PhiC", "PhiV", "PhiVSeismic", "PhiVJoint")), // 0.8 0.6 0.7 0.6 0.7
        ("Concrete", ["CSA-A233-94"], Run(261, "PhiS", "PhiC")), // 0.85 0.6
        ("Concrete", ["BS8110 97"], Run(277, "GammaS", "GammaC", "GammaM")), // 1.15 1.5 1.25
        ("Concrete", ["EUROCODE 2-1992"], Run(349, "Nu", "GammaS", "GammaC")), // 0.01 1.15 1.5
        ("Concrete", ["Eurocode 2-2004"], Join(Places(0, 'W', ("Country", 373), ("CombosEq", 377), ("RelClass", 381), ("SOM", 385)), Run(389, "Theta0", "GammaS", "GammaC", "AlphaCC", "AlphaCT", "AlphaLCC", "AlphaLCT", "GammacE", "Alphae"))), // 0.005 1.15 1.5 1 1 0.85 0.85 1.2 15
        ("Concrete", ["Mexican RCDF"], Run(513, "PhiB", "PhiT", "PhiCTied", "PhiCSpiral", "PhiV")), // 0.9 0.8 0.7 0.8 0.8
        ("Concrete", ["NZS 3101"], Run(553, "PhiB", "PhiT", "PhiC", "PhiV", "Omega", "PhiZero", "Rm", "Rv")), // 0.85 0.85 0.85 0.75 1 1.47 1 1
        ("Concrete", ["SP 63"], Places(0, 'D', ("Moisture", 625), ("Gammab", 633), ("Gammabt", 641), ("Gammab1S", 649), ("Gammab1L", 657), ("Gammab2", 665), ("Gammab3B", 673), ("Gammab3C", 681), ("Gammab4", 689), ("Gammab5", 697), ("GammaS", 705), ("GammaS1", 713), ("LLDuration", 721), ("SLDuration", 729))),
        ("Concrete", ["TS 500"], Run(797, "GammaS", "GammaC", "GammaM")), // 1.15 1.5 1.25, after SP 63's and the Chinese items, as in ETABS's and SAFE's records
        ("Aluminum", ["AA-LRFD"], Run(172, "PhiY", "PhiB", "PhiC", "PhiU", "PhiCC", "PhiCP", "PhiV", "PhiVP", "PhiW")), // 0.95 0.85 0.85 0.85 1 0.8 0.8 0.9 0.9
        ("Aluminum", ["AA-ASD"], Join(Places(0, 'D', ("LatFact", 16)), Places(0, 'W', ("UseLatFact", 24), ("Bridge", 28)))),
        ("Aluminum", ["EN 1999"], Join(Places(0, 'W', ("Country", 244), ("CombosEq", 248), ("RelClass", 252)), Run(264, "GammaM1", "GammaM2"))), // 1.1 1.25
        ("Cold Formed", ["AISI-ASD96"], Run(16, "OmegaBS", "OmegaBUS", "OmegaBLTB", "OmegaVS", "OmegaVNS", "OmegaT", "OmegaC")), // Model-B: 1.67 1.67 1.67 1.67 1.5 1.67 1.8, as SAP2000 exported them
        ("Cold Formed", ["AISI-LRFD96"], Run(72, "PhiBS", "PhiBUS", "PhiBLTB", "PhiVS", "PhiVNS", "PhiT", "PhiC")), // 0.95 0.9 0.9 0.9 1 0.95 0.85
        ("Cold Formed", ["AISI-16"], Run(300, "PhiTy", "PhiTr", "PhiC", "PhiB", "PhiBPipe", "PhiV", "OmegaTy", "OmegaTr", "OmegaC", "OmegaB", "OmegaBPipe", "OmegaV")), // 0.9 0.75 0.85 0.9 0.95 0.95, 1.67 2 1.8 1.67 1.67 1.6
        ("Cold Formed", ["Eurocode 3"], Join(Places(0, 'W', ("Country", 424), ("CombosEq", 428), ("RelClass", 432), ("KFactorMethod", 460)), Run(436, "GammaM0", "GammaM1", "GammaM2"))), // 1 1 1.25
    ];

    /// <summary>A number SAP2000 shows as its own where the others show 0: AA 2015's and AA 2020's demand limit of a frame, which is the
    /// preferences' limit when the frame has none of its own (PC script D9, 2026-12-31: 3 at every frame nobody touched).</summary>
    public static bool ShowsOwnNumber(string kind, string code, string item) => kind == "Aluminum" && item.Equals("SRLimit", StringComparison.OrdinalIgnoreCase) && code.StartsWith("AA ", StringComparison.OrdinalIgnoreCase);

    /// <summary>Where a code keeps an item, or null when no save shows it.</summary>
    public static Place? PlaceOf(string kind, char part, string code, string item)
    {
        code = TableCode(kind, code);
        if (Saves.Value.Of.TryGetValue((kind, part, code, item), out var shown)) return shown;
        if (Saves.Value.Near.TryGetValue((kind, part, code, item), out var near)) return near;
        // IRC 112's save shows its other items 104 bytes on from Eurocode 2's, and none for this one.
        if (kind == "Concrete" && item == "Phief" && code.StartsWith("Indian IRC", StringComparison.OrdinalIgnoreCase)) return null;
        if (ByRule(kind, part, code, item) is { } ruled) return ruled;
        // Two items of other codes at one place: which of them this code keeps there is not known (AASHTO LRFD 2020's Cb and DbMajor).
        return Elsewhere(item) is { } every && !ItemsOf(kind, part, code).Any(i => !i.Name.Equals(item, StringComparison.OrdinalIgnoreCase) && (ByRule(kind, part, code, i.Name) ?? Elsewhere(i.Name)) is { } other && (other.Block, other.At) == (every.Block, every.At)) ? every : null;
        Place? Elsewhere(string name) => Saves.Value.Everywhere.TryGetValue((kind, part, "", name), out var at) ? at : null;
    }

    static Place? ByRule(string kind, char part, string code, string item)
    {
        bool Of(string[] codes) => codes.Any(c => code.StartsWith(c, StringComparison.OrdinalIgnoreCase));
        if (part == 'O') return OverwritePlaces.GetValueOrDefault(kind)?.TryGetValue(item, out var o) == true ? o : null;
        foreach (var run in FactorRuns) if (run.Kind == kind && Of(run.Codes) && run.At.TryGetValue(item, out var own)) return own;
        if (FamilyItems.TryGetValue(kind, out var family) && family.Items.Contains(item, StringComparer.OrdinalIgnoreCase) && !Of(family.Codes)) return null;
        return PreferencePlaces.GetValueOrDefault(kind)?.TryGetValue(item, out var place) == true ? place : null;
    }

    /// <summary>Whether an item is at a place taken from a sister code or ETABS, which no save of SAP2000's shows (the "near" lines).</summary>
    public static bool Inferred(string kind, char part, string code, string item) =>
        TableCode(kind, code) is var own && !Saves.Value.Of.ContainsKey((kind, part, own, item)) && Saves.Value.Near.ContainsKey((kind, part, own, item));

    /// <summary>The words SAP2000 lists for an item with their numbers, after those a save has shown (<paramref name="shown"/>), whose numbers stand.</summary>
    public static (long Code, string Word)[] WithListed(string kind, char part, string code, string item, (long Code, string Word)[] shown)
    {
        var listed = Words(kind, part, code, item);
        // The list is used only where every number a save has shown is the word's place in it.
        if (shown.Any(s => s.Code < 1 || s.Code > listed.Length || !listed[(int)s.Code - 1].Equals(s.Word, StringComparison.OrdinalIgnoreCase))) return shown;
        return [.. shown, .. listed.Select((w, k) => ((long)k + 1, w)).Where(w => w.w.Length > 0 && shown.All(s => s.Code != w.Item1))];
    }

    /// <summary>The words sap-vars showed for the preferences of the learnt codes; any other word of the same list is not proven.</summary>
    static readonly HashSet<string> ShownWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "Envelopes", "Step-by-Step", "SMF", "IMF", "D", "E", "No", "Yes", "LRFD", "ASD", "Direct Analysis", "Effective Length", "General 2nd Order", "Amplified 1st Order", "Tau-b Fixed",
        "ERW", "SAW", "Braced Frame", "Moment Frame",
    };

    public static bool NotShown(string table, string field, string text)
    {
        if (!table.StartsWith("PREFERENCES - ", StringComparison.OrdinalIgnoreCase) || Of(table) is not var (kind, code)) return false;
        if (Saves.Value.Near.ContainsKey((kind, 'P', TableCode(kind, code), field))) return true;
        return Words(kind, 'P', code, field).Contains(text, StringComparer.OrdinalIgnoreCase)
            && !Shown(kind, 'P', code, field, text) && !ShownWords.Contains(text) && !(field == "SRMethod" && text == (kind == "Steel" ? "Tau-b Variable" : "No Modification"));
    }

    /// <summary>The design kind and code of a table "PREFERENCES - STEEL DESIGN - AISC 360-16" or "OVERWRITES - ...", or null.</summary>
    public static (string Kind, string Code)? Of(string table)
    {
        var p = table.Split(" - ", 3);
        if (p.Length != 3 || Kinds.FirstOrDefault(k => p[1].Equals(k.Kind + " DESIGN", StringComparison.OrdinalIgnoreCase)).Kind is not { } kind) return null;
        return Codes(kind).FirstOrDefault(c => c.Equals(TableCode(kind, p[2]), StringComparison.OrdinalIgnoreCase)) is { } code ? (kind, code) : null;
    }

    public static string Table(char part, string kind, string code) => (part == 'P' ? "PREFERENCES - " : "OVERWRITES - ") + kind.ToUpperInvariant() + " DESIGN - " + TableCode(kind, code).ToUpperInvariant();

    /// <summary>A number a setting can be: a place read wrongly gives one outside this.</summary>
    public static bool Sane(double v) => v == 0 || double.IsFinite(v) && Math.Abs(v) is > 1e-7 and < 1e12;
}
