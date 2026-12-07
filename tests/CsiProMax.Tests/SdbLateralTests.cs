using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Lateral;
using CsiProMax.ProgramFiles;

/// <summary>
/// set_lateral_load on a SAP2000 model (SAP2000 bug 1 of the 0.4.113 every-command test, Ehab 2026-12-07: 54 code loads
/// silently dropped on the pile model and D19011). Every seismic and wind code the tool offers on a SAP2000 model is set
/// on a fresh copy of the .SDB, as the panel runs the tool, and saved into the .SDB: the code is either written as
/// SAP2000's own auto lateral record or refused by name, never dropped. One test per code and model, so a run can pick
/// some (each save takes about 25 s). CPM_SAP_BUTTONS = the .SDB files ('|').
/// CPM_SAP_CMD2 = the sap-cmd2 saves (D05: SAP2000 26.3's own ASCE 7-16 auto wind on the pile model, made in the Load
/// Patterns form). CPM_SAP_VARS = the sap-vars saves (w005 by AutoWind.SetASCE716, x002 by the table then the API), with
/// CPM_SAP_BASE = their start, sap-edits\00-base.sdb. The record the Engine writes must be SAP2000's, byte for byte.
/// </summary>
static class SdbLateralTests
{
    public static IEnumerable<(string, Action)> All()
    {
        foreach (var model in (Environment.GetEnvironmentVariable("CPM_SAP_BUTTONS") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries))
            foreach (var code in LateralCodes.All.Where(c => LateralCodes.Of(c.Kind, "sap2000").Contains(c)))
                yield return ($"sdb lateral: {code.Kind.ToLowerInvariant()} {code.Name} on {Path.GetFileName(model)} is written or refused by name", () => EveryCode(model, code));
        if (Environment.GetEnvironmentVariable("CPM_SAP_CMD2") is { Length: > 0 } cmd2 && Directory.Exists(cmd2))
        {
            yield return ("sdb lateral: ASCE 7-16 wind at D05's values gives SAP2000's own record (CPM_SAP_CMD2)", () => D05(cmd2));
            yield return ("sdb lateral: two ASCE 7-16 winds at D05's first two give SAP2000's own two records, numbered (CPM_SAP_CMD2)", () => D05Two(cmd2));
        }
        if (Environment.GetEnvironmentVariable("CPM_SAP_VARS") is { Length: > 0 } vars && Directory.Exists(vars)
            && Environment.GetEnvironmentVariable("CPM_SAP_BASE") is { Length: > 0 } sapBase && File.Exists(sapBase))
        {
            yield return ("sdb lateral: ASCE 7-16 wind at w005's values gives SAP2000's own record (CPM_SAP_VARS)", () => Vars(sapBase, Path.Combine(vars, "w005.sdb"),
                """{"name":"WIND1","kind":"wind","code":"ASCE 7-16","values":{"Speed":"51.4","SpeedUnit":"mph","Exposure":"C","ASCECase":"1"}}""",
                // The API kept e1 and e2 (0.15) in case 1, which has none; the form keeps 0 there (D05), and so does the Engine.
                [(3, 219, 234)]));
            // x002's record has SAP2000's number 3, not 2: its session tried the table import first (log-x.txt), and SAP2000
            // numbers each try. Every other byte is compared.
            yield return ("sdb lateral: ASCE 7-16 wind at x002's values gives SAP2000's own record (CPM_SAP_VARS)", () => Vars(sapBase, Path.Combine(vars, "x002.sdb"),
                """{"name":"WIND1","kind":"wind","code":"ASCE 7-16","values":{"Speed":"60","SpeedUnit":"mph","Exposure":"C","ASCECase":"5"}}""",
                [(2, 2, 5)]));
            // ASCE 7-10 wind: x007, SAP2000's table import at its defaults (the record's only save; number 3 as in x002).
            yield return ("sdb lateral: ASCE 7-10 wind at x007's values gives SAP2000's own record (CPM_SAP_VARS)", () => Vars(sapBase, Path.Combine(vars, "x007.sdb"),
                """{"name":"WIND1","kind":"wind","code":"ASCE 7-10","values":{"Speed":"70","SpeedUnit":"mph","Exposure":"B","ASCECase":"5"}}""",
                [(2, 2, 5)], word: true));
        }
    }

