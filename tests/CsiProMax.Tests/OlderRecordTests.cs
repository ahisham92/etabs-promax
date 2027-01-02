using System.Text;
using CsiProMax.ProgramFiles;

/// <summary>
/// Records of the older versions whose models on Ahmed's PC the Engine refused to open (F4, 2027-01-02): ETABS 20.3 and
/// SAP2000 20.0 to 25.2. The sizes are those of CSI's own example files of each version and of the refused models; no
/// model's content is kept here. The models themselves are checked with CPM_OLD_VERSIONS (OlderVersionTests).
/// </summary>
static class OlderRecordTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static byte[] Record(string cls, int format, byte[] body)
    {
        var name = Encoding.ASCII.GetBytes(cls);
        return [1, (byte)name.Length, .. name, .. BitConverter.GetBytes(format), .. body];
    }

    static bool Reads(RecordLayouts layouts, byte[] record, int version)
    {
        try { return layouts.ReadRecord(record, version).Class is not null; } catch (InvalidDataException) { return false; }
    }

    static byte[] Text(string s) => [(byte)s.Length, .. Encoding.ASCII.GetBytes(s)];

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("older records: SAP2000 20.0 to 25.2's own sizes are read, and one byte less is not", () =>
        {
            var layouts = RecordLayouts.Shipped("SAP2000");
            // With every text, list and record in it left out, all of these are zeros.
            foreach (var (cls, format, version, size) in new[]
            {
                ("S_SDProperties", 1, 2001, 27 * 8), ("S_SDProperties", 3, 2301, 30 * 8), ("S_SDProperties", 4, 2510, 34 * 8),
                ("S_SDStructSteelObject", 1, 2105, 64), ("S_SDSolidObject", 1, 2001, 39), ("S_SDInteractionCurves", 1, 2211, 37),
                ("S_FrameHingeResult", 2, 2001, 33), ("S_Hinge", 3, 2001, 27), ("S_HingeCaltrans", 2, 2001, 85), ("S_HingeCaltrans", 2, 2404, 85), ("S_HingeCaltrans", 2, 2622, 88),
                ("TYNLStageAutoParameter", 1, 2001, 20), ("TYChineseSpecialItems", 1, 2511, 59), ("S_SASSIControl", 1, 2001, 91), ("S_QuickReport", 2, 2511, 136),
                ("AutoWind", 12, 2301, 4 + 1 + 64 + 2), ("AutoWind", 4, 2000, 4 + 1 + 60 + 2), ("S_WindBridgeAngles", 1, 2301, 125),
                ("GDARRAY", 1, 2001, 9), ("GENDISPLARRAY", 1, 2001, 7), ("TYPDFORCE", 1, 2001, 21), ("S_REFERENCELINE", 1, 2622, 22),
            })
            {
                Check(Reads(layouts, Record(cls, format, new byte[size]), version), $"{cls}@{format} of {size} bytes");
                Check(!Reads(layouts, Record(cls, format, new byte[size - 1]), version), $"{cls}@{format} is not {size - 1} bytes");
            }
            Check(layouts.Of("S_AREAOBJECTS", 4)!.Count == layouts.Of("S_AREAOBJECTS", 5)!.Count, "an area of 21.2 keeps its fields where 22.1's are");
            Check(layouts.Of("S_SDProperties", 1)!.Count == 36, "the section values of 20.1 keep their places");
        });

        yield return ("older records: the eccentricities of an automatic seismic load of its own are read and written back (ETABS 20.3)", () =>
        {
            var layouts = RecordLayouts.Parse("Section@1: i R(i L(i) L(i) L(i) L(d)):EccOverrides i");
            byte[] list(params int[] n) => [1, .. BitConverter.GetBytes(n.Length), .. n.SelectMany(BitConverter.GetBytes)];
            byte[] filled = [.. BitConverter.GetBytes(7), .. BitConverter.GetBytes(1), .. list(3, 4), .. list(1, 1), .. list(0, 2), 1, 2, 0, 0, 0, .. BitConverter.GetBytes(0.5), .. BitConverter.GetBytes(0.75), .. BitConverter.GetBytes(9)];
            byte[] empty = [.. BitConverter.GetBytes(7), .. new byte[8], .. BitConverter.GetBytes(9)];
            foreach (var bytes in new[] { filled, empty }) Check(new RecordReader(bytes, layouts, 2001).CheckSection(1, 0, bytes.Length), "the same bytes again");
            var items = new RecordReader(filled, layouts, 2001).ReadSection(1, 0, filled.Length).Items!;
            Check(items.Count == 3 && items[1].Items is { Count: 4 } lists && lists[3].Items![1].Double == 0.75, "one field, its lists beside it");
        });

        yield return ("older records: the objects of a model made from Revit and their ids there are kept as one field, and written back", () =>
        {
            var layouts = RecordLayouts.Parse("Section@1: s R(x10 N(s s)*84):RevitObjects i");
            byte[] pairs(int n) => [.. BitConverter.GetBytes(n), .. Enumerable.Range(0, n).SelectMany(k => (byte[])[.. Text(new string('a', 36)), .. Text(new string('b', 45))])];
            byte[] filled = [.. Text("20.3.0"), .. new byte[10], .. pairs(25), .. new byte[12], .. pairs(3), .. new byte[79 * 4], .. BitConverter.GetBytes(9)];
            byte[] empty = [.. Text("20.3.0"), .. new byte[346], .. BitConverter.GetBytes(9)];
            foreach (var bytes in new[] { filled, empty })
            {
                Check(new RecordReader(bytes, layouts, 2001).CheckSection(1, 0, bytes.Length), "the same bytes again");
                var items = new RecordReader(bytes, layouts, 2001).ReadSection(1, 0, bytes.Length).Items!;
                Check(items.Count == 3 && items[1].Bytes.Length == 346 && items[2].Number == 9, "one field of 346 bytes, its lists beside it");
            }
        });

        yield return ("older records: what ETABS keeps of a Revit model is carried up to its own name and version", () =>
        {
            var layouts = RecordLayouts.Parse("Section@1: b p:RevitLink s:Program s:Version");
            byte[] with = [1, .. Text("Level 1"), .. new byte[30], .. Text("ETABS"), 0, .. Text("ETABS"), .. Text("20.3.0")]; // ETABS itself
            byte[] without = [1, .. Text("ETABS"), .. Text("20.3.0")]; // ETABS itself
            foreach (var (bytes, link) in new[] { (with, 45), (without, 0) })
            {
                var items = new RecordReader(bytes, layouts, 2001).ReadSection(1, 0, bytes.Length).Items!;
                Check(items.Count == 4 && items[1].Bytes.Length == link && items[3].Text == "20.3.0", $"{link} bytes of the link, then the program and its version");
                Check(new RecordReader(bytes, layouts, 2001).CheckSection(1, 0, bytes.Length), "the same bytes again");
            }
        });

        yield return ("older records: the second punching result of an ETABS 20.3 joint has a line of its own", () =>
        {
            var layouts = RecordLayouts.Parse("Section@1: o o:Second\nAB@1: i L(i)\nAB<Second@1: i");
            byte[] bytes = [.. Record("AB", 1, [.. new byte[5]]), .. Record("AB", 1, new byte[4])];
            Check(new RecordReader(bytes, layouts, 2001).CheckSection(1, 0, bytes.Length), "the first with its list, the second without");
            var shipped = RecordLayouts.Shipped("ETABS"); // ETABS itself
            Check(shipped.Of("PunchResult<Second", 3, 2001) is not null && shipped.Of("PunchResults", 2)!.Any(f => f.Name == "Second"), "in the shipped layouts");
        });
    }
}
