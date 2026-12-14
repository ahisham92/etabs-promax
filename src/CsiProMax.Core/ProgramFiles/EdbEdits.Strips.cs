namespace CsiProMax.ProgramFiles;

/// <summary>Design strips: their design type and design, and taking off a strip before others, as ETABS 23.2 saved them in
/// tonight's chain (2026-12-14). E2: CPM-ST2 made a Middle Strip (field 3: 1 Column, 2 Middle), CPM-ST3 Design No with
/// Ignore PT Yes (field 35: 1 to 0, nothing else of the record changed). E4: CPM-ST3, third of five strips, taken off:
/// the strips after it go down one in their joints' lists of connected objects (CPM-SA4 43/4 to 43/3), and its two
/// joints, which held nothing else, keep standing with no list (both lists absent, field 14 = 0).</summary>
public sealed partial class EdbEdits
{
    const int StripLayer = 2, StripDesignType = 3, StripJointsField = 6, StripDoDesign = 35, StripIgnorePT = 36;

    /// <summary>The design type (field 3: 0 No Design, 1 Column, 2 Middle), the design (field 35) and Ignore PT (field 36).
    /// S1 (2026-12-14): CPM-SA sent No Design and Design No, saved with fields 3 and 35 at 0; CPM-SB Column, Design Yes,
    /// Ignore PT Yes, field 36 = 1. A strip not designed keeps field 36 at 0 even when Ignore PT Yes was sent (E2 CPM-ST3).
    /// No Design with Design Yes no save showed.</summary>
    static void SetStripDesign(List<Value> f, string name, string designType, bool design, bool ignorePT = false)
    {
        if (f.Count <= StripIgnorePT || f[StripDesignType].Number is not (0 or 1 or 2) || f[StripDoDesign].Number is not (0 or 1) || f[StripIgnorePT].Number is not (0 or 1))
            throw Refused($"strip {name}, whose design fields no save showed");
        f[StripDesignType].Number = designType switch
        {
            "No Design" when !design => 0,
            "Column" => 1,
            "Middle" => 2,
            _ => throw Refused($"strip design type {designType}{(design ? " with Design Yes" : "")}; no save of the program's own shows it yet"),
        };
        f[StripDoDesign].Number = design ? 1 : 0;
        f[StripIgnorePT].Number = design && ignorePT ? 1 : 0;
    }

