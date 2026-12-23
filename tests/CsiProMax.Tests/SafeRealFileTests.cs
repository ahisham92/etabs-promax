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
        yield return ("units: a joint's temperature load and ground displacement and a frame's moments change units, and come back", LoadUnits);
        if (Environment.GetEnvironmentVariable("CPM_SAFE20_OWN") is { Length: > 0 } own && Path.Combine(own, "safe20-RC-PN-asis.FDB") is var start && File.Exists(start))
        {
            yield return ("safe real file 20.1: a changed floor load and a deleted floor leave every load on its own area's number", () => LoadNumbers(start));
            yield return ("safe real file 20.1: an analysed file's results are cleared as SAFE 20.1's own one-change saves clear them", () => ResultsCleared(own, start));
            yield return ("safe real file 20.1: the E of a material with no grade changes and nothing else in it does", () => MaterialNoGrade(start));
        }
        if (Environment.GetEnvironmentVariable("CPM_SAFE22_FDB") is { Length: > 0 } fdb && Directory.Exists(fdb)
            && Directory.GetFiles(fdb, "*061520_00.FDB").FirstOrDefault() is { } file)
        {
            yield return ("safe real file 22.7: the E of a material with no grade changes and nothing else in it does", () => MaterialNoGrade(file));
            yield return ("safe real file 22.7: a changed floor load and a deleted floor leave every load on its own area's number", () => LoadNumbers(file));
        }
    }

    static void LoadUnits()
    {
        var c = new CsiProMax.Model.Units { Force = "kN", Length = "m", Temperature = "C" };
        var f = new CsiProMax.Model.Units { Force = "kip", Length = "in", Temperature = "F" };
        var v = new Dictionary<string, double> { ["temperature"] = 20, ["ux"] = 0.0254, ["rz"] = 0.01 };
        var m = new StructuralModel { Units = c };
        foreach (var kind in new[] { "joint_temperature", "joint_displacement" })
            m.PointLoads.Add(new PointLoad { Object = "1", Story = "Base", Tokens = AnalysisDefs.LoadTokens(kind, "Dead", v, "") });
        m.LineLoads.Add(new LineLoad { Object = "B1", Story = "Base", Tokens = AnalysisDefs.LoadTokens("frame_point", "Dead", new Dictionary<string, double> { ["moment"] = 4.4482216152605 * 0.0254 }, "GRAV") });
        double N(StructuralModel x, int i, string key) => double.Parse(CsiProMax.E2k.E2kText.Value(x.PointLoads[i].Tokens, key)!, System.Globalization.CultureInfo.InvariantCulture);
        double Moment(StructuralModel x) => double.Parse(CsiProMax.E2k.E2kText.Value(x.LineLoads[0].Tokens, "MVAL")!, System.Globalization.CultureInfo.InvariantCulture);
        void Same(double got, double want, string what) => Check(Math.Abs(got - want) < 1e-9, $"{what}: {got}, not {want}");
        var there = ModelUnits.Convert(m, f);
        Same(N(there, 0, "TEMP"), 36, "20 C of change in F"); // a change of temperature has no 32
        Same(N(there, 1, "UX"), 1, "0.0254 m in inches");
        Same(N(there, 1, "RZ"), 0.01, "a rotation");
        Same(Moment(there), 1, "the moment in kip-in");
        var back = ModelUnits.Convert(there, c);
        Check(back.PointLoads.Zip(m.PointLoads).All(p => p.First.Tokens.SequenceEqual(p.Second.Tokens)), "there and back: " + string.Join(" | ", back.PointLoads.Select(l => string.Join(" ", l.Tokens))));
        Same(Moment(back), Moment(m), "the moment there and back");
    }

    // The saves of the analysed base with one change each: section 6 (patterns, cases, combinations) of these saves differs
    // from the base in the results only, so our clearing must give SAFE's section 6 to the byte.
    static void ResultsCleared(string folder, string start)
    {
        var ours = ProgramModel.Open(ProgramFile.Read(start));
        Check(AnalysisResults.Has(ours), "the base has no results");
        AnalysisResults.Clear(ours);
        var seen = 0;
        foreach (var name in new[] { "base-tablesave", "joint-mass", "slab-pref", "frame-temp", "area-mass", "cracking", "group-rename-form", "punch-edge", "sec-circle", "strip-new", "slab-rebar" })
        {
            var path = Path.Combine(folder, name + ".FDB");
            if (!File.Exists(path)) continue;
            seen++;
            var left = ProgramFileDiff.Of(ours, ProgramModel.Open(ProgramFile.Read(path)), new HashSet<int> { 3, 9, 10, 11 })
                .Where(d => d.Section == 6
                // The ~LLRF case's unused number, whatever was in memory (1.06E-313), differs from save to save.
                && !d.Path.EndsWith("/LoadCase@13/16", StringComparison.Ordinal)).ToList();
            Check(left.Count == 0, $"{name}: " + string.Join("; ", left.Take(5).Select(d => $"{d.Path} {d.Ours} | {d.Theirs}")));
        }
        Check(seen > 0, "none of SAFE 20.1's saves is in the folder");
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
