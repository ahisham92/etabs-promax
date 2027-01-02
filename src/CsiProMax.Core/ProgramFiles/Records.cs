using System.Buffers.Binary;
using System.Text;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// One value read from a program file by its layout: a number, a text, a record with its fields, or a list. Numbers
/// with a fraction and text are kept as the bytes the program wrote, so a value written back unchanged is the same
/// bytes (a -0 or a text in another code page stays as it was).
/// </summary>
public sealed class Value
{
    // A large model has a hundred million of these (a model of 34 MB took 1 GB, one of 183 MB over 13 GB, 2026-12-31), so a
    // value holds only its name, one number and one object: its bytes, its items, or More when it needs both or a rarer thing.
    // The 8 or 4 bytes of a number with a fraction stand in the number itself until somebody asks for them as bytes.
    readonly byte kind;
    readonly bool absent;
    bool inside;
    long number;
    object? held;

    sealed class More
    {
        public byte[]? Bytes;
        public List<Value>? Items, After;
        public string? Class;
        public int Format, Rows, Columns, Depth, Pad;
        public int? FileFormat;
        public long Number;
        public Packed? Packed;
    }

    More? Rare => held as More;
    More Own() => held as More ?? (More)(held = new More { Bytes = held as byte[], Items = held as List<Value> });

    public Kind Kind { get => (Kind)kind; init => kind = checked((byte)value); }
    public string? Name { get; init; }
    /// <summary>A whole number (b, h, i, q).</summary>
    public long Number
    {
        get => inside ? Rare?.Number ?? 0 : number;
        set { if (inside) { if (value != 0 || Rare is not null) Own().Number = value; } else number = value; }
    }
    /// <summary>The bytes of a d, f, s or x field.</summary>
    public byte[] Bytes
    {
        get
        {
            if ((held as byte[] ?? Rare?.Bytes) is { } own) return own;
            if (!inside) return [];
            var bytes = new byte[Kind == Kind.Single ? 4 : 8];
            Put(bytes);
            Bytes = bytes; // kept, so a change made in it is a change of this value
            return bytes;
        }
        set { if (held is null && !inside && value.Length == 0) return; if (held is null or byte[]) held = value; else Own().Bytes = value; }
    }
    /// <summary>A number with a fraction from the file's bytes, kept without an array of its own.</summary>
    internal static Value Fraction(Field f, ReadOnlySpan<byte> bytes) => new()
    {
        Kind = f.Kind, Name = f.Name, inside = true,
        number = f.Kind == Kind.Single ? BinaryPrimitives.ReadInt32LittleEndian(bytes) : BinaryPrimitives.ReadInt64LittleEndian(bytes),
    };
    void Put(Span<byte> to) { if (Kind == Kind.Single) BinaryPrimitives.WriteInt32LittleEndian(to, (int)number); else BinaryPrimitives.WriteInt64LittleEndian(to, number); }
    /// <summary>The bytes written into a file, without making an array for a number read and never changed.</summary>
    internal void WriteBytes(Stream output)
    {
        if (!inside || held is byte[] || Rare?.Bytes is not null) { output.Write(Bytes); return; }
        Span<byte> bytes = stackalloc byte[Kind == Kind.Single ? 4 : 8];
        Put(bytes);
        output.Write(bytes);
    }
    /// <summary>A record: its class and format number. Null when the program wrote "no record" (a 0 byte).</summary>
    public string? Class { get => Rare?.Class; init { if (value is not null) Own().Class = value; } }
    public int Format { get => Rare?.Format ?? 0; init { if (value != 0) Own().Format = value; } }

    /// <summary>The number the file itself gives the record, when it is newer than any known and was read as <see cref="Format"/>.</summary>
    public int? FileFormat { get => Rare?.FileFormat; init { if (value is not null) Own().FileFormat = value; } }
    /// <summary>Gives a record made here the number its file writes it with.</summary>
    internal void WriteAs(int format) => Own().FileFormat = format;

    /// <summary>The fields of a record or group, the items of a list or table, the fields of a Z(...); null when the
    /// list, table or record is not there (the program wrote 0).</summary>
    public List<Value>? Items
    {
        get
        {
            if (held as List<Value> is { } own) return own;
            if (Rare is not { } rare) return null;
            if (rare.Packed is not null)
                lock (rare)
                    if (rare.Packed is { } packed) { rare.Items = packed.Fields(); rare.Packed = null; }
            return rare.Items;
        }
        set { if (held is null or List<Value>) held = value; else { var rare = Own(); lock (rare) { rare.Items = value; rare.Packed = null; } } }
    }
    public int Rows { get => Rare?.Rows ?? 0; set { if (value != 0 || Rare is not null) Own().Rows = value; } }
    public int Columns { get => Rare?.Columns ?? 0; set { if (value != 0 || Rare is not null) Own().Columns = value; } }
    /// <summary>The third size of a K(...) table.</summary>
    public int Depth { get => Rare?.Depth ?? 0; set { if (value != 0 || Rare is not null) Own().Depth = value; } }
    /// <summary>A place an older version's record does not have ("-d"): 0 or empty here, so every later field keeps the
    /// place it has in the newest version, and never written into the file.</summary>
    public bool Absent { get => absent; init => absent = value; }
    /// <summary>How many of the last <see cref="Bytes"/> an older version's block does not have ("x42/63").</summary>
    public int Pad { get => Rare?.Pad ?? 0; init { if (value != 0) Own().Pad = value; } }
    /// <summary>Fields only an older version writes, right after this one ("A(...)"): kept, but in no place of their own.</summary>
    public List<Value>? After { get => Rare?.After; set { if (value is not null || Rare is not null) Own().After = value; } }

    public double Double => Kind == Kind.Double ? inside && held is null ? BitConverter.Int64BitsToDouble(number) : BinaryPrimitives.ReadDoubleLittleEndian(Bytes)
        : Kind == Kind.Single ? inside && held is null ? BitConverter.Int32BitsToSingle((int)number) : BinaryPrimitives.ReadSingleLittleEndian(Bytes) : Number;
    public string Text => Encoding.UTF8.GetString(Bytes);

