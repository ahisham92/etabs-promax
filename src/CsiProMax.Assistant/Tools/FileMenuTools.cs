using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml;
using CsiProMax.Assistant.Etabs;
using CsiProMax.CsiTables;
using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// ETABS 23.2's File > Export items in the Engine (Ahmed 2026-11-27: every form identical, every button working as in
/// ETABS). Each writes a copy: the model open in the Engine keeps its own file, name and units.
/// - export_e2k: File > Export > ETABS .e2k Text File, in the units of ETABS's Consistent Units form.
/// - export_tables_file: File > Export > ETABS Database Tables to Text / XML.
/// - write_picture_file, project_information, set_project_information, set_comments_and_log, read_text_file:
///   File > Capture Picture, Project Information, Comments and Log and Show Input/Output Text Files (2026-12-14).
/// - write_export_file: the geometry files the Engine's page makes of the model it draws (.dxf, .igs, .stl, .obj,
///   .ifc, .sdnf, .html), written where Windows' Save As picker said.
/// - write_report_file, read_report_contents: File > Create Report's Export Report to Word and the report's XML
///   contents file, written and read back.
/// </summary>
public static class FileMenuTools
{
    private static OfflineEtabs Offline(ICsiLink e) => e as OfflineEtabs
        ?? throw new ToolInputException("This export works in the CSI ProMax Engine. In ETABS itself, use its own File > Export."); // ETABS itself

    /// <summary>The files write_export_file may write: the Engine's export formats, nothing else.</summary>
    public static readonly string[] GeometryExtensions = [".dxf", ".dwg", ".igs", ".iges", ".stl", ".obj", ".ifc", ".sdnf", ".stp", ".step", ".html", ".htm", ".mtl",
        // Options > Database > Write Table and Field Keys To XML File and Edit Format File: the program's Windows Save As
        // and Open boxes pick the path, the Engine writes the .xml there (Ahmed 2026-12-15: every form identical).
        ".xml",
        // SAP2000's File > Print Tables to a file and Create Report (pictured 2026-12-22, forms-1222 C9).
        ".rtf", ".txt"];

    public static IReadOnlyList<Tool> All { get; } =
    [
        new("export_e2k",
            "Writes the model as an ETABS text file (.e2k) at 'path', as ETABS's File > Export > ETABS .e2k Text File does, in the units of its Consistent Units form ('length' in, ft, mm, cm or m; 'force' lb, kip, N, kN, kgf or tonf; 'temperature' F or C; default the model's own). The model open keeps its own file and units.", // ETABS itself
            """{"type":"object","required":["path"],"properties":{"path":{"type":"string"},"length":{"type":"string"},"force":{"type":"string"},"temperature":{"type":"string","enum":["F","C"]}}}""",
            Ask.Always, ExportE2k, a => $"Export the model to {Path.GetFileName(a.Text("path"))}"),
        new("export_tables_file",
            "Writes the model's database tables to a file at 'path', as ETABS's File > Export > ETABS Database Tables to Text (format text: each table as TABLE: \"name\" then one line of Field=Value pairs per row) or to XML (format xml); format access writes them to a Microsoft Access database, an .accdb where the path ends so and an .mdb otherwise; format s2k writes the same table text to an .s2k, as SAP2000's File > Export > SAP2000 .s2k Text File does; format sassi writes the structure as SAP2000's File > Export > SASSI House File does; format dxf draws the model as SAP2000's File > Export > AutoCAD .dxf File does ('layers': the DXF Export form's layer of each object type, NONE leaves the type out; 'selection': only those objects; 'view': a 2D view, drawn flat with its labels). 'tables' picks some by name (default every table with rows). " + RowOptions, // ETABS itself
            """{"type":"object","required":["path","format"],"properties":{"path":{"type":"string"},"format":{"type":"string","enum":["text","xml","access","s2k","sassi","dxf"]},"tables":{"type":"array","items":{"type":"string"}},"layers":{"type":"object","description":"dxf: Joint, Frame, Link, Area, Solid and Text to a layer name each (JOINTS, FRAMES, NLLINKS, SHELLS, SOLIDS, TEXT when not given).","additionalProperties":{"type":"string"}},"view":{"type":"object","description":"dxf: the 2D view exported: at (a point of its plane), right and up (its directions), near (how far from it an object may be), all in the units shown, and labels (the object types whose labels it shows).","properties":{"at":{"type":"array","items":{"type":"number"}},"right":{"type":"array","items":{"type":"number"}},"up":{"type":"array","items":{"type":"number"}},"near":{"type":"number"},"labels":{"type":"array","items":{"type":"string"}}}},""" + RowSchema + "}}",
            Ask.Always, ExportTables, a => $"Export the model's tables to {Path.GetFileName(a.Text("path"))}"),
        new("write_export_file",
            "Writes a file the Engine's page made of the model (File > Export: .dxf, .igs, .stl, .obj, .ifc, .sdnf, .html; Options > Database: the table and field keys .xml and an edited format file .xml; File > Print Tables and Create Report: .rtf, .html, .txt) at 'path'. Only those file types. 'open' true opens an .rtf, .txt or .html once written.",
            """{"type":"object","required":["path","text"],"properties":{"path":{"type":"string"},"text":{"type":"string"},"open":{"type":"boolean"}}}""",
            Ask.Always, WriteExport, a => $"Write {Path.GetFileName(a.Text("path"))}"),
        new("write_picture_file",
            "Writes a picture the Engine's page took (File > Capture Picture: the screen, the Engine's window or its current view) at 'path', from 'base64' (the file's bytes, already in the file's format: .bmp, .dib, .jpg, .jpeg, .jpe, .jfif, .gif, .tif, .tiff, .png, .emf, .pdf; a .dxf comes as 'text'), or the video of File > Create Video (.avi; 'append' true adds the bytes to the end of the file, as a video is sent in parts). Only those file types.",
            """{"type":"object","required":["path"],"properties":{"path":{"type":"string"},"base64":{"type":"string"},"text":{"type":"string"},"append":{"type":"boolean"}}}""",
            Ask.Always, WritePicture, a => $"Write {Path.GetFileName(a.Text("path"))}"),
        new("project_information",
            "Reads the model's File > Project Information (every field by the program's table field key: ClientName, ProjectName, ProjectNum, CompanyName, CompanyLogo, Engineer, Checker, Supervisor, ModelGUID, ModelName, ModelDesc, RevisionNum, IssueNum; each with the label the form shows) and its File > Comments and Log text.",
            """{"type":"object","properties":{}}""",
            Ask.Never, ReadProjectInfo),
        new("set_project_information",
            "Sets fields of the model's File > Project Information: 'fields' maps a field key (ClientName, ProjectName, ProjectNum, CompanyName, CompanyLogo, Engineer, Checker, Supervisor, ModelName, ModelDesc, RevisionNum, IssueNum) or the label the form shows (\"Client Name\", \"Project Name\") to its text. Fields not given keep their values; Model GUID is the program's own and is not set. A SAP2000 model has its own thirteen items (project_information lists them), and 'rows' gives the rows added below them, replacing those there.",
            """{"type":"object","required":["fields"],"properties":{"fields":{"type":"object","additionalProperties":{"type":"string"}},"rows":{"type":"array","items":{"type":"object","properties":{"item":{"type":"string"},"data":{"type":"string"}}}}}}""",
            Ask.Changes, SetProjectInfo, a => "Change the model's project information"),
        new("set_comments_and_log",
            "Puts 'text' as the model's File > Comments and Log (one line per line; empty lines are left out). A line starting with $, or ENDCOMMENTS or END alone, is refused: the model's text file would read it as something else.",
            """{"type":"object","required":["text"],"properties":{"text":{"type":"string"}}}""",
            Ask.Changes, SetLog, a => "Change the model's comments and log"),
        new("read_text_file",
            "Reads a text file of the model (File > Show Input/Output Text Files: its .$et, .e2k, .LOG, .OUT, .txt and the like) at 'path' and gives its text. A drawing (.dwg) is given as the .dxf text of the same drawing. A file that is not text, or larger than 8 MB, is refused.",
            """{"type":"object","required":["path"],"properties":{"path":{"type":"string"}}}""",
            Ask.Never, ReadTextFile),
        new("write_report_file",
            "Writes a report the Engine's Report Viewer shows (File > Create Report) at 'path': format word, a Word file (.docx) of 'content' in Markdown under 'title' and 'subtitle' (Export Report to Word); format xml, the report's XML contents file (Create XML Contents File), 'content' the XML the page made, whose root is ReportContents.",
            """{"type":"object","required":["path","format","content"],"properties":{"path":{"type":"string"},"format":{"type":"string","enum":["word","xml"]},"title":{"type":"string"},"subtitle":{"type":"string"},"content":{"type":"string"}}}""",
            Ask.Always, WriteReport, a => $"Write the report to {Path.GetFileName(a.Text("path"))}"),
        new("read_report_contents",
            "Reads a report XML contents file (.xml) the Engine wrote (File > Create Report > Advanced > Add New From XML Contents File): gives its text when its root is ReportContents.",
            """{"type":"object","required":["path"],"properties":{"path":{"type":"string"}}}""",
            Ask.Never, ReadReportContents),
    ];

