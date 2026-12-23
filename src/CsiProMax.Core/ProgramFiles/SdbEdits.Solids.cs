using System.Globalization;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// SAP2000 solids (Draw > Draw Solid, Assign > Solid > Edge Constraints, Edit > Delete) written into the .SDB as SAP2000
/// 26.3 wrote them (sap-kinds-am S01 to S06 on the pile model P01, Ahmed's PC, 2026-12-06; Ahmed asked for every Engine
/// solid tool to save into the .SDB):
/// <list type="bullet">
/// <item>S01: PropSolid.SetProp("SOLID1", 35/45, 0, 0, 0, True) on a model whose only solid property is Solid1 renames
/// that one in place (SAP2000's names ignore case): name, GUID emptied, colour Green (65280).</item>
/// <item>S02: a solid at eight joints added on their own (PointObj.AddCartesian, then SolidObj.AddByPoint): one
/// S_SOLIDOBJECTS@3 record in the list right after the areas, its joints' places, its property's place, eight joint
/// volumes and its centre; each joint lists it as object kind 6. A joint added on its own keeps -1 in field 16.</item>
/// <item>S03: a solid by coordinates whose bottom is area 62's joints (138, 154, 156, 155) and whose top is four new
/// joints (made with it: field 16 0); S04: a second one on its top face, sharing four joints.</item>
/// <item>S05: SolidObj.SetEdgeConstraint(1, True): the whole number after the raw block is -1 (0 when off).</item>
/// <item>S06: SolidObj.Delete(1), the only solid: the list is empty again, the joints no longer list it, and the four
/// joints made with it go (as an area's do).</item>
/// </list>
/// The record of a new solid is a copy of S02's own record (below), with
/// the name, GUID, joints, property, joint volumes and centre set. No other list changed in the saves (no group, no
/// constraint). Deleting a solid that is not the last one is refused: no save showed the places after it moving.
/// </summary>
public sealed partial class SdbEdits
{
    // A joint's connected object kind for a solid (S02, S03: field 35 holds 6).
    const int SolidObject = 6;

    /// <summary>Solid 1 of sap-kinds-am S02 (SAP2000 26.3, 2026-12-06) byte for byte: a solid of SOLID1 at joints 7293 to
    /// 7300 of the pile model, a 1 m box at (100, 100, 0).</summary>
    const string SolidRecordS02 = "010E535F534F4C49444F424A454354530300000001312466663065363437312D366664322D346436382D623937312D35636536346661643539336301080000007D1C00007E1C00007F1C0000801C0000811C0000821C0000831C0000841C000001000000010000000108000000020000000000C03F010000000000C03F010000000000C03F010000000000C03F010000000000C03F010000000000C03F010000000000C03F010000000000C03F0103000000FFFFFFFFFF1F5940FFFFFFFFFF1F5940000000000000E03F000000000000000000000000000000000000000000000000000000001F00000001155459566563746F7253706563696669636174696F6E0100000001000000010000000300000001000000000000000000000000000000000000000000000000000000000000000000F03F01155459566563746F7253706563696669636174696F6E01000000010000000100000001000000020000000000000000000000000000000000F03F00000000000000000000000000000000010300000003000000000000000000F03F000000000000000000000000000000000000000000000000000000000000F03F000000000000000000000000000000000000000000000000000000000000F03F010300000003000000000000000000F03F000000000000000000000000000000000000000000000000000000000000F03F000000000000000000000000000000000000000000000000000000000000F03F0100010A00000001010101010101010101010A00000001010101010101010101010B000000060000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000101000000000000000000000000000000000000000000000000000000000000";

