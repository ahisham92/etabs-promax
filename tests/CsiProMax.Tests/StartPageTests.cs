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
            var s = StartPage.State("0.0.0", null);
            Check(((JsonArray)s["news"]!).Count > 0 && ((JsonArray)s["handbook"]!).Count > 5, "no news or handbook");
        });
    }
}
