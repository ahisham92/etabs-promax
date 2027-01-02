namespace CsiProMax.ProgramFiles;

/// <summary>
/// A program's own model file opened for change without the program (Ahmed 2026-12-04: the Engine changes the .edb,
/// .sdb or .fdb itself, with zero loss). Opening proves the whole file first: every section is read by the layouts and
/// written back to the same bytes, or the file is refused with the record that is not known. Only then can a section
/// be taken as values, changed, and the file written; sections not taken are written back exactly as they were read.
/// </summary>
public sealed class ProgramModel
{
    public ProgramFile File { get; }
    public RecordLayouts Layouts { get; }
    /// <summary>The file's format version times 100 (ETABS 23.05 is 2305).</summary>
    public int Version { get; }
    readonly long[] starts;
    readonly Value?[] taken;

    ProgramModel(ProgramFile file, RecordLayouts layouts)
    {
        File = file;
        Layouts = layouts;
        Version = RecordCoverage.FormatVersion(file);
        // A file with no section table (SAP2000 up to 24) is one section after the three header texts.
        starts = file.Sections ?? [HeaderEnd];
        taken = new Value?[starts.Length];
    }

    const int HeaderEnd = 51;

    public int SectionCount => starts.Length;

    /// <summary>Opens a file for change. Refused, with the reason, unless every section reads whole and writes back to
    /// the same bytes: a file that is not fully known is never changed.</summary>
    public static ProgramModel Open(ProgramFile file, RecordLayouts? layouts = null) => Open(file, layouts, false);

    internal static ProgramModel Open(ProgramFile file, RecordLayouts? layouts, bool towersAsFiled)
    {
        var model = new ProgramModel(file, layouts ?? For(file)) { TowersAsFiled = towersAsFiled };
        var failed = RecordCoverage.Check(file, model.Layouts, model.IsOlderEtabs ? model.seen : null).Where(r => !r.Same).ToList();
        if (failed.Count > 0 && model.Layouts == RecordLayouts.OlderEtabs)
        {
            // A section holding something the newest places have no room for is changed as it is, by the file's own lines.
            foreach (var r in failed) model.ownPlaces.Add(r.Section);
            failed = RecordCoverage.Check(file, RecordLayouts.For(file)).Where(r => !r.Same && model.ownPlaces.Contains(r.Section)).ToList();
        }
        if (failed.Count > 0)
            throw new InvalidDataException("This file cannot be changed without the program yet: " + string.Join("; ", failed.Select(r =>
                $"section {r.Section} {(r.Read ? "did not write back the same" : r.Stopped)}")));
        return model;
    }

    public static ProgramModel Open(string path) => Open(ProgramFile.Read(path));

    /// <summary>Opens a file only to read the sections the layouts know, without first proving the whole file: for
    /// learning from files (a pair saved by two versions) while some section of one is not known yet. Writing it still
    /// re-checks every section and refuses.</summary>
    public static ProgramModel ReadOnly(ProgramFile file, RecordLayouts? layouts = null) => new(file, layouts ?? For(file));

    /// <summary>An older ETABS file is read for change in ETABS 23.2's places, and written in its own (Ahmed 2027-01-02).</summary>
    static RecordLayouts For(ProgramFile file) => file.Layouts is null && file.Program.StartsWith("ETABS", StringComparison.Ordinal) // ETABS itself
        && RecordCoverage.FormatVersion(file) is >= 1914 and < RecordLayouts.NewestEtabs ? RecordLayouts.OlderEtabs : RecordLayouts.For(file);

    readonly HashSet<int> ownPlaces = [];
    readonly Dictionary<(string Class, int Format), int?> written = [];
    readonly HashSet<(string Class, int Format)> seen = [];

    /// <summary>The records a change of this file made that no file of its version shows, for the save to name.</summary>
    internal SortedSet<string> Assumed { get; } = new(StringComparer.Ordinal);

