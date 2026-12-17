using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;

/// <summary>
/// The four CSI examples of Ehab's SAP2000 24 field test (issue #802, 2026-12-15) kept the same table differences after the
/// carry step put each row back through SAP2000's own tables: what SAP2000 changes itself on any import is named as its
/// own change by version, never passed as the same, and every other difference still fails. The differences are the
/// report's own "model table differences after the carry step.txt".
/// </summary>
static class Sap24OwnImportTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static readonly string[] Aisc = [
            "Auto Combination Option Data 01 - General: row Steel|Yes is gone",
            "Auto Combination Option Data 01 - General: row Steel|No was added",
            "Frame Section Properties 01 - General: row W14X176|A992Fy50|I/Wide Flange|No|No|Yellow|Yes|W14X176|C:\\Temp\\SAP2000_V16.0.0_3N\\sections8.pro|Imported 6/4/2008 1:31:... is gone",
            "Frame Section Properties 01 - General: row W14X176|A992Fy50|I/Wide Flange|No|No|Yellow|Yes|W14X176|C:\\Program Files\\Computers and Structures\\SAP2000 24\\sections8.p... was added",
            "Frame Section Properties 13 - Time Dependent: W14X176|Auto| AutoValSize is '0.25', not '0'",
            "Material Properties 01 - General: row 4000Psi|Concrete||Isotropic|No|Cyan|Normalweight f'c = 4 ksi added 6/4/2008 1:30:41 PM is gone",
            "Material Properties 01 - General: row A416Gr270|Tendon||Uniaxial|No|Cyan|ASTM A416 Grade 270 12/7/2017 12:13:04 PM is gone",
            "Material Properties 01 - General: row A992Fy50|Steel||Isotropic|No|Green|ASTM A992 Fy=50 ksi added 6/4/2008 1:30:41 PM is gone",
            "Material Properties 01 - General: row 4000Psi|Concrete|f'c 4000 psi|Isotropic|No|Cyan|Normalweight f'c = 4 ksi added 6/4/2008 1:30:41 PM was added",
            "Material Properties 01 - General: row A992Fy50|Steel|Grade 50|Isotropic|No|Green|ASTM A992 Fy=50 ksi added 6/4/2008 1:30:41 PM was added",
        ];
    static readonly string[] Ts500 = [
            "Auto Combination Option Data 01 - General: row Concrete|Yes is gone",
            "Auto Combination Option Data 01 - General: row Concrete|No was added",
            "Auto Wave 3 - Wave Characteristics - General: the table is gone (1 rows)",
            "Frame Section Properties 13 - Time Dependent: 230x550 Con Bm|User AutoValSize is '0.16218', not '0'",
            "Material Properties 01 - General: row 4000Psi|Concrete||Isotropic|No|Gray8Dark|Customary f'c 4000 psi 5/10/2013 11:33:48 AM is gone",
            "Material Properties 01 - General: row A416Gr270|Tendon||Uniaxial|No|Cyan|ASTM A416 Grade 270 12/7/2017 12:04:04 PM is gone",
            "Material Properties 01 - General: row A615Gr60-460|Rebar||Uniaxial|No|White|ASTM A615 Grade 60 5/10/2013 11:37:11 AM is gone",
            "Material Properties 01 - General: row A992Fy50|Steel||Isotropic|No|White|ASTM A992 Grade 50 5/10/2013 11:33:48 AM is gone",
            "Material Properties 01 - General: row C30/37|Concrete||Isotropic|No|Blue|Europe EN 1992-1-1 per EN 206-1 C30/37 added 5/10/2013 11:36:38 AM is gone",
            "Material Properties 01 - General: row 4000Psi|Concrete|f'c 4000 psi|Isotropic|No|Gray8Dark|Customary f'c 4000 psi 5/10/2013 11:33:48 AM was added",
            "Material Properties 01 - General: row A615Gr60-460|Rebar|Grade 60|Uniaxial|No|White|ASTM A615 Grade 60 5/10/2013 11:37:11 AM was added",
            "Material Properties 01 - General: row A992Fy50|Steel|Grade 50|Isotropic|No|White|ASTM A992 Grade 50 5/10/2013 11:33:48 AM was added",
            "Material Properties 01 - General: row C30/37|Concrete|f'c 4000 psi|Isotropic|No|Blue|Europe EN 1992-1-1 per EN 206-1 C30/37 added 5/10/2013 11:36:38 AM was added",
        ];
    static readonly string[] Ex1029a = [
            "Area Section Property - Time Dependent: the table is gone (1 rows)",
            "Auto Wave 3 - Wave Characteristics - General: the table is gone (1 rows)",
            "Frame Section Properties 01 - General: row W4X13|STEEL|I/Wide Flange|No|No|Red|Yes|W4X13|C:\\Program Files\\SAP2000 8 Nonlinear\\Sections8.pro| is gone",
            "Frame Section Properties 01 - General: row W4X13|STEEL|I/Wide Flange|No|No|Red|Yes|W4X13|C:\\Program Files\\Computers and Structures\\SAP2000 24\\Sections8.pro|Added 1... was added",
            "Frame Section Properties 13 - Time Dependent: W4X13|Auto| AutoValSize is '0.25', not '0'",
            "Material Properties 01 - General: row A416Gr270|Tendon||Uniaxial|No|Blue|ASTM A416 Grade 270 added 6/26/2008 6:52:33 PM is gone",
            "Material Properties 01 - General: row ALUM|Aluminum||Isotropic|No|Green|Aluminum Alloy 6061 T6 added 9/19/2006 4:35:39 PM is gone",
            "Material Properties 01 - General: row CONC|Concrete||Isotropic|No|Blue|Normalweight f'c = 4 ksi added 9/19/2006 4:35:39 PM is gone",
            "Material Properties 01 - General: row STEEL|Steel||Isotropic|No|Gray8Dark|ASTM A36 added 9/19/2006 4:35:39 PM is gone",
            "Material Properties 01 - General: row ALUM|Aluminum|Alloy 6061 T6|Isotropic|No|Green|Aluminum Alloy 6061 T6 added 9/19/2006 4:35:39 PM was added",
            "Material Properties 01 - General: row CONC|Concrete|f'c 4000 psi|Isotropic|No|Blue|Normalweight f'c = 4 ksi added 9/19/2006 4:35:39 PM was added",
            "Material Properties 01 - General: row STEEL|Steel|Grade 50|Isotropic|No|Gray8Dark|ASTM A36 added 9/19/2006 4:35:39 PM was added",
            "Preferences - Concrete Design - ACI 318-08/IBC2009: row Envelopes|Yes||| is gone",
            "Preferences - Concrete Design - ACI 318-08/IBC2009: row Envelopes|Yes|||D was added",
        ];
    static readonly string[] Aa2015 = [
            "Auto Combination Option Data 01 - General: the table is gone (1 rows)",
        ];

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("SAP2000 24 real models: AISC LRFD-93 SFD Ex002's ten differences are all SAP2000's own import changes, each named", () =>
        {
            var (own, rest) = RealModelField.ProgramOwnImport(CsiProgram.Sap2000, Aisc);
            Check(rest.Count == 0, "left: " + string.Join(" | ", rest));
            Check(own.Count == 6, own.Count + ": " + string.Join(" | ", own));
            Check(own.Any(o => o.Contains("4000Psi has no Grade") && o.Contains("'f'c 4000 psi'")), "the concrete's Grade filled");
            Check(own.Any(o => o.Contains("tendon material A416Gr270 has no Grade, and SAP2000 drops it")), "the tendon dropped");
            Check(own.Any(o => o.Contains("W14X176's library file")), "the section's library file");
            Check(own.Any(o => o.Contains("AutoValSize 0 is worked out by SAP2000 (0.25)")), "AutoValSize");
            Check(own.Any(o => o.Contains("design type Steel's AutoGen is reset to No")), "AutoGen");
        });
        yield return ("SAP2000 24 real models: what no capture explains still fails (a table gone whole, a preference filled)", () =>
        {
            var (_, ts) = RealModelField.ProgramOwnImport(CsiProgram.Sap2000, Ts500);
            Check(ts.Count == 1 && ts[0].StartsWith("Auto Wave 3"), "TS 500: " + string.Join(" | ", ts));
            var (_, ex) = RealModelField.ProgramOwnImport(CsiProgram.Sap2000, Ex1029a);
            Check(ex.Count == 4 && ex.Any(x => x.StartsWith("Area Section Property - Time Dependent")) && ex.Count(x => x.StartsWith("Preferences - Concrete Design")) == 2, "Example 1-029a: " + string.Join(" | ", ex));
            var (_, aa) = RealModelField.ProgramOwnImport(CsiProgram.Sap2000, Aa2015);
            Check(aa.Count == 1 && aa[0].Contains("the table is gone"), "AA 2015: " + string.Join(" | ", aa));
        });
        yield return ("SAP2000 24 real models: a material that lost a Grade it had, or another field, is not SAP2000's own change", () =>
        {
            string[] lost = [
                "Material Properties 01 - General: row C1|Concrete|f'c 4000 psi|Isotropic|No|Blue|x is gone",
                "Material Properties 01 - General: row C1|Concrete||Isotropic|No|Blue|x was added",
                "Material Properties 01 - General: row C2|Concrete||Isotropic|No|Blue|x is gone",
                "Material Properties 01 - General: row C2|Concrete|f'c 4000 psi|Isotropic|No|Red|x was added",
                "Material Properties 01 - General: row S1|Steel||Isotropic|No|Blue|x is gone",
            ];
            var (own, rest) = RealModelField.ProgramOwnImport(CsiProgram.Sap2000, lost);
            Check(own.Count == 0 && rest.Count == 5, string.Join(" | ", own));
            var (ownEtabs, restEtabs) = RealModelField.ProgramOwnImport(CsiProgram.Etabs, Aisc);
            Check(ownEtabs.Count == 0 && restEtabs.Count == Aisc.Length, "ETABS: nothing is taken as the program's own");
        });
    }
}
