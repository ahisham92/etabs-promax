using System.IO;
using System.Windows.Threading;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Model;
using CsiProMax.UI;

namespace CsiProMax.Host;

/// <summary>
/// The Modeler's autosave: every minute (or as set, <see cref="AutoSavePrefs"/>) while the model has changes that are not saved, a copy of it goes to a recovery
/// file (Recovery\modeler.cpm, the model's own file named beside it in modeler.txt). Saving the model removes the copy.
/// A copy still there when the Modeler starts (it crashed, or was closed with changes not saved) is offered back. The
/// model's own file is never written by the autosave. There is one Modeler at a time, so one recovery file.
/// The model is taken on the window's thread and the file is written by another, so a slow disk does not hold the window up
/// (Ahmed 2026-12-31). The autosave needs the window's thread, so a window that froze or is closing on an error cannot do it: then
/// <see cref="Rescue"/> keeps a second copy from another thread (AnswerWatch, Ahmed 2026-12-31). A copy that is refused at
/// the start is not deleted: the last five stay in Recovery\Earlier copies.
/// </summary>
internal static class AutoSave
{
    private static string Folder => CrashNotes.Folder;
    private static string CopyFile => Path.Combine(Folder, "modeler" + ModelFile.Extension);
    private static string SourceFile => Path.Combine(Folder, "modeler.txt");

    private static string RescueFile => Path.Combine(Folder, "modeler-rescue" + ModelFile.Extension);
    private static string RescueSource => Path.Combine(Folder, "modeler-rescue.txt");
    internal static string EarlierFolder => Path.Combine(Folder, "Earlier copies");
    internal const int MostEarlier = 5;

    private static DispatcherTimer? _timer;
    private static AnswerWatch? _watch;
    private static readonly object RescueGate = new();
    private static int _copied = -1; // the model's revision in the copy
    private static int _turn; // goes up when nothing is unsaved any more: a copy taken before that is not wanted
    private static volatile bool _writing;
    private static bool _offering;
    private static OfflineEtabs? _model;

    /// <summary>Starts the autosave on the window's thread (where the tools change the model).</summary>
    internal static void Start(OfflineEtabs model)
    {
        _model = model;
        _timer = new DispatcherTimer(DispatcherPriority.Background);
        _timer.Tick += (_, _) => _ = SaveSoon(model);
        Apply(AutoSavePrefs.Load());
        var ui = Dispatcher.CurrentDispatcher;
        _watch = new AnswerWatch(done => ui.BeginInvoke(DispatcherPriority.Normal, done),
            frozen: () => { CrashNotes.Frozen(""); CrashNotes.Frozen(Rescue(model) ?? ""); },
            back: time =>
            {
                CrashNotes.Answered();
                CsiProMax.Assistant.Program.NoteFrom("freeze watch", new TimeoutException($"The Engine's window did not answer for {time.TotalSeconds:0} s{(CrashNotes.Doing.Length > 0 ? ", " + CrashNotes.Doing : "")}."));
            },
            beat: CrashNotes.Beat);
    }

    /// <summary>Uses these settings from now on. Turned off, the last copy stays until the model is saved; a freeze or an error still makes one.</summary>
    internal static void Apply(AutoSavePrefs prefs)
    {
        if (_timer is not { } timer) return;
        timer.Stop();
        timer.Interval = TimeSpan.FromMinutes(prefs.IntervalMinutes);
        if (prefs.Enabled) timer.Start();
    }

