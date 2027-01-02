using System.Buffers;
using System.Collections.Concurrent;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// The large tables of the results, on the disk instead of in the window: the page is given their names, fields, first rows and load cases, and asks for
/// the rows when a table or a view needs them (viewer.html, lateRows). A small model's results took 470 MB of the page, nearly all of it four shell tables
/// most engineers never open (2027-01-02; Ahmed the same day: "the holding memory of 23 GB is not acceptable ... reduce very low memory").
/// The rows stand packed in a file of this program's own in the temporary folder, which Windows deletes with the program, also when that ends by itself.
/// </summary>
internal static class LaterRows
{
    /// <summary>A table with fewer values than this goes to the page whole: reading it again would be felt and saves nothing.</summary>
    public static int LeastValues { get; set; } = 300_000;
    /// <summary>How much text stands in one part: an object's rows are in one part of each load case, and little else has to be read for them.</summary>
    public static int PartBytes { get; set; } = 128 << 10;
    private const long MostOpen = 64 << 20;
    private const int Head = 300, MostKinds = 3000;

    private sealed record Kept(FileStream File, List<(long At, int Length)> Parts, int Lists);
    private static readonly ConcurrentDictionary<string, Kept> All = new(StringComparer.Ordinal);
    private static int _last;
    internal static int Held => All.Count;

    /// <summary>A Run's answer as the window is given it: each pack and each table in it with its large tables on the disk.</summary>
    public static JsonObject Given(JsonObject answer)
    {
        foreach (var name in new[] { "pack", "first_pack", "more_tables" })
        {
            if (answer[name] is not JsonObject has) continue;
            answer.Remove(name);
            answer[name] = name == "more_tables" ? Tables(has) : Window(has);
        }
        return answer;
    }

    /// <summary>A pack as the window is given it. The pack itself is left as it is.</summary>
    public static JsonObject Window(JsonObject content)
    {
        if (content["tables"] is not JsonObject tables) return content;
        var shown = new JsonObject();
        foreach (var (k, v) in content) if (k != "tables") shown[k] = v?.DeepClone();
        shown["tables"] = Tables(tables);
        return shown;
    }

    public static JsonObject Tables(JsonObject tables)
    {
        // Several at a time: one after the other the small model's five took 2.8 s, which would be felt.
        var large = tables.Where(t => t.Value is JsonObject o && o["rows"] is JsonArray r && Large(o, r) && r.Count <= Pack.WindowMostRows).Select(t => (t.Key, Table: (JsonObject)t.Value!)).ToList();
        var later = new ConcurrentDictionary<string, JsonObject?>(StringComparer.Ordinal);
        Parallel.ForEach(large, t => later[t.Key] = Later(t.Table, (JsonArray)t.Table["rows"]!));
        var to = new JsonObject();
        foreach (var (name, node) in tables)
        {
            if (node is not JsonObject t || t["rows"] is not JsonArray rows || !Large(t, rows)) { to[name] = node?.DeepClone(); continue; }
            to[name] = rows.Count > Pack.WindowMostRows ? Pack.FirstPart(t, rows) : later[name] ?? node.DeepClone();
        }
        return to;
    }

    private static bool Large(JsonObject table, JsonArray rows) => (long)rows.Count * ((table["fields"] as JsonArray)?.Count ?? 0) >= LeastValues;

    // The columns that say which load case and step a row is of: the page lists a table's load cases without its rows.
    private static readonly HashSet<string> Case = ["outputcase", "loadcasecombo", "loadcase", "case", "combo", "loadcombo", "casetype", "steptype", "stepnum", "stepnumber", "step"];