    /// <summary>The Choose Tables form's options that pick rows (Load Patterns (Model Def.), Selection Only) and its
    /// Open File After Export, as export_tables_file and export_tables_excel take them.</summary>
    internal const string RowOptions =
        "'own' true writes a SAP2000 model's tables as SAP2000 names them, which its File > Import reads. 'load_patterns' keeps only the rows of those load patterns in the tables that are by load pattern (as the form's Load Patterns (Model Def.) pick); 'objects' (label@story, or a joint's label) keeps only the rows of those objects in the tables of objects (Selection Only), the definitions whole; 'selection' does the same for SAP2000, where a joint, a frame and an area can have one name: the names by object type (Joint, Frame, Cable, Tendon, Area, Solid, Link); 'open' opens the file after it is written (true, or \"word\" for Microsoft Word).";
    internal const string RowSchema =
        "\"own\":{\"type\":\"boolean\"},\"load_patterns\":{\"type\":\"array\",\"items\":{\"type\":\"string\"}},\"objects\":{\"type\":\"array\",\"items\":{\"type\":\"string\"}},\"selection\":{\"type\":\"object\",\"additionalProperties\":{\"type\":\"array\",\"items\":{\"type\":\"string\"}}},\"open\":{\"type\":[\"boolean\",\"string\"]}";