    /// <summary>The first field of this record (or group) with the given name, searching groups but not lists.</summary>
    public Value? Field(string name)
    {
        if (Items is null) return null;
        foreach (var v in Items)
        {
            if (v.Name == name) return v;
            if (v.Kind == Kind.Group && v.Field(name) is { } inner) return inner;
        }
        return null;
    }

    /// <summary>A record kept as the file's own bytes until somebody asks for its fields: the stored design results of strips, a record at
    /// every station for every combination, which made 90 of the 98 million values of a model of 5 MB (174 MB unpacked, 2026-12-31).</summary>
    internal sealed record Packed(RecordReader Reader, int Start, int End)
    {
        public List<Value> Fields() => Reader.Again(Start, End);
    }
    /// <summary>Nobody has asked for the fields of this record yet.</summary>
    public bool Closed => Kept is not null;
    internal Packed? Kept { get => Rare?.Packed; init { if (value is not null) Own().Packed = value; } }

    /// <summary>A deep copy: a new record built from one the program wrote (EdbEdits) never shares a value with it.</summary>
    public Value Clone() => new()
    {
        Kind = Kind, Name = Name, Number = Number, Bytes = (byte[])Bytes.Clone(), Class = Class, Format = Format, FileFormat = FileFormat,
        Items = Kept is null ? Items?.Select(v => v.Clone()).ToList() : null,
        Kept = Kept, // after Items, whose setting unpacks
        Rows = Rows, Columns = Columns, Depth = Depth,
        Absent = Absent, Pad = Pad, After = After?.Select(v => v.Clone()).ToList(),
    };

    /// <summary>Every record of a class anywhere under this value (lists and records included).</summary>
    public IEnumerable<Value> All(string cls)
    {
        // A record still packed is opened only when the class's name is in its bytes.
        if (Kept is { } packed && !packed.Reader.Holds(packed.Start, packed.End, cls)) yield break;
        if (Items is null) yield break;
        foreach (var v in Items)
        {
            if (v.Class == cls) yield return v;
            foreach (var inner in v.All(cls)) yield return inner;
        }
    }
}

/// <summary>A record whose class and format have no layout yet: the reader stops there, never guesses.</summary>
public static class UnknownRecord
{
    public static InvalidDataException At(string cls, int format, long at) => new($"{cls} format {format} is not known yet (at byte {at:N0} of the model data); the file is not read in part.")
    {
        Data = { ["Class"] = cls, ["Format"] = format, ["At"] = at },
    };
}

/// <summary>Reads a stretch of a program file's model data by the layouts, and writes values back. The version is
/// the file's format version times 100 (ETABS 23.05 is 2305), for the fields a layout reads only from newer or older
/// files; left out, the newest.</summary>
public sealed class RecordReader(byte[] data, RecordLayouts layouts, int version = int.MaxValue)
{
    readonly Stack<(string Class, int Format)> owners = new();
    /// <summary>Where the furthest record starts whose class and format the layouts know: how far a reading that stopped had come.</summary>
    internal int Reached { get; private set; }
    // The last byte named If, which an I(...) after it goes by.
    int lastIf;
    // The last byte named Results, which a J(...) after it goes by.
    int lastResults;
    const int MaxCount = 50_000_000;
    /// <summary>The last byte of the design preferences record read last is 1: a D(...) after it is there.</summary>
    bool designed;

    /// <summary>Takes every class and the format number the file has it in, when it is given.</summary>
    internal HashSet<(string Class, int Format)>? Seen { get; init; }

    /// <summary>Section n (1-based, as the layouts number them) from start to end, by its Section line. The whole
    /// stretch must be read: a layout that stops short or runs past the end is refused.</summary>
    public Value ReadSection(int section, int start, int end)
    {
        packing = true;
        var fields = layouts.OfSection(section, version) ?? throw new InvalidDataException($"No layout says what section {section} holds.");
        var items = new List<Value>();
        var at = start;
        foreach (var f in fields) at = Read(f, at, items, end);
        if (at != end) throw new InvalidDataException($"Section {section} was read to byte {at - start:N0} of its {end - start:N0} (at byte {at:N0} of the model data): its layout is not complete.");
        return new Value { Kind = Kind.Group, Name = "Section " + section, Items = items };
    }

    /// <summary>Reads section n as <see cref="ReadSection"/> does and writes it back, one item of each top-level list
    /// at a time, comparing every item's bytes with the file's as it goes. True when the whole section is the same.
    /// Keeping only one item in memory lets a section of hundreds of megabytes (a model's strips and their design) be
    /// checked in a few hundred megabytes; the result is the same as reading it whole, since writing joins the items.</summary>
    public bool CheckSection(int section, int start, int end)
    {
        var fields = layouts.OfSection(section, version) ?? throw new InvalidDataException($"No layout says what section {section} holds.");
        var at = start;
        var same = true;
        // The last top-level value read, as ReadSection's list would end with it: a Y(...) reads its fields only when the
        // Z(...) just before it held 0, so it must see that Z here too. Read into a fresh list on its own, a top-level
        // Y(...) never read its fields and a section that ReadSection reads whole was refused (Ehab 2026-12-14, PR 761,
        // who wrapped Section.19.14@8's Z(...) Y(...) in a group to get past it).
        Value? previous = null, begun = null; // begun: an F(...) list's first item, for the E(...) with the others (the second tower, 2026-12-31)
        using var written = new MemoryStream();
        bool Same(int from, int to, IEnumerable<Value> values)
        {
            written.SetLength(0);
            foreach (var v in values) Write(v, written);
            return written.Length == to - from && written.GetBuffer().AsSpan(0, to - from).SequenceEqual(data.AsSpan(from, to - from));
        }
        foreach (var f in fields)
        {
            if (f.Kind is not (Kind.List or Kind.ListNoFlag) || (f.Kind == Kind.List && Flag(at, end, "list") == 0))
            {
                var values = new List<Value>();
                if (f.Kind == Kind.RestOfList && begun is not null) values.Add(begun);
                else if (previous is not null) values.Add(previous);
                var known = values.Count;
                var from = at;
                at = Read(f, at, values, end);
                same &= Same(from, at, values.Skip(known));
                if (values.Count > known) previous = values[^1];
                if (previous?.Kind == Kind.FirstOfList) begun = previous;
                continue;
            }
            previous = new Value { Kind = f.Kind, Name = f.Name };
            if (f.Kind == Kind.List) at++;
            Need(at, 4, end);
            var count = Int(at);
            at += 4;
            if (count < 0 || count > Math.Min(MaxCount, end - at))
                throw new InvalidDataException($"A list at byte {at:N0} says it holds {count} items; its layout is not right.");
            for (var k = 0; k < count; k++)
            {
                var values = new List<Value>();
                var from = at;
                foreach (var inner in f.Items!) at = Read(inner, at, values, end);
                same &= Same(from, at, values);
            }
        }
        if (at != end) throw new InvalidDataException($"Section {section} was read to byte {at - start:N0} of its {end - start:N0} (at byte {at:N0} of the model data): its layout is not complete.");
        return same;
    }

