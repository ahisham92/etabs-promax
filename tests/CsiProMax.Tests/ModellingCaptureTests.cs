using System.Globalization;
using System.Text;
using CsiProMax;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.ProgramFiles;

/// <summary>
/// What the modelling field test brings back for CSI ProMax's own .EDB/.SDB/.FDB reader and writer (Ahmed 2026-12-04:
/// a SAFE modelling test a colleague with SAFE runs, "tests the modelling capabilities and grabs what you want"):
/// the one-change saves, the writer's copy opened in the program, the engineer's sample files and the versions on the PC.
/// A stand-in for SAFE's API keeps its tables, takes edits as SAFE does (a Poisson's ratio over 0.5 refused) and saves files.
/// </summary>
static class ModellingCaptureTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("modelling captures: the modelling-only test gathers what the file reader and writer need, and only that", () =>
        {
            var modelling = ReferenceData.Items.Where(i => i.Modelling).Select(i => i.Run).ToList();
            foreach (var (run, what) in new (Func<ReferenceData.Gather, string>, string)[]
                     {
                         (ProgramFileSamples.Gather, "the program's own file"), (ModellingCaptures.WriterCopy, "the writer's copy"),
                         (ModellingCaptures.FileEdits, "the one-change saves"), (ModellingCaptures.Samples, "the engineer's samples"),
                     })
                Check(modelling.Contains(run), what + " is not gathered by the modelling-only test");
            Check(ReferenceData.Items.Any(i => i.Name.StartsWith("SAFE's own .f2k of its examples", StringComparison.Ordinal) && i.Modelling), "SAFE's round trip is not in the modelling-only test");
            Check(!ReferenceData.Items.Any(i => i.Name.StartsWith("the program's own forms", StringComparison.Ordinal) && i.Modelling), "the forms' pictures are not modelling");
            Check(!ReferenceData.Items.Any(i => i.Name.StartsWith("the Verification examples", StringComparison.Ordinal) && i.Modelling), "the Verification examples are not modelling");
            // After the program's own file, which saves the scratch model the writer reads.
            var at = ReferenceData.Items.FindIndex(i => i.Run == ProgramFileSamples.Gather);
            Check(ReferenceData.Items.FindIndex(i => i.Run == ModellingCaptures.WriterCopy) > at && ReferenceData.Items.FindIndex(i => i.Run == ModellingCaptures.FileEdits) > at, "the writer's copy and the edits come before the scratch model is saved");
            Check(ReferenceData.Items.Single(i => i.Run == ModellingCaptures.FileEdits).For is null, "the one-change saves are made in every program (Ahmed 2026-12-05: no sample files from the colleague)");
            var test = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/FieldTest.cs"));
            Check(!test.Contains("o with { ReferenceData = false }"), "the modelling-only test still leaves out every needed thing");
        });

        yield return ("modelling captures: Help has one click per program, \"Run modelling field test for SAFE\", that starts the modelling-only test of that program (Ahmed 2026-12-04)", () =>
        {
            var window = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Panel/Host/MainWindow.cs"));
            Check(window.Contains("$\"Run _modelling field test for {program.Name}…\"", StringComparison.Ordinal), "no Help item named Run modelling field test for <program>");
            Check(window.Contains("Add(help, ModellingTestTitle(program), () => RunFieldTest(full: true, only: program, modelling: true));", StringComparison.Ordinal), "the Help item does not start the modelling test of that program");
            // One click for all the programs installed (Ahmed 2026-12-05), shown when there is more than one.
            Check(window.Contains("if (modellingPrograms.Count > 1) Add(help, ModellingAllTitle, () => RunFieldTest(full: true, modelling: true));", StringComparison.Ordinal)
                && window.Contains("ModellingAllTitle = \"Run modelling field test for _all programs…\";", StringComparison.Ordinal), "no one click for every program's modelling test");
            Check(window.Contains("StartFull(etabs.Link, \"the Help menu\", retest, only, modelling)", StringComparison.Ordinal), "the Help menu's start does not pass modelling on");
            Check(window.Contains("new[] { here }.Concat(installed)", StringComparison.Ordinal), "the program the window is in is not always offered");
            var runs = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Panel/Tools/SelfTestTools.cs"));
            Check(runs.Contains("Modelling = modelling", StringComparison.Ordinal), "StartFull does not start a modelling-only test");
        });

        yield return ("SAFE results check: Help starts it, with its script and every file it asks for inside the program (Ahmed 2026-12-30)", () =>
        {
            var root = SourceText.Root();
            var window = File.ReadAllText(Path.Combine(root, "src/CsiProMax.Assistant/Panel/Host/MainWindow.cs"));
            Check(window.Contains("if (modellingPrograms.Contains(CsiProMax.Assistant.Etabs.CsiProgram.Safe)) Add(help, SafeCheckTitle, RunSafeCheck);", StringComparison.Ordinal), "no Help item for SAFE's results check");
            var folder = Path.Combine(Path.GetTempPath(), "cpm-safe-check-" + Guid.NewGuid().ToString("N"));
            try
            {
                var script = SafeCheck.Write(folder);
                SafeCheck.Write(folder); // a later start writes over them
                foreach (var file in SafeCheck.Files)
                    Check(File.ReadAllBytes(Path.Combine(folder, file)).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(root, "scripts", file))), file + " is not the repository's");
                var text = File.ReadAllText(script);
                // Every zip the script opens is one of the files put beside it, so it downloads nothing for them.
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text, "\"(safe-[a-z-]+\\.zip)\""))
                    Check(SafeCheck.Files.Contains(m.Groups[1].Value), m.Groups[1].Value + " is not in the program");
                Check(text.Contains("\"" + Path.GetFileNameWithoutExtension(SafeCheck.Answer) + "\"", StringComparison.Ordinal), "the zip to send has another name in the script");
                Check(text.All(c => c < 128), "the script is not plain ASCII, which Windows PowerShell reads wrongly");
                using var models = System.IO.Compression.ZipFile.OpenRead(Path.Combine(folder, "safe-solved-models.zip"));
                Check(string.Join(",", models.Entries.Select(e => e.FullName).Order(StringComparer.Ordinal)) == "soil.FDB,thick.FDB,thin.FDB", "the three models are not in their zip");
                var start = SafeCheck.Command(script, "C:\\SAFE 20");
                Check(start.ArgumentList.Contains(script) && start.ArgumentList.Contains("-NoExit") && start.Environment["CPM_SAFE_FOLDER"] == "C:\\SAFE 20" && text.Contains("$env:CPM_SAFE_FOLDER", StringComparison.Ordinal), "the script is not told which SAFE");
            }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        });

        yield return ("modelling captures: fields that name something are never changed, and every value is used once", () =>
        {
            foreach (var f in new[] { "Name", "Material", "UniqueName", "UniquePtI", "PointBay", "Story", "GUID", "ID", "Label", "Joint", "LoadPat", "Notes", "Color" })
                Check(ModellingCaptures.NamesSomething(f) || f is "Material" or "LoadPat", f + " would be changed");
            foreach (var f in new[] { "X", "Thickness", "Poisson", "UnitWeight", "MaxSize", "SelfWtMult", "Ordinate" })
                Check(!ModellingCaptures.NamesSomething(f), f + " is taken for a name");
            var mark = new ModellingCaptures.Marks();
            var values = Enumerable.Range(0, 300).Select(i => mark.Next(i % 2 == 0 ? "1.5" : "3", i % 5 == 0)).ToList();
            Check(values.Distinct().Count() == values.Count, "a value is used twice");
            Check(values[1] == "702" && values[2] == "7.0003" && values[0] == "0.1101", "the values: " + string.Join(", ", values.Take(3)));
            Check(ModellingCaptures.Turned("Yes") == "No" && ModellingCaptures.Turned("false") == "True" && ModellingCaptures.Turned("Concrete") is null, "Yes/No turned over");
            Check(ModellingCaptures.NotEdited("Program Control") && ModellingCaptures.NotEdited("Options - Colors - Display") && !ModellingCaptures.NotEdited("Slab Property Definitions"), "tables left as they are");
        });

        yield return ("modelling captures: SAFE's scratch model saved after each one change, with the program's own export, then opened again", () =>
        {
            var root = Path.Combine(Path.GetTempPath(), "cpm-edits-" + Guid.NewGuid().ToString("N"));
            var work = Path.Combine(root, "work");
            Directory.CreateDirectory(work);
            var types = ProgramFileSamples.FileTypes;
            try
            {
                ProgramFileSamples.FileTypes = _ => [("TextFile", 1), ("DBTablesText", 2)];
                var api = new EditApi();
                var model = Path.Combine(work, "cpm-field-test-ab12.fdb");
                api.File.Save(model);
                api.Saved.Clear();
                var memory = new MemoryEtabs();
                memory.AddArea([(0, 0, 0), (4, 0, 0), (4, 4, 0), (0, 4, 0)], memory.AreaSections().FirstOrDefault() ?? "");
                var link = new SafeMemory(memory, api, CsiProgram.Safe) { Listed = api.Listed() };
                var g = new ReferenceData.Gather(CsiProgram.Safe, link, Path.Combine(work, ReferenceData.FolderName, "SAFE"), model);
                var line = ModellingCaptures.FileEdits(g);
                var edits = Path.Combine(work, "program-files", "SAFE-22.0.0", ModellingCaptures.EditsFolder);
                var folders = Directory.GetDirectories(edits).Select(Path.GetFileName).OrderBy(f => f, StringComparer.Ordinal).ToList();
                Check(folders.Count >= 6 && folders[0] == "00 as it is" && folders[1] == "01 unlocked", "the saves: " + string.Join(" | ", folders) + " / " + line);
                Check(!api.Locked, "the model was not unlocked before the changes");
                foreach (var f in folders)
                {
                    var n = f[..2];
                    Check(File.Exists(Path.Combine(edits, f!, $"cpm-field-test-edit-{n}.fdb")) && File.Exists(Path.Combine(edits, f!, $"cpm-field-test-edit-{n}.f2k")) && File.Exists(Path.Combine(edits, f!, "change.md")), f + " has no save, export or note");
                }
                Check(api.Saved.All(s => s.StartsWith(edits, StringComparison.Ordinal)), "a file was saved outside the edits: " + string.Join(", ", api.Saved));
                Check(api.Opened.LastOrDefault() == model, "the scratch model was not opened again at the end: " + string.Join(", ", api.Opened));

                // Poisson's ratio over 0.5 is refused: tried alone, it goes in under 1. Names and words stay.
                var mat = api.Tables["Material Properties - General"].Rows[0];
                Check(mat[0] == "C30" && mat[1] == "Concrete", "a name or a word was changed: " + string.Join(", ", mat));
                Check(double.Parse(mat[2], CultureInfo.InvariantCulture) is > 0.1 and < 0.5 && mat[3].StartsWith("70", StringComparison.Ordinal) && mat[4] == "No", "the first row: " + string.Join(", ", mat));
                var mesh = api.Tables["Analysis Options - Mesh"].Rows[0];
                Check(mesh[0].StartsWith("70", StringComparison.Ordinal) && mesh[1] == "Yes", "a whole number or a Yes/No of an option table: " + string.Join(", ", mesh));
                Check(api.Tables["Material Properties - General"].Rows.Any(r => r[0].StartsWith("CPM", StringComparison.Ordinal)), "no new row in a table that names its rows");
                Check(api.Tables["Program Control"].Rows[0][1] == "22.0.0", "Program Control was changed");
                var numbers = api.Tables.Values.Select(t => t.Rows[0]).SelectMany(r => r).Where(v => v.StartsWith("7.0", StringComparison.Ordinal) || v.StartsWith("70", StringComparison.Ordinal) || v.StartsWith("0.11", StringComparison.Ordinal)).ToList();
                Check(numbers.Distinct().Count() == numbers.Count, "a value is used twice: " + string.Join(", ", numbers));
                var index = File.ReadAllText(Path.Combine(edits, "index.md"));
                Check(index.Contains("Material Properties - General: every field of the first row") && index.Contains("a point added"), "the index does not name the changes: " + index);

                // The kinds of change Ahmed's real ETABS model showed (big test, 2026-12-05), each saved on its own, before the tables.
                foreach (var kind in new[] { "a second load combination, with one already there", "a second area load on a slab of the scratch model, in another pattern",
                    "a second area load on the same slab in the same pattern", "a second line load on the same beam", "a slab of the scratch model given another section",
                    "a slab of the scratch model given a local axis angle", "a point load on a point", "a second point load on the same point", "a point spring on a point",
                    "a group with a point and a slab in it", "a rectangle frame section of a new shape", "a circle frame section", "a slab added after a delete" })
                    Check(index.Contains(kind, StringComparison.Ordinal), "not tried: " + kind + " / " + index);
                foreach (var call in new[] { "axes ", "load P", "spring P", "group CPM-G", "rectangle CPM-RECT", "circle CPM-CIRC" })
                    Check(api.Calls.Any(c => c.StartsWith(call, StringComparison.Ordinal)), "SAFE was not asked: " + call + " / " + string.Join(" | ", api.Calls));
                Check(folders.FindIndex(f => f!.Contains("a point added", StringComparison.Ordinal)) < folders.FindIndex(f => f!.Contains("every field of the first row", StringComparison.Ordinal)), "the objects come after the tables");

                // Never a model that is not the test's own.
                var before = api.Saved.Count;
                var other = ModellingCaptures.FileEdits(new ReferenceData.Gather(CsiProgram.Safe, link, g.Folder, Path.Combine(root, "Tower B.fdb")));
                Check(other.StartsWith("not made", StringComparison.Ordinal) && api.Saved.Count == before, "another model was changed: " + other);
            }
            finally
            {
                ProgramFileSamples.FileTypes = types;
                Directory.Delete(root, true);
            }
        });

        yield return ("modelling captures: the writer's copy of the scratch model and of the engineer's samples is opened in the program and compared", () =>
        {
            var root = Path.Combine(Path.GetTempPath(), "cpm-writer-" + Guid.NewGuid().ToString("N"));
            var work = Path.Combine(root, "work");
            var samples = Path.Combine(root, "Field samples");
            Directory.CreateDirectory(work);
            Directory.CreateDirectory(samples);
            var (types, folder) = (ProgramFileSamples.FileTypes, ModellingCaptures.SamplesFolder);
            try
            {
                ProgramFileSamples.FileTypes = _ => [("TextFile", 1), ("DBTablesText", 2)];
                ModellingCaptures.SamplesFolder = samples;
                var api = new EditApi();
                var model = Path.Combine(work, "cpm-field-test-ab12.fdb");
                api.File.Save(model);
                var link = new SafeMemory(new MemoryEtabs(), api, CsiProgram.Safe) { Listed = api.Listed() };
                var g = new ReferenceData.Gather(CsiProgram.Safe, link, Path.Combine(work, ReferenceData.FolderName, "SAFE"), model);
                api.Opened.Clear();
                var line = ModellingCaptures.WriterCopy(g);
                Check(line.Contains("byte for byte the same") && line.Contains("A to W: the same in every table, row and field"), "the writer's copy: " + line);
                Check(api.Opened.Count == 3 && api.Opened[1].Contains("(CSI ProMax's writer)", StringComparison.Ordinal) && api.Opened[2] == model, "opened: " + string.Join(", ", api.Opened));
                Check(File.Exists(Path.Combine(work, "program-files", "SAFE-22.0.0", "writer", "cpm-field-test diff A-W.md")), "no diff of A and W");

                Check(ModellingCaptures.Samples(g).StartsWith("none of SAFE's", StringComparison.Ordinal), "an empty samples folder");
                var sample = Path.Combine(samples, "Model-A raft.FDB");
                File.Copy(model, sample);
                File.WriteAllText(Path.Combine(samples, "notes.txt"), "not a model");
                var stamp = File.GetLastWriteTimeUtc(sample);
                api.Opened.Clear();
                var said = ModellingCaptures.Samples(g);
                var out1 = Path.Combine(work, "program-files", "SAFE-22.0.0", "samples", "Model-A raft");
                Check(said.Contains("1 files") && File.Exists(Path.Combine(out1, "about.md")) && File.Exists(Path.Combine(out1, "Model-A raft tables.txt")) && File.Exists(Path.Combine(out1, "Model-A raft A (SAFE's own export).f2k")), "the sample: " + said);
                Check(!api.Opened.Contains(sample) && api.Opened.Last() == model && File.GetLastWriteTimeUtc(sample) == stamp, "the engineer's own file was opened or changed: " + string.Join(", ", api.Opened));

                var installed = ModellingCaptures.Installed(work, Path.Combine(root, "no programs"));
                Check(installed.Contains("0 versions") && File.ReadAllText(Path.Combine(work, "program-files", "installed.md")).Contains("- SAFE: none found"), "the versions on the PC: " + installed);
            }
            finally
            {
                (ProgramFileSamples.FileTypes, ModellingCaptures.SamplesFolder) = (types, folder);
                Directory.Delete(root, true);
            }
        });
    }
}