    /// <summary>
    /// The rows the Choose Tables form keeps (Ahmed 2026-12-14, pictures 70-73): with 'load_patterns', a table by load
    /// pattern (a LoadPattern field, and Load Pattern Definitions by its Name) keeps the rows of those patterns only;
    /// with 'objects' (Selection Only), a table of objects keeps the rows of those objects only: by label and story where
    /// it has both, by label where it has only that (connectivity), with the points of the frames and areas kept.
    /// Definitions stay whole. Without either, the tables are as they were.
    /// </summary>
    internal static List<ModelTable> Only(List<ModelTable> tables, JsonElement a)
    {
        var hasPatterns = a.ValueKind == JsonValueKind.Object && a.TryGetProperty("load_patterns", out var lp) && lp.ValueKind == JsonValueKind.Array;
        var patterns = a.Texts("load_patterns").ToHashSet(StringComparer.OrdinalIgnoreCase);
        var hasObjects = a.ValueKind == JsonValueKind.Object && a.TryGetProperty("objects", out var ob) && ob.ValueKind == JsonValueKind.Array;
        var objects = a.Texts("objects").Where(x => x.Length > 0).ToList();
        var selection = Selection(a);
        if (selection is not null) tables = tables.Select(t => OnlySelected(t, selection)).ToList();
        if (!hasPatterns && !hasObjects) return tables;
        var both = objects.Where(x => x.LastIndexOf('@') > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var bare = objects.Where(x => x.LastIndexOf('@') <= 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var labels = objects.Select(x => x.LastIndexOf('@') is var at && at > 0 ? x[..at] : x).ToHashSet(StringComparer.OrdinalIgnoreCase);
        static string Cell(List<string> row, int i) => i >= 0 && i < row.Count ? row[i] : "";
        // The points of the frames and areas kept go with them, as the Point Object Connectivity rows they stand on.
        var points = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (hasObjects)
            foreach (var t in tables)
            {
                int label = t.Field("Label"), i = t.Field("PointI"), j = t.Field("PointJ"), list = t.Field("Points");
                if (label < 0 || t.Field("Story") >= 0 || (i < 0 && list < 0)) continue;
                foreach (var row in t.Rows.Where(r => labels.Contains(Cell(r, label))))
                {
                    if (i >= 0) { points.Add(Cell(row, i)); points.Add(Cell(row, j)); }
                    if (list >= 0) foreach (var p in Cell(row, list).Split(' ', StringSplitOptions.RemoveEmptyEntries)) points.Add(p);
                }
            }
        return tables.Select(t =>
        {
            var rows = t.Rows;
            var pattern = t.Field("LoadPattern") is var lpi && lpi >= 0 ? lpi : t.Field("LoadPat") is var sap && sap >= 0 ? sap : t.Name == ModelTables.Patterns ? t.Field("Name") : -1;
            if (hasPatterns && pattern >= 0) rows = rows.Where(r => patterns.Contains(Cell(r, pattern))).ToList();
            int story = t.Field("Story"), label = t.Field("Label");
            if (hasObjects && label >= 0)
                rows = story >= 0
                    ? rows.Where(r => both.Contains(Cell(r, label) + "@" + Cell(r, story)) || bare.Contains(Cell(r, label))).ToList()
                    : rows.Where(r => labels.Contains(Cell(r, label)) || (t.Name == ModelTables.Points && points.Contains(Cell(r, label)))).ToList();
            return ReferenceEquals(rows, t.Rows) ? t : t with { Rows = rows };
        }).ToList();
    }

    /// <summary>The object types of 'selection', as SAP2000's tables name them.</summary>
    static readonly string[] SelectionKinds = ["Joint", "Frame", "Cable", "Tendon", "Area", "Solid", "Link"];

    /// <summary>'selection': the names picked per object type, or null when it is not given.</summary>
    static Dictionary<string, IReadOnlyCollection<string>>? Selection(JsonElement a)
    {
        if (a.ValueKind != JsonValueKind.Object || !a.TryGetProperty("selection", out var s) || s.ValueKind != JsonValueKind.Object) return null;
        var picked = new Dictionary<string, IReadOnlyCollection<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in s.EnumerateObject())
        {
            var kind = SelectionKinds.FirstOrDefault(k => k.Equals(p.Name, StringComparison.OrdinalIgnoreCase)) ?? throw new ToolInputException($"'selection' has {p.Name}: the object types are {string.Join(", ", SelectionKinds)}.");
            if (p.Value.ValueKind != JsonValueKind.Array) throw new ToolInputException($"'selection' gives {kind} a list of names.");
            // The Engine's own name of a member carries its story, which SAP2000 has not got.
            picked[kind] = p.Value.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.String ? x.GetString()! : x.ToString()).Select(x => x.LastIndexOf('@') is var at && at > 0 ? x[..at] : x).ToHashSet(StringComparer.Ordinal);
        }
        return picked;
    }

    /// <summary>
    /// SAP2000's Selection Only: a table of objects keeps the rows of the objects picked, every other table is whole. A
    /// joint, a frame and an area can all be "1" there, so the table says which it holds: by its first field in SAP2000's
    /// own tables (Frame, Area...; a section's Area is never the first), by its name in the Engine's.
    /// </summary>
    static ModelTable OnlySelected(ModelTable t, Dictionary<string, IReadOnlyCollection<string>> selection)
    {
        static string Cell(List<string> row, int i) => i >= 0 && i < row.Count ? row[i] : "";
        bool Has(string kind, string name) => selection.TryGetValue(kind, out var names) && names.Contains(name);
        int type = t.Field("ObjectType"), label = t.Field("ObjectLabel");
        if (type >= 0 && label >= 0) return t with { Rows = t.Rows.Where(r => Has(Cell(r, type), Cell(r, label))).ToList() };
        var first = t.Fields.Count > 0 ? t.Fields[0] : "";
        var kind = SelectionKinds.FirstOrDefault(k => k.Equals(first, StringComparison.OrdinalIgnoreCase));
        var at = kind is null ? t.Field("Label") : 0;
        kind ??= t.Name.StartsWith("Frame", StringComparison.Ordinal) ? "Frame" : t.Name.StartsWith("Area", StringComparison.Ordinal) ? "Area"
            : t.Name.StartsWith("Joint", StringComparison.Ordinal) || t.Name.StartsWith("Point", StringComparison.Ordinal) ? "Joint" : null;
        return kind is null || at < 0 ? t : t with { Rows = t.Rows.Where(r => Has(kind, Cell(r, at))).ToList() };
    }

