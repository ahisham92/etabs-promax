using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CsiProMax.Assistant.Etabs;
using CsiProMax.ProgramFiles;

namespace CsiProMax.Assistant;

/// <summary>
/// What the modelling field test brings back for CSI ProMax's own .EDB/.SDB/.FDB reader and writer, beside its steps
/// (Ahmed 2026-12-04: a SAFE modelling test a colleague with SAFE can run, since his PC has none, that "tests the
/// modelling capabilities and grabs what you want"). Layouts are learnt only from files the programs save themselves,
/// never from memory, so each item here makes the program save, export and show its own tables:
///
/// - <see cref="FileEdits"/> (every program, Ahmed 2026-12-05): the scratch model saved once, then one change at a time, each saved as the program's own
///   file with its text export and the changed table, in "program-files\&lt;program&gt;-&lt;version&gt;\edits". Every
///   number changed gets a value used nowhere else, and every Yes/No is turned over, so each field can be found in the
///   file (the reader thread's ask, as captures b11/b12 were made in ETABS).
/// - <see cref="WriterCopy"/>: the scratch model's file read and written back by CSI ProMax's own writer, opened in the
///   program, and its text export compared with the program's own of the original (the writer's output is taken).
/// - <see cref="Samples"/>: model files the engineer puts in Documents\CSI ProMax\Field samples (the SAFE 23 project
///   files cannot ship with CSI ProMax), each opened as a copy and exported by the program, and through the writer.
/// - <see cref="Installed"/>: every ETABS, SAP2000 and SAFE version on the PC with its program file's version.
///
/// None of it is a step: nothing passes or fails here, and what could not be made is said in its line. Only copies are
/// opened and only files in the test's own folder are saved; the scratch model is opened again after each item.
/// </summary>
internal static class ModellingCaptures
{
    /// <summary>The folder under the version's program-files folder that holds the one-change saves.</summary>
    public const string EditsFolder = "edits";

    /// <summary>Where the engineer puts model files for the test to open and export (copies only).</summary>
    public static string SamplesFolder { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "CSI ProMax", "Field samples");

    /// <summary>Most changes saved, most sample files taken, and the time each item may take.</summary>
    internal static int MostEdits { get; set; } = 90;
    internal static int MostSamples { get; set; } = 12;
    internal static TimeSpan EditsTime { get; set; } = TimeSpan.FromMinutes(35);
    internal static TimeSpan SamplesTime { get; set; } = TimeSpan.FromMinutes(35);

    /// <summary>A sample larger than this is not opened (the zip takes 12 MB a file; SAFE 23's largest sample is 12.8 MB).</summary>
    internal const long MostSample = 40L * 1024 * 1024;

    private static readonly CultureInfo C = CultureInfo.InvariantCulture;

    // ------------------------------------------------------------------ the versions on this PC

    /// <summary>Every ETABS, SAP2000 and SAFE version found on the PC, with its program file's version (the build Help >
    /// About shows), into program-files\installed.md. Older versions are what the older-version proof needs.</summary>
    public static string Installed(string workFolder, string? root = null)
    {
        var sb = new StringBuilder("# CSI programs on this PC\n\nEvery version found, for CSI ProMax's own file reader and writer. Not a test result.\n\n");
        var count = 0;
        foreach (var program in new[] { CsiProgram.Etabs, CsiProgram.Sap2000, CsiProgram.Safe })
        {
            IReadOnlyList<CsiInstall> installs;
            try { installs = CsiInstalls.Of(program, root); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { sb.AppendLine($"- {program.Name}: not looked for ({ex.GetType().Name}: {Short(ex.Message)})"); continue; }
            if (installs.Count == 0) { sb.AppendLine($"- {program.Name}: none found"); continue; }
            foreach (var i in installs)
            {
                string version;
                try { version = File.Exists(i.Exe) ? FileVersionInfo.GetVersionInfo(i.Exe).FileVersion ?? "" : "(program file not found)"; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { version = "(not read)"; }
                sb.AppendLine($"- {i.Label}: {Path.GetFileName(i.Exe)} {version}; API {Path.GetFileName(i.ApiFile)}");
                count++;
            }
        }
        try
        {
            var folder = Path.Combine(workFolder, ProgramFileSamples.FolderName);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "installed.md"), sb.ToString(), new UTF8Encoding(false));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return $"installed.md not written ({ex.Message})"; }
        return $"{ProgramFileSamples.FolderName}\\installed.md ({count} versions)";
    }

    // ------------------------------------------------------------------ one change at a time

    /// <summary>One change: what it is, and what it does to the open model; says what the program answered.</summary>
    internal sealed record Edit(string Name, string Table, Func<ReferenceData.Gather, StringBuilder, string> Make);

    /// <summary>
    /// The scratch model saved as it is, unlocked, then changed one thing at a time: first every field of the first row
    /// of each model table the program can import (numbers to values used nowhere else, Yes/No turned over), then a new
    /// row in each table that names its rows, then objects added and deleted through the API. After each change the
    /// model is saved under its own name in its own folder, with the program's text export and the changed table read
    /// back, so the before and after of each change are two neighbouring folders. The scratch model is opened again at the end.
    /// </summary>
    public static string FileEdits(ReferenceData.Gather g)
    {
        var model = g.ModelPath;
        if (model.Length == 0 || !Path.GetFileName(model).Contains("cpm-field-test", StringComparison.OrdinalIgnoreCase))
            return "not made: the scratch model's own file is not known, and no other model is ever changed";
        var kind = RealModelField.ModelKind(g.Program);
        if (!Path.GetExtension(model).Equals(kind, StringComparison.OrdinalIgnoreCase))
            return $"not made: the scratch model is {Path.GetExtension(model)}, not {g.Program.Name}'s own {kind}";
        var version = g.Link.Info().Version;
        var root = Path.Combine(ProgramFileSamples.FolderFor(g.WorkFolder, g.Program, version), EditsFolder);
        Directory.CreateDirectory(root);
        var text = TextTypes(g.Program);
        var index = new StringBuilder($"# One change at a time, {g.Program.Name} {version}\n\n"
            + $"Each folder holds the model as {g.Program.Name} saved it after that one change ({kind}), its text export and the changed table read back.\n"
            + "The folder before it is the model before the change. Numbers changed get values used nowhere else in the file; Yes/No fields are turned over.\n"
            + "Not test results.\n\n");
        var watch = Stopwatch.StartNew();
        var n = 0;
        var saved = 0;
        string Save(string name, string about, StringBuilder log, string? table)
        {
            var folder = Path.Combine(root, $"{n:00} {Clean(name)}");
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, $"cpm-field-test-edit-{n:00}{kind}");
            var answer = Convert.ToInt32(g.Link.Raw($"save change {n}", m => m.File.Save(file)), C);
            var said = File.Exists(file) ? $"saved ({new FileInfo(file).Length / 1024} KB, answered {answer})" : $"not saved (answered {answer}, no file)";
            if (File.Exists(file)) saved++;
            said += "; " + ProgramFileSamples.Export(g, text, Path.ChangeExtension(file, RealModelField.TextKinds(g.Program)[0]), "text export");
            if (table is not null) log.AppendLine().AppendLine($"== {table} after the change").AppendLine(TableCsv(g, table));
            File.WriteAllText(Path.Combine(folder, "change.md"), $"# {n:00} {name}\n\n{about}\n\n{said}\n\n```\n{log}\n```\n", new UTF8Encoding(false));
            index.AppendLine($"- {n:00} {name}: {about} ({said})");
            n++;
            return said;
        }

