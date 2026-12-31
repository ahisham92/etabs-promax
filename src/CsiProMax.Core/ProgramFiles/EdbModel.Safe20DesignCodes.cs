using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The design codes the Engine can write into a SAFE file, each with the factors its slab design preferences keep. The one
/// ConcreteSlabPreferences record holds the factors of every code at once, each code's at its own places, whichever is the
/// design code: SAFE 20.1's RC-PN and SAFE 22.7's twelve files, all designed by ACI, hold BS 8110's 1.15/1.5/1.25, AS 3600's
/// two sets, CSA's 0.85/0.65 and the rest. ETABS 23.2 keeps its two records the same way, and picking BS 8110-97 (edits3 186)
/// or ACI 318-14 (196) changed the code's name and no code's factors. So a code is picked by its name, and no value is copied
/// from one code to another. The places are the order of the programs' own tables (Seeds/forms-etabs.txt), code after code.
/// Each default is what every one of those files holds at the place: the programs' own value for the code and edition. The clause is
/// cited only where Mahmoud's code library confirms it (ACI 318M-19); the library has none of the other codes, so their values stand
/// on the programs' files alone (2026-12-23).
/// </summary>
public static partial class EdbModel
{
    /// <summary>One code. Code is the Engine's name (the table's), InFile the name in the program's Design Code list, which the
    /// record keeps: the table's name has no ":" or "." (CSA A23.3-14 in SAFE 20.1's pictured list, CSA A233-14 in the
    /// table). A factor whose Key is empty is checked but has no item of its own that can be told apart. Only227: SAFE 20.1 has not got the code,
    /// and its factors are at the record's own places from <see cref="Own227"/> on.</summary>
    public sealed record Safe20Code(string Code, string InFile, (string Key, int Field, double Default)[] Factors, bool Only227 = false)
    {
        public bool Aci => Code.StartsWith("ACI 318", StringComparison.Ordinal);
    }

    public static readonly Safe20Code[] Safe20Codes =
    [
        // ACI 318M-19 21.2.1 and 21.2.2 (pages 391 to 393): 0.90 tension-controlled, 0.65 compression-controlled with ties, 0.75 shear.
        // The older editions hold the same three places in the record, which has one set for every ACI edition.
        Aci("ACI 318-19"), Aci("ACI 318-14"), Aci("ACI 318-11"), Aci("ACI 318-08"),
        new("AS 3600-2018", "AS 3600-2018", [("PhiTen", 5, 0.85), ("PhiComp", 6, 0.65), ("PhiShear", 7, 0.75)]),
        new("AS 3600-09", "AS 3600-09", [("PhiTen", 10, 0.8), ("PhiComp", 11, 0.6), ("PhiShear", 12, 0.7)]),
        new("BS 8110-97", "BS 8110-97", [("GammaSteel", 17, 1.15), ("GammaConc", 18, 1.5), ("GammaShear", 19, 1.25)]),
        // Bars, then tendons, which have no item of their own here, then concrete.
        new("CSA A233-14", "CSA A23.3-14", [("PhiSteel", 50, 0.85), ("", 51, 0.9), ("PhiConc", 52, 0.65)]),
        // SAFE 22.7's record has a second set of the same three just before CSA A23.3-14's (places 52 to 54), which SAFE 20.1's has not: the newer edition
        // stands first, as AS 3600-2018's before 3600-09's. CSA A23.3-19 8.4.2 (0.65) and 8.4.3 (0.85 bars, 0.90 tendons) have those values (Ahmed 2026-12-24).
        new("CSA A233-19", "CSA A23.3-19", [("PhiSteel", Own227 + 52, 0.85), ("", Own227 + 53, 0.9), ("PhiConc", Own227 + 54, 0.65)], Only227: true),
        // ETABS 23.2's places in the same record, both 1 in every file. Its reinforcement ratios and stress limits: Safe20Beside. // ETABS itself
        new("Chinese 2010", "Chinese 2010", [("Gamma0", 20, 1), ("NegMomMod", 43, 1)]),
        // The two 1.15 are bars and tendons, bars first as in CSA's three.
        new("Eurocode 2-2004", "Eurocode 2-2004", [("Theta", 56, 0.005), ("GammaSteel", 57, 1.15), ("", 58, 1.15), ("GammaConc", 59, 1.5), ("AlphaCC", 60, 1), ("AlphaCT", 61, 1), ("AlphaCCLW", 62, 0.85), ("AlphaCTLW", 63, 0.85)]),
        new("Hong Kong CP 2013", "Hong Kong CP 2013", [("GammaSteel", 65, 1.15), ("GammaConc", 66, 1.5), ("GammaShear", 67, 1.25)]),
        new("IS 456-2000", "IS 456:2000", [("GammaSteel", 68, 1.15), ("GammaConc", 69, 1.5)]),
        // As Eurocode 2's own, code after code by name: its combination, bars, tendons, concrete, the four alphas.
        new("Italian NTC 2008", "Italian NTC 2008", [("GammaSteel", 73, 1.15), ("", 74, 1.15), ("GammaConc", 75, 1.5), ("AlphaCC", 76, 1), ("AlphaCT", 77, 1), ("AlphaCCLW", 78, 0.85), ("AlphaCTLW", 79, 0.85)]),
        new("NZS 3101-2006", "NZS 3101:2006", [("PhiBend", 81, 0.85), ("PhiShear", 82, 0.75)]),
        new("Singapore CP 65-99", "Singapore CP 65:99", [("GammaSteel", 86, 1.15), ("GammaConc", 87, 1.5), ("GammaShear", 88, 1.25)]),
        // The fifteen items of its table in the table's order.
        new("SP 63-13330-2012", "SP 63.13330.2012", [("RelHumid", 89, 60), ("MContent", 90, 0.1), ("Gamma_b", 91, 1.3), ("Gamma_bt", 92, 1.5), ("Gamma_b1ST", 93, 1), ("Gamma_b1LT", 94, 0.9), ("Gamma_b2", 95, 1), ("Gamma_b3Bm", 96, 1),
            ("Gamma_b3Col", 97, 0.85), ("Gamma_b4", 98, 1), ("Gamma_b5", 99, 1), ("Gamma_S", 100, 1.15), ("GammaS1", 101, 1), ("LLDF", 102, 1), ("SLDF", 103, 1)]),
        new("TS 500-2000", "TS 500-2000", [("GammaSteel", 104, 1.15), ("GammaConc", 105, 1.5), ("GammaShear", 106, 1.25)]),
    ];

