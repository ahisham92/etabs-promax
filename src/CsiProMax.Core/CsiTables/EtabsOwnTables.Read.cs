using System.Text;
using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.CsiTables;

/// <summary>
/// ETABS's own exported tables (Access, Excel, XML or text) back into a model: the rows are put as the lines of its text file and read as
/// that file is, so a model comes in the same by either way. ETABS's own export of a small model could not be read before, as the Engine
/// looked for its own fields in it (CK11-own.accdb, 2026-12-31). A table with nothing to read it is named in the notes.
/// </summary>
public static partial class EtabsOwnTables
{
    /// <summary>Whether tables are ETABS's own: its Program Control, or its story and bay tables, whose fields the Engine's do not have.</summary>
    public static bool Are(IReadOnlyList<ModelTable> tables)
    {
        var program = tables.FirstOrDefault(t => t.Name.Equals("Program Control", StringComparison.OrdinalIgnoreCase));
        if (program is { Rows.Count: > 0 } && program.Field("ProgramName") is >= 0 and var p) return program.Rows[0].ElementAtOrDefault(p) == "ETABS"; // ETABS itself
        return tables.Any(t => t.Name is "Point Bays" or "Beam Bays" or "Column Bays" or "Floor Bays" or "Wall Bays") || tables.Any(t => t.Name == "Story Definitions" && t.Field("Tower") >= 0);
    }

    /// <summary>The tables' model, in the units its Program Control says, else those given.</summary>
    public static StructuralModel Read(IReadOnlyList<ModelTable> tables, Units units, List<string> notes)
    {
        var lines = Text(tables, units, notes);
        var m = E2kReader.Read(lines);
        m.Target = "etabs";
        return m;
    }

