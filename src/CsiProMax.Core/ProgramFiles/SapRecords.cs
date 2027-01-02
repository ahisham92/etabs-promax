using System.Globalization;
using CsiProMax.E2k;
using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Whole records SAP2000 26.3 was first seen to save on 2026-12-31 (saves MD and UG): the fireproofing of a frame, a virtual work named set and what Analyze > Modify Undeformed Geometry
/// keeps. Until then the Engine kept them beside the .SDB (SapKept). They name frames, load patterns and load cases by their place, so a save that changes anything else writes them again last.
/// </summary>
static class SapRecords
{
    const string Fire = "FRAME FIREPROOFING ASSIGNMENTS", Work = "NAMED SETS - VIRTUAL WORK", Displacements = "STEEL FRAME DESIGN LATERAL DISPLACEMENT TARGETS", Periods = "STEEL FRAME DESIGN TIME PERIOD TARGETS", Joints = "JOINT COORDINATES", Requests = "AREA DESIGN REQUESTS";
    static readonly (long Number, string Word)[] FireTypes = [(1, "Sprayed (Auto Perimeter)"), (2, "Sprayed (User Perimeter)"), (3, "Concrete Encased")];
    static readonly string[] Target = ["TargetGX", "TargetGY", "TargetGZ"], Original = ["OriginalGX", "OriginalGY", "OriginalGZ"];
    static readonly string[] Global = ["TargetCase", "TargetStage", "TargetSF", "SModeCase", "SModeNumber", "SModeDispl", "ModCSys", "ModDirX", "ModDirY", "ModDirZ"];

    /// <summary>What Modify Undeformed Geometry keeps: 0 nothing, 1 a target displacement, 2 a mode's shape; its values by their table fields; and each joint's target or original place.</summary>
    public sealed record Geometry(int Kind, Dictionary<string, string> Values, Dictionary<string, double[]> Places);

