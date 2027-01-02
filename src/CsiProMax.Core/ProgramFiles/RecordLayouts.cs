using System.Globalization;
using System.Text;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The layouts of a program file's records, one line per class and format number, learnt from the files themselves
/// (Ahmed 2026-12-04: read and write .EDB/.SDB/.FDB without the program). A line is
/// <c>Class@format: field field ...</c>, or <c>Section@n: field ...</c> for what section n holds, in order.
/// Fields:
/// <list type="bullet">
/// <item><c>b</c> byte, <c>h</c> 2-byte, <c>i</c> 4-byte and <c>q</c> 8-byte whole number, <c>f</c> 4-byte and
/// <c>d</c> 8-byte number, <c>s</c> text after its length (7 bits a byte, as .NET writes it).</item>
/// <item><c>o</c> a record: a byte (0 none, 1 one), then the class name as text, its format number and its fields.
/// <c>O</c> the same without the first byte.</item>
/// <item><c>L(...)</c> a list: a byte (0 none), a 4-byte count, the items. <c>N(...)</c> a list without the byte.
/// <c>M(...)</c> a table: a byte (0 none), rows, columns, rows times columns items. <c>Z(...)</c> fields that are there
/// only when a byte before them is 1. <c>Y(...)</c> right after a <c>Z(...)</c>: fields that are there only when
/// that byte is 0, with no byte of their own (a record that holds either a list or one item written inline); right after
/// an <c>i</c>: fields that are there only when that number is not 0 (a beam's web openings after their count).
/// <c>I(...)</c> fields that are there only when the last byte named <c>If</c> before them was 1, also from inside a <c>Z(...)</c>;
/// <c>J(...)</c> the same by the last byte named <c>Results</c> (a designed wall keeps its results after its overwrites).
/// Right after a <c>b L(...)</c>: fields that are there only when that byte is 1 (composite beams' design envelopes).
/// <c>Q(...)</c> a value the user may have overwritten: the 4-byte number -1 when not, 0 and then the fields when so
/// (a composite beam's design overwrites). <c>Q()</c> is one no save has shown filled: a file that has it is refused.</item>
/// <item><c>xN</c> N bytes kept exactly as read, for settings whose meaning is not needed yet. <c>r</c> the bytes up
/// to the next record of a class these layouts know, kept exactly as read (a few display and import settings whose
/// length changes in a way not learnt yet); such bytes are never changed, only written back. <c>p</c> the bytes up to the
/// next text that is the program's own name with its version after it, none when it stands there at once: the levels, columns,
/// beams and walls of a Revit model the file was made from (F4, 2027-01-02), kept as read.</item>
/// <item><c>V2301(...)</c> fields only in files of format 23.01 or newer (the header's file version, 23.01 written
/// 2301); <c>W2301(...)</c> fields only in older files. A program sometimes adds a field without changing the record's
/// format number. <c>&amp;Name</c> the fields of the line <c>Name@0:</c> in place, for blocks that repeat inside a record
/// with no header of their own. <c>Class.19.04@2</c> is a line for files of format 19.04 only; it wins over
/// <c>Class@2</c> there (<c>Section.20.01@3</c> the same for a section), <c>Class.to25.00@2</c> one for files of 25.00 and older. <c>Class&lt;Owner@2</c> is a line for a record
/// read inside a record of class Owner; it wins over <c>Class@2</c> there. <c>Class&lt;Owner.3@2</c> is the same for
/// owners of format 3 only (a composite column's Eurocode items before its format 4). <c>Class&lt;Second@2</c> is the line of the
/// record a field <c>o:Second</c> holds.</item>
/// <item><c>g</c> a record named by a type GUID (a second way some records are written): the GUID as text, its
/// format number, then the fields of the line <c>G_&lt;GUID with _ for -&gt;@format</c>. <c>K(...)</c> a
/// three-dimensional table: a byte (0 none), three sizes, the items. <c>T(...)</c> fields at the end of a section that
/// older files leave out (read only when the section has bytes left).</item>
/// <item><c>F(...)</c> a list written as <c>L(...)</c> is (a byte, a 4-byte count) but with only its first item there;
/// <c>E(...)</c>, later in the same record, the other items (count less one), each with fields of its own. A SAP2000
/// temperature-dependent material writes its whole block of properties once per temperature this way (P4 save,
/// 2026-12-14); with one temperature the record is the same as with <c>L(...)</c> and an empty <c>E(...)</c>.</item>
/// <item><c>R(...)</c> a block of a fixed size with lists inside that are nearly always empty, read as one <c>xN</c> with
/// each empty list's 0 byte (an <c>N(...)</c>'s count of 0) in its place; a list that has items is kept in the block's Items, its place in the bytes in its
/// Number (a response spectrum case's eccentricity overrides, F7 save of 2026-12-22). What is known of the block by its
/// place in the bytes stays true with and without the lists.</item>
/// <item><c>D(...)</c> fields that are there only when the last byte of the design preferences record read before it is 1:
/// SAP2000 saves the results of a concrete design after the overwrites, and says so there (DR save, 2026-12-24).</item>
/// <item><c>-d:Name</c> (and <c>-L:Name</c> for a list) a field the newest version's record has and this older one has not, <c>x42/63</c> a block of 42
/// bytes whose newest form has 63, and <c>A(...)</c> fields only the older record has, kept with the field before them:
/// so every field of an older version's record is at the place the Engine looks for it at in the newest (2026-12-30).</item>
/// <item><c>P(...)</c> fields read to know how long they are, and kept together as one block of bytes: a block of settings
/// with a text in it (a zip code), whose places the Engine knows by the byte (2026-12-30).</item>
/// <item><c>(...)</c> groups fields, <c>t*k</c> repeats a field k times, <c>d:Height</c> names a field and <c>L(o):Stories</c> a list or group.</item>
/// <item><c>x@S_HingeCurveData+432</c> is one block of bytes that ends that many bytes past the name of the next record of
/// that class in it: a record made of others whose lists change its length.</item>
/// <item><c>xT+83</c> is one block of bytes: a table of whole numbers (a mark, its rows and columns, its numbers) and 83 bytes after it. A solid has one
/// with a row more than its end settings, 4 of them up to SAP2000 25.1.0 and 10 after that (2027-01-02).</item>
/// </list>
/// Text after <c>#</c> is a note. A record whose class and format have no line here is refused with its name: a
/// file is never read or written in part.
/// </summary>
public sealed partial class RecordLayouts
{
    public enum Kind { Byte, Int16, Int32, Int64, Single, Double, Text, Record, RecordNoFlag, List, ListNoFlag, Table, Present, Raw, RawToRecord, RawToProgram, Group, Since, Before, Named, GuidRecord, Cube, Tail, Otherwise, When, WhenDesigned, FirstOfList, RestOfList, RawWithLists, RawPastRecord, Overwritten, Absent, Aside, Block }