    static string Text(IReadOnlyList<ModelTable> tables, Units units, List<string> notes)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var byKey = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in tables)
        {
            var known = fields.Value.GetValueOrDefault(t.Name);
            var keys = t.Fields.Select(f => known?.FirstOrDefault(k => k.Name.Equals(f, StringComparison.OrdinalIgnoreCase) || k.Key.Equals(f, StringComparison.OrdinalIgnoreCase)).Key ?? f).ToList();
            byKey[t.Name] = t.Rows.Select(r =>
            {
                var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (var i = 0; i < keys.Count && i < r.Count; i++) if (!string.IsNullOrEmpty(r[i])) d[keys[i]] = r[i];
                return d;
            }).Where(d => d.Count > 0).ToList();
        }
        List<Dictionary<string, string>> Rows(string table) { used.Add(table); return byKey.GetValueOrDefault(table) ?? []; }
        string V(Dictionary<string, string> r, string key) => r.GetValueOrDefault(key) ?? "";
        string Q(string text) => E2kText.Quote(text);
        double? D(Dictionary<string, string> r, string key) => E2kText.TryNumber(V(r, key), out var v) ? v : null;
        // A field's number after its word, or nothing where the table has none.
        string W(Dictionary<string, string> r, string word, string key) => D(r, key) is { } v ? $" {word} {N(v)}" : "";
        string S(Dictionary<string, string> r, string word, string key) => V(r, key) is { Length: > 0 } v ? $" {word} {Q(v)}" : "";
        var o = new StringBuilder();
        void Head(string heading) => o.Append("\n$ ").AppendLine(heading);
        void L(string line) => o.Append("  ").AppendLine(line);

        // ---- the program, units, stories and grids ----
        var program = Rows("Program Control").FirstOrDefault() ?? [];
        var said = V(program, "CurrUnits").Split(',').Select(x => x.Trim()).ToArray();
        if (said.Length < 3) said = [units.Force, units.Length, units.Temperature];
        Head("PROGRAM INFORMATION"); L($"PROGRAM \"ETABS\" VERSION {Q(V(program, "Version") is { Length: > 0 } version ? version : "23.2.0")}"); // ETABS itself
        Head("CONTROLS"); L($"UNITS {Q(said[0].ToUpperInvariant())} {Q(said[1].ToUpperInvariant())} {Q(said[2].ToUpperInvariant())}");
        if (Rows("Preferences - Tolerance").FirstOrDefault() is { } tolerance && D(tolerance, "MergeTol") is { } merge) L($"PREFERENCE MERGETOL {N(merge)}");
        Head("STORIES - IN SEQUENCE FROM TOP");
        var stories = Rows("Story Definitions");
        if (stories.Select(r => V(r, "Tower")).Distinct(StringComparer.Ordinal).Count() > 1) throw new ArgumentException("Story Definitions: the file has several towers, which this import does not put together.");
        foreach (var r in stories)
            L($"STORY {Q(V(r, "Story"))} HEIGHT {N(D(r, "Height") ?? throw new ArgumentException($"Story Definitions: {V(r, "Story")} has no height."))}{(V(r, "IsMaster") == "Yes" ? " MASTERSTORY \"Yes\"" : "")}"
                + (V(r, "SimilarTo") is { Length: > 0 } similar && similar != "None" ? $" SIMILARTO {Q(similar)}" : "") + (V(r, "IsSpliced") == "Yes" ? W(r, "SPLICEHEIGHT", "SpliceHt") : ""));
        var bottom = Rows("Tower and Base Story Definitions").FirstOrDefault() ?? [];
        L($"STORY {Q(V(bottom, "BSName") is { Length: > 0 } b ? b : "Base")} ELEV {N(D(bottom, "BSElev") ?? 0)}");
        Head("GRIDS");
        foreach (var r in Rows("Grid Definitions - General"))
        {
            if (V(r, "Type") is not ("Cartesian" or "")) { notes.Add($"Grid Definitions - General: the {V(r, "Type")} system {V(r, "Name")} was not read."); continue; }
            var moved = (D(r, "Ux") ?? 0) != 0 || (D(r, "Uy") ?? 0) != 0 || (D(r, "Rz") ?? 0) != 0;
            L($"GRIDSYSTEM {Q(V(r, "Name"))} TYPE \"CARTESIAN\"{W(r, "BUBBLESIZE", "BubbleSize")}{(moved ? $" ORIGINX {N(D(r, "Ux") ?? 0)} ORIGINY {N(D(r, "Uy") ?? 0)} ANGLE {N(D(r, "Rz") ?? 0)}" : "")}"
                + (V(r, "StoryRange") == "User" ? S(r, "TOPSTORY", "TopStory") + S(r, "BOTTOMSTORY", "BotStory") : ""));
        }
        foreach (var r in Rows("Grid Definitions - Grid Lines"))
            if (V(r, "LineType") is { Length: > 0 } dir && dir[0] is 'X' or 'Y' && D(r, "Ordinate") is { } at) L($"GRID {Q(V(r, "Name"))} LABEL {Q(V(r, "ID"))} DIR \"{dir[0]}\" COORD {N(at)}{S(r, "VISIBLE", "Visible")}{S(r, "BUBBLELOC", "BubbleLoc")}");
            else notes.Add($"Grid Definitions - Grid Lines: {V(r, "ID")} is {V(r, "LineType")}, which was not read.");
        Head("DIAPHRAGM NAMES");
        foreach (var r in Rows("Diaphragm Definitions")) L($"DIAPHRAGM {Q(V(r, "Name"))} TYPE {(V(r, "Rigidity") == "Rigid" ? "RIGID" : "SEMIRIGID")}");

        // ---- materials ----
        Head("MATERIAL PROPERTIES");
        var basic = Rows("Material Properties - Basic Mechanical Properties").ToLookup(r => V(r, "Material"));
        var strengths = new[] { "Concrete", "Steel", "Rebar", "Tendon" }.ToDictionary(k => k, k => Rows($"Material Properties - {k} Data").ToLookup(r => V(r, "Material")));
        var limits = Rows("Material Properties - Acceptance Criteria").ToLookup(r => V(r, "Material"));
        var energy = Rows("Material Properties - Hysteresis Parameters - Concrete").ToLookup(r => V(r, "Material"));
        var damping = Rows("Material Properties - Damping Parameters").ToLookup(r => V(r, "Material"));
        foreach (var r in Rows("Material Properties - General"))
        {
            var (name, type) = (V(r, "Material"), V(r, "Type"));
            var x = basic[name].FirstOrDefault() ?? [];
            L($"MATERIAL {Q(name)} TYPE {Q(type)}{S(r, "GRADE", "Grade")}{W(x, "WEIGHTPERVOLUME", "UnitWeight")}");
            var symmetry = V(r, "SymType");
            L($"MATERIAL {Q(name)}{(symmetry.Length > 0 ? $" SYMTYPE {Q(symmetry)}" : "")}{W(x, "E", "E1")}{W(x, "U", "U12")}{W(x, "A", "A1")}");
            if (symmetry is "Orthotropic" or "Anisotropic") notes.Add($"Material Properties - Basic Mechanical Properties: {name} is {symmetry.ToLowerInvariant()}; its first direction was read.");
            var d = strengths.GetValueOrDefault(type)?[name].FirstOrDefault() ?? [];
            if (d.Count > 1)
                L($"MATERIAL {Q(name)}{W(d, "FC", "Fc")}{W(d, "FY", "Fy")}{W(d, "FU", "Fu")}{W(d, "FYE", "Fye")}{W(d, "FUE", "Fue")}{(V(d, "LtWtConc") == "Yes" ? " LTWTCONC \"Yes\"" + W(d, "LTWTFACT", "LtWtFact") : "")}");
            var c = limits[name].FirstOrDefault() ?? [];
            string Up(string word, string key) => D(c, key) is { } v ? $" {word} {N(-v)}" : "";
            var strains = type switch
            {
                "Concrete" => W(d, "STRAINATFC", "SFc") + W(d, "STRAINATULTIMATE", "SCap"),
                "Rebar" => W(d, "STRAINATHARDENING", "SHard") + W(d, "STRAINATULTIMATE", "SCap"),
                _ => W(d, "STRAINATHARDENING", "SHard") + W(d, "STRAINATMAXSTRESS", "SMax") + W(d, "STRAINATRUPTURE", "SRup"),
            };
            var hysteresis = $"{S(d, "HYSTYPE", "SSHysType")}{(V(d, "SSCurveOpt") is { Length: > 0 } curve ? $" SSTYPE {Q(curve == "270 ksi" ? "270ksi" : curve)}" : "")}{(energy[name].FirstOrDefault() is { } e ? W(e, "ENERGYDEGFACT", "EnrgyDegFac") : "")}{strains}{W(d, "FINALSLOPE", "FinalSlope")}"
                + W(c, "IOTENSION", "IOTens") + W(c, "LSTENSION", "LSTens") + W(c, "CPTENSION", "CPTens") + Up("IOCOMPRESSION", "IOComp") + Up("LSCOMPRESSION", "LSComp") + Up("CPCOMPRESSION", "CPComp");
            if (hysteresis.Length > 0) L($"MATERIAL {Q(name)}{hysteresis}");
            if (damping[name].FirstOrDefault() is { } damp && D(damp, "ModalRatio") is { } ratio and not 0) L($"MATERIAL {Q(name)} MODALRATIO {N(ratio)}");
        }
        Head("REBAR DEFINITIONS");
        var bars = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var r in Rows("Reinforcing Bar Sizes"))
            if (D(r, "Area") is { } area && D(r, "Diameter") is { } dia) { bars[V(r, "Name")] = area; L($"REBARDEFINITION {Q(V(r, "Name"))} AREA {N(area)} DIA {N(dia)}"); }

        // ---- frame sections ----
        const string Start = "Frame Section Property Definitions - ";
        string Mods(Dictionary<string, string> r, (string Word, string Key)[] all) => string.Concat(all.Where(x => D(r, x.Key) is { } v && v != 1).Select(x => W(r, x.Word, x.Key)));
        (string, string)[] frameMods = [("AMOD", "AMod"), ("A2MOD", "A2Mod"), ("A3MOD", "A3Mod"), ("JMOD", "JMod"), ("I2MOD", "I2Mod"), ("I3MOD", "I3Mod"), ("MMOD", "MMod"), ("WMOD", "WMod")];
        Head("FRAME SECTIONS");
        foreach (var (shape, (table, sizes)) in Shapes.Append(new("Concrete Rectangular", ("Concrete Rectangular", [("D", "t3"), ("B", "t2")]))).Append(new("Concrete Circle", ("Concrete Circle", [("D", "t3")]))))
            foreach (var r in Rows(Start + table))
            {
                var library = V(r, "FromFile") == "Yes" && V(r, "SectInFile").Length > 0;
                L($"FRAMESECTION {Q(V(r, "Name"))} MATERIAL {Q(V(r, "Material"))} SHAPE {Q(library ? V(r, "SectInFile") : shape)}{(V(r, "RigidZone") == "Yes" ? " AUTORIGIDZONEAREA \"Yes\"" : "")}"
                    + (library ? S(r, "FILE", "FileName") : string.Concat(sizes.Where(x => D(r, x.Key) is { } v && (v != 0 || x.Key != "FilletRad")
                        && !(table == "Steel I/Wide Flange" && (x.Key == "t2b" && D(r, "t2b") == D(r, "t2") || x.Key == "tfb" && D(r, "tfb") == D(r, "tf")))).Select(x => W(r, x.Word, x.Key)))));
                if (Mods(r, frameMods) is { Length: > 0 } mods) L($"FRAMESECTION {Q(V(r, "Name"))}{mods}");
            }
        var auto = Rows(Start + "Auto Select List").GroupBy(r => V(r, "Name"), StringComparer.Ordinal).ToList();
        foreach (var g in auto) L($"FRAMESECTION {Q(g.Key)} SHAPE \"Auto Select\" AUTOSELECTDESIGNTYPE {Q(g.Select(r => V(r, "DesignType")).FirstOrDefault(x => x.Length > 0) ?? "Steel")}");
        Head("AUTO SELECT SECTION LISTS");
        foreach (var g in auto)
            foreach (var some in g.Select(r => V(r, "IncludedSec")).Where(x => x.Length > 0).Chunk(8)) L($"AUTOSECTION {Q(g.Key)} {string.Join(" ", some.Select(Q))}");
        Head("CONCRETE SECTIONS");
        string Bar(Dictionary<string, string> r, string word, string key) => bars.TryGetValue(V(r, key), out var area) ? $" {word} {N(area)}" : "";
        foreach (var r in Rows(Start + "Concrete Column Reinforcing"))
        {
            var circle = V(r, "ReinfConfig") == "Circular";
            L($"CONCRETESECTION {Q(V(r, "Name"))}{S(r, "LONGBARMATERIAL", "RebarMatL")}{S(r, "CONFINEBARMATERIAL", "RebarMatC")} TYPE \"Column\" PATTERN {Q(circle ? "C-" + V(r, "NumBarsCirc") : $"R-{V(r, "NumBars2Dir")}-{V(r, "NumBars3Dir")}")}"
                + $" TRANSREINF {Q(V(r, "IsSpiral") == "Yes" ? "SPIRAL" : "TIES")} DESIGNCHECK {Q(V(r, "IsDesigned") == "Yes" ? "DESIGN" : "CHECK")}{W(r, "COVER", "Cover")}{Bar(r, "LONGBARAREA", "BarSizeLong")}{Bar(r, "CONFINEBARAREA", "BarSizeConf")}{W(r, "CONFINEBARSPACING", "SpacingConf")}"
                + (circle ? "" : W(r, "NUMCONFINEBARS3", "NumCBars3") + W(r, "NUMCONFINEBARS2", "NumCBars2")));
        }
        foreach (var r in Rows(Start + "Concrete Beam Reinforcing"))
            L($"CONCRETESECTION {Q(V(r, "Name"))}{S(r, "LONGBARMATERIAL", "RebarMatL")}{S(r, "CONFINEBARMATERIAL", "RebarMatC")} TYPE \"Beam\"{W(r, "COVERTOP", "TopCover")}{W(r, "COVERBOTTOM", "BotCover")}{W(r, "ATI", "TopIEndArea")}{W(r, "ABI", "BotIEndArea")}{W(r, "ATJ", "TopJEndArea")}{W(r, "ABJ", "BotJEndArea")}");
        Head("TENDON SECTIONS");
        foreach (var r in Rows("Tendon Section Properties")) L($"TENDONSECTION {Q(V(r, "Name"))} MATERIAL {Q(V(r, "Material"))}{W(r, "STRANDAREA", "StrandArea")}");

        // ---- slabs, decks and walls ----
        (string, string)[] shellMods = [.. PropertyDefs.ShellModifiers.Select(k => (k, k is "MMOD" or "WMOD" ? k[..1] + "Mod" : k[..3].ToLowerInvariant() + "Mod"))];
        void Shell(Dictionary<string, string> r, string kind, string rest)
        {
            L($"SHELLPROP {Q(V(r, "Name"))} PROPTYPE {Q(kind)}{rest}");
            if (Mods(r, shellMods) is { Length: > 0 } mods) L($"SHELLPROP {Q(V(r, "Name"))}{mods}");
        }
        string Modelling(Dictionary<string, string> r) => V(r, "ModelType") is { Length: > 0 } model ? $" MODELINGTYPE {Q(model.Replace("-", ""))}" : "";
        Head("SLAB PROPERTIES");
        foreach (var r in Rows("Slab Property Definitions"))
            Shell(r, "Slab", $" MATERIAL {Q(V(r, "Material"))}{Modelling(r)}{(V(r, "OneWayLoad") == "Yes" ? " ONEWAYLOADDIST \"Yes\"" : "")}{S(r, "SLABTYPE", "PropType")}{W(r, "SLABTHICKNESS", "Thickness")}{W(r, "SLABTOTALDEPTH", "Depth")}{W(r, "SLABSTEMWIDTHTOP", "WidthTop")}{W(r, "SLABSTEMWIDTHBOT", "WidthBot")}{W(r, "SLABRIBSPACING1", "RibSpacing1")}{W(r, "SLABRIBSPACING2", "RibSpacing2")}");
        Head("DECK PROPERTIES");
        foreach (var r in Rows("Deck Property Definitions"))
            Shell(r, "Deck", S(r, "DECKTYPE", "DeckType") + S(r, "CONCMATERIAL", "MaterialSlb") + S(r, "DECKMATERIAL", "MaterialDck") + W(r, "DECKSLABDEPTH", "SlabDepth") + W(r, "DECKRIBDEPTH", "RibDepth") + W(r, "DECKRIBWIDTHTOP", "RibWidthTop")
                + W(r, "DECKRIBWIDTHBOTTOM", "RibWidthBot") + W(r, "DECKRIBSPACING", "RibSpacing") + W(r, "DECKSHEARTHICKNESS", "DeckShrThk") + W(r, "DECKUNITWEIGHT", "DeckUnitWt") + W(r, "SHEARSTUDDIAM", "StudDiam") + W(r, "SHEARSTUDHEIGHT", "StudHeight") + W(r, "SHEARSTUDFU", "StudFu"));
        Head("WALL PROPERTIES");
        foreach (var r in Rows("Wall Property Definitions - Specified")) Shell(r, "Wall", $" MATERIAL {Q(V(r, "Material"))}{Modelling(r)}{W(r, "WALLTHICKNESS", "Thickness")}{(V(r, "RigidZone") == "Yes" ? " AUTORIGIDZONEAREA \"Yes\"" : "")}");
        foreach (var g in Rows("Wall Property Definitions - Auto Select List").GroupBy(r => V(r, "Name"), StringComparer.Ordinal))
        {
            L($"SHELLPROP {Q(g.Key)} PROPTYPE \"Wall\" AUTOSELECTLIST \"Yes\"{S(g.First(), "AUTOSELECTWALLSTARTPROP", "StartProp")}");
            L($"SHELLPROP {Q(g.Key)} AUTOSELECTWALLSECTION {string.Join(" ", g.Select(r => Q(V(r, "IncludedPrp"))))}");
        }

        // ---- links, panel zones and labels ----
        Head("AREA SPRING PROPERTIES");
        foreach (var r in Rows("Spring Property Definitions - Area Springs"))
            if (V(r, "NonlinOpt3") is "None" or "") L($"AREASPRING {Q(V(r, "Name"))}{W(r, "U1", "StiffU1")}{W(r, "U2", "StiffU2")}{W(r, "U3", "StiffU3")}");
            else notes.Add($"Spring Property Definitions - Area Springs: {V(r, "Name")} is nonlinear and was not read.");
        Head("LINK PROPERTIES");
        foreach (var r in Rows("Link Property Definitions - Linear"))
        {
            string[] dofs = ["U1", "U2", "U3", "R1", "R2", "R3"];
            L($"LINKPROP {Q(V(r, "Name"))} TYPE \"LINEAR\"");
            for (var k = 0; k < 6; k++)
                if (V(r, dofs[k] + "Status") == "Fixed") L($"LINKPROP {Q(V(r, "Name"))} DOF \"{dofs[k]}\" FIXED \"YES\"");
                else if (V(r, dofs[k] + "Status") == "Active") L($"LINKPROP {Q(V(r, "Name"))} DOF \"{dofs[k]}\"");
            var stiff = string.Concat(Enumerable.Range(0, 6).Where(k => V(r, dofs[k] + "Status") == "Active").Select(k => W(r, dofs[k] + "STIFF", $"StiffU{k + 1}") + (D(r, $"DampU{k + 1}") is { } damp && damp != 0 ? $" {dofs[k]}DAMP {N(damp)}" : "")));
            if (stiff.Length > 0) L($"LINKPROP {Q(V(r, "Name"))}{stiff}");
        }
        Head("PIER/SPANDREL NAMES");
        foreach (var r in Rows("Pier Label Definitions")) L($"PIERNAME {Q(V(r, "Name"))}");
        foreach (var r in Rows("Spandrel Label Definitions")) L($"SPANDRELNAME {Q(V(r, "Name"))}");

        // ---- points, lines and areas ----
        int Below(string word) => word switch { "" or "Same" => 0, "Below" => 1, _ => int.TryParse(word, out var n) ? n : throw new ArgumentException($"The story of an end is '{word}', which was not read.") };
        Head("POINT COORDINATES");
        foreach (var r in Rows("Point Bays"))
            L($"POINT {Q(V(r, "Label"))} {N(D(r, "X") ?? throw new ArgumentException($"Point Bays: {V(r, "Label")} has no X."))} {N(D(r, "Y") ?? 0)}{(D(r, "DZBelow") is { } down and not 0 ? " " + N(down) : "")}");
        Head("LINE CONNECTIVITIES");
        foreach (var (table, word) in new[] { ("Column Bays", "COLUMN"), ("Beam Bays", "BEAM"), ("Brace Bays", "BRACE") })
            foreach (var r in Rows(table)) L($"LINE {Q(V(r, "Label"))} {word} {Q(V(r, "PointBayI"))} {Q(V(r, "PointBayJ"))} {Below(V(r, "IEndStory"))}");
        Head("AREA CONNECTIVITIES");
        foreach (var (table, word) in new[] { ("Floor Bays", "FLOOR"), ("Wall Bays", "PANEL"), ("Null Area Bays", "AREA") })
            foreach (var g in Rows(table).GroupBy(r => V(r, "Label"), StringComparer.Ordinal))
            {
                var corners = g.OrderBy(r => D(r, "PointNumber") ?? 0).ToList();
                L($"AREA {Q(g.Key)} {word} {corners.Count} {string.Join(" ", corners.Select(r => Q(V(r, "PointBay"))))} {string.Join(" ", corners.Select(r => Below(V(r, "PointStory"))))}");
            }
        // ---- assignments: every object is on its story once, with what each table says of it ----
        var objects = new Dictionary<string, Dictionary<(string Label, string Story), StringBuilder>> { ["Joint"] = [], ["Frame"] = [], ["Area"] = [] };
        var unique = new Dictionary<(string Kind, string Unique), (string, string)>();
        foreach (var (table, kind, bay) in new[] { ("Point Object Connectivity", "Joint", "PointBay"), ("Column Object Connectivity", "Frame", "ColumnBay"), ("Beam Object Connectivity", "Frame", "BeamBay"), ("Brace Object Connectivity", "Frame", "BraceBay"),
            ("Floor Object Connectivity", "Area", "FloorBay"), ("Wall Object Connectivity", "Area", "WallBay"), ("Null Area Object Connectivity", "Area", "AreaBay") })
            foreach (var r in Rows(table))
                if (V(r, bay).Length > 0 && V(r, "Story").Length > 0)
                {
                    unique[(kind, V(r, "UniqueName"))] = (V(r, bay), V(r, "Story"));
                    if (kind != "Joint") objects[kind].TryAdd((V(r, bay), V(r, "Story")), new());
                }
        var byGroup = Rows("Group Assignments").ToLookup(r => V(r, "GroupName"));
        Head("GROUPS");
        foreach (var r in Rows("Group Definitions"))
            if (V(r, "Name") is { Length: > 0 } group && group != "All")
            {
                L($"GROUP {Q(group)}");
                foreach (var (key, word) in new[] { ("Steel", "STEELDESIGN"), ("Concrete", "CONCRETEDESIGN"), ("Composite", "COMPOSITEDESIGN") }) if (V(r, key) == "Yes") L($"GROUP {Q(group)} {word}");
                foreach (var x in byGroup[group])
                    if (V(x, "ObjectType") switch { "Line" or "Frame" => ("LINE", "Frame"), "Area" or "Shell" => ("AREA", "Area"), "Point" or "Joint" => ("POINT", "Joint"), _ => ("", "") } is var (what, kind) && kind.Length > 0 && unique.TryGetValue((kind, V(x, "UniqueName")), out var member))
                        L($"GROUP {Q(group)} {what} {Q(member.Item1)} {Q(member.Item2)}");
            }

        void Assign(string kind, string table, Func<Dictionary<string, string>, string?> words)
        {
            var not = new HashSet<string>(StringComparer.Ordinal);
            foreach (var r in Rows(table))
            {
                var at = V(r, "Label").Length > 0 && V(r, "Story").Length > 0 ? (V(r, "Label"), V(r, "Story")) : unique.GetValueOrDefault((kind, V(r, "UniqueName")));
                if (at.Item1 is not { Length: > 0 }) { not.Add(V(r, "UniqueName")); continue; }
                if (words(r) is not { } said) { not.Add(at.Item1); continue; }
                if (said.Length == 0) continue;
                if (!objects[kind].TryGetValue(at, out var line)) objects[kind][at] = line = new();
                line.Append(said);
            }
            if (not.Count > 0) notes.Add($"{table}: {string.Join(", ", not.Take(5))}{(not.Count > 5 ? $" and {not.Count - 5} more" : "")} not read.");
        }
        Assign("Joint", "Joint Assignments - Restraints", r => new[] { "UX", "UY", "UZ", "RX", "RY", "RZ" }.Where(d => V(r, d) == "Yes").ToList() is { Count: > 0 } held ? $" RESTRAINT {Q(string.Join(" ", held))}" : "");
        Assign("Joint", "Joint Assignments - Diaphragms", r => V(r, "Diaphragm") switch { "From Shell Object" or "From Area" or "" => "", "None" or "Disconnected" => " DIAPH \"DISCONNECT\"", var d => $" DIAPH {Q(d)}" });
        Assign("Joint", "Joint Assignments - Floor Meshing Option", r => S(r, "INCLUDEINANALYSISMESH", "IncludeInMesh"));
        Assign("Joint", "Joint Assignments - Springs", r => S(r, "SPRINGPROP", "SpringProp"));
        Assign("Joint", "Joint Assignments - Panel Zone", r => S(r, "PANELZONE", "PanelZone"));
        Assign("Frame", "Frame Assignments - Section Properties", r => V(r, "AutoSelect") is { Length: > 0 } list && list != "None" ? $" SECTION {Q(list)}" : V(r, "SectProp") is { Length: > 0 } section ? $" SECTION {Q(section)}" : "");
        Assign("Frame", "Frame Assignments - Local Axes", r => W(r, "ANG", "Angle"));
        Assign("Frame", "Frame Assignments - Property Modifiers", r => Mods(r, frameMods));
        Assign("Frame", "Frame Assignments - Releases and Partial Fixity", r =>
        {
            string[] ends = ["PI", "PJ", "V2I", "V2J", "V3I", "V3J", "TI", "TJ", "M2I", "M2J", "M3I", "M3J"];
            if (ends.Any(k => D(r, k + "Spring") is { } spring && spring != 0)) return null;
            return ends.Where(k => V(r, k) == "Yes").ToList() is { Count: > 0 } free ? $" RELEASE {Q(string.Join(" ", free))}" : "";
        });
        Assign("Frame", "Frame Assignments - Insertion Point", r =>
        {
            if (new[] { "XI", "YI", "ZI", "XJ", "YJ", "ZJ" }.Any(k => D(r, k) is { } v && v != 0) || V(r, "Mirror2") == "Yes" || V(r, "Mirror3") == "Yes") return null;
            var number = V(r, "CardinalPt").Split(' ')[0];
            return (number is "" or "10" ? "" : $" CARDINALPT {number}") + (V(r, "OffsetCSys") == "Local" ? " OFFSETSYS LOCAL" : "") + (V(r, "NoTransform") == "No" ? " TRANSFORMSTIFF \"Yes\"" : "");
        });
        Assign("Frame", "Frame Assignments - End Length Offsets", r => V(r, "OffsetOpt") == "Auto" ? (D(r, "RigidFact") is { } rigid and not 0 ? $" RIGIDZONE {N(rigid)}" : "") : W(r, "LENGTHOFFI", "OffsetI") + W(r, "LENGTHOFFJ", "OffsetJ") + W(r, "RIGIDZONE", "RigidFact"));
        Assign("Frame", "Frame Assignments - Output Stations", r => W(r, "MAXSTASPC", "MaxSpacing") + W(r, "MINNUMSTA", "MinStations"));
        Assign("Frame", "Frame Assignments - Frame Auto Mesh Options", r => V(r, "AutoMesh") == "Yes" ? $" AUTOMESH \"YES\"{(V(r, "AtIntersect") == "Yes" ? " MESHATINTERSECTIONS \"YES\"" : "")}{(V(r, "MinNumber") == "Yes" ? " MESHMINSEGMENTS \"YES\"" + W(r, "MINMESHSEGMENTS", "NumSegments") : "")}" : "");
        Assign("Frame", "Frame Assignments - Pier Labels", r => S(r, "PIER", "PierLabel"));
        Assign("Area", "Area Assignments - Section Properties", r => V(r, "SectProp") is { Length: > 0 } section and not "None" ? $" SECTION {Q(section)}" : "");
        foreach (var r in byKey.GetValueOrDefault("Area Assignments - Section Properties") ?? [])
            if (V(r, "SectProp") == "None" && V(r, "PropType") == "Opening" && objects["Area"].TryGetValue((V(r, "Label"), V(r, "Story")), out var hole)) hole.Append(" OPENING \"Yes\"");
        Assign("Area", "Area Assignments - Diaphragms", r => V(r, "Diaphragm") is { Length: > 0 } d and not "None" ? $" DIAPH {Q(d)}" : "");
        Assign("Area", "Area Assignments - Local Axes", r => W(r, "ANG", "Angle"));
        Assign("Area", "Area Assignments - Pier Labels", r => S(r, "PIER", "PierName"));
        Assign("Frame", "Frame Assignments - Spandrel Labels", r => S(r, "SPANDREL", "SpandLabel"));
        Assign("Frame", "Frame Assignments - Line Springs", r => S(r, "SPRINGPROP", "SpringProp"));
        Assign("Area", "Area Assignments - Spandrel Labels", r => S(r, "SPANDREL", "SpandName"));
        Assign("Area", "Area Assignments - Area Springs", r => S(r, "SPRINGPROP", "SpringProp"));
        Assign("Area", "Area Assignments - Stiffness Modifiers", r => Mods(r, AreaMods));
        Assign("Area", "Area Assignments - Floor Auto Mesh Options", r => V(r, "MeshOption") switch
        {
            "Default" => " OBJMESHTYPE \"DEFAULT\"" + Edge(r),
            "Auto Cookie Cut" => $" OBJMESHTYPE \"AUTOMESH\"{(V(r, "AtBeams") == "Yes" ? " MESHAT \"BEAMS\"" : "")}{(V(r, "AtWalls") == "Yes" ? " MESHAT \"WALLS\"" : "")}{(V(r, "AtGrids") == "Yes" ? " MESHAT \"GRIDS\"" : "")}{(V(r, "Submesh") == "Yes" ? W(r, "MAXMESHSIZE", "SubmeshSize") : "")}{Edge(r)}",
            "Mesh N1 x N2" => $" OBJMESHTYPE \"MESHN1XN2\"{W(r, "MESHFLOORN1", "N1")}{W(r, "MESHFLOORN2", "N2")}{Edge(r)}",
            _ => null,
        });
        Assign("Area", "Area Assignments - Wall Auto Mesh Options", r => V(r, "MeshOption") switch
        {
            "Default" => " OBJMESHTYPE \"DEFAULT\"" + Edge(r), "Auto Rectangular" => " OBJMESHTYPE \"AUTOMESH\"" + Edge(r),
            "Mesh Nv x Nh" => $" OBJMESHTYPE \"AUTOMESH\"{W(r, "MESHVERT", "Nv")}{W(r, "MESHHORIZ", "Nh")}{Edge(r)}", _ => null,
        });
        string Edge(Dictionary<string, string> r) => V(r, "Restraints") is { Length: > 0 } held ? $" ADDRESTRAINT {Q(held)}" : "";
        Assign("Area", "Area Assignments - Insertion Point", r => new[] { "Offset1", "Offset2", "Offset3" }.Any(k => D(r, k) is { } v && v != 0) ? null
            : objects["Area"].TryGetValue((V(r, "Label"), V(r, "Story")), out var had) && had.ToString().Contains(" OPENING ", StringComparison.Ordinal) ? "" : $" CARDINALPOINT {Q(V(r, "CardinalPt").ToUpperInvariant())}{S(r, "TRANSFORMSTIFFNESSFOROFFSETS", "Transform")}");
        foreach (var (kind, heading, word) in new[] { ("Joint", "POINT ASSIGNS", "POINTASSIGN"), ("Frame", "LINE ASSIGNS", "LINEASSIGN"), ("Area", "AREA ASSIGNS", "AREAASSIGN") })
        {
            Head(heading);
            foreach (var ((label, story), line) in objects[kind]) L($"{word} {Q(label)} {Q(story)}{line}");
        }

        // ---- load patterns and loads ----
        Head("LOAD PATTERNS");
        foreach (var r in Rows("Load Pattern Definitions")) L($"LOADPATTERN {Q(V(r, "Name"))} TYPE {Q(V(r, "Type"))} SELFWEIGHT {N(D(r, "SelfWtMult") ?? 0)}");
        foreach (var r in Rows("Load Pattern Definitions - Auto Seismic - User Coefficient").Where(r => V(r, "IsAuto") != "Yes" && V(r, "C").Length > 0))
        {
            var dirs = new[] { ("XDir", "X"), ("XDirPlusE", "X+ECC"), ("XDirMinusE", "X-ECC"), ("YDir", "Y"), ("YDirPlusE", "Y+ECC"), ("YDirMinusE", "Y-ECC") }.Where(x => V(r, x.Item1) == "Yes").Select(x => x.Item2);
            L($"SEISMIC {Q(V(r, "Name"))} \"User Coefficient\" DIR {Q(string.Join(" ", dirs))}{W(r, "ECC", "EccRatio")}{S(r, "TOPSTORY", "TopStory")}{S(r, "BOTTOMSTORY", "BotStory")}{W(r, "SHEARCOEFF", "C")}{W(r, "HEIGHTEXPONENT", "K")}");
        }
        foreach (var (year, table) in new[] { ("ASCE 7-10", "Load Pattern Definitions - Auto Wind - ASCE 7-10"), ("ASCE 7-16", "Load Pattern Definitions - Auto Wind - ASCE 7-16") })
            foreach (var r in Rows(table).Where(r => V(r, "IsAuto") != "Yes" && V(r, "WindSpeed").Length > 0))
            {
                var from = V(r, "Exposure") switch { "Shells" => "AREAS", "Frames" => "FRAMES", _ => "DIAPHRAGMS" };
                L($"WIND {Q(V(r, "Name"))} {Q(year)} EXPOSUREFROM \"{from}\"{(from == "DIAPHRAGMS" ? V(r, "UserCp") == "Yes" ? W(r, "WINDWARDCP", "UserCpw") + W(r, "LEEWARDCP", "UserCpl") : " USERCP \"No\"" : "")}{S(r, "TOPSTORY", "TopStory")}{S(r, "BOTTOMSTORY", "BotStory")}{(V(r, "Parapet") == "Yes" ? W(r, "PARAPETHEIGHT", "ParapetHt") : "")}"
                    + $"{W(r, "SPEED", "WindSpeed")}{S(r, "EXPOSURE", "ExpType")}{W(r, "KE", "GrdElevFact")}{W(r, "KZT", "kzt")}{W(r, "GUSTFACTOR", "GustFact")}{W(r, "KD", "Kd")}{W(r, "SGRATIO", "SolidGross")}{(V(r, "ASCECase") is { Length: > 0 } which ? $" CASE {(which == "Create All" ? "ALL" : which)}" : "")}{W(r, "E1", "e1")}{W(r, "E2", "e2")}");
            }
        void Loads(string heading, string word, string kind, string table, Func<Dictionary<string, string>, string?> words)
        {
            var not = 0;
            foreach (var r in Rows(table))
            {
                var at = V(r, "Label").Length > 0 && V(r, "Story").Length > 0 ? (V(r, "Label"), V(r, "Story")) : unique.GetValueOrDefault((kind, V(r, "UniqueName")));
                if (at.Item1 is not { Length: > 0 } || words(r) is not { } said) { not++; continue; }
                L($"{word} {Q(at.Item1)} {Q(at.Item2)}{said}");
            }
            if (not > 0) notes.Add($"{table}: {not} row{(not == 1 ? "" : "s")} not read.");
        }
        string? Dir(Dictionary<string, string> r) => V(r, "Dir") switch { "Gravity" => "GRAV", "Global-X" or "X" => "X", "Global-Y" or "Y" => "Y", "Global-Z" or "Z" => "Z", "Local-1" => "1", "Local-2" => "2", "Local-3" => "3",
            "X Projected" => "XPROJ", "Y Projected" => "YPROJ", "Gravity Projected" => "GRAVPROJ", _ => null };
        Head("POINT OBJECT LOADS");
        Loads("", "POINTLOAD", "Joint", "Joint Loads Assignments - Force", r => $" TYPE \"FORCE\" LC {Q(V(r, "LoadPattern"))}{string.Concat(new[] { "FX", "FY", "FZ", "MX", "MY", "MZ" }.Where(k => D(r, k) is { } v && v != 0).Select(k => W(r, k, k)))}");
        Head("FRAME OBJECT LOADS");
        Loads("", "LINELOAD", "Frame", "Frame Loads Assignments - Distributed", r =>
        {
            if (Dir(r) is not { } dir || V(r, "LoadType") is not ("Force" or "Moment")) return null;
            var moment = V(r, "LoadType") == "Moment";
            var (a, b2, ra, rb) = (D(r, moment ? "MomentA" : "ForceA"), D(r, moment ? "MomentB" : "ForceB"), D(r, "RelDistA"), D(r, "RelDistB"));
            if (a is null || b2 is null || ra is null || rb is null) return null;
            var kind = moment ? "M" : "F";
            return a == b2 && ra == 0 && rb == 1 ? $" TYPE \"UNIF{kind}\" DIR \"{dir}\" LC {Q(V(r, "LoadPattern"))} {kind}VAL {N(a.Value)}"
                : $" TYPE \"TRAP{kind}\" DIR \"{dir}\" LC {Q(V(r, "LoadPattern"))} {kind}START {N(a.Value)} {kind}END {N(b2.Value)} RDSTART {N(ra.Value)} RDEND {N(rb.Value)}";
        });
        Loads("", "LINELOAD", "Frame", "Frame Loads Assignments - Point", r => Dir(r) is { } dir && D(r, "RelDist") is { } rel && D(r, V(r, "LoadType") == "Moment" ? "Moment" : "Force") is { } value
            ? $" TYPE \"POINT{(V(r, "LoadType") == "Moment" ? "M" : "F")}\" DIR \"{dir}\" LC {Q(V(r, "LoadPattern"))} {(V(r, "LoadType") == "Moment" ? "M" : "F")}VAL {N(value)} RDIST {N(rel)}" : null);
        Loads("", "LINELOAD", "Frame", "Frame Loads Assignments - Temperature", r => D(r, "Temp") is { } t && V(r, "TempType") is "Temperature" or "" ? $" TYPE \"TEMP\" LC {Q(V(r, "LoadPattern"))} T {N(D(r, "Temp") ?? 0)}" : null);
        Head("SHELL UNIFORM LOAD SETS");
        foreach (var r in Rows("Shell Uniform Load Sets")) L($"SHELLUNIFORMLOADSET {Q(V(r, "Name"))} LOADPAT {Q(V(r, "LoadPattern"))}{W(r, "VALUE", "LoadValue")}");
        Head("SHELL OBJECT LOADS");
        Loads("", "AREALOAD", "Area", "Area Load Assignments - Uniform", r => Dir(r) is { } dir && D(r, "Load") is { } value ? $" TYPE \"UNIFF\" DIR \"{dir}\" LC {Q(V(r, "LoadPattern"))} FVAL {N(value)}" : null);
        Loads("", "AREALOAD", "Area", "Area Load Assignments - Uniform Load Sets", r => $" TYPE \"UNIFLOADSET\" {Q(V(r, "LoadSet"))}");
        Loads("", "AREALOAD", "Area", "Area Load Assignments - Temperature", r => D(r, "TempChange") is { } t ? $" TYPE \"TEMP\" LC {Q(V(r, "LoadPattern"))} T {N(t)}" : null);

        Loads("", "AREALOAD", "Area", "Area Load Assignments - Non-uniform", r => Dir(r) is { } dir && new[] { "A", "B", "C", "D" }.All(k => D(r, k) is not null)
            ? $" TYPE \"NONUNIF\" DIR \"{dir}\" LC {Q(V(r, "LoadPattern"))}{W(r, "A", "A")}{W(r, "B", "B")}{W(r, "C", "C")}{W(r, "D", "D")} RESTRICTION {Q(V(r, "Restriction") == "Zero Negative Values" ? "Zero Negative" : "All")}" : null);

        // ---- functions, mass, cases and combinations ----
        Head("FUNCTIONS");
        foreach (var g in Rows("Functions - Time History - User Defined").GroupBy(r => V(r, "Name"), StringComparer.Ordinal))
        {
            L($"FUNCTION {Q(g.Key)} FUNCTYPE \"HISTORY\" HISTTYPE \"USER\"");
            L($"FUNCTION {Q(g.Key)} TIMEVAL {Q(string.Join("  ", g.Select(r => $"{N(D(r, "Time") ?? 0)}  {N(D(r, "Value") ?? 0)}")))}");
        }
        foreach (var g in Rows("Functions - Response Spectrum - User Defined").GroupBy(r => V(r, "Name"), StringComparer.Ordinal))
        {
            L($"FUNCTION {Q(g.Key)} FUNCTYPE \"SPECTRUM\"{W(g.First(), "DAMPRATIO", "DampRatio")} SPECTYPE \"USER\"");
            L($"FUNCTION {Q(g.Key)} TIMEVAL {Q(string.Join("  ", g.Select(r => $"{N(D(r, "Period") ?? 0)}  {N(D(r, "Value") ?? 0)}")))}");
        }
        foreach (var (table, kind, type) in new[] { ("Functions - Power Spectral Density - User Defined", "POWERSPECDENSITY", "PSDTYPE"), ("Functions - Steady State - User Defined", "STEADYSTATE", "SSTYPE") })
            foreach (var g in Rows(table).GroupBy(r => V(r, "Name"), StringComparer.Ordinal))
            {
                L($"FUNCTION {Q(g.Key)} FUNCTYPE \"{kind}\" {type} \"USER\" FREQUNIT \"HZ\"");
                L($"FUNCTION {Q(g.Key)} TIMEVAL {Q(string.Join("  ", g.Select(r => $"{N(D(r, "Frequency") ?? 0)}  {N(D(r, "Value") ?? 0)}")))}");
            }
        Head("MASS SOURCE");
        foreach (var g in Rows("Mass Source Definition").GroupBy(r => V(r, "Name"), StringComparer.Ordinal))
        {
            var r = g.First();
            string Flag(string word, string key) => V(r, key) is { Length: > 0 } v ? $" {word} {Q(v)}" : "";
            L($"MASSSOURCE {Q(g.Key)}{Flag("INCLUDEELEMENTS", "SourceSelf")}{Flag("INCLUDEADDEDMASS", "SourceAdded")}{Flag("INCLUDELOADS", "SourceLoads")}{Flag("INCLUDEMOVE", "MoveMass")}{Flag("INCLUDELATERALMASS", "IncLateral")}{Flag("INCLUDEVERTICALMASS", "IncVertical")}{Flag("LUMPATSTORIES", "LumpMass")}{Flag("ISDEFAULT", "IsDefault")}");
            foreach (var load in g.Where(x => V(x, "LoadPattern").Length > 0)) L($"MASSSOURCELOAD {Q(g.Key)} {Q(V(load, "LoadPattern"))} {N(D(load, "Multiplier") ?? 1)}");
        }
        Head("LOAD CASES");
        var made = new HashSet<string>(StringComparer.Ordinal);
        foreach (var g in Rows("Load Case Definitions - Linear Static").GroupBy(r => V(r, "Name"), StringComparer.Ordinal))
        {
            made.Add(g.Key);
            var from = V(g.First(), "NonlinCase");
            L($"LOADCASE {Q(g.Key)} TYPE \"Linear Static\" INITCOND {Q(from.Length > 0 ? from : V(g.First(), "StiffType") == "P-Delta" || V(g.First(), "StiffType").Length == 0 ? "PRESET" : "NONE")}");
            foreach (var r in g)
                if (V(r, "LoadType") is "Load" or "Load Pattern" or "") L($"LOADCASE {Q(g.Key)} LOADPAT {Q(V(r, "LoadName"))} SF {N(D(r, "LoadSF") ?? 1)}");
                else notes.Add($"Load Case Definitions - Linear Static: {g.Key}'s {V(r, "LoadName")} was not read.");
        }
        foreach (var r in Rows("Modal Case Definitions - Eigen"))
        {
            if (!made.Add(V(r, "Name"))) continue;
            L($"LOADCASE {Q(V(r, "Name"))} TYPE \"Modal - Eigen\" INITCOND {Q(V(r, "NonlinCase") is { Length: > 0 } from ? from : V(r, "StiffType") is "P-Delta" or "" ? "PRESET" : "NONE")}");
            L($"LOADCASE {Q(V(r, "Name"))}{W(r, "MAXMODES", "MaxModes")}{W(r, "MINMODES", "MinModes")}{W(r, "EIGENSHIFTFREQ", "FreqShift")}{W(r, "EIGENCUTOFF", "CutoffFreq")}{W(r, "EIGENTOL", "ConvTol")}");
        }
        foreach (var g in Rows("Modal Case Definitions - Ritz").GroupBy(r => V(r, "Name"), StringComparer.Ordinal))
        {
            var r = g.First();
            if (g.Any(x => V(x, "LoadType") != "Accel")) { notes.Add($"Modal Case Definitions - Ritz: {g.Key} not read."); continue; }
            if (!made.Add(g.Key)) continue;
            L($"LOADCASE {Q(g.Key)} TYPE \"Modal - Ritz\" INITCOND {Q(V(r, "NonlinCase") is { Length: > 0 } from ? from : V(r, "StiffType") is "P-Delta" or "" ? "PRESET" : "NONE")}");
            foreach (var x in g) L($"LOADCASE {Q(g.Key)} ACCEL {Q(V(x, "LoadName").Replace("Accel ", ""))}");
            L($"LOADCASE {Q(g.Key)}{W(r, "MAXMODES", "MaxModes")}{W(r, "MINMODES", "MinModes")}");
        }
        var constant = Rows("Load Case Definitions - Damping - Modal").Where(r => V(r, "DampType") == "Constant").ToLookup(r => V(r, "Name"));
        foreach (var g in Rows("Load Case Definitions - Response Spectrum").GroupBy(r => V(r, "Name"), StringComparer.Ordinal))
        {
            var r = g.First();
            if (V(r, "ModalCombo") is not ("CQC" or "SRSS" or "ABS" or "") || constant[g.Key].FirstOrDefault() is not { } damp || g.Any(x => (D(x, "Angle") ?? 0) != 0)) { notes.Add($"Load Case Definitions - Response Spectrum: {g.Key} not read."); continue; }
            made.Add(g.Key);
            L($"LOADCASE {Q(g.Key)} TYPE \"Response Spectrum\"{S(r, "MODALCASE", "ModalCase")}");
            foreach (var x in g) L($"LOADCASE {Q(g.Key)} ACCEL {Q(V(x, "LoadName"))}{S(x, "FUNC", "Function")}{W(x, "SF", "TransAccSF")}");
            L($"LOADCASE {Q(g.Key)} MODALDAMPTYPE \"Constant\"{W(damp, "CONSTDAMP", "ConstDamp")}{(D(r, "EccenRatio") is { } ecc and not 0 ? $" ECCENRATIOTYPICAL {N(ecc)}" : "")}{(V(r, "ModalCombo") is "SRSS" or "ABS" ? $" MODECOMBO {Q(V(r, "ModalCombo"))}" : "")}{(V(r, "DirCombo") is { Length: > 0 } dir and not "SRSS" ? $" DIRCOMBO {Q(dir)}" : "")}");
        }
        var gone = Rows("Load Case Definitions - Summary").Select(r => V(r, "Name")).Where(n => n.Length > 0 && !made.Contains(n)).ToList();
        if (gone.Count > 0) notes.Add($"Load Case Definitions: {string.Join(", ", gone.Take(8))}{(gone.Count > 8 ? $" and {gone.Count - 8} more" : "")} not read, as their kinds are not ones this import knows.");
        Head("LOAD COMBINATIONS");
        var combos = Rows("Load Combination Definitions").GroupBy(r => V(r, "Name"), StringComparer.Ordinal).ToList();
        var names = combos.Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var g in combos)
        {
            L($"COMBO {Q(g.Key)} TYPE {Q(g.Select(r => V(r, "Type")).FirstOrDefault(x => x.Length > 0) ?? "Linear Add")}{g.Select(r => S(r, "NOTES", "Notes")).FirstOrDefault(x => x.Length > 0)}");
            foreach (var r in g.Where(r => V(r, "LoadName").Length > 0)) L($"COMBO {Q(g.Key)} {(names.Contains(V(r, "LoadName")) && !made.Contains(V(r, "LoadName")) ? "LOADCOMBO" : "LOADCASE")} {Q(V(r, "LoadName"))} SF {N(D(r, "SF") ?? 1)}");
        }

        // ---- analysis options and project information ----
        Head("ANALYSIS OPTIONS");
        if (Rows("Analysis Options - Active Degrees of Freedom").FirstOrDefault() is { } active) L($"ACTIVEDOF {Q(string.Join(" ", new[] { "UX", "UY", "UZ", "RX", "RY", "RZ" }.Where(d => V(active, d) == "Yes")))}");
        if (Rows("Analysis Options - Analysis Model for Nonlinear Hinges").FirstOrDefault() is { } hinges)
            L($"MODELHINGESINLINKS {Q(V(hinges, "ModelOpt") == "SeparateLink" ? "Yes" : "No")}{(V(hinges, "PropDampOpt") == "TangentStiff" ? " HINGEDAMPINGOPTION \"KT\"" : "")}");
        var preset = Rows("P-Delta Option Definition");
        var way = preset.Select(r => V(r, "AutoMethod")).FirstOrDefault(x => x.Length > 0) ?? "";
        L($"PDELTA METHOD {Q(way.StartsWith("Iterative", StringComparison.Ordinal) ? "ITERATIVE" : way.StartsWith("Non-iterative", StringComparison.Ordinal) ? "NONITERATIVE" : "NONE")}{(way.StartsWith("Iterative", StringComparison.Ordinal) ? W(preset[0], "TOL", "RelConTol") : "")}");
        foreach (var r in preset.Where(r => V(r, "LoadPattern").Length > 0)) L($"PDELTA LOAD {Q(V(r, "LoadPattern"))} FACTOR {N(D(r, "ScaleFactor") ?? 1)}");
        var (floorMesh, wallMesh) = (Rows("Analysis Options - Automatic Mesh Settings for Floors").FirstOrDefault() ?? [], Rows("Analysis Options - Automatic Rectangular Mesh Options for Walls").FirstOrDefault() ?? []);
        if (floorMesh.Count + wallMesh.Count > 0)
            L($"AUTOMESHOPTIONS{(V(floorMesh, "MeshOpt") is { Length: > 0 } way2 ? $" MESHTYPE {Q(way2.ToUpperInvariant())}" : "")}{S(floorMesh, "LOCALIZEDFLOORMESHING", "Localized")}{S(floorMesh, "FLOORMESHMERGEJOINTS", "MergeJoints")}{W(floorMesh, "FLOORMESHMAXSIZE", "MaxMeshSize")}{W(wallMesh, "WALLMESHMAXSIZE", "MaxMeshSize")}");
        if (Rows("Project Information").FirstOrDefault() is { } info)
        {
            var words = S(info, "CLIENTNAME", "ClientName") + S(info, "PROJECTNAME", "ProjectName") + S(info, "COMPANYNAME", "CompanyName") + S(info, "ENGINEER", "Engineer") + S(info, "MODELNAME", "ModelName") + S(info, "MODELDESCRIPTION", "ModelDesc");
            if (words.Length > 0) { Head("PROJECT INFORMATION"); L("PROJECTINFO" + words); }
        }

        // ---- the design codes ----
        foreach (var (key, heading, word) in new[] { ("StlFrmCode", "STEEL DESIGN PREFERENCES", "STEELPREFERENCE"), ("ConcFrmCode", "CONCRETE DESIGN PREFERENCES", "CONCRETEPREFERENCE"), ("CompBmCode", "COMPOSITE DESIGN PREFERENCES", "COMPOSITEPREFERENCE"),
            ("CompColCode", "COMPOSITE COLUMN DESIGN PREFERENCES", "COMPOSITECOLUMNPREFERENCE"), ("ShrWallCode", "WALL DESIGN PREFERENCES", "WALLPREFERENCE"), ("ConcSlbCode", "CONCRETE SLAB DESIGN PREFERENCES", "CONCRETESLABPREFERENCE") })
            if (V(program, key) is { Length: > 0 } code) { Head(heading); L($"{word} CODE {Q(code)}"); }
        Head("END OF MODEL FILE");

        // Rows that only say what every object has when nothing is chosen are not named as left out.
        if (byKey.GetValueOrDefault("Area Assignments - Auto Edge Constraints")?.All(r => V(r, "Constraint") is "Yes" or "") != false) used.Add("Area Assignments - Auto Edge Constraints");
        if (byKey.GetValueOrDefault("Frame Loads Assignments - Open Structure Wind Parameters")?.All(r => V(r, "IsLoaded") != "No" && (D(r, "IceThick") ?? 0) == 0 && V(r, "CoeffType") != "User") != false) used.Add("Frame Loads Assignments - Open Structure Wind Parameters");
        if (byKey.GetValueOrDefault("Area Assignments - Wall Rebar Ratio for Creep Analysis")?.All(r => V(r, "RebarOption") is "Default" or "") != false) used.Add("Area Assignments - Wall Rebar Ratio for Creep Analysis");
        if (byKey.GetValueOrDefault("Frame Assignments - Rebar Ratio For Creep Analysis")?.All(r => V(r, "RebarOpt") is "From Design" or "") != false) used.Add("Frame Assignments - Rebar Ratio For Creep Analysis");
        // What the file says and nothing above read; the lists ETABS works out itself (Summary, Material List) have nothing of their own.
        var unread = tables.Where(t => t.Rows.Count > 0 && !used.Contains(t.Name) && !t.Name.EndsWith("Summary", StringComparison.Ordinal) && !t.Name.StartsWith("Material List", StringComparison.Ordinal) && !t.Name.StartsWith("Options - ", StringComparison.Ordinal)).Select(t => t.Name).ToList();
        if (unread.Count > 0) notes.Add($"Not read from the file: {string.Join("; ", unread)}.");
        return o.ToString();
    }

    static readonly (string Word, string Key)[] AreaMods = [("PROPMODF11", "f11Mod"), ("PROPMODF22", "f22Mod"), ("PROPMODF12", "f12Mod"), ("PROPMODM11", "m11Mod"),
        ("PROPMODM22", "m22Mod"), ("PROPMODM12", "m12Mod"), ("PROPMODV13", "v13Mod"), ("PROPMODV23", "v23Mod"), ("PROPMODM", "MMod"), ("PROPMODW", "WMod")];
}
