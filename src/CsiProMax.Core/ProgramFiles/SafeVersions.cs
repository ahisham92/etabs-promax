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
    /// <summary>The ones the Engine saves into. SAFE 20.3's is read whole, but no save of SAFE 20.3's own shows a change yet.</summary>
    static readonly int[] Written = [1916, 2301, 2305];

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
