using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>ETABS's composite column sections (filled tube and pipe, encased rectangle and circle) as their own shapes in the file: EdbEdits.CompositeShapes.cs, 2026-12-31. // ETABS itself</summary>
public static partial class EdbSave
{
    static readonly string[] CompositeSizes = ["t3", "t2", "tf", "tw", "CornerRad", "HoleSpacing", "HoleWidth", "HoleHeight", "HoleDiameter", "B1", "B2", "B3", "B4", "D1", "D2", "D3", "D4", "D5", "D6", "Radius", "LipDepth", "AngleOfLip", "Depth", "PanelWidth",
            "Lw", "tsc", "tpw", "tpf", "dtie", "TieSpacing", "EAMod", "EIMod", "UnitWeight", "AnalysisI33", .. EdbEdits.BraceFields.Select(x => x.Field), "MomentCap", "ShearCap", "MinSpanLen", "MaxSpanLen"],
        CompositeNames = ["ConcMat", "SteelMat", "FillMat", "EmbedISect", "EncaseMat", "TopRootISection", "BottomRootISection", "TopChord", "BottomChord", "WebMembers"],
        CompositeRoots = ["ISection", "EmbedISect", "TopRootISection", "BottomRootISection", "TopChord", "BottomChord", "WebMembers"];

    /// <summary>A castellated or cellular section has no material in its form: it is what the file has it in, or the upper I section's. // ETABS itself</summary>
    static void CutSectionMaterials(StructuralModel file, StructuralModel target)
    {
        foreach (var f in target.FrameSections.Where(f => f.Shape is "Steel Castellated" or "Steel Cellular" or "BU I Cover Plate" or "Custom Steel Joist" or "Composite Shear Wall" && f.Material.Length == 0))
            if ((file.FrameSections.Find(x => x.Name == f.Name && x.Shape == f.Shape)?.Material ?? (f.Shape == "Composite Shear Wall" ? PropertyDefs.FrameExtras(f).GetValueOrDefault("SteelMat") : null) ?? target.FrameSections.Find(x => x.Name == PropertyDefs.FrameExtras(f).GetValueOrDefault(f.Shape switch { "BU I Cover Plate" => "ISection", "Custom Steel Joist" => "TopChord", _ => "TopRootISection" }))?.Material) is { Length: > 0 } of)
                f.Lines.Find(l => l.Contains("SHAPE"))?.InsertRange(0, ["MATERIAL", E2kText.Quote(of)]);
    }

    static bool Composite(StructuralModel m, FrameSection f) => m.Target == ProgramOptions.Etabs && EdbEdits.OwnShape(f.Shape) > 0;

    // A cover plate of the form, by its columns' first letters; null when it is not there. One with no material of its own is of the I section's.
    static EdbEdits.Plate? PlateOf(IReadOnlyDictionary<string, string> row, string at, string material) =>
        (row.GetValueOrDefault(at == "TP" ? "IsTopPlate" : "IsBotPlate") ?? "").Equals("No", StringComparison.OrdinalIgnoreCase) || !(Typed(row, at + "Width") > 0) || !(Typed(row, at + "Thickness") > 0) ? null
            : new(Typed(row, at + "Width")!.Value, Typed(row, at + "Thickness")!.Value, row.GetValueOrDefault(at + "Material") is { Length: > 0 } of ? of : material);

    static bool Pratt(IReadOnlyDictionary<string, string> row) => row.GetValueOrDefault("TrussType") == "Pratt";

