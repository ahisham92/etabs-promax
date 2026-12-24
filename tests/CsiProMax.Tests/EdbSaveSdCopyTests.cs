using System.Text;
using System.Text.RegularExpressions;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Frame Sections' Copy to SD Section (frame_section_to_sd, convert false) saved straight into the .EDB, as ETABS 23.2
/// saved the same button on Ahmed's run copy in the big test of 2026-12-06 (request V, every-button test): V03 copied
/// CPM-ANGLE to FSec1, V03b then CPM-W to FSec2 and CPM-PIPE to FSec3 in one save. ETABS's copy is the source's frame
/// record with its name, shape (13) and place in the section designer list (field 57) changed, and a section designer
/// entry of the one shape. Needs the big-test folder (CPM_BIG_TEST), which is not in the public repo.
/// </summary>
static class EdbSaveSdCopyTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        var folder = Environment.GetEnvironmentVariable("CPM_BIG_TEST");
        if (string.IsNullOrEmpty(folder)) yield break;
        var saves = Path.Combine(folder, "etabs-saves", "run-copy");

        yield return ("edb save sd copy: Copy to SD Section on CPM-ANGLE, CPM-W and CPM-PIPE gives FSec1-FSec3 as ETABS 23.2 saved them (V03, V03b)", () =>
        {
            // V02b is the save the button was pressed on; its nonprismatic sections are not read yet, so V01 (the same
            // three steel sections, before them) stands in until they are.
            var start = Path.Combine(saves, "V02b-nonprismatic2.EDB");
            try { ProgramModel.Open(start); } catch (InvalidDataException) { start = Path.Combine(saves, "V01-steel-angle.EDB"); }
            var model = EdbSave.Open(start);
            foreach (var (source, copy) in new[] { ("CPM-ANGLE", "FSec1"), ("CPM-W", "FSec2"), ("CPM-PIPE", "FSec3") })
                Check(FrameTableShapes.ToSd(model, source, false).Name == copy, $"Copy to SD Section on {source} is not named {copy}, as ETABS names it");
            var output = Path.Combine(Path.GetTempPath(), "cpm-sd-copy.EDB");
            var r = EdbSave.Save(start, model, output);
            Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
            try
            {
                // Read back: the next save finds nothing changed.
                var back = EdbSave.Open(output);
                var again = EdbSave.Save(output, back, output + ".again.EDB");
                File.Delete(output + ".again.EDB");
                Check(again.Edits.Count == 0 && again.Refused.Count == 0, "the save read back is not what it was: " + string.Join(" | ", again.Edits.Concat(again.Refused)));

                // The .e2k lines ETABS exported for V03b: FRAMESECTION ... SHAPE "SD Section" and the SDSECTION lines.
                string Norm(string l) => Regex.Replace(l.Trim(), @"\s+", " ");
                var etabs = File.ReadAllLines(Path.Combine(saves, "V03b-sd-copy-w-pipe.e2k")).Select(Norm)
                    .Where(l => l.StartsWith("SDSECTION ", StringComparison.Ordinal) || Regex.IsMatch(l, "^FRAMESECTION \"FSec[123]\"")).ToList();
                var ours = E2kWriter.Write(back).Split('\n').Select(Norm)
                    .Where(l => l.StartsWith("SDSECTION ", StringComparison.Ordinal) || Regex.IsMatch(l, "^FRAMESECTION \"FSec[123]\"")).ToList();
                Check(etabs.Count == 9 && etabs.Order().SequenceEqual(ours.Order()), "the lines read back are not ETABS's:\n" + string.Join("\n", ours) + "\nETABS:\n" + string.Join("\n", etabs));

                var written = ProgramModel.Open(output);
                var sections = written.Section(2).Field("FrameSections")!.Items!;
                var sd = written.Section(2).Field("SDSections")!.Items!;
                Check(sd.Count == 3, $"{sd.Count} section designer entries, not 3");
                var theirs = File.ReadAllBytes(Path.Combine(saves, "V03b-sd-copy-w-pipe.EDB"));
                var theirData = ProgramFile.Read(theirs).Data;
                foreach (var (source, copy, place) in new[] { ("CPM-ANGLE", "FSec1", 1), ("CPM-W", "FSec2", 2), ("CPM-PIPE", "FSec3", 3) })
                {
                    var a = sections.Single(s => s.Field("Name")!.Text == source);
                    var b = sections.Single(s => s.Field("Name")!.Text == copy);
                    // The copy is the source's record but its name, shape, place in the list and GUIDs (V03's FSec1 against
                    // CPM-ANGLE, V03b's FSec2 and FSec3 against CPM-W and CPM-PIPE differ in those three fields alone).
                    var diffs = Differences(a, b).Where(d => !d.EndsWith("GUID", StringComparison.Ordinal)).ToList();
                    Check(diffs.SequenceEqual(["0", "8", "57"]), $"{copy} differs from {source} in more than its name, shape and place: {string.Join(", ", diffs)}");
                    Check(b.Items![8].Number == 13 && b.Items[57].Number == place && sd[place - 1].Field("Name")!.Text == copy, $"{copy}: shape {b.Items[8].Number}, place {b.Items[57].Number}");
                    // Its section designer entry is the bytes of V03b's, but the fibre hinge box's half width of the I:
                    // ETABS's 0.10000000149011613 is one unit in the last place above the single-precision 0.1 written here.
                    var entry = Bytes(sd[place - 1]);
                    var mask = new bool[entry.Length];
                    if (copy == "FSec2") foreach (var at in Find(entry, BitConverter.GetBytes((double)(float)0.1)).Concat(Find(entry, BitConverter.GetBytes(-(double)(float)0.1)))) for (var k = 0; k < 8; k++) mask[at + k] = true;
                    Check(Find(theirData, entry, mask).Any(), $"{copy}'s section designer entry is not in ETABS's V03b");
                    // The angle's source was saved again with a concrete record before V03 (V01 had none), so only the I's and
                    // the pipe's frame records are also found whole in V03b (GUIDs aside).
                    if (start.EndsWith("V02b-nonprismatic2.EDB", StringComparison.Ordinal) || copy != "FSec1")
                    {
                        var record = Bytes(b);
                        Check(Find(theirData, record, GuidMask(record)).Any(), $"{copy}'s frame record is not in ETABS's V03b");
                    }
                }
            }
            finally { File.Delete(output); }
        });

        yield return ("edb save sd copy: a copy of a concrete rectangle is written and read back as drawn (refused until the drawn shapes were built, PR 1118)", () =>
        {
            var start = Path.Combine(saves, "V01-steel-angle.EDB");
            var model = EdbSave.Open(start);
            var concrete = model.FrameSections.First(f => f.Shape == "Concrete Rectangular");
            var copy = FrameTableShapes.ToSd(model, concrete.Name, false);
            Check(copy.Name == "FSec1", "named FSec1");
            var output = Path.Combine(Path.GetTempPath(), "cpm-sd-concrete.EDB");
            var r = EdbSave.Save(start, model, output);
            Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
            var back = EdbSave.Open(output).FrameSections.FirstOrDefault(f => f.Name == "FSec1");
            File.Delete(output);
            Check(back is not null && back.Shape == copy.Shape, $"read back as {back?.Shape ?? "nothing"}, the copy is {copy.Shape}");
            Check(back!.Material == copy.Material, $"material {back.Material}, not {copy.Material}");
        });
    }

    static byte[] Bytes(Value v)
    {
        using var s = new MemoryStream();
        RecordReader.Write(v, s);
        return s.ToArray();
    }

    // The bytes of each GUID text in a record, which the program and the Engine each make new.
    static bool[] GuidMask(byte[] bytes)
    {
        var mask = new bool[bytes.Length];
        foreach (Match m in Regex.Matches(Encoding.Latin1.GetString(bytes), "[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}"))
            for (var k = 0; k < m.Length; k++) mask[m.Index + k] = true;
        return mask;
    }

    static IEnumerable<int> Find(byte[] data, byte[] what, bool[]? mask = null)
    {
        for (var i = 0; i + what.Length <= data.Length; i++)
        {
            var ok = true;
            for (var k = 0; k < what.Length && ok; k++) ok = data[i + k] == what[k] || mask is not null && mask[k];
            if (ok) yield return i;
        }
    }

    // The fields (by index, or GUID for a GUID text anywhere under one) in which two records differ.
    static IEnumerable<string> Differences(Value a, Value b)
    {
        for (var i = 0; i < a.Items!.Count; i++)
        {
            var (x, y) = (Bytes(a.Items[i]), Bytes(b.Items![i]));
            if (x.SequenceEqual(y)) continue;
            var (mx, my) = (GuidMask(x), GuidMask(y));
            var guidOnly = x.Length == y.Length && Enumerable.Range(0, x.Length).All(k => x[k] == y[k] || mx[k] && my[k]);
            yield return guidOnly ? i + " GUID" : i.ToString();
        }
    }
}
