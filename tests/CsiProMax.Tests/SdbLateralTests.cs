using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Lateral;
using CsiProMax.ProgramFiles;

/// <summary>
/// set_lateral_load on a SAP2000 model (SAP2000 bug 1 of the 0.4.113 every-command test, Ehab 2026-12-07: 54 code loads
/// silently dropped on the pile model and Model-B). Every seismic and wind code the tool offers on a SAP2000 model is set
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
            yield return ("sdb lateral: ASCE 7-16 seismic at D04's values gives SAP2000's own record (CPM_SAP_CMD2)", () => D04(cmd2));
            yield return ("sdb lateral: ASCE 7-16 seismic R, Omega, Cd, I, TL and eccentricity round trip, nothing else moves (CPM_SAP_CMD2)", () => D04Derived(cmd2));
            yield return ("sdb lateral: two ASCE 7-16 winds at D05's first two give SAP2000's own two records, numbered (CPM_SAP_CMD2)", () => D05Two(cmd2));
        }
        // P12 (2026-12-14): SAP2000 26.3's table import of each wind code at its defaults on a fresh P01, one pattern each.
        // CPM_SAP_P12 = P12.sdb, CPM_SAP_P01 = its start. SAP2000 numbered its records from 8 (bytes 2 to 5 of field 2).
        if (Environment.GetEnvironmentVariable("CPM_SAP_P12") is { Length: > 0 } p12 && File.Exists(p12)
            && Environment.GetEnvironmentVariable("CPM_SAP_P01") is { Length: > 0 } p01 && File.Exists(p01))
            foreach (var (code, word) in new[] { ("ASCE 7-05", "ASCE7-05"), ("ASCE 7-10", "ASCE7-10"), ("ASCE 7-16", "ASCE 7-16") })
                yield return ($"sdb lateral: {code} wind at SAP2000's defaults is P12's record (CPM_SAP_P12)", () => P12Wind(p01, p12, code, word));
        // P14 (2026-12-14): P12 with each code's own values moved (Tonf, m). The Engine has no Eurocode turbulence factor
        // (SAP2000's 1 is written; P14 has 0.95): its 8 bytes are not compared.
        if (Environment.GetEnvironmentVariable("CPM_SAP_P14") is { Length: > 0 } p14 && File.Exists(p14)
            && Environment.GetEnvironmentVariable("CPM_SAP_P01") is { Length: > 0 } p01b && File.Exists(p01b))
        {
            yield return ("sdb lateral: Eurocode 1 2005 wind at P14's values is P14's record but its turbulence (CPM_SAP_P14)", () => P12Wind(p01b, p14, "Eurocode 1 2005", "EUROCODE1 2005",
                """{"Angle":"30","Cpw":"0.9","Cpl":"0.6","Speed":"40","SpeedUnit":"m/s","Terrain":"III","Co":"1.1","CsCd":"0.95","Rho":"1.2"}""", 114 + 18 + 469 - 18));
            // P14b: the window's ASCE 7-22 (2x(+e1)) and IS 875-2015 importance 1.30. The Engine has no across-wind Cps (P14b's
            // 0.7 and 0.4, general block bytes 79 to 94) and the window, not the table, cleared byte 191 of an IS record.
            if (Environment.GetEnvironmentVariable("CPM_SAP_P14B") is { Length: > 0 } p14b && File.Exists(p14b))
            {
                yield return ("sdb lateral: ASCE 7-22 wind at P14b's values is P14b's record but its across-wind Cps (CPM_SAP_P14B)", () => P12Wind(p01b, p14b, "ASCE 7-22", "ASCE 7-22",
                    """{"Angle":"0","Cpw":"0.9","Cpl":"0.6","Speed":"120","SpeedUnit":"mph","Exposure":"C","Ke":"0.95","Kzt":"1.1","G":"0.9","Kd":"0.9","ASCECase":"2","ASCEe1":"0.2","ASCEe2":"0.15"}""", 79, 16));
                yield return ("sdb lateral: IS 875:2015 wind with importance 1.30 is P14b's record but byte 191 the window cleared (CPM_SAP_P14B)", () => P12Wind(p01b, p14b, "IS 875:2015", "IS 875-2015",
                    """{"Angle":"30","Cpw":"0.9","Cpl":"0.6","Speed":"44","SpeedUnit":"m/s","Category":"3","k1":"1.07","k3":"1.1","k4":"1.3"}""", 96 + 18 + 191));
            }
            foreach (var (code, word) in new[] { ("IS 875:1987", "IS875 1987"), ("IS 875:2015", "IS 875-2015") })
                yield return ($"sdb lateral: {code} wind at P14's values is P14's record (CPM_SAP_P14)", () => P12Wind(p01b, p14, code, word,
                    """{"Angle":"30","Cpw":"0.9","Cpl":"0.6","Speed":"44","SpeedUnit":"m/s","Category":"3","k1":"1.07","k3":"1.1"}"""));
        }
        // Every-command rerun 2026-12-15: a code changed on a pattern that has one, a second auto load, seismic beside wind.
        // SAP2000 26.3's P1 (2026-12-14) keeps 17 auto seismic and 8 auto wind loads side by side, each pattern's place in its
        // own list in field 5 (seismic the first whole number, wind the second) and one running number for both lists.
        if (Environment.GetEnvironmentVariable("CPM_SAP_P01") is { Length: > 0 } p01c && File.Exists(p01c))
            yield return ("sdb lateral: a changed code takes the old load's place, a second seismic and a wind sit beside it, as in P1 (CPM_SAP_P01)", () => Places(p01c));
        // P1's CPM-W-USER: User Loads wind with no loads.
        if (Environment.GetEnvironmentVariable("CPM_SAP_P1") is { Length: > 0 } p1 && File.Exists(p1)
            && Environment.GetEnvironmentVariable("CPM_SAP_P01") is { Length: > 0 } p01d && File.Exists(p01d))
            yield return ("sdb lateral: User Loads wind with no loads is P1's CPM-W-USER record (CPM_SAP_P1)", () => P12Wind(p01d, p1, "User Loads", "USER", "{}", diaphragm: 116));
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
            // ASCE 7-16 seismic: x006 (table import, then Ss 1.5 and S1 0.6 by the API; Fa and Fv 1 as the table gave them).
            // SAP2000 numbered it 3 (bytes 2 to 5) and keeps 0 at byte 46 of a record its table made, 1 from the form and API.
            yield return ("sdb lateral: ASCE 7-16 seismic at x006's values gives SAP2000's own record (CPM_SAP_VARS)", () => Vars(sapBase, Path.Combine(vars, "x006.sdb"),
                """{"name":"EQX","kind":"seismic","code":"ASCE 7-16","values":{"Period":"Program Calc","System":"Steel moment frame","SiteClass":"B","Ss":"1.5","S1":"0.6","Fa":"1","Fv":"1"}}""",
                [(2, 2, 5), (2, 46, 46)], list: "AutoSeismicLoads"));
            // ASCE 7-10 wind at x002's values: ASCE 7-16's record but for the code's number and word and byte 22 (the table's 1).
            yield return ("sdb lateral: ASCE 7-10 wind at x002's values is x002's record with ASCE 7-10's number and word (CPM_SAP_VARS)", () => Vars(sapBase, Path.Combine(vars, "x002.sdb"),
                """{"name":"WIND1","kind":"wind","code":"ASCE 7-10","values":{"Speed":"60","SpeedUnit":"mph","Exposure":"C","ASCECase":"5"}}""",
                [(2, 2, 5), (2, 22, 22)], number: 19));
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
            // ASCE 7-22 needs SDS and SD1 for the Engine's own forces: SAP2000's defaults, the values P18b's record keeps (2026-12-16).
            var values = code.Name == "ASCE 7-22" && code.Kind == LateralCodes.Seismic ? ""","values":{"SDS":"1.93","SD1":"1.45"}""" : "";
            var result = Call(engine, "set_lateral_load", $$"""{"name":"{{name}}","kind":"{{code.Kind.ToLowerInvariant()}}","code":"{{code.Name}}"{{values}}}""");
            Check(!result.IsError, $"the tool failed: {result.Text[..Math.Min(300, result.Text.Length)]}");
            var r = SdbSave.Save(work, engine.Model, work);
            Console.WriteLine($"  {code.Kind} {code.Name}: {(r.Written ? "WRITTEN" : "refused: " + string.Join("; ", r.Refused))}");
            Check(r.Written || r.Refused.Count > 0, "dropped: nothing written, nothing refused");
            Check(r.Written || r.Refused.Any(x => x.Contains(code.Name, StringComparison.Ordinal)), "refused without naming the code: " + string.Join("; ", r.Refused));
            // Every seismic code SAP2000 26.3's P1 save of 2026-12-14 shows at its defaults is written as SAP2000's own record
            // (SdbEdits.SetAutoSeismicSaved), and ASCE 7-16 at SAP2000's defaults (LateralCodes.SapDefaults).
            if (code.Kind == LateralCodes.Seismic && (code.Name == "ASCE 7-16" || SdbEdits.SeismicCodesSaved.Contains(LateralCodes.Sap2000[code.Kind + "|" + code.Name])))
            {
                Check(r.Written, $"{code.Name} seismic was not written: " + string.Join("; ", r.Refused));
                var back = ProgramModel.Open(work).Section(1);
                Check(back.Field("AutoSeismicLoads")?.Items?.Count == 1, "no auto seismic record");
            }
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

    const string D04Values = """{"name":"CPM-EQA","kind":"seismic","code":"ASCE 7-16","values":{"Period":"Program Calc","Dir":"X","System":"Steel moment frame","SiteClass":"B","Ss":"2.29","S1":"0.869","R":"8","Omega":"3","Cd":"5.5","I":"1","TL":"8","Ecc":"0.05"}}""";

    static string? PileOf(string dir) => new[] { Path.Combine(dir, "..", "big-test", "pile", "P01.sdb") }.FirstOrDefault(File.Exists);

    static Value SeismicSaved(string pile, string json, out Value back)
    {
        var engine = Fresh(pile, out var work);
        try
        {
            var result = Call(engine, "set_lateral_load", json);
            Check(!result.IsError, result.Text);
            var r = SdbSave.Save(work, engine.Model, work);
            Check(r.Written, "not written: " + string.Join("; ", r.Refused));
            back = ProgramModel.Open(work).Section(1);
            return back.Field("AutoSeismicLoads")!.Items!.Single();
        }
        finally { File.Delete(work); }
    }

    /// <summary>D04 (sap-cmd2, SAP2000 26.3): CPM-EQA on the pile model, ASCE 7-16 picked in the Load Patterns form with
    /// its defaults. set_lateral_load at those values gives D04's record byte for byte, and the pattern points at it.</summary>
    static void D04(string dir)
    {
        var saved = Path.Combine(dir, "D04.sdb");
        if (!File.Exists(saved) || PileOf(dir) is not { } pile) return;
        var mine = SeismicSaved(pile, D04Values, out var back);
        var sap = ProgramModel.Open(saved).Section(1).Field("AutoSeismicLoads")!.Items!.Single();
        Check(Hex(mine) == Hex(sap), $"the record differs from D04's:\n{Hex(mine)}\n{Hex(sap)}");
        var p = back.Field("LoadPatterns")!.Items!.Single(x => x.Field("Name")?.Text == "CPM-EQA");
        Check(BitConverter.ToInt64(p.Items![5].Bytes) == 1, "the pattern's auto load field is not D04's");
    }

    /// <summary>R, Omega, Cd, I, TL and the eccentricity, which no save changes, derived from their neighbours
    /// (SdbEdits.SetAutoSeismicAsce716): written at other values, the record differs from D04's values only at those
    /// six places, each holding its value, and every other list of the file is the same.</summary>
    static void D04Derived(string dir)
    {
        if (PileOf(dir) is not { } pile) return;
        var a = SeismicSaved(pile, D04Values, out var backA);
        var b = SeismicSaved(pile, D04Values.Replace("\"R\":\"8\"", "\"R\":\"6\"").Replace("\"Omega\":\"3\"", "\"Omega\":\"2.5\"").Replace("\"Cd\":\"5.5\"", "\"Cd\":\"5\"")
            .Replace("\"I\":\"1\"", "\"I\":\"1.25\"").Replace("\"TL\":\"8\"", "\"TL\":\"6\"").Replace("\"Ecc\":\"0.05\"", "\"Ecc\":\"0.1\""), out var backB);
        var expected = new Dictionary<(int Field, int At), double> { [(12, 24)] = 6, [(12, 48)] = 6, [(12, 56)] = 2.5, [(12, 64)] = 5, [(12, 72)] = 1.25, [(2, 63)] = 0.1 };
        for (var f = 0; f < a.Items!.Count; f++)
        {
            var x = Bytes(a.Items[f]); var y = Bytes(b.Items![f]);
            Check(x.Length == y.Length, $"field {f} changed length");
            for (var i = 0; i < x.Length; i++)
            {
                if (!expected.Keys.Any(k => k.Field == f && i >= k.At && i < k.At + 8)) Check(x[i] == y[i], $"field {f} byte {i} moved");
            }
        }
        foreach (var ((f, at), v) in expected) Check(BitConverter.ToDouble(Bytes(b.Items![f]), at) == v, $"field {f} byte {at} is not {v}");
        // The file's other lists are the same (the pattern's own list and its new load case hold new GUIDs).
        var la = backA.Items!; var lb = backB.Items!;
        Check(la.Count == lb.Count, "the lists differ in number");
        for (var k = 0; k < la.Count; k++) if (la[k].Name is not ("AutoSeismicLoads" or "LoadPatterns" or "LoadCases")) Check(Hex(la[k]) == Hex(lb[k]), $"list {la[k].Name ?? k.ToString()} differs");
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
    static void Vars(string sapBase, string saved, string json, (int Field, int From, int To)[] skip, bool word = false, string list = "AutoWindLoads", long? number = null)
    {
        if (!File.Exists(saved)) return;
        var engine = Fresh(sapBase, out var work);
        try
        {
            var result = Call(engine, "set_lateral_load", json);
            Check(!result.IsError, result.Text);
            var r = SdbSave.Save(work, engine.Model, work);
            Check(r.Written, "not written: " + string.Join("; ", r.Refused));
            var mine = ProgramModel.Open(work).Section(1).Field(list)!.Items!.Single().Items!;
            var sap = ProgramModel.Open(saved).Section(1).Field(list)!.Items!.Single().Items!;
            Check(mine.Count == sap.Count && mine[0].Number == (number ?? sap[0].Number), $"the code number {mine[0].Number} (the save had {sap[0].Number})");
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

    static void P12Wind(string p01, string p12, string code, string word, string values = """{"Speed":"70","SpeedUnit":"mph","Exposure":"B","ASCECase":"5"}""", int skip = -1, int skipLength = 8, int diaphragm = 0)
    {
        var engine = Fresh(p01, out var work);
        try
        {
            var result = Call(engine, "set_lateral_load", $$$"""{"name":"CPM-W","kind":"wind","code":"{{{code}}}","values":{{{values}}}}""");
            Check(!result.IsError, result.Text);
            var r = SdbSave.Save(work, engine.Model, work);
            Check(r.Written, "not written: " + string.Join("; ", r.Refused));
            var mine = ProgramModel.Open(work).Section(1).Field("AutoWindLoads")!.Items!.Single().Items!;
            // P12 as a whole is not read here (it was made before its AASHTO records had a layout), so the record
            // is found in its bytes: 08 "AutoWind", format 14, the code's number and word, then the rest of the record.
            var data = CsiProMax.ProgramFiles.ProgramFile.Read(p12).Data;
            var head = new List<byte> { 8 }; head.AddRange(System.Text.Encoding.ASCII.GetBytes("AutoWind")); head.AddRange(BitConverter.GetBytes(14));
            head.AddRange(BitConverter.GetBytes((int)mine[0].Number)); head.Add((byte)word.Length); head.AddRange(System.Text.Encoding.ASCII.GetBytes(word));
            var at = data.AsSpan().IndexOf(head.ToArray());
            Check(at >= 0, $"P12 has no {word} record");
            // The general block, then each record's header (01, its class's length and name, its format) and its bytes.
            var x = new List<byte>(Bytes(mine[2]));
            foreach (var r2 in mine.Skip(3)) { x.Add(1); x.Add((byte)r2.Class!.Length); x.AddRange(System.Text.Encoding.ASCII.GetBytes(r2.Class)); x.AddRange(BitConverter.GetBytes((int)r2.Format)); x.AddRange(Bytes(r2)); }
            var y = data.AsSpan(at + head.Count, x.Count + diaphragm).ToArray();
            // P1's model has the diaphragm D1, whose own values the exposure block lists first, in lists that are empty on P01:
            // past them (the speed at 155 on P01, 155 + 116 on P1) every byte is compared; the lists themselves are not.
            if (diaphragm > 0) y = [.. y.AsSpan(0, 114 + 150), .. y.AsSpan(114 + 150 + diaphragm)];
            for (var i = 0; i < x.Count; i++)
                if (x[i] != y[i] && i is not (>= 2 and <= 5) && !(diaphragm > 0 && i is >= 114 and < 114 + 150) && !(i == 22 && code == "ASCE 7-16") && !(skip >= 0 && i >= skip && i < skip + skipLength))
                    throw new Exception($"byte {i} after the word: {x[i]:X2} (P12 had {y[i]:X2})");
        }
        finally { File.Delete(work); }
    }

    static void Places(string p01)
    {
        var engine = Fresh(p01, out var work);
        try
        {
            void Set(string json)
            {
                var result = Call(engine, "set_lateral_load", json);
                Check(!result.IsError, result.Text);
                var r = SdbSave.Save(work, engine.Model, work);
                Check(r.Written, "not written: " + string.Join("; ", r.Refused));
                // The Engine reads the saved file again before the next command, as after every save.
                engine = new OfflineEtabs((ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model);
            }
            Set("""{"name":"CPM-EQ","kind":"seismic","code":"ASCE 7-16"}""");
            Set("""{"name":"CPM-EQ","kind":"seismic","code":"UBC 97"}""");
            Set("""{"name":"CPM-W","kind":"wind","code":"ASCE 7-16"}""");
            Set("""{"name":"CPM-EQ2","kind":"seismic","code":"IBC 2012"}""");
            var root = ProgramModel.Open(work).Section(1);
            var seismic = root.Field("AutoSeismicLoads")!.Items!;
            var wind = root.Field("AutoWindLoads")!.Items!;
            Check(seismic.Select(x => x.Items![1].Text).SequenceEqual(["UBC97", "IBC2012"]), "seismic loads: " + string.Join(", ", seismic.Select(x => x.Items![1].Text)));
            Check(wind.Select(x => x.Items![1].Text).SequenceEqual(["ASCE 7-16"]), "wind loads: " + string.Join(", ", wind.Select(x => x.Items![1].Text)));
            int Number(Value x) => BitConverter.ToInt32(x.Items![2].Bytes, 2);
            // Each names its pattern by place, and a new pattern goes second: CPM-EQ2, CPM-W, CPM-EQ (SAP2000 drops the loads otherwise, EN4 2026-12-22).
            Check(Number(seismic[0]) == 4 && Number(wind[0]) == 3 && Number(seismic[1]) == 2, $"numbers {Number(seismic[0])} {Number(wind[0])} {Number(seismic[1])} (4, 3, 2: the patterns' own places)");
            long Place(string name) => BitConverter.ToInt64(root.Field("LoadPatterns")!.Items!.Single(x => x.Field("Name")?.Text == name).Items![5].Bytes);
            Check(Place("CPM-EQ") == 1 && Place("CPM-EQ2") == 2 && Place("CPM-W") == 1L << 32, $"places {Place("CPM-EQ")} {Place("CPM-EQ2")} {Place("CPM-W")}");
        }
        finally { File.Delete(work); }
    }

    static byte[] Bytes(Value v)
    {
        // As the file has them, a list with its count too: the record's own fields one after another.
        using var ms = new MemoryStream();
        foreach (var x in v.Items ?? [v]) RecordReader.Write(x, ms);
        return ms.ToArray();
    }

    static string Hex(Value v) => v.Items is { } items ? string.Join("|", items.Select(Hex)) : v.Kind == RecordLayouts.Kind.Text ? v.Text
        : v.Kind == RecordLayouts.Kind.Int32 ? v.Number.ToString(System.Globalization.CultureInfo.InvariantCulture) : Convert.ToHexString(v.Bytes);

    static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
}
