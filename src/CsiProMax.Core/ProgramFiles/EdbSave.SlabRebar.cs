using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Slab rebar objects (draw_slab_rebar) in SAFE 20.1's own file (EdbEdits.SlabRebar.cs, Ehab's four saves of 2026-12-20/21):
/// read into the model the Engine opens, written as steps, and read back from the written file against the Engine's.
/// </summary>
public static partial class EdbSave
{
    /// <summary>Puts a SAFE 20.1 file's slab rebar objects into the model read from it.</summary>
    public static void TakeSlabRebars(StructuralModel model, ProgramModel records)
    {
        if (!EdbEdits.IsSafe20File(records) && !Safe227Records.Is(records.File.Program, records.Version)) return;
        // Read as SAFE's model, which takes SAFE's own negative vertical offset (the file read for a save has no target yet).
        var was = model.Target;
        model.Target = ProgramOptions.Safe;
        try
        {
            foreach (var b in EdbEdits.Safe20SlabRebars(records, model))
                try { SlabDefs.SetSlabRebar(model, b); }
                catch (ArgumentException) { } // a record the Engine can't keep is left in the file as it is
        }
        finally { model.Target = was; }
    }

    static string RebarKey(SlabDefs.SlabRebar b) => string.Join("|", SlabDefs.SlabRebarRows(b).Geometry.Concat(SlabDefs.SlabRebarRows(b).Bars).OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value));

    /// <summary>The slab rebar objects drawn, changed or deleted in the Engine, as steps on a SAFE 20.1 file.</summary>
    static void SlabRebarPlan(StructuralModel before, StructuralModel target, List<(string What, Action<EdbEdits> Step)> plan, List<string> edits, List<string> refused)
    {
        var was = SlabDefs.SlabRebars(before).ToDictionary(b => b.Name, StringComparer.Ordinal);
        var now = SlabDefs.SlabRebars(target);
        foreach (var name in was.Keys.Where(n => !now.Exists(b => b.Name == n)).ToList())
        {
            var what = $"slab rebar {name} deleted";
            plan.Add((what, e => e.DeleteSafe20SlabRebar(name)));
            edits.Add(what);
        }
        foreach (var b in now)
        {
            if (was.TryGetValue(b.Name, out var old) && RebarKey(old) == RebarKey(b)) continue;
            var what = $"slab rebar {b.Name} {(old is null ? "drawn" : "changed")}";
            if (EdbEdits.Safe20SlabRebarRefusal(target, b) is { } why) { refused.Add($"{what}: {why}"); continue; }
            plan.Add((what, e => e.SetSafe20SlabRebar(target, b)));
            edits.Add(what);
        }
    }

    /// <summary>The written file's slab rebar objects against the Engine's.</summary>
    static IEnumerable<string> SlabRebarDifferences(StructuralModel target, byte[] written)
    {
        var file = ProgramModel.Open(ProgramFile.Read(written));
        var back = EdbEdits.Safe20SlabRebars(file, target).Select(RebarKey).Order(StringComparer.Ordinal).ToList();
        var want = SlabDefs.SlabRebars(target).Select(RebarKey).Order(StringComparer.Ordinal).ToList();
        if (!back.SequenceEqual(want)) yield return "slab rebar: the file reads back " + string.Join("; ", back) + ", the Engine has " + string.Join("; ", want);
    }
}
