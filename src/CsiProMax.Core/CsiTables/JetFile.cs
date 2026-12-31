using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace CsiProMax.CsiTables;

/// <summary>The kinds of column an Access table of a CSI program has.</summary>
public enum JetType { YesNo = 1, Byte = 2, Integer = 3, Long = 4, Currency = 5, Single = 6, Double = 7, Date = 8, Binary = 9, Text = 10, Ole = 11, Memo = 12, Guid = 15, Numeric = 16 }

/// <summary>A column of an Access table.</summary>
public sealed record JetColumn(string Name, JetType Type);

/// <summary>A table of an Access database. A value is a string, a double, an int, a bool, a DateTime, a byte[] or null.</summary>
public sealed record JetTable(string Name, List<JetColumn> Columns, List<object?[]> Rows);

/// <summary>
/// Reads and writes Microsoft Access databases (.mdb of Access 2000 and later, .accdb) without Access or its drivers, so SAP2000's and
/// ETABS's Import and Export to Access and the Advanced Report Writer's Existing Access File work on any PC (Ahmed 2026-12-31: "Find ways
/// of these refuses"). The file is pages of 4096 bytes: a table's definition (type 2), its rows (type 1), the indexes (3 and 4) and
/// maps of the pages each table has. Writing starts from an empty database (Seeds/blank-access-notice.txt says whose) and adds the
/// tables' pages, their rows in the lists MSysObjects and MSysACEs, and those lists' indexes again. A database with a password or
/// of Access 97 is refused by name.
/// </summary>
public static class JetFile
{
    const int Page = 4096, Catalogue = 2, Rights = 3, MostText = 255, MostRow = 4000, LongPiece = 4076;

