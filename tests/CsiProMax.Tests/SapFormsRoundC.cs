using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>What the page check of 2026-12-23 found in SAP2000's tendon section, tendon, cable and frame hinge forms. The ones on SAP2000's
/// own saves need them (CPM_SAP_SAVES26, a folder of S4a.sdb, C2g.sdb and F3.sdb); they stay out of the repository.</summary>
static class SapFormsRoundC
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static Dictionary<string, List<Dictionary<string, string>>> Tables(StructuralModel m) => CsiProMax.CsiTables.CsiTableText.Parse(CsiProMax.S2k.S2kWriter.Write(m).Text);

    static readonly string[] Mods = ["AMod", "A2Mod", "A3Mod", "JMod", "I2Mod", "I3Mod", "MMod", "WMod"];

    static Dictionary<string, string> Tendon(string name, string material, string option, double area)
    {
        var r = new Dictionary<string, string> { ["TendonSect"] = name, ["ModelOpt"] = option, ["PreType"] = "Post Tension", ["Material"] = material, ["Specify"] = "Area", ["Area"] = area.ToString(System.Globalization.CultureInfo.InvariantCulture), ["Color"] = "Blue" };
        foreach (var k in Mods) r[k] = "1";
        return r;
    }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        yield return ("SAP2000 forms C: a tendon section modelled as elements is written once, by the form's own row", () =>
        {
            var m = CsiProMax.S2k.S2kReader.Read(SapFilesWindowsTests.Small).Model;
            m.Materials.Add(new Material { Name = "CPM-TEN", Lines = [["TYPE", "\"Tendon\""]] });
            SlabDefs.SetTendonSection(m, "TEN9", "CPM-TEN", 0.001);
            DefineTables.Set(m, "Tendon Section Definitions", "TEN9", [Tendon("TEN9", "CPM-TEN", "Elements", 0.001)]);
            var rows = Tables(m)["TENDON SECTION DEFINITIONS"].Where(r => r["TendonSect"] == "TEN9").ToList();
            Check(rows is [var r9] && r9["ModelOpt"] == "Elements", $"{rows.Count} rows: {string.Join(" / ", rows.Select(r => r["ModelOpt"]))}");
            Check(!SlabDefs.TendonSectionList(m).Exists(t => t.Material.Trim().Length == 0), "the blank ETABS model's Tendon1 is in SAP2000's list");
        });

        yield return ("SAP2000 forms C: OK on Assign Frame Hinges keeps the hinge just added", () =>
        {
            var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
            var at = page.IndexOf("async function hmSapFrameHinges()", StringComparison.Ordinal);
            Check(!page[at..page.IndexOf("const sapAutoT = ", at, StringComparison.Ordinal)].Contains("keep()", StringComparison.Ordinal), "the boxes are taken for the picked hinge at OK");
        });

        yield return ("SAP2000 forms C: a hinge assigned in the Engine goes on the file's own frame, by its name", () =>
        {
            var m = CsiProMax.S2k.S2kReader.Read(SapFilesWindowsTests.Small).Model;
            var frame = CsiProMax.CsiTables.CsiTableText.Parse(SapFilesWindowsTests.Small)["CONNECTIVITY - FRAME"][0]["Frame"];
            Dictionary<string, string> Hinge(string at) => new() { ["HgeDistrTyp"] = "User Defined", ["AssignProp"] = "H1", ["DistType"] = "RelDist", ["RelDist"] = at };
            foreach (var f in m.Lines)
                (m.LineAssigns.Find(a => a.Label == f.Label) ?? throw new Exception("no assign of " + f.Label)).Tables = new() { ["Frame Hinge Assigns 02 - User Defined Properties"] = [Hinge("0.1"), Hinge("0.9")] };
            var rows = Tables(m)["FRAME HINGE ASSIGNS 02 - USER DEFINED PROPERTIES"];
            Check(rows.Count(r => r["Frame"] == frame) == 2, $"the hinges are on {string.Join(", ", rows.Select(r => r["Frame"]).Distinct())}, not on {frame}");
        });

        var folder = Environment.GetEnvironmentVariable("CPM_SAP_SAVES26") ?? "";
        string At(string save) => Path.Combine(folder, save);
        // Changes a save through the model, writes it, and gives the file's tables back.
        static Dictionary<string, List<Dictionary<string, string>>> Saved(string save, Action<StructuralModel> change, string notProven = "")
        {
            var m = SdbSave.Open(save);
            change(m);
            var output = Path.Combine(Path.GetTempPath(), "cpm-forms-c-" + Path.GetFileName(save));
            try
            {
                var r = SdbSave.Save(save, m, output);
                Check(r.Written, "not written: " + string.Join("; ", r.Refused) + " edits: " + string.Join("; ", r.Edits));
                Check(notProven.Length == 0 || r.NotProven.Any(n => n.Contains(notProven, StringComparison.Ordinal)), "not said to be not proven: " + string.Join("; ", r.NotProven));
                return Tables(SdbSave.Open(output));
            }
            finally { File.Delete(output); }
        }

        if (File.Exists(At("S4a.sdb"))) yield return ("SAP2000 forms C: S4a's tendon section becomes elements by diameter, and its tendon turns (CPM_SAP_SAVES26)", () =>
        {
            var t = Saved(At("S4a.sdb"), m =>
            {
                var row = Tendon("TEN1", "TMAT", "Elements", 0.0007068583470577034);
                row["Specify"] = "Diameter"; row["Diameter"] = "0.03";
                DefineTables.Set(m, "Tendon Section Definitions", "TEN1", [row]);
                SapOtherObjects.Set(m, "tendon", ["1"], new Dictionary<string, List<Dictionary<string, string>>> { ["Tendon Local Axes Assignments 1 - Typical"] = [new() { ["Angle"] = "20", ["AdvanceAxes"] = "No" }] });
            });
            var s = t["TENDON SECTION DEFINITIONS"].Single();
            Check(s["ModelOpt"] == "Elements" && s["Specify"] == "Diameter", $"{s["ModelOpt"]} by {s["Specify"]}");
            Check(t["TENDON LOCAL AXES ASSIGNMENTS 1 - TYPICAL"].Single()["Angle"] == "20", "the tendon did not turn");
        });

        if (File.Exists(At("C2g.sdb"))) yield return ("SAP2000 forms C: of three hinges on C2g's B3 one goes, one moves and one is added (CPM_SAP_SAVES26)", () =>
        {
            const string table = "Frame Hinge Assigns 02 - User Defined Properties";
            static Dictionary<string, string> Hinge(string name, string at) => new() { ["HgeDistrTyp"] = "User Defined", ["AssignProp"] = name, ["SaveFibResp"] = "Yes", ["DistType"] = "RelDist", ["RelDist"] = at, ["LenOWType"] = "None" };
            var t = Saved(At("C2g.sdb"), m =>
            {
                var frame = m.LineAssigns.Find(a => a.Tables?.GetValueOrDefault(table)?.Count == 3)!;
                AssignTables.Set(frame, new Dictionary<string, List<Dictionary<string, string>>> { [table] = [Hinge("H1", "0.33"), Hinge("H0", "0.75"), Hinge("H1", "0.9")] });
            }, "its hinges changed");
            var rows = t[table.ToUpperInvariant()];
            string Of(string f) => string.Join(" ", rows.Where(r => r["Frame"] == f).Select(r => r["AssignProp"] + "@" + r["RelDist"]).Order(StringComparer.Ordinal));
            Check(Of("B3") == "H0@0.75 H1@0.33 H1@0.9", "B3: " + Of("B3"));
            Check(Of("B2") == "H1@0.1 H1@0.9", "B2 changed too: " + Of("B2"));
        });
    }
}
