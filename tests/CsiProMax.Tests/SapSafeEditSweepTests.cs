using System.Globalization;
using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Every drawing and edit an engineer makes on objects, each alone on a fresh copy of one small model, saved into the
/// SAP2000 and the SAFE file and read back (Ahmed 2027-01-01: no refusal left in SAP2000 and SAFE either). The model is
/// built here from the file each program starts with, so the test needs no outside file. CPM_SWEEP_REPORT=a file
/// writes what each edit answered; CPM_SWEEP_KEEP=a folder keeps each saved file for the program to open. CPM_SWEEP_START=a real
/// SAFE file: the model is drawn into a copy of it instead, so each edit is tried in the version that file has (2027-01-02).
/// </summary>
static class SapSafeEditSweepTests
{
    const double Y0 = 20; // the objects each edit takes stand clear of each other, in rows from here

    static string N(double v) => v.ToString("R", CultureInfo.InvariantCulture);
    static string J(object o) => JsonSerializer.Serialize(o);
    static void Do(OfflineEtabs link, string tool, object args) => HandModel.Tools[tool].Invoke(JsonDocument.Parse(args as string ?? J(args)).RootElement, link);

    static double[] A(params double[] v) => v;

    /// <summary>The names label@story of the frame between two points in space, either way round.</summary>
    static string F(StructuralModel m, double x1, double y1, double z1, double x2, double y2, double z2)
    {
        static bool Same(Xyz p, double x, double y, double z) => Math.Abs(p.X - x) + Math.Abs(p.Y - y) + Math.Abs(p.Z - z) < 1e-5;
        var f = Physical.Frames(m).FirstOrDefault(f => Same(f.I, x1, y1, z1) && Same(f.J, x2, y2, z2) || Same(f.J, x1, y1, z1) && Same(f.I, x2, y2, z2));
        return f is null ? throw new Exception($"no frame from ({x1}, {y1}, {z1}) to ({x2}, {y2}, {z2})") : $"{f.Label}@{f.Story}";
    }

    /// <summary>The area with these corners, in any order.</summary>
    static string S(StructuralModel m, params double[][] corners)
    {
        var a = Physical.Areas(m).FirstOrDefault(a => a.Corners.Count == corners.Length && corners.All(c => a.Corners.Any(p => Math.Abs(p.X - c[0]) + Math.Abs(p.Y - c[1]) + Math.Abs(p.Z - c[2]) < 1e-5)));
        return a is null ? throw new Exception("no such area") : $"{a.Label}@{a.Story}";
    }

    static double[][] Rect(double x, double y, double w, double d, double z) => [A(x, y, z), A(x + w, y, z), A(x + w, y + d, z), A(x, y + d, z)];
    static double[][] Wall(double x, double y, double w, double z0, double z1) => [A(x, y, z0), A(x + w, y, z0), A(x + w, y, z1), A(x, y, z1)];

    static OfflineEtabs Build(string program, string file, bool into = false)
    {
        var link = into ? new OfflineEtabs((ProgramModelOpen.ReadItself(file) ?? throw new Exception("not read by CSI ProMax itself")).Model) : new OfflineEtabs();
        var safe = program == "safe";
        var real = safe && Environment.GetEnvironmentVariable("CPM_SWEEP_START") is { Length: > 0 } given ? given : null;
        if (real is not null)
        {
            File.Copy(real, file, true);
            File.SetAttributes(file, FileAttributes.Normal);
            link = new OfflineEtabs((ProgramModelOpen.ReadItself(file) ?? throw new Exception("not read by CSI ProMax itself")).Model);
            link.ShowIn(new CsiProMax.Model.Units { Force = "kN", Length = "m", Temperature = "C" });
            link.Edit(m => { m.Stories[0].Elevation = 0; foreach (var st in m.Stories.Skip(1)) st.Height = 3; return 0; });
        }
        else if (into) link.ShowIn(new CsiProMax.Model.Units { Force = "kN", Length = "m", Temperature = "C" });
        else ModelerTools.All.Single(x => x.Name == "new_model").Run(JsonDocument.Parse($$"""{"title":"S","program":"{{program}}","template":"empty"}""").RootElement, link);
        if (into) Do(link, "define_stories", new { base_elevation = 0, stories = Enumerable.Range(1, 3).Select(k => new { name = "SW" + k, height = 3 }) });
        else while (link.Model.Stories.Count < 4) link.Edit(m => { m.AddStory("Story" + m.Stories.Count, 3); return 0; });
        if (into) Do(link, "define_material", new { name = "SWMAT", fc = 30000, elastic_modulus = 25000000, unit_weight = 25, poisson = 0.2 });
        var mat = into ? "SWMAT" : link.Model.Materials.First(x => x.Type.Equals("Concrete", StringComparison.OrdinalIgnoreCase)).Name;
        Do(link, "add_section", $$"""{"name":"SWB","kind":"beam","depth":0.6,"width":0.3,"material":"{{mat}}"}""");
        Do(link, "add_section", $$"""{"name":"SWC","kind":"column","depth":0.5,"width":0.5,"material":"{{mat}}"}""");
        Do(link, "define_shell_section", $$"""{"name":"SWS","kind":"slab","thickness":0.2,"material":"{{mat}}"}""");
        Do(link, "define_shell_section", $$"""{"name":"SWW","kind":"wall","thickness":0.3,"material":"{{mat}}"}""");
        void Frame(double[] at, string section) => Do(link, "add_frames_by_points", new { frames = new[] { at }, section });
        void Area(double[][] at, string section) => Do(link, "add_areas_by_points", new { areas = new[] { at }, section, wall_section = section });
        // Row 0, Y0: beams of 6 m on the first story. Row 1: columns and braces. Row 2: floors. Row 3: walls.
        for (var k = 0; k < 7; k++) Frame(A(k * 10, Y0, 3, k * 10 + 6, Y0, 3), "SWB");
        foreach (var k in new[] { 0, 1, 2, 3 }) { Frame(A(k * 20, Y0 + 5, 3, k * 20 + 6, Y0 + 5, 3), "SWB"); Frame(A(k * 20 + 6, Y0 + 5, 3, k * 20 + 12, Y0 + 5, 3), "SWB"); }
        for (var k = 0; k < 4; k++) Frame(A(k * 10, Y0 + 10, 0, k * 10, Y0 + 10, 3), "SWC");
        Frame(A(40, Y0 + 10, 0, 40, Y0 + 10, 3), "SWC"); Frame(A(40, Y0 + 10, 3, 40, Y0 + 10, 6), "SWC");
        Frame(A(50, Y0 + 10, 0, 50, Y0 + 10, 6), "SWC");
        Frame(A(60, Y0 + 10, 0, 64, Y0 + 10, 3), "SWB");
        Area(Rect(0, Y0 + 15, 6, 6, 3), "SWS");
        Area([A(10, Y0 + 15, 3), A(16, Y0 + 15, 3), A(10, Y0 + 21, 3)], "SWS");
        Area([A(20, Y0 + 15, 3), A(26, Y0 + 15, 3), A(28, Y0 + 18, 3), A(26, Y0 + 21, 3), A(20, Y0 + 21, 3)], "SWS");
        Area(Rect(30, Y0 + 15, 6, 6, 3), "SWS"); Area(Rect(36, Y0 + 15, 6, 6, 3), "SWS");
        for (var k = 0; k < 3; k++) Area(Wall(k * 10, Y0 + 25, 6, 0, 3), "SWW");
        Area(Wall(30, Y0 + 25, 6, 0, 3), "SWW"); Area(Wall(30, Y0 + 25, 6, 3, 6), "SWW");
        var m0 = link.Model;
        var dead = m0.LoadPatterns[0].Name;
        string B(int k) => F(link.Model, k * 10, Y0, 3, k * 10 + 6, Y0, 3);
        void Load(string frame, string kind, object values) => Do(link, "assign_object_loads", new { kind, pattern = dead, objects = new[] { frame }, values, dir = "GRAV" });
        Load(B(1), "frame_point", new { value = 10, distance = 0.3 });
        Load(B(2), "frame_trapezoid", new { start = 2, end = 8, from = 0.2, to = 0.9 });
        Load(B(0), "frame_uniform", new { value = 5 });
        Load(F(m0, 20, Y0 + 5, 3, 26, Y0 + 5, 3), "frame_point", new { value = 10, distance = 0.5 });
        Load(F(m0, 40, Y0 + 5, 3, 46, Y0 + 5, 3), "frame_uniform", new { value = 5 });
        Load(F(m0, 10, Y0 + 10, 0, 10, Y0 + 10, 3), "frame_trapezoid", new { start = 2, end = 8, from = 0.2, to = 0.9 });
        Do(link, "assign_frame_data", new { objects = new[] { B(4) }, angle = 30, cardinal = 8 });
        Do(link, "assign_frame_data", new { objects = new[] { B(5) }, release_i = new[] { "M3" }, offset_i = 0.2, offset_j = 0.3, rigid_zone = 0.5 });
        Do(link, "set_loads", new { areas = new[] { S(m0, Rect(0, Y0 + 15, 6, 6, 3)) }, pattern = dead, value = 3 });
        Do(link, "set_supports", """{"type":"fixed","at_base":true}""");
        var hinges = Environment.GetEnvironmentVariable("CPM_SWEEP_NO_HINGES") is null; // without, to see which part a program stops at
        if (!safe)
        {
            if (hinges) Do(link, "assign_frame_data", $$"""{"objects":["{{B(3)}}"],"hinges":[{"at":0.1,"dof":"M3"},{"at":0.9,"dof":"M3"}]}""");
            if (hinges) Do(link, "assign_frame_data", $$"""{"objects":["{{F(m0, 60, Y0 + 5, 3, 66, Y0 + 5, 3)}}"],"hinges":[{"at":0.1,"dof":"M3"}]}""");
            Do(link, "define_link", """{"name":"SWL","type":"Linear","dofs":{"U1":{"stiffness":1000}}}""");
            Do(link, "draw_sap_object", $$"""{"kind":"link","name":"L1","property":"SWL","points":[[0,{{N(Y0 + 30)}},3],[2,{{N(Y0 + 30)}},3]]}""");
            Do(link, "draw_sap_object", $$"""{"kind":"link","name":"L2","property":"SWL","points":[[4,{{N(Y0 + 30)}},3],[6,{{N(Y0 + 30)}},3]]}""");
            Do(link, "set_curve", $$"""{"object":"{{B(6)}}","type":"Circular Arc - 3rd Point Coords","through":[[63,{{N(Y0 + 1)}},3]]}""");
            Do(link, "define_table_rows", $$"""{"table":"Solid Property Definitions","name":"SWSOL","rows":[{"Material":"{{mat}}"}]}""");
            string c(double x, double y, double z) => $"[{N(20 + x)},{N(Y0 + 30 + y)},{N(z)}]";
            Do(link, "draw_sap_object", $$"""{"kind":"solid","name":"SO1","points":[{{c(0, 0, 0)}},{{c(1, 0, 0)}},{{c(0, 1, 0)}},{{c(1, 1, 0)}},{{c(0, 0, 1)}},{{c(1, 0, 1)}},{{c(0, 1, 1)}},{{c(1, 1, 1)}}]}""");
        }
        if (real is not null)
        {
            if (link.SaveIntoOpenedFile() is var was && was?.StartsWith("Saved", StringComparison.Ordinal) != true) throw new Exception("the start model: " + was?.Replace("; ", "\n"));
            return link;
        }
        try { if (!into) link.SaveAsProgramFile(file); else if (link.SaveIntoOpenedFile() is var said && said?.StartsWith("Saved", StringComparison.Ordinal) != true) throw new Exception(said); } catch (Exception ex) { throw new Exception("the start model: " + ex.Message.Replace("; ", "\n"), ex); }
        return link;
    }

