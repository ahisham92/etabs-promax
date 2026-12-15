using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>An area deleted whose corner joint is restrained and used by nothing else (Engine command test on 00-base,
/// rerun 2026-12-15: delete_objects refused wall W1, "corner joint 35 would be left alone with a restraint"). ETABS's
/// delete takes an object's lone joints (R38) with their restraint (R39, a column's base): a wall drawn on its own at the
/// first story with fixed base corners, then deleted, is written, its restrained corners go with it, the model's own
/// restraints stay, and a second save changes nothing. Needs CPM_TONIGHT (tonight's results; the base is
/// bases/00-base.EDB beside them).</summary>
static class EdbRestrainedCornerTests
{
    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_TONIGHT") is not { Length: > 0 } tonight || Path.Combine(tonight, "..", "bases", "00-base.EDB") is not { } path || !File.Exists(path)) yield break;
        yield return ("edb save: a wall deleted with restrained corners nothing else uses takes the joints and their restraints (00-base)", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-restrained-corner-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var work = Path.Combine(folder, "w.EDB");
                File.Copy(path, work);
                var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
                engine.Replace(CsiProMax.Assistant.Etabs.ProgramModelOpen.ReadItself(work)!.Model, "");
                var ctx = new CsiProMax.Assistant.FieldContext(CsiProMax.Assistant.Etabs.CsiProgram.Etabs, folder, engine);
                ctx.Offer(HandModel.Tools.Values);
                static int Restraints(StructuralModel m) => m.PointAssigns.Count(a => a.Restraint is { Length: > 0 });
                var before = Restraints(EdbSave.Open(work));
                var first = engine.Model.Stories[1].Name;
                var walls = engine.Areas().Select(x => x.Name).ToHashSet();
                ctx.Call("add_walls", $$"""{"lines":[[-5000,-3000,-2000,-3000]],"stories":["{{first}}"],"section":"Wall1"}""");
                var wall = engine.Areas().Single(x => !walls.Contains(x.Name)).Name;
                ctx.Call("set_supports", """{"type":"fixed","at_base":true}""");
                Save(engine, "the wall and its fixed base");
                var drawn = Restraints(EdbSave.Open(work));
                if (drawn != before + 2) throw new Exception($"restrained joints {before} in the base, {drawn} with the wall");
                ctx.Call("delete_objects", $$"""{"areas":["{{wall}}"]}""");
                Save(engine, "the wall deleted");
                var back = EdbSave.Open(work);
                if (back.AreaAssigns.Count != EdbSave.Open(path).AreaAssigns.Count) throw new Exception($"wall {wall} is still there");
                if (Restraints(back) != before) throw new Exception($"restrained joints {before} in the base, {Restraints(back)} after the delete");
                var again = EdbSave.Save(work, back, work + ".2.EDB");
                if (again.Refused.Count > 0 || again.Edits.Count > 0) throw new Exception("second save: " + string.Join(" | ", again.Refused.Concat(again.Edits)));
            }
            finally { Directory.Delete(folder, true); }
        });
    }

    static void Save(CsiProMax.Assistant.Etabs.OfflineEtabs engine, string what)
    {
        var said = engine.SaveIntoOpenedFile() ?? "";
        if (!said.StartsWith("Saved", StringComparison.Ordinal)) throw new Exception(what + ": " + said);
    }
}
