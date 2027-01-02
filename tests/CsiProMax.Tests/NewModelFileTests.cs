using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// A new, untitled ETABS or SAP2000 model saves straight into its own .EDB or .SDB, from the start file that ships with the
/// Engine (Ahmed 2026-12-07; the installed 0.4.130 still refused it, 2027-01-01: the two files were never shipped, and the
/// tests left the program out without a word when its file was missing).
/// </summary>
static class NewModelFileTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static void Text(Value v, string text) => v.Bytes = Encoding.UTF8.GetBytes(text);

    static void Step(string work, string what, Action<StructuralModel> change)
    {
        var m = EdbSave.Open(work); change(m);
        var r = EdbSave.Save(work, m, work);
        Check(r.Written, what + ": " + string.Join("; ", r.Refused));
    }

    /// <summary>
    /// Makes Seeds/blank-etabs.edb: ETABS 23.2's own save of the small test model 00-base (two stories, a 6 m grid, 2026-12-04)
    /// given the definitions of ETABS's own new model in metric units (Seeds/etabs23.e2k): its US steel, concrete and bars
    /// renamed and given that model's values, its sections replaced, with its log, title and PC name taken out. Its objects
    /// stay: a new model's first write takes them out and copies their records.
    /// </summary>
    static void MakeEtabs(string from, string to)
    {
        File.Copy(from, to, true); File.SetAttributes(to, FileAttributes.Normal);
        static StructuralModel Own(StructuralModel m) => ModelUnits.Convert(ModelEdit.New("x"), m.Units);
        var file = ProgramModel.Open(to);
        var names = new Dictionary<string, string> { ["A992Fy50"] = "S355", ["4000Psi"] = "C30/37", ["A615Gr60"] = "DefaultRebar_500" };
        void Rename(Value v) { if (v.Text is { } t && names.TryGetValue(t, out var name)) Text(v, name); foreach (var c in v.Items ?? []) Rename(c); }
        for (var k = 1; k <= file.SectionCount; k++) Rename(file.Section(k));
        file.Section(2).Field("Tendons")!.Items![0].Field("Material")!.Number = 0; // the metric new model's tendon names no material
        new EdbEdits(file).SetLog([]);
        new EdbEdits(file).SetProjectInformation(new Dictionary<string, string> { ["ModelName"] = "" });
        file.Section(1).Items![0].Items![2].Bytes = []; // the PC's name
        file.Write(to);
        static void Take(StructuralModel m, StructuralModel o, string heading)
        {
            var (mine, own) = (m.Passthrough.Find(x => x.Heading == heading), o.Passthrough.Find(x => x.Heading == heading));
            if (mine is not null) mine.Lines = own?.Lines ?? []; else if (own is not null) m.Passthrough.Add(own);
        }
        Step(to, "materials", m => m.Materials = [.. Own(m).Materials, m.Materials.Find(x => x.Type == "Tendon")!]);
        Step(to, "sections", m => m.FrameSections.AddRange(Own(m).FrameSections.Where(x => !m.FrameSections.Exists(y => y.Name == x.Name))));
        Step(to, "objects", m => { foreach (var a in m.LineAssigns) a.Section = a.Section == "COL400" ? "ConcCol1" : "ConcBm1"; foreach (var a in m.AreaAssigns) a.Section = "Slab1"; });
        Step(to, "own sections", m => { var o = Own(m); m.FrameSections = o.FrameSections; m.ShellSections = o.ShellSections; Take(m, o, "CONCRETE SECTIONS"); Take(m, o, "AUTO SELECT SECTION LISTS"); });
        Step(to, "own materials", m => { var o = Own(m); m.Materials = o.Materials; Take(m, o, "TENDON SECTIONS"); });
        Step(to, "hinges", m => (m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase))["Analysis Options - Analysis Model for Nonlinear Hinges"] = [new() { ["ModelOpt"] = "WithinElements" }]);
    }

    /// <summary>
    /// Makes Seeds/blank-sap2000.sdb: SAP2000 26.3's own save of its new model with one of each object drawn (SF1-link,
    /// 2026-12-23: FSEC1, ASEC1, A992Fy50, 4000Psi), its log taken out, with two concrete rectangles and their bar steel from its
    /// save 00-base and a combination from 11-extras beside them (names with ~), which only the writer copies.
    /// </summary>
    static void MakeSap(string from, string rectangles, string combination, string to)
    {
        var flags = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic;
        var (clone, recount) = (typeof(SdbEdits).GetMethods(flags).First(m => m.Name == "Clone" && m.GetParameters().Length == 1), typeof(SdbEdits).GetMethods(flags).First(m => m.Name == "Recount"));
        var (file, other) = (ProgramModel.Open(from), ProgramModel.Open(rectangles));
        static List<Value> List(ProgramModel m, string name) => m.Section(1).Field(name)!.Items!;
        Value Copy(Value v) => (Value)clone.Invoke(null, [v])!;
        int Place(string material) => List(file, "Materials").FindIndex(x => x.Field("Name")!.Text == material) + 1;
        List(file, "Materials").Add(Copy(List(other, "Materials").First(x => x.Field("Name")!.Text == "A615Gr60")));
        foreach (var (name, spare) in new[] { ("COL400", "~Rectangular column"), ("BM300x500", "~Rectangular beam") })
        {
            var s = Copy(List(other, "FrameSections").First(x => x.Field("Name")!.Text == name));
            Text(s.Field("Name")!, spare);
            s.Field("Material")!.Number = Place("4000Psi");
            s.Field("Concrete")!.Field("RebarMatL")!.Number = s.Field("Concrete")!.Field("RebarMatC")!.Number = Place("A615Gr60");
            List(file, "FrameSections").Add(s);
        }
        var combo = Copy(List(ProgramModel.Open(combination), "Combinations")[0]);
        Text(combo.Field("Name")!, "~Combination");
        combo.Field("Cases")!.Items!.RemoveAt(1); combo.Items![5].Number = 1; combo.Items[22].Number = 1; // DEAD alone
        var combos = file.Section(1).Field("Combinations")!;
        (combos.Items, combos.Columns, combos.Rows) = ([combo], 0, 1);
        foreach (var link in List(file, "LinkProperties")) Text(link.Field("Name")!, "~" + link.Field("Name")!.Text); // the object drawn had one; SAP2000's own new model has none
        var edits = new SdbEdits(file);
        foreach (var list in new[] { "FrameSections", "Materials", "Combinations" }) recount.Invoke(edits, [list]);
        Text(file.Section(1).Field("SaveLog")!, "");
        file.Write(to);
    }

    static byte[] Shipped(string name)
    {
        using var stream = typeof(BlankFiles).Assembly.GetManifestResourceStream(name);
        Check(stream is not null, $"{name} does not ship with the Engine: a new model cannot be saved as its program's file");
        using var copy = new MemoryStream(); stream!.CopyTo(copy); return copy.ToArray();
    }

    const string Grids = "\"x_grids\":[{\"label\":\"A\",\"at\":0},{\"label\":\"B\",\"at\":8},{\"label\":\"C\",\"at\":16}],\"y_grids\":[{\"label\":\"1\",\"at\":0},{\"label\":\"2\",\"at\":8}],\"story_data\":[{\"name\":\"Story1\",\"height\":3},{\"name\":\"Story2\",\"height\":3}],";
    const string Floor = Grids + "\"dead_pattern\":\"Dead\",\"live_pattern\":\"Live\",\"restraints\":\"fixed\",\"diaphragm\":\"rigid\",\"dead_load\":1,\"live_load\":4,\"left_edge\":0.3,\"right_edge\":0.3,\"top_edge\":0.3,\"bottom_edge\":0.3,\"column_size\":0.3,\"drop_panels\":true,\"drop_size\":3,\"drop_thickness\":0.35,\"rib_depth\":0.35,\"rib_width_top\":0.125,\"rib_width_bottom\":0.12,\"rib_spacing\":0.8,\"beam_x_depth\":0.6,\"beam_x_width\":0.3,\"beam_y_depth\":0.6,\"beam_y_width\":0.3,\"secondary_beams\":true,\"secondary_direction\":\"X\",\"secondary_max_spacing\":3,\"moment_frame\":\"intersecting\",\"slab_thickness\":0.2,";

    static IEnumerable<(string Template, string Type)> Templates(string program) => program == "sap2000"
        ? [("blank", ""), ("grid_only", ""), ("beam", ""), .. SapTemplates.Types.SelectMany(t => t.Value.Select(v => (t.Key, v)))]
        : [.. QuickTemplates.Kinds.Where(k => k != "beam" && (program == "safe" ? k != "staggered_truss" : !QuickTemplates.SafeOnly.Contains(k))).Select(k => (k, ""))];

    static void Run(OfflineEtabs link, string tool, object values) => new[] { ModelerTools.All, HandTools.All, EditTools.All, CaseTools.All, StructureTools.All, PropertyTools.All, EtabsTools.All }
        .SelectMany(x => x).First(x => x.Name == tool).Run(JsonSerializer.SerializeToElement(values), link);

    /// <summary>A new model as the form sends it: metres rounded to 9 decimals, whole feet and inches in U.S. units, and then shown in those units.</summary>
    static OfflineEtabs Formed(string program, string template, string type, bool us)
    {
        double L(double feet, double metres) => us ? Math.Round(feet * 0.3048, 9) : metres;
        double S(double inches, double mm) => us ? inches * 0.0254 : mm / 1000;
        var lines = (string labels, bool x) => labels.Select((c, k) => new { label = c.ToString(), at = Math.Round(k * L(24, 8), 9), visible = true, bubble = x ? "End" : "Start" }).ToArray();
        var link = new OfflineEtabs();
        var sap = template.StartsWith("sap_");
        var safe = program == "safe";
        var q = new Dictionary<string, object>
        {
            ["left_edge"] = L(1, 0.3), ["right_edge"] = L(1, 0.3), ["top_edge"] = L(1, 0.3), ["bottom_edge"] = L(1, 0.3), ["slab_thickness"] = S(10, 250), ["column_size"] = S(12, 300), ["drop_panels"] = true, ["drop_size"] = L(8, 2.5),
            ["drop_thickness"] = S(5, 125), ["beam_x_depth"] = S(24, 600), ["beam_x_width"] = S(12, 300), ["beam_y_depth"] = S(24, 600), ["beam_y_width"] = S(12, 300), ["rib_depth"] = S(16, 400), ["rib_width_top"] = S(6, 150),
            ["rib_width_bottom"] = S(5, 125), ["rib_spacing"] = L(3, 1), ["secondary_max_spacing"] = L(10, 3), ["vierendeel_width"] = L(7, 2), ["restraints"] = "pinned", ["diaphragm"] = safe ? "none" : "rigid", ["dead_pattern"] = "Dead",
            ["dead_load"] = us ? 0.9576 : 1.0, ["live_pattern"] = "Live", ["live_load"] = us ? 3.8304 : 4.0, ["footing_thickness"] = S(24, 600), ["load_size"] = S(12, 300), ["dead_p"] = 100.0, ["live_p"] = 50.0, ["l1_dead_p"] = 100.0, ["l2_dead_p"] = 100.0,
            ["subgrade"] = 15708.0, ["load_spacing"] = L(6, 2),
        };
        if (sap) Run(link, "new_model", new { title = "Untitled", program, template, sap = new { type } });
        else if (template == "beam") Run(link, "new_model", new { title = "Untitled", program, template, x_grids = lines("123", true), y_grids = lines("1", false), story_data = new[] { new { name = "Story1", height = 3 } }, quick = new { restraints = "pinned" } });
        else Run(link, "new_model", new { title = "Untitled", program, template, x_grids = lines("ABCD", true), y_grids = lines("1234", false), story_data = Enumerable.Range(1, safe ? 1 : 4).Select(k => new { name = "Story" + k, height = L(12, 3.3) }).ToArray(), quick = q });
        Run(link, "set_display_units", us ? new { force = "kip", length = "ft", temperature = "F" } : new { force = "kN", length = "m", temperature = "C" });
        return link;
    }

    /// <summary>The first changes an engineer makes: other story heights and bays, a story added, a frame and an area drawn. Lengths are in the units shown.</summary>
    static void Change(OfflineEtabs link, bool us)
    {
        var m = link.Model; var unit = us ? 0.3048 : 1;
        double Shown(double own) => own * (ModelUnits.LengthM(m.Units.Length) ?? 1) / unit;
        var (sap, safe) = (m.Target == "sap2000", m.Target == "safe");
        if (!sap && m.Stories.Count > 1)
            Run(link, "define_stories", new { stories = m.Stories.Skip(1).Select((s, k) => new { name = s.Name, was = s.Name, height = Shown(s.Height) + (k == 0 ? 1 : 0.1) }).Concat(safe ? [] : [new { name = "Roof", was = "", height = us ? 11.0 : 3.4 }]).ToArray() });
        m = link.Model;
        if (m.Grids.Count > 0)
            Run(link, "define_grids", new { grids = m.Grids.Select((g, k) => new { label = g.Label, direction = g.Direction, coordinate = Shown(g.Coordinate) + (k == 1 ? 0.7 : 0) }).ToArray() });
        m = link.Model;
        double top = Shown(m.Elevation(m.Stories.Count - 1)), far = us ? 300 : 90, bay = us ? 20 : 6;
        if (m.FrameSections.Find(x => x.Name != "None") is { } frame) Run(link, "add_frames_by_points", new { frames = new[] { new[] { far, 0, top, far + bay, 0, top } }, section = frame.Name });
        if (m.ShellSections.Find(x => x.Name != "None" && !x.Name.StartsWith("Wall")) is { } shell)
            Run(link, "add_areas_by_points", new { areas = new[] { new[] { new[] { far, 0, top }, [far + bay, 0, top], [far + bay, bay, top], [far, bay, top] } }, section = shell.Name });
    }

    static OfflineEtabs New(string program, string template, string values)
    {
        var link = new OfflineEtabs();
        var json = "{\"title\":\"Untitled\",\"program\":\"" + program + "\"," + values + "\"template\":\"" + template + "\"}";
        ModelerTools.All.Single(x => x.Name == "new_model").Run(JsonDocument.Parse(json).RootElement, link);
        return link;
    }

    static void Saves(OfflineEtabs link, string extension, Action<OfflineEtabs>? after = null, string? keep = null)
    {
        var dir = Directory.CreateTempSubdirectory("cpm-new-").FullName;
        try
        {
            var path = Path.Combine(dir, "Untitled" + extension);
            link.SaveAsProgramFile(path);
            // Kept to be opened and run in the program itself, with the counts it has to show (gaps of 0.5.3, 2027-01-01).
            if (keep is not null && Environment.GetEnvironmentVariable("CPM_NEW_OUT") is { Length: > 0 } folder)
            {
                File.Copy(path, Path.Combine(folder, keep + extension), true);
                var k = link.Model;
                File.AppendAllText(Path.Combine(folder, "expect-" + extension[1..].ToLowerInvariant() + ".txt"), $"{keep}|{k.LineAssigns.Count}|{k.AreaAssigns.Count}\n");
            }
            void Same(string when)
            {
                var (back, m) = (ProgramModelOpen.Open(path).Model, link.Model);
                Check(back.Areas.Count == m.Areas.Count && back.Lines.Count == m.Lines.Count && back.Stories.Count == m.Stories.Count && back.Grids.Count == m.Grids.Count, $"{when}: read back {back.Lines.Count} lines, {back.Areas.Count} areas, {back.Stories.Count} levels, {back.Grids.Count} grid lines, not {m.Lines.Count}, {m.Areas.Count}, {m.Stories.Count}, {m.Grids.Count}");
                Check(!back.FrameSections.Exists(x => x.Name.StartsWith('~')) && !back.Combos.Exists(x => x.Name.StartsWith('~')), when + ": the start file's spare records are in the model");
            }
            Same("saved");
            if (after is null) return;
            after(link); link.Save(); Same("saved again");
        }
        finally { Directory.Delete(dir, true); }
    }

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_MAKE_BLANK_ETABS") is { Length: > 0 } etabs)
            yield return ("new model file: ETABS's made from its own save", () => MakeEtabs(Environment.GetEnvironmentVariable("CPM_BLANK_FROM")!, etabs));
        if (Environment.GetEnvironmentVariable("CPM_MAKE_BLANK_SAP2000") is { Length: > 0 } sap && Environment.GetEnvironmentVariable("CPM_BLANK_FROM")?.Split(';') is { Length: 3 } saves)
            yield return ("new model file: SAP2000's made from its own saves", () => MakeSap(saves[0], saves[1], saves[2], sap));

        yield return ("new model file: each program's start file ships with the Engine and names no person, PC or folder but the program's own", () =>
        {
            foreach (var name in new[] { "blank-etabs.edb", "blank-sap2000.sdb", "blank-safe.fdb" })
            {
                var file = ProgramModel.Open(ProgramFile.Read(Shipped(name)));
                void Look(Value v)
                {
                    foreach (var text in v.Bytes is { Length: > 3 } b ? new[] { Encoding.Latin1.GetString(b), Encoding.Unicode.GetString(b) } : [])
                        Check(!Regex.IsMatch(text, @"(?i)\\Users\\|[A-Z]:\\(?!Program Files)[ -~]{3}|DESKTOP-|LAPTOP-|\b[A-Z]{2}-\d\d-\d{2,}\b|File saved as"), $"{name}, {v.Name}: {text[..Math.Min(text.Length, 120)]}");
                    foreach (var c in v.Items ?? []) Look(c);
                }
                for (var k = 1; k <= file.SectionCount; k++) Look(file.Section(k));
            }
        });
        yield return ("new model file: the Engine's untitled ETABS model saves as .EDB, empty and with every kind of its default sections", () =>
        {
            Saves(new OfflineEtabs(), ".EDB");
            var o = new OfflineEtabs();
            o.Edit(m =>
            {
                m.AddStory("Story1", 3); m.AddStory("Story2", 3);
                foreach (var f in m.FrameSections.Select((x, i) => (x.Name, i)).ToList()) m.AddColumn(3 * f.i, 0, "Story1", f.Name);
                m.AddSlab([(0, 0), (6, 0), (6, 6), (0, 6)], "Story1", "Slab1"); m.AddWall(0, 6, 6, 6, "Story2", "Wall1");
                return 0;
            });
            Saves(o, ".EDB", l => l.Edit(m => m.AddBeam(0, 0, 3, 0, "Story2", "ConcBm")));
        });
        // Saved with nothing drawn, then drawn and saved: each first object is copied from the shipped file.
        foreach (var program in new[] { "etabs", "sap2000", "safe" })
            yield return ($"new model file: a new {program} model saved empty takes its first objects in a later save", () =>
            {
                var o = program == "sap2000" ? New("sap2000", "empty", "") : new OfflineEtabs();
                if (program != "sap2000") o.StartFor(program);
                Saves(o, BlankFiles.Extension(program), l => l.Edit(m =>
                {
                    while (m.Stories.Count < 2) m.AddStory("Story" + m.Stories.Count, 3);
                    var (story, column) = (m.Stories[1].Name, m.FrameSections.Find(x => x.Name.Contains("Col")) ?? m.FrameSections[0]);
                    var beam = m.FrameSections.Find(x => x.Name.Contains("Bm") || x.Name.Contains("Beam")) ?? column;
                    double At(double metres) => m.FromMetres(metres);
                    foreach (var (x, y) in new[] { (0.0, 0.0), (6.0, 0.0), (6.0, 6.0), (0.0, 6.0) }) m.AddColumn(At(x), At(y), story, column.Name);
                    m.AddBeam(At(0), At(0), At(6), At(0), story, beam.Name);
                    m.AddSlab([(At(0), At(0)), (At(6), At(0)), (At(6), At(6)), (At(0), At(6))], story, m.ShellSections[0].Name);
                    return 0;
                }));
            });
        foreach (var program in new[] { "sap2000", "safe" })
            yield return ($"new model file: the Engine started for {program} saves as its own file with nothing drawn", () => { var o = new OfflineEtabs(); o.StartFor(program); Saves(o, program == "safe" ? ".FDB" : ".SDB"); });
        foreach (var template in new[] { "empty", "blank", "grid_only", "concrete_frame", "steel_deck", "staggered_truss", "flat_slab", "flat_slab_perimeter_beams", "waffle_slab", "two_way_or_ribbed_slab" })
            yield return ($"new model file: a new ETABS model ({template}) saves as .EDB", () => Saves(New("etabs", template, template == "concrete_frame" ? "\"x_spans\":[6,6],\"y_spans\":[6],\"stories\":2," : Floor), ".EDB", keep: template));
        // Tried in a browser (2027-01-02); here only that nothing takes them out again.
        yield return ("new model page: menus open over the Start Page, a save that fails stays on screen, and a rectangular floor is drawn by dragging", () =>
        {
            var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            int Level(string from) => int.Parse(Regex.Match(page[page.IndexOf(from, StringComparison.Ordinal)..], @"z-index:(\d+)").Groups[1].Value);
            Check(Level("f.id = \"startp\"") < Level(".drop{"), "the Start Page lies over the menus");
            var save = page[page.IndexOf("async function hmSave(as)", StringComparison.Ordinal)..]; save = save[..save.IndexOf("\n}", StringComparison.Ordinal)];
            Check(Regex.Matches(save, @"saveFailed\(").Count == 3, "a save that failed is only said at the bottom");
            Check(page.Contains("drag.rect = hm.chain.length") && page.Contains("else if (d.rect) d.rect.then("), "a drag draws no rectangular floor");
        });
        // No save is refused (Ahmed 2027-01-02, after his test of 0.5.3: every ETABS template with a floor was refused in U.S. units, where levels of
        // 12 ft added up differ in the last digit from the file's, and SAP2000's Beam in any): every template, each as the New Model form gives it, saved,
        // changed and saved again. CPM_ALL_TEMPLATES=1 does it in metric units and with the changes before the first save too (12 minutes).
        foreach (var program in new[] { "etabs", "sap2000", "safe" }) foreach (var (us, edited) in Environment.GetEnvironmentVariable("CPM_ALL_TEMPLATES") is not null ? new[] { (true, ", changed after it"), (true, ", changed before its first save"), (false, ", changed after it"), (false, ", changed before its first save") } : [(true, ", changed after it")])
            yield return ($"new model file: every New Model template of {program} in {(us ? "U.S." : "metric")} units saves as its own file{edited}", () =>
            {
                var wrong = new List<string>();
                foreach (var (template, type) in Templates(program))
                {
                    if (Environment.GetEnvironmentVariable("CPM_TEMPLATE") is { Length: > 0 } only && !(template + " " + type).Contains(only)) continue;
                    try
                    {
                        var link = Formed(program, template, type, us);
                        if (edited.Contains("before")) Change(link, us);
                        Saves(link, BlankFiles.Extension(program), edited.Contains("after") ? l => Change(l, us) : null);
                    }
                    catch (Exception x) { wrong.Add($"{template} {type}: {(x is CsiProMax.Assistant.Etabs.EtabsException or ToolInputException ? x.Message : x.ToString())}"); }
                }
                Check(wrong.Count == 0, wrong.Count + " refused:\n" + string.Join("\n", wrong.Select(w => w[..Math.Min(w.Length, 600)])));
            });
        foreach (var template in (string[])["empty", "blank", "grid_only", "concrete_frame", .. SapTemplates.Kinds])
            yield return ($"new model file: a new SAP2000 model ({template}) saves as .SDB", () => Saves(New("sap2000", template, template == "concrete_frame" ? "\"x_spans\":[6,6],\"y_spans\":[6],\"stories\":2," : template.StartsWith("sap_") || template == "empty" ? "" : Grids), ".SDB", keep: template));
        // Four of the six could not be saved: their water and soil push on the walls' faces, and no surface pressure on an area was written (found with the gaps of 0.5.3, 2027-01-01).
        yield return ("new model file: every Underground Concrete template of a new SAP2000 model saves as .SDB, with its pressures on the walls", () =>
        {
            foreach (var type in SapTemplates.Types[SapUnderground.Kind])
                Saves(New("sap2000", SapUnderground.Kind, "\"sap\":" + JsonSerializer.Serialize(new { type }) + ","), ".SDB");
        });
        // The model made by our script RSK2 in SAP2000 26.3 has a pressure on each face of an area, with and without a joint pattern.
        const string faces = "/mnt/project-files/pc-captures/one-check/results/RSK2.zip";
        if (File.Exists(faces))
            yield return ("sdb edits: surface pressures on every face of an area are read, and written as SAP2000 26.3 has them (RSK2, 2027-01-01)", () =>
            {
                var dir = Directory.CreateTempSubdirectory("cpm-faces-").FullName;
                try
                {
                    var (file, to) = (Path.Combine(dir, "RSK2.sdb"), Path.Combine(dir, "made.sdb"));
                    using (var zip = System.IO.Compression.ZipFile.OpenRead(faces)) zip.Entries.First(e => e.FullName == "RSK2.sdb").ExtractToFile(file);
                    const string table = "AREA LOADS - SURFACE PRESSURE";
                    List<Dictionary<string, string>> Rows(string f) => [.. CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(f)).Text)[table].Select(r => r.ToDictionary())];
                    var rows = Rows(file);
                    Check(rows.Count == 24 && rows.Select(r => r["Face"]).Distinct().Order(StringComparer.Ordinal).SequenceEqual(["1", "2", "3", "4", "Bottom", "Top"]), $"{rows.Count} rows, faces {string.Join(" ", rows.Select(r => r["Face"]).Distinct())}");
                    var (theirs, ours) = (ProgramModel.Open(ProgramFile.Read(file)), ProgramModel.Open(ProgramFile.Read(file)));
                    var e = new SdbEdits(ours); e.ClearResults();
                    foreach (var area in rows.Select(r => r["Area"]).Distinct()) e.ClearAreaList(area, "AreaPressureLoads");
                    foreach (var r in rows) e.AddAreaOther(r["Area"], "AreaPressureLoads", r);
                    List<string> Records(ProgramModel m) => [.. m.Section(1).Field("AreaPressureLoads")!.Items!.Select(l => string.Join(" ", l.Items!.Select(v => v.Kind == RecordLayouts.Kind.Double ? v.Double.ToString("R") : v.Number.ToString())))];
                    Check(Records(ours).SequenceEqual(Records(theirs)), "not SAP2000's own records: " + string.Join(" | ", Records(ours).Zip(Records(theirs)).Where(p => p.First != p.Second).Take(3)));
                    File.WriteAllBytes(to, ours.Write());
                    Check(Rows(to).Select(r => string.Join(" ", r)).SequenceEqual(rows.Select(r => string.Join(" ", r))), "the written file reads otherwise");
                }
                finally { Directory.Delete(dir, true); }
            });
        yield return ("new model file: a concrete slab of a new SAP2000 model says Concrete Shell Design, as SAP2000 26.3 put it (2027-01-01)", () =>
        {
            var to = Path.Combine(Path.GetTempPath(), "cpm-shell-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
            try
            {
                var o = New("sap2000", "concrete_frame", "\"x_spans\":[6,6],\"y_spans\":[6],\"stories\":2,");
                o.SaveAsProgramFile(to);
                var rows = CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(to)).Text)["AREA DESIGN PROCEDURES"];
                Check(rows.Count == 4 && rows.All(r => r["DesignProc"] == "Concrete Shell Design"), string.Join("; ", rows.Select(r => r["Area"] + " " + r["DesignProc"])));
            }
            finally { File.Delete(to); }
        });
        yield return ("new model file: a new SAP2000 model takes its first live pattern, rectangles and combination, in its first save and in a later one", () =>
        {
            void Add(OfflineEtabs l, string n)
            {
                void Run(string tool, string json) => new[] { ModelerTools.All, HandTools.All, EditTools.All, CaseTools.All, StructureTools.All, PropertyTools.All, EtabsTools.All }.SelectMany(x => x).First(x => x.Name == tool).Run(JsonDocument.Parse(json).RootElement, l);
                Run("add_section", $$"""{"name":"C{{n}}","kind":"column","depth":0.5,"width":0.4,"material":"4000Psi"}""");
                Run("add_section", $$"""{"name":"B{{n}}","kind":"beam","depth":0.6,"width":0.3,"material":"4000Psi"}""");
                Run("add_load_pattern", $$"""{"name":"LL{{n}}","type":"Live"}""");
                Run("add_combination", $$"""{"name":"U{{n}}","cases":[{"case":"DEAD","factor":1.2},{"case":"LL{{n}}","factor":1.6}]}""");
            }
            var first = New("sap2000", "sap_3d_frames", ""); Add(first, "1");
            Saves(first, ".SDB", l => Add(l, "2"));
            Saves(New("sap2000", "sap_3d_frames", ""), ".SDB", l => Add(l, "3"));
        });
    }
}
