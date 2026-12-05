using System.Globalization;
using System.Text.RegularExpressions;
using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Saves the Engine's model into the ETABS model file it was opened from, without the program (Ahmed 2026-12-05,
/// "proceed": the Engine works on the .EDB itself). The model as the file holds it and the model as the Engine has it
/// are compared object by object; each difference becomes the writer's own edit (<see cref="EdbEdits"/>), applied to
/// the file's records. The written file is then read back and its model must be the Engine's, line for line: anything
/// the writer does not know, or a read-back that differs, is named and nothing is written, so the caller falls back to
/// the text file (.e2k) route.
/// </summary>
public static class EdbSave
{
    /// <summary><paramref name="Saved"/> is the written file's model, read back: what the Engine holds from then on
    /// (ETABS's own consequences of an edit, such as the load case a new pattern gets, are in it).</summary>
    public sealed record Result(bool Written, IReadOnlyList<string> Edits, IReadOnlyList<string> Refused, StructuralModel? Saved = null);

    static readonly string[] PatternTypes = ["", "Dead", "Super Dead", "Live", "Reducible Live", "Seismic", "Wind", "Snow", "Other", "", "Temperature", "Roof Live"];

    /// <summary>The file's model, read without the program, as the Engine opens it.</summary>
    public static StructuralModel Open(string path)
    {
        var file = ProgramFile.Read(path);
        var model = E2kReader.Read(EdbModel.E2k(file));
        model.Target = file.Program.StartsWith("SAFE", StringComparison.Ordinal) ? "safe" : "etabs";
        return model;
    }

    /// <summary>Writes <paramref name="target"/> into a copy of <paramref name="source"/> at <paramref name="output"/>
    /// (which may be the source itself). Nothing is written unless every difference is one the writer makes and the
    /// file read back gives the target's model.</summary>
    public static Result Save(string source, StructuralModel target, string output)
    {
        var file = ProgramFile.Read(source);
        if (!EdbEdits.Writes(file.Program))
            return new Result(false, [], [$"{file.Program.Trim()}'s own file is not written by the Engine until {file.Program.Trim()}'s own saves of single changes prove each edit"]);
        var (text, names) = EdbModel.E2kWithNames(file);
        var before = E2kReader.Read(text);
        var refused = new List<string>();
        var edits = new List<string>();
        // What the text file has no place for (rows of ETABS's own definition tables, SAP2000/SAFE extras) is not in the
        // read-back comparison, so a change to it is refused here rather than left out unsaid.
        foreach (var (what, a, b) in new (string, object?, object?)[] { ("definition table rows", before.DefinitionTables, target.DefinitionTables), ("program extras", before.Extras, target.Extras) })
            if (System.Text.Json.JsonSerializer.Serialize(a) != System.Text.Json.JsonSerializer.Serialize(b)) refused.Add($"a change to {what} is not written into the .EDB by the Engine yet");
        foreach (var c in target.Combos.Where(c => c.Notes is not null || c.Auto)) if (before.Combos.FirstOrDefault(b => b.Name == c.Name) is not { } was || was.Notes != c.Notes || was.Auto != c.Auto) refused.Add($"combination {c.Name}: notes or auto design combination are not written into the .EDB by the Engine yet");
        var plan = Plan(before, target, names, refused, edits);
        if (refused.Count > 0) return new Result(false, edits, refused);
        if (plan.Count == 0) return new Result(false, edits, []);

        ProgramModel model;
        try
        {
            model = ProgramModel.Open(file);
            // A changed model has no results any more, as ETABS drops them when the engineer unlocks it.
            edits.AddRange(AnalysisResults.Clear(model).Select(line => "results cleared: " + line));
        }
        catch (Exception e) when (e is InvalidDataException or NotSupportedException) { return new Result(false, edits, [e.Message]); }
        var writer = new EdbEdits(model);
        foreach (var (what, step) in plan)
        {
            try { step(writer); }
            catch (Exception e) when (e is InvalidDataException or InvalidOperationException or ArgumentException or NotSupportedException)
            {
                refused.Add($"{what}: {e.Message}");
            }
        }
        if (refused.Count > 0) return new Result(false, edits, refused);
        var bytes = model.Write();

        // The proof: the written file, read back, is the Engine's model.
        var back = E2kReader.Read(EdbModel.E2k(ProgramFile.Read(bytes)));
        // A new load pattern gets its own linear static case, and a gravity one goes into the P-Delta load set, as ETABS
        // does it (EdbEdits.AddLoadPattern): those lines are the program's, not a difference.
        var added = target.LoadPatterns.Select(p => $"\"{p.Name}\"").Except(before.LoadPatterns.Select(p => $"\"{p.Name}\"")).ToList();
        static bool Own(string line, string quoted) => line.StartsWith("LOADCASE " + quoted + " ", StringComparison.Ordinal)
            || line.StartsWith("PDELTA ", StringComparison.Ordinal) && line.Contains(" " + quoted + " ", StringComparison.Ordinal);
        const string fileOnly = "only in the file: ";
        var differ = Differences(back, target).Where(d => !(d.StartsWith(fileOnly, StringComparison.Ordinal) && added.Any(a => Own(d[fileOnly.Length..], a)))).ToList();
        if (differ.Count > 0) return new Result(false, edits, differ.Select(d => "read back: " + d).Take(12).ToList());
        var temp = output + ".writing";
        File.WriteAllBytes(temp, bytes);
        File.Move(temp, output, overwrite: true);
        return new Result(true, edits, [], back);
    }

