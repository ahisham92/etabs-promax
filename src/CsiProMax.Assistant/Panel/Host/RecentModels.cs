using System.Globalization;
using System.IO;
using System.Text.Json;
using CsiProMax.Model;

namespace CsiProMax.Host;

/// <summary>
/// The models opened or saved lately, for the Start Page: each with what its card shows (a picture of its 3-D view, its
/// stories and grid, whether it had results), what Check Model found in it, and the window it was left at (Continue).
/// Kept per person (CsiProMax\Start\recent.json, pictures beside it), apart from the models.
/// From Cobalt, by Joey (cubicrootofi), with the author's approval (Ahmed 2026-12-31); here for the models of all three programs.
/// </summary>
internal static class RecentModels
{
    internal sealed class Entry
    {
        public string Path { get; set; } = "";
        public string Program { get; set; } = "";
        public DateTime Used { get; set; }
        public bool Pinned { get; set; }
        public int Stories { get; set; }
        public int GridX { get; set; }
        public int GridY { get; set; }
        public int Frames { get; set; }
        public int Shells { get; set; }
        public bool Analysed { get; set; }
        /// <summary>The picture's file name in the list's folder, or null.</summary>
        public string? Thumb { get; set; }
        /// <summary>What Check Model found, as its report lines (none: clean, or not checked).</summary>
        public List<string> Warnings { get; set; } = [];
        /// <summary>The active window when the model was last left.</summary>
        public string? ViewTitle { get; set; }
    }

    /// <summary>How many models the list keeps (pinned ones always stay).</summary>
    internal const int Max = 24;
    /// <summary>The largest picture taken: a card's is about 30 KB.</summary>
    internal const int MaxThumb = 400_000;

    /// <summary>Tests point it at a folder of their own.</summary>
    internal static string? FolderOverride { get; set; }
    private static readonly object Gate = new();
    private static List<Entry>? _list;
    private static string? _of;
    private static DateTime _written;

    internal static string Dir => FolderOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CsiProMax", "Start");
    private static string FilePath => Path.Combine(Dir, "recent.json");

    /// <summary>Pinned models first, then the last used.</summary>
    internal static List<Entry> All { get { lock (Gate) return [.. Load().OrderByDescending(e => e.Pinned)]; } }

    private static List<Entry> Load()
    {
        // Read again when another Engine window wrote it since: several are open at once (2027-01-02), and each keeps its models in the one list.
        DateTime written;
        try { written = File.GetLastWriteTimeUtc(FilePath); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { written = default; }
        if (_list is not null && _of == Dir && written == _written) return _list;
        _of = Dir; _written = written;
        try { _list = File.Exists(FilePath) ? JsonSerializer.Deserialize<List<Entry>>(File.ReadAllText(FilePath)) ?? [] : []; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { _list = []; } // a damaged list starts again empty
        _list.RemoveAll(e => e is null || string.IsNullOrWhiteSpace(e.Path));
        foreach (var e in _list) e.Warnings ??= [];
        return _list;
    }

    private static void Store()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            var temp = FilePath + $".{Environment.ProcessId}.tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(_list, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temp, FilePath, overwrite: true);
            _written = File.GetLastWriteTimeUtc(FilePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* the list is a convenience; never stop an open or a save */ }
    }

    internal static Entry? Find(string? path) { lock (Gate) return path is null ? null : Load().FirstOrDefault(e => string.Equals(e.Path, path, StringComparison.OrdinalIgnoreCase)); }

    /// <summary>Puts the model at <paramref name="path"/> first, with what its card shows now.</summary>
    internal static void Touch(string path, StructuralModel m, int frames, int shells, bool analysed, string? view)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        lock (Gate)
        {
            var e = Find(path) ?? new Entry { Path = path };
            _list!.Remove(e);
            _list.Insert(0, e);
            e.Used = DateTime.Now;
            e.Program = m.Target ?? "";
            e.Stories = string.Equals(m.Target, ProgramOptions.Sap2000, StringComparison.OrdinalIgnoreCase) ? 0 : Math.Max(0, m.Stories.Count - 1);
            // The first grid system's lines: the card says "4 × 3 grid", not the sum of several systems. The base level is no story.
            var grids = m.Grids.Where(g => string.IsNullOrEmpty(g.System) || g.System == m.GridSystem).ToList();
            e.GridX = grids.Count(g => string.Equals(g.Direction, "X", StringComparison.OrdinalIgnoreCase)); e.GridY = grids.Count(g => string.Equals(g.Direction, "Y", StringComparison.OrdinalIgnoreCase));
            e.Frames = Math.Max(0, frames); e.Shells = Math.Max(0, shells);
            e.Analysed = analysed;
            if (!string.IsNullOrWhiteSpace(view)) e.ViewTitle = view;
            Trim();
            Store();
        }
    }

    internal static void SetWarnings(string path, IEnumerable<string> warnings)
    {
        lock (Gate) { if (Find(path) is not { } e) return; e.Warnings = [.. warnings.Take(50)]; Store(); }
    }

    /// <summary>The card's picture, a JPEG or PNG the page took of its 3-D view.</summary>
    internal static void SetThumb(string path, byte[] picture)
    {
        var png = picture is [0x89, (byte)'P', (byte)'N', (byte)'G', ..];
        if (picture.Length > MaxThumb || !png && picture is not [0xFF, 0xD8, ..]) return;
        lock (Gate)
        {
            if (Find(path) is not { } e) return;
            try
            {
                Directory.CreateDirectory(Dir);
                // Named by a hash of the path that stays the same from run to run (string.GetHashCode does not).
                var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(path.ToLowerInvariant()));
                var name = Convert.ToHexString(hash)[..16].ToLowerInvariant() + (png ? ".png" : ".jpg");
                if (e.Thumb != name) DropThumb(e);
                File.WriteAllBytes(Path.Combine(Dir, name), picture);
                e.Thumb = name;
                Store();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* no picture: the card shows the model's name only */ }
        }
    }

    /// <summary>The picture as an address a page can show, or null.</summary>
    internal static string? ThumbAddress(Entry e)
    {
        if (e.Thumb is null || Path.GetFileName(e.Thumb) != e.Thumb) return null;
        try { return $"data:image/{(e.Thumb.EndsWith(".png", StringComparison.Ordinal) ? "png" : "jpeg")};base64," + Convert.ToBase64String(File.ReadAllBytes(Path.Combine(Dir, e.Thumb))); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    internal static void Pin(string path, bool on) { lock (Gate) if (Find(path) is { } e) { e.Pinned = on; Store(); } }

    internal static void Remove(string path)
    {
        lock (Gate) { if (Find(path) is not { } e) return; _list!.Remove(e); DropThumb(e); Store(); }
    }

    private static void Trim()
    {
        while (_list!.Count > Max && _list.LastOrDefault(e => !e.Pinned) is { } old) { _list.Remove(old); DropThumb(old); }
    }

    private static void DropThumb(Entry e)
    {
        if (e.Thumb is null || Path.GetFileName(e.Thumb) != e.Thumb) return;
        try { File.Delete(Path.Combine(Dir, e.Thumb)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* left behind: harmless */ }
        e.Thumb = null;
    }
}
