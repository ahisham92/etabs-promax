using CsiProMax.E2k;
using CsiProMax.Lateral;

namespace CsiProMax.Model;

/// <summary>
/// What a change needs done along with it (Ahmed 2026-12-24: "fix the gaps close them, don't tell ETABS SAP SAFE does not allow"). Each was
/// refused with what to do first; the Engine now does those steps itself, as the engineer would in the program's forms, and gives back a line
/// for each other thing it changed, which the tool's answer and the page show.
/// </summary>
public static class AlongWith
{
    static string Free(string name, Func<string, bool> taken)
    {
        var free = name;
        for (var n = 2; taken(free); n++) free = name + "-" + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return free;
    }

    static string Some(IReadOnlyList<string> names) => string.Join(", ", names.Take(3)) + (names.Count > 3 ? $" and {names.Count - 3} more" : "");

    /// <summary>A material as it is, kept apart from the model.</summary>
    public static Material? Kept(StructuralModel m, string material) => m.Materials.Find(x => x.Name == material) is { } old
        ? new Material
        {
            Name = old.Name, Lines = [.. old.Lines.Select(l => l.ToList())],
            Tables = old.Tables?.ToDictionary(t => t.Key, t => t.Value.Select(r => new Dictionary<string, string>(r)).ToList(), StringComparer.OrdinalIgnoreCase),
        } : null;

    /// <summary>
    /// A material made concrete, or no longer concrete, while frame sections of the other kind use it. The program would turn a concrete
    /// rectangle into another shape, so those sections go on a copy of the material as it was (Add Copy of Material, then each section's
    /// Material). Call it once the material is changed, with what it was (<see cref="Kept"/>). SAP2000 keeps its own rules.
    /// </summary>
    public static List<string> MaterialType(StructuralModel m, Material? copy, Material now)
    {
        var said = new List<string>();
        if (m.Target == ProgramOptions.Sap2000 || copy is null || copy.IsConcrete == now.IsConcrete) return said;
        var (material, type, old) = (now.Name, now.Type, copy);
        var on = m.FrameSections.Where(f => f.Material == material && f.Shape is not ("SD Section" or "Auto Select") && f.Shape.StartsWith("Concrete ", StringComparison.Ordinal) == old.IsConcrete).ToList();
        if (on.Count == 0) return said;
        copy.Name = Free($"{material}-{old.Type}", n => m.Materials.Exists(x => x.Name == n));
        m.Materials.Add(copy);
        foreach (var f in on)
            foreach (var l in f.Lines) if (l.IndexOf("MATERIAL") is >= 0 and var at && at + 1 < l.Count) l[at + 1] = E2kText.Quote(copy.Name);
        said.Add($"{(on.Count == 1 ? "Section" : "Sections")} {Some([.. on.Select(f => f.Name)])} now {(on.Count == 1 ? "uses" : "use")} {copy.Name}, a new copy of {material} as it was, because a {old.Type.ToLowerInvariant()} section cannot be of a {type.ToLowerInvariant()} material.");
        return said;
    }

    static string? OtherModal(StructuralModel m, string name) =>
        m.LoadCases.Find(c => c.Name != name && (AnalysisDefs.ReadCase(c).Type ?? "").StartsWith("Modal", StringComparison.Ordinal))?.Name;

    /// <summary>The load cases that use the modes of this one while the model has no other modal case to give them: the one thing that keeps
    /// it from being deleted, as they need modes to run. Asked before anything is changed.</summary>
    public static List<string> OnlyModesOf(StructuralModel m, string name) =>
        OtherModal(m, name) is not null ? [] : [.. m.LoadCases.Where(c => c.Name != name && c.Lines.Any(l => E2kText.Value(l, "MODALCASE") is { } v && E2kText.Unquote(v) == name)).Select(c => c.Name)];