    /// <summary>An item of the same form that is no factor: N a number of the frame preferences (its place there), S a number of the P/T
    /// stresses (its place among the seven), W a word of the list, kept as its number from First. Codes: the ones that have it; null is all.
    /// Label is the form's own row, which the Engine keeps by that name where SAFE's table for the code has no field for it (ACI 318-19).</summary>
    public sealed record Safe20Item(string Key, char How, int At, string Default, string[]? Codes = null, string[]? Words = null, int First = 1, bool Only227 = false, string? Label = null);

    /// <summary>The form's other items, which its text line has no word for (Ahmed 2026-12-24, all not proven). The seven stresses stand
    /// between the user's own yes or no and the live load fraction, with the form's defaults in that order in Model-A (3, 3, 0.6, 6, 6, 0.6,
    /// 0.45). The pattern factor is the frame preferences' one, before the limit, as in ETABS. The last three are ETABS 23.2's own places
    /// in the same record and format (EdbModel.Preferences), the flexural rebar's a byte, 0 or 1 (SV-flex-rebar, 2026-12-31). // ETABS itself</summary>
    public static readonly Safe20Item[] Safe20Items =
    [
        new("InitTopTen", 'S', 0, "3", Label: "Top Fiber Tensile Stress / f'ci^(1/2)"), new("InitBotTen", 'S', 1, "3", Label: "Bottom Fiber Tensile Stress / f'ci^(1/2)"), new("InitExComp", 'S', 2, "0.6", Label: "Extreme Fiber Compressive Stress / f'ci"), new("FinTopTen", 'S', 3, "6", Label: "Top Fiber Tensile Stress / f'c^(1/2)"), new("FinBotTen", 'S', 4, "6", Label: "Bottom Fiber Tensile Stress / f'c^(1/2)"), new("FinExComp", 'S', 5, "0.6", Label: "Extreme Fiber Compressive Stress / f'c"), new("SusExComp", 'S', 6, "0.45", Label: "Sustained Extreme Fiber Compressive Stress / f'c"),
        new("PatLLF", 'N', 0, "0.75"), new("IgnorePu", 'W', 135, "Yes", null, ["No", "Yes"], Only227: true, Label: "Ignore Beneficial Pu In Slab Design?"),
        new("OverwriteShearLambdas", 'W', 137, "Yes", ["ACI 318-19"], ["No", "Yes"], Only227: true), new("IncreaseFlexRebar", 'W', 136, "No", ["ACI 318-19", "IS 456-2000"], ["No", "Yes"], 0, Only227: true, Label: "Increase Flexural Rebar For Enhanced Concrete Shear Capacity?"),
        new("Country", 'W', 53, "CEN Default", ["Eurocode 2-2004"], ["Other", "CEN Default", "United Kingdom", "Slovenia", "Bulgaria", "Norway", "Singapore", "Sweden", "Finland", "Denmark", "Portugal", "Germany", "Poland", "Ireland", "Italy", "Malaysia", "Kyrgyztan"], 0),
        new("ComboSet", 'W', 54, "Eq. 6.10", ["Eurocode 2-2004"], ["Eq. 6.10", "Max of Eq. 6.10a/6.10b"]), new("RelClass", 'W', 55, "Class 2", ["Eurocode 2-2004"], ["Class 1", "Class 2", "Class 3"]),
        new("ComboSet", 'W', 72, "Eq. 2.5.1", ["Italian NTC 2008"], ["Eq. 2.5.1", "Eq. 2.5.5"]),
        // AS 3600's rebar class and least rebar rule stand around its three factors, at ETABS 23.2's own places (Ahmed 2026-12-24). // ETABS itself
        new("DuctClass", 'W', 4, "Class N", ["AS 3600-2018"], ["Class N", "Class L"]), new("SlabAsMin", 'W', 8, "Eq. 9.1.1a", ["AS 3600-2018"], ["Eq. 9.1.1a", "Eq. 9.1.1b"]),
        new("DuctClass", 'W', 9, "Class N", ["AS 3600-09"], ["Class N", "Class L"]), new("SlabAsMin", 'W', 13, "Eq. 9.1.1a", ["AS 3600-09"], ["Eq. 9.1.1a", "Eq. 9.1.1b"]),
        // China's live load coefficient is where the other codes keep the live load fraction.
        new("LLCoeff", 'S', 7, "0.5", ["Chinese 2010"]),
    ];