    static int I16(byte[] b, int at) => BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(at));
    static int I32(byte[] b, int at) => BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(at));
    static void P16(byte[] b, int at, int v) => BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(at), (ushort)v);
    static void P32(byte[] b, int at, int v) => BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(at), v);

    // ---------------------------------------------------------------- reading

    sealed record Column(string Name, JetType Type, int Number, int VarAt, int FixedAt, int Length, bool Fixed, bool Packed = false);
    sealed record Index(List<int> Columns, int MapRow, int MapPage, int Root);
    sealed record Definition(int PageNumber, byte[] Bytes, List<Column> Columns, List<Index> Indexes, int MostColumns, int VarColumns, int RealIndexes);

    sealed class Book(List<byte[]> pages)
    {
        public readonly List<byte[]> Pages = pages;

        public byte[] At(int page, int type)
        {
            if (page < 0 || page >= Pages.Count || Pages[page][0] != type) throw new InvalidDataException("The Access database is damaged, or has a password, or was not closed properly.");
            return Pages[page];
        }

        /// <summary>The bytes of a row of a page, by the page's list of places (rows go in from the page's end).</summary>
        public ArraySegment<byte> Row(byte[] page, int row, out int flags)
        {
            if (row >= I16(page, 12)) throw new InvalidDataException("The Access database is damaged.");
            var place = I16(page, 14 + 2 * row);
            flags = place & 0xE000;
            var (from, to) = (place & 0x1FFF, row == 0 ? Page : I16(page, 12 + 2 * row) & 0x1FFF);
            if (from > to || to > Page) throw new InvalidDataException("The Access database is damaged.");
            return new(page, from, to - from);
        }

        public ArraySegment<byte> Pointed(int pointer) => Row(At((int)((uint)pointer >> 8), 1), pointer & 0xFF, out _);

        /// <summary>The pages a map names: bits after a first page, or the numbers of pages that hold the bits.</summary>
        public IEnumerable<int> Mapped(int pointer)
        {
            var map = Pointed(pointer).ToArray();
            if (map[0] == 0)
            {
                var start = I32(map, 1);
                for (var i = 0; i < (map.Length - 5) * 8; i++) if ((map[5 + i / 8] >> i % 8 & 1) != 0) yield return start + i;
            }
            else
                for (var n = 0; 1 + 4 * n + 4 <= map.Length; n++)
                    if (I32(map, 1 + 4 * n) is > 0 and var at)
                    {
                        var bits = At(at, 5);
                        for (var i = 0; i < (Page - 4) * 8; i++) if ((bits[4 + i / 8] >> i % 8 & 1) != 0) yield return n * (Page - 4) * 8 + i;
                    }
        }

        public Definition Define(int page)
        {
            var bytes = At(page, 2).ToList();
            for (int next = I32(Pages[page], 4), n = 0; next != 0; next = I32(Pages[next], 4))
            {
                if (++n > 200) throw new InvalidDataException("The Access database is damaged.");
                bytes.AddRange(At(next, 2).Skip(8));
            }
            var b = bytes.ToArray();
            var (most, vars, count, slots, real) = (I16(b, 41), I16(b, 43), I16(b, 45), I32(b, 47), I32(b, 51));
            var at = 63 + 12 * real;
            var places = Enumerable.Range(0, count).Select(i => at + 25 * i).ToList();
            at += 25 * count;
            var columns = new List<Column>();
            foreach (var p in places)
            {
                var length = I16(b, at);
                columns.Add(new(Encoding.Unicode.GetString(b, at + 2, length), (JetType)b[p], I16(b, p + 5), I16(b, p + 7), I16(b, p + 21), I16(b, p + 23), (b[p + 15] & 1) != 0, (b[p + 16] & 1) != 0));
                at += 2 + length;
            }
            var indexes = new List<Index>();
            for (var i = 0; i < real; i++, at += 52)
                indexes.Add(new(Enumerable.Range(0, 10).Select(c => I16(b, at + 4 + 3 * c)).Where(c => c != 0xFFFF).ToList(), b[at + 34], I32(b, at + 34) >>> 8, I32(b, at + 38)));
            return new(page, b, columns, indexes, most, vars, real);
        }

        public IEnumerable<ArraySegment<byte>> Rows(Definition d)
        {
            foreach (var number in Mapped(I32(d.Bytes, 55)))
            {
                if (number >= Pages.Count || Pages[number][0] != 1 || I32(Pages[number], 4) != d.PageNumber) continue;
                var page = Pages[number];
                for (var r = 0; r < I16(page, 12); r++)
                {
                    var row = Row(page, r, out var flags);
                    if ((flags & 0x8000) != 0) continue;
                    yield return (flags & 0x4000) != 0 ? Pointed(I32([.. row.Take(4)], 0)) : row;
                }
            }
        }

        public object?[] Values(Definition d, ArraySegment<byte> segment)
        {
            var r = segment.ToArray();
            var stored = I16(r, 0);
            var mask = r.Length - (stored + 7) / 8;
            var vars = d.VarColumns > 0 ? I16(r, mask - 2) : 0;
            return d.Columns.Select(c =>
            {
                var has = c.Number < stored && (r[mask + c.Number / 8] >> c.Number % 8 & 1) != 0;
                if (c.Type == JetType.YesNo) return has;
                if (!has) return null;
                if (c.Fixed) return Value(c, r, 2 + c.FixedAt, c.Length);
                if (c.VarAt >= vars) return null;
                var from = I16(r, mask - 4 - 2 * c.VarAt);
                return Value(c, r, from, I16(r, mask - 6 - 2 * c.VarAt) - from);
            }).ToArray();
        }

        object? Value(Column c, byte[] r, int at, int length) => c.Type switch
        {
            JetType.Byte => (int)r[at],
            JetType.Integer => (int)(short)I16(r, at),
            JetType.Long => I32(r, at),
            JetType.Currency => BinaryPrimitives.ReadInt64LittleEndian(r.AsSpan(at)) / 10000.0,
            // A single in its own shortest digits, not a double's tail of them.
            JetType.Single => double.Parse(BitConverter.ToSingle(r, at).ToString("R", System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture),
            JetType.Double => BitConverter.ToDouble(r, at),
            JetType.Date => BitConverter.ToDouble(r, at) is > -657435 and < 2958466 and var days ? DateTime.FromOADate(days) : null,
            JetType.Text => Words(r.AsSpan(at, length)),
            JetType.Memo => Words(Long(r, at, length)),
            JetType.Ole => Long(r, at, length),
            JetType.Guid => new Guid(r.AsSpan(at, 16)).ToString("B").ToUpperInvariant(),
            JetType.Numeric => Numeric(r, at, length),
            _ => r[at..(at + length)],
        };

        static object? Numeric(byte[] r, int at, int length)
        {
            // A sign and sixteen bytes, each four of them with their last byte first; the scale is not carried here.
            var whole = 0.0;
            for (var w = 0; w < 4 && 1 + 4 * w + 4 <= length; w++) whole = whole * 4294967296.0 + BinaryPrimitives.ReadUInt32LittleEndian(r.AsSpan(at + 1 + 4 * w));
            return r[at] != 0 ? -whole : whole;
        }

        /// <summary>A long value: in the row, in one piece elsewhere, or in a chain of pieces.</summary>
        byte[] Long(byte[] r, int at, int length)
        {
            if (length < 12) return [];
            var (size, kind, pointer) = (I32(r, at) & 0x3FFFFFFF, r[at + 3] >> 6, I32(r, at + 4));
            if (kind == 2) return r[(at + 12)..Math.Min(at + length, at + 12 + size)];
            if (kind == 1) return [.. Pointed(pointer).Take(size)];
            var found = new List<byte>(size);
            while (pointer != 0 && found.Count < size)
            {
                var piece = Pointed(pointer).ToArray();
                pointer = I32(piece, 0);
                found.AddRange(piece.Skip(4));
            }
            return [.. found.Take(size)];
        }

        /// <summary>Text: two bytes a letter, or after FF FE one byte a letter, with a 0 between stretches of one and of two.</summary>
        static string Words(ReadOnlySpan<byte> b)
        {
            if (b.Length < 2 || b[0] != 0xFF || b[1] != 0xFE) return Encoding.Unicode.GetString(b[..(b.Length & ~1)]);
            var (text, one) = (new StringBuilder(), true);
            for (var i = 2; i < b.Length;)
            {
                if (b[i] == 0) { one = !one; i++; continue; }
                if (one) text.Append((char)b[i++]);
                else if (i + 1 < b.Length) { text.Append((char)(b[i] | b[i + 1] << 8)); i += 2; }
                else break;
            }
            return text.ToString();
        }
    }

    static Book Open(byte[] bytes)
    {
        if (bytes.Length < 3 * Page || Encoding.ASCII.GetString(bytes, 4, 15) is not ("Standard Jet DB" or "Standard ACE DB")) throw new InvalidDataException("This is no Microsoft Access database.");
        if (bytes[0x14] == 0) throw new InvalidDataException("This Access database is of Access 97, which the Engine does not read. Save it again as a newer .mdb or .accdb in Access.");
        var book = new Book(Enumerable.Range(0, bytes.Length / Page).Select(i => bytes.AsSpan(i * Page, Page).ToArray()).ToList());
        if (book.Pages[Catalogue][0] != 2 || book.Pages[Catalogue][1] != 1) throw new InvalidDataException("This Access database has a password. Take the password off in Access, then open it here.");
        return book;
    }

    /// <summary>The tables of the database that a person made, in the order of their names; linked tables are left out.</summary>
    public static List<JetTable> Read(byte[] bytes)
    {
        var book = Open(bytes);
        var list = book.Define(Catalogue);
        int C(string name) => list.Columns.FindIndex(c => c.Name == name);
        var (id, called, type, flags) = (C("Id"), C("Name"), C("Type"), C("Flags"));
        return book.Rows(list).Select(r => book.Values(list, r))
            .Where(v => v[type] is 1 && ((v[flags] as int? ?? 0) & unchecked((int)0x80000002)) == 0 && v[called] is string n && !n.StartsWith("MSys", StringComparison.OrdinalIgnoreCase) && !n.StartsWith('~'))
            .OrderBy(v => (string)v[called]!, StringComparer.OrdinalIgnoreCase)
            .Select(v =>
            {
                var d = book.Define((int)v[id]!);
                // The columns in the order they were made in, as Access shows them.
                var order = Enumerable.Range(0, d.Columns.Count).OrderBy(i => d.Columns[i].Number).ToList();
                return new JetTable((string)v[called]!, order.Select(i => new JetColumn(d.Columns[i].Name, d.Columns[i].Type)).ToList(),
                    book.Rows(d).Select(r => { var all = book.Values(d, r); return order.Select(i => all[i]).ToArray(); }).ToList());
            }).ToList();
    }

    // ---------------------------------------------------------------- writing

    /// <summary>A database of these tables. Text of more than 255 letters makes its column a memo, as Access needs.</summary>
    public static byte[] Write(IReadOnlyList<JetTable> tables, bool accdb = false)
    {
        using var packed = typeof(JetFile).Assembly.GetManifestResourceStream(accdb ? "blank-access.accdb.gz" : "blank-access.mdb.gz")!;
        using var unpacked = new GZipStream(packed, CompressionMode.Decompress);
        using var blank = new MemoryStream();
        unpacked.CopyTo(blank);
        var book = Open(blank.ToArray());
        var named = Named(tables);
        // The lists' new pages come first, so their maps reach them; how many they are does not depend on the tables' own page numbers.
        var start = book.Pages.Count;
        var lists = List(new Book(book.Pages.Select(p => (byte[])p.Clone()).ToList()), named.Select((t, i) => (t.Name, 1000 + i)).ToList()) - start;
        var made = new List<byte[]>();
        var at = new List<(string, int)>();
        foreach (var t in named)
        {
            at.Add((t.Name, start + lists + made.Count));
            made.AddRange(Build(t, start + lists + made.Count));
        }
        if (List(book, at) - start != lists) throw new InvalidOperationException("The Access database's list of tables came out in another size.");
        book.Pages.AddRange(made);
        Use(book);
        if (book.Pages.Count * (long)Page >= 2L << 30) throw new InvalidDataException("The tables are more than the 2 GB an Access database can hold. Pick fewer tables, or export to Excel or text.");
        var bytes = new byte[book.Pages.Count * Page];
        for (var i = 0; i < book.Pages.Count; i++) book.Pages[i].CopyTo(bytes, i * Page);
        return bytes;
    }

    /// <summary>The names as Access takes them: 64 letters at most, none twice, and no . ! ` [ or ].</summary>
    static List<JetTable> Named(IReadOnlyList<JetTable> tables)
    {
        static string One(string name, HashSet<string> had)
        {
            var clean = string.Concat(name.Trim().Select(c => c is '.' or '!' or '`' or '[' or ']' || c < ' ' ? '_' : c));
            if (clean.Length == 0) clean = "Table";
            clean = clean[..Math.Min(64, clean.Length)].TrimEnd();
            for (var (n, plain) = (2, clean); !had.Add(clean); n++) clean = plain[..Math.Min(plain.Length, 63 - n.ToString(System.Globalization.CultureInfo.InvariantCulture).Length)] + " " + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return clean;
        }
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return tables.Select(t =>
        {
            if (t.Columns.Count is 0 or > 255) throw new InvalidDataException($"The table {t.Name} has {t.Columns.Count} fields; an Access table has 1 to 255.");
            var fields = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return t with { Name = One(t.Name, names), Columns = t.Columns.Select(c => c with { Name = One(c.Name, fields) }).ToList() };
        }).ToList();
    }

    static byte[] Words(string text)
    {
        // One byte a letter where every letter fits in one, as Access does for a column with Unicode compression.
        if (text.Length > 2 && text.All(c => c is > '\0' and <= '\xFF')) return [0xFF, 0xFE, .. Encoding.Latin1.GetBytes(text)];
        return Encoding.Unicode.GetBytes(text);
    }

    /// <summary>A row: the count of columns, the fixed values, the others one after the other, their places backwards, and which are not empty.</summary>
    static byte[] Row(int columns, int variable, int fixedSize, IEnumerable<(Column Column, byte[]? Value)> values)
    {
        var (all, mask, places) = (values.ToList(), new byte[(columns + 7) / 8], new int[variable + 1]);
        var row = new List<byte>(new byte[2 + fixedSize]);
        foreach (var (c, value) in all.Where(v => v.Column.Fixed && v.Value is not null))
        {
            mask[c.Number / 8] |= (byte)(1 << c.Number % 8);
            for (var i = 0; i < value!.Length; i++) row[2 + c.FixedAt + i] = value[i];
        }
        foreach (var (c, value) in all.Where(v => !v.Column.Fixed).OrderBy(v => v.Column.VarAt))
        {
            places[c.VarAt] = row.Count;
            if (value is null) continue;
            mask[c.Number / 8] |= (byte)(1 << c.Number % 8);
            row.AddRange(value);
        }
        places[variable] = row.Count;
        if (variable > 0)
        {
            for (var i = variable; i >= 0; i--) { row.Add((byte)places[i]); row.Add((byte)(places[i] >> 8)); }
            row.Add((byte)variable); row.Add((byte)(variable >> 8));
        }
        row.AddRange(mask);
        var bytes = row.ToArray();
        P16(bytes, 0, columns);
        return bytes;
    }

    /// <summary>Rows in pages of their table, and the page and row each went to.</summary>
    static (List<byte[]> Pages, List<(int Page, int Row)> Places) Pack(IEnumerable<byte[]> rows, int owner, int first)
    {
        var (pages, places) = (new List<byte[]>(), new List<(int, int)>());
        byte[]? page = null;
        int count = 0, end = 0;
        void Close() { if (page is not null) { P16(page, 2, end - 14 - 2 * count); P16(page, 12, count); } }
        foreach (var row in rows)
        {
            if (page is null || count == 255 || end - row.Length < 14 + 2 * (count + 1))
            {
                Close();
                page = new byte[Page];
                (page[0], page[1], count, end) = (1, 1, 0, Page);
                P32(page, 4, owner);
                pages.Add(page);
            }
            end -= row.Length;
            row.CopyTo(page, end);
            P16(page, 14 + 2 * count, end);
            places.Add((first + pages.Count - 1, count++));
        }
        Close();
        return (pages, places);
    }

    /// <summary>A map row of pages from <paramref name="from"/> to before <paramref name="to"/>; past 512 pages the bits are on pages of their own.</summary>
    static byte[] Map(int from, int to, Func<byte[], int> add)
    {
        var map = new byte[69];
        if (from >= to) return map;
        var start = from & ~7;
        if (to - start <= 512)
        {
            P32(map, 1, start);
            for (var p = from; p < to; p++) map[5 + (p - start) / 8] |= (byte)(1 << (p - start) % 8);
            return map;
        }
        map[0] = 1;
        const int Each = (Page - 4) * 8;
        for (var n = from / Each; n * Each < to; n++)
        {
            var bits = new byte[Page];
            (bits[0], bits[1]) = (5, 1);
            for (var p = Math.Max(from, n * Each); p < Math.Min(to, (n + 1) * Each); p++) bits[4 + p % Each / 8] |= (byte)(1 << p % Each % 8);
            P32(map, 1 + 4 * n, add(bits));
        }
        return map;
    }

    static List<byte[]> Build(JetTable t, int first)
    {
        var kinds = t.Columns.Select((c, i) => c.Type == JetType.Text && t.Rows.Any(r => r[i] is string { Length: > MostText }) ? JetType.Memo : c.Type).ToArray();
        while (true)
        {
            int fixedAt = 0, varAt = 0, number = 0;
            // The memos last among the values of no fixed size, as Access places them.
            var texts = kinds.Count(k => k == JetType.Text);
            var memoAt = texts;
            var columns = t.Columns.Select((c, i) =>
            {
                var (size, isFixed) = kinds[i] switch { JetType.YesNo => (1, true), JetType.Long => (4, true), JetType.Double or JetType.Date => (8, true), JetType.Text => (MostText * 2, false), JetType.Memo => (0, false), var k => throw new NotSupportedException($"A column of kind {k} is not written.") };
                var made = new Column(c.Name, kinds[i], number++, isFixed ? 0 : kinds[i] == JetType.Memo ? memoAt++ : varAt++, isFixed ? fixedAt : 0, size, isFixed);
                if (isFixed && kinds[i] != JetType.YesNo) fixedAt += size;
                return made;
            }).ToList();
            var variable = columns.Count(c => !c.Fixed);
            // A row Access would not take: its longest text goes to a memo, then the next, until it fits.
            int Size(object?[] r) => 8 + fixedAt + 2 * variable + columns.Count / 8 + columns.Sum(c => c.Fixed ? 0 : r[c.Number] is not string { Length: > 0 } s ? 0 : c.Type == JetType.Memo ? 12 : Words(s).Length);
            if (t.Rows.FirstOrDefault(r => Size(r) > MostRow) is { } wide)
            {
                var longest = columns.Where(c => c.Type == JetType.Text).MaxBy(c => (wide[c.Number] as string)?.Length ?? 0) ?? throw new InvalidDataException($"A row of the table {t.Name} is longer than Access takes.");
                kinds[longest.Number] = JetType.Memo;
                continue;
            }
            return Build(t, first, columns, variable, fixedAt);
        }
    }

    static List<byte[]> Build(JetTable t, int first, List<Column> columns, int variable, int fixedSize)
    {
        var memos = columns.Where(c => c.Type == JetType.Memo).ToList();
        if (2 + 2 * memos.Count > 56) throw new InvalidDataException($"The table {t.Name} has {memos.Count} fields of more than 255 letters; an Access table written here has 27 at most.");
        // The definition: 63 bytes, 25 a column, the names, ten a memo column, FF FF.
        var d = new List<byte>(new byte[63 + 25 * columns.Count]);
        foreach (var c in columns) { var name = Encoding.Unicode.GetBytes(c.Name); d.Add((byte)name.Length); d.Add((byte)(name.Length >> 8)); d.AddRange(name); }
        var memoAt = d.Count;
        d.AddRange(new byte[10 * memos.Count]);
        d.AddRange([0xFF, 0xFF]);
        var b = d.ToArray();
        (b[0], b[1], b[24], b[40]) = (2, 1, 1, (byte)'N');
        P32(b, 8, b.Length); P32(b, 12, 1625); P32(b, 16, t.Rows.Count);
        P16(b, 41, columns.Count); P16(b, 43, variable); P16(b, 45, columns.Count);
        for (var i = 0; i < columns.Count; i++)
        {
            var (c, p) = (columns[i], 63 + 25 * i);
            b[p] = (byte)c.Type;
            P32(b, p + 1, 1625); P16(b, p + 5, c.Number); P16(b, p + 7, c.VarAt); P16(b, p + 9, c.Number);
            if (c.Type is JetType.Text or JetType.Memo) { P16(b, p + 11, 1033); b[p + 16] = 1; }
            b[p + 15] = (byte)(c.Fixed ? 3 : 2);
            P16(b, p + 21, c.FixedAt); P16(b, p + 23, c.Length);
        }
        // Its pages: the definition's first, the maps', the definition's others, then the memos' and the rows'.
        var pages = new List<byte[]> { new byte[Page], new byte[Page] };
        int Add(byte[] page) { pages.Add(page); return first + pages.Count - 1; }
        for (int done = Page, last = 0; done < b.Length; done += Page - 8)
        {
            var more = new byte[Page];
            (more[0], more[1]) = (2, 1);
            var part = Math.Min(Page - 8, b.Length - done);
            Array.Copy(b, done, more, 8, part);
            P16(more, 2, Math.Max(0, Page - 8 - part - 8));
            var at = Add(more);
            if (last == 0) P32(b, 4, at); else P32(pages[last], 4, at);
            last = pages.Count - 1;
        }
        P16(b, 2, Math.Max(0, Page - b.Length - 8));

        var pointers = new Dictionary<(int Row, int Column), (int Size, bool Chain, int Pointer)>();
        var maps = new List<byte[]> { new byte[69], new byte[69] };
        foreach (var c in memos)
        {
            // The pieces of a long text are written from its last, so each can name the next.
            var (pieces, own, from) = (new List<byte[]>(), new List<(int Row, int First, int Count, int Size)>(), first + pages.Count);
            for (var r = 0; r < t.Rows.Count; r++)
            {
                if (t.Rows[r][c.Number] is not string { Length: > 0 } s) continue;
                var words = s.Length <= 1024 ? Words(s) : Encoding.Unicode.GetBytes(s);
                if (words.Length <= LongPiece) { own.Add((r, pieces.Count, 1, words.Length)); pieces.Add(words); continue; }
                var parts = words.Chunk(LongPiece - 4).Select(x => (byte[])[0, 0, 0, 0, .. x]).ToList();
                own.Add((r, pieces.Count, parts.Count, words.Length));
                pieces.AddRange(parts);
            }
            var (long_, places) = Pack(pieces, 0x4C41564C, from); // "LVAL"
            foreach (var o in own)
            {
                int Pointer(int n) => places[n].Page << 8 | places[n].Row;
                for (var n = o.First; n < o.First + o.Count - 1; n++)
                {
                    var page = long_[places[n].Page - from];
                    P32(page, I16(page, 14 + 2 * places[n].Row), Pointer(n + 1));
                }
                pointers[(o.Row, c.Number)] = (o.Size, o.Count > 1, Pointer(o.First));
            }
            pages.AddRange(long_);
            var m = memoAt + 10 * memos.IndexOf(c);
            P16(b, m, c.Number);
            P32(b, m + 2, first + 1 << 8 | maps.Count); P32(b, m + 6, first + 1 << 8 | maps.Count + 1);
            maps.Add(Map(from, from + long_.Count, Add));
            maps.Add(new byte[69]);
        }

        var rowsAt = first + pages.Count;
        var (data, _) = Pack(t.Rows.Select((r, n) => Row(columns.Count, variable, fixedSize, columns.Select(c => (c, Bytes(c, r[c.Number], n))))), first, rowsAt);
        pages.AddRange(data);
        maps[0] = Map(rowsAt, rowsAt + data.Count, Add);
        P32(b, 55, first + 1 << 8); P32(b, 59, first + 1 << 8 | 1);
        Array.Copy(b, pages[0], Math.Min(Page, b.Length));
        pages[1] = Pack(maps, 0, first + 1).Pages.Single();
        return pages;

        byte[]? Bytes(Column c, object? value, int row) => c.Type switch
        {
            JetType.YesNo => value is true ? [] : null,
            _ when value is null => null,
            JetType.Long => BitConverter.GetBytes((int)value!),
            JetType.Double => BitConverter.GetBytes((double)value!),
            JetType.Date => BitConverter.GetBytes(((DateTime)value!).ToOADate()),
            JetType.Memo => pointers.TryGetValue((row, c.Number), out var at) ? Long(at.Size, at.Chain, at.Pointer) : null,
            _ => (string)value! is { Length: > 0 } s ? Words(s) : null,
        };
        static byte[] Long(int size, bool chain, int pointer)
        {
            var b = new byte[12];
            P32(b, 0, size | (chain ? 0 : 1 << 30));
            P32(b, 4, pointer);
            return b;
        }
    }

    /// <summary>Adds the tables to MSysObjects and MSysACEs with their indexes and maps, on pages after the book's last; answers how many pages it has then.</summary>
    static int List(Book book, List<(string Name, int Page)> tables)
    {
        if (tables.Count == 0) return book.Pages.Count;
        var (list, rights) = (book.Define(Catalogue), book.Define(Rights));
        static object? V(Definition d, object?[] row, string column) => row[d.Columns.FindIndex(c => c.Name == column)];
        var listed = book.Rows(list).Select(r => book.Values(list, r)).ToList();
        var parent = (int)V(list, listed.Single(r => V(list, r, "Name") is "Tables"), "Id")!;
        var owner = (byte[])V(list, listed.Single(r => V(list, r, "Name") is "MSysDb"), "Owner")!;
        // A new table gives the rights to everyone its folder's rights name.
        var who = book.Rows(rights).Select(r => book.Values(rights, r)).Where(r => V(rights, r, "ObjectId") is int id && id == parent).Select(r => (byte[])V(rights, r, "SID")!).ToList();
        var now = BitConverter.GetBytes(DateTime.Now.ToOADate());
        AddRows(book, list, tables.Select(t => new Dictionary<string, object>
        {
            ["Id"] = t.Page, ["ParentId"] = parent, ["Name"] = t.Name, ["Type"] = (short)1, ["DateCreate"] = now, ["DateUpdate"] = now, ["Owner"] = owner, ["Flags"] = 0,
        }).ToList());
        AddRows(book, rights, tables.SelectMany(t => who.Select(w => new Dictionary<string, object> { ["ObjectId"] = t.Page, ["SID"] = w, ["ACM"] = 1048575 })).ToList());
        return book.Pages.Count;
    }

    static void AddRows(Book book, Definition d, List<Dictionary<string, object>> rows)
    {
        var fixedSize = d.Columns.Where(c => c.Fixed && c.Type != JetType.YesNo).Max(c => c.FixedAt + c.Length);
        var from = book.Pages.Count;
        var (pages, places) = Pack(rows.Select(r => Row(d.MostColumns, d.VarColumns, fixedSize, d.Columns.Select(c => (c, r.GetValueOrDefault(c.Name) switch
        {
            null => null, int i => BitConverter.GetBytes(i), short i => BitConverter.GetBytes(i), // The lists' own names are not packed: Access takes one packed there for other letters, and finds no table by its name (SAP2000's
            // Error 91 on every file of ours, 2026-12-31).
            string s => c.Packed ? Words(s) : Encoding.Unicode.GetBytes(s), var bytes => (byte[]?)bytes,
        })))), d.PageNumber, from);
        book.Pages.AddRange(pages);
        Mark(book, I32(d.Bytes, 55), from, book.Pages.Count);
        var first = book.Pages[d.PageNumber];
        P32(first, 16, I32(first, 16) + rows.Count);
        for (var n = 0; n < d.Indexes.Count; n++)
        {
            var index = d.Indexes[n];
            var had = Entries(book.At(index.Root, 4));
            var keyed = rows.Select((r, i) => (byte[])[.. index.Columns.SelectMany(c => Key(r.GetValueOrDefault(d.Columns.Single(x => x.Number == c).Name))), (byte)(places[i].Page >> 16), (byte)(places[i].Page >> 8), (byte)places[i].Page, (byte)places[i].Row]);
            WriteIndex(book, d, index, [.. had.Concat(keyed).Order(Comparer<byte[]>.Create((a, b) => a.AsSpan().SequenceCompareTo(b)))]);
            // How many different keys the index has.
            if (63 + 12 * n + 8 <= Page) P32(first, 63 + 12 * n + 4, I32(first, 63 + 12 * n + 4) + rows.Select(r => string.Join('|', index.Columns.Select(c => r.GetValueOrDefault(d.Columns.Single(x => x.Number == c).Name)))).Distinct().Count());
        }
    }

    static void Mark(Book book, int pointer, int from, int to)
    {
        var map = book.Pointed(pointer);
        if (map[0] != 0 || BinaryPrimitives.ReadInt32LittleEndian(map.AsSpan(1)) != 0 || to > (map.Count - 5) * 8) throw new InvalidDataException("There are more tables than the Engine can put in an Access database. Pick fewer.");
        for (var p = from; p < to; p++) map[5 + p / 8] |= (byte)(1 << p % 8);
    }

    const int EntriesAt = 480, MaskAt = 27;

    /// <summary>The entries of an index page: the bits say where each ends, and all but the first leave out the letters they share.</summary>
    static List<byte[]> Entries(byte[] page)
    {
        var (found, from, shared) = (new List<byte[]>(), 0, I16(page, 24));
        for (var i = 1; i < (EntriesAt - MaskAt) * 8; i++)
        {
            if ((page[MaskAt + i / 8] >> i % 8 & 1) == 0) continue;
            var own = page[(EntriesAt + from)..(EntriesAt + i)];
            found.Add(found.Count == 0 ? own : [.. found[0].Take(shared), .. own]);
            from = i;
        }
        return found;
    }

    static void WriteIndex(Book book, Definition d, Index index, List<byte[]> entries)
    {
        const int Room = Page - EntriesAt;
        var root = book.Pages[index.Root];
        if (entries.Sum(e => e.Length) <= Room) { Fill(root, 4, 0, d.PageNumber, entries); return; }
        // Leaves on pages of their own, and the root names the last entry of each.
        var (leaves, size) = (new List<List<byte[]>> { new() }, 0);
        foreach (var e in entries)
        {
            if (size + e.Length > Room) { leaves.Add([]); size = 0; }
            leaves[^1].Add(e); size += e.Length;
        }
        var from = book.Pages.Count;
        var tops = leaves.Select((l, i) => (byte[])[.. l[^1], (byte)(from + i >> 24), (byte)(from + i >> 16), (byte)(from + i >> 8), (byte)(from + i)]).ToList();
        if (tops.Sum(e => e.Length) > Room) throw new InvalidDataException("There are more tables than the Engine can put in an Access database. Pick fewer.");
        for (var i = 0; i < leaves.Count; i++)
        {
            var page = new byte[Page];
            Fill(page, 4, 0, d.PageNumber, leaves[i]);
            P32(page, 12, i == 0 ? 0 : from + i - 1);
            P32(page, 16, i == leaves.Count - 1 ? 0 : from + i + 1);
            book.Pages.Add(page);
        }
        Fill(root, 3, 1, d.PageNumber, tops);
        Mark(book, index.MapPage << 8 | index.MapRow, from, book.Pages.Count);
    }

    static void Fill(byte[] page, byte type, byte level, int owner, List<byte[]> entries)
    {
        Array.Clear(page);
        (page[0], page[1], page[26]) = (type, 1, level);
        P32(page, 4, owner);
        var at = 0;
        foreach (var e in entries) { e.CopyTo(page, EntriesAt + at); at += e.Length; page[MaskAt + at / 8] |= (byte)(1 << at % 8); }
        P16(page, 2, Page - EntriesAt - at);
    }

    /// <summary>The map of the whole database on page 1, whose bits are the pages not used.</summary>
    static void Use(Book book)
    {
        var row = book.Row(book.Pages[1], 0, out _);
        var used = book.Pages.Count;
        if (used <= 512) { for (var p = 0; p < used; p++) row[5 + p / 8] &= (byte)~(1 << p % 8); return; }
        const int Each = (Page - 4) * 8;
        var count = used / Each + 1;
        if ((used + count) / Each + 1 > count) count++;
        row.AsSpan().Clear();
        row[0] = 1;
        for (var n = 0; n < count; n++)
        {
            var bits = new byte[Page];
            (bits[0], bits[1]) = (5, 1);
            for (var i = 0; i < Each; i++) if (n * Each + i >= used + count) bits[4 + i / 8] |= (byte)(1 << i % 8);
            BinaryPrimitives.WriteInt32LittleEndian(row.AsSpan(1 + 4 * n), used + n);
            book.Pages.Add(bits);
        }
    }

    // ---------------------------------------------------------------- a value's bytes in an index

    /// <summary>How each of the first 256 letters is ordered: S its bytes; I its bytes and an accent; U a letter like - and ' that is put after the text; X left out.</summary>
    const string Order =
        "X U3 U4 U5 U6 U7 U8 U9 UA S803 S804 S805 S806 S807 UB UC UD UE UF U10 U11 U12 U13 U14 U15 U16 U17 U18 U19 U1A U1B U1C S7 S9 SA SC SE S10 S12 U80 S14 " +
        "S16 S18 S2C S1A U82 S1C S1E S36 S38 S3A S3C S3E S40 S42 S44 S46 S48 S20 S22 S2E S30 S32 S24 S26 S4A S4C S4D S4F S51 S53 S55 S57 S59 S5B S5C S5E S60 " +
        "S62 S64 S66 S68 S69 S6B S6D S6F S71 S73 S75 S76 S78 S27 S29 S2A S2B02 S2B03 S2B07 S4A S4C S4D S4F S51 S53 S55 S57 S59 S5B S5C S5E S60 S62 S64 S66 S68 " +
        "S69 S6B S6D S6F S71 S73 S75 S76 S78 S2B09 S2B0B S2B0D S2B0F U1D U1E U1F U20 U21 U22 U23 U24 U25 U26 U27 U28 U29 U2A U2B U2C U2D U2E U2F U30 U31 U32 " +
        "U33 U34 U35 U36 U37 U38 U39 U3A U3B U3C U3D S802 S2B10 S34A6 S34A7 S34A8 S34A9 S2B11 S34AA S2B12 S34AB I4A,3 S3305 S34AC U83 S34AD S2B13 S34AE S3304 " +
        "S3A S3C S2B14 S34AF S34B0 S34B1 S2B15 S38 I64,3 S3307 S3712 S3716 S371A S2B16 I4A,F I4A,E I4A,12 I4A,19 I4A,13 I4A,1A S4A51 I4D,1C I51,F I51,E I51,12 " +
        "I51,13 I59,F I59,E I59,12 I59,13 I4F,68 I62,19 I64,F I64,E I64,12 I64,19 I64,13 S3309 I64,21 I6F,F I6F,E I6F,12 I6F,13 I76,E S6D57 S6B6B I4A,F I4A,E " +
        "I4A,12 I4A,19 I4A,13 I4A,1A S4A51 I4D,1C I51,F I51,E I51,12 I51,13 I59,F I59,E I59,12 I59,13 I4F,68 I62,19 I64,F I64,E I64,12 I64,19 I64,13 S330A " +
        "I64,21 I6F,F I6F,E I6F,12 I6F,13 I76,E S6D57 I76,13";

    static readonly string[] Letters = Order.Split(' ');

    static byte[] Key(object? value)
    {
        if (value is null) return [0];
        if (value is int n) { var b = new byte[5]; b[0] = 0x7F; BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(1), (uint)n ^ 0x80000000); return b; }
        var (text, accents, after, letters, accented) = (new List<byte> { 0x7F }, new List<byte>(), new List<byte>(), 0, 0);
        foreach (var c in ((string)value).TrimEnd(' '))
        {
            // The files' names have no letter past the first 256 in SAP2000 or ETABS; one that does goes in by the letter _.
            var code = Letters[c < 256 ? c : '_'];
            var parts = code[1..].Split(',');
            var own = parts[0].Length == 0 ? [] : Convert.FromHexString(parts[0].PadLeft(parts[0].Length + 1 & ~1, '0'));
            if (code[0] is 'S' or 'I') text.AddRange(own);
            if (code[0] == 'I')
            {
                while (accented < letters) { accents.Add(2); accented++; }
                accents.AddRange(Convert.FromHexString(parts[1].PadLeft(2, '0')));
                accented++;
            }
            if (code[0] == 'U')
            {
                var place = 7 + 4 * (accents.Count + letters - accented) | 0x8000;
                after.AddRange([(byte)(place >> 8), (byte)place, 6, .. own]);
            }
            if (code[0] is 'S' or 'I') letters++;
        }
        text.Add(1);
        while (accents.Count > 0 && accents[^1] <= 2) accents.RemoveAt(accents.Count - 1);
        text.AddRange(accents);
        if (after.Count > 0) { text.AddRange([1, 1, 1]); text.AddRange(after); }
        text.Add(0);
        return [.. text];
    }
}
