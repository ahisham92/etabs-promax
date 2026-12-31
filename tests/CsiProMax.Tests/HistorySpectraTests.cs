using System.Text.Json;

/// <summary>
/// The Engine's time history matched to a spectrum, and Engine Commands > Response Spectra of a Time History (Ahmed 2026-12-31): the page's
/// own code run in node, against closed answers of an oscillator and against what a match must do.
/// </summary>
static class HistorySpectraTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static readonly Lazy<string> Html = new(() => File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html")).Replace("\r\n", "\n"));

    /// <summary>A constant of the page, to the line that closes it.</summary>
    public static string Const(string name)
    {
        var h = Html.Value; var i = h.IndexOf($"\nconst {name} = {{", StringComparison.Ordinal);
        Check(i > 0, $"the page has no {name}");
        return h[i..(h.IndexOf("\n};", i, StringComparison.Ordinal) + 3)];
    }

    static JsonElement? Js(string code) => SapTableFormatTests.Node(Const("RS") + Const("sapMatch") + Const("hsCalc") + "\n" + code) is { Length: > 0 } o ? JsonDocument.Parse(o).RootElement : null;

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("history spectra: a constant push gives an oscillator's own peak, 1 + exp(-z pi / sqrt(1 - z2)) times it, and PSV and SD follow by w", () =>
        {
            if (Js("""
                const flat = Array.from({length: 2001}, (_, i) => [i * 0.01, 2]), o = {dampings: [0, 0.05, 0.2], widen: 0, from: 0.5, to: 2, step: 0.5};
                console.log(JSON.stringify(["PSA", "PSV", "SD"].map(kind => hsCalc.curves(flat, {...o, kind}).map(c => c.pts))));
                """) is not { } r) return;
            double At(int kind, int z, int t) => r[kind][z][t][1].GetDouble();
            double[] damp = [0, 0.05, 0.2], T = [0.5, 1, 1.5, 2];
            for (var z = 0; z < 3; z++)
                for (var t = 0; t < 4; t++)
                {
                    var want = 2 * (1 + Math.Exp(-damp[z] * Math.PI / Math.Sqrt(1 - damp[z] * damp[z]))); var w = 2 * Math.PI / T[t];
                    Check(Math.Abs(At(0, z, t) / want - 1) < 0.002, $"PSA at {T[t]} s, damping {damp[z]}: {At(0, z, t)} for {want}");
                    Check(Math.Abs(At(1, z, t) * w / At(0, z, t) - 1) < 1e-9 && Math.Abs(At(2, z, t) * w * w / At(0, z, t) - 1) < 1e-9, "PSV and SD");
                }
        });

        yield return ("history spectra: widening takes the largest value within the share of the frequency, and the boxes take only what makes sense", () =>
        {
            if (Js("""
                const p = [[0.5, 1], [1, 5], [1.5, 1], [2, 1]];
                console.log(JSON.stringify({w: hsCalc.widen(p, 0.15), none: hsCalc.widen(p, 0), z: ["0.05; 0 0.05", "1", "", "a", "0.1,0.2"].map(hsCalc.dampings), s: [hsCalc.steps([[0, 1], [0.1, 1], [0.2, 0]]), hsCalc.steps([[0, 1], [0.1, 1], [0.3, 0]])],
                  near: hsCalc.widen([[0.9, 0], [1, 5], [1.1, 0]], 0.15).map(x => x[1])}));
                """) is not { } r) return;
            Check(r.GetProperty("w")[1][1].GetDouble() == 5 && r.GetProperty("none")[0][1].GetDouble() == 1, "the peak stays");
            Check(r.GetProperty("near").EnumerateArray().All(v => v.GetDouble() == 5), "the peak reaches 15 % of the frequency to each side");
            Check(r.GetProperty("z").GetRawText() == "[[0,0.05],null,null,null,[0.1,0.2]]", "damping ratios: " + r.GetProperty("z").GetRawText());
            Check(r.GetProperty("s")[1].ValueKind == JsonValueKind.Null && Math.Abs(r.GetProperty("s")[0].GetDouble() - 0.1) < 1e-12, "equal steps only");
        });

        yield return ("spectrum matching: both methods bring a record's spectrum to the target, over the range asked for only, and its Fourier transform goes back to the record", () =>
        {
            if (Js("""
                const rec = sapMatch.defaultRecord(), target = [[0.02, 0.4], [0.1, 1], [0.6, 1], [1, 0.6], [4, 0.15]];
                const off = s => Math.sqrt(s.reduce((t, [T, v]) => t + (v / RS.interp(target, T) - 1) ** 2, 0) / s.length), out = {};
                for (const method of ["Frequency", "Time"]) { const m = sapMatch.run(rec, target, {method, damping: 0.05, recur: 10, factor: 2}); out[method] = [off(m.specRef), off(m.spec), m.th.length, rec.length]; }
                const m = sapMatch.run(rec, target, {method: "Frequency", damping: 0.05, range: "User", f1: 1, f2: 5}), far = m.spec.filter(p => p[0] > 0.25 && p[0] < 0.9); out.User = [m.f1, m.f2, off(far)];
                const re = rec.slice(0, 1024).map(p => p[1]), im = re.map(() => 0), was = re.slice(); sapMatch.fft(re, im, false); sapMatch.fft(re, im, true); out.back = Math.max(...re.map((v, i) => Math.abs(v - was[i])));
                console.log(JSON.stringify(out));
                """) is not { } r) return;
            foreach (var method in new[] { "Frequency", "Time" })
            {
                var m = r.GetProperty(method);
                Check(m[1].GetDouble() < 0.12 && m[1].GetDouble() < m[0].GetDouble() / 3, $"{method}: {m[0]} off the target before, {m[1]} after");
                Check(m[2].GetInt32() == m[3].GetInt32(), "as many points as the record");
            }
            Check(r.GetProperty("User")[0].GetDouble() == 1 && r.GetProperty("User")[1].GetDouble() == 5 && r.GetProperty("User")[2].GetDouble() < 0.12, "the user's range: " + r.GetProperty("User").GetRawText());
            Check(r.GetProperty("back").GetDouble() < 1e-12, "the transform goes back");
            foreach (var w in new[] { "Set Matching Parameters", "Show Frequency Content", "Convert to User Defined" }) Check(Html.Value.Contains(w, StringComparison.Ordinal), $"the form has no {w}");
        });
    }
}
