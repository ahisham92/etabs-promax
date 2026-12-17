using System.Globalization;
using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;

/// <summary>
/// SAP2000 26.3's Draw, Select, Assign (Paste/Copy Assigns), Display and Options menus and their forms in the Engine,
/// as pictured on Ahmed's PC 2026-12-17 (field/reference-forms/sap2000/Draw, Select, Assign, Display, Options). The
/// page checks run in CI; each button's save is run on copies of the real models named by CPM_SAP_BUTTONS (P01 and
/// D19011, '|' between them), written into the .SDB and read back from it, and skipped without them.
/// </summary>
static class SapMenusTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static string Html() => File.ReadAllText(Path.Combine(SourceText.Root(), "src", "CsiProMax.Viewer", "viewer.html"));
    static string Fn(string html, string head)
    {
        var at = html.IndexOf(head, StringComparison.Ordinal);
        Check(at > 0, "no " + head);
        return html[at..html.IndexOf("\n}\n", at, StringComparison.Ordinal)];
    }
    static string N(double v) => v.ToString("R", CultureInfo.InvariantCulture);
    static string P(double x, double y, double z) => $"[{N(x)},{N(y)},{N(z)}]";
    static IEnumerable<string> Models() => (Environment.GetEnvironmentVariable("CPM_SAP_BUTTONS") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries).Where(File.Exists);

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("sap menus: Draw is SAP2000 26.3's item for item (Draw menu.jpg), greys the plan-only items in a 3-D view and has no Engine Extras (its items are in Engine Commands, Ctrl+Alt+E)", () =>
        {
            var html = Html();
            var draw = Fn(html, "function sapDrawMenu()");
            Check(!draw.Contains("\"Engine Extras\"", StringComparison.Ordinal), "SAP2000's Draw menu still shows Engine Extras");
            Check(draw.Contains("etnStash(\"Draw\", [[\"Draw Columns (click a point)\", \"d:column\"]", StringComparison.Ordinal), "the Engine's draw items are not kept in Engine Commands");
            var order = new[] { "\"Set Select Mode\"", "\"Set Reshape Element Mode\"", "\"Draw Special Joint\"", "\"Draw Frame/Cable/Tendon\"", "\"Quick Draw Frame/Cable/Tendon\"", "\"Quick Draw Braces\", \"d:qbrace\", \"\", in3d]",
                "\"Quick Draw Secondary Beams\", \"d:qsec\", \"\", in3d]", "\"Draw Poly Area\"", "\"Draw Rectangular Area\", \"d:rect\", \"\", in3d]", "\"Quick Draw Area\", \"d:qfloor\", \"\", in3d]", "\"Draw 1 Joint Link\"", "\"Draw 2 Joint Link\"", "\"Quick Draw Link\"",
                "\"Draw Isolated Foundation\"", "\"Draw Strip Foundation\"", "\"Draw Section Cut...\"", "\"Draw Developed Elevation Definition...\"", "\"Draw Reference Point\", \"m:sapRefPoint\", \"\", in3d]", "\"Draw/Edit General Reference Line\"", "[\"Snap to\"", "[\"New Labels...\", \"m:sapLabels\"]];" };
            var last = -1;
            foreach (var o in order)
            {
                var i = draw.IndexOf(o, StringComparison.Ordinal);
                Check(i > last, "Draw menu: " + o + (i < 0 ? " is missing" : " is out of SAP2000's order"));
                last = i;
            }
            Check(html.Contains("const ecOn = () => etnOn() || program === \"sap2000\";", StringComparison.Ordinal) && Fn(html, "function etnCommands()").Contains("!ecOn()", StringComparison.Ordinal), "Engine Commands (Ctrl+Alt+E) does not open on a SAP2000 model");
        });
        yield return ("sap menus: Draw Frame/Cable/Tendon's Properties of Object has SAP2000 26.3's rows for each Line Object Type (Straight Frame, Cable, Tendon pictures) and they act on what is drawn", () =>
        {
            var html = Html();
            var box = Fn(html, "async function sapObjBox(box)");
            foreach (var part in new[] { "<span>Moment Releases</span>", "<span>Local Axis Rotation</span>", ">XY Plane Offset Normal</span>", "<span>Drawing Control Type</span>",
                "type === \"frame\" ? rel + ang + off + ctl : type === \"cable\" ? off + ctl : ang + off + ctl", "[[\"frame\", \"Straight Frame\"], [\"curved\", \"Curved Frame\"], [\"cable\", \"Cable\"], [\"tendon\", \"Tendon\"]]" })
                Check(box.Contains(part, StringComparison.Ordinal), "Properties of Object lacks " + part);
            Check(html.Contains("hm.sapPobj = {frame: {release: \"Continuous\", angle: 0, offN: 0}, cable: {offN: 0}, tendon: {angle: 0, offN: 0}};", StringComparison.Ordinal), "the box's defaults are not SAP2000's (Continuous, 0., 0.)");
            var after = Fn(html, "async function sapPobjAfter(names)");
            Check(after.Contains("hmRun(\"assign_frame_data\", a, true)", StringComparison.Ordinal) && after.Contains("hmRun(\"move_objects\"", StringComparison.Ordinal), "a new frame does not get its releases, rotation and offset");
            Check(html.Contains("if (program === \"sap2000\" && drawing() && /^add_/.test(tool)) await sapPobjAfter(", StringComparison.Ordinal), "sapPobjAfter is not run after a frame is drawn");
            Check(html.Contains("\"Tendon Local Axes Assignments 1 - Typical\": [{Angle: String(P.angle), AdvanceAxes: \"No\"}]", StringComparison.Ordinal), "a new tendon does not get its Local Axis Rotation");
            Check(html.Contains("const drawn = w ? points.map(c => [c[0] + w[0] * P.offN, c[1] + w[1] * P.offN, c[2]]) : points;", StringComparison.Ordinal), "a cable or tendon is not moved by its XY Plane Offset Normal");
            Check(html.Contains("const s = ctlPoint(snapAt(p, x, y)), z = elevationOf(p.story);", StringComparison.Ordinal), "the Drawing Control Type does not lock a cable's or tendon's points");
        });

        foreach (var model in Models())
        {
            var name = Path.GetFileName(model);
            yield return ($"sap menus: Draw Frame with Moment Releases Pinned, Local Axis Rotation 30 and XY Plane Offset Normal 0.25 is saved into {name} and read back", () =>
                Saved(model, m =>
                {
                    var pt = m.Points[0];
                    var top = m.Stories[^1].Name;
                    var sec = m.FrameSections.First().Name;
                    return [("add_beams", $$"""{"lines":[[{{N(pt.X)}},{{N(pt.Y)}},{{N(pt.X + 2)}},{{N(pt.Y)}}]],"stories":["{{top}}"],"section":"{{sec}}"}"""),
                        ("assign_frame_data", """{"objects":["__NEW_FRAMES__"],"release_i":["M2","M3"],"release_j":["M2","M3"],"angle":30}"""),
                        ("move_objects", """{"objects":["__NEW_FRAMES__"],"dx":0,"dy":0.25}""")];
                },
                (before, back) =>
                {
                    var added = back.LineAssigns.Where(a => !before.LineAssigns.Any(b => b.Label == a.Label && b.Story == a.Story)).ToList();
                    Check(added.Count == 1, $"{added.Count} new frames read back, not 1");
                    var extra = string.Join(" ", added[0].Extra.SelectMany(x => x));
                    Check(extra.Contains("M2I", StringComparison.Ordinal) && extra.Contains("M3J", StringComparison.Ordinal), "the releases were not read back: " + extra);
                    Check(extra.Contains("ANG", StringComparison.Ordinal) && extra.Contains("30", StringComparison.Ordinal), "the rotation was not read back: " + extra);
                }));
            yield return ($"sap menus: Draw Cable with XY Plane Offset Normal 0.25 is saved into {name} and read back off the clicked line", () =>
                Saved(model, m =>
                {
                    var pt = m.Points[0];
                    var z = m.Stories[^1].Elevation;
                    var steel = m.Materials.FirstOrDefault(q => q.Type.Equals("Steel", StringComparison.OrdinalIgnoreCase))?.Name ?? m.Materials[0].Name;
                    return [("define_table_rows", $$"""{"table":"Cable Section Definitions","name":"MNU CABLE","rows":[{"Material":"{{steel}}","Specify":"Area","Area":0.001}]}"""),
                        // the box moves the clicked line (along +X) by its normal (+Y) before drawing
                        ("draw_sap_object", $$"""{"kind":"cable","name":"MNU CAB","property":"MNU CABLE","points":[{{P(pt.X, pt.Y + 0.25, z)}},{{P(pt.X + 3, pt.Y + 0.25, z)}}]}""")];
                },
                (before, back) =>
                {
                    var pt = before.Points[0];
                    var cab = SapOtherObjects.List(back).FirstOrDefault(o => o.Kind == "cable" && o.Name == "MNU CAB");
                    Check(cab.Name is not null, "the cable was not read back");
                    Check(cab.Points.All(q => Math.Abs(q[1] - (pt.Y + 0.25)) < 1e-6), "the cable is not 0.25 off the clicked line");
                }));
            // A new tendon's Local Axis Rotation: no SAP2000 26.3 save shows its record, so the .SDB save refuses it by name
            // (it said Saved and left the row out until the cloud .SDB run of 2026-12-17; capture asked in
            // pc-captures/tonight/sap-file-edit-view-needs.md). Once a save shows it, this becomes a written-and-read-back check.
            yield return ($"sap menus: Draw Tendon with Local Axis Rotation 30 on {name} is refused by name, not saved without it", () =>
            {
                var work = Path.Combine(Path.GetTempPath(), "cpm-menus-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
                File.Copy(model, work);
                try
                {
                    var engine = new OfflineEtabs((ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read by CSI ProMax itself")).Model);
                    var m = engine.Model;
                    var pt = m.Points[0];
                    var z = m.Stories[^1].Elevation;
                    var mat = m.Materials.FirstOrDefault(q => q.Type.Equals("Tendon", StringComparison.OrdinalIgnoreCase))?.Name ?? m.Materials[0].Name;
                    foreach (var (tool, args) in new[] { ("define_tendon_section", $$"""{"name":"MNU TENDON","material":"{{mat}}","strand_area":0.0001}"""),
                        ("draw_sap_object", $$"""{"kind":"tendon","name":"MNU TEN","property":"MNU TENDON","points":[{{P(pt.X, pt.Y, z)}},{{P(pt.X + 3, pt.Y, z)}}]}"""),
                        ("assign_sap_object_data", """{"kind":"tendon","objects":["MNU TEN"],"tables":{"Tendon Local Axes Assignments 1 - Typical":[{"Angle":"30","AdvanceAxes":"No"}]}}""") })
                    {
                        var r = new CsiProMax.Tools.ModelTool(CsiProMax.Assistant.Tools.HandModel.Tools[tool]).Execute(new CsiProMax.ETABS.EtabsApp(engine), new CsiProMax.Tools.ToolArgs(JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(args)!));
                        if (r.IsError) throw new Exception($"{tool} failed: " + r.Text[..Math.Min(300, r.Text.Length)]);
                    }
                    var said = CsiProMax.ProgramFiles.SdbSave.Save(work, m, work);
                    Check(!said.Written && said.Refused.Any(x => x.Contains("TENDON LOCAL AXES ASSIGNMENTS 1 - TYPICAL", StringComparison.Ordinal)), "not refused by name: " + string.Join("; ", said.Edits.Concat(said.Refused)));
                }
                finally { File.Delete(work); }
            });
        }
    }

    /// <summary>Runs the steps on a copy of the .SDB as the panel runs them, saves into it, reads the file back and checks it.</summary>
    internal static void Saved(string model, Func<StructuralModel, (string Tool, string Args)[]> make, Action<StructuralModel, StructuralModel> check)
    {
        var work = Path.Combine(Path.GetTempPath(), "cpm-menus-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
        File.Copy(model, work);
        try
        {
            var engine = new OfflineEtabs((ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read by CSI ProMax itself")).Model);
            var before = ModelFile.FromJson(ModelFile.ToJson(engine.Model));
            foreach (var (tool, given) in make(engine.Model))
            {
                var fresh = engine.Model.LineAssigns.Where(a => !before.LineAssigns.Any(b => b.Label == a.Label && b.Story == a.Story)).Select(a => $"\"{a.Label}@{a.Story}\"");
                var args = given.Replace("\"__NEW_FRAMES__\"", string.Join(",", fresh));
                var r = new CsiProMax.Tools.ModelTool(CsiProMax.Assistant.Tools.HandModel.Tools[tool]).Execute(new CsiProMax.ETABS.EtabsApp(engine), new CsiProMax.Tools.ToolArgs(JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(args)!));
                if (r.IsError) throw new Exception($"{tool} failed: " + r.Text[..Math.Min(300, r.Text.Length)]);
            }
            engine.Save();
            if (!engine.LastSave.StartsWith("Saved", StringComparison.Ordinal)) throw new Exception("not saved: " + engine.LastSave);
            var back = (ProgramModelOpen.ReadItself(work) ?? throw new Exception("the saved .SDB is not read back")).Model;
            check(before, back);
        }
        finally { File.Delete(work); }
    }
}
