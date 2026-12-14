using System.Text.RegularExpressions;
using CsiProMax.Chat;

/// <summary>
/// CSI ProMax can never lock a PC (Ahmed 2026-12-14, after Ehab's PC was locked out): nothing in it signs in to Windows
/// or another machine with a password it keeps, presses keys or moves the mouse, locks the screen, or changes the
/// lock, power or screen-saver settings; and the one check that goes out with the PC's own sign-in on a timer (the
/// autopilot's connection probe) spaces itself out once it keeps failing, so a stale sign-in can't add up to a lockout.
/// </summary>
static class NoLockTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    /// <summary>What may never be in CSI ProMax's code or scripts, and why.</summary>
    static readonly (string Pattern, string Why)[] Never =
    [
        (@"\bLockWorkStation\b", "locks the screen"),
        (@"\bSendInput\b|\bkeybd_event\b|\bmouse_event\b|\bSendKeys\b", "presses keys or moves the mouse"),
        (@"\bLogonUser\w*\b|\bCredUIPrompt\w*\b|\bCredWrite\w*\b|\bWNetAddConnection\w*\b", "signs in to Windows or a share with a password"),
        (@"\bnet\s+use\b|\brunas\b", "signs in to a share or as another user"),
        (@"Get-Credential|-Credential\b|-Password\b|LogonType\s+(Password|S4U)", "keeps or asks for a password"),
        (@"New-PSSession|Enter-PSSession|Invoke-Command|New-CimSession|-ComputerName\b", "signs in to another machine"),
        (@"UseDefaultCredentials\s*=\s*true", "sends the PC's Windows sign-in to a server (the proxy's DefaultProxyCredentials is the only one allowed)"),
        (@"\bSystemParametersInfo\b|\bpowercfg\b|ScreenSaveActive|ScreenSaverIsSecure|InactivityTimeoutSecs|DisableLockWorkstation", "changes the lock, power or screen-saver settings"),
        (@"\bWTSDisconnectSession\b|\bWTSLogoffSession\b|\btsdiscon\b|\blogoff\b|shutdown(\.exe)?\s+/[srlh]", "signs the user out or shuts the PC down"),
    ];

    static IEnumerable<(string Path, string Text)> CodeAndScripts()
    {
        var root = SourceText.Root();
        foreach (var file in SourceText.Files("src")) yield return file;
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
                     .Where(f => Regex.IsMatch(f, @"\.(ps1|psm1|vbs|cmd|bat)$", RegexOptions.IgnoreCase))
                     .Select(f => Path.GetRelativePath(root, f).Replace('\\', '/'))
                     .Where(f => !f.StartsWith("tests/", StringComparison.Ordinal) && !f.StartsWith(".git/", StringComparison.Ordinal)
                                 && !f.Contains("/bin/", StringComparison.Ordinal) && !f.Contains("/obj/", StringComparison.Ordinal))
                     .OrderBy(f => f, StringComparer.Ordinal))
            yield return (file, File.ReadAllText(Path.Combine(root, file)));
    }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("no lock: nothing signs in with a password, presses keys, locks the screen or changes the lock settings", () =>
        {
            var found = new List<string>();
            var files = CodeAndScripts().ToList();
            Check(files.Any(f => f.Path == "install.ps1") && files.Any(f => f.Path == "keep-plugins.ps1") && files.Any(f => f.Path.EndsWith("ScratchProgram.cs", StringComparison.Ordinal)),
                "the scan did not reach the scripts and the field test");
            foreach (var (path, text) in files)
                foreach (var (pattern, why) in Never)
                    foreach (Match m in Regex.Matches(text, pattern, RegexOptions.IgnoreCase))
                        found.Add($"{path}:{text[..m.Index].Count(c => c == '\n') + 1} '{m.Value}' {why}");
            Check(found.Count == 0, "CSI ProMax must never lock a PC: " + string.Join("; ", found));
        });

        yield return ("no lock: the sign-in task runs as the signed-in user, with no password kept", () =>
        {
            var keep = File.ReadAllText(Path.Combine(SourceText.Root(), "keep-plugins.ps1"));
            Check(keep.Contains("-LogonType Interactive"), "keep-plugins.ps1's task is not an interactive (no password) one");
        });

        yield return ("no lock: the connection probe sends the Windows sign-in to the proxy only", () =>
        {
            var probe = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Assistant", "Panel", "Chat", "ConnectionProbe.cs"));
            Check(probe.Contains("UseDefaultCredentials = false"), "the probe sends the PC's sign-in to the chat's service");
            var autopilot = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Assistant", "Panel", "Chat", "ChatPane.Autopilot.cs"));
            Check(autopilot.Contains("if (_probing || !_connection.ProbeNow()) return;"), "the autopilot probes on every tick, however often it failed");
        });

        yield return ("no lock: failing connection probes space out to one every 10 minutes", () =>
        {
            var watch = new ConnectionWatch();
            watch.Record(true, true); // seen working once
            var probes = 0;
            for (var tick = 0; tick < 120; tick++) // one hour of 30 s ticks, everything down
                if (watch.ProbeNow()) { probes++; watch.Record(false, false); }
            Check(probes <= 10, $"{probes} failed probes in an hour");
            Check(probes >= 5, $"only {probes} probes in an hour: the run would not notice the connection is back");
            // The pause still comes after two failed probes in a row (a minute), as before.
            var again = new ConnectionWatch();
            again.Record(true, null);
            Check(again.ProbeNow() && again.Record(false, null) == "" && again.ProbeNow() && again.Record(false, null) == "pause", "the run no longer pauses after two failed probes");
            // Back to every tick once a probe works.
            again.Record(true, null);
            Check(again.ProbeNow() && again.ProbeNow(), "the probes stay spaced out after the connection came back");
            Check(ConnectionWatch.TicksToWait(1) == 0 && ConnectionWatch.TicksToWait(2) == 1 && ConnectionWatch.TicksToWait(3) == 3
                  && ConnectionWatch.TicksToWait(30) == ConnectionWatch.MostTicksBetween - 1, "the spacing is not 1, 3, 7 ... 19 ticks");
        });
    }
}
