using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// One change at a time in a model that already has definitions of every kind (2026-12-23). The every-option test makes new
/// definitions and tries the options a tool lists by name; it never changed a load case, link, spring or section the model
/// had, nor tried the kinds a tool takes as free text (SRSS, Modal - Ritz, a stiff slab). Here each of them is tried alone,
/// from a fresh copy: definitions of our own (E-...) are saved into the model first, then one is changed or one of another
/// kind added, and saved again. REFUSED when the save wrote nothing or refused, with its words.
/// CPM_SINGLE_CHANGES=folder for single-changes.txt, CPM_COMMANDS_MODEL=the .EDB, CPM_SINGLE_CHANGES_ONLY=a regular
/// expression of names, CPM_SINGLE_CHANGES_SHARD=k/n, and CPM_SINGLE_CHANGES_START=the start-kept.EDB an earlier
/// run made (a large model takes half an hour to prepare); a report that is there is gone on with. CPM_SINGLE_CHANGES_TOGETHER=n saves n
/// changes from far apart in the list in one go, and each of them alone when one of the n is not written, as a large model takes half a minute a save.
/// </summary>
static class EdbSingleChangeTests
{
    /// <summary>What a change is of: whose part it is on the list, and the word to run it by.</summary>
    public const string Cases = "cases", Slabs = "slabs", Links = "links";

    public static IEnumerable<(string, Action)> All()
    {
        // CPM_OLDER_SAVES = a folder, CPM_OLD_VERSIONS = a folder of older .EDBs: each saved in its own version with nothing changed, a new
        // column, a new beam and a new pattern, for ETABS itself to open (2027-01-02: reading our own file back proves nothing about ETABS).
        if (Environment.GetEnvironmentVariable("CPM_OLDER_SAVES") is { Length: > 0 } to && Environment.GetEnvironmentVariable("CPM_OLD_VERSIONS") is { Length: > 0 } from)
            foreach (var path in Directory.EnumerateFiles(from).Order(StringComparer.Ordinal))
                yield return ($"older saves: {Path.GetFileName(path)} for the program to open", () => OlderSaves(path, to));
        if (Environment.GetEnvironmentVariable("CPM_SINGLE_CHANGES") is not { Length: > 0 } folder || Environment.GetEnvironmentVariable("CPM_COMMANDS_MODEL") is not { Length: > 0 } model) yield break;
        yield return ("edb save: single changes, each alone in a model that has the definitions", () => Run(model, folder));
    }

