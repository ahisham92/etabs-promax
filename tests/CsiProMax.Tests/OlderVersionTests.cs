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

        yield return ("older versions: only the versions a real file proves are proven, and only those a save proves are written", () =>
        {
            ProgramFile Of(string program, string first, string second) => new() { Program = program, Version = first, Version2 = second, Data = [] };
            foreach (var format in new[] { "19.14", "20.01", "21.20", "23.01", "23.05" })
                Check(SafeVersions.Proven(Of("ETABS", format, "2x")) && SafeVersions.NotWritten(Of("ETABS", format, "2x")) is null, $"ETABS {format} was written before"); // ETABS itself
            Check(SafeVersions.NotWritten(Of("SAP2000", "26.3.0", "26.22")) is null, "SAP2000 26.3 was written before");
            foreach (var (program, first, second) in new[] { ("ETABS", "22.06", "22.4.0"), ("SAP2000", "24.2.0", "24.04"), ("SAP2000", "21.0.0", "21.0") }) // ETABS itself
                Check(SafeVersions.Proven(Of(program, first, second)) && SafeVersions.NotWritten(Of(program, first, second)) is { } why && why.Contains(program + " 2", StringComparison.Ordinal), $"{program} {first} {second}");
            Check(!SafeVersions.Proven(Of("SAP2000", "24.1.0", "24.03")) && SafeVersions.NotProvenSaid(Of("SAP2000", "24.1.0", "24.03")).Contains("no file of this version", StringComparison.Ordinal), "SAP2000 24.1 is said to be proven");
        });

        yield return ("older versions: SAP2000's sixteen units are each read as their own", () =>
        {
            // The program's own list of units (eUnits): the files of versions 20 to 26 have eight of them, 2026-12-30.
            var units = SdbModel.Units;
            Check(units.Count == 16 && units.Values.Distinct().Count() == 16, string.Join("; ", units.Values));
            Check(units[6] == "KN, m, C" && units[4] == "Kip, ft, F" && units[12] == "Tonf, m, C", string.Join("; ", units.Values));
        });

        if (Environment.GetEnvironmentVariable("CPM_OLD_VERSIONS") is not { Length: > 0 } folder) yield break;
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
                Check(opened.Model.ProgramVersion.Split('.')[0] == SafeVersions.Name(file).Split('.')[0], opened.Model.ProgramVersion);
                Check((SafeVersions.NotWritten(file) is not null) == opened.Notes[0].Contains("only read", StringComparison.Ordinal), opened.Notes[0]);
                Check(File.ReadAllBytes(path).AsSpan().SequenceEqual(before), "the file was changed");
            });
        }

        static string Why(string path)
        {
            try { ProgramModelOpen.Open(path); return ""; } catch (Exception ex) { return ex.Message; }
        }
    }
}
