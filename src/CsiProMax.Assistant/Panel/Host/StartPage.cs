using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Settings;

namespace CsiProMax.Host;

/// <summary>
/// The Engine's Start Page: the recent models as cards, Continue where you left off, the quick templates, what's new and a
/// handbook that reads with no internet. The page itself (src/CsiProMax.Viewer/start) and the way it works are from Cobalt,
/// by Joey (cubicrootofi), with the author's approval (Ahmed 2026-12-31). The Engine's own page shows it over the views
/// (stp* in viewer.html), adds the program's templates and opens what is clicked; this gives it the lists kept on the PC.
/// </summary>
internal static class StartPage
{
    private static string Text(string name)
    {
        using var s = typeof(StartPage).Assembly.GetManifestResourceStream("CsiProMax.start." + name) ?? throw new InvalidOperationException("The start page's " + name + " is not in this build.");
        using var r = new StreamReader(s, Encoding.UTF8);
        return r.ReadToEnd();
    }

    private static string? _html;

    /// <summary>The page in one piece: its style, script and the logo inside it.</summary>
    internal static string Html()
    {
        if (_html is not null) return _html;
        var logo = "";
        using (var s = typeof(StartPage).Assembly.GetManifestResourceStream("CsiProMax.logo-64.png"))
            if (s is not null) { using var m = new MemoryStream(); s.CopyTo(m); logo = Convert.ToBase64String(m.ToArray()); }
        return _html = Text("index.html").Replace("/*start.css*/", Text("start.css"), StringComparison.Ordinal)
            .Replace("/*start.js*/", Text("start.js"), StringComparison.Ordinal).Replace("base64,LOGO", "base64," + logo, StringComparison.Ordinal);
    }

    /// <summary>What the page shows that is kept on this PC; the Engine's page adds the program and its templates.</summary>
    internal static JsonObject State(string version, string? webview)
    {
        var all = RecentModels.All;
        var last = all.OrderByDescending(e => e.Used).FirstOrDefault(e => File.Exists(e.Path));
        return new JsonObject
        {
            ["t"] = "state",
            ["recent"] = new JsonArray([.. all.Select(e => (JsonNode)new JsonObject
            {
                ["path"] = e.Path, ["name"] = Path.GetFileNameWithoutExtension(e.Path), ["folder"] = Path.GetDirectoryName(e.Path),
                ["program"] = e.Program.ToLowerInvariant() switch { "sap2000" => "SAP2000", "safe" => "SAFE", _ => "ETABS" }, // ETABS itself
                ["used"] = e.Used.ToString("o", System.Globalization.CultureInfo.InvariantCulture), ["pinned"] = e.Pinned, ["exists"] = File.Exists(e.Path),
                ["stories"] = e.Stories, ["gridX"] = e.GridX, ["gridY"] = e.GridY, ["frames"] = e.Frames, ["shells"] = e.Shells,
                ["analysed"] = e.Analysed, ["thumb"] = RecentModels.ThumbAddress(e), ["warnings"] = new JsonArray([.. e.Warnings.Select(w => (JsonNode)w)]),
            })]),
            ["cont"] = last is null ? null : new JsonObject { ["path"] = last.Path, ["name"] = Path.GetFileNameWithoutExtension(last.Path), ["folder"] = Path.GetDirectoryName(last.Path), ["view"] = last.ViewTitle },
            ["engine"] = new JsonObject { ["cpus"] = Environment.ProcessorCount, ["webview"] = webview, ["app"] = version },
            ["online"] = AgentSettings.Load().AutoUpdate,
            ["news"] = JsonNode.Parse(Text("whatsnew.json")),
            ["handbook"] = JsonNode.Parse(Text("handbook.json")),
        };
    }

    /// <summary>What the page asks of the lists: {"t":"state"}, "touch", "thumb", "warnings", "pin", "remove" or "online". Each answers the new state.</summary>
    internal static JsonObject Post(byte[] body, OfflineEtabs? model, string version, string? webview = null)
    {
        try
        {
            using var request = JsonDocument.Parse(body);
            var m = request.RootElement;
            string? Str(string k) => m.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            int Num(string k) => m.TryGetProperty(k, out var v) && v.TryGetInt32(out var n) ? n : 0;
            bool Is(string k) => m.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
            var path = Str("path") ?? "";
            switch (Str("t"))
            {
                case "state": break;
                case "touch": if (model is not null) RecentModels.Touch(path, model.Model, Num("frames"), Num("shells"), Is("analysed"), Str("view")); return new JsonObject { ["ok"] = true };
                case "thumb": RecentModels.SetThumb(path, Convert.FromBase64String(Str("data") ?? "")); return new JsonObject { ["ok"] = true };
                case "warnings":
                    RecentModels.SetWarnings(path, m.TryGetProperty("list", out var l) && l.ValueKind == JsonValueKind.Array ? l.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!) : []);
                    return new JsonObject { ["ok"] = true };
                case "pin": RecentModels.Pin(path, Is("on")); break;
                // The same tick as Update CSI ProMax automatically in Settings.
                case "online": { var set = AgentSettings.Load(); set.AutoUpdate = Is("on"); set.Save(); break; }
                case "remove": RecentModels.Remove(path); break;
                default: return new JsonObject { ["ok"] = false, ["error"] = "The start page asked for something this version does not know." };
            }
            return State(version, webview);
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException) { return new JsonObject { ["ok"] = false, ["error"] = ex.Message }; }
    }
}
