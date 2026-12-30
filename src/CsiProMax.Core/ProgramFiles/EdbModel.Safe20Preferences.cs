using static CsiProMax.ProgramFiles.RecordLayouts;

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

    /// <summary>
    /// The other items of the same form, by the place SAFE 20.1's record gives them (Ahmed 2026-12-23): the bar size is a place
    /// in the rebar size list (RC-PN 5, its #6), the inner layer and the slab type whole numbers (2, Layer B and Two Way, in
    /// every file; 1 is the other one of each), and after the slab type one byte for the user's own stress limits and nine
    /// numbers, the last two the live load fraction and the concrete strength ratio at transfer (0.5 and 0.8, the defaults of
    /// SAFE's table; seven stress limits before them). No SAFE save changed one, so a save that writes one says it is not proven.
    /// </summary>
    internal static readonly (string Word, string Key)[] Safe20SlabChoiceFields =
        [("BARSIZE", "BarSize"), ("INNERLAYER", "InnerLayer"), ("SLABTYPE", "SlabType"), ("USERSTRESS", "UserStress"), ("INITCONCRAT", "InitConcRat"), ("LLFRACTION", "LLFraction")];

    internal const int SlabBarAt = 109, SlabLayerAt = 113, SlabTypeAt = 120, SlabFractionByte = 1 + 7 * 8, SlabRatioByte = 1 + 8 * 8;

    /// <summary>The places the byte and the nine numbers after the slab type are spread over: the layout splits them otherwise.</summary>
    internal static List<Value> SlabStressItems(Value p) => p.Items!.Skip(SlabPreferencePlace(p, SlabTypeAt) + 1).ToList();

    /// <summary>Those items as the file's record holds them, by their .e2k word; one it does not hold as expected is left out.</summary>
    internal static List<(string Word, string Value)> Safe20SlabChoices(Value p, IReadOnlyList<Value> rebars)
    {
        var found = new List<(string, string)>();
        if (SlabPreferenceShift(p) is null) return found;
        Value At(int place) => p.Items![SlabPreferencePlace(p, place)];
        if (At(SlabBarAt) is { Kind: Kind.Int32 } bar && bar.Number >= 1 && bar.Number <= rebars.Count) found.Add(("BARSIZE", rebars[(int)bar.Number - 1].Field("Name")!.Text));
        if (At(SlabLayerAt) is { Kind: Kind.Int32, Number: 1 or 2 } layer) found.Add(("INNERLAYER", layer.Number == 2 ? "B" : "A"));
        if (At(SlabTypeAt) is { Kind: Kind.Int32, Number: 1 or 2 } type) found.Add(("SLABTYPE", type.Number == 2 ? "Two Way" : "One Way"));
        var bytes = Bytes([.. SlabStressItems(p)]);
        if (bytes.Length < SlabRatioByte + 8 || bytes[0] > 1) return found;
        found.Add(("USERSTRESS", bytes[0] == 1 ? "Yes" : "No"));
        found.Add(("INITCONCRAT", N(BitConverter.ToDouble(bytes, SlabRatioByte))));
        found.Add(("LLFRACTION", N(BitConverter.ToDouble(bytes, SlabFractionByte))));
        return found;
    }

    /// <summary>The ones SAFE's own saves changed, and the three SAFE 20.1 read back from our file (Phi Tension, Phi Compression
    /// and Clear Cover Bottom, Ehab 2026-12-23, issue 784); the others are not proven in SAFE.</summary>
    internal static readonly string[] Safe20ShownSlabPreferences = ["PHISHEARACI", "COVERTOP", "PHITENACI", "PHICOMPACI", "COVERBOT"];

    /// <summary>How many places later than SAFE 20.1's record (format 12) a slab preferences record keeps those items: SAFE
    /// 22.7's format 16 has five more numbers before them (4, 1.7, 0.85, 0.9, 0.65 in every file, then the items in the same
    /// order with the same defaults; its covers 0.015 m in Ahmed's metric models for 0.75 in). SAFE 20.3's format 13 has them where format 12 does. Null for another format.</summary>
    internal static int? SlabPreferenceShift(Value p) => p is { Class: "ConcreteSlabPreferences", Items.Count: > 117 } ? p.Format switch { 12 or 13 => 0, 16 => 5, _ => null } : null;

    /// <summary>Added to a place that only SAFE 22.7's record has, which is that place as it stands.</summary>
    internal const int Own227 = 1000;

    /// <summary>The place of an item in this record: the shift begins at place 50, after the resistance factors.</summary>
    internal static int SlabPreferencePlace(Value p, int field) => field >= Own227 ? field - Own227 : field < 50 ? field : field + SlabPreferenceShift(p)!.Value;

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
            Line(["CONCRETESLABPREFERENCE", "CODE", Q(Safe20CodeOf(code.Text)?.Code ?? code.Text), .. known.SelectMany(f => new[] { f.Word, N(D(p, SlabPreferencePlace(p, f.Field))) }),
                .. Safe20SlabChoices(p, Records(s2, 1)).SelectMany(c => new[] { c.Word, c.Word is "INITCONCRAT" or "LLFRACTION" ? c.Value : Q(c.Value) })]);
        }
    }
}
