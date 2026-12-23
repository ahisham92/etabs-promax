using CsiProMax.E2k;
using CsiProMax.ProgramFiles;

/// <summary>Area springs and line springs on ETABS's own file (every-option rerun 2026-12-16: assign_shell_data spring
/// and assign_frame_data spring refused): the writer's records against ETABS 23.2 Ultimate's own saves of the same change
/// through its API on VD02-spandrel (FINALSAVES FS16 CPM-AS1 on F1@Story2, FS20 CPM-LS9 U3 1000 on B1@Story2), the
/// reader's text of those saves, and a save through the Engine's lines read back. The saves are on the project's share
/// only, so these run where it is mounted.</summary>
static class EdbFSpringTests
{
    const string Saves = "/mnt/project-files/pc-captures/tonight/results/FINALSAVES";
    const string Base = "/mnt/project-files/pc-captures/tonight/verify/demcbl/VD02-spandrel.EDB";

    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static string Save(string n) => Path.Combine(Saves, n, n + ".EDB");

    static List<(string Path, string Text)> Fields(Value v, string path = "")
    {
        var list = new List<(string, string)>();
        if (v.Items is null) { list.Add((path, v.Kind is RecordLayouts.Kind.Double or RecordLayouts.Kind.Text or RecordLayouts.Kind.Raw ? Convert.ToHexString(v.Bytes) : v.Number.ToString())); return list; }
        list.Add((path + "#", v.Items.Count.ToString()));
        for (var i = 0; i < v.Items.Count; i++) list.AddRange(Fields(v.Items[i], path + "/" + (v.Items[i].Name ?? i.ToString())));
        return list;
    }

    /// <summary>Two records field by field: only the GUID and the colour may differ (the API's -1, the writer's new colour).</summary>
    static void SameRecord(Value mine, Value theirs, string what, string? skip = null)
    {
        bool Kept((string Path, string Text) f) => f.Path is not ("/Guid" or "/Color") && f.Path != skip;
        var a = Fields(mine).Where(Kept).ToList();
        var b = Fields(theirs).Where(Kept).ToList();
        var differ = a.Zip(b).Where(p => p.First != p.Second).Select(p => $"{p.First.Path}: {p.First.Text} | {p.Second.Text}").ToList();
        Check(a.Count == b.Count && differ.Count == 0, $"{what}: {a.Count} and {b.Count} fields; " + string.Join("; ", differ.Take(8)));
    }

    static Value Prop(ProgramModel m, string list) => m.Section(2).Field(list)!.Items![^1];

