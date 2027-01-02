using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;

namespace CsiProMax.Assistant.Tools;

/// <summary>The assistant's tools on the open ETABS model. Each works on many objects in one call.</summary>
public static class EtabsTools
{
    public const int DefaultRows = 100;

    public static IReadOnlyList<Tool> All { get; } =
    [
        new("get_model_context",
            $"The open {Csi.Name} model at a glance: file, units, stories with elevations, how many columns, beams, braces, floors and walls, the section, material, load pattern, load case and combination names, and what is selected. Call it once at the start of a conversation.",
            """{"type":"object","properties":{}}""", Ask.Never, (_, e) => Context(e)),

        new("query_objects",
            "Lists columns, beams, braces, floors or walls with their section, story and coordinates. Filter by kind, story, section, names, or what is selected. Gives the total count, counts by section, and up to 'limit' objects.",
            """
            {"type":"object","properties":{
              "kind":{"type":"string","enum":["column","beam","brace","floor","wall","all"],"description":"Default all."},
              "story":{"type":"string","description":"Frames only: the story name."},
              "section":{"type":"string"},
              "names":{"type":"array","items":{"type":"string"}},
              "selected_only":{"type":"boolean"},
              "limit":{"type":"integer","description":"How many objects to list (default 100). 0 gives counts only."}}}
            """, Ask.Never, Query),

        new("select_objects",
            $"Selects frames and areas in {Csi.Name} by name, so the engineer sees them highlighted.",
            """
            {"type":"object","properties":{
              "frames":{"type":"array","items":{"type":"string"}},
              "areas":{"type":"array","items":{"type":"string"}},
              "keep_selection":{"type":"boolean","description":"Add to what is selected. Default: the selection is cleared first."}}}
            """, Ask.Never, Select),

        new("list_tables",
            $"Lists {Csi.Name}'s own tables (the ones under Display > Show Tables): model definitions, assignments, analysis results, design results. Give 'contains' to search by name. Tables with no data are left out unless include_empty is true.",
            """{"type":"object","properties":{"contains":{"type":"string"},"include_empty":{"type":"boolean"}}}""", Ask.Never, ListTables),

        new("read_table",
            $"Reads one {Csi.Name} table by its name or key from list_tables: reactions, story drifts, modal periods, member forces, design summaries, section definitions and so on. Results need a finished analysis. Choose load cases or combinations for result tables, 'fields' to keep columns, 'where' to keep rows whose field equals a value, and offset/limit to page.",
            """
            {"type":"object","required":["table"],"properties":{
              "table":{"type":"string","description":"Table name or key, as list_tables gives it."},
              "cases":{"type":"array","items":{"type":"string"}},
              "combinations":{"type":"array","items":{"type":"string"}},
              "fields":{"type":"array","items":{"type":"string"}},
              "where":{"type":"object","description":"Field name to the value it must equal, e.g. {\"Story\":\"Story3\"}.","additionalProperties":{"type":"string"}},
              "offset":{"type":"integer"},"limit":{"type":"integer","description":"Rows to return (default 100)."}}}
            """, Ask.Never, ReadTable),

        new("add_columns",
            "Adds columns at plan points, one per story, each from the story below up to that story.",
            """
            {"type":"object","required":["points","section"],"properties":{
              "points":{"type":"array","description":"Plan points as [x, y].","items":{"type":"array","items":{"type":"number"}}},
              "stories":{"type":"array","items":{"type":"string"},"description":"Story names. Default: every story."},
              "section":{"type":"string","description":"A frame section name from get_model_context."}}}
            """, Ask.Changes, AddColumns, a => $"Add columns ({a.Text("section")}) at {Count(a, "points")} points"),

        new("add_beams",
            "Adds beams along plan lines at the elevation of each story given.",
            """
            {"type":"object","required":["lines","section"],"properties":{
              "lines":{"type":"array","description":"Each line as [x1, y1, x2, y2].","items":{"type":"array","items":{"type":"number"}}},
              "stories":{"type":"array","items":{"type":"string"},"description":"Story names. Default: every story."},
              "section":{"type":"string"}}}
            """, Ask.Changes, AddBeams, a => $"Add beams ({a.Text("section")}) on {Count(a, "lines")} lines"),

        new("add_slabs",
            "Adds floor slabs: each outline is a list of plan points, placed at the elevation of each story given.",
            """
            {"type":"object","required":["outlines","section"],"properties":{
              "outlines":{"type":"array","description":"Each outline as [[x, y], [x, y], ...], three points or more, in order.","items":{"type":"array","items":{"type":"array","items":{"type":"number"}}}},
              "stories":{"type":"array","items":{"type":"string"},"description":"Story names. Default: every story."},
              "section":{"type":"string","description":"A slab section name, or None for an area with no section where the program has one (its null area)."}}}
            """, Ask.Changes, AddSlabs, a => $"Add slabs ({a.Text("section")}), {Count(a, "outlines")} per story"),

        new("add_walls",
            "Adds walls along plan lines, one panel per story, each from the story below up to that story.",
            """
            {"type":"object","required":["lines","section"],"properties":{
              "lines":{"type":"array","description":"Each line as [x1, y1, x2, y2].","items":{"type":"array","items":{"type":"number"}}},
              "stories":{"type":"array","items":{"type":"string"},"description":"Story names. Default: every story."},
              "section":{"type":"string","description":"A wall section name, or None for an area with no section where the program has one (its null area)."}}}
            """, Ask.Changes, AddWalls, a => $"Add walls ({a.Text("section")}) on {Count(a, "lines")} lines"),

        new("set_section",
            "Gives frames (columns, beams, braces) or areas (floors, walls) another section.",
            """
            {"type":"object","required":["section"],"properties":{
              "frames":{"type":"array","items":{"type":"string"}},
              "areas":{"type":"array","items":{"type":"string"}},
              "section":{"type":"string"}}}
            """, Ask.Changes, SetSection, a => $"Change {Count(a, "frames") + Count(a, "areas")} objects to section {a.Text("section")}"),

        new("set_supports",
            "Sets supports: fixed, pinned or free. At named points, or at the bottom of every column and wall on the base (at_base).",
            """
            {"type":"object","required":["type"],"properties":{
              "type":{"type":"string","enum":["fixed","pinned","free"]},
              "points":{"type":"array","items":{"type":"string"}},
              "at_base":{"type":"boolean"}}}
            """, Ask.Changes, SetSupports, a => $"Set {a.Text("type")} supports"),

        new("add_load_pattern",
            $"Adds a load pattern ({Csi.Name} adds its load case with it).",
            """
            {"type":"object","required":["name","type"],"properties":{
              "name":{"type":"string"},
              "type":{"type":"string","description":"Dead, Super Dead, Live, Reducible Live, Roof Live, Seismic, Wind, Snow, Temperature, Notional or Other."},
              "self_weight":{"type":"number","description":"Self weight multiplier. Default 0."},
              "user_coefficient":{"type":"object","description":"Seismic only: an automatic lateral load by a base shear coefficient, V = C W, spread up the height with exponent K.",
                "properties":{"c":{"type":"number","description":"Base shear coefficient, e.g. 0.05."},"k":{"type":"number","description":"Height exponent. Default 1."},
                  "direction":{"type":"string","description":"X or Y. Default X."},"eccentricity":{"type":"number","description":"Accidental eccentricity ratio. Default 0.05."}}}}}
            """, Ask.Changes, AddPattern, a => $"Add load pattern {a.Text("name")} ({a.Text("type")})"),

        new("set_loads",
            "Puts a uniform gravity load on frames (force per length) or areas (force per area), in the model's units. Positive is down.",
            """
            {"type":"object","required":["pattern","value"],"properties":{
              "frames":{"type":"array","items":{"type":"string"}},
              "areas":{"type":"array","items":{"type":"string"}},
              "pattern":{"type":"string"},
              "value":{"type":"number"},
              "add":{"type":"boolean","description":"Add to the load already there. Default: replace it."}}}
            """, Ask.Changes, SetLoads, a => $"Load {Count(a, "frames") + Count(a, "areas")} objects with {a.Number("value", 0)} in {a.Text("pattern")}"),

        new("add_combination",
            "Adds a linear load combination from load cases and factors.",
            """
            {"type":"object","required":["name","cases"],"properties":{
              "name":{"type":"string"},
              "cases":{"type":"array","items":{"type":"object","required":["case","factor"],"properties":{"case":{"type":"string"},"factor":{"type":"number"}}}}}}
            """, Ask.Changes, AddCombo, a => $"Add combination {a.Text("name")}"),

        new("delete_objects",
            "Deletes frames and areas by name. The engineer is always asked first.",
            """{"type":"object","properties":{"frames":{"type":"array","items":{"type":"string"}},"areas":{"type":"array","items":{"type":"string"}}}}""",
            Ask.Always, Delete, a => "Delete " + string.Join(" and ", new[] { Plural(Count(a, "frames"), "frame"), Plural(Count(a, "areas"), "area") }.Where(t => t.Length > 0))),

        new("run_analysis",
            $"Runs the analysis in {Csi.Name} ({Csi.Name}'s own solver, on its license). The model must be saved. The engineer is always asked first. It can take a while.",
            """{"type":"object","properties":{}}""", Ask.Always,
            (_, e) => RunAnalysis(e), _ => "Run the analysis"),

        new("run_design",
            "Runs the design in the program after the analysis (the program's own design, on its licence): steel frame, concrete frame, composite beam and column, steel joist, shear wall, slab, steel connection (read from the model once it is saved), as the model has them, or the ones in 'kinds'. The engineer is always asked first. A kind whose design the API cannot start is listed with the menu to use instead. Then design_ratios and export_pack read the results.",
            """{"type":"object","properties":{"kinds":{"type":"array","items":{"type":"string","enum":["steel","concrete","composite","composite_column","joist","shear_wall","slab","shell","connection"]}}}}""",
            Ask.Always, (a, e) => DesignResults.RunDesign(e, a.Texts("kinds")), a => "Run the design" + (a.Texts("kinds") is { Count: > 0 } k ? " (" + string.Join(", ", k) + ")" : "")),

        new("save_model",
            $"Saves the model in {Csi.Name} under its current file name. The engineer is always asked first.",
            """{"type":"object","properties":{}}""", Ask.Always,
            (_, e) =>
            {
                e.Save();
                // The Engine's model read from an .EDB is saved into that file itself (OfflineEtabs.SaveIntoOpenedFile).
                var into = e is OfflineEtabs { Path.Length: 0, Model.OpenedFrom.Path: { Length: > 0 } edb } ? edb : null;
                var result = new JsonObject { ["saved"] = into ?? e.Info().File };
                if (e is OfflineEtabs { LastSave.Length: > 0 } o) result["note"] = o.LastSave;
                return result;
            }, _ => "Save the model"),

        .. ResultTools.All,
        .. StabilityTools.All,
    ];