/// <summary>A stand-in for SAFE's API: its tables for editing, edits applied as SAFE takes them, and files saved, opened and exported.</summary>
public sealed class EditApi
{
    public Dictionary<string, (string[] Fields, List<string[]> Rows)> Tables { get; } = new()
    {
        ["Program Control"] = (["ProgramName", "Version"], [["SAFE", "22.0.0"]]),
        ["Material Properties - General"] = (["Material", "Type", "Poisson", "UnitWeight", "Shown"], [["C30", "Concrete", "0.2", "25", "Yes"]]),
        ["Analysis Options - Mesh"] = (["MaxSize", "Cracking"], [["1", "No"]]),
    };
    public List<string> Saved { get; } = [];
    public List<string> Opened { get; } = [];
    public bool Locked { get; set; } = true;
    private (string Key, string[] Fields, List<string[]> Rows)? _staged;

    public IReadOnlyList<TableName> Listed() => Tables.Keys.Select(k => new TableName(k, k, false, 1)).ToList();
    public bool GetModelIsLocked() => Locked;
    public int SetModelIsLocked(bool locked) { Locked = locked; return 0; }
    public FileCalls File => new(this);
    public TableCalls DatabaseTables => new(this);
    public PointCalls PointObj => new(this);

    private byte[] Bytes()
    {
        var data = new MemoryStream();
        foreach (var t in new[] { "SAFE", "22.01", "22.0.0" }) { data.WriteByte(16); data.Write(Encoding.ASCII.GetBytes(t.PadRight(16))); }
        data.Write(Encoding.ASCII.GetBytes(Text()));
        return new ProgramFile { Program = "SAFE", Version = "22.01", Version2 = "22.0.0", Data = data.ToArray() }.Write();
    }

