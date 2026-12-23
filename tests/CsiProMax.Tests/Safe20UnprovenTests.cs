using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// The changes SAFE 20.1 has no save for (Ahmed 2026-12-23, "try to find solutions without saves"; docs/NOT-PROVEN.md), one
/// after another in one copy of Ehab's safe20-RC-PN-asis.FDB: each is written, reads back, and the save says "Not proven" and
/// names it; a save right after has nothing left to write. Needs CPM_SAFE20_OWN = the saves folder. With CPM_SAFE_UNPROVEN_OUT =
/// a folder the file is kept there with the list of what was made where, for someone with SAFE to open once.
/// </summary>
static class Safe20UnprovenTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    /// <summary>What, the words the save must name it by, and the commands (SafeEveryOptionTests' own form; SAVE saves the setup).</summary>
    static readonly (string What, string Says, string Steps)[] Changes =
    [
        ("A brace at the right of the slab", "brace", """add_beams|{"lines":[[{X0},{Y1},{X3},{Y1}],[{X0},{Y3},{X3},{Y3}],[{X0},{Y5},{X3},{Y5}],[{X0},{Y7},{X3},{Y7}],[{X0},{Y9},{X3},{Y9}],[{X0},{Y11},{X3},{Y11}]],"stories":["{STORY}"],"section":"{BEAMSEC}"}=>B;;SAVE;;add_frames_by_points|{"frames":[[{X0},{Y0},0,{X2},{Y0},{HT}]],"section":"{BEAMSEC}","brace":true}"""),
        ("A beam's added mass", "added mass", """assign_frame_data|{"objects":["{B}"],"tables":{"Frame Assignments - Additional Mass":[{"AddedMass":"0.02"}]}}"""),
        ("A beam's partial fixity", "partial fixity", """assign_frame_data|{"objects":["{B2}"],"release_j":["M3"],"partial_fixity":{"M3J":1000}}"""),
        ("A beam's insertion point", "insertion point", """assign_frame_data|{"objects":["{B3}"],"tables":{"Frame Assignments - Insertion Point":[{"OffsetCSys":"Global","ZI":"-2","ZJ":"-2"}]}}"""),
        ("A beam's end offsets", "end offsets", """assign_frame_data|{"objects":["{B4}"],"offset_i":4,"offset_j":4,"rigid_zone":0.5}"""),
        ("A beam's line spring", "line spring", """define_spring|{"kind":"line","name":"NP-LineSpring","values":{"U3":{K}}};;SAVE;;assign_frame_data|{"objects":["{B5}"],"spring":"NP-LineSpring"}"""),
        ("A beam's end moved to another beam's end", "moved", """reshape_object|{"object":"{B6}","from":[{X3},{Y11}],"to":[{X3},{Y9}]}"""),
        ("A floor of three corners", "three corners", """add_slabs|{"outlines":[[[{X5},{Y0}],[{X7},{Y0}],[{X6},{Y2}]]],"stories":["{STORY}"],"section":"{SLABSEC}"}"""),
        ("A floor's corner moved", "corner of floor", """add_slabs|{"outlines":[[[{X5},{Y3}],[{X7},{Y3}],[{X7},{Y5}],[{X5},{Y5}]]],"stories":["{STORY}"],"section":"{SLABSEC}"}=>F;;SAVE;;reshape_object|{"object":"{F}","from":[{X7},{Y5}],"to":[{X8},{Y6}]}"""),
        ("A floor reversed", "reversed", """add_slabs|{"outlines":[[[{X5},{Y7}],[{X7},{Y7}],[{X7},{Y9}],[{X5},{Y9}]]],"stories":["{STORY}"],"section":"{SLABSEC}"}=>R;;SAVE;;reverse_objects|{"kind":"area","objects":["{R}"]}"""),
        ("A floor made an opening", "made an opening", """add_slabs|{"outlines":[[[{X5},{Y10}],[{X7},{Y10}],[{X7},{Y12}],[{X5},{Y12}]]],"stories":["{STORY}"],"section":"{SLABSEC}"}=>O;;SAVE;;assign_shell_data|{"objects":["{O}"],"opening":true}"""),
        ("A second uniform load of one pattern on a floor", "second uniform load", """set_loads|{"areas":["{R}"],"pattern":"{PATTERN}","value":1};;SAVE;;set_loads|{"areas":["{R}"],"pattern":"{PATTERN}","value":0.5,"add":true}"""),
        ("A temperature gradient on a floor", "temperature gradient", """assign_object_loads|{"kind":"shell_temperature","pattern":"{PATTERN}","objects":["{R}"],"values":{"temperature":0,"gradient":0.5}}"""),
        ("A line with a slab line release", "slab line release", """set_slab_line_release|{"name":"NP-Release","story":"{STORY}","points":[[100,100],[200,100]],"moment_left":true}"""),
        ("Punching: Stud Rails at column 5", "Stud Rails", """set_punching_overwrite|{"point":"5","story":"{STORY}","location":"Interior","reinforcement":{"type":"Stud Rails","pattern":"Orthogonal","fy":60000,"diameter":0.5,"spacing":3}}"""),
        ("Punching: Radial at column 6", "Radial", """set_punching_overwrite|{"point":"6","story":"{STORY}","location":"Interior","reinforcement":{"type":"Rebar Ties","pattern":"Radial","fy":60000,"diameter":0.5,"spacing":3}}"""),
        ("Punching: Edge 3 at column 7", "Edge 3", """set_punching_overwrite|{"point":"7","story":"{STORY}","location":"Edge 3"}"""),
        ("Punching: Corner 3 at column 8", "Corner 3", """set_punching_overwrite|{"point":"8","story":"{STORY}","location":"Corner 3"}"""),
        ("Slab design preferences: Phi Tension 0.85, Phi Compression 0.6", "slab design preference", """set_program_form|{"table":"Concrete Slab Design Preferences - ACI 318-19","values":{"PhiTen":"0.85","PhiComp":"0.6"}}"""),
        ("A strip 12 in off the column line", "a column beside its line", """define_strip|{"name":"NP-Beside","story":"{STORY}","layer":"A","points":[[0,300],[864,300]],"width_left":60,"width_right":60}"""),
        ("A strip made Middle where the strips crossing it are not all marked", "made Middle", """define_strip|{"name":"NP-Middle","story":"{STORY}","layer":"A","points":[[0,420],[864,420]],"width_left":60,"width_right":60,"design_type":"Column"};;SAVE;;define_strip|{"name":"NP-Middle","story":"{STORY}","layer":"A","points":[[0,420],[864,420]],"width_left":60,"width_right":60,"design_type":"Middle"}"""),
        ("A strip with another rebar material", "rebar material", """define_material_data|{"name":"NP-Rebar","type":"Rebar","values":{"E":{ES},"Fy":75000,"Fu":100000}};;SAVE;;define_strip|{"name":"NP-RebarStrip","story":"{STORY}","layer":"A","points":[[0,720],[864,720]],"width_left":60,"width_right":60,"rebar_material":"NP-Rebar"}"""),
        ("Bar sizes of a column section", "bar sizes", """define_rebar_size|{"name":"NP-Bar","area":0.5,"diameter":0.8};;define_frame_section|{"name":"NP-Column","kind":"column","depth":24,"width":18,"material":"{MAT}"};;SAVE;;define_frame_rebar|{"section":"NP-Column","values":{"COVER":1.8},"sizes":{"BarSizeLong":"NP-Bar","BarSizeCorn":"NP-Bar"}}"""),
        ("A column's end offsets", "end offsets", """assign_frame_data|{"objects":["{COL}"],"offset_i":4,"offset_j":4,"rigid_zone":0.5}"""),
        ("A column's line spring", "line spring", """assign_frame_data|{"objects":["{COL}"],"spring":"NP-LineSpring"}"""),
        ("A beam's output stations", "output stations", """assign_frame_data|{"objects":["{B5}"],"tables":{"Frame Assignments - Output Stations":[{"StationOpt":"Min Stations","MinStations":"7"}]}}"""),
        ("Slab design preference: Clear Cover Bottom", "CoverBot", """set_program_form|{"table":"Concrete Slab Design Preferences - ACI 318-19","values":{"CoverBot":"1.25"}}"""),
        ("A trapezoid 30 x 20 / 14", "torsion constant", """define_frame_shape|{"name":"NP-Trapezoid","shape":"Concrete Trapezoid","material":"{MAT}","extras":{"t3":"30","t2":"20","t2b":"14"}}"""),
        ("A tendon in a slab, away from the save's place", "tendon", """define_material_data|{"name":"NP-TendonSteel","type":"Tendon","values":{"E":{ES},"Fy":{FPY},"Fu":{FPU}}};;define_tendon_section|{"name":"NP-Tendon","material":"NP-TendonSteel","strand_area":0.153};;add_load_pattern|{"name":"NP-Transfer","type":"Prestress-Transfer","self_weight":0};;add_load_pattern|{"name":"NP-Final","type":"Prestress-Final","self_weight":0};;SAVE;;draw_tendon|{"name":"NP-T1","story":"{STORY}","layer":"Other","points":[[0,144],[864,144]],"spans":[{"depth_left":5,"depth_low":1.5,"depth_right":5}],"section":"NP-Tendon","strands":4}"""),
        ("A hyperstatic case with scale 1.1", "hyperstatic case", """define_hyperstatic_case|{"name":"NP-Hyper","base_case":"NP-Final","scale":1.1}"""),
        ("A section cut turned about Z", "turned about Z", """define_group|{"name":"NP-Group"};;assign_group_data|{"group":"NP-Group","objects":["{R}"]};;SAVE;;define_section_cut|{"name":"NP-Cut","group":"NP-Group","user_location":true,"rot_z":10}"""),
        ("A story added", "story", """add_stories|{"stories":[{"name":"NP-Story","height":120}]}"""),
        ("A column above another column", "on a column line that has one", """add_columns|{"points":[[0,0]],"stories":["NP-Story"],"section":"{COLSEC}"}"""),
    ];

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is not { Length: > 0 } folder) yield break;
        var start = Path.Combine(folder, "safe20-RC-PN-asis.FDB");
        if (!File.Exists(start)) yield break;
        yield return ("safe20 not proven: every change without a SAFE save is written, reads back and is said to be not proven", () => Run(start));
    }

    static void Run(string start)
    {
        var kept = Environment.GetEnvironmentVariable("CPM_SAFE_UNPROVEN_OUT") is { Length: > 0 } k ? k : null;
        var folder = Path.Combine(Path.GetTempPath(), "cpm-safe20-unproven-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);
        var work = Path.Combine(folder, "safe20-not-proven.FDB");
        try
        {
            File.Copy(start, work);
            File.SetAttributes(work, FileAttributes.Normal);
            var engine = new OfflineEtabs((ProgramModelOpen.ReadItself(work) ?? throw new Exception("the .FDB is not read by CSI ProMax itself")).Model);
            var ctx = new CsiProMax.Assistant.FieldContext(CsiProgram.Safe, folder, engine);
            ctx.Offer(HandModel.Tools.Values.ToList());
            var vars = SafeEveryOptionTests.Map(start);
            vars["BEAMSEC"] = "ConcBm";
            vars["HT"] = "144";
            string Save(string what)
            {
                string said;
                try { said = engine.SaveIntoOpenedFile() ?? "not saved into the .FDB"; }
                catch (Exception ex) { throw new Exception($"{what}: {ex.Message}", ex); }
                Check(said.StartsWith("Saved", StringComparison.Ordinal), $"{what}: {said}");
                return said;
            }
            var (bad, made) = (new List<string>(), new List<string>());
            foreach (var (what, says, steps) in Changes)
                try
                {
                    foreach (var raw in steps.Split(";;"))
                    {
                        var step = raw.Trim();
                        if (step == "SAVE") { Save(what + ", its setup"); continue; }
                        var at = step.LastIndexOf("}=>", StringComparison.Ordinal);
                        var name = at > 0 ? step[(at + 3)..] : null;
                        if (name is not null) step = step[..(at + 1)];
                        var bar = step.IndexOf('|');
                        var answer = ctx.Call(step[..bar], SafeEveryOptionTests.Fill(step[(bar + 1)..], vars));
                        if (name is null) continue;
                        var names = SafeEveryOptionTests.Made(answer);
                        for (var i = 0; i < names.Count; i++) vars[i == 0 ? name : name + (i + 1)] = names[i];
                    }
                    var said = Save(what);
                    var words = said.IndexOf("Not proven: ", StringComparison.Ordinal) is var from and >= 0 ? said[(from + 12)..said.IndexOf(". No save of ", from, StringComparison.Ordinal)] : "";
                    if (!words.Contains(says, StringComparison.Ordinal)) bad.Add($"{what}: not said to be not proven: {said}");
                    made.Add($"{what}\t{words}");
                    // The file after each change, so whoever opens it in SAFE can find the one SAFE does not take.
                    if (kept is not null) File.Copy(work, Path.Combine(Directory.CreateDirectory(Path.Combine(kept, "step-by-step")).FullName, $"{made.Count:00}.FDB"), true);
                    var again = engine.SaveIntoOpenedFile() ?? "";
                    if (again.StartsWith("Saved", StringComparison.Ordinal)) bad.Add($"{what}: a second save writes it again: {again}");
                }
                catch (Exception ex) { bad.Add($"{what}: {ex.Message}"); }
            if (kept is not null)
            {
                Directory.CreateDirectory(kept);
                File.Copy(work, Path.Combine(kept, Path.GetFileName(work)), true);
                File.WriteAllLines(Path.Combine(kept, "safe20-not-proven.txt"), made);
            }
            Check(bad.Count == 0, $"{bad.Count} of {Changes.Length}: " + string.Join(" | ", bad));
            var whole = RecordCoverage.Check(ProgramFile.Read(work), RecordLayouts.Shipped(ProgramFile.Read(work).Program)).Where(r => !r.Same).ToList();
            Check(whole.Count == 0, "the written file does not read back whole: " + string.Join("; ", whole.Select(r => $"section {r.Section}: {r.Stopped ?? "not the same"}")));
        }
        finally { Directory.Delete(folder, true); }
    }
}
