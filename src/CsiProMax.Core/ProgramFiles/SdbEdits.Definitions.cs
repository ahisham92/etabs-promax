using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Definitions the Engine's buttons change in a SAP2000 26.3 .SDB besides objects and loads: the mass source changed in
/// place and grid lines (Ahmed 2026-12-05: every Engine button saves into the .SDB, with no refusal and no .s2k).
/// </summary>
public sealed partial class SdbEdits
{
    /// <summary>Changes a mass source in place, as SourceMass.SetMassSource does with a name the model has: the same fields
    /// x032 showed for a new one (Elements, Masses, Loads, NumLoads, the pattern places and factors). With
    /// <paramref name="makeDefault"/> it becomes the default and takes the old default's place in every load case.</summary>
    public void SetMassSource(string name, bool elements, bool masses, IReadOnlyList<(string Pattern, double Factor)> loads, bool makeDefault)
    {
        Unlocked();
        var sources = List("MassSources");
        var at = sources.FindIndex(m => m.Field("Name")?.Text == name);
        if (at < 0) throw new InvalidDataException($"The model has no mass source {name}.");
        var m = sources[at];
        var patterns = List("LoadPatterns");
        m.Field("Elements")!.Number = elements ? 1 : 0;
        m.Field("Masses")!.Number = masses ? 1 : 0;
        m.Field("Loads")!.Number = loads.Count > 0 ? 1 : 0;
        m.Field("NumLoads")!.Number = loads.Count;
        var places = loads.Select(l =>
        {
            var p = patterns.FindIndex(x => x.Field("Name")?.Text == l.Pattern);
            return p >= 0 ? (long)p + 1 : throw new InvalidDataException($"The model has no load pattern {l.Pattern}.");
        }).ToList();
        var pl = m.Field("LoadPatterns")!;
        var sf = m.Field("ScaleFactors")!;
        if (loads.Count == 0) { pl.Items = null; sf.Items = null; pl.Rows = pl.Columns = sf.Rows = sf.Columns = 0; }
        else
        {
            pl.Items = places.Select(n => new Value { Kind = Kind.Int32, Number = n }).ToList();
            sf.Items = loads.Select(l => { var v = new Value { Kind = Kind.Double }; SetDouble(v, l.Factor); return v; }).ToList();
            Count(pl);
            Count(sf);
        }
        if (!makeDefault || m.Field("IsDefault")!.Number == 1) return;
        var oldDefault = sources.FindIndex(x => x.Field("IsDefault")?.Number == 1) + 1;
        if (oldDefault > 0) sources[oldDefault - 1].Field("IsDefault")!.Number = 0;
        m.Field("IsDefault")!.Number = 1;
        foreach (var c in List("LoadCases"))
            if (c.Items?[7] is { } used && used.Number == oldDefault) used.Number = at + 1;
    }

    /// <summary>Adds a grid line to a coordinate system the model has: a copy of the system's last line on that axis with
    /// its label, coordinate, line type (field 11), colour, shown flag (field 19) and bubble end (field 16, byte 15) set,
    /// as SdbModel reads them (sap-vars v131). The lines keep coordinate order; a line after the last one goes at the end.</summary>
    public void AddGridLine(string system, string axis, string id, double coordinate, bool primary, long color, bool visible, bool? bubbleAtStart)
    {
        var cs = List("CoordSystems").FirstOrDefault(c => c.Field("Name")?.Text.Equals(system, StringComparison.OrdinalIgnoreCase) == true)
            ?? throw new InvalidDataException($"The model has no coordinate system {system}.");
        var listName = axis.ToUpperInvariant() switch { "X" => "XGrids", "Y" => "YGrids", "Z" => "ZGrids", _ => throw new ArgumentException($"A grid line runs in X, Y or Z, not {axis}.") };
        var holder = cs.Field(listName)!;
        var lines = holder.Items ?? throw NoTemplate($"a {axis} grid line in {system}");
        var template = lines.LastOrDefault(g => Is(g, "S_GUIDE", 2)) ?? throw NoTemplate($"a {axis} grid line in {system}");
        if (lines.Any(g => g.Class is not null && g.Field("Coordinate")!.Double == coordinate && g.Field("GridID")!.Text == id))
            throw new InvalidDataException($"{system} already has grid line {id} at {N(coordinate)}.");
        var place = lines.FindIndex(g => g.Class is not null && g.Field("Coordinate")!.Double > coordinate);
        if (place >= 0) throw Refused($"a grid line before another one ({id} at {N(coordinate)}); where SAP2000 puts it was not in the saves yet");
        var g = Clone(template);
        SetText(g.Field("GridID")!, id);
        SetDouble(g.Field("Coordinate")!, coordinate);
        g.Items![11].Number = primary ? 1 : 2;
        g.Field("Color")!.Number = color;
        g.Items[19].Number = visible ? 1 : 0;
        if (bubbleAtStart is { } start)
        {
            g.Items[16].Number = start ? 1 : 2;
            g.Items[15].Number = start ? 1 : 0;
        }
        lines.Add(g);
        Count(holder);
    }

