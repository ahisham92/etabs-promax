using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CsiProMax.Host;

/// <summary>
/// What the Engine's Site Design Criteria form asks the internet (Ahmed 2026-12-31: "site maps with seismic values", for ETABS,
/// SAP2000 and SAFE): a place by its name or address, the map's tiles, and the seismic design values of ASCE 7-16 and 7-22
/// (and, for the forms that take Ss and S1 by the place, of ASCE 7-05, 7-10 and AASHTO 2009).
/// The address search and the reading of the USGS answer are after Joey's (cubicrootofi) UsgsDesignMaps.cs and SiteGeocoder.cs of
/// Cobalt, used with the author's approval as told by Ahmed on 2026-12-31.
///
/// What goes out is only what the engineer types or picks: the words searched for to OpenStreetMap's search (only on Find), the map
/// squares looked at to OpenStreetMap, and the coordinates, code edition, risk category and site class to the USGS (only on Get
/// Values). Nothing of the model or the project. OpenStreetMap's terms are kept: a name of its own on every request, no more than
/// one search a second, none while typing, every answer kept on this PC (tiles for 7 days at least), and its credit on the map.
/// </summary>
internal static class SiteLookup
{
    /// <summary>The name each request goes out under, the same in every version, as the OpenStreetMap terms ask.</summary>
    internal const string Agent = "CSI-ProMax/1.0 (structural engineering desktop app)";

    internal sealed record Reply(int Status, byte[] Body, string? ETag = null, DateTimeOffset? Until = null);

    /// <summary>Asks an address, with the ETag of the kept copy when there is one. The tests put their own in its place.</summary>
    internal static Func<Uri, string?, CancellationToken, Task<Reply>> Fetch = FetchAsync;

    /// <summary>Where answers are kept on this PC. The tests give their own folder.</summary>
    internal static string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CsiProMax", "Site");