    // Files of an older version, each changed in that version's own file, for the program itself to open (CPM_OLDER_SAVES, 2027-01-02).
    static void OlderSaves(string path, string folder)
    {
        Directory.CreateDirectory(folder);
        var name = Path.GetFileNameWithoutExtension(path);
        string To(string what) => Path.Combine(folder, $"{name}-{what}.EDB");
        File.Copy(path, To("0-original"), true);
        var file = ProgramModel.Open(path);
        for (var s = 1; s <= file.File.Sections!.Length; s++) _ = file.Section(s);
        file.Write(To("1-nothing-changed"));
        static string[] Real(StructuralModel m) => [m.Stories.Last(s => s.Height > 0).Name];
        // The same sizes and strengths in every file, whatever its units: 600 x 600 mm, 30 MPa (the PC's question, 2027-01-02).
        static double L(StructuralModel m, double metres) => metres / ModelUnits.LengthM(m.Units.Length)!.Value;
        static double F(StructuralModel m, double kn, int perLength) => kn / ModelUnits.ForceKn(m.Units.Force)!.Value * Math.Pow(ModelUnits.LengthM(m.Units.Length)!.Value, perLength);
        var concrete = ("define_material", (Func<StructuralModel, object>)(m => new { name = "E-CON", fc = F(m, 30000, 2), elastic_modulus = F(m, 3e7, 2), unit_weight = F(m, 25, 3) }));
        var refused = new List<string>();
        var singles = new (string, (string Tool, Func<StructuralModel, object> Args)[])[]
        {
            ("2-column", [("add_columns", m => new { points = new[] { new[] { L(m, 50.0), L(m, 50.0) } }, stories = Real(m), section = m.FrameSections[0].Name })]),
            ("3-beam", [("add_beams", m => new { lines = new[] { new[] { L(m, 50.0), L(m, 50.0), L(m, 56.0), L(m, 50.0) } }, stories = Real(m), section = m.FrameSections[0].Name })]),
            ("4-pattern", [("define_load_pattern", _ => new { name = "CPM-SDL", type = "Super Dead", self_weight = 0 })]),
            ("5-slab", [concrete, ("define_shell_type", m => Shell("E-SLAB", "slab", "Slab", "ShellThin", "E-CON", L(m, 0.2))),
                ("add_slabs", m => new { outlines = new[] { new[] { new[] { L(m, 60.0), L(m, 50) }, new[] { L(m, 66.0), L(m, 50) }, new[] { L(m, 66.0), L(m, 56) }, new[] { L(m, 60.0), L(m, 56) } } }, stories = Real(m), section = "E-SLAB" })]),
            ("6-wall", [concrete, ("define_shell_type", m => Shell("E-WALL", "wall", "", "ShellThin", "E-CON", L(m, 0.25))),
                ("add_walls", m => new { lines = new[] { new[] { L(m, 70.0), L(m, 50.0), L(m, 76.0), L(m, 50.0) } }, stories = Real(m), section = "E-WALL" })]),
            ("7-sections", [concrete, ("define_frame_section", m => new { name = "E-COL", kind = "column", depth = L(m, 0.6), width = L(m, 0.6), material = "E-CON" }),
                ("define_frame_section", m => new { name = "E-BM", kind = "beam", depth = L(m, 0.7), width = L(m, 0.3), material = "E-CON" }),
                ("define_frame_shape", m => new { name = "E-TEE", shape = "Concrete Tee", material = "E-CON", dims = new { D = L(m, 0.7), B = L(m, 1.2), TF = L(m, 0.2), TW = L(m, 0.3) } })]),
        };
        // And all of them in one file, for one look in ETABS a version (Ahmed 2027-01-02).
        foreach (var (what, steps) in singles.Append(("8-all", [.. singles.SelectMany(s => s.Item2).Where(s => s.Tool != "define_material").Prepend(concrete)])))
            try
            {
                var engine = Engine(path);
                foreach (var (tool, args) in steps) Tool(engine, tool, args(engine.Model));
                var r = EdbSave.Save(path, engine.Model, To(what));
                if (!r.Written || r.Refused.Count > 0) refused.Add(what + ": " + string.Join(" | ", r.Refused));
            }
            catch (Exception e) { refused.Add(what + ": " + e.Message); }
        // What no file of an older version shows: a joint's own mass and temperature, and a hinge definition.
        try
        {
            var model = ProgramModel.Open(path);
            var edits = new EdbEdits(model);
            var joint = edits.AddJoint(90, 90, Engine(path).Model.Stories.Max(s => s.Elevation));
            edits.SetJointMass(joint, [1.5, 1.5, 0, 0, 0, 0]);
            edits.AddJointTemperature(joint, Engine(path).Model.LoadPatterns[0].Name, 20);
            edits.AddUserHinge("CPM-M3", new EdbEdits.UserHinge(6, 0, true, true, 0, 0, 0, 0, [(1, 0), (1.25, 6), (0.2, 6), (0.2, 8)], [(1, 0), (1.25, 6), (0.2, 6), (0.2, 8)], [2, 4, 6], [2, 4, 6], 1, false));
            model.Write(To("9-assumed"));
            _ = ProgramModelOpen.ReadItself(To("9-assumed"))!;
        }
        catch (Exception e) { refused.Add("9-assumed: " + e.Message); }
        if (refused.Count > 0) throw new Exception(string.Join("\n", refused));
    }

    static void Tool(OfflineEtabs engine, string tool, object args) =>
        HandModel.Tools[tool].Run(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, engine);

    static OfflineEtabs Engine(string path) => new(ProgramModelOpen.ReadItself(path)!.Model);

    /// <summary>All the model says, so a tool that changed nothing (a value it had already) is told apart from a change the save lost.</summary>
    static string Said(StructuralModel m) => JsonSerializer.Serialize(m);

