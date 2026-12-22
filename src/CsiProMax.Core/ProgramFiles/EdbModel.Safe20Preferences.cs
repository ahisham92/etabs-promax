namespace CsiProMax.ProgramFiles;

public static partial class EdbModel
{
    /// <summary>
    /// The items of SAFE 20.1's slab design preferences (section 8's ConcreteSlabPreferences@12) with their .e2k words: Phi
    /// Shear in field 3 and the top clear cover in field 107, the fields SAFE changed in Ehab's slab-pref and
    /// slab-pref-cover saves (issue 784, 2026-12-22). The bottom cover is the field after it, as in ETABS 23.2's own record
    /// of the same name (EdbEdits.StripCovers: 112 and 113 of format 16, which has five more numbers before them).
    /// </summary>
    internal static readonly (string Word, string Key, int Field)[] Safe20SlabPreferenceFields = [("PHISHEARACI", "PhiShear", 3), ("COVERTOP", "CoverTop", 107), ("COVERBOT", "CoverBot", 108)];

    sealed partial class Writer
    {
        /// <summary>SAFE 20.1's slab design code and the preferences its saves show the places of.</summary>
        void Safe20SlabPreferences()
        {
            if (!Safe20 || s8.Field("ConcreteSlab") is not { Class: "ConcreteSlabPreferences", Format: 12, Items.Count: > 108 } p || p.Field("Code") is not { } code) return;
            Heading("CONCRETE SLAB DESIGN PREFERENCES");
            // The factor's word is the ACI codes' own; another code keeps other factors there.
            var known = Safe20SlabPreferenceFields.Where(f => f.Word != "PHISHEARACI" || code.Text.StartsWith("ACI 318", StringComparison.Ordinal));
            Line(["CONCRETESLABPREFERENCE", "CODE", Q(code.Text), .. known.SelectMany(f => new[] { f.Word, N(D(p, f.Field)) })]);
        }
    }
}
