using System.Text;
using CsiProMax.Assistant.Etabs;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// ETABS 24 (Ahmed 2026-12-31: "I don't have etabs 24 but supposedly he already have its code act accordingly", and "hinges and these stuff in 24 won't
/// differ much than 23"). The lines of text are of ETABS 24.0.0's own .$et files in Yousef's Cobalt, used with his permission; nothing here ran in ETABS 24.
/// </summary>
static class Etabs24Tests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static string Plain(string text) => string.Join("\n", text.Split('\n').Select(l => string.Join(" ", E2kText.Tokenize(l))));

    static string Rewritten(params string[] lines) =>
        Plain(E2kWriter.Write(E2kReader.Read(string.Join("\r\n", (string[])["$ PROGRAM INFORMATION", "  PROGRAM  \"ETABS\"  VERSION \"24.0.0\"", "", "$ CONTROLS", "  UNITS  \"KIP\"  \"IN\"  \"F\"", "", "$ STORIES - IN SEQUENCE FROM TOP",
            "  STORY \"Story1\"  HEIGHT 3000", "  STORY \"Base\"  ELEV 0", "", .. lines, "", "$ END OF MODEL FILE"]))));

    static void Kept(string text, params string[] lines)
    {
        foreach (var l in lines) Check(text.Contains(Plain(l), StringComparison.Ordinal), "lost or changed: " + l);
    }

    static byte[] Rec(string cls, int format, byte[] body) => [1, (byte)cls.Length, .. Encoding.ASCII.GetBytes(cls), .. BitConverter.GetBytes(format), .. body];
    static ProgramFile Newer(params byte[][] records)
    {
        static byte[] Head(string t) => [16, .. Encoding.ASCII.GetBytes(t.PadRight(16))];
        byte[] data = [.. Head("ETABS"), .. Head("23.33"), .. Head("24.0.0"), .. records.SelectMany(r => r)]; // ETABS itself
        return new ProgramFile { Program = "ETABS", Version = "23.33", Version2 = "24.0.0", Sections = [51], Data = data }; // ETABS itself
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("etabs 24 text: a cover plated I's yield values and an encased circle's notional size come back", () =>
        {
            string[] sections =
            [
                "  FRAMESECTION  \"Encased round\"  MATERIAL \"Steel\"  SHAPE \"Concrete Encasement Circle\"  D 40 ENCASEMENTMATERIAL \"Concrete\"  NOTIONALAUTOFACTOR 1.1",
                "  FRAMESECTION  \"Cover top\"  MATERIAL \"Steel\"  SHAPE \"BU I Cover Plate\"",
                "  FRAMESECTION  \"Encased round\"  EMBEDDEDSECTION \"I deep\"",
                "  BUILTUPISECTION  \"Cover top\"  ISECTION \"I\"  FYTOPFLANGE 50000 FYWEB 50000 FYBOTFLANGE 50000",
                "  BUILTUPISECTION  \"Cover top\"  TOPPLATEMATERIAL \"Steel\"  TOPPLATEWIDTH 5 TOPPLATETHICK 0.25",
            ];
            Kept(Rewritten(["$ MATERIAL PROPERTIES", "  MATERIAL  \"Steel\"    TYPE \"Steel\"", "  MATERIAL  \"Concrete\"    TYPE \"Concrete\"", "", "$ FRAME SECTIONS",
                "  FRAMESECTION  \"I\"  MATERIAL \"Steel\"  SHAPE \"Steel I/Wide Flange\"  D 12 B 6 TF 0.5 TW 0.3", "  FRAMESECTION  \"I deep\"  MATERIAL \"Steel\"  SHAPE \"Steel I/Wide Flange\"  D 20 B 8 TF 0.7 TW 0.4", .. sections]), sections);
        });

        yield return ("etabs 24 text: a tendon's support points keep what each is, and a tendon moved gets them from its spans", () =>
        {
            string[] tendon =
            [
                "$ TENDON CONNECTIVITIES", "  TENDON  \"2\"  \"Story1\"  NUMPTS 0", "",
                "$ TENDON HORIZONTAL LAYOUT", "  TENDONHL  \"2\"  \"Story1\"  SEGMENTNUM 1  CURVETYPE \"Straight\"  NUMCURVEPTS 2",
                "  TENDONHL  \"2\"  \"Story1\"  SEGMENTNUM 1  POINT 1  GLOBALX 2000  GLOBALY 1150  GLOBALZ 3000", "  TENDONHL  \"2\"  \"Story1\"  SEGMENTNUM 1  POINT 2  GLOBALX 22000  GLOBALY 1150  GLOBALZ 3000", "",
                "$ TENDON SUPPORT POINTS",
            ];
            string[] supports =
            [
                "  TENDONSP  \"2\"  \"Story1\"  SUPPNUM 1  SUPPORTTYPE \"None\"  RD 0  GLOBALX 2000  GLOBALY 1150  GLOBALZ 2984",
                "  TENDONSP  \"2\"  \"Story1\"  SUPPNUM 2  SUPPORTTYPE \"Column\"  RD 0.21  GLOBALX 6200  GLOBALY 1150  GLOBALZ 2983",
                "  TENDONSP  \"2\"  \"Story1\"  SUPPNUM 3  SUPPORTTYPE \"User\"  RD 0.58  GLOBALX 13600  GLOBALY 1150  GLOBALZ 2981",
                "  TENDONSP  \"2\"  \"Story1\"  SUPPNUM 4  SUPPORTTYPE \"None\"  RD 1  GLOBALX 22000  GLOBALY 1150  GLOBALZ 2979",
            ];
            string[] profile =
            [
                "", "$ TENDON VERTICAL PROFILE", "  TENDONVP  \"2\"  \"Story1\"  SPANNUM 1  SPANLABEL \"Left Cantilever\"  SPANTYPE \"Linear\"  L 4200  A 0.101  B 0.111  ZL -41  ZR -42",
                "  TENDONVP  \"2\"  \"Story1\"  SPANNUM 2  SPANLABEL \"Span 1\"  SPANTYPE \"Parabola\"  L 7400  A 0.102  B 0.112  C 0.451  ZL -43  ZC -141  ZR -44",
                "  TENDONVP  \"2\"  \"Story1\"  SPANNUM 3  SPANLABEL \"Right Cantilever\"  SPANTYPE \"Reverse Parabola\"  L 8400  A 0.103  B 0.113  C 0.552  ZL -45  ZC -142  ZR -46",
            ];
            Kept(Rewritten([.. tendon, .. supports, .. profile]), supports);
            var moved = Rewritten([.. tendon.Select(l => l.Replace("GLOBALY 1150", "GLOBALY 5150", StringComparison.Ordinal)), .. supports, .. profile]);
            Check(!moved.Contains("\"Column\"", StringComparison.Ordinal) && moved.Contains("SUPPNUM 4", StringComparison.Ordinal), "a tendon somewhere else kept the old column");
        });

        yield return ("etabs 24 text: a performance check's options 24 writes stay for 24 and go for 23", () =>
        {
            const string line = "  PERFORMANCECHECKNEW  \"PC 3\"  GROUP \"All\"  DEMANDCOMBOMETHOD \"Mean\"  INCLUDEFRAMEHINGES \"No\"  INCLUDEPIERSPANDRELFORCES \"No\"  INCLUDELINKS \"No\"";
            Check(EdbPerformanceChecks.ForEtabs(line, "24.0.0") is var now && now.Contains("INCLUDEPIERSPANDRELFORCES") && !now.Contains("INCLUDELINKS"), now);
            Check(EdbPerformanceChecks.ForEtabs(line, "23.2.0") is var was && was.Contains("INCLUDEFRAMEHINGES") && !was.Contains("INCLUDEPIERSPANDRELFORCES"), was);
        });

        yield return ("etabs 24 file: a record whose number is newer and its bytes the same is read, the file is not changed, and one that does not fit is refused", () =>
        {
            var layouts = RecordLayouts.Parse("Section@1: o:Frame\nFrame@16: i:A\nFrame@17: i:A d:B");
            byte[] body = [.. BitConverter.GetBytes(5), .. BitConverter.GetBytes(1.5)];
            var file = Newer(Rec("Frame", 18, body));
            SafeVersions.Settle(file, 2333, [2302, 2305], of: layouts);
            Check(file.ReadAs == 2305 && file.Layouts is not null, $"read as {file.ReadAs}");
            var frame = ProgramModel.ReadOnly(file, file.Layouts!).Section(1).Items![0];
            Check(frame.Format == 17 && frame.FileFormat == 18 && frame.Field("B")!.Double == 1.5, "the record is not read as the newest known");
            using (var to = new MemoryStream()) { RecordReader.Write(frame, to); Check(to.ToArray().AsSpan().SequenceEqual(file.Data.AsSpan(51)), "its own number is not written back"); }
            Check(SafeVersions.NotWritten(file) is not null && SafeVersions.NotProvenSaid(file).Contains("no file of this version", StringComparison.Ordinal), "it is not said to be not proven and only read");
            var other = Newer(Rec("Frame", 18, [.. body, 0, 0, 0, 0]));
            SafeVersions.Settle(other, 2333, [2302, 2305], of: layouts);
            Check(other.Layouts is null && RecordCoverage.Check(other, layouts).Any(r => !r.Same), "a longer record was said to fit");
        });

        yield return ("etabs 24 tables: members turned round are turned back, the repeated live case goes, and an import with no log failed", () =>
        {
            foreach (var version in new[] { "24.0.0", "23.2.0" })
            {
                var api = new CpmFakes.Etabs24Model(version);
                using var link = new ComEtabs(CsiProgram.Etabs, () => api);
                CsiProMax.Assistant.Tools.LiveBridge.PutTables(link, new() { ["Load Pattern Definitions"] = "Name,Type\nLive,Live\n" });
                var newer = version == "24.0.0";
                Check(api.Ends["B1"] == (newer ? ("9", "2") : ("2", "9")) && api.Ends["B2"] == ("1", "2"), $"{version}: {api.Ends["B1"]}, {api.Ends["B2"]}");
                Check(api.CaseNames.Contains("Pattern Live - Auto1") == !newer && api.CaseNames.Contains("Pattern Live - Auto"), $"{version}: {string.Join(", ", api.CaseNames)}");
                api.Log = "";
                var said = "";
                try { CsiProMax.Assistant.Tools.LiveBridge.PutTables(link, new() { ["Load Pattern Definitions"] = "Name,Type\nLive,Live\n" }); } catch (EtabsException ex) { said = ex.Message; }
                Check(said.Contains("stopped without a log", StringComparison.Ordinal) == newer, $"{version}: {said}");
            }
            HashSet<string> before = ["Pattern Live - Auto", "Dead"];
            Check(Etabs24Tables.Repeated("Pattern Live - Auto2", before) && !Etabs24Tables.Repeated("Dead1", before) && !Etabs24Tables.Repeated("Wind - Auto1", before), "another case is taken for a repeat");
        });

        yield return ("etabs 24 text export: a text cut before its last line is not used", () =>
            Check(CsiProMax.Assistant.Tools.MeshedDelta.WholeText("$ LOG\r\n  END\r\n$ END OF MODEL FILE\r\n") && !CsiProMax.Assistant.Tools.MeshedDelta.WholeText("$ FRAME SECTIONS\r\n  FRAMESEC"), "the end is not looked for"));

        yield return ("etabs 24 start: the window goes on .NET 10 only where the API file asks for it or there is no .NET 8", () =>
        {
            var root = Directory.CreateTempSubdirectory("cpm").FullName;
            var needs = CsiProMaxPlugin.Launcher.ApiNeeds;
            try
            {
                var folder = Directory.CreateDirectory(Path.Combine(root, "CSI ProMax")).FullName;
                File.WriteAllText(Path.Combine(folder, "CsiProMax.dll"), "");
                string Dotnet(string name, params string[] desktops)
                {
                    foreach (var d in desktops) Directory.CreateDirectory(Path.Combine(root, name, "shared", "Microsoft.WindowsDesktop.App", d));
                    File.WriteAllText(Path.Combine(root, name, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"), "");
                    return Path.Combine(root, name);
                }
                var (both, ten, eight) = (Dotnet("both", "8.0.29", "10.0.1"), Dotnet("ten", "10.0.1"), Dotnet("eight", "8.0.29"));
                bool Newest(int api, string host, params string[] at)
                {
                    CsiProMaxPlugin.Launcher.ApiNeeds = () => api;
                    var start = CsiProMaxPlugin.Launcher.StartInfo(folder, Path.Combine(root, "x", "shared", "Microsoft.NETCore.App", host), 7, "ETABS", at); // ETABS itself
                    var rolls = start.Arguments.StartsWith("--roll-forward LatestMajor \"", StringComparison.Ordinal);
                    Check(!rolls || !start.FileName.Contains("eight", StringComparison.Ordinal), "the .NET 8 folder is asked for .NET 10");
                    return rolls;
                }
                Check(!Newest(0, "10.0.1", both), "an API file any .NET loads: .NET 8 as before");
                Check(!Newest(8, "8.0.29", both), "ETABS 23: .NET 8 as before");
                Check(Newest(10, "10.0.1", both) && Newest(10, "10.0.1", eight, ten), "an API file made for .NET 10");
                Check(Newest(0, "10.0.1", ten), "no .NET 8 on the PC");
                Check(!Newest(10, "10.0.1", eight), "no .NET 10 Desktop Runtime: .NET 8, which says what is missing");
            }
            finally { CsiProMaxPlugin.Launcher.ApiNeeds = needs; Directory.Delete(root, true); }
        });

        yield return ("etabs 24 start: an API file says which .NET it is made for", () =>
        {
            Check(EtabsApi.NeedsDotNet(typeof(EtabsApi).Assembly.Location) == 8, "this window's own file is .NET 8's");
            Check(EtabsApi.NeedsDotNet(typeof(CsiProMaxPlugin.Launcher).Assembly.Location) == 0, "a netstandard file loads on any");
        });
    }
}

namespace CpmFakes
{
    /// <summary>An ETABS that does to a model what 24.0.0 does whenever it takes a table.</summary>
    public sealed class Etabs24Model(string version)
    {
        public Dictionary<string, (string I, string J)> Ends = new() { ["B1"] = ("9", "2"), ["B2"] = ("1", "2") };
        public List<string> CaseNames = ["Dead", "Pattern Live - Auto"];
        public string Log = "1 of 1 records imported";
        public int GetVersion(ref string Version, ref double MyVersionNumber) { Version = version; MyVersionNumber = double.Parse(version.Split('.')[0]); return 0; }
        public Tables DatabaseTables => new(this);
        public Cases LoadCases => new(this);
        public Edit EditFrame => new(this);

        public sealed class Edit(Etabs24Model m)
        {
            public int ChangeConnectivity(string Name, string Point1, string Point2) { m.Ends[Name] = (Point1, Point2); return 0; }
        }

        public sealed class Cases(Etabs24Model m)
        {
            public int GetNameList(ref int NumberNames, ref string[] MyName) { MyName = [.. m.CaseNames]; NumberNames = MyName.Length; return 0; }
            public int Delete(string Name) => m.CaseNames.Remove(Name) ? 0 : 1;
        }

        public sealed class Tables(Etabs24Model m)
        {
            public int CancelTableEditing() => 0;
            public int SetTableForEditingCSVString(string TableKey, ref int TableVersion, ref string csvString) => 0;
            int Rows(string key, ref string[] fields, ref int count, ref string[] data)
            {
                fields = ["UniqueName", "UniquePtI", "UniquePtJ"];
                data = key.StartsWith("Beam", StringComparison.Ordinal) ? [.. m.Ends.SelectMany(e => new[] { e.Key, e.Value.I, e.Value.J })] : [];
                count = data.Length / 3;
                return 0;
            }
            public int GetTableForEditingArray(string TableKey, string GroupName, ref int TableVersion, ref string[] FieldsKeysIncluded, ref int NumberRecords, ref string[] TableData) => Rows(TableKey, ref FieldsKeysIncluded, ref NumberRecords, ref TableData);
            public int GetTableForDisplayArray(string TableKey, ref string[] FieldKeyList, string GroupName, ref int TableVersion, ref string[] FieldsKeysIncluded, ref int NumberRecords, ref string[] TableData) => Rows(TableKey, ref FieldsKeysIncluded, ref NumberRecords, ref TableData);
            public int ApplyEditedTables(bool FillImportLog, ref int NumFatalErrors, ref int NumErrorMsgs, ref int NumWarnMsgs, ref int NumInfoMsgs, ref string ImportLog)
            {
                m.Ends["B1"] = ("2", "9");
                if (!m.CaseNames.Contains("Pattern Live - Auto1")) m.CaseNames.Add("Pattern Live - Auto1");
                ImportLog = m.Log;
                return 0;
            }
        }
    }
}
