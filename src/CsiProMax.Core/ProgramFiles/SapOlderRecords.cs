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
        Formats.Value.GetValueOrDefault(cls) is not { } seen ? null : seen.LastOrDefault(s => s.Version <= version) is { Format: > 0 } own ? own.Format
        // No example of that version happens to have one, though the list it stands in is there: the first format it had.
        : seen.Length > 0 && !New.Contains(cls) ? seen[0].Format : null;

    /// <summary>Records that came with a later version, as the files before it have no place for them.</summary>
    static readonly HashSet<string> New = ["S_TendonLayoutData", "S_TendonPickData"];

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
            // Its own format is kept beside it also when the number is the newest one: a record without it is one the change made.
            {
                v = new Value { Kind = v.Kind, Name = v.Name, Class = v.Class, Format = newest, FileFormat = own, Items = fields, After = v.After };
            }
            // An older record says how a frame's hinges are spread by having some: they are placed one by one (5), and none is the default (1).
            if (v.Class == "S_HingeProp" && own == 2 && fields is [_, { } hinge]) fields[1] = new Value { Kind = Kind.Raw, Name = hinge.Name, Bytes = HingeUp(hinge.Bytes), After = hinge.After };
            if (v.Class == "S_Hinge" && own == 3 && fields[0].Bytes is { Length: 56 } at && at.AsSpan(0, 12).ContainsAnyExcept((byte)0)) HingePlaceTail.CopyTo(at, 24);
            if (v.Class == "S_FrameHingeAssign" && v.Field("DistType") is { Absent: true } spread) spread.Number = Hinged(fields) ? 5 : 1;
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

    /// <summary>What of the change a version has no place for, every cause of it, for the save's message.</summary>
    [ThreadStatic] static List<string>? missing;

    static void Missing(string what) { if (missing is null) throw new InvalidDataException(what); if (!missing.Contains(what)) missing.Add(what); }

    /// <summary>A section as the file's own version writes it. Everything its version has no place for is named at once.</summary>
    public static Value DownSection(Value section, RecordLayouts layouts, int version)
    {
        missing = [];
        try
        {
            var down = Down(section, layouts, version);
            return missing.Count == 0 ? down : throw new InvalidDataException(string.Join("; ", missing));
        }
        finally { missing = null; }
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
                if (own is null && NewestOf(cls) is not null) Missing($"this file's version of SAP2000 has no {Word(cls)} to keep it in"); // SAP2000 itself
                // The same number with other fields in an older version (S_Material 2 of 21.0): one made by 26.3's has every place filled.
                if (own is { } f && (f < format || f == format && Layout(layouts, cls, f, version, owner) is { } mine && !ReferenceEquals(mine, Layout(layouts, cls, f, Newest, owner))))
                {
                    if (Misfit(layouts, cls, f, version, format, owner) is { Length: > 0 } why) { Missing($"how this file's version of SAP2000 keeps {Word(cls)} (format {f}) is not known field by field yet ({why})"); return v; } // SAP2000 itself
                    items = Turned(cls, items, Layout(layouts, cls, f, version, owner)!, version);
                    file = f;
                }
            }
            if (v.FileFormat is null && version < 2511) items = FourEnds(cls, items);
            owner = cls;
            if (cls == "SECTIONARRAY") Moduli(v, items);
            if (cls == "S_Hinge" && (file ?? format) == 3 && items is [{ Pad: 32, Bytes: { Length: 56 } place } spot, ..] && place.AsSpan(24).ContainsAnyExcept((byte)0))
            {
                if (!RelativeHinge(place.AsSpan(24))) Missing("this file's version of SAP2000 has no place for a hinge's distance given as a length, nor for a hinge length of its own"); // SAP2000 itself
                items = [new Value { Kind = Kind.Raw, Name = spot.Name, Bytes = [.. place[..24], .. new byte[32]], Pad = 32, After = spot.After }, .. items.Skip(1)];
            }
            if (cls == "S_HingeProp" && (file ?? format) == 2 && items is [_, { } hinge]) items = [items[0], new Value { Kind = Kind.Raw, Name = hinge.Name, Bytes = HingeDown(hinge.Bytes), After = hinge.After }];
        }
        List<Value>? made = ReferenceEquals(items, v.Items) ? null : items;
        var held = made is null && v.Class is not null && items is not null;
        // A place this version has not got that the change filled in.
        for (var i = 0; held && i < items!.Count; i++)
        {
            if (items![i] is not { Absent: true } f || f.Number == 0 && f.Class is null && f.Items is not { Count: > 0 } && f.Bytes.All(b => b == 0)) continue;
            if (!Plain(v.Class!, i, f) && !Implied(v.Class!, i, items)) Missing($"this file's version of SAP2000 has no place for {f.Name ?? $"value {i}"} of {Word(v.Class!)}"); // SAP2000 itself
            made ??= [.. items];
            if (!ReferenceEquals(made, items)) items = made;
            made[i] = new Value { Kind = f.Kind, Name = f.Name, Absent = true, After = f.After };
        }
        for (var i = 0; i < (items?.Count ?? 0); i++)
        {
            if (items![i].Items is not { } inner) continue;
            if (items[i].Kind == Kind.List && inner.Count > 0 && inner[0].Class is { } kept && FormatOf(kept, version) is null && NewestOf(kept) is not null && inner.All(Idle))
            {
                made ??= [.. items];
                made[i] = new Value { Kind = Kind.List, Name = items[i].Name };
                continue;
            }
            var down = Down(items[i], layouts, version, owner);
            if (ReferenceEquals(down, items[i])) continue;
            made ??= [.. items];
            made[i] = down;
        }
        // The list as it is written, with what was turned in it: the places went to the records from before (2027-01-02).
        if (v.Kind == Kind.List && (made ?? items) is { Count: > 0 } areas && areas[0].Class == "S_AREAOBJECTS") AreaPlaces(areas);
        if (v.Kind == Kind.List && (made ?? items) is { Count: > 0 } solids && solids[0].Class == "S_SOLIDOBJECTS") SolidPlaces(solids);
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
                if (last.After is null) { made[^1] = last = Copy(last, last.Absent, last.Pad); last.After = cls == "S_AREAOBJECTS" ? NewAreaDesign(f.Items!) : [.. SdbEdits.BlankFields(f.Items!)]; if (cls == "S_FrameHingeResult") NewHingeResult(last.After); }
                continue;
            }
            if (Slot(f, version) is null) continue;
            var v = items[made.Count];
            if (f.Kind == Kind.Absent && !v.Absent)
            {
                if (!Plain(cls, made.Count, v) && !Implied(cls, made.Count, items)) Missing($"this file's version of SAP2000 has no place for {v.Name ?? $"value {made.Count}"} of {Word(cls)}"); // SAP2000 itself
                v = RecordReader.NotThere(f.Items![0]);
            }
            else if (f.Kind == Kind.Raw && f.Pad > 0 && v.Pad == 0)
            {
                var tail = v.Bytes.AsSpan(v.Bytes.Length - f.Pad);
                if (cls == "S_Hinge" && tail.Length == 32 && RelativeHinge(tail)) tail = default;
                if (tail.ContainsAnyExcept((byte)0) && !PlainTail(cls, made.Count, tail)) Missing($"this file's version of SAP2000 has no place for the last settings of {Word(cls)} ({Convert.ToHexString(tail)})"); // SAP2000 itself
                var bytes = (byte[])v.Bytes.Clone();
                bytes.AsSpan(bytes.Length - f.Pad).Clear();
                v = new Value { Kind = Kind.Raw, Name = v.Name, Bytes = bytes, Pad = f.Pad, After = v.After };
            }
            made.Add(v);
        }
        return made;
    }

    /// <summary>The concrete shell design settings SAP2000 26.0 (format 6) keeps at the end of an area, for an area the Engine adds: each of its three parts names
    /// its kind by a GUID, and with none SAP2000 26.3 doesn't open the file ("The value cannot be an empty string"). The same in all 65 areas of a file SAP2000
    /// saved, but for the area's own GUID and its place, which <see cref="AreaPlaces"/> writes (2027-01-02).</summary>
    internal static List<Value> NewAreaDesign(IReadOnlyList<Field> fields)
    {
        // A part read only when there is one (Y, Z in the layout) is there, but for the byte of an area that has none.
        List<Value> Filled(IReadOnlyList<Field> of) => [.. of.Select(f => f.Kind == Kind.Otherwise && f.Items!.Count > 1 || f.Kind == Kind.Present && f.Name is null && f.Items!.Count > 1
            ? new Value { Kind = f.Kind, Name = f.Name, Items = Filled(f.Items!) } : f.Kind == Kind.Otherwise ? new Value { Kind = f.Kind, Name = f.Name } : SdbEdits.BlankFields([f])[0])];
        var made = Filled(fields);
        if (AreaDesign(made) is not { } end) return made;
        void Text(int at, string s) => end[at].Bytes = System.Text.Encoding.UTF8.GetBytes(s);
        foreach (var (at, guid) in new[] { (0, "d20bcf9b-e828-4e18-b851-65ab553d76c2"), (5, "ebe18b27-f0c9-478c-aa38-282c25d14c14"), (8, "83aec8f3-7af8-42f3-9efc-57f8bf983b81"), (18, "bc8f5e7b-94bc-4b8d-8e24-fef681cb90e0"), (21, "7951d4d1-9f34-41e7-afe6-ecce4af86296") }) Text(at, guid);
        Text(3, Guid.NewGuid().ToString());
        foreach (var at in new[] { 1, 2, 4, 6, 7, 10, 20, 22 }) end[at].Number = 1;
        foreach (var at in new[] { 11, 17 }) end[at].Number = 2;
        foreach (var at in new[] { 12, 13, 14, 15, 23, 24, 25 }) end[at].Bytes = BitConverter.GetBytes(1.0);
        end[16].Number = -5;
        return made;
    }

    /// <summary>The values at the end of an area of SAP2000 26.0, one after the other (19 is its overwrites, which hold 20 to 27), or null for an area without that design.</summary>
    static List<Value>? AreaDesign(List<Value>? end) =>
        end is [{ } first, { Kind: Kind.Otherwise, Items: { Count: 20 } own }, ..] && own[18] is { Kind: Kind.Present } over
            ? [first, .. own.Take(19), .. over.Items is { Count: 9 } set ? set.Skip(1) : []] : null;

    /// <summary>A frame section of SAP2000 20 to 23 keeps one elastic modulus each way beside the two of today: the smaller of top and bottom, left and right. A section
    /// the Engine adds or changes had none there, or those of the section it was made from (2027-01-02).</summary>
    static void Moduli(Value section, List<Value> items)
    {
        if (items.Find(i => i.After is [{ Name: "S33" }, { Name: "S22" }]) is not { After: { } own }) return;
        foreach (var (at, one, two) in new[] { (0, "S33Top", "S33Bot"), (1, "S22Left", "S22Right") })
        {
            if (section.Field(one) is not { Bytes.Length: 8 } a || section.Field(two) is not { Bytes.Length: 8 } b || !(a.Double > 0 && b.Double > 0)) continue;
            var had = own[at].Bytes.Length == 8 ? own[at].Double : 0;
            if (Math.Abs(had - a.Double) > 1e-9 * a.Double && Math.Abs(had - b.Double) > 1e-9 * b.Double) own[at].Bytes = BitConverter.GetBytes(Math.Min(a.Double, b.Double));
        }
    }

    /// <summary>A hinge's results end with three numbers in 20.1, 0 before a run. SAP2000 26.3 stops at a list that isn't there ("Unknown version encountered", 2027-01-02).</summary>
    static void NewHingeResult(List<Value> end)
    {
        if (end is [{ Kind: Kind.List } numbers]) numbers.Items = [.. Enumerable.Range(0, 3).Select(_ => new Value { Kind = Kind.Double, Bytes = new byte[8] })];
    }

    /// <summary>Joints, frames, areas, solids and links have two lists of 4 yes or no up to SAP2000 25.1.0, and of 10 from 25.1.1 on; a solid also has a table with a
    /// row for each and one more. An object the Engine adds has today's 10, and with 11 rows SAP2000 26.3 doesn't open a 20.1 file with a solid (read from
    /// 1,500 files of 20.0 to 26.3, 2027-01-02).</summary>
    static List<Value> FourEnds(string cls, List<Value> items)
    {
        if (cls is not ("S_POINTOBJECTS" or "S_LINEOBJECTS" or "S_AREAOBJECTS" or "S_SOLIDOBJECTS" or "S_NLLINKOBJECTS")) return items;
        var made = items;
        for (var i = 0; i < items.Count; i++)
        {
            Value? four = null;
            if (items[i] is { Kind: Kind.List, Items: { Count: 10 } ten } && ten.TrueForAll(b => b.Kind == Kind.Byte))
            {
                if (ten.Skip(4).Any(b => b.Number != ten[3].Number)) continue;
                four = new Value { Kind = Kind.List, Name = items[i].Name, Items = [.. ten.Take(4)], After = items[i].After };
            }
            else if (cls == "S_SOLIDOBJECTS" && items[i] is { Kind: Kind.Raw, Bytes: { Length: 356 } table } && table[0] == 1 && BitConverter.ToInt32(table, 1) == 11 && BitConverter.ToInt32(table, 5) == 6)
            {
                if (table.AsSpan(9 + 120, 144).ContainsAnyExcept((byte)0)) Missing("this file's version of SAP2000 has no place for the last settings of a solid"); // SAP2000 itself
                byte[] older = [1, 5, 0, 0, 0, .. table.AsSpan(5, 4 + 120), .. table.AsSpan(273)];
                four = new Value { Kind = Kind.Raw, Name = items[i].Name, Bytes = older, After = items[i].After };
            }
            if (four is null) continue;
            if (ReferenceEquals(made, items)) made = [.. items];
            made[i] = four;
        }
        return made;
    }

    /// <summary>A solid's record up to SAP2000 26.2.1 ends with a 1 and the solid's own place in the model.</summary>
    static void SolidPlaces(List<Value> solids)
    {
        for (var i = 0; i < solids.Count; i++)
        {
            if (solids[i].Items?.Find(v => v.Kind == Kind.Raw && v.After is { Count: 2 }) is not { After: { } end } table || end[1].Kind != Kind.Int32) continue;
            if (end[0].Number == 0)
            {
                end[0].Number = 1;
                // A new one: the two ones today's table ends with came later too.
                if (table.Bytes is [.., 1, 1]) table.Bytes = [.. table.Bytes[..^2], 0, 0];
            }
            if (end[1].Number != i + 1) end[1].Number = i + 1;
        }
    }

    /// <summary>The area's own place in the model, which that end of an area names too: an area added or deleted moves it.</summary>
    static void AreaPlaces(List<Value> areas)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < areas.Count; i++)
        {
            if (areas[i].Items?.Select(v => AreaDesign(v.After)).FirstOrDefault(v => v is not null) is not { } end || end[9].Kind != Kind.Int32) continue;
            if (end[9].Number != i + 1) end[9].Number = i + 1;
            // An area copied from another one has a name of its own there, and none of the other's design results.
            if (seen.Add(end[3].Text)) continue;
            end[3].Bytes = System.Text.Encoding.UTF8.GetBytes(Guid.NewGuid().ToString());
            if (end.Count == 28) end[26].Items = null;
        }
    }

    /// <summary>What the newest S_Hinge has after the 24 bytes of the older one, for a hinge at a relative distance without a length of its own.</summary>
    static readonly byte[] HingePlaceTail = Convert.FromHexString("000000000000000001000000010000009A9999999999B93F000000000000F03F");

    /// <summary>True for a hinge at a relative distance and without a length of its own: what the older record has a place for.</summary>
    static bool RelativeHinge(ReadOnlySpan<byte> tail) => BitConverter.ToInt32(tail[8..]) is 0 or 1 && BitConverter.ToInt32(tail[12..]) is 0 or 1;

    /// <summary>A hinge property of SAP2000 20 to 25.0 (S_HingeProp format 2) as the newest version keeps it (format 3): the curves, surfaces and hysteresis
    /// are the same byte for byte. The newest has two more bytes before "use yield force" and "use yield displacement", and another end: whose hinge it is, that
    /// it is a generated one, and the frame's place, where 2 and 1 stand for the older one's 1 and 0. Learnt from the six hinges of a 20.1 file beside
    /// those of 26.3 (Ahmed's PC, 2027-01-02).</summary>
    static byte[] HingeUp(byte[] b)
    {
        var k = b.AsSpan().IndexOf("S_HingeNLProp"u8) + 13;
        if (k < 13 || b.Length < k + 100 || BitConverter.ToInt32(b, k) != 2) throw new InvalidDataException("A hinge property of a shape not learnt.");
        var end = b.AsSpan(b.Length - 18);
        return [.. b[..k], 3, 0, 0, 0, .. b[(k + 4)..(k + 12)], 0, 0, .. b[(k + 12)..^18], 0, 0, 0, 0, .. end[..8], .. BitConverter.GetBytes(BitConverter.ToInt32(end[8..]) + 1), .. end[12..16], 1, 0, 0, 0, 1, .. end[16..]];
    }

    static byte[] HingeDown(byte[] b)
    {
        var k = b.AsSpan().IndexOf("S_HingeNLProp"u8) + 13;
        if (k < 13 || b.Length < k + 100 || BitConverter.ToInt32(b, k) != 3) throw new InvalidDataException("A hinge property of a shape not learnt.");
        if (b[k + 12] != 0 || b[k + 13] != 0 || BitConverter.ToInt32(b, b.Length - 27) != 0) Missing("this file's version of SAP2000 has no place for a setting of this hinge property"); // SAP2000 itself
        var end = b.AsSpan(b.Length - 23);
        return [.. b[..k], 2, 0, 0, 0, .. b[(k + 4)..(k + 12)], .. b[(k + 14)..^27], .. end[..8], .. BitConverter.GetBytes(Math.Max(0, BitConverter.ToInt32(end[8..]) - 1)), .. end[12..16], .. end[21..]];
    }

    static bool Hinged(List<Value> assign) => assign.Exists(i => i.Name == "Hinges" && i.Items is { Count: > 0 });

    /// <summary>A frame's hinges placed one by one, or none at all: the older record says so by its list, and the rest of the newer one is not used.</summary>
    static bool Implied(string cls, int at, List<Value> items) =>
        // The coupled model's yield stress repeats the material's own strength, which the older record has.
        cls == "S_Material" && items[at].Name == "YieldStress" ||
        // The ASCE 41-17 part of a hinge that isn't one of ASCE 41-17.
        cls == "S_Hinge" && items[at].Name == "ASCE4117" && BitConverter.ToInt32(items[0].Bytes, 8) != 6 ||
        cls == "S_FrameHingeAssign" && (!Hinged(items) || items[0].Number == 5);

    static Value Copy(Value v, bool absent, int pad) => new() { Kind = v.Kind, Name = v.Name, Number = v.Number, Bytes = v.Bytes, Class = v.Class, Format = v.Format, FileFormat = v.FileFormat, Items = v.Items, Rows = v.Rows, Columns = v.Columns, Depth = v.Depth, Absent = absent, Pad = pad, After = v.After };

    /// <summary>A value of a field only newer versions have that says no more than the older version means without it.</summary>
    static bool Plain(string cls, int at, Value v) => v.Number == 0 && v.Class is null && v.Items is null or { Count: 0 } && v.Bytes.All(b => b == 0) || Defaults.Contains((cls, at)) || Untouched.Value.Contains((cls, at, Said(v)));

    static bool PlainTail(string cls, int at, ReadOnlySpan<byte> tail)
    {
        if (Tails.Contains((cls, Convert.ToHexString(tail)))) return true;
        foreach (var e in Ends.Value) if (e.Class == cls && e.At == at && e.Bytes.AsSpan().EndsWith(tail)) return true;
        return false;
    }

    /// <summary>A value as text, to see whether two say the same.</summary>
    static string Said(Value v) => v.Items is { } items ? $"{v.Class}@{v.Format}({string.Join(' ', items.Select(Said))})" : v.Class is null && v.Bytes.Length == 0 ? v.Number.ToString(CultureInfo.InvariantCulture) : Convert.ToHexString(v.Bytes);

    static readonly Lazy<List<(string Class, int At, Value Value)>> Shipped = new(() =>
    {
        var all = new List<(string, int, Value)>();
        void Walk(Value v)
        {
            for (var i = 0; i < (v.Items?.Count ?? 0); i++)
            {
                if (v.Class is { } cls && v.Kind is Kind.Record or Kind.RecordNoFlag && v.Class is not null) all.Add((v.Class, i, v.Items![i]));
                Walk(v.Items![i]);
            }
        }
        if (BlankFiles.Shipped("sap2000") is { } bytes) Walk(ProgramModel.Open(ProgramFile.Read(bytes)).Section(1));
        return all;
    });

    /// <summary>What SAP2000 26.3 writes in each field of a model in which nothing was chosen (the file that ships with CSI ProMax): a new record
    /// with the same there says no more than an older version means without the field.</summary>
    static readonly Lazy<HashSet<(string Class, int At, string Value)>> Untouched = new(() => [.. Shipped.Value.Select(x => (x.Class, x.At, Said(x.Value)))]);
    static readonly Lazy<List<(string Class, int At, byte[] Bytes)>> Ends = new(() => [.. Shipped.Value.Where(x => x.Value.Kind == Kind.Raw).Select(x => (x.Class, x.At, x.Value.Bytes))]);

    /// <summary>Fields of newer versions whose value in a new record is the program's own default, which the older version has by itself.</summary>
    static readonly HashSet<(string Class, int At)> Defaults =
    [
        // The places of a section's tendons before the engineer changes them (22.11 and 23.03, an untouched section of each).
        ("S_TendonLayoutData", 12), ("S_TendonLayoutData", 13), ("S_TendonLayoutData", 14), ("S_TendonLayoutData", 15), ("S_TendonLayoutData", 16),
    ];

    internal const string LinkEnd = "010000000200000001000000000000000000F03F";

    /// <summary>The same for the end of a block of bytes: what a new record has there.</summary>
    static readonly HashSet<(string Class, string Tail)> Tails =
    [
        // A link's P-Delta and damping choices as the program first gives them.
        ("NLLINKPROPARRAY", LinkEnd),
    ];

    /// <summary>Records that come with every new section and say nothing until they are used: a version without them has nothing to keep.</summary>
    static bool Idle(Value v) => v.Class == "S_TendonLayoutData" && v.Field("Pick")?.Items is { } pick && pick.All(p => p.Number is 0 or 1 && p.Bytes.All(b => b == 0));

    /// <summary>A record's name as a word for a message.</summary>
    static string Word(string cls) => cls;
}
