using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// Load cases a SAFE .FDB already has, changed by the Engine's own commands (loads, start, geometric nonlinearity, modes, a
/// hyperstatic case's base and scale), and its line springs renamed and deleted (Ahmed 2026-12-23; EdbEdits.CaseChanges.cs,
/// EdbEdits.LineSprings.cs). Every save is said to be not proven, reads back, and leaves the next save nothing to write.
/// Needs CPM_SAFE20_OWN = the SAFE 20.1 saves folder; CPM_SAFE22_FDB = a SAFE 22.7 .FDB for the same on that version.
/// </summary>
static class SafeCaseChangeTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    sealed class Work : IDisposable
    {
        readonly string dir = Directory.CreateTempSubdirectory("cpm-safe-changes-").FullName;
        public readonly string Path;
        public readonly OfflineEtabs Engine;
        public Work(string start)
        {
            this.start = start;
            File.Copy(start, Path = System.IO.Path.Combine(dir, "a.FDB")); File.SetAttributes(Path, FileAttributes.Normal);
            Engine = new OfflineEtabs(ProgramModelOpen.ReadItself(Path)!.Model);
        }
        public void Run(string tool, object args) => HandModel.Tools[tool].Run(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, Engine);
        public string Save(string says = "")
        {
            var said = Engine.SaveIntoOpenedFile() ?? "nothing";
            Check(said.StartsWith("Saved", StringComparison.Ordinal) && (says == "" || said.Contains("Not proven", StringComparison.Ordinal) && said.Contains(says, StringComparison.Ordinal)), $"not saved, or not said \"{says}\": {said}");
            var again = Engine.SaveIntoOpenedFile() ?? "";
            Check(!again.StartsWith("Saved", StringComparison.Ordinal), "a second save writes it again: " + again);
            return said;
        }
        public StructuralModel Back => ProgramModelOpen.ReadItself(Path)!.Model;
        public CaseDef Case(string name) => AnalysisDefs.ReadCase(Back.LoadCases.Single(c => c.Name == name));
        ProgramModel File_ => ProgramModel.Open(ProgramFile.Read(Path));
        public List<Value> Cases => File_.Section(6).All("LoadCase").ToList();
        public List<Value> Record(string name) => Cases.Single(c => c.Field("Name")!.Text == name).Items!;
        /// <summary>How many different gaps there are between a case's number and its place: as many as the program's own file had.</summary>
        public int CaseIndexKinds => caseIndexKinds ??= ProgramModel.Open(ProgramFile.Read(start)).Section(6).All("LoadCase").Select((c, k) => c.Field("CaseIndex")!.Number - k).Distinct().Count();
        int? caseIndexKinds;
        readonly string start;
        public int Place(string name) => Cases.FindIndex(c => c.Field("Name")!.Text == name) + 1;
        /// <summary>The place each frame keeps for its line spring.</summary>
        public List<long> SpringPlaces => File_.Section(4).All("Frame").Where(f => f.Items is { Count: > 25 }).Select(f => f.Items![25].Number).Where(n => n != 0).ToList();
        public List<Value> LineSprings => File_.Section(2).All("LineSpringProperty").ToList();
        public void Dispose() => Directory.Delete(dir, true);
    }

    /// <summary>A record's values, one a line, without its run state.</summary>
    static string Values(List<Value> items) => string.Join("\n", items.Select((v, i) => $"{i} {One(v)}").Where((_, i) => items[i].Name != "RunState"));
    static string One(Value v) => v.Items is { } i ? "(" + string.Join(" ", i.Select(One)) + ")" : v.Kind == Kind.Text ? v.Text : v.Bytes is { Length: > 0 } b && v.Kind == Kind.Double ? Convert.ToHexString(b) : v.Number.ToString();

    static object Loads(params (string Pattern, double Factor)[] loads) => loads.Select(l => new { pattern = l.Pattern, factor = l.Factor }).ToArray();

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("safe changes: a load case changed and a line spring renamed or deleted are SAFE 20.1 steps no save shows", () =>
        {
            foreach (var step in new[] { "load case Dead: loads 1.2 Dead + 0.5 Live; starts from NL", "load case Dead: starts from zero", "load case NL: geometric nonlinearity P-Delta", "load case Modal: MAXMODES 8", "load case H: hyperstatic of PT x 0.9 on Springs", "rename line spring A to B", "delete line spring A", "line spring A: stiffness" })
                Check(EdbSave.Safe20Unproven(step) && !EdbSave.Safe20Writes(step) && !EdbSave.Safe20Derived(step), step);
        });
        var folder = Environment.GetEnvironmentVariable("CPM_SAFE20_OWN");
        string? Own(string name) => folder is { Length: > 0 } && Path.Combine(folder, name) is var p && File.Exists(p) ? p : null;
        var real = Environment.GetEnvironmentVariable("CPM_SAFE22_FDB") is { Length: > 0 } f && File.Exists(f) ? f : null;
        foreach (var (version, start) in new[] { ("20.1", Own("safe20-RC-PN-asis.FDB")), ("22.7", real) })
        {
            if (start is null) continue;
            yield return ($"safe changes {version}: a kept case's loads, start and P-Delta are written, and put back give the record the program saved", () => Cases(start));
            yield return ($"safe changes {version}: a case is taken off a pattern and a nonlinear case that the same save deletes", () => Freed(start));
            yield return ($"safe changes {version}: a hyperstatic case takes another base case and scale", () => Hyper(start));
            yield return ($"safe changes {version}: a case made another type keeps its place, name and GUID, and its combinations", () => Retyped(start));
            yield return ($"safe changes {version}: line springs renamed and deleted, the frames on them follow", () => Springs(start));
        }
        if (Own("line-spring.FDB") is { } spring)
            yield return ("safe changes 20.1: SAFE's own line spring CPM-LS1 renamed keeps its record, and deleted leaves the file before it", () =>
            {
                using var w = new Work(spring);
                var was = Values(w.LineSprings.Single().Items!.Skip(1).ToList());
                w.Run("define_spring", new { kind = "line", was = "CPM-LS1", name = "CPM-WALL", values = new { U3 = 5710.0 } });
                w.Save("rename line spring CPM-LS1 to CPM-WALL");
                Check(w.LineSprings.Single() is var s && s.Field("Name")!.Text == "CPM-WALL" && Values(s.Items!.Skip(1).ToList()) == was, "more than its name changed");
                w.Run("define_spring", new { kind = "line", name = "CPM-WALL", delete = true });
                w.Save("delete line spring CPM-WALL");
                Check(w.LineSprings.Count == 0 && PropertyDefs.Springs(w.Back).All(x => x.Kind != "line"), "it is still there");
            });
    }

    static void Cases(string start)
    {
        using var w = new Work(start);
        var m = w.Engine.Model;
        var linear = m.LoadCases.First(c => AnalysisDefs.CaseType(c) == "Linear Static" && AnalysisDefs.ReadCase(c).Loads.Count == 1);
        var name = linear.Name; var own = AnalysisDefs.ReadCase(linear).Loads[0];
        var other = m.LoadPatterns.First(p => p.Name != own.Name).Name;
        void Set(string what, string type, object loads, string? from = null, string geometric = "None") => w.Run("define_load_case", new { name = what, type, loads, initial_case = from, geometric });
        Set("CC-NL", "Nonlinear Static", Loads((own.Name, 1)));
        w.Save();
        var (was, nonlinear) = (Values(w.Record(name)), Values(w.Record("CC-NL")));

        // Loads and start together, on a linear case and on a nonlinear one that was in the file.
        Set(name, "Linear Static", Loads((other, 0.5), (own.Name, 1.2)), "CC-NL");
        Set("CC-NL", "Nonlinear Static", Loads((own.Name, 1.1), (other, 0.25)), null, "P-Delta");
        w.Save($"load case {name}: loads 0.5 {other} + 1.2 {own.Name}; starts from CC-NL");
        var got = w.Case(name);
        Check(got.InitialCase == "CC-NL" && got.Loads.Select(l => (l.Name, l.Factor)).SequenceEqual([(other, 0.5), (own.Name, 1.2)]), "the linear case reads back otherwise");
        Check(w.Record(name)[8].Number == w.Place("CC-NL") && w.Record(name)[17].Number == 2, "its start or its number of loads is not in fields 8 and 17");
        Check(w.Record("CC-NL")[30].Field("Type")!.Number == 256 && w.Case("CC-NL").Geometric == "P-Delta", "P-Delta is not in field 30");

        // New cases on a nonlinear one, and one that would start from itself.
        Set("CC-L", "Linear Static", Loads((other, 1)), "CC-NL");
        Set("CC-NL2", "Nonlinear Static", Loads((other, 1)), "CC-NL");
        w.Save("load case CC-L: starts from CC-NL");
        Check(w.Case("CC-L").InitialCase == "CC-NL" && w.Case("CC-NL2").InitialCase == "CC-NL", "the new cases do not start from it");
        Set("CC-NL2", "Nonlinear Static", Loads((other, 1)), null, "P-Delta and Large Displacements");
        w.Save("load case CC-NL2: starts from zero; geometric nonlinearity");
        Check(w.Record("CC-NL2")[8].Number <= 0 && w.Record("CC-NL2")[30].Field("Type")!.Number == 512, "the nonlinear case is not back at zero");

        // Put back: every value of the program's own records as before, but the mark that it has to run.
        Set(name, "Linear Static", Loads((own.Name, own.Factor)));
        Set("CC-NL", "Nonlinear Static", Loads((own.Name, 1)));
        w.Save($"load case {name}: loads {EdbModelN(own.Factor)} {own.Name}; starts from zero");
        Check(Values(w.Record(name)) == was, "the linear case is not as it was:\n" + string.Join("\n", Values(w.Record(name)).Split('\n').Except(was.Split('\n'))));
        Check(Values(w.Record("CC-NL")) == nonlinear, "the nonlinear case is not as it was:\n" + string.Join("\n", Values(w.Record("CC-NL")).Split('\n').Except(nonlinear.Split('\n'))));

        // The file's own nonlinear cases keep what the form does not know (results saved, monitored joint, solution scheme).
        if (m.LoadCases.Find(c => AnalysisDefs.CaseType(c) == "Nonlinear Static" && !c.Name.StartsWith("CC-", StringComparison.Ordinal)) is { } theirs)
        {
            var (d, before) = (AnalysisDefs.ReadCase(theirs), Values(w.Record(theirs.Name)).Split('\n'));
            w.Run("define_load_case", new { name = theirs.Name, type = d.Type, loads = Loads([.. d.Loads.Skip(1).Select(l => (l.Name, l.Factor * 2))]), geometric = "P-Delta" });
            w.Save($"load case {theirs.Name}: loads ");
            var differ = Values(w.Record(theirs.Name)).Split('\n').Except(before).Select(l => int.Parse(l.Split(' ')[0])).ToList();
            Check(w.Case(theirs.Name).Loads.Count == d.Loads.Count - 1 && differ.All(i => i is 17 or 18 or 30 or 46), "fields changed: " + string.Join(", ", differ));
        }

        // A modal case: another number of modes, from the nonlinear case.
        if (m.LoadCases.Find(c => AnalysisDefs.CaseType(c) == "Modal - Eigen")?.Name is not { } modal) { modal = "CC-M"; w.Run("define_load_case", new { name = modal, type = "Modal - Eigen", max_modes = 12, min_modes = 1 }); w.Save(); }
        w.Run("define_load_case", new { name = modal, type = "Modal - Eigen", max_modes = 8, min_modes = 2, initial_case = "CC-NL" });
        w.Save($"load case {modal}: starts from CC-NL; MAXMODES 8, MINMODES 2");
        Check(w.Case(modal) is { MaxModes: 8, MinModes: 2, InitialCase: "CC-NL" }, "the modal case reads back otherwise");
    }

    static string EdbModelN(double v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);

    static void Retyped(string start)
    {
        using var w = new Work(start);
        var pattern = w.Engine.Model.LoadPatterns[0].Name;
        void Set(string name, string type, object? loads, string? from = null, int? modes = null) => w.Run("define_load_case", new { name, type, loads = loads ?? Array.Empty<object>(), initial_case = from, max_modes = modes ?? 12, min_modes = 1 });
        Set("CC-T", "Linear Static", Loads((pattern, 1)));
        Set("CC-S", "Nonlinear Static", Loads((pattern, 1)));
        w.Run("define_combination", new { name = "CC-C", type = "Linear Add", cases = new[] { new { @case = "CC-T", factor = 1.4 } } });
        w.Save();
        var (place, guid) = (w.Place("CC-T"), w.Record("CC-T")[1].Text);
        void Kept(string type)
        {
            Check(w.Place("CC-T") == place && w.Record("CC-T")[1].Text == guid && AnalysisDefs.CaseType(w.Back.LoadCases.Single(c => c.Name == "CC-T")) == type, $"made {type}, it is not the same case");
            Check(w.Cases.All(c => !c.Items![0].Text.StartsWith("CPM~", StringComparison.Ordinal)) && w.Cases.Select((c, k) => c.Field("CaseIndex")!.Number - k).Distinct().Count() == w.CaseIndexKinds, "the cases' numbers are not their places");
            Check(string.Join(" ", w.Back.Combos.Single(c => c.Name == "CC-C").Lines.SelectMany(l => l)).Contains("\"CC-T\"", StringComparison.Ordinal), "its combination lost it");
        }
        Set("CC-T", "Nonlinear Static", Loads((pattern, 1.1)), "CC-S");
        w.Save("load case CC-T: made Nonlinear Static, from Linear Static");
        Kept("Nonlinear Static");
        Check(w.Case("CC-T") is { InitialCase: "CC-S" } n && n.Loads.Single().Factor == 1.1, "its start or load");
        Set("CC-T", "Modal - Eigen", null, null, 7);
        w.Save("load case CC-T: made Modal - Eigen, from Nonlinear Static");
        Kept("Modal - Eigen");
        Check(w.Case("CC-T").MaxModes == 7, "its modes");
        Set("CC-T", "Linear Static", Loads((pattern, 0.9)), "CC-S");
        w.Save("load case CC-T: made Linear Static, from Modal - Eigen");
        Kept("Linear Static");
        Check(w.Case("CC-T") is { InitialCase: "CC-S" } l && l.Loads.Single().Factor == 0.9, "its start or load, linear");
        // A case another one starts from stays nonlinear.
        Set("CC-S", "Linear Static", Loads((pattern, 1)));
        string said;
        try { said = w.Engine.SaveIntoOpenedFile() ?? ""; } catch (Exception e) { said = e.Message; }
        Check(!said.StartsWith("Saved", StringComparison.Ordinal) && said.Contains("CC-T starts from it", StringComparison.Ordinal), "a start made linear: " + said);
    }

    static void Freed(string start)
    {
        using var w = new Work(start);
        var m = w.Engine.Model;
        var name = m.LoadCases.First(c => AnalysisDefs.CaseType(c) == "Linear Static").Name;
        var own = AnalysisDefs.ReadCase(m.LoadCases.Find(c => c.Name == name)!).Loads[0].Name;
        w.Run("add_load_pattern", new { name = "CC-P", type = "Live" });
        w.Run("define_load_case", new { name = "CC-NL", type = "Nonlinear Static", loads = Loads((own, 1)) });
        w.Save();
        w.Run("define_load_case", new { name, type = "Linear Static", loads = Loads((own, 1), ("CC-P", 2)), initial_case = "CC-NL" });
        w.Save();
        w.Run("define_load_case", new { name, type = "Linear Static", loads = Loads((own, 1)) });
        w.Engine.Edit(x => { x.LoadCases.RemoveAll(c => c.Name is "CC-P" or "CC-NL"); x.LoadPatterns.RemoveAll(p => p.Name == "CC-P"); return 0; });
        w.Save($"load case {name}: taken off CC-P, CC-NL, deleted in this save");
        Check(w.Case(name) is { InitialCase: null, Loads.Count: 1 } && w.Back.LoadPatterns.All(p => p.Name != "CC-P") && w.Back.LoadCases.All(c => c.Name is not ("CC-NL" or "CC-P")), "they are still there");
    }

    static void Hyper(string start)
    {
        using var w = new Work(start);
        w.Run("add_load_pattern", new { name = "CC-F1", type = "Prestress-Final" });
        w.Run("add_load_pattern", new { name = "CC-F2", type = "Prestress-Final" });
        w.Save();
        w.Run("define_hyperstatic_case", new { name = "CC-H", base_case = "CC-F1", scale = 1.0 });
        w.Save();
        w.Run("define_hyperstatic_case", new { name = "CC-H", base_case = "CC-F2", scale = 0.9 });
        w.Save("load case CC-H: hyperstatic of CC-F2 x 0.9 on Springs");
        // Its support is field 11, as SAFE 20.1's own case-hyper-restraints has it.
        void On(string support) { foreach (var l in w.Engine.Model.LoadCases.Single(c => c.Name == "CC-H").Lines) if (l.IndexOf("HYPERSTATICSUPPORT") is >= 0 and var k) l[k + 1] = E2kText.Quote(support); }
        On("Restraints");
        w.Save("on Restraints");
        Check(w.Record("CC-H")[11].Number == 1, "Restraints is not 1 in field 11");
        On("Springs");
        w.Save("on Springs");
        Check(w.Record("CC-H")[10].Number == w.Place("CC-F2") && BitConverter.ToDouble(w.Record("CC-H")[12].Bytes) == 0.9, "its base or its scale is not in fields 10 and 12");
    }

    static void Springs(string start)
    {
        using var w = new Work(start);
        var m = w.Engine.Model;
        void Spring(string name, double u3, string? was = null, object? extras = null) => w.Run("define_spring", new { kind = "line", name, was, values = new { U3 = u3 }, extras = extras ?? new { } });
        foreach (var (n, u) in new[] { ("CC-A", 100.0), ("CC-B", 200.0), ("CC-C", 300.0) }) Spring(n, u);
        var story = m.AreaAssigns[0].Story;
        if (m.LineAssigns.Count(a => m.Line(a.Label)?.Kind == LineKind.Beam) < 3)
            w.Run("add_beams", new { lines = new[] { new[] { 100.0, 100, 300, 100 }, new[] { 100.0, 200, 300, 200 }, new[] { 100.0, 250, 300, 250 } }, stories = new[] { story }, section = m.FrameSections.First(s => s.Shape == "Concrete Rectangular").Name });
        w.Save();
        var beams = w.Engine.Model.LineAssigns.Where(a => w.Engine.Model.Line(a.Label)?.Kind == LineKind.Beam).Take(3).Select(a => a.Label + "@" + a.Story).ToList();
        void Assign(string beam, string spring) => w.Run("assign_frame_data", new { objects = new[] { beam }, spring });
        Assign(beams[0], "CC-A"); Assign(beams[1], "CC-B"); Assign(beams[2], "CC-C");
        w.Save();
        var had = PropertyDefs.Springs(w.Back).Count(s => s.Kind == "line") - 3;
        Check(w.SpringPlaces.Order().SequenceEqual(new long[] { had + 1, had + 2, had + 3 }), "the frames' places: " + string.Join(" ", w.SpringPlaces));
        List<string> On(string spring) => [.. PropertyDefs.SpringUsers(w.Back, "line", spring)];

        // A rename with another stiffness and an option: the frame follows it, its record and its place stay.
        var guid = w.LineSprings.Single(s => s.Field("Name")!.Text == "CC-B").Items![1].Text;
        Spring("CC-B2", 250, "CC-B", new { NonlinOpt2 = "Compression Only" });
        w.Save("rename line spring CC-B to CC-B2");
        Check(w.LineSprings.Single(s => s.Field("Name")!.Text == "CC-B2").Items![1].Text == guid && On("CC-B2").SequenceEqual([beams[1]]) && On("CC-B").Count == 0, "the frame did not follow the renamed spring");
        Check(PropertyDefs.Springs(w.Back).Single(s => s.Name == "CC-B2").Values["U3"] == 250 && w.Back.DefinitionTables![StructureExtras.SpringTable("line")].Single(r => r["Name"] == "CC-B2")["NonlinOpt2"] == "Compression Only", "its stiffness or option is not in the file");
        // Renamed and its option taken off in one save.
        Spring("CC-B3", 250, "CC-B2", new { NonlinOpt2 = "None" });
        w.Save("rename line spring CC-B2 to CC-B3");
        Check(w.Back.DefinitionTables?.GetValueOrDefault(StructureExtras.SpringTable("line"))?.Exists(r => r.GetValueOrDefault("Name") == "CC-B3" && r.ContainsKey("NonlinOpt2")) != true, "its option is still in the file");

        // One before the end, taken off its frame and deleted: the later ones' frames move down a place.
        Assign(beams[0], "CC-C");
        w.Run("define_spring", new { kind = "line", name = "CC-A", delete = true });
        w.Save("delete line spring CC-A");
        Check(On("CC-B3").SequenceEqual([beams[1]]) && On("CC-C").Order().SequenceEqual(new[] { beams[0], beams[2] }.Order()), "a frame has another spring after the delete");
        Check(w.SpringPlaces.Order().SequenceEqual(new long[] { had + 1, had + 2, had + 2 }), "the places after the delete: " + string.Join(" ", w.SpringPlaces));
    }
}
