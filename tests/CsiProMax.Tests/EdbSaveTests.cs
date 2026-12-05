using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// The Engine's own save into the .EDB it opened (Ahmed 2026-12-05 "proceed accordingly"): Engine changes become the
/// writer's edits, and the written file read back must be the Engine's model. Needs Ahmed's run copy (CPM_BIG_TEST,
/// as <see cref="EdbEditsBigTestTests"/>), which is not in the public repo.
/// </summary>
static class EdbSaveTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        // SAFE's .FDB the same way (Ahmed 2026-12-05): opened by CSI ProMax itself, saved into itself only once SAFE's own
        // saves prove the writer (EdbEdits.SafeProven); until then refused by name, and the text file is saved instead.
        yield return ("fdb save: SAFE's file is opened only by CSI ProMax itself and written only once SAFE's saves prove the writer", () =>
        {
            var path = Path.Combine(Path.GetTempPath(), "cpm-fdbsave-" + Guid.NewGuid().ToString("N") + ".fdb");
            var data = new MemoryStream();
            foreach (var t in new[] { "SAFE", "23.01", "22.7.0" }) { data.WriteByte(16); data.Write(System.Text.Encoding.ASCII.GetBytes(t.PadRight(16))); }
            File.WriteAllBytes(path, new ProgramFile { Program = "SAFE", Version = "23.01", Version2 = "22.7.0", Data = data.ToArray() }.Write());
            var was = EdbEdits.SafeProven;
            try
            {
                Check(EdbEdits.Writes("ETABS           ") && !EdbEdits.Writes("SAFE            ") && !EdbEdits.Writes("SAP2000         "), "the writer takes SAFE before its saves prove it");
                var r = EdbSave.Save(path, new StructuralModel(), path + ".out.fdb");
                Check(!r.Written && r.Refused.Count == 1 && r.Refused[0].Contains("SAFE's own saves", StringComparison.Ordinal) && !File.Exists(path + ".out.fdb"), "SAFE's file not refused by name: " + string.Join("; ", r.Refused));
                EdbEdits.SafeProven = true;
                Check(EdbEdits.Writes("SAFE            ") && !EdbEdits.Writes("SAP2000         "), "the switch does not turn SAFE's writer on");
                EdbEdits.SafeProven = false;
                Check(CsiProMax.Assistant.Etabs.ProgramModelOpen.Takes(path) && CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(path) is null, "a .fdb is not taken, or a file with no model was read");
                try { CsiProMax.Assistant.Etabs.ProgramModelOpen.Open(path); Check(false, "a SAFE file CSI ProMax cannot read went to a hidden program window"); }
                catch (CsiProMax.Assistant.Etabs.EtabsException ex) { Check(ex.Message.Contains(".f2k", StringComparison.Ordinal), "the refusal does not say to open its .f2k: " + ex.Message); }
                var root = SourceText.Root();
                var offline = File.ReadAllText(Path.Combine(root, "src/CsiProMax.Assistant/Etabs/OfflineEtabs.cs"));
                Check(offline.Contains("\".fdb\" when Model.Target is \"safe\" => CsiProgram.Safe", StringComparison.Ordinal) && offline.Contains("OpenIn(from.Path, own)", StringComparison.Ordinal), "Save does not write a SAFE model into its .FDB");
                var run = File.ReadAllText(Path.Combine(root, "src/CsiProMax.Assistant/Tools/EngineRun.cs"));
                Check(run.Contains("program == CsiProgram.Safe && CsiProMax.ProgramFiles.EdbEdits.SafeProven", StringComparison.Ordinal), "a SAFE run does not take the edits into a copy of its .FDB once proven");
            }
            finally { EdbEdits.SafeProven = was; File.Delete(path); }
        });

        var folder = Environment.GetEnvironmentVariable("CPM_BIG_TEST");
        if (string.IsNullOrEmpty(folder)) yield break;
        var copy = Path.Combine(folder, "models", "run-copy.EDB");
        string Out(string name) => Path.Combine(Path.GetTempPath(), "cpm-edbsave-" + name + ".EDB");

        yield return ("edb save: the run copy opened and saved unchanged writes nothing", () =>
        {
            var model = EdbSave.Open(copy);
            var r = EdbSave.Save(copy, model, Out("same"));
            Check(!r.Written && r.Refused.Count == 0 && r.Edits.Count == 0, "unchanged: " + string.Join("; ", r.Refused.Concat(r.Edits)));
        });

        yield return ("edb save: Engine changes on the run copy are written and read back as the Engine has them", () =>
        {
            var model = EdbSave.Open(copy);
            model.LoadPatterns.Add(new LoadPattern { Name = "ENGINE LIVE", Type = "Live", SelfWeight = 0 });
            var linear = model.Combos.First(c => c.Lines.Any(l => E2kText.Value(l, "TYPE") is { } t && t.Contains("Linear Add")) && c.Lines.Any(l => E2kText.Value(l, "LOADCASE") is not null));
            model.Combos.Add(new LoadCombo { Name = "ENGINE COMBO", Lines = linear.Lines.Select(l => E2kText.Value(l, "TYPE") is not null ? new List<string> { "TYPE", "\"Linear Add\"" } : l.ToList()).ToList() });
            var beam = model.LineAssigns.First(a => model.LineAssigns.Any(b => b.Section != a.Section && b.Section is not null));
            var other = model.LineAssigns.First(b => b.Section != beam.Section && b.Section is not null).Section;
            beam.Section = other;
            var output = Out("changed");
            var r = EdbSave.Save(copy, model, output);
            Check(r.Written, "not written: " + string.Join("; ", r.Refused));
            Check(r.Edits.Count(e => !e.StartsWith("results cleared")) == 3, "edits: " + string.Join("; ", r.Edits));
            var back = EdbSave.Open(output);
            Check(EdbSave.Differences(back, r.Saved!).Count == 0 && back.LoadPatterns.Any(p => p.Name == "ENGINE LIVE"), "read back differs");
            // CPM_EDBSAVE_KEEP: a folder the written file is kept in, for the proof that ETABS opens it.
            if (Environment.GetEnvironmentVariable("CPM_EDBSAVE_KEEP") is { Length: > 0 } keep)
            {
                File.Copy(output, Path.Combine(keep, "run-copy-engine-save.EDB"), overwrite: true);
                File.WriteAllLines(Path.Combine(keep, "run-copy-engine-save.edits.txt"), r.Edits);
            }
            File.Delete(output);
        });

        yield return ("edb save: the Engine opens the run copy itself and Save writes its changes into that .EDB", () =>
        {
            var work = Out("engine-open");
            File.Copy(copy, work, overwrite: true);
            var opened = CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read by CSI ProMax itself");
            Check(opened.Model.OpenedFrom?.Path == Path.GetFullPath(work), "opened from");
            var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs(opened.Model);
            engine.Model.LoadPatterns.Add(new LoadPattern { Name = "ENGINE SAVE", Type = "Dead", SelfWeight = 0 });
            engine.Save();
            Check(engine.Path.Length == 0 && engine.LastSave.Contains("1 change"), "saved: " + engine.LastSave);
            var back = EdbSave.Open(work);
            Check(back.LoadPatterns.Any(p => p.Name == "ENGINE SAVE") && back.LoadCases.Any(c => c.Name == "ENGINE SAVE"), "pattern and its case in the file");
            // Saving again with no change writes nothing and refuses nothing (the case ETABS adds is the model's now).
            engine.Save();
            Check(engine.LastSave.Contains("nothing to save"), "second save: " + engine.LastSave);
            File.Delete(work);
        });

        yield return ("edb save: a change the writer does not make is named and nothing is written", () =>
        {
            var model = EdbSave.Open(copy);
            model.Combos.RemoveAt(0);
            var output = Out("refused");
            File.Delete(output);
            var r = EdbSave.Save(copy, model, output);
            Check(!r.Written && r.Refused.Any(x => x.Contains("deleting combination")), "refusal: " + string.Join("; ", r.Refused));
            Check(!File.Exists(output), "a file was written");
        });
    }
}