    // The fields of its form whose values are not the file's.
    static List<string> CompositeLeft(StructuralModel file, FrameSection f)
    {
        if (file.FrameSections.Find(w => w.Name == f.Name) is not { } there || there.Shape != f.Shape) return [f.Shape];
        var (a, b) = (PropertyDefs.FrameExtras(there), PropertyDefs.FrameExtras(f));
        if (f.Shape == "BU I Cover Plate")
        {
            var plates = new[] { "TP", "BP" }.Where(at => PlateOf(a, at, there.Material) is var x && PlateOf(b, at, f.Material) is var y && (x is null != y is null
                || x is not null && y is not null && (x.Material != y.Material || Math.Abs(x.Width - y.Width) > 1e-9 * y.Width || Math.Abs(x.Thick - y.Thick) > 1e-9 * y.Thick))).Select(at => at == "TP" ? "top plate" : "bottom plate");
            return [.. plates, .. (a.GetValueOrDefault("ISection") ?? "") != (b.GetValueOrDefault("ISection") ?? "") ? new[] { "ISection" } : []];
        }
        var fields = FrameTableShapes.All[f.Shape].Fields;
        // A value left empty in a brace's or a joist's form is ETABS's own default, or worked out by it.
        bool Left(string k) => f.Shape is "Buckling Restrained Brace" or "Standard Joist Section" or "Composite Shear Wall" && string.IsNullOrEmpty(b.GetValueOrDefault(k)) || !FrameTableShapes.Keeps(f.Shape, k, b);
        static string Word(string k, string? v) => string.IsNullOrEmpty(v) ? k switch { "UserInElast" => "No", "FDType" => "EPP", "Symmetric" => "Yes", _ => "Standard" } : k == "DesignType" && v != "Envelope" ? "Standard" : v;
        var words = f.Shape switch { "Buckling Restrained Brace" => new[] { "UserInElast", "FDType", "Symmetric" }, "Standard Joist Section" => ["DesignType"], _ => [] };
        return [.. words.Where(k => Word(k, a.GetValueOrDefault(k)) != Word(k, b.GetValueOrDefault(k))), .. CompositeSizes.Where(fields.Contains).Where(k => !Left(k)).Where(k => Math.Abs((Typed(a, k) ?? 0) - (Typed(b, k) ?? 0)) > 1e-9 * Math.Abs(Typed(b, k) ?? 0)),
            .. f.Shape == "Composite Shear Wall" && (a.GetValueOrDefault("Usage") == "Beam") != (b.GetValueOrDefault("Usage") == "Beam") ? new[] { "Usage" } : [], .. fields.Contains("TrussType") && Pratt(a) != Pratt(b) ? new[] { "TrussType" } : [], .. fields.Contains("MirrorAbt2") && (a.GetValueOrDefault("MirrorAbt2") == "Yes") != (b.GetValueOrDefault("MirrorAbt2") == "Yes") ? new[] { "MirrorAbt2" } : [], .. CompositeNames.Where(fields.Contains).Where(k => !Left(k)).Where(k => (a.GetValueOrDefault(k) ?? "") != (k == "EncaseMat" && string.IsNullOrEmpty(b.GetValueOrDefault(k)) ? f.Material : b.GetValueOrDefault(k) ?? ""))];
    }

    /// <summary>True when a composite column has to be made anew: another size or part, another material, or the steel section in it changed, whose size its values and outline take.</summary>
    static bool CompositeChanged(StructuralModel was, StructuralModel now, FrameSection f, FrameSection old) =>
        Composite(now, f) && f.Shape == old.Shape && (f.Material != old.Material || CompositeLeft(was, f).Count > 0
            || CompositeRoots.Any(root => PropertyDefs.FrameExtras(f).GetValueOrDefault(root) is { } inside && was.FrameSections.Find(x => x.Name == inside) is { } before && now.FrameSections.Find(x => x.Name == inside) is { } after && SectionLine(before) != SectionLine(after)));