    /// <summary>
    /// A load case, or a load pattern with its case, taken out of what uses it, so that it can be deleted: the combinations (one left with
    /// nothing goes too, and out of the ones that take it), the load cases, the mass source and the P-Delta option.
    /// </summary>
    public static List<string> LoadGone(StructuralModel m, string name, bool pattern)
    {
        var said = new List<string>();
        static bool Takes(List<string> l, string word, string of) => l.Count >= 2 && l[0] == word && E2kText.Unquote(l[1]) == of;
        var left = new List<string>();
        var gone = new Queue<(string Name, string Word)>([(name, "LOADCASE")]);
        while (gone.TryDequeue(out var next))
        {
            var from = m.Combos.Where(c => c.Name != next.Name || next.Word == "LOADCASE").Where(c => c.Lines.RemoveAll(l => Takes(l, next.Word, next.Name)) > 0).ToList();
            left.AddRange(from.Select(c => c.Name).Except(left).ToList());
            foreach (var c in from.Where(c => !c.Lines.Exists(l => l.Count >= 2 && l[0] is "LOADCASE" or "LOADCOMBO")))
            {
                m.Combos.Remove(c);
                left.Remove(c.Name);
                foreach (var r in m.Passthrough) r.Lines.RemoveAll(l => l.Contains("DBTABLESETCOMBO", StringComparison.Ordinal) && E2kText.Tokenize(l) is { Count: > 2 } t && t[0] == "DBTABLESETCOMBO" && E2kText.Unquote(t[2]) == c.Name);
                said.Add($"Combination {c.Name} was deleted: it had only {next.Name}.");
                gone.Enqueue((c.Name, "LOADCOMBO"));
            }
        }
        if (left.Count > 0) said.Insert(0, $"{name} was taken out of combination{(left.Count == 1 ? "" : "s")} {Some(left)}.");
        if (pattern)
        {
            var cases = m.LoadCases.Where(c => c.Name != name && c.Lines.RemoveAll(l => Takes(l, "LOADPAT", name)) > 0).Select(c => c.Name).ToList();
            if (cases.Count > 0) said.Add($"{name} was taken out of load case{(cases.Count == 1 ? "" : "s")} {Some(cases)}.");
            var sources = MassSource.All(m);
            if (sources.Exists(s => s.Loads.Any(l => l.Pattern == name)))
            {
                MassSource.WriteAll(m, [.. sources.Select(s => s with { Loads = [.. s.Loads.Where(l => l.Pattern != name)] })]);
                said.Add($"{name} was taken out of the mass source{(MassSource.All(m).Exists(s => s.Loads.Count == 0 && sources.Find(w => w.Name == s.Name)!.Loads.Count > 0) ? ", which has no load pattern now" : "")}.");
            }
            if (AnalysisDefs.PDelta(m) is var (method, loads, iterations, tolerance) && loads.Any(l => l.Pattern == name))
            {
                var rest = loads.Where(l => l.Pattern != name).ToList();
                AnalysisDefs.SetPDelta(m, rest.Count == 0 && method == "iterative" ? "none" : method, rest, iterations, tolerance);
                said.Add(rest.Count == 0 ? $"The P-Delta option is off: it was based on {name} only." : $"{name} was taken out of the P-Delta option.");
            }
        }
        // A case that started from its end starts from zero, and one that used its modes uses the model's other modal case.
        var other = OtherModal(m, name);
        foreach (var c in m.LoadCases.Where(c => c.Name != name))
            foreach (var l in c.Lines)
                for (var i = 0; i + 1 < l.Count; i++)
                {
                    if (E2kText.Unquote(l[i + 1]) != name) continue;
                    if (l[i] == "INITCOND") { l[i + 1] = E2kText.Quote("PRESET"); said.Add($"Load case {c.Name} starts from zero now, no longer from the end of {name}."); }
                    else if (l[i] == "MODALCASE" && other is not null) { l[i + 1] = E2kText.Quote(other); said.Add($"Load case {c.Name} uses the modes of {other} now."); }
                }
        return said;
    }

    /// <summary>
    /// A size of the program's section library asked for as a shape (W14X455): the sizes of the section of that name the model has, or the
    /// library's own (LibrarySizes). Null for any other shape. In the model's units; the fillet is given where the library has one.
    /// </summary>
    public static (Dictionary<string, double> Dims, double Fillet, string Said)? LibraryShape(StructuralModel m, string shape)
    {
        if (PropertyDefs.Shape(shape) is not null || LibrarySizes.Find(shape) is not { } size) return null;
        double L(double inches) => Math.Round(m.FromMetres(inches * 0.0254), 9);
        var dims = new Dictionary<string, double>(StringComparer.Ordinal) { ["D"] = L(size.D), ["B"] = L(size.B), ["TF"] = L(size.TF), ["TW"] = L(size.TW) };
        return (dims, L(size.Fillet), $"The section has the sizes of {size.Name} from the AISC14 library as a Steel I/Wide Flange (depth {E2kText.Number(dims["D"])}, width {E2kText.Number(dims["B"])}, flange {E2kText.Number(dims["TF"])}, web {E2kText.Number(dims["TW"])}).");
    }

    static string? Steel(StructuralModel m) => (m.Materials.Find(x => x.Name == "A992Fy50" && x.Type == "Steel") ?? m.Materials.Find(x => x.Type == "Steel"))?.Name;

