using System.Diagnostics;

namespace CsiProMax.Assistant;

/// <summary>
/// One Windows PowerShell command run with no window, whose output is given back within a time limit, or "" when it
/// did not end in time (the process is then ended). A colleague's SAFE field test, 2026-12-05 (Ahmed 18:25 Cairo,
/// photo): the window sat at "Starting, Step 0" for 202 minutes. Before its first step the test asks Windows'
/// process list (Get-CimInstance Win32_Process) for copies an earlier run left open, and read PowerShell's output to
/// its end before the 15-second wait, so a process list that never answers (WMI stuck on that PC) held the test for
/// ever. The limit now covers the read too.
/// </summary>
internal static class HiddenPowerShell
{
    public static string Output(string command, TimeSpan limit)
    {
        if (!OperatingSystem.IsWindows()) return "";
        try
        {
            var info = new ProcessStartInfo("powershell.exe")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardInput = true,
            };
            foreach (var a in new[] { "-NoProfile", "-NonInteractive", "-Command", command }) info.ArgumentList.Add(a);
            using var ps = Process.Start(info);
            if (ps is null) return "";
            try { ps.StandardInput.Close(); } catch (IOException) { /* nothing waits on input */ }
            var read = ps.StandardOutput.ReadToEndAsync();
            if (!ps.WaitForExit((int)limit.TotalMilliseconds) || !read.Wait(TimeSpan.FromSeconds(5)))
            {
                try { ps.Kill(entireProcessTree: true); } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
                return "";
            }
            return read.Result;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException or AggregateException) { return ""; }
    }
}
