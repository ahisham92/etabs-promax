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

    static bool SdSameWords(List<string> a, List<string> b) => a.Count == b.Count && a.Zip(b).All(p => p.First == p.Second
        || E2kText.TryNumber(p.First, out var x) && E2kText.TryNumber(p.Second, out var y) && x == y);
}
