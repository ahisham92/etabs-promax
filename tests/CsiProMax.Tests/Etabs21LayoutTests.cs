using System.Text;
using CsiProMax.ProgramFiles;

/// <summary>
/// ETABS 21.2 (file format 21.20) on real Laheq models (WSP-0070, L04-A05 CHP-0014, Boutique WSP-0003; Ehab's PC,
/// 2026-12-14): the records these files write differently from 22.4 and 23.2, each line checked against the bytes there.
/// </summary>
static class Etabs21LayoutTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    /// <summary>One record as the program writes it: flag, class name, format, then the body.</summary>
    static byte[] Record(string cls, int format, byte[] body)
    {
        var name = Encoding.ASCII.GetBytes(cls);
        return [1, (byte)name.Length, .. name, .. BitConverter.GetBytes(format), .. body];
    }

    /// <summary>A body of ints and doubles, all zero but for the ints given (the reader does not care for the values).</summary>
    static byte[] Body(params char[] kinds) => kinds.SelectMany(k => k == 'i' ? new byte[4] : new byte[8]).ToArray();

    static char[] Kinds(string pattern) => pattern.Split(' ').SelectMany(p => p.Contains('*') ? Enumerable.Repeat(p[0], int.Parse(p[2..])) : new[] { p[0] }).ToArray();

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("ETABS 21.2 layouts: the composite column's Eurocode 4 part is six numbers shorter than from 22.4 on", () =>
        {
            var layouts = RecordLayouts.Shipped("ETABS");
            var v21 = Record("S_CompositeColumnPreferencesEurocode4", 1, Body(Kinds("i*4 d*2 i d*8 i d i d")));
            var v22 = Record("S_CompositeColumnPreferencesEurocode4", 1, Body(Kinds("i*4 d*2 i d*8 i d i d*7")));
            Check(v21.Length - 2 == 165, "165 bytes from the name to the end, as in WSP-0070: " + (v21.Length - 2));
            Check(layouts.ReadRecord(v21, 2120).Items!.Count == 19, "21.2 reads its 19 numbers");
            Check(layouts.ReadRecord(v22, 2240).Items!.Count > 19, "22.4 reads six numbers more");
            Check(layouts.ReadRecord(v22, 2305).Items!.Count > 19, "and so does 23.5");
            var refused = false;
            try { layouts.ReadRecord(v22, 2120); } catch (InvalidDataException) { refused = true; }
            Check(refused, "22.4's longer record is not taken as a 21.2 one");
        });

        yield return ("ETABS 21.2 layouts: formats only 21.x writes are known, and the lines 22.4 and 23.2 read are kept", () =>
        {
            var layouts = RecordLayouts.Shipped("ETABS");
            foreach (var (cls, format) in new[] { ("FrameSection", 15), ("HingeProperty", 9), ("CompositePreferences", 20), ("CompositeColumnPreferences", 2), ("ConcreteSlabPreferences", 14), ("G_62d90d52_de5c_423a_a7b1_ed30a2599826", 1) })
                Check(layouts.Of(cls, format) is not null, $"no layout for {cls}@{format}");
            Check(layouts.Of("FrameSection", 15)!.Count == layouts.Of("FrameSection", 14)!.Count + 2, "frame section 15 is 14 and two numbers");
            Check(layouts.Of("HingeProperty", 9)!.Count(f => f.Kind == RecordLayouts.Kind.Record) == layouts.Of("HingeProperty", 10)!.Count(f => f.Kind == RecordLayouts.Kind.Record) - 1, "hinge 9 has no ASCE 41-23 part");
            Check(layouts.Of("CompositeColumnPreferences", 2)![^1].Kind == RecordLayouts.Kind.Record, "the column preferences end in their Eurocode 4 part");
            Check(layouts.Of("SteelPreferences", 13)!.Any(f => f.Kind == RecordLayouts.Kind.Aside && f.Items![0].Kind == RecordLayouts.Kind.Before), "the steel preferences' last byte only before 21.3");
            Check(layouts.OfSection(3)!.Count == 9 && layouts.OfSection(3, 2305)!.Count == 9, "section 3: nine lists in 22.4 and 23.x");
            Check(new[] { 2001, 2103, 2120 }.All(v => layouts.OfSection(3, v)!.Count == 8 && layouts.OfSection(3, v)!.All(f => f.Kind == RecordLayouts.Kind.List)), "eight in 20.1, 21.0 and 21.2");
        });
    }
}
