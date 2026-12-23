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
            // SAFE 20.1 keeps its curves in format 5, format 7 without its last three fields, as for a new concrete
            // (EdbEdits.AddConcreteMaterial; SAFE every-command test on Ehab's RC-PN, Ahmed 2026-12-17).
            if (!Is(curve, "StressStrainCurve", 7) && !(IsSafe20 && Is(curve, "StressStrainCurve", 5))) throw NoTemplate("a stress-strain curve of format 7");
            SetText(curve.Items![1], "SSC" + (i + 1).ToString(CultureInfo.InvariantCulture));
            curve.Items[2].Number = 0;
            curve.Items[3].Items = null;
            curve.Field("Strain")!.Items = null;
            curve.Field("Stress")!.Items = null;
            if (IsSafe20 && i == 0) Safe20EmptyCurve(material, curve);
        }
        materials.Add(material);
        Changed();
    }

    /// <summary>The curve SAFE 20.1 gave our new rebar and tendon materials, whose own had no points, when it saved the file
    /// again (safe20-not-proven-saved.FDB, Ehab 2026-12-23): no name, three points from -1 to 1, and the hysteresis and
    /// acceptance strains of the material's steel record. A material with no such record keeps the curve with no points.</summary>
    static void Safe20EmptyCurve(Value material, Value curve)
    {
        if (material.Field("Steel") is not { Items: { } steel } || steel.FirstOrDefault(v => v.Class == "MaterialPropertyHysteresisParameters") is not { } hysteresis
            || steel.FirstOrDefault(v => v.Class == "MaterialAcceptanceCriteria") is not { } acceptance) return;
        var c = curve.Items!;
        if (c.FindIndex(v => v.Class == hysteresis.Class && v.Format == hysteresis.Format) is not (> 0 and var h)
            || c.FindIndex(v => v.Class == acceptance.Class && v.Format == acceptance.Format) is not (> 0 and var a)) return;
        SetText(c[1], "");
        c[2].Number = 3;
        c[3].Items = new long[] { 0, 1, 0 }.Select(n => new Value { Kind = Kind.Int32, Number = n }).ToList();
        curve.Field("Strain")!.Items = new[] { -1.0, 0, 1 }.Select(DoubleValue).ToList();
        curve.Field("Stress")!.Items = new[] { -1.0, 0, 1 }.Select(DoubleValue).ToList();
        foreach (var text in c.Skip(4).Where(v => v.Kind == Kind.Text)) SetText(text, "");
        foreach (var (at, from) in new[] { (h, hysteresis), (a, acceptance) })
        {
            var copy = from.Clone();
            c[at] = copy;
        }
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
            var ratio = w == 0 ? 0 : was.Double > 0 ? mass.Double / was.Double : MassPerWeight(materials) ?? throw Refused($"a weight on material {name}, in a file whose materials all weigh 0");
            SetDouble(mass, ratio * w);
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

    /// <summary>A rebar's strain at hardening, ultimate strain and final slope: fields 8 to 10 of its rebar data, where the
    /// reader has them (a new SAFE model's Engine rebar, 0.1 beside the file's 0.09, 2026-12-23).</summary>
    public void SetRebarCurve(string name, double? hardening, double? ultimate, double? finalSlope)
    {
        var m = Model.Section(PropertiesSection).Field("Materials")!.Items!.First(x => x.Field("Name")?.Text == name);
        if (m.Field("Rebar") is not { Items: { Count: > 10 } data }) throw Refused($"the stress-strain curve of material {name}");
        foreach (var (field, value) in new[] { (8, hardening), (9, ultimate), (10, finalSlope) })
            if (value is { } v && data[field].Double != v) SetDouble(data[field], v);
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
        if (type is < 1 or > 9) throw Refused($"link type {type}");
        // A friction isolator made with U1 and U2 linear only: ETABS 23.2 still marks U2 nonlinear, with every friction
        // value 0 and field 15's seventh value 0 (H05b of batch H). Other directions were not saved: U3 is written as U2, the
        // other sliding direction, and U1 alone with nothing nonlinear.
        if (type == 7 && !dofs.Select(d => d.Dof).OrderBy(x => x).SequenceEqual([0, 1])) NotProvenInEtabs($"friction isolator link {name} with directions other than U1 and U2");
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
        if (type == 7)
            foreach (var (dof, _, _) in dofs.Where(d => d.Dof is 1 or 2)) { f[18].Items![dof].Number = 1; SetDouble(f[15].Items![5 + dof], 0); }
        // A damper, plastic (Wen) or multilinear link with effective values only (2026-12-23). The values its form gives a
        // direction that is not nonlinear are those I01 and I11 show beside the nonlinear one: a damper's exponent 1 and its
        // fixed length damper off, Wen's ratio 0 and exponent 2. No ETABS save shows such a link with nothing nonlinear yet.
        // 9 for multilinear plastic is the type number of CSI's own API (PropLink.GetTypeOAPI), whose 1 to 8 are the file's.
        if (type is 2 or 5 or 8 or 9) NotProvenInEtabs($"{(type switch { 2 => "damper", 5 => "plastic (Wen)", 8 => "multilinear elastic", _ => "multilinear plastic" })} link {name} with no nonlinear direction");
        if (type == 2) SetDoubles(f[15].Items!, (12, 1), (13, 2000), (14, 200000), (15, 650));
        if (type == 5) for (var i = 0; i < 6; i++) SetDoubles(f[15].Items!, (6 + i, 0), (12 + i, 2));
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
    /// 0, the overall depth in SlabThickness and the slab thickness, spacing, rib widths and rib axis in fields 28-33).
    /// A membrane slab is modelling type 3, as 00-base's own Plank1 (SetSlabModeling).</summary>
    public void AddSlabPropertyOfType(string name, string like, string slabType, string modeling, double thickness, Ribs? ribs)
    {
        // SAFE 20.1 keeps a stiff slab (2) with membrane and bending thickness 0 (its own slab-stiff.FDB, Ehab 2026-12-22).
        // SAFE 22.7 gives a stiff slab its full thickness in all three (Col_Stiff of Ahmed's models, 0.45 and 0.525 m, 2026-12-23).
        // A mat (5) and a footing (6) are in SAFE 20.1's saves of CPM-M30 and CPM-F24 (safe20-edits5, Ehab 2026-12-06).
        var type = slabType switch { "Slab" => 0, "Drop" => 1, "Stiff" => 2, "Ribbed" => 3, "Mat" => 5, "Footing" => 6, _ => throw Refused($"slab type {slabType}; the proven ones are Slab, Drop and Ribbed") };
        var model = modeling switch { "ShellThin" => 1, "ShellThick" => 2, "Membrane" when type == 0 || !IsSafe20 => 3, _ => throw Refused($"modelling type {modeling}; the proven ones are ShellThin and ShellThick, and Membrane for a plain slab") };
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
        // ETABS 23.2's own stiff slab, mat, footing and membrane drop and ribbed slabs differ from a plain one in these fields too (GP5a).
        if (type == 2 && (IsSafe20 || IsSafe227))
        {
            copy.Field("Color")!.Number = Safe20SlabColour;
            if (IsSafe20)
            {
                SetDouble(copy.Field("MembraneThickness")!, 0);
                SetDouble(copy.Field("BendingThickness")!, 0);
            }
        }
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

    /// <summary>A deck property's values as the .e2k gives them (DECKSLABDEPTH and the rest), in the file's units.</summary>
    public sealed record DeckValues(string ConcreteMaterial, string DeckMaterial, double SlabDepth, double RibDepth, double RibWidthTop, double RibWidthBottom,
        double RibSpacing, double ShearThickness, double UnitWeight, double StudDiameter, double StudHeight, double StudFu);

    /// <summary>Adds a filled or unfilled deck as a copy of a deck of the same type with the Engine's values, as ETABS 23.2
    /// saved H20 of batch H (CPM-DECK, Deck1's row with its depths and rib widths changed: only those fields and the
    /// GUID differ, the colour is Deck1's). The deck sheet must be a steel material; the slab a concrete.</summary>
    public void AddDeckProperty(string name, string like, DeckValues v)
    {
        var shells = Model.Section(PropertiesSection).Field("Shells")?.Items ?? throw NoTemplate("the slab and wall property list");
        if (shells.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second slab, deck or wall property named {name}");
        var sibling = shells.FirstOrDefault(s => s.Field("Name")?.Text == like) ?? throw new InvalidDataException($"The model has no deck property {like}.");
        if (!Is(sibling, "ShellProperty", 10) || sibling.Items![4].Number != 2 || sibling.Field("Deck") is not { Items: { Count: > 18 } }) throw Refused($"a deck like {like}, which is not a deck of the proven format");
        if (sibling.Field("Deck")!.Items![4].Number == 3) throw Refused($"a solid slab deck like {like}; filled and unfilled decks are proven");
        var (concrete, concreteType) = MaterialOf(v.ConcreteMaterial);
        var (sheet, sheetType) = MaterialOf(v.DeckMaterial);
        if (concreteType != ConcreteType) throw Refused($"deck {name} with slab material {v.ConcreteMaterial}, which is not a concrete");
        if (sheetType != 1) throw Refused($"deck {name} with deck material {v.DeckMaterial}, which is not a steel");
        if (new[] { v.SlabDepth, v.RibDepth, v.RibWidthTop, v.RibWidthBottom, v.RibSpacing, v.ShearThickness }.Any(x => !(x > 0))) throw Refused($"deck {name} with a size of 0 or less");
        var copy = Fresh(sibling);
        SetText(copy.Field("Name")!, name);
        copy.Items![ShellPropertyMaterial].Number = concrete;
        var d = copy.Field("Deck")!.Items!;
        d[5].Number = sheet;
        foreach (var (k, x) in new[] { (6, v.SlabDepth), (7, v.ShearThickness), (8, v.RibDepth), (9, v.RibWidthTop), (10, v.RibWidthBottom), (11, v.RibSpacing), (18, v.UnitWeight) }) SetDouble(d[k], x);
        SetDouble(copy.Field("Deck")!.Field("StudDiameter")!, v.StudDiameter);
        SetDouble(copy.Field("Deck")!.Field("StudHeight")!, v.StudHeight);
        SetDouble(copy.Field("Deck")!.Field("StudFu")!, v.StudFu);
        shells.Add(copy);
        Changed();
    }
}
