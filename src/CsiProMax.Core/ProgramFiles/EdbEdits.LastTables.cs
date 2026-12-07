using System.Globalization;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The last ETABS modelling tables the writer adds (Ahmed 2026-12-04: "finalize today"): a staged construction case and
/// an Other material, each learnt from ETABS 23.2's own save of the same change (edit series 4, 411 and 413).
/// </summary>
public sealed partial class EdbEdits
{
    const int StagedConstructionType = 3, OtherMaterialType = 3, CaseRunState = 10002;
    const int StageOperationAddStructure = 1;

    /// <summary>Adds a nonlinear staged construction case with one stage that adds the whole structure (group All, age 0),
    /// as ETABS 23.2 saved SC1 (411 of series 4, made through the "Load Case Definitions - Nonlinear Staged Construction"
    /// table, since its API has no call for it). ETABS put the case right after the first case (Dead) and moved every
    /// case after it down one place: their indexes, a response spectrum case's modal case and the cases a combination
    /// adds went up by one, and every case already there was marked to run (RunState 10002) where it was not. Only models
    /// whose cases are linear static, modal and response spectrum, with no staged case yet, are proven; others are refused.</summary>
    public void AddStagedConstructionCase(string name, string stage)
    {
        var cases = List(LoadsSection, CaseList, "load cases");
        if (cases.Any(c => c.Items![0].Text == name)) throw Refused($"a second load case named {name}");
        if (cases.Count < 2) throw NoTemplate("a staged construction case (the model has fewer than 2 load cases)");
        foreach (var c in cases)
        {
            if (!Is(c, "LoadCase", 13)) throw NoTemplate("load cases of format 13");
            var type = c.Field("Type")!.Number;
            if (type is not (1 or 6 or ResponseSpectrumType))
                throw Refused($"a staged construction case in a model with case {c.Items![0].Text} of type {type}; only linear static, modal and response spectrum cases are proven");
            if (c.Field("CaseIndex")!.Number != cases.IndexOf(c)) throw NoTemplate("load cases whose index is their place in the list");
        }
        var template = cases.FirstOrDefault(c => c.Field("Type")!.Number == 1 && c.Items![20].Items is [{ Class: "ControlDisplacement" }])
            ?? throw NoTemplate("a linear static case");
        var group = Model.Section(GroupsSection).All("Group").FirstOrDefault(g => g.Field("IsAll")?.Number == 1)
            ?? throw NoTemplate("the group All");
        var groupIndex = Model.Section(GroupsSection).All("Group").ToList().IndexOf(group);

        // The stage: SC1's Stage1 was its only record of this kind, so it is built from 411's fields.
        var stageRecord = Blank("Stage", 1);
        var s = stageRecord.Items!;
        SetDouble(stageRecord.Field("Duration")!, 0);
        SetText(stageRecord.Field("Comment")!, "");
        stageRecord.Field("Output")!.Number = 1;
        SetText(stageRecord.Field("Name")!, stage);
        stageRecord.Field("NOperations")!.Number = 1;
        // Its operation lists, one item each, as 411 kept them (Add Structure, Group, All, age 0): 1, 0, the group's
        // place counted from 1, 0, 0, 0, 1.
        static Value Long(long n) => new() { Kind = Kind.Int32, Number = n };
        void One(Value list, Value item) { list.Items = [item]; list.Rows = 1; list.Columns = 1; }
        One(s[5], Long(StageOperationAddStructure));
        One(s[6], Long(0));
        One(s[7], Long(groupIndex + 1));
        One(s[8], DoubleValue(0));
        One(s[9], Long(0));
        One(s[10], Long(0));
        One(s[11], DoubleValue(1));

        var loadCase = Fresh(template);
        var f = loadCase.Items!;
        SetText(f[0], name);
        SetText(loadCase.Field("DesignName")!, "");
        loadCase.Field("Type")!.Number = StagedConstructionType;
        f[7].Number = 0;
        f[8].Number = -1;
        loadCase.Field("NLoads")!.Number = 0;
        f[18].Items = null;
        var control = f[20].Items![0];
        control.Field("NStages")!.Number = 1;
        control.Items![5].Items = [stageRecord];
        if (f[46].Field("CaseKind") is { } kind) kind.Number = 0;
        loadCase.Field("RunState")!.Number = 0;
        f[53].Number = 0; f[54].Number = 0; f[61].Number = 0;

        const int at = 1;
        // What points at a case by its place, 1-based: a response spectrum case's modal case (field 9) and a combination's
        // case loads (ComboLoad Kind 0).
        foreach (var c in cases)
            if (c.Field("Type")!.Number == ResponseSpectrumType && c.Items![9].Number > at) c.Items[9].Number++;
        foreach (var load in Model.Section(LoadsSection).All("ComboLoad"))
            if (load.Field("Kind")!.Number == 0 && load.Field("Case")!.Number > at) load.Field("Case")!.Number++;
        foreach (var c in cases)
            if (c.Field("RunState")!.Number == 0) c.Field("RunState")!.Number = CaseRunState;
        cases.Insert(at, loadCase);
        for (var i = 0; i < cases.Count; i++) cases[i].Field("CaseIndex")!.Number = i;
        Changed();
    }

