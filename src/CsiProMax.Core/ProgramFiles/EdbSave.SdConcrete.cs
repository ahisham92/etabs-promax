using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Copy and Convert to SD Section of a concrete rectangle with beam rebar (EdbEdits.SdConcrete.cs; E1 and E2 of tonight's
/// captures, 2026-12-14). The Engine's model holds them as ETABS's .e2k does (FrameTableShapes.SdConcreteLine): the
/// header and one CONCRETE RECTANGULAR line.
/// </summary>
public static partial class EdbSave
{
    /// <summary>The concrete rectangle a new concrete section designer section is a copy of, by its one shape line (the
    /// Engine keeps no name of the source; any rectangle of that material and size gives the same record but its
    /// colour, so one of the same colour first), or null.</summary>
    static string? SdConcreteSource(StructuralModel m, FrameSection f, List<string> shape)
    {
        var color = PropertyDefs.FrameExtras(f).GetValueOrDefault("Color");
        return m.FrameSections.Where(c => c.Shape == "Concrete Rectangular" && c.Material == f.Material && FrameTableShapes.SdConcreteLine(m, c) is { } line && SdSameWords(line, shape))
            .OrderBy(c => PropertyDefs.FrameExtras(c).GetValueOrDefault("Color") == color ? 0 : 1).FirstOrDefault()?.Name;
    }

    /// <summary>The concrete rectangles the Engine converted to a section designer section of their own one shape.</summary>
    static List<string> SdConcreteConverts(StructuralModel was, StructuralModel now) =>
        now.FrameSections.Where(f => f.Shape == "SD Section" && was.FrameSections.Find(w => w.Name == f.Name) is { Shape: "Concrete Rectangular" } w
                && FrameTableShapes.SdConcreteLine(was, w) is { } line && SectionDesigner.Lines(now, f.Name) is [var header, var shape]
                && SdSameWords(header, FrameTableShapes.SdConcreteHeader) && SdSameWords(shape, line))
            .Select(f => f.Name).ToList();

    /// <summary>The concrete rectangle with column bars a new section is a copy of (FrameTableShapes.SdColumnLines), or null.</summary>
    static string? SdColumnSource(StructuralModel m, FrameSection f)
    {
        if (SectionDesigner.Lines(m, f.Name) is not { Count: 12 } lines) return null;
        var color = PropertyDefs.FrameExtras(f).GetValueOrDefault("Color");
        return m.FrameSections.Where(c => c.Material == f.Material && FrameTableShapes.SdColumnLines(m, c) is { } own && own.Count == lines.Count && own.Zip(lines).All(p => SdSameWords(p.First, p.Second)))
            .OrderBy(c => PropertyDefs.FrameExtras(c).GetValueOrDefault("Color") == color ? 0 : 1).FirstOrDefault()?.Name;
    }

    /// <summary>A section designer section drawn as one concrete rectangle at the origin with nothing else (W11), or null.</summary>
    static (string Material, double D, double B, bool Design)? SdOneRectangle(StructuralModel m, FrameSection f)
    {
        if (f.Shape != "SD Section" || SectionDesigner.Lines(m, f.Name) is not [var h, var s]) return null;
        string W(List<string> line, string key) => E2kText.Value(line, key) is { } v ? E2kText.Unquote(v) : "";
        double? D(List<string> line, string key) => E2kText.TryNumber(E2kText.Value(line, key), out var v) ? v : null;
        if (W(h, "TYPE") != "FRAME" || W(h, "DESIGNTYPE") != "CONCRETE" || W(h, "NUMSHAPES") != "1" || (D(h, "ANGLE") ?? 90) != 90 || W(h, "DESIGNCHECK") is not ("CHECK" or "DESIGN")) return null;
        if (W(s, "SHAPETYPE") != "CONCRETE RECTANGULAR" || (D(s, "XC") ?? 0) != 0 || (D(s, "YC") ?? 0) != 0 || (D(s, "ROT") ?? 0) != 0 || D(s, "D") is not > 0 || D(s, "B") is not > 0) return null;
        if (s.Where((_, i) => i % 2 == 0).Any(k => k is not ("SHAPE" or "MATERIAL" or "SHAPETYPE" or "D" or "B" or "XC" or "YC" or "ROT"))) return null;
        // Of another material than the section's own, its values count by both: SdDrawnShapes.
        return W(s, "MATERIAL") is { Length: > 0 } mat && mat == f.Material && m.Materials.Find(x => x.Name == mat) is { IsConcrete: true } ? (mat, D(s, "D")!.Value, D(s, "B")!.Value, W(h, "DESIGNCHECK") == "DESIGN") : null;
    }

    /// <summary>A section designer section of the shapes the writer has a record for (EdbEdits.SdShapes.cs), or null with why not;
    /// "" when it is no such section.</summary>
    static (List<SdShapes.Shape> Shapes, bool Steel, bool Design, int Type)? SdDrawnShapes(StructuralModel m, FrameSection f, out string why)
    {
        why = "";
        if (f.Shape != "SD Section" || SectionDesigner.Lines(m, f.Name) is not { Count: > 1 } lines) return null;
        string W(string key) => E2kText.Value(lines[0], key) is { } v ? E2kText.Unquote(v) : "";
        var (type, material) = (W("DESIGNTYPE"), m.Materials.Find(x => x.Name == f.Material));
        // The section designer's own numbers (SDALL, 2026-12-23).
        var number = type switch { "STEEL" => 1, "CONCRETE" => 2, "OTHER" => 7, "COMPOSITECOLUMN" => 13, _ => 0 };
        var steel = material is { Type: "Steel" };
        if (W("TYPE") != "FRAME" || number == 0 || E2kText.TryNumber(E2kText.Value(lines[0], "ANGLE"), out var angle) && angle != 90) why = $"design type {type}, angle {W("ANGLE")}";
        else if (material is null || !(steel ? number is 1 or 7 : material.IsConcrete && number != 1)) why = $"a {type.ToLowerInvariant()} section of {f.Material}";
        if (why.Length > 0) return null;
        return SdShapes.Read(lines.Skip(1).ToList(), out why) is { } shapes ? (shapes, steel, W("DESIGNCHECK") == "DESIGN", number) : null;
    }

    /// <summary>The sections whose torsion or shear values, when the Engine draws them, are close to ETABS's but not the same (docs/NOT-PROVEN.md): a turned
    /// steel shape, an L of a size not seen, and the shapes made of parts. The Run has ETABS work them out itself (EtabsDesignAtRun).</summary>
    public static List<string> WorkedOutClose(StructuralModel m) => [.. m.FrameSections.Where(f =>
        f.Shape is "Filled Steel Tube" or "Filled Steel Pipe" or "Concrete Encasement Rectangle" or "Concrete Encasement Circle" or "Concrete Box" or "Concrete Pipe" or "Concrete Cross"
            or "Steel Castellated" or "Steel Cellular" or "Precast I"
        || SdDrawnShapes(m, f, out _) is { } drawn && !SdShapes.Seen(drawn.Shapes) || SizeOnlyClose(m, f)).Select(f => f.Name)];

    /// <summary>A plain steel or trapezoid section typed in by size whose shear areas or torsion constant ETABS may round otherwise (docs/NOT-PROVEN.md, row 19 of
    /// 0.5.0). In millimetres the ones the rules are not known for; in other units only where a corner is on one of ETABS's slice lines, or the size is not known in
    /// millimetres either: the others follow the same rules, and a Run is not made longer for them.</summary>
    static bool SizeOnlyClose(StructuralModel m, FrameSection f)
    {
        if (f.Get("FILE") is not null || f.Shape is not ("Steel I/Wide Flange" or "Steel Angle" or "Concrete Trapezoid") || f.Number("D") is not { } d || f.Number("B") is not { } b || d <= 0 || b <= 0) return false;
        var metres = ModelUnits.LengthM(m.Units.Length) ?? 1;
        double tf = f.Number("TF") ?? 0, tw = f.Number("TW") ?? 0, bb = f.Number("BB") ?? 0;
        if (f.Shape == "Concrete Trapezoid" ? bb <= 0 : tf <= 0 || tw <= 0) return false;
        (string? Why, (double, double)[] Outline) At(double unit, double k) => f.Shape switch
        {
            "Steel Angle" => (EdbEdits.AngleUnknown(d * k, b * k, tf * k, tw * k, unit), EdbEdits.AngleOutline(d, b, tf, tw)),
            "Concrete Trapezoid" => (EdbEdits.TrapezoidUnknown(d * k, b * k, bb * k, unit), EdbEdits.TrapezoidOutline(d, b, bb)),
            _ => (EdbEdits.SteelIUnknown(d * k, b * k, tf * k, tw * k, unit), EdbEdits.IOutline(d, b, tf, tw, b, tf))
        };
        var (own, outline) = At(metres, 1);
        return own is not null && (Math.Abs(metres - 0.001) < 1e-12 || At(0.001, metres * 1000).Why is not null || EdbEdits.CornerOnSlice(outline));
    }

    static bool SdSameWords(List<string> a, List<string> b) => a.Count == b.Count && a.Zip(b).All(p => p.First == p.Second
        || E2kText.TryNumber(p.First, out var x) && E2kText.TryNumber(p.Second, out var y) && x == y);
}
