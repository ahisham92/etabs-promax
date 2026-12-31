using System.Text;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// SAP2000's own table formats file (.fmt): which fields each database table shows, under which headings, how wide, with
/// how many decimals, in which order, the rows its filter keeps and their sort. Learned from SAP2000 26.3's SapDefaultFormatFile.fmt (2026-12-31),
/// whose 261 tables all read to the byte. The file is 48 letters (the program, its version and the file's version, 16
/// each), the number of tables, then the tables one after the other. SAP2000 writes over a longer file without cutting it,
/// so what stands after the last table is left over from before and is not read. Whatever a change does not touch goes
/// back byte for byte.
/// </summary>
public sealed class SapTableFormats
{
    /// <summary>A field of a table as the file has it. Field 0 of each table is empty: SAP2000 counts from 1.</summary>
    public sealed class Field
    {
        public string Name = "", Heading = "";
        /// <summary>10 text, 7 a real number, 4 a whole number.</summary>
        public int Type;
        internal string TypeText = "";
        public bool Shown;
        /// <summary>Repeated at the start of each part of a table too wide for the page: the object, the load case.</summary>
        public bool Key;
        /// <summary>A new part of the table starts after this field.</summary>
        public bool PartEnds;
        internal short Spare;
        /// <summary>0 left, 1 right, 2 centre, 3 as the value is.</summary>
        public int Align;
        /// <summary>The unit SAP2000's form shows the width in: 1 inches, 2 millimetres. The width itself stays in twips.</summary>
        public int WidthUnit;
        /// <summary>The column's width in twips, 1440 to the inch.</summary>
        public double Width;
        /// <summary>The column's width in letters, for text files.</summary>
        public int Letters;
        internal double Zero;
        /// <summary>Decimals, or -1 for a value that has none.</summary>
        public int Decimals;
        internal int NumberKind; internal short Flag;
        /// <summary>Digits a small number keeps at least; with fewer it is written with an exponent. 0: no such rule.</summary>
        public int Digits;
        internal short MinusOne;
        /// <summary>The field's row of the Basic filter: its operator, a place in <see cref="Operators"/>, and its value. SAP2000 keeps a length in millimetres
        /// (1 stands for 0.001 in a table in metres, X5-basic.fmt of 2026-12-31).</summary>
        public int FilterOperator; public string FilterValue = "";
        /// <summary>SAP2000's number for the field's kind of value: 2 a coordinate, 3 a length, 32 a force, 139 a word...</summary>
        public int Quantity;
        internal short QuantityUnits;
        /// <summary>The field's place among the columns, from 1. The file keeps the fields in the table's own order.</summary>
        public int Place;
        /// <summary>Its line in the form's list, which has lines of its own for each split and what is repeated after it.</summary>
        internal int Line;
        public Field Copy() => (Field)MemberwiseClone();
    }

    public sealed class Table
    {
        internal short Start = 0;
        public List<Field> Fields = [];
        public string Name = "", Title = "";
        public bool Filtered;
        /// <summary>The filter that counts while <see cref="Filtered"/>: 1 Quick, 2 Basic, 3 Advanced. The other two keep what was typed.</summary>
        public int FilterMode;
        /// <summary>The Quick filter: a field, an operator of <see cref="Operators"/> and a value.</summary>
        public string QuickField = ""; public int QuickOperator; public string QuickValue = "";
        /// <summary>The Advanced filter's words: CaseType &lt;&gt; 'LinModal' And CaseType &lt;&gt; 'Combination'.</summary>
        public string Filter = "";
        /// <summary>Sort By and its four Then By, a field and whether it goes down. Number 0 is always empty: SAP2000 counts from 1.</summary>
        internal bool HasSort; internal string[] SortFields = ["", "", "", "", "", ""]; internal int[] SortDown = new int[6];
        internal string Source = ""; internal byte[] End = new byte[16];

        public List<(string Field, bool Down)> Sort
        {
            get => HasSort ? [.. Enumerable.Range(1, 5).Where(i => SortFields[i].Length > 0).Select(i => (SortFields[i], SortDown[i] != 0))] : [];
            set { HasSort = value.Count > 0; for (var i = 0; i < 6; i++) (SortFields[i], SortDown[i]) = i > 0 && i <= value.Count ? (value[i - 1].Field, value[i - 1].Down ? 1 : 0) : ("", 0); }
        }

        /// <summary>The fields in the order of the columns.</summary>
        public List<Field> InOrder => [.. Fields.Skip(1).OrderBy(f => f.Place)];

