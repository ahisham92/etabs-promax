using System.Globalization;
using System.Text;
using CsiProMax.CsiTables;
using CsiProMax.Model;

namespace CsiProMax.S2k;

/// <summary>
/// SAP2000's File > Export > AutoCAD .dxf File, for the layers its DXF Export form assigns. What goes out is what SAP2000's
/// own files have (SF1.DXF of 2026-12-23, and a 3D and a plan view of a model with a link and a tendon of 2026-12-31): joints as points, frames as lines, a link
/// as a line on its layer (its help says points), a tendon as a line on the frames' layer, shells as 3D faces, solids as meshed polylines, each entity as in SAP2000 26.3's own SF1.DXF (2026-12-23); the selected objects only when any are selected; an object type
/// whose layer is NONE left out; and, with a 2D view active, what is in that view, at its place in the model, with the text shown in it. The layers' colours
/// are those of SAP2000's own DXF file of layers (SAPDXF.DXF). SAP2000 writes the R14 format; this is plain R12, which every
/// CAD program and SAP2000's own import read, with the same entities in the same order.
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

    /// <summary>A solid's mesh of 6 by 3 points, by the number of its joint (SF1.DXF): the four sides with the bottom and the
    /// top closed by points that meet.</summary>
    static readonly int[] Mesh = [6, 2, 2, 5, 1, 1, 7, 3, 1, 8, 4, 2, 8, 8, 6, 7, 7, 5];

    /// <summary>What is drawn, in SAP2000's order (11-3d.dxf, 2026-12-31): the shells, the frames with the cables and tendons on their layer, the
    /// links, the joints and the solids.</summary>
    static readonly (string Kind, string Layer, string Table)[] Order =
    [
        ("Area", "Area", "CONNECTIVITY - AREA"), ("Frame", "Frame", "CONNECTIVITY - FRAME"), ("Cable", "Frame", "CONNECTIVITY - CABLE"), ("Tendon", "Frame", "CONNECTIVITY - TENDON"),
        ("Link", "Link", "CONNECTIVITY - LINK"), ("Joint", "Joint", "JOINT COORDINATES"), ("Solid", "Solid", "CONNECTIVITY - SOLID"),
    ];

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
        bool Seen(IEnumerable<double[]> points) => view is null || points.All(p => Math.Abs(Dot([p[0] - view.At[0], p[1] - view.At[1], p[2] - view.At[2]], normal!)) <= view.Near);
        bool Picked(string kind, string name) => only is null || only.TryGetValue(kind, out var names) && names.Contains(name);

        var extent = at.Values;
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

        foreach (var (kind, on, table) in Order)
        {
            if (Off(layer[on])) continue;
            foreach (var r in kind == "Area" ? S2kReader.WholeAreas(T(table)) : T(table))
            {
                var name = S(r, kind);
                if (!Picked(kind, name)) continue;
                var ends = kind switch
                {
                    "Joint" => [name],
                    "Frame" or "Cable" or "Tendon" or "Link" => new[] { S(r, "JointI"), S(r, "JointJ") }.Where(j => j.Length > 0).Distinct().ToList(),
                    "Area" => Enumerable.Range(1, Math.Max(4, (int)D(r, "NumJoints"))).Select(i => S(r, "Joint" + i.ToString(CultureInfo.InvariantCulture))).TakeWhile(j => j.Length > 0).ToList(),
                    _ => Enumerable.Range(1, 8).Select(i => S(r, "Joint" + i.ToString(CultureInfo.InvariantCulture))).ToList(),
                };
                if (ends.Count == 0 || ends.Exists(j => !at.ContainsKey(j))) throw new InvalidDataException($"{kind} {name} has a joint the model does not have.");
                var real = ends.Select(j => at[j]).ToList();
                if (!Seen(real)) continue;
                var p = real; // in a 2D view too: SAP2000 keeps a plan at its level (11-plan.dxf)
                switch (kind)
                {
                    case "Joint" or "Link" when kind == "Joint" || p.Count < 2:
                        foreach (var x in p) { Code(0, "POINT"); Code(8, layer[on]); Point(10, x); }
                        break;
                    case "Frame" or "Cable" or "Tendon" or "Link":
                        if (p.Count < 2) continue;
                        Code(0, "LINE"); Code(8, layer[on]); Point(10, p[0]); Point(11, p[1]);
                        break;
                    case "Area":
                        foreach (var f in Faces(p))
                        {
                            Code(0, "3DFACE"); Code(8, layer[kind]);
                            for (var i = 0; i < 4; i++) Point(10 + i, f[Math.Min(i, f.Length - 1)]);
                        }
                        break;
                    default:
                        Code(0, "POLYLINE"); Code(8, layer[kind]); Code(66, "1"); Point(10, [0, 0, 0]); Code(70, "16"); Code(71, "6"); Code(72, "3");
                        foreach (var k in Mesh) { Code(0, "VERTEX"); Code(8, layer[kind]); Point(10, p[k - 1]); Code(70, "64"); }
                        Code(0, "SEQEND"); Code(8, layer[kind]);
                        break;
                }
                Count(kind);
                if (kind != "Link") Label(kind == "Tendon" ? "Frame" : kind, name, Middle(p)); // SAP2000 writes no link's name
            }
        }

        var notes = new List<string>();
        if (written.ContainsKey("Cable") || written.ContainsKey("Tendon")) notes.Add("A cable or tendon is a straight line between its ends on the frames' layer, as in SAP2000's own.");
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

    static string N(double v) => (Math.Abs(v) < 1e-12 ? 0 : v).ToString("0.################", CultureInfo.InvariantCulture);

    /// <summary>A shell's 3D faces as SAP2000 draws them: one of five corners as two four-sided faces from the middle of its
    /// last side (SF1.DXF), one of more, or one that turns inwards, as bands (T10-0.DXF and C1.dxf,
    /// 2026-12-31).</summary>
    static List<double[][]> Faces(List<double[]> p)
    {
        if (p.Count < 5) return Split(p);
        static double[] Cross(double[] a, double[] b, double[] c)
        {
            double[] u = [b[0] - a[0], b[1] - a[1], b[2] - a[2]], v = [c[0] - b[0], c[1] - b[1], c[2] - b[2]];
            return [u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0]];
        }
        var turns = Enumerable.Range(0, p.Count).Select(i => Cross(p[i], p[(i + 1) % p.Count], p[(i + 2) % p.Count])).ToList();
        // Five corners that turn one way have a cut of their own; more, or an outline that turns inwards, are cut in bands.
        if (p.Count > 5 || turns.Exists(t => turns.Exists(o => t[0] * o[0] + t[1] * o[1] + t[2] * o[2] < 0))) return Bands(p, [turns.Sum(t => t[0]), turns.Sum(t => t[1]), turns.Sum(t => t[2])]);
        double[] middle = [(p[4][0] + p[0][0]) / 2, (p[4][1] + p[0][1]) / 2, (p[4][2] + p[0][2]) / 2];
        return [[middle, p[4], p[3], p[2]], [p[0], middle, p[2], p[1]]];
    }

    /// <summary>A shell of more than five corners as SAP2000 cuts it: across at the level of every corner along the shell's own
    /// second axis (Y for a flat shell, up for any other), from the top band down, each band a face of four corners: lower left,
    /// upper left, upper right, lower right. A band that ends in one corner has that corner twice (T10-0.DXF, 2026-12-31).</summary>
    static List<double[][]> Bands(List<double[]> p, double[] n)
    {
        static double Dot(double[] a, double[] b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
        var size = Math.Sqrt(Dot(n, n));
        if (!(size > 0)) return Split(p);
        n = [n[0] / size, n[1] / size, n[2] / size];
        var flat = Math.Sqrt(n[0] * n[0] + n[1] * n[1]) < 0.001; // SAP2000's own limit for a shell that lies flat
        double[] up = flat ? [0, 1, 0] : [-n[2] * n[0], -n[2] * n[1], 1 - n[2] * n[2]], right = [up[1] * n[2] - up[2] * n[1], up[2] * n[0] - up[0] * n[2], up[0] * n[1] - up[1] * n[0]];
        var level = p.Select(x => Dot(x, up)).ToList();
        var near = (level.Max() - level.Min()) * 1e-6;
        var levels = new List<double>();
        foreach (var l in level.OrderByDescending(x => x)) if (levels.Count == 0 || levels[^1] - l > near) levels.Add(l);
        // Between two levels the outline is a row of its sides, from left to right, and each two of them hold a face: one for an outline that turns
        // one way, more beside each other where it turns inwards (C1.dxf, 2026-12-31).
        var faces = new List<double[][]>();
        for (var k = 1; k < levels.Count; k++)
        {
            var (top, foot) = (levels[k - 1], levels[k]);
            double[] On(int i, double l)
            {
                var j = (i + 1) % p.Count;
                if (Math.Abs(level[i] - l) <= near) return p[i];
                if (Math.Abs(level[j] - l) <= near) return p[j];
                var t = (l - level[i]) / (level[j] - level[i]);
                return [p[i][0] + t * (p[j][0] - p[i][0]), p[i][1] + t * (p[j][1] - p[i][1]), p[i][2] + t * (p[j][2] - p[i][2])];
            }
            var middle = (top + foot) / 2;
            var sides = Enumerable.Range(0, p.Count).Where(i => level[i] < middle != level[(i + 1) % p.Count] < middle).OrderBy(i => Dot(On(i, middle), right)).ToList();
            for (var i = 0; i + 1 < sides.Count; i += 2) faces.Add([On(sides[i], foot), On(sides[i], top), On(sides[i + 1], top), On(sides[i + 1], foot)]);
        }
        return faces;
    }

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
