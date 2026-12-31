using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// Engine Commands > Checklist (from Yousef's list, item 4.16, Ahmed 2026-12-31): everything the program's own file does not take from
/// the Engine, and everything it takes that is not proven yet, as steps the engineer does in the program and ticks, each with the
/// objects it is about. The list is made by saving the model into a copy that is thrown away, so it is what a save would say, whole
/// (a save's own message names the first six), and nothing of the engineer's is written.
/// </summary>
public static class ProgramChecklist
{
    public static Tool Tool { get; } = new("program_checklist",
        "Lists what the program's own model file does not take from the Engine's model (it stops the save), and what it takes that is not proven yet, each as a step for the user to do in the program, with the objects it is about. Use it when a save was refused, or before one. Changes and saves nothing.",
        """{"type":"object","properties":{}}""",
        Ask.Never, Run);

    static JsonNode Run(JsonElement a, ICsiLink e)
    {
        var link = e as OfflineEtabs ?? throw new ToolInputException($"This works on the model in the CSI ProMax Engine. Open the {e.Program.Name} file there.");
        var steps = new JsonArray();
        var program = StructuralModel.TargetName(link.Model.Target);
        if (link.Model.OpenedFrom is not { Path.Length: > 0 } from || !File.Exists(from.Path) || Path.GetExtension(from.Path).ToLowerInvariant() is not (".edb" or ".sdb" or ".fdb"))
            return new JsonObject { ["program"] = program, ["file"] = "", ["steps"] = steps, ["note"] = $"This model is not in a file of {program} yet. Save it as one first; the save then says what the file did not take." };
        var copy = Path.Combine(Path.GetTempPath(), "cpm-checklist-" + Guid.NewGuid().ToString("N") + Path.GetExtension(from.Path));
        IReadOnlyList<string> refused, check;
        bool same;
        try
        {
            // On a model of its own: the writer adjusts the one it is given to what the program does.
            var model = ModelFile.FromJson(ModelFile.ToJson(link.ForSave));
            if (Path.GetExtension(from.Path).Equals(".sdb", StringComparison.OrdinalIgnoreCase)) { var r = SdbSave.Save(from.Path, model, copy); (refused, check, same) = (r.Refused, r.NotProven, !r.Written && r.Kept.Count == 0); }
            else { var r = EdbSave.Save(from.Path, model, copy); (refused, check, same) = (r.Refused, [.. EdbSave.NotProven(r.Edits).Union(r.Unproven ?? [])], !r.Written && r.Held is not { Count: > 0 }); }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or InvalidOperationException or ArgumentException or KeyNotFoundException)
        { throw new ToolInputException($"{Path.GetFileName(from.Path)} could not be compared with the model: {ex.Message}"); }
        finally { try { File.Delete(copy); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* the temp folder is cleaned by Windows */ } }
        foreach (var x in refused) Add("refused", x, $"Take this change back here (Edit > Undo) and save. Then make it in {program}: {Short(x)}.");
        if (refused.Count == 0) foreach (var x in check) Add("check", x, $"After the save, open the file in {program} and look at {Short(x)}.");
        return new JsonObject
        {
            ["program"] = program, ["file"] = Path.GetFileName(from.Path), ["refused"] = refused.Count, ["steps"] = steps,
            ["note"] = steps.Count == 0 ? $"{Path.GetFileName(from.Path)} takes every change of the model." : refused.Count > 0 ? "Nothing is saved while one of these is in the model." : "All of these are saved. No file of the program has confirmed them yet.",
        };

        void Add(string kind, string what, string step) =>
            steps.Add(new JsonObject { ["kind"] = kind, ["what"] = what, ["step"] = step, ["objects"] = new JsonArray(Objects(link.Model, what).Select(o => (JsonNode)o).ToArray()) });
    }

    /// <summary>What the line is about, without the writer's own ending.</summary>
    internal static string Short(string what) => Regex.Replace(what, @"(?:,? (?:is|are) not written into|, which the program's file has no place for).*$", "", RegexOptions.Singleline | RegexOptions.CultureInvariant).Trim().TrimEnd('.', ',', ':');

    static readonly Regex Named = new(@"\b(joint|point|frame|beam|column|brace|area|floor|wall|opening|ramp|line|cable|tendon|solid|link)s? (?<n>[^\s,;:()]+)(?: (?:at|on) (?<s>[^,;:()]+))?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The objects a line names, as the view names them (B1@Story2, a joint as joint:5); only those the model has.</summary>
    internal static List<string> Objects(StructuralModel m, string what)
    {
        var stories = m.Stories.Select(s => s.Name).Append(m.Base?.Name ?? "Base").OrderByDescending(s => s.Length).ToList();
        var found = new List<string>();
        foreach (Match x in Named.Matches(what))
        {
            var (kind, name, at) = (x.Groups[1].Value.ToLowerInvariant(), x.Groups["n"].Value.TrimEnd('.'), x.Groups["s"].Value.Trim());
            var story = stories.Find(s => at == s || at.StartsWith(s + " ", StringComparison.Ordinal)) ?? "";
            if (kind is "joint" or "point") { if (m.Points.Exists(p => p.Name == name)) found.Add("joint:" + name + (story.Length > 0 ? "@" + story : "")); }
            else if (name.Contains('@')) found.Add(name);
            else
                found.AddRange(m.LineAssigns.Where(a => a.Label == name && (story.Length == 0 || a.Story == story)).Select(a => a.Label + "@" + a.Story)
                    .Concat(m.AreaAssigns.Where(a => a.Label == name && (story.Length == 0 || a.Story == story)).Select(a => a.Label + "@" + a.Story)));
        }
        return [.. found.Distinct(StringComparer.Ordinal)];
    }
}
