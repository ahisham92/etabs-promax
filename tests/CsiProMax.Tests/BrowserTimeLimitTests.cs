using System.Diagnostics;

/// <summary>The field test's headless browser keeps to its time limit even when it leaves a child process holding its
/// output open (Ehab's SAP2000 24 field test, 2026-12-15: the Modeler step "without the AI" hung for over 25 minutes with a
/// 600 s limit until the headless Edge was stopped by hand). A stand-in browser writes its page, starts a child that keeps
/// the output open for 60 s, and ends.</summary>
static class BrowserTimeLimitTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        if (OperatingSystem.IsWindows()) yield break; // the stand-in is a shell script
        yield return ("browser time limit: a browser that leaves a child holding its output is read without waiting for the child", () =>
        {
            var folder = Directory.CreateTempSubdirectory("cpm-browser-").FullName;
            var script = Path.Combine(folder, "browser.sh");
            File.WriteAllText(script, "#!/bin/sh\necho '<html>page</html>'\nsleep 60 &\nexit 0\n");
            File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            try
            {
                var clock = Stopwatch.StartNew();
                var (output, _) = CsiProMax.Assistant.ViewerCheck.Browse(script, Path.Combine(folder, "profile"), 20, "--dump-dom", "about:blank");
                Check(clock.Elapsed.TotalSeconds < 30, $"the call took {clock.Elapsed.TotalSeconds:0} s with a 20 s limit");
                Check(output?.Contains("<html>page</html>") == true, "the page the browser wrote is lost: " + output);
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });
    }
}
