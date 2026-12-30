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
    public static ProgramModel Open(ProgramFile file, RecordLayouts? layouts = null)
    {
        var model = new ProgramModel(file, layouts ?? RecordLayouts.Shipped(file.Program));
        var failed = RecordCoverage.Check(file, model.Layouts).Where(r => !r.Same).ToList();
        if (failed.Count > 0)
            throw new InvalidDataException("This file cannot be changed without the program yet: " + string.Join("; ", failed.Select(r =>
                $"section {r.Section} {(r.Read ? "did not write back the same" : r.Stopped)}")));
        return model;
    }

    public static ProgramModel Open(string path) => Open(ProgramFile.Read(path));

    /// <summary>Opens a file only to read the sections the layouts know, without first proving the whole file: for
    /// learning from files (a pair saved by two versions) while some section of one is not known yet. Writing it still
    /// re-checks every section and refuses.</summary>
    public static ProgramModel ReadOnly(ProgramFile file, RecordLayouts? layouts = null) => new(file, layouts ?? RecordLayouts.Shipped(file.Program));

    (int Start, int End) Bounds(int section)
    {
        if (section < 1 || section > starts.Length) throw new ArgumentOutOfRangeException(nameof(section), $"The file has sections 1 to {starts.Length}.");
        var start = (int)starts[section - 1];
        var end = section < starts.Length ? (int)starts[section] : File.Data.Length;
        return (start, end);
    }

    /// <summary>Section n (1-based) as values, to read or change. Changes are written by <see cref="Write"/>.</summary>
    public Value Section(int section)
    {
        if (taken[section - 1] is { } done) return done;
        var (start, end) = Bounds(section);
        var values = new RecordReader(File.Data, Layouts, Version).ReadSection(section, start, end);
        return taken[section - 1] = Safe227Records.Is(File.Program, Version) ? Safe227Records.Up(section, values) : values;
    }

    /// <summary>The model data with every taken section written from its values, and the section table moved to match.
    /// The header texts and the sections not taken are the bytes as read.</summary>
    public byte[] Data(out long[]? sections)
    {
        using var data = new MemoryStream(File.Data.Length);
        data.Write(File.Data, 0, (int)starts[0]);
        var newStarts = new long[starts.Length];
        for (var i = 1; i <= starts.Length; i++)
        {
            newStarts[i - 1] = data.Position;
            if (taken[i - 1] is { } values) RecordReader.Write(Safe227Records.Is(File.Program, Version) ? Safe227Records.Down(i, values) : values, data);
            else { var (start, end) = Bounds(i); data.Write(File.Data, start, end - start); }
        }
        sections = File.Sections is null ? null : newStarts;
        return data.ToArray();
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
        var check = RecordCoverage.Check(ProgramFile.Read(bytes), Layouts).FirstOrDefault(r => !r.Same);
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
