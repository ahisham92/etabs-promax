using System.Text.RegularExpressions;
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
            "Imports database tables from a file, as the program's File > Import > Database Tables in Excel (.xlsx), Text File (.txt, .$et), XML File (.xml) or Access (.mdb, .accdb) does with its Import Tabular Database form. 'mode' new: a new model is made from the tables alone (the model open is replaced). Interactive Database editing uses 'mode' edit: each table in the file replaces the same table in the model, so rows left out are deleted; tables not in the file stay as they are. 'mode' add (Add to Existing Model): the file's rows are added to the model's by 'options', the Tabular Database Import Options form: same_in_table overwrite|ignore; objects_same_name and other_same_name replace|ignore|rename; joints_same_location and objects_same_location allow|replace|ignore|merge; rotation_z (deg), dx, dy, dz (the model's length unit); abort_warnings (0 never aborts). Text files carry no units: their values are in the model's units. Give 'path', or 'data' (the file as base64) with 'file_name'. Nothing changes if a table can't be read.",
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

    /// <summary>The tables in a file, by its extension: an Excel workbook, an Access database, XML, or CSI's table text.</summary>
    public static List<ModelTable> Read(string path, string? name = null)
    {
        var ext = Path.GetExtension(name ?? path).ToLowerInvariant();
        try
        {
            if (ext is ".xlsx") return TableTools.Read(path);
            if (ext is ".mdb" or ".accdb") 
            {
                try { return FileMenuTools.FromAccess(JetFile.Read(File.ReadAllBytes(path))); }
                catch (InvalidDataException ex) { throw new ToolInputException($"{Path.GetFileName(name ?? path)}: {ex.Message}"); }
            }
            var text = File.ReadAllText(path, Encoding.UTF8);
            return ext == ".xml" || text.TrimStart().StartsWith('<') ? TableImport.ReadXml(text) : TableImport.ReadText(text);
        }
        catch (System.Xml.XmlException ex) { throw new ToolInputException($"{Path.GetFileName(name ?? path)} is not XML the import reads: {ex.Message}"); }
        catch (InvalidDataException ex) { throw new ToolInputException(ex.Message); }
        catch (IOException ex) { throw new ToolInputException($"{Path.GetFileName(name ?? path)} could not be read: {ex.Message} If it is open in another program, save it there and try again."); }
    }

    /// <summary>Whether tables are a SAP2000 model by SAP2000's own names, not the Engine's.</summary>
    private static bool SapOwn(List<ModelTable> tables) => tables.Any(t => t.Name.Equals("Joint Coordinates", StringComparison.OrdinalIgnoreCase) || t.Name.StartsWith("Connectivity - ", StringComparison.OrdinalIgnoreCase) || t.Name.StartsWith("Material Properties 0", StringComparison.OrdinalIgnoreCase) || t.Name.StartsWith("Frame Section Properties 0", StringComparison.OrdinalIgnoreCase))
        && !tables.Any(t => t.Name is ModelTables.Points or ModelTables.Frames or ModelTables.Areas);

    /// <summary>The tables as SAP2000's text file has them; without its Program Control they are in the units of the model open.</summary>
    private static string SapText(List<ModelTable> tables, StructuralModel open)
    {
        var u = open.Units;
        if (!tables.Any(t => t.Name.Equals("Program Control", StringComparison.OrdinalIgnoreCase)))
            tables = [new ModelTable("Program Control", ["ProgramName", "CurrUnits"], ["", ""], [["SAP2000", $"{u.Force}, {u.Length}, {u.Temperature}"]]), .. tables];
        return FileMenuTools.Text("tables", tables.Select(t => t with { Name = t.Name.ToUpperInvariant() }));
    }

    private static readonly Regex EndJoint = new("^Joint([IJ]|\\d+)$");

    /// <summary>
    /// SAP2000's tables with the edited ones in their place. What stood on an object whose row was deleted (its section, its
    /// loads, its place in a group) goes with it; an object on a joint the model hasn't is refused by name.
    /// </summary>
    private static List<ModelTable> EditedWhole(List<ModelTable> own, List<ModelTable> edited, List<string> notes)
    {
        ModelTable? In(List<ModelTable> list, string name) => list.FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        static string Cell(ModelTable t, List<string> r, string field) => t.Fields.FindIndex(f => f.Equals(field, StringComparison.OrdinalIgnoreCase)) is >= 0 and var i && i < r.Count ? r[i] : "";
        // A table that came back as it went is the model's own, to the letter.
        bool Same(ModelTable x, ModelTable t) => x.Rows.Count == t.Rows.Count && t.Fields.All(f => x.Fields.Contains(f, StringComparer.OrdinalIgnoreCase)) && x.Rows.Zip(t.Rows).All(p => x.Fields.All(f => Cell(x, p.First, f).Trim() == Cell(t, p.Second, f).Trim()));
        edited = edited.Where(t => !Same(In(own, t.Name)!, t)).ToList();
        var whole = own.Select(x => In(edited, x.Name) ?? x).ToList();
        bool IsObjects(ModelTable t) => t.Name.StartsWith("Connectivity - ", StringComparison.OrdinalIgnoreCase);
        foreach (var t in edited.Where(t => IsObjects(t) || t.Name.Equals("Joint Coordinates", StringComparison.OrdinalIgnoreCase)))
        {
            var had = In(own, t.Name)!;
            var key = had.Fields[0];
            var gone = had.Rows.Select(r => r[0]).Except(t.Rows.Select(r => Cell(t, r, key)), StringComparer.OrdinalIgnoreCase).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (gone.Count == 0) continue;
            var n = Drop(key, gone);
            // A joint left with nothing on it goes too, as SAP2000 takes it out itself, unless it is a special joint.
            if (IsObjects(t) && In(whole, "Joint Coordinates") is { } all)
            {
                IEnumerable<string> On(ModelTable x, IEnumerable<List<string>> rows) => rows.SelectMany(r => r.Where((v, c) => c < x.Fields.Count && v.Length > 0 && EndJoint.IsMatch(x.Fields[c])));
                var alone = On(had, had.Rows.Where(r => gone.Contains(r[0]))).Except(whole.Where(IsObjects).SelectMany(x => On(x, x.Rows)), StringComparer.OrdinalIgnoreCase).ToHashSet(StringComparer.OrdinalIgnoreCase);
                alone.ExceptWith(all.Rows.Where(r => Cell(all, r, "SpecialJt").Equals("Yes", StringComparison.OrdinalIgnoreCase)).Select(r => Cell(all, r, "Joint")));
                if (alone.Count > 0) { Drop("Joint", alone); notes.Add($"Joint {string.Join(", ", alone.Take(12))}{(alone.Count > 12 ? $" and {alone.Count - 12} more" : "")} had nothing else on {(alone.Count == 1 ? "it" : "them")} and went too."); }
            }
            if (n > 0) notes.Add($"{key} {string.Join(", ", gone.Take(12))}{(gone.Count > 12 ? $" and {gone.Count - 12} more" : "")}: {n} row{(n == 1 ? "" : "s")} of other tables went with {(gone.Count == 1 ? "it" : "them")}.");
        }
        // Every row of these joints or objects, in all tables but the objects' own.
        int Drop(string key, HashSet<string> gone)
        {
            var n = 0;
            for (var i = 0; i < whole.Count; i++)
            {
                var x = whole[i];
                if (IsObjects(x)) continue;
                var groups = x.Name.Equals("Groups 2 - Assignments", StringComparison.OrdinalIgnoreCase);
                if (!groups && !x.Fields[0].Equals(key, StringComparison.OrdinalIgnoreCase)) continue;
                var rows = x.Rows.Where(r => groups ? !(Cell(x, r, "ObjectType").Equals(key, StringComparison.OrdinalIgnoreCase) && gone.Contains(Cell(x, r, "ObjectLabel"))) : !gone.Contains(r[0])).ToList();
                n += x.Rows.Count - rows.Count;
                if (rows.Count < x.Rows.Count) whole[i] = x with { Rows = rows };
            }
            return n;
        }
        if (In(whole, "Joint Coordinates") is { } joints)
        {
            var names = joints.Rows.Select(r => Cell(joints, r, "Joint")).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var t in whole.Where(IsObjects))
                foreach (var r in t.Rows)
                    for (var i = 0; i < t.Fields.Count && i < r.Count; i++)
                        if (EndJoint.IsMatch(t.Fields[i]) && r[i].Length > 0 && !names.Contains(r[i]))
                            throw new ToolInputException($"{t.Fields[0]} {r[0]} is on joint {r[i]}, which the model does not have, so nothing was changed.");
        }
        return whole;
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
            // Tables of SAP2000's own names are read as its text file is, whole for a new model, or added to the one open.
            StructuralModel? sap = null;
            if (offline.Model.Target == "sap2000" && mode != "edit" && SapOwn(tables))
            {
                CsiProMax.S2k.S2kReader.Result read;
                try { read = CsiProMax.S2k.S2kReader.Read(SapText(tables, offline.Model), Path.GetFileNameWithoutExtension(a.Text("file_name").Length > 0 ? a.Text("file_name") : path)); }
                catch (Exception ex) when (ex is InvalidDataException or CsiProMax.E2k.E2kFormatException or ArgumentException) { throw new ToolInputException(ex.Message + " Nothing was changed."); }
                sap = read.Model;
                notes.AddRange(read.Notes);
                if (!ModelUnits.Same(sap.Units, offline.Model.Units)) sap = ModelUnits.Convert(sap, offline.Model.Units);
                var into = OptionsOf(a);
                if (mode == "add")
                {
                    try { sap = SapTableMerge.Add(offline.Model, sap, into, notes); }
                    catch (Exception ex) when (ex is InvalidDataException or CsiProMax.E2k.E2kFormatException or ArgumentException) { throw new ToolInputException(ex.Message + " Nothing was changed."); }
                    if (into.AbortWarnings > 0 && notes.Distinct().Count() > into.AbortWarnings) throw new ToolInputException($"The import gave {notes.Distinct().Count()} warnings, more than the {into.AbortWarnings} the Import Options allow, so nothing was changed.");
                }
                {
                    offline.Restore(sap, mode == "new" ? "" : offline.Path);
                    return new JsonObject
                    {
                        ["mode"] = mode == "new" ? "New Model" : "Add to Existing Model",
                        ["read"] = new JsonArray(tables.Select(x => (JsonNode)x.Name).ToArray()),
                        ["notes"] = new JsonArray(notes.Distinct().Take(60).Select(x => (JsonNode)x).ToArray()),
                        ["checks"] = new JsonArray(CsiProMax.Checks.ModelChecks.Run(sap).Take(20).Select(f => (JsonNode)$"{f.Severity}: {f.Message}").ToArray()),
                    };
                }
            }
            // SAP2000's Edit > Interactive Database Editing: tables of its own names replace the model's own.
            if (offline.Model.Target == "sap2000" && mode == "edit" && TableTools.EditTables(offline.Model) is var sapOwn && tables.All(t => sapOwn.Any(x => x.Name.Equals(t.Name, StringComparison.OrdinalIgnoreCase))))
            {
                StructuralModel Of(List<ModelTable> list)
                {
                    try { var r = CsiProMax.S2k.S2kReader.Read(SapText(list, offline.Model), "tables"); if (!ReferenceEquals(list, sapOwn)) notes.AddRange(r.Notes); return r.Model; }
                    catch (Exception ex) when (ex is InvalidDataException or CsiProMax.E2k.E2kFormatException or ArgumentException) { throw new ToolInputException(ex.Message + " Nothing was changed."); }
                }
                var (was, now) = (Of(sapOwn), Of(EditedWhole(sapOwn, tables, notes)));
                var edited = ModelChange.Edit(offline.Model, was, now);
                offline.Restore(edited, offline.Path);
                return new JsonObject
                {
                    ["mode"] = "Interactive Database",
                    ["read"] = new JsonArray(tables.Select(x => (JsonNode)x.Name).ToArray()),
                    ["notes"] = new JsonArray(notes.Distinct().Take(60).Select(x => (JsonNode)x).ToArray()),
                    ["checks"] = new JsonArray(CsiProMax.Checks.ModelChecks.Run(edited).Take(20).Select(f => (JsonNode)$"{f.Severity}: {f.Message}").ToArray()),
                };
            }
            StructuralModel? own = null;
            if (offline.Model.Target == "etabs" && mode != "edit" && EtabsOwnTables.Are(tables))
            {
                // ETABS's own export: whole for a new model; added to the one open by the Engine's rules, in its own tables. // ETABS itself
                try { own = EtabsOwnTables.Read(tables, offline.Model.Units, notes); }
                catch (Exception ex) when (ex is InvalidDataException or CsiProMax.E2k.E2kFormatException or ArgumentException) { throw new ToolInputException(ex.Message + " Nothing was changed."); }
                if (!ModelUnits.Same(own.Units, offline.Model.Units)) own = ModelUnits.Convert(own, offline.Model.Units);
                if (mode == "new")
                {
                    own.Title = Path.GetFileNameWithoutExtension(a.Text("file_name").Length > 0 ? a.Text("file_name") : path);
                    offline.Restore(own, "");
                    return new JsonObject
                    {
                        ["mode"] = "New Model",
                        ["read"] = new JsonArray(tables.Select(x => (JsonNode)x.Name).ToArray()),
                        ["notes"] = new JsonArray(notes.Distinct().Take(60).Select(x => (JsonNode)x).ToArray()),
                        ["checks"] = new JsonArray(CsiProMax.Checks.ModelChecks.Run(own).Take(20).Select(f => (JsonNode)$"{f.Severity}: {f.Message}").ToArray()),
                    };
                }
                tables = ModelTables.Export(own);
            }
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
                // Definitions the Engine's tables have no row for (steel sections, decks, other materials) go in as they are where the name is free.
                if (own is not null)
                {
                    void Bring<T>(List<T> mine, List<T> theirs, Func<T, string> name) { foreach (var x in theirs) if (!mine.Exists(y => name(y) == name(x))) mine.Add(x); }
                    Bring(copy.Materials, own.Materials, x => x.Name); Bring(copy.FrameSections, own.FrameSections, x => x.Name); Bring(copy.ShellSections, own.ShellSections, x => x.Name); Bring(copy.Diaphragms, own.Diaphragms, x => x.Name);
                }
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