    static void CompositePlan(StructuralModel was, FrameSection f, Action<string, Action<EdbEdits>> Do, Action<string> no)
    {
        var row = PropertyDefs.FrameExtras(f);
        double V(string key) => Typed(row, key) ?? 0;
        if (f.Shape is "Steel Castellated" or "Steel Cellular" or "Precast I")
        {
            var (own, kind, of, had, metre) = (f.Name, f.Shape, f.Material, FrameModifiers(f.Lines), ModelUnits.LengthM(was.Units.Length) ?? 1);
            var (top, bottom) = (row.GetValueOrDefault("TopRootISection") ?? "", row.GetValueOrDefault("BottomRootISection") ?? "");
            Do(kind == "Precast I" ? $"add precast I {own} {N(V("B1"))} and {N(V("B2"))} x {N(V("D1"))}" : $"add {kind.ToLowerInvariant()} {own} of {top}{(bottom == top || bottom.Length == 0 ? "" : " and " + bottom)}", e =>
            {
                if (kind == "Precast I") e.AddPrecastI(own, of, [.. new[] { "B1", "B2", "B3", "B4", "D1", "D2", "D3", "D4", "D5", "D6" }.Select(V)], metre);
                else e.AddCutSection(own, kind, top, bottom.Length == 0 ? top : bottom, V("HoleSpacing"), kind == "Steel Cellular" ? V("HoleDiameter") : V("HoleHeight"), V("HoleWidth"), metre);
                e.SetFrameSectionModifiers(own, had);
            });
            return;
        }
        if (f.Shape == "BU I Cover Plate")
        {
            var (own, inside, topPlate, bottomPlate, had, metre) = (f.Name, row.GetValueOrDefault("ISection") ?? "", PlateOf(row, "TP", f.Material), PlateOf(row, "BP", f.Material), FrameModifiers(f.Lines), ModelUnits.LengthM(was.Units.Length) ?? 1);
            Do($"add cover plated I {own} of {inside}{(topPlate is null ? "" : $", top plate {N(topPlate.Width)} x {N(topPlate.Thick)}")}{(bottomPlate is null ? "" : $", bottom plate {N(bottomPlate.Width)} x {N(bottomPlate.Thick)}")}", e =>
            {
                e.AddCoverPlated(own, inside, topPlate, bottomPlate, metre);
                e.SetFrameSectionModifiers(own, had);
            });
            return;
        }
        if (f.Shape == "Composite Shear Wall")
        {
            var (own, conc, steel, had, metre) = (f.Name, row.GetValueOrDefault("ConcMat") ?? "", row.GetValueOrDefault("SteelMat") ?? "", FrameModifiers(f.Lines), ModelUnits.LengthM(was.Units.Length) ?? 1);
            if (steel.Length == 0) steel = f.Material;
            if (conc.Length == 0) { no($"frame section {own} (Composite Shear Wall): it has no concrete material"); return; }
            Do($"add composite shear wall {own} {N(V("Lw"))} x {N(V("tsc"))}", e =>
            {
                e.AddCompositeWallSection(own, steel, conc, row.GetValueOrDefault("Usage") == "Beam", V("Lw"), V("tsc"), V("tpw"), V("tpf"), V("dtie"), V("TieSpacing"), Typed(row, "EAMod") ?? 1, Typed(row, "EIMod") ?? 1, metre);
                e.SetFrameSectionModifiers(own, had);
            });
            return;
        }
        if (f.Shape == "Buckling Restrained Brace")
        {
            var (own, of, had, metre) = (f.Name, f.Material, FrameModifiers(f.Lines), ModelUnits.LengthM(was.Units.Length) ?? 1);
            var values = EdbEdits.BraceFields.Where(x => Typed(row, x.Field) is not null).ToDictionary(x => x.Field, x => Typed(row, x.Field)!.Value);
            Do($"add buckling restrained brace {own} of {N(V("AreaYC"))}", e => { e.AddRestrainedBrace(own, of, V("t3"), V("t2"), values, row.GetValueOrDefault("UserInElast") == "Yes", row.GetValueOrDefault("FDType") == "Trilinear", row.GetValueOrDefault("Symmetric") != "No", metre); e.SetFrameSectionModifiers(own, had); });
            return;
        }
        if (f.Shape == "Standard Joist Section")
        {
            var (own, of, had, metre) = (f.Name, f.Material, FrameModifiers(f.Lines), ModelUnits.LengthM(was.Units.Length) ?? 1);
            var envelope = row.GetValueOrDefault("DesignType") == "Envelope";
            Do($"add standard joist {own} {N(V("Depth"))} deep{(envelope ? ", by its envelope" : "")}", e =>
            {
                e.AddStandardJoist(own, of, V("Depth"), V("UnitWeight"), Typed(row, "AnalysisI33") is > 0 and var i ? i : V("MomInertia"), envelope ? V("MomentCap") : 0, envelope ? V("ShearCap") : 0, envelope ? V("MinSpanLen") : 0, envelope ? V("MaxSpanLen") : 0, envelope, metre, ModelUnits.ForceKn(was.Units.Force) ?? 1);
                e.SetFrameSectionModifiers(own, had);
            });
            return;
        }
        if (f.Shape == "Custom Steel Joist")
        {
            var (own, had, metre) = (f.Name, FrameModifiers(f.Lines), ModelUnits.LengthM(was.Units.Length) ?? 1);
            var (top, bottom, web, pratt) = (row.GetValueOrDefault("TopChord") ?? "", row.GetValueOrDefault("BottomChord") ?? "", row.GetValueOrDefault("WebMembers") ?? "", Pratt(row));
            Do($"add custom steel joist {own} {N(V("Depth"))} deep, {top}, {bottom} and {web}", e =>
            {
                e.AddCustomJoist(own, top, bottom, web, V("Depth"), V("PanelWidth"), pratt, metre);
                e.SetFrameSectionModifiers(own, had);
            });
            return;
        }
        if (f.Shape.StartsWith("Cold Formed", StringComparison.Ordinal))
        {
            var (own, kind, of, had, metre, mirrored) = (f.Name, f.Shape, f.Material, FrameModifiers(f.Lines), ModelUnits.LengthM(was.Units.Length) ?? 1, row.GetValueOrDefault("MirrorAbt2") == "Yes");
            Do($"add {kind.ToLowerInvariant()} {own} {N(V("t3"))} x {N(V("t2"))} x {N(V("tw"))}", e =>
            {
                e.AddColdFormed(own, kind, of, V("t3"), V("t2"), V("tw"), V("Radius"), V("LipDepth"), V("AngleOfLip") > 0 ? V("AngleOfLip") : 90, mirrored, metre);
                e.SetFrameSectionModifiers(own, had);
            });
            return;
        }
        if (EdbEdits.CompositeShape(f.Shape) == 0)
        {
            var (plain, of, had, metre) = (f.Name, f.Material, FrameModifiers(f.Lines), ModelUnits.LengthM(was.Units.Length) ?? 1);
            Do($"add {f.Shape.ToLowerInvariant()} {plain} {N(V("t3"))}{(V("t2") > 0 ? " x " + N(V("t2")) : "")}", e =>
            {
                e.AddPlainShape(plain, f.Shape, of, V("t3"), V("t2"), V("tf"), V("tw"), metre);
                e.SetFrameSectionModifiers(plain, had);
            });
            return;
        }
        var encased = f.Shape.StartsWith("Concrete Encasement", StringComparison.Ordinal);
        var (inner, embedded) = (row.GetValueOrDefault(encased ? "EncaseMat" : "FillMat") ?? "", row.GetValueOrDefault("EmbedISect") ?? "");
        if (encased && inner.Length == 0) inner = f.Material;
        if (inner.Length == 0) { no($"frame section {f.Name} ({f.Shape}): it has no fill material"); return; }
        if (encased && embedded.Length == 0) { no($"frame section {f.Name} ({f.Shape}): it has no steel section in it"); return; }
        var (name, shape, material, mods, lengthM) = (f.Name, f.Shape, f.Material, FrameModifiers(f.Lines), ModelUnits.LengthM(was.Units.Length) ?? 1);
        Do($"add {shape.ToLowerInvariant()} {name} {N(V("t3"))}{(V("t2") > 0 ? " x " + N(V("t2")) : "")} {(encased ? "round " + embedded : "filled with " + inner)}", e =>
        {
            e.AddCompositeColumn(name, shape, material, V("t3"), V("t2"), V("tf"), V("tw"), V("CornerRad"), inner, embedded, lengthM);
            e.SetFrameSectionModifiers(name, mods);
        });
    }

