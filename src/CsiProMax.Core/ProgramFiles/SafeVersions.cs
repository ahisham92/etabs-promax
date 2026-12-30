namespace CsiProMax.ProgramFiles;

/// <summary>
/// The SAFE versions between the ones CSI ProMax has files of (Ahmed 2026-12-30: SAFE 20.3 project models were refused).
/// A .FDB's format version is 19.16 for SAFE 20.1, 20.01 for 20.3, 23.01 for 22.7 and 23.05 for 23.1. A file of another
/// version is read by the records of the nearest of these, but only when every section then reads whole and writes back to the
/// same bytes. Read by the wrong version of these four, no SAFE file tried did so (2026-12-30).
/// </summary>
public static class SafeVersions
{
    static readonly int[] Known = [1916, 2001, 2301, 2305];
    /// <summary>The ones the Engine saves into. SAFE 20.3's as 20.1's (<see cref="Is20(string, int)"/>), every change said to be not proven.</summary>
    static readonly int[] Written = [1916, 2001, 2301, 2305];

    /// <summary>
    /// SAFE 20.1 (format 19.16), and SAFE 20.3 (20.01), whose file is written as 20.1's: of the 226 records of a 20.3 model all but eight
    /// have 20.1's format number, and an edit starts from the file's own records (2026-12-30). <see cref="Foreign"/> stops one of another version.
    /// </summary>
    public static bool Is20(string program, int version) => version is 1916 or 2001 && program.StartsWith("SAFE", StringComparison.Ordinal);
    public static bool Is20(ProgramFile file) => file.ReadAs is null && IsSafe(file) && Is20(file.Program, RecordCoverage.FormatVersion(file));
    /// <summary>SAFE 20.3's own file: no save of SAFE's shows a change to one, so every change is said to be not proven.</summary>
    public static bool Is203(ProgramFile file) => file.ReadAs is null && IsSafe(file) && RecordCoverage.FormatVersion(file) == 2001;

    /// <summary>The records SAFE 20.3 keeps in another format than SAFE 20.1, with its own number. A frame is in
    /// format 14 in Ehab's twenty SAFE 20.3.0 models and 15 in another: a file keeps its own.</summary>
    static readonly Dictionary<string, int[]> Own203 = new(StringComparer.Ordinal)
    {
        ["Frame"] = [14, 15], ["AreaHingeProperty"] = [3], ["ConcretePreferences"] = [14], ["ConcreteSlabPreferences"] = [13], ["CrackSec"] = [5], ["SteelPreferences"] = [13], ["WallLegArray"] = [4],
    };

    /// <summary>A record of a changed SAFE 20.3 file that is not in the format SAFE 20.3 keeps it in, or null: SAFE closes on such a file.</summary>
    public static string? Foreign(ProgramFile was, byte[] changed)
    {
        if (!Is203(was)) return null;
        var own = RecordScan.Kinds(was.Data).GroupBy(k => k.Class, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Select(k => k.Format).ToHashSet(), StringComparer.Ordinal);
        var wrong = RecordScan.Kinds(changed).FirstOrDefault(k => own.TryGetValue(k.Class, out var formats) ? !formats.Contains(k.Format) : Own203.TryGetValue(k.Class, out var known) && !known.Contains(k.Format));
        return wrong is null ? null : $"SAFE 20.3 does not keep {wrong.Class} in format {wrong.Format}";
    }

    static bool IsSafe(ProgramFile file) => file.Program.StartsWith("SAFE", StringComparison.Ordinal);

    /// <summary>The program version a SAFE file's header names, for a message ("20.3.0").</summary>
    public static string Name(ProgramFile file)
    {
        // The text with three numbers is the program's own version; the other is the file format's.
        var texts = new[] { file.Version2.Trim(), file.Version.Trim() };
        return texts.FirstOrDefault(t => t.Count(c => c == '.') == 2) ?? texts.FirstOrDefault(t => t.Length > 0) ?? "?";
    }

    /// <summary>Why the Engine does not change this file, or null when it does.</summary>
    public static string? NotWritten(ProgramFile file) =>
        !IsSafe(file) || file.ReadAs is null && Written.Contains(RecordCoverage.FormatVersion(file)) ? null
            : $"the Engine reads SAFE {Name(file)}'s own file but does not write it yet: no file SAFE {Name(file)} itself saved after a change proves how it keeps one";

    /// <summary>The version a file is read by when it is not its own, as its header would say it ("20.01"); null for its own.</summary>
    public static string? Nearest(ProgramFile file) => file.ReadAs is { } near ? $"{near / 100}.{near % 100:00}" : null;

    /// <summary>Sets which version's records a SAFE file newer than 20.1 is read by, when CSI ProMax has no file of its own
    /// version (<see cref="ProgramFile.Read(byte[])"/> calls it). When none reads the whole file, it is
    /// the one that reads the most of it, so the refusal names what is really not known; the file is refused either way.</summary>
    internal static void Settle(ProgramFile file)
    {
        if (!IsSafe(file) || file.ReadAs is not null || file.Sections is null) return;
        int own;
        try { own = RecordCoverage.FormatVersion(file); } catch (InvalidDataException) { return; }
        if (own < Known[0] || Known.Contains(own)) return;
        var layouts = RecordLayouts.Shipped(file.Program);
        (int? By, int Not) best = (null, NotRead());
        foreach (var near in Known.OrderBy(k => Math.Abs(k - own)))
        {
            if (best.Not == 0) break;
            file.ReadAs = near;
            if (NotRead() is var not && not < best.Not) best = (near, not);
        }
        file.ReadAs = best.By;

        int NotRead() => RecordCoverage.Check(file, layouts).Count(r => !r.Same);
    }
}
