using CsiProMax.E2k;
using CsiProMax.Model;
using static CsiProMax.E2k.E2kText;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The frame section shapes of ETABS's list the Engine writes in another section's place (castellated, cellular, cover plates, joists, filled tube and pipe,
/// encased shapes, precast I, concrete cross, box and pipe, cold formed, buckling restrained brace, composite wall, steel plate). Until 2026-12-30 a
/// save with one of them was refused. A wrong record could stop ETABS opening the file, so the .EDB gets
/// a section of the same name ETABS is known to read: drawn in Section Designer from the same parts where they can be drawn, else a General
/// section with the same properties. The form's own values go into the file's Comments and Log (DesignKept), the Engine shows the shape again when it
/// opens the file, and its Run puts the shape into ETABS through that shape's own table. Not proven on ETABS (docs/NOT-PROVEN.md). // ETABS itself
/// </summary>
public static class FrameStandIns
{
    public const string TablePrefix = "Frame Section Property Definitions - ";
    const string SizesOf = "Sizes of ", Material = "Material";

    /// <summary>The shapes that go in this way.</summary>
    public static bool Is(string shape) => shape is "Steel Castellated" or "Steel Cellular" or "Precast I" or "Buckling Restrained Brace" or "BU I Cover Plate" or "Custom Steel Joist" or "Standard Joist Section"
        or "Steel Plate" or "Filled Steel Tube" or "Filled Steel Pipe" or "Concrete Encasement Rectangle" or "Concrete Encasement Circle" or "Concrete Cross" or "Concrete Box" or "Concrete Pipe"
        or "Cold Formed C" or "Cold Formed Z" or "Cold Formed Hat" or "Composite Shear Wall";

    /// <summary>Whether a shape goes into this model's file that way: a composite column has its own record since 2026-12-31 (EdbEdits.CompositeShapes.cs), made from a concrete section
    /// of the file, so only a file without one still gets the drawn parts.</summary>
    internal static bool GoesIn(StructuralModel m, string shape) => Is(shape) && (EdbEdits.OwnShape(shape) == 0 || drawnComposites.TryGetValue(m, out _));

    /// <summary>The same of one section: one ETABS made keeps its own record while nothing of it, or of the sections it is made of, changes (NPZ9, 2026-12-31). // ETABS itself</summary>
    internal static bool GoesIn(StructuralModel m, FrameSection f) => (GoesIn(m, f.Shape) || Envelope(f)) && !(asMade.TryGetValue(m, out var made) && made.GetValueOrDefault(f.Name) is { } was && was == Whole(m, f));

    /// <summary>A standard joist by its envelope of spans, whose rows no file of ETABS we have shows, keeps the general section.</summary>
    static bool Envelope(FrameSection f) => f.Shape == "Standard Joist Section" && !(PropertyDefs.FrameExtras(f).GetValueOrDefault("DesignType") is null or "" or "Standard");

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<StructuralModel, Dictionary<string, string>> asMade = [];

    /// <summary>All that a section's record says: its line, its form's values and the lines of the sections it is made of.</summary>
    static string Whole(StructuralModel m, FrameSection f)
    {
        var row = PropertyDefs.FrameExtras(f).Where(v => v.Value.Length > 0 && v.Key is not ("Color" or "Notes")).OrderBy(v => v.Key, StringComparer.Ordinal).ToList();
        return string.Join("|", row.Select(v => v.Key + "=" + (TryNumber(v.Value, out var n) ? n.ToString("G10", System.Globalization.CultureInfo.InvariantCulture) : v.Value))
            .Prepend(f.Shape + " " + f.Material).Concat(row.Where(v => Parts.Contains(v.Key)).Select(v => m.FrameSections.Find(x => x.Name == v.Value) is { } part ? EdbSave.SectionLine(part) : "")));
    }

    internal static void ReadAsMade(StructuralModel m, List<FrameSection> sections) => asMade.AddOrUpdate(m, sections.ToDictionary(f => f.Name, f => Whole(m, f)));

    /// <summary>Tells a model about to be saved which sections the file has as ETABS made them.</summary>
    internal static void AsMadeIn(StructuralModel file, StructuralModel target) { if (asMade.TryGetValue(file, out var made)) asMade.AddOrUpdate(target, made); else asMade.Remove(target); }

    public static void Composites(StructuralModel m, bool ownRecords) { if (ownRecords) drawnComposites.Remove(m); else drawnComposites.AddOrUpdate(m, m); }

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<StructuralModel, object> drawnComposites = [];

    static string KeptTable(string shape) => FrameTableShapes.Table(shape) ?? TablePrefix + shape;

    static string? ShapeOf(string table) => table.StartsWith(TablePrefix, StringComparison.Ordinal) ? FrameTableShapes.All.Keys.FirstOrDefault(s => Is(s) && KeptTable(s) == table) : null;

    public static bool IsTable(string table) => ShapeOf(table) is not null;

    /// <summary>True for a table ETABS itself has: a custom joist and a composite wall have none we know. // ETABS itself</summary>
    public static bool HasOwnTable(string table) => ShapeOf(table) is { } shape && FrameTableShapes.Table(shape) is not null;

    /// <summary>The shapes' values as they are kept, a row for each section.</summary>
    internal static IEnumerable<(string Table, string Name, Dictionary<string, string> Values)> Kept(StructuralModel m, bool fromText = false)
    {
        foreach (var f in m.FrameSections.Where(f => fromText ? Is(f.Shape) : GoesIn(m, f)))
        {
            var values = PropertyDefs.FrameExtras(f).Where(v => v.Value.Length > 0).ToDictionary(v => v.Key, v => v.Value);
            if (f.Material.Length > 0) values[Material] = f.Material;
            // A section it is made of may be one of the program's library, whose sizes only the file knows.
            foreach (var part in Parts.Where(values.ContainsKey))
                if (m.FrameSections.Find(x => x.Name == values[part]) is { } root && SizesIn(m, root) is { } s) values[SizesOf + part] = string.Join(" ", s.Select(v => Number(v)));
            yield return (KeptTable(f.Shape), f.Name, values);
        }
    }

    static readonly string[] Parts = ["ISection", "TopRootISection", "BottomRootISection", "EmbedISect", "TopChord", "BottomChord"];

    static double[]? SizesIn(StructuralModel m, FrameSection s)
    {
        if (s.Number("D") is { } d && s.Number("B") is { } b && s.Number("TF") is { } tf && s.Number("TW") is { } tw) return [d, b, tf, tw];
        return library.TryGetValue(m, out var known) ? known.GetValueOrDefault(s.Name) : null;
    }

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<StructuralModel, Dictionary<string, double[]>> library = [];

    /// <summary>What each value counts in, for a change of units.</summary>
    static ModelUnits.Dim DimOf(string field, IReadOnlyDictionary<string, string> row) => field.StartsWith(SizesOf, StringComparison.Ordinal) ? ModelUnits.Dim.Len : FrameTableShapes.FieldDim(field, row) ?? ModelUnits.FieldDim(field);

    internal static Dictionary<string, string> InUnits(Dictionary<string, string> values, Units from, Units to)
    {
        if (!ModelUnits.Known(from) || !ModelUnits.Known(to) || ModelUnits.Same(from, to)) return values;
        return values.ToDictionary(v => v.Key, v =>
        {
            var factor = ModelUnits.Factor(DimOf(v.Key, values), from, to);
            return factor == 1 ? v.Value : string.Join(" ", v.Value.Split(' ').Select(p => TryNumber(p, out var n) ? Number(ModelUnits.Round(n * factor)) : p));
        });
    }

    /// <summary>
    /// Gives a model that is about to be written the sections its .EDB can hold, on a copy of the model; the kept lines are in its Comments and Log by then. A shape whose sizes do not make one is left, and refused by name with
    /// <paramref name="no"/>. <paramref name="sizes"/>: depth, width and thicknesses of the file's own I sections.
    /// </summary>
    public static StructuralModel Into(StructuralModel target, Dictionary<string, double[]> sizes, List<string> no)
    {
        library.AddOrUpdate(target, sizes);
        DesignKept.IntoLog(target);
        var made = ModelFile.FromJson(ModelFile.ToJson(target));
        foreach (var (table, name, values) in Kept(target).ToList())
        {
            var f = made.FrameSections.Find(x => x.Name == name)!;
            var stand = Make(made, ShapeOf(table)!, values, out var why);
            if (stand is null) { no.Add($"frame section {name} ({f.Shape}): {why}"); continue; }
            Give(made, f, stand);
        }
        return made;
    }

    static void Give(StructuralModel m, FrameSection f, StandIn stand)
    {
        var mods = f.Lines.Where(l => l.Count > 0 && PropertyDefs.FrameModifiers.Contains(l[0])).ToList();
        var colour = PropertyDefs.FrameExtras(f).GetValueOrDefault("Color");
        f.Lines = [["MATERIAL", Quote(stand.Material), "SHAPE", Quote(stand.Lines is null ? "General" : "SD Section")], .. mods];
        f.Tables = null;
        if (stand.Lines is not null)
        {
            if (colour is { Length: > 0 }) f.Tables = new(StringComparer.OrdinalIgnoreCase) { ["SD Section"] = [new() { ["Color"] = colour }] };
            SectionDesigner.Set(m, f.Name, stand.Lines);
        }
        else f.Tables = new(StringComparer.OrdinalIgnoreCase) { ["General"] = [stand.General!.ToDictionary(v => v.Key, v => Number(v.Value))] };
    }

    /// <summary>Whether the section a file has is still the one a save put in for these values: one changed in ETABS since stays what it is there. // ETABS itself</summary>
    internal static bool Stands(StructuralModel m, string table, string name, Dictionary<string, string> values)
    {
        if (m.FrameSections.Find(x => x.Name == name) is not { } f || Make(m, ShapeOf(table)!, values, out _) is not { } stand || f.Material != stand.Material) return false;
        static bool Near(double a, double b) => Math.Abs(a - b) <= 1e-6 * Math.Max(Math.Abs(a), Math.Abs(b));
        if (stand.Lines is null)
        {
            var has = PropertyDefs.FrameExtras(f);
            return f.Shape == "General" && new[] { "Area", "I33", "I22", "J" }.All(k => TryNumber(has.GetValueOrDefault(k), out var v) && Near(v, stand.General![k]));
        }
        if (f.Shape != "SD Section") return false;
        var drawn = SectionDesigner.Lines(m, name).Where(l => l.Contains("SHAPETYPE") || l.Contains("POLYCORNER")).ToList();
        var ours = stand.Lines.Skip(1).ToList();
        return drawn.Count == ours.Count && drawn.Zip(ours).All(p => new[] { "SHAPETYPE", "MATERIAL", "D", "B", "T", "TF", "TW", "XC", "YC", "X", "Y" }.All(k =>
            Value(p.First, k) is var a && Value(p.Second, k) is var b && (Unquote(a ?? "") == Unquote(b ?? "") || (TryNumber(a ?? "0", out var x) && TryNumber(b ?? "0", out var y) && (Near(x, y) || Math.Abs(x - y) < 1e-9)))));
    }

    /// <summary>Puts the shape back in a model just read from the file. False when the section there is another one now.</summary>
    internal static bool PutBack(StructuralModel m, string table, string name, Dictionary<string, string> values)
    {
        if (!Stands(m, table, name, values)) return false;
        var shape = ShapeOf(table)!;
        FrameTableShapes.Set(m, name, name, shape, values.GetValueOrDefault(Material), values.Where(v => v.Key != Material && !v.Key.StartsWith(SizesOf, StringComparison.Ordinal)).ToDictionary(v => v.Key, v => v.Value));
        SectionDesigner.Set(m, name, []);
        return true;
    }

    /// <summary>The row for ETABS's own table, with the section's modifiers. // ETABS itself</summary>
    internal static Dictionary<string, string> TableRow(StructuralModel m, string name, Dictionary<string, string> values)
    {
        var f = m.FrameSections.Find(x => x.Name == name);
        var row = Plain(m, name, values);
        // The joist form's first choice is Uniform Load; the table's word for it is Standard, and it refuses any but Standard and Envelope.
        if (f?.Shape == "Standard Joist Section" && row.TryGetValue("DesignType", out var type)) row["DesignType"] = type.Equals("Envelope", StringComparison.OrdinalIgnoreCase) ? "Envelope" : "Standard";
        return row;
    }

    static Dictionary<string, string> Plain(StructuralModel m, string name, Dictionary<string, string> values) =>
        m.FrameSections.Find(x => x.Name == name) is { } f && Is(f.Shape) ? FrameTableShapes.Rows(f)[0].Where(v => v.Key != "Name").ToDictionary(v => v.Key, v => v.Value)
        : values.Where(v => !v.Key.StartsWith(SizesOf, StringComparison.Ordinal)).ToDictionary(v => v.Key, v => v.Value);

    /// <summary>What a save says of a step that writes one, so nobody takes the stand-in for the shape.</summary>
    internal static string Said(StructuralModel target, string edit)
    {
        foreach (var f in target.FrameSections.Where(f => GoesIn(target, f)))
            if (edit.Contains($"section {f.Name} ", StringComparison.Ordinal) || edit.Contains($"section {f.Name}:", StringComparison.Ordinal))
                return $"{edit} (a {f.Shape}: the file gets a section of the same parts or properties, and {(FrameTableShapes.Table(f.Shape) is null ? "ETABS has no table for the shape itself" : "the Engine's Run puts the shape itself in")}; not proven)"; // ETABS itself
        return edit;
    }

    /// <summary>What a value of the table is in, in the units of a table whose lengths and forces are in others.</summary>
    public static double Factor(string field, IReadOnlyDictionary<string, string> row, Units from, Units to) => ModelUnits.Factor(DimOf(field, row), from, to);

    /// <summary>A section the file can hold: Section Designer lines, or a General section's values.</summary>
    sealed record StandIn(string Material, List<List<string>>? Lines, Dictionary<string, double>? General);

    static StandIn? Make(StructuralModel m, string shape, Dictionary<string, string> row, out string why)
    {
        why = "its sizes do not make a section";
        double N(string key) => TryNumber(row.GetValueOrDefault(key), out var v) ? v : 0;
        string T(string key) => row.GetValueOrDefault(key) ?? "";
        bool Known(string material) => m.Materials.Exists(x => x.Name == material);
        var lines = new List<List<string>>();
        void Draw(string type, string material, double x, double y, params (string Key, double Value)[] sizes)
        {
            var line = new List<string> { "SHAPE", Number(lines.Count + 1), "MATERIAL", Quote(material), "SHAPETYPE", Quote(type) };
            foreach (var (k, v) in sizes) line.AddRange([k, Number(v)]);
            line.AddRange(["XC", Number(x), "YC", Number(y)]);
            lines.Add(line);
        }
        // Drawn sizes only when all are over 0.
        static bool Some(params double[] v) => v.All(x => x > 0);
        StandIn? Drawn(string material, string type)
        {
            if (!Known(material)) return null;
            var count = lines.Select(l => l[1]).Distinct().Count();
            return new(material, [["TYPE", Quote("FRAME"), "DESIGNTYPE", Quote(type), .. type != "CONCRETE" ? Array.Empty<string>() : ["DESIGNCHECK", Quote("DESIGN")], "NUMSHAPES", Number(count), "ANGLE", "90"], .. lines], null);
        }
        double[]? Root(string part) => m.FrameSections.Find(x => x.Name == T(part)) is { } s && SizesIn(m, s) is { } own ? own
            : T(SizesOf + part).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(p => TryNumber(p, out var v) ? v : 0).ToArray() is { Length: 4 } kept ? kept : null;
        string RootMaterial(string part) => m.FrameSections.Find(x => x.Name == T(part))?.Material ?? "";
        string Missing(string part) => $"the sizes of {(T(part).Length > 0 ? T(part) : "the section it is made of")} are not known (a steel I section of its own sizes is)";
        // The General section of the parts drawn, all of the section's own material.
        StandIn? Worked(string material, double depth, double width)
        {
            if (!Known(material) || SdShapes.Read(lines, out _) is not { } shapes) return null;
            var v = SdShapes.Work(shapes, _ => 1);
            return new(material, null, Values(depth, width, v.Area, shapes.Sum(s => SdShapes.Torsion([s], _ => 1)), v.I33, v.I22, v.As2, v.As3, v.Z33, v.Z22, v.Y));
        }
        double d = N("t3"), b = N("t2"), tf = N("tf"), tw = N("tw");
        switch (shape)
        {
            case "Concrete Cross" when Some(d, b, tf, tw) && tf < d && tw < b: Draw("CONC CROSS", T(Material), 0, 0, ("D", d), ("B", b), ("TW", tw), ("TF", tf)); return Drawn(T(Material), "CONCRETE"); // the order ETABS has them in (SDALL)
            case "Concrete Box" when Some(d, b, tf, tw) && 2 * tf < d && 2 * tw < b: Draw("CONC BOX", T(Material), 0, 0, ("D", d), ("B", b), ("TF", tf), ("TW", tw)); return Drawn(T(Material), "CONCRETE");
            case "Concrete Pipe" when Some(d, tw) && 2 * tw < d: Draw("CONC PIPE", T(Material), 0, 0, ("D", d), ("T", tw)); return Drawn(T(Material), "CONCRETE");
            case "Steel Plate" when Some(d, b): Draw("PLATE", T(Material), 0, 0, ("B", b), ("T", d)); return Drawn(T(Material), "STEEL");
            case "Filled Steel Tube" when Some(d, b, tf, tw) && 2 * tf < d && 2 * tw < b:
                if (!Known(T("FillMat"))) { why = "it has no fill material"; return null; }
                Draw("STEEL TUBE", T(Material), 0, 0, ("D", d), ("B", b), ("TF", tf), ("TW", tw));
                Draw("CONCRETE RECTANGULAR", T("FillMat"), 0, 0, ("D", d - 2 * tf), ("B", b - 2 * tw));
                return Drawn(T(Material), "OTHER");
            case "Filled Steel Pipe" when Some(d, tw) && 2 * tw < d:
                if (!Known(T("FillMat"))) { why = "it has no fill material"; return null; }
                Draw("STEEL PIPE", T(Material), 0, 0, ("D", d), ("T", tw));
                Draw("CONCRETE CIRCLE", T("FillMat"), 0, 0, ("D", d - 2 * tw));
                return Drawn(T(Material), "OTHER");
            case "Concrete Encasement Rectangle" or "Concrete Encasement Circle" when d > 0 && (b > 0 || shape.EndsWith("Circle", StringComparison.Ordinal)):
                {
                    if (Root("EmbedISect") is not { } i) { why = Missing("EmbedISect"); return null; }
                    var (concrete, steel) = (T("EncaseMat").Length > 0 ? T("EncaseMat") : T(Material), RootMaterial("EmbedISect"));
                    if (!Known(concrete) || !Known(steel)) { why = "it has no encasement material"; return null; }
                    if (b > 0) Draw("CONCRETE RECTANGULAR", concrete, 0, 0, ("D", d), ("B", b)); else Draw("CONCRETE CIRCLE", concrete, 0, 0, ("D", d));
                    Draw("STEEL I/WIDE FLANGE", steel, 0, 0, ("D", i[0]), ("B", i[1]), ("TF", i[2]), ("TW", i[3]));
                    var own = T(Material).Length > 0 ? T(Material) : concrete;
                    return Drawn(own, m.Materials.Find(x => x.Name == own) is { IsConcrete: true } ? "COMPOSITECOLUMN" : "OTHER");
                }
            case "BU I Cover Plate":
                {
                    if (Root("ISection") is not { } i) { why = Missing("ISection"); return null; }
                    var steel = RootMaterial("ISection");
                    Draw("STEEL I/WIDE FLANGE", steel, 0, 0, ("D", i[0]), ("B", i[1]), ("TF", i[2]), ("TW", i[3]));
                    foreach (var (on, mat, wide, thick, side) in new[] { ("IsTopPlate", "TPMaterial", "TPWidth", "TPThickness", 1), ("IsBotPlate", "BPMaterial", "BPWidth", "BPThickness", -1) })
                        if (!T(on).Equals("No", StringComparison.OrdinalIgnoreCase) && Some(N(wide), N(thick)))
                            Draw("PLATE", Known(T(mat)) ? T(mat) : steel, 0, side * (i[0] + N(thick)) / 2, ("B", N(wide)), ("T", N(thick)));
                    return Drawn(steel, "STEEL");
                }
            case "Precast I" when Some(N("B1"), N("B2"), N("B3"), N("D1"), N("D2"), N("D6")) && N("D1") > N("D2") + N("D3") + N("D4") + N("D5") + N("D6"):
                {
                    // CSI's own sketch: top flange B1 x D2, a slope D3 down to B3 + 2 B4, one D4 to the web B3, one D5 out to the bottom flange B2 x D6.
                    double h = N("D1"), y = h / 2;
                    var right = new List<(double X, double Y)>();
                    void At(double wide, double down) { y -= down; var p = (wide / 2, y); if (right.Count == 0 || right[^1] != p) right.Add(p); }
                    At(N("B1"), 0); At(N("B1"), N("D2")); At(N("B3") + 2 * N("B4"), N("D3")); At(N("B3"), N("D4"));
                    y = -h / 2 + N("D6") + N("D5");
                    At(N("B3"), 0); y = -h / 2 + N("D6"); At(N("B2"), 0); At(N("B2"), N("D6"));
                    var all = right.Concat(Enumerable.Reverse(right).Select(p => (X: -p.X, p.Y))).ToList();
                    lines.Add(["SHAPE", "1", "MATERIAL", Quote(T(Material)), "SHAPETYPE", Quote("POLYGON"), "NUMCORNERPTS", Number(all.Count)]);
                    for (var i = 0; i < all.Count; i++) lines.Add(["SHAPE", "1", "POLYCORNER", Number(i + 1), "X", Number(all[i].X), "Y", Number(all[i].Y)]);
                    return Drawn(T(Material), "CONCRETE");
                }
            case "Composite Shear Wall" when Some(N("Lw"), N("tsc"), N("tpw")) && 2 * N("tpw") < N("tsc") && 2 * N("tpf") < N("Lw"):
                {
                    double l = N("Lw"), t = N("tsc"), web = N("tpw"), end = N("tpf");
                    Draw("CONCRETE RECTANGULAR", T("ConcMat"), 0, 0, ("D", l - 2 * end), ("B", t - 2 * web));
                    foreach (var side in new[] { -1, 1 }) Draw("PLATE", T("SteelMat"), side * (t - web) / 2, 0, ("B", web), ("T", l));
                    if (end > 0) foreach (var side in new[] { -1, 1 }) Draw("PLATE", T("SteelMat"), 0, side * (l - end) / 2, ("B", t - 2 * web), ("T", end));
                    if (!Known(T("ConcMat")) || !Known(T("SteelMat"))) { why = "it has no concrete or steel material"; return null; }
                    return Drawn(T("ConcMat"), "COMPOSITECOLUMN");
                }
            case "Steel Castellated" or "Steel Cellular":
                {
                    if (Root("TopRootISection") is not { } top) { why = Missing("TopRootISection"); return null; }
                    var low = Root("BottomRootISection") ?? top;
                    // The two halves are the root I cut along its web and moved apart: by half a hole's height for hexagons, by what is left of the circle between two cuts for round ones.
                    double hole = shape == "Steel Cellular" ? N("HoleDiameter") : N("HoleHeight"), space = N("HoleSpacing");
                    var rise = shape == "Steel Cellular" ? Math.Sqrt(Math.Max(0, hole * hole - (space - hole) * (space - hole))) / 2 : hole / 2;
                    var h = (top[0] + low[0]) / 2 + rise;
                    double up = (h - hole) / 2 - top[2], down = (h - hole) / 2 - low[2];
                    if (hole <= 0 || up <= 0 || down <= 0) { why = "its holes leave no web at the flanges"; return null; }
                    var steel = RootMaterial("TopRootISection");
                    // At a hole, where the section is least: the two tees.
                    Draw("PLATE", steel, 0, h / 2 - top[2] / 2, ("B", top[1]), ("T", top[2])); Draw("PLATE", steel, 0, h / 2 - top[2] - up / 2, ("B", top[3]), ("T", up));
                    Draw("PLATE", steel, 0, -h / 2 + low[2] + down / 2, ("B", low[3]), ("T", down)); Draw("PLATE", steel, 0, -h / 2 + low[2] / 2, ("B", low[1]), ("T", low[2]));
                    return Worked(steel, h, Math.Max(top[1], low[1]));
                }
            case "Custom Steel Joist" when N("Depth") > 0:
                {
                    if (Root("TopChord") is not { } top || Root("BottomChord") is not { } low) { why = Missing(Root("TopChord") is null ? "TopChord" : "BottomChord"); return null; }
                    // The two chords at the joist's depth over all; the web's give in shear is not in it.
                    var steel = RootMaterial("TopChord");
                    if (N("Depth") <= (top[0] + low[0]) / 2) return null;
                    foreach (var (c, y) in new[] { (top, (N("Depth") - top[0]) / 2), (low, (low[0] - N("Depth")) / 2) })
                        foreach (var (w, t, at) in new[] { (c[1], c[2], (c[0] - c[2]) / 2), (c[3], c[0] - 2 * c[2], 0.0), (c[1], c[2], (c[2] - c[0]) / 2) }) Draw("PLATE", steel, 0, y + at, ("B", w), ("T", t));
                    return Worked(steel, N("Depth"), Math.Max(top[1], low[1]));
                }
            case "Standard Joist Section" when Some(N("Depth"), N("AnalysisI33") + N("MomInertia")):
                {
                    double depth = N("Depth"), i33 = N("AnalysisI33") > 0 ? N("AnalysisI33") : N("MomInertia");
                    // Its area from its weight per length; without one, from two chords that give its inertia.
                    var weight = WeightOf(m, T(Material));
                    var area = N("UnitWeight") > 0 && weight > 0 ? N("UnitWeight") / weight : 4 * i33 / (depth * depth);
                    var i22 = i33 / 100;
                    return Known(T(Material)) ? new(T(Material), null, Values(depth, depth / 2, area, i22, i33, i22, area / 2, area / 2, 2 * i33 / depth, 4 * i22 / depth, 0)) : null;
                }
            case "Buckling Restrained Brace" when N("AreaYC") > 0:
                {
                    // One bar as stiff as the core and its elastic ends in line: its area over the two lengths.
                    var e = m.Materials.Find(x => x.Name == T(Material)) is { } steel ? steel.Number("E") ?? 0 : 0;
                    double ay = N("AreaYC"), ly = N("LengthYC"), le = N("LengthES"), k = N("StiffES");
                    var area = e > 0 && Some(ly, k) ? (ly + le) / (e * (ly / (e * ay) + 1 / k)) : ay;
                    double side = Math.Sqrt(area), i = area * area / 12;
                    return Known(T(Material)) ? new(T(Material), null, Values(d > 0 ? d : side, b > 0 ? b : side, area, 0.1406 * area * area, i, i, area * 5 / 6, area * 5 / 6, area * side / 4, area * side / 4, 0)) : null;
                }
            case "Cold Formed C" or "Cold Formed Z" or "Cold Formed Hat":
                {
                    var sizes = new Dictionary<string, string>(row); if (row.TryGetValue("AngleOfLip", out var lip)) sizes["LipAngle"] = lip;
                    if (!Known(T(Material)) || SdbSave.ColdFormedFields(shape, sizes) is not { } c) return null;
                    return new(T(Material), null, new()
                    {
                        ["t3"] = d, ["t2"] = c["T2"], ["Area"] = c["Area"], ["J"] = c["J"], ["I33"] = c["I33"], ["I22"] = c["I22"], ["I23"] = c.GetValueOrDefault("47"), ["As2"] = c["As2"], ["As3"] = c["As3"],
                        ["S33Pos"] = c["S33Top"], ["S33Neg"] = c["S33Bot"], ["S22Pos"] = c["S22Left"], ["S22Neg"] = c["S22Right"], ["Z33"] = c["Z33"], ["Z22"] = c["Z22"], ["R33"] = c["R33"], ["R22"] = c["R22"],
                    });
                }
        }
        return null;
    }

    static Dictionary<string, double> Values(double depth, double width, double area, double j, double i33, double i22, double as2, double as3, double z33, double z22, double middle) => new()
    {
        ["t3"] = depth, ["t2"] = width, ["Area"] = area, ["J"] = j, ["I33"] = i33, ["I22"] = i22, ["As2"] = as2, ["As3"] = as3, ["S33Pos"] = i33 / (depth / 2 - middle), ["S33Neg"] = i33 / (depth / 2 + middle),
        ["S22Pos"] = 2 * i22 / width, ["S22Neg"] = 2 * i22 / width, ["Z33"] = z33, ["Z22"] = z22, ["R33"] = Math.Sqrt(i33 / area), ["R22"] = Math.Sqrt(i22 / area),
    };

    static double WeightOf(StructuralModel m, string material) => m.Materials.Find(x => x.Name == material) is { } of ? of.Number("WEIGHTPERVOLUME") ?? 0 : 0;
}