    /// <summary>The empty value kept in the place of a field this version's record does not have.</summary>
    public static Value NotThere(Field f) => new()
    {
        Kind = f.Kind, Name = f.Name, Absent = true,
        Bytes = new byte[f.Kind switch { Kind.Double => 8, Kind.Single => 4, Kind.Raw => f.Size, _ => 0 }],
    };

    // The records of stored design results kept packed. CheckSection never packs: it proves that each is written back the same.
    static readonly HashSet<string> Results = ["S_StripStationCutDesign", "S_StripSpanResult"];
    bool packing;

    /// <summary>The fields of a record kept packed, read as they were the first time: in the same owner and after the same bytes.</summary>
    internal List<Value> Again(int start, int end)
    {
        var read = new List<Value>(1);
        if (Copy().Read(new Field(Kind.RecordNoFlag), start, read, end) != end) throw new InvalidDataException($"A record at byte {start:N0} was read twice and not to the same place.");
        return read[0].Items!;
    }

    internal bool Holds(int start, int end, string text) => data.AsSpan(start, end - start).IndexOf(Encoding.UTF8.GetBytes(text)) >= 0;
    internal void WriteAsRead(int start, int end, Stream output) => output.Write(data, start, end - start);

    RecordReader Copy()
    {
        var copy = new RecordReader(data, layouts, version) { Seen = Seen, lastIf = lastIf, lastResults = lastResults, designed = designed };
        if (owners.TryPeek(out var owner)) copy.owners.Push(owner);
        return copy;
    }

