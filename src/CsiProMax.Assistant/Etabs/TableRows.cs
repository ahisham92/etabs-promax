using System.Collections;
using System.Text;

namespace CsiProMax.Assistant.Etabs;

/// <summary>
/// The rows of a large table the program gave, held as one piece of text and not as a text for every value: while a small model's results were read, its
/// four shell tables of 268,200 rows held most of 3.2 GB (the PC, 2027-01-02). Whoever asks for a row gets it, made then; a row changed is not changed here.
/// </summary>
internal sealed class TableRows(int width) : IReadOnlyList<string[]>
{
    /// <summary>Fewer values than this stay as they always were.</summary>
    internal const int Least = 300_000;
    private const int Block = 1 << 20;
    private readonly List<byte[]> _blocks = [];
    private readonly List<(int Block, int At)> _rows = [];
    private byte[] _now = [];
    private int _used;

    public int Count => _rows.Count;

    public void Add(string[] row) => Add(row, 0);

    /// <summary>The row that begins at a place of a longer list of values.</summary>
    public void Add(string[] values, int from)
    {
        var most = 0;
        for (var c = 0; c < width; c++) most += 2 + 3 * (values[from + c]?.Length ?? 0);
        if (_now.Length - _used < most) { Close(); _now = new byte[Math.Max(Block, most)]; _blocks.Add(_now); _used = 0; }
        _rows.Add((_blocks.Count - 1, _used));
        for (var c = 0; c < width; c++)
        {
            var n = Encoding.UTF8.GetBytes(values[from + c] ?? "", _now.AsSpan(_used + 2));
            // A value over 65,000 letters is in no result table; it is cut nowhere else, so it is refused here.
            if (n > ushort.MaxValue) throw new InvalidOperationException("A value is too long for a large table.");
            _now[_used] = (byte)n; _now[_used + 1] = (byte)(n >> 8); _used += 2 + n;
        }
    }

    /// <summary>All rows are in: the last piece is kept as long as it has to be.</summary>
    public TableRows Done() { Close(); _rows.TrimExcess(); return this; }

    private void Close()
    {
        if (_blocks.Count == 0 || _now.Length == _used) return;
        Array.Resize(ref _now, _used); _blocks[^1] = _now;
    }

    public string[] this[int index] => Read(index, null);

    // A value that is the one above it stands on the same text, so going through a table makes few of them.
    private string[] Read(int index, string[]? above)
    {
        var (block, at) = _rows[index];
        var from = _blocks[block]; var row = new string[width];
        for (var c = 0; c < width; c++)
        {
            var n = from[at] | from[at + 1] << 8; var text = from.AsSpan(at + 2, n); at += 2 + n;
            row[c] = n == 0 ? "" : above is not null && Same(above[c], text) ? above[c] : Encoding.UTF8.GetString(text);
        }
        return row;
    }

    private static bool Same(string text, ReadOnlySpan<byte> bytes)
    {
        if (text.Length != bytes.Length) return false;
        for (var i = 0; i < bytes.Length; i++) if (text[i] != bytes[i] || bytes[i] > 127) return false;
        return true;
    }

    public IEnumerator<string[]> GetEnumerator()
    {
        string[]? above = null;
        for (var i = 0; i < _rows.Count; i++) { var row = Read(i, above); yield return row; above = (string[])row.Clone(); }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
