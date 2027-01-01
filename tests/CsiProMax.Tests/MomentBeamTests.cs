using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// Assign > Frame > Moment Frame Beam Connection Type, every kind (checklist 4.17, 2026-12-31). ETABS 23.2 saved B0 (a Steel Deck
/// template of its own) and B1 (its beams B1 to B11 with the eleven kinds), with the table of B1: the folder is CPM_MOMENT_BEAMS
/// (pc-captures/template-extras/files, not in the repository). The row and its .e2k words are tested without it.
/// </summary>
static class MomentBeamTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static Dictionary<string, string> R(params string[] kv) => Enumerable.Range(0, kv.Length / 2).ToDictionary(i => kv[2 * i], i => kv[2 * i + 1]);
    static string Said(IReadOnlyDictionary<string, string>? row) => string.Join("|", (row ?? new Dictionary<string, string>()).Where(kv => kv.Value.Length > 0).OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value));
    static LineAssign With(params string[] kv)
    {
        var a = new LineAssign { Label = "B1", Story = "Story1" };
        AssignTables.Set(a, new Dictionary<string, List<Dictionary<string, string>>> { [MomentBeam.Table] = [R(kv)] });
        return a;
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("moment beam: each kind's row gives the .e2k words ETABS 23.2 wrote for it, and an Engine's earlier row is read in ETABS's words", () =>
        {
            string Words(LineAssign a) => string.Join(" ", a.Extra.SelectMany(l => l));
            Check(Words(With("Type", "Reduced Beam Section", "ConnLoc", "J-End Only", "RBSOption", "Program Default")) == "SPECMOMENTBEAM \"RBS\" RBSTYPE \"PROGCALC\"", "the program's own");
            Check(Words(With("Type", "Reduced Beam Section", "ConnLoc", "Both Ends", "RBSOption", "User Factors", "x1", "0.6", "x2", "0.8", "x3", "0.21")) == "SPECMOMENTBEAM \"RBS\" RBSTYPE \"USERFACTORS\" X1FACTOR 0.6 X2FACTOR 0.8 X3FACTOR 0.21", "factors");
            Check(Words(With("Type", "Reduced Beam Section", "ConnLoc", "Both Ends", "RBSOption", "User Dimensions", "a", "120", "b", "450", "c", "40")) == "SPECMOMENTBEAM \"RBS\" RBSTYPE \"USERLENGTHS\" RBSA 120 RBSB 450 RBSC 40", "lengths");
            Check(Words(With("Type", "SidePlate", "SidePlOpt", "MF (R=3)")) == "SPECMOMENTBEAM \"SIDEPLATE\"", "SidePlate");
            var old = With("Type", "Reduced Beam Section", "ConnLoc", "Both Ends", "RBSOption", "User Absolute", "x1", "120", "x2", "450", "x3", "40");
            Check(Said(AssignTables.Row(old, MomentBeam.Table)) == "ConnLoc=Both Ends|RBSOption=User Dimensions|Type=Reduced Beam Section|a=120|b=450|c=40", Said(AssignTables.Row(old, MomentBeam.Table)));
            AssignTables.Set(old, new Dictionary<string, List<Dictionary<string, string>>> { [MomentBeam.Table] = [] });
            Check(old.Extra.Sum(l => l.Count) == 0 && old.Tables is null, "Standard leaves words or a row behind");
        });
        yield return ("moment beam: an .e2k names as left out only what its words cannot say, one end alone and a SidePlate's kind", () =>
        {
            foreach (var (row, said) in new[]
            {
                (With("Type", "Reduced Beam Section", "ConnLoc", "Both Ends", "RBSOption", "Program Default"), ""),
                (With("Type", "Reduced Beam Section", "ConnLoc", "Both Ends", "RBSOption", "User Factors", "x1", "0.6", "x2", "0.8", "x3", "0.21"), ""),
                (With("Type", "Reduced Beam Section", "ConnLoc", "J-End Only", "RBSOption", "Program Default"), "ConnLoc J-End Only"),
                (With("Type", "Sideplate", "ConnLoc", "Both Ends", "SidePlOpt", "MF (R=3)"), "SidePlOpt MF (R=3)"),
            })
            {
                var m = new StructuralModel(); m.LineAssigns.Add(row);
                var left = new List<string>(); var text = E2kWriter.Write(m, null, left);
                var got = string.Join("; ", left.Where(l => l.Contains("Connection Type", StringComparison.Ordinal)));
                Check(text.Contains("SPECMOMENTBEAM", StringComparison.Ordinal), "the words are not in the text");
                Check(said.Length == 0 ? got.Length == 0 : got.EndsWith($"({said})", StringComparison.Ordinal), $"said: {got}");
            }
        });
        yield return ("moment beam: a file that has only the .e2k's words shows the type, and lengths follow the model's units", () =>
        {
            var a = new LineAssign { Label = "B1", Story = "Story1", Extra = [["SPECMOMENTBEAM", "\"RBS\"", "RBSTYPE", "\"USERLENGTHS\"", "RBSA", "120", "RBSB", "450", "RBSC", "40"]] };
            Check(Said(AssignTables.Shown(a)[MomentBeam.Table][0]) == "ConnLoc=Both Ends|RBSOption=User Dimensions|Type=Reduced Beam Section|a=120|b=450|c=40", "not shown");
            var m = new StructuralModel { Units = new() { Force = "N", Length = "MM" } };
            var b = With("Type", "Reduced Beam Section", "ConnLoc", "Both Ends", "RBSOption", "User Dimensions", "a", "120", "b", "450", "c", "40");
            m.LineAssigns.Add(b);
            b = ModelUnits.Convert(m, new()).LineAssigns.Single();
            Check(MomentBeam.Of(b)!.Values == (0.12, 0.45, 0.04) && PropertyDefs.Value(b.Extra, "RBSA") == "0.12", Said(AssignTables.Row(b, MomentBeam.Table)));
        });

        if (Environment.GetEnvironmentVariable("CPM_MOMENT_BEAMS") is not { Length: > 0 } folder || !File.Exists(Path.Combine(folder, "B1.EDB"))) yield break;
        string F(string n) => Path.Combine(folder, n);
        var table = File.ReadAllLines(F("B1-table.csv")).Where(l => l.Length > 0).Select(l => l.Split(',')).ToList();
        // The table is in m, the file in mm.
        var rows = table.Skip(1).ToDictionary(l => (Label: l[1], Unique: l[2]), l => Enumerable.Range(3, table[0].Length - 3).Where(i => l[i].Length > 0)
            .ToDictionary(i => table[0][i], i => table[0][i] is "a" or "b" or "c" ? E2kText.Number(Math.Round(double.Parse(l[i], System.Globalization.CultureInfo.InvariantCulture) * 1000, 6)) : l[i]));

        yield return ("moment beam: B0 given the eleven kinds holds ETABS 23.2's own records (B1), and B1 without them B0's", () =>
        {
            byte[] Edited(string path, Func<KeyValuePair<(string Label, string Unique), Dictionary<string, string>>, MomentBeam?> type)
            {
                var model = ProgramModel.Open(path); var e = new EdbEdits(model);
                foreach (var r in rows) e.SetMomentBeam(r.Key.Unique, type(r));
                Check(e.Unproven.Count == 0, "said as not proven");
                return model.Write();
            }
            List<string> Beams(byte[] ours, string theirs) => ProgramFileDiff.Of(ProgramModel.Open(ProgramFile.Read(ours)), ProgramModel.Open(theirs)).Where(d => d.Path.Contains("MomentBeam", StringComparison.Ordinal)).Select(d => $"{d.Path}: {d.Ours} | {d.Theirs}").ToList();
            Check(rows.Count == 11, "not eleven rows");
            Check(Beams(File.ReadAllBytes(F("B0.EDB")), F("B1.EDB")).Count == 11, "the saves do not differ in eleven beams");
            foreach (var d in new[] { Beams(Edited(F("B0.EDB"), r => MomentBeam.Of(r.Value)), F("B1.EDB")), Beams(Edited(F("B1.EDB"), _ => null), F("B0.EDB")) }) Check(d.Count == 0, string.Join("; ", d.Take(6)));
        });
        yield return ("moment beam: the Engine reads B1 as ETABS's table and .e2k have it, and saves all eleven kinds into B0", () =>
        {
            void Same(StructuralModel m, string what) { foreach (var (key, row) in rows) { var is_ = Said(AssignTables.Row(m.LineAssigns.Single(a => a.Label == key.Label), MomentBeam.Table)); Check(is_ == Said(row), $"{what} {key.Label}: {is_}, ETABS {Said(row)}"); } }
            var b1 = EdbSave.Open(F("B1.EDB"));
            Same(b1, "B1");
            string[] Lines(string text) => text.Split('\n').Where(l => l.Contains("SPECMOMENTBEAM")).Select(l => string.Join(" ", l.Split((char[])[' ', '\r'], StringSplitOptions.RemoveEmptyEntries).SkipWhile(w => w != "SPECMOMENTBEAM"))).ToArray();
            Check(Lines(E2kWriter.Write(b1)).Order().SequenceEqual(Lines(File.ReadAllText(F("B1.e2k"))).Order()), "the .e2k's words are not ETABS's");
            var output = Path.Combine(Path.GetTempPath(), $"cpm-moment-beams-{Guid.NewGuid():N}.EDB");
            try
            {
                var m = EdbSave.Open(F("B0.EDB"));
                foreach (var (key, row) in rows) AssignTables.Set(m.LineAssigns.Single(a => a.Label == key.Label), new Dictionary<string, List<Dictionary<string, string>>> { [MomentBeam.Table] = [row] });
                var r = EdbSave.Save(F("B0.EDB"), m, output);
                Check(r.Written && r.Refused.Count == 0, string.Join(" | ", r.Refused));
                Same(EdbSave.Open(output), "saved");
                foreach (var a in m.LineAssigns) AssignTables.Set(a, new Dictionary<string, List<Dictionary<string, string>>> { [MomentBeam.Table] = [] });
                r = EdbSave.Save(output, m, output + "2");
                Check(r.Written && EdbSave.Open(output + "2").LineAssigns.All(a => MomentBeam.Of(a) is null), "not taken off again: " + string.Join(" | ", r.Refused));
                m = EdbSave.Open(F("B0.EDB"));
                m.LineAssigns.First(a => a.Label == "B1").Tables = new(StringComparer.OrdinalIgnoreCase) { [MomentBeam.Table] = [R("Type", "Pinned")] };
                r = EdbSave.Save(F("B0.EDB"), m, output);
                Check(!r.Written && r.Refused.Any(x => x.Contains("Pinned")), "a type ETABS has not is not named");
            }
            finally { File.Delete(output); File.Delete(output + "2"); }
        });
    }
}
