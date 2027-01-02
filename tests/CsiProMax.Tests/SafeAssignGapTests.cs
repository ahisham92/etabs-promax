using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// The assignments and edits still refused on Ehab's RC-PN and Ahmed's Model-A on 2026-12-24, each saved into SAFE 20.1's own
/// file and read back: the rigid diaphragm mesh, edge restraints and constraint, thickness by corner, a wall's local axes,
/// a beam turned round, reshaped and divided beside a null line, a column's top moved; and what stays beside the file.
/// </summary>
static class SafeAssignGapTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("safe edits on its own file: a beam's end moved to a point named as a bar size, a floor deleted, a story named as a point", () =>
        {
            // The full test of 0.5.3, 2027-01-02: the beam's save was refused as bar size 11 deleted, and the deleted floor's corners were in the file alone.
            var folder = Directory.CreateTempSubdirectory("cpm-safe-names-").FullName;
            try
            {
                var work = Path.Combine(folder, "S.FDB");
                File.Copy(Path.Combine(AppContext.BaseDirectory, "samples", "safe201-analysed-soil.FDB"), work);
                OfflineEtabs Open() => new((ProgramModelOpen.ReadItself(work) ?? throw new Exception("the .FDB is not read by CSI ProMax itself")).Model);
                var link = Open();
                void Do(string tool, string json) => HandModel.Tools[tool].Invoke(JsonDocument.Parse(json).RootElement, link);
                void Save(string what)
                {
                    string said; try { said = link.SaveIntoOpenedFile() ?? ""; } catch (Exception ex) { said = ex.Message; }
                    Check(said.StartsWith("Saved", StringComparison.Ordinal), $"{what}: {said}");
                    var differ = EdbSave.Differences(Open().Model, link.Model);
                    Check(differ.Count == 0, $"{what}, opened again: {string.Join(" | ", differ.Take(4))}");
                }
                var story = link.Model.Stories[^1].Name;
                string Bars() => string.Join(" ", E2kWriter.Write(link.Model).Split('\n').Select(l => E2kText.Tokenize(l.Trim())).Where(t => t is ["REBARDEFINITION", _, ..]).Select(t => t[1]));
                var (had, bars) = (link.Model.Lines.Select(l => l.Label).ToHashSet(), Bars());
                Do("add_beams", $$"""{"lines":[[100,5000,3100,5000]],"section":"{{link.Model.LineAssigns[0].Section}}","stories":["{{story}}"]}""");
                Save("a beam added");
                var beam = link.Model.Lines.First(l => !had.Contains(l.Label)).Label;
                Do("reshape_object", $$"""{"object":"{{beam}}@{{story}}","from":[3100,5000],"to":[3725,5425]}""");
                Save("the beam's end moved");
                Check(Bars() == bars, $"the bar sizes were {bars}, and are {Bars()}");
                Do("delete_objects", $$"""{"areas":["{{link.Model.AreaAssigns[0].Label}}@{{story}}"]}""");
                Save("the floor deleted");
                Do("define_stories", $$"""{"stories":[{{string.Join(",", link.Model.Stories.Skip(1).Select(s => $$"""{"name":"{{(s.Name == story ? "5" : s.Name)}}","was":"{{s.Name}}","height":{{E2kText.Number(s.Height)}} }"""))}}]}""");
                Save("the story named as a point");
            }
            finally { Directory.Delete(folder, true); }
        });
        yield return ("safe assign gaps: mesh, edges, thickness, axes, reshapes and divides in SAFE 20.1's file", () =>
        {
            var folder = Directory.CreateTempSubdirectory("cpm-gaps-").FullName;
            try
            {
                var work = Path.Combine(folder, "S.FDB");
                using (var from = typeof(EdbSave).Assembly.GetManifestResourceStream("blank-safe.fdb")!) using (var to = File.Create(work)) from.CopyTo(to);
                OfflineEtabs Open() => new((ProgramModelOpen.ReadItself(work) ?? throw new Exception("the .FDB is not read by CSI ProMax itself")).Model);
                var link = Open();
                void Do(string tool, string json) => HandModel.Tools[tool].Invoke(JsonDocument.Parse(json).RootElement, link);
                string Fails(string tool, string json) { try { Do(tool, json); return ""; } catch (Exception ex) { return ex.Message; } }
                string Save(string what, params string[] says)
                {
                    var said = link.SaveIntoOpenedFile() ?? "";
                    Check(said.StartsWith("Saved", StringComparison.Ordinal) && says.All(s => said.Contains(s, StringComparison.Ordinal)), $"{what}: {said}");
                    link = Open();
                    return said;
                }
                var story = link.Model.Stories[^1].Name;
                Do("add_concrete", """{"name":"CPM-C","fc":4,"elastic_modulus":3600,"unit_weight":0.0000868}""");
                Do("define_frame_section", """{"name":"CPM-F","kind":"beam","depth":20,"width":12,"material":"CPM-C"}""");
                Do("define_shell_type", """{"name":"CPM-S","kind":"slab","material":"CPM-C","thickness":10}""");
                Do("define_shell_type", """{"name":"CPM-W","kind":"wall","material":"CPM-C","thickness":10}""");
                Do("add_beams", $$"""{"lines":[[0,0,200,0],[0,400,200,400],[0,800,200,800]],"section":"CPM-F","stories":["{{story}}"]}""");
                Do("add_columns", $$"""{"points":[[900,900]],"section":"CPM-F","stories":["{{story}}"]}""");
                Do("add_slabs", $$"""{"outlines":[[[1000,0],[1300,0],[1300,300],[1000,300]]],"section":"CPM-S","stories":["{{story}}"]}""");
                Do("add_walls", $$"""{"lines":[[1000,600,1300,600]],"section":"CPM-W","stories":["{{story}}"]}""");
                Do("set_slab_line_release", $$"""{"name":"CPM-R","story":"{{story}}","points":[[1000,100],[1300,100]],"shear_left":true}""");
                Save("beams, a column, a slab, a wall and a null line");

                string Beam(double y) => link.Model.Lines.First(l => l.Kind == LineKind.Beam && link.Model.Point(l.PointI)!.Y == y && link.Model.Point(l.PointJ)!.Y == y).Label + "@" + story;
                AreaAssign Area(AreaKind kind) => link.Model.AreaAssigns.First(a => link.Model.Area(a.Label)!.Kind == kind);
                var slab = Area(AreaKind.Floor).Label + "@" + story; var wall = Area(AreaKind.Wall).Label + "@" + story;
                void Shell(string on, string table, string row) => Do("assign_shell_data", $$"""{"objects":["{{on}}"],"tables":{"Area Assignments - {{table}}":[{{row}}]} }""");

                Shell(slab, "Floor Auto Mesh Options", """{"MeshOption":"Rigid Diaphragm and Mass Only","Restraints":"Yes"}""");
                Shell(slab, "Auto Edge Constraints", """{"Constraint":"No"}""");
                Shell(slab, "Thickness Overwrites", """{"PointNumber":"2","Thickness":"14"}""");
                Shell(wall, "Local Axes", """{"Angle":"30"}""");
                Save("the slab's and wall's assignments", "Rigid Diaphragm and Mass Only", "auto edge constraint", "thickness overwrites", "local axes", "Not proven");
                Check(EdbModel.IsRigidMesh(Area(AreaKind.Floor)) && Area(AreaKind.Floor).Extra.Any(l => E2kText.Value(l, "ADDRESTRAINT") == "Yes"), "the slab's mesh");
                Check(EdbModel.MeaningOf(Area(AreaKind.Floor), EdbModel.AreaThicknessTable) is { Count: 1 } t && t.GetValueOrDefault("2.Thickness") == "14", "the slab's thickness");
                Check(PropertyDefs.Value(Area(AreaKind.Wall).Extra, "ANG") == "30", "the wall's angle");
                var record = ProgramModel.Open(ProgramFile.Read(work)).Section(4).All("Shell").First(s => s.Field("Angle")!.Double == 30).Items![20].Items!;
                double[] Axis(int k) => [record[k].Double, record[k + 3].Double, record[k + 6].Double];
                var (one, two, three) = (Axis(0), Axis(1), Axis(2));
                double[] cross = [one[1] * two[2] - one[2] * two[1], one[2] * two[0] - one[0] * two[2], one[0] * two[1] - one[1] * two[0]];
                Check(Math.Abs(one[2] - 0.5) < 1e-9 && Math.Abs(two[2] - Math.Sqrt(0.75)) < 1e-9 && cross.Zip(three).All(p => Math.Abs(p.First - p.Second) < 1e-9), "the wall's axes " + string.Join(" ", record.Select(v => v.Double)));

                // Back to the default mesh: the option goes, the edge restraints with their own tick.
                Shell(slab, "Floor Auto Mesh Options", """{"MeshOption":"Default","Restraints":"No"}""");
                Save("the default mesh");
                Check(!EdbModel.IsRigidMesh(Area(AreaKind.Floor)) && Area(AreaKind.Floor).Extra.Any(l => E2kText.Value(l, "OBJMESHTYPE") == "DEFAULT" && E2kText.Value(l, "ADDRESTRAINT") == "No"), "the slab's mesh is not the default");

                // The value the file has already is nothing to save, not a refusal.
                Shell(wall, "Auto Edge Constraints", """{"Constraint":"Yes"}""");
                Do("assign_frame_data", $$"""{"objects":["{{Beam(0)}}"],"tables":{"{{AssignTables.FrameInMesh}}":[{"MeshOption":"Program Determined"}]} }""");
                Check(link.SaveIntoOpenedFile() is { } same && same.Contains("nothing to save", StringComparison.Ordinal), "the file's own values: " + link.LastSave);

                // The first beam's plan line and the null line are both number 1, each in its own list.
                Do("assign_frame_data", $$"""{"objects":["{{Beam(0)}}"],"reverse":"global"}""");
                Save("a beam reversed beside a null line");
                Do("reshape_object", $$"""{"object":"{{Beam(400)}}","from":[200,400],"to":[200,0]}""");
                Save("a beam's end on another beam's");
                Do("assign_object_loads", $$"""{"kind":"frame_temperature","pattern":"{{link.Model.LoadPatterns[0].Name}}","objects":["{{Beam(800)}}"],"values":{"temperature":20} }""");
                Do("assign_frame_data", $$"""{"objects":["{{Beam(800)}}"],"offset_i":1,"offset_j":2}""");
                Save("a temperature and end offsets");
                Do("divide_frames", $$"""{"objects":["{{Beam(800)}}"],"parts":3}""");
                Save("a beam with a temperature divided");
                var parts = link.Model.Lines.Where(l => link.Model.Point(l.PointI)!.Y == 800 && link.Model.Point(l.PointJ)!.Y == 800).OrderBy(l => link.Model.Point(l.PointI)!.X).ToList();
                string Ends(int k) => link.Model.LineAssigns.First(a => a.Label == parts[k].Label) is var a ? PropertyDefs.Value(a.Extra, "LENGTHOFFI") + "/" + PropertyDefs.Value(a.Extra, "LENGTHOFFJ") : "";
                Check(parts.Count == 3 && Ends(0) == "1/0" && Ends(1) == "/" && Ends(2) == "0/2", $"{parts.Count} parts: {string.Join(", ", parts.Select((_, k) => Ends(k)))}");
                Check(link.Model.LineLoads.Count(l => parts.Exists(p => p.Label == l.Object)) == 3, "a part has no temperature");
                Check(ProgramModel.Open(ProgramFile.Read(work)).Section(4).All("Frame").Any(f => f.Items![8].Number == 4 && f.Items[2].Number == 1), "the null line is off its own line");

                // SAFE makes a column whose top is moved a brace; what its top joint has goes with it.
                var column = link.Model.Lines.First(l => l.Kind == LineKind.Column && link.Model.Point(l.PointI) is { X: 900, Y: 900 }).Label;
                Do("reshape_object", $$"""{"object":"{{column}}@{{story}}","from":[900,900],"to":[950,900]}""");
                Save("a column's top moved");
                Check(link.Model.Line(column) is null && link.Model.Lines.Count(l => l.Kind == LineKind.Brace) == 1, "the column is no brace");

                // Assign > Frame > Frame Floor Meshing Option, in SAFE's own file (Ahmed, 2026-12-24: "find a way for it"): each option read back
                // from it, in the forms and in the .f2k, and nothing beside the file.
                void InMesh(string of, string option) => Do("assign_frame_data", $$"""{"objects":["{{of}}"],"tables":{"{{AssignTables.FrameInMesh}}":[{"MeshOption":"{{option}}"}]} }""");
                bool? MeshOf(string label) => AssignTables.InFloorMesh(link.Model.LineAssigns.First(a => a.Label == label.Split('@')[0]));
                var post = link.Model.Lines.First(l => l.Kind == LineKind.Column).Label + "@" + story;
                foreach (var (option, is_) in new (string, bool?)[] { (AssignTables.NotInMesh, false), (AssignTables.InMesh, true), ("Do Not Include in Mesh", false), ("Program Determined", null) })
                {
                    InMesh(Beam(0), option);
                    InMesh(post, option);
                    var did = link.SaveIntoOpenedFile() ?? "";
                    Check(did.Contains("not proven", StringComparison.OrdinalIgnoreCase) && did.Contains("the floor mesh", StringComparison.Ordinal), did);
                    link = Open();
                    Check(MeshOf(Beam(0)) == is_ && MeshOf(post) == is_ && link.Model.LineAssigns.Count(a => AssignTables.InFloorMesh(a) is not null) == (is_ is null ? 0 : 2), $"{option}: {MeshOf(Beam(0))}, {MeshOf(post)}");
                    Check(AssignTables.Shown(link.Model.LineAssigns.First(a => a.Label + "@" + a.Story == post)).ContainsKey(AssignTables.FrameInMesh) == is_ is not null, option + " in the form");
                    Check(System.Text.RegularExpressions.Regex.Count(CsiProMax.F2k.F2kWriter.Write(link.Model).Text, "\"Offset Option\"=\"Exclude from Mesh\"") == (is_ == false ? 2 : 0), option + " in the .f2k");
                    Check(!File.Exists(SafeKept.FileFor(work)), option + " is beside the file");
                }

                // Version 0.4.125 kept it beside the file: such a file is read, and the next save puts the option into SAFE's own.
                // The same for a slab's rib locations, beside the file until 0.5.2.
                File.WriteAllText(SafeKept.FileFor(work), $$"""[{"Table":"{{AssignTables.FrameInMesh}}","Name":"{{Beam(0)}}","Row":{"MeshOption":"Do Not Include in Mesh"},"Part":false},{"Table":"{{SafeKept.RibTable}}","Name":"{{slab}}","Row":{"X":"12","Y":"24"},"Part":false}]""");
                var opened = ProgramModelOpen.ReadItself(work)!;
                Check(string.Join(" ", opened.Notes).Contains("floor meshing option of 1 frame and the rib locations of 1 slab", StringComparison.Ordinal), string.Join(" ", opened.Notes));
                link = new(opened.Model);
                Save("the option kept beside the file", "floor mesh");
                Check(MeshOf(Beam(0)) == false && Area(AreaKind.Floor).Tables?.GetValueOrDefault(SafeKept.RibTable) is [var moved] && moved["Y"] == "24" && !File.Exists(SafeKept.FileFor(work)), "the option or the ribs are still beside the file");
                InMesh(Beam(0), "Program Determined");
                Shell(slab, "Slab Rib Locations", "");
                link.SaveIntoOpenedFile();

                // Rib locations: in the file itself (gap 55), back when it is opened, in the .f2k, and gone when they are taken off.
                Shell(slab, "Slab Rib Locations", """{"X":"12","Y":"24"}""");
                var beside = link.SaveIntoOpenedFile() ?? "";
                Check(beside.Contains("rib location", StringComparison.Ordinal) && beside.Contains("not proven", StringComparison.OrdinalIgnoreCase) && !File.Exists(SafeKept.FileFor(work)), beside);
                link = Open();
                Check(Area(AreaKind.Floor).Tables?.GetValueOrDefault(SafeKept.RibTable) is [var rib] && rib["X"] == "12" && rib["Y"] == "24", "the rib locations are not back");
                var f2k = CsiProMax.F2k.F2kWriter.Write(link.Model).Text;
                Check(f2k.Contains("AREA ASSIGNMENTS - SLAB RIB LOCATIONS", StringComparison.Ordinal), "they are not in the .f2k");
                Do("assign_shell_data", $$"""{"objects":["{{slab}}"],"tables":{"{{SafeKept.RibTable}}":[]} }""");
                link.SaveIntoOpenedFile();
                link = Open();
                Check(!File.Exists(SafeKept.FileFor(work)) && Area(AreaKind.Floor).Tables?.ContainsKey(SafeKept.RibTable) != true, "the ribs are still there");

                // What SAFE has not is said at once, not at the save.
                Check(Fails("assign_object_loads", $$"""{"kind":"frame_strain","pattern":"{{link.Model.LoadPatterns[0].Name}}","objects":["{{Beam(0)}}"],"values":{"strain":0.001} }""").Contains("no strain loads", StringComparison.Ordinal), "a strain load is taken");
                Check(Fails("assign_shell_data", $$"""{"objects":["{{wall}}"],"tables":{"{{SafeKept.RibTable}}":[{"X":"1","Y":"1"}]} }""").Contains("not a slab", StringComparison.Ordinal), "a wall takes rib locations");
                Check(Fails("assign_frame_data", $$"""{"objects":["{{Beam(0)}}"],"tables":{"Frame Assignments - Rebar Ratio For Creep Analysis":[{"RebarOpt":"User Ratio","UserRatio":"0.01"}]} }""").Contains("not a column", StringComparison.Ordinal), "a beam takes a creep ratio");
            }
            finally { Directory.Delete(folder, true); }
        });
        // A column, a beam and a floor that a group names take new labels, and the group follows (Ahmed, 2026-12-24: a column of RC-PN).
        // ETABS's file is the PC captures' 00-base, so its case runs where they are.
        const string Etabs = "/mnt/project-files/pc-captures/tonight/bases/00-base.EDB";
        foreach (var etabs in File.Exists(Etabs) ? new[] { false, true } : [false])
            yield return ($"change labels: a column, a beam and a floor of a group take new labels and the group follows, {(etabs ? "ETABS" : "SAFE")}'s own file", () =>
            {
                var folder = Directory.CreateTempSubdirectory("cpm-labels-").FullName;
                try
                {
                    var work = Path.Combine(folder, etabs ? "S.EDB" : "S.FDB");
                    using (var from = etabs ? File.OpenRead(Etabs) : typeof(EdbSave).Assembly.GetManifestResourceStream("blank-safe.fdb")!) using (var to = File.Create(work)) from.CopyTo(to);
                    OfflineEtabs Open() => new((ProgramModelOpen.ReadItself(work) ?? throw new Exception("the file is not read by CSI ProMax itself")).Model);
                    var link = Open();
                    void Do(string tool, string json) => HandModel.Tools[tool].Invoke(JsonDocument.Parse(json).RootElement, link);
                    void Save(string what) { var said = link.SaveIntoOpenedFile() ?? ""; Check(said.StartsWith("Saved", StringComparison.Ordinal), $"{what}: {said}"); link = Open(); }
                    var story = link.Model.Stories[^1].Name;
                    Do("add_concrete", """{"name":"CPM-C","fc":4,"elastic_modulus":3600,"unit_weight":0.0000868}""");
                    Do("define_frame_section", """{"name":"CPM-F","kind":"beam","depth":20,"width":12,"material":"CPM-C"}""");
                    Do("define_shell_type", """{"name":"CPM-S","kind":"slab","material":"CPM-C","thickness":10}""");
                    Do("add_columns", $$"""{"points":[[900,900],[900,1200]],"section":"CPM-F","stories":["{{story}}"]}""");
                    Do("add_beams", $$"""{"lines":[[0,0,200,0]],"section":"CPM-F","stories":["{{story}}"]}""");
                    Do("add_slabs", $$"""{"outlines":[[[1000,0],[1300,0],[1300,300],[1000,300]]],"section":"CPM-S","stories":["{{story}}"]}""");
                    string Column(double y) => link.Model.Lines.First(l => l.Kind == LineKind.Column && link.Model.Point(l.PointI) is { X: 900 } p && p.Y == y).Label;
                    var (one, two) = (Column(900), Column(1200));
                    var beam = link.Model.Lines.First(l => l.Kind == LineKind.Beam).Label; var slab = link.Model.Areas.First(a => a.Kind == AreaKind.Floor).Label;
                    Do("assign_group_data", $$"""{"group":"CPM-G","objects":["{{one}}@{{story}}","{{beam}}@{{story}}","{{slab}}@{{story}}"]}""");
                    Save("a group");
                    string[] Members() => link.Model.Passthrough.Where(r => r.Heading == GroupDefs.Heading).SelectMany(r => r.Lines).Select(E2kText.Tokenize)
                        .Where(t => t.Count == 5 && t[1] == "\"CPM-G\"").Select(t => E2kText.Unquote(t[3])).Order(StringComparer.Ordinal).ToArray();
                    void Holds(string what, params string[] names) => Check(Members().SequenceEqual(names.Order(StringComparer.Ordinal)), $"{what}: the group has {string.Join(", ", Members())}");
                    Holds("before", one, beam, slab);

                    Do("relabel_objects", $$"""{"frames":{"{{one}}":"CPM-1","{{beam}}":"CPM-B"},"areas":{"{{slab}}":"CPM-S1"} }""");
                    Holds("relabelled", "CPM-1", "CPM-B", "CPM-S1");
                    Save("new labels");
                    Holds("read back", "CPM-1", "CPM-B", "CPM-S1");
                    Check(Column(900) == "CPM-1" && link.Model.Areas.Exists(a => a.Label == "CPM-S1"), "the labels are not in the file");

                    // Two columns change labels: the group stays with its own column, not with its label.
                    Do("relabel_objects", $$"""{"frames":{"CPM-1":"{{two}}","{{two}}":"CPM-1"} }""");
                    Save("two labels swapped");
                    Check(Column(900) == two, "the labels were not swapped");
                    Holds("swapped", two, "CPM-B", "CPM-S1");

                    Do("relabel_objects", "{}");
                    Save("Auto Relabel All");
                    var auto = link.Model.Lines.Select(l => l.Label).Concat(link.Model.Areas.Select(a => a.Label)).ToList();
                    Check(!auto.Exists(l => l.StartsWith("CPM", StringComparison.Ordinal)), "Auto Relabel All kept " + string.Join(", ", auto));
                    Holds("relabelled by the program's rule", Column(900), link.Model.Lines.First(l => l.Kind == LineKind.Beam).Label, link.Model.Areas.First(a => a.Kind == AreaKind.Floor).Label);
                }
                finally { Directory.Delete(folder, true); }
            });
    }
}
