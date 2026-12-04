using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.E2k;

/// <summary>The Modeler's tools called with bent input never crash, never corrupt the model (ModelFuzz).</summary>
static class FuzzTests
{
    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("robustness: every Modeler tool, 40 calls each with bent input, refuses in words or leaves a model that still saves and writes", () =>
        {
            var tools = HandModel.Tools.Values;
            // CPM_FUZZ_CALLS and CPM_FUZZ_SEED run it harder or otherwise (while hunting).
            var calls = int.TryParse(Environment.GetEnvironmentVariable("CPM_FUZZ_CALLS"), out var c) ? c : 40;
            var seed = int.TryParse(Environment.GetEnvironmentVariable("CPM_FUZZ_SEED"), out var sd) ? sd : 20261126;
            var findings = ModelFuzz.Run(() => new OfflineEtabs(Templates.ConcreteFrame("Fuzz", [6, 5], [4], 2, 3.2)), tools, calls, seed, TimeSpan.FromMinutes(4));
            Console.WriteLine($"      {tools.Count(ModelFuzz.Fuzzed)} tools, {calls} calls each");
            if (findings.Count > 0)
                throw new Exception($"{findings.Count} findings:\n" + string.Join("\n", findings.Take(40).Select(f => $"  {f.Tool} {f.Args} -> {f.What}")));
        });

        // Core CI 2026-12-04, seed 391899: align_joints trim with a floor as the boundary threw a NullReferenceException.
        yield return ("robustness: align_joints trim or extend with a floor as the boundary is refused in words, and the model is unchanged (seed 391899)", () =>
        {
            var link = new OfflineEtabs(Templates.ConcreteFrame("Fuzz", [6, 5], [4], 2, 3.2));
            var floor = link.Model.Areas.First(a => a.Kind == AreaKind.Floor).Label;
            var beams = link.Model.Lines.Where(l => l.Kind == LineKind.Beam).Select(l => l.Label).ToHashSet();
            var story = link.Model.AreaAssigns.First(a => a.Label == floor).Story;
            var beam = link.Model.LineAssigns.First(a => a.Story == story && beams.Contains(a.Label)).Label;
            var before = E2kWriter.Write(link.Model);
            foreach (var mode in new[] { "trim", "extend" })
            {
                using var doc = System.Text.Json.JsonDocument.Parse($$"""{"mode":"{{mode}}","objects":["{{beam}}@{{story}}"],"boundary":"{{floor}}@{{story}}"}""");
                try { HandModel.Tools["align_joints"].Invoke(doc.RootElement, link); throw new Exception($"{mode} with a floor as the boundary went through"); }
                catch (ToolInputException ex) when (ex.Message.Contains("is not a beam", StringComparison.Ordinal)) { }
            }
            if (E2kWriter.Write(link.Model) != before) throw new Exception("the refused trim changed the model");
            // The CI seed itself: 600 calls at random no longer find anything.
            var findings = ModelFuzz.RunMixed(() => new OfflineEtabs(Templates.ConcreteFrame("Robustness", [6, 5], [4], 2, 3.2)), HandModel.Tools.Values, 600, 391899, TimeSpan.FromMinutes(3));
            if (findings.Count > 0) throw new Exception(string.Join("\n", findings.Select(f => $"  {f.Tool} {f.Args} -> {f.What}")));
        });

        yield return ("robustness: Modeler tools picked at random, one after the other on one model, never crash it or leave it broken", () =>
        {
            var calls = int.TryParse(Environment.GetEnvironmentVariable("CPM_FUZZ_CALLS"), out var c) ? c * 10 : 1500;
            var seed = int.TryParse(Environment.GetEnvironmentVariable("CPM_FUZZ_SEED"), out var sd) ? sd : 20261126;
            var findings = ModelFuzz.RunMixed(() => new OfflineEtabs(Templates.ConcreteFrame("Fuzz", [6, 5], [4], 2, 3.2)), HandModel.Tools.Values, calls, seed, TimeSpan.FromMinutes(4));
            if (findings.Count > 0)
                throw new Exception($"{findings.Count} findings:\n" + string.Join("\n", findings.Take(40).Select(f => $"  {f.Tool} {f.Args} -> {f.What}")));
        });
    }
}
