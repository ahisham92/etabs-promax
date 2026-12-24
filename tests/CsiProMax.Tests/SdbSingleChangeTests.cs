using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using CsiProMax.S2k;

/// <summary>
/// One field of one thing the model already has, changed, and the model saved into its .SDB: the first row of every kind in
/// every table, field by field, with another number, another name the model has, and every other word SAP2000 itself wrote in that field
/// (coordinator 2026-12-23: the option list adds things and seldom changes one that is there). CPM_SAP_SINGLE = the folder
/// of the reports; CPM_SAP_BUTTONS = the .SDB files; CPM_SAP_SINGLE_WORDS = the words of SAP2000's own exports
/// ({table: {field: {value: count}}}); CPM_SAP_SINGLE_SHARD = 0/4; CPM_SAP_SINGLE_ONLY = a regular expression on "table|kind|field".
/// CPM_SAP_SINGLE_BASE = files whose kinds were tried already, so only the kinds a file has on top of them are.
/// </summary>
static class SdbSingleChangeTests
{
    static readonly Regex Token = new("(\\S+?)=(\"(?:[^\"]|\"\")*\"|\\S*)", RegexOptions.Compiled);
    static readonly Regex KindField = new("^(Type|.*Type|Shape|.*Option|.*Opt|Specify.*|SpecBy|Kind|Mode|DesignType|CurveSys|SDSSOpt|HgeDistrTyp|LoadName)$", RegexOptions.Compiled);
    // Worked out by SAP2000 from the row's other fields, or its own mark: no form has a box for it.
    static readonly Regex Derived = new("^(GUID|IntegWind|GlobalX|GlobalY|GlobalZ|CentroidX|CentroidY|CentroidZ|Length|AreaArea|Perimeter|Volume|TotalWt|TotalMass|TransMom|AnalSect|FromFile|SectInFile|FileName|AutoSelect)$", RegexOptions.Compiled);

    // The tables of one row, whose first field is a setting; in every other one it names whose row it is.
    static readonly Regex Settings = new("^(ACTIVE DEGREES|ANALYSIS OPTIONS|PREFERENCES|PROGRAM CONTROL|AUTO COMBINATION OPTION DATA 01)", RegexOptions.Compiled);

    /// <summary>A field no form changes alone: worked out from the others, the row's owner, or a kind changed (a section's shape, a
    /// material's type, a case's type: the forms give the new kind's own fields with it, so those are cases of their own in
    /// EngineCases/sap2000.txt).</summary>
    static bool Skip(Row r, string k) =>
        Derived.IsMatch(k) || r.Fields[0].Key == k && !Settings.IsMatch(r.Table) && k != "Frequency"
        || r.Table == "FRAME SECTION PROPERTIES 01 - GENERAL" && (k == "Shape" || r["Shape"] != "General" && Regex.IsMatch(k, "^(Area|TorsConst|I33|I22|I23|AS2|AS3|[SZR]\\d\\d\\w*|Cw|CGOffset\\d|EccV\\d|PNA\\w+)$"))
        || r.Table == "MATERIAL PROPERTIES 01 - GENERAL" && k is "Type" or "SymType" && r.Table.StartsWith("MATERIAL", StringComparison.Ordinal)
        // A kind changed alone, which a form never does: a grid line's axis, a system's type, a force made a moment, a cut by other things, a
        // temperature table asked for with no temperatures, a pattern made an acceleration, a linear case started from a linear one.
        || r.Table == "GRID LINES" && k == "AxisDir" || r.Table == "COORDINATE SYSTEMS" && (k == "Type" || r["Name"] == "GLOBAL") || r.Table == "FRAME LOADS - DISTRIBUTED" && k == "Type" || r.Table.StartsWith("SECTION CUTS 1", StringComparison.Ordinal) && k is "DefinedBy" or "ResultType"
        || r.Table == "MATERIAL PROPERTIES 01 - GENERAL" && k == "TempDepend" || k == "LoadType" || k == "LinkType" || r.Table == "AREA SECTION PROPERTIES" && k is "Type" or "AreaType" && r.Table == "AREA SECTION PROPERTIES"
        || k == "InitialCond" && !r["Type"].StartsWith("Non", StringComparison.Ordinal) || r.Table == "VEHICLES 4 - VEHICLE CLASSES" && k == "VehName"
        || r.Table == "LOAD CASE DEFINITIONS" && k is "Type" || r.Table == "ANALYSIS OPTIONS" && k is "Force32Bit" or "GeomMod"
        || r.Table.StartsWith("DATABASE", StringComparison.Ordinal) || r.Table == "PROGRAM CONTROL" && k is "CurrUnits" or "Version" or "ProgramName"
        || r.Table == "GROUPS 2 - ASSIGNMENTS" || r.Table == "TENDON SECTION DEFINITIONS" && k is "Area" && r["Specify"] == "Diameter" || k is "Diameter" && r["Specify"] == "Area";

    sealed record Row(int Line, string Table, List<KeyValuePair<string, string>> Fields)
    {
        public string this[string k] => Fields.FirstOrDefault(f => f.Key.Equals(k, StringComparison.OrdinalIgnoreCase)).Value ?? "";
        public string Kind => string.Join(" ", Fields.Where(f => KindField.IsMatch(f.Key)).Select(f => f.Value));
    }

    /// <summary>The text as one line a row (SAP2000 ends a row that goes on with " _").</summary>
    static List<string> Lines(string text)
    {
        var all = new List<string>();
        var open = false;
        foreach (var raw in text.Split('\n'))
        {
            var l = raw.TrimEnd('\r');
            var more = l.EndsWith(" _", StringComparison.Ordinal);
            if (more) l = l[..^1];
            if (open) all[^1] += l; else all.Add(l);
            open = more;
        }
        return all;
    }

