namespace CsiProMax.Model;

/// <summary>
/// What ETABS 23.2's File > New Model > New Model Quick Templates form and its "Structural Geometry and Properties for ..."
/// forms hold, read box by box on Ahmed's PC (2026-11-27). Lengths are in metres and loads in kN/m² (the model's units).
/// </summary>
public sealed class QuickTemplate
{
    /// <summary>blank, grid_only, beam (SAP2000's), steel_deck, staggered_truss, flat_slab, flat_slab_perimeter_beams, waffle_slab, two_way_or_ribbed_slab.</summary>
    public string Kind { get; set; } = "grid_only";
    public string Title { get; set; } = "Model";
    /// <summary>The empty model to build on (SAFE's, BlankFiles.SafeStart), or null for the Engine's own.</summary>
    public StructuralModel? Start { get; set; }

    /// <summary>Grid lines spaced along X (a line at x) and along Y (a line at y), each with its label, as Grid System Data has them.</summary>
    public List<QuickGrid> XGrids { get; set; } = [];
    public List<QuickGrid> YGrids { get; set; } = [];
    /// <summary>Stories from the lowest up (name, height), as Story Data has them; the base level is "Base".</summary>
    public List<(string Name, double Height)> Stories { get; set; } = [];
    /// <summary>SAFE's Story Dimensions (Ehab's SAFE 20.1 picture File/New Model Quick Templates, 2026-12-21): Name of Story
    /// Below names the base level, and the base sits at Model Datum less Story Height Below.</summary>
    public string BaseName { get; set; } = "Base";
    public double BaseElevation { get; set; }
    /// <summary>SAFE's templates: the one story (Model Datum Name) that gets the floor; the stories below and above it hold
    /// the columns only. Null: every story gets a floor, as ETABS's templates do.</summary>
    public string? FloorStory { get; set; }

    // Overhangs
    public double LeftEdge { get; set; }
    public double RightEdge { get; set; }
    public double TopEdge { get; set; }
    public double BottomEdge { get; set; }

    // Structural System Properties (concrete)
    public double SlabThickness { get; set; } = 0.2;
    public double ColumnSize { get; set; } = 0.3;
    public bool StiffAtColumns { get; set; }

    // Drop Panel Dimensions
    public bool DropPanels { get; set; }
    public double DropSize { get; set; } = 3;
    public double DropThickness { get; set; } = 0.35;

    // Beam Dimensions (perimeter beams; Transverse Beam uses the X values)
    public double BeamXDepth { get; set; } = 0.6;
    public double BeamXWidth { get; set; } = 0.3;
    public double BeamYDepth { get; set; } = 0.6;
    public double BeamYWidth { get; set; } = 0.3;

    // Rib Dimensions
    public bool Ribbed { get; set; } = true;
    public double RibDepth { get; set; } = 0.35;
    public double RibWidthTop { get; set; } = 0.125;
    public double RibWidthBottom { get; set; } = 0.12;
    public double RibSpacing { get; set; } = 0.8;
    /// <summary>X or Y: the direction the ribs run along.</summary>
    public string RibDirection { get; set; } = "X";

    // Steel Deck
    public bool SecondaryBeams { get; set; } = true;
    public string SecondaryDirection { get; set; } = "X";
    public double? SecondaryMaxSpacing { get; set; } = 3;
    public int? SecondaryNumber { get; set; }
    /// <summary>none, perimeter or intersecting.</summary>
    public string MomentFrame { get; set; } = "intersecting";
    /// <summary>Special Moment Beams > Specify Type...: the row of Frame Assignments - Moment Frame Beam Connection Type that
    /// every beam of the moment frames gets (Type, ConnLoc, SidePlOpt, RBSOption, x1 to x3 or a to c), or null (checklist 4.17, 2026-12-31).</summary>
    public Dictionary<string, string>? MomentBeams { get; set; }

    // Staggered Truss
    public double VierendeelWidth { get; set; } = 2;
    public int PanelsBefore { get; set; } = 3;
    public int PanelsAfter { get; set; } = 3;
    public bool FirstBayTrussAtTop { get; set; } = true;

    // Load
    public string DeadPattern { get; set; } = "Dead";
    public double DeadLoad { get; set; }
    public string LivePattern { get; set; } = "Live";
    public double LiveLoad { get; set; }

    /// <summary>SAFE's Single Footing, Combined Footing and Base Mat forms: the vertical load P (down) and the moments Mx and
    /// My about X and Y of each load point, in kN and kN-m, and the square each load acts on for punching.</summary>
    public List<FootingLoad> PointLoads { get; set; } = [];
    public double LoadSize { get; set; }
    /// <summary>Combined Footing: X or Y, the direction the two loads are spaced along, and their spacing.</summary>
    public string LoadDirection { get; set; } = "X";
    public double LoadSpacing { get; set; }
    /// <summary>The soil's stiffness under a footing or mat (Subgrade Modulus), force per volume.</summary>
    public double Subgrade { get; set; }
    /// <summary>SAFE's Flat Slab form, Add P/T: its Quick Tendon Layout; null when not ticked.</summary>
    public QuickTendons? Tendons { get; set; }

    /// <summary>none, pinned or fixed.</summary>
    public string Restraints { get; set; } = "pinned";
    /// <summary>rigid, semi-rigid or none.</summary>
    public string Diaphragm { get; set; } = "rigid";

    /// <summary>Edit > Add to Model from Template: the model's own sections picked in Structural System Properties, by
    /// key (column, beam, slab, drop; lat_col, lat_bm, grav_col, grav_bm, sec_bm, deck; t1..t12 for the staggered truss).
    /// A key not given makes the template's own section, unless the model already has one of that name.</summary>
    public Dictionary<string, string> Use { get; set; } = [];
    internal bool Adding { get; set; }
}

/// <summary>One load point of a footing or mat: dead and live P, Mx and My.</summary>
public sealed record FootingLoad(double DeadP, double DeadMx, double DeadMy, double LiveP, double LiveMx, double LiveMy);

/// <summary>One layer of SAFE's Quick Tendon Layout: None, Distributed (a tendon at each spacing) or Banded (within the band width over each grid line).</summary>
public sealed record QuickTendonLayer(string Layout, double Spacing, double BandWidth);

