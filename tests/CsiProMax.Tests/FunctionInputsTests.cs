using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Lateral;
using CsiProMax.Model;

/// <summary>A function of a code or a wave keeps its code and inputs on an ETABS model, and each edition its own curve (FC-E2-R, 2026-12-23).</summary>
static class FunctionInputsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static double At(List<(double T, double Sa)> curve, double t) => curve.First(p => Math.Abs(p.T - t) < 1e-9).Sa;

    static List<(double T, double Sa)> Curve(string code, params (string, string)[] values) => LateralLoads.SpectrumPoints(code, values.ToDictionary(v => v.Item1, v => v.Item2));

    static void Near(double got, double want, string what) => Check(Math.Abs(got - want) < 2e-6, $"{what}: {got}, not {want}");

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("function inputs: Italian NTC 2008 and 2018 give the Italian curve from PGA, F0 and Tc*, not Eurocode 8's", () =>
        {
            foreach (var code in LateralLoads.NtcCodes)
            {
                // ETABS's form at its own values: Ss 1.2 on soil B, so the plateau is 0.1972 x 1.2 x 2.4438.
                var c = Curve(code);
                Near(At(c, 0.2), 0.578301, code + " plateau");
                Near(At(c, 0), 0.23664, code + " at 0 s");
                Check(c.Any(p => p.T == 0.4566) && c.Any(p => p.T == 0.1522) && c.Any(p => p.T == 2.3888), code + " turns at Tb, Tc and Td");
                Near(At(Curve(code, ("PGA", "0.2"), ("F0", "2.5"), ("TcStar", "0.3"), ("q", "3"), ("SoilType", "A")), 7), 0.04, code + " is at least 0.2 ag");
                foreach (var bad in new[] { ("ag", "0.25"), ("F0", "2.5") })
                    try { Curve(code, bad); throw new Exception(code + " took " + bad.Item1 + " alone"); } catch (ArgumentException ex) { Check(ex.Message.Contains("PGA"), ex.Message); }
            }
        });
        yield return ("function inputs: NBCC 2005 and 2010 hold half of S(2.0) from 4 s, 2015 goes to S(10.0), 2020 is log-log", () =>
        {
            (string, string)[] v = [("Sa02", "1.95"), ("Sa05", "1.56"), ("Sa10", "0.9"), ("Sa20", "0.542")];
            foreach (var y in new[] { "2005", "2010" })
            {
                var c = Curve("NBCC " + y, v);
                Near(At(c, 4), 0.271, y + " at 4 s"); Near(At(c, 8), 0.271, y + " at 8 s"); Near(At(c, 3), 0.4065, y + " at 3 s");
                try { Curve("NBCC " + y, [.. v, ("Sa50", "0.1")]); throw new Exception(y + " took S(5.0)"); } catch (ArgumentException ex) { Check(ex.Message.Contains("half of S(2.0)"), ex.Message); }
            }
            (string, string)[] all = [.. v, ("Sa50", "0.131"), ("Sa100", "0.0502")];
            Near(At(Curve("NBCC 2015", all), 3), 0.405, "2015 at 3 s");
            // The picture of the program's form shows the points from 0.2 to 0.5 s; 3 s is the same rule carried on (docs/NOT-PROVEN.md).
            Near(At(Curve("NBCC 2020", all), 0.3), 1.766653, "2020 at 0.3 s"); Near(At(Curve("NBCC 2020", all), 3), 0.28913, "2020 at 3 s");
        });
        yield return ("function inputs: IS 1893:2002 and 2016 share Sa/g, and ETABS's two forms scale it", () =>
        {
            Check(Curve("IS 1893:2002").SequenceEqual(Curve("IS 1893:2016")), "one figure in both editions");
            Near(EtabsFunctionInputs.OfCode("IS 1893:2002", new Dictionary<string, string>())!.Value.Factor, 0.24, "2002: Z");
            var v = EtabsFunctionInputs.OfCode("IS 1893:2016", new Dictionary<string, string>())!.Value;
            Near(v.Factor, 0.024, "2016: Z/2 I/R"); Check(v.Values["Zone"] == "IV", "zone IV is 0.24");
        });
        yield return ("function inputs: a NBCC 2020 spectrum says which part of it is not proven, in the preview too, and 2015 says nothing", () =>
        {
            foreach (var (code, says) in new[] { ("NBCC 2020", true), ("NBCC2020", true), ("NBCC 2015", false), ("Italian NTC 2018", false) })
                foreach (var preview in new[] { true, false })
                {
                    var link = new OfflineEtabs(Templates.ConcreteFrame("Functions", [6], [4], 1, 3.2));
                    var answer = CaseTools.All.Single(t => t.Name == "define_function").Run(JsonDocument.Parse(JsonSerializer.Serialize(new { name = "F", kind = "spectrum", from = "code", code, preview })).RootElement, link)!.ToJsonString();
                    Check(answer.Contains("Not proven") == says, $"{code}, preview {preview}: {answer[..Math.Min(300, answer.Length)]}");
                }
        });
        yield return ("function inputs: the form for a code's spectrum asks for the inputs its spectrum takes", () =>
        {
            // SAFE's form is this one: it sent Eurocode 8's ag for NTC, and showed S(5.0) for NBCC 2005 (2026-12-23).
            var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            var part = page[page.IndexOf("const fnSpectrumInputs", StringComparison.Ordinal)..];
            part = part[..part.IndexOf("async function hmFunctions", StringComparison.Ordinal)];
            foreach (var (key, value) in LateralLoads.NtcInputs) Check(System.Text.RegularExpressions.Regex.IsMatch(part, $"n\\(\"{key}\", \"[^\"]*\", \"{System.Text.RegularExpressions.Regex.Escape(value)}\""), $"{key} with {value} is in the form");
        });
        yield return ("function inputs: define_function by a code or a wave keeps ETABS's own table; SAP2000's model and values ETABS works out itself keep points", () =>
        {
            var link = new OfflineEtabs(Templates.ConcreteFrame("Functions", [6], [4], 1, 3.2));
            void Do(object args) => CaseTools.All.Single(t => t.Name == "define_function").Run(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, link);
            string? Table(string name) => EtabsFunctions.Find(link.Model, name);
            foreach (var (code, table) in new[] { ("ASCE 7-16", "ASCE7-16"), ("ASCE 7-10", "ASCE7-10"), ("ASCE 7-05", "ASCE7-05"), ("UBC 97", "UBC 97"), ("Eurocode 8 2004", "Eurocode8-2004"), ("IS 1893:2002", "IS1893 2002"),
                ("IS 1893:2016", "IS1893 2016"), ("NBCC 2005", "NBCC2005"), ("NBCC 2010", "NBCC2010"), ("NBCC 2015", "NBCC2015"), ("NBCC 2020", "NBCC2020"), ("Italian NTC 2008", "Italian NTC2008"), ("Italian NTC 2018", "Italian NTC2018") })
            {
                Do(new { name = "F " + code, kind = "spectrum", from = "code", code });
                Check(Table("F " + code) == "Functions - Response Spectrum - " + table, $"{code} is in {Table("F " + code)}");
            }
            var asce = EtabsFunctions.Parameters(link.Model, "Functions - Response Spectrum - ASCE7-16", "F ASCE 7-16");
            Check(asce["Ss"] == "1.5" && asce["SiteClass"] == "D" && asce["Fa"] == "1" && asce["DampRatio"] == "0.05", "ASCE 7-16's inputs: " + string.Join(", ", asce));
            foreach (var wave in new[] { "sine", "cosine", "sawtooth", "triangular" })
            {
                Do(new { name = "W " + wave, kind = "history", from = wave, period = 1.0, cycles = 2, amplitude = 1.5 });
                Check(string.Equals(Table("W " + wave), "Functions - Time History - " + wave, StringComparison.OrdinalIgnoreCase), wave);
            }
            Do(new { name = "W ramp", kind = "history", from = "ramp", ramp_time = 1.0, max_time = 20.0, amplitude = 1.0 });
            Do(new { name = "W per", kind = "history", from = "periodic", cycles = 3, points = new[] { new[] { 0.0, 0 }, [0.5, 1], [1, 0] } });
            Check(Table("W ramp") is not null && EtabsFunctions.Points(link.Model, Table("W per")!, "W per").Count == 3, "a ramp, and one cycle of a user periodic");
            Do(new { name = "SDS", kind = "spectrum", from = "code", code = "ASCE 7-16", values = new { SDS = "1", SD1 = "0.4" } });
            Do(new { name = "S6", kind = "history", from = "sine", period = 1.0, cycles = 2, steps_per_cycle = 6 });
            Check(Table("SDS") is null && Table("S6") is null, "SDS given, or 6 steps a cycle: points");
            link.Model.Target = "sap2000";
            Do(new { name = "SAP", kind = "spectrum", from = "code", code = "ASCE 7-16" });
            Check(Table("SAP") is null, "not on a SAP2000 model");
        });
    }
}
