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
        ["SAFE"] = [1909, 1916, 2001, 2301, 2305],
        ["ETABS"] = [1914, 1916, 1918, 2001, 2004, 2103, 2105, 2120, 2121, 2205, 2206, 2240, 2250, 2300, 2301, 2302, 2305], // ETABS itself
        ["SAP2000"] = [2000, 2001, 2100, 2105, 2211, 2300, 2301, 2303, 2400, 2401, 2403, 2404, 2405, 2510, 2511, 2513, 2514, 2621, 2622],
    };

    /// <summary>
    /// SAFE 20.1 (format 19.16), and SAFE 20.3 (20.01), whose file is written as 20.1's: of the 226 records of a 20.3 model all but eight
    /// have 20.1's format number, and an edit starts from the file's own records (2026-12-30). SAFE 20.0 and 21 are written the same way, SAFE 22 and
    /// 23 as 22.7 (<see cref="Safe227Records.Is"/>; Ahmed 2027-01-02: "we need to save to the version it is", "opening and saving should be the same
    /// for safe as well"). <see cref="Foreign"/> stops a record of another version.
    /// </summary>
    public static bool Is20(string program, int version) => version is >= 1909 and < 2200 && program.StartsWith("SAFE", StringComparison.Ordinal);
    public static bool Is20(ProgramFile file) => IsSafe(file) && Own(file) is not null && Is20(file.Program, RecordCoverage.FormatVersion(file));
    /// <summary>A SAFE file of a version no save of SAFE's own shows a change in (all but 20.1, 22.7 and 23.1), so every change is said to be not proven.</summary>
    public static bool Unchecked(ProgramFile file) => IsSafe(file) && !(file.ReadAs is null && Own(file) is 1916 or 2301 or 2305);

    /// <summary>The records SAFE 20.3 keeps in another format than SAFE 20.1, with its own number. A frame is in
    /// format 14 in Ehab's twenty SAFE 20.3.0 models and 15 in another: a file keeps its own.</summary>
    static readonly Dictionary<string, int[]> Own203 = new(StringComparer.Ordinal)
    {
        ["Frame"] = [14, 15], ["AreaHingeProperty"] = [3], ["ConcretePreferences"] = [14], ["ConcreteSlabPreferences"] = [13], ["CrackSec"] = [5], ["SteelPreferences"] = [13], ["WallLegArray"] = [4],
    };

    /// <summary>A record of a changed file of an <see cref="Unchecked"/> SAFE version that is not in the format the file, or SAFE 20.3, keeps it in, or
    /// null: SAFE closes on such a file.</summary>
    public static string? Foreign(ProgramFile was, byte[] changed)
    {
        if (!Unchecked(was)) return null;
        var is203 = was.ReadAs is null && Own(was) == 2001;
        var own = RecordScan.Kinds(was.Data).GroupBy(k => k.Class, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Select(k => k.Format).ToHashSet(), StringComparer.Ordinal);
        var wrong = RecordScan.Kinds(changed).FirstOrDefault(k => own.TryGetValue(k.Class, out var formats) ? !formats.Contains(k.Format) : is203 && Own203.TryGetValue(k.Class, out var known) && !known.Contains(k.Format));
        return wrong is null ? null : $"SAFE {Name(was)} does not keep {wrong.Class} in format {wrong.Format}";
    }

    /// <summary>The ones the Engine saves into; SAFE's all, also a version read by the ones beside it (<see cref="Unchecked"/>: every change said
    /// to be not proven). The others are read whole, but no save of that version's own shows a change yet.</summary>
    static readonly Dictionary<string, int[]> WrittenOf = new(StringComparer.OrdinalIgnoreCase)
    {
        // Every version, each in its own records (Ahmed 2027-01-02: "save to the version it is"): RecordLayouts.Stands.
        ["ETABS"] = [1914, 1916, 1918, 2001, 2004, 2103, 2105, 2120, 2121, 2205, 2206, 2240, 2250, 2300, 2301, 2302, 2305], // ETABS itself
        ["SAP2000"] = [2001, 2100, 2105, 2211, 2300, 2301, 2303, 2400, 2401, 2403, 2404, 2405, 2510, 2511, 2513, 2514, 2621, 2622], // each in its own records (SapOlderRecords)
    };

    static string? Program(ProgramFile file) => KnownOf.Keys.FirstOrDefault(k => file.Program.StartsWith(k, StringComparison.OrdinalIgnoreCase));

    static bool IsSafe(ProgramFile file) => file.Program.StartsWith("SAFE", StringComparison.Ordinal);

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
        Program(file) is not { } program || program == "SAFE" || Own(file) is not { } own || (file.ReadAs is null || program == "ETABS" && file.Layouts is null) && WrittenOf[program].Contains(own) ? null
            : $"the Engine reads {program} {Name(file)}'s own file but does not write it yet: no file {program} {Name(file)} itself saved after a change proves how it keeps one. Save As writes its text file instead";

    /// <summary>The version a file is read by when it is not its own, as its header would say it ("20.01"); null for its own.</summary>
    public static string? Nearest(ProgramFile file) => file.ReadAs is { } near ? $"{near / 100}.{near % 100:00}" : null;

    /// <summary>Whether CSI ProMax has a file of this very version, so its records are proven and not only fitting.</summary>
    public static bool Proven(ProgramFile file) => file.ReadAs is null && Program(file) is { } program && Own(file) is { } own && KnownOf[program].Contains(own);

    /// <summary>What to say when a file of a version there is no file of was opened; empty for a proven one.</summary>
    public static string NotProvenSaid(ProgramFile file) => Proven(file) || Program(file) is not { } program ? ""
        : $". CSI ProMax has no file of this version to compare with, so it was read as {program} file format {Nearest(file) ?? "of its own number"}{(file.ReadAlsoAs is { } also ? $" and {also / 100}.{also % 100:00} together" : "")}, which fits it byte for byte: check the model against {program}";

    /// <summary>Sets which version's records a file of version 20 or newer is read by, when CSI ProMax has no file of its own
    /// version (<see cref="ProgramFile.Read(byte[])"/> calls it): the nearest that reads all of it, or the two beside it together,
    /// each changed record as the one or the other keeps it. When nothing reads the whole file, it is the version that reads the
    /// most of it, so the refusal names what is really not known; the file is refused either way.</summary>
    internal static void Settle(ProgramFile file)
    {
        // A SAP2000 file has no section table; SAFE's and ETABS's without one are older than version 20.
        if (Program(file) is not { } program || file.ReadAs is not null || file.Sections is null && program != "SAP2000") return;
        if (Own(file) is { } own && own >= KnownOf[program][0] && !KnownOf[program].Contains(own)) Settle(file, own, KnownOf[program]);
    }

    /// <summary>The same as if CSI ProMax had no file of this file's own version, though it has: the test of how well the versions
    /// beside a missing one stand in for it.</summary>
    public static void SettleWithoutOwn(ProgramFile file)
    {
        if (Program(file) is { } program && file.ReadAs is null && Own(file) is { } own) Settle(file, own, [.. KnownOf[program].Where(k => k != own)], hidden: true);
    }

    /// <summary>With the versions there are files of, and their layouts (a test gives its own).</summary>
    public static void Settle(ProgramFile file, int own, int[] known, bool hidden = false, RecordLayouts? of = null)
    {
        var layouts = of ?? RecordLayouts.Shipped(file.Program);
        // Its own number reads it by what the layouts say in general; not when its own lines are to be left out.
        ((int? By, int Not) best, var came) = ((null, hidden ? int.MaxValue : NotRead()), hidden ? -1 : Came());
        if (best.Not == 0) return;
        foreach (var near in known.OrderBy(k => Math.Abs(k - own)))
        {
            file.ReadAs = near;
            // As many sections not read: the version that comes furthest in the first of them names what is really not known (a SAP2000 file is one section).
            if (NotRead() is var not && not < best.Not || not == best.Not && Came() > came) (best, came) = ((near, not), Came());
            if (best.Not == 0) break;
        }
        file.ReadAs = best.By;
        // Newer than any there is a file of: once more, with each record newer than known tried as the newest known.
        if (best.Not != 0 && own > known.Max())
        {
            var newer = layouts.Ahead();
            file.ReadAs = known.Max();
            if (RecordCoverage.Check(file, newer).All(r => r.Same)) { file.Layouts = newer; return; }
            file.ReadAs = best.By;
        }
        if (best.Not == 0 || known.Where(k => k < own).DefaultIfEmpty(0).Max() is not (> 0 and var low) || known.Where(k => k > own).DefaultIfEmpty(0).Min() is not (> 0 and var high)) return;
        (int, int)[] pairs = high - own < own - low ? [(high, low), (low, high)] : [(low, high), (high, low)];
        // SAFE's layouts lie over ETABS's, and ETABS has files of versions SAFE has none of (21.03 and 21.20 are SAFE 21.1's and 21.2's formats
        // too): what the two share as ETABS of the nearest version keeps it, and what only SAFE has as the SAFE beside it does (2027-01-02).
        if (IsSafe(file))
            pairs = [.. pairs, .. KnownOf["ETABS"].Where(k => k > low && k < high && !(hidden && k == own)).OrderBy(k => Math.Abs(k - own)).SelectMany(k => new[] { (k, low), (k, high) })]; // ETABS itself
        foreach (var (near, other) in pairs)
            if (Together(file, layouts, near, other) is { } both)
            {
                (file.ReadAs, file.ReadAlsoAs, file.Layouts) = (near, other, both);
                return;
            }
        file.ReadAs = best.By;

        int NotRead() => RecordCoverage.Check(file, layouts).Count(r => !r.Same);
        int Came()
        {
            for (var s = 1; s <= (file.Sections?.Length ?? 1); s++) if (RecordCoverage.Try(file, layouts, s) is (false, var reached)) return reached;
            return int.MaxValue;
        }
    }

    /// <summary>The layouts of <paramref name="near"/> with the records taken as <paramref name="other"/> has them that make the file
    /// read whole, or null. A wrong record stops the reading soon after it, so the choice that brings it furthest is taken, one after
    /// another; two at once where one alone brings it no further.</summary>
    static RecordLayouts? Together(ProgramFile file, RecordLayouts layouts, int near, int other)
    {
        file.ReadAs = near;
        var choices = layouts.Differing(near, other);
        var taken = new HashSet<RecordLayouts.Choice>();
        var sections = file.Sections?.Length ?? 1;
        for (var section = 1; section <= sections; section++)
        {
            var (now, asked) = Try(taken, section);
            while (!now.Same)
            {
                // Only a record the reading came to can have stopped it.
                var open = choices.Where(c => c.Class == "Section" ? c.Format == section : asked.Contains(c.Class)).ToList();
                var next = Furthest(open.Select(c => new[] { c })) ?? Furthest(open.SelectMany((c, i) => open.Skip(i + 1).Select(d => new[] { c, d })));
                if (next is null) return null;
                Turn(taken, next);
                (now, asked) = Try(taken, section);
            }

            RecordLayouts.Choice[]? Furthest(IEnumerable<RecordLayouts.Choice[]> of)
            {
                RecordLayouts.Choice[]? found = null;
                var reached = now.Reached;
                foreach (var turn in of)
                {
                    var with = new HashSet<RecordLayouts.Choice>(taken);
                    Turn(with, turn);
                    var (got, _) = Try(with, section);
                    if (got.Same) return turn;
                    if (got.Reached > reached) (found, reached) = (turn, got.Reached);
                }
                return found;
            }
        }
        // A choice taken for one section holds for all.
        var both = layouts.Between(near, other, taken);
        return RecordCoverage.Check(file, both).All(r => r.Same) ? both : null;

        ((bool Same, int Reached) Got, HashSet<string> Asked) Try(HashSet<RecordLayouts.Choice> with, int section)
        {
            var made = layouts.Between(near, other, with);
            return (RecordCoverage.Try(file, made, section), made.Asked!);
        }

        static void Turn(HashSet<RecordLayouts.Choice> set, RecordLayouts.Choice[] choices)
        {
            foreach (var c in choices) if (!set.Remove(c)) set.Add(c);
        }
    }
}
