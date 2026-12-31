using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CsiProMax.Assistant.Etabs;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// Three things the CSI programs have no command for (Ahmed 2026-12-30: "add them yes"), in the Engine's own Engine Commands list
/// (Ctrl+Alt+E) and in the chat: what changed between two model files, the sections and materials nothing uses, and many definitions
/// renamed at once. Each change is one step, so one Undo takes it back. What they do is in Core: <see cref="ModelCompare"/>,
/// <see cref="UnusedDefinitions"/>, <see cref="RenameMany"/>.
/// </summary>
public static class CleanUpTools
{
    private static OfflineEtabs Offline(ICsiLink e) => e as OfflineEtabs
        ?? throw new ToolInputException($"This works on the model in the CSI ProMax Engine. Open the {e.Program.Name} file there.");

    const string KindList = "\"material\",\"frame_section\",\"shell_section\",\"tendon_section\",\"cable_section\",\"solid_property\",\"load_pattern\",\"load_case\",\"combination\",\"group\",\"pier\",\"spandrel\",\"diaphragm\",\"point_spring\",\"line_spring\",\"area_spring\",\"function\"";
    const string RenameInput = "{\"type\":\"object\",\"required\":[\"kind\"],\"properties\":{\"kind\":{\"type\":\"string\",\"enum\":[" + KindList + "]},"
        + "\"find\":{\"type\":\"string\",\"description\":\"Text to look for in the names; names without it stay as they are.\"},\"replace\":{\"type\":\"string\",\"description\":\"What goes in its place; empty takes it out.\"},"
        + "\"prefix\":{\"type\":\"string\"},\"suffix\":{\"type\":\"string\"},\"match_case\":{\"type\":\"boolean\"},\"names\":{\"type\":\"array\",\"items\":{\"type\":\"string\"},\"description\":\"Only these definitions; left out, all of the kind.\"},"
        + "\"new_names\":{\"type\":\"object\",\"additionalProperties\":{\"type\":\"string\"},\"description\":\"New names one by one, old name to new name, instead of find, prefix and suffix.\"}}}";

    public static IReadOnlyList<Tool> All { get; } =
    [
        new("compare_models",
            "Says what was added, deleted, changed or renamed between two model files, with values and units: stories, grids, materials, sections, loads, cases, combinations, objects and everything else in them. Reads .EDB, .SDB, .FDB, .e2k, .s2k, .f2k and the Engine's own files, and changes nothing. 'before' is the older file. Leave 'after' out to compare it with the model open now, with its changes not saved yet. The second model's values are shown in the first one's units.",
            """{"type":"object","properties":{"before":{"type":"string","description":"The first file's full path."},"before_data":{"type":"string","description":"Or its bytes, base64, with before_name."},"before_name":{"type":"string"},"after":{"type":"string","description":"The second file's full path; left out: the model open now."},"after_data":{"type":"string"},"after_name":{"type":"string"},"all_names":{"type":"boolean","description":"Every name of a change that many objects share; false shows the first 30."}}}""",
            Ask.Never, Compare),
        new("unused_definitions",
            "Lists the materials, frame sections, slab/wall/deck sections and tendon sections that nothing in the model uses: no object, auto select list, nonprismatic or section designer part, bar, tendon, overwrite or design preference. used_by names the other unused ones a definition is part of: it goes only together with them. Changes nothing.",
            """{"type":"object","properties":{}}""",
            Ask.Never, Unused),
        new("definition_usage",
            "Says what uses one material or section (Material Usage): used lists each section made of it (kind, name) and every other place of the model that names it (place: the table or part of the model, count). Empty when nothing uses it. Changes nothing.",
            """{"type":"object","required":["kind","name"],"properties":{"kind":{"type":"string","enum":["material","frame_section","shell_section","tendon_section"]},"name":{"type":"string"}}}""",
            Ask.Never, Usage),
        new("delete_unused_definitions",
            "Deletes the unused sections and materials of unused_definitions, in one step (one Undo). Give 'items' to delete only some; left out, all of the list. One that is in use stops the whole step and is named. Show the user the list first.",
            """{"type":"object","properties":{"items":{"type":"array","items":{"type":"object","required":["kind","name"],"properties":{"kind":{"type":"string","enum":["material","frame_section","shell_section","tendon_section"]},"name":{"type":"string"}}}}}}""",
            Ask.Changes, DeleteUnused, a => a.TryGetProperty("items", out var i) && i.ValueKind == JsonValueKind.Array ? $"Delete {Count(i.GetArrayLength(), "unused definition")}" : "Delete all unused sections and materials"),
        new("preview_renames",
            "Shows the old and new name of each definition that rename_definitions would rename, and what is wrong with a name that cannot be given (taken already, two the same, empty). With only the kind given, lists the names there are. Changes nothing.",
            RenameInput, Ask.Never, Preview),
        new("rename_definitions",
            "Gives many definitions of one kind new names in one step (one Undo): find and replace, a prefix, a suffix, or new_names one by one. Each new name goes to everything that uses the definition; a load pattern takes the load case of its name along. Nothing is renamed when one name cannot be given. Use preview_renames first and show the user the names.",
            RenameInput, Ask.Changes, Rename, a => $"Rename {(NameKinds.Words.TryGetValue(a.Text("kind"), out var k) ? k.Many : "definitions")}"),
    ];

