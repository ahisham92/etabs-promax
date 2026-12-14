using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.CsiTables;
using CsiProMax.Model;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// ETABS 23.2's File > Import > Database Tables in Excel, Text File and XML File in the Engine (Ahmed 2026-12-14: every
/// File-menu form identical to its picture and working): the Import Tabular Database form's New Model or Add to Existing
/// Model, with the Tabular Database Import Options form's rules (pictures 40-45). A copy of the model takes the import,
/// and is kept only when every table read and the warnings stay under the form's limit.
/// </summary>
public static class FileImportTools
{
    private static OfflineEtabs Offline(ICsiLink e) => e as OfflineEtabs
        ?? throw new ToolInputException($"This import works in the CSI ProMax Engine. In {e.Program.Name} itself, use its own File > Import.");

    public static IReadOnlyList<Tool> All { get; } =
    [
        new("import_tables_file",
            "Imports database tables from a file, as the program's File > Import > Database Tables in Excel (.xlsx), Text File (.txt, .$et) or XML File (.xml) does with its Import Tabular Database form. 'mode' new: a new model is made from the tables alone (the model open is replaced). Interactive Database editing uses 'mode' edit: each table in the file replaces the same table in the model, so rows left out are deleted; tables not in the file stay as they are. 'mode' add (Add to Existing Model): the file's rows are added to the model's by 'options', the Tabular Database Import Options form: same_in_table overwrite|ignore; objects_same_name and other_same_name replace|ignore|rename; joints_same_location and objects_same_location allow|replace|ignore|merge; rotation_z (deg), dx, dy, dz (the model's length unit); abort_warnings (0 never aborts). Text files carry no units: their values are in the model's units. Give 'path', or 'data' (the file as base64) with 'file_name'. Nothing changes if a table can't be read.",
            """{"type":"object","required":["mode"],"properties":{"path":{"type":"string"},"data":{"type":"string"},"file_name":{"type":"string"},"mode":{"type":"string","enum":["new","add","edit"]},"options":{"type":"object","properties":{"same_in_table":{"type":"string","enum":["overwrite","ignore"]},"objects_same_name":{"type":"string","enum":["replace","ignore","rename"]},"other_same_name":{"type":"string","enum":["replace","ignore","rename"]},"joints_same_location":{"type":"string","enum":["allow","replace","ignore","merge"]},"objects_same_location":{"type":"string","enum":["allow","replace","ignore","merge"]},"links_same_location":{"type":"string","enum":["allow","replace","ignore"]},"rotation_z":{"type":"number"},"dx":{"type":"number"},"dy":{"type":"number"},"dz":{"type":"number"},"abort_errors":{"type":"integer"},"abort_warnings":{"type":"integer"}}}}}""",
            Ask.Always, Import, a => a.Text("mode") == "new"
                ? $"Make a new model from the tables in {Name(a)} (replaces the model open)"
                : a.Text("mode") == "edit" ? "Apply the edited tables to the model (they replace the model's own)" : $"Add the tables in {Name(a)} to the model"),
    ];

    private static string Name(JsonElement a) => a.Text("file_name").Length > 0 ? a.Text("file_name") : a.Text("path").Length > 0 ? Path.GetFileName(a.Text("path")) : "the file";

    /// <summary>The form's options from the call ('options'), with the form's defaults for what is left out.</summary>
    public static TableImport.Options OptionsOf(JsonElement a)
    {
        var o = new TableImport.Options();
        if (!a.TryGetProperty("options", out var x) || x.ValueKind != JsonValueKind.Object) return o;
        string One(string key, string had, params string[] allowed)
        {
            var v = x.Text(key).ToLowerInvariant();
            if (v.Length == 0) return had;
            return allowed.Contains(v) ? v : throw new ToolInputException($"'{key}' is one of {string.Join(", ", allowed)}, not {v}.");
        }
        double Num(string key) => x.TryGetProperty(key, out var n) && n.ValueKind == JsonValueKind.Number ? n.GetDouble() : 0;
        int Int(string key, int had) => x.TryGetProperty(key, out var n) && n.ValueKind == JsonValueKind.Number ? Math.Max(0, n.GetInt32()) : had;
        o.OverwriteInTable = One("same_in_table", "overwrite", "overwrite", "ignore") == "overwrite";
        o.ObjectsSameName = One("objects_same_name", o.ObjectsSameName, "replace", "ignore", "rename");
        o.OtherSameName = One("other_same_name", o.OtherSameName, "replace", "ignore", "rename");
        o.JointsSameLocation = One("joints_same_location", o.JointsSameLocation, "allow", "replace", "ignore", "merge");
        o.ObjectsSameLocation = One("objects_same_location", o.ObjectsSameLocation, "allow", "replace", "ignore", "merge");
        o.LinksSameLocation = One("links_same_location", o.LinksSameLocation, "allow", "replace", "ignore");
        o.RotationZ = Num("rotation_z"); o.DX = Num("dx"); o.DY = Num("dy"); o.DZ = Num("dz");
        o.AbortErrors = Int("abort_errors", o.AbortErrors); o.AbortWarnings = Int("abort_warnings", o.AbortWarnings);
        return o;
    }