    static void Run(string source, string folder)
    {
        Directory.CreateDirectory(folder);
        var (start, output) = (Path.Combine(folder, "start.EDB"), Path.Combine(folder, "one.EDB"));
        var engine = Engine(source);
        var m = engine.Model;
        string First(IEnumerable<string> names, string what) => names.FirstOrDefault() ?? throw new Exception("the model has no " + what);
        var concrete = First(m.Materials.Where(x => x.IsConcrete).Select(x => x.Name), "concrete");
        var steel = First(m.Materials.Where(x => x.Type == "Steel").Select(x => x.Name), "steel");
        // Two patterns with a linear static case of their own name, for loads and combinations.
        var own = m.LoadPatterns.Select(p => p.Name).Where(p => m.LoadCases.Exists(c => c.Name == p)).Take(2).ToList();
        if (own.Count < 2) throw new Exception("the model has no two load patterns with cases of their own");
        var (dead, live) = (own[0], own[1]);
        var report = Path.Combine(folder, "single-changes.txt");
        var firstRefused = new List<string>();
        var ready = Environment.GetEnvironmentVariable("CPM_SINGLE_CHANGES_START") is { Length: > 0 } kept ? kept : null;
        var done = ready is not null && File.Exists(report) ? File.ReadLines(report).Select(l => l.Split('\t')).Where(l => l.Length > 2).Select(l => l[0] + "\t" + l[1]).ToHashSet(StringComparer.Ordinal) : [];
        if (ready is not null) File.Copy(ready, start, true);
        else
        {
            foreach (var (tool, args) in Start(concrete, steel, dead, live)) Tool(engine, tool, args);
            var made = EdbSave.Save(source, engine.Model, start);
            File.WriteAllText(report, "");
            if (!made.Written || made.Refused.Count > 0)
            {
                // An older version's file has no place for some: each alone then, the one refused named and left out (2027-01-02).
                File.Copy(source, start, true);
                foreach (var (tool, args) in Start(concrete, steel, dead, live))
                    try
                    {
                        engine = Engine(start);
                        Tool(engine, tool, args);
                        var r = EdbSave.Save(start, engine.Model, output);
                        if (!r.Written || r.Refused.Count > 0) throw new Exception(r.Refused.Count > 0 ? string.Join(" | ", r.Refused) : "nothing was written");
                        File.Move(output, start, true);
                    }
                    catch (Exception e)
                    {
                        firstRefused.Add("start " + tool);
                        File.AppendAllText(report, $"start\t{tool} {string.Concat(JsonSerializer.Serialize(args).Take(60))}\tREFUSED\t{(e.Message.Length > 500 ? e.Message[..500] : e.Message).Replace('\n', ' ')}\n");
                    }
            }
        }
        // Then what the longer list changes (EdbSingleChangeMore), each saved alone: one that is refused is named and left out.
        var refused = new List<string>(firstRefused);
        // Saved in one go where every one is written, which a large model needs (half a minute a save); each alone otherwise, to name the one that is not.
        var atOnce = false;
        if (ready is null)
            try
            {
                engine = Engine(start);
                foreach (var (_, tool, args) in EdbSingleChangeMore.Start(concrete, steel, dead, live)) Tool(engine, tool, EdbSingleChangeMore.InUnits(engine.Model, args(engine.Model)));
                if (EdbSave.Save(start, engine.Model, output) is { Written: true, Refused.Count: 0 }) { File.Move(output, start, true); atOnce = true; }
            }
            catch (Exception) { }
        foreach (var (name, tool, args) in ready is null && !atOnce ? EdbSingleChangeMore.Start(concrete, steel, dead, live) : [])
            try
            {
                engine = Engine(start);
                Tool(engine, tool, EdbSingleChangeMore.InUnits(engine.Model, args(engine.Model)));
                var r = EdbSave.Save(start, engine.Model, output);
                if (!r.Written || r.Refused.Count > 0) throw new Exception(r.Refused.Count > 0 ? string.Join(" | ", r.Refused) : "nothing was written");
                File.Move(output, start, true);
            }
            catch (Exception e) { refused.Add("first " + name); File.AppendAllText(report, $"start\t{name}\tREFUSED\t{(e.Message.Length > 500 ? e.Message[..500] : e.Message).Replace('\n', ' ')}\n"); }
        File.Copy(start, Path.Combine(folder, "start-kept.EDB"), true);
        var model = Engine(start).Model;

        var only = Environment.GetEnvironmentVariable("CPM_SINGLE_CHANGES_ONLY") is { Length: > 0 } o ? new System.Text.RegularExpressions.Regex(o) : null;
        var shard = Environment.GetEnvironmentVariable("CPM_SINGLE_CHANGES_SHARD") is { Length: > 0 } s ? s.Split('/').Select(int.Parse).ToArray() : [0, 1];
        var list = Changes(concrete, steel, dead, live).Concat(EdbSingleChangeMore.Changes(model, concrete, steel, dead, live).Select(c => (c.Part, c.Name, c.Tool, (object)EdbSingleChangeMore.InUnits(model, c.Args))))
            .Where((c, at) => at % shard[1] == shard[0]).Select(c => (Part: c.Item1, Name: c.Item2, Tool: c.Item3, Args: c.Item4))
            .Where(c => only?.IsMatch(c.Part + " " + c.Name) != false && !done.Contains(c.Part + "\t" + c.Name)).ToList();
        void Row(string part, string name, string state, string words)
        {
            if (state is not ("WRITTEN" or "SAME")) refused.Add(name);
            File.AppendAllText(report, $"{part}\t{name}\t{state}\t{(words.Length > 500 ? words[..500] : words).Replace('\n', ' ')}\n");
        }
        // One change made in the engine's model; false when the model has it already.
        bool Make((string Part, string Name, string Tool, object Args) c)
        {
            var before = Said(engine.Model);
            Tool(engine, c.Tool, c.Args);
            // A layered slab or wall is made of its layers, which its form asks for next.
            if (JsonSerializer.SerializeToElement(c.Args) is var said && said.TryGetProperty("modeling", out var modelling) && modelling.GetString() == "Layered")
                Tool(engine, "define_table_rows", new { table = (said.GetProperty("kind").GetString() == "wall" ? "Wall" : "Slab") + " Property Definitions - Layers", name = said.GetProperty("name").GetString(),
                    rows = new[] { new { LayerName = "Layer1", Distance = "0", Thickness = "200", ModelType = "Shell", NumIntPts = "2", Material = concrete, MatAng = "0", Behavior = "Directional", S11 = "Nonlinear", S22 = "Nonlinear", S12 = "Nonlinear" } } });
            return Said(engine.Model) != before;
        }
        var together = int.TryParse(Environment.GetEnvironmentVariable("CPM_SINGLE_CHANGES_TOGETHER"), out var n) ? n : 1;
        var groups = (list.Count + together - 1) / together;
        foreach (var few in Enumerable.Range(0, together > 1 ? groups : 0).Select(g => list.Where((_, k) => k % groups == g).ToList()).ToList())
        {
            try
            {
                engine = Engine(start);
                if (!few.All(Make)) continue;
                var r = EdbSave.Save(start, engine.Model, output);
                if (!r.Written || r.Refused.Count > 0 || r.Edits.Count < few.Count) continue;
                // What no save of the program shows is named change by change: those alone say which of the n it is.
                if (Environment.GetEnvironmentVariable("CPM_SINGLE_CHANGES_PROVEN") == "1" && EdbSave.NotProven(r.Edits).Count + (r.Unproven?.Count ?? 0) > 0) continue;
                foreach (var c in few) { Row(c.Part, c.Name, "WRITTEN", "together with " + string.Join("; ", few.Where(x => x != c).Select(x => x.Name))); list.Remove(c); }
            }
            catch (Exception) { } // each alone below, which says what is wrong with which
        }
        foreach (var c in list)
        {
            var (state, words) = ("REFUSED", "");
            try
            {
                engine = Engine(start);
                if (!Make(c)) (state, words) = ("SAME", "the model has it already");
                else
                {
                    var r = EdbSave.Save(start, engine.Model, output);
                    if (r.Written && r.Refused.Count == 0 && r.Edits.Count > 0) (state, words) = ("WRITTEN", (EdbSave.NotProven(r.Edits).Concat(r.Unproven ?? []).ToList() is { Count: > 0 } open ? "NOT PROVEN: " + string.Join(" ; ", open) + " ; " : "") + string.Join(" ; ", r.Edits));
                    else words = r.Refused.Count > 0 ? string.Join(" | ", r.Refused) : "nothing was written";
                }
            }
            catch (Exception e) { (state, words) = ("TOOL", e.Message.Split('\n')[0]); }
            // CPM_SINGLE_CHANGES_KEEP = a folder that keeps each file with an edit no save of ETABS shows, to open them there, and the list of them.
            if (Environment.GetEnvironmentVariable("CPM_SINGLE_CHANGES_KEEP") is { Length: > 0 } keep && state == "WRITTEN" && words.StartsWith("NOT PROVEN", StringComparison.Ordinal))
            {
                Directory.CreateDirectory(keep);
                var number = $"{(char)('A' + shard[0])}{Directory.GetFiles(keep, (char)('A' + shard[0]) + "*.EDB").Length + 1:000}";
                File.Copy(output, Path.Combine(keep, number + ".EDB"), true);
                File.AppendAllText(Path.Combine(keep, "list-" + shard[0] + ".tsv"), $"{number}\t{c.Part}\t{c.Name}\t{c.Tool}\t{JsonSerializer.Serialize(c.Args)}\t{words.Replace('\n', ' ')}\n");
            }
            Row(c.Part, c.Name, state, words);
        }
        if (refused.Count > 0) throw new Exception($"{refused.Count} changes are not written: {string.Join("; ", refused.Take(20))}");
    }

