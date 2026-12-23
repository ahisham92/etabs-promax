namespace CsiProMax.ProgramFiles;

public static partial class EdbModel
{
    /// <summary>
    /// The items of SAFE 20.1's slab design preferences (section 8's ConcreteSlabPreferences@12) with their .e2k words: Phi
    /// Shear in field 3 and the top clear cover in field 107, the fields SAFE changed in Ehab's slab-pref and
    /// slab-pref-cover saves (issue 784, 2026-12-22). The others are placed by the order of SAFE's own table and its values
    /// in RC-PN (0.9, 0.65; 0.75; 1, 1.75, 1), the bottom cover next to the top one also as in ETABS's record (its fields 112 and
    /// 113): no SAFE save changed one, so a save that writes one says it is not proven (Ahmed 2026-12-23).
    /// </summary>
    internal static readonly (string Word, string Key, int Field)[] Safe20SlabPreferenceFields = 
    [
        ("PHITENACI", "PhiTen", 1), ("PHICOMPACI", "PhiComp", 2), ("PHISHEARACI", "PhiShear", 3), ("COVERTOP", "CoverTop", 107), ("COVERBOT", "CoverBot", 108),
        ("PTCGSTOP", "PTCGSTop", 110), ("PTCGSBOTEXT", "PTCGSBotExt", 111), ("PTCGSBOTINT", "PTCGSBotInt", 112)
    ];

    /// <summary>The ones SAFE's own saves changed; the others are not proven in SAFE.</summary>
    internal static readonly string[] Safe20ShownSlabPreferences = ["PHISHEARACI", "COVERTOP"];

    sealed partial class Writer
    {
        /// <summary>SAFE 20.1's slab design code and the preferences its saves show the places of.</summary>
        void Safe20SlabPreferences()
        {
            if (!Safe20 || s8.Field("ConcreteSlab") is not { Class: "ConcreteSlabPreferences", Format: 12, Items.Count: > 112 } p || p.Field("Code") is not { } code) return;
            Heading("CONCRETE SLAB DESIGN PREFERENCES");
            // The factor's word is the ACI codes' own; another code keeps other factors there.
            var known = Safe20SlabPreferenceFields.Where(f => !f.Word.StartsWith("PHI", StringComparison.Ordinal) || code.Text.StartsWith("ACI 318", StringComparison.Ordinal));
            Line(["CONCRETESLABPREFERENCE", "CODE", Q(code.Text), .. known.SelectMany(f => new[] { f.Word, N(D(p, f.Field)) })]);
        }
    }
}