    /// <summary>
    /// A SAFE 20.1 strip's design overwrites (S_PTStressCheckData of 39 fields): Design in field 29, Ignore PT in 30 and
    /// the LLRF in 31, as SAFE 20.1 saved CSA5 of its RC-PN example (Ehab's table saves strip-ov-design, -ignorept and
    /// -llrf, 2026-12-14: one field each, nothing else of the record changed). Column to Middle or back is field 3 alone
    /// when no strip of the other layer is in the file (strip-nocross pair); with one, SAFE also moved station marks of
    /// the strips crossing it (strip-ov-type: four stations 7 to 6), which no save explains yet, so that, No Design, a
    /// new layer and a new rebar material are refused by name.
    /// </summary>
    void SetSafe20StripOverwrites(List<Value> f, string name, bool layerB, double llrf, string rebarMaterial, string designType, bool design, bool ignorePT)
    {
        const int Design = 29, IgnorePT = 30, Llrf = 31;
        if (f.Count <= Llrf || f[StripLayer].Number is not (1 or 2) || f[StripDesignType].Number is not (0 or 1 or 2) || f[Design].Number is not (0 or 1) || f[IgnorePT].Number is not (0 or 1))
            throw Refused($"strip {name}, whose design fields no SAFE 20.1 save showed");
        if (f[StripLayer].Number != (layerB ? 2 : 1)) throw Refused($"strip {name} moved to layer {(layerB ? "B" : "A")} in SAFE 20.1's own file (no save shows it yet)");
        var materials = Model.Section(PropertiesSection).Field("Materials")?.Items ?? throw NoTemplate("the material list");
        if (f[14].Number < 1 || f[14].Number > materials.Count || materials[(int)f[14].Number - 1].Field("Name")?.Text != rebarMaterial)
            throw Refused($"strip {name} given rebar material {rebarMaterial} in SAFE 20.1's own file (no save shows it yet)");
        var type = designType switch { "No Design" => 0, "Column" => 1, "Middle" => 2, _ => -1 };
        // A new design type with no strip of the other layer in the file (nothing crosses it) is field 3 alone, as Ehab's
        // strip-nocross-base/-type pair showed (CSA5 Column to Middle, 2026-12-14). With strips of the other layer, SAFE
        // 20.1 also moved station marks of the strips crossing it (strip-ov-type), which no save explains yet.
        var otherLayer = List(ObjectsSection, StripList, "strips").Any(x => x.Items is { Count: > StripLayer } g && g[StripLayer].Number is (1 or 2) && g[StripLayer].Number != f[StripLayer].Number);
        if (type != f[StripDesignType].Number && (type < 1 || f[StripDesignType].Number < 1 || otherLayer))
            throw Refused($"strip {name} made {designType} in SAFE 20.1's own file{(otherLayer ? " (SAFE 20.1 also moves the station marks of the strips crossing it, which no save explains yet)" : " (no save shows it yet)")}");
        f[StripDesignType].Number = type;
        if (type == 0 && design) throw Refused($"strip design type No Design with Design Yes; no save of the program's own shows it yet");
        f[Design].Number = design ? 1 : 0;
        f[IgnorePT].Number = design && ignorePT ? 1 : 0;
        SetDouble(f[Llrf], llrf);
        Changed();
    }

    /// <summary>A joint's link to strip number <paramref name="number"/> taken off; a joint left with nothing has no lists
    /// (E4: CPM-SA3 and CPM-SB3).</summary>
    void DisconnectStrip(Value joint, int number)
    {
        var (types, numbers) = Connections(joint);
        var at = types.Items?.FindIndex(t => t.Number == StripObject) ?? -1;
        while (at >= 0 && at < types.Items!.Count && !(types.Items[at].Number == StripObject && numbers.Items![at].Number == number)) at++;
        if (at < 0 || at >= types.Items!.Count || numbers.Items is null || numbers.Items.Count != types.Items.Count)
            throw new InvalidDataException($"Joint {joint.Items![JName].Text} does not list strip {number}.");
        types.Items.RemoveAt(at);
        numbers.Items.RemoveAt(at);
        if (types.Items.Count == 0) { types.Items = null; numbers.Items = null; }
        joint.Items![JConnected].Number = types.Items?.Count ?? 0;
    }

    /// <summary>After strip number <paramref name="removed"/> went, each later strip's joints name it one lower.</summary>
    void RenumberStrips(List<Value> joints, int removed)
    {
        var strips = List(ObjectsSection, StripList, "strips");
        for (var k = removed - 1; k < strips.Count; k++)
        {
            var (was, now) = (k + 2, k + 1);
            foreach (var j in strips[k].Items![StripJointsField].Items ?? [])
            {
                if (j.Number < 1 || j.Number > joints.Count) throw new InvalidDataException($"Strip {strips[k].Field("Name")?.Text} stands on joint {j.Number}, which the file has not.");
                var (types, numbers) = Connections(joints[(int)j.Number - 1]);
                var at = types.Items?.FindIndex(t => t.Number == StripObject) ?? -1;
                while (at >= 0 && at < types.Items!.Count && !(types.Items[at].Number == StripObject && numbers.Items![at].Number == was)) at++;
                if (at < 0 || at >= types.Items!.Count) throw new InvalidDataException($"Joint {joints[(int)j.Number - 1].Items![JName].Text} does not list strip {was}.");
                numbers.Items![at].Number = now;
            }
        }
    }
}