    /// <summary>The rows that go into the file.</summary>
    public sealed record Content(List<Dictionary<string, string>> Fire, List<Dictionary<string, string>> Work, Geometry Shape, List<SapSets.Set> Sets, Dictionary<string, (double Length, double Start)> Advanced, List<Dictionary<string, string>> Targets, List<DesignChoices.ShellRequest> Requests)
    {
        public string RequestText => DesignChoices.Said(Requests);
        public string TargetText => Text(Targets);
        static string Text(IEnumerable<Dictionary<string, string>> rows) => string.Join("\n", rows.Select(r => string.Join("|", r.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + "=" + Plain(x.Value)))).Order(StringComparer.Ordinal));
        static string Plain(string v) => E2kText.TryNumber(v, out var n) ? Math.Round(n, 9).ToString("G9", CultureInfo.InvariantCulture) : v;
        public string FireText => Text(Fire);
        public string WorkText => Text(Work);
        public string AdvancedText => string.Join("|", Advanced.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => FormattableString.Invariant($"{p.Key}:{p.Value.Length:G9},{p.Value.Start:G9}")));
        public string ShapeText => Shape.Kind + Text([Shape.Values]) + string.Join("|", Shape.Places.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + ":" + string.Join(",", p.Value.Select(v => Math.Round(v, 8).ToString("G12", CultureInfo.InvariantCulture)))));
    }

    static string At(Dictionary<string, string> r, string k) => r.GetValueOrDefault(k) ?? "";
    static double Value(Dictionary<string, string> r, string k) => E2kText.TryNumber(At(r, k), out var v) ? v : 0;
    static string Yes(Value? v) => v!.Number != 0 ? "Yes" : "No";
    static double[]? Three(Dictionary<string, string> r, string[] keys) => keys.Select(k => E2kText.TryNumber(At(r, k), out var v) ? v : double.NaN).ToArray() is var v && v.All(double.IsFinite) ? v : null;

    /// <summary>Takes what has a record out of the kept ones; the rest stays beside the file.</summary>
    public static (List<SapKept.Item> Left, Content Content) Split(List<SapKept.Item> kept, Dictionary<string, List<Dictionary<string, string>>> tables)
    {
        var gone = new HashSet<SapKept.Item>();
        // The names of one type alone: SapSets asks for the cases of a type, "Case@LinSteady".
        HashSet<string> Typed(string table, string key, string type) => (tables.FirstOrDefault(t => t.Key.Equals(table, StringComparison.OrdinalIgnoreCase)).Value ?? []).Where(r => At(r, "Type") == type).Select(r => At(r, key)).ToHashSet(StringComparer.Ordinal);
        HashSet<string> Names(string table, string field) => table.EndsWith('*') ? tables.Where(t => t.Key.StartsWith(table[..^1], StringComparison.OrdinalIgnoreCase)).SelectMany(t => t.Value).Select(r => At(r, field)).ToHashSet(StringComparer.Ordinal) : (tables.FirstOrDefault(t => t.Key.Equals(table, StringComparison.OrdinalIgnoreCase)).Value ?? []).Select(r => At(r, field)).ToHashSet(StringComparer.Ordinal);
        List<Dictionary<string, string>> Rows(string table, Func<Dictionary<string, string>, bool> fits)
        {
            var rows = new List<Dictionary<string, string>>();
            foreach (var g in kept.Where(k => k.WholeRow && k.Table.Equals(table, StringComparison.OrdinalIgnoreCase)).GroupBy(k => k.Object))
            {
                var r = g.ToDictionary(k => k.Field, k => k.Value, StringComparer.OrdinalIgnoreCase);
                if (!fits(r)) continue;
                gone.UnionWith(g);
                rows.Add(r);
            }
            return rows;
        }
        // What SAP2000's export says where nothing was given.
        static void Usual(Dictionary<string, string> r, params (string Field, string Value)[] usual) { foreach (var (field, value) in usual) if (At(r, field).Length == 0) r[field] = value; }
        var fire = kept.Exists(k => k.Table.Equals(Fire, StringComparison.OrdinalIgnoreCase)) ? Rows(Fire, r => Array.Exists(FireTypes, t => t.Word.Equals(At(r, "Type"), StringComparison.OrdinalIgnoreCase))) : [];
        // Of a frame that is no longer in the model the row says nothing.
        if (fire.Count > 0 && Names("CONNECTIVITY - FRAME", "Frame") is var frames) fire.RemoveAll(r => !frames.Contains(At(r, "Frame")));
        foreach (var r in fire)
        {
            foreach (var k in new[] { "WtPerLen", FireType(At(r, "Type")) == 2 ? "TopFlange" : "UserPerim" }) r.Remove(k);
            Usual(r, FireType(At(r, "Type")) == 2 ? [] : [("TopFlange", "No")]);
            Usual(r, ("SelfWt", "Yes"), ("GravLoad", "Yes"), ("LoadPat", "None"));
        }
        var cases = Names("LOAD CASE DEFINITIONS", "Case");
        var work = Rows(Work, r => At(r, "VWNamedSet").Length > 0 && cases.Contains(At(r, "ForceCase")) && cases.Contains(At(r, "DisplCase")) && At(r, "ValueType") is "" or "Relative");

        foreach (var r in work) Usual(r, ("ShowValues", "Yes"), ("ValueType", "Relative"));

        // The steel design targets (Design > Steel Frame Design > Set Displacement Targets and Set Time Period Targets).
        var targets = Rows(Displacements, r => Value(r, "MaxDispl") > 0 && cases.Contains(At(r, "StaticCase")) && Names(Joints, "Joint").Contains(At(r, "PointObj")));
        targets.AddRange(Rows(Periods, r => Value(r, "Period") > 0 && Value(r, "ModeNum") >= 1 && cases.Contains(At(r, "ModalCase"))));
        foreach (var r in targets) Usual(r, ("Active", "Yes"));

        // Define Design Requests of concrete shell design: SAP2000's table has a row for each group and combination of a request, the longer list going on alone; the notes
        // are the Engine's own column. SAP2000 26's record has them (NPQ8's R1, 2026-12-31); an older file has no such list, so there they stay beside it.
        List<DesignChoices.ShellRequest> requests = [];
        if ((tables.GetValueOrDefault("PROGRAM CONTROL")?.FirstOrDefault()?.GetValueOrDefault("Version") ?? "").Split('.')[0] is var major && (!int.TryParse(major, out var release) || release >= 26))
        {
            var (groups, combos) = (Names("GROUPS 1 - DEFINITIONS", "GroupName"), Names("COMBINATION DEFINITIONS", "ComboName"));
            foreach (var g in Rows(Requests, r => At(r, "Request").Length > 0).GroupBy(r => At(r, "Request")))
            {
                List<string> Of(string field, HashSet<string> there) => [.. g.Select(r => At(r, field)).Where(n => n.Length > 0).Select(n => there.FirstOrDefault(t => t.Equals(n, StringComparison.OrdinalIgnoreCase)) ?? (n.Equals("ALL", StringComparison.OrdinalIgnoreCase) ? "ALL" : "")).Where(n => n.Length > 0).Distinct(StringComparer.Ordinal)];
                requests.Add(new(g.Key, g.Select(r => At(r, "Notes")).FirstOrDefault(n => n.Length > 0) ?? "", Of("Group", groups), Of("LoadCombo", combos)));
            }
        }

        var works = work.Select(r => At(r, "VWNamedSet")).ToHashSet(StringComparer.Ordinal);
        var known = new Dictionary<(string, string), HashSet<string>>();
        var sets = SapSets.Split(kept, gone, (table, field) => table == Work ? works : known.TryGetValue((table, field), out var n) ? n : known[(table, field)] = field.Split('@') is [var key, var type] ? Typed(table, key, type) : Names(table, field));

        // Where a frame begins along its nonprismatic section, and the section's whole length: Advanced. Default is what a frame with neither has.
        var advanced = new Dictionary<string, (double, double)>(StringComparer.Ordinal);
        foreach (var g in kept.Where(k => k.Key == "Frame" && k.Field.StartsWith("NPSect", StringComparison.Ordinal)).GroupBy(k => k.Object))
        {
            var r = g.ToDictionary(k => k.Field, k => k.Value, StringComparer.Ordinal);
            gone.UnionWith(g);
            if (At(r, "NPSectType") != "Default" && E2kText.TryNumber(At(r, "NPSectLen"), out var length) && length > 0) advanced[g.Key] = (length, E2kText.TryNumber(At(r, "NPSectRD"), out var start) ? start : 0);
        }

        var joints = kept.Where(SapKept.IsTarget).GroupBy(k => k.Object).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var places = new Dictionary<string, double[]>(StringComparer.Ordinal);
        foreach (var f in Global) if (joints.Values.SelectMany(j => j).FirstOrDefault(k => k.Field == f) is { } k) values[f] = k.Value;
        var kind = values.ContainsKey("SModeCase") ? 2 : S2k.SapUndeformed.ToTargetNow((tables.FirstOrDefault(t => t.Key.Equals(Joints, StringComparison.OrdinalIgnoreCase)).Value ?? []).Count,
            joints.Values.Count(j => j.Exists(k => k.Field == "TargetGX")), values.ContainsKey("TargetCase")) ? 1 : 0;
        var stage = values.GetValueOrDefault("TargetStage") is not { } s || int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out _);
        foreach (var (name, items) in joints)
        {
            var r = items.ToDictionary(k => k.Field, k => k.Value, StringComparer.Ordinal);
            var (target, original) = (Three(r, Target), Three(r, Original));
            if ((kind == 2 ? original : target ?? original) is { } place) places[name] = place;
            gone.UnionWith(items.Where(k => k.Field != "TargetStage" || stage));
            // SAP2000 keeps one place of a joint: where a target set by hand is not the original place, the original one stays beside the file.
            if (kind != 2 && original is not null && target is not null && original.Zip(target).Any(x => Math.Abs(x.First - x.Second) > 1e-8)) gone.ExceptWith(items.Where(k => Original.Contains(k.Field)));
        }
        if (!stage) values.Remove("TargetStage");
        return (kept.Where(k => !gone.Contains(k)).ToList(), new(fire, work, new(kind, values, places), sets, advanced, targets, requests));
    }

    /// <summary>The steps that bring the file's records to these, and what must follow every other change (their places in the lists of frames, patterns and cases).</summary>
    public static (List<(string What, Action<SdbEdits> Step)> Steps, List<(string What, Action<SdbEdits> Step)> After) Steps(Content was, Content now)
    {
        List<(string, Action<SdbEdits>)> steps = [], after = [];
        void One(string what, bool differs, bool any, Action<SdbEdits> step) { if (differs) steps.Add((what, step)); if (differs || any) after.Add((what, step)); }
        One(now.Fire.Count == 0 ? "no fireproofing on any frame" : $"fireproofing of frame{(now.Fire.Count == 1 ? "" : "s")} {string.Join(", ", now.Fire.Take(8).Select(r => At(r, "Frame")))}{(now.Fire.Count > 8 ? " and more" : "")}", was.FireText != now.FireText, now.Fire.Count > 0, e => e.PutFireproofing(now.Fire));
        One(now.Work.Count == 0 ? "no virtual work named set" : $"virtual work named sets {string.Join(", ", now.Work.Select(r => At(r, "VWNamedSet")))}", was.WorkText != now.WorkText, now.Work.Count > 0, e => e.PutVirtualWorkSets(now.Work));
        foreach (var kind in SapSets.Kinds)
        {
            var (old, sets) = (was.Sets.FindAll(s => s.Kind == kind), now.Sets.FindAll(s => s.Kind == kind));
            One(sets.Count == 0 ? $"no {kind.What}" : $"{kind.What}s {string.Join(", ", sets.Select(s => s.Name))}", string.Join("\n\n", old.Select(s => s.Text)) != string.Join("\n\n", sets.Select(s => s.Text)), sets.Count > 0, e => e.PutNamedSets(kind, sets));
        }
        One(now.Advanced.Count == 0 ? "no advanced nonprismatic parameters on any frame" : $"nonprismatic parameters of frame{(now.Advanced.Count == 1 ? "" : "s")} {string.Join(", ", now.Advanced.Keys.Take(8))}{(now.Advanced.Count > 8 ? " and more" : "")}", was.AdvancedText != now.AdvancedText, now.Advanced.Count > 0, e => e.PutAdvanced(now.Advanced));
        One(now.Targets.Count == 0 ? "no steel design target" : $"steel design targets {string.Join(", ", now.Targets.Select(TargetSaid))}", was.TargetText != now.TargetText, now.Targets.Count > 0, e => e.PutDesignTargets(now.Targets));
        One(now.Requests.Count == 0 ? "no concrete shell design request" : $"concrete shell design requests {string.Join(", ", now.Requests.Select(r => r.Name))}", was.RequestText != now.RequestText, now.Requests.Count > 0, e => e.PutShellRequests(now.Requests));
        One(now.Shape.Kind switch { 1 => $"undeformed geometry for the target displacement of {now.Shape.Values["TargetCase"]}", 2 => $"undeformed geometry in the shape of a mode of {now.Shape.Values["SModeCase"]}", _ => now.Shape.Places.Count > 0 ? "target joint positions" : "the original undeformed geometry" },
            was.ShapeText != now.ShapeText, now.Shape.Kind != 0 || now.Shape.Places.Count > 0, e => e.PutUndeformedGeometry(now.Shape));
        return (steps, after);
    }

    static string TargetSaid(Dictionary<string, string> r) => At(r, "PointObj").Length > 0 ? $"{At(r, "MaxDispl")} at joint {At(r, "PointObj")} in {At(r, "StaticCase")}" : $"{At(r, "Period")} s for mode {At(r, "ModeNum")} of {At(r, "ModalCase")}";

    /// <summary>What was asked for and did not come back as it was, for the save's own proof.</summary>
    public static IEnumerable<string> Lost(Content asked, Content got)
    {
        foreach (var (what, key, a, b) in new[] { ("the fireproofing of frame", "Frame", asked.Fire, got.Fire), ("virtual work named set", "VWNamedSet", asked.Work, got.Work) })
        {
            var back = b.GroupBy(r => At(r, key)).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
            foreach (var r in a)
                if (!back.TryGetValue(At(r, key), out var h) || r.Any(x => !(E2kText.TryNumber(x.Value, out var v) && E2kText.TryNumber(At(h, x.Key), out var w) ? Math.Abs(v - w) <= 1e-9 * Math.Max(1, Math.Abs(v)) : x.Value.Equals(At(h, x.Key), StringComparison.OrdinalIgnoreCase)))) yield return $"{what} {At(r, key)} came back otherwise";
            if (b.Count > a.Count) yield return $"{what} has {b.Count - a.Count} more in the file";
        }
        foreach (var set in asked.Sets)
            if (got.Sets.Find(x => x.Kind == set.Kind && x.Name == set.Name) is not { } readSet || !set.HeldBy(readSet)) yield return $"{set.Kind.What} {set.Name} came back otherwise";
        if (got.Sets.Count > asked.Sets.Count) yield return $"the file has {got.Sets.Count - asked.Sets.Count} more named sets";
        if (asked.AdvancedText != got.AdvancedText) yield return "the nonprismatic parameters of the frames came back otherwise";
        if (asked.TargetText != got.TargetText) yield return "the steel design targets came back otherwise";
        if (asked.RequestText != got.RequestText) yield return "the concrete shell design requests came back otherwise";
        var (s, t) = (asked.Shape, got.Shape);
        if (s.Kind != t.Kind || s.Places.Any(p => !(t.Places.TryGetValue(p.Key, out var place) ? p.Value.Zip(place).All(x => Math.Abs(x.First - x.Second) <= 1e-6) : s.Kind == 0))) yield return "the undeformed geometry came back otherwise";
    }

    /// <summary>The records of the file as rows, in SAP2000's own fields (its exports of MD). What is kept beside the file for the same object wins.</summary>
    public static List<SapKept.Item> Read(Value root, IReadOnlyList<SapKept.Item> beside)
    {
        var items = new List<SapKept.Item>();
        var row = 200000;
        string? Name(string list, long at) => root.Field(list)?.Items is { } l && at >= 1 && at <= l.Count ? l[(int)at - 1].Field("Name")?.Text : null;
        var had = beside.Where(k => k.WholeRow && k.Field == k.Key[1..]).Select(k => (k.Table.ToUpperInvariant(), k.Value)).ToHashSet();
        void Add(string table, params (string Field, string? Value)[] fields)
        {
            if (fields[0].Value is not { } name || had.Contains((table, name))) return;
            var at = (++row).ToString(CultureInfo.InvariantCulture);
            items.AddRange(fields.Where(f => f.Value is { Length: > 0 }).Select(f => new SapKept.Item(table, "#" + fields[0].Field, at, f.Field, f.Value!)));
        }
        foreach (var f in root.Field("FrameFireproofing")?.Items ?? [])
        {
            var type = f.Field("Type")!.Number;
            Add(Fire, ("Frame", Name("Frames", f.Field("Frame")!.Number)), ("Type", Array.Find(FireTypes, t => t.Number == type).Word), ("Thickness", E2kText.Number(f.Field("Thickness")!.Double)),
                type == 2 ? ("UserPerim", E2kText.Number(f.Field("UserPerim")!.Double)) : ("TopFlange", Yes(f.Field("TopFlange"))), ("Density", E2kText.Number(f.Field("Density")!.Double)),
                ("SelfWt", Yes(f.Field("SelfWt"))), ("GravLoad", Yes(f.Field("GravLoad"))), ("LoadPat", f.Field("LoadPattern")!.Number == 0 ? "None" : Name("LoadPatterns", f.Field("LoadPattern")!.Number)));
        }
        foreach (var w in root.Field("InDBZeroFormat")?.Field("EnergyNamedSets")?.Items ?? [])
            if (w.Items![2].Bytes is { Length: 61 } b)
                Add(Work, ("VWNamedSet", w.Field("Name")!.Text), ("ForceCase", Name("LoadCases", BitConverter.ToInt32(b, SdbEdits.ForceCaseAt))), ("DisplCase", Name("LoadCases", BitConverter.ToInt32(b, SdbEdits.DisplCaseAt))),
                    ("ShowValues", b[60] != 0 ? "Yes" : "No"), ("ValueType", BitConverter.ToInt32(b, 0) == 0 ? "Relative" : null));
        foreach (var t in root.Field("DisplacementTargets")?.Items ?? [])
            Add(Displacements, ("StaticCase", Name("LoadCases", t.Field("Case")!.Number)), ("PointObj", Name("Points", t.Field("Point")!.Number)), ("MaxDispl", E2kText.Number(t.Field("Displacement")!.Double)), ("Active", Yes(t.Field("Active"))));
        foreach (var t in root.Field("PeriodTargets")?.Items ?? [])
            Add(Periods, ("ModalCase", Name("LoadCases", t.Field("Case")!.Number)), ("ModeNum", t.Field("Mode")!.Number.ToString(CultureInfo.InvariantCulture)), ("Period", E2kText.Number(t.Field("Period")!.Double)), ("Active", Yes(t.Field("Active"))));
        foreach (var q in root.Field("ConcreteShellACI")?.Field("DesignRequests")?.Items ?? [])
            if (q.Field("Data") is { } data)
            {
                var groups = (data.Field("Groups")?.Items ?? []).Select(g => Name("Groups", g.Number)).ToList();
                var combos = (data.Field("CasesAndCombos")?.Items ?? []).Select(c => Name("Combinations", c.Field("Combo")!.Number)).ToList();
                for (var i = 0; i < Math.Max(1, Math.Max(groups.Count, combos.Count)); i++)
                    Add(Requests, ("Request", q.Field("Name")!.Text), ("Group", groups.ElementAtOrDefault(i)), ("LoadCombo", combos.ElementAtOrDefault(i)), ("Notes", i == 0 ? q.Field("Notes")!.Text : null));
            }
        foreach (var kind in SapSets.Kinds)
            foreach (var v in SapSets.ListOf(root, kind)?.Items ?? [])
                if (!had.Contains((kind.Tables[0], v.Field("Name")!.Text)) && SapSets.Read(root, kind, v) is { } set)
                    foreach (var (table, r) in set.Rows) Add(kind.Tables[table], [.. r.Select(x => (x.Key, (string?)x.Value))]);
        return items;
    }

    /// <summary>What a joint's row says of Modify Undeformed Geometry, as SAP2000 exports it (UG1, UG3): its target or its original place, and on the first joint what was asked.
    /// A target set by hand on a model whose geometry was not changed is shown on its own joint, with the load case it is for.</summary>
    public static IEnumerable<(string Field, string Value)> OfJoint(Value root, Value joint, bool first)
    {
        var g = root.Field("UndeformedGeometry");
        var kind = g?.Field("Kind")?.Number ?? 0;
        var place = Enumerable.Range(12, 3).Select(i => joint.Items![i].Double).ToArray();
        if (kind is not (1 or 2) && !place.Zip(Enumerable.Range(7, 3)).Any(x => Math.Abs(x.First - joint.Items![x.Second].Double) > 1e-8)) yield break;
        for (var i = 0; i < 3; i++) yield return ((kind == 2 ? Original : Target)[i], E2kText.Number(place[i]));
        if (!first && kind is (1 or 2)) yield break;
        if (kind != 2)
        {
            if (g?.Field("TargetCase")?.Text is not { Length: > 0 }) yield break;
            yield return ("TargetCase", g!.Field("TargetCase")!.Text);
            if (g.Field("TargetStage")!.Number >= 0) yield return ("TargetStage", g.Field("TargetStage")!.Number.ToString(CultureInfo.InvariantCulture));
            yield return ("TargetSF", E2kText.Number(g.Field("TargetSF")!.Double));
            if (kind == 0) yield break;
        }
        else
        {
            yield return ("SModeCase", g!.Field("ModeCase")!.Text);
            yield return ("SModeNumber", g.Field("ModeNumber")!.Number.ToString(CultureInfo.InvariantCulture));
            yield return ("SModeDispl", E2kText.Number(g.Field("ModeDispl")!.Double));
        }
        var systems = root.Field("CoordSystems")?.Items ?? [];
        yield return ("ModCSys", g.Field("CSys")!.Number is >= 1 and var c && c <= systems.Count ? systems[(int)c - 1].Field("Name")!.Text : "GLOBAL");
        foreach (var d in "XYZ") yield return ("ModDir" + d, Yes(g.Field("Dir" + d)));
    }

    public static long FireType(string word) => Array.Find(FireTypes, t => t.Word.Equals(word, StringComparison.OrdinalIgnoreCase)).Number;
}

