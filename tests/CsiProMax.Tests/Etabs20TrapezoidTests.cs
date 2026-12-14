using CsiProMax.Assistant.Etabs;
using CsiProMax.Model;

/// <summary>
/// ETABS 20.0.0 kept the .e2k's rectangle stand-in for CPM-TRAP when the trapezoid came through its table, and that import
/// deleted the unused concrete rectangles; PropFrame.SetTrapezoidal made the trapezoid and touched nothing else (ETABS 20
/// probe on Ehab's PC, 2026-12-14). These check the values the API call takes, and that ModelerTables uses it.
/// </summary>
static class Etabs20TrapezoidTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("ETABS 20: a concrete trapezoid's API values come from its table row", () =>
        {
            var s = new FrameSection { Name = "CPM-TRAP", Lines = [["MATERIAL", "\"C30\"", "SHAPE", "\"Concrete Trapezoid\""]],
                Tables = new() { ["Concrete Trapezoid"] = [new() { ["t3"] = "0.6", ["t2"] = "0.4", ["t2b"] = "0.3", ["Notes"] = "trap", ["Color"] = "Red" }] } };
            var (material, t3, t2, t2b, notes) = EtabsTrapezoid.Values(s);
            Check(material == "C30", "material from the section: " + material);
            Check(t3 == 0.6 && t2 == 0.4 && t2b == 0.3, $"depth and widths: {t3} {t2} {t2b}");
            Check(notes == "trap", "notes kept");
            var bare = new FrameSection { Name = "CPM-T2", Lines = [["SHAPE", "\"Concrete Trapezoid\""]], Tables = new() { ["Concrete Trapezoid"] = [new() { ["t3"] = "0.6", ["t2"] = "0.4" }] } };
            try { EtabsTrapezoid.Values(bare); throw new Exception("a trapezoid with no bottom width must be refused"); }
            catch (EtabsException ex) { Check(ex.Message.Contains("t2b"), ex.Message); }
        });
        yield return ("ETABS 20: ModelerTables puts a trapezoid through SetTrapezoidal on ETABS older than 23.2, the table on 23.2", () =>
        {
            var src = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Etabs/ModelerTables.cs"));
            Check(src.Contains("EtabsTrapezoid.ByApi(e)") && src.Contains("EtabsTrapezoid.Set(e, x)"), "ModelerTables does not use the API for an older ETABS");
            var api = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Etabs/EtabsTrapezoid.cs"));
            Check(api.Contains("OlderProgram.IsOlder") && api.Contains("SetTrapezoidal"), "the API path is not limited to older versions");
        });
    }
}
