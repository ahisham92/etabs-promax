namespace CsiProMax.ProgramFiles;

/// <summary>
/// A frame given a frame auto select list, as ETABS 23.2 saved one in FP1 (2026-12-14; found 2026-12-23): Section holds the
/// size the frame is analysed with, the list's own start (W24X94 of A-LatBm), and the 8 bytes after it start with the
/// list's place among the frame sections. A frame on a plain section has 0 there. ETABS 20.2's default steel model, saved
/// by 23.2 (older-pairs), has all 232 frames so: A-LatBm, A-CompBm and A-LatCol in its .$et. The number after the end
/// joints' kinds (field 11) is the design it gets: 1 steel, 2 concrete, 3 composite beam.
/// </summary>
public sealed partial class EdbEdits
{
    const int FAutoList = FSection + 1, FDesignProcedure = 11;

    /// <summary>The place, from 1, of the auto select list a frame is given; 0 for a plain section.</summary>
    internal static int AutoListOf(Value frame) => frame.Items is { Count: > FAutoList } f ? (int)BitConverter.DoubleToInt64Bits(f[FAutoList].Double) : 0;

    // The list's own start section, two places before the list: the place then the number of sections.
    static Value? AutoSelectStart(Value section)
        => section.Field("AutoSelectList") is { Items.Count: > 0 } list ? section.Items![section.Items.IndexOf(list) - 2] : null;

    void GiveSection(List<Value> frame, int section)
    {
        var given = Model.Section(PropertiesSection).Field("FrameSections")!.Items![section - 1];
        var start = AutoSelectStart(given);
        if (start is { Number: <= 0 }) throw NoTemplate("the size an auto select list starts at");
        frame[FSection].Number = start?.Number ?? section;
        // A steel section on a frame copied from a concrete one, or the other way: its own design (FP1's 1 beside B1's 2).
        // Its material's type says which: its place (field 6) is 1 for a steel only where the steel is first in the list, as in FP1.
        var design = frame[FDesignProcedure];
        var type = MaterialTypeAt((int)given.Items![FrameSectionMaterial].Number);
        if (type == SteelType && design.Number == 2) design.Number = 1;
        else if (type == ConcreteType && design.Number is (1 or 3)) design.Number = 2;
        SetDouble(frame[FAutoList], start is null ? 0 : BitConverter.Int64BitsToDouble(section));
    }
}
