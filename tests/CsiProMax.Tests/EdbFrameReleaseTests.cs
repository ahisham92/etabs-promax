using CsiProMax.E2k;
using CsiProMax.ProgramFiles;
using Kind = CsiProMax.ProgramFiles.RecordLayouts.Kind;

/// <summary>
/// Frame releases in every direction and frames as ETABS 20 to 22 keep them (Ahmed 2026-12-23). ETABS 20.2's Default file has 72
/// beams whose six label slots are 0, T at I, M2 and M3 at both ends, and ETABS 23.2 writes them as RELEASE "TI M2I M2J M3I M3J": the
/// torsion was left out as a file was read, and in a file of 20 to 22 every release, label and stiffness flag was, as its Frame
/// records have eight fewer fields after AutoOffset. The run copy (CPM_BIG_TEST) is read with its frames turned into those.
/// </summary>
static class EdbFrameReleaseTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edb frame releases: each direction in its half of the three slots, in ETABS's own words", () =>
        {
            static Value Slot(long low, long high) => new() { Kind = Kind.Double, Bytes = BitConverter.GetBytes(high << 32 | low) };
            foreach (var (slots, text) in new[]
            {
                (new[] { Slot(0, 0), Slot(0, 1), Slot(3, 3) }, "TI M2I M2J M3I M3J"), (new[] { Slot(0, 0), Slot(0, 0), Slot(3, 3) }, "PINNED"),
                (new[] { Slot(1, 2), Slot(0, 0), Slot(1, 0) }, "PI V2J M2I"),
            })
            {
                var masks = EdbEdits.ReleasesOf(slots) ?? throw new Exception(text + " not read");
                Check(EdbSave.ReleaseText(masks) == text, $"{EdbSave.ReleaseText(masks)}, not {text}");
                Check(EdbSave.ReleaseMasks(text)!.SequenceEqual(masks), text + " read back");
            }
            Check(EdbEdits.ReleasesOf([Slot(0, 0), Slot(0, 0), Slot(0, 0)]) is null && EdbEdits.ReleasesOf([Slot(9, 0), Slot(0, 0), Slot(0, 0)]) is null, "no release");
            Check(EdbSave.ReleaseMasks("M3I X") is null, "an unknown word");
        });

        // ETABS 20.2's own Default file against what ETABS 23.2 writes of it: the whole file reads (its AutoDeskModel record has eight
        // drawing lists and no connection settings), its 72 released beams and its wall's 12 in.
        const string pair = "/mnt/project-files/edb-older-versions/older-pairs/etabs20.2-Default-";
        if (File.Exists(pair + "original.EDB") && File.Exists(pair + "saved-23.2.$et"))
            yield return ("edb frame releases: ETABS 20.2's Default file opens, its frames and wall as ETABS 23.2 writes them", () =>
            {
                static HashSet<string> Of(string text) => [.. text.Split('\n').Where(l => l.TrimStart().StartsWith("LINEASSIGN ", StringComparison.Ordinal) || l.Contains("PROPTYPE  \"Wall\"")).Select(l => string.Join(" ", E2kText.Tokenize(l)))];
                ProgramModel.Open(pair + "original.EDB");
                var (ours, theirs) = (Of(EdbModel.E2k(ProgramFile.Read(pair + "original.EDB"))), Of(File.ReadAllText(pair + "saved-23.2.$et")));
                Check(theirs.Count(l => l.Contains("TI M2I M2J M3I M3J")) == 72 && theirs.SetEquals(ours), "different: " + string.Join(" | ", theirs.Except(ours).Take(3)) + " / " + string.Join(" | ", ours.Except(theirs).Take(3)));
            });

        if (Environment.GetEnvironmentVariable("CPM_BIG_TEST") is not { Length: > 0 } folder) yield break;
        var copy = Path.Combine(folder, "models", "run-copy.EDB");

        yield return ("edb frame releases: torsion and axial releases given, changed and taken away on the run copy", () =>
        {
            var output = Path.Combine(Path.GetTempPath(), "cpm-frame-releases.EDB");
            var from = copy;
            foreach (var text in new[] { "TI M2I M2J M3I M3J", "PI M3J", null })
            {
                var m = EdbSave.Open(from);
                var b = m.LineAssigns.First(a => a.Label == "B608" && a.Story == "LVL 03-TOC");
                CsiProMax.Model.PropertyDefs.Put(b.Extra, "RELEASE", text is null ? null : E2kText.Quote(text));
                var next = output + (text is null ? "0" : text.Length.ToString());
                var r = EdbSave.Save(from, m, next);
                Check(r.Written && r.Refused.Count == 0, $"{text ?? "none"}: " + string.Join(" | ", r.Refused));
                var back = EdbSave.Open(next).LineAssigns.First(a => a.Label == "B608" && a.Story == "LVL 03-TOC").Extra;
                var said = back.Select(l => E2kText.Value(l, "RELEASE")).FirstOrDefault(v => v is not null) is { } v ? E2kText.Unquote(v) : null;
                Check(said == text, $"{said ?? "none"}, not {text ?? "none"}");
                from = next;
            }
            foreach (var f in Directory.GetFiles(Path.GetTempPath(), "cpm-frame-releases.EDB*")) File.Delete(f);
        });

        yield return ("edb frame releases: the run copy's frames as ETABS 20 to 22 keep them read the same", () =>
        {
            static List<string> Assigns(byte[] file) => [.. EdbModel.E2k(ProgramFile.Read(file)).Split('\n').Where(l => l.TrimStart().StartsWith("LINEASSIGN", StringComparison.Ordinal)).Select(l => string.Join(" ", E2kText.Tokenize(l)))];
            var model = ProgramModel.Open(copy);
            // Beam 711 with a release, a label and the stiffness flag (field 61), which the run copy has nowhere.
            var edits = new EdbEdits(model);
            edits.SetFrameReleases("711", [0, 0, 0, 1, 3, 3]);
            edits.AddSpandrelLabel("CPM-S1");
            edits.SetFrameSpandrel("711", "CPM-S1");
            model.Section(4).Items![1].Items!.Single(f => f.Items?[1].Text == "711").Items![61].Number = 1;
            var now = Assigns(model.Write());
            var frames = model.Section(4).Items![1].Items!;
            for (var n = 0; n < frames.Count; n++)
            {
                if (frames[n] is not { Class: "Frame", Format: 17 } f) continue;
                var at = f.Items!.IndexOf(f.Field("AutoOffset")!) + 1;
                var j = new Value { Kind = Kind.Double, Name = "OffsetJ", Bytes = [.. f.Items.GetRange(at + 8, 8).Select(b => (byte)b.Number)] };
                // The I offset's 8 bytes, the J offset as one number, the rigid zone's 8 and 4 of the last 5; no list of temperature loads.
                frames[n] = new Value { Kind = f.Kind, Name = f.Name, Class = "Frame", Format = 16, Items = [.. f.Items.Take(at + 8), j, .. f.Items.Skip(at + 16).Take(12), .. f.Items.Skip(at + 29).Where(v => v.Name != "TemperatureLoads")] };
            }
            var old = Assigns(model.Write());
            Check(old.Any(l => l.Contains("RELEASE \"TI M2I M2J M3I M3J\"") && l.Contains("SPANDREL \"CPM-S1\"") && l.Contains("TRANSFORMSTIFF \"Yes\"")), "beam 711 reads " + string.Join(" / ", old.Where(l => l.Contains("RELEASE") || l.Contains("CPM-S1")).Concat(now.Where(l => l.Contains("RELEASE") || l.Contains("CPM-S1")))));
            var left = now.Zip(old).Where(p => p.First != p.Second).ToList();
            Check(now.Count == old.Count && left.Count == 0, $"{left.Count} of {now.Count} differ: " + string.Join(" | ", left.Take(3).Select(p => p.First.Trim() + " / " + p.Second.Trim())));
        });
    }
}