    private static readonly Lazy<HttpClient> Http = new(() =>
    {
        // The company's proxy with the PC's own Windows sign-in, as a browser passes it.
        var client = new HttpClient(new HttpClientHandler { DefaultProxyCredentials = System.Net.CredentialCache.DefaultCredentials }) { Timeout = TimeSpan.FromSeconds(30) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(Agent);
        return client;
    });

    private static async Task<Reply> FetchAsync(Uri uri, string? etag, CancellationToken stop)
    {
        using var ask = new HttpRequestMessage(HttpMethod.Get, uri);
        if (etag is not null && EntityTagHeaderValue.TryParse(etag, out var tag)) ask.Headers.IfNoneMatch.Add(tag);
        using var r = await Http.Value.SendAsync(ask, stop).ConfigureAwait(false);
        var age = r.Headers.CacheControl?.MaxAge;
        return new((int)r.StatusCode, await r.Content.ReadAsByteArrayAsync(stop).ConfigureAwait(false), r.Headers.ETag?.ToString(), age is { } a ? DateTimeOffset.UtcNow + a : r.Content.Headers.Expires);
    }

    /// <summary>
    /// The page's question: {"find":"address"}, {"values":{"code","latitude","longitude","risk","site_class"}} or
    /// {"tile":[zoom, column, row]}. A tile answers as a picture, the others as {"ok", ...}.
    /// </summary>
    public static async Task<(byte[] Body, string ContentType)?> AnswerAsync(byte[] body)
    {
        JsonObject answer;
        try
        {
            using var asked = JsonDocument.Parse(body);
            var root = asked.RootElement;
            if (root.TryGetProperty("tile", out var t) && t.ValueKind == JsonValueKind.Array && t.GetArrayLength() == 3)
                return await TileAsync(t[0].GetInt32(), t[1].GetInt32(), t[2].GetInt32()).ConfigureAwait(false) is { } picture ? (picture, "image/png") : (Array.Empty<byte>(), "image/png");
            if (root.TryGetProperty("find", out var find)) answer = await FindAsync(find.GetString() ?? "").ConfigureAwait(false);
            else if (root.TryGetProperty("values", out var v))
                answer = await ValuesAsync(v.GetProperty("code").GetString() ?? "", v.GetProperty("latitude").GetDouble(), v.GetProperty("longitude").GetDouble(), v.GetProperty("risk").GetString() ?? "", v.GetProperty("site_class").GetString() ?? "").ConfigureAwait(false);
            else answer = Refused("The question was not understood.");
        }
        catch (SiteException ex) { answer = Refused(ex.Message); }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { answer = Refused("The answer could not be read: " + ex.Message); }
        return (Encoding.UTF8.GetBytes(answer.ToJsonString()), "application/json");
    }

    private static JsonObject Refused(string why) => new() { ["ok"] = false, ["error"] = why };

    /// <summary>A service that could not be reached or refused, with why.</summary>
    internal sealed class SiteException(string message) : Exception(message);

    private static string N(double v) => v.ToString("R", CultureInfo.InvariantCulture);

    // ---- the address search (OpenStreetMap's Nominatim) ----

    private static readonly SemaphoreSlim OneSearch = new(1, 1);
    private static DateTime _searched = DateTime.MinValue;
    private static readonly Dictionary<string, JsonArray> Found = new(StringComparer.OrdinalIgnoreCase);

    private static async Task<JsonObject> FindAsync(string words)
    {
        words = words.Trim();
        if (words.Length == 0) throw new SiteException("Type an address or a place first.");
        await OneSearch.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!Found.TryGetValue(words, out var places))
            {
                var wait = _searched.AddSeconds(1.1) - DateTime.UtcNow;
                if (wait > TimeSpan.Zero) await Task.Delay(wait).ConfigureAwait(false);
                _searched = DateTime.UtcNow;
                var r = await AskAsync(new Uri("https://nominatim.openstreetmap.org/search?format=jsonv2&limit=5&q=" + Uri.EscapeDataString(words)), "OpenStreetMap's address search").ConfigureAwait(false);
                if (r.Status != 200) throw new SiteException($"OpenStreetMap's address search answered {r.Status}. Type the coordinates, or click the map.");
                places = Places(Encoding.UTF8.GetString(r.Body));
                Found[words] = places;
            }
            return new JsonObject { ["ok"] = true, ["places"] = places.DeepClone() };
        }
        finally { OneSearch.Release(); }
    }

    internal static JsonArray Places(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var list = new JsonArray();
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return list;
        foreach (var p in doc.RootElement.EnumerateArray())
            if (Number(p, "lat") is { } lat && Number(p, "lon") is { } lon)
                list.Add(new JsonObject { ["name"] = Text(p, "display_name") ?? "", ["latitude"] = lat, ["longitude"] = lon });
        return list;
    }

    private static async Task<Reply> AskAsync(Uri uri, string who, string? etag = null)
    {
        try { return await Fetch(uri, etag, CancellationToken.None).ConfigureAwait(false); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            throw new SiteException($"{who} could not be reached from this PC ({(ex is TaskCanceledException ? "no answer in 30 seconds" : ex.Message)}).");
        }
    }

    // ---- the map ----

    /// <summary>One square of OpenStreetMap's standard map, from the copy kept on this PC while it is fresh; null when there is none.</summary>
    private static async Task<byte[]?> TileAsync(int zoom, int column, int row)
    {
        if (zoom is < 0 or > 19 || column < 0 || row < 0 || column >= 1 << zoom || row >= 1 << zoom) return null;
        var file = Path.Combine(Folder, "tiles", $"{zoom}-{column}-{row}.png");
        string note = file + ".txt";
        string? etag = null;
        var kept = false;
        try
        {
            if (File.Exists(file) && File.Exists(note))
            {
                var said = File.ReadAllLines(note);
                kept = true; etag = said.Length > 1 && said[1].Length > 0 ? said[1] : null;
                if (DateTimeOffset.TryParse(said[0], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var until) && until > DateTimeOffset.UtcNow) return File.ReadAllBytes(file);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or IndexOutOfRangeException) { kept = false; etag = null; }
        try
        {
            var r = await AskAsync(new Uri($"https://tile.openstreetmap.org/{zoom}/{column}/{row}.png"), "OpenStreetMap's map", etag).ConfigureAwait(false);
            if (r.Status == 304 && kept) { Keep(note, null, r, etag); return File.ReadAllBytes(file); }
            if (r.Status == 200) { Keep(note, file, r, r.ETag); return r.Body; }
        }
        catch (SiteException) { }
        try { return kept ? File.ReadAllBytes(file) : null; } catch (IOException) { return null; }
    }

    private static void Keep(string note, string? file, Reply r, string? etag)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(note)!);
            if (file is not null) File.WriteAllBytes(file, r.Body);
            var week = DateTimeOffset.UtcNow.AddDays(7);
            File.WriteAllLines(note, [(r.Until is { } u && u > week ? u : week).ToString("O", CultureInfo.InvariantCulture), etag ?? ""]);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* asked again next time */ }
    }

    // ---- the USGS's values ----

    /// <summary>The values each edition's answer is read for, in the order the form lists them.</summary>
    internal static readonly string[] Names716 = ["Ss", "S1", "Fa", "Fv", "SMS", "SM1", "SDS", "SD1", "TL", "PGAM"], Names722 = ["Ss", "S1", "SMS", "SM1", "SDS", "SD1", "TL", "PGAM"];

    /// <summary>The older maps, asked only by the "?" of a seismic form that goes by the place (Ahmed 2027-01-01): what those forms take from them.</summary>
    internal static readonly string[] NamesOlder = ["Ss", "S1", "TL"], NamesAashto = ["Ss", "S1", "PGA"];

    internal static Uri UsgsAddress(string code, double latitude, double longitude, string risk, string siteClass)
    {
        var edition = code switch { "ASCE 7-16" => "asce7-16", "ASCE 7-22" => "asce7-22", "ASCE 7-10" => "asce7-10", "ASCE 7-05" => "asce7-05", "AASHTO 2009" => "aashto-2009", _ => throw new SiteException($"The USGS gives values for ASCE 7-05 to ASCE 7-22 and AASHTO 2009, not {code}.") };
        if (!(latitude is >= -90 and <= 90 && longitude is >= -180 and <= 180)) throw new SiteException("The latitude is from -90 to 90 degrees and the longitude from -180 to 180.");
        if (siteClass.Length is 0 or > 12 || !siteClass.All(char.IsAsciiLetter)) throw new SiteException("Choose a site class.");
        if (risk is not ("I" or "II" or "III" or "IV")) throw new SiteException("The risk category is I, II, III or IV.");
        return new($"https://earthquake.usgs.gov/ws/building-codes/{edition}/calculate?latitude={N(latitude)}&longitude={N(longitude)}&riskCategory={risk}&siteClass={Uri.EscapeDataString(siteClass)}&title=CSI-ProMax");
    }

    private static async Task<JsonObject> ValuesAsync(string code, double latitude, double longitude, string risk, string siteClass)
    {
        var uri = UsgsAddress(code, latitude, longitude, risk, siteClass);
        var file = Path.Combine(Folder, "usgs", string.Join("_", code.Replace(' ', '-'), N(latitude), N(longitude), risk, siteClass) + ".json");
        try
        {
            var r = await AskAsync(uri, "The USGS service").ConfigureAwait(false);
            var said = Encoding.UTF8.GetString(r.Body).TrimStart();
            if (!said.StartsWith('{')) throw new SiteException($"The USGS service answered {r.Status} with no values.");
            var read = Usgs(said, code); // a refusal ends here and is not kept
            try { Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file, said); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* only the copy for when there is no internet */ }
            return read;
        }
        catch (SiteException ex) when (ex.Message.Contains("could not be reached") && File.Exists(file))
        {
            var kept = Usgs(File.ReadAllText(file), code);
            ((JsonArray)kept["notes"]!).Insert(0, ex.Message + " These are its earlier answer for the same site, kept on this PC.");
            kept["kept"] = true;
            return kept;
        }
    }

    /// <summary>The USGS's answer as the form takes it; a value it gives none for is null (Fv, SM1 and SD1 where ASCE 7-16 11.4.8 asks for a site-specific study).</summary>
    internal static JsonObject Usgs(string json, string code)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.TryGetProperty("detail", out var detail))
            throw new SiteException("The USGS service refused the request: " + (detail.ValueKind == JsonValueKind.Array ? string.Join("; ", detail.EnumerateArray().Select(x => Text(x, "msg") ?? x.ToString())) : detail.ToString()));
        var request = Object(root, "request");
        var status = request is { } rq ? Text(rq, "status") : null;
        root.TryGetProperty("response", out var response);
        if (status != "success" || response.ValueKind != JsonValueKind.Object)
            throw new SiteException("The USGS service has no values for this site: " + (response.ValueKind == JsonValueKind.String ? response.GetString() : status ?? "its answer was not understood") + ".");
        static string Bare(string s) => new(s.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
        if (Text(request!.Value, "referenceDocument") is { } reference && Bare(reference) != Bare(code)) throw new SiteException($"The USGS service answered for {reference}, not {code}.");
        var data = Object(response, "data") ?? throw new SiteException("The USGS service's answer has no values.");
        var values = new JsonObject();
        var notes = new JsonArray();
        foreach (var name in code switch { "ASCE 7-16" => Names716, "ASCE 7-22" => Names722, "AASHTO 2009" => NamesAashto, _ => NamesOlder })
        {
            var x = Number(data, name.ToLowerInvariant());
            values[name] = x;
            if (x is null) notes.Add($"The USGS gives no {name} for this site.");
        }
        foreach (var (key, name) in new[] { ("fa_note", "Fa"), ("fv_note", "Fv"), ("fpga_note", "FPGA") })
            if (Text(data, key) is { Length: > 0 } said) notes.Add($"{name}: {said}");
        JsonArray? spectrum = null;
        if (Object(data, "multiPeriodDesignSpectrum") is { } s && s.TryGetProperty("periods", out var t) && s.TryGetProperty("ordinates", out var sa)
            && t.ValueKind == JsonValueKind.Array && sa.ValueKind == JsonValueKind.Array && t.GetArrayLength() == sa.GetArrayLength() && t.GetArrayLength() > 1)
            spectrum = new JsonArray(t.EnumerateArray().Zip(sa.EnumerateArray(), (a, b) => (JsonNode)new JsonArray(a.GetDouble(), b.GetDouble())).ToArray());
        else if (code == "ASCE 7-22") notes.Add("The USGS gives no multi-period design spectrum for this site.");
        return new JsonObject
        {
            ["ok"] = true, ["code"] = code, ["values"] = values, ["spectrum"] = spectrum, ["sdc"] = Text(data, "sdc"), ["notes"] = notes,
            ["service"] = Text(root, "name") ?? "USGS seismic design web service", ["asked"] = Text(request.Value, "url"), ["date"] = Text(request.Value, "date"),
            ["data_version"] = Object(response, "metadata") is { } meta ? Text(meta, "modelVersion") : null,
        };
    }

    private static JsonElement? Object(JsonElement e, string key) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Object ? v : null;
    private static string? Text(JsonElement e, string key) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static double? Number(JsonElement e, string key)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(key, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number) return v.GetDouble();
        return v.ValueKind == JsonValueKind.String && double.TryParse(v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : null;
    }
}
