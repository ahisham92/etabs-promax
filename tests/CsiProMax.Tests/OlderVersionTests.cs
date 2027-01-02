using System.Text;
using CsiProMax.Assistant.Etabs;
using CsiProMax.ProgramFiles;

/// <summary>
/// ETABS's .EDB and SAP2000's .SDB of every version from 20 up (Ahmed 2026-12-30: "Proceed with other programs same way for
/// etabs and sap as well", after SAFE 20.3). The records were learnt from CSI's own verification examples and other real files,
/// none of which is in the repo: the last tests run only when CPM_OLD_VERSIONS names a folder of such files.
/// </summary>
static class OlderVersionTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static byte[] Rec(string cls, int format, byte[] body) => [1, (byte)cls.Length, .. Encoding.ASCII.GetBytes(cls), .. BitConverter.GetBytes(format), .. body];
    static byte[] D(double v) => BitConverter.GetBytes(v);
    static byte[] I(int v) => BitConverter.GetBytes(v);

    static byte[] Written(Value v) { using var to = new MemoryStream(); RecordReader.Write(v, to); return to.ToArray(); }

    static bool Refused(Action act, string words)
    {
        try { act(); return false; } catch (InvalidDataException ex) { return ex.Message.Contains(words, StringComparison.Ordinal); }
    }

    /// <summary>A file of these header texts whose model data holds nothing but one record nobody knows.</summary>
    static ProgramFile Strange(string program, string first, string second, long[]? sections)
    {
        byte[] Head(string t) => [16, .. Encoding.ASCII.GetBytes(t.PadRight(16))];
        return new ProgramFile { Program = program, Version = first, Version2 = second, Sections = sections, Data = [.. Head(program), .. Head(first), .. Head(second), .. Rec("S_NobodyKnows", 7, new byte[40])] };
    }

    static string Refusal(ProgramFile file, string ending)
    {
        var path = Path.Combine(Path.GetTempPath(), "cpm-older-" + Guid.NewGuid().ToString("N") + ending);
        File.WriteAllBytes(path, file.Write());
        try { ProgramModelOpen.Open(path); return ""; }
        catch (EtabsException ex) { return ex.Message; }
        finally { File.Delete(path); }
    }

    public static IEnumerable<(string, Action)> All()
    {
        // Saved in the file's own version (Ahmed 2027-01-02): each record new in a change is written with the number that version has.
        yield return ("a record made for an older SAP2000 file has that version's own number and length (2027-01-02)", () =>
        {
            foreach (var (cls, version, format) in new[] { ("S_Hinge", 2001, 3), ("S_Hinge", 2511, 8), ("S_LINEOBJECTS", 2105, 3), ("S_AREAOBJECTS", 2105, 4), ("TYFCLoad", 2211, 1), ("TYFCLoad", 2301, 2), ("PATTERNARRAY", 2404, 1), ("PATTERNARRAY", 2514, 2), ("CONSTRAINTARRAY", 2001, 2) })
                Check(SapOlderRecords.FormatOf(cls, version) == format, $"{cls} of {version}: {SapOlderRecords.FormatOf(cls, version)}");
            var layouts = RecordLayouts.Shipped("SAP2000");
            Value Pattern(byte last) => new() { Kind = RecordLayouts.Kind.Record, Class = "PATTERNARRAY", Format = 2, Items =
                [new() { Kind = RecordLayouts.Kind.Text, Bytes = Encoding.ASCII.GetBytes("JP") }, new() { Kind = RecordLayouts.Kind.Byte, Number = 1 }, new() { Kind = RecordLayouts.Kind.Double, Bytes = D(0) }, new() { Kind = RecordLayouts.Kind.Raw, Bytes = [0, 0, 0, 0, 0, last] }] };
            Check(Written(SapOlderRecords.Down(Pattern(0), layouts, 2001)).SequenceEqual(Rec("PATTERNARRAY", 1, [2, .. Encoding.ASCII.GetBytes("JP"), 1, .. D(0), .. new byte[5]])), "a joint pattern of 20.1");
            Check(Written(SapOlderRecords.Down(Pattern(1), layouts, 2622)).Length == Written(SapOlderRecords.Down(Pattern(0), layouts, 2001)).Length + 1, "a joint pattern of 26.3");
            Check(Refused(() => SapOlderRecords.Down(Pattern(1), layouts, 2001), "has no place for"), "a setting 20.1 has no place for is named");
        });
        // Hinges in the files of 20.1 to 25.0 (Ahmed's PC, a 20.1 file's six hinges, 2027-01-02): an older file's hinge comes back byte for byte, and a new one goes in as a hinge of that version.
        yield return ("hinges go into a file of SAP2000 20.1 as it keeps them, and come out as they were (2027-01-02)", () =>
        {
            var layouts = RecordLayouts.Shipped("SAP2000");
            byte[] Mark(string name, int format) => [1, (byte)name.Length, .. Encoding.ASCII.GetBytes(name), .. BitConverter.GetBytes(format)];
            byte[] I(params int[] n) => [.. n.SelectMany(BitConverter.GetBytes)];
            // the kind, the yield marks, a curve with its eight lists (empty or of two), and whose hinge it is
            byte[] Curve(bool filled) => [.. Mark("S_HingeCurveData", 1), 0, .. Mark("S_HingeSSCurve", 1), .. new[] { 8, 8, 8, 4, 8, 8, 8, 8 }.SelectMany(s => filled ? (byte[])[1, .. I(2), .. new byte[2 * s]] : [0])];
            byte[] Old(bool filled, int own, int frame) => [.. Mark("S_HingeProp", 2), 2, .. "H1"u8, .. I(6, 2), .. Mark("S_HingeNLProp", 2), .. I(9, 1), 1, 0, .. new byte[60], .. Curve(filled), .. new byte[28], .. I(0, own, own, frame), 0, 1];
            byte[] New(bool filled, int own, int frame) => [.. Mark("S_HingeProp", 3), 2, .. "H1"u8, .. I(6, 2), .. Mark("S_HingeNLProp", 3), .. I(9, 1), 0, 0, 1, 0, .. new byte[60], .. Curve(filled), .. new byte[32], .. I(0, own, own + 1, frame, 1), 1, 0, 1];
            foreach (var filled in new[] { false, true })
                foreach (var own in new[] { 0, 1 })
                {
                    var (old, made) = (Old(filled, own, own * 7), New(filled, own, own * 7));
                    var read = new RecordReader(old, RecordLayouts.Parse("Section@1: o", File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Core", "Seeds", "layouts-sap2000.txt"))), 2001).ReadSection(1, 0, old.Length);
                    var up = SapOlderRecords.Up(read.Items![0], layouts, 2001);
                    Check(up.Format == 3 && up.Items![1].Bytes.Length == made.Length - (2 + 11 + 4 + 3), $"read as the newest's: {up.Items![1].Bytes.Length} of {made.Length}");
                    Check(up.Items![1].Bytes.SequenceEqual(made[20..]), "the newest's bytes");
                    Check(Written(SapOlderRecords.Down(up, layouts, 2001)).SequenceEqual(old), "back as it was");
                }
            // Up to 25.1.0 an object has 4 end settings, and a solid's table a row for each and one more; a real 20.1 solid's record ends with a 1 and its place.
            Value Solid() => layouts.ReadRecord(Convert.FromHexString(SdbEdits.SolidRecordS02), SdbEdits.ProvenVersion);
            var solids = SapOlderRecords.Down(new Value { Kind = RecordLayouts.Kind.List, Items = [Solid(), Solid()] }, layouts, 2001);
            var second = Written(solids.Items![1]);
            Check(second.AsSpan().EndsWith((byte[])[1, .. I(4), 1, 1, 1, 1, 1, .. I(5), .. I(6), .. new byte[120 + 83], .. I(1), .. I(2)]), "a new solid in a 20.1 file");
            Check(Written(SapOlderRecords.Down(Solid(), layouts, 2511)).AsSpan().IndexOf((byte[])[.. I(11), .. I(6)]) > 0, "today's table from 25.1.1 on");
            var link = layouts.ReadRecord(Convert.FromHexString(SdbEdits.LinkRecordP19a), SdbEdits.ProvenVersion);
            var older = SapOlderRecords.Down(link, layouts, 2001);
            Check(older.Items![10].Items!.Count == 4 && SdbEdits.IsPlainLink(older), "a 20.1 link is read as a link");
            foreach (var mark in older.Items[10].Items!.Skip(1)) mark.Number = 0;
            Check(SdbEdits.IsPlainLink(older), "a link whose marks are not all set is read as a link");
            // A new area of 26.0 has a concrete shell design with its own place, and one that has none (a file of 26.0 has both) keeps none.
            var layout = layouts.Of("S_AREAOBJECTS", 6, 2514)!.First(f => f.Kind == RecordLayouts.Kind.Aside).Items!;
            var design = SapOlderRecords.NewAreaDesign(layout);
            Value Area(List<Value> end) => new() { Kind = RecordLayouts.Kind.Record, Class = "S_AREAOBJECTS", Format = 6, FileFormat = 6, Items = [new() { Kind = RecordLayouts.Kind.Int32, After = end }] };
            List<Value> none = [new() { Kind = RecordLayouts.Kind.Text, Bytes = "~NothingObject~"u8.ToArray() }, new() { Kind = RecordLayouts.Kind.Otherwise }];
            var without = Written(Area(none));
            var areas = SapOlderRecords.Down(new Value { Kind = RecordLayouts.Kind.List, Items = [Area(none), Area(design)] }, layouts, 2514);
            Check(Written(areas.Items![0]).SequenceEqual(without) && design[1].Items![8].Number == 2 && design[1].Items![18].Items![1].Number == 1, "a new area's design in a 26.0 file");
            // SAP2000 26.3 stops at a hinge's results without their last three numbers.
            Value Nothing() => new() { Kind = RecordLayouts.Kind.List };
            var results = new Value { Kind = RecordLayouts.Kind.Record, Class = "S_FrameHingeResult", Format = 3, Items = [Nothing(), Nothing(), Nothing(), Nothing(), new() { Kind = RecordLayouts.Kind.Raw, Bytes = new byte[28] }] };
            Check(Written(SapOlderRecords.Down(results, layouts, 2001)).SequenceEqual((byte[])[.. Mark("S_FrameHingeResult", 2), .. new byte[32], 1, .. I(3), .. new byte[24]]), "a new hinge's results");
        });
        // Links and hinges of CSI's own examples of 20 to 22 were left out when the file was opened (2027-01-02).
        yield return ("older SAP2000: a hinge property without the two newer pieces is read, one with an unknown value is not (2027-01-02)", () =>
        {
            Value Hinge(byte[] b) => new() { Kind = RecordLayouts.Kind.Record, Class = "S_HingeProp", Format = 2, Items = [new() { Kind = RecordLayouts.Kind.Raw, Bytes = b }] };
            var wide = SdbEdits.WidenedHinge(Hinge(new byte[7042])).Items![0].Bytes;
            Check(wide.Length == 7410 && !wide[7003..7347].All(b => b == 0), "the missing pieces are a new hinge's");
            // the newest's bytes, with an older file's own where that leaves its own
            var all = SdbEdits.NewHingeBytes();
            foreach (var (at, hex) in SdbEdits.OlderHingeOwn) Convert.FromHexString(hex).CopyTo(all, at);
            byte[] old = [.. all[..465], .. all[489..7003], .. all[7347..]];
            var kept = (byte[])old.Clone();
            Check(SdbEdits.ReadHingeM3(SdbEdits.WidenedHinge(Hinge(old))) is { Direction: 6, Symmetric: true } && old.SequenceEqual(kept), "read, its own bytes as they were");
            old[1443 - 24]++;
            Check(SdbEdits.ReadHingeM3(SdbEdits.WidenedHinge(Hinge(old))) is null, "another value there keeps it left out");
        });
        // Areas 1 and 4 deleted took the bar sizes of 1 and 4 square inches with them, as both have a column "Area" (a CSI example with joints by radius and angle, 2027-01-02).
        yield return ("a bar size's or a section's Area is a size, not SAP2000's area of that number (2027-01-02)", () =>
        {
            foreach (var table in new[] { "REBAR SIZES", "CABLE SECTION DEFINITIONS", "TENDON SECTION DEFINITIONS", "FRAME SECTION PROPERTIES 01 - GENERAL" }) Check(!SdbSave.OfAreas(table), table);
            foreach (var table in new[] { "CONNECTIVITY - AREA", "AREA SECTION ASSIGNMENTS", "AREA LOADS - UNIFORM", "JOINT LOADS - BY AREA" }) Check(SdbSave.OfAreas(table), table);
        });
        // CSI's older examples opened and saved again by SAP2000 26.3 (2026-12-31): the two lists near the end of a steel overwrite are empty
        // there, and an aluminum or cold formed one can have braces. Sixteen such files were refused.
        yield return ("SAP2000 26.3's design overwrites are read with their lists empty or filled, and braces in any of them (2026-12-31)", () =>
        {
            var layouts = RecordLayouts.Parse("Section@1: o", File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Core", "Seeds", "layouts-sap2000.txt")));
            byte[] Named(string name, int format) => [1, (byte)name.Length, .. System.Text.Encoding.ASCII.GetBytes(name), .. BitConverter.GetBytes(format)];
            byte[] List(int n, int size) => n == 0 ? [0] : [1, .. BitConverter.GetBytes(n), .. new byte[n * size]];
            // a frame's place, the block before the braces, the braces (their two texts empty) and what follows them
            byte[] Record(string name, int format, int before, int braces, byte[] after) =>
                [.. Named(name, format), 7, 0, 0, 0, .. new byte[before], 1, 0, 0, 0, 0, .. BitConverter.GetBytes(braces), .. List(braces, 1), .. List(braces, 8), 0, 0, 0, 0, 0, 0, 0, 0, 0, .. after];
            void Reads(string what, byte[] data) => Check(new RecordReader(data, layouts, 2622).CheckSection(1, 0, data.Length), what);
            foreach (var braces in new[] { 0, 2 })
            {
                Reads("steel, lists filled", Record("S_SteelData", 11, 264, braces, [.. new byte[640], .. List(15, 8), .. List(10, 4), .. new byte[28]]));
                Reads("steel, lists empty", Record("S_SteelData", 11, 264, braces, new byte[670]));
                Reads("aluminum", Record("S_AluminumData", 8, 436, braces, new byte[172]));
                Reads("cold formed", Record("S_ColdFormedData", 7, 456, braces, new byte[196]));
            }
        });

        yield return ("older versions: a value an older record does not have keeps its place, is never written, and a change to it is refused", () =>
        {
            var layouts = RecordLayouts.Parse("Thing@2: d:A i:New d:B L(i):List\nThing@1: d:A -i:New d:B -L:List");
            var old = Rec("Thing", 1, [.. D(1.5), .. D(2.5)]);
            var read = layouts.ReadRecord(old, 2000);
            Check(read.Items!.Count == 4 && read.Items[1].Absent && read.Items[3].Absent && read.Field("B")!.Double == 2.5, "the places are not the newer record's");
            Check(Written(read).AsSpan().SequenceEqual(old), "not written back to the same bytes");
            read.Items[1].Number = 3;
            Check(Refused(() => Written(read), "New"), "a value was dropped in silence");
        });

        yield return ("older versions: fields only the older record has are kept beside their neighbour, and a shorter block is written at its own length", () =>
        {
            var layouts = RecordLayouts.Parse("Thing@2: d:A d:B x6\nThing@1: d:A A(i d) d:B x4/6");
            var old = Rec("Thing", 1, [.. D(1), .. I(9), .. D(7), .. D(2), 1, 2, 3, 4]);
            var read = layouts.ReadRecord(old, 2000);
            Check(read.Items!.Count == 3 && read.Field("B")!.Double == 2 && read.Items[0].After is [{ Number: 9 }, { Double: 7 }] && read.Items[2].Bytes.Length == 6, "the places are not the newer record's");
            Check(Written(read).AsSpan().SequenceEqual(old) && Written(read.Clone()).AsSpan().SequenceEqual(old), "not written back to the same bytes");
            read.Items[2].Bytes[5] = 1;
            Check(Refused(() => Written(read), "no place"), "the end of the block was dropped in silence");
        });

        yield return ("older versions: the design preferences of ETABS 20 to 23 are laid out in 23.2's places", () =>
        {
            var layouts = RecordLayouts.Shipped("ETABS"); // ETABS itself
            // Before the group of overwrites ETABS 20's records end in, field for field: the same count and the same kinds.
            static string Kinds(IEnumerable<RecordLayouts.Field> fields, int count) => string.Join(" ", fields.Take(count).Select(f => (f.Kind == RecordLayouts.Kind.Absent ? f.Items![0] : f).Kind));
            foreach (var (cls, newest, count, older) in new[] { ("ConcretePreferences", 18, 144, new[] { 13, 14, 15, 16 }), ("WallPreferences", 11, 136, new[] { 7, 8, 9, 10 }), ("SteelPreferences", 15, 155, new[] { 12, 13, 14 }), ("AutoSeismicLoad", 10, 265, new[] { 8, 9 }), ("AutoWindLoad", 11, 113, new[] { 9, 10 }) })
                foreach (var format in older)
                    foreach (var version in cls == "ConcretePreferences" && format < 14 ? new[] { 1916 } : new[] { 1914, 1916, 2120, 2305 })
                    {
                        if (layouts.Of(cls, format, version) is not { } own) throw new Exception($"no layout for {cls}@{format}");
                        Check(Kinds(own, count) == Kinds(layouts.Of(cls, newest, 2305)!, count), $"{cls}@{format} of {version} is not in {cls}@{newest}'s places");
                    }
        });

        yield return ("older versions: a file with a record nobody knows is refused with the program's version and the record's name", () =>
        {
            var sap = Strange("SAP2000", "24.1.0", "24.03", null);
            Check(SafeVersions.Name(sap) == "24.1.0", SafeVersions.Name(sap));
            var said = Refusal(sap, ".sdb");
            Check(said.Contains("(SAP2000 24.1.0)", StringComparison.Ordinal) && said.Contains("What stopped it: ", StringComparison.Ordinal) && said.Contains("S_NobodyKnows", StringComparison.Ordinal) && said.Contains(".s2k", StringComparison.Ordinal), said);
        });

        // Ahmed 2026-12-30: "for other versions find a way for them definitely they will be close to each other". Three records, the
        // third changed inside: 24.1's are as 24.0 has them, 24.4's as 24.4 does, and the made-up 24.03 has some of each.
        const string beside = "Section@1: o:One o:Two o:Three\nOne@1: i:A d:B\nOne.24.01@1: i:A\nTwo@1: s:Name i:C\nTwo.24.01@1: s:Name d:D i:C\nThree@1: i:E V2404(d:New) i:F";
        static ProgramFile Made(params byte[][] records)
        {
            byte[] Head(string t) => [16, .. Encoding.ASCII.GetBytes(t.PadRight(16))];
            return new ProgramFile { Program = "SAP2000", Version = "24.1.9", Version2 = "24.03", Sections = null, Data = [.. Head("SAP2000"), .. Head("24.1.9"), .. Head("24.03"), .. records.SelectMany(r => r)] };
        }
        yield return ("older versions: a version with no file is read by the two beside it, each changed record as the one or the other keeps it", () =>
        {
            var layouts = RecordLayouts.Parse(beside);
            Check(string.Join(" ", layouts.Differing(2401, 2404).Select(c => c.Class + c.Place)) == "One Three/1 Two", string.Join(" ", layouts.Differing(2401, 2404)));
            byte[] name = [1, (byte)'N'];
            byte[][] one = [Rec("One", 1, I(5)), Rec("One", 1, [.. I(5), .. D(1.5)])], two = [Rec("Two", 1, [.. name, .. D(2.5), .. I(6)]), Rec("Two", 1, [.. name, .. I(6)])], three = [Rec("Three", 1, [.. I(7), .. I(8)]), Rec("Three", 1, [.. I(7), .. D(3.5), .. I(8)])];
            for (var k = 0; k < 8; k++)
            {
                var (a, b, c) = (k & 1, k >> 1 & 1, k >> 2);
                var file = Made(one[a], two[b], three[c]);
                SafeVersions.Settle(file, 2403, [2401, 2404], of: layouts);
                // Mix 3 is what the lines give for its own number, so it needs no other version's.
                Check(k == 3 ? file.ReadAs is null : file.ReadAs is 2401 or 2404 && file.ReadAlsoAs is null == k is 0 or 7, $"mix {k}: read as {file.ReadAs} and {file.ReadAlsoAs}");
                var read = ProgramModel.ReadOnly(file, file.Layouts ?? layouts).Section(1).Items!;
                Check(read[0].Field("A")!.Number == 5 && read[1].Field("C")!.Number == 6 && read[2].Field("F")!.Number == 8 && read[2].Field("E")!.Number == 7, $"mix {k}: a value was read at another's place");
                Check(k is 0 or 3 or 7 || SafeVersions.NotProvenSaid(file).Contains(" together", StringComparison.Ordinal) && SafeVersions.NotWritten(file) is not null, $"mix {k}: {SafeVersions.NotProvenSaid(file)}");
            }
        });

        yield return ("older versions: a version with no file that has a record neither neighbour knows is still refused", () =>
        {
            var file = Made(Rec("One", 1, I(5)), Rec("Two", 1, [1, (byte)'N', .. I(6), .. I(6), .. I(6), .. I(6), .. I(6)]), Rec("Three", 1, [.. I(7), .. I(8)]));
            var layouts = RecordLayouts.Parse(beside);
            SafeVersions.Settle(file, 2403, [2401, 2404], of: layouts);
            Check(file.ReadAlsoAs is null && file.Layouts is null && RecordCoverage.Check(file, layouts).Any(r => !r.Same), "it was said to be read");
        });

        yield return ("older versions: ETABS 20's floors keep their uniform load set where 21's do", () =>
        {
            // The byte before the load set is the area's own; the area's hinge ends with its overwrite (as SAFE 20.3's 52 loaded floors have it).
            var layouts = RecordLayouts.Shipped("ETABS"); // ETABS itself
            static string After(IReadOnlyList<RecordLayouts.Field> line) => string.Join(" ", line.SkipWhile(f => f.Name != "LoadSet").TakeWhile(f => f.Name != "NumMeshPoints").Select(f => f.Kind));
            foreach (var version in new[] { 1914, 1916, 2001 })
            {
                Check(After(layouts.Of("Shell", 28, version)!) == After(layouts.Of("Shell", 29, 2120)!), $"{version}: the bytes after the load set are not 21's");
                Check(layouts.Of("GenWallHingeAssign", 3, version)![^1].Name == "Overwrite", $"{version}: a byte after the hinge's overwrite, which is the area's");
            }
        });

        yield return ("older versions: a SAP2000 load case's own settings are found with and without the objects it takes away", () =>
        {
            // 0.4.129 and 0.4.130 looked for them at the sixth place, where they no longer were: a response spectrum's combinations and
            // damping were left out, and new history, buckling and nonlinear cases were refused (found 2026-12-31).
            var layouts = RecordLayouts.Shipped("SAP2000");
            byte[] first = [.. Enumerable.Repeat((byte)5, 20)], last = [.. Enumerable.Range(1, 78).Select(i => (byte)i)];
            foreach (var version in new[] { 2001, 2100, 2603 })
            {
                var bytes = Rec("TYNLCDisp", 1, [.. first, .. I(0), 0, .. version < 2100 ? Array.Empty<byte>() : [.. I(0), 0], .. last]);
                var settings = layouts.ReadRecord(bytes, version);
                var loadCase = new Value { Kind = RecordLayouts.Kind.Record, Items = [new Value { Kind = RecordLayouts.Kind.List, Name = "NonlinearDisp", Rows = 1, Columns = 1, Items = [settings] }] };
                Check(SdbEdits.CaseBlock(loadCase, "NonlinearDisp") is { } block && block.Bytes.AsSpan().SequenceEqual(last), $"{version}: the case's settings are not found");
                Check(SdbEdits.CaseBlock(loadCase, "Monitor") is { } monitor && monitor.Bytes.AsSpan().SequenceEqual(first), $"{version}: the monitored joint is not found");
                Check(SdbEdits.RemovedObjects(loadCase) is null == version < 2100, $"{version}: the objects the case takes away");
            }
        });

        yield return ("sdb design: the steel preferences say that the model has steel overwrites, whatever the code", () =>
        {
            // SAP2000 left out every steel overwrite of a file that says it has none (AISC 360-16, 2026-12-31).
            Value Root(byte mark, int overwrites) => new() { Kind = RecordLayouts.Kind.Record, Items = [
                new Value { Kind = RecordLayouts.Kind.Record, Name = "SteelPreferences", Items = [new Value { Kind = RecordLayouts.Kind.Raw, Bytes = [.. new byte[1205], mark] }] },
                new Value { Kind = RecordLayouts.Kind.Present, Items = overwrites < 0 ? null : [new Value { Kind = RecordLayouts.Kind.ListNoFlag, Name = "SteelOverwrites", Items = [.. Enumerable.Range(0, overwrites).Select(_ => new Value())] }] }] };
            foreach (var (mark, overwrites, wanted) in new (byte, int, byte)[] { (0, 2, 1), (1, 2, 1), (1, -1, 0), (0, -1, 0) })
            {
                var root = Root(mark, overwrites);
                SdbEdits.MarkSteelOverwrites(root);
                Check(root.Field("SteelPreferences")!.Items![0].Bytes[^1] == wanted, $"{overwrites} overwrites, marked {mark}");
            }
        });

        yield return ("older versions: only the versions a real file proves are proven, and only those a save proves are written", () =>
        {
            ProgramFile Of(string program, string first, string second) => new() { Program = program, Version = first, Version2 = second, Data = [] };
            foreach (var format in new[] { "19.14", "20.01", "21.20", "23.01", "23.05" })
                Check(SafeVersions.Proven(Of("ETABS", format, "2x")) && SafeVersions.NotWritten(Of("ETABS", format, "2x")) is null, $"ETABS {format} was written before"); // ETABS itself
            Check(SafeVersions.NotWritten(Of("SAP2000", "26.3.0", "26.22")) is null, "SAP2000 26.3 was written before");
            // SAP2000's older ones are written in their own records since 2027-01-02, and each such save says SAP2000 has not opened one yet (SdbEdits).
            foreach (var (first, second) in new[] { ("24.2.0", "24.04"), ("21.0.0", "21.0") })
                Check(SafeVersions.NotWritten(Of("SAP2000", first, second)) is null, $"SAP2000 {first} is written in its own version");
            // ETABS's older ones too, each in its own records (Ahmed 2027-01-02: "save to the version it is"). A version there is no file of is still refused.
            Check(SafeVersions.Proven(Of("ETABS", "22.06", "22.4.0")) && SafeVersions.NotWritten(Of("ETABS", "22.06", "22.4.0")) is null, "ETABS 22.4 is written in its own version"); // ETABS itself
            foreach (var (program, first, second) in new[] { ("ETABS", "22.10", "22.9.0"), ("SAP2000", "25.2.0", "25.12") }) // ETABS itself
                Check(!SafeVersions.Proven(Of(program, first, second)) && SafeVersions.NotWritten(Of(program, first, second)) is { } why && why.Contains(program + " 2", StringComparison.Ordinal), $"{program} {first} {second}");
            Check(SafeVersions.Proven(Of("SAP2000", "24.1.0", "24.03")), "SAP2000 24.1 has files of its own since 2026-12-31");
            Check(!SafeVersions.Proven(Of("SAP2000", "25.2.0", "25.12")) && SafeVersions.NotProvenSaid(Of("SAP2000", "25.2.0", "25.12")).Contains("no file of this version", StringComparison.Ordinal), "SAP2000 25.2 is said to be proven");
        });

        yield return ("older versions: SAP2000's sixteen units are each read as their own", () =>
        {
            // The program's own list of units (eUnits): the files of versions 20 to 26 have eight of them, 2026-12-30.
            var units = SdbModel.Units;
            Check(units.Count == 16 && units.Values.Distinct().Count() == 16, string.Join("; ", units.Values));
            Check(units[6] == "KN, m, C" && units[4] == "Kip, ft, F" && units[12] == "Tonf, m, C", string.Join("; ", units.Values));
        });

        yield return ("older versions: SAP2000's design preferences of 20 to 25.1 are the newest ones with whole pieces missing, and each value is found at its own place", () =>
        {
            // The lengths SAP2000's own files have, by format (2027-01-02).
            var lengths = new (string Record, int Newest, (int Format, int Length)[] Files)[]
            {
                ("SteelPreferences", 1206, [(9, 1202), (8, 1198), (7, 1166), (6, 1166), (5, 1158), (4, 1142)]),
                ("ConcretePreferences", 1093, [(16, 1065), (15, 1061), (13, 1041), (12, 1013), (11, 1009), (10, 981), (7, 917)]),
                ("AluminumPreferences", 461, [(4, 449), (3, 441), (2, 325)]),
                ("ColdFormedPreferences", 481, [(3, 477), (2, 401), (1, 285)]),
            };
            foreach (var (record, newest, files) in lengths)
                foreach (var (format, length) in files)
                {
                    var gaps = SdbOlderDesign.Missing(record, format, length, newest) ?? throw new Exception($"{record} format {format} is not {length} bytes");
                    var own = Enumerable.Range(0, length).Select(i => (byte)(i % 251 + 1)).ToArray();
                    var wide = SdbOlderDesign.Widened(own, gaps);
                    Check(wide.Length == newest, $"{record} {format}: {wide.Length}");
                    for (var at = 0; at < newest; at++)
                        Check(SdbOlderDesign.OwnPlace(at, gaps) is var place && (place < 0 ? wide[at] == 0 : wide[at] == own[place]), $"{record} {format}, byte {at}");
                }
            Check(SdbOlderDesign.Missing("ConcretePreferences", 9, 965, 1093) is null, "SAP2000 21.0's concrete list has pieces no file has shown: it is named, not guessed");
        });

        if (Environment.GetEnvironmentVariable("CPM_OLD_VERSIONS") is not { Length: > 0 } folder) yield break;
        // What ETABS 23.2's own text of these files has (older-values, 2027-01-02), which ours left out or had wrong.
        foreach (var (start, words) in new[]
            {
                ("12-AISC", new[] { "SHAPE \"Steel Tube\" D 24 B 6", "ADDLLIVELOAD 0.076388", "STUDPOSITION \"WEAK\"" }),
                ("13-CSA", ["ADDLDEADLOAD 0.00019152", "FLOORWIDTH 24000", "%MINPCC 39", "COVERTOP 15", "INITCONCRAT 0.8"]),
                ("17-SCI", ["COMPOSITE \"FORCECOMPOSITE\"", "STUDSTRENGTH 57200"]),
                ("24-EC", ["CODE \"EN 1993-1-1:2005/A1:2014\"", "GAMMAM205 1.25", "COUNTRY \"CEN_DEFAULT\""]),
            })
            if (Directory.EnumerateFiles(folder, start + "*.EDB").Order(StringComparer.Ordinal).FirstOrDefault() is { } older)
                yield return ($"older values: {Path.GetFileName(older)} gives the words of ETABS's own text", () =>
                {
                    var text = System.Text.RegularExpressions.Regex.Replace(CsiProMax.E2k.E2kWriter.Write(EdbModel.Read(ProgramFile.Read(older)), null, []), " +", " ");
                    Check(words.All(w => text.Contains(w, StringComparison.Ordinal)), string.Join(", ", words.Where(w => !text.Contains(w, StringComparison.Ordinal))));
                });
        // A frame's design overwrite written into the file of its own version, and the design preferences and every other overwrite as they were.
        foreach (var path in Directory.EnumerateFiles(folder, "*.sdb").Order(StringComparer.Ordinal))
            yield return ($"older versions: {Path.GetFileName(path)}, a frame's design overwrite is written in the file's own version and read back", () =>
            {
                static Dictionary<string, string> Design(ProgramFile f) => CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(f).Text)
                    .Where(t => t.Key.StartsWith("OVERWRITES - ", StringComparison.Ordinal) || t.Key.StartsWith("PREFERENCES - ", StringComparison.Ordinal))
                    .SelectMany(t => t.Value.SelectMany((r, i) => r.Select(c => ($"{t.Key}|{(t.Key[0] == 'O' ? r.GetValueOrDefault("Frame") : i.ToString())}|{c.Key}", c.Value)))).GroupBy(x => x.Item1).ToDictionary(g => g.Key, g => g.Last().Value);
                var file = ProgramFile.Read(path);
                var before = Design(file);
                foreach (var kind in new[] { "STEEL", "CONCRETE", "ALUMINUM", "COLD FORMED" })
                {
                    var factor = before.Keys.FirstOrDefault(k => k.StartsWith($"OVERWRITES - {kind} DESIGN", StringComparison.Ordinal) && k.Split('|')[2] is "RLLF" or "LLRF");
                    if (factor is null) continue;
                    var model = ProgramModel.Open(path);
                    var edits = new SdbEdits(model);
                    edits.ClearResults();
                    edits.SetFrameOverwrites(SapDesign.Kinds.First(k => k.Kind.Equals(kind, StringComparison.OrdinalIgnoreCase)).Kind, factor.Split('|')[1], new Dictionary<string, string> { [factor.Split('|')[2]] = "0.625" });
                    var after = Design(ProgramFile.Read(model.Write()));
                    var wrong = before.Keys.Union(after.Keys).Where(k => k == factor ? after.GetValueOrDefault(k) != "0.625" : before.GetValueOrDefault(k) != after.GetValueOrDefault(k)).ToList();
                    Check(wrong.Count == 0, string.Join("; ", wrong.Take(5).Select(k => $"{k}: {before.GetValueOrDefault(k)} | {after.GetValueOrDefault(k)}")));
                }
            });
        foreach (var path in Directory.EnumerateFiles(folder).Where(ProgramModelOpen.Takes).Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(path);
            yield return ($"older versions: {name} is read whole, opens in the Engine and is not changed", () =>
            {
                var before = File.ReadAllBytes(path);
                var file = ProgramFile.Read(before);
                var stopped = RecordCoverage.Check(file, RecordLayouts.Shipped(file.Program)).FirstOrDefault(r => !r.Same);
                Check(stopped is null, $"section {stopped?.Section}: {stopped?.Stopped ?? "not written back to the same bytes"}");
                Check(SafeVersions.Proven(file), "its version is not in the list of those with a file");
                var opened = ProgramModelOpen.ReadItself(path) ?? throw new Exception("not opened: " + Why(path));
                // A model of one cable has its joints in SAP2000's own table only.
                Check(opened.Model.Points.Count > 0 || file.Program.StartsWith("SAP2000", StringComparison.Ordinal) && SdbModel.S2k(file).Text.Contains("\"JOINT COORDINATES\"", StringComparison.Ordinal), "no joints");
                Check(opened.Model.ProgramVersion.Split('.')[0] == SafeVersions.Name(file).Split('.')[0] || opened.Model.ProgramVersion == file.Version.Trim(), opened.Model.ProgramVersion);
                Check((SafeVersions.NotWritten(file) is not null) == opened.Notes[0].Contains("only read", StringComparison.Ordinal), opened.Notes[0]);
                Check(File.ReadAllBytes(path).AsSpan().SequenceEqual(before), "the file was changed");
            });
        }

        // Ahmed 2026-12-30: "fix that please before publishing the e2k one losing the load". A file with no loaded floor gets a set on its
        // first floor here, in a copy, where the layout has it.
        foreach (var path in Directory.EnumerateFiles(folder, "*.EDB").Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(path);
            var file = ProgramFile.Read(path);
            if (RecordCoverage.FormatVersion(file) is not (1914 or 1916 or 2001)) continue;
            yield return ($"older versions: {name}, a floor's uniform load set stands in the .e2k saved from the Engine", () =>
            {
                var model = ProgramModel.Open(file);
                var (own, floors) = Loaded(model);
                // Known without the layout: CSI's composite example has ULoadSet1 on its floor F1 (its ETABS 22.5 save shows it too).
                if (model.Section(6).Items![1].Items is { } sets && sets.Any(x => x.Field("Name")?.Text == "ULoadSet1")) Check(own == 1, $"CSI's composite example has one loaded floor, {own} read");
                if (floors.Count == 0 || own == 0 && SafeVersions.NotWritten(file) is not null) return; // nothing to keep, and none can be put on in a version only read
                var copy = path;
                if (own == 0)
                {
                    var edits = new EdbEdits(model);
                    edits.AddUniformLoadSet("CPM-SET", [(model.Section(6).All("LoadPattern").First().Field("Name")!.Text!, 0.002)]);
                    floors[0].Field("LoadSet")!.Number = model.Section(6).Items![1].Items!.Count;
                    own = 1;
                    copy = Path.Combine(Directory.CreateTempSubdirectory("cpm-older-").FullName, name);
                    model.Write(copy);
                }
                var opened = ProgramModelOpen.ReadItself(copy) ?? throw new Exception("not opened: " + Why(copy));
                var text = CsiProMax.E2k.E2kWriter.Write(opened.Model, "x.e2k").Split('\n');
                var given = text.Where(l => l.TrimStart().StartsWith("AREALOAD ", StringComparison.Ordinal) && l.Contains("\"UNIFLOADSET\"", StringComparison.Ordinal)).ToList();
                Check(given.Count == own, $"{own} floors have a load set, {given.Count} in the .e2k");
                Check(given.All(l => text.Any(t => CsiProMax.E2k.E2kText.Tokenize(t) is [var word, var set, _, _, _, _] && word == "SHELLUNIFORMLOADSET" && set == CsiProMax.E2k.E2kText.Tokenize(l)[^1])), "a floor's set has no loads in the .e2k: " + given[0]);
                Console.WriteLine($"      {name}: {own} floors with a load set{(copy == path ? "" : " (put on in a copy)")}");
            });
        }

        static (int With, List<Value> Floors) Loaded(ProgramModel model)
        {
            var floors = model.Section(4).All("Shell").ToList();
            return (floors.Count(s => s.Field("LoadSet") is { } first && s.Items!.GetRange(s.Items.IndexOf(first), 4).Any(b => b.Number != 0)), floors);
        }
        // The proof of the versions with no file: each of these files read as if there were none of its version either. All that opens
        // must give the very model its own version gives. The oldest and the newest version have a neighbour on one side only.
        foreach (var path in Directory.EnumerateFiles(folder).Where(ProgramModelOpen.Takes).Order(StringComparer.Ordinal))
            yield return ($"older versions, hidden: {Path.GetFileName(path)} is read the same by the versions beside its own", () =>
            {
                static string Text(ProgramFile f) => string.Join("\n", (f.Program.StartsWith("SAP2000", StringComparison.Ordinal) ? SdbModel.S2k(f).Text : CsiProMax.E2k.E2kWriter.Write(EdbModel.Read(f)).ToString()!)
                    .Split('\n').Where(l => !l.StartsWith("$ File", StringComparison.Ordinal) && !l.StartsWith("File ", StringComparison.Ordinal)));
                var hidden = ProgramFile.Read(path);
                SafeVersions.SettleWithoutOwn(hidden);
                // ETABS 20.0 and SAP2000 20 are the oldest, SAFE 23.1 the newest; SAP2000 21.0 keeps its materials as no other version does.
                if (RecordCoverage.Check(hidden, RecordLayouts.For(hidden)).Any(r => !r.Same))
                    Check(SafeVersions.Name(hidden) is var v && (v.StartsWith("20.0", StringComparison.Ordinal) || hidden.Program.StartsWith("SAFE", StringComparison.Ordinal) && v.StartsWith("23.1", StringComparison.Ordinal) || hidden.Program.StartsWith("SAP2000", StringComparison.Ordinal) && (v.StartsWith("20.", StringComparison.Ordinal) || v.StartsWith("21.0", StringComparison.Ordinal))), $"{hidden.Program} {v} is not read by its neighbours");
                else
                    Check(Text(hidden) == Text(ProgramFile.Read(path)), $"read as {SafeVersions.Nearest(hidden)} and {hidden.ReadAlsoAs} it gives another model");
            });

        static string Why(string path)
        {
            try { ProgramModelOpen.Open(path); return ""; } catch (Exception ex) { return ex.Message; }
        }
    }
}
