using System.Collections.Concurrent;
using System.Globalization;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A SAP2000 file of an older version seen with SAP2000 26.3's records while it is changed, and written back in its own
/// (Ahmed 2027-01-02: a file is always saved in the version it has). The layouts already keep each older record's fields in the
/// places 26.3 has them ("-d", "x42/63"), so a record of the file only gets 26.3's format number to be worked with, its own
/// kept beside it. A record made new is turned into the format the file's version writes (Seeds/formats-sap2000.txt, read from
/// CSI's own example files of every version). What a version has no place for is refused in words, never dropped.
/// </summary>
public static class SapOlderRecords
{
    const int Newest = SdbEdits.ProvenVersion;

    /// <summary>Whether a file of this version is worked on with the newest records.</summary>
    public static bool Is(string program, int version) => version < Newest && program.Equals("SAP2000", StringComparison.OrdinalIgnoreCase); // SAP2000 itself

    static readonly Lazy<Dictionary<string, (int Version, int Format)[]>> Formats = new(() =>
    {
        using var s = typeof(SapOlderRecords).Assembly.GetManifestResourceStream("formats-sap2000.txt") ?? throw new InvalidOperationException("formats-sap2000.txt is not in the build.");
        using var r = new StreamReader(s);
        static int N(string t) => int.Parse(t, CultureInfo.InvariantCulture);
        return r.ReadToEnd().Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('\t'))
            .ToDictionary(p => p[0], p => p[1].Split(' ').Select(x => x.Split('=')).Select(x => (N(x[0]), N(x[1]))).ToArray(), StringComparer.Ordinal);
    });

    /// <summary>The format a version writes a record in: the last one seen up to it. Null for a record seen only in later versions.</summary>
    public static int? FormatOf(string cls, int version) =>
        Formats.Value.TryGetValue(cls, out var seen) && seen.LastOrDefault(s => s.Version <= version) is { Format: > 0 } own ? own.Format : null;

    /// <summary>The format SAP2000 26.3 writes a record in.</summary>
    static int? NewestOf(string cls) => Formats.Value.TryGetValue(cls, out var seen) ? seen[^1].Format : null;

    static IReadOnlyList<Field>? Layout(RecordLayouts layouts, string cls, int format, int version, string? owner) =>
        (owner is null ? null : layouts.Of(cls + "<" + owner, format, version)) ?? layouts.Of(cls, format, version);

    static bool Here(Field f, int version) => version >= f.Size == (f.Kind == Kind.Since);

    /// <summary>The kind and size of the value a field is read as; null for one that has no place of its own.</summary>
    static (Kind Kind, int Size)? Slot(Field f, int version) => f.Kind switch
    {
        Kind.Aside => null,
        Kind.Since or Kind.Before => Here(f, version) ? (Kind.Group, 0) : null,
        Kind.Absent => Slot(f.Items![0], version),
        Kind.Raw => (Kind.Raw, f.Size + f.Pad),
        Kind.RawWithLists => (Kind.Raw, f.Size),
        Kind.Block or Kind.RawPastRecord or Kind.RawToRecord => (Kind.Raw, -1),
        _ => (f.Kind, 0),
    };

    static readonly ConcurrentDictionary<(RecordLayouts, string, int, int, int, string?), string> Fitting = new();

    /// <summary>Empty when an older format's fields stand in the newest one's places, else the first that does not.</summary>
    public static string Misfit(RecordLayouts layouts, string cls, int old, int version, int newest, string? owner = null) => Fitting.GetOrAdd((layouts, cls, old, version, newest, owner), _ =>
    {
        if (Layout(layouts, cls, old, version, owner) is not { } o) return $"no layout of format {old}";
        if (Layout(layouts, cls, newest, Newest, owner) is not { } n) return $"no layout of format {newest}";
        if (ReferenceEquals(o, n)) return "";
        var a = o.Select(f => Slot(f, version)).Where(x => x is not null).Select(x => x!.Value).ToList();
        var b = n.Select(f => Slot(f, Newest)).Where(x => x is not null).Select(x => x!.Value).ToList();
        for (var i = 0; i < Math.Min(a.Count, b.Count); i++) if (a[i] != b[i]) return $"field {i}: {a[i]} for {b[i]}";
        return a.Count == b.Count ? "" : $"{a.Count} fields for {b.Count}";
    });

    /// <summary>The file's values with the newest format numbers, its own kept beside them (<see cref="Value.FileFormat"/>).</summary>
    public static Value Up(Value v, RecordLayouts layouts, int version, string? owner = null)
    {
        if (v.Class is { } cls && v.Kind is Kind.Record or Kind.RecordNoFlag && v.Class is not null && v.Items is { } fields && v.FileFormat is null)
        {
            var own = v.Format;
            var newest = Math.Max(NewestOf(v.Class) ?? own, own);
            if (Misfit(layouts, v.Class, own, version, newest, owner) is { Length: > 0 }) newest = own; // worked with as it is: an edit of it is refused by its format
            else if (newest == own && Layout(layouts, v.Class, own, version, owner) is { } same && same.Any(f => f.Kind is Kind.Since or Kind.Before)) Places(fields, same, version);
            if (newest != own)
            {
                v = new Value { Kind = v.Kind, Name = v.Name, Class = v.Class, Format = newest, FileFormat = own, Items = fields, After = v.After };
            }
            owner = v.Class;
        }
        if (v.Items is { } items)
            for (var i = 0; i < items.Count; i++)
                if (items[i].Items is not null) { var up = Up(items[i], layouts, version, owner); if (!ReferenceEquals(up, items[i])) items[i] = up; }
        foreach (var a in v.After ?? []) if (a.Items is not null) Up(a, layouts, version, owner);
        return v;
    }

    /// <summary>A group a version has not got is given its place, never written.</summary>
    static void Places(List<Value> items, IReadOnlyList<Field> fields, int version)
    {
        var at = 0;
        foreach (var f in fields)
        {
            if (f.Kind == Kind.Aside) continue;
            if (f.Kind is Kind.Since or Kind.Before && Here(f, version) != Here(f, Newest))
            {
                if (Here(f, Newest)) items.Insert(at++, new Value { Kind = Kind.Group, Name = f.Name, Absent = true });
                else if (at > 0) { (items[at - 1].After ??= []).Insert(0, items[at]); items.RemoveAt(at); }
                continue;
            }
            if (Slot(f, version) is not null) at++;
        }
    }

    /// <summary>The section's own places, for a section whose list of fields depends on the version.</summary>
    public static Value UpSection(Value section, RecordLayouts layouts, int version)
    {
        if (layouts.OfSection(1, version) is { } fields && ReferenceEquals(fields, layouts.OfSection(1, Newest))) Places(section.Items!, fields, version);
        return Up(section, layouts, version);
    }

    /// <summary>The same values as the file's own version writes them: a copy where something has to turn.</summary>
    public static Value Down(Value v, RecordLayouts layouts, int version, string? owner = null)
    {
        var items = v.Items;
        var format = v.Format;
        int? file = v.FileFormat;
        if (v.Kind is Kind.Record or Kind.RecordNoFlag && v.Class is { } cls && items is not null)
        {
            if (file is null)
            {
                var own = FormatOf(cls, version);
                if (own is null && NewestOf(cls) is not null) throw new InvalidDataException($"this file's version of SAP2000 has no {Word(cls)} to keep it in"); // SAP2000 itself
                if (own is { } f && f < format)
                {
                    if (Misfit(layouts, cls, f, version, format, owner) is { Length: > 0 } why) throw new InvalidDataException($"how this file's version of SAP2000 keeps {Word(cls)} (format {f}) is not known field by field yet ({why})"); // SAP2000 itself
                    items = Turned(cls, items, Layout(layouts, cls, f, version, owner)!, version);
                    file = f;
                }
            }
            owner = cls;
        }
        List<Value>? made = ReferenceEquals(items, v.Items) ? null : items;
        for (var i = 0; i < (items?.Count ?? 0); i++)
        {
            if (items![i].Items is not { } inner) continue;
            if (items[i].Kind == Kind.List && inner.Count > 0 && inner[0].Class is { } kept && FormatOf(kept, version) is null && NewestOf(kept) is not null && inner.All(Idle))
            {
                made ??= [.. items];
                if (ReferenceEquals(made, items)) items = made;
                made[i] = new Value { Kind = Kind.List, Name = items[i].Name };
                continue;
            }
            var down = Down(items[i], layouts, version, owner);
            if (ReferenceEquals(down, items[i])) continue;
            made ??= [.. items];
            if (ReferenceEquals(made, items)) items = made;
            made[i] = down;
        }
        if (made is null && file == v.FileFormat) return v;
        return new Value { Kind = v.Kind, Name = v.Name, Number = v.Number, Class = v.Class, Format = v.Format, FileFormat = file, Items = made ?? items, Rows = v.Rows, Columns = v.Columns, Depth = v.Depth, Absent = v.Absent, Bytes = v.Kind == Kind.Raw ? v.Bytes : [], After = v.After };
    }

    /// <summary>A new record's fields in an older format: the places it has not got are marked, and its older ones are empty.</summary>
    static List<Value> Turned(string cls, List<Value> items, IReadOnlyList<Field> old, int version)
    {
        var made = new List<Value>(items.Count);
        foreach (var f in old)
        {
            if (f.Kind == Kind.Aside)
            {
                var last = made[^1];
                if (last.After is null) { made[^1] = last = Copy(last, last.Absent, last.Pad); last.After = [.. SdbEdits.BlankFields(f.Items!)]; }
                continue;
            }
            if (Slot(f, version) is null) continue;
            var v = items[made.Count];
            if (f.Kind == Kind.Absent && !v.Absent)
            {
                if (!Plain(cls, made.Count, v)) throw new InvalidDataException($"this file's version of SAP2000 has no place for {v.Name ?? $"value {made.Count}"} of {Word(cls)}"); // SAP2000 itself
                v = RecordReader.NotThere(f.Items![0]);
            }
            else if (f.Kind == Kind.Raw && f.Pad > 0 && v.Pad == 0)
            {
                var tail = v.Bytes.AsSpan(v.Bytes.Length - f.Pad);
                if (tail.ContainsAnyExcept((byte)0) && !PlainTail(cls, made.Count, tail)) throw new InvalidDataException($"this file's version of SAP2000 has no place for the last settings of {Word(cls)} ({Convert.ToHexString(tail)})"); // SAP2000 itself
                var bytes = (byte[])v.Bytes.Clone();
                bytes.AsSpan(bytes.Length - f.Pad).Clear();
                v = new Value { Kind = Kind.Raw, Name = v.Name, Bytes = bytes, Pad = f.Pad, After = v.After };
            }
            made.Add(v);
        }
        return made;
    }

    static Value Copy(Value v, bool absent, int pad) => new() { Kind = v.Kind, Name = v.Name, Number = v.Number, Bytes = v.Bytes, Class = v.Class, Format = v.Format, FileFormat = v.FileFormat, Items = v.Items, Rows = v.Rows, Columns = v.Columns, Depth = v.Depth, Absent = absent, Pad = pad, After = v.After };

    /// <summary>A value of a field only newer versions have that says no more than the older version means without it.</summary>
    static bool Plain(string cls, int at, Value v) => v.Number == 0 && v.Class is null && v.Items is null or { Count: 0 } && v.Bytes.All(b => b == 0) || Defaults.Contains((cls, at));

    static bool PlainTail(string cls, int at, ReadOnlySpan<byte> tail) => Tails.Contains((cls, Convert.ToHexString(tail)));

    /// <summary>Fields of newer versions whose value in a new record is the program's own default, which the older version has by itself.</summary>
    static readonly HashSet<(string Class, int At)> Defaults =
    [
        // The places of a section's tendons before the engineer changes them (22.11 and 23.03, an untouched section of each).
        ("S_TendonLayoutData", 12), ("S_TendonLayoutData", 13), ("S_TendonLayoutData", 14), ("S_TendonLayoutData", 15), ("S_TendonLayoutData", 16),
    ];

    /// <summary>The same for the end of a block of bytes: what a new record has there.</summary>
    static readonly HashSet<(string Class, string Tail)> Tails =
    [
        // A link's P-Delta and damping choices as the program first gives them.
        ("NLLINKPROPARRAY", "010000000200000001000000000000000000F03F"),
    ];

    /// <summary>Records that come with every new section and say nothing until they are used: a version without them has nothing to keep.</summary>
    static bool Idle(Value v) => v.Class == "S_TendonLayoutData" && v.Field("Pick")?.Items is { } pick && pick.All(p => p.Number is 0 or 1 && p.Bytes.All(b => b == 0));

    /// <summary>A record's name as a word for a message.</summary>
    static string Word(string cls) => cls;
}
