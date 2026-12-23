using CsiProMax.E2k;

namespace CsiProMax.ProgramFiles;

public static partial class EdbSave
{
    /// <summary>A strip overwrites line's covers: null for From Preferences, the user's own two for COVERTYPE "User" COVERTOP 45.07
    /// COVERBOT 46.44 (OW11, 2026-12-23). Not known: a line with neither.</summary>
    static bool StripCovers(IReadOnlyList<string> w, out (double Top, double Bottom)? covers)
    {
        covers = null;
        if (E2kText.Value(w, "COVERTYPE") == "Preferences") return true;
        if (E2kText.Value(w, "COVERTYPE") != "User" || !E2kText.TryNumber(E2kText.Value(w, "COVERTOP"), out var top) || !E2kText.TryNumber(E2kText.Value(w, "COVERBOT"), out var bottom) || top < 0 || bottom < 0) return false;
        covers = (top, bottom);
        return true;
    }

    /// <summary>A strip overwrites line's design type, design and Ignore PT, as ETABS 23.2 saved them: tonight's E2
    /// (2026-12-14), CPM-ST2 Middle Strip, field 3 = 2; CPM-ST3 Design No, field 35 = 0, its line DESIGN "No" with no
    /// IGNOREPT word. S1 (2026-12-14): CPM-SA No Design, field 3 = 0 and 35 = 0, its line with no DESIGNTYPE word and
    /// DESIGN "No"; CPM-SB Column, Design Yes, Ignore PT Yes, field 36 = 1, its line IGNOREPT "Yes". Null for a line
    /// no save showed (an IGNOREPT word on a strip not designed); such a line stays unwritten
    /// and the read back names it.</summary>
    static (string Type, bool Design, bool IgnorePT)? StripDesign(IReadOnlyList<string> w)
    {
        var type = E2kText.Value(w, "DESIGNTYPE");
        return (type, E2kText.Value(w, "DESIGN"), E2kText.Value(w, "IGNOREPT")) switch
        {
            (null, "No", null) => ("No Design", false, false),
            // SAFE 20.1's None keeps Design Yes (Ehab's strip-nocross-nodesign, 2026-12-14); ETABS refuses it by name.
            (null, "Yes", "No") => ("No Design", true, false),
            ("Column" or "Middle", "Yes", "No") => (type!, true, false),
            ("Column" or "Middle", "Yes", "Yes") => (type!, true, true),
            ("Column" or "Middle", "No", null) => (type!, false, false),
            _ => null,
        };
    }
}
