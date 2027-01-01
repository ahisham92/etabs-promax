using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;

/// <summary>
/// A scratch window leaves the plug-in lists as it found them: on the field-test PC (2026-11-25) SAP2000 26 and ETABS 23,
/// started through the API, rewrote their settings with NumberPlugIns=0, and Tools &gt; CSI ProMax was gone.
/// </summary>
static class KeptPlugInsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    const string Before = "[Units]\r\nForce=kN\r\n\r\n[PlugIn]\r\n NumberPlugIns=1\r\n PlugInName=CsiProMaxSapPlugin.cPlugin\r\n PlugInMenuText=CSI ProMax\r\n PlugInPath=C:\\Users\\x\\Documents\\CSI ProMax\\CsiProMaxSapPlugin.dll\r\n\r\n[Recent]\r\nFile1=a.sdb\r\n";
    const string Emptied = "[Units]\r\nForce=kN\r\n\r\n[PlugIn]\r\n NumberPlugIns=0\r\n\r\n[Recent]\r\nFile1=b.sdb\r\n";

    /// <summary>One plug-in as ETABS 23.2 wrote it in ETABSv23.settings: XML in a string of an XML list in an XML element, so escaped twice.</summary>
    static string Entry(string name, string path, bool hide) =>
        "  &lt;string&gt;\uFEFF&amp;lt;?xml version=\"1.0\" encoding=\"utf-8\"?&amp;gt;&amp;lt;PlugIn&amp;gt;&amp;lt;ClassID&amp;gt;S_PlugIn&amp;lt;/ClassID&amp;gt;&amp;lt;ClassVersion&amp;gt;1&amp;lt;/ClassVersion&amp;gt;" +
        $"&amp;lt;m_name&amp;gt;{name}&amp;lt;/m_name&amp;gt;&amp;lt;m_Path&amp;gt;{path}&amp;lt;/m_Path&amp;gt;&amp;lt;m_Text&amp;gt;CSI ProMax&amp;lt;/m_Text&amp;gt;&amp;lt;m_found&amp;gt;false&amp;lt;/m_found&amp;gt;&amp;lt;m_Info /&amp;gt;" +
        $"&amp;lt;m_Hide&amp;gt;{(hide ? "true" : "false")}&amp;lt;/m_Hide&amp;gt;&amp;lt;/PlugIn&amp;gt;&lt;/string&gt;\r\n";

    static string SettingsText(params string[] entries) =>
        "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<Settings>\r\n  <Plugin1Name>\r\n  </Plugin1Name>\r\n  <PlugIn>&lt;?xml version=\"1.0\" encoding=\"utf-16\"?&gt;\r\n" +
        "&lt;ArrayOfString xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\"" +
        (entries.Length == 0 ? " /&gt;" : "&gt;\r\n" + string.Concat(entries) + "&lt;/ArrayOfString&gt;") +
        "</PlugIn>\r\n  <trackAnalytics>True</trackAnalytics>\r\n</Settings>";

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("kept plug-ins: an emptied [PlugIn] section is put back, and nothing else in the file changes", () =>
        {
            var root = Path.Combine(Path.GetTempPath(), "cpm-kept-" + Guid.NewGuid().ToString("N"));
            try
            {
                var folder = Path.Combine(root, "SAP2000 26");
                Directory.CreateDirectory(folder);
                Directory.CreateDirectory(Path.Combine(root, "ETABS 23"));
                var ini = Path.Combine(folder, "SAP2000v26.ini");
                File.WriteAllText(ini, Before, System.Text.Encoding.Latin1);
                File.WriteAllText(Path.Combine(root, "ETABS 23", "ETABS.ini"), Emptied, System.Text.Encoding.Latin1);
                var kept = KeptPlugIns.Take(CsiProgram.Sap2000, root);
                Check(kept.Count == 1 && kept.ContainsKey(ini), "only SAP2000's own settings are kept: " + string.Join(", ", kept.Keys));

                // Unchanged: nothing is written.
                Check(KeptPlugIns.PutBack(kept).Count == 0, "an unchanged list was written");

                // The scratch window empties the list and changes another section: only [PlugIn] comes back.
                File.WriteAllText(ini, Emptied, System.Text.Encoding.Latin1);
                var back = KeptPlugIns.PutBack(kept);
                var now = File.ReadAllText(ini, System.Text.Encoding.Latin1);
                Check(back.Count == 1, "the emptied list was not put back");
                Check(now.Contains(" NumberPlugIns=1\r\n PlugInName=CsiProMaxSapPlugin.cPlugin\r\n PlugInMenuText=CSI ProMax\r\n"), "the entry is not back: " + now);
                Check(now.Contains("File1=b.sdb") && !now.Contains("File1=a.sdb"), "another section was changed back too");
                Check(now.Contains("\r\n\r\n[Recent]") && !now.Contains("\n\n\n"), "the blank line between sections was lost or doubled: " + now.Replace("\r\n", "|"));
                Check(!now.Replace("\r\n", "").Contains('\n'), "the file's CRLF line ends were not kept");
                Check(File.ReadAllText(Path.Combine(root, "ETABS 23", "ETABS.ini"), System.Text.Encoding.Latin1) == Emptied, "another program's settings were touched");
            }
            finally { try { Directory.Delete(root, true); } catch (IOException) { } }
        });

        // ---- the program's second list, <Program>v<number>.settings (Ahmed's PC, 2026-12-31) ----

        yield return ("tools menu: ETABS 23 goes by its .settings list and SAP2000 26 by its .ini, as both were seen to (2027-01-01)", () =>
        {
            var root = Path.Combine(Path.GetTempPath(), "cpm-lists-" + Guid.NewGuid().ToString("N"));
            try
            {
                var install = Path.Combine(root, "CSI ProMax & more");
                var settings = Path.Combine(root, "Computers and Structures");
                Directory.CreateDirectory(install);
                foreach (var plugIn in ToolsMenu.PlugIns) File.WriteAllText(Path.Combine(install, plugIn.Dll), "");
                var utf8 = new System.Text.UTF8Encoding(true);
                const string none = "[PlugIn]\r\n NumberPlugIns=0\r\n\r\n[Graphics]\r\n";
                var theirs = Entry("Else", @"C:\Else\Else.dll", true);
                foreach (var (program, number, name, byIts) in new[] { ("ETABS", 23, "CsiProMaxPlugin", true), ("ETABS", 24, "CsiProMaxPlugin", true), ("SAP2000", 26, "CsiProMaxSapPlugin", false), ("SAFE", 22, "CsiProMaxSafePlugin", false) })
                {
                    var folder = Path.Combine(settings, $"{program} {number}");
                    Directory.CreateDirectory(folder);
                    var dll = Path.Combine(install, name + ".dll");
                    var (ini, file) = (Path.Combine(folder, program + ".ini"), Path.Combine(folder, $"{program}v{number}.settings"));
                    var listed = $"[PlugIn]\r\n NumberPlugIns=1\r\n PlugInName={name}\r\n PlugInMenuText=CSI ProMax\r\n PlugInPath={dll}\r\n\r\n[Graphics]\r\n";
                    string Ours(bool hide) => Entry(name, dll.Replace("&", "&amp;amp;amp;"), hide);
                    var written = Ours(false).Replace("m_found&amp;gt;false", "m_found&amp;gt;true");
                    var pathless = Entry(name, "x", false).Replace("&amp;lt;m_Path&amp;gt;x&amp;lt;/m_Path&amp;gt;", "&amp;lt;m_Path /&amp;gt;");
                    void Put(string inIni, string inList, int ago = 60) { File.WriteAllText(ini, inIni, System.Text.Encoding.Latin1); File.WriteAllText(file, inList, utf8); foreach (var f in new[] { ini, file }) File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddSeconds(-ago)); }
                    ToolsMenu.State Look(bool open = true, bool change = true) => ToolsMenu.Repair(install, settings, (_, _) => open, change).Single(e => e.Label == $"{program} {number}").State;
                    var good = byIts ? (none, SettingsText(theirs, written)) : (listed, SettingsText(theirs));
                    foreach (var (why, inIni, inList) in new[] { ("neither", none, SettingsText(theirs)), ("the .ini alone", listed, SettingsText(theirs)), ("hidden", listed, SettingsText(theirs, Ours(true))), ("no path", none, SettingsText(theirs, pathless)), ("twice", none, SettingsText(theirs, Ours(false), Ours(false))) })
                    {
                        if (!byIts && why == "the .ini alone") continue;
                        Put(inIni, inList);
                        Check(Look(change: false) == ToolsMenu.State.Missing && File.ReadAllText(file) == inList, $"{program} {number}, {why}: a look without a change");
                        var state = Look();
                        Check(state is ToolsMenu.State.Added or ToolsMenu.State.Shown, $"{program} {number}, {why}, a window open: {state}");
                        Check(File.ReadAllText(ini, System.Text.Encoding.Latin1) == good.Item1, $"{program} {number}, {why}: the .ini is {File.ReadAllText(ini)}");
                        Check(File.ReadAllText(file) == good.Item2 && File.ReadAllBytes(file)[0] == 0xEF, $"{program} {number}, {why}: the list is {File.ReadAllText(file)}");
                        Check(Look() == ToolsMenu.State.Already, $"{program} {number}, {why}: a second look finds something to do");
                    }
                    Put(listed, SettingsText(Ours(true)), 0);
                    Check(Look() == ToolsMenu.State.Open && File.ReadAllText(ini, System.Text.Encoding.Latin1) == listed, $"{program} {number}: files an open program wrote just now did not wait");
                    Check(Look(open: false) == ToolsMenu.State.Shown, $"{program} {number}: closed, they are put right at once");
                    if (program == "SAP2000") continue;
                    // As the program writes them itself on a normal close: left so, and a line of ours in the .ini comes out.
                    var own = SettingsText(Ours(false));
                    Put(none, own);
                    Check(Look() == ToolsMenu.State.Already && File.ReadAllText(file) == own, $"{program} {number}: its own list was changed");
                    Put(listed, own);
                    Check(Look() == ToolsMenu.State.Shown && File.ReadAllText(file) == own && File.ReadAllText(ini, System.Text.Encoding.Latin1) == none, $"{program} {number}: the .ini still names CSI ProMax beside its own list");
                    // Another plug-in in the .ini: that file is never changed.
                    var beside = listed.Replace("NumberPlugIns=1", "NumberPlugIns=2").Replace("\r\n\r\n[G", "\r\n PlugInPath2=C:\\Else\\Else.dll\r\n\r\n[G");
                    Put(beside, own);
                    Look();
                    Check(File.ReadAllText(ini, System.Text.Encoding.Latin1) == beside, $"{program} {number}: a .ini with another plug-in was changed");
                }
            }
            finally { try { Directory.Delete(root, true); } catch (IOException) { } }
        });

        yield return ("kept plug-ins: the .settings list is put back too, and nothing else in that file changes", () =>
        {
            var root = Path.Combine(Path.GetTempPath(), "cpm-kept-" + Guid.NewGuid().ToString("N"));
            try
            {
                var folder = Path.Combine(root, "SAP2000 26");
                Directory.CreateDirectory(folder);
                var file = Path.Combine(folder, "SAP2000v26.settings");
                var utf8 = new System.Text.UTF8Encoding(true);
                var before = SettingsText(Entry("CsiProMaxSapPlugin", @"C:\Users\x\Documents\CSI ProMax\CsiProMaxSapPlugin.dll", false));
                File.WriteAllText(file, before, utf8);
                var kept = KeptPlugIns.Take(CsiProgram.Sap2000, root);
                Check(kept.Count == 1 && KeptPlugIns.PutBack(kept).Count == 0, "an unchanged list was written");
                File.WriteAllText(file, before.Replace("&amp;gt;false&amp;lt;/m_Hide", "&amp;gt;true&amp;lt;/m_Hide").Replace("True</trackAnalytics>", "False</trackAnalytics>"), utf8);
                Check(KeptPlugIns.PutBack(kept).Count == 1, "the changed list was not put back");
                Check(File.ReadAllText(file) == before.Replace("True</trackAnalytics>", "False</trackAnalytics>"), "the list is not back, or another setting went back with it");
                Check(File.ReadAllBytes(file)[0] == 0xEF, "the encoding mark was lost");
            }
            finally { try { Directory.Delete(root, true); } catch (IOException) { } }
        });

        yield return ("kept plug-ins: the full test puts the lists back after each scratch window and says so", () =>
        {
            var root = SourceText.Root();
            var scratch = File.ReadAllText(Path.Combine(root, "src", "CsiProMax.Assistant", "Field", "ScratchProgram.cs"));
            var take = scratch.IndexOf("_plugIns = KeptPlugIns.Take(_program);", StringComparison.Ordinal);
            var start = scratch.IndexOf("var before = Process.GetProcessesByName(_program.ProcessName)", StringComparison.Ordinal);
            Check(take > 0 && take < start, "the plug-in lists are not kept before the scratch window starts");
            var test = File.ReadAllText(Path.Combine(root, "src", "CsiProMax.Assistant", "FieldTest.cs"));
            Check(test.Contains("open.PutBackPlugIns()"), "the full test does not put the plug-in lists back after a scratch window");
        });
    }
}
