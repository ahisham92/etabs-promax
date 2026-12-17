using CsiProMax.ProgramFiles;

/// <summary>A load case's form rows that say only what the case in the .EDB says (EtabsFormRoundTrip's CPM-LS and
/// CPM-RSE rows after define_load_case wrote the cases): the every-command run on 00-base of 2026-12-17 refused them
/// with the generic "the change is not one the Engine writes" text. The save now names the rows the file holds.</summary>
static class EdbHeldRowsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        // The program's own generic save built in (CI has it), and the small sample when it is on this machine.
        var files = new List<(string Name, Func<byte[]?> Bytes)> { ("the generic save", () => BlankFiles.For("etabs")) };
        foreach (var small in new[] { Environment.GetEnvironmentVariable("CPM_COMMANDS_MODEL") ?? "", "/tmp/models/etabs-small-00-base.EDB" })
            if (small.Length > 0 && File.Exists(small) && small.EndsWith(".EDB", StringComparison.OrdinalIgnoreCase)) { var s = small; files.Add((Path.GetFileName(s), () => File.ReadAllBytes(s))); break; }
        foreach (var (name, bytes) in files)
            yield return ($"edb save: a load case's form rows the .EDB already holds are named as held, never the generic refusal ({name})", () =>
            {
                if (bytes() is not { } b) return;
                var work = Path.Combine(Path.GetTempPath(), "cpm-held-" + Guid.NewGuid().ToString("N") + ".EDB");
                File.WriteAllBytes(work, b);
                try
                {
                    var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
                    engine.Replace((CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read")).Model, "");
                    var folder = Path.Combine(Path.GetTempPath(), "cpm-held-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
                    var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, folder, new CsiProMax.Assistant.Etabs.MemoryEtabs());
                    ctx.Link = engine; ctx.Offer(CsiProMax.Assistant.Tools.HandModel.Tools.Values);
                    var dead = engine.Model.LoadPatterns.FirstOrDefault(p => p.Type == "Dead")?.Name ?? engine.Model.LoadPatterns.First().Name;
                    ctx.Call("define_load_case", "{\"name\":\"CPM-LS\",\"type\":\"Linear Static\",\"loads\":[{\"pattern\":\"" + dead + "\",\"factor\":1.4}]}");
                    var first = engine.SaveIntoOpenedFile() ?? "";
                    Check(first.StartsWith("Saved", StringComparison.Ordinal), "the case was not written: " + first);
                    ctx.Call("define_table_rows", "{\"table\":\"Load Case Definitions - Linear Static\",\"name\":\"CPM-LS\",\"rows\":[{\"StiffType\":\"Preset P-Delta\",\"LoadType\":\"Load Pattern\",\"LoadName\":\"" + dead + "\",\"LoadSF\":\"1.4\"}]}");
                    var second = engine.SaveIntoOpenedFile() ?? "";
                    Check(second.Contains(CsiProMax.Assistant.Etabs.OfflineEtabs.HeldSaid) && second.Contains("Load Case Definitions - Linear Static (CPM-LS)"), "the rows' save: " + second);
                    // A row that says otherwise (another factor) is a change and is refused by name, not held.
                    ctx.Call("define_table_rows", "{\"table\":\"Load Case Definitions - Linear Static\",\"name\":\"CPM-LS\",\"rows\":[{\"StiffType\":\"Preset P-Delta\",\"LoadType\":\"Load Pattern\",\"LoadName\":\"" + dead + "\",\"LoadSF\":\"1.2\"}]}");
                    string third;
                    try { third = engine.SaveIntoOpenedFile() ?? ""; } catch (CsiProMax.Assistant.Etabs.EtabsException ex) { third = ex.Message; }
                    Check(!third.Contains(CsiProMax.Assistant.Etabs.OfflineEtabs.HeldSaid) && !third.Contains("is not one the Engine writes"), "a different factor: " + third);
                }
                finally { try { File.Delete(work); } catch (IOException) { } }
            });
    }
}
