using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;

/// <summary>
/// The Engine's option cases kept in text files, one file per program (tests/CsiProMax.Tests/EngineCases/etabs.txt,
/// sap2000.txt, safe.txt), so every harness and the coverage test read the same list (Ehab 2026-12-07: every Engine
/// command and every option of it is tried in all three programs). A line is "case name", a tab, and its steps:
/// "tool|json" separated by ";;", as EdbEveryOptionTests writes them. "SAVE" saves between steps; "UNDO" (SAP2000 and
/// SAFE) puts the model back as it was opened, as Undo does after a save; "=>V" after a step keeps
/// the names it made as {V} and {V2}; "REFUSED|tool|json|words" is a step that must be refused with those words.
/// The ETABS file uses EdbEveryOptionTests's own names for the run copy's objects; the SAP2000 and SAFE files use the
/// names <see cref="Fill"/> gives from the model the case runs on.
/// </summary>
static class EngineCases
{
    /// <summary>The cases of one program's file ("etabs", "sap2000" or "safe"); none when the file is not there.</summary>
    public static List<(string Name, string Steps)> Read(string program)
    {
        // CPM_CASES_FILE: a list of one's own in place of the program's, to try a few cases while fixing.
        var path = Environment.GetEnvironmentVariable("CPM_CASES_FILE") is { Length: > 0 } own ? own : Path.Combine(SourceText.Root(), "tests", "CsiProMax.Tests", "EngineCases", program + ".txt");
        if (!File.Exists(path)) return [];
        var list = new List<(string, string)>();
        foreach (var raw in File.ReadAllLines(path))
        {
            if (raw.Trim().Length == 0 || raw.TrimStart().StartsWith('#')) continue;
            var tab = raw.IndexOf('\t');
            if (tab < 0) throw new Exception($"{program}.txt: no tab between the case's name and its steps: {raw}");
            list.Add((raw[..tab].Trim(), raw[(tab + 1)..].Trim()));
        }
        return list;
    }

    /// <summary>{FILE}: the model's own file, {DATA}: its bytes in base64, for the compare of two files (2026-12-30).</summary>
    public static string OwnFile(string steps, StructuralModel m)
    {
        if (steps.Contains("{FILE}", StringComparison.Ordinal)) steps = steps.Replace("{FILE}", (m.OpenedFrom?.Path ?? "").Replace("\\", "/"));
        if (steps.Contains("{DATA}", StringComparison.Ordinal)) steps = steps.Replace("{DATA}", Convert.ToBase64String(File.ReadAllBytes(m.OpenedFrom!.Path)));
        return steps;
    }

