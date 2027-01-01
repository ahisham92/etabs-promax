using System.Text;
using System.Text.Json.Nodes;
using CsiProMax.Host;

/// <summary>
/// The Site Design Criteria form's questions to OpenStreetMap and the USGS (Ahmed 2026-12-31). No test goes on the internet: the
/// answers here are samples in the services' own shape, with values made up for the test.
/// </summary>
static class SiteTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static string Refusal(Action a) { try { a(); } catch (SiteLookup.SiteException ex) { return ex.Message; } return ""; }

    const string Sample16 = """{"name":"ASCE7-16 Web Services","request":{"status":"success","date":"2026-12-18T10:00:00Z","url":"https://earthquake.usgs.gov/x","referenceDocument":"ASCE7-16"},"response":{"data":{"ss":1.97,"s1":0.702,"fa":1,"fv":null,"fv_note":"See Section 11.4.8","sms":1.97,"sm1":null,"sds":1.313,"sd1":null,"tl":8,"pgam":0.92,"sdc":null},"metadata":{"modelVersion":"v4.0.x"}}}""";
    const string Sample22 = """{"name":"ASCE7-22 Web Services","request":{"status":"success","date":"2026-12-18T10:00:00Z","referenceDocument":"ASCE7-22"},"response":{"data":{"ss":2.1,"s1":0.75,"sms":2.2,"sm1":1.8,"sds":1.47,"sd1":1.2,"tl":8,"pgam":0.9,"sdc":"D","multiPeriodDesignSpectrum":{"periods":[0,0.2,1],"ordinates":[0.6,1.47,1.2]}}}}""";

    /// <summary>Asks the page's question with the services and the kept folder replaced, and puts both back.</summary>
    static T With<T>(Func<Uri, string?, SiteLookup.Reply> service, Func<Func<string, (JsonNode? Json, byte[] Body)>, T> body)
    {
        var (fetch, folder) = (SiteLookup.Fetch, SiteLookup.Folder);
        var temp = Directory.CreateTempSubdirectory("cpm-site").FullName;
        try
        {
            SiteLookup.Fetch = (uri, etag, _) => Task.FromResult(service(uri, etag));
            SiteLookup.Folder = temp;
            return body(question =>
            {
                var a = SiteLookup.AnswerAsync(Encoding.UTF8.GetBytes(question)).GetAwaiter().GetResult()!.Value;
                return (a.ContentType == "application/json" ? JsonNode.Parse(a.Body) : null, a.Body);
            });
        }
        finally { (SiteLookup.Fetch, SiteLookup.Folder) = (fetch, folder); Directory.Delete(temp, true); }
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("the site's USGS values: a value the USGS leaves out stays empty with its note, the multi-period spectrum comes as points", () =>
        {
            var a = SiteLookup.Usgs(Sample16, "ASCE 7-16");
            Check(a["values"]!["SDS"]!.GetValue<double>() == 1.313 && a["values"]!["Fv"] is null && a["values"]!["SD1"] is null, "7-16's values");
            Check(a["notes"]!.ToJsonString().Contains("Fv: See Section 11.4.8") && a["notes"]!.ToJsonString().Contains("no SD1"), a["notes"]!.ToJsonString());
            var b = SiteLookup.Usgs(Sample22, "ASCE 7-22");
            Check(b["spectrum"]!.AsArray().Count == 3 && b["spectrum"]![1]![1]!.GetValue<double>() == 1.47 && b["sdc"]!.GetValue<string>() == "D" && b["values"]!.AsObject().ContainsKey("Fa") == false, "7-22's values");
            Check(Refusal(() => SiteLookup.Usgs(Sample16, "ASCE 7-22")).Contains("not ASCE 7-22"), "one edition's answer is never taken for the other's");
            Check(Refusal(() => SiteLookup.Usgs("""{"detail":[{"msg":"Input should be less than 90"}]}""", "ASCE 7-16")).Contains("less than 90"), "a refusal is said");
            Check(Refusal(() => SiteLookup.Usgs("""{"request":{"status":"error"},"response":"No data at this location"}""", "ASCE 7-16")).Contains("No data at this location"), "outside the maps");
        });
        yield return ("the site's questions carry only the place, code, risk category and site class", () =>
        {
            var uri = SiteLookup.UsgsAddress("ASCE 7-22", 34.05, -118.25, "II", "CD").ToString();
            Check(uri == "https://earthquake.usgs.gov/ws/building-codes/asce7-22/calculate?latitude=34.05&longitude=-118.25&riskCategory=II&siteClass=CD&title=CSI-ProMax", uri);
            Check(Refusal(() => SiteLookup.UsgsAddress("ASCE 7-02", 1, 1, "II", "D")).Contains("not ASCE 7-02"), "another edition");
            Check(Refusal(() => SiteLookup.UsgsAddress("ASCE 7-16", 91, 1, "II", "D")) != "" && Refusal(() => SiteLookup.UsgsAddress("ASCE 7-16", 1, 1, "II", "D&x=1")) != "" && Refusal(() => SiteLookup.UsgsAddress("ASCE 7-16", 1, 1, "V", "D")) != "", "what is not a site");
        });
        yield return ("a seismic form's Ss and S1 by the place: each code asks for its own maps, and an answer for others is not taken (Ahmed 2027-01-01)", () =>
        {
            foreach (var (code, path) in new[] { ("ASCE 7-05", "asce7-05"), ("ASCE 7-10", "asce7-10"), ("AASHTO 2009", "aashto-2009") })
                Check(SiteLookup.UsgsAddress(code, 34, -118, "II", "D").AbsolutePath == $"/ws/building-codes/{path}/calculate", code);
            static string Answer(string of) => """{"request":{"status":"success","referenceDocument":"OF"},"response":{"data":{"ss":1.5,"s1":0.6,"pga":0.7,"tl":8}}}""".Replace("OF", of);
            var old = SiteLookup.Usgs(Answer("ASCE7-10"), "ASCE 7-10")["values"]!; var road = SiteLookup.Usgs(Answer("AASHTO-2009"), "AASHTO 2009")["values"]!;
            Check(old["Ss"]!.GetValue<double>() == 1.5 && old["S1"]!.GetValue<double>() == 0.6 && road["PGA"]!.GetValue<double>() == 0.7, "what the forms take");
            Check(Refusal(() => SiteLookup.Usgs(Answer("ASCE7-05"), "ASCE 7-10")).Contains("not ASCE 7-10"), "the 2005 maps for the 2010 code");
            var html = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            Check(html.Contains("\"IBC 2009\": \"ASCE 7-05\"") && html.Contains("\"IBC 2012\": \"ASCE 7-10\"") && html.Contains("Nothing of the model is sent.\";") && !html.Contains("ETABS looks up Ss and S1 of a place in its own data"), "the forms and their maps");
        });
        yield return ("the site's address search is asked once for the same words, no faster than one a second, and the last USGS answer serves without internet", () =>
        {
            var asked = new List<(Uri Uri, DateTime At)>();
            var down = false;
            With((uri, _) =>
            {
                asked.Add((uri, DateTime.UtcNow));
                if (down) throw new HttpRequestException("no internet");
                return new(200, Encoding.UTF8.GetBytes(uri.Host.StartsWith("nominatim") ? """[{"display_name":"A place","lat":"34.05","lon":"-118.25"}]""" : Sample16));
            }, ask =>
            {
                Check(ask("""{"find":"site test one"}""").Json!["places"]![0]!["latitude"]!.GetValue<double>() == 34.05, "the place");
                ask("""{"find":"Site Test One"}"""); ask("""{"find":"site test two"}""");
                Check(asked.Count == 2 && asked[1].At - asked[0].At >= TimeSpan.FromSeconds(1) && asked[0].Uri.Query.EndsWith("&q=site%20test%20one"), $"{asked.Count} searches");
                const string values = """{"values":{"code":"ASCE 7-16","latitude":34.05,"longitude":-118.25,"risk":"II","site_class":"D"}}""";
                Check(ask(values).Json!["kept"] is null, "fresh");
                down = true;
                var kept = ask(values).Json!;
                Check(kept["ok"]!.GetValue<bool>() && kept["kept"]!.GetValue<bool>() && kept["notes"]![0]!.GetValue<string>().Contains("kept on this PC"), "the kept answer says so");
                var other = ask(values.Replace("34.05", "35.05")).Json!;
                Check(!other["ok"]!.GetValue<bool>() && other["error"]!.GetValue<string>().Contains("could not be reached"), "another site has none");
                return 0;
            });
        });
        yield return ("the site map's squares are kept on the PC for a week at least and asked again by their mark", () =>
        {
            var tags = new List<string?>();
            With((_, etag) => { tags.Add(etag); return etag is null ? new(200, [1, 2, 3], "\"a\"") : new(304, []); }, ask =>
            {
                Check(ask("""{"tile":[3,2,1]}""").Body.Length == 3 && ask("""{"tile":[3,2,1]}""").Body.Length == 3 && tags.Count == 1, "kept");
                var note = Path.Combine(SiteLookup.Folder, "tiles", "3-2-1.png.txt");
                Check(DateTimeOffset.Parse(File.ReadAllLines(note)[0]) > DateTimeOffset.UtcNow.AddDays(6.9), "a week");
                File.WriteAllLines(note, [DateTimeOffset.UtcNow.AddDays(-1).ToString("O"), "\"a\""]);
                Check(ask("""{"tile":[3,2,1]}""").Body.Length == 3 && tags.Count == 2 && tags[1] == "\"a\"", "asked with its mark");
                Check(ask("""{"tile":[3,9,1]}""").Body.Length == 0 && tags.Count == 2, "no such square");
                return 0;
            });
        });
        yield return ("the Site Design Criteria form is an Engine command and says what it sends", () =>
        {
            var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            Check(page.Contains("[\"Site Design Criteria...\", \"m:site:criteria\"]") && page.Contains("function siteCriteria("), "the form");
            Check(page.Contains("OpenStreetMap contributors"), "the map's credit");
        });
    }
}
