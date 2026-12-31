using System.Globalization;
using CsiProMax.CsiTables;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

namespace CsiProMax.S2k;

/// <summary>
/// Drawn sections (Section Designer) in the .s2k, in SAP2000's own tables, as its exports of 33 drawn sections have them (SDS, 2026-12-24, and NPQ5 U04 to U07, 2026-12-31).
/// Until then a .s2k written from a model with one had only its values, with no shapes and no word about it. A shape is named by its number (SH1), since the Engine's lines keep no name.
/// </summary>
static class SapDrawnTables
{
    const string Head = "SECTION DESIGNER PROPERTIES ";
    static readonly Dictionary<SdShapes.Kind, string> Tables = new()
    {
        [SdShapes.Kind.SteelI] = "04 - SHAPE I/WIDE FLANGE", [SdShapes.Kind.Channel] = "05 - SHAPE CHANNEL", [SdShapes.Kind.SteelTee] = "06 - SHAPE TEE", [SdShapes.Kind.Angle] = "07 - SHAPE ANGLE", [SdShapes.Kind.DoubleAngle] = "08 - SHAPE DOUBLE ANGLE",
        [SdShapes.Kind.Tube] = "09 - SHAPE BOX/TUBE", [SdShapes.Kind.Pipe] = "10 - SHAPE PIPE", [SdShapes.Kind.Plate] = "11 - SHAPE PLATE", [SdShapes.Kind.Rectangle] = "12 - SHAPE SOLID RECTANGLE", [SdShapes.Kind.Circle] = "13 - SHAPE SOLID CIRCLE",
        [SdShapes.Kind.Segment] = "14 - SHAPE SOLID SEGMENT", [SdShapes.Kind.Sector] = "15 - SHAPE SOLID SECTOR", [SdShapes.Kind.Polygon] = "16 - SHAPE POLYGON", [SdShapes.Kind.Bar] = "17 - SHAPE REINFORCING SINGLE", [SdShapes.Kind.BarLine] = "18 - SHAPE REINFORCING LINE",
        [SdShapes.Kind.BarRectangle] = "19 - SHAPE REINFORCING RECTANGLE", [SdShapes.Kind.BarCircle] = "20 - SHAPE REINFORCING CIRCLE", [SdShapes.Kind.RefCircle] = "22 - SHAPE REFERENCE CIRCLE",
    };