    int Read(Field f, int at, List<Value> output, int end)
    {
        switch (f.Kind)
        {
            case Kind.Byte: Need(at, 1, end); if (f.Name == "If") lastIf = data[at]; else if (f.Name == "Results") lastResults = data[at]; output.Add(new Value { Kind = f.Kind, Name = f.Name, Number = data[at] }); return at + 1;
            case Kind.Int16: Need(at, 2, end); output.Add(new Value { Kind = f.Kind, Name = f.Name, Number = BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(at)) }); return at + 2;
            case Kind.Int32: Need(at, 4, end); output.Add(new Value { Kind = f.Kind, Name = f.Name, Number = Int(at) }); return at + 4;
            case Kind.Int64: Need(at, 8, end); output.Add(new Value { Kind = f.Kind, Name = f.Name, Number = BinaryPrimitives.ReadInt64LittleEndian(data.AsSpan(at)) }); return at + 8;
            case Kind.Single: Need(at, 4, end); output.Add(Value.Fraction(f, data.AsSpan(at, 4))); return at + 4;
            case Kind.Double: Need(at, 8, end); output.Add(Value.Fraction(f, data.AsSpan(at, 8))); return at + 8;
            case Kind.Absent: output.Add(NotThere(f.Items![0])); return at;
            case Kind.Block:
            {
                var stop = at;
                var parts = new List<Value>();
                foreach (var inner in f.Items!) stop = Read(inner, stop, parts, end);
                output.Add(new Value { Kind = Kind.Raw, Name = f.Name, Bytes = data[at..stop] });
                return stop;
            }
            case Kind.Aside:
            {
                var aside = new List<Value>();
                foreach (var inner in f.Items!) at = Read(inner, at, aside, end);
                (output[^1].After ??= []).AddRange(aside);
                return at;
            }
            case Kind.Raw when f.Pad > 0:
            {
                Need(at, f.Size, end);
                var padded = new byte[f.Size + f.Pad];
                data.AsSpan(at, f.Size).CopyTo(padded);
                output.Add(new Value { Kind = f.Kind, Name = f.Name, Bytes = padded, Pad = f.Pad });
                return at + f.Size;
            }
            case Kind.Raw: Need(at, f.Size, end); output.Add(new Value { Kind = f.Kind, Name = f.Name, Bytes = data[at..(at + f.Size)] }); return at + f.Size;
            case Kind.RawWithLists:
            {
                // One block of bytes, each list in it as its 0 byte; the lists that are there are kept beside, with their place.
                var parts = new List<Value>();
                foreach (var inner in f.Items!) at = Read(inner, at, parts, end);
                using var block = new MemoryStream();
                List<Value>? lists = null;
                foreach (var part in parts)
                {
                    if (part.Kind is not (Kind.List or Kind.ListNoFlag) || part.Items is null || part.Kind == Kind.ListNoFlag && part.Items.Count == 0) { Write(part, block); continue; }
                    part.Number = block.Length;
                    (lists ??= []).Add(part);
                    block.Write(new byte[part.Kind == Kind.List ? 1 : 4]);
                }
                output.Add(new Value { Kind = Kind.Raw, Name = f.Name, Bytes = block.ToArray(), Items = lists });
                return at;
            }
            case Kind.RawPastRecord when f.Pad == 2:
            {
                Need(at, 9, end);
                var (rows, columns) = data[at] == 0 ? (0, 0) : (BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at + 1)), BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at + 5)));
                if (data[at] > 1 || rows is < 0 or > 1000 || columns is < 0 or > 1000) throw new InvalidDataException($"No table of whole numbers at byte {at:N0}, where one was expected.");
                var size = (data[at] == 0 ? 1 : 9 + rows * columns * 4) + f.Size;
                Need(at, size, end);
                output.Add(new Value { Kind = Kind.Raw, Bytes = data[at..(at + size)] });
                return at + size;
            }
            case Kind.RawPastRecord:
            {
                var mark = new byte[f.Name!.Length + 2];
                (mark[0], mark[1]) = (1, (byte)f.Name.Length);
                System.Text.Encoding.ASCII.GetBytes(f.Name).CopyTo(mark, 2);
                var found = data.AsSpan(at, end - at).IndexOf(mark);
                if (found < 0) throw new InvalidDataException($"No {f.Name} where one was expected.");
                var size = found + mark.Length + f.Size;
                if (f.Pad == 1)
                {
                    size += 25; // the record's format and count, and the curve's name and format
                    foreach (var one in (ReadOnlySpan<int>)[8, 8, 8, 4, 8, 8, 8, 8])
                    {
                        Need(at, size - f.Size + 5, end);
                        var list = at + size - f.Size;
                        var count = data[list] == 0 ? 0 : BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(list + 1));
                        if (data[list] > 1 || count is < 0 or > 10000) throw new InvalidDataException($"The {f.Name} at byte {at + found:N0} has no list where one was expected.");
                        size += data[list] == 0 ? 1 : 5 + count * one;
                    }
                }
                Need(at, size, end);
                output.Add(new Value { Kind = Kind.Raw, Bytes = data[at..(at + size)] });
                return at + size;
            }
            case Kind.RawToRecord:
            {
                var stop = NextKnownRecord(at, end);
                output.Add(new Value { Kind = Kind.Raw, Name = f.Name, Bytes = data[at..stop] });
                return stop;
            }
            case Kind.RawToProgram:
            {
                var stop = NextProgram(at, end);
                output.Add(new Value { Kind = Kind.Raw, Name = f.Name, Bytes = data[at..stop] });
                return stop;
            }
            case Kind.Text:
            {
                var (length, after) = Length(at, end);
                Need(after, length, end);
                output.Add(new Value { Kind = f.Kind, Name = f.Name, Bytes = data[after..(after + length)] });
                return after + length;
            }
            case Kind.GuidRecord:
            {
                var start = at;
                var (length, after) = Length(at, end);
                Need(after, length, end);
                var guid = Encoding.UTF8.GetString(data, after, length);
                // A record that is not there (a frame never designed) is the text "~NothingObject~" alone: no format, no
                // fields (ETABS 23.2 files of 2026-12-04).
                if (guid == NothingObject) { output.Add(new Value { Kind = f.Kind, Name = f.Name, Class = guid }); return after + length; }
                Need(after, length + 4, end);
                var format = Int(after + length);
                int? own = null;
                if (layouts.Newest(GuidLayout(guid), format, version) is { } known) (own, format) = (format, known);
                var layout = layouts.Of(GuidLayout(guid), format, version) ?? throw UnknownRecord.At(GuidLayout(guid), format, start);
                Reached = Math.Max(Reached, start);
                var fields = new List<Value>(layout.Count());
                at = after + length + 4;
                foreach (var inner in layout) at = Read(inner, at, fields, end);
                Seen?.Add((guid, own ?? format));
                if (layouts.Stands(GuidLayout(guid), format, version) is { } newest) (own, format) = (own ?? format, newest);
                output.Add(new Value { Kind = f.Kind, Name = f.Name, Class = guid, Format = format, FileFormat = own, Items = fields });
                return at;
            }
            case Kind.FirstOfList:
            {
                var flag = Flag(at, end, "list");
                if (flag == 0) { output.Add(new Value { Kind = f.Kind, Name = f.Name }); return at + 1; }
                Need(at + 1, 4, end);
                var count = Int(at + 1);
                at += 5;
                if (count < 0 || count > Math.Min(MaxCount, end - at))
                    throw new InvalidDataException($"A list at byte {at:N0} says it holds {count} items; its layout is not right.");
                var items = new List<Value>();
                if (count > 0)
                {
                    if (Single(f.Items!)) at = Read(f.Items![0], at, items, end);
                    else
                    {
                        var group = new List<Value>(f.Items!.Count());
                        foreach (var inner in f.Items!) at = Read(inner, at, group, end);
                        items.Add(new Value { Kind = Kind.Group, Items = group });
                    }
                }
                output.Add(new Value { Kind = f.Kind, Name = f.Name, Items = items, Rows = 1, Columns = count });
                return at;
            }
            case Kind.RestOfList:
            {
                // The rest of the F(...) list read last in this record: its count less the one item read there.
                var first = output.LastOrDefault(v => v.Kind == Kind.FirstOfList) ?? throw new InvalidDataException("An E(...) with no F(...) before it in its record.");
                var rest = first.Items is null ? 0 : Math.Max(0, first.Columns - 1);
                var items = new List<Value>(rest);
                for (var k = 0; k < rest; k++)
                {
                    var group = new List<Value>(f.Items!.Count());
                    foreach (var inner in f.Items!) at = Read(inner, at, group, end);
                    items.Add(new Value { Kind = Kind.Group, Items = group });
                }
                output.Add(new Value { Kind = f.Kind, Name = f.Name, Items = items });
                return at;
            }
            case Kind.Tail:
            {
                if (at >= end) { output.Add(new Value { Kind = f.Kind, Name = f.Name }); return at; }
                var fields = new List<Value>();
                foreach (var inner in f.Items!) at = Read(inner, at, fields, end);
                output.Add(new Value { Kind = f.Kind, Name = f.Name, Items = fields });
                return at;
            }
            case Kind.Cube:
            {
                if (Flag(at, end, "table") == 0) { output.Add(new Value { Kind = f.Kind, Name = f.Name }); return at + 1; }
                Need(at + 1, 12, end);
                int n1 = Int(at + 1), n2 = Int(at + 5), n3 = Int(at + 9);
                at += 13;
                if (n1 < 0 || n2 < 0 || n3 < 0 || (long)n1 * n2 * n3 > Math.Min(MaxCount, end - at))
                    throw new InvalidDataException($"A table at byte {at:N0} says it holds {n1} x {n2} x {n3} items; its layout is not right.");
                var items = new List<Value>(n1 * n2 * n3);
                for (var k = 0; k < n1 * n2 * n3; k++)
                {
                    var group = new List<Value>(f.Items!.Count());
                    foreach (var inner in f.Items!) at = Read(inner, at, group, end);
                    items.Add(Single(f.Items!) ? group[0] : new Value { Kind = Kind.Group, Items = group });
                }
                output.Add(new Value { Kind = f.Kind, Name = f.Name, Items = items, Rows = n1, Columns = n2, Depth = n3 });
                return at;
            }
            case Kind.Record or Kind.RecordNoFlag:
            {
                if (f.Kind == Kind.Record)
                {
                    var flag = Flag(at, end, "record");
                    if (flag == 0) { output.Add(new Value { Kind = f.Kind, Name = f.Name }); return at + 1; }
                    at++;
                }
                var start = at;
                var (length, after) = Length(at, end);
                Need(after, length + 4, end);
                var cls = Encoding.UTF8.GetString(data, after, length);
                var format = Int(after + length);
                int? own = null;
                if (layouts.Newest(cls, format, version) is { } known) (own, format) = (format, known);
                // A line Class<Owner@n wins inside a record of class Owner: ETABS 23.2 writes two different records
                // under one name and format (S_PTStressCheckData@2 is a strip on its own and 29 bytes inside a
                // S_PTStressCheck; Model-C and Model-A saved by 23.2, 2026-12-04).
                var layout = (f.Name == "Second" ? layouts.Of(cls + "<Second", format, version) : null) ?? (owners.TryPeek(out var owner) ? layouts.Of($"{cls}<{owner.Class}.{owner.Format}", format, version) ?? layouts.Of(cls + "<" + owner.Class, format, version) : null)
                    ?? layouts.Of(cls, format, version) ?? throw UnknownRecord.At(cls, format, start);
                Reached = Math.Max(Reached, start);
                var fields = new List<Value>(layout.Count());
                at = after + length + 4;
                var before = packing && Results.Contains(cls) ? Copy() : null;
                owners.Push((cls, format));
                try { foreach (var inner in layout) at = Read(inner, at, fields, end); }
                finally { owners.Pop(); }
                Seen?.Add((cls, own ?? format));
                // An older ETABS file's record, its fields now at ETABS 23.2's places (RecordLayouts.Stands).
                if (layouts.Stands(cls, format, version) is { } newest && ReferenceEquals(layout, layouts.Of(cls, format, version))) (own, format) = (own ?? format, newest);
                // The byte that says a design's results follow is the last of the concrete preferences; the steel ones keep it
                // before their own "has overwrites" byte (SAP2000 24 to 26 models with one and not the other, 2026-12-30).
                if (owners.Count == 0 && cls.EndsWith("Preferences", StringComparison.Ordinal)) designed = data[at - (cls == "S_SteelPreferences" ? 2 : 1)] == 1;
                output.Add(before is null ? new Value { Kind = f.Kind, Name = f.Name, Class = cls, Format = format, FileFormat = own, Items = fields }
                    : new Value { Kind = f.Kind, Name = f.Name, Class = cls, Format = format, FileFormat = own, Kept = new(before, start, at) });
                return at;
            }
            case Kind.List or Kind.ListNoFlag or Kind.Table:
            {
                if (f.Kind != Kind.ListNoFlag)
                {
                    var flag = Flag(at, end, "list");
                    if (flag == 0) { output.Add(new Value { Kind = f.Kind, Name = f.Name }); return at + 1; }
                    at++;
                }
                int rows = 1, columns;
                if (f.Kind == Kind.Table) { Need(at, 8, end); rows = Int(at); columns = Int(at + 4); at += 8; }
                else { Need(at, 4, end); columns = Int(at); at += 4; }
                if (rows < 0 || columns < 0 || (long)rows * columns > Math.Min(MaxCount, end - at))
                    throw new InvalidDataException($"A list at byte {at:N0} ({string.Join(" < ", owners.Select(o => $"{o.Class}@{o.Format}").Append(f.Name))}) says it holds {rows} x {columns} items; its layout is not right.");
                var items = new List<Value>(rows * columns);
                for (var k = 0; k < rows * columns; k++)
                {
                    if (Single(f.Items!)) { at = Read(f.Items![0], at, items, end); continue; }
                    var group = new List<Value>(f.Items!.Count());
                    foreach (var inner in f.Items!) at = Read(inner, at, group, end);
                    items.Add(new Value { Kind = Kind.Group, Items = group });
                }
                output.Add(new Value { Kind = f.Kind, Name = f.Name, Items = items, Rows = rows, Columns = columns });
                return at;
            }
            case Kind.Otherwise:
            {
                // Read only when the Z(...) just before it held 0 (edits2/28 and Model-C saved by ETABS 23.2: a spring
                // property keeps either a list of links or one spring's numbers inline). After a whole number, read only
                // when that number is not 0: a beam's web openings, whose list is there only when it has some (OW01,
                // ETABS 23.2, 2026-12-23). After a list, read only when the byte just before that list is 1: the design envelopes
                // of composite beams, which follow all of their overwrites (OW01, and design-small of 2026-12-24 with 12 beams and none).
                // The byte named Results two before that one says the same when the Run designed them and no overwrite is the user's
                // (DE8-16, CW1-10 and CW2-17 of 2026-12-31: 13, 12 and 12 beams; such a file could not be opened).
                // After a record named by a GUID, only when there is none (a SAP2000 area with no concrete shell design, DM of 2027-01-01).
                // After a text, only when it names something: a SAP2000 26.0 area whose concrete shell design is a GUID, not ~NothingObject~ (2027-01-02).
                if (output.Count == 0 || !(output[^1] is { Kind: Kind.Present, Items: null } or { Kind: Kind.Int32, Number: not 0 } or { Kind: Kind.GuidRecord, Class: NothingObject } or { Kind: Kind.Text, Text: not NothingObject })
                    && !(output is [.., { Kind: Kind.Byte, Number: 1 }, { Kind: Kind.List }])
                    && !(output is [.., { Kind: Kind.Byte, Name: "Results", Number: 1 }, { Kind: Kind.Byte }, { Kind: Kind.Byte }, { Kind: Kind.List }]))
                {
                    output.Add(new Value { Kind = f.Kind, Name = f.Name });
                    return at;
                }
                var fields = new List<Value>();
                foreach (var inner in f.Items!) at = Read(inner, at, fields, end);
                output.Add(new Value { Kind = f.Kind, Name = f.Name, Items = fields });
                return at;
            }
            case Kind.WhenDesigned:
            {
                var fields = designed ? new List<Value>() : null;
                if (fields is not null) foreach (var inner in f.Items!) at = Read(inner, at, fields, end);
                output.Add(new Value { Kind = f.Kind, Name = f.Name, Items = fields });
                return at;
            }
            case Kind.When:
                // Read in place, as if the fields stood there by themselves, or nothing at all.
                if ((f.Size == 1 ? lastResults : lastIf) == 1) foreach (var inner in f.Items!) at = Read(inner, at, output, end);
                return at;
            case Kind.Present:
            {
                var flag = Flag(at, end, "optional value");
                if (flag == 0) { output.Add(new Value { Kind = f.Kind, Name = f.Name }); return at + 1; }
                var fields = new List<Value>();
                at++;
                foreach (var inner in f.Items!) at = Read(inner, at, fields, end);
                output.Add(new Value { Kind = f.Kind, Name = f.Name, Items = fields });
                return at;
            }
            case Kind.Overwritten:
            {
                if (at + 4 > end) throw new InvalidDataException($"An overwrite at byte {at:N0} runs past the end of its section.");
                var state = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at));
                at += 4;
                // Never given is 1 for a composite beam's decks in a record whose table was never applied, and -1 once it was (2026-12-24).
                if (state == 1) { output.Add(new Value { Kind = f.Kind, Name = f.Name, Number = 1 }); return at; }
                if (state == -1) { output.Add(new Value { Kind = f.Kind, Name = f.Name }); return at; }
                if (state != 0) throw new InvalidDataException($"An overwrite at byte {at - 4:N0} starts with {state}, not 0, 1 or -1; its layout is not right.");
                if (f.Items!.Count == 0) throw new InvalidDataException($"The overwrite at byte {at - 4:N0} is one no save has shown filled yet; the file is not read in part.");
                var fields = new List<Value>();
                foreach (var inner in f.Items!) at = Read(inner, at, fields, end);
                output.Add(new Value { Kind = f.Kind, Name = f.Name, Items = fields });
                return at;
            }
            case Kind.Since or Kind.Before:
            {
                var there = !layouts.Standing || version >= RecordLayouts.NewestEtabs || RecordLayouts.NewestEtabs >= f.Size == (f.Kind == Kind.Since);
                if ((version >= f.Size) != (f.Kind == Kind.Since))
                {
                    // An older file seen at 23.2's places: the place of a field it has not is held, so the ones after it are where 23.2's are.
                    if (layouts.Standing && version < RecordLayouts.NewestEtabs && there) output.Add(new Value { Kind = Kind.Group, Name = f.Name, Absent = true });
                    return at;
                }
                var fields = new List<Value>();
                foreach (var inner in f.Items!) at = Read(inner, at, fields, end);
                if (!there && output.Count > 0) { (output[^1].After ??= []).Add(new Value { Kind = Kind.Group, Name = f.Name, Items = fields }); return at; }
                output.Add(new Value { Kind = Kind.Group, Name = f.Name, Items = fields });
                return at;
            }
            case Kind.Named:
                foreach (var inner in layouts.Of(f.Name!, 0, version)!) at = Read(inner, at, output, end);
                return at;
            case Kind.Group:
            {
                var fields = new List<Value>();
                foreach (var inner in f.Items!) at = Read(inner, at, fields, end);
                output.Add(new Value { Kind = f.Kind, Name = f.Name, Items = fields });
                return at;
            }
        }
        throw new InvalidOperationException("A field kind the reader does not handle: " + f.Kind);
    }

    /// <summary>Where the next record of a class with a layout starts (its 1 byte), or the end.</summary>
    int NextKnownRecord(int at, int end)
    {
        for (var q = at; q + 6 < end; q++)
        {
            if (data[q] != 1) continue;
            int length = data[q + 1];
            if (length < 3 || length > 100 || q + 2 + length + 4 > end) continue;
            var name = data.AsSpan(q + 2, length);
            var plain = true;
            foreach (var c in name) if (!(char.IsAsciiLetterOrDigit((char)c) || c == '_')) { plain = false; break; }
            if (plain && layouts.Of(Encoding.ASCII.GetString(name), Int(q + 2 + length), version) is not null) return q;
        }
        return end;
    }

    static readonly byte[][] Programs = ["\u0005ETABS"u8.ToArray(), "\u0004SAFE"u8.ToArray()]; // ETABS itself

    /// <summary>Where the program's own name stands next with its version after it ("ETABS", "20.3.0"), or here when it does not.</summary>
    int NextProgram(int at, int end)
    {
        var next = end;
        foreach (var name in Programs)
            for (var q = at; q < next; q++)
            {
                if (data.AsSpan(q, next - q).IndexOf(name) is var found && found < 0) break;
                q += found;
                var after = q + name.Length;
                // The version: a short text that starts with a number and a point ("13.0.0 Beta 4H").
                if (after + 5 < end && data[after] is > 3 and < 30 && data.AsSpan(after + 1, Math.Min(3, end - after - 1)) is var said && char.IsAsciiDigit((char)said[0]) && said.IndexOf((byte)'.') > 0) next = q;
            }
        return next == end ? at : next;
    }

    /// <summary>An item of one field that always gives one value, kept as it is rather than in a group.</summary>
    static bool Single(IReadOnlyList<Field> items) => items.Count == 1 && items[0].Kind is not (Kind.Named or Kind.Since or Kind.Before or Kind.Tail);

    /// <summary>What the programs write in place of a GUID-named record that is not there.</summary>
    public const string NothingObject = "~NothingObject~";

    /// <summary>The layout line of a record named by a type GUID: G_ and the GUID with _ for -.</summary>
    public static string GuidLayout(string guid) => "G_" + guid.Replace('-', '_');

    int Int(int at) => BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at));

    int Flag(int at, int end, string what)
    {
        Need(at, 1, end);
        return data[at] switch
        {
            0 => 0, 1 => 1,
            var b => throw new InvalidDataException($"A {what} at byte {at:N0} starts with {b}, not 0 or 1; its layout is not right."),
        };
    }

    (int Length, int After) Length(int at, int end)
    {
        int length = 0, shift = 0;
        while (true)
        {
            Need(at, 1, end);
            var b = data[at++];
            length |= (b & 0x7F) << shift;
            if (b < 0x80) return (length, at);
            shift += 7;
            if (shift > 28) throw new InvalidDataException($"A text length at byte {at:N0} is not one the programs write.");
        }
    }

    static void Need(int at, int count, int end)
    {
        if (count < 0 || at + (long)count > end) throw new InvalidDataException($"A value at byte {at:N0} runs past the end of its section; its layout is not right.");
    }

    /// <summary>The bytes of values read by <see cref="ReadSection"/>, written as the program writes them.</summary>
    public static void Write(Value value, Stream output) => Write(value, output, null);

    static void Write(Value value, Stream output, string? of)
    {
        if (value.Absent)
        {
            // Nothing is dropped silently: a value put where this version has no place for one is refused.
            if (value.Number != 0 || value.Class is not null || value.Items is { Count: > 0 } || value.Bytes.Any(b => b != 0))
                throw new InvalidDataException($"This version's file has no place for {value.Name ?? value.Class ?? $"a value ({value.Kind}, {value.Number})"}{(of is null ? "" : " of " + of)}; it was not written.");
        }
        else WriteHere(value, output);
        foreach (var v in value.After ?? []) Write(v, output, of);
    }

    static void WriteHere(Value value, Stream output)
    {
        Span<byte> buffer = stackalloc byte[8];
        switch (value.Kind)
        {
            case Kind.Byte: output.WriteByte((byte)value.Number); return;
            case Kind.Int16: BinaryPrimitives.WriteInt16LittleEndian(buffer, (short)value.Number); output.Write(buffer[..2]); return;
            case Kind.Int32: BinaryPrimitives.WriteInt32LittleEndian(buffer, (int)value.Number); output.Write(buffer[..4]); return;
            case Kind.Int64: BinaryPrimitives.WriteInt64LittleEndian(buffer, value.Number); output.Write(buffer); return;
            case Kind.Raw when value.Items is { Count: > 0 } lists:
            {
                // An R(...) block: each list in the place of its 0 byte, or of its count of 0 when it has no byte.
                var from = 0;
                foreach (var list in lists.OrderBy(l => l.Number))
                {
                    output.Write(value.Bytes.AsSpan(from, (int)list.Number - from));
                    Write(list, output);
                    from = (int)list.Number + (list.Kind == Kind.List ? 1 : 4);
                }
                output.Write(value.Bytes.AsSpan(from));
                return;
            }
            case Kind.Raw when value.Pad > 0:
                if (value.Bytes.AsSpan(value.Bytes.Length - value.Pad).ContainsAnyExcept((byte)0)) throw new InvalidDataException($"This version's file has no place for the last part of {value.Name ?? "a block of settings"}; it was not written.");
                output.Write(value.Bytes.AsSpan(0, value.Bytes.Length - value.Pad));
                return;
            case Kind.Single or Kind.Double or Kind.Raw: value.WriteBytes(output); return;
            case Kind.Text: WriteLength(value.Bytes.Length, output); output.Write(value.Bytes); return;
            case Kind.GuidRecord:
            {
                var guid = Encoding.UTF8.GetBytes(value.Class!);
                WriteLength(guid.Length, output); output.Write(guid);
                if (value.Class == NothingObject) return;
                BinaryPrimitives.WriteInt32LittleEndian(buffer, value.FileFormat ?? value.Format); output.Write(buffer[..4]);
                foreach (var v in value.Items!) Write(v, output);
                return;
            }
            case Kind.FirstOfList:
                if (value.Items is null) { output.WriteByte(0); return; }
                // A list made here with its one item and no count (a new model's one tower) is a list of one.
                var all = value.Columns == 0 ? value.Items.Count : value.Columns;
                if (value.Items.Count != (all > 0 ? 1 : 0)) throw new InvalidDataException($"A list of {all} written with its first item only holds {value.Items.Count}.");
                output.WriteByte(1);
                BinaryPrimitives.WriteInt32LittleEndian(buffer, all); output.Write(buffer[..4]);
                foreach (var v in value.Items) Write(v, output);
                return;
            case Kind.RestOfList:
                foreach (var v in value.Items ?? []) Write(v, output);
                return;
            case Kind.Tail:
                if (value.Items is not null) foreach (var v in value.Items) Write(v, output);
                return;
            case Kind.Cube:
                if (value.Items is null) { output.WriteByte(0); return; }
                if ((long)value.Rows * value.Columns * value.Depth != value.Items.Count) throw new InvalidDataException($"A table of {value.Rows} x {value.Columns} x {value.Depth} holds {value.Items.Count} items.");
                output.WriteByte(1);
                foreach (var n in new[] { value.Rows, value.Columns, value.Depth }) { BinaryPrimitives.WriteInt32LittleEndian(buffer, n); output.Write(buffer[..4]); }
                foreach (var v in value.Items) Write(v, output);
                return;
            case Kind.Record or Kind.RecordNoFlag:
                if (value.Class is null) { output.WriteByte(0); return; }
                if (value.Kind == Kind.Record) output.WriteByte(1);
                if (value.Kept is { } kept) { kept.Reader.WriteAsRead(kept.Start, kept.End, output); return; }
                var name = Encoding.UTF8.GetBytes(value.Class);
                WriteLength(name.Length, output); output.Write(name);
                BinaryPrimitives.WriteInt32LittleEndian(buffer, value.FileFormat ?? value.Format); output.Write(buffer[..4]);
                for (var i = 0; i < value.Items!.Count; i++) Write(value.Items[i], output, value.Items[i].Absent ? $"{value.Class} {value.Items[0].Text}, place {i}" : null);
                return;
            case Kind.List or Kind.ListNoFlag or Kind.Table:
                // A list without a flag has its count alone, 0 for none: one byte was written once its last item was deleted (2514's only steel frame, 2027-01-02).
                if (value.Items is null) { if (value.Kind == Kind.ListNoFlag) output.Write(stackalloc byte[4]); else output.WriteByte(0); return; }
                if (value.Kind != Kind.ListNoFlag) output.WriteByte(1);
                if (value.Kind == Kind.Table)
                {
                    if ((long)value.Rows * value.Columns != value.Items.Count) throw new InvalidDataException($"A table of {value.Rows} x {value.Columns} holds {value.Items.Count} items.");
                    BinaryPrimitives.WriteInt32LittleEndian(buffer, value.Rows); output.Write(buffer[..4]);
                    BinaryPrimitives.WriteInt32LittleEndian(buffer, value.Columns); output.Write(buffer[..4]);
                }
                else { BinaryPrimitives.WriteInt32LittleEndian(buffer, value.Items.Count); output.Write(buffer[..4]); }
                foreach (var v in value.Items) Write(v, output);
                return;
            case Kind.Otherwise or Kind.WhenDesigned:
                if (value.Items is null) return;
                foreach (var v in value.Items) Write(v, output);
                return;
            case Kind.Present:
                // Its list emptied by the change (the last frame with a steel design deleted): SAP2000 keeps none at all then, not an empty one.
                if (value.Items is null or [{ Kind: Kind.ListNoFlag, Items: null }]) { output.WriteByte(0); return; }
                output.WriteByte(1);
                foreach (var v in value.Items) Write(v, output);
                return;
            case Kind.Overwritten:
                BinaryPrimitives.WriteInt32LittleEndian(buffer, value.Items is not null ? 0 : value.Number == 1 ? 1 : -1);
                output.Write(buffer[..4]);
                foreach (var v in value.Items ?? []) Write(v, output);
                return;
            case Kind.Group:
                foreach (var v in value.Items!) Write(v, output);
                return;
        }
        throw new InvalidOperationException("A field kind the writer does not handle: " + value.Kind);
    }

    static void WriteLength(int length, Stream output)
    {
        var n = (uint)length;
        while (n >= 0x80) { output.WriteByte((byte)(n | 0x80)); n >>= 7; }
        output.WriteByte((byte)n);
    }
}

