using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace CsiProMax.Assistant.Etabs;

/// <summary>
/// A form open in the engineer's program (Frame Properties, a load case, a message) while CSI ProMax is about to open another model
/// or start a new one there. The API takes the call all the same, and the form is left working on a model that is gone: ETABS 23.2
/// ended with "abnormal condition" when a script opened a model behind its Frame Properties form (PC session, 2026-12-23).
/// So the form is looked for first and the engineer is asked to close it. Nothing is pressed or closed here.
/// </summary>
public static class OpenForms
{
    /// <summary>One top-level window of the program that is shown.</summary>
    public readonly record struct Shown(string Title, bool Enabled);

    private static readonly Regex Opening = new(@"\b(File\s*\.\s*(OpenFile|New[A-Za-z0-9]*|ImportFile)|InitializeNewModel)\b", RegexOptions.CultureInvariant);

    /// <summary>Whether an API path or a snippet of code opens a model or starts a new one.</summary>
    public static bool OpensModel(string pathOrCode) => Opening.IsMatch(pathOrCode);

    /// <summary>
    /// The title of the form that holds the program, null when there is none. A form that waits for an answer has the program's own
    /// window (its title starts with the program's name) switched off, and is itself on; the front one comes first in the list.
    /// </summary>
    public static string? Pick(IReadOnlyList<Shown> windows, string program)
    {
        bool Main(Shown w) => w.Title.TrimStart().StartsWith(program, StringComparison.OrdinalIgnoreCase);
        // A message box has the program's bare name for its title: it is on while the main window is off, so it is a form too.
        if (!windows.Any(w => Main(w) && !w.Enabled)) return null;
        return windows.Where(w => w.Enabled && w.Title.Trim().Length > 0).Select(w => w.Title.Trim()).FirstOrDefault();
    }

    /// <summary>Stops, with what to do, when a form is open in the program's window.</summary>
    public static void Check(ICsiLink link, string what)
    {
        if (link.OpenForm() is not { } form) return;
        var name = link.Program.Name;
        throw new EtabsException($"{name} has a form open ('{form}'), so CSI ProMax did not {what}: {name} can close down when its model changes behind an open form. " +
            $"Nothing was changed. Close the form in {name}, then try again.");
    }

    /// <summary>The form open in this process's window (Windows only; null anywhere else).</summary>
    public static string? Of(int processId, string program)
    {
        if (!OperatingSystem.IsWindows() || processId == 0) return null;
        var shown = new List<Shown>();
        EnumWindows((window, _) =>
        {
            GetWindowThreadProcessId(window, out var owner);
            if (owner != (uint)processId || !IsWindowVisible(window)) return true;
            var text = new StringBuilder(300);
            // The title Windows keeps: no message goes to the program's own thread, which may be busy.
            if (InternalGetWindowText(window, text, text.Capacity) > 0) shown.Add(new Shown(text.ToString(), IsWindowEnabled(window)));
            return true;
        }, IntPtr.Zero);
        return Pick(shown, program);
    }

    private delegate bool Each(IntPtr window, IntPtr data);
    [DllImport("user32.dll")] private static extern bool EnumWindows(Each each, IntPtr data);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int InternalGetWindowText(IntPtr window, StringBuilder text, int max);
}