    static object Combo(string name, string type, string a, string b, string? was = null) =>
        new { name, was = was ?? name, type, cases = new[] { new { @case = a, factor = 1.2 }, new { @case = b, factor = 1.6 } } };
    static object NewCombo(string name, string type, string a, string b) =>
        new { name, type, cases = new[] { new { @case = a, factor = 1.2 }, new { @case = b, factor = 1.6 } } };
    static object Deck(string name, string type, string concrete, string steel, double depth) => new
    {
        name, deck_type = type, slab_material = concrete, deck_material = steel, slab_depth = depth, rib_depth = 75, rib_width_top = 175, rib_width_bottom = 125, rib_spacing = 300,
        shear_thickness = 1, unit_weight = 0.0001, stud_diameter = 19, stud_height = 150, stud_fu = 400,
    };
    static object Shell(string name, string kind, string type, string modeling, string material, double thickness) => type is "Ribbed" or "Waffle"
        ? new { name, kind, slab_type = type, modeling, thickness, material, overall_depth = 400, rib_width_top = 150, rib_width_bottom = 120, rib_spacing = 900, rib_spacing_2 = 1000 }
        : kind == "wall" ? new { name, kind, modeling, thickness, material } : new { name, kind, slab_type = type, modeling, thickness, material };
    static object Spring(string kind, string name, double v) => new { kind, name, values = kind switch { "point" => new { UX = v, UY = v, UZ = v, RX = v, RY = v, RZ = v }, "line" => (object)new { U1 = v, U2 = v, U3 = v, R1 = v }, _ => new { U1 = v, U2 = v, U3 = v } } };
    static object Accel(string direction, double factor, string function, double angle = 0, double arrival = 0) =>
        angle != 0 ? new { accel = direction, factor, function, angle } : arrival != 0 ? new { accel = direction, factor, function, arrival } : new { accel = direction, factor, function };
    static object Spectrum(string name, string modal, string combo, string direction, double damping, double eccentricity, params object[] loads) =>
        new { name, type = "Response Spectrum", modal_case = modal, modal_combo = combo, dir_combo = direction, damping, eccentricity, loads };
    static object History(string name, string type, string? modal, double damping, int steps, double size, params object[] loads) => modal is null
        ? new { name, type, damping, steps, step_size = size, loads } : new { name, type, modal_case = modal, damping, steps, step_size = size, loads };