    static string N(double v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// The model's own objects and definitions for a SAP2000 or SAFE case: {FRAME}, {FRAME2}, {BEAM}, {BEAM2}, {COL},
    /// {AREA}, {AREA2}, {FLOOR}, {WALL}, {JOINT}, {JOINT2} (label@story), {POINT}, {POINT2} (joint names), {STORY},
    /// {TOP}, {BOTTOM} (the story above the base), {PATTERN}, {CASE}, {COMBO}, {FSEC}, {FSEC2}, {ASEC}, {MAT}, {CONC},
    /// {GROUP} (ALL), and {X}, {Y}, {Z}, {ZTOP} with an optional "+n" or "-n" ({X+2}): a joint of the model's and the top's level; "{BEAMMID}": a point by {BEAM}'s middle.
    /// </summary>
    public static string Fill(string steps, StructuralModel m)
    {
        LineKind? KindOf(string label) => m.Lines.Find(o => o.Label == label)?.Kind;
        AreaKind? AreaOf(string label) => m.Areas.Find(o => o.Label == label)?.Kind;
        var frames = m.LineAssigns.Where(a => a.Section is not null).ToList();
        var beams = frames.Where(a => KindOf(a.Label) is LineKind.Beam or LineKind.Brace).ToList();
        if (beams.Count < 2) beams = frames.Where(a => KindOf(a.Label) != LineKind.Column).Concat(frames).Distinct().ToList();
        var cols = frames.Where(a => KindOf(a.Label) == LineKind.Column).ToList();
        var areas = m.AreaAssigns.Where(a => m.Areas.Find(o => o.Label == a.Label) is { PointNames.Count: 4 }).Concat(m.AreaAssigns).Distinct().ToList();
        var floors = areas.Where(a => AreaOf(a.Label) is AreaKind.Floor).ToList();
        var walls = areas.Where(a => AreaOf(a.Label) is AreaKind.Wall).ToList();
        var joints = m.PointAssigns.ToList();
        string Obj<T>(List<T> list, int i, Func<T, string> name) => list.Count == 0 ? "" : name(list[Math.Min(i, list.Count - 1)]);
        var top = m.Stories[^1].Name;
        var pointName = frames.Count > 0 ? m.Lines.Find(l => l.Label == frames[0].Label)?.PointI : null;
        var pt = m.Points.Find(p => p.Name == pointName) ?? m.Points.FirstOrDefault() ?? new PlanPoint { Name = "0" };
        var zTop = m.Stories[0].Elevation + m.Stories.Skip(1).Sum(q => q.Height);
        var z = m.Stories[0].Elevation + m.Stories.Skip(1).TakeWhile(q => frames.Count == 0 || q.Name != frames[0].Story).Sum(q => q.Height) + (frames.Count > 0 && m.Stories.Count > 1 ? m.Stories.First(q => q.Name == frames[0].Story).Height : 0);
        var fsecs = frames.Select(a => a.Section!).Concat(m.FrameSections.Select(f => f.Name)).Distinct().ToList();
        var asecs = m.AreaAssigns.Select(a => a.Section).Where(s => s is { Length: > 0 }).Select(s => s!).Distinct().ToList();
        steps = OwnFile(steps, m);
        var map = new Dictionary<string, string>
        {
            ["FRAME"] = Obj(frames, 0, a => a.Label + "@" + a.Story),
            ["FRAME2"] = Obj(frames, 1, a => a.Label + "@" + a.Story),
            ["BEAM"] = Obj(beams, 0, a => a.Label + "@" + a.Story),
            ["BEAM2"] = Obj(beams, 1, a => a.Label + "@" + a.Story),
            ["COL"] = Obj(cols.Count > 0 ? cols : frames, 0, a => a.Label + "@" + a.Story),
            ["AREA"] = Obj(areas, 0, a => a.Label + "@" + a.Story),
            ["AREA2"] = Obj(areas, 1, a => a.Label + "@" + a.Story),
            ["FLOOR"] = Obj(floors.Count > 0 ? floors : areas, 0, a => a.Label + "@" + a.Story),
            ["WALL"] = Obj(walls.Count > 0 ? walls : areas, 0, a => a.Label + "@" + a.Story),
            ["JOINT"] = Obj(joints, 0, a => a.Point + "@" + a.Story),
            ["JOINT2"] = Obj(joints, 1, a => a.Point + "@" + a.Story),
            ["POINT"] = pt.Name,
            ["POINT2"] = Obj(m.Points.Where(p => p.Name != pt.Name).ToList(), 0, p => p.Name),
            ["STORY"] = frames.Count > 0 ? frames[0].Story : top,
            ["TOP"] = top,
            ["BOTTOM"] = m.Stories.Count > 1 ? m.Stories[1].Name : top,
            ["PATTERN"] = m.LoadPatterns.FirstOrDefault()?.Name ?? "DEAD",
            ["CASE"] = RunCases.List(m).Select(x => x.Name).FirstOrDefault() ?? m.LoadPatterns.FirstOrDefault()?.Name ?? "DEAD",
            ["COMBO"] = m.Combos.FirstOrDefault()?.Name ?? "",
            ["FSEC"] = fsecs.FirstOrDefault() ?? "",
            ["FSEC2"] = fsecs.Skip(1).FirstOrDefault() ?? fsecs.FirstOrDefault() ?? "",
            ["ASEC"] = asecs.FirstOrDefault() ?? m.ShellSections.FirstOrDefault()?.Name ?? "",
            ["MAT"] = m.Materials.FirstOrDefault()?.Name ?? "",
            ["CONC"] = m.Materials.FirstOrDefault(q => q.IsConcrete)?.Name ?? m.Materials.FirstOrDefault()?.Name ?? "",
            ["GROUP"] = "ALL",
        };
        var text = map.Aggregate(steps, (t, kv) => t.Replace("{" + kv.Key + "}", kv.Value.Replace("\"", "\\\"")));
        text = text.Replace("\"{ALLSTORIES}\"", Whole(m, "ALLSTORIES")).Replace("\"{ALLGRIDS}\"", Whole(m, "ALLGRIDS"));
        return System.Text.RegularExpressions.Regex.Replace(text, @"\{(X|Y|Z|ZTOP|ZBOT|ZDOWN)([+-][0-9.]+)?\}", x =>
        {
            // ZBOT: the base level; ZDOWN: from the top level down to the base (a move or copy by whole levels).
            var at = x.Groups[1].Value switch { "X" => pt.X, "Y" => pt.Y, "Z" => z, "ZBOT" => m.Stories[0].Elevation, "ZDOWN" => m.Stories[0].Elevation - zTop, _ => zTop };
            return N(at + (x.Groups[2].Success ? double.Parse(x.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture) : 0));
        }).Replace("\"{BEAMMID}\"", BeamMiddle(m, beams.FirstOrDefault()));
    }

    /// <summary>"{BEAMMID}": the point [x, y, z] above {BEAM}'s middle by a twentieth of its length. A parabola's third point
    /// has to be by the frame itself: P01's first beam is 0.48 m long, and a point 1 m away gives it none (2026-12-22).</summary>
    static string BeamMiddle(StructuralModel m, LineAssign? beam)
    {
        if (beam is null || m.Lines.Find(l => l.Label == beam.Label) is not { } line) return "[0,0,0]";
        double[] At(string joint) => m.Points.Find(p => p.Name == joint) is { } p ? [p.X, p.Y, m.Elevation(m.StoryIndex(beam.Story)) - p.Below] : [0, 0, 0];
        var (i, j) = (At(line.PointI), At(line.PointJ));
        var length = Math.Sqrt(i.Zip(j, (a, b) => (a - b) * (a - b)).Sum());
        return $"[{N((i[0] + j[0]) / 2)},{N((i[1] + j[1]) / 2)},{N((i[2] + j[2]) / 2 + length / 20)}]";
    }

    /// <summary>The objects a tool made, from its answer: the first list of names in it.</summary>
    public static List<string> Made(JsonNode? answer)
    {
        if (answer is JsonObject o)
        {
            foreach (var key in new[] { "names", "frames", "floors", "areas", "walls", "links", "joints", "points", "objects", "floor", "name" })
                switch (o[key])
                {
                    case JsonArray a when a.Count > 0 && a[0] is JsonValue: return a.Select(n => n!.ToString()).ToList();
                    case JsonValue v when v.TryGetValue<string>(out var one): return [one];
                }
            foreach (var (_, v) in o)
                if (v is JsonArray a && a.Count > 0 && a[0] is JsonValue first && first.TryGetValue<string>(out _)) return a.Select(n => n!.ToString()).ToList();
        }
        return [];
    }

    /// <summary>
    /// One SAP2000 or SAFE case on a fresh copy of <paramref name="file"/>: its steps through the Engine, as the panel runs
    /// them, then one save into the copy. It throws when a step or the save is refused, when the steps changed nothing
    /// (the case did not test its option), or when the save wrote nothing for a change (a silent drop); a case whose only
    /// steps are refusals passes when each was refused in its words and nothing changed.
    /// </summary>
    public static string Run(string file, string program, string steps)
    {
        var work = Path.Combine(Path.GetTempPath(), "cpm-case-" + Guid.NewGuid().ToString("N")[..8] + Path.GetExtension(file));
        var folder = Path.Combine(Path.GetTempPath(), "cpm-case-run-" + Guid.NewGuid().ToString("N"));
        File.Copy(file, work);
        Directory.CreateDirectory(folder);
        try
        {
            var engine = new OfflineEtabs();
            engine.Replace((ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read by CSI ProMax itself")).Model, "");
            if (engine.Model.Target != program) throw new Exception($"the file was read as a {engine.Model.Target} model, not {program}");
            var ctx = new CsiProMax.Assistant.FieldContext(program == "safe" ? CsiProgram.Safe : CsiProgram.Sap2000, folder, engine);
            ctx.Offer(HandModel.Tools.Values);
            var vars = new Dictionary<string, string>();
            var filled = Fill(steps, engine.Model);
            string Text() => ModelFile.ToJson(engine.Model);
            var before = Text();
            var opened = before;
            var refused = false;
            var all = filled.Split(";;");
            foreach (var raw in all)
            {
                var step = raw.Trim();
                // NOTIN|tool|json|words|why: an option the program has not; a case of such steps alone is the other program's.
                if (step.StartsWith("NOTIN|", StringComparison.Ordinal))
                {
                    var parts = step.Split('|');
                    var why = NotIn(() => ctx.Call(parts[1], MergeSame(Vars(parts[2], vars))), Text, parts[3], parts[4]);
                    if (raw == all[^1] && (Text() == before || Outcome(why) == "SKIPPED")) return Outcome(why) switch { "WRITTEN" => "answered: ", "SKIPPED" => "", _ => "not in this program: " } + why;
                    continue;
                }
                if (step.StartsWith("REFUSED|", StringComparison.Ordinal))
                {
                    var parts = step.Split('|');
                    try { ctx.Call(parts[1], Vars(parts[2], vars)); }
                    catch (Exception ex) when (ex.Message.Contains(parts[3], StringComparison.Ordinal)) { refused = true; continue; }
                    throw new Exception($"{parts[1]} was not refused with '{parts[3]}'");
                }
                if (step == "SAVE") { if (Environment.GetEnvironmentVariable("CPM_CASES_DRY") != "1") engine.SaveIntoOpenedFile(); before = Text(); continue; }
                if (step == "UNDO") { engine.Rollback(ModelFile.FromJson(opened), true); continue; }
                var keep = step.LastIndexOf("}=>", StringComparison.Ordinal) is var k and > 0 ? step[(k + 3)..] : null;
                if (keep is not null) step = step[..(step.Length - keep.Length - 2)];
                var bar = step.IndexOf('|');
                var answer = ctx.Call(step[..bar], MergeSame(Vars(step[(bar + 1)..], vars)));
                // A new model or another file in place of this one: nothing of it goes into this file (the engine new file test saves it).
                if (raw == all[^1] && Replaces(step)) return "another model made or opened in the Engine";
                if (keep is not null)
                {
                    var names = Made(answer);
                    if (names.Count > 0) vars[keep] = names[0];
                    if (names.Count > 1) vars[keep + "2"] = names[1];
                }
            }
            var now = Text();
            // A command that only reads, shows (display units) or writes a file of the model has nothing to save, even when
            // the Engine's own note of the model moved (its units shown, the file it was saved as): 0.4.115 every-command
            // test, set_display_units and save_model_as counted as silent drops.
            if (ReadsOnly(steps)) return "answered (a command that reads the model or writes a file of it)";
            if (now == before) return refused ? "refused as it should be, nothing changed" : throw new Exception("not tested: the case changed nothing in the Engine model");
            // CPM_CASES_DRY=1: the steps only, no save (minutes, not hours): what the case list itself gets wrong, before a run that
            // saves, as CPM_COMMANDS_NOSAVE does for ETABS (Ahmed 2026-12-14 "Make Test for everything").
            if (Environment.GetEnvironmentVariable("CPM_CASES_DRY") == "1") return "CHANGED";
            var said = engine.SaveIntoOpenedFile() ?? "";
            if (said.Contains("already holds", StringComparison.Ordinal)) throw new Exception("silent drop: the Engine model changed but nothing was written: " + said + "; changed: " + Changed(before, now));
            if (program == "safe" && Reopened(work, engine.Model) is { } lost) throw new Exception("opened again, the file is not the Engine's model: " + lost + " [" + said + "]");
            // CPM_CASES_KEEP=folder: the saved model is kept there, for the program itself to open (Ahmed's PC, 2026-12-23).
            if (Environment.GetEnvironmentVariable("CPM_CASES_KEEP") is { Length: > 0 } into) File.Copy(work, Path.Combine(into, Path.GetFileName(work)), true);
            return said;
        }
        finally
        {
            File.Delete(work);
            Directory.Delete(folder, true);
        }
    }

    /// <summary>
    /// The saved file opened again from the disk by the Engine's own reader, against the model it was saved from: null when
    /// every record reads back byte for byte and nothing of the model is lost, else what differs (SAFE rerun on the real
    /// files, 2026-12-23: every file a case writes must open again whole).
    /// </summary>
    public static string? Reopened(string work, StructuralModel model)
    {
        var file = CsiProMax.ProgramFiles.ProgramFile.Read(work);
        var broken = CsiProMax.ProgramFiles.RecordCoverage.Check(file, CsiProMax.ProgramFiles.RecordLayouts.Shipped(file.Program)).Where(r => !r.Same).ToList();
        if (broken.Count > 0) return "not read back whole: " + string.Join("; ", broken.Select(r => $"section {r.Section}: {r.Stopped ?? "not the same"}"));
        var again = (ProgramModelOpen.ReadItself(work) ?? throw new Exception("the saved file is not read by CSI ProMax itself")).Model;
        // Rows of the program's definition tables are in the file as records, not as rows: whether the file holds them is
        // asked of the save itself, which must find nothing left to write.
        if (model.DefinitionTables is { Count: > 0 })
        {
            var copy = work + ".again";
            var second = CsiProMax.ProgramFiles.EdbSave.Save(work, ModelFile.FromJson(ModelFile.ToJson(model)), copy);
            // The live load reduction form is written at every save that carries it, its OK being a save of its own in the
            // program: the file held it already when the second file reads the same as the first.
            var held = second.Written && second.Refused.Count == 0 && second.Edits.All(e => e.StartsWith("live load reduction ", StringComparison.Ordinal))
                && ProgramModelOpen.ReadItself(copy) is { } twice && CsiProMax.ProgramFiles.EdbSave.Differences(again, twice.Model).Count == 0;
            // Or the second save wrote the very same bytes (a slab's orthotropic thicknesses, which the text does not say).
            held |= second.Written && second.Refused.Count == 0 && File.ReadAllBytes(copy).AsSpan().SequenceEqual(File.ReadAllBytes(work));
            File.Delete(copy);
            if (!held && (second.Written || second.Refused.Count > 0)) return "a second save still finds: " + string.Join("; ", second.Edits.Concat(second.Refused).Take(8));
        }
        // Compared as the save compares its own read-back: the model's lines, however they are spaced or ordered.
        var apart = CsiProMax.ProgramFiles.EdbSave.Differences(again, ModelFile.FromJson(ModelFile.ToJson(model)));
        // A lone user joint has no line in the file's text (the save itself checks that the file holds the joint).
        apart.RemoveAll(d => d.StartsWith("only in the Engine: POINTASSIGN ", StringComparison.Ordinal) && CsiProMax.E2k.E2kText.Tokenize(d["only in the Engine: ".Length..]) is [_, _, _, "USERJOINT", "\"Yes\""]);
        return apart.Count == 0 ? null : $"{apart.Count} differences: {string.Join(" | ", apart.Take(8))}";
    }

    /// <summary>The first lines of the Engine model's text that differ, so a silent drop says what was dropped.</summary>
    public static string Changed(string was, string now)
    {
        var a = was.Split('\n'); var b = now.Split('\n');
        var at = 0;
        while (at < a.Length && at < b.Length && a[at] == b[at]) at++;
        return string.Join(" / ", b.Skip(Math.Max(0, at - 6)).Take(14).Select(l => l.Trim()));
    }

    /// <summary>
    /// True when every step of a case only reads the model or writes a file of it (an export, a document, a table file):
    /// such a case passes when each step answered, as it has nothing to save (Ehab 2026-12-07: exports are tested too).
    /// </summary>
    public static bool ReadsOnly(string steps) => steps.Split(";;").Select(s => s.Trim()).Where(s => s is not ("SAVE" or "UNDO") && !s.StartsWith("REFUSED|", StringComparison.Ordinal))
        .Select(s => s.Split('|')[0]).All(t => HandModel.Tools.TryGetValue(t, out var tool) && (tool.Ask == Ask.Never || Output(t)));

    /// <summary>A tool that writes or opens a file rather than changing the model.</summary>
    public static bool Output(string tool) => tool.StartsWith("export_", StringComparison.Ordinal) || tool.StartsWith("save_", StringComparison.Ordinal)
        || tool.StartsWith("open_", StringComparison.Ordinal) || tool.StartsWith("import_", StringComparison.Ordinal) || tool.StartsWith("make_", StringComparison.Ordinal)
        || tool.StartsWith("write_", StringComparison.Ordinal) || tool.StartsWith("read_", StringComparison.Ordinal) || tool.StartsWith("list_", StringComparison.Ordinal);

    /// <summary>
    /// A step of an option the program has not (NOTIN|tool|json|words|why): the tool must refuse it with those words, or,
    /// with words "-", take it and change nothing (an option the Engine keeps for another program only). Returns why the
    /// program has not that option, with the tool's own answer; throws when the step changed the model or was refused for
    /// another reason.
    /// </summary>
    public static string NotIn(Action call, Func<string> text, string words, string why)
    {
        var before = text();
        try { call(); }
        catch (Exception ex) when (words != "-")
        {
            if (!ex.Message.Contains(words, StringComparison.Ordinal)) throw new Exception("refused for another reason: " + ex.Message);
            return $"{why} (the Engine: {ex.Message})";
        }
        if (words != "-") throw new Exception($"went through, not refused with '{words}'");
        // A case left out by rule keeps what it set in the Engine's own tables; it is not the file's to hold.
        if (Outcome(why) != "SKIPPED" && text() != before) throw new Exception("changed the model: " + why + " is not so");
        return why + " (the Engine takes it and changes nothing)";
    }

    /// <summary>What a NOTIN case counts as, by its why: "reads only: ..." an answer (WRITTEN), "skipped: ..." left out by
    /// rule (SKIPPED), anything else the other program's (OTHER PROGRAM).</summary>
    public static string Outcome(string why) => why.StartsWith("reads only", StringComparison.Ordinal) ? "WRITTEN" : why.StartsWith("skipped", StringComparison.Ordinal) ? "SKIPPED" : "OTHER PROGRAM";

    /// <summary>True when a case's steps put another model in place of the file's (new_model, open_model_file).</summary>
    public static bool Replaces(string steps) => steps.Split(";;").Any(s => s.Trim().StartsWith("new_model|", StringComparison.Ordinal) || s.Trim().StartsWith("open_model_file|", StringComparison.Ordinal));

    /// <summary>
    /// Objects of one list that name the same thing ("was", else "label" and "direction") are made one, the later's fields
    /// over the earlier's: a case gives the model's whole story or grid list ({ALLSTORIES}, {ALLGRIDS}) and then one entry
    /// with the option it tries.
    /// </summary>
    public static string MergeSame(string json)
    {
        if (!json.Contains("{ALL", StringComparison.Ordinal) && !json.Contains("\"was\"", StringComparison.Ordinal) && !json.Contains("\"label\"", StringComparison.Ordinal)) return json;
        // A model with no grid line in its first system gives {ALLGRIDS} nothing: the list starts with the case's own entry.
        json = json.Replace("[,", "[").Replace(",]", "]");
        JsonNode? root;
        try { root = JsonNode.Parse(json); } catch { return json; }
        static string? Key(JsonNode? n) => n is JsonObject o ? (o["was"]?.ToString() is { } w ? "was:" + w : o["label"]?.ToString() is { } l && o["direction"]?.ToString() is { } d ? $"grid:{l}:{d}" : null) : null;
        var changed = false;
        void Walk(JsonNode? n)
        {
            switch (n)
            {
                case JsonObject o: foreach (var (_, v) in o.ToList()) Walk(v); break;
                case JsonArray a:
                    var seen = new Dictionary<string, JsonObject>();
                    foreach (var item in a.ToList())
                    {
                        Walk(item);
                        if (Key(item) is not { } key) continue;
                        if (!seen.TryGetValue(key, out var first)) { seen[key] = (JsonObject)item!; continue; }
                        foreach (var (k, v) in ((JsonObject)item!).ToList()) first[k] = v?.DeepClone();
                        a.Remove(item);
                        changed = true;
                    }
                    break;
            }
        }
        Walk(root);
        return changed ? root!.ToJsonString() : json;
    }

    /// <summary>
    /// The model's whole story list ({ALLSTORIES}: name, height, was; the base left out, as define_stories takes it) or its
    /// first grid system's grid lines ({ALLGRIDS}: label, direction, coordinate), as JSON objects separated by commas, to
    /// stand in a list.
    /// </summary>
    public static string Whole(StructuralModel m, string key) => key == "ALLSTORIES"
        ? string.Join(",", m.Stories.Skip(1).Select(s => new JsonObject { ["name"] = s.Name, ["height"] = s.Height, ["was"] = s.Name }.ToJsonString()))
        : string.Join(",", m.Grids.Where(g => g.System is null && !string.IsNullOrEmpty(g.Label)).Select(g => new JsonObject { ["label"] = g.Label, ["direction"] = g.Direction, ["coordinate"] = g.Coordinate }.ToJsonString()));

    static string Vars(string json, Dictionary<string, string> vars) => Base(VarsOnly(json, vars));

    /// <summary>{BASE:path}: the bytes of a file an earlier step of the case wrote, base64 (import_tables_excel's data).</summary>
    static string Base(string json) => System.Text.RegularExpressions.Regex.Replace(json, @"\{BASE:([^}]*)\}", x => Convert.ToBase64String(File.ReadAllBytes(x.Groups[1].Value)));

    static string VarsOnly(string json, Dictionary<string, string> vars) => vars.Aggregate(json, (t, kv) => t.Replace("{" + kv.Key + "}", kv.Value));

    /// <summary>Every case into one file, saved after each. A step that says no is the case's own matter (a name taken by an earlier case);
    /// a save that says no is a fault. The model then goes back to the file, and the next case follows.</summary>
    static void Together(string file, string program, string report)
    {
        var work = Path.Combine(Path.GetTempPath(), "cpm-together" + Path.GetExtension(file));
        var folder = Directory.CreateTempSubdirectory("cpm-together-run-").FullName;
        File.Copy(file, work, true);
        OfflineEtabs Open() { var e = new OfflineEtabs(); e.Replace((ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read by CSI ProMax itself")).Model, ""); return e; }
        var (engine, saved, steps, refused) = (Open(), 0, new List<string>(), new List<string>());
        using var log = new StreamWriter(report) { AutoFlush = true };
        var only = Environment.GetEnvironmentVariable("CPM_CASES_ONLY")?.Split('|'); // some cases alone, in the file's order
        foreach (var (name, text) in Read(program))
        {
            if (only?.Any(o => name.Contains(o, StringComparison.OrdinalIgnoreCase)) == false) continue;
            if (ReadsOnly(text) || Replaces(text) || text.Contains("UNDO", StringComparison.Ordinal) || text.Contains("NOTIN|", StringComparison.Ordinal) || text.Contains("REFUSED|", StringComparison.Ordinal)) continue;
            var (saving, vars) = (false, new Dictionary<string, string>());
            try
            {
                var ctx = new CsiProMax.Assistant.FieldContext(program == "safe" ? CsiProgram.Safe : CsiProgram.Sap2000, folder, engine);
                ctx.Offer(HandModel.Tools.Values);
                foreach (var raw in (Fill(text, engine.Model) + ";;SAVE").Split(";;"))
                {
                    var step = raw.Trim();
                    if (step == "SAVE") { saving = true; engine.SaveIntoOpenedFile(); saving = false; continue; }
                    var keep = step.LastIndexOf("}=>", StringComparison.Ordinal) is var k and > 0 ? step[(k + 3)..] : null;
                    if (keep is not null) step = step[..(step.Length - keep.Length - 2)];
                    var bar = step.IndexOf('|');
                    var names = Made(ctx.Call(step[..bar], MergeSame(Vars(step[(bar + 1)..], vars))));
                    if (keep is not null && names.Count > 0) vars[keep] = names[0];
                    if (keep is not null && names.Count > 1) vars[keep + "2"] = names[1];
                }
                saved++;
            }
            catch (Exception ex)
            {
                (saving ? refused : steps).Add(name);
                log.WriteLine($"{(saving ? "SAVE REFUSED" : "STEP")}\t{name}\t{ex.Message}");
                engine = Open();
            }
        }
        log.WriteLine($"TOTAL\tsaved {saved}, a step said no {steps.Count}, saves refused {refused.Count}");
        Directory.Delete(folder, true);
        if (refused.Count > 0) throw new Exception($"{refused.Count} saves refused, {saved} saved: " + string.Join("; ", refused.Take(20)));
    }

    /// <summary>One test per case of <paramref name="program"/>'s file, on each of the files named (separated by '|').</summary>
    public static IEnumerable<(string, Action)> Tests(string program, string? files, string prefix)
    {
        // CPM_CASES_TOGETHER=report file: every case after one another into ONE file, a save after each (the full test of 0.5.3, 2027-01-02).
        if (Environment.GetEnvironmentVariable("CPM_CASES_TOGETHER") is { Length: > 0 } report)
        {
            foreach (var file in (files ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries))
                yield return ($"{prefix}: every case into one file, {Path.GetFileName(file)}", () => Together(file, program, report));
            yield break;
        }
        foreach (var file in (files ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries))
            foreach (var (name, steps) in Read(program))
                yield return ($"{prefix}: {name} on {Path.GetFileName(file)}", () =>
                {
                    // A file the Engine does not read fails every case at once with the reader's reason, not after a copy
                    // and a read per case (SAFE on two real models: about 14 hours; 0.4.114 report gap F6, Ehab 2026-12-13).
                    if (ModelReadable.Why(file) is { } why) throw new Exception(ModelReadable.Failure(file, why));
                    Console.WriteLine("      " + Run(file, program, steps));
                });
    }
}
