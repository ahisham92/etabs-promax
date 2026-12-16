using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Grid systems in the .EDB (forms thread 2026-12-14, Define > Grid System Data): a new system (cartesian, or cylindrical
/// as E7's G4), a copy of one, a system
/// deleted, and a system's origin, rotation, bubble size and story range (GRIDSYSTEM UX, UY, RZ, BUBBLESIZE, TOPSTORY,
/// BOTTOMSTORY, as ETABS's E4 .e2k of 2026-12-14 wrote them), written by EdbEdits.Grids. The lines of a new system are
/// added after it by GridPlan, unless the system is a copy of one the file has (the same lines): then the copy brings them.
/// </summary>
public static partial class EdbSave
{
    static readonly string[] GridSystemWords = ["TYPE", "UX", "UY", "RZ", "BUBBLESIZE", "TOPSTORY", "BOTTOMSTORY"];

    static List<(string Name, List<string> Extra)> Systems(StructuralModel m) =>
        [(m.GridSystem, m.GridSystemExtra), .. m.MoreGridSystems.Select(g => (g.Name, g.Extra))];

    static string? Word(List<string> extra, string key)
    {
        var at = extra.FindIndex(t => t.Equals(key, StringComparison.OrdinalIgnoreCase));
        return at >= 0 && at + 1 < extra.Count ? E2kText.Unquote(extra[at + 1]) : null;
    }

    static double Num(List<string> extra, string key) => E2kText.TryNumber(Word(extra, key), out var v) ? v : 0;

    static string GridLinesKey(StructuralModel m, string system, bool first) => string.Join(" | ", m.Grids
        .Where(g => first ? string.IsNullOrEmpty(g.System) || g.System == system : g.System == system)
        .Select(g => $"{g.Label} {g.Direction} {E2kText.Number(g.Coordinate)} {string.Join(" ", g.Extra)}"));

    /// <summary>The edits for grid systems; returns the systems whose lines are written here (copies) or gone with them
    /// (deleted), for GridPlan to leave alone.</summary>
    static HashSet<string> GridSystemPlan(StructuralModel was, StructuralModel now, Action<string, Action<EdbEdits>> Do, Action<string> No)
    {
        var handled = new HashSet<string>(StringComparer.Ordinal);
        List<(string Name, List<string> Extra)>? a = Systems(was);
        var b = Systems(now);
        if (a[0].Name != b[0].Name) a = RenamedFirstSystem(a, b, Do, No); // EdbSave.GridRename.cs
        if (a is null) return handled;
        // New systems first, so a copy is of the system as the file has it, before this save changes that one.
        var olds = new Dictionary<string, List<string>>();
        foreach (var (name, extra) in b)
        {
            var unknown = extra.Where((t, i) => i % 2 == 0 && !GridSystemWords.Contains(t.ToUpperInvariant())).ToList();
            if (unknown.Count > 0 || extra.Count % 2 != 0) { No($"grid system {name} words {string.Join(" ", extra)}"); continue; }
            var type = (Word(extra, "TYPE") ?? "CARTESIAN").ToUpperInvariant();
            if (type is not ("CARTESIAN" or "CYLINDRICAL")) { No($"grid system {name} of type {type}"); continue; }
            var old = a.FirstOrDefault(x => x.Name == name);
            if (old.Name is not null && (Word(old.Extra, "TYPE") ?? "CARTESIAN").ToUpperInvariant() != type) { No($"grid system {name} made {type.ToLowerInvariant()} (ETABS keeps a system's type; add a new one)"); continue; }
            if (old.Name is null)
            {
                // A copy: the same lines as a system the file has (ETABS's Add Copy, G3 of E4).
                var lines = GridLinesKey(now, name, false);
                var like = a.Select((x, i) => (x.Name, i)).FirstOrDefault(x => lines.Length > 0 && GridLinesKey(was, x.Name, x.i == 0) == lines).Name;
                if (like is not null) { Do($"add grid system {name} as a copy of {like}", e => e.AddGridSystem(name, like)); handled.Add(name); }
                else Do($"add {type.ToLowerInvariant()} grid system {name}", e => e.AddGridSystem(name, null, type == "CYLINDRICAL"));
                old = (name, like is null ? [] : a.First(x => x.Name == like).Extra);
            }
            olds[name] = old.Extra;
        }
        foreach (var (name, extra) in b.Where(x => olds.ContainsKey(x.Name)))
        {
            var old = (Name: name, Extra: olds[name]);
            var (ux, uy, rz) = (Num(extra, "UX"), Num(extra, "UY"), Num(extra, "RZ"));
            if (ux != Num(old.Extra, "UX") || uy != Num(old.Extra, "UY") || rz != Num(old.Extra, "RZ"))
                Do($"grid system {name}: origin {E2kText.Number(ux)},{E2kText.Number(uy)}, rotation {E2kText.Number(rz)}", e => e.SetGridSystemPlace(name, ux, uy, rz));
            var bubble = Num(extra, "BUBBLESIZE");
            if (bubble != 0 && bubble != Num(old.Extra, "BUBBLESIZE")) Do($"grid system {name}: bubble size {E2kText.Number(bubble)}", e => e.SetGridSystemBubble(name, bubble));
            var (top, bottom) = (Word(extra, "TOPSTORY"), Word(extra, "BOTTOMSTORY"));
            if (top != Word(old.Extra, "TOPSTORY") || bottom != Word(old.Extra, "BOTTOMSTORY"))
                Do($"grid system {name}: stories {top ?? "all"}{(bottom is null ? "" : " to " + bottom)}", e => e.SetGridSystemStories(name, top, bottom));
        }
        foreach (var (name, _) in a.Skip(1).Where(x => b.All(y => y.Name != x.Name)))
        {
            Do($"delete grid system {name}", e => e.DeleteGridSystem(name));
            handled.Add(name);
        }
        return handled;
    }
}