    /// <summary>Open File After Export: the file in the program Windows opens it with, or in Microsoft Word ('open'
    /// "word", the Text form's Use Microsoft Word). Says whether it was opened.</summary>
    internal static JsonNode? Open(string path, JsonElement a)
    {
        if (a.ValueKind != JsonValueKind.Object || !a.TryGetProperty("open", out var o)) return null;
        var word = o.ValueKind == JsonValueKind.String && o.GetString()!.Equals("word", StringComparison.OrdinalIgnoreCase);
        if (!word && o.ValueKind != JsonValueKind.True && !(o.ValueKind == JsonValueKind.String && o.GetString()!.Length > 0 && !o.GetString()!.Equals("false", StringComparison.OrdinalIgnoreCase))) return null;
        if (!OperatingSystem.IsWindows()) return "not opened: this is not Windows";
        try
        {
            System.Diagnostics.Process.Start(word ? new System.Diagnostics.ProcessStartInfo("winword.exe", $"\"{path}\"") { UseShellExecute = true }
                : new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
            return word ? "opened in Microsoft Word" : "opened";
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or FileNotFoundException)
        { return "not opened: " + ex.Message; }
    }

    /// <summary>The files write_picture_file may write: File > Capture Picture's types, nothing else.</summary>
    public static readonly string[] PictureExtensions = [".bmp", ".dib", ".jpg", ".jpeg", ".jpe", ".jfif", ".gif", ".tif", ".tiff", ".png", ".emf", ".pdf", ".dxf", ".avi"];

    private static JsonNode WritePicture(JsonElement a, ICsiLink e)
    {
        Offline(e);
        var path = FilePath(a, "");
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (!PictureExtensions.Contains(ext)) throw new ToolInputException($"write_picture_file writes only {string.Join(", ", PictureExtensions)} files, not {(ext.Length > 0 ? ext : "a file with no extension")}.");
        byte[] bytes;
        var b64 = a.Text("base64");
        if (b64.Length > 0)
        {
            var comma = b64.IndexOf(',');
            if (b64.StartsWith("data:", StringComparison.OrdinalIgnoreCase) && comma > 0) b64 = b64[(comma + 1)..];
            try { bytes = Convert.FromBase64String(b64); }
            catch (FormatException) { throw new ToolInputException("'base64' is not base64 text."); }
        }
        else bytes = Encoding.ASCII.GetBytes(a.Need("text"));
        if (bytes.Length == 0) throw new ToolInputException("The picture is empty.");
        if (ext == ".avi" && a.TryGetProperty("append", out var append) && append.ValueKind == JsonValueKind.True)
        {
            using var more = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
            more.Write(bytes);
        }
        else Write(path, p => File.WriteAllBytes(p, bytes));
        return new JsonObject { ["saved"] = path, ["bytes"] = bytes.Length };
    }

    private static JsonNode ReadProjectInfo(JsonElement a, ICsiLink e)
    {
        var o = Offline(e);
        var m = o.Model;
        // SAP2000 has thirteen items of its own in one list, and no groups.
        if (o.Model.Target == "sap2000")
        {
            var sap = ProjectInformation.ReadSap(m);
            return new JsonObject
            {
                ["fields"] = new JsonArray(ProjectInformation.SapLabels.Select(l => (JsonNode)new JsonObject
                {
                    ["group"] = ProjectInformation.Table, ["label"] = l, ["key"] = l.TrimEnd('*'), ["value"] = sap[l.TrimEnd('*')],
                }).ToArray()),
                ["rows"] = new JsonArray(ProjectInformation.SapOwn(m).Select(r => (JsonNode)new JsonObject { ["item"] = r.Item, ["data"] = r.Data }).ToArray()),
                ["log"] = "",
            };
        }
        var values = ProjectInformation.Read(m);
        return new JsonObject
        {
            ["fields"] = new JsonArray(ProjectInformation.Fields.Select(f => (JsonNode)new JsonObject
            {
                ["group"] = f.Group, ["label"] = f.Label, ["key"] = f.Key, ["value"] = values[f.Key],
            }).ToArray()),
            ["log"] = ProjectInformation.Log(m),
        };
    }

    private static JsonNode SetProjectInfo(JsonElement a, ICsiLink e)
    {
        var o = Offline(e);
        if (!a.TryGetProperty("fields", out var f) || f.ValueKind != JsonValueKind.Object) throw new ToolInputException("'fields' is an object of field and text.");
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in f.EnumerateObject())
        {
            if (o.Model.Target == "sap2000")
            {
                if (!ProjectInformation.SapItems.Contains(p.Name.Trim().TrimEnd('*'), StringComparer.OrdinalIgnoreCase)) throw new ToolInputException($"'{p.Name}' is not a Project Information item. The items: {string.Join(", ", ProjectInformation.SapItems)}.");
            }
            else if (ProjectInformation.KeyOf(p.Name) is null) throw new ToolInputException($"'{p.Name}' is not a Project Information field. The fields: {string.Join(", ", ProjectInformation.Fields.Select(x => x.Key))}.");
            values[p.Name] = p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() ?? "" : p.Value.ToString();
        }
        List<(string, string)>? own = null;
        if (a.TryGetProperty("rows", out var added) && added.ValueKind == JsonValueKind.Array)
        {
            if (o.Model.Target != "sap2000") throw new ToolInputException("'rows' (rows of the user's own) are SAP2000's; this program's list is fixed.");
            own = added.EnumerateArray().Select(r => (r.Text("item"), r.Text("data"))).ToList();
            try { ProjectInformation.SetSap(new StructuralModel { Target = "sap2000" }, values, own); }
            catch (ArgumentException ex) { throw new ToolInputException(ex.Message); }
        }
        o.Edit(m => { if (o.Model.Target == "sap2000") ProjectInformation.SetSap(m, values, own); else ProjectInformation.Set(m, values); return 0; });
        return ReadProjectInfo(a, e);
    }

    private static JsonNode SetLog(JsonElement a, ICsiLink e)
    {
        var o = Offline(e);
        if (!a.TryGetProperty("text", out var t) || t.ValueKind != JsonValueKind.String) throw new ToolInputException("'text' is the comments and log text.");
        try { ProjectInformation.SetLog(new StructuralModel(), t.GetString() ?? ""); }
        catch (ArgumentException ex) { throw new ToolInputException(ex.Message); }
        o.Edit(m => { ProjectInformation.SetLog(m, t.GetString() ?? ""); return 0; });
        return new JsonObject { ["log"] = ProjectInformation.Log(o.Model) };
    }

