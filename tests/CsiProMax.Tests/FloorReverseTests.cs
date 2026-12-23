using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;

/// <summary>ETABS 23.2 has no floor reverse (F1 of tonight's saves, 2026-12-14: Edit > Edit Shells has Reverse Wall Local 3
/// Axis only, greyed for a floor): reverse_objects refuses a floor of a model for ETABS by name, and still reverses one
/// of a model for SAP2000 (every-option run 2026-12-15).</summary>
static class FloorReverseTests
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("reverse_objects: a floor of a model for ETABS is refused by name, one for SAP2000 is reversed", () =>
        {
            foreach (var target in new[] { "etabs", "sap2000" })
            {
                var m = Templates.ConcreteFrame("Rev", [6], [6], 1, 3);
                m.Target = target;
                var link = new OfflineEtabs(m);
                var floor = link.Model.AreaAssigns.First(a => link.Model.Area(a.Label)!.Kind == AreaKind.Floor);
                var before = link.Model.Area(floor.Label)!.PointNames.ToList();
                var args = JsonDocument.Parse(JsonSerializer.Serialize(new { objects = new[] { floor.Label + "@" + floor.Story } })).RootElement;
                string? refused = null;
                try { PropertyTools.All.Single(x => x.Name == "reverse_objects").Invoke(args, link); }
                catch (Exception ex) { refused = ex.Message; }
                var after = link.Model.Area(floor.Label)!.PointNames;
                if (target == "etabs") Check(refused?.Contains("no floor reverse", StringComparison.Ordinal) == true && after.SequenceEqual(before), "etabs: " + (refused ?? "reversed"));
                else Check(refused is null && !after.SequenceEqual(before), "sap2000: " + (refused ?? "not reversed"));
            }
        });
    }
}
