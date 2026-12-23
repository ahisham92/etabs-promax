using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;

/// <summary>
/// Ehab's SAP2000 24 field test (issue #802, 2026-12-15), the codes and functions part: SAP2000 24's API has no
/// AutoSeismic.SetASCE716 or SetASCE716_1, the Sine's read-back threw "same key already added", read_pack_comments was
/// counted as failed in a --no-pack run, and set_cable_tendon_shape was not run in the scratch SAP2000.
/// </summary>
static class Sap24CodeTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static string Src(string path) => File.ReadAllText(Path.Combine(SourceText.Root(), path));

    /// <summary>A SAP2000 whose AutoSeismic has no SetASCE716 or SetASCE716_1 (SAP2000 24), and no SetIBC2006 either.</summary>
    public sealed class Sap24Api
    {
        public List<string> Log { get; } = new();
        public PatternsApi LoadPatterns { get; }
        public Sap24Api() => LoadPatterns = new(this);

        public sealed class PatternsApi(Sap24Api o)
        {
            public SeismicApi AutoSeismic { get; } = new(o);
        }

        public sealed class SeismicApi(Sap24Api o)
        {
            public int SetNone(string Name) { o.Log.Add("none " + Name); return 0; }
            public int SetUserCoefficient(string Name, int DirFlag, double Eccen, bool UserZ, double TopZ, double BottomZ, double C, double K) { o.Log.Add("user " + Name); return 0; }
        }
    }

    static (SafeMemory Link, Sap24Api Api, MemoryEtabs Inner) Sap24()
    {
        var inner = new MemoryEtabs();
        var api = new Sap24Api();
        return (new SafeMemory(inner, program: CsiProgram.Sap2000) { Api = api }, api, inner);
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("SAP2000 24 (Ehab, issue #802): the ASCE 7-16 seismic calls its API lacks are found in its own API, not from a list of versions", () =>
        {
            var (link, _, _) = Sap24();
            var missing = SapLateral.Missing(link, "LoadPatterns.AutoSeismic.SetASCE716_1", "LoadPatterns.AutoSeismic.SetASCE716", "LoadPatterns.AutoSeismic.SetNone");
            Check(missing.SequenceEqual(["LoadPatterns.AutoSeismic.SetASCE716_1", "LoadPatterns.AutoSeismic.SetASCE716"]), "SAP2000 24 lacks both ASCE 7-16 calls and has SetNone: " + string.Join(", ", missing));
            // A SAP2000 that has them (the tests' SAP2000 26) lacks none.
            var (has, _, _) = CsiToolsTests.Model(CsiProgram.Sap2000);
            Check(SapLateral.Missing(has, "LoadPatterns.AutoSeismic.SetASCE716_1", "LoadPatterns.AutoSeismic.SetASCE716").Count == 0, "SAP2000 26 has both calls");
            // A link with no API behind it (the demo model) is not a version that lacks the call.
            Check(SapLateral.Missing(new MemoryEtabs(), "LoadPatterns.AutoSeismic.SetASCE716").Count == 0, "no API is not a missing call");
        });

        yield return ("SAP2000 24: set_lateral_load takes ASCE 7-16 seismic through SAP2000's own tables when its API has no Set call for it; any other missing call is refused by name", () =>
        {
            var (link, _, _) = Sap24();
            Check(SapLateral.MayGoByTables("Seismic", "ASCE 7-16") && !SapLateral.MayGoByTables("Wind", "ASCE 7-16") && !SapLateral.MayGoByTables("Seismic", "IBC2006") && SapLateral.MayGoByTables("Seismic", "ASCE 7-22"),
                "only ASCE 7-16 seismic and the codes with no Set call may go by the tables");
            Check(SapLateral.SetCode(link, "EQ", "Seismic", "ASCE 7-16") is null, "ASCE 7-16 seismic in SAP2000 24 goes the tables' way (null: no Set call to use)");
            var said = "";
            try { SapLateral.SetCode(link, "EQ", "Seismic", "IBC2006"); }
            catch (EtabsException ex) { said = ex.Message; }
            Check(said.Contains(OlderProgram.Marker, StringComparison.Ordinal) && said.Contains("LoadPatterns.AutoSeismic.SetIBC2006", StringComparison.Ordinal) && said.Contains("(22.0.0)", StringComparison.Ordinal),
                "a code whose call this version lacks, and which was never asked about a save, is refused by name and version: " + said);
        });

        yield return ("SAP2000 24: the engineer is asked before ASCE 7-16 seismic may go in through the tables (they save the model first)", () =>
        {
            Dictionary<string, JsonElement> Args(string json) => JsonDocument.Parse(json).RootElement.EnumerateObject().ToDictionary(x => x.Name, x => x.Value.Clone());
            var was = CsiProMax.Csi.Program;
            try
            {
                CsiProMax.Csi.Program = CsiProgram.Sap2000;
                var args = Args("""{"name":"EQ","kind":"seismic","code":"ASCE 7-16"}""");
                Check(CsiProMax.Tools.OutputPaths.SavesBeforeLateral("set_lateral_load", args), "ASCE 7-16 seismic is asked about");
                var why = CsiProMax.Tools.OutputPaths.AlwaysAskReason("set_lateral_load", args) ?? "";
                Check(why.Contains("saves the model", StringComparison.Ordinal) && why.Contains("If you say no", StringComparison.Ordinal), "the question says what is saved: " + why);
                Check(!CsiProMax.Tools.OutputPaths.SavesBeforeLateral("set_lateral_load", Args("""{"name":"W","kind":"wind","code":"ASCE 7-16"}""")), "ASCE 7-16 wind has its call: not asked");
            }
            finally { CsiProMax.Csi.Program = was; }
        });

        yield return ("SAP2000 24: add_seismic_load refuses ASCE 7-16 by name and version before it changes anything, and points to set_lateral_load", () =>
        {
            var (link, _, inner) = Sap24();
            var before = inner.LoadPatterns().Count;
            var said = "";
            try { ProgramTools.Chat(CsiProgram.Sap2000).First(t => t.Name == "add_seismic_load").Run(JsonDocument.Parse("""{"name":"CPM-ELFY","direction":"y","r":8,"omega":3,"cd":5.5,"ss":1.0,"s1":0.4,"site_class":"D"}""").RootElement.Clone(), link); }
            catch (EtabsException ex) { said = ex.Message; }
            Check(said.Contains(OlderProgram.Marker, StringComparison.Ordinal) && said.Contains("SetASCE716_1", StringComparison.Ordinal) && said.Contains("set_lateral_load", StringComparison.Ordinal), "refused by name: " + said);
            Check(inner.LoadPatterns().Count == before && !inner.LoadPatterns().Any(p => p.Name == "CPM-ELFY"), "no pattern was made before the refusal");
            Check(SkipAudit.Allowed(SkipAudit.Of(said)), "the field test lists it as not in this version, not as a failure");
        });

        yield return ("SAP2000 24 field steps: ASCE 7-16 and every code of the sweep are not tested with the reason when the version lacks the call", () =>
        {
            var steps = Src("src/CsiProMax.Assistant/Field/CsiFieldSteps.cs");
            Check(steps.Contains("TV(\"add_seismic_load\", \"\"\"{\"name\":\"CPM-ELFY\"", StringComparison.Ordinal), "add_seismic_load ASCE 7-16");
            Check(steps.Contains("TV(\"set_lateral_load\", \"\"\"{\"name\":\"CPM-AUTO-S\",\"code\":\"ASCE 7-16\",\"values\":{\"R\":\"6\"}}", StringComparison.Ordinal), "set_lateral_load ASCE 7-16 R 6");
            Check(steps.Contains("TV(\"set_lateral_load\", $$\"\"\"{\"name\":\"{{pattern}}\"", StringComparison.Ordinal) && !steps.Contains("if (live && OlderProgram.IsOlder(link))", StringComparison.Ordinal), "the sweep, on every version");
            Check(CsiFieldSteps.SapOlderThan26("24.0.0") && !CsiFieldSteps.SapOlderThan26("26.3.0") && !CsiFieldSteps.SapOlderThan26("") && CsiFieldSteps.SapOlderThan26("v24"[1..]), "SAP2000 24 is older than SAP2000 26's forms");
        });

        yield return ("SAP2000 24: a table field list with a name twice or blank never throws 'same key already added' in the function read-back", () =>
        {
            var fields = new[] { "Name", "", "", "StepsPerCyc", "name" };
            var col = CsiProMax.Assistant.Sap2000.SapFieldSteps.FieldIndex(fields);
            Check(col["Name"] == 0 && col[""] == 1 && col["StepsPerCyc"] == 3 && col.Count == 3, "each name at its first place");
            var list = CsiProMax.Assistant.Sap2000.SapFieldSteps.FieldList(fields);
            Check(list.Contains("(blank)", StringComparison.Ordinal) && list.Contains("given more than once: Name, (blank)", StringComparison.Ordinal), "the list says what came: " + list);
            var src = Src("src/CsiProMax.Assistant/Sap2000/SapFieldSteps.cs");
            Check(!src.Contains("t.Fields.Select((f, i) => (f, i)).ToDictionary", StringComparison.Ordinal), "no ToDictionary on a field list SAP2000 gave");
            var csi = Src("src/CsiProMax.Assistant/Field/CsiFieldSteps.cs");
            Check(csi.Contains("sinePreview?[\"parameters\"]", StringComparison.Ordinal) && csi.Contains("|| sapOlder)", StringComparison.Ordinal), "SAP2000 24's Sine is previewed and a missing period named");
        });

        yield return ("SAP2000 24 field test: read_pack_comments in a --no-pack run is left out with the run's reason, not counted as failed", () =>
        {
            var panel = Src("src/CsiProMax.Assistant/Field/PanelFieldSteps.cs");
            var at = panel.IndexOf("if (ctx.NoPack) NotTested(\"read_pack_comments\", ctx.LeftOutWhy);", StringComparison.Ordinal);
            Check(at > 0 && at < panel.IndexOf("NotTested(\"read_pack_comments\", \"the pack it would read was not written", StringComparison.Ordinal), "--no-pack is told first");
            Check(SkipAudit.Allowed(SkipAudit.Of(FieldContext.NoPackWhy)) && !SkipAudit.Allowed(SkipAudit.Of("the pack it would read was not written (see export_pack above)")), "only the run's own reason is allowed");
        });

        yield return ("SAP2000 24 field test: set_cable_tendon_shape runs in the scratch SAP2000 too, so its closing check finds it run", () =>
        {
            var objects = Src("src/CsiProMax.Assistant/Sap2000/SapObjectsRoundTrip.cs");
            var check = objects.IndexOf("public static void Check(FieldContext ctx)", StringComparison.Ordinal);
            Check(check > 0 && objects.IndexOf("ctx.Refused(\"set_cable_tendon_shape\"", check, StringComparison.Ordinal) > check
                && objects.IndexOf("TendonObj.SetTendonData\");", check, StringComparison.Ordinal) > check, "the scratch part runs it");
            Check(objects.IndexOf("ctx.Refused(\"set_cable_tendon_shape\"", check, StringComparison.Ordinal) < objects.IndexOf("ctx.Tool(\"draw_sap_object\", new JsonObject { [\"kind\"] = kind, [\"delete\"] = true", check, StringComparison.Ordinal),
                "before the drawn objects are deleted");
            // The cable's refusal the step waits for, as the tool says it in a live SAP2000.
            var (link, _, _) = Sap24();
            var said = "";
            try { ProgramTools.Chat(CsiProgram.Sap2000).First(t => t.Name == "set_cable_tendon_shape").Run(JsonDocument.Parse("""{"kind":"cable","objects":["1"],"cable_type":"Undeformed Relative Length","value":1.01}""").RootElement.Clone(), link); }
            catch (ToolInputException ex) { said = ex.Message; }
            Check(said.Contains("Cable data", StringComparison.OrdinalIgnoreCase), "the live cable refusal: " + said);
        });
    
        yield return ("SAP2000 24: the program's own Sine is given by SetSine's own parameters (SineP, SineSteps, SineCycles, SineAmp), and the Modeler's Sine has 8 steps a cycle or more", () =>
        {
            // SAP2000 24's own API list in Ehab's field test (issue #802, 2026-12-15): SetSine(String Name, Double SineP,
            // Int32 SineSteps, Int32 SineCycles, Double SineAmp).
            var v = CsiFieldSteps.OwnSineValues(["Name", "SineP", "SineSteps", "SineCycles", "SineAmp"]);
            Check(v is not null && (double)v!["SineP"]! == 0.5 && (int)v["SineSteps"]! == 8 && (int)v["SineCycles"]! == 2 && (int)v["SineAmp"]! == 1 && v.Count == 4, "the four parameters: " + v?.ToJsonString());
            Check(CsiFieldSteps.OwnSineValues(["Name", "A", "B", "SineSteps", "SineCycles", "SineAmp"]) is null, "two parameters left over: named, not guessed");
            Check(CsiFieldSteps.OwnSineValues(["Name", "SineP", "SineSteps"]) is null, "no cycles or amplitude: named, not guessed");
            var csi = Src("src/CsiProMax.Assistant/Field/CsiFieldSteps.cs");
            Check(csi.IndexOf("if (ownSine is not null)", StringComparison.Ordinal) is var at and > 0 && at < csi.IndexOf("ctx.Skip(\"tool define_function, the program's own Sine\"", StringComparison.Ordinal), "tested by its own parameters before it is named");
            // SAP2000 24's import log: "StepsPerCyc cannot be less than 8; record skipped", so the read-back found no Sine.
            foreach (var f in CsiProMax.Assistant.Sap2000.SapFieldSteps.Functions.Where(f => f.Values.ContainsKey("StepsPerCyc")))
            {
                var steps = int.Parse(f.Values["StepsPerCyc"]);
                Check(steps >= 8, $"{f.Name}: {steps} steps a cycle (SAP2000 24 skips fewer than 8)");
                Check(f.Points.Length == steps * int.Parse(f.Values["NumCycles"]) + 1, $"{f.Name}: a point a step");
            }
        });
    }
}
