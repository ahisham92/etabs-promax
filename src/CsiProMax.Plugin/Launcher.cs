using System.Diagnostics;

namespace CsiProMaxPlugin;

/// <summary>Starts the assistant (CsiProMax.dll, beside this file) with the PC's .NET 8: the one this CSI program runs on when it has one.</summary>
internal static class Launcher
{
    internal static bool Windows => Path.DirectorySeparatorChar == '\\';

    public static void Start() => Start(Path.GetDirectoryName(typeof(Launcher).Assembly.Location) ?? "");

    /// <param name="pluginFolder">Where the installed plug-in lies (a newer copy of the plug-in is loaded from memory and has no folder of its own).</param>
    public static void Start(string pluginFolder)
    {
        using var me = Process.GetCurrentProcess();
        Process.Start(StartInfo(
            pluginFolder,
            Path.GetDirectoryName(typeof(object).Assembly.Location) ?? "", me.Id, me.ProcessName, appFolder: NewestApp(pluginFolder, Newest.Versions)))?.Dispose();
    }

    /// <summary>
    /// Where dotnet may be, best first: three folders up from the running .NET's own folder (a CSI program that runs
    /// on .NET 8, such as ETABS 23), then DOTNET_ROOT, Program Files, and the per-user installs. An older CSI program
    /// runs on .NET Framework and has no dotnet of its own, so the PC's .NET 8 is looked for.
    /// </summary>
    internal static IEnumerable<string> DotnetFolders(string runtimeFolder)
    {
        if (runtimeFolder.IndexOf("Microsoft.NETCore.App", StringComparison.OrdinalIgnoreCase) >= 0)
            yield return Path.GetFullPath(Path.Combine(runtimeFolder, "..", "..", ".."));
        foreach (var name in new[] { "DOTNET_ROOT", "ProgramW6432", "ProgramFiles", "LOCALAPPDATA", "USERPROFILE" })
        {
            var value = Environment.GetEnvironmentVariable(name);
            if (string.IsNullOrEmpty(value)) continue;
            yield return name switch
            {
                "DOTNET_ROOT" => value,
                "LOCALAPPDATA" => Path.Combine(value, "Microsoft", "dotnet"),
                "USERPROFILE" => Path.Combine(value, ".dotnet"),
                _ => Path.Combine(value, "dotnet"),
            };
        }
    }

    /// <summary>
    /// The folder of the newest complete downloaded version above the installed one, or null. The window is started
    /// from there at once: the installed copy is the one first installed and can be very old (0.4.7 on a PC whose
    /// updates had reached 0.4.40, 2026-11-26), and its own hand-over to a newer version is as old as it is.
    /// </summary>
    internal static string? NewestApp(string pluginFolder, string versionsFolder)
    {
        var installed = new Version(0, 0, 0);
        try
        {
            if (System.Reflection.AssemblyName.GetAssemblyName(Path.Combine(pluginFolder, "CsiProMax.dll")).Version is { } v)
                installed = new Version(v.Major, v.Minor, Math.Max(v.Build, 0));
        }
        catch (Exception) { /* not readable: any complete downloaded version is newer than nothing */ }
        return Newest.Find(versionsFolder, installed, "CsiProMax.dll") is { } pick ? Path.GetDirectoryName(pick.File) : null;
    }

