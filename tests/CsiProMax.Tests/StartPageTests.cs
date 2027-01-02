using System.Text;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Host;
using CsiProMax.Model;

/// <summary>The Engine's Start Page (Ahmed 2026-12-31), from Cobalt by Joey (cubicrootofi): the lists it keeps on the PC and the page as it is served.</summary>
static class StartPageTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static void InFolder(Action<string> body)
    {
        var folder = Path.Combine(Path.GetTempPath(), "cpm-start-" + Guid.NewGuid().ToString("N"));
        RecentModels.FolderOverride = folder;
        try { body(folder); }
        finally { RecentModels.FolderOverride = null; if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    static JsonObject Ask(object request, OfflineEtabs? model = null) => StartPage.Post(Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(request)), model, "0.0.0");

    static StructuralModel Small(string program)
    {
        var m = new OfflineEtabs().Model;
        m.Target = program;
        m.Stories = [new() { Name = "Base" }, new() { Name = "Story1", Height = 3 }, new() { Name = "Story2", Height = 3 }];
        m.Grids = [new() { Label = "A", Direction = "X" }, new() { Label = "B", Direction = "X", Coordinate = 8 }, new() { Label = "C", Direction = "X", Coordinate = 16 }, new() { Label = "1", Direction = "Y" }, new() { Label = "2", Direction = "Y", Coordinate = 6 },
            new() { Label = "Z", Direction = "X", System = "G2" }];
        return m;
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("Start page: a model opened goes first with what its card shows, in each of the three programs", () => InFolder(folder =>
        {
            foreach (var program in new[] { "etabs", "sap2000", "safe" })
            {
                var file = Path.Combine(folder, program + " tower.edb"); Directory.CreateDirectory(folder); File.WriteAllText(file, "x");
                Ask(new { t = "touch", path = file, frames = 26, shells = 4, analysed = true, view = "3-D View" }, new OfflineEtabs(Small(program), file));
                var s = Ask(new { t = "state" }); var r = s["recent"]![0]!;
                Check((string?)r["name"] == program + " tower" && (bool)r["exists"]! && (bool)r["analysed"]!, "the model just opened is not first: " + r.ToJsonString());
                Check((string?)r["program"] == (program == "etabs" ? "ETABS" : program.ToUpperInvariant()), "its program is " + r["program"]);
                Check((int)r["stories"]! == (program == "sap2000" ? 0 : 2) && (int)r["gridX"]! == 3 && (int)r["gridY"]! == 2 && (int)r["frames"]! == 26 && (int)r["shells"]! == 4, "the card's numbers: " + r.ToJsonString());
                Check((string?)s["cont"]!["path"] == file && (string?)s["cont"]!["view"] == "3-D View", "Continue is not the last model");
            }
            Check(((JsonArray)Ask(new { t = "state" })["recent"]!).Count == 3, "each model is listed once");
        }));
        yield return ("Start page: pins stay on top, 24 models are kept beside the pinned one, and one is removed with its picture", () => InFolder(folder =>
        {
            var m = Small("etabs");
            RecentModels.Touch("/m/pinned.edb", m, 1, 1, false, null); Ask(new { t = "pin", path = "/m/pinned.edb", on = true });
            for (var i = 0; i < 40; i++) RecentModels.Touch($"/m/{i}.edb", m, 1, 1, false, null);
            var all = RecentModels.All;
            Check(all.Count == RecentModels.Max && all[0].Path == "/m/pinned.edb" && all[1].Path == "/m/39.edb", $"{all.Count} models, first {all[0].Path}, then {all[1].Path}");
            RecentModels.SetThumb("/m/39.edb", [0xFF, 0xD8, 0xFF, 1, 2, 3]);
            var picture = Directory.GetFiles(folder, "*.jpg").Single();
            Check(RecentModels.ThumbAddress(RecentModels.Find("/m/39.edb")!)!.StartsWith("data:image/jpeg;base64,", StringComparison.Ordinal), "the picture is not given to the page");
            RecentModels.SetThumb("/m/38.edb", Encoding.UTF8.GetBytes("<svg onload=1>"));
            Check(RecentModels.Find("/m/38.edb")!.Thumb is null, "something that is no picture was kept as one");
            Ask(new { t = "remove", path = "/m/39.edb" });
            Check(RecentModels.Find("/m/39.edb") is null && !File.Exists(picture), "the removed model or its picture is still there");
        }));
        yield return ("Start page: a damaged list starts again, and a request it does not know is refused", () => InFolder(folder =>
        {
            Directory.CreateDirectory(folder);
            foreach (var text in new[] { "", "{ \"", "[null, {}]", "null" })
            {
                RecentModels.FolderOverride = Path.Combine(folder, Guid.NewGuid().ToString("N")); Directory.CreateDirectory(RecentModels.FolderOverride);
                File.WriteAllText(Path.Combine(RecentModels.FolderOverride, "recent.json"), text);
                Check(((JsonArray)Ask(new { t = "state" })["recent"]!).Count == 0, "a damaged list was read: " + text);
                RecentModels.Touch("/m/a.edb", Small("etabs"), 1, 1, false, null);
                Check(RecentModels.All.Count == 1, "the list does not start again after: " + text);
            }
            RecentModels.FolderOverride = folder;
            Check((bool?)Ask(new { t = "format" })["ok"] == false && (bool?)StartPage.Post("no json"u8.ToArray(), null, "")["ok"] == false && (bool?)Ask(new { t = "thumb", path = "a", data = "%%" })["ok"] == false, "a bad request was not refused");
        }));
        yield return ("Start page: it is served in one piece, asks only for what the Engine answers, and credits where it came from", () =>
        {
            var html = StartPage.Html(); var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            Check(!html.Contains("/*start.", StringComparison.Ordinal) && !html.Contains("base64,LOGO", StringComparison.Ordinal), "a part is not put in");
            Check(!html.Contains("http://", StringComparison.Ordinal) && !html.Contains("https://", StringComparison.Ordinal), "it asks the internet for something");
            Check(html.Contains("From Cobalt, by Joey (cubicrootofi)", StringComparison.Ordinal), "no credit");
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(html, @"\bt: '(\w+)'|data-act=""(\w+)"""))
            {
                var ask = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
                if (ask != "state") Check(page[page.IndexOf("window.stpAsk", StringComparison.Ordinal)..].Contains($"case \"{ask}\"", StringComparison.Ordinal), "the Engine does not answer " + ask);
            }
            Check(html.Contains("html.dark {", StringComparison.Ordinal) && page.Contains("f.onload = () => { stpDark();", StringComparison.Ordinal) && page.Contains("function themeChanged() { stpDark();", StringComparison.Ordinal), "it stays light in the dark theme");
            Check(page.Contains("new XMLSerializer().serializeToString(t.content.firstChild)", StringComparison.Ordinal), "a template's picture that repeats a word is not drawn");
            var s = StartPage.State("0.0.0", null);
            Check(((JsonArray)s["news"]!).Count > 0 && ((JsonArray)s["handbook"]!).Count > 5, "no news or handbook");
        });
        yield return ("Documentation: the installed program's manuals in the order of its list, then the rest, and only those are opened", () => InFolder(folder =>
        {
            string Put(string rel, string text = "x") { var p = Path.GetFullPath(Path.Combine(folder, rel.Replace('/', Path.DirectorySeparatorChar))); Directory.CreateDirectory(Path.GetDirectoryName(p)!); File.WriteAllText(p, text); return p; }
            var help = Put("ETABS 23/ETABS.chm"); Put("ETABS 23/readme.pdf"); var guide = Put("ETABS 23/Manuals/Guide.pdf"); var steel = Put("ETABS 23/Manuals/Steel/SFD.pdf"); var other = Put("ETABS 23/Manuals/Not listed.pdf"); var outside = Put("ETABS 23/secret.pdf");
            Put("ETABS 23/Manuals/List.xml", "<r><part name='Steel Design'><x name='Steel frames' where='Steel\\SFD.pdf' description='How steel is designed'/></part><part name='Start'><x name='Users guide' where='Guide.pdf'/><x name='Gone' where='Gone.pdf'/><x name='Outside' where='..\\secret.pdf'/></part></r>");
            var list = Manuals.Of(Path.Combine(folder, "ETABS 23"));
            Check(list.Select(m => m.Path).SequenceEqual([help, steel, guide, other]), "the manuals: " + string.Join(", ", list.Select(m => m.Path)));
            Check(list[1] is { Folder: "Steel Design", Name: "Steel frames", Description: "How steel is designed" }, "the list's words are not used: " + list[1]);
            // The program's own help stands first, whatever other help lies beside it: Help > ETABS Help opened the API's (F100, 2027-01-02).
            Put("Two/CSI API ETABS v1.chm"); var own = Put("Two/ETABS.chm"); Put("Two/CSI_OAPI_Documentation.chm");
            Check(Manuals.Of(Path.Combine(folder, "Two")) is { Count: 3 } two && two[0].Path == own, "Help does not open the program's own help file");
            Put("ETABS 23/Manuals/Deep/Plate.pdf"); Put("ETABS 23/Manuals/List.xml", "<r name='Documents'><f name='Verification'><f name='Analysis'><d name='Plate' file='Deep\\Plate.pdf'/><d name='Older plates' file='Deep\\Plate.pdf'/></f></f></r>");
            Check(Manuals.Of(Path.Combine(folder, "ETABS 23")).Where(m => m.Listed).ToList() is [var one, { Name: "Older plates" }] && one.Folders.SequenceEqual(["Verification", "Analysis"]), "the tree's folders, or a file named twice, are not kept");
            File.Delete(Path.Combine(folder, "ETABS 23", "Manuals", "Deep", "Plate.pdf"));
            Put("ETABS 23/Manuals/List.xml", "<r><cut");
            Check(Manuals.Of(Path.Combine(folder, "ETABS 23")).Count == 4 && Manuals.Of(Path.Combine(folder, "none")).Count == 0, "a damaged list hides the manuals");

            CsiInstall[] there = [new("ETABS 22", Path.Combine(folder, "ETABS 22"), "", "", new(22, 7)), new("ETABS 23", Path.Combine(folder, "ETABS 23"), "", "", new(23, 2))];
            var opened = "";
            JsonObject Post(object ask) => Manuals.Post(Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(ask)), _ => there, p => opened = p);
            foreach (var p in new[] { "etabs", "sap2000", "safe" }) Check(((JsonArray)Post(new { program = p })["versions"]!).Count == 1, "only a version with manuals is listed");
            Check((bool)Post(new { program = "etabs", open = guide })["ok"]! && opened == guide, "the manual is not opened");
            opened = "";
            Check(!(bool)Post(new { program = "etabs", open = outside })["ok"]! && opened == "", "a file that is no manual was opened");
            var mine = Put("Mine/Own.pdf"); var at = Path.GetDirectoryName(mine)!;
            Check(!(bool)Post(new { program = "sap2000", folder = at })["ok"]!, "a folder nobody picked was taken");
            Manuals.Pick(at);
            Check((string?)Post(new { program = "sap2000", folder = at })["versions"]![0]!["path"] == at && (bool)Post(new { program = "sap2000", open = mine })["ok"]! && opened == mine, "Set File Path's folder is not used");
            opened = "";
            Check(!(bool)Post(new { program = "calc" })["ok"]!, "another program was answered");
        }));
        yield return ("Automatic backup: the interval is kept from 1 to 240 minutes, and a copy is written beside the window's thread", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-backup-" + Guid.NewGuid().ToString("N")); CrashNotes.FolderOverride = folder;
            try
            {
                JsonObject Post(string ask) => AutoSave.Post((JsonObject)JsonNode.Parse(ask)!).GetAwaiter().GetResult();
                Check((bool)Post("{}")["on"]! && (int)Post("{}")["minutes"]! == 1, "the backup is not on, each minute, to begin with");
                Check((bool)Post("""{"on":true,"minutes":240}""")["ok"]! && AutoSavePrefs.Load() is { Enabled: true, IntervalMinutes: 240 }, "240 minutes were not kept");
                foreach (var bad in new[] { 0, 241, -3 }) Check(!(bool)Post($$"""{"on":true,"minutes":{{bad}}}""")["ok"]! && AutoSavePrefs.Load().IntervalMinutes == 240, bad + " minutes were kept");
                Check(!(bool)Post("""{"on":false,"minutes":5}""")["on"]! && AutoSavePrefs.Load() is { Enabled: false, IntervalMinutes: 5 }, "it was not turned off");
                foreach (var text in new[] { "", "{ \"", "null", "{\"IntervalMinutes\":9999}" }) { File.WriteAllText(Path.Combine(folder, "backup.json"), text); Check(AutoSavePrefs.Load() is { Enabled: true, IntervalMinutes: 1 or 240 }, "a damaged setting stops the backup: " + text); }

                var link = new OfflineEtabs(); link.Recover(Small("sap2000"), ""); var file = AutoSave.CopyFile;
                AutoSave.SaveSoon(link).GetAwaiter().GetResult();
                Check(File.Exists(file) && ModelFile.Load(file).Grids.Count == 6, "no copy was written");
                AutoSave.Save(new OfflineEtabs());
                Check(!File.Exists(file), "the copy stays though nothing is unsaved");
            }
            finally { CrashNotes.FolderOverride = null; if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        });
        yield return ("Automatic backup: a copy comes back in the units it was shown in, and a changed model another takes the place of goes to the earlier copies", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "cpm-backup-" + Guid.NewGuid().ToString("N")); CrashNotes.FolderOverride = folder;
            try
            {
                foreach (var rescue in new[] { false, true })
                {
                    var link = new OfflineEtabs(); link.Recover(Small("etabs"), ""); var own = link.Model.Units.Length;
                    link.ShowIn(new CsiProMax.Model.Units { Force = "kip", Length = "ft", Temperature = "F" });
                    var at = link.Model.Grids[1].Coordinate;
                    if (rescue) AutoSave.Rescue(link); else AutoSave.Save(link);
                    var back = new OfflineEtabs();
                    Check(CrashSafetyTests.AsAnother(() => AutoSave.TakeBack(back, Environment.ProcessId)), "the copy was not taken back");
                    Check(back.Unsaved && back.Model.Units.Length == "ft" && back.SavedUnits?.Length == own && Math.Abs(back.Model.Grids[1].Coordinate - at) < 1e-9, $"shown in ft at {at}, back in {back.Model.Units.Length} at {back.Model.Grids[1].Coordinate}");
                    Check(back.FilePath.Length == 0, "the note's other lines were taken for the file: " + back.FilePath);
                }
                string[] Earlier() => Directory.Exists(AutoSave.EarlierFolder) ? Directory.GetFiles(AutoSave.EarlierFolder) : [];
                var window = new OfflineEtabs(); window.Leaving += AutoSave.Leave;
                window.Replace(Small("etabs"), ""); window.Replace(Small("etabs"), ""); AutoSave.WaitForLeft();
                Check(Earlier().Length == 0, "a model with nothing unsaved was kept");
                window.Recover(Small("sap2000"), Path.Combine(folder, "Tower A.sdb")); window.Replace(new(), ""); AutoSave.WaitForLeft();
                Check(Earlier() is [var kept] && Path.GetFileName(kept).StartsWith("Tower A ") && ModelFile.Load(kept) is { Target: "sap2000", Grids.Count: 6 } && !window.Unsaved, "the model left was not kept: " + string.Join(", ", Earlier()));
                // Closing: No to "Save current changes?" leaves nothing to ask about at the next start, and the work is still in the earlier copies.
                window.Recover(Small("etabs"), Path.Combine(folder, "Tower B.EDB")); AutoSave.Save(window); Check(File.Exists(AutoSave.CopyFile), "no recovery copy");
                AutoSave.SetAside(window); AutoSave.WaitForLeft();
                Check(!File.Exists(AutoSave.CopyFile) && Earlier().Any(f => Path.GetFileName(f).StartsWith("Tower B ")), "after No the changes are asked about again, or gone: " + string.Join(", ", Earlier()));
                AutoSave.Save(window); Check(File.Exists(AutoSave.CopyFile), "closed with no answer (Windows shuts down): the changes are not kept for the next start");
            }
            finally { CrashNotes.FolderOverride = null; if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        });
        yield return ("edit: what the page finishes after a drawing (join) is undone together with it", () =>
        {
            var link = new OfflineEtabs(Templates.ConcreteFrame("Join", [6, 6], [6, 6], 2, 3));
            JsonObject Do(string ask) { var a = (JsonObject)JsonNode.Parse(CsiProMax.Assistant.Tools.HandModel.Handle(link, System.Text.Json.JsonDocument.Parse(ask).RootElement).ToJsonString())!; Check((bool)a["ok"]!, ask + ": " + a["error"]); return a; }
            var beam = link.Frames()[0].Name; var before = ModelFile.ToJson(link.Model);
            foreach (var join in new[] { true, false })
            {
                Do($$"""{"tool":"assign_frame_data","args":{"objects":["{{beam}}"],"angle":30} }"""); var drawn = ModelFile.ToJson(link.Model);
                Do($$"""{"tool":"assign_frame_data","args":{"objects":["{{beam}}"],"release_i":["M2","M3"],"release_j":["M2","M3"]}{{(join ? ",\"join\":true" : "")}} }"""); var after = ModelFile.ToJson(link.Model);
                Check(after != drawn, "nothing was assigned");
                Do("""{"undo":true}"""); Check(ModelFile.ToJson(link.Model) == (join ? before : drawn), $"join {join}: one Undo does not give the model from before");
                if (join) { Do("""{"redo":true}"""); Check(ModelFile.ToJson(link.Model) == after, "one Redo does not bring both back"); }
                Do("""{"undo":true}""");
            }
        });
        yield return ("toolbar: the buttons that did nothing or something else than their menu line (F40 to F49)", () =>
        {
            var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            foreach (var (fault, text) in new[] { ("F40", "if (name === \"eng:clear\") return window.cpmLive ? act(\"m:etn:lock\") : engineClear();"), ("F41", "if (name === \"print\") return window.print();"),
                ("F42", "[\"tnd\", \"Set Named View\", live ? \"m:etv:named\" : \"\"]"), ("F43", "[\"story\", \"Story Response Plots\", \"dlg:storyPlot\", \"story\"]"), ("F45", "...(safe ? [] : [[\"dqbr\""),
                ("F46", "if (name === \"r:model\" && $(\"colour\").value === \"ratio\")"), ("F47", "[\"tyz\", \"Set YZ View\", \"v:yz\"]"), ("F49", "return engineRun(\"design\", name.slice(11));") })
                Check(page.Contains(text), fault + " is back");
        });
        yield return ("Automatic backup: the program's own Auto Save Model saves at its interval in the three programs", () =>
        {
            var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            Check(page.Contains("etoAutoAt = Date.now(); act(\"m:save\");") && page.Contains("sapAutoTimer = setInterval("), "the interval set in Auto Save Model saves nothing");
        });
    }
}