    static List<Row> Rows(List<string> lines)
    {
        var rows = new List<Row>();
        var table = "";
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].StartsWith("TABLE:", StringComparison.Ordinal)) { table = lines[i].Split('"')[1].ToUpperInvariant(); continue; }
            var f = Token.Matches(lines[i]).Select(m => KeyValuePair.Create(m.Groups[1].Value, m.Groups[2].Value.Trim('"'))).ToList();
            if (table.Length > 0 && f.Count > 0) rows.Add(new Row(i, table, f));
        }
        return rows;
    }

    static bool Number(string v) => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out _);

    /// <summary>What no form of the Engine gives, so no save is asked for it (each is told as it is given: "sap2000 entries" in SapOtherObjectsTests): a frame from a joint to
    /// itself, a load past the end of its frame, a round column with bars along its sides, and the word that a frame is
    /// curved without its curve (the curve is given with Assign > Frame > Curved).</summary>
    static bool Impossible(Row r, string field, string to, HashSet<string> round) => field switch
    {
        "JointI" => r["JointJ"] == to,
        "JointJ" => r["JointI"] == to,
        "IsCurved" => true,
        "RelDist" or "RelDistA" or "RelDistB" => Number(to) && double.Parse(to, CultureInfo.InvariantCulture) is < 0 or > 1,
        "ReinfConfig" => to == "Rectangular" && r.Table.StartsWith("FRAME SECTION PROPERTIES 02", StringComparison.Ordinal) && round.Contains(r["SectionName"] ?? ""),
        _ => false,
    };

    /// <summary>Which definition a field names, so another of the same is picked: null when it names none.</summary>
    static string? Names(string table, string field) => field switch
    {
        "Material" or "MatProp" or "RebarMatL" or "RebarMatC" or "LongMat" or "TieMat" when !table.StartsWith("MATERIAL PROP", StringComparison.Ordinal) => "MATERIAL PROPERTIES 01 - GENERAL|Material",
        "LoadPat" or "LoadPattern" when table != "LOAD PATTERN DEFINITIONS" => "LOAD PATTERN DEFINITIONS|LoadPat",
        "Case" or "InitialCond" or "ModalCase" or "BaseCase" when !(field == "Case" && table.StartsWith("CASE -", StringComparison.Ordinal)) && !(field == "Case" && table == "LOAD CASE DEFINITIONS") => "LOAD CASE DEFINITIONS|Case",
        "CaseName" => "LOAD CASE DEFINITIONS|Case",
        "Joint" or "JointI" or "JointJ" or "Joint1" or "Joint2" or "Joint3" or "Joint4" or "Joint5" or "Joint6" or "Joint7" or "Joint8" => "JOINT COORDINATES|Joint",
        "CoordSys" => "COORDINATE SYSTEMS|Name",
        "MassSource" when table != "MASS SOURCE" => "MASS SOURCE|MassSource",
        "Group" or "GroupName" when !table.StartsWith("GROUPS 1", StringComparison.Ordinal) => "GROUPS 1 - DEFINITIONS|GroupName",
        "Constraint" => "JOINT CONSTRAINT ASSIGNMENTS|Constraint",
        "Pattern" or "JtPattern" when table != "JOINT PATTERN DEFINITIONS" => "JOINT PATTERN DEFINITIONS|Pattern",
        "SectionName" or "AnalSect" or "DesignSect" when !table.StartsWith("FRAME SECTION PROPERTIES", StringComparison.Ordinal) => "FRAME SECTION PROPERTIES 01 - GENERAL|SectionName",
        "Section" when table == "AREA SECTION ASSIGNMENTS" => "AREA SECTION PROPERTIES|Section",
        "LinkProp" or "LinkJoint" when table != "LINK PROPERTY DEFINITIONS 01 - GENERAL" => "LINK PROPERTY DEFINITIONS 01 - GENERAL|Link",
        "TendonSect" when table == "TENDON SECTION ASSIGNMENTS" => "TENDON SECTION DEFINITIONS|TendonSect",
        "LoadGroup" => "GROUPS 1 - DEFINITIONS|GroupName",
        "BarSizeL" or "BarSizeC" or "RebarSize" => "REBAR SIZES|RebarID",
        "Function" when table.StartsWith("CASE -", StringComparison.Ordinal) => "*FUNCTION",
        _ => null,
    };

    /// <summary>The definition tables whose names can be changed, with the field of the name.</summary>
    static readonly (string Table, string Field)[] Named =
    [
        ("MATERIAL PROPERTIES 01 - GENERAL", "Material"), ("LOAD PATTERN DEFINITIONS", "LoadPat"), ("LOAD CASE DEFINITIONS", "Case"), ("COORDINATE SYSTEMS", "Name"),
        ("MASS SOURCE", "MassSource"), ("GROUPS 1 - DEFINITIONS", "GroupName"), ("FRAME SECTION PROPERTIES 01 - GENERAL", "SectionName"), ("AREA SECTION PROPERTIES", "Section"),
        ("LINK PROPERTY DEFINITIONS 01 - GENERAL", "Link"), ("COMBINATION DEFINITIONS", "ComboName"), ("JOINT COORDINATES", "Joint"), ("CONNECTIVITY - FRAME", "Frame"), ("CONNECTIVITY - AREA", "Area"),
    ];

    static bool Refers(string table, string field, string defining, string own) =>
        table == defining && field.Equals(own, StringComparison.OrdinalIgnoreCase) || Names(table, field) == defining + "|" + own
        || field.Equals(own, StringComparison.OrdinalIgnoreCase) && own is not ("Name" or "Joint") && !(own == "Case" && table == "COMBINATION DEFINITIONS")
        || own == "LoadPat" && field == "LoadName" && table.StartsWith("CASE - ", StringComparison.Ordinal) || own == "Case" && field == "LCName"
        || own == "Joint" && Regex.IsMatch(field, "^Joint[IJ1-8]?$")
        || own == "SectionName" && field is "AnalSect" or "DesignSect" && defining.StartsWith("FRAME", StringComparison.Ordinal);

    static string Changed(string line, string field, string value)
    {
        var done = false;
        var q = value.Length == 0 || Regex.IsMatch(value, "[\\s\"]") ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
        var now = Token.Replace(line, m => !done && m.Groups[1].Value == field && (done = true) ? $"{field}={q}" : m.Value);
        return done ? now : line.TrimEnd() + $"   {field}={q}";
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("sdb single changes: a section changed to General goes into SAP2000's table with its own properties", () =>
        {
            var m = new StructuralModel { Target = "sap2000" };
            PropertyDefs.SetMaterial(m, "S1", null, "Steel", null, new Dictionary<string, double> { ["E"] = 2e8, ["U"] = 0.3, ["FY"] = 250000, ["FU"] = 400000, ["FYE"] = 275000, ["FUE"] = 440000 });
            FrameTableShapes.Set(m, "G1", null, "General", "S1", new Dictionary<string, string> { ["t3"] = "0.5", ["t2"] = "0.3", ["Area"] = "0.1", ["J"] = "0.001", ["I33"] = "0.002", ["I22"] = "0.001", ["As2"] = "0.08", ["As3"] = "0.07" });
            var row = Rows(Lines(S2kWriter.Write(m, "a.s2k").Text)).Find(r => r.Table == "FRAME SECTION PROPERTIES 01 - GENERAL") ?? throw new Exception("the section was left out");
            if (row["Shape"] != "General" || row["Area"] != "0.1" || row["TorsConst"] != "0.001" || row["AS3"] != "0.07") throw new Exception(string.Join(" ", row.Fields));
        });
        yield return ("sdb single changes: a link given another stiffness or type changes SAP2000's own rows of it", () =>
        {
            var m = new StructuralModel { Target = "sap2000" };
            DefineTables.Set(m, DefineTables.SapLinkGeneral, "L1", [new() { ["Link"] = "L1", ["LinkType"] = "Linear", ["Mass"] = "2" }]);
            DefineTables.Set(m, DefineTables.SapLinkLinear, "L1", [new() { ["Link"] = "L1", ["DOF"] = "U1", ["Fixed"] = "No", ["TransKE"] = "10", ["TransCE"] = "1" }]);
            DefineTables.SapLinkFollows(m, "L1", "LINEAR", new Dictionary<string, (double, double)> { ["U1"] = (20, 3) });
            if (m.DefinitionTables![DefineTables.SapLinkLinear] is not [var r] || r["TransKE"] != "20" || r["TransCE"] != "3") throw new Exception("the stiffness did not follow");
            DefineTables.SapLinkFollows(m, "L1", "RUBBER ISOLATOR", new Dictionary<string, (double, double)> { ["U2"] = (30, 0) });
            var general = m.DefinitionTables![DefineTables.SapLinkGeneral][0];
            if (general["LinkType"] != "Rubber Isolator" || general["Mass"] != "2" || DefineTables.HasRow(m, DefineTables.SapLinkLinear, "L1") || m.DefinitionTables["Link Property Definitions 07 - Rubber Isolator"] is not [var i] || i["TransKE"] != "30") throw new Exception("the type did not follow");
        });
        yield return ("sdb single changes: an Absolute Add combination has SAP2000's own word, Abs Add, in its table", () =>
        {
            var m = new StructuralModel { Target = "sap2000" };
            m.Combos.Add(new LoadCombo { Name = "C1", Lines = [["TYPE", "\"Absolute Add\""], ["LOADCASE", "\"DEAD\"", "SF", "1"]] });
            var text = S2kWriter.Write(m, "a.s2k").Text;
            var row = Rows(Lines(text)).Find(r => r.Table == "COMBINATION DEFINITIONS") ?? throw new Exception("the combination was left out");
            if (row["ComboType"] != "Abs Add") throw new Exception(string.Join(" ", row.Fields));
            if (S2kReader.Read(text, "a").Model.Combos[0].Lines[0][1].Trim('"') != "Absolute Add") throw new Exception("read back as another type");
        });
        yield return ("sdb single changes: a load case given another type leaves the tables of the old one", () =>
        {
            foreach (var (table, type, stays) in new[] { ("Case - Static 1 - Load Assignments", "LinStatic", true), ("Case - Static 4 - Nonlinear Parameters", "LinStatic", false), ("Case - Static 4 - Nonlinear Parameters", "NonStatic", true),
                         ("Case - Modal 1 - General", "LinModal", true), ("Case - Modal History 1 - General", "LinModal", false), ("Case - Modal History 6 - Nonlinear Parameters", "LinModHist", false), ("Case - Moving Load 1 - Lane Assignments", "LinMoving", true) })
                if (SapLoadTables.OfType(table, type) != stays) throw new Exception($"{table} for {type}");
        });
        // CPM_SAP_PROOF = the Engine's files of changes put together (CPM_SAP_SINGLE_KEEP) | what SAP2000 saved of them | a report to write.
        if (Environment.GetEnvironmentVariable("CPM_SAP_PROOF")?.Split('|') is [var ours, var theirs, var proof])
            yield return ("sdb single changes: every value in the packed files is still there in what SAP2000 saved (CPM_SAP_PROOF)", () => Proof(ours, theirs, proof));
        if (Environment.GetEnvironmentVariable("CPM_SAP_SINGLE") is not { Length: > 0 } folder) yield break;
        // CPM_SAP_SINGLE_SEED = a file to make: the model with everything the option cases add in it, so the kinds the model has none
        // of are there to be changed.
        if (Environment.GetEnvironmentVariable("CPM_SAP_SINGLE_SEED") is { Length: > 0 } seed)
        {
            yield return ($"sdb single changes: {Path.GetFileName(seed)} is made with every option case's items in it", () => Seed(Environment.GetEnvironmentVariable("CPM_SAP_BUTTONS")!, seed));
            yield break;
        }
        // CPM_SAP_SINGLE_KINDS = a folder: every "kind changed" case put together in one file for SAP2000 to open, beside the file before them.
        if (Environment.GetEnvironmentVariable("CPM_SAP_SINGLE_KINDS") is { Length: > 0 } kinds)
        {
            yield return ("sdb single changes: every kind changed is put together in one file", () => PackKinds(Environment.GetEnvironmentVariable("CPM_SAP_BUTTONS")!, kinds));
            yield break;
        }
        foreach (var file in (Environment.GetEnvironmentVariable("CPM_SAP_BUTTONS") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries))
            yield return ($"sdb single changes: notes in {Path.GetFileName(file)} stay when something else of their item is changed", () => NotesStay(file));
        foreach (var file in (Environment.GetEnvironmentVariable("CPM_SAP_BUTTONS") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries))
            yield return ($"sdb single changes: every field of every kind in {Path.GetFileName(file)}", () => Sweep(file, folder));
    }

    // A note on one item of every kind, then each item defined again with another value by the Engine's own command: only a note the engineer
    // cleared may go (2026-12-23).
    static void NotesStay(string file)
    {
        var noted = Path.Combine(Path.GetTempPath(), "cpm-notes-" + Guid.NewGuid().ToString("N")[..8] + ".sdb");
        try
        {
            var model = ProgramModel.Open(file);
            var edits = new SdbEdits(model);
            edits.ClearResults();
            var t = CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(file)).Text);
            string? First(string table, string key, Func<Dictionary<string, string>, bool>? which = null) => t.GetValueOrDefault(table)?.Find(r => which?.Invoke(r) != false)?[key];
            var (steel, conc) = (First("MATERIAL PROPERTIES 01 - GENERAL", "Material", r => r["Type"] == "Steel"), First("MATERIAL PROPERTIES 01 - GENERAL", "Material", r => r["Type"] == "Concrete"));
            var (rect, area) = (First("FRAME SECTION PROPERTIES 01 - GENERAL", "SectionName", r => r["Shape"] == "Rectangular"), First("AREA SECTION PROPERTIES", "Section", r => r["AreaType"] == "Shell"));
            var (link, tendon) = (First("LINK PROPERTY DEFINITIONS 01 - GENERAL", "Link", r => r["LinkType"] == "Linear"), First("TENDON SECTION DEFINITIONS", "TendonSect"));
            var (pattern, load) = (First("LOAD PATTERN DEFINITIONS", "LoadPat"), First("LOAD CASE DEFINITIONS", "Case", r => r["Type"] == "LinStatic"));
            var items = new List<(string List, string Name, string Tool, object Args)>();
            void Item(string list, string? name, string tool, Func<string, object> args) { if (name is not null) items.Add((list, name, tool, args(name))); }
            Item("Materials", steel, "define_material_data", n => new { name = n, type = "Steel", values = new { FY = 351000.0, FU = 511000.0 } });
            Item("Materials", conc, "define_material", n => new { name = n, was = n, fc = 41000, elastic_modulus = 31000000 });
            Item("FrameSections", rect, "define_frame_section", n => new { name = n, was = n, kind = "beam", depth = 0.61, width = 0.31, material = conc });
            Item("ShellSections", area, "define_shell_section", n => new { name = n, was = n, kind = "slab", thickness = 0.21, material = conc });
            Item("LinkProperties", link, "define_link", n => new { name = n, type = "Linear", dofs = new { U1 = new { stiffness = 12345 } } });
            Item("TendonSections", tendon, "define_tendon_section", n => new { name = n, material = t["TENDON SECTION DEFINITIONS"][0]["Material"], strand_area = 0.00017 });
            Item("LoadPatterns", pattern, "define_load_pattern", n => new { name = n, was = n, type = "Live", self_weight = 0.5 });
            Item("LoadCases", load, "define_load_case", n => new { name = n, type = "Linear Static", loads = new[] { new { pattern, factor = 1.25 } } });
            foreach (var i in items) edits.SetNotes(i.List, "item", i.Name, "Keep me");
            File.WriteAllBytes(noted, model.Write());
            var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs((ProgramModelOpen.ReadItself(noted) ?? throw new Exception("not read")).Model);
            var said = new List<string>();
            foreach (var i in items)
                try { HandModel.Tools[i.Tool].Invoke(System.Text.Json.JsonSerializer.SerializeToElement(i.Args), engine); }
                catch (Exception e) { said.Add($"{i.Tool} {i.Name}: {e.Message}"); }
            var r = SdbSave.Save(noted, engine.Model, noted + ".out");
            Console.WriteLine($"      {items.Count} items; {string.Join("; ", r.Edits)}" + (said.Count > 0 ? " NOT RUN: " + string.Join("; ", said) : "") + string.Join("; ", r.Refused));
            if (said.Count + r.Refused.Count > 0) throw new Exception(string.Join("; ", said.Concat(r.Refused)));
            if (r.Edits.FirstOrDefault(e => e.EndsWith("'s notes", StringComparison.Ordinal)) is { } gone) throw new Exception("a note went with another change: " + gone);
            // A material and a section of it, a pattern (its case follows) renamed by the Engine in one session: only new names in the file.
            var other = new CsiProMax.Assistant.Etabs.OfflineEtabs((ProgramModelOpen.ReadItself(noted) ?? throw new Exception("not read")).Model);
            foreach (var (tool, args) in new (string, object)[] { ("define_material", new { name = "CPM M", was = conc, fc = 28122.785, elastic_modulus = 31000000 }), ("define_load_pattern", new { name = "CPM P", was = pattern, type = "Dead", self_weight = 1 }) })
                HandModel.Tools[tool].Invoke(System.Text.Json.JsonSerializer.SerializeToElement(args), other);
            foreach (var x in other.Model.FrameSections.Where(x => x.Name == rect)) x.Name = "CPM S";
            foreach (var x in other.Model.LineAssigns.Where(x => x.Section == rect)) x.Section = "CPM S";
            var names = SdbSave.Save(noted, other.Model, noted + ".out");
            if (!names.Written || names.Edits.Any(e => e.StartsWith("delete material", StringComparison.Ordinal))) throw new Exception("renamed together: " + string.Join("; ", names.Refused.Concat(names.Edits.Where(e => !e.StartsWith("frame ", StringComparison.Ordinal)))));
            // Two changes of one thing in one save, refused until 2026-12-23: a tendon section's note and colour, a pattern's type and its case set not to run.
            var lines = Lines(TextOf(file));
            foreach (var x in Rows(lines))
                foreach (var (table, key, of, field, to) in new[] { ("TENDON SECTION DEFINITIONS", "TendonSect", tendon, "Notes", "Both"), ("TENDON SECTION DEFINITIONS", "TendonSect", tendon, "Color", "Orange"),
                             ("LOAD PATTERN DEFINITIONS", "LoadPat", load, "DesignType", "Live"), ("LOAD CASE DEFINITIONS", "Case", load, "RunCase", "No") })
                    if (x.Table == table && of is not null && x[key] == of) lines[x.Line] = Changed(lines[x.Line], field, to);
            var both = S2kReader.Read(string.Join('\n', lines), "both").Model;
            both.Target = "sap2000";
            if (SdbSave.Save(file, both, noted + ".out") is { Written: false } no) throw new Exception("two changes together: " + string.Join("; ", no.Refused));
        }
        finally { File.Delete(noted); File.Delete(noted + ".out"); }
    }

    static bool Alike(string? x, string y) => x is not null && (x.Replace("\"", "").Equals(y.Replace("\"", ""), StringComparison.OrdinalIgnoreCase)
        || double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out var p) && double.TryParse(y, NumberStyles.Float, CultureInfo.InvariantCulture, out var q) && Math.Abs(p - q) <= 1e-6 * Math.Max(1e-6, Math.Abs(q)));

    // Each changed value looked up in SAP2000's own text of the file it saved, and every row SAP2000 has otherwise than the Engine wrote it,
    // but for those it has otherwise in the file with no change (<model>-00) too.
    static void Proof(string ours, string theirs, string report)
    {
        static Dictionary<string, List<Dictionary<string, string>>> Read(string text) => CsiProMax.CsiTables.CsiTableText.Parse(text);
        static string Say(Dictionary<string, string> r) => string.Join("   ", r.Where(f => f.Value.Length > 0 && f.Value != "~NothingString~" && f.Key != "GUID" && !(f.Key == "AutoType" && f.Value == "None")).OrderBy(f => f.Key, StringComparer.OrdinalIgnoreCase).Select(f => f.Key + "="
            + (double.TryParse(f.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? (Math.Abs(n) < 1e-9 ? 0 : n).ToString("G6", CultureInfo.InvariantCulture) : f.Value.ToUpperInvariant())));
        static HashSet<string> Flat(Dictionary<string, List<Dictionary<string, string>>> t, HashSet<string> tables) => t.Where(x => tables.Contains(x.Key) && x.Key != "PROGRAM CONTROL").SelectMany(x => x.Value.Select(r => x.Key + ": " + Say(r))).ToHashSet(StringComparer.Ordinal);
        var output = new List<string>();
        var (kept, not, missing) = (0, 0, 0);
        foreach (var group in Directory.GetFiles(ours, "*.sdb").OrderBy(f => f, StringComparer.Ordinal).GroupBy(f => Path.GetFileNameWithoutExtension(f).Split('-')[0]))
        {
            var usual = new HashSet<string>(StringComparer.Ordinal);
            var list = Path.Combine(ours, group.Key + ".changes.tsv");
            var changes = File.Exists(list) ? File.ReadLines(list).Select(l => l.Split('\t')).Where(l => l[1] == "CHANGE").ToLookup(l => l[0]) : Array.Empty<string[]>().ToLookup(l => l[0]);
            foreach (var file in group)
            {
                var name = Path.GetFileNameWithoutExtension(file);
                var saved = Path.Combine(theirs, name, name + ".$2k");
                if (!File.Exists(saved)) { output.Add($"{name}\tNOT SAVED BY SAP2000"); missing++; continue; }
                var (sap, mine) = (Read(File.ReadAllText(saved)), Read(SdbModel.S2k(ProgramFile.Read(file)).Text));
                var both = sap.Keys.Intersect(mine.Keys, StringComparer.OrdinalIgnoreCase).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var (a, b) = (Flat(mine, both), Flat(sap, both));
                var other = a.Except(b).Select(x => "ENGINE\t" + x).Concat(b.Except(a).Select(x => "SAP2000\t" + x)).ToList();
                if (name.EndsWith("-00", StringComparison.Ordinal)) usual = other.ToHashSet(StringComparer.Ordinal);
                else output.AddRange(other.Where(x => !usual.Contains(x)).Select(x => $"{name}\tROW\t{x}"));
                foreach (var c in changes[name])
                {
                    var (table, field) = (c[2].Split('|')[0], c[2].Split('|')[^1].Split(' ')[0]);
                    var key = Token.Match(c[5]);
                    // The key itself may have another value in this file (a rename beside it), so the Engine's rows say which rows to look at.
                    var where = (mine.GetValueOrDefault(table) ?? []).Where(r => Alike(r.GetValueOrDefault(field) ?? "", c[4])).Select(r => r.GetValueOrDefault(key.Groups[1].Value) ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase);
                    var its = key.Groups[2].Value.Trim('"');
                    if (where.Contains(its)) where = new(StringComparer.OrdinalIgnoreCase) { its };
                    var rows = (sap.GetValueOrDefault(table) ?? []).Where(r => where.Contains(r.GetValueOrDefault(key.Groups[1].Value) ?? "")).ToList();
                    var ok = rows.Exists(r => Alike(r.GetValueOrDefault(field) ?? "", c[4]));
                    if (ok) kept++; else not++;
                    output.Add($"{name}\t{(ok ? "KEPT" : "NOT KEPT")}\t{c[2]}\t{c[3]}\t{c[4]}\t{key.Value}\t{(ok ? "" : "SAP2000 has: " + string.Join(" / ", rows.Select(r => r.GetValueOrDefault(field) ?? "(none)").Distinct().Take(4)))}");
                }
            }
        }
        File.WriteAllLines(report, output);
        Console.WriteLine($"      {kept} values kept, {not} not, {missing} files not saved, {output.Count(o => o.Contains("\tROW\t"))} rows otherwise");
    }

    static void Seed(string file, string into)
    {
        File.Copy(file, into, true);
        var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
        engine.Replace((ProgramModelOpen.ReadItself(into) ?? throw new Exception("not read by CSI ProMax itself")).Model, "");
        var folder = Path.Combine(Path.GetTempPath(), "cpm-seed-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var ctx = new CsiProMax.Assistant.FieldContext(CsiProgram.Sap2000, folder, engine);
        ctx.Offer(HandModel.Tools.Values);
        var steps = EngineCases.Read("sap2000").Where(c => Regex.IsMatch(c.Steps, "^(define|assign|draw|add_load_pattern|add_grids|general_reference|set_lateral|set_curve|set_cable|convert_combo)")
            && !Regex.IsMatch(c.Steps, "REFUSED\\||NOTIN\\||UNDO|delete|import_|new_model|open_model|edit_model_text")).ToList();
        int kept = 0, dropped = 0;
        string Saved() => CsiProMax.Model.ModelFile.ToJson(engine.Model);
        void Back(string json) => engine.Rollback(CsiProMax.Model.ModelFile.FromJson(json), true);
        bool One(int n)
        {
            var was = Saved();
            try
            {
                var vars = new Dictionary<string, string>();
                // Names of its own for each case, so a later one does not write over an earlier one's.
                foreach (var raw in EngineCases.Fill(steps[n].Steps, engine.Model).Replace("CPM-", $"C{n}-").Split(";;"))
                {
                    var step = raw.Trim();
                    if (step is "SAVE" or "") continue;
                    var keep = step.LastIndexOf("}=>", StringComparison.Ordinal) is var k and > 0 ? step[(k + 3)..] : null;
                    if (keep is not null) step = step[..(step.Length - keep.Length - 2)];
                    foreach (var (name, v) in vars) step = step.Replace("{" + name + "}", v);
                    var bar = step.IndexOf('|');
                    var made = ctx.Call(step[..bar], EngineCases.MergeSame(step[(bar + 1)..]));
                    if (keep is not null && EngineCases.Made(made) is { Count: > 0 } names) { vars[keep] = names[0]; if (names.Count > 1) vars[keep + "2"] = names[1]; }
                }
                return true;
            }
            catch (Exception e) { Back(was); Console.WriteLine($"      left out {steps[n].Name}: {e.Message.Split('\n')[0]}"); return false; }
        }
        // Several cases a save; a save refused is tried again in halves, so only the case that is refused is left out.
        void Several(int from, int to)
        {
            var was = Saved();
            var did = Enumerable.Range(from, to - from).Count(One);
            if (did == 0) return;
            try { engine.SaveIntoOpenedFile(); kept += did; Console.WriteLine($"      saved to {to} of {steps.Count}"); return; }
            catch (Exception e)
            {
                Back(was);
                if (to - from == 1) { dropped++; Console.WriteLine($"      left out {steps[from].Name}: {e.Message.Split('\n')[0]}"); return; }
            }
            Several(from, (from + to) / 2);
            Several((from + to) / 2, to);
        }
        for (var n = 0; n < steps.Count; n += 24) Several(n, Math.Min(n + 24, steps.Count));
        Directory.Delete(folder, true);
        Console.WriteLine($"      {kept} cases in {into}, {dropped} left out");
    }

    /// <summary>KINDS-00 = the model with an item for every "kind changed" case, KINDS-01 = the same with each of them changed. Every value that
    /// differs goes in KINDS.changes.tsv, so CPM_SAP_PROOF looks each up in what SAP2000 saved.</summary>
    static void PackKinds(string file, string into)
    {
        Directory.CreateDirectory(into);
        string At(string name) => Path.Combine(into, name);
        var work = Path.Combine(Path.GetTempPath(), "cpm-kinds-" + Guid.NewGuid().ToString("N") + ".sdb");
        File.Copy(file, work, true);
        var engine = new CsiProMax.Assistant.Etabs.OfflineEtabs();
        engine.Replace((ProgramModelOpen.ReadItself(work) ?? throw new Exception("not read by CSI ProMax itself")).Model, "");
        var folder = Path.Combine(Path.GetTempPath(), "cpm-kinds-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var ctx = new CsiProMax.Assistant.FieldContext(CsiProgram.Sap2000, folder, engine);
        ctx.Offer(HandModel.Tools.Values);
        var log = new List<string>();
        // A case that changes the model's own section gets a section of its own, of another shape or type than the one it is changed to.
        string Before(string name) => name.Contains("frame section", StringComparison.Ordinal)
            ? name.EndsWith("Steel I/Wide Flange", StringComparison.Ordinal)
                ? "define_frame_shape|{\"name\": \"CPM-KF\", \"shape\": \"Concrete Rectangular\", \"material\": \"{CONC}\", \"dims\": {\"D\": 0.7, \"B\": 0.35}}"
                : "define_frame_shape|{\"name\": \"CPM-KF\", \"shape\": \"Steel I/Wide Flange\", \"material\": \"{MAT}\", \"dims\": {\"D\": 0.45, \"B\": 0.19, \"TF\": 0.015, \"TW\": 0.009}}"
            : $"define_shell_type|{{\"name\": \"CPM-KA\", \"kind\": \"slab\", \"modeling\": \"{(name.EndsWith("Membrane", StringComparison.Ordinal) ? "ShellThin" : "Membrane")}\", \"thickness\": 0.27, \"material\": \"{{CONC}}\"}}";
        var cases = EngineCases.Read("sap2000").Where(c => c.Name.StartsWith("kind changed", StringComparison.Ordinal)).Select((c, n) =>
        {
            var steps = c.Steps.Contains(";;SAVE;;", StringComparison.Ordinal) ? c.Steps
                : Before(c.Name) + ";;SAVE;;" + c.Steps.Replace("{FSEC}", "CPM-KF").Replace("{ASEC}", "CPM-KA");
            var cut = steps.IndexOf(";;SAVE;;", StringComparison.Ordinal);
            return (c.Name, First: steps[..cut].Replace("CPM-", $"K{n}-"), Then: steps[(cut + 8)..].Replace("CPM-", $"K{n}-"));
        }).ToList();
        // Several cases a save; a save that is refused is tried again in halves, so only the case that is refused is left out and named.
        List<int> Do(List<int> which, Func<int, string> steps)
        {
            var was = CsiProMax.Model.ModelFile.ToJson(engine.Model);
            try
            {
                foreach (var n in which)
                    foreach (var step in EngineCases.Fill(steps(n), engine.Model).Split(";;").Select(x => x.Trim()).Where(x => x is not ("" or "SAVE")))
                        ctx.Call(step[..step.IndexOf('|')], EngineCases.MergeSame(step[(step.IndexOf('|') + 1)..]));
                engine.SaveIntoOpenedFile();
                return which;
            }
            catch (Exception e)
            {
                engine.Rollback(CsiProMax.Model.ModelFile.FromJson(was), true);
                Console.WriteLine($"      {which.Count} at once: {e.Message.Split('\n')[0]}");
                if (which.Count == 1) { log.Add($"left out {cases[which[0]].Name}: {e.Message.Split('\n')[0]}"); return []; }
            }
            return [.. Do(which[..(which.Count / 2)], steps), .. Do(which[(which.Count / 2)..], steps)];
        }
        var made = Do(Enumerable.Range(0, cases.Count).ToList(), n => cases[n].First);
        File.Copy(work, At("KINDS-00.sdb"), true);
        var changed = Do(made, n => cases[n].Then);
        File.Copy(work, At("KINDS-01.sdb"), true);
        var (old, now) = (Rows(Lines(TextOf(At("KINDS-00.sdb")))), Rows(Lines(TextOf(At("KINDS-01.sdb")))));
        static string Key(Row r) => r.Table + "\u0001" + r.Fields[0].Value + "\u0001" + (r["DOF"] + r["LoadName"] + r["Temp"]);
        var before = old.Where(r => r.Fields.Count > 0).ToLookup(Key);
        var changes = new List<string>();
        foreach (var r in now.Where(r => r.Fields.Count > 0 && Regex.IsMatch(r.Fields[0].Value, "^\"?K\\d+-")))
            foreach (var f in r.Fields.Skip(1).Where(f => f.Key != "GUID" && !before[Key(r)].Any(o => o[f.Key] == f.Value)))
                changes.Add($"KINDS-01\tCHANGE\t{r.Table}|{r.Kind}|{f.Key}\t{before[Key(r)].FirstOrDefault()?[f.Key]}\t{f.Value}\t{r.Fields[0].Key}={r.Fields[0].Value}");
        File.WriteAllLines(At("KINDS.changes.tsv"), changes.Distinct());
        File.WriteAllLines(At("KINDS.cases.txt"), changed.Select(n => $"K{n}-\t{cases[n].Name}").Concat(log));
        Directory.Delete(folder, true);
        File.Delete(work);
        Console.WriteLine($"      {changed.Count} of {cases.Count} kinds changed, {changes.Count} values");
        foreach (var l in log) Console.WriteLine("      " + l);
        if (log.Count > 0) throw new Exception($"{log.Count} left out");
    }

    static string TextOf(string file) => S2kWriter.Write(SdbSave.Open(file)).Text;

    static void Sweep(string file, string folder)
    {
        string? Env(string k) => Environment.GetEnvironmentVariable("CPM_SAP_SINGLE_" + k) is { Length: > 0 } v ? v : null;
        var words = Env("WORDS") is { } w ? JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, Dictionary<string, int>>>>(File.ReadAllText(w))! : [];
        var shard = (Env("SHARD") ?? "0/1").Split('/').Select(int.Parse).ToArray();
        var only = Env("ONLY") is { } o ? new Regex(o, RegexOptions.IgnoreCase) : null;
        var name = Path.GetFileNameWithoutExtension(file);
        var report = Path.Combine(folder, $"{name}.{shard[0]}.tsv");
        var held = Directory.Exists(folder) ? Directory.GetFiles(folder, name + ".*.tsv").SelectMany(File.ReadLines).Select(l => string.Join('\t', l.Split('\t').Take(3))).ToHashSet() : [];
        var known = new HashSet<string>(StringComparer.Ordinal);
        foreach (var b in (Env("BASE") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries))
            foreach (var r in Rows(Lines(TextOf(b)))) foreach (var f in r.Fields) known.Add($"{r.Table}|{r.Kind}|{f.Key}");
        var lines = Lines(TextOf(file));
        var rows = Rows(lines);
        var domains = rows.GroupBy(r => r.Table).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        List<string> Domain(string d) => d == "*FUNCTION" ? rows.Where(r => r.Table.StartsWith("FUNCTION -", StringComparison.Ordinal)).Select(r => r["Name"]).Distinct().ToList()
            : d.Split('|') is var p && domains.TryGetValue(p[0], out var rs) ? rs.Select(r => r[p[1]]).Distinct().ToList() : [];
        var cases = new List<(string What, string Was, string To, int Line, Action<List<string>> Do)>();
        var round = rows.Where(r => r["Shape"] == "Circle").Select(r => r["SectionName"] ?? "").ToHashSet(StringComparer.Ordinal);
        foreach (var r in rows)
            foreach (var (k, v) in r.Fields)
            {
                var what = $"{r.Table}|{r.Kind}|{k}";
                if (Skip(r, k) || only?.IsMatch(what) == false || !known.Add(what)) continue;
                var seen = words.GetValueOrDefault(r.Table)?.GetValueOrDefault(k);
                var to = new List<string>();
                if (Names(r.Table, k) is { } d) { if (Domain(d).FirstOrDefault(x => x != v && !Impossible(r, k, x, round)) is { } other) to.Add(other); }
                // A fillet there is room for, a tenth of the width.
                else if (k == "FilletRadius" && v == "0" && r["t2"] is { } wide && Number(wide)) to.Add((double.Parse(wide, CultureInfo.InvariantCulture) / 10).ToString("G6", CultureInfo.InvariantCulture));
                else if (v is "Yes" or "No") to.Add(v == "Yes" ? "No" : "Yes");
                else if (Number(v) && (seen is null || seen.Keys.Count(Number) * 2 >= seen.Count) )
                {
                    if (Named.Any(n => n.Table == r.Table && n.Field == k)) continue;
                    var x = double.Parse(v, CultureInfo.InvariantCulture);
                    var whole = seen is { Count: > 0 } && seen.Keys.All(s => int.TryParse(s, out _)) || r.Table.StartsWith("OPTIONS - COLORS", StringComparison.Ordinal) && x > 1;
                    to.Add((x == 0 ? whole ? 1 : 0.1 : whole ? x + 1 : double.Parse((x * 1.1).ToString("G6", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture)).ToString("R", CultureInfo.InvariantCulture));
                }
                else if (seen is { Count: <= 60 } && !Named.Any(n => n.Table == r.Table && n.Field == k) && k is not ("Name" or "Notes"))
                    to.AddRange(seen.Keys.Where(s => s != v && s.Length > 0 && !Number(s)).Take(k.Contains("Color", StringComparison.Ordinal) || r.Table.StartsWith("OPTIONS - COLORS", StringComparison.Ordinal) || k == "Data" ? 1 : 60));
                to.RemoveAll(t => Impossible(r, k, t, round));
                foreach (var t in to) cases.Add((what, v, t, r.Line, l => l[r.Line] = Changed(l[r.Line], k, t)));
            }
        // What the engineer types: a name and a note, with the signs a name can hold.
        foreach (var (table, field) in Named)
            if (domains.TryGetValue(table, out var rs))
                foreach (var g in rs.GroupBy(r => r.Kind).Take(6))
                    if (g.LastOrDefault(r => r[field] is { Length: > 0 } n && n is not ("GLOBAL" or "ALL" or "All" or "DEAD" or "MODAL" or "MSSSRC1")) is { } r)
                    {
                        var old = r[field];
                        foreach (var plain in new[] { "CPM NEW 1", "C&A 5% (r2)/x" })
                        {
                            // Put together in one file (CPM_SAP_SINGLE_KEEP) each needs a name of its own.
                            var to = Env("KEEP") is null ? plain : $"{plain} {cases.Count}";
                            if (known.Add($"{table}|{r.Kind}|{field} renamed {plain}") && only?.IsMatch($"{table}|{r.Kind}|{field} renamed") != false)
                                cases.Add(($"{table}|{r.Kind}|{field} renamed", old, to, r.Line, l =>
                                {
                                    foreach (var x in rows) foreach (var (k, v) in x.Fields) if (v == old && Refers(x.Table, k, table, field)) l[x.Line] = Changed(l[x.Line], k, to);
                                }));
                        }
                    }
        foreach (var (table, rs) in domains)
            if (words.GetValueOrDefault(table)?.ContainsKey("Notes") == true)
                foreach (var g in rs.GroupBy(r => r.Kind).Take(12))
                {
                    var r = g.First();
                    var what = $"{table}|{r.Kind}|Notes";
                    if (known.Add(what + " typed") && only?.IsMatch(what) != false) cases.Add((what, r["Notes"], "Checked 5% & rev \"B\"", r.Line, l => l[r.Line] = Changed(l[r.Line], "Notes", "Checked 5% & rev \"B\"")));
                    // A note cleared: the old one stayed with no word (2026-12-23).
                    if (g.FirstOrDefault(x => x["Notes"] is { Length: > 0 }) is { } noted && known.Add(what + " cleared") && only?.IsMatch(what) != false)
                        cases.Add((what, noted["Notes"], "", noted.Line, l => l[noted.Line] = Changed(l[noted.Line], "Notes", "")));
                }
        Console.WriteLine($"      {cases.Count} single changes");
        // The file is read once: its tables are copied for each save, as a save may change the rows it is given.
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
        var save = typeof(SdbSave).GetMethods(flags).Single(m => m.Name == "Save" && m.GetParameters() is { Length: 7 } p && p[1].Name == "opened");
        var filed = ProgramFile.Read(file);
        var opened = SdbSave.Open(file);
        var tables = SdbSave.Tables(opened);
        // Which of the changes the Engine holds: its rows of that table are not the file's.
        static HashSet<string> Flat(List<Dictionary<string, string>>? rows) => (rows ?? []).Select(r => string.Join('\u0001', r.OrderBy(f => f.Key, StringComparer.Ordinal).Select(f => f.Key + "=" + f.Value))).ToHashSet(StringComparer.Ordinal);
        List<int> Dropped(List<int> which)
        {
            var l = new List<string>(lines);
            foreach (var i in which) cases[i].Do(l);
            var now = SdbSave.Tables(S2kReader.Read(string.Join('\n', l), name).Model);
            // A table with fewer new rows than changes lost one of them: each of its changes is tried alone then.
            return which.GroupBy(i => cases[i].What.Split('|')[0]).Where(g => Flat(now.GetValueOrDefault(g.Key)).Except(Flat(tables.GetValueOrDefault(g.Key))).Count() < g.Select(i => cases[i].Line).Distinct().Count()).SelectMany(g => g).ToList();
        }
        SdbSave.Result Save(IEnumerable<int> which, string output)
        {
            var l = new List<string>(lines);
            foreach (var i in which) cases[i].Do(l);
            var m = S2kReader.Read(string.Join('\n', l), name).Model;
            m.Target = "sap2000";
            try { return (SdbSave.Result)save.Invoke(null, [filed, opened, tables.ToDictionary(t => t.Key, t => t.Value.Select(r => new Dictionary<string, string>(r, r.Comparer)).ToList(), tables.Comparer), file, m, output, null])!; }
            catch (System.Reflection.TargetInvocationException e) { throw e.InnerException!; }
        }
        var work = Path.Combine(Path.GetTempPath(), $"cpm-single-{shard[0]}-{name}.sdb");
        static bool Alike(string? x, string y) => x is not null && (x.Replace("\"", "").Equals(y.Replace("\"", ""), StringComparison.OrdinalIgnoreCase)
            || double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out var p) && double.TryParse(y, NumberStyles.Float, CultureInfo.InvariantCulture, out var q) && Math.Abs(p - q) <= 1e-6 * Math.Max(1e-6, Math.Abs(q)));
        bool Holds(int i, Dictionary<string, List<Dictionary<string, string>>> saved)
        {
            var what = cases[i].What.Split('|');
            var field = what[^1].Split(' ')[0];
            var key = Token.Match(lines[cases[i].Line]);
            var (k, v) = (key.Groups[1].Value, key.Groups[2].Value.Trim('"'));
            return (saved.GetValueOrDefault(what[0]) ?? []).Exists(r => Alike(r.GetValueOrDefault(field) ?? (cases[i].To.Length == 0 ? "" : null), cases[i].To) && (k == field || Alike(r.GetValueOrDefault(k), v)));
        }
        var clock = Stopwatch.StartNew();
        void Say(int i, string said, double from) { var c = cases[i]; File.AppendAllText(report, $"{c.What}\t{c.Was}\t{c.To}\t{said.Replace('\n', ' ').Replace("\r", "")}\t{clock.Elapsed.TotalSeconds - from:0.0}\n"); }
        // Several at once first: when they all go in, each does. When not, halves, down to the one that is refused. Two changes of one
        // row go together only when few rows are left, and one that the save does not name is then tried alone.
        void Try(List<int> which, bool whole = false)
        {
            var at = clock.Elapsed.TotalSeconds;
            string said;
            try
            {
                if (which.Count > 1 && !whole)
                {
                    var gone = Dropped(which);
                    foreach (var i in gone) Try([i]);
                    which = which.Except(gone).ToList();
                    if (which.Count == 0) return;
                }
                var s = Save(which, work);
                // Two fields of one row in one save: one the save's steps do not name is tried alone.
                if (s.Written && which.Count > 1)
                {
                    var hidden = which.Where(i => which.Count(j => cases[j].Line == cases[i].Line) > 1 && !s.Edits.Any(e => e.Contains(cases[i].What.Split('|')[^1].Split(' ')[0], StringComparison.OrdinalIgnoreCase))).ToList();
                    foreach (var i in hidden) Try([i]);
                    which = which.Except(hidden).ToList();
                }
                // The proof that nothing is dropped with no word: the value asked for stands in the file written.
                if (s.Written)
                {
                    var saved = CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(work)).Text);
                    var lost = which.Where(i => !Holds(i, saved)).ToList();
                    if (which.Count > 1) foreach (var i in lost) Try([i]);
                    else if (lost.Count > 0) { Say(which[0], "LOST\t" + string.Join("; ", s.Edits.Take(4)), at); return; }
                    which = which.Except(lost).ToList();
                }
                if (s.Written)
                    foreach (var i in which)
                        Say(i, (s.NotProven.Count > 0 ? "WRITTEN (not proven)\t" : "WRITTEN\t") + (which.Count > 1 ? $"with {which.Count - 1} more, {s.Edits.Count(e => !e.StartsWith("results", StringComparison.Ordinal))} edits" : string.Join("; ", s.Edits.Where(e => !e.StartsWith("results", StringComparison.Ordinal)).Take(4))), at);
                if (s.Written) return;
                said = s.Refused.Count > 0 ? "REFUSED\t" + string.Join("; ", s.Refused.Take(which.Count > 1 ? 40 : 4)) : "NOTHING\t";
            }
            catch (Exception e) { said = "ERROR\t" + e.GetType().Name + ": " + e.Message; }
            if (which.Count == 1) { Say(which[0], said, at); return; }
            // Those the refusals name by their row's name, or their table, alone; the rest together again.
            string Key(int i) => Token.Match(lines[cases[i].Line]).Groups[2].Value.Trim('"');
            var named = which.Where(i => said.Contains(cases[i].What.Split('|')[0], StringComparison.OrdinalIgnoreCase) || Key(i).Length > 2 && said.Contains(Key(i), StringComparison.OrdinalIgnoreCase)).ToList();
            if (named.Count > 0 && named.Count < which.Count)
            {
                Try(which.Except(named).ToList(), true);
                if (named.Count > 3) Try(named, true); else foreach (var i in named) Try([i]);
                return;
            }
            Try(which[..(which.Count / 2)], true);
            Try(which[(which.Count / 2)..], true);
        }
        // CPM_SAP_SINGLE_KEEP = a folder: the changes CPM_SAP_SINGLE_GOOD lists (What, Was, To) are put together in as few files as they
        // fit in, with a list of what each holds, for SAP2000 to open and save (coordinator 2026-12-23: prove the not proven ones).
        if (Env("KEEP") is { } keep) { Pack(keep); return; }
        var size = int.Parse(Env("BATCH") ?? "8");
        var left = Enumerable.Range(0, cases.Count).Where(i => !held.Contains($"{cases[i].What}\t{cases[i].Was}\t{cases[i].To}")).GroupBy(i => cases[i].Line).Select(g => new Queue<int>(g)).ToList();
        if (Env("LIST") is { } listed) { File.WriteAllLines(listed, cases.Select(c => $"{c.What}\t{c.Was}\t{c.To}")); return; }
        for (var n = 0; left.Count > 0; n++)
        {
            var batch = left.OrderByDescending(q => q.Count).Take(size).Select(q => q.Dequeue()).ToList();
            // Few rows left with many fields each (a program's preferences): several fields of a row at once.
            while (batch.Count < size && left.Any(q => q.Count > 0)) batch.AddRange(left.Where(q => q.Count > 0).Take(size - batch.Count).Select(q => q.Dequeue()).ToList());
            left.RemoveAll(q => q.Count == 0);
            if (n % shard[1] == shard[0]) Try(batch);
        }
        File.Delete(work);

        void Pack(string into)
        {
            Directory.CreateDirectory(into);
            var good = File.ReadLines(Env("GOOD")!).ToHashSet();
            var list = Path.Combine(into, name + ".changes.tsv");
            var pending = Enumerable.Range(0, cases.Count).Where(i => good.Contains($"{cases[i].What}\t{cases[i].Was}\t{(Renamed(i) ? cases[i].To[..cases[i].To.LastIndexOf(' ')] : cases[i].To)}")).ToList();
            Console.WriteLine($"      {pending.Count} changes to pack");
            string Field(int i) => cases[i].What.Split('|')[^1].Split(' ')[0];
            bool Renamed(int i) => cases[i].What.EndsWith(" renamed", StringComparison.Ordinal);
            // An object's joints one at a time: two of them given the same other joint make no object.
            var (made, alone, tries) = (0, pending.Where(i => cases[i].What.StartsWith("CONNECTIVITY", StringComparison.Ordinal)).ToHashSet(), new Dictionary<int, int>());
            void Keep(List<int> which)
            {
                if (which.Count == 0) return;
                string said;
                List<int> lost = [];
                try
                {
                    var s = Save(which, work);
                    if (s.Written)
                    {
                        var saved = CsiProMax.CsiTables.CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(work)).Text);
                        lost = which.Where(i => !Holds(i, saved)).ToList();
                        if (which.Count == lost.Count) { Later(which); return; }
                        var stem = $"{name}-{++made:00}";
                        File.Copy(work, Path.Combine(into, stem + ".sdb"), true);
                        File.AppendAllLines(list, which.Except(lost).Select(i => $"{stem}\tCHANGE\t{cases[i].What}\t{cases[i].Was}\t{cases[i].To}\t{Token.Match(lines[cases[i].Line]).Value}").Concat(s.NotProven.Select(x => $"{stem}\tNOT PROVEN\t{x}")));
                        pending.RemoveAll(i => which.Contains(i) && !lost.Contains(i));
                        Later(lost);
                        return;
                    }
                    said = string.Join("; ", s.Refused);
                }
                catch (Exception e) { said = e.Message; }
                Console.WriteLine($"      {which.Count} refused, {clock.Elapsed.TotalSeconds:0} s: {(said.Length > 400 ? said[..400] : said)}");
                // Those the refusal names wait for a later file, where each is the only change of its row; the rest go on.
                string Key(int i) => Token.Match(lines[cases[i].Line]).Groups[2].Value.Trim('"');
                var named = which.Where(i => said.Contains(cases[i].What.Split('|')[0], StringComparison.OrdinalIgnoreCase) || Regex.IsMatch(said, @"(?<!\w)" + Regex.Escape(Key(i)) + @"(?!\w)", RegexOptions.IgnoreCase)).ToList();
                if (which.Count == 1) { tries[which[0]] = 9; File.AppendAllText(list, $"-\tREFUSED\t{cases[which[0]].What}\t{cases[which[0]].To}\t{said.Replace('\n', ' ')}\n"); return; }
                if (named.Count > 0 && named.Count < which.Count) { Later(named); Keep(which.Except(named).ToList()); return; }
                Keep(which[..(which.Count / 2)]);
                Keep(which[(which.Count / 2)..]);
            }
            void Later(List<int> which) { foreach (var i in which) { alone.Add(i); tries[i] = tries.GetValueOrDefault(i) + 1; } }
            while (pending.Where(i => tries.GetValueOrDefault(i) < 4).ToList() is { Count: > 0 } left)
            {
                // One value a field, renames by themselves, and one that was refused or lost beside others of its row the only one of its row.
                var renames = Renamed(left[0]);
                var (taken, full, pick) = (new HashSet<(int, string)>(), new HashSet<int>(), new List<int>());
                foreach (var i in left.Where(i => Renamed(i) == renames).OrderByDescending(alone.Contains))
                {
                    var line = cases[i].Line;
                    if (pick.Count >= 250) break;
                    bool Free(int at) => !full.Contains(at) && !(alone.Contains(i) && taken.Any(x => x.Item1 == at)) && !taken.Contains((at, Field(i)));
                    // The row has another value of this field in this file: the same change on another row of its kind that has the field.
                    if (!Free(line) && !renames && cases[i].To.Length > 0)
                    {
                        var (table, kind) = (cases[i].What.Split('|')[0], cases[i].What.Split('|')[1]);
                        if (domains[table].Find(x => Free(x.Line) && x.Kind == kind && x[Field(i)] is { Length: > 0 } v && v != cases[i].To) is { } spare)
                        {
                            var (k, to) = (Field(i), cases[i].To);
                            cases[i] = (cases[i].What, spare[k], to, spare.Line, l => l[spare.Line] = Changed(l[spare.Line], k, to));
                            line = spare.Line;
                        }
                    }
                    if (!Free(line)) continue;
                    taken.Add((line, Field(i)));
                    if (alone.Contains(i) || renames) full.Add(line);
                    pick.Add(i);
                }
                Keep(pick);
                Console.WriteLine($"      {made} files, {pending.Count} changes left, {clock.Elapsed.TotalSeconds:0} s");
            }
            File.AppendAllLines(list, pending.Select(i => $"-\tLEFT\t{cases[i].What}\t{cases[i].Was}\t{cases[i].To}"));
        }
    }
}
