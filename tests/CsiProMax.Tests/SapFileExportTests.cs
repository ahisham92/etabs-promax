using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using CsiProMax.S2k;

/// <summary>
/// The SAP2000 files the Engine writes from File > Export and Options > Database, against SAP2000 26.3's own of 2026-12-23
/// (SAPSAVES26/SAS1): the SASSI House file, the XML of table and field keys, the documentation for Word. The .SDB and its
/// files are Ahmed's and stay out of the repository: CPM_SAP_SAVES26 is their folder.
/// </summary>
static class SapFileExportTests
{
    const string Small = """
        TABLE:  "PROGRAM CONTROL"
           ProgramName=SAP2000   Version=26.3.0   CurrUnits="KN, m, C"

        TABLE:  "MATERIAL PROPERTIES 01 - GENERAL"
           Material=C40   Type=Concrete   SymType=Isotropic   TempDepend=No

        TABLE:  "MATERIAL PROPERTIES 02 - BASIC MECHANICAL PROPERTIES"
           Material=C40   UnitWeight=25   UnitMass=2.549   E1=30000000   G12=12500000   U12=0.2   A1=0.00001

        TABLE:  "FRAME SECTION PROPERTIES 01 - GENERAL"
           SectionName=B40x60   Material=C40   Shape=Rectangular   t3=0.6   t2=0.4   Area=0.24   TorsConst=0.0075125   I33=0.0072   I22=0.0032   AS2=0.2   AS3=0.2   AMod=1   A2Mod=1   A3Mod=1   JMod=1   I2Mod=1   I3Mod=1   MMod=1   WMod=1

        TABLE:  "JOINT COORDINATES"
           Joint=1   CoordSys=GLOBAL   CoordType=Cartesian   XorR=0   Y=0   Z=3   SpecialJt=No
           Joint=2   CoordSys=GLOBAL   CoordType=Cartesian   XorR=6   Y=0   Z=3   SpecialJt=No

        TABLE:  "CONNECTIVITY - FRAME"
           Frame=1   JointI=1   JointJ=2   IsCurved=No

        TABLE:  "FRAME SECTION ASSIGNMENTS"
           Frame=1   AutoSelect=N.A.   AnalSect=B40x60   MatProp=Default

        TABLE:  "FRAME AUTO MESH ASSIGNMENTS"
           Frame=1   AutoMesh=No   AtJoints=Yes   AtFrames=No   NumSegments=0   MaxLength=0   MaxDegrees=0

        END TABLE DATA
        """;

    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("sap2000 files: a number is written as in SAP2000's SASSI House file", () =>
        {
            foreach (var (v, said) in new[] { (0d, "0."), (6, "6."), (1.2192, "1.2192"), (23.563121616, "23.5631"), (24855578.06005177, "24855578."), (199947978.8, "1.999E+08"), (0.0032, "3.200E-03") })
                if (SassiHouse.Number(v) != said) throw new Exception($"{v} is written {SassiHouse.Number(v)}, not {said}");
        });