    /// <summary>Adds a solid property or, when the model has one of the same name in another case, sets that one, as
    /// PropSolid.SetProp(name, material, 0, 0, 0, True) does (S01: Solid1 became SOLID1 of 35/45, its GUID empty and the
    /// colour given). A new one is a copy of the model's first solid property.</summary>
    /// <param name="angles">Its three material angles, null to leave them; no save shows them or the modes changed (Ahmed 2026-12-23: try what has no save).</param>
    /// <param name="incompatible">Whether it has incompatible bending modes, null to leave it.</param>
    public void SetSolidProperty(string name, string material, long color, double[]? angles = null, bool? incompatible = null)
    {
        Unlocked();
        var list = List("SolidProperties");
        var mat = List("Materials").FindIndex(m => m.Field("Name")?.Text == material);
        if (mat < 0) throw new InvalidDataException($"The model has no material {material}.");
        var sp = list.FirstOrDefault(x => x.Field("Name")?.Text.Equals(name, StringComparison.OrdinalIgnoreCase) == true);
        if (sp is null)
        {
            var template = list.FirstOrDefault() ?? throw NoTemplate("a solid property");
            if (!Is(template, "SOLIDPROPERTYARRAY", 1) || template.Items![1].Kind != Kind.Text) throw Refused("a solid property record of a shape not seen");
            sp = Clone(template);
            list.Add(sp);
            Recount("SolidProperties");
        }
        if (!Is(sp, "SOLIDPROPERTYARRAY", 1) || sp.Items![1].Kind != Kind.Text) throw Refused("a solid property record of a shape not seen");
        if (angles is not null && sp.Field("MaterialAngles")?.Items is var had && !Enumerable.Range(0, 3).All(k => (had is { Count: 3 } ? had[k].Double : 0) == angles[k]))
        {
            if (had is not { Count: 3 }) throw NoTemplate("a solid property's three material angles");
            for (var k = 0; k < 3; k++) SetDouble(had[k], angles[k]);
        }
        if (incompatible is { } on && on != (sp.Field("NoIncompatible")!.Number == 0))
        {
            // 1 without them (NP3b, 2026-12-23). The byte near the end is 1 either way: SAP2000 drops a property that has 0 there.
            sp.Field("NoIncompatible")!.Number = on ? 0 : 1;
        }
        SetText(sp.Field("Name")!, name);
        SetText(sp.Items[1], "");
        sp.Field("Material")!.Number = mat + 1;
        sp.Field("Color")!.Number = color;
    }

    /// <summary>Adds a solid on eight joints the model has (SAP2000's order: the bottom four, then the top four), with a
    /// solid property by name, as SolidObj.AddByPoint and AddByCoord do (S02, S03, S04): the next number name.</summary>
    /// <returns>The solid's name.</returns>
    public string AddSolid(IReadOnlyList<string> joints, string property, string? name = null)
    {
        Unlocked();
        if (joints.Count != 8) throw new ArgumentException("A solid has eight joints.");
        var points = List("Points");
        var corners = joints.Select(n => Find(points, JName, n, "joint", "S_POINTOBJECTS", 3)).ToList();
        if (corners.Distinct().Count() != 8) throw new ArgumentException("A solid names a joint twice.");
        var prop = List("SolidProperties").FindIndex(x => x.Field("Name")?.Text == property);
        if (prop < 0) throw new InvalidDataException($"The model has no solid property {property}.");
        var list = List("Solids", create: true);
        name ??= NextNumber(list, 0);
        Unique(list, 0, name, "solid");
        // Always S02's record: a solid the model has may differ from a new one in its edge constraint and display flags.
        var solid = Model.Layouts.ReadRecord(Convert.FromHexString(SolidRecordS02), Model.Version);
        if (!Is(solid, "S_SOLIDOBJECTS", 3)) throw NoTemplate("a solid");
        SetText(solid.Field("Guid")!, Guid.NewGuid().ToString("D"));
        SetText(solid.Field("Name")!, name);
        SetIntList(solid.Field("Joints")!, corners.Select(c => (long)(points.IndexOf(c) + 1)).ToArray());
        solid.Field("Property")!.Number = prop + 1;
        var q = corners.Select(c => new[] { c.Items![JX].Double, c.Items[JY].Double, c.Items[JZ].Double }).ToArray();
        var (volumes, centre) = SolidGeometry(q);
        SetDoubles(solid.Field("Weights")!, volumes);
        SetDoubles(solid.Field("Centre")!, centre);
        solid.Field("EdgeConstraint")!.Number = 0;
        list.Add(solid);
        Recount("Solids");
        foreach (var c in corners) { Connect(c, SolidObject, list.Count); NewObject(c, JFlags, JFlags2); }
        return name;
    }