    /// <summary>
    /// Runs the analysis and checks that the program finished it: an analysis that stops (an unstable model, a case that
    /// cannot run) leaves the model unlocked, and the program's API still answers 0 (ETABS 20 on the tester's PC, 0.4.53,
    /// 2026-11-26). Then what the program wrote in its analysis log beside the model is said.
    ///
    /// The other way round too: ETABS 23.2 answered other than 0 after an analysis its log ends with "ANALYSIS COMPLETE"
    /// (timed Run of a small model on Ahmed's PC, 2026-12-23), and the Run threw the results away. The program's own
    /// status of each load case then decides: every case set to run finished, and the model locked, is an analysis done.
    /// </summary>
    internal static JsonNode RunAnalysis(ICsiLink e)
    {
        var also = "";
        try { e.RunAnalysis(); }
        catch (EtabsException ex) when (ex.AnalysisAnswer is { } answer)
        {
            var (cases, open) = CasesNotFinished(e);
            if (cases == 0 || open.Count > 0 || !e.Info().Locked)
                throw new EtabsException(ex.Message + (cases == 0 ? " The status of its load cases could not be read." : open.Count > 0 ? $" Not finished: {string.Join(", ", open.Take(12))}{(open.Count > 12 ? $" and {open.Count - 12} more" : "")}." : " The model is not locked, so it holds no analysis."));
            also = $"{e.Program.Name} answered {answer} to the run, but its own status says all {cases} load cases set to run finished, and the model is locked with their results.";
        }
        if (also.Length > 0) return new JsonObject { ["done"] = true, ["note"] = also, ["answered"] = also };
        ModelInfo info;
        try { info = e.Info(); }
        catch (EtabsException) { return new JsonObject { ["done"] = true, ["note"] = "The analysis ran. Read results with read_table." }; }
        if (info.Locked || e is MemoryEtabs or OfflineEtabs) return new JsonObject { ["done"] = true, ["note"] = "The analysis ran. Read results with read_table." };
        throw new EtabsException($"{e.Program.Name} was asked to run the analysis and answered, but did not finish it: the model is not analysed (not locked). " + AnalysisLog(info.File));
    }

