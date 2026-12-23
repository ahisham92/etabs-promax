using CsiProMax.Assistant.Etabs;
using CsiProMax.Model;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// What of a Modeler model ETABS's .e2k cannot carry, put into the running ETABS or SAFE through its own tables once
/// it has opened the model: slab line releases ("Area Assignments - Slab Line Releases", on the null line found where
/// the Modeler drew it) and slab rebar ("Slab Rebar Object Geometry" and "Slab Rebar Property Assignments"). ETABS
/// 23.2 writes no line release into its .e2k and has no API call for one (Ahmed's PC, 2026-11-26, the "J" export).
/// </summary>
public static class SlabTables
{
    /// <summary>What ETABS answers to every slab rebar object put in through its tables, said with the refusal. Both an
    /// ETABS Plus 23.2 (Ahmed's PC, 2026-11-26) and an ETABS Ultimate C 20.0.0 (Ehab's PC, 2026-12-14, by GetProgramInfo)
    /// answered 1 with an empty log, so it is not the Plus licence alone.</summary>
    public const string RebarRefused = "ETABS took no slab rebar object through its tables: ETABS Plus 23.2 (Ahmed's PC, 2026-11-26) and ETABS Ultimate C 20.0.0 (Ehab's PC, 2026-12-14) both answered 1 with an empty log and no licence message; SAFE takes them."; // ETABS itself

    /// <summary>Whether the model has anything only the program's tables take.</summary>
    public static bool Any(StructuralModel m) => SlabDefs.LineReleases(m).Count + SlabDefs.SlabRebars(m).Count > 0;

    /// <summary>Puts the model's slab line releases and slab rebar into the program behind <paramref name="link"/>; one line for each, what it did.</summary>
    public static List<string> PutInto(ICsiLink link, StructuralModel m)
    {
        var said = new List<string>();
        if (link.Program.Key == CsiProgram.Sap2000.Key || !Any(m)) return said;
        foreach (var r in SlabDefs.LineReleases(m))
        {
            var unique = LineIn(link, m, r.Line);
            if (unique is null) { said.Add($"The slab line release on {r.Line} was left out: {link.Program.Name} has no line where the Modeler's null line {r.Line} is."); continue; }
            try
            {
                EditableTables.Put(link, SlabDefs.LineReleaseTable, "UniqueName", [SlabDefs.LineReleaseRow(r, unique)], $"release the slab along {r.Line}");
                said.Add($"The slab line release on {r.Line} went into {link.Program.Name}'s table '{SlabDefs.LineReleaseTable}' (line {unique}).");
            }
            catch (EtabsException ex) { said.Add($"{link.Program.Name} did not take the slab line release on {r.Line}: {ex.Message}"); }
        }
        var (done, refused) = PutRebar(link, m);
        said.AddRange(done.Select(d => $"The slab rebar {d} went into {link.Program.Name}'s slab rebar tables."));
        said.AddRange(refused);
        return said;
    }

    /// <summary>The program's name of the line at the place of the Modeler's null line <paramref name="line"/>, or null.</summary>
    public static string? LineIn(ICsiLink link, StructuralModel m, string line)
    {
        var l = SlabDefs.NullLines(m).Find(x => x.Name == line);
        if (l is null) return null;
        var z = m.Elevation(m.StoryIndex(l.Story));
        // The program's null lines are not frames to Frames() (0.4.60 full test: the release row went to ETABS with an
        // empty UniqueName, "Frame object  is not defined"): every line object is read, null lines first.
        var tolerance = Tolerance(m);
        bool Near(double a, double b) => Math.Abs(a - b) <= tolerance;
        try
        {
            if (link.Raw("list every line object", api => Etabs.ComEtabs.AllFrames(api)) is IReadOnlyList<FrameRow> all)
            {
                var at = all.Where(f => Near(f.Z1, z) && Near(f.Z2, z)
                    && ((Near(f.X1, l.I[0]) && Near(f.Y1, l.I[1]) && Near(f.X2, l.J[0]) && Near(f.Y2, l.J[1]))
                        || (Near(f.X1, l.J[0]) && Near(f.Y1, l.J[1]) && Near(f.X2, l.I[0]) && Near(f.Y2, l.I[1]))))
                    .OrderBy(f => Etabs.ComEtabs.IsNullLine(f.Section) ? 0 : 1).ToList();
                if (at.Count > 0) return at[0].Name;
            }
        }
        catch (Exception ex) when (ex is EtabsException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or InvalidOperationException or NotSupportedException) { /* a link without the program's API */ }
        var (frames, _) = EngineRun.Find(link, new EngineRun.Shapes([(l.I[0], l.I[1], z, l.J[0], l.J[1], z)], []), tolerance);
        return frames.FirstOrDefault();
    }