        yield return ("sap2000 files: SASSI's file says which springs, masses, releases and modifiers of the model it is without", () =>
        {
            var plain = SassiHouse.Write(S2kReader.Read(Small).Model);
            if (plain.Notes.Any(n => n.Contains("NOT IN THE FILE", StringComparison.Ordinal))) throw new Exception(string.Join("\n", plain.Notes));
            var frame = System.Text.RegularExpressions.Regex.Match(Small, @"Frame=(\S+)").Groups[1].Value;
            var joint = System.Text.RegularExpressions.Regex.Match(Small, @"Joint=(\S+)").Groups[1].Value;
            var made = SassiHouse.Write(S2kReader.Read(Small.Replace("END TABLE DATA", "", StringComparison.Ordinal).TrimEnd() + $"""


                TABLE:  "JOINT SPRING ASSIGNMENTS 1 - UNCOUPLED"
                   Joint={joint}   CoordSys=Local   U1=0   U2=0   U3=5000   R1=0   R2=0   R3=0

                TABLE:  "FRAME PROPERTY MODIFIERS"
                   Frame={frame}   AMod=1   AS2Mod=1   AS3Mod=1   JMod=1   I22Mod=1   I33Mod=0.35   MassMod=1   WeightMod=1

                TABLE:  "FRAME RELEASE ASSIGNMENTS 1 - GENERAL"
                   Frame={frame}   PI=No   V2I=No   V3I=No   TI=No   M2I=No   M3I=Yes   PJ=No   V2J=No   V3J=No   TJ=No   M2J=No   M3J=No   PartialFix=No

                END TABLE DATA
                """).Model);
            var said = made.Notes.FirstOrDefault(n => n.StartsWith("NOT IN THE FILE", StringComparison.Ordinal)) ?? "";
            foreach (var word in new[] { "joint springs (1)", "frame property modifiers (1)", "frame releases (1)" })
                if (!said.Contains(word, StringComparison.Ordinal)) throw new Exception($"no \"{word}\" in: {string.Join("\n", made.Notes)}");
        });
        yield return ("sap2000 files: the view knows which way a partly held joint is held, a joint spring's directions and what stands on springs (gap 102, 2027-01-02)", () =>
        {
            var m = S2kReader.Read(Small.Replace("END TABLE DATA", """
                TABLE:  "JOINT RESTRAINT ASSIGNMENTS"
                   Joint=1   U1=No   U2=Yes   U3=No   R1=No   R2=No   R3=No

                TABLE:  "JOINT SPRING ASSIGNMENTS 1 - UNCOUPLED"
                   Joint=2   CoordSys=Local   U1=0   U2=0   U3=5000   R1=200   R2=0   R3=0

                TABLE:  "FRAME SPRING ASSIGNMENTS"
                   Frame=1   Type=Simple   Stiffness=20000   SimpleType="Tension and Compression"   Dir1Type="Object Axes"   Dir=2

                END TABLE DATA
                """)).Model;
            var drawn = Pack.Build(new OfflineEtabs(m), [], [], [], null, null, withTables: false).Content["model"]!;
            var held = drawn["supports"]?.ToJsonString() ?? "no supports"; var words = drawn["display"] ?? new System.Text.Json.Nodes.JsonObject();
            Check(words["sprung"] is not null && words["onSprings"] is not null, "display: " + words.ToJsonString());
            Check(held.Contains("\"other\",null,\"010000\"", StringComparison.Ordinal), held);
            Check(words["sprung"]!.ToJsonString().Contains("\"001100\"", StringComparison.Ordinal) && words["onSprings"]!.ToJsonString() == "[\"f|1\"]", words.ToJsonString());
        });
        yield return ("sap2000 files: SASSI needs frames that are not meshed, and says SAP2000's own words when they are", () =>
        {
            var made = SassiHouse.Write(S2kReader.Read(Small).Model);
            if (made.Nodes != 4 || made.Beams != 1 || made.Shells != 0) throw new Exception($"{made.Nodes} nodes, {made.Beams} beams, {made.Shells} shells");
            var lines = made.Text.Split("\r\n");
            // The last joint is node 1, and the beam's own held node is its length above its start.
            foreach (var line in new[] { "    1    0    0    0    0    0    0        6.        0.        3.    0", "    4    1    1    1    1    1    1        0.        0.        9.    0" })
                if (!lines.Contains(line)) throw new Exception($"no line \"{line}\" in:\n{made.Text}");
            // Meshed at joints with none between its ends it stays one piece, as SAP2000 wrote (12-0, 2026-12-31); cut in two it is refused.
            if (SassiHouse.Write(S2kReader.Read(Small.Replace("AutoMesh=No", "AutoMesh=Yes")).Model).Text != made.Text) throw new Exception("a frame meshed at joints with none on it is written otherwise");
            try { SassiHouse.Write(S2kReader.Read(Small.Replace("AutoMesh=No   AtJoints=Yes   AtFrames=No   NumSegments=0", "AutoMesh=Yes   AtJoints=Yes   AtFrames=No   NumSegments=2")).Model); }
            catch (InvalidDataException x) when (x.Message == SassiHouse.AutoMesh) { return; }
            throw new Exception("a meshed frame was written");
        });