    /// <summary>How many load cases the program is set to run, and those whose own status is not "finished" (4). No cases when it cannot say.</summary>
    internal static (int Cases, List<string> NotFinished) CasesNotFinished(ICsiLink e)
    {
        try
        {
            return ((int, List<string>))e.Raw("read the status of the load cases", m =>
            {
                int n = 0, r = 0; string[] names = [], flagged = []; int[] status = []; bool[] run = [];
                if (Convert.ToInt32(m.Analyze.GetCaseStatus(ref n, ref names, ref status)) != 0) return (0, new List<string>());
                // A case set not to run is not waited for; when the program does not say which are, every case is.
                var off = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    if (Convert.ToInt32(m.Analyze.GetRunCaseFlag(ref r, ref flagged, ref run)) == 0)
                        for (var i = 0; i < Math.Min(flagged?.Length ?? 0, run?.Length ?? 0); i++) if (!run![i]) off.Add(flagged![i]);
                }
                catch (Exception ex) when (ex is not (OutOfMemoryException or System.Runtime.InteropServices.COMException)) { off.Clear(); }
                var set = Enumerable.Range(0, Math.Min(names?.Length ?? 0, status?.Length ?? 0)).Where(i => !off.Contains(names![i])).ToList();
                return (set.Count, set.Where(i => status![i] != 4).Select(i => names![i] + (status![i] switch { 1 => " (not run)", 2 => " (could not start)", 3 => " (stopped)", var s => $" (status {s})" })).ToList());
            })!;
        }
        catch (Exception ex) when (ex is EtabsException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { return (0, []); }
    }

    /// <summary>
    /// The load cases the program holds no finished analysis of, by its own status (a case set not to run); none when it cannot
    /// say. SAP2000's own model with MODAL set not to run was asked for it by eight calls, and the Run Report named them as
    /// results that were not read (the PC check of 2026-12-30).
    /// </summary>
    internal static HashSet<string> CasesWithoutResults(ICsiLink e)
    {
        try
        {
            return (HashSet<string>)e.Raw("read the status of the load cases", m =>
            {
                int n = 0; string[] names = []; int[] status = [];
                var off = new HashSet<string>(StringComparer.Ordinal);
                if (Convert.ToInt32(m.Analyze.GetCaseStatus(ref n, ref names, ref status)) == 0)
                    for (var i = 0; i < Math.Min(names?.Length ?? 0, status?.Length ?? 0); i++) if (status![i] is 1 or 2 or 3) off.Add(names![i]);
                return off;
            })!;
        }
        catch (Exception ex) when (ex is EtabsException or InvalidOperationException or NotSupportedException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { return []; }
    }

    /// <summary>The lines of the program's analysis log (name.LOG or name.OUT beside the model) that say what went wrong, or where to look.</summary>
    internal static string AnalysisLog(string modelFile)
    {
        if (modelFile.Length == 0) return "The model has no file, so the analysis log could not be read.";
        var stem = Path.Combine(Path.GetDirectoryName(modelFile) ?? "", Path.GetFileNameWithoutExtension(modelFile));
        foreach (var ext in new[] { ".LOG", ".log", ".OUT", ".out" })
        {
            var file = stem + ext;
            if (!File.Exists(file)) continue;
            string[] lines;
            try { using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); using var reader = new StreamReader(stream); lines = reader.ReadToEnd().Split('\n'); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return $"Its analysis log {Path.GetFileName(file)} could not be read ({ex.Message})."; }
            var said = AnalysisTrouble(lines);
            return $"Its analysis log {Path.GetFileName(file)} says: " + string.Join(" | ", said);
        }
        return $"No analysis log ({Path.GetFileName(stem)}.LOG) was found beside the model.";
    }

    /// <summary>The log lines that name a problem (error, warning, unstable, terminated...), else its last lines.</summary>
    internal static List<string> AnalysisTrouble(IReadOnlyList<string> lines)
    {
        string[] words = ["error", "warning", "unstable", "instabilit", "terminat", "abort", "not run", "singular", "failed", "cannot", "negative"];
        var trimmed = lines.Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        var bad = trimmed.Where(l => words.Any(w => l.Contains(w, StringComparison.OrdinalIgnoreCase))).Distinct().Take(15).ToList();
        return bad.Count > 0 ? bad : trimmed.TakeLast(8).ToList();
    }

    private static string Plural(int count, string word) => count == 0 ? "" : count == 1 ? "1 " + word : $"{count} {word}s";

    private static int Count(JsonElement a, string name) =>
        a.ValueKind == JsonValueKind.Object && a.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array ? v.GetArrayLength() : 0;

    private static JsonArray List(IEnumerable<string> names) => new(names.Select(n => (JsonNode)n).ToArray());

