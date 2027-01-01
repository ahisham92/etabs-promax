using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.ProgramFiles;

/// <summary>
/// Edits an engineer makes one after the other, saved into the program's own file (Ahmed 2027-01-01: "we need everything etabs does we do"). Each line of the
/// list CPM_SCENARIOS names is: a name, a tab, then steps parted by ";;", each "tool|{...}" or "SAVE", which the last step is without being said. Every
/// scenario starts from a fresh copy of CPM_COMMANDS_MODEL. CPM_SCENARIOS_OUT=folder for scenarios.txt (name, WRITTEN / REFUSED / TOOL, words) and
/// each file written, to open in ETABS; CPM_SCENARIOS_ONLY=a regular expression of names.
/// </summary>
static class EdbScenarioTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SCENARIOS") is not { Length: > 0 } list || Environment.GetEnvironmentVariable("CPM_COMMANDS_MODEL") is not { Length: > 0 } model) yield break;
        yield return ("edb save: scenarios of edits, each on a fresh copy of the model", () => Run(model, list, Environment.GetEnvironmentVariable("CPM_SCENARIOS_OUT") ?? Path.Combine(Path.GetTempPath(), "cpm-scenarios")));
    }

    static void Run(string source, string list, string folder)
    {
        Directory.CreateDirectory(folder);
        var only = Environment.GetEnvironmentVariable("CPM_SCENARIOS_ONLY") is { Length: > 0 } o ? new System.Text.RegularExpressions.Regex(o) : null;
        var lines = File.ReadLines(list).Where(l => l.Contains('\t') && l[0] != '#').Select(l => l.Split('\t', 2)).Where(l => only?.IsMatch(l[0]) != false).ToList();
        var report = new List<string>();
        foreach (var line in lines)
        {
            var (state, words) = One(source, line[1], Path.Combine(folder, line[0].Split(' ')[0] + ".EDB"));
            report.Add($"{line[0]}\t{state}\t{words.Replace('\n', ' ')}");
            File.WriteAllLines(Path.Combine(folder, "scenarios.txt"), report);
        }
        if (report.Count(r => r.Split('\t')[1] != "WRITTEN") is > 0 and var bad) throw new Exception($"{bad} of {report.Count} scenarios are not written (see {folder})");
    }

    static (string State, string Words) One(string source, string steps, string output)
    {
        var now = source;
        var words = "";
        OfflineEtabs Open() => new(ProgramModelOpen.ReadItself(now)!.Model);
        var engine = Open();
        var all = steps.Split(";;").Select(s => s.Trim()).ToList();
        if (all[^1] != "SAVE") all.Add("SAVE");
        foreach (var (step, at) in all.Select((s, k) => (s, k)))
        {
            if (step != "SAVE")
            {
                var bar = step.IndexOf('|');
                try { HandModel.Tools[step[..bar]].Run(JsonDocument.Parse(step[(bar + 1)..]).RootElement, engine); }
                catch (Exception e) { return ("TOOL", step[..bar] + ": " + e.Message); }
                continue;
            }
            var made = output + "." + at;
            try
            {
                var r = EdbSave.Save(now, engine.Model, made);
                if (!r.Written || r.Refused.Count > 0) return ("REFUSED", r.Refused.Count > 0 ? string.Join(" | ", r.Refused) : "nothing was written");
                // What the save made opens and reads the same as the model it was made from.
                var left = EdbSave.Differences(EdbSave.Open(made), engine.Model).Where(d => !d.Contains("File saved as")).ToList();
                words = string.Join("; ", EdbSave.NotProven(r.Edits).Concat(r.Unproven ?? []).Distinct().Take(3)) + (left.Count > 0 ? " DIFFERENT: " + string.Join(" | ", left.Take(4)) : "");
                File.Move(made, output, true);
                now = output;
                engine = Open();
            }
            catch (Exception e) { return ("REFUSED", e.Message); }
            finally { File.Delete(made); }
        }
        return ("WRITTEN", words);
    }
}
