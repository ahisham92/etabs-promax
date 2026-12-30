namespace CsiProMax.ProgramFiles;

/// <summary>
/// The versions CSI ProMax has files of, and the ones between them (SAFE: Ahmed 2026-12-30, SAFE 20.3 project models were
/// refused; ETABS and SAP2000: "Proceed with other programs same way", Ahmed the same day). A SAFE file's format version is
/// 19.16 for SAFE 20.1, 20.01 for 20.3, 23.01 for 22.7 and 23.05 for 23.1; ETABS goes from 19.14 (20.0) to 23.05 (23.2) and
/// SAP2000 from 20.00 (20.0) to 26.22 (26.3). A file of another version is read by the records of the nearest of its program's,
/// but only when every section then reads whole and writes back to the same bytes. Read by the wrong version of SAFE's four,
/// no SAFE file tried did so (2026-12-30).
/// </summary>
public static class SafeVersions
{
    /// <summary>The file formats of each program a real file of which is read whole and written back to the same bytes.</summary>
    static readonly Dictionary<string, int[]> KnownOf = new(StringComparer.OrdinalIgnoreCase)
    {
        ["SAFE"] = [1916, 2001, 2301, 2305],
        ["ETABS"] = [1914, 1916, 2001, 2004, 2105, 2120, 2121, 2205, 2206, 2240, 2250, 2300, 2301, 2302, 2305], // ETABS itself
        ["SAP2000"] = [2000, 2001, 2100, 2211, 2300, 2301, 2303, 2400, 2401, 2404, 2405, 2510, 2511, 2513, 2514, 2621, 2622],
    };

    /// <summary>The ones the Engine saves into. The others are read whole, but no save of that version's own shows a change yet
    /// (SAFE 20.3's among them).</summary>
    static readonly Dictionary<string, int[]> WrittenOf = new(StringComparer.OrdinalIgnoreCase)
    {
        ["SAFE"] = [1916, 2301, 2305],
        ["ETABS"] = [1914, 2001, 2120, 2301, 2305], // ETABS itself
        ["SAP2000"] = [2622],
    };

    static string? Program(ProgramFile file) => KnownOf.Keys.FirstOrDefault(k => file.Program.StartsWith(k, StringComparison.OrdinalIgnoreCase));

    static int? Own(ProgramFile file)
    {
        try { return RecordCoverage.FormatVersion(file); } catch (InvalidDataException) { return null; }
    }

    /// <summary>The program version a file's header names, for a message ("20.3.0").</summary>
    public static string Name(ProgramFile file)
    {
        // The text with three numbers is the program's own version; the other is the file format's.
        var texts = new[] { file.Version2.Trim(), file.Version.Trim() };
        return texts.FirstOrDefault(t => t.Count(c => c == '.') == 2) ?? texts.FirstOrDefault(t => t.Length > 0) ?? "?";
    }

    /// <summary>Why the Engine does not change this file, or null when it does.</summary>
    public static string? NotWritten(ProgramFile file) =>
        Program(file) is not { } program || Own(file) is not { } own || file.ReadAs is null && WrittenOf[program].Contains(own) ? null
            : $"the Engine reads {program} {Name(file)}'s own file but does not write it yet: no file {program} {Name(file)} itself saved after a change proves how it keeps one. Save As writes its text file instead";

    /// <summary>The version a file is read by when it is not its own, as its header would say it ("20.01"); null for its own.</summary>
    public static string? Nearest(ProgramFile file) => file.ReadAs is { } near ? $"{near / 100}.{near % 100:00}" : null;

    /// <summary>Whether CSI ProMax has a file of this very version, so its records are proven and not only fitting.</summary>
    public static bool Proven(ProgramFile file) => file.ReadAs is null && Program(file) is { } program && Own(file) is { } own && KnownOf[program].Contains(own);

    /// <summary>What to say when a file of a version there is no file of was opened; empty for a proven one.</summary>
    public static string NotProvenSaid(ProgramFile file) => Proven(file) || Program(file) is not { } program ? ""
        : $". CSI ProMax has no file of this version to compare with, so it was read as {program} file format {Nearest(file) ?? "of its own number"}, which fits it byte for byte: check the model against {program}";

    /// <summary>Sets which version's records a file of version 20 or newer is read by, when CSI ProMax has no file of its own
    /// version (<see cref="ProgramFile.Read(byte[])"/> calls it). When none reads the whole file, it is
    /// the one that reads the most of it, so the refusal names what is really not known; the file is refused either way.</summary>
    internal static void Settle(ProgramFile file)
    {
        // A SAP2000 file has no section table; SAFE's and ETABS's without one are older than version 20.
        if (Program(file) is not { } program || file.ReadAs is not null || file.Sections is null && program != "SAP2000") return;
        var known = KnownOf[program];
        if (Own(file) is not { } own || own < known[0] || known.Contains(own)) return;
        var layouts = RecordLayouts.Shipped(file.Program);
        (int? By, int Not) best = (null, NotRead());
        foreach (var near in known.OrderBy(k => Math.Abs(k - own)))
        {
            if (best.Not == 0) break;
            file.ReadAs = near;
            if (NotRead() is var not && not < best.Not) best = (near, not);
        }
        file.ReadAs = best.By;

        int NotRead() => RecordCoverage.Check(file, layouts).Count(r => !r.Same);
    }
}
