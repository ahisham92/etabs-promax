using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.ProgramFiles;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// SAP2000's table formats file (.fmt) for the Engine's Advanced Report Writer, Options > Database > Set Database Table
/// Formats File and Edit Format File (Ahmed 2026-12-31: nothing left open in 0.5.0). read_table_formats gives each
/// table's format as the page uses it; save_table_formats puts the page's changes into a copy of the file it came from,
/// so all the page does not show stays as SAP2000 wrote it.
/// </summary>
public static class TableFormatTools
{
    public static IReadOnlyList<Tool> All { get; } =
    [
        new("read_table_formats",
            "Reads a SAP2000 table formats file (.fmt): for each database table the fields hidden, the headings, widths (twips), alignment and decimals, where the table splits, and the filter's words. 'path' is the file; without it, SapDefaultFormatFile.fmt in SAP2000's own user settings folder.",
            """{"type":"object","properties":{"path":{"type":"string"},"tables":{"type":"array","items":{"type":"string"},"description":"Only these tables."}}}""",
            Ask.Never, (a, _) => Read(a)),
        new("save_table_formats",
            "Writes a SAP2000 table formats file (.fmt) at 'path': the file 'base' (default: SAP2000's own default file, if there is one) with the formats of 'tables' put in. The answer names what could not go in.",
            """{"type":"object","required":["path","tables"],"properties":{"path":{"type":"string"},"base":{"type":"string"},"tables":{"type":"array","items":{"type":"object","required":["name","format"],"properties":{"name":{"type":"string"},"fields":{"type":"array","items":{"type":"object","properties":{"name":{"type":"string"},"unit":{"type":"string"},"number":{"type":"boolean"}}}},"format":{"type":"object"}}}}}}""",
            Ask.Always, (a, _) => Save(a), a => $"Write {Path.GetFileName(a.Text("path"))}"),
    ];

    /// <summary>SapDefaultFormatFile.fmt in the newest SAP2000's user settings folder, as its form's Default File says.</summary>
    internal static string DefaultFile() => Path.Combine(Path.GetDirectoryName(ModelerTools.SettingsFolder())!, "SapDefaultFormatFile.fmt");

    private static SapTableFormats Load(string path)
    {
        if (!File.Exists(path)) throw new EtabsException($"There is no table formats file {path}.");
        try { return SapTableFormats.Read(File.ReadAllBytes(path)); }
        catch (InvalidDataException ex) { throw new EtabsException($"{Path.GetFileName(path)} could not be read as a SAP2000 table formats file: {ex.Message}."); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new EtabsException($"{path} could not be read: {ex.Message}"); }
    }

    private static JsonNode Read(JsonElement a)
    {
        var path = a.Text("path") is { Length: > 0 } given ? given.Trim().Trim('"') : DefaultFile();
        var only = a.Texts("tables").ToHashSet(StringComparer.OrdinalIgnoreCase);
        var tables = new JsonObject();
        foreach (var t in Load(path).Tables.Where(t => only.Count == 0 || only.Contains(t.Name))) tables[t.Name] = Format(t);
        return new JsonObject { ["path"] = path, ["name"] = Path.GetFileName(path), ["tables"] = tables };
    }

    private static JsonObject Format(SapTableFormats.Table t)
    {
        JsonObject heads = [], widths = [], align = [], decimals = [], digits = [];
        foreach (var f in t.Fields.Skip(1))
        {
            if (f.Heading != f.Name) heads[f.Name] = f.Heading;
            widths[f.Name] = Math.Round(f.Width); align[f.Name] = f.Align;
            if (f.Type == 7 && f.Decimals >= 0) { decimals[f.Name] = f.Decimals; digits[f.Name] = f.Digits; }
        }
        JsonArray Names(Func<SapTableFormats.Field, bool> which) => [.. t.Fields.Skip(1).Where(which).Select(f => (JsonNode)f.Name)];
        var o = new JsonObject { ["fields"] = Names(_ => true), ["hide"] = Names(f => !f.Shown), ["keys"] = Names(f => f.Key), ["parts"] = Names(f => f.PartEnds), ["heads"] = heads, ["widths"] = widths, ["align"] = align, ["decimals"] = decimals, ["digits"] = digits };
        if (t.Filtered && t.Filter.Length > 0) o["where"] = t.Filter;
        if (t.Sorted) o["sorted"] = true;
        return o;
    }

