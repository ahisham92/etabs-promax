using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Design > Steel Connection Design > Preferences, written into section 10's AutoDeskModel (EdbEdits.Connection.cs says
/// where each row is kept and what shows it). The rows ETABS's own saves show are proven (EdbEdits.ConnectionProven); the others
/// are found from the record's own names and the defaults of 135 files in inches, mm and m against the form's pictures, so
/// their steps say "not proven" (Ahmed 2026-12-23).
/// </summary>
public static partial class EdbSave
{
    const string ConnectionKept = "model|STEEL CONNECTION PREFERENCES";

    /// <summary>Puts the file's own preferences that are not the form's defaults into the model read from it, so the form shows
    /// them (2026-12-23: W30a opened with every default).</summary>
    public static void TakeConnection(StructuralModel model, ProgramModel records)
    {
        if (!records.File.Program.StartsWith("ETABS", StringComparison.Ordinal) || ModelUnits.LengthM(model.Units.Length) is not { } m || !(m > 0)) return; // ETABS itself
        var rows = EdbEdits.ConnectionPicked(records, m);
        if (rows.Count == 0) return;
        (model.Kept ??= new(StringComparer.OrdinalIgnoreCase))[ConnectionKept] =
            [.. rows.Select(r => new Dictionary<string, string>(StringComparer.Ordinal) { ["Group"] = r.Group, ["Item"] = r.Item, ["Value"] = r.Value })];
    }

    /// <summary>The connection rows the Engine set or changed: group, item, value (inches, as the Engine's form keeps them).</summary>
    static List<(string Group, string Item, string Value)> ConnectionChanges(StructuralModel was, StructuralModel now)
    {
        static Dictionary<(string, string), string> Map(StructuralModel m) => (m.Kept?.GetValueOrDefault(ConnectionKept) ?? [])
            .GroupBy(r => (r.GetValueOrDefault("Group") ?? "", r.GetValueOrDefault("Item") ?? "")).ToDictionary(g => g.Key, g => g.Last().GetValueOrDefault("Value") ?? "");
        var (a, b) = (Map(was), Map(now));
        return [.. b.Where(kv => a.GetValueOrDefault(kv.Key) != kv.Value).Select(kv => (kv.Key.Item1, kv.Key.Item2, kv.Value))];
    }

    /// <summary>The rows the Engine keeps that the file holds already, as after a save: they are no change, so they are not
    /// written and named again at every later save.</summary>
    static void ConnectionHeld(ProgramFile file, StructuralModel before, StructuralModel target)
    {
        if (target.Kept?.GetValueOrDefault(ConnectionKept) is not { Count: > 0 } rows || file.Program.StartsWith("SAFE", StringComparison.Ordinal)
            || ModelUnits.LengthM(target.Units.Length) is not { } m || !(m > 0)) return;
        var opened = ProgramModel.Open(file);
        var held = rows.Where(r => EdbEdits.ConnectionHolds(opened, r.GetValueOrDefault("Group") ?? "", r.GetValueOrDefault("Item") ?? "", r.GetValueOrDefault("Value") ?? "", m)).ToList();
        if (held.Count > 0) (before.Kept ??= new(StringComparer.OrdinalIgnoreCase))[ConnectionKept] = held;
    }

    /// <summary>The connection preferences of the .EDB a model was opened from (none for another file, or one that is gone). The file's lengths
    /// are in its own units, <paramref name="fileUnits"/> when the model is shown in others.</summary>
    public static List<(string Group, string Item, string Value)> ConnectionInFile(StructuralModel m, Units? fileUnits = null)
    {
        if (m.OpenedFrom?.Path is not { } path || !path.EndsWith(".edb", StringComparison.OrdinalIgnoreCase) || !File.Exists(path) || ModelUnits.LengthM((fileUnits ?? m.Units).Length) is not { } length || !(length > 0)) return [];
        try { return EdbEdits.ConnectionRows(ProgramModel.ReadOnly(ProgramFile.Read(path)), length); }
        catch (Exception x) when (x is IOException or InvalidDataException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>Whether the steel connection design of the .EDB a model was opened from picks this material by its name. The
    /// model's text does not say so, so deleting A992Fy50 on Ahmed's run copy was taken and then refused at the save (2026-12-23).</summary>
    public static bool ConnectionUsesMaterial(StructuralModel m, string material)
    {
        if (m.OpenedFrom?.Path is not { } path || !path.EndsWith(".edb", StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) return false;
        try { return EdbEdits.ConnectionMaterials(ProgramModel.ReadOnly(ProgramFile.Read(path))).Any(v => v.Text == material); }
        catch (Exception x) when (x is IOException or InvalidDataException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>
    /// A material the connection design names by its default (A992Fy50, 4000Psi) takes a new name: the default is no name of
    /// the model any more, so the preference is kept with the new name, as the renamed file reads (many renames, 2026-12-30:
    /// the unused materials then listed the plates' steel).
    /// </summary>
    internal static void ConnectionRenamed(StructuralModel m, IReadOnlyDictionary<string, string> names)
    {
        if (m.OpenedFrom?.Path is not { } path || !path.EndsWith(".edb", StringComparison.OrdinalIgnoreCase) || !File.Exists(path)
            || !EdbEdits.ConnectionDefaults.Any(d => names.ContainsKey(d.Value))) return;
        List<(string Group, string Item, string Value)> file;
        try { file = EdbEdits.ConnectionDefaultMaterials(ProgramModel.ReadOnly(ProgramFile.Read(path))); }
        catch (Exception x) when (x is IOException or InvalidDataException or UnauthorizedAccessException) { return; }
        var kept = m.Kept?.GetValueOrDefault(ConnectionKept) ?? [];
        var rows = file.Where(r => names.ContainsKey(r.Value) && !kept.Exists(k => k.GetValueOrDefault("Group") == r.Group && k.GetValueOrDefault("Item") == r.Item))
            .Select(r => new Dictionary<string, string>(StringComparer.Ordinal) { ["Group"] = r.Group, ["Item"] = r.Item, ["Value"] = names[r.Value] }).ToList();
        if (rows.Count > 0) (m.Kept ??= new(StringComparer.OrdinalIgnoreCase))[ConnectionKept] = [.. kept, .. rows];
    }

    /// <summary>The changed rows the file has no known place for, as the form names them.</summary>
    static List<string> ConnectionUnwritten(StructuralModel was, StructuralModel now) =>
        [.. ConnectionChanges(was, now).Where(c => !EdbEdits.ConnectionKnown(c.Group, c.Item, c.Value)).Select(c => $"{c.Group} {c.Item} \"{c.Value}\"".Trim())];

    /// <summary>Whether a combination is picked for the steel connection design, by its .e2k line (W30e).</summary>
    public static bool ConnectionDesign(LoadCombo c) => c.Lines.Any(l => E2kText.Value(l, "DESIGN") is { } d && E2kText.Unquote(d) == "Connection");

    static void ConnectionPlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do)
    {
        if (ModelUnits.LengthM(now.Units.Length) is not { } m || !(m > 0)) return;
        foreach (var (group, item, value) in ConnectionChanges(was, now))
        {
            if (!EdbEdits.ConnectionKnown(group, item, value)) continue;
            Do($"steel connection preferences: {group} {item} {value}{(EdbEdits.ConnectionProven(group, item) ? "" : NotProvenMark)}", e => e.SetConnectionPreference(group, item, value, m));
        }
    }
}