    private string Text() => string.Join("\n", Tables.Select(t => $"TABLE:  \"{t.Key.ToUpperInvariant()}\"\n" + string.Join("\n", t.Value.Rows.Select(r => "   " + string.Join("   ", t.Value.Fields.Select((f, i) => $"{f}={r[i]}"))))));

    private string? _open;

    public sealed class FileCalls(EditApi o)
    {
        public int Save(string path) { o.Saved.Add(path); System.IO.File.WriteAllBytes(path, o.Bytes()); o._open = path; return 0; }
        public int OpenFile(string path) { o.Opened.Add(path); o._open = path; return System.IO.File.Exists(path) ? 0 : 1; }
        public int ExportFile(string path, int type) { System.IO.File.WriteAllText(path, o.Text()); return 0; }
    }

    public sealed class TableCalls(EditApi o)
    {
        public int GetTableForEditingArray(string key, string group, ref int version, ref string[] fields, ref int records, ref string[] data)
        {
            if (!o.Tables.TryGetValue(key, out var t)) { fields = []; records = 0; data = []; return 1; }
            fields = t.Fields.ToArray(); records = t.Rows.Count; data = t.Rows.SelectMany(r => r).ToArray();
            return 0;
        }
        public int SetTableForEditingArray(string key, ref int version, ref string[] fields, int records, ref string[] data)
        {
            var width = fields.Length;
            var d = data;
            o._staged = (key, fields.ToArray(), Enumerable.Range(0, records).Select(r => d.Skip(r * width).Take(width).ToArray()).ToList());
            return 0;
        }
        public int ApplyEditedTables(bool fillImport, ref int fatal, ref int errors, ref int warnings, ref int info, ref string log)
        {
            if (o._staged is not { } s) return 1;
            o._staged = null;
            var p = Array.IndexOf(s.Fields, "Poisson");
            if (p >= 0 && s.Rows.Any(r => double.Parse(r[p], CultureInfo.InvariantCulture) > 0.5)) { errors = 1; log = "Poisson's ratio must be under 0.5; record skipped"; return 0; }
            o.Tables[s.Key] = (s.Fields, s.Rows);
            log = $"{s.Rows.Count} records imported";
            return 0;
        }
        public int CancelTableEditing() { o._staged = null; return 0; }
    }

