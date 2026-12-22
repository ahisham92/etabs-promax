using System.Globalization;
using CsiProMax.Assistant.Etabs;

namespace CsiProMax.Assistant;

/// <summary>
/// What an older version of a program does not have, named as such (Ahmed 2026-12-05, a colleague's full test on
/// ETABS 20.0.0, SAP2000 24.0.0 and SAFE 20.1.0: "older versions go through .e2k/.s2k/.f2k; anything an older version
/// cannot take must be named, not failed and not faked"). The Engine's forms were copied from ETABS 23.2; on an older
/// program a field or table its own list (read at run time) does not have is named as not in that version, and a value
/// it writes in its own shorter words (as its own tables show them) is the same value. On 23.2 and newer a missing field
/// is still a failure: there it is a form that does not match.
/// </summary>
public static class OlderProgram
{
    /// <summary>The words <see cref="SkipAudit"/> knows a reason of this kind by.</summary>
    public const string Marker = "not in this version of";

    /// <summary>The ETABS version the Engine's forms were copied from, field by field.</summary>
    public static readonly Version FormsFrom = new(23, 2);

    /// <summary>The SAP2000 version the Engine's SAP2000 forms were copied from (pictures and saves of SAP2000 26.3 on
    /// Ahmed's PC). Measured against ETABS's 23.2, SAP2000 24 was never older, so what it has not (AssignHinge, Frame Hinge
    /// Assigns 00, SSAbsLen kept at 0.1) failed instead of being named (Ehab's SAP2000 24 probes, issue #802, 2026-12-17).</summary>
    public static readonly Version Sap2000FormsFrom = new(26, 3);

    /// <summary>The version a program's forms were copied from: SAP2000 26.3, the others ETABS 23.2 as before.</summary>
    public static Version FormsFromOf(CsiProgram program) => program.Key == CsiProgram.Sap2000.Key ? Sap2000FormsFrom : FormsFrom;

    /// <summary>The program's version as its link gives it ("" when it gives none).</summary>
    public static string VersionOf(ICsiLink link)
    {
        try { return link.Info().Version ?? ""; }
        catch (Exception ex) when (ex is EtabsException or InvalidOperationException) { return ""; }
    }

    /// <summary>True when the link's program is older than the version its forms were copied from (an unknown version is not older).</summary>
    public static bool IsOlder(ICsiLink link) => IsOlder(VersionOf(link), FormsFromOf(link.Program));

    public static bool IsOlder(string version) => IsOlder(version, FormsFrom);

    public static bool IsOlder(string version, Version formsFrom)
    {
        var digits = new string(version.TakeWhile(c => char.IsDigit(c) || c == '.').ToArray()).Trim('.');
        return Version.TryParse(digits.Contains('.') ? digits : digits + ".0", out var v) && v < formsFrom;
    }

    /// <summary>The reason for something the program's version does not have, as the report lists it.</summary>
    public static string Why(ICsiLink link, string what) =>
        $"{what}: {Marker} {link.Program.Name} ({VersionOf(link)}), by its own table and field list; the Engine's forms are {link.Program.Name} {FormsFromOf(link.Program)}'s";

    /// <summary>
    /// The words an older ETABS writes in its tables for a choice the 23.2 form names in full, each as ETABS 20.0.0's own
    /// tables of the field test's scratch model gave it (the colleague's 2026-12-05 reference data): the same choice.
    /// </summary>
    private static readonly (string Full, string Short)[] Shorter =
    [
        ("Preset P-Delta", "P-Delta"),                     // Load Case Definitions - Linear Static, StiffType
        ("Load Pattern", "Load"),                           // Load Case Definitions - Linear Static, LoadType
        ("Global X", "X"), ("Global Y", "Y"),               // Load Pattern Definitions - Auto Notional Loads, LoadDir
        ("Constant Damping", "Constant"),                   // Load Case Definitions - Damping - Modal, DampType
        ("Yield Rotation", "Yield"),                        // Hinge Definitions - Interacting M2M3 / PM2 / PM2M3, SFType
        ("Elastic-Perfectly Plastic", "EPP"),               // Hinge Definitions - Interacting PM2 / PM2M3, AxLoadDisp
        ("Elastic Perfectly Plastic", "EPP"),               // Hinge Definitions - Parametric, ShapeType
        ("Doubly Symmetric", "Double"),                     // Hinge Definitions - Interacting PM2M3, SymType
        ("User Definition", "User"),                        // Hinge Definitions - Interacting PM2M3, IntSurfType
        ("User Defined", "User"),                           // Hinge Definitions - Fiber PM2M3, FiberOpt
        ("Independent", "Independent of P and V"),          // Hinge Definitions - Parametric, DefOption
        // ETABS 20.0.0's own tables in the 0.4.114 rerun (Ehab's PC, 2026-12-13, docs/test-reports/0.4.114/RERUN-2026-12-13.md):
        ("Independent", "Independent of P"),                // Hinge Definitions - Parametric - Steel PM2M3, DefOption
        ("Z Projected", "Z Proj"),                          // SAP2000 24.0.0's Area Loads - Uniform, Dir (issue #802, 2026-12-21)
        ("+X", "X"), ("+Y", "Y"),                           // SAP2000 24.0.0's Frame Local Axes Assignments 2 - Advanced, CoordDir1 and CoordDir2 (the same)
        ("Create All Sets", "Create All"),                  // Load Pattern Definitions - Auto Wind - ASCE 7-16, ASCECase
        // ETABS 20.0.0 shows a fiber's default stress-strain curve blank in Hinge Definitions - Fiber PM3 / PM2M3, and SSC1
        // in the same table read for editing (0.4.114 rerun on Ehab's PC, 2026-12-13, edits 80 and 81).
        ("SSC1", ""),                                       // Hinge Definitions - Fiber PM3 / PM2M3, SSCurve
    ];

    /// <summary>
    /// A value the form set against the one the program holds: text the same (case aside) or the same choice in an
    /// older program's shorter words, numbers within 1e-4 of each other relatively (as the model tables are compared:
    /// ETABS 20 gives 9.8067 for 9.80665).
    /// </summary>
    public static bool Same(string want, string? got, bool older)
    {
        if (got is null) return false;
        if (double.TryParse(want, NumberStyles.Float, CultureInfo.InvariantCulture, out var a) && double.TryParse(got, NumberStyles.Float, CultureInfo.InvariantCulture, out var b))
            return Math.Abs(a - b) <= (older ? 1e-4 : 1e-6) * Math.Max(1, Math.Max(Math.Abs(a), Math.Abs(b)));
        if (string.Equals(want.Trim(), got.Trim(), StringComparison.OrdinalIgnoreCase)) return true;
        return older && Shorter.Any(p => p.Full.Equals(want.Trim(), StringComparison.OrdinalIgnoreCase) && p.Short.Equals(got.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The fields an older program does not have, named in their own line of the report (not tested, with the reason),
    /// beside the step that compared every field it does have.
    /// </summary>
    public static void Name(FieldContext ctx, ICsiLink link, string step, string table, IEnumerable<string> absent)
    {
        var list = absent.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (list.Count == 0) return;
        ctx.Skip(step + ": what this version has no field for", Why(link, $"{table}: {string.Join(", ", list.Take(30))}{(list.Count > 30 ? $" and {list.Count - 30} more" : "")}"));
    }
}
