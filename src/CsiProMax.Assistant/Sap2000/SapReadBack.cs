using CsiProMax.Assistant.Etabs;

namespace CsiProMax.Assistant.Sap2000;

/// <summary>
/// How the field test's SAP2000 form round trips read a table back (SapFormRoundTrip, SapAssignRoundTrip). A table
/// whose field names all come back blank is named as that, by SAP2000's version, and never reported as a value the
/// form set that SAP2000 changed. Ehab's SAP2000 24 field test (issue #802, 2026-12-15) failed 34 form round trips,
/// several as "has no field Temp (, , , …)": the field list read back had only blank names, so every field the form
/// set looked missing. A program gives blank names for a table it has no rows in (ETABS 23 did, 0.4.57, ComEtabs) and
/// for a table it lists and then refuses to read (ComEtabs gives it as an empty table); which one SAP2000 24 did is
/// not known without SAP2000 24, so the step says what came back: the version, the table, its rows, and the read.
/// </summary>
internal static class SapReadBack
{
    /// <summary>True when the table came back with no field names at all, or with only blank ones.</summary>
    internal static bool NoFieldNames(TableData data) => data.Fields.All(string.IsNullOrWhiteSpace);

    /// <summary>
    /// The step's words for a table read back with no field names: "SAP2000 &lt;version&gt; gave no field names for
    /// table X", then how many rows came with them and what the read said (ComEtabs.LastRead).
    /// </summary>
    internal static string NoFieldNamesSaid(string version, string table, TableData data, string? read)
    {
        var v = string.IsNullOrWhiteSpace(version) ? "" : " " + version.Trim();
        var rows = data.Rows.Count == 0
            ? "and no rows (an empty table, or one SAP2000 lists and then refused to read: the .s2k's rows for it are not in SAP2000)"
            : $"with {data.Rows.Count} rows, so their values cannot be matched to the form's fields";
        var blank = data.Fields.Count == 0 ? "no fields" : $"{data.Fields.Count} blank";
        return $"SAP2000{v} gave no field names for table {table} ({blank}) {rows}" + (string.IsNullOrWhiteSpace(read) ? "" : $"; the read: {read}");
    }

    /// <summary>The program's version, as its link says (empty when it cannot say).</summary>
    internal static string Version(ICsiLink link)
    {
        try { return link.Info().Version ?? ""; }
        catch (EtabsException) { return ""; }
    }

    /// <summary>
    /// The table read back from SAP2000, or the step's words when its field names came back blank (null then).
    /// <paramref name="said"/> is that sentence; a read SAP2000 refused still throws its EtabsException.
    /// </summary>
    internal static TableData? Read(ICsiLink link, string table, out string? said)
    {
        var data = link.ReadTable(table, null, null);
        // The link's last read, when it is this table's (a read kept from earlier in the session leaves another's there).
        var read = ComEtabs.LastRead is { } last && last.Contains("'" + table + "'", StringComparison.OrdinalIgnoreCase) ? last : null;
        said = NoFieldNames(data) ? NoFieldNamesSaid(Version(link), table, data, read) : null;
        return said is null ? data : null;
    }
}