/// <summary>
/// How much of a program file the layouts read: each section read to its end and written back to the same bytes, or
/// where it stopped and why. This is the proof that a file can be changed and written without losing anything.
/// </summary>
public static class RecordCoverage
{
    public sealed record SectionResult(int Section, int Length, bool Read, bool Same, string? Stopped);

    /// <summary>The file's format version times 100 (ETABS writes it second, "23.05"; SAP2000 third, "20.01").
    /// SAP2000 21.0 and 23.0 write theirs with one digit after the point ("21.0", which is 2100).</summary>
    public static int FormatVersion(ProgramFile file)
    {
        if (file.ReadAs is { } other) return other;
        foreach (var text in new[] { file.Version, file.Version2 })
        {
            var parts = text.Split('.');
            if (parts.Length == 2 && parts[1].Length is 1 or 2 && int.TryParse(parts[0], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var major)
                && int.TryParse(parts[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var minor))
                return major * 100 + minor;
        }
        throw new InvalidDataException($"The file's header gives no format version ('{file.Version}', '{file.Version2}').");
    }

    /// <summary>One section of a file by some layouts: whether it is the same written back, and how far the reading came.</summary>
    internal static (bool Same, int Reached) Try(ProgramFile file, RecordLayouts layouts, int section)
    {
        var starts = file.Sections ?? [51];
        var reader = new RecordReader(file.Data, layouts, FormatVersion(file));
        try { return (reader.CheckSection(section, (int)starts[section - 1], section < starts.Length ? (int)starts[section] : file.Data.Length), reader.Reached); }
        catch (InvalidDataException) { return (false, reader.Reached); }
    }

    public static IReadOnlyList<SectionResult> Check(ProgramFile file, RecordLayouts layouts) => Check(file, layouts, null);

    internal static IReadOnlyList<SectionResult> Check(ProgramFile file, RecordLayouts layouts, HashSet<(string, int)>? seen)
    {
        // A file with no section table (SAP2000 up to at least 24, ETABS 16) is one section: all the data after the
        // three header texts (51 bytes), read by the layouts' Section@1 line.
        var starts = file.Sections ?? [51];
        var results = new List<SectionResult>();
        var reader = new RecordReader(file.Data, layouts, FormatVersion(file)) { Seen = seen };
        for (var i = 0; i < starts.Length; i++)
        {
            var start = (int)starts[i];
            var end = i + 1 < starts.Length ? (int)starts[i + 1] : file.Data.Length;
            try
            {
                results.Add(new SectionResult(i + 1, end - start, true, reader.CheckSection(i + 1, start, end), null));
            }
            catch (InvalidDataException ex)
            {
                results.Add(new SectionResult(i + 1, end - start, false, false, ex.Message));
            }
        }
        return results;
    }
}
