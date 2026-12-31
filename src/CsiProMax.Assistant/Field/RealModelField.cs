using System.Globalization;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;

namespace CsiProMax.Assistant;

/// <summary>
/// Real models, in and out with nothing lost (Ahmed 2026-11-27: "it should be nothing lost whenever we get into etabs or
/// out or sap or safe it should be exactly the same", and the results must match the original run). For each model
/// file found on the PC, a copy only: the program opens the copy as it is (A), and CSI ProMax reads the same copy, writes
/// it back and runs it through the Engine (B). Every model table the program has is compared, A against B, row by row and
/// field by field; then the analysis and design results the Engine brought back are compared with the same tables of A.
/// Any difference fails, naming the table, the row and the field.
/// </summary>
public static class RealModelField
{
    /// <summary>The models each program's part takes at most, newest first (each is opened, analysed and designed twice).</summary>
    public static int MostModels { get; set; } = 3;

    /// <summary>The program's own example models taken as well, one per kind of example (design code, analysis type).</summary>
    public static int MostExamples { get; set; } = 4;

    /// <summary>A list of model files to take as well, one full path a line (Ahmed's own choice of models).</summary>
    public static string ListFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CsiProMax", "real-models.txt");

    /// <summary>The text model files of a program (what CSI ProMax opens): ETABS .e2k, SAP2000 .s2k, SAFE .f2k.</summary>
    public static string[] TextKinds(CsiProgram program) => program.Key switch
    {
        "sap2000" => [".s2k", ".$2k"],
        "safe" => [".f2k", ".$fk"],
        _ => [".e2k", ".$et"],
    };

    /// <summary>The program's own model file: ETABS .edb, SAP2000 .sdb, SAFE .fdb.</summary>
    public static string ModelKind(CsiProgram program) => program.Key switch { "sap2000" => ".sdb", "safe" => ".fdb", _ => ".edb" };