    /// <summary>The tables in a file, by its extension: an Excel workbook, XML, or CSI's table text.</summary>
    public static List<ModelTable> Read(string path, string? name = null)
    {
        var ext = Path.GetExtension(name ?? path).ToLowerInvariant();
        try
        {
            if (ext is ".xlsx") return TableTools.Read(path);
            var text = File.ReadAllText(path, Encoding.UTF8);
            return ext == ".xml" || text.TrimStart().StartsWith('<') ? TableImport.ReadXml(text) : TableImport.ReadText(text);
        }
        catch (System.Xml.XmlException ex) { throw new ToolInputException($"{Path.GetFileName(name ?? path)} is not XML the import reads: {ex.Message}"); }
        catch (InvalidDataException ex) { throw new ToolInputException(ex.Message); }
        catch (IOException ex) { throw new ToolInputException($"{Path.GetFileName(name ?? path)} could not be read: {ex.Message} If it is open in another program, save it there and try again."); }
    }

    private static JsonNode Import(JsonElement a, ICsiLink e)
    {
        var offline = Offline(e);
        var mode = a.Need("mode").ToLowerInvariant();
        if (mode is not ("new" or "add" or "edit")) throw new ToolInputException("'mode' is new (New Model), add (Add to Existing Model) or edit (Interactive Database).");
        var path = a.Text("path").Trim().Trim('"');
        var data = a.Text("data");
        string? temp = null;
        try
        {
            if (data.Length > 0)
            {
                byte[] bytes;
                try { bytes = Convert.FromBase64String(data[(data.IndexOf(',') + 1)..]); }
                catch (FormatException) { throw new ToolInputException("The file didn't come through (its data is not base64)."); }
                temp = Path.Combine(Path.GetTempPath(), "cpm-tables-" + Guid.NewGuid().ToString("N") + Path.GetExtension(a.Text("file_name")));
                File.WriteAllBytes(temp, bytes);
                path = temp;
            }
            if (path.Length == 0) throw new ToolInputException("Give the file: 'path', or 'data' with 'file_name'.");
            if (!File.Exists(path)) throw new ToolInputException($"There is no file {path}.");
            var tables = Read(path, a.Text("file_name").Length > 0 ? a.Text("file_name") : null);
            if (tables.Count == 0) throw new ToolInputException("The file has no tables (each starts with TABLE: and its name, as File > Export > Database Tables writes them).");

            var o = mode == "add" ? OptionsOf(a) : new TableImport.Options();
            var notes = new List<string>();
            StructuralModel copy;
            if (mode == "new")
            {
                // A new model in the units of the model open: a text file carries none, and its numbers are in those.
                var units = offline.Model.Units;
                copy = ModelEdit.New(Path.GetFileNameWithoutExtension(a.Text("file_name").Length > 0 ? a.Text("file_name") : path));
                if (!ModelUnits.Same(copy.Units, units)) copy = ModelUnits.Convert(copy, units);
                copy.Target = offline.Model.Target;
            }
            else if (mode == "edit")
            {
                // Edit > Interactive Database (Ahmed 2026-12-14): the tables as edited replace the model's own, so rows
                // left out are deleted, as ETABS's Apply to Model does.
                copy = ModelFile.FromJson(ModelFile.ToJson(offline.Model));
            }
            else
            {
                copy = ModelFile.FromJson(ModelFile.ToJson(offline.Model));
                try { tables = TableImport.Merge(copy, tables, o, notes); }
                catch (ArgumentException ex) { throw new ToolInputException(ex.Message + " Nothing was changed."); }
            }
            ModelTables.ImportResult result;
            try { result = ModelTables.Import(copy, tables); }
            catch (ArgumentException ex) { throw new ToolInputException(ex.Message + " The import stopped at this error, so nothing was changed."); }
            if (result.Read.Count == 0) throw new ToolInputException("None of the file's tables is one the Engine reads, so nothing was changed. " + string.Join(" ", result.Notes));
            var warnings = notes.Concat(result.Notes).Distinct().ToList();
            if (o.AbortWarnings > 0 && warnings.Count > o.AbortWarnings)
                throw new ToolInputException($"The import gave {warnings.Count} warnings, more than the {o.AbortWarnings} the Import Options allow, so it was stopped and nothing was changed. First: {string.Join(" ", warnings.Take(3))}");
            offline.Restore(copy, mode == "new" ? "" : offline.Path);
            return new JsonObject
            {
                ["mode"] = mode == "new" ? "New Model" : mode == "edit" ? "Interactive Database" : "Add to Existing Model",
                ["read"] = new JsonArray(result.Read.Select(x => (JsonNode)x).ToArray()),
                ["notes"] = new JsonArray(warnings.Take(60).Select(x => (JsonNode)x).ToArray()),
                ["checks"] = new JsonArray(CsiProMax.Checks.ModelChecks.Run(copy).Take(20).Select(f => (JsonNode)$"{f.Severity}: {f.Message}").ToArray()),
            };
        }
        finally
        {
            if (temp is not null) try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
