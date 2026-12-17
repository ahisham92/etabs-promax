using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// SAP2000 26.3's Edit menu forms (Move, Divide Frames, Replicate Linear/Radial/Mirror with its options and group
/// assigns), each button as the form sends it, on a fresh copy of Ahmed's real .SDB files: saved into the .SDB, read
/// back from it, and the made, changed or deleted objects checked where the form put them (Ahmed 2026-12-17: "you test
/// all buttons and every single thing created or amended or deleted correct"). CPM_SAP_BUTTONS = the .SDB files.
/// </summary>
static class SdbEditFormTests
{
    public static IEnumerable<(string, Action)> All()
    {
        foreach (var model in (Environment.GetEnvironmentVariable("CPM_SAP_BUTTONS") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            var name = Path.GetFileName(model);
            yield return ($"sap2000 edit form: Move OK moves the frame by Delta X, Y on {name}, read back from the .SDB", () => Case(model, (e, f) =>
            {
                Call(e, "move_objects", new { objects = new[] { f.Id }, dx = 0.5, dy = 0.25, dz = 0.0 });
                return back => Check(back.Any(q => Near(q.I, Shift(f.I, 0.5, 0.25)) && Near(q.J, Shift(f.J, 0.5, 0.25)) && q.Section == f.Section), "no frame at the moved place")
                    && Check(!back.Any(q => Near(q.I, f.I) && Near(q.J, f.J)), "the frame is still at its old place");
            }));
            yield return ($"sap2000 edit form: Divide into Specified Number of Frames (3) makes 3 equal frames on {name}, read back from the .SDB", () => Case(model, (e, f) =>
            {
                Call(e, "divide_frames", new { objects = new[] { f.Id }, parts = 3 });
                return back => Check(Enumerable.Range(0, 3).All(k => back.Any(q => Near(q.I, Lerp(f, k / 3.0)) && Near(q.J, Lerp(f, (k + 1) / 3.0)) && q.Section == f.Section)), "the 3 parts are not there")
                    && Check(!back.Any(q => Near(q.I, f.I) && Near(q.J, f.J)), "the whole frame is still there");
            }));
            yield return ($"sap2000 edit form: Divide at selected joints breaks the frame there on {name}, read back from the .SDB", () => Case(model, (e, f) =>
            {
                var mid = Lerp(f, 0.5);
                Call(e, "divide_frames", new { objects = new[] { f.Id }, points = new[] { new[] { mid.X, mid.Y } } });
                return back => Check(back.Any(q => Near(q.I, f.I) && Near(q.J, mid)) && back.Any(q => Near(q.I, mid) && Near(q.J, f.J)), "the two halves are not there");
            }));
            yield return ($"sap2000 edit form: Replicate Linear (dx 0.5, Number 2) makes 2 copies on {name}, read back from the .SDB", () => Case(model, (e, f) =>
            {
                Call(e, "replicate_objects", new { objects = new[] { f.Id }, mode = "linear", dx = 0.5, dy = 0.0, dz = 0.0, number = 2, delete_original = false, skip = Array.Empty<string>() });
                return back => Check(new[] { 0.5, 1.0 }.All(d => back.Any(q => Near(q.I, Shift(f.I, d, 0)) && Near(q.J, Shift(f.J, d, 0)) && q.Section == f.Section)), "a copy is missing")
                    && Check(back.Any(q => Near(q.I, f.I) && Near(q.J, f.J)), "the original is gone");
            }));
            yield return ($"sap2000 edit form: Replicate Radial (Parallel to Z, 90 degrees) turns a copy on {name}, read back from the .SDB", () => Case(model, (e, f) =>
            {
                var (cx, cy) = (f.I.X, f.I.Y);
                Call(e, "replicate_objects", new { objects = new[] { f.Id }, mode = "radial", cx, cy, angle = 90.0, number = 1, delete_original = false, skip = Array.Empty<string>() });
                var j = new Xyz(cx - (f.J.Y - cy), cy + (f.J.X - cx), f.J.Z);
                return back => Check(back.Any(q => Near(q.I, f.I) && Near(q.J, j) || Near(q.J, f.I) && Near(q.I, j)), "the turned copy is not there");
            }));
            yield return ($"sap2000 edit form: Replicate Mirror (Parallel to Z) makes the mirrored copy on {name}, read back from the .SDB", () => Case(model, (e, f) =>
            {
                // The plane x = I.X + 1, parallel to Z.
                var x0 = f.I.X + 1;
                Call(e, "replicate_objects", new { objects = new[] { f.Id }, mode = "mirror", x1 = x0, y1 = 0.0, x2 = x0, y2 = 1.0, delete_original = false, skip = Array.Empty<string>() });
                Xyz M(Xyz p) => new(2 * x0 - p.X, p.Y, p.Z);
                return back => Check(back.Any(q => Near(q.I, M(f.I)) && Near(q.J, M(f.J)) || Near(q.I, M(f.J)) && Near(q.J, M(f.I))), "the mirrored copy is not there");
            }));
            yield return ($"sap2000 edit form: Replicate with Delete Original Objects and Property Modifiers unticked on {name}, read back from the .SDB", () => Case(model, (e, f) =>
            {
                Call(e, "assign_frame_data", new { objects = new[] { f.Id }, modifiers = new { I3MOD = 0.35 } });
                Call(e, "replicate_objects", new { objects = new[] { f.Id }, mode = "linear", dx = 0.0, dy = 0.5, dz = 0.0, number = 1, delete_original = true, skip = new[] { "Frames:Property Modifiers" } });
                var copy = Physical.Frames(e.Model).Single(q => Near(q.I, Shift(f.I, 0, 0.5)) && Near(q.J, Shift(f.J, 0, 0.5)));
                var mod = e.Model.LineAssigns.First(x => x.Label == copy.Label && x.Story == copy.Story);
                Check(!JsonSerializer.Serialize(mod).Contains("0.35", StringComparison.Ordinal), "the copy took the property modifiers left off");
                return back => Check(back.Any(q => Near(q.I, Shift(f.I, 0, 0.5)) && Near(q.J, Shift(f.J, 0, 0.5))), "the copy is missing")
                    && Check(!back.Any(q => Near(q.I, f.I) && Near(q.J, f.J)), "the original was not deleted");
            }));
            yield return ($"sap2000 edit form: Replicate Group Assigns puts the copies in the chosen group on {name}, read back from the .SDB", () => Case(model, (e, f) =>
            {
                Call(e, "define_group", new { name = "CPM-REP" });
                var made = Call(e, "replicate_objects", new { objects = new[] { f.Id }, mode = "linear", dx = 0.5, dy = 0.0, dz = 0.0, number = 1, delete_original = false, skip = Array.Empty<string>() })["made"]!.AsArray().Select(x => (string)x!).ToArray();
                Check(made.Length == 1, "replicate named " + made.Length + " copies");
                Call(e, "assign_group_data", new { group = "CPM-REP", objects = made });
                return back => true;
            }, (reread, f) =>
            {
                var g = GroupDefs.Groups(reread).FirstOrDefault(x => x.Name == "CPM-REP") ?? throw new Exception("the group is not in the .SDB");
                var copy = Physical.Frames(reread).Single(q => Near(q.I, Shift(f.I, 0.5, 0)) && Near(q.J, Shift(f.J, 0.5, 0)));
                Check(g.Members.Any(x => x.Label == copy.Label), "the copy is not in the group: " + string.Join(",", g.Members.Select(x => x.Label)));
            }));
        }
    }

    sealed record Frame(string Id, string Label, string Story, string? Section, Xyz I, Xyz J);

    /// <summary>A fresh copy, the form's calls on a level beam of it, saved into the .SDB, read back, checked.</summary>
    static void Case(string model, Func<OfflineEtabs, Frame, Func<List<PhysicalFrame>, bool>> run, Action<StructuralModel, Frame>? more = null)
    {
        var work = Path.Combine(Path.GetTempPath(), "cpm-sapedit-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
        File.Copy(model, work);
        try
        {
            var e = new OfflineEtabs((ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read by CSI ProMax itself")).Model);
            var b = Physical.Frames(e.Model).First(q => q.Kind != LineKind.Column && q.Section is not null && Math.Abs(q.I.Z - q.J.Z) < 1e-6 && Dist(q.I, q.J) > 0.05);
            var f = new Frame(b.Label + "@" + b.Story, b.Label, b.Story, b.Section, b.I, b.J);
            var check = run(e, f);
            e.Save();
            if (!e.LastSave.StartsWith("Saved", StringComparison.Ordinal) || e.LastSave.Contains("already holds", StringComparison.Ordinal)) throw new Exception("not saved: " + e.LastSave);
            if (File.Exists(Path.ChangeExtension(work, ".s2k"))) throw new Exception("a .s2k was written");
            var reread = (ProgramModelOpen.ReadItself(work) ?? throw new Exception("the saved .SDB is not read back")).Model;
            check(Physical.Frames(reread).ToList());
            more?.Invoke(reread, f);
        }
        finally { File.Delete(work); }
    }

    static JsonNode Call(OfflineEtabs e, string tool, object args)
    {
        var r = new CsiProMax.Tools.ModelTool(CsiProMax.Assistant.Tools.HandModel.Tools[tool]).Execute(new CsiProMax.ETABS.EtabsApp(e),
            new CsiProMax.Tools.ToolArgs(JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(args))!));
        if (r.IsError) throw new Exception($"{tool} failed: " + r.Text[..Math.Min(300, r.Text.Length)]);
        return JsonNode.Parse(r.Text) is JsonObject o ? o : new JsonObject();
    }

    static bool Check(bool ok, string why) => ok ? true : throw new Exception(why);
    static double Dist(Xyz a, Xyz b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2) + Math.Pow(a.Z - b.Z, 2));
    static bool Near(Xyz a, Xyz b) => Dist(a, b) < 1e-4;
    static Xyz Shift(Xyz p, double dx, double dy) => new(p.X + dx, p.Y + dy, p.Z);
    static Xyz Lerp(Frame f, double t) => new(f.I.X + t * (f.J.X - f.I.X), f.I.Y + t * (f.J.Y - f.I.Y), f.I.Z + t * (f.J.Z - f.I.Z));
}