    /// <summary>The definitions the model gets first, all of kinds that are written.</summary>
    static IEnumerable<(string Tool, object Args)> Start(string concrete, string steel, string dead, string live)
    {
        object[] loads = [new { pattern = dead, factor = 1.0 }];
        yield return ("define_function", new { kind = "spectrum", from = "points", name = "E-RS", points = new[] { new[] { 0, 0.3 }, new[] { 1, 0.5 }, new[] { 3, 0.2 } } });
        yield return ("define_function", new { kind = "history", from = "points", name = "E-TH", points = new[] { new[] { 0, 0 }, new[] { 1, 1 }, new[] { 2, 0 } } });
        yield return ("define_load_pattern", new { name = "E-SDL", type = "Super Dead", self_weight = 0 });
        yield return ("define_load_case", new { name = "E-LS", type = "Linear Static", loads });
        yield return ("define_load_case", new { name = "E-NL0", type = "Nonlinear Static", loads });
        yield return ("define_load_case", new { name = "E-NLPD", type = "Nonlinear Static", loads, initial_case = "E-NL0", geometric = "P-Delta" });
        yield return ("define_load_case", new { name = "E-EIGEN", type = "Modal - Eigen", max_modes = 12, min_modes = 3 });
        yield return ("define_load_case", Spectrum("E-RSX", "E-EIGEN", "CQC", "SRSS", 0.05, 0.05, Accel("U1", 9.80665, "E-RS")));
        yield return ("define_load_case", History("E-LDH", "Linear Direct History", null, 0.05, 20, 0.01, Accel("U1", 1, "E-TH")));
        yield return ("define_load_case", new { name = "E-BUCK", type = "Buckling", loads });
        yield return ("define_combination", NewCombo("E-ADD", "Linear Add", dead, live));
        yield return ("define_combination", NewCombo("E-ENV", "Envelope", dead, live));
        yield return ("define_combination", NewCombo("E-NEST", "Envelope", "E-ADD", "E-RSX"));
        yield return ("define_diaphragm", new { name = "E-D", semi_rigid = false });
        yield return ("define_link", new { name = "E-LINK", type = "LINEAR", dofs = new { U1 = new { stiffness = 5000 } } });
        foreach (var kind in new[] { "point", "line", "area" }) yield return ("define_spring", Spring(kind, "E-S" + kind, 1000));
        yield return ("define_shell_type", Shell("E-SLAB", "slab", "Slab", "ShellThin", concrete, 200));
        yield return ("define_shell_type", Shell("E-RIB", "slab", "Ribbed", "ShellThin", concrete, 100));
        yield return ("define_shell_type", Shell("E-WALL", "wall", "", "ShellThin", concrete, 250));
        yield return ("define_deck", Deck("E-DECK", "Filled", concrete, steel, 87.5));
    }