    const string NoSteel = "The sizes of an auto select list are steel, and the model has no steel material: define one first (Define > Material Properties).";

    /// <summary>Why an auto select list cannot be given its sizes, or null: asked before the section is changed.</summary>
    public static string? NoAutoSelect(StructuralModel m) => Steel(m) is null ? NoSteel : null;

    /// <summary>
    /// The sizes of an auto select list given none: the ones of the program's own list of a new model, for beams where the section is a
    /// beam's, for columns otherwise. The sizes the model lacks are added to it, as Import New Properties does.
    /// </summary>
    public static List<string> AutoSelectSizes(StructuralModel m, FrameSection made)
    {
        var section = made.Name;
        var used = m.LineAssigns.Where(a => a.Section == section).Select(a => a.Label).ToHashSet(StringComparer.Ordinal);
        var beam = used.Count > 0 && m.Lines.Where(l => used.Contains(l.Label)).All(l => l.Kind == LineKind.Beam);
        var list = beam ? "A-LatBm" : "A-LatCol";
        var (sizes, start) = m.FrameSections.Find(f => f.Name == list && f.Name != section)?.Tables?.GetValueOrDefault("Auto Select") is { Count: > 0 } own
            ? ([.. own.Select(r => r.GetValueOrDefault("IncludedSec") ?? "").Where(n => n.Length > 0)], own.Select(r => r.GetValueOrDefault("StartSect")).FirstOrDefault(n => !string.IsNullOrEmpty(n)) ?? "")
            : LibrarySizes.List(m.Target, list);
        var said = new List<string> { $"{section} has the sizes of {list}, the program's own auto select list for {(beam ? "beams" : "columns")}: {sizes.Length} sizes, starting with {start}. Change them in the list's form." };
        var missing = sizes.Where(n => !m.FrameSections.Exists(f => f.Name == n)).ToList();
        if (missing.Count > 0)
        {
            var steel = Steel(m) ?? throw new ArgumentException(NoSteel);
            foreach (var n in missing)
            {
                var (dims, fillet, _) = LibraryShape(m, n)!.Value;
                var size = PropertyDefs.SetShape(m, n, null, "Steel I/Wide Flange", steel, dims);
                if (fillet > 0) PropertyDefs.SetFrameExtras(size, new Dictionary<string, string> { ["FilletRad"] = E2kText.Number(fillet) });
            }
            said.Add($"{missing.Count} steel section{(missing.Count == 1 ? "" : "s")} of the AISC14 library ({Some(missing)}) {(missing.Count == 1 ? "was" : "were")} added in {steel}.");
        }
        var rows = (made.Tables ??= new(StringComparer.OrdinalIgnoreCase)).GetValueOrDefault("Auto Select");
        var first = rows is { Count: > 0 } ? rows[0] : [];
        made.Tables["Auto Select"] = [.. sizes.Select((n, i) => i == 0 ? new Dictionary<string, string>(first) { ["StartSect"] = start, ["IncludedSec"] = n } : new Dictionary<string, string> { ["IncludedSec"] = n })];
        return said;
    }

    /// <summary>A slab or wall made Layered with no layer given has one layer of its own material and thickness, which is the section it was.</summary>
    public static List<string> OneLayer(StructuralModel m, ShellSection s, double thickness, string material)
    {
        if (m.Target == ProgramOptions.Sap2000 || s.Get("MODELINGTYPE") != "Layered" || material.Length == 0 || !(thickness > 0) || s.Lines.Exists(l => l.Contains("LAYERNAME"))) return [];
        var table = s.IsWall ? "Wall Property Definitions - Layers" : "Slab Property Definitions - Layers";
        var rows = (m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase)).TryGetValue(table, out var had) ? had : m.DefinitionTables[table] = [];
        if (rows.Exists(r => r.GetValueOrDefault("Name") == s.Name)) return [];
        rows.Add(new(StringComparer.Ordinal)
        {
            ["Name"] = s.Name, ["LayerName"] = "1", ["Distance"] = "0", ["Thickness"] = E2kText.Number(thickness), ["ModelType"] = "Shell", ["NumIntPts"] = "2", ["Material"] = material, ["MatAng"] = "0",
            ["Behavior"] = "Directional", ["S11"] = "Nonlinear", ["S22"] = "Nonlinear", ["S12"] = "Nonlinear",
        });
        return [$"{s.Name} has one layer, {E2kText.Number(thickness)} of {material}, the section it was. Add its other layers in Modify/Show Layered {(s.IsWall ? "Wall" : "Slab")} Data."];
    }
}
