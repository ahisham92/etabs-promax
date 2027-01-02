using System.IO;
using System.Windows.Threading;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Model;
using CsiProMax.UI;

namespace CsiProMax.Host;

/// <summary>
/// The Modeler's autosave: every minute (or as set, <see cref="AutoSavePrefs"/>) while the model has changes that are not saved, a copy of it goes to a recovery
/// file (Recovery\modeler-PID-START.cpm, the model's own file named beside it in a .txt). Saving the model removes the copy.
/// A copy still there when the Modeler starts (it crashed, or was closed with changes not saved) is offered back. The
/// model's own file is never written by the autosave. Each Engine window has a recovery file of its own (Ahmed 2027-01-02: as many
/// windows as needed), named by its process and when that started, so no window writes over or offers the copy of another that is open.
/// Up to 0.5.3 there was one window and one file, modeler.cpm, which is still offered when that window is gone.
/// The model is taken on the window's thread and the file is written by another, so a slow disk does not hold the window up
/// (Ahmed 2026-12-31). The autosave needs the window's thread, so a window that froze or is closing on an error cannot do it: then
/// <see cref="Rescue"/> keeps a second copy from another thread (AnswerWatch, Ahmed 2026-12-31). A copy that is refused at
/// the start is not deleted: the last ones stay in Recovery\Earlier copies.
/// </summary>
internal static class AutoSave
{
    private static string Folder => CrashNotes.Folder;
    /// <summary>The name of the one recovery file up to 0.5.3.</summary>
    private const string OldStem = "modeler";

    /// <summary>Tests: another process stands for this window.</summary>
    internal static (int Pid, long Ticks)? MeOverride { get; set; }
    internal static Func<int, long, bool> Alive { get; set; } = EngineWindows.Alive;
    private static (int Pid, long Ticks)? _me;
    private static (int Pid, long Ticks) Me => MeOverride ?? (_me ??= (Environment.ProcessId, CsiProMax.Assistant.Program.Holder.Started(Environment.ProcessId)?.ToUniversalTime().Ticks ?? 0));
    private static string Stem => FormattableString.Invariant($"{OldStem}-{Me.Pid}-{Me.Ticks}");
    private static string CopyOf(string stem) => Path.Combine(Folder, stem + ModelFile.Extension);
    private static string RescueOf(string stem) => Path.Combine(Folder, stem + "-rescue" + ModelFile.Extension);
    private static string NoteOf(string copy) => Path.ChangeExtension(copy, ".txt");

    internal static string CopyFile => CopyOf(Stem);
    private static string SourceFile => NoteOf(CopyFile);
    private static string RescueFile => RescueOf(Stem);
    private static string RescueSource => NoteOf(RescueFile);

    /// <summary>A copy this window was started to open (--recover), and the window this one takes the place of (--after-pid).</summary>
    internal static string? ToOpen { get; set; }
    internal static int? After { get; set; }
    internal static string EarlierFolder => Path.Combine(Folder, "Earlier copies");
    internal const int MostEarlier = 20;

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
        model.Leaving += Leave;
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
                    File.WriteAllText(RescueSource, Note(model.Path, half, ShownIn(model)));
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

    /// <summary>The window is closing: changes not saved stay in the recovery file for the next start; none, and it goes.
    /// <paramref name="keptAside"/>: the engineer chose not to save them, so the next start does not ask again; they are with the earlier copies.</summary>
    internal static void Stop(OfflineEtabs model, bool keptAside = false)
    {
        _timer?.Stop();
        _watch?.Dispose();
        if (keptAside) SetAside(model); else Save(model);
        _leaving.Wait(TimeSpan.FromSeconds(20)); // the model that was left is still being written
    }

    /// <summary>Changes the engineer chose not to save: with the earlier copies, and no longer asked about.</summary>
    internal static void SetAside(OfflineEtabs model) { Leave(model.ForSave, model.FilePath); Clear(); }

    /// <summary>Copies the model to the recovery file when it changed since the last copy; removes the copy once it is saved.</summary>
    internal static void Save(OfflineEtabs model)
    {
        if (!model.Unsaved) { Clear(); return; }
        if (model.Revision == _copied || App.Dispatcher.IsRunning) return; // a tool half way through: the next tick
        Write(ModelFile.ToJson(model.ForSave), model.Path, ShownIn(model), model.Revision, _turn);
    }

    /// <summary>The same with the file written by another thread; the window waits only while the model is taken.</summary>
    internal static async Task SaveSoon(OfflineEtabs model)
    {
        if (_offering) return; // the question is still open: the empty model behind it must not clear the copy it is about
        if (!model.Unsaved) { Clear(); return; }
        if (_writing || model.Revision == _copied || App.Dispatcher.IsRunning) return;
        var (json, path, shown, revision, turn) = (ModelFile.ToJson(model.ForSave), model.Path, ShownIn(model), model.Revision, _turn);
        _writing = true;
        try { await Task.Run(() => Write(json, path, shown, revision, turn)); } finally { _writing = false; }
    }

