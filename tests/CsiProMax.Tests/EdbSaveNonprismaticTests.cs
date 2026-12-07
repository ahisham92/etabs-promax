using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// The every-button test on Ahmed's run copy (2026-12-06): a new nonprismatic section (CPM-NP, two segments of CPM-W and
/// CPM-PIPE, as define_frame_shape keeps it in its table rows) saved straight into the .EDB, its records as ETABS 23.2
/// saved them in V02 of the big test, and an absolute one (CPM-NP2) as in V02b. Needs the big-test folder (CPM_BIG_TEST),
/// which is not in the public repo.
/// </summary>
static class EdbSaveNonprismaticTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    /// <summary>A record's values in order, GUIDs left out.</summary>
    static List<string> Flat(Value v)
    {
        var o = new List<string>();
        void Walk(Value x, string path)
        {
            if (x.Name == "Guid") return;
            if (x.Class is not null) path += "/" + x.Class + "@" + x.Format;
            if (x.Items is not null) { o.Add(path + " #" + x.Items.Count); for (var i = 0; i < x.Items.Count; i++) Walk(x.Items[i], path + "/" + (x.Items[i].Name ?? i.ToString())); }
            else o.Add(path + " = " + x.Number + " " + Convert.ToHexString(x.Bytes));
        }
        Walk(v, "");
        return o;
    }

    static Value SectionRecord(ProgramModel m, string name) =>
        m.Section(2).Field("FrameSections")!.Items!.Single(s => s.Field("Name")?.Text == name);

    /// <summary>A section's segments, the sections named, the rest of each record as it is.</summary>
    static List<string> Segments(ProgramModel m, string name)
    {
        var sections = m.Section(2).Field("FrameSections")!.Items!.Select(s => s.Field("Name")!.Text).ToList();
        var own = sections.IndexOf(name) + 1;
        return (m.Section(2).Field("NonprismaticSegments")!.Items ?? []).Where(g => g.Field("Section")!.Number == own)
            .Select(g => $"{sections[(int)g.Field("Start")!.Number - 1]} {sections[(int)g.Field("End")!.Number - 1]} {g.Field("Length")!.Double} {g.Field("LengthType")!.Number} {g.Field("EI33")!.Number} {g.Field("EI22")!.Number}").ToList();
    }

    public static IEnumerable<(string, Action)> All()
    {
        var folder = Environment.GetEnvironmentVariable("CPM_BIG_TEST");
        if (string.IsNullOrEmpty(folder)) yield break;
        var copy = Path.Combine(folder, "models", "run-copy.EDB");
        var saves = Path.Combine(folder, "etabs-saves", "run-copy");

        // The steel and the two sections as the Engine's tools make them (pipe wall said T, as ETABS's .e2k says it), then
        // the nonprismatic sections by their table rows, as define_frame_shape keeps them (FrameTableShapes.Set).
        StructuralModel Engine()
        {
            var m = EdbSave.Open(copy);
            var lines = m.Materials.Single(x => x.Name == "A992Fy50").Lines.Select(l => l.ToList()).ToList();
            m.Materials.Add(new Material { Name = "CPM-S355", Lines = lines });
            m.FrameSections.Add(new FrameSection { Name = "CPM-W", Lines = [["MATERIAL", "\"CPM-S355\"", "SHAPE", "\"Steel I/Wide Flange\"", "D", "0.5", "B", "0.2", "TF", "0.016", "TW", "0.01"]] });
            m.FrameSections.Add(new FrameSection { Name = "CPM-PIPE", Lines = [["MATERIAL", "\"CPM-S355\"", "SHAPE", "\"Steel Pipe\"", "D", "0.3", "T", "0.01"]] });
            FrameTableShapes.Set(m, "CPM-NP", null, "Nonprismatic", null, new Dictionary<string, string>(),
            [
                new Dictionary<string, string> { ["StartSect"] = "CPM-W", ["EndSect"] = "CPM-W", ["LengthType"] = "Proportional", ["Length"] = "1", ["EI33Var"] = "Parabolic", ["EI22Var"] = "Linear" },
                new Dictionary<string, string> { ["StartSect"] = "CPM-W", ["EndSect"] = "CPM-PIPE", ["LengthType"] = "Proportional", ["Length"] = "1", ["EI33Var"] = "Linear", ["EI22Var"] = "Linear" },
            ]);
            return m;
        }

        yield return ("edb save nonprismatic: CPM-NP of two segments written as ETABS's V02, read back and saved again with nothing to change", () =>
        {
            var model = Engine();
            var output = Path.Combine(Path.GetTempPath(), "cpm-nonprismatic.EDB");
            var r = EdbSave.Save(copy, model, output);
            Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
            try
            {
                var back = EdbSave.Open(output);
                var etabs = EdbSave.Open(Path.Combine(saves, "V02-nonprismatic.EDB"));
                static List<string> Np(StructuralModel m) => m.Passthrough.Where(s => s.Heading == "NONPRISMATIC SECTIONS").SelectMany(s => s.Lines)
                    .Select(l => System.Text.RegularExpressions.Regex.Replace(l.Trim(), @"\s+", " ")).ToList();
                Check(Np(back).SequenceEqual(Np(etabs)) && Np(back).Count == 2, "segments: " + string.Join(" / ", Np(back)) + " | ETABS: " + string.Join(" / ", Np(etabs)));
                Check(back.FrameSections.Single(f => f.Name == "CPM-NP").Lines.Select(l => string.Join(" ", l)).SequenceEqual(["SHAPE \"Nonprismatic\""]), "CPM-NP's line");
                // The records themselves, GUIDs aside: the section as V02's CPM-NP, the segments naming the same sections.
                var (ours, theirs) = (ProgramModel.Open(output), ProgramModel.Open(Path.Combine(saves, "V02-nonprismatic.EDB")));
                var (a, b) = (Flat(SectionRecord(ours, "CPM-NP")), Flat(SectionRecord(theirs, "CPM-NP")));
                Check(a.SequenceEqual(b), "CPM-NP's record differs from V02's: " + string.Join(" | ", a.Except(b).Take(5)) + " vs " + string.Join(" | ", b.Except(a).Take(5)));
                Check(Segments(ours, "CPM-NP").SequenceEqual(Segments(theirs, "CPM-NP")), "segments: " + string.Join(" / ", Segments(ours, "CPM-NP")) + " | V02: " + string.Join(" / ", Segments(theirs, "CPM-NP")));
                // The Engine then holds the file's model (OfflineEtabs takes the read-back): a second save changes nothing.
                var again = Path.Combine(Path.GetTempPath(), "cpm-nonprismatic-2.EDB");
                var r2 = EdbSave.Save(output, back, again);
                Check(r2.Edits.Count == 0 && r2.Refused.Count == 0, "second save: " + string.Join(" | ", r2.Edits.Concat(r2.Refused)));
                if (File.Exists(again)) File.Delete(again);
            }
            finally { File.Delete(output); }
        });

        yield return ("edb save nonprismatic: an absolute segment, cubic and parabolic (CPM-NP2), as ETABS's V02b", () =>
        {
            var model = Engine();
            FrameTableShapes.Set(model, "CPM-NP2", null, "Nonprismatic", null, new Dictionary<string, string>(),
                [new Dictionary<string, string> { ["StartSect"] = "CPM-PIPE", ["EndSect"] = "CPM-W", ["LengthType"] = "Absolute", ["Length"] = "2.5", ["EI33Var"] = "Cubic", ["EI22Var"] = "Parabolic" }]);
            var output = Path.Combine(Path.GetTempPath(), "cpm-nonprismatic2.EDB");
            var r = EdbSave.Save(copy, model, output);
            Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
            try
            {
                var (ours, theirs) = (ProgramModel.Open(output), ProgramModel.Open(Path.Combine(saves, "V02b-nonprismatic2.EDB")));
                Check(Segments(ours, "CPM-NP2").SequenceEqual(Segments(theirs, "CPM-NP2")), "segments: " + string.Join(" / ", Segments(ours, "CPM-NP2")) + " | V02b: " + string.Join(" / ", Segments(theirs, "CPM-NP2")));
                // V02b's CPM-NP2 is red (255) where the Engine gave no colour; otherwise the same record.
                var (a, b) = (Flat(SectionRecord(ours, "CPM-NP2")), Flat(SectionRecord(theirs, "CPM-NP2")));
                var differ = a.Except(b).Concat(b.Except(a)).ToList();
                Check(differ.Count == 2 && differ.All(d => d.StartsWith("/FrameSection@19/Color ", StringComparison.Ordinal)), "CPM-NP2 differs from V02b's: " + string.Join(" | ", differ.Take(6)));
                var back = EdbSave.Open(output);
                Check(back.Passthrough.SelectMany(s => s.Lines).Any(l => System.Text.RegularExpressions.Regex.Replace(l.Trim(), @"\s+", " ")
                    == "NONPRISMATICSECTION \"CPM-NP2\" STARTSEC \"CPM-PIPE\" ENDSEC \"CPM-W\" FLENGTH 2.5 VARI3 \"CUBIC\" VARI2 \"PARABOLIC\""), "CPM-NP2's line");
            }
            finally { File.Delete(output); }
        });

        yield return ("edb save nonprismatic: a colour the file's text has no word for is refused by name", () =>
        {
            var model = Engine();
            model.FrameSections.Single(f => f.Name == "CPM-NP").Tables!["Nonprismatic"].ForEach(r => r["Color"] = "Red");
            var r = EdbSave.Save(copy, model, Path.Combine(Path.GetTempPath(), "cpm-nonprismatic-red.EDB"));
            Check(!r.Written && r.Refused.Any(x => x.Contains("CPM-NP", StringComparison.Ordinal)), "refused: " + string.Join(" | ", r.Refused));
        });
    }
}
