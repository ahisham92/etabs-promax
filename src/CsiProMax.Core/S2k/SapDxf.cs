using System.Globalization;
using System.Text;
using CsiProMax.CsiTables;
using CsiProMax.Model;

namespace CsiProMax.S2k;

/// <summary>
/// SAP2000's File > Export > AutoCAD .dxf File, for the layers its DXF Export form assigns. What goes out is what SAP2000's
/// own help says (Export > AutoCAD .dxf file, read on Ahmed's PC 2026-12-23): joints as points, frames as lines, NL links as
/// points, shells as 3D faces, solids as meshed polylines; the selected objects only when any are selected; an object type
/// whose layer is NONE left out; and, with a 2D view active, that view flat with the text shown in it. The layers' colours
/// are those of SAP2000's own DXF file of layers (SAPDXF.DXF). Not proven: no .dxf SAP2000 exported has been read yet
/// (docs/NOT-PROVEN.md), so the drawing is plain R12, which every CAD program and SAP2000's own import read.
/// </summary>
public static class SapDxf
{
    /// <summary>The object types of the DXF Export form, each with its first layer, that layer's colour and its table.</summary>
    public static readonly (string Kind, string Layer, int Colour, string Table)[] Kinds =
    [
        ("Joint", "JOINTS", 2, "JOINT COORDINATES"), ("Frame", "FRAMES", 2, "CONNECTIVITY - FRAME"), ("Link", "NLLINKS", 3, "CONNECTIVITY - LINK"),
        ("Area", "SHELLS", 1, "CONNECTIVITY - AREA"), ("Solid", "SOLIDS", 7, "CONNECTIVITY - SOLID"), ("Text", "TEXT", 94, ""),
    ];

    /// <summary>The 2D view exported: a point of it, its directions to the right and up, how near an object must be to it,
    /// and the object types whose labels it shows.</summary>
    public sealed record View(double[] At, double[] Right, double[] Up, double Near, IReadOnlyCollection<string> Labels);

    public sealed record Result(string Text, IReadOnlyDictionary<string, int> Written, IReadOnlyList<string> Notes);

    /// <summary>The corners of a solid's six faces, in SAP2000's order of its eight joints (P24, 2026-12-17), each going round the face.</summary>
    static readonly int[][] Faces = [[1, 2, 6, 5], [2, 4, 8, 6], [4, 3, 7, 8], [3, 1, 5, 7], [1, 3, 4, 2], [5, 6, 8, 7]];

