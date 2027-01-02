using System.Text.Json.Nodes;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Host;
using CsiProMax.Model;
using CsiProMax.Checks.Stability;

/// <summary>
/// Several Engine windows at once, each with its own model, and one Run at a time for each program over all of them
/// (Ahmed 2027-01-02: "even if I need to open 100 windows I can do so", "running is just one by one").
/// </summary>
static class EngineWindowsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static void InFolder(Action<string> body)
    {
        var folder = Path.Combine(Path.GetTempPath(), "cpm-windows-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        EngineWindows.FolderOverride = RunTurns.FolderOverride = CrashNotes.FolderOverride = RecentModels.FolderOverride = folder;
        try { body(folder); }
        finally
        {
            EngineWindows.Gone(); RunTurns.LetNamesGo();
            EngineWindows.FolderOverride = RunTurns.FolderOverride = CrashNotes.FolderOverride = RecentModels.FolderOverride = null;
            RunTurns.Alive = EngineWindows.Alive;
            Directory.Delete(folder, true);
        }
    }

    /// <summary>Another Engine window with this file open, as its own file says.</summary>
    static void Window(string folder, int pid, string file, string name = "") =>
        File.WriteAllText(Path.Combine(folder, (name.Length > 0 ? name : EngineWindows.NameOf(pid)) + ".pid"), $"{pid}|77\n{file}");

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("several Engine windows: each says which file it has open; one that is gone, or this one, counts for nothing", () => InFolder(folder =>
        {
            string F(string n) => Path.Combine(folder, n);
            static bool Open(int pid, long ticks) => pid is 901 or 902 && ticks == 77;
            Window(folder, 901, F("Tower.EDB")); Window(folder, 902, ""); Window(folder, 903, F("Gone.EDB")); Window(folder, 904, F("x.EDB"), EngineWindows.NameOf(904) + ".crash-test");
            EngineWindows.Say(F("Mine.EDB"));
            Check(EngineWindows.Others(Open).Select(w => w.Pid).Order().SequenceEqual([901, 902]), "the open windows: " + string.Join(", ", EngineWindows.Others(Open)));
            Check(EngineWindows.HeldBy(F("tower.edb"), Open) is { Pid: 901 }, "the file's window is not found");
            Check(EngineWindows.HeldBy(F("Gone.EDB"), Open) is null && !File.Exists(F(EngineWindows.NameOf(903) + ".pid")), "a window that is gone still holds its file");
            Check(EngineWindows.HeldBy(F("Mine.EDB"), Open) is null && EngineWindows.HeldBy("", Open) is null && EngineWindows.HeldBy(null, Open) is null, "this window's own file is held against it");
            Check(EngineWindows.Same(F("A.cpme"), F("a.e2k")) && !EngineWindows.Same(F("A.EDB"), F("A.e2k")) && !EngineWindows.Same(F("A.cpme"), F("B.e2k")), "which files are one model");
            Check(File.ReadAllText(F(EngineWindows.NameOf(Environment.ProcessId) + ".pid")).EndsWith("\n" + F("Mine.EDB"), StringComparison.Ordinal), "this window does not say its file");
            EngineWindows.Gone();
            Check(!File.Exists(F(EngineWindows.NameOf(Environment.ProcessId) + ".pid")), "a closed window leaves its file");
        }));

        yield return ("several Engine windows: a file another window has open is asked about before it opens here too, and is never saved over", () => InFolder(folder =>
        {
            var file = Path.Combine(folder, "Tower.cpme");
            ModelFile.Save(new StructuralModel { Title = "Tower" }, file);
            // This process's parent stands for the other window: it is alive, and not this one.
            using var other = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(OperatingSystem.IsWindows() ? "ping" : "sleep", OperatingSystem.IsWindows() ? "-n 60 127.0.0.1" : "60") { UseShellExecute = false, RedirectStandardOutput = true })!;
            try
            {
                File.WriteAllText(Path.Combine(folder, EngineWindows.NameOf(other.Id) + ".pid"), CsiProMax.Assistant.Program.Holder.Line(other.Id, other.StartTime) + "\n" + file);
                var e = new OfflineEtabs();
                var open = ModelerTools.All.Single(t => t.Name == "open_model_file");
                JsonObject Ask(object args) => open.Run(System.Text.Json.JsonSerializer.SerializeToElement(args), e)!.AsObject();
                Check(Ask(new { path = file })["open_elsewhere"]?.GetValue<bool>() == true && e.Model.Title != "Tower", "the file opened with no word");
                Check(Ask(new { path = file, here_too = true })["title"]?.ToString() == "Tower", "the file does not open here too when asked");
                e.Save(); // its own file: both windows have it, the first save is fine
                var another = new OfflineEtabs(new StructuralModel { Title = "Another" });
                try { another.SaveAs(Path.Combine(folder, "Tower.e2k")); Check(false, "a file open in another window was written over"); }
                catch (EtabsException ex) { Check(ex.Message.Contains("open in another CSI ProMax Engine window"), ex.Message); }
            }
            finally { other.Kill(); }
        }));

        yield return ("several Engine windows: of two windows with one text file, the second save is not written over the first", () => InFolder(folder =>
        {
            var file = Path.Combine(folder, "Shared.e2k");
            new OfflineEtabs(new StructuralModel { Title = "Shared" }).SaveAs(file);
            OfflineEtabs Opened() { var r = OfflineEtabs.Open(file); return new OfflineEtabs(r.Model, file); }
            var (a, b) = (Opened(), Opened());
            a.Save(); a.Save(); // its own saves one after another are no change by someone else
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddSeconds(30));
            var before = File.ReadAllText(file);
            try { b.Save(); Check(false, "the second window wrote over the first one's save"); }
            catch (EtabsException ex) { Check(ex.Message.Contains("was changed by another window"), ex.Message); }
            Check(File.ReadAllText(file) == before, "the file changed all the same");
            b.SaveAs(Path.Combine(folder, "Shared 2.e2k")); b.Save();
        }));

        yield return ("several Engine windows: each keeps its own copy of unsaved changes, and only those of windows that are gone are offered", () => InFolder(folder =>
        {
            OfflineEtabs Changed(string title) { var e = new OfflineEtabs(); e.Model.Title = title; e.Recover(e.Model, ""); return e; }
            CrashSafetyTests.AsAnother(() => { AutoSave.Rescue(Changed("First")); return 0; }, 801);
            CrashSafetyTests.AsAnother(() => { AutoSave.Rescue(Changed("Second")); return 0; }, 802);
            File.WriteAllText(Path.Combine(folder, "modeler-notes.cpm"), "someone's own");
            var left = AutoSave.Left((pid, _) => pid == 802);
            Check(left is [var one] && AutoSave.WindowOf(one) is { Pid: 801 } && AutoSave.Left((_, _) => false).Count == 2, "the copies offered: " + string.Join(", ", left));
            // An update of the second window takes back its own copy, not the first one's.
            var back = new OfflineEtabs();
            Check(CrashSafetyTests.AsAnother(() => AutoSave.TakeBack(back, 802), 803) && back.Model.Title == "Second" && back.Unsaved, "the window after an update did not take its own changes");
            Check(!CrashSafetyTests.AsAnother(() => AutoSave.TakeBack(new OfflineEtabs(), 802), 804), "they came back twice");
            var still = AutoSave.Left((pid, _) => pid == 803).Single();
            Check(AutoSave.WindowOf(still) is { Pid: 801 }, "the first window's copy is gone");
            // A copy another window asked this one to open.
            AutoSave.ToOpen = still + ".cpm";
            var asked = new OfflineEtabs();
            Check(CrashSafetyTests.AsAnother(() => AutoSave.TakeBack(asked), 805) && asked.Model.Title == "First" && AutoSave.ToOpen is null, "the copy it was started for did not open");
            Check(AutoSave.Left((pid, _) => pid is 803 or 805).Count == 0 && AutoSave.Left((_, _) => false).Count == 2, "the copies opened are not their new windows' own");
        }));

        yield return ("several Engine windows: models never saved with one title run in folders of their own; the recent list keeps both windows' models", () => InFolder(folder =>
        {
            var e = new OfflineEtabs(new StructuralModel { Title = "Untitled" });
            string Short() => Path.GetFileName(EngineRun.RunFolder(e)) + "|" + EngineRun.RunName(e);
            Check(Short() == "Untitled run|Untitled" && Short() == "Untitled run|Untitled", "one window: " + Short());
            var lockFile = Directory.GetFiles(folder, "name-*.lock").Single();
            RunTurns.LetNamesGo();
            using (new FileStream(lockFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None)) // another window has the name
                Check(Short() == "Untitled 2 run|Untitled 2", "beside another window: " + Short());
            RecentModels.Touch("C:\\a.EDB", new StructuralModel(), 1, 0, false, null);
            var list = Path.Combine(folder, "recent.json");
            File.WriteAllText(list, File.ReadAllText(list).Replace("a.EDB", "b.EDB")); File.SetLastWriteTimeUtc(list, DateTime.UtcNow.AddSeconds(5)); // the other window's list
            RecentModels.Touch("C:\\c.EDB", new StructuralModel(), 1, 0, false, null);
            Check(RecentModels.All.Select(r => r.Path).SequenceEqual(["C:\\c.EDB", "C:\\b.EDB"]), "the recent list: " + string.Join(", ", RecentModels.All.Select(r => r.Path)));
        }));

        yield return ("Runs one at a time: each program has its own line; the next gets its turn when the one before ends or its window is gone", () => InFolder(folder =>
        {
            var open = new HashSet<int> { 1, 2, 3, 4 };
            RunTurns.Alive = (pid, _) => open.Contains(pid);
            var a = RunTurns.Take("etabs", "C:\\x\\A.EDB", 1); var b = RunTurns.Take("etabs", "C:\\x\\B.EDB", 2); var c = RunTurns.Take("etabs", "", 3); var s = RunTurns.Take("sap2000", "S.sdb", 4);
            Check(a.Before().Count == 0 && s.Before().Count == 0, "the first ETABS Run and the SAP2000 Run go at once"); // ETABS itself
            Check(b.Before() is [{ Pid: 1 }] && c.Before().Select(t => t.Pid).SequenceEqual([1, 2]), "the line is not in order");
            var says = RunTurns.Says("SAP2000", c.Before());
            Check(says.Contains("another Engine window") && says.Contains("1 more is waiting before it") && says.Contains("as it is when its turn comes"), says);
            open.Remove(1); // its window crashed
            Check(b.Before().Count == 0, "a Run whose window is gone holds the line");
            b.Dispose();
            Check(c.Before().Count == 0, "a Run that ended holds the line");
            c.Dispose(); s.Dispose(); a.Dispose();
            Check(Directory.GetFiles(folder, "*.json").Length == 0, "tickets are left behind");
        }));

        yield return ("Runs one at a time: a Run waits, says so, leaves the model free, and starts by itself with the model as it is then; Cancel takes it out of the line", () => InFolder(folder =>
        {
            var open = new HashSet<int> { 1, Environment.ProcessId };
            RunTurns.Alive = (pid, _) => open.Contains(pid);
            var api = Path.Combine(folder, "api.dll"); File.WriteAllText(api, "x");
            // No supports: the instability check stops the Run before any program is started.
            var e = new OfflineEtabs(BrokenModels.All.First(c => c.Name == "no-supports").Build()); e.SaveAs(Path.Combine(folder, "Waits.e2k"));
            using var going = RunTurns.Take("etabs", "Long.EDB", 1);
            JsonObject Go() => EngineRun.Start(e, analyse: true, kinds: [], apiFile: _ => api, stopOnErrors: true);
            var start = Go();
            Check(start["ok"]?.GetValue<bool>() == true && start["waiting"]?.ToString().Contains("Long.EDB") == true, "it did not wait: " + start.ToJsonString());
            var st = EngineRun.Status(false);
            Check(st["waiting"]!.GetValue<bool>() && st["running"]!.GetValue<bool>() && !st["done"]!.GetValue<bool>() && EngineRun.IsRunning && !st["model_changed"]!.GetValue<bool>(), "the status while it waits: " + st["phase"]);
            Check(Go()["ok"]?.GetValue<bool>() == false, "a second Run of the same window joined the line");
            Check(EngineRun.Cancel()["ok"]?.GetValue<bool>() == true && EngineRun.Status(false) is var over && over["done"]!.GetValue<bool>() && !over["running"]!.GetValue<bool>() && over["error"]!.ToString().Contains("Cancelled"), "Cancel while it waits");
            Check(Go()["waiting"] is not null, "it did not wait again");
            e.Edit(m => m.Title = "Changed while it waited");
            going.Dispose();
            var until = DateTime.UtcNow.AddSeconds(30);
            while (EngineRun.Status(false)["done"]?.GetValue<bool>() != true && DateTime.UtcNow < until) Thread.Sleep(50);
            st = EngineRun.Status(true);
            Check(st["done"]!.GetValue<bool>() && !st["waiting"]!.GetValue<bool>() && !st["model_changed"]!.GetValue<bool>(), "it did not run the model as it is now: " + st["phase"] + " " + st["error"]);
            until = DateTime.UtcNow.AddSeconds(5);
            while (Directory.GetFiles(folder, "etabs-*.json").Length > 0 && DateTime.UtcNow < until) Thread.Sleep(50);
            Check(Directory.GetFiles(folder, "etabs-*.json").Length == 0, "the Run that ended still holds the line");
        }));
    }
}
