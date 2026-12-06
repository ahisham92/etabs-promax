using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// The Engine's own save into the .SDB it opened (Ahmed 2026-12-05: SAP2000 to the same end state as ETABS's
/// <see cref="EdbSaveTests"/>): the Engine's changes become the SAP2000 writer's edits, and the written file read back
/// must hold the Engine's tables. Needs SAP2000 26.3's own edit series 2 (CPM_SAP_EDITS2, the sap-edits-2 folder), which
/// is not in the public repo.
/// </summary>
static class SdbSaveTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        // New solids and tendons are refused by name, one line per kind, with every row of theirs taken as named; a tendon
        // the file had already is not new (every-command test 2026-12-06). New cable sections are written (kind M), so not here.
        yield return ("sdb save: new SAP2000 solids and tendons refused by name, a new cable section not", () =>
        {
            static Dictionary<string, string> R(params string[] kv) { var d = new Dictionary<string, string>(); for (var i = 0; i < kv.Length; i += 2) d[kv[i]] = kv[i + 1]; return d; }
            var was = new Dictionary<string, List<Dictionary<string, string>>>
            {
                ["CONNECTIVITY - TENDON"] = [R("Tendon", "7", "JointI", "1", "JointJ", "2")],
            };
            var now = new Dictionary<string, List<Dictionary<string, string>>>
            {
                ["CONNECTIVITY - TENDON"] = [R("Tendon", "7", "JointI", "1", "JointJ", "2"), R("Tendon", "1179", "JointI", "8240", "JointJ", "D1")],
                ["TENDON LAYOUT DATA 02 - SEGMENTS"] = [R("Tendon", "1179", "SegType", "LINEAR")],
                ["CONNECTIVITY - SOLID"] = [R("Solid", "1", "Joint1", "D1"), R("Solid", "2", "Joint1", "D5")],
                ["SOLID PROPERTY ASSIGNMENTS"] = [R("Solid", "1", "SolidProp", "SOLID1"), R("Solid", "2", "SolidProp", "SOLID1")],
                ["CABLE SECTION DEFINITIONS"] = [R("CableSect", "CAB1", "Material", "A416Gr270")],
            };
            var refused = new List<string>();
            var named = new List<string>();
            SdbSave.NewObjects(was, now, refused, (t, r) => named.Add(t + "|" + r.GetValueOrDefault("Tendon", r.GetValueOrDefault("Solid", r.GetValueOrDefault("CableSect", "")))));
            Check(refused.Count == 2, "one line per kind: " + string.Join(" | ", refused));
            Check(refused.Any(x => x.StartsWith("new solids 1, 2 are not written into the .SDB", StringComparison.Ordinal) && x.Contains("SAP2000 26.3 save of a solid drawn")), "the solids by name: " + string.Join(" | ", refused));
            Check(refused.Any(x => x.StartsWith("new tendon 1179 is not written", StringComparison.Ordinal)) && !refused.Any(x => x.Contains("tendon 7")), "the new tendon only: " + string.Join(" | ", refused));
            Check(!refused.Any(x => x.Contains("cable")), "the cable section is written, not refused: " + string.Join(" | ", refused));
            Check(named.Contains("TENDON LAYOUT DATA 02 - SEGMENTS|1179") && named.Contains("SOLID PROPERTY ASSIGNMENTS|2") && !named.Contains("CABLE SECTION DEFINITIONS|CAB1"), "their rows taken as named: " + string.Join(", ", named));
        });

        var folder = Environment.GetEnvironmentVariable("CPM_SAP_EDITS2");
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) yield break;
        string Sdb(string name) => Path.Combine(folder, name + ".sdb");
        string Out(string name) => Path.Combine(Path.GetTempPath(), "cpm-sdbsave-" + name + ".sdb");

        yield return ("sdb save: a .SDB opened and saved unchanged writes nothing", () =>
        {
            var model = SdbSave.Open(Sdb("A00-start"));
            var r = SdbSave.Save(Sdb("A00-start"), model, Out("same"));
            Check(!r.Written && r.Refused.Count == 0 && r.Edits.Count == 0, "unchanged: " + string.Join("; ", r.Refused.Concat(r.Edits)));
        });

        // Each step of SAP2000's own series, as the Engine would hold it: the model of the next save written into the one
        // before must read back as SAP2000's own save.
        foreach (var (from, to) in new[] { ("A00-start", "A01-add-joint"), ("A01-add-joint", "A02-add-frame"), ("A02-add-frame", "A03-add-area"),
                     ("A03-add-area", "A04-move-joint"), ("A04-move-joint", "A05-delete-frame"), ("A05-delete-frame", "A06a-pattern-AAA"),
                     ("A06a-pattern-AAA", "A06b-pattern-ZZZ"), ("A06b-pattern-ZZZ", "A07a-dist-load-frame32"), ("A07a-dist-load-frame32", "A07b-dist-load-frame33"),
                     ("B00-pile-26", "B01-pile26-add-frame"), ("B00-pile-26", "B02-pile26-add-joint") })
            yield return ($"sdb save: {to} written into {from} reads back as SAP2000 saved it", () =>
            {
                var output = Out(to);
                var r = SdbSave.Save(Sdb(from), SdbSave.Open(Sdb(to)), output);
                Check(r.Written, "not written: " + string.Join("; ", r.Refused) + " | edits: " + string.Join("; ", r.Edits));
                var diff = SdbSave.Differences(SdbSave.Tables(SdbSave.Open(output)), SdbSave.Tables(SdbSave.Open(Sdb(to))));
                Check(diff.Count == 0, "differs from SAP2000's save: " + string.Join("; ", diff.Take(6)));
                File.Delete(output);
            });

        yield return ("sdb save: Engine changes (pattern, frame section) are written and read back as the Engine has them", () =>
        {
            var source = Sdb("A07b-dist-load-frame33");
            var model = SdbSave.Open(source);
            model.LoadPatterns.Add(new LoadPattern { Name = "ENGINE LIVE", Type = "Live", SelfWeight = 0 });
            var beam = model.LineAssigns.First(a => a.Section is not null && model.LineAssigns.Any(b => b.Section is not null && b.Section != a.Section));
            beam.Section = model.LineAssigns.First(b => b.Section is not null && b.Section != beam.Section).Section;
            var output = Out("engine");
            var r = SdbSave.Save(source, model, output);
            Check(r.Written, "not written: " + string.Join("; ", r.Refused) + " | edits: " + string.Join("; ", r.Edits));
            var back = SdbSave.Open(output);
            Check(back.LoadPatterns.Any(p => p.Name == "ENGINE LIVE"), "pattern read back");
            Check(SdbSave.Differences(SdbSave.Tables(back), SdbSave.Tables(r.Saved!)).Count == 0, "read back differs");
            if (Environment.GetEnvironmentVariable("CPM_SDBSAVE_KEEP") is { Length: > 0 } keep)
            {
                File.Copy(output, Path.Combine(keep, "engine-save.sdb"), overwrite: true);
                File.WriteAllLines(Path.Combine(keep, "engine-save.edits.txt"), r.Edits);
            }
            File.Delete(output);
        });

        yield return ("sdb save: the Engine opens a .SDB itself and Save writes its changes into that .SDB", () =>
        {
            var work = Out("engine-open");
            File.Copy(Sdb("A07b-dist-load-frame33"), work, overwrite: true);
            var opened = CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read by CSI ProMax itself");
            Check(opened.Model.Target == "sap2000" && opened.Model.OpenedFrom?.Path == Path.GetFullPath(work), "opened from");
            Check(opened.Model.ProgramVersion.StartsWith("26"), "version " + opened.Model.ProgramVersion);
            var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs(opened.Model);
            engine.Model.LoadPatterns.Add(new LoadPattern { Name = "ENGINE SAVE", Type = "Live", SelfWeight = 0 });
            engine.Save();
            Check(engine.Path.Length == 0 && engine.LastSave.Contains("change"), "saved: " + engine.LastSave);
            var back = SdbSave.Open(work);
            Check(back.LoadPatterns.Any(p => p.Name == "ENGINE SAVE"), "pattern in the file");
            engine.Save();
            Check(engine.LastSave.Contains("nothing to save"), "second save: " + engine.LastSave);
            // A change the writer does not make: nothing written, no .s2k beside it, the refusal said.
            engine.Model.LoadPatterns.RemoveAt(0);
            var bytes = File.ReadAllBytes(work);
            try { engine.Save(); throw new Exception("saved a deleted pattern"); }
            catch (CsiProMax.Assistant.Etabs.EtabsException ex) { Check(ex.Message.Contains("deleting load pattern"), ex.Message); }
            Check(File.ReadAllBytes(work).SequenceEqual(bytes) && !File.Exists(Path.ChangeExtension(work, ".s2k")), "file unchanged, no text file");
            File.Delete(work);
        });

        yield return ("sdb save: an Engine run in the file's own version takes the edits into a copy of the .SDB", () =>
        {
            var model = SdbSave.Open(Sdb("B00-pile-26"));
            // A Live pattern: a new Dead pattern's design limit-state entry was not in a save, so the writer refuses it on
            // a model with limit-state case lists (sap-cmd2, 2026-12-06).
            model.LoadPatterns.Add(new LoadPattern { Name = "ENGINE RUN", Type = "Live", SelfWeight = 0 });
            var copy = Out("run-copy");
            var (path, lines) = CsiProMax.Assistant.Tools.EngineRun.EditIntoCopy(CsiProMax.Assistant.Etabs.CsiProgram.Sap2000, Sdb("B00-pile-26"), model, copy);
            Check(path == copy && lines.Count == 1, "not written: " + string.Join("; ", lines));
            Check(SdbSave.Open(copy).LoadPatterns.Any(p => p.Name == "ENGINE RUN"), "pattern in the copy");
            if (Environment.GetEnvironmentVariable("CPM_SDBSAVE_KEEP") is { Length: > 0 } keep) File.Copy(copy, Path.Combine(keep, "engine-run-copy-pile.sdb"), overwrite: true);
            File.Delete(copy);
        });

        yield return ("sdb save: a change the writer does not make is named and nothing is written", () =>
        {
            var model = SdbSave.Open(Sdb("A07b-dist-load-frame33"));
            model.LoadPatterns.RemoveAt(model.LoadPatterns.Count - 1);
            var output = Out("refused");
            File.Delete(output);
            var r = SdbSave.Save(Sdb("A07b-dist-load-frame33"), model, output);
            Check(!r.Written && r.Refused.Any(x => x.Contains("deleting load pattern")), "refusal: " + string.Join("; ", r.Refused));
            Check(!File.Exists(output), "a file was written");
        });
    }
}