    /// <summary>The largest file read_text_file reads.</summary>
    public const long TextFileLimit = 8 * 1024 * 1024;

    private static JsonNode ReadTextFile(JsonElement a, ICsiLink e)
    {
        var path = FilePath(a, "");
        if (!File.Exists(path)) throw new ToolInputException($"There is no file at {path}.");
        if (path.EndsWith(".dwg", StringComparison.OrdinalIgnoreCase)) return DwgAsDxf(path);
        var size = new FileInfo(path).Length;
        if (size > TextFileLimit) throw new ToolInputException($"{Path.GetFileName(path)} is {size / 1048576.0:0.#} MB; only text files up to 8 MB are shown.");
        byte[] bytes;
        try { bytes = File.ReadAllBytes(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new EtabsException($"{path} could not be read: {ex.Message}"); }
        if (bytes.Take(8192).Contains((byte)0)) throw new ToolInputException($"{Path.GetFileName(path)} is not a text file.");
        return new JsonObject { ["path"] = path, ["text"] = Encoding.UTF8.GetString(bytes), ["bytes"] = bytes.Length };
    }

    /// <summary>A .dwg as the text of the same drawing in DXF, so that every import of a .dxf (grids, floor plan, 3D model, user
    /// mesh) takes a .dwg too, in ETABS, SAP2000 and SAFE models (Ahmed 2026-12-31: Joey's Cobalt takes both). Read by ACadSharp, AutoCAD is not needed.</summary>
    private static JsonNode DwgAsDxf(string path)
    {
        try
        {
            using var made = new MemoryStream();
            using (var writer = new ACadSharp.IO.DxfWriter(made, CsiProMax.Tools.ReadCadDrawingTool.Open(path), false)) writer.Write();
            var bytes = made.ToArray();
            return new JsonObject { ["path"] = path, ["text"] = Encoding.UTF8.GetString(bytes), ["bytes"] = bytes.Length };
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new ToolInputException($"{Path.GetFileName(path)} could not be read ({ex.Message}). Save it in AutoCAD as DXF, or as a 2018 or 2013 DWG, and import that.");
        }
    }

    private static string FilePath(JsonElement a, string ext)
    {
        var path = a.Need("path").Trim().Trim('"');
        if (!Path.IsPathRooted(path)) throw new ToolInputException("'path' is the file's full path.");
        if (ext.Length > 0 && !path.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) path += ext;
        return path;
    }

    private static void Write(string path, Action<string> write)
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(path)!); write(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        { throw new EtabsException($"{path} could not be written: {ex.Message}" + (ex is IOException ? " If the file is open in another program, close it there first." : "")); }
    }

    private static readonly Dictionary<string, string> Lengths = new(StringComparer.OrdinalIgnoreCase) { ["in"] = "in", ["inch"] = "in", ["ft"] = "ft", ["mm"] = "mm", ["cm"] = "cm", ["m"] = "m" };
    private static readonly Dictionary<string, string> Forces = new(StringComparer.OrdinalIgnoreCase) { ["lb"] = "lb", ["kip"] = "kip", ["n"] = "N", ["kn"] = "KN", ["kgf"] = "kgf", ["tonf"] = "tonf", ["ton"] = "tonf" };

    private static JsonNode ExportE2k(JsonElement a, ICsiLink e)
    {
        var o = Offline(e);
        var path = FilePath(a, ".e2k");
        var model = o.ForText();
        var force = a.Text("force"); var length = a.Text("length"); var temperature = a.Text("temperature");
        if (force.Length > 0 || length.Length > 0 || temperature.Length > 0)
        {
            var to = new CsiProMax.Model.Units
            {
                Force = force.Length == 0 ? model.Units.Force : Forces.TryGetValue(force, out var f) ? f : throw new ToolInputException($"'force' {force} is not one of lb, kip, N, kN, kgf, tonf."),
                Length = length.Length == 0 ? model.Units.Length : Lengths.TryGetValue(length, out var l) ? l : throw new ToolInputException($"'length' {length} is not one of in, ft, mm, cm, m."),
                Temperature = temperature.Length == 0 ? model.Units.Temperature : temperature.ToUpperInvariant(),
            };
            if (!ModelUnits.Same(to, model.Units))
            {
                try { model = ModelUnits.Convert(model, to); }
                catch (ArgumentException ex) { throw new ToolInputException(ex.Message); }
            }
            else model.Units.Temperature = to.Temperature;
        }
        List<string> left = [];
        Write(path, p => left = E2kWriter.ExportFile(model, p));
        var said = new JsonObject { ["saved"] = path, ["units"] = $"{model.Units.Force}, {model.Units.Length}, {model.Units.Temperature}" };
        // Design overwrites with no word in the text file are named, never dropped in silence (Ahmed 2026-12-24).
        if (left.Count > 0) (said["left_out"], said["note"]) = (left.Count, E2k.DesignOverwriteText.Note(left));
        return said;
    }

    private static List<ModelTable> Tables(StructuralModel m, JsonElement a)
    {
        var picked = a.TryGetProperty("tables", out var t) && t.ValueKind == JsonValueKind.Array ? t.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToList() : [];
        // SAP2000's own tables by its own names, which SAP2000's Import reads; the Engine's have ETABS's names (found 2026-12-31).
        var own = a.Flag("own", false) && m.Target == "sap2000";
        var tables = own ? TableTools.OwnTables(m).Where(x => picked.Count == 0 || picked.Contains(x.Name, StringComparer.OrdinalIgnoreCase)).ToList() : ModelTables.Export(m, picked);
        if (picked.Count == 0) tables = tables.Where(x => x.Rows.Count > 0).ToList();
        if (tables.Count == 0) throw new ToolInputException("No table was picked.");
        return tables;
    }