/// <summary>
/// SAFE's Quick Tendon Layout (P/T Data ... of the Flat Slab form), from CSI's own SAFE help, as no picture or save of it is
/// at hand (Ahmed 2026-12-23): layer A along X and layer B along Y, a draped profile, the tendons' force between the
/// minimum and maximum precompression that balances this share of the slab's own weight. Stresses in kN/m², lengths in m.
/// The strands are a first layout for the engineer to change: SAFE's own numbers come from SAFE.
/// </summary>
public sealed record QuickTendons(QuickTendonLayer A, QuickTendonLayer B, string Profile, double MinPrecompression, double MaxPrecompression, double BalanceRatio,
    double StrandArea, double JackStress, double StressingLoss, double LongTermLoss, double CgsTop, double CgsBottom);

public sealed record QuickGrid(string Label, double At, bool Visible = true, string? Bubble = null);

public static class QuickTemplates
{
    public static readonly string[] Kinds =
        ["blank", "grid_only", "beam", "steel_deck", "staggered_truss", "flat_slab", "flat_slab_perimeter_beams", "waffle_slab", "two_way_or_ribbed_slab", "single_footing", "combined_footing", "base_mat"];

    /// <summary>SAFE's own templates (Ehab's SAFE 20.1 pictures, 2026-12-21).</summary>
    public static readonly string[] SafeOnly = ["single_footing", "combined_footing", "base_mat"];

    /// <summary>The section names ETABS 23.2's template forms list (Structural System Properties).</summary>
    public static readonly string[] SteelDeckSections = ["A-LatCol", "A-LatBm", "A-GravCol", "A-GravBm", "A-CompBm", "Deck1"];
    public static readonly string[] StaggeredTrussSections = ["A-TrChdW10", "A-TrWebW10", "A-LatCol", "A-LatBm", "Plank1"];

    /// <summary>
    /// Why a template is not in a program, or null when it is. The steel deck template is ETABS's: SAP2000 26.3 has no
    /// deck section (by reflection its cPropArea has no Deck method, only Shell, Plane, Asolid and the shell layers, and its
    /// table list has no deck table: the PC, 2026-12-16), so on a SAP2000 model it is refused by name, not built as
    /// sections SAP2000 cannot hold.
    /// </summary>
    public static string? NotIn(string kind, string target)
    {
        if (SafeOnly.Contains(kind.ToLowerInvariant()) && target != "safe")
            return $"The {kind.Replace('_', ' ')} template is {StructuralModel.TargetName("safe")}'s own: {StructuralModel.TargetName(target)} has no such template.";
        if (!kind.Equals("steel_deck", StringComparison.OrdinalIgnoreCase) || target != "sap2000") return null;
        var name = StructuralModel.TargetName(target);
        return $"{name} has no steel deck template: it is {StructuralModel.TargetName("etabs")}'s own ({name} has no deck sections; its area sections are Shell, Plane and Asolid). Use another template, or make the model for {StructuralModel.TargetName("etabs")} first (set_model_program).";
    }

