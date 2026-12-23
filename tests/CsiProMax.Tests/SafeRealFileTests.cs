using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Real SAFE files opened, changed and saved: nothing the change does not explain may differ (fault hunt, 2026-12-23).
/// CPM_SAFE20_OWN = the folder of SAFE 20.1's saves, CPM_SAFE22_FDB = the folder of SAFE 22.7's files.
/// </summary>
static class SafeRealFileTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is { Length: > 0 } own && Path.Combine(own, "safe20-RC-PN-asis.FDB") is var start && File.Exists(start))
        {
            yield return ("safe real file 20.1: a changed floor load and a deleted floor leave every load on its own area's number", () => LoadNumbers(start));
            yield return ("safe real file 20.1: the E of a material with no grade changes and nothing else in it does", () => MaterialNoGrade(start));
        }
        if (Environment.GetEnvironmentVariable("CPM_SAFE22_FDB") is { Length: > 0 } fdb && Directory.Exists(fdb)
            && Directory.GetFiles(fdb, "*061520_00.FDB").FirstOrDefault() is { } file)
        {
            yield return ("safe real file 22.7: the E of a material with no grade changes and nothing else in it does", () => MaterialNoGrade(file));
            yield return ("safe real file 22.7: a changed floor load and a deleted floor leave every load on its own area's number", () => LoadNumbers(file));
        }
    }

    static StructuralModel Read(string path) => (ProgramModelOpen.ReadItself(path) ?? throw new Exception("the .FDB is not read by CSI ProMax itself")).Model;

    static void InCopy(string start, Action<string> run)
    {
        var folder = Directory.CreateTempSubdirectory("cpm-safe-real").FullName;
        try
        {
            var work = Path.Combine(folder, "work.FDB");
            File.WriteAllBytes(work, File.ReadAllBytes(start));
            run(work);
        }
        finally { Directory.Delete(folder, true); }
    }

    static OfflineEtabs Changed(string work, string tool, string input)
    {
        var engine = new OfflineEtabs(Read(work));
        var ctx = new CsiProMax.Assistant.FieldContext(CsiProgram.Safe, Path.GetDirectoryName(work)!, engine);
        ctx.Offer(HandModel.Tools.Values.ToList());
        ctx.Call(tool, input);
        var said = engine.SaveIntoOpenedFile() ?? "not saved";
        Check(said.StartsWith("Saved", StringComparison.Ordinal), $"{tool}: {said}");
        return engine;
    }

    static List<string> WrongNumbers(string file) =>
        ProgramModel.Open(ProgramFile.Read(file)).Section(4).Items![2].Items!
            .SelectMany((s, i) => s.All("ShellUniformLoad").Where(l => l.Field("Shell")!.Number != i + 1).Select(l => $"{s.Field("Name")!.Text} is area {i + 1}, its load says {l.Field("Shell")!.Number}")).ToList();

    static void LoadNumbers(string start) => InCopy(start, work =>
    {
        Check(WrongNumbers(work).Count == 0, "the program's own file: " + string.Join("; ", WrongNumbers(work)));
        // The first area with a load has others after it: they move down one when it goes.
        var load = Read(work).AreaLoads[0];
        Changed(work, "set_loads", $$"""{"areas":["{{load.Object}}@{{load.Story}}"],"pattern":"{{load.Pattern}}","value":0.35}""");
        Check(WrongNumbers(work).Count == 0, "after a changed load: " + string.Join("; ", WrongNumbers(work)));
        Changed(work, "delete_objects", $$"""{"areas":["{{load.Object}}@{{load.Story}}"]}""");
        Check(!Read(work).AreaLoads.Any(l => l.Object == load.Object && l.Story == load.Story), "the floor's loads are gone");
        Check(WrongNumbers(work).Count == 0, "after a deleted floor: " + string.Join("; ", WrongNumbers(work)));
    });

    static void MaterialNoGrade(string start) => InCopy(start, work =>
    {
        var before = Read(work).Materials.First(m => m.IsConcrete && m.Get("GRADE") is null);
        var e = Math.Round(before.Number("E")!.Value * 1.1);
        Changed(work, "define_material_data", $$$"""{"name":"{{{before.Name}}}","type":"Concrete","values":{"E":{{{e.ToString(System.Globalization.CultureInfo.InvariantCulture)}}}}}""");
        var after = Read(work).Materials.First(m => m.Name == before.Name);
        Check(after.Number("E") == e, $"E reads back {after.Number("E")}, not {e}");
        // The tool writes a number to 12 decimals (a unit weight of 24.516625499016293 comes back as 24.516625499016).
        bool Stays(string k) => before.Number(k) is { } was && after.Number(k) is { } now && Math.Abs(now - was) <= 1e-10 * Math.Max(1, Math.Abs(was));
        Check(after.Get("GRADE") is null && new[] { "FC", "U", "A", "WEIGHTPERVOLUME" }.All(Stays) && after.Get("ENERGYDEGFACT") == before.Get("ENERGYDEGFACT"),
            "the rest of the material stays: " + string.Join(" | ", after.Lines.Select(l => string.Join(" ", l))));
    });
}
