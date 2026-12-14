using CsiProMax.Assistant.Etabs;

/// <summary>
/// A save that wrote nothing while the model changed since its file was read is a silent drop, refused instead of said
/// as "already holds the model" (0.4.115 SAFE every-option test on main: work plane, table rows, slab rebar; Ehab 2026-12-14).
/// </summary>
static class SilentDropTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("program file save: a change the writer did not write is refused, not said as nothing to save", () =>
        {
            Check(OfflineEtabs.UnwrittenChange("A1", "B2"), "a model changed since its file was read");
            Check(!OfflineEtabs.UnwrittenChange("A1", "A1"), "a model as read has nothing dropped");
            Check(!OfflineEtabs.UnwrittenChange("", "B2") && !OfflineEtabs.UnwrittenChange("A1", ""), "an unknown stamp proves nothing");
            var source = File.ReadAllText(Path.Combine(SourceRoot(), "src", "CsiProMax.Assistant", "Etabs", "OfflineEtabs.cs"));
            Check(source.Contains("UnwrittenChange(from.Stamp, ModelFile.Stamp(Model))", StringComparison.Ordinal), "the save into the opened file checks it");
        });
    }

    static string SourceRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "CsiProMax.sln"))) d = d.Parent;
        return d?.FullName ?? throw new Exception("no repo root");
    }
}
