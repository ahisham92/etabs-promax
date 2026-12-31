using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>ETABS's composite column sections (filled tube and pipe, encased rectangle and circle) as their own shapes in the file: EdbEdits.CompositeShapes.cs, 2026-12-31. // ETABS itself</summary>
public static partial class EdbSave
{
    static readonly string[] CompositeSizes = ["t3", "t2", "tf", "tw", "CornerRad"], CompositeNames = ["FillMat", "EmbedISect", "EncaseMat"];

    static bool Composite(StructuralModel m, FrameSection f) => m.Target == ProgramOptions.Etabs && EdbEdits.OwnShape(f.Shape) > 0;

    // The fields of its form whose values are not the file's.
    static List<string> CompositeLeft(StructuralModel file, FrameSection f)
    {
        if (file.FrameSections.Find(w => w.Name == f.Name) is not { } there || there.Shape != f.Shape) return [f.Shape];
        var (a, b) = (PropertyDefs.FrameExtras(there), PropertyDefs.FrameExtras(f));
        var fields = FrameTableShapes.All[f.Shape].Fields;
        return [.. CompositeSizes.Where(fields.Contains).Where(k => Math.Abs((Typed(a, k) ?? 0) - (Typed(b, k) ?? 0)) > 1e-9 * Math.Abs(Typed(b, k) ?? 0)),
            .. CompositeNames.Where(fields.Contains).Where(k => (a.GetValueOrDefault(k) ?? "") != (k == "EncaseMat" && string.IsNullOrEmpty(b.GetValueOrDefault(k)) ? f.Material : b.GetValueOrDefault(k) ?? ""))];
    }

    /// <summary>True when a composite column has to be made anew: another size or part, another material, or the steel section in it changed, whose size its values and outline take.</summary>
    static bool CompositeChanged(StructuralModel was, StructuralModel now, FrameSection f, FrameSection old) =>
        Composite(now, f) && f.Shape == old.Shape && (f.Material != old.Material || CompositeLeft(was, f).Count > 0
            || PropertyDefs.FrameExtras(f).GetValueOrDefault("EmbedISect") is { } inside && was.FrameSections.Find(x => x.Name == inside) is { } before && now.FrameSections.Find(x => x.Name == inside) is { } after && SectionLine(before) != SectionLine(after));

    static void CompositePlan(StructuralModel was, FrameSection f, Action<string, Action<EdbEdits>> Do, Action<string> no)
    {
        var row = PropertyDefs.FrameExtras(f);
        double V(string key) => Typed(row, key) ?? 0;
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
            var left = row.Where(v => v.Value.Length > 0 && !CompositeSizes.Contains(v.Key) && !CompositeNames.Contains(v.Key) && !(v.Key == "DesignType" && v.Value == "Composite Column") && !(v.Key == "FromFile" && v.Value == "No")).ToDictionary(v => v.Key, v => v.Value);
            if (left.Count > 0) copy[table] = [left];
        }
        return copy.Count > 0 ? copy : null;
    }
}
