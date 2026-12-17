using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A new composite wall in the .EDB (W01 of FINALSAVES2, ETABS 23.2, 2026-12-17; EdbEdits.CompositeWall.cs). The Engine
/// holds it as its SHELLPROP line (MODELINGTYPE "Composite") and a second line with the Composite Shear Wall Data, as
/// ETABS's own .e2k gives them. A field W01 does not place is refused by name.
/// </summary>
public static partial class EdbSave
{
    static bool CompositeWall(ShellSection s) => s.Get("MODELINGTYPE") == "Composite" && s.IsWall;

    // A property, not a field: AreaModifierKeys is a static field of another part of this class, set in its own order.
    static HashSet<string> CompositeKeys => ["PROPTYPE", "MATERIAL", "MODELINGTYPE", "WALLTHICKNESS", "CONCMATERIALCOMP", "STEELMATERIALCOMP", "WALLLENGTH", "TOTALTHICK",
        "PLATETHICK", "FLANGEPLATETHICK", "TIEBARDIAMETER", "TIEBARSPACING", "CSTIFFNESSMODIFIER1", "CSTIFFNESSMODIFIER2", "ISPANDREL", .. AreaModifierKeys];

    static void CompositeWallPlan(ShellSection sp, List<double> modifiers, Action<string, Action<EdbEdits>> Do, Action<string> No)
    {
        if (sp.Lines.SelectMany(l => l.Where((_, i) => i % 2 == 0)).FirstOrDefault(k => !CompositeKeys.Contains(k)) is { } other) { No($"composite wall {sp.Name} with {other}"); return; }
        if (sp.Get("CONCMATERIALCOMP") is not { } concrete || sp.Get("STEELMATERIALCOMP") is not { } steel || sp.Number("TOTALTHICK") is not { } total || sp.Number("PLATETHICK") is not { } plate
            || sp.Number("FLANGEPLATETHICK") is not { } flange || sp.Number("TIEBARDIAMETER") is not { } tie || sp.Number("TIEBARSPACING") is not { } spacing)
        { No($"composite wall {sp.Name} without its Composite Shear Wall Data"); return; }
        if (sp.Material != concrete) { No($"composite wall {sp.Name} with MATERIAL {sp.Material} and CONCMATERIALCOMP {concrete} not the same"); return; }
        if (sp.Number("WALLTHICKNESS") is { } t && t != total) { No($"composite wall {sp.Name} with WALLTHICKNESS {EdbModel.N(t)} other than its TOTALTHICK {EdbModel.N(total)}"); return; }
        var c = new EdbEdits.CompositeWallOf(concrete, steel, sp.Number("WALLLENGTH"), total, plate, flange, tie, spacing, sp.Number("CSTIFFNESSMODIFIER1") ?? 1, sp.Number("CSTIFFNESSMODIFIER2") ?? 1,
            sp.Get("ISPANDREL") == "Yes");
        if (EdbEdits.CompositeWallRefusal(c) is { } why) { No($"composite wall {sp.Name}: {why}"); return; }
        var n = sp.Name;
        Do($"add composite wall property {n}", e => { e.AddCompositeWall(n, c); e.SetShellPropertyModifiers(n, modifiers); });
    }
}