    /// <summary>ETABS's own tables for an Access file, which its File > Import takes as a new model (it refused the Engine's simpler ones at
    /// Program Control: CK11, 2026-12-31). A form that ticks every table of the Engine's gives them all; some ticked give those, with the program and units.</summary>
    private static List<ModelTable> EtabsOwn(StructuralModel m, JsonElement a, List<string> left)
    {
        var picked = a.Texts("tables").Where(x => x.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var all = EtabsOwnTables.Of(m, left);
        if (picked.Count == 0 || ModelTables.Export(m).Where(t => t.Rows.Count > 0).All(t => picked.Contains(t.Name))) return all;
        // The Engine has one table where ETABS has one a kind: a beam's, a column's and a brace's bays and objects. // ETABS itself
        string Ours(string name) => name switch
        {
            "Point Bays" => ModelTables.Points,
            "Beam Bays" or "Column Bays" or "Brace Bays" or "Beam Object Connectivity" or "Column Object Connectivity" or "Brace Object Connectivity" => ModelTables.Frames,
            "Floor Bays" or "Wall Bays" or "Null Area Bays" or "Floor Object Connectivity" or "Wall Object Connectivity" or "Null Area Object Connectivity" => ModelTables.Areas,
            "Wall Property Definitions - Specified" => ModelTables.Walls,
            "Frame Loads Assignments - Distributed" => ModelTables.FrameLoads,
            "Area Load Assignments - Uniform" => ModelTables.AreaLoads,
            "Joint Loads Assignments - Force" => ModelTables.JointLoads,
            _ => name,
        };
        var some = all.Where(t => t.Name == "Program Control" || picked.Contains(t.Name) || picked.Contains(Ours(t.Name))).ToList();
        if (some.Count < 2) throw new ToolInputException("No table was picked.");
        return some;
    }

    private static JsonNode ExportTables(JsonElement a, ICsiLink e)
    {
        var o = Offline(e);
        // SAP2000's File > Export > SASSI House File: no tables, the structure for SASSI's HOUSE module.
        if (a.Text("format").Equals("sassi", StringComparison.OrdinalIgnoreCase))
        {
            CsiProMax.S2k.SassiHouse.Result house;
            try { house = CsiProMax.S2k.SassiHouse.Write(o.ForSave); } catch (InvalidDataException x) { throw new ToolInputException(x.Message); }
            var to = FilePath(a, ".txt");
            Write(to, p => File.WriteAllText(p, house.Text, new UTF8Encoding(false)));
            return new JsonObject { ["saved"] = to, ["nodes"] = house.Nodes, ["beams"] = house.Beams, ["shells"] = house.Shells, ["solids"] = house.Solids, ["notes"] = new JsonArray(house.Notes.Select(n => (JsonNode)n).ToArray()) };
        }
        if (a.Text("format").Equals("dxf", StringComparison.OrdinalIgnoreCase)) return ExportDxf(a, o);
        var xml = a.Text("format").Equals("xml", StringComparison.OrdinalIgnoreCase);
        // s2k: SAP2000's File > Export > SAP2000 .s2k Text File writes the tables picked in the same CSI table text.
        var s2k = a.Text("format").Equals("s2k", StringComparison.OrdinalIgnoreCase);
        // Access without Access on the PC (Ahmed 2026-12-31, "Find ways of these refuses"): JetFile writes the file itself.
        var access = a.Text("format").Equals("access", StringComparison.OrdinalIgnoreCase);
        var accdb = access && a.Text("path").Trim().Trim('"').EndsWith(".accdb", StringComparison.OrdinalIgnoreCase);
        var path = FilePath(a, xml ? ".xml" : s2k ? ".s2k" : accdb ? ".accdb" : access ? ".mdb" : ".txt");
        var left = new List<string>();
        var tables = Only(access && o.Model.Target == "etabs" ? EtabsOwn(o.ForSave, a, left) : Tables(o.ForSave, a), a);
        if (access)
        {
            byte[] made;
            // SAP2000's own .mdb is in the newer Access form too, whatever its name ends with (its export of 2026-12-31).
            try { made = JetFile.Write(ToAccess(tables, o.Model.Target), accdb || o.Model.Target == "sap2000"); } catch (InvalidDataException x) { throw new ToolInputException(x.Message); }
            Write(path, p => File.WriteAllBytes(p, made));
        }
        else Write(path, p => File.WriteAllText(p, xml ? Xml(o.Model.Title, tables) : Text(Path.GetFileName(path), s2k ? tables.Select(x => x with { Name = x.Name.ToUpperInvariant() }) : tables), new UTF8Encoding(false)));
        var answer = new JsonObject { ["saved"] = path, ["tables"] = new JsonArray(tables.Select(x => (JsonNode)new JsonObject { ["name"] = x.Name, ["rows"] = x.Rows.Count }).ToArray()) };
        if (left.Count > 0) answer["notes"] = new JsonArray(left.Select(x => (JsonNode)$"Not in the file: {x}.").ToArray());
        if (Open(path, a) is { } opened) answer["opened"] = opened;
        return answer;
    }

    /// <summary>SAP2000's File > Export > AutoCAD .dxf File, in the units shown.</summary>
    private static JsonNode ExportDxf(JsonElement a, OfflineEtabs o)
    {
        if (o.Model.Target != "sap2000") throw new ToolInputException("format dxf is SAP2000's drawing: the model is for another program, whose .dxf the File > Export forms write.");
        var layers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (a.TryGetProperty("layers", out var l) && l.ValueKind == JsonValueKind.Object)
            foreach (var p in l.EnumerateObject())
                layers[CsiProMax.S2k.SapDxf.Kinds.Select(k => k.Kind).FirstOrDefault(k => k.Equals(p.Name, StringComparison.OrdinalIgnoreCase))
                    ?? throw new ToolInputException($"'layers' has {p.Name}: the object types are {string.Join(", ", CsiProMax.S2k.SapDxf.Kinds.Select(k => k.Kind))}.")] = p.Value.ToString();
        CsiProMax.S2k.SapDxf.View? view = null;
        if (a.TryGetProperty("view", out var v) && v.ValueKind == JsonValueKind.Object)
        {
            double[] Three(string key) => v.TryGetProperty(key, out var x) && x.ValueKind == JsonValueKind.Array && x.GetArrayLength() == 3 && x.EnumerateArray().All(n => n.ValueKind == JsonValueKind.Number)
                ? [.. x.EnumerateArray().Select(n => n.GetDouble())] : throw new ToolInputException($"'view' needs {key}, three numbers.");
            view = new(Three("at"), Three("right"), Three("up"), v.Number("near", 1e-3), v.Texts("labels").ToHashSet(StringComparer.OrdinalIgnoreCase));
        }
        var path = FilePath(a, ".dxf");
        CsiProMax.S2k.SapDxf.Result made;
        try { made = CsiProMax.S2k.SapDxf.Write(o.Model, layers, Selection(a), view); } catch (InvalidDataException x) { throw new ToolInputException(x.Message); }
        if (made.Written.Count == 0) throw new ToolInputException("There is nothing to draw: none of the model's objects are in the selection and the 2D view with a layer other than NONE. Click a 3D view first for the whole model.");
        Write(path, p => File.WriteAllText(p, made.Text, Encoding.ASCII));
        return new JsonObject
        {
            ["saved"] = path, ["written"] = new JsonObject(made.Written.Select(w => KeyValuePair.Create(w.Key, (JsonNode?)w.Value))),
            ["notes"] = new JsonArray(made.Notes.Select(n => (JsonNode)n).ToArray()),
        };
    }

    /// <summary>CSI's text table layout (as in .$et and .s2k files): TABLE: "name", then one line per row of Field=Value.</summary>
    public static string Text(string title, IEnumerable<ModelTable> tables) =>
        CsiTableText.Document("File " + title, tables.Select(t => CsiTableText.Table(t.Name,
            t.Rows.Select(row => (IReadOnlyList<(string Key, string Value)>)t.Fields.Select((f, i) => (f, i < row.Count ? row[i] : "")).Where(p => p.Item2.Length > 0).ToList()))));

    /// <summary>The tables for an Access database: each field is of the kind the program's own export gives it (<see cref="AccessFields"/>); one it
    /// does not know is a double where it holds numbers with a unit, else text. A value that is no number keeps its field as text.</summary>
    public static List<JetTable> ToAccess(IEnumerable<ModelTable> tables, string? program = null) => tables.Where(t => t.Fields.Count > 0).Select(t =>
    {
        double? N(string v) => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;
        var kinds = t.Fields.Select((f, i) =>
        {
            var kind = AccessFields.Of(program, t.Name, f) ?? (TableTools.Numeric(t, i) ? JetType.Double : JetType.Text);
            var values = t.Rows.Where(r => i < r.Count && r[i].Length > 0).Select(r => N(r[i]));
            if (kind == JetType.Long && !values.All(v => v is { } d && d == Math.Floor(d) && Math.Abs(d) <= int.MaxValue)) kind = JetType.Double;
            return kind == JetType.Double && values.Any(v => v is null) ? JetType.Text : kind;
        }).ToArray();
        return new JetTable(AccessFields.Name(program, t.Name), t.Fields.Select((f, i) => new JetColumn(f, kinds[i])).ToList(),
            t.Rows.Select(r => t.Fields.Select((_, i) => i >= r.Count || r[i].Length == 0 ? null : kinds[i] == JetType.Long ? (object?)(int)N(r[i])!.Value : kinds[i] == JetType.Double ? N(r[i]) : r[i]).ToArray()).ToList());
    }).ToList();

    /// <summary>An Access database's tables as the Engine's import takes them: every value as text, the numbers in full.</summary>
    public static List<ModelTable> FromAccess(IEnumerable<JetTable> tables) => tables.Select(t => new ModelTable(TableImport.KnownName(t.Name) ?? t.Name, t.Columns.Select(c => c.Name).ToList(), t.Columns.Select(_ => "").ToList(),
        t.Rows.Select(r => r.Select(v => v switch
        {
            null or byte[] => "",
            bool b => b ? "Yes" : "No",
            double d => d.ToString("R", CultureInfo.InvariantCulture),
            DateTime at => at.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            _ => Convert.ToString(v, CultureInfo.InvariantCulture) ?? "",
        }).ToList()).ToList())).ToList();

    /// <summary>The tables as XML: one element per table with its fields' units, one Row element per row.</summary>
    public static string Xml(string title, IEnumerable<ModelTable> tables)
    {
        var sb = new StringBuilder();
        using (var w = XmlWriter.Create(sb, new XmlWriterSettings { Indent = true, Encoding = Encoding.UTF8 }))
        {
            w.WriteStartElement("ETABSDatabaseTables");
            w.WriteAttributeString("Model", title);
            foreach (var t in tables)
            {
                w.WriteStartElement("Table");
                w.WriteAttributeString("Name", t.Name);
                w.WriteStartElement("Fields");
                for (var i = 0; i < t.Fields.Count; i++)
                {
                    w.WriteStartElement("Field");
                    w.WriteAttributeString("Name", t.Fields[i]);
                    if (i < t.Units.Count && t.Units[i].Length > 0) w.WriteAttributeString("Units", t.Units[i]);
                    w.WriteEndElement();
                }
                w.WriteEndElement();
                foreach (var row in t.Rows)
                {
                    w.WriteStartElement("Row");
                    for (var i = 0; i < t.Fields.Count && i < row.Count; i++)
                        if (row[i].Length > 0) w.WriteAttributeString(XmlConvert.EncodeLocalName(t.Fields[i]), row[i]);
                    w.WriteEndElement();
                }
                w.WriteEndElement();
            }
            w.WriteEndElement();
        }
        return sb.ToString().Replace("encoding=\"utf-16\"", "encoding=\"utf-8\"");
    }

    private static JsonNode WriteExport(JsonElement a, ICsiLink e)
    {
        Offline(e);
        var path = FilePath(a, "");
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (!GeometryExtensions.Contains(ext)) throw new ToolInputException($"write_export_file writes only {string.Join(", ", GeometryExtensions)} files, not {(ext.Length > 0 ? ext : "a file with no extension")}.");
        var text = a.Need("text");
        // A .dwg is binary: the page gives the drawing as DXF text (ETABS's Drawing Generator writes .DXF or .DWG), and
        // ACadSharp writes it out as a DWG.
        if (ext == ".dwg") Write(path, p => DxfToDwg(text, p));
        else Write(path, p => File.WriteAllText(p, text, new UTF8Encoding(false)));
        var answer = new JsonObject { ["saved"] = path, ["bytes"] = new FileInfo(path).Length };
        // Documentation to Word's "Open Word File after Documentation is Created", and Advanced Report Writer's: a document only.
        if (ext is ".rtf" or ".txt" or ".html" && Open(path, a) is { } opened) answer["opened"] = opened;
        return answer;
    }

    /// <summary>Writes DXF text as a DWG file (AutoCAD 2004 format).</summary>
    public static void DxfToDwg(string dxf, string path)
    {
        ACadSharp.CadDocument doc;
        try
        {
            using var ms = new MemoryStream(Encoding.UTF8.GetBytes(dxf));
            using var reader = new ACadSharp.IO.DxfReader(ms);
            doc = reader.Read();
        }
        catch (Exception ex)
        { throw new ToolInputException("The drawing for the .dwg is not DXF text that can be read: " + ex.Message); }
        // The page's DXF is R12 (no styles or block records); a new document carries AutoCAD's defaults, and the page's
        // entities (lines, texts, points, 3D faces) are copied into it on their layers.
        var dwg = new ACadSharp.CadDocument(ACadSharp.ACadVersion.AC1018);
        ACadSharp.Tables.Layer LayerOf(string name)
        {
            if (dwg.Layers.TryGetValue(name, out var have)) return have;
            var made = new ACadSharp.Tables.Layer(name);
            dwg.Layers.Add(made);
            return made;
        }
        foreach (var e in doc.Entities)
        {
            ACadSharp.Entities.Entity? copy = e switch
            {
                ACadSharp.Entities.Line l => new ACadSharp.Entities.Line { StartPoint = l.StartPoint, EndPoint = l.EndPoint },
                ACadSharp.Entities.TextEntity t => new ACadSharp.Entities.TextEntity { InsertPoint = t.InsertPoint, AlignmentPoint = t.AlignmentPoint, Height = t.Height, Value = t.Value, Rotation = t.Rotation, HorizontalAlignment = t.HorizontalAlignment },
                ACadSharp.Entities.Point pt => new ACadSharp.Entities.Point { Location = pt.Location },
                ACadSharp.Entities.Face3D f => new ACadSharp.Entities.Face3D { FirstCorner = f.FirstCorner, SecondCorner = f.SecondCorner, ThirdCorner = f.ThirdCorner, FourthCorner = f.FourthCorner },
                _ => null,
            };
            if (copy is null) continue;
            copy.Layer = LayerOf(e.Layer?.Name ?? "0");
            dwg.Entities.Add(copy);
        }
        using var writer = new ACadSharp.IO.DwgWriter(path, dwg);
        writer.Write();
    }

    /// <summary>The root element of the report contents file the Engine writes and reads back.</summary>
    public const string ReportContentsRoot = "ReportContents";

    /// <summary>File > Create Report: Export Report to Word (.docx from the report's Markdown) and Create XML Contents
    /// File (.xml, the report's items, checked to be XML with the Engine's root before it is written).</summary>
    private static JsonNode WriteReport(JsonElement a, ICsiLink e)
    {
        Offline(e);
        var word = a.Need("format").Equals("word", StringComparison.OrdinalIgnoreCase);
        if (!word && !a.Need("format").Equals("xml", StringComparison.OrdinalIgnoreCase)) throw new ToolInputException("'format' is word or xml.");
        var path = FilePath(a, word ? ".docx" : ".xml");
        var content = a.Need("content");
        if (word) Write(path, p => CsiProMax.Tools.OfficeDocx.Write(p, a.Text("title"), a.Text("subtitle"), content, false));
        else
        {
            System.Xml.Linq.XDocument doc;
            try { doc = System.Xml.Linq.XDocument.Parse(content); }
            catch (XmlException ex) { throw new ToolInputException("The report contents are not XML: " + ex.Message); }
            if (doc.Root?.Name.LocalName != ReportContentsRoot) throw new ToolInputException($"The report contents' root is {ReportContentsRoot}.");
            Write(path, p => File.WriteAllText(p, content, new UTF8Encoding(false)));
        }
        return new JsonObject { ["saved"] = path, ["bytes"] = new FileInfo(path).Length };
    }

    private static JsonNode ReadReportContents(JsonElement a, ICsiLink e)
    {
        Offline(e);
        var path = FilePath(a, "");
        if (!File.Exists(path)) throw new ToolInputException($"{path} was not found.");
        string text;
        try { text = File.ReadAllText(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { throw new EtabsException($"{path} could not be read: {ex.Message}"); }
        System.Xml.Linq.XDocument doc;
        try { doc = System.Xml.Linq.XDocument.Parse(text); }
        catch (XmlException ex) { throw new ToolInputException($"{Path.GetFileName(path)} is not XML: {ex.Message}"); }
        if (doc.Root?.Name.LocalName != ReportContentsRoot)
            throw new ToolInputException($"{Path.GetFileName(path)} is not a report contents file the Engine wrote (its root is {doc.Root?.Name.LocalName}, not {ReportContentsRoot}).");
        return new JsonObject { ["path"] = path, ["text"] = text };
    }
}
