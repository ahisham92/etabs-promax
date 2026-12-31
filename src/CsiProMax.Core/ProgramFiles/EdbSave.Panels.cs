using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Slab panels and support lines in the program's own file (EdbEdits.Panels.cs, 2026-12-24): read into the model the Engine
/// opens, written as steps said to be not proven, and read back. A model with neither is written exactly as before.
/// </summary>
public static partial class EdbSave
{
    /// <summary>True when the file names one of their records (its name after its length), looked up in its bytes as HoldsSlabRebar does.</summary>
    static bool HoldsPanels(ProgramFile file) => EdbEdits.PanelRecords.Any(r => file.Data.AsSpan().IndexOf(System.Text.Encoding.ASCII.GetBytes((char)r.Class.Length + r.Class)) >= 0);

    static bool AnyPanel(StructuralModel m) => PanelObjects.Kinds.Any(k => k.Plan && PanelObjects.All(m, k).Count > 0);

    /// <summary>Writes the program's file at <paramref name="path"/> to <paramref name="output"/> without its slab panel and support line
    /// records; false, with nothing written, when it holds none.</summary>
    public static bool WithoutPanels(string path, string output)
    {
        var file = ProgramFile.Read(path);
        if (!HoldsPanels(file)) return false;
        var records = ProgramModel.Open(file);
        if (!EdbEdits.TakePanelsOut(records)) return false;
        records.Write(output);
        return true;
    }

    /// <summary>True when the file at <paramref name="path"/> is one whose slab panels and support lines are kept as its program does (ETABS).</summary>
    public static bool PanelsProven(string path) => File.Exists(path) && ProgramFile.Read(path).Program.StartsWith("ETABS", StringComparison.Ordinal);

    /// <summary>The kinds the file at <paramref name="path"/> has a place for; it is only read for a model that has any.</summary>
    public static IReadOnlySet<string> PanelPlaces(StructuralModel model, string path)
    {
        if (!PanelsKept.Lines(model).Any() || !File.Exists(path)) return new HashSet<string>();
        return EdbEdits.PanelPlaces(ProgramModel.Open(path));
    }

    /// <summary>Puts the file's own slab panels and support lines into the model read from it.</summary>
    public static void TakePanels(StructuralModel model, ProgramModel records)
    {
        if (!HoldsPanels(records.File)) return;
        foreach (var p in EdbEdits.Panels(records, model))
            try { PanelObjects.Set(model, PanelObjects.Of(p.Kind), p.Name, p.Story, p.Points, "", 0, p.Layer); }
            catch (ArgumentException) { } // a record the Engine can't keep is left in the file as it is
    }

    /// <param name="layer">A support line's layer; null where the file has no place for it (SAFE's, which is kept beside it).</param>
    static string PanelKey(string kind, string name, string story, IEnumerable<double[]> points, string? layer) =>
        $"{PanelObjects.Of(kind).Word} {name} on {story}: {string.Join("; ", points.Select(p => $"{E2kText.Number(Math.Round(p[0], 5) + 0.0)},{E2kText.Number(Math.Round(p[1], 5) + 0.0)}"))}{(layer is null ? "" : $", layer {layer}")}";

    static string PanelKey(string kind, PanelObjects.Item o, bool layers) => PanelKey(kind, o.Name, o.Story, o.Points, layers && kind == "support_line" ? o.Layer : null);

    static void PanelPlan(StructuralModel before, StructuralModel target, ProgramFile file, List<(string What, Action<EdbEdits> Step)> plan, List<string> edits)
    {
        if (!HoldsPanels(file) && !AnyPanel(target)) return;
        var records = ProgramModel.Open(file);
        var (guessed, mark) = (EdbEdits.GuessedPanels(records), EdbEdits.PanelsProven(records) ? "" : NotProvenMark);
        foreach (var key in EdbEdits.PanelPlaces(records))
        {
            var kind = PanelObjects.Of(key);
            var (was, now) = (PanelObjects.All(before, kind), PanelObjects.All(target, kind));
            // A deleted one goes before the save's other steps, so its story can go after it.
            foreach (var o in was.Where(o => !now.Exists(n => n.Name == o.Name)))
            {
                var what = $"{kind.Word} {o.Name} deleted";
                plan.Insert(0, (what, e => e.DeletePanel(key, o.Name)));
                edits.Add(what);
            }
            var first = plan.Count;
            foreach (var o in now)
            {
                var had = was.Find(w => w.Name == o.Name);
                if (had is not null && PanelKey(key, had, mark == "") == PanelKey(key, o, mark == "") && !guessed.Contains(key + "|" + o.Name)) continue;
                var what = $"{kind.Word} {o.Name} {(had is null ? "drawn" : "changed")}{mark}";
                plan.Add((what, e => e.SetPanel(target, key, o)));
                edits.Add(what);
            }
            if (EdbEdits.PanelNamedTwice(records, key) && (plan.Count > first || was.Exists(o => !now.Exists(n => n.Name == o.Name)))) plan.Insert(0, ($"{kind.Word}s of one name named apart", e => e.NamePanelsApart(key)));
        }
    }

    /// <summary>The written file's slab panels and support lines against the Engine's, for the kinds the file has a place for.</summary>
    static IEnumerable<string> PanelDifferences(StructuralModel target, byte[] written)
    {
        var file = ProgramFile.Read(written);
        if (!HoldsPanels(file) && !AnyPanel(target)) yield break;
        var records = ProgramModel.Open(file);
        var places = EdbEdits.PanelPlaces(records);
        var back = EdbEdits.Panels(records, target).Select(p => PanelKey(p.Kind, p.Name, p.Story, p.Points, p.Layer)).Order(StringComparer.Ordinal).ToList();
        var want = places.SelectMany(k => PanelObjects.All(target, PanelObjects.Of(k)).Select(o => PanelKey(k, o, EdbEdits.PanelsProven(records)))).Order(StringComparer.Ordinal).ToList();
        if (!back.SequenceEqual(want)) yield return $"slab panels and support lines: the file reads back {string.Join(" / ", back)}, the Engine has {string.Join(" / ", want)}";
    }
}
