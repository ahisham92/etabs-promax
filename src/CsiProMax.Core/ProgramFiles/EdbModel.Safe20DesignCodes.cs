namespace CsiProMax.ProgramFiles;

/// <summary>
/// The design codes the Engine can write into a SAFE file, each with the factors its slab design preferences keep. The one
/// ConcreteSlabPreferences record holds the factors of every code at once, each code's at its own places, whichever is the
/// design code: SAFE 20.1's RC-PN and SAFE 22.7's twelve files, all designed by ACI, hold BS 8110's 1.15/1.5/1.25, AS 3600's
/// two sets, CSA's 0.85/0.65 and the rest. ETABS 23.2 keeps its two records the same way, and picking BS 8110-97 (edits3 186)
/// or ACI 318-14 (196) changed the code's name and no code's factors. So a code is picked by its name, and no value is copied
/// from one code to another. The places are the order of the programs' own tables (Seeds/forms-etabs.txt), code after code.
/// Each default is the code's and edition's own, by the clause beside it, and is what every one of those files holds at the place.
/// </summary>
public static partial class EdbModel
{
    /// <summary>One code. Code is the Engine's name (the table's), InFile the name in the program's Design Code list, which the
    /// record keeps: the table's name has no ":" or "." (CSA A23.3-14 in SAFE 20.1's pictured list, CSA A233-14 in the
    /// table). A factor whose Key is empty is checked but has no item of its own that can be told apart.</summary>
    public sealed record Safe20Code(string Code, string InFile, (string Key, int Field, double Default)[] Factors)
    {
        public bool Aci => Code.StartsWith("ACI 318", StringComparison.Ordinal);
    }

    public static readonly Safe20Code[] Safe20Codes =
    [
        // ACI 318-19 and 318-14 Table 21.2.1 and 21.2.2; 318-11 and 318-08 9.3.2.1 to 9.3.2.3: 0.90, 0.65 (other than spiral), 0.75.
        Aci("ACI 318-19"), Aci("ACI 318-14"), Aci("ACI 318-11"), Aci("ACI 318-08"),
        // AS 3600:2018 Table 2.2.2: bending with Class N reinforcement 0.85, compression 0.65, shear with fitments 0.75.
        new("AS 3600-2018", "AS 3600-2018", [("PhiTen", 5, 0.85), ("PhiComp", 6, 0.65), ("PhiShear", 7, 0.75)]),
        // AS 3600-2009 Table 2.2.2: 0.8, 0.6 and 0.7.
        new("AS 3600-09", "AS 3600-09", [("PhiTen", 10, 0.8), ("PhiComp", 11, 0.6), ("PhiShear", 12, 0.7)]),
        // BS 8110-1:1997 Table 2.2 (amendment 3): reinforcement 1.15, concrete in flexure 1.5, shear without links 1.25.
        new("BS 8110-97", "BS 8110-97", [("GammaSteel", 17, 1.15), ("GammaConc", 18, 1.5), ("GammaShear", 19, 1.25)]),
        // CSA A23.3-14 8.4.3 (bars 0.85, tendons 0.90) and 8.4.2 (concrete 0.65).
        new("CSA A233-14", "CSA A23.3-14", [("PhiSteel", 50, 0.85), ("", 51, 0.9), ("PhiConc", 52, 0.65)]),
        // EN 1992-1-1:2004, the recommended values: 5.2(5) 1/200, Table 2.1N 1.15 (bars and tendons, which of the two places is
        // which is not known) and 1.5, 3.1.6(1)P and (2)P 1.0, 11.3.5(1)P and (2)P 0.85.
        new("Eurocode 2-2004", "Eurocode 2-2004", [("Theta", 56, 0.005), ("", 57, 1.15), ("", 58, 1.15), ("GammaConc", 59, 1.5), ("AlphaCC", 60, 1), ("AlphaCT", 61, 1), ("AlphaCCLW", 62, 0.85), ("AlphaCTLW", 63, 0.85)]),
        // Hong Kong Code of Practice for Structural Use of Concrete 2013 Table 2.2.
        new("Hong Kong CP 2013", "Hong Kong CP 2013", [("GammaSteel", 65, 1.15), ("GammaConc", 66, 1.5), ("GammaShear", 67, 1.25)]),
        // IS 456:2000 36.4.2.1.
        new("IS 456-2000", "IS 456:2000", [("GammaSteel", 68, 1.15), ("GammaConc", 69, 1.5)]),
        // NZS 3101.1:2006 2.3.2.2: flexure 0.85, shear 0.75.
        new("NZS 3101-2006", "NZS 3101:2006", [("PhiBend", 81, 0.85), ("PhiShear", 82, 0.75)]),
        // CP 65-1:1999 2.4.4.1, Table 2.2.
        new("Singapore CP 65-99", "Singapore CP 65:99", [("GammaSteel", 86, 1.15), ("GammaConc", 87, 1.5), ("GammaShear", 88, 1.25)]),
    ];

    static Safe20Code Aci(string code) => new(code, code, [("PhiTen", 1, 0.9), ("PhiComp", 2, 0.65), ("PhiShear", 3, 0.75)]);

    /// <summary>A code by the Engine's name or the file's; null for one the Engine does not write.</summary>
    internal static Safe20Code? Safe20CodeOf(string? name) => Safe20Codes.FirstOrDefault(c => c.Code.Equals(name, StringComparison.OrdinalIgnoreCase) || c.InFile.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The factors a file keeps for a code, by the table's fields.</summary>
    internal static Dictionary<string, double> Safe20CodeFactors(ProgramModel file, Safe20Code code) =>
        file.Section(8).Field("ConcreteSlab") is { } slab && SlabPreferenceShift(slab) is not null
            ? code.Factors.Where(f => f.Key.Length > 0).ToDictionary(f => f.Key, f => slab.Items![SlabPreferencePlace(slab, f.Field)].Double, StringComparer.Ordinal) : [];
}
