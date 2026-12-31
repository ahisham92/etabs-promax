using System.Globalization;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Where SAP2000 26.3 keeps the values of a code's response spectrum and of a generated time history in its function
/// record (FUNCSHUNARRAY). Every function has room for every code; its type (field Type) and the number after it (field 3,
/// 1 for a user function) say which one it is. The places are in the seed functions-sap2000.txt, learnt from the saves Q1
/// and Q2 of 2026-12-23, which hold each table's functions with different values and the choices of its lists.
/// A place is counted in bytes over the record's fixed fields from field 3 on, the codes' blocks included.
/// </summary>
public static class SapFunctionRecords
{
    /// <summary>One value: its column, its place, how it is kept (d an eight-byte number, i four bytes, b one, m and a number
    /// those bits of four bytes, z five letters after their number, t the text of that number) and, for a list, the words by their number.</summary>
    public sealed record Place(string Column, int At, char Kind, int Bits, IReadOnlyDictionary<long, string>? Words, IReadOnlySet<long> Guessed);

    /// <summary>One table: its type and code, the bytes its functions have and a user function has not, its values, and the
    /// columns SAP2000 leaves out where another column holds one of the words (no ground type for a vertical Eurocode 8 spectrum).</summary>
    public sealed record Shape(string Table, int Type, int Code, IReadOnlyList<(int At, byte[] Bytes)> Fixed, IReadOnlyList<Place> Places, IReadOnlyList<(string Column, string Other, string[] Words)> LeftOut, IReadOnlyList<(int Text, string Value)> Texts)
    {
        /// <summary>User Periodic is the only one with points of its own in the file; SAP2000 works out the others' curves
        /// from their values, saves no points and exports one row with the values alone (Q2, all 278 functions).</summary>
        public bool HasPoints => Table.EndsWith("User Periodic", StringComparison.OrdinalIgnoreCase);
    }

    public static readonly IReadOnlyList<Shape> All = Load("functions-sap2000.txt");

    public static Shape? Of(string table) => All.FirstOrDefault(s => s.Table.Equals(table, StringComparison.OrdinalIgnoreCase));

    public static Shape? Of(long type, long code) => All.FirstOrDefault(s => s.Type == type && s.Code == code);

    static int I(string s) => int.Parse(s, CultureInfo.InvariantCulture);