    /// <summary>The edits: name, and what it does on the opened model.</summary>
    static IEnumerable<(string Name, Action<OfflineEtabs> Edit)> Edits(string program)
    {
        var safe = program == "safe";
        string B(StructuralModel m, int k) => F(m, k * 10, Y0, 3, k * 10 + 6, Y0, 3);
        string C(StructuralModel m, int k) => F(m, k * 10, Y0 + 10, 0, k * 10, Y0 + 10, 3);
        string Pair(StructuralModel m, int k, int part) => F(m, k * 20 + 6 * part, Y0 + 5, 3, k * 20 + 6 * part + 6, Y0 + 5, 3);
        string Brace(StructuralModel m) => F(m, 60, Y0 + 10, 0, 64, Y0 + 10, 3);
        string Long(StructuralModel m) => F(m, 50, Y0 + 10, 0, 50, Y0 + 10, 6);
        string Slab(StructuralModel m) => S(m, Rect(0, Y0 + 15, 6, 6, 3));
        (string, Action<OfflineEtabs>) On(string name, string tool, Func<StructuralModel, object> args) => (name, l => Do(l, tool, args(l.Model)));
        string[] kinds = ["with a uniform load", "with a point load", "with a trapezoid load", "with hinges", "turned", "with releases and end offsets", "curved"];

        // Areas and frames without a section, and of every shape.
        foreach (var (what, at) in new (string, double[][])[]
        {
            ("a level rectangle", Rect(0, 60, 6, 6, 3)), ("a level triangle", [A(0, 60, 3), A(6, 60, 3), A(0, 66, 3)]), ("an upright rectangle", Wall(0, 60, 6, 0, 3)),
            ("an upright triangle", [A(0, 60, 0), A(6, 60, 0), A(0, 60, 3)]), ("an upright area with sloping sides", [A(0, 60, 0), A(6, 60, 0), A(5, 60, 3), A(1, 60, 3)]),
            ("an upright area over two stories", Wall(0, 60, 6, 0, 6)), ("an upright area of five corners", [A(0, 60, 0), A(6, 60, 0), A(6, 60, 3), A(3, 60, 6), A(0, 60, 3)]),
            ("a ramp", [A(0, 60, 0), A(0, 66, 0), A(6, 66, 3), A(6, 60, 3)]), ("a ramp of three corners", [A(0, 60, 0), A(0, 66, 0), A(6, 63, 3)]),
            ("an area between levels", Rect(0, 60, 6, 6, 4.3)), ("a wall from between levels", Wall(0, 60, 6, 1, 3)),
        })
            foreach (var section in new[] { "None", "S" })
                yield return On($"draw {what}, {(section == "S" ? "with" : "without")} a section", "add_areas_by_points", _ => new { areas = new[] { at }, section = section == "S" ? "SWS" : "None", wall_section = section == "S" ? "SWW" : "None" });
        foreach (var (what, at) in new (string, double[])[]
        {
            ("a beam", A(0, 60, 3, 6, 60, 3)), ("a brace", A(0, 60, 0, 6, 60, 3)), ("a column", A(0, 60, 0, 0, 60, 3)), ("a column over two stories", A(0, 60, 0, 0, 60, 6)),
            ("a beam between levels", A(0, 60, 4.3, 6, 60, 4.3)), ("a column from between levels", A(0, 60, 1, 0, 60, 3)), ("a sloping beam", A(0, 60, 3, 6, 60, 3.5)), ("a column drawn downwards", A(0, 60, 3, 0, 60, 0)),
        })
            foreach (var section in new[] { "None", "SWB" })
                yield return On($"draw {what}, {(section == "None" ? "without" : "with")} a section", "add_frames_by_points", _ => new { frames = new[] { at }, section });

        // Divide, reverse, join.
        for (var k = 0; k < 7; k++)
        {
            var (n, kind) = (k, kinds[k]);
            if (safe && (k is 3 or 6)) continue;
            yield return On($"divide a beam {kind} in two", "divide_frames", m => new { objects = new[] { B(m, n) }, parts = 2 });
            yield return On($"reverse a beam {kind}", "reverse_frames", m => new { objects = new[] { B(m, n) } });
        }
        yield return On("divide a beam in five", "divide_frames", m => new { objects = new[] { B(m, 0) }, parts = 5 });
        yield return On("divide a column in two", "divide_frames", m => new { objects = new[] { C(m, 0) }, parts = 2 });
        yield return On("divide a column with a trapezoid load in two", "divide_frames", m => new { objects = new[] { C(m, 1) }, parts = 2 });
        yield return On("divide a brace in two", "divide_frames", m => new { objects = new[] { Brace(m) }, parts = 2 });
        yield return On("divide a column over two stories at the levels", "divide_frames", m => new { objects = new[] { Long(m) }, levels = true });
        yield return On("reverse a column", "reverse_frames", m => new { objects = new[] { C(m, 0) } });
        yield return On("reverse a column with a trapezoid load", "reverse_frames", m => new { objects = new[] { C(m, 1) } });
        yield return On("reverse a brace", "reverse_frames", m => new { objects = new[] { Brace(m) } });
        foreach (var (k, kind) in new[] { (0, "plain"), (1, "one with a point load"), (2, "one with a uniform load"), (3, "one with hinges") })
            yield return On($"join two beams, {kind}", "join_frames", m => new { objects = new[] { Pair(m, k, 0), Pair(m, k, 1) } });
        yield return On("join two columns", "join_frames", m => new { objects = new[] { F(m, 40, Y0 + 10, 0, 40, Y0 + 10, 3), F(m, 40, Y0 + 10, 3, 40, Y0 + 10, 6) } });

        // Move, copy, reshape, align, merge.
        foreach (var (what, o) in new (string, Func<StructuralModel, string>)[] { ("a beam", m => B(m, 1)), ("a beam with hinges", m => B(m, 3)), ("a curved beam", m => B(m, 6)), ("a column", m => C(m, 0)), ("a brace", Brace), ("a floor", Slab), ("a floor of five corners", m => Five(m)), ("a wall", m => S(m, Wall(0, Y0 + 25, 6, 0, 3))) })
        {
            if (safe && (what.Contains("hinges") || what.Contains("curved"))) continue;
            yield return On($"move {what} in plan", "move_objects", m => new { objects = new[] { o(m) }, dx = 1.3, dy = 0.7 });
            yield return On($"move {what} up a story", "move_objects", m => new { objects = new[] { o(m) }, dz = 3 });
            yield return On($"move {what} up by part of a story", "move_objects", m => new { objects = new[] { o(m) }, dz = 1.2 });
            yield return On($"copy {what} in plan", "replicate_objects", m => new { objects = new[] { o(m) }, mode = "linear", dx = 0, dy = 80, number = 2 });
            yield return On($"copy {what} up by part of a story", "replicate_objects", m => new { objects = new[] { o(m) }, mode = "linear", dx = 0, dy = 80, dz = 1.2, number = 1 });
            yield return On($"copy {what} turned", "replicate_objects", m => new { objects = new[] { o(m) }, mode = "radial", cx = -50, cy = -50, angle = 30, number = 1 });
            yield return On($"copy {what} mirrored", "replicate_objects", m => new { objects = new[] { o(m) }, mode = "mirror", x1 = -50, y1 = 0, x2 = -50, y2 = 1 });
            yield return On($"delete {what}", "delete_objects", m => o(m) is var n && (what.Contains("floor") || what.Contains("wall")) ? new { frames = Array.Empty<string>(), areas = new[] { n } } : new { frames = new[] { n }, areas = Array.Empty<string>() });
        }
        yield return On("reshape a beam's end", "reshape_object", m => new { @object = B(m, 1), from = A(16, Y0), to = A(17, Y0 + 1) });
        yield return On("reshape a beam's end onto another joint", "reshape_object", m => new { @object = B(m, 1), from = A(16, Y0), to = A(20, Y0) });
        if (!safe) yield return On("reshape a curved beam's end", "reshape_object", m => new { @object = B(m, 6), from = A(66, Y0), to = A(67, Y0 + 1) });
        if (!safe) yield return On("reshape a beam with hinges", "reshape_object", m => new { @object = B(m, 3), from = A(36, Y0), to = A(37, Y0 + 1) });
        yield return On("reshape a brace's top", "reshape_object", m => new { @object = Brace(m), from = A(64, Y0 + 10), to = A(65, Y0 + 11) });
        yield return On("reshape a column", "reshape_object", m => new { @object = C(m, 0), from = A(0, Y0 + 10), to = A(1, Y0 + 11) });
        yield return On("reshape a floor's corner", "reshape_object", m => new { @object = Slab(m), from = A(6, Y0 + 21), to = A(7, Y0 + 22) });
        yield return On("reshape a floor's corner onto a joint", "reshape_object", m => new { @object = Slab(m), from = A(6, Y0 + 15), to = A(10, Y0 + 15) });
        yield return On("reshape a wall's end at the base", "reshape_object", m => new { @object = S(m, Wall(0, Y0 + 25, 6, 0, 3)), from = A(6, Y0 + 25), to = A(7, Y0 + 25) });
        yield return On("reshape a wall of a stack", "reshape_object", m => new { @object = S(m, Wall(30, Y0 + 25, 6, 0, 3)), from = A(36, Y0 + 25), to = A(37, Y0 + 25) });
        yield return On("align two floor corners", "align_joints", m => new { mode = "x", joints = new object[] { new object[] { 6, Y0 + 15, Story(m, 3) }, new object[] { 6, Y0 + 21, Story(m, 3) } }, value = 7 });
        yield return On("align a column's top", "align_joints", m => new { mode = "x", joints = new object[] { new object[] { 0, Y0 + 10, Story(m, 3) } }, value = 0.5 });
        yield return On("trim a beam", "align_joints", m => new { mode = "trim", objects = new[] { B(m, 0) }, boundary = F(m, 0, Y0, 3, 6, Y0, 3) == "" ? "" : AddCross(m) });
        yield return On("merge two joints of two beams", "merge_joints", m => new { joints = new[] { P(m, 6, Y0), P(m, 10, Y0) }, tolerance = 4.5 });
        yield return On("merge two corners of a floor", "merge_joints", m => new { joints = new[] { P(m, 6, Y0 + 15), P(m, 10, Y0 + 15) }, tolerance = 4.5 });
        yield return On("divide a floor in two", "replace_floors", m => new { objects = new[] { Slab(m) }, outlines = new[] { new[] { A(0, Y0 + 15), A(3, Y0 + 15), A(3, Y0 + 21), A(0, Y0 + 21) }, new[] { A(3, Y0 + 15), A(6, Y0 + 15), A(6, Y0 + 21), A(3, Y0 + 21) } } });
        yield return On("merge two floors", "replace_floors", m => new { objects = new[] { S(m, Rect(30, Y0 + 15, 6, 6, 3)), S(m, Rect(36, Y0 + 15, 6, 6, 3)) }, outlines = new[] { new[] { A(30, Y0 + 15), A(42, Y0 + 15), A(42, Y0 + 21), A(30, Y0 + 21) } } });
        yield return On("round a floor's corner", "replace_floors", m => new { objects = new[] { Slab(m) }, outlines = new[] { new[] { A(0, Y0 + 15), A(6, Y0 + 15), A(6, Y0 + 20), A(5.7, Y0 + 20.7), A(5, Y0 + 21), A(0, Y0 + 21) } } });
        yield return On("relabel every object", "relabel_objects", m => new { all = true });
        yield return On("reverse a floor's local 3", "reverse_objects", m => new { kind = "area", objects = new[] { Slab(m) } });
        yield return On("give a floor no section", "set_section", m => new { areas = new[] { Slab(m) }, section = "None" });
        yield return On("give a beam no section", "set_section", m => new { frames = new[] { B(m, 1) }, section = "None" });
        if (!safe) yield return On("curve a beam", "set_curve", m => safe ? $$"""{"object":"{{B(m, 0)}}","type":"Circular Curve","through":[[3,{{N(Y0 + 1)}}]]}""" : $$"""{"object":"{{B(m, 0)}}","type":"Circular Arc - 3rd Point Coords","through":[[3,{{N(Y0 + 1)}},3]]}""");
        if (!safe) yield return On("make a curved beam straight", "set_curve", m => $$"""{"object":"{{B(m, 6)}}","type":"{{(safe ? "Straight Line" : "Straight Frame")}}"}""");
        yield return On("draw a joint", "add_joints", m => new { points = new[] { A(1, 60) }, stories = new[] { Story(m, 3) } });

        if (safe)
        {
            foreach (var (what, at) in new (string, double[][])[] { ("four corners", [A(1, Y0 + 16), A(2, Y0 + 16), A(2, Y0 + 17), A(1, Y0 + 17)]), ("three corners", [A(1, Y0 + 16), A(2, Y0 + 16), A(1, Y0 + 17)]), ("five corners", [A(1, Y0 + 16), A(2, Y0 + 16), A(2.5, Y0 + 16.5), A(2, Y0 + 17), A(1, Y0 + 17)]), ("four corners drawn clockwise", [A(1, Y0 + 17), A(2, Y0 + 17), A(2, Y0 + 16), A(1, Y0 + 16)]), ("at a floor corner", [A(0, Y0 + 15), A(1, Y0 + 15), A(1, Y0 + 16), A(0, Y0 + 16)]) })
                yield return On($"draw an opening of {what}", "draw_opening", m => new { name = "OP1", story = Story(m, 3), points = at });
            yield return On("draw an opening in a wall", "add_wall_openings", m => new { openings = new[] { new { wall = S(m, Wall(0, Y0 + 25, 6, 0, 3)), from = 1, sill = 1, width = 1, height = 1 } } });
            yield return On("draw an opening at a wall's bottom", "add_wall_openings", m => new { openings = new[] { new { wall = S(m, Wall(0, Y0 + 25, 6, 0, 3)), from = 1, sill = 0, width = 1, height = 2 } } });
            yield return On("make a floor an opening", "assign_shell_data", m => new { objects = new[] { Slab(m) }, opening = true });
            yield return On("make a wall of a stack an opening", "assign_shell_data", m => new { objects = new[] { S(m, Wall(30, Y0 + 25, 6, 0, 3)) }, opening = true });
            yield return On("divide a wall for an opening", "add_wall_openings", m => new { openings = new[] { new { wall = S(m, Wall(0, Y0 + 25, 6, 0, 3)), from = 1, sill = 1, width = 1, height = 1 } } });
            yield return On("draw a tendon", "draw_tendon", m => new { name = "T1", story = Story(m, 3), points = new[] { A(0, Y0 + 18), A(6, Y0 + 18) }, strands = 4 });
            yield return On("draw a strip", "define_strip", m => new { name = "CSA1", layer = "A", points = new[] { A(0, Y0 + 18), A(6, Y0 + 18) }, width_left = 1, width_right = 1, design_type = "Column" });
            yield return On("draw a bent strip", "define_strip", m => new { name = "CSA1", layer = "A", points = new[] { A(0, Y0 + 16), A(3, Y0 + 18), A(6, Y0 + 18) }, width_left = 1, width_right = 1, design_type = "Column" });
            yield return On("draw slab rebar", "draw_slab_rebar", m => new { name = "R1", story = Story(m, 3), from = A(0, Y0 + 18), to = A(6, Y0 + 18), width_left = 1, width_right = 1, vertical_offset = -0.05, total_bars = 5 });
        }
        else
        {
            yield return On("draw a link downwards", "draw_sap_object", _ => """{"kind":"link","name":"L9","property":"SWL","points":[[0,60,3],[0,60,2]]}""");
            yield return On("draw a one joint link", "draw_sap_object", _ => """{"kind":"link","name":"L9","property":"SWL","points":[[0,60,3]]}""");
            yield return On("delete the first of two links", "draw_sap_object", _ => """{"kind":"link","delete":true,"objects":["L1"]}""");
            yield return On("delete the last of two links", "draw_sap_object", _ => """{"kind":"link","delete":true,"objects":["L2"]}""");
            yield return On("reverse a link", "reverse_objects", _ => """{"kind":"link","objects":["L1"]}""");
            yield return On("move a link's end", "reshape_object", _ => new { kind = "link", @object = "L1", from = A(2, Y0 + 30, 3), to = A(3, Y0 + 30) });
            yield return On("move a link's end onto another joint", "reshape_object", _ => new { kind = "link", @object = "L1", from = A(2, Y0 + 30, 3), to = A(4, Y0 + 30) });
            yield return On("move a solid's corner", "reshape_object", _ => new { kind = "solid", @object = "SO1", from = A(21, Y0 + 31, 1), to = A(21.5, Y0 + 31.5) });
            yield return On("delete a solid", "draw_sap_object", _ => """{"kind":"solid","delete":true,"objects":["SO1"]}""");
            yield return On("draw a tapered solid", "draw_sap_object", _ => """{"kind":"solid","name":"S9","points":[[0,60,0],[2,60,0],[0,62,0],[2,62,0],[0.5,60.5,1],[1.5,60.5,1],[0.5,61.5,1],[1.5,61.5,1]]}""");
                yield return On("turn a floor into solids", "convert_areas_to_solids", m => new { areas = new[] { Slab(m) } });
            yield return On("extrude a floor to solids upwards", "extrude_areas_to_solids", m => new { areas = new[] { Slab(m) }, mode = "linear", dx = 0, dy = 0, dz = 1, number = 2, delete_source = true });
            yield return On("extrude a floor to solids about an axis", "extrude_areas_to_solids", m => new { areas = new[] { Slab(m) }, mode = "radial", axis = "Y", cx = -5, cy = 0, cz = 0, angle = 10, number = 2 });
            yield return On("extrude points to frames", "extrude_along_path", _ => """{"what":"points","points":[[0,60,1]],"path":[[0,0,0],[1,0,0.5],[2,1,1]],"section":"SWB"}""");
            yield return On("extrude lines to areas", "extrude_along_path", _ => """{"what":"lines","lines":[[0,60,1,0,62,1]],"path":[[0,0,0],[1,0,0.5],[2,0,1.2]],"section":"SWS"}""");
            yield return On("areas between two beams", "add_areas_between_lines", m => new { frames = new[] { B(m, 0), Pair(m, 0, 0) }, section = "SWS" });
            yield return On("draw an isolated footing", "draw_sap_foundation", _ => """{"kind":"isolated","points":[[0,70,0]]}""");
            yield return On("draw a strip footing", "draw_sap_foundation", _ => """{"kind":"strip","points":[[0,70,0],[5,70,0]]}""");
        }
    }

