using System.IO;
using System.Windows.Threading;
using CsiProMax.Assistant.Etabs;

namespace CsiProMax.Host;

/// <summary>
/// CsiProMax.dll --modeler --crash-test KIND: the Engine fails on purpose shortly after its window opens, so what it does
/// and leaves behind can be checked on a real Windows (Ahmed 2026-12-31: "crash backup"). tools/check-crashes.ps1 starts it
/// once for each kind and reads the files; the CI does so on every pull request. The idea of an app that crashes on
/// demand is from Cobalt, by Joey (cubicrootofi).
/// It works in the folder CPM_CRASH_TEST_FOLDER names, never in the user's own Recovery folder, and starts beside an
/// open Engine without touching it. The model is a small one with an unsaved change. Kinds:
///   none      nothing fails; the window closes after a few seconds
///   freeze    the window does not answer for nine seconds, then goes on
///   page      the view's drawing process ends; the view is loaded again
///   hang      the window never answers again (the script ends it)
///   error     an error on another thread closes the window
///   window    an error on the window's own thread (a button, a timer): it is noted and the window goes on
///   native    the process ends at once, as a crash in a driver does
///   offer     the start after a crash: says what it would show the user, opens the copy, and closes
/// </summary>
internal static class CrashTest
{
    internal const string Title = "Changed before the crash test";
    internal static readonly string[] Kinds = ["none", "freeze", "page", "hang", "error", "window", "native", "offer"];

    /// <summary>The kind asked for, "" in every normal start.</summary>
    internal static string Kind { get; private set; } = "";
    internal static bool On => Kind.Length > 0;
    private static string _folder = "";

    /// <summary>Reads the command line; false when the kind or the folder is not one it can work with.</summary>
    internal static bool Read(string[] args, string? folder)
    {
        var at = Array.IndexOf(args, "--crash-test");
        if (at < 0) return true;
        if (at + 1 >= args.Length || !Kinds.Contains(args[at + 1]) || string.IsNullOrWhiteSpace(folder)) return false;
        Kind = args[at + 1];
        CrashNotes.FolderOverride = _folder = folder;
        Directory.CreateDirectory(folder);
        return true;
    }

    /// <summary>A line of what happened, for the script (crash-test.txt). A box that would wait for a click is said here too.</summary>
    internal static void Say(string line)
    {
        if (!On) return;
        lock (Kinds) File.AppendAllText(Path.Combine(_folder, "crash-test.txt"), line.Replace("\r", "").Replace('\n', ' ') + "\n");
    }

    /// <summary>The model the test starts with: never saved, with a change in it.</summary>
    internal static OfflineEtabs Model()
    {
        var link = new OfflineEtabs();
        if (Kind == "offer") { link.ChooseProgram = true; return link; } // as an Engine started with no file (Program.OpenModeler)
        var model = link.Model;
        model.Title = Title;
        link.Recover(model, "");
        return link;
    }

    /// <summary>Called once the window is drawn. The view gets a moment first, as a crash while starting is another matter.</summary>
    internal static void Start(System.Windows.Window window, OfflineEtabs? model)
    {
        if (!On || model is null) return;
        var wait = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Kind == "page" ? 1 : 3) };
        var tries = 0;
        wait.Tick += (_, _) =>
        {
            if (Kind == "page" && WebPane.PagesLoaded == 0 && ++tries < 45) return; // the view has to be there to fail
            wait.Stop();
            Say("starting " + Kind);
            Fail(window, model);
        };
        wait.Start();
    }

    private static void Fail(System.Windows.Window window, OfflineEtabs model)
    {
        switch (Kind)
        {
            case "freeze":
                Thread.Sleep(TimeSpan.FromSeconds(9));
                After(4, () => { Say("answers again"); window.Close(); });
                break;
            case "hang":
                Thread.Sleep(Timeout.Infinite);
                break;
            case "error":
                new Thread(() => throw new InvalidOperationException("Crash test: an error on another thread.")) { IsBackground = true }.Start();
                break;
            case "window":
                window.Dispatcher.BeginInvoke(new Action(() => throw new InvalidOperationException("Crash test: an error on the window's thread.")));
                After(4, () => { Say("goes on after the error"); window.Close(); });
                break;
            case "native":
                AutoSave.Save(model); // nothing of ours runs in such a crash: the copy is the last autosaved one
                Environment.FailFast("Crash test: the process ends at once, as a crash in a driver does.");
                break;
            case "page":
                var before = WebPane.PagesLoaded;
                Say("page loads before: " + before);
                if (!WebPane.CrashLatest()) Say("no page to crash");
                var looks = 0;
                var look = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                look.Tick += (_, _) =>
                {
                    if (WebPane.PagesLoaded == before && ++looks < 40) return;
                    look.Stop();
                    Say(WebPane.PagesLoaded > before ? "page loaded again" : "page not loaded again");
                    window.Close();
                };
                look.Start();
                break;
            default: // none, offer
                Say("model: " + model.Model.Title + (model.Unsaved ? " (unsaved)" : ""));
                window.Close();
                break;
        }
    }

    private static void After(int seconds, Action then)
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
        timer.Tick += (_, _) => { timer.Stop(); then(); };
        timer.Start();
    }
}
