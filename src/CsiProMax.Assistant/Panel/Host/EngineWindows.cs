using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using CsiProMax.Assistant;

namespace CsiProMax.Host;

/// <summary>
/// The Engine windows open on this PC (Ahmed 2027-01-02: "even if I need to open 100 windows I can do so"). Until 0.5.3
/// there was one Engine per PC. Now every start is a window of its own with its own model, and needs no CSI program.
/// Each window keeps a small file beside errors.txt (CsiProMax.modeler-PID.pid): who it is, and the model file it has
/// open. So a model that is open already comes forward instead of opening twice, and a save never writes over a file
/// another window has open. A file left by a window that is gone counts for nothing and is removed.
/// </summary>
internal static class EngineWindows
{
    /// <summary>The name of the one Engine window up to 0.5.3, which may still be open beside newer ones.</summary>
    internal const string OldName = "CsiProMax.modeler";

    /// <summary>Tests point it at a folder of their own.</summary>
    internal static string? FolderOverride { get; set; }
    private static string Folder => FolderOverride ?? Path.GetDirectoryName(Assistant.Program.NoteFile)!;

    internal static string NameOf(int pid) => OldName + "-" + pid.ToString(System.Globalization.CultureInfo.InvariantCulture);
    private static string FileOf(string name) => Path.Combine(Folder, name + ".pid");

    /// <summary>A window: its process, its name, and the model file it has open ("" when none).</summary>
    internal sealed record Window(int Pid, string Name, string File);

    private static readonly object Gate = new();
    private static string? _said;

    /// <summary>The file this window was started for, until its page has opened it: it counts as open from the first moment.</summary>
    internal static string Opening { get; set; } = "";

    /// <summary>One start at a time looks for the windows and adds itself, so two quick double-clicks on a file don't open it twice.</summary>
    internal static Held Turn(string what = "windows", TimeSpan? wait = null) => new("CsiProMax.engine-" + what, wait ?? TimeSpan.FromSeconds(20));

    /// <summary>Something one CSI ProMax process does at a time on this PC. Let go on the thread that took it.</summary>
    internal sealed class Held : IDisposable
    {
        private readonly Mutex _one;
        private bool _mine;
        /// <summary>False when the one before did not let go in the time given.</summary>
        internal bool Got => _mine;
        internal Held(string name, TimeSpan wait)
        {
            _one = new Mutex(false, name);
            try { _mine = _one.WaitOne(wait); }
            catch (AbandonedMutexException) { _mine = true; } // its holder ended without letting go
        }
        public void Dispose() { if (_mine) { _mine = false; _one.ReleaseMutex(); } _one.Dispose(); }
    }

