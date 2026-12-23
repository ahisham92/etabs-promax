namespace CsiProMax.ProgramFiles;

/// <summary>Frequency dependent link properties (Define > Section Properties > Frequency Dependent Links), learnt from
/// one SAP2000 26.3 save: P1 (pc-captures/tonight, 2026-12-14), where CPM-FD1 was made in the window with its defaults
/// and only a colour, magenta. Its record (NLLINKFDPROPARRAY@1) sits in the list right after the link properties, 0 in
/// every file without one. Only that default record is written: frequency points (table "02 - Details") have no save yet,
/// so a link with any of them is refused by name.</summary>
public sealed partial class SdbEdits
{
    /// <summary>A frequency point of one direction of a link: its frequency, stiffness and damping.</summary>
    public readonly record struct FdPoint(double Frequency, double K, double C, string Dof = "U1");

    /// <summary>The first six of a link's 21 terms, and of its 21 flags: V4 (2026-12-22) saved U2 at the second place and R3 at
    /// the sixth. The other 15 are the terms between two directions, by columns of the 6x6 upper triangle: Y3b (2026-12-23) saved
    /// U1R2, SAP2000's own word for it, at the thirteenth.</summary>
    public static readonly string[] FdDofs = ["U1", "U2", "U3", "R1", "R2", "R3",
        "U1U2", "U1U3", "U2U3", "U1R1", "U2R1", "U3R1", "U1R2", "U2R2", "U3R2", "R1R2", "U1R3", "U2R3", "U3R3", "R1R3", "R2R3"];

    /// <summary>The start of a term's stiffness and damping fields in SAP2000's table: Trans, Rot (V4), and TransRot between a translation and a rotation (Y3b).</summary>
    public static string FdField(string dof) => !dof.Contains('R') ? "Trans" : !dof.Contains('U') ? "Rot" : "TransRot";

    /// <summary>The frequency points of a link as S14c and V4 saved them (SAP2000 26.3, 2026-12-22), direction by direction, an empty list for P1's default
    /// link, or null when its record says anything else.</summary>
    public static List<FdPoint>? FdPoints(Value link)
    {
        if (IsDefaultFdLink(link)) return [];
        if (link.Class != "NLLINKFDPROPARRAY" || link.Format != 1 || link.Field("Terms")?.Items is not { Count: 21 } terms) return null;
        List<FdPoint> points = [];
        for (var k = 0; k < FdDofs.Length; k++)
        {
            if (terms[k].Items is not { Count: 4 } t) return null;
            var n = (int)t[0].Number;
            if (n == 0) continue;
            var lists = t.Skip(1).Select(l => l.Items?.Select(v => v.Double).ToList() ?? []).ToList();
            if (n < 1 || lists.Any(l => l.Count != n)) return null;
            points.AddRange(Enumerable.Range(0, n).Select(i => new FdPoint(lists[0][i], lists[1][i], lists[2][i], FdDofs[k])));
        }
        return points.Count > 0 && Same(link, points) ? points : null;
    }

    /// <summary>P1's CPM-FD1 after its colour: a list of 21 blocks (the 6x6 upper triangle by rows), the first with a 0
    /// and one point of zeros in each of its three lists, the other 20 with a 0 and three empty lists; then 21 bytes of
    /// 0 and one more 0. The colour follows, then a last byte, 1.</summary>
    static byte[] FdLinkRecord(string name, string guid, string notes, long color, IReadOnlyList<FdPoint>? points = null)
    {
        using var s = new MemoryStream();
        using var w = new BinaryWriter(s);
        void Text(string t) => w.Write(t); // 7-bit length then the text, as .NET writes it and the file holds it
        void Class(string c) { w.Write((byte)1); Text(c); w.Write(1); }
        Class("NLLINKFDPROPARRAY");
        Text(name); Text(guid); Text(notes);
        w.Write((byte)1); w.Write(21);
        for (var i = 0; i < 21; i++)
        {
            Class("FDPROPARRAY");
            if (points is { Count: > 0 })
            {
                // S14c and V4: the term of a direction with points counts them and holds their frequencies, stiffnesses and
                // dampings; every other term counts 0 and holds one 0 in each list.
                var mine = points.Where(p => p.Dof == FdDofs[i]).ToList();
                w.Write(mine.Count);
                foreach (var list in mine.Count == 0 ? [[0.0], [0.0], [0.0]] : new double[][] { [.. mine.Select(p => p.Frequency)], [.. mine.Select(p => p.K)], [.. mine.Select(p => p.C)] })
                {
                    w.Write((byte)1); w.Write(list.Length);
                    foreach (var v in list) w.Write(v);
                }
                continue;
            }
            w.Write(0);
            for (var l = 0; l < 3; l++)
            {
                if (i == 0) { w.Write((byte)1); w.Write(1); w.Write(0.0); }
                else w.Write((byte)0);
            }
        }
        w.Write((byte)1); w.Write(21);
        // 21 flags: which directions have points (S14c U1, V4 U2 and R3, Y3b U1R2).
        for (var i = 0; i < 21; i++) w.Write((byte)(points is not null && points.Any(p => p.Dof == FdDofs[i]) ? 1 : 0));
        w.Write((byte)0);
        w.Write((int)color);
        w.Write((byte)1);
        w.Flush();
        return s.ToArray();
    }

