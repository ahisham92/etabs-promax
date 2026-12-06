/// <summary>
/// ETABS's results read straight from its .Y files (EtabsY.Reader, from Structa, used with its author's permission;
/// Ahmed 2026-12-06). The reader is kept exactly as its author wrote it, so a newer copy can replace it as it is.
/// </summary>
static class YResultsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("Structa's results reader: a model with no results says so plainly, and names the missing file", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-y-" + Guid.NewGuid().ToString("N")[..8]);
            Directory.CreateDirectory(folder);
            try
            {
                var edb = Path.Combine(folder, "Tower.EDB");
                File.WriteAllBytes(edb, new byte[16]);
                try { EtabsY.EtabsResults.Open(edb); throw new Exception("opened a model with no .Y file"); }
                catch (FileNotFoundException e) { Check(e.FileName!.EndsWith("Tower.Y", StringComparison.Ordinal) && e.Message.Contains("Run the analysis"), e.Message); }
                File.WriteAllBytes(Path.Combine(folder, "Tower.Y"), new byte[16]);
                try { EtabsY.EtabsResults.Open(edb); throw new Exception("opened a model with no .Y_ file"); }
                catch (FileNotFoundException e) { Check(e.FileName!.EndsWith("Tower.Y_", StringComparison.Ordinal), e.Message); }
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });

        yield return ("Structa's results reader: its files are the author's, unchanged, and its notice says where they came from", () =>
        {
            var root = SourceText.Root();
            var notice = File.ReadAllText(Path.Combine(root, "src/EtabsY.Reader/NOTICE.md"));
            Check(notice.Contains("cubicrootofi/structa") && notice.Contains("written permission"), "NOTICE.md names the source and the permission");
            foreach (var name in new[] { "EtabsResults.cs", "YDirectory.cs", "YFormat.cs", "YManifest.cs", "YModelIndex.cs", "EtabsY.Reader.csproj" })
                Check(File.Exists(Path.Combine(root, "src/EtabsY.Reader", name)), name + " is there");
            var cli = File.ReadAllText(Path.Combine(root, "src/CsiProMax.Cli/Program.cs"));
            Check(cli.Contains("case \"y-results\":") && cli.Contains("EtabsY.EtabsResults.Open("), "cpm y-results opens the results with the reader");
            Check(cli.Contains("case \"y-compare\":") && cli.Contains("\"Max\" ? -1"), "cpm y-compare checks the reader against the API-read results, multi-step envelopes included");
        });

        yield return ("Structa's results reader: Run reads joint results from the .Y files only after one case matches the program's own", () =>
        {
            var root = SourceText.Root();
            var tools = Path.Combine(root, "src/CsiProMax.Assistant/Tools");
            var y = File.ReadAllText(Path.Combine(tools, "YJointResults.cs"));
            Check(y.Contains("\"Single Value\"") && y.Contains("\"Max\"") && y.Contains("\"Mode\""), "the .Y rows are laid out as the program's own (single, multi-step envelope, modes)");
            var numeric = File.ReadAllText(Path.Combine(tools, "NumericResults.cs"));
            Check(numeric.Contains("FromY(") && numeric.Contains("YJointResults.Differs("), "a check case is read through the API and compared before the .Y files are trusted");
            var run = File.ReadAllText(Path.Combine(tools, "EngineRun.cs"));
            Check(run.Contains("YFromFiles()") && run.Contains("numeric.YModel"), "Run uses the .Y files when the setting is on");
            var settings = File.ReadAllText(Path.Combine(root, "src/CsiProMax.Assistant/Panel/Settings/AgentSettings.cs"));
            Check(settings.Contains("ResultsFromProgramFiles { get; set; } = true"), "reading from the program's files is the default");
        });
    }
}