    public sealed record Field(Kind Kind, string? Name = null, IReadOnlyList<Field>? Items = null, int Size = 0, int Pad = 0);

    /// <summary>The bytes a field of an R(...) block takes with its lists empty.</summary>
    static int BlockSize(Field f) => f.Kind switch
    {
        Kind.Raw => f.Size, Kind.Byte or Kind.List => 1, Kind.Int16 => 2, Kind.Int32 or Kind.Single or Kind.ListNoFlag => 4, Kind.Int64 or Kind.Double => 8,
        _ => throw new FormatException($"A {f.Kind} has no place in an R(...) block."),
    };

    readonly Dictionary<(string Class, int Format), IReadOnlyList<Field>> layouts = new();
    readonly Dictionary<int, IReadOnlyList<Field>> sections = new();

    /// <summary>The layout of a class and format. A line written for one file version (<c>Class.19.04@2</c>) wins over the
    /// plain one in a file of exactly that version: some versions write a record differently with the same format number.</summary>
    public IReadOnlyList<Field>? Of(string cls, int format, int version = int.MaxValue)
    {
        Asked?.Add(cls);
        // Class.to25.00@2: a line for files of format 25.00 and older.
        if (version != int.MaxValue && (upTo ??= UpTo()).TryGetValue((cls, format), out var older) && version <= older.Last) return older.Fields;
        return (version == int.MaxValue ? null : layouts.GetValueOrDefault((cls + "." + VersionText(version), format))) ?? layouts.GetValueOrDefault((cls, format));
    }

    Dictionary<(string Class, int Format), (int Last, IReadOnlyList<Field> Fields)>? upTo;