        yield return ("sap2000 files: SASSI has the solids as element type 1, and names what it leaves out; an area of five corners is refused in SAP2000's words", () =>
        {
            var text = SapFilesWindowsTests.Small.Replace("END TABLE DATA", """
                TABLE:  "FRAME AUTO MESH ASSIGNMENTS"
                   Frame=1   AutoMesh=No   AtJoints=Yes   AtFrames=No   NumSegments=0   MaxLength=0   MaxDegrees=0
                   Frame=2   AutoMesh=No   AtJoints=Yes   AtFrames=No   NumSegments=0   MaxLength=0   MaxDegrees=0

                TABLE:  "CONNECTIVITY - CABLE"
                   Cable=1   JointI=5   JointJ=8

                END TABLE DATA
                """);
            string? why = null; try { SassiHouse.Write(S2kReader.Read(text).Model); } catch (InvalidDataException x) { why = x.Message; }
            Check(why == SassiHouse.AutoMesh, $"five corners: {why}");
            var made = SassiHouse.Write(S2kReader.Read(text.Replace("NumJoints=5", "NumJoints=4").Replace("   Joint5=3", "")).Model);
            var lines = made.Text.Split("\r\n");
            // The lowest level first and its last joint first (12-0 House.txt, 2026-12-31): joint 1 is node 6, joint 8 node 7. Round the bottom face, then round the top one, and material 1.
            Check(made.Solids == 1 && lines.Contains("    1    6    5    3    4   10    9    7    8    2    1    1    0"), made.Text);
            Check(made.Shells == 1 && lines.Contains("    3    1    2   -1") && made.Beams == 2, $"{made.Shells} shells, {made.Beams} beams");
            Check(made.Notes[0].StartsWith("NOT IN THE FILE: 1 cable.", StringComparison.Ordinal), made.Notes[0]);
        });

        yield return ("sap2000 files: the table keys are SAP2000 26.3's own list first, each with its version and fields", () =>
        {
            var all = SapTableKeys.All;
            var dof = all.FirstOrDefault(t => t.Name == "Active Degrees of Freedom") ?? throw new Exception("no Active Degrees of Freedom");
            if (string.Join(" ", dof.Fields.Select(f => f.Key)) != "UX UY UZ RX RY RZ") throw new Exception(string.Join(" ", dof.Fields.Select(f => f.Key)));
            if (all.GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } twice) throw new Exception($"{twice.Key} is listed twice");
            if (all.FirstOrDefault(t => t.Fields.Count == 0) is { } bare) throw new Exception($"{bare.Name} has no fields");
        });

        var folder = Environment.GetEnvironmentVariable("CPM_SAP_SAVES26") ?? "";
        if (!File.Exists(Path.Combine(folder, "SAS1.sdb"))) yield break;
        // An area that no design ever touched has no design record: its last 14 bytes stood in that record's layout, so SAS1 did not open.
        yield return ("sap2000 files: SAS1, whose area was never designed, opens, and writes back byte for byte (CPM_SAP_SAVES26)", () =>
        {
            var file = ProgramFile.Read(Path.Combine(folder, "SAS1.sdb"));
            var root = ProgramModel.Open(file).Section(1);
            using var ms = new MemoryStream();
            RecordReader.Write(root, ms);
            if (!ms.ToArray().AsSpan().SequenceEqual(file.Data.AsSpan(51, (int)ms.Length))) throw new Exception("not the same bytes");
        });
        if (File.Exists(Path.Combine(folder, "SAS1 House.txt"))) yield return ("sap2000 files: SAS1's SASSI House file is SAP2000's own, byte for byte (CPM_SAP_SAVES26)", () =>
        {
            var ours = SassiHouse.Write(SdbModel.Read(ProgramFile.Read(Path.Combine(folder, "SAS1.sdb")))).Text;
            if (ours != File.ReadAllText(Path.Combine(folder, "SAS1 House.txt"))) throw new Exception(ours);
        });
    }
}
