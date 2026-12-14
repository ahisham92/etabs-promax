using CsiProMax.E2k;

namespace CsiProMax.ProgramFiles;

public static partial class EdbSave
{
    /// <summary>A strip overwrites line's design type and design, as ETABS 23.2 saved them (tonight's E2, 2026-12-14:
    /// CPM-ST2 Middle Strip, field 3 = 2; CPM-ST3 Design No, field 35 = 0, its line DESIGN "No" with no IGNOREPT word).
    /// Null for what no save showed: design type No Design and Ignore PT Yes on a designed strip; such a line stays
    /// unwritten and the read back names it.</summary>
    static (string Type, bool Design)? StripDesign(IReadOnlyList<string> w)
    {
        if (E2kText.Value(w, "DESIGNTYPE") is not ("Column" or "Middle") || E2kText.Value(w, "DESIGNTYPE") is not { } type) return null;
        return (E2kText.Value(w, "DESIGN"), E2kText.Value(w, "IGNOREPT")) switch
        {
            ("Yes", "No") => (type, true),
            ("No", null) => (type, false),
            _ => null,
        };
    }
}
