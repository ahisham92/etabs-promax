using CsiProMax.ProgramFiles;

/// <summary>
/// Saving an ETABS model file for an older ETABS (Ahmed 2026-12-04: a model from ETABS 23 saved in the format of the
/// version the engineer chose, and whatever that version cannot hold named, never dropped quietly). The model is the
/// one EdbEditsTests builds from the layouts (ETABS 23.2, file version 23.05).
/// </summary>
static class OlderVersionTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static ProgramModel Open(byte[] bytes) => ProgramModel.Open(ProgramFile.Read(bytes));

    /// <summary>A version that writes every class of the test model in the same format as 23.2.</summary>
    static OlderVersion.Target Same(ProgramModel m, string fileVersion, string programVersion) =>
        OlderVersion.Parse("ETABS", OlderVersion.FormatsLine(m).Replace("23.05 23.2.0:", fileVersion + " " + programVersion + ":"))[0];

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("Older version: the shipped versions are read from ETABS's own files, newest first, and found by major and minor", () =>
        {
            var known = OlderVersion.Known("ETABS");
            Check(known.Count >= 2 && known[0].Version > known[^1].Version, "newest first: " + string.Join(", ", known.Select(k => k.FileVersion)));
            Check(OlderVersion.For("ETABS", new Version(22, 7, 0))?.FileVersion == "23.01", "ETABS 22.7 writes file version 23.01");
            Check(OlderVersion.For("ETABS", new Version(19, 1))?.FileVersion == "19.04", "ETABS 19.1 writes 19.04");
            Check(OlderVersion.For("ETABS", new Version(21, 0)) is null, "no ETABS 21 file read yet");
            Check(known.All(k => k.Formats.ContainsKey("Joint")), "every version lists joints");
        });

        yield return ("Older version: a class the older version writes in another format, or has not shown, is named and nothing is written", () =>
        {
            var m = Open(EdbEditsTests.Model());
            var line = OlderVersion.FormatsLine(m).Replace("23.05 23.2.0:", "23.04 23.1.0:").Replace(" Frame@17", " Frame@16").Replace(" Shell@30", "");
            var target = OlderVersion.Parse("ETABS", line)[0];
            var blockers = OlderVersion.Check(m, target);
            Check(blockers.Any(b => b.What == "Frame format 17" && b.Why.Contains("writes format 16")), "frames named: " + string.Join("; ", blockers));
            Check(blockers.Any(b => b.What == "Shell format 30" && b.Why.Contains("has shown this kind of record")), "shells named: " + string.Join("; ", blockers));
            Check(blockers.Any(b => b.What == "section 8" && b.Why.Contains("lays it out differently")), "section 8, which 23.05 lays out with more fields: " + string.Join("; ", blockers));
            Check(blockers.Count == 3, "only those three: " + string.Join("; ", blockers));
            try { OlderVersion.Write(m, target); throw new Exception("written"); }
            catch (InvalidDataException ex) { Check(ex.Message.Contains("Frame format 17") && ex.Message.Contains("Shell format 30"), ex.Message); }
        });

        yield return ("Older version: a model whose every record the older version writes the same is saved with that version's header and reads back whole", () =>
        {
            // The shipped layouts give section 8 more fields from 23.05; here they are taken as from 23.04, so that a
            // 23.04 version writes everything the same.
            using var stream = typeof(RecordLayouts).Assembly.GetManifestResourceStream("layouts-etabs.txt")!;
            var text = new StreamReader(stream).ReadToEnd();
            var layouts = RecordLayouts.Parse(string.Join("\n", text.Split('\n').Select(l => l.StartsWith("Section@8:") ? l.Replace("V2305", "V2304") : l)));
            var m = ProgramModel.Open(ProgramFile.Read(EdbEditsTests.Model()), layouts);
            var target = Same(m, "23.04", "23.1.0");
            Check(OlderVersion.Check(m, target).Count == 0, "nothing blocks it: " + string.Join("; ", OlderVersion.Check(m, target)));
            var file = ProgramFile.Read(OlderVersion.Write(m, target));
            Check(file.Version == "23.04" && file.Version2 == "23.1.0", "the older header: " + file.Version + " " + file.Version2);
            var records = m.Data(out var starts);
            Check(file.Data.AsSpan((int)starts![0]).SequenceEqual(records.AsSpan((int)starts[0])), "the same records after the header");
        });

        yield return ("Older version: a newer version or another program is refused, and the same version needs nothing", () =>
        {
            var m = Open(EdbEditsTests.Model());
            Check(OlderVersion.Check(m, Same(m, "24.01", "24.0.0")).Any(b => b.Why.Contains("newer")), "newer refused");
            Check(OlderVersion.Check(m, Same(m, "23.05", "23.2.0")).Count == 0, "the same version");
            var sap = OlderVersion.Parse("SAP2000", OlderVersion.FormatsLine(m).Replace("23.05 23.2.0:", "23.04 23.1.0:"))[0];
            Check(OlderVersion.Check(m, sap).Any(b => b.Why.Contains("not SAP2000")), "another program refused");
        });
    }
}
