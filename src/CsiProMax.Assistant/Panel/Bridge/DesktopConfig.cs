using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CsiProMax.Bridge;

/// <summary>
/// Adds CSI ProMax's MCP server (DesktopMcp) to the Claude desktop app's config, keeps it on the newest version, or
/// takes it out again (<c>dotnet CsiProMax.dll --claude-desktop</c>, run by claude-desktop.ps1). Only the one entry
/// under "mcpServers" is written; everything else in the file is kept, and the file as it was is saved once beside it
/// (claude_desktop_config.json.before-csi-promax). A file that is not JSON is never touched.
///
/// The app runs a copy of its own, %LOCALAPPDATA%\CsiProMax\desktop-mcp\&lt;version&gt;, never the install folder's
/// CsiProMax.dll or a copy under versions\ (the owner's review of PR 402, 2026-12-01): the app holds the DLL it runs for
/// as long as it is open, so running the installed one made the install line fail with "in use", and the hourly update
/// (versions\) never reached it. The install line and the updater never touch desktop-mcp\. Whenever a newer version is
/// on the PC (installed, or downloaded by the updater) the entry is moved to a fresh copy of it (<see cref="Refresh"/>):
/// when the updater has downloaded one, and when a CSI ProMax window starts. Never from the server the app started: the
/// Store app's child processes may have their writes to %LOCALAPPDATA% moved into the app's own package folder, where
/// the entry would not find the copy. The app uses the new copy from its next start. A copy nothing points to any more is deleted once it is not in use.
/// </summary>
internal static class DesktopConfig
{
    public const string FileName = "claude_desktop_config.json";

    public const string BackupSuffix = ".before-csi-promax";

