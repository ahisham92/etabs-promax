using static CsiProMax.ProgramFiles.RecordLayouts;
namespace CsiProMax.ProgramFiles;

/// <summary>
/// Waffle slab properties, as ETABS 23.2 saved FS21 of pc-captures/tonight FINALSAVES (2026-12-16, on VD02-spandrel:
/// PropArea.SetSlab CPM-WF1 Waffle ShellThin, then SetSlabWaffle with overall depth 500, slab thickness 100, stem widths
/// 160 at the top and 120 at the bottom, rib spacing 800 along local axis 1 and 900 along axis 2). Against the plain slab
/// SLAB200 the new record differs only in its name, GUID and colour (8421504, as every new slab ETABS 23.2 made), slab type
/// 4 in the deck record's field 19, the overall depth in the membrane, bending and slab thicknesses (unlike a ribbed slab,
/// whose membrane and bending thicknesses are 0), and fields 28-32: slab thickness, spacing along axis 1, spacing along
/// axis 2, stem width at the top and at the bottom. Field 33 (a ribbed slab's rib axis) keeps the plain slab's value, as
/// ETABS kept it. SAFE 20.1's own waffle slab (slab-waffle.FDB, Ehab 2026-12-22: overall depth 8, slab 4, stems 6 and 6,
/// spacings 36 and 36) has the same slab type 4 and the overall depth in SlabThickness, with membrane and bending thickness
/// 0 as its ribbed slab has; its ribs are the values every slab of the file holds, in the fields a ribbed slab uses.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>A waffle slab's ribs: overall depth, stem widths at the top and bottom, and the rib spacing along local
    /// axes 1 and 2 (the .e2k's SLABRIBSPACING1 and SLABRIBSPACING2).</summary>
    public sealed record WaffleRibs(double OverallDepth, double WidthTop, double WidthBottom, double Spacing1, double Spacing2);

    const int WaffleSlab = 4;

    /// <summary>The colour SAFE 20.1 gave Slab2 in Ehab's slab-stiff and slab-waffle.FDB.</summary>
    const int Safe20SlabColour = 16711935;

    /// <summary>Adds a waffle slab property of the given slab thickness from a plain slab property of ETABS 23.2's format
    /// (FS21 of FINALSAVES) or of SAFE 20.1's (slab-waffle.FDB).</summary>
    public void AddWaffleSlabProperty(string name, string like, string modeling, double thickness, WaffleRibs ribs)
    {
        var model = IsSafe20 && modeling == "Membrane" ? throw Refused("a waffle slab of modelling type Membrane; the proven ones are ShellThin and ShellThick") : ModelingCode(modeling);
        if (!(thickness > 0)) throw Refused($"a thickness of {N(thickness)}");
        if (!(ribs.OverallDepth > thickness) || !(ribs.WidthTop > 0) || !(ribs.WidthBottom > 0) || !(ribs.Spacing1 > ribs.WidthTop) || !(ribs.Spacing2 > ribs.WidthTop))
            throw Refused("waffle ribs that do not fit the slab");
        AddSlabProperty(name, like, thickness);
        var copy = Model.Section(PropertiesSection).Field("Shells")!.Items![^1];
        var deck = copy.Field("Deck") ?? throw NoTemplate("a slab's deck record");
        if (deck.Items is not { Count: > 19 } d || copy.Items is not { Count: > 33 } f || Enumerable.Range(28, 5).Any(i => f[i].Kind != Kind.Double))
            throw NoTemplate("a slab property of the proven format");
        if (d[19].Number != 0 && d[19].Number != WaffleSlab) throw Refused($"a waffle slab like {like}, of another slab type");
        d[19].Number = WaffleSlab;
        f[6].Number = model;
        copy.Field("Color")!.Number = IsSafe20 ? Safe20SlabColour : NewColour;
        foreach (var field in new[] { "MembraneThickness", "BendingThickness", "SlabThickness" }) SetDouble(copy.Field(field)!, IsSafe20 && field != "SlabThickness" ? 0 : ribs.OverallDepth);
        SetDouble(f[28], thickness);
        SetDouble(f[29], ribs.Spacing1);
        SetDouble(f[30], ribs.Spacing2);
        SetDouble(f[31], ribs.WidthTop);
        SetDouble(f[32], ribs.WidthBottom);
        Changed();
    }
}
