using System.Diagnostics;
using CsiProMax.Assistant.Etabs;

namespace CsiProMax.Host;

/// <summary>
/// Where the floating CSI ProMax window goes when the CSI program it works beside is closed (Ahmed, 2026-11-26: "to be
/// smooth not depending from where it started"): to another ETABS, SAFE or SAP2000 window that is open, never a test's
/// scratch copy or a program with its own CSI ProMax window, by starting again beside it in the same place.
///
/// It no longer follows the window in front while its own program is open (Ahmed, 2026-12-17: with SAP2000 and
/// CSI ProMax open, opening ETABS restarted CSI ProMax; "we need things to be more smoothly"). A program opened or
/// brought to the front leaves the window, and the chat or job in it, where it is; that program's Tools menu opens
/// a CSI ProMax window of its own.
/// </summary>
internal static class ProgramFollow
{
    /// <summary>A program window: its process, and the title of that process's main window.</summary>
    internal sealed record Front(int Pid, string ProcessName, string Title);

    /// <summary>
    /// The CSI program a window belongs to, when this window may go there: another window than the one it works
    /// beside (another program when it works beside none in particular), and not a field test's scratch copy.
    /// </summary>
    internal static CsiProgram? Followable(Front front, int? currentPid, CsiProgram current)
    {
        if (front.Pid == currentPid) return null;
        if (CsiProMax.Assistant.ScratchProgram.IsOwnCopy(front.Title)) return null;
        var program = CsiProgram.All.FirstOrDefault(p => p.Ready && string.Equals(p.ProcessName, front.ProcessName, StringComparison.OrdinalIgnoreCase));
        if (program is null) return null;
        return currentPid is null && program.Key == current.Key ? null : program;
    }

    /// <summary>The start arguments for the same window beside another program window.</summary>
    internal static string[] Args(string[] args, int pid, CsiProgram program)
    {
        var next = new List<string>();
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] is "--etabs-pid" or "--program") { i++; continue; }
            next.Add(args[i]);
        }
        next.AddRange(["--etabs-pid", pid.ToString(System.Globalization.CultureInfo.InvariantCulture), "--program", program.Key]);
        return [.. next];
    }

    /// <summary>The name a CSI ProMax window holds for the program window it works beside (Program.Main).</summary>
    internal static string WindowName(int pid) => "CsiProMax." + pid.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>True when a CSI ProMax window is already open for this program window: it is left to that one.</summary>
    internal static bool HasWindow(int pid)
    {
        if (!OperatingSystem.IsWindows()) return false;
        try { if (Mutex.TryOpenExisting(WindowName(pid), out var held)) { held.Dispose(); return true; } }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { return true; }
        return false;
    }

    /// <summary>
    /// Another CSI program window that is open, for when the one this window worked beside is closed: one with a main
    /// window, that is not a test's scratch copy and has no CSI ProMax window of its own. Null when there is none.
    /// </summary>
    internal static (int Pid, CsiProgram Program)? Another(int gonePid)
    {
        foreach (var program in CsiProgram.All.Where(p => p.Ready))
        {
            Process[] running;
            try { running = Process.GetProcessesByName(program.ProcessName); }
            catch (InvalidOperationException) { continue; }
            try
            {
                foreach (var process in running)
                {
                    try
                    {
                        if (process.Id == gonePid || process.HasExited || process.MainWindowHandle == IntPtr.Zero || string.IsNullOrWhiteSpace(process.MainWindowTitle)) continue;
                        if (Followable(new Front(process.Id, process.ProcessName, process.MainWindowTitle ?? ""), gonePid, program) is null) continue;
                        if (HasWindow(process.Id)) continue;
                        return (process.Id, program);
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { /* it is closing */ }
                }
            }
            finally { foreach (var process in running) process.Dispose(); }
        }
        return null;
    }

}