    private static JsonNode Context(ICsiLink e)
    {
        var info = e.Info();
        var frames = e.Frames();
        var areas = e.Areas();
        var selected = e.Selected();
        return new JsonObject
        {
            ["file"] = info.File,
            // The program the model is open in, by its own name: this tool answers in ETABS, SAFE and SAP2000 alike.
            ["program"] = e is OfflineEtabs ? "CSI ProMax Modeler" : e.Program.Name,
            ["version"] = info.Version,
            ["units"] = new JsonObject { ["force"] = info.Force, ["length"] = info.Length, ["temperature"] = info.Temperature },
            ["locked"] = info.Locked,
            ["stories"] = new JsonArray(e.Stories().Select(s => (JsonNode)new JsonObject { ["name"] = s.Name, ["elevation"] = Args.Round(s.Elevation), ["height"] = Args.Round(s.Height) }).ToArray()),
            ["counts"] = new JsonObject
            {
                ["columns"] = frames.Count(f => f.Kind == "column"), ["beams"] = frames.Count(f => f.Kind == "beam"), ["braces"] = frames.Count(f => f.Kind == "brace"),
                ["floors"] = areas.Count(a => a.Kind == "floor"), ["walls"] = areas.Count(a => a.Kind == "wall"),
            },
            ["frame_sections"] = List(e.FrameSections()),
            ["slab_and_wall_sections"] = List(e.AreaSections()),
            ["materials"] = List(e.Materials()),
            ["load_patterns"] = new JsonArray(e.LoadPatterns().Select(p => (JsonNode)new JsonObject { ["name"] = p.Name, ["type"] = p.Type, ["self_weight"] = p.SelfWeight }).ToArray()),
            ["load_cases"] = List(e.LoadCases()),
            ["combinations"] = List(e.Combos()),
            ["selected"] = new JsonArray(selected.Take(200).Select(s => (JsonNode)new JsonObject { ["kind"] = s.Kind, ["name"] = s.Name }).ToArray()),
            ["selected_count"] = selected.Count,
        };
    }

    private static JsonNode Query(JsonElement a, ICsiLink e)
    {
        var kind = a.Text("kind", "all");
        var story = a.Text("story");
        var section = a.Text("section");
        var names = a.Texts("names").ToHashSet(StringComparer.OrdinalIgnoreCase);
        var limit = a.Whole("limit", DefaultRows);
        HashSet<string>? selectedFrames = null, selectedAreas = null;
        if (a.Flag("selected_only"))
        {
            var selected = e.Selected();
            selectedFrames = selected.Where(s => s.Kind == "frame").Select(s => s.Name).ToHashSet();
            selectedAreas = selected.Where(s => s.Kind == "area").Select(s => s.Name).ToHashSet();
        }
        var rows = new List<(string Section, JsonObject Row)>();
        if (kind is "all" or "column" or "beam" or "brace")
            foreach (var f in e.Frames())
            {
                if (kind != "all" && f.Kind != kind) continue;
                if (story.Length > 0 && !string.Equals(f.Story, story, StringComparison.OrdinalIgnoreCase)) continue;
                if (section.Length > 0 && !string.Equals(f.Section, section, StringComparison.OrdinalIgnoreCase)) continue;
                if (names.Count > 0 && !names.Contains(f.Name)) continue;
                if (selectedFrames is not null && !selectedFrames.Contains(f.Name)) continue;
                var length = Math.Sqrt(Math.Pow(f.X2 - f.X1, 2) + Math.Pow(f.Y2 - f.Y1, 2) + Math.Pow(f.Z2 - f.Z1, 2));
                rows.Add((f.Section, new JsonObject
                {
                    ["name"] = f.Name, ["kind"] = f.Kind, ["section"] = f.Section, ["story"] = f.Story, ["length"] = Args.Round(length),
                    ["from"] = new JsonArray(Args.Round(f.X1), Args.Round(f.Y1), Args.Round(f.Z1)), ["to"] = new JsonArray(Args.Round(f.X2), Args.Round(f.Y2), Args.Round(f.Z2)),
                }));
            }
        if (story.Length == 0 && kind is "all" or "floor" or "wall")
            foreach (var area in e.Areas())
            {
                if (kind != "all" && area.Kind != kind) continue;
                if (section.Length > 0 && !string.Equals(area.Section, section, StringComparison.OrdinalIgnoreCase)) continue;
                if (names.Count > 0 && !names.Contains(area.Name)) continue;
                if (selectedAreas is not null && !selectedAreas.Contains(area.Name)) continue;
                rows.Add((area.Section, new JsonObject
                {
                    ["name"] = area.Name, ["kind"] = area.Kind, ["section"] = area.Section,
                    ["corners"] = new JsonArray(area.Corners.Select(c => (JsonNode)new JsonArray(Args.Round(c.X), Args.Round(c.Y), Args.Round(c.Z))).ToArray()),
                }));
            }
        var result = new JsonObject
        {
            ["count"] = rows.Count,
            ["by_section"] = new JsonObject(rows.GroupBy(r => r.Section).OrderByDescending(g => g.Count()).Select(g => KeyValuePair.Create(g.Key.Length > 0 ? g.Key : "(none)", (JsonNode?)g.Count()))),
            ["objects"] = new JsonArray(rows.Take(Math.Max(0, limit)).Select(r => (JsonNode)r.Row).ToArray()),
        };
        if (rows.Count > limit && limit > 0) result["note"] = $"Showing {limit} of {rows.Count}. Narrow the filter, or raise limit.";
        if (story.Length > 0 && kind is "all" or "floor" or "wall") result["areas_note"] = "Floors and walls are not filtered by story: ask without story and use the corner elevations.";
        return result;
    }

    private static JsonNode Select(JsonElement a, ICsiLink e)
    {
        if (!a.Flag("keep_selection")) e.ClearSelection();
        var frames = a.Texts("frames");
        var areas = a.Texts("areas");
        var failed = new JsonArray();
        var done = 0;
        foreach (var (kind, name) in frames.Select(f => ("frame", f)).Concat(areas.Select(x => ("area", x))))
            try { e.Select(kind, name); done++; }
            catch (EtabsException ex) { failed.Add($"{name}: {ex.Message}"); }
        e.Refresh();
        return new JsonObject { ["selected"] = done, ["failed"] = failed };
    }

