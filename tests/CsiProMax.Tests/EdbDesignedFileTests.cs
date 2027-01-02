using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// An .EDB whose members were given a design in ETABS opens in the Engine: several composite beams, a steel joist of ETABS's own
/// library, and walls with piers and spandrels. ETABS's save of the design check's small model (design-small, 2026-12-24) had all
/// three and was refused, so the Run on it never started.
/// </summary>
static class EdbDesignedFileTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static Value Number(double d) => new() { Kind = RecordLayouts.Kind.Double, Bytes = BitConverter.GetBytes(d) };

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("record layouts: Y(...) after a list is read only when the byte before the list is 1", () =>
        {
            var layouts = RecordLayouts.Parse("Section@1: b L(i) Y(L(i)) b");
            byte[] one = [1, 1, 0, 0, 0, 7, 0, 0, 0]; // a list of one whole number
            foreach (var there in new[] { false, true })
            {
                byte[] data = [(byte)(there ? 1 : 0), .. one, .. there ? one : [], 9];
                var section = new RecordReader(data, layouts).ReadSection(1, 0, data.Length);
                Check(section.Items![1].Items is { Count: 1 } && section.Items[^1].Number == 9 && section.Items[2].Items is not null == there, there ? "the second list is read" : "no second list");
                var written = new MemoryStream();
                RecordReader.Write(section, written);
                Check(written.ToArray().AsSpan().SequenceEqual(data), "written back byte for byte");
            }
        });
        // A special truss of 2026-12-31 (OLD201, an ETABS 20.1 model run in 23.2): beams over their limits keep a number in each of the last three lists.
        yield return ("edb records: a steel design result reads with its last three lists empty or not, and is written back the same", () =>
        {
            foreach (var held in new[] { 0, 1, 3 })
            {
                var s = new MemoryStream(); var w = new BinaryWriter(s);
                void Text(string t) { w.Write((byte)t.Length); w.Write(System.Text.Encoding.ASCII.GetBytes(t)); }
                Text("1968860a-d4ea-4bb7-acf5-09c24e1ef465"); w.Write(7); w.Write(1); w.Write(1);
                Text(Guid.Empty.ToString()); w.Write(25); Text(Guid.Empty.ToString());
                w.Write((byte)1); w.Write(2.125); foreach (var i in new[] { 255, 4, 1 }) w.Write(i); w.Write(2.125); w.Write(13); w.Write(8);
                Text("(13.8.2-2)"); w.Write(new byte[85]); Text("~NothingString~"); w.Write(new byte[365]);
                for (var k = 0; k < 3; k++) { w.Write((byte)1); w.Write(held); for (var i = 0; i < held; i++) w.Write(i + 1); }
                var record = RecordLayouts.Shipped("ETABS").ReadRecord(s.ToArray(), 2305);
                Check(record.Field("Ratio")!.Double == 2.125 && record.Items![^1].Items!.Count == held, $"{held} held");
                var back = new MemoryStream(); RecordReader.Write(record, back);
                Check(back.ToArray().AsSpan().SequenceEqual(s.ToArray()), "written back byte for byte");
            }
        });
        // W78r and W78t of 2026-12-31: ETABS 23.2's own save of a model with two concrete encased or filled columns after their
        // design. A column with a second check holds that check's equation too, and the file could not be read by CSI ProMax.
        yield return ("edb records: a composite column's design result reads with and without a second check, and is written back the same", () =>
        {
            const string one = "0118436F6D706F73697465436F6C756D6E456E76656C6F706573040000002430303030303030302D303030302D303030302D303030302D30303030303030303030303001E88F6087F592C53F00FFFF000300000000000000E88F6087F592C53F030000004A000000072848312D3162294F8E2D5DE0B8AC3FA09E51380B56AA3FAF120388EA3CAF3F030000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000400000038C83A23A794BC3F3F615B3BF5B78B3F45615B3BF5B78B3F000000000000F03F9A9999999999E93F9A9999999999E93F9896FA4D8B9E853F010000004A000000FEE5EA666EA76C3F010000004D0000000000000000000000000000000000000000000000000000000000000000000000000000000000000003000000", two = "0118436F6D706F73697465436F6C756D6E456E76656C6F706573040000002430303030303030302D303030302D303030302D303030302D303030303030303030303030014CD0C58518A4BF3F00FFFF0003000000000000004CD0C58518A4BF3F0100000045000000072848312D3162296ED6118D93C9803F1EEE6271106BA33F6F1E72DB5DD5B33F030000000000000037E59BA0D9B57F3F01000000510000000C2848312E322C48312D31622900000000000000008547B6262EF41D3F259C50B283127F3F03000000DFE847060004913F52662CC29B80603F55662CC29B80603F000000000000F03F9A9999999999E93F9A9999999999E93FC705320BBC7E8D3F0100000039000000E73A043E0506733F01000000390000000000000000000000000000000000000000000000000000000000000000000000000000000000000003000000";
            foreach (var (head, second) in new[] { (one, ""), (two, "(H1.2,H1-1b)") })
            {
                byte[] data = [.. Convert.FromHexString(head), 1, 0, 0, 0, 0, .. new byte[8], 0, 0, 0]; // no envelopes and no code's own results after it
                var record = RecordLayouts.Shipped("ETABS").ReadRecord(data, 2305);
                Check(record.Field("Equation")!.Text == "(H1-1b)" && (record.Field("SecondEquation")!.Text ?? "") == second, "the two checks' equations");
                var back = new MemoryStream(); RecordReader.Write(record, back);
                Check(back.ToArray().AsSpan().SequenceEqual(data), "written back byte for byte");
            }
        });
        // The same two run copies whole, kept with the project's captures: opened the Engine's way, changed and saved.
        foreach (var name in new[] { "W78r-run-copy", "W78t-run-copy" })
        {
            var run = $"/mnt/project-files/pc-captures/test-052/{name}.EDB";
            if (File.Exists(run)) yield return ($"edb save: {name}, saved by ETABS after its designs, opens, and a change keeps the composite columns' design", () =>
            {
                static byte[] Design(string path)
                {
                    var s = new MemoryStream();
                    foreach (var e in ProgramModel.Open(path).Section(8).All("CompositeColumnEnvelopes")) RecordReader.Write(e, s);
                    return s.ToArray();
                }
                var before = Design(run);
                Check(before.Length > 8000, "two columns' design");
                var output = Path.Combine(Path.GetTempPath(), $"cpm-{Guid.NewGuid():N}.EDB");
                try
                {
                    var model = EdbSave.Open(run);
                    static List<string> Young(StructuralModel m) => m.Materials.SelectMany(x => x.Lines).First(l => l.Contains("E"));
                    var line = Young(model);
                    line[line.IndexOf("E") + 1] = "12345";
                    var saved = EdbSave.Save(run, model, output);
                    Check(saved.Written && saved.Refused.Count == 0 && saved.Edits.Count > 0, string.Join("; ", saved.Refused));
                    Check(Design(output).AsSpan().SequenceEqual(before), "the design is kept");
                    Check(Young(EdbSave.Open(output)) is var after && double.Parse(after[after.IndexOf("E") + 1], System.Globalization.CultureInfo.InvariantCulture) == 12345, "the change is there");
                }
                finally { File.Delete(output); }
            });
        }
        // The empty ETABS file is not in the public repository: the generic save on this PC, else the project's small model.
        const string small = "/mnt/project-files/pc-captures/big-test/models/etabs-small-00-base.EDB";
        if ((BlankFiles.For("etabs") ?? (File.Exists(small) ? File.ReadAllBytes(small) : null)) is { } start) yield return ("edb records: several composite beams' overwrites, their design envelopes only when the file says so, and a joist's capacities", () =>
        {
            var file = ProgramFile.Read(start);
            var layouts = RecordLayouts.Shipped("ETABS");
            Value Seed()
            {
                var line = File.ReadLines(Path.Combine(SourceText.Root(), "src/CsiProMax.Core/Seeds/records-etabs.txt")).First(l => l.StartsWith("CompositeOverwrite@26 frame ", StringComparison.Ordinal));
                return layouts.ReadRecord(Convert.FromHexString(line.Split(' ')[^1].Trim()), 2305);
            }
            // the third way: the Run's own design, where the byte two before says it (DE8-16 of 2026-12-31, a joist and 13 beams)
            foreach (var (envelopes, results) in new[] { (false, false), (true, false), (true, true) })
            {
                var model = ProgramModel.Open(file);
                var composite = model.Section(8).Field("Composite")!;
                composite.Field("Overwrites")!.Items = [Seed(), Seed(), Seed()];
                (composite.Field("HasOverwrites")!.Number, composite.Field("HasEnvelopes")!.Number) = (1, envelopes && !results ? 1 : 0);
                composite.Field("Results")!.Number = results ? 1 : 0;
                var joists = model.Section(8).Field("SteelJoist")!;
                joists.Field("Results")!.Number = results ? 1 : 0;
                if (results) joists.Items!.Add(new Value { Kind = RecordLayouts.Kind.List, Items = [] });
                if (envelopes) composite.Field("Envelopes")!.Items = [new Value { Kind = RecordLayouts.Kind.List, Items = [] }];
                var joist = model.Section(2).All("FrameSection").First();
                joist.Field("JoistSpans")!.Items = [.. new double[] { 0.19, 3048, 6096 }.Select(Number)];

                var written = model.Write();
                var again = ProgramModel.Open(ProgramFile.Read(written)); // refused unless every section reads whole and writes back the same
                var back = again.Section(8).Field("Composite")!;
                Check(back.Field("Overwrites")!.Items is { Count: 3 }, "the three beams' overwrites");
                Check(envelopes == back.Field("Envelopes")!.Items is not null, "the envelopes are read only when the byte before the overwrites says so");
                Check(again.Section(2).All("FrameSection").First().Field("JoistSpans")!.Items is { Count: 3 } spans && spans[1].Double == 3048, "the joist's spans");
            }
        });

        // DIA of 2026-12-31: a wall with Assign > Shell Loads > Wind Pressure Coefficient could not be opened.
        if (File.Exists(small)) yield return ("edb records: an area's wind pressure coefficient is read, shown as ETABS's line and kept through a save", () =>
        {
            var records = ProgramModel.Open(small);
            var area = records.Section(4).All("Shell").First();
            // ETABS 23.2's own record: Cp 0.8, windward, with what the wind gives each of the four corners.
            const string own = "01155368656C6C57696E6450726573737572654C6F616401000000010000000000000000070000009A9999999999E93F010000000001040000001613818D78D8473F1613818D78D8473F10587E6730154A3F10587E6730154A3F2438396262356236382D353830662D343963392D393531352D656261343165306165663730";
            var load = RecordLayouts.Shipped("ETABS").ReadRecord(Convert.FromHexString(own), 2305);
            (load.Field("Shell")!.Number, load.Field("LoadPattern")!.Number) = (1, 1);
            area.Field("WindPressures")!.Items = [load];
            var pattern = records.Section(6).All("LoadPattern").First().Items![0].Text;
            var again = ProgramFile.Read(records.Write());
            var line = EdbModel.E2k(again).Split('\n').Single(l => l.Contains("WINDPRESS", StringComparison.Ordinal));
            Check(line.Contains("TYPE  \"WINDPRESS\"  WINDWARD  \"YES\"  LC  \"" + pattern + "\"  CP  0.8", StringComparison.Ordinal), line);
            var kept = ProgramModel.Open(again).Section(4).All("Shell").First().Field("WindPressures")!.Items!.Single();
            Check(kept.Field("Cp")!.Double == 0.8 && kept.Field("Windward")!.Number == 1, "kept through a save");
        });

        var saved = Environment.GetEnvironmentVariable("CPM_BIG_TEST") is { Length: > 0 } folder
            ? Path.Combine(Path.GetDirectoryName(folder)!, "solver", "design-run", "small", "design-small-full.EDB") : "";
        if (!File.Exists(saved)) yield break;
        yield return ("edb save: ETABS's own save with 12 composite beams, a joist, piers and a spandrel opens, and a change is written into it", () =>
        {
            var records = ProgramModel.Open(saved);
            Check(records.Section(8).Field("Composite")!.Field("Overwrites")!.Items!.Count == 12 && records.Section(8).All("WallOverwrite").Count() == 4 && records.Section(8).All("SpandrelOverwrite").Count() == 2, "every design record");
            Check(records.Section(2).All("JoistCapacity").Count() == 25, "the joist's 25 spans");
            var model = EdbSave.Open(saved);
            Check(new[] { "FST300", "ENC500", "24K10" }.All(n => model.FrameSections.Any(s => s.Name == n)), "the tube, the encased column and the joist");
        });
    }
}
