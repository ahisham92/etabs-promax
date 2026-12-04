using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The design settings of an ETABS .edb (section 8) as the lines of the program's own text file, so the model read from
/// the file holds them as an .e2k export of the same file does (Ahmed 2026-12-04, step 1). Learnt only from files: the
/// records of A36-Part4 (saved by 19.1) and P0155 (22.7) laid beside the .e2k ETABS 23.2 exported from them.
///
/// So far each preference's design code: the first text of its record that is not a GUID ("AISC 360-10", "BS 8110-97").
/// The other values follow once a save with every preference number different ties each field to its place.
/// </summary>
public static partial class EdbModel
{
    sealed partial class Writer
    {
        /// <summary>The design preference records of section 8 and their .e2k headings and words, in the program's order.</summary>
        static readonly (string Class, string Heading, string Word)[] PreferenceRecords =
        [
            ("SteelPreferences", "STEEL DESIGN PREFERENCES", "STEELPREFERENCE"),
            ("ConcretePreferences", "CONCRETE DESIGN PREFERENCES", "CONCRETEPREFERENCE"),
            ("CompositePreferences", "COMPOSITE DESIGN PREFERENCES", "COMPOSITEPREFERENCE"),
            ("CompositeColumnPreferences", "COMPOSITE COLUMN DESIGN PREFERENCES", "COMPOSITECOLUMNPREFERENCE"),
            ("WallPreferences", "WALL DESIGN PREFERENCES", "WALLPREFERENCE"),
            ("ConcreteSlabPreferences", "CONCRETE SLAB DESIGN PREFERENCES", "CONCRETESLABPREFERENCE"),
        ];

        void DesignSections()
        {
            if (s8.Items is null) return;
            foreach (var (cls, heading, word) in PreferenceRecords)
            {
                var record = s8.Items.FirstOrDefault(v => v.Kind is Kind.Record or Kind.RecordNoFlag && v.Class == cls && v.Items is not null);
                var code = record?.Items!.FirstOrDefault(v => v.Kind == Kind.Text && v.Bytes.Length > 0 && !Guid.TryParse(v.Text, out _))?.Text;
                if (code is null) continue;
                Heading(heading);
                Line(word, "CODE", Q(code));
            }
        }
    }
}
