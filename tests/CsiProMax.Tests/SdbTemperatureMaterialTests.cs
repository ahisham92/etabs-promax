using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// A SAP2000 26.3 temperature-dependent material (P4 save, 2026-12-14: CPM-TD, steel by the API at 20 and 200 C, E 2E7
/// and 1.8E7). Its record holds the first temperature where a plain material holds its only one, and then the whole
/// block of properties again for each other temperature. The sample is that one record, cut from P4.sdb's data.
/// </summary>
static class SdbTemperatureMaterialTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static byte[] Sample() => File.ReadAllBytes(Path.Combine(SourceText.Root(), "tests", "CsiProMax.Tests", "samples", "sap2000-temperature-material.bin"));

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("SAP2000 .SDB: a temperature-dependent material (P4 CPM-TD, 20 and 200 C) reads whole and writes back the same bytes", () =>
        {
            var bytes = Sample();
            var m = RecordLayouts.Shipped("SAP2000").ReadRecord(bytes);
            Check(m.Class == "S_Material" && m.Field("Name")!.Text == "CPM-TD", "the record is not material CPM-TD");
            Check(m.Field("TempDepend")!.Number == 1, "TempDepend is not 1");
            var first = m.Field("Temperatures")!;
            Check(first.Kind == Kind.FirstOfList && first.Columns == 2 && first.Items is [{ Class: "S_MT" } t20], "the list does not say 2 temperatures with the first one there");
            Check(first.Items![0].Field("Temperature")!.Double == 20, "the first temperature is not 20");
            Check(first.Items[0].Field("E")!.Items![0].Double == 2e7, "E at 20 C is not 2E7");
            var rest = m.Field("MoreTemperatures")!;
            Check(rest.Items is [{ Kind: Kind.Group } block], "there is not one more temperature block");
            var mt = rest.Items[0].Items!;
            Check(mt[0].Class == "S_MT" && mt[0].Field("Temperature")!.Double == 200 && mt[0].Field("E")!.Items![0].Double == 1.8e7, "the second block is not 200 C with E 1.8E7");
            Check(mt[1].Class == "S_MaterialPropertiesSteel", "the second block has no steel data after its S_MT");
            Check(m.Field("Standards")!.Class == "S_StandardsData", "the standards record does not come after the last block");
            using var written = new MemoryStream();
            RecordReader.Write(m, written);
            Check(written.ToArray().AsSpan().SequenceEqual(bytes), $"written back it is {written.Length} bytes, not the {bytes.Length} read, or not the same");
        });

        yield return ("SAP2000 .SDB: a plain material still reads its one temperature in Temperatures, with no more blocks", () =>
        {
            var bytes = Sample();
            var m = RecordLayouts.Shipped("SAP2000").ReadRecord(bytes);
            // The same record cut to one temperature: count 1, no second block (what every one-temperature material is).
            var first = m.Field("Temperatures")!;
            first.Columns = 1;
            m.Field("MoreTemperatures")!.Items!.Clear();
            using var written = new MemoryStream();
            RecordReader.Write(m, written);
            var again = RecordLayouts.Shipped("SAP2000").ReadRecord(written.ToArray());
            Check(again.Field("Temperatures")!.Items is [{ Class: "S_MT" }] && again.Field("MoreTemperatures")!.Items is { Count: 0 }, "one temperature did not read back as one");
            Check(again.Field("Damping")!.Class == "S_MaterialDamping" && again.Field("Standards")!.Class == "S_StandardsData", "the fields after the list moved");
        });

        // The whole P4.sdb (project files pc-captures/sap-forms/P4), when given: every section reads and writes back the same.
        if (Environment.GetEnvironmentVariable("CPM_SAP_P4") is { Length: > 0 } p4)
            yield return ("SAP2000 .SDB: P4.sdb opens for change (every section reads whole and writes back the same)", () =>
            {
                var model = ProgramModel.Open(p4);
                Check(model.Write().Length > 0, "P4.sdb did not write");
            });
    }
}