    /// <summary>Adds a material of type Other with ETABS 23.2's defaults, as PropMaterial.AddMaterial made OTHER2 (413 of
    /// series 4; the coordinator 2026-12-05: take the API's default): a copy of another Other material with a new name and
    /// GUIDs, the note the API writes, a white colour, no grade, the default isotropic values and an empty stress-strain
    /// curve, which the program draws again itself. A model with no Other material is refused.</summary>
    public void AddOtherMaterial(string name, string like)
    {
        var materials = Model.Section(PropertiesSection).Field("Materials")?.Items ?? throw NoTemplate("the material list");
        if (materials.Any(m => m.Field("Name")?.Text == name)) throw Refused($"a second material named {name}");
        var sibling = (like is "" or "-"
            ? materials.LastOrDefault(m => m.Field("Type")?.Number == OtherMaterialType)
            : materials.FirstOrDefault(m => m.Field("Name")?.Text == like)) ?? throw NoTemplate("an Other material");
        if (!Is(sibling, "MaterialProperty", 3) || sibling.Field("Type")!.Number != OtherMaterialType)
            throw Refused($"a material like {sibling.Field("Name")?.Text}, which is not an Other material of the proven format");
        var material = Fresh(sibling);
        SetText(material.Field("Name")!, name);
        SetText(material.Field("Notes")!, "   added " + DateTime.Now.ToString("M/d/yyyy h:mm:ss tt", CultureInfo.InvariantCulture));
        material.Field("Color")!.Number = 16777215;
        SetText(material.Field("Grade")!, "~NothingString~");
        // ETABS's defaults for an Other material (413, kept in N and mm): E 24821.128 MPa, G 10342.137, U 0.2, A 9.9E-06,
        // weight 2.3563E-05 N/mm3 and mass 2.4028E-09.
        SetDouble(material.Field("MassPerVolume")!, 2.40276960611018E-09);
        SetDouble(material.Field("WeightPerVolume")!, 2.356312161497902E-05);
        foreach (var t in material.Field("Temperatures")?.Items ?? [])
        {
            if (!Is(t, "MaterialTemperature", 4)) throw NoTemplate("a material temperature of format 4");
            foreach (var (field, value) in new[] { ("E", 24821.12840225681), ("G", 10342.136834273671), ("U", 0.2), ("A", 9.9E-06) })
            {
                var values = t.Field(field)?.Items ?? throw NoTemplate($"a material temperature's {field}");
                for (var i = 0; i < 3 && i < values.Count; i++) SetDouble(values[i], value);
            }
        }
        var curves = material.Field("SSCurves")?.Items ?? [];
        foreach (var curve in curves)
        {
            if (!Is(curve, "StressStrainCurve", 7)) throw NoTemplate("a stress-strain curve of format 7");
            SetText(curve.Field("Name")!, "SSC1");
            curve.Items![2].Number = 0;
            curve.Items[3].Items = null;
            curve.Field("Strain")!.Items = null;
            curve.Field("Stress")!.Items = null;
        }
        if (material.Field("SSCurve2") is { Class: "StressStrainCurve" } second) SetText(second.Field("Name")!, "");
        materials.Add(material);
        Changed();
    }
}
