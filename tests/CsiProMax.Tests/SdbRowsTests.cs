using System.Text.Json;
using CsiProMax.Assistant.Etabs;
using CsiProMax.ProgramFiles;

/// <summary>
/// The 0.4.113 SAP2000 report's bugs 2, 3, 5, 11, 12 (Ehab 2026-12-07), on Ahmed's real SAP2000 models: each case runs
/// its commands on a fresh copy of the .SDB and saves once. A case that a SAP2000 26.3 save proves must be written; a
/// case no save proves must be refused by its name and menu, once, never row by row ("the Engine's row ... is not
/// written") and never dropped. CPM_SAP_ROWS = the .SDB files, separated by '|' (the pile model and D19011, not in the
/// public repo), so CI skips it.
/// </summary>
static class SdbRowsTests
{
    public static IEnumerable<(string, Action)> All()
    {
        foreach (var model in (Environment.GetEnvironmentVariable("CPM_SAP_ROWS") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries))
            foreach (var (what, steps, refusal) in Cases(model))
                yield return ($"sdb rows: {what} on {Path.GetFileName(model)}", () => Run(model, steps, refusal));
    }

    static string Rows(params (string Key, string Value)[][] rows) =>
        "[" + string.Join(",", rows.Select(r => "{" + string.Join(",", r.Select(kv => JsonSerializer.Serialize(kv.Key) + ":" + JsonSerializer.Serialize(kv.Value))) + "}")) + "]";

    static string Table(string table, string name, string rows) => $$"""{"table":{{JsonSerializer.Serialize(table)}},"name":{{JsonSerializer.Serialize(name)}},"rows":{{rows}}}""";

