using CsiProMax.Assistant.Tools;

/// <summary>A slab property the file has, changed in place by define_shell_type (0.4.115 every-option test: D600 and
/// SLAB200 refused as "a change the Engine has no step for"): slab type Slab to Drop, ShellThin to ShellThick, a new
/// thickness, one-way load distribution and two modifiers are written into the .EDB and read back as the Engine holds
/// them; saving the result again changes nothing. Needs CPM_EDB_SAMPLES (edits/00-base.EDB).</summary>
static class EdbSlabChangeTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is not { Length: > 0 } samples || !File.Exists(Path.Combine(samples, "edits", "00-base.EDB"))) yield break;
        foreach (var (what, json) in new[]
        {
            ("a drop panel, ShellThick, 300 thick, with modifiers", """{"name":"SLAB200","kind":"slab","slab_type":"Drop","modeling":"ShellThick","thickness":300,"material":"4000Psi","modifiers":{"M11MOD":0.25,"M22MOD":0.25}}"""),
            ("one-way load distribution", """{"name":"SLAB200","kind":"slab","slab_type":"Slab","modeling":"ShellThin","thickness":200,"material":"4000Psi","one_way":true}"""),
        })
            yield return ($"edb save: a slab property the file has, changed in place: {what}", () =>
            {
                var work = Path.Combine(Path.GetTempPath(), "cpm-slabchange-" + Guid.NewGuid().ToString("N") + ".EDB");
                var folder = Path.Combine(Path.GetTempPath(), "cpm-slabchange-" + Guid.NewGuid().ToString("N"));
                File.Copy(Path.Combine(samples, "edits", "00-base.EDB"), work); Directory.CreateDirectory(folder);
                try
                {
                    var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
                    engine.Replace(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work)!.Model, "");
                    var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, folder, engine);
                    ctx.Offer(HandModel.Tools.Values);
                    ctx.Call("define_shell_type", json);
                    var want = engine.Model.ShellSections.Single(s => s.Name == "SLAB200");
                    var said = engine.SaveIntoOpenedFile() ?? "";
                    if (!said.StartsWith("Saved", StringComparison.Ordinal)) throw new Exception("save: " + said);
                    var back = CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work)!.Model.ShellSections.Single(s => s.Name == "SLAB200");
                    foreach (var key in new[] { "SLABTYPE", "MODELINGTYPE", "SLABTHICKNESS", "ONEWAYLOADDIST", "M11MOD", "M22MOD" })
                        if (back.Get(key) != want.Get(key)) throw new Exception($"{key}: read back {back.Get(key)}, the Engine {want.Get(key)}");
                    var again = CsiProMax.ProgramFiles.EdbSave.Save(work, CsiProMax.ProgramFiles.EdbSave.Open(work), work + ".2.EDB");
                    if (again.Refused.Count > 0 || again.Edits.Count > 0) throw new Exception("second save: " + string.Join(" | ", again.Refused.Concat(again.Edits)));
                }
                finally { File.Delete(work); File.Delete(work + ".2.EDB"); Directory.Delete(folder, true); }
            });
    }
}