    private static JsonNode ListTables(JsonElement a, ICsiLink e)
    {
        var contains = a.Text("contains");
        var all = a.Flag("include_empty");
        var tables = e.Tables().Where(t => (all || !t.Empty) && (contains.Length == 0 || t.Name.Contains(contains, StringComparison.OrdinalIgnoreCase) || t.Key.Contains(contains, StringComparison.OrdinalIgnoreCase))).ToList();
        return new JsonObject { ["count"] = tables.Count, ["tables"] = List(tables.Take(400).Select(t => t.Key == t.Name ? t.Name : $"{t.Name} [{t.Key}]")) };
    }

    private static JsonNode ReadTable(JsonElement a, ICsiLink e)
    {
        var asked = a.Need("table");
        var known = e.Tables();
        var table = known.FirstOrDefault(t => string.Equals(t.Key, asked, StringComparison.OrdinalIgnoreCase) || string.Equals(t.Name, asked, StringComparison.OrdinalIgnoreCase));
        if (table is null && asked.Trim().Length > 0)
        {
            // A table the program's list leaves out may still be read by its key (ETABS 23's "Story Definitions", 0.4.59).
            try { if (e.ReadTable(asked.Trim(), a.Texts("cases") is { Count: > 0 } c ? c : null, a.Texts("combinations") is { Count: > 0 } k ? k : null) is { Fields.Count: > 0, Rows.Count: > 0 }) table = new TableName(asked.Trim(), asked.Trim(), false, -1); }
            catch (Exception ex) when (ex is EtabsException or InvalidOperationException or ArgumentException or System.Runtime.InteropServices.COMException) { /* not a table of the program's */ }
        }
        if (table is null)
        {
            var close = known.Where(t => t.Name.Contains(asked, StringComparison.OrdinalIgnoreCase)).Take(8).Select(t => t.Name).ToList();
            throw new ToolInputException($"There is no table '{asked}'." + (close.Count > 0 ? " Close names: " + string.Join("; ", close) + "." : " Find it with list_tables."));
        }
        var data = e.ReadTable(table.Key, a.Texts("cases"), a.Texts("combinations"));
        var fields = data.Fields.ToList();
        IEnumerable<string[]> rows = data.Rows;
        if (a.TryGetProperty("where", out var where) && where.ValueKind == JsonValueKind.Object)
            foreach (var rule in where.EnumerateObject())
            {
                var at = fields.FindIndex(f => string.Equals(f, rule.Name, StringComparison.OrdinalIgnoreCase));
                if (at < 0) throw new ToolInputException($"The table has no field '{rule.Name}'. Its fields: {string.Join(", ", fields)}.");
                var value = rule.Value.ToString();
                rows = rows.Where(r => string.Equals(r[at], value, StringComparison.OrdinalIgnoreCase));
            }
        var keep = Enumerable.Range(0, fields.Count).ToList();
        var wanted = a.Texts("fields");
        if (wanted.Count > 0)
        {
            keep = wanted.Select(w => fields.FindIndex(f => string.Equals(f, w, StringComparison.OrdinalIgnoreCase))).ToList();
            if (keep.Contains(-1)) throw new ToolInputException($"The table has no field '{wanted[keep.IndexOf(-1)]}'. Its fields: {string.Join(", ", fields)}.");
        }
        var matched = rows.ToList();
        var offset = Math.Max(0, a.Whole("offset", 0));
        var limit = Math.Max(1, a.Whole("limit", DefaultRows));
        var result = new JsonObject
        {
            ["table"] = table.Name,
            ["fields"] = List(keep.Select(i => fields[i])),
            ["row_count"] = matched.Count,
            ["rows"] = new JsonArray(matched.Skip(offset).Take(limit).Select(r => (JsonNode)List(keep.Select(i => r[i]))).ToArray()),
        };
        if (matched.Count > offset + limit) result["note"] = $"Rows {offset + 1} to {offset + limit} of {matched.Count}. Pass offset={offset + limit} for the next ones.";
        if (matched.Count == 0 && data.Rows.Count == 0) result["note"] = "The table is empty. Result tables need a finished analysis and a load case or combination chosen.";
        return result;
    }

    /// <summary>
    /// The stories to work on, each with the elevation below it. Beams and slabs (<paramref name="atBase"/>) also go on
    /// the base level when it is named, as grade beams or a mat; with no stories named they go on every story above
    /// it. Columns and walls run from the story below, so the base level is no place for them, and they say so.
    /// </summary>
    private static List<(StoryRow Story, double Below)> Levels(JsonElement a, ICsiLink e, bool atBase = false)
    {
        var stories = e.Stories();
        if (stories.Count < 2) throw new ToolInputException("The model has no stories yet.");
        var wanted = a.Texts("stories");
        var first = atBase && wanted.Count > 0 ? 0 : 1;
        var levels = new List<(StoryRow, double)>();
        for (var i = first; i < stories.Count; i++)
            // The base of each tower after the first in the list has no height (the Engine's model with several towers).
            if (wanted.Count == 0 ? i == 0 || stories[i].Height > 0 : (atBase || i == 0 || stories[i].Height > 0) && wanted.Contains(stories[i].Name, StringComparer.OrdinalIgnoreCase)) levels.Add((stories[i], stories[Math.Max(0, i - 1)].Elevation));
        var unknown = wanted.Where(w => !stories.Skip(first).Any(s => string.Equals(s.Name, w, StringComparison.OrdinalIgnoreCase))).ToList();
        if (unknown.Count == 1 && string.Equals(unknown[0], stories[0].Name, StringComparison.OrdinalIgnoreCase))
            throw new ToolInputException($"{stories[0].Name} is the bottom level, with no story below it: columns and walls run up from the story below, so they go on {stories[1].Name} or above. Beams, slabs and joints can go on {stories[0].Name}.");
        if (unknown.Count > 0) throw new ToolInputException($"No story named {string.Join(", ", unknown)}. The stories are: {string.Join(", ", stories.Skip(first).Select(s => s.Name))}.");
        return levels;
    }

