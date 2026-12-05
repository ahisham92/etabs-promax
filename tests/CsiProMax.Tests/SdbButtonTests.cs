using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.ProgramFiles;

/// <summary>
/// Every Engine command that changes the model, run on Ahmed's real SAP2000 models (Ahmed 2026-12-05: "it is revised
/// button by button"): the model is read from the .SDB, the command is run as the panel runs it, and Save must write
/// the change into the .SDB (no refusal, no .s2k), read back as the Engine has it. CPM_SAP_BUTTONS = the .SDB files,
/// separated by '|' (the pile model and D19011, not in the public repo).
/// </summary>
static class SdbButtonTests
{
    public static IEnumerable<(string, Action)> All()
    {
        foreach (var model in (Environment.GetEnvironmentVariable("CPM_SAP_BUTTONS") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries))
            foreach (var (tool, args) in Calls(model))
                if (Only is null || Only.Contains(tool))
                    yield return ($"sdb button: {tool} on {Path.GetFileName(model)} is saved into the .SDB", () => Run(model, tool, args));
    }

    static readonly Dictionary<string, (OfflineEtabs Engine, string Work)> Opened = new();

    /// <summary>CPM_SAP_BUTTON_TOOLS = only these commands, separated by ',' (to re-run the ones that failed).</summary>
    static readonly HashSet<string>? Only = Environment.GetEnvironmentVariable("CPM_SAP_BUTTON_TOOLS") is { Length: > 0 } only ? only.Split(',', StringSplitOptions.TrimEntries).ToHashSet() : null;

