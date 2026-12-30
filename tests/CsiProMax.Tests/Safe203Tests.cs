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
        // The text files of the one SAFE check (scripts/safe-run-files.zip): small made-up models as the Run writes them for another version,
        // each with what SAFE must hold after File > Import. CPM_SAFE_RUN_FROM = a folder of small SAFE models, CPM_SAFE_RUN_OUT = the folder to write.
        if (Environment.GetEnvironmentVariable("CPM_SAFE_RUN_FROM") is { Length: > 0 } from && Environment.GetEnvironmentVariable("CPM_SAFE_RUN_OUT") is { Length: > 0 } made)
            yield return ("safe run by text file: the files of the one SAFE check", () =>
            {
                Directory.CreateDirectory(made);
                foreach (var file in Directory.GetFiles(from, "*.FDB"))
                {
                    var m = ProgramModelOpen.Open(file).Model;
                    var first = m.LoadCases.First(c => CsiProMax.Model.AnalysisDefs.CaseType(c) == "Linear Static").Name;
                    m.Combos.Add(new() { Name = "CPM U1", Lines = [["TYPE", "\"Linear Add\""], ["LOADCASE", "\"" + first + "\"", "SF", "1.4"]] });
                    m.Combos.Add(new() { Name = "DConS1", Auto = true, Lines = [["TYPE", "\"Linear Add\""], ["LOADCASE", "\"" + first + "\"", "SF", "1.2"]] });
                    var written = CsiProMax.F2k.F2kWriter.Write(m);
                    var name = Path.Combine(made, "run " + Path.GetFileNameWithoutExtension(file));
                    File.WriteAllText(name + ".f2k", written.Text);
                    File.WriteAllLines(name + ".txt", [$"floors | {m.AreaAssigns.Count}", $"frames | {m.LineAssigns.Count}",
                        .. m.LoadPatterns.Select(p => $"load pattern | {p.Name} | {p.Type}"), .. m.LoadCases.Select(c => $"load case | {c.Name} | {CsiProMax.Model.AnalysisDefs.CaseType(c)}"),
                        .. m.Combos.Select(c => $"combination | {c.Name} | Is Auto {(c.Auto ? "Yes" : "No")}"), .. written.Notes.Select(n => $"not in the .f2k | {n}")]);
                }
            });
        yield return ("SAFE 20.3 .FDB: the records SAFE 20.3 writes its own way are SAFE's for file format 20.01 only", () =>
        {
            var (safe, etabs) = (RecordLayouts.Shipped("SAFE"), RecordLayouts.Shipped("ETABS")); // ETABS itself
            foreach (var (cls, format) in new[] { ("Frame", 15), ("Shell", 28), ("SelectedStoryList", 1), ("GenWallHingeAssign", 3) })
                Check(safe.Of(cls, format, 2001) is { } own && !ReferenceEquals(own, safe.Of(cls, format, 2305)) && !ReferenceEquals(own, etabs.Of(cls, format, 2001)), $"{cls}@{format} of SAFE 20.3");
            // The same fields in the same places as SAFE 20.1's format 14, so what is read there is read here.
            Check(ProgramModelOpen.SafeVersion("20.01", "20.3.0") == "20.3.0", "SAFE 20.3 is said as another version");
            Check(safe.Of("Frame", 15, 2001)!.Count == safe.Of("Frame", 14, 1916)!.Count, "SAFE 20.3's frame is not SAFE 20.1's field for field");
            // An area's hinge keeps the byte after its overwrite in SAFE; in a frame's that byte is the frame's own. ETABS's shared line // ETABS itself
            // lost it for the older ETABS formats, and a real SAFE 20.3 model stopped opening (2026-12-30). // ETABS itself
            foreach (var format in new[] { 1916, 2001 })
            {
                var (area, frame) = (safe.Of("FrameHingeAssign", 1, format)!, safe.Of("FrameHingeAssign<Frame", 1, format)!);
                Check(area.Count == frame.Count + 1 && area[^2].Name == "Overwrite" && frame[^1].Name == "Overwrite", $"the hinge of an area in SAFE's format {format}: {area.Count} fields, a frame's {frame.Count}");
            }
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
            var real = new ProgramFile { Program = "SAFE", Version = "20.01", Version2 = "20.3.0" };
            Check(SafeVersions.NotWritten(real) is null && SafeVersions.Is203(real) && !SafeVersions.Is203(known), "SAFE 20.3 is written, as SAFE 20.1 is");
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

        yield return ("a file CSI ProMax does not read is given only to the same or a newer version of its program", () =>
        {
            CsiInstall Safe(int major, int minor) => new($"SAFE {major}", "C:/S" + major, "C:/S/SAFE.exe", "C:/S/SAFEv1.dll", new Version(major, minor, 0));
            Check(ProgramModelOpen.CanOpen([Safe(20, 1)], "20.3.0") is null && ProgramModelOpen.CanOpen([], "20.3.0") is null, "an older one was taken");
            Check(ProgramModelOpen.CanOpen([Safe(20, 1), Safe(23, 1), Safe(22, 7)], "20.3.0")?.Name == "SAFE 23" && ProgramModelOpen.CanOpen([Safe(20, 3)], "20.3.0")?.Name == "SAFE 20", "the newest that can");
        });

        yield return ("SAFE run in another version: the text file keeps the model's own cases, and says which it cannot hold", () =>
        {
            var model = BlankFiles.SafeStart("route") ?? throw new Exception("no SAFE start");
            model.LoadPatterns.Add(new() { Name = "CPM ONLY", Type = "Live" });
            model.LoadCases.Add(new() { Name = "CPM MODES", Lines = [["TYPE", "\"Type22\""]] });
            string Text() => CsiProMax.F2k.F2kWriter.Write(model).Text;
            int Cases() => Text().Split('\n').Count(l => l.Contains("Name=\"CPM ONLY\"", StringComparison.Ordinal) && l.Contains("Linear Static", StringComparison.Ordinal));
            model.OpenedFrom = null;
            // The Engine makes a pattern and its case together, so beside other static cases one without a case had it deleted (PR 1253);
            // only a model with no static case at all gets one for each pattern.
            Check(Cases() == 0, "a deleted case came back, in a model of the Engine's own");
            var cases = model.LoadCases.ToList();
            model.LoadCases.RemoveAll(c => c.Name != "CPM MODES");
            Check(Cases() == 1, "a pattern with no case, in a model of the Engine's own with no static case");
            model.LoadCases.Clear(); model.LoadCases.AddRange(cases);
            model.OpenedFrom = new() { Path = "a.FDB" };
            Check(Cases() == 0, "a case the program's own file does not have was added");
            Check(CsiProMax.F2k.F2kWriter.Write(model).Notes.Any(n => n.Contains("CPM MODES", StringComparison.Ordinal)), "the case left out is not named");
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
            Check(opened.Model.Combos.Count == records.Section(6).All("Combo").Count() && opened.Model.Combos.Any(c => c.Auto), "a combination of the file is not listed");
            Check(opened.Model.LoadCases.All(c => !(CsiProMax.Model.AnalysisDefs.CaseType(c)).StartsWith("Type", StringComparison.Ordinal)), "a load case has no name for its type");
            var back = CsiProMax.F2k.F2kWriter.Write(opened.Model).Text;
            Check(opened.Model.Combos.All(c => back.Contains(c.Name, StringComparison.Ordinal)) && back.Contains("Yes", StringComparison.Ordinal), "a combination is not in the .f2k");
            // Changes saved into a copy of it: read back as the model, and named as not proven.
            var copy = Path.Combine(Path.GetTempPath(), "cpm-safe203-" + Guid.NewGuid().ToString("N") + ".FDB");
            File.Copy(real, copy);
            try
            {
                var again = ProgramModelOpen.Open(copy).Model;
                var unchanged = EdbSave.Save(copy, again, copy);
                Check(unchanged.Refused.Count == 0, "unchanged: " + string.Join("; ", unchanged.Refused.Take(4)));
                again.LoadPatterns.Add(new() { Name = "CPM SDL", Type = "Super Dead" });
                again.Combos.Add(new() { Name = "CPM U1", Lines = [["TYPE", "\"Linear Add\""], ["LOADCASE", "\"" + again.LoadCases[0].Name + "\"", "SF", "1.4"]] });
                // A beam and a floor beside the model, a support, and another section on a beam: the model has no support and no column to copy.
                var beam = again.LineAssigns.First(x => x.Section is not null && again.Lines.First(l => l.Label == x.Label).Kind == CsiProMax.Model.LineKind.Beam);
                var floor = again.AreaAssigns.First(x => x.Section is not null && again.Areas.First(o => o.Label == x.Label).Kind == CsiProMax.Model.AreaKind.Floor);
                var (x0, y0) = (again.Points.Max(p => p.X) + 100, again.Points.Max(p => p.Y) + 100);
                foreach (var (n, dx, dy) in new[] { ("99011", 0d, 0d), ("99012", 200, 0), ("99013", 200, 200), ("99014", 0, 200) }) again.Points.Add(new() { Name = n, X = x0 + dx, Y = y0 + dy });
                again.Lines.Add(new() { Label = "B9001", Kind = CsiProMax.Model.LineKind.Beam, PointI = "99011", PointJ = "99012" });
                again.LineAssigns.Add(new() { Label = "B9001", Story = beam.Story, Section = beam.Section, Extra = [.. beam.Extra.Select(l => l.ToList())] });
                again.Areas.Add(new() { Label = "F9001", Kind = CsiProMax.Model.AreaKind.Floor, PointNames = ["99011", "99012", "99013", "99014"], StoriesBelow = [0, 0, 0, 0] });
                again.AreaAssigns.Add(new() { Label = "F9001", Story = floor.Story, Section = floor.Section, Extra = [.. floor.Extra.Select(l => l.ToList())] });
                again.PointAssigns.First(p => p.Restraint is null).Restraint = "UX UY UZ";
                floor.Section = again.ShellSections.First(x => x.Get("PROPTYPE") == "Slab" && x.Name != floor.Section).Name;
                beam.Section = again.FrameSections.First(f => f.Name != beam.Section).Name;
                var saved = EdbSave.Save(copy, again, copy);
                Check(saved.Written, "not saved: " + string.Join("; ", saved.Refused.Take(6)));
                Check(EdbSave.NotProvenSaid(saved.Edits, "SAFE", saved.Unproven).Contains("CPM SDL", StringComparison.Ordinal), "the change is not said to be not proven");
                Check(ProgramModelOpen.Open(copy).Model.Combos.Count == again.Combos.Count, "the combinations after the save");
            }
            finally { File.Delete(copy); }
            Check(opened.Model.LoadPatterns.Count > 0 && opened.Model.LoadCases.Count > 0, "loads");
        });
    }
}