    public static IEnumerable<(string, Action)> All()
    {
        // Runs everywhere (CI too): ETABS's shipped layouts read a line spring with U1, U2, U3 and R1 in fields 8 to 11, as
        // FS20's CPM-LS9 holds U3 1000 in field 10 and EdbEdits.AddLineSpring writes them.
        yield return ("edb layouts: ETABS's line spring format 3 holds U1 U2 U3 R1 in fields 8 to 11 (FS20)", () =>
        {
            var fields = RecordLayouts.Shipped("ETABS").Of("LineSpringProperty", 3) ?? throw new Exception("no ETABS layout of LineSpringProperty 3"); // ETABS itself
            Check(fields.Count == 22, $"{fields.Count} fields");
            Check(fields[8].Name == "U1" && fields[9].Name == "U2" && fields[10].Name == "U3" && fields[11].Name == "R1", "U1 to R1 elsewhere");
        });
        if (!File.Exists(Base) || !File.Exists(Save("FS20"))) yield break;
        yield return ("edb springs: an area spring on a floor is written as ETABS 23.2 saved CPM-AS1 on F1@Story2 (FS16)", () =>
        {
            var model = ProgramModel.Open(Base);
            var e = new EdbEdits(model);
            e.AddAreaSpring("CPM-AS1", 0.001, 0.002, 0.02);
            e.SetAreaSpring("1", "CPM-AS1");
            var theirs = ProgramModel.Open(Save("FS16"));
            // Field 11 is 1 in the area springs the writer learnt before (AddAreaSpring) and 0 in the API's FS16 (its
            // SetAreaSpringProp with spring option 1); the writer keeps its own until a form save says which.
            SameRecord(Prop(model, "AreaSprings"), Prop(theirs, "AreaSprings"), "the spring", "/11");
            SameRecord(model.Section(4).Items![2].Items![0], theirs.Section(4).Items![2].Items![0], "the area");
        });
        yield return ("edb springs: a line spring on a beam is written as ETABS 23.2 saved CPM-LS9 on B1@Story2 (FS20)", () =>
        {
            var model = ProgramModel.Open(Base);
            var e = new EdbEdits(model);
            e.AddLineSpring("CPM-LS9", 0, 0, 1000, 0);
            e.SetLineSpring("31", "CPM-LS9");
            var theirs = ProgramModel.Open(Save("FS20"));
            SameRecord(Prop(model, "Unknown8"), Prop(theirs, "Unknown8"), "the spring");
            var frames = model.Section(4).Items![1].Items!;
            var theirFrames = theirs.Section(4).Items![1].Items!;
            for (var i = 0; i < frames.Count; i++) SameRecord(frames[i], theirFrames[i], "frame " + frames[i].Field("Name")!.Text);
            // A spring that is not there is refused, and taking it off writes 0.
            try { e.SetLineSpring("31", "CPM-NONE"); throw new Exception("a missing spring was not refused"); } catch (InvalidDataException) { }
            e.SetLineSpring("31", null);
            Check(frames[30].Items![25].Number == 0, "the spring not taken off");
        });
        yield return ("edb model: the text of FS16 and FS20 says SPRINGPROP on F1 and B1 at Story2", () =>
        {
            static string[] Lines(string n) => E2kWriter.Write(EdbSave.Open(Save(n))).Split('\n').Select(l => string.Join(" ", l.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries))).ToArray();
            var fs16 = Lines("FS16");
            Check(fs16.Any(l => l.StartsWith("AREAASSIGN \"F1\" \"Story2\"") && l.Contains("SPRINGPROP \"CPM-AS1\"")), "FS16: " + string.Join(" / ", fs16.Where(l => l.Contains("\"F1\""))));
            var fs20 = Lines("FS20");
            Check(fs20.Any(l => l == "LINESPRING \"CPM-LS9\" U3 1000"), "FS20's spring");
            Check(fs20.Any(l => l.StartsWith("LINEASSIGN \"B1\" \"Story2\"") && l.Contains("SPRINGPROP \"CPM-LS9\"")), "FS20: " + string.Join(" / ", fs20.Where(l => l.Contains("\"B1\""))));
            Check(!fs20.Any(l => l.StartsWith("LINEASSIGN \"B1\" \"Story1\"") && l.Contains("SPRINGPROP")), "a spring on B1 at Story1");
            Check(!Lines("FS20").Concat(fs16).Any(l => l.StartsWith("AREAASSIGN") && l.Contains("\"F1\"") && l.Contains("CPM-LS9")), "a line spring on an area");
        });
        yield return ("edb save: an area spring and a line spring as the Engine's form writes them are written and read back (VD02)", () =>
        {
            var text = E2kWriter.Write(EdbSave.Open(Base));
            var lines = text.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
            var at = lines.FindIndex(l => l.StartsWith("$ PIER/SPANDREL NAMES", StringComparison.Ordinal));
            lines.InsertRange(at, [
                "$ LINE SPRING PROPERTIES",
                "   LINESPRING  \"CPM-LS9\"  STIFFNESSOPTION  \"USERDEFINED\"  U3  1000",
                "",
                "$ AREA SPRING PROPERTIES",
                "   AREASPRING  \"CPM-AS9\"  STIFFNESSOPTION  \"USERDEFINED\"  U1  0  U2  0  U3  0.02",
                "",
            ]);
            for (var i = 0; i < lines.Count; i++)
            {
                if (lines[i].TrimStart().StartsWith("LINEASSIGN  \"B1\"  \"Story2\"", StringComparison.Ordinal)) lines[i] += "  SPRINGPROP  \"CPM-LS9\"";
                if (lines[i].TrimStart().StartsWith("AREAASSIGN  \"F1\"  \"Story2\"", StringComparison.Ordinal)) lines[i] += "  SPRINGPROP  \"CPM-AS9\"";
            }
            var target = E2kReader.Read(string.Join("\r\n", lines));
            var output = Path.Combine(Path.GetTempPath(), "cpm-fspring-" + Guid.NewGuid().ToString("N")[..8] + ".EDB");
            try
            {
                var r = EdbSave.Save(Base, target, output);
                Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                var back = E2kWriter.Write(EdbSave.Open(output)).Split('\n').Select(l => string.Join(" ", l.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries))).ToArray();
                Check(back.Any(l => l == "LINESPRING \"CPM-LS9\" U3 1000"), "the line spring");
                Check(back.Any(l => l.StartsWith("LINEASSIGN \"B1\" \"Story2\"") && l.Contains("SPRINGPROP \"CPM-LS9\"")), "B1's spring");
                Check(back.Any(l => l.StartsWith("AREAASSIGN \"F1\" \"Story2\"") && l.Contains("SPRINGPROP \"CPM-AS9\"")), "F1's spring");
            }
            finally { File.Delete(output); }
        });
    }
}