        /// <summary>Puts the columns in this order; a field not named keeps its place after them. Where the order, a split or a repeated field is another than before, the lines of the form's list are counted again.</summary>
        public void Order(IReadOnlyList<Field>? order, string before)
        {
            if (order is not null) { var n = 0; foreach (var f in order.Concat(InOrder.Except(order)).ToList()) f.Place = ++n; }
            if (Lines == before) return;
            var (more, keys) = (0, Fields.Count(f => f.Key));
            foreach (var f in InOrder) { f.Line = f.Place + more; if (f.PartEnds) more += 1 + keys; }
        }
        /// <summary>The columns' order, splits and repeated fields, to see whether a change touched them.</summary>
        public string Lines => string.Join(" ", Fields.Skip(1).Select(f => $"{f.Place}{(f.Key ? "k" : "")}{(f.PartEnds ? "e" : "")}"));
    }

    /// <summary>The operators of the Quick and Basic filters in the order of SAP2000's list, which is their number in the file (&lt;= is 6, Between 8).</summary>
    public static readonly string[] Operators = ["None", "=", "<>", ">", "<", ">=", "<=", "Like", "Between", "IsNull", "NotLike", "NotBetween", "IsNotNull"];

    private string _head = "SAP2000         18.2.0          9.00            ";
    public List<Table> Tables { get; } = [];
    public Table? this[string name] => Tables.LastOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public static SapTableFormats Read(byte[] file)
    {
        var f = new SapTableFormats();
        using var r = new BinaryReader(new MemoryStream(file), Encoding.Latin1);
        try
        {
            f._head = Encoding.Latin1.GetString(r.ReadBytes(48));
            if (!f._head.StartsWith("SAP2000 ", StringComparison.Ordinal)) throw new InvalidDataException("it does not start as SAP2000's table formats files do");
            var count = r.ReadInt32();
            if (count is < 0 or > 5000) throw new InvalidDataException("its number of tables cannot be right");
            for (var i = 0; i < count; i++) f.Tables.Add(ReadTable(r, i + 1));
        }
        catch (EndOfStreamException) { throw new InvalidDataException($"it ends in its table {f.Tables.Count + 1}"); }
        return f;
    }

    private static Table ReadTable(BinaryReader r, int number)
    {
        InvalidDataException Bad(string what) => new($"its table {number} {what}");
        var t = new Table { Start = r.ReadInt16() };
        var fields = r.ReadInt32();
        if (r.ReadInt16() != 1 || r.ReadInt32() != fields + 1 || r.ReadInt32() != 0 || fields is < 0 or > 2000) throw Bad("is not laid out as the ones known");
        for (var i = 0; i <= fields; i++)
            t.Fields.Add(new Field
            {
                Name = Str(r), Heading = Str(r), Type = r.ReadInt32(), TypeText = Str(r), Shown = r.ReadInt16() != 0, Key = r.ReadInt16() != 0, PartEnds = r.ReadInt16() != 0, Spare = r.ReadInt16(),
                Align = r.ReadInt32(), WidthUnit = r.ReadInt32(), Width = r.ReadDouble(), Letters = r.ReadInt32(), Zero = r.ReadDouble(), Decimals = r.ReadInt32(), NumberKind = r.ReadInt32(),
                Flag = r.ReadInt16(), Digits = r.ReadInt32(), MinusOne = r.ReadInt16(), FilterOperator = r.ReadInt32(), FilterValue = Str(r), Quantity = r.ReadInt32(), QuantityUnits = r.ReadInt16(),
                Place = r.ReadInt32(), Line = r.ReadInt32(),
            });
        t.Name = Str(r); t.Title = Str(r);
        if (t.Name.Length == 0 || t.Name.Any(char.IsControl)) throw Bad("has no name");
        t.Filtered = r.ReadInt16() != 0; t.FilterMode = r.ReadInt32(); t.QuickField = Str(r); t.QuickOperator = r.ReadInt32(); t.QuickValue = Str(r); t.Filter = Str(r);
        t.HasSort = r.ReadInt16() != 0; Six(); for (var i = 0; i < 6; i++) t.SortFields[i] = Str(r);
        Six(); for (var i = 0; i < 6; i++) t.SortDown[i] = r.ReadInt32();
        t.Source = Str(r); t.End = Take(r, 16);
        return t;
        void Six() { if (r.ReadInt16() != 1 || r.ReadInt32() != 6 || r.ReadInt32() != 0) throw Bad("has a sort that is not laid out as the ones known"); }
    }