    /// <param name="appFolder">The folder of a downloaded version to start instead of the installed one (<see cref="NewestApp"/>), or null.</param>
    /// <param name="pluginFolder">Where this plug-in lies.</param>
    /// <param name="runtimeFolder">The running .NET's own folder, such as C:\Program Files\dotnet\shared\Microsoft.NETCore.App\8.0.29.</param>
    /// <param name="pid">This program window's process id: the assistant works on this window, whichever others are open.</param>
    /// <param name="program">The process name of the CSI program (ETABS, SAP2000, SAFE), which the assistant is told.</param>
    /// <param name="folders">Where to look for dotnet. Left out: <see cref="DotnetFolders"/>.</param>
    internal static ProcessStartInfo StartInfo(string pluginFolder, string runtimeFolder, int pid, string program = "ETABS", IEnumerable<string>? folders = null, string? appFolder = null)
    {
        var assistant = Path.Combine(pluginFolder, "CsiProMax.dll");
        if (appFolder is not null && File.Exists(Path.Combine(appFolder, "CsiProMax.dll"))) assistant = Path.Combine(appFolder, "CsiProMax.dll");
        else appFolder = null;
        if (!File.Exists(assistant)) throw new IOException($"CsiProMax.dll is missing from {pluginFolder}. Copy the whole CSI ProMax folder, not only the plug-in file.");
        var file = Windows ? "dotnet.exe" : "dotnet";
        var tried = (folders ?? DotnetFolders(runtimeFolder)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        // The first dotnet that has the Desktop Runtime 8 wins: a PC can have an older dotnet in Program Files and the
        // Desktop Runtime 8 in the user's own folder (the one-line install puts it there when the PC has none).
        var found = tried.Where(f => File.Exists(Path.Combine(f, file))).ToList();
        var dotnet = (found.FirstOrDefault(HasDesktopRuntime8) ?? found.FirstOrDefault()) is { } home ? Path.Combine(home, file)
            : throw new IOException("CSI ProMax needs the .NET 8 Desktop Runtime, and it was not found on this PC (looked in " + string.Join(", ", tried) + "). " +
                                     "It is free from Microsoft: install \".NET Desktop Runtime 8\" (x64) once, then start CSI ProMax again.");
        // The window is built for .NET 8 and runs on it wherever it is. A program on a newer .NET (ETABS 24 is on .NET 10) can have an API file only that .NET
        // loads: then the window runs on the newest Desktop Runtime there is, which it also does on a PC with no .NET 8 (2026-12-31; not tried in ETABS 24 yet).
        var newer = MajorOf(runtimeFolder) is > 8 and var hosts && (ApiNeeds?.Invoke() ?? 0) > 8 ? found.FirstOrDefault(f => DesktopRuntimes(f).Any(v => v >= hosts)) : null;
        if (newer is null && !found.Any(HasDesktopRuntime8)) newer = found.FirstOrDefault(f => DesktopRuntimes(f).Any(v => v > 8));
        if (newer is not null) dotnet = Path.Combine(newer, file);
        return new ProcessStartInfo(dotnet)
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = appFolder ?? pluginFolder,
            // A downloaded version is told it is the one to run and where the installed files are, as the installed
            // copy tells it when it hands over (Program.Start).
            Arguments = (newer is null ? "" : "--roll-forward LatestMajor ") + Quote(assistant) + " --etabs-pid " + pid.ToString(System.Globalization.CultureInfo.InvariantCulture) + " --program " + program.ToLowerInvariant() +
                        (appFolder is null ? "" : " --this-version --installed-in " + Quote(pluginFolder)),
        };
    }

    /// <summary>Whether this dotnet folder holds a .NET 8 Desktop Runtime (shared\Microsoft.WindowsDesktop.App\8.x), which the window needs.</summary>
    internal static bool HasDesktopRuntime8(string dotnetFolder)
    {
        try
        {
            var shared = Path.Combine(dotnetFolder, "shared", "Microsoft.WindowsDesktop.App");
            return Directory.Exists(shared) && Directory.GetDirectories(shared, "8.*").Length > 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>The .NET the program's API file asks for, 0 when any will do or it is not known; a test gives its own.</summary>
    internal static Func<int>? ApiNeeds = () => AppDomain.CurrentDomain.GetAssemblies()
        .Where(a => a.GetName().Name is "ETABSv1" or "SAP2000v1" or "SAFEv1" or "CSiAPIv1")
        .SelectMany(a => a.GetReferencedAssemblies()).Where(r => r.Name == "System.Runtime").Select(r => r.Version?.Major ?? 0).DefaultIfEmpty(0).Max();

    /// <summary>10 for C:\Program Files\dotnet\shared\Microsoft.NETCore.App\10.0.1, 0 for the .NET Framework's folder.</summary>
    static int MajorOf(string runtimeFolder)
    {
        var parts = (runtimeFolder ?? "").TrimEnd('\\', '/').Split('\\', '/');
        return parts.Length > 1 && parts[parts.Length - 2] == "Microsoft.NETCore.App" && int.TryParse(parts[parts.Length - 1].Split('.')[0], out var major) ? major : 0;
    }

    /// <summary>The Desktop Runtimes in a dotnet folder, by their first number.</summary>
    static IEnumerable<int> DesktopRuntimes(string dotnetFolder)
    {
        try
        {
            var shared = Path.Combine(dotnetFolder, "shared", "Microsoft.WindowsDesktop.App");
            return Directory.Exists(shared) ? Directory.GetDirectories(shared).Select(d => int.TryParse(Path.GetFileName(d).Split('.')[0], out var v) ? v : 0).ToArray() : Array.Empty<int>();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Array.Empty<int>(); }
    }

    private static string Quote(string path) => "\"" + path.TrimEnd('\\') + "\"";
}