    Dictionary<(string, int), (int, IReadOnlyList<Field>)> UpTo()
    {
        var made = new Dictionary<(string, int), (int, IReadOnlyList<Field>)>();
        foreach (var (key, fields) in layouts)
            if (key.Item1.LastIndexOf(".to", StringComparison.Ordinal) is > 0 and var at && key.Item1.Length == at + 8 && int.TryParse(key.Item1.AsSpan(at + 3, 2), out var year) && int.TryParse(key.Item1.AsSpan(at + 6, 2), out var update))
                made[(key.Item1[..at], key.Item2)] = (year * 100 + update, fields);
        return made;
    }

    public IReadOnlyList<Field>? OfSection(int section, int version = int.MaxValue) =>
        (version == int.MaxValue ? null : layouts.GetValueOrDefault(("Section." + VersionText(version), section))) ?? sections.GetValueOrDefault(section);

    /// <summary>2001 written as the header writes it, "20.01".</summary>
    static string VersionText(int version) => (version / 100).ToString(CultureInfo.InvariantCulture) + "." + (version % 100).ToString("00", CultureInfo.InvariantCulture);
    public int Count => layouts.Count;

    public static RecordLayouts Parse(string text) => Parse(text, null);

    /// <summary>One record written as the program writes it (its flag byte, class, format and fields), read with these
    /// layouts: for records kept as seeds (Seeds/records-etabs.txt).</summary>
    public Value ReadRecord(byte[] data, int version = int.MaxValue)
    {
        var one = new RecordLayouts();
        foreach (var (key, fields) in layouts) one.layouts[key] = fields;
        // A record named by a GUID starts with that GUID's length, not with a flag byte (FrameDesign@1).
        one.sections[0] = Fields(data.Length > 0 && data[0] == 36 ? "g" : "o");
        return new RecordReader(data, one, version).ReadSection(0, 0, data.Length).Items![0];
    }

    /// <summary>The lines of <paramref name="text"/> over those of <paramref name="under"/>: a line of the same class
    /// and format replaces the one below it, so a program built on another's records only names what it writes
    /// differently (SAFE over ETABS).</summary>
    public static RecordLayouts Parse(string text, string? under)
    {
        var result = new RecordLayouts();
        if (under is not null)
        {
            var below = Parse(under);
            foreach (var (key, fields) in below.layouts) result.layouts[key] = fields;
            foreach (var (key, fields) in below.sections) result.sections[key] = fields;
        }
        var own = new HashSet<(string, int)>();
        var number = 0;
        foreach (var raw in text.Split('\n'))
        {
            number++;
            var line = raw.Split('#')[0].Trim();
            if (line.Length == 0) continue;
            var head = System.Text.RegularExpressions.Regex.Match(line, @"^(.+)@(\d+):(.*)$");
            if (!head.Success || !int.TryParse(head.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var format))
                throw new FormatException($"Layout line {number} is not 'Class@format: fields': {line}");
            var cls = head.Groups[1].Value;
            List<Field> fields;
            try { fields = Fields(head.Groups[3].Value); }
            catch (FormatException ex) { throw new FormatException($"Layout line {number} ({cls}@{format}): {ex.Message}"); }
            if (!own.Add((cls, format))) throw new FormatException($"Layout line {number}: {cls}@{format} is given twice.");
            if (cls == "Section") result.sections[format] = fields;
            else result.layouts[(cls, format)] = fields;
        }
        foreach (var (key, fields) in result.layouts.Concat(result.sections.Select(kv => new KeyValuePair<(string, int), IReadOnlyList<Field>>(("Section", kv.Key), kv.Value))))
            foreach (var block in Named(fields))
                if (!result.layouts.ContainsKey((block, 0))) throw new FormatException($"{key.Item1}@{key.Item2} uses &{block}, but there is no line {block}@0.");
        return result;
    }

    static IEnumerable<string> Named(IEnumerable<Field> fields)
    {
        foreach (var f in fields)
        {
            if (f.Kind == Kind.Named) yield return f.Name!;
            if (f.Items is not null) foreach (var n in Named(f.Items)) yield return n;
        }
    }

    static List<Field> Fields(string spec)
    {
        var tokens = Tokens(spec);
        var at = 0;
        var fields = Sequence(tokens, ref at, null);
        if (at != tokens.Count) throw new FormatException($"')' with no '(' before it.");
        return fields;
    }

