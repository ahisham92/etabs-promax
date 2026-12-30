using CsiProMax.Assistant.Etabs;
using CsiProMax.ProgramFiles;

/// <summary>
/// SAFE 20.3's own .FDB (file format 20.01) and the versions between the ones CSI ProMax has files of (Ahmed 2026-12-30: twelve
/// SAFE 20.3.0 project models were refused). The model the records were learnt from is a client's, so it is never in the repo:
/// the last test runs only when CPM_SAFE203_FDB names it.
/// </summary>
static class Safe203Tests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static ProgramFile Blank(string format, string version)
    {
        var file = ProgramFile.Read(BlankFiles.For("safe") ?? throw new Exception("no blank SAFE file"));
        // The model data starts with the header texts again.
        foreach (var (was, now) in new[] { (file.Version, format), (file.Version2, version) })
        {
            Check(was.Length == now.Length, $"'{now}' is not as long as '{was}'");
            var at = file.Data.AsSpan(0, 60).IndexOf(System.Text.Encoding.ASCII.GetBytes(was));
            System.Text.Encoding.ASCII.GetBytes(now).CopyTo(file.Data, at);
        }
        (file.Version, file.Version2) = (format, version);
        return ProgramFile.Read(file.Write());
    }

    static string Refusal(ProgramFile file)
    {
        var path = Path.Combine(Path.GetTempPath(), "cpm-safe203-" + Guid.NewGuid().ToString("N") + ".FDB");
        File.WriteAllBytes(path, file.Write());
        try { ProgramModelOpen.Open(path); return ""; }
        catch (EtabsException ex) { return ex.Message; }
        finally { File.Delete(path); }
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("SAFE 20.3 .FDB: the records SAFE 20.3 writes its own way are SAFE's for file format 20.01 only", () =>
        {
            var (safe, etabs) = (RecordLayouts.Shipped("SAFE"), RecordLayouts.Shipped("ETABS")); // ETABS itself
            foreach (var (cls, format) in new[] { ("Frame", 15), ("Shell", 28), ("SelectedStoryList", 1), ("GenWallHingeAssign", 3) })
                Check(safe.Of(cls, format, 2001) is { } own && !ReferenceEquals(own, safe.Of(cls, format, 2305)) && !ReferenceEquals(own, etabs.Of(cls, format, 2001)), $"{cls}@{format} of SAFE 20.3");
            // The same fields in the same places as SAFE 20.1's format 14, so what is read there is read here.
            Check(ProgramModelOpen.SafeVersion("20.01", "20.3.0") == "20.3.0", "SAFE 20.3 is said as another version");
            Check(safe.Of("Frame", 15, 2001)!.Count == safe.Of("Frame", 14, 1916)!.Count, "SAFE 20.3's frame is not SAFE 20.1's field for field");
        });

        yield return ("SAFE between two known versions: read by the nearest one that fits byte for byte, and never written", () =>
        {
            var known = Blank("19.16", "20.1.0");
            Check(known.ReadAs is null && SafeVersions.NotWritten(known) is null, "SAFE 20.1's own version is not its own");
            var between = Blank("19.50", "20.2.0");
            Check(SafeVersions.Nearest(between) == "19.16" && between.ReadAs == 1916, $"read as {between.ReadAs}");
            Check(EdbModel.Read(between).Stories.Count == EdbModel.Read(Blank("19.16", "20.1.0")).Stories.Count, "the stories");
            var model = ProgramModel.Open(between);
            model.Write(); // as it was read: allowed
            new EdbEdits(model).AddLoadPattern("CPM SDL", 2);
            try { model.Write(); throw new Exception("a change was written into a version no save proves"); }
            catch (InvalidDataException ex) { Check(ex.Message.Contains("SAFE 20.2.0", StringComparison.Ordinal), ex.Message); }
            Check(SafeVersions.NotWritten(Blank("20.01", "20.3.0")) is not null, "SAFE 20.3 is written though no save of its own proves it");
        });

        yield return ("SAFE between two known versions: opened in the Engine with a note, its changes saved as the text file", () =>
        {
            var path = Path.Combine(Path.GetTempPath(), "cpm-safe203-" + Guid.NewGuid().ToString("N") + ".FDB");
            File.WriteAllBytes(path, Blank("19.50", "20.2.0").Write());
            try
            {
                var opened = ProgramModelOpen.Open(path);
                Check(opened.Model.ProgramVersion == "20.2.0" && opened.Notes[0].Contains("19.16", StringComparison.Ordinal) && opened.Notes[0].Contains("only read", StringComparison.Ordinal), opened.Notes[0]);
                var before = File.ReadAllBytes(path);
                var same = EdbSave.Save(path, EdbSave.Open(path), path);
                Check(same.Refused.Count == 0, "unchanged: " + string.Join("; ", same.Refused));
                opened.Model.LoadPatterns.Add(new() { Name = "CPM SDL", Type = "Super Dead" });
                var saved = EdbSave.Save(path, opened.Model, path);
                Check(!saved.Written && saved.Refused.Count > 0 && saved.Refused[0].Contains("does not write it yet", StringComparison.Ordinal), string.Join("; ", saved.Refused));
                Check(File.ReadAllBytes(path).AsSpan().SequenceEqual(before), "the file was changed");
            }
            finally { File.Delete(path); }
        });

        yield return ("SAFE .FDB that is not read whole: the refusal names the version and what stopped it", () =>
        {
            var file = Blank("19.50", "20.2.0");
            // A record of a format no file has: the slab design preferences as format 99.
            var name = "ConcreteSlabPreferences"u8;
            var at = file.Data.AsSpan().IndexOf(name);
            Check(at > 0, "no slab design preferences in the blank file");
            file.Data[at + name.Length] = 99;
            var said = Refusal(file);
            Check(said.Contains("(SAFE 20.2.0)", StringComparison.Ordinal) && said.Contains("What stopped it: ", StringComparison.Ordinal) && said.Contains("ConcreteSlabPreferences format 99", StringComparison.Ordinal) && said.Contains(".f2k", StringComparison.Ordinal), said);
        });

        if (Environment.GetEnvironmentVariable("CPM_SAFE203_FDB") is not { Length: > 0 } real) yield break;
        yield return ("SAFE 20.3 .FDB: a real model opens in the Engine whole and unchanged", () =>
        {
            var file = ProgramFile.Read(real);
            Check(RecordCoverage.Check(file, RecordLayouts.Shipped(file.Program)).All(r => r.Same), "not read whole");
            var opened = ProgramModelOpen.Open(real);
            Check(opened.Model.ProgramVersion == "20.3.0" && opened.Model.Areas.Count > 0 && opened.Model.Combos.Count > 0, "not opened as SAFE 20.3");
            var records = ProgramModel.Open(file);
            Check(opened.Model.LineAssigns.Count == records.Section(4).All("Frame").Count(), "beams");
            Check(opened.Model.AreaAssigns.Count == records.Section(4).All("Shell").Count(), "floors");
            Check(opened.Model.LoadPatterns.Count > 0 && opened.Model.LoadCases.Count > 0, "loads");
        });
    }
}
