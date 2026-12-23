using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Deletes of the last rebar size, tendon section, link property, function and group, and a function renamed (options
/// item 9, every-option run 2026-12-15; EdbEdits.LastDeletes). No ETABS save deletes one of these, so each is checked as
/// DeleteMaterial's end-of-list delete is: added by the writer and deleted again, the file is the one before, field for
/// field. Needs CPM_TONIGHT (pc-captures/tonight/results, ETABS 23.2's G04a).
/// </summary>
static class EdbLastDeletesTests
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }
    static JsonNode? Run(OfflineEtabs link, string tool, object args) =>
        StructureTools.All.Concat(EtabsObjectTools.All).First(x => x.Name == tool).Invoke(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, link);

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_TONIGHT") is not { Length: > 0 } root) yield break;
        var g04a = Path.Combine(root, "G04", "G04a.EDB");
        if (!File.Exists(g04a)) yield break;
        ProgramModel Open() => ProgramModel.ReadOnly(ProgramFile.Read(g04a));
        void Same(ProgramModel ours, string what)
        {
            var d = ProgramFileDiff.Of(ours, Open());
            Check(d.Count == 0, $"{what}: {d.Count} difference(s), first {(d.Count > 0 ? d[0].Path + " " + d[0].Ours + " / " + d[0].Theirs : "")}");
        }

        yield return ("edb last deletes: a rebar size, tendon section, link property and function added and deleted again leave G04a as it was", () =>
        {
            var m = Open();
            var e = new EdbEdits(m);
            e.AddRebarSize("CPM-B17", 227, 17);
            e.DeleteRebarSize("CPM-B17");
            Same(m, "rebar size");
            m = Open(); e = new EdbEdits(m);
            var tendon = m.Section(2).Field("Tendons")?.Items?.FirstOrDefault()?.Field("Name")?.Text;
            if (tendon is not null) { e.AddTendonProperty("CPM-TD", tendon, 140); e.DeleteTendonSection("CPM-TD"); Same(m, "tendon section"); }
            m = Open(); e = new EdbEdits(m);
            var link = m.Section(2).Field("Links")?.Items?.FirstOrDefault(l => l.Items?[3].Number == 1)?.Field("Name")?.Text;
            if (link is not null) { e.AddLinearLink("CPM-LKD", link, [(0, 1000, 0)]); e.DeleteLinkProperty("CPM-LKD"); Same(m, "link property"); }
            m = Open(); e = new EdbEdits(m);
            e.SetUserFunction("CPM-DFN", EdbEdits.SpectrumFunction, [(0, 0.3), (1, 0.5)]);
            e.DeleteFunction("CPM-DFN");
            Same(m, "function");
        });

        yield return ("edb last deletes: one before the end of its list is refused by name", () =>
        {
            var m = Open();
            var e = new EdbEdits(m);
            e.AddRebarSize("CPM-B1", 227, 17);
            e.AddRebarSize("CPM-B2", 314, 20);
            try { e.DeleteRebarSize("CPM-B1"); throw new Exception("deleted"); }
            catch (Exception ex) when (ex.Message != "deleted") { Check(ex.Message.Contains("number", StringComparison.Ordinal), ex.Message); }
        });

        yield return ("edb last deletes: a group renamed and a function renamed are saved and read back (G04a)", () =>
        {
            var copy = Path.Combine(Path.GetTempPath(), "cpm-ld-" + Guid.NewGuid().ToString("N") + ".EDB");
            File.Copy(g04a, copy);
            try
            {
                var link = new OfflineEtabs(EdbSave.Open(copy));
                Run(link, "define_group", new { name = "CPM-GW1", color = "Blue" });
                // A copy of the file's user spectrum UnifRS under another name, as the Engine's define_function keeps it.
                static void Copy(StructuralModel m, string from, string to)
                {
                    var lines = m.Passthrough.Find(x => x.Heading == "FUNCTIONS")!.Lines;
                    lines.AddRange(lines.Where(l => E2kText.Tokenize(l) is { Count: > 1 } t && t[1] == E2kText.Quote(from)).ToList()
                        .Select(l => l.Replace(E2kText.Quote(from), E2kText.Quote(to))));
                }
                Copy(link.Model, "UnifRS", "CPM-RSW1");
                var r = EdbSave.Save(copy, link.Model, copy);
                Check(r.Written, "group not written: " + string.Join(" | ", r.Refused));
                link = new OfflineEtabs(EdbSave.Open(copy));
                Run(link, "define_group", new { name = "CPM-GW2", color = "Blue", was = "CPM-GW1" });
                var functions = link.Model.Passthrough.Find(x => x.Heading == "FUNCTIONS")!.Lines;
                for (var i = 0; i < functions.Count; i++) functions[i] = functions[i].Replace("\"CPM-RSW1\"", "\"CPM-RSW2\"");
                r = EdbSave.Save(copy, link.Model, copy);
                Check(r.Written, "rename not written: " + string.Join(" | ", r.Refused));
                var back = EdbSave.Open(copy);
                var groups = GroupDefs.Groups(back).Select(g => g.Name).ToList();
                Check(groups.Contains("CPM-GW2") && !groups.Contains("CPM-GW1"), "groups read back: " + string.Join(",", groups));
                var text = E2kWriter.Write(back);
                Check(text.Contains("\"CPM-RSW2\"", StringComparison.Ordinal) && !text.Contains("\"CPM-RSW1\"", StringComparison.Ordinal), "function not renamed");
            }
            finally { File.Delete(copy); }
        });
    }
}