    static OfflineEtabs Fresh(string model, out string work)
    {
        work = Path.Combine(Path.GetTempPath(), "cpm-button-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
        File.Copy(model, work);
        var opened = ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read by CSI ProMax itself");
        return new OfflineEtabs(opened.Model);
    }

    static void Run(string model, string tool, string args)
    {
        var engine = Fresh(model, out var work);
        try
        {
            CsiProMax.Tools.ToolResult Call(string t, string json) =>
                new CsiProMax.Tools.ModelTool(CsiProMax.Assistant.Tools.HandModel.Tools[t]).Execute(new CsiProMax.ETABS.EtabsApp(engine), new CsiProMax.Tools.ToolArgs(JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!));
            // A command that needs a definition first gets it in the same copy (each command runs on a fresh copy).
            if (Before.TryGetValue(tool, out var before) && Call(before.Tool, before.Args) is { IsError: true } pre) throw new Exception($"{before.Tool} first failed: " + pre.Text[..Math.Min(300, pre.Text.Length)]);
            var result = Call(tool, args);
            var (text, failed) = (result.Text, result.IsError);
            // A form SAP2000 does not have (P-Delta Options, Live Load Reduction Factors, Spring Properties) answers so and changes nothing.
            if (failed && tool is "define_pdelta" or "set_live_load_reduction" or "define_spring" && text.Contains("SAP2000 has no", StringComparison.Ordinal)) return;
            if (failed) throw new Exception("the command failed: " + text[..Math.Min(400, text.Length)]);
            if (!engine.Unsaved && engine.Revision == 0) throw new Exception("the command changed nothing: " + text[..Math.Min(300, text.Length)]);
            engine.Save();
            if (!engine.LastSave.StartsWith("Saved", StringComparison.Ordinal)) throw new Exception("not saved: " + engine.LastSave);
            if (File.Exists(Path.ChangeExtension(work, ".s2k"))) throw new Exception("a .s2k was written");
        }
        finally { File.Delete(work); }
    }

    /// <summary>The definition a command uses, made first in the same copy: SAP2000 keeps a floor diaphragm only on the
    /// floors that use it, and a constraint is the joints' (button test, 2026-12-05).</summary>
    static readonly Dictionary<string, (string Tool, string Args)> Before = new()
    {
        ["assign_joint_constraint"] = ("define_constraint", """{"name":"BTN D2","type":"Diaphragm","axis":"Z"}"""),
        ["assign_diaphragm_data"] = ("define_diaphragm", """{"name":"BTN D1"}"""),
    };

    /// <summary>The commands, with arguments on objects the model has.</summary>
    static IEnumerable<(string Tool, string Args)> Calls(string model)
    {
        var e = Fresh(model, out var work);
        File.Delete(work);
        var m = e.Model;
        var frame = m.LineAssigns.First(a => a.Section is not null);
        var f = $"\"{frame.Label}@{frame.Story}\"";
        // A frame that is not a column (the Modeler keeps a column running upward; D19011's first frame is one).
        var beamAssign = m.LineAssigns.FirstOrDefault(x => x.Section is not null && m.Lines.FirstOrDefault(l => l.Label == x.Label) is { } ln && ln.Kind != CsiProMax.Model.LineKind.Column) ?? frame;
        var beam = $"\"{beamAssign.Label}@{beamAssign.Story}\"";
        var otherSection = m.LineAssigns.Select(a => a.Section).First(s => s is not null && s != frame.Section);
        var area = m.AreaAssigns.FirstOrDefault(a => a.Section is not null);
        var a = area is null ? null : $"\"{area.Label}@{area.Story}\"";
        var otherShell = area is null ? null : m.AreaAssigns.Select(x => x.Section).FirstOrDefault(s => s is not null && s != area.Section);
        var joint = m.PointAssigns.FirstOrDefault(p => string.IsNullOrEmpty(p.Restraint)) ?? m.PointAssigns.First();
        var j = $"\"{joint.Point}@{joint.Story}\"";
        var pattern = m.LoadPatterns[0].Name;
        // A case that runs now (the pile model's MODAL is set not to run already, so leaving it out changes nothing).
        var c = CsiProMax.Model.RunCases.List(m).FirstOrDefault(x => x.Run).Name ?? pattern;
        var story = frame.Story;
        var stories = m.Stories.Select(x => x.Name).ToList();
        var top = stories[^1];
        var pt = m.Points.First(p => p.Name == (m.Lines.FirstOrDefault(l => l.Label == frame.Label)?.PointI ?? m.Points[0].Name));
        var (x, y) = (pt.X, pt.Y);
        string N(double v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        var shell = otherShell ?? area?.Section ?? "NONE";
        var material = m.Materials.FirstOrDefault()?.Name ?? "";
        var mat = m.Materials.Select(q => q.Name).FirstOrDefault(n => n.Length > 0) ?? "";
        var groupName = "BTN GROUP";
        var concrete = m.Materials.FirstOrDefault(q => q.IsConcrete)?.Name ?? mat;
        var tendon = m.Materials.FirstOrDefault(q => q.Type.Equals("Tendon", StringComparison.OrdinalIgnoreCase))?.Name ?? mat;
        var zTop = m.Stories[0].Elevation + m.Stories.Skip(1).Sum(q => q.Height);
        var calls = new List<(string, string)>
        {
            ("set_section", $$$"""{"frames":[{{{f}}}],"section":"{{{otherSection}}}"}"""),
            ("set_supports", $$$"""{"type":"pinned","points":[{{{j}}}]}"""),
            ("set_supports", $$$"""{"type":"free","points":[{{{j}}}]}"""),
            ("add_load_pattern", """{"name":"BTN LIVE","type":"Live"}"""),
            ("add_load_pattern", """{"name":"BTN DEAD","type":"Dead","self_weight":0}"""),
            ("define_load_pattern", """{"name":"BTN OTHER","type":"Other","self_weight":0}"""),
            ("add_combination", $$$"""{"name":"BTN COMBO","cases":[{"case":"{{{pattern}}}","factor":1.4}]}"""),
            ("define_combination", $$$"""{"name":"BTN ENV","type":"Envelope","cases":[{"case":"{{{pattern}}}","factor":1}]}"""),
            ("set_loads", $$$"""{"frames":[{{{f}}}],"pattern":"{{{pattern}}}","value":2.5,"add":true}"""),
            ("assign_object_loads", $$$"""{"kind":"joint_force","pattern":"{{{pattern}}}","objects":[{{{j}}}],"values":{"F1":1,"F2":2,"F3":-3}}"""),
            ("assign_object_loads", $$$"""{"kind":"frame_point","pattern":"{{{pattern}}}","objects":[{{{f}}}],"values":{"value":20,"distance":0.5},"dir":"GRAV"}"""),
            ("assign_object_loads", $$$"""{"kind":"frame_temperature","pattern":"{{{pattern}}}","objects":[{{{f}}}],"values":{"temperature":20}}"""),
            ("define_frame_section", $$$"""{"name":"BTN B300X600","kind":"beam","depth":0.6,"width":0.3}"""),
            ("add_section", """{"name":"BTN C400X400","kind":"column","depth":0.4,"width":0.4}"""),
            ("define_frame_shape", $$$"""{"name":"BTN CIRC","shape":"Concrete Circle","material":"{{{concrete}}}","dims":{"D":0.5}}"""),
            ("define_shell_section", """{"name":"BTN SLAB250","kind":"slab","thickness":0.25}"""),
            ("define_material", """{"name":"BTN C40","fc":40000,"elastic_modulus":30000000,"unit_weight":25}"""),
            ("add_concrete", """{"name":"BTN C35","fc":35000,"elastic_modulus":28000000,"unit_weight":25}"""),
            ("define_group", $$$"""{"name":"{{{groupName}}}"}"""),
            ("assign_group_data", $$$"""{"group":"BTN GROUP2","objects":[{{{f}}}]}"""),
            ("assign_frame_data", $$$"""{"objects":[{{{f}}}],"angle":30}"""),
            ("assign_frame_data", $$$"""{"objects":[{{{f}}}],"cardinal":1}"""),
            ("assign_frame_data", $$$"""{"objects":[{{{f}}}],"offset_i":0.1,"offset_j":0.1,"rigid_zone":0.5}"""),
            ("assign_frame_data", $$$"""{"objects":[{{{f}}}],"modifiers":{"I2MOD":0.35,"I3MOD":0.35,"JMOD":0.5}}"""),
            ("assign_frame_data", $$$"""{"objects":[{{{f}}}],"release_i":["M3"],"release_j":["M3"]}"""),
            ("assign_joint_data", $$$"""{"objects":[{{{j}}}],"restraint":["UX","UY","UZ"]}"""),
            ("define_constraint", """{"name":"BTN D2","type":"Diaphragm","axis":"Z"}"""),
            ("assign_joint_constraint", $$$"""{"objects":[{{{j}}}],"constraint":"BTN D2"}"""),
            ("define_load_case", """{"name":"BTN MODAL","type":"Modal - Eigen","max_modes":20,"min_modes":1}"""),
            ("define_load_case", $$$"""{"name":"BTN LS","type":"Linear Static","loads":[{"pattern":"{{{pattern}}}","factor":1}]}"""),
            ("define_rebar_size", """{"name":"BTN 25","area":0.000491,"diameter":0.025}"""),
            ("define_mass_source", $$$"""{"name":"BTN MASS","elements":true,"added_mass":true}"""),
            ("define_spring", """{"kind":"point","name":"BTN SPR","values":{"UX":1000,"UY":1000,"UZ":5000}}"""),
            ("define_section_cut", $$$"""{"name":"BTN CUT","group":"ALL"}"""),
            ("define_function", """{"name":"BTN RS","kind":"spectrum","points":[[0,0.5],[1,1]]}"""),
            ("define_function", """{"name":"BTN TH","kind":"history","points":[[0,0],[1,1]]}"""),
            ("define_link", """{"name":"BTN LINK","type":"Linear","dofs":{"U1":{"stiffness":1000}}}"""),
            ("define_tendon_section", $$$"""{"name":"BTN TENDON","material":"{{{tendon}}}","strand_area":0.0001}"""),
            ("define_pdelta", $$$"""{"method":"non-iterative"}"""),
            ("set_live_load_reduction", """{"method":"None"}"""),
            ("set_load_cases_to_run", $$$"""{"not_run":["{{{c}}}"]}"""),
            ("add_joints", $$$"""{"points":[[{{{N(x + 0.5)}}},{{{N(y + 0.5)}}}]],"stories":["{{{top}}}"]}"""),
            ("add_frames_by_points", $$$"""{"frames":[[{{{N(x)}}},{{{N(y)}}},{{{N(zTop)}}},{{{N(x + 3)}}},{{{N(y)}}},{{{N(zTop)}}}]],"section":"{{{frame.Section}}}"}"""),
            ("add_columns", $$$"""{"points":[[{{{N(x + 0.25)}}},{{{N(y + 0.25)}}}]],"stories":["{{{top}}}"],"section":"{{{frame.Section}}}"}"""),
            ("add_beams", $$$"""{"lines":[[{{{N(x)}}},{{{N(y)}}},{{{N(x + 2)}}},{{{N(y)}}}]],"stories":["{{{top}}}"],"section":"{{{frame.Section}}}"}"""),
            ("add_braces", $$$"""{"braces":[[{{{N(x)}}},{{{N(y)}}},{{{N(x + 2)}}},{{{N(y)}}}]],"stories":["{{{top}}}"],"section":"{{{frame.Section}}}"}"""),
            ("add_areas_by_points", $$$"""{"areas":[[[{{{N(x)}}},{{{N(y)}}},{{{N(zTop)}}}],[{{{N(x + 2)}}},{{{N(y)}}},{{{N(zTop)}}}],[{{{N(x + 2)}}},{{{N(y + 2)}}},{{{N(zTop)}}}],[{{{N(x)}}},{{{N(y + 2)}}},{{{N(zTop)}}}]]],"section":"{{{shell}}}"}"""),
            ("add_slabs", $$$"""{"outlines":[[[{{{N(x)}}},{{{N(y)}}}],[{{{N(x + 2)}}},{{{N(y)}}}],[{{{N(x + 2)}}},{{{N(y + 2)}}}],[{{{N(x)}}},{{{N(y + 2)}}}]]],"stories":["{{{top}}}"],"section":"{{{shell}}}"}"""),
            ("add_walls", $$$"""{"lines":[[{{{N(x)}}},{{{N(y)}}},{{{N(x + 2)}}},{{{N(y)}}}]],"stories":["{{{top}}}"],"section":"{{{shell}}}"}"""),
            ("add_grids", """{"grids":[{"label":"BTN","direction":"X","coordinate":123.5}]}"""),
            ("move_objects", $$$"""{"objects":[{{{f}}}],"dx":0.1}"""),
            ("replicate_objects", $$$"""{"objects":[{{{f}}}],"mode":"linear","dx":0.5,"number":1}"""),
            ("divide_frames", $$$"""{"objects":[{{{beam}}}],"parts":2}"""),
            ("reverse_frames", $$$"""{"objects":[{{{beam}}}]}"""),
            ("delete_objects", $$$"""{"frames":[{{{f}}}]}"""),
            ("delete_definition", """{"kind":"combination","name":"__FIRST_COMBO__"}"""),
        };
        if (a is not null)
        {
            // Only where the model has another shell section to change to (the pile model has one).
            if (otherShell is not null) calls.Add(("set_section", $$$"""{"areas":[{{{a}}}],"section":"{{{shell}}}"}"""));
            calls.Add(("set_loads", $$$"""{"areas":[{{{a}}}],"pattern":"{{{pattern}}}","value":1.5,"add":true}"""));
            calls.Add(("assign_shell_data", $$$"""{"objects":[{{{a}}}],"modifiers":{"F11MOD":0.25,"F22MOD":0.25,"M11MOD":0.25,"M22MOD":0.25}}"""));
            // A diaphragm goes on a floor (D19011's first area is a wall).
            if (m.AreaAssigns.FirstOrDefault(x => m.Area(x.Label)?.Kind == CsiProMax.Model.AreaKind.Floor) is { } floor)
                calls.Add(("assign_diaphragm_data", $$$"""{"objects":["{{{floor.Label}}}@{{{floor.Story}}}"],"diaphragm":"BTN D1"}"""));
            calls.Add(("reverse_objects", $$$"""{"kind":"area","objects":[{{{a}}}]}"""));
            calls.Add(("delete_objects", $$$"""{"areas":[{{{a}}}]}"""));
        }
        var firstCombo = m.Combos.FirstOrDefault()?.Name;
        foreach (var (t, args) in calls)
        {
            if (args.Contains("__FIRST_COMBO__")) { if (firstCombo is not null) yield return (t, args.Replace("__FIRST_COMBO__", firstCombo)); continue; }
            yield return (t, args);
        }
    }
}

static class SdbButtonList
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_LIST_BUTTONS") is not { Length: > 0 } path) yield break;
        yield return ("list the Engine's model-changing commands", () =>
            File.WriteAllLines(path, CsiProMax.Assistant.Tools.HandModel.Tools.Values.Where(t => t.Ask != CsiProMax.Assistant.Tools.Ask.Never)
                .OrderBy(t => t.Name).Select(t => t.Name + "\t" + t.Ask + "\t" + System.Text.RegularExpressions.Regex.Replace(t.Schema ?? "", @"\s+", " "))));
    }
}