    /// <summary>A program's own model file CSI ProMax can be given as text: ETABS exports its .e2k through its API
    /// (File.ExportFile, TextFile); SAP2000 keeps a .$2k beside a model it saved, and any .sdb's tables are read as its .s2k.</summary>
    public static bool Takes(CsiProgram program, string file) =>
        TextKinds(program).Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase)
        || Path.GetExtension(file).Equals(ModelKind(program), StringComparison.OrdinalIgnoreCase) && (program.Key == CsiProgram.Etabs.Key || program.Key == CsiProgram.Sap2000.Key || TwinOf(program, file) is not null);

    private static string? TwinOf(CsiProgram program, string file) =>
        TextKinds(program).Select(k => Path.ChangeExtension(file, k)).FirstOrDefault(File.Exists);

    /// <summary>The program's own examples (its Verification folder), the smallest first: the model kinds a PC's
    /// own models may not have (Ahmed 2026-11-27: "tested for all types of models").</summary>
    public static List<string> Examples(CsiProgram program, int most)
    {
        try
        {
            var api = EtabsApi.FindApiFile(program);
            var folder = Path.Combine(Path.GetDirectoryName(api) ?? "", "Verification");
            if (!Directory.Exists(folder)) return [];
            return Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Where(f => Takes(program, f))
                .Select(f => new FileInfo(f)).GroupBy(f => Path.GetFileName(Path.GetDirectoryName(f.FullName)) ?? "")
                .Select(g => g.OrderBy(f => f.Length).First()).OrderBy(f => f.Length).Take(most).Select(f => f.FullName).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EtabsException) { return []; }
    }

    /// <summary>Folders and files that are CSI ProMax's or the tests' own, never a real model.</summary>
    public static bool IsOurs(string path) =>
        new[] { "CSI ProMax", "CsiProMax", "etabs-promax", "Field test", "pack copies", "\\cpm-", "/cpm-", " run\\", " run/" }.Any(w => path.Contains(w, StringComparison.OrdinalIgnoreCase))
        || Path.GetFileName(path).StartsWith("cpm-", StringComparison.OrdinalIgnoreCase);

    /// <summary>The real models to take: the list file's, then the newest text models in Documents, Downloads and Desktop.</summary>
    public static List<string> Find(CsiProgram program, IEnumerable<string>? roots = null, string? listFile = null)
    {
        var found = new List<string>();
        try
        {
            if (File.Exists(listFile ?? ListFile))
                found.AddRange(File.ReadAllLines(listFile ?? ListFile).Select(l => l.Trim().Trim('"')).Where(l => l.Length > 0 && File.Exists(l) && Takes(program, l)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        roots ??= [Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Path.Combine(home, "Downloads"), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)];
        var files = new List<FileInfo>();
        foreach (var root in roots.Where(Directory.Exists)) Walk(root, 0);
        void Walk(string dir, int depth)
        {
            try
            {
                foreach (var f in Directory.EnumerateFiles(dir))
                    if (Takes(program, f) && !IsOurs(f)) files.Add(new FileInfo(f));
                if (depth < 3) foreach (var d in Directory.EnumerateDirectories(dir)) if (!IsOurs(d + "\\")) Walk(d, depth + 1);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        // A model and its own text twin are one model: the text is taken.
        found.AddRange(files.OrderByDescending(f => f.LastWriteTimeUtc).Select(f => f.FullName)
            .Where(f => !Path.GetExtension(f).Equals(ModelKind(program), StringComparison.OrdinalIgnoreCase) || TwinOf(program, f) is null));
        return found.Distinct(StringComparer.OrdinalIgnoreCase).Take(MostModels).ToList();
    }

    public static void Run(FieldContext ctx, CsiProgram program)
    {
        var models = Find(program).Concat(Examples(program, MostExamples)).ToList();
        if (models.Count == 0)
        {
            // Not a reason to leave the check out: the test's own scratch model, written as the program writes it, stands in.
            ctx.Note($"real models in {program.Name}", $"no {string.Join("/", TextKinds(program))} model of yours was found in Documents, Downloads or Desktop, or in {ListFile}; the scratch model's round trip covers it");
            return;
        }
        foreach (var file in models) One(ctx, program, file);
    }

    /// <summary>The version a binary model's header says saved it ("21.2.0"); null for a text model or one not read.
    /// ETABS writes the saving version third ("ETABS", "23.05", "23.2.0"); SAP2000 writes it second and its file format
    /// third ("SAP2000", "26.3.0", "26.22"), as ProgramFile reads them, so a SAP2000 file is read at the second.</summary>
    internal static string? SavedBy(string path)
    {
        try
        {
            var head = new byte[CsiProMax.ProgramFiles.ProgramFile.HeaderLength];
            using (var s = File.OpenRead(path)) if (s.Read(head, 0, head.Length) < head.Length) return null;
            string At(int at) => System.Text.Encoding.ASCII.GetString(head, at, 16).Split('\0')[0].Trim();
            var text = At(0).StartsWith("SAP2000", StringComparison.OrdinalIgnoreCase) ? At(16) : At(32);
            return Version.TryParse(text, out _) ? text : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// The version of the program on this PC that opens the models: the link's, else the version the Engine's Run chose,
    /// else the one install of it found. The real models run after the scratch window is closed, so its link may no
    /// longer answer GetVersion; the newer-model check then had no version to compare with and gave SAP2000 24 models it
    /// cannot open (Ehab's SAP2000 24 field test, issue #802, 2026-12-15: three .SDB files "answered 1").
    /// </summary>
    internal static string ProgramVersionHere(CsiProgram program, ICsiLink link, Func<IReadOnlyList<CsiInstall>>? installs = null)
    {
        try { if (OlderProgram.VersionOf(link) is { Length: > 0 } v) return v; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { /* the window is gone: the install says it */ }
        if (CsiInstalls.Chosen(program)?.Number is { } chosen) return chosen.ToString();
        try
        {
            var all = (installs ?? (() => CsiInstalls.Of(program)))();
            return all.Count == 1 && all[0].Number is { } only ? only.ToString() : "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ""; }
    }

    /// <summary>What the report says of a model file the program would not open: the version its header names and the
    /// program's, so the next run's report settles whether the version was the cause.</summary>
    internal static string VersionsSaid(CsiProgram program, string file, string here)
    {
        var saved = SavedBy(file);
        return $"{Path.GetFileName(file)}'s header says {(saved is null ? "no version" : $"{program.Name} {saved}")} saved it; {program.Name} here is {(here.Length > 0 ? here : "of a version not read")}";
    }

    /// <summary>The saving version when it is newer, by major and minor, than the program's ("20.0.0"); else null.</summary>
    internal static string? NewerThanProgram(string? saved, string program)
    {
        static Version? Of(string? v) => v is null ? null : Version.TryParse(new string(v.TakeWhile(c => char.IsDigit(c) || c == '.').ToArray()).Trim('.'), out var x) ? new Version(x.Major, Math.Max(0, x.Minor)) : null;
        return Of(saved) is { } s && Of(program) is { } p && s > p ? saved : null;
    }

    /// <summary>
    /// True for a model of SAP2000 v16 or older in SAP2000 23 or newer, which no longer has the parts that read such files
    /// (CSI's page wiki.csiamerica.com/x/qACbAg: SAPTRANS.zip has to be added by hand). Three 14.2 and 15.2 models counted as our
    /// failures in Ehab's SAP2000 24 run (issue 802, 2026-12-22).
    /// </summary>
    internal static bool NeedsTranslator(CsiProgram program, string? saved, string here)
    {
        static int Major(string? v) => int.TryParse((v ?? "").Split('.')[0], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0;
        return program.Key == CsiProgram.Sap2000.Key && Major(saved) is > 0 and <= 16 && Major(here) >= 23;
    }

    /// <summary>One real model: a copy opened as it is, and the same copy through CSI ProMax and the Engine, compared.</summary>
    public static void One(FieldContext ctx, CsiProgram program, string original)
    {
        var name = Path.GetFileNameWithoutExtension(original);
        var folder = Path.Combine(ctx.Folder, "real models", Safe(name));
        Directory.CreateDirectory(folder);
        var copy = Path.Combine(folder, Path.GetFileName(original));
        // SAP2000's text twin goes with its model.
        if (TwinOf(program, original) is { } twinOriginal && !TextKinds(program).Contains(Path.GetExtension(original), StringComparer.OrdinalIgnoreCase))
            try { File.Copy(twinOriginal, Path.Combine(folder, Path.GetFileName(twinOriginal)), overwrite: true); } catch (IOException) { }
        var title = $"your model {Path.GetFileName(original)} in {program.Name}: ";
        if (ctx.Step(title + "a copy is made (your file is only read)", () => { File.Copy(original, copy, overwrite: true); File.SetAttributes(copy, FileAttributes.Normal); return $"{new FileInfo(copy).Length:N0} bytes from {original}"; }) is null) return;

        // A: the program opens the copy as it is, analyses and designs it.
        Snapshot? a = null;
        CsiProMax.Checks.Stability.StabilityCheck.Report? live = null;
        var liveWhy = "";
        var text = copy;
        var kinds = EngineRun.Kinds[program.Key].Select(k => k.Kind).ToList();
        ctx.Step(title + $"{program.Name} opens it as it is, analyses and designs it, and every table is read", () =>
        {
            // A model saved by a newer version than the program on this PC is not opened by it (ETABS 20.0.0 answered 1 for
            // Model-D, saved by 21.2: main 8db3a65 field test on Ehab's PC, 2026-12-14): that is the version, not a failure.
            var here = FieldTest.IsLive(ctx.Link) ? ProgramVersionHere(program, ctx.Link) : "";
            if (NewerThanProgram(SavedBy(copy), here) is { } saved)
                throw new FieldSkipException($"opening a model saved by {program.Name} {saved}: {OlderProgram.Marker} {program.Name} ({here}); a program opens the files of its own and older versions only");
            var sub = new FieldContext(program, Path.Combine(folder, "as is"), new OfflineEtabs());
            Directory.CreateDirectory(sub.Folder);
            // Your own file, opened as it is: no Modeler is in it, so its own version and the program's are named.
            using var window = ScratchProgram.Start(program, sub, copy) ?? throw (NeedsTranslator(program, SavedBy(copy), here)
                ? new FieldSkipException($"{program.Name} {here} does not open models of v16 and older without CSI's own translator (SAPTRANS.zip, wiki.csiamerica.com/x/qACbAg): {VersionsSaid(program, copy, here)}")
                : new FieldCheckException($"{program.Name} could not open your model as it is ({VersionsSaid(program, copy, here)}): {Failed(sub)}"));
            try
            {
                var link = window.Link;
                // Each part and each table read is written down as it starts: the 0.4.70 full test sat 18 minutes in this
                // step on a 25 KB Verification model with ETABS busy and no word of which call it was in.
                Progress = Path.Combine(sub.Folder, "progress.txt");
                Mark("read every model table");
                var model = ModelTables(link);
                Mark("the live instability check");
                // The check as the chat's find_instabilities makes it, read live from the program before it analyses.
                try { live = CsiProMax.Checks.Stability.StabilityCheck.Run(StabilityTools.Live.Read(link)); }
                catch (Exception ex) when (ex is EtabsException or InvalidOperationException) { liveWhy = ex.Message; }
                Mark("export the text file");
                if (!TextKinds(program).Contains(Path.GetExtension(copy), StringComparer.OrdinalIgnoreCase)) text = TextFor(program, link, copy, folder);
                Mark("run the analysis");
                link.RunAnalysis();
                Mark("run the design");
                try { DesignResults.RunDesign(link, kinds); } catch (Exception ex) when (ex is EtabsException or ToolInputException) { }
                Mark("read every result and design table");
                var results = ResultTables(link, null);
                // The program's table list after its run, key, name, empty and importable, beside the model: the pack keys
                // its tables by name and this run by key, and the report must show what was listed when none matched.
                var listed = link.Tables().DistinctBy(t => t.Key, StringComparer.OrdinalIgnoreCase).ToList();
                File.WriteAllLines(Path.Combine(folder, "tables listed after the program's run.txt"), listed.Select(t => $"{t.Key} | {t.Name} | {(t.Empty ? "empty" : "has data")} | import {t.Import}{(results.ContainsKey(t.Key) ? " | read as a result table" : "")}"));
                a = new Snapshot(model, results) { Names = listed.ToDictionary(t => t.Key, t => t.Name, StringComparer.OrdinalIgnoreCase), Listed = listed };
                Mark("done");
                return $"{a.Model.Count} model tables, {a.Model.Sum(t => t.Value.Rows.Count):N0} rows; {a.Results.Count} result and design tables";
            }
            finally { Progress = null; window.Close(); }
        });
        if (a is null) return;

        // The pre-run check read live from the program (find_instabilities) must not call unstable a model the program
        // analyses: Ahmed 2026-11-27, "recheck that we're posting real things for instability".
        ctx.Step(title + $"find_instabilities on the model open in {program.Name} finds no error in it", () =>
        {
            if (live is null) throw new FieldCheckException("the check could not read the model from the program: " + liveWhy);
            var errors = live.Findings.Where(f => f.Level == CsiProMax.Checks.Stability.Level.Error).ToList();
            File.WriteAllLines(Path.Combine(folder, "instability check (live).txt"), live.Findings.Select(f => $"{f.Level} {f.Check}: {f.Message} | at {string.Join(", ", f.Objects.Take(8).Select(o => o.Kind + " " + o.Name))}").Concat(live.Notes.Select(n => "note: " + n)));
            if (errors.Count > 0 && ProgramSaysUnstable(Path.Combine(folder, "as is")) is { } said)
                return $"{errors.Count} error(s), and {program.Name}'s own analysis of the model says the same: {said} ({string.Join(" | ", errors.Take(3).Select(f => f.Message))})";
            FieldContext.Expect(errors.Count == 0, $"{errors.Count} error(s) the program does not have: " + string.Join(" | ", errors.Take(10).Select(f => $"{f.Check}: {f.Message} (at {string.Join(", ", f.Objects.Take(6).Select(o => o.Kind + " " + o.Name))})")));
            return $"{live.Warnings} warning(s); {live.Joints} joints, stiffness check {(live.StiffnessRan ? "made" : "not made")}";
        });

        // B: CSI ProMax reads the copy and the Engine writes it back and runs it.
        OfflineEtabs? mine = null;
        ctx.Step(title + "CSI ProMax reads it", () =>
        {
            var opened = OfflineEtabs.Open(text);
            opened.Model.Target = program.Key;
            mine = new OfflineEtabs(opened.Model, "");
            mine.SaveAs(Path.Combine(folder, "through CSI ProMax", Safe(name) + ".e2k"));
            return $"{mine.Frames().Count} frames, {mine.Areas().Count} areas" + (opened.Notes.Count > 0 ? "; " + string.Join(" | ", opened.Notes.Take(5)) : "");
        });
        if (mine is null) return;
        // The pre-run check must not call a model the program analyses unstable (Ahmed 2026-11-27: his model ran in ETABS
        // with no instability, and the check said "point 1983 free in UZ" and "no mass").
        ctx.Step(title + $"the pre-run instability check finds no error in it ({program.Name} analyses it as it is)", () =>
        {
            var report = CsiProMax.Checks.Stability.StabilityCheck.Run(CsiProMax.Checks.Stability.FromStructural.Read(mine.Model, program.Key));
            var errors = report.Findings.Where(f => f.Level == CsiProMax.Checks.Stability.Level.Error).ToList();
            File.WriteAllLines(Path.Combine(folder, "instability check.txt"), report.Findings.Select(f => $"{f.Level} {f.Check}: {f.Message} | at {string.Join(", ", f.Objects.Take(8).Select(o => o.Kind + " " + o.Name))}").Concat(report.Notes.Select(n => "note: " + n)));
            if (errors.Count > 0 && ProgramSaysUnstable(Path.Combine(folder, "as is")) is { } said)
                return $"{errors.Count} error(s), and {program.Name}'s own analysis of the model says the same: {said} ({string.Join(" | ", errors.Take(3).Select(f => f.Message))})";
            FieldContext.Expect(errors.Count == 0, $"{errors.Count} error(s) the program does not have: " + string.Join(" | ", errors.Take(10).Select(f => $"{f.Check}: {f.Message} (at {string.Join(", ", f.Objects.Take(6).Select(o => o.Kind + " " + o.Name))})")));
            return $"{report.Warnings} warning(s); {report.Joints} joints, stiffness check {(report.StiffnessRan ? "made" : "not made")}";
        });
        JsonObject? status = null;
        ctx.Step(title + $"the Engine writes it, {program.Name} opens that with no message, analyses and designs it, and the results come back", () =>
        {
            var started = EngineRun.Start(mine, analyse: true, kinds: kinds, keepOpen: false);
            FieldContext.Expect(started["ok"]?.GetValue<bool>() == true, "the run did not start: " + started["error"]);
            var until = DateTime.UtcNow.AddMinutes(60);
            while (EngineRun.Status(false)["done"]?.GetValue<bool>() != true && DateTime.UtcNow < until) Thread.Sleep(2000);
            status = EngineRun.Status(true);
            FieldContext.Expect(status["done"]?.GetValue<bool>() == true, "the run did not finish within 60 minutes: " + status["phase"]);
            FieldContext.Expect(string.IsNullOrEmpty(status["error"]?.GetValue<string>()), "the run stopped: " + status["error"]);
            FieldContext.Expect(status["pack"] is JsonObject, "no results came back");
            return string.Join(" | ", (status["lines"] as JsonArray ?? []).Select(l => l?.GetValue<string>()).TakeLast(2));
        });
        if (status?["pack"] is not JsonObject pack) return;

        var analysed = status["analysed_file"]?.GetValue<string>() ?? "";
        // First what the text file alone carries; what it does not is then put in through the program's tables (the
        // carry step, as every later run does) and must leave nothing different.
        Dictionary<string, TableData>? throughText = null;
        // The results of the run with the carried rows, once there is one: that run is the one every later run makes,
        // and the first run's results lack what only the carry puts back (HK CP-2013 Ex002: a link's DefLength 1000, not 1).
        JsonObject? carriedPack = null;
        var lostByText = new List<string>();
        ctx.Step(title + "the model tables after the round trip through the text file alone are read and compared", () =>
        {
            FieldContext.Expect(File.Exists(analysed), $"the Engine's analysed model is not there to compare ({analysed})");
            var b = Packs.PackCopy.Read(program, analysed, l => ModelTables(l, a.Model.Keys));
            FieldContext.Expect(b.Value is not null, "the Engine's model could not be read from a copy: " + b.Said);
            throughText = b.Value!;
            lostByText = Compare(a.Model, throughText, model: true);
            // The whole list beside the model, for the lossless threads: every table, row and field, before and after.
            File.WriteAllLines(Path.Combine(folder, "model table differences.txt"), lostByText.Count > 0 ? lostByText : ["none"]);
            return lostByText.Count == 0 ? $"{a.Model.Count} tables, {a.Model.Sum(t => t.Value.Rows.Count):N0} rows, all the same"
                : $"{lostByText.Count} difference(s) the text file does not carry, put in through the tables next: " + string.Join(" | ", lostByText.Take(10));
        });
        if (throughText is not null)
            ctx.Step(title + "every model table is the same after the round trip, row by row and field by field", () =>
            {
                if (lostByText.Count == 0) return "the text file carried every table";
                var carried = ProgramCarry.Measure(program, a.Model, throughText);
                FieldContext.Expect(carried is not null, $"{lostByText.Count} difference(s), and no row to put back was found: " + string.Join(" | ", lostByText.Take(25)));
                mine.Edit(m => m.Carried = carried);
                var again = EngineRun.Start(mine, analyse: true, kinds: kinds, keepOpen: false);
                FieldContext.Expect(again["ok"]?.GetValue<bool>() == true, "the run with the carried rows did not start: " + again["error"]);
                var until = DateTime.UtcNow.AddMinutes(60);
                while (EngineRun.Status(false)["done"]?.GetValue<bool>() != true && DateTime.UtcNow < until) Thread.Sleep(2000);
                var st = EngineRun.Status(true);
                FieldContext.Expect(string.IsNullOrEmpty(st["error"]?.GetValue<string>()), "the run with the carried rows stopped: " + st["error"]);
                if (st["pack"] is JsonObject p2) carriedPack = p2;
                var file = st["analysed_file"]?.GetValue<string>() ?? "";
                var b = Packs.PackCopy.Read(program, file, l => ModelTables(l, a.Model.Keys));
                FieldContext.Expect(b.Value is not null, "the Engine's model could not be read from a copy: " + b.Said);
                var lost = Compare(a.Model, b.Value!, model: true);
                File.WriteAllLines(Path.Combine(folder, "model table differences after the carry step.txt"), lost.Count > 0 ? lost : ["none"]);
                // What the program changes itself on every import, its own tables' as much as the text file's: the carry put
                // each of these rows back through the program's tables and the difference stayed (Ehab's SAP2000 24 field
                // test, issue #802, 2026-12-15: the same 1/10/14/13 differences before and after the carry on four CSI
                // examples). Named by version as the program's own change, never passed as the same; anything else fails.
                var (own, rest) = ProgramOwnImport(program, lost, a.Model.Any(t => t.Key.StartsWith("Auto Wave 1 ", StringComparison.OrdinalIgnoreCase) && t.Value.Rows.Count > 0));
                var version = FieldTest.IsLive(ctx.Link) ? ProgramVersionHere(program, ctx.Link) : "";
                var ownWords = own.Count == 0 ? "" : $"{program.Name}{(version.Length > 0 ? " " + version : "")} changes {own.Count} itself on any import, its own tables' as well as the text file's (each row was put back through its tables and came back changed): " + string.Join(" | ", own.Take(25));
                FieldContext.Expect(rest.Count == 0, $"{rest.Count} difference(s) after putting back {carried!.Count} row(s) of {carried.Rows.Count} table(s): " + string.Join(" | ", rest.Take(25)) + (ownWords.Length > 0 ? ". Also: " + ownWords : ""));
                if (own.Count > 0) throw new FieldSkipException(ownWords);
                return $"{a.Model.Count} tables, {a.Model.Sum(t => t.Value.Rows.Count):N0} rows, all the same; {carried!.Count} row(s) of {carried.Rows.Count} table(s) the text file does not carry went in through the tables";
            });
        ctx.Step(title + "the Engine's analysis and design results match the program's own run of your model", () =>
        {
            // The run with the carried rows is the one every later run makes, so its results are compared. When it brought
            // back none of the program's result tables and the first run did, the first run's are compared and the loss is
            // a failure of its own: SAP2000 24 held no result table after each run with the carried rows (its results
            // check: "0 result and design tables with data"), while the first run of the same four Verification models
            // read Base Reactions, Joint Displacements and the frame forces; the report said only "no result table to
            // compare" (Ehab's SAP2000 24 field test, issue #802, 2026-12-15).
            var (fromPack, carriedLost) = ResultsToCompare(a.Results.Keys, a.Names, pack, carriedPack);
            // The pack names its tables by the program's table name, this run's own by its key: matched by either.
            var b = MatchResults(a.Results.Keys, a.Names, fromPack);
            // No result table of the program's own run of the model: there was never anything to compare the Engine's with,
            // which is no difference (Ehab's SAP2000 24 field test, issue #802, 2026-12-15: four Verification models each
            // failed "no result table to compare"). What the program listed is named, so the next report shows whether it
            // marked every result table empty.
            if (a.Results.Count == 0)
                throw new FieldSkipException(NoResultsWhy(program, a.Listed, fromPack.Keys));
            var shared = a.Results.Keys.Where(b.ContainsKey).ToList();
            FieldContext.Expect(shared.Count > 0, $"no result table to compare: the program's run gave {string.Join(", ", a.Results.Keys.Take(10).Select(k => a.Names.TryGetValue(k, out var n) && !n.Equals(k, StringComparison.OrdinalIgnoreCase) ? $"{k} ({n})" : k))}; the Engine's {string.Join(", ", fromPack.Keys.Take(10))}");
            var missing = a.Results.Keys.Where(k => !b.ContainsKey(k) && a.Results[k].Rows.Count > 0).ToList();
            var off = Compare(a.Results.Where(t => shared.Contains(t.Key)).ToDictionary(t => t.Key, t => t.Value), b, model: false);
            File.WriteAllLines(Path.Combine(folder, "result differences.txt"), (off.Count > 0 ? off : ["none"]).Concat(missing.Select(m => m + ": not brought back by the Engine")));
            FieldContext.Expect(missing.Count == 0, "the Engine brought back none of: " + string.Join(", ", missing.Take(20)));
            FieldContext.Expect(off.Count == 0, $"{off.Count} difference(s): " + string.Join(" | ", off.Take(25)));
            FieldContext.Expect(carriedLost is null, carriedLost!);
            return $"{shared.Count} result and design tables, {shared.Sum(k => a.Results[k].Rows.Count):N0} rows, all the same";
        });
    }

    /// <summary>
    /// The Engine's result tables to compare with the program's own run: those of the run with the carried rows, or the
    /// first run's when that one brought back none of the program's result tables and the first run did, with the loss
    /// named (null when there was none).
    /// </summary>
    internal static (Dictionary<string, TableData> Tables, string? CarriedLost) ResultsToCompare(IEnumerable<string> keys, IReadOnlyDictionary<string, string> names, JsonObject first, JsonObject? carried)
    {
        var wanted = keys.ToList();
        var fromFirst = FromPack(first);
        if (carried is null) return (fromFirst, null);
        var fromCarried = FromPack(carried);
        var inCarried = MatchResults(wanted, names, fromCarried).Keys.Count(k => wanted.Contains(k, StringComparer.OrdinalIgnoreCase));
        var firstMatched = MatchResults(wanted, names, fromFirst).Keys.Where(k => wanted.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList();
        if (inCarried > 0 || firstMatched.Count == 0) return (fromCarried, null);
        return (fromFirst, $"the run with the carried rows brought back no result table, where the first run brought {firstMatched.Count} ({string.Join(", ", firstMatched.Take(8))}): "
            + $"the program held none after it; that run's tables are {string.Join(", ", fromCarried.Keys.Take(10))}");
    }

    /// <summary>The model as text for CSI ProMax: ETABS's own export of it (File > Export > ETABS .e2k, through the
    /// API), or the .$2k SAP2000 keeps beside it, or else SAP2000's own tables of it written as a .s2k.</summary>
    internal static string TextFor(CsiProgram program, ICsiLink link, string copy, string folder)
    {
        if (TwinOf(program, copy) is { } twin) return twin;
        if (program.Key == CsiProgram.Sap2000.Key)
        {
            // No .$2k beside it: the model as SAP2000's own tables give it, every importable table, as its .s2k would be.
            var s2k = Path.Combine(folder, Path.GetFileNameWithoutExtension(copy) + " tables.s2k");
            File.WriteAllText(s2k, Sap2000.SapTablesText.Read(link));
            return s2k;
        }
        var target = Path.Combine(folder, Path.GetFileNameWithoutExtension(copy) + ".e2k");
        var kinds = AppDomain.CurrentDomain.GetAssemblies().Where(x => !x.IsDynamic).Select(x => { try { return x.GetType("ETABSv1.eFileTypeIO") ?? x.GetType("CSiAPIv1.eFileTypeIO"); } catch (Exception) { return null; } }).FirstOrDefault(t => t is not null)
            ?? throw (OlderProgram.IsOlder(link)
                // ETABS 20.0.0 (API 1.19) has no eFileTypeIO, so no File > Export through its API (the colleague's
                // 2026-12-05 run, four .edb samples): named as what that version cannot do, not failed (Ahmed: older
                // versions go through the text file, and what they cannot take is named).
                ? (Exception)new FieldSkipException(OlderProgram.Why(link, $"{program.Name}'s API file export of the model as text (eFileTypeIO, File.ExportFile)"))
                : new FieldCheckException($"{program.Name}'s API has no file export here (no eFileTypeIO), so the model cannot be given to CSI ProMax as text"));
        var said = link.Raw("export the model as an .e2k", m => (object)Convert.ToInt32(m.File.ExportFile(target, Enum.Parse(kinds, "TextFile"))));
        FieldContext.Expect(Convert.ToInt32(said) == 0 && File.Exists(target), $"{program.Name} did not export the model as text (it answered {said})");
        FieldContext.Expect(MeshedDelta.WholeText(File.ReadAllText(target)), $"{program.Name} stopped before the end of the text it exported");
        return target;
    }

    /// <summary>
    /// What the program's own analysis log (the .LOG beside the model it analysed as it is) says when it found the
    /// structure unstable; null when it did not, or there is no log. SAP2000 24 analysed two Verification models (AISC
    /// LRFD-93 SFD Ex002, a column pinned at both ends; TS 500-2000(R2018) CFD Ex001, a beam on two pins) and wrote "THE
    /// STRUCTURE IS UNSTABLE OR ILL-CONDITIONED !!" for the free twist the check names (the colleague's 2026-12-05 run): the
    /// check agrees with the program there, which is not an error the program does not have.
    /// </summary>
    internal static string? ProgramSaysUnstable(string folder)
    {
        try
        {
            if (!Directory.Exists(folder)) return null;
            foreach (var log in Directory.EnumerateFiles(folder, "*.LOG").Concat(Directory.EnumerateFiles(folder, "*.log")).Distinct(StringComparer.OrdinalIgnoreCase))
                foreach (var line in File.ReadLines(log))
                    if (line.Contains("UNSTABLE OR ILL-CONDITIONED", StringComparison.OrdinalIgnoreCase))
                        return $"its log {Path.GetFileName(log)} says \"{line.Trim()}\"";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return null;
    }

    public sealed record Snapshot(Dictionary<string, TableData> Model, Dictionary<string, TableData> Results)
    {
        /// <summary>Each table's name by its key, as the program listed them after its run.</summary>
        public IReadOnlyDictionary<string, string> Names { get; init; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>The program's table list after its run.</summary>
        public IReadOnlyList<TableName> Listed { get; init; } = [];
    }

    /// <summary>
    /// The Engine's result tables under the program's own keys: by the key, else by the table's name (the pack keys its
    /// tables by name, Pack.Build), else by either with case, spaces and marks aside (ResultTools.Norm).
    /// </summary>
    internal static Dictionary<string, TableData> MatchResults(IEnumerable<string> keys, IReadOnlyDictionary<string, string> names, Dictionary<string, TableData> b)
    {
        var byNorm = new Dictionary<string, TableData>(StringComparer.Ordinal);
        foreach (var (k, t) in b) byNorm.TryAdd(ResultTools.Norm(k), t);
        var matched = new Dictionary<string, TableData>(StringComparer.OrdinalIgnoreCase);
        foreach (var key in keys)
        {
            var name = names.TryGetValue(key, out var n) ? n : key;
            if (b.TryGetValue(key, out var t) || b.TryGetValue(name, out t) || byNorm.TryGetValue(ResultTools.Norm(key), out t) || byNorm.TryGetValue(ResultTools.Norm(name), out t))
                matched[key] = t;
        }
        return matched;
    }

    /// <summary>Why there was no result to compare: the program's own run of the model gave no result table with data.</summary>
    internal static string NoResultsWhy(CsiProgram program, IReadOnlyList<TableName> listed, IEnumerable<string> engine)
    {
        var results = listed.Where(t => t.Import == 0 || t.Import < 0 && IsResult(t.Key)).ToList();
        var marked = results.Count == 0 ? $"it lists no result table at all ({listed.Count} tables listed)"
            : results.All(t => t.Empty) ? $"it marks all {results.Count} result tables it lists empty"
            : $"{results.Count(t => !t.Empty)} of the {results.Count} result tables it lists have data, and none gave a row";
        var mine = engine.ToList();
        return $"{program.Name} lists no table with data in this model after its own analysis and design of it as it is: {marked}, so there is no result of its own to compare the Engine's with"
            + (mine.Count > 0 ? $" (the Engine brought back {mine.Count}: {string.Join(", ", mine.Take(6))})" : "")
            + "; the list is in 'tables listed after the program's run.txt'";
    }

    /// <summary>The file each part and table read of the program's own run is noted in as it starts (null: none).</summary>
    [ThreadStatic] private static string? Progress;

    private static void Mark(string what)
    {
        if (Progress is not { } file) return;
        try { File.AppendAllText(file, $"{DateTime.Now:HH:mm:ss} {what}{Environment.NewLine}"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* the note is only a help */ }
    }

    /// <summary>Every model table (the ones the program can import), as the program gives it.</summary>
    /// <param name="link">The program with the model open.</param>
    /// <param name="also">Tables to read whatever the list says of them: SAP2000 24 lists "Auto Wave 3 - Wave Characteristics - General" and
    /// "Area Section Property - Time Dependent" as not importable, or empty, once a model is analysed, so three examples were said to have lost
    /// tables that SAP2000's own export of the same files still held (Ehab's field test, issue #802, 2026-12-21).</param>
    public static Dictionary<string, TableData> ModelTables(ICsiLink link, IEnumerable<string>? also = null)
    {
        var wanted = (also ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var all = new Dictionary<string, TableData>(StringComparer.OrdinalIgnoreCase);
        // One read session: the tables are listed once and the display selection is set once, where each table read
        // alone asked for the patterns, the model file and the selection again (the 0.4.70 full test sat 24 minutes in
        // this step on a 25 KB Verification model). Tables the program lists as empty have no rows to compare.
        using var session = PackSession.Start(link);
        // Except the design preferences: ETABS 23.2 lists those of every code not in use as empty and still gives each a
        // row, which the model holds and the round trip must bring back too (0.4.73).
        foreach (var t in link.Tables().Where(t => wanted.Contains(t.Key) || (!t.Empty || t.Name.Contains("Preferences", StringComparison.OrdinalIgnoreCase)) && (t.Import > 0 || t.Import < 0 && !IsResult(t.Key))))
            try { Mark("  model table " + t.Key); var d = link.ReadTable(t.Key, null, null); if (d.Rows.Count > 0) all[t.Key] = d; }
            catch (Exception ex) when (ex is EtabsException or InvalidOperationException) { }
        return all;
    }

    /// <summary>The result and design tables (those the program cannot import), for every case and combination.</summary>
    public static Dictionary<string, TableData> ResultTables(ICsiLink link, IReadOnlyCollection<string>? only)
    {
        var all = new Dictionary<string, TableData>(StringComparer.OrdinalIgnoreCase);
        using var session = PackSession.Start(link);
        var cases = link.LoadCases(); var combos = link.Combos();
        foreach (var t in link.Tables().Where(t => !t.Empty && (t.Import == 0 || t.Import < 0 && IsResult(t.Key)) && (only is null || only.Contains(t.Key))))
            try { Mark("  result table " + t.Key); var d = link.ReadTable(t.Key, cases, combos); if (d.Rows.Count > 0) all[t.Key] = d; }
            catch (Exception ex) when (ex is EtabsException or InvalidOperationException) { }
        return all;
    }

    // A definitions table is the model's even when its name has a result word: SAFE 20.1's "Frame Section Property
    // Definitions - Summary" was read as a result table, and the run's pack, listing only the sections in use, made 99
    // steel sections look gone (safe-PT-SL, Ehab 2026-12-13, gap F12).
    internal static bool IsResult(string key) => !key.Contains("Definitions", StringComparison.OrdinalIgnoreCase)
        && new[] { "Results", "Reactions", "Displacement", "Forces", "Drift", "Modal", "Design", "Summary", "Stresses", "Strains", "Accelerations", "Velocities" }
        .Any(w => key.Contains(w, StringComparison.OrdinalIgnoreCase));

    public static Dictionary<string, TableData> FromPack(JsonObject pack)
    {
        var all = new Dictionary<string, TableData>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, t) in pack["tables"] as JsonObject ?? [])
        {
            if (t?["fields"] is not JsonArray f || t["rows"] is not JsonArray rows) continue;
            all[key] = new TableData(f.Select(x => x?.ToString() ?? "").ToList(), rows.OfType<JsonArray>().Select(r => r.Select(v => v?.ToString() ?? "").ToArray()).ToList());
        }
        return all;
    }

    /// <summary>Fields that name an object for the program's own bookkeeping, not the model: left out of the comparison.</summary>
    // CaseStatus is the program's own run state ("Not Run" before its run, "Finished" after), not model data: SAP2000 24
    // gives it in Load Case Definitions (the colleague's 2026-12-05 run, every sample "row ...|Not Run| is gone").
    // CurrUnits is the units the program shows when its tables are read (Program Control), not the model's: SAFE 20.1
    // gave the same model as "lb, in, F" and, read from the Engine's copy, "kip, in, F" (safe-PT-SL, Ehab 2026-12-13).
    private static readonly HashSet<string> NotCompared = new(StringComparer.OrdinalIgnoreCase) { "GUID", "ObjGUID", "CaseStatus", "CurrUnits" };

    /// <summary>
    /// The differences between two sets of tables: a table only one has, and rows matched by their text fields (story,
    /// label, case, ...; in order within each such key), then field by field, numbers within a small tolerance.
    /// </summary>
    public static List<string> Compare(Dictionary<string, TableData> a, Dictionary<string, TableData> b, bool model)
    {
        var out_ = new List<string>();
        if (model) { var auto = AutoPoints(a).Concat(AutoPoints(b)).ToHashSet(StringComparer.OrdinalIgnoreCase); a = WithoutAuto(a, auto); b = WithoutAuto(b, auto); a = SetsAsItems(a); b = SetsAsItems(b); }
        foreach (var (key, ta) in a)
        {
            if (!model && OnlyTheRun(key)) continue;
            if (model && WorkedOutByProgram(key)) continue;
            if (!b.TryGetValue(key, out var tb)) { out_.Add($"{key}: the table is gone ({ta.Rows.Count} rows)"); continue; }
            // An object's unique name and its points' are the program's numbering, given again on each open
            // (AISC-360-10 Ex003: C1 is 1, not 2), where its story and label name it: those are compared, not the number.
            var named = model && IndexOf(ta.Fields, "Story") >= 0 && LabelField(ta.Fields) >= 0;
            var fields = ta.Fields.Where(f => !NotCompared.Contains(f) && !(named && f.StartsWith("Unique", StringComparison.OrdinalIgnoreCase))).ToList();
            var missingFields = fields.Where(f => !tb.Fields.Contains(f, StringComparer.OrdinalIgnoreCase)).ToList();
            if (missingFields.Count > 0) out_.Add($"{key}: field(s) gone: {string.Join(", ", missingFields)}");
            var common = fields.Except(missingFields).ToList();
            int[] ia = common.Select(f => IndexOf(ta.Fields, f)).ToArray(), ib = common.Select(f => IndexOf(tb.Fields, f)).ToArray();
            string KeyOf(string[] r, int[] idx) => string.Join("|", idx.Select(i => i < r.Length ? r[i] : "").Where(v => !IsNumber(v)));
            // Names are matched as the programs match them, case aside: SAP2000 24 gives its own group "ALL" and joint
            // pattern "DEFAULT" back as "All" and "Default" after it opens a .s2k that names them "ALL" and "DEFAULT"
            // (the colleague's 2026-12-05 run: "row ALL is gone | row All was added"), and a value is compared case aside too.
            var groupsB = tb.Rows.GroupBy(r => KeyOf(r, ib), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
            var scale = common.Select((_, k) => ta.Rows.Select(r => Num(r, ia[k])).Where(v => !double.IsNaN(v)).Select(Math.Abs).DefaultIfEmpty(0).Max()).ToArray();
            foreach (var g in ta.Rows.GroupBy(r => KeyOf(r, ia), StringComparer.OrdinalIgnoreCase))
            {
                if (!groupsB.TryGetValue(g.Key, out var rowsB)) { out_.Add($"{key}: row {Show(g.Key)} is gone"); continue; }
                var rowsA = g.ToList();
                if (rowsA.Count != rowsB.Count) out_.Add($"{key}: row {Show(g.Key)} has {rowsB.Count} line(s), not {rowsA.Count}");
                for (var n = 0; n < Math.Min(rowsA.Count, rowsB.Count); n++)
                {
                    // A mode shape's sign is the solver's choice: a mode's results are the same at either sign.
                    var modal = !model && IsModal(common, rowsA[n], ia);
                    for (var k = 0; k < common.Count; k++)
                    {
                        var va = ia[k] < rowsA[n].Length ? rowsA[n][ia[k]] : ""; var vb = ib[k] < rowsB[n].Length ? rowsB[n][ib[k]] : "";
                        if (modal) { va = va.TrimStart('-'); vb = vb.TrimStart('-'); }
                        // At the other sign a mode's largest and smallest values change places (SAFE 20.1, the colleague's
                        // 2026-12-05 run: "FMax is '10.75', not '64.69'" with "FMin is '64.69', not '10.75'").
                        if (modal && !Same(va, vb, scale[k], model) && Partner(common, k) is { } p && p >= 0)
                        {
                            var pb = ib[p] < rowsB[n].Length ? rowsB[n][ib[p]].TrimStart('-') : "";
                            if (Same(va, pb, scale[k], model)) continue;
                        }
                        if (!Same(va, vb, scale[k], model)) out_.Add($"{key}: {Show(g.Key)} {common[k]} is '{vb}', not '{va}'");
                    }
                }
                groupsB.Remove(g.Key);
            }
            // The design's own combinations (DCon1, DALM1...) are made by the Engine's design run: their result rows are no loss.
            foreach (var extra in groupsB.Keys.Where(k => model ? !MadeByTheProgram(key, k) : !DesignCombination(k.Split('|')[0])).Take(5)) out_.Add($"{key}: row {Show(extra)} was added");
        }
        if (model) foreach (var key in b.Keys.Where(k => !a.ContainsKey(k) && !DesignOnly(k))) out_.Add($"{key}: a table the original does not have ({b[key].Rows.Count} rows)");
        return out_;
    }

    /// <summary>The field that pairs with a ...Max field (its ...Min), or a ...Min field's ...Max; -1 when none.</summary>
    internal static int Partner(IReadOnlyList<string> fields, int k)
    {
        var f = fields[k];
        string? other = f.EndsWith("Max", StringComparison.OrdinalIgnoreCase) ? f[..^3] + "Min"
            : f.EndsWith("Min", StringComparison.OrdinalIgnoreCase) ? f[..^3] + "Max" : null;
        if (other is null) return -1;
        for (var i = 0; i < fields.Count; i++) if (fields[i].Equals(other, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    /// <summary>The points ETABS makes itself (a rigid diaphragm's centre point, "Is Auto Point" Yes), as story|label:
    /// it numbers and places them again each time it opens the model, and the text file has no line for them (saved-4).</summary>
    internal static IEnumerable<string> AutoPoints(Dictionary<string, TableData> tables)
    {
        foreach (var t in tables.Values)
        {
            int auto = AutoField(t.Fields), story = IndexOf(t.Fields, "Story"), label = LabelField(t.Fields);
            if (auto < 0 || story < 0 || label < 0) continue;
            foreach (var r in t.Rows) if (auto < r.Length && Yes(r[auto]) && story < r.Length && label < r.Length) yield return r[story] + "|" + r[label];
        }
    }

    private static int AutoField(IReadOnlyList<string> fields)
    {
        for (var i = 0; i < fields.Count; i++) if (fields[i].Replace(" ", "").Equals("IsAutoPoint", StringComparison.OrdinalIgnoreCase) || fields[i].Equals("IsAuto", StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    private static int LabelField(IReadOnlyList<string> fields) => IndexOf(fields, "Label") is >= 0 and var l ? l : IndexOf(fields, "PointBay");
    private static bool Yes(string v) => v.Trim().Equals("Yes", StringComparison.OrdinalIgnoreCase) || v.Trim() == "1" || v.Trim().Equals("True", StringComparison.OrdinalIgnoreCase);

    /// <summary>The tables with the program's own points left out: rows marked auto, and rows of point tables (story and
    /// label) that name one.</summary>
    internal static Dictionary<string, TableData> WithoutAuto(Dictionary<string, TableData> tables, HashSet<string> auto)
    {
        if (auto.Count == 0) return tables;
        var result = new Dictionary<string, TableData>(tables.Comparer);
        foreach (var (key, t) in tables)
        {
            int flag = AutoField(t.Fields), story = IndexOf(t.Fields, "Story"), label = LabelField(t.Fields);
            if (flag < 0 && (story < 0 || label < 0)) { result[key] = t; continue; }
            result[key] = new TableData(t.Fields, t.Rows.Where(r => !(flag >= 0 && flag < r.Length && Yes(r[flag])) && !(story >= 0 && label >= 0 && story < r.Length && label < r.Length && auto.Contains(r[story] + "|" + r[label]))).ToList());
        }
        return result;
    }

    /// <summary>
    /// A named set table (Database Table Named Set Definitions: a set's tables, patterns, cases and combinations listed
    /// down its rows) as one row for each item a set holds in each column: the program packs the lists into rows its own
    /// way each time, and its internal items ("~LLRF") it cannot read back (HK CP-2013 Ex002, 0.4.73).
    /// </summary>
    internal static Dictionary<string, TableData> SetsAsItems(Dictionary<string, TableData> tables)
    {
        var key = tables.Keys.FirstOrDefault(k => k.Contains("Named Set Definitions", StringComparison.OrdinalIgnoreCase));
        if (key is null) return tables;
        var t = tables[key];
        var rows = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var name = "";
        foreach (var r in t.Rows)
        {
            if (r.Length > 0 && r[0].Trim().Length > 0) name = r[0].Trim();
            for (var i = 1; i < Math.Min(r.Length, t.Fields.Count); i++)
                if (r[i].Trim() is { Length: > 0 } v && !v.StartsWith('~')) rows.Add(name + "\u0001" + t.Fields[i] + "\u0001" + v);
        }
        var copy = new Dictionary<string, TableData>(tables, tables.Comparer)
        {
            [key] = new TableData(["Name", "Field", "Item"], rows.Select(x => x.Split('\u0001')).ToList()),
        };
        return copy;
    }

    /// <summary>
    /// The differences after the carry step that are SAP2000's own work on any import (each with why), and the rest. Only
    /// what Ehab's SAP2000 24 field test shows (issue #802, 2026-12-15, four CSI examples, the same before and after the
    /// carry step put the rows back through SAP2000's own tables):
    /// <list type="bullet">
    /// <item>a material with no Grade is given SAP2000's default one ("4000Psi|Concrete||..." came back "...|f'c 4000 psi|...",
    /// C30/37 too, and A36 steel as "Grade 50");</item>
    /// <item>a tendon material with no Grade is dropped (A416Gr270 in three of the four, used by nothing);</item>
    /// <item>a frame section's library file is pointed to SAP2000's own install folder (C:\Temp\...\sections8.pro);</item>
    /// <item>a section's time-dependent AutoValSize of 0 is worked out (0.25, 0.16218);</item>
    /// <item>a design type's AutoGen Yes is turned off where it has no limit state: SAP2000 24's own import log says "No Limit
    /// State is defined in Design Type Concrete. The flag GenerateAutoCombos for this DesignType is reset to false" (the
    /// field test's one-change capture 37 of Auto Combination Option Data 01 - General).</item>
    /// </list>
    /// Without a wave load in the model (waves false), its wave characteristics are SAP2000's own default.
    /// A table gone whole, a preference's field filled and every other difference stay in the rest: no capture shows why.
    /// ETABS and SAFE: none (the rest is all).
    /// </summary>
    internal static (List<string> Own, List<string> Left) ProgramOwnImport(CsiProgram program, IReadOnlyList<string> lost, bool waves = true)
    {
        var own = new List<string>(); var rest = new List<string>();
        if (program.Key != CsiProgram.Sap2000.Key) { rest.AddRange(lost); return (own, rest); }
        const string Materials = "Material Properties 01 - General", Sections = "Frame Section Properties 01 - General",
            TimeDependent = "Frame Section Properties 13 - Time Dependent", AutoCombo = "Auto Combination Option Data 01 - General";
        static (string Table, string Row, bool Gone)? RowOf(string d)
        {
            var m = System.Text.RegularExpressions.Regex.Match(d, @"^(?<t>.+?): row (?<r>.*) (?<w>is gone|was added)$");
            return m.Success ? (m.Groups["t"].Value, m.Groups["r"].Value, m.Groups["w"].Value == "is gone") : null;
        }
        static string[] Parts(string row) => row.Split('|');
        var used = new HashSet<int>();
        for (var i = 0; i < lost.Count; i++)
        {
            if (used.Contains(i) || RowOf(lost[i]) is not { Gone: true } g) continue;
            var gp = Parts(g.Row);
            // Its partner: the row of the same name in the same table that was added.
            int partner = -1;
            for (var j = 0; j < lost.Count && partner < 0; j++)
                if (j != i && !used.Contains(j) && RowOf(lost[j]) is { Gone: false } a && a.Table == g.Table && Parts(a.Row)[0].Equals(gp[0], StringComparison.OrdinalIgnoreCase)) partner = j;
            var ap = partner >= 0 ? Parts(RowOf(lost[partner])!.Value.Row) : null;
            string? why = null;
            if (g.Table == Materials && gp.Length > 2 && gp[2].Length == 0)
            {
                if (ap is { Length: > 2 } && ap.Length == gp.Length && ap[2].Length > 0 && Enumerable.Range(0, gp.Length).All(k => k == 2 || gp[k] == ap[k]))
                    why = $"material {gp[0]} has no Grade, and SAP2000 gives it its own default '{ap[2]}'";
                else if (ap is null && gp.Length > 1 && gp[1].Equals("Tendon", StringComparison.OrdinalIgnoreCase))
                    why = $"tendon material {gp[0]} has no Grade, and SAP2000 drops it";
            }
            else if (g.Table == Sections && ap is not null && g.Row.Contains(".pro", StringComparison.OrdinalIgnoreCase)
                     && RowOf(lost[partner])!.Value.Row.Contains(@"\Computers and Structures\SAP2000", StringComparison.OrdinalIgnoreCase))
                why = $"section {gp[0]}'s library file is pointed to SAP2000's own install folder";
            else if (g.Table == AutoCombo && ap is { Length: 2 } && gp.Length == 2 && gp[1].Equals("Yes", StringComparison.OrdinalIgnoreCase) && ap[1].Equals("No", StringComparison.OrdinalIgnoreCase))
                why = $"design type {gp[0]}'s AutoGen is reset to No (SAP2000's import: no limit state is defined for it)";
            // A preference left blank by the version that saved the model: SAP2000 24 fills in its own default (Example 1-029a's ACI 318-08).
            else if (g.Table.StartsWith("Preferences - ", StringComparison.OrdinalIgnoreCase) && ap is not null && ap.Length == gp.Length
                     && Enumerable.Range(0, gp.Length).All(k => gp[k] == ap[k] || gp[k].Length == 0) && Enumerable.Range(0, gp.Length).Where(k => gp[k] != ap[k]).Select(k => ap[k]).ToList() is { Count: > 0 } filled)
                why = $"a preference with no value gets SAP2000's own default ({string.Join(", ", filled)})";
            if (why is null) continue;
            used.Add(i); if (partner >= 0) used.Add(partner);
            own.Add($"{g.Table}: {why}");
        }
        for (var i = 0; i < lost.Count; i++)
        {
            if (used.Contains(i)) continue;
            var m = System.Text.RegularExpressions.Regex.Match(lost[i], @"^" + System.Text.RegularExpressions.Regex.Escape(TimeDependent) + @": (?<k>.+) AutoValSize is '(?<v>[^']*)', not '0'$");
            if (m.Success) { own.Add($"{TimeDependent}: {m.Groups["k"].Value}: AutoValSize 0 is worked out by SAP2000 ({m.Groups["v"].Value})"); continue; }
            // The wave every SAP2000 model comes with, in a model with no wave load (TS 500 CFD Ex001: depth 45 and height 18 came back 1800 and
            // 720, again after the row was put back): SAP2000 24 makes its own default again, and no load reads it.
            if (!waves && lost[i].StartsWith("Auto Wave 3 - ", StringComparison.OrdinalIgnoreCase)) { own.Add(lost[i] + " (SAP2000's own default wave made again; no load pattern of the model is a wave load)"); continue; }
            rest.Add(lost[i]);
        }
        return (own, rest);
    }

    /// <summary>A result table that holds the run itself, not the model's results (Analysis Messages: the time of each
    /// message), so two runs of the same model never match.</summary>
    /// <summary>
    /// A model table the program works out itself from the tendons and their loads, not one the engineer enters: SAFE's
    /// "Tendon - Total Elongation" (force and elongation at the jacking end) and "Tendon Discretized Points". SAFE 20.1
    /// gave ForceJ 0 for the engineer's own saved model and 57834 (the value SAFE's own export of that model has) for the
    /// Engine's (tester's SAFE-only field test, 0.4.76, 2026-11-28). The tendons, their jacking and losses are compared.
    /// </summary>
    internal static bool WorkedOutByProgram(string table)
    {
        var n = string.Join(" ", table.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return n.Equals("Tendon - Total Elongation", StringComparison.OrdinalIgnoreCase) || n.Equals("Tendon Discretized Points", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool OnlyTheRun(string table) => table.Equals("Analysis Messages", StringComparison.OrdinalIgnoreCase);

    /// <summary>A row of a modal case (ETABS: StepType "Mode"; SAP2000/SAFE: a modal case type).</summary>
    internal static bool IsModal(IReadOnlyList<string> fields, string[] row, int[] at)
    {
        for (var k = 0; k < fields.Count; k++)
        {
            var v = at[k] >= 0 && at[k] < row.Length ? row[at[k]] : "";
            if (fields[k].Equals("StepType", StringComparison.OrdinalIgnoreCase) && v.Equals("Mode", StringComparison.OrdinalIgnoreCase)) return true;
            if (fields[k].Equals("CaseType", StringComparison.OrdinalIgnoreCase) && v.Contains("Modal", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    /// <summary>A row the program adds itself when it runs, so the round trip's run adds it too and it is no loss: its
    /// own internal items ("~LLRF", "~Default"), and the design combinations it builds on each design run (DConS1,
    /// DStlS1, DWal1, ...) in the combination definitions.</summary>
    internal static bool MadeByTheProgram(string table, string rowKey)
    {
        var name = rowKey.Split('|')[0].Trim();
        if (name.StartsWith('~')) return true;
        // ETABS's own default tendon material, added with the tendon tables above.
        if (name.Equals("A416Gr270", StringComparison.OrdinalIgnoreCase) && table.StartsWith("Material Properties", StringComparison.OrdinalIgnoreCase)) return true;
        return table.Contains("Combination Definitions", StringComparison.OrdinalIgnoreCase) && DesignCombination(name);
    }

    /// <summary>A combination the program's design makes itself (DCon1, DStlS2, DALM1: SAP2000 24's aluminium, the colleague's 2026-12-05 run).</summary>
    internal static bool DesignCombination(string name) =>
        System.Text.RegularExpressions.Regex.IsMatch(name.Trim(), @"^D(Con|Stl|Wal|Cmp|Alum|Alm|Cold|Slb)[A-Za-z]*\d+$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>A table the design run writes (design overwrites and design combination data the program fills in
    /// when it designs): the original model, read before its own design run, does not have it yet.</summary>
    internal static bool DesignOnly(string table) =>
        table.Contains("Overwrites", StringComparison.OrdinalIgnoreCase) || table.Contains("Design Load Combination Data", StringComparison.OrdinalIgnoreCase)
        || ProgramDefaultTables.Contains(table);

    /// <summary>Tables ETABS 23.2 fills with its own defaults when it opens a text file in a new window (HK CP-2013 Ex002:
    /// tendon material A416Gr270 and its tendon section, a rebar ratio for creep), not anything in the file.</summary>
    private static readonly HashSet<string> ProgramDefaultTables = new(StringComparer.OrdinalIgnoreCase)
        { "Material Properties - Tendon Data", "Tendon Section Properties", "Frame Assignments - Rebar Ratio For Creep Analysis" };

    private static string Show(string key) => key.Length == 0 ? "(the only row)" : key.Length > 120 ? key[..120] + "..." : key;

    private static int IndexOf(IReadOnlyList<string> fields, string f)
    {
        for (var i = 0; i < fields.Count; i++) if (string.Equals(fields[i], f, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    private static bool IsNumber(string v) => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out _);
    private static double Num(string[] r, int i) => i >= 0 && i < r.Length && double.TryParse(r[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : double.NaN;

    /// <summary>Text the same (case and outer spaces aside), numbers within 1e-4 of each other relatively, or of the
    /// column's largest value for a value near zero (results: 1e-3).</summary>
    public static bool Same(string a, string b, double scale, bool model)
    {
        if (string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase)) return true;
        if (!double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) || !double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out var y)) return false;
        var rel = model ? 1e-4 : 1e-3;
        return Math.Abs(x - y) <= rel * Math.Max(Math.Max(Math.Abs(x), Math.Abs(y)), 1e-3 * scale) + 1e-9;
    }

    private static string Failed(FieldContext ctx) => string.Join(" ", ctx.Steps.Where(s => !s.Ok && !s.Skipped).Select(s => s.Name + ": " + s.Detail));

    private static string Safe(string name) => new(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c).ToArray());
}
