namespace CsiProMax.ProgramFiles;

public static partial class EdbSave
{
    /// <summary>
    /// Objects, stories and grids written into SAFE 20.1's own file (format 19.16) by the same steps as ETABS's .EDB,
    /// derived from the records the file already holds and proven by the save's whole read-back (every section byte for
    /// byte, the model it holds against the Engine's line by line), as the other derived steps are (Safe20Derived, Ehab
    /// 2026-12-07). The SAFE every-command test on Ehab's SAFE 20.1 RC-PN save refused each of them by name only because
    /// it was not on the list (Ahmed 2026-12-17, "fix SAFE 20"). A step whose records SAFE 20.1 keeps otherwise still
    /// refuses inside the step itself, by name.
    /// </summary>
    static readonly System.Text.RegularExpressions.Regex Safe20ObjectStep = new(
        @"^new area .+ at .+: floor [^()]+$"
        + @"|^story [^:]+ height |^base .+ elevation |^delete grid line |^merge tolerance |^grid system .+: bubble size |^story .+: colour "
        + @"|^labels .+ taken again after their deletes$|^new objects take the labels ",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// Grid lines and stories written into SAFE 22.7's and 23's own file (format 23.01) by the same steps as ETABS's .EDB:
    /// they change only the grid, story and joint records and the leading fields of the frames and areas, which SAFE's
    /// formats keep where ETABS 23.2's do. Each was written into the SAFE 22.7 project files of pc-captures/safe-samples
    /// and read back as the change with every section byte for byte, the standard of SafeWrites (Ahmed 2026-12-06,
    /// 2026-12-17). New beams, columns and floors stay refused: SAFE 22.7's frames (format 16) and areas (29) have no record
    /// with nothing assigned to copy, and their later fields are not where ETABS 23.2's are.
    /// </summary>
    static readonly System.Text.RegularExpressions.Regex SafeGridStoryStep = new(
        @"^add grid line |^delete grid line |^grid system .+: bubble size |^story .+: colour |^story [^:]+ height |^base .+ elevation |^merge tolerance |^rename story ",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);
}
