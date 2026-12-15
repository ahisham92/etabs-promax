using CsiProMax.Assistant.Etabs;
using CsiProMax.E2k;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// A floor's user mesh in the .EDB after the save that made it (every-option run on 00-base, 2026-12-15: after user_mesh
/// merge every later case was refused with the mesh "only in the Engine"). Three causes, each checked here: the reader put
/// the mesh lines under a heading of their own, where ETABS 23.2 writes them right under the floor's AREAASSIGN (G04); the
/// save's "mesh to be made again" step took the engineer's user mesh (field 96 = 1) for the analysis's (2), which ETABS
/// keeps (E6 to E7); and the merged floor's CARDINALPOINT went to the end of its words. Remove User Mesh is the mesh
/// taken off a floor that stays. The tests on ETABS's own saves need CPM_TONIGHT (pc-captures/tonight/results).
/// </summary>
static class EdbUserMeshTests
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }
    static string Full(Value v) => v.Items is { } l ? "[" + string.Join(",", l.Select(Full)) + "]" : v.Kind is RecordLayouts.Kind.Double or RecordLayouts.Kind.Single ? v.Double.ToString("R") : v.Kind == RecordLayouts.Kind.Text ? v.Text : v.Number.ToString();

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("user mesh: a merged floor's insertion point is TOP in its own place among the words, as ETABS writes them (G04)", () =>
        {
            var link = new OfflineEtabs(Templates.ConcreteFrame("Mesh", [6, 6], [6], 1, 3));
            var m = link.Model;
            var floors = m.AreaAssigns.Where(a => m.Area(a.Label)!.Kind == AreaKind.Floor && a.Story == "Story1").Select(a => (a.Label, a.Story)).ToList();
            foreach (var a in m.AreaAssigns.Where(a => floors.Contains((a.Label, a.Story))))
                a.Extra = [["OBJMESHTYPE", "\"DEFAULT\""], ["ADDRESTRAINT", "\"No\""], ["CARDINALPOINT", "\"MIDDLE\""], ["TRANSFORMSTIFFNESSFOROFFSETS", "\"No\""]];
            var made = UserMeshes.Merge(m, floors).Split('@')[0];
            var words = string.Join(" ", m.AreaAssigns.Single(a => a.Label == made).Extra.SelectMany(x => x));
            Check(words == "OBJMESHTYPE \"DEFAULT\" ADDRESTRAINT \"No\" CARDINALPOINT \"TOP\" TRANSFORMSTIFFNESSFOROFFSETS \"No\"", words);
        });

        if (Environment.GetEnvironmentVariable("CPM_TONIGHT") is not { Length: > 0 } root) yield break;
        string Edb(string folder, string name) => Path.Combine(root, folder, name + ".EDB");

        if (File.Exists(Edb("G04", "G04")))
            yield return ("edb user mesh: G04's mesh is read right under its floor's AREAASSIGN, as ETABS's own .e2k has it, and the .e2k reader takes it", () =>
            {
                var file = ProgramFile.Read(Edb("G04", "G04"));
                var (text, _) = EdbModel.E2kWithNames(file);
                var lines = text.Split('\n').Select(l => string.Join(" ", E2kText.Tokenize(l.Trim()))).Where(l => l.Length > 0).ToList();
                var at = lines.FindIndex(l => l.StartsWith("AREAASSIGN \"F1\" \"Story2\"", StringComparison.Ordinal));
                Check(at > 0 && lines[at + 1] == "AREAUSERMESH \"F1\" \"Story2\" NUMPOINTS 9 NUMQUADS 4", at < 0 ? "no AREAASSIGN F1" : lines[at + 1]);
                Check(!text.Contains("$ AREA USER MESH", StringComparison.Ordinal), "a heading of its own");
                var theirs = File.ReadAllText(Path.Combine(root, "G04", "G04.e2k")).Split('\n').Select(l => string.Join(" ", E2kText.Tokenize(l.Trim())))
                    .Where(l => l.StartsWith("AREAUSERMESH", StringComparison.Ordinal)).ToList();
                var ours = lines.Where(l => l.StartsWith("AREAUSERMESH", StringComparison.Ordinal)).ToList();
                Check(ours.SequenceEqual(theirs), $"{ours.Count} lines, ETABS's {theirs.Count}");
                var mesh = E2kReader.Read(text).UserMeshes?.SingleOrDefault();
                Check(mesh is { Label: "F1", Story: "Story2", Points.Count: 9, Quads.Count: 4 }, "the reader took no mesh");
            });

        if (File.Exists(Edb("E6", "E6")) && File.Exists(Edb("E7", "E7")))
            yield return ("edb user mesh: a change to the model keeps the engineer's user mesh (field 96 = 1) and drops only the analysis's, as ETABS 23.2 kept E6's floor 12 in E7", () =>
            {
                var e6 = ProgramModel.ReadOnly(ProgramFile.Read(Edb("E6", "E6")));
                AnalysisResults.ModelChanged(e6);
                static Value Meshed(ProgramModel p) => p.Section(4).All("Shell").Single(s => s.Field("NumMeshPoints")!.Number > 0);
                var (ours, theirs) = (Meshed(e6).Items!, Meshed(ProgramModel.ReadOnly(ProgramFile.Read(Edb("E7", "E7")))).Items!);
                var c = ours.FindIndex(v => v.Name == "NumMeshPoints");
                foreach (var k in Enumerable.Range(c - 1, 5))
                    Check(Full(ours[k]) == Full(theirs[k]), $"field {k} differs from E7's: {Full(ours[k])} / {Full(theirs[k])}");
            });

        if (File.Exists(Edb("G04", "G04a")))
            yield return ("edb user mesh: merged, saved again with another change, then taken off: each save written and read back (G04a)", () =>
            {
                var copy = Path.Combine(Path.GetTempPath(), "cpm-um2-" + Guid.NewGuid().ToString("N") + ".EDB");
                File.Copy(Edb("G04", "G04a"), copy);
                try
                {
                    var m = EdbSave.Open(copy);
                    var pieces = m.AreaAssigns.Where(a => a.Story == "Story2" && a.Label is "F2" or "F3" or "F4" or "F5").Select(a => (a.Label, a.Story)).OrderBy(x => x.Label).ToList();
                    var made = UserMeshes.Merge(m, pieces).Split('@')[0];
                    var r = EdbSave.Save(copy, m, copy);
                    Check(r.Written, "merge not written: " + string.Join(" | ", r.Refused));
                    // The next save starts from the file: the mesh is in it, so another change goes through.
                    m = EdbSave.Open(copy);
                    Check(UserMeshes.Of(m, made, "Story2") is { Quads.Count: 4 }, "the mesh is not read back");
                    m.AddLoadPattern("CPM-UMP", "Other");
                    r = EdbSave.Save(copy, m, copy);
                    Check(r.Written, "the save after the merge: " + string.Join(" | ", r.Refused));
                    m = EdbSave.Open(copy);
                    Check(UserMeshes.Of(m, made, "Story2") is { Quads.Count: 4 }, "the mesh was dropped by the save after it");
                    // Remove User Mesh From Shell Object: the floor stays, with no mesh, as a floor drawn without one.
                    Check(UserMeshes.Remove(m, made, "Story2"), "no mesh to remove");
                    r = EdbSave.Save(copy, m, copy);
                    Check(r.Written, "remove not written: " + string.Join(" | ", r.Refused));
                    var back = EdbSave.Open(copy);
                    Check((back.UserMeshes ?? []).Count == 0 && back.AreaAssigns.Any(a => a.Label == made && a.Story == "Story2"), "the floor or its mesh");
                    var plain = ProgramModel.ReadOnly(ProgramFile.Read(Edb("G04", "G04a"))).Section(4).All("Shell").First().Items!;
                    var shell = ProgramModel.ReadOnly(ProgramFile.Read(copy)).Section(4).All("Shell").Single(s => s.Field("Name")!.Text == EdbModel.E2kWithNames(ProgramFile.Read(copy)).Names.Areas[(made, "Story2")]).Items!;
                    var c = shell.FindIndex(v => v.Name == "NumMeshPoints");
                    foreach (var k in Enumerable.Range(c - 1, 5))
                        Check(Full(shell[k]) == Full(plain[k]), $"field {k} is not a plain floor's: {Full(shell[k])} / {Full(plain[k])}");
                }
                finally { File.Delete(copy); }
            });
    }
}
