using CsiProMax.Model;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.ProgramFiles;

/// <summary>The SAP2000 26.3 saves of 2026-12-22 (Ahmed's PC, pc-captures/tonight/results/SAPSAVES26), each a copy of P01 (S12b of
/// P22a) with one change made in the window or by SAP2000's tables. The Engine's edit of the model before must give what
/// SAP2000 saved (the file's own save log, GUIDs and window state aside), and the file must read as its .$2k has it.
/// CPM_SAP_SAVES26 = a folder with P01.sdb, P22a.sdb and the S*.sdb and S*.$2k files.</summary>
static partial class SdbSaves26Tests
{
    [System.Text.RegularExpressions.GeneratedRegex("[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}")]
    private static partial System.Text.RegularExpressions.Regex Guids();

    public static IEnumerable<(string, Action)> All()
    {
        // Q9 (2026-12-23): SAP2000 26.3 closed when the form of an ASCE 7-22 spectrum the Engine had written as vertical was opened. SAP2000's
        // own form has Horizontal alone in that list (Q9b), so a vertical one is never written.
        yield return ("a code spectrum's choice SAP2000's own form does not have is refused by name, and AS 1170 without a site class is E", () =>
        {
            if (SapFunctionRecords.Of("Function - Response Spectrum - ASCE 7-22")!.Places.First(p => p.Column == "Direction").Words!.Values.Contains("Vertical")) throw new Exception("ASCE 7-22 vertical is written again.");
            const string table = "Function - Response Spectrum - AS 1170 2007";
            var m = CsiProMax.S2k.S2kReader.Read($"TABLE:  \"{table.ToUpperInvariant()}\"\n   Name=SA-4   FuncDamp=0.05   SiteClass=D   ProbFact=1.3   HazFact=0.09   StPerFact=0.77   StDucFact=2\n   Name=SA-5   FuncDamp=0.05   ProbFact=1.3   HazFact=0.09   StPerFact=0.77   StDucFact=2\n\nEND TABLE DATA\n", "AS").Model;
            var classes = string.Join(" ", new[] { "SA-4", "SA-5" }.Select(n => SapFunctions.Parameters(m, table, n).GetValueOrDefault("SiteClass", "none")));
            if (classes != "D E") throw new Exception("The site classes read are " + classes);
            if (SapFunctionRecords.All.SelectMany(s => s.Places).FirstOrDefault(p => p.Guessed.Count > 0) is { } guess) throw new Exception($"{guess.Column} has a guessed number.");
        });
        if (Environment.GetEnvironmentVariable("CPM_SAP_SAVES26") is not { Length: > 0 } folder) yield break;
        // Q1 (2026-12-23): one kind of area load or spring a save, each on the save before it, by SAP2000's own tables.
        foreach (var (before, after, list, add) in new (string, string, string, Action<SdbEdits>)[]
        {
            ("Q1d", "Q1e", "AreaGravityLoads", e => e.AddAreaGravity("63", "Q-P", 0.1, 0.2, -1.3)),
            ("Q1e", "Q1f", "AreaTemperatureLoads", e => e.AddAreaTemperature("63", "Q-P", 15, "Temperature", "None")),
            ("Q1f", "Q1g", "AreaUniformToFrameLoads", e => { e.AddAreaToFrame("63", "Q-P", 2, 10, "Two way"); e.AddAreaToFrame("64", "DEAD", 3, 4, "One way"); }),
            ("Q1k", "Q1l", "AreaSprings", e =>
            {
                e.AddAreaSpring("62", new Dictionary<string, string> { ["Type"] = "Simple", ["Stiffness"] = "15.5", ["SimpleType"] = "Compression Only", ["Face"] = "Bottom", ["Dir1Type"] = "Normal To Face", ["NormalDir"] = "Inward" });
                e.AddAreaSpring("63", new Dictionary<string, string> { ["Type"] = "Simple", ["Stiffness"] = "16.5", ["SimpleType"] = "Tension and Compression", ["Face"] = "Top", ["Dir1Type"] = "Normal To Face", ["NormalDir"] = "Outward" });
            }),
            // Q6 (2026-12-23): springs by a link property, along an axis and a vector, and the loads in other systems and by joint patterns.
            ("Q6a", "Q6d", "AreaSprings", e =>
            {
                foreach (var row in new[]
                {
                    "Area=63 Type=Link_Property LinkProp=Q-L2 Face=Bottom Dir1Type=Normal_To_Face NormalDir=Inward Axis2Angle=0", "Area=64 Type=Link_Property LinkProp=Q-L1 Face=Top Dir1Type=Normal_To_Face NormalDir=Outward Axis2Angle=25",
                    "Area=66 Type=Simple Stiffness=11 SimpleType=Tension_and_Compression Face=Bottom Dir1Type=Object_Axes Dir=3", "Area=67 Type=Simple Stiffness=12 SimpleType=Compression_Only Face=Top Dir1Type=Object_Axes Dir=-1",
                    "Area=68 Type=Simple Stiffness=13 SimpleType=Tension_Only Face=2 Dir1Type=Object_Axes Dir=2", "Area=70 Type=Link_Property LinkProp=Q-L2 Face=Bottom Dir1Type=Object_Axes Dir=-3 Axis2Angle=35",
                    "Area=71 Type=Simple Stiffness=14 SimpleType=Tension_and_Compression Face=Bottom Dir1Type=User_Vector CoordSys=GLOBAL VecX=1 VecY=2 VecZ=3", "Area=72 Type=Simple Stiffness=15 SimpleType=Tension_and_Compression Face=Bottom Dir1Type=User_Vector CoordSys=Q-CS VecX=0.1 VecY=0.2 VecZ=0.3",
                    "Area=73 Type=Link_Property LinkProp=Q-L1 Face=Top Dir1Type=User_Vector CoordSys=Object_Local VecX=0 VecY=0.5 VecZ=0.7 Axis2Angle=45",
                })
                {
                    var r = row.Split(' ').Select(x => x.Split('=')).ToDictionary(x => x[0], x => x[1].Replace('_', ' '));
                    e.AddAreaSpring(r["Area"], r);
                }
            }),
            ("Q6d", "Q6e", "AreaTemperatureLoads", e => { e.AddAreaTemperature("63", "Q-P", 3, "Gradient", "None"); e.AddAreaTemperature("64", "DEAD", 16, "Temperature", "Q-J2"); e.AddAreaTemperature("66", "Q-P", 4, "Gradient", "Q-J1"); }),
            ("Q6f", "Q6g", "AreaGravityLoads", e => e.AddAreaGravity("63", "Q-P", 0.1, 0.2, -1.3, "Q-CS")),
            ("Q6f", "Q6g", "AreaUniformToFrameLoads", e =>
            {
                e.AddAreaToFrame("63", "Q-P", 2, 5, "Two way", "Q-CS"); e.AddAreaToFrame("64", "Q-P", 3, 7, "One way");
                e.AddAreaToFrame("66", "Q-P", 4, 11, "One way"); e.AddAreaToFrame("67", "Q-P", 5, 3, "Two way", "Local");
            }),
        })
            if (File.Exists(Path.Combine(folder, before + ".sdb")) && File.Exists(Path.Combine(folder, after + ".sdb")))
                yield return ($"sdb saves26: {list} added to {before} are {after}'s records (CPM_SAP_SAVES26)", () =>
                {
                    var (ours, sap) = (ProgramModel.Open(Path.Combine(folder, before + ".sdb")), ProgramModel.Open(Path.Combine(folder, after + ".sdb")));
                    if (ours.Section(1).Field(list)!.Items is { Count: > 0 }) throw new Exception($"{before} has some already");
                    add(new SdbEdits(ours));
                    static string Said(Value v) => v.Items is { } items ? "[" + string.Join(",", items.Select(Said)) + "]" : v.Bytes is { Length: > 0 } b ? Convert.ToHexString(b) : v.Number.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    var (mine, theirs) = (Said(ours.Section(1).Field(list)!), Said(sap.Section(1).Field(list)!));
                    if (mine != theirs) throw new Exception($"{list}: {mine}\nSAP2000: {theirs}");
                    // And read back, the row SAP2000's own text export has.
                    var table = list switch { "AreaGravityLoads" => "AREA LOADS - GRAVITY", "AreaTemperatureLoads" => "AREA LOADS - TEMPERATURE", "AreaUniformToFrameLoads" => "AREA LOADS - UNIFORM TO FRAME", _ => "AREA SPRING ASSIGNMENTS" };
                    string Rows(string text) => string.Join("\n", CsiProMax.CsiTables.CsiTableText.Parse(text)[table].Select(r => string.Join(" ", r.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value))));
                    var export = Path.Combine(folder, after + ".$2k");
                    if (File.Exists(export) && Rows(SdbModel.S2k(ProgramFile.Read(Path.Combine(folder, after + ".sdb"))).Text) is var read && Rows(File.ReadAllText(export)) is var said && read != said) throw new Exception($"{table} read: {read}\nSAP2000: {said}");
                });
        // Q6f: the in-plane shear let go on edge 2 of area 63 and the direct force on edge 3 of 64, which were the wrong way round until then.
        if (File.Exists(Path.Combine(folder, "Q6e.sdb")) && File.Exists(Path.Combine(folder, "Q6f.sdb")))
            yield return ("sdb saves26: edges released in-plane and direct are Q6f's records (CPM_SAP_SAVES26)", () =>
            {
                var (ours, sap) = (ProgramModel.Open(Path.Combine(folder, "Q6e.sdb")), ProgramModel.Open(Path.Combine(folder, "Q6f.sdb")));
                var e = new SdbEdits(ours);
                e.SetEdgeReleases("63", [(2, "In-plane", 1100)]);
                e.SetEdgeReleases("64", [(3, "Direct", 1200)]);
                static string Of(ProgramModel m) => string.Join("\n", m.Section(1).Field("Areas")!.Items!.Where(a => a.Field("Name")!.Text is "63" or "64").Select(a => Bytes(a.Field("EdgeReleases")!)));
                if (Of(ours) != Of(sap)) throw new Exception($"{Of(ours)}\nSAP2000: {Of(sap)}");
            });
        // DA (2026-12-23): two channels of one size, the second with Include Shear Center Offset in Analysis off, and two angles with
        // legs of two thicknesses, made by SAP2000's table on P01.
        if (File.Exists(Path.Combine(folder, "DA.sdb")))
            yield return ("sdb saves26: new channels, the shear centre offset on and off, and angles of two thicknesses are DA's records (CPM_SAP_SAVES26)", () =>
            {
                const string table = "FRAME SECTION PROPERTIES 01 - GENERAL";
                static Value Section(ProgramModel m, string name) => m.Section(1).Field("FrameSections")!.Items!.Single(x => x.Field("Name")!.Text == name);
                static bool Near(double x, double y) => x == y || Math.Abs(x - y) <= 1e-11 * Math.Max(Math.Abs(x), Math.Abs(y)) || Math.Abs(x - y) < 1e-16;
                // Names, GUIDs and notes aside, every number must be SAP2000's; and field 17, the distance between a double section's parts,
                // where DA has what its double channels and angles had left in the row (0.0063 of DA-DC0; 0 in P4 and P5).
                static void Compare(string name, Value mine, Value sap, string path, List<string> wrong)
                {
                    if (mine.Name is "Notes" or "GUID") return;
                    if (mine.Items is { } x && sap.Items is { } y && x.Count == y.Count) { for (var i = 0; i < x.Count; i++) if (path != "" || i is not (1 or 17)) Compare(name, x[i], y[i], path + "." + i, wrong); return; }
                    if (mine.Kind == RecordLayouts.Kind.Double && sap.Kind == RecordLayouts.Kind.Double ? !Near(mine.Double, sap.Double) : Bytes(mine) != Bytes(sap)) wrong.Add($"{name}{path} {mine.Name}: {(mine.Kind == RecordLayouts.Kind.Double ? mine.Double : mine.Number):R}, SAP2000 {(sap.Kind == RecordLayouts.Kind.Double ? sap.Double : sap.Number):R}");
                }
                var sap = ProgramModel.Open(Path.Combine(folder, "DA.sdb"));
                string[] names = ["DA-CN1", "DA-CN2", "DA-L1", "DA-L2"];
                var rows = CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(Path.Combine(folder, "DA.sdb"))).Text)[table].Where(r => names.Contains(r["SectionName"])).ToList();
                var now = CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(Path.Combine(folder, "P01.sdb"))).Text);
                string[] given = ["SectionName", "Material", "Shape", "t3", "t2", "tf", "tw", "Color", "IncludeSCAn"];
                now[table].AddRange(rows.Select(r => r.Where(x => given.Contains(x.Key)).ToDictionary(x => x.Key, x => x.Value, StringComparer.OrdinalIgnoreCase)));
                var to = Path.Combine(Path.GetTempPath(), $"cpm-da-{Guid.NewGuid():N}.sdb");
                var wrong = new List<string>();
                try
                {
                    var saved = SdbSave.Save(Path.Combine(folder, "P01.sdb"), now, to);
                    if (saved.Refused.Count > 0 || !File.Exists(to)) throw new Exception("refused: " + string.Join("; ", saved.Refused));
                    var made = ProgramModel.Open(to);
                    foreach (var name in names) Compare(name, Section(made, name), Section(sap, name), "", wrong);
                }
                finally { File.Delete(to); }
                // The same with no steel section to copy: from SAP2000's own I record.
                var seeded = ProgramModel.Open(Path.Combine(folder, "P01.sdb"));
                var edit = new SdbEdits(seeded);
                foreach (var r in rows)
                {
                    var code = SdbSave.ShapeCode(r["Shape"])!.Value;
                    edit.AddShapedSection(r["SectionName"], null, code, SdbSave.ShapedFields(code, r)!, Section(sap, r["SectionName"]).Field("Color")!.Number, r["Material"]);
                    if (code == 2) edit.SetShearCentreOffset(r["SectionName"], r["IncludeSCAn"] == "Yes");
                    Compare(r["SectionName"] + " (no steel to copy)", Section(seeded, r["SectionName"]), Section(sap, r["SectionName"]), "", wrong);
                }
                // DA's tubes from that I record too, and the pile's own STEEL PIPE made again beside it (a file with no tube or pipe, Model-B).
                foreach (var r in CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(Path.Combine(folder, "DA.sdb"))).Text)[table].Where(r => r["SectionName"].StartsWith("DA-BX", StringComparison.Ordinal)))
                {
                    edit.AddShapedSection(r["SectionName"], null, 6, SdbSave.ShapedFields(6, r)!, Section(sap, r["SectionName"]).Field("Color")!.Number, r["Material"]);
                    Compare(r["SectionName"] + " (no steel to copy)", Section(seeded, r["SectionName"]), Section(sap, r["SectionName"]), "", wrong);
                }
                foreach (var r in now[table].Where(r => r["Shape"] == "Pipe" && r["SectionName"].StartsWith("STEEL PIPE", StringComparison.Ordinal)).ToList())
                {
                    var own = Section(seeded, r["SectionName"]);
                    edit.AddShapedSection("CPM " + r["SectionName"], null, 7, SdbSave.ShapedFields(7, r)!, own.Field("Color")!.Number, r["Material"]);
                    foreach (var k in new[] { "Shape", "Material", "T3", "Tw", "T2", "Area", "J", "I33", "I22", "As2", "As3", "S33Top", "S22Left", "Z33", "Z22", "R33", "R22", "TimeDependent" })
                        Compare(r["SectionName"] + " (no pipe to copy) ", Section(seeded, "CPM " + r["SectionName"]).Field(k)!, own.Field(k)!, k, wrong);
                }
                if (wrong.Count > 0) throw new Exception(string.Join("; ", wrong));
            });
        // Q2 (2026-12-23): 278 functions of 63 of SAP2000's function tables, each with values and list choices of its own.
        if (File.Exists(Path.Combine(folder, "Q2.sdb")))
            yield return ("sdb saves26: every code's spectrum and generated history reads as Q2 exports it, and the ones added to P01 are Q2's records (CPM_SAP_SAVES26)", () =>
            {
                static Dictionary<string, string> Row(string table, Dictionary<string, string> r) => r
                    // SAP2000's export leaves AS 1170's site class E out (Q9b's SA-5).
                    .Where(x => x.Value.Length > 0 && !(table.Contains("AS 1170", StringComparison.Ordinal) && x.Key == "SiteClass" && x.Value == "E"))
                    .ToDictionary(x => x.Key, x => x.Value, StringComparer.OrdinalIgnoreCase);
                static Dictionary<string, List<Dictionary<string, string>>> Functions(string text) => CsiProMax.CsiTables.CsiTableText.Parse(text).Where(t => SapFunctionRecords.Of(t.Key) is not null)
                    .ToDictionary(t => t.Key, t => t.Value.Select(r => Row(t.Key, r)).Where(r => r["Name"].StartsWith('Q')).ToList(), StringComparer.OrdinalIgnoreCase);
                static string Said(string v) => double.TryParse(v, System.Globalization.CultureInfo.InvariantCulture, out var x) ? x.ToString("G10", System.Globalization.CultureInfo.InvariantCulture) : v;
                static List<string> Lines(Dictionary<string, List<Dictionary<string, string>>> t) => [.. t.SelectMany(kv => kv.Value.Select(r => kv.Key + " " + string.Join(";", r
                    .OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + "=" + Said(x.Value))))).Order(StringComparer.Ordinal)];
                var file = ProgramFile.Read(Path.Combine(folder, "Q2.sdb"));
                var theirs = Functions(File.ReadAllText(Path.Combine(folder, "Q2.$2k")));
                var (a, b) = (Lines(theirs), Lines(Functions(SdbModel.S2k(file).Text)));
                var wrong = a.Except(b).Take(8).Select(x => "SAP2000: " + x).Concat(b.Except(a).Take(8).Select(x => "read: " + x)).ToList();
                var made = ProgramModel.Open(Path.Combine(folder, "P01.sdb"));
                var edit = new SdbEdits(made);
                foreach (var (table, rows) in theirs)
                    foreach (var g in rows.GroupBy(r => r["Name"]))
                    {
                        double[] Of(string k) => [.. g.Select(r => r.TryGetValue(k, out var v) ? double.Parse(v, System.Globalization.CultureInfo.InvariantCulture) : 0)];
                        edit.SetCodedFunction(g.Key, SapFunctionRecords.Of(table)!, g.First(), Of("Time"), Of("Value"), table.Contains("SPECTRUM", StringComparison.Ordinal) ? 0.05 : null);
                    }
                static Dictionary<string, Value> Records(ProgramModel m) => m.Section(1).Field("Functions")!.Items!.Where(f => f.Field("Name")!.Text.StartsWith('Q')).ToDictionary(f => f.Field("Name")!.Text);
                // What SAP2000's own row leaves out (a behaviour factor of an elastic spectrum) keeps whatever was there.
                var given = theirs.SelectMany(t => t.Value.GroupBy(r => r["Name"]).Select(g => (g.Key, Left: SapFunctionRecords.Of(t.Key)!.Places.Where(p => !g.First().ContainsKey(p.Column)).SelectMany(p => Enumerable.Range(p.At, p.Kind == 'd' ? 8 : 4)).ToHashSet()))).ToDictionary(x => x.Key, x => x.Left);
                var (mine, sap) = (Records(made), Records(ProgramModel.Open(file)));
                foreach (var (name, record) in sap)
                {
                    var (x, y) = (SapFunctionRecords.Run(mine[name]), SapFunctionRecords.Run(record));
                    var at = Enumerable.Range(0, Math.Min(x.Length, y.Length)).Where(i => x[i] != y[i] && !given[name].Contains(i)).ToList();
                    if (at.Count > 0) wrong.Add($"{name}: {at.Count} bytes, at {string.Join(" ", at.Take(12))}");
                }
                if (wrong.Count > 0) throw new Exception($"{wrong.Count}: " + string.Join("\n", wrong.Take(40)));
            });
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
        if (File.Exists(Path.Combine(folder, "C1b.sdb")) && File.Exists(Path.Combine(folder, "C1b.$2k")))
        {
            static string Rows(Dictionary<string, List<Dictionary<string, string>>> t, string table) => string.Join("\n", (t.GetValueOrDefault(table) ?? []).Select(r => string.Join(";", r.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value))).Order(StringComparer.Ordinal));
            static Dictionary<string, List<Dictionary<string, string>>> Read(byte[] sdb) => CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(sdb)).Text);
            const string joist = "FRAME SECTION PROPERTIES 10 - STEEL JOIST GENERAL", beam = "FRAME SECTION PROPERTIES 03 - CONCRETE BEAM", column = "FRAME SECTION PROPERTIES 02 - CONCRETE COLUMN";
            yield return ("sdb saves26: a steel joist's material reads as C1b's .$2k has it, and a new joist keeps the material it is given (CPM_SAP_SAVES26)", () =>
            {
                var model = ProgramModel.Open(Path.Combine(folder, "C1b.sdb"));
                Equal("read", Rows(CsiProMax.CsiTables.CsiTableText.Parse(File.ReadAllText(Path.Combine(folder, "C1b.$2k"))), joist), Rows(Read(File.ReadAllBytes(Path.Combine(folder, "C1b.sdb"))), joist));
                // Any joist like JST1 is of the first steel I's material before this, whatever it was given.
                var e = new SdbEdits(model);
                foreach (var material in new[] { "A992Fy50", "A53GrB" }) e.AddJoistSection("J-" + material, material, 0.3, 0.01, 2e-5, [new(3, 1, 1, 1e-5)]);
                var made = Read(model.Write())[joist];
                foreach (var material in new[] { "A992Fy50", "A53GrB" }) Equal(material, material, made.Single(r => r["SectionName"] == "J-" + material)["Material"]);
            });
            yield return ("sdb saves26: a concrete beam's covers and areas read as C1b's .$2k has them, not as a column (CPM_SAP_SAVES26)", () =>
            {
                var (sap, mine) = (CsiProMax.CsiTables.CsiTableText.Parse(File.ReadAllText(Path.Combine(folder, "C1b.$2k"))), Read(File.ReadAllBytes(Path.Combine(folder, "C1b.sdb"))));
                foreach (var table in new[] { beam, column }) Equal(table, Rows(sap, table), Rows(mine, table));
            });
            yield return ("sdb saves26: a file with a concrete beam is saved, and Hide All Grid Lines is written, not passed over (CPM_SAP_SAVES26)", () =>
            {
                var from = Path.Combine(folder, "C1b.sdb");
                var now = Read(File.ReadAllBytes(from));
                foreach (var (table, field, value) in new[] { (beam, "TopCover", "0.09"), ("GRID LINES", "AllVisible", "No") }) now[table].Find(r => r.ContainsKey(field))![field] = value;
                var output = Path.Combine(Path.GetTempPath(), "cpm-beam-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
                try
                {
                    var said = SdbSave.Save(from, now, output);
                    if (!said.Written) throw new Exception(string.Join("; ", said.Refused) + " / " + string.Join("; ", said.Edits));
                    var back = Read(File.ReadAllBytes(output));
                    Equal("beam", "0.09", back[beam].Single()["TopCover"]);
                    Equal("grid", "No", back["GRID LINES"].Find(r => r.ContainsKey("AllVisible"))!["AllVisible"]);
                }
                finally { File.Delete(output); }
            });
        }
        yield return ("sdb saves26: a direct history's additional modal damping, in no SAP2000 save, is said to be not proven (CPM_SAP_SAVES26)", () =>
        {
            var e = new SdbEdits(ProgramModel.Open(Path.Combine(folder, "S06.sdb")));
            e.SetCaseDamping("CPM-LD", new([], null, []), true, "MODAL");
            if (!e.Unproven.Any(x => x.Contains("CPM-LD") && x.Contains("additional modal damping"))) throw new Exception("not proven: " + string.Join("; ", e.Unproven));
        });
        if (File.Exists(Path.Combine(folder, "PP1.sdb")))
            yield return ("sdb saves26: P1's arc by radius, parabola, axial hinge and damper made by table are read as exported, and the two curves made on P01 are P1's (CPM_SAP_SAVES26)", () =>
            {
                var file = ProgramFile.Read(Path.Combine(folder, "PP1.sdb"));
                static string Rows(Dictionary<string, List<Dictionary<string, string>>> t) => string.Join("\n", t.Where(kv => kv.Key == "FRAME CURVE DATA" || kv.Key.StartsWith("LINK PROPERTY DEFINITIONS", StringComparison.Ordinal)
                        || kv.Key.StartsWith("HINGES DEF", StringComparison.Ordinal) && !kv.Key.StartsWith("HINGES DEF 01", StringComparison.Ordinal)
                        || kv.Key == "LOAD PATTERN DEFINITIONS" && kv.Value.RemoveAll(r => r["DesignType"] != "Transportation") > 0)
                    .SelectMany(kv => kv.Value.Select(r => kv.Key + " " + string.Join(";", r.Where(x => x.Value.Length > 0 && x.Key is not ("AssignHinge" or "GUID") && !(x.Key == "DOFType" && kv.Key[..13] is "HINGES DEF 03" or "HINGES DEF 04"))
                        .OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + "=" + x.Value)))).Order(StringComparer.Ordinal));
                Equal("read", Rows(CsiProMax.CsiTables.CsiTableText.Parse(File.ReadAllText(Path.Combine(folder, "PP1.$2k")))), Rows(CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(file).Text)));
                var model = ProgramModel.Open(Path.Combine(folder, "P01.sdb"));
                var e = new SdbEdits(model);
                e.SetFrameCurve("1002", 26.25, 30, 20, 10, CsiProMax.Model.SapCurve.PlanarRadius, 0.5);
                e.SetFrameCurve("1003", 26.75, 28.9, 20, 10, CsiProMax.Model.SapCurve.Parabola);
                static Value Frame(ProgramModel m, string name) => m.Section(1).Field("Frames")!.Items!.Single(f => f.Field("Name")!.Text == name);
                foreach (var name in new[] { "1002", "1003" })
                {
                    var (mine, sap) = (Frame(model, name), Frame(ProgramModel.Open(file), name));
                    if (Bytes(mine.Field("Curve")!) != Bytes(sap.Field("Curve")!)) throw new Exception($"{name}: the curve data is not P1's");
                    double[] Numbers(Value f) => [f.Items![18].Double, .. f.Field("CurvePoints")!.Items!.SelectMany(p => p.Items!.Select(v => v.Double))];
                    var (a, b) = (Numbers(mine), Numbers(sap));
                    if (a.Length != b.Length || a.Zip(b).Any(x => Math.Abs(x.First - x.Second) > 1e-11)) throw new Exception($"{name}: {string.Join(" ", a)} / {string.Join(" ", b)}");
                }
            });
        // Every wind code's own values (W14a and W14b on P12's 31 codes, saved as W14a2 and W14b) and a user wind's forces (W14c on P1).
        if (File.Exists(Path.Combine(folder, "W14a2.sdb")))
        {
            static string Winds(Dictionary<string, List<Dictionary<string, string>>> t) => string.Join("\n", t.Where(kv => kv.Key.StartsWith("AUTO WIND", StringComparison.Ordinal))
                .SelectMany(kv => kv.Value.Where(r => r.Count > 1).Select(r => kv.Key + " " + string.Join(";", r
                    // The export leaves a Mexican wind's angle, Cps and elevations out; SAP2000's form has them.
                    .Where(x => x.Value.Length > 0 && !(kv.Key == "AUTO WIND - MEXICAN" && x.Key is "Angle" or "WindwardCp" or "LeewardCp" or "MaxZ" or "MinZ"))
                    .OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + "=" + (double.TryParse(x.Value, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v.ToString("G12", System.Globalization.CultureInfo.InvariantCulture) : x.Value)))))
                .Concat(t["LOAD PATTERN DEFINITIONS"].Where(r => r["DesignType"] == "Wind").Select(r => r["LoadPat"] + " " + r.GetValueOrDefault("AutoLoad"))).Order(StringComparer.Ordinal));
            foreach (var save in new[] { "W14a2", "W14b", "W14c", "PP1" })
                yield return ($"sdb saves26: {save}'s auto winds read as SAP2000's own tables have them (CPM_SAP_SAVES26)", () =>
                    Equal("read", Winds(CsiProMax.CsiTables.CsiTableText.Parse(File.ReadAllText(Path.Combine(folder, save + ".$2k")))), Winds(CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(Path.Combine(folder, save + ".sdb"))).Text))));
            foreach (var (from, to) in new[] { ("W14b", "W14a2"), ("W14a2", "W14b"), ("PP1", "W14c") })
                yield return ($"sdb saves26: {to}'s auto winds written into {from} are {to}'s records byte for byte (CPM_SAP_SAVES26)", () =>
                {
                    var model = ProgramModel.Open(Path.Combine(folder, from + ".sdb"));
                    var sap = ProgramModel.Open(Path.Combine(folder, to + ".sdb"));
                    var rows = CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(Path.Combine(folder, to + ".sdb"))).Text);
                    var e = new SdbEdits(model);
                    static double Of(Dictionary<string, string> r, string key) => double.Parse(r[key], System.Globalization.CultureInfo.InvariantCulture);
                    foreach (var (table, own) in rows.Where(kv => kv.Key.StartsWith("AUTO WIND - ", StringComparison.Ordinal)))
                        foreach (var r in own)
                            if (table == "AUTO WIND - USER") e.SetAutoWindRow(r["LoadPat"], table, new Dictionary<string, string>(), [new(r["Diaphragm"], Of(r, "FX"), Of(r, "FY"), Of(r, "MZ"), Of(r, "X"), Of(r, "Y"))]);
                            else e.SetAutoWindRow(r["LoadPat"], table, r);
                    var (mine, theirs) = (model.Section(1).Field("AutoWindLoads")!.Items!, sap.Section(1).Field("AutoWindLoads")!.Items!);
                    if (mine.Count != theirs.Count) throw new Exception($"{mine.Count} winds, not {theirs.Count}");
                    var bad = new List<string>();
                    for (var i = 0; i < mine.Count; i++)
                    {
                        var word = theirs[i].Items![1].Text;
                        byte[][] Blocks(Value w) => [w.Items![2].Bytes, w.Items[3].Items![11].Bytes, w.Items[4].Items![4].Bytes];
                        var (a, b) = (Blocks(mine[i]), Blocks(theirs[i]));
                        for (var k = 0; k < 3; k++)
                            for (var n = 0; n < a[k].Length; n++)
                                // Whether the form or a table made it (22), and the pressure SP 20 alone uses (572: in a table's units once its row was sent again); a TS wind's second speed.
                                if (a[k][n] != b[k][n] && !(k == 0 && n == 22) && !(k == 1 && n is >= 572 and < 580) && !(k == 1 && n is >= 363 and < 371 && word == "TS 498-97")) { bad.Add($"{word}: block {k} byte {n}: {a[k][n]:X2}, not {b[k][n]:X2}"); break; }
                        for (var list = 1; list <= 10; list++)
                            if (string.Join(" ", (mine[i].Items![3].Items![list].Items ?? []).Select(v => v.Kind == RecordLayouts.Kind.Double ? v.Double.ToString("G12") : v.Number.ToString())) is var x
                                && string.Join(" ", (theirs[i].Items![3].Items![list].Items ?? []).Select(v => v.Kind == RecordLayouts.Kind.Double ? v.Double.ToString("G12") : v.Number.ToString())) is var y && x != y) bad.Add($"{word}: list {list}: {x}, not {y}");
                        for (var list = 1; list <= 3; list++) if (Bytes(mine[i].Items![4].Items![list]) != Bytes(theirs[i].Items![4].Items![list])) bad.Add($"{word}: skew {list}");
                    }
                    if (bad.Count > 0) throw new Exception(string.Join("; ", bad.Take(12)));
                    // And the file it makes is read again, with the same rows.
                    Equal("written", Winds(rows), Winds(CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(model.Write())).Text)));
                });
        }
        // F1a to F7 of 2026-12-22 evening: the forms' own saves, each made by SAP2000's tables on P01 (F7 on V2).
        if (File.Exists(Path.Combine(folder, "F1a.sdb")))
        {
            static string Rows(Dictionary<string, List<Dictionary<string, string>>> t, params string[] tables) => string.Join("\n", tables.SelectMany(k => (t.GetValueOrDefault(k) ?? [])
                .Select(r => k + " " + string.Join(";", r.Where(x => x.Value.Length > 0 && x.Key != "GUID").OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + "=" + (double.TryParse(x.Value, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v.ToString("G10", System.Globalization.CultureInfo.InvariantCulture) : x.Value))))).Order(StringComparer.Ordinal));
            Dictionary<string, List<Dictionary<string, string>>> Read(string path) => CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(path)).Text);
            Dictionary<string, List<Dictionary<string, string>>> Sap(string name) => CsiProMax.CsiTables.CsiTableText.Parse(File.ReadAllText(Path.Combine(folder, name + ".$2k")));
            // The tables of a save written into the file before it, and what was written read again.
            void Written(string from, string to, params string[] tables)
            {
                var output = Path.Combine(Path.GetTempPath(), $"cpm-{to}-{Guid.NewGuid():N}.sdb");
                try
                {
                    var r = SdbSave.Save(Path.Combine(folder, from + ".sdb"), Read(Path.Combine(folder, to + ".sdb")), output);
                    if (!r.Written) throw new Exception($"{to}'s tables on {from}: refused: {string.Join(" | ", r.Refused.Take(5))}");
                    Equal("written", Rows(Sap(to), tables), Rows(Read(output), tables));
                }
                finally { if (File.Exists(output)) File.Delete(output); }
            }
            string[] curved = ["CONNECTIVITY - FRAME", "FRAME CURVE DATA", "CONNECTIVITY - CABLE", "FRAME DESIGN PROCEDURES", "FRAME LOAD TRANSFER OPTIONS", "FRAME SECTION ASSIGNMENTS"];
            foreach (var save in new[] { "F1a", "F1b" })
                yield return ($"sdb saves26: {save}'s curves made by table are read as curved frames, not cables (CPM_SAP_SAVES26)", () => Equal("read", Rows(Sap(save), curved), Rows(Read(Path.Combine(folder, save + ".sdb")), curved)));
            yield return ("sdb saves26: a curved frame made straight again is F1b's record byte for byte (CPM_SAP_SAVES26)", () =>
            {
                static string Frame(ProgramModel m) => Bytes(m.Section(1).Field("Frames")!.Items!.Single(f => f.Field("Name")!.Text == "CV-PAR"));
                var model = ProgramModel.Open(Path.Combine(folder, "F1a.sdb"));
                new SdbEdits(model).SetFrameStraight("CV-PAR");
                Equal("CV-PAR", Frame(ProgramModel.Open(Path.Combine(folder, "F1b.sdb"))), Frame(model));
            });
            yield return ("sdb saves26: three frames drawn and curved in one save, and one made straight again and curved again, are saved (CPM_SAP_SAVES26)", () =>
            {
                Written("P01", "F1a", curved);
                Written("F1a", "F1b", curved);
                Written("F1b", "F1a", curved);
            });
            string[] cables = ["CONNECTIVITY - CABLE", "CABLE SHAPE DATA", "CABLE SECTION ASSIGNMENTS", "CABLE OUTPUT STATION ASSIGNMENTS"];
            // SAP2000 writes the values not used as 0 and No once a cable uses one; its tensions and sags are iterates.
            string Cables(Dictionary<string, List<Dictionary<string, string>>> t) => string.Join("\n", cables.SelectMany(k => t[k].Select(r => k + " " + string.Join(";", r.Where(x => x.Value is not ("" or "0" or "No") && x.Key != "GUID").OrderBy(x => x.Key, StringComparer.Ordinal)
                .Select(x => x.Key + "=" + (double.TryParse(x.Value, System.Globalization.CultureInfo.InvariantCulture, out var v) ? Math.Round(v, 5).ToString("G6", System.Globalization.CultureInfo.InvariantCulture) : x.Value))))).Order(StringComparer.Ordinal));
            yield return ("sdb saves26: F3's cables on their deformed geometry, by straight frame objects and by sag are read as SAP2000's tables have them, and written into P01 (CPM_SAP_SAVES26)", () =>
            {
                Equal("read", Cables(Sap("F3")), Cables(Read(Path.Combine(folder, "F3.sdb"))));
                var output = Path.Combine(Path.GetTempPath(), $"cpm-F3-{Guid.NewGuid():N}.sdb");
                try
                {
                    var r = SdbSave.Save(Path.Combine(folder, "P01.sdb"), Read(Path.Combine(folder, "F3.sdb")), output);
                    if (!r.Written) throw new Exception("refused: " + string.Join(" | ", r.Refused.Take(5)));
                    Equal("written", Cables(Sap("F3")), Cables(Read(output)));
                    // The points and pieces of each cable, and the bytes of its switches.
                    static Dictionary<string, Value> Of(string path) => ProgramModel.Open(path).Section(1).Field("Frames")!.Items!.Where(f => f.Field("Name")!.Text.StartsWith("CB-", StringComparison.Ordinal)).ToDictionary(f => f.Field("Name")!.Text);
                    var (mine, sap) = (Of(output), Of(Path.Combine(folder, "F3.sdb")));
                    // CB-SAG has no switch: a new cable keeps its pieces along the chord, as SAP2000's API saves one (C03).
                    foreach (var (name, s) in sap.Where(kv => kv.Key != "CB-SAG"))
                    {
                        static double[] Numbers(Value f) => [f.Items![18].Double, f.Items[43].Number, .. f.Field("CurvePoints")!.Items!.SelectMany(p => p.Items!.Select(v => v.Double)), .. f.Items[45].Items!.Select(v => v.Double), f.Items[49].Bytes[^17], f.Field("Cable")!.Items![1].Number];
                        var (a, b) = (Numbers(mine[name]), Numbers(s));
                        if (a.Length != b.Length || a.Zip(b).Any(x => Math.Abs(x.First - x.Second) > 1e-6)) throw new Exception($"{name}: {string.Join(" ", a)} / {string.Join(" ", b)}");
                    }
                }
                finally { if (File.Exists(output)) File.Delete(output); }
            });
            yield return ("sdb saves26: F5's general grid is read as SAP2000's tables have it, and written into P01 record for record (CPM_SAP_SAVES26)", () =>
            {
                string[] grids = ["COORDINATE SYSTEMS", "GENERAL GRIDS", "GRID LINES"];
                Equal("read", Rows(Sap("F5"), grids), Rows(Read(Path.Combine(folder, "F5.sdb")), grids));
                Written("P01", "F5", grids);
                static string System(ProgramModel m) => Bytes(m.Section(1).Field("CoordSystems")!.Items!.Single(c => c.Field("Name")!.Text == "GEN1"));
                var model = ProgramModel.Open(Path.Combine(folder, "P01.sdb"));
                new SdbEdits(model).AddGeneralSystem("GEN1", 0, 0, 0, 0, 0, 0, [new("GA", 0, 0, 0, 12, true, 16711680, 1.5, false, true), new("GB", 6, 0, 6, 12, true, 65280, 1.5, false, false), new("GC", 0, 0, 12, 12, true, 16776960, 1.5, true, true)]);
                Equal("GEN1", System(ProgramModel.Open(Path.Combine(folder, "F5.sdb"))), System(model));
            });
            // F8 (a general grid with a line of the user's colour, a secondary one and an arc), F8b (S09b's CSYS1 turned General by its
            // table) and S5a (GLOBAL turned General in the window), 2026-12-22.
            foreach (var (save, onto) in new[] { ("F8", "P01"), ("F8b", "S09b"), ("S5a", "S5a") }.Where(x => File.Exists(Path.Combine(folder, x.Item1 + ".sdb")) && File.Exists(Path.Combine(folder, x.Item2 + ".sdb"))))
                yield return ($"sdb saves26: {save}'s general grid is read as SAP2000's tables have it and written into {onto} (CPM_SAP_SAVES26)", () =>
                {
                    string[] grids = ["COORDINATE SYSTEMS", "GENERAL GRIDS", "GRID LINES"];
                    Equal("read", Rows(Sap(save), grids), Rows(Read(Path.Combine(folder, save + ".sdb")), grids));
                    if (onto != save) Written(onto, save, grids);
                    Saved(folder, save, null, grids);
                    var system = save switch { "F8" => "GEN2", "F8b" => "CSYS1", _ => "GLOBAL" };
                    // Fields 18 to 20 are 1 on every system of a file whose systems were read again from a table (F8b), 0 otherwise (S5a).
                    static string System(ProgramModel m, string name) { var c = m.Section(1).Field("CoordSystems")!.Items!.Single(c => c.Field("Name")!.Text == name); foreach (var k in new[] { 18, 19, 20 }) c.Items![k].Bytes = new byte[8]; return Bytes(c); }
                    var model = ProgramModel.Open(Path.Combine(folder, onto + ".sdb"));
                    var e = new SdbEdits(model);
                    SdbEdits.GeneralLine Line(string id, double x1, double y1, double x2, double y2, double bubble, bool flip = false) => new(id, x1, y1, x2, y2, true, 8421504, bubble, flip, true);
                    if (save == "F8") e.AddGeneralSystem("GEN2", 0, 0, 0, 0, 0, 0, [new("GA", 0, 0, 0, 12, true, 255, 1.5, false, true, OwnColor: true), new("GB", 6, 0, 6, 12, false, 16776960, 1.5, false, true), new("GC", 0, 0, 12, 0, true, 255, 1.5, false, true, Centre: (6, 0))]);
                    else if (save == "F8b") e.SetGeneralSystem("CSYS1", [.. new[] { 0, 6, 12, 18 }.Select(x => Line("X=" + x, x, 0, x, 18, 2.4383999999999997)), .. new[] { 0, 6, 12, 18 }.Select(y => Line("Y=" + y, 0, y, 18, y, 2.4383999999999997))]);
                    else e.SetGeneralSystem("GLOBAL", [Line("A", -5, -0.125, -5, 0.125, 1.25), Line("B", 0, -0.125, 0, 0.125, 1.25), Line("C", 5, -0.125, 5, 0.125, 1.25), Line("1", -5, 0, 5, 0, 1.25, true)]);
                    Equal(system, System(ProgramModel.Open(Path.Combine(folder, save + ".sdb")), system), System(model, system));
                });
            if (File.Exists(Path.Combine(folder, "F9.sdb")))
                yield return ("sdb saves26: F9's seven other cable types and its uneven parabolas are read as SAP2000's tables have them, and written into P01 (CPM_SAP_SAVES26)", () =>
                {
                    string[] tables = ["CABLE SHAPE DATA", "FRAME CURVE DATA"];
                    // The Engine's row leaves out what a cable has nothing of: added weight, projected load and the two switches.
                    static bool Nothing(KeyValuePair<string, string> x) => x.Key is "AddedWt" or "ProjLoad" or "UseDefGeom" or "UseFrames" && x.Value is "0" or "No";
                    Dictionary<string, List<Dictionary<string, string>>> Less(Dictionary<string, List<Dictionary<string, string>>> t) =>
                        tables.ToDictionary(k => k, k => t[k].Select(r => r.Where(x => !Nothing(x)).ToDictionary(x => x.Key, x => x.Value)).ToList());
                    Equal("read", Rows(Less(Sap("F9")), tables), Rows(Less(Read(Path.Combine(folder, "F9.sdb"))), tables));
                    var output = Path.Combine(Path.GetTempPath(), "cpm-s26-f9-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
                    try
                    {
                        File.Copy(Path.Combine(folder, "P01.sdb"), output);
                        var r = SdbSave.Save(output, ProgramModelOpen.ReadItself(Path.Combine(folder, "F9.sdb"))!.Model, output);
                        if (r.Refused.Count > 0) throw new Exception("refused: " + string.Join("; ", r.Refused.Take(4)));
                        var (sap, mine) = (Read(Path.Combine(folder, "F9.sdb")), Read(output));
                        foreach (var c in sap["CABLE SHAPE DATA"])
                        {
                            var m = mine["CABLE SHAPE DATA"].Single(x => x["Cable"] == c["Cable"]);
                            foreach (var (k, v) in c)
                                if (double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var want))
                                {
                                    var have = double.Parse(m[k], System.Globalization.CultureInfo.InvariantCulture);
                                    // The least tension is flat around its length, so SAP2000's own two ends differ by 6e-6 there.
                                    var near = c["CableType"].StartsWith("Minimum", StringComparison.Ordinal) ? 2e-5 : 1e-6;
                                    if (Math.Abs(want - have) > near * Math.Max(1e-3, Math.Abs(want))) throw new Exception($"{c["Cable"]} {k}: SAP2000 {v}, Engine {m[k]}");
                                }
                                else if (m[k] != v) throw new Exception($"{c["Cable"]} {k}: SAP2000 {v}, Engine {m[k]}");
                        }
                        Equal("curves", Rows(sap, "FRAME CURVE DATA"), Rows(mine, "FRAME CURVE DATA"));
                        double[] Points(string file, string frame) => [.. ProgramModel.Open(file).Section(1).Field("Frames")!.Items!.Single(x => x.Field("Name")?.Text == frame).Field("CurvePoints")!.Items!.SelectMany(q => q.Items!.Take(3).Select(d => d.Double))];
                        foreach (var frame in new[] { "PB-1", "PB-2" })
                        {
                            var (a, b) = (Points(Path.Combine(folder, "F9.sdb"), frame), Points(output, frame));
                            if (a.Length != b.Length || a.Zip(b).Any(x => Math.Abs(x.First - x.Second) > 1e-9)) throw new Exception($"{frame}: SAP2000 {string.Join(" ", a.Take(12))}, Engine {string.Join(" ", b.Take(12))}");
                        }
                    }
                    finally { File.Delete(output); }
                });
            yield return ("sdb saves26: F7's spectrum case with a diaphragm eccentricity of its own opens, is read, and is written into V2 as SAP2000 saved it; its diaphragm deleted takes the eccentricity off the case (CPM_SAP_SAVES26)", () =>
            {
                string[] spectra = [SdbEdits.SpectrumOverrides, "CASE - RESPONSE SPECTRUM 1 - GENERAL", "CONSTRAINT DEFINITIONS - DIAPHRAGM"];
                Equal("read", Rows(Sap("F7"), spectra), Rows(Read(Path.Combine(folder, "F7.sdb")), spectra));
                Written("V2", "F7", spectra);
                Written("F7", "V2", "CASE - RESPONSE SPECTRUM 1 - GENERAL", SdbEdits.SpectrumOverrides);
                static string Case(ProgramModel m) => Bytes(m.Section(1).Field("LoadCases")!.Items!.Single(c => c.Field("Name")!.Text == "RS-NRC").Field("HystereticDamping")!);
                var sap = ProgramModel.Open(Path.Combine(folder, "F7.sdb"));
                var before = Case(sap);
                var e = new SdbEdits(sap);
                e.SetSpectrumOverrides("RS-NRC", []);
                if (Case(sap) == before) throw new Exception("the override was not taken off");
                // The diaphragm deleted takes the case's override with it, and the save names it as not proven (2026-12-23; it was refused before).
                var gone = ProgramModel.Open(Path.Combine(folder, "F7.sdb"));
                var d = new SdbEdits(gone);
                d.DeleteConstraint("CPM-DIA");
                Equal("RS-NRC without its diaphragm", Case(sap), Case(gone));
                if (!d.Unproven.Any(x => x.Contains("CPM-DIA", StringComparison.Ordinal))) throw new Exception("the delete is not named as not proven");
                e.SetSpectrumOverrides("RS-NRC", [("CPM-DIA", 0.5)]);
                Equal("RS-NRC", before, Case(sap));
            });
        }
        // P1 to P3 of 2026-12-12 and 14 (copied as PP1 to PP3): auto winds on a rigid diaphragm, and a foundation property whose
        // record names two things. The reader refused both files whole until 2026-12-22.
        foreach (var save in new[] { "PP1", "PP2", "PP3" }.Where(x => File.Exists(Path.Combine(folder, x + ".sdb"))))
            yield return ($"sdb saves26: {save}'s winds on a diaphragm are read, and its constraint deleted goes out of them (CPM_SAP_SAVES26)", () =>
            {
                var file = ProgramFile.Read(Path.Combine(folder, save + ".sdb"));
                var model = ProgramModel.Open(file);
                var winds = model.Section(1).Field("AutoWindLoads")!.Items!.Where(w => w.Field("Exposure")?.Field("Diaphragms")?.Items is { Count: 1 }).ToList();
                if (winds.Count == 0) throw new Exception("no wind on a diaphragm");
                if (Math.Abs(winds[0].Field("Exposure")!.Field("Y")!.Items![0].Double - 28.755) > 1e-9 || Math.Abs(winds[0].Field("Exposure")!.Field("TribHeight")!.Items![0].Double - 45) > 1e-9) throw new Exception("the diaphragm's place is not the export's");
                // Said as not proven (it was refused until 2026-12-23); the file still reads after it.
                var e = new SdbEdits(model);
                e.DeleteConstraint("D1");
                if (winds.Any(w => w.Field("Exposure")!.Field("Diaphragms")!.Items is { Count: > 0 }) || !e.Unproven.Any(x => x.Contains("D1", StringComparison.Ordinal))) throw new Exception("D1 deleted is still in its winds, or nothing said so");
                if (SdbModel.S2k(ProgramFile.Read(model.Write())).Text.Length == 0) throw new Exception("no text after the delete");
                if (SdbModel.S2k(file).Text.Length == 0) throw new Exception("no text");
            });
        yield return ("sdb saves26: a frequency dependent link with a point of U1 is S14c's (CPM_SAP_SAVES26)", () =>
        {
            var sap = ProgramModel.Open(Path.Combine(folder, "S14c.sdb")).Section(1).Field("FDLinkProperties")!.Items![0];
            var model = ProgramModel.Open(Path.Combine(folder, "P01.sdb"));
            new SdbEdits(model).AddFdLink("FD1", sap.Field("Color")!.Number, sap.Field("Guid")!.Text, "", [new(1, 1000, 10)]);
            if (Bytes(model.Section(1).Field("FDLinkProperties")!.Items![0]) != Bytes(sap)) throw new Exception("the link is not S14c's");
        });
        // Every hinge of S10, S14a, S14b and the link of S14c: read as SAP2000's own text file has them, then given to P01 by
        // those rows alone, saved into its .SDB and read back the same.
        foreach (var save in new[] { "S10", "S14a", "S14b", "S14c", "V4a", "V4b", "Z1", "Z2" })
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
        if (File.Exists(Path.Combine(folder, "Z5.sdb")))
            yield return ("sdb saves26: Z5's circular tendons read as its .$2k, and each given its own segments again has SAP2000's points (CPM_SAP_SAVES26)", () =>
            {
                static string Rows(Dictionary<string, List<Dictionary<string, string>>> t) => string.Join("\n", t["TENDON LAYOUT DATA 02 - SEGMENTS"].Select(r => string.Join(";", r.OrderBy(x => x.Key).Select(x => x.Key + "=" + x.Value))));
                var file = Path.Combine(folder, "Z5.sdb");
                Equal("read", Rows(CsiProMax.CsiTables.CsiTableText.Parse(File.ReadAllText(Path.Combine(folder, "Z5.$2k")))), Rows(CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(file)).Text)));
                static List<double> Points(ProgramModel m, string name) => [.. m.Section(1).Field("Frames")!.Items!.First(f => f.Field("Name")!.Text == name).Items!.First(x => x.Name == "CurvePoints").Items!.SelectMany(p => p.Items!.Take(3)).Select(v => v.Double)];
                foreach (var name in new[] { "TC1", "TC2" })
                {
                    var (mine, theirs) = (ProgramModel.Open(file), ProgramModel.Open(file));
                    var seg = mine.Section(1).Field("Frames")!.Items!.First(f => f.Field("Name")!.Text == name).Field("PTTendon")!.Field("Segments")!.Items!.Select(s => (s.Field("Type")!.Number, s.Field("X")!.Double, s.Field("Y")!.Double, s.Field("Z")!.Double)).ToList();
                    new SdbEdits(mine).SetTendonShape(name, 1.524, (seg[0].Item2, seg[0].Item3, seg[0].Item4), [.. seg.Skip(1)]);
                    var (a, b) = (Points(mine, name), Points(theirs, name));
                    if (a.Count != b.Count || a.Zip(b).Any(x => Math.Abs(x.First - x.Second) > 1e-12)) throw new Exception($"{name}: {string.Join(" ", a)} / {string.Join(" ", b)}");
                }
            });
        if (File.Exists(Path.Combine(folder, "Z6b.sdb")))
            yield return ("sdb saves26: Z6a's auto select list starting from I5 is Z6b's record, and one made by its rows, given to a frame and changed is read back (CPM_SAP_SAVES26)", () =>
            {
                var output = Path.Combine(Path.GetTempPath(), "cpm-s26-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
                Dictionary<string, List<Dictionary<string, string>>> Read(string sdb) => CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(sdb)).Text);
                Same(folder, "Z6a", "Z6a", e => e.SetAutoSelect("AUTO1", ["I1", "I2", "I3", "I4", "I5"]), null);
                Same(folder, "Z6a", "Z6b", e => e.SetAutoSelect("AUTO1", ["I1", "I2", "I3", "I4", "I5"], "I5"), null);
                Equal("read", "I5", Read(Path.Combine(folder, "Z6b.sdb"))["FRAME SECTION PROPERTIES 01 - GENERAL"].First(r => r["SectionName"] == "AUTO1")["StartSection"]);
                try
                {
                    File.Copy(Path.Combine(folder, "Z6a.sdb"), output);
                    OfflineEtabs Engine() => new((ProgramModelOpen.ReadItself(output) ?? throw new Exception("not read")).Model);
                    void Put(OfflineEtabs engine, string table, string name, params object[] rows) => HandModel.Tools["define_table_rows"].Invoke(System.Text.Json.JsonSerializer.SerializeToElement(new { table, name, rows }), engine);
                    void Write(OfflineEtabs engine) { var r = SdbSave.Save(output, engine.Model, output); if (!r.Written || r.Refused.Count > 0) throw new Exception("refused: " + string.Join("; ", r.Refused.Take(4))); }
                    const string general = "Frame Section Properties 01 - General", list = "Frame Section Properties 04 - Auto Select";
                    var engine = Engine();
                    Put(engine, list, "AUTO2", new { SectionName = "I2" }, new { SectionName = "I4" }, new { SectionName = "I5" });
                    Put(engine, general, "AUTO2", new { Shape = "Auto Select", AutoType = "Steel", Color = "Blue", StartSection = "I2" });
                    engine.Model.LineAssigns.First(x => x.Section == "I3").Section = "AUTO2";
                    Write(engine);
                    string Now() { var t = Read(output); var f = t["FRAME SECTION ASSIGNMENTS"][0]; var g = t["FRAME SECTION PROPERTIES 01 - GENERAL"].First(r => r["SectionName"] == "AUTO2");
                        return $"{f["AutoSelect"]} {f["AnalSect"]} {g.GetValueOrDefault("StartSection")} {string.Join(",", t["FRAME SECTION PROPERTIES 04 - AUTO SELECT"].Where(r => r["ListName"] == "AUTO2").Select(r => r["SectionName"]))}"; }
                    Equal("made", "AUTO2 I4 I2 I2,I4,I5", Now());
                    engine = Engine();
                    Put(engine, list, "AUTO2", new { SectionName = "I1" }, new { SectionName = "I4" }, new { SectionName = "I5" });
                    Put(engine, general, "AUTO2", new { Shape = "Auto Select", AutoType = "Steel", Color = "Blue" });
                    Write(engine);
                    Equal("changed", "AUTO2 I4  I1,I4,I5", Now());
                }
                finally { File.Delete(output); }
            });
        if (File.Exists(Path.Combine(folder, "Z4.sdb")))
            yield return ("sdb saves26: Z4's linear and nonlinear multi-step static cases read as its .$2k and saved from their rows into P01 are its records (CPM_SAP_SAVES26)", () =>
            {
                var output = Path.Combine(Path.GetTempPath(), "cpm-s26-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
                Dictionary<string, List<Dictionary<string, string>>> Read(string sdb) => CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(sdb)).Text);
                static bool Ms(Dictionary<string, string> r) => r.GetValueOrDefault("Case") is "MSL" or "MSN";
                static string Rows(Dictionary<string, List<Dictionary<string, string>>> t) => string.Join("\n", t.SelectMany(kv => kv.Value.Where(Ms).Select(r => kv.Key + " " + string.Join(";", r.Where(x => x.Key is not ("GUID" or "Notes" or "AutoType")).OrderBy(x => x.Key).Select(x => x.Key + "=" + x.Value)))).Order());
                var sap = CsiProMax.CsiTables.CsiTableText.Parse(File.ReadAllText(Path.Combine(folder, "Z4.$2k")));
                Equal("read", Rows(sap), Rows(Read(Path.Combine(folder, "Z4.sdb"))));
                try
                {
                    File.Copy(Path.Combine(folder, "P01.sdb"), output);
                    var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs((ProgramModelOpen.ReadItself(output) ?? throw new Exception("not read")).Model);
                    foreach (var name in new[] { "MSL", "MSN" })
                        foreach (var (t, rows) in sap.Where(kv => kv.Value.Any(r => r.GetValueOrDefault("Case") == name)))
                            CsiProMax.Assistant.Tools.HandModel.Tools["define_table_rows"].Invoke(System.Text.Json.JsonSerializer.SerializeToElement(new { table = CsiProMax.Model.SapLoadTables.Full(t) ?? t, name,
                                rows = rows.Where(r => r.GetValueOrDefault("Case") == name).Select(r => r.Where(x => x.Key is not ("Case" or "GUID" or "Notes")).ToDictionary(x => x.Key, x => x.Value)) }), engine);
                    var r = SdbSave.Save(output, engine.Model, output); if (!r.Written || r.Refused.Count > 0) throw new Exception("refused: " + string.Join("; ", r.Refused.Take(4)));
                    Equal("saved", Rows(sap), Rows(Read(output)));
                    string[] Records(string sdb) => [.. ProgramModel.Open(sdb).Section(1).Field("LoadCases")!.Items!.Where(s => s.Field("Name")!.Text is "MSL" or "MSN").Select(s => { s.Items!.RemoveAt(1); return Bytes(s); })];
                    var (mine, theirs) = (Records(output), Records(Path.Combine(folder, "Z4.sdb")));
                    for (var i = 0; i < theirs.Length; i++) Equal("record " + i, theirs[i], mine[i]);
                    // Changed: other steps and another number of iterations.
                    engine = new CsiProMax.Assistant.Etabs.OfflineEtabs((ProgramModelOpen.ReadItself(output) ?? throw new Exception("not read")).Model);
                    CsiProMax.Assistant.Tools.HandModel.Tools["define_table_rows"].Invoke(System.Text.Json.JsonSerializer.SerializeToElement(new { table = "Case - Multistep Static 1 - Load Assignments", name = "MSN",
                        rows = new[] { new { LoadType = "Load pattern", LoadName = "DEAD", LoadSF = "1.5", StepRange = "All", StartStep = "2", Extrapolate = "Last Step" }, new { LoadType = "Load pattern", LoadName = "Live", LoadSF = "0.5", StepRange = "All", StartStep = "1", Extrapolate = "None" } } }), engine);
                    r = SdbSave.Save(output, engine.Model, output); if (!r.Written || r.Refused.Count > 0) throw new Exception("change refused: " + string.Join("; ", r.Refused.Take(4)));
                    Equal("changed", "DEAD 1.5 All 2 Last Step|Live 0.5 All 1 None", string.Join("|", Read(output)["CASE - MULTISTEP STATIC 1 - LOAD ASSIGNMENTS"].Where(x => x["Case"] == "MSN").Select(x => $"{x["LoadName"]} {x["LoadSF"]} {x["StepRange"]} {x["StartStep"]} {x["Extrapolate"]}")));
                }
                finally { File.Delete(output); }
            });
        if (File.Exists(Path.Combine(folder, "Z3.sdb")))
            yield return ("sdb saves26: Z3's Cover Plated I sections read as its .$2k and saved from their rows into P01 are its records (CPM_SAP_SAVES26)", () =>
            {
                var output = Path.Combine(Path.GetTempPath(), "cpm-s26-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
                Dictionary<string, List<Dictionary<string, string>>> Read(string sdb) => CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(sdb)).Text);
                const string general = "FRAME SECTION PROPERTIES 01 - GENERAL", cover = "FRAME SECTION PROPERTIES 07 - BUILT UP I";
                static bool Cp(Dictionary<string, string> r) => r["SectionName"].StartsWith("CPM-CP", StringComparison.Ordinal);
                static string Rows(Dictionary<string, List<Dictionary<string, string>>> t) => string.Join("\n", new[] { general, cover }.SelectMany(n => t[n].Where(Cp).Select(r => string.Join(";", r.Where(x => x.Key is not ("GUID" or "Notes")).OrderBy(x => x.Key).Select(x => x.Key + "=" + x.Value)))));
                var sap = CsiProMax.CsiTables.CsiTableText.Parse(File.ReadAllText(Path.Combine(folder, "Z3.$2k")));
                Equal("read", Rows(sap), Rows(Read(Path.Combine(folder, "Z3.sdb"))));
                try
                {
                    File.Copy(Path.Combine(folder, "P01.sdb"), output);
                    var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs((ProgramModelOpen.ReadItself(output) ?? throw new Exception("not read")).Model);
                    void Put(string table, string name, IEnumerable<Dictionary<string, string>> rows) =>
                        CsiProMax.Assistant.Tools.HandModel.Tools["define_table_rows"].Invoke(System.Text.Json.JsonSerializer.SerializeToElement(new { table = CsiProMax.Model.DefineTables.SapHinges.Keys.First(k => k.Equals(table, StringComparison.OrdinalIgnoreCase)), name,
                            rows = rows.Select(r => r.Where(x => x.Key is not ("SectionName" or "GUID" or "Notes")).ToDictionary(x => x.Key, x => x.Value)) }), engine);
                    void Write() { var r = SdbSave.Save(output, engine.Model, output); if (!r.Written || r.Refused.Count > 0) throw new Exception("refused: " + string.Join("; ", r.Refused.Take(4))); }
                    foreach (var name in new[] { "CPM-CP1", "CPM-CP2" }) foreach (var t in new[] { general, cover }) Put(t, name, sap[t].Where(r => r["SectionName"] == name));
                    Write();
                    Equal("saved", Rows(sap), Rows(Read(output)));
                    // The whole records, but their GUIDs and notes.
                    string[] Records(string sdb) => [.. ProgramModel.Open(sdb).Section(1).Field("FrameSections")!.Items!.Where(s => s.Field("Name")!.Text.StartsWith("CPM-CP", StringComparison.Ordinal)).Select(s => { s.Items!.RemoveRange(1, 2); return Bytes(s); })];
                    var (mine, theirs) = (Records(output), Records(Path.Combine(folder, "Z3.sdb")));
                    for (var i = 0; i < theirs.Length; i++) Equal("record " + i, theirs[i], mine[i]);
                    // Changed: CPM-CP1 given the values of CPM-CP2, in its own place.
                    engine = new CsiProMax.Assistant.Etabs.OfflineEtabs((ProgramModelOpen.ReadItself(output) ?? throw new Exception("not read")).Model);
                    foreach (var t in new[] { general, cover }) Put(t, "CPM-CP1", sap[t].Where(r => r["SectionName"] == "CPM-CP2"));
                    Write();
                    var both = Read(output);
                    Equal("changed", Rows(both).Replace("CPM-CP1", "CPM-CP2").Split('\n')[1], Rows(both).Split('\n')[0].Replace("CPM-CP1", "CPM-CP2"));
                    if (both[cover].Count(Cp) != 4) throw new Exception($"{both[cover].Count(Cp)} rows after the change, not 4");
                }
                finally { File.Delete(output); }
            });
        yield return ("sdb saves26: histories of a load pattern and buckling are S06 byte for byte (CPM_SAP_SAVES26)", () =>
            Same(folder, "P01", "S06", e =>
            {
                (string, string?, double, double)[] dead = [("DEAD", "UNIFTH", 1, 0)];
                e.AddPatternCase("CPM-LMH", 5, "MODAL", 100, 0.1, dead);
                e.AddPatternCase("CPM-FNA", 6, "MODAL", 100, 0.1, dead);
                e.AddPatternCase("CPM-NLD", 8, null, 100, 0.1, dead);
                e.AddPatternCase("CPM-LD", 7, null, 100, 0.1, dead);
                e.AddPatternCase("CPM-BUC", 10, null, 0, 0, [("DEAD", null, 1, 0)]);
            }, null, guids: true));
        yield return ("sdb saves26: the modal, CQC3 and absolute, SRSS and range combinations are S07 byte for byte (CPM_SAP_SAVES26)", () =>
            Same(folder, "P01", "S07", e =>
            {
                foreach (var (name, modes, dir) in new[] { ("RS-SRSS", "SRSS", "SRSS"), ("RS-ABS", "ABS", "SRSS"), ("RS-GMC", "GMC", "SRSS"), ("RS-NRC", "10 Percent", "SRSS"), ("RS-DSUM", "Double Sum", "SRSS"), ("RS-CQC3", "CQC", "CQC3") })
                    e.AddResponseSpectrumCase(name, "MODAL", dir, 0, 0.05, 0, [("U1", "UNIFRS", 9.80665, 0)], modes);
                foreach (var (name, type) in new[] { ("CB-ABS", 2), ("CB-SRSS", 3), ("CB-RNG", 4) }) e.AddCombination(name, type, [("DEAD", false, 1)]);
            }, null, guids: true));
        // Every setting of those cases with a value of its own, and patterns and accelerations together in one history (V1, V2).
        // Ahmed 2026-12-22: SAP2000 dropped all 28 seismic codes of EN-P01b.sdb, whose loads named their pattern by the place
        // it had before the next pattern was added.
        yield return ("sdb saves26: every auto lateral load names its pattern's own place, also after patterns are added and deleted (CPM_SAP_SAVES26)", () =>
        {
            foreach (var save in new[] { "S03", "S04", "S05" })
            {
                var m = ProgramModel.Open(Path.Combine(folder, save + ".sdb"));
                Equal(save, "0", Astray(m));
                var e = new SdbEdits(m);
                e.AddLoadPattern("CPM-NEW", "Live");
                Equal(save + " with a new pattern", "0", Astray(m));
                e.DeleteLoadCase("CPM-NEW");
                e.DeleteLoadPattern("CPM-NEW");
                Equal(save + " with it deleted again", "0", Astray(m));
            }
            static string Astray(ProgramModel m)
            {
                var root = m.Section(1);
                var patterns = root.Field("LoadPatterns")!.Items!;
                return Enumerable.Range(0, patterns.Count).Count(k => (int)(BitConverter.ToInt64(patterns[k].Items![5].Bytes) & 0xFFFFFFFF) is > 0 and var at
                    && BitConverter.ToInt32(root.Field("AutoSeismicLoads")!.Items![at - 1].Items![2].Bytes, 2) != k + 1).ToString();
            }
        });
        yield return ("sdb saves26: every setting of history and buckling cases is V1 byte for byte (CPM_SAP_SAVES26)", () =>
            Same(folder, "P01", "V1", e =>
            {
                const string modal = SdbEdits.ModalHistory, direct = SdbEdits.DirectHistory;
                (string, string?, double, double)[] dead = [("DEAD", "UNIFTH", 1, 0)];
                e.AddPatternCase("CPM-LMH", 5, "MODAL", 100, 0.1, dead);
                e.SetCaseSettings("CPM-LMH", [(modal + "1 - GENERAL", "ConstDamp", "0.08")]);
                e.AddPatternCase("CPM-FNA", 6, "MODAL", 100, 0.1, dead);
                e.SetCaseSettings("CPM-FNA", [.. new[] { ("PeriodStat", "21"), ("DTMax", "0.021"), ("DTMin", "0.0011"), ("FConvTol", "2E-05"), ("EConvTol", "3E-05"), ("ForceItMax", "101"), ("ForceItMin", "3"), ("ConvFactor", "0.9") }
                    .Select(x => (modal + "6 - NONLINEAR PARAMETERS", x.Item1, x.Item2))]);
                e.AddPatternCase("CPM-NLD", 8, null, 100, 0.1, dead);
                e.SetCaseSettings("CPM-NLD", [.. new[] { ("Gamma", "0.6"), ("Beta", "0.2475"), ("Alpha", "-0.1") }.Select(x => (direct + "4 - INTEGRATION PARAMETERS", x.Item1, x.Item2)),
                    .. new[] { ("GeoNonLin", "P-Delta"), ("DTMax", "0.022"), ("DTMin", "0.0012"), ("EvLumpTol", "0.02"), ("MaxEvPerStp", "25"), ("MaxIterCS", "11"), ("MaxIterNR", "41"), ("ItConvTol", "0.0002"), ("UseLineSrch", "Yes"), ("LSPerIter", "20"), ("LSTol", "0.1"), ("LSStepFact", "1.618") }
                    .Select(x => (direct + "5 - NONLINEAR PARAMETERS", x.Item1, x.Item2))]);
                e.AddHistoryCase("CPM-LD", 7, null, 100, 0.1, [new(false, "DEAD", "UNIFTH", 1, 2, 3)]);
                e.SetCaseSettings("CPM-LD", [(direct + "4 - INTEGRATION PARAMETERS", "IntMethod", "Newmark")]);
                e.AddPatternCase("CPM-BUC", 10, null, 0, 0, [("DEAD", null, 1, 0), ("Live", null, 0.5, 0)]);
                e.SetCaseSettings("CPM-BUC", [(SdbEdits.BucklingCase + "1 - GENERAL", "NumBuckMode", "9"), (SdbEdits.BucklingCase + "1 - GENERAL", "EigenTol", "2E-08")]);
                foreach (var (name, type, steps) in new[] { ("ACC-LMH", 5, 120), ("ACC-FNA", 6, 130), ("ACC-NLD", 8, 140) })
                    e.AddHistoryCase(name, type, "MODAL", steps, 0.05, [new(true, "U1", "UNIFTH", 9.80665, Angle: 30), new(false, "DEAD", "UNIFTH", 1.5, 2, 3)]);
            }, null, without: "ConcreteOverwrites|Windows", guids: true, tables: true));
        yield return ("sdb saves26: every setting of response spectrum cases is V2 byte for byte (CPM_SAP_SAVES26)", () =>
            Same(folder, "P01", "V2", e =>
            {
                foreach (var (name, modes, dir, damp, ecc, angle) in new[] { ("RS-SRSS", "SRSS", "SRSS", 0.03, 0.0, 0.0), ("RS-ABS", "ABS", "SRSS", 0.05, 0, 30), ("RS-GMC", "GMC", "SRSS", 0.05, 0, 0), ("RS-NRC", "10 Percent", "SRSS", 0.05, 0.05, 0), ("RS-DSUM", "Double Sum", "SRSS", 0.05, 0, 0) })
                    e.AddResponseSpectrumCase(name, "MODAL", dir, 0, damp, ecc, [("U1", "UNIFRS", 9.80665, angle)], modes);
                e.SetCaseSettings("RS-GMC", [.. new[] { ("GMCf1", "2"), ("GMCf2", "33"), ("PerRigid", "ABS") }.Select(x => (SdbEdits.Spectrum + "1 - GENERAL", x.Item1, x.Item2))]);
                e.SetCaseSettings("RS-DSUM", [(SdbEdits.Spectrum + "1 - GENERAL", "td", "30")]);
                e.AddResponseSpectrumCase("RS-CQC3", "MODAL", "CQC3", 0, 0.05, 0, [("U1", "UNIFRS", 9.80665, 0), ("U2", "UNIFRS", 4.9, 0), ("U3", "UNIFRS", 3.3, 0)]);
                foreach (var (name, type) in new[] { ("CB-ABS", 2), ("CB-SRSS", 3), ("CB-RNG", 4) }) e.AddCombination(name, type, [("DEAD", false, 1), ("ULT", true, 1.3)]);
            }, null, without: "ConcreteOverwrites|Windows", guids: true, tables: true));
        // Those cases and combinations read as SAP2000's text file has them, and given to P01 through the Engine's own model.
        foreach (var save in new[] { "S06", "S07", "V1", "V2" })
            yield return ($"sdb saves26: the cases and combinations of {save} read as its .$2k and save into P01 through the Engine (CPM_SAP_SAVES26)", () =>
            {
                Dictionary<string, List<Dictionary<string, string>>> Read(string sdb) => CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(sdb)).Text);
                static bool Mine(Dictionary<string, string> r) => r.Any(x => x.Key is "Case" or "ComboName" && (x.Value.StartsWith("CPM-", StringComparison.Ordinal) || x.Value.StartsWith("RS-", StringComparison.Ordinal) || x.Value.StartsWith("CB-", StringComparison.Ordinal) || x.Value.StartsWith("ACC-", StringComparison.Ordinal)));
                // What the file reader leaves out: the run flag, whose place no save shows, and AutoType.
                string[] left = ["GUID", "RunCase", "AutoType"];
                string Rows(Dictionary<string, List<Dictionary<string, string>>> t) => string.Join("\n", t
                    .SelectMany(kv => kv.Value.Where(Mine).Select(r => kv.Key + " " + string.Join(";", r.Where(x => x.Value.Length > 0 && !left.Contains(x.Key)).OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + "=" + x.Value)))).Order(StringComparer.Ordinal));
                var sap = CsiProMax.CsiTables.CsiTableText.Parse(File.ReadAllText(Path.Combine(folder, save + ".$2k")));
                Equal("read", Rows(sap), Rows(Read(Path.Combine(folder, save + ".sdb"))));
                var output = Path.Combine(Path.GetTempPath(), "cpm-s26-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
                try
                {
                    File.Copy(Path.Combine(folder, "P01.sdb"), output);
                    var engine = ProgramModelOpen.ReadItself(output)!.Model;
                    var all = ProgramModelOpen.ReadItself(Path.Combine(folder, save + ".sdb"))!.Model;
                    engine.LoadCases.AddRange(all.LoadCases.Where(c => !engine.LoadCases.Exists(x => x.Name == c.Name)));
                    engine.Combos.AddRange(all.Combos.Where(c => !engine.Combos.Exists(x => x.Name == c.Name)));
                    // The settings the Engine's own forms have no place for are kept as SAP2000's rows (define_table_rows).
                    foreach (var (t, rows) in all.DefinitionTables ?? []) if (t.StartsWith("Case - ", StringComparison.OrdinalIgnoreCase)) (engine.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))[t] = rows;
                    var r = SdbSave.Save(output, engine, output);
                    if (!r.Written || r.Refused.Count > 0) throw new Exception("refused: " + string.Join("; ", r.Refused.Take(4)));
                    Equal("saved", Rows(sap), Rows(Read(output)));
                }
                finally { File.Delete(output); }
            });
        // The settings and loads of cases the file already has, changed: S06's and S07's cases made V1's and V2's.
        foreach (var (start, end) in new[] { ("S06", "V1"), ("S07", "V2") })
            yield return ($"sdb saves26: the cases of {start} changed into {end}'s read as {end}'s .$2k (CPM_SAP_SAVES26)", () =>
            {
                static string Rows(Dictionary<string, List<Dictionary<string, string>>> t) => string.Join("\n", t.Where(kv => kv.Key.StartsWith("CASE - ", StringComparison.Ordinal))
                    .SelectMany(kv => kv.Value.Select(r => kv.Key + " " + string.Join(";", r.Where(x => x.Value.Length > 0).OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + "=" + x.Value)))).Order(StringComparer.Ordinal));
                var output = Path.Combine(Path.GetTempPath(), "cpm-s26-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
                try
                {
                    var want = CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(Path.Combine(folder, end + ".sdb"))).Text);
                    var r = SdbSave.Save(Path.Combine(folder, start + ".sdb"), want, output);
                    if (!r.Written || r.Refused.Count > 0) throw new Exception("refused: " + string.Join("; ", r.Refused.Take(4)));
                    Equal("saved", Rows(CsiProMax.CsiTables.CsiTableText.Parse(File.ReadAllText(Path.Combine(folder, end + ".$2k")))), Rows(CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(output)).Text)));
                }
                finally { File.Delete(output); }
            });
        yield return ("sdb saves26: named modifier and release sets are S01 byte for byte (CPM_SAP_SAVES26)", () =>
            Same(folder, "P01", "S01", e =>
            {
                e.SetNamedModifiers("FMOD1", false, [1, 1, 1, 0.5, 1, 0.35, 1, 1]);
                e.SetNamedModifiers("AMOD1", true, [1, 1, 1, 0.25, 0.25, 1, 1, 1, 1, 1]);
                (bool, bool, double, double) no = (false, false, 0, 0);
                e.SetNamedReleases("FREL1", [no, no, no, no, no, (true, true, 0, 0)]);
                e.SetNamedReleases("FREL2", [no, no, no, no, no, (true, false, 1000, 0)]);
            }, null, guids: true));
        yield return ("sdb saves26: the layers given to a layered section are S09's (CPM_SAP_SAVES26)", () =>
        {
            var model = ProgramModel.Open(Path.Combine(folder, "S09.sdb"));
            Value Layers(string name) => model.Section(1).Field("ShellSections")!.Items!.First(x => x.Field("Name")!.Text == name).Field("Layers")!;
            var want = Bytes(Layers("LAY1"));
            const double bar = 0.0006633333333333334;
            var file = new SdbEdits(model);
            file.SetShellLayers("LAY1", [new("other", 0, 1, "Shell", 1, "35/45", 0, "Linear", "Linear", "Linear")]);
            if (Bytes(Layers("LAY1")) == want) throw new Exception("the layers did not change");
            file.SetShellLayers("LAY1", [new("ConcM", 0, 0.3, "Membrane", 5, "35/45", 0, "Nonlinear", "Nonlinear", "Nonlinear"), new("ConcP", 0, 0.3, "Plate", 5, "35/45", 0, "Linear", "Linear", "Linear"),
                new("Bar1", 0, bar, "Shell", 1, "A615Gr60", 0, "Nonlinear", "Inactive", "Inactive"), new("Bar2", 0, bar, "Shell", 1, "A615Gr60", 90, "Nonlinear", "Inactive", "Inactive")]);
            if (Bytes(Layers("LAY1")) != want) throw new Exception("LAY1's layers are not S09's");
        });
        // The files the Engine could not open before 2026-12-22 (named sets, a vehicle with lengths, a floor vibration set, eccentricity
        // overrides, stages, steady state and PSD loads, layers): what each added reads as SAP2000's own text file has it.
        foreach (var (save, tables) in new (string, string[])[]
        {
            ("S01", ["FRAME PROPERTY MODIFIER DEFINITIONS", "AREA STIFFNESS MODIFIER DEFINITIONS", "FRAME RELEASE DEFINITIONS"]),
            ("S02", ["CONNECTIVITY - FRAME"]), ("S03", ["CONNECTIVITY - FRAME"]), ("S05", ["CONNECTIVITY - FRAME"]), ("S09b", ["COORDINATE SYSTEMS", "GRID LINES"]),
            ("S04", ["CONSTRAINT DEFINITIONS - DIAPHRAGM", "JOINT CONSTRAINT ASSIGNMENTS"]),
            ("S08", ["CASE - STATIC 5 - NONLINEAR STAGE DEFINITIONS", "CASE - STATIC 6 - NONLINEAR STAGE DATA"]),
            ("S09", ["AREA SECTION PROPERTY LAYERS", "AREA SECTION PROPERTIES"]),
            ("V5", ["CASE - STEADY STATE 1 - GENERAL", "CASE - STEADY STATE 2 - LOAD ASSIGNMENTS", "CASE - STEADY STATE 6 - CONSTANT DAMPING",
                "CASE - POWER SPECTRAL DENSITY 1 - GENERAL", "CASE - POWER SPECTRAL DENSITY 2 - LOAD ASSIGNMENTS", "CASE - POWER SPECTRAL DENSITY 6 - CONSTANT DAMPING", "FUNCTION - STEADY STATE - USER"]),
        })
            yield return ($"sdb saves26: {save} opens and reads as its .$2k (CPM_SAP_SAVES26)", () =>
            {
                var read = CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(Path.Combine(folder, save + ".sdb"))).Text);
                var sap = CsiProMax.CsiTables.CsiTableText.Parse(File.ReadAllText(Path.Combine(folder, save + ".$2k")));
                foreach (var table in tables)
                {
                    // Every save solved its steady state directly, so the solution type's place is not shown.
                    string Rows(Dictionary<string, List<Dictionary<string, string>>> t) => string.Join("\n", (t.GetValueOrDefault(table) ?? []).Select(r => string.Join(";", r.Where(x => x.Value.Length > 0 && x.Key != "SolType").OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + "=" + x.Value))).Order(StringComparer.Ordinal));
                    if (!sap.ContainsKey(table)) throw new Exception($"{save}.$2k has no {table}");
                    Equal(table, Rows(sap), Rows(read));
                }
            });
        // S03: 17 codes at their defaults; S04: Approximate, Y, Z, an elevation range and an eccentricity override; S05: user
        // coefficients, site classes, Method 1, latitude and longitude, zip code.
        foreach (var save in new[] { "S03", "S04", "S05" })
        {
            yield return ($"sdb saves26: {save}'s auto seismic loads written from their rows are {save} byte for byte", () => SeismicAgain(folder, save));
            yield return ($"sdb saves26: {save}'s auto seismic loads save into P01", () => Saved(folder, "P01", save, "AUTO SEISMIC", "LOAD PATTERN DEFINITIONS"));
        }
        yield return ("sdb saves26: section cuts on the Negative side are V3's, and read as its .$2k (CPM_SAP_SAVES26)", () =>
        {
            var model = ProgramModel.Open(Path.Combine(folder, "P01.sdb"));
            var file = new SdbEdits(model);
            double[][] quad = [[0, 0, 0], [10, 0, 0], [10, 0, 5], [0, 0, 5]];
            file.AddSectionCut(new SdbEdits.SdbCut("SC-POS", "ALL", Quad: quad));
            file.AddSectionCut(new SdbEdits.SdbCut("SC-NEG", "ALL", Quad: quad, Negative: true));
            file.AddSectionCut(new SdbEdits.SdbCut("SC-WTOP", "ALL", 2));
            file.AddSectionCut(new SdbEdits.SdbCut("SC-WBOT", "ALL", 2, 20, Negative: true));
            file.AddSectionCut(new SdbEdits.SdbCut("SC-SPOS", "ALL", 4));
            file.AddSectionCut(new SdbEdits.SdbCut("SC-SNEG", "ALL", 4, Negative: true));
            // The axes at the end are SAP2000's own to work out: its import left them 0 here, and P15f's save kept them.
            string Cut(Value c) { Array.Clear(c.Items![^1].Bytes); return Bytes(c); }
            var sap = ProgramModel.Open(Path.Combine(folder, "V3.sdb")).Section(1).Field("SectionCuts")!.Items!.ToDictionary(c => c.Field("Name")!.Text, Cut);
            if (sap.Count != 6) throw new Exception($"V3 has {sap.Count} section cuts");
            foreach (var c in model.Section(1).Field("SectionCuts")!.Items!.Where(c => sap.ContainsKey(c.Field("Name")!.Text)))
                if (sap[c.Field("Name")!.Text] != Cut(c)) throw new Exception($"section cut {c.Field("Name")!.Text} is not V3's");
            static string Rows(string text) => string.Join("\n", CsiProMax.CsiTables.CsiTableText.Parse(text)["SECTION CUTS 1 - GENERAL"].Select(r => string.Join(";", new[] { "CutName", "DefinedBy", "ResultType", "DesignType", "DesignAngle", "ElemSide" }.Select(k => r.GetValueOrDefault(k)))).Order(StringComparer.Ordinal));
            Equal("read", Rows(File.ReadAllText(Path.Combine(folder, "V3.$2k"))), Rows(SdbModel.S2k(ProgramFile.Read(Path.Combine(folder, "V3.sdb"))).Text));
        });
        yield return ("sdb saves26: V3's section cuts save into P01 through the Engine (CPM_SAP_SAVES26)", () => Saved(folder, "P01", "V3", "SECTION CUTS"));
        yield return ("sdb saves26: a Cartesian and a cylindrical system with grid lines are S09b byte for byte (CPM_SAP_SAVES26)", () =>
        {
            SdbEdits.SystemLine[] Lines(double step) => [.. "ABCD".Select((c, i) => new SdbEdits.SystemLine(0, c.ToString(), 6 * i, true, 8421504, true, false)),
                .. Enumerable.Range(0, 4).Select(i => new SdbEdits.SystemLine(1, (i + 1).ToString(), step * i, true, 8421504, true, false)),
                .. Enumerable.Range(0, 5).Select(i => new SdbEdits.SystemLine(2, "Z" + (i + 1), 3 * i, true, 8421504, true, false))];
            var model = ProgramModel.Open(Path.Combine(folder, "P01.sdb"));
            var file = new SdbEdits(model);
            file.AddCoordinateSystem("CSYS1", 0, 0, 0, 0, 0, 0, false, Lines(6), 1.5, true);
            file.AddCoordinateSystem("CSYS2", 0, 0, 0, 0, 0, 0, true, Lines(30), 1.5, true);
            var sap = ProgramModel.Open(Path.Combine(folder, "S09b.sdb")).Section(1);
            // SAP2000's form also put 2 in field 17 of GLOBAL's own lines (z001g has the same): the new systems are compared.
            static string New(Value root) => string.Concat(root.Field("CoordSystems")!.Items!.Skip(1).Select(Bytes));
            string a = New(model.Section(1)), b = New(sap);
            var at = Enumerable.Range(0, Math.Min(a.Length, b.Length)).FirstOrDefault(i => a[i] != b[i]);
            if (a != b) throw new Exception($"the Engine wrote {a.Length} bytes, SAP2000 {b.Length}; first difference at {at}: {Hex(a, at)} / {Hex(b, at)}");
        });
        yield return ("sdb saves26: S09b's systems save into P01 through the Engine (CPM_SAP_SAVES26)", () => Saved(folder, "P01", "S09b", "COORDINATE SYSTEMS", "GRID LINES"));
        // Moving loads: a general vehicle, a lane's data, results saved and a floor vibration set (S02).
        yield return ("sdb saves26: S02's vehicle, lane, results saved and vibration set are byte for byte (CPM_SAP_SAVES26)", () =>
            Same(folder, "P01", "S02", e =>
            {
                e.AddLane("CPM-LANE2", ["214"], 0, 3);
                e.SetLaneData("CPM-LANE2", 3, 3, false, 4, true, 10, 16711935);
                e.SetGeneralVehicle("VEH1", [new("Fixed Length", 0, 10, 5, 0), new("Fixed Length", 0, 10, 5, 0)], false);
                e.SetFloorVibrationSet("exset", "2", "4", "UNIFSS", "MODAL", 0.05, 20);
                e.SetMovingResultsSaved(true, 4);
            }, null, "ConcreteOverwrites")); // SAP2000 worked one number of a concrete design overwrite out again in that session
        yield return ("sdb saves26: S02's moving load rows are SAP2000's own (CPM_SAP_SAVES26)", () =>
        {
            static string Rows(string text) => string.Join("\n", CsiProMax.CsiTables.CsiTableText.Parse(text).Where(t => t.Key.StartsWith("VEHICLES", StringComparison.Ordinal) || t.Key.StartsWith("LANE DEF", StringComparison.Ordinal) || t.Key.StartsWith("FLOOR VIB", StringComparison.Ordinal))
                .SelectMany(t => t.Value.Select(r => t.Key + " " + string.Join(";", r.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + "=" + x.Value)))));
            Equal("read", Rows(File.ReadAllText(Path.Combine(folder, "S02.$2k"))), Rows(SdbModel.S2k(ProgramFile.Read(Path.Combine(folder, "S02.sdb"))).Text));
        });
        yield return ("sdb saves26: S02's moving load data saves into P01 through the Engine (CPM_SAP_SAVES26)", () => Saved(folder, "P01", "S02", "VEHICLES", "LANE DEF", "FLOOR VIB", "BRIDGE RESPONSE"));
        yield return ("sdb saves26: a general vehicle and a lane changed in the Engine reach the .sdb (CPM_SAP_SAVES26)", () =>
        {
            var output = Path.Combine(Path.GetTempPath(), "cpm-s26-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
            try
            {
                File.Copy(Path.Combine(folder, "S02.sdb"), output);
                var m = ProgramModelOpen.ReadItself(output)!.Model;
                var lane = m.Extras!.Lanes.Single();
                ExtrasDefs.SetVehicle(m, "VEH1", "", 1, [new Axle { Type = "Leading Load", Load = 35 }, new Axle { Type = "Fixed Length", Load = 145, Spacing = 4.3 }, new Axle { Type = "Variable Length", Load = 145, Spacing = 4.3, Max = 9, Uniform = 9.3 }, new Axle { Type = "Trailing Load", Uniform = 9.3 }], 0);
                ExtrasDefs.SetVehicle(m, "TRUCK", "", 1, [new Axle { Load = 35 }, new Axle { Load = 145, Spacing = 4.3 }], 0);
                ExtrasDefs.SetLane(m, lane.Name, lane.Frames, lane.Offset, lane.Width, new Dictionary<string, string> { ["DiscAlong"] = "1.5", ["DiscAcross"] = "1.5", ["DiscSpan"] = "Yes", ["DiscSpanFac"] = "8" });
                var r = SdbSave.Save(output, m, output);
                if (r.Refused.Count > 0) throw new Exception("refused: " + string.Join("; ", r.Refused.Take(4)));
                var x = ProgramModelOpen.ReadItself(output)!.Model.Extras!;
                if (!(x.Vehicles.Find(v => v.Name == "VEH1")!.Axles is [{ Load: 35 }, { Load: 145, Spacing: 4.3 }, { Type: "Variable Length", Max: 9, Uniform: 9.3 }, { Type: "Trailing Load", Uniform: 9.3 }])) throw new Exception("the changed vehicle");
                if (!(x.Vehicles.Find(v => v.Name == "TRUCK")!.Axles is [{ Type: "Leading Load", Load: 35 }, { Type: "Fixed Length", Load: 145, Spacing: 4.3 }] && x.VehicleClasses.Exists(c => c.Name == "TRUCK"))) throw new Exception("the new vehicle and its class");
                if (!(x.Lanes.Single().Data is { } d && d["DiscAlong"] == "1.5" && d["DiscSpanFac"] == "8" && d["DiscLaneFac"] == "10")) throw new Exception("the lane's discretization");
            }
            finally { File.Delete(output); }
        });
        // The load case, lane and vehicle settings of Ahmed's 2026-12-22 afternoon saves, each beside SAP2000's own export of the same file.
        for (var i = 1; i <= 12; i++)
        {
            var save = "W" + i;
            yield return ($"sdb saves26: {save}'s cases and moving load data read as SAP2000 exports them (CPM_SAP_SAVES26)", () => AsExported(folder, save));
        }
        // And every setting of theirs written by the Engine over the file each was made from.
        foreach (var (onto, from) in new[] { ("V1", "W1"), ("V1", "W2"), ("V2", "W3"), ("P01", "W5"), ("W5", "W10"), ("W10", "W5"), ("V1", "W11"), ("W11", "V1") })
            yield return ($"sdb saves26: {from}'s cases save into {onto} through the Engine (CPM_SAP_SAVES26)", () => Saved(folder, onto, from, "CASE - ", "LOAD CASE DEFINITIONS"));
        yield return ("sdb saves26: a nonlinear static case keeps its monitored joint when an earlier joint goes (CPM_SAP_SAVES26)", () =>
        {
            var mine = ProgramModel.Open(Path.Combine(folder, "W10.sdb"));
            var e = new SdbEdits(mine);
            string Watched() => string.Join(";", CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(mine.Section(1), mine.File.Program, mine.File.Version).Text)["CASE - STATIC 2 - NONLINEAR LOAD APPLICATION"].Select(r => r["Case"] + "=" + r["MonitorJt"]));
            var before = Watched();
            var frames = CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(mine.Section(1), mine.File.Program, mine.File.Version).Text)["CONNECTIVITY - FRAME"];
            var joints = mine.Section(1).Field("Points")!.Items!.Count;
            foreach (var f in frames.Where(f => f["JointI"] != "932" && f["JointJ"] != "932" && f["JointI"] != "183" && f["JointJ"] != "183"))
            {
                try { e.DeleteFrame(f["Frame"]); } catch (InvalidDataException) { continue; } catch (NotSupportedException) { continue; }
                if (mine.Section(1).Field("Points")!.Items!.Count < joints) break;
            }
            if (mine.Section(1).Field("Points")!.Items!.Count == joints) throw new Exception("no joint went with a frame");
            Equal("monitored joints", before, Watched());
        });
        // Damping by ratios of a mode's period: SAP2000 26's own words in the row (Ahmed 2026-12-23), as CD1 has it.
        foreach (var (words, unit) in new[] { ("Period Ratio", "Period"), ("Frequency Ratio", "Frequency") })
            yield return ($"sdb saves26: damping as a {words.ToLowerInvariant()} is written, reads back and goes again (CPM_SAP_SAVES26)", () =>
            {
                var output = Path.Combine(Path.GetTempPath(), "cpm-s26-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
                try
                {
                    File.Copy(Path.Combine(folder, "W11.sdb"), output);
                    const string Table = "CASE - DIRECT HISTORY 3 - VISCOUS PROPORTIONAL DAMPING";
                    string Row() => string.Join(";", CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(output)).Text)[Table].Single(r => r["Case"] == "CPM-NLD").OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + "=" + x.Value));
                    IReadOnlyList<string> Set(params (string, string)[] values)
                    {
                        var m = ProgramModelOpen.ReadItself(output)!.Model;
                        var row = m.Kept.Concat(m.DefinitionTables).Where(k => k.Key.EndsWith(Table, StringComparison.OrdinalIgnoreCase)).SelectMany(k => k.Value).Single(r => r["Case"] == "CPM-NLD");
                        row.Clear();
                        row["Case"] = "CPM-NLD";
                        foreach (var (k, v) in values) row[k] = v;
                        var r = SdbSave.Save(output, m, output);
                        if (r.Refused.Count > 0 || !r.Written) throw new Exception("refused: " + string.Join("; ", r.Refused.Take(4)));
                        return r.Edits;
                    }
                    var was = Row();
                    var edits = Set(("SpecifyType", words), ("Ratio1", "1"), ("Damping1", "0.03"), ("Ratio2", "0.125"), ("Damping2", "0.06"), ("Mode4Ratio", "2"));
                    if (edits.Any(x => x.EndsWith(EdbSave.NotProvenMark, StringComparison.Ordinal))) throw new Exception("said not proven: " + string.Join("; ", edits));
                    Equal("by ratio", $"Case=CPM-NLD;Damping1=0.03;Damping2=0.06;Mode4Ratio=2;Ratio1=1;Ratio2=0.125;SpecifyType={words}", Row());
                    // And back to what SAP2000 saved: the tick and the mode go too.
                    edits = Set([.. was.Split(';').Select(x => x.Split('=')).Where(x => x[0] != "Case").Select(x => (x[0], x[1]))]);
                    if (edits.Any(x => x.EndsWith(EdbSave.NotProvenMark, StringComparison.Ordinal))) throw new Exception("said not proven without a ratio");
                    Equal("as it was", was, Row());
                    var end = ProgramModel.Open(output).Section(1).Field("LoadCases")!.Items!.Single(c => c.Field("Name")?.Text == "CPM-NLD").Field("Damping2")!.Items!;
                    if (end[1].Number != 0 || end[2].Number != 1) throw new Exception("the tick stays");
                }
                finally { File.Delete(output); }
            });
        // CD1 (damping by ratios), CD2 (Consider Collapse with two frames) and CD3 (a group, a joint, a frame and an area), 2026-12-23.
        if (File.Exists(Path.Combine(folder, "CD3.sdb")))
        {
            const string Damping = "CASE - DIRECT HISTORY 3 - VISCOUS PROPORTIONAL DAMPING", Collapse = "CASE - DIRECT HISTORY 9 - COLLAPSE - OBJECTS TO REMOVE";
            SdbEdits.CollapseObject[] cd3 = [new("Group", "TRANSVERSE BEAMS", 0.75, 0.09375), new("Point", "4", 1, 0.125), new("Frame", "214", 1.25, 0.15625), new("Area", "63", 1.5, 0.1875)];
            foreach (var cd in new[] { "CD1", "CD2", "CD3" })
            {
                yield return ($"sdb saves26: {cd}'s cases save into W11 through the Engine (CPM_SAP_SAVES26)", () => Saved(folder, "W11", cd, "CASE - ", "LOAD CASE DEFINITIONS"));
                yield return ($"sdb saves26: {cd}'s collapse and damping read as its .$2k (CPM_SAP_SAVES26)", () =>
                {
                    var read = CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(Path.Combine(folder, cd + ".sdb"))).Text);
                    var sap = CsiProMax.CsiTables.CsiTableText.Parse(File.ReadAllText(Path.Combine(folder, cd + ".$2k")));
                    foreach (var table in new[] { Collapse, Damping })
                    {
                        // SAP2000 names CPM-LD's mode, 3 in the file, as "Live", and says No for a case that considers no collapse.
                        string Rows(Dictionary<string, List<Dictionary<string, string>>> t) => string.Join("\n", (t.GetValueOrDefault(table) ?? []).Where(r => r.GetValueOrDefault("IsCollapse") != "No")
                            .Select(r => string.Join(";", r.Where(x => x.Key is not ("GUID" or "Mode4Ratio")).OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + "=" + x.Value))));
                        Equal(table, Rows(sap), Rows(read));
                    }
                });
            }
            yield return ("sdb saves26: Consider Collapse is CD3's byte for byte on CD2 (CPM_SAP_SAVES26)", () => Same(folder, "CD2", "CD3", e => e.SetCollapse("CPM-NLD", cd3), null));
            yield return ("sdb saves26: damping by ratios is CD1's byte for byte on W11 (CPM_SAP_SAVES26)", () => Same(folder, "W11", "CD1", e =>
            {
                e.SetCaseDamping("CPM-NLD", new([], SdbEdits.CaseDamping.Proportion.ByRatio(2, 1.5, 0.03, 0.2, 0.06, false), []));
                e.SetCaseDamping("CPM-LD", new([], SdbEdits.CaseDamping.Proportion.ByRatio(3, 0.7, 0.04, 6, 0.05, true), []));
            }, null, "Windows"));
            yield return ("sdb saves26: an object a history removes is not deleted, and the places after a deleted one follow (CPM_SAP_SAVES26)", () =>
            {
                var file = ProgramModel.Open(Path.Combine(folder, "CD3.sdb"));
                var e = new SdbEdits(file);
                foreach (var (what, delete) in new (string, Action)[] { ("frame 214", () => e.DeleteFrame("214")), ("area 63", () => e.DeleteArea("63")) })
                    try { delete(); throw new Exception($"{what} went"); } catch (Exception x) when (x.Message.Contains("CPM-NLD")) { }
                e.SetCollapse("CPM-NLD", [cd3[2] with { ObjectName = "215" }]);
                e.DeleteFrame("214");
                var root = file.Section(1);
                var left = root.Field("LoadCases")!.Items!.Single(c => c.Field("Name")?.Text == "CPM-NLD").Field("NonlinearDisp")!.Items![0].Items!.SelectMany(p => p.Items ?? []).First(p => p.Name == "Removed").Items!.Single();
                Equal("the frame", "215", root.Field("Frames")!.Items![(int)left.Field("Object")!.Number - 1].Items![0].Text);
                e.SetCollapse("CPM-NLD", []);
            });
        }
        if (File.Exists(Path.Combine(folder, "S9ug.sdb"))) yield return ("sdb followers: the underground template's joint pattern values read as S9ug's .$2k has them, and go with their joint (CPM_SAP_SAVES26)", () =>
        {
            const string table = "JOINT PATTERN ASSIGNMENTS";
            static string Rows(Dictionary<string, List<Dictionary<string, string>>> t) => string.Join("\n", t[table].Select(r => $"{r["Joint"]} {r["Pattern"]} {r["Value"]}"));
            var m = ProgramModel.Open(Path.Combine(folder, "S9ug.sdb"));
            Equal(table, Rows(CsiProMax.CsiTables.CsiTableText.Parse(File.ReadAllText(Path.Combine(folder, "S9ug.$2k")))), Rows(CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(m.File).Text)));
            const string pressure = "AREA LOADS - SURFACE PRESSURE";
            static string All(Dictionary<string, List<Dictionary<string, string>>> t) => string.Join("\n", t[pressure].Select(r => string.Join(" ", r.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + "=" + x.Value))).Order(StringComparer.Ordinal));
            Equal(pressure, All(CsiProMax.CsiTables.CsiTableText.Parse(File.ReadAllText(Path.Combine(folder, "S9ug.$2k")))), All(CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(m.File).Text)));
            var root = m.Section(1);
            string Name(Value v) => root.Field("Points")!.Items![(int)v.Field("Point")!.Number - 1].Field("Name")!.Text;
            List<string> Held() => [.. root.Field("JointPatternValues")!.Items!.Select(v => $"{Name(v)} {v.Field("Pattern")!.Number} {v.Field("Value")!.Double:R}")];
            var before = Held();
            try { new SdbEdits(m).DeleteJointPattern("LatWater"); throw new Exception("a pattern with values went"); } catch (Exception x) when (x.Message.Contains("LatWater")) { }
            var joints = root.Field("Points")!.Items!.Select(p => p.Field("Name")!.Text).ToHashSet();
            var e = new SdbEdits(m);
            // Areas from the first until one takes a joint with it: neighbours share theirs.
            foreach (var a in root.Field("Areas")!.Items!.Select(a => a.Field("Name")?.Text ?? a.Items![0].Text).ToList())
                if (root.Field("Points")!.Items!.Count == joints.Count) e.DeleteArea(a);
            var areas = root.Field("Areas")!.Items!.Count;
            if (root.Field("AreaPressureLoads")!.Items!.Any(l => l.Field("Area")!.Number > areas)) throw new Exception("a pressure names an area that is not there");
            var left = root.Field("Points")!.Items!.Select(p => p.Field("Name")!.Text).ToHashSet();
            if (left.Count == joints.Count) throw new Exception("no joint went with an area");
            Equal("values left", string.Join("\n", before.Where(v => left.Contains(v.Split(' ')[0]))), string.Join("\n", Held()));
        });
        if (File.Exists(Path.Combine(folder, "LM1.sdb"))) yield return ("sdb followers: a lane's centre line stays in the file when a joint of its frame moves, and a tilted beam becomes a brace, as SAP2000 saved LM1 and LM2 (CPM_SAP_SAVES26)", () =>
        {
            foreach (var (after, joint, x, y, z) in new[] { ("LM1", "935", 0.4, -0.3, 0.0), ("LM2", "932", 0.25, 0.35, 0.15) })
            {
                var mine = ProgramModel.Open(Path.Combine(folder, "W4.sdb"));
                var e = new SdbEdits(mine);
                var follow = e.Followers();
                e.MoveJoint(joint, x, y, z);
                follow();
                Value a = mine.Section(1), b = ProgramModel.Open(Path.Combine(folder, after + ".sdb")).Section(1);
                Equal(after + "'s lanes", Bytes(b.Field("BridgeMisc")!.Field("Lanes")!), Bytes(a.Field("BridgeMisc")!.Field("Lanes")!));
                SameFrames(after, a, b);
            }
        });
        if (File.Exists(Path.Combine(folder, "AX1.sdb"))) yield return ("sdb followers: axes by two joints are SAP2000's own in AX1, and after a joint moves in AX2 and AX3 (CPM_SAP_SAVES26)", () =>
        {
            void Is(string before, string after, Action<SdbEdits> edit)
            {
                var mine = ProgramModel.Open(Path.Combine(folder, before + ".sdb"));
                var e = new SdbEdits(mine);
                var follow = e.Followers();
                edit(e);
                follow();
                Value a = mine.Section(1), b = ProgramModel.Open(Path.Combine(folder, after + ".sdb")).Section(1);
                SameFrames(after, a, b);
                Value Area(Value r) => r.Field("Areas")!.Items!.Single(x => x.Items![0].Text == "A-AX");
                foreach (var k in new[] { 18, 19, 20 }) Equal($"{after}'s area {k}", Numbers(Area(b).Items![k]), Numbers(Area(a).Items![k]));
                if (e.Unproven.Count > 0) throw new Exception("said to be not proven: " + string.Join("; ", e.Unproven));
            }
            Dictionary<string, string> Two(string plane, string one, string two) => new() { ["LocalPlane"] = plane, ["PlOption1"] = "Two Joints", ["PlVecJt1"] = "J-R1", ["PlVecJt2"] = "J-R2", ["CoordDir1"] = one, ["CoordDir2"] = two };
            Is("C2c", "AX1", e =>
            {
                e.AddJoint(101, 8, 31, "J-R1"); e.AddJoint(103, 9, 34, "J-R2");
                e.SetLocalAxes("Frame", "F-AX", 0, Two("12", "X", "Y"));
                var user = Two("13", "Z", "X"); (user["PlVecX"], user["PlVecY"], user["PlVecZ"]) = ("0.2", "0.3", "0.9");
                e.SetLocalAxes("Frame", "F-AY", 0, user);
                e.SetLocalAxes("Area", "A-AX", 0, Two("31", "Y", "X"));
            });
            Is("AX1", "AX2", e => e.MoveJoint("J-R2", 0.7, -1.1, 0.5));
            Is("AX1", "AX3", e => { e.MoveJoint("J-R1", -0.6, 0.9, 0.3); e.MoveJoint("7294", 0.5, 0.8, -0.4); });
            Is("C2c", "C2e", e => { e.MoveJoint("7294", 1, 1.5, 1); e.MoveJoint("7296", 1, 1.5, 3); e.MoveJoint("7299", 1, 1, 1); });
            // Read as SAP2000 exports them; the joints keep their names when an earlier joint goes, and are not deleted themselves.
            foreach (var save in new[] { "AX1", "AX2", "AX3" }) SameTables(folder, save, "FRAME LOCAL AXES ASSIGNMENTS 2", "AREA LOCAL AXES ASSIGNMENTS 2");
            var m = ProgramModel.Open(Path.Combine(folder, "AX1.sdb"));
            var edits = new SdbEdits(m);
            Value frame = m.Section(1).Field("Frames")!.Items!.Single(f => f.Items![0].Text == "F-AX");
            string Row() => string.Join(";", SdbEdits.AdvancedRow("Frame", frame, n => m.Section(1).Field("Points")!.Items![(int)n - 1].Items![0].Text)!.Values);
            var was = Row();
            var before = m.Section(1).Field("Points")!.Items!.Count;
            edits.DeleteFrame("F-AY");
            if (m.Section(1).Field("Points")!.Items!.Count == before) throw new Exception("no joint went with the frame");
            Equal("the joints", was, Row());
        });
        if (File.Exists(Path.Combine(folder, "NL1b.sdb"))) yield return ("sdb hinge overwrites: no load drop on and off makes the hinge of every kind again as SAP2000 does, NL1b to NL7 (CPM_SAP_SAVES26)", () =>
        {
            static Dictionary<string, string> Hinges(ProgramModel m) => m.Section(1).Field("BR")!.Field("HingeProperties")!.Items!.ToDictionary(h => h.Field("Name")!.Text, h => Convert.ToHexString(h.Items![^1].Bytes));
            void Is(string from, string to, bool noDrop, int kinds)
            {
                var mine = ProgramModel.Open(Path.Combine(folder, from + ".sdb"));
                var want = Hinges(ProgramModel.Open(Path.Combine(folder, to + ".sdb")));
                var e = new SdbEdits(mine);
                var frames = mine.Section(1).Field("Frames")!.Items!.Select(f => f.Items![0].Text).Where(f => want.ContainsKey(f + "H1")).ToList();
                if (frames.Count != kinds) throw new Exception($"{from}: {frames.Count} frames with a hinge");
                foreach (var f in frames) e.SetHingeOverwrites(f, false, null, null, noDrop, null);
                foreach (var (name, bytes) in Hinges(mine)) Equal($"{from} to {to}, {name}", want[name], bytes);
                if (e.Unproven.Count > 0) throw new Exception("said to be not proven: " + string.Join("; ", e.Unproven));
            }
            Is("NL1b", "NL2b", true, 6); Is("NL2b", "NL3b", false, 6); Is("NL4b", "NL5b", true, 8); Is("NL5b", "NL4b", false, 8); Is("NL6", "NL7", true, 8); Is("NL7", "NL6", false, 8);
            foreach (var save in new[] { "NL1b", "NL2b", "NL5b", "NL7" }) SameTables(folder, save, "FRAME HINGE ASSIGNS 09");
        });
        if (File.Exists(Path.Combine(folder, "AR1.sdb"))) yield return ("sdb area axes: areas with an inward corner have SAP2000's own axes and size in AR1, drawn and with a corner moved in AR2, and crossing edges are named (CPM_SAP_SAVES26)", () =>
        {
            static double[] Of(Value v) => [.. v.Items!.Select(x => x.Double)];
            static double[][] Corners(Value root, Value area) => [.. area.Items![5].Items!.Select(j => Of(root.Field("Points")!.Items![(int)j.Number - 1])[4..7])];
            static void Alike(string what, double[] want, double[] have) { if (want.Length != have.Length || want.Zip(have).Any(x => Math.Abs(x.First - x.Second) > 1e-11 * Math.Max(1, Math.Abs(x.First)))) throw new Exception($"{what}: SAP2000 {string.Join(" ", want)}, Engine {string.Join(" ", have)}"); }
            static double[] Shape(Value area) => [area.Items![10].Double, area.Items[11].Double, .. Of(area.Items[9])];
            var drawn = ProgramModel.Open(Path.Combine(folder, "AR1.sdb")).Section(1);
            var crossing = 0;
            foreach (var area in drawn.Field("Areas")!.Items!)
            {
                var (name, q) = (area.Items![0].Text, Corners(drawn, area));
                if (SdbEdits.EdgesCross(q) != name.StartsWith('B')) throw new Exception($"{name}: its edges {(name.StartsWith('B') ? "cross" : "do not cross")}");
                var mine = SdbEdits.AreaGeometry(q)!;
                Alike(name + "'s axes", Of(area.Items[20]), mine.Axes!);
                if (name.StartsWith('B')) crossing++; else Alike(name + "'s size", Shape(area), [mine.Perimeter, mine.Area, .. mine.Centre]);
            }
            if (crossing != 4) throw new Exception($"{crossing} crossing areas");
            // AR2's areas drawn as they were, 500 m along Y in AR1 (which has a shell section), and the same corner moved to where it is.
            var moved = ProgramModel.Open(Path.Combine(folder, "AR2.sdb")).Section(1);
            double[][] convex = [[0, 0], [4, 0.2], [3.7, 3], [0.2, 2.6]];
            var model = ProgramModel.Open(Path.Combine(folder, "AR1.sdb"));
            var e = new SdbEdits(model);
            var section = model.Section(1).Field("ShellSections")!.Items![0].Field("Name")!.Text;
            var x0 = 100.0;
            foreach (var up in new[] { "L", "W" }) for (var k = 0; k < 4; k++) foreach (var far in new[] { "I", "X" })
            {
                x0 += 6;
                var name = $"M{up}{k}{far}";
                var names = convex.Select((_, i) => $"{name}-{i}").ToArray();
                for (var i = 0; i < 4; i++) e.AddJoint(x0 + convex[i][0], 550 + convex[i][1], 10, names[i]);
                e.AddArea(names, section, name);
                var theirs = moved.Field("Areas")!.Items!.Single(a => a.Items![0].Text == name);
                var to = Corners(moved, theirs)[k];
                e.MoveJoint(names[k], to[0] - x0 - convex[k][0], to[1] - 50 - convex[k][1], to[2] - 10);
                var mine = model.Section(1).Field("Areas")!.Items!.Single(a => a.Items![0].Text == name);
                Alike(name + "'s axes", Of(theirs.Items![20]), Of(mine.Items![20]));
                var size = Shape(mine); size[3] -= 500;
                Alike(name + "'s size", Shape(theirs), size);
            }
            for (var i = 0; i < 4; i++) e.AddJoint(300 + new[] { 0, 4, 0.3, 3.6 }[i], new[] { 0, 0.2, 3, 3.4 }[i], 10, "BOW" + i);
            e.AddArea(["BOW0", "BOW1", "BOW2", "BOW3"], section, "BOW");
            if (!e.Unproven.Any(x => x.Contains("BOW, whose edges cross", StringComparison.Ordinal))) throw new Exception("an area whose edges cross says nothing of what SAP2000 does with it");
        });
        if (File.Exists(Path.Combine(folder, "HO1.sdb"))) yield return ("sdb hinge overwrites: read as SAP2000 exports HO1 to HO5, and saved into Y1a as it has them (CPM_SAP_SAVES26)", () =>
        {
            foreach (var save in new[] { "Y1a", "HO1", "HO2", "HO3", "HO4", "HO5" }) SameTables(folder, save, "FRAME HINGE ASSIGNS 09");
            string Own(string file) => Bytes(HingesOf(ProgramModel.Open(file).Section(1))[1].Field("Overwrites")!);
            // The hinges of the file, the one generated for B2 last: HO3 and HO5 may not drop load, so its curve is another there.
            static string Hinges(string file) => string.Join("\n", ProgramModel.Open(file).Section(1).Field("BR")!.Field("HingeProperties")!.Items!.Select(h => h.Field("Name")!.Text + " " + Convert.ToHexString(h.Items![^1].Bytes)));
            if (Hinges(Path.Combine(folder, "HO3.sdb")) == Hinges(Path.Combine(folder, "Y1a.sdb"))) throw new Exception("HO3's hinge is Y1a's");
            foreach (var save in new[] { "HO1", "HO2", "HO3", "HO4", "HO5" })
            {
                var output = Path.Combine(Path.GetTempPath(), "cpm-ho-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
                try
                {
                    File.Copy(Path.Combine(folder, "Y1a.sdb"), output);
                    var r = SdbSave.Save(output, ProgramModelOpen.ReadItself(Path.Combine(folder, save + ".sdb"))!.Model, output);
                    if (r.Refused.Count > 0) throw new Exception($"{save} refused: " + string.Join("; ", r.Refused.Take(4)));
                    // Under "no load drop" the ratio is not shown, so the Engine has none to write (HO5's 0.27).
                    string Seen(string file) => save == "HO5" ? Own(file)[..^16] : Own(file);
                    Equal(save, Seen(Path.Combine(folder, save + ".sdb")), Seen(output));
                    Equal(save + "'s hinges", Hinges(Path.Combine(folder, save + ".sdb")), Hinges(output));
                    // And back to the defaults.
                    r = SdbSave.Save(output, ProgramModelOpen.ReadItself(Path.Combine(folder, "Y1a.sdb"))!.Model, output);
                    if (r.Refused.Count > 0) throw new Exception($"{save} back refused: " + string.Join("; ", r.Refused.Take(4)));
                    Equal(save + " and back", Hinges(Path.Combine(folder, "Y1a.sdb")), Hinges(output));
                }
                finally { File.Delete(output); }
            }
        });
        // Hinges of every type on frames (2026-12-23): NL4b has the other five directions and force controlled ones, NL6 interacting, fibre and parametric.
        foreach (var save in new[] { "NL4b", "NL6", "NQ1", "NQ2a", "NQ2b", "NQ2c", "NQ2d", "NQ2e", "NQ2f", "NQ3", "NQ4Z1", "NQ4Z2", "NQ4S10" })
            if (File.Exists(Path.Combine(folder, save + ".sdb"))) yield return ($"sdb frame hinges: {save}'s, taken off and assigned again, are SAP2000's own byte for byte (CPM_SAP_SAVES26)", () => HingesAgain(Path.Combine(folder, save + ".sdb")));
        // Assign > Tendon (2026-12-23): TQ1 the group a tendon loads, TQ1D that group deleted, TQ2 force limits, TQ2D none, TQ3 its prestress, TQ4 its other
        // loads and TQ5 its temperature.
        foreach (var save in new[] { "TQ0", "TQ1", "TQ1D", "TQ2", "TQ2D", "TQ3", "TQ4", "TQ5" })
            if (File.Exists(Path.Combine(folder, save + ".$2k"))) yield return ($"sdb tendon loads: {save} reads as SAP2000's own export (CPM_SAP_SAVES26)", () =>
            {
                static string Tendons(string text) => XRows(CsiProMax.CsiTables.CsiTableText.Parse(text).Where(t => t.Key.StartsWith("TENDON L", StringComparison.Ordinal) || t.Key.StartsWith("TENDON M", StringComparison.Ordinal)
                    || t.Key.EndsWith("TENSION AND COMPRESSION LIMITS", StringComparison.Ordinal) || t.Key.StartsWith("CABLE", StringComparison.Ordinal) || t.Key.StartsWith("FRAME LOADS", StringComparison.Ordinal) || t.Key == "FRAME MATERIAL TEMPERATURES"));
                Equal("read", Tendons(File.ReadAllText(Path.Combine(folder, save + ".$2k"))), Tendons(SdbModel.S2k(ProgramFile.Read(Path.Combine(folder, save + ".sdb"))).Text));
            });
        foreach (var (onto, from) in new[] { ("TQ0", "TQ1"), ("TQ1", "TQ1D"), ("TQ1", "TQ0"), ("TQ0", "TQ2"), ("TQ2", "TQ2D"), ("TQ2D", "TQ2"), ("TQ0", "TQ3"), ("TQ3", "TQ0"), ("TQ0", "TQ4"), ("TQ4", "TQ0"), ("TQ0", "TQ5"), ("TQ5", "TQ0") })
            if (File.Exists(Path.Combine(folder, onto + ".sdb")) && File.Exists(Path.Combine(folder, from + ".sdb"))) yield return ($"sdb tendon loads: {onto} becomes {from} (CPM_SAP_SAVES26)", () => BecomesThe(folder, onto, from));
        // A tendon drawn in one go with its loads, prestress, limits and temperatures: TQ1 and TQ2 taken off, and drawn again from SAP2000's own rows.
        foreach (var save in new[] { "TQ1", "TQ2", "TQ3", "TQ4", "TQ5" })
            if (File.Exists(Path.Combine(folder, save + ".sdb"))) yield return ($"sdb tendon loads: {save}'s tendons drawn again with all they carry (CPM_SAP_SAVES26)", () =>
            {
                string own = Path.Combine(folder, save + ".sdb"), temp = Path.Combine(Path.GetTempPath(), "cpm-tq-" + Guid.NewGuid().ToString("N")[..8]), without = temp + "a.sdb", output = temp + "b.sdb";
                try
                {
                    Dictionary<string, List<Dictionary<string, string>>> Read(string sdb) => CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(sdb)).Text);
                    var less = Read(own);
                    foreach (var rows in less.Values) rows.RemoveAll(x => x.GetValueOrDefault("Tendon") is "TQ1" or "TQ2");
                    foreach (var (to, rows) in new[] { (without, less), (output, Read(own)) })
                    {
                        var r = SdbSave.Save(to == without ? own : without, rows, to);
                        if (!r.Written || r.Refused.Count > 0) throw new Exception("refused: " + string.Join("; ", r.Refused.Take(4)));
                    }
                    static string Tendons(Dictionary<string, List<Dictionary<string, string>>> t) => XRows(t.Where(x => x.Key.Contains("TENDON", StringComparison.Ordinal)), (_, f) => f == "GUID");
                    Equal("drawn again", Tendons(Read(own)), Tendons(Read(output)));
                }
                finally { File.Delete(without); File.Delete(output); }
            });
        // Displacement Inertia Loading, which SAP2000 has no table word for: DIL0's spectrum given the load pattern its form gave DIL2, and back.
        foreach (var (onto, from) in new[] { ("DIL0", "DIL2"), ("DIL2", "DIL0") })
            if (File.Exists(Path.Combine(folder, onto + ".sdb")) && File.Exists(Path.Combine(folder, from + ".sdb"))) yield return ($"sdb displacement inertia: {onto} becomes {from} (CPM_SAP_SAVES26)", () => BecomesThe(folder, onto, from));
        if (File.Exists(Path.Combine(folder, "DIL2.sdb"))) yield return ("sdb displacement inertia: DIL2 reads as SAP2000's own .$2k (CPM_SAP_SAVES26)", () =>
        {
            const string loads = "CASE - RESPONSE SPECTRUM 2 - LOAD ASSIGNMENTS";
            string Of(string text) => string.Join("\n", CsiProMax.CsiTables.CsiTableText.Parse(text)[loads].Select(x => string.Join(";", x.Where(f => f.Value.Length > 0).Select(f => $"{f.Key}={f.Value}").Order(StringComparer.Ordinal))).Order(StringComparer.Ordinal));
            var text = SdbModel.S2k(ProgramFile.Read(Path.Combine(folder, "DIL2.sdb"))).Text;
            Equal("the spectrum loads", Of(File.ReadAllText(Path.Combine(folder, "DIL2.$2k"))), Of(text));
            var read = CsiProMax.S2k.S2kReader.Read(text);
            var c = CsiProMax.Model.AnalysisDefs.ReadCase(read.Model.LoadCases.Find(x => x.Name == "RS-SYS") ?? throw new Exception("not read: " + string.Join("; ", read.Notes.Where(n => n.Contains("RS-")))));
            Equal("in the Engine", "pattern Bollard UNIFRS 1", $"{c.Loads[0].Kind} {c.Loads[0].Name} {c.Loads[0].Function} {c.Loads[0].Factor}");
        });
        if (File.Exists(Path.Combine(folder, "DIL2.sdb"))) yield return ("sdb displacement inertia: the spectrum keeps its load pattern when another pattern goes in before it (CPM_SAP_SAVES26)", () =>
        {
            const string loads = "CASE - RESPONSE SPECTRUM 2 - LOAD ASSIGNMENTS", patterns = "LOAD PATTERN DEFINITIONS";
            var output = Path.Combine(Path.GetTempPath(), "cpm-dil-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
            try
            {
                Dictionary<string, List<Dictionary<string, string>>> Read(string sdb) => CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(sdb)).Text);
                var own = Path.Combine(folder, "DIL2.sdb");
                var rows = Read(own);
                rows[patterns].Add(new(StringComparer.OrdinalIgnoreCase) { ["LoadPat"] = "CPM-NEW", ["DesignType"] = "Live", ["SelfWtMult"] = "0" });
                var r = SdbSave.Save(own, rows, output);
                if (!r.Written || r.Refused.Count > 0) throw new Exception("refused: " + string.Join("; ", r.Refused.Take(4)));
                Equal("the load", "Bollard", Read(output)[loads].First(x => x["Case"] == "RS-SYS")["LoadName"]);
            }
            finally { File.Delete(output); }
        });
        yield return ("sdb followers: axes by two joints turn when one of the joints moves, and it is not deleted; axes in another system are not written as GLOBAL (CPM_SAP_SAVES26)", () =>
        {
            var m = ProgramModel.Open(Path.Combine(folder, "P01.sdb"));
            var root = m.Section(1);
            var e = new SdbEdits(m);
            var points = root.Field("Points")!.Items!;
            var frame = root.Field("Frames")!.Items!.Single(f => f.Field("Name")!.Text == "213");
            // A joint of its own at the end of a line that is not along the frame.
            e.AddJoint(1000, 1000, 1000, "CPM-FAR");
            string At(long place) => points[(int)place - 1].Field("Name")!.Text;
            Dictionary<string, string> Row() => new() { ["LocalPlane"] = "12", ["PlOption1"] = "Two Joints", ["PlCoordSys"] = "GLOBAL", ["PlVecJt1"] = At(frame.Field("JointI")!.Number), ["PlVecJt2"] = "CPM-FAR" };
            e.SetLocalAxes("Frame", "213", 0, Row());
            string Record() => Bytes(frame);
            var was = Record();
            var follow = e.Followers();
            e.MoveJoint("CPM-FAR", 0, 500, -900);
            if (Record() != was) throw new Exception("the frame was changed before the followers");
            follow();
            var turned = Record();
            if (turned == was) throw new Exception("the axes stayed as they were");
            e.SetLocalAxes("Frame", "213", 0, Row());
            Equal("the axes", Record(), turned);
            // The same vector in a second coordinate system.
            var vector = frame.Items!.Single(v => v.Class == "TYVectorSpecification");
            vector.Items![1].Number = 2;
            if (SdbEdits.AdvancedRow("Frame", frame, At, n => "CSYS" + n)!["PlCoordSys"] != "CSYS2") throw new Exception("read as GLOBAL");
            try { e.SetLocalAxes("Frame", "213", 10, Row()); } catch (Exception x) when (x.Message.Contains("other than GLOBAL")) { return; }
            throw new Exception("written as GLOBAL");
        });
        if (File.Exists(Path.Combine(folder, "Z4.sdb"))) yield return ("sdb saves26: a nonlinear multi-step case keeps its monitored joint when an earlier joint goes (CPM_SAP_SAVES26)", () =>
        {
            var root = ProgramModel.Open(Path.Combine(folder, "Z4.sdb")) is var mine ? mine.Section(1) : throw new Exception();
            var e = new SdbEdits(mine);
            var points = root.Field("Points")!.Items!;
            var c = root.Field("LoadCases")!.Items!.Single(x => x.Field("Name")!.Text == "MSN");
            int Place() => BitConverter.ToInt32(c.Field("NonlinearDisp")!.Items![0].Items![0].Bytes, 4);
            string Watched() => points[Place() - 1].Field("Name")!.Text;
            var (joint, place) = (Watched(), Place());
            // Frame 45 has a joint of its own before the monitored one.
            e.DeleteFrame("45");
            if (Place() != place - 1) throw new Exception($"the monitored place is {Place()}, not {place - 1}");
            Equal("monitored joint", joint, Watched());
        });
        // Y1d's hinges on frames come after its hinge properties; Y1p is a kN, m model, whose hinges keep two stresses in kN.
        foreach (var save in new[] { "Y1d", "Y1p" })
            if (File.Exists(Path.Combine(folder, save + ".sdb"))) yield return ($"sdb saves26: a force controlled hinge added to {save} is SAP2000's default one with its values, and the generated hinges stay (CPM_SAP_SAVES26)", () =>
            {
                var model = ProgramModel.Open(Path.Combine(folder, save + ".sdb"));
                var e = new SdbEdits(model);
                List<Value> list = model.Section(1).Field("BR")!.Field("HingeProperties")!.Items!;
                byte[] Of(string name) => list.Single(h => h.Field("Name")!.Text == name).Items![^1].Bytes;
                var before = list.ToDictionary(h => h.Field("Name")!.Text, h => Convert.ToHexString(h.Items![^1].Bytes));
                var kind = SdbEdits.HingeKinds.Single(k => k.What == "Force Controlled Moment M3");
                e.AddHingeOfKind("KIND", kind);
                e.PutHingeRows("ROWS", new SdbEdits.HingeRows([.. kind.Tables.Select(t => (t.Table, t.Rows.Select(SdbEdits.HingeKind.Fields).ToList()))]));
                Equal("the new hinge", Convert.ToHexString(Of("KIND")), Convert.ToHexString(Of("ROWS")));
                foreach (var (name, was) in before) Equal(name, was, Convert.ToHexString(Of(name)));
            });
        // FH1 (2026-12-23) has a user specified moment, which was read as a ratio of 1 and so lost at the next save.
        if (File.Exists(Path.Combine(folder, "FH1.sdb"))) yield return ("sdb saves26: a force controlled hinge with a user specified moment is read as SAP2000 exports it and written back as it has it (CPM_SAP_SAVES26)", () =>
        {
            const string table = "HINGES DEF 05 - NONINTERACTING - FORCE CONTROL";
            var model = ProgramModel.Open(Path.Combine(folder, "FH1.sdb"));
            var e = new SdbEdits(model);
            List<Value> list = model.Section(1).Field("BR")!.Field("HingeProperties")!.Items!;
            string Of(string name) => Convert.ToHexString(list.Single(h => h.Field("Name")!.Text == name).Items![^1].Bytes);
            string Row(string name)
            {
                var s2k = CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(model.Write())).Text);
                return string.Join(" ", s2k[table].Single(r => r["HingeName"] == name).Where(f => f.Key != "HingeName").Select(f => $"{f.Key}={f.Value}"));
            }
            void Put(string name, string row) => e.PutHingeRows(name, new SdbEdits.HingeRows([(table, [SdbEdits.HingeKind.Fields(row)])]));
            const string rest = "IOPos=0.5 LSPos=0.8 CPPos=1 IONeg=-0.5 LSNeg=-0.8 CPNeg=-1";
            const string own = "DOFType=\"Moment M3\" Symmetric=No DropLoad=No MaxType=Value MomentPos=123 MomentNeg=-124 " + rest;
            Equal("SAP2000's", own.Replace("\"", ""), Row("FH1"));
            Put("AGAIN", own);
            // Four marks of the unused interaction surface are 2 in one made in SAP2000's form (3 in S10's FH8) and 4 in every one made by table.
            var (its, ours) = (Convert.FromHexString(Of("FH1")), Convert.FromHexString(Of("AGAIN")));
            foreach (var i in new[] { 3847, 4691, 5535, 5923 }) { Equal("the mark at " + i, "2 4", its[i] + " " + ours[i]); ours[i] = its[i]; }
            Equal("written again", Convert.ToHexString(its), Convert.ToHexString(ours));
            Put("RATIO", own.Replace("MaxType=Value MomentPos=123 MomentNeg=-124", "MaxType=Ratio RatioPos=1 RatioNeg=1"));
            Put("AGAIN", own.Replace("MaxType=Value MomentPos=123 MomentNeg=-124", "MaxType=Ratio RatioPos=1 RatioNeg=1"));
            Equal("back to a ratio", Of("RATIO"), Of("AGAIN"));
            var axial = own.Replace("Moment M3", "Axial P").Replace("MomentPos", "ForcePos").Replace("MomentNeg", "ForceNeg");
            Put("AXIAL", axial);
            Equal("an axial one", axial.Replace("\"", ""), Row("AXIAL"));
        });
        if (File.Exists(Path.Combine(folder, "Z6a.sdb"))) yield return ("sdb saves26: an auto select list and the frame on it keep their sections when a section before them goes (CPM_SAP_SAVES26)", () =>
        {
            var model = ProgramModel.Open(Path.Combine(folder, "Z6a.sdb"));
            var e = new SdbEdits(model);
            var sections = model.Section(1).Field("FrameSections")!.Items!;
            e.AddShapedSection("GONE", "I1", 1, new Dictionary<string, double>());
            e.AddShapedSection("I6", "I2", 1, new Dictionary<string, double>());
            e.SetAutoSelect("AUTO2", ["I6"]);
            e.SetAutoSelect("AUTO3", ["I1", "I6", "I5"], "I6");
            e.SetFrameSection("B1", "AUTO3");
            string Now() => string.Join(" ", sections.Where(s => s.Field("Shape")!.Number == 12).Select(s => s.Field("Name")!.Text + "=" + sections[BitConverter.ToInt32(s.Items![56].Bytes, 4) - 1].Field("Name")!.Text))
                + " B1=" + sections[BitConverter.ToInt32(model.Section(1).Field("Frames")!.Items!.Single(f => f.Field("Name")!.Text == "B1").Items![9].Bytes, 0) - 1].Field("Name")!.Text;
            Equal("before", "AUTO1=I3 AUTO2=I6 AUTO3=I6 B1=AUTO3", Now());
            e.DeleteFrameSection("GONE");
            Equal("after", "AUTO1=I3 AUTO2=I6 AUTO3=I6 B1=AUTO3", Now());
        });
        if (File.Exists(Path.Combine(folder, "Y1d.sdb"))) yield return ("sdb saves26: the hinges generated for frames go with their frame and name the later frames by their new places (CPM_SAP_SAVES26)", () =>
        {
            var model = ProgramModel.Open(Path.Combine(folder, "Y1d.sdb"));
            var e = new SdbEdits(model);
            var root = model.Section(1);
            var frames = root.Field("Frames")!.Items!;
            var list = root.Field("BR")!.Field("HingeProperties")!.Items!;
            string Now() => string.Join(" ", list.Select(h => (Name: h.Field("Name")!.Text, Bytes: h.Items![^1].Bytes)).Where(h => BitConverter.ToInt32(h.Bytes, h.Bytes.Length - 15) == 2)
                .Select(h => h.Name + "=" + frames[BitConverter.ToInt32(h.Bytes, h.Bytes.Length - 11) - 1].Field("Name")!.Text));
            string all = string.Join(" ", Enumerable.Range(1, 9).Select(k => $"CPM-F{k}H1=CPM-F{k}"));
            Equal("before", all, Now());
            var plain = frames.First(f => !f.Field("Name")!.Text.StartsWith("CPM-F", StringComparison.Ordinal)).Field("Name")!.Text;
            e.DeleteFrame(plain);
            Equal("a frame before them gone", all, Now());
            e.DeleteFrame("CPM-F3");
            Equal("a frame with a hinge gone", all.Replace(" CPM-F3H1=CPM-F3", ""), Now());
            var rows = CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(model.Write())).Text)["FRAME HINGE ASSIGNS 02 - USER DEFINED PROPERTIES"];
            if (rows.Exists(x => x["Frame"] == "CPM-F3") || !rows.Exists(x => x["Frame"] == "CPM-F4") || !e.Unproven.Any(u => u.Contains("CPM-F3"))) throw new Exception($"{rows.Count} hinges on frames; not proven: {string.Join("; ", e.Unproven)}");
        });
        if (File.Exists(Path.Combine(folder, "Y1d.sdb"))) yield return ("sdb saves26: a Moment M3 hinge frames have is made a shear V2 one, on the frames too (CPM_SAP_SAVES26)", () =>
        {
            var file = ProgramModel.Open(Path.Combine(folder, "Y1d.sdb"));
            var e = new SdbEdits(file);
            var hinged = CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(file.Write())).Text)["FRAME HINGE ASSIGNS 02 - USER DEFINED PROPERTIES"].Select(x => x["Frame"]).ToHashSet();
            var bare = file.Section(1).Field("Frames")!.Items!.Select(f => f.Field("Name")!.Text).First(n => !hinged.Contains(n));
            var v2 = SdbSave.DefaultHingeM3 with { Direction = 2 };
            e.AddHingeM3("V2", v2);
            e.AssignUserHinge(bare, "V2", 0.1);
            // Every direction goes on frames since NQ1 to NQ4 (2026-12-23), so a hinge frames have can change its own.
            e.SetHingeM3("CPM-H10", v2);
            var rows = CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(file.Write())).Text);
            var said = rows.Where(t => t.Key.StartsWith("HINGES DEF", StringComparison.OrdinalIgnoreCase)).SelectMany(t => t.Value).Where(r => r.GetValueOrDefault("HingeName") == "CPM-H10").SelectMany(r => r.Values).ToList();
            if (!said.Contains("Shear V2") || said.Contains("Moment M3")) throw new Exception("CPM-H10 reads " + string.Join(", ", said));
        });
        if (File.Exists(Path.Combine(folder, "Z4.sdb"))) yield return ("sdb saves26: what no save shows of multi-step loads, additional modal damping, typed surfaces and auto select lists is said to be not proven (CPM_SAP_SAVES26)", () =>
        {
            void Says(string save, string what, Action<SdbEdits> edit) { var e = new SdbEdits(ProgramModel.Open(Path.Combine(folder, save + ".sdb"))); edit(e); if (!e.Unproven.Any(u => u.Contains(what))) throw new Exception($"{what}: said {string.Join("; ", e.Unproven)}"); }
            Says("Z4", "Repeat Range", e => e.SetMultiStepLoads("MSN", [new("DEAD", 1, Extrapolate: "Repeat Range")]));
            Says("W1", "additional modal damping", e => e.SetCaseDamping(ProgramModelCase("W1", 7), new([], null, []), true, "MODAL"));
            Says("Z6a", "even number", e => e.SetAutoSelect("AUTO1", ["I1", "I2"]));
            var clean = new SdbEdits(ProgramModel.Open(Path.Combine(folder, "Z4.sdb")));
            clean.SetMultiStepLoads("MSN", [new("DEAD", 1.2, true, 2, 7, 3)]);
            if (clean.Unproven.Count > 0) throw new Exception("Z4's own load is said to be not proven");
            string ProgramModelCase(string save, int type) => ProgramModel.Open(Path.Combine(folder, save + ".sdb")).Section(1).Field("LoadCases")!.Items!.First(c => c.Field("Type")!.Number == type).Field("Name")!.Text;
        });
        // W9's two histories have no load, which the Engine gives no case for.
        yield return ("sdb saves26: W9's starts from a nonlinear case save into W5 through the Engine (CPM_SAP_SAVES26)", () => Saved(folder, "W5", "W9", ["NLD-ST", "LD-ST"], "CASE - ", "LOAD CASE DEFINITIONS"));
        yield return ("sdb saves26: a direct history starts from a nonlinear static case as in W9 (CPM_SAP_SAVES26)", () => Same(folder, "W9", "W9", e =>
        {
            foreach (var c in new[] { "LS-ST", "NL2", "MOD-ST", "RITZ-ST", "BUC-ST", "NLD-ST", "LD-ST" }) { e.SetInitialCase(c, null); e.SetInitialCase(c, "NL1"); }
        }, null));
        foreach (var w in new[] { "W4", "W12" }) yield return ($"sdb saves26: {w}'s lanes and vehicles save into S02 through the Engine (CPM_SAP_SAVES26)", () => Saved(folder, "S02", w, "VEHICLES", "LANE DEF", "BRIDGE RESPONSE"));
        yield return ("sdb saves26: W8's moving load results save into W4 through the Engine (CPM_SAP_SAVES26)", () => Saved(folder, "W4", "W8", "BRIDGE RESPONSE"));
        // Staged construction, steady state and power spectral density cases: made at SAP2000's defaults (S08 from P01) and changed (V5 from S08, W7 from V5).
        yield return ("sdb saves26: a staged, a steady state and a power spectral density case are S08's byte for byte (CPM_SAP_SAVES26)", () => SameCases(folder, "P01", "S08", e =>
        {
            e.AddStagedCase("CPM-STG", [new(0, [new("Add Structure", "Group", "ALL")])]);
            e.AddFrequencyCase("CPM-SS", 11);
            e.AddFrequencyCase("CPM-PSD", 12);
        }));
        yield return ("sdb saves26: stages, frequencies, damping and phased loads are V5's byte for byte (CPM_SAP_SAVES26)", () => SameCases(folder, "S08", "V5", e =>
        {
            e.SetStages("CPM-STG", [new(10, [new("Add Structure", "Group", "ALL", 3), new("Load Objects", "Group", "ALL", 0, "DEAD", 1.1)], true, "ONE", "first"),
                new(20, [new("Load Objects", "Group", "ALL", 0, "Live", 0.7), new("Remove Structure", "Frame", "214")])]);
            e.SetFrequencyCase("CPM-SS", false, "MODAL", 0.5, 12, 24, SdbEdits.HystereticDamping.Constant(0.01, 0.04), [new(false, "DEAD", "CPM-FSS", 1.5), new(true, "U1", "CPM-FSS", 9.80665, 15, 30)]);
            e.SetFrequencyCase("CPM-PSD", false, "MODAL", 0.6, 13, 26, SdbEdits.HystereticDamping.Constant(0.02, 0.03), [new(false, "DEAD", "CPM-FPSD", 1.5), new(true, "U1", "CPM-FPSD", 9.80665, 15, 30)]);
        }));
        foreach (var (onto, from) in new[] { ("P01", "S08"), ("S08", "V5"), ("V5", "S08"), ("P01", "V5"), ("V5", "W7"), ("W7", "V5") })
            yield return ($"sdb saves26: {from}'s stages and frequency cases save into {onto} through the Engine (CPM_SAP_SAVES26)", () => Saved(folder, onto, from, "CASE - ", "LOAD CASE DEFINITIONS"));
        yield return ("sdb saves26: a stage keeps its frame and its patterns when an earlier frame goes and a pattern comes (CPM_SAP_SAVES26)", () =>
        {
            var mine = ProgramModel.Open(Path.Combine(folder, "V5.sdb"));
            var e = new SdbEdits(mine);
            string Stages() => string.Join(";", CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(mine.Section(1), mine.File.Program, mine.File.Version).Text)["CASE - STATIC 6 - NONLINEAR STAGE DATA"].Select(r => r["ObjName"] + " " + r.GetValueOrDefault("LoadName")));
            var before = Stages();
            e.DeleteFrame(mine.Section(1).Field("Frames")!.Items![0].Field("Name")!.Text);
            e.AddLoadPattern("CPM-NEW", "Live");
            Equal("stages", before, Stages());
            try { e.DeleteFrame("214"); } catch (Exception x) when (x.Message.Contains("CPM-STG")) { return; }
            throw new Exception("frame 214, which a stage names, went");
        });
        // A cable, a solid and a link named by a stage (NP2, 2026-12-23): the cable by its place in the frames' list.
        if (File.Exists(Path.Combine(folder, "NP2.sdb"))) yield return ("sdb saves26: a stage keeps its cable, solid and link when an earlier frame goes, and one it names does not go (CPM_SAP_SAVES26)", () =>
        {
            var mine = ProgramModel.Open(Path.Combine(folder, "NP2.sdb"));
            var e = new SdbEdits(mine);
            string Stages() => string.Join(";", CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(mine.Section(1), mine.File.Program, mine.File.Version).Text)["CASE - STATIC 6 - NONLINEAR STAGE DATA"].Select(r => r["ObjType"] + " " + r["ObjName"]));
            var before = Stages();
            e.DeleteFrame(mine.Section(1).Field("Frames")!.Items![0].Field("Name")!.Text);
            Equal("stages", before, Stages());
            foreach (var (what, delete) in new (string, Action)[] { ("cable", () => e.DeleteFrame("C25-CAB")), ("solid", () => e.DeleteSolid("C25-SD1")), ("link", () => e.DeleteLink("C25-SO1")) })
            {
                try { delete(); } catch (Exception x) when (x.Message.Contains("C25-SG2")) { continue; }
                throw new Exception($"the {what}, which a stage names, went");
            }
        });
        // The last link in the list, in a group: the group would keep the place of a link that is not there.
        if (File.Exists(Path.Combine(folder, "X4a.sdb"))) yield return ("sdb saves26: the last link is not deleted while a group holds it (CPM_SAP_SAVES26)", () =>
        {
            var mine = ProgramModel.Open(Path.Combine(folder, "X4a.sdb"));
            var links = mine.Section(1).Field("Links")!.Items!;
            var group = mine.Section(1).Field("Groups")!.Items!.First(g => g.Field("Name")!.Text != "ALL");
            var held = group.Items![24].Items!;
            held[0].Number = 1;
            held[1].Items = [new Value { Kind = held[0].Kind, Number = links.Count }];
            (held[1].Rows, held[1].Columns) = (1, 1);
            try { new SdbEdits(mine).DeleteLink(links[^1].Items![0].Text); } catch (Exception x) when (x.Message.Contains(group.Field("Name")!.Text)) { return; }
            throw new Exception("the link went and the group still names its place");
        });
        // Quick Start's Parabolic Tendon 1 over two spans on a tendon drawn straight between its joints (S4a): made straight, then shaped again.
        yield return ("sdb saves26: a tendon given S4a's two parabolic spans is SAP2000's own record, and saves through the Engine (CPM_SAP_SAVES26)", () =>
        {
            var flat = Path.Combine(Path.GetTempPath(), "cpm-s4a-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
            try
            {
                var mine = ProgramModel.Open(Path.Combine(folder, "S4a.sdb"));
                Value Tendon() => mine.Section(1).Field("Frames")!.Items!.First(f => f.Field("Name")?.Text == "1" && f.Field("PTTendon")?.Field("Segments")?.Items is { Count: > 0 });
                var sap = ProgramModel.Open(Path.Combine(folder, "S4a.sdb")).Section(1).Field("Frames")!.Items!.First(f => f.Field("Name")?.Text == "1");
                // Its seven calculator points as pictured (s4-parabolic1-2span-layout); no table has them, so the Engine's tendon has none.
                var pt = sap.Field("PTTendon")!;
                var calc = pt.Field("CalcPoints")!.Items!.Select(p => string.Join(" ", new[] { "Coord1", "Coord2", "Slope" }.Select(k => p.Field(k)!.Double.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture))));
                Equal("calculator points", "0 0.3048 -0.5419|2.25 -0.3048 0|4.25 0.1385 0.4433|5 0.3048 0|5.75 0.1385 -0.4433|7.75 -0.3048 0|10 0.3048 0.5419", string.Join("|", calc));
                foreach (var k in new[] { "CalcPlane", "NumCalcPoints", "CalcSegments" }) pt.Field(k)!.Number = 0;
                pt.Field("CalcPoints")!.Items = null;
                var segs = sap.Field("PTTendon")!.Field("Segments")!.Items!.Select(s => (s.Field("Type")!.Number, s.Field("X")!.Double, s.Field("Y")!.Double, s.Field("Z")!.Double)).ToList();
                var e = new SdbEdits(mine);
                e.SetTendonShape("1", 1.524, (0, 0, 5), [(SdbEdits.TendonLinear, 10, 0, 5)]);
                mine.Write(flat);
                var (_, x, y, z) = segs[0];
                e.SetTendonShape("1", 1.524, (x, y, z), segs.Skip(1).ToList());
                // Tendon Data cuts each half parabola in two (24 pieces here); a tendon that came in by its tables is cut in equal steps along
                // its chord (P1-P3, S1-S2), and the Engine writes those: its points, their number, the pieces' lengths and their sum are left out.
                var items = Tendon().Items!;
                var at = items.FindIndex(v => v.Name == "CurvePoints");
                foreach (var k in new[] { 18, at - 1, at, 45 }) sap.Items![k] = items[k];
                if (Off(Tendon(), sap, "") is { } off) throw new Exception(off);
                var r = SdbSave.Save(flat, ProgramModelOpen.ReadItself(Path.Combine(folder, "S4a.sdb"))!.Model, flat);
                if (r.Refused.Count > 0) throw new Exception("refused: " + string.Join("; ", r.Refused.Take(4)));
                if (Off(ProgramModel.Open(flat).Section(1).Field("Frames")!.Items!.First(f => f.Field("Name")?.Text == "1"), sap, "") is { } saved) throw new Exception("saved: " + saved);
            }
            finally { File.Delete(flat); }
            // A number to a part in 10^12: SAP2000's points on a parabola carry its own last-digit rounding.
            static string? Off(Value a, Value b, string path)
            {
                if (a.Kind == CsiProMax.ProgramFiles.RecordLayouts.Kind.Double) return Math.Abs(a.Double - b.Double) <= 1e-12 * Math.Max(1, Math.Abs(b.Double)) ? null : $"{path}: {a.Double:R}, SAP2000 {b.Double:R}";
                if (a.Items is { } x && b.Items is { } y) return x.Count != y.Count ? $"{path}: {x.Count} items, SAP2000 {y.Count}" : x.Select((v, i) => Off(v, y[i], path + "/" + i)).FirstOrDefault(v => v is not null);
                return a.Number == b.Number && a.Text == b.Text ? null : $"{path}: {a.Number} {a.Text}, SAP2000 {b.Number} {b.Text}";
            }
        });
        // What the Engine has no form for stays in the file: S08 saved unchanged keeps its stages, steady state and PSD cases,
        // and named sets and layers go into P01 through the Engine's own model.
        yield return ("sdb saves26: S08 saved from the Engine keeps its cases (CPM_SAP_SAVES26)", () => Saved(folder, "S08", null, "CASE - ", "LOAD CASE DEFINITIONS"));
        yield return ("sdb saves26: S01's named sets save into P01 through the Engine (CPM_SAP_SAVES26)", () => Saved(folder, "P01", "S01", "FRAME PROPERTY MODIFIER", "AREA STIFFNESS MODIFIER", "FRAME RELEASE DEFINITIONS"));
        // The X saves (Ahmed's PC, 2026-12-22 evening), each one change made by SAP2000's own tables or API: supports of every mix (X1),
        // curves changed (X2), hinges (X3), links (X4), stages (X5), seismic User Loads (X7), definitions deleted that were not the last (X8),
        // cables on a slope (X9) and the wind choices no save had (X12). The rows read are SAP2000's own export of the file, and those rows
        // saved into the file it was made from give its records.
        if (File.Exists(Path.Combine(folder, "FD04.sdb"))) yield return ("sdb xsaves: a foundation property deleted leaves the foundations drawn on theirs (CPM_SAP_SAVES26)", () => FoundationPropertyGoes(folder));
        if (File.Exists(Path.Combine(folder, "X10a.sdb"))) yield return ("sdb xsaves: a group deleted leaves a lane and moving load results on their own (CPM_SAP_SAVES26)", () => GroupBeforeAUsedOneGoes(folder));
        if (File.Exists(Path.Combine(folder, "Q3d.sdb"))) yield return ("sdb xsaves: a weld constraint is Q3d's record (CPM_SAP_SAVES26)", () => WeldAsSaved(folder));
        foreach (var save in new[] { "Y6b", "Y6c" }.Where(s => File.Exists(Path.Combine(folder, s + ".sdb"))))
            yield return ($"sdb xsaves: {save}'s ASCE 7-22 and NBCC 2020 winds are the window's records (CPM_SAP_SAVES26)", () => WindOfTheWindow(folder, save));
        foreach (var (onto, from) in new[] { ("P01", "X1a"), ("P01", "X1a2"), ("P01", "X1a3"), ("P01", "X1a4"), ("P01", "X1a5"), ("P01", "X1a6"), ("P01", "X1c"), ("P1", "X2a"), ("P1", "X2b"), ("S14b", "X3a"), ("S14b", "X3b"), ("S14b", "X3c"),
                     ("X3c", "X3d"), ("S14c", "X4a"), ("X4a", "X4b"), ("X4a", "X4c"), ("X4a", "X4d"), ("S08", "X5a"), ("S08", "X5b"), ("S08", "X5e"), ("P1", "X7"), ("X7", "X7b"), ("X7b", "X7"), ("X8a", "X8b"), ("X8a", "X8c"),
                     ("X8a", "X8d"), ("X8e1", "X8e2"), ("X8a", "X8f"), ("X8a", "X8g"), ("P1", "X8h"), ("X8a", "X8i"), ("P01", "X9a"), ("X9a", "X9b"), ("X9a", "X9c"), ("P12", "X12a"), ("P12", "X12b"), ("P1", "X12c"), ("W4", "X10a"), ("W4", "X10b"), ("X10a", "X10b"),
                     // The Y saves (2026-12-23): hinges on frames (Y1), a curvature hinge's own moment factor (Y2), a link deleted, a term between two directions and a stiffness
                     // modifier (Y3), cables on a slope in every way (Y4), rotations held alone (Y5), the last winds (Y6), moving load results for a group (Y7), a seismic pattern deleted (Y8).
                     ("Y1p", "Y1a"), ("Y1a", "Y1b"), ("Y1a", "Y1c"), ("W14a2", "Y1d"), ("Y1d", "Y1e"), ("S14b", "Y2a"), ("S14b", "Y2b"), ("X4a", "Y3a"), ("S14c", "Y3b"), ("X4a", "Y3c"),
                     ("X9a", "Y4a"), ("X9a", "Y4b"), ("X9a", "Y4c"), ("X9a", "Y4d"), ("X9a", "Y4e"), ("X9a", "Y4e2"), ("X9a", "Y4f"), ("X9a", "Y4g"), ("P01", "Y5a"), ("P01", "Y5b"), ("P01", "Y5c"), ("P12", "Y6a"),
                     // A joint's added mass by weight, local axes, merge number, joint pattern values and panel zone (2026-12-23), each put on and taken off again.
                     ("Q1o", "Q1p"), ("Q1p", "Q1q"), ("Q1q", "Q1r"), ("Q1r", "Q1s"), ("Q1p", "Q1o"), ("Q1q", "Q1p"), ("Q1r", "Q1q"), ("Q1s", "Q1r"), ("Q3b", "Q3c"), ("Q3c", "Q3b"), ("Q3c", "Q4p"), ("Q4p", "Q3c"),
                     ("W4", "Y7a"), ("W4", "Y7b"), ("W4", "Y7c"), ("W4", "Y7d"), ("W4", "Y7e"), ("P1", "Y8a"), ("P1", "Y8b"), ("P1", "Y8c"),
                     // The C saves (2026-12-23), items 19 to 35 of the list of what the Engine refused. C1: NBCC95's Ds, China's, IRC 6's and a user's exposure width winds,
                     // temperatures, a history in the frequency domain, spectra in another system and rotating, a nonlinear case with no modal one, a hyperstatic case,
                     // MultiLane factors, combinations, limit states. C2: joints and objects in another system, advanced local axes and objects moved with them, links' axes and loads, hinges.
                     ("P01", "C1a"), ("P1", "C1b"), ("P1", "C1c"), ("P1", "C1d"), ("P1", "C1e"), ("P1", "C1f"), ("P01", "C1g"), ("P01", "C1h"), ("C1h", "C1i"), ("P01", "C1j"), ("S09b", "C1k"), ("P01", "C1l"), ("W5", "C1m"),
                     ("P23d", "C1n"), ("P01", "C1o"), ("C1o", "C1p"), ("C1o", "C1q"), ("P01", "C1r"), ("P01", "C2a"), ("S09b", "C2b"), ("P01", "C2c"), ("C2c", "C2d"), ("C2c", "C2e"), ("X4a", "C2f"), ("Y1p", "C2g"), ("Y1p", "C2i"),
                     // Frame strain, deformation and target force loads, one more in each save (Q1b to Q1d, 2026-12-23).
                     ("Q1a", "Q1b"), ("Q1b", "Q1c"), ("Q1c", "Q1d"),
                     // Diaphragms, one turned semi-rigid; loads on three frames, one frame deleted, one strain load taken off (Q4a to Q4e, 2026-12-23).
                     ("P01", "Q4a"), ("Q4a", "Q4b"), ("Q4b", "Q4c"), ("Q4c", "Q4d"), ("Q4d", "Q4e") })
        {
            if (!File.Exists(Path.Combine(folder, from + ".sdb"))) continue;
            yield return ($"sdb xsaves: {from} reads as SAP2000 exports it (CPM_SAP_SAVES26)", () => ReadsAsExported(folder, from));
            yield return ($"sdb xsaves: {onto} changed into {from} gives its rows and records (CPM_SAP_SAVES26)", () => BecomesThe(folder, onto, from));
        }
    }

    /// <summary>Every user hinge of a file taken off its frame and assigned again in the order SAP2000 generated them: the hinge properties and the
    /// frames' hinge records are the file's own.</summary>
    static void HingesAgain(string file)
    {
        var m = ProgramModel.Open(file);
        var root = m.Section(1);
        var edits = new SdbEdits(m);
        List<Value> Props() => root.Field("BR")!.Field("HingeProperties")!.Items!;
        string Name(int place) => Props()[place - 1].Field("Name")!.Text;
        var frames = root.Field("Frames")!.Items!;
        List<string> State() => [.. Props().Select(h => h.Field("Name")!.Text + " " + Convert.ToHexString(h.Items![^1].Bytes)), .. HingesOf(root).Select((a, i) => (a.Field("Hinges")?.Items ?? []).Any(h => BitConverter.ToInt32(h.Items![0].Bytes, 4) == 0) ? "deleted by SAP2000 itself" : frames[i].Field("Name")!.Text + " " + Bytes(a))];
        // A hinge given in the window has 6 and 0.3 where one given by table has 0 and 1 (P12 against NQ2f): neither is a choice of the user.
        foreach (var b in HingesOf(root).SelectMany(a => a.Field("Hinges")?.Items ?? []).Select(h => h.Items![0].Bytes)) { BitConverter.TryWriteBytes(b.AsSpan(8), 0); if (BitConverter.ToInt32(b, 36) != 2) BitConverter.TryWriteBytes(b.AsSpan(48), 1.0); }
        var was = State();
        var hinges = HingesOf(root).SelectMany((a, i) => (a.Field("Hinges")?.Items ?? []).Select(h => (h.Items![0].Bytes, At: SdbEdits.PlaceOf(h)))
            .Select(b => (Made: BitConverter.ToInt32(b.Bytes, 4), Frame: frames[i].Field("Name")!.Text, Hinge: Name(BitConverter.ToInt32(b.Bytes, 0)), b.At))).Where(x => x.Made > 0).OrderBy(x => x.Made).ToList();
        if (hinges.Count < 2) throw new Exception($"{hinges.Count} hinges in {file}");
        foreach (var f in hinges.Select(x => x.Frame).Distinct()) edits.ClearUserHinges(f);
        var wrong = new List<string>();
        foreach (var x in hinges)
            try { edits.AssignUserHinge(x.Frame, x.Hinge, x.At); } catch (Exception e) { wrong.Add(e.Message); }
        foreach (var b in HingesOf(root).SelectMany(a => a.Field("Hinges")?.Items ?? []).Select(h => h.Items![0].Bytes)) { BitConverter.TryWriteBytes(b.AsSpan(8), 0); if (BitConverter.ToInt32(b, 36) != 2) BitConverter.TryWriteBytes(b.AsSpan(48), 1.0); }
        var now = State();
        foreach (var (a, b) in was.Zip(now))
            if (a != b)
            {
                var at = a.Zip(b).TakeWhile(p => p.First == p.Second).Count();
                wrong.Add($"{a.Split(' ')[0][..Math.Min(12, a.Split(' ')[0].Length)]} {a.Length}/{b.Length} at {at}: {a[at..Math.Min(a.Length, at + 40)]} / {b[at..Math.Min(b.Length, at + 40)]}");
            }
        if (wrong.Count > 0 || was.Count != now.Count) throw new Exception(string.Join("\n", wrong));
    }

    /// <summary>A weld constraint on P01 is the record SAP2000 saved in Q3d, byte for byte (Ahmed 2026-12-23): UX, UZ and RZ in GLOBAL, tolerance 0.013.
    /// The bytes are compared, not the rows, as Q3d also holds joint panel zones.</summary>
    static void WeldAsSaved(string folder)
    {
        var mine = ProgramModel.Open(Path.Combine(folder, "P01.sdb"));
        new SdbEdits(mine).SetConstraint("Q-W", "Weld", "", "GLOBAL", [true, false, true, false, false, true], false, 0.013);
        byte[] Record(byte[] data)
        {
            var at = ((ReadOnlySpan<byte>)data).IndexOf("\u0003Q-W"u8);
            return at < 0 ? throw new Exception("no Q-W") : data[at..(at + 144)];
        }
        Equal("weld", Convert.ToHexString(Record(ProgramFile.Read(Path.Combine(folder, "Q3d.sdb")).Data)), Convert.ToHexString(Record(ProgramFile.Read(mine.Write()).Data)));
    }

    /// <summary>ASCE 7-22's and NBCC 2020's winds put on P12's patterns, against the record SAP2000's window saved (Y6b and Y6c, 2026-12-23): in those
    /// saves the other codes' Create All Cases became a pattern each, so only these two are compared.</summary>
    static void WindOfTheWindow(string folder, string save)
    {
        var (mine, sap) = (ProgramModel.Open(Path.Combine(folder, "P12.sdb")), ProgramModel.Open(Path.Combine(folder, save + ".sdb")));
        var rows = CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(Path.Combine(folder, save + ".sdb"))).Text);
        var e = new SdbEdits(mine);
        var bad = new List<string>();
        foreach (var (table, code) in new[] { ("AUTO WIND - ASCE 7-22", 36), ("AUTO WIND - NBCC 2020", 35) })
        {
            var r = rows[table].Single();
            e.SetAutoWindRow(r["LoadPat"], table, r);
            byte[][] Blocks(ProgramModel m) { var w = m.Section(1).Field("AutoWindLoads")!.Items!.Single(w => w.Items![0].Number == code); return [w.Items![2].Bytes, w.Items[3].Items![11].Bytes, w.Items[4].Items![4].Bytes]; }
            var (a, b) = (Blocks(mine), Blocks(sap));
            for (var k = 0; k < 3; k++)
                for (var n = 0; n < a[k].Length; n++)
                    // Not the record's own number (2 to 5), who made it (22) or the pressure SP 20 alone uses (572).
                    if (a[k][n] != b[k][n] && !(k == 0 && n is (>= 2 and < 6) or 22) && !(k == 1 && n is >= 572 and < 580)) bad.Add($"{table} {string.Join(" ", r.Select(x => x.Key + "=" + x.Value))}: block {k} byte {n}: {a[k][n]:X2}, not {b[k][n]:X2}");
        }
        if (bad.Count > 0) throw new Exception(string.Join("; ", bad.Take(12)));
    }

    /// <summary>FD04 (three foundations drawn: ISO3x2, Isolated Footing and STRIP3) with Combined Footing, which none has, deleted: each keeps its own,
    /// in the file read back too, and one that is used cannot go (Ahmed 2026-12-23).</summary>
    static void FoundationPropertyGoes(string folder)
    {
        var mine = ProgramModel.Open(Path.Combine(folder, "FD04.sdb"));
        static string Drawn(ProgramModel m)
        {
            var properties = m.Section(1).Field("BridgeMisc")!.Field("FoundationProperties")!.Items!;
            return string.Join(";", m.Section(1).Field("FoundationAssemblies")!.Items!.Select(a => a.Field("Name")!.Text + "=" + properties[(int)a.Field("Property")!.Number - 1].Field("Name")!.Text));
        }
        var before = Drawn(mine);
        Equal("drawn", "FNASM1=ISO3x2;FNASM2=Isolated Footing;FNASM3=STRIP3", before);
        var e = new SdbEdits(mine);
        e.DeleteFoundationProperty("Combined Footing");
        if (!e.Unproven.Any(x => x.Contains("Combined Footing", StringComparison.Ordinal))) throw new Exception("not named as not proven");
        var output = Path.Combine(Path.GetTempPath(), "cpm-fd-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
        try
        {
            File.WriteAllBytes(output, mine.Write());
            Equal("read back", before, Drawn(ProgramModel.Open(output)));
        }
        finally { File.Delete(output); }
        try { e.DeleteFoundationProperty("STRIP3"); } catch (Exception x) when (x.Message.Contains("FNASM3")) { return; }
        throw new Exception("STRIP3, which FNASM3 has, went");
    }

    /// <summary>X10a with a group before CPM-LG deleted: the lane and the moving load reactions still name CPM-LG, which cannot go itself.</summary>
    static void GroupBeforeAUsedOneGoes(string folder)
    {
        var mine = ProgramModel.Open(Path.Combine(folder, "X10a.sdb"));
        var e = new SdbEdits(mine);
        string Used()
        {
            var t = CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(mine.Section(1), mine.File.Program, mine.File.Version).Text);
            return string.Join(";", t["LANE DEFINITION DATA"].Select(r => r.GetValueOrDefault("LoadGroup"))) + "/" + t["BRIDGE RESPONSE"][0]["Reactions"];
        }
        var before = Used();
        if (!before.Contains("CPM-LG/CPM-LG")) throw new Exception(before);
        e.DeleteGroup(mine.Section(1).Field("Groups")!.Items![1].Field("Name")!.Text);
        Equal("groups", before, Used());
        try { e.DeleteGroup("CPM-LG"); } catch (InvalidOperationException) { return; } catch (Exception x) when (x.Message.Contains("CPM-LG")) { return; }
        throw new Exception("CPM-LG, which a lane and the reactions name, went");
    }

    /// <summary>Saves the model of <paramref name="from"/> (null: the file's own) over a copy of <paramref name="onto"/> as the Engine
    /// does, and wants the tables that start with <paramref name="tables"/> back as they were in it.</summary>
    /// <summary>Every auto seismic load of a save written anew from its own row of SAP2000's table: the same bytes.</summary>
    static void SeismicAgain(string folder, string save)
    {
        var tables = CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(Path.Combine(folder, save + ".sdb"))).Text);
        var over = tables.GetValueOrDefault("AUTO SEISMIC ECCENTRICITY OVERRIDES") ?? [];
        var loads = tables.Where(t => t.Key.StartsWith("AUTO SEISMIC - ", StringComparison.Ordinal)).SelectMany(t => t.Value.Select(r => (t.Key, Row: r))).ToList();
        var quakes = tables["LOAD PATTERN DEFINITIONS"].Count(r => r["DesignType"] == "Quake");
        if (loads.Count != quakes) throw new Exception($"{loads.Count} of {quakes} auto seismic loads read");
        Same(folder, save, save, e =>
        {
            foreach (var (table, row) in loads)
                e.SetAutoSeismicRow(row["LoadPat"], table, row, over.Where(o => o["LoadPat"] == row["LoadPat"]).Select(o => (o["Diaphragm"], double.Parse(o["Eccen"], System.Globalization.CultureInfo.InvariantCulture))).ToList());
        }, null);
        Console.WriteLine($"  {save}: {loads.Count} auto seismic loads, the same bytes");
    }

    /// <summary>The case, lane and vehicle rows read from a save are the ones in SAP2000's own export of it. Not read: AutoType, which is
    /// None in every save, and a direct history's modal damping, empty.</summary>
    static void AsExported(string folder, string save)
    {
        string[] left = ["AutoType", "GUID"];
        string Rows(string text) => string.Join("\n", CsiProMax.CsiTables.CsiTableText.Parse(text).Where(t => t.Key.StartsWith("CASE - ", StringComparison.Ordinal) || t.Key.StartsWith("LANE DEF", StringComparison.Ordinal)
                || t.Key.StartsWith("VEHICLES", StringComparison.Ordinal) || t.Key == "LOAD CASE DEFINITIONS")
            .SelectMany(t => t.Value.Select(r => t.Key + " " + string.Join(";", r.Where(x => !left.Contains(x.Key) && x.Value.Length > 0).OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + "=" + x.Value)))).Order(StringComparer.Ordinal));
        Equal("read", Rows(File.ReadAllText(Path.Combine(folder, save + ".$2k"))), Rows(SdbModel.S2k(ProgramFile.Read(Path.Combine(folder, save + ".sdb"))).Text));
    }

    static void Saved(string folder, string onto, string? from, params string[] tables) => Saved(folder, onto, from, [], tables);

    static void Saved(string folder, string onto, string? from, string[] without, params string[] tables)
    {
        var output = Path.Combine(Path.GetTempPath(), "cpm-s26-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
        try
        {
            File.Copy(Path.Combine(folder, onto + ".sdb"), output);
            string Rows(string sdb) => string.Join("\n", CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(sdb)).Text).Where(t => tables.Any(x => t.Key.StartsWith(x, StringComparison.Ordinal)))
                .SelectMany(t => t.Value.Where(r => !without.Contains(r.GetValueOrDefault("Case"))).Select(r => t.Key + " " + string.Join(";", r.Where(x => x.Key != "GUID").OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + "=" + x.Value)))).Order(StringComparer.Ordinal));
            var source = Path.Combine(folder, (from ?? onto) + ".sdb");
            if (without.Length > 0)
            {
                var less = ProgramModel.Open(source);
                foreach (var name in without) new SdbEdits(less).DeleteLoadCase(name);
                less.Write(source = output + ".from.sdb");
            }
            var want = Rows(source);
            if (want.Length == 0) throw new Exception("the save has none of the tables");
            var m = ProgramModelOpen.ReadItself(source)!.Model;
            var r = SdbSave.Save(output, m, output);
            if (r.Refused.Count > 0) throw new Exception("refused: " + string.Join("; ", r.Refused.Take(4)));
            Equal("saved", want, Rows(output));
        }
        finally { File.Delete(output); File.Delete(output + ".from.sdb"); }
    }

    static string XRows(IEnumerable<KeyValuePair<string, List<Dictionary<string, string>>>> tables, Func<string, string, bool>? without = null) => string.Join("\n", tables
        .SelectMany(t => t.Value.Select(r => t.Key + " " + string.Join(";", r.Where(x => x.Key != "GUID" && x.Value.Length > 0 && without?.Invoke(t.Key, x.Key) != true).OrderBy(x => x.Key, StringComparer.Ordinal)
            .Select(x => x.Key + "=" + (double.TryParse(x.Value, System.Globalization.CultureInfo.InvariantCulture, out var n) ? (n + 0.0).ToString("G10", System.Globalization.CultureInfo.InvariantCulture) : x.Value))))).Order(StringComparer.Ordinal));

    /// <summary>The tables the X saves change, read from the .sdb, are the rows of SAP2000's own export beside it.</summary>
    static void ReadsAsExported(string folder, string save)
    {
        string[] tables = ["JOINT RESTRAINT", "FRAME RELEASE", "FRAME CURVE", "HINGES DEF 02", "HINGES DEF 03", "HINGES DEF 04", "LINK PROPERTY", "CONNECTIVITY - LINK", "CONNECTIVITY - CABLE", "CONNECTIVITY - SOLID", "LINK PROPERTY ASSIGN", "CASE - STATIC 6", "CASE - STATIC 5",
            "AUTO SEISMIC", "AUTO WIND", "TENDON SECTION", "CABLE", "REBAR SIZES", "SOLID", "VEHICLES", "LANE DEF", "JOINT PATTERN DEF", "LOAD PATTERN", "GRID LINES", "LOAD CASE DEF", "COMBINATION"];
        if (save is ['C', '1' or '2', ..]) tables = [.. tables, "LINK LO", "FRAME LOCAL", "AREA LOCAL", "FRAME LOADS - TEMP", "CASE - FREQ", "CASE - RESP", "CASE - MOVING", "CASE - HYPER", "CASE - STATIC 1", "JOINT COORD", "FRAME HINGE", "AUTO COMB"];
        // What a reader needs no words for: how SAP2000's import assigns a hinge, a Mexican wind's fields its export leaves out, what
        // SAP2000 works out from a section's area, a cable's settings at nought, and a wind's row with nothing but its name (P12's own
        // export was made without its hinges).
        if (save.StartsWith("X12", StringComparison.Ordinal)) tables = [.. tables.Where(x => !x.StartsWith("HINGES", StringComparison.Ordinal))];
        // The C saves: an advanced object's angle row of 0, a hinge's overwrites at their defaults, the hinge kind the reader repeats in table 02
        // and a history's soil interaction not used.
        static bool Without(string table, string field) => field == "AssignHinge" || field == "HgeDistrTyp" && table.StartsWith("FRAME HINGE ASSIGNS 02", StringComparison.Ordinal) || field == "AutoType" || field == "InitialCond" && table == "LOAD CASE DEFINITIONS" || field is "Diameter" or "ModelOpt" or "PreType" or "Specify" && table is "TENDON SECTION DEFINITIONS" or "CABLE SECTION DEFINITIONS" || field == "DOFType" && table[..13] is "HINGES DEF 03" or "HINGES DEF 04" || table == "AUTO WIND - MEXICAN" && field is "Angle" or "WindwardCp" or "LeewardCp" or "MaxZ" or "MinZ";
        string Rows(string text) => string.Join("\n", XRows(CsiProMax.CsiTables.CsiTableText.Parse(text).Where(t => tables.Any(x => t.Key.StartsWith(x, StringComparison.Ordinal))), Without)
            .Split('\n').Where(x => !x.StartsWith("AUTO WIND EXPOSURE", StringComparison.Ordinal) || x.Contains(';'))
            .Where(x => !x.Contains("- TYPICAL Angle=0;") && !x.StartsWith("FRAME HINGE ASSIGNS 09", StringComparison.Ordinal)).Select(x => x.Replace("IncludeSSI=No;", ""))
            .Select(x => x.StartsWith("CABLE SHAPE", StringComparison.Ordinal) ? x.Replace("AddedWt=0;", "").Replace("ProjLoad=0;", "").Replace(";UseDefGeom=No", "").Replace(";UseFrames=No", "") : x).Order(StringComparer.Ordinal));
        Equal("read", Rows(File.ReadAllText(Path.Combine(folder, save + ".$2k"))), Rows(SdbModel.S2k(ProgramFile.Read(Path.Combine(folder, save + ".sdb"))).Text));
    }

    /// <summary>Saves every row of <paramref name="from"/> over a copy of <paramref name="onto"/> as the Engine does: no refusal, the same rows
    /// back in every table, and the same records but what SAP2000 writes by itself when it opens and saves a file.</summary>
    static void BecomesThe(string folder, string onto, string from)
    {
        var output = Path.Combine(Path.GetTempPath(), "cpm-s26-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
        try
        {
            Dictionary<string, List<Dictionary<string, string>>> Read(string sdb) => CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(sdb)).Text);
            var source = Path.Combine(folder, from + ".sdb");
            // SAP2000 gave P1's own coordinate system its three lines at nought when it opened the file: not the change.
            Dictionary<string, List<Dictionary<string, string>>> Lines(Dictionary<string, List<Dictionary<string, string>>> t) { if (onto == "Y1p" && t.TryGetValue("GRID LINES", out var lines)) lines.Clear(); if (onto == "P1") t["GRID LINES"].RemoveAll(x => x["CoordSys"] == "CPM-CS1"); return t; }
            var r = SdbSave.Save(Path.Combine(folder, onto + ".sdb"), Lines(Read(source)), output);
            if (!r.Written || r.Refused.Count > 0) throw new Exception("refused: " + string.Join("; ", r.Refused.Take(4)));
            // The Engine gives a new pattern its linear static case, as SAP2000's window does; a pattern made by table, as these were, has none.
            var made = Read(output)["LOAD CASE DEFINITIONS"].Select(x => x["Case"]).Except(Read(source)["LOAD CASE DEFINITIONS"].Select(x => x["Case"])).ToList();
            if (made.Count > 0)
            {
                var again = ProgramModel.Open(output);
                var e = new SdbEdits(again);
                foreach (var name in made) e.DeleteLoadCase(name);
                File.WriteAllBytes(output, again.Write());
            }
            // SAP2000's own catenary stops at 1e-7; and it drops the concrete overwrites of P1's curved frames when it opens the file.
            string Rows(string sdb) => XRows(Lines(Read(sdb)).Where(t => !(onto == "P1" && t.Key.StartsWith("OVERWRITES", StringComparison.Ordinal))), (t, f) => t == "CABLE SHAPE DATA" && (f is "SagMax" || from is "Y4c" or "Y4d" or "Y4e2" && f.StartsWith("UnDef", StringComparison.Ordinal)) || f.StartsWith("Tension", StringComparison.Ordinal));
            // C2g and C2i made their steel from SAP2000's own library, which gives it a grade and a note; the hinges are what they are for.
            static string Steel(string rows) => string.Join("\n", rows.Split('\n').Where(x => !(x.StartsWith("MATERIAL PROPERTIES", StringComparison.Ordinal) && x.Contains("Material=A992Fy50-1"))));
            Equal("saved", from is "C2g" or "C2i" ? Steel(Rows(source)) : Rows(source), from is "C2g" or "C2i" ? Steel(Rows(output)) : Rows(output));
            var found = new List<string>();
            Differ(ProgramModel.Open(output).Section(1), ProgramModel.Open(source).Section(1), "", found);
            // A pattern made by table goes last, one made in the window (and by the Engine) second, so every place after it differs: the auto
            // load's own record is what these are compared for; the rows above are all of it by name.
            if (made.Count > 0) found.RemoveAll(x => !x.StartsWith("/AutoWindLoads", StringComparison.Ordinal) && !x.StartsWith("/AutoSeismicLoads", StringComparison.Ordinal));
            // The number SAP2000 gives an auto load's record runs on with every save it makes, so it is not the change (C1a to C1g).
            found.RemoveAll(x => AutoLoadNumber().IsMatch(x));
            // A Chinese wind on no tower keeps a building depth it does not use (41 on P1).
            if (from is ['C', '1', _]) found.RemoveAll(x => x.EndsWith("/Exposure/11 bytes 333:0>128,334:0>68,335:0>64", StringComparison.Ordinal));
            // C2g and C2i: the library steel of the section, and what the frame's hinge keeps of a length no row gives (6 and 0.3 on P12, 0 and 1 here).
            if (from is "C2g" or "C2i") found.RemoveAll(x => x.StartsWith("/Materials/5/", StringComparison.Ordinal) || x.Contains("/Hinges/") && x.Contains(" bytes 8:6>0,48:51>0,"));
            // TQ5's temperatures were given tendons first: the same three, by the rows above, in another order.
            if (from is "TQ5") found.RemoveAll(x => x.StartsWith("/MaterialTemperatures/", StringComparison.Ordinal));
            // DIL0 and DIL2: what the form's OK writes besides the choice (an empty modal target, names of the two cases after it, and no 60 days
            // in the settings, which stay gone when the case goes back to accelerations).
            if (from is "DIL0" or "DIL2") found.RemoveAll(x => x.StartsWith("/LoadCases/6/TargetForce/", StringComparison.Ordinal) || x.Contains("/Name2 ", StringComparison.Ordinal) || from == "DIL0" && x.StartsWith("/LoadCases/6/NonlinearDisp/0/5 ", StringComparison.Ordinal));
            // P1 has an HL-93K of an older form, which SAP2000 made a general vehicle when it opened the file.
            if (onto == "P1") found.RemoveAll(x => x.StartsWith("/BridgeMisc/Vehicles/", StringComparison.Ordinal));
            if (found.Count > 0) throw new Exception($"records: {found.Count} differ: " + string.Join(" | ", found.Take(12)));
        }
        finally { File.Delete(output); }
    }

    /// <summary>What SAP2000 writes by itself when a file is opened and saved again, seen in saves that changed something else, and what it
    /// works out for itself: the middle of a diaphragm's joints (5 to 11 of a constraint).</summary>
    [System.Text.RegularExpressions.GeneratedRegex("^/(SaveLog|Windows|CoordSystems|DevelopedElevations)|Guid$|/HystereticDamping|/AdditionalFrequencies|/Comment$|/ConcreteOverwrites|^/Points/\\d+/21|^/Areas/\\d+/16|^/Frames/\\d+/(33|45|51|52|53)|^/Solids/\\d+/16|^/Links/\\d+/10|^/21/LinkProperties/\\d+/10/1|^/GeneralReferenceLines/\\d+/3|/ExposureHeight|/Curve/4$|^/Constraints/\\d+/(5|6|7|8|9|11)$")]
    private static partial System.Text.RegularExpressions.Regex ByItself();

    [System.Text.RegularExpressions.GeneratedRegex("^/Auto(Seismic|Wind)Loads/\\d+/2 bytes 2:\\d+>\\d+$")]
    private static partial System.Text.RegularExpressions.Regex AutoLoadNumber();

    /// <summary>The fields where two records differ. A hinge property's marks 2, 3 and 4 say only whether the window, a table or a copy made it;
    /// an auto wind's byte 22 whether a table did, 363 on is a TS wind's second speed, and 572 on SP 20's pressure, which a table leaves in its own units.</summary>
    static void Differ(Value a, Value b, string path, List<string> found)
    {
        if (ByItself().IsMatch(path) || Bytes(a) == Bytes(b)) return;
        if (a.Items is null || b.Items is null || a.Items.Count != b.Items.Count)
        {
            if (a.Kind == RecordLayouts.Kind.Double && b.Kind == RecordLayouts.Kind.Double && Math.Abs(a.Double - b.Double) < Math.Max(2e-6, 2e-7 * Math.Abs(b.Double))) return;
            // A cable's shape on a slope is worked out step by step: its two numbers agree to what SAP2000's own steps leave (Y4c, Y4d).
            if (a.Bytes is { Length: 49 } c && b.Bytes is { Length: 49 } d && path.StartsWith("/Frames/", StringComparison.Ordinal) && c.AsSpan(0, 33).SequenceEqual(d.AsSpan(0, 33))
                && new[] { 33, 41 }.All(k => BitConverter.ToDouble(c, k) is var u && BitConverter.ToDouble(d, k) is var v && Math.Abs(u - v) <= 2e-7 * Math.Abs(v))) return;
            if (a.Bytes is { Length: > 40 } x && b.Bytes is { } y && x.Length == y.Length) { if (string.Join(",", Enumerable.Range(0, x.Length).Where(i => x[i] != y[i] && !(path.StartsWith("/AutoWindLoads/", StringComparison.Ordinal) && (path.EndsWith("/2", StringComparison.Ordinal) ? i == 22 : i is >= 572 and < 580 or >= 363 and < 371)) && !(path.StartsWith("/BR/HingeProperties/", StringComparison.Ordinal) && x[i] is 2 or 3 or 4 && y[i] is 2 or 3 or 4)).Take(12).Select(i => $"{i}:{x[i]}>{y[i]}")) is { Length: > 0 } at) found.Add($"{path} bytes {at}"); return; }
            found.Add($"{path} {(a.Items is null ? $"{a.Text}{a.Number}/{a.Double} to {b.Text}{b.Number}/{b.Double} {Convert.ToHexString(a.Bytes ?? [])[..Math.Min(40, 2 * (a.Bytes?.Length ?? 0))]}" : $"{a.Items.Count} to {b.Items?.Count}")}");
            return;
        }
        for (var i = 0; i < a.Items.Count; i++) Differ(a.Items[i], b.Items[i], $"{path}/{a.Items[i].Name ?? i.ToString()}", found);
    }

    static void Equal(string what, string want, string have)
    {
        if (want == have) return;
        var (w, h) = (want.Split('\n'), have.Split('\n'));
        throw new Exception($"{what}: missing {string.Join(" | ", w.Except(h).Take(3))}; extra {string.Join(" | ", h.Except(w).Take(3))}");
    }

    static void Same(string folder, string before, string after, Action<SdbEdits> edit, Func<Value, bool, string>? guid, string? without = null, bool guids = false, bool tables = false)
    {
        var mine = ProgramModel.Open(Path.Combine(folder, before + ".sdb"));
        var sap = ProgramModel.Open(Path.Combine(folder, after + ".sdb")).Section(1);
        edit(new SdbEdits(mine));
        if (without is not null) foreach (var root in new[] { mine.Section(1), sap }) Take(root);
        if (tables) foreach (var root in new[] { mine.Section(1), sap }) 
        {
            foreach (var c in root.Field("LoadCases")!.Items!) AsImported(c);
            // SAP2000's own mark on every frame, not a setting: all 2837 frames have it in every save of that session (V1, V2, W5), 901 in the others.
            foreach (var f in root.Field("Frames")!.Items!) f.Items![33].Items![0].Number = 1;
        }
        void Take(Value v)
        {
            v.Items?.RemoveAll(x => x.Name is { } n && without.Split('|').Contains(n));
            foreach (var x in v.Items ?? []) if (x.Kind is RecordLayouts.Kind.Group or RecordLayouts.Kind.Present) Take(x);
        }
        string? mineGuid = guid?.Invoke(mine.Section(1), false), sapGuid = guid?.Invoke(sap, true);
        string a = Text(mine.Section(1)), b = Text(sap);
        if (guid is not null) a = a.Replace(mineGuid!, sapGuid!);
        // The program's GUIDs are its own.
        if (guids) (a, b) = (Guids().Replace(a, ""), Guids().Replace(b, ""));
        if (a == b) return;
        var at = Enumerable.Range(0, Math.Min(a.Length, b.Length)).FirstOrDefault(i => a[i] != b[i]);
        throw new Exception($"{after}: the Engine wrote {a.Length} bytes, SAP2000 {b.Length}; first difference at {at}: {Hex(a, at)} / {Hex(b, at)}, {Where(mine.Section(1), sap, "")}");
    }

    static List<Value> HingesOf(Value root) { var br = root.Field("BR")!; return (br.Field("FrameHinges") ?? br.Items!.Where(v => v.Kind == RecordLayouts.Kind.Present).Select(v => v.Field("FrameHinges")).First(v => v is not null))!.Items!; }

    /// <summary>A record's numbers to 13 digits, a zero with a minus as a zero.</summary>
    static string Numbers(Value v) => v.Items is null ? (Math.Round(v.Double, 13) + 0.0).ToString("G13", System.Globalization.CultureInfo.InvariantCulture) : string.Join(" ", v.Items.Select(Numbers));

    /// <summary>Every frame's lengths, vectors, axes and orientation are the save's.</summary>
    static void SameFrames(string save, Value a, Value b)
    {
        var (mine, sap) = (a.Field("Frames")!.Items!, b.Field("Frames")!.Items!);
        Equal($"{save}'s frames", sap.Count.ToString(), mine.Count.ToString());
        for (var i = 0; i < sap.Count; i++)
            foreach (var k in new[] { 18, 19, 35, 36, 37, 38, 51 }) if (Numbers(mine[i].Items![k]) is var x && Numbers(sap[i].Items![k]) is var y && x != y) throw new Exception($"{save}: frame {sap[i].Items![0].Text} field {k}: {x} is not {y}");
    }

    /// <summary>The tables read from a save are the ones SAP2000 exported beside it.</summary>
    static void SameTables(string folder, string save, params string[] tables)
    {
        string Rows(string text) => XRows(CsiProMax.CsiTables.CsiTableText.Parse(text).Where(t => tables.Any(x => t.Key.StartsWith(x, StringComparison.OrdinalIgnoreCase))));
        var want = Rows(File.ReadAllText(Path.Combine(folder, save + ".$2k")));
        if (want.Length == 0) throw new Exception($"{save}.$2k has none of the tables");
        Equal(save, want, Rows(SdbModel.S2k(ProgramFile.Read(Path.Combine(folder, save + ".sdb"))).Text));
    }

    /// <summary>The load cases of <paramref name="before"/> after an edit are those of <paramref name="after"/>, but the program's own GUIDs, the
    /// run state a file opened again gets, and SAP2000's empty lists of added frequencies. The functions are given: V5 added its own.</summary>
    static void SameCases(string folder, string before, string after, Action<SdbEdits> edit)
    {
        var mine = ProgramModel.Open(Path.Combine(folder, before + ".sdb"));
        var sap = ProgramModel.Open(Path.Combine(folder, after + ".sdb")).Section(1);
        mine.Section(1).Field("Functions")!.Items = sap.Field("Functions")!.Items;
        edit(new SdbEdits(mine));
        string Case(Value c)
        {
            AsImported(c);
            c.Field("Guid")!.Bytes = [];
            c.Items!.RemoveAll(x => x.Name == "AdditionalFrequencies");
            return Bytes(c);
        }
        List<Value> a = mine.Section(1).Field("LoadCases")!.Items!, b = sap.Field("LoadCases")!.Items!;
        if (a.Count != b.Count) throw new Exception($"{a.Count} cases, {after} has {b.Count}");
        for (var i = 0; i < a.Count; i++)
            if (Case(a[i]) is var x && Case(b[i]) is var y && x != y) throw new Exception($"{b[i].Field("Name")!.Text} is not {after}'s: {x.Length} / {y.Length} bytes, {Where(a[i], b[i], "")} at {Enumerable.Range(0, Math.Min(x.Length, y.Length)).FirstOrDefault(k => x[k] != y[k])}");
    }

    /// <summary>The place in the records where two files first differ.</summary>
    static string? Where(Value a, Value b, string path)
    {
        if (a.Items is null || b.Items is null || a.Items.Count != b.Items.Count) return Bytes(a) == Bytes(b) || a.Name is "Guid" ? null : $"{path} ({a.Items?.Count} / {b.Items?.Count})";
        for (var i = 0; i < a.Items.Count; i++) if (Where(a.Items[i], b.Items[i], $"{path}/{a.Items[i].Name ?? i.ToString()}") is { } at) return at;
        return null;
    }

    /// <summary>A table import writes four ones at the end of each load entry and the run state "not run", which the API leaves
    /// empty (v063, V1): emptied, so a case set by table and one set by the API are the same.</summary>
    static void AsImported(Value loadCase)
    {
        foreach (var l in loadCase.Field("Loads")!.Items ?? []) Array.Clear(l.Items![8].Bytes, 33, 16);
        Array.Clear(loadCase.Field("HystereticDamping")!.Items![0].Bytes, 71, 2);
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

    static string Hex(string s, int at) => Convert.ToHexString(System.Text.Encoding.Latin1.GetBytes(s.Substring(Math.Max(0, at - 12), Math.Min(36, s.Length - Math.Max(0, at - 12)))));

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