public sealed partial class SdbEdits
{
    /// <summary>Where a virtual work set's record has its two load cases, by their place in the model's list, after the 4 bytes of its value type.</summary>
    internal const int ForceCaseAt = 4, DisplCaseAt = 32;
    static readonly byte[] FireSeed = Convert.FromHexString("010F" + Convert.ToHexString("TYFFireProofing"u8) + "01000000" + "01" + "0000000001000000" + new string('0', 48) + "000101" + "00000000");
    static readonly byte[] WorkSeed = Convert.FromHexString("0117" + Convert.ToHexString("ELEMENERGYNAMEDSETARRAY"u8) + "01000000" + "01" + "0156" + new string('0', 120) + "01");

    /// <summary>2 ft in the file's own unit of length, the user perimeter SAP2000 leaves in a record that has none (0.6096 in a model in metres).</summary>
    double TwoFeet => (SdbModel.Units.GetValueOrDefault(root.Field("StartUp")?.Items?[0].Number ?? 0) ?? "").Split(',').ElementAtOrDefault(1)?.Trim() switch { "mm" => 609.6, "cm" => 60.96, "in" => 24, "ft" => 2, _ => 0.6096 };

    static int PlaceOf(List<Value> list, string name, string what) => list.FindIndex(x => x.Field("Name")?.Text == name) is >= 0 and var at ? at + 1 : throw new InvalidDataException($"The model has no {what} {name}.");