    /// <summary>The lines in which two models' text files differ (each line once, as "only in file" / "only in Engine").</summary>
    public static List<string> Differences(StructuralModel file, StructuralModel engine)
    {
        var a = Lines(file);
        var b = Lines(engine);
        var list = new List<string>();
        foreach (var (line, n) in a) if (b.GetValueOrDefault(line) < n) list.Add("only in the file: " + line);
        foreach (var (line, n) in b) if (a.GetValueOrDefault(line) < n) list.Add("only in the Engine: " + line);
        return list;
    }

    static Dictionary<string, int> Lines(StructuralModel m)
    {
        var count = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var raw in E2kWriter.Write(m).Split('\n'))
        {
            var line = Regex.Replace(raw.Trim(), @"\s+", " ");
            if (line.Length == 0 || line.StartsWith('$') || line.StartsWith("PROGRAM ", StringComparison.Ordinal)) continue;
            count[line] = count.GetValueOrDefault(line) + 1;
        }
        return count;
    }

    /// <summary>Each difference between the two models as the writer's edit, or a refusal naming it.</summary>
    static List<(string What, Action<EdbEdits> Step)> Plan(StructuralModel was, StructuralModel now, EdbModel.ObjectNames names, List<string> refused, List<string> edits)
    {
        var plan = new List<(string, Action<EdbEdits>)>();
        void Do(string what, Action<EdbEdits> step) { plan.Add((what, step)); edits.Add(what); }
        void No(string what) => refused.Add(what + " is not written into the .EDB by the Engine yet");

        // Load patterns: new ones of a type the model has.
        var patterns = was.LoadPatterns.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var p in now.LoadPatterns.Where(p => !patterns.Contains(p.Name)))
        {
            var type = Array.FindIndex(PatternTypes, t => t.Equals(p.Type, StringComparison.OrdinalIgnoreCase));
            if (type <= 0 || p.Extra.Count > 0 || p.Auto is not null) { No($"load pattern {p.Name} ({p.Type})"); continue; }
            var sw = p.SelfWeight;
            Do($"add load pattern {p.Name} ({p.Type})", e => e.AddLoadPattern(p.Name, type, sw));
        }
        foreach (var p in was.LoadPatterns.Where(p => now.LoadPatterns.All(q => q.Name != p.Name))) No($"deleting load pattern {p.Name}");

        // Combinations: new linear-add ones.
        var combos = was.Combos.Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        foreach (var c in now.Combos.Where(c => !combos.Contains(c.Name)))
        {
            var cases = new List<(string, double)>();
            var ok = !c.Auto && c.Notes is null;
            foreach (var l in c.Lines)
            {
                if (E2kText.Value(l, "TYPE") is { } type) { ok &= type.Equals("Linear Add", StringComparison.OrdinalIgnoreCase) && l.Count == 2; continue; }
                if ((E2kText.Value(l, "LOADCASE") ?? E2kText.Value(l, "LOADCOMBO")) is { } name && E2kText.Value(l, "SF") is { } sf && E2kText.TryNumber(sf, out var scale)
                    && E2kText.Value(l, "LOADCASE") is not null) cases.Add((name, scale));
                else ok = false;
            }
            if (!ok || cases.Count == 0) { No($"combination {c.Name}"); continue; }
            Do($"add combination {c.Name}", e => e.AddCombination(c.Name, cases));
        }
        foreach (var c in was.Combos.Where(c => now.Combos.All(q => q.Name != c.Name))) No($"deleting combination {c.Name}");

        // Frames: section, angle and modifiers on frames the file has.
        var wasLines = was.LineAssigns.GroupBy(a => (a.Label, a.Story)).ToDictionary(g => g.Key, g => g.First());
        foreach (var a in now.LineAssigns)
        {
            if (!wasLines.TryGetValue((a.Label, a.Story), out var old)) continue;
            if (!names.Frames.TryGetValue((a.Label, a.Story), out var unique)) { No($"frame {a.Label} at {a.Story} (not found in the file)"); continue; }
            var label = $"frame {a.Label} at {a.Story}";
            if (a.Section != old.Section && a.Section is { Length: > 0 } section) Do($"{label}: section {section}", e => e.SetFrameSection(unique, section));
            var (angleWas, angleNow) = (Number(old.Extra, "ANG") ?? 0, Number(a.Extra, "ANG") ?? 0);
            if (angleWas != angleNow) Do($"{label}: angle {N(angleNow)}", e => e.SetFrameAngle(unique, angleNow));
            var (modsWas, modsNow) = (FrameModifiers(old.Extra), FrameModifiers(a.Extra));
            if (!modsWas.SequenceEqual(modsNow)) Do($"{label}: modifiers {string.Join(" ", modsNow.Select(N))}", e => e.SetFrameModifiers(unique, modsNow));
            var restWas = Rest(old.Extra, "ANG", FrameModifierKeys);
            if (restWas != Rest(a.Extra, "ANG", FrameModifierKeys)) No($"{label}: other assignments");
        }

        // Areas: property, diaphragm and pier label on areas the file has.
        var wasAreas = was.AreaAssigns.GroupBy(a => (a.Label, a.Story)).ToDictionary(g => g.Key, g => g.First());
        foreach (var a in now.AreaAssigns)
        {
            if (!wasAreas.TryGetValue((a.Label, a.Story), out var old)) continue;
            if (!names.Areas.TryGetValue((a.Label, a.Story), out var unique)) { No($"area {a.Label} at {a.Story} (not found in the file)"); continue; }
            var label = $"area {a.Label} at {a.Story}";
            if (a.Section != old.Section && a.Section is { Length: > 0 } section) Do($"{label}: property {section}", e => e.SetAreaProperty(unique, section));
            if (a.Diaphragm != old.Diaphragm)
            {
                if (a.Diaphragm is { Length: > 0 } d) Do($"{label}: diaphragm {d}", e => e.SetAreaDiaphragm(unique, d));
                else No($"{label}: removing its diaphragm");
            }
            var (pierWas, pierNow) = (Text(old.Extra, "PIER"), Text(a.Extra, "PIER"));
            if (pierWas != pierNow)
            {
                if (pierNow is { Length: > 0 } p) Do($"{label}: pier {p}", e => e.SetAreaPier(unique, p));
                else No($"{label}: removing its pier label");
            }
            if (Rest(old.Extra, "PIER", []) != Rest(a.Extra, "PIER", [])) No($"{label}: other assignments");
        }

        // Joint restraints: fixed or pinned.
        var wasJoints = was.PointAssigns.GroupBy(a => (a.Point, a.Story)).ToDictionary(g => g.Key, g => g.First());
        foreach (var a in now.PointAssigns)
        {
            var old = wasJoints.GetValueOrDefault((a.Point, a.Story));
            if ((old?.Restraint ?? "") == (a.Restraint ?? "")) continue;
            if (!names.Joints.TryGetValue((a.Point, a.Story), out var unique)) { No($"joint {a.Point} at {a.Story} (not found in the file)"); continue; }
            var set = (a.Restraint ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var pinned = set.SetEquals(["UX", "UY", "UZ"]);
            var fixd = set.SetEquals(["UX", "UY", "UZ", "RX", "RY", "RZ"]);
            if (old?.Restraint is not { Length: > 0 } || !(pinned || fixd)) { No($"joint {a.Point} at {a.Story}: restraint {a.Restraint}"); continue; }
            Do($"joint {a.Point} at {a.Story}: {(pinned ? "pinned" : "fixed")}", e => e.SetRestraint(unique, pinned));
        }

        // Uniform gravity loads on frames and areas, one new load where the object had none in that pattern.
        foreach (var (kind, wasLoads, nowLoads) in new (string, IEnumerable<ObjectLoad>, IEnumerable<ObjectLoad>)[]
                 { ("frame", was.LineLoads, now.LineLoads), ("area", was.AreaLoads, now.AreaLoads) })
        {
            var a = wasLoads.Select(Key).GroupBy(k => k).ToDictionary(g => g.Key, g => g.Count());
            var b = nowLoads.Select(Key).GroupBy(k => k).ToDictionary(g => g.Key, g => g.Count());
            foreach (var l in nowLoads)
            {
                var key = Key(l);
                if (a.GetValueOrDefault(key) >= b[key]) continue;
                a[key] = a.GetValueOrDefault(key) + 1;
                var label = $"{kind} {l.Object} at {l.Story}";
                var unique = kind == "frame" ? names.Frames.GetValueOrDefault((l.Object, l.Story)) : names.Areas.GetValueOrDefault((l.Object, l.Story));
                var type = E2kText.Value(l.Tokens, "TYPE");
                var dir = E2kText.Value(l.Tokens, "DIR");
                var value = Number(l.Tokens, kind == "frame" ? "FVAL" : "FVAL");
                if (unique is null || type is not "UNIFF" || dir is not "GRAV" || value is null || l.Tokens.Count != 8) { No($"{label}: load {string.Join(" ", l.Tokens)}"); continue; }
                var (pattern, v) = (l.Pattern, value.Value);
                if (kind == "frame") Do($"{label}: {N(v)} in {pattern}", e => e.AddFrameDistributedLoad(unique, pattern, v));
                else Do($"{label}: {N(v)} in {pattern}", e => e.AddAreaGravityLoad(unique, pattern, v));
            }
            foreach (var (key, n) in a) if (b.GetValueOrDefault(key) < n) No($"deleting or changing a {kind} load ({key})");
        }
        static string Key(ObjectLoad l) => l.Object + "|" + l.Story + "|" + string.Join(" ", l.Tokens);

        // Everything else the two models hold, compared as text: any other difference is named.
        var covered = new HashSet<string>(StringComparer.Ordinal) { "LOADPATTERN", "COMBO", "LINEASSIGN", "AREAASSIGN", "POINTASSIGN", "LINELOAD", "SHELLUNIFORMLOAD", "AREALOAD" };
        foreach (var d in Differences(was, now))
        {
            var word = d.Split(": ", 2)[1].Split(' ')[0];
            if (covered.Contains(word) || word == "LOADCASE" && plan.Any(p => p.Item1.StartsWith("add load pattern", StringComparison.Ordinal))) continue;
            refused.Add(d.Replace("only in the Engine: ", "the Engine's line ").Replace("only in the file: ", "the file's line ") + " is not written into the .EDB yet");
            if (refused.Count > 20) break;
        }
        return plan;
    }

    static readonly string[] FrameModifierKeys = ["AMOD", "A2MOD", "A3MOD", "JMOD", "I2MOD", "I3MOD", "MMOD", "WMOD"];

    static List<double> FrameModifiers(List<List<string>> extra) => FrameModifierKeys.Select(k => Number(extra, k) ?? 1).ToList();

    static double? Number(List<List<string>> extra, string key) => E2kText.Value(extra.SelectMany(l => l).ToList(), key) is { } v && E2kText.TryNumber(v, out var d) ? d : null;
    static double? Number(List<string> tokens, string key) => E2kText.Value(tokens, key) is { } v && E2kText.TryNumber(v, out var d) ? d : null;
    static string? Text(List<List<string>> extra, string key) => extra.Select(l => E2kText.Value(l, key)).FirstOrDefault(v => v is not null);

    /// <summary>An assignment's words with the given keys and their values left out.</summary>
    static string Rest(List<List<string>> extra, string key, string[] more)
    {
        var words = extra.SelectMany(l => l).ToList();
        var o = new List<string>();
        for (var i = 0; i < words.Count; i++)
        {
            if ((words[i] == key || more.Contains(words[i])) && i + 1 < words.Count) { i++; continue; }
            o.Add(words[i]);
        }
        return string.Join(" ", o);
    }

    static string N(double v) => v.ToString("R", CultureInfo.InvariantCulture);
}