    /// <summary>The drawing. <paramref name="layers"/> gives an object type's layer ("NONE" leaves it out; a type not given
    /// takes the form's first layer); <paramref name="only"/> the names picked per object type, or null for the whole model.</summary>
    public static Result Write(StructuralModel m, IReadOnlyDictionary<string, string>? layers = null, IReadOnlyDictionary<string, IReadOnlyCollection<string>>? only = null, View? view = null)
    {
        var tables = CsiTableText.Parse(S2kWriter.Write(m).Text);
        List<Dictionary<string, string>> T(string table) => tables.FirstOrDefault(x => x.Key.Equals(table, StringComparison.OrdinalIgnoreCase)).Value ?? [];
        static string S(Dictionary<string, string> r, string key) => r.GetValueOrDefault(key) ?? "";
        static double D(Dictionary<string, string> r, string key) => double.TryParse(S(r, key), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;

        var layer = Kinds.ToDictionary(k => k.Kind, k => layers?.GetValueOrDefault(k.Kind) is { Length: > 0 } given ? given.Trim() : k.Layer);
        // As SAP2000's help says: a layer name is for one object type only.
        if (layer.Values.Where(l => !Off(l)).GroupBy(l => l, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } twice)
            throw new InvalidDataException($"The layer {twice.Key} is assigned to {twice.Count()} object types: a layer name can be used for one object type only.");
        if (layer.Values.FirstOrDefault(l => l.Any(c => c < ' ' || c > '~' || "<>/\\\":;?*|=,'".Contains(c))) is { } bad)
            throw new InvalidDataException($"'{bad}' cannot be a layer name in a .dxf file.");
        static bool Off(string l) => l.Equals("NONE", StringComparison.OrdinalIgnoreCase);

        var at = new Dictionary<string, double[]>(StringComparer.Ordinal);
        foreach (var r in T("JOINT COORDINATES"))
        {
            var (x, y) = (D(r, "XorR"), D(r, "Y"));
            if (S(r, "CoordType").StartsWith("Cyl", StringComparison.OrdinalIgnoreCase)) { var a = D(r, "T") * Math.PI / 180; (x, y) = (x * Math.Cos(a), x * Math.Sin(a)); }
            at[S(r, "Joint")] = [x, y, D(r, "Z")];
        }
        static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
        var normal = view is null ? null : new[] { view.Right[1] * view.Up[2] - view.Right[2] * view.Up[1], view.Right[2] * view.Up[0] - view.Right[0] * view.Up[2], view.Right[0] * view.Up[1] - view.Right[1] * view.Up[0] };
        // A model point in the drawing: as it is, or in the 2D view's own plane.
        double[] P(double[] p) => view is null ? p : [Dot(p, view.Right), Dot(p, view.Up), 0];
        bool Seen(IEnumerable<double[]> points) => view is null || points.All(p => Math.Abs(Dot([p[0] - view.At[0], p[1] - view.At[1], p[2] - view.At[2]], normal!)) <= view.Near);
        bool Picked(string kind, string name) => only is null || only.TryGetValue(kind, out var names) && names.Contains(name);

        var extent = at.Values.Select(P).ToList();
        double Span(int i) => extent.Count == 0 ? 0 : extent.Max(p => p[i]) - extent.Min(p => p[i]);
        var height = Math.Max(Math.Max(Span(0), Span(1)), Span(2)) / 100;
        if (!(height > 0)) height = 1;

        var body = new StringBuilder();
        void Code(int code, string value) => body.Append(code.ToString(CultureInfo.InvariantCulture).PadLeft(3)).Append("\r\n").Append(value).Append("\r\n");
        void Point(int first, double[] p) { for (var i = 0; i < 3; i++) Code(first + 10 * i, N(p[i])); }
        var written = new Dictionary<string, int>(StringComparer.Ordinal);
        void Count(string kind) => written[kind] = written.GetValueOrDefault(kind) + 1;
        void Label(string kind, string name, double[] p)
        {
            if (view is null || Off(layer["Text"]) || !view.Labels.Contains(kind)) return;
            Code(0, "TEXT"); Code(8, layer["Text"]); Point(10, p); Code(40, N(height)); Code(1, name);
            Count("Text");
        }
        static double[] Middle(IReadOnlyCollection<double[]> p) => [p.Average(x => x[0]), p.Average(x => x[1]), p.Average(x => x[2])];

        foreach (var (kind, _, _, table) in Kinds)
        {
            if (table.Length == 0 || Off(layer[kind])) continue;
            foreach (var r in T(table))
            {
                var name = S(r, kind);
                if (!Picked(kind, name)) continue;
                var ends = kind switch
                {
                    "Joint" => [name],
                    "Frame" or "Link" => new[] { S(r, "JointI"), S(r, "JointJ") }.Where(j => j.Length > 0).Distinct().ToList(),
                    "Area" => Enumerable.Range(1, Math.Max(4, (int)D(r, "NumJoints"))).Select(i => S(r, "Joint" + i.ToString(CultureInfo.InvariantCulture))).TakeWhile(j => j.Length > 0).ToList(),
                    _ => Enumerable.Range(1, 8).Select(i => S(r, "Joint" + i.ToString(CultureInfo.InvariantCulture))).ToList(),
                };
                if (ends.Count == 0 || ends.Exists(j => !at.ContainsKey(j))) throw new InvalidDataException($"{kind} {name} has a joint the model does not have.");
                var real = ends.Select(j => at[j]).ToList();
                if (!Seen(real)) continue;
                var p = real.Select(P).ToList();
                switch (kind)
                {
                    case "Joint" or "Link":
                        foreach (var x in p) { Code(0, "POINT"); Code(8, layer[kind]); Point(10, x); }
                        break;
                    case "Frame":
                        if (p.Count < 2) continue;
                        Code(0, "LINE"); Code(8, layer[kind]); Point(10, p[0]); Point(11, p[1]);
                        break;
                    case "Area":
                        foreach (var f in Split(p))
                        {
                            Code(0, "3DFACE"); Code(8, layer[kind]);
                            for (var i = 0; i < 4; i++) Point(10 + i, f[Math.Min(i, f.Length - 1)]);
                        }
                        break;
                    default:
                        // A polyface mesh: the eight corners, then the six faces by corner number.
                        Code(0, "POLYLINE"); Code(8, layer[kind]); Code(66, "1"); Point(10, [0, 0, 0]); Code(70, "64"); Code(71, "8"); Code(72, "6");
                        foreach (var x in p) { Code(0, "VERTEX"); Code(8, layer[kind]); Point(10, x); Code(70, "192"); }
                        foreach (var f in Faces)
                        {
                            Code(0, "VERTEX"); Code(8, layer[kind]); Point(10, [0, 0, 0]); Code(70, "128");
                            for (var i = 0; i < 4; i++) Code(71 + i, f[i].ToString(CultureInfo.InvariantCulture));
                        }
                        Code(0, "SEQEND"); Code(8, layer[kind]);
                        break;
                }
                Count(kind);
                Label(kind, name, Middle(p));
            }
        }

        var notes = new List<string>();
        var others = new[] { ("cables", T("CONNECTIVITY - CABLE").Count), ("tendons", T("CONNECTIVITY - TENDON").Count) }.Where(x => x.Item2 > 0).Select(x => x.Item1).ToList();
        if (others.Count > 0 && only is null) notes.Add($"The {string.Join(" and ", others)} are not in the drawing: SAP2000's form has no layer for them.");
        if (!Off(layer["Frame"]) && T("CONNECTIVITY - FRAME").Exists(r => S(r, "IsCurved").Equals("Yes", StringComparison.OrdinalIgnoreCase))) notes.Add("A curved frame is a straight line between its ends.");

        var all = new StringBuilder();
        void Head(params string[] lines) { foreach (var l in lines) all.Append(l).Append("\r\n"); }
        // R12 names a colour by its number; SAP2000's file has the text's layer as 94.
        Head("  0", "SECTION", "  2", "HEADER", "  9", "$ACADVER", "  1", "AC1009", "  0", "ENDSEC", "  0", "SECTION", "  2", "TABLES",
            "  0", "TABLE", "  2", "LTYPE", " 70", "1", "  0", "LTYPE", "  2", "CONTINUOUS", " 70", "0", "  3", "Solid line", " 72", "65", " 73", "0", " 40", "0", "  0", "ENDTAB",
            "  0", "TABLE", "  2", "LAYER", " 70", (Kinds.Length + 1).ToString(CultureInfo.InvariantCulture), "  0", "LAYER", "  2", "0", " 70", "0", " 62", "7", "  6", "CONTINUOUS");
        foreach (var k in Kinds.Where(k => !Off(layer[k.Kind])))
            Head("  0", "LAYER", "  2", layer[k.Kind], " 70", "0", " 62", k.Colour.ToString(CultureInfo.InvariantCulture), "  6", "CONTINUOUS");
        Head("  0", "ENDTAB", "  0", "ENDSEC", "  0", "SECTION", "  2", "ENTITIES");
        all.Append(body);
        Head("  0", "ENDSEC", "  0", "EOF");
        return new(all.ToString(), written, notes);
    }

    static string N(double v) => (Math.Abs(v) < 1e-12 ? 0 : v).ToString("0.0###############", CultureInfo.InvariantCulture);

    /// <summary>A shell's outline as 3D faces: three or four corners as they are, more cut into triangles by its ears, so an
    /// outline that turns inwards keeps its shape.</summary>
    internal static List<double[][]> Split(List<double[]> p)
    {
        if (p.Count <= 4) return [[.. p]];
        // The plane it is flattest in: the largest part of its normal is left out.
        double[] n = [0, 0, 0];
        for (var i = 0; i < p.Count; i++)
        {
            var (a, b) = (p[i], p[(i + 1) % p.Count]);
            n[0] += (a[1] - b[1]) * (a[2] + b[2]); n[1] += (a[2] - b[2]) * (a[0] + b[0]); n[2] += (a[0] - b[0]) * (a[1] + b[1]);
        }
        var drop = Math.Abs(n[0]) >= Math.Abs(n[1]) && Math.Abs(n[0]) >= Math.Abs(n[2]) ? 0 : Math.Abs(n[1]) >= Math.Abs(n[2]) ? 1 : 2;
        var (u, v) = ((drop + 1) % 3, (drop + 2) % 3);
        var sign = Math.Sign(n[drop]) is var s && s == 0 ? 1 : s;
        double Turn(double[] a, double[] b, double[] c) => sign * ((b[u] - a[u]) * (c[v] - a[v]) - (b[v] - a[v]) * (c[u] - a[u]));
        var left = new List<double[]>(p); var faces = new List<double[][]>();
        while (left.Count > 3)
        {
            var cut = -1;
            for (var i = 0; i < left.Count && cut < 0; i++)
            {
                var (a, b, c) = (left[(i + left.Count - 1) % left.Count], left[i], left[(i + 1) % left.Count]);
                if (Turn(a, b, c) <= 0) continue;
                if (!left.Exists(x => x != a && x != b && x != c && Turn(a, b, x) >= 0 && Turn(b, c, x) >= 0 && Turn(c, a, x) >= 0)) cut = i;
            }
            // Corners all on one line: the first is taken off without a face of its own.
            if (cut < 0) { left.RemoveAt(0); continue; }
            faces.Add([left[(cut + left.Count - 1) % left.Count], left[cut], left[(cut + 1) % left.Count]]);
            left.RemoveAt(cut);
        }
        faces.Add([.. left]);
        return faces;
    }
}