    /// <summary>Writes that this window is open, with this file. Only when something changed.</summary>
    internal static void Say(string? file)
    {
        file = file is { Length: > 0 } ? file : Opening;
        lock (Gate)
        {
            if (_said == file || Assistant.Program.Holder.Started(Environment.ProcessId) is not { } started) return;
            try
            {
                Directory.CreateDirectory(Folder);
                var at = FileOf(NameOf(Environment.ProcessId));
                File.WriteAllText(at + ".tmp", Assistant.Program.Holder.Line(Environment.ProcessId, started) + "\n" + file);
                File.Move(at + ".tmp", at, overwrite: true);
                _said = file;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>This window closed.</summary>
    internal static void Gone()
    {
        lock (Gate) { _said = null; try { File.Delete(FileOf(NameOf(Environment.ProcessId))); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }
    }

    /// <summary>True when the process is still the one that started then (Windows gives a number to another program later).</summary>
    internal static bool Alive(int pid, long utcTicks) => Assistant.Program.Holder.Started(pid) is { } at && Math.Abs(at.ToUniversalTime().Ticks - utcTicks) < 2 * TimeSpan.TicksPerSecond;

    /// <summary>The other Engine windows open now.</summary>
    internal static List<Window> Others(Func<int, long, bool>? alive = null)
    {
        alive ??= Alive;
        var open = new List<Window>();
        string[] files;
        try { files = Directory.Exists(Folder) ? Directory.GetFiles(Folder, OldName + "*.pid") : []; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return open; }
        foreach (var at in files)
            try
            {
                var name = Path.GetFileNameWithoutExtension(at);
                if (name != OldName && !int.TryParse(name.AsSpan(OldName.Length + 1), out _)) continue; // the crash test's window is not one to go to
                var lines = File.ReadAllText(at).Split('\n', 2);
                if (Assistant.Program.Holder.Parse(lines[0]) is not { } held) continue;
                if (held.Pid == Environment.ProcessId) continue;
                if (!alive(held.Pid, held.Ticks)) { File.Delete(at); continue; }
                open.Add(new(held.Pid, name, lines.Length > 1 ? lines[1].Trim() : CrashNotes.ModelOf(held.Pid)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return open;
    }

    /// <summary>The other Engine window that has this model file open, or null.</summary>
    internal static Window? HeldBy(string? file, Func<int, long, bool>? alive = null)
    {
        if (Whole(file) is not { } path) return null;
        return Others(alive).FirstOrDefault(w => Whole(w.File) is { } has && Same(has, path));
    }

    /// <summary>The same model: the same file, or the Engine's own file and the text file it writes beside each other at every save.</summary>
    internal static bool Same(string a, string b) =>
        string.Equals(a, b, StringComparison.OrdinalIgnoreCase) || Pair(a) && Pair(b) && string.Equals(Path.ChangeExtension(a, null), Path.ChangeExtension(b, null), StringComparison.OrdinalIgnoreCase);

    private static bool Pair(string f) => Path.GetExtension(f).ToLowerInvariant() is ".cpm" or ".cpme" or ".cpms" or ".cpmf" or ".e2k" or ".s2k" or ".f2k";

    private static string? Whole(string? file)
    {
        try { return string.IsNullOrWhiteSpace(file) ? null : Path.GetFullPath(file); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return null; }
    }

    /// <summary>Why a save must not go to this file: another window has it open. Null when none has.</summary>
    internal static string? SaveRefused(string file) => HeldBy(file) is null ? null
        : $"{Path.GetFileName(file)} is open in another CSI ProMax Engine window, so this model was not saved over it. Give it another name, or close that window's model first.";

    /// <summary>Brings another Engine window forward. False when it does not answer within 8 seconds (busy with a long step).</summary>
    internal static bool Surface(Window window)
    {
        if (!OperatingSystem.IsWindows()) return false;
        try { AllowSetForegroundWindow(window.Pid); } catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException) { }
        var until = DateTime.UtcNow.AddSeconds(8);
        while (true)
        {
            // A window that is only starting has no event yet.
            if (EventWaitHandle.TryOpenExisting(window.Name + ".show", out var show) && EventWaitHandle.TryOpenExisting(window.Name + ".shown", out var shown))
                using (show) using (shown)
                {
                    shown.Reset();
                    show.Set();
                    var left = until - DateTime.UtcNow;
                    return shown.WaitOne(left > TimeSpan.Zero ? left : TimeSpan.Zero);
                }
            if (DateTime.UtcNow >= until) return false;
            Thread.Sleep(200);
        }
    }

    internal const string NotAnswering = "It is open in another CSI ProMax Engine window, which is not answering yet (it may be starting, or busy with a long step). Look for it in the taskbar.";

    /// <summary>Starts another Engine window of this same version, with these arguments after --modeler.</summary>
    internal static void Start(params string[] more)
    {
        var dotnet = Environment.ProcessPath ?? throw new InvalidOperationException("This program's own path is not known.");
        var info = new ProcessStartInfo(dotnet) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = AppContext.BaseDirectory };
        info.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "CsiProMax.dll"));
        info.ArgumentList.Add("--modeler");
        foreach (var a in more) info.ArgumentList.Add(a);
        Process.Start(info)?.Dispose();
    }

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);
}