        try
        {
            // 00: the scratch model as it is (with its analysis), then 01: unlocked, as every change needs.
            try { Save("as it is", "the scratch model as the field test left it", new StringBuilder(), null); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { index.AppendLine($"- not saved, as it is: {ex.GetType().Name}: {Short(ex.Message)}"); n++; }
            var locked = false;
            try { locked = Convert.ToBoolean(g.Link.Raw("is the model locked", m => m.GetModelIsLocked())); } catch (Exception ex) when (ex is not OutOfMemoryException) { }
            if (locked)
            {
                var answer = Convert.ToInt32(g.Link.Raw("unlock the model", m => m.SetModelIsLocked(false)), C);
                Save("unlocked", $"the model unlocked (its results dropped), SetModelIsLocked(false) answered {answer}", new StringBuilder(), null);
            }

            var tables = ModelTables(g);
            var mark = new Marks();
            // The objects first: the kinds of change Ahmed's real ETABS model showed the writer had never seen (big test,
            // 2026-12-05) are each saved before the count or the time can run out on the table changes.
            var objects = ObjectEdits(g, mark).ToList();
            var edits = objects
                .Concat(tables.Select(t => new Edit($"{t.Key}: every field of the first row", t.Key, (gg, log) => ChangeFirstRow(gg, t.Key, mark, log))))
                .Concat(tables.Where(t => t.Named).Select(t => new Edit($"{t.Key}: a new row", t.Key, (gg, log) => AddRow(gg, t.Key, mark, log))))
                .ToList();
            foreach (var edit in edits)
            {
                if (n >= MostEdits || watch.Elapsed > EditsTime)
                {
                    index.AppendLine($"- not made ({(n >= MostEdits ? $"most changes, {MostEdits}" : $"out of time, {EditsTime.TotalMinutes:0} minutes")}): {edit.Name}");
                    continue;
                }
                var log = new StringBuilder();
                string what;
                // A change that needs a slab of the model is not made when the model has none (the program refused the
                // floors, colleague's SAFE field test, 0.4.110, 2026-12-05): said why, and every other change still runs.
                if (objects.Contains(edit) && NeedsArea(edit.Name) && !HasArea(g))
                    what = "not taken (the scratch model has no area: the program refused its floors, see 00 floors refused)";
                else
                {
                    try { what = edit.Make(g, log); }
                    catch (Exception ex) when (ex is not OutOfMemoryException) { what = $"not taken ({ex.GetType().Name}: {Short(ex.Message)})"; }
                }
                if (what.StartsWith("not taken", StringComparison.Ordinal) || what.StartsWith("nothing", StringComparison.Ordinal))
                {
                    index.AppendLine($"- not saved, {edit.Name}: {what}");
                    NotTaken(root, edit.Name, what, log);
                    continue;
                }
                // One save that fails (the program refused it, or its export threw) is said, and the next change runs.
                try { Save(edit.Name, what, log, edit.Table.Length > 0 ? edit.Table : null); }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    var why = $"changed ({what}) but not saved ({ex.GetType().Name}: {Short(ex.Message)})";
                    index.AppendLine($"- not saved, {edit.Name}: {why}");
                    NotTaken(root, edit.Name, why, log);
                    n++;
                }
            }
        }
        finally
        {
            File.WriteAllText(Path.Combine(root, "index.md"), index.ToString(), new UTF8Encoding(false));
            OpenAgain(g);
        }
        return $"{ProgramFileSamples.FolderName}\\{Path.GetFileName(Path.GetDirectoryName(root))}\\{EditsFolder}: {saved} saves of {n} ({watch.Elapsed.TotalMinutes:0.0} minutes), see index.md";
    }

    /// <summary>One change not taken, with its reason, in "not taken.md"; never throws, so the next change still runs.</summary>
    private static void NotTaken(string root, string name, string why, StringBuilder log)
    {
        try { File.AppendAllText(Path.Combine(root, "not taken.md"), $"## {name}\n\n{why}\n\n```\n{log}\n```\n\n", new UTF8Encoding(false)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>An object change that works on a slab already in the model (not the ones that add a slab).</summary>
    internal static bool NeedsArea(string edit) =>
        Regex.IsMatch(edit, "(?i)(slab|area)") && !edit.StartsWith("a slab added", StringComparison.Ordinal);

    private static bool HasArea(ReferenceData.Gather g)
    {
        try { return g.Link.Areas().Count > 0; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return true; }
    }

    /// <summary>A model table the program can import, with data in the scratch model; Named when its first field names its rows.</summary>
    internal sealed record ModelTable(string Key, bool Named);

    private static List<ModelTable> ModelTables(ReferenceData.Gather g)
    {
        var list = new List<ModelTable>();
        foreach (var t in g.Link.Tables().Where(t => !t.Empty && t.Import != 0 && !NotEdited(t.Key)))
        {
            string first = "";
            try { first = ForEditing(g, t.Key).Fields.FirstOrDefault() ?? ""; } catch (Exception ex) when (ex is not OutOfMemoryException) { }
            list.Add(new ModelTable(t.Key, Regex.IsMatch(first, "^(Name|ID|GridID|Pattern|Case|Combo|Group|Material|Prop|Section|Strip|Label)$", RegexOptions.IgnoreCase)));
        }
        return list;
    }

    /// <summary>Tables that are not the model: program and project facts, colours, and tables a change of would end the test's own model.</summary>
    internal static bool NotEdited(string key) =>
        Regex.IsMatch(key, "^(Program Control|Project Information|Options - Colors|Preferences - Graphics)", RegexOptions.IgnoreCase);

    /// <summary>A field never changed: it names the row, an object, a story or a point (a point's name may be a number).</summary>
    internal static bool NamesSomething(string field) =>
        Regex.IsMatch(field, "(?i)(name|label|story|guid|unique|^id$|gridid|^pt|pt[ij12345678]?$|point|joint|^obj|object|^area$|^frame$|^line$|^slab$|^beam$|^column$|^wall$|^tendon$|^strip$|^group$|^pattern$|^case$|^combo$|^type$|^color|^colour|^notes?$)");

    /// <summary>Values used nowhere else: numbers 7.0101, 7.0102, ... (whole numbers 701, 702, ...), and for a field that
    /// takes no value over 1, 0.1101, 0.1102, ...</summary>
    internal sealed class Marks
    {
        private int _n;
        public string Next(string old, bool small)
        {
            _n++;
            if (small) return (0.11 + _n / 10000.0).ToString("0.0000", C);
            var whole = !old.Contains('.') && !old.Contains('E') && !old.Contains('e');
            return whole ? (700 + _n).ToString(C) : (7 + _n / 10000.0).ToString("0.0000", C);
        }
    }

    internal static bool IsNumber(string v) => v.Trim().Length > 0 && double.TryParse(v, NumberStyles.Float, C, out _);
    internal static string? Turned(string v) => v.Trim().ToLowerInvariant() switch { "yes" => "No", "no" => "Yes", "true" => "False", "false" => "True", _ => null };

    /// <summary>
    /// Every field of the first row of <paramref name="key"/> that holds a number or a Yes/No and names nothing: all at
    /// once; when the program refuses that, each field alone, keeping the ones it takes (a field that takes no value
    /// over 1 is tried again with one under 1).
    /// </summary>
    internal static string ChangeFirstRow(ReferenceData.Gather g, string key, Marks mark, StringBuilder log)
    {
        var (fields, rows) = ForEditing(g, key);
        if (rows.Count == 0) return "nothing to change: the table has no rows for editing";
        var row = rows[0];
        var change = Enumerable.Range(0, fields.Length).Where(i => !NamesSomething(fields[i]) && i < row.Length && (IsNumber(row[i]) || Turned(row[i]) is not null)).ToList();
        if (change.Count == 0) return "nothing to change: no number or Yes/No in its first row";
        string ValueFor(int i, bool small) => Turned(row[i]) ?? mark.Next(row[i], small);
        var all = row.ToArray();
        foreach (var i in change) all[i] = ValueFor(i, false);
        log.AppendLine($"row 1 of {rows.Count}, all at once: " + string.Join(", ", change.Select(i => $"{fields[i]} {row[i]} -> {all[i]}")));
        var (ok, said) = Apply(g, key, fields, [all, .. rows.Skip(1)], rows);
        log.AppendLine(said);
        if (ok) return $"first row: {string.Join(", ", change.Select(i => $"{fields[i]} {row[i]} -> {all[i]}"))}";

        // One field at a time: the ones taken stay, and each is said.
        var taken = new List<string>();
        var now = row.ToArray();
        foreach (var i in change)
        {
            foreach (var small in Turned(row[i]) is null ? new[] { false, true } : [false])
            {
                var one = now.ToArray();
                one[i] = ValueFor(i, small);
                var (took, why) = Apply(g, key, fields, [one, .. rows.Skip(1)], [now, .. rows.Skip(1)]);
                log.AppendLine($"{fields[i]} {row[i]} -> {one[i]}: {(took ? "taken" : "refused")} {Short(why)}");
                if (!took) continue;
                now = one;
                taken.Add($"{fields[i]} {row[i]} -> {one[i]}");
                break;
            }
        }
        return taken.Count == 0 ? $"not taken: {key} refused every change of its first row" : $"first row, one field at a time: {string.Join(", ", taken)}";
    }

    /// <summary>A copy of the first row under a new name ("CPM1", "CPM2", ...), its numbers changed as in <see cref="ChangeFirstRow"/>.</summary>
    internal static string AddRow(ReferenceData.Gather g, string key, Marks mark, StringBuilder log)
    {
        var (fields, rows) = ForEditing(g, key);
        if (rows.Count == 0 || fields.Length == 0) return "nothing to copy: the table has no rows for editing";
        var row = rows[0].ToArray();
        var name = "CPM" + (rows.Count + 1).ToString(C);
        row[0] = name;
        var changed = Enumerable.Range(1, fields.Length - 1).Where(i => !NamesSomething(fields[i]) && i < row.Length && IsNumber(row[i])).ToList();
        foreach (var i in changed) row[i] = mark.Next(row[i], false);
        log.AppendLine($"new row {fields[0]}={name}, copied from {rows[0][0]}: " + string.Join(", ", changed.Select(i => $"{fields[i]} {rows[0][i]} -> {row[i]}")));
        var (ok, said) = Apply(g, key, fields, [.. rows, row], rows);
        log.AppendLine(said);
        if (ok) return $"new row {name} copied from {rows[0][0]}" + (changed.Count > 0 ? ", with " + string.Join(", ", changed.Select(i => $"{fields[i]} {row[i]}")) : "");
        // Copied as it is, with only its name new.
        var plain = rows[0].ToArray();
        plain[0] = name;
        var (ok2, said2) = Apply(g, key, fields, [.. rows, plain], rows);
        log.AppendLine("copied as it is: " + said2);
        return ok2 ? $"new row {name} copied as it is from {rows[0][0]}" : $"not taken: {key} refused a new row";
    }

    /// <summary>Objects added, assigned and deleted through the program's API, one at a time, on the scratch model's own places.</summary>
    private static IEnumerable<Edit> ObjectEdits(ReferenceData.Gather g, Marks mark)
    {
        string First(IEnumerable<string> names) => names.FirstOrDefault() ?? "";
        var added = new Dictionary<string, string>();
        double Z() { try { return g.Link.Points().Select(p => p.Z).DefaultIfEmpty(0).Max(); } catch (Exception ex) when (ex is not OutOfMemoryException) { return 0; } }
        (double X0, double Y0, double X1, double Y1) Box()
        {
            try
            {
                var p = g.Link.Points();
                return p.Count == 0 ? (0, 0, 10, 10) : (p.Min(q => q.X), p.Min(q => q.Y), p.Max(q => q.X), p.Max(q => q.Y));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { return (0, 0, 10, 10); }
        }
        yield return new Edit("a point added", "Point Object Connectivity", (gg, log) =>
        {
            var (x0, y0, _, _) = Box();
            var (x, y, z) = (x0 + 0.7101, y0 + 0.7102, Z());
            var name = (string)gg.Link.Raw("add a point", m => { string p = ""; int a = Convert.ToInt32(m.PointObj.AddCartesian(x, y, z, ref p, "", "Global", false, 0)); return a == 0 ? p : ""; })!;
            added["point"] = name;
            return name.Length > 0 ? $"point {name} at {N(x)}, {N(y)}, {N(z)}" : "not taken: AddCartesian refused the point";
        });
        yield return new Edit("a beam added", "", (gg, log) =>
        {
            var (x0, y0, x1, _) = Box();
            var z = Z();
            var section = First(gg.Link.FrameSections());
            var name = gg.Link.AddFrame(x0 + 0.7103, y0 + 0.7104, z, x1 - 0.7105, y0 + 0.7104, z, section);
            added["frame"] = name;
            return $"beam {name}, section {section}, at z {N(z)}";
        });
        yield return new Edit("a slab added", "", (gg, log) =>
        {
            var (x0, y0, x1, y1) = Box();
            var z = Z();
            double w = Math.Max(1, (x1 - x0) / 4), h = Math.Max(1, (y1 - y0) / 4);
            var section = First(gg.Link.AreaSections());
            var name = gg.Link.AddArea([(x0 + 0.7106, y0 + 0.7107, z), (x0 + 0.7106 + w, y0 + 0.7107, z), (x0 + 0.7106 + w, y0 + 0.7107 + h, z), (x0 + 0.7106, y0 + 0.7107 + h, z)], section);
            added["area"] = name;
            return $"slab {name}, section {section}, {N(w)} by {N(h)} at z {N(z)}";
        });
        yield return new Edit("a point support on the new point", "", (gg, log) =>
        {
            var point = added.GetValueOrDefault("point") ?? First(gg.Link.Points().Select(p => p.Name));
            if (point.Length == 0) return "nothing to support: no point";
            gg.Link.SetRestraint(point, [true, true, true, false, false, false]);
            return $"point {point}: restraint U1, U2, U3";
        });
        yield return new Edit("a load pattern added", "", (gg, log) =>
        {
            gg.Link.AddLoadPattern("CPM-LP", "Live", 0.0712);
            added["pattern"] = "CPM-LP";
            return "load pattern CPM-LP, Live, self weight 0.0712";
        });
        yield return new Edit("an area load on the new slab", "", (gg, log) =>
        {
            var area = added.GetValueOrDefault("area") ?? First(gg.Link.Areas().Select(a => a.Name));
            var pattern = added.GetValueOrDefault("pattern") ?? First(gg.Link.LoadPatterns().Select(p => p.Name));
            if (area.Length == 0 || pattern.Length == 0) return "nothing to load: no area or pattern";
            gg.Link.SetAreaLoad(area, pattern, 7.0713, true);
            return $"area {area}: uniform 7.0713 in {pattern}";
        });
        yield return new Edit("a line load on the new beam", "", (gg, log) =>
        {
            var frame = added.GetValueOrDefault("frame") ?? First(gg.Link.Frames().Select(f => f.Name));
            var pattern = added.GetValueOrDefault("pattern") ?? First(gg.Link.LoadPatterns().Select(p => p.Name));
            if (frame.Length == 0 || pattern.Length == 0) return "nothing to load: no frame or pattern";
            gg.Link.SetFrameLoad(frame, pattern, 7.0714, true);
            return $"frame {frame}: uniform 7.0714 in {pattern}";
        });
        yield return new Edit("a load combination added", "", (gg, log) =>
        {
            var first = First(gg.Link.LoadCases());
            if (first.Length == 0) return "nothing to combine: no load case";
            gg.Link.AddCombo("CPM-COMB", [(first, 7.0715)]);
            return $"combination CPM-COMB: {first} x 7.0715";
        });
        yield return new Edit("the new slab's section changed", "", (gg, log) =>
        {
            var area = added.GetValueOrDefault("area") ?? "";
            var other = gg.Link.AreaSections().Skip(1).FirstOrDefault() ?? "";
            if (area.Length == 0 || other.Length == 0) return "nothing to change: no new slab or no second slab section";
            gg.Link.SetAreaSection(area, other);
            return $"slab {area}: section {other}";
        });
        // What Ahmed's real ETABS model showed the writer had never seen (big test on his run copy, 2026-12-05; Ahmed: what
        // ETABS missed SAP2000 and SAFE will miss too): a change to a value an object already has, a combination where
        // combinations are already there, a second load of the same kind on one object, a section of a new shape (the
        // program works out its torsion itself), and tables the samples never had: point loads, local axes, groups,
        // springs and circle sections.
        string Existing(string kind) => kind == "area"
            ? g.Link.Areas().Select(a => a.Name).FirstOrDefault(a => a != added.GetValueOrDefault("area")) ?? ""
            : g.Link.Frames().Select(f => f.Name).FirstOrDefault(f => f != added.GetValueOrDefault("frame")) ?? "";
        string Pattern() => added.GetValueOrDefault("pattern") ?? First(g.Link.LoadPatterns().Select(p => p.Name));
        string OtherPattern() => g.Link.LoadPatterns().Select(p => p.Name).FirstOrDefault(p => p != Pattern()) ?? "";
        yield return new Edit("a second load combination, with one already there", "", (gg, log) =>
        {
            var there = gg.Link.Combos();
            var first = First(gg.Link.LoadCases());
            if (there.Count == 0 || first.Length == 0) return "nothing to add to: no combination or no load case";
            gg.Link.AddCombo("CPM-COMB2", [(first, 7.0716)]);
            return $"combination CPM-COMB2: {first} x 7.0716, beside {string.Join(", ", there.Take(3))}";
        });
        yield return new Edit("a second area load on a slab of the scratch model, in another pattern", "", (gg, log) =>
        {
            var (area, a, b) = (Existing("area"), Pattern(), OtherPattern());
            if (area.Length == 0 || a.Length == 0 || b.Length == 0) return "nothing to load: no area or not two patterns";
            gg.Link.SetAreaLoad(area, b, 7.0717, true);
            gg.Link.SetAreaLoad(area, a, 7.0718, true);
            return $"area {area}: uniform 7.0717 in {b}, then 7.0718 in {a}";
        });
        yield return new Edit("a second area load on the same slab in the same pattern, added to the first", "", (gg, log) =>
        {
            var (area, a) = (Existing("area"), Pattern());
            if (area.Length == 0 || a.Length == 0) return "nothing to load: no area or pattern";
            gg.Link.SetAreaLoad(area, a, 7.0719, false);
            return $"area {area}: uniform 7.0719 more in {a} (not replacing)";
        });
        yield return new Edit("a second line load on the same beam in the same pattern, added to the first", "", (gg, log) =>
        {
            var (frame, a) = (added.GetValueOrDefault("frame") ?? Existing("frame"), Pattern());
            if (frame.Length == 0 || a.Length == 0) return "nothing to load: no frame or pattern";
            gg.Link.SetFrameLoad(frame, a, 7.0721, false);
            return $"frame {frame}: uniform 7.0721 more in {a} (not replacing)";
        });
        yield return new Edit("a slab of the scratch model given another section", "", (gg, log) =>
        {
            var area = Existing("area");
            var section = gg.Link.Areas().FirstOrDefault(a => a.Name == area)?.Section ?? "";
            var other = gg.Link.AreaSections().FirstOrDefault(s => s != section) ?? "";
            if (area.Length == 0 || other.Length == 0) return "nothing to change: no area or no other slab section";
            gg.Link.SetAreaSection(area, other);
            return $"slab {area}: section {section} -> {other}";
        });
        yield return new Edit("a slab of the scratch model given a local axis angle", "", (gg, log) =>
        {
            var area = Existing("area");
            if (area.Length == 0) return "nothing to turn: no area";
            var answer = Convert.ToInt32(gg.Link.Raw("turn an area's local axes", m => m.AreaObj.SetLocalAxes(area, 30.7122, 0)), C);
            return answer == 0 ? $"area {area}: local axis angle 30.7122" : $"not taken: SetLocalAxes answered {answer}";
        });
        yield return new Edit("a point load on a point", "", (gg, log) =>
        {
            var point = added.GetValueOrDefault("point") ?? First(gg.Link.Points().Select(p => p.Name));
            var a = Pattern();
            if (point.Length == 0 || a.Length == 0) return "nothing to load: no point or pattern";
            var answer = Convert.ToInt32(gg.Link.Raw("load a point", m => { double[] f = [0, 0, -7.0723, 0.7124, 0, 0]; return m.PointObj.SetLoadForce(point, a, ref f, true, "Global", 0); }), C);
            return answer == 0 ? $"point {point}: FZ -7.0723, MX 0.7124 in {a}" : $"not taken: SetLoadForce answered {answer}";
        });
        yield return new Edit("a second point load on the same point, in another pattern", "", (gg, log) =>
        {
            var point = added.GetValueOrDefault("point") ?? First(gg.Link.Points().Select(p => p.Name));
            var b = OtherPattern();
            if (point.Length == 0 || b.Length == 0) return "nothing to load: no point or no second pattern";
            var answer = Convert.ToInt32(gg.Link.Raw("load a point again", m => { double[] f = [0, 0, -7.0725, 0, 0, 0]; return m.PointObj.SetLoadForce(point, b, ref f, false, "Global", 0); }), C);
            return answer == 0 ? $"point {point}: FZ -7.0725 in {b}" : $"not taken: SetLoadForce answered {answer}";
        });
        yield return new Edit("a point spring on a point", "", (gg, log) =>
        {
            var point = added.GetValueOrDefault("point") ?? First(gg.Link.Points().Select(p => p.Name));
            if (point.Length == 0) return "nothing to support: no point";
            var answer = Convert.ToInt32(gg.Link.Raw("give a point a spring", m => { double[] k = [0, 0, 7126, 0, 0, 0]; return m.PointObj.SetSpring(point, ref k, 0, false, true); }), C);
            return answer == 0 ? $"point {point}: spring U3 7126" : $"not taken: SetSpring answered {answer}";
        });
        yield return new Edit("a group with a point and a slab in it", "", (gg, log) =>
        {
            var (point, area) = (added.GetValueOrDefault("point") ?? First(gg.Link.Points().Select(p => p.Name)), Existing("area"));
            if (point.Length == 0 || area.Length == 0) return "nothing to group: no point or area";
            var answer = Convert.ToInt32(gg.Link.Raw("make a group", m =>
            {
                int a = Convert.ToInt32(m.GroupDef.SetGroup("CPM-G"));
                if (a != 0) return a;
                a = Convert.ToInt32(m.PointObj.SetGroupAssign(point, "CPM-G", false, 0));
                return a != 0 ? a : m.AreaObj.SetGroupAssign(area, "CPM-G", false, 0);
            }), C);
            return answer == 0 ? $"group CPM-G: point {point}, area {area}" : $"not taken: the group calls answered {answer}";
        });
        yield return new Edit("a rectangle frame section of a new shape", "", (gg, log) =>
        {
            var material = First(gg.Link.Materials());
            if (material.Length == 0) return "nothing to make it of: no material";
            var answer = Convert.ToInt32(gg.Link.Raw("add a rectangle section", m => m.PropFrame.SetRectangle("CPM-RECT", material, 0.7127, 0.3128)), C);
            return answer == 0 ? $"section CPM-RECT, {material}, 0.7127 deep by 0.3128 wide" : $"not taken: SetRectangle answered {answer}";
        });
        yield return new Edit("a circle frame section", "", (gg, log) =>
        {
            var material = First(gg.Link.Materials());
            if (material.Length == 0) return "nothing to make it of: no material";
            var answer = Convert.ToInt32(gg.Link.Raw("add a circle section", m => m.PropFrame.SetCircle("CPM-CIRC", material, 0.7129)), C);
            return answer == 0 ? $"section CPM-CIRC, {material}, 0.7129 across" : $"not taken: SetCircle answered {answer}";
        });
        yield return new Edit("the new beam deleted", "", (gg, log) =>
        {
            var frame = added.GetValueOrDefault("frame") ?? "";
            if (frame.Length == 0) return "nothing to delete: no new beam";
            gg.Link.Delete("frame", frame);
            return $"frame {frame} deleted";
        });
        yield return new Edit("an area of the scratch model deleted", "", (gg, log) =>
        {
            var area = gg.Link.Areas().Select(a => a.Name).FirstOrDefault(a => a != added.GetValueOrDefault("area")) ?? "";
            if (area.Length == 0) return "nothing to delete: no area";
            gg.Link.Delete("area", area);
            return $"area {area} deleted";
        });
        yield return new Edit("a frame of the scratch model deleted", "", (gg, log) =>
        {
            var frame = gg.Link.Frames().Select(f => f.Name).FirstOrDefault() ?? "";
            if (frame.Length == 0) return "nothing to delete: no frame";
            gg.Link.Delete("frame", frame);
            return $"frame {frame} deleted";
        });
        // After the deletes: the name the program gives a new object (ETABS takes the lowest free number, big test 2026-12-05).
        yield return new Edit("a slab added after a delete", "", (gg, log) =>
        {
            var (x0, y0, x1, y1) = Box();
            var z = Z();
            double w = Math.Max(1, (x1 - x0) / 5), h = Math.Max(1, (y1 - y0) / 5);
            var section = First(gg.Link.AreaSections());
            var name = gg.Link.AddArea([(x1 - 0.7131 - w, y1 - 0.7132 - h, z), (x1 - 0.7131, y1 - 0.7132 - h, z), (x1 - 0.7131, y1 - 0.7132, z), (x1 - 0.7131 - w, y1 - 0.7132, z)], section);
            return $"slab {name}, section {section}, after an area and a frame were deleted";
        });
        _ = mark;
    }

    /// <summary>A table as the program gives it for editing: its fields and rows.</summary>
    internal static (string[] Fields, List<string[]> Rows) ForEditing(ReferenceData.Gather g, string key) =>
        ((string[], List<string[]>))g.Link.Raw("read " + key + " for editing", m =>
        {
            int version = 0, records = 0; string[] fields = [], data = [];
            EditableTables.ShowEveryPattern(m);
            m.DatabaseTables.GetTableForEditingArray(key, "", ref version, ref fields, ref records, ref data);
            fields ??= []; data ??= [];
            var width = fields.Length;
            var rows = width == 0 ? [] : Enumerable.Range(0, records).Select(r => data.Skip(r * width).Take(width).Select(v => v ?? "").ToArray()).Where(r => r.Length == width).ToList();
            return (fields, rows);
        })!;

    /// <summary>The rows put into the table and applied; on a refusal the editing is cancelled and the rows before are put back.</summary>
    internal static (bool Ok, string Said) Apply(ReferenceData.Gather g, string key, string[] fields, List<string[]> rows, List<string[]> before)
    {
        // SAP2000 loses its patterns on its import of this table (0.4.22 and 0.4.34 field tests): never written here.
        if (g.Program.Key == CsiProgram.Sap2000.Key && string.Equals(key, "Load Pattern Definitions", StringComparison.OrdinalIgnoreCase))
            return (false, "not written: SAP2000 empties its load patterns on an import of this table");
        if (g.Program.Key == CsiProgram.Sap2000.Key && CsiProMax.Model.SapKept.IsDesignTarget(key)) return (false, "not written: " + CsiProMax.Model.SapKept.DesignTargetsWhy);
        return ((bool, string))g.Link.Raw("apply " + key, m =>
        {
            int version = 0;
            var f = fields.ToArray();
            var all = rows.SelectMany(r => r).ToArray();
            try { m.DatabaseTables.CancelTableEditing(); } catch { /* nothing staged */ }
            if (Convert.ToInt32(m.DatabaseTables.SetTableForEditingArray(key, ref version, ref f, rows.Count, ref all)) != 0)
                return (false, "SetTableForEditingArray refused the rows");
            int fatal = 0, errors = 0, warnings = 0, info = 0; string log = "";
            var units = EditableTables.PresentUnits(m);
            int applied = Convert.ToInt32(m.DatabaseTables.ApplyEditedTables(true, ref fatal, ref errors, ref warnings, ref info, ref log));
            EditableTables.KeepUnits(m, units);
            log ??= "";
            var ok = applied == 0 && fatal == 0 && errors == 0;
            if (!ok)
            {
                try { m.DatabaseTables.CancelTableEditing(); } catch { /* nothing more to undo */ }
                Tools.CsiTools.RestoreRows(m, key, fields, before);
            }
            return (ok, $"applied {applied}, {fatal} fatal, {errors} errors, {warnings} warnings; log: {EditableTables.LogCut(log)}");
        })!;
    }

    private static string TableCsv(ReferenceData.Gather g, string key)
    {
        try
        {
            var data = g.Link.ReadTable(key, null, null);
            var sb = new StringBuilder(string.Join(",", data.Fields.Select(Q))).AppendLine();
            foreach (var row in data.Rows.Take(200)) sb.AppendLine(string.Join(",", row.Select(Q)));
            if (data.Rows.Count > 200) sb.AppendLine($"... {data.Rows.Count - 200} more rows");
            return sb.ToString();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return $"not read ({ex.GetType().Name}: {Short(ex.Message)})"; }
    }

    // ------------------------------------------------------------------ the writer's copy opened in the program

    /// <summary>
    /// The scratch model's own file (as <see cref="ProgramFileSamples"/> saved it) read and written back by CSI ProMax's
    /// own file writer, the copy opened in the program, and the program's text export of it compared with its text
    /// export of the original: the program takes the writer's file, with the same model. Then the scratch model again.
    /// </summary>
    public static string WriterCopy(ReferenceData.Gather g)
    {
        var model = g.ModelPath;
        if (model.Length == 0 || !Path.GetFileName(model).Contains("cpm-field-test", StringComparison.OrdinalIgnoreCase))
            return "not made: the scratch model's own file is not known";
        var kind = RealModelField.ModelKind(g.Program);
        if (!Path.GetExtension(model).Equals(kind, StringComparison.OrdinalIgnoreCase) || !File.Exists(model))
            return $"not made: the scratch model is not a {kind} file";
        var folder = Path.Combine(ProgramFileSamples.FolderFor(g.WorkFolder, g.Program, g.Link.Info().Version), "writer");
        Directory.CreateDirectory(folder);
        try { return ThroughWriter(g, model, folder, "cpm-field-test"); }
        finally { OpenAgain(g); }
    }

    /// <summary><paramref name="file"/> exported as it is (A), then read and written by CSI ProMax's writer, the written
    /// file opened and exported (W), and A and W compared. The caller opens the scratch model again.</summary>
    private static string ThroughWriter(ReferenceData.Gather g, string file, string folder, string stem)
    {
        var text = TextTypes(g.Program);
        var ext = RealModelField.TextKinds(g.Program)[0];
        var kind = RealModelField.ModelKind(g.Program);
        var said = new List<string>();
        var aFile = Path.Combine(folder, $"{stem} A ({g.Program.Name}'s own export){ext}");
        var opened = Open(g, file);
        said.Add($"original opened ({opened}), A " + ProgramFileSamples.Export(g, text, aFile, "text export"));

        ProgramFile read;
        try { read = ProgramFile.Read(ReadShared(file)); }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            return string.Join("; ", said) + $"; CSI ProMax's reader refused it ({ex.GetType().Name}: {Short(ex.Message)})";
        }
        var written = Path.Combine(Path.GetTempPath(), "cpm-field-writer-" + Guid.NewGuid().ToString("N")[..8], $"{stem} (CSI ProMax's writer){kind}");
        Directory.CreateDirectory(Path.GetDirectoryName(written)!);
        try
        {
            read.Write(written);
            var same = File.ReadAllBytes(written).AsSpan().SequenceEqual(ReadShared(file));
            said.Add($"written by CSI ProMax ({new FileInfo(written).Length / 1024} KB, {(same ? "byte for byte the same" : "not byte for byte the same")})");
            var openedW = Open(g, written);
            var wFile = Path.Combine(folder, $"{stem} W (CSI ProMax's writer, opened and exported by {g.Program.Name}){ext}");
            said.Add($"opened by {g.Program.Name} ({openedW}), W " + ProgramFileSamples.Export(g, text, wFile, "text export"));
            if (File.Exists(aFile) && File.Exists(wFile))
            {
                var (a, w) = (File.ReadAllText(aFile), File.ReadAllText(wFile));
                var diff = g.Program.Key == CsiProgram.Etabs.Key ? LineDiff(a, w) : SafeRoundTrip.Diff(a, w, "A", "W");
                File.WriteAllText(Path.Combine(folder, $"{stem} diff A-W.md"), diff, new UTF8Encoding(false));
                said.Add("A to W: " + (g.Program.Key == CsiProgram.Etabs.Key ? LineCount(a, w) : SafeRoundTrip.Count(a, w)));
            }
        }
        finally
        {
            try { Directory.Delete(Path.GetDirectoryName(written)!, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* a copy in the temp folder */ }
        }
        File.WriteAllText(Path.Combine(folder, $"{stem} writer.md"), $"# {stem} through CSI ProMax's writer\n\n" + string.Join("\n", said.Select(s => "- " + s)) + "\n", new UTF8Encoding(false));
        return string.Join("; ", said);
    }

    // ------------------------------------------------------------------ the engineer's own samples

    /// <summary>
    /// Model files the engineer put in <see cref="SamplesFolder"/> for this program (its own file kind or its text
    /// kind), smallest first: each copied to a temporary folder, opened in the scratch window, exported as text and as
    /// the tables export, its header read, and taken through the writer as <see cref="WriterCopy"/> does. The copies are
    /// never saved and are deleted after; the originals are only read. Then the scratch model again.
    /// </summary>
    public static string Samples(ReferenceData.Gather g)
    {
        if (!Directory.Exists(SamplesFolder)) return $"none: put model files in {SamplesFolder} for the test to open and export them";
        var kinds = RealModelField.TextKinds(g.Program).Append(RealModelField.ModelKind(g.Program)).ToArray();
        var files = Directory.EnumerateFiles(SamplesFolder, "*", SearchOption.AllDirectories)
            .Where(f => kinds.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            .Select(f => new FileInfo(f)).OrderBy(f => f.Length).ToList();
        if (files.Count == 0) return $"none of {g.Program.Name}'s ({string.Join(", ", kinds)}) in {SamplesFolder}";
        var root = Path.Combine(ProgramFileSamples.FolderFor(g.WorkFolder, g.Program, g.Link.Info().Version), "samples");
        Directory.CreateDirectory(root);
        var lines = new List<string>();
        var watch = Stopwatch.StartNew();
        var temp = Path.Combine(Path.GetTempPath(), "cpm-field-samples-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            foreach (var f in files)
            {
                if (lines.Count >= MostSamples) { lines.Add($"{f.Name}: not taken (most samples, {MostSamples})"); continue; }
                if (f.Length > MostSample) { lines.Add($"{f.Name}: not taken ({f.Length / 1024 / 1024} MB, over {MostSample / 1024 / 1024} MB)"); continue; }
                if (watch.Elapsed > SamplesTime) { lines.Add($"{f.Name}: not taken (out of time, {SamplesTime.TotalMinutes:0} minutes)"); continue; }
                var stem = Clean(Path.GetFileNameWithoutExtension(f.Name));
                var folder = Path.Combine(root, stem);
                Directory.CreateDirectory(folder);
                Directory.CreateDirectory(temp);
                var copy = Path.Combine(temp, f.Name);
                try
                {
                    File.Copy(f.FullName, copy, true);
                    var header = Path.GetExtension(f.Name).Equals(RealModelField.ModelKind(g.Program), StringComparison.OrdinalIgnoreCase) ? ProgramFileSamples.Header(copy) : "a text file";
                    var said = new List<string> { $"{f.Length / 1024} KB, {header}" };
                    if (Path.GetExtension(f.Name).Equals(RealModelField.ModelKind(g.Program), StringComparison.OrdinalIgnoreCase))
                    {
                        said.Add(ThroughWriter(g, copy, folder, stem));
                        // Opened again as it is, for the tables export (the writer's copy is open after ThroughWriter).
                        Open(g, copy);
                    }
                    else said.Add($"opened ({Open(g, copy)}), " + ProgramFileSamples.Export(g, TextTypes(g.Program), Path.Combine(folder, $"{stem} A ({g.Program.Name}'s own export){RealModelField.TextKinds(g.Program)[0]}"), "text export"));
                    said.Add(ProgramFileSamples.Export(g, ProgramFileSamples.TablesTypes(g.Program), Path.Combine(folder, stem + " tables.txt"), "tables export"));
                    File.WriteAllText(Path.Combine(folder, "about.md"), $"# {f.Name}\n\n" + string.Join("\n", said.Select(s => "- " + s)) + "\n", new UTF8Encoding(false));
                    lines.Add($"{f.Name}: {string.Join("; ", said)}");
                }
                catch (Exception ex) when (ex is not OutOfMemoryException) { lines.Add($"{f.Name}: stopped ({ex.GetType().Name}: {Short(ex.Message)})"); }
                finally { try { Directory.Delete(temp, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }
            }
        }
        finally { OpenAgain(g); }
        File.WriteAllText(Path.Combine(root, "samples.md"), $"# Sample files from {SamplesFolder}\n\n" + string.Join("\n", lines.Select(l => "- " + l)) + "\n", new UTF8Encoding(false));
        return $"{ProgramFileSamples.FolderName}\\{Path.GetFileName(Path.GetDirectoryName(root))}\\samples: {lines.Count} files, see samples.md";
    }

    // ------------------------------------------------------------------ shared

    internal static List<(string Name, int Value)> TextTypes(CsiProgram program)
    {
        try { return ProgramFileSamples.FileTypes(program).Where(t => SafeRoundTrip.Texty(t.Name)).ToList(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return []; }
    }

    /// <summary>Opens <paramref name="file"/> in the scratch window, answering the program's own notices while it opens; says what it answered.</summary>
    internal static string Open(ReferenceData.Gather g, string file)
    {
        var said = new System.Collections.Concurrent.ConcurrentQueue<string>();
        using var stop = new CancellationTokenSource();
        var answering = g.ProcessId > 0 && OperatingSystem.IsWindows() ? Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                try { foreach (var w in ScratchDialogs.CloseNotices(g.ProcessId, g.Program)) said.Enqueue(w); } catch (Exception ex) when (ex is not OutOfMemoryException) { }
                try { await Task.Delay(500, stop.Token); } catch (OperationCanceledException) { }
            }
        }) : Task.CompletedTask;
        string answer;
        try { answer = "answered " + Convert.ToInt32(g.Link.Raw("open " + Path.GetFileName(file), m => m.File.OpenFile(file)), C).ToString(C); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { answer = ex.GetType().Name + " " + Short(ex.Message); }
        finally
        {
            stop.Cancel();
            try { answering.Wait(2000); } catch (AggregateException) { }
        }
        return said.IsEmpty ? answer : answer + "; its notices: " + Short(string.Join(" / ", said));
    }

    /// <summary>The scratch model opened again in the scratch window, for the items after.</summary>
    private static void OpenAgain(ReferenceData.Gather g)
    {
        if (g.ModelPath.Length > 0 && File.Exists(g.ModelPath)) Open(g, g.ModelPath);
    }

    private static byte[] ReadShared(string file)
    {
        using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var b = new MemoryStream();
        s.CopyTo(b);
        return b.ToArray();
    }

    /// <summary>Lines of two .e2k texts that differ, leaving out the comment lines with the file's name and date.</summary>
    private static string LineDiff(string a, string b)
    {
        var (only1, only2) = Lines(a, b);
        return $"# A against W\n\nLines only in A: {only1.Count}; only in W: {only2.Count}.\n\n"
            + string.Join("\n", only1.Take(200).Select(l => "- A: " + l)) + "\n" + string.Join("\n", only2.Take(200).Select(l => "- W: " + l)) + "\n";
    }

    private static string LineCount(string a, string b)
    {
        var (only1, only2) = Lines(a, b);
        return only1.Count + only2.Count == 0 ? "the same in every line" : $"{only1.Count} lines only in A, {only2.Count} only in W";
    }

    private static (List<string>, List<string>) Lines(string a, string b)
    {
        static List<string> Of(string t) => t.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').Where(l => !l.TrimStart().StartsWith('$') && l.Trim().Length > 0).ToList();
        var (la, lb) = (Of(a), Of(b));
        var setB = lb.ToHashSet(StringComparer.Ordinal);
        var setA = la.ToHashSet(StringComparer.Ordinal);
        return (la.Where(l => !setB.Contains(l)).ToList(), lb.Where(l => !setA.Contains(l)).ToList());
    }

    private static string Q(string v) => "\"" + (v ?? "").Replace("\"", "\"\"").Replace("\r", " ").Replace("\n", " ") + "\"";
    private static string N(double v) => v.ToString("0.####", C);
    private static string Clean(string name) => new string(name.Select(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' or '(' or ')' or '.' ? c : '_').ToArray()).Trim();
    private static string Short(string s) => s.Length > 300 ? s[..300] + "..." : s;
}