    /// <summary>
    /// The config files the app may read: %APPDATA%\Claude for the app from claude.ai, and each Store app's own copy
    /// (%LOCALAPPDATA%\Packages\Claude_... or AnthropicPBC.Claude_...\LocalCache\Roaming\Claude), and the newer Store app's
    /// %LOCALAPPDATA%\Claude-Data\&lt;package&gt;. The first when no app has a folder yet.
    /// </summary>
    internal static List<string> Files(string appData, string localAppData)
    {
        var files = new List<string>();
        var classic = Path.Combine(appData, "Claude", FileName);
        if (Directory.Exists(Path.GetDirectoryName(classic))) files.Add(classic);
        var packages = Path.Combine(localAppData, "Packages");
        try
        {
            if (Directory.Exists(packages))
                // Claude_... and AnthropicPBC.Claude_... (the app as Ahmed's company PC has it, 2026-12-01).
                foreach (var package in Directory.GetDirectories(packages, "Claude_*").Concat(Directory.GetDirectories(packages, "AnthropicPBC.Claude_*"))
                             .OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
                    files.Add(Path.Combine(package, "LocalCache", "Roaming", "Claude", FileName));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        // The newer Store app moves its data out of %APPDATA%\Claude (it leaves a ".user-data-left.<package>" mark there)
        // into %LOCALAPPDATA%\Claude-Data\<package>, and reads only the config there (Ahmed's company PC, 2026-12-01).
        var moved = Path.Combine(localAppData, "Claude-Data");
        try
        {
            if (Directory.Exists(moved))
                foreach (var package in Directory.GetDirectories(moved).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
                    files.Add(Path.Combine(package, FileName));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        if (files.Count == 0) files.Add(classic);
        return files;
    }

    /// <summary>The entry the app reads: the dotnet to start, and the DLL with the switch that makes it the server.</summary>
    internal static JsonObject Entry(string dotnet, string dll) => new()
    {
        ["command"] = dotnet,
        ["args"] = new JsonArray(dll, DesktopMcp.Flag),
    };

    /// <summary>Writes the entry into <paramref name="file"/> (made when missing). What was done, in one line.</summary>
    internal static string Add(string file, string dotnet, string dll) =>
        Change(file, servers =>
        {
            var had = servers[DesktopMcp.ServerName]?.ToJsonString();
            var entry = Entry(dotnet, dll);
            if (had == entry.ToJsonString()) return null;
            servers[DesktopMcp.ServerName] = entry;
            return had is null ? "added" : "updated";
        }, create: true);

    /// <summary>Takes the entry out of <paramref name="file"/>. What was done, in one line.</summary>
    internal static string Remove(string file) =>
        Change(file, servers => servers.Remove(DesktopMcp.ServerName) ? "removed" : null, create: false);

    private static string Change(string file, Func<JsonObject, string?> edit, bool create)
    {
        JsonObject root;
        if (!File.Exists(file) || new FileInfo(file).Length == 0)
        {
            if (!create) return $"{file}: CSI ProMax was not in it.";
            root = new JsonObject();
        }
        else
        {
            try
            {
                root = JsonNode.Parse(File.ReadAllText(file), documentOptions: new JsonDocumentOptions
                {
                    CommentHandling = JsonCommentHandling.Skip,
                    AllowTrailingCommas = true,
                }) as JsonObject ?? throw new JsonException("not a JSON object");
            }
            catch (JsonException ex)
            {
                return $"{file}: not changed, it is not a JSON file the app can read ({ex.Message}). Fix or delete it, then run this line again.";
            }
        }

        if (root["mcpServers"] is null) root["mcpServers"] = new JsonObject();
        if (root["mcpServers"] is not JsonObject servers)
            return $"{file}: not changed, its \"mcpServers\" is not a list of servers. Fix it, then run this line again.";

        var done = edit(servers);
        if (done is null) return create ? $"{file}: CSI ProMax was already in it." : $"{file}: CSI ProMax was not in it.";

        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var backup = file + BackupSuffix;
        if (File.Exists(file) && !File.Exists(backup)) File.Copy(file, backup);
        var temp = file + ".csi-promax.tmp";
        File.WriteAllText(temp, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + Environment.NewLine, new UTF8Encoding(false));
        if (File.Exists(file)) File.Replace(temp, file, null);
        else File.Move(temp, file);
        return $"{file}: CSI ProMax {done}.";
    }

    /// <summary>The app's own copies of CSI ProMax, one folder per version.</summary>
    internal static string CopiesFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CsiProMax", "desktop-mcp");

    /// <summary>Written last into a copy: a folder without it is unfinished and never used.</summary>
    public const string DoneMark = "copied.ok";

    /// <summary>In <see cref="CopiesFolder"/>: the install folder the copies are made from (Documents\CSI ProMax).</summary>
    public const string SourceNote = "install-folder.txt";

    /// <summary>A CsiProMax.dll's version, as the updater names its folders (0.4.95); null when it can't be read.</summary>
    internal static Version? VersionOf(string dll)
    {
        try { return File.Exists(dll) && System.Reflection.AssemblyName.GetAssemblyName(dll).Version is { } v ? Update.Updater.Parse(v.ToString()) : null; }
        catch (Exception ex) when (ex is IOException or BadImageFormatException or ArgumentException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The newest CSI ProMax on the PC: the install folder's, or a complete download above it in <paramref name="versionsFolder"/>.</summary>
    internal static (string Folder, Version Version)? NewestSource(string installFolder, string versionsFolder)
    {
        var installed = VersionOf(Path.Combine(installFolder, "CsiProMax.dll"));
        (string, Version)? best = installed is { } iv ? (installFolder, iv) : null;
        // A download is known by its folder's name, as the updater and the Tools menu pick it (0.4.95).
        if (Update.Updater.NewestDownloaded(installed ?? new Version(0, 0, 0), versionsFolder) is { } downloaded)
            best = (downloaded, Update.Updater.Parse(Path.GetFileName(downloaded)));
        return best;
    }

    /// <summary>
    /// The CsiProMax.dll of the app's copy of <paramref name="source"/>, made when there is none yet: copied into a
    /// folder of its own first and moved into place whole, so the app never starts a half-made copy.
    /// </summary>
    internal static string Prepare(string source, Version version, string copiesFolder)
    {
        var target = Path.Combine(copiesFolder, version.ToString());
        var dll = Path.Combine(target, "CsiProMax.dll");
        if (File.Exists(Path.Combine(target, DoneMark)) && File.Exists(dll)) return dll;
        Directory.CreateDirectory(copiesFolder);
        var temp = target + ".copying-" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            CopyTree(source, temp);
            File.WriteAllText(Path.Combine(temp, DoneMark), source);
            // A copy left unfinished by an earlier try is replaced; one made meanwhile by another refresh is kept.
            if (Directory.Exists(target) && !File.Exists(Path.Combine(target, DoneMark))) Update.UpdateResume.WithRetry(() => Directory.Delete(target, true), 8);
            if (!Directory.Exists(target)) MoveInto(temp, target);
        }
        finally
        {
            if (Directory.Exists(temp)) { try { Directory.Delete(temp, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }
        }
        if (!File.Exists(Path.Combine(target, DoneMark))) throw new IOException($"The copy in {target} could not be finished.");
        return dll;
    }

    /// <summary>
    /// Moves the finished copy into place. Antivirus scans the DLLs just copied and holds them open for a while, and
    /// Windows won't rename a folder with a file open in it ("Access to the path '...copying-...' is denied" on Ahmed's
    /// company PC, 2026-12-01). So the move is tried again for some seconds, and when it still can't be done the files
    /// are copied into the version's folder instead, the done mark last, so the app still never uses a half-made copy.
    /// </summary>
    private static void MoveInto(string temp, string target)
    {
        try
        {
            Update.UpdateResume.WithRetry(() => Directory.Move(temp, target), 8);
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        if (Directory.Exists(target)) return; // made meanwhile by another refresh
        CopyTree(temp, target, skip: DoneMark);
        File.Copy(Path.Combine(temp, DoneMark), Path.Combine(target, DoneMark), true);
    }

    private static void CopyTree(string from, string to, string? skip = null)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from))
            if (skip is null || !Path.GetFileName(file).Equals(skip, StringComparison.OrdinalIgnoreCase))
                File.Copy(file, Path.Combine(to, Path.GetFileName(file)), true);
        foreach (var folder in Directory.GetDirectories(from))
        {
            var name = Path.GetFileName(folder);
            // Not the versions or copies of another layout, nor a half-made copy.
            if (name.Equals("versions", StringComparison.OrdinalIgnoreCase) || name.Contains(".copying-", StringComparison.Ordinal)) continue;
            CopyTree(folder, Path.Combine(to, name));
        }
    }

    /// <summary>Deletes the copies other than <paramref name="keep"/>; one the app still runs can't be renamed and stays until the next time.</summary>
    internal static void CleanCopies(string copiesFolder, IEnumerable<string> keep)
    {
        if (!Directory.Exists(copiesFolder)) return;
        var kept = new HashSet<string>(keep.Select(k => Path.GetFullPath(k).TrimEnd(Path.DirectorySeparatorChar)), StringComparer.OrdinalIgnoreCase);
        foreach (var folder in Directory.GetDirectories(copiesFolder))
        {
            var name = Path.GetFileName(folder);
            if (kept.Contains(Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar))) continue;
            // Another refresh may be copying right now: its folder is left alone for a day.
            if (name.Contains(".copying-", StringComparison.Ordinal) && DateTime.UtcNow - Directory.GetCreationTimeUtc(folder) < TimeSpan.FromDays(1)) continue;
            var doomed = name.EndsWith(".del", StringComparison.OrdinalIgnoreCase) ? folder : folder + ".del";
            try
            {
                if (doomed != folder) Directory.Move(folder, doomed); // fails while the app runs a DLL in it
                Directory.Delete(doomed, true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>The entry's command and DLL in <paramref name="file"/>, or null when CSI ProMax is not in it (or it can't be read).</summary>
    internal static (string Command, string Dll)? EntryIn(string file)
    {
        try
        {
            if (!File.Exists(file)) return null;
            var root = JsonNode.Parse(File.ReadAllText(file), documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (root?["mcpServers"]?[DesktopMcp.ServerName] is not JsonObject entry) return null;
            var command = entry["command"] is JsonValue c && c.TryGetValue<string>(out var cs) ? cs : null;
            var dll = entry["args"] is JsonArray a && a.Count > 0 && a[0] is JsonValue d && d.TryGetValue<string>(out var ds) ? ds : null;
            return command is null || dll is null ? null : (command, dll);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException) { return null; }
    }

    /// <summary>
    /// Points every config file that has CSI ProMax in it at a copy of the newest version on the PC, making the copy when
    /// needed, and deletes copies nothing points to (<see cref="CleanCopies"/>). With <paramref name="addWith"/> (a dotnet)
    /// the entry is also added to files that don't have it: that is the command line's add. What was done, one line each.
    /// </summary>
    internal static List<string> Refresh(IReadOnlyList<string> files, string installFolder, string versionsFolder, string copiesFolder, string? addWith)
    {
        var said = new List<string>();
        var entries = files.Select(f => (File: f, Entry: EntryIn(f))).ToList();
        if (addWith is null && entries.All(e => e.Entry is null)) return said;
        if (NewestSource(installFolder, versionsFolder) is not { } source)
        {
            said.Add($"No CsiProMax.dll in {installFolder}: not changed.");
            return said;
        }
        var dll = Prepare(source.Folder, source.Version, copiesFolder);
        File.WriteAllText(Path.Combine(copiesFolder, SourceNote), installFolder);
        foreach (var (file, entry) in entries)
        {
            var dotnet = entry?.Command ?? addWith;
            if (dotnet is null) continue;
            said.Add(Add(file, dotnet, dll));
        }
        // Kept: the copy every entry now points to, and the one this process runs, if it is a copy.
        CleanCopies(copiesFolder, [Path.GetDirectoryName(dll)!, Path.GetDirectoryName(typeof(DesktopConfig).Assembly.Location) ?? ""]);
        return said;
    }

    /// <summary>
    /// <see cref="Refresh"/> for this PC, for the updater and a window's start: nothing happens
    /// unless the app has CSI ProMax in its config. Never throws. It runs on the caller's thread and waits for the copy:
    /// both callers are off the window's thread already, and the hourly update (--check-update) ends its process as soon
    /// as it returns, which would cut a copy made in the background short.
    /// </summary>
    public static void RefreshQuietly()
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            var note = Path.Combine(CopiesFolder, SourceNote);
            if (!File.Exists(note)) return;
            var installFolder = File.ReadAllText(note).Trim();
            lock (RefreshGate) Refresh(Files(), installFolder, Update.Updater.VersionsFolder, CopiesFolder, addWith: null);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Console.Error.WriteLine("CSI ProMax: the Claude desktop app's copy was not refreshed: " + ex.Message); }
    }

    private static readonly object RefreshGate = new();

    private static List<string> Files() => Files(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    /// <summary>
    /// The command line: adds the entry for this DLL and this dotnet to every config file, or removes it
    /// (<paramref name="remove"/>). Prints each file's line. 0 when every file was done.
    /// </summary>
    public static int Run(bool remove)
    {
        var files = Files();
        var dll = typeof(DesktopConfig).Assembly.Location;
        var dotnet = Environment.ProcessPath ?? "dotnet";
        if (!remove && !string.Equals(Path.GetFileNameWithoutExtension(dotnet), "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine($"Start this with dotnet (dotnet \"{dll}\" --claude-desktop), so the app starts the server the same way.");
            return 2;
        }
        var said = new List<string>();
        try
        {
            if (remove)
            {
                said.AddRange(files.Select(Remove));
                CleanCopies(CopiesFolder, []);
                try { File.Delete(Path.Combine(CopiesFolder, SourceNote)); } catch (IOException) { }
            }
            else
            {
                // Run from the install folder (claude-desktop.ps1): the copies are made from it from now on.
                said.AddRange(Refresh(files, Path.GetDirectoryName(dll)!, Update.Updater.VersionsFolder, CopiesFolder, addWith: dotnet));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            said.Add($"Not changed ({ex.Message}).");
        }
        foreach (var line in said) Console.WriteLine(line);
        return said.Any(l => l.Contains("not changed", StringComparison.OrdinalIgnoreCase)) ? 1 : 0;
    }
}
