using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;

namespace CsiProMax.Host;

/// <summary>
/// Crash reports in plain words (Ahmed 2026-12-31). While a CSI ProMax window is open a small file says so
/// (Recovery\open-PID.json). A window that closes takes it away. One left behind by a window that is gone means that the
/// window crashed, froze and was closed, or was ended from outside: the next start writes a report anyone can read
/// (Recovery\Crash reports), with what happened, what it was doing, where the copy of the model is and what to do now.
/// The technical text comes last, for whoever fixes it. The model's name is in the report because it stays on this PC.
/// </summary>
internal static class CrashNotes
{
    internal const int MostReports = 20;

    /// <summary>Tests point it at a folder of their own.</summary>
    internal static string? FolderOverride { get; set; }

    internal static string Folder => FolderOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CsiProMax", "Recovery");
    internal static string ReportsFolder => Path.Combine(Folder, "Crash reports");

    internal sealed class Session
    {
        public int Pid { get; set; }
        public long StartTicks { get; set; }
        public bool Engine { get; set; }
        public string Version { get; set; } = "";
        public string Program { get; set; } = "";
        public string Model { get; set; } = "";
        public string Doing { get; set; } = "";
        public DateTime Seen { get; set; }
        public DateTime? FrozenAt { get; set; }
        public DateTime? ErrorAt { get; set; }
        public string Error { get; set; } = "";
        public string Details { get; set; } = "";
        public string Copy { get; set; } = "";
        public bool Unsaved { get; set; }
    }

    /// <summary>How the last window ended: the sentence for the user, the report's file, and the copy of the model.</summary>
    internal sealed record Ended(string Says, string File, string Copy, bool Engine, bool Outside, int Pid = 0);

    private static readonly object Gate = new();
    private static Session? _mine;
    private static Func<(string Model, bool Unsaved)>? _model;
    private static volatile string _doing = "";

    private static string FileOf(int pid) => Path.Combine(Folder, $"open-{pid}.json");

    /// <summary>What the window does now, for the report ("" when nothing). Set around the Engine's edits and runs.</summary>
    internal static string Doing { get => _doing; set => _doing = value ?? ""; }

    /// <summary>A tool's name as words: "assign_frame_data" is "assign frame data".</summary>
    internal static string Words(string? tool) => string.IsNullOrWhiteSpace(tool) ? "changing the model" : $"working on \"{tool.Replace('_', ' ').Trim()}\"";

    internal static void Open(string program, string version, bool engine, Func<(string Model, bool Unsaved)>? model)
    {
        lock (Gate)
        {
            using var me = Process.GetCurrentProcess();
            _model = model;
            _mine = new Session { Pid = me.Id, StartTicks = me.StartTime.Ticks, Program = program, Version = version, Engine = engine };
            Write();
        }
    }

    /// <summary>The model a window has open, as its note says; "" when it has none (how a window of 0.5.3 tells its file).</summary>
    internal static string ModelOf(int pid)
    {
        try { return File.Exists(FileOf(pid)) && JsonSerializer.Deserialize<Session>(File.ReadAllText(FileOf(pid))) is { Engine: true } s && Path.IsPathRooted(s.Model) ? s.Model : ""; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return ""; }
    }

