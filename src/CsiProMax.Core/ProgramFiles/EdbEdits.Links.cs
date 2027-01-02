using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Nonlinear link properties written from the Define > Section Properties > Link/Support Properties form's rows, as ETABS
/// 23.2 saved them in I01 of batch I (2026-12-05, samples/defs-I): a gap, hook, plastic (Wen), rubber isolator,
/// friction isolator and multilinear elastic link, each a copy of the file's linear link with its type in field 3.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>One direction of a link: its place (0 = U1 .. 5 = R3), the linear effective stiffness and damping, and,
    /// when nonlinear, its stiffness and the type's values (gap and hook: opening; Wen: yield, ratio, exponent; rubber:
    /// yield, ratio; friction U2: slow and fast friction, rate, radius) or a multilinear elastic link's points.</summary>
    public sealed record LinkDirection(int Dof, double KE, double CE, double? K, IReadOnlyList<double> Values, IReadOnlyList<(double Displ, double Force)> Points);

    /// <summary>What the link's first row gives for the whole link: notes, mass, weight, the P-Delta M2 at I and J, and the
    /// length and area for line and area springs (fields 34 and 35, 1 m and 1 m² in I01, kept as the linear link has them).
    /// P-Delta M3 at I and J follow M2 in field 16 (W03 of request 21, PropLink.SetPDelta 0.25 0.75 0.25 0.75: field 16 holds
    /// M2I, M2J, M3I, M3J in that order).</summary>
    public sealed record LinkCommon(string Notes, double Mass, double Weight, double PDM2I, double PDM2J, double DefLength, double DefArea, double PDM3I = 0, double PDM3J = 0);

    /// <summary>Link types by the number field 3 holds (I01): 3 gap, 4 hook, 5 plastic (Wen), 6 rubber isolator, 7
    /// friction isolator, 8 multilinear elastic, 9 multilinear plastic (GP4, 2026-12-23).</summary>
    public static readonly IReadOnlyDictionary<string, int> NonlinearLinkTypes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
    {
        ["Damper - Exponential"] = 2, ["Gap"] = 3, ["Hook"] = 4, ["Plastic Wen"] = 5, ["Isolator - Rubber"] = 6, ["Isolator - Friction"] = 7, ["Multilinear - Elastic"] = 8, ["Multilinear - Plastic"] = 9,
    };

    /// <summary>
    /// Adds a nonlinear link as I01 holds it: the effective stiffness and damping per direction in fields 9 and 10, the
    /// active flags in 17, the nonlinear flags in 18 and the nonlinear stiffness in 11; the type's values in field 15,
    /// place = value number x 6 + direction for gap, hook and Wen (Wen's other directions get ratio 0 and exponent 2, as
    /// ETABS gave them), and U2's values two apart from 0 for the isolators (rubber: yield 0, ratio 2; friction: slow 0,
    /// fast 2, rate 4, radius 6); a multilinear elastic link's points in field 29 (NPoints in 28), force then deformation.
    /// GP4 (2026-12-23) showed the rest: a friction isolator's U3 values each one place after U2's and U1's damping
    /// coefficient at 17; a multilinear link's points in one list, direction by direction, each naming its own; and a
    /// multilinear plastic link's hysteresis type per direction in field 19. Any other direction or value is named.
    /// </summary>
    public void AddNonlinearLink(string name, string like, int type, LinkCommon common, IReadOnlyList<LinkDirection> dirs)
    {
        if (type is < 2 or > 9) throw Refused($"link type {type}; the proven nonlinear ones are exponential damper, gap, hook, plastic (Wen), rubber and friction isolators and multilinear elastic and plastic");
        if (dirs.Count == 0 || dirs.Select(d => d.Dof).Distinct().Count() != dirs.Count || dirs.Any(d => d.Dof is < 0 or > 5))
            throw Refused("a link without its directions, or with one twice");
        var nonlinear = dirs.Where(d => d.K is not null).ToList();
        string Shape(string what) => $"a {what} link of this shape; ETABS's saves (I01 of batch I, GP4) showed {type switch { 6 => "a rubber isolator with U2, U3 or both nonlinear, or none", 7 => "a friction isolator with U2 or U3 and their friction values", 8 or 9 => "a multilinear link with two or more points in a translation", _ => "translations" }}";
        switch (type)
        {
            case 2:
                // C, exponent, then the fixed length damper's flag (1 off, 2 on), length, modulus and area (I11, I01).
                if (nonlinear.Any(d => d.Dof > 2 || d.Values.Count != 6 || d.Values[2] is not (1 or 2)) || nonlinear.Select(d => string.Join(",", d.Values.Skip(2))).Distinct().Count() > 1)
                    throw Refused(Shape("exponential damper"));
                break;
            case 3 or 4 or 5:
                if (nonlinear.Any(d => d.Dof > 2 || d.Values.Count != (type == 5 ? 3 : 1))) throw Refused(Shape(type == 5 ? "plastic (Wen)" : type == 3 ? "gap" : "hook"));
                break;
            case 6:
                // None nonlinear is H06's all linear one. U3 is the other shear direction, its values beside U2's as on a friction isolator (GP4; ETABS's own R2 and R3 of forms-054, 2027-01-02).
                if (nonlinear.Any(d => d.Dof is not (1 or 2) || d.Values.Count != 2)) throw Refused(Shape("rubber isolator"));
                break;
            case 7:
                if (dirs.All(d => d.Dof == 0) || dirs.Any(d => d.Dof > 2 || d.Dof > 0 && d is not { K: not null, Values.Count: 4 } || d.Dof == 0 && (d.Values.Count > 1 || d.K is null && d.Values.Count > 0)))
                    throw Refused(Shape("friction isolator"));
                break;
            case 8 or 9:
                if (dirs.All(d => d.Points.Count == 0) || dirs.Any(d => d.Dof > 2 || d.K is not null || d.Points.Count == 1 || (type == 9 && d.Points.Count > 0 ? d.Values.Count == 0 || d.Values[0] is not (>= 0 and <= 6) || d.Values.Count != 1 + HysteresisCounts[(int)d.Values[0]] : d.Values.Count > 0)))
                    throw Refused(Shape(type == 8 ? "multilinear elastic" : "multilinear plastic"));
                break;
        }
        if (dirs.Any(d => d.Points.Count > 0) && type is not (8 or 9)) throw Refused("points on a link that is not multilinear");
        var list = PropertyList("Links", "the link property list");
        var copy = CopyNamed(list, name, like, "link property", "LinkProperty", 8);
        var f = copy.Items!;
        if (f[3].Number != 1) throw Refused($"a link like {like}, which is not linear");
        if (f[12].Items!.Any(x => x.Number != 0)) throw Refused($"a link like {like}, which has fixed directions");
        if (f[15].Items is not { Count: 30 } p || f[29].Items is not (null or { Count: 0 } or [{ Items: null }]) || f[28].Number != 0)
            throw NoTemplate("a linear link of the proven format (I01)");
        SetSpringFactors(f, common);
        foreach (var k in new[] { 9, 10, 11, 13, 14 }) foreach (var x in f[k].Items!) SetDouble(x, 0);
        foreach (var x in f[17].Items!) x.Number = 0;
        foreach (var x in f[18].Items!) x.Number = 0;
        f[3].Number = type;
        SetText(f[2], common.Notes);
        SetDouble(f[4], common.Mass);
        SetDouble(f[6], common.Weight);
        SetDouble(f[16].Items![0], common.PDM2I);
        SetDouble(f[16].Items![1], common.PDM2J);
        if (f[16].Items!.Count != 4) throw NoTemplate("a link with P-Delta M2 and M3 at I and J (W03)");
        SetDouble(f[16].Items![2], common.PDM3I);
        SetDouble(f[16].Items![3], common.PDM3J);
        if (type == 5) for (var i = 0; i < 6; i++) { SetDouble(p[6 + i], 0); SetDouble(p[12 + i], 2); }
        foreach (var d in dirs)
        {
            f[17].Items![d.Dof].Number = 1;
            SetDouble(f[9].Items![d.Dof], d.KE);
            SetDouble(f[10].Items![d.Dof], d.CE);
            if (type is 8 or 9)
            {
                if (d.Points.Count == 0) continue;
                f[18].Items![d.Dof].Number = 1;
                if (type == 9)
                {
                    f[19].Items![d.Dof].Number = (long)d.Values[0];
                    foreach (var (place, v) in HysteresisPlaces(f, d.Dof, (int)d.Values[0]).Zip(d.Values.Skip(1))) if (place.Kind == Kind.Double) SetDouble(place, v); else place.Number = (long)v;
                }
                continue;
            }
            if (d.K is not { } k) continue;
            f[18].Items![d.Dof].Number = 1;
            SetDouble(f[11].Items![d.Dof], k);
            if (type == 2)
            {
                // I11 (ETABS's own form, 2026-12-05): C at the direction's place, the exponent six on, the fixed length
                // damper in 12 to 15. C is in the file's units, N (s/mm)^exponent.
                SetDouble(p[d.Dof], d.Values[0]); SetDouble(p[6 + d.Dof], d.Values[1]);
                for (var v = 0; v < 4; v++) SetDouble(p[12 + v], d.Values[2 + v]);
            }
            else if (type is 3 or 4 or 5) for (var v = 0; v < d.Values.Count; v++) SetDouble(p[v * 6 + d.Dof], d.Values[v]);
            else if (d.Dof == 0) { if (d.Values.Count > 0) SetDouble(p[FrictionDamping], d.Values[0]); }
            else for (var v = 0; v < d.Values.Count; v++) SetDouble(p[v * 2 + d.Dof - 1], d.Values[v]);
        }
        if (type is 8 or 9)
        {
            var points = dirs.OrderBy(d => d.Dof).SelectMany(d => d.Points.Select(x => (d.Dof, x.Force, x.Displ))).ToList();
            var fields = Model.Layouts.Of("LinkMultiLinearPoint", 1, Model.Version) ?? throw NoTemplate("the multilinear point layout");
            f[28].Number = points.Count;
            f[29].Items = points.Select(pt =>
            {
                var r = new Value { Kind = Kind.Record, Class = "LinkMultiLinearPoint", Format = 1, Items = BlankFields(fields) };
                r.Items![0].Number = 1; r.Items[1].Number = pt.Dof + 1;
                SetDouble(r.Items[2], pt.Force); SetDouble(r.Items[3], pt.Displ);
                return r;
            }).ToList();
        }
        f[LinkColour].Number = BatchHLinkColour;
        list.Add(copy);
        Changed();
    }

    /// <summary>How many values each hysteresis type has: isotropic, kinematic, Takeda, pivot, concrete, BRB hardening, degrading.</summary>
    static readonly int[] HysteresisCounts = [0, 0, 0, 5, 1, 9, 15];

    /// <summary>Where a multilinear plastic link keeps a direction's hysteresis values: five lists of a pivot's, then the BRB ones with whether they
    /// are symmetric, concrete's factor, and the degrading ones with whether those are symmetric and two weights: a value a direction in each, in
    /// the order ETABS keeps a material's own (MaterialPropertyHysteresisParameters).</summary>
    static List<Value> HysteresisPlaces(List<Value> f, int dof, int type) => type switch
    {
        3 => [.. Enumerable.Range(20, 5).Select(k => f[k].Items![dof])],
        4 => [f[26].Items![dof]],
        5 => [f[25].Items![dof].Items![1], .. f[25].Items![dof].Items![0].Items!],
        6 => [f[27].Items![dof].Items![1], .. f[27].Items![dof].Items![0].Items!, f[27].Items![dof].Items![2], f[27].Items![dof].Items![3]],
        _ => [],
    };

    /// <summary>A multilinear plastic link's hysteresis type in a direction and its values, or null for a type it does not know.</summary>
    internal static List<double>? HysteresisOf(List<Value> link, int dof) =>
        link[19].Items![dof].Number is >= 0 and <= 6 and var type ? [type, .. HysteresisPlaces(link, dof, (int)type).Select(v => v.Kind == Kind.Double ? v.Double : v.Number)] : null;

    /// <summary>The place of a friction isolator's U1 damping coefficient among the type's values (GP4, 2026-12-23).</summary>
    internal const int FrictionDamping = 17;

    /// <summary>A linear link as the Linear form's row gives it: each direction's status (0 inactive, 1 active, 2 fixed),
    /// the 6 x 6 stiffness and damping upper triangles column by column (StiffU1, StiffU1U2, StiffU2, StiffU1U3 ...: the
    /// table's own order, which is the record's), the U2 shear distance, the link's own values, and the Acceptance
    /// Criteria - Force per direction (IO, LS, CP positive, then negative), unsymmetric.</summary>
    public sealed record LinearLink(int[] Status, double[] Stiff, double[] Damp, double DJ2, LinkCommon Common, IReadOnlyList<(int Dof, double[] Values)> Accept);

    /// <summary>
    /// Adds a linear link from its form's rows as ETABS 23.2 saved CPM-LLIN in I01 of batch I (2026-12-05): a copy of the
    /// file's linear link with the stiffness and damping triangles in fields 13 and 14 (a coupled term at its place, U1U2
    /// at 1), the active flags in 17 (a fixed direction active too) and the fixed ones in 12, the U2 shear distance in 7,
    /// mass 4, weight 6, P-Delta M2 at I and J in 16, notes 2; and the force acceptance criteria: the direction's flag in 40,
    /// field 41 0 for unsymmetric, its six values in the direction's Acceptance record. I01 showed F1 alone, so another
    /// direction's criteria, symmetric criteria and the U3 shear distance are refused.
    /// </summary>
    public void AddLinearLinkFromRows(string name, string? like, LinearLink s)
    {
        if (s.Status.Length != 6 || s.Status.Any(x => x is < 0 or > 2) || s.Stiff.Length != 21 || s.Damp.Length != 21) throw Refused("a linear link without its six directions and its matrices");
        if (s.Status.All(x => x == 0)) NotProvenInEtabs($"linear link {name} with no direction active");
        if (s.Accept.Any(a => a.Dof != 0 || a.Values.Length != 6)) throw Refused("force acceptance criteria other than F1's six values; ETABS's save (I01) showed F1 alone");
        if (s.Stiff.Concat(s.Damp).Any(x => !double.IsFinite(x)) || s.DJ2 < 0) throw Refused("a linear link value that is not a number");
        var list = like is null && Model.Section(PropertiesSection).Field("Links") is { Kind: Kind.List } none ? none.Items ??= [] : PropertyList("Links", "the link property list");
        var copy = like is null ? FirstSafeLink(list, name) : CopyNamed(list, name, like, "link property", "LinkProperty", 8);
        var f = copy.Items!;
        if (f[3].Number != 1) throw Refused($"a link like {like}, which is not linear");
        if (f[12].Items!.Any(x => x.Number != 0)) throw Refused($"a link like {like}, which has fixed directions");
        var accept = copy.Field("Acceptance")?.Items;
        if (f[13].Items is not { Count: 21 } || f[14].Items is not { Count: 21 } || f[16].Items is not { Count: 4 } || f[40].Items is not { Count: 6 } flags || flags.Any(x => x.Number != 0)
            || accept is not { Count: 6 } || accept.Any(a => a.Items is not { Count: 6 }))
            throw NoTemplate("a linear link of the proven format (I01), without acceptance criteria");
        SetSpringFactors(f, s.Common);
        foreach (var k in new[] { 9, 10, 11 }) foreach (var x in f[k].Items!) SetDouble(x, 0);
        foreach (var x in f[18].Items!) x.Number = 0;
        for (var d = 0; d < 6; d++) { f[17].Items![d].Number = s.Status[d] > 0 ? 1 : 0; f[12].Items![d].Number = s.Status[d] == 2 ? 1 : 0; }
        for (var k = 0; k < 21; k++) { SetDouble(f[13].Items![k], s.Stiff[k]); SetDouble(f[14].Items![k], s.Damp[k]); }
        SetText(f[2], s.Common.Notes);
        SetDouble(f[4], s.Common.Mass);
        SetDouble(f[6], s.Common.Weight);
        SetDouble(f[7], s.DJ2);
        SetDouble(f[16].Items![0], s.Common.PDM2I);
        SetDouble(f[16].Items![1], s.Common.PDM2J);
        SetDouble(f[16].Items![2], s.Common.PDM3I);
        SetDouble(f[16].Items![3], s.Common.PDM3J);
        foreach (var (dof, values) in s.Accept)
        {
            flags[dof].Number = 1;
            for (var v = 0; v < 6; v++) SetDouble(accept[dof].Items![v], values[v]);
        }
        if (s.Accept.Count > 0) f[41].Number = 0;
        f[LinkColour].Number = BatchHLinkColour;
        list.Add(copy);
        Changed();
    }

    /// <summary>The program's own Link1, for a SAFE file that has no link property: SAFE 20.1's example and Model-A 061520
    /// (SAFE 22.7) both hold it, alike but for the values the rows give (2026-12-23).</summary>
    Value FirstSafeLink(List<Value> list, string name)
    {
        if (!IsSafe20 && !IsSafe227) throw NoTemplate("a linear link");
        if (list.Any(p => p.Field("Name")?.Text == name)) throw Refused($"a second link property named {name}");
        var first = BlankFiles.For(ProgramOptions.Safe) is { } bytes ? ProgramModel.Open(ProgramFile.Read(bytes)).Section(PropertiesSection).Field("Links")?.Items?.FirstOrDefault(p => Is(p, "LinkProperty", 8) && p.Items![3].Number == 1) : null;
        var copy = Fresh(first ?? throw NoTemplate("a linear link"));
        SetText(copy.Field("Name")!, name);
        return copy;
    }

    /// <summary>The length for line springs and area for area springs (Factors For Line and Area Springs) in fields 34 and
    /// 35, in the file's own units: I01 (kN-m run copy) holds 1 and 1, the 00-base sample (mm) 1000 and 1000000, so the
    /// record keeps the model's present units, as the reader gives them back (EdbSave.Links). A link whose rows leave
    /// them out keeps the copied link's. Before 2026-12-06 any other value was refused, which refused every link of the
    /// form on a model in mm (every-command test on 00-base).</summary>
    static void SetSpringFactors(List<Value> f, LinkCommon c)
    {
        foreach (var (k, v, what) in new[] { (34, c.DefLength, "length for line springs"), (35, c.DefArea, "area for area springs") })
        {
            if (double.IsNaN(v)) continue;
            if (!double.IsFinite(v) || v <= 0) throw Refused($"a {what} of {N(v)}; it must be more than 0");
            SetDouble(f[k], v);
        }
    }

    static bool Same(double a, double b) => Math.Abs(a - b) <= 1e-9 * Math.Max(1, Math.Abs(b));
}
