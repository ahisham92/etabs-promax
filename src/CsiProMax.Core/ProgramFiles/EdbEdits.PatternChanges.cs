namespace CsiProMax.ProgramFiles;

/// <summary>
/// A load pattern the file has, given another type or self weight multiplier (Define > Load Patterns, Modify Load). The
/// pattern's record holds both as fields of its own (Type, SelfWeight), the same fields a new pattern is given by
/// AddLoadPattern; its linear static case carries the type as its kind only where the model's cases carry one, as a new
/// case does. The SAFE every-option test on Ehab's SAFE 20.1 RC-PN had no step for either (Ahmed 2026-12-17).
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>Sets a load pattern's type (null keeps it) and self weight multiplier (null keeps it).</summary>
    public void ChangeLoadPattern(string name, int? type, double? selfWeight)
    {
        var patterns = List(LoadsSection, LoadPatternList, "load patterns");
        var pattern = patterns.FirstOrDefault(p => Is(p, "LoadPattern", 4) && p.Items![0].Text == name) ?? throw new InvalidDataException($"The model has no load pattern {name}.");
        var was = (int)pattern.Field("Type")!.Number;
        // A notional pattern carries its base pattern, ratio and direction (fields 12-14: 0, 0.002 and 1 on every other
        // pattern of ETABS's), and a change from one puts those back. Nothing else moves with the type (ETABS's own LC2,
        // 2026-12-23: Super Dead to Notional, Prestress-Final and Construction, Notional and Prestress-Final to Other).
        if (type is { } t && t != was)
        {
            if (was == NotionalPatternType) { pattern.Items![12].Number = 0; SetDouble(pattern.Items[13], 0.002); pattern.Items[14].Number = 1; }
            // ETABS adds multi-step cases of its own to such a pattern at each table edit (LC2: LC-PAUTO1 to 5); the case it
            // has for one changed to this type is in no save, so the pattern keeps its own case.
            if (t == PatternLiveAuto || was == PatternLiveAuto) NotProvenInEtabs($"load pattern {name} changed to or from Pattern Live - Auto");
        }
        if (pattern.Field("AutoSeismic")?.Number is not (null or 0) || pattern.Field("AutoWind")?.Number is not (null or 0))
            if (type is { } t2 && t2 != was) throw Refused($"changing the type of load pattern {name}, which has an automatic lateral load");
        if (selfWeight is { } sw) SetDouble(pattern.Field("SelfWeight")!, sw);
        if (type is { } nt && nt != was)
        {
            pattern.Field("Type")!.Number = nt;
            var at = patterns.IndexOf(pattern) + 1;
            foreach (var c in List(LoadsSection, LoadCaseList, "load cases"))
                if (Is(c, "LoadCase", 13) && c.Field("Type")!.Number == 1 && c.Field("NLoads")!.Number == 1
                    && c.Items![18].Items is [{ Class: "LoadAssignment" } load] && load.Field("LoadType")!.Number == 1 && load.Field("LoadName")!.Number == at)
                    if (c.Items[46].Field("CaseKind") is { Number: not 0 } kind && kind.Number == was) kind.Number = nt;
        }
        Changed();
    }
}

public sealed partial class EdbEdits
{
    /// <summary>A concrete the file has, given another strength: its Fc set and its stress-strain curves emptied, as a new
    /// concrete's are when it is copied (AddConcreteMaterial), for the program to work them out again from Fc. SAFE 20.1
    /// only: the SAFE every-option test on Ehab's RC-PN changed 4000Psi's Fc, weight and E (Ahmed 2026-12-17).</summary>
    public void ChangeConcreteStrength(string name, double fc)
    {
        var materials = Model.Section(PropertiesSection).Field("Materials")?.Items ?? throw NoTemplate("the material list");
        var m = materials.FirstOrDefault(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no material {name}.");
        if (!Is(m, "MaterialProperty", 3) || m.Field("Type")!.Number != 2 || m.Field("Concrete") is not { Class: "MaterialPropertyConcrete", Format: 11 } concrete)
            throw Refused($"material {name}, which is not a concrete of the proven format");
        if (fc <= 0) throw Refused($"a concrete strength of {N(fc)}");
        SetDouble(concrete.Field("Fc")!, fc);
        ClearStrengthCurves(name);
    }

    /// <summary>A material's stress-strain curves emptied, as a new one's are, for the program to work them out again.</summary>
    public void ClearStrengthCurves(string name)
    {
        var m = Model.Section(PropertiesSection).Field("Materials")?.Items?.FirstOrDefault(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no material {name}.");
        foreach (var curve in m.Field("SSCurves")?.Items ?? [])
        {
            if (!Is(curve, "StressStrainCurve", 7) && !Is(curve, "StressStrainCurve", 5)) throw NoTemplate("a stress-strain curve of format 5 or 7");
            curve.Items![2].Number = 0;
            curve.Items[3].Items = null;
            curve.Field("Strain")!.Items = null;
            curve.Field("Stress")!.Items = null;
        }
        Changed();
    }
}