    private static void Write(string json, string path, string shown, int revision, int turn)
    {
        lock (RescueGate)
            try
            {
                if (turn != _turn) return; // the model was saved meanwhile
                Directory.CreateDirectory(Folder);
                var temp = CopyFile + ".tmp";
                File.WriteAllText(temp, json);
                File.Move(temp, CopyFile, overwrite: true); // never a half-written copy
                File.WriteAllText(SourceFile, Note(path, false, shown));
                _copied = revision;
                DropRescue(); // this copy is newer and whole
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { CsiProMax.Assistant.Program.NoteFrom("autosave", ex); }
    }

    // What stands beside a copy: the model's own file, whether it was made inside a change, and the units it was shown in when
    // those are not its own (the copy is in its own units: a new model made in feet came back in metres; F23, 2027-01-02).
    private static string Note(string path, bool half, string shown) => path + "\n" + (half ? "half" : "") + "\n" + shown;
    private static string ShownIn(OfflineEtabs model) => model.SavedUnits is null ? "" : $"{model.Model.Units.Force},{model.Model.Units.Length},{model.Model.Units.Temperature}";
    private static string[] ReadNote(string copy)
    {
        var lines = File.Exists(NoteOf(copy)) ? File.ReadAllText(NoteOf(copy)).Split('\n') : [];
        string Line(int i) => i < lines.Length ? lines[i].Trim() : "";
        return [Line(0), Line(1), Line(2)];
    }

    private static Task _leaving = Task.CompletedTask;

    /// <summary>File > New, or File > Open of another file, in a window whose model has changes not saved: that model goes to the earlier
    /// copies, named after it, before the next automatic backup clears or writes over its recovery file (F22 of the full test of 0.5.3).
    /// The file is written by another thread; nothing changes the model any more.</summary>
    internal static void Leave(StructuralModel model, string path)
    {
        if (model.Lines.Count + model.Areas.Count + model.Points.Count + model.Grids.Count == 0) return;
        var name = path.Length > 0 ? Path.GetFileNameWithoutExtension(path) : model.Title.Trim().Length > 0 ? model.Title.Trim() : "Untitled";
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        var to = Path.Combine(EarlierFolder, $"{name} {DateTime.Now:yyyy-MM-dd HHmmss}{ModelFile.Legacy}");
        var before = _leaving;
        _leaving = Task.Run(async () =>
        {
            await before; // one at a time: the newest twenty stay
            try
            {
                Directory.CreateDirectory(EarlierFolder);
                ModelFile.Save(model, to);
                KeepNewest();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { CsiProMax.Assistant.Program.NoteFrom("earlier copies", ex); }
        });
    }

    /// <summary>Tests: until the model that was left is written.</summary>
    internal static void WaitForLeft() => _leaving.Wait();

    private static void KeepNewest()
    {
        foreach (var old in Directory.GetFiles(EarlierFolder).OrderByDescending(File.GetLastWriteTimeUtc).Skip(MostEarlier)) File.Delete(old);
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

    /// <summary>A copy not wanted now is kept in Recovery\Earlier copies (the last twenty), never thrown away by one click.</summary>
    internal static string? PutAway(string file)
    {
        try
        {
            if (!File.Exists(file)) return null;
            Directory.CreateDirectory(EarlierFolder);
            var to = Path.Combine(EarlierFolder, $"{Path.GetFileNameWithoutExtension(file)} {File.GetLastWriteTime(file):yyyy-MM-dd HHmmss}{Path.GetExtension(file)}");
            File.Move(file, to, overwrite: true);
            KeepNewest();
            return to;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { CsiProMax.Assistant.Program.NoteFrom("earlier copies", ex); return null; }
    }

    /// <summary>
    /// The copies of one window, the one to offer first: the rescue copy when it is newer, unless it was made
    /// inside a change (it may hold half of it) and an autosaved copy from before the change is there.
    /// </summary>
    internal static List<(string File, string Source)> Copies(string? stem = null)
    {
        stem ??= Stem;
        var (copy, rescue) = (CopyOf(stem), RescueOf(stem));
        var list = new List<(string File, string Source)>();
        try
        {
            if (File.Exists(copy)) list.Add((copy, ReadNote(copy)[0]));
            if (File.Exists(rescue))
            {
                var note = ReadNote(rescue);
                var half = note[1] == "half";
                var first = list.Count == 0 || !half && File.GetLastWriteTimeUtc(rescue) > File.GetLastWriteTimeUtc(copy);
                list.Insert(first ? 0 : list.Count, (rescue, note[0]));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { CsiProMax.Assistant.Program.NoteFrom("autosave recovery", ex); }
        return list;
    }

    /// <summary>The process a recovery file's name is of; null for the one of 0.5.3 and older, or a name that is not ours.</summary>
    internal static (int Pid, long Ticks)? WindowOf(string stem)
    {
        var p = stem.Split('-', '.');
        return p.Length >= 3 && p[0] == OldStem && int.TryParse(p[1], out var pid) && long.TryParse(p[2], out var ticks) ? (pid, ticks) : null;
    }

    /// <summary>The windows that are gone and left a copy, newest first. A copy of a window that is open is never among them.</summary>
    internal static List<string> Left(Func<int, long, bool>? alive = null)
    {
        alive ??= Alive;
        try
        {
            if (!Directory.Exists(Folder)) return [];
            return [.. Directory.GetFiles(Folder, OldStem + "*" + ModelFile.Extension)
                .Where(f => Path.GetExtension(f).Equals(ModelFile.Extension, StringComparison.OrdinalIgnoreCase)) // Windows finds .cpme for *.cpm too
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .Select(f => Path.GetFileNameWithoutExtension(f)).Select(n => n.EndsWith("-rescue", StringComparison.Ordinal) ? n[..^7] : n).Distinct()
                .Where(n => n == OldStem ? !OldWindowOpen() : WindowOf(n) is { } w && w != Me && !alive(w.Pid, w.Ticks))];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { CsiProMax.Assistant.Program.NoteFrom("autosave recovery", ex); return []; }
    }

    // A window of 0.5.3 or older, open beside this one: modeler.cpm is its own.
    private static bool OldWindowOpen() { using var old = CsiProMax.Assistant.Program.Holder.Read(EngineWindows.OldName); return old is not null; }

    /// <summary>Takes what a window that is gone left, so no other start asks about it too: it is this window's now, and left again
    /// if this one ends before the question is answered. Null when another window was first.</summary>
    private static string? Claim(string stem, int number)
    {
        var to = $"{Stem}.{number}";
        var got = false;
        foreach (var (from, dest) in new[] { (CopyOf(stem), CopyOf(to)), (RescueOf(stem), RescueOf(to)) })
            try
            {
                if (!File.Exists(from)) continue;
                File.Move(from, dest, overwrite: true);
                got = true;
                if (File.Exists(NoteOf(from))) File.Move(NoteOf(from), NoteOf(dest), overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { CsiProMax.Assistant.Program.NoteFrom("autosave recovery", ex); }
        return got ? to : null;
    }

    private static int _claims;

    /// <summary>Opens a copy in this window. From then on it is this window's own recovery file, until the model is saved.</summary>
    private static bool Open(OfflineEtabs model, string file, string source)
    {
        try
        {
            var shown = ReadNote(file)[2];
            model.Recover(ModelFile.Load(file), source);
            if (shown.Split(',') is [var force, var length, var temperature] && new CsiProMax.Model.Units { Force = force, Length = length, Temperature = temperature } is var units && ModelUnits.Known(units)) model.ShowIn(units);
            lock (RescueGate)
                if (!string.Equals(file, CopyFile, StringComparison.OrdinalIgnoreCase))
                {
                    Directory.CreateDirectory(Folder);
                    File.Move(file, CopyFile, overwrite: true);
                    File.WriteAllText(SourceFile, Note(source, false, shown));
                    File.Delete(NoteOf(file));
                }
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        {
            CsiProMax.Assistant.Program.NoteFrom("autosave recovery", ex);
            return false;
        }
    }

    /// <summary>A window that takes the place of one the engineer just let go for an update: the changes not saved come back by themselves,
    /// still not saved, with no question (2027-01-01). False when there are none, or the copy cannot be opened (then <see cref="Offer"/> deals with it).
    /// Only the copy of that very window, or of a 0.5.3 one: others may have been left too. The same for a copy this window was started to open.</summary>
    internal static bool TakeBack(OfflineEtabs model, int? after = null)
    {
        if (ToOpen is { } asked)
        {
            ToOpen = null;
            var it = Path.GetFileNameWithoutExtension(asked);
            if (WindowOf(it) is not null && Copies(it) is [var (f, s), ..]) { if (!Open(model, f, s)) return false; foreach (var (other, _) in Copies(it)) PutAway(other); return true; }
            return false;
        }
        using var one = EngineWindows.Turn("recovery");
        foreach (var stem in Left().Where(n => WindowOf(n) is { } w ? w.Pid == after : after is not null))
            if (Claim(stem, ++_claims) is { } mine && Copies(mine) is [var (file, source), ..]) return Open(model, file, source);
        return false;
    }

    /// <summary>At start: how the windows that did not close as they should ended (CrashNotes), and the copies of unsaved changes, offered
    /// back (Yes opens them, each in a window of its own; No puts them with the earlier copies).</summary>
    internal static void Offer(OfflineEtabs model, IReadOnlyList<CrashNotes.Ended>? crashes = null)
    {
        _offering = true;
        try { OfferNow(model, crashes ?? []); } finally { _offering = false; }
    }

    private sealed record Found(string Stem, string File, string Source, string Name, string Path, DateTime When, int? Pid);

    private static void OfferNow(OfflineEtabs model, IReadOnlyList<CrashNotes.Ended> crashes)
    {
        var found = new List<Found>();
        using (EngineWindows.Turn("recovery"))
            foreach (var stem in Left())
            {
                var pid = WindowOf(stem)?.Pid;
                if (Claim(stem, ++_claims) is not { } mine) continue;
                foreach (var (file, source) in Copies(mine))
                {
                    try
                    {
                        var kept = ModelFile.Load(file);
                        var path = source.Length > 0 ? source : kept.OpenedFrom?.Path ?? "";
                        found.Add(new(mine, file, source, path.Length > 0 ? Path.GetFileName(path) : kept.Title + " (never saved)", path, File.GetLastWriteTime(file), pid));
                        break; // the second copy of the same window stays beside it until the answer
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
                    {
                        CsiProMax.Assistant.Program.NoteFrom("autosave recovery", ex);
                        PutAway(file); // it cannot be opened: out of the way of the next one
                    }
                }
            }
        // Ended from outside (Windows restarted, the company closing programs at night) needs no word when nothing was unsaved.
        var crash = found is [var single] ? crashes.FirstOrDefault(c => c.Pid == single.Pid) ?? (single.Pid is null ? crashes.FirstOrDefault() : null)
            : crashes.FirstOrDefault(c => !c.Outside) ?? crashes.FirstOrDefault();
        var why = crash is null ? "" : crash.Says + "\n\n";
        var more = crash is { File.Length: > 0 } ? "\n\nThe crash report is in " + crash.File : "";
        if (found.Count == 0)
        {
            if (crash is { Outside: false }) TaskDialog.Show(App.Engine, why + "There is no copy of unsaved changes to open. The model's own file was not touched." + more);
            return;
        }
        var text = found is [var f]
            ? (why.Length > 0 ? why : $"The Engine closed on {f.When:d MMM} at {f.When:HH:mm} with changes to {f.Name} that were not saved.\n\n") +
              $"A copy of {f.Name} from {f.When:HH:mm} has the changes that were not saved. Open it now?\n\n"
            : $"{found.Count} Engine windows closed with changes that were not saved. There is a copy of each:\n\n" +
              string.Join("\n", found.Take(12).Select(x => $"  {x.Name}, {x.When:d MMM HH:mm}")) + (found.Count > 12 ? $"\n  and {found.Count - 12} more" : "") +
              "\n\nOpen them now, each in a window of its own?\n\n";
        var answer = TaskDialog.Show(App.Engine, text +
            (found.Count == 1 ? "Save it afterwards to keep it. The model's own file was not touched. No puts the copy in the Recovery folder's Earlier copies."
                : "Save them afterwards to keep them. The models' own files were not touched. No puts the copies in the Recovery folder's Earlier copies.") + more,
            TaskDialogCommonButtons.Yes | TaskDialogCommonButtons.No, TaskDialogResult.Yes);
        var here = answer == TaskDialogResult.Yes ? Here(model, found) : null;
        foreach (var x in found)
        {
            if (answer != TaskDialogResult.Yes) { foreach (var (file, _) in Copies(x.Stem)) PutAway(file); continue; }
            if (ReferenceEquals(x, here)) { if (Open(model, x.File, x.Source)) foreach (var (file, _) in Copies(x.Stem)) PutAway(file); continue; }
            try { EngineWindows.Start("--recover", x.Stem + ModelFile.Extension); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException) { CsiProMax.Assistant.Program.NoteFrom("open a recovered model", ex); } // it stays, and is offered at the next start
        }
    }

    /// <summary>The copy that opens in this window: of the very file it holds unchanged, else any when nothing is open or about to open here. Null: all in windows of their own.</summary>
    private static Found? Here(OfflineEtabs model, List<Found> found)
    {
        if (model.Unsaved) return null;
        var open = model.FilePath.Length > 0 ? model.FilePath : EngineWindows.Opening;
        if (open.Length == 0) return model.ChooseProgram ? found[0] : null;
        if (found.FirstOrDefault(f => f.Path.Length > 0 && string.Equals(Path.GetFullPath(f.Path), Path.GetFullPath(open), StringComparison.OrdinalIgnoreCase)) is not { } same) return null;
        // Its page has not opened the file yet: the copy takes its place.
        if (EngineWindows.Opening.Length > 0) { ModelView.PendingOpens.Clear(); EngineWindows.Opening = ""; }
        return same;
    }
}
