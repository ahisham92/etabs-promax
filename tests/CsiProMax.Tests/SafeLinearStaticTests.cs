using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;

/// <summary>
/// SAFE's linear static case starts unstressed or from a nonlinear case: a Preset P-Delta StiffType row is refused on a
/// SAFE model, where it was kept only in the Engine (silent drop, SAFE every-command test on Ehab's SAFE 20.1 file, Ahmed
/// 2026-12-17). ETABS keeps it.
/// </summary>
static class SafeLinearStaticTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static OfflineEtabs Model(string target)
    {
        var link = new OfflineEtabs(Templates.ConcreteFrame("LS", [6, 5], [4], 2, 3.2));
        link.Model.Target = target;
        return link;
    }

    const string Rows = """{"table":"Load Case Definitions - Linear Static","name":"CPM-LS","rows":[{"StiffType":"Preset P-Delta","LoadType":"Load Pattern","LoadName":"Dead","LoadSF":"1.4"}]}""";

    static void Run(OfflineEtabs link, string json) =>
        DefineTools.All.Single(x => x.Name == "define_table_rows").Invoke(JsonDocument.Parse(json).RootElement, link);

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("SAFE linear static: a Preset P-Delta row is refused on a SAFE model, not kept in the Engine only", () =>
        {
            var safe = Model("safe");
            var before = ModelFile.ToJson(safe.Model);
            try { Run(safe, Rows); throw new Exception("SAFE took a Preset P-Delta linear static case"); }
            catch (ToolInputException ex) { Check(ex.Message.StartsWith("SAFE has no Preset P-Delta"), ex.Message); }
            Check(ModelFile.ToJson(safe.Model) == before, "the refusal changed the model");
            // ETABS keeps it: whatever else it says of the row, it is not this refusal.
            try { Run(Model("etabs"), Rows); }
            catch (ToolInputException ex) { Check(!ex.Message.Contains("Preset P-Delta", StringComparison.Ordinal), "ETABS refused it: " + ex.Message); }
        });
    }
}
