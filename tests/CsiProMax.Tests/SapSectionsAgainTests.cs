using System.Reflection;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Sap2000;
using CsiProMax.CsiTables;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>The section values against SAP2000 26.3's own of 2026-12-31 (SECVAL, made through its API), and the step of the Engine's Run that has
/// SAP2000 work out the ones no rule gives.</summary>
static class SapSectionsAgainTests
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }
    static void Near(string what, double ours, double sap, double within) => Check(Math.Abs(ours / sap - 1) <= within, $"{what}: {ours:R}, SAP2000 {sap:R}");

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("sap2000 section values: a channel's and an angle's shear areas and a tube's area are SAP2000's own", () =>
        {
            Dictionary<string, double> Made(int kind, double d, double b, double tf, double tw, double r) =>
                SdbSave.ShapedFields(kind, new() { ["t3"] = $"{d:R}", ["t2"] = $"{b:R}", ["tf"] = $"{tf:R}", ["tw"] = $"{tw:R}", ["FilletRadius"] = $"{r:R}" }) ?? throw new Exception("refused");
            var channel = Made(Channel, 0.282, 0.1, 0.016, 0.01, 0.014);
            Near("channel As2", channel["As2"], 0.0027849224756266505, 1e-8);
            Near("channel As3", channel["As3"], 0.0029460503394522597, 1e-8);
            // The torsion constant where the web is thicker than the flanges, and a trapezoid's shear areas (V02, V07 and V07b).
            Near("channel J", Made(Channel, 0.2, 0.1, 0.005, 0.01, 0.005)["J"], 7.053545167317859e-08, 1e-12);
            foreach (var (d, top, bottom, as2, as3) in new[] { (0.5, 0.05, 0.3, 0.046872879074871164, 0.06686351633135838), (0.5, 0.3, 0.1, 0.1, 0.08318208887784946), (0.5, 0.3, 0.2, 0.11455170400090794, 0.10680100112350831), (0.3025, 0.4552, 0.2402, 0.10110850096416417, 0.09054524449579755), (0.5403, 0.2738, 1.0239, 0.20768990196038373, 0.283478309287247) })
            {
                var made = SdbSave.SapTrapezoid(d, top, bottom);
                Near($"trapezoid {top} / {bottom} As2", made.As2, as2, 1e-12);
                Near($"trapezoid {top} / {bottom} As3", made.As3, as3, 1e-12);
            }
            var angle = Made(Angle, 0.0676, 0.2275, 0.0139, 0.0139, 0.0279);
            Near("angle As3", angle["As3"], 0.0028440827618637777, 1e-6);
            Near("tube area", Made(Tube, 0.3, 0.2, 0.012, 0.012, 0.1)["Area"], 0.009528009367906586, 1e-9);
        });
        yield return ("sap2000 section values: a trapezoid's torsion constant is SAP2000's own, upright, flat or almost a rectangle (SECVAL V07, SECVAL3 X5, 2027-01-01)", () =>
        {
            foreach (var (d, top, bottom, j) in new[] { (0.5, 0.3, 0.05, 0.0007571514556033723), (0.5, 0.1, 0.3, 0.0010208327243956537), (0.5, 0.3, 0.7, 0.008289478401480631), (0.5, 1.15, 0.3, 0.01475543026341673), (0.3, 0.5, 0.4, 0.0023674283115256846), (1.0, 0.7, 0.2, 0.02197230704191054), (1.12, 0.169, 0.9665, 0.04595281976630674), (0.5, 0.3, 2.07, 0.02662819713707595), (0.5, 0.3, 2.4, 0.03056505634429576), (0.5, 0.3, 2.8, 0.03520824788480141), (0.3, 0.3, 0.3001, 0.0011414361609760663), (0.3, 0.3, 0.3085, 0.001173429367099316), (0.5, 0.5, 0.5005, 0.008813248164918817) })
                Near($"trapezoid {d} x {top} / {bottom} J", SdbSave.SapTrapezoidTorsion(d, top, bottom), j, 1e-9);
            // All of a file of depth, top, bottom and J, where one is given.
            if (Environment.GetEnvironmentVariable("CPM_TRAPEZOIDS") is not { Length: > 0 } file) return;
            var off = File.ReadLines(file).Select(l => l.Split(',').Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray()).Where(v => SdbSave.SapTrapezoidUnproven(v[0], v[1], v[2]) is null && Math.Abs(SdbSave.SapTrapezoidTorsion(v[0], v[1], v[2]) / v[3] - 1) > 1e-7).ToList();
            if (off.Count > 0) throw new Exception($"{off.Count} are not SAP2000's: " + string.Join("; ", off.Take(5).Select(v => string.Join(" x ", v))));
        });
        yield return ("sap2000 section values: a tube's shear areas with round corners are SAP2000's own (SECVAL V04, SECVAL3 X1 and X2, 2027-01-01)", () =>
        {
            (double As2, double As3) Made(double d, double b, double tf, double tw, double r)
            {
                var f = SdbSave.ShapedFields(Tube, new() { ["t3"] = $"{d:R}", ["t2"] = $"{b:R}", ["tf"] = $"{tf:R}", ["tw"] = $"{tw:R}", ["FilletRadius"] = $"{r:R}" }) ?? throw new Exception("refused");
                return (f["As2"], f["As3"]);
            }
            // The last three are thin ones whose last slice counts half a flange too much: 1.1, 24 and 49% off before.
            foreach (var (d, b, tf, tw, r, as2, as3) in new[] { (0.3, 0.2, 0.01, 0.01, 0.0205, 0.005662623029197539, 0.0038111543067737654), (0.3, 0.2, 0.01, 0.01, 0.06, 0.005590397799377296, 0.004087083367912948), (0.2384, 0.4689, 0.019, 0.012, 0.0359, 0.005759643268791176, 0.015097072489753768), (0.1082, 0.332, 0.0052, 0.0052, 0.0078, 0.0011383897800656946, 0.002609938237002407), (0.3093, 0.3299, 0.0047, 0.0047, 0.03, 0.002843740636076869, 0.002171640719332104) })
            {
                var (two, three) = Made(d, b, tf, tw, r);
                Near($"tube {d} x {b} radius {r} As2", two, as2, 1e-9);
                Near($"tube {d} x {b} radius {r} As3", three, as3, 1e-9);
            }
            // All of SAP2000's own lists, where a folder is given: a radius that ends on one of the 100 slices is off by up to about 1%, and by 2.7% where the sides are wholly round.
            if (Environment.GetEnvironmentVariable("CPM_TUBES") is not { Length: > 0 } folder) return;
            int[] count = new int[5];
            var far = new List<string>();
            foreach (var line in Directory.GetFiles(folder, "*tube*.csv").SelectMany(File.ReadLines).Where(l => l.Contains("Radius=") && !l.Contains("Radius=0,")))
            {
                double Num(string t) => double.Parse(t[(t.IndexOf('=') + 1)..], System.Globalization.CultureInfo.InvariantCulture);
                var v = line.Split(',');
                double Of(string name) => Num(v.First(t => t.StartsWith(name + "=")));
                double[] own = [.. v[^12..].Select(Num)];
                var (two, three) = Made(Of("T3"), Of("T2"), Of("Tf"), Of("Tw"), Of("Radius"));
                foreach (var (n, off) in new[] { ("As2", Math.Abs(two / own[1] - 1)), ("As3", Math.Abs(three / own[2] - 1)) })
                {
                    count[off < 1e-9 ? 0 : off < 1.1e-4 ? 1 : off < 1e-3 ? 2 : off < 1e-2 ? 3 : 4]++;
                    if (off > (Of("Radius") * 2 >= Of("T2") ? 3e-2 : 1.2e-2)) far.Add($"{n} {string.Join(" ", v[1..6])} {off:P2}");
                }
            }
            if (far.Count > 0) throw new Exception($"{string.Join("/", count)}: " + string.Join("; ", far.Take(6)));
            Console.WriteLine($"tubes: {string.Join("/", count)} to the last digit, 0.01%, 0.1%, 1%, more");
        });
        yield return ("sap2000 section values: a tube drawn turned has SAP2000's own torsion constant within half a percent", () =>
        {
            var f = BindingFlags.NonPublic | BindingFlags.Static;
            foreach (var (turn, h, w, tf, tw, sap) in new[] { (20.0, 0.3, 0.2, 0.012, 0.01, 0.000137355043462598), (45.0, 0.3, 0.2, 0.012, 0.01, 0.00013727173434767813), (20.0, 0.2, 0.2, 0.01, 0.01, 7.04384062597417E-05) })
            {
                double[] z = [h, w, tf, tw];
                var upright = (SdShapes.Shape)typeof(SdShapes).GetMethod("SteelProfile", f)!.Invoke(null, [true, h, w, tf, tw])!;
                var tube = (SdShapes.Shape)typeof(SdShapes).GetMethod("Drawn", f)!.Invoke(null, [SdShapes.Kind.Tube, "S", z, 0.0, 0.0, upright.Outline, turn])!;
                Near($"turned {turn}", SdShapes.Torsion([tube], _ => 1), sap, 5e-3);
            }
        });
        yield return ("sap2000 Run: the sections whose values no rule gives are the ones given back to SAP2000", () =>
        {
            Dictionary<string, string> Row(string name, string shape, params (string, string)[] more) { var r = more.ToDictionary(x => x.Item1, x => x.Item2); r["SectionName"] = name; r["Shape"] = shape; return r; }
            var of = SapSectionsAgain.Of(new(StringComparer.OrdinalIgnoreCase)
            {
                ["FRAME SECTION PROPERTIES 01 - GENERAL"] =
                [
                    Row("C1", "Channel", ("FilletRadius", "0.012")), Row("C2", "Channel", ("FilletRadius", "0")), Row("I1", "I/Wide Flange", ("FilletRadius", "0.012"), ("FromFile", "Yes")),
                    Row("T1", "Box/Tube", ("FilletRadius", "0.02")), Row("Z1", "Cold Formed Z", ("LipAngle", "50")), Row("Z2", "Cold Formed Z", ("LipAngle", "90")), Row("TR", "Trapezoidal"), Row("TU", "Trapezoidal"), Row("R", "Rectangular"),
                ],
                ["FRAME SECTION PROPERTIES 13 - TIME DEPENDENT"] = [new() { ["SectionName"] = "TR", ["TypeSize"] = "Auto" }, new() { ["SectionName"] = "TU", ["TypeSize"] = "User" }],
            });
            Check(string.Join(" ", of.Select(x => $"{x.Name}:{x.Kind}")) == "C1:Channel_2 T1:Tube_1 Z1:ColdZ TR:Trapezoidal", string.Join(" ", of));
        });
        yield return ("sap2000 Run: a section given back keeps its sizes, bars and modifiers, and it says when a value changed", () =>
        {
            var model = new Model();
            Check(SapSectionsAgain.Again(model, "TR", "Trapezoidal"), "the value changed and is not said");
            var log = string.Join("; ", model.PropFrame.Log);
            Check(log == "trapezoid TR C30 0.5 0.3 0.45 7 a note; modifiers 0.9 0.8; bars C30 0.047 True", log);
            Check(!SapSectionsAgain.Again(model, "TR", "Trapezoidal"), "nothing changed the second time");
            model.PropFrame.Refuse = true;
            var left = "";
            try { SapSectionsAgain.Again(model, "TR", "Trapezoidal"); } catch (EtabsException ex) { left = ex.Message; }
            Check(left.Length > 0, "a refusal is not said");
            // Modifiers that do not go back are said apart: the section is then not as it was.
            (model.PropFrame.Refuse, model.PropFrame.NoModifiers) = (false, true);
            var bare = false;
            try { SapSectionsAgain.Again(model, "TR", "Trapezoidal"); } catch (InvalidOperationException) { bare = true; }
            Check(bare, "modifiers that did not go back are not said");
            var link = new SafeMemory(new MemoryEtabs(), program: CsiProgram.Sap2000) { Api = model };
            Dictionary<string, List<Dictionary<string, string>>> tables = new() { ["FRAME SECTION PROPERTIES 01 - GENERAL"] = [new() { ["SectionName"] = "TR", ["Shape"] = "Trapezoidal" }] };
            var said = string.Join(" ", SapSectionsAgain.PutInto(link, tables));
            Check(said.Contains("did not take the property modifiers or the bars of TR back"), said);
            model.PropFrame.NoModifiers = false;
            said = string.Join(" ", SapSectionsAgain.PutInto(link, tables));
            Check(said.Contains("worked out the values of 1 section ") && said.Contains("they were the same"), said);
            said = string.Join(" ", SapSectionsAgain.PutInto(link, new() { ["SECTION DESIGNER PROPERTIES 08 - SHAPE DOUBLE ANGLE"] = [new() { ["SectionName"] = "2L", ["Rotation"] = "45" }, new() { ["SectionName"] = "2U", ["Rotation"] = "0" }] }));
            Check(said.StartsWith("The torsion constant of 2L (a turned double angle", StringComparison.Ordinal) && !said.Contains("2U"), said);
            // A call that wants more than was read is not made: no size is left at 0.
            model.PropFrame.Log.Clear();
            left = "";
            try { SapSectionsAgain.Again(model, "TEE", "Tee_1"); } catch (EtabsException ex) { left = ex.Message; }
            Check(left.Contains("does not take back") && model.PropFrame.Log.Count == 0, left);
            // An older version has no such call: said, and nothing is touched.
            model.PropFrame.Log.Clear();
            left = "";
            try { SapSectionsAgain.Again(model, "TR", "Tube_1"); } catch (EtabsException ex) { left = ex.Message; }
            Check(left.Contains("does not give its sizes") && model.PropFrame.Log.Count == 0, left);
        });
        yield return ("sap2000 Run: the sections are given back before the design settings and the analysis", () =>
        {
            var run = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Assistant/Sap2000/SapDesignAtRun.cs"));
            Check(run.IndexOf("SapSectionsAgain.PutInto(link, tables)", StringComparison.Ordinal) is > 0 and var at && at < run.IndexOf("var again = new HashSet<string>();", StringComparison.Ordinal), "not called first");
        });
    }

    const int Channel = 2, Angle = 4, Tube = 6;

    /// <summary>SAP2000's calls the step uses, shaped as in its API (names, ref values, 0 for done).</summary>
    public sealed class Model { public Frames PropFrame { get; } = new(); }

    public sealed class Frames
    {
        public readonly List<string> Log = [];
        public bool Refuse, NoModifiers;
        double _torsion = 1;
        bool _bars = true;
        // As SAP2000 26.3 does: given modifiers, a concrete section has no bars any more.
        public int GetTypeRebar(string Name, ref int MyType) { MyType = _bars && Name == "TR" ? 1 : 0; return 0; }
        public int GetRebarColumn(string Name, ref string MatPropLong, ref double Cover, ref bool ToBeDesigned) { (MatPropLong, Cover, ToBeDesigned) = ("C30", 0.047, true); return 0; }
        public int SetRebarColumn(string Name, string MatPropLong, double Cover, bool ToBeDesigned) { _bars = true; Log.Add(FormattableString.Invariant($"bars {MatPropLong} {Cover} {ToBeDesigned}")); return 0; }
        public int GetTrapezoidal(string Name, ref string FileName, ref string MatProp, ref double T3, ref double T2, ref double T2b, ref int Color, ref string Notes, ref string GUID) { (FileName, MatProp, T3, T2, T2b, Color, Notes, GUID) = ("", "C30", 0.5, 0.3, 0.45, 7, "a note", ""); return 0; }
        public int SetTrapezoidal(string Name, string MatProp, double T3, double T2, double Bottom, int Color = -1, string Notes = "", string GUID = "") { if (Refuse) return 1; _torsion = 2; Log.Add(FormattableString.Invariant($"trapezoid {Name} {MatProp} {T3} {T2} {Bottom} {Color} {Notes}")); return 0; }
        public int GetTee_1(string Name, ref string FileName, ref string MatProp, ref double T3) { (FileName, MatProp, T3) = ("", "S", 0.3); return 0; }
        public int SetTee_1(string Name, string MatProp, double T3, double T2) { Log.Add("tee"); return 0; }
        public int GetModifiers(string Name, ref double[] Value) { Value = [0.9, 0.8]; return 0; }
        public int SetModifiers(string Name, ref double[] Value) { if (NoModifiers) return 1; _bars = false; Log.Add("modifiers " + string.Join(" ", Value.Select(v => FormattableString.Invariant($"{v}")))); return 0; }
        public int GetSectProps(string Name, ref double Area, ref double Torsion) { (Area, Torsion) = (1, _torsion); return 0; }
    }
}