    /// <summary>Adds a linear link property, as PropLink.SetLinear does (sap-writer-z z004: BTN LINK, U1 1000; z005: BTN LINK3,
    /// U1 to U3 stiffness 1000, 2000, 3000 and damping 10, 20, 30). The record is NLLINKPROPARRAY@5: a copy of the model's
    /// last linear link, or SAP2000's own z004 record when the model has none, with the name, the 6x6 stiffness and damping
    /// upper triangles (by rows: U1 at 0, U2 at 2, U3 at 5, R1 at 9, R2 at 14, R3 at 20), the DOFs used and the colour
    /// set. Fixed DOFs were not in the saves and are refused by name.</summary>
    public void AddLinearLink(string name, bool[] dofs, bool[] fixedDofs, double[] stiffness, double[] damping, long color)
    {
        if (fixedDofs.Any(f => f)) throw Refused($"link property {name} with a fixed DOF; only DOFs with stiffness were in the saves");
        Unlocked();
        var list = List("LinkProperties", create: true);
        if (list.Any(l => l.Field("Name")?.Text.Equals(name, StringComparison.OrdinalIgnoreCase) == true))
            throw new InvalidDataException($"The model already has a link property {name}.");
        var template = list.LastOrDefault(l => Is(l, "NLLINKPROPARRAY", 5) && l.Field("Nonlinear")!.Items!.All(n => n.Number == 0)) ?? LinkTemplate();
        var link = Clone(template);
        SetText(link.Field("Name")!, name);
        SetText(link.Field("Guid")!, "");
        SetText(link.Field("Notes")!, "");
        int[] diagonal = [0, 2, 5, 9, 14, 20];
        var k = link.Field("Stiffness")!.Items!; var c = link.Field("Damping")!.Items!;
        foreach (var v in k.Concat(c)) SetDouble(v, 0);
        for (var i = 0; i < 6; i++)
        {
            SetDouble(k[diagonal[i]], dofs[i] ? stiffness[i] : 0);
            SetDouble(c[diagonal[i]], dofs[i] ? damping[i] : 0);
            link.Field("Dofs")!.Items![i].Number = dofs[i] ? 1 : 0;
            link.Field("Fixed")!.Items![i].Number = 0;
            link.Field("Nonlinear")!.Items![i].Number = 0;
        }
        link.Field("Color")!.Number = color;
        list.Add(link);
        Recount("LinkProperties");
    }

    /// <summary>True for a link record whose bytes other than name, stiffness, damping, DOFs used and colour are those of
    /// SAP2000's own new linear link (z004), with no fixed or nonlinear DOF and no coupling.</summary>
    public static bool IsPlainLinearLink(Value link)
    {
        if (!Is(link, "NLLINKPROPARRAY", 5)) return false;
        var t = LinkTemplate();
        foreach (var f in new[] { 3, 6, 10, 12 }) if (!link.Items![f].Bytes.AsSpan().SequenceEqual(t.Items![f].Bytes)) return false;
        if (link.Field("Fixed")!.Items!.Any(v => v.Number != 0) || link.Field("Nonlinear")!.Items!.Any(v => v.Number != 0)) return false;
        int[] diagonal = [0, 2, 5, 9, 14, 20];
        for (var i = 0; i < 21; i++)
            if (!diagonal.Contains(i) && (link.Field("Stiffness")!.Items![i].Double != 0 || link.Field("Damping")!.Items![i].Double != 0)) return false;
        return true;
    }

    /// <summary>SAP2000 26.3's own record of a new linear link (z004), its raw parts given by their non-zero bytes.</summary>
    static Value LinkTemplate()
    {
        static Value Raw((int Size, (int At, string Hex)[] Runs) part)
        {
            var b = new byte[part.Size];
            foreach (var (at, hex) in part.Runs) Convert.FromHexString(hex).CopyTo(b, at);
            return new Value { Kind = Kind.Raw, Bytes = b };
        }
        static Value Text(string name) => new() { Kind = Kind.Text, Name = name, Bytes = [] };
        static Value Doubles(string name, int n) => new() { Kind = Kind.List, Name = name, Rows = 1, Columns = n, Items = Enumerable.Range(0, n).Select(_ => new Value { Kind = Kind.Double, Bytes = new byte[8] }).ToList() };
        static Value Bytes(string name) => new() { Kind = Kind.List, Name = name, Rows = 1, Columns = 6, Items = Enumerable.Range(0, 6).Select(_ => new Value { Kind = Kind.Byte }).ToList() };
        return new Value
        {
            Kind = Kind.Record, Class = "NLLINKPROPARRAY", Format = 5,
            Items = [Text("Name"), Text("Guid"), Text("Notes"), Raw(LinkA), Doubles("Stiffness", 21), Doubles("Damping", 21), Raw(LinkB),
                Bytes("Dofs"), Bytes("Fixed"), Bytes("Nonlinear"), Raw(LinkC), new Value { Kind = Kind.Int32, Name = "Color", Number = 8421504 }, Raw(LinkD)],
        };
    }