    /// <summary>(what, the commands, null when the save must write it all, else what the one refusal names).</summary>
    static IEnumerable<(string What, (string Tool, string Args)[] Steps, string? Refusal)> Cases(string model)
    {
        var e = Fresh(model, out var work);
        File.Delete(work);
        var m = e.Model;
        var concrete = ("add_concrete", """{"name":"CPM-C35","fc":35000,"elastic_modulus":32000000,"unit_weight":25}""");
        // Bug 2: each SAP2000 form's rows as SapFormRoundTrip gives them, the link's 01 - General row first.
        foreach (var group in CsiProMax.Assistant.Sap2000.SapFormRoundTrip.Forms.GroupBy(f => f.Form))
        {
            var steps = new List<(string, string)> { concrete };
            steps.AddRange(group.Select(f => ("define_table_rows", Table(f.Table, f.Name, JsonSerializer.Serialize(f.Rows)))));
            string? refusal = group.Key switch
            {
                // A linear link's mass and weight are written since P1 (SdbEdits.LinkMassWeight).
                // A Rubber Isolator, nonlinear U2/U3 too, is written since P7 (pc-captures/sap-forms 2026-12-14).
                // A Damper - Exponential is written since P9 (pc-captures/sap-forms 2026-12-14).
                var k when k.StartsWith("Frame Hinge") => "frame hinge property CPM-FH1 (Define > Section Properties > Hinge Properties",
                var k when k.StartsWith("Frequency Dependent") => "frequency dependent link property CPM-FD1 (Define > Section Properties > Frequency Dependent Links",
                var k when k.Contains("Plate - Thick") => "shell section CPM-PLATE (Shell, Plate-Thick",
                _ => null,   // joint pattern (sap-writer x033), solid property (sap-writer x042, sap-kinds-am S01)
            };
            yield return ($"form {group.Key}", [.. steps], refusal);
        }
        // A linear link at SAP2000's own defaults, as PropLink.SetLinear makes it (sap-writer-z z004): written.
        yield return ("a linear link with SAP2000's defaults, by its rows", [
            ("define_table_rows", Table("Link Property Definitions 01 - General", "CPM-LIN0", Rows([("LinkType", "Linear"), ("Mass", "0"), ("Weight", "0")]))),
            ("define_table_rows", Table("Link Property Definitions 02 - Linear", "CPM-LIN0", Rows([("DOF", "U1"), ("Fixed", "No"), ("TransKE", "1000"), ("TransCE", "0")])))], null);
        // Bug 11: a lane on a frame (sap-kinds-am L01).
        var frame = m.LineAssigns.First(a => a.Section is not null);
        // A lane runs along a beam (a lane on a column is refused by name: no save shows one).
        var beam = m.LineAssigns.FirstOrDefault(x => x.Section is not null && m.Line(x.Label)?.Kind == CsiProMax.Model.LineKind.Beam) ?? frame;
        yield return ("define_lane", [("define_lane", $$"""{"name":"BTN LANE","frames":["{{beam.Label}}@{{beam.Story}}"],"offset":1,"width":2.5}""")], null);
        // Bug 12: a link drawn with the property define_link made is found, and the new link is refused by name.
        var pt = m.Points[0];
        var z = m.Stories[0].Elevation + m.Stories.Skip(1).Sum(q => q.Height);
        string N(double v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        yield return ("a link drawn with the property define_link made", [
            ("define_link", """{"name":"BTN LINK","type":"Linear","dofs":{"U1":{"stiffness":1000}}}"""),
            ("draw_sap_object", $$"""{"kind":"link","name":"BTN L1","property":"BTN LINK","points":[[{{N(pt.X)}},{{N(pt.Y)}},{{N(z)}}],[{{N(pt.X + 1)}},{{N(pt.Y)}},{{N(z)}}]]}""")],
            "new link BTN L1 is not written into the .SDB");
        // Bug 3: each Assign > Joint/Frame Loads form as SapFormRoundTrip sets it: a point moment is written (derived from the
        // line load record, proved by the read-back); ground displacement and frame gravity from the P1 save (2026-12-14).
        var joint = m.Line(beam.Label)?.PointI;
        foreach (var (form, table, kind, rows) in CsiProMax.Assistant.Sap2000.SapFormRoundTrip.Loads.Where(l => l.Kind is "joint" or "frame"))
        {
            if (table is not ("Joint Loads - Ground Displacement" or "Frame Loads - Gravity" or "Frame Loads - Point")) continue;
            var obj = kind == "joint" ? joint + "@" + beam.Story : beam.Label + "@" + beam.Story;
            yield return ($"form {form}", [
                ("define_load_pattern", """{"name":"CPM-ASGL","type":"Other","self_weight":0}"""),
                ("assign_sap_loads", $$"""{"table":{{JsonSerializer.Serialize(table)}},"pattern":"CPM-ASGL","option":"replace","objects":[{{JsonSerializer.Serialize(obj)}}],"rows":{{JsonSerializer.Serialize(rows)}}}""")],
                null); // written since the P1 save (2026-12-14)
        }
        // A linear link with total mass and weight, as P1 saved CPM-SLLIN (pc-captures/tonight 2026-12-14).
        yield return ("a linear link with mass and weight", [
            ("define_table_rows", Table("Link Property Definitions 01 - General", "CPM-SLLIN", Rows([("LinkType", "Linear"), ("Mass", "0.5"), ("Weight", "4.9"), ("RotInert1", "0"), ("RotInert2", "0"), ("RotInert3", "0"), ("DefLength", "1"), ("DefArea", "1"), ("PDM2I", "0"), ("PDM2J", "0"), ("PDM3I", "0"), ("PDM3J", "0")]))),
            ("define_table_rows", Table("Link Property Definitions 02 - Linear", "CPM-SLLIN", Rows([("DOF", "U1"), ("Fixed", "No"), ("TransKE", "1234"), ("TransCE", "0")])))], null);
        // A Rubber Isolator with nonlinear U2, as P7 saved CPM-SLRUB2 (pc-captures/sap-forms 2026-12-14).
        yield return ("a rubber isolator with nonlinear U2", [
            ("define_table_rows", Table("Link Property Definitions 01 - General", "CPM-SLRUBN", Rows([("LinkType", "Rubber Isolator"), ("Mass", "0"), ("Weight", "0"), ("RotInert1", "0"), ("RotInert2", "0"), ("RotInert3", "0"), ("DefLength", "1"), ("DefArea", "1"), ("PDM2I", "0"), ("PDM2J", "0"), ("PDM3I", "0"), ("PDM3J", "0")]))),
            ("define_table_rows", Table("Link Property Definitions 07 - Rubber Isolator", "CPM-SLRUBN", Rows([("DOF", "U1"), ("Fixed", "No"), ("NonLinear", "No"), ("TransKE", "10197.16"), ("TransCE", "0")], [("DOF", "U2"), ("Fixed", "No"), ("NonLinear", "Yes"), ("TransKE", "122.37"), ("TransCE", "0"), ("DJ", "0"), ("TransK", "1223.66"), ("TransYield", "15.3"), ("Ratio", "0.1")])))], null);
        // Dampers with nonlinear U1 (no fluid damper) and U2, and P-delta 0.3, as P9 saved CPM-DMP8 and CPM-DMP9 (pc-captures/sap-forms 2026-12-14).
        yield return ("a damper with nonlinear U1 and P-delta", [
            ("define_table_rows", Table("Link Property Definitions 01 - General", "CPM-DMP8", Rows([("LinkType", "Damper - Exponential"), ("Mass", "0"), ("Weight", "0"), ("RotInert1", "0"), ("RotInert2", "0"), ("RotInert3", "0"), ("DefLength", "1"), ("DefArea", "1"), ("PDM2I", "0.3"), ("PDM2J", "0.3"), ("PDM3I", "0.3"), ("PDM3J", "0.3")]))),
            ("define_table_rows", Table("Link Property Definitions 04 - Damper", "CPM-DMP8", Rows([("DOF", "U1"), ("Fixed", "No"), ("NonLinear", "Yes"), ("TransKE", "0"), ("TransCE", "0"), ("TransK", "305.9"), ("TransC", "2.04"), ("CExp", "0.4"), ("FLDamper", "No")])))], null);
        yield return ("a damper with nonlinear U2", [
            ("define_table_rows", Table("Link Property Definitions 01 - General", "CPM-DMP9", Rows([("LinkType", "Damper - Exponential"), ("Mass", "0"), ("Weight", "0"), ("RotInert1", "0"), ("RotInert2", "0"), ("RotInert3", "0"), ("DefLength", "1"), ("DefArea", "1"), ("PDM2I", "0.3"), ("PDM2J", "0.3"), ("PDM3I", "0.3"), ("PDM3J", "0.3")]))),
            ("define_table_rows", Table("Link Property Definitions 04 - Damper", "CPM-DMP9", Rows([("DOF", "U2"), ("Fixed", "No"), ("NonLinear", "Yes"), ("TransKE", "0"), ("TransCE", "0"), ("DJ", "0"), ("TransK", "407.9"), ("TransC", "2.55"), ("CExp", "0.6")])))], null);
        // Bug 13: SAP2000's Quick Draw Area is a plain area, written as any other.
        var shell = m.AreaAssigns.FirstOrDefault(x => x.Section is not null)?.Section;
        if (shell is not null)
            yield return ("quick_area_around_point", [("quick_area_around_point", $$"""{"at":[{{N(pt.X + 1)}},{{N(pt.Y + 1)}}],"x":1,"y":1,"stories":["{{m.Stories[^1].Name}}"],"section":"{{shell}}"}""")], null);
        // Bug 5: a beam section of a material renamed in the Engine (ModelerFieldSteps: CPM-C40 renamed CPM-C45).
        yield return ("a beam section of a renamed material", [
            ("define_material", """{"name":"CPM-C40","fc":40000,"elastic_modulus":35000000}"""),
            ("define_material", """{"name":"CPM-C45","was":"CPM-C40","fc":45000,"elastic_modulus":36000000}"""),
            ("define_frame_section", """{"name":"CPM-B300","kind":"beam","depth":0.6,"width":0.3,"material":"CPM-C45"}""")], null);
        // The command test's next step: that section renamed and changed after a save (0.4.113 SAP2000 report bug 5: its
        // TIME DEPENDENT row was left under the old name in the Engine).
        yield return ("a beam section renamed and changed after its save", [
            ("define_material", """{"name":"CPM-C45","fc":45000,"elastic_modulus":36000000}"""),
            ("define_frame_section", """{"name":"CPM-B300","kind":"beam","depth":0.6,"width":0.3,"material":"CPM-C45"}"""),
            ("SAVE", ""),
            ("define_frame_section", """{"name":"CPM-B350","was":"CPM-B300","kind":"beam","depth":0.65,"width":0.35,"material":"CPM-C45"}""")], null);
    }

    static OfflineEtabs Fresh(string model, out string work)
    {
        work = Path.Combine(Path.GetTempPath(), "cpm-rows-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
        File.Copy(model, work);
        var opened = ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read by CSI ProMax itself");
        return new OfflineEtabs(opened.Model);
    }

    static void Run(string model, (string Tool, string Args)[] steps, string? refusal)
    {
        var engine = Fresh(model, out var work);
        try
        {
            foreach (var (tool, args) in steps)
            {
                // A save between the steps, as the command test saves after each command.
                if (tool == "SAVE") { engine.Save(); continue; }
                var result = new CsiProMax.Tools.ModelTool(CsiProMax.Assistant.Tools.HandModel.Tools[tool]).Execute(new CsiProMax.ETABS.EtabsApp(engine), new CsiProMax.Tools.ToolArgs(JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(args)!));
                if (result.IsError) throw new Exception($"{tool} failed: " + result.Text[..Math.Min(400, result.Text.Length)]);
            }
            List<string> refused;
            try { engine.Save(); refused = []; }
            catch (Exception)
            {
                var all = SdbSave.Save(work, engine.ForSave, Path.ChangeExtension(work, ".refused.sdb"));
                File.Delete(Path.ChangeExtension(work, ".refused.sdb"));
                refused = all.Refused.ToList();
                if (refused.Count == 0) throw;
            }
            if (refusal is null)
            {
                if (refused.Count > 0) throw new Exception("refused: " + string.Join(" || ", refused));
                if (!engine.LastSave.StartsWith("Saved", StringComparison.Ordinal) || engine.LastSave.Contains("already holds", StringComparison.Ordinal)) throw new Exception("not saved: " + engine.LastSave);
                return;
            }
            // Refused once, by name; no row named on its own, no read-back difference.
            if (refused.Count == 0) throw new Exception($"written, but no SAP2000 save proves it ({refusal}): {engine.LastSave}");
            if (!refused.Any(r => r.Contains(refusal, StringComparison.Ordinal))) throw new Exception($"not refused as '{refusal}': " + string.Join(" || ", refused));
            if (refused.FirstOrDefault(r => r.Contains("the Engine's row", StringComparison.Ordinal) || r.StartsWith("read back", StringComparison.Ordinal)) is { } row)
                throw new Exception("a row refused on its own: " + row);
        }
        finally { File.Delete(work); }
    }
}
