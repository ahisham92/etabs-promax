namespace CsiProMax.ProgramFiles;

public sealed partial class EdbEdits
{
    /// <summary>
    /// Define > Story Data's base elevation (define_stories base_elevation, STORY "Base" ELEV): refused by name. The one
    /// save of ETABS's own, FS18 of 2026-12-16 (E6 with Base from 0 to -1000 mm by the API's Story.SetElevation), moved
    /// only the base: its record, its joints' Z, the frames and walls on them (lengths, edges, wall areas and polar
    /// moments), while every other story kept its record, height and joints. ETABS's own text of FS18 then says Story1
    /// HEIGHT 3000 over a base at -1000, so the stories read 1000 lower than their joints stand. The Engine keeps the
    /// heights and moves every story with the base. Written FS18's way (it can be, to the 16th digit), the Engine read
    /// the file back with Story2 at 5000 and its joints at 6000, and every later change on that story was refused
    /// (every-option rerun on 00-base, 2026-12-16). No save shows the whole building moved, so it is not written.
    /// </summary>
    public void SetBaseElevation(double elevation) =>
        throw Refused($"the base elevation to {N(elevation)}: ETABS 23.2's own save of it (FS18) moves only the base and keeps every story's record, so its stories then read lower than their joints; the Engine moves every story with the base, and no save shows that");
}