    static IEnumerable<(string Part, string Name, string Tool, object Args)> Changes(string concrete, string steel, string dead, string live)
    {
        const string N = "E-NEW";
        object[] loads = [new { pattern = dead, factor = 1.0 }];
        foreach (var t in new[] { "Linear Add", "Envelope", "Absolute Add", "SRSS", "Range Add" })
        {
            yield return (Cases, $"combination new {t}", "define_combination", NewCombo(N, t, dead, live));
            yield return (Cases, $"combination new {t} of combinations", "define_combination", NewCombo(N, t, "E-ENV", "E-RSX"));
            yield return (Cases, $"combination E-NEST changed to {t}", "define_combination", Combo("E-NEST", t, dead, live));
        }
        yield return (Cases, "combination E-ADD given other factors", "define_combination", new { name = "E-ADD", was = "E-ADD", type = "Linear Add", cases = new[] { new { @case = dead, factor = 1.35 }, new { @case = live, factor = 1.5 } } });

        (string, string, string, object) Case(string name, object args) => (Cases, "case " + name, "define_load_case", args);
        yield return Case("E-LS given other loads", new { name = "E-LS", type = "Linear Static", loads = new[] { new { pattern = live, factor = 2.0 } } });
        yield return Case("E-LS made nonlinear", new { name = "E-LS", type = "Nonlinear Static", loads });
        yield return Case("new linear static from a nonlinear case", new { name = N, type = "Linear Static", loads, initial_case = "E-NLPD" });
        foreach (var g in new[] { "None", "P-Delta", "P-Delta and Large Displacements" })
        {
            yield return Case($"new nonlinear static {g}", new { name = N, type = "Nonlinear Static", loads, geometric = g });
            yield return Case($"new nonlinear static {g} from another", new { name = N, type = "Nonlinear Static", loads, geometric = g, initial_case = "E-NL0" });
            yield return Case($"E-NLPD changed to {g} from zero", new { name = "E-NLPD", type = "Nonlinear Static", loads, geometric = g });
        }
        yield return Case("new eigen", new { name = N, type = "Modal - Eigen", max_modes = 20, min_modes = 2 });
        yield return Case("new eigen from a nonlinear case", new { name = N, type = "Modal - Eigen", max_modes = 20, min_modes = 2, initial_case = "E-NLPD" });
        yield return Case("E-EIGEN given other modes", new { name = "E-EIGEN", type = "Modal - Eigen", max_modes = 20, min_modes = 2 });
        object[] ritz = [new { accel = "U1", factor = 1.0 }, new { accel = "U2", factor = 1.0 }, new { pattern = dead, factor = 1.0 }];
        yield return Case("new Ritz", new { name = N, type = "Modal - Ritz", max_modes = 20, min_modes = 2, loads = ritz });
        yield return Case("E-EIGEN made Ritz", new { name = "E-EIGEN", type = "Modal - Ritz", max_modes = 20, min_modes = 2, loads = ritz });
        foreach (var c in new[] { "CQC", "SRSS", "ABS", "GMC", "NRC 10 Percent", "Double Sum" })
            yield return Case($"new spectrum, modes by {c}", Spectrum(N, "E-EIGEN", c, "SRSS", 0.05, 0.05, Accel("U1", 9.80665, "E-RS")));
        foreach (var c in new[] { "ABS", "CQC3" })
            yield return Case($"new spectrum, directions by {c}", Spectrum(N, "E-EIGEN", "CQC", c, 0.05, 0.05, Accel("U1", 9.80665, "E-RS"), Accel("U2", 9.80665, "E-RS")));
        yield return Case("E-RSX given another factor", Spectrum("E-RSX", "E-EIGEN", "CQC", "SRSS", 0.05, 0.05, Accel("U1", 5, "E-RS")));
        yield return Case("E-RSX given another damping", Spectrum("E-RSX", "E-EIGEN", "CQC", "SRSS", 0.03, 0.05, Accel("U1", 9.80665, "E-RS")));
        yield return Case("E-RSX given another eccentricity", Spectrum("E-RSX", "E-EIGEN", "CQC", "SRSS", 0.05, 0.1, Accel("U1", 9.80665, "E-RS")));
        yield return Case("E-RSX given a second direction", Spectrum("E-RSX", "E-EIGEN", "CQC", "SRSS", 0.05, 0.05, Accel("U1", 9.80665, "E-RS"), Accel("U2", 3, "E-RS")));
        foreach (var t in new[] { "Linear Modal History", "Nonlinear Modal History (FNA)", "Linear Direct History", "Nonlinear Direct History" })
        {
            var modal = t.Contains("Modal", StringComparison.Ordinal) ? "E-EIGEN" : null;
            yield return Case($"new {t}", History(N, t, modal, 0.05, 20, 0.01, Accel("U1", 1, "E-TH")));
            yield return Case($"new {t} with damping 0.03", History(N, t, modal, 0.03, 20, 0.01, Accel("U1", 1, "E-TH")));
            yield return Case($"new {t} with an arrival time", History(N, t, modal, 0.05, 20, 0.01, Accel("U1", 1, "E-TH", arrival: 0.5)));
            yield return Case($"new {t} at an angle", History(N, t, modal, 0.05, 20, 0.01, Accel("U1", 1, "E-TH", angle: 30)));
            yield return Case($"new {t} of a load pattern", History(N, t, modal, 0.05, 20, 0.01, new { pattern = dead, factor = 1.0, function = "E-TH" }));
        }
        yield return Case("E-LDH given other steps", History("E-LDH", "Linear Direct History", null, 0.05, 40, 0.02, Accel("U1", 1, "E-TH")));
        yield return Case("new buckling", new { name = N, type = "Buckling", loads, max_modes = 4 });
        yield return Case("new buckling from a nonlinear case", new { name = N, type = "Buckling", loads, initial_case = "E-NLPD" });
        yield return Case("E-BUCK given other modes", new { name = "E-BUCK", type = "Buckling", loads, max_modes = 4 });

        foreach (var t in new[] { "LINEAR", "DAMPER", "GAP", "HOOK", "PLASTIC (WEN)", "RUBBER ISOLATOR", "FRICTION ISOLATOR", "MULTILINEAR ELASTIC", "MULTILINEAR PLASTIC" })
        {
            object one = new { U1 = new { stiffness = 5.0, damping = 1.0 } }, all = new { U1 = new { stiffness = 5.0, damping = 1.0 }, U2 = new { stiffness = 6.0 }, U3 = new { stiffness = 7.0 }, R1 = new { stiffness = 8.0 }, R2 = new { stiffness = 9.0 }, R3 = new { stiffness = 10.0 } };
            yield return (Links, $"link new {t}, U1", "define_link", new { name = N, type = t, dofs = one });
            yield return (Links, $"link new {t}, all directions", "define_link", new { name = N, type = t, dofs = all });
            yield return (Links, $"link E-LINK changed to {t}", "define_link", new { name = "E-LINK", type = t, dofs = one });
        }
        foreach (var kind in new[] { "point", "line", "area" })
        {
            yield return (Links, $"spring new {kind}", "define_spring", Spring(kind, N, 3));
            yield return (Links, $"spring E-S{kind} given other stiffnesses", "define_spring", Spring(kind, "E-S" + kind, 3));
        }
        foreach (var t in new[] { "Dead", "Super Dead", "Live", "Reducible Live", "Roof Live", "Pattern Live", "Pattern Live - Auto", "Notional", "Seismic", "Seismic (Drift)", "Wind", "Snow", "Construction", "Prestress-Final", "Prestress-Transfer", "Temperature", "Other" })
        {
            yield return (Links, $"pattern new {t}", "define_load_pattern", new { name = N, type = t, self_weight = 0 });
            yield return (Links, $"pattern E-SDL changed to {t}", "define_load_pattern", new { name = "E-SDL", was = "E-SDL", type = t, self_weight = 1 });
        }
        foreach (var t in new[] { "spectrum", "history" })
            yield return (Links, $"function {t} given other points", "define_function", new { kind = t, name = t == "spectrum" ? "E-RS" : "E-TH", from = "points", points = new[] { new[] { 0.0, 0.4 }, new[] { 2.0, 0.1 } } });

        foreach (var t in new[] { "Slab", "Drop", "Stiff", "Ribbed", "Waffle", "Mat", "Footing" })
            foreach (var modeling in new[] { "ShellThin", "ShellThick", "Membrane", "Layered" })
            {
                var thickness = t is "Ribbed" or "Waffle" ? 100 : 300;
                yield return (Slabs, $"slab new {t} {modeling}", "define_shell_type", Shell(N, "slab", t, modeling, concrete, thickness));
                yield return (Slabs, $"slab E-SLAB changed to {t} {modeling}", "define_shell_type", Shell("E-SLAB", "slab", t, modeling, concrete, thickness));
            }
        yield return (Slabs, "slab E-RIB changed to a plain slab", "define_shell_type", Shell("E-RIB", "slab", "Slab", "ShellThin", concrete, 200));
        yield return (Slabs, "slab E-RIB given another thickness", "define_shell_type", Shell("E-RIB", "slab", "Ribbed", "ShellThin", concrete, 120));
        foreach (var modeling in new[] { "ShellThin", "ShellThick", "Membrane", "Layered" })
        {
            yield return (Slabs, $"wall new {modeling}", "define_shell_type", Shell(N, "wall", "", modeling, concrete, 300));
            yield return (Slabs, $"wall E-WALL changed to {modeling}", "define_shell_type", Shell("E-WALL", "wall", "", modeling, concrete, 300));
        }
        foreach (var t in new[] { "Filled", "Unfilled", "Solid Slab" })
        {
            yield return (Slabs, $"deck new {t}", "define_deck", Deck(N, t, concrete, steel, 90));
            yield return (Slabs, $"deck E-DECK changed to {t}", "define_deck", Deck("E-DECK", t, concrete, steel, 95));
        }
        yield return (Slabs, "diaphragm new semi-rigid", "define_diaphragm", new { name = N, semi_rigid = true });
        yield return (Slabs, "diaphragm E-D made semi-rigid", "define_diaphragm", new { name = "E-D", semi_rigid = true });
    }
}
