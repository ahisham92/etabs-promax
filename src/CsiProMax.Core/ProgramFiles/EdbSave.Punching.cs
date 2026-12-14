using CsiProMax.E2k;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Punching shear overwrites (set_punching_overwrite; tonight's checklist 2026-12-14, 00-base and run copy: refused as
/// "the Engine's line PUNCHINGSHEAROVERWRITES ... LOCTYPE "Edge" PERIMETER ... is not written into the .EDB yet").
/// ETABS keeps a point's overwrites in the joint's PunchResults record (Joint@8 field 51). What was learnt, and why the
/// line stays refused by name:
/// - ETABS 23.2 Plus cannot set Location Edge, a user perimeter or stud rails: its table refuses the words and Plus has no
///   slab design form (E1 log, pc-captures/tonight). E1's only punching row is the defaults, which the .e2k does not hold.
/// - Ehab's ETABS 20.0.0 Ultimate saves (U2a Edge 1, U2b a four-point perimeter, U2c orthogonal stud rails; point 23,
///   2026-12-14) show where ETABS 20 keeps them: PunchResult@1 field 197 (location), 201 (user perimeter) and 205 (its
///   PunchPerimeter), 206's PunchOpenings field 11 (rebar type) and PunchResults field 42 (stud spacing). ETABS 23.2
///   writes PunchResult@3, another format (its PunchPerimeter is field 0, not 205, and it has 280 fields), so those
///   places are not ETABS 23.2's, and no 23.2 save shows the record with an overwrite set.
/// - ETABS 23.2 Ultimate's save U1 (a copy of F1, overwrites set through the table; pc-captures/tonight, 2026-12-14) shows
///   ETABS 23.2's places, all in the joint's PunchResults (Joint@8 field 51) and its PunchResult@3 at field 34:
///   location PunchResult@3 field 270 (Auto 0, Edge 1 is 2, Corner 2 is 7, so Interior 1, Edge 1..4 2..5, Corner 1..4
///   6..9 by the form's order); reinforcement PunchOpenings@1 (field 279) field 11 (None 0, Rebar Ties 1, Stud Rails 2),
///   its fy and bar diameter PunchOpenings 19 and 20 and its spacing PunchResults 42 (defaults 345, 10, 75 N-mm, already
///   in every joint); effective depth User: PunchPerimeter@1 (field 278) byte 15 set to 1 and bytes 16..23 the depth as
///   a double. EdbPunchDiscover (tests) pins this map. The writer and the reader of these lines are still to be built on
///   it, so the lines stay refused until then; U1 does not show a specified perimeter, support/load size, openings or
///   the pattern's own field, so those stay refused when the writer comes.
/// </summary>
public static partial class EdbSave
{
    static bool IsPunchingWord(string word) => word is "PUNCHINGSHEAROVERWRITES" or "PUNCHINGSHEARPERIMETER";

    /// <summary>The named refusal for a punching shear overwrite or user perimeter line of the Engine (a difference as the
    /// save plan lists it, "only in the Engine: ..."), or null for any other line.</summary>
    public static string? PunchingRefusal(string difference)
    {
        const string engine = "only in the Engine: ";
        if (!difference.StartsWith(engine, StringComparison.Ordinal)) return null;
        var t = E2kText.Tokenize(difference[engine.Length..]);
        if (t.Count < 3 || !IsPunchingWord(t[0])) return null;
        if (t[0] == "PUNCHINGSHEARPERIMETER")
            return $"the user punching perimeter at point {E2kText.Unquote(t[1])} on {E2kText.Unquote(t[2])} ({string.Join(" ", t.Skip(3))}) is not written into the .EDB by the Engine yet: no save of ETABS 23.2 shows it";
        return $"the punching shear overwrite at point {E2kText.Unquote(t[1])} on {E2kText.Unquote(t[2])} ({string.Join(" ", t.Skip(3))}) is not written into the .EDB by the Engine yet: "
            + "the fields are learnt from ETABS 23.2 Ultimate's save U1 but the writer and its read-back are not built yet";
    }
}
