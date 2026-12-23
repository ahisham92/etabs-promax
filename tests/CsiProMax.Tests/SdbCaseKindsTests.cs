using CsiProMax.CsiTables;
using CsiProMax.ProgramFiles;
using Tables = System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<System.Collections.Generic.Dictionary<string, string>>>;

/// <summary>Load case and vehicle kinds the Engine refused to write into a .SDB until 2026-12-23, on SAP2000's own saves (CPM_SAP_SAVES26).</summary>
static partial class SdbSaves26Tests
{
    /// <summary>A save with its tables changed: written, read again, and what the save says is not proven.</summary>
    static (Tables Back, ProgramModel Model, string Says) Changed(string folder, string from, Action<Tables> change)
    {
        var output = Path.Combine(Path.GetTempPath(), $"cpm-kind-{Guid.NewGuid():N}.sdb");
        try
        {
            static Tables Read(string sdb) => CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(sdb)).Text);
            var tables = Read(Path.Combine(folder, from + ".sdb"));
            change(tables);
            var r = SdbSave.Save(Path.Combine(folder, from + ".sdb"), tables, output);
            if (!r.Written || r.Refused.Count > 0) throw new Exception("refused: " + string.Join("; ", r.Refused.Take(4)));
            return (Read(output), ProgramModel.Open(output), string.Join("; ", r.NotProven));
        }
        finally { File.Delete(output); }
    }

    static Dictionary<string, string> R(params (string Key, string Value)[] fields) => fields.ToDictionary(f => f.Key, f => f.Value, StringComparer.OrdinalIgnoreCase);

    static void Add(Tables t, string table, params Dictionary<string, string>[] rows) { if (t.TryGetValue(table, out var had)) had.AddRange(rows); else t[table] = [.. rows]; }

    static Value CaseOf(ProgramModel m, string name) => m.Section(1).Field("LoadCases")!.Items!.Single(c => c.Field("Name")!.Text == name);

    public static IEnumerable<(string, Action)> CaseKinds()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAP_SAVES26") is not { Length: > 0 } folder) yield break;
        const string cases = "LOAD CASE DEFINITIONS", loads = "CASE - STATIC 1 - LOAD ASSIGNMENTS", limits = "AUTO COMBINATION OPTION DATA 02 - USER DATA";
        static void Nonlinear(Tables t, string name)
        {
            Add(t, cases, R(("Case", name), ("Type", "NonStatic"), ("InitialCond", "Zero")));
            Add(t, loads, R(("Case", name), ("LoadType", "Load pattern"), ("LoadName", "DEAD"), ("LoadSF", "1")));
        }
        yield return ("sdb case kinds: a nonlinear static case in a file with no modal case names none (CPM_SAP_SAVES26)", () =>
        {
            var (_, model, _) = Changed(folder, "P01", t =>
            {
                foreach (var table in t.Values) table.RemoveAll(r => r.GetValueOrDefault("Case") == "MODAL");
                Nonlinear(t, "CPM-NM");
            });
            if (BitConverter.ToInt32(CaseOf(model, "CPM-NM").Items![6].Bytes, 4) != 0) throw new Exception("it names a modal case");
        });
        yield return ("sdb case kinds: a hyperstatic case on a nonlinear static one is refused with SAP2000's own reason (CPM_SAP_SAVES26)", () =>
        {
            try { Changed(folder, "P01", t => { Nonlinear(t, "CPM-NM"); Add(t, cases, R(("Case", "CPM-HY"), ("Type", "Hyperstatic"), ("BaseCase", "CPM-NM"))); }); }
            catch (Exception ex) when (ex.Message.Contains("only a linear static base case", StringComparison.Ordinal)) { return; }
            throw new Exception("not refused");
        });
        yield return ("sdb case kinds: a case taken out of the automatic combinations, another put in, one deleted (y002) (CPM_SAP_SAVES26)", () =>
        {
            var (back, model, _) = Changed(folder, "P01", t =>
            {
                t[limits].RemoveAll(r => r["LSType"] == "Strength" && r["LCName"] == "Live");
                Add(t, limits, R(("DesignType", "Steel"), ("LSType", "Deflection"), ("LCName", "Bollard")));
            });
            Equal("rows", "Deflection DEAD, Deflection Live, Deflection Bollard, Strength DEAD".Split(", ").Order().Aggregate((a, b) => a + ", " + b), string.Join(", ", back[limits].Select(r => r["LSType"] + " " + r["LCName"]).Order()));
            var live = model.Section(1).Field("LoadCases")!.Items!.FindIndex(c => c.Field("Name")!.Text == "Live");
            if (model.Section(1).Field("ComboOptions")!.Items![0].Field("LimitStates")!.Items![0].Field("CaseSelection")!.Items![live].Items![1].Number != 1) throw new Exception("Live's entry is not 1, as y002 has it");
        });
        yield return ("sdb case kinds: P1's HL-93K given loads as a general vehicle is the record SAP2000 made of it, PP2's (CPM_SAP_SAVES26)", () =>
        {
            Value Vehicle(ProgramModel m) => m.Section(1).Field("BridgeMisc")!.Field("Vehicles")!.Items!.Single();
            var sap = ProgramModel.Open(Path.Combine(folder, "PP2.sdb"));
            var model = ProgramModel.Open(Path.Combine(folder, "P1.sdb"));
            var had = Vehicle(sap).Field("Axles")!.Items!.Select(a => (double[])[a.Field("Uniform")!.Double, a.Field("Axle")!.Double, a.Field("MinDistance")!.Double, a.Field("MaxDistance")!.Double]).ToList();
            string[] kinds = ["Leading Load", "Fixed Length", "Variable Length", "Trailing Load"];
            new SdbEdits(model).SetGeneralVehicle("CPM-HL93", [.. had.Select((a, i) => new SdbEdits.VehicleLoad(kinds[i], a[0], a[1], a[2], a[3]))], false);
            if (Bytes(Vehicle(model)) != Bytes(Vehicle(sap))) throw new Exception("the vehicle is not PP2's: " + Where(Vehicle(model), Vehicle(sap), ""));
        });
        yield return ("sdb case kinds: the Engine's own loads of HL-93K are SAP2000's (PP2) (CPM_SAP_SAVES26)", () =>
        {
            var sap = ProgramModel.Open(Path.Combine(folder, "PP2.sdb")).Section(1).Field("BridgeMisc")!.Field("Vehicles")!.Items!.Single();
            var (_, model, _) = Changed(folder, "P01", t => Add(t, "VEHICLES 1 - STANDARD VEHICLES", R(("VehName", "CPM-V2"), ("Type", "HL-93K"), ("ScaleFactor", "2"))));
            var mine = model.Section(1).Field("BridgeMisc")!.Field("Vehicles")!.Items!.Single(v => v.Field("Name")!.Text == "CPM-V2");
            foreach (var (a, b) in mine.Field("Axles")!.Items!.Zip(sap.Field("Axles")!.Items!))
                for (var i = 0; i < a.Items!.Count; i++)
                {
                    var want = b.Items![i].Kind == RecordLayouts.Kind.Double ? b.Items[i].Double * (i is 1 or 2 ? 2 : 1) : b.Items[i].Number;
                    var have = a.Items[i].Kind == RecordLayouts.Kind.Double ? a.Items[i].Double : a.Items[i].Number;
                    if (Math.Abs(want - have) > 1e-9) throw new Exception($"field {i}: {have} for {want}");
                }
        });
        yield return ("sdb case kinds: frequencies added to a power spectral density case, and a steady state case from a nonlinear one (CPM_SAP_SAVES26)", () =>
        {
            const string psd = "CASE - POWER SPECTRAL DENSITY ";
            var (back, _, says) = Changed(folder, "V5", t =>
            {
                t[cases].Single(r => r["Case"] == "CPM-PSD")["ModalCase"] = "MODAL";
                Add(t, psd + "3 - ADDED FREQUENCIES GENERAL", R(("Case", "CPM-PSD"), ("AddMFreq", "Yes"), ("AddMDev", "Yes"), ("AddSpFreq", "Yes")));
                Add(t, psd + "4 - ADDED FREQUENCY DEVIATIONS", R(("Case", "CPM-PSD"), ("Deviation", "0.05")), R(("Case", "CPM-PSD"), ("Deviation", "-0.05")));
                Add(t, psd + "5 - ADDED SPECIFIED FREQUENCIES", R(("Case", "CPM-PSD"), ("Frequency", "7.5")));
            });
            Equal("deviations", "0.05 -0.05", string.Join(" ", back[psd + "4 - ADDED FREQUENCY DEVIATIONS"].Select(r => r["Deviation"])));
            if (!says.Contains("CPM-PSD", StringComparison.Ordinal)) throw new Exception("not named as not proven: " + says);
        });
    }
}
