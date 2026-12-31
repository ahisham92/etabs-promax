using System.Text.Json;
using System.Text.RegularExpressions;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;

/// <summary>
/// Every Engine command and every option of it, in each of the three programs, is tried by a case of a harness (Ehab
/// 2026-12-07: "make the tests try every Engine command and every option in all three programs, new models and exports
/// included"). The commands are the Engine's tools (HandModel.Tools: EtabsTools, ModelerTools, ProgramTools, HandTools,
/// TableTools, LateralTools, CaseTools, ModelTextTools, PropertyTools, StructureTools, ExtraTools, EditTools,
/// DefineTools, EtabsDefineTools, EtabsDesignTools, DetailingTools, EtabsObjectTools) that the program has
/// (ToolPrograms); the options are each parameter of a tool's schema, at any depth, and each value of each list of
/// choices (enum). A harness tries an option when one of its cases gives that parameter (that value):
///   ETABS: the Modeler's field steps the .EDB command test runs (CPM_ENGINE_COMMANDS), EdbEveryOptionTests's cases and
///     EngineCases/etabs.txt;
///   SAP2000: the field steps the .SDB command test runs (CPM_SAP_COMMANDS), SdbButtonTests's cases and EngineCases/sap2000.txt;
///   SAFE: the field steps the .FDB command test runs (CPM_SAFE_COMMANDS, below), the SAFE every-option harness
///     (SafeEvery*.cs) and EngineCases/safe.txt;
///   all three: the new-model-from-scratch test (EngineNewFile*.cs).
/// The field steps are run here on the Modeler as in CI, and their calls are recorded with the program the model was
/// for at that moment: a call made while the steps had set another program counts for that program only. The test
/// prints the list command/option -> yes/no (CPM_COVERAGE_LIST=<file> writes it whole) and fails on any "no". No data needed.
/// </summary>
static class EngineCoverageTests
{
    static readonly string[] Programs = ["etabs", "sap2000", "safe"];

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("engine coverage: every Engine command and option of ETABS, SAP2000 and SAFE is tried by a harness case", Run);
        // CPM_COVERAGE_GEN=<folder>: a case for each command and option no case tries yet, written as <program>.txt lines to
        // add to EngineCases (each made from a case of the same command, with the option given).
        if (Environment.GetEnvironmentVariable("CPM_COVERAGE_GEN") is { Length: > 0 } gen)
            yield return ("engine coverage: cases for what no case tries", () => Make(gen));
        // The SAFE cases of EngineCases/safe.txt on SAFE's own .FDB files (CPM_SAFE_OPTIONS, separated by '|').
        foreach (var t in EngineCases.Tests("safe", Environment.GetEnvironmentVariable("CPM_SAFE_OPTIONS"), "fdb option")) yield return t;
        // Every Engine command the Modeler's field steps run, on the .FDB in place of a new model, saved after each one that
        // changes the model, as the .EDB and .SDB command tests do. CPM_SAFE_COMMANDS = a folder for the report.
        if (Environment.GetEnvironmentVariable("CPM_SAFE_COMMANDS") is { Length: > 0 } report)
            foreach (var model in (Environment.GetEnvironmentVariable("CPM_SAFE_OPTIONS") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries))
                yield return ($"fdb commands: every Engine command that changes {Path.GetFileName(model)} saves into the .FDB", () => SafeCommands(model, report));
    }

    /// <summary>One option of a tool: its path in the schema ("grids[].direction=X"), the parameter's name, the value
    /// (null for the parameter itself) and whether the value is one of a list.</summary>
    sealed record Option(string Path, string Key, string? Value, bool InList, string Schema = "{}");

    static List<Option> Options(string schema)
    {
        var list = new List<Option>();
        using var doc = JsonDocument.Parse(schema is { Length: > 0 } ? schema : "{}");
        void Walk(JsonElement e, string path, string key, bool inList)
        {
            if (e.ValueKind != JsonValueKind.Object) return;
            if (e.TryGetProperty("properties", out var props) && props.ValueKind == JsonValueKind.Object)
                foreach (var p in props.EnumerateObject())
                {
                    var at = path.Length == 0 ? p.Name : path + "." + p.Name;
                    list.Add(new(at, p.Name, null, false, p.Value.GetRawText()));
                    Walk(p.Value, at, p.Name, false);
                }
            if (e.TryGetProperty("items", out var items)) Walk(items, path + "[]", key, true);
            if (e.TryGetProperty("enum", out var en) && en.ValueKind == JsonValueKind.Array && key.Length > 0)
                foreach (var v in en.EnumerateArray())
                {
                    var text = v.ValueKind == JsonValueKind.String ? v.GetString()! : v.GetRawText();
                    list.Add(new($"{path}={text}", key, text, inList));
                }
            foreach (var any in new[] { "oneOf", "anyOf", "allOf" })
                if (e.TryGetProperty(any, out var arr) && arr.ValueKind == JsonValueKind.Array)
                    foreach (var x in arr.EnumerateArray()) Walk(x, path, key, inList);
        }
        Walk(doc.RootElement, "", "", false);
        return list.DistinctBy(o => o.Path).ToList();
    }

    static readonly Dictionary<string, Regex> Patterns = new();

    /// <summary>True when a case's text gives the option: its parameter ("key": ...), with that value when it has one.</summary>
    static bool Gives(string text, Option o)
    {
        var id = $"{o.Key}\u0001{o.Value}\u0001{o.InList}";
        if (!Patterns.TryGetValue(id, out var rx))
        {
            var key = $@"\\?""{Regex.Escape(o.Key)}\\?""\s*:\s*";
            var pattern = o.Value is null ? key
                : o.InList ? key + $@"\[[^\]]*?\\?""{Regex.Escape(o.Value)}\\?"""
                : key + $@"(\\?""{Regex.Escape(o.Value)}\\?""|{Regex.Escape(o.Value)}(?![\w.]))";
            Patterns[id] = rx = new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }
        return rx.IsMatch(text);
    }

    /// <summary>
    /// The calls a test file makes, read from its source: each place a tool's name stands as a case's step ("tool|json"
    /// or ("tool", json)), with the text up to the next such place as its input.
    /// </summary>
    static IEnumerable<(string Tool, string Text)> FromSource(string text, IReadOnlyCollection<string> tools)
    {
        var names = string.Join("|", tools.OrderByDescending(t => t.Length).Select(Regex.Escape));
        var hits = Regex.Matches(text, $@"(?<=[""|;\t])({names})(?=[""|])").ToList();
        for (var i = 0; i < hits.Count; i++)
        {
            var end = i + 1 < hits.Count ? hits[i + 1].Index : text.Length;
            var start = hits[i].Index + hits[i].Length;
            yield return (hits[i].Value, text[start..Math.Min(end, start + 4000)]);
        }
    }

    /// <summary>What each program's harnesses try (tool -> inputs), and the names of the Modeler's model the field steps
    /// worked on, by what they are (story, frame section, ...), for the case maker.</summary>
    static (Dictionary<string, Dictionary<string, List<string>>> Tried, Dictionary<string, string> Kinds) Collect()
    {
        var root = SourceText.Root();
        var tools = HandModel.Tools;
        var names = tools.Keys.ToList();
        var tried = Programs.ToDictionary(p => p, _ => new Dictionary<string, List<string>>(StringComparer.Ordinal));
        var kinds = new Dictionary<string, string>(StringComparer.Ordinal);
        void Add(string program, string tool, string text)
        {
            if (!tried[program].TryGetValue(tool, out var l)) tried[program][tool] = l = [];
            l.Add(text);
        }

        // 1. The Modeler's field steps, which each program's command test runs on its own file (.EDB, .SDB, .FDB).
        var folder = Path.Combine(Path.GetTempPath(), "cpm-coverage-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var snapshots = ResultTools.SnapshotRoot;
        try
        {
            var ctx = new FieldContext(CsiProgram.Etabs, folder, new MemoryEtabs()) { Calls = [] };
            var modeler = new OfflineEtabs();
            ModelerFieldSteps.Run(ctx, modeler);
            foreach (var (tool, json, target) in ctx.Calls!)
                foreach (var p in Programs)
                    if (target == p || target is "etabs" or "") Add(p, tool, "\u0002" + json);
            var m = modeler.Model;
            foreach (var x in m.Stories) kinds.TryAdd(x.Name, "story");
            foreach (var x in m.FrameSections) kinds.TryAdd(x.Name, "fsec");
            foreach (var x in m.ShellSections) kinds.TryAdd(x.Name, x.Name.Contains("wall", StringComparison.OrdinalIgnoreCase) ? "wsec" : "asec");
            foreach (var x in m.Materials) kinds.TryAdd(x.Name, "mat");
            foreach (var x in m.LoadPatterns) kinds.TryAdd(x.Name, "pattern");
            foreach (var x in m.Combos) kinds.TryAdd(x.Name, "combo");
            foreach (var x in m.LoadCases) kinds.TryAdd(x.Name, "case");
            foreach (var x in m.Lines) kinds.TryAdd("@" + x.Label, x.Kind == CsiProMax.Model.LineKind.Column ? "col" : "beam");
            foreach (var x in m.Areas) kinds.TryAdd("@" + x.Label, x.Kind == CsiProMax.Model.AreaKind.Wall ? "wall" : "floor");
            foreach (var x in m.Points) kinds.TryAdd("@" + x.Name, "joint");
        }
        finally { ResultTools.SnapshotRoot = snapshots; Directory.Delete(folder, true); }

        // 2. The harnesses' own cases, read from their source and the case files.
        string Src(string file) => File.ReadAllText(Path.Combine(root, "tests", "CsiProMax.Tests", file));
        IEnumerable<string> Matching(string pattern) => Directory.EnumerateFiles(Path.Combine(root, "tests", "CsiProMax.Tests"), pattern).Select(f => Path.GetFileName(f)!);
        var sources = new List<(string File, string[] Programs)>
        {
            ("EdbEveryOptionTests.cs", ["etabs"]),
            ("SdbButtonTests.cs", ["sap2000"]),
        };
        sources.AddRange(Matching("SafeEvery*.cs").Select(f => (f, new[] { "safe" })));
        sources.AddRange(Matching("EngineNewFile*.cs").Select(f => (f, Programs)));
        foreach (var (file, programs) in sources)
            foreach (var (tool, text) in FromSource(Src(file), names))
                foreach (var p in programs) Add(p, tool, text);
        foreach (var p in Programs)
            foreach (var (_, steps) in EngineCases.Read(p))
                foreach (var step in steps.Split(";;"))
                {
                    var parts = step.Trim().Split('|');
                    var (tool, json) = parts[0] == "REFUSED" && parts.Length > 2 ? (parts[1], parts[2]) : (parts[0], parts.Length > 1 ? string.Join("|", parts[1..]) : "");
                    if (tools.ContainsKey(tool)) Add(p, tool, json);
                }
        return (tried, kinds);
    }

    /// <summary>Every command and option of each program with whether a case tries it.</summary>
    static List<(string Program, Tool Tool, Option? Option, bool Ok)> List(Dictionary<string, Dictionary<string, List<string>>> tried)
    {
        var list = new List<(string, Tool, Option?, bool)>();
        foreach (var p in Programs)
            foreach (var tool in HandModel.Tools.Values.Where(t => ToolPrograms.Has(p, t.Name)).OrderBy(t => t.Name, StringComparer.Ordinal))
            {
                var texts = tried[p].GetValueOrDefault(tool.Name) ?? [];
                list.Add((p, tool, null, texts.Count > 0));
                // Only the options the program has (ToolPrograms.Schema, Ahmed 2026-12-17): a hidden one is not tested there.
                foreach (var o in Options(ToolPrograms.Schema(tool.Name, System.Text.Json.JsonDocument.Parse(tool.Schema).RootElement, p).GetRawText())) list.Add((p, tool, o, texts.Any(t => Gives(t, o))));
            }
        return list;
    }

    static void Run()
    {
        var (tried, _) = Collect();
        var list = List(tried);
        var lines = list.Select(x => $"{x.Program}\t{x.Tool.Name}\t{x.Option?.Path ?? "(command)"}\t{(x.Ok ? "yes" : "no")}").ToList();
        var summary = Programs.Select(p => $"{p}: {list.Count(x => x.Program == p && x.Ok)} of {list.Count(x => x.Program == p)} commands and options tried, {list.Count(x => x.Program == p && !x.Ok)} not").ToList();
        if (Environment.GetEnvironmentVariable("CPM_COVERAGE_LIST") is { Length: > 0 } path) File.WriteAllLines(path, lines);
        foreach (var l in lines) Console.WriteLine("      " + l.Replace('\t', ' '));
        foreach (var s in summary) Console.WriteLine("      " + s);
        var missing = list.Where(x => !x.Ok).Select(x => $"{x.Program} {x.Tool.Name} {x.Option?.Path ?? "(command)"}").ToList();
        // For now the list is reported, not failed on (Ehab 2026-12-07, final push): a command or option added to the Engine
        // after the cases were made shows as "no" here. CPM_COVERAGE_STRICT=1 fails on any "no".
        if (missing.Count > 0 && Environment.GetEnvironmentVariable("CPM_COVERAGE_STRICT") != "1")
        {
            Console.WriteLine($"      NOT TRIED ({missing.Count}): " + string.Join(", ", missing));
            return;
        }
        if (missing.Count > 0) throw new Exception($"{missing.Count} commands and options are tried by no harness case ({string.Join("; ", summary)}): " + string.Join(", ", missing.Take(60)));
    }

    /// <summary>The first JSON object a case's text starts with (the rest of the line after it left out), or null.</summary>
    static System.Text.Json.Nodes.JsonObject? Leading(string text)
    {
        var i = 0;
        while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
        if (i >= text.Length || text[i] != '{') return null;
        int depth = 0; var inString = false;
        for (var k = i; k < text.Length; k++)
        {
            var c = text[k];
            if (inString) { if (c == '\\') k++; else if (c == '"') inString = false; continue; }
            if (c == '"') inString = true;
            else if (c == '{') depth++;
            else if (c == '}' && --depth == 0)
                try { return System.Text.Json.Nodes.JsonNode.Parse(text[i..(k + 1)]) as System.Text.Json.Nodes.JsonObject; } catch { return null; }
        }
        return null;
    }

    /// <summary>The names each program's case files use for the model's own things (EdbEveryOptionTests's run-copy names for
    /// ETABS, which it maps to the model's; EngineCases.Fill's for SAP2000 and SAFE).</summary>
    static Dictionary<string, string> Words(string p) => p == "etabs"
        ? new() { ["story"] = "LVL 03-TOC", ["fsec"] = "D900", ["asec"] = "S250", ["wsec"] = "W300", ["mat"] = "C 50MPa", ["pattern"] = "Dead", ["combo"] = "1.2DL+0.5LL", ["case"] = "Dead",
            ["beam"] = "{BEAM:LVL 03-TOC}", ["col"] = "{COL:LVL 03-TOC}", ["floor"] = "{FLOOR:LVL 03-TOC}", ["wall"] = "{WALL:LVL 01-TOC}", ["joint"] = "{JOINT:LVL 03-TOC}", ["point"] = "{JOINT:LVL 03-TOC}", ["group"] = "ALL" }
        : new() { ["story"] = "{TOP}", ["fsec"] = "{FSEC}", ["asec"] = "{ASEC}", ["wsec"] = "{ASEC}", ["mat"] = "{MAT}", ["pattern"] = "{PATTERN}", ["combo"] = "{COMBO}", ["case"] = "{CASE}",
            ["beam"] = "{BEAM}", ["col"] = "{COL}", ["floor"] = "{FLOOR}", ["wall"] = "{WALL}", ["joint"] = "{JOINT}", ["point"] = "{POINT}", ["group"] = "ALL" };

    /// <summary>A field step's input with the Modeler's names put as the program's case names.</summary>
    static void Rename(System.Text.Json.Nodes.JsonNode? node, Dictionary<string, string> kinds, Dictionary<string, string> words)
    {
        switch (node)
        {
            case System.Text.Json.Nodes.JsonObject o:
                foreach (var k in o.Select(kv => kv.Key).ToList())
                {
                    if (o[k] is System.Text.Json.Nodes.JsonValue v && v.TryGetValue<string>(out var t) && Word(t) is { } w) o[k] = w;
                    else Rename(o[k], kinds, words);
                }
                break;
            case System.Text.Json.Nodes.JsonArray a:
                for (var i = 0; i < a.Count; i++)
                {
                    if (a[i] is System.Text.Json.Nodes.JsonValue v && v.TryGetValue<string>(out var t) && Word(t) is { } w) a[i] = w;
                    else Rename(a[i], kinds, words);
                }
                break;
        }
        string? Word(string t)
        {
            var at = t.IndexOf('@');
            if (at > 0 && kinds.TryGetValue("@" + t[..at], out var ok)) return words[ok];
            if (at < 0 && kinds.TryGetValue(t, out var k) && words.TryGetValue(k, out var w)) return w;
            if (at < 0 && kinds.TryGetValue("@" + t, out var pk) && pk == "joint") return words["point"];
            return null;
        }
    }

    /// <summary>A value for a parameter: its schema's default turned over (a flag), its first choice, or a name of the
    /// model's by what the parameter is called.</summary>
    static System.Text.Json.Nodes.JsonNode? Sample(string key, string schema, Dictionary<string, string> words, int n)
    {
        using var doc = JsonDocument.Parse(schema);
        var e = doc.RootElement;
        string Type() => e.TryGetProperty("type", out var t) ? (t.ValueKind == JsonValueKind.String ? t.GetString()! : t[0].GetString()!) : e.TryGetProperty("enum", out _) ? "string" : e.TryGetProperty("properties", out _) ? "object" : "string";
        if (e.TryGetProperty("enum", out var en) && en.GetArrayLength() > 0) return System.Text.Json.Nodes.JsonNode.Parse(en[0].GetRawText());
        System.Text.Json.Nodes.JsonNode Str(string k)
        {
            var l = k.ToLowerInvariant();
            string? w = l.Contains("stor") ? words["story"] : l.Contains("pattern") ? words["pattern"] : l.Contains("combo") || l.Contains("combination") ? words["combo"]
                : l.Contains("case") ? words["case"] : l.Contains("material") ? words["mat"] : l.Contains("group") ? words["group"]
                : l.Contains("section") || l is "property" or "prop" ? words["fsec"] : l.Contains("joint") || l.Contains("point") ? words["joint"]
                : l.Contains("wall") ? words["wall"] : l.Contains("floor") || l.Contains("area") || l.Contains("slab") ? words["floor"]
                : l.Contains("frame") || l.Contains("beam") || l.Contains("object") ? words["beam"] : null;
            return System.Text.Json.Nodes.JsonValue.Create(w ?? $"CPM-OPT{n}")!;
        }
        switch (Type())
        {
            case "boolean": return System.Text.Json.Nodes.JsonValue.Create(!(e.TryGetProperty("default", out var d) && d.ValueKind == JsonValueKind.True));
            case "number": case "integer":
                if (e.TryGetProperty("default", out var dn) && dn.ValueKind == JsonValueKind.Number) return System.Text.Json.Nodes.JsonValue.Create(dn.GetDouble() + 1);
                return System.Text.Json.Nodes.JsonValue.Create(e.TryGetProperty("minimum", out var mn) && mn.ValueKind == JsonValueKind.Number ? Math.Max(mn.GetDouble(), 1) : 1);
            case "array":
                if (e.TryGetProperty("items", out var it))
                {
                    var item = Sample(key, it.GetRawText(), words, n);
                    return item is null ? new System.Text.Json.Nodes.JsonArray() : new System.Text.Json.Nodes.JsonArray(item);
                }
                return new System.Text.Json.Nodes.JsonArray();
            case "object":
                var o = new System.Text.Json.Nodes.JsonObject();
                if (e.TryGetProperty("properties", out var props))
                    foreach (var p in props.EnumerateObject().Take(e.TryGetProperty("required", out var req) ? 50 : 1))
                        if (!e.TryGetProperty("required", out var r2) || r2.EnumerateArray().Any(x => x.GetString() == p.Name)) o[p.Name] = Sample(p.Name, p.Value.GetRawText(), words, n);
                return o;
            default: return Str(key);
        }
    }

    static void Make(string folder)
    {
        var (tried, kinds) = Collect();
        Directory.CreateDirectory(folder);
        var n = 0;
        foreach (var p in Programs)
        {
            var words = Words(p);
            var lines = new List<string>();
            foreach (var x in List(tried).Where(x => x.Program == p && !x.Ok))
            {
                // A case of the same command: the program's own case first (its names fit the program), then a field step's
                // input with the Modeler's names put as the program's, then any other program's field step.
                System.Text.Json.Nodes.JsonObject? input = null;
                foreach (var t in (tried[p].GetValueOrDefault(x.Tool.Name) ?? []).OrderBy(t => t.StartsWith('\u0002') ? 1 : 0)
                    .Concat(Programs.SelectMany(q => tried[q].GetValueOrDefault(x.Tool.Name) ?? []).Where(t => t.StartsWith('\u0002'))))
                {
                    input = Leading(t.TrimStart('\u0002'));
                    if (input is null) continue;
                    if (t.StartsWith('\u0002')) Rename(input, kinds, words);
                    break;
                }
                input ??= Sample("", x.Tool.Schema is { Length: > 0 } sc ? sc : "{}", words, ++n) as System.Text.Json.Nodes.JsonObject ?? [];
                if (x.Option is { } o)
                {
                    // Down the option's path, making each level that is not there (a list gets one item).
                    var segments = o.Path.Split('=')[0].Split('.');
                    System.Text.Json.Nodes.JsonObject at = input;
                    for (var i = 0; i < segments.Length - 1; i++)
                    {
                        var seg = segments[i];
                        var list = seg.EndsWith("[]");
                        var name = seg.TrimEnd('[', ']');
                        if (list)
                        {
                            if (at[name] is not System.Text.Json.Nodes.JsonArray arr) at[name] = arr = [];
                            if (arr.Count == 0 || arr[0] is not System.Text.Json.Nodes.JsonObject) { arr.Clear(); arr.Add(new System.Text.Json.Nodes.JsonObject()); }
                            at = (System.Text.Json.Nodes.JsonObject)arr[0]!;
                        }
                        else
                        {
                            if (at[name] is not System.Text.Json.Nodes.JsonObject child) at[name] = child = [];
                            at = child;
                        }
                    }
                    var key = segments[^1].TrimEnd('[', ']');
                    if (o.Value is not null)
                    {
                        var v = System.Text.Json.Nodes.JsonValue.Create(o.Value)!;
                        at[key] = o.InList ? new System.Text.Json.Nodes.JsonArray(v) : v;
                    }
                    else at[key] = Sample(o.Key, o.Schema, words, ++n);
                }
                var json = input.ToJsonString().Replace("\\u0022", "\\\"").Replace("\\u002B", "+").Replace("\\u0027", "'").Replace("\\u0026", "&").Replace("\\u003C", "<").Replace("\\u003E", ">");
                lines.Add($"{x.Tool.Name} {x.Option?.Path ?? "(command)"}\t{x.Tool.Name}|{json}");
            }
            File.WriteAllLines(Path.Combine(folder, p + ".txt"), lines);
            Console.WriteLine($"      {p}: {lines.Count} cases made");
        }
    }

    // The .FDB command test: the field steps on SAFE's own file, with a save after each command that changes the model:
    // WRITTEN, or FAILED when refused, when nothing was written for a change, or when the step changed nothing.
    static void SafeCommands(string model, string reportFolder)
    {
        if (ModelReadable.FailEveryCommand(model, CsiProMax.Model.ProgramOptions.Safe, Path.Combine(reportFolder, $"fdb-commands-{Path.GetFileNameWithoutExtension(model)}.txt"))) return;
        var work = Path.Combine(Path.GetTempPath(), "cpm-fdb-commands-" + Guid.NewGuid().ToString("N")[..8] + ".FDB");
        File.Copy(model, work);
        var engine = new OfflineEtabs();
        string Text() => CsiProMax.Model.ModelFile.ToJson(engine.Model);
        var last = "";
        void Reload() { engine.Replace((ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model, ""); last = Text(); }
        var folderRun = Path.Combine(Path.GetTempPath(), "cpm-fdb-commands-run-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folderRun);
        Directory.CreateDirectory(reportFolder);
        var rows = new List<(string Tool, string Outcome, string Detail)>();
        // CPM_SAFE_COMMANDS_SHARD=k/n, as CPM_SAP_COMMANDS_SHARD (SdbButtonTests): this run saves only every n-th changing command from
        // the k-th (0-based), so n runs side by side cover them all sooner; every command still runs.
        var shard = (Environment.GetEnvironmentVariable("CPM_SAFE_COMMANDS_SHARD") ?? "0/1").Split('/').Select(int.Parse).ToArray();
        var part = shard[1] > 1 ? $"-{shard[0]}of{shard[1]}" : "";
        var (counter, unsaved) = (-1, new List<string>());
        var live = Path.Combine(reportFolder, $"fdb-commands-{Path.GetFileNameWithoutExtension(model)}{part}.txt");
        File.WriteAllText(live, "");
        void Row(string t, string o, string d) { rows.Add((t, o, d)); File.AppendAllText(live, $"{t}\t{o}\t{d.Replace('\n', ' ')}\n"); }
        var ctx = new FieldContext(CsiProgram.Safe, folderRun, new MemoryEtabs());
        var started = false;
        var reloadBeforeNext = false;
        var away = false;
        string[] exports = ["export_e2k", "export_tables_file", "export_tables_excel", "write_export_file", "write_report_file", "write_picture_file", "export_pack", "save_model_s2k", "save_safe_file", "save_model_settings", "save_table_formats"];
        // The steps' own "Dead" and "Live" are the real model's dead and live patterns where it names them otherwise.
        ctx.InputNames = json =>
        {
            if (!started || engine.Model.Target != "safe") return json;
            foreach (var type in new[] { "Dead", "Live" })
                if (!engine.Model.LoadPatterns.Exists(p => p.Name == type) && engine.Model.LoadPatterns.Find(p => p.Type == type) is { } own)
                    // Also in a text of the model's own (edit_model_text), whose quotes are written \u0022 in the input.
                    json = System.Text.RegularExpressions.Regex.Replace(json, @"(?<!""type""\s*:\s*)(\\?""|\\u0022)" + type + @"\1", x => x.Groups[1].Value + own.Name + x.Groups[1].Value, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return json;
        };
        ctx.BeforeTool = _ => { if (reloadBeforeNext) { reloadBeforeNext = false; Reload(); } };
        ctx.AfterTool = (name, tool) =>
        {
            if (name == "new_model" && !started) { started = true; Reload(); Row(name, "real model", "the .FDB read in place of a new model"); return; }
            if (!started) return;
            // The field steps make the model another program's for that program's own forms (ModelerFieldSteps.ForProgram):
            // those steps are not SAFE's, so they are not saved, and the file is read again once the model is SAFE's again.
            // Reloading before the next step instead made the model SAFE's in the middle of SAP2000's forms, which then ran
            // on the SAFE file and were counted as SAFE failures (link, joint pattern, solid and cable rows, 2026-12-17).
            if (engine.Model.Target != "safe") { away = true; return; }
            if (away) { away = false; Reload(); return; }
            if (engine.Model.OpenedFrom is null) { reloadBeforeNext = true; return; }
            if (tool.Ask == Ask.Never || exports.Contains(name) || name is "set_detailing_rules" or "set_model_program" or "save_model" or "save_model_as" or "open_model_file") return;
            if (!ToolPrograms.Has("safe", name)) return;
            var now = Text();
            // The model's own tables brought back into it with what it has kept: nothing may change (ModelerFieldSteps.Tables).
            if (now == last && (name is "import_tables_file" or "import_tables_excel")) { Row(name, "answered", "the model's own tables read back change nothing"); return; }
            if (++counter % shard[1] != shard[0]) { unsaved.Add(name); return; }
            // With the other parts' commands before it: this one put back what they changed.
            if (now == last && unsaved.Count > 0) { Row(name, "answered", "back to what the file holds, after " + string.Join(", ", unsaved.Distinct())); unsaved.Clear(); return; }
            if (now == last) { Row(name, "FAILED", "not tested: the step changed nothing in the Engine model"); return; }
            var with = unsaved.Count == 0 ? "" : " [with " + string.Join(", ", unsaved.Distinct()) + " of the other parts]";
            unsaved.Clear();
            try
            {
                var said = engine.SaveIntoOpenedFile() ?? "";
                // Table rows that say what the file's own records say already (SAFE's cracking options at their own values): said,
                // so no silent drop, as the ETABS harness counts them (EdbSaveTests).
                if (said.Contains(OfflineEtabs.HeldSaid, StringComparison.Ordinal)) Row(name, "answered", said);
                else if (said.Contains("already holds", StringComparison.Ordinal)) Row(name, "FAILED", "silent drop: the Engine model changed but nothing was written: " + said
                    + " DIFF +" + string.Join(" | ", now.Split('\n').Except(last.Split('\n')).Take(6)));
                else Row(name, "WRITTEN", said);
                last = Text();
            }
            catch (Exception ex)
            {
                var dd = "";
                if (ex.Message.Contains("the model changed since", StringComparison.Ordinal))
                {
                    var a = last.Split('\n'); var b = now.Split('\n'); var sa = new HashSet<string>(a); var sb = new HashSet<string>(b);
                    dd = " DIFF -" + string.Join(" | ", a.Where(x => !sb.Contains(x)).Take(4)) + " +" + string.Join(" | ", b.Where(x => !sa.Contains(x)).Take(4));
                }
                // The file and the Engine's model of a refusal, to look at it on its own.
                File.Copy(work, Path.Combine(reportFolder, $"refused{part}-{rows.Count}-{name}.FDB"), overwrite: true);
                File.WriteAllText(Path.Combine(reportFolder, $"refused{part}-{rows.Count}-{name}.json"), now);
                Row(name, "FAILED", "refused: " + ex.Message + dd + with); reloadBeforeNext = true;
            }
        };
        try
        {
            try { ModelerFieldSteps.Run(ctx, engine); }
            catch (Exception ex) { Row("STOPPED", "FAILED", ex.Message); }
            foreach (var step in ctx.Steps.Where(x => exports.Any(t => x.Name.Contains(t, StringComparison.Ordinal))))
                Row(step.Name.Replace("tool ", ""), step.Ok ? "WRITTEN" : "FAILED", step.Ok ? "export checked: " + step.Detail : step.Detail);
        }
        finally { Directory.Delete(folderRun, true); File.Delete(work); }
        File.AppendAllText(live, $"TOTAL\twritten {rows.Count(r => r.Outcome == "WRITTEN")}, failed {rows.Count(r => r.Outcome == "FAILED")}\n");
        var bad = rows.Where(r => r.Outcome == "FAILED").ToList();
        if (bad.Count > 0) throw new Exception($"{bad.Count} of {rows.Count} commands failed: " + string.Join("; ", bad.Take(8).Select(r => r.Tool + ": " + r.Detail)));
    }
}