    static List<string> Tokens(string spec)
    {
        var tokens = new List<string>();
        for (var i = 0; i < spec.Length;)
        {
            var c = spec[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }
            if (c == ')' && i + 1 < spec.Length && spec[i + 1] == ':')
            {
                var stop = i + 2;
                while (stop < spec.Length && (char.IsAsciiLetterOrDigit(spec[stop]) || spec[stop] == '_')) stop++;
                tokens.Add(")"); tokens.Add(spec[(i + 1)..stop]); i = stop; continue;
            }
            if (c is '(' or ')') { tokens.Add(c.ToString()); i++; continue; }
            if (c is 'L' or 'N' or 'M' or 'Z' or 'Y' or 'K' or 'T' or 'F' or 'E' or 'R' or 'Q' or 'D' or 'I' or 'J' or 'A' or 'P' && i + 1 < spec.Length && spec[i + 1] == '(') { tokens.Add(spec.Substring(i, 2)); i += 2; continue; }
            if (c is 'V' or 'W' && i + 1 < spec.Length && char.IsAsciiDigit(spec[i + 1]))
            {
                var open = spec.IndexOf('(', i);
                if (open < 0) throw new FormatException($"'{spec[i..]}' has no '('.");
                tokens.Add(spec[i..(open + 1)]); i = open + 1; continue;
            }
            var start = i;
            while (i < spec.Length && !char.IsWhiteSpace(spec[i]) && spec[i] is not ('(' or ')') && !(i > start && spec[i] == '*')) i++;
            tokens.Add(spec[start..i]);
        }
        return tokens;
    }

