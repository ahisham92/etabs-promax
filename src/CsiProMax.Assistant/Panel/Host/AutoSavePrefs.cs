using System.IO;
using System.Text.Json;

namespace CsiProMax.Host;

/// <summary>
/// Engine Commands > View > Automatic Backup: whether a copy of the open model is kept while it has unsaved changes, and how
/// often (Ahmed 2026-12-31). Kept per person, apart from the models (backup.json in the Recovery folder). From Cobalt, by
/// Joey (cubicrootofi) (Ui/AutoSavePrefs.cs). A minute stays the interval until another is set, as it was: the copy takes
/// 0.2 s of the window's time for 55,000 joints, 110,000 frames and 54,000 floors (measured 2026-12-31).
/// </summary>
internal sealed class AutoSavePrefs
{
    internal const int DefaultMinutes = 1, LeastMinutes = 1, MostMinutes = 240;

    public bool Enabled { get; set; } = true;
    public int IntervalMinutes { get; set; } = DefaultMinutes;

    private static string FilePath => Path.Combine(CrashNotes.Folder, "backup.json");

    /// <summary>The kept choice; the defaults when there is none or the file is damaged, since backups at the usual interval are better than none.</summary>
    internal static AutoSavePrefs Load()
    {
        try
        {
            if (File.Exists(FilePath) && JsonSerializer.Deserialize<AutoSavePrefs>(File.ReadAllText(FilePath)) is { } kept)
            {
                kept.IntervalMinutes = Math.Clamp(kept.IntervalMinutes, LeastMinutes, MostMinutes);
                return kept;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { CsiProMax.Assistant.Program.NoteFrom("backup settings", ex); }
        return new();
    }

    internal void Save()
    {
        Directory.CreateDirectory(CrashNotes.Folder);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
    }
}
