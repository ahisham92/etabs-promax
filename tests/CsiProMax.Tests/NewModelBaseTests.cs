using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.ProgramFiles;

/// <summary>The field test makes the program's own file a new Engine model saves from (NewModelBase), so a model started
/// new in the Engine saves as .EDB/.SDB on an engineer's PC (Ahmed 2026-12-07; PR 737 shipped none).</summary>
static class NewModelBaseTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static string Temp() { var d = Path.Combine(Path.GetTempPath(), "cpm-newbase-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(d); return d; }

    // Runs body with BlankFiles.Folder pointed at an empty folder of its own.
    static void InFolder(Action<string> body)
    {
        var (dir, was) = (Temp(), BlankFiles.Folder);
        BlankFiles.Folder = Path.Combine(dir, "New model files");
        try { body(dir); }
        finally { BlankFiles.Folder = was; Directory.Delete(dir, true); }
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("new model base: the field test makes it in ETABS and SAP2000 (modelling test too), before the blank model takes the window", () =>
        {
            var items = ReferenceData.Items;
            var at = items.FindIndex(i => i.Run == NewModelBase.Gather);
            Check(at >= 0, "no reference-data item makes the new model base");
            Check(items[at].Modelling, "the modelling-only test does not make it");
            Check(items[at].For is { } f && f(CsiProgram.Etabs) && f(CsiProgram.Sap2000) && !f(CsiProgram.Safe), "it is not for ETABS and SAP2000 alone");
            Check(at < items.FindIndex(i => i.Name.StartsWith("the program's defaults, from a new blank model", StringComparison.Ordinal)), "it runs after the blank model has taken the window");
        });

        yield return ("new model base: only in the test's own scratch window; a file that is not the program's is never put there", () => InFolder(dir =>
        {
            var said = NewModelBase.Gather(new ReferenceData.Gather(CsiProgram.Etabs, new OfflineEtabs(), Path.Combine(dir, "ref"), ""));
            Check(said.StartsWith("not made", StringComparison.Ordinal), said);
            var junk = Path.Combine(dir, "junk.EDB");
            File.WriteAllBytes(junk, new byte[200]);
            said = NewModelBase.Offer("etabs", junk);
            Check(said.StartsWith("not put there", StringComparison.Ordinal), said);
            Check(NewModelBase.Existing("etabs") is null, "a file that is not ETABS's was put there");
        }));

        yield return ("new model base: an engineer's own file there is never replaced", () => InFolder(dir =>
        {
            Directory.CreateDirectory(BlankFiles.Folder);
            var mine = Path.Combine(BlankFiles.Folder, "BLANK-ETABS.edb");
            File.WriteAllText(mine, "the engineer's");
            var said = NewModelBase.Offer("etabs", mine);
            Check(said.StartsWith("kept", StringComparison.Ordinal), said);
            Check(File.ReadAllText(mine) == "the engineer's", "the engineer's file was changed");
        }));

        // The program's own generic saves at hand (the writers' small sample 00-base, ETABS 23.2 and SAP2000 26.3) stand in
        // for the one the field test saves on the PC: put there, proven by a new model's save, and used by BlankFiles.
        foreach (var (target, file) in new[]
        {
            ("etabs", Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is { Length: > 0 } e ? Path.Combine(e, "edits", "00-base.EDB") : null),
            ("sap2000", Environment.GetEnvironmentVariable("CPM_SAP_EDITS") is { Length: > 0 } s ? Path.Combine(s, "00-base.sdb") : null),
        })
        {
            if (file is null || !File.Exists(file)) continue;
            yield return ($"new model base: {target}'s own generic save is put there once a new model saved from it reads back whole", () => InFolder(dir =>
            {
                var said = NewModelBase.Offer(target, file);
                Check(said.StartsWith("put at", StringComparison.Ordinal), said);
                Check(BlankFiles.For(target) is { } b && b.SequenceEqual(File.ReadAllBytes(file)), "BlankFiles does not give the file put there");
                Check(NewModelBase.Offer(target, file).StartsWith("kept", StringComparison.Ordinal), "a second offer replaced the file");
            }));
        }
    }
}