    static OfflineEtabs Fresh(string model, out string work)
    {
        work = Path.Combine(Path.GetTempPath(), "cpm-lateral-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
        File.Copy(model, work);
        var opened = ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read by CSI ProMax itself");
        return new OfflineEtabs(opened.Model);
    }

    static CsiProMax.Tools.ToolResult Call(OfflineEtabs engine, string tool, string json) =>
        new CsiProMax.Tools.ModelTool(CsiProMax.Assistant.Tools.HandModel.Tools[tool]).Execute(new CsiProMax.ETABS.EtabsApp(engine), new CsiProMax.Tools.ToolArgs(JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!));

    static void EveryCode(string model, LateralCode code)
    {
        var engine = Fresh(model, out var work);
        try
        {
            var name = code.Kind == LateralCodes.Wind ? "CPM-W" : "CPM-EQ";
            var values = code.Name == "ASCE 7-22" && code.Kind == LateralCodes.Seismic ? ""","values":{"SDS":"1.0","SD1":"0.6"}""" : "";
            var result = Call(engine, "set_lateral_load", $$"""{"name":"{{name}}","kind":"{{code.Kind.ToLowerInvariant()}}","code":"{{code.Name}}"{{values}}}""");
            Check(!result.IsError, $"the tool failed: {result.Text[..Math.Min(300, result.Text.Length)]}");
            var r = SdbSave.Save(work, engine.Model, work);
            Console.WriteLine($"  {code.Kind} {code.Name}: {(r.Written ? "WRITTEN" : "refused: " + string.Join("; ", r.Refused))}");
            Check(r.Written || r.Refused.Count > 0, "dropped: nothing written, nothing refused");
            Check(r.Written || r.Refused.Any(x => x.Contains(code.Name, StringComparison.Ordinal)), "refused without naming the code: " + string.Join("; ", r.Refused));
            // The one code whose every default SAP2000's own saves show (D05 on the pile model, x001 to x004 on another) is
            // written, as SAP2000's record and not as joint loads.
            if (code.Kind == LateralCodes.Wind && code.Name == "ASCE 7-16")
            {
                Check(r.Written, "ASCE 7-16 wind was not written: " + string.Join("; ", r.Refused));
                var back = ProgramModel.Open(work).Section(1);
                Check(back.Field("AutoWindLoads")?.Items?.Count == 1, "no auto wind record");
                Check(!r.Saved!.PointLoads.Any(l => l.Pattern == name), "the Engine's story forces were written as joint loads");
            }
        }
        finally { File.Delete(work); }
    }

    /// <summary>D05 (sap-cmd2, SAP2000 26.3, 2026-12-06): pattern CPM-WA added to the pile model, ASCE 7-16 picked in the
    /// Load Patterns form with its defaults and Create All Cases. Its first record (case 1, angle 0) is the one checked:
    /// the Engine's wind at case 1 is written on a fresh copy of P01 and its record compared byte for byte.</summary>
    static void D05(string dir)
    {
        var saved = Path.Combine(dir, "D05.sdb");
        var pile = new[] { Path.Combine(dir, "..", "big-test", "pile", "P01.sdb"), Path.Combine(dir, "..", "big-test", "sap-saves", "pile", "P01.sdb") }.FirstOrDefault(File.Exists);
        if (!File.Exists(saved) || pile is null) return;
        var engine = Fresh(pile, out var work);
        try
        {
            var result = Call(engine, "set_lateral_load", """{"name":"CPM-WA","kind":"wind","code":"ASCE 7-16","values":{"Speed":"70","SpeedUnit":"mph","Exposure":"B","ASCECase":"1"}}""");
            Check(!result.IsError, result.Text);
            var r = SdbSave.Save(work, engine.Model, work);
            Check(r.Written, "not written: " + string.Join("; ", r.Refused));
            var mine = ProgramModel.Open(work).Section(1).Field("AutoWindLoads")!.Items!.Single();
            var sap = ProgramModel.Open(saved).Section(1).Field("AutoWindLoads")!.Items![0];
            Check(Hex(mine) == Hex(sap), $"the record differs from D05's:\n{Hex(mine)}\n{Hex(sap)}");
            // The pattern points at its record (field 5, the second whole number: the wind record's place, 1-based).
            var p = ProgramModel.Open(work).Section(1).Field("LoadPatterns")!.Items!.Single(x => x.Field("Name")?.Text == "CPM-WA");
            Check(BitConverter.ToInt64(p.Items![5].Bytes) == 1L << 32, "the pattern's auto load field is not D05's");
        }
        finally { File.Delete(work); }
    }

    /// <summary>D05's first two records: CPM-WA (case 1, angle 0) and CPM-WA-2 (case 1, angle 90), which SAP2000 numbered
    /// 2 and 3 and whose patterns point at places 1 and 2 of its auto wind list.</summary>
    static void D05Two(string dir)
    {
        var saved = Path.Combine(dir, "D05.sdb");
        var pile = new[] { Path.Combine(dir, "..", "big-test", "pile", "P01.sdb") }.FirstOrDefault(File.Exists);
        if (!File.Exists(saved) || pile is null) return;
        var engine = Fresh(pile, out var work);
        try
        {
            foreach (var (name, angle) in new[] { ("CPM-WA", "0"), ("CPM-WA-2", "90") })
            {
                var result = Call(engine, "set_lateral_load", $$$"""{"name":"{{{name}}}","kind":"wind","code":"ASCE 7-16","values":{"Angle":"{{{angle}}}","Speed":"70","SpeedUnit":"mph","Exposure":"B","ASCECase":"1"}}""");
                Check(!result.IsError, result.Text);
            }
            var r = SdbSave.Save(work, engine.Model, work);
            Check(r.Written, "not written: " + string.Join("; ", r.Refused));
            var mine = ProgramModel.Open(work).Section(1);
            var sap = ProgramModel.Open(saved).Section(1);
            var ours = mine.Field("AutoWindLoads")!.Items!;
            Check(ours.Count == 2, "records: " + ours.Count);
            for (var i = 0; i < 2; i++) Check(Hex(ours[i]) == Hex(sap.Field("AutoWindLoads")!.Items![i]), $"record {i + 1} differs from D05's");
            foreach (var (name, place) in new[] { ("CPM-WA", 1L), ("CPM-WA-2", 2L) })
            {
                var p = mine.Field("LoadPatterns")!.Items!.Single(x => x.Field("Name")?.Text == name);
                var s = sap.Field("LoadPatterns")!.Items!.Single(x => x.Field("Name")?.Text == name);
                Check(BitConverter.ToInt64(p.Items![5].Bytes) == place << 32 && Convert.ToHexString(p.Items[5].Bytes) == Convert.ToHexString(s.Items![5].Bytes), $"{name}'s auto load field is not D05's");
            }
        }
        finally { File.Delete(work); }
    }

    /// <summary>A wind set on a fresh copy of sap-vars' start (kN and m) and compared with the record of a save from it,
    /// field by field and byte by byte. Both saves went through SAP2000's API (AutoWind.SetASCE716), which keeps the code's
    /// word as "ASCE7-16" where the Load Patterns form (D05) and the table (x001) keep "ASCE 7-16": the Engine writes the
    /// form's, so the word is compared only where the save is the table's (<paramref name="word"/>). <paramref name="skip"/>: the bytes of the general block (field 2) and of the
    /// exposure block (field 3) left out, each with its reason at the call.</summary>
    static void Vars(string sapBase, string saved, string json, (int Field, int From, int To)[] skip, bool word = false)
    {
        if (!File.Exists(saved)) return;
        var engine = Fresh(sapBase, out var work);
        try
        {
            var result = Call(engine, "set_lateral_load", json);
            Check(!result.IsError, result.Text);
            var r = SdbSave.Save(work, engine.Model, work);
            Check(r.Written, "not written: " + string.Join("; ", r.Refused));
            var mine = ProgramModel.Open(work).Section(1).Field("AutoWindLoads")!.Items!.Single().Items!;
            var sap = ProgramModel.Open(saved).Section(1).Field("AutoWindLoads")!.Items!.Single().Items!;
            Check(mine.Count == sap.Count && mine[0].Number == sap[0].Number, $"the code number {mine[0].Number} (the save had {sap[0].Number})");
            if (word) Check(mine[1].Text == sap[1].Text, $"the code's word {mine[1].Text} (the save had {sap[1].Text})");
            for (var f = 2; f < mine.Count; f++)
            {
                var x = Bytes(mine[f]); var y = Bytes(sap[f]);
                Check(x.Length == y.Length, $"field {f}: {x.Length} bytes (the save had {y.Length})");
                for (var i = 0; i < x.Length; i++)
                    if (x[i] != y[i] && !skip.Any(k => k.Field == f && i >= k.From && i <= k.To))
                        throw new Exception($"field {f} byte {i}: {x[i]:X2} (the save had {y[i]:X2})\n{Convert.ToHexString(x)}\n{Convert.ToHexString(y)}");
            }
        }
        finally { File.Delete(work); }
    }

    static byte[] Bytes(Value v) => v.Items is { } items ? items.SelectMany(Bytes).ToArray() : v.Bytes;

    static string Hex(Value v) => v.Items is { } items ? string.Join("|", items.Select(Hex)) : v.Kind == RecordLayouts.Kind.Text ? v.Text
        : v.Kind == RecordLayouts.Kind.Int32 ? v.Number.ToString(System.Globalization.CultureInfo.InvariantCulture) : Convert.ToHexString(v.Bytes);

    static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
}