    public static StructuralModel Build(QuickTemplate t)
    {
        var kind = Kinds.FirstOrDefault(k => k.Equals(t.Kind, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException($"The template is one of {string.Join(", ", Kinds)}, not '{t.Kind}'.");
        if (t.Stories.Count == 0) throw new ArgumentException("Give at least one story.");
        var m = t.Start ?? ModelEdit.New(string.IsNullOrWhiteSpace(t.Title) ? "Model" : t.Title.Trim(), t.BaseElevation);
        m.Stories[0].Elevation = t.BaseElevation;
        if (string.IsNullOrWhiteSpace(t.BaseName)) throw new ArgumentException("Give the base level a name.");
        m.Stories[0].Name = t.BaseName.Trim();
        foreach (var (name, height) in t.Stories) m.AddStory(name, height);
        if (t.FloorStory is { } floor && !t.Stories.Exists(s => s.Name == floor)) throw new ArgumentException($"'{floor}' is not one of the stories.");
        if (kind == "blank") return m;

        if (t.XGrids.Count == 0 || t.YGrids.Count == 0) throw new ArgumentException("Give at least one grid line each way.");
        foreach (var (g, dir) in t.XGrids.Select(g => (g, "X")).Concat(t.YGrids.Select(g => (g, "Y"))))
        {
            m.AddGrid(g.Label, dir, g.At);
            var line = m.Grids[^1];
            line.Extra = ["VISIBLE", g.Visible ? "\"Yes\"" : "\"No\"", "BUBBLELOC", "\"" + (g.Bubble ?? (dir == "X" ? "End" : "Start")) + "\""];
        }
        if (kind == "grid_only") return m;

        var xs = t.XGrids.Select(g => g.At).Distinct().OrderBy(v => v).ToArray();
        var ys = t.YGrids.Select(g => g.At).Distinct().OrderBy(v => v).ToArray();
        string? dia = t.Diaphragm.ToLowerInvariant() switch
        {
            "rigid" => "D1",
            "semi-rigid" or "semirigid" => "D1",
            "none" or "no diaphragm" => null,
            _ => throw new ArgumentException("The floor diaphragm is rigid, semi-rigid or none."),
        };
        var stories = t.Stories.Select(s => s.Name).ToList();

        if (SafeOnly.Contains(kind)) { Footing(m, t, kind, xs, ys, t.FloorStory ?? stories[0]); return m; }
        if (kind == "beam")
        {
            // SAP2000's Beam template: a continuous beam over the grid lines, restrained at each one.
            m.AddRectangularSection("Beam1", ModelEdit.DefaultConcrete, 0.5, 0.3, beam: true);
            var story = stories[^1];
            for (var i = 0; i + 1 < xs.Length; i++) m.AddBeam(xs[i], ys[0], xs[i + 1], ys[0], story, "Beam1");
            var r = t.Restraints.ToLowerInvariant();
            if (r != "none") foreach (var x in xs) m.AddSupport(x, ys[0], story, r == "fixed");
            return m;
        }
        switch (kind)
        {
            case "steel_deck": SteelDeck(m, t, xs, ys, stories, dia); break;
            case "staggered_truss": StaggeredTruss(m, t, xs, ys, stories, dia); break;
            default: Concrete(m, t, kind, xs, ys, stories, dia); break;
        }
        if (dia is not null && t.Diaphragm.StartsWith("semi", StringComparison.OrdinalIgnoreCase))
            foreach (var d in m.Diaphragms.Where(d => d.Name == dia)) d.Type = "SEMIRIGID";
        Supports(m, t, xs, ys, kind, m.Stories[0].Name);
        // Every floor the template makes: SAFE's has one, on its datum; ETABS's one a story.
        if (t.Tendons is { } pt) foreach (var s in t.FloorStory is { } only ? [only] : stories) Tendons(m, t, pt, xs, ys, s);
        return m;
    }

    /// <summary>Edit > Add to Model from Template > 3D Structure: the template's members on these stories of the model
    /// (lowest first) over these grid lines, with the model's own sections where picked.</summary>
    public static void AddTo(StructuralModel m, QuickTemplate t, IReadOnlyList<string> stories, double[] xs, double[] ys)
    {
        var kind = Kinds.FirstOrDefault(k => k.Equals(t.Kind, StringComparison.OrdinalIgnoreCase));
        if (kind is null or "blank" or "grid_only" or "beam" || SafeOnly.Contains(kind)) throw new ArgumentException($"A 3D template is steel_deck, staggered_truss, flat_slab, flat_slab_perimeter_beams, waffle_slab or two_way_or_ribbed_slab, not '{t.Kind}'.");
        if (NotIn(kind, m.Target) is { } notIn) throw new ArgumentException(notIn);
        if (stories.Count == 0) throw new ArgumentException("Pick the top and bottom stories.");
        var low = m.Stories.FindIndex(s => s.Name == stories[0]);
        if (low < 1) throw new ArgumentException($"'{stories[0]}' is not a story above the base.");
        xs = xs.Distinct().OrderBy(v => v).ToArray(); ys = ys.Distinct().OrderBy(v => v).ToArray();
        if (xs.Length == 0 || ys.Length == 0) throw new ArgumentException("The grid system needs at least one grid line each way.");
        foreach (var (key, name) in t.Use)
            if (!m.FrameSections.Exists(f => f.Name == name) && !m.ShellSections.Exists(f => f.Name == name))
                throw new ArgumentException($"The model has no section '{name}' (for {key}).");
        string? dia = t.Diaphragm.ToLowerInvariant() switch
        {
            "rigid" or "semi-rigid" or "semirigid" => m.Diaphragms.FirstOrDefault()?.Name ?? "D1",
            "none" or "no diaphragm" => null,
            _ => throw new ArgumentException("The floor diaphragm is rigid, semi-rigid or none."),
        };
        var list = stories.ToList();
        t.Adding = true;
        switch (kind)
        {
            case "steel_deck": SteelDeck(m, t, xs, ys, list, dia); break;
            case "staggered_truss": StaggeredTruss(m, t, xs, ys, list, dia); break;
            default: Concrete(m, t, kind, xs, ys, list, dia); break;
        }
        if (dia is not null && t.Diaphragm.StartsWith("semi", StringComparison.OrdinalIgnoreCase))
            foreach (var d in m.Diaphragms.Where(d => d.Name == dia)) d.Type = "SEMIRIGID";
        Supports(m, t, xs, ys, kind, m.Stories[low - 1].Name);
        if (t.Tendons is { } pt)
        {
            // The form's values come in kN and m; the model's own slab gives the depth.
            double f = 1 / (ModelUnits.ForceKn(m.Units.Force) ?? 1), l = 1 / (ModelUnits.LengthM(m.Units.Length) ?? 1), stress = f / (l * l);
            QuickTendonLayer Own(QuickTendonLayer x) => new(x.Layout, x.Spacing * l, x.BandWidth * l);
            pt = new(Own(pt.A), Own(pt.B), pt.Profile, pt.MinPrecompression * stress, pt.MaxPrecompression * stress, pt.BalanceRatio,
                pt.StrandArea * l * l, pt.JackStress * stress, pt.StressingLoss * stress, pt.LongTermLoss * stress, pt.CgsTop * l, pt.CgsBottom * l);
            if (xs.Length < 2 || ys.Length < 2) throw new ArgumentException("Tendons need two grid lines each way at least.");
            foreach (var s in list)
            {
                t.SlabThickness = SlabDefs.SlabThicknessAt(m, s, [[xs[0] * 0.6 + xs[1] * 0.4, ys[0] * 0.6 + ys[1] * 0.4]]) ?? throw new ArgumentException("The slab section has no thickness to lay tendons in.");
                Tendons(m, t, pt, xs, ys, s);
            }
        }
    }

    /// <summary>The section for this key: the one picked (Add to Model), else the template's own, made unless the model has it.</summary>
    private static string Sec(StructuralModel m, QuickTemplate t, string key, string name, Action make)
    {
        if (t.Use.TryGetValue(key, out var use) && !string.IsNullOrWhiteSpace(use))
        {
            if (use == name) { if (!t.Adding || !m.FrameSections.Exists(f => f.Name == name) && !m.ShellSections.Exists(f => f.Name == name)) make(); return name; }
            // A pick names a section the model has (a new model's SteelCol and SteelBm); one it lacks would leave members
            // on no section.
            if (!m.FrameSections.Exists(f => f.Name == use) && !m.ShellSections.Exists(f => f.Name == use))
                throw new ArgumentException($"The section '{use}' is not in the model.");
            return use;
        }
        // A new model makes the template's sections over the seed's; adding to a model keeps the model's own of that name.
        // A new SAFE model starts with SAFE's own sections: its auto select lists (A-LatCol, A-LatBm, A-CompBm) and Deck1,
        // which its Steel Deck template is made of, stay; its ConcCol gives way to the size the form asks for.
        if (!t.Adding && (m.FrameSections.Exists(f => f.Name == name && f.Shape == "Auto Select") || name == "Deck1" && m.ShellSections.Exists(f => f.Name == name))) return name;
        if (!t.Adding && m.FrameSections.RemoveAll(f => f.Name == name) > 0)
            foreach (var p in m.Passthrough) p.Lines.RemoveAll(l => E2k.E2kText.Tokenize(l) is ["CONCRETESECTION", var n, ..] && E2k.E2kText.Unquote(n) == name);
        if (!t.Adding || !m.FrameSections.Exists(f => f.Name == name) && !m.ShellSections.Exists(f => f.Name == name)) make();
        return name;
    }

    // ---- concrete floors: flat slab, flat slab with perimeter beams, waffle, two way or ribbed ----

    private static void Concrete(StructuralModel m, QuickTemplate t, string kind, double[] xs, double[] ys, List<string> stories, string? dia)
    {
        Positive(t.SlabThickness, "The slab thickness"); Positive(t.ColumnSize, "The column size");
        const string conc = ModelEdit.DefaultConcrete;
        var col = Sec(m, t, "column", "ConcCol", () => m.AddRectangularSection("ConcCol", conc, t.ColumnSize, t.ColumnSize, beam: false));
        string slab;
        if (kind == "waffle_slab" || kind == "two_way_or_ribbed_slab" && t.Ribbed)
        {
            Positive(t.RibDepth, "The rib depth"); Positive(t.RibSpacing, "The rib spacing");
            var ribs = new PropertyDefs.Ribs(t.RibDepth, t.RibWidthTop, t.RibWidthBottom, t.RibSpacing, t.RibDirection.Equals("Y", StringComparison.OrdinalIgnoreCase) ? 2 : 1);
            slab = kind == "waffle_slab" ? Sec(m, t, "slab", "Waffle1", () => Waffle(m, "Waffle1", t.SlabThickness, conc, ribs))
                : Sec(m, t, "slab", "Ribbed1", () => PropertyDefs.SetShellType(m, "Ribbed1", null, false, "Ribbed", "ShellThin", t.SlabThickness, conc, false, ribs));
        }
        else
            slab = Sec(m, t, "slab", "Slab1", () => PropertyDefs.SetShellType(m, "Slab1", null, false, "Slab", kind == "two_way_or_ribbed_slab" ? "ShellThin" : "ShellThick", t.SlabThickness, conc, false));
        string? drop = null, stiff = null;
        var drops = t.DropPanels && kind is "flat_slab" or "flat_slab_perimeter_beams" or "waffle_slab";
        if (drops)
        {
            Positive(t.DropSize, "The drop panel size"); Positive(t.DropThickness, "The drop panel thickness");
            drop = Sec(m, t, "drop", "Drop1", () => PropertyDefs.SetShellType(m, "Drop1", null, false, "Drop", "ShellThick", t.DropThickness, conc, false));
        }
        if (t.StiffAtColumns) stiff = Sec(m, t, "stiff", "Stiff1", () => PropertyDefs.SetShellType(m, "Stiff1", null, false, "Stiff", "ShellThin", Math.Max(t.SlabThickness, t.DropPanels ? t.DropThickness : 0) * 2, conc, false));
        string? beamX = null, beamY = null;
        if (kind == "flat_slab_perimeter_beams")
        {
            Positive(t.BeamXDepth, "The X-direction beam depth"); Positive(t.BeamYDepth, "The Y-direction beam depth");
            Positive(t.BeamXWidth, "The X-direction beam width"); Positive(t.BeamYWidth, "The Y-direction beam width");
            if (t.Use.TryGetValue("beam", out var b) && !string.IsNullOrWhiteSpace(b)) beamX = beamY = b;
            else
            {
                beamX = Sec(m, t, "beam_x", "ConcBmX", () => m.AddRectangularSection("ConcBmX", conc, t.BeamXDepth, t.BeamXWidth, beam: true));
                beamY = Sec(m, t, "beam_y", "ConcBmY", () => m.AddRectangularSection("ConcBmY", conc, t.BeamYDepth, t.BeamYWidth, beam: true));
            }
        }
        else if (kind == "two_way_or_ribbed_slab")
        {
            Positive(t.BeamXDepth, "The transverse beam depth"); Positive(t.BeamXWidth, "The transverse beam width");
            beamX = beamY = Sec(m, t, "beam", "ConcBm", () => m.AddRectangularSection("ConcBm", conc, t.BeamXDepth, t.BeamXWidth, beam: true));
        }

        double x0 = xs[0] - t.LeftEdge, x1 = xs[^1] + t.RightEdge, y0 = ys[0] - t.BottomEdge, y1 = ys[^1] + t.TopEdge;
        var px = Edges(xs, x0, x1); var py = Edges(ys, y0, y1);
        foreach (var story in stories)
        {
            foreach (var x in xs) foreach (var y in ys) m.AddColumn(x, y, story, col);
            if (t.FloorStory is { } floor && floor != story) continue; // SAFE: columns only, below and above the floor
            for (var i = 0; i + 1 < px.Length; i++)
                for (var j = 0; j + 1 < py.Length; j++)
                {
                    var a = m.AddSlab([(px[i], py[j]), (px[i + 1], py[j]), (px[i + 1], py[j + 1]), (px[i], py[j + 1])], story, slab, dia);
                    Loads(m, t, a.Label, story);
                }
            foreach (var x in xs) foreach (var y in ys)
            {
                if (drop is not null) Square(m, x, y, t.DropSize, x0, x1, y0, y1, story, drop, dia);
                if (stiff is not null) Square(m, x, y, t.ColumnSize, x0, x1, y0, y1, story, stiff, dia);
            }
            if (kind == "flat_slab_perimeter_beams")
            {
                foreach (var y in new[] { ys[0], ys[^1] }.Distinct()) for (var i = 0; i + 1 < xs.Length; i++) m.AddBeam(xs[i], y, xs[i + 1], y, story, beamX!);
                foreach (var x in new[] { xs[0], xs[^1] }.Distinct()) for (var j = 0; j + 1 < ys.Length; j++) m.AddBeam(x, ys[j], x, ys[j + 1], story, beamY!);
            }
            else if (kind == "two_way_or_ribbed_slab")
            {
                // A two way slab has beams on every grid line; ribs run between the beams across them (Transverse Beam).
                var ribsAlongX = t.RibDirection.Equals("X", StringComparison.OrdinalIgnoreCase);
                if (!t.Ribbed || !ribsAlongX) foreach (var y in ys) for (var i = 0; i + 1 < xs.Length; i++) m.AddBeam(xs[i], y, xs[i + 1], y, story, beamX!);
                if (!t.Ribbed || ribsAlongX) foreach (var x in xs) for (var j = 0; j + 1 < ys.Length; j++) m.AddBeam(x, ys[j], x, ys[j + 1], story, beamY!);
            }
        }
    }

    /// <summary>A waffle slab section: ribs both ways at the one spacing.</summary>
    private static void Waffle(StructuralModel m, string name, double thickness, string material, PropertyDefs.Ribs ribs) =>
        PropertyDefs.SetShellType(m, name, null, false, "Waffle", "ShellThin", thickness, material, false, ribs with { Spacing2 = ribs.Spacing });

    // ---- SAFE's footings and mat ----

    /// <summary>
    /// SAFE's Single Footing, Combined Footing and Base Mat. CSI's help gives the sizes: a footing reaches the edge distances
    /// from its load (a combined one from the load next to that edge), a mat from the outer grid lines, with the typical point
    /// loads at the grid crossings. Where SAFE puts a footing on the grid is not shown anywhere: the first load is at the first
    /// grid crossing here (docs/NOT-PROVEN.md). P is down; Mx and My turn about X and Y.
    /// </summary>
    private static void Footing(StructuralModel m, QuickTemplate t, string kind, double[] xs, double[] ys, string story)
    {
        var mat = kind == "base_mat";
        Positive(t.SlabThickness, mat ? "The mat thickness" : "The footing thickness"); Positive(t.Subgrade, "The subgrade modulus");
        if (t.LoadSize < 0) throw new ArgumentException("The load size is 0 or more.");
        if (new[] { t.LeftEdge, t.RightEdge, t.TopEdge, t.BottomEdge }.Any(v => v < 0) || !mat && (!(t.LeftEdge + t.RightEdge > 0) || !(t.TopEdge + t.BottomEdge > 0)))
            throw new ArgumentException("The edge distances are 0 or more, and a footing needs a size each way.");
        var (name, type) = mat ? ("Mat1", "Mat") : ("Footing1", "Footing");
        PropertyDefs.SetShellType(m, name, null, false, type, "ShellThick", t.SlabThickness, ModelEdit.DefaultConcrete, false);
        PropertyDefs.SetSpring(m, "area", "ASpr1", new Dictionary<string, double> { ["U3"] = t.Subgrade });
        var at = new List<(double X, double Y, FootingLoad Load)>();
        if (t.PointLoads.Count < (kind == "combined_footing" ? 2 : 1)) throw new ArgumentException("Give the loads of each load point.");
        if (mat) at.AddRange(xs.SelectMany(x => ys.Select(y => (x, y, t.PointLoads[0]))));
        else at.Add((xs[0], ys[0], t.PointLoads[0]));
        if (kind == "combined_footing")
        {
            Positive(t.LoadSpacing, "The load spacing");
            at.Add(t.LoadDirection.Equals("Y", StringComparison.OrdinalIgnoreCase) ? (xs[0], ys[0] + t.LoadSpacing, t.PointLoads[1]) : (xs[0] + t.LoadSpacing, ys[0], t.PointLoads[1]));
        }
        double[] px = Edges(at.Select(p => p.X).Distinct().Order().ToArray(), at.Min(p => p.X) - t.LeftEdge, at.Max(p => p.X) + t.RightEdge);
        double[] py = Edges(at.Select(p => p.Y).Distinct().Order().ToArray(), at.Min(p => p.Y) - t.BottomEdge, at.Max(p => p.Y) + t.TopEdge);
        // A mat is one slab a bay, as the other templates' floors; a footing is one slab.
        if (!mat) (px, py) = ([px[0], px[^1]], [py[0], py[^1]]);
        if (px.Length < 2 || py.Length < 2) throw new ArgumentException("The mat needs a size each way: two grid lines or an edge distance.");
        for (var i = 0; i + 1 < px.Length; i++)
            for (var j = 0; j + 1 < py.Length; j++)
                PropertyDefs.Put(m.AddSlab([(px[i], py[j]), (px[i + 1], py[j]), (px[i + 1], py[j + 1]), (px[i], py[j + 1])], story, name, null).Extra, "SPRINGPROP", E2k.E2kText.Quote("ASpr1"));
        foreach (var (x, y, l) in at)
        {
            var point = m.PointAt(x, y).Name;
            var sizes = new List<Dictionary<string, string>>();
            void Put(string pattern, string type, double p, double mx, double my)
            {
                if (p == 0 && mx == 0 && my == 0) return;
                Pattern(m, pattern, type);
                var v = new Dictionary<string, double>();
                if (p != 0) v["fz"] = -p;
                if (mx != 0) v["mx"] = mx;
                if (my != 0) v["my"] = my;
                m.PointLoads.Add(new PointLoad { Object = point, Story = story, Tokens = AnalysisDefs.LoadTokens("joint_force", pattern, v, "") });
                var size = E2k.E2kText.Number(t.LoadSize);
                if (t.LoadSize > 0 && !sizes.Exists(r => r["LoadPattern"] == pattern)) sizes.Add(new() { ["LoadPattern"] = pattern, ["XDim"] = size, ["YDim"] = size });
            }
            Put(t.DeadPattern, "Dead", l.DeadP, l.DeadMx, l.DeadMy);
            Put(t.LivePattern, "Live", l.LiveP, l.LiveMx, l.LiveMy);
            if (sizes.Count == 0) continue;
            var joint = m.PointAssigns.Find(a => a.Point == point && a.Story == story);
            if (joint is null) m.PointAssigns.Add(joint = new PointAssign { Point = point, Story = story });
            AssignTables.Set(joint, new Dictionary<string, List<Dictionary<string, string>>> { [AssignTables.JointForceSize] = sizes });
        }
    }

    // ---- Add P/T (SAFE's and ETABS's Flat Slab form) ----

    private static void Tendons(StructuralModel m, QuickTemplate t, QuickTendons pt, double[] xs, double[] ys, string story)
    {
        Positive(pt.StrandArea, "The strand area");
        var stress = pt.JackStress - pt.StressingLoss - pt.LongTermLoss;
        Positive(stress, "The jacking stress less its losses");
        if (pt.MinPrecompression < 0 || pt.MaxPrecompression < pt.MinPrecompression) throw new ArgumentException("The maximum precompression is the minimum or more, both 0 or more.");
        if (pt.BalanceRatio < 0) throw new ArgumentException("The self load balancing ratio is 0 or more.");
        var h = t.SlabThickness; var low = h - pt.CgsBottom;
        if (pt.CgsTop <= 0 || low <= pt.CgsTop) throw new ArgumentException("The slab is too thin for the tendons' distances from its top and bottom.");
        var steel = m.Materials.FirstOrDefault(x => x.Type.Equals("Tendon", StringComparison.OrdinalIgnoreCase))?.Name;
        // A new model's own tendon material in ETABS and SAFE: A416 Grade 270, 28500, 245.1 and 270 ksi (their own files).
        double fu = 1 / (ModelUnits.ForceKn(m.Units.Force) ?? 1), lu = 1 / (ModelUnits.LengthM(m.Units.Length) ?? 1), su = fu / (lu * lu);
        steel ??= PropertyDefs.SetMaterial(m, "A416Gr270", null, "Tendon", "Grade 270", new Dictionary<string, double> { ["WEIGHTPERVOLUME"] = 76.97286 * su / lu, ["E"] = 196500614 * su,
            ["A"] = m.Units.Temperature.StartsWith("F", StringComparison.OrdinalIgnoreCase) ? 1.17e-5 / 1.8 : 1.17e-5, ["FY"] = 1689905 * su, ["FU"] = 1861584 * su }).Name;
        // A new SAFE model has SAFE's own Tendon1 (0.153 in²) already: it stays as it is, so nothing of it changes in the .FDB.
        if (!SlabDefs.TendonSectionList(m).Exists(x => x.Name == "Tendon1" && Math.Abs(x.StrandArea / pt.StrandArea - 1) < 0.001))
            SlabDefs.SetTendonSection(m, "Tendon1", steel, pt.StrandArea);
        Pattern(m, "PT-TRANSFER", "Prestress-Transfer"); Pattern(m, "PT-FINAL", "Prestress-Final");
        SlabDefs.SetHyperstatic(m, "PT-FINAL-HP", "PT-FINAL");
        var jack = new SlabDefs.TendonJack("PT-TRANSFER", "PT-FINAL", pt.JackStress, "J"); // End, as Q1's tendons
        var loss = new SlabDefs.TendonLoss("Fixed", pt.StressingLoss, pt.LongTermLoss);
        // One name a tendon in the whole model, and none another tendon has (Add to Model from Template).
        var taken = SlabDefs.Tendons(m).Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var weight = m.ConcreteUnitWeight() * h; var parabola = pt.Profile.Equals("Parabola", StringComparison.OrdinalIgnoreCase); var n = 0;
        double x0 = xs[0] - t.LeftEdge, x1 = xs[^1] + t.RightEdge, y0 = ys[0] - t.BottomEdge, y1 = ys[^1] + t.TopEdge;
        Layer(pt.A, "A", xs, x0, x1, ys, y0, y1, true); Layer(pt.B, "B", ys, y0, y1, xs, x0, x1, false);

        void Layer(QuickTendonLayer layer, string letter, double[] along, double a0, double a1, double[] lines, double c0, double c1, bool x)
        {
            if (layer.Layout.Equals("None", StringComparison.OrdinalIgnoreCase)) return;
            // Spans from edge to edge over the inner grid lines: high over them, at mid depth at the slab's edges.
            var stops = new List<double> { a0 }; stops.AddRange(along.Skip(1).Take(Math.Max(0, along.Length - 2))); stops.Add(a1);
            var spans = new List<SlabDefs.SpanInput>(); double force = 0;
            for (var i = 0; i + 1 < stops.Count; i++)
            {
                double left = i == 0 ? h / 2 : pt.CgsTop, right = i + 2 == stops.Count ? h / 2 : pt.CgsTop, l = stops[i + 1] - stops[i], drape = low - (left + right) / 2;
                // Both start a tenth of the span in: a Parabola runs straight there, a Reverse Parabola curves back (Q1's two pictures).
                spans.Add(new(l, left, low, right, 0.1, 0.1, 0.5, parabola ? "Parabola" : "Reverse Parabola"));
                if (drape > 0) force = Math.Max(force, pt.BalanceRatio * weight * l * l / (8 * drape)); // per width: P = w L² / 8a
            }
            force = Math.Clamp(force, pt.MinPrecompression * h, pt.MaxPrecompression * h);
            var each = pt.StrandArea * stress;
            void Draw(double at, double width)
            {
                double[] p = x ? [a0, at] : [at, a0], q = x ? [a1, at] : [at, a1];
                while (!taken.Add("T" + ++n)) { }
                SlabDefs.SetTendon(m, "T" + n, story, [p, q], spans, "Tendon1", Math.Max(1, (int)Math.Ceiling(force * width / each - 1e-9)), false, jack, loss, letter);
            }
            if (layer.Layout.Equals("Banded", StringComparison.OrdinalIgnoreCase))
            {
                Positive(layer.BandWidth, "The band width");
                for (var i = 0; i < lines.Length; i++)
                {
                    double lo = i == 0 ? c0 : (lines[i - 1] + lines[i]) / 2, hi = i + 1 == lines.Length ? c1 : (lines[i] + lines[i + 1]) / 2;
                    // Five tendons a fifth of the band apart, sharing the strip's force: ETABS 23.2's Quick Tendon Layout put them so
                    // (Q1, 2026-12-31: a band of 1524 mm, tendons at 0, 304.8 and 609.6 mm each side of the strip's line).
                    var at = Enumerable.Range(-2, 5).Select(k => lines[i] + k * layer.BandWidth / 5).ToList();
                    // At a slab's edge the band moves in, so that every tendon is in the slab.
                    var shift = Math.Max(0, c0 + h / 2 - at[0]) - Math.Max(0, at[^1] - (c1 - h / 2));
                    foreach (var one in at) Draw(one + shift, (hi - lo) / 5);
                }
            }
            else if (layer.Layout.Equals("Distributed", StringComparison.OrdinalIgnoreCase))
            {
                Positive(layer.Spacing, "The tendon spacing");
                var count = Math.Max(1, (int)Math.Ceiling((c1 - c0) / layer.Spacing - 1e-9)); var step = (c1 - c0) / count;
                if (count > 500) throw new ArgumentException("The tendon spacing gives more than 500 tendons a layer.");
                for (var i = 0; i < count; i++) Draw(c0 + step * (i + 0.5), step);
            }
            else throw new ArgumentException("A tendon layout is None, Distributed or Banded.");
        }
    }

    // ---- steel deck ----


    private static void SteelDeck(StructuralModel m, QuickTemplate t, double[] xs, double[] ys, List<string> stories, string? dia)
    {
        const string steel = "S355";
        void Steel() { if (!m.Materials.Exists(x => x.Name == steel)) throw new ArgumentException("The steel S355 is missing from the model: pick the model's own sections."); }
        var latCol = Sec(m, t, "lat_col", "A-LatCol", () => { Steel(); I(m, "A-LatCol", steel, 0.36, 0.37, 0.02, 0.012); });
        var latBm = Sec(m, t, "lat_bm", "A-LatBm", () => { Steel(); I(m, "A-LatBm", steel, 0.45, 0.19, 0.015, 0.009); });
        var gravCol = Sec(m, t, "grav_col", "A-GravCol", () => { Steel(); I(m, "A-GravCol", steel, 0.26, 0.26, 0.0125, 0.0075); });
        var gravBm = Sec(m, t, "grav_bm", "A-GravBm", () => { Steel(); I(m, "A-GravBm", steel, 0.36, 0.17, 0.0127, 0.008); });
        var secBm = Sec(m, t, "sec_bm", "A-CompBm", () => { Steel(); I(m, "A-CompBm", steel, 0.3, 0.15, 0.0107, 0.0071); });
        var deck = Sec(m, t, "deck", "Deck1", () => { Steel(); PropertyDefs.SetDeck(m, "Deck1", null, new PropertyDefs.Deck("Filled", ModelEdit.DefaultConcrete, steel,
            0.0889, 0.0762, 0.1524, 0.1143, 0.3048, 0.000875, 0, 0.01905, 0.1524, 413685)); });

        var momentAll = t.MomentFrame.Equals("intersecting", StringComparison.OrdinalIgnoreCase);
        var momentPerimeter = t.MomentFrame.Equals("perimeter", StringComparison.OrdinalIgnoreCase);
        if (!momentAll && !momentPerimeter && !t.MomentFrame.Equals("none", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The moment frame type is none, perimeter or intersecting.");
        bool EdgeX(double x) => Near(x, xs[0]) || Near(x, xs[^1]);
        bool EdgeY(double y) => Near(y, ys[0]) || Near(y, ys[^1]);
        double x0 = xs[0] - t.LeftEdge, x1 = xs[^1] + t.RightEdge, y0 = ys[0] - t.BottomEdge, y1 = ys[^1] + t.TopEdge;
        var px = Edges(xs, x0, x1); var py = Edges(ys, y0, y1);
        foreach (var story in stories)
        {
            foreach (var x in xs) foreach (var y in ys)
                m.AddColumn(x, y, story, momentAll || momentPerimeter && (EdgeX(x) || EdgeY(y)) ? latCol : gravCol);
            if (t.FloorStory is { } floor && floor != story) continue; // SAFE: columns only, below and above the floor
            foreach (var y in ys) for (var i = 0; i + 1 < xs.Length; i++)
            {
                var moment = momentAll || momentPerimeter && EdgeY(y);
                var b = m.AddBeam(xs[i], y, xs[i + 1], y, story, moment ? latBm : gravBm);
                Gravity(b); Moment(b, moment);
            }
            foreach (var x in xs) for (var j = 0; j + 1 < ys.Length; j++)
            {
                var moment = momentAll || momentPerimeter && EdgeX(x);
                var b = m.AddBeam(x, ys[j], x, ys[j + 1], story, moment ? latBm : gravBm);
                Gravity(b); Moment(b, moment);
            }
            if (t.SecondaryBeams)
            {
                var alongX = t.SecondaryDirection.Equals("X", StringComparison.OrdinalIgnoreCase);
                var (spans, across) = alongX ? (xs, ys) : (ys, xs);
                for (var j = 0; j + 1 < across.Length; j++)
                {
                    var width = across[j + 1] - across[j];
                    var n = t.SecondaryNumber is > 0 ? t.SecondaryNumber.Value
                        : t.SecondaryMaxSpacing is > 0 ? Math.Max(0, (int)Math.Ceiling(width / t.SecondaryMaxSpacing.Value - 1e-9) - 1)
                        : throw new ArgumentException("Give the secondary beams' maximum spacing or number.");
                    for (var k = 1; k <= n; k++)
                    {
                        var c = across[j] + width * k / (n + 1);
                        for (var i = 0; i + 1 < spans.Length; i++)
                        {
                            var b = alongX ? m.AddBeam(spans[i], c, spans[i + 1], c, story, secBm) : m.AddBeam(c, spans[i], c, spans[i + 1], story, secBm);
                            PropertyDefs.SetReleases(b, ["M2", "M3"], ["M2", "M3"]);
                        }
                    }
                }
            }
            for (var i = 0; i + 1 < px.Length; i++)
                for (var j = 0; j + 1 < py.Length; j++)
                {
                    var a = m.AddSlab([(px[i], py[j]), (px[i + 1], py[j]), (px[i + 1], py[j + 1]), (px[i], py[j + 1])], story, deck, dia);
                    Loads(m, t, a.Label, story);
                }
        }

        void Moment(LineAssign b, bool moment)
        {
            if (moment && t.MomentBeams is { Count: > 0 } row) AssignTables.Set(b, new Dictionary<string, List<Dictionary<string, string>>> { [MomentBeam.Table] = [new(row)] });
        }
        void Gravity(LineAssign b) { if (b.Section == gravBm && gravBm != latBm) PropertyDefs.SetReleases(b, ["M2", "M3"], ["M2", "M3"]); }
    }

    // ---- staggered truss ----

    private static void StaggeredTruss(StructuralModel m, QuickTemplate t, double[] xs, double[] ys, List<string> stories, string? dia)
    {
        const string steel = "S355";
        void Chd() => I(m, "A-TrChdW10", steel, 0.26, 0.256, 0.0173, 0.0107);
        void Web() => I(m, "A-TrWebW10", steel, 0.25, 0.146, 0.0091, 0.0061);
        string topChd = Sec(m, t, "t1", "A-TrChdW10", Chd), topVier = Sec(m, t, "t2", "A-TrChdW10", Chd), botChd = Sec(m, t, "t3", "A-TrChdW10", Chd), botVier = Sec(m, t, "t4", "A-TrChdW10", Chd);
        string diag = Sec(m, t, "t5", "A-TrWebW10", Web), vert = Sec(m, t, "t6", "A-TrWebW10", Web);
        var latCol = Sec(m, t, "t10", "A-LatCol", () => I(m, "A-LatCol", steel, 0.36, 0.37, 0.02, 0.012));
        var latBm = Sec(m, t, "t11", "A-LatBm", () => I(m, "A-LatBm", steel, 0.45, 0.19, 0.015, 0.009));
        var plank = Sec(m, t, "t12", "Plank1", () => PropertyDefs.SetShellType(m, "Plank1", null, false, "Slab", "Membrane", 0.2, ModelEdit.DefaultConcrete, true));
        if (t.PanelsBefore < 1 || t.PanelsAfter < 1) throw new ArgumentException("A truss has at least one panel before and after the Vierendeel panel.");
        if (t.VierendeelWidth < 0) throw new ArgumentException("The Vierendeel panel width is 0 or more.");
        if (ys.Length < 2) throw new ArgumentException("A staggered truss spans between two grid lines in Y at least.");
        double yA = ys[0], yB = ys[^1], span = yB - yA;
        if (!(span > t.VierendeelWidth)) throw new ArgumentException("The Vierendeel panel is wider than the truss span.");
        var panel = (span - t.VierendeelWidth) / (t.PanelsBefore + t.PanelsAfter);
        var nodes = new List<double> { yA };
        for (var k = 1; k <= t.PanelsBefore; k++) nodes.Add(yA + panel * k);
        if (t.VierendeelWidth > 0) nodes.Add(nodes[^1] + t.VierendeelWidth);
        for (var k = 1; k <= t.PanelsAfter; k++) nodes.Add(nodes[^1] + panel);
        nodes[^1] = yB;
        var vierendeel = t.VierendeelWidth > 0 ? t.PanelsBefore : -1;

        double x0 = xs[0] - t.LeftEdge, x1 = xs[^1] + t.RightEdge, y0 = yA - t.BottomEdge, y1 = yB + t.TopEdge;
        var px = Edges(xs, x0, x1); var py = Edges([yA, yB], y0, y1);
        var low = m.Stories.FindIndex(s => s.Name == stories[0]);
        var levels = new List<string> { low > 0 ? m.Stories[low - 1].Name : "Base" }; levels.AddRange(stories);
        for (var s = 1; s < levels.Count; s++)
        {
            var story = levels[s];
            foreach (var x in xs) { m.AddColumn(x, yA, story, latCol); m.AddColumn(x, yB, story, latCol); }
            foreach (var y in new[] { yA, yB }) for (var i = 0; i + 1 < xs.Length; i++) m.AddBeam(xs[i], y, xs[i + 1], y, story, latBm);
            for (var i = 0; i + 1 < px.Length; i++)
                for (var j = 0; j + 1 < py.Length; j++)
                {
                    var a = m.AddSlab([(px[i], py[j]), (px[i + 1], py[j]), (px[i + 1], py[j + 1]), (px[i], py[j + 1])], story, plank, dia);
                    Loads(m, t, a.Label, story);
                }
        }
        // Trusses one story deep on every other story, the next grid line's a story higher or lower: the first bay's
        // reaches the top level when "First Bay has Truss at Top Level" is ticked.
        var top = levels.Count - 1;
        for (var g = 0; g < xs.Length; g++)
        {
            var x = xs[g];
            var start = (t.FirstBayTrussAtTop ? top : top - 1) - g % 2;
            for (var s = start; s >= 1; s -= 2)
            {
                string below = levels[s - 1], story = levels[s];
                for (var k = 0; k + 1 < nodes.Count; k++)
                {
                    m.AddBeam(x, nodes[k], x, nodes[k + 1], story, k == vierendeel ? topVier : topChd);
                    m.AddBeam(x, nodes[k], x, nodes[k + 1], below, k == vierendeel ? botVier : botChd);
                    if (k == vierendeel) continue;
                    var up = k < t.PanelsBefore;
                    PropertyDefs.SetReleases(up ? m.AddBrace(x, nodes[k], x, nodes[k + 1], story, diag) : m.AddBrace(x, nodes[k + 1], x, nodes[k], story, diag), ["M2", "M3"], ["M2", "M3"]);
                }
                for (var k = 1; k + 1 < nodes.Count; k++) m.AddColumn(x, nodes[k], story, vert);
            }
        }
    }

    // ---- shared ----

    private static void Supports(StructuralModel m, QuickTemplate t, double[] xs, double[] ys, string kind, string level)
    {
        var r = t.Restraints.ToLowerInvariant();
        if (r == "none") return;
        if (r is not ("pinned" or "fixed")) throw new ArgumentException("The restraints at the bottom are none, pinned or fixed.");
        var at = kind == "staggered_truss" ? xs.SelectMany(x => new[] { (x, ys[0]), (x, ys[^1]) }) : xs.SelectMany(x => ys.Select(y => (x, y)));
        foreach (var (x, y) in at.Distinct()) m.AddSupport(x, y, level, r == "fixed");
    }

    private static void Loads(StructuralModel m, QuickTemplate t, string area, string story)
    {
        if (t.DeadLoad != 0) { Pattern(m, t.DeadPattern, "Dead"); m.AddAreaLoad(area, story, t.DeadPattern, t.DeadLoad); }
        if (t.LiveLoad != 0) { Pattern(m, t.LivePattern, "Live"); m.AddAreaLoad(area, story, t.LivePattern, t.LiveLoad); }
    }

    private static void Pattern(StructuralModel m, string name, string type)
    {
        if (!m.LoadPatterns.Exists(p => p.Name == name)) m.AddLoadPattern(name, type);
    }

    /// <summary>A square floor piece of this size centred on (x, y), cut at the slab's edge.</summary>
    private static void Square(StructuralModel m, double x, double y, double size, double x0, double x1, double y0, double y1, string story, string section, string? dia)
    {
        double a = Math.Max(x0, x - size / 2), b = Math.Min(x1, x + size / 2), c = Math.Max(y0, y - size / 2), d = Math.Min(y1, y + size / 2);
        if (b - a <= ModelEdit.Tolerance || d - c <= ModelEdit.Tolerance) return;
        m.AddSlab([(a, c), (b, c), (b, d), (a, d)], story, section, dia);
    }

    private static void I(StructuralModel m, string name, string steel, double d, double b, double tf, double tw) =>
        PropertyDefs.SetShape(m, name, null, "Steel I/Wide Flange", steel, new Dictionary<string, double> { ["D"] = d, ["B"] = b, ["TF"] = tf, ["TW"] = tw });

    /// <summary>The grid positions with the overhang edges outside them (an edge on a grid line is not repeated).</summary>
    private static double[] Edges(double[] at, double lo, double hi)
    {
        var o = new List<double>();
        if (lo < at[0] - ModelEdit.Tolerance) o.Add(lo);
        o.AddRange(at);
        if (hi > at[^1] + ModelEdit.Tolerance) o.Add(hi);
        return [.. o];
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) <= ModelEdit.Tolerance;

    private static void Positive(double v, string what)
    {
        if (!(v > 0)) throw new ArgumentException($"{what} must be above 0.");
    }
}
