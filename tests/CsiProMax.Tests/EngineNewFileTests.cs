using CsiProMax.Assistant.Etabs;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>A model started new in the Engine saves as its program's own file (.EDB, .SDB, .FDB), and Save As writes
/// one from an opened file (Ahmed 2026-12-07: "when I am creating a model it does not save as edb sdb or fdb").</summary>
static class EngineNewFileTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static string Temp() { var d = Path.Combine(Path.GetTempPath(), "cpm-newfile-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(d); return d; }

    // A small building on the Engine's new model: two stories, grids, columns, beams and a slab on each story.
    static void Build(StructuralModel m)
    {
        m.AddStory("Story1", 3); m.AddStory("Story2", 3);
        m.AddGrid("A", "X", 0); m.AddGrid("B", "X", 6); m.AddGrid("1", "Y", 0); m.AddGrid("2", "Y", 6);
        var col = m.FrameSections.First(s => s.Name.Contains("Col", StringComparison.Ordinal)).Name;
        var beam = m.FrameSections.First(s => s.Name.Contains("Bm", StringComparison.Ordinal)).Name;
        var slab = m.ShellSections.First().Name;
        foreach (var story in new[] { "Story1", "Story2" })
        {
            foreach (var (x, y) in new[] { (0.0, 0.0), (6.0, 0.0), (6.0, 6.0), (0.0, 6.0) }) m.AddColumn(x, y, story, col);
            m.AddBeam(0, 0, 6, 0, story, beam); m.AddBeam(6, 0, 6, 6, story, beam); m.AddBeam(6, 6, 0, 6, story, beam); m.AddBeam(0, 6, 0, 0, story, beam);
            m.AddSlab([(0, 0), (6, 0), (6, 6), (0, 6)], story, slab);
        }
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("engine new file: Save As takes only the model's own program's file, and the page offers .EDB/.SDB/.FDB first in Open and Save As", () =>
        {
            var o = new OfflineEtabs(ModelEdit.New("Wrong"));
            var dir = Temp();
            try
            {
                try { o.SaveAsProgramFile(Path.Combine(dir, "x.SDB")); Check(false, "an ETABS model was saved as an .SDB"); }
                catch (EtabsException ex) { Check(ex.Message.Contains(".EDB", StringComparison.Ordinal), "the refusal does not name the .EDB: " + ex.Message); }
                Check(!File.Exists(Path.Combine(dir, "x.SDB")), "a refused save left a file");
                if (BlankFiles.For("etabs") is null)
                {
                    try { o.SaveAsProgramFile(Path.Combine(dir, "x.EDB")); Check(false, "a new model saved with no empty file to start from"); }
                    catch (EtabsException ex) { Check(ex.Message.Contains("no empty", StringComparison.Ordinal), ex.Message); }
                    Check(Directory.GetFiles(dir).Length == 0, "a refused save left " + string.Join(", ", Directory.GetFiles(dir)));
                }
            }
            finally { Directory.Delete(dir, true); }
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            Check(html.Contains("const progFile = {etabs: \"EDB\", sap2000: \"SDB\", safe: \"FDB\"};", StringComparison.Ordinal), "the page has no program model files");
            var hand = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Assistant", "Tools", "HandModel.cs"));
            Check(hand.Contains("o[\"file\"] = model.FilePath;", StringComparison.Ordinal), "the page is not told the .EDB it saves into, so Save asks Save As for a text file");
        });

        foreach (var target in new[] { "etabs", "sap2000" })
        {
            if (BlankFiles.For(target) is null) continue;
            yield return ($"engine new file: a {target} model started new in the Engine saves as {BlankFiles.Extension(target).ToUpperInvariant()} from the program's own empty file, reads back the same, and Save writes into it", () =>
            {
                var dir = Temp();
                var folder = OfflineEtabs.DefaultFolder;
                try
                {
                    var m = ModelEdit.New("New building"); m.Target = target;
                    var o = new OfflineEtabs(m);
                    Build(o.Model);
                    var path = Path.Combine(dir, "New building" + BlankFiles.Extension(target).ToUpperInvariant());
                    Check(o.SaveAsProgramFile(path) == Path.GetFullPath(path) && File.Exists(path), "no file at " + path + ": " + o.LastSave);
                    Check(o.FilePath == Path.GetFullPath(path) && o.Path.Length == 0 && !o.Unsaved, "Save does not go into the new file next");
                    Check(Directory.GetFiles(dir).Length == 1, "work files were left: " + string.Join(", ", Directory.GetFiles(dir)));
                    var back = target == "sap2000" ? SdbSave.Open(path) : EdbSave.Open(path);
                    Check(back.Lines.Count == o.Model.Lines.Count && back.Areas.Count == o.Model.Areas.Count && back.Stories.Count == 3, $"read back {back.Lines.Count} lines, {back.Areas.Count} areas, {back.Stories.Count} stories");
                    // A change, then Save: into the same file, nothing else written.
                    o.Edit(x => x.AddBeam(0, 0, 6, 6, "Story2", x.FrameSections.First(s => s.Name.Contains("Bm", StringComparison.Ordinal)).Name));
                    o.Save();
                    Check(Directory.GetFiles(dir).Length == 1, "Save wrote other files: " + string.Join(", ", Directory.GetFiles(dir)));
                    var again = target == "sap2000" ? SdbSave.Open(path) : EdbSave.Open(path);
                    Check(again.Lines.Count == back.Lines.Count + 1, "the second save's beam is not in the file");
                    // Save of a model never saved goes to the program's file in the default folder.
                    OfflineEtabs.DefaultFolder = dir;
                    var n = ModelEdit.New("Second"); n.Target = target;
                    var o2 = new OfflineEtabs(n);
                    Build(o2.Model);
                    o2.Save();
                    Check(File.Exists(Path.Combine(dir, "Second" + BlankFiles.Extension(target).ToUpperInvariant())), "Save of a new model wrote " + string.Join(", ", Directory.GetFiles(dir)));
                }
                finally { OfflineEtabs.DefaultFolder = folder; Directory.Delete(dir, true); }
            });
        }

        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is { Length: > 0 } samples && File.Exists(Path.Combine(samples, "edits", "00-base.EDB")))
        yield return ("engine new file: Save As .EDB of a model opened from an .EDB writes a new file from it and leaves the opened file as it was", () =>
        {
            var dir = Temp();
            try
            {
                var source = Path.Combine(dir, "00-base.EDB");
                File.Copy(Path.Combine(samples, "edits", "00-base.EDB"), source);
                var bytes = File.ReadAllBytes(source);
                var o = new OfflineEtabs(ProgramModelOpen.Open(source).Model);
                o.Edit(x => x.AddColumn(15, 0, "Story1", "COL400"));
                var copy = Path.Combine(dir, "copy.EDB");
                o.SaveAsProgramFile(copy);
                Check(File.ReadAllBytes(source).SequenceEqual(bytes), "the opened file was changed");
                Check(EdbSave.Open(copy).Lines.Count == EdbSave.Open(source).Lines.Count + 1, "the column is not in the new file: " + o.LastSave);
                Check(o.FilePath == Path.GetFullPath(copy), "Save goes to " + o.FilePath);
            }
            finally { Directory.Delete(dir, true); }
        });
    }
}