    /// <summary>The model's slab rebar into the program's two slab rebar tables: the names that went in, and what was refused.</summary>
    public static (List<string> Done, List<string> Refused) PutRebar(ICsiLink link, StructuralModel m)
    {
        var done = new List<string>(); var refused = new List<string>();
        if (link.Program.Key == CsiProgram.Sap2000.Key) return (done, refused);
        foreach (var b in SlabDefs.SlabRebars(m))
        {
            var (geometry, bars) = SlabDefs.SlabRebarRows(b);
            try
            {
                EditableTables.Put(link, SlabDefs.SlabRebarGeometryTable, "Name", [geometry], $"draw the slab rebar {b.Name}");
                EditableTables.Put(link, SlabDefs.SlabRebarPropertyTable, "Name", [bars], $"give the slab rebar {b.Name} its bars");
                done.Add(b.Name);
            }
            catch (EtabsException ex) { refused.Add($"{link.Program.Name} did not take the slab rebar {b.Name}: {ex.Message}" + (link.Program.Key == CsiProgram.Etabs.Key ? " " + RebarRefused : "")); }
        }
        return (done, refused);
    }

    /// <summary>
    /// The model's slab panels into ETABS's own table of them, one at a time: the names that went in, and what did not. The
    /// table is in ETABS 23.2's list; whether it takes rows is not known yet (docs/NOT-PROVEN.md), so each panel is
    /// read back before it is said to be in. Support lines have no table and are named. An Engine run does not send either.
    /// </summary>
    public static (List<string> Done, List<string> Refused) PutPanels(ICsiLink link, StructuralModel m)
    {
        var done = new List<string>(); var refused = new List<string>();
        if (link.Program.Key != CsiProgram.Etabs.Key) return (done, refused);
        var panels = PanelObjects.All(m, PanelObjects.Of("slab_panel"));
        var table = panels.Count == 0 ? null : link.Tables().FirstOrDefault(t => t.Key.Equals(PanelsKept.PanelTable, StringComparison.OrdinalIgnoreCase))?.Key;
        if (panels.Count > 0 && table is null) refused.Add($"This {link.Program.Name} does not list its table '{PanelsKept.PanelTable}', so draw the slab panels there: {string.Join(", ", panels.Select(o => o.Name))}.");
        foreach (var o in table is null ? [] : panels)
        {
            try
            {
                EditableTables.Put(link, table!, "SlabPanel|PointNum", PanelsKept.PanelRows(o), $"draw the slab panel {o.Name}");
                var back = link.ReadTable(table!, null, null);
                var at = back.Fields.ToList().FindIndex(f => f.Equals("SlabPanel", StringComparison.OrdinalIgnoreCase));
                if (at >= 0 && back.Rows.Count(r => r[at] == o.Name) == o.Points.Count) done.Add(o.Name);
                else refused.Add($"{link.Program.Name} answered that it took the slab panel {o.Name}, but its table does not show it: draw it there.");
            }
            catch (EtabsException ex) { refused.Add($"{link.Program.Name} did not take the slab panel {o.Name}: {ex.Message}"); }
        }
        if (PanelObjects.All(m, PanelObjects.Of("support_line")).Select(o => o.Name).ToList() is { Count: > 0 } lines)
            refused.Add($"{link.Program.Name} has no table for support lines, so draw {(lines.Count == 1 ? "this one" : "these")} there: {string.Join(", ", lines)}.");
        return (done, refused);
    }

    /// <summary>1 mm in the model's length unit.</summary>
    private static double Tolerance(StructuralModel m) => m.Units.Length.ToUpperInvariant() switch
    {
        var u when u.Contains("IN") => 0.04, var u when u.Contains("FT") => 0.0033, var u when u.Contains("MM") => 1, var u when u.Contains("CM") => 0.1, _ => 0.001,
    };
}
