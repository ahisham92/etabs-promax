using System.Text.Json;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;

/// <summary>
/// Each program offers its own options only (Ahmed 2026-12-17 "each program should have his own options only"): an option
/// a program has not is taken out of the tool's input as that program's chat sees it (ToolPrograms.Schema), and the
/// every-option case lists keep no case of it.
/// </summary>
static class ToolOptionsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static JsonElement Shown(string tool, string target)
    {
        var all = HandModel.Tools.Values.Select(t => new CsiProMax.Bridge.ConnectorTools.Def(t.Name, t.Description, JsonDocument.Parse(t.Schema).RootElement.Clone())).ToList();
        return CsiProMax.Bridge.ChatMcp.Shown(all, target).Single(t => t.Name == tool).InputSchema;
    }

    static string[] Enum(JsonElement schema, string name) =>
        [.. schema.GetProperty("properties").GetProperty(name).GetProperty("enum").EnumerateArray().Select(v => v.GetString()!)];

    static bool Prop(JsonElement schema, string name) => schema.GetProperty("properties").TryGetProperty(name, out _);

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("tool options: each program's chat sees its own options only", () =>
        {
            // Functions: PSD and steady state are SAP2000's; SAFE has no functions at all (Ahmed 2026-12-17).
            Check(!Enum(Shown("define_function", ProgramOptions.Etabs), "kind").Contains("psd") && !ToolPrograms.Has(ProgramOptions.Safe, "define_function"), "ETABS functions show SAP2000's PSD, or SAFE shows functions");
            Check(Enum(Shown("define_function", ProgramOptions.Sap2000), "kind").Contains("steady") && Prop(Shown("define_function", ProgramOptions.Sap2000), "units"), "SAP2000 lost its PSD/steady functions");
            // Composite wall: ETABS's only.
            Check(Prop(Shown("define_shell_type", ProgramOptions.Etabs), "composite") && !Prop(Shown("define_shell_type", ProgramOptions.Sap2000), "composite") && !Prop(Shown("define_shell_type", ProgramOptions.Safe), "composite"), "composite wall");
            // SAP2000 has no stories' master/similar/splice, base name, vertical mass, named grid systems or deck templates.
            var stories = Shown("define_stories", ProgramOptions.Sap2000);
            var item = stories.GetProperty("properties").GetProperty("stories").GetProperty("items").GetProperty("properties");
            Check(!Prop(stories, "base_name") && !item.TryGetProperty("master", out _) && !item.TryGetProperty("splice_height", out _) && item.TryGetProperty("height", out _), "SAP2000 story options");
            Check(Shown("define_stories", ProgramOptions.Etabs).GetProperty("properties").GetProperty("stories").GetProperty("items").GetProperty("properties").TryGetProperty("master", out _), "ETABS lost master story");
            Check(!Shown("define_stories", ProgramOptions.Safe).GetProperty("properties").GetProperty("stories").GetProperty("items").GetProperty("properties").TryGetProperty("master", out _), "SAFE shows master stories");
            Check(!Enum(Shown("add_template", ProgramOptions.Sap2000), "kind").Contains("steel_deck") && Enum(Shown("add_template", ProgramOptions.Etabs), "kind").Contains("steel_deck"), "steel deck template");
            Check(!Prop(Shown("define_mass_source", ProgramOptions.Sap2000), "vertical") && Prop(Shown("define_mass_source", ProgramOptions.Etabs), "vertical"), "vertical mass");
            Check(!Enum(Shown("reverse_objects", ProgramOptions.Etabs), "kind").Contains("cable") && Enum(Shown("reverse_objects", ProgramOptions.Sap2000), "kind").Contains("link"), "reverse cables/links");
        });

        yield return ("tool options: the every-option case lists hold no case of an option hidden on that program", () =>
        {
            foreach (var p in new[] { ProgramOptions.Etabs, ProgramOptions.Sap2000, ProgramOptions.Safe })
            {
                var bad = new List<string>();
                foreach (var (name, _) in EngineCases.Read(p))
                {
                    var sp = name.IndexOf(' ');
                    if (sp < 0) continue;
                    var tool = name[..sp];
                    var opt = name[(sp + 1)..];
                    var eq = opt.IndexOf('=');
                    var path = eq < 0 ? opt : opt[..eq];
                    var value = eq < 0 ? null : opt[(eq + 1)..];
                    if (!ToolPrograms.HasOption(p, tool, path, value) || (value is null && path.Contains('.') && !ToolPrograms.HasOption(p, tool, path.Split('.')[0])))
                        bad.Add(name);
                }
                Check(bad.Count == 0, $"{p}: cases of hidden options: {string.Join(", ", bad)}");
            }
        });
    }
}
