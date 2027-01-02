using System.Text.Json;
using System.Text.Json.Nodes;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.E2k;
using CsiProMax.Model;

/// <summary>
/// ETABS's link objects, curved beams and floor edges, reference points and planes, dimension lines, developed
/// elevations, user meshes, wall stacks and cladding, made in the Engine and carried to the .e2k and back exactly as
/// ETABS 23.2 writes them (captured on Ahmed's PC 2026-12-04; samples/etabs23-objects-forms-scratch.e2k is that file).
/// Ahmed 2026-12-04: "the modelling itself and going into the csi program should be complete".
/// </summary>
static class EtabsObjectsTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static string Sample(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "samples", name));

    static JsonObject Run(OfflineEtabs link, string tool, object args) =>
        (JsonObject)EtabsObjectTools.All.Concat(EditTools.All).First(x => x.Name == tool).Invoke(JsonDocument.Parse(JsonSerializer.Serialize(args)).RootElement, link);

    static StructuralModel Again(StructuralModel m) => E2kReader.Read(E2kWriter.Write(m));

    // The model of an export of ETABS's wall stacks without them: no joints, walls, supports, stack groups, the wall
    // sections and pier labels the stacks made.
    static StructuralModel StackBase(string text)
    {
        var m = E2kReader.Read(text);
        m.Points.Clear(); m.Areas.Clear(); m.AreaAssigns.Clear(); m.PointAssigns.Clear();
        m.ShellSections.RemoveAll(s => s.IsWall && s.Name != "Wall1");
        foreach (var r in m.Passthrough)
            r.Lines.RemoveAll(l => l.Contains("\"Wallstack", StringComparison.Ordinal) || (l.Contains("PIERNAME", StringComparison.Ordinal) && !l.Contains("\"P1\"", StringComparison.Ordinal)));
        return m;
    }

    // A stack as lines without joint names: each panel of its group in the group's order (story, corners x y below
    // and stories below, section and its thickness, the rest of the assignment), then its supports.
    static List<string> StackLines(StructuralModel m, string group)
    {
        var members = GroupDefs.Groups(m).Single(g => g.Name == group).Members;
        var lines = new List<string>();
        var used = new HashSet<string>();
        foreach (var (_, label, story) in members)
        {
            var area = m.Area(label)!;
            var assign = m.AreaAssigns.Single(a => a.Label == label && a.Story == story);
            var section = m.ShellSections.Single(s => s.Name == assign.Section);
            var corners = area.PointNames.Select((p, i) => { used.Add(p); var q = m.Point(p)!; return $"({E2kText.Number(q.X)} {E2kText.Number(q.Y)} {E2kText.Number(q.Below)}|{area.StoriesBelow[i]})"; });
            lines.Add($"{story} {area.Kind} {string.Join(" ", corners)} {assign.Section} {section.Thickness} {section.Material} {string.Join(" ", assign.Extra.SelectMany(x => x))}");
        }
        foreach (var a in m.PointAssigns.Where(a => used.Contains(a.Point)).OrderBy(a => m.Point(a.Point)!.X).ThenBy(a => m.Point(a.Point)!.Y))
        {
            var q = m.Point(a.Point)!;
            lines.Add($"support {E2kText.Number(q.X)} {E2kText.Number(q.Y)} {E2kText.Number(q.Below)} {a.Story} {a.Restraint}");
        }
        return lines;
    }

    static bool Has(string text, string line) => text.Split('\n').Any(l => System.Text.RegularExpressions.Regex.Replace(l.Trim(), @"\s+", " ") == line);

    // The lines ETABS 23.2 wrote for the objects the scratch file has not, put into it where ETABS puts them.
    const string AreaPart = """
$ AREA CONNECTIVITIES
  AREA "F1"  FLOOR  4  "1"  "2"  "4"  "3"  0 0 0 0
""";
    const string AreaAssigns = """
$ AREA ASSIGNS
  AREAASSIGN  "F1"  "Story1"  SECTION "Slab1"  OBJMESHTYPE "DEFAULT"  ADDRESTRAINT "No"  CARDINALPOINT "TOP"  TRANSFORMSTIFFNESSFOROFFSETS "No"
  AREAUSERMESH  "F1"  "Story1"  NUMPOINTS 6  NUMQUADS 2
  AREAUSERMESH  "F1"  "Story1"  POINT 1  0  0  3000
  AREAUSERMESH  "F1"  "Story1"  POINT 2  3000  0  3000
  AREAUSERMESH  "F1"  "Story1"  POINT 3  3000  6000  3000
  AREAUSERMESH  "F1"  "Story1"  POINT 4  0  6000  3000
  AREAUSERMESH  "F1"  "Story1"  POINT 5  6000  0  3000
  AREAUSERMESH  "F1"  "Story1"  POINT 6  6000  6000  3000
  AREAUSERMESH  "F1"  "Story1"  QUAD 1  1  2  3  4
  AREAUSERMESH  "F1"  "Story1"  QUAD 2  2  5  6  3

$ AREA CURVE DATA
  AREACURVEDATA  "F1"  "Story1"  EDGENUM 2  CURVETYPE "Circular Curve"  NUMCURVEPTS 3
  AREACURVEDATA  "F1"  "Story1"  EDGENUM 2  POINT 1  GLOBALX 6000  GLOBALY 0  GLOBALZ 3000
  AREACURVEDATA  "F1"  "Story1"  EDGENUM 2  POINT 2  GLOBALX 6000  GLOBALY 6000  GLOBALZ 3000
  AREACURVEDATA  "F1"  "Story1"  EDGENUM 2  POINT 3  GLOBALX 7000  GLOBALY 3000  GLOBALZ 3000
""";

    static string Full()
    {
        var t = Sample("etabs23-objects-forms-scratch.e2k");
        t = t.Replace("$ LINK CONNECTIVITIES", AreaPart + "\n$ LINK CONNECTIVITIES");
        t = t.Replace("$ LINK ASSIGNS", AreaAssigns + "\n$ LINK ASSIGNS");
        t = t.Replace("  DIMLINE DEFAULTSYSTEM G1", "  DIMLINE DEFAULTSYSTEM G1\n  DIMLINE GX1 0 GY1 0 GX2 6000 GY2 0 PX1 0 PY1 -1000 PX2 6000 PY2 -1000\n\n$ DEVELOPED ELEVATIONS\n  ELEVATION \"Elev1\"  PTCOORDS \"0  0    6000  0    6000  6000\"");
        return t;
    }

    public static IEnumerable<(string Name, Action Body)> All()
    {
        // SAP2000's Edit > Change Labels: only the labels given change, two can be swapped, and a label in use is refused.
        yield return ("etabs objects: a spline or Bezier beam divided is cut and drawn as ETABS 23.2 does it (CUR-T5, CUR-3, CUR-BEZ and CUR-UNEVEN, 2027-01-01)", () =>
        {
            // ETABS's own Divide Frames of one beam, as its .e2k gives the parts (2 and 3 equal parts). Each value is a point's X and Y; Z is 6000 throughout.
            static string Differs(string type, double[][] through, double[][][] own, int apart = 0, double foot = 304.8, double within = 0.2)
            {
                var c = new CurveData { Label = "B17", Story = "Story2", Type = type, Points = [.. through.Select(p => new[] { p[0], p[1], 6000 })] };
                var ours = EtabsObjects.Cut(c, [.. Enumerable.Range(1, own.Length - 1).Select(k => (double)k / own.Length)], 1, foot);
                Check(ours.Count == own.Length && ours.All(o => o.Type == "Multilinear Curve" && o.Points.All(p => p[2] == 6000)), "the parts are multilinear curves in the plane");
                // Every point of ETABS's has one of ours, and the joints between the parts are the same.
                var left = own.SelectMany((part, k) => part.Where(p => !ours[k].Points.Any(q => Math.Abs(q[0] - p[0]) < within && Math.Abs(q[1] - p[1]) < within))).ToList();
                var more = ours.Sum(o => o.Points.Count) - own.Sum(o => o.Length);
                return left.Count == apart && (apart > 0 || more == 0) ? "" : $"{left.Count} of ETABS's points are not ours, {more} more: {string.Join(" ", left.Select(p => $"{p[0]},{p[1]}"))}";
            }
            double[][] even = [[20000, 4000], [21000, 4500], [23000, 4500], [24000, 4000]];
            var two = Differs("Spline Curve", even, [[[20000, 4000], [20257.812, 4172.875], [20543.438, 4345.75], [20863.75, 4470.375], [21000, 4500], [21327.375, 4538.125], [21652.25, 4556.4375], [22140.365, 4561.5625]], [[22140.365, 4561.5625], [22000, 4562.5625], [22347.75, 4556.4375], [22672.625, 4538.125], [23000, 4500], [23304.188, 4414.6875], [23593.25, 4269.5625], [23866.688, 4085.375], [24000, 4000]]]);
            var three = Differs("Spline Curve", even, [[[20000, 4000], [20257.812, 4172.875], [20543.438, 4345.75], [20863.75, 4470.375], [21000, 4500], [21246.049, 4530.7397]], [[21246.049, 4530.7397], [21327.375, 4538.125], [21652.25, 4556.4375], [22000, 4562.5625], [22347.75, 4556.4375], [22672.625, 4538.125], [22753.93, 4530.7417]], [[22753.93, 4530.7417], [23000, 4500], [23304.188, 4414.6875], [23593.25, 4269.5625], [23866.688, 4085.375], [24000, 4000]]]);
            var bezier = Differs("Bezier Curve", [[20000, 4000], [21000, 4500], [23000, 4700], [24000, 4000]], [[[20000, 4000], [20306, 4132.25], [20654.812, 4245.625], [21036.562, 4337.3125], [21441.438, 4404.3125], [21859.438, 4443.5625], [22131.004, 4452.738]], [[22131.004, 4452.738], [22280.75, 4452.1875], [22627.25, 4433.8125], [22963.438, 4390.375], [23283.625, 4320.1875], [23582.062, 4221.5], [23903.375, 4063], [24000, 4000]]]);
            // Two points of its first span stand half a step further along than ETABS's.
            var uneven = Differs("Spline Curve", [[20000, 4000], [20700, 4600], [23000, 4300], [24000, 4000]], [[[20000, 4000], [20171.688, 4269.4375], [20381.312, 4489.5625], [20676.812, 4597.375], [20700, 4600], [21050.812, 4599.4375], [21422.625, 4563.5], [21831.25, 4506.25], [21933.979, 4489.849]], [[21933.979, 4489.849], [22162.375, 4452.0625], [22478.938, 4396.125], [22828.062, 4331.6875], [23000, 4300], [23324.25, 4228.75], [23643.75, 4131.25], [23931.625, 4023.125], [24000, 4000]]], 2);
            Check(two + three + bezier + uneven == "", $"in two: {two}; in three: {three}; Bezier: {bezier}; uneven: {uneven}");
            // A model in kip and ft, drawn in feet (CURFT1 and CURFT2, 2027-01-02).
            double[][] feet = [[65.616797900263, 13.123359580053], [68.897637795276, 14.763779527559], [75.459317585302, 14.763779527559], [78.740157480315, 13.123359580053]];
            var ft = Differs("Spline Curve", feet, [[[65.6168, 13.12336], [66.875, 14], [68.9375, 14.8125], [70.4375, 14.9375], [70.50137, 14.939703]], [[70.50137, 14.939703], [72.25, 15], [74, 14.9375], [75.5, 14.8125], [77.5625, 14], [78.74016, 13.12336]]], 0, 1, 1e-5) + Differs("Spline Curve", feet, [[[65.6168, 13.12336], [66.875, 14], [68.9375, 14.8125], [69.52085, 14.861113]], [[69.52085, 14.861113], [70.4375, 14.9375], [72.25, 15], [74, 14.9375], [74.98179, 14.855684]], [[74.98179, 14.855684], [75.5, 14.8125], [77.5625, 14], [78.74016, 13.12336]]], 0, 1, 1e-5);
            Check(ft == "", "in feet: " + ft);
            // A model in mm shown in metres: the same curve, a thousandth of it.
            var metres = EtabsObjects.Cut(new CurveData { Type = "Spline Curve", Points = [.. even.Select(p => new[] { p[0] / 1000, p[1] / 1000, 6 })] }, [0.5], 0.001, 304.8);
            Check(Math.Abs(metres[0].Points[^1][0] - 22.140365) < 2e-5 && metres[1].Points.Count == 9, "a model in mm shown in metres");
        });
        yield return ("etabs objects: a point spring made from Assign > Joint > Springs has one nonlinear option, not one named for U2", () =>
        {
            var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            Check(page.Contains("""{point: [["NonlinOpt", "Nonlinear Option"]], line: [["NonlinOpt2", "Nonlinear Option for U2"]"""), "the point spring's option is for vertical translation (ETABS: Applies to Translation Z Only)");
        });
        yield return ("etabs objects: labels are changed one by one, swapped, and a label in use is refused", () =>
        {
            var link = new OfflineEtabs(ModelerCheck.Scratch());
            string[] Labels() => link.Model.LineAssigns.Select(f => f.Label + "@" + f.Story).ToArray();
            var two = link.Model.Lines.Select(f => f.Label).Distinct().Take(2).ToArray();
            var before = Labels();
            Run(link, "relabel_objects", new { frames = new Dictionary<string, string> { [two[0]] = two[1], [two[1]] = two[0] } });
            Check(Labels().SequenceEqual(before.Select(l => l.StartsWith(two[0] + "@", StringComparison.Ordinal) ? two[1] + l[two[0].Length..] : l.StartsWith(two[1] + "@", StringComparison.Ordinal) ? two[0] + l[two[1].Length..] : l)), "the two labels were not swapped");
            var refused = false;
            try { Run(link, "relabel_objects", new { frames = new Dictionary<string, string> { [two[0]] = two[1] } }); } catch (Exception ex) when (ex.Message.Contains("would be named", StringComparison.Ordinal)) { refused = true; }
            Check(refused, "a label in use was given twice");
        });
        yield return ("etabs objects: every object ETABS 23.2 wrote is read into the model, not left as unread lines", () =>
        {
            var m = E2kReader.Read(Full());
            var k = EtabsObjects.Link(m, "K1")!;
            Check(k is { StoryI: "Story1", PointI: "1", StoryJ: "Story1", PointJ: "2", Property: "LinCap" } && k.Angle == 30, "link K1 and its assignment");
            var beam = m.Curves!.Single(c => c.Kind == "line");
            Check(beam is { Label: "B1", Story: "Story2", Type: "Circular Curve" } && beam.Points.Count == 3 && beam.Points[2][1] == 7500, "curved beam B1");
            var edge = m.Curves!.Single(c => c.Kind == "area");
            Check(edge is { Label: "F1", Story: "Story1", Edge: 2 } && edge.Points[2][0] == 7000, "curved floor edge 2 of F1");
            Check(m.ReferencePlanes!.Single() is { Label: "RP1", Z: 4500 } && m.ReferencePoints!.Single() is { X: 3000, Y: 3000 }, "reference plane and point");
            Check(m.DimensionLines!.Count == 2 && m.DimensionLines[0].DefaultSystem == "G1" && m.DimensionLines[1].DrawY1 == -1000, "dimension lines");
            Check(m.DevelopedElevations!.Single() is { Name: "Elev1" } d && d.Points.Count == 3, "developed elevation");
            var u = m.UserMeshes!.Single();
            Check(u.Points.Count == 6 && u.Quads.Count == 2 && u.Quads[1].SequenceEqual([2, 5, 6, 3]), "user mesh");
            var unread = string.Join("\n", m.UnparsedLines);
            foreach (var word in new[] { "LINK ", "LINKASSIGN", "CURVEDATA", "AREAUSERMESH", "DIMLINE", "ELEVATION", "REFERENCE" })
                Check(!unread.Contains(word), "left unread: " + word);
        });

        yield return ("etabs objects: written back line for line as ETABS writes them, in its section order, and read again the same", () =>
        {
            var m = E2kReader.Read(Full());
            var text = E2kWriter.Write(m);
            foreach (var line in new[]
            {
                "LINK \"K1\" POINT1 \"Story1\" \"1\" POINT2 \"Story1\" \"2\"",
                "LINKASSIGN \"K1\" PROPERTY \"LinCap\" ANG 30",
                "LINECURVEDATA \"B1\" \"Story2\" CURVETYPE \"Circular Curve\" NUMCURVEPTS 3",
                "LINECURVEDATA \"B1\" \"Story2\" POINT 3 GLOBALX 3000 GLOBALY 7500 GLOBALZ 6000",
                "AREACURVEDATA \"F1\" \"Story1\" EDGENUM 2 POINT 3 GLOBALX 7000 GLOBALY 3000 GLOBALZ 3000",
                "AREAUSERMESH \"F1\" \"Story1\" NUMPOINTS 6 NUMQUADS 2",
                "AREAUSERMESH \"F1\" \"Story1\" QUAD 2 2 5 6 3",
                "REFERENCEPLANE \"G1\" Z 4500 VISIBLE \"Yes\" LABEL \"RP1\"",
                "REFERENCEPOINT \"G1\" X 3000 Y 3000 VISIBLE \"Yes\"",
                "DIMLINE DEFAULTSYSTEM G1",
                "DIMLINE GX1 0 GY1 0 GX2 6000 GY2 0 PX1 0 PY1 -1000 PX2 6000 PY2 -1000",
            }) Check(Has(text, line), "not written: " + line);
            Check(Has(text, "ELEVATION \"Elev1\" PTCOORDS \"0 0 6000 0 6000 6000\"") && text.Contains("\"0  0    6000  0    6000  6000\""), "developed elevation, its points spaced as ETABS spaces them");
            int At(string h) => text.IndexOf("$ " + h + "\n", StringComparison.Ordinal) is var i and >= 0 ? i : text.IndexOf("$ " + h + "\r", StringComparison.Ordinal);
            var order = new[] { "POINT COORDINATES", "LINE CONNECTIVITIES", "AREA CONNECTIVITIES", "LINK CONNECTIVITIES", "POINT ASSIGNS", "LINE ASSIGNS", "LINE CURVE DATA", "AREA ASSIGNS", "AREA CURVE DATA", "LINK ASSIGNS", "LOAD PATTERNS", "DIMENSION LINES", "DEVELOPED ELEVATIONS" };
            for (var i = 1; i < order.Length; i++) Check(At(order[i - 1]) >= 0 && At(order[i - 1]) < At(order[i]), $"{order[i - 1]} comes before {order[i]}");
            var mesh = text.IndexOf("AREAUSERMESH", StringComparison.Ordinal);
            Check(mesh > text.IndexOf("AREAASSIGN  \"F1\"", StringComparison.Ordinal) || mesh > text.IndexOf("AREAASSIGN \"F1\"", StringComparison.Ordinal), "the user mesh follows its floor's assignment");
            // Compared with the header's time left out: a test that clears the pinned time makes it the clock's, and on a slow
            // runner the two writes fall in different seconds (CI flake on the 0.4.116 release PR and PR 927, 2026-12-16).
            static string Body(string e2k) => string.Join("\n", e2k.Split('\n').Skip(e2k.StartsWith("$ File", StringComparison.Ordinal) ? 1 : 0));
            Check(Body(E2kWriter.Write(Again(m))) == Body(text), "written twice, the same");
            Check(ModelFile.ToJson(ModelFile.FromJson(ModelFile.ToJson(m))) == ModelFile.ToJson(m), "the .cpm keeps them");
        });

        yield return ("etabs objects: a units change scales every coordinate, and back again gives the same file", () =>
        {
            var m = E2kReader.Read(Full());
            var mm = E2kWriter.Write(m);
            var metres = ModelUnits.Convert(m, new CsiProMax.Model.Units { Force = "KN", Length = "m", Temperature = "C" });
            Check(metres.Curves!.Single(c => c.Kind == "line").Points[2][1] == 7.5, "curve point in metres");
            Check(metres.UserMeshes![0].Points[4][0] == 6 && metres.ReferencePlanes![0].Z == 4.5 && metres.DimensionLines![1].X2 == 6 && metres.DevelopedElevations![0].Points[2][1] == 6, "the others in metres");
            var back = ModelUnits.Convert(metres, m.Units);
            var again = E2kWriter.Write(back);
            var diff = again.Split('\n').Zip(mm.Split('\n')).FirstOrDefault(p => p.First != p.Second);
            Check(again == mm, $"back to N-mm, the same file: {diff.Second?.Trim()} became {diff.First?.Trim()}");
        });

        yield return ("etabs objects: links drawn, assigned, reversed and deleted in the Engine (no Divide Links on ETABS), and to the .e2k", () =>
        {
            var link = new OfflineEtabs(E2kReader.Read(Sample("etabs23-objects-forms-scratch.e2k")));
            var m = link.Model;
            var made = Run(link, "add_links", new { links = new[] { new[] { 0.0, 0, 0, 6000 } }, stories = new[] { "Story2" }, property = "Link1" })["links"]!.AsArray().Select(x => x!.GetValue<string>()).ToList();
            Check(made.SequenceEqual(["K2"]), "K2 drawn: " + string.Join(",", made));
            Run(link, "assign_links", new { links = new[] { "K2" }, property = "LinCap", angle = 45.0 });
            Check(EtabsObjects.Link(m, "K2") is { Property: "LinCap", Angle: 45 }, "assigned");
            var before = EtabsObjects.Link(m, "K2")!;
            var (i, j) = (before.PointI, before.PointJ);
            Run(link, "edit_links", new { links = new[] { "K2" }, action = "reverse" });
            Check(EtabsObjects.Link(m, "K2") is { } r && r.PointI == j && r.PointJ == i, "reversed");
            // ETABS 23.2's Edit Links has no Divide Links (etabs-objects/misc), so an ETABS model refuses it (Ehab 2026-12-07).
            try { Run(link, "edit_links", new { links = new[] { "K2" }, action = "divide", parts = 3 }); throw new Exception("divided on an ETABS model"); }
            catch (Exception ex) when (ex.Message.Contains("no Divide Links")) { }
            // Said before the links are looked up: the same answer for a link the model does not have (every-option rerun, Ehab 2026-12-07).
            try { Run(link, "edit_links", new { links = new[] { "NO-SUCH-LINK" }, action = "divide", parts = 2 }); throw new Exception("divided on an ETABS model"); }
            catch (Exception ex) when (ex.Message.Contains("no Divide Links")) { }
            Check(EtabsObjects.Links(m).Count == 2, "nothing divided");
            // The Information form's Unique Name (ETABS keeps it as the link's own name; the Label reads N.A.).
            Run(link, "assign_links", new { links = new[] { "K2" }, unique_name = "CPM-NEW" });
            Check(EtabsObjects.Link(m, "CPM-NEW") is { NameInFile: "K2", Property: "LinCap" } && EtabsObjects.Link(m, "K2") is null, "renamed");
            try { Run(link, "assign_links", new { links = new[] { "CPM-NEW" }, unique_name = EtabsObjects.Links(m)[0].Label }); throw new Exception("two links of one name"); }
            catch (Exception ex) when (ex.Message.Contains("already")) { }
            var (steps, no) = (new List<string>(), new List<string>());
            var file = E2kReader.Read(E2kWriter.Write(m)); EtabsObjects.Link(file, "CPM-NEW")!.Label = "K2";
            CsiProMax.ProgramFiles.EdbSave.RefGeometryPlan(file, m, (what, _) => steps.Add(what), no.Add);
            Check(no.Count == 0 && steps.SequenceEqual(["unique name CPM-NEW for link K2"]), "the save only names it: " + string.Join("; ", steps.Concat(no)));
            Run(link, "assign_links", new { links = new[] { "CPM-NEW" }, unique_name = "K2" });
            var text = E2kWriter.Write(m);
            Check(Again(m).Links!.Count == 2 && Has(text, "LINKASSIGN \"K2\" PROPERTY \"LinCap\" ANG 45"), "to the .e2k and back");
            Run(link, "edit_links", new { links = new[] { "K2" }, action = "delete" });
            Check(EtabsObjects.Links(m).Count == 1, "deleted");
            try { Run(link, "add_links", new { links = new[] { new[] { 0.0, 0, 0, 0 } }, stories = new[] { "Story2" } }); throw new Exception("a link with both ends at one joint was drawn"); }
            catch (ToolInputException) { }
        });

        yield return ("etabs objects: a beam made a circular, multilinear or straight line, kept through a story rename and the .e2k", () =>
        {
            var link = new OfflineEtabs(Templates.ConcreteFrame("Curves", [6], [6], 2, 3));
            var m = link.Model;
            var beam = m.LineAssigns.First(a => m.Line(a.Label)!.Kind == LineKind.Beam && a.Story == "Story1");
            var f = Physical.Frames(m).First(x => x.Label == beam.Label && x.Story == "Story1");
            var mid = ((f.I.X + f.J.X) / 2, (f.I.Y + f.J.Y) / 2);
            var (dx, dy) = (-(f.J.Y - f.I.Y) / f.Length, (f.J.X - f.I.X) / f.Length);
            Run(link, "set_curve", new { @object = beam.Label + "@Story1", type = "Circular Curve", through = new[] { new[] { mid.Item1 + dx, mid.Item2 + dy } } });
            var c = EtabsObjects.Curve(m, "line", beam.Label, "Story1", 0)!;
            Check(c.Points.Count == 3 && c.Points.All(p => Math.Abs(p[2] - f.I.Z) < 1e-9), "an arc through three points at the level");
            Check(EtabsObjects.Length(c) > f.Length, "the arc is longer than its chord");
            try { Run(link, "set_curve", new { @object = beam.Label + "@Story1", type = "Circular Curve", through = new[] { new[] { mid.Item1, mid.Item2 } } }); throw new Exception("a straight 'arc' was taken"); }
            catch (ToolInputException) { }
            var text = E2kWriter.Write(m);
            Check(text.Contains("$ LINE CURVE DATA") && Again(m).Curves!.Count == 1, "to the .e2k and back");
            m.Stories.First(x => x.Name == "Story1").Name = "L1";
            foreach (var x in m.LineAssigns.Where(x => x.Story == "Story1")) x.Story = "L1";
            CsiProMax.Model.EtabsObjects.StoriesChanged(m, new Dictionary<string, string> { ["Story1"] = "L1" }, new HashSet<string>());
            Check(m.Curves!.Single().Story == "L1", "follows a story rename");
            Run(link, "set_curve", new { @object = beam.Label + "@L1", type = "Straight Line" });
            Check(m.Curves is null || m.Curves.Count == 0, "straight again: no curve data");
        });

        yield return ("etabs objects: reference points and planes, dimension lines and developed elevations drawn in the Engine", () =>
        {
            var link = new OfflineEtabs(Templates.ConcreteFrame("Refs", [6], [6], 2, 3));
            var m = link.Model;
            Run(link, "set_reference_geometry", new { points = new[] { new { x = 1.0, y = 2.0, visible = true } }, planes = new[] { new { z = 4.5, label = "", visible = true } } });
            Check(m.ReferencePoints!.Single() is { X: 1, Y: 2 } && m.ReferencePlanes!.Single() is { Z: 4.5, Label: "RP1" }, "reference geometry");
            Run(link, "add_dimension_lines", new { lines = new[] { new[] { 0.0, 0, 6, 0 } }, offset = 1.0 });
            var d = m.DimensionLines!.Single(x => x.DefaultSystem is null);
            Check(Math.Abs(d.DrawY1 - 1) < 1e-9 && Math.Abs(d.DrawY2 - 1) < 1e-9, "drawn 1 to the left of the line");
            Run(link, "set_developed_elevation", new { name = "Elev1", points = new[] { new[] { 0.0, 0 }, new[] { 6.0, 0 } } });
            var back = Again(m);
            Check(back.ReferencePoints!.Count == 1 && back.ReferencePlanes!.Count == 1 && back.DimensionLines!.Any(x => x.DefaultSystem is null) && back.DevelopedElevations!.Count == 1, "to the .e2k and back");
            Run(link, "delete_dimension_lines", new { numbers = new[] { 1 } });
            Check(!(m.DimensionLines ?? []).Any(x => x.DefaultSystem is null), "deleted");
        });

        yield return ("etabs objects: floors merged into one with a user mesh and exploded back, to the .e2k between", () =>
        {
            var link = new OfflineEtabs(Templates.ConcreteFrame("Mesh", [6, 6], [6], 1, 3));
            var m = link.Model;
            var floors = m.AreaAssigns.Where(a => m.Area(a.Label)!.Kind == AreaKind.Floor && a.Story == "Story1").Select(a => a.Label + "@Story1").ToList();
            Check(floors.Count == 2, "two floors to merge: " + string.Join(",", floors));
            var merged = Run(link, "user_mesh", new { action = "merge", objects = floors });
            var one = m.AreaAssigns.Where(a => m.Area(a.Label)!.Kind == AreaKind.Floor && a.Story == "Story1").ToList();
            Check(one.Count == 1 && m.UserMeshes!.Single().Quads.Count == 2 && m.Area(one[0].Label)!.PointNames.Count == 6, "one floor, its outline round both, a mesh of two");
            var text = E2kWriter.Write(m);
            Check(text.Contains("AREAUSERMESH") && Again(m).UserMeshes!.Single().Points.Count == 6, "to the .e2k and back");
            Run(link, "user_mesh", new { action = "explode", objects = new[] { one[0].Label + "@Story1" } });
            Check(m.AreaAssigns.Count(a => m.Area(a.Label)!.Kind == AreaKind.Floor && a.Story == "Story1") == 2 && (m.UserMeshes ?? []).Count == 0, "two floors again, no mesh");
        });

        yield return ("etabs objects: Draw > Import User Mesh as Shell Object makes one floor of the slab, TOP and on no diaphragm, whose user mesh is the DXF's faces (UM1, ETABS 23.2 Ultimate 2026-12-14)", () =>
        {
            var link = new OfflineEtabs(Templates.ConcreteFrame("Mesh", [6, 6], [6], 1, 3));
            var m = link.Model;
            var slab = m.ShellSections.First(s => m.AreaAssigns.Any(a => a.Section == s.Name && m.Area(a.Label)!.Kind == AreaKind.Floor)).Name;
            // Convert Current Mesh to User Mesh: a floor of 6 by 5 in four elements, then the same mesh after the floor is another.
            var r0 = Run(link, "user_mesh", new { action = "import", section = slab, faces = new[] { new[] { new[] { 40.0, 0, 0 }, new[] { 46.0, 0, 0 }, new[] { 46.0, 5, 0 }, new[] { 40.0, 5, 0 } } } })["floor"]!.ToString();
            double[][][] Mesh(double x) => (from i in new[] { 0, 1 } from k in new[] { 0, 1 } let a = x + 3 * i let b = 2.5 * k select new[] { new[] { a, b, 0 }, new[] { a + 3, b, 0 }, new[] { a + 3, b + 2.5, 0 }, new[] { a, b + 2.5, 0 } }).ToArray();
            // an older line of the menu answered "no current mesh" before the command was reached (found on RS1P.EDB, 2026-12-31)
            Check(!File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html")).Contains("have no current mesh to convert"), "Convert Current Mesh to User Mesh stops at its old answer");
            Check((int)Run(link, "user_mesh", new { action = "convert", objects = new[] { r0 }, meshes = new[] { Mesh(40) } })["elements"]! == 4, "four elements");
            var own = UserMeshes.Of(link.Model, r0.Split('@')[0], r0.Split('@')[1])!;
            Check(!link.Model.AreaAssigns.Single(a => a.Label + "@" + a.Story == r0).Extra.Any(l => l.Contains("OBJMESHTYPE")), "the floor's own mesh option goes, as ETABS's M1 (2026-12-31)");
            var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            Check(page.Split("case \"convertMesh\"").Length == 1 && page.Contains("if (a === \"convertMesh\") return edxConvertMesh();"), "the menu item starts it");
            Check(own.Points.Count == 9 && own.Quads.Count == 4, $"nine joints and four quads ({own.Points.Count}, {own.Quads.Count})");
            try { Run(link, "user_mesh", new { action = "convert", objects = new[] { r0 }, meshes = new[] { Mesh(41) } }); Check(false, "a mesh of another shape was taken"); } catch (Exception e) when (e.Message.Contains("older shape")) { }
            m.UserMeshes!.Clear(); var before = m.Areas.Count;
            var r = Run(link, "user_mesh", new { action = "import", section = slab, faces = new[] { new[] { new[] { 20.0, 0, 0 }, new[] { 26.0, 0, 0 }, new[] { 26.0, 5, 0 }, new[] { 20.0, 5, 0 } } } });
            var name = r["floor"]!.GetValue<string>().Split('@');
            var assign = m.AreaAssigns.Single(a => a.Label == name[0] && a.Story == name[1]);
            Check(m.Areas.Count == before + 1 && m.Area(name[0])!.Kind == AreaKind.Floor && assign.Section == slab, "one new floor of the slab: " + string.Join(" ", assign.Extra));
            Check(string.IsNullOrEmpty(assign.Diaphragm) && CsiProMax.Model.PropertyDefs.Value(assign.Extra, "CARDINALPOINT") is null or "\"TOP\"" or "TOP", "TOP and no diaphragm: " + assign.Diaphragm + " " + string.Join(" ", assign.Extra));
            var mesh = m.UserMeshes!.Single(u => u.Label == name[0]);
            Check(mesh.Points.Count == 4 && mesh.Quads.Count == 1, "a mesh of 4 points and 1 quad, as UM1");
            Check(E2kWriter.Write(m).Contains("AREAUSERMESH"), "to the .e2k");
        });

        yield return ("etabs objects: File > Import > .DXF File of Floor Plan and of 3D Model, as ETABS 23.2 Ultimate's FP1 and 3D1 (2026-12-14): a line is a beam at point 8 (a second frame when it lies on a beam), a closed polyline is a TOP floor on no diaphragm, 3D base joints restrained", () =>
        {
            var link = new OfflineEtabs(Templates.ConcreteFrame("Dxf", [6, 6], [6], 2, 3));
            var m = link.Model;
            var slab = m.ShellSections.First(s => m.AreaAssigns.Any(a => a.Section == s.Name && m.Area(a.Label)!.Kind == AreaKind.Floor)).Name;
            var top = m.Stories.Last();
            var onB = m.LineAssigns.First(x => x.Story == top.Name && m.Lines.Find(l => l.Label == x.Label)!.Kind == LineKind.Beam);
            var beam = m.FrameSections.First(f => f.Name != onB.Section).Name;
            var zTop = m.Elevation(m.Stories.Count - 1);
            var lines = m.LineAssigns.Count;
            var bl = m.Lines.Find(l => l.Label == onB.Label)!;
            var (pi, pj) = (m.Points.Find(p => p.Name == bl.PointI)!, m.Points.Find(p => p.Name == bl.PointJ)!);
            Run(link, "add_dxf_model", new { kind = "plan", frames = new[] { new[] { pi.X, pi.Y, zTop, pj.X, pj.Y, zTop } }, areas = Array.Empty<double[][]>(), beam, column = beam, brace = beam, floor = slab });
            Check(m.LineAssigns.Count == lines && onB.Section != beam && onB.Seconds is [var second] && second.Section == beam && CsiProMax.Model.PropertyDefs.Value(second.Extra, "CARDINALPT") == "8",
                "a line on a beam is a second frame on it, the beam unchanged (FP1: a second frame on B1 under its label)");
            var again = E2kReader.Read(E2kWriter.Write(m)).LineAssigns.First(x => x.Label == onB.Label && x.Story == onB.Story);
            Check(again.Section == onB.Section && again.Seconds is [var read] && read.Section == beam, "both frames through the .e2k");
            Run(link, "add_dxf_model", new { kind = "plan", frames = new[] { new[] { pj.X, pj.Y, zTop, pi.X, pi.Y, zTop } }, areas = Array.Empty<double[][]>(), beam, column = beam, brace = beam, floor = slab });
            Check(onB.Seconds is [{ Turned: false }, { Turned: true }], "a line drawn the other way along a beam is a second frame marked so");
            var r0 = Run(link, "add_dxf_model", new { kind = "plan", frames = new[] { new[] { 20.0, 0, zTop, 26.0, 0, zTop } }, areas = Array.Empty<double[][]>(), beam, column = beam, brace = beam, floor = slab });
            var nb = m.LineAssigns.Last();
            Check(m.LineAssigns.Count == lines + 1 && nb.Story == top.Name && nb.Section == beam && CsiProMax.Model.PropertyDefs.Value(nb.Extra, "CARDINALPT") == "8", "a new beam of the section at point 8, as in FP1: " + string.Join(" ", nb.Extra.SelectMany(x => x)));
            var points = m.Points.Count;
            var r = Run(link, "add_dxf_model", new { kind = "3d", frames = Array.Empty<double[]>(), areas = new[] { new[] { new[] { 30.0, 0, 0 }, new[] { 36.0, 0, 0 }, new[] { 36.0, 5, 0 }, new[] { 30.0, 5, 0 } } }, beam, column = beam, brace = beam, floor = slab });
            var made = r["objects"]!.AsArray().Select(x => x!.GetValue<string>().Split('@')).Single();
            var a = m.AreaAssigns.Single(x => x.Label == made[0] && x.Story == made[1]);
            Check(m.Points.Count == points + 4, "four new joints");
            Check(m.Area(made[0])!.Kind == AreaKind.Floor && a.Section == slab && string.IsNullOrEmpty(a.Diaphragm) && made[1] == m.Base.Name, "a floor of the slab at the base on no diaphragm");
            var corners = m.Area(made[0])!.PointNames;
            Check(corners.All(p => m.PointAssigns.Any(x => x.Point == p && x.Story == m.Base.Name && x.Restraint == "UX UY UZ")), "the new base joints restrained UX UY UZ, as 3D1's points 10 and 11");
        });

        // SAP2000's and SAFE's File > Import of a drawing said it was ETABS's own on OK (found 2026-12-31).
        yield return ("etabs objects: a drawing's lines and areas come into a SAP2000 and a SAFE model too, SAP2000's as plain objects without ETABS's supports", () =>
        {
            foreach (var target in new[] { "sap2000", "safe" })
            {
                var link = new OfflineEtabs(Templates.ConcreteFrame("Dxf", [6, 6], [6], 1, 3)); var m = link.Model; m.Target = target;
                var beam = m.FrameSections[0].Name; var slab = m.ShellSections.First(s => m.AreaAssigns.Any(a => a.Section == s.Name && m.Area(a.Label)!.Kind == AreaKind.Floor)).Name;
                var (lines, areas, z, supports) = (m.LineAssigns.Count, m.AreaAssigns.Count, m.Elevation(1), m.PointAssigns.Count(x => x.Restraint is { Length: > 0 }));
                Run(link, "add_dxf_model", new { kind = target == "safe" ? "plan" : "3d", frames = new[] { new[] { 20.0, 0, z, 26.0, 0, z }, new[] { 20.0, 0, 0, 20.0, 0, z } }, areas = new[] { new[] { new[] { 20.0, 0, z }, new[] { 26.0, 0, z }, new[] { 26.0, 5, z }, new[] { 20.0, 5, z } } }, beam, column = beam, brace = beam, floor = slab });
                Check(m.LineAssigns.Count == lines + 2 && m.AreaAssigns.Count == areas + 1, $"{target}: two frames and an area");
                Check(m.PointAssigns.Count(x => x.Restraint is { Length: > 0 }) == supports, $"{target}: no support made");
            }
        });

        // SAP2000 has no stories: a file with two Z grid lines refused every frame drawn, imported, moved, copied or trimmed between them
        // (one SAP2000 file with each of the new tools used once, 2026-12-31).
        yield return ("etabs objects: a SAP2000 model's frames and areas go in, move, copy, reshape and trim at any height; ETABS's and SAFE's hang under the story above", () =>
        {
            var link = new OfflineEtabs(Templates.ConcreteFrame("Any", [6, 6], [6], 1, 3)); var m = link.Model; m.Target = "sap2000";
            var beam = m.FrameSections[0].Name; var slab = m.ShellSections.First(s => m.AreaAssigns.Any(a => a.Section == s.Name && m.Area(a.Label)!.Kind == AreaKind.Floor)).Name;
            double[] Ends(string name) { var f = Physical.Frames(m).Single(x => x.Label + "@" + x.Story == name); return [f.I.X, f.I.Y, f.I.Z, f.J.X, f.J.Y, f.J.Z]; }
            void At(string name, string what, params double[] want) { var got = Ends(name); Check(got.Zip(want).All(p => Math.Abs(p.First - p.Second) < 1e-6), $"{what}: {string.Join(" ", got)}"); }
            var r = Run(link, "add_dxf_model", new { kind = "3d", frames = new[] { new[] { 20.0, 0, 1.2, 26.0, 0, 1.2 }, new[] { 20.0, 0, 0, 20.0, 0, 1.2 }, new[] { 23.0, -1, 1.2, 23.0, 2, 1.2 } },
                areas = new[] { new[] { new[] { 20.0, 0, 1.2 }, new[] { 26.0, 0, 1.2 }, new[] { 26.0, 5, 1.2 } } }, beam, column = beam, brace = beam, floor = slab })["objects"]!.AsArray().Select(x => x!.GetValue<string>()).ToList();
            At(r[0], "a beam between two levels", 20, 0, 1.2, 26, 0, 1.2); At(r[1], "a column up to it", 20, 0, 0, 20, 0, 1.2);
            Check(m.Line(r[1].Split('@')[0])!.Kind == LineKind.Column && m.Line(r[0].Split('@')[0])!.Kind == LineKind.Beam && r.Count == 4, "a column, a beam and an area");
            Run(link, "align_joints", new { mode = "trim", objects = new[] { r[2], r[0] }, ends = new[] { new[] { 23.0, 2, 1.2 } } });
            At(r[2], "trimmed at the beam", 23, -1, 1.2, 23, 0, 1.2);
            var up = Run(link, "replicate_objects", new { objects = new[] { r[1] }, mode = "linear", number = 1, dx = 1.0, dy = 0.0, dz = 4.0 })["made"]![0]!.GetValue<string>();
            At(up, "a copy above the top level", 21, 0, 4, 21, 0, 5.2);
            var moved = Run(link, "move_objects", new { objects = new[] { r[0] }, dx = 0.0, dy = 1.0, dz = 0.5 })["moved"]![0]!.GetValue<string>();
            At(moved, "moved up by half a metre", 20, 1, 1.7, 26, 1, 1.7);
            var e = new OfflineEtabs(Templates.ConcreteFrame("Story", [6, 6], [6], 1, 3)); var said = "";
            try { Run(e, "add_frames_by_points", new { frames = new[] { new[] { 20.0, 0, 1.2, 26.0, 0, 1.2 } }, section = beam }); } catch (Exception x) { said = x.Message; }
            Check(said == "" && e.Model.Points.Count(p => Math.Abs(p.Below - 1.8) < 1e-9) == 2, "an ETABS frame between two levels hangs under the one above (F11 of refused-5): " + said);
            e = new OfflineEtabs(Templates.ConcreteFrame("Story", [6, 6], [6], 1, 3)); e.Model.Target = ProgramOptions.Safe;
            try { Run(e, "add_frames_by_points", new { frames = new[] { new[] { 20.0, 0, 1.2, 26.0, 0, 1.2 } }, section = beam }); } catch (Exception x) { said = x.Message; }
            Check(said == "" && e.Model.Points.Count(p => Math.Abs(p.Below - 1.8) < 1e-9) == 2, "SAFE's is taken to hang there too (Ahmed 2027-01-01; docs/NOT-PROVEN.md): " + said);
            Check(SapFunctions.KindOf("Function - Time History - Matched to Response Spectrum") == "history", "a matched time history is a time history");
        });

        yield return ("etabs objects: a wall stack is walls on each story in a Wallstack group; cladding is null walls round the floors", () =>
        {
            var link = new OfflineEtabs(Templates.ConcreteFrame("Stack", [6, 6], [6], 2, 3));
            var m = link.Model;
            var r = Run(link, "add_wall_stack", new { shape = "C", at = new[] { 3.0, 3.0 }, fields = new Dictionary<string, object> { ["LY"] = 3, ["LX"] = 2, ["T1"] = 250, ["T2"] = 250 } });
            Check(r["walls"]!.AsArray().Count == 6 && r["group"]!.GetValue<string>() == "Wallstack1", "three walls on two stories, group Wallstack1");
            Check(m.ShellSections.Single(x => x.Name == r["sections"]![0]!.GetValue<string>()).Thickness == 0.25, "a 250 mm wall section in a model in m");
            Check(GroupDefs.Groups(m).Single(g => g.Name == "Wallstack1").Members.Count == 6, "the group holds them");
            var text = E2kWriter.Write(m);
            Check(text.Contains("GROUP \"Wallstack1\""), "the group goes to the .e2k");
            var before = m.AreaAssigns.Count;
            var c = Run(link, "auto_draw_cladding", new { use = "floors" });
            var n = c["panels"]!.GetValue<int>();
            Check(n == 12 && m.AreaAssigns.Count == before + 12, "six outside edges on two stories: " + n);
            Check(m.AreaAssigns.Skip(before).All(a => a.Section == "None"), "null panels");
            Check(Run(link, "auto_draw_cladding", new { use = "floors" })["panels"]!.GetValue<int>() == 0, "not made twice");
        });

        // Draw > Draw Wall Stacks, each of the 18 shapes with the New Wall Stack form's defaults, clicked where Ahmed
        // clicked them on ETABS 23.2 (2026-12-04): shapes 1 to 16 at A1, B1, ... D4 of etabs23-wallstacks-forms-scratch.e2k,
        // 17 and 18 at A1 and B1 of etabs23-wallstacks2-forms-scratch.e2k (grid 0/10/20/30 m, Story1 and Story2 3 m, N-mm).
        // Each is drawn on the base model (the export without its stacks) after the stacks ETABS drew before it, and its
        // panels, joints, sections, pier label, group and supports must be what ETABS wrote.
        foreach (var (file, keys) in new[] { ("etabs23-wallstacks-forms-scratch.e2k", WallStacks.Shapes.Take(16).ToList()), ("etabs23-wallstacks2-forms-scratch.e2k", WallStacks.Shapes.Skip(16).ToList()) })
            for (var k = 0; k < keys.Count; k++)
            {
                var (n, upTo) = (k, keys.Take(k + 1).ToList());
                yield return ($"etabs objects: wall stack {keys[n].Number} {keys[n].Name} ({keys[n].Key}) with its defaults is what ETABS 23.2 drew", () =>
                {
                    var captured = E2kReader.Read(Sample(file));
                    var m = StackBase(Sample(file));
                    for (var i = 0; i < upTo.Count; i++)
                    {
                        var r = WallStacks.Add(m, upTo[i].Key, 10000 * (i % 4), 10000 * (i / 4), 0, null, null, null, false, false);
                        Check(r.Group == "Wallstack" + (i + 1), "group " + r.Group);
                    }
                    var group = "Wallstack" + (n + 1);
                    var (want, got) = (StackLines(captured, group), StackLines(Again(m), group));
                    Check(want.Count >= 3 && want.Any(l => l.StartsWith("support", StringComparison.Ordinal)), "the capture has the stack's panels and supports");
                    var diff = want.Except(got).Take(6).Select(x => "ETABS: " + x).Concat(got.Except(want).Take(6).Select(x => "made: " + x)).ToList();
                    Check(want.SequenceEqual(got), $"{group} differs from ETABS 23.2 ({want.Count} lines, {got.Count} made):\n" + string.Join("\n", diff.Count > 0 ? diff : ["(same lines, another order)"]));
                });
            }

        yield return ("etabs objects: the 16 wall stacks drawn as ETABS 23.2 drew them give its own .e2k lines, joint names and all, on a German Windows too", () =>
        {
            var culture = System.Globalization.CultureInfo.CurrentCulture;
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE"); // 8612.5, never 8612,5
            try
            {
                foreach (var (file, count) in new[] { ("etabs23-wallstacks-forms-scratch.e2k", 16), ("etabs23-wallstacks2-forms-scratch.e2k", 2) })
                {
                    var m = StackBase(Sample(file));
                    var shapes = WallStacks.Shapes.Skip(count == 16 ? 0 : 16).Take(count).ToList();
                    for (var i = 0; i < count; i++) WallStacks.Add(m, shapes[i].Key, 10000 * (i % 4), 10000 * (i / 4), 0, null, null, null, false, false);
                    var (want, got) = (Sample(file).Replace("\r", "").Split('\n'), E2kWriter.Write(m).Replace("\r", "").Split('\n'));
                    string Squash(string l) => System.Text.RegularExpressions.Regex.Replace(l.Trim(), @"\s+", " ");
                    foreach (var head in new[] { "$ WALL PROPERTIES", "$ PIER/SPANDREL NAMES", "$ POINT COORDINATES", "$ AREA CONNECTIVITIES", "$ GROUPS", "$ POINT ASSIGNS", "$ AREA ASSIGNS" })
                    {
                        List<string> Part(string[] lines) => lines.SkipWhile(l => l.Trim() != head).Skip(1).TakeWhile(l => !l.StartsWith('$')).Select(Squash).Where(l => l.Length > 0).ToList();
                        var (a, b) = (Part(want), Part(got));
                        var at = Enumerable.Range(0, Math.Min(a.Count, b.Count)).FirstOrDefault(i => a[i] != b[i], -1);
                        Check(a.SequenceEqual(b), $"{file} {head}: {a.Count} lines from ETABS, {b.Count} made; first difference: " + (at >= 0 ? $"ETABS '{a[at]}', made '{b[at]}'" : "one is longer"));
                    }
                }
            }
            finally { System.Globalization.CultureInfo.CurrentCulture = culture; }
        });

        yield return ("etabs objects: a wall stack turned, mirrored, on part of the building, and its fields checked", () =>
        {
            var m = StackBase(Sample("etabs23-wallstacks-forms-scratch.e2k"));
            var r = WallStacks.Add(m, "L", 5000, 5000, 90, new Dictionary<string, double> { ["LX"] = 2, ["LY"] = 4 }, "Story2", "Story2", false, false);
            Check(r.Walls.All(w => w.EndsWith("@Story2")) && r.Walls.Count == 2, "only on Story2: " + string.Join(",", r.Walls));
            Check(!m.PointAssigns.Any(), "no supports: the stack does not reach the base");
            // L-Shaped Wall with LX 2, LY 4, T 300: the corner at (-(2000 - 150) / 2, -(4000 + 150) / 2) = (-925, -2075), turned 90 degrees.
            var corner = m.Point(m.Area(r.Walls[0].Split('@')[0])!.PointNames[0])!;
            Check(Math.Abs(corner.X - (5000 + 2075)) < 1e-6 && Math.Abs(corner.Y - (5000 - 925)) < 1e-6, $"corner turned: {corner.X}, {corner.Y}");
            // Mirror About 3 turns it over its 3 axis: the default L's corner (-1575, -1725) goes to (+1575, -1725).
            var m3 = WallStacks.Add(m, "L", 20000, 20000, 0, null, "Story1", "Story1", false, true);
            var c3 = m.Point(m.Area(m3.Walls[0].Split('@')[0])!.PointNames[0])!;
            Check(Math.Abs(c3.X - 21575) < 1e-6 && Math.Abs(c3.Y - 18275) < 1e-6 && m.PointAssigns.Count == 3, $"mirrored about 3: {c3.X}, {c3.Y}; supports at its three base joints");
            Check(WallStacks.Layout("straight", new Dictionary<string, double> { ["L"] = 5 }).Single() is { Ax: -2500, Bx: 2500 }, "a 5 m straight wall from -2500 to 2500 mm");
            foreach (var (shape, fields, why) in new[]
            {
                ("opening", new Dictionary<string, double> { ["L1"] = 3, ["L2"] = 2 }, "the piers longer than the wall"),
                ("straight", new Dictionary<string, double> { ["L"] = 0 }, "a length of 0"),
                ("straight", new Dictionary<string, double> { ["B"] = 2 }, "a field the shape has not"),
                ("multi-cell", new Dictionary<string, double> { ["N"] = 1.5 }, "half a core"),
            })
            {
                var threw = false;
                try { WallStacks.Layout(shape, fields); } catch (ArgumentException) { threw = true; }
                Check(threw, "refused: " + why);
            }
            // Three cores in one row: four cross walls, three openings.
            var three = WallStacks.Layout("multi-cell", new Dictionary<string, double> { ["N"] = 3 });
            Check(three.Count(w => w.Opening is not null) == 3 && three.Count(w => w.Ax == w.Bx) == 4, "three cores");
            var link = new OfflineEtabs(m);
            var shapes = (JsonArray)((JsonObject)EtabsObjectTools.All.Single(x => x.Name == "wall_stack_shapes").Invoke(JsonDocument.Parse("{}").RootElement, link))["shapes"]!;
            Check(shapes.Count == 18 && shapes[16]!["fields"]!.AsArray().Count == 12, "18 shapes, C-Shaped Wall Zones with 12 fields");
            var schema = JsonNode.Parse(EtabsObjectTools.All.Single(x => x.Name == "add_wall_stack").Schema)!["properties"]!["shape"]!["enum"]!.AsArray().Select(x => x!.GetValue<string>());
            Check(schema.SequenceEqual(WallStacks.Shapes.Select(x => x.Key).Append(WallStacks.General.Key)), "add_wall_stack offers every shape by its key");
            // General Wall Section: the walls drawn in the Custom Wall Section editor (pictures wall-stack-paste/1-*, 2026-12-31).
            var stories = m.Stories.Count - 1;
            var drawn = (JsonObject)EtabsObjectTools.All.Single(x => x.Name == "add_wall_stack").Invoke(JsonDocument.Parse("""{"shape":"general","at":[40000,40000],"walls":[[-0.5,0,0.5,0,300],[0.5,0,0.5,2,250]]}""").RootElement, link);
            Check(drawn["walls"]!.AsArray().Count == 2 * stories && drawn["sections"]!.AsArray().Count == 2, "two drawn walls on each story, a section for each thickness: " + drawn.ToJsonString());
            var g = link.Model.Area(drawn["walls"]![0]!.GetValue<string>().Split('@')[0])!;
            Check(Math.Abs(link.Model.Point(g.PointNames[0])!.X - 39500) < 1e-6 && Math.Abs(link.Model.Point(g.PointNames[1])!.X - 40500) < 1e-6, "the first wall runs from -0.5 m to 0.5 m of the point clicked");
            foreach (var none in new[] { """{"shape":"general","at":[0,0]}""", """{"shape":"general","at":[0,0],"walls":[[0,0,0,0,300]]}""", """{"shape":"L","at":[0,0],"walls":[[0,0,1,0,300]]}""" })
            {
                var refused = false;
                try { EtabsObjectTools.All.Single(x => x.Name == "add_wall_stack").Invoke(JsonDocument.Parse(none).RootElement, link); } catch (ToolInputException) { refused = true; }
                Check(refused, "refused: " + none);
            }
            var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            foreach (var part in new[] { "dialog(\"Custom Wall Section\"", "Mirror About 2", "b.dataset.ws === \"general\"", "walls: w.legs" }) Check(page.Contains(part, StringComparison.Ordinal), "the page's editor: " + part);
        });

        yield return ("etabs objects: a curved wall is written as ETABS 23.2 writes it, bottom edge 1 and top edge 3 reversed; multilinear, spline and Bezier beams read and written", () =>
        {
            // Captured on Ahmed's PC 2026-12-04 (scratch2.e2k): Wall Object Curve Data [W1 | Circular | 3 | 13.5].
            var link = new OfflineEtabs(E2kReader.Read(Sample("etabs23-objects-forms-scratch.e2k")));
            var m = link.Model;
            m.AddWallSection("Wall1", "4000Psi", 250);
            var w = m.AddWall(0, 12000, 6000, 12000, "Story1", "Wall1");
            Run(link, "set_curve", new { @object = w.Label + "@Story1", type = "Circular Curve", through = new[] { new[] { 3000.0, 13500 } } });
            var text = E2kWriter.Write(m);
            var l = w.Label;
            foreach (var line in new[]
            {
                $"AREACURVEDATA \"{l}\" \"Story1\" EDGENUM 1 CURVETYPE \"Circular Curve\" NUMCURVEPTS 3",
                $"AREACURVEDATA \"{l}\" \"Story1\" EDGENUM 1 POINT 1 GLOBALX 0 GLOBALY 12000 GLOBALZ 0",
                $"AREACURVEDATA \"{l}\" \"Story1\" EDGENUM 1 POINT 2 GLOBALX 6000 GLOBALY 12000 GLOBALZ 0",
                $"AREACURVEDATA \"{l}\" \"Story1\" EDGENUM 1 POINT 3 GLOBALX 3000 GLOBALY 13500 GLOBALZ 0",
                $"AREACURVEDATA \"{l}\" \"Story1\" EDGENUM 3 CURVETYPE \"Circular Curve\" NUMCURVEPTS 3",
                $"AREACURVEDATA \"{l}\" \"Story1\" EDGENUM 3 POINT 1 GLOBALX 6000 GLOBALY 12000 GLOBALZ 3000",
                $"AREACURVEDATA \"{l}\" \"Story1\" EDGENUM 3 POINT 2 GLOBALX 0 GLOBALY 12000 GLOBALZ 3000",
                $"AREACURVEDATA \"{l}\" \"Story1\" EDGENUM 3 POINT 3 GLOBALX 3000 GLOBALY 13500 GLOBALZ 3000",
            }) Check(Has(text, line), "not written as ETABS writes it: " + line);
            Run(link, "set_curve", new { @object = l + "@Story1", type = "Straight Line" });
            Check(!(m.Curves ?? []).Any(c => c.Label == l), "straight again: both edges' curves gone");

            const string beams = """
  LINECURVEDATA  "B1"  "Story2"  CURVETYPE "Multilinear Curve"  NUMCURVEPTS 4
  LINECURVEDATA  "B1"  "Story2"  POINT 1  GLOBALX 0  GLOBALY 6000  GLOBALZ 6000
  LINECURVEDATA  "B1"  "Story2"  POINT 2  GLOBALX 2000  GLOBALY 7000  GLOBALZ 6000
  LINECURVEDATA  "B1"  "Story2"  POINT 3  GLOBALX 4000  GLOBALY 7000  GLOBALZ 6000
  LINECURVEDATA  "B1"  "Story2"  POINT 4  GLOBALX 6000  GLOBALY 6000  GLOBALZ 6000
""";
            foreach (var (type, head) in new[] { ("Multilinear Curve", ""), ("Spline Curve", "  TENSION 0"), ("Bezier Curve", "") })
            {
                var src = Sample("etabs23-objects-forms-scratch.e2k");
                var a = src.IndexOf("  LINECURVEDATA", StringComparison.Ordinal); var b = src.IndexOf("\n\n$ LINK ASSIGNS", StringComparison.Ordinal);
                if (b < 0) b = src.IndexOf("\r\n\r\n$ LINK ASSIGNS", StringComparison.Ordinal);
                var body = beams.Replace("Multilinear Curve\"  NUMCURVEPTS 4", type + "\"  NUMCURVEPTS 4" + head);
                var mm = E2kReader.Read(src[..a] + body + src[b..]);
                var c = mm.Curves!.Single();
                Check(c.Type == type && c.Points.Count == 4 && (type != "Spline Curve" || c.Extra.SequenceEqual(["TENSION", "0"])), type + " read");
                var poly = EtabsObjects.Polyline(c);
                Check(poly[0].SequenceEqual(c.Points[0]) && poly[^1].SequenceEqual(c.Points[^1]), type + " drawn from I to J");
                var outText = E2kWriter.Write(mm);
                Check(Has(outText, $"LINECURVEDATA \"B1\" \"Story2\" CURVETYPE \"{type}\" NUMCURVEPTS 4" + head.Replace("  ", " ")), type + " written: " + string.Join(" | ", outText.Split('\n').Where(x => x.Contains("CURVETYPE"))));
            }
        });

        yield return ("etabs objects: Auto Draw Cladding with floors, beams and columns writes the null areas, assignments and groups ETABS 23.2 wrote", () =>
        {
            // samples/etabs23-cladding-*.e2k: ETABS 23.2's own exports before and after each run (Ahmed's PC 2026-12-04).
            static string Norm(string l) => System.Text.RegularExpressions.Regex.Replace(l.Trim(), @"\s+", " ");
            static List<string> Of(string text, Func<string, bool> keep) => text.Split('\n').Select(Norm).Where(keep).ToList();
            static bool Ours(string l) => System.Text.RegularExpressions.Regex.IsMatch(l, @"^(AREA|AREAASSIGN|GROUP) ""(A\d+|Cladding -A\d+)""");
            foreach (var (use, file) in new[] { ("floors", "floors"), ("beams", "beams"), ("columns", "columns") })
            {
                var m = E2kReader.Read(Sample("etabs23-cladding-base-forms-scratch.e2k"));
                Cladding.Draw(m, use, null);
                var got = Of(E2kWriter.Write(m), Ours);
                var want = Of(Sample($"etabs23-cladding-{file}-forms-scratch.e2k"), Ours);
                Check(got.SequenceEqual(want), $"Use {use}: first difference at {got.Zip(want).TakeWhile(x => x.First == x.Second).Count()}: {got.Zip(want).SkipWhile(x => x.First == x.Second).Select(x => x.First + " <> " + x.Second).FirstOrDefault()}; only ours: {string.Join(" | ", got.Except(want))}; only ETABS: {string.Join(" | ", want.Except(got))}; counts {got.Count}/{want.Count}");
                var back = E2kReader.Read(Sample($"etabs23-cladding-{file}-forms-scratch.e2k"));
                Check(back.Areas.Count(a => a.Kind == AreaKind.Null) == (use == "columns" ? 4 : 6), "ETABS's null areas are read as null areas");
            }
        });

        yield return ("etabs objects: Quick Draw Area Around Point gives the floor ETABS 23.2 gave: square to the axes, the local axis as ANG", () =>
        {
            // pc-captures/etabs-objects/quick-area: X 2000, Y 1000 at (3000, 3000), Story2; Local Axis 30 adds ANG 30 only.
            var link = new OfflineEtabs(E2kReader.Read(Full()));
            var m = link.Model;
            var made = Run(link, "quick_area_around_point", new { at = new[] { 3000.0, 3000 }, x = 2000.0, y = 1000.0, angle = 30.0, stories = new[] { "Story2" }, section = "Slab1" })["floors"]!.AsArray();
            var label = made[0]!.GetValue<string>().Split('@')[0];
            var corners = Physical.Areas(m).Single(a => a.Label == label).Corners.Select(c => (c.X, c.Y)).ToList();
            Check(corners.SequenceEqual([(2000.0, 2500.0), (4000.0, 2500.0), (4000.0, 3500.0), (2000.0, 3500.0)]), "the corners ETABS drew: " + string.Join(" ", corners));
            Check(Has(E2kWriter.Write(m), $"AREAASSIGN \"{label}\" \"Story2\" SECTION \"Slab1\" ANG 30 OBJMESHTYPE \"DEFAULT\" ADDRESTRAINT \"No\" CARDINALPOINT \"TOP\" TRANSFORMSTIFFNESSFOROFFSETS \"No\""), "the assignment as ETABS wrote it");
        });

        yield return ("etabs objects: Quick Draw Area Around Point's Trim at Slab Edges? Yes cuts the rectangle back to the floor under the point", () =>
        {
            // Picture Draw/Properties of Object/Quick Draw Area Around Point (Ahmed's PC 2026-11-27): Trim at Slab Edges? Yes.
            // A 4000 x 4000 floor far from the model's own; a 2000 x 2000 area round a point 500 in from its right edge is
            // cut at that edge; with trim off, or round a point on no floor, the whole rectangle is drawn.
            var link = new OfflineEtabs(E2kReader.Read(Full()));
            var m = link.Model;
            m.AddSlab([(100000.0, 100000.0), (104000.0, 100000.0), (104000.0, 104000.0), (100000.0, 104000.0)], "Story2", "Slab1");
            List<(double, double)> Corners(object args)
            {
                var label = Run(link, "quick_area_around_point", args)["floors"]!.AsArray()[0]!.GetValue<string>().Split('@')[0];
                return Physical.Areas(m).Single(a => a.Label == label && a.Story == "Story2").Corners.Select(c => (c.X, c.Y)).OrderBy(c => c.X).ThenBy(c => c.Y).ToList();
            }
            var cut = Corners(new { at = new[] { 103500.0, 102000 }, x = 2000.0, y = 2000.0, stories = new[] { "Story2" }, section = "Slab1", trim = true });
            Check(cut.SequenceEqual([(102500.0, 101000.0), (102500.0, 103000.0), (104000.0, 101000.0), (104000.0, 103000.0)]), "trimmed: " + string.Join(" ", cut));
            var whole = Corners(new { at = new[] { 103500.0, 102000 }, x = 2000.0, y = 2000.0, stories = new[] { "Story2" }, section = "Slab1", trim = false });
            Check(whole.SequenceEqual([(102500.0, 101000.0), (102500.0, 103000.0), (104500.0, 101000.0), (104500.0, 103000.0)]), "not trimmed: " + string.Join(" ", whole));
            var off = Corners(new { at = new[] { 200000.0, 200000 }, x = 2000.0, y = 2000.0, stories = new[] { "Story2" }, section = "Slab1", trim = true });
            Check(off.SequenceEqual([(199000.0, 199000.0), (199000.0, 201000.0), (201000.0, 199000.0), (201000.0, 201000.0)]), "on no floor: " + string.Join(" ", off));
        });

        yield return ("etabs objects: a link is copied, replicated by story and moved as Edit does, alone or beside a frame", () =>
        {
            // ETABS 23.2 has Cut and Copy on with only a link selected (Edit/edit-links-reverse.jpg, Ahmed 2026-12-22).
            var link = new OfflineEtabs(E2kReader.Read(Sample("etabs23-objects-forms-scratch.e2k")));
            var m = link.Model;
            Run(link, "add_links", new { links = new[] { new[] { 0.0, 0, 0, 6000 } }, stories = new[] { "Story2" }, property = "Link1" });
            Run(link, "assign_links", new { links = new[] { "K2" }, angle = 45.0 });
            (double[] I, double[] J) At(string k) => EtabsObjects.Ends(m, EtabsObjects.Link(m, k)!)!.Value;
            var from = At("K2");
            var made = Run(link, "replicate_objects", new { objects = Array.Empty<string>(), links = new[] { "K2" }, mode = "linear", dx = 1500.0, dy = 0.0, dz = 0.0, number = 2 })["links"]!.AsArray().Select(x => x!.GetValue<string>()).ToList();
            Check(made.SequenceEqual(["K3", "K4"]), "two copies: " + string.Join(",", made));
            Check(At("K4").I[0] == from.I[0] + 3000 && At("K4").J[1] == from.J[1] && EtabsObjects.Link(m, "K4") is { Property: "Link1", Angle: 45 }, "the second copy is 3000 along X, with the property and angle");
            var down = Run(link, "replicate_objects", new { links = new[] { "K2" }, mode = "story", stories = new[] { "Story1" }, skip = new[] { "Links:Local Axes" } })["links"]!.AsArray()[0]!.GetValue<string>();
            Check(EtabsObjects.Link(m, down) is { StoryI: "Story1", StoryJ: "Story1", Angle: 0, Property: "Link1" }, "on Story1, without its angle");
            var count = EtabsObjects.Links(m).Count;
            Run(link, "move_objects", new { links = new[] { "K2" }, dx = 0.0, dy = 500.0, dz = 0.0 });
            Check(EtabsObjects.Links(m).Count == count && At("K2").I[1] == from.I[1] + 500 && EtabsObjects.Link(m, "K2")!.Angle == 45, "moved, the same link");
            var beam = m.AddBeam(0, 9000, 6000, 9000, "Story2", m.FrameSections.Select(f => f.Name).FirstOrDefault() ?? "None");
            var both = Run(link, "replicate_objects", new { objects = new[] { beam.Label + "@Story2" }, links = new[] { "K2" }, mode = "linear", dx = 20000.0 });
            Check(both["made"]!.AsArray().Count == 1 && both["links"]!.AsArray().Count == 1, "a frame and a link together");
            try { Run(link, "replicate_objects", new { links = new[] { "K2" }, mode = "linear" }); throw new Exception("copied over"); }
            catch (Exception ex) when (ex.Message.Contains("onto itself")) { }
            Check(EtabsObjects.Links(E2kReader.Read(E2kWriter.Write(m))).Count == EtabsObjects.Links(m).Count, "all in the .e2k");
        });

        yield return ("etabs objects: the PC's own plug-ins and cores, for Tools > Add/Show Plugins and the thread count forms", () =>
        {
            var root = Path.Combine(Path.GetTempPath(), "cpm-pc-info-" + Guid.NewGuid().ToString("N"));
            var dll = Path.Combine(root, "CsiProMaxPlugin.dll");
            var own = Path.Combine(root, "programs", "ETABS 23", "BucklingFEMTool", "BucklingFEM.dll");
            Directory.CreateDirectory(Path.GetDirectoryName(own)!);
            Directory.CreateDirectory(Path.Combine(root, "ETABS 22"));
            Directory.CreateDirectory(Path.Combine(root, "ETABS 23"));
            try
            {
                File.WriteAllText(dll, "");
                File.WriteAllText(Path.Combine(root, "ETABS 22", "ETABS.ini"), "[PlugIn]\r\n NumberPlugIns=1\r\n PlugInName=Old\r\n PlugInMenuText=Old\r\n PlugInPath=C:\\old.dll\r\n");
                File.WriteAllText(Path.Combine(root, "ETABS 23", "ETABS.ini"), $"[A]\r\n x=1\r\n[PlugIn]\r\n NumberPlugIns=2\r\n PlugInName=CsiProMaxPlugin\r\n PlugInMenuText=CSI ProMax\r\n PlugInPath={dll}\r\n PlugInName=Gone\r\n PlugInMenuText=Gone\r\n PlugInPath={root}/no.dll\r\n[B]\r\n PlugInName=Not this\r\n");
                var list = PcInfo.ProgramPlugIns("ETABS", root, Path.Combine(root, "programs"));
                Check(list.Count == 2 && list[0] == new PcInfo.Listed("CsiProMaxPlugin", "CSI ProMax", dll, true) && list[1] is { Name: "Gone", Found: false }, "the newest version's list: " + string.Join(" | ", list));
                File.WriteAllText(own, "");
                Check(PcInfo.ProgramPlugIns("ETABS", root, Path.Combine(root, "programs"))[0] == new PcInfo.Listed("BucklingFEM", "BucklingFEM", own, true, true), "the one the program lists itself comes first");
                Check(PcInfo.ProgramPlugIns("SAFE", root, root).Count == 0, "none for a program not there");
            }
            finally { Directory.Delete(root, true); }
            // Six fast cores and eight others, as Windows lists them (48 bytes a core), with a record of another kind between.
            var bytes = new byte[15 * 48];
            for (var n = 0; n < 15; n++)
            {
                BitConverter.GetBytes(n == 7 ? 3 : 0).CopyTo(bytes, n * 48);
                BitConverter.GetBytes(48).CopyTo(bytes, n * 48 + 4);
                bytes[n * 48 + 9] = (byte)(n < 6 ? 1 : 0);
            }
            Check(PcInfo.Cores(bytes) == (14, 6), "14 cores, 6 of them fast: " + PcInfo.Cores(bytes));
        });
    }
}
