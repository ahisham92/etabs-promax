using System.IO;
using CsiProMax.Assistant.Etabs;

namespace CsiProMax.Host;

/// <summary>
/// Which model is open in the attached ETABS. ETABS's API has no event for it, so the model's file is read every few
/// seconds on a background thread (never the window's own), and a change is told on the window's thread. Each model
/// keeps its own chats, as in Sketch ProMax.
/// </summary>
internal static class ModelWatch
{
    internal sealed record Model(string Path, string Title);

    private static Timer? _timer;
    private static ICsiLink? _link;
    private static int _busy;

    /// <summary>The model open now; null before ETABS answered once.</summary>
    public static Model? Current { get; private set; }

    /// <summary>The program's version as it last said it ("26.3.0"), "" before it answered: read again and again, since a busy start answers nothing.</summary>
    public static string Version { get; private set; } = "";

    /// <summary>True when the last change looked like Save As: a model with no file got one, and nothing else changed.</summary>
    public static bool SavedAs { get; private set; }

    /// <summary>Why ETABS didn't answer the last time; null when it did.</summary>
    public static string? Problem { get; private set; }

    /// <summary>Raised on the window's thread with the model's file ("" when never saved) and its title.</summary>
    public static event Action<string, string>? Changed;

    public static void Start(ICsiLink link)
    {
        _link = link;
        Read();
        _timer = new Timer(_ => Read(), null, 3000, 3000);
    }

    public static void Stop()
    {
        _timer?.Dispose();
        _timer = null;
    }

    /// <summary>The title ETABS shows for a model file: its name without the extension, or "Untitled".</summary>
    internal static string TitleOf(string path)
    {
        try { return string.IsNullOrWhiteSpace(path) ? "Untitled" : System.IO.Path.GetFileNameWithoutExtension(path.Trim()); }
        catch (ArgumentException) { return "Untitled"; }
    }

    /// <summary>
    /// The model's file, "" for one never saved. SAP2000 and ETABS name a blank model "(Untitled)", often with a folder:
    /// taken as a file, two blank windows were one model and shared one chat (Ahmed 2026-12-22, a chat for each window).
    /// </summary>
    internal static string SavedFile(string? file)
    {
        var path = (file ?? "").Trim();
        var name = path[(path.LastIndexOfAny(['\\', '/']) + 1)..];
        var dot = name.LastIndexOf('.');
        if (dot > 0) name = name[..dot];
        return name.Equals("(Untitled)", StringComparison.OrdinalIgnoreCase) ? "" : path;
    }

    /// <summary>
    /// The title of the model open now, looked at again when it is not <paramref name="expected"/>: a model just opened or
    /// saved under another name is seen by the regular look only seconds later. Null when no model is known.
    /// </summary>
    internal static async Task<string?> TitleNow(string expected, CancellationToken ct)
    {
        for (var look = 0; look < 2 && !Same(Current?.Title, expected); look++)
        {
            if (look > 0) await Task.Delay(1000, ct).ConfigureAwait(false); // the regular look was at it
            // Never waited for long: a program at work answers when it is done.
            await Task.WhenAny(Task.Run(Read, ct), Task.Delay(3000, ct)).ConfigureAwait(false);
        }
        return Current?.Title;
    }

    internal static bool Same(string? a, string? b) => a is not null && b is not null && string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    internal static void Read()
    {
        if (_link is not { } link || Interlocked.Exchange(ref _busy, 1) == 1) return;
        // A program busy with a run, a design or a long command is not asked anything: the next look comes in 3 s.
        if (CsiProMax.App.EtabsPid is { } pid && OperatingSystem.IsWindows() && !CsiProMax.Assistant.Packs.PackWatcher.Responding(pid))
        {
            Volatile.Write(ref _busy, 0);
            return;
        }
        try
        {
            var info = link.Info();
            if (!string.IsNullOrWhiteSpace(info.Version)) Version = info.Version;
            var file = SavedFile(info.File);
            Problem = null;
            var next = new Model(file, TitleOf(file));
            var was = Current;
            // What is selected in ETABS, for the chat's model note; not while a tool is working in ETABS.
            if (!CsiProMax.App.ETABSWorking)
                try { ETABS.ChatModelWatch.SelectionRead(Chat.ChatPane.ModelKey(next.Path, next.Title), link.Selected()); }
                catch (Exception ex) when (ex is EtabsException or InvalidOperationException) { }
            if (was is not null && string.Equals(was.Path, next.Path, StringComparison.OrdinalIgnoreCase)) return;
            SavedAs = was is { Path.Length: 0 } && next.Path.Length > 0;
            Current = next;
            var ui = CsiProMax.App.Ui;
            if (ui is null) Changed?.Invoke(next.Path, next.Title);
            else ui.BeginInvoke(() => Changed?.Invoke(next.Path, next.Title));
        }
        catch (Exception ex) when (ex is EtabsException or InvalidOperationException or IOException)
        {
            Problem = ex.Message;
        }
        finally { Volatile.Write(ref _busy, 0); }
    }
}