    /// <summary>The items of a code's form no file shows a place for, in ETABS's record either: they are kept beside the .FDB and put into SAFE
    /// through its own table when the Engine runs the model (SafeKept, SapDesignAtRun). SAFE 20.1's record also ends before the last three choices. // ETABS itself</summary>
    public static IReadOnlyList<string> Safe20Beside(string code, bool safe20) =>
    [
        .. code == "Chinese 2010" ? new[] { "MinNegRRatio", "MinPosRRatio" } : [],
        .. safe20 ? Safe20Items.Where(i => i.Only227 && i.Codes?.Contains(code) != false).Select(i => i.Key) : [],
    ];

    /// <summary>Chinese 2010's four stress limits are the other codes' at the same places: ETABS 23.2's saves show its InitExtComp and SusExtTen there (PR00 to
    /// PR28, 2026-12-24), and the two others stand between them. They go under those items' names, as the form's rows do. // ETABS itself</summary>
    public static readonly (string Key, string As)[] ChineseStresses = [("InitExtTen", "InitTopTen"), ("InitExtComp", "InitExComp"), ("FinExtTen", "FinTopTen"), ("SusExtTen", "SusExComp")];

    /// <summary>The field an item is in, or null where the file has none of that kind there.</summary>
    internal static Value? Safe20ItemField(Value slab, Value? frame, Safe20Item item) => item.How switch
    {
        'N' => frame is { Class: "ConcretePreferences" } f && f.Items!.ElementAtOrDefault(f.Format switch { 12 => 129, 14 or 15 => 140, _ => -1 }) is { Kind: Kind.Double } v ? v : null,
        'W' => (!item.Only227 || slab.Format == 16) && slab.Items!.ElementAtOrDefault(SlabPreferencePlace(slab, item.At)) is { Kind: Kind.Int32 or Kind.Byte } w && w.Number >= item.First && w.Number < item.First + item.Words!.Length ? w : null,
        _ => null,
    };

    /// <summary>Everything a file keeps for a code by the table's fields, as text: the factors (ACI's are words of the code's line) and the other items.</summary>
    public static Dictionary<string, string> Safe20CodeItems(ProgramModel file, Safe20Code code)
    {
        if (file.Section(8).Field("ConcreteSlab") is not { } slab || SlabPreferenceShift(slab) is null) return [];
        var found = code.Aci ? new Dictionary<string, string>(StringComparer.Ordinal) : Safe20CodeFactors(file, code).ToDictionary(f => f.Key, f => N(f.Value), StringComparer.Ordinal);
        var stress = Bytes([.. SlabStressItems(slab)]);
        foreach (var item in Safe20Items.Where(i => i.Codes?.Contains(code.Code) != false))
            if (item.How == 'S') { if (stress.Length >= SlabRatioByte + 8 && stress[0] <= 1) found[item.Key] = N(BitConverter.ToDouble(stress, 1 + 8 * item.At)); }
            else if (Safe20ItemField(slab, file.Section(8).Field("Concrete"), item) is { } v) found[item.Key] = item.How == 'W' ? item.Words![(int)v.Number - item.First] : N(v.Double);
        return found;
    }

    internal static string Safe20Default(Safe20Code code, string key) => code.Factors.FirstOrDefault(f => f.Key == key) is { Key.Length: > 0 } f ? N(f.Default) : Safe20Items.First(i => i.Key == key && i.Codes?.Contains(code.Code) != false).Default;

    static Safe20Code Aci(string code) => new(code, code, [("PhiTen", 1, 0.9), ("PhiComp", 2, 0.65), ("PhiShear", 3, 0.75)]);

    /// <summary>A code by the Engine's name or the file's; null for one the Engine does not write.</summary>
    internal static Safe20Code? Safe20CodeOf(string? name) => Safe20Codes.FirstOrDefault(c => c.Code.Equals(name, StringComparison.OrdinalIgnoreCase) || c.InFile.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The factors a file keeps for a code, by the table's fields.</summary>
    internal static Dictionary<string, double> Safe20CodeFactors(ProgramModel file, Safe20Code code) =>
        file.Section(8).Field("ConcreteSlab") is { } slab && SlabPreferenceShift(slab) is not null && (!code.Only227 || slab.Format == 16)
            ? code.Factors.Where(f => f.Key.Length > 0).ToDictionary(f => f.Key, f => slab.Items![SlabPreferencePlace(slab, f.Field)].Double, StringComparer.Ordinal) : [];
}
