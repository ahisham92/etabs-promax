using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml;
using System.Xml.Linq;
using CsiProMax.Assistant.Etabs;

namespace CsiProMax.Host;

/// <summary>
/// Help > Documentation (Ahmed 2026-12-31): the manuals that came with the installed ETABS, SAP2000 or SAFE, in the folders
/// they are in. CSI ProMax has no copies: it opens the files where they are. The order, names and descriptions come from
/// the program's own list beside them when it has one. From Cobalt, by Joey (cubicrootofi) (Ui/Manuals.cs); here the list is read by
/// what it holds, any entry that names a file that is there, since each program's list is its own.
/// </summary>
internal static class Manuals
{
    internal sealed record Manual(string Folder, string Name, string Path, string Description);

    private static bool IsDocument(string path) => System.IO.Path.GetExtension(path).ToLowerInvariant() is ".pdf" or ".chm" or ".html" or ".htm";

    /// <summary>The help files beside the program, then the manuals of its Manuals folder: in the order of its list, and
    /// after them the files that the list leaves out. A list also names manuals an edition does not bring along: only
    /// files that are there count.</summary>
    internal static IReadOnlyList<Manual> Of(string program)
    {
        var all = new List<Manual>();
        if (!Directory.Exists(program)) return all;
        all.AddRange(Files(program, "Help", SearchOption.TopDirectoryOnly).Where(m => System.IO.Path.GetExtension(m.Path).Equals(".chm", StringComparison.OrdinalIgnoreCase)));
        var folder = System.IO.Path.Combine(program, "Manuals");
        if (!Directory.Exists(folder)) return all;
        var listed = Listed(folder);
        var seen = listed.Select(m => m.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        all.AddRange(listed);
        all.AddRange(Files(folder, "Manuals", SearchOption.AllDirectories).Where(m => !seen.Contains(m.Path)));
        return all;
    }

    private static IEnumerable<Manual> Files(string folder, string top, SearchOption depth)
    {
        try
        {
            return Directory.GetFiles(folder, "*", depth).Where(IsDocument)
                .Select(p => new Manual(System.IO.Path.GetRelativePath(folder, System.IO.Path.GetDirectoryName(p)!) is var name && name == "." ? top : name, System.IO.Path.GetFileNameWithoutExtension(p), System.IO.Path.GetFullPath(p), ""))
                .OrderBy(m => m.Folder == top ? 0 : 1).ThenBy(m => m.Folder, StringComparer.OrdinalIgnoreCase).ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    private static List<Manual> Listed(string folder)
    {
        var found = new List<Manual>();
        var root = System.IO.Path.GetFullPath(folder) + System.IO.Path.DirectorySeparatorChar;
        try
        {
            foreach (var list in Directory.GetFiles(folder, "*.xml"))
                foreach (var entry in XDocument.Load(list).Descendants())
                {
                    if (entry.Attributes().Select(a => a.Value.Trim()).FirstOrDefault(v => v.Length > 4 && IsDocument(v) && v.IndexOfAny(['<', '>', '|', '?', '*', ':']) < 0) is not { } at) continue;
                    var path = System.IO.Path.GetFullPath(System.IO.Path.Combine(folder, at.Replace('\\', System.IO.Path.DirectorySeparatorChar)));
                    if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !File.Exists(path) || found.Any(m => m.Path == path)) continue;
                    string Word(XElement? e, string what) => (e?.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals(what, StringComparison.OrdinalIgnoreCase))?.Value ?? "").Trim();
                    found.Add(new(Word(entry.Parent, "name") is { Length: > 0 } f ? f : "Manuals", Word(entry, "name") is { Length: > 0 } n ? n : System.IO.Path.GetFileNameWithoutExtension(path), path, Word(entry, "description")));
                }
        }
        catch (Exception ex) when (ex is XmlException or IOException or UnauthorizedAccessException or ArgumentException) { /* the files themselves are the next best list */ }
        return found;
    }

    /// <summary>The page asks: {"program"} lists each installed version's manuals, newest version first; {"open": path} opens one of them.</summary>
    internal static JsonObject Post(byte[] body, Func<string, IReadOnlyList<CsiInstall>>? installs = null, Action<string>? open = null)
    {
        installs ??= key => { try { return CsiInstalls.Of(CsiProgram.All.First(p => p.Key == key)); } catch (Exception ex) when (ex is not OutOfMemoryException) { return []; } };
        JsonNode? ask;
        try { ask = JsonNode.Parse(body); } catch (JsonException) { return new() { ["ok"] = false }; }
        string Word(string name) => ask is JsonObject o && o[name] is JsonValue v && v.TryGetValue<string>(out var s) ? s : "";
        var program = Word("program");
        if (!CsiProgram.All.Any(p => p.Key == program)) return new() { ["ok"] = false };
        var there = installs(program).OrderByDescending(i => i.Number).Select(i => (Install: i, List: Of(i.Folder))).ToList();
        if (Word("open") is { Length: > 0 } path)
        {
            // Only a file of these lists is opened, so the page cannot start anything else.
            if (there.SelectMany(t => t.List).FirstOrDefault(m => m.Path.Equals(path, StringComparison.OrdinalIgnoreCase)) is not { } manual) return new() { ["ok"] = false, ["error"] = "That manual is not there any more." };
            try { (open ?? (p => Process.Start(new ProcessStartInfo(p) { UseShellExecute = true })?.Dispose()))(manual.Path); return new() { ["ok"] = true }; }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException) { return new() { ["ok"] = false, ["error"] = "Windows could not open it: " + ex.Message }; }
        }
        return new()
        {
            ["ok"] = true,
            ["versions"] = new JsonArray([.. there.Where(t => t.List.Count > 0).Select(t => (JsonNode)new JsonObject
            {
                ["label"] = t.Install.Label,
                ["manuals"] = new JsonArray([.. t.List.Select(m => (JsonNode)new JsonObject { ["folder"] = m.Folder, ["name"] = m.Name, ["path"] = m.Path, ["about"] = m.Description })]),
            })]),
        };
    }
}
