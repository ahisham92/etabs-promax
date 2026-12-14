using CsiProMax.ProgramFiles;

/// <summary>
/// ETABS 20.0 (file format 19.14) on real models (Ehab's PC, 2026-12-14): a model whose steel design was run writes the
/// design envelopes after the steel overwrites, flagged by the steel preferences' second-last byte (22-4337 CABANA); the
/// slab design keeps its reaction tables before the design tables (100 of them in the same model).
/// </summary>
static class Etabs20DesignLayoutTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("ETABS 20.0 layouts: the steel overwrites, envelopes and targets are read inside the steel preferences, the reaction tables inside the slab design", () =>
        {
            var layouts = RecordLayouts.Shipped("ETABS");
            var steel = layouts.Of("SteelPreferences", 12, 1914)!;
            var z = steel[^2]; var y = steel[^1];
            Check(z.Kind == RecordLayouts.Kind.Present && y.Kind == RecordLayouts.Kind.Otherwise, "the preferences end in Z(...) Y(...)");
            Check(z.Items!.Count(f => f.Kind == RecordLayouts.Kind.List) == 2 && y.Items!.Count(f => f.Kind == RecordLayouts.Kind.List) == 3, "Z: overwrites and envelopes; Y: overwrites and the two target lists");
            Check(y.Items!.Any(f => f.Name == "DisplacementTargets") && y.Items!.Any(f => f.Name == "TimePeriodTargets"), "the target lists are named");
            Check(layouts.OfSection(8, 1914)!.All(f => f.Name is not ("DisplacementTargets" or "TimePeriodTargets")), "section 8 no longer reads them after the preferences");
            Check(layouts.Of("SteelEnvelopes", 2) is { Count: 2 } env && env[^1].Kind == RecordLayouts.Kind.RawToRecord, "an envelope is its GUID and its checks kept as read");
            var slab = layouts.Of("SlabDesign", 2, 1914)!;
            var data = layouts.Of("ConcreteEnvelopeData", 9)!;
            Check(data[^1].Kind == RecordLayouts.Kind.List && data[^7].Kind == RecordLayouts.Kind.Text, "a concrete envelope station keeps a text before its last numbers (\"~NothingString~\" in WSP-0001)");
            Check(slab.Count(f => f.Kind == RecordLayouts.Kind.List) >= 4 && slab[^1].Kind == RecordLayouts.Kind.List && slab[^6].Kind == RecordLayouts.Kind.List && slab[^5].Kind == RecordLayouts.Kind.Byte, "the reaction tables list, four bytes, then the design tables");
        });
    }
}