    /// <summary>Each joint's share of a solid's volume (2 x 2 x 2 Gauss points over the eight-joint brick, coordinates from
    /// its first joint) and its centre (the joints weighted by those shares, which gives SAP2000's centre to the bit from
    /// SAP2000's own shares on S02 and S03). The shares come within two units in the last place of SAP2000's (S02, S03).</summary>
    public static (double[] Volumes, double[] Centre) SolidGeometry(double[][] q)
    {
        int[][] s = [[-1, -1, -1], [1, -1, -1], [-1, 1, -1], [1, 1, -1], [-1, -1, 1], [1, -1, 1], [-1, 1, 1], [1, 1, 1]];
        var x = q.Select(p => new[] { p[0] - q[0][0], p[1] - q[0][1], p[2] - q[0][2] }).ToArray();
        var g = 1 / Math.Sqrt(3);
        var w = new double[8];
        foreach (var a in new[] { -g, g })
            foreach (var b in new[] { -g, g })
                foreach (var c in new[] { -g, g })
                {
                    double H(int sg, double t) => (1 + sg * t) / 2;
                    var j = new double[3, 3];
                    var n = new double[8];
                    for (var i = 0; i < 8; i++)
                    {
                        var (hx, hy, hz) = (H(s[i][0], a), H(s[i][1], b), H(s[i][2], c));
                        n[i] = hx * hy * hz;
                        var d = new[] { s[i][0] / 2.0 * hy * hz, s[i][1] / 2.0 * hx * hz, s[i][2] / 2.0 * hx * hy };
                        for (var r = 0; r < 3; r++) for (var k = 0; k < 3; k++) j[r, k] += d[r] * x[i][k];
                    }
                    var det = j[0, 0] * (j[1, 1] * j[2, 2] - j[1, 2] * j[2, 1]) - j[0, 1] * (j[1, 0] * j[2, 2] - j[1, 2] * j[2, 0]) + j[0, 2] * (j[1, 0] * j[2, 1] - j[1, 1] * j[2, 0]);
                    // Corners in another order than SAP2000's (switch_solid_faces, Add Solids between Areas) turn the brick inside out.
                    det = Math.Abs(det);
                    for (var i = 0; i < 8; i++) w[i] += n[i] * det;
                }
        if (w.Any(v => !(v > 0))) throw Refused("a solid with no volume (its eight corners on one plane or line); SAP2000's joint volumes and centre of such a solid were not in the saves");
        var centre = new double[3];
        for (var k = 0; k < 3; k++)
        {
            double sum = 0, total = 0;
            for (var i = 0; i < 8; i++) { sum += w[i] * q[i][k]; total += w[i]; }
            centre[k] = sum / total;
        }
        return (w, centre);
    }

    /// <summary>Gives a solid the model has another solid property, as SolidObj.SetProperty does (P20b, SAP2000 26.3,
    /// 2026-12-16: P19b with solid CPM-S1 set from CPM-SOL to CPM-SOL2; only the solid's property number changed).</summary>
    public void SetSolidPropertyOf(string solid, string property)
    {
        Unlocked();
        var s = Find(List("Solids"), 0, solid, "solid", "S_SOLIDOBJECTS", 3);
        var prop = List("SolidProperties").FindIndex(x => x.Field("Name")?.Text == property);
        if (prop < 0) throw new InvalidDataException($"The model has no solid property {property}.");
        s.Field("Property")!.Number = prop + 1;
    }

    /// <summary>Turns a solid's edge constraint on or off, as SolidObj.SetEdgeConstraint does (S05: -1 on).</summary>
    public void SetSolidEdgeConstraint(string solid, bool on)
    {
        Unlocked();
        var s = Find(List("Solids"), 0, solid, "solid", "S_SOLIDOBJECTS", 3);
        s.Field("EdgeConstraint")!.Number = on ? -1 : 0;
    }

