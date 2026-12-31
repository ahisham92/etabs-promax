using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>ETABS's pier and spandrel force acceptance criteria (WallAcceptance.cs), against ETABS 23.2's own saves of 2026-12-31
/// (project files, pc-captures/one-check/npa/npa2-out.zip): the text's lines and the records are copied from them.</summary>
static class WallAcceptanceTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static readonly string[] PierLines =
    [
        """WALLPIERACCEPTANCE "ZP1" "Story1" TYPE "Force" INCLUDESHEARV2 "Yes" IOV2 101500 LSV2 102600 CPV2 103700 INCLUDESHEARV3 "No" DEPENDSONAXIAL "No" """,
        """WALLPIERACCEPTANCE "ZP1" "Story1" TYPE "Force" INCLUDESHEARV2 "Yes" IOV2 101500 LSV2 102600 CPV2 103700 INCLUDESHEARV3 "Yes" IOV3 201500 LSV3 202600 CPV3 203700 DEPENDSONAXIAL "Yes" TENSIONSHEARFACTOR 0.37 TENSIONAXIALFORCE 511500 COMPRESSIONSHEARFACTOR 1.43 COMPRESSIONAXIALFORCE 622500""",
        """WALLPIERACCEPTANCE "ZP1" "Story1" TYPE "Stress" INCLUDESHEARV2 "No" INCLUDESHEARV3 "Yes" IOV3 1.2015 LSV3 1.2026 CPV3 1.2037 DEPENDSONAXIAL "Yes" TENSIONSHEARFACTOR 0.38 TENSIONAXIALFORCE 2.5115 COMPRESSIONSHEARFACTOR 1.44 COMPRESSIONAXIALFORCE 2.6225""",
        """WALLPIERACCEPTANCE "ZP1" "Story1" TYPE "Stress as Ratio" UNITS "MPa" INCLUDESHEARV2 "Yes" IOV2 0.115 LSV2 0.126 CPV2 0.137 INCLUDESHEARV3 "Yes" IOV3 0.215 LSV3 0.226 CPV3 0.237 DEPENDSONAXIAL "No" """,
        """WALLPIERACCEPTANCE "ZP1" "Story1" TYPE "Stress as Ratio" UNITS "psi" INCLUDESHEARV2 "Yes" IOV2 3.15 LSV2 3.26 CPV2 3.37 INCLUDESHEARV3 "No" DEPENDSONAXIAL "Yes" TENSIONSHEARFACTOR 0.39 TENSIONAXIALFORCE 4.15 COMPRESSIONSHEARFACTOR 1.45 COMPRESSIONAXIALFORCE 4.26""",
    ];
    const string SpandrelLine = """WALLSPANDRELACCEPTANCE "ZS1" "Story1" TYPE "Force" IOV2 301500 LSV2 302600 CPV2 303700""";

    // The same five, as the records of A02 to A06.
    static readonly string[] Records =
    [
        "0100000001000000010002000000010300000001000000c0c7f84001000000800cf940020000004051f94001030000000100000000408f400100000000408f400100000000408f4000000000000000e03f00000000000000400100000000408f400100000000408f4000000000",
        "0100000001000000010102000000010300000001000000c0c7f84001000000800cf940020000004051f940010300000001000000e09808410100000040bb084101000000a0dd084101ae47e17a14aed73fe17a14ae47e1f63f0200000030381f410100000048ff224100000000",
        "010000000200000000010200000001030000000100000000408f400100000000408f400100000000408f400103000000d44d62105839f33fafb6627fd93df33f8b1f63ee5a42f33f0152b81e85eb51d83f0ad7a3703d0af73f653bdf4f8d1704407c14ae47e1fa044000000000",
        "01000000030000000101020000000103000000713d0ad7a370bd3f54e3a59bc420c03ff0a7c64b3789c13f010300000085eb51b81e85cb3f21b0726891edcc3fbc7493180456ce3f00000000000000e03f00000000000000400100000000408f400100000000408f4000000000",
        "01000000030000000100010000000103000000333333333333094014ae47e17a140a40f6285c8fc2f50a4001030000000100000000408f400100000000408f400100000000408f4001f6285c8fc2f5d83f333333333333f73f9a999999999910400ad7a3703d0a114000000000",
    ];
    const string NoneRecord = "010000000000000001010200000001030000000100000000408f400100000000408f400100000000408f4001030000000100000000408f400100000000408f400100000000408f4000000000000000e03f00000000000000400100000000408f400100000000408f4000000000";

    static CsiProMax.ProgramFiles.Value Record(string hex) => RecordLayouts.Shipped("ETABS").ReadRecord([1, 20, .. "S_WallPierAcceptance"u8, .. Convert.FromHexString(hex)], 2320);

    static StructuralModel Text(params string[] lines)
    {
        var m = new StructuralModel { Target = ProgramOptions.Etabs };
        m.Passthrough.Add(new RawSection { Heading = lines[0].StartsWith("WALLPIER") ? "WALL PIER ACCEPTANCE CRITERIA" : "WALL SPANDREL ACCEPTANCE CRITERIA", After = "WALL DESIGN PREFERENCES", Lines = [.. lines] });
        WallAcceptance.Take(m);
        return m;
    }

    // In kN and m, from ETABS's text in N and mm: its shear, its axial value and its factor.
    static string Shown(StructuralModel m)
    {
        m.Units = new CsiProMax.Model.Units { Force = "N", Length = "mm", Temperature = "C" };
        var row = ModelUnits.Convert(m, new CsiProMax.Model.Units { Force = "kN", Length = "m", Temperature = "C" }).DefinitionTables![WallAcceptance.PierTable][0];
        string Of(string start) => double.Parse(row.First(kv => kv.Key.StartsWith(start) && E2kText.TryNumber(kv.Value, out _)).Value, System.Globalization.CultureInfo.InvariantCulture).ToString("G10", System.Globalization.CultureInfo.InvariantCulture);
        return $"{Of("IO")} {Of("TensAx")} {Of("TensShr")}";
    }

    static string One(string line) => string.Join(" ", E2kText.Tokenize(line));

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("wall acceptance: ETABS's own lines of a pier's and a spandrel's criteria come back the same through its tables' rows", () =>
        {
            foreach (var line in PierLines.Append(SpandrelLine))
            {
                var m = Text(line);
                Check(m.Passthrough.Count == 0 && m.DefinitionTables![WallAcceptance.Table(line != SpandrelLine)].Count == 1, "not taken into a row: " + line);
                var sections = new List<RawSection>();
                WallAcceptance.Add(m, sections);
                Check(One(sections.Single().Lines.Single()) == One(line), $"{One(sections[0].Lines[0])}\nnot {One(line)}");
            }
            Check(Text(PierLines[0] + " LATER 1").Passthrough.Count == 1, "a word not known leaves the section as it was read");
        });
        yield return ("wall acceptance: ETABS's own records read as its text says, and the row written into an empty record gives ETABS's record", () =>
        {
            for (var i = 0; i < Records.Length; i++)
            {
                var (theirs, said) = (Record(Records[i]), Text(PierLines[i]).DefinitionTables![WallAcceptance.PierTable][0]);
                var read = WallAcceptance.Read(true, theirs)!;
                foreach (var (field, value) in read)
                    Check(E2kText.TryNumber(value, out var a) && E2kText.TryNumber(said[field], out var b) ? Math.Abs(a - b) < 1e-6 * Math.Abs(b) : value == said[field], $"record {i}: {field} {value}, the text {said[field]}");
                Check(read.Count == said.Count - 2, $"record {i} has {read.Count} values, the text {said.Count - 2}");
                var ours = Record(NoneRecord);
                WallAcceptance.Write(true, ours, read, 1000);
                static IEnumerable<double> Flat(CsiProMax.ProgramFiles.Value v) => v.Items is { } items ? items.SelectMany(Flat) : [v.Kind == RecordLayouts.Kind.Double ? v.Double : v.Number];
                Check(Flat(ours).Zip(Flat(theirs)).All(p => Math.Abs(p.First - p.Second) <= 1e-9 * Math.Max(1, Math.Abs(p.Second))) && Flat(ours).Count() == Flat(theirs).Count(), $"record {i}: {string.Join(" ", Flat(ours))}\nnot {string.Join(" ", Flat(theirs))}");
            }
            Check(WallAcceptance.Read(true, Record(NoneRecord)) is null, "None has no row");
        });
        yield return ("wall acceptance: define_table_rows keeps what the type uses, takes None out, says what is missing, and the numbers follow the model's units", () =>
        {
            var link = new OfflineEtabs(ModelerCheck.Scratch());
            var story = link.Model.Stories[1].Name;
            JsonNode Run(object row) => DefineTools.All.Single(t => t.Name == "define_table_rows").Invoke(JsonSerializer.SerializeToElement(new { table = WallAcceptance.PierTable, name = "P1", rows = new[] { row } }), link);
            Run(new { Story = story, Type = "Force", ShearV2 = "Yes", IOV2Force = 100, LSV2Force = 200, CPV2Force = 300, IOV2Stress = 5, ShearV3 = "No", DepOnAxial = "No" });
            var made = link.Model.DefinitionTables![WallAcceptance.PierTable].Single();
            Check(made["PierName"] == "P1" && made["CPV2Force"] == "300" && !made.ContainsKey("IOV2Stress"), JsonSerializer.Serialize(made));
            Check(Shown(Text(PierLines[1])) == "101.5 511.5 0.37" && Shown(Text(PierLines[2])) == "1201.5 2511.5 0.38" && Shown(Text(PierLines[4])) == "3.15 4.15 0.39", "the units of a force, a stress and a ratio");
            string? refused = null;
            try { Run(new { Story = story, Type = "Stress", ShearV2 = "Yes", IOV2Stress = 1, LSV2Stress = 2 }); } catch (Exception x) { refused = x.Message; }
            Check(refused?.Contains("CP V2 Stress") == true, "a missing value: " + refused);
            Run(new { Story = story, Type = "None" });
            Check(link.Model.DefinitionTables?.GetValueOrDefault(WallAcceptance.PierTable) is not { Count: > 0 }, "None is no row");
        });
        // Every step of ETABS's own is made again by the Engine on the file before it: CPM_ETABS_STEPS with the folder of npa2-out.zip (EtabsProof1231Tests).
        var steps = Environment.GetEnvironmentVariable("CPM_ETABS_ACCEPTANCE") ?? "";
        if (Directory.Exists(steps)) yield return ("wall acceptance: ETABS's own saves give the lines of its own text (CPM_ETABS_ACCEPTANCE)", () =>
        {
            foreach (var file in Directory.GetFiles(steps, "A*.EDB").Order(StringComparer.Ordinal))
            {
                static List<string> Lines(IEnumerable<string> all) => [.. all.Select(l => l.Trim()).Where(WallAcceptance.IsLine).Select(One)];
                var (ours, theirs) = (Lines(E2kWriter.Write(EdbSave.Open(file)).Split('\n')), Lines(File.ReadAllLines(Path.ChangeExtension(file, ".e2k"))));
                Check(ours.SequenceEqual(theirs), $"{Path.GetFileName(file)}: {string.Join("\n", ours)}\nnot {string.Join("\n", theirs)}");
                var again = Lines(E2kWriter.Write(E2kReader.ReadFile(Path.ChangeExtension(file, ".e2k"))).Split('\n'));
                Check(again.SequenceEqual(theirs), $"{Path.GetFileName(file)} text: {string.Join("\n", again)}");
            }
        });
    }
}
