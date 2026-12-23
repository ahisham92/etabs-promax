using CsiProMax.CsiTables;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using CsiProMax.S2k;

/// <summary>SAP2000's grid, constraint, reference line and time integration forms, checked in the Engine's page on SAP2000 26.3's own
/// saves (2026-12-23): what the page found, kept from coming back. CPM_SAP_SAVES26 = the folder of those saves.</summary>
static class SapFormsRoundB
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }

    static List<Dictionary<string, string>> Rows(StructuralModel m, string table) => CsiTableText.Parse(S2kWriter.Write(m).Text).GetValueOrDefault(table) ?? [];

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("SAP2000 forms B: a constraint in a system of its own keeps it when changed, and takes another (form check 2026-12-23)", () =>
        {
            var m = S2kReader.Read(SapFilesWindowsTests.Small.Replace("TABLE:  \"JOINT COORDINATES\"", """
                TABLE:  "COORDINATE SYSTEMS"
                   Name=GLOBAL   Type=Cartesian   X=0   Y=0   Z=0   AboutZ=0   AboutY=0   AboutX=0
                   Name=CSYS1   Type=Cartesian   X=1   Y=0   Z=0   AboutZ=30   AboutY=0   AboutX=0
                   Name=CSYS2   Type=Cylindrical   X=0   Y=0   Z=0   AboutZ=0   AboutY=0   AboutX=0

                TABLE:  "CONSTRAINT DEFINITIONS - BODY"
                   Name=B1   CoordSys=CSYS1   UX=Yes   UY=Yes   UZ=No   RX=No   RY=No   RZ=Yes

                TABLE:  "CONSTRAINT DEFINITIONS - DIAPHRAGM"
                   Name=DZ   CoordSys=CSYS1   Axis=Z   MultiLevel=No

                TABLE:  "JOINT CONSTRAINT ASSIGNMENTS"
                   Joint=5   Constraint=DZ
                   Joint=6   Constraint=DZ

                TABLE:  "JOINT COORDINATES"
                """)).Model;
            string System(string kind, string name) => Rows(m, "CONSTRAINT DEFINITIONS - " + kind).Single(r => r["Name"] == name)["CoordSys"];
            Check(m.Extras?.Constraints.Find(c => c.Name == "DZ") is { CoordSys: "CSYS1", Joints.Count: 2 }, "a diaphragm about CSYS1's Z was read as a floor's, about GLOBAL's");
            Check(System("BODY", "B1") == "CSYS1" && System("DIAPHRAGM", "DZ") == "CSYS1", "a constraint left its system unchanged");
            ExtrasDefs.SetConstraint(m, "B1", "Body", null, ["UX"], 0);
            Check(System("BODY", "B1") == "CSYS1", "a changed constraint went to GLOBAL");
            ExtrasDefs.SetConstraint(m, "B1", "Body", null, ["UX"], 0, "CSYS2");
            ExtrasDefs.SetConstraint(m, "DZ", "Diaphragm", "X", null, 0, "GLOBAL");
            Check(System("BODY", "B1") == "CSYS2" && System("DIAPHRAGM", "DZ") == "GLOBAL", "another system was not taken");
            Check(Rows(m, "JOINT CONSTRAINT ASSIGNMENTS").Count(r => r["Constraint"] == "DZ") == 2, "the diaphragm lost joints");
            try { ExtrasDefs.SetConstraint(m, "B1", "Body", null, ["UX"], 0, "NONE"); } catch (ArgumentException) { return; }
            throw new Exception("a system the model has not was taken");
        });

        yield return ("SAP2000 forms B: a general reference line given another name keeps its lengths, colour and place (form check 2026-12-23)", () =>
        {
            var m = S2kReader.Read(SapFilesWindowsTests.Small).Model;
            SapOtherObjects.SetReferenceLine(m, "A", [[0, 0], [6, 0]], discLength: 1.5, discAngle: 2, color: "Green");
            SapOtherObjects.SetReferenceLine(m, "B", [[0, 3], [6, 3]]);
            SapOtherObjects.RenameReferenceLine(m, "A", "C");
            var g = Rows(m, "GENERAL REFERENCE LINE 01 - GENERAL");
            Check(g.Select(r => r["GRLName"]).SequenceEqual(["C", "B"]) && g[0]["DiscLength"] == "1.5" && g[0]["DiscAngle"] == "2" && g[0]["Color"] == "Green", "the line changed with its name");
            Check(Rows(m, "GENERAL REFERENCE LINE 02 - PLAN POINTS").Count(r => r["GRLName"] == "C") == 2, "its points did not follow");
        });

        yield return ("SAP2000 forms B: the OK of Advanced Axes, Coupled 6x6 and Paste Assigns closes the form (form check 2026-12-23)", () =>
        {
            // A third part of true in a button leaves its form open for good, unless its own work closes it.
            var page = File.ReadAllText(Path.Combine(SourceText.Root(), "src/CsiProMax.Viewer/viewer.html"));
            foreach (var name in new[] { "hmSapAdvancedAxes(title", "hmSapCoupled6x6(now", "sapDoPasteFrame(c, d", "sapDoPasteOther(kind, c, d" }) Check(page.Contains(name), name + " is not in the page");
            Check(!page.Contains("done(a); return true; }, true]") && !page.Contains("done(m); return true; }, true]") && !page.Contains("gpick); return true; }, true]"), "an OK leaves its form open");
        });

        if (Environment.GetEnvironmentVariable("CPM_SAP_SAVES26") is not { Length: > 0 } folder) yield break;
        void Saved(string file, Func<StructuralModel, StructuralModel> change, Action<StructuralModel> look)
        {
            var output = Path.Combine(Path.GetTempPath(), $"cpm-formsb-{Guid.NewGuid():N}.sdb");
            try
            {
                var source = Path.Combine(folder, file + ".sdb");
                var r = SdbSave.Save(source, change(SdbSave.Open(source)), output);
                Check(r.Written, string.Join("; ", r.Refused));
                look(SdbSave.Open(output));
            }
            finally { File.Delete(output); }
        }
        if (File.Exists(Path.Combine(folder, "DD1.sdb")))
            yield return ("SAP2000 forms B: a constraint's other coordinate system reaches the .SDB (CPM_SAP_SAVES26)", () =>
                Saved("DD1", m => { ExtrasDefs.SetConstraint(m, "BCSYS1", "Body", null, ["UX", "UY", "RZ"], 0, "CSYS2"); ExtrasDefs.SetConstraint(m, "DXCSYS2", "Diaphragm", "Y", null, 0, "CSYS1"); return m; },
                    m => Check(m.Extras!.Constraints.Find(c => c.Name == "BCSYS1")!.CoordSys == "CSYS2" && m.Extras.Constraints.Find(c => c.Name == "DXCSYS2") is { CoordSys: "CSYS1", Axis: "Y" }, "the file has the old system")));
        if (File.Exists(Path.Combine(folder, "C1b.sdb")))
            yield return ("SAP2000 forms B: a general reference line's other name reaches the .SDB (CPM_SAP_SAVES26)", () =>
                Saved("C1b", m => { SapOtherObjects.RenameReferenceLine(m, "CPM-GRL-A", "RENAMED"); return m; },
                    m => Check(SapOtherObjects.ReferenceLines(m).Select(l => l.Name).SequenceEqual(["RENAMED", "CPM-GRL-B", "CPM-GRL-C"]), "the names are not the new ones")));
        if (File.Exists(Path.Combine(folder, "C2f.sdb")))
            yield return ("SAP2000 forms B: a reversed link reaches the .SDB with its property (CPM_SAP_SAVES26)", () =>
            {
                string before = "", property = "";
                static string Joints(StructuralModel m) { var r = Rows(m, "CONNECTIVITY - LINK").Single(x => x["Link"] == "L1"); return r["JointI"] + " " + r["JointJ"]; }
                static string Property(StructuralModel m) => Rows(m, "LINK PROPERTY ASSIGNMENTS").Single(x => x["Link"] == "L1")["LinkProp"];
                Saved("C2f", m => { (before, property) = (Joints(m), Property(m)); SapOtherObjects.Reverse(m, "link", ["L1"]); return m; },
                    m => Check(Joints(m) == string.Join(" ", Enumerable.Reverse(before.Split(' '))) && Property(m) == property, "the link is the old way round, or lost its property"));
            });
        if (File.Exists(Path.Combine(folder, "C2f.sdb")))
            yield return ("SAP2000 forms B: a link's plane by a vector of the user's own reaches the .SDB (CPM_SAP_SAVES26)", () =>
            {
                const string table = "LINK LOCAL AXES ASSIGNMENTS 2 - ADVANCED";
                Saved("C2f", m =>
                {
                    SapOtherObjects.Set(m, "link", ["L1"], new Dictionary<string, List<Dictionary<string, string>>>
                    {
                        ["Link Local Axes Assignments 1 - Typical"] = [new() { ["Angle"] = "0", ["AdvanceAxes"] = "Yes" }],
                        ["Link Local Axes Assignments 2 - Advanced"] = [new() { ["LocalPlane"] = "12", ["AxOption1"] = "Coord Dir", ["AxCoordSys"] = "GLOBAL", ["AxCoordDir"] = "+Z",
                            ["PlOption1"] = "User Vector", ["PlCoordSys"] = "GLOBAL", ["CoordDir1"] = "+Z", ["CoordDir2"] = "+X", ["PlVecX"] = "1", ["PlVecY"] = "2", ["PlVecZ"] = "3" }],
                    });
                    return m;
                }, m => Check(Rows(m, table).Single(r => r["Link"] == "L1") is { } r && (r["PlVecX"], r["PlVecY"], r["PlVecZ"]) == ("1", "2", "3"), "the vector is not in the file"));
            });
        if (File.Exists(Path.Combine(folder, "DD1.sdb")))
        {
            // DD1 has GLOBAL, CSYS1 and CSYS2, each with constraints in it. With CSYS1 gone, CSYS2 is second in place of third.
            static void OutOf(StructuralModel m, string system) { foreach (var c in m.Extras!.Constraints.Where(c => c.CoordSys == system)) c.CoordSys = ""; }
            static void Remove(StructuralModel m, string system)
            {
                foreach (var (t, k) in new[] { ("Coordinate Systems", "Name"), ("Grid Lines", "CoordSys"), ("General Grids", "CoordSys") })
                    m.DefinitionTables!.GetValueOrDefault(t)?.RemoveAll(r => r.GetValueOrDefault(k) == system);
            }
            yield return ("SAP2000 forms B: a coordinate system deleted before another reaches the .SDB, the other's constraints still in it (CPM_SAP_SAVES26)", () =>
                Saved("DD1", m => { OutOf(m, "CSYS1"); Remove(m, "CSYS1"); return m; }, m =>
                {
                    Check(m.DefinitionTables!["Coordinate Systems"].Select(r => r["Name"]).Where(n => n != "GLOBAL").SequenceEqual(["CSYS2"]), "CSYS1 is still there");
                    var inTwo = SdbSave.Open(Path.Combine(folder, "DD1.sdb")).Extras!.Constraints.Where(c => c.CoordSys == "CSYS2").Select(c => c.Name).ToList();
                    Check(inTwo.Count > 0 && m.Extras!.Constraints.Where(c => c.CoordSys == "CSYS2").Select(c => c.Name).SequenceEqual(inTwo), "CSYS2's constraints are in another system");
                }));
            yield return ("SAP2000 forms B: a coordinate system a constraint is in is not deleted, and the refusal names the constraint (CPM_SAP_SAVES26)", () =>
            {
                var source = Path.Combine(folder, "DD1.sdb");
                var output = Path.Combine(Path.GetTempPath(), $"cpm-formsb-{Guid.NewGuid():N}.sdb");
                var m = SdbSave.Open(source);
                Remove(m, "CSYS1");
                try { var r = SdbSave.Save(source, m, output); Check(!r.Written && r.Refused.Any(x => x.Contains("the system of constraint", StringComparison.Ordinal)), string.Join("; ", r.Refused)); }
                finally { File.Delete(output); }
            });
            yield return ("SAP2000 forms B: every record in the last coordinate system stays in it when one before it is deleted (CPM_SAP_SAVES26)", () =>
            {
                var file = ProgramModel.Open(Path.Combine(folder, "DD1.sdb"));
                var e = new SdbEdits(file);
                Dictionary<string, List<Dictionary<string, string>>> Tables() => CsiTableText.Parse(SdbModel.S2k(file.Section(1), file.File.Program, file.File.Version).Text);
                var t = Tables();
                string First(string table, string key) => t[table][0][key];
                var (joint, frame, area, pattern) = (First("JOINT COORDINATES", "Joint"), First("CONNECTIVITY - FRAME", "Frame"), First("CONNECTIVITY - AREA", "Area"), First("LOAD PATTERN DEFINITIONS", "LoadPat"));
                foreach (var c in t.Where(x => x.Key.StartsWith("CONSTRAINT DEFINITIONS", StringComparison.Ordinal)).SelectMany(x => x.Value).Where(r => r.GetValueOrDefault("CoordSys") == "CSYS1")) e.SetConstraintSystem(c["Name"], "GLOBAL");
                e.AddJoint(1, 2, 3, "IN2");
                e.SetJointSystem("IN2", "CSYS2", true, 2, 30, 3); // CSYS2 is cylindrical
                e.AddJoint(4, 5, 6, "IN1");
                e.SetJointSystem("IN1", "CSYS1", false, 4, 5, 6);
                e.AddJointForce(joint, pattern, [1, 2, 3, 0, 0, 0], "CSYS2");
                e.AddJointGroundDisplacement(joint, pattern, [0.01, 0, 0, 0, 0, 0], "CSYS2");
                e.AddFrameGravity(frame, pattern, 0, 0, -1, "CSYS2");
                e.AddFrameLoad(frame, pattern, 5, 5, direction: 4, system: "CSYS2");
                e.AddFramePointForce(frame, pattern, 0.5, 7, 4, system: "CSYS2");
                e.AddAreaLoad(area, pattern, 3, 4, "CSYS2");
                e.AddAreaGravity(area, pattern, 0, 0, -1, "CSYS2");
                e.AddAreaToFrame(area, pattern, 2, 4, "Two way", "CSYS2");
                static List<string> InTwo(Dictionary<string, List<Dictionary<string, string>>> x) => [.. x.SelectMany(k => k.Value.Where(r => r.Values.Contains("CSYS2"))
                    .Select(r => k.Key + ": " + string.Join(" ", r.Select(f => f.Key + "=" + f.Value)))).Order(StringComparer.Ordinal)];
                var before = Tables();
                e.DeleteCoordinateSystem("CSYS1");
                var after = Tables();
                Check(InTwo(before).Count >= 13 && InTwo(before).SequenceEqual(InTwo(after)), "not in CSYS2 any more: " + string.Join("; ", InTwo(before).Except(InTwo(after)).Take(3)));
                Check(!after.Any(k => k.Value.Any(r => r.Values.Contains("CSYS1"))), "something still names CSYS1");
                var joint1 = file.Section(1).Field("Points")!.Items!.Single(p => p.Field("Name")!.Text == "IN1");
                Check((joint1.Field("X")!.Double, joint1.Field("Y")!.Double, joint1.Field("Z")!.Double) == (4, 5, 6) && after["JOINT COORDINATES"].Single(j => j["Joint"] == "IN1")["CoordSys"] == "GLOBAL", "the joint given in CSYS1 moved");
            });
        }
        // Q8 on Ahmed's PC (2026-12-23): SAP2000's own save before and after CoordSys.Delete and ConstraintDef.Delete. The windows and the display flags it
        // writes again on opening are left out.
        foreach (var (before, afterwards, what, delete) in new (string, string, string, Action<SdbEdits>)[] { ("CB", "CD", "coordinate system CSYS1, before CSYS2 with a record of each kind in it,", e => e.DeleteCoordinateSystem("CSYS1")),
            ("DGB", "DGD", "diaphragm D1, which auto winds use, before another", e => e.DeleteConstraint("D1")) })
            if (File.Exists(Path.Combine(folder, before + ".sdb")) && File.Exists(Path.Combine(folder, afterwards + ".sdb")))
                yield return ($"SAP2000 forms B: {what} deleted gives SAP2000's own save, {afterwards} (CPM_SAP_SAVES26)", () =>
                {
                    // Left as SAP2000 has them, which is not kept the same: it leaves a joint of its own system (IN2, whose place was 3) at a place that is
                    // gone, so its export says GLOBAL, where the Engine keeps it in CSYS2; and it leaves the old diaphragm's numbers in a wind load that
                    // says it lists none, where the Engine empties the lists. What each wind and seismic load says is compared below.
                    static bool Left(string l) => System.Text.RegularExpressions.Regex.IsMatch(l, @"^(Points\[\d+\]\.(2[01]\[\d+\]|28) |AutoWindLoads\[\d+\]\.Exposure\.(Diaphragms|[2-9]|X|Y|TribHeight)(\[\d+\])? )");
                    static List<string> Lines(ProgramModel m) => [.. SdbEditsTests.Flatten(m.Section(1)).Where(l => !l.StartsWith("Windows", StringComparison.Ordinal) && !SdbEditsTests.FlagLine(l) && !Left(l))];
                    static List<string> Loads(ProgramModel m) => [.. CsiTableText.Parse(SdbModel.S2k(m.Section(1), m.File.Program, m.File.Version).Text).Where(t => t.Key.StartsWith("AUTO ", StringComparison.Ordinal) || t.Key.StartsWith("CONSTRAINT", StringComparison.Ordinal))
                        .SelectMany(t => t.Value.Select(r => t.Key + ": " + string.Join(" ", r.Select(f => f.Key + "=" + f.Value))))];
                    var ours = ProgramModel.Open(Path.Combine(folder, before + ".sdb"));
                    delete(new SdbEdits(ours));
                    var theirs = ProgramModel.Open(Path.Combine(folder, afterwards + ".sdb"));
                    var diff = SdbEditsTests.Differences(Lines(theirs), Lines(ours), 40);
                    Check(diff.Length == 0, diff);
                    diff = SdbEditsTests.Differences(Loads(theirs), Loads(ours));
                    Check(diff.Length == 0, diff);
                });
        if (File.Exists(Path.Combine(folder, "C2b.sdb")))
            yield return ("SAP2000 forms B: a joint given in a coordinate system that is deleted reaches the .SDB in GLOBAL, where it was (CPM_SAP_SAVES26)", () =>
            {
                double[] place = [];
                Saved("C2b", m =>
                {
                    place = SapOtherObjects.Joints(m)["J-CS1"];
                    DefineTables.Set(m, "Grid Lines", "CSYS1", []);
                    DefineTables.Set(m, "Coordinate Systems", "CSYS1", []);
                    return m;
                }, m =>
                {
                    Check(SapOtherObjects.Joints(m)["J-CS1"].SequenceEqual(place), "J-CS1 moved");
                    Check(m.DefinitionTables!["Coordinate Systems"].Select(r => r["Name"]).Where(n => n != "GLOBAL").SequenceEqual(["CSYS2"]), "CSYS1 is still there");
                });
            });
        if (File.Exists(Path.Combine(folder, "V1.sdb")))
            yield return ("SAP2000 forms B: another integration method takes all its numbers, the ones like the old method's too (CPM_SAP_SAVES26)", () =>
            {
                const string table = "Case - Direct History 4 - Integration Parameters";
                foreach (var (method, numbers) in new (string, (string, string)[])[] { ("Newmark", [("Gamma", "0.6"), ("Beta", "0.25")]), ("Collocation", [("Gamma", "0.6"), ("Beta", "0.16"), ("Theta", "1.3")]),
                    ("ChungHulbert", [("Gamma", "0.6"), ("Beta", "0.2475"), ("Alpha", "-0.1"), ("AlphaM", "-0.05")]), ("Wilson", [("Theta", "1.4")]) })
                    Saved("V1", m =>
                    {
                        var rows = m.DefinitionTables![table];
                        rows.RemoveAll(r => r["Case"] == "CPM-NLD");
                        rows.Add(new[] { ("Case", "CPM-NLD"), ("IntMethod", method) }.Concat(numbers).ToDictionary(x => x.Item1, x => x.Item2));
                        return m;
                    }, m => Check(m.DefinitionTables![table].Find(r => r["Case"] == "CPM-NLD") is { } r && r["IntMethod"].Equals(method, StringComparison.OrdinalIgnoreCase) && numbers.All(n => double.Parse(r[n.Item1], System.Globalization.CultureInfo.InvariantCulture) == double.Parse(n.Item2, System.Globalization.CultureInfo.InvariantCulture)), $"{method}'s numbers are not in the file"));
            });
    }
}
