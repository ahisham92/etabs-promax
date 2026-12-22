using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.ProgramFiles;

/// <summary>The SAP2000 26.3 saves of 2026-12-22 (Ahmed's PC, pc-captures/tonight/results/SAPSAVES26), each a copy of P01 (S12b of
/// P22a) with one change made in the window or by SAP2000's tables. The Engine's edit of the model before must give what
/// SAP2000 saved (the file's own save log, GUIDs and window state aside), and the file must read as its .$2k has it.
/// CPM_SAP_SAVES26 = a folder with P01.sdb, P22a.sdb and the S*.sdb and S*.$2k files.</summary>
static class SdbSaves26Tests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_SAVES26") is not { Length: > 0 } folder) yield break;
        yield return ("sdb saves26: a new linear static case where the limit states list every case is S12a byte for byte (CPM_SAP_SAVES26)", () =>
            Same(folder, "P01", "S12a", e => e.AddOwnStaticCase("LS-NEW", [("Bollard", 1)]), Case));
        yield return ("sdb saves26: the model's last foundation property deleted is S12b byte for byte (CPM_SAP_SAVES26)", () =>
            Same(folder, "P22a", "S12b", e => e.DeleteFoundationProperty("CPM-FOOT3"), null));
        yield return ("sdb saves26: a section cut by one and by two quadrilaterals and one with advanced local axes are S11's (CPM_SAP_SAVES26)", () =>
        {
            var model = ProgramModel.Open(Path.Combine(folder, "P01.sdb"));
            var file = new SdbEdits(model);
            double[][] one = [[0, 0, 0], [10, 0, 0], [10, 0, 5], [0, 0, 5]], two = [.. one, [20, 0, 0], [30, 0, 0], [30, 0, 5], [20, 0, 5]];
            file.AddSectionCut(new SdbEdits.SdbCut("SC-TOP", "ALL", Quad: one));
            file.AddSectionCut(new SdbEdits.SdbCut("SC-ADV", "ALL", Advanced: true));
            file.AddSectionCut(new SdbEdits.SdbCut("SC-2Q", "ALL", Quad: two));
            // SAP2000 also keeps the default location it worked out (24 bytes after the first of field 4): the Engine leaves it 0.
            string Cut(Value c) { Array.Clear(c.Items![4].Bytes, 1, 24); return Bytes(c); }
            var sap = ProgramModel.Open(Path.Combine(folder, "S11.sdb")).Section(1).Field("SectionCuts")!.Items!.ToDictionary(c => c.Field("Name")!.Text, Cut);
            foreach (var c in model.Section(1).Field("SectionCuts")!.Items!.Where(c => sap.ContainsKey(c.Field("Name")!.Text)))
                if (sap[c.Field("Name")!.Text] != Cut(c)) throw new Exception($"section cut {c.Field("Name")!.Text} is not S11's");
        });
        yield return ("sdb saves26: S11's cuts and turned tendon read as its .$2k has them (CPM_SAP_SAVES26)", () =>
        {
            var read = CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(Path.Combine(folder, "S11.sdb"))).Text);
            var text = CsiProMax.CsiTables.CsiTableText.Parse(File.ReadAllText(Path.Combine(folder, "S11.$2k")));
            foreach (var table in new[] { "SECTION CUTS 2 - ADVANCED LOCAL AXES", "SECTION CUTS 3 - QUADRILATERAL DEFINITIONS", "TENDON LOCAL AXES ASSIGNMENTS 1 - TYPICAL" })
            {
                static string Rows(List<Dictionary<string, string>> t) => string.Join("\n", t.Select(r => string.Join(";", r.OrderBy(kv => kv.Key).Select(kv => kv.Key + "=" + kv.Value))).Order());
                if (Rows(read[table]) != Rows(text[table])) throw new Exception(table + ": " + Rows(read[table]) + " / " + Rows(text[table]));
            }
        });
        yield return ("sdb saves26: an area deleted with its constrained joints is S13b byte for byte (CPM_SAP_SAVES26)", () =>
            // SAP2000 also made its view's object list five blank entries longer: its window's, not the model's.
            Same(folder, "S13a", "S13b", e => e.DeleteArea("CPM-S13A"), null, "Windows"));
        yield return ("sdb saves26: a Moment M3 hinge's values changed is S14b byte for byte (CPM_SAP_SAVES26)", () =>
            Same(folder, "S14a", "S14b", e => e.SetHingeM3("H1", SdbSave.DefaultHingeM3 with { Symmetric = false, Length = 0.1,
                Force = [-0.2, -0.2, -1.25, -1, 0, 1.1, 1.25, 0.2, 0.2], Positive = [0.01, 0.02, 0.03], Negative = [-0.01, -0.02, -0.03] }), null));
        yield return ("sdb saves26: a frequency dependent link with a point of U1 is S14c's (CPM_SAP_SAVES26)", () =>
        {
            var sap = ProgramModel.Open(Path.Combine(folder, "S14c.sdb")).Section(1).Field("FDLinkProperties")!.Items![0];
            var model = ProgramModel.Open(Path.Combine(folder, "P01.sdb"));
            new SdbEdits(model).AddFdLink("FD1", sap.Field("Color")!.Number, sap.Field("Guid")!.Text, "", [new(1, 1000, 10)]);
            if (Bytes(model.Section(1).Field("FDLinkProperties")!.Items![0]) != Bytes(sap)) throw new Exception("the link is not S14c's");
        });
        // Every hinge of S10, S14a, S14b and the link of S14c: read as SAP2000's own text file has them, then given to P01 by
        // those rows alone, saved into its .SDB and read back the same.
        foreach (var save in new[] { "S10", "S14a", "S14b", "S14c" })
            yield return ($"sdb saves26: the hinges and frequency link of {save} read as its .$2k and save into P01 (CPM_SAP_SAVES26)", () =>
            {
                var start = Path.Combine(folder, "P01.sdb");
                var output = Path.Combine(Path.GetTempPath(), "cpm-s26-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
                Dictionary<string, List<Dictionary<string, string>>> Read(string sdb) => CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(sdb)).Text);
                static bool Mine(string t) => t.StartsWith("HINGES DEF", StringComparison.Ordinal) && !t.StartsWith("HINGES DEF 01", StringComparison.Ordinal) || t.StartsWith("LINK FREQUENCY", StringComparison.Ordinal);
                // DOFType on every row and AssignHinge are the Engine's columns; -0 is 0; a GUID is the save's own.
                static string Rows(Dictionary<string, List<Dictionary<string, string>>> t) => string.Join("\n", t.Where(kv => Mine(kv.Key)).SelectMany(kv => kv.Value.Select(r => kv.Key[..14] + string.Join(";", r
                    .Where(x => x.Value.Length > 0 && x.Key != "AssignHinge" && !(x.Key == "DOFType" && kv.Key[..13] is "HINGES DEF 03" or "HINGES DEF 04")).OrderBy(x => x.Key).Select(x => x.Key + "=" + (x.Value == "-0" ? "0" : x.Value))))).Order());
                var sap = CsiProMax.CsiTables.CsiTableText.Parse(File.ReadAllText(Path.Combine(folder, save + ".$2k")));
                Equal("read", Rows(sap), Rows(Read(Path.Combine(folder, save + ".sdb"))));
                try
                {
                    File.Copy(start, output);
                    var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs((ProgramModelOpen.ReadItself(output) ?? throw new Exception("not read")).Model);
                    foreach (var (t, rows) in sap.Where(kv => Mine(kv.Key)))
                        foreach (var one in rows.GroupBy(r => r.TryGetValue("HingeName", out var h) ? h : r["Link"]))
                            CsiProMax.Assistant.Tools.HandModel.Tools["define_table_rows"].Invoke(System.Text.Json.JsonSerializer.SerializeToElement(new { table = CsiProMax.Model.DefineTables.SapHinges.Keys.First(k => k.Equals(t, StringComparison.OrdinalIgnoreCase)), name = one.Key,
                                rows = one.Select(r => r.Where(x => x.Key is not ("HingeName" or "Link")).ToDictionary(x => x.Key, x => x.Value)) }), engine);
                    var r = SdbSave.Save(output, engine.Model, output);
                    if (!r.Written || r.Refused.Count > 0) throw new Exception("refused: " + string.Join("; ", r.Refused.Take(4)));
                    Equal("saved", Rows(sap), Rows(Read(output)));
                }
                finally { File.Delete(output); }
            });
    }

    static void Equal(string what, string want, string have)
    {
        if (want == have) return;
        var (w, h) = (want.Split('\n'), have.Split('\n'));
        throw new Exception($"{what}: missing {string.Join(" | ", w.Except(h).Take(3))}; extra {string.Join(" | ", h.Except(w).Take(3))}");
    }

    static void Same(string folder, string before, string after, Action<SdbEdits> edit, Func<Value, bool, string>? guid, string? without = null)
    {
        var mine = ProgramModel.Open(Path.Combine(folder, before + ".sdb"));
        var sap = ProgramModel.Open(Path.Combine(folder, after + ".sdb")).Section(1);
        edit(new SdbEdits(mine));
        if (without is not null) foreach (var root in new[] { mine.Section(1), sap }) root.Items!.RemoveAll(v => v.Name == without);
        string? mineGuid = guid?.Invoke(mine.Section(1), false), sapGuid = guid?.Invoke(sap, true);
        string a = Text(mine.Section(1)), b = Text(sap);
        if (guid is not null) a = a.Replace(mineGuid!, sapGuid!);
        if (a == b) return;
        var at = Enumerable.Range(0, Math.Min(a.Length, b.Length)).FirstOrDefault(i => a[i] != b[i]);
        throw new Exception($"{after}: the Engine wrote {a.Length} bytes, SAP2000 {b.Length}; first difference at {at}");
    }

    /// <summary>The new case's GUID. In SAP2000's save the two things its window writes and its API does not (v063) are
    /// emptied first: the load entry's last 49 bytes, and the run state "not run".</summary>
    static string Case(Value root, bool sap)
    {
        var c = root.Field("LoadCases")!.Items!.First(c => c.Field("Name")!.Text == "LS-NEW");
        if (sap)
        {
            Array.Clear(c.Field("Loads")!.Items![0].Items![8].Bytes);
            Array.Clear(c.Field("HystereticDamping")!.Items![0].Bytes, 71, 2);
        }
        return c.Items![1].Text;
    }

    static string Text(Value root)
    {
        root.Field("SaveLog")!.Bytes = [];
        return Bytes(root);
    }

    static string Bytes(Value root)
    {
        using var ms = new MemoryStream();
        RecordReader.Write(root, ms);
        return System.Text.Encoding.Latin1.GetString(ms.ToArray());
    }
}