    /// <summary>Reads the seed; its own first lines say how a line is made.</summary>
    internal static List<Shape> Load(string seed)
    {
        using var stream = typeof(SapFunctionRecords).Assembly.GetManifestResourceStream(seed) ?? throw new InvalidOperationException(seed + " is missing.");
        using var reader = new StreamReader(stream);
        var shapes = new List<Shape>();
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var parts = line.Split('\t');
            var places = new List<Place>();
            var left = new List<(string, string, string[])>();
            var texts = new List<(int, string)>();
            foreach (var part in parts.Skip(4))
            {
                var w = part.Split(' ', 4);
                if (w[0] == "*" && w[1] == "t") { texts.Add((I(w[2]), w[3])); continue; }
                if (w[0] == "*") { var c = w[3].Split(' ', 2); left.Add((w[2], c[0], c[1].Split('|'))); continue; }
                var words = w.Length > 3 ? w[3].Split('|').Select(x => x.Split('=', 2)).ToDictionary(x => (long)I(x[0]), x => x[1]) : null;
                var guessed = (words ?? []).Where(x => x.Value[0] == '~').Select(x => x.Key).ToHashSet();
                foreach (var g in guessed) words![g] = words[g][1..];
                places.Add(new(w[0], I(w[2]), w[1][0], w[1].Length > 1 ? I(w[1][1..]) : 0, words, guessed));
            }
            shapes.Add(new(parts[0], I(parts[1]), I(parts[2]), [.. parts[3].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split(':')).Select(x => (I(x[0]), Convert.FromHexString(x[1])))], places, left, texts));
        }
        return shapes;
    }

    /// <summary>A function's one row as SAP2000 exports it, from the Engine's: without the points and the columns SAP2000
    /// works out (SDS, SD1), and with SAP2000's own names and words where the Engine's form says it another way.</summary>
    public static Dictionary<string, string> AsSaved(Shape shape, IReadOnlyDictionary<string, string> given)
    {
        var said = new Dictionary<string, string>(given, StringComparer.OrdinalIgnoreCase);
        void Rename(string from, string to) { if (!said.ContainsKey(to) && said.Remove(from, out var v)) said[to] = v; }
        // SAP2000's own column for the ASCE 7-22 short-period design value is Ssd (its saves Q3g and NP5); a model kept from before says Sds.
        if (shape.Table.EndsWith("ASCE 7-22", StringComparison.OrdinalIgnoreCase)) Rename("Sds", "Ssd");
        if (shape.Table.Contains("Mexico CFE", StringComparison.OrdinalIgnoreCase)) Rename("Classification", "Category");
        if (shape.Table.Contains("Italian NTC", StringComparison.OrdinalIgnoreCase)) { Rename("BehaviorFactor", "q"); Rename("Damping", "Xi"); }
        // The Italian 3274 form's one list, "SLU/H/Building", is three columns.
        if (said.TryGetValue("SpecLevel", out var level) && level.Split('/') is { Length: 3 } l)
            (said["SpecLevel"], said["Direction"], said["StructType"]) = (l[0], l[1] == "V" ? "Vertical" : "Horizontal", l[2]);
        var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Name"] = said.GetValueOrDefault("Name", "") };
        if (shape.Type == 1 && said.TryGetValue("FuncDamp", out var damp) && damp.Length > 0) row["FuncDamp"] = damp;
        foreach (var p in shape.Places)
            if (said.TryGetValue(p.Column, out var v) && v.Length > 0) row[p.Column] = p.Words is { } words ? Word(words.Values, v) : v;
        foreach (var (column, other, words) in shape.LeftOut)
            if (words.Contains(row.GetValueOrDefault(other, ""), StringComparer.OrdinalIgnoreCase)) row.Remove(column);
        return row;
    }

    /// <summary>The list's own word for one the Engine's form says at more length ("Design Spectrum", "Building Horiz",
    /// "Ss and S1 User Specified", "SLU"); the word as given when the list has none like it.</summary>
    static string Word(IEnumerable<string> words, string said)
    {
        static string Plain(string s) => s.Replace(" ", "").ToUpperInvariant();
        var list = words.ToList();
        return list.Find(w => w.Equals(said, StringComparison.OrdinalIgnoreCase)) ?? list.Find(w => Plain(w) == Plain(said))
            ?? list.Find(w => (w == "User" && said.EndsWith("User Specified", StringComparison.OrdinalIgnoreCase)) || (w == "Latitude/Longitude" && Plain(said).Contains("LAT", StringComparison.Ordinal)) || (w == "Zip Code" && said.EndsWith("Zip Code", StringComparison.OrdinalIgnoreCase)) || (w == "Island" && said.EndsWith("Island", StringComparison.OrdinalIgnoreCase)) || (w == "MCE_R" && said.StartsWith("MCER", StringComparison.OrdinalIgnoreCase)) || (w == "Design" && said.Equals("Design Spectrum", StringComparison.OrdinalIgnoreCase)) || w.StartsWith(said + " (", StringComparison.OrdinalIgnoreCase))
            ?? (double.TryParse(said, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? list.Find(w => double.TryParse(w, NumberStyles.Float, CultureInfo.InvariantCulture, out var y) && x == y) : null) ?? said;
    }

    /// <summary>The record's fixed fields from field 3 on, each with its bytes, the fields inside the codes' blocks too. ETABS's
    /// function record (EtabsFunctionRecords) has its points among them, which are left out, and goes on after them.</summary>
    static IEnumerable<Value> Fields(Value record)
    {
        var points = record.Items!.ToList().FindIndex(v => v.Name == "NPoints");
        for (var i = 3; i < record.Items!.Count; i++)
            if (points < 0 || i != points && i != points + 1) foreach (var f in Inside(record.Items[i])) yield return f;
        static IEnumerable<Value> Inside(Value v) => v.Items is { } items ? items.SelectMany(Inside) : [v];
    }

    static List<Value> Texts(Value record) => [.. Fields(record).Where(v => v.Kind == Kind.Text)];

    static byte[] Bytes(Value v) => v.Kind switch
    {
        Kind.Raw or Kind.Double => v.Bytes,
        Kind.Int32 => BitConverter.GetBytes((int)v.Number),
        Kind.Int16 => BitConverter.GetBytes((short)v.Number),
        Kind.Int64 => BitConverter.GetBytes(v.Number),
        Kind.Byte => [(byte)v.Number],
        Kind.Text => [], // a zip code or an island, which has a length of its own
        Kind.Record => [], // an empty one
        _ => throw new InvalidDataException($"A function's field is a {v.Kind}, which no save showed."),
    };

    /// <summary>ETABS's places count a text as the one byte an empty one takes, SAP2000's as none.</summary>
    static byte[] Bytes(Value v, bool etabs) => etabs && v.Kind == Kind.Text ? [0] : Bytes(v);

    static bool Etabs(Value record) => record.Items!.Any(v => v.Name == "NPoints");

    public static byte[] Run(Value record) { var etabs = Etabs(record); return [.. Fields(record).SelectMany(v => Bytes(v, etabs))]; }

    public static void SetRun(Value record, byte[] run)
    {
        var (at, etabs) = (0, Etabs(record));
        foreach (var v in Fields(record))
        {
            var part = run[at..(at += Bytes(v, etabs).Length)];
            if (v.Kind is Kind.Raw or Kind.Double) v.Bytes = part;
            else if (v.Kind == Kind.Int32) v.Number = BitConverter.ToInt32(part);
            else if (v.Kind == Kind.Int16) v.Number = BitConverter.ToInt16(part);
            else if (v.Kind == Kind.Int64) v.Number = BitConverter.ToInt64(part);
            else if (v.Kind == Kind.Byte) v.Number = part[0];
        }
    }

    /// <summary>An ETABS function's texts (a zip code, an island) by the byte an empty one takes in <see cref="Run"/>.</summary>
    internal static Dictionary<int, Value> TextsAt(Value record)
    {
        var (at, found) = (0, new Dictionary<int, Value>());
        foreach (var v in Fields(record)) { if (v.Kind == Kind.Text) found[at] = v; at += Bytes(v, true).Length; }
        return found;
    }

    static string N(double x) => x.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>A function's values by SAP2000's column names; a list's number no save showed is left out, as SAP2000 does.</summary>
    public static List<(string Column, string Value)> Read(Value record, Shape shape)
    {
        var run = Run(record);
        var row = new List<(string Column, string Value)>();
        foreach (var p in shape.Places)
        {
            if (p.Kind == 'd') row.Add((p.Column, N(BitConverter.ToDouble(run, p.At))));
            else if (p.Kind == 't') row.Add((p.Column, Texts(record)[p.At].Text));
            else if (p.Kind == 'z') row.Add((p.Column, System.Text.Encoding.ASCII.GetString(run, p.At + 1, 5)));
            else if (p.Words is null) row.Add((p.Column, Number(run, p).ToString(CultureInfo.InvariantCulture)));
            else if (p.Words.TryGetValue(Number(run, p), out var word)) row.Add((p.Column, word));
        }
        foreach (var (column, other, words) in shape.LeftOut)
            if (row.Exists(x => x.Column == other && words.Contains(x.Value))) row.RemoveAll(x => x.Column == column);
        return row;
    }

    static long Number(byte[] run, Place p) => p.Kind switch { 'b' => run[p.At], 'm' => BitConverter.ToInt32(run, p.At) & p.Bits, _ => BitConverter.ToInt32(run, p.At) };

    /// <summary>Makes the record a function of the code with a row's values (<see cref="AsSaved"/>). A value that is not a
    /// number, or a word no save showed, is refused by name. Answers what was written with a number no save showed.</summary>
    public static List<string> Write(Value record, Shape shape, IReadOnlyDictionary<string, string> row)
    {
        var run = Run(record);
        var guessed = new List<string>();
        if (row.Keys.FirstOrDefault(k => k is not ("Name" or "FuncDamp" or "Time" or "Value") && !shape.Places.Any(p => p.Column.Equals(k, StringComparison.OrdinalIgnoreCase))) is { } unknown)
            throw new InvalidDataException($"The function's {unknown} {row[unknown]} is not known in SAP2000's file."); // SAP2000 itself
        foreach (var (at, bytes) in shape.Fixed) bytes.CopyTo(run, at);
        foreach (var (n, text) in shape.Texts) SdbEdits.SetText(Texts(record)[n], text);
        foreach (var p in shape.Places)
        {
            if (!row.TryGetValue(p.Column, out var text) || text.Length == 0) continue;
            if (p.Kind is 'z' or 't')
            {
                if (p.Column == "Island") { SdbEdits.SetText(Texts(record)[p.At], text); continue; } // its name, as the Italian code's form lists it
                if (text.Length != 5 || !text.All(char.IsAsciiDigit)) throw new InvalidDataException($"The function's {p.Column} is \"{text}\", which is not a zip code of five digits.");
                if (p.Kind == 't') SdbEdits.SetText(Texts(record)[p.At], text);
                else System.Text.Encoding.ASCII.GetBytes(text).CopyTo(run, p.At + 1);
                continue;
            }
            var isNumber = double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var x);
            if (p.Kind == 'd')
            {
                if (!isNumber) throw new InvalidDataException($"The function's {p.Column} is \"{text}\", which is not a number.");
                BitConverter.GetBytes(x).CopyTo(run, p.At);
                continue;
            }
            long n;
            if (p.Words is { } words)
            {
                var known = words.Where(w => w.Value.Equals(text, StringComparison.OrdinalIgnoreCase)).ToList();
                if (known.Count == 0) throw new InvalidDataException($"The function's {p.Column} is \"{text}\"; the ones known in SAP2000's file are {string.Join(", ", words.Values)}."); // SAP2000 itself
                n = known[0].Key;
                if (p.Guessed.Contains(n)) guessed.Add($"{p.Column} {text} of {shape.Table}");
            }
            else n = isNumber && x == Math.Floor(x) ? (long)x : throw new InvalidDataException($"The function's {p.Column} is \"{text}\", which is not a whole number.");
            if (p.Kind == 'b') run[p.At] = (byte)n;
            else BitConverter.GetBytes(p.Kind == 'm' ? BitConverter.ToInt32(run, p.At) & ~p.Bits | (int)n : (int)n).CopyTo(run, p.At);
        }
        SetRun(record, run);
        return guessed;
    }
}