    /// <summary>Whether this is an older ETABS file, its records seen in ETABS 23.2's places.</summary>
    internal bool IsOlderEtabs => Layouts == RecordLayouts.OlderEtabs;

    /// <summary>The number this file writes a record of 23.2's format <paramref name="format"/> with: as it keeps its own ones, or as the files of its version
    /// do; null when that record is not known to stand for 23.2's, so it is not made.</summary>
    internal int? WrittenFormat(string cls, int format)
    {
        if (!IsOlderEtabs) return format;
        if (written.TryGetValue((cls, format), out var done)) return done;
        var own = seen.Where(k => k.Class == cls).Select(k => k.Format).ToList();
        own.AddRange(Layouts.FormatsIn(cls, Version));
        int? Of(IEnumerable<int> numbers) => numbers.Contains(format) ? format : numbers.Where(n => Layouts.Stands(cls, n, Version) == format).Select(n => (int?)n).FirstOrDefault();
        var known = Of(own);
        // No file of this version or an earlier one has the record (an added joint mass, a joint's temperature, a hinge definition, whose HingeProperty 3
        // is another record than a member's hinge, 7 to 10): the first number a later version is known by, and the save says so. Ahmed 2027-01-02: no save is refused.
        if (known is null && (own.Count == 0 || cls == "HingeProperty" && format == 3) && (Of(Layouts.FormatsAfter(cls, Version)) ?? (Layouts.Newest(cls) == format ? format : null)) is { } later)
        {
            Assumed.Add(cls);
            known = later;
        }
        return written[(cls, format)] = known;
    }

    /// <summary>Every record made or copied here gets its file's own number; one this version is not known to keep is refused by name.</summary>
    void InOwnFormat(Value value)
    {
        if (value.Absent) return;
        if (value.Class is { } cls && value.Items is not null && value.FileFormat is null && value.Kind is RecordLayouts.Kind.Record or RecordLayouts.Kind.RecordNoFlag)
        {
            if (WrittenFormat(cls!, value.Format) is not { } own) throw new InvalidDataException($"{File.Program.Trim()} {SafeVersions.Name(File)}'s file is not known to keep {cls} as it would be written ({value.Format}), so the change is not written");
            // One made field by field for 23.2 has 23.2's fields, not this version's.
            if (own != value.Format) throw new InvalidDataException($"{File.Program.Trim()} {SafeVersions.Name(File)}'s file keeps {cls} in another form than it is made in here, so the change is not written");
        }
        foreach (var v in value.Items ?? []) InOwnFormat(v);
    }

    Value Read(int section, int start, int end)
    {
        if (Layouts == RecordLayouts.OlderEtabs && !ownPlaces.Contains(section))
            try { return new RecordReader(File.Data, Layouts, Version) { Seen = seen }.ReadSection(section, start, end); }
            catch (InvalidDataException) { ownPlaces.Add(section); }
        return new RecordReader(File.Data, Layouts == RecordLayouts.OlderEtabs ? RecordLayouts.For(File) : Layouts, Version).ReadSection(section, start, end);
    }

    (int Start, int End) Bounds(int section)
    {
        if (section < 1 || section > starts.Length) throw new ArgumentOutOfRangeException(nameof(section), $"The file has sections 1 to {starts.Length}.");
        var start = (int)starts[section - 1];
        var end = section < starts.Length ? (int)starts[section] : File.Data.Length;
        return (start, end);
    }

    bool HasTowers => File.Program.StartsWith("ETABS", StringComparison.Ordinal); // ETABS itself
    /// <summary>The towers' records as the file has them, each with its own story numbers: for adding or taking out a tower.</summary>
    internal bool TowersAsFiled { get; init; }

    /// <summary>Section n (1-based) as values, to read or change. Changes are written by <see cref="Write"/>.</summary>
    public Value Section(int section)
    {
        if (taken[section - 1] is { } done) return done;
        var (start, end) = Bounds(section);
        var values = Read(section, start, end);
        if (Safe227Records.Is(File.Program, Version)) values = Safe227Records.Up(section, values);
        // Several towers: one list of stories for every step (TowerRecords); turned back as it is written.
        return taken[section - 1] = HasTowers && !TowersAsFiled ? TowerRecords.Of(() => Section(1), section, values) : values;
    }

