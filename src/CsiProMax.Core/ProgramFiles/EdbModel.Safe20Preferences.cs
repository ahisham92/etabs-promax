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

    /// <summary>The ones SAFE's own saves changed, and the three SAFE 20.1 read back from our file (Phi Tension, Phi Compression
    /// and Clear Cover Bottom, Ehab 2026-12-23, issue 784); the others are not proven in SAFE.</summary>
    internal static readonly string[] Safe20ShownSlabPreferences = ["PHISHEARACI", "COVERTOP", "PHITENACI", "PHICOMPACI", "COVERBOT"];

    /// <summary>How many places later than SAFE 20.1's record (format 12) a slab preferences record keeps those items: SAFE
    /// 22.7's format 16 has five more numbers before them (4, 1.7, 0.85, 0.9, 0.65 in every file, then the items in the same
    /// order with the same defaults; its covers 0.015 m in Ahmed's metric models for 0.75 in). Null for another format.</summary>
    internal static int? SlabPreferenceShift(Value p) => p is { Class: "ConcreteSlabPreferences", Items.Count: > 117 } ? p.Format switch { 12 => 0, 16 => 5, _ => null } : null;

    /// <summary>The place of an item in this record: the shift begins at place 50, after the resistance factors.</summary>
    internal static int SlabPreferencePlace(Value p, int field) => field < 50 ? field : field + SlabPreferenceShift(p)!.Value;

    sealed partial class Writer
    {
        bool Safe227 => program.StartsWith("SAFE", StringComparison.Ordinal) && s8.Field("ConcreteSlab")?.Format == 16;

        /// <summary>SAFE 20.1's slab design code and the preferences its saves show the places of.</summary>
        void Safe20SlabPreferences()
        {
            if (!Safe20 && !Safe227 || s8.Field("ConcreteSlab") is not { } p || SlabPreferenceShift(p) is null) return;
            var code = p.Items![0];
            Heading("CONCRETE SLAB DESIGN PREFERENCES");
            // The factor's word is the ACI codes' own; another code keeps other factors there.
            var known = Safe20SlabPreferenceFields.Where(f => !f.Word.StartsWith("PHI", StringComparison.Ordinal) || code.Text.StartsWith("ACI 318", StringComparison.Ordinal));
            // The code by the name of its table, the Engine's (IS 456-2000 for the file's IS 456:2000).
            Line(["CONCRETESLABPREFERENCE", "CODE", Q(Safe20CodeOf(code.Text)?.Code ?? code.Text), .. known.SelectMany(f => new[] { f.Word, N(D(p, SlabPreferencePlace(p, f.Field))) })]);
        }
    }
}
