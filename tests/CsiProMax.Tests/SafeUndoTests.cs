using System.Text.RegularExpressions;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Changes taken back in SAFE's own .FDB, on real files of SAFE 20.1 and 22.7 (real-file fault hunt, 2026-12-23): a joint force
/// taken off, a strip added and deleted, a column, beam and floor of a group deleted and drawn again, and a grid line moved.
/// Each is made by the Engine's own tools and saved after every step; where the program shows the file as it was, the file must
/// be the first one record for record but for its cleared results. Needs CPM_SAFE20_OWN = the folder of SAFE 20.1's saves and
/// CPM_SAFE22_FDB = a SAFE 22.7 .FDB; one that is not there is left out.
/// </summary>
static class SafeUndoTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edge releases: each stays on its edge when an area is mirrored, reversed or divided round an opening", () =>
        {
            static AreaAssign Released(params int[] edges)
            {
                var a = new AreaAssign();
                AssignTables.Set(a, new Dictionary<string, List<Dictionary<string, string>>> { [AssignTables.EdgeReleases] = [.. edges.Select(e => new Dictionary<string, string> { ["EdgeNumber"] = e.ToString(), ["PointLabels"] = "1;2", ["RBending"] = "Yes" })] });
                return a;
            }
            static string Edges(AreaAssign a) => string.Join(" ", (a.Tables?.GetValueOrDefault(AssignTables.EdgeReleases) ?? []).Select(r => r["EdgeNumber"] + (r.ContainsKey("PointLabels") ? "!" : "")));
            var gone = Released(1, 3);
            AssignTables.RenumberEdges(gone, e => e == 3 ? 1 : null);
            Check(Edges(gone) == "1", "an edge that is no more: " + Edges(gone));
            AssignTables.RenumberEdges(gone, _ => null);
            Check(gone.Tables is null, "no release left, and still a table");
            // A floor 6 by 5 with edge 1 (its south side) released, mirrored about its north side: the copy's release is on its north side.
            var m = new StructuralModel();
            m.Stories.Add(new Story { Name = "Story1", Height = 3 }); m.Stories.Add(new Story { Name = "Base", Elevation = 0 });
            var points = new[] { ("1", 0.0, 0.0), ("2", 6.0, 0.0), ("3", 6.0, 5.0), ("4", 0.0, 5.0) };
            foreach (var (n, x, y) in points) m.Points.Add(new PlanPoint { Name = n, X = x, Y = y });
            m.Areas.Add(new AreaObject { Label = "F1", Kind = AreaKind.Floor, PointNames = ["1", "2", "3", "4"], StoriesBelow = [0, 0, 0, 0] });
            var floor = Released(1); floor.Label = "F1"; floor.Story = "Story1"; floor.Section = "S";
            m.AreaAssigns.Add(floor);
            var copy = ModelOps.ReplicateMirror(m, [new ModelOps.Obj(false, "F1", "Story1")], 0, 5, 6, 5)[0];
            var made = m.AreaAssigns.Single(a => a.Label == copy.Label);
            var corners = m.Area(copy.Label)!.PointNames;
            var edge = int.Parse(Edges(made).TrimEnd('!'), System.Globalization.CultureInfo.InvariantCulture);
            Check(m.Point(corners[edge - 1])!.Y == 10 && m.Point(corners[edge % 4])!.Y == 10, $"the mirrored floor's release is on edge {edge}, from {corners[edge - 1]} to {corners[edge % 4]}");
        });
        var files = new List<(string Name, string Path)>();
        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is { Length: > 0 } own && Path.Combine(own, "safe20-RC-PN-asis.FDB") is var s20 && File.Exists(s20)) files.Add(("safe20", s20));
        if (Environment.GetEnvironmentVariable("CPM_SAFE22_FDB") is { Length: > 0 } s22 && File.Exists(s22)) files.Add(("safe227", s22));
        if (files.Count > 0 && files[0].Name == "safe20" && Path.Combine(Path.GetDirectoryName(files[0].Path)!, "joint-mass.FDB") is var heavy && File.Exists(heavy))
            yield return ("safe20 undo: a column deleted takes the added mass of its own joint with it", () =>
            {
                var file = Path.Combine(Path.GetTempPath(), $"cpm-joint-mass-{Guid.NewGuid():N}.FDB");
                try
                {
                    File.WriteAllBytes(file, File.ReadAllBytes(heavy));
                    var engine = new OfflineEtabs(ProgramModelOpen.ReadItself(file)!.Model);
                    var m = engine.Model;
                    static bool Heavy(PointAssign a) => EdbModel.MeaningOf(a, EdbModel.JointMassTable).Count > 0;
                    var joint = m.PointAssigns.First(Heavy);
                    foreach (var a in m.LineAssigns.Where(a => m.Line(a.Label) is { } l && (l.PointI == joint.Point || l.PointJ == joint.Point)).ToList()) ModelOps.Remove(m, new ModelOps.Obj(true, a.Label, a.Story));
                    foreach (var a in m.AreaAssigns.Where(a => m.Areas.Find(x => x.Label == a.Label)!.PointNames.Contains(joint.Point)).ToList()) ModelOps.Remove(m, new ModelOps.Obj(false, a.Label, a.Story));
                    var before = EdbSave.Open(heavy);
                    var r = EdbSave.Save(heavy, m, file);
                    Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                    Check(!EdbSave.Open(file).PointAssigns.Any(a => a.Point == joint.Point && Heavy(a)) && before.PointAssigns.Any(Heavy), "the mass is still in the file");
                    Check(r.Dropped?.Any(d => d.StartsWith("POINTASSIGN \"" + joint.Point + "\"", StringComparison.Ordinal)) == true, "the Engine is not told that the mass went");
                }
                finally { File.Delete(file); }
            });
        foreach (var (name, path) in files)
        {
            yield return ($"{name} undo: a floor's edge release comes back with the floor, is not given to a new floor, and is taken off", () => In(path, t =>
            {
                const string Release = """{"objects":["{FLOOR}"],"tables":{"Area Assignments - Edge Releases":[{"EdgeNumber":"2","RBending":"Yes","SBending":"0","RInShear":"No"}]}}""";
                var floor = t.Unique("FLOOR");
                t.Do("assign_shell_data", Release);
                t.Save();
                Check(EdbEdits.EdgeMomentReleasesOf(t.Now(), floor).SequenceEqual([2]), "the release of SAFE's own form is not in the file");
                var full = t.Model();
                t.Nothing(full);
                t.Do("delete_objects", """{"areas":["{FLOOR}"]}""");
                t.Save();
                t.To(full);
                Check(EdbEdits.EdgeMomentReleasesOf(t.Now(), t.Unique("FLOOR")).SequenceEqual([2]), "the release did not come back with the floor");
                // A new floor is a copy of one the file has in its records, not in its releases.
                t.Do("add_slabs", """{"outlines":[[[{X0},{Y6}],[{X2},{Y6}],[{X2},{Y8}],[{X0},{Y8}]]],"stories":["{STORY}"],"section":"{SLABSEC}"}""", "NF");
                t.Save();
                Check(EdbEdits.EdgeMomentReleasesOf(t.Now(), t.Unique("NF")).Count == 0, "the new floor has another floor's release");
                t.To(full);
                t.Do("assign_shell_data", """{"objects":["{FLOOR}"],"tables":{"Area Assignments - Edge Releases":[]}}""");
                t.Save();
                Check(EdbEdits.EdgeMomentReleasesOf(t.Now(), t.Unique("FLOOR")).Count == 0, "the release is still in the file");
            }));
            yield return ($"{name} undo: a material's weight changed leaves its other numbers as the file has them to the last digit", () => In(path, t =>
            {
                void Third(ProgramModel m, double e)
                {
                    foreach (var x in m.Section(2).All("MaterialProperty").Where(x => x.Field("Name")!.Text == t.Vars["MAT"]))
                        foreach (var v in x.Field("Temperatures")!.Items![0].Field("E")!.Items!) v.Bytes = BitConverter.GetBytes(e);
                }
                double E() => t.Now().Section(2).All("MaterialProperty").First(x => x.Field("Name")!.Text == t.Vars["MAT"]).Field("Temperatures")!.Items![0].Field("E")!.Items![0].Double;
                var third = E() + 1.0 / 3e7; // more digits than the text's twelve decimals
                t.Change(m => Third(m, third));
                t.Do("define_material_data", """{"name":"{MAT}","type":"Concrete","values":{"WEIGHTPERVOLUME":0.123}}""");
                t.Save();
                Check(E() == third, $"E was {third:R} and is {E():R}");
            }));
            yield return ($"{name} undo: one joint force of two taken off, then the last, and the joint is as it was", () => In(path, t =>
            {
                string Force(string pattern, string rest) => $$"""{"kind":"joint_force","pattern":"{{pattern}}","objects":["{JOINT}"],{{rest}}}""";
                t.Do("assign_object_loads", Force("{PATTERN}", "\"values\":{\"fz\":-5}"));
                t.Save();
                var one = t.Now();
                t.Do("assign_object_loads", Force("{LIVE}", "\"values\":{\"fz\":-7}"));
                t.Save();
                t.Do("assign_object_loads", Force("{LIVE}", "\"how\":\"delete\""));
                t.Save();
                Same(one, t.Now(), "with the second force taken off");
                t.Do("assign_object_loads", Force("{PATTERN}", "\"how\":\"delete\""));
                t.Save();
                Same(t.Start, t.Now(), "with the last force taken off");
            }));
            yield return ($"{name} undo: a new strip deleted after its save leaves the file as before the strip", () => In(path, t =>
            {
                t.Do("define_strip", """{"name":"CPM-UNDO","story":"{STORY}","layer":"A","points":[[{IX0},{IY0}],[{IX1},{IY0}]],"width_left":{U},"width_right":{U}}""");
                t.Save();
                t.Do("define_strip", """{"name":"CPM-UNDO","delete":true}""");
                t.Save();
                Same(t.Start, t.Now(), "with the strip deleted");
                // And drawn once more, on a file whose list of strips is empty again.
                t.Do("define_strip", """{"name":"CPM-UNDO","story":"{STORY}","layer":"A","points":[[{IX0},{IY0}],[{IX1},{IY0}]],"width_left":{U},"width_right":{U}}""");
                t.Save();
                t.Undo();
                Same(t.Start, t.Now(), "with the strip undone");
            }));
            yield return ($"{name} undo: a column, a beam and a floor of a group deleted and drawn again are in the group again, their joints too", () => In(path, t =>
            {
                t.Do("add_beams", """{"lines":[[{X0},{Y0},{X2},{Y0}]],"stories":["{STORY}"],"section":"{BEAMSEC}"}""", "NB");
                t.Do("define_group", """{"name":"CPM-G"}""");
                t.Do("assign_group_data", """{"group":"CPM-G","objects":["{COL}","{NB}","{FLOOR}"]}""");
                t.Save();
                // The column's two joints as well, as SAFE's own PunchingCheck has them.
                var full = t.Model();
                var (label, story) = (t.Vars["COL"].Split('@')[0], t.Vars["COL"].Split('@')[1]);
                var point = full.Lines.First(l => l.Label == label).PointI;
                var group = $"GROUP \"CPM-G\" POINT \"{point}\" \"{story}\"";
                foreach (var part in full.Passthrough) if (part.Lines.FindIndex(l => CsiProMax.E2k.E2kText.Tokenize(l) is ["GROUP", "\"CPM-G\"", "LINE" or "AREA", ..]) is var at and >= 0) { part.Lines.Insert(at, "  " + group); break; }
                Check(Text(full).Contains(group), "the joint is not in the group to begin with");
                t.To(full);
                full = t.Model();
                Check(Text(full).Contains(group), "the file has not taken the joint into the group");
                foreach (var (list, one) in new[] { ("frames", "COL"), ("frames", "NB"), ("areas", "FLOOR") })
                {
                    t.Do("delete_objects", $$"""{"{{list}}":["{{{one}}}"]}""");
                    t.Save();
                    var said = t.To(full);
                    Check(said.Any(e => e.StartsWith("group CPM-G: ", StringComparison.Ordinal) && e.Contains("added", StringComparison.Ordinal)), $"{one}: not put into its group again: {string.Join("; ", said)}");
                    var (was, now) = (Text(full), Text(t.Model()));
                    Check(was.SetEquals(now), $"{one}: the model is not as before the delete: {string.Join(" | ", was.Except(now).Select(l => "- " + l).Take(4).Concat(now.Except(was).Select(l => "+ " + l).Take(4)))}");
                }
            }));
        }
        if (files.Find(f => f.Name == "safe227").Path is { } others && Path.Combine(Path.GetDirectoryName(others)!, "P0155-K03093-DAE-OF00-B1-M2-ST-060001_00.FDB") is var hash && File.Exists(hash))
            yield return ("safe227 undo: a beam drawn in B1-060001 has its label and goes again", () => In(hash, t =>
            {
                t.Do("add_beams", """{"lines":[[{X0},{Y0},{X2},{Y0}]],"stories":["{STORY}"],"section":"{BEAMSEC}"}""", "NB");
                t.Save();
                var label = t.Vars["NB"].Split('@')[0];
                Check(t.Model().LineAssigns.Any(a => a.Label == label), $"no beam {label} in the file");
            }));
        if (files.Find(f => f.Name == "safe227").Path is { } ran && Directory.GetFiles(Path.GetDirectoryName(ran)!, "*.FDB").Order().FirstOrDefault(f => AnalysisResults.Has(ProgramModel.Open(f))) is { } analysed)
            yield return ("safe227 undo: a save that clears the old results says that no save of SAFE 22.7 shows how", () => In(analysed, t =>
            {
                t.Do("define_material_data", """{"name":"{MAT}","type":"Concrete","values":{"WEIGHTPERVOLUME":0.123}}""");
                t.Save("the old analysis results cleared as ETABS clears them");
                t.Do("define_material_data", """{"name":"{MAT}","type":"Concrete","values":{"WEIGHTPERVOLUME":0.124}}""");
                Check(!t.Said().Contains("results cleared", StringComparison.Ordinal), "said again on a file with no results");
            }));
        if (files.Find(f => f.Name == "safe20").Path is { } grids)
            yield return ("safe20 undo: a grid line moved and moved back changes its place alone, and is said to be not proven", () => In(grids, t =>
            {
                string All(double by, string more) => "{\"grids\":[" + string.Join(",", t.StartModel.Grids.Select((g, i) => $"{{\"label\":\"{g.Label}\",\"direction\":\"{g.Direction}\",\"coordinate\":{CsiProMax.E2k.E2kText.Number(g.Coordinate + (i == 2 ? by : 0))}{(i == 2 ? more : "")}}}")) + "]}";
                t.Do("define_grids", All(1.5, ""));
                t.Save("Not proven: move grid line");
                var moved = ProgramFileDiff.Of(t.Start, t.Now());
                Check(moved.Count == 1 && moved[0].Section == 1 && moved[0].Path.Contains("Guide@2", StringComparison.Ordinal), "more than the grid line changed: " + Said(moved));
                Check(t.Model().Grids[2].Coordinate == t.StartModel.Grids[2].Coordinate + 1.5, "the grid line is not at its new place");
                t.Do("define_grids", All(0, ""));
                t.Save();
                Same(t.Start, t.Now(), "with the grid line moved back");
                t.Do("define_grids", All(0, ",\"visible\":false,\"bubble\":\"Start\""));
                t.Save("Not proven: grid line");
                t.Undo();
                Same(t.Start, t.Now(), "with the grid line shown again");
            }));
    }

    static HashSet<string> Text(StructuralModel m) => [.. CsiProMax.E2k.E2kWriter.Write(m).Split('\n').Where(l => !l.StartsWith("$ File ", StringComparison.Ordinal)).Select(l => Regex.Replace(l.Trim(), @"\s+", " "))];

    static string Said(List<ProgramFileDiff.Difference> d) => $"{d.Count}: " + string.Join(" | ", d.Take(6).Select(x => $"section {x.Section} {x.Path}: {x.Ours} -> {x.Theirs}"));

    static void Same(ProgramModel start, ProgramModel now, string what)
    {
        // Section 8's mark that the walls are designed goes with any change (EdbEdits.Changed), so it is no part of this one.
        var d = ProgramFileDiff.Of(start, now).Where(x => !(x.Section == 8 && x.Path == "/12/7" && x.Theirs == "0")).ToList();
        Check(d.Count == 0, $"{what} the file differs: {Said(d)}");
    }

    static void In(string start, Action<Work> body)
    {
        var folder = Path.Combine(Path.GetTempPath(), "cpm-safe-undo-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);
        try { body(new Work(start, folder)); }
        finally { Directory.Delete(folder, true); }
    }

    /// <summary>A copy of the file open in the Engine, and the first file with its results cleared as every save clears them.</summary>
    sealed class Work
    {
        readonly string _file, _folder, _start;
        OfflineEtabs _engine;
        CsiProMax.Assistant.FieldContext _ctx;
        public readonly Dictionary<string, string> Vars;
        public readonly ProgramModel Start;
        public readonly StructuralModel StartModel;

        public Work(string start, string folder)
        {
            (_start, _folder, _file) = (start, folder, Path.Combine(folder, "undo.FDB"));
            File.Copy(start, _file);
            File.SetAttributes(_file, FileAttributes.Normal);
            Vars = SafeEveryOptionTests.Map(start);
            Vars.TryAdd("BEAMSEC", "ConcBm");
            Start = ProgramModel.Open(start);
            if (AnalysisResults.Has(Start)) AnalysisResults.Clear(Start);
            AnalysisResults.ModelChanged(Start);
            StartModel = Model();
            (_engine, _ctx) = Open();
        }

        (OfflineEtabs, CsiProMax.Assistant.FieldContext) Open()
        {
            var engine = new OfflineEtabs(Model());
            var ctx = new CsiProMax.Assistant.FieldContext(CsiProgram.Safe, _folder, engine);
            ctx.Offer(HandModel.Tools.Values.ToList());
            return (engine, ctx);
        }

        public StructuralModel Model() => (ProgramModelOpen.ReadItself(_file) ?? throw new Exception("the .FDB is not read by CSI ProMax itself")).Model;
        public ProgramModel Now() => ProgramModel.Open(_file);

        public void Do(string tool, string args, string? made = null)
        {
            var answer = _ctx.Call(tool, SafeEveryOptionTests.Fill(args, Vars));
            if (made is not null) Vars[made] = SafeEveryOptionTests.Made(answer)[0];
        }

        /// <summary>Saves into the file; <paramref name="says"/> "Not proven: ..." must be in what the save says.</summary>
        public void Save(string says = "")
        {
            var said = _engine.SaveIntoOpenedFile() ?? "not saved into the .FDB";
            Check(said.StartsWith("Saved", StringComparison.Ordinal), said);
            Check(said.Contains(says, StringComparison.Ordinal), $"not said to be not proven: {said}");
        }

        public string Said() => _engine.SaveIntoOpenedFile() ?? "";

        /// <summary>The file made to hold this model, as Undo and Save do, and opened again; what was done.</summary>
        public IReadOnlyList<string> To(StructuralModel model)
        {
            var r = EdbSave.Save(_file, model, _file);
            Check(r.Written, "not written: " + string.Join("; ", r.Refused));
            (_engine, _ctx) = Open();
            return r.Edits;
        }

        /// <summary>The model as the file has it is no change to save.</summary>
        public void Nothing(StructuralModel model)
        {
            var r = EdbSave.Save(_file, model, _file);
            Check(!r.Written && r.Refused.Count == 0 && r.Edits.Count == 0, "a model read from the file and not changed is not the file's: " + string.Join("; ", r.Edits.Concat(r.Refused)));
        }

        /// <summary>The file changed by itself, its records as they are, and opened again.</summary>
        public void Change(Action<ProgramModel> change)
        {
            var m = Now();
            change(m);
            File.WriteAllBytes(_file, m.Write());
            (_engine, _ctx) = Open();
        }

        /// <summary>The name SAFE's file gives the area of a variable ("F1@Story1").</summary>
        public string Unique(string area) => EdbModel.E2kWithNames(ProgramFile.Read(_file)).Names.Areas[(Vars[area].Split('@')[0], Vars[area].Split('@')[1])];

        public void Undo() => To((ProgramModelOpen.ReadItself(_start) ?? throw new Exception("the .FDB is not read by CSI ProMax itself")).Model);
    }
}
