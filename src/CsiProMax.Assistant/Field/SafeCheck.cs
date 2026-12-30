using System.Diagnostics;
using CsiProMax.Assistant.Etabs;

namespace CsiProMax.Assistant;

/// <summary>
/// Help > "Run the results check for SAFE": the one check of what CSI ProMax shows after a Run of a SAFE model, analysis
/// and design, for a colleague with SAFE (docs/SAFE-ONE-CHECK.md). It used to be a PowerShell line to paste; Ahmed,
/// 2026-12-30: "Why should they paste this, not update as we do always". The script and its files are inside this program,
/// so it comes with the normal update and nothing is downloaded for it. They are written to one folder, and the script
/// runs in a PowerShell window of its own, because it asks the person to import a few files by hand and shows where it is.
/// The script starts and closes a SAFE of its own; this class only starts it.
/// </summary>
public static class SafeCheck
{
    public const string Script = "check-safe-results.ps1";

    /// <summary>What the check needs beside it: each is a resource of this program, named "CsiProMax.safe-check." and the file's name.</summary>
    public static readonly string[] Files = [Script, "safe-solved-models.zip", "safe-run-files.zip", "safe-design-files.zip", "safe-forms-files.zip", "safe-rename-files.zip"];

    /// <summary>The zip to send back, in Downloads, where the script leaves it.</summary>
    public const string Answer = "CSI ProMax SAFE check.zip";

    private static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CsiProMax", "SAFE check");

    private static Process? _window;

    /// <summary>True while the check's window, started from here, is open.</summary>
    public static bool IsRunning
    {
        get
        {
            try { return _window is { HasExited: false }; }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
        }
    }

    /// <summary>Writes the script and its files to <paramref name="folder"/>, over those of an earlier version; gives the script's path.</summary>
    internal static string Write(string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (var file in Files)
        {
            using var from = typeof(SafeCheck).Assembly.GetManifestResourceStream("CsiProMax.safe-check." + file)
                ?? throw new InvalidOperationException($"This version of CSI ProMax does not hold {file}.");
            using var to = File.Create(Path.Combine(folder, file));
            from.CopyTo(to);
        }
        return Path.Combine(folder, Script);
    }

    /// <summary>Windows PowerShell 5.1 in a window that stays open; the script goes on in PowerShell 7 by itself for a SAFE on .NET 8.</summary>
    internal static ProcessStartInfo Command(string script, string safeFolder)
    {
        var powershell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
        // UseShellExecute false, for the variable; the window (this program) has no console, so PowerShell gets one of its own.
        var info = new ProcessStartInfo(File.Exists(powershell) ? powershell : "powershell.exe") { UseShellExecute = false, CreateNoWindow = false, WorkingDirectory = Path.GetDirectoryName(script)! };
        foreach (var arg in new[] { "-NoProfile", "-NoExit", "-ExecutionPolicy", "Bypass", "-File", script }) info.ArgumentList.Add(arg);
        info.Environment["CPM_SAFE_FOLDER"] = safeFolder;
        return info;
    }

    /// <summary>Starts the check with the SAFE that is open, else the one installed. Null when it started, else why it did not.</summary>
    public static string? Start()
    {
        if (IsRunning) return "The results check is already open, in a PowerShell window of its own. If it says done, close that window and start again.";
        try
        {
            var api = EtabsApi.FindApiFile(CsiProgram.Safe);
            if (!File.Exists(api)) return $"SAFE was not found on this PC ({api}).";
            _window = Process.Start(Command(Write(Folder), Path.GetDirectoryName(api)!));
            return _window is null ? "Windows did not start PowerShell." : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return $"The results check could not be started: {ex.Message}";
        }
    }
}
