using System.Text;
using CsiProMax.ProgramFiles;

/// <summary>
/// ETABS 21.2 real models (Model-E, Model-F, Model-D; Ehab's PC, 2026-12-14): the combinations'
/// text after the notes, the wall pier acceptance record without its last number, the slab design's reaction and design
/// tables, and the AutoDesk model settings with their drawing lists.
/// </summary>
static class Etabs21DesignLayoutTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static byte[] Record(string cls, int format, byte[] body)
    {
        var name = Encoding.ASCII.GetBytes(cls);
        return [1, (byte)name.Length, .. name, .. BitConverter.GetBytes(format), .. body];
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("ETABS 21.2 layouts: a wall pier's acceptance has no number at the end in 20.3 and 21.2, and keeps it in 21.0 and from 22.4 on", () =>
        {
            var layouts = RecordLayouts.Shipped("ETABS");
            // The type, the two shears, the units, both lists left out, the axial tick and four numbers: 45 bytes; the older and newer files add an int.
            byte[] body = [.. new byte[4], 1, 1, 2, 0, 0, 0, 0, 0, 0, .. new byte[32]];
            var v21 = Record("S_WallPierAcceptance", 1, body);
            var other = Record("S_WallPierAcceptance", 1, [.. body, .. new byte[4]]);
            Check(layouts.ReadRecord(v21, 2120) is not null, "21.2 reads its record whole");
            // 20.01 was taken to have the number without a file that showed it; the 20.3 models on Ahmed's PC have none (F4, 2027-01-02).
            Check(layouts.ReadRecord(v21, 2001) is not null, "20.3 reads its record whole");
            foreach (var version in new[] { 2103, 2240, 2305 }) Check(layouts.ReadRecord(other, version) is not null, $"{version} reads the number at the end");
            var refused = false;
            try { layouts.ReadRecord(other, 2120); } catch (InvalidDataException) { refused = true; }
            Check(refused, "the longer record is not taken as 21.2's");
        });

        yield return ("ETABS 21.2 layouts: combinations, slab design and the AutoDesk settings read as the 21.2 files write them", () =>
        {
            var layouts = RecordLayouts.Shipped("ETABS");
            Check(layouts.Of("Combo", 9)![3].Kind == RecordLayouts.Kind.Text, "a text after a combination's notes");
            var slab = layouts.Of("SlabDesign", 2)!;
            Check(slab[^1].Kind == RecordLayouts.Kind.List && slab[^6].Kind == RecordLayouts.Kind.List
                && slab.Skip(slab.Count - 5).Take(4).All(f => f.Kind == RecordLayouts.Kind.Byte), "the reaction tables, four bytes, then the design tables");
            var auto = layouts.Of("AutoDeskModel", 12)!;
            Check(auto.Count(f => f.Kind == RecordLayouts.Kind.List) == 8 && auto[^1].Kind == RecordLayouts.Kind.RawToRecord, "the eight drawing and settings lists, the rest kept as read");
        });
    }
}
