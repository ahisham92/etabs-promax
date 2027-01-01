using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.CsiTables;
using CsiProMax.Model;
using CsiProMax.S2k;

/// <summary>
/// SAP2000's files and windows the Engine did not have (Ahmed 2026-12-23): Export > AutoCAD .dxf File, Capture Enhanced
/// Metafile, Capture Picture, Print Tables of a selection, and Pipes and Plates added to a model. Built from SAP2000 26.3's
/// own help and its other saves, so what is not proven is in docs/NOT-PROVEN.md.
/// </summary>
static class SapFilesWindowsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static JsonObject Run(IEnumerable<Tool> tools, string name, OfflineEtabs link, object args) =>
        (JsonObject)tools.Single(x => x.Name == name).Invoke(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, link);

    /// <summary>A joint, a frame, an area, a solid and a link that are all named 1, an area of six corners that turns
    /// inwards, and two load patterns.</summary>
    internal const string Small = """
        TABLE:  "PROGRAM CONTROL"
           ProgramName=SAP2000   Version=26.3.0   CurrUnits="KN, m, C"

        TABLE:  "MATERIAL PROPERTIES 01 - GENERAL"
           Material=C40   Type=Concrete   SymType=Isotropic   TempDepend=No

        TABLE:  "MATERIAL PROPERTIES 02 - BASIC MECHANICAL PROPERTIES"
           Material=C40   UnitWeight=25   UnitMass=2.549   E1=30000000   G12=12500000   U12=0.2   A1=0.00001

        TABLE:  "FRAME SECTION PROPERTIES 01 - GENERAL"
           SectionName=B40x60   Material=C40   Shape=Rectangular   t3=0.6   t2=0.4   Area=0.24   TorsConst=0.0075125   I33=0.0072   I22=0.0032   AS2=0.2   AS3=0.2

        TABLE:  "AREA SECTION PROPERTIES"
           Section=S20   Material=C40   MatAngle=0   AreaType=Shell   Type=Shell-Thin   DrillDOF=Yes   Thickness=0.2   BendThick=0.2

        TABLE:  "LOAD PATTERN DEFINITIONS"
           LoadPat=DEAD   DesignType=Dead   SelfWtMult=1
           LoadPat=LIVE   DesignType=Live   SelfWtMult=0

        TABLE:  "JOINT COORDINATES"
           Joint=1   CoordSys=GLOBAL   CoordType=Cartesian   XorR=0   Y=0   Z=0
           Joint=2   CoordSys=GLOBAL   CoordType=Cartesian   XorR=2   Y=0   Z=0
           Joint=3   CoordSys=GLOBAL   CoordType=Cartesian   XorR=0   Y=2   Z=0
           Joint=4   CoordSys=GLOBAL   CoordType=Cartesian   XorR=2   Y=2   Z=0
           Joint=5   CoordSys=GLOBAL   CoordType=Cartesian   XorR=0   Y=0   Z=2
           Joint=6   CoordSys=GLOBAL   CoordType=Cartesian   XorR=2   Y=0   Z=2
           Joint=7   CoordSys=GLOBAL   CoordType=Cartesian   XorR=0   Y=2   Z=2
           Joint=8   CoordSys=GLOBAL   CoordType=Cartesian   XorR=2   Y=2   Z=2
           Joint=9   CoordSys=GLOBAL   CoordType=Cartesian   XorR=1   Y=1   Z=0
           Joint=10   CoordSys=GLOBAL   CoordType=Cartesian   XorR=1   Y=2   Z=0

        TABLE:  "CONNECTIVITY - FRAME"
           Frame=1   JointI=1   JointJ=2   IsCurved=No
           Frame=2   JointI=5   JointJ=6   IsCurved=No

        TABLE:  "FRAME SECTION ASSIGNMENTS"
           Frame=1   AutoSelect=N.A.   AnalSect=B40x60   MatProp=Default
           Frame=2   AutoSelect=N.A.   AnalSect=B40x60   MatProp=Default

        TABLE:  "FRAME LOADS - DISTRIBUTED"
           Frame=1   LoadPat=DEAD   CoordSys=GLOBAL   Type=Force   Dir=Gravity   DistType=RelDist   RelDistA=0   RelDistB=1   AbsDistA=0   AbsDistB=2   FOverLA=5   FOverLB=5
           Frame=2   LoadPat=LIVE   CoordSys=GLOBAL   Type=Force   Dir=Gravity   DistType=RelDist   RelDistA=0   RelDistB=1   AbsDistA=0   AbsDistB=2   FOverLA=7   FOverLB=7

        TABLE:  "CONNECTIVITY - AREA"
           Area=1   NumJoints=5   Joint1=1   Joint2=2   Joint3=4   Joint4=9   Joint5=3

        TABLE:  "AREA SECTION ASSIGNMENTS"
           Area=1   Section=S20   MatProp=Default

        TABLE:  "SOLID PROPERTY DEFINITIONS"
           SolidProp=SOLID1   Material=C40   MatAngleA=0   MatAngleB=0   MatAngleC=0   InComp=Yes

        TABLE:  "CONNECTIVITY - SOLID"
           Solid=1   Joint1=1   Joint2=2   Joint3=3   Joint4=4   Joint5=5   Joint6=6   Joint7=7   Joint8=8

        TABLE:  "SOLID PROPERTY ASSIGNMENTS"
           Solid=1   SolidProp=SOLID1   MatTemp=Default

        END TABLE DATA
        """;

    static OfflineEtabs Link() { var m = S2kReader.Read(Small, "small").Model; m.Target = "sap2000"; return new OfflineEtabs(m); }

    /// <summary>The drawing's entities: each one's codes in order.</summary>
    static List<List<(int Code, string Value)>> Entities(string dxf)
    {
        var lines = dxf.Split("\r\n");
        var made = new List<List<(int, string)>>(); var on = false;
        for (var i = 0; i + 1 < lines.Length; i += 2)
        {
            var (code, value) = (int.Parse(lines[i], CultureInfo.InvariantCulture), lines[i + 1]);
            if (code == 2 && value == "ENTITIES") { on = true; continue; }
            if (!on) continue;
            if (code == 0) { if (value == "ENDSEC") break; made.Add([]); }
            made[^1].Add((code, value));
        }
        return made;
    }

    static double V(List<(int Code, string Value)> e, int code) => double.Parse(e.First(x => x.Code == code).Value, CultureInfo.InvariantCulture);
    static string Of(List<(int Code, string Value)> e, int code) => e.First(x => x.Code == code).Value;

    public static IEnumerable<(string, Action)> All()
    {
        // File > Export writes SAP2000's own tables, which its Import reads, and the Engine's Import reads them too (2026-12-31).
        foreach (var ext in new[] { ".mdb", ".s2k", ".xlsx" })
            yield return ($"sap2000 files and windows: the tables exported to {ext} have SAP2000's names, and come back as a new model and onto an empty one", () =>
            {
                var folder = Directory.CreateTempSubdirectory("cpm-own");
                try
                {
                    var (link, path) = (Link(), Path.Combine(folder.FullName, "own" + ext));
                    if (ext == ".xlsx") Run(TableTools.All, "export_tables_excel", link, new { name = "own", folder = folder.FullName, format = "model", own = true });
                    else Run(FileMenuTools.All, "export_tables_file", link, new { path, format = ext == ".mdb" ? "access" : "s2k", own = true });
                    var names = FileImportTools.Read(path).Select(t => t.Name.ToUpperInvariant()).ToList();
                    Check(names.Contains("CONNECTIVITY - FRAME") && names.Contains("JOINT COORDINATES") && !names.Contains("FRAME OBJECT CONNECTIVITY"), string.Join(", ", names));
                    static string Said(CsiProMax.Model.StructuralModel m) => $"{m.Points.Count} joints, {m.Lines.Count} frames, {m.Areas.Count} areas, {m.Units.Force} {m.Units.Length}";
                    foreach (var mode in new[] { "new", "add" })
                    {
                        var other = new OfflineEtabs(S2kReader.Read("TABLE:  \"PROGRAM CONTROL\"\n   ProgramName=SAP2000   CurrUnits=\"" + $"{link.Model.Units.Force}, {link.Model.Units.Length}, C" + "\"\n", "empty").Model);
                        Run(FileImportTools.All, "import_tables_file", other, new { path, mode });
                        Check(Said(other.Model) == Said(link.Model), $"{mode}: {Said(other.Model)}, not {Said(link.Model)}");
                        static string Sections(CsiProMax.Model.StructuralModel m) => string.Join(";", CsiTableText.Parse(S2kWriter.Write(m).Text).GetValueOrDefault("FRAME SECTION ASSIGNMENTS")?.Select(r => r["Frame"] + "=" + r["AnalSect"]) ?? []);
                        Check(Sections(other.Model) == Sections(link.Model), $"{mode}: the sections {Sections(other.Model)}, not {Sections(link.Model)}");
                    }
                    // Onto itself, 10 to the side: twice the objects under new names, on the same sections; and with the same place used, nothing is added.
                    var twice = Link();
                    Run(FileImportTools.All, "import_tables_file", twice, new { path, mode = "add", options = new { dx = 10 } });
                    Check(twice.Model.Points.Count == 2 * link.Model.Points.Count && twice.Model.Lines.Count == 2 * link.Model.Lines.Count && twice.Model.Areas.Count == 2 * link.Model.Areas.Count, "beside itself: " + Said(twice.Model));
                    var once = Link();
                    Run(FileImportTools.All, "import_tables_file", once, new { path, mode = "add", options = new { joints_same_location = "merge", objects_same_location = "ignore" } });
                    Check(Said(once.Model) == Said(link.Model), "onto itself: " + Said(once.Model));
                }
                finally { folder.Delete(true); }
            });

        yield return ("sap2000 files and windows: Interactive Database puts an edited table into the model and leaves the rest as it was", () =>
        {
            var link = Link();
            link.Model.LoadPatterns.First(x => x.Name == "DEAD").SelfWeight = 1.0 / 3; // more decimals than a table shows: must not be rounded by an edit elsewhere
            var was = JsonNode.Parse(ModelFile.ToJson(link.Model))!;
            var own = TableTools.EditTables(link.Model);
            void Send(params ModelTable[] tables) => Run(FileImportTools.All, "import_tables_file", link, new { mode = "edit", file_name = "Interactive Database Editing.txt", data = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(FileMenuTools.Text("t", tables))) });
            foreach (var t in own) Send(t);
            Check(JsonNode.DeepEquals(was, JsonNode.Parse(ModelFile.ToJson(link.Model))), "sending each table back as it is changed the model");
            List<Dictionary<string, string>> Now(string table) => CsiTableText.Parse(S2kWriter.Write(link.Model).Text)[table];
            // A definition: the live load's self weight, and nothing else.
            var pats = own.First(t => t.Name == "Load Pattern Definitions");
            Send(pats with { Rows = pats.Rows.Select(r => r.Select((v, i) => r[0] == "LIVE" && pats.Fields[i] == "SelfWtMult" ? "0.5" : v).ToList()).ToList() });
            Check(link.Model.LoadPatterns.First(x => x.Name == "LIVE").SelfWeight == 0.5 && link.Model.LoadPatterns.First(x => x.Name == "DEAD").SelfWeight == 1.0 / 3, "the load pattern alone was not changed");
            // A joint moved: its frame, area and solid follow, all names stay.
            var joints = own.First(t => t.Name == "Joint Coordinates");
            Send(joints with { Rows = joints.Rows.Select(r => r.Select((v, i) => r[0] == "6" && joints.Fields[i] == "XorR" ? "2.5" : v).ToList()).ToList() });
            Check(Now("JOINT COORDINATES").Count == 10 && double.Parse(Now("JOINT COORDINATES").First(r => r["Joint"] == "6")["XorR"], CultureInfo.InvariantCulture) == 2.5, "joint 6 did not move");
            Check(Now("CONNECTIVITY - FRAME").First(r => r["Frame"] == "2") is var f2 && f2["JointI"] == "5" && f2["JointJ"] == "6" && link.Model.LoadPatterns.First(x => x.Name == "LIVE").SelfWeight == 0.5, "frame 2 left its joints");
            // A frame's row deleted: the frame goes with its load, the joints stay.
            var frames = own.First(t => t.Name == "Connectivity - Frame");
            Send(frames with { Rows = frames.Rows.Where(r => r[0] != "1").ToList() });
            var (left, loads) = (string.Join(",", Now("CONNECTIVITY - FRAME").Select(r => r["Frame"])), string.Join(",", Now("FRAME LOADS - DISTRIBUTED").Select(r => r["Frame"])));
            Check(left == "2" && loads == "2" && Now("JOINT COORDINATES").Count == 10, $"frame 1 did not go alone: frames {left}, loads on {loads}, {Now("JOINT COORDINATES").Count} joints");
            // A joint an object stands on is not deleted under it.
            try { Send(joints with { Rows = joints.Rows.Where(r => r[0] != "6").ToList() }); Check(false, "joint 6 went from under frame 2"); }
            catch (Exception ex) when ((ex.InnerException ?? ex).Message.Contains("which the model does not have")) { }
            Check(Now("JOINT COORDINATES").Count == 10, "a refused edit changed the model");
        });

        // CPM_SAP_IDB: a folder of SAP2000's own .$2k or .sdb files. Every table sent back as it is leaves the model as it was,
        // and a changed self weight changes that alone.
        if (Environment.GetEnvironmentVariable("CPM_SAP_IDB") is { Length: > 0 } real)
            foreach (var file in Directory.GetFiles(real).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".$2k" or ".s2k" or ".sdb").Order())
                yield return ($"sap2000 files and windows: Interactive Database on {Path.GetFileName(file)}", () =>
                {
                    var sdb = Path.GetExtension(file).Equals(".sdb", StringComparison.OrdinalIgnoreCase); var m = sdb ? CsiProMax.ProgramFiles.SdbSave.Open(file) : S2kReader.Read(File.ReadAllText(file), "real").Model; m.Target = "sap2000"; var link = new OfflineEtabs(m);
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    void Send(ModelTable[] tables) => Run(FileImportTools.All, "import_tables_file", link, new { mode = "edit", file_name = "t.txt", data = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(FileMenuTools.Text("t", tables))) });
                    var (was, text, own) = (ModelFile.ToJson(link.Model), S2kWriter.Write(link.Model).Text, TableTools.EditTables(link.Model));
                    Send(own.ToArray());
                    Check(ModelFile.ToJson(link.Model) == was, "the tables sent back as they are changed the model");
                    var once = clock.ElapsedMilliseconds;
                    var pats = own.First(t => t.Name == "Load Pattern Definitions"); var at = pats.Fields.IndexOf("SelfWtMult");
                    Send([pats with { Rows = pats.Rows.Select((r, n) => r.Select((v, i) => n == 0 && i == at ? "0.25" : v).ToList()).ToList() }]);
                    static HashSet<string> Lines(string t) => t.Split('\n').Select(x => x.Trim()).Where(x => !x.StartsWith("File ")).ToHashSet();
                    var (a, b) = (Lines(text), Lines(S2kWriter.Write(link.Model).Text));
                    Check(b.Except(a).Count() <= 1 && a.Except(b).Count() <= 1, string.Join(" | ", b.Except(a).Take(4)));
                    var frames = own.FirstOrDefault(t => t.Name == "Connectivity - Frame"); var had = link.Model.Lines.Count;
                    var before = b;
                    if (frames is not null)
                    {
                        Send([frames with { Rows = frames.Rows.Skip(1).ToList() }]);
                        var now = Lines(S2kWriter.Write(link.Model).Text);
                        Check(now.Except(before).Count() == 0, $"deleting frame {frames.Rows[0][0]} changed: " + string.Join(" | ", now.Except(before).Take(4)));
                    }
                    if (sdb)
                    {
                        var output = Path.Combine(Path.GetTempPath(), "cpm-idb.sdb");
                        try
                        {
                            var r = CsiProMax.ProgramFiles.SdbSave.Save(file, link.Model, output);
                            Check(r.Written, "not saved: " + string.Join("; ", r.Refused.Take(5)));
                            var saved = CsiProMax.ProgramFiles.SdbSave.Open(output);
                            Check(saved.LoadPatterns.Any(x => x.SelfWeight == 0.25) && saved.Lines.Count == link.Model.Lines.Count, "the edits are not in the .sdb");
                        }
                        finally { File.Delete(output); }
                    }
                    Console.WriteLine($"      {link.Model.Lines.Count} frames, all tables back in {once} ms");
                });
        // CPM_SAFE_IDB: a folder of SAFE's own .f2k files, the same way.
        if (Environment.GetEnvironmentVariable("CPM_SAFE_IDB") is { Length: > 0 } slabs)
            foreach (var file in Directory.GetFiles(slabs, "*.f2k").Order())
                yield return ($"sap2000 files and windows: Interactive Database in SAFE on {Path.GetFileName(file)}", () =>
                {
                    var m = CsiProMax.F2k.F2kReader.Read(File.ReadAllText(file), "real").Model; m.Target = "safe"; var link = new OfflineEtabs(m);
                    static HashSet<string> Lines(StructuralModel x) => CsiProMax.F2k.F2kWriter.Write(x).Text.Split('\n').Select(l => l.Trim()).Where(l => !l.StartsWith("File ")).ToHashSet();
                    var was = Lines(link.Model); var said = new List<string>();
                    var tables = ModelTables.Export(link.Model, []).Where(t => t.Rows.Count > 0).ToList();
                    foreach (var t in tables)
                    {
                        link.Restore(ModelFile.FromJson(ModelFile.ToJson(m)), "");
                        try { Run(FileImportTools.All, "import_tables_file", link, new { mode = "edit", file_name = "t.txt", data = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(FileMenuTools.Text("t", [t]))) }); }
                        catch (Exception ex) { said.Add($"{t.Name}: {(ex.InnerException ?? ex).Message}"); continue; }
                        var now = Lines(link.Model);
                        if (!now.SetEquals(was)) said.Add($"{t.Name}: {string.Join(" | ", now.Except(was).Take(2))} FOR {string.Join(" | ", was.Except(now).Take(2))}");
                    }
                    Check(said.Count == 0, $"{said.Count} of {tables.Count} tables: " + string.Join("\n      ", said));
                });

        yield return ("sap2000 files and windows: the .dxf has joints as points, frames as lines, shells as 3D faces and solids as polygon meshes, each on its layer, in SAP2000's order", () =>
        {
            var made = SapDxf.Write(Link().Model);
            var e = Entities(made.Text);
            int N(string kind) => e.Count(x => x[0].Value == kind);
            Check(made.Written["Joint"] == 10 && N("POINT") == 10 && e.Where(x => x[0].Value == "POINT").All(x => Of(x, 8) == "JOINTS"), "ten points on JOINTS");
            var line = e.First(x => x[0].Value == "LINE");
            Check(N("LINE") == 2 && Of(line, 8) == "FRAMES" && V(line, 10) == 0 && V(line, 11) == 2, "frame 1 from joint 1 to joint 2 on FRAMES");
            // The area turns inwards at joint 9: its faces cover it once and nothing outside it.
            var faces = e.Where(x => x[0].Value == "3DFACE").ToList();
            var cover = faces.Sum(f =>
            {
                var p = Enumerable.Range(0, 4).Select(i => (X: V(f, 10 + i), Y: V(f, 20 + i))).ToList();
                return Math.Abs(Enumerable.Range(0, 4).Sum(k => p[k].X * p[(k + 1) % 4].Y - p[(k + 1) % 4].X * p[k].Y) / 2);
            });
            Check(faces.Count == 3 && Math.Abs(cover - 3) < 1e-9 && Of(faces[0], 8) == "SHELLS", $"three faces of 3 m2 on SHELLS ({faces.Count}, {cover})");
            var mesh = e.Single(x => x[0].Value == "POLYLINE");
            Check(Of(mesh, 70) == "16" && Of(mesh, 71) == "6" && Of(mesh, 72) == "3" && N("VERTEX") == 18 && N("SEQEND") == 1 && Of(mesh, 8) == "SOLIDS", "the solid is a 6 by 3 mesh on SOLIDS (SF1.DXF)");
            Check(string.Join(" ", e.Select(x => x[0].Value).Distinct()) == "3DFACE LINE POINT POLYLINE VERTEX SEQEND", "shells, frames, joints, solids");
            Check(N("TEXT") == 0, "a 3D drawing has no text");
        });

        // T10-0.DXF (2026-12-31): SAP2000 cuts a shell of six corners across at each corner's level, from the top down.
        yield return ("sap2000 files and windows: the .dxf cuts a shell of six corners into SAP2000's own bands, from the top down", () =>
        {
            var text = $"""
                TABLE:  "PROGRAM CONTROL"
                   ProgramName=SAP2000   Version=26.3.0   CurrUnits="KN, m, C"
                TABLE:  "JOINT COORDINATES"
                {string.Join("\n", new[] { (42, 0), (44, 0), (45, 2), (44, 4), (42, 4), (41, 2) }.Select((c, i) => $"   Joint={i + 1}   CoordSys=GLOBAL   CoordType=Cartesian   XorR={c.Item1}   Y={c.Item2}   Z=0"))}
                TABLE:  "CONNECTIVITY - AREA"
                   Area=1   NumJoints=6   Joint1=1   Joint2=2   Joint3=3   Joint4=4
                   Area=1   Joint1=5   Joint2=6
                END TABLE DATA
                """;
            var faces = Entities(SapDxf.Write(S2kReader.Read(text, "six").Model).Text).Where(x => x[0].Value == "3DFACE").Select(f => string.Join(" ", Enumerable.Range(0, 4).Select(i => $"{V(f, 10 + i)},{V(f, 20 + i)}"))).ToList();
            Check(faces.SequenceEqual(["41,2 42,4 44,4 45,2", "42,0 41,2 45,2 44,0"]), string.Join(" | ", faces));
        });
        // An outline that turns inwards: SAP2000 cuts it in the same bands, with faces beside each other where it is in two (C1.dxf, 2026-12-31).
        yield return ("sap2000 files and windows: a shell that turns inwards is cut in SAP2000's own bands", () =>
        {
            foreach (var (corners, says) in new ((double, double)[], string[])[]
            {
                ([(50, 0), (56, 0), (56, 2), (53, 2), (53, 6), (50, 6), (47, 3)], ["47,3 50,6 53,6 53,3", "48,2 47,3 53,3 53,2", "50,0 48,2 56,2 56,0"]),
                ([(60, 0), (66, 0), (66, 6), (63, 2), (60, 6)], ["60,2 60,6 60,6 63,2", "63,2 66,6 66,6 66,2", "60,0 60,2 66,2 66,0"]),
            })
            {
                var text = "TABLE:  \"PROGRAM CONTROL\"\n   ProgramName=SAP2000   Version=26.3.0   CurrUnits=\"KN, m, C\"\nTABLE:  \"JOINT COORDINATES\"\n"
                    + string.Join("\n", corners.Select((c, i) => $"   Joint={i + 1}   CoordSys=GLOBAL   CoordType=Cartesian   XorR={c.Item1}   Y={c.Item2}   Z=0"))
                    + "\nTABLE:  \"CONNECTIVITY - AREA\"\n" + string.Join("\n", Enumerable.Range(0, corners.Length).Chunk(4).Select(k => "   Area=1" + string.Concat(k.Select((c, i) => $"   Joint{i + 1}={c + 1}")))) + "\nEND TABLE DATA\n";
                var faces = Entities(SapDxf.Write(S2kReader.Read(text, "inward").Model).Text).Where(x => x[0].Value == "3DFACE").Select(f => string.Join(" ", Enumerable.Range(0, 4).Select(i => $"{V(f, 10 + i)},{V(f, 20 + i)}"))).ToList();
                Check(faces.SequenceEqual(says), string.Join(" | ", faces));
            }
        });

        yield return ("sap2000 files and windows: the .dxf keeps to the layers, the selection and the 2D view given", () =>
        {
            var folder = Directory.CreateTempSubdirectory("cpm-sapdxf");
            try
            {
                var path = Path.Combine(folder.FullName, "a.dxf");
                var link = Link();
                var r = Run(FileMenuTools.All, "export_tables_file", link, new { path, format = "dxf", layers = new { Joint = "NONE", Frame = "STEEL" }, selection = new { Joint = new[] { "2" }, Frame = new[] { "1" } } });
                var e = Entities(File.ReadAllText(path));
                Check(e.Count == 1 && e[0][0].Value == "LINE" && Of(e[0], 8) == "STEEL" && (int)r["written"]!["Frame"]! == 1, $"only frame 1, on STEEL ({e.Count})");
                // The plan at Z 2, with the frames' labels shown: frame 2 at its level (11-plan.dxf of 2026-12-31), its label, the four joints there.
                Run(FileMenuTools.All, "export_tables_file", link, new { path, format = "dxf", view = new { at = new[] { 0, 0, 2 }, right = new[] { 0, 1, 0 }, up = new[] { -1, 0, 0 }, near = 0.001, labels = new[] { "Frame" } } });
                e = Entities(File.ReadAllText(path));
                var line = e.Single(x => x[0].Value == "LINE"); var text = e.Single(x => x[0].Value == "TEXT");
                Check(e.Count(x => x[0].Value == "POINT") == 4 && V(line, 11) == 2 && V(line, 30) == 2 && Of(text, 1) == "2" && Of(text, 8) == "TEXT" && V(text, 10) == 1, "the plan is drawn at its level, with its label");
                foreach (var (bad, says) in new (object, string)[] { (new { path, format = "dxf", layers = new { Joint = "A", Frame = "A" } }, "one object type only"), (new { path, format = "dxf", selection = new { Frame = new[] { "77" } } }, "nothing to draw") })
                {
                    string? why = null; try { Run(FileMenuTools.All, "export_tables_file", link, bad); } catch (ToolInputException x) { why = x.Message; }
                    Check(why?.Contains(says) == true, $"refused: {says} ({why})");
                }
            }
            finally { folder.Delete(true); }
        });

        // Ahmed's own saves stay out of the repository: the solids of NP2 drawn from its .sdb.
        var save = Path.Combine(Environment.GetEnvironmentVariable("CPM_SAP_SAVES26") ?? "", "NP2.sdb");
        if (File.Exists(save)) yield return ("sap2000 files and windows: the solids and links of NP2.sdb are drawn (CPM_SAP_SAVES26)", () =>
        {
            var made = SapDxf.Write(CsiProMax.ProgramFiles.SdbModel.Read(CsiProMax.ProgramFiles.ProgramFile.Read(save)));
            Check(made.Written.GetValueOrDefault("Solid") > 0 && made.Written.GetValueOrDefault("Link") > 0 && made.Written.GetValueOrDefault("Frame") > 0, string.Join(", ", made.Written));
        });

        yield return ("sap2000 files and windows: an area SAP2000 writes in two rows (five joints) keeps its fifth corner, and goes whole", () =>
        {
            var text = Small.Replace("Area=1   NumJoints=5   Joint1=1   Joint2=2   Joint3=4   Joint4=9   Joint5=3", "Area=1   Joint1=1   Joint2=2   Joint3=4   Joint4=9\n           Area=1   Joint1=3", StringComparison.Ordinal);
            var m = S2kReader.Read(text, "two rows").Model;
            Check(m.Areas.Single().PointNames.Count == 5, $"{m.Areas.Single().PointNames.Count} corners");
            Check(CsiTableText.Parse(S2kWriter.Write(m).Text)["CONNECTIVITY - AREA"].Count == 2, "an untouched area goes out as the file had it");
            CsiProMax.ProgramFiles.BlankFiles.NoObjects(m);
            Check(!CsiTableText.Parse(S2kWriter.Write(m).Text).ContainsKey("CONNECTIVITY - AREA"), "a row of the deleted area stayed");
        });

        // SAP2000 26.3's own files of one model (SF1, 2026-12-23), kept out of the repository as they are Ahmed's.
        var saves26 = Environment.GetEnvironmentVariable("CPM_SAP_SAVES26") ?? "";
        if (File.Exists(Path.Combine(saves26, "SF1.DXF"))) yield return ("sap2000 files and windows: SF1's .dxf and SASSI file are SAP2000's own, and its .sdbi is its .sdb (CPM_SAP_SAVES26)", () =>
        {
            StructuralModel Sdb(string name) => CsiProMax.ProgramFiles.SdbSave.Open(Path.Combine(saves26, name));
            string Said(string dxf) => string.Join("\n", Entities(dxf).Select(e => string.Join(" ", e.Where(c => c.Code is not (5 or 100)).Select(c => c.Code + "=" + (c.Code is >= 10 and < 40 ? double.Parse(c.Value, CultureInfo.InvariantCulture).ToString("R", CultureInfo.InvariantCulture) : c.Value.Trim())))));
            var (theirs, ours) = (Said(File.ReadAllText(Path.Combine(saves26, "SF1.DXF"))), Said(SapDxf.Write(Sdb("SF1.sdb")).Text));
            Check(theirs == ours, "the drawing differs:\n" + ours);
            Check(SassiHouse.Write(Sdb("SF1d.sdb")).Text == File.ReadAllText(Path.Combine(saves26, "SF1d House.txt")), "the SASSI file differs");
            Check(CsiProMax.ProgramFiles.SdbSave.Differences(CsiProMax.ProgramFiles.SdbSave.Tables(Sdb("SF1.sdb")), CsiProMax.ProgramFiles.SdbSave.Tables(Sdb("CPM SF1.sdbi"))) is { Count: 0 }, "the .sdbi is not the whole model");
        });

        if (File.Exists(Path.Combine(saves26, "T10-0.DXF"))) yield return ("sap2000 files and windows: the shells of up to seven corners of T10-0 are SAP2000's own faces (CPM_SAP_SAVES26)", () =>
        {
            static List<string> Said(string dxf) => [.. Entities(dxf).Select(e => string.Join(" ", e.Where(c => c.Code is 0 or >= 10 and < 40).Select(c => c.Code + "=" + (c.Code == 0 ? c.Value.Trim() : ((float)double.Parse(c.Value, CultureInfo.InvariantCulture)).ToString("R", CultureInfo.InvariantCulture)))))];
            var (theirs, ours) = (Said(File.ReadAllText(Path.Combine(saves26, "T10-0.DXF"))), Said(SapDxf.Write(CsiProMax.ProgramFiles.SdbSave.Open(Path.Combine(saves26, "T10-0.sdb"))).Text));
            Check(theirs.SequenceEqual(ours), "SAP2000's only:\n" + string.Join("\n", theirs.Except(ours)) + "\nours only:\n" + string.Join("\n", ours.Except(theirs)));
        });

        var ck2 = Environment.GetEnvironmentVariable("CPM_SAP_CK2") ?? "";
        if (File.Exists(Path.Combine(ck2, "C1.dxf"))) yield return ("sap2000 files and windows: the shells that turn inwards of C1 are SAP2000's own faces (CPM_SAP_CK2)", () =>
        {
            static List<string> Said(string dxf) => [.. Entities(dxf).Where(e => e[0].Value is "3DFACE").Select(e => string.Join(" ", e.Where(c => c.Code is >= 10 and < 40).Select(c => c.Code + "=" + ((float)double.Parse(c.Value, CultureInfo.InvariantCulture)).ToString("R", CultureInfo.InvariantCulture))))];
            var (theirs, ours) = (Said(File.ReadAllText(Path.Combine(ck2, "C1.dxf"))), Said(SapDxf.Write(CsiProMax.ProgramFiles.SdbSave.Open(Path.Combine(ck2, "CK2-loads.sdb"))).Text));
            Check(theirs.SequenceEqual(ours), "SAP2000's:\n" + string.Join("\n", theirs) + "\nours:\n" + string.Join("\n", ours));
        });

        yield return ("sap2000 files and windows: Print Tables keeps the rows of the objects and load patterns picked, a joint, a frame and an area named 1 apart", () =>
        {
            var link = Link();
            var names = ModelTables.Export(link.Model).Where(t => t.Rows.Count > 0).Select(t => t.Name).ToList();
            Dictionary<string, List<string[]>> Rows(object args) => Run(TableTools.All, "model_tables", link, args)["tables"]!.AsArray()
                .ToDictionary(t => (string)t!["name"]!, t => t!["rows"]!.AsArray().Select(x => x!.AsArray().Select(c => (string)c!).ToArray()).ToList());
            var all = Rows(new { rows = names });
            var frame = Rows(new { rows = names, selection = new { Frame = new[] { "1" } } });
            Check(all[ModelTables.Frames].Count == 2 && frame[ModelTables.Frames].Count == 1 && frame[ModelTables.FrameLoads].Count == 1 && frame[ModelTables.Areas].Count == 0 && frame[ModelTables.Points].Count == 0, "frame 1 only, not area 1 nor joint 1");
            foreach (var t in new[] { ModelTables.Patterns, "Frame Section Property Definitions - Concrete Rectangular" }.Where(all.ContainsKey))
                Check(frame[t].Count == all[t].Count, $"{t} stays whole");
            if (all.TryGetValue("Connectivity - Solid", out _)) Check(frame["Connectivity - Solid"].Count == 0, "solid 1 is not frame 1");
            var live = Rows(new { rows = names, load_patterns = new[] { "LIVE" } });
            Check(live[ModelTables.Patterns].Count == 1 && live[ModelTables.FrameLoads].Count == 1 && live[ModelTables.Frames].Count == 2, "the LIVE rows only");
        });

        yield return ("sap2000 files and windows: Pipes and Plates' Straight pipe is added to a model, in its units, with its section and no grid, as SF1-pipe has it", () =>
        {
            foreach (var mm in new[] { false, true })
            {
                var m = Link().Model;
                if (mm) { m = ModelUnits.Convert(m, new CsiProMax.Model.Units { Force = "KN", Length = "mm", Temperature = "C" }); m.Target = "sap2000"; }
                var link = new OfflineEtabs(m); var k = mm ? 1000.0 : 1.0;
                int joints = SapObjects(m, "JOINT COORDINATES"), shells = m.ShellSections.Count;
                var r = Run(EditTools.All, "add_template", link, new { kind = "sap_pipes_plates", sap = new { type = "Straight Pipe", origin = new[] { 10.0, 5, 1, 90, 0, 0 } } });
                Check((int)r["joints"]! == 264 && (int)r["areas"]! == 240 && (string)r["coordinate_system"]! == "", $"264 joints, 240 areas, no system of its own ({r.ToJsonString()})");
                var t = CsiTableText.Parse(S2kWriter.WriteOwn(link.Model).Text);
                var made = t["JOINT COORDINATES"].Skip(joints).Select(x => (X: V(x, "XorR"), Y: V(x, "Y"), Z: V(x, "Z"))).ToList();
                Check(made.Count == 264 && made.All(p => Math.Abs(Math.Sqrt((p.X / k - 10) * (p.X / k - 10) + (p.Z / k - 1) * (p.Z / k - 1)) - 0.15) < 1e-6 && p.Y / k > 4.4 - 1e-6 && p.Y / k < 5 + 1e-6), $"the pipe, turned as SAP2000 turns about Z, runs along Y from 5 to 4.4 about X 10, Z 1 ({made.Count}, {made[0]})");
                var section = link.Model.ShellSections.Count == shells + 1 ? link.Model.ShellSections[^1].Name : "";
                Check(section == (mm ? "T10" : "T0.01") && link.Model.Materials.Exists(x => x.Name == "A992Fy50") && !link.Model.Materials.Exists(x => x.Name == "4000Psi"), $"its section and material came along ({section})");
                Check(t["AREA SECTION ASSIGNMENTS"].Count(x => x["Section"] == section) == 240, "every area of the pipe has it");
                // A second pipe uses the section that is there now.
                r = Run(EditTools.All, "add_template", link, new { kind = "sap_pipes_plates", sap = new { origin = new[] { 20.0, 5, 1, 0, 0, 0 } } });
                Check(link.Model.ShellSections.Count == shells + 1, "a second pipe on the same section");
            }
            // SAP2000's own file of the pipe added to SF1 (not in the repo): the same joints, areas and section, in the same order.
            if (Environment.GetEnvironmentVariable("CPM_SAP_SAVES26") is { Length: > 0 } saves && File.Exists(Path.Combine(saves, "SF1-pipe.sdb")) && File.Exists(Path.Combine(saves, "SF1.sdb")))
            {
                var ours = new OfflineEtabs(CsiProMax.ProgramFiles.SdbSave.Open(Path.Combine(saves, "SF1.sdb")));
                Run(EditTools.All, "add_template", ours, new { kind = "sap_pipes_plates", sap = new { type = "Straight Pipe" } });
                Dictionary<string, List<Dictionary<string, string>>> Text(StructuralModel x) => new(CsiProMax.ProgramFiles.SdbSave.Tables(x).ToDictionary(t => t.Key, t => t.Value.Select(r => new Dictionary<string, string>(r)).ToList()), StringComparer.OrdinalIgnoreCase);
                var (a, b) = (Text(ours.Model), Text(CsiProMax.ProgramFiles.SdbSave.Open(Path.Combine(saves, "SF1-pipe.sdb"))));
                string N(string v) => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? (Math.Round(d, 7) + 0.0).ToString(CultureInfo.InvariantCulture) : v;
                foreach (var name in new[] { "JOINT COORDINATES", "CONNECTIVITY - AREA", "AREA SECTION PROPERTIES", "AREA SECTION ASSIGNMENTS", "COORDINATE SYSTEMS" })
                {
                    List<string> Lines(Dictionary<string, List<Dictionary<string, string>>> t) => t[name].Select(x => string.Join(" ", x.Where(c => c.Key is not ("GUID" or "Notes" or "NumJoints")).OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => $"{c.Key}={N(c.Value)}"))).ToList();
                    var (x, y) = (Lines(a), Lines(b));
                    Check(x.SequenceEqual(y), $"{name}: {x.Count} and {y.Count} rows, first other: {x.Except(y).FirstOrDefault()} / {y.Except(x).FirstOrDefault()}");
                }
                // And it goes into SF1.sdb itself.
                var file = Path.Combine(Path.GetTempPath(), $"cpm-pipe-{Guid.NewGuid():N}.sdb");
                try { CsiProMax.ProgramFiles.SdbSave.Save(Path.Combine(saves, "SF1.sdb"), ours.Model, file); Check(CsiProMax.ProgramFiles.SdbSave.Open(file).DefinitionTables is not null && Text(CsiProMax.ProgramFiles.SdbSave.Open(file))["CONNECTIVITY - AREA"].Count == 242, "the pipe is in the saved .sdb"); }
                finally { File.Delete(file); }
            }
            // Another template on a model in mm stands where it was told to, too.
            var beam = ModelUnits.Convert(Link().Model, new CsiProMax.Model.Units { Force = "KN", Length = "mm", Temperature = "C" }); beam.Target = "sap2000";
            var on = new OfflineEtabs(beam);
            Run(EditTools.All, "add_template", on, new { kind = "sap_beam", sap = new { sections = new { beams = "B40x60" }, origin = new[] { 0.0, 40, 0, 0, 0, 0 } } });
            var beams = CsiTableText.Parse(S2kWriter.WriteOwn(on.Model).Text)["JOINT COORDINATES"].Select(x => $"{x["XorR"]},{x["Y"]}").ToList();
            Check(beams.Contains("12000,40000") && beams.Contains("0,40000"), $"the beam runs from X 0 to 12 m at Y 40 m ({string.Join(" ", beams)})");
            // File > New Model > Pipes and Plates with Locate Origin.
            var fresh = new OfflineEtabs(ModelEdit.New("x"));
            Run(ModelerTools.All, "new_model", fresh, new { title = "p", program = "sap2000", template = "sap_pipes_plates", sap = new { type = "Straight Pipe", origin = new[] { 0.0, 0, 3, 0, 0, 0 } } });
            var pipe = CsiTableText.Parse(S2kWriter.WriteOwn(fresh.Model).Text);
            Check(pipe["JOINT COORDINATES"].All(x => V(x, "Z") > 2.8 && V(x, "Z") < 3.2) && pipe["COORDINATE SYSTEMS"].All(x => x["Name"] == "GLOBAL"), "the new pipe stands at Z 3, its grid in GLOBAL");
            // CK4-pipe-located (SAP2000 26.3, 2026-12-31): turned 10, 20 and 30 about X, Y and Z, moved 3, 5 and 2. Its joints 1, 2 and 8 and its six grid lines.
            Dictionary<string, List<Dictionary<string, string>>> Pipe(object sap) { var e = new OfflineEtabs(ModelEdit.New("x")); Run(ModelerTools.All, "new_model", e, new { title = "p", program = "sap2000", template = "sap_pipes_plates", sap }); return CsiTableText.Parse(S2kWriter.WriteOwn(e.Model).Text).ToDictionary(x => x.Key, x => x.Value.Select(r => new Dictionary<string, string>(r)).ToList()); }
            var turned = Pipe(new { type = "Straight Pipe", origin = new[] { 3.0, 5, 2, 30, 20, 10 } });
            var at = turned["JOINT COORDINATES"].Select(x => new[] { V(x, "XorR"), V(x, "Y"), V(x, "Z") }).ToList();
            foreach (var (j, x, y, z) in new[] { (1, 3.0307311193054294, 4.952180633360425, 2.1388124867597487), (2, 3.0795589801863916, 4.923989854736847, 2.1182912781602083), (8, 3.079412928616894, 5.053497277264331, 2.1154626696980086) })
                Check(Math.Abs(at[j - 1][0] - x) < 1e-9 && Math.Abs(at[j - 1][1] - y) < 1e-9 && Math.Abs(at[j - 1][2] - z) < 1e-9, $"joint {j} is SAP2000's ({string.Join(", ", at[j - 1])})");
            Check(at.Count == 264 && turned["GRID LINES"].Select(x => $"{x["CoordSys"]} {x["AxisDir"]} {Math.Round(V(x, "XRYZCoord"), 6).ToString(CultureInfo.InvariantCulture)}").SequenceEqual(["GLOBAL X 2.91325", "GLOBAL X 3.575029", "GLOBAL Y 4.586447", "GLOBAL Y 5.131645", "GLOBAL Z 1.65437", "GLOBAL Z 2.140418"]), "SAP2000's grid lines, not " + string.Join(", ", turned["GRID LINES"].Select(x => $"{x["AxisDir"]} {x["XRYZCoord"]}")));
            // CK4-pipe-A: Locate... with scales, turns, a move and the XY mirror. CK4-pipe-B: the same numbers with the 13 and 23 mirrors in the
            // component's own Locate in Model..., then Locate... turned 40 about Z and moved. SAP2000's joints of both, and their grid lines (A's from CK4-pipe-A2).
            var scaled = Pipe(new { type = "Straight Pipe", origin = new[] { 3.0, 5, 2, 30, 20, 10 }, values = new { scale_x = 2, scale_y = 1.5, scale_z = 3, mirror_xy = 1 } });
            var both = Pipe(new { type = "Straight Pipe", origin = new[] { 1.0, 2, 4, 40, 0, 0 }, values = new { own_scale_1 = 2, own_scale_2 = 1.5, own_scale_3 = 3, own_turn_1 = 10, own_turn_2 = 20, own_turn_3 = 30, own_move_1 = 3, own_move_2 = 5, own_move_3 = 2, own_mirror_13 = 1, own_mirror_23 = 1 } });
            foreach (var (which, tables, theirs) in new[]
            {
                ("A", scaled, new[] { (1, new[] { 2.9078066420837123, 5.143458099918726, 1.5835625397207544 }), (2, new[] { 3.005462363845637, 5.087076542671571, 1.5425201225216743 }), (264, new[] { 3.8558352467318837, 4.5268174232456495, 1.1778256975510786 }) }),
                ("B", both, new[] { (1, new[] { 6.490482498176951, 3.7327033581081395, 6.416437460279246 }), (2, new[] { 6.451915241595759, 3.8386660246952777, 6.457479877478326 }), (264, new[] { 6.160619440262558, 4.814458562570938, 6.822174302448921 }) }),
            })
            {
                var ours = tables["JOINT COORDINATES"].Select(x => new[] { V(x, "XorR"), V(x, "Y"), V(x, "Z") }).ToList();
                Check(ours.Count == 264 && theirs.All(t => ours[t.Item1 - 1].Zip(t.Item2).All(p => Math.Abs(p.First - p.Second) < 1e-9)), $"pipe {which}: the joints are SAP2000's");
            }
            Check(scaled["GRID LINES"].Select(x => Math.Round(V(x, "XRYZCoord"), 9)).SequenceEqual([2.84793335, 4.128623867, 4.203778219, 5.232406209, 1.173138368, 2.41643746]), "pipe A's grid lines are SAP2000's");
            // CK4-pipe-G: twice as long, turned 10, 20 and 30: a grid line at 0 where the pipe passes it.
            var across = Pipe(new { type = "Straight Pipe", origin = new[] { 0.0, 0, 0, 30, 20, 10 }, values = new { scale_x = 2 } });
            Check(across["GRID LINES"].Select(x => Math.Round(V(x, "XRYZCoord"), 9)).SequenceEqual([-0.086749895, 0, 1.063307113, -0.695460736, 0, 0.131645164, -0.550841693, 0, 0.140417521]), "pipe G's grid lines are SAP2000's");
            Check(both["GRID LINES"].Select(x => Math.Round(V(x, "XRYZCoord"), 9)).SequenceEqual([5.913609662, 6.724860528, 3.722102523, 5.141242916, 5.58356254, 6.826861632]), "pipe B's grid lines are SAP2000's");
            // The component's own Locate in Model... comes first; a scale and a mirror go before its turns.
            var twice = Pipe(new { type = "Straight Pipe", origin = new[] { 0.0, 0, 1, 90, 0, 0 }, values = new { own_move_1 = 2, own_scale_1 = 2, own_mirror_23 = 1 } });
            Check(twice["JOINT COORDINATES"].All(x => V(x, "Y") > -2 - 1e-9 && V(x, "Y") < -0.8 + 1e-9 && Math.Abs(V(x, "Z") - 1) < 0.15 + 1e-9), "0.6 long twice over, turned back from 2, then about Z");
        });

        yield return ("sap2000 files and windows: Save Model Settings keeps the whole model, as SAP2000's .sdbi does, and a new model starts from its definitions", () =>
        {
            var saves = Environment.GetEnvironmentVariable("CPM_SAP_SAVES26");
            if (string.IsNullOrEmpty(saves)) return; // needs SAP2000's own files, which are not in the repo
            var folder = Directory.CreateTempSubdirectory("cpm-sdbi");
            var was = Environment.GetEnvironmentVariable("CPM_SAP_SETTINGS");
            Environment.SetEnvironmentVariable("CPM_SAP_SETTINGS", folder.FullName);
            var bad = new List<string>();
            try
            {
                // The large ones take most of a minute each: the small ones show the same.
                foreach (var file in Directory.GetFiles(saves, "*.sdb").Where(f => new FileInfo(f).Length < 500_000))
                {
                    var name = Path.GetFileNameWithoutExtension(file);
                    try
                    {
                        var copy = Path.Combine(folder.FullName, name + ".sdb"); File.Copy(file, copy);
                        var link = new OfflineEtabs(CsiProMax.ProgramFiles.SdbSave.Open(copy));
                        link.Model.OpenedFrom = new OpenedFromFile { Path = copy, WrittenUtc = File.GetLastWriteTimeUtc(copy), Stamp = "" };
                        var (sections, units) = (string.Join("|", link.Model.FrameSections.Select(x => x.Name)), link.Model.Units);
                        var saved = (string)Run(ModelerTools.All, "save_model_settings", link, new { name })["saved"]!;
                        var back = CsiProMax.ProgramFiles.SdbSave.Open(saved);
                        Check(CsiProMax.ProgramFiles.SdbSave.Differences(CsiProMax.ProgramFiles.SdbSave.Tables(link.Model), CsiProMax.ProgramFiles.SdbSave.Tables(back)) is { Count: 0 }, "the settings are not the whole model");
                        if (sections.Split('|').All(x => x is "" or "None"))
                        {
                            var none = new OfflineEtabs(ModelEdit.New("x")); string? why = null;
                            try { Run(ModelerTools.All, "new_model", none, new { title = "New", program = "sap2000", template = "sap_beam", start_from = saved }); } catch (ToolInputException x) { why = x.Message; }
                            Check(why?.Contains("has no frame section") == true, $"a beam with no frame section in the settings ({why})");
                            continue;
                        }
                        Check(string.Join("|", back.FrameSections.Select(x => x.Name)) == sections && ModelUnits.Same(back.Units, units), "the sections or units changed");
                        Check(Run(ModelerTools.All, "list_model_settings", link, new { })["settings"]!.AsArray().Any(x => (string)x!["name"]! == name), "not listed");
                        var made = new OfflineEtabs(ModelEdit.New("x"));
                        Run(ModelerTools.All, "new_model", made, new { title = "New", program = "sap2000", template = "sap_3d_frames", start_from = saved, sap = new { type = "Open Frame Building" } });
                        Check(made.Model.LineAssigns.Count > 0 && made.Model.LineAssigns.All(x => made.Model.FrameSections.Exists(s => s.Name == x.Section)) && made.Model.Grids.Count > 0 && ModelUnits.Same(made.Model.Units, units), $"{made.Model.LineAssigns.Count} frames, {made.Model.Grids.Count} grid lines");
                        // A file with no objects needs the program's generic one to copy a frame from: the test has none, so it stops here without CPM_BLANK_FILES.
                        if (made.StartFile is null || CsiProMax.ProgramFiles.BlankFiles.For("sap2000") is null) continue;
                        made.SaveAsProgramFile(Path.Combine(folder.FullName, name + " new.SDB"));
                        Check(CsiProMax.ProgramFiles.SdbSave.Open(Path.Combine(folder.FullName, name + " new.SDB")).LineAssigns.Count == made.Model.LineAssigns.Count, "the new model's file lost frames");
                    }
                    catch (Exception x) { bad.Add($"{name}: {x.Message}"); }
                }
                Check(bad.Count == 0, string.Join("\n", bad));
                // The first grid lines of a model made with none are SAP2000's own records, byte for byte (SF1 opened and saved as SF1-link).
                if (File.Exists(Path.Combine(saves, "SF1.sdb")) && File.Exists(Path.Combine(saves, "SF1-link.sdb")))
                {
                    static byte[] Bytes(CsiProMax.ProgramFiles.ProgramModel p) { using var s = new MemoryStream(); foreach (var k in new[] { "CoordSystems", "DevelopedElevations" }) CsiProMax.ProgramFiles.RecordReader.Write(p.Section(1).Field(k)!, s); return s.ToArray(); }
                    CsiProMax.ProgramFiles.ProgramModel Of(string n) => CsiProMax.ProgramFiles.ProgramModel.Open(Path.Combine(saves, n));
                    var none = Of("SF1.sdb"); var edits = new CsiProMax.ProgramFiles.SdbEdits(none);
                    edits.FirstGridLines("GLOBAL", [.. new[] { (0, 0.0), (0, 12), (1, 0), (1, 12), (2, 0), (2, 3) }.Select(l => new CsiProMax.ProgramFiles.SdbEdits.SystemLine(l.Item1, "", l.Item2, true, 8421504, true, false))]);
                    Check(Bytes(none).AsSpan().SequenceEqual(Bytes(Of("SF1-link.sdb"))), "the first grid lines are not SAP2000's records");
                }
            }
            finally { Environment.SetEnvironmentVariable("CPM_SAP_SETTINGS", was); folder.Delete(true); }
        });

        yield return ("sap2000 files and windows: a .dxf of selected objects says a selected tendon is not in it", () =>
        {
            var m = S2kReader.Read(Small.Replace("TABLE:  \"CONNECTIVITY - FRAME\"", "TABLE:  \"CONNECTIVITY - TENDON\"\n   Tendon=T1   JointI=1   JointJ=2\n\nTABLE:  \"CONNECTIVITY - FRAME\"", StringComparison.Ordinal), "tendon").Model; m.Target = "sap2000";
            bool Said(string kind, string name) => SapDxf.Write(m, null, new Dictionary<string, IReadOnlyCollection<string>> { [kind] = [name] }).Notes.Any(n => n.Contains("tendon", StringComparison.OrdinalIgnoreCase));
            Check(Said("Tendon", "T1") && !Said("Frame", "1"), "said of a tendon that is picked, and only then");
        });

        yield return ("sap2000 files and windows: a new model started from a file keeps none of its objects' joints, group members or overwrite rows", () =>
        {
            const string last = "           Joint=10   CoordSys=GLOBAL   CoordType=Cartesian   XorR=1   Y=2   Z=0\n";
            string Row(string text) => "           " + text + "\n";
            var small = Small.Replace("\r\n", "\n", StringComparison.Ordinal);
            Check(small.Contains(last.Trim(), StringComparison.Ordinal), "the small model changed");
            // A cable on joints of its own, a group of a frame and a joint, and a frame's overwrites all left to the program.
            var text = small.Replace(last.Trim(), last.Trim() + "\n" + Row("Joint=101   CoordSys=GLOBAL   CoordType=Cartesian   XorR=9   Y=9   Z=0") + Row("Joint=102   CoordSys=GLOBAL   CoordType=Cartesian   XorR=12   Y=9   Z=0") + "\n"
                + "TABLE:  \"CONNECTIVITY - CABLE\"\n" + Row("Cable=C1   JointI=101   JointJ=102") + "\n"
                + "TABLE:  \"JOINT RESTRAINT ASSIGNMENTS\"\n" + Row("Joint=101   U1=Yes   U2=Yes   U3=Yes   R1=No   R2=No   R3=No") + "\n"
                + "TABLE:  \"GROUPS 1 - DEFINITIONS\"\n" + Row("GroupName=G1   Selection=Yes   Color=Red") + "\n"
                + "TABLE:  \"GROUPS 2 - ASSIGNMENTS\"\n" + Row("GroupName=G1   ObjectType=Frame   ObjectLabel=1") + Row("GroupName=G1   ObjectType=Joint   ObjectLabel=5") + Row("GroupName=G1   ObjectType=Cable   ObjectLabel=C1") + "\n"
                + "TABLE:  \"OVERWRITES - CONCRETE DESIGN - ACI 318-19\"\n" + Row("Frame=1   DesignSect=\"Program Determined\"   FrameType=\"Program Determined\"   RLLF=0   XLMajor=0"), StringComparison.Ordinal);
            var m = S2kReader.Read(text, "small").Model; m.Target = "sap2000";
            CsiProMax.ProgramFiles.BlankFiles.Empty(m, "New");
            Check(GroupDefs.Groups(m) is [{ Name: "G1", Members.Count: 0 }], $"the group kept {GroupDefs.Groups(m).Sum(g => g.Members.Count)} objects");
            var t = CsiProMax.ProgramFiles.SdbSave.Tables(m);
            foreach (var table in new[] { "JOINT COORDINATES", "CONNECTIVITY - FRAME", "CONNECTIVITY - AREA", "CONNECTIVITY - CABLE", "JOINT RESTRAINT ASSIGNMENTS", "GROUPS 2 - ASSIGNMENTS", "OVERWRITES - CONCRETE DESIGN - ACI 318-19" })
                Check(!t.TryGetValue(table, out var rows) || rows.Count == 0, $"{table}: {(rows is { Count: > 0 } ? string.Join(" ", rows[0].Select(x => x.Key + "=" + x.Value)) : "")}");
            Check(t["LOAD PATTERN DEFINITIONS"].Count == 2 && t["GROUPS 1 - DEFINITIONS"].Exists(r => r["GroupName"] == "G1") && t["FRAME SECTION PROPERTIES 01 - GENERAL"].Exists(r => r["SectionName"] == "B40x60"), "a definition went with the objects");

            // SAP2000's own files with a cable (X9a) and solids (X8d) of their own joints.
            var saves = Environment.GetEnvironmentVariable("CPM_SAP_SAVES26");
            if (string.IsNullOrEmpty(saves)) return;
            foreach (var name in new[] { "X9a", "X8d" })
            {
                var made = new OfflineEtabs(ModelEdit.New("x"));
                Run(ModelerTools.All, "new_model", made, new { title = "New", program = "sap2000", template = "sap_3d_frames", start_from = Path.Combine(saves, name + ".sdb"), sap = new { type = "Open Frame Building" } });
                var ends = CsiProMax.ProgramFiles.SdbSave.Tables(made.Model);
                var used = ends["CONNECTIVITY - FRAME"].SelectMany(r => new[] { r["JointI"], r["JointJ"] }).ToHashSet();
                Check(ends["JOINT COORDINATES"].Find(r => !used.Contains(r["Joint"])) is null, $"{name}: a joint no frame of the new model has: {ends["JOINT COORDINATES"].Count} joints for {used.Count}");
            }
        });

        yield return ("sap2000 files and windows: Advanced Report Writer reads its tables from an exported file, and its forms are SAP2000's own as pictured", () =>
        {
            var folder = Directory.CreateTempSubdirectory("cpm-saprep");
            try
            {
                var path = Path.Combine(folder.FullName, "other.s2k"); File.WriteAllText(path, Small);
                var link = new OfflineEtabs(ModelEdit.New("x"));
                var names = Run(TableTools.All, "model_tables", link, new { file = path })["tables"]!.AsArray().Select(t => $"{t!["name"]} {t["rows"]}").ToList();
                Check(names.Exists(n => n.Equals("CONNECTIVITY - FRAME 2", StringComparison.OrdinalIgnoreCase)), string.Join(", ", names));
                var rows = Run(TableTools.All, "model_tables", link, new { file = path, rows = new[] { "CONNECTIVITY - FRAME" } })["tables"]!.AsArray();
                Check(rows.Count == 1 && rows[0]!["rows"]!.AsArray().Count == 2 && (string)rows[0]!["fields"]![0]! == "Frame", rows.ToJsonString());
                // The model's own tables by SAP2000's names, with the lengths and middles it adds (SF1d.rtf).
                rows = Run(TableTools.All, "model_tables", Link(), new { own = true, rows = new[] { "Connectivity - Frame", "Joint Coordinates" } })["tables"]!.AsArray();
                string Row(string table) { var t = rows.First(x => (string)x!["name"]! == table)!; return string.Join("|", t["fields"]!.AsArray()) + " " + string.Join("|", t["rows"]![0]!.AsArray()); }
                Check(Row("Connectivity - Frame").Contains("Length|CentroidX|CentroidY|CentroidZ") && Row("Connectivity - Frame").Contains("2|1|0|0") && Row("Joint Coordinates").Contains("GlobalX|GlobalY|GlobalZ"), Row("Connectivity - Frame") + "\n" + Row("Joint Coordinates"));
                string? why = null; File.WriteAllText(Path.Combine(folder.FullName, "a.mdb"), "x");
                try { Run(TableTools.All, "model_tables", link, new { file = Path.Combine(folder.FullName, "a.mdb") }); } catch (ToolInputException x) { why = x.Message; }
                Check(why?.Contains(".mdb") == true, $"an .mdb is refused by name ({why})");
            }
            finally { folder.Delete(true); }
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            var form = html[html.IndexOf("function sapFormatForm(", StringComparison.Ordinal)..html.IndexOf("async function sapCreateReport", StringComparison.Ordinal)];
            // The words of SAP2000 26.3's own forms, as pictured (2026-12-23).
            foreach (var w in new[] { "Create Custom Report", "Select the Current Table Source:", "Create New Tables Using Current Model", "Existing XML File", "Existing Access File", "Existing Excel File", "Existing Text File", "List of Tables in Current Table Source",
                "Add Selected DB Table(s) To Report", "Page Break", "Blank Line(s)", "After Selected Item", "At End of List", "Report Setup", "Apply Formats", "Save Formats", "Default Formats", "Clear Filters Only", "Clear Sorts Only", "Show Table",
                "Save Named Report", "Open Named Report", "Change Source Path", "Create Report", "Report Section", "Heading Is Automatically Numbered", "Report Item - Text", "Report Picture", "Maximum Picture Dimensions In Report", "Report Item - Blank Lines",
                "Report Item - Page Setup", "Header Edge Distance", "Report Item - Font", "Modify Font", "Report Item - Cover Page", "Do Not Print Cover", "Report Item - Filename", "Modify/Show Database Table Format", "Microsoft Word Rich Text File Report" })
                Check(form.Contains(w, StringComparison.Ordinal), "Create Custom Report lacks " + w);
        });

        yield return ("sap2000 files and windows: the File menu's captures, .dxf and pipe refuse nothing any more", () =>
        {
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            foreach (var w in new[] { "[\"Entire Screen\", \"m:sapf:c:screen\", \"Ctrl+Shift+5\"], [\"SAP2000 Main Window\", \"m:sapf:c:main\", \"Ctrl+Shift+6\"], [\"Current Window w/ Titlebar\", \"m:sapf:c:win\", \"Ctrl+Shift+7\"], [\"Current Window w/o Titlebar\", \"m:sapf:c:winNo\", \"Ctrl+Shift+8\"]]",
                "[\"Capture Enhanced Metafile\", \"m:sapf:emf\"], [\"Capture Picture\", sapFilePicture]", "format: \"dxf\", layers", "\"NONE\"" })
                Check(html.Contains(w, StringComparison.Ordinal), "the page lacks " + w);
            foreach (var w in new[] { "does not write SAP2000's .dxf file yet", "Print Tables prints whole tables for now", "Pipes and Plates are added to a model yet" })
                Check(!html.Contains(w, StringComparison.Ordinal), "the page still says " + w);
        });
    }

    static double V(Dictionary<string, string> r, string key) => double.Parse(r[key], CultureInfo.InvariantCulture);
    static int SapObjects(StructuralModel m, string table) => CsiTableText.Parse(S2kWriter.WriteOwn(m).Text)[table].Count;
}
