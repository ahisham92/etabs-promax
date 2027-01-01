using System.Text;
using CsiProMax.ProgramFiles;

/// <summary>SAP2000 files saved with a concrete design standing in them: 0.5.2 could not open them (the PC's test, 2027-01-01). Two saves of
/// SAP2000 26.3 of one small model of ours: after the concrete frame design (DM-designed), and after the concrete shell design too (DM).</summary>
static class SdbDesignedTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        foreach (var name in new[] { "DM-designed", "DM" })
            yield return ($"sdb designed: {name}, saved with its concrete design, opens, is written back the same, and a change takes the old design out", () =>
            {
                byte[] bytes;
                using (var zip = System.IO.Compression.ZipFile.OpenRead(Path.Combine(AppContext.BaseDirectory, "samples", "sap-designed.zip")))
                using (var s = zip.Entries.First(e => e.FullName == name + ".sdb").Open()) { var ms = new MemoryStream(); s.CopyTo(ms); bytes = ms.ToArray(); }
                var file = ProgramFile.Read(bytes);
                var model = ProgramModel.Open(file);
                bool Has(byte[] data, string text) => data.AsSpan().IndexOf(Encoding.ASCII.GetBytes(text)) >= 0;
                int Curves(ProgramModel m) => (m.Section(1).Field("SDSections")?.Items ?? []).Count(x => x.Field("InteractionCurves")?.Items is { Count: > 0 });
                const string shell = "bc8f5e7b-94bc-4b8d-8e24-fef681cb90e0"; // an area's concrete shell design
                Check(name == "DM" ? Has(file.Data, shell) : Curves(model) > 0, "the sample holds no design, so it proves nothing");
                Check(ProgramFile.Read(model.Write()).Data.AsSpan().SequenceEqual(file.Data), "the file is not written back the same");

                new SdbEdits(model).ClearResults();
                var changed = ProgramFile.Read(model.Write());
                var again = ProgramModel.Open(changed);
                Check(!Has(changed.Data, shell) && Curves(again) == 0, "the old design is still in the changed file");
                Check(ProgramFile.Read(again.Write()).Data.AsSpan().SequenceEqual(changed.Data), "the changed file is not written back the same");
                Check(again.Section(1).Field("Areas")!.Items!.Count == model.Section(1).Field("Areas")!.Items!.Count, "an area is lost");
            });
    }
}