    bool raised;

    /// <summary>An older SAP2000 file's one section with the newest version's records, to change; written in its own again.</summary>
    internal Value Raised()
    {
        if (raised) return Section(1);
        raised = true;
        return taken[0] = SapOlderRecords.UpSection(Section(1), Layouts, Version);
    }

    /// <summary>The model data with every taken section written from its values, and the section table moved to match.
    /// The header texts and the sections not taken are the bytes as read.</summary>
    public byte[] Data(out long[]? sections)
    {
        foreach (var list in started) if (list.Items is { Count: 0 }) list.Items = null;
        started.Clear();
        // The sections go back to a story number in each tower to be written, and are as they were again after it.
        int[] towers = HasTowers && !TowersAsFiled && taken[0] is { } s1 ? [.. TowerRecords.TowersOf(s1).Select(t => TowerRecords.StoriesOf(t).Count)] : [];
        void Turn(int i, Action<int, Value, IReadOnlyList<int>> how) { if (towers.Length > 1) how(i, taken[i - 1]!, towers); }
        using var data = new MemoryStream(File.Data.Length);
        data.Write(File.Data, 0, (int)starts[0]);
        var newStarts = new long[starts.Length];
        for (var i = 1; i <= starts.Length; i++)
        {
            newStarts[i - 1] = data.Position;
            if (taken[i - 1] is { } values)
            {
                if (IsOlderEtabs && !ownPlaces.Contains(i)) InOwnFormat(values);
                Turn(i, TowerRecords.Down);
                RecordReader.Write(Safe227Records.Turned(File.Program, Version) ? Safe227Records.Down(i, values) : raised ? SapOlderRecords.DownSection(values, Layouts, Version) : values, data);
                Turn(i, TowerRecords.Up);
            }
            else { var (start, end) = Bounds(i); data.Write(File.Data, start, end - start); }
        }
        sections = File.Sections is null ? null : newStarts;
        return data.ToArray();
    }

    readonly List<Value> started = [];

    /// <summary>Gives a list the file has as none an empty one to look in and add to; <see cref="Data"/> writes it as none again when nothing came in.</summary>
    internal void Started(Value list)
    {
        if (list.Items is not null) return;
        list.Items = [];
        started.Add(list);
    }

    /// <summary>The whole file, as the program writes it, with the changes made to the sections taken.</summary>
    public byte[] Write()
    {
        var data = Data(out var sections);
        if (SafeVersions.NotWritten(File) is { } why && !data.AsSpan().SequenceEqual(File.Data)) throw new InvalidDataException(why);
        if (SafeVersions.Foreign(File, data) is { } foreign) throw new InvalidDataException(foreign + ", so the change is not written");
        var copy = new ProgramFile
        {
            Program = File.Program, Version = File.Version, Version2 = File.Version2, Picture = File.Picture,
            GzipHeader = File.GzipHeader, Sections = sections, Data = data,
        };
        var bytes = copy.Write();
        // What is written must read back whole by the same layouts, or it is not written at all.
        var check = RecordCoverage.Check(ProgramFile.Read(bytes), Layouts == RecordLayouts.OlderEtabs ? RecordLayouts.For(File) : Layouts).FirstOrDefault(r => !r.Same);
        if (check is not null) throw new InvalidDataException($"The changed file does not read back whole (section {check.Section}: {check.Stopped ?? "not the same"}); it was not written.");
        return bytes;
    }

    public void Write(string path)
    {
        var bytes = Write();
        // Written beside the target first, so a failure never leaves half a model file.
        var temp = path + ".cpm-writing";
        System.IO.File.WriteAllBytes(temp, bytes);
        System.IO.File.Move(temp, path, overwrite: true);
    }
}
