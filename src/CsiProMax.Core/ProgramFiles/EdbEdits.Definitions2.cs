using System.Globalization;
using static CsiProMax.ProgramFiles.RecordLayouts;
namespace CsiProMax.ProgramFiles;

/// <summary>
/// New rebar and tendon materials, as ETABS 23.2 saves a copy of one (batch H of 2026-12-05, samples/defs: H07 CPM-A416 a
/// copy of A416Gr270, H09 CPM-REBAR a copy of A615Gr60): the copy is the material's record with new GUIDs and its own
/// name, its colour kept, and its stress-strain curve emptied as for a new concrete (named SSC1, no points).
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>Adds a rebar or tendon material as a copy of another of the same type (H07, H09).</summary>
    public void AddUniaxialMaterial(string name, string like)
    {
        var materials = Model.Section(PropertiesSection).Field("Materials")?.Items ?? throw NoTemplate("the material list");
        if (materials.Any(m => m.Field("Name")?.Text == name)) throw Refused($"a second material named {name}");
        var sibling = materials.FirstOrDefault(m => m.Field("Name")?.Text == like) ?? throw new InvalidDataException($"The model has no material {like}.");
        var type = sibling.Field("Type")?.Number;
        if (!Is(sibling, "MaterialProperty", 3) || type is not (RebarType or TendonType) || sibling.Field("SymType")!.Number != UniaxialSym
            || (type == RebarType ? sibling.Field("Rebar") is not { Class: "MaterialPropertyRebar", Format: 4 } : sibling.Field("Tendon") is not { Class: "MaterialPropertyTendon", Format: 5 }))
            throw Refused($"a material like {like}, which is not a rebar or tendon material of the proven format");
        var material = Fresh(sibling);
        SetText(material.Field("Name")!, name);
        var curves = material.Field("SSCurves")?.Items ?? [];
        for (var i = 0; i < curves.Count; i++)
        {
            var curve = curves[i];
            if (!Is(curve, "StressStrainCurve", 7)) throw NoTemplate("a stress-strain curve of format 7");
            SetText(curve.Items![1], "SSC" + (i + 1).ToString(CultureInfo.InvariantCulture));
            curve.Items[2].Number = 0;
            curve.Items[3].Items = null;
            curve.Field("Strain")!.Items = null;
            curve.Field("Stress")!.Items = null;
        }
        materials.Add(material);
        Changed();
    }

    /// <summary>A rebar or tendon material's grade, weight, E, thermal coefficient and strengths (a tendon has no expected
    /// strengths). The weight's mass follows it, as SetMaterialValues does; a uniaxial material keeps E and A first in
    /// its lists (H09: E 199947.98, the rest 0).</summary>
    public void SetUniaxialMaterial(string name, string? grade, double? weight, double? e, double? a, double? fy, double? fu, double? fye, double? fue)
    {
        var materials = Model.Section(PropertiesSection).Field("Materials")?.Items ?? throw NoTemplate("the material list");
        var m = materials.FirstOrDefault(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no material {name}.");
        var type = m.Field("Type")?.Number;
        if (!Is(m, "MaterialProperty", 3) || type is not (RebarType or TendonType) || m.Field("SymType")!.Number != UniaxialSym) throw Refused($"material {name}, which is not a rebar or tendon material");
        if (grade is not null) SetText(m.Field("Grade")!, grade);
        if (weight is { } w)
        {
            if (w < 0) throw Refused($"a weight of {N(w)}");
            var (mass, was) = (m.Field("MassPerVolume")!, m.Field("WeightPerVolume")!);
            if (was.Double <= 0 && w > 0) throw Refused($"a weight on material {name}, whose weight is 0");
            SetDouble(mass, was.Double > 0 ? mass.Double / was.Double * w : 0);
            SetDouble(was, w);
        }
        var temperatures = m.Field("Temperatures")?.Items;
        if (temperatures is not { Count: 1 } || temperatures[0] is not { Class: "MaterialTemperature", Format: 4 } t) throw Refused($"material {name}, which has values at more than one temperature");
        if (e is { } ev) { if (ev <= 0) throw Refused($"a modulus of {N(ev)}"); SetDouble(t.Field("E")!.Items![0], ev); }
        if (a is { } av) SetDouble(t.Field("A")!.Items![0], av);
        var data = type == RebarType ? m.Field("Rebar")! : m.Field("Tendon")!;
        if (type == TendonType && (fye is not null || fue is not null)) throw Refused($"expected strengths on tendon material {name}; a tendon has none");
        foreach (var (field, value) in new[] { ("Fy", fy), ("Fu", fu), ("Fye", fye), ("Fue", fue) })
            if (value is { } v)
            {
                if (v <= 0) throw Refused($"{field} of {N(v)}");
                SetDouble(data.Field(field)!, v);
            }
        Changed();
    }

    const int UniaxialSym = 3;

    /// <summary>Adds a linear link with uncoupled directions, each with its stiffness and damping, as ETABS 23.2 saved H01 of
    /// batch H (CPM-LLIN: U1, U2 and R3 active): a copy of a linear link of the file's with the effective stiffness of the
    /// first direction (field 9) cleared, each active direction flagged (field 17) and its stiffness and damping on the
    /// diagonal of the 6 x 6 matrices (fields 13 and 14, the upper triangle column by column), the rest 0.</summary>
    /// <remarks>A gap (3), hook (4) or rubber isolator (6) with no nonlinear direction is the same record with its type
    /// and the effective stiffness and damping per direction in fields 9 and 10, the coupled matrix left 0 (H06, a rubber
    /// isolator all linear; H02, H03 differ from it only by the nonlinear flags the Engine does not give).</remarks>
    public void AddLinearLink(string name, string like, IReadOnlyList<(int Dof, double Stiffness, double Damping)> dofs, int type = 1)
    {
        if (type is not (1 or 3 or 4 or 6)) throw Refused($"link type {type}; the proven ones are linear, gap, hook and rubber isolator");
        if (dofs.Count == 0 || dofs.Any(d => d.Dof is < 0 or > 5 || d.Stiffness < 0 || d.Damping < 0) || dofs.Select(d => d.Dof).Distinct().Count() != dofs.Count)
            throw Refused("a linear link without its directions, or with a negative value");
        var list = PropertyList("Links", "the link property list");
        var copy = CopyNamed(list, name, like, "link property", "LinkProperty", 8);
        var f = copy.Items!;
        if (f[3].Number != 1) throw Refused($"a link like {like}, which is not linear");
        if (f[12].Items!.Any(x => x.Number != 0)) throw Refused($"a link like {like}, which has fixed directions");
        foreach (var k in new[] { 9, 10, 11, 13, 14 }) foreach (var x in f[k].Items!) SetDouble(x, 0);
        foreach (var x in f[17].Items!) x.Number = 0;
        foreach (var x in f[18].Items!) x.Number = 0;
        int[] diagonal = [0, 2, 5, 9, 14, 20];
        foreach (var (dof, k, c) in dofs)
        {
            f[17].Items![dof].Number = 1;
            if (type == 1) { SetDouble(f[13].Items![diagonal[dof]], k); SetDouble(f[14].Items![diagonal[dof]], c); }
            else { SetDouble(f[9].Items![dof], k); SetDouble(f[10].Items![dof], c); }
        }
        f[3].Number = type;
        f[LinkColour].Number = BatchHLinkColour;
        list.Add(copy);
        Changed();
    }

    /// <summary>The colour ETABS 23.2 gave each link of batch H (Gray8Dark).</summary>
    const int BatchHLinkColour = -2139062272;

    /// <summary>The ribs of a ribbed slab: overall depth, rib widths at top and bottom, spacing and the local axis the ribs
    /// run along (1 or 2).</summary>
    public sealed record Ribs(double OverallDepth, double WidthTop, double WidthBottom, double Spacing, int ParallelTo);

    /// <summary>Adds a slab property of a slab type and modelling type as ETABS 23.2 saved them from a plain slab (batch H,
    /// 2026-12-05): a drop panel (H12: slab type 1 in the deck record's field 19, every thickness the drop's), a plate
    /// (H13: modelling type ShellThick, field 6 = 2) and a ribbed slab (H11: slab type 3, membrane and bending thickness
    /// 0, the overall depth in SlabThickness and the slab thickness, spacing, rib widths and rib axis in fields 28-33).</summary>
    public void AddSlabPropertyOfType(string name, string like, string slabType, string modeling, double thickness, Ribs? ribs)
    {
        var type = slabType switch { "Slab" => 0, "Drop" => 1, "Ribbed" => 3, _ => throw Refused($"slab type {slabType}; the proven ones are Slab, Drop and Ribbed") };
        var model = modeling switch { "ShellThin" => 1, "ShellThick" => 2, _ => throw Refused($"modelling type {modeling}; the proven ones are ShellThin and ShellThick") };
        if (thickness <= 0) throw Refused($"a thickness of {N(thickness)}");
        if ((type == 3) != (ribs is not null)) throw Refused(type == 3 ? "a ribbed slab without its ribs" : "ribs on a slab that is not ribbed");
        if (ribs is not null && (ribs.ParallelTo is not (1 or 2) || ribs.OverallDepth <= thickness || ribs.WidthTop <= 0 || ribs.WidthBottom <= 0 || ribs.Spacing <= ribs.WidthTop))
            throw Refused("ribs that do not fit the slab");
        AddSlabProperty(name, like, thickness);
        var shells = Model.Section(PropertiesSection).Field("Shells")!.Items!;
        var copy = shells[^1];
        var deck = copy.Field("Deck") ?? throw NoTemplate("a slab's deck record");
        if (deck.Items is not { Count: > 19 } d || copy.Items!.Count <= 33) throw NoTemplate("a slab property of the proven format");
        if (d[19].Number != 0 && d[19].Number != type) throw Refused($"a slab like {like} of another slab type");
        d[19].Number = type;
        copy.Items[6].Number = model;
        copy.Field("Color")!.Number = NewColour; // Gray8Dark, as ETABS gave H11-H13
        if (ribs is not null)
        {
            SetDouble(copy.Field("MembraneThickness")!, 0);
            SetDouble(copy.Field("BendingThickness")!, 0);
            SetDouble(copy.Field("SlabThickness")!, ribs.OverallDepth);
            SetDouble(copy.Items[28], thickness);
            SetDouble(copy.Items[29], ribs.Spacing);
            SetDouble(copy.Items[31], ribs.WidthTop);
            SetDouble(copy.Items[32], ribs.WidthBottom);
            copy.Items[33].Number = ribs.ParallelTo;
        }
        Changed();
    }

    /// <summary>The steel frame design code (Design > Steel Frame Design > View/Revise Preferences), only between the
    /// codes ETABS 23.2's own saves showed: AISC 360-16 and 360-10 change the code alone (series 3, 115); AISC 360-22 to
    /// 360-16 also puts back the 360-16 defaults ETABS put back in H15a (frame type, seismic design category, R, Cd,
    /// two options and the demand/capacity limit 0.95), copied from that save, never worked out.</summary>
    public void SetSteelCode(string code)
    {
        var p = SteelPreference();
        var now = p.Field("Code")!.Text;
        if (now == code) return;
        if ((now, code) is ("AISC 360-16", "AISC 360-10") or ("AISC 360-10", "AISC 360-16")) SetText(p.Field("Code")!, code);
        else if ((now, code) is ("AISC 360-22", "AISC 360-16"))
        {
            SetText(p.Field("Code")!, code);
            foreach (var (k, n) in new[] { (6, 1L), (9, 4L), (26, 1L), (27, 1L) })
            {
                if (p.Items![k].Kind != Kind.Int32) throw NoTemplate("the steel preference's options at their places");
                p.Items[k].Number = n;
            }
            SetDouble(p.Field("SystemR")!, 8);
            SetDouble(p.Field("SystemCd")!, 5.5);
            SetDouble(p.Field("SRLimit")!, 0.95);
        }
        else throw Refused($"steel code {now} to {code}; ETABS's saves showed AISC 360-16 to 360-10 and back, and 360-22 to 360-16");
        Changed();
    }

    /// <summary>The steel design demand/capacity limit (SRLimit, H15b).</summary>
    public void SetSteelRatioLimit(double limit)
    {
        if (!(limit > 0 && limit <= 10)) throw Refused($"a demand/capacity limit of {limit}");
        SetDouble(SteelPreference().Field("SRLimit")!, limit);
        Changed();
    }

    Value SteelPreference()
    {
        var p = Model.Section(DesignSection).All("SteelPreferences").ToList();
        if (p.Count != 1 || p[0].Format != 15) throw NoTemplate("one steel design preference of format 15");
        return p[0];
    }
}
