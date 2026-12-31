using System.Globalization;
using System.Text.Json;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.CsiTables;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>Column rebar on every shape SAP2000 gives it to, beam rebar and steel joists, against SAP2000 26.3's own saves of
/// 2026-12-23 (DC, DC2: PropFrame.SetRebarColumn on a rectangle, a circle, a trapezoid, a tube, a pipe and a tee; DJ: joist type
/// words by table; C1b holds P1's beam rebar and Standard joist). CPM_SAP_SAVES26 = a folder with P01.sdb (and Model-B as
/// S00-26.sdb) and those files; no .sdb is in the repo, so without it nothing here runs.</summary>
static class SdbConcreteRebarTests
{
    const string Column = "FRAME SECTION PROPERTIES 02 - CONCRETE COLUMN", Beam = "FRAME SECTION PROPERTIES 03 - CONCRETE BEAM", Joists = "FRAME SECTION PROPERTIES 10 - STEEL JOIST GENERAL";

    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static Value Section(ProgramModel m, string name) => m.Section(1).Field("FrameSections")!.Items!.Single(s => s.Field("Name")!.Text == name);
    static string Concrete(ProgramModel m, string name) { using var ms = new MemoryStream(); RecordReader.Write(Section(m, name).Field("Concrete")!, ms); return Convert.ToHexString(ms.ToArray()); }

    static string Show(Dictionary<string, List<Dictionary<string, string>>> t, string table, string section) => string.Join("; ", t.GetValueOrDefault(table, []).Where(r => r.GetValueOrDefault("SectionName") == section)
        .Select(r => string.Join(" ", r.Where(kv => kv.Key != "SectionName").OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + (double.TryParse(kv.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v.ToString("G12", CultureInfo.InvariantCulture) : kv.Value)))));

