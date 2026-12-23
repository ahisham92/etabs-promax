using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A new waffle slab property (FS21 of pc-captures/tonight FINALSAVES, ETABS 23.2, 2026-12-16; EdbEdits.Waffle.cs): from a
/// plain slab, given its slab thickness and ribs in the words the Engine writes them (OVERALLDEPTH, SLABRIBWIDTHTOP,
/// SLABRIBWIDTHBOTTOM, SLABRIBSPACINGDIR1, SLABRIBSPACINGDIR2). A waffle slab missing one of them is refused by name.
/// </summary>
public static partial class EdbSave
{
    public static EdbEdits.WaffleRibs? WaffleRibsOf(ShellSection sp) =>
        sp.Number("OVERALLDEPTH") is { } depth && sp.Number("SLABRIBWIDTHTOP") is { } top && sp.Number("SLABRIBWIDTHBOTTOM") is { } bottom
            && sp.Number("SLABRIBSPACINGDIR1") is { } one && sp.Number("SLABRIBSPACINGDIR2") is { } two
            ? new EdbEdits.WaffleRibs(depth, top, bottom, one, two) : null;
}
