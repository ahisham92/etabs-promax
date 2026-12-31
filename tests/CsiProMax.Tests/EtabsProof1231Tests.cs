using CsiProMax.Model;

/// <summary>What ETABS 23.2 Ultimate showed on 2026-12-31 of the edits no save had shown until then (docs/NOT-PROVEN.md), and
/// the faults found while its files were made.</summary>
static class EtabsProof1231Tests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("etabs proof 1231: a concrete made a steel starts at a steel's own curve, not at the concrete's Mander one", () =>
        {
            var m = new StructuralModel();
            var concrete = new Dictionary<string, double> { ["E"] = 3e7, ["U"] = 0.2, ["WEIGHTPERVOLUME"] = 25, ["FC"] = 30000, ["STRAINATFC"] = 0.0022 };
            PropertyDefs.SetMaterial(m, "M1", null, "Concrete", null, concrete, new Dictionary<string, string> { ["SSTYPE"] = "Mander" });
            Check(m.Materials[0].Get("SSTYPE") == "Mander" && m.Materials[0].Number("STRAINATFC") == 0.0022, "the concrete's own curve");
            PropertyDefs.SetMaterial(m, "M1", "M1", "Steel", null, new Dictionary<string, double> { ["E"] = 2.1e8, ["U"] = 0.3, ["WEIGHTPERVOLUME"] = 77, ["FY"] = 355000, ["FU"] = 510000 }, new Dictionary<string, string>());
            var steel = m.Materials[0];
            Check(m.Materials.Count == 1 && steel.Get("SSTYPE") == "Simple" && steel.Get("HYSTYPE") == "Kinematic" && steel.Get("STRAINATFC") is null, $"{steel.Get("SSTYPE")} {steel.Get("HYSTYPE")}");
        });
        yield return ("etabs proof 1231: a null line goes with the only story it stands on, and stays while another has it", () =>
        {
            var m = new StructuralModel();
            m.UnparsedLines["LINE CONNECTIVITIES"] = ["  LINE  \"LR1\"  LINE  \"1\"  \"2\"  0", "  LINE  \"LR2\"  LINE  \"3\"  \"4\"  0"];
            m.LineAssigns.Add(new LineAssign { Label = "LR2", Story = "Story1" });
            SlabDefs.DropNullLines(m);
            Check(m.UnparsedLines["LINE CONNECTIVITIES"] is [var left] && left.Contains("LR2"), string.Join(" | ", m.UnparsedLines["LINE CONNECTIVITIES"]));
        });
    }
}