    List<Value> FdLinks(string what, bool create)
    {
        if (root.Field("FDLinkProperties") is null)
            throw Refused($"{what}: only a SAP2000 26 file was saved with a frequency dependent link (P1); this file's version has no such list known");
        return List("FDLinkProperties", create);
    }

    /// <summary>True for a frequency dependent link that is, but for its name, GUID, notes and colour, P1's CPM-FD1: the
    /// window's defaults, with no frequency points.</summary>
    public static bool IsDefaultFdLink(Value link)
    {
        return link.Class == "NLLINKFDPROPARRAY" && link.Format == 1 && Same(link, null);
    }

    static bool Same(Value link, IReadOnlyList<FdPoint>? points)
    {
        var mine = FdLinkRecord(link.Field("Name")!.Text, link.Field("Guid")!.Text, link.Field("Notes")!.Text, link.Field("Color")!.Number, points);
        using var s = new MemoryStream();
        RecordReader.Write(link, s);
        return s.ToArray().AsSpan().SequenceEqual(mine);
    }

    /// <summary>Adds a frequency dependent link property with SAP2000's defaults (P1's CPM-FD1) at the end of the list.</summary>
    public void AddFdLink(string name, long color, string guid = "", string notes = "", IReadOnlyList<FdPoint>? points = null)
    {
        Unlocked();
        var list = FdLinks($"frequency dependent link property {name}", create: true);
        if (list.Any(l => l.Field("Name")?.Text.Equals(name, StringComparison.OrdinalIgnoreCase) == true))
            throw new InvalidDataException($"The model already has a frequency dependent link property {name}.");
        list.Add(Model.Layouts.ReadRecord(FdLinkRecord(name, guid, notes, color, points), Model.Version));
        Recount("FDLinkProperties");
    }

    /// <summary>Gives a frequency dependent link other points, colour, GUID and notes: the record SAP2000 makes with them (S14c).</summary>
    public void SetFdLink(string name, long color, string guid, string notes, IReadOnlyList<FdPoint> points)
    {
        Unlocked();
        var list = FdLinks($"frequency dependent link property {name}", create: false);
        var p = list.FindIndex(l => l.Field("Name")?.Text == name);
        if (p < 0) throw new InvalidDataException($"The file has no frequency dependent link property {name}.");
        if (FdPoints(list[p]) is null) throw Refused($"a change to frequency dependent link property {name}, whose record is of a form no save shows");
        list[p] = Model.Layouts.ReadRecord(FdLinkRecord(name, guid, notes, color, points), Model.Version);
    }

    /// <summary>Takes out a frequency dependent link property. Link objects name one by place (X4c), and a later
    /// place moves down one, as for a link property (X4b, 2026-12-22); one a link has is refused. With none left the list is written
    /// as none (0), as every file without one has it.</summary>
    public void DeleteFdLink(string name)
    {
        Unlocked();
        var list = FdLinks($"deleting frequency dependent link property {name}", create: false);
        var p = list.FindIndex(l => l.Field("Name")?.Text == name);
        if (p < 0) throw new InvalidDataException($"The file has no frequency dependent link property {name}.");
        LinkPropertyGoes(4, p + 1, $"frequency dependent link property {name}");
        list.RemoveAt(p);
        if (list.Count == 0) { root.Field("FDLinkProperties")!.Items = null; root.Field("FDLinkProperties")!.Columns = 0; }
        else Recount("FDLinkProperties");
    }
}
