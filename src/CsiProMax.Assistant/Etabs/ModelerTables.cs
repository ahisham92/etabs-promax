using CsiProMax.Model;

namespace CsiProMax.Assistant.Etabs;

/// <summary>
/// What the Modeler's forms hold that ETABS's .e2k has no keyword for (a material's damping, notes, time dependence,
/// user stress-strain curve, ...; an object's added mass, output stations, mesh options, edge releases, ...) is kept in the .cpm beside the .e2k as rows of ETABS's own tables. When CSI ProMax
/// opens that .e2k in ETABS, those rows go in through ETABS's database tables, so nothing the forms held is lost.
/// SAP2000 and SAFE get them in their own text files (.s2k, .f2k), which are tables already.
/// </summary>
public static class ModelerTables
{
    /// <summary>The Modeler's own file beside a program file (.cpme, .cpms, .cpmf or an old .cpm; the last saved when
    /// there are several), or null.</summary>
    public static string? ModelerFileBeside(string programFile) => ModelFile.Beside(programFile);

    /// <summary>
    /// Puts the table rows of the Modeler's model at <paramref name="cpm"/> into the program behind <paramref name="e"/>,
    /// table by table; says what went in, and what the program refused, without stopping at the first refusal.
    /// </summary>
    public static (List<string> Done, List<string> Refused) Apply(ICsiLink e, string cpm)
    {
        var model = ModelFile.Load(cpm);
        var (done0, refused0) = e.Program.Key == CsiProgram.Sap2000.Key ? ApplySap(e, model) : ApplyEtabs(e, model);
        // Last, what the program's own model held that its text file does not carry (measured when it came from there).
        var (carriedDone, carriedRefused) = ProgramCarry.Apply(e, model);
        List<string> runDone = [], runRefused = [];
        // Analyze > Set Load Cases to Run: ETABS's .e2k has no place for a case set not to run (SAP2000's .s2k has its
        // RunCase field), so it is set once the file is open, as the Engine's run does (Ahmed 2026-12-03).
        if (e.Program.Key == CsiProgram.Etabs.Key && RunCases.NotRun(model) is { Count: > 0 } notRun)
        {
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(new { all = true, not_run = notRun.ToArray() }));
                var answer = Tools.ProgramTools.Every.First(t => t.Name == "set_run_cases").Run(doc.RootElement, e);
                if (answer["problems"] is System.Text.Json.Nodes.JsonArray { Count: > 0 } problems) runRefused.Add("Set Load Cases to Run: " + problems.ToJsonString());
                else runDone.Add($"Set Load Cases to Run: {notRun.Count} case{(notRun.Count == 1 ? "" : "s")} not run");
            }
            catch (Exception ex) when (ex is EtabsException or Tools.ToolInputException) { runRefused.Add($"Set Load Cases to Run: {ex.Message}"); }
        }
        return ([.. done0, .. carriedDone, .. runDone], [.. refused0, .. carriedRefused, .. runRefused]);
    }

    /// <summary>
    /// The order the Modeler's definition tables go in: soil profiles and column footings first (the point springs name
    /// them), a link's acceptance criteria last. A link's own row replaces the link, and its acceptance criteria with it:
    /// ETABS 20.0.0 kept CPM-LLIN's Acceptance Criteria - Force row until the Linear row of CPM-LLIN went in after it, and
    /// then had none (field test and probe on Ehab's PC, 2026-12-14; by name alone "Acceptance" comes before "Linear").
    /// </summary>
    internal static int DefinitionOrder(string table) =>
        table.Equals(DefineTables.SoilProfiles, StringComparison.OrdinalIgnoreCase) || table.Equals(DefineTables.ColumnFootings, StringComparison.OrdinalIgnoreCase) ? 0
        : table.Equals(EtabsLinkTables.AcceptForce, StringComparison.OrdinalIgnoreCase) || table.Equals(EtabsLinkTables.AcceptDispl, StringComparison.OrdinalIgnoreCase) ? 2 : 1;

    private static (List<string> Done, List<string> Refused) ApplyEtabs(ICsiLink e, StructuralModel model)
    {
        var done = new List<string>(); var refused = new List<string>();
        foreach (var (table, rows) in ProgramTables.MaterialRows(model).Where(t => !ProgramTables.IsSapOnly(t.Key)).OrderBy(t => t.Key, StringComparer.Ordinal))
        {
            try
            {
                EditableTables.Put(e, table, "Material", rows.Select(r => (IReadOnlyDictionary<string, string>)ProgramTables.WithoutSapOnly(table, r)).ToList(), $"put the Modeler's '{table}' in");
                done.Add($"{table}: {rows.Count} row{(rows.Count == 1 ? "" : "s")}");
            }
            catch (EtabsException ex) { refused.Add($"{table}: {ex.Message}"); }
        }
        // A pattern given an Auto Lateral Load code in the Engine's form takes the code first (ETABS 23 makes no code row
        // from the AutoLoad alone, and takes no code row for a pattern without the code: LateralTools, 0.4.34 field test).
        if (EtabsLoadTables.AutoLoads(model) is { Count: > 0 } auto)
        {
            try
            {
                EditableTables.Put(e, "Load Pattern Definitions", "Name", auto.Select(kv => (IReadOnlyDictionary<string, string>)new Dictionary<string, string> { ["Name"] = kv.Key, ["AutoLoad"] = kv.Value }).ToList(), "give the Modeler's patterns their Auto Lateral Load codes");
                done.Add($"Load Pattern Definitions: {auto.Count} Auto Lateral Load code{(auto.Count == 1 ? "" : "s")}");
            }
            catch (EtabsException ex) { refused.Add($"Load Pattern Definitions (Auto Lateral Load codes): {ex.Message}"); }
        }
        // The definitions the .e2k has no keyword for (generalized displacements, hinges, layers, ...), by name.
        // Soil profiles and column footings go in ahead of the point springs that name them.
        foreach (var (table, rows) in (model.DefinitionTables ?? []).Where(t => ProgramOptions.HasDefinitionTable(ProgramOptions.Etabs, t.Key) && !EtabsDetailingTables.IsEngineOnly(t.Key))
                     .OrderBy(t => DefinitionOrder(t.Key)).ThenBy(t => t.Key, StringComparer.Ordinal))
        {
            try
            {
                var put = rows.Select(r => StructureExtras.ForEtabs(table, r)).ToList();
                // A point spring's single joint links are a row each in ETABS's table (kept as lists split by "|").
                if (table.Equals("Spring Property Definitions - Point Springs", StringComparison.OrdinalIgnoreCase)) put = put.SelectMany(SpringLinkRows).ToList();
                // A nonlinear link's table has a row per direction: the same fields on each of the link's directions.
                if (StructureExtras.PerDirection(table))
                    // A row the Link/Support Property Data form wrote already names its direction (and a multilinear point).
                    put = put.SelectMany(r => r.ContainsKey("Direction") ? [r] : (PropertyDefs.Links(model).Find(l => l.Name == r.GetValueOrDefault("Name"))?.Dofs.Keys.ToList() ?? []).Select(dof => new Dictionary<string, string>(r) { ["Direction"] = dof })).ToList();
                EditableTables.Put(e, table, KeyOf(table), put.Select(r => (IReadOnlyDictionary<string, string>)r).ToList(), $"put the Modeler's '{table}' in");
                done.Add($"{table}: {rows.Count} row{(rows.Count == 1 ? "" : "s")}");
            }
            catch (EtabsException ex) { refused.Add($"{table}: {ex.Message}"); }
        }
        // Load combination notes and ETABS's default design combinations (Auto), which ETABS's .e2k has no line for: the
        // whole combination as rows of "Load Combination Definitions" (Name, Type, Is Auto, Load Name, SF, Notes; one row per
        // load case or combination, the first carrying Type and Notes), by name.
        var comboRows = ComboRows(model);
        if (comboRows.Count > 0)
        {
            const string table = "Load Combination Definitions";
            try { EditableTables.Put(e, table, "Name", comboRows.Select(x => (IReadOnlyDictionary<string, string>)x).ToList(), $"put the Modeler's '{table}' in"); done.Add($"{table}: {comboRows.Count} row{(comboRows.Count == 1 ? "" : "s")}"); }
            catch (EtabsException ex) { refused.Add($"{table}: {ex.Message}"); }
        }
        // A frame section's other fields (colour, notes, notional size, fillet radius, ...), in its shape's table by name.
        // The shapes the .e2k has no line for go in whole (FrameTableShapes): every row with its name, material and modifiers.
        // ETABS older than 23.2 takes a concrete trapezoid by its API, not its table (EtabsTrapezoid).
        var trapezoidByApi = EtabsTrapezoid.ByApi(e);
        foreach (var g in model.FrameSections.Where(x => PropertyDefs.FrameExtras(x).Keys.Except(PropertyDefs.SapOnlyFrameFields).Any() || (FrameTableShapes.Is(x.Shape) && !FrameTableShapes.AsRead(x))).GroupBy(x => x.Shape))
        {
            if (trapezoidByApi && g.Key.Equals(EtabsTrapezoid.Shape, StringComparison.OrdinalIgnoreCase))
            {
                foreach (var x in g)
                    try { EtabsTrapezoid.Set(e, x); done.Add($"{EtabsTrapezoid.Shape} {x.Name}: by {e.Program.Name}'s PropFrame.SetTrapezoidal"); }
                    catch (EtabsException ex) { refused.Add($"{EtabsTrapezoid.Shape} {x.Name}: {ex.Message}"); }
                continue;
            }
            if (FrameTableShapes.Table(g.Key) is not { } table) continue;
            // A section made a Section Designer section here goes to ETABS as the section it was (its shapes are drawn there).
            if (g.Key == "SD Section" && g.All(x => FrameTableShapes.SdSource(x) is not null)) continue;
            try
            {
                var rows = g.SelectMany(x => FrameTableShapes.Is(x.Shape) && !FrameTableShapes.AsRead(x) ? FrameTableShapes.Rows(x) : [new Dictionary<string, string>(PropertyDefs.FrameExtras(x).Where(kv => !PropertyDefs.SapOnlyFrameFields.Contains(kv.Key))) { ["Name"] = x.Name }]).ToList();
                EditableTables.Put(e, table, "Name", rows.Select(x => (IReadOnlyDictionary<string, string>)x).ToList(), $"put the Modeler's '{table}' in");
                done.Add($"{table}: {rows.Count} row{(rows.Count == 1 ? "" : "s")}");
            }
            catch (EtabsException ex) { refused.Add($"{table}: {ex.Message}"); }
        }
        // A concrete column's bar sizes by name, in "Concrete Column Reinforcing" (the .e2k gives ETABS their areas only).
        var colBars = model.FrameSections.Where(x => DefineTables.BarSizes(x).Count > 0).Select(x => new Dictionary<string, string>(DefineTables.BarSizes(x)) { ["Name"] = x.Name }).ToList();
        if (colBars.Count > 0)
        {
            var table = "Frame Section Property Definitions - " + DefineTables.ColumnReinforcing;
            try { EditableTables.Put(e, table, "Name", colBars.Select(x => (IReadOnlyDictionary<string, string>)x).ToList(), $"put the Modeler's '{table}' in"); done.Add($"{table}: {colBars.Count} row{(colBars.Count == 1 ? "" : "s")}"); }
            catch (EtabsException ex) { refused.Add($"{table}: {ex.Message}"); }
        }
        // A slab or wall section's other fields (notional size, colour, notes, a wall's rigid zone), in its table by name.
        foreach (var g in model.ShellSections.Where(x => PropertyDefs.ShellExtras(x).Keys.Except(PropertyDefs.SapOnlyShellFields).Any()).GroupBy(PropertyDefs.ShellTable))
        {
            try
            {
                EditableTables.Put(e, g.Key, "Name", g.Select(x => (IReadOnlyDictionary<string, string>)PropertyDefs.ShellExtras(x).Where(kv => !PropertyDefs.SapOnlyShellFields.Contains(kv.Key))
                    .Append(KeyValuePair.Create("Name", x.Name)).ToDictionary(kv => kv.Key, kv => kv.Value)).ToList(), $"put the Modeler's '{g.Key}' in");
                done.Add($"{g.Key}: {g.Count()} row{(g.Count() == 1 ? "" : "s")}");
            }
            catch (EtabsException ex) { refused.Add($"{g.Key}: {ex.Message}"); }
        }
        // The objects' assignments the .e2k has no keyword for, by story and label (AssignTables). A new row names its
        // object's UniqueName too, read from the program's summary of that kind of object.
        var unique = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        Dictionary<string, string> UniqueOf(string table)
        {
            var summary = System.Text.RegularExpressions.Regex.Replace(table.Split(" - ")[0], " Loads? Assignments$", " Assignments") + " - Summary";
            if (unique.TryGetValue(summary, out var map)) return map;
            map = new(StringComparer.Ordinal);
            try
            {
                var t = e.ReadTable(summary, null, null);
                int s = IndexOf(t, "Story"), l = IndexOf(t, "Label"), u = IndexOf(t, "UniqueName");
                if (s >= 0 && l >= 0 && u >= 0) foreach (var r in t.Rows) map.TryAdd(r[s] + "@" + r[l], r[u]);
            }
            catch (EtabsException) { }
            return unique[summary] = map;
        }
        foreach (var (table, rows) in RowsAfter(model).Where(t => ProgramOptions.HasAssignTable(ProgramOptions.Etabs, t.Key)).OrderBy(t => t.Key, StringComparer.Ordinal))
        {
            try
            {
                var names = UniqueOf(table);
                foreach (var r in rows) if (names.TryGetValue(r["Story"] + "@" + r["Label"], out var u)) r["UniqueName"] = u;
                // A slab line release is on a null line, which no summary lists: the program's line where the Modeler drew it.
                if (table.Equals(SlabDefs.LineReleaseTable, StringComparison.OrdinalIgnoreCase))
                    foreach (var r in rows.Where(r => !r.ContainsKey("UniqueName")))
                        if (Tools.SlabTables.LineIn(e, model, r["Label"]) is { } line) r["UniqueName"] = line;
                // A load table holds a row per load pattern of the object.
                EditableTables.Put(e, table, rows.All(r => r.ContainsKey("LoadPattern")) ? "Story|Label|LoadPattern" : "Story|Label", rows.Select(r => (IReadOnlyDictionary<string, string>)r).ToList(), $"put the Modeler's '{table}' in");
                done.Add($"{table}: {rows.Count} row{(rows.Count == 1 ? "" : "s")}");
            }
            catch (EtabsException ex) { refused.Add($"{table}: {ex.Message}"); }
        }
        // Slab rebar: objects of their own, which the .e2k has no keyword for either.
        var (bars, no) = Tools.SlabTables.PutRebar(e, model);
        done.AddRange(bars.Select(b => $"slab rebar {b}"));
        refused.AddRange(no);
        // Slab panels and support lines come last, as no ETABS was seen to take one (Ahmed 2026-12-23, built before it could be tried).
        var (panels, left) = Tools.SlabTables.PutPanels(e, model);
        done.AddRange(panels.Select(p => $"slab panel {p}"));
        refused.AddRange(left);
        return (done, refused);
    }

    /// <summary>The assignment rows that go in after the file opens. A frame included in the floor mesh is there already by its own word in the text
    /// (FLOORMESH "Yes", as the program writes it); no file shows the word of one left out, so its row goes in too.</summary>
    private static Dictionary<string, List<Dictionary<string, string>>> RowsAfter(StructuralModel model)
    {
        var all = AssignTables.Rows(model);
        if (all.TryGetValue(AssignTables.FrameInMesh, out var rows) && rows.RemoveAll(r => AssignTables.InFloorMesh(r["MeshOption"]) == true) > 0 && rows.Count == 0) all.Remove(AssignTables.FrameInMesh);
        return all;
    }

    /// <summary>True when the Modeler's model at <paramref name="cpm"/> holds rows that go in after the file opens.</summary>
    public static bool HasRows(string cpm, CsiProgram program)
    {
        var model = ModelFile.Load(cpm);
        return ProgramCarry.Has(model, program) || RowsAfter(model).Count > 0 || (program.Key == CsiProgram.Etabs.Key && (model.Materials.Any(x => x.Tables is not null) || model.FrameSections.Any(x => x.Tables is not null || FrameTableShapes.Is(x.Shape)) || (model.DefinitionTables ?? []).Keys.Any(k => ProgramOptions.HasDefinitionTable(ProgramOptions.Etabs, k) && !EtabsDetailingTables.IsEngineOnly(k))))
            || (program.Key != CsiProgram.Sap2000.Key && SlabDefs.SlabRebars(model).Count > 0)
            || (program.Key == CsiProgram.Etabs.Key && PanelsKept.Lines(model).Any())
            || (program.Key == CsiProgram.Etabs.Key && RunCases.NotRun(model).Count > 0);
    }

    private static bool Yes(IReadOnlyDictionary<string, string> r, string k) => r.TryGetValue(k, out var v) && v.Equals("Yes", StringComparison.OrdinalIgnoreCase);
    private static double Num(IReadOnlyDictionary<string, string> r, string k) =>
        r.TryGetValue(k, out var v) && double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : 0;

    /// <summary>
    /// SAP2000: the materials and the assignments SAP2000's .s2k has tables for came in with the file; the assignments
    /// it takes only by its API (output stations, auto mesh, material overwrites, edge constraints, thickness overwrites
    /// and joint offsets of shells) are set here, on the frames and areas named as the .s2k names them (label_story).
    /// What has no SAP2000 counterpart (ETABS's floor meshing, splices, beam connection types, cracking, creep, slab line
    /// releases and ribs) has nothing to set there.
    /// </summary>
    private static (List<string> Done, List<string> Refused) ApplySap(ICsiLink e, StructuralModel model)
    {
        var done = new List<string>(); var refused = new List<string>();
        void Call(string what, Func<dynamic, object> call)
        {
            try
            {
                var answer = Convert.ToInt32(e.Raw("set " + what, m => call(m)));
                if (answer == 0) done.Add(what); else refused.Add($"{what}: {e.Program.Name} answered {answer}");
            }
            catch (EtabsException ex) { refused.Add($"{what}: {ex.Message}"); }
        }
        foreach (var a in model.LineAssigns.Where(x => x.Tables is not null))
        {
            var name = CsiProMax.S2k.S2kWriter.Name(a.Label, a.Story);
            var st = AssignTables.Row(a, "Frame Assignments - Output Stations");
            if (st.Count > 0)
            {
                var max = (st.GetValueOrDefault("StationOpt") ?? "").Contains("Max", StringComparison.OrdinalIgnoreCase);
                Call($"output stations of {name}", m => m.FrameObj.SetOutputStations(name, max ? 1 : 2, Num(st, "MaxSpacing"), Math.Max(1, (int)Num(st, "MinStations")), false, false, 0));
            }
            var mesh = AssignTables.Row(a, "Frame Assignments - Frame Auto Mesh Options");
            if (mesh.Count > 0)
                Call($"auto mesh of {name}", m => m.FrameObj.SetAutoMesh(name, Yes(mesh, "AutoMesh"), Yes(mesh, "AtIntJoints"), Yes(mesh, "AtIntersect"), Yes(mesh, "MinNumber") ? Math.Max(1, (int)Num(mesh, "NumSegments")) : 0, Yes(mesh, "MaxLength") ? Num(mesh, "SegLength") : 0, 0));
            if (AssignTables.Row(a, "Frame Assignments - Material Overwrites").GetValueOrDefault("Material") is { Length: > 0 } fmat)
                Call($"material overwrite of {name}", m => m.FrameObj.SetMaterialOverwrite(name, fmat, 0));
        }
        foreach (var a in model.AreaAssigns.Where(x => x.Tables is not null))
        {
            var name = CsiProMax.S2k.S2kWriter.Name(a.Label, a.Story);
            var corners = model.Area(a.Label)?.PointNames.Count ?? 0;
            if (AssignTables.Row(a, "Area Assignments - Material Overwrites").GetValueOrDefault("Material") is { Length: > 0 } amat)
                Call($"material overwrite of {name}", m => m.AreaObj.SetMaterialOverwrite(name, amat, 0));
            var ec = AssignTables.Row(a, "Area Assignments - Auto Edge Constraints");
            if (ec.Count > 0)
            {
                var on = !(ec.GetValueOrDefault("Constraint") ?? "").Equals("None", StringComparison.OrdinalIgnoreCase) && !(ec.GetValueOrDefault("Constraint") ?? "").Equals("No", StringComparison.OrdinalIgnoreCase);
                Call($"edge constraint of {name}", m => m.AreaObj.SetEdgeConstraint(name, on, 0));
            }
            if (a.Tables!.TryGetValue("Area Assignments - Thickness Overwrites", out var thick) && corners > 0)
            {
                var t = new double[corners];
                foreach (var r in thick) { var k = (int)Num(r, "PointNumber") - 1; if (k >= 0 && k < corners) t[k] = Num(r, "Thickness"); }
                Call($"thickness overwrites of {name}", m => { var arr = t; return m.AreaObj.SetThickness(name, 1, "", 1.0, ref arr, 0); });
            }
            var ins = AssignTables.Row(a, "Area Assignments - Insertion Point");
            if (ins.Count > 0 && corners > 0)
            {
                var off = Enumerable.Repeat(Num(ins, "Offset3"), corners).ToArray();
                Call($"joint offsets of {name}", m => { var arr = off; return m.AreaObj.SetOffsets(name, 1, "", 1.0, ref arr, 0); });
            }
            foreach (var (table, many) in new[] { ("Area Assignments - Floor Auto Mesh Options", true), ("Area Assignments - Wall Auto Mesh Options", false) })
            {
                var r = AssignTables.Row(a, table);
                if (r.Count == 0) continue;
                var option = r.GetValueOrDefault("MeshOption") ?? "";
                int n1 = (int)Num(r, many ? "N1" : "Nh"), n2 = (int)Num(r, many ? "N2" : "Nv");
                // SAP2000's mesh types: 0 none, 1 into n1 x n2 objects, 6 the general divide tool (ETABS's own auto mesh).
                var type = option.Contains("No Auto", StringComparison.OrdinalIgnoreCase) ? 0 : n1 > 0 && n2 > 0 ? 1 : 6;
                Call($"auto mesh of {name}", m => m.AreaObj.SetAutoMesh(name, type, Math.Max(1, n1), Math.Max(1, n2), 0.0, 0.0, false, false, false, 0.0, Num(r, "SubmeshSize"), false, false, Yes(r, "Restraints"), false, "ALL", Yes(r, "Submesh"), Num(r, "SubmeshSize"), 0));
            }
        }
        return (done, refused);
    }

    private static int IndexOf(TableData t, string field) => t.Fields.ToList().FindIndex(f => f.Equals(field, StringComparison.OrdinalIgnoreCase));

    /// <summary>One row per single joint link of a point spring from link properties ("Link Property" etc. split by "|").</summary>
    internal static IEnumerable<Dictionary<string, string>> SpringLinkRows(Dictionary<string, string> row)
    {
        var links = (row.GetValueOrDefault("Link Property") ?? "").Split('|');
        if (links.Length < 2) { yield return row; yield break; }
        string[] Part(string k) => (row.GetValueOrDefault(k) ?? "").Split('|');
        var (dirs, angles) = (Part("Link Axial Direction"), Part("Link Axis 2 Angle"));
        for (var i = 0; i < links.Length; i++)
            yield return new Dictionary<string, string>(row) { ["Link Property"] = links[i], ["Link Axial Direction"] = i < dirs.Length ? dirs[i] : "+Z", ["Link Axis 2 Angle"] = i < angles.Length ? angles[i] : "0" };
    }

    /// <summary>The fields a definition table's row is found by: its name, or the story (Story Definitions), or the
    /// source and its load pattern (Mass Source Definition, one row per pattern).</summary>
    /// <summary>The "Load Combination Definitions" rows of the combinations with notes or made by Add Default Design Combos.</summary>
    internal static List<Dictionary<string, string>> ComboRows(StructuralModel model)
    {
        var rows = new List<Dictionary<string, string>>();
        foreach (var c in model.Combos.Where(c => c.Auto || !string.IsNullOrEmpty(c.Notes)))
        {
            var type = c.Lines.FirstOrDefault(l => l.Count >= 2 && l[0] == "TYPE") is { } t ? CsiProMax.E2k.E2kText.Unquote(t[1]) : "Linear Add";
            var first = true;
            foreach (var l in c.Lines.Where(l => l.Count >= 2 && l[0] is "LOADCASE" or "LOADCOMBO"))
            {
                rows.Add(new Dictionary<string, string>
                {
                    ["Name"] = c.Name, ["Type"] = first ? type : "", ["Is Auto"] = first ? (c.Auto ? "Yes" : "No") : "",
                    ["Load Name"] = CsiProMax.E2k.E2kText.Unquote(l[1]), ["SF"] = CsiProMax.E2k.E2kText.Value(l, "SF") ?? "1", ["Notes"] = first ? c.Notes ?? "" : "",
                });
                first = false;
            }
        }
        return rows;
    }

    internal static string KeyOf(string table) => table.ToLowerInvariant() switch
    {
        "story definitions" => "Story",
        "mass source definition" => "Name|LoadPattern",
        "load pattern definitions - auto notional loads" => "LoadPattern",
        "design optimization - lateral displacement targets" => "StaticCase|Story|Label",
        "design optimization - time period targets" => "ModalCase|ModeNum",
        "spring property definitions - soil profiles" => "Name|Soil Layer Name",
        // A form's table (design preferences, analysis options) has one row and no name: its row is that one.
        _ when ProgramForms.IsWallOverwrite(table) => table.Contains("Pier Design", StringComparison.OrdinalIgnoreCase) ? "Pier|Story" : "Spandrel|Story",
        _ when ProgramForms.IsForm(table) => "",
        _ when StructureExtras.PerDirection(table) => "Name|Direction",
        _ => "Name",
    };
}