    static List<Field> Sequence(List<string> tokens, ref int at, string? stop)
    {
        var fields = new List<Field>();
        while (at < tokens.Count && tokens[at] != stop)
        {
            var t = tokens[at++];
            if (t == ")") throw new FormatException("')' with no '(' before it.");
            if (t.StartsWith('*'))
            {
                if (fields.Count == 0 || !int.TryParse(t.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var k) || k < 1)
                    throw new FormatException($"'{t}' must follow a field and give how many times.");
                var last = fields[^1];
                for (var n = 1; n < k; n++) fields.Add(last);
                continue;
            }
            if (t.Length > 2 && t[0] is 'V' or 'W' && t[^1] == '(')
            {
                if (!int.TryParse(t.AsSpan(1, t.Length - 2), NumberStyles.None, CultureInfo.InvariantCulture, out var version))
                    throw new FormatException($"'{t}' must give a file version such as V2301(.");
                var inner = Sequence(tokens, ref at, ")");
                if (at >= tokens.Count) throw new FormatException($"'{t}' has no ')'.");
                at++;
                fields.Add(new Field(t[0] == 'V' ? Kind.Since : Kind.Before, Items: inner, Size: version));
                continue;
            }
            if (t.StartsWith('&'))
            {
                if (t.Length < 2) throw new FormatException("'&' must name a block.");
                fields.Add(new Field(Kind.Named, t[1..]));
                continue;
            }
            if (t is "(" or "L(" or "N(" or "M(" or "Z(" or "Y(" or "K(" or "T(" or "F(" or "E(" or "R(" or "Q(" or "D(" or "I(" or "J(" or "A(" or "P(")
            {
                var inner = Sequence(tokens, ref at, ")");
                if (at >= tokens.Count) throw new FormatException($"'{t}' has no ')'.");
                at++;
                string? groupName = null;
                if (at < tokens.Count && tokens[at].StartsWith(':')) groupName = tokens[at++][1..];
                fields.Add(new Field(t switch
                {
                    "L(" => Kind.List, "N(" => Kind.ListNoFlag, "M(" => Kind.Table, "Z(" => Kind.Present, "Y(" => Kind.Otherwise, "D(" => Kind.WhenDesigned, "I(" or "J(" => Kind.When, "A(" => Kind.Aside, "P(" => Kind.Block, "K(" => Kind.Cube, "T(" => Kind.Tail, "F(" => Kind.FirstOfList, "R(" => Kind.RawWithLists, "Q(" => Kind.Overwritten, "E(" => Kind.RestOfList, _ => Kind.Group,
                }, groupName, Items: inner, Size: t == "R(" ? inner.Sum(BlockSize) : t == "J(" ? 1 : 0));
                continue;
            }
            if (t.Length > 1 && t[0] == 'x' && int.TryParse(t.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var size))
            {
                fields.Add(new Field(Kind.Raw, Size: size));
                continue;
            }
            // x42/63: 42 bytes in the file, kept with the 21 zeros that bring them to the newest version's 63.
            if (t.Length > 3 && t[0] == 'x' && t.IndexOf('/') is > 1 and var slash
                && int.TryParse(t.AsSpan(1, slash - 1), NumberStyles.None, CultureInfo.InvariantCulture, out var here) && int.TryParse(t.AsSpan(slash + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var whole))
            {
                fields.Add(new Field(Kind.Raw, Size: here, Pad: whole - here));
                continue;
            }
            // -d:Name: a field the newest version has and this one has not.
            if (t.Length > 1 && t[0] == '-')
            {
                var first = 0;
                fields.Add(new Field(Kind.Absent, Items: t.StartsWith("-L", StringComparison.Ordinal) ? [new Field(Kind.List, t.Length > 3 ? t[3..] : null, Items: [])]
                    : Sequence([t[1..]], ref first, null)));
                continue;
            }
            // x@S_HingeCurveData+432: bytes up to that many past the name of the next record of that class.
            if (t.StartsWith("x@", StringComparison.Ordinal) && t.LastIndexOf('+') is > 2 and var plus)
            {
                fields.Add(new Field(Kind.RawPastRecord, t[2..plus], Size: int.Parse(t[(plus + 1)..], CultureInfo.InvariantCulture)));
                continue;
            }
            // x~S_HingeCurveData+55: bytes up to that many past the eight lists of the curve that record starts with. A hinge of an older version has them empty.
            if (t.StartsWith("x~", StringComparison.Ordinal) && t.LastIndexOf('+') is > 2 and var after)
            {
                fields.Add(new Field(Kind.RawPastRecord, t[2..after], Size: int.Parse(t[(after + 1)..], CultureInfo.InvariantCulture), Pad: 1));
                continue;
            }
            // xT+83: a table of whole numbers and 83 bytes after it.
            if (t.StartsWith("xT+", StringComparison.Ordinal))
            {
                fields.Add(new Field(Kind.RawPastRecord, "", Size: int.Parse(t[3..], CultureInfo.InvariantCulture), Pad: 2));
                continue;
            }
            var colon = t.IndexOf(':');
            var type = colon < 0 ? t : t[..colon];
            var name = colon < 0 ? null : t[(colon + 1)..];
            fields.Add(new Field(type switch
            {
                "b" => Kind.Byte, "h" => Kind.Int16, "i" => Kind.Int32, "q" => Kind.Int64, "f" => Kind.Single, "d" => Kind.Double,
                "s" => Kind.Text, "o" => Kind.Record, "O" => Kind.RecordNoFlag, "r" => Kind.RawToRecord, "p" => Kind.RawToProgram, "g" => Kind.GuidRecord,
                _ => throw new FormatException($"'{t}' is not a field type this reader knows."),
            }, name));
        }
        return fields;
    }

    /// <summary>The layouts that come with CSI ProMax, learnt from ETABS, SAP2000 and SAFE files.</summary>
    public static RecordLayouts Shipped(string program)
    {
        // SAFE 20 and newer are built on the same platform as the newer ETABS (Ahmed 2026-12-04: "etabs sap and safe
        // are almost the same"), so a .fdb is read by the ETABS layouts with SAFE's own lines over them: the records
        // SAFE 23 writes differently, learnt from the SAFE 23.01 files on his PC (pc-captures/safe-samples).
        if (program.StartsWith("SAFE", StringComparison.OrdinalIgnoreCase)) return Parse(Text("safe"), Text("etabs")); // ETABS itself
        return Parse(Text(program.ToLowerInvariant()));

        string Text(string name)
        {
            using var stream = typeof(RecordLayouts).Assembly.GetManifestResourceStream("layouts-" + name + ".txt")
                ?? throw new InvalidDataException($"No record layouts come with CSI ProMax for {program} files yet.");
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var text = new StringBuilder(reader.ReadToEnd());
            // Lines kept in files of their own beside the main one (layouts-etabs.links.txt, tonight's E1-E3, 2026-12-14),
            // read with it: a class and format given in both is refused as given twice.
            var assembly = typeof(RecordLayouts).Assembly;
            foreach (var extra in assembly.GetManifestResourceNames().Where(r => r.StartsWith("layouts-" + name + ".", StringComparison.Ordinal) && r.EndsWith(".txt", StringComparison.Ordinal)
                         && r != "layouts-" + name + ".txt").Order(StringComparer.Ordinal))
            {
                using var more = new StreamReader(assembly.GetManifestResourceStream(extra)!, Encoding.UTF8);
                text.Append('\n').Append(more.ReadToEnd());
            }
            return text.ToString();
        }
    }
}
