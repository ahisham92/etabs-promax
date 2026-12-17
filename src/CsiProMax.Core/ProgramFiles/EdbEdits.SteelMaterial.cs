using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A new steel material (Ahmed 2026-12-06, the every-button test on his run copy: CPM-S355). The run copy holds two
/// steels ETABS 23.2 made (A992Fy50, A572Gr50); the new one is a copy of one of them, with new GUIDs, its own name and an
/// emptied stress-strain curve as a new concrete or rebar gets (AddConcreteMaterial, AddUniaxialMaterial), then given the
/// Engine's grade, weight, E, U, A, strengths, curve strains and acceptance strains. The steel record's fields are those
/// the reader prints (EdbModel.Steel): Fy, Fu, Fye, Fue (0-3), curve type (4, 1 simple), hysteresis (5), strain at
/// hardening, at maximum stress, at rupture and the final slope (7-10).
/// </summary>
public sealed partial class EdbEdits
{
    const int SteelType = 1;
    static readonly string[] SteelHysTypes = ["Elastic", "Kinematic", "Takeda", "Pivot", "Concrete", "BRB Hardening", "Degrading", "Isotropic"];

    /// <summary>Adds a steel material as a copy of another steel of the file's.</summary>
    public void AddSteelMaterial(string name, string like)
    {
        var materials = Model.Section(PropertiesSection).Field("Materials")?.Items ?? throw NoTemplate("the material list");
        if (materials.Any(m => m.Field("Name")?.Text == name)) throw Refused($"a second material named {name}");
        var sibling = materials.FirstOrDefault(m => m.Field("Name")?.Text == like) ?? throw new InvalidDataException($"The model has no material {like}.");
        if (!Is(sibling, "MaterialProperty", 3) || sibling.Field("Type")!.Number != SteelType || sibling.Field("SymType")!.Number != 0 || sibling.Field("Steel")?.Items is not { Count: > 10 })
            throw Refused($"a material like {like}, which is not an isotropic steel");
        var material = Fresh(sibling);
        SetText(material.Field("Name")!, name);
        material.Field("Color")!.Number = NewColour;
        var curves = material.Field("SSCurves")?.Items ?? [];
        for (var i = 0; i < curves.Count; i++)
        {
            var curve = curves[i];
            // SAFE 20.1 keeps its curves in format 5, format 7 without its last three fields, as for a new concrete
            // (EdbEdits.AddConcreteMaterial; SAFE every-command test on Ehab's RC-PN, Ahmed 2026-12-17).
            if (!Is(curve, "StressStrainCurve", 7) && !(IsSafe20 && Is(curve, "StressStrainCurve", 5))) throw NoTemplate("a stress-strain curve of format 7");
            curve.Items![2].Number = 0;
            curve.Items[3].Items = null;
            curve.Field("Strain")!.Items = null;
            curve.Field("Stress")!.Items = null;
        }
        materials.Add(material);
        Changed();
    }

    /// <summary>A steel's strengths, simple curve strains, hysteresis and acceptance strains (compression given as
    /// positive, kept negative as the reader shows). A value left null keeps the copy's.</summary>
    public void SetSteelValues(string name, double? fy, double? fu, double? fye, double? fue, string? hysteresis, string? curveType,
        double? hardening, double? maxStress, double? rupture, double? finalSlope, IReadOnlyList<double?>? acceptance)
    {
        var materials = Model.Section(PropertiesSection).Field("Materials")?.Items ?? throw NoTemplate("the material list");
        var m = materials.FirstOrDefault(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no material {name}.");
        if (m.Field("Type")!.Number != SteelType || m.Field("Steel")?.Items is not { Count: > 10 } s) throw Refused($"material {name}, which is not a steel");
        if (curveType is not (null or "Simple")) throw Refused($"a steel curve of type {curveType}; only Simple is written");
        if (hysteresis is not null)
        {
            var h = Array.IndexOf(SteelHysTypes, hysteresis);
            if (h < 0) throw Refused($"a steel hysteresis {hysteresis}");
            s[5].Number = h;
        }
        foreach (var (index, value) in new[] { (0, fy), (1, fu), (2, fye), (3, fue), (7, hardening), (8, maxStress), (9, rupture), (10, finalSlope) })
            if (value is { } v) SetDouble(s[index], v);
        if (acceptance is { Count: 6 } && m.Field("Steel")!.Field("Acceptance")?.Items is { Count: >= 6 } a)
            for (var k = 0; k < 6; k++)
                if (acceptance[k] is { } v) SetDouble(a[k], k < 3 ? v : -v);
        Changed();
    }
}
