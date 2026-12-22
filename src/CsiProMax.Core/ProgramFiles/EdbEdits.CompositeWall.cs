using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Composite walls (Define > Wall Sections, Modeling Type "Composite": a steel plate wall filled with concrete), as ETABS
/// 23.2 saved W01 of FINALSAVES2 (2026-12-17): CPM-CW1 added to VD02-spandrel with the form's defaults (4000Psi,
/// A992Fy50, total thickness 300, web and flange plates 12, tie bars 16 at 300). ETABS keeps it as a new wall at the
/// program's defaults (the same record as the file's Wall1 but the name, GUID and colour) with modelling type 7 and its
/// Composite Shear Wall Data in the record's CompositeWallData@2: d d d d d b i i d d d.
///
/// What W01 proves, field by field of that record (Wall1 holds the same defaults, so only values the form shows once
/// place a field): 0 and 1 the web and flange plates (both 12, so which is which is not known), 2 and 4 the total
/// thickness and tie bar spacing (both 300, the same), 3 the tie bar diameter (16), 5 a byte 0 (a wall, not a
/// spandrel), 6 the concrete and 7 the steel by their 1-based place in the material list (2 4000Psi, 1 A992Fy50), 8 the
/// wall length (1200 mm; 150 in an inch file, where the form and ETABS's own .e2k give WALLLENGTH 150), 9 and 10 the
/// in-plane and out-of-plane stiffness modifiers (both 1). The record's own wall thickness (field 41) stays the default
/// wall's (250 in W01, with a total of 300).
/// So a pair of fields W01 shows equal is written only when the Engine's two values are equal too; otherwise, and for a
/// spandrel, it is refused by name until a save with two different values shows which is which.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>A composite wall as the Engine's .e2k says it (PropertyDefs.CompositeWall), in the file's units.</summary>
    public sealed record CompositeWallOf(string Concrete, string Steel, double? Length, double TotalThick, double PlateThick, double FlangeThick, double TieDiameter, double TieSpacing,
        double InPlane, double OutOfPlane, bool Spandrel);

    const int CompositeModel = 7;

    /// <summary>Why the writer cannot write this composite wall exactly, or null: each field W01 does not place.</summary>
    public static string? CompositeWallRefusal(CompositeWallOf c)
    {
        if (c.Spandrel) return "a composite wall used as a spandrel (ISPANDREL Yes): W01 of FINALSAVES2 shows only a wall (the byte at field 5 of CompositeWallData 0)";
        // ETABS keeps a length in every composite wall (field 8; its own .e2k always gives WALLLENGTH, a spandrel's too):
        // without one the file would hold the form's default, which the Engine's model does not say.
        if (c.Length is null) return "a composite wall without WALLLENGTH: the file always keeps one (field 8 of CompositeWallData), and the Engine's model gives none";
        if (c.PlateThick != c.FlangeThick) return $"a composite wall with PLATETHICK {N(c.PlateThick)} and FLANGEPLATETHICK {N(c.FlangeThick)} unequal: W01 has both 12, so which of fields 0 and 1 of CompositeWallData is the web plate is not known";
        if (c.TotalThick != c.TieSpacing) return $"a composite wall with TOTALTHICK {N(c.TotalThick)} and TIEBARSPACING {N(c.TieSpacing)} unequal: W01 has both 300, so which of fields 2 and 4 of CompositeWallData is the total thickness is not known";
        if (c.InPlane != c.OutOfPlane) return $"a composite wall with CSTIFFNESSMODIFIER1 {N(c.InPlane)} and CSTIFFNESSMODIFIER2 {N(c.OutOfPlane)} unequal: W01 has both 1, so which of fields 9 and 10 of CompositeWallData is in-plane is not known";
        return null;
    }

    /// <summary>Adds a composite wall as ETABS 23.2 saved W01: a copy of the file's wall property still at the program's
    /// defaults (Shell-Thin, membrane and bending thickness 0, no layers, not an auto select list), given modelling type 7,
    /// a new colour, the concrete as its material and the Composite Shear Wall Data.</summary>
    public void AddCompositeWall(string name, CompositeWallOf c)
    {
        if (CompositeWallRefusal(c) is { } why) throw Refused(why);
        var shells = Model.Section(PropertiesSection).Field("Shells")?.Items ?? throw NoTemplate("the slab and wall property list");
        if (shells.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second slab, deck or wall property named {name}");
        var (concrete, concreteType) = MaterialOf(c.Concrete);
        var (steel, steelType) = MaterialOf(c.Steel);
        if (concreteType != ConcreteType) throw Refused($"composite wall {name} in {c.Concrete}, which is not a concrete");
        if (steelType != SteelType) throw Refused($"composite wall {name} with plates of {c.Steel}, which is not a steel");
        if (!(c.TotalThick > 0 && c.PlateThick > 0 && c.TieDiameter > 0 && c.Length > 0)) throw Refused($"composite wall {name} with a size of 0 or less");
        var sibling = shells.FirstOrDefault(s => Is(s, "ShellProperty", 10) && s.Items!.Count > 50 && s.Items[4].Number == 3 && s.Items[5].Number == 0 && s.Items[6].Number == 1
            && s.Field("MembraneThickness")!.Double == 0 && s.Field("BendingThickness")!.Double == 0 && s.Field("LayerCount")?.Number == 0 && !IsWallAutoSelect(s)
            && s.Field("CompositeWall") is { Class: "CompositeWallData", Format: 2, Items.Count: 11 })
            ?? PlainWallAtDefaults(shells) ?? throw Refused($"composite wall {name}: the file has no plain wall property with its Composite Shear Wall Data to copy");
        var copy = Fresh(sibling);
        SetText(copy.Field("Name")!, name);
        copy.Items![CompositeModelField].Number = CompositeModel;
        copy.Items[ShellPropertyMaterial].Number = concrete;
        copy.Field("Color")!.Number = NewColour;
        var d = copy.Field("CompositeWall")!.Items!;
        SetDouble(d[0], c.PlateThick);
        SetDouble(d[1], c.FlangeThick);
        SetDouble(d[2], c.TotalThick);
        SetDouble(d[3], c.TieDiameter);
        SetDouble(d[4], c.TieSpacing);
        d[5].Number = 0;
        d[6].Number = concrete;
        d[7].Number = steel;
        SetDouble(d[8], c.Length!.Value);
        SetDouble(d[9], c.InPlane);
        SetDouble(d[10], c.OutOfPlane);
        shells.Add(copy);
        Changed();
    }

    /// <summary>A plain wall property of the file set back to the program's defaults, for a file with none left at them. X01
    /// of FINALSAVES3 (2026-12-22: CPM-CW1 added in the form to Ahmed's run copy, whose seven walls all have thicknesses and
    /// modifiers of their own) holds what every one of those walls holds but these: no notes, membrane and bending
    /// thickness 0, the ten modifiers 1, wall thickness 0.25 m (250 mm in W01), field 46 at 0 and the time dependent
    /// size at 1. A file in inches or feet, whose default thickness no save shows, gives null.</summary>
    Value? PlainWallAtDefaults(List<Value> shells)
    {
        var unit = MillimetresPerUnit();
        if (Math.Abs(unit - 25.4) < 1e-6 || Math.Abs(unit - 304.8) < 1e-6) return null;
        var like = shells.FirstOrDefault(s => Is(s, "ShellProperty", 10) && s.Items!.Count > 50 && s.Items[4].Number == 3 && s.Items[5].Number == 0 && s.Items[6].Number == 1
            && s.Field("LayerCount")?.Number == 0 && !IsWallAutoSelect(s) && s.Field("Modifiers")?.Items is { Count: 10 } && s.Field("TimeDependent")?.Items is { Count: 5 }
            && s.Items[41].Kind == Kind.Double && s.Field("CompositeWall") is { Class: "CompositeWallData", Format: 2, Items.Count: 11 });
        if (like is null) return null;
        var plain = Fresh(like);
        var p = plain.Items!;
        SetText(plain.Field("Notes")!, "");
        SetDouble(plain.Field("MembraneThickness")!, 0);
        SetDouble(plain.Field("BendingThickness")!, 0);
        foreach (var m in plain.Field("Modifiers")!.Items!) SetDouble(m, 1);
        SetDouble(p[41], 250 / unit);
        p[46].Number = 0;
        SetDouble(plain.Field("TimeDependent")!.Items![1], 1);
        return plain;
    }

    const int CompositeModelField = 6;

    /// <summary>The .e2k words of a composite wall's second line from its CompositeWallData (EdbModel's reader), in the order
    /// ETABS 23.2's own .e2k gives them (tests/samples/etabs23-forms-scratch.e2k, Wall2). Where W01 shows two fields equal
    /// (web and flange plates, total thickness and tie spacing, the two modifiers) the first of each pair is read as the
    /// first word; a file with two different values reads them so until a save shows which is which.</summary>
    public static List<string> CompositeWallWords(Value data, Func<long, string> material)
    {
        var d = data.Items!;
        string Q(string s) => CsiProMax.E2k.E2kText.Quote(s);
        return ["CONCMATERIALCOMP", Q(material(d[6].Number)), "STEELMATERIALCOMP", Q(material(d[7].Number)), "WALLLENGTH", N(d[8].Double), "TOTALTHICK", N(d[2].Double),
            "PLATETHICK", N(d[0].Double), "FLANGEPLATETHICK", N(d[1].Double), "TIEBARDIAMETER", N(d[3].Double), "TIEBARSPACING", N(d[4].Double),
            "CSTIFFNESSMODIFIER1", N(d[9].Double), "CSTIFFNESSMODIFIER2", N(d[10].Double), "ISPANDREL", Q(d[5].Number == 0 ? "No" : d[5].Number.ToString(System.Globalization.CultureInfo.InvariantCulture))];
    }
}