    // The load case's own column, in the order the page looks for it (caseCol).
    private static readonly string[] CaseFields = ["outputcase", "loadcasecombo", "loadcase", "case", "combo", "loadcombo"];
    private static string Plain(string? field) => new string((field ?? "").Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    /// <summary>The rows of one load case not written yet, each with its place in the table: a view of one load case reads that one's only.</summary>
    private sealed class Part { public ArrayBufferWriter<byte> Rows = new(); public readonly List<int> At = []; public readonly JsonArray Blocks = []; }

    /// <summary>
    /// The columns a row's object is named by, as the page looks for it (rowPlacer): a joint's or an object's name, or its label with its story. The first
    /// rows of each stand in a list beside the parts, so an object's information form reads a few parts and not the table (1.2 s, then 0.1 s).
    /// </summary>
    private sealed class Names
    {
        private static readonly string[] Objects = ["uniquename", "frame", "beam", "column", "brace", "link", "area", "shell", "wall", "slab", "element", "elem", "line", "tendon", "cable", "solid"];
        private static readonly string[] Joints = ["uniquename", "joint", "point", "node", "pointlabel", "label"];
        private readonly int _name, _label, _story;
        private readonly int[] _walls;
        private readonly Dictionary<string, List<int>> _rows = new(StringComparer.Ordinal);
        public Names(string table, List<string> fields)
        {
            int Col(params string[] names) => names.Select(n => fields.IndexOf(n)).FirstOrDefault(i => i >= 0, -1);
            var t = Plain(table);
            var joint = new[] { "joint", "diaphragm", "pointspring", "soilpressure", "assembledjoint", "point" }.Any(t.StartsWith);
            (_name, _label, _story) = (Col(joint ? Joints : Objects), Col("label"), Col("story"));
            _walls = new[] { Col("pier", "pierlabel", "piername"), Col("spandrel", "spandrellabel", "spandrelname", "spandname", "spandlabel") }.Where(i => i >= 0).ToArray();
        }
        public bool Any => _name >= 0 || _label >= 0 || _walls.Length > 0;
        public void Add(string[] row, int at)
        {
            string V(int i) => i >= 0 && i < row.Length ? row[i] : "";
            void Put(string name, int most) { if (name.Length == 0) return; if (!_rows.TryGetValue(name, out var l)) _rows[name] = l = []; if (l.Count < most && (l.Count == 0 || l[^1] != at)) l.Add(at); }
            Put(V(_name), MostOfOne);
            if (_label >= 0 && _label != _name && V(_label).Length > 0) { if (_story >= 0) Put(V(_label) + "@" + V(_story), MostOfOne); if (_name < 0) Put(V(_label), int.MaxValue); }
            foreach (var w in _walls) Put(V(w), int.MaxValue);
        }
        /// <summary>The lists as text, apart by the name's place among <see cref="Lists"/>: the name, its rows, and the parts they stand in.</summary>
        public IEnumerable<byte[]> Written(int[] partOf)
        {
            var to = Enumerable.Range(0, Lists).Select(_ => new StringBuilder()).ToArray();
            foreach (var (name, rows) in _rows) to[ListOf(name)].Append(JsonSerializer.Serialize(name)).Append('\t').AppendJoin(',', rows).Append('\t').AppendJoin(',', rows.Select(r => partOf[r]).Distinct()).Append('\n');
            return to.Select(t => Encoding.UTF8.GetBytes(t.ToString()));
        }
    }
    /// <summary>As many of an object's rows as its form lists of one table (objectRows).</summary>
    private const int MostOfOne = 200;
    private const int Lists = 256;
    private static int ListOf(string name) { var h = 17u; foreach (var c in name) h = h * 31 + c; return (int)(h % Lists); }

    private static JsonObject? Later(JsonObject table, JsonArray rows)
    {
        FileStream? file = null;
        try
        {
            var folder = Path.Combine(Path.GetTempPath(), "CSI ProMax results");
            Directory.CreateDirectory(folder);
            var key = Environment.ProcessId + "-" + Interlocked.Increment(ref _last);
            file = new FileStream(Path.Combine(folder, key + "-" + Guid.NewGuid().ToString("N")[..8] + ".tmp"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.Read, 1 << 16, FileOptions.DeleteOnClose);
            var at = ((JsonArray)table["fields"]!).Select((f, i) => (Name: Plain(f?.ToString()), i)).Where(f => Case.Contains(f.Name)).Select(f => f.i).ToArray();
            var names = ((JsonArray)table["fields"]!).Select(f => Plain(f?.ToString())).ToList();
            var by = CaseFields.Select(c => names.IndexOf(c)).FirstOrDefault(i => i >= 0, -1);
            List<string>? kinds = [];
            List<string> head = [];
            var order = new List<Part>(); long open = 0;
            var parts = new List<(long, int)>();
            var cases = new Dictionary<string, Part>(StringComparer.Ordinal);
            var waiting = new Queue<Task<byte[]>>();
            var sent = 0; var n = 0;
            var partOf = new int[rows.Count]; var named = new Names(table["name"]?.ToString() ?? "", names);
            void Put() { var b = waiting.Dequeue().GetAwaiter().GetResult(); parts.Add((file.Position, b.Length)); file.Write(b); }
            void Close(Part of)
            {
                if (of.Rows.WrittenCount == 0) return;
                var was = of.Rows.WrittenCount;
                of.Rows.Write("\n],\"i\":["u8); of.Rows.Write(Encoding.ASCII.GetBytes(string.Join(",", of.At))); of.Rows.Write("]}"u8);
                foreach (var row in of.At) partOf[row] = sent;
                var part = of.Rows.WrittenMemory.ToArray(); of.Rows = new(); of.At.Clear(); of.Blocks.Add((JsonNode)sent++); open -= was;
                waiting.Enqueue(Task.Run(() => Packed(part)));
                while (waiting.Count > Environment.ProcessorCount) Put();
            }
            PackRows.Walk(rows, (raw, row) =>
            {
                // Apart by load case and step; a table of very many steps by load case alone.
                var name = cases.Count > MostKinds ? "\u0002" + (by >= 0 && by < row.Length ? row[by] : "") : string.Join('\u0001', at.Select(i => i < row.Length ? row[i] : ""));
                if (!cases.TryGetValue(name, out var of)) { cases[name] = of = new(); order.Add(of); if (kinds is not null) { kinds.Add(Encoding.UTF8.GetString(raw.Span)); if (kinds.Count > MostKinds) kinds = null; } }
                var was = of.Rows.WrittenCount;
                of.Rows.Write(of.At.Count == 0 ? "{\"r\":[\n"u8 : ",\n"u8); of.Rows.Write(raw.Span); of.At.Add(n);
                named.Add(row, n);
                if (n++ < Head) head.Add(Encoding.UTF8.GetString(raw.Span));
                open += of.Rows.WrittenCount - was;
                if (open > MostOpen) foreach (var any in order) Close(any);
                if (of.Rows.WrittenCount >= PartBytes) Close(of);
            });
            foreach (var of in order) Close(of);
            while (waiting.Count > 0) Put();
            var all = parts.Count;
            if (named.Any) foreach (var list in named.Written(partOf)) { var b = Packed(list); parts.Add((file.Position, b.Length)); file.Write(b); }
            file.Flush();
            All[key] = new(file, parts, named.Any ? all : -1);
            var to = new JsonObject();
            foreach (var (k, v) in table) if (k != "rows") to[k] = v?.DeepClone();
            static JsonNode List(List<string> of) => JsonNode.Parse("[" + string.Join(",", of) + "]")!;
            to["late"] = new JsonObject { ["key"] = key, ["count"] = rows.Count, ["parts"] = all, ["named"] = named.Any, ["by"] = by, ["of"] = kinds is null ? null : new JsonArray(order.Select(o => (JsonNode)o.Blocks).ToArray()), ["head"] = List(head), ["kinds"] = kinds is null ? null : List(kinds) };
            return to;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { file?.Dispose(); return null; } // no room on the disk: the table goes to the page whole, as it did
    }

    private static byte[] Packed(byte[] part)
    {
        using var to = new MemoryStream(part.Length / 5);
        using (var z = new DeflateStream(to, CompressionLevel.Fastest, leaveOpen: true)) z.Write(part);
        return to.ToArray();
    }

    /// <summary>The page's question: "key=..&amp;part=n,m" for some parts's rows, "free=.." when it has let go of the table.</summary>
    public static byte[]? Answer(string query)
    {
        var asked = query.TrimStart('?').Split('&').Select(p => p.Split('=', 2)).Where(p => p.Length == 2).ToDictionary(p => p[0], p => p[1]);
        if (asked.TryGetValue("free", out var free)) { if (All.TryRemove(free, out var gone)) lock (gone) gone.File.Dispose(); return "{}"u8.ToArray(); }
        if (!asked.TryGetValue("key", out var key) || !All.TryGetValue(key, out var kept)) return null;
        if (asked.TryGetValue("with", out var with)) return With(kept, with.Split(',').Select(Uri.UnescapeDataString).Where(w => w.Length > 0).ToList());
        var which = asked.GetValueOrDefault("part", "").Split(',').Select(p => int.TryParse(p, out var n) && n >= 0 && n < (kept.Lists < 0 ? kept.Parts.Count : kept.Lists) ? n : -1).ToList();
        if (which.Contains(-1)) return null;
        var to = new MemoryStream(which.Sum(n => kept.Parts[n].Length) * 6);
        to.Write("["u8);
        foreach (var n in which) { if (to.Length > 1) to.Write(","u8); if (!Write(kept, n, to)) return null; }
        to.Write("]"u8);
        return to.ToArray();
    }

    /// <summary>The first rows of the objects with these names, in the table's order.</summary>
    private static byte[]? With(Kept kept, List<string> names)
    {
        if (kept.Lists < 0) return null;
        HashSet<int> rows = [], parts = [];
        foreach (var name in names.Distinct())
        {
            var list = new MemoryStream();
            if (!Write(kept, kept.Lists + ListOf(name), list)) return null;
            var line = Encoding.UTF8.GetString(list.GetBuffer(), 0, (int)list.Length).Split('\n').FirstOrDefault(l => l.StartsWith(JsonSerializer.Serialize(name) + "\t", StringComparison.Ordinal))?.Split('\t');
            if (line is null) continue;
            rows.UnionWith(line[1].Split(',').Select(int.Parse)); parts.UnionWith(line[2].Split(',').Select(int.Parse));
        }
        var found = new ConcurrentBag<(int At, string Row)>();
        Parallel.ForEach(parts, n =>
        {
            var to = new MemoryStream();
            if (!Write(kept, n, to)) return;
            using var part = JsonDocument.Parse(to.GetBuffer().AsMemory(0, (int)to.Length));
            var at = part.RootElement.GetProperty("i").EnumerateArray();
            foreach (var row in part.RootElement.GetProperty("r").EnumerateArray()) if (at.MoveNext() && at.Current.GetInt32() is var i && rows.Contains(i)) found.Add((i, row.GetRawText()));
        });
        return Encoding.UTF8.GetBytes("[" + string.Join(",", found.OrderBy(f => f.At).Select(f => f.Row)) + "]");
    }

    private static bool Write(Kept kept, int n, MemoryStream to)
    {
        var packed = new byte[kept.Parts[n].Length];
        lock (kept) { if (!kept.File.CanRead) return false; kept.File.Position = kept.Parts[n].At; kept.File.ReadExactly(packed); }
        using var z = new DeflateStream(new MemoryStream(packed), CompressionMode.Decompress);
        z.CopyTo(to);
        return true;
    }
}