    private static bool SapNone(JsonElement a, ICsiLink e) =>
        string.Equals(a.Need("section"), "None", StringComparison.OrdinalIgnoreCase)
        && (e.Program.Key == CsiProgram.Sap2000.Key || e is OfflineEtabs { Model.Target: "sap2000" });

    private static string Section(JsonElement a, IReadOnlyList<string> known, string what)
    {
        var section = a.Need("section");
        return known.FirstOrDefault(k => string.Equals(k, section, StringComparison.OrdinalIgnoreCase))
            ?? throw new ToolInputException($"There is no {what} section '{section}'. The model has: {string.Join(", ", known)}.");
    }

    /// <summary>Property None of ETABS's Draw Floor: a level area with no section, its null area (F6 of refused-3, 2026-12-31).</summary>
    internal static bool NoSection(JsonElement a, ICsiLink e) => (e is OfflineEtabs own ? own.Model.Target is "" or "etabs" or "safe" : e.Program.Key == CsiProgram.Etabs.Key) && string.Equals(a.Text("section"), "None", StringComparison.OrdinalIgnoreCase);

    private static (double X1, double Y1, double X2, double Y2) Line(JsonElement l)
    {
        if (l.ValueKind != JsonValueKind.Array || l.GetArrayLength() < 4) throw new ToolInputException("A line is [x1, y1, x2, y2].");
        return (l[0].GetDouble(), l[1].GetDouble(), l[2].GetDouble(), l[3].GetDouble());
    }

    private static JsonNode Added(ICsiLink e, List<string> names, string what)
    {
        e.Refresh();
        return new JsonObject { ["added"] = names.Count, ["what"] = what, ["names"] = List(names.Take(300)) };
    }

    /// <summary>What is drawn meanwhile goes on this story's tower: a level of another tower can be at the same height.</summary>
    private static IDisposable? On(ICsiLink e, StoryRow story) => (e as OfflineEtabs)?.DrawOn(story.Name);

    private static JsonNode AddColumns(JsonElement a, ICsiLink e)
    {
        var section = Section(a, e.FrameSections(), "frame");
        var points = a.Items("points").Select(p => p.Point()).ToList();
        var names = new List<string>();
        foreach (var (story, below) in Levels(a, e))
            using (On(e, story)) foreach (var (x, y) in points) names.Add(e.AddFrame(x, y, below, x, y, story.Elevation, section));
        return Added(e, names, "columns");
    }

    private static JsonNode AddBeams(JsonElement a, ICsiLink e)
    {
        var section = Section(a, e.FrameSections(), "frame");
        var lines = a.Items("lines").Select(Line).ToList();
        var names = new List<string>();
        foreach (var (story, _) in Levels(a, e, atBase: true))
            using (On(e, story)) foreach (var l in lines) names.Add(e.AddFrame(l.X1, l.Y1, story.Elevation, l.X2, l.Y2, story.Elevation, section));
        return Added(e, names, "beams");
    }

    private static JsonNode AddSlabs(JsonElement a, ICsiLink e)
    {
        var section = NoSection(a, e) ? "None" : Section(a, e.AreaSections(), "slab");
        var outlines = a.Items("outlines").Select(o => o.EnumerateArray().Select(p => p.Point()).ToList()).ToList();
        if (outlines.Any(o => o.Count < 3)) throw new ToolInputException("A slab outline needs three points or more.");
        if (outlines.Any(o => o.Select(p => (Math.Round(p.X, 6), Math.Round(p.Y, 6))).Distinct().Count() < o.Count)) throw new ToolInputException("A slab outline has the same point twice.");
        var names = new List<string>();
        foreach (var (story, _) in Levels(a, e, atBase: true))
            using (On(e, story)) foreach (var outline in outlines) names.Add(e.AddArea(outline.Select(p => (p.X, p.Y, story.Elevation)).ToList(), section));
        return Added(e, names, "slabs");
    }

    private static JsonNode AddWalls(JsonElement a, ICsiLink e)
    {
        var section = NoSection(a, e) ? "None" : Section(a, e.AreaSections(), "wall");
        var lines = a.Items("lines").Select(Line).ToList();
        var names = new List<string>();
        foreach (var (story, below) in Levels(a, e))
            using (On(e, story)) foreach (var l in lines)
                names.Add(e.AddArea([(l.X1, l.Y1, below), (l.X2, l.Y2, below), (l.X2, l.Y2, story.Elevation), (l.X1, l.Y1, story.Elevation)], section));
        return Added(e, names, "walls");
    }

    /// <summary>Runs one step per name, keeps going after a failure, and reports each one that failed.</summary>
    private static JsonNode Each(ICsiLink e, IEnumerable<(string Name, Action Step)> steps)
    {
        var failed = new JsonArray();
        var done = 0;
        foreach (var (name, step) in steps)
            try { step(); done++; }
            catch (EtabsException ex) { failed.Add($"{name}: {ex.Message}"); }
        e.Refresh();
        return new JsonObject { ["done"] = done, ["failed"] = failed };
    }

