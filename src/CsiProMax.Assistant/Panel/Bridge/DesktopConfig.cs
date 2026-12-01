using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CsiProMax.Bridge;

/// <summary>
/// Adds CSI ProMax's MCP server (DesktopMcp) to the Claude desktop app's config, or takes it out again
/// (<c>dotnet CsiProMax.dll --claude-desktop</c>, run by claude-desktop.ps1). Only the one entry under "mcpServers" is
/// written; everything else in the file is kept, and the file as it was is saved once beside it
/// (claude_desktop_config.json.before-csi-promax). A file that is not JSON is never touched.
///
/// The entry starts the DLL it was written from with the dotnet that runs it: the install folder's CsiProMax.dll
/// (Documents\CSI ProMax), which only the install line replaces. A copy under versions\ is retired by the next install
/// or update, which would leave the app pointing at nothing.
/// </summary>
internal static class DesktopConfig
{
    public const string FileName = "claude_desktop_config.json";

    public const string BackupSuffix = ".before-csi-promax";

    /// <summary>
    /// The config files the app may read: %APPDATA%\Claude for the app from claude.ai, and each Store app's own copy
    /// (%LOCALAPPDATA%\Packages\Claude_...\LocalCache\Roaming\Claude). The first when no app has a folder yet.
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
                foreach (var package in Directory.GetDirectories(packages, "Claude_*").OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
                    files.Add(Path.Combine(package, "LocalCache", "Roaming", "Claude", FileName));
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

    /// <summary>
    /// The command line: adds the entry for this DLL and this dotnet to every config file, or removes it
    /// (<paramref name="remove"/>). Prints each file's line. 0 when every file was done.
    /// </summary>
    public static int Run(bool remove)
    {
        var files = Files(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        var dll = typeof(DesktopConfig).Assembly.Location;
        var dotnet = Environment.ProcessPath ?? "dotnet";
        if (!remove && !string.Equals(Path.GetFileNameWithoutExtension(dotnet), "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine($"Start this with dotnet (dotnet \"{dll}\" --claude-desktop), so the app starts the server the same way.");
            return 2;
        }
        var failed = 0;
        foreach (var file in files)
        {
            string said;
            try { said = remove ? Remove(file) : Add(file, dotnet, dll); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                said = $"{file}: not changed ({ex.Message}).";
            }
            if (said.Contains(": not changed", StringComparison.Ordinal)) failed++;
            Console.WriteLine(said);
        }
        return failed == 0 ? 0 : 1;
    }
}
