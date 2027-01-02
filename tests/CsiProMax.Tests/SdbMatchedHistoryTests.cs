using CsiProMax.ProgramFiles;

/// <summary>A time history matched to a response spectrum in SAP2000's own file. SAP2000 26.3 saved M1 (all as the form offers it)
/// and M2 (its target and reference picked, time domain, a range of its own) in pc-captures/tools-418, 2026-12-31; a file with one
/// did not open before. CPM_SAP_MATCHED = that folder; the first test needs no file.</summary>
static class SdbMatchedHistoryTests
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("sdb matched history: read with its points and choices, and its places follow a deleted function", () =>
        {
            var m = ProgramModel.Open(ProgramFile.Read(SdbEditsTests.Model()));
            foreach (var name in new[] { "Functions", "TimeVaryings", "LoadCases" }) m.Section(1).Field(name)!.Items ??= [];
            var list = m.Section(1).Field("Functions")!.Items!;
            Value Function(string name, int type, int code)
            {
                var f = SdbEditsTests.Rec("FUNCSHUNARRAY", 8);
                SdbEditsTests.Txt(f.Field("Name")!, name);
                f.Field("Type")!.Number = type; f.Items![3].Number = code;
                f.Items[^1] = SdbEditsTests.Rec("THSCALING", 3);
                return f;
            }
            Value D(double x) => new() { Kind = RecordLayouts.Kind.Double, Bytes = BitConverter.GetBytes(x) };
            var matched = Function("CPM-M", 2, 8);
            var part = matched.Items!.Find(v => v.Class == "THSCALING")!;
            void Set(string field, long n) => part.Field(field)!.Number = n;
            Set("Method", 2); Set("Target", 3); Set("Reference", 2); Set("Range", 2); Set("TargetUnits", 3); Set("ReferenceUnits", 3); Set("Recursions", 5);
            part.Field("Step")!.Bytes = BitConverter.GetBytes(0.02); part.Field("F1")!.Bytes = BitConverter.GetBytes(0.5); part.Field("F2")!.Bytes = BitConverter.GetBytes(20.0); part.Field("Factor")!.Bytes = BitConverter.GetBytes(2.0);
            Set("NHistory", 3); part.Field("History")!.Items = [D(0.1), D(-0.3), D(0.2)];
            list.Clear();
            list.AddRange([Function("CPM-U", 2, 1), Function("CPM-REC", 2, 1), Function("CPM-RS", 1, 1), matched]);
            try { new SdbEdits(m).DeleteFunction("CPM-REC", _ => false); throw new Exception("deleting the reference was not refused"); }
            catch (InvalidDataException x) when (x.Message.Contains("CPM-M")) { }
            new SdbEdits(m).DeleteFunction("CPM-U", _ => false);
            Check(part.Field("Target")!.Number == 2 && part.Field("Reference")!.Number == 1, "the places after the deleted one are one lower");
            new SdbEdits(m).ChangeFunction("CPM-M", 2, [], [], null, true);
            var now = matched.Items!.Find(v => v.Class == "THSCALING")!;
            Check(matched.Items![3].Number == 1 && now.Field("History")!.Items is null or { Count: 0 }, "made a user function, it keeps no matched points");
        });
        yield return ("s2k matched history: a user time history with the same points in the text file, said so, because SAP2000's text leaves a matched one out (MATCH1, 2027-01-02)", () =>
        {
            var m = new CsiProMax.Model.StructuralModel { DefinitionTables = new(StringComparer.OrdinalIgnoreCase) };
            Dictionary<string, string> R(params string[] x) => x.Chunk(2).ToDictionary(c => c[0], c => c[1]);
            m.DefinitionTables["Function - Time History - Matched to Response Spectrum"] = [
                R("Name", "My match", "Time", "0", "Value", "-0.0256", "TargetRS", "Program Default", "RSAccUnits", "g Units", "RefAccTH", "Program Default", "RefTHAccUnits", "g Units", "SpecMatchMethod", "Frequency Domain", "FreqRangeOption", "User Defined", "FreqF1", "0.5", "FreqF2", "10", "nRecur", "5", "RecurFact", "2"),
                R("Name", "My match", "Time", "0.02", "Value", "0.0186"), R("Name", "My match", "Time", "0.04", "Value", "0")];
            var path = Path.Combine(Path.GetTempPath(), "cpm-matched-" + Guid.NewGuid().ToString("N") + ".s2k");
            try
            {
                var written = CsiProMax.S2k.S2kWriter.WriteFile(m, path);
                var tables = CsiProMax.CsiTables.CsiTableText.Parse(written.Text);
                Check(!tables.Keys.Any(k => k.Contains("MATCHED", StringComparison.OrdinalIgnoreCase)), "no matched table in the text");
                var rows = tables.Single(t => t.Key.Equals("FUNCTION - TIME HISTORY - USER", StringComparison.OrdinalIgnoreCase)).Value.Where(r => r["Name"] == "My match").ToList();
                Check(rows.Count == 3 && rows.All(r => r.Count == 3) && rows[1]["Time"] == "0.02" && rows[0]["Value"] == "-0.0256", "its three points: " + rows.Count);
                Check(written.Notes.Any(n => n.Contains("My match") && n.Contains(".sdb")), "said so");
            }
            finally { File.Delete(path); }
        });
        if (Environment.GetEnvironmentVariable("CPM_SAP_MATCHED") is not { Length: > 0 } folder) yield break;
        yield return ("sdb matched history: SAP2000's own M1 and M2 read as their forms showed them, and are written back byte for byte (CPM_SAP_MATCHED)", () =>
        {
            var path = Path.Combine(folder, "L418-M2.sdb");
            var file = ProgramFile.Read(path);
            var again = ProgramFile.Read(ProgramModel.Open(file).Write());
            Check(file.Data.AsSpan().SequenceEqual(again.Data), "the file is not written back as it was");
            var functions = Rows(path);
            string Of(string name, string column) => functions.First(r => r.GetValueOrDefault("Name") == name).GetValueOrDefault(column) ?? "";
            Check(functions.Count(r => r.GetValueOrDefault("Name") == "M1") == 1501 && Of("M1", "TargetRS") == "Program Default" && Of("M1", "SpecMatchMethod") == "Frequency Domain" && Of("M1", "FreqRangeOption") == "Program Determined", "M1");
            Check(functions.Count(r => r.GetValueOrDefault("Name") == "M2") == 201 && Of("M2", "TargetRS") == "L418 RS" && Of("M2", "RefAccTH") == "L418 REC" && Of("M2", "SpecMatchMethod") == "Time Domain" && Of("M2", "FreqF2") == "20", "M2");
        });
        yield return ("sdb matched history: M2 written into SAP2000's file without it is SAP2000's record but for the drawn spectra (CPM_SAP_MATCHED)", () => Written(folder));
    }

    /// <summary>M2's rows put into SAP2000's file without it: the function's record is SAP2000's own but for the spectra it draws.</summary>
    static void Written(string folder)
    {
        var rows = Rows(Path.Combine(folder, "L418-M2.sdb")).Where(r => r["Name"] == "M2").ToList();
        static double N(string v) => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture);
        var m = ProgramModel.Open(ProgramFile.Read(Path.Combine(folder, "L418-sap.sdb")));
        new SdbEdits(m).SetMatchedHistory("M2", rows[0], [.. rows.Select(r => N(r["Time"]))], [.. rows.Select(r => N(r["Value"]))], false);
        var path = Path.Combine(Path.GetTempPath(), "cpm-matched-" + Guid.NewGuid().ToString("N") + ".sdb");
        try
        {
            File.WriteAllBytes(path, m.Write());
            var again = Rows(path).Where(r => r["Name"] == "M2").ToList();
            Check(again.Count == rows.Count && again.Zip(rows).All(p => p.First.Count == p.Second.Count && p.First.All(kv => p.Second[kv.Key] == kv.Value)), "M2 written reads as SAP2000's M2");
        }
        finally { File.Delete(path); }
        static Value M2(ProgramModel x) => x.Section(1).Field("Functions")!.Items!.First(f => f.Field("Name")!.Text == "M2");
        static byte[] Bytes(Value v) { using var ms = new MemoryStream(); RecordReader.Write(v, ms); return ms.ToArray(); }
        Value mine = M2(m), sap = M2(ProgramModel.Open(ProgramFile.Read(Path.Combine(folder, "L418-M2.sdb"))));
        // 7 and 8 are the values a building code's form last offered (NBCC 1995, IBC 2003), which no history uses.
        for (var i = 0; i < sap.Items!.Count - 1; i++) if (i is not (7 or 8)) Check(Bytes(mine.Items![i]).AsSpan().SequenceEqual(Bytes(sap.Items[i])), $"field {i} of the function's record");
        foreach (var field in new[] { "Method", "Target", "Reference", "Step", "NHistory", "History", "Range", "F1", "F2", "TargetUnits", "ReferenceUnits", "Recursions", "Factor" })
            Check(Bytes(mine.Items![^1].Field(field)!).AsSpan().SequenceEqual(Bytes(sap.Items[^1].Field(field)!)), field);
    }

    /// <summary>The rows of the matched histories, as the reader gives them in SAP2000's table text.</summary>
    static List<Dictionary<string, string>> Rows(string path) =>
        [.. CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(path)).Text).Where(t => t.Key.Contains("MATCHED", StringComparison.OrdinalIgnoreCase)).SelectMany(t => t.Value).Select(r => new Dictionary<string, string>(r, StringComparer.OrdinalIgnoreCase))];
}