    /// <summary>Every drawn section's rows, by table in SAP2000's order; a section or a shape with no table here is named in the notes.</summary>
    public static SortedDictionary<string, List<IReadOnlyList<(string, string)>>> Rows(StructuralModel m, List<string> notes)
    {
        var all = new SortedDictionary<string, List<IReadOnlyList<(string, string)>>>(StringComparer.Ordinal);
        void Put(string table, params (string, string)[] row) { if (!all.TryGetValue(Head + table, out var rows)) all[Head + table] = rows = []; rows.Add(row); }
        static string N(double v) => E2kText.Number(v);
        foreach (var section in m.FrameSections.Where(s => s.Shape == "SD Section"))
        {
            var (name, lines) = (section.Name, SectionDesigner.Lines(m, section.Name));
            if (lines.Count == 0 || SdShapes.Read(lines.Skip(1).ToList(), out var why, true) is not { } read) { notes.Add($"The shapes of drawn section {name} (Section Designer) are not in the .s2k; its values are."); continue; }
            string Word(string key) => E2kText.Value(lines[0], key) is { } v ? E2kText.Unquote(v).ToUpperInvariant() : "";
            var concrete = Word("DESIGNTYPE") == "CONCRETE";
            Put("01 - GENERAL", ("SectionName", name), ("DesignType", concrete ? "Concrete Column" : Word("DESIGNTYPE") == "STEEL" ? "General Steel" : "No Check/Design"), ("DsgnOrChck", concrete && Word("DESIGNCHECK") == "DESIGN" ? "Design" : "Check"),
                ("IncludeVStr", "No"), ("AxisAngle", E2kText.Value(lines[0], "ANGLE") is { } angle && E2kText.TryNumber(angle, out var a) ? N(a) : "90"), ("MeshSzAbs", "0"), ("MeshSzRel", "0.05"));
            Put("30 - FIBER GENERAL", ("SectionName", name), ("NumFibersD2", "3"), ("NumFibersD3", "3"), ("CoordSys", "Cartesian"), ("GridAngle", "0"), ("LumpRebar", "No"), ("FiberPMM", "No"), ("FiberMC", "No"));
            var shapes = SdShapes.InSap2000(read);
            for (var i = 0; i < shapes.Count; i++)
            {
                var (s, z) = (shapes[i], shapes[i].Size);
                var at = "SH" + (i + 1).ToString(CultureInfo.InvariantCulture);
                if (!Tables.TryGetValue(s.Kind, out var table)) { notes.Add($"Shape {i + 1} of drawn section {name} (Section Designer), a {s.Kind}, is not in the .s2k."); continue; }
                List<(string, string)> row = [("SectionName", name), ("ShapeName", at)];
                void Add(params (string, string)[] more) => row.AddRange(more);
                var bars = s.BarMaterial.Length > 0 && s.Bars.Length > 0;
                (string, string)[] core = [("CoreDim", "Program Determined"), ("BCoreMajor", "0"), ("BCoreMinor", "0"), ("DCoreMajorPositive", "0"), ("DCoreMajorNegative", "0"), ("DCoreMinorPositive", "0"), ("DCoreMinorNegative", "0")];
                (string, string) reinforcing = ("Reinforcing", bars ? "Yes" : "No"), turn = ("Rotation", N(s.Turn));
                (string, string)[] own = bars ? [("RebarMat", s.BarMaterial)] : [], cover = bars ? [("ConcCover", "OuterLBar"), ("ManderPlace", "CenterCBar")] : [];
                if (s.Kind <= SdShapes.Kind.Pipe) Add(("ShapeType", "User Defined"));
                if (s.Material.Length > 0 && s.Kind != SdShapes.Kind.Polygon) Add(("ShapeMat", s.Material));
                // SAP2000's own spelling of a tee's.
                if (s.Solid && s.Kind != SdShapes.Kind.Polygon) Add((s.Kind == SdShapes.Kind.SteelTee ? "Zorder" : "ZOrder", (i + 1).ToString(CultureInfo.InvariantCulture)), ("FillColor", "Gray4"));
                if (s.Kind is not (SdShapes.Kind.Polygon or SdShapes.Kind.BarLine)) Add(("XCenter", N(s.X)), ("YCenter", N(s.Y)));
                switch (s.Kind)
                {
                    case SdShapes.Kind.SteelI:
                        Add([("Height", N(z[0])), ("TopWidth", N(z[1])), ("TopThick", N(z[2])), ("WebThick", N(z[3])), ("BotWidth", N(z.Length > 5 ? z[4] : z[1])), ("BotThick", N(z.Length > 5 ? z[5] : z[2])), turn, .. core, reinforcing]);
                        break;
                    case SdShapes.Kind.Channel or SdShapes.Kind.SteelTee or SdShapes.Kind.Angle or SdShapes.Kind.DoubleAngle or SdShapes.Kind.Tube:
                        Add(("Height", N(z[0])), ("Width", N(z[1])), ("FlngThick", N(z[2])), ("WebThick", N(z[3])));
                        if (s.Kind == SdShapes.Kind.DoubleAngle) Add(("Separation", N(z[4])));
                        Add(turn);
                        if (s.Kind is SdShapes.Kind.Channel or SdShapes.Kind.Angle) Add(("Flipped", "No"));
                        Add(core);
                        if (s.Kind is SdShapes.Kind.Channel or SdShapes.Kind.Angle or SdShapes.Kind.SteelTee) Add(reinforcing);
                        break;
                    case SdShapes.Kind.Pipe: Add([("OuterDiam", N(z[0])), ("WallThick", N(z[1])), .. core]); break;
                    case SdShapes.Kind.Plate: Add([("Thickness", N(z[1])), ("Width", N(z[0])), turn, .. core, reinforcing]); break;
                    case SdShapes.Kind.Rectangle: Add([("Height", N(z[0])), ("Width", N(z[1])), turn, reinforcing, .. core, .. own, .. cover]); break;
                    case SdShapes.Kind.Circle:
                        Add([("Diameter", N(z[0])), reinforcing, core[0], core[1], core[3], .. own]);
                        if (bars) Add([("NumBars", s.Counts[0].ToString(CultureInfo.InvariantCulture)), ("Rotation", N(s.StartAngle)), ("Cover", N(s.Covers[0])), ("BarSize", s.Bars[0]), .. cover]);
                        break;
                    case SdShapes.Kind.Segment or SdShapes.Kind.Sector: Add([("Angle", N(z[1])), ("Rotation", N(z[2])), ("Radius", N(z[0])), .. core]); break;
                    case SdShapes.Kind.Polygon:
                        for (var k = 0; k < s.Outline.Length; k++)
                        {
                            (string, string)[] corner = [("SectionName", name), ("ShapeName", at), ("X", N(s.Outline[k].X)), ("Y", N(s.Outline[k].Y)), ("Radius", "0")];
                            if (k > 0) Put(table, corner);
                            else Put(table, [.. corner, ("ShapeMat", s.Material), ("ZOrder", (i + 1).ToString(CultureInfo.InvariantCulture)), ("FillColor", "Gray4"), .. core, reinforcing, .. own, .. bars ? cover[..1] : []]);
                        }
                        break;
                    case SdShapes.Kind.Bar: Add(("BarSize", s.Bars[0])); break;
                    case SdShapes.Kind.BarLine: Add(("X1", N(z[0])), ("Y1", N(z[1])), ("X2", N(z[2])), ("Y2", N(z[3])), ("Spacing", N(s.Spacings[0])), ("BarSize", s.Bars[0]), ("EndBars", s.EndBars ? "Yes" : "No")); break;
                    case SdShapes.Kind.BarRectangle: Add(("Height", N(z[0])), ("Width", N(z[1])), turn); break;
                    case SdShapes.Kind.BarCircle: Add(("Diameter", N(z[0])), ("NumBars", s.Counts[0].ToString(CultureInfo.InvariantCulture)), ("Rotation", N(s.StartAngle)), ("BarSize", s.Bars[0])); break;
                    case SdShapes.Kind.RefCircle: Add(("Diameter", N(z[0]))); break;
                }
                if (s.Kind != SdShapes.Kind.Polygon) Put(table, [.. row]);
                if (s.Bars.Length < 3 || s.Kind is SdShapes.Kind.Bar or SdShapes.Kind.BarLine) continue;
                for (var k = 0; k < s.Bars.Length; k++)
                {
                    List<(string, string)> edge = [("SectionName", name), ("ShapeName", at), ("EdgeID", (k + 1).ToString(CultureInfo.InvariantCulture)), ("BarSize", s.Bars[k])];
                    if (k < s.Spacings.Length) edge.Add(("Spacing", N(s.Spacings[k])));
                    if (k < s.Covers.Length || s.Kind == SdShapes.Kind.BarRectangle) edge.Add(("Cover", k < s.Covers.Length ? N(s.Covers[k]) : "0"));
                    Put("02 - REINFORCING AT SHAPE EDGES", [.. edge]);
                }
                for (var k = 0; k < s.Corners.Length; k++) Put("03 - REINFORCING AT SHAPE CORNERS", ("SectionName", name), ("ShapeName", at), ("CornerID", (k + 1).ToString(CultureInfo.InvariantCulture)), ("BarSize", s.Corners[k]));
            }
        }
        return all;
    }
}
