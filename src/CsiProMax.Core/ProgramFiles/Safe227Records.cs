using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// SAFE 22.7's own file (format 23.01) seen with ETABS 23.2's records, so that every step the writer has for ETABS serves
/// it too (Ahmed 2026-12-23: metric models are the normal case, and his SAFE files are 22.7's). Of the 233 records both
/// programs keep, only three that hold a model's objects are laid out differently, each by zeros ETABS 23.2 added. Two
/// models saved by ETABS 22.7 (the same format 23.01) and saved again by ETABS 23.2 show where, field by field:
/// a frame (format 16 for 17) has one byte fewer before its cardinal point, an area (29 for 30) no slab design record at
/// its end, a group (6 for 7) four bytes fewer at its end. A section is turned as it is read and turned back as it is
/// written; a value in a place SAFE 22.7 has not got is refused, never dropped.
/// </summary>
public static class Safe227Records
{
    const int ObjectsSection = 4, GroupsSection = 7;
    /// <summary>The bytes after a frame's automatic offset flag: 28 in format 16 (eight of them read as OffsetJ), 29 in 17.</summary>
    const int OffsetBytes = 28;

    /// <summary>SAFE 22 and 23. 23.1 (23.05) keeps the three records as ETABS 23.2 does already, so nothing is turned in it (2027-01-02).</summary>
    public static bool Is(string program, int version) => version >= 2200 && program.StartsWith("SAFE", StringComparison.Ordinal);

    /// <summary>A section just read from <paramref name="file"/>, turned when the file is SAFE 22.7's.</summary>
    public static Value Of(ProgramFile file, int section, Value values) => Is(file.Program, RecordCoverage.FormatVersion(file)) ? Up(section, values) : values;

    /// <summary>The section's frames, areas or groups as ETABS 23.2 writes them.</summary>
    public static Value Up(int section, Value values) => Turn(section, values, Up);

    /// <summary>Whether the file keeps the three records as SAFE 22.7 does.</summary>
    public static bool Turned(string program, int version) => version <= 2301 && Is(program, version);

    /// <summary>The same section as SAFE 22.7 writes it.</summary>
    public static Value Down(int section, Value values) => Turn(section, values, Down);

    static Value Turn(int section, Value values, Func<Value, Value> record)
    {
        if (section is not (ObjectsSection or GroupsSection) || values.Items is not { } lists) return values;
        // The lists stay the same objects going up (a writer keeps hold of them); going down only the copy written changes.
        return new Value
        {
            Kind = values.Kind, Name = values.Name,
            Items = lists.Select(l => l is { Kind: Kind.List, Items: { Count: > 0 } items } && items[0].Class is "Frame" or "Shell" or "Group"
                ? new Value { Kind = l.Kind, Name = l.Name, Items = l.Items!.Select(record).ToList() } : l).ToList(),
        };
    }

    static Value Up(Value r)
    {
        if (r.Items is not { } f) return r;
        switch (r.Class, r.Format)
        {
            case ("Frame", 16):
                var at = f.IndexOf(r.Field("AutoOffset")!) + 1;
                return As(r, 17, [.. f.Take(at), .. f.Skip(at).Take(8), .. Bytes(f[at + 8]), .. f.Skip(at + 9).Take(12), Zero(), .. f.Skip(at + 21)]);
            case ("Shell", 29): return As(r, 30, [.. f, new Value { Kind = Kind.GuidRecord, Name = "SlabDesign", Class = RecordReader.NothingObject }]);
            case ("Group", 6): return As(r, 7, [.. f, Zero(), Zero(), Zero(), Zero()]);
            default: return r;
        }
    }

    static Value Down(Value r)
    {
        if (r.Items is not { } f) return r;
        switch (r.Class, r.Format)
        {
            case ("Frame", 17):
                var at = f.IndexOf(r.Field("AutoOffset")!) + 1;
                Empty(r, f[at + OffsetBytes]);
                var offsetJ = new Value { Kind = Kind.Double, Name = "OffsetJ", Bytes = f.Skip(at + 8).Take(8).Select(b => (byte)b.Number).ToArray() };
                return As(r, 16, [.. f.Take(at + 8), offsetJ, .. f.Skip(at + 16).Take(12), .. f.Skip(at + OffsetBytes + 1)]);
            case ("Shell", 30):
                Empty(r, f[^1]);
                return As(r, 29, [.. f.Take(f.Count - 1)]);
            case ("Group", 7):
                foreach (var b in f.TakeLast(4)) Empty(r, b);
                return As(r, 6, [.. f.Take(f.Count - 4)]);
            default: return r;
        }
    }

    static Value As(Value r, int format, List<Value> fields) => new() { Kind = r.Kind, Name = r.Name, Class = r.Class, Format = format, Number = r.Number, Bytes = r.Bytes, Items = fields };
    static Value Zero() => new() { Kind = Kind.Byte };
    static IEnumerable<Value> Bytes(Value d) => d.Bytes.Select(b => new Value { Kind = Kind.Byte, Number = b });

    static void Empty(Value r, Value field)
    {
        if (field.Number != 0 || field.Class is not null and not RecordReader.NothingObject || field.Items is not null)
            throw new InvalidDataException($"{r.Class} {r.Field("Name")?.Text} holds something SAFE 22.7's file has no place for.");
    }
}