    static Dictionary<string, List<Dictionary<string, string>>> Tables(string sdb) => CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(sdb)).Text);

    static void Run(ICsiLink link, string tool, object args) => HandModel.Tools[tool].Invoke(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, link);

    /// <summary>Edits a copy of the file with the Engine's tools, saves it, and hands over what the save said and its tables.</summary>
    static void Saved(string sdb, Action<OfflineEtabs> edit, Action<string, Dictionary<string, List<Dictionary<string, string>>>, OfflineEtabs> check)
    {
        var work = Path.Combine(Path.GetTempPath(), "cpm-rebar-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
        File.Copy(sdb, work);
        try
        {
            var engine = new OfflineEtabs();
            engine.Replace((ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model, "");
            edit(engine);
            string said;
            try { said = engine.SaveIntoOpenedFile() ?? ""; } catch (Exception x) { said = x.Message; }
            check(said, Tables(work), engine);
        }
        finally { File.Delete(work); }
    }

    static string ConcreteOf(OfflineEtabs e) => e.Model.FrameSections.First(f => f.Shape == "Concrete Rectangular" && DefineTables.Rebar(e.Model, f.Name) is not null).Material;

    public static IEnumerable<(string, Action)> All()
    {
        var folder = Environment.GetEnvironmentVariable("CPM_SAP_SAVES26") ?? "";
        foreach (var file in new[] { "P01.sdb", "S00-26.sdb" }.Select(f => Path.Combine(folder, f)).Where(File.Exists))
        {
            var f = Path.GetFileName(file);
            yield return ($"sdb rebar: new sections' rebar is written, a beam's with its covers and areas, a column's in a circle, with a spiral and along its sides ({f})", () => Saved(file, e =>
            {
                var concrete = ConcreteOf(e);
                void Add(string name, string kind) => Run(e, "define_frame_section", new { name, kind, depth = 0.6, width = 0.4, material = concrete });
                void Bars(string section, object values) => Run(e, "define_frame_rebar", new { section, values });
                Add("CPM-RB", "beam"); Bars("CPM-RB", new { TYPE = "Beam", COVERTOP = "0.07", COVERBOTTOM = "0.08", ATI = "0.0011", ATJ = "0.0012", ABI = "0.0013", ABJ = "0.0014" });
                Add("CPM-RB0", "beam");
                Add("CPM-RS", "column"); Bars("CPM-RS", new { PATTERN = "C-12", TRANSREINF = "SPIRAL", COVER = "0.05", DESIGNCHECK = "CHECK", CONFINEBARSPACING = "0.12" });
                Add("CPM-RR", "column"); Bars("CPM-RR", new { PATTERN = "R-4-5", TRANSREINF = "SPIRAL", NUMCONFINEBARS3 = "3", NUMCONFINEBARS2 = "2" });
            }, (said, t, _) =>
            {
                Check(said.StartsWith("Saved", StringComparison.Ordinal), said);
                Check(!said.Contains("ot proven", StringComparison.Ordinal), said);
                var beam = Show(t, Beam, "CPM-RB");
                Check(beam.StartsWith("BotCover=0.08 BotLeftArea=0.0013 BotRghtArea=0.0014 ", StringComparison.Ordinal) && beam.EndsWith("TopCover=0.07 TopLeftArea=0.0011 TopRghtArea=0.0012", StringComparison.Ordinal), "beam: " + beam);
                Check(Show(t, Beam, "CPM-RB0").Contains("TopCover=0.06 TopLeftArea=0", StringComparison.Ordinal) && Show(t, Column, "CPM-RB0") == "", "a beam as the Engine starts it: " + Show(t, Beam, "CPM-RB0"));
                var spiral = Show(t, Column, "CPM-RS");
                Check(spiral.Contains("LatReinf=Spiral NumBarsCirc=12", StringComparison.Ordinal) && spiral.Contains("ReinfConfig=Circular ReinfType=Check SpacingC=0.12", StringComparison.Ordinal) && !spiral.Contains("NumCBars", StringComparison.Ordinal), "spiral: " + spiral);
                var sides = Show(t, Column, "CPM-RR");
                Check(sides.Contains("LatReinf=Ties NumBars2Dir=5 NumBars3Dir=4 NumCBars2=2 NumCBars3=3", StringComparison.Ordinal), "a spiral along the sides is ties, as DC-R4: " + sides);
            }));
            yield return ($"sdb rebar: a column made a beam and back, and its bars put in a circle, are written; the Engine shows the file's own bars ({f})", () => Saved(file, e =>
            {
                var concrete = ConcreteOf(e);
                Run(e, "define_frame_section", new { name = "CPM-RC", kind = "column", depth = 0.6, width = 0.4, material = concrete });
                Run(e, "define_frame_section", new { name = "CPM-RD", kind = "beam", depth = 0.6, width = 0.4, material = concrete });
                Check((e.SaveIntoOpenedFile() ?? "").StartsWith("Saved", StringComparison.Ordinal), "first save");
                Run(e, "define_frame_rebar", new { section = "CPM-RC", values = new { TYPE = "Beam", COVERTOP = "0.05", ABI = "0.002" } });
                Run(e, "define_frame_rebar", new { section = "CPM-RD", values = new { TYPE = "Column", PATTERN = "C-10", TRANSREINF = "TIES" } });
            }, (said, t, e) =>
            {
                Check(said.StartsWith("Saved", StringComparison.Ordinal), said);
                Check(Show(t, Column, "CPM-RC") == "" && Show(t, Beam, "CPM-RC").Contains("BotLeftArea=0.002", StringComparison.Ordinal), "column made a beam: " + Show(t, Beam, "CPM-RC"));
                Check(Show(t, Beam, "CPM-RD") == "" && Show(t, Column, "CPM-RD").Contains("NumBarsCirc=10", StringComparison.Ordinal), "beam made a column: " + Show(t, Column, "CPM-RD"));
                var opened = SdbModel.Read(ProgramFile.Read(file), "x");
                foreach (var r in Tables(file).GetValueOrDefault(Column, []).Where(r => r["ReinfConfig"] == "Rectangular" && opened.FrameSections.Exists(x => x.Name == r["SectionName"] && x.Shape == "Concrete Rectangular")))
                    Check(DefineTables.Rebar(opened, r["SectionName"]) is { } b && b["PATTERN"] == $"R-{r["NumBars3Dir"]}-{r["NumBars2Dir"]}" && b["CONFINEBARSPACING"] == r["SpacingC"], r["SectionName"] + " does not show the file's bars");
            }));
            yield return ($"sdb joists: a type SAP2000 has no word for is Envelope as SAP2000 reads it, a joist is changed in its place and one is deleted ({f})", () => Saved(file, e =>
            {
                var steel = e.Model.Materials.First(m => m.Type.Equals("Steel", StringComparison.OrdinalIgnoreCase)).Name;
                void Joist(string name, string type)
                {
                    Run(e, "define_table_rows", new { table = DefineTables.SapJoistGeneral, name, rows = new[] { new { Material = steel, Color = "Red", JoistType = type, Depth = "0.254", UnitWt = "0.0074", AnalysisI33 = "1.2E-05", MomCap = "2", ShearCap = "1", MinSpan = "2.4", MaxSpan = "4.8" } } });
                    Run(e, "define_table_rows", new { table = DefineTables.SapFrameGeneral, name, rows = new[] { new { Shape = "Joist" } } });
                }
                Joist("CPM-JK", "KCS"); Joist("CPM-JG", "Envelope");
                var first = e.SaveIntoOpenedFile() ?? "";
                Check(first.StartsWith("Saved", StringComparison.Ordinal), first);
                Run(e, "define_table_rows", new { table = DefineTables.SapJoistGeneral, name = "CPM-JK", rows = new[] { new { Material = steel, Color = "Red", JoistType = "Standard", Depth = "0.3", UnitWt = "0.0074", AnalysisI33 = "1.5E-05" } } });
                Run(e, "define_table_rows", new { table = DefineTables.SapJoistData, name = "CPM-JK", rows = new[] { new { SpanLength = "3", TLCap = "0.8", LLDeflCap = "0.7", I33 = "8E-06" } } });
                Run(e, "delete_definition", new { kind = "frame_section", name = "CPM-JG" });
            }, (said, t, _) =>
            {
                Check(said.StartsWith("Saved", StringComparison.Ordinal), said);
                Check(Show(t, Joists, "CPM-JK").Contains("Depth=0.3 JoistType=Standard", StringComparison.Ordinal) && Show(t, "FRAME SECTION PROPERTIES 11 - STEEL JOIST DATA", "CPM-JK").Contains("SpanLength=3", StringComparison.Ordinal), "changed: " + Show(t, Joists, "CPM-JK"));
                Check(Show(t, Joists, "CPM-JG") == "", "the deleted joist's own row stayed");
            }));
        }
        if (!File.Exists(Path.Combine(folder, "DC2.sdb"))) yield break;
        yield return ("sdb rebar: a round column's bars along its sides are refused by name, as SAP2000 refuses them (DC-C2)", () =>
        {
            // The command itself says so since 2026-12-24, before any save.
            var said = "";
            try
            {
                Saved(Path.Combine(folder, "P01.sdb"), e =>
                {
                    Run(e, "define_frame_shape", new { name = "CPM-RO", shape = "Concrete Circle", material = ConcreteOf(e), dims = new { D = 0.7 } });
                    Run(e, "define_frame_rebar", new { section = "CPM-RO", values = new { PATTERN = "R-4-4" } });
                }, (text, _, _) => said = text);
            }
            catch (Exception x) { said = x.Message; }
            Check(!said.StartsWith("Saved", StringComparison.Ordinal) && said.Contains("CPM-RO", StringComparison.Ordinal) && said.Contains("stand in a circle", StringComparison.Ordinal), said);
        });
        string At(string name) => Path.Combine(folder, name);
        yield return ("sdb rebar: columns in a circle, with a spiral, along the sides and a beam's areas are SAP2000's records byte for byte (CPM_SAP_SAVES26)", () =>
        {
            var (dc, dc2, p01, c1b) = (ProgramModel.Open(At("DC.sdb")), ProgramModel.Open(At("DC2.sdb")), ProgramModel.Open(At("P01.sdb")), ProgramModel.Open(At("C1b.sdb")));
            string After(string file, string section, Action<SdbEdits> edit) { var m = ProgramModel.Open(At(file)); edit(new SdbEdits(m)); return Concrete(m, section); }
            void Circle(SdbEdits e, string s, bool spiral) => e.SetCircularColumnRebar(s, "A615Gr60", "A615Gr60", 0.05, 12, "#9", "#4", 0.12, false, spiral);
            const string Plain = "TRANSVERSE BEAMS"; // a rectangle with SAP2000's own start, as DC-R1 to R4 and DC-Z1, Z2 were before the call
            Check(After("DC.sdb", Plain, e => Circle(e, Plain, false)) == Concrete(dc, "DC-R2"), "DC-R2");
            Check(After("DC.sdb", Plain, e => Circle(e, Plain, true)) == Concrete(dc, "DC-R3") && Concrete(dc, "DC-R3") == Concrete(dc, "DC-Z2"), "DC-R3, DC-Z2");
            Check(After("DC.sdb", Plain, e => e.SetColumnRebar(Plain, "A615Gr60", "A615Gr60", 0.05, 4, 5, "#9", "#4", 0.12, 2, 3, false)) == Concrete(dc, "DC-R1") && Concrete(dc, "DC-R4") == Concrete(dc, "DC-Z1"), "DC-R1, R4, Z1");
            Check(After("DC.sdb", "DC-C3", e => Circle(e, "DC-C3", true)) == Concrete(dc2, "DC-C3"), "DC2's DC-C3");
            Check(After("DC.sdb", "DC-R1", e => Circle(e, "DC-R1", true)) == Concrete(dc2, "DC-R1"), "DC2's DC-R1");
            Check(After("P01.sdb", "LONGITUDAL BEAMS", e => e.SetBeamRebar("LONGITUDAL BEAMS", "A615Gr60", "A615Gr60", 0.071, 0.083, (0.0011, 0.0013, 0.0012, 0.0014))) == Concrete(c1b, "LONGITUDAL BEAMS"), "C1b's beam");
        });
        yield return ("sdb joists: seven joists made one after another are DJ's joist records byte for byte, each section naming its own place (CPM_SAP_SAVES26)", () =>
        {
            var (m, dj) = (ProgramModel.Open(At("P01.sdb")), ProgramModel.Open(At("DJ.sdb")));
            static List<Value> List(ProgramModel x) => x.Section(1).Field("Joists")!.Items!;
            static string Bytes(Value v) { using var ms = new MemoryStream(); RecordReader.Write(v, ms); return Convert.ToHexString(ms.ToArray()); }
            var e = new SdbEdits(m);
            foreach (var j in List(dj)) e.AddJoistSection(j.Field("Name")!.Text, "A992Fy50", 0.254, 0.0074, 1.2e-5, [], j.Field("Color")!.Number, (2, 1, 2.4, 4.8));
            // SAP2000's import by table also keeps the area it worked out (field 5), which its form leaves 0 (P4).
            foreach (var (mine, sap) in List(m).Zip(List(dj)))
            {
                Array.Clear(sap.Items![5].Bytes);
                Check(Bytes(mine) == Bytes(sap), sap.Field("Name")!.Text);
                var (a, b) = (Section(m, sap.Field("Name")!.Text), Section(dj, sap.Field("Name")!.Text));
                Check(a.Field("Material")!.Number == b.Field("Material")!.Number && a.Items![6].Number == b.Items![6].Number, $"{sap.Field("Name")!.Text}: material {a.Field("Material")!.Number}, place {a.Items![6].Number}");
            }
            e.DeleteFrameSection("DC-JTruss");
            Check(Section(m, "DC-JK").Items![6].Number == 3 && Section(m, "DC-JUser").Items![6].Number == 1, "a deleted joist leaves the later ones' places");
        });
        if (File.Exists(Path.Combine(folder, "J2.sdb"))) yield return ("sdb joists: a joist changed, a joist deleted and beam rebar on a circle and a trapezoid are SAP2000's own (J1, J1b, J2, CPM_SAP_SAVES26)", () =>
        {
            string At(string f) => Path.Combine(folder, f);
            static string Joist(ProgramModel m, string name, params int[] but) { var j = m.Section(1).Field("Joists")!.Items!.Single(x => x.Field("Name")!.Text == name); return string.Join("|", j.Items!.Select((v, i) => but.Contains(i) || v.Items is not null ? "" : v.Kind == Kind.Text ? v.Text : v.Double.ToString("G14", CultureInfo.InvariantCulture))); }
            const double w = 0.0073999999999999995, i33 = 1.1999999999999997E-05, cap = 0.8178123861623813;
            // SAP2000 leaves a Standard joist's capacities (items 14 and 15) in the record of one made Envelope; its export has none (J1).
            // Item 5 is the weight over the material's density: SAP2000 fills it later itself and saves it as 0 at first (P1, C1b).
            var (c1b, j1) = (ProgramModel.Open(At("C1b.sdb")), ProgramModel.Open(At("J1.sdb")));
            var e = new SdbEdits(c1b);
            e.ChangeJoist("JST1", n => e.AddJoistSection(n, "A992Fy50", 0.3, w, i33, [], envelope: (2.4079406146399998, 1.0886217599999999, 3.6576, 7.3152)));
            Check(Joist(c1b, "JST1", 5, 14, 15) == Joist(j1, "JST1", 5, 14, 15), Joist(c1b, "JST1") + " not " + Joist(j1, "JST1"));
            // A Standard joist's unused spans, moment and shear are what SAP2000 starts a new one with (J1b): not in its tables.
            var (c, j1b) = (ProgramModel.Open(At("C1b.sdb")), ProgramModel.Open(At("J1b.sdb")));
            e = new SdbEdits(c);
            e.AddJoistSection("JST2", "A992Fy50", 0.4, w, i33, [new(2.438, cap, cap, 8.199999999999998E-06)]);
            e.DeleteFrameSection("JST1");
            int[] unused = [5, 10, 11, 12, 13];
            Check(Joist(c, "JST2", unused) == Joist(j1b, "JST2", unused), Joist(c, "JST2") + " not " + Joist(j1b, "JST2"));
            Check(Section(c, "JST2").Items![6].Number == 1 && Section(j1b, "JST2").Items![6].Number == 1, "the joist left names its place");
            var (p, j2) = (ProgramModel.Open(At("P01.sdb")), ProgramModel.Open(At("J2.sdb")));
            e = new SdbEdits(p);
            e.AddCircleSection("J2-CIRC", "TRANSVERSE BEAMS", 0.8); e.AddTrapezoidSection("J2-TRAP", "TRANSVERSE BEAMS", 0.7, 0.5, 0.3);
            foreach (var s in new[] { "J2-CIRC", "J2-TRAP" })
            {
                e.SetBeamRebar(s, "A615Gr60", "A615Gr60", 0.05, 0.06, (0.0011, 0.0013, 0.0012, 0.0014));
                Check(Concrete(p, s) == Concrete(j2, s), s + ": " + Concrete(p, s) + " not " + Concrete(j2, s));
            }
        });
        yield return ("sdb rebar: the column, beam and joist tables read as SAP2000 exported them (DC, DC2, C1b, DJ, CPM_SAP_SAVES26)", () =>
        {
            foreach (var save in new[] { "DC", "DC2", "C1b", "DJ" })
            {
                var (read, sap) = (Tables(At(save + ".sdb")), CsiTableText.Parse(File.ReadAllText(At(save + ".$2k"))));
                foreach (var table in new[] { Column, Beam, Joists, "FRAME SECTION PROPERTIES 11 - STEEL JOIST DATA" })
                {
                    Check(read.GetValueOrDefault(table, []).Count == sap.GetValueOrDefault(table, []).Count, $"{save} {table}: {read.GetValueOrDefault(table, []).Count} rows, SAP2000 {sap.GetValueOrDefault(table, []).Count}");
                    foreach (var r in sap.GetValueOrDefault(table, [])) Check(Show(read, table, r["SectionName"]) == Show(sap, table, r["SectionName"]), $"{save}: {Show(read, table, r["SectionName"])} / {Show(sap, table, r["SectionName"])}");
                }
            }
        });
    }
}
