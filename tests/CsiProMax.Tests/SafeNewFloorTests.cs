using CsiProMax.Model;

/// <summary>
/// A new floor or wall in a SAFE model takes SAFE's own automatic mesh (OBJMESHTYPE "AUTOMESH"), as SAFE 20.1 writes it on its new
/// slab; ETABS's new floor keeps "DEFAULT" (every-option test on SAFE 20.1's RC-PN, Ehab 2026-12-14).
/// </summary>
static class SafeNewFloorTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static string Mesh(AreaAssign a)
    {
        var words = a.Extra.SelectMany(l => l).ToList();
        var at = words.IndexOf("OBJMESHTYPE");
        return at >= 0 && at + 1 < words.Count ? words[at + 1] : "";
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("SAFE model: a new floor or wall meshes automatically, as SAFE 20.1 writes it; ETABS's keeps its default", () =>
        {
            foreach (var (target, want) in new[] { ("safe", "\"AUTOMESH\""), ("etabs", "\"DEFAULT\"") })
            {
                var m = Templates.ConcreteFrame("T", [6], [5], 1, 3);
                m.Target = target;
                var slab = m.AddSlab([(0, 0), (3, 0), (3, 2.5), (0, 2.5)], m.Stories[^1].Name, m.ShellSections.First().Name);
                Check(Mesh(slab) == want, $"{target}: a new floor's mesh is {Mesh(slab)}, not {want}");
            }
            Check(Mesh(new AreaAssign { Extra = [ModelEdit.AreaAssignDefaults(AreaKind.Wall, "safe")] }) == "\"AUTOMESH\"", "a SAFE wall meshes automatically too");
            Check(Mesh(new AreaAssign { Extra = [ModelEdit.AreaAssignDefaults(AreaKind.Wall, "etabs")] }) == "\"DEFAULT\"", "an ETABS wall keeps the default mesh");
        });
    }
}
