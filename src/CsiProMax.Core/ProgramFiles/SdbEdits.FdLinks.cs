namespace CsiProMax.ProgramFiles;

/// <summary>Frequency dependent link properties (Define > Section Properties > Frequency Dependent Links), learnt from
/// one SAP2000 26.3 save: P1 (pc-captures/tonight, 2026-12-14), where CPM-FD1 was made in the window with its defaults
/// and only a colour, magenta. Its record (NLLINKFDPROPARRAY@1) sits in the list right after the link properties, 0 in
/// every file without one. Only that default record is written: frequency points (table "02 - Details") have no save yet,
/// so a link with any of them is refused by name.</summary>
public sealed partial class SdbEdits
{
    /// <summary>P1's CPM-FD1 after its colour: a list of 21 blocks (the 6x6 upper triangle by rows), the first with a 0
    /// and one point of zeros in each of its three lists, the other 20 with a 0 and three empty lists; then 21 bytes of
    /// 0 and one more 0. The colour follows, then a last byte, 1.</summary>
    static byte[] FdLinkRecord(string name, string guid, string notes, long color)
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
            w.Write(0);
            for (var l = 0; l < 3; l++)
            {
                if (i == 0) { w.Write((byte)1); w.Write(1); w.Write(0.0); }
                else w.Write((byte)0);
            }
        }
        w.Write((byte)1); w.Write(21); w.Write(new byte[21]);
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
        if (link.Class != "NLLINKFDPROPARRAY" || link.Format != 1) return false;
        var mine = FdLinkRecord(link.Field("Name")!.Text, link.Field("Guid")!.Text, link.Field("Notes")!.Text, link.Field("Color")!.Number);
        using var s = new MemoryStream();
        RecordReader.Write(link, s);
        return s.ToArray().AsSpan().SequenceEqual(mine);
    }

    /// <summary>Adds a frequency dependent link property with SAP2000's defaults (P1's CPM-FD1) at the end of the list.</summary>
    public void AddFdLink(string name, long color, string guid = "", string notes = "")
    {
        Unlocked();
        var list = FdLinks($"frequency dependent link property {name}", create: true);
        if (list.Any(l => l.Field("Name")?.Text.Equals(name, StringComparison.OrdinalIgnoreCase) == true))
            throw new InvalidDataException($"The model already has a frequency dependent link property {name}.");
        list.Add(Model.Layouts.ReadRecord(FdLinkRecord(name, guid, notes, color), Model.Version));
        Recount("FDLinkProperties");
    }

    /// <summary>Takes out a frequency dependent link property. Link objects may name one by place and no save shows them
    /// renumbered, so a model with link objects is refused, as for link properties. With none left the list is written
    /// as none (0), as every file without one has it.</summary>
    public void DeleteFdLink(string name)
    {
        Unlocked();
        var list = FdLinks($"deleting frequency dependent link property {name}", create: false);
        var p = list.FindIndex(l => l.Field("Name")?.Text == name);
        if (p < 0) throw new InvalidDataException($"The file has no frequency dependent link property {name}.");
        if (root.Field("Links")?.Items is { Count: > 0 }) throw Refused($"deleting frequency dependent link property {name} in a model with link objects; no save shows their properties renumbered");
        list.RemoveAt(p);
        if (list.Count == 0) { root.Field("FDLinkProperties")!.Items = null; root.Field("FDLinkProperties")!.Columns = 0; }
        else Recount("FDLinkProperties");
    }
}