    /// <summary>Deletes a solid, as SolidObj.Delete does (S06, the last; X8d, 2026-12-22: the second of three): its joints no longer
    /// list it, a joint made with it and left with nothing connected goes too, and the later solids' places in their joints and
    /// springs move down one.</summary>
    public void DeleteSolid(string name)
    {
        Unlocked();
        var points = List("Points");
        var solids = List("Solids");
        var s = Find(solids, 0, name, "solid", "S_SOLIDOBJECTS", 3);
        var place = solids.IndexOf(s) + 1;
        // A group keeps its solids by place in a list no save has shown.
        if ((root.Field("Groups")?.Items ?? []).Where(g => g.Items is { Count: > 28 }).FirstOrDefault(g => g.Items!.Skip(22).Take(7).Any(k => k.Items is [_, { Items: { Count: > 0 } held }] && (place < solids.Count || held.Exists(v => v.Number == place)))) is { } group)
            throw Refused($"deleting solid {name} while group {group.Field("Name")?.Text} has objects of a kind no save shows in a group");
        StagedObjectGoes(5, place, $"solid {name}");
        if ((root.Field("SolidSprings")?.Items ?? []).Any(r => r.Field("Solid")?.Number == place)) SetSolidSprings(name, []);
        var joints = (s.Field("Joints")!.Items ?? throw NoTemplate("a solid's joints")).Select(j => j.Number).Distinct().ToList();
        var orphans = joints.Where(j => Item(points, (int)j, "joint").Items![JTypes].Items?.Count == 1
            && Item(points, (int)j, "joint").Items![JFree].Number == 0
            && !(root.Field("JointForceLoads")?.Items ?? []).Any(r => r.Field("Point")?.Number == j)).ToList();
        foreach (var j in joints) Disconnect(Item(points, (int)j, "joint"), SolidObject, place);
        solids.RemoveAt(place - 1);
        foreach (var p in points)
            for (var k = 0; k < (p.Items![JTypes].Items?.Count ?? 0); k++)
                if (p.Items[JTypes].Items![k].Number == SolidObject && p.Items[JObjects].Items![k].Number > place) p.Items[JObjects].Items![k].Number--;
        foreach (var r in root.Field("SolidSprings")?.Items ?? []) if (r.Field("Solid") is { } at && at.Number > place) at.Number--;
        var list = root.Field("Solids")!;
        if (solids.Count == 0) { list.Items = null; list.Rows = list.Columns = 0; }
        else Recount("Solids");
        foreach (var j in orphans.OrderDescending()) RemoveJoint((int)j);
    }

