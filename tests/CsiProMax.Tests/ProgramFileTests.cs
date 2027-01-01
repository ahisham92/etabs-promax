using System.IO.Compression;
using System.Text;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// A program's own model file (.edb, .sdb, .fdb) read and written without the program (Ahmed 2026-12-04). The files
/// here are built by the test in the layout read from real files on Ahmed's PC (ETABS 16, 20.2, 22.7, 23.2 and
/// SAP2000 20): CSI's and Ahmed's files are not put in the public repo. The field test proves the real ones.
/// </summary>
static class ProgramFileTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static byte[] Text16(string s) => Encoding.ASCII.GetBytes(s.PadRight(16));

    // The model data as the programs write it: the three header texts, each after its length (16), then records.
    static byte[] Data(string program, string v, string v2, params byte[][] records)
    {
        var data = new MemoryStream();
        foreach (var s in new[] { program, v, v2 }) { data.WriteByte(16); data.Write(Text16(s)); }
        foreach (var r in records) data.Write(r);
        return data.ToArray();
    }

    static byte[] Record(string cls, int format, params byte[] values)
    {
        var r = new MemoryStream();
        r.WriteByte(1); r.WriteByte((byte)cls.Length); r.Write(Encoding.ASCII.GetBytes(cls)); r.Write(BitConverter.GetBytes(format)); r.Write(values);
        return r.ToArray();
    }

    static byte[] Gzip(byte[] data, byte os)
    {
        var o = new MemoryStream();
        using (var g = new GZipStream(o, CompressionLevel.Optimal, true)) g.Write(data);
        var b = o.ToArray(); b[9] = os; return b;
    }

    static byte[] File(string program, string v, string v2, byte[]? picture, long[]? sections, byte[] data, byte os = 4)
    {
        var f = new MemoryStream();
        f.Write(Text16(program)); f.Write(Text16(v)); f.Write(Text16(v2));
        if (picture is not null) { f.Write(BitConverter.GetBytes(picture.Length)); f.Write(picture); }
        if (sections is not null) { f.Write(BitConverter.GetBytes((long)sections.Length - 1)); foreach (var s in sections) f.Write(BitConverter.GetBytes(s)); }
        f.Write(Gzip(data, os));
        return f.ToArray();
    }

    static readonly byte[] Picture = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, 1, 2, 3];

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("a strip's stored design results stay packed until asked for, and are copied, changed and written like any record", () =>
        {
            // A model of 5 MB took over 13 GB: a value of its own for each of 98 million numbers, 90 of them in these records (2026-12-31).
            var layouts = RecordLayouts.Parse("Section@1: L(o)\nStory@3: s:Name d:Height\nS_StripStationCutDesign@6: L(o) d:As i:N\nS_PTStressCheck@1: d f b");
            byte[] D(double v) => BitConverter.GetBytes(v);
            var inner = Record("S_PTStressCheck", 1, [.. D(-0.0), .. BitConverter.GetBytes(1.5f), 7]);
            byte[] Cut(double steel) => Record("S_StripStationCutDesign", 6, [1, 1, 0, 0, 0, .. inner, .. D(steel), 9, 0, 0, 0]);
            byte[] data = [1, 3, 0, 0, 0, .. Record("Story", 3, [1, (byte)'A', .. D(3)]), .. Cut(0.25), .. Cut(0)];
            byte[] Written(Value v) { using var m = new MemoryStream(); RecordReader.Write(v, m); return m.ToArray(); }
            var read = new RecordReader(data, layouts, 2305).ReadSection(1, 0, data.Length);
            var cuts = read.Items![0].Items!.Skip(1).ToList();
            Check(cuts.All(c => c.Closed) && Written(read).AsSpan().SequenceEqual(data), "packed, and the same bytes");
            Check(!read.All("Beam").Any() && cuts.All(c => c.Closed), "a class not in them leaves them packed");
            var copy = cuts[0].Clone();
            Check(copy.Closed && copy.Class == "S_StripStationCutDesign" && copy.Format == 6 && Written(copy).AsSpan().SequenceEqual(Cut(0.25)), "a copy");
            BitConverter.GetBytes(0.5).CopyTo(copy.Field("As")!.Bytes, 0);
            Check(!copy.Closed && copy.Field("As")!.Double == 0.5 && copy.Field("N")!.Number == 9 && Written(copy).AsSpan().SequenceEqual(Cut(0.5)), "changed in place");
            Check(cuts[0].Field("As")!.Double == 0.25 && Written(read).AsSpan().SequenceEqual(data), "the one copied is as it was, opened too");
            var check = read.All("S_PTStressCheck").ToList();
            Check(check.Count == 2 && BitConverter.DoubleToInt64Bits(check[0].Items![0].Double) == BitConverter.DoubleToInt64Bits(-0.0) && check[1].Items![1].Double == 1.5 && check[1].Items![2].Number == 7, "the records inside");
            check[1].Items![0].Bytes = D(2);
            Check(Written(read).Length == data.Length && !Written(read).AsSpan().SequenceEqual(data), "a change inside one is written");
        });
        yield return ("an ETABS 23.2 .edb (no picture, a section table) reads and writes back with the same model data", () =>
        {
            var data = Data("ETABS", "23.05", "23.2.0", Record("Story", 3, 8, (byte)'R', (byte)'O', (byte)'O', (byte)'F'), Record("Story", 3, 4, (byte)'B', (byte)'a', (byte)'s', (byte)'e'));
            var bytes = File("ETABS", "23.05", "23.2.0", null, [51, 51 + 13, data.Length - 2], data, os: 10);
            var file = ProgramFile.Read(bytes);
            Check(file.Program == "ETABS" && file.Version == "23.05" && file.Version2 == "23.2.0", "header read");
            Check(file.Picture is null, "ETABS 23.2 writes no picture");
            Check(file.Sections is { Length: 3 } && file.Section(0).Length == 13 && file.Section(2).Length == 2, "sections");
            Check(file.Data.AsSpan().SequenceEqual(data), "model data unpacked exactly");
            var again = ProgramFile.Read(file.Write());
            Check(again.Data.AsSpan().SequenceEqual(data) && again.Sections!.SequenceEqual(file.Sections!), "written back with the same data and table");
        });
        yield return ("an ETABS 20 .edb keeps its picture and its gzip header, so an unchanged file is written back byte for byte", () =>
        {
            var data = Data("ETABS", "20.01", "20.2.0", Record("MaterialProperty", 3, 1, 2, 3));
            var bytes = File("ETABS", "20.01", "20.2.0", Picture, [51, data.Length], data, os: 4);
            var file = ProgramFile.Read(bytes);
            Check(file.Picture is not null && file.Picture.AsSpan().SequenceEqual(Picture), "picture kept");
            Check(file.GzipHeader is { Length: 10 } && file.GzipHeader[9] == 4, "the program's gzip header kept");
            Check(file.Write().AsSpan().SequenceEqual(bytes), "the same file, byte for byte");
        });
        yield return ("ETABS 16 and SAP2000 20 files (a picture, no section table) read and write back", () =>
        {
            foreach (var (p, v, v2) in new[] { ("ETABS 2016", "16.05", "16.0.3"), ("SAP2000", "20.1.0", "20.01") })
            {
                var data = Data(p, v, v2, Record("S_ProjectInfo", 1, 0, 0));
                var file = ProgramFile.Read(File(p, v, v2, Picture, null, data));
                Check(file.Sections is null && file.Program == p, p + ": no section table");
                Check(ProgramFile.Read(file.Write()).Data.AsSpan().SequenceEqual(data), p + ": same data written back");
            }
        });
        yield return ("a file that is not a CSI model, or is cut short, is refused, never guessed at", () =>
        {
            var refused = 0;
            foreach (var bad in new[]
            {
                Encoding.ASCII.GetBytes("PK\u0003\u0004 not a model file at all, just some bytes past the header length........"),
                File("ETABS", "23.05", "23.2.0", null, [51, 60], Data("ETABS", "23.05", "23.2.0", Record("Story", 3, 0)))[..120],
                File("ETABS", "23.05", "23.2.0", null, [40, 60], Data("ETABS", "23.05", "23.2.0", Record("Story", 3, 0))),
                File("ETABS", "23.05", "23.2.0", null, null, Data("ETABS", "22.05", "23.2.0")),
            })
                try { ProgramFile.Read(bad); } catch (InvalidDataException) { refused++; }
            Check(refused == 4, $"{refused} of 4 bad files refused");
        });
        yield return ("the record scan names each class with its format number, which is what an older program checks", () =>
        {
            var data = Data("ETABS", "23.05", "23.2.0", Record("Frame", 17, 0, 0), Record("Frame", 17, 0), Record("Shell", 30), Record("CSI.CSICommon.cUnits", 1));
            var kinds = RecordScan.Kinds(data);
            Check(kinds[0] is { Class: "Frame", Format: 17, Count: 2 }, "Frame 17 twice");
            Check(kinds.Any(k => k is { Class: "Shell", Format: 30 }) && kinds.Any(k => k.Class == "CSI.CSICommon.cUnits"), "Shell 30 and a .NET class name");
            Check(!kinds.Any(k => k.Class.StartsWith("ETABS")), "the header texts are not records");
        });
        yield return ("record layouts: a section is read by its layout to the end and written back byte for byte", () =>
        {
            var layouts = RecordLayouts.Parse("""
                Section@1: L(o) i M(i) b   # stories, a count, a table, one byte
                Story@3: s:Name d:Height L(d) Z(i i) x3 (b b)*2
                """);
            var story = (byte[] name, double height, bool extra) =>
            {
                var r = new MemoryStream();
                r.WriteByte((byte)name.Length); r.Write(name); r.Write(BitConverter.GetBytes(height));
                r.WriteByte(1); r.Write(BitConverter.GetBytes(2)); r.Write(BitConverter.GetBytes(1.5)); r.Write(BitConverter.GetBytes(-0.0));
                if (extra) { r.WriteByte(1); r.Write(BitConverter.GetBytes(7)); r.Write(BitConverter.GetBytes(8)); } else r.WriteByte(0);
                r.Write([9, 9, 9, 1, 0, 0, 1]);
                return Record("Story", 3, r.ToArray());
            };
            var body = new MemoryStream();
            body.WriteByte(1); body.Write(BitConverter.GetBytes(2));
            body.Write(story(Encoding.UTF8.GetBytes("ROOF"), 3.5, true)); body.Write(story(Encoding.UTF8.GetBytes("Base é"), 0, false));
            body.Write(BitConverter.GetBytes(5));
            body.WriteByte(1); body.Write(BitConverter.GetBytes(2)); body.Write(BitConverter.GetBytes(2)); foreach (var n in new[] { 1, 2, 3, 4 }) body.Write(BitConverter.GetBytes(n));
            body.WriteByte(0);
            var data = body.ToArray();
            var section = new RecordReader(data, layouts).ReadSection(1, 0, data.Length);
            var stories = section.Items![0].Items!;
            Check(stories.Count == 2 && stories[0].Class == "Story" && stories[0].Field("Name")!.Text == "ROOF" && stories[0].Field("Height")!.Double == 3.5, "first story read by name");
            Check(stories[1].Field("Name")!.Text == "Base é" && stories[1].Items![3].Items is null, "a text in UTF-8 and a missing Z(...)");
            Check(section.Items[2] is { Rows: 2, Columns: 2 } && section.Items[2].Items![3].Number == 4, "a 2 x 2 table");
            var written = new MemoryStream();
            RecordReader.Write(section, written);
            Check(written.ToArray().AsSpan().SequenceEqual(data), "written back byte for byte (a -0 kept)");
            stories[0].Field("Height")!.Bytes = BitConverter.GetBytes(4.0);
            written.SetLength(0); RecordReader.Write(section, written);
            Check(new RecordReader(written.ToArray(), layouts).ReadSection(1, 0, (int)written.Length).Items![0].Items![0].Field("Height")!.Double == 4.0, "a changed value is written and read again");
        });
        yield return ("record layouts: R(...) reads a block whose lists are empty as plain bytes, and keeps a list that is there in its place", () =>
        {
            var layouts = RecordLayouts.Parse("Section@1: R(x2 L(i) L(d) x2) b");
            foreach (var filled in new[] { false, true })
            {
                var body = new MemoryStream();
                body.Write([5, 6]);
                if (filled) { body.WriteByte(1); body.Write(BitConverter.GetBytes(1)); body.Write(BitConverter.GetBytes(3)); body.WriteByte(1); body.Write(BitConverter.GetBytes(1)); body.Write(BitConverter.GetBytes(0.5)); }
                else body.Write([0, 0]);
                body.Write([7, 8, 9]);
                var data = body.ToArray();
                var section = new RecordReader(data, layouts).ReadSection(1, 0, data.Length);
                var block = section.Items![0];
                Check(block.Kind == RecordLayouts.Kind.Raw && block.Bytes.AsSpan().SequenceEqual(new byte[] { 5, 6, 0, 0, 7, 8 }), "the block's bytes stay in their places");
                Check(filled ? block.Items is { Count: 2 } l && l[0].Number == 2 && l[0].Items![0].Number == 3 && l[1].Number == 3 && l[1].Items![0].Double == 0.5 : block.Items is null, "its lists, with their places");
                foreach (var v in new[] { section, section.Clone() })
                {
                    var written = new MemoryStream();
                    RecordReader.Write(v, written);
                    Check(written.ToArray().AsSpan().SequenceEqual(data), "written back byte for byte");
                }
            }
        });
        yield return ("a model file opened for change: a list item removed, the section table moved, the other sections kept as read", () =>
        {
            var layouts = RecordLayouts.Parse("""
                Section@1: L(o)
                Section@2: i b
                Story@3: s:Name d:Height
                """);
            byte[] story(string name, double h) { var r = new MemoryStream(); r.WriteByte((byte)name.Length); r.Write(Encoding.ASCII.GetBytes(name)); r.Write(BitConverter.GetBytes(h)); return Record("Story", 3, r.ToArray()); }
            var s1 = new MemoryStream(); s1.WriteByte(1); s1.Write(BitConverter.GetBytes(2)); s1.Write(story("ROOF", 3.5)); s1.Write(story("L1", 3));
            var s2 = new byte[] { 42, 0, 0, 0, 7 };
            var data = Data("ETABS", "23.05", "23.2.0", s1.ToArray(), s2);
            var file = ProgramFile.Read(File("ETABS", "23.05", "23.2.0", null, [51, 51 + s1.Length], data, os: 10));
            var model = ProgramModel.Open(file, layouts);
            Check(ProgramFile.Read(model.Write()).Data.AsSpan().SequenceEqual(data), "opened and written unchanged: the same model data");
            var stories = model.Section(1).Items![0].Items!;
            stories.RemoveAt(1);
            stories[0].Field("Height")!.Bytes = BitConverter.GetBytes(4.0);
            var back = ProgramFile.Read(model.Write());
            Check(back.Sections![1] == 51 + s1.Length - story("L1", 3).Length, "section 2 starts where section 1 now ends");
            Check(back.Section(0).Span[0] == 1 && BitConverter.ToInt32(back.Section(0).Span[1..]) == 1, "the list now holds one story (the file's own sections count from 0)");
            Check(back.Section(1).Span.SequenceEqual(s2), "section 2 kept as read");
            Check(ProgramModel.Open(back, layouts).Section(1).Items![0].Items![0].Field("Height")!.Double == 4.0, "the changed height reads back");
            var bad = RecordLayouts.Parse("Section@1: L(o)\nSection@2: i\nStory@3: s:Name d:Height");
            var refused = false;
            try { ProgramModel.Open(file, bad); } catch (InvalidDataException ex) { refused = ex.Message.Contains("section 2"); }
            Check(refused, "a file not fully known is refused for change, naming the section");
        });
        yield return ("record layouts: SAFE's own lines are read over the ETABS ones, replacing only the same class and format", () =>
        {
            var layouts = RecordLayouts.Parse("Story@3: s:Name i\nWall@1: d", "Section@1: L(o)\nStory@3: s:Name d:Height\nStory@2: i\nBeam@1: b");
            Check(layouts.Of("Story", 3, 0)!.Count == 2 && layouts.Of("Story", 3, 0)![1].Kind == RecordLayouts.Kind.Int32, "the line on top wins");
            Check(layouts.Of("Story", 2, 0) is not null && layouts.Of("Beam", 1, 0) is not null && layouts.Of("Wall", 1, 0) is not null, "lines from both are kept");
            Check(layouts.OfSection(1, 0) is not null, "the sections below are kept");
            var twice = false;
            try { RecordLayouts.Parse("Story@3: i\nStory@3: b", "Story@3: d"); } catch (FormatException) { twice = true; }
            Check(twice, "a line given twice on top is still refused");
            var safe = RecordLayouts.Shipped("SAFE");
            Check(safe.Count >= RecordLayouts.Shipped("ETABS").Count, "SAFE reads every ETABS record too"); // ETABS itself
            Check(safe.Of("ExternalMode", 1, 0) is not null && RecordLayouts.Shipped("ETABS").Of("ExternalMode", 1, 0) is null, "SAFE's own records are SAFE's only"); // ETABS itself
        });
        yield return ("record layouts: a record with no layout, or a layout that does not fit, stops the read; nothing is read in part", () =>
        {
            var layouts = RecordLayouts.Parse("Section@1: L(o)\nStory@3: i");
            var unknown = new MemoryStream();
            unknown.WriteByte(1); unknown.Write(BitConverter.GetBytes(1)); unknown.Write(Record("Story", 4, 0, 0, 0, 0));
            var stopped = "";
            try { new RecordReader(unknown.ToArray(), layouts).ReadSection(1, 0, (int)unknown.Length); } catch (InvalidDataException ex) { stopped = ex.Message; }
            Check(stopped.StartsWith("Story format 4 is not known yet"), "an unknown format is named: " + stopped);
            var tooLong = new MemoryStream();
            tooLong.WriteByte(1); tooLong.Write(BitConverter.GetBytes(1)); tooLong.Write(Record("Story", 3, 0, 0, 0, 0, 99));
            stopped = "";
            try { new RecordReader(tooLong.ToArray(), layouts).ReadSection(1, 0, (int)tooLong.Length); } catch (InvalidDataException ex) { stopped = ex.Message; }
            Check(stopped.Contains("its layout is not complete"), "bytes left over are refused: " + stopped);
            var bad = 0;
            foreach (var text in new[] { "Story: i", "Story@3: i L(i", "Story@3: w", "Story@3: *2", "Story@3: i\nStory@3: b" })
                try { RecordLayouts.Parse(text); } catch (FormatException) { bad++; }
            Check(bad == 5, $"{bad} of 5 bad layout lines refused");
        });
        yield return ("analysis results are cleared the way the program unlocks a model: cases not run, ~LLRF removed, the window off", () =>
        {
            var layouts = RecordLayouts.Parse("""
                Section@1: L(o) L(o) o
                LoadPattern@4: s:Name
                LoadCase@13: s:Name b:HasResults i:RunState i:RunOrder
                WindowState@10: i:ShowsResults
                """);
            byte[] text(string t) => [(byte)t.Length, .. Encoding.ASCII.GetBytes(t)];
            byte[] lcase(string name, bool run, int order) => Record("LoadCase", 13, [.. text(name), (byte)(run ? 1 : 0), .. BitConverter.GetBytes(run ? 10005 : 0), .. BitConverter.GetBytes(order)]);
            var s1 = new MemoryStream();
            s1.WriteByte(1); s1.Write(BitConverter.GetBytes(2)); s1.Write(Record("LoadPattern", 4, text("Dead"))); s1.Write(Record("LoadPattern", 4, text("~LLRF")));
            s1.WriteByte(1); s1.Write(BitConverter.GetBytes(2)); s1.Write(lcase("Dead", true, 1)); s1.Write(lcase("~LLRF", true, 2));
            s1.Write(Record("WindowState", 10, BitConverter.GetBytes(1)));
            var data = Data("ETABS", "23.05", "23.2.0", s1.ToArray());
            var model = ProgramModel.Open(ProgramFile.Read(File("ETABS", "23.05", "23.2.0", null, null, data, os: 10)), layouts);
            Check(AnalysisResults.Has(model), "the analysed file has results");
            var done = AnalysisResults.Clear(model);
            var back = ProgramModel.Open(ProgramFile.Read(model.Write()), layouts);
            Check(!AnalysisResults.Has(back), "no results after: " + string.Join("; ", done));
            var dead = back.Section(1).All("LoadCase").Single();
            Check(dead.Field("Name")!.Text == "Dead" && dead.Field("RunState")!.Number == 10002 && dead.Field("RunOrder")!.Number == 0, "the case is marked run before, results gone");
            Check(back.Section(1).All("LoadPattern").Single().Field("Name")!.Text == "Dead", "the analysis's own ~LLRF pattern removed");
            Check(back.Section(1).All("WindowState").Single().Field("ShowsResults")!.Number == 0, "the window no longer shows results");
            Check(AnalysisResults.Clear(back).Count == 0, "a file with no results is left as it is");
        });
        yield return ("analysis results cleared: the generated EQX(n/m) patterns, their auto seismic records and ~P-Delta go, the definition stays", () =>
        {
            // 168c (analysed) to 168d (unlocked) of the edit series, ETABS 23.2 (Ahmed 2026-12-04: "we just need the
            // definition and etabs will handle the generation").
            var layouts = RecordLayouts.Parse("""
                Section@1: L(o) L(o) L(o) o
                LoadPattern@4: s:Name b*8 i:AutoSeismic b*8 i:NUserLateral L(i)
                LoadCase@13: s:Name b:HasResults i:RunState i:RunOrder L(o)
                LoadAssignment@2: i i i i L(i)
                AutoSeismicLoad@10: s:Guid b*15 d
                WindowState@10: i:ShowsResults
                """);
            byte[] text(string t) => [(byte)t.Length, .. Encoding.ASCII.GetBytes(t)];
            byte[] ints(params int[] n) => [1, .. BitConverter.GetBytes(n.Length), .. n.SelectMany(BitConverter.GetBytes)];
            byte[] list(params byte[][] items) => [1, .. BitConverter.GetBytes(items.Length), .. items.SelectMany(i => i)];
            byte[] pattern(string name, int seismic, params int[] children) => Record("LoadPattern", 4,
                [.. text(name), .. new byte[8], .. BitConverter.GetBytes(seismic), .. new byte[8], .. BitConverter.GetBytes(children.Length), .. ints(children)]);
            byte[] lcase(string name, params int[] patterns) => Record("LoadCase", 13, [.. text(name), 1, .. BitConverter.GetBytes(10005), .. BitConverter.GetBytes(1),
                .. list(patterns.Length == 0 ? [] : [Record("LoadAssignment", 2, [.. new byte[16], .. ints(patterns)])])]);
            byte[] seismic(double cs) => Record("AutoSeismicLoad", 10, [.. text("g"), .. new byte[15], .. BitConverter.GetBytes(cs)]);
            var s1 = new MemoryStream();
            s1.Write(list(pattern("Dead", 0), pattern("EQX", 1, 3, 4), pattern("EQX(1/2)", 2), pattern("EQX(2/2)", 3), pattern("~LLRF", 0)));
            s1.Write(list(lcase("Dead"), lcase("EQX", 3, 4), lcase("~P-Delta"), lcase("~LLRF")));
            s1.Write(list(seismic(0.2177), seismic(0.1), seismic(0.1)));
            s1.Write(Record("WindowState", 10, BitConverter.GetBytes(1)));
            var data = Data("ETABS", "23.05", "23.2.0", s1.ToArray());
            var model = ProgramModel.Open(ProgramFile.Read(File("ETABS", "23.05", "23.2.0", null, null, data, os: 10)), layouts);
            var done = AnalysisResults.Clear(model);
            var back = ProgramModel.Open(ProgramFile.Read(model.Write()), layouts);
            var patterns = back.Section(1).All("LoadPattern").ToList();
            Check(patterns.Select(p => p.Field("Name")!.Text).SequenceEqual(["Dead", "EQX"]), "only the defined patterns are left: " + string.Join("; ", done));
            Check(patterns[1].Field("AutoSeismic")!.Number == 1 && patterns[1].Field("NUserLateral")!.Number == 0, "EQX keeps its auto seismic definition, its count of generated patterns 0");
            Check(back.Section(1).All("LoadCase").Select(c => c.Field("Name")!.Text).SequenceEqual(["Dead", "EQX"]), "~P-Delta and ~LLRF cases removed");
            Check(back.Section(1).All("LoadAssignment").Single().Items![4].Items!.All(v => v.Number == 0), "the case's generated pattern numbers put to 0");
            var auto = back.Section(1).All("AutoSeismicLoad").ToList();
            Check(auto.Count == 1 && auto[0].Items![16].Double == 0, "one auto seismic record left, its worked-out coefficient 0");
            Check(back.Section(1).Items![0].Columns == 2 && back.Section(1).Items![2].Columns == 1, "the lists' counts follow");
        });
        yield return ("analysis results cleared: a pattern of one direction that names itself stays; a wind load's sets, their records and joint forces go", () =>
        {
            // R1 (after a run) to R2 (unlocked), ETABS 23.2, 2027-01-01: EQ1 is its own one generated pattern, WA makes two.
            var layouts = RecordLayouts.Parse("""
                Section@1: L(o) L(o) L(o) L(o) L(o) o
                LoadPattern@4: s:Name b*7 i:AutoWind i:AutoSeismic b*8 i:NUserLateral L(i)
                LoadCase@13: s:Name b:HasResults i:RunState i:RunOrder L(o)
                LoadAssignment@2: i i i i L(i)
                AutoSeismicLoad@10: s:Guid b*15 d
                AutoWindLoad@11: s:Guid
                Joint@8: b*36 L(o)
                JointForceLoad@1: b i i i L(d) b
                WindowState@10: i:ShowsResults
                """);
            byte[] text(string t) => [(byte)t.Length, .. Encoding.ASCII.GetBytes(t)];
            byte[] ints(params int[] n) => [1, .. BitConverter.GetBytes(n.Length), .. n.SelectMany(BitConverter.GetBytes)];
            byte[] list(params byte[][] items) => [1, .. BitConverter.GetBytes(items.Length), .. items.SelectMany(i => i)];
            byte[] pattern(string name, int seismic, int wind, params int[] children) => Record("LoadPattern", 4,
                [.. text(name), .. new byte[7], .. BitConverter.GetBytes(wind), .. BitConverter.GetBytes(seismic), .. new byte[8], .. BitConverter.GetBytes(children.Length), .. ints(children)]);
            byte[] lcase(string name, params int[] patterns) => Record("LoadCase", 13, [.. text(name), 1, .. BitConverter.GetBytes(10005), .. BitConverter.GetBytes(1),
                .. list(Record("LoadAssignment", 2, [.. new byte[16], .. ints(patterns)]))]);
            byte[] force(int pattern, byte own) => Record("JointForceLoad", 1, [1, .. BitConverter.GetBytes(1), .. BitConverter.GetBytes(pattern), .. new byte[4], .. list(BitConverter.GetBytes(5.0)), own]);
            byte[] joint(params byte[][] forces) => Record("Joint", 8, [.. new byte[36], .. list(forces)]);
            var s1 = new MemoryStream();
            s1.Write(list(pattern("Dead", 0, 0), pattern("EQ1", 1, 0, 2), pattern("WA", 0, 1, 4, 5), pattern("WA(1/2)", 0, 2), pattern("WA(2/2)", 0, 3), pattern("~LLRF", 0, 0)));
            s1.Write(list(lcase("EQ1"), lcase("WA", 4, 5), lcase("~LLRF")));
            s1.Write(list(Record("AutoSeismicLoad", 10, [.. text("g"), .. new byte[15], .. BitConverter.GetBytes(0.1)])));
            s1.Write(list(Record("AutoWindLoad", 11, text("a")), Record("AutoWindLoad", 11, text("b")), Record("AutoWindLoad", 11, text("c"))));
            s1.Write(list(joint(force(1, 0), force(4, 1)), joint(force(5, 1))));
            s1.Write(Record("WindowState", 10, BitConverter.GetBytes(1)));
            var model = ProgramModel.Open(ProgramFile.Read(File("ETABS", "23.05", "23.2.0", null, null, Data("ETABS", "23.05", "23.2.0", s1.ToArray()), os: 10)), layouts);
            var done = AnalysisResults.Clear(model);
            var back = ProgramModel.Open(ProgramFile.Read(model.Write()), layouts);
            var patterns = back.Section(1).All("LoadPattern").ToList();
            Check(patterns.Select(p => p.Field("Name")!.Text).SequenceEqual(["Dead", "EQ1", "WA"]) && patterns.All(p => p.Field("NUserLateral")!.Number == 0), "only the defined patterns are left: " + string.Join("; ", done));
            Check(back.Section(1).All("AutoSeismicLoad").Count() == 1 && back.Section(1).All("AutoWindLoad").Single().Field("Guid")!.Text == "a", "EQ1's and WA's own records are left");
            Check(back.Section(1).All("LoadAssignment").ElementAt(1).Items![4].Items!.All(v => v.Number == 0), "WA's case keeps its two places, at 0");
            Check(back.Section(1).All("JointForceLoad").Single().Items![2].Number == 1, "the engineer's joint force alone is left: with no generated seismic pattern, the next pattern added takes number 4, the first wind set's");
        });
        yield return ("record layouts: a GUID-named record that is not there is the text ~NothingObject~ alone, read and written back", () =>
        {
            var layouts = RecordLayouts.Parse("Section@1: g g\nG_ab_cd@1: i");
            var body = new MemoryStream();
            body.WriteByte(15); body.Write(Encoding.ASCII.GetBytes("~NothingObject~"));
            body.WriteByte(5); body.Write(Encoding.ASCII.GetBytes("ab-cd")); body.Write(BitConverter.GetBytes(1)); body.Write(BitConverter.GetBytes(3));
            var data = body.ToArray();
            var section = new RecordReader(data, layouts).ReadSection(1, 0, data.Length);
            Check(section.Items![0].Class == RecordReader.NothingObject && section.Items[0].Items is null && section.Items[1].Items![0].Number == 3, "no record, then a record");
            var written = new MemoryStream();
            RecordReader.Write(section, written);
            Check(written.ToArray().AsSpan().SequenceEqual(data), "written back byte for byte");
        });
        yield return ("record layouts: a GUID-named record, a 3-D table, a section tail older files leave out, and named lists", () =>
        {
            var layouts = RecordLayouts.Parse("""
                Section@2: g K(b) L(i):Counts T(i:Extra)
                G_ab_cd@1: d:Value
                """);
            var body = new MemoryStream();
            body.WriteByte(5); body.Write(Encoding.ASCII.GetBytes("ab-cd")); body.Write(BitConverter.GetBytes(1)); body.Write(BitConverter.GetBytes(2.5));
            body.WriteByte(1); foreach (var n in new[] { 1, 2, 2 }) body.Write(BitConverter.GetBytes(n)); body.Write([1, 2, 3, 4]);
            body.WriteByte(1); body.Write(BitConverter.GetBytes(1)); body.Write(BitConverter.GetBytes(9));
            var older = body.ToArray();
            body.Write(BitConverter.GetBytes(7));
            var newer = body.ToArray();
            foreach (var (data, extra) in new[] { (older, false), (newer, true) })
            {
                var section = new RecordReader(data, layouts).ReadSection(2, 0, data.Length);
                Check(section.Items![0] is { Class: "ab-cd", Format: 1 } g && g.Field("Value")!.Double == 2.5, "the GUID-named record");
                Check(section.Items[1] is { Rows: 1, Columns: 2, Depth: 2 } k && k.Items![3].Number == 4, "the 3-D table");
                Check(section.Items[2].Name == "Counts" && section.Items[2].Items![0].Number == 9, "a named list");
                Check((section.Items[3].Items is not null) == extra, "the tail is there only in the newer file");
                var written = new MemoryStream();
                RecordReader.Write(section, written);
                Check(written.ToArray().AsSpan().SequenceEqual(data), "written back byte for byte");
            }
        });
        yield return ("record layouts: a line for one file version wins there, and a section is checked one list item at a time", () =>
        {
            var layouts = RecordLayouts.Parse("""
                Section@1: L(o) b
                Section.19.04@1: L(o)
                Story@3: i
                Story.19.04@3: b
                """);
            Check(layouts.Of("Story", 3, 1904)![0].Kind == RecordLayouts.Kind.Byte && layouts.Of("Story", 3, 2305)![0].Kind == RecordLayouts.Kind.Int32, "the 19.04 line only in 19.04 files");
            Check(layouts.Of("Story", 3)![0].Kind == RecordLayouts.Kind.Int32 && layouts.OfSection(1, 1904)!.Count == 1 && layouts.OfSection(1, 2001)!.Count == 2, "a section line for one version");
            foreach (var (version, value, tail) in new[] { (2305, new byte[] { 7, 0, 0, 0 }, new byte[] { 5 }), (1904, new byte[] { 7 }, Array.Empty<byte>()) })
            {
                var data = new MemoryStream();
                data.WriteByte(1); data.Write(BitConverter.GetBytes(2));
                data.Write(Record("Story", 3, value)); data.Write(Record("Story", 3, value));
                data.Write(tail);
                var bytes = data.ToArray();
                var reader = new RecordReader(bytes, layouts, version);
                Check(reader.CheckSection(1, 0, bytes.Length), $"version {version}: checked item by item");
                var whole = new MemoryStream();
                RecordReader.Write(reader.ReadSection(1, 0, bytes.Length), whole);
                Check(whole.ToArray().AsSpan().SequenceEqual(bytes), $"version {version}: read whole gives the same");
            }
        });
        yield return ("record layouts: a section's top-level Z(...) Y(...) is checked item by item as it is read whole (Ehab 2026-12-14, PR 761)", () =>
        {
            // CheckSection read each top-level field into a list of its own, so a Y(...) never saw the Z(...) before it,
            // read nothing and refused a section that ReadSection reads whole. Ehab got past it by putting
            // Section.19.14@8's Z(...) Y(...) in a group.
            var layouts = RecordLayouts.Parse("""
                Section@1: L(o) Z(i) Y(b b) b
                Story@3: i
                """);
            foreach (var (present, label) in new[] { (true, "Z holds its number"), (false, "Z is 0, so Y's two bytes follow") })
            {
                var data = new MemoryStream();
                data.WriteByte(1); data.Write(BitConverter.GetBytes(1)); data.Write(Record("Story", 3, new byte[] { 7, 0, 0, 0 }));
                if (present) { data.WriteByte(1); data.Write(BitConverter.GetBytes(42)); }
                else { data.WriteByte(0); data.WriteByte(8); data.WriteByte(9); }
                data.WriteByte(5);
                var bytes = data.ToArray();
                var reader = new RecordReader(bytes, layouts);
                var whole = new MemoryStream();
                RecordReader.Write(reader.ReadSection(1, 0, bytes.Length), whole);
                Check(whole.ToArray().AsSpan().SequenceEqual(bytes), $"{label}: read whole and written back");
                Check(reader.CheckSection(1, 0, bytes.Length), $"{label}: checked item by item, the same");
            }
        });
        yield return ("the record layouts that ship for ETABS read: every section line and record line parses", () =>
        {
            var layouts = RecordLayouts.Shipped("ETABS");
            Check(layouts.Count > 50, $"{layouts.Count} record layouts");
            foreach (var n in Enumerable.Range(1, 11)) Check(layouts.OfSection(n) is not null, $"section {n} has a layout");
            Check(layouts.Of("Story", 3) is not null && layouts.Of("GridLine", 3) is not null && layouts.Of("LoadPattern", 4) is not null, "stories, grid lines and load patterns known");
        });
        yield return ("the record layouts that ship for SAP2000 read: a file with no section table is one Section@1", () =>
        {
            var layouts = RecordLayouts.Shipped("SAP2000");
            Check(layouts.Count > 50 && layouts.OfSection(1) is not null, $"{layouts.Count} record layouts and a section line");
        });
        yield return ("SAP2000 26 layouts: a mass source from loads keeps its patterns and factors, one from elements writes two empty lists", () =>
        {
            // Learnt from SAP2000 26.3 files saved on the PC (Ahmed 2026-12-04); the bytes here are built by the test.
            var shipped = RecordLayouts.Shipped("SAP2000");
            foreach (var (cls, format) in new[] { ("S_Colors", 3), ("S_MiscOptions", 6), ("S_MeshingOptions", 1), ("TYPoint", 1) })
                Check(shipped.Of(cls, format) is not null, $"{cls}@{format} known");
            Check(shipped.Of("WINDOWSTATEARRAY", 6)!.Any(f => f.Name == "BridgeObjectLoad"), "each window keeps its own object lists");
            var layouts = RecordLayouts.Parse("Section@1: L(o)\nS_MassSource@1: " + string.Join(' ', shipped.Of("S_MassSource", 1)!.Select(f => f.Kind switch
            {
                RecordLayouts.Kind.Text => "s", RecordLayouts.Kind.Byte => "b", RecordLayouts.Kind.Int32 => "i",
                RecordLayouts.Kind.List => f.Items![0].Kind == RecordLayouts.Kind.Double ? "L(d)" : "L(i)", var k => throw new Exception($"{k} not expected"),
            } + (f.Name is null ? "" : ":" + f.Name))));
            var fromLoads = new MemoryStream();
            fromLoads.WriteByte(6); fromLoads.Write(Encoding.ASCII.GetBytes("MSSRC1")); fromLoads.Write([1, 0, 0, 1]); fromLoads.Write(BitConverter.GetBytes(2));
            fromLoads.WriteByte(1); fromLoads.Write(BitConverter.GetBytes(2)); fromLoads.Write(BitConverter.GetBytes(1)); fromLoads.Write(BitConverter.GetBytes(3));
            fromLoads.WriteByte(1); fromLoads.Write(BitConverter.GetBytes(2)); fromLoads.Write(BitConverter.GetBytes(1.0)); fromLoads.Write(BitConverter.GetBytes(0.25));
            fromLoads.WriteByte(1);
            var fromElements = new MemoryStream();
            fromElements.WriteByte(7); fromElements.Write(Encoding.ASCII.GetBytes("MSSSRC1")); fromElements.Write([1, 1, 1, 0]); fromElements.Write(BitConverter.GetBytes(0)); fromElements.Write([0, 0, 0]);
            var body = new MemoryStream();
            body.WriteByte(1); body.Write(BitConverter.GetBytes(2));
            body.Write(Record("S_MassSource", 1, fromElements.ToArray())); body.Write(Record("S_MassSource", 1, fromLoads.ToArray()));
            var data = body.ToArray();
            var sources = new RecordReader(data, layouts).ReadSection(1, 0, data.Length).Items![0].Items!;
            Check(sources[0].Field("LoadPatterns")!.Items is null && sources[0].Field("IsDefault")!.Number == 0, "from elements: no patterns");
            Check(sources[1].Field("LoadPatterns")!.Items!.Select(v => v.Number).SequenceEqual([1L, 3L]) && sources[1].Field("ScaleFactors")!.Items![1].Double == 0.25
                && sources[1].Field("IsDefault")!.Number == 1, "from loads: patterns 1 and 3, factors 1 and 0.25, the default");
            var written = new MemoryStream();
            RecordReader.Write(new RecordReader(data, layouts).ReadSection(1, 0, data.Length), written);
            Check(written.ToArray().AsSpan().SequenceEqual(data), "written back byte for byte");
        });
        yield return ("a SAFE file is read by the layouts of the platform it shares with the newer ETABS, with SAFE's own records over them", () =>
        {
            var safe = RecordLayouts.Shipped("SAFE");
            Check(safe.Count > RecordLayouts.Shipped("ETABS").Count && safe.OfSection(4) is not null, "SAFE has the shared layouts and its own"); // ETABS itself
        });
        yield return ("a section designer polygon ends with a text (edits4 412-414)", () =>
        {
            // 412 (2026-12-04) stopped in section 2 at its SD section: the polygon's last field is a text
            // ("~NothingString~" there); an empty one is the single byte 0 that was read as a byte before.
            Check(RecordLayouts.Shipped("ETABS").Of("SectionPolygon", 1)![^1].Kind == RecordLayouts.Kind.Text, "a polygon's last field is a text"); // ETABS itself
        });

        yield return ("a shell edge release with both lists empty stops after them (a 3-corner floor, R13 2026-12-05)", () =>
        {
            // Ahmed's run copy with a 3-corner floor saved by ETABS 23.2: its 4th edge release is 00 00 00 and no more;
            // a 4-corner floor's edge is two lists of 5 then 4 numbers and 3 bytes.
            var line = System.IO.File.ReadAllLines(Path.Combine(SourceText.Root(), "src/CsiProMax.Core/Seeds/layouts-etabs.txt")).Single(l => l.StartsWith("ShellEdgeRelease@1:", StringComparison.Ordinal));
            var layouts = RecordLayouts.Parse("Section@1: L(o)\n" + line);
            var body = new MemoryStream();
            body.WriteByte(1); body.Write(BitConverter.GetBytes(2));
            var full = new MemoryStream(); full.WriteByte(0); foreach (var _ in new[] { 0, 1 }) { full.WriteByte(1); full.Write(BitConverter.GetBytes(5)); full.Write(new byte[5]); } full.Write(new byte[35]);
            body.Write(Record("ShellEdgeRelease", 1, full.ToArray()));
            body.Write(Record("ShellEdgeRelease", 1, [0, 0, 0]));
            var data = body.ToArray();
            var section = new RecordReader(data, layouts).ReadSection(1, 0, data.Length);
            Check(section.Items![0].Items!.Count == 2, "both edge releases read");
            var written = new MemoryStream();
            RecordReader.Write(section, written);
            Check(written.ToArray().AsSpan().SequenceEqual(data), "written back byte for byte");
        });

        yield return ("an ETABS 20.0 point spring with notes and its stiffness inline is read and written back (CPM-PS, Ehab 2026-12-13)", () =>
        {
            // ETABS 20.0 saves on Ehab's PC (0.4.114 rerun): the notes are a text ("field test"), and a spring with no links
            // writes 0, then its 21 stiffness terms and ten values inline, as SAFE 20.1 does.
            static void Text(MemoryStream m, string t) { m.WriteByte((byte)t.Length); m.Write(Encoding.ASCII.GetBytes(t)); }
            var body = new MemoryStream();
            Text(body, "CPM-PS"); Text(body, "1d926faa"); Text(body, "field test");
            body.Write(BitConverter.GetBytes(0x00FF0000)); body.WriteByte(1); body.WriteByte(0);
            body.WriteByte(0); body.WriteByte(1); body.Write(BitConverter.GetBytes(21));
            for (var k = 0; k < 21; k++) body.Write(BitConverter.GetBytes(k == 0 || k == 6 ? 1000.0 : 0.0));
            body.Write(BitConverter.GetBytes(0)); body.Write(BitConverter.GetBytes(1)); body.Write(BitConverter.GetBytes(0.0)); body.Write(BitConverter.GetBytes(0.1));
            body.Write(BitConverter.GetBytes(0)); foreach (var _ in new[] { 1, 2, 3, 4 }) body.Write(BitConverter.GetBytes(1.0)); body.Write(BitConverter.GetBytes(0));
            var data = Record("PointSpringProperty", 4, body.ToArray());
            var layouts = RecordLayouts.Parse("Section@1: o\n" + System.IO.File.ReadAllLines(Path.Combine(SourceText.Root(), "src/CsiProMax.Core/Seeds/layouts-etabs.txt")).Single(l => l.StartsWith("PointSpringProperty@4:", StringComparison.Ordinal)));
            var section = new RecordReader(data, layouts).ReadSection(1, 0, data.Length);
            var spring = section.Items![0];
            Check(Encoding.ASCII.GetString(spring.Field("Notes")!.Bytes!) == "field test", "the notes read as a text");
            Check(spring.Items!.Any(v => v.Kind == RecordLayouts.Kind.Otherwise && v.Items is not null && v.Items[0].Items!.Count == 21), "the 21 stiffness terms read inline");
            var written = new MemoryStream();
            RecordReader.Write(section, written);
            Check(written.ToArray().AsSpan().SequenceEqual(data), "written back byte for byte");
        });

        yield return ("springs given to joints themselves are no definitions: two without a name do not stop the save (RS1P.EDB, 2026-12-31)", () =>
        {
            static Value Spring(string name, int format) => new() { Kind = RecordLayouts.Kind.Record, Class = "PointSpringProperty", Format = format, Items = [new() { Kind = RecordLayouts.Kind.Text, Name = "Name", Bytes = Encoding.UTF8.GetBytes(name) }] };
            var named = EdbSafeValues.PointSprings([Spring("~NothingString~", 5), Spring("PSP", 5), Spring("~NothingString~", 5), Spring("Footing", 1)]).Select(s => s.Items![0].Text).ToList();
            Check(named.SequenceEqual(["PSP"]), "only the named spring is a definition: " + string.Join(", ", named));
        });

        yield return ("results cleared: the load patterns and cases ETABS makes of a walking vibration go, as its own unlock took them (RS1P.EDB, 2026-12-31)", () =>
        {
            static Value Named(string cls, string name) => new() { Kind = RecordLayouts.Kind.Record, Class = cls, Format = 3, Items = [new() { Kind = RecordLayouts.Kind.Text, Name = "Name", Bytes = Encoding.UTF8.GetBytes(name) }] };
            static Value List(string cls, params string[] names) => new() { Kind = RecordLayouts.Kind.List, Items = [.. names.Select(n => Named(cls, n))] };
            var walk = Named("WalkingVibration", "WALK"); for (var i = 1; i < 24; i++) walk.Items!.Add(new() { Kind = RecordLayouts.Kind.Int32, Number = 15 });
            var (patterns, cases) = (List("LoadPattern", "Dead", "~WV-OTHER-1", "~LLRF", "~WV-WALK-1", "~WV-WALK-14"), List("LoadCase", "Dead", "WALK", "~LLRF", "~WV-WALK", "~WV-Ritz-WALK"));
            var said = AnalysisResults.DropWalking(new Value { Kind = RecordLayouts.Kind.Record, Items = [patterns, cases, new() { Kind = RecordLayouts.Kind.List, Items = [walk] }] });
            string Names(Value l) => string.Join(",", l.Items!.Select(v => v.Items![0].Text));
            Check(Names(patterns) == "Dead,~WV-OTHER-1,~LLRF" && Names(cases) == "Dead,WALK,~LLRF", "left: " + Names(patterns) + " and " + Names(cases));
            Check(walk.Items![23].Number == 0 && walk.Items[20].Number == 15 && said.Count == 2, "the vibration's case number goes, the rest of it stays");
        });

        yield return ("a new joint takes its name from the point a run left at a diaphragm's centre, never from one of the model (RS1P.EDB, 2026-12-31)", () =>
        {
            static Value Point(string name, int own) => new() { Kind = RecordLayouts.Kind.Record, Class = "PointName", Format = 1, Items = [.. Enumerable.Range(0, 12).Select(i =>
                i == 1 ? new Value { Kind = RecordLayouts.Kind.Text, Name = "Name", Bytes = Encoding.UTF8.GetBytes(name) } : new Value { Kind = RecordLayouts.Kind.Byte, Number = i == 11 ? own : 0 })] };
            var points = new List<Value> { Point("1", 0), Point("2", 1), Point("3", 1) };
            string Names() => string.Join(",", points.Select(p => p.Items![1].Text));
            EdbEdits.FreeOfCentre(points, "1"); EdbEdits.FreeOfCentre(points, "9");
            Check(Names() == "1,2,3", "the model's own point and a free name change nothing: " + Names());
            EdbEdits.FreeOfCentre(points, "2");
            Check(Names() == "1,4,3", "the centre's point goes to the next free number: " + Names());
            // Convert Beams to Slab Areas leaves the beam with ETABS's word for no section.
            var m = CsiProMax.Model.Templates.ConcreteFrame("x", [6], [5], 1, 3.0); m.LineAssigns.First().Section = "NONE";
            Check(!CsiProMax.Checks.ModelChecks.Run(m).Any(f => f.Message.Contains("'NONE'")), "a beam without a section is not called an error");
        });

        yield return ("a new joint does not take the forces of the joint it is copied from (a wall drawn from the base, RS1P.EDB, 2026-12-31)", () =>
        {
            var joint = new Value { Kind = RecordLayouts.Kind.Record, Class = "Joint", Format = 8, Items = [.. Enumerable.Range(0, 48).Select(i => i is >= 35 and <= 38
                ? new Value { Kind = RecordLayouts.Kind.List, Items = [new() { Kind = RecordLayouts.Kind.Int32, Number = 1 }] } : new Value { Kind = RecordLayouts.Kind.Int32, Number = i })] };
            EdbEdits.NoAssignmentsOfCopiedJoint(joint);
            Check(joint.Items![35].Items is not null && Enumerable.Range(36, 3).All(i => joint.Items[i].Items is null), "its restraint stays; forces, displacements and temperatures go");
        });

        yield return ("Divide Frames cuts a beam below its level on the beam itself, level or sloping (a SAP2000 frame at mid height, 2026-12-31)", () =>
        {
            var m = CsiProMax.Model.Templates.ConcreteFrame("x", [6], [5], 1, 3.0);
            var beam = m.LineAssigns.First(a => m.Line(a.Label)!.Kind == CsiProMax.Model.LineKind.Beam); var line = m.Line(beam.Label)!;
            var (i, j) = (m.Point(line.PointI)!, m.Point(line.PointJ)!);
            line.PointI = m.PointAt(i.X, i.Y, 1.2).Name; line.PointJ = m.PointAt(j.X, j.Y, 0.6).Name;
            var parts = CsiProMax.Model.ModelOps.Divide(m, new(true, beam.Label, beam.Story), 3).Select(o => m.Line(o.Label)!).ToList();
            var below = parts.Select(l => m.Point(l.PointI)!.Below).Append(m.Point(parts[^1].PointJ)!.Below).Select(b => Math.Round(b, 6)).ToList();
            Check(below.SequenceEqual([1.2, 1.0, 0.8, 0.6]), "the joints along the beam lie " + string.Join(", ", below) + " below the level");
        });

        yield return ("Divide at story levels keeps a brace and a wall on their own lines when an end stands below its level (2026-12-31)", () =>
        {
            CsiProMax.Model.StructuralModel Model() => CsiProMax.Model.Templates.ConcreteFrame("x", [6], [5], 2, 3.0);
            // A brace from (0, 0) at the base to (6, 0), 1.5 under the second level: z = 0 to 4.5, so it crosses z = 3 at x = 4.
            var m = Model(); var top = m.Stories[^1].Name; var low = m.Stories[^2].Name;
            var like = m.LineAssigns.First(a => m.Line(a.Label)!.Kind == CsiProMax.Model.LineKind.Beam);
            m.Lines.Add(new CsiProMax.Model.LineObject { Label = "D90", Kind = CsiProMax.Model.LineKind.Brace, PointI = m.PointAt(0, 0).Name, PointJ = m.PointAt(6, 0, 1.5).Name, StoriesBelowI = 2 });
            m.LineAssigns.Add(new CsiProMax.Model.LineAssign { Label = "D90", Story = top, Section = like.Section });
            var parts = CsiProMax.Model.ModelOps.DivideAtLevels(m, new(true, "D90", top)).Select(o => (o.Story, L: m.Line(o.Label)!)).ToList();
            var mid = m.Point(parts.Single(p => p.Story == low).L.PointJ)!;
            Check(parts.Count == 2 && Math.Abs(mid.X - 4) < 1e-6 && mid.Below == 0, $"the brace is cut at x = {mid.X}, {mid.Below} below the level");
            Check(Math.Abs(m.Point(parts.Single(p => p.Story == top).L.PointJ)!.Below - 1.5) < 1e-6, "the brace's top end left its height");
            // A wall over both stories whose top edge stands 1 below the level at one end.
            m = Model(); top = m.Stories[^1].Name; low = m.Stories[^2].Name;
            var (a0, a1, b1) = (m.PointAt(0, 0).Name, m.PointAt(6, 0).Name, m.PointAt(6, 0, 1.0).Name);
            m.Areas.Add(new CsiProMax.Model.AreaObject { Label = "W90", Kind = CsiProMax.Model.AreaKind.Wall, PointNames = [a0, a1, b1, a0], StoriesBelow = [2, 2, 0, 0] });
            m.AreaAssigns.Add(new CsiProMax.Model.AreaAssign { Label = "W90", Story = top });
            var walls = CsiProMax.Model.ModelOps.DivideAreaAtLevels(m, new(false, "W90", top)).ToDictionary(o => o.Story, o => m.Area(o.Label)!);
            List<string> Corners(string story) => [.. walls[story].PointNames.Select((n, k) => (P: m.Point(n)!, Z: m.Elevation(m.StoryIndex(story) - walls[story].StoriesBelow[k]) - m.Point(n)!.Below)).Select(c => $"{c.P.X:0.##} {c.Z:0.##}").Order(StringComparer.Ordinal)];
            Check(string.Join(", ", Corners(low)) == "0 0, 0 3, 6 0, 6 3", "the lower wall: " + string.Join(", ", Corners(low)));
            Check(string.Join(", ", Corners(top)) == "0 3, 0 6, 6 3, 6 5", "the upper wall: " + string.Join(", ", Corners(top)));
        });

        yield return ("a link's end moved in plan keeps its height below the level (2026-12-31)", () =>
        {
            var m = CsiProMax.Model.Templates.ConcreteFrame("x", [6], [5], 2, 3.0); var story = m.Stories[^1].Name;
            (m.Links ??= []).Add(new CsiProMax.Model.LinkObject { Label = "K90", PointI = m.PointAt(0, 0, 0.8).Name, PointJ = m.PointAt(2, 0, 0.8).Name, StoryI = story, StoryJ = story });
            CsiProMax.Model.ObjectReshape.Move(m, "link", "K90", [2, 0], [3, 1]);
            var j = m.Point(m.Links.Find(k => k.Label == "K90")!.PointJ)!;
            Check(j.X == 3 && j.Y == 1 && Math.Abs(j.Below - 0.8) < 1e-6, $"the end went to ({j.X}, {j.Y}), {j.Below} below the level");
        });

        yield return ("a floor below its level is divided where it lies, level or sloping (2026-12-31)", () =>
        {
            var m = CsiProMax.Model.Templates.ConcreteFrame("x", [6], [5], 1, 3.0);
            var floor = m.AreaAssigns.First(a => m.Area(a.Label)!.Kind == CsiProMax.Model.AreaKind.Floor); var area = m.Area(floor.Label)!;
            // 1 below the level along x = 0 and 0.4 along x = 6.
            area.PointNames = area.PointNames.Select(n => m.Point(n)!).Select(p => m.PointAt(p.X, p.Y, 1.0 - p.X / 10).Name).ToList();
            var made = CsiProMax.Model.ModelOps.ReplaceFloors(m, [new(false, floor.Label, floor.Story)], [[(0, 0), (3, 0), (3, 5), (0, 5)], [(3, 0), (6, 0), (6, 5), (3, 5)]]);
            foreach (var p in made.SelectMany(o => m.Area(o.Label)!.PointNames).Select(n => m.Point(n)!))
                Check(Math.Abs(p.Below - (1.0 - p.X / 10)) < 1e-6, $"the corner at ({p.X}, {p.Y}) lies {p.Below} below the level");
        });

        yield return ("an ETABS 20.0 line (Class.19.14@n) is used for ETABS 20.0 files only (gap E14, Ehab 2026-12-13)", () =>
        {
            var shipped = RecordLayouts.Shipped("ETABS"); // ETABS itself
            var older = shipped.Of("SteelPreferences", 12, 1914)!;
            var newer = shipped.Of("SteelPreferences", 12, 2305)!;
            Check(older[^2].Kind == RecordLayouts.Kind.Present && older[^1].Kind == RecordLayouts.Kind.Otherwise, "ETABS 20.0 ends with its two bytes as Z(...) Y(...), the first of them saying whether design envelopes follow (Ehab 2026-12-14)"); // ETABS itself
            Check(newer.Last(f => f.Kind != RecordLayouts.Kind.Absent) is { Kind: RecordLayouts.Kind.Aside, Items: [{ Kind: RecordLayouts.Kind.Byte }] } && newer[^6].Kind == RecordLayouts.Kind.Int32, "newer files keep the number before the last byte");
            Check(!ReferenceEquals(shipped.OfSection(8, 1914), shipped.OfSection(8, 2305)), "section 8 has its own line for ETABS 20.0"); // ETABS itself
        });
    }
}