    /// <summary>What was asked cannot be done: the core's words, as the tool's answer.</summary>
    static T Said<T>(Func<T> work)
    {
        try { return work(); }
        catch (ArgumentException ex) { throw new ToolInputException(ex.Message); }
    }

    static string Count(int n, string one) => n == 1 ? "1 " + one : $"{n} {one}s";

    // ---- compare ----

    static StructuralModel Read(JsonElement a, string side, out string name)
    {
        var (path, data) = (a.Text(side).Trim().Trim('"'), a.Text(side + "_data"));
        name = a.Text(side + "_name").Length > 0 ? Path.GetFileName(a.Text(side + "_name")) : Path.GetFileName(path);
        string? temp = null;
        try
        {
            if (data.Length > 0)
            {
                byte[] bytes;
                try { bytes = Convert.FromBase64String(data[(data.IndexOf(',') + 1)..]); }
                catch (FormatException) { throw new ToolInputException($"The file {name} didn't come through (its data is not base64)."); }
                temp = Path.Combine(Path.GetTempPath(), "cpm-compare-" + Guid.NewGuid().ToString("N") + Path.GetExtension(name));
                File.WriteAllBytes(temp, bytes);
                path = temp;
            }
            if (path.Length == 0) throw new ToolInputException($"Give the file: '{side}' with its path, or '{side}_data' with '{side}_name'.");
            if (!File.Exists(path)) throw new ToolInputException($"There is no file {path}.");
            if (ProgramModelOpen.Takes(path))
                return ProgramModelOpen.ReadItself(path, out var why)?.Model ?? throw new ToolInputException($"{name} could not be read{(why.Length > 0 ? ": " + why.TrimEnd('.') : "")}. Export it as a text file (.e2k, .s2k or .f2k) from its program and compare that one.");
            try { return OfflineEtabs.Load(path); }
            catch (Exception ex) when (ex is E2kFormatException or InvalidDataException or FormatException or NotSupportedException or JsonException or ArgumentException or IOException or UnauthorizedAccessException) { throw new ToolInputException($"{name} could not be read: {ex.Message}"); }
        }
        finally { if (temp is not null) try { File.Delete(temp); } catch (IOException) { /* the temp folder is cleaned by Windows */ } }
    }

    static JsonNode Compare(JsonElement a, ICsiLink e)
    {
        var before = Read(a, "before", out var first);
        StructuralModel after;
        string second;
        if (a.Text("after").Length > 0 || a.Text("after_data").Length > 0) after = Read(a, "after", out second);
        else { after = Offline(e).Model; second = "the model open now"; }
        var r = ModelCompare.Run(before, after);
        var most = a.TryGetProperty("all_names", out var all) && all.ValueKind == JsonValueKind.True ? int.MaxValue : 30;
        var o = new JsonObject
        {
            ["before"] = first, ["after"] = second, ["units"] = $"{ModelUnits.UnitText(ModelUnits.Dim.Force, r.Units)}, {r.Units.Length.ToLowerInvariant()}",
            ["summary"] = r.Changes.Count == 0 ? "The two models are the same." : string.Join(", ", new[] { "added", "deleted", "changed", "renamed" }.Where(w => r.Of(w) > 0).Select(w => $"{r.Of(w)} {w}")) + ".",
            ["counts"] = new JsonArray([.. r.Counts.Where(c => c.Before > 0 || c.After > 0).Select(c => (JsonNode)new JsonObject { ["what"] = c.What, ["before"] = c.Before, ["after"] = c.After })]),
            ["changes"] = new JsonArray([.. r.Changes.Select(c => (JsonNode)new JsonObject
            {
                ["group"] = c.Group, ["what"] = c.What, ["count"] = c.Names.Count, ["names"] = Strings(c.Names.Take(most)), ["details"] = Strings(c.Details),
            })]),
        };
        if (r.Notes.Count > 0) o["notes"] = Strings(r.Notes);
        return o;
    }

    static JsonArray Strings(IEnumerable<string> list) => new([.. list.Select(x => (JsonNode)x)]);