    /// <summary>The Automatic Backup form: {} says how it stands, {"on","minutes"} sets it, {"now":true} makes a copy, {"folder":true} opens the folder. On the window's thread.</summary>
    internal static async Task<System.Text.Json.Nodes.JsonObject> Post(System.Text.Json.Nodes.JsonObject ask, Action<string>? open = null)
    {
        var prefs = AutoSavePrefs.Load();
        string? error = null;
        if (ask["minutes"] is System.Text.Json.Nodes.JsonValue v && v.TryGetValue<int>(out var minutes))
        {
            if (minutes is < AutoSavePrefs.LeastMinutes or > AutoSavePrefs.MostMinutes) error = $"The interval must be from {AutoSavePrefs.LeastMinutes} to {AutoSavePrefs.MostMinutes} minutes.";
            else
            {
                prefs = new() { Enabled = ask["on"] is System.Text.Json.Nodes.JsonValue on && on.TryGetValue<bool>(out var yes) && yes, IntervalMinutes = minutes };
                try { prefs.Save(); if (_model is not null) Apply(prefs); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { error = "The setting could not be kept: " + ex.Message; }
            }
        }
        if (ask["now"] is not null && _model is { } model) await SaveSoon(model);
        if (ask["folder"] is not null)
        {
            try { Directory.CreateDirectory(Folder); (open ?? (f => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{f}\"") { UseShellExecute = true })?.Dispose()))(Folder); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException) { error = "The folder could not be opened: " + ex.Message; }
        }
        var last = new[] { CopyFile, RescueFile }.Where(File.Exists).Select(File.GetLastWriteTime).DefaultIfEmpty().Max();
        return new()
        {
            ["ok"] = error is null, ["error"] = error, ["on"] = prefs.Enabled, ["minutes"] = prefs.IntervalMinutes, ["least"] = AutoSavePrefs.LeastMinutes, ["most"] = AutoSavePrefs.MostMinutes,
            ["folder"] = Folder, ["unsaved"] = _model?.Unsaved ?? false, ["last"] = last == default ? null : last.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture),
        };
    }

    /// <summary>
    /// A copy of the model's unsaved changes from outside the window's thread: the window does not answer, or an error is
    /// closing it. The model may be changing under it, so the copy is read back before it is kept, and tried three times.
    /// Null when nothing is unsaved or no whole copy could be made (the last autosaved copy is still there).
    /// </summary>
    internal static string? Rescue(OfflineEtabs? model)
    {
        if (model is not { Unsaved: true }) return null;
        lock (RescueGate)
        {
            if (model.Revision == _copied && File.Exists(CopyFile)) return CopyFile; // the autosave has it
            for (var i = 0; i < 3; i++)
            {
                try
                {
                    Directory.CreateDirectory(Folder);
                    var temp = RescueFile + ".tmp";
                    var half = App.Dispatcher.IsRunning || CrashNotes.Doing.Length > 0; // stopped inside a change: it may be half made
                    ModelFile.Save(model.ForSave, temp);
                    ModelFile.Load(temp);
                    File.Move(temp, RescueFile, overwrite: true);
                    File.WriteAllText(RescueSource, model.Path + "\n" + (half ? "half" : ""));
                    return RescueFile;
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    CsiProMax.Assistant.Program.NoteFrom("rescue copy", ex);
                    Thread.Sleep(300);
                }
            }
            return null;
        }
    }

    /// <summary>The window is closing: changes not saved stay in the recovery file for the next start; none, and it goes.</summary>
    internal static void Stop(OfflineEtabs model)
    {
        _timer?.Stop();
        _watch?.Dispose();
        Save(model);
    }

    /// <summary>Copies the model to the recovery file when it changed since the last copy; removes the copy once it is saved.</summary>
    internal static void Save(OfflineEtabs model)
    {
        if (!model.Unsaved) { Clear(); return; }
        if (model.Revision == _copied || App.Dispatcher.IsRunning) return; // a tool half way through: the next tick
        Write(ModelFile.ToJson(model.ForSave), model.Path, model.Revision, _turn);
    }

    /// <summary>The same with the file written by another thread; the window waits only while the model is taken.</summary>
    internal static async Task SaveSoon(OfflineEtabs model)
    {
        if (_offering) return; // the question is still open: the empty model behind it must not clear the copy it is about
        if (!model.Unsaved) { Clear(); return; }
        if (_writing || model.Revision == _copied || App.Dispatcher.IsRunning) return;
        var (json, path, revision, turn) = (ModelFile.ToJson(model.ForSave), model.Path, model.Revision, _turn);
        _writing = true;
        try { await Task.Run(() => Write(json, path, revision, turn)); } finally { _writing = false; }
    }

    private static void Write(string json, string path, int revision, int turn)
    {
        lock (RescueGate)
            try
            {
                if (turn != _turn) return; // the model was saved meanwhile
                Directory.CreateDirectory(Folder);
                var temp = CopyFile + ".tmp";
                File.WriteAllText(temp, json);
                File.Move(temp, CopyFile, overwrite: true); // never a half-written copy
                File.WriteAllText(SourceFile, path);
                _copied = revision;
                DropRescue(); // this copy is newer and whole
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { CsiProMax.Assistant.Program.NoteFrom("autosave", ex); }
    }

    private static void Clear()
    {
        lock (RescueGate) ClearNow();
    }

    private static void ClearNow()
    {
        _turn++;
        _copied = -1;
        try { File.Delete(CopyFile); File.Delete(SourceFile); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        DropRescue();
    }

    private static void DropRescue()
    {
        try { File.Delete(RescueFile); File.Delete(RescueSource); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>A copy not wanted now is kept in Recovery\Earlier copies (the last five), never thrown away by one click.</summary>
    internal static string? PutAway(string file)
    {
        try
        {
            if (!File.Exists(file)) return null;
            Directory.CreateDirectory(EarlierFolder);
            var to = Path.Combine(EarlierFolder, $"{Path.GetFileNameWithoutExtension(file)} {File.GetLastWriteTime(file):yyyy-MM-dd HHmmss}{Path.GetExtension(file)}");
            File.Move(file, to, overwrite: true);
            foreach (var old in Directory.GetFiles(EarlierFolder).OrderByDescending(File.GetLastWriteTimeUtc).Skip(MostEarlier)) File.Delete(old);
            return to;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { CsiProMax.Assistant.Program.NoteFrom("earlier copies", ex); return null; }
    }

    /// <summary>
    /// The copies left by the last window, the one to offer first: the rescue copy when it is newer, unless it was made
    /// inside a change (it may hold half of it) and an autosaved copy from before the change is there.
    /// </summary>
    internal static List<(string File, string Source)> Copies()
    {
        var list = new List<(string File, string Source)>();
        string Source(string file) => File.Exists(file) ? File.ReadAllText(file) : "";
        try
        {
            if (File.Exists(CopyFile)) list.Add((CopyFile, Source(SourceFile).Trim()));
            if (File.Exists(RescueFile))
            {
                var note = Source(RescueSource).Split('\n');
                var half = note.Length > 1 && note[1].Trim() == "half";
                var first = list.Count == 0 || !half && File.GetLastWriteTimeUtc(RescueFile) > File.GetLastWriteTimeUtc(CopyFile);
                list.Insert(first ? 0 : list.Count, (RescueFile, note[0].Trim()));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { CsiProMax.Assistant.Program.NoteFrom("autosave recovery", ex); }
        return list;
    }

    /// <summary>A window that takes the place of one the engineer just let go for an update: the changes not saved come back by themselves,
    /// still not saved, with no question (2027-01-01). False when there are none, or the copy cannot be opened (then <see cref="Offer"/> deals with it).</summary>
    internal static bool TakeBack(OfflineEtabs model)
    {
        if (Copies() is not [var (file, source), ..]) return false;
        try { model.Recover(ModelFile.Load(file), source); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        {
            CsiProMax.Assistant.Program.NoteFrom("changes after an update", ex);
            return false;
        }
    }

    /// <summary>At start: how the last window ended when it crashed (CrashNotes), and the copy of its unsaved changes, offered
    /// back (Yes opens it, No puts it with the earlier copies).</summary>
    internal static void Offer(OfflineEtabs model, CrashNotes.Ended? crash = null)
    {
        _offering = true;
        try { OfferNow(model, crash); } finally { _offering = false; }
    }

    private static void OfferNow(OfflineEtabs model, CrashNotes.Ended? crash)
    {
        var why = crash is null ? "" : crash.Says + "\n\n";
        var more = crash is { File.Length: > 0 } ? "\n\nThe crash report is in " + crash.File : "";
        foreach (var (file, source) in Copies())
        {
            StructuralModel kept;
            try { kept = ModelFile.Load(file); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
            {
                CsiProMax.Assistant.Program.NoteFrom("autosave recovery", ex);
                PutAway(file); // it cannot be opened: out of the way of the next one
                continue;
            }
            var when = File.GetLastWriteTime(file);
            var name = source.Length > 0 ? Path.GetFileName(source) : kept.Title + " (never saved)";
            var answer = TaskDialog.Show(App.Engine,
                (why.Length > 0 ? why : $"The Modeler closed on {when:d MMM} at {when:HH:mm} with changes to {name} that were not saved.\n\n") +
                $"A copy of {name} from {when:HH:mm} has the changes that were not saved. Open it now?\n\n" +
                "Save it afterwards to keep it. The model's own file was not touched. No puts the copy in the Recovery folder's Earlier copies." + more,
                TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No, TaskDialogResult.Yes);
            if (answer == TaskDialogResult.Yes) model.Recover(kept, source);
            else { foreach (var (f, _) in Copies()) PutAway(f); Clear(); }
            return;
        }
        // Nothing was unsaved. Ended from outside (Windows restarted, the company closing programs at night) needs no word.
        if (crash is { Outside: false }) TaskDialog.Show(App.Engine, why + "There is no copy of unsaved changes to open. The model's own file was not touched." + more);
    }
}
