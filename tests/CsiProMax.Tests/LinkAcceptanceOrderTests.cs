using CsiProMax.Assistant.Etabs;
using CsiProMax.Model;

/// <summary>
/// A link's own row replaces the link in ETABS, acceptance criteria and all: ETABS 20.0.0 lost CPM-LLIN's Acceptance
/// Criteria - Force row when its Linear row went in after it (Ehab's PC, 2026-12-14). The criteria now go in last.
/// </summary>
static class LinkAcceptanceOrderTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("ETABS 20: a link's acceptance criteria go in after the link's own rows, soil profiles and footings first", () =>
        {
            string[] tables = [EtabsLinkTables.AcceptForce, EtabsLinkTables.Prefix + "Linear", EtabsLinkTables.AcceptDispl, EtabsLinkTables.Prefix + "Isolator - Friction", DefineTables.ColumnFootings, DefineTables.SoilProfiles];
            var order = tables.OrderBy(ModelerTables.DefinitionOrder).ThenBy(t => t, StringComparer.Ordinal).ToList();
            Check(order[0] == DefineTables.ColumnFootings || order[0] == DefineTables.SoilProfiles, "soil profiles and footings first: " + string.Join(" | ", order));
            Check(order.IndexOf(EtabsLinkTables.AcceptForce) > order.IndexOf(EtabsLinkTables.Prefix + "Linear") && order.IndexOf(EtabsLinkTables.AcceptDispl) > order.IndexOf(EtabsLinkTables.Prefix + "Isolator - Friction"),
                "the criteria after the links: " + string.Join(" | ", order));
        });
    }
}