    // ---- unused definitions ----

    // What the model's own file will not let go, though nothing shown uses it: the save would refuse the whole change. Tried on a
    // copy of the file in memory, once for each time it was saved.
    static (string Path, DateTime Written, Dictionary<(NameKind Kind, string Name), string> Held) _held;

    static Dictionary<(NameKind Kind, string Name), string> Held(StructuralModel m)
    {
        if (m.OpenedFrom?.Path is not { Length: > 0 } path || !ProgramModelOpen.Takes(path) || !File.Exists(path)) return [];
        var written = File.GetLastWriteTimeUtc(path);
        if (_held.Held is { } have && _held.Path == path && _held.Written == written) return have;
        var held = new Dictionary<(NameKind, string), string>();
        try
        {
            if (ProgramModelOpen.ReadItself(path)?.Model is { } file)
            {
                var records = ProgramModel.Open(ProgramFile.Read(path));
                var sap = path.EndsWith(".sdb", StringComparison.OrdinalIgnoreCase);
                var (edb, sdb) = (sap ? null : new EdbEdits(records), sap ? new SdbEdits(records) : null);
                sdb?.ClearResults();
                foreach (var x in UnusedDefinitions.Find(file).Items)
                    try
                    {
                        if (x.HeldBy.FirstOrDefault(h => held.ContainsKey(h)) is { Name: not null } by) { held[(x.Kind, x.Name)] = $"{NameKinds.Words[NameKinds.WordOf(by.Kind)].One} {by.Name}, which stays, uses it"; continue; }
                        switch (x.Kind)
                        {
                            case NameKind.Material: edb?.DeleteMaterial(x.Name); sdb?.DeleteMaterial(x.Name); break;
                            case NameKind.Frame: edb?.DeleteFrameSection(x.Name); sdb?.DeleteFrameSection(x.Name); break;
                            case NameKind.Shell: edb?.DeleteShellProperty(x.Name); sdb?.DeleteShellSection(x.Name); break;
                            case NameKind.Tendon: edb?.DeleteTendonSection(x.Name); sdb?.DeleteTendonSection(x.Name); break;
                        }
                    }
                    catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException or NotSupportedException or ArgumentException or KeyNotFoundException)
                    {
                        held[(x.Kind, x.Name)] = Regex.Match(ex.Message, @", which (.+?) (uses|refers to|is of|name)\b") is { Success: true } user
                            ? $"the model's file still names it in {user.Groups[1].Value}" : "the Engine cannot take it out of the model's file yet";
                    }
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or EtabsException) { return []; } // the save says what stops it
        _held = (path, written, held);
        return held;
    }

    static (List<UnusedDefinitions.Item> Items, List<string> Left) FindUnused(StructuralModel m)
    {
        var held = Held(m);
        var (items, left) = UnusedDefinitions.Find(m, held.Keys);
        var free = UnusedDefinitions.Find(m).Items;
        foreach (var x in free.Where(x => held.ContainsKey((x.Kind, x.Name)))) left.Add($"{x.Name} stays: {held[(x.Kind, x.Name)]}");
        return (items, left);
    }

    static JsonObject Item(UnusedDefinitions.Item x)
    {
        var o = new JsonObject { ["kind"] = NameKinds.WordOf(x.Kind), ["name"] = x.Name };
        if (x.About.Length > 0) o["about"] = x.About;
        if (x.HeldBy.Count > 0) o["used_by"] = new JsonArray([.. x.HeldBy.Select(h => (JsonNode)new JsonObject { ["kind"] = NameKinds.WordOf(h.Kind), ["name"] = h.Name })]);
        return o;
    }

    static JsonNode Usage(JsonElement a, ICsiLink e)
    {
        var m = Offline(e).Model;
        var name = a.Need("name");
        if (!NameKinds.Words.TryGetValue(a.Need("kind"), out var k) || (k.Kind & UnusedDefinitions.Kinds) == 0) throw new ToolInputException("kind is material, frame_section, shell_section or tendon_section.");
        if (!NameKinds.Names(m, k.Kind).Contains(name)) throw new ToolInputException($"There is no {k.One} '{name}'.");
        return new JsonObject
        {
            ["kind"] = a.Need("kind"), ["name"] = name,
            ["used"] = new JsonArray([.. UnusedDefinitions.Users(m, k.Kind, name).Select(u => (JsonNode)(u.Kind == NameKind.None
                ? new JsonObject { ["place"] = u.Place, ["count"] = u.Count } : new JsonObject { ["kind"] = NameKinds.WordOf(u.Kind), ["name"] = u.Name }))]),
        };
    }