    static string Five(StructuralModel m) => S(m, A(20, Y0 + 15, 3), A(26, Y0 + 15, 3), A(28, Y0 + 18, 3), A(26, Y0 + 21, 3), A(20, Y0 + 21, 3));
    static string Story(StructuralModel m, double z) => m.Stories[Enumerable.Range(0, m.Stories.Count).First(k => Math.Abs(m.Elevation(k) - z) < 1e-6)].Name;
    static string P(StructuralModel m, double x, double y) => m.Points.First(p => Math.Abs(p.X - x) + Math.Abs(p.Y - y) < 1e-6).Name;
    static string AddCross(StructuralModel m) { var (l, s) = (m.AddBeam(4, Y0 - 1, 4, Y0 + 1, Story(m, 3), "SWB"), Story(m, 3)); return $"{m.Lines[^1].Label}@{s}"; }

    /// <summary>What one edit answers: null when it is saved and read back, else which step stopped it and its words.</summary>
    static string? Try(string start, string name, Action<OfflineEtabs> edit)
    {
        var work = Path.Combine(Path.GetTempPath(), "cpm-sweep-" + Guid.NewGuid().ToString("N")[..8] + Path.GetExtension(start));
        try
        {
            File.Copy(start, work);
            File.SetAttributes(work, FileAttributes.Normal);
            var link = new OfflineEtabs((ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read by CSI ProMax itself")).Model);
            link.ShowIn(new CsiProMax.Model.Units { Force = "kN", Length = "m", Temperature = "C" }); // SAFE's start file is in inches
            try { edit(link); } catch (Exception ex) { return "TOOL " + ex.Message; }
            if (Environment.GetEnvironmentVariable("CPM_SWEEP_TEXT") is { Length: > 0 } text) File.WriteAllText(text, CsiProMax.S2k.S2kWriter.Write(link.Model).Text);
            string said;
            try { said = link.SaveIntoOpenedFile() ?? $"the model is no longer the opened file's ({link.Model.OpenedFrom?.Path}, {link.Model.Target})"; } catch (Exception ex) { return "SAVE " + ex.Message; }
            if (Environment.GetEnvironmentVariable("CPM_SWEEP_KEEP") is { Length: > 0 } keep && said.StartsWith("Saved", StringComparison.Ordinal))
                File.Copy(work, Path.Combine(Directory.CreateDirectory(keep).FullName, string.Concat(name.Select(c => char.IsLetterOrDigit(c) ? c : '-')) + Path.GetExtension(start)), true);
            return !said.StartsWith("Saved", StringComparison.Ordinal) ? "SAVE " + said : said.Contains("already holds", StringComparison.Ordinal) ? "NOTHING WRITTEN " + said : null;
        }
        catch (Exception ex) { return "OPEN " + ex.Message; }
        finally { File.Delete(work); }
    }

    /// <summary>CPM_SWEEP_TOGETHER=a folder: as many edits as stand side by side in one file, then the rest in the next, for the program to open
    /// a few files instead of one an edit. A text beside each says which edits it holds.</summary>
    static void Together(string start, List<(string Name, Action<OfflineEtabs> Edit)> edits, string folder)
    {
        Directory.CreateDirectory(folder);
        File.Copy(start, Path.Combine(folder, "start" + Path.GetExtension(start)), true);
        for (var n = 1; edits.Count > 0 && n < 20; n++)
        {
            var file = Path.Combine(folder, $"together-{n}{Path.GetExtension(start)}");
            File.Copy(start, file, true);
            var (done, left) = (new List<string>(), new List<(string Name, Action<OfflineEtabs> Edit)>());
            foreach (var e in edits)
            {
                File.Copy(file, file + ".was", true);
                var link = new OfflineEtabs(ProgramModelOpen.ReadItself(file)!.Model);
                link.ShowIn(new CsiProMax.Model.Units { Force = "kN", Length = "m", Temperature = "C" });
                string? said = null;
                try { e.Edit(link); said = link.SaveIntoOpenedFile(); } catch (Exception) { }
                if (Environment.GetEnvironmentVariable("CPM_SWEEP_SAID") is not null) Console.WriteLine($"      {e.Name}: {said}");
                if (said?.StartsWith("Saved", StringComparison.Ordinal) == true) done.Add(e.Name);
                else { left.Add(e); File.Copy(file + ".was", file, true); }
            }
            File.Delete(file + ".was");
            File.WriteAllLines(Path.ChangeExtension(file, ".txt"), done);
            Console.WriteLine($"      {Path.GetFileName(file)}: {done.Count} edits, {left.Count} left");
            if (done.Count == 0) { File.Delete(file); Console.WriteLine("      not together: " + string.Join("; ", left.Select(e => e.Name))); return; }
            edits = left;
        }
    }

    private const int Parts = 8;

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edit sweep: a frame drawn after one with hinges in a .sdb has none itself; a divided beam's hinges come off, as SAP2000's own divide does", () =>
        {
            var folder = Directory.CreateTempSubdirectory("cpm-hinge-").FullName;
            try
            {
                var file = Path.Combine(folder, "h.sdb");
                Build("sap2000", file);
                foreach (var name in new[] { "divide a beam with hinges in two", "divide a beam with a uniform load in two" })
                {
                    var link = new OfflineEtabs(ProgramModelOpen.ReadItself(file)!.Model);
                    link.ShowIn(new CsiProMax.Model.Units { Force = "kN", Length = "m", Temperature = "C" });
                    Edits("sap2000").First(e => e.Name == name).Edit(link);
                    if (link.SaveIntoOpenedFile() is var said && said?.StartsWith("Saved", StringComparison.Ordinal) != true) throw new Exception($"{name}: {said}");
                }
                var hinges = ProgramModelOpen.ReadItself(file)!.Model.LineAssigns.SelectMany(a => (a.Tables ?? []).Where(t => t.Key.Contains("- Auto ", StringComparison.Ordinal)).SelectMany(t => t.Value).Select(r => $"{a.Label} {r["RelDist"]}")).ToList();
                // B4's two are gone from both its parts (N1, 2027-01-01); B14 has its own.
                if (string.Join(", ", hinges.Select(h => h.Split(' ')[1])) != "0.1") throw new Exception(string.Join(", ", hinges));
            }
            finally { Directory.Delete(folder, true); }
        });
        yield return ("edit sweep: a solid, a link and every frame and area deleted from a .sdb whose staged case adds the solid and the link, and a joint in two diaphragms keeps both (lines 907 and 910 of the 0.5.3 test, 2027-01-02)", () =>
        {
            var folder = Directory.CreateTempSubdirectory("cpm-staged-").FullName;
            try
            {
                var file = Path.Combine(folder, "h.sdb");
                Build("sap2000", file);
                Dictionary<string, List<Dictionary<string, string>>> Tables() => CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(file)).Text);
                static Dictionary<string, string> R(params string[] x) => x.Select(f => f.Split('=', 2)).ToDictionary(f => f[0], f => f[1], StringComparer.OrdinalIgnoreCase);
                var now = Tables();
                void Add(string table, params Dictionary<string, string>[] rows) => now[table] = [.. now.GetValueOrDefault(table) ?? [], .. rows];
                Add("LOAD CASE DEFINITIONS", R("Case=SG", "Type=StagedConst"));
                Add("CASE - STATIC 5 - NONLINEAR STAGE DEFINITIONS", R("Case=SG", "Stage=1", "Duration=7"), R("Case=SG", "Stage=2", "Duration=7"));
                Add("CASE - STATIC 6 - NONLINEAR STAGE DATA", R("Case=SG", "Stage=1", "Operation=Add Structure", "ObjType=Group", "ObjName=ALL", "Age=3"), R("Case=SG", "Stage=1", "Operation=Add Structure", "ObjType=Solid", "ObjName=SO1", "Age=3"),
                    R("Case=SG", "Stage=2", "Operation=Add Structure", "ObjType=Link", "ObjName=L1", "Age=3"));
                // The link's joint drawn on its own stands in two diaphragms.
                foreach (var d in new[] { "DA", "DB" })
                {
                    Add("CONSTRAINT DEFINITIONS - DIAPHRAGM", R("Name=" + d, "CoordSys=GLOBAL", "Axis=Z", "MultiLevel=No"));
                    Add("JOINT CONSTRAINT ASSIGNMENTS", R("Joint=" + now["CONNECTIVITY - LINK"].First(l => l["Link"] == "L1")["JointI"], "Constraint=" + d));
                }
                if (SdbSave.Save(file, now, file) is { Written: false } no) throw new Exception("the staged case: " + string.Join(" | ", no.Refused.Take(3)));
                var link = new OfflineEtabs(ProgramModelOpen.ReadItself(file)!.Model);
                Do(link, "draw_sap_object", """{"kind":"solid","delete":true,"objects":["SO1"]}""");
                Do(link, "draw_sap_object", """{"kind":"link","delete":true,"objects":["L1"]}""");
                Do(link, "delete_objects", new { frames = link.Model.LineAssigns.Select(x => x.Label + "@" + x.Story).ToArray(), areas = link.Model.AreaAssigns.Select(x => x.Label + "@" + x.Story).ToArray() });
                if (link.SaveIntoOpenedFile() is var said && said?.StartsWith("Saved", StringComparison.Ordinal) != true) throw new Exception(said);
                var back = Tables();
                var left = back["CASE - STATIC 6 - NONLINEAR STAGE DATA"].Where(r => r["Case"] == "SG").Select(r => r["Stage"] + r["ObjName"]).ToList();
                if (string.Join(" ", left) != "1ALL" || back["CASE - STATIC 5 - NONLINEAR STAGE DEFINITIONS"].Count(r => r["Case"] == "SG") != 2 || back.ContainsKey("CONNECTIVITY - FRAME")) throw new Exception("left: " + string.Join(" ", left));
                if (back.GetValueOrDefault("CONSTRAINT DEFINITIONS - DIAPHRAGM")?.Count(r => r["Name"] is "DA" or "DB") != 2) throw new Exception("a diaphragm is gone");
            }
            finally { Directory.Delete(folder, true); }
        });
        // SAP2000 numbers frames and areas apart, so a beam 1 and a floor 1 stand on one level. Each tool that takes both kinds by name took the beam for the floor (2027-01-02).
        yield return ("edit sweep: a floor with a beam's number is the one moved, copied, reshaped, put in a group and given loads when its name says area:", () =>
        {
            var folder = Directory.CreateTempSubdirectory("cpm-kind-").FullName;
            try
            {
                var file = Path.Combine(folder, "k.sdb");
                Build("sap2000", file);
                OfflineEtabs Open() { var l = new OfflineEtabs(ProgramModelOpen.ReadItself(file)!.Model); l.ShowIn(new CsiProMax.Model.Units { Force = "kN", Length = "m", Temperature = "C" }); return l; }
                JsonElement Run(OfflineEtabs l, string tool, object args) => JsonDocument.Parse(HandModel.Tools[tool].Invoke(JsonDocument.Parse(J(args)).RootElement, l).ToString()!).RootElement;
                static string All(StructuralModel m) => string.Join(" ", Physical.Frames(m).Select(f => $"{f.Label}:{f.I.X:0.##},{f.I.Y:0.##},{f.I.Z:0.##}-{f.J.X:0.##},{f.J.Y:0.##},{f.J.Z:0.##}").Order());
                static bool There(StructuralModel m, double[][] corners) { try { S(m, corners); return true; } catch (Exception) { return false; } }
                var slab = Rect(0, Y0 + 15, 6, 6, 3);
                var start = Open(); var name = S(start.Model, slab);
                if (start.Model.LineOn(name.Split('@')[0], name.Split('@')[1]) is null) throw new Exception("no frame has the floor's name " + name);
                var frames = All(start.Model);
                void Same(OfflineEtabs l, string what) { if (All(l.Model) != frames) throw new Exception(what + " changed a frame"); }

                var link = Open();
                var moved = Run(link, "move_objects", new { objects = new[] { "area:" + name }, dx = 0, dy = 300 }).GetProperty("moved")[0].GetString()!;
                if (There(link.Model, slab) || !There(link.Model, Rect(0, Y0 + 315, 6, 6, 3))) throw new Exception("the floor did not move");
                if (ModelOps.Find(link.Model, moved).Line) throw new Exception("the answer names a frame: " + moved);
                Same(link, "Move");
                link = Open(); Run(link, "replicate_objects", new { objects = new[] { "area:" + name }, mode = "linear", dx = 0, dy = 300, number = 1 });
                if (!There(link.Model, slab) || !There(link.Model, Rect(0, Y0 + 315, 6, 6, 3))) throw new Exception("the floor was not copied");
                Same(link, "Replicate");
                // Reshape knows the object by its corner, with the kind or without it.
                foreach (var n in new[] { name, "area:" + name })
                {
                    link = Open(); Run(link, "reshape_object", new { @object = n, from = A(6, Y0 + 21), to = A(7, Y0 + 22) });
                    if (!There(link.Model, [A(0, Y0 + 15, 3), A(6, Y0 + 15, 3), A(7, Y0 + 22, 3), A(0, Y0 + 21, 3)])) throw new Exception("the floor was not reshaped by " + n);
                    Same(link, "Reshape");
                }
                link = Open(); Run(link, "assign_group_data", new { group = "G1", objects = new[] { "area:" + name, name } });
                var group = link.Model.Passthrough.First(r => r.Heading == StructureTools.GroupHeading).Lines.Where(l => l.Contains("\"G1\"")).ToList();
                if (group.Count(l => l.Contains(" AREA ")) != 1 || group.Count(l => l.Contains(" LINE ")) != 1) throw new Exception("the group: " + string.Join("; ", group));
                link = Open(); var pattern = link.Model.LoadPatterns[0].Name; var other = S(link.Model, Rect(30, Y0 + 15, 6, 6, 3));
                Run(link, "set_loads", new { areas = new[] { name }, pattern, value = 2.5 });
                Run(link, "paste_object_loads", new { from = "area:" + name, objects = new[] { other }, types = new[] { "UNIFF" } });
                if (!link.Model.AreaLoads.Exists(x => x.Object + "@" + x.Story == other)) throw new Exception("the floor's load was not pasted");
                // Without the kind it is the frame, as before.
                if (!ModelOps.Find(start.Model, name).Line || ModelOps.Find(start.Model, "area:" + name).Line || !ModelOps.Find(start.Model, "frame:" + name).Line) throw new Exception("the kind is not read");
            }
            finally { Directory.Delete(folder, true); }
        });
        // A beam drawn in the Engine was B1_Story1 in the file, its label and level; SAP2000 gives the lowest free number, frames and areas each by themselves (Ahmed 2027-01-02).
        yield return ("edit sweep: a beam and a floor drawn in a .sdb get the lowest free number of their kind, keep it over the next saves, and the file's own names stay", () =>
        {
            var folder = Directory.CreateTempSubdirectory("cpm-number-").FullName;
            try
            {
                var file = Path.Combine(folder, "n.sdb");
                Build("sap2000", file);
                List<string> Names(string table, string key) => [.. SdbSave.Tables(SdbSave.Open(file)).GetValueOrDefault(table, []).Select(r => r[key]).Distinct()];
                List<string> Frames() => Names("CONNECTIVITY - FRAME", "Frame");
                void Save(OfflineEtabs of, string when) { if (of.SaveIntoOpenedFile() is var said && said?.StartsWith("Saved", StringComparison.Ordinal) != true) throw new Exception(when + ": " + said); }
                void Is(List<string> names, IEnumerable<string> wanted, string when) { if (!names.ToHashSet().SetEquals(wanted)) throw new Exception($"{when}: {string.Join(" ", names)}"); }
                var (frames, areas) = (Frames(), Names("CONNECTIVITY - AREA", "Area"));
                Is(frames, Enumerable.Range(1, frames.Count).Select(k => k.ToString(CultureInfo.InvariantCulture)), "the frames drawn first");
                Is(areas, Enumerable.Range(1, areas.Count).Select(k => k.ToString(CultureInfo.InvariantCulture)), "the areas drawn first");
                // A name of another kind, as a file saved by 0.5.3 has, stays as it is; its number is free again.
                var link = new OfflineEtabs(ProgramModelOpen.ReadItself(file)!.Model);
                Do(link, "relabel_objects", """{"frames":{"2":"B1_Story1"}}""");
                Save(link, "a name of its own");
                List<string> named = [.. frames.Where(f => f != "2"), "B1_Story1"];
                Is(Frames(), named, "one renamed");
                Do(link, "add_frames_by_points", new { frames = new[] { A(0, 200, 3, 6, 200, 3) }, section = "SWB" });
                Do(link, "add_areas_by_points", new { areas = new[] { new[] { A(0, 210, 3), A(6, 210, 3), A(6, 216, 3), A(0, 216, 3) } }, section = "SWS", wall_section = "SWW" });
                Save(link, "the new beam and floor");
                Is(Frames(), [.. named, "2"], "a beam drawn");
                Is(Names("CONNECTIVITY - AREA", "Area"), [.. areas, (areas.Count + 1).ToString(CultureInfo.InvariantCulture)], "a floor drawn");
                // The same beam changed in the window still open stays the same one, under the file's name on the screen too.
                var beam = F(link.Model, 0, 200, 3, 6, 200, 3);
                if (!beam.StartsWith("2@", StringComparison.Ordinal)) throw new Exception("on the screen: " + beam);
                Do(link, "set_section", new { frames = new[] { beam }, section = "SWC" });
                Save(link, "its section");
                if (SdbSave.Tables(SdbSave.Open(file))["FRAME SECTION ASSIGNMENTS"].Single(r => r["Frame"] == "2")["AnalSect"] != "SWC") throw new Exception("the section is not on frame 2");
                Is(Frames(), [.. named, "2"], "its section changed");
                // Deleted, and another drawn before the save: the old one goes, the new one is there once.
                Do(link, "delete_objects", new { frames = new[] { F(link.Model, 0, 200, 3, 6, 200, 3) } });
                Do(link, "add_frames_by_points", new { frames = new[] { A(0, 220, 3, 6, 220, 3) }, section = "SWB" });
                Save(link, "another beam");
                if (Frames() is var last && (last.Count != frames.Count + 1 || named.Exists(n => !last.Contains(n)) || last.Exists(n => n.Contains('_') && n != "B1_Story1"))) throw new Exception("another drawn: " + string.Join(" ", last));
                Do(link, "delete_objects", new { frames = new[] { F(link.Model, 0, 220, 3, 6, 220, 3) } });
                Save(link, "deleted");
                Is(Frames(), named, "deleted");
                // Cables and tendons are counted with the frames: SAP2000's own new file has frames 1 to 3 and cable or tendon 4, so a beam drawn in it is 5.
                if (BlankFiles.For("sap2000") is { } blank)
                {
                    var (first, second) = (Path.Combine(folder, "b.sdb"), Path.Combine(folder, "b2.sdb"));
                    File.WriteAllBytes(first, blank);
                    var own = new OfflineEtabs(SdbSave.Open(first));
                    own.AddFrame(0, 0, 3, 5, 0, 3, own.Model.FrameSections[0].Name);
                    if (SdbSave.Save(first, own.Model, second) is { Written: false } no) throw new Exception("beside a cable: " + string.Join("; ", no.Refused));
                    if (SdbSave.Tables(SdbSave.Open(second))["CONNECTIVITY - FRAME"].Select(r => r["Frame"]).ToList() is var list && !list.ToHashSet().SetEquals(["1", "2", "3", "5"])) throw new Exception("beside a cable: " + string.Join(" ", list));
                }
            }
            finally { Directory.Delete(folder, true); }
        });
        // SAP2000 26.3 stopped at a message over the steel design overwrites on opening two files of the final test, each with one beam left without a section (2027-01-02).
        yield return ("edit sweep: a beam given no section loses its steel design overwrite, and the others keep theirs", () =>
        {
            var folder = Directory.CreateTempSubdirectory("cpm-none-").FullName;
            try
            {
                var file = Path.Combine(folder, "n.sdb");
                Build("sap2000", file);
                var model = ProgramModel.Open(ProgramFile.Read(file));
                var edits = new SdbEdits(model);
                List<Value> Frames(ProgramModel m) => m.Section(1).Field("Frames")!.Items!;
                static Value? Find(Value v, string name) => v.Name == name ? v : (v.Items ?? []).Select(x => x.Kind is RecordLayouts.Kind.Group or RecordLayouts.Kind.Present || x.Name == name ? Find(x, name) : null).FirstOrDefault(x => x is not null);
                var names = Frames(model).Where(f => f.Items![8].Number > 0).Take(3).Select(f => f.Items![0].Text!).ToList();
                foreach (var n in names) edits.SetFrameOverwrites("Steel", n, new Dictionary<string, string>());
                var before = Find(model.Section(1), "SteelOverwrites")!.Items!.Count;
                edits.SetFrameSection(names[0], "None");
                edits.CompleteFrameOverwrites();
                var back = ProgramModel.Open(ProgramFile.Read(model.Write()));
                var (frames, kept) = (Frames(back), Find(back.Section(1), "SteelOverwrites")!.Items!);
                if (kept.Exists(o => frames[(int)o.Items![0].Number - 1].Items![0].Text == names[0])) throw new Exception("the overwrite of the beam without a section is still there");
                if (kept.Where((o, k) => frames[(int)o.Items![0].Number - 1].Items![53].Number != k + 1).Any()) throw new Exception("a frame names another frame's overwrite");
                if (before < 3 || names.Skip(1).Any(n => frames.First(f => f.Items![0].Text == n).Items![53].Number == 0)) throw new Exception($"{before} before, {kept.Count} after");
            }
            finally { Directory.Delete(folder, true); }
        });
        yield return ("edit sweep: a drawing's layers go into a .sdb as SAP2000's own import puts them: plain frames and an area, no support, a group a layer (L418-dxf, 2026-12-31)", () =>
        {
            var folder = Directory.CreateTempSubdirectory("cpm-dxf-").FullName;
            try
            {
                var file = Path.Combine(folder, "d.sdb");
                Build("sap2000", file);
                var link = new OfflineEtabs(ProgramModelOpen.ReadItself(file)!.Model); var m = link.Model;
                var (frames, areas, held) = (m.LineAssigns.Count, m.AreaAssigns.Count, m.PointAssigns.Count(x => x.Restraint is { Length: > 0 }));
                var (beam, slab) = (m.FrameSections[0].Name, m.ShellSections[0].Name);
                double[][] lines = [[0, 220, 3.5, 8, 220, 3.5], [0, 222, 3.5, 8, 222, 3.5], [4, 221, 3.5, 4, 223, 3.5], [0, 220, 0, 0, 220, 3.5], [8, 222, 0, 8, 222, 3.5]];
                double[][][] faces = [[[10, 220, 3.5], [14, 220, 3.5], [14, 224, 3.5], [10, 224, 3.5]]];
                EtabsObjectTools.All.First(t => t.Name == "add_dxf_model").Invoke(JsonSerializer.SerializeToElement(new { kind = "3d", frames = lines, areas = faces, frame_layers = lines.Select(_ => "BEAM"), area_layers = new[] { "SLAB" }, beam, column = beam, brace = beam, floor = slab }), link);
                if (link.SaveIntoOpenedFile() is var said && said?.StartsWith("Saved", StringComparison.Ordinal) != true) throw new Exception(said);
                var n = ProgramModelOpen.ReadItself(file)!.Model;
                var groups = StructureTools.Groups(n).Where(g => g.Name is "BEAM" or "SLAB").Select(g => $"{g.Name} {g.Members.Count}").Order();
                var got = $"{n.LineAssigns.Count - frames} frames, {n.AreaAssigns.Count - areas} areas, {n.PointAssigns.Count(x => x.Restraint is { Length: > 0 }) - held} supports, {string.Join(", ", groups)}";
                if (got != "5 frames, 1 areas, 0 supports, BEAM 5, SLAB 1") throw new Exception(got + ". " + said);
            }
            finally { Directory.Delete(folder, true); }
        });
        yield return ("edit sweep: SAP2000's own import of a drawing with every layer ticked, and its own reversed beam, go into the .sdb (D7-all, R1, SAP2000 26.3, 2027-01-01)", () =>
        {
            var folder = Directory.CreateTempSubdirectory("cpm-d7-").FullName;
            try
            {
                var file = Path.Combine(folder, "d.sdb");
                Build("sap2000", file);
                var link = new OfflineEtabs(ProgramModelOpen.ReadItself(file)!.Model); var m = link.Model;
                static string Count(StructuralModel x) => $"{x.LineAssigns.Count} {x.AreaAssigns.Count} {string.Join(" ", SapOtherObjects.List(x).GroupBy(o => o.Kind).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => g.Key + g.Count()))} curved {x.Curves?.Count ?? 0}";
                var before = Count(m);
                var (frame, area) = (m.FrameSections[0].Name, m.ShellSections[0].Name);
                // clear of the model: a mesh as a solid with a side and an edge, a point as a joint and a link of one joint, a line as a frame and a link, an arc
                double[] P(double x, double y, double z) => [300 + x, y, z];
                double[][] box = [P(0, 110, 0), P(1, 110, 0), P(0, 112, 0), P(1, 112, 0), P(0, 110, 3), P(1, 110, 3), P(0, 112, 3), P(1, 112, 3)];
                double[][] lines = [[.. P(0, 0, 3), .. P(4, 0, 3)], [.. box[0], .. box[1]], [.. P(2, 71, 3), .. P(3, 70, 3)]];
                double[][] links = [P(0, 60, 3), lines[0]];
                EtabsObjectTools.All.First(t => t.Name == "add_dxf_model").Invoke(JsonSerializer.SerializeToElement(new
                {
                    kind = "3d", beam = frame, column = frame, brace = frame, floor = area, wall = area, frames = lines, frame_layers = new[] { "LN", "SO", "AR" }, areas = new[] { new[] { box[5], box[1], box[0], box[4] } }, area_layers = new[] { "SO" },
                    curves = new[] { new[] { 2, 302.7071067811865475, 70.70710678118655, 3, 6 } }, links, link_layers = new[] { "PT", "LN" }, solids = new[] { box }, solid_layers = new[] { "SO" }, joints = new[] { P(0, 60, 3) }, joint_layers = new[] { "PT" },
                }), link);
                Edits("sap2000").First(e => e.Name == "reverse a beam with a trapezoid load").Edit(link);
                if (link.SaveIntoOpenedFile() is var said && said?.StartsWith("Saved", StringComparison.Ordinal) != true) throw new Exception(said);
                var n = ProgramModelOpen.ReadItself(file)!.Model;
                var got = before + " -> " + Count(n) + "; " + string.Join(", ", StructureTools.Groups(n).Where(g => g.Name is "LN" or "SO" or "PT" or "AR").OrderBy(g => g.Name, StringComparer.Ordinal).Select(g => $"{g.Name} {g.Members.Count}"))
                    + "; " + string.Join(" / ", n.LineLoads.Where(l => l.Tokens.Contains("FSTART")).Select(l => $"{CsiProMax.E2k.E2kText.Value(l.Tokens, "FSTART")} to {CsiProMax.E2k.E2kText.Value(l.Tokens, "FEND")} from {CsiProMax.E2k.E2kText.Value(l.Tokens, "RDSTART")} to {CsiProMax.E2k.E2kText.Value(l.Tokens, "RDEND")}").Distinct().Order(StringComparer.Ordinal));
                if (!got.EndsWith("AR 1, LN 2, PT 2, SO 3; 2 to 8 from 0.2 to 0.9 / 8 to 2 from 0.1 to 0.8", StringComparison.Ordinal)) throw new Exception(got + " | " + said);
            }
            finally { Directory.Delete(folder, true); }
        });
        // CPM_OLD_SDB=files of older SAP2000 versions, "|" between them: the sweep's objects drawn into a copy of each, saved in its own
        // version, then every edit on that one (Ahmed 2027-01-02). CPM_OLD_KEEP=a folder keeps the files for SAP2000 to open.
        if (Environment.GetEnvironmentVariable("CPM_OLD_SDB") is { Length: > 0 } olds)
            foreach (var old in olds.Split('|'))
                yield return ($"older sdb: every drawing and edit saves into {Path.GetFileName(old)} in its own version", () =>
                {
                    var folder = Directory.CreateTempSubdirectory("cpm-old-").FullName;
                    try
                    {
                        var start = Path.Combine(folder, "start.sdb");
                        File.Copy(old, start); File.SetAttributes(start, FileAttributes.Normal);
                        Build("sap2000", start, into: true);
                        if (Environment.GetEnvironmentVariable("CPM_OLD_KEEP") is { Length: > 0 } keep) File.Copy(start, Path.Combine(Directory.CreateDirectory(keep).FullName, "built-" + Path.GetFileName(old)), true);
                        var (a, b) = (ProgramFile.Read(old), ProgramFile.Read(start));
                        if (a.Version != b.Version || a.Version2 != b.Version2) throw new Exception($"the version went from {SafeVersions.Name(a)} to {SafeVersions.Name(b)}");
                        var edits = Edits("sap2000").ToList();
                        if (Environment.GetEnvironmentVariable("CPM_SWEEP_ONLY") is { Length: > 0 } only) edits = edits.Where(e => only.Split('|').Any(w => e.Name.Contains(w, StringComparison.OrdinalIgnoreCase))).ToList();
                        if (Environment.GetEnvironmentVariable("CPM_SWEEP_TOGETHER") is { Length: > 0 } joined) { Together(start, edits, joined); return; }
                        var answers = new string?[edits.Count];
                        Parallel.For(0, edits.Count, k => answers[k] = Try(start, edits[k].Name, edits[k].Edit));
                        var refused = edits.Select((e, k) => (e.Name, Answer: answers[k])).Where(x => x.Answer is not null).ToList();
                        Console.WriteLine($"      {SafeVersions.Name(b)}: {edits.Count - refused.Count} of {edits.Count} saved");
                        if (refused.Count > 0) throw new Exception($"{refused.Count} of {edits.Count} refused:\n" + string.Join("\n", refused.GroupBy(x => x.Answer).OrderByDescending(g => g.Count()).Select(g => $"      {g.Count()}x {g.First().Name}: {g.Key}")));
                    }
                    finally { Directory.Delete(folder, true); }
                });
        // In parts, so that several machines share them: one of the two alone took over ten minutes of a part of the checks (2027-01-01).
        foreach (var (program, part) in new[] { "sap2000", "safe" }.SelectMany(p => Enumerable.Range(1, Parts).Select(k => (p, k))))
            yield return ($"edit sweep: every drawing and edit of an object saves into the {(program == "safe" ? ".FDB" : ".sdb")}, part {part} of {Parts}", () =>
            {
                var folder = Directory.CreateTempSubdirectory("cpm-sweep-").FullName;
                try
                {
                    var start = Path.Combine(folder, "start" + BlankFiles.Extension(program));
                    Build(program, start);
                    var edits = Edits(program).ToList();
                    if (Environment.GetEnvironmentVariable("CPM_SWEEP_ONLY") is { Length: > 0 } only) edits = edits.Where(e => only.Split('|').Any(w => e.Name.Contains(w, StringComparison.OrdinalIgnoreCase))).ToList();
                    if (Environment.GetEnvironmentVariable("CPM_SWEEP_TOGETHER") is { Length: > 0 } together) { if (part == 1) Together(start, edits, together); return; }
                    edits = edits.Where((_, k) => k % Parts == part - 1).ToList();
                    var answers = new string?[edits.Count];
                    Parallel.For(0, edits.Count, k => answers[k] = Try(start, edits[k].Name, edits[k].Edit));
                    var refused = edits.Select((e, k) => (e.Name, Answer: answers[k])).Where(x => x.Answer is not null).ToList();
                    if (Environment.GetEnvironmentVariable("CPM_SWEEP_REPORT") is { Length: > 0 } report)
                        File.WriteAllLines($"{report}-{program}-{part}.txt", edits.Select((e, k) => $"{(answers[k] is null ? "ok" : "REFUSED")}\t{e.Name}\t{answers[k]?.Replace('\n', ' ')}"));
                    // SAP2000 refuses none. SAFE three, each for what this test gives it: a tendon without a section, rebar without a size, nothing to relabel.
                    if (program == "safe") refused = refused.Where(x => x.Name is not ("draw a tendon" or "draw slab rebar" or "relabel every object")).ToList();
                    if (refused.Count > 0) throw new Exception($"{refused.Count} of {edits.Count} refused:\n" + string.Join("\n", refused.Select(x => $"      {x.Name}: {x.Answer}")));
                }
                finally { Directory.Delete(folder, true); }
            });
    }
}
