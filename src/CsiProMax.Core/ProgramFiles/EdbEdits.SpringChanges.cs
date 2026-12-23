namespace CsiProMax.ProgramFiles;

/// <summary>
/// A point or area spring property the file has, given other stiffnesses (2026-12-23: the writer had only the steps that add,
/// rename and delete one). The numbers are the ones a new spring is given (AddPointSpring, AddAreaSpring), written in their
/// place; everything else of the record stays. No save of ETABS's own shows this change yet.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>Gives a point spring kept by its stiffness (not by links) other stiffnesses UX, UY, UZ, RX, RY and RZ. The terms
    /// between two directions stay: the Engine's form has no box for them.</summary>
    public void SetPointSpringStiffness(string name, IReadOnlyList<double> stiffness)
    {
        if (stiffness.Count != 6) throw Refused($"{stiffness.Count} spring stiffnesses; give six");
        var list = Model.Section(PropertiesSection).Field("PointSprings")?.Items ?? throw NoTemplate("the point spring list");
        var spring = list[DefinitionAt(list, d => d.Field("Name")?.Text, name, "point spring") - 1];
        if (Stiffness(spring)?.Items is not { Count: 21 } terms) throw Refused($"the stiffness of point spring {name}, which is kept by links");
        for (var k = 0; k < 6; k++) SetDouble(terms[k * (k + 3) / 2], stiffness[k]);
        Changed();
        NotProvenInEtabs($"point spring {name} given other stiffnesses");
    }

    /// <summary>Gives an area spring other stiffnesses U1, U2 and U3 per unit area.</summary>
    public void SetAreaSpringStiffness(string name, IReadOnlyList<double> u1u2u3)
    {
        var list = Model.Section(PropertiesSection).Field("AreaSprings")?.Items ?? throw NoTemplate("the area spring list");
        var spring = list[DefinitionAt(list, d => d.Field("Name")?.Text, name, "area spring") - 1];
        string[] fields = ["U1", "U2", "U3"];
        // SAFE 20.1's own CPM-AS1 held U3 again in field 15 (AddAreaSpring): where it does, it follows.
        if (spring.Format == 6 && spring.Items![15].Double == spring.Field("U3")?.Double) SetDouble(spring.Items[15], u1u2u3[2]);
        for (var k = 0; k < 3; k++) SetDouble(spring.Field(fields[k]) ?? throw NoTemplate("an area spring's stiffness"), u1u2u3[k]);
        Changed();
        NotProvenInEtabs($"area spring {name} given other stiffnesses");
    }
}