    static readonly (int Size, (int At, string Hex)[] Runs) LinkA = (235, [(0, "01"), (12, "0103"), (65, "0106"), (118, "0106"), (171, "0106"), (224, "0106")]);
    static readonly (int Size, (int At, string Hex)[] Runs) LinkB = (282, [(0, "011e"), (59, "f03f"), (67, "f03f"), (75, "f03f"), (83, "f03f"), (91, "f03f"), (99, "f03f"), (245, "0104")]);
    static readonly (int Size, (int At, string Hex)[] Runs) LinkC = (2075, [(18, "01244d6174657269616c50726f706572747948797374657265736973506172616d657465727301"), (66, "2440"), (74, "2440666666666666e63f666666666666e63f"), (100, "012042524248617264656e696e6748797374657265736973506172616d657465727301"), (144, "f03f"), (152, "3940"), (160, "4940"), (176, "f03f"), (184, "3940"), (192, "4940"), (202, "01"), (211, "011d446567726164696e6748797374657265736973506172616d657465727301"), (252, "f03f"), (260, "f03f"), (268, "f03f"), (276, "1440"), (284, "2440"), (300, "f03f"), (308, "f03f"), (316, "f03f"), (324, "1440"), (332, "2440"), (342, "01"), (359, "01244d6174657269616c50726f706572747948797374657265736973506172616d657465727301"), (407, "2440"), (415, "2440666666666666e63f666666666666e63f"), (441, "012042524248617264656e696e6748797374657265736973506172616d657465727301"), (485, "f03f"), (493, "3940"), (501, "4940"), (517, "f03f"), (525, "3940"), (533, "4940"), (543, "01"), (552, "011d446567726164696e6748797374657265736973506172616d657465727301"), (593, "f03f"), (601, "f03f"), (609, "f03f"), (617, "1440"), (625, "2440"), (641, "f03f"), (649, "f03f"), (657, "f03f"), (665, "1440"), (673, "2440"), (683, "01"), (700, "01244d6174657269616c50726f706572747948797374657265736973506172616d657465727301"), (748, "2440"), (756, "2440666666666666e63f666666666666e63f"), (782, "012042524248617264656e696e6748797374657265736973506172616d657465727301"), (826, "f03f"), (834, "3940"), (842, "4940"), (858, "f03f"), (866, "3940"), (874, "4940"), (884, "01"), (893, "011d446567726164696e6748797374657265736973506172616d657465727301"), (934, "f03f"), (942, "f03f"), (950, "f03f"), (958, "1440"), (966, "2440"), (982, "f03f"), (990, "f03f"), (998, "f03f"), (1006, "1440"), (1014, "2440"), (1024, "01"), (1041, "01244d6174657269616c50726f706572747948797374657265736973506172616d657465727301"), (1089, "2440"), (1097, "2440666666666666e63f666666666666e63f"), (1123, "012042524248617264656e696e6748797374657265736973506172616d657465727301"), (1167, "f03f"), (1175, "3940"), (1183, "4940"), (1199, "f03f"), (1207, "3940"), (1215, "4940"), (1225, "01"), (1234, "011d446567726164696e6748797374657265736973506172616d657465727301"), (1275, "f03f"), (1283, "f03f"), (1291, "f03f"), (1299, "1440"), (1307, "2440"), (1323, "f03f"), (1331, "f03f"), (1339, "f03f"), (1347, "1440"), (1355, "2440"), (1365, "01"), (1382, "01244d6174657269616c50726f706572747948797374657265736973506172616d657465727301"), (1430, "2440"), (1438, "2440666666666666e63f666666666666e63f"), (1464, "012042524248617264656e696e6748797374657265736973506172616d657465727301"), (1508, "f03f"), (1516, "3940"), (1524, "4940"), (1540, "f03f"), (1548, "3940"), (1556, "4940"), (1566, "01"), (1575, "011d446567726164696e6748797374657265736973506172616d657465727301"), (1616, "f03f"), (1624, "f03f"), (1632, "f03f"), (1640, "1440"), (1648, "2440"), (1664, "f03f"), (1672, "f03f"), (1680, "f03f"), (1688, "1440"), (1696, "2440"), (1706, "01"), (1723, "01244d6174657269616c50726f706572747948797374657265736973506172616d657465727301"), (1771, "2440"), (1779, "2440666666666666e63f666666666666e63f"), (1805, "012042524248617264656e696e6748797374657265736973506172616d657465727301"), (1849, "f03f"), (1857, "3940"), (1865, "4940"), (1881, "f03f"), (1889, "3940"), (1897, "4940"), (1907, "01"), (1916, "011d446567726164696e6748797374657265736973506172616d657465727301"), (1957, "f03f"), (1965, "f03f"), (1973, "f03f"), (1981, "1440"), (1989, "2440"), (2005, "f03f"), (2013, "f03f"), (2021, "f03f"), (2029, "1440"), (2037, "2440"), (2047, "01"), (2068, "0101")]);
    static readonly (int Size, (int At, string Hex)[] Runs) LinkD = (62, [(0, "01"), (12, "f03f"), (20, "f03f01"), (32, "f03f"), (40, "f03f010000000200000001"), (60, "f03f")]);
}