    public sealed class PointCalls(EditApi o)
    {
        public int AddCartesian(double x, double y, double z, ref string name, string user, string csys, bool mergeOff, int mergeNumber) { name = "P" + o.Saved.Count; return 0; }
        public int SetLoadForce(string name, string pattern, ref double[] value, bool replace, string csys, int item) { o.Calls.Add($"load {name} {pattern} {value[2]} {replace}"); return 0; }
        public int SetSpring(string name, ref double[] k, int item, bool local, bool replace) { o.Calls.Add($"spring {name} {k[2]}"); return 0; }
        public int SetGroupAssign(string name, string group, bool remove, int item) { o.Calls.Add($"group {group} point {name}"); return 0; }
    }

    public List<string> Calls { get; } = [];
    public AreaCalls AreaObj => new(this);
    public GroupCalls GroupDef => new(this);
    public FrameCalls PropFrame => new(this);

    public sealed class AreaCalls(EditApi o)
    {
        public int SetLocalAxes(string name, double angle, int item) { o.Calls.Add($"axes {name} {angle}"); return 0; }
        public int SetGroupAssign(string name, string group, bool remove, int item) { o.Calls.Add($"group {group} area {name}"); return 0; }
    }

    public sealed class GroupCalls(EditApi o)
    {
        public int SetGroup(string name) { o.Calls.Add("group " + name); return 0; }
    }

    public sealed class FrameCalls(EditApi o)
    {
        public int SetRectangle(string name, string material, double depth, double width) { o.Calls.Add($"rectangle {name} {material} {depth} {width}"); return 0; }
        public int SetCircle(string name, string material, double across) { o.Calls.Add($"circle {name} {material} {across}"); return 0; }
    }
}