    private static JsonNode Save(JsonElement a)
    {
        var path = a.Need("path").Trim().Trim('"');
        if (!Path.IsPathRooted(path)) throw new ToolInputException("'path' is the file's full path.");
        if (!path.EndsWith(".fmt", StringComparison.OrdinalIgnoreCase)) path += ".fmt";
        var from = a.Text("base") is { Length: > 0 } b ? b : File.Exists(DefaultFile()) ? DefaultFile() : "";
        var file = from.Length > 0 ? Load(from) : new SapTableFormats();
        var left = new JsonArray();
        foreach (var item in a.Items("tables"))
        {
            var name = item.Need("name");
            var format = item.TryGetProperty("format", out var x) && x.ValueKind == JsonValueKind.Object ? x : throw new ToolInputException($"'format' of {name} is missing.");
            var fields = item.Items("fields").Select(f => (Name: f.Need("name"), Unit: f.Text("unit"), Number: f.TryGetProperty("number", out var n) && n.ValueKind == JsonValueKind.True)).ToList();
            var missing = "";
            var t = file[name] ?? file.Add(name, fields, out missing);
            if (t is null) { left.Add($"{name}: SAP2000's kind of value for its field {missing} is not in the file it starts from"); continue; }
            Put(t, format, fields.Select(f => f.Name).ToList(), left);
        }
        byte[] bytes;
        try { bytes = file.Write(); } catch (InvalidDataException ex) { throw new EtabsException($"The table formats were not saved: {ex.Message}."); }
        try { Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllBytes(path, bytes); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new EtabsException($"{path} could not be written: {ex.Message}"); }
        var answer = new JsonObject { ["saved"] = path, ["tables"] = file.Tables.Count };
        if (left.Count > 0) answer["not_kept"] = left;
        return answer;
    }

    /// <summary>The page's format into the file's table. A setting the page does not give stays as the file has it.</summary>
    private static void Put(SapTableFormats.Table t, JsonElement format, List<string> shownToUser, JsonArray left)
    {
        SapTableFormats.Field? At(string n) => t.Fields.Skip(1).FirstOrDefault(f => f.Name.Equals(n, StringComparison.OrdinalIgnoreCase));
        var hide = format.Texts("hide").ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var n in shownToUser.Union(hide, StringComparer.OrdinalIgnoreCase))
            if (At(n) is { } f) f.Shown = !hide.Contains(n); else left.Add($"{t.Name}: its field {n} is not in the file it starts from");
        void Each(string what, Action<SapTableFormats.Field, JsonElement> set)
        {
            if (format.TryGetProperty(what, out var o) && o.ValueKind == JsonValueKind.Object)
                foreach (var p in o.EnumerateObject()) if (At(p.Name) is { } f) set(f, p.Value);
        }
        Each("heads", (f, v) => { if (v.GetString() is { Length: > 0 } s) f.Heading = s; });
        // Only a width really changed: SAP2000's own have more digits than the page shows.
        Each("widths", (f, v) => { if (v.TryGetDouble(out var w) && w > 0 && w != Math.Round(f.Width)) f.Width = w; });
        Each("align", (f, v) => { if (v.TryGetInt32(out var n) && n is >= 0 and <= 3) f.Align = n; });
        Each("decimals", (f, v) => { if (f.Type == 7 && v.TryGetInt32(out var n) && n is >= 0 and <= 15) f.Decimals = n; });
        if (format.TryGetProperty("parts", out var parts) && parts.ValueKind == JsonValueKind.Array)
        {
            var ends = format.Texts("parts").ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var f in t.Fields.Skip(1)) f.PartEnds = ends.Contains(f.Name);
        }
        SapTableFormats.SetFilter(t, format.Text("where"));
        if (format.TryGetProperty("sort", out var sort) && sort.ValueKind == JsonValueKind.Object) left.Add($"{t.Name}: its sort");
    }
}
