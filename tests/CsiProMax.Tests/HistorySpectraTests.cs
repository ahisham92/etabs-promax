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

        yield return ("spectrum matching: the time domain brings a record's spectrum to the target, over the range asked for only, and its Fourier transform goes back to the record", () =>
        {
            if (Js("""
                const rec = sapMatch.defaultRecord(), target = [[0.02, 0.4], [0.1, 1], [0.6, 1], [1, 0.6], [4, 0.15]];
                const off = s => Math.sqrt(s.reduce((t, [T, v]) => t + (v / RS.interp(target, T) - 1) ** 2, 0) / s.length), out = {};
                for (const method of ["Time"]) { const m = sapMatch.run(rec, target, {method, damping: 0.05, recur: 10, factor: 2}); out[method] = [off(m.specRef), off(m.spec), m.th.length, rec.length]; }
                const m = sapMatch.run(rec, target, {method: "Time", damping: 0.05, recur: 10, factor: 2, range: "User", f1: 1, f2: 5}), far = m.spec.filter(p => p[0] > 0.25 && p[0] < 0.9); out.User = [m.f1, m.f2, off(far)];
                const re = rec.slice(0, 1024).map(p => p[1]), im = re.map(() => 0), was = re.slice(); sapMatch.fft(re, im, false); sapMatch.fft(re, im, true); out.back = Math.max(...re.map((v, i) => Math.abs(v - was[i])));
                console.log(JSON.stringify(out));
                """) is not { } r) return;
            foreach (var method in new[] { "Time" })
            {
                var m = r.GetProperty(method);
                Check(m[1].GetDouble() < 0.12 && m[1].GetDouble() < m[0].GetDouble() / 3, $"{method}: {m[0]} off the target before, {m[1]} after");
                Check(m[2].GetInt32() == m[3].GetInt32(), "as many points as the record");
            }
            Check(r.GetProperty("User")[0].GetDouble() == 1 && r.GetProperty("User")[1].GetDouble() == 5 && r.GetProperty("User")[2].GetDouble() < 0.12, "the user's range: " + r.GetProperty("User").GetRawText());
            Check(r.GetProperty("back").GetDouble() < 1e-12, "the transform goes back");
            foreach (var w in new[] { "Set Matching Parameters", "Show Frequency Content", "Convert to User Defined" }) Check(Html.Value.Contains(w, StringComparison.Ordinal), $"the form has no {w}");
        });

        yield return ("spectrum matching: Program Default in the frequency domain is SAP2000 26.3's own, its record, target and one correction (M1, and MATCH1 from 0.5 to 10 cyc/s, 2027-01-02)", () =>
        {
            if (Js("""
                const its = {M1: [-0.032804,0.010349,-0.117189,-0.161817,-0.449589,0.225811,-0.054657,0.051665,-0.069761,0.09003,0.181073,-0.218908,-0.007721,0.040356,-0.03672,-0.049405,0.050928,-0.028921,0.137995,-0.153623,0.004058,0.115415,0.014339,-0.270351,0.18574,0.045881,0.049757,-0.087835,-0.24691,0.061385,0.014526,0.078397,0.099967,0.045167,0.149723,-0.040549,0.005015,0.029794,-0.036283,-0.08383,-0.048546,0.048857,-0.059013,0.033895,-0.075711,0.021249,0.051171,-0.015384,-0.087393,-0.056658,-0.099423,-0.072108,-0.112273,0.004026,-0.030081,0.041073,0.01587,0.036274,0.004857,-0.023103,-0.011243], MATCH1: [-0.025643,0.029449,-0.079577,-0.138387,-0.482807,0.152925,-0.096578,0.070086,-0.035765,0.082486,0.150935,-0.226018,0.017603,0.064902,-0.019338,-0.037849,0.058477,-0.035651,0.131845,-0.148539,0.004703,0.088424,-0.032712,-0.297108,0.192396,0.062403,0.063906,-0.069154,-0.225445,0.078274,0.020736,0.081961,0.100717,0.029168,0.125969,-0.055234,0.01046,0.041178,-0.036181,-0.089942,-0.036852,0.067735,-0.060999,0.021051,-0.084542,0.017026,0.042052,-0.023402,-0.077238,-0.032395,-0.070389,-0.061535,-0.12002,-0.005211,-0.048737,0.020162,0.000591,0.032862,0.010545,-0.016589,-0.001544]}, out = {};
                for (const k of Object.keys(its)) { const m = sapMatch.run(sapMatch.defaultRecord(), sapMatch.defaultTarget(), k === "M1" ? {method: "Frequency"} : {method: "Frequency", range: "User", f1: 0.5, f2: 10});
                  out[k] = [m.th.length, Math.max(...its[k].map((v, i) => Math.abs(v - m.th[i * 25][1]))), Math.max(...m.th.map(p => Math.abs(p[1]))), m.th[1500][0]]; }
                console.log(JSON.stringify(out));
                """) is not { } r) return;
            foreach (var (k, top) in new[] { ("M1", 0.612527), ("MATCH1", 0.646657) })
            {
                var m = r.GetProperty(k);
                Check(m[0].GetInt32() == 1501 && m[3].GetDouble() == 30, "1,501 points to 30 s");
                Check(m[1].GetDouble() < 1e-4 && Math.Abs(m[2].GetDouble() - top) < 1e-4, $"{k}: {m[1]} g off SAP2000's points, the largest {m[2]}");
            }
        });
    }
}