    static IEnumerable<string> CompositesReadBack(StructuralModel back, StructuralModel target) =>
        target.FrameSections.Where(f => Composite(target, f)).Select(f => (f.Name, Left: CompositeLeft(back, f))).Where(x => x.Left.Count > 0).Select(x => $"read back: frame section {x.Name}'s {string.Join(", ", x.Left)}");

    /// <summary>The values of a composite column's form that CompositePlan writes, taken off its row; those of the form's own that have one value only go too.</summary>
    static Dictionary<string, List<Dictionary<string, string>>>? WithoutComposites(StructuralModel m, FrameSection s, Dictionary<string, List<Dictionary<string, string>>>? tables)
    {
        if (m.Target != ProgramOptions.Etabs || tables is null || !tables.Keys.Any(k => EdbEdits.OwnShape(k) > 0)) return tables;
        var copy = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (table, rows) in tables)
        {
            if (EdbEdits.OwnShape(table) == 0) { copy[table] = rows; continue; }
            if (table != s.Shape || rows is not [var row]) continue;
            var left = row.Where(v => v.Value.Length > 0 && !CompositeSizes.Contains(v.Key) && !CompositeNames.Contains(v.Key) && !(v.Key == "DesignType" && v.Value == "Composite Column") && !(v.Key == "FromFile" && v.Value == "No") && !(table == "Standard Joist Section" && v.Key is "DesignType" or "SpanLength" or "TLCapacity" or "LLDeflCap" or "MomInertia") && v.Key is not ("UserInElast" or "FDType" or "Symmetric") && v.Key is not ("Usage" or "SketchType" or "MirrorAbt2" or "TrussType" or "ISection" or "IsTopPlate" or "IsBotPlate") && !(table == "BU I Cover Plate" && v.Key.Length > 2 && v.Key[..2] is "TP" or "BP")).ToDictionary(v => v.Key, v => v.Value);
            if (left.Count > 0) copy[table] = [left];
        }
        return copy.Count > 0 ? copy : null;
    }
}