    private static JsonNode SetSection(JsonElement a, ICsiLink e)
    {
        var frames = a.Texts("frames");
        var areas = a.Texts("areas");
        if (frames.Count + areas.Count == 0) throw new ToolInputException("Give 'frames' or 'areas' to change.");
        // SAP2000's Assign Frame Sections / Assign Area Sections list "None" (no section) beside the names (Ahmed 2026-12-14,
        // forms recount): SAP2000 takes it.
        var none = SapNone(a, e);
        var frameSection = frames.Count == 0 ? "" : none || areas.Count == 0 && NoSection(a, e) ? "None" : Section(a, e.FrameSections(), "frame");
        // ETABS's Shell Assignment - Slab Section > None, and a slab section on an area that has none: it takes a label of the other
        // kind (N3 to N5 of refused-4, 2027-01-01). On a model in the Engine the areas of one call change together.
        var noArea = frames.Count == 0 && NoSection(a, e);
        if (frames.Count == 0 && e is OfflineEtabs { Model.Target: "" or "etabs" or "safe" } open)
        {
            var named = areas.Select(x => x.LastIndexOf('@') is var at and > 0 ? (x[..at], x[(at + 1)..]) : (x, "")).ToList();
            if (named.TrueForAll(x => open.Model.AreaOn(x.Item1, x.Item2) is not null) && (noArea || named.Exists(x => open.Model.AreaOn(x.Item1, x.Item2) is { Section: "None" } n && !Model.SlabDefs.IsOpening(n))))
            {
                var given = noArea ? "None" : Section(a, e.AreaSections(), "slab or wall");
                try
                {
                    var now = open.Edit(m => Model.NoSectionAreas.SetSection(m, named, given));
                    e.Refresh();
                    return new JsonObject { ["done"] = areas.Count, ["failed"] = new JsonArray(), ["areas"] = new JsonArray(now.Select(n => (JsonNode)(n.Label + "@" + n.Story)).ToArray()) };
                }
                catch (ArgumentException ex) { throw new ToolInputException(ex.Message); }
            }
        }
        // Assign > Frame > Section Property > None: each frame becomes a null line under a label of its own (F06 of refused-5, 2027-01-01).
        if (areas.Count == 0 && NoSection(a, e) && e is OfflineEtabs mine)
        {
            var named = frames.Select(x => x.LastIndexOf('@') is var at and > 0 ? (x[..at], x[(at + 1)..]) : (x, "")).ToList();
            foreach (var (label, story) in named) if (mine.Model.LineOn(label, story) is null) throw new ToolInputException($"There is no frame '{label}@{story}' in the model.");
            try
            {
                var now = mine.Edit(m => named.Select(x => Model.NullFrames.TakeSection(m, x.Item1, x.Item2)).ToList());
                e.Refresh();
                return new JsonObject { ["done"] = frames.Count, ["failed"] = new JsonArray(), ["frames"] = new JsonArray(now.Select(n => (JsonNode)(n.Label + "@" + n.Story)).ToArray()) };
            }
            catch (ArgumentException ex) { throw new ToolInputException(ex.Message); }
        }
        var areaSection = areas.Count == 0 ? "" : none || noArea ? "None" : Section(a, e.AreaSections(), "slab or wall");
        // ETABS 23 answers "done" to a section set on a frame or area that is not there (field test of 0.4.9,
        // 2026-11-25), so the names are checked against the model first and a missing one is reported as failed.
        // The Engine's own model finds one object by its name; the list of all of a tower's 51,240 frames took a third of an edit (2026-12-31).
        var own = e as OfflineEtabs;
        var knownFrames = own is null && frames.Count > 0 ? e.Frames().Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase) : [];
        var knownAreas = own is null && areas.Count > 0 ? e.Areas().Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase) : [];
        return Each(e, frames.Select(f => (f, (Action)(() =>
            {
                if (!(own is not null ? own.HasFrame(f) : knownFrames.Contains(f))) throw new EtabsException($"there is no frame '{f}' in the model.");
                e.SetFrameSection(f, frameSection);
            })))
            .Concat(areas.Select(x => (x, (Action)(() =>
            {
                if (!(own is not null ? own.HasArea(x) : knownAreas.Contains(x))) throw new EtabsException($"there is no slab or wall '{x}' in the model.");
                e.SetAreaSection(x, areaSection);
            })))));
    }

    private static JsonNode SetSupports(JsonElement a, ICsiLink e)
    {
        var type = a.Need("type");
        bool[] restraint = type switch
        {
            "fixed" => [true, true, true, true, true, true],
            "pinned" => [true, true, true, false, false, false],
            "free" => [false, false, false, false, false, false],
            _ => throw new ToolInputException("type is fixed, pinned or free."),
        };
        var points = a.Texts("points");
        if (a.Flag("at_base"))
        {
            var stories = e.Stories();
            var baseZ = stories.Count > 0 ? stories[0].Elevation : 0;
            // With several towers in the Engine's model, each object stands on its own tower's base.
            var towers = e is OfflineEtabs link && CsiProMax.Model.Towers.Several(link.Model) ? link.Model : null;
            double Foot(string name) => towers is not null && towers.StoryIndex(name[(name.LastIndexOf('@') + 1)..]) is >= 0 and var at ? towers.Elevation(towers.BaseOf(at)) : baseZ;
            var ends = new List<(double X, double Y)>();
            foreach (var f in e.Frames().Where(f => f.Kind != "beam"))
            {
                if (Math.Abs(f.Z1 - Foot(f.Name)) < 1e-6) ends.Add((f.X1, f.Y1));
                if (Math.Abs(f.Z2 - Foot(f.Name)) < 1e-6) ends.Add((f.X2, f.Y2));
            }
            foreach (var w in e.Areas().Where(w => w.Kind == "wall"))
                ends.AddRange(w.Corners.Where(c => Math.Abs(c.Z - Foot(w.Name)) < 1e-6).Select(c => (c.X, c.Y)));
            points.AddRange(e.Points().Where(p => Math.Abs(p.Z - Foot(p.Name)) < 1e-6 && ends.Any(x => Math.Abs(x.X - p.X) < 1e-6 && Math.Abs(x.Y - p.Y) < 1e-6)).Select(p => p.Name));
        }
        points = points.Distinct().ToList();
        if (points.Count == 0) throw new ToolInputException("No points: give 'points', or at_base with columns or walls standing on the base.");
        return Each(e, points.Select(p => (p, (Action)(() => e.SetRestraint(p, restraint)))));
    }

    private static JsonNode AddPattern(JsonElement a, ICsiLink e)
    {
        var name = a.Need("name");
        if (e.LoadPatterns().Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))) throw new ToolInputException($"The load pattern '{name}' is already there.");
        var type = a.Need("type");
        JsonElement? coefficient = a.ValueKind == JsonValueKind.Object && a.TryGetProperty("user_coefficient", out var uc) && uc.ValueKind == JsonValueKind.Object ? uc : null;
        if (coefficient is not null && !string.Equals(type, "Seismic", StringComparison.OrdinalIgnoreCase))
            throw new ToolInputException("user_coefficient is for a Seismic pattern only.");
        double c = 0, k = 1, ecc = 0.05; var dir = "X";
        if (coefficient is { } co)
        {
            c = co.Number("c");
            if (c <= 0) throw new ToolInputException("user_coefficient.c is the base shear coefficient, above 0 (e.g. 0.05).");
            k = co.Number("k", 1); ecc = co.Number("eccentricity", 0.05); dir = co.Text("direction", "X").Trim().ToUpperInvariant();
            if (dir is not ("X" or "Y")) throw new ToolInputException("user_coefficient.direction is X or Y.");
        }
        e.AddLoadPattern(name, type, a.Number("self_weight", 0));
        var result = new JsonObject { ["added"] = name };
        if (coefficient is not null && e is not (ComEtabs or Sap2000.SapLink))
            result["note"] = "The automatic lateral load is set only in the running program: open the model there and add it again.";
        else if (coefficient is not null)
        {
            var missing = false;
            e.Raw("define the seismic load", m =>
            {
                int answer;
                try
                {
                    // SAP2000 26: SetUserCoefficient(Name, DirFlag, Eccen, UserZ, TopZ, BottomZ, C, K); DirFlag 1 is X, 2 is Y.
                    answer = Convert.ToInt32(m.LoadPatterns.AutoSeismic.SetUserCoefficient(name, dir == "X" ? 1 : 2, ecc, false, 0.0, 0.0, c, k));
                }
                catch (Exception ex) when (ex is MissingMethodException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { missing = true; return null; }
                if (answer != 0) throw new EtabsException($"{e.Program.Name} refused the user coefficient for {name}.");
                return null;
            });
            if (!missing)
            {
                result["lateral"] = $"user coefficient C = {c.ToString(System.Globalization.CultureInfo.InvariantCulture)}, K = {k.ToString(System.Globalization.CultureInfo.InvariantCulture)}, direction {dir}, eccentricity {ecc.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
                return result;
            }
            // ETABS 23's API has no user coefficient (its ETABSv1.dll, 0.4.15 to 0.4.17 field tests): its table
            // "Auto Seismic - User Coefficient" takes it. When the table does not either, the pattern is kept with no
            // automatic load and the answer says how to set it: an ASCE 7-16 load with made-up values (R, Ss, S1, site
            // class) in its place would be a seismic load nobody asked for.
            try
            {
                result["lateral"] = EtabsLateral.UserCoefficient(e, name, dir, ecc, c, k);
                result["set_by"] = "the table Auto Seismic - User Coefficient";
            }
            catch (EtabsException first)
            {
                result["note"] = $"{e.Program.Name} added {name} as a Seismic pattern but took no automatic seismic load ({first.Message}). " +
                                 $"Set it in {e.Program.Name}: Define > Load Patterns, select {name}, Modify Lateral Load, User Coefficient (C = {c.ToString(System.Globalization.CultureInfo.InvariantCulture)}, K = {k.ToString(System.Globalization.CultureInfo.InvariantCulture)}, direction {dir}), or give its load with joint forces.";
                result["why_not_user_coefficient"] = first.Message;
                return result;
            }
        }
        return result;
    }

    private static JsonNode SetLoads(JsonElement a, ICsiLink e)
    {
        var pattern = a.Need("pattern");
        var known = e.LoadPatterns().Select(p => p.Name).ToList();
        pattern = known.FirstOrDefault(k => string.Equals(k, pattern, StringComparison.OrdinalIgnoreCase))
            ?? throw new ToolInputException($"There is no load pattern '{pattern}'. The model has: {string.Join(", ", known)}.");
        var value = a.Number("value");
        var replace = !a.Flag("add");
        var frames = a.Texts("frames");
        var areas = a.Texts("areas");
        if (frames.Count + areas.Count == 0) throw new ToolInputException("Give 'frames' or 'areas' to load.");
        return Each(e, frames.Select(f => (f, (Action)(() => e.SetFrameLoad(f, pattern, value, replace))))
            .Concat(areas.Select(x => (x, (Action)(() => e.SetAreaLoad(x, pattern, value, replace))))));
    }

    private static JsonNode AddCombo(JsonElement a, ICsiLink e)
    {
        var name = a.Need("name");
        if (e.Combos().Any(c => string.Equals(c, name, StringComparison.OrdinalIgnoreCase))) throw new ToolInputException($"The combination '{name}' is already there.");
        var known = e.LoadCases();
        var cases = a.Items("cases").Select(c => (Case: c.Need("case"), Factor: c.Number("factor"))).ToList();
        var unknown = cases.Where(c => !known.Contains(c.Case, StringComparer.OrdinalIgnoreCase)).Select(c => c.Case).ToList();
        if (unknown.Count > 0) throw new ToolInputException($"No load case named {string.Join(", ", unknown)}. The model has: {string.Join(", ", known)}.");
        if (cases.Count == 0) throw new ToolInputException("A combination needs at least one case.");
        e.AddCombo(name, cases);
        return new JsonObject { ["added"] = name, ["cases"] = cases.Count };
    }

    private static JsonNode Delete(JsonElement a, ICsiLink e)
    {
        var frames = a.Texts("frames");
        var areas = a.Texts("areas");
        if (frames.Count + areas.Count == 0) throw new ToolInputException("Give 'frames' or 'areas' to delete.");
        return Each(e, frames.Select(f => (f, (Action)(() => e.Delete("frame", f)))).Concat(areas.Select(x => (x, (Action)(() => e.Delete("area", x))))));
    }
}