    /// <summary>A solid's corners given in another order, as Assign > Solid > Switch Faces leaves them (P22c and P22d,
    /// pc-captures/sap-forms/P22, SAP2000 26.3, 2026-12-17: faces 1 and 3 of CPM-S1 switched, its joints 7293 to 7300
    /// became 7296 7295 7294 7293 7300 7299 7298 7297; only the joint list changed). P24b (2026-12-17, all 15 face pairs)
    /// shows the joints' volume weights and the centre kept byte for byte as they were, in their old places, so they are
    /// not touched. Other joints than the solid's own are refused: no save showed that.</summary>
    public void SetSolidJoints(string solid, IReadOnlyList<string> joints)
    {
        Unlocked();
        if (joints.Count != 8) throw new ArgumentException("A solid has eight joints.");
        var s = Find(List("Solids"), 0, solid, "solid", "S_SOLIDOBJECTS", 3);
        var points = List("Points");
        var corners = joints.Select(n => Find(points, JName, n, "joint", "S_POINTOBJECTS", 3)).ToList();
        var places = corners.Select(c => (long)(points.IndexOf(c) + 1)).ToArray();
        var had = (s.Field("Joints")!.Items ?? throw NoTemplate("a solid's joints")).Select(j => j.Number).Order().ToList();
        if (!places.Order().SequenceEqual(had))
        {
            // Other joints: listed and measured as a new solid's (AddSolid); no save moved one (single changes test, 2026-12-23).
            if (places.Distinct().Count() != 8) throw new ArgumentException($"Solid {solid} names a joint twice.");
            var number = List("Solids").IndexOf(s) + 1;
            var (volumes, centre) = SolidGeometry(corners.Select(c => new[] { c.Items![JX].Double, c.Items[JY].Double, c.Items[JZ].Double }).ToArray());
            foreach (var j in had.Distinct().Where(j => !places.Contains(j))) Disconnect(Item(points, (int)j, "joint"), SolidObject, number);
            foreach (var c in corners.Where(c => !had.Contains(points.IndexOf(c) + 1))) { Connect(c, SolidObject, number); NewObject(c, JFlags, JFlags2); }
            SetIntList(s.Field("Joints")!, places);
            SetDoubles(s.Field("Weights")!, volumes);
            SetDoubles(s.Field("Centre")!, centre);
            NotProven($"solid {solid} moved onto other joints");
            return;
        }
        SetIntList(s.Field("Joints")!, places);
        // P24b (2026-12-17): after Switch Faces SAP2000 saves the first entry of the solid's last flag list as 0 (1 on a
        // solid just made by the API or a table, as in P24a).
        if (s.Items![16].Items is { Count: > 0 } flags && flags[0].Kind is Kind.Int32 or Kind.Int16 or Kind.Byte) flags[0].Number = 0;
    }

    /// <summary>P22b's surface spring record byte for byte (pc-captures/sap-forms/P22, SAP2000 26.3, 2026-12-17): solid 1,
    /// simple, 1000, face 1, normal to face, outward.</summary>
    const string SolidSpringP22b = "0109545953537072696E6701000000010100000001000000010000000000000000408F400300000001000000020000000100000001FFFFFFFF000000000000F03F000000000000000000000000000000000000000000000000";

    /// <summary>Sets a solid's surface springs, as Assign > Solid > Surface Springs does (P22b, SAP2000 26.3, 2026-12-17:
    /// one TYSSpring record per spring in the list after the area modifiers, by the solid's place). Only what P22b shows
    /// is written: a simple spring, tension and compression, normal to its face, outward, with its stiffness and face;
    /// the save layer refuses any other kind. An empty list takes the solid's springs off.</summary>
    public void SetSolidSprings(string solid, IReadOnlyList<(double Stiffness, int Face)> springs)
    {
        Unlocked();
        var solids = List("Solids");
        var s = Find(solids, 0, solid, "solid", "S_SOLIDOBJECTS", 3);
        var place = solids.IndexOf(s) + 1;
        if (springs.Any(x => x.Face is < 1 or > 6)) throw new ArgumentException("A solid has faces 1 to 6.");
        var list = List("SolidSprings", create: true);
        list.RemoveAll(r => r.Field("Solid")?.Number == place);
        var at = list.FindIndex(r => r.Field("Solid")?.Number > place);
        if (at < 0) at = list.Count;
        foreach (var (stiffness, face) in springs)
        {
            var r = Model.Layouts.ReadRecord(Convert.FromHexString(SolidSpringP22b), Model.Version);
            if (!Is(r, "TYSSpring", 1)) throw NoTemplate("a solid spring");
            r.Field("Solid")!.Number = place;
            SetDouble(r.Field("Stiffness")!, stiffness);
            r.Field("Face")!.Number = face;
            list.Insert(at++, r);
        }
        var field = root.Field("SolidSprings")!;
        if (list.Count == 0) { field.Items = null; field.Rows = field.Columns = 0; }
        else Recount("SolidSprings");
    }

    /// <summary>The solids' names in the model, in their places.</summary>
    public IReadOnlyList<string> SolidNames => (root.Field("Solids")?.Items ?? []).Select(s => s.Field("Name")?.Text ?? "").ToList();
}
