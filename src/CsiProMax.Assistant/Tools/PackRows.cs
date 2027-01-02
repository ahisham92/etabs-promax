using System.Buffers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// The rows of a pack's tables, held as the text they are written in and not as an object for every value: a small model's 54 tables (29 MB in the
/// .cpmx) held 1.9 GB of this program's memory after its Run, and the large building's 23 GB (the PC's full test, 2027-01-02; Ahmed the same day: "we need
/// to reduce very low memory so modelling becomes much smoother"). Such rows are JSON like any others: whoever asks for a row gets it, made then.
/// A row made stays made, so what goes through a whole table reads it by <see cref="Texts(JsonArray?)"/>, which makes none.
/// </summary>
internal static class PackRows
{
    /// <summary>Fewer rows than this are made as they always were: their text would cost more than it saves.</summary>
    internal const int Least = 64;

    public static JsonArray Of(IReadOnlyList<IReadOnlyList<string>> rows) => Of(rows, rows.Count);

    /// <summary>The first <paramref name="most"/> of the rows.</summary>
    public static JsonArray Of(IReadOnlyList<IReadOnlyList<string>> rows, int most)
    {
        var n = Math.Min(rows.Count, most);
        if (n < Least) return new JsonArray(rows.Take(n).Select(r => (JsonNode)new JsonArray(r.Select(v => (JsonNode)v).ToArray())).ToArray());
        return JsonArray.Create(Held(rows, n))!;
    }

    /// <summary>The rows as one piece that several tables can stand on (<see cref="JsonArray.Create"/>) without another copy.</summary>
    public static JsonElement Held(IReadOnlyList<IReadOnlyList<string>> rows, int most)
    {
        var to = new Pieces();
        using (var w = new Utf8JsonWriter(to, new JsonWriterOptions { SkipValidation = true }))
        {
            w.WriteStartArray();
            for (var i = 0; i < Math.Min(rows.Count, most); i++)
            {
                w.WriteStartArray();
                var r = rows[i];
                for (var k = 0; k < r.Count; k++) if (r[k] is { } v) w.WriteStringValue(v); else w.WriteNullValue();
                w.WriteEndArray();
            }
            w.WriteEndArray();
        }
        // Read from the writer's own pieces; the copy kept is exactly as long as it has to be.
        using var doc = JsonDocument.Parse(to.Read());
        return doc.RootElement.Clone();
    }

    /// <summary>Every row's values as text, a value that is not there as "". The rows stay as they are held; one text stands for the values that repeat down a column.</summary>
    public static List<string[]> Texts(JsonArray? rows)
    {
        var all = new List<string[]>(rows?.Count ?? 0);
        foreach (var r in Each(rows)) all.Add(r);
        return all;
    }

    /// <summary>The same, a row at a time.</summary>
    public static IEnumerable<string[]> Each(JsonArray? rows) => Both(rows).Select(r => r.Row);

    /// <summary>Every row as it is written and as its values.</summary>
    public static void Walk(JsonArray rows, Action<ReadOnlyMemory<byte>, string[]> each) { foreach (var (raw, row) in Both(rows)) each(raw, row); }

    private static IEnumerable<(ReadOnlyMemory<byte> Raw, string[] Row)> Both(JsonArray? rows)
    {
        if (rows is null) yield break;
        var buffer = new ArrayBufferWriter<byte>(1024);
        using var w = new Utf8JsonWriter(buffer, new JsonWriterOptions { SkipValidation = true });
        string[] last = [];
        var now = new List<string>();
        foreach (var row in rows)
        {
            if (row is not JsonArray r) { yield return ("[]"u8.ToArray(), []); continue; }
            buffer.Clear(); w.Reset(buffer);
            r.WriteTo(w); w.Flush();
            Row(buffer.WrittenSpan, last, now);
            last = [.. now];
            yield return (buffer.WrittenMemory, last);
        }
    }

    private static void Row(ReadOnlySpan<byte> json, string[] last, List<string> to)
    {
        to.Clear();
        var read = new Utf8JsonReader(json);
        read.Read();
        while (read.Read() && read.TokenType != JsonTokenType.EndArray)
        {
            var i = to.Count;
            switch (read.TokenType)
            {
                case JsonTokenType.String: to.Add(i < last.Length && read.ValueTextEquals(last[i]) ? last[i] : read.GetString()!); break;
                case JsonTokenType.Null: to.Add(""); break;
                case JsonTokenType.StartArray or JsonTokenType.StartObject: var from = (int)read.TokenStartIndex; read.Skip(); to.Add(Encoding.UTF8.GetString(json[from..(int)read.BytesConsumed])); break;
                default: to.Add(Encoding.UTF8.GetString(read.ValueSpan)); break; // a number, true or false
            }
        }
    }

    /// <summary>
    /// A node as the bytes that go to the page. Never one text of it first: a small model's results were 211 MB, as text twice that, beside the bytes
    /// and the answer made of them (2027-01-02).
    /// </summary>
    public static byte[] Utf8(JsonNode node)
    {
        var to = new Pieces();
        using (var w = new Utf8JsonWriter(to, new JsonWriterOptions { SkipValidation = true })) node.WriteTo(w);
        return to.Whole();
    }

    /// <summary>What is written, in pieces of up to 1 MB, so nothing is copied as it grows.</summary>
    private sealed class Pieces : IBufferWriter<byte>
    {
        private const int Largest = 1 << 20;
        private readonly List<(byte[] At, int Used)> _full = [];
        private byte[] _at = [];
        private int _used;

        public void Advance(int count) => _used += count;
        public Memory<byte> GetMemory(int sizeHint = 0) { Room(sizeHint); return _at.AsMemory(_used); }
        public Span<byte> GetSpan(int sizeHint = 0) { Room(sizeHint); return _at.AsSpan(_used); }

        private void Room(int least)
        {
            least = Math.Max(least, 256);
            if (_at.Length - _used >= least) return;
            if (_used > 0) _full.Add((_at, _used));
            _at = new byte[Math.Max(least, Math.Min(Largest, Math.Max(4096, _at.Length * 2)))]; _used = 0;
        }

        public byte[] Whole()
        {
            var all = new byte[_full.Sum(f => (long)f.Used) + _used]; var n = 0;
            foreach (var (at, used) in _full) { Buffer.BlockCopy(at, 0, all, n, used); n += used; }
            Buffer.BlockCopy(_at, 0, all, n, _used);
            return all;
        }

        public ReadOnlySequence<byte> Read()
        {
            Part? first = null, last = null;
            foreach (var (at, used) in _full.Append((_at, _used))) { last = new Part(at.AsMemory(0, used), last); first ??= last; }
            return new(first!, 0, last!, last!.Memory.Length);
        }

        private sealed class Part : ReadOnlySequenceSegment<byte>
        {
            public Part(ReadOnlyMemory<byte> memory, Part? before)
            {
                Memory = memory;
                if (before is null) return;
                RunningIndex = before.RunningIndex + before.Memory.Length; before.Next = this;
            }
        }
    }
}
