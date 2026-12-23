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
            // Log-log to 10 s: the picture of the form at 0.3 s, and ETABS's own points of F309.
            var f309 = Curve("NBCC 2020", ("Sa02", "2.0004"), ("Sa05", "1.6221"), ("Sa10", "0.9579"), ("Sa20", "0.59458"), ("Sa50", "0.16845"), ("Sa100", "0.084112"));
            Near(At(f309, 0.6), 1.412234, "F309 at 0.6 s"); Near(At(f309, 1.5), 0.724717, "F309 at 1.5 s"); Near(At(f309, 2.4), 0.462618, "F309 at 2.4 s"); Near(At(f309, 3.3), 0.29844, "F309 at 3.3 s"); Near(At(f309, 6), 0.140325, "F309 at 6 s");
            Near(At(Curve("NBCC 2020", all), 0.3), 1.766653, "2020 at 0.3 s"); Near(At(Curve("NBCC 2020", all), 3), 0.28913, "2020 at 3 s");
        });
        yield return ("function inputs: IS 1893:2002 and 2016 share Sa/g but for soil III past 4 s, and ETABS's two forms scale it", () =>
        {
            Check(Curve("IS 1893:2002").SequenceEqual(Curve("IS 1893:2016")), "soil II: one figure in both editions");
            // 6.4.2 of 2016 prints 0.42; ETABS's F149 (zone V, I 1.0249, R 5.1149) has 0.015148 from 4.5 to 10 s, and its F153 of 2002 goes on with 1.67 / 4.
            var soft = Curve("IS 1893:2016", ("Soil", "III"));
            Near(At(soft, 4), 0.4175, "2016, III at 4 s"); Near(At(soft, 4.5) * 0.36 / 2 * 1.0249 / 5.1149, 0.015148, "2016, III past 4 s, F149"); Near(At(soft, 8), 0.42, "2016, III at 8 s");
            Near(At(Curve("IS 1893:2002", ("Soil", "III")), 6), 0.4175, "2002, III past 4 s");
            Near(At(Curve("IS 1893:2016", ("Soil", "I")), 6), 0.25, "I"); Near(At(Curve("IS 1893:2016", ("Soil", "II")), 6), 0.34, "II");
            Near(EtabsFunctionInputs.OfCode("IS 1893:2002", new Dictionary<string, string>())!.Value.Factor, 0.24, "2002: Z");
            var v = EtabsFunctionInputs.OfCode("IS 1893:2016", new Dictionary<string, string>())!.Value;
            Near(v.Factor, 0.024, "2016: Z/2 I/R"); Check(v.Values["Zone"] == "IV", "zone IV is 0.24");
        });
        yield return ("function inputs: KBC 2016 has its own Fa and Fv and no long period, as ETABS's own points show", () =>
        {
            List<(double T, double Sa)> Kbc(string ss, string s1, string site) => LateralLoads.SpectrumPoints("KBC 2016", new() { ["Ss"] = ss, ["S1"] = s1, ["SiteClass"] = site }, 10);
            // F219: rock SB takes 1 and 1 (ASCE 7-16's 0.9 and 0.8 until 2026-12-23), and 1/T goes on to 10 s (ASCE 7's 8 s until then).
            var b = Kbc("0.5774", "0.2463", "B");
            Near(At(b, 0), 0.153973, "SB at 0 s"); Near(At(b, 1), 0.1642, "SB at 1 s"); Near(At(b, 7), 0.023457, "SB at 7 s"); Near(At(b, 8.5), 0.019318, "SB at 8.5 s"); Near(At(b, 10), 0.01642, "SB at 10 s");
            Near(At(Kbc("0.5777", "0.2466", "A"), 10), 0.013152, "F222, SA at 10 s");
            Near(At(Kbc("0.578", "0.2469", "E"), 0), 0.264, "F225, SE at 0 s: Fa between 1.9 and 1.3");
        });
        yield return ("function inputs: the vertical Italian spectrum starts from ag S, 1/(eta F0) of 3.2.10", () =>
        {
            foreach (var (year, pga, f0, star, h, xi, at0) in new[] { ("2008", "0.221788", "2.58269", "0.369892", "1.0867", "5.4167", 0.141007), ("2018", "0.223988", "2.58489", "0.372092", "1.0889", "5.4189", 0.14311) })
                Near(At(Curve("Italian NTC " + year, ("PGA", pga), ("F0", f0), ("TcStar", star), ("SpecType", "Elastic Vertical"), ("SoilType", "B"), ("Topography", "T1"), ("hOverH", h), ("Xi", xi)), 0), at0, year + " at 0 s");
            // F168: the design one never goes under 0.2 ag.
            var design = Curve("Italian NTC 2008", ("PGA", "0.221888"), ("F0", "2.58279"), ("TcStar", "0.369992"), ("SpecType", "Design Vertical"), ("SoilType", "B"), ("Topography", "T1"), ("hOverH", "1.0868"), ("q", "1.1068"));
            Near(At(design, 0), 0.141102, "design at 0 s"); Near(At(design, 1), 0.049391, "design at 1 s"); Near(At(design, 2), 0.044378, "design at 2 s");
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
