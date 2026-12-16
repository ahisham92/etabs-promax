using CsiProMax.ProgramFiles;

/// <summary>
/// Copy to SD Section of a concrete column rectangle to be checked (EdbEdits.CopyConcreteColumnToSdSection), against
/// ETABS 23.2's one-click copies in SWEEP of tonight's captures (2026-12-14, Ahmed's PC): SW02 copied twice to FSec1 and
/// FSec2, SW04-SW20 to FSec3-FSec11.
/// </summary>
static class EdbSdColumnCopyTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    const string Sweep = "/mnt/project-files/pc-captures/tonight/results/SWEEP/SWEEP.EDB";

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("SD column copy: SWEEP's rebar shape of FSec1 and FSec11", () =>
        {
            // SW02 350 x 300, cover 30, ties 10, bars 12, 3 along 3 and 2 along 2: RectBar1 270 x 220, spacings 258 and 104.
            var a = SdRectBars.Layout(350, 300, 30, 10, 12, 3, 2);
            Check(a.Depth == 270 && a.Width == 220 && a.Sides.SequenceEqual([0, 1, 0, 1]) && a.Spacings.SequenceEqual([258.0, 104, 258, 104]) && a.Count == 6,
                "FSec1's rebar shape, SWEEP 270 x 220, sides 0 1 0 1, spacings 258 104, 6 bars");
            // SW20 900 x 300, cover 30, ties 10, bars 12, 6 along 3 and 2 along 2.
            var b = SdRectBars.Layout(900, 300, 30, 10, 12, 6, 2);
            Check(b.Depth == 820 && b.Width == 220 && b.Sides.SequenceEqual([0, 4, 0, 4]) && b.Count == 12, "FSec11's rebar shape, SWEEP 820 x 220, sides 0 4 0 4, 12 bars");
        });
        yield return ("SD column copy: every record field of SWEEP's eleven copies (needs the capture)", () =>
        {
            if (!File.Exists(Sweep)) return;
            var pairs = new[] { ("FSec1", "SW02"), ("FSec2", "SW02"), ("FSec3", "SW04"), ("FSec4", "SW06"), ("FSec5", "SW08"), ("FSec6", "SW10"),
                ("FSec7", "SW12"), ("FSec8", "SW14"), ("FSec9", "SW16"), ("FSec10", "SW18"), ("FSec11", "SW20") };
            foreach (var (fsec, source) in pairs)
            {
                var m = ProgramModel.ReadOnly(ProgramFile.Read(Sweep));
                new EdbEdits(m).CopyConcreteColumnToSdSection("CPM-COPY", source);
                var lines = ProgramFileDiff.Dump(m, 2).ToList();
                List<string> Entry(string list, string name)
                {
                    var head = lines.First(l => l.StartsWith(list, StringComparison.Ordinal) && l.EndsWith("/Name: \"" + name + "\"", StringComparison.Ordinal) && l.Split('/').Length == 5);
                    var prefix = list + head.Split('/')[2] + "/";
                    // The place in the section designer list (field 57) is the copy's own: the saves' were made one after another.
                    return lines.Where(l => l.StartsWith(prefix, StringComparison.Ordinal)).Select(l => l[prefix.Length..].Replace("\"" + name + "\"", "\"N\""))
                        .Where(l => !l.StartsWith("FrameSection@19/57:", StringComparison.Ordinal)).ToList();
                }
                foreach (var list in new[] { "/SDSections/", "/FrameSections/" })
                {
                    var (saved, ours) = (Entry(list, fsec), Entry(list, "CPM-COPY"));
                    var off = saved.Zip(ours).FirstOrDefault(p => p.First != p.Second);
                    Check(saved.Count == ours.Count && off == default, $"{fsec} from {source} {list}: {saved.Count} against {ours.Count} lines, first off {off.First} / {off.Second}");
                }
            }
        });
        yield return ("SD column copy: a beam rectangle is not taken by the column writer", () =>
        {
            if (!File.Exists(Sweep)) return;
            var m = ProgramModel.ReadOnly(ProgramFile.Read(Sweep));
            // SW22 has beam rebar: the column writer refuses it.
            try { new EdbEdits(m).CopyConcreteColumnToSdSection("CPM-COPY", "SW22"); throw new Exception("SW22 (beam rebar) was not refused"); }
            catch (InvalidDataException e) when (e.Message.Contains("has none", StringComparison.Ordinal)) { }
        });
    }
}