    /// <summary>The fireproofing of the frames, one record a frame in the order given (MD, 2026-12-31: frames 213 to 216).</summary>
    internal void PutFireproofing(List<Dictionary<string, string>> rows)
    {
        Unlocked();
        var (frames, patterns) = (List("Frames"), List("LoadPatterns"));
        var list = List("FrameFireproofing", create: true);
        list.Clear();
        foreach (var r in rows)
        {
            string S(string k) => r.GetValueOrDefault(k) ?? "";
            double D(string k, double none) => E2k.E2kText.TryNumber(S(k), out var v) ? v : none;
            var f = Model.Layouts.ReadRecord(FireSeed, Model.Version);
            f.Field("Frame")!.Number = PlaceOf(frames, S("Frame"), "frame");
            f.Field("Type")!.Number = SapRecords.FireType(S("Type"));
            SetDouble(f.Field("Density")!, D("Density", 0));
            SetDouble(f.Field("Thickness")!, D("Thickness", 0));
            SetDouble(f.Field("UserPerim")!, D("UserPerim", TwoFeet));
            foreach (var (field, none) in new[] { ("TopFlange", "No"), ("SelfWt", "Yes"), ("GravLoad", "Yes") }) f.Field(field)!.Number = (S(field).Length > 0 ? S(field) : none).Equals("Yes", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            f.Field("LoadPattern")!.Number = S("LoadPat") is "" or "None" or "NONE" ? 0 : PlaceOf(patterns, S("LoadPat"), "load pattern");
            list.Add(f);
        }
        Whole("FrameFireproofing");
    }

    /// <summary>The steel design targets, in SAP2000's two lists (a model it saved with one of each, 2026-12-31). They name the load case and the joint by place.</summary>
    internal void PutDesignTargets(List<Dictionary<string, string>> rows)
    {
        Unlocked();
        var (cases, joints) = (List("LoadCases"), List("Points"));
        List<Value> displacements = [], periods = [];
        foreach (var r in rows)
        {
            string S(string k) => r.GetValueOrDefault(k) ?? "";
            double D(string k) => E2k.E2kText.TryNumber(S(k), out var v) ? v : 0;
            var t = Blank("S_Optimization", 1);
            var period = S("PointObj").Length == 0;
            t.Field("Kind")!.Number = period ? 2 : 1;
            t.Field("Case")!.Number = PlaceOf(cases, S(period ? "ModalCase" : "StaticCase"), "load case");
            if (period) { t.Field("Mode")!.Number = (long)D("ModeNum"); SetDouble(t.Field("Period")!, D("Period")); }
            else { t.Field("Point")!.Number = PlaceOf(joints, S("PointObj"), "joint"); SetDouble(t.Field("Displacement")!, D("MaxDispl")); }
            t.Field("Active")!.Number = S("Active").Equals("No", StringComparison.OrdinalIgnoreCase) ? 0 : 1;
            (period ? periods : displacements).Add(t);
        }
        foreach (var (name, list) in new[] { ("DisplacementTargets", displacements), ("PeriodTargets", periods) })
            Fill(root.Field(name) ?? throw NoTemplate("the steel design targets"), list);
    }

    /// <summary>The design requests of the concrete shells: a name, notes, groups and combinations by their place, each combination with the request's own place in the list
    /// (NPQ8's R1 with one and with two of them, 2026-12-31). A request that stays keeps what else its record holds.</summary>
    internal void PutShellRequests(List<DesignChoices.ShellRequest> requests)
    {
        Unlocked();
        var holder = root.Field("ConcreteShellACI")?.Field("DesignRequests") ?? throw NoTemplate("the concrete shell design requests");
        var (groups, combos) = (List("Groups"), List("Combinations"));
        static Value Whole(long n, string? name = null) => new() { Kind = Kind.Int32, Name = name, Number = n };
        static Value Words(string name, string text) => new() { Kind = Kind.Text, Name = name, Bytes = System.Text.Encoding.UTF8.GetBytes(text) };
        static Value Row(string name, List<Value> items) { var l = new Value { Kind = Kind.List, Name = name }; Fill(l, items); return l; }
        static Value Record(string cls, string? name, params Value[] items) => new() { Kind = Kind.Record, Class = cls, Name = name, Format = 1, Items = [.. items] };
        var had = (holder.Items ?? []).Where(r => r.Field("Name") is not null).GroupBy(r => r.Field("Name")!.Text).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        List<Value> made = [];
        foreach (var r in requests)
        {
            var q = had.GetValueOrDefault(r.Name) ?? Record("ConcreteShellDesignRequest", null, new Value { Kind = Kind.Byte, Number = 1 }, Words("Name", r.Name), Words("Notes", ""), new Value { Kind = Kind.Raw, Bytes = new byte[15] },
                Record("ConcreteShellDesignRequestData", "Data", Words("Guid", Guid.NewGuid().ToString()), new Value { Kind = Kind.Byte }, Row("Groups", []), Row("CasesAndCombos", [])));
            SetText(q.Field("Notes")!, r.Notes);
            var data = q.Field("Data")!;
            var at = made.Count + 1;
            Fill(data.Field("Groups")!, [.. r.Groups.Select(g => Whole(PlaceOf(groups, g, "group")))]);
            Fill(data.Field("CasesAndCombos")!, [.. r.Combos.Select(c => Record("S_CaseAndCombos", null, Whole(PlaceOf(combos, c, "combination"), "Combo"), Whole(1), Whole(at)))]);
            made.Add(q);
            // SAP2000's own form marks each combination a request takes as one of the shell design's strength ones: -1 and 1 at the end of its record, as each frame design
            // has its pair (ULT and QR1_DCONS1 of R1-auto.sdb, 2026-12-31).
            foreach (var c in r.Combos)
                if (combos.Find(x => x.Field("Name")?.Text == c)?.Items is { Count: > 29 } items && items[29] is { Kind: Kind.Raw, Bytes.Length: 8 } use) use.Bytes = [255, 255, 255, 255, 1, 0, 0, 0];
        }
        Fill(holder, made);
    }

    /// <summary>The virtual work named sets (MD's named-sets, 2026-12-31).</summary>
    internal void PutVirtualWorkSets(List<Dictionary<string, string>> rows)
    {
        Unlocked();
        var cases = List("LoadCases");
        var holder = root.Field("InDBZeroFormat")?.Field("EnergyNamedSets") ?? throw NoTemplate("the named sets");
        var sets = new List<Value>();
        foreach (var r in rows)
        {
            string S(string k) => r.GetValueOrDefault(k) ?? "";
            var w = Model.Layouts.ReadRecord(WorkSeed, Model.Version);
            SetText(w.Field("Name")!, S("VWNamedSet"));
            var b = w.Items![2].Bytes;
            BitConverter.GetBytes(PlaceOf(cases, S("ForceCase"), "load case")).CopyTo(b, ForceCaseAt);
            BitConverter.GetBytes(PlaceOf(cases, S("DisplCase"), "load case")).CopyTo(b, DisplCaseAt);
            b[60] = (byte)(S("ShowValues").Equals("No", StringComparison.OrdinalIgnoreCase) ? 0 : 1);
            sets.Add(w);
        }
        Fill(holder, sets);
    }

    /// <summary>Where each of these frames begins along its nonprismatic section and that section's whole length: the bytes after the frame's auto select list (B-sets-5, 2026-12-31: frame 213
    /// with 9.7 and 0.23). None on every other frame.</summary>
    internal void PutAdvanced(Dictionary<string, (double Length, double Start)> frames)
    {
        Unlocked();
        foreach (var f in List("Frames"))
        {
            if (f.Items is not { Count: > 11 } x || x[9].Bytes.Length != 8 || x[10].Bytes.Length != 8 || x[11].Bytes.Length != 8) continue;
            var (length, start) = frames.GetValueOrDefault(f.Field("Name")!.Text);
            byte[] all = [.. x[9].Bytes, .. x[10].Bytes, .. x[11].Bytes];
            if (BitConverter.ToDouble(all, 4) == start && BitConverter.ToDouble(all, 12) == length) continue;
            BitConverter.GetBytes(start).CopyTo(all, 4);
            BitConverter.GetBytes(length).CopyTo(all, 12);
            for (var i = 0; i < 3; i++) x[9 + i].Bytes = all[(8 * i)..(8 * i + 8)];
        }
    }

    /// <summary>A list with these records, or the empty one a file without any has.</summary>
    internal static void Fill(Value holder, List<Value> records)
    {
        if (records.Count > 0) { holder.Items = records; Count(holder); }
        else { holder.Items = null; holder.Rows = holder.Columns = 0; }
    }

    void Whole(string list) => Fill(root.Field(list)!, root.Field(list)!.Items ?? []);

    /// <summary>What Modify Undeformed Geometry keeps: each joint's target or original place, and what was asked (UG1 to UG3, 2026-12-31). With nothing kept each joint's is its own place, as in every
    /// other file, and the values of the last use stay (UG2).</summary>
    internal void PutUndeformedGeometry(SapRecords.Geometry shape)
    {
        Unlocked();
        var g = root.Field("UndeformedGeometry") is { Items: not null } have ? have : throw NoTemplate("the undeformed geometry's values");
        foreach (var p in List("Points"))
        {
            var place = shape.Places.GetValueOrDefault(p.Field("Name")!.Text) ?? [p.Items![7].Double, p.Items[8].Double, p.Items[9].Double];
            for (var i = 0; i < 3; i++) SetDouble(p.Items![12 + i], place[i]);
        }
        g.Field("Kind")!.Number = shape.Kind;
        if (shape.Kind == 0 && shape.Places.Count == 0) return;
        string? S(string k) => shape.Values.GetValueOrDefault(k);
        double D(string k) => E2k.E2kText.TryNumber(S(k) ?? "", out var v) ? v : 1;
        if (shape.Kind != 2)
        {
            SetText(g.Field("TargetCase")!, S("TargetCase") ?? "");
            g.Field("TargetStage")!.Number = S("TargetStage") is { } stage ? int.Parse(stage, CultureInfo.InvariantCulture) : -1;
            SetDouble(g.Field("TargetSF")!, D("TargetSF"));
        }
        else
        {
            SetText(g.Field("ModeCase")!, S("SModeCase")!);
            g.Field("ModeNumber")!.Number = (long)D("SModeNumber");
            SetDouble(g.Field("ModeDispl")!, D("SModeDispl"));
        }
        g.Field("CSys")!.Number = S("ModCSys") is { Length: > 0 } system ? PlaceOf(List("CoordSystems"), system, "coordinate system") : 1;
        foreach (var d in "XYZ") g.Field("Dir" + d)!.Number = "No".Equals(S("ModDir" + d), StringComparison.OrdinalIgnoreCase) ? 0 : 1;
    }
}