    /// <summary>The window closed as it should: nothing to report.</summary>
    internal static void Close()
    {
        lock (Gate)
        {
            if (_mine is not { } s) return;
            _mine = null; _model = null;
            try { File.Delete(FileOf(s.Pid)); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>True from the window's start to its close: an error in between closed it, one before kept it from opening.</summary>
    internal static bool IsOpen { get { lock (Gate) return _mine is not null; } }

    internal static void Beat() { lock (Gate) Write(); }

    internal static void Frozen(string copy) { lock (Gate) { if (_mine is not { } s) return; s.FrozenAt ??= DateTime.Now; s.Copy = copy; Write(); } }

    internal static void Answered() { lock (Gate) { if (_mine is not { } s) return; s.FrozenAt = null; s.Copy = ""; Write(); } }

    /// <summary>An error is closing the window: written before it is gone.</summary>
    internal static void Fatal(Exception? ex, string copy)
    {
        lock (Gate)
        {
            if (_mine is not { } s) return;
            s.ErrorAt = DateTime.Now; s.Error = Plain(ex); s.Copy = copy;
            var text = ex?.ToString() ?? "";
            s.Details = text.Length > 6000 ? text[..6000] + "..." : text;
            Write();
        }
    }

    private static void Write()
    {
        if (_mine is not { } s) return;
        s.Seen = DateTime.Now; s.Doing = _doing;
        try { if (_model?.Invoke() is { } m) (s.Model, s.Unsaved) = m; } catch (Exception ex) when (ex is not OutOfMemoryException) { }
        try
        {
            Directory.CreateDirectory(Folder);
            var temp = FileOf(s.Pid) + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(s));
            File.Move(temp, FileOf(s.Pid), true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>An error in words an engineer can use; the technical text goes last in the report.</summary>
    internal static string Plain(Exception? ex)
    {
        while (ex is System.Reflection.TargetInvocationException or AggregateException && ex.InnerException is { } inner) ex = inner;
        return ex switch
        {
            null => "an error that left no description",
            OutOfMemoryException or InsufficientMemoryException => "this PC ran out of memory. Close other programs before working on a model this large",
            UnauthorizedAccessException => "Windows did not allow a file to be used (" + ex.Message.TrimEnd('.') + ")",
            FileNotFoundException or DirectoryNotFoundException => "a file it needs was not found (" + ex.Message.TrimEnd('.') + ")",
            IOException => "a file could not be read or written, because the disk is full or another program holds it (" + ex.Message.TrimEnd('.') + ")",
            DllNotFoundException or BadImageFormatException or TypeLoadException or MissingMethodException => "a part of CSI ProMax is missing or damaged. Install it again with the PowerShell line of its README",
            System.Runtime.InteropServices.ExternalException or AccessViolationException => "Windows or the graphics driver reported an error (" + ex.Message.TrimEnd('.') + ")",
            _ => "a fault inside CSI ProMax (" + ex.Message.TrimEnd('.') + ")",
        };
    }

    /// <summary>The windows that ended without closing since the last start, each with its report written. Newest first.</summary>
    internal static List<Ended> TakeLeft(Func<int, long, bool>? alive = null)
    {
        alive ??= Alive;
        var found = new List<(Session S, Ended E)>();
        try
        {
            if (!Directory.Exists(Folder)) return [];
            foreach (var file in Directory.GetFiles(Folder, "open-*.json"))
            {
                Session? s = null;
                try { s = JsonSerializer.Deserialize<Session>(File.ReadAllText(file)); }
                catch (JsonException) { }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
                if (s is not null && alive(s.Pid, s.StartTicks)) continue;
                // Moved first: of two windows starting at once, one writes the report.
                try { var mine = file + "." + Environment.ProcessId; File.Move(file, mine); File.Delete(mine); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
                if (s is not null) found.Add((s, Report(s)));
            }
            Trim();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return [.. found.OrderByDescending(f => f.S.Seen).Select(f => f.E)];
    }

    private static bool Alive(int pid, long ticks)
    {
        try { using var p = Process.GetProcessById(pid); return !p.HasExited && Math.Abs(p.StartTime.Ticks - ticks) < TimeSpan.TicksPerSecond; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return false; }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or NotSupportedException) { return true; } // not ours to say
    }

    private static string At(DateTime t) => t.ToString("HH:mm 'on' d MMM", System.Globalization.CultureInfo.InvariantCulture);

    private static Ended Report(Session s)
    {
        var name = s.Engine ? "CSI ProMax Engine" : "The CSI ProMax window beside " + s.Program;
        var doing = s.Doing.Length > 0 ? " while it was " + s.Doing : "";
        var outside = s.ErrorAt is null && s.FrozenAt is null;
        var says = s.ErrorAt is { } e ? $"{name} closed by itself at {At(e)}{doing}. The reason: {s.Error}."
            : s.FrozenAt is { } f ? $"{name} stopped answering at {At(f)}{doing}, and was closed before it answered again."
            : $"{name} was ended from outside after {At(s.Seen)}: Windows restarted, the PC lost power, it was ended in Task Manager, or a driver stopped it. It left no error.";
        var model = !s.Engine ? $"The model is in {s.Program}, and CSI ProMax does not close it. If {s.Program} closed too, open the model there again."
            : s.Copy.Length > 0 ? "CSI ProMax kept a copy of the model as it was then, and offers it when the Engine opens:\r\n  " + s.Copy
            : s.Unsaved ? "The last automatic backup is offered when the Engine opens."
            : "There were no unsaved changes, so nothing is lost.";
        var text = new StringBuilder()
            .Append("CSI ProMax crash report\r\n\r\nWhat happened\r\n  ").Append(says)
            .Append("\r\n\r\nYour model\r\n  ").Append(s.Model.Length > 0 ? s.Model + "\r\n  " : "").Append(model)
            .Append(s.Engine ? "\r\n  The model's own file was not touched." : "")
            .Append("\r\n\r\nWhat to do\r\n  Open CSI ProMax again and go on. If it happens again at the same step, use Help > Report a bug: this report goes with it.")
            .Append("\r\n\r\nFor whoever fixes it\r\n  CSI ProMax ").Append(s.Version).Append(", ").Append(s.Engine ? "Engine" : s.Program)
            .Append(", last seen ").Append(s.Seen.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)).Append("\r\n")
            .Append(s.Details.Length > 0 ? s.Details : "  No technical text was left.").Append("\r\n").ToString();
        var file = "";
        try
        {
            Directory.CreateDirectory(ReportsFolder);
            file = Path.Combine(ReportsFolder, $"Crash {(s.ErrorAt ?? s.FrozenAt ?? s.Seen):yyyy-MM-dd HHmmss}-{s.Pid}.txt");
            File.WriteAllText(file, text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { file = ""; }
        return new(says, file, s.Copy, s.Engine, outside, s.Pid);
    }

    private static void Trim()
    {
        foreach (var old in Reports().Skip(MostReports))
            try { File.Delete(old); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The crash reports on this PC, newest first (Help > Report a bug takes the newest of the last week along).</summary>
    internal static List<string> Reports()
    {
        try { return Directory.Exists(ReportsFolder) ? [.. Directory.GetFiles(ReportsFolder, "Crash *.txt").OrderByDescending(Path.GetFileName, StringComparer.Ordinal)] : []; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }
}