    /// <summary>The file with its changes, ending after its last table.</summary>
    public byte[] Write()
    {
        var m = new MemoryStream();
        using var w = new BinaryWriter(m, Encoding.Latin1);
        w.Write(Encoding.Latin1.GetBytes(_head)); w.Write(Tables.Count);
        foreach (var t in Tables)
        {
            w.Write(t.Start); w.Write(t.Fields.Count - 1); w.Write((short)1); w.Write(t.Fields.Count); w.Write(0);
            foreach (var f in t.Fields)
            {
                Put(w, f.Name); Put(w, f.Heading); w.Write(f.Type); Put(w, f.TypeText); Yes(w, f.Shown); Yes(w, f.Key); Yes(w, f.PartEnds); w.Write(f.Spare);
                w.Write(f.Align); w.Write(f.WidthUnit); w.Write(f.Width); w.Write(f.Letters); w.Write(f.Zero); w.Write(f.Decimals); w.Write(f.NumberKind);
                w.Write(f.Flag); w.Write(f.Digits); w.Write(f.MinusOne); w.Write(f.FilterOperator); Put(w, f.FilterValue); w.Write(f.Quantity); w.Write(f.QuantityUnits);
                w.Write(f.Place); w.Write(f.Line);
            }
            Put(w, t.Name); Put(w, t.Title);
            Yes(w, t.Filtered); w.Write(t.FilterMode); Put(w, t.QuickField); w.Write(t.QuickOperator); Put(w, t.QuickValue); Put(w, t.Filter);
            Yes(w, t.HasSort); Six(); foreach (var f in t.SortFields) Put(w, f);
            Six(); foreach (var n in t.SortDown) w.Write(n);
            Put(w, t.Source); w.Write(t.End);
        }
        w.Flush();
        return m.ToArray();
        void Six() { w.Write((short)1); w.Write(6); w.Write(0); }
    }

    /// <summary>Says which filter counts, 0 to 3 as in the form: None, Quick, Basic, Advanced. What the others hold stays, as SAP2000 leaves it.</summary>
    public static void SetFilterMode(Table t, int mode)
    {
        if (mode == (t.Filtered ? t.FilterMode : 0)) return;
        t.Filtered = mode > 0; t.FilterMode = mode;
    }

    /// <summary>
    /// Adds a table the file has no format for, each field shown. A field is laid out as one of the same name and kind of
    /// value in the file's other tables, or as SAP2000's plain text or number column. Null, and nothing added, when a field
    /// has a unit that no field of that name shows: its number for the kind of value is not known, and SAP2000 would give
    /// the values a wrong unit. <paramref name="missing"/> names that field.
    /// </summary>
    public Table? Add(string name, IEnumerable<(string Name, string Unit, bool Number)> fields, out string missing)
    {
        missing = "";
        var known = Tables.SelectMany(t => t.Fields.Skip(1)).ToLookup(f => f.Name, StringComparer.OrdinalIgnoreCase);
        var t = new Table { Name = name, Title = name };
        t.Fields.Add(new Field());
        foreach (var (field, unit, number) in fields)
        {
            var like = known[field].Where(f => (f.Type != 10) == number).GroupBy(f => f.Quantity).MaxBy(g => g.Count())?.First().Copy();
            if (like is null)
            {
                if (unit.Length > 0) { missing = field; return null; }
                like = number ? new Field { Type = 7, Letters = 10, Decimals = 6, Quantity = 147 } : new Field { Type = 10, Letters = 12, Quantity = 139 };
                like.WidthUnit = 1; like.Align = 2; like.Width = 1152; like.Zero = 1e-20; like.NumberKind = 2; like.MinusOne = -1;
            }
            like.Name = like.Heading = field; like.Shown = true; like.Key = t.Fields.Count == 1; like.PartEnds = false; like.FilterOperator = 0; like.FilterValue = "";
            like.Place = like.Line = t.Fields.Count;
            t.Fields.Add(like);
        }
        Tables.Add(t);
        return t;
    }

    private static void Yes(BinaryWriter w, bool on) => w.Write((short)(on ? -1 : 0));
    private static void Put(BinaryWriter w, string s)
    {
        // The file keeps one byte a letter: an Arabic heading would come out as question marks.
        if (s.Any(c => c > 255)) throw new InvalidDataException($"\"{s}\" has letters SAP2000's table formats file cannot hold");
        var b = Encoding.Latin1.GetBytes(s);
        if (b.Length > 60000) throw new InvalidDataException("a text in the table formats is too long");
        w.Write((ushort)b.Length); w.Write(b);
    }
    private static byte[] Take(BinaryReader r, int n) { var b = r.ReadBytes(n); return b.Length == n ? b : throw new EndOfStreamException(); }
    private static string Str(BinaryReader r) { var n = r.ReadUInt16(); return Encoding.Latin1.GetString(Take(r, n)); }
}