    static JsonNode Unused(JsonElement a, ICsiLink e)
    {
        var (items, left) = FindUnused(Offline(e).Model);
        var o = new JsonObject { ["unused"] = new JsonArray([.. items.Select(x => (JsonNode)Item(x))]) };
        if (left.Count > 0) o["stays"] = Strings(left);
        return o;
    }

    static JsonNode DeleteUnused(JsonElement a, ICsiLink e)
    {
        var offline = Offline(e);
        var held = Held(offline.Model);
        List<(NameKind Kind, string Name)> which;
        if (a.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array)
        {
            which = items.EnumerateArray().Select(x => (Kind(x), x.Need("name"))).Distinct().ToList();
            if (which.Find(x => held.ContainsKey(x)) is { Name: not null } no) throw new ToolInputException($"'{no.Name}' stays: {held[no]}. Nothing was deleted.");
        }
        else which = FindUnused(offline.Model).Items.Select(x => (x.Kind, x.Name)).ToList();
        if (which.Count == 0) throw new ToolInputException("Nothing in the model is unused, so nothing was deleted.");
        return offline.Edit<JsonNode>(m =>
        {
            var gone = Said(() => UnusedDefinitions.Delete(m, which));
            return new JsonObject { ["done"] = $"deleted {Count(gone.Count, "unused definition")}", ["deleted"] = new JsonArray([.. gone.Select(x => (JsonNode)new JsonObject { ["kind"] = NameKinds.WordOf(x.Kind), ["name"] = x.Name })]) };
        });
    }

    // ---- renames ----

    static NameKind Kind(JsonElement a) => NameKinds.Words.TryGetValue(a.Need("kind"), out var k) ? k.Kind
        : throw new ToolInputException($"'kind' is one of {string.Join(", ", NameKinds.Words.Keys)}.");

    static RenameMany.Ask Asked(JsonElement a, StructuralModel m)
    {
        var kind = Kind(a);
        if ((NameKinds.For(m.Target) & kind) == 0) throw new ToolInputException($"{StructuralModel.TargetName(m.Target)} has no {NameKinds.Words[NameKinds.WordOf(kind)].Many} to rename.");
        var only = a.TryGetProperty("names", out var n) && n.ValueKind == JsonValueKind.Array ? n.EnumerateArray().Select(x => x.ToString()).ToList() : null;
        var to = a.TryGetProperty("new_names", out var g) && g.ValueKind == JsonValueKind.Object ? g.EnumerateObject().GroupBy(x => x.Name).ToDictionary(x => x.Key, x => x.Last().Value.ToString(), StringComparer.Ordinal) : null;
        return new(kind, a.Text("find"), a.Text("replace"), a.Text("prefix"), a.Text("suffix"), a.TryGetProperty("match_case", out var c) && c.ValueKind == JsonValueKind.True, only, to);
    }

    static JsonNode Preview(JsonElement a, ICsiLink e)
    {
        var m = Offline(e).Model;
        var ask = Asked(a, m);
        // Nothing asked yet: the names there are.
        if (ask.To is null && ask.Find.Length == 0 && ask.Prefix.Length == 0 && ask.Suffix.Length == 0) return new JsonObject { ["names"] = Strings(NameKinds.Names(m, ask.Kind)), ["renames"] = new JsonArray(), ["can_rename"] = false };
        var rows = Said(() => RenameMany.Plan(m, ask));
        return new JsonObject
        {
            ["renames"] = new JsonArray([.. rows.Select(r => { var o = new JsonObject { ["name"] = r.Was, ["new_name"] = r.Name }; if (r.Problem.Length > 0) o["problem"] = r.Problem; return (JsonNode)o; })]),
            ["can_rename"] = rows.Count > 0 && rows.TrueForAll(r => r.Problem.Length == 0),
        };
    }

    static JsonNode Rename(JsonElement a, ICsiLink e) => Offline(e).Edit<JsonNode>(m =>
    {
        var ask = Asked(a, m);
        var done = Said(() => RenameMany.Apply(m, ask));
        var word = NameKinds.Words[NameKinds.WordOf(ask.Kind)];
        var o = new JsonObject
        {
            ["done"] = $"renamed {done.Rows.Count.ToString(CultureInfo.InvariantCulture)} {(done.Rows.Count == 1 ? word.One : word.Many)}{(done.AlsoCases.Count > 0 ? $" and {Count(done.AlsoCases.Count, "load case")} of the same name" : "")}",
            ["renamed"] = new JsonArray([.. done.Rows.Select(r => (JsonNode)new JsonObject { ["name"] = r.Was, ["new_name"] = r.Name })]),
        };
        if (done.Left.Count > 0) o["check"] = Strings(done.Left.Select(x => "still has the old name: " + x));
        return o;
    });
}
