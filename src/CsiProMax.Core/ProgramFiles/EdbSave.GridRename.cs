namespace CsiProMax.ProgramFiles;

/// <summary>
/// The first grid system renamed (define_grids system_name): written as ETABS 23.2 saved FS19 of 2026-12-16, its name
/// only (EdbEdits.GridRename.cs). A new name another system of the file already has stays refused.
/// </summary>
public static partial class EdbSave
{
    /// <summary>The file's systems with the first one given its new name, after the edit that renames it; null when the
    /// rename is refused.</summary>
    static List<(string Name, List<string> Extra)>? RenamedFirstSystem(List<(string Name, List<string> Extra)> a, List<(string Name, List<string> Extra)> b,
        Action<string, Action<EdbEdits>> Do, Action<string> No)
    {
        var (from, to) = (a[0].Name, b[0].Name);
        if (string.IsNullOrEmpty(from) || string.IsNullOrEmpty(to) || a.Skip(1).Any(x => x.Name == to) || b.Skip(1).Any(x => x.Name == from))
        { No($"renaming the first grid system {from} to {to}"); return null; }
        Do($"rename grid system {from} to {to}", e => e.RenameGridSystem(from, to));
        return [(to, a[0].Extra), .. a.Skip(1)];
    }
}
