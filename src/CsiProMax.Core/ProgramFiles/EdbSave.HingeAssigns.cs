using System.Text.RegularExpressions;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A frame's auto hinge as the Engine's assign_frame_data hinge_lines gives it and as ETABS 23.2 writes the same hinge:
/// ETABS adds its defaults to an ASCE 41-17 concrete hinge, STRLIMRATIO 1.1, LENGTHOWTYPE "None" and SAVEINDIVFIBER
/// "No", and a HYSTYPE "Isotropic" line for the frame (its own exports: pc-captures/edb-named-sets N04 on B608, edits4 410
/// on B1 and 410b on C1). The written hinge read back with them, the Engine's line without them, and the save was refused
/// on its own read-back (every-option rerun 2026-12-15 on 00-base and the run copy: assign_frame_data hinge_lines). The
/// two are compared without those defaults; any other value of them is still a difference.
/// </summary>
public static partial class EdbSave
{
    static readonly Regex AsceConcreteHinge = new(@"^HINGEASSIGN ""[^""]*"" ""[^""]*"" AUTOHINGETYPE ""ASCE41-17"" TABLEITEM ""Concrete [^""]*""", RegexOptions.CultureInvariant);
    static readonly Regex IsotropicOnly = new(@"^HINGEASSIGN ""[^""]*"" ""[^""]*"" HYSTYPE ""Isotropic""$", RegexOptions.CultureInvariant);

    /// <summary>A HINGEASSIGN line without ETABS's defaults of an ASCE 41-17 concrete hinge; "" for the default
    /// hysteresis line alone. Other lines as they are.</summary>
    static string HingeNormal(string line)
    {
        if (!line.StartsWith("HINGEASSIGN ", StringComparison.Ordinal)) return line;
        if (IsotropicOnly.IsMatch(line)) return "";
        if (!AsceConcreteHinge.IsMatch(line)) return line;
        return Regex.Replace(line, @" (STRLIMRATIO 1\.1|LENGTHOWTYPE ""None""|SAVEINDIVFIBER ""No"")(?= |$)", "");
    }
}
