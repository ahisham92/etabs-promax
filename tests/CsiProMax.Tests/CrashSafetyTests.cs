using CsiProMax.Assistant.Etabs;
using CsiProMax.ETABS;
using CsiProMax.Host;

/// <summary>
/// The Engine's crash safety (Ahmed 2026-12-31): a window that stops answering has its model copied from another thread,
/// and one that crashed leaves a report in plain words for the next start.
/// </summary>
static class CrashSafetyTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static void InFolder(Action<string> body)
    {
        var folder = Path.Combine(Path.GetTempPath(), "cpm-crash-" + Guid.NewGuid().ToString("N"));
        CrashNotes.FolderOverride = folder;
        try { body(folder); }
        finally { CrashNotes.Close(); CrashNotes.Doing = ""; CrashNotes.FolderOverride = null; if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    /// <summary>As if the window that left its copies had ended, and this is the next one.</summary>
    internal static T AsAnother<T>(Func<T> work, int pid = 999_999)
    {
        AutoSave.MeOverride = (pid, 77); AutoSave.Alive = (p, _) => p == pid;
        try { return work(); } finally { AutoSave.MeOverride = null; AutoSave.Alive = EngineWindows.Alive; }
    }

    static OfflineEtabs Changed(string program)
    {
        var e = new OfflineEtabs();
        e.Model.Target = program;
        e.Recover(e.Model, "");
        Check(e.Unsaved, "a recovered model counts as unsaved");
        return e;
    }

    public static IEnumerable<(string, Action)> All()
    {
        // The script that makes the Engine fail (tools/check-crashes.ps1) only works in a folder of its own: with none
        // named, or a kind it does not know, nothing starts, so the user's recovery copies are never touched.
        yield return ("crash safety: the crash test needs a folder of its own and a kind it knows", () => InFolder(folder =>
        {
            Check(CrashTest.Read(["--modeler"], null) && !CrashTest.On, "a normal start is no crash test");
            Check(!CrashTest.Read(["--modeler", "--crash-test", "hang"], null) && !CrashTest.On, "no folder, no test");
            Check(!CrashTest.Read(["--modeler", "--crash-test", "other"], folder) && !CrashTest.On, "an unknown kind is refused");
            Check(!CrashTest.Read(["--modeler", "--crash-test"], folder) && !CrashTest.On, "a missing kind is refused");
            var script = File.ReadAllText(Path.Combine(SourceText.Root(), "tools/check-crashes.ps1"));
            foreach (var kind in CrashTest.Kinds) Check(script.Contains($"'{kind}'"), "the script runs " + kind);
        }));

        yield return ("Crash safety: a window that stops answering is noticed once, and again when it answers", () =>
        {
            using var hold = new ManualResetEventSlim(true);
            using var frozen = new ManualResetEventSlim(); using var back = new ManualResetEventSlim();
            var times = 0;
            // A thread of its own answers, as a window's does, until it is held.
            using var asks = new System.Collections.Concurrent.BlockingCollection<Action>();
            var window = new Thread(() => { foreach (var a in asks.GetConsumingEnumerable()) { hold.Wait(); a(); } }) { IsBackground = true };
            window.Start();
            using (new AnswerWatch(asks.Add, () => { times++; frozen.Set(); }, _ => back.Set(), after: TimeSpan.FromMilliseconds(300), every: TimeSpan.FromMilliseconds(20)))
            {
                Check(!frozen.Wait(700), "a window that answers was called frozen");
                hold.Reset();
                Check(frozen.Wait(10000), "the freeze was not noticed");
                Check(!back.Wait(300), "the window was called back while it still did not answer");
                Check(times == 1, "one freeze was told more than once");
                hold.Set();
                Check(back.Wait(10000), "the window's answer was not noticed");
            }
            asks.CompleteAdding(); window.Join(10000); // it reads the list until it is told; the list goes only after
        });
        yield return ("Crash safety: a busy page gets half a minute, a stopped one is loaded again, three times in ten minutes", () =>
        {
            var f = new PageFailures(); var t = new DateTime(2026, 12, 31, 12, 0, 0);
            Check(f.Decide(true, t) == PageFailures.Act.Wait && f.Decide(true, t.AddSeconds(10)) == PageFailures.Act.Wait && f.Decide(true, t.AddSeconds(20)) == PageFailures.Act.Wait, "a busy page was not given time");
            Check(f.Decide(true, t.AddSeconds(31)) == PageFailures.Act.Reload, "a page that never answers was not loaded again");
            Check(f.Decide(true, t.AddMinutes(3)) == PageFailures.Act.Wait, "a new wait went on from the old one");
            Check(f.Decide(false, t.AddMinutes(4)) == PageFailures.Act.Reload && f.Decide(false, t.AddMinutes(5)) == PageFailures.Act.Reload, "a page that ended was not loaded again");
            Check(f.Decide(false, t.AddMinutes(6)) == PageFailures.Act.Leave, "a page that fails again and again was loaded a fourth time");
            Check(f.Decide(false, t.AddMinutes(30)) == PageFailures.Act.Reload, "the count of an hour ago still holds");
        });
        foreach (var program in new[] { "etabs", "sap2000", "safe" })
            yield return ($"Crash safety: the unsaved {program} model is copied from another thread and comes back whole", () => InFolder(folder =>
            {
                var e = Changed(program); e.Model.Title = "Tower";
                string? copy = null;
                var t = new Thread(() => copy = AutoSave.Rescue(e)); t.Start(); t.Join();
                Check(copy is not null && File.Exists(copy), "no copy was made");
                var kept = CsiProMax.Model.ModelFile.Load(copy!);
                Check(kept.Title == "Tower" && kept.Target == program && CsiProMax.Model.ModelFile.Stamp(kept) == CsiProMax.Model.ModelFile.Stamp(e.Model), "the copy is not the model");
                Check(AutoSave.Copies() is [{ } only] && only.File == copy, "the copy is not offered at the start");
                var away = AutoSave.PutAway(copy!);
                Check(away is not null && File.Exists(away) && AutoSave.Copies().Count == 0, "a copy refused at the start was not kept with the earlier ones");
            }));
        // The same test: every opened .EDB without a title ran in Documents\CSI ProMax\Models\Untitled run, each over the last one's results.
        yield return ("engine run: an opened program file runs in a folder of its own beside it, named after the file", () => InFolder(folder =>
        {
            OfflineEtabs Opened(string name, string program)
            {
                var file = Path.Combine(folder, name.Split('/')[0], name.Split('/')[1]); Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file, name);
                return new OfflineEtabs(new CsiProMax.Model.StructuralModel { Title = "Untitled", Target = program, OpenedFrom = new() { Path = file } });
            }
            string At(params string[] parts) => Path.Combine([folder, .. parts]);
            foreach (var (name, program) in new[] { ("a/E1.EDB", "etabs"), ("b/S1.sdb", "sap2000"), ("c/F1.FDB", "safe") })
            {
                var (e, dir, stem) = (Opened(name, program), name.Split('/')[0], name.Split('/')[1].Split('.')[0]);
                Check(CsiProMax.Assistant.Tools.EngineRun.RunFolder(e) == At(dir, stem + " run"), "the folder: " + CsiProMax.Assistant.Tools.EngineRun.RunFolder(e));
                Check(CsiProMax.Assistant.Tools.EngineRun.RunName(e) == stem, "the run copy's name: " + CsiProMax.Assistant.Tools.EngineRun.RunName(e));
                Check(CsiProMax.Assistant.Tools.EngineRun.PackFiles(e).Pack == At(dir, stem + " run", stem + ".cpmx"), "the results' file: " + CsiProMax.Assistant.Tools.EngineRun.PackFiles(e).Pack);
            }
            Check(CsiProMax.Assistant.Tools.EngineRun.RunFolder(new OfflineEtabs(new CsiProMax.Model.StructuralModel { Title = "Tower" }, At("t.e2k"))) == At("Tower run"), "an .e2k's folder changed");
            // No .EDB written again and no connection in it: not waited for 3 minutes.
            var still = At("still.EDB"); File.WriteAllText(still, "x");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Check(CsiProMax.ProgramFiles.ConnectionResults.ReadSaved(still, File.GetLastWriteTimeUtc(still), TimeSpan.Zero, TimeSpan.FromSeconds(30), read: _ => [], unwritten: TimeSpan.FromMilliseconds(300)).Count == 0 && clock.Elapsed < TimeSpan.FromSeconds(10), "a model with no connection was waited for");
        }));
        // The PC's test of 0.5.2 (2027-01-01): an update with a SAP2000 model open came back with an empty ETABS one.
        yield return ("Crash safety: after an update the same model is open again, in its own program, with its unsaved changes", () => InFolder(folder =>
        {
            static string Next(string[] args, OfflineEtabs e) => string.Join("|", CsiProMax.Assistant.Program.InPlace(args, e));
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, "S051.sdb"); File.WriteAllText(file, "x");
            var e = new OfflineEtabs(new CsiProMax.Model.StructuralModel { Target = "sap2000", OpenedFrom = new() { Path = file } });
            Check(Next(["--modeler"], e) == "--modeler|" + file, "the open file is not given: " + Next(["--modeler"], e));
            Check(Next(["--modeler", "/first.EDB", "--model-for", "safe", "--no-ai"], e) == "--modeler|" + file + "|--no-ai", "the first file is given: " + Next(["--modeler", "/first.EDB", "--model-for", "safe", "--no-ai"], e));
            Check(Next(["--program", "SAFE"], e) == "--program|SAFE", "a window beside a program is changed");
            Check(Next(["--modeler"], new OfflineEtabs { ChooseProgram = true }) == "--modeler", "a program is named that nobody chose");
            var fresh = new OfflineEtabs(); fresh.StartFor("sap2000");
            Check(Next(["--modeler"], fresh) == "--modeler|--model-for|sap2000", "a new model's program is lost");
            Check(!AutoSave.TakeBack(new OfflineEtabs()), "changes came back where there were none");
            var changed = Changed("sap2000"); changed.Model.Title = "S051";
            Check(Next(["--modeler", file], changed) == "--modeler|--model-for|sap2000", "a file is opened over the changes: " + Next(["--modeler", file], changed));
            AutoSave.Save(changed); // what the closing window does (Stop)
            var back = new OfflineEtabs();
            Check(AsAnother(() => AutoSave.TakeBack(back, Environment.ProcessId)) && back.Unsaved && back.Model.Title == "S051" && back.Model.Target == "sap2000", "the changes did not come back");
        }));
        // The PC's test of 2027-01-01: a .SDB double-clicked with no Engine open gave an empty ETABS window and no word.
        yield return ("Crash safety: a program's own file given at the start goes to the page, which opens it or says why not", () => InFolder(folder =>
        {
            Directory.CreateDirectory(folder);
            List<string> Waiting() { var l = new List<string>(); while (ModelView.PendingOpens.TryDequeue(out var f)) l.Add(f); return l; }
            Waiting();
            string F(string n, string text) { var f = Path.Combine(folder, n); File.WriteAllText(f, text); return f; }
            foreach (var file in new[] { F("S1n.sdb", "x"), F("S2.EDB", "x"), F("S3.FDB", "x"), F("broken.cpme", "{"), Path.Combine(folder, "gone.sdb") })
            {
                var e = CsiProMax.Assistant.Program.OpenModeler(["--modeler", file, "--no-update"]);
                Check(e.ChooseProgram && Waiting() is [var left] && left == file, file + " does not wait for the page");
            }
            var own = Path.Combine(folder, "own.cpms");
            CsiProMax.Model.ModelFile.Save(new CsiProMax.Model.StructuralModel { Target = "sap2000", Title = "Own" }, own);
            var opened = CsiProMax.Assistant.Program.OpenModeler(["--modeler", own]);
            Check(!opened.ChooseProgram && opened.Model.Target == "sap2000" && Waiting().Count == 0, "the Engine's own file is not opened at the start");
            Check(CsiProMax.Assistant.Program.OpenModeler(["--modeler"]).ChooseProgram && Waiting().Count == 0, "a start with no file opens one");
            var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            Check(page.Contains("if (!await hmPendingOpen(true)) hmChooseProgram();", StringComparison.Ordinal), "the page asks for the program before it looks for a file");
            Check(page.Contains("else hmNotOpened(path, j.error);", StringComparison.Ordinal) && page.Contains("if (!j.ok && !j.cancelled) hmNotOpened(path, j.error);", StringComparison.Ordinal), "a file that can't be opened is not said in a box");
        }));
        yield return ("Crash safety: a model with nothing unsaved is not copied", () => InFolder(_ => Check(AutoSave.Rescue(new OfflineEtabs()) is null && AutoSave.Rescue(null) is null, "a copy was made of a saved model")));
        yield return ("Crash safety: a copy made inside a change comes after the autosaved one", () => InFolder(folder =>
        {
            Directory.CreateDirectory(folder);
            string F(string n) => Path.Combine(folder, n);
            File.WriteAllText(F("modeler.cpm"), "a"); File.WriteAllText(F("modeler-rescue.cpm"), "b");
            File.SetLastWriteTimeUtc(F("modeler.cpm"), DateTime.UtcNow.AddMinutes(-1));
            File.WriteAllText(F("modeler-rescue.txt"), "C:\\m.EDB\nhalf");
            Check(AutoSave.Copies("modeler")[0].File == F("modeler.cpm"), "the half changed copy is offered first");
            File.WriteAllText(F("modeler-rescue.txt"), "C:\\m.EDB\n");
            Check(AutoSave.Copies("modeler")[0] == (F("modeler-rescue.cpm"), "C:\\m.EDB"), "the newer whole copy is not offered first");
        }));
        yield return ("Crash safety: a window that closed leaves nothing, one that crashed or froze leaves a plain report", () => InFolder(folder =>
        {
            CrashNotes.Open("ETABS", "9.9.9", true, () => ("C:\\Jobs\\Tower.EDB", true));
            Check(CrashNotes.TakeLeft().Count == 0, "an open window was taken for a crashed one");
            CrashNotes.Close();
            Check(CrashNotes.TakeLeft((_, _) => false).Count == 0, "a closed window left a note");

            CrashNotes.Open("ETABS", "9.9.9", true, () => ("C:\\Jobs\\Tower.EDB", true));
            CrashNotes.Doing = CrashNotes.Words("assign_frame_data");
            CrashNotes.Fatal(new System.Reflection.TargetInvocationException(new OutOfMemoryException()), "C:\\copy.cpm");
            var ended = CrashNotes.TakeLeft((_, _) => false);
            Check(ended is [{ } one] && one.Engine && !one.Outside && one.Copy == "C:\\copy.cpm", "the crash was not found");
            var says = ended[0].Says;
            Check(says.Contains("closed by itself") && says.Contains("ran out of memory") && says.Contains("working on \"assign frame data\""), "the report does not say why: " + says);
            var text = File.ReadAllText(ended[0].File);
            foreach (var part in new[] { "What happened", "Your model", "Tower.EDB", "C:\\copy.cpm", "What to do", "For whoever fixes it", "OutOfMemoryException", "9.9.9" })
                Check(text.Contains(part), "the report lacks " + part);
            Check(text.IndexOf("OutOfMemoryException", StringComparison.Ordinal) > text.IndexOf("For whoever fixes it", StringComparison.Ordinal), "the technical text is not last");

            CrashNotes.Open("SAP2000", "9.9.9", true, null); CrashNotes.Doing = ""; CrashNotes.Frozen("");
            Check(CrashNotes.TakeLeft((_, _) => false)[0].Says.Contains("stopped answering"), "a freeze is not said");
            CrashNotes.Open("SAFE", "9.9.9", true, null); CrashNotes.Frozen(""); CrashNotes.Answered();
            Check(CrashNotes.TakeLeft((_, _) => false)[0] is { Outside: true } o && o.Says.Contains("ended from outside"), "a window that answered again is still called frozen");
            Check(CrashNotes.Reports().Count >= 1, "the reports are not kept");
        }));
        yield return ("Crash safety: the Engine leaves its note too, though it counts as a start with no CSI program", () =>
        {
            // On a PC the first run of the crash test found none (2026-12-31): "demo" is true for the Engine as well.
            var start = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Program.cs"));
            Check(start.Contains("if (!args.Contains(\"--demo\")) CsiProMax.Host.CrashNotes.Open("), "the Engine's window leaves no note when it crashes");
        });
    }
}
