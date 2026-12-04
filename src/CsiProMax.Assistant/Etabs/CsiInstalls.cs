using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace CsiProMax.Assistant.Etabs;

/// <summary>One installed version of a CSI program: its folder, its program file and its API file there.</summary>
public sealed record CsiInstall(string Name, string Folder, string Exe, string ApiFile, Version? Number)
{
    /// <summary>The version as the program names it ("23.2.0"), else the folder's name ("ETABS 23").</summary>
    public string Label => Number is { } n ? $"{Name} ({n.ToString(n.Build >= 0 ? 3 : 2)})" : Name;
}

/// <summary>
/// The versions of each CSI program installed on this PC, and the one the Engine's Run starts. Ahmed 2026-12-04: "we
/// need in default when I press run to tell me which version shall I run into if I installed say etabs 22 and 23". Each
/// version sits in its own folder under Program Files\Computers and Structures ("ETABS 22", "ETABS 23"), with its own
/// program file and API file; the program's ProgID starts only the version registered last, so a chosen version is
/// started from its own program file (the API's cHelper.CreateObject).
/// </summary>
public static class CsiInstalls
{
    /// <summary>Where CSI installs its programs.</summary>
    public static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Computers and Structures");

    /// <summary>
    /// The installed versions of <paramref name="program"/>, newest first: each folder under <paramref name="root"/> named
    /// after the program that holds its program file and an API file (its own, or CSI's common one).
    /// </summary>
    public static IReadOnlyList<CsiInstall> Of(CsiProgram program, string? root = null)
    {
        root ??= Root;
        var found = new List<CsiInstall>();
        string[] folders;
        try { folders = Directory.Exists(root) ? Directory.GetDirectories(root, program.Name + "*") : []; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return found; }
        foreach (var folder in folders)
        {
            var name = Path.GetFileName(folder);
            // "SAP2000 26", "ETABS 23": not "SAFE Report Viewer" or another product that starts with the same word.
            if (!Regex.IsMatch(name, "^" + Regex.Escape(program.Name) + @"\s*v?\d", RegexOptions.IgnoreCase)) continue;
            var exe = Path.Combine(folder, program.ProcessName + ".exe");
            if (!File.Exists(exe)) continue;
            var api = new[] { program.ApiFile, EtabsApi.CommonApiFile }.Select(f => Path.Combine(folder, f)).FirstOrDefault(File.Exists);
            if (api is null) continue;
            found.Add(new CsiInstall(name, folder, exe, api, VersionOf(exe) ?? VersionOf(name)));
        }
        return found.OrderByDescending(i => i.Number ?? new Version(0, 0)).ThenByDescending(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>The program file's own version (23.2.0), when Windows can read it.</summary>
    private static Version? VersionOf(string exeOrName)
    {
        if (File.Exists(exeOrName))
        {
            try
            {
                var info = FileVersionInfo.GetVersionInfo(exeOrName);
                if (info.FileMajorPart > 0) return new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            return null;
        }
        // From the folder's name: "ETABS 23" is 23.0, "SAP2000 v26.3" 26.3.
        var m = Regex.Match(exeOrName, @"(\d+)(?:\.(\d+))?(?:\.(\d+))?\s*$");
        if (!m.Success) return null;
        int Part(int g) => m.Groups[g].Success ? int.Parse(m.Groups[g].Value, CultureInfo.InvariantCulture) : 0;
        return new Version(Part(1), Part(2), Part(3));
    }

    /// <summary>The model's own version as its text file says it ("23.2.0" in $ PROGRAM INFORMATION), or null.</summary>
    public static Version? ModelVersion(string? text) =>
        text is { Length: > 0 } && Regex.Match(text, @"^\s*(\d+)(?:\.(\d+))?(?:\.(\d+))?") is { Success: true } m
            ? new Version(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), m.Groups[2].Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 0, m.Groups[3].Success ? int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture) : 0)
            : null;

    private static readonly Dictionary<string, CsiInstall> Chosen_ = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The version the Engine's Run chose for <paramref name="program"/>: the windows it starts (the run's own and its
    /// helpers) are of this version. Null: the program as its API finds it (the running one, else the usual folder).
    /// </summary>
    public static CsiInstall? Chosen(CsiProgram program) { lock (Chosen_) return Chosen_.TryGetValue(program.Key, out var i) ? i : null; }

    /// <summary>Sets (or, with null, clears) the version the next windows of <paramref name="program"/> start in.</summary>
    public static void Choose(CsiProgram program, CsiInstall? install)
    {
        lock (Chosen_)
        {
            if (install is null) Chosen_.Remove(program.Key);
            else Chosen_[program.Key] = install;
        }
    }

    /// <summary>
    /// The version a run uses: the one asked for by its folder, else the last one picked (when still installed), else
    /// the newest. Null when the program has no version found by folder (the API's own finding is used then).
    /// </summary>
    public static CsiInstall? Pick(IReadOnlyList<CsiInstall> installs, string? asked, string? last)
    {
        CsiInstall? By(string? folder) => folder is { Length: > 0 } ? installs.FirstOrDefault(i => string.Equals(i.Folder.TrimEnd('\\', '/'), folder.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)) : null;
        return By(asked) ?? By(last) ?? installs.FirstOrDefault();
    }
}