/// <summary>Coverage of the Engine's save: every one-change save SAP2000 26.3 made from one base model (CPM_SAP_SWEEP: a
/// folder with 00-base.sdb and the saves), written into the base by the Engine; prints what is written and what refused.</summary>
static class SdbSaveSweep
{
    public static IEnumerable<(string, Action)> All()
    {
        // CPM_SAP_SWEEP: base.sdb pairs with its folder, "base1.sdb;folder1|base2.sdb;folder2".
        foreach (var pair in (Environment.GetEnvironmentVariable("CPM_SAP_SWEEP") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
        var b = pair.Split(';')[0];
        var folder = pair.Split(';')[1];
        yield return ($"sdb save sweep: SAP2000's one-change saves written into {Path.GetFileName(b)}", () =>
        {
            static Dictionary<string, List<Dictionary<string, string>>> Of(string path) => CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(path)).Text);
            var baseTables = Of(b);
            int written = 0, same = 0, refused = 0;
            foreach (var f in Directory.GetFiles(folder, "*.sdb").Where(f => !Path.GetFullPath(f).Equals(Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase)).OrderBy(f => f))
            {
                var name = Path.GetFileNameWithoutExtension(f);
                try
                {
                    var target = Of(f);
                    if (SdbSave.Differences(baseTables, target).Count == 0) { same++; continue; }
                    var output = Path.Combine(Path.GetTempPath(), "cpm-sweep.sdb");
                    var r = SdbSave.Save(b, target, output);
                    if (r.Written) { written++; Console.WriteLine($"  W {name}: {string.Join("; ", r.Edits.Where(e => !e.StartsWith("results")))}"); }
                    else { refused++; Console.WriteLine($"  R {name}: {string.Join(" | ", r.Refused.Take(4))}"); }
                }
                catch (Exception e) { refused++; Console.WriteLine($"  E {name}: {e.Message}"); }
            }
            Console.WriteLine($"  sweep: {written} written, {refused} refused, {same} no table change");
        });
        }
    }
}
