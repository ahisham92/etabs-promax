using CsiProMax.E2k;
using static CsiProMax.E2k.E2kText;

namespace CsiProMax.Model;

/// <summary>One frame section shape the CSI programs offer, with the dimensions its form asks for (e2k keywords).</summary>
public sealed record ShapeDef(string Name, string[] Dims, bool Concrete, string About);

/// <summary>A spring property (Define > Spring Properties): point (UX..RZ), line (U1, U2, U3, R1) or area (U1, U2, U3).</summary>
public sealed record SpringDef(string Kind, string Name, Dictionary<string, double> Values);

/// <summary>
/// The Define and Assign items for the model's properties, as ETABS writes them in its .e2k: materials of every type,
/// frame sections of every shape, slab and wall types, property modifiers, member releases, local axes, insertion
/// points, end offsets and springs. Plain code on the model; the tools check their input and call these.
/// </summary>
public static class PropertyDefs
{
    public static readonly string[] MaterialTypes = ["Concrete", "Steel", "Rebar", "Tendon", "Aluminum", "ColdFormed", "Masonry", "Other", "Soil"]; // Soil: SAP2000 only (ProgramOptions.MaterialTypes)

    /// <summary>The e2k keyword of each material value the forms ask for.</summary>
    public static readonly (string Key, string Label)[] MaterialValues =
    [
        ("WEIGHTPERVOLUME", "Weight per unit volume"), ("E", "Modulus of elasticity"), ("U", "Poisson's ratio"), ("A", "Coefficient of thermal expansion"),
        ("FC", "Specified concrete compressive strength f'c"), ("FY", "Minimum yield stress Fy"), ("FU", "Minimum tensile stress Fu"),
        ("FYE", "Expected yield stress Fye"), ("FUE", "Expected tensile stress Fue"),
    ];

    /// <summary>The Nonlinear Material Data values the .e2k carries, by its keywords (strains and the acceptance criteria).</summary>
    public static readonly string[] MaterialNonlinearValues =
        ["STRAINATFC", "STRAINATULTIMATE", "STRAINATHARDENING", "STRAINATMAXSTRESS", "STRAINATRUPTURE", "FINALSLOPE", "ENERGYDEGFACT",
         "IOTENSION", "LSTENSION", "CPTENSION", "IOCOMPRESSION", "LSCOMPRESSION", "CPCOMPRESSION"];

    /// <summary>The material's choices the .e2k carries as text, with the values the program offers ([] when any text goes).</summary>
    public static readonly Dictionary<string, string[]> MaterialTexts = new(StringComparer.Ordinal)
    {
        ["HYSTYPE"] = ["Elastic", "Kinematic", "Takeda", "Pivot", "Concrete", "BRB Hardening", "Degrading", "Isotropic"],
        ["SSTYPE"] = ["Simple", "Mander", "Park", "User", "250ksi", "270ksi"],
        ["TIMEDEPCONCCODE"] = [],
    };

    /// <summary>The keywords of the nonlinear line for a material type, in ETABS's order; [] where ETABS writes none.</summary>
    public static string[] NonlinearKeys(string type) => type switch
    {
        "Concrete" => ["HYSTYPE", "ENERGYDEGFACT", "SSTYPE", "STRAINATFC", "STRAINATULTIMATE", "FINALSLOPE", .. Acceptance],
        "Steel" => ["HYSTYPE", "SSTYPE", "STRAINATHARDENING", "STRAINATMAXSTRESS", "STRAINATRUPTURE", "FINALSLOPE", .. Acceptance],
        "Rebar" => ["HYSTYPE", "SSTYPE", "STRAINATHARDENING", "STRAINATULTIMATE", "FINALSLOPE", .. Acceptance],
        "Tendon" => ["HYSTYPE", "SSTYPE", "FINALSLOPE", .. Acceptance],
        _ => [],
    };

    private static readonly string[] Acceptance = ["IOTENSION", "LSTENSION", "CPTENSION", "IOCOMPRESSION", "LSCOMPRESSION", "CPCOMPRESSION"];

    /// <summary>ETABS's own values for a new material of the type (its .e2k files, 2026-11-26).</summary>
    public static Dictionary<string, string> NonlinearDefaults(string type) => type switch
    {
        "Concrete" => new() { ["HYSTYPE"] = "Concrete", ["ENERGYDEGFACT"] = "0", ["SSTYPE"] = "Mander", ["STRAINATFC"] = "0.002", ["STRAINATULTIMATE"] = "0.005", ["FINALSLOPE"] = "-0.1",
            ["IOTENSION"] = "0.01", ["LSTENSION"] = "0.02", ["CPTENSION"] = "0.05", ["IOCOMPRESSION"] = "0.003", ["LSCOMPRESSION"] = "0.006", ["CPCOMPRESSION"] = "0.015" },
        "Tendon" => new() { ["HYSTYPE"] = "Kinematic", ["SSTYPE"] = "270ksi", ["FINALSLOPE"] = "-0.1",
            ["IOTENSION"] = "0.015", ["LSTENSION"] = "0.023", ["CPTENSION"] = "0.03", ["IOCOMPRESSION"] = "0.015", ["LSCOMPRESSION"] = "0.023", ["CPCOMPRESSION"] = "0.03" },
        _ => new() { ["HYSTYPE"] = "Kinematic", ["SSTYPE"] = "Simple", ["STRAINATHARDENING"] = type == "Rebar" ? "0.01" : "0.015", ["STRAINATMAXSTRESS"] = "0.11", ["STRAINATRUPTURE"] = "0.17",
            ["STRAINATULTIMATE"] = "0.09", ["FINALSLOPE"] = "-0.1",
            ["IOTENSION"] = "0.01", ["LSTENSION"] = "0.02", ["CPTENSION"] = "0.05", ["IOCOMPRESSION"] = "0.005", ["LSCOMPRESSION"] = "0.01", ["CPCOMPRESSION"] = "0.02" },
    };

    public static readonly ShapeDef[] Shapes =
    [
        new("Concrete Rectangular", ["D", "B"], true, "depth D, width B"),
        new("Concrete Circle", ["D"], true, "diameter D"),
        new("Concrete Tee", ["D", "B", "TF", "TW"], true, "depth D, flange width B, flange thickness TF, web thickness TW"),
        new("Concrete L", ["D", "B", "TF", "TW"], true, "depth D, flange width B, flange thickness TF, web thickness TW"),
        new("Steel I/Wide Flange", ["D", "B", "TF", "TW", "BBOTTOM", "TFBOTTOM"], false, "depth D, top flange B and TF, web TW, bottom flange BBOTTOM and TFBOTTOM (the top's when not given)"),
        new("Steel Channel", ["D", "B", "TF", "TW"], false, "depth D, flange width B, flange TF, web TW"),
        new("Steel Tee", ["D", "B", "TF", "TW"], false, "depth D, flange width B, flange TF, web TW"),
        new("Steel Angle", ["D", "B", "TF", "TW"], false, "vertical leg D, horizontal leg B, horizontal leg thickness TF, vertical leg thickness TW"),
        new("Steel Double Angle", ["D", "B", "TF", "TW", "DIS"], false, "as an angle, with the back to back distance DIS"),
        new("Steel Double Channel", ["D", "B", "TF", "TW", "DIS"], false, "as a channel, with the back to back distance DIS"),
        new("Steel Tube", ["D", "B", "TF", "TW"], false, "depth D, width B, flange TF, web TW"),
        new("Steel Pipe", ["D", "TW"], false, "outside diameter D, wall thickness TW"),
        new("Steel Rod", ["D"], false, "diameter D"),
    ];

    public static readonly string[] FrameModifiers = ["AMOD", "A2MOD", "A3MOD", "JMOD", "I2MOD", "I3MOD", "MMOD", "WMOD"];
    public static readonly string[] ShellModifiers = ["F11MOD", "F22MOD", "F12MOD", "M11MOD", "M22MOD", "M12MOD", "V13MOD", "V23MOD", "MMOD", "WMOD"];

    public static readonly string[] SlabTypes = ["Slab", "Drop", "Stiff", "Ribbed", "Waffle", "Mat", "Footing"];
    public static readonly string[] ModelingTypes = ["ShellThin", "ShellThick", "Membrane", "Layered"];

    /// <summary>The member end releases a frame can have.</summary>
    public static readonly string[] Releases = ["P", "V2", "V3", "T", "M2", "M3"];

    // ---- materials ----

    public static Material SetMaterial(StructuralModel m, string name, string? was, string type, string? grade, IReadOnlyDictionary<string, double> values,
        IReadOnlyDictionary<string, string>? texts = null, IReadOnlyDictionary<string, List<Dictionary<string, string>>>? tables = null)
    {
        type = MaterialTypes.FirstOrDefault(t => t.Equals(type, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException($"There is no material type '{type}'. Types: {string.Join(", ", ProgramOptions.MaterialTypes(m.Target))}.");
        if (type == "Soil" && m.Target != ProgramOptions.Sap2000) throw new ArgumentException($"A Soil material is SAP2000's own: {StructuralModel.TargetName(m.Target)} has none. Its types: {string.Join(", ", ProgramOptions.MaterialTypes(m.Target))}.");
        if (m.Target != ProgramOptions.Sap2000 && tables?.FirstOrDefault(t => t.Value.Count > 0 && ProgramTables.IsSapOnly(t.Key)).Key is { } sapOwn)
            throw new ArgumentException($"'{sapOwn}' is SAP2000's own material table: {StructuralModel.TargetName(m.Target)} has none.");
        Name(name, "material");
        var old = m.Materials.Find(x => x.Name == (was ?? name));
        if (was is not null && old is null) throw new ArgumentException($"There is no material '{was}'.");
        if (was is not null && was != name && m.Materials.Exists(x => x.Name == name)) throw new ArgumentException($"A material is already named '{name}'.");
        foreach (var (k, v) in values)
        {
            var nonlinear = MaterialNonlinearValues.Contains(k);
            if (!nonlinear && !MaterialValues.Any(x => x.Key == k)) throw new ArgumentException($"A material has no value '{k}'. Values: {string.Join(", ", MaterialValues.Select(x => x.Key).Concat(MaterialNonlinearValues))}.");
            if (double.IsNaN(v) || double.IsInfinity(v) || (v < 0 && k != "A" && k != "FINALSLOPE")) throw new ArgumentException($"{k} must be a number, 0 or more.");
        }
        texts ??= new Dictionary<string, string>();
        foreach (var (k, v) in texts)
        {
            if (!MaterialTexts.ContainsKey(k)) throw new ArgumentException($"A material has no '{k}'. It has: {string.Join(", ", MaterialTexts.Keys)}.");
            if (v.Length > 0 && MaterialTexts[k].Length > 0 && !MaterialTexts[k].Contains(v)) throw new ArgumentException($"{k} is one of {string.Join(", ", MaterialTexts[k])}, not '{v}'.");
        }
        // A form shows ten digits: a value put back as it was shown is the material's own, with every digit. Rounded, OK on a material with
        // nothing changed differed from the file, and the whole save was refused (SAFE's CSAC30, E 26667312.337931; 2026-12-30).
        double Get(string k, double fallback) => values.TryGetValue(k, out var v) ? old?.Number(k) is { } own && Math.Abs(v - own) <= 1e-9 * Math.Abs(own) ? own : v : old?.Number(k) ?? fallback;
        var uniaxial = type is "Rebar" or "Tendon";
        var e = Get("E", 0);
        if (e <= 0) throw new ArgumentException("Give the modulus of elasticity E, above 0.");
        var u = Get("U", type == "Concrete" ? 0.2 : 0.3);
        if (!uniaxial && u >= 0.5) throw new ArgumentException("Poisson's ratio U must be below 0.5.");
        var perDegree = ModelUnits.TempC(m.Units.Temperature); // the thermal expansions below are a degree Celsius; a model in Fahrenheit took them unchanged (2027-01-02)
        var lines = new List<List<string>>
        {
            // A material the file gives no grade (SAFE 20.1's RC-PN 4000Psi) keeps none: its type was put there, which the file
            // did not read back, so every change to the material was refused (real-file fault hunt, 2026-12-23).
            grade is null && old is not null && old.Type == type && old.Get("GRADE") is null
                ? new() { "TYPE", Quote(type), "WEIGHTPERVOLUME", Number(Get("WEIGHTPERVOLUME", 0)) }
                : new() { "TYPE", Quote(type), "GRADE", Quote(grade ?? old?.Get("GRADE") ?? type), "WEIGHTPERVOLUME", Number(Get("WEIGHTPERVOLUME", 0)) },
            uniaxial ? new() { "SYMTYPE", Quote("Uniaxial"), "E", Number(e), "A", Number(Get("A", 1.17e-5 * perDegree)) }
                     : new() { "SYMTYPE", Quote("Isotropic"), "E", Number(e), "U", Number(u), "A", Number(Get("A", (type == "Concrete" ? 9.9e-6 : 1.17e-5) * perDegree)) },
        };
        if (type == "Concrete")
        {
            var fc = Get("FC", 0);
            if (fc <= 0) throw new ArgumentException("A concrete needs f'c (FC), above 0.");
            lines.Add(["FC", Number(fc)]);
        }
        else if (type is "Steel" or "Rebar" or "Tendon" or "ColdFormed" or "Aluminum")
        {
            var fy = Get("FY", 0); var fu = Get("FU", 0);
            if (fy <= 0 || fu < fy) throw new ArgumentException($"A {type.ToLowerInvariant()} needs Fy above 0 and Fu at least Fy.");
            // A tendon has no expected strengths: ETABS 23.2's own .e2k writes FY and FU only (A416Gr270 in batch H, 2026-12-05).
            lines.Add(type == "Tendon" ? ["FY", Number(fy), "FU", Number(fu)] : ["FY", Number(fy), "FU", Number(fu), "FYE", Number(Get("FYE", fy * 1.1)), "FUE", Number(Get("FUE", fu * 1.1))]);
        }
        // Time dependence (Define > Material > Time Dependent Properties): ETABS's .e2k names the CEB-FIP 90 code; the
        // other codes and every code's values go in its tables (Concrete Data's TimeType and the code's own table).
        var code = texts.TryGetValue("TIMEDEPCONCCODE", out var tc) ? tc : old?.Get("TIMEDEPCONCCODE");
        if (type == "Concrete" && !string.IsNullOrEmpty(code)) lines.Add(["TIMEDEPCONCCODE", Quote(code)]);
        // Nonlinear Material Data: the hysteresis, the stress-strain curve and its strains, and the acceptance criteria,
        // in the keywords ETABS writes them with (its own .e2k files, 2026-11-26). Written when the material had them or
        // the form gives them; ETABS fills in its defaults otherwise.
        if (NonlinearKeys(type) is { Length: > 0 } keys)
        {
            var oldLine = old?.Lines.FirstOrDefault(l => l.Count > 0 && l[0] == "HYSTYPE");
            // A material made another type starts at that type's own: a concrete's Mander curve is no steel's (2026-12-31: the save refused it).
            var same = old?.Type == type ? old : null;
            var given = values.Keys.Any(MaterialNonlinearValues.Contains) || texts.ContainsKey("HYSTYPE") || texts.ContainsKey("SSTYPE");
            if (oldLine is not null || given)
            {
                var defaults = NonlinearDefaults(type);
                string Val(string k)
                {
                    if (k is "HYSTYPE" or "SSTYPE") return Quote(texts.TryGetValue(k, out var t) && t.Length > 0 ? t : same?.Get(k) ?? defaults[k]);
                    if (values.TryGetValue(k, out var v)) return Number(same?.Number(k) is { } own && Math.Abs(v - own) <= 1e-9 * Math.Abs(own) ? own : v);
                    var at = same is null ? -1 : oldLine?.IndexOf(k) ?? -1;
                    return at >= 0 && at + 1 < oldLine!.Count ? oldLine[at + 1] : defaults[k];
                }
                // A word the file's own line does not have (a SAFE 22.7 concrete's ENERGYDEGFACT) stays out unless it is given:
                // the file did not read it back, so every change to the material was refused (fault hunt, 2026-12-23).
                // The energy factor is the Concrete hysteresis's own: the program writes it on that line only, and always (2026-12-23).
                bool Has(string k) => k == "ENERGYDEGFACT" ? Val("HYSTYPE") == Quote("Concrete") : oldLine is null || old!.Type != type || oldLine.Contains(k) || values.ContainsKey(k) || texts.ContainsKey(k);
                lines.Add([.. keys.Where(Has).SelectMany(k => new[] { k, Val(k) })]);
            }
        }
        else if (old?.Lines.FirstOrDefault(l => l.Count > 0 && l[0] == "HYSTYPE") is { } keep) lines.Add(keep);
        var mat = old ?? new Material();
        if (old is null) m.Materials.Add(mat);
        mat.Name = name;
        mat.Lines = lines;
        var timeWas = mat.Tables?.GetValueOrDefault("Concrete Data") is [var before] ? before.GetValueOrDefault("TimeType") : null;
        if (tables is not null) ProgramTables.SetMaterialTables(mat, tables);
        if (type == "Concrete" && m.Target != ProgramOptions.Sap2000) ProgramFiles.EdbSave.TimeCodeLine(mat, mat.Tables?.GetValueOrDefault("Concrete Data") is [var own] && own.GetValueOrDefault("TimeType") == timeWas ? texts.GetValueOrDefault("TIMEDEPCONCCODE") : null);
        if (was is not null && was != name)
        {
            MaterialRenamed(m, was, name);
            // The program's tables kept as read (SAP2000's MATERIAL PROPERTIES 03J - COUPLED NONLINEAR VON MISES DATA and
            // the like) name it too: they follow, as the program renames them (cloud .SDB option run on P01, 2026-12-17:
            // a renamed steel left its 03J row under the old name).
            foreach (var rows in (m.Kept ?? []).Values)
                foreach (var r in rows)
                    if (r.TryGetValue("Material", out var mn) && mn == was) r["Material"] = name;
            SafeKept.MaterialNow(m, was, name);
            SafeRenameFollow.Now(m, "material", was, name);
        }
        return mat;
    }

    /// <summary>A material renamed: every section made of it follows, by any of its material words: a deck's slab and sheet
    /// (CONCMATERIAL, DECKMATERIAL), a composite wall's two, a section's bars (LONGBARMATERIAL, REBARMATERIAL...). Only
    /// MATERIAL did, so the decks and bars of Ahmed's run copy and of 00-base named a material that was gone (2026-12-23).</summary>
    public static void MaterialRenamed(StructuralModel m, string was, string name)
    {
        static bool Word(string w) => w == "REBARMAT" || w.EndsWith("MATERIAL", StringComparison.Ordinal) || w.EndsWith("MATERIALCOMP", StringComparison.Ordinal);
        foreach (var d in m.FrameSections.Cast<Definition>().Concat(m.ShellSections)) foreach (var l in d.Lines) Follow(l, Word, was, name);
        FollowInText(m, Word, was, name);
        // The steel connection design's concrete is picked by name (C 50MPa on Ahmed's run copy).
        foreach (var r in (m.Kept ?? []).Values.SelectMany(rows => rows))
            if (r.GetValueOrDefault("Item") == "Pedestal Material" && r.GetValueOrDefault("Value") == was) r["Value"] = name;
        FollowInTables(m, "material", was, name);
    }

    /// <summary>SAP2000's own rows the model keeps (solid, cable and tendon sections, loads on solids and links) name a material or pattern
    /// too: a material renamed left its solid property on the old name, and the save was refused (Model-B, 2026-12-24).</summary>
    static void FollowInTables(StructuralModel m, string kind, string was, string name)
    {
        if (m.Target != ProgramOptions.Sap2000 || was == name) return;
        foreach (var (table, rows) in (m.DefinitionTables ?? []).Concat(m.Kept ?? []))
            foreach (var r in rows)
                foreach (var key in r.Keys.ToList())
                    if (r[key] == was && ProgramFiles.SdbSave.NamesIt(table, r, key, kind)) r[key] = name;
    }

    /// <summary>A load pattern renamed: the lines kept as text that load it (shell uniform load sets, the mass source) follow,
    /// as the cases do (00-base's load set kept the old name and the save refused it, 2026-12-23).</summary>
    public static void PatternRenamed(StructuralModel m, string was, string name)
    {
        FollowInText(m, w => w == "LOADPAT", was, name);
        // The mass source's own lines name the pattern by position: MASSSOURCELOAD "MsSrc1" "Dead" 1 (P01's DEAD, 2026-12-24).
        foreach (var r in m.Passthrough)
            for (var i = 0; i < r.Lines.Count; i++)
                if (r.Lines[i].Contains("MASSSOURCELOAD", StringComparison.Ordinal) && Tokenize(r.Lines[i]) is { Count: > 2 } t && t[0] == "MASSSOURCELOAD" && Unquote(t[2]) == was)
                {
                    t[2] = Quote(name);
                    r.Lines[i] = "  " + string.Join("  ", t);
                }
        FollowInTables(m, "pattern", was, name);
    }

    static bool Follow(List<string> line, Func<string, bool> word, string was, string name)
    {
        var any = false;
        for (var i = 0; i + 1 < line.Count; i++)
            if (word(line[i]) && Unquote(line[i + 1]) == was) { line[i + 1] = Quote(name); any = true; }
        return any;
    }

    static void FollowInText(StructuralModel m, Func<string, bool> word, string was, string name)
    {
        foreach (var r in m.Passthrough)
            for (var i = 0; i < r.Lines.Count; i++)
                if (r.Lines[i].Contains(Quote(was), StringComparison.Ordinal) && Tokenize(r.Lines[i]) is var t && Follow(t, word, was, name)) r.Lines[i] = "  " + string.Join(" ", t);
    }

    // ---- frame sections of every shape ----

    public static ShapeDef? Shape(string name) => Shapes.FirstOrDefault(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public static FrameSection SetShape(StructuralModel m, string name, string? was, string shape, string material, IReadOnlyDictionary<string, double> dims)
    {
        if (Shape(shape) is null && m.FrameSections.Find(x => x.Name == (was ?? name)) is { } kept && kept.Shape == shape && dims.Count == 0) return KeepShape(m, kept, name, material);
        var def = Shape(shape) ?? throw new ArgumentException($"There is no section shape '{shape}'. Shapes: {string.Join(", ", Shapes.Select(s => s.Name))}.");
        Name(name, "frame section");
        var mat = m.Materials.Find(x => x.Name == material) ?? throw new ArgumentException($"There is no material '{material}'.");
        // SAP2000's concrete Tube is its Box/Tube shape in a concrete material (P10 CPM-CTUBE, 2026-12-14).
        var sapConcreteTube = def.Name == "Steel Tube" && mat.IsConcrete && string.Equals(m.Source?.Program, "sap2000", StringComparison.OrdinalIgnoreCase);
        if (def.Concrete != mat.IsConcrete && !(def.Name == "Steel Rod" || def.Name == "Steel Pipe" && mat.Type == "Aluminum" || sapConcreteTube))
            throw new ArgumentException($"{def.Name} is a {(def.Concrete ? "concrete" : "steel")} shape; {material} is {mat.Type}.");
        var old = m.FrameSections.Find(x => x.Name == (was ?? name));
        if (was is not null && old is null) throw new ArgumentException($"There is no frame section '{was}'.");
        if (was is not null && was != name && m.FrameSections.Exists(x => x.Name == name)) throw new ArgumentException($"A frame section is already named '{name}'.");
        foreach (var k in dims.Keys) if (!def.Dims.Contains(k)) throw new ArgumentException($"{def.Name} has no dimension '{k}'. It takes {string.Join(", ", def.Dims)} ({def.About}).");
        var needed = def.Dims.Where(k => k is not ("BBOTTOM" or "TFBOTTOM")).ToList();
        // Two angles or channels may stand back to back with nothing between them, as 2L3X3X1/2 of ETABS's own library does.
        foreach (var k in needed) if (!dims.TryGetValue(k, out var v) || !(v > 0 || v == 0 && k == "DIS")) throw new ArgumentException($"{def.Name} needs {k} above 0 ({def.About}).");
        double D(string k) => dims.TryGetValue(k, out var v) ? v : 0;
        if (needed.Contains("TF") && 2 * D("TF") >= D("D") && def.Name is not ("Steel Angle" or "Steel Double Angle" or "Steel Tee" or "Concrete Tee" or "Concrete L"))
            throw new ArgumentException("The flanges are thicker than the depth.");
        if (needed.Contains("TW") && def.Name == "Steel Pipe" && 2 * D("TW") >= D("D")) throw new ArgumentException("The pipe wall is thicker than the radius.");
        if (needed.Contains("TW") && def.Name is not "Steel Pipe" && D("TW") >= D("B") && def.Name is not ("Steel Angle" or "Steel Double Angle"))
            throw new ArgumentException("The web is wider than the section.");
        var line = new List<string> { "MATERIAL", Quote(material), "SHAPE", Quote(def.Name) };
        foreach (var k in def.Dims) if (dims.TryGetValue(k, out var v)) line.AddRange([k, Number(v)]);
        // A SAFE section's own notional size stays, as a slab's does (every section of Ahmed's SAFE 22.7 file has one, 2026-12-23).
        if (m.Target == "safe" && old?.Get("NOTIONALUSERVALUE") is { } notional) line.AddRange(["NOTIONALUSERVALUE", notional]);
        var sec = old ?? new FrameSection();
        if (old is null) m.FrameSections.Add(sec);
        var mods = old?.Lines.Where(l => l.Count > 0 && FrameModifiers.Contains(l[0])).ToList() ?? [];
        var shapeWas = old?.Shape;
        sec.Name = name;
        sec.Lines = [line, .. mods];
        if (was is not null && was != name) SectionRenamed(m, was, name);
        SafeKept.SectionNow(m, was ?? name, name);
        if (shapeWas is not null && shapeWas != def.Name) RebarForShape(m, sec);
        return sec;
    }

    /// <summary>A section of the program's own library (its SHAPE is the size, as W14X500 of Ehab's RC-PN) keeps its shape and takes
    /// another material or name; define_frame_shape refused even its modifiers (2026-12-23).</summary>
    static FrameSection KeepShape(StructuralModel m, FrameSection sec, string name, string material)
    {
        Name(name, "frame section");
        if (!m.Materials.Exists(x => x.Name == material)) throw new ArgumentException($"There is no material '{material}'.");
        var was = sec.Name;
        if (was != name && m.FrameSections.Exists(x => x.Name == name)) throw new ArgumentException($"A frame section is already named '{name}'.");
        foreach (var l in sec.Lines)
            if (l.IndexOf("MATERIAL") is >= 0 and var at && at + 1 < l.Count) l[at + 1] = Quote(material);
        sec.Name = name;
        if (was != name) SectionRenamed(m, was, name);
        SafeKept.SectionNow(m, was, name);
        return sec;
    }

    /// <summary>What names a renamed frame section: the frames on it, the lines and rows kept of it, and the auto select lists it is in.</summary>
    static void SectionRenamed(StructuralModel m, string was, string name)
    {
        foreach (var a in m.LineAssigns.Where(x => x.Section == was)) a.Section = name;
        foreach (var b in m.LineAssigns.SelectMany(x => x.Seconds ?? []).Where(x => x.Section == was)) b.Section = name;
        foreach (var r in m.Passthrough) for (var i = 0; i < r.Lines.Count; i++) r.Lines[i] = r.Lines[i].Replace(Quote(was) + " ", Quote(name) + " ");
        // SAP2000's time-dependent row of the section follows its name (left under the old name, the .s2k named a
        // section it no longer had).
        foreach (var r in m.DefinitionTables?.GetValueOrDefault(DefineTables.SapFrameTimeDependent) ?? [])
            if (r.GetValueOrDefault("SectionName") == was) r["SectionName"] = name;
        foreach (var r in m.FrameSections.SelectMany(s => s.Tables?.GetValueOrDefault("Auto Select") ?? []))
            foreach (var k in new[] { "IncludedSec", "StartSect" }) if (r.GetValueOrDefault(k) == was) r[k] = name;
    }

    /// <summary>
    /// A section given another shape has the bars of that shape: none for steel, a ring for a circle, rows for a rectangle
    /// (the program's own new column's, where it had none). Left as they were, the save read back another line than the
    /// Engine's (2026-12-23). SAP2000 keeps its own rules (a trapezoid has bars there).
    /// </summary>
    public static void RebarForShape(StructuralModel m, FrameSection s)
    {
        if (m.Target == ProgramOptions.Sap2000) return;
        var bars = DefineTables.Rebar(m, s.Name);
        void Off() => m.Passthrough.Find(x => x.Heading == "CONCRETE SECTIONS")?.Lines.RemoveAll(l => Tokenize(l) is { Count: > 1 } t && t[0] == "CONCRETESECTION" && Unquote(t[1]) == s.Name);
        switch (s.Shape)
        {
            case "Concrete Rectangular" when bars is null: m.AddRebarLine(s.Name, beam: false); break;
            case "Concrete Rectangular" when bars.GetValueOrDefault("PATTERN")?.StartsWith("C-", StringComparison.Ordinal) == true:
                DefineTables.SetRebar(m, s.Name, new Dictionary<string, string> { ["PATTERN"] = "R-5-3", ["NUMCONFINEBARS3"] = "3", ["NUMCONFINEBARS2"] = "3" });
                break;
            case "Concrete Circle":
                if (bars?.GetValueOrDefault("TYPE") != "Column") { Off(); m.AddRebarLine(s.Name, beam: false); bars = DefineTables.Rebar(m, s.Name)!; }
                if (bars!.GetValueOrDefault("PATTERN")?.StartsWith("C-", StringComparison.Ordinal) == true) break;
                var ring = bars.Where(kv => !kv.Key.StartsWith("NUMCONFINEBARS", StringComparison.Ordinal)).ToDictionary(kv => kv.Key, kv => kv.Value);
                ring["PATTERN"] = "C-8"; // the program's own new circle's
                Off();
                DefineTables.SetRebar(m, s.Name, ring);
                break;
            case "Concrete Rectangular" or "Concrete Tee" or "Concrete L": break; // a tee's and an L's come with SAFE's own step
            default: Off(); break;
        }
    }

    /// <summary>
    /// What ETABS 23.2's Frame Section Property Data form holds beside the shape's size (its display colour, notes,
    /// notional size, fillet or corner radius, mirroring and rigid zone): the fields of its "Frame Section Property
    /// Definitions - (shape)" table the .e2k has no keyword for, kept in the section's <see cref="Definition.Tables"/>
    /// under its shape and put into ETABS through that table (SAP2000 takes the colour, notes and fillet radius in its
    /// "Frame Section Properties 01 - General").
    /// </summary>
    public static string[] FrameExtraFields(string shape)
    {
        if (FrameTableShapes.All.TryGetValue(shape, out var other)) return other.Fields;
        var concrete = new[] { "NotSizeType", "NotAutoFact", "NotUserSize", "RigidZone", "DesignType" };
        string[] file = ["FromFile", "FileName", "SectInFile"];
        string[] drop = ["ColumnDropPanel", "ColumnDropPanelAxis2", "ColumnDropPanelAxis3", "ColumnDropPanelSlabProperty"];
        string[] own = shape switch
        {
            "Concrete Rectangular" or "Concrete Circle" => [.. file, .. concrete],
            "Concrete Tee" => [.. concrete, "twb", "IgnoreFlangeArea", "MirrorAbt3", .. drop],
            "Concrete L" => [.. concrete, "twb", "IgnoreFlangeArea", "MirrorAbt2", "MirrorAbt3", .. drop],
            "Steel I/Wide Flange" or "Steel Double Channel" => [.. file, "FilletRad"],
            // IncludeSCAn: SAP2000's "Include Shear Center Offset in Analysis" of a channel (steel and aluminum), its
            // "Frame Section Properties 01 - General" field; ETABS's channel table has no such field (SapOnlyFrameFields).
            "Steel Channel" => [.. file, "FilletRad", "MirrorAbt2", "IncludeSCAn"],
            "Steel Tee" or "Steel Double Angle" => [.. file, "FilletRad", "MirrorAbt3"],
            "Steel Angle" => [.. file, "FilletRad", "MirrorAbt2", "MirrorAbt3"],
            "Steel Tube" => [.. file, "CornerRad"],
            "Steel Pipe" => file,
            _ => [],
        };
        return [.. own, "Color", "Notes"];
    }

    /// <summary>The fields of <see cref="FrameExtraFields"/> that are SAP2000's only (ETABS's tables have no such field).</summary>
    public static readonly string[] SapOnlyFrameFields = ["IncludeSCAn"];

    /// <summary>Sets a frame section's other fields (<see cref="FrameExtraFields"/>); empty values are taken off.</summary>
    public static void SetFrameExtras(FrameSection s, IReadOnlyDictionary<string, string> extras) => SetExtras(s, s.Shape, FrameExtraFields(s.Shape), extras, $"A {s.Shape} section");

    /// <summary>A frame section's other fields, or an empty row.</summary>
    public static IReadOnlyDictionary<string, string> FrameExtras(FrameSection s) => Extras(s, s.Shape);

    // The words of ETABS 23.2's own .e2k line of a Concrete Tee or L after its sizes, and the form's field of each (TEEL's TL3 and TL4, 2026-12-23).
    private static readonly (string Word, string Field)[] FlangedWords = [("TWB", "twb"), ("IGNOREFLANGEAREA", "IgnoreFlangeArea"), ("MIRROR2", "MirrorAbt2"), ("MIRROR3", "MirrorAbt3")];

    /// <summary>A Concrete Tee's or L's line as ETABS's .e2k has it, with the web at its tip, Ignore Flange and the Mirror ticks the form's row holds.</summary>
    public static List<string> FlangedLine(FrameSection s, List<string> line)
    {
        var at = line.IndexOf("TW");
        if (at < 0 || at + 1 >= line.Count || line.Contains("TWB") || s.Shape is not ("Concrete Tee" or "Concrete L")) return line;
        var row = FrameExtras(s);
        var words = new List<string> { "TWB", row.GetValueOrDefault("twb") is { Length: > 0 } tip ? tip : line[at + 1], "IGNOREFLANGEAREA", Quote(row.GetValueOrDefault("IgnoreFlangeArea") == "Yes" ? "Yes" : "No") };
        foreach (var (word, field) in FlangedWords[2..]) if (row.GetValueOrDefault(field) == "Yes") words.AddRange([word, Quote("Yes")]);
        return [.. line[..(at + 2)], .. words, .. line[(at + 2)..]];
    }

    /// <summary>Those words of a line just read, put in the row the form and the program's own file keep them in.</summary>
    public static void TakeFlangedWords(FrameSection s)
    {
        if (s.Shape is not ("Concrete Tee" or "Concrete L") || s.Lines.Find(l => l.Contains("TW")) is not { } line) return;
        var row = new Dictionary<string, string>(FrameExtras(s), StringComparer.Ordinal);
        foreach (var (word, field) in FlangedWords)
        {
            if (line.IndexOf(word) is not (>= 0 and var at) || at + 1 >= line.Count) continue;
            var value = Unquote(line[at + 1]);
            line.RemoveRange(at, 2);
            if (word == "TWB" ? value != line[line.IndexOf("TW") + 1] : value.Equals("Yes", StringComparison.OrdinalIgnoreCase)) row[field] = word == "TWB" ? value : "Yes"; else row.Remove(field);
        }
        if (row.Count > 0) (s.Tables ??= new(StringComparer.OrdinalIgnoreCase))[s.Shape] = [row]; else s.Tables?.Remove(s.Shape);
    }

    /// <summary>
    /// What ETABS 23.2's Slab and Wall Property Data forms hold beside the .e2k's line (notional size, colour, notes; a
    /// wall's automatic rigid zone), by its "Slab Property Definitions" and "Wall Property Definitions - Specified"
    /// fields, and SAP2000's Shell Section Data material angle and bending thickness (its "Area Section Properties").
    /// </summary>
    public static string[] ShellExtraFields(bool wall) => wall
        ? ["RigidZone", "NotSizeType", "NotAutoFact", "NotUserSize", "Color", "Notes", "MatAngle", "BendThick"]
        : ["NotSizeType", "NotAutoFact", "NotUserSize", "Color", "Notes", "MatAngle", "BendThick"];

    /// <summary>The fields of <see cref="ShellExtraFields"/> that are SAP2000's only.</summary>
    public static readonly string[] SapOnlyShellFields = ["MatAngle", "BendThick"];

    /// <summary>ETABS 23.2's table for a slab or a wall section's row.</summary>
    public static string ShellTable(ShellSection s) => s.IsDeck ? DeckTable : s.IsWall ? "Wall Property Definitions - Specified" : "Slab Property Definitions";

    public static void SetShellExtras(ShellSection s, IReadOnlyDictionary<string, string> extras)
    {
        if (s.IsDeck) SetExtras(s, DeckTable, DeckExtraFields, extras, "A deck section");
        else
        {
            // The wall's own line says its rigid zone (AUTORIGIDZONEAREA) once a file has it on: the form's answer takes its place, off too.
            if (s.IsWall && extras.Keys.Any(k => k.Equals("RigidZone", StringComparison.OrdinalIgnoreCase)))
                foreach (var l in s.Lines) if (l.IndexOf("AUTORIGIDZONEAREA") is >= 0 and var at) l.RemoveRange(at, Math.Min(2, l.Count - at));
            SetExtras(s, ShellTable(s), ShellExtraFields(s.IsWall), extras, s.IsWall ? "A wall section" : "A slab section");
        }
    }

    // ---- deck sections (ETABS 23.2: Define > Section Properties > Deck Sections, its Deck Property Data form) ----

    public const string DeckTable = "Deck Property Definitions";
    public static readonly string[] DeckTypes = ["Filled", "Unfilled", "Solid Slab"];
    /// <summary>Deck Property Data's fields the .e2k line has no keyword for.</summary>
    public static readonly string[] DeckExtraFields = ["Color", "Notes"];

    /// <summary>A deck's geometry and studs as the Deck Property Data form has them (lengths in the model's units, the stud
    /// strength in its force over length squared, the deck unit weight in force over length squared).</summary>
    public sealed record Deck(string Type, string SlabMaterial, string DeckMaterial, double SlabDepth, double RibDepth, double RibWidthTop, double RibWidthBottom,
        double RibSpacing, double ShearThickness, double UnitWeight, double StudDiameter, double StudHeight, double StudFu);

    /// <summary>Puts ETABS's own words where the Engine wrote others until 2026-12-23: DECKTYPE "Solid Slab" and a waffle slab's
    /// SLABRIBSPACING1 and SLABRIBSPACING2, as ETABS 23.2's .e2k gives them (GP5b). A model saved before still opens.</summary>
    public static void OwnWords(ShellSection s)
    {
        foreach (var line in s.Lines)
            for (var i = 0; i < line.Count; i++)
                line[i] = line[i] switch { "SLABRIBSPACINGDIR1" => "SLABRIBSPACING1", "SLABRIBSPACINGDIR2" => "SLABRIBSPACING2", "\"SolidSlab\"" => "\"Solid Slab\"", var w => w };
    }

    /// <summary>Adds or changes a deck section, written as ETABS 23 writes it in $ DECK PROPERTIES (SHELLPROP ... PROPTYPE
    /// "Deck" DECKTYPE ...): a filled deck has the concrete, the deck and the studs, an unfilled deck the deck only, a solid
    /// slab the concrete and the studs.</summary>
    public static ShellSection SetDeck(StructuralModel m, string name, string? was, Deck d)
    {
        Name(name, "deck section");
        var type = DeckTypes.FirstOrDefault(t => t.Replace(" ", "").Equals(d.Type.Replace(" ", ""), StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException($"The deck type is one of {string.Join(", ", DeckTypes)}.");
        bool concrete = type != "Unfilled", deck = type != "Solid Slab";
        if (concrete && !m.Materials.Exists(x => x.Name == d.SlabMaterial)) throw new ArgumentException($"There is no material '{d.SlabMaterial}' for the slab.");
        if (deck && !m.Materials.Exists(x => x.Name == d.DeckMaterial)) throw new ArgumentException($"There is no material '{d.DeckMaterial}' for the deck.");
        if (concrete && !(d.SlabDepth > 0)) throw new ArgumentException("The slab depth (tc) is above 0.");
        if (deck && (!(d.RibDepth > 0) || !(d.RibWidthTop > 0) || !(d.RibWidthBottom > 0) || !(d.RibSpacing > d.RibWidthTop) || !(d.ShearThickness > 0)))
            throw new ArgumentException("The deck needs a rib depth, rib widths and a shear thickness above 0, and a rib spacing above the top rib width.");
        if (new[] { d.UnitWeight, d.StudDiameter, d.StudHeight, d.StudFu }.Any(x => x < 0 || double.IsNaN(x))) throw new ArgumentException("The unit weight and the stud values are 0 or more.");
        var old = m.ShellSections.Find(x => x.Name == (was ?? name));
        if (was is not null && old is null) throw new ArgumentException($"There is no deck section '{was}'.");
        if (old is not null && !old.IsDeck) throw new ArgumentException($"'{old.Name}' is a slab or wall section, not a deck.");
        if (was is not null && was != name && m.ShellSections.Exists(x => x.Name == name)) throw new ArgumentException($"A section is already named '{name}'.");
        if (old is null && m.ShellSections.Exists(x => x.Name == name)) throw new ArgumentException($"A section is already named '{name}'.");
        var line = new List<string> { "PROPTYPE", Quote("Deck"), "DECKTYPE", Quote(type) };
        if (concrete) line.AddRange(["CONCMATERIAL", Quote(d.SlabMaterial)]);
        if (deck) line.AddRange(["DECKMATERIAL", Quote(d.DeckMaterial)]);
        if (concrete) line.AddRange(["DECKSLABDEPTH", Number(d.SlabDepth)]);
        if (deck) line.AddRange(["DECKRIBDEPTH", Number(d.RibDepth), "DECKRIBWIDTHTOP", Number(d.RibWidthTop), "DECKRIBWIDTHBOTTOM", Number(d.RibWidthBottom), "DECKRIBSPACING", Number(d.RibSpacing),
            "DECKSHEARTHICKNESS", Number(d.ShearThickness), "DECKUNITWEIGHT", Number(d.UnitWeight)]);
        if (concrete) line.AddRange(["SHEARSTUDDIAM", Number(d.StudDiameter), "SHEARSTUDHEIGHT", Number(d.StudHeight), "SHEARSTUDFU", Number(d.StudFu)]);
        var sec = old ?? new ShellSection();
        if (old is null) m.ShellSections.Add(sec);
        var mods = old?.Lines.Where(l => l.Count > 0 && ShellModifiers.Contains(l[0])).ToList() ?? [];
        sec.Name = name;
        sec.Lines = [line, .. mods];
        if (was is not null && was != name) foreach (var a in m.AreaAssigns.Where(x => x.Section == was)) a.Section = name;
        SafeKept.SlabNow(m, was ?? name, name);
        return sec;
    }

    public static IReadOnlyDictionary<string, string> ShellExtras(ShellSection s) =>
        s.IsWall && s.Get("AUTORIGIDZONEAREA") == "Yes" && !Extras(s, ShellTable(s)).ContainsKey("RigidZone")
            ? new Dictionary<string, string>(Extras(s, ShellTable(s)), StringComparer.Ordinal) { ["RigidZone"] = "Yes" } : Extras(s, ShellTable(s));

    private static void SetExtras(Definition d, string table, string[] fields, IReadOnlyDictionary<string, string> extras, string what)
    {
        var row = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (k, v) in extras)
        {
            var f = fields.FirstOrDefault(x => x.Equals(k, StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException($"{what} has no field '{k}'. It has: {string.Join(", ", fields)}.");
            if (v.Trim().Length > 0) row[f] = v.Trim();
        }
        // Other tables the definition keeps (a concrete section's bar sizes) stay.
        var keep = d.Tables?.Where(t => t.Key == DefineTables.ColumnReinforcing).ToList() ?? [];
        d.Tables = row.Count > 0 ? new(StringComparer.OrdinalIgnoreCase) { [table] = [row] } : null;
        foreach (var (k, v) in keep) (d.Tables ??= new(StringComparer.OrdinalIgnoreCase))[k] = v;
    }

    private static IReadOnlyDictionary<string, string> Extras(Definition d, string table) =>
        d.Tables is not null && d.Tables.TryGetValue(table, out var rows) && rows.Count > 0 ? rows[0] : new Dictionary<string, string>();

    // ---- slab and wall types ----

    /// <summary>A ribbed slab's ribs, as ETABS 23.2 writes them: the overall depth (slab and ribs), the rib width at its top and
    /// bottom, the rib spacing, and the local axis (1 or 2) the ribs run along.
    /// A waffle slab has ribs both ways: Spacing is the spacing of the ribs parallel to the slab's 1 axis and Spacing2 of those parallel to its 2 axis.</summary>
    public sealed record Ribs(double OverallDepth, double WidthTop, double WidthBottom, double Spacing, int ParallelTo = 1, double? Spacing2 = null);

    /// <summary>ETABS 23.2's Composite Shear Wall Data (a wall with modeling type Composite), as ETABS writes it on the
    /// wall's second SHELLPROP line: the concrete and steel, the length (Wall / Pier) or height (Beam / Spandrel), the overall
    /// thickness, the web and flange plates, the tie bars, and the cracked in-plane and out-of-plane stiffness modifiers.</summary>
    public sealed record CompositeWall(string Concrete, string Steel, double? Length, double TotalThick, double PlateThick, double FlangeThick, double TieDiameter, double TieSpacing,
        double InPlane = 1, double OutOfPlane = 1, bool Spandrel = false);

    public static ShellSection SetShellType(StructuralModel m, string name, string? was, bool wall, string slabType, string modeling, double thickness, string material, bool oneWay, Ribs? ribs = null, CompositeWall? composite = null)
    {
        Name(name, "slab or wall section");
        if (string.Equals(modeling, "Composite", StringComparison.OrdinalIgnoreCase))
        {
            if (!wall || m.Target is ProgramOptions.Sap2000 or ProgramOptions.Safe) throw new ArgumentException("Only an ETABS wall has the Composite modeling type.");
            var c = composite ?? throw new ArgumentException("A composite wall needs its Composite Shear Wall Data: concrete, steel, overall thickness, web and flange plate thickness, tie bar diameter and spacing.");
            if (!m.Materials.Exists(x => x.Name == c.Concrete)) throw new ArgumentException($"There is no material '{c.Concrete}'.");
            if (!m.Materials.Exists(x => x.Name == c.Steel)) throw new ArgumentException($"There is no material '{c.Steel}'.");
            if (new[] { c.TotalThick, c.PlateThick, c.FlangeThick, c.TieDiameter, c.TieSpacing }.Any(x => !(x > 0))) throw new ArgumentException("The overall thickness, plate thicknesses and tie bar diameter and spacing are above 0.");
            if (!(c.TotalThick > 2 * c.PlateThick)) throw new ArgumentException("The overall thickness is more than the two web plates.");
            if (c.InPlane < 0 || c.OutOfPlane < 0) throw new ArgumentException("The cracked stiffness modifiers are 0 or more.");
            var oldC = m.ShellSections.Find(x => x.Name == (was ?? name));
            if (was is not null && oldC is null) throw new ArgumentException($"There is no slab or wall section '{was}'.");
            if (was is not null && was != name && m.ShellSections.Exists(x => x.Name == name)) throw new ArgumentException($"A section is already named '{name}'.");
            var two = new List<string> { "CONCMATERIALCOMP", Quote(c.Concrete), "STEELMATERIALCOMP", Quote(c.Steel) };
            // A spandrel's length is left out by the caller, but ETABS keeps the one the wall had, or its form's own: Y02 of
            // FINALSAVES4 (2026-12-22) still holds the 1200 mm Wall1 was made with after it was changed to Beam / Spandrel.
            // The form starts at 1200 mm, or 150 in in inches; in feet no save shows it, so none is made up.
            var length = c.Length ?? (c.Spandrel ? oldC?.Number("WALLLENGTH") ?? (m.Units.Length.ToUpperInvariant() switch { "IN" => 150, "FT" => null, _ => (double?)m.FromMetres(1.2) }) : null);
            if (length is { } len) two.AddRange(["WALLLENGTH", Number(len)]);
            two.AddRange(["TOTALTHICK", Number(c.TotalThick), "PLATETHICK", Number(c.PlateThick), "FLANGEPLATETHICK", Number(c.FlangeThick), "TIEBARDIAMETER", Number(c.TieDiameter),
                "TIEBARSPACING", Number(c.TieSpacing), "CSTIFFNESSMODIFIER1", Number(c.InPlane), "CSTIFFNESSMODIFIER2", Number(c.OutOfPlane), "ISPANDREL", Quote(c.Spandrel ? "Yes" : "No")]);
            var secC = oldC ?? new ShellSection();
            if (oldC is null) m.ShellSections.Add(secC);
            var modsC = oldC?.Lines.Where(l => l.Count > 0 && ShellModifiers.Contains(l[0])).ToList() ?? [];
            secC.Name = name;
            secC.Lines = [["PROPTYPE", Quote("Wall"), "MATERIAL", Quote(c.Concrete), "MODELINGTYPE", Quote("Composite"), "WALLTHICKNESS", Number(c.TotalThick)], two, .. modsC];
            if (was is not null && was != name) foreach (var a in m.AreaAssigns.Where(x => x.Section == was)) a.Section = name;
            return secC;
        }
        var layered = string.Equals(modeling, "Layered", StringComparison.OrdinalIgnoreCase);
        if (!(layered && string.IsNullOrEmpty(material)) && !m.Materials.Exists(x => x.Name == material)) throw new ArgumentException($"There is no material '{material}'.");
        if (!(thickness > 0)) throw new ArgumentException("The thickness must be above 0.");
        var type = SlabTypes.FirstOrDefault(t => t.Equals(slabType, StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException($"The slab type is one of {string.Join(", ", SlabTypes)}.");
        var model = ModelingTypes.FirstOrDefault(t => t.Equals(modeling, StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException($"The modeling type is one of {string.Join(", ", ModelingTypes)}.");
        var old = m.ShellSections.Find(x => x.Name == (was ?? name));
        if (was is not null && old is null) throw new ArgumentException($"There is no slab or wall section '{was}'.");
        if (was is not null && was != name && m.ShellSections.Exists(x => x.Name == name)) throw new ArgumentException($"A section is already named '{name}'.");
        var line = wall
            ? new List<string> { "PROPTYPE", Quote("Wall"), "MATERIAL", Quote(material), "MODELINGTYPE", Quote(model), "WALLTHICKNESS", Number(thickness) }
            : new List<string> { "PROPTYPE", Quote("Slab"), "MATERIAL", Quote(material), "MODELINGTYPE", Quote(model) };
        // A layered section takes its materials from its layers: the form shows "Not Applicable" and the line has none.
        if (layered && string.IsNullOrEmpty(material)) line.RemoveRange(2, 2);
        if (!wall)
        {
            if (oneWay) line.AddRange(["ONEWAYLOADDIST", Quote("Yes")]);
            if (type is "Ribbed" or "Waffle")
            {
                if (ribs is null) throw new ArgumentException(type == "Waffle"
                    ? "A waffle slab needs its ribs: overall_depth, rib_width_top, rib_width_bottom, rib_spacing (ribs parallel to the 1 axis) and rib_spacing_2 (parallel to the 2 axis)."
                    : "A ribbed slab needs its ribs: overall_depth, rib_width_top, rib_width_bottom, rib_spacing (and rib_direction 1 or 2).");
                if (!(ribs.OverallDepth > thickness)) throw new ArgumentException("The overall depth of a ribbed slab is more than its slab thickness.");
                if (!(ribs.WidthTop > 0) || !(ribs.WidthBottom > 0) || ribs.WidthBottom > ribs.WidthTop + 1e-12) throw new ArgumentException("The rib widths are more than 0, the bottom no wider than the top.");
                if (!(ribs.Spacing > ribs.WidthTop)) throw new ArgumentException("The rib spacing is more than the rib width.");
                if (type == "Waffle")
                {
                    var two = ribs.Spacing2 ?? ribs.Spacing;
                    if (!(two > ribs.WidthTop)) throw new ArgumentException("The rib spacing is more than the rib width.");
                    line.AddRange(["SLABTYPE", Quote(type), "OVERALLDEPTH", Number(ribs.OverallDepth), "SLABTHICKNESS", Number(thickness), "SLABRIBWIDTHTOP", Number(ribs.WidthTop),
                        "SLABRIBWIDTHBOTTOM", Number(ribs.WidthBottom), "SLABRIBSPACING1", Number(ribs.Spacing), "SLABRIBSPACING2", Number(two)]);
                }
                else if (ribs.ParallelTo is not (1 or 2)) throw new ArgumentException("The ribs run along local axis 1 or 2.");
                else line.AddRange(["SLABTYPE", Quote(type), "OVERALLDEPTH", Number(ribs.OverallDepth), "SLABTHICKNESS", Number(thickness), "SLABRIBWIDTHTOP", Number(ribs.WidthTop),
                    "SLABRIBWIDTHBOTTOM", Number(ribs.WidthBottom), "SLABRIBSPACING", Number(ribs.Spacing), "SLABRIBPARALLELTOAXIS", ribs.ParallelTo.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
            }
            else line.AddRange(["SLABTYPE", Quote(type), "SLABTHICKNESS", Number(thickness)]);
        }
        // The time dependent properties' own notional size, which the form does not ask for, stays (SAFE 22.7's models, 2026-12-23).
        if (old?.Get("NOTIONALUSERVALUE") is { } notional) line.AddRange(["NOTIONALUSERVALUE", notional]);
        if (wall && old?.Get("AUTORIGIDZONEAREA") == "Yes") line.AddRange(["AUTORIGIDZONEAREA", Quote("Yes")]);
        var sec = old ?? new ShellSection();
        if (old is null) m.ShellSections.Add(sec);
        var mods = old?.Lines.Where(l => l.Count > 0 && ShellModifiers.Contains(l[0])).ToList() ?? [];
        sec.Name = name;
        sec.Lines = [line, .. mods];
        if (was is not null && was != name) foreach (var a in m.AreaAssigns.Where(x => x.Section == was)) a.Section = name;
        SafeKept.SlabNow(m, was ?? name, name);
        return sec;
    }

    // ---- property modifiers ----

    /// <summary>The modifiers on a section or an assignment, every key with 1 where none is set.</summary>
    public static Dictionary<string, double> Modifiers(IEnumerable<List<string>> lines, string[] keys)
    {
        var o = keys.ToDictionary(k => k, _ => 1.0);
        foreach (var l in lines)
            for (var i = 0; i + 1 < l.Count; i++)
                if (keys.Contains(l[i]) && TryNumber(l[i + 1], out var v)) o[l[i]] = v;
        return o;
    }

    /// <summary>Sets the modifiers (all of them, 1 for those not given) on their own line; all 1 takes the line away.</summary>
    public static void CheckModifiers(string[] keys, IReadOnlyDictionary<string, double> values)
    {
        foreach (var (k, v) in values)
        {
            if (!keys.Contains(k)) throw new ArgumentException($"There is no modifier '{k}'. Modifiers: {string.Join(", ", keys)}.");
            if (double.IsNaN(v) || double.IsInfinity(v) || v < 0) throw new ArgumentException($"{k} must be 0 or more.");
        }
    }

    public static void SetModifiers(List<List<string>> lines, string[] keys, IReadOnlyDictionary<string, double> values)
    {
        CheckModifiers(keys, values);
        var now = Modifiers(lines, keys);
        foreach (var (k, v) in values) now[k] = v;
        Remove(lines, keys);
        // Only the modifiers that are not 1, as the program's own text has them (ETABS's .e2k: SHELLPROP "SLAB200" M11MOD 0.25
        // M22MOD 0.25), so a section set again with the same values reads as the same (0.4.115 every-option test:
        // define_shell_type extras, all ten written over the file's two, seen as a change with nothing to save).
        var set = keys.Where(k => Math.Abs(now[k] - 1) > 1e-12).ToList();
        if (set.Count > 0) lines.Add([.. set.SelectMany(k => new[] { k, Number(now[k]) })]);
    }

    // ---- assignments on a member, joint or shell ----

    /// <summary>Takes these keywords and their values off every line, and drops lines left empty.</summary>
    public static void Remove(List<List<string>> lines, params string[] keys)
    {
        foreach (var l in lines)
            for (var i = 0; i + 1 < l.Count;)
                if (keys.Contains(l[i])) l.RemoveRange(i, 2); else i += 2;
        lines.RemoveAll(l => l.Count == 0);
    }

    public static string? Value(List<List<string>> lines, string key)
    {
        foreach (var l in lines)
            for (var i = 0; i + 1 < l.Count; i += 2) if (l[i] == key) return Unquote(l[i + 1]);
        return null;
    }

    public static void Put(List<List<string>> lines, string key, string? value)
    {
        Remove(lines, key);
        if (value is not null) lines.Add([key, value]);
    }

    /// <summary>Releases at each end, e.g. ["M2","M3"] and ["M3"], as ETABS writes them ("M2I M3I M3J"). Empty takes them off.</summary>
    public static void SetReleases(LineAssign a, IReadOnlyCollection<string> i, IReadOnlyCollection<string> j)
    {
        CheckReleases(i, j);
        var text = string.Join(" ", Releases.Where(i.Contains).Select(r => r + "I").Concat(Releases.Where(j.Contains).Select(r => r + "J")));
        Put(a.Extra, "RELEASE", text.Length == 0 ? null : Quote(text));
    }

    public static void CheckReleases(IReadOnlyCollection<string> i, IReadOnlyCollection<string> j)
    {
        foreach (var r in i.Concat(j)) if (!Releases.Contains(r)) throw new ArgumentException($"There is no release '{r}'. Releases: {string.Join(", ", Releases)}.");
        foreach (var r in Releases) if (i.Contains(r) && j.Contains(r) && r is "P" or "T") throw new ArgumentException($"{r} released at both ends leaves the member unstable.");
    }

    /// <summary>The partial fixity springs of a frame, by release and end ("M3I" = M3 at the start), from its table row.</summary>
    public static Dictionary<string, double> PartialFixity(LineAssign a) =>
        AssignTables.Row(a, AssignTables.PartialFixity).Where(kv => kv.Key.EndsWith("Spring", StringComparison.Ordinal) && TryNumber(kv.Value, out var v) && v > 0)
            .ToDictionary(kv => kv.Key[..^"Spring".Length], kv => double.Parse(kv.Value, System.Globalization.CultureInfo.InvariantCulture), StringComparer.Ordinal);

    /// <summary>Checks partial fixity springs ("M3I": stiffness, 0 or more) against the releases the frame will have.</summary>
    public static void CheckPartialFixity(IReadOnlyDictionary<string, double> springs, IReadOnlyCollection<string> i, IReadOnlyCollection<string> j)
    {
        foreach (var (key, value) in springs)
        {
            var end = key.Length > 1 ? key[^1] : ' ';
            var dof = key.Length > 1 ? key[..^1] : "";
            if (!Releases.Contains(dof) || end is not ('I' or 'J')) throw new ArgumentException($"There is no partial fixity '{key}'. They are a release and its end: {string.Join(", ", Releases.SelectMany(r => new[] { r + "I", r + "J" }))}.");
            if (value < 0 || double.IsNaN(value)) throw new ArgumentException($"The partial fixity spring {key} is a stiffness, 0 or more.");
            if (value > 0 && !(end == 'I' ? i : j).Contains(dof)) throw new ArgumentException($"A partial fixity spring needs its release: {dof} is not released at the {(end == 'I' ? "start" : "end")}.");
        }
    }

    /// <summary>Sets a frame's partial fixity springs (0 takes one off), keeping only those on released ends.</summary>
    public static void SetPartialFixity(LineAssign a, IReadOnlyDictionary<string, double>? springs)
    {
        var now = PartialFixity(a);
        foreach (var (k, v) in springs ?? new Dictionary<string, double>()) if (v > 0) now[k] = v; else now.Remove(k);
        var (i, j) = ReleasesOf(a);
        var row = now.Where(kv => (kv.Key[^1] == 'I' ? i : j).Contains(kv.Key[..^1])).ToDictionary(kv => kv.Key + "Spring", kv => Number(kv.Value), StringComparer.Ordinal);
        AssignTables.Set(a, new Dictionary<string, List<Dictionary<string, string>>> { [AssignTables.PartialFixity] = row.Count == 0 ? [] : [row] });
    }

    public static (List<string> I, List<string> J) ReleasesOf(LineAssign a)
    {
        var words = (Value(a.Extra, "RELEASE") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return (words.Where(w => w.EndsWith('I')).Select(w => w[..^1]).ToList(), words.Where(w => w.EndsWith('J')).Select(w => w[..^1]).ToList());
    }

    // ---- springs ----

    public static readonly Dictionary<string, (string Heading, string Word, string[] Keys)> SpringKinds = new()
    {
        ["point"] = ("POINT SPRING PROPERTIES", "POINTSPRING", ["UX", "UY", "UZ", "RX", "RY", "RZ"]),
        ["line"] = ("LINE SPRING PROPERTIES", "LINESPRING", ["U1", "U2", "U3", "R1"]),
        ["area"] = ("AREA SPRING PROPERTIES", "AREASPRING", ["U1", "U2", "U3"]),
    };

    public static List<SpringDef> Springs(StructuralModel m)
    {
        var list = new List<SpringDef>();
        foreach (var (kind, (heading, word, keys)) in SpringKinds)
            foreach (var line in m.Passthrough.Where(r => r.Heading == heading).SelectMany(r => r.Lines))
            {
                var t = Tokenize(line);
                if (t.Count < 2 || t[0] != word) continue;
                var name = Unquote(t[1]);
                var s = list.Find(x => x.Kind == kind && x.Name == name);
                if (s is null) list.Add(s = new SpringDef(kind, name, keys.ToDictionary(k => k, _ => 0.0)));
                for (var i = 2; i + 1 < t.Count; i += 2) if (keys.Contains(t[i]) && TryNumber(t[i + 1], out var v)) s.Values[t[i]] = v;
            }
        return list;
    }

    public static void SetSpring(StructuralModel m, string kind, string name, IReadOnlyDictionary<string, double> values, bool stiffnessElsewhere = false)
    {
        if (!SpringKinds.TryGetValue(kind, out var k)) throw new ArgumentException("The spring kind is point, line or area.");
        Name(name, "spring property");
        foreach (var (key, v) in values)
        {
            if (!k.Keys.Contains(key)) throw new ArgumentException($"A {kind} spring has {string.Join(", ", k.Keys)}, not '{key}'.");
            if (double.IsNaN(v) || double.IsInfinity(v) || v < 0) throw new ArgumentException($"{key} must be a stiffness, 0 or more.");
        }
        // A spring from a soil profile or from link properties takes its stiffness from those (ETABS 23.2's Spring Stiffness Options).
        if (!stiffnessElsewhere && !values.Values.Any(v => v > 0)) throw new ArgumentException("Give at least one stiffness above 0.");
        var raw = m.Passthrough.Find(r => r.Heading == k.Heading);
        if (raw is null)
        {
            // ETABS writes the spring properties after the wall properties, ahead of the points.
            raw = new RawSection { Heading = k.Heading, After = m.Passthrough.LastOrDefault(r => r.Heading.EndsWith("SPRING PROPERTIES", StringComparison.Ordinal))?.Heading ?? "WALL PROPERTIES" };
            m.Passthrough.Add(raw);
        }
        // A changed spring keeps its place in the list: the objects of the .EDB name it by that place, and a renamed one put
        // last read as one deleted and another added (the area spring of Ahmed's run copy, 2026-12-23).
        var at = raw.Lines.FindIndex(l => Tokenize(l) is { Count: >= 2 } t && t[0] == k.Word && Unquote(t[1]) == name);
        raw.Lines.RemoveAll(l => Tokenize(l) is { Count: >= 2 } t && t[0] == k.Word && Unquote(t[1]) == name);
        raw.Lines.Insert(at < 0 ? raw.Lines.Count : at, "  " + Line([k.Word, Quote(name), "STIFFNESSOPTION", Quote("USERDEFINED")], [.. k.Keys.SelectMany(x => new[] { x, Number(values.TryGetValue(x, out var v) ? v : 0) })]));
    }

    public static IEnumerable<string> SpringUsers(StructuralModel m, string kind, string name) => kind switch
    {
        "point" => m.PointAssigns.Where(a => Value(a.Extra, "SPRINGPROP") == name).Select(a => a.Point + "@" + a.Story),
        "line" => m.LineAssigns.Where(a => Value(a.Extra, "SPRINGPROP") == name).Select(a => a.Label + "@" + a.Story),
        _ => m.AreaAssigns.Where(a => Value(a.Extra, "SPRINGPROP") == name).Select(a => a.Label + "@" + a.Story),
    };

    /// <summary>A spring renamed: its line, its own row and the objects it is assigned to follow (deleting it to make it again under the new name was refused while in use).</summary>
    public static void RenameSpring(StructuralModel m, string kind, string was, string name)
    {
        if (!SpringKinds.TryGetValue(kind, out var k)) throw new ArgumentException("The spring kind is point, line or area.");
        Name(name, "spring property");
        if (!Springs(m).Exists(s => s.Kind == kind && s.Name == was)) throw new ArgumentException($"There is no {kind} spring '{was}'.");
        if (was == name) return;
        if (Springs(m).Exists(s => s.Kind == kind && s.Name == name)) throw new ArgumentException($"There is a {kind} spring '{name}' already.");
        foreach (var r in m.Passthrough.Where(r => r.Heading == k.Heading))
            for (var i = 0; i < r.Lines.Count; i++)
                if (Tokenize(r.Lines[i]) is { Count: >= 2 } t && t[0] == k.Word && Unquote(t[1]) == was) { t[1] = Quote(name); r.Lines[i] = "  " + string.Join(" ", t); }
        foreach (var x in kind switch { "point" => m.PointAssigns.Select(a => a.Extra), "line" => m.LineAssigns.Select(a => a.Extra), _ => m.AreaAssigns.Select(a => a.Extra) })
            if (Value(x, "SPRINGPROP") == was) Put(x, "SPRINGPROP", Quote(name));
        foreach (var r in m.DefinitionTables?.GetValueOrDefault(StructureExtras.SpringTable(kind)) ?? []) if (r.GetValueOrDefault("Name") == was) r["Name"] = name;
        if (kind == "line") SafeKept.LineSpringNow(m, was, name);
    }

    public static void DeleteSpring(StructuralModel m, string kind, string name)
    {
        if (!SpringKinds.TryGetValue(kind, out var k)) throw new ArgumentException("The spring kind is point, line or area.");
        if (!Springs(m).Exists(s => s.Kind == kind && s.Name == name)) throw new ArgumentException($"There is no {kind} spring '{name}'.");
        var users = SpringUsers(m, kind, name).Take(5).ToList();
        if (users.Count > 0) throw new ArgumentException($"{name} is assigned to {string.Join(", ", users)}: take it off those first.");
        foreach (var r in m.Passthrough.Where(r => r.Heading == k.Heading))
            r.Lines.RemoveAll(l => Tokenize(l) is { Count: >= 2 } t && t[0] == k.Word && Unquote(t[1]) == name);
        m.Passthrough.RemoveAll(r => r.Heading == k.Heading && r.Lines.Count == 0);
    }

    // ---- link properties ----

    public const string LinkHeading = "LINK PROPERTIES";
    public static readonly string[] LinkTypes = ["LINEAR", "DAMPER", "GAP", "HOOK", "PLASTIC (WEN)", "RUBBER ISOLATOR", "FRICTION ISOLATOR", "MULTILINEAR ELASTIC", "MULTILINEAR PLASTIC"];
    public static readonly string[] LinkDofs = ["U1", "U2", "U3", "R1", "R2", "R3"];

    /// <summary>ETABS 23.2's own word for the damper in a text file (I01, I11, GP4 and LC0). The Engine wrote DAMPER, which none of
    /// ETABS's files says, and took ETABS's word for a type it did not know (2026-12-23).</summary>
    const string EtabsDamper = "DAMPER - EXPONENTIAL";

    /// <summary>A link property: its type, and per active direction its effective stiffness and damping (the linear
    /// analysis uses these; a nonlinear type's own curve goes in by Edit > Model Text).</summary>
    public sealed record LinkDef(string Name, string Type, Dictionary<string, (double Stiff, double Damp)> Dofs);

    /// <summary>What the forms say of a link whose type the Engine does not read from the file yet (bilinear, friction spring and Sumitomo dampers, T/C
    /// friction, triple pendulum, high damping rubber: TYPE and a number from an .EDB, the program's own word from an .e2k), or null. Its form showed it as Linear, and OK made it linear (2027-01-02):
    /// until its record is read it is not changed here, so the file keeps every value of it.</summary>
    public static string? UnreadLink(StructuralModel m, string name) => Links(m).Find(l => l.Name == name) is { } l && !LinkTypes.Contains(l.Type, StringComparer.OrdinalIgnoreCase)
        ? $"Link property {name} is of a type the Engine does not read from the file yet, so its values are kept in the file as they are and nothing of it is changed here. Change it in the program itself." : null;

    /// <summary>Whether a link's text lines say more than the Engine reads from them (a gap's stiffness and opening, points, mass, a fixed direction,
    /// a coupled term): OK in the form would write the link again without it (2027-01-02), so the form leaves such a link alone.</summary>
    public static bool LinkSaysMore(StructuralModel m, string name) => m.Passthrough.Where(r => r.Heading == LinkHeading).SelectMany(r => r.Lines).Select(Tokenize)
        .Any(t => t.Count >= 2 && t[0].StartsWith("LINKPROP", StringComparison.Ordinal) && Unquote(t[1]) == name && (t[0] != "LINKPROP"
            || Enumerable.Range(1, Math.Max(0, (t.Count - 1) / 2)).Select(i => t[2 * i].ToUpperInvariant()).Any(k => k is not ("TYPE" or "DOF" or "KE" or "CE")
                && !(k.Length > 2 && LinkDofs.Contains(k[..2]) && k[2..] is ("STIFF" or "DAMP")))));

    public static List<LinkDef> Links(StructuralModel m)
    {
        var list = new List<LinkDef>();
        foreach (var line in m.Passthrough.Where(r => r.Heading == LinkHeading).SelectMany(r => r.Lines))
        {
            var t = Tokenize(line);
            if (t.Count < 3 || t[0] != "LINKPROP") continue;
            var name = Unquote(t[1]);
            var at = list.FindIndex(x => x.Name == name);
            if (at < 0) { list.Add(new LinkDef(name, "LINEAR", [])); at = list.Count - 1; }
            var l = list[at];
            string? dof = null;
            for (var i = 2; i + 1 < t.Count; i += 2)
            {
                var k = t[i]; var v = Unquote(t[i + 1]);
                if (k == "TYPE") list[at] = l = l with { Type = v.Equals(EtabsDamper, StringComparison.OrdinalIgnoreCase) ? "DAMPER" : v };
                else if (k == "DOF" && LinkDofs.Contains(v)) { dof = v; if (!l.Dofs.ContainsKey(v)) l.Dofs[v] = (0, 0); }
                // ETABS's own line for a nonlinear type's direction: DOF "U1" KE 10000 CE 2 (its effective stiffness and damping).
                else if (k == "KE" && dof is not null && TryNumber(v, out var ke)) l.Dofs[dof] = (ke, l.Dofs.GetValueOrDefault(dof).Damp);
                else if (k == "CE" && dof is not null && TryNumber(v, out var ce)) l.Dofs[dof] = (l.Dofs.GetValueOrDefault(dof).Stiff, ce);
                else if (k.Length == 7 && k.EndsWith("STIFF", StringComparison.Ordinal) && LinkDofs.Contains(k[..2]) && TryNumber(v, out var st)) l.Dofs[k[..2]] = (st, l.Dofs.GetValueOrDefault(k[..2]).Damp);
                else if (k.Length == 6 && k.EndsWith("DAMP", StringComparison.Ordinal) && LinkDofs.Contains(k[..2]) && TryNumber(v, out var dm)) l.Dofs[k[..2]] = (l.Dofs.GetValueOrDefault(k[..2]).Stiff, dm);
            }
        }
        return list;
    }

    /// <summary>The Engine's link type for a SAP2000 or ETABS link type (SAP2000's dampers, isolators and the rest
    /// keep their own type in SAP2000's rows; the Engine analyses them by their effective stiffness and damping).</summary>
    public static string EngineLinkType(string type)
    {
        var t = type.Trim();
        if (LinkTypes.FirstOrDefault(x => x.Equals(t, StringComparison.OrdinalIgnoreCase)) is { } same) return same;
        if (t.Contains("Damper", StringComparison.OrdinalIgnoreCase)) return "DAMPER";
        if (t.Contains("Rubber", StringComparison.OrdinalIgnoreCase)) return "RUBBER ISOLATOR";
        if (t.Contains("Friction", StringComparison.OrdinalIgnoreCase) || t.Contains("Pendulum", StringComparison.OrdinalIgnoreCase) || t.Contains("Sliding", StringComparison.OrdinalIgnoreCase)) return "FRICTION ISOLATOR";
        if (t.Contains("Wen", StringComparison.OrdinalIgnoreCase)) return "PLASTIC (WEN)";
        if (t.Contains("MultiLinear", StringComparison.OrdinalIgnoreCase)) return t.Contains("Plastic", StringComparison.OrdinalIgnoreCase) ? "MULTILINEAR PLASTIC" : "MULTILINEAR ELASTIC";
        return "LINEAR";
    }

    public static void SetLink(StructuralModel m, string name, string type, IReadOnlyDictionary<string, (double Stiff, double Damp)> dofs, bool noDirection = false)
    {
        Name(name, "link property");
        type = LinkTypes.FirstOrDefault(x => x.Equals(type, StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException($"The link type is one of {string.Join(", ", LinkTypes)}.");
        if (dofs.Count == 0 && !noDirection) throw new ArgumentException("Give at least one direction (U1 to R3) with its stiffness.");
        foreach (var (k, (st, dm)) in dofs)
        {
            if (!LinkDofs.Contains(k)) throw new ArgumentException($"A link's directions are {string.Join(", ", LinkDofs)}, not '{k}'.");
            if (!double.IsFinite(st) || !double.IsFinite(dm) || st < 0 || dm < 0) throw new ArgumentException($"{k}: stiffness and damping are 0 or more.");
        }
        var raw = m.Passthrough.Find(r => r.Heading == LinkHeading);
        if (raw is null) m.Passthrough.Add(raw = new RawSection { Heading = LinkHeading, After = "WALL PROPERTIES" });
        var at = raw.Lines.FindIndex(l => Tokenize(l) is { Count: >= 2 } t && t[0] == "LINKPROP" && Unquote(t[1]) == name);
        raw.Lines.RemoveAll(l => Tokenize(l) is { Count: >= 2 } t && t[0] == "LINKPROP" && Unquote(t[1]) == name);
        var lines = new List<string> { "  " + Line(["LINKPROP", Quote(name), "TYPE", Quote(type)]) };
        foreach (var k in LinkDofs.Where(dofs.ContainsKey))
        {
            lines.Add("  " + Line(["LINKPROP", Quote(name), "DOF", Quote(k)]));
            lines.Add("  " + Line(["LINKPROP", Quote(name), k + "STIFF", Number(dofs[k].Stiff)]));
            if (dofs[k].Damp > 0) lines.Add("  " + Line(["LINKPROP", Quote(name), k + "DAMP", Number(dofs[k].Damp)]));
        }
        raw.Lines.InsertRange(at < 0 ? raw.Lines.Count : Math.Min(at, raw.Lines.Count), lines);
    }

    /// <summary>
    /// The link lines as ETABS reads them: a nonlinear type's effective stiffness and damping on its direction's line,
    /// DOF "U1" KE 10000 CE 2, as ETABS writes it. ETABS 20.0.0 read U1STIFF for a friction isolator as no stiffness at
    /// all (KE 0), and then could not build the analysis model, so the analysis never started (Engine run on Ehab's PC,
    /// 2026-12-14). A linear link keeps U1STIFF and U1DAMP, ETABS's own words for it.
    /// </summary>
    public static List<string> LinksForEtabs(IReadOnlyList<string> given)
    {
        var lines = given.Select(l => Tokenize(l) is { Count: 4 } d && d[0] == "LINKPROP" && d[2] == "TYPE" && Unquote(d[3]).Equals("DAMPER", StringComparison.OrdinalIgnoreCase)
            ? "  " + Line(["LINKPROP", d[1], "TYPE", Quote(EtabsDamper)]) : l).ToList();
        var types = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in lines)
            if (Tokenize(line) is { Count: >= 4 } t && t[0] == "LINKPROP" && t[2] == "TYPE") types[Unquote(t[1])] = Unquote(t[3]);
        bool Nonlinear(string name) => types.TryGetValue(name, out var ty) && !ty.Equals("LINEAR", StringComparison.OrdinalIgnoreCase);
        // Each nonlinear link's effective values by direction, taken from its STIFF and DAMP lines.
        var values = new Dictionary<(string, string), (string? Ke, string? Ce)>();
        foreach (var line in lines)
        {
            if (Tokenize(line) is not { Count: 4 } t || t[0] != "LINKPROP" || !Nonlinear(Unquote(t[1]))) continue;
            var (name, key) = (Unquote(t[1]), t[2]);
            if (key.Length == 7 && key.EndsWith("STIFF", StringComparison.Ordinal) && LinkDofs.Contains(key[..2])) values[(name, key[..2])] = (t[3], values.GetValueOrDefault((name, key[..2])).Ce);
            else if (key.Length == 6 && key.EndsWith("DAMP", StringComparison.Ordinal) && LinkDofs.Contains(key[..2])) values[(name, key[..2])] = (values.GetValueOrDefault((name, key[..2])).Ke, t[3]);
        }
        if (values.Count == 0) return [.. lines];
        var done = new HashSet<(string, string)>();
        var output = new List<string>();
        foreach (var line in lines)
        {
            var t = Tokenize(line);
            if (t.Count == 4 && t[0] == "LINKPROP" && values.ContainsKey((Unquote(t[1]), t[2].Length >= 2 ? t[2][..2] : "")) && (t[2].EndsWith("STIFF", StringComparison.Ordinal) || t[2].EndsWith("DAMP", StringComparison.Ordinal)))
            {
                // The value goes on its direction's line; a direction with no DOF line of its own gets one here.
                var key = (Unquote(t[1]), t[2][..2]);
                if (done.Add(key)) output.Add(DofLine(key.Item1, key.Item2, []));
                continue;
            }
            if (t.Count >= 4 && t[0] == "LINKPROP" && t[2] == "DOF" && values.ContainsKey((Unquote(t[1]), Unquote(t[3]))) && !t.Contains("FIXED") && !t.Contains("KE"))
            {
                var key = (Unquote(t[1]), Unquote(t[3]));
                if (done.Add(key)) output.Add(DofLine(key.Item1, key.Item2, t.Skip(4).ToList()));
                continue;
            }
            output.Add(line);
        }
        return output;

        string DofLine(string name, string dof, List<string> rest)
        {
            var (ke, ce) = values[(name, dof)];
            var words = new List<string> { "LINKPROP", Quote(name), "DOF", Quote(dof) };
            if (ke is not null) words.AddRange(["KE", ke]);
            if (ce is not null) words.AddRange(["CE", ce]);
            // A friction isolator's U1 must be nonlinear for ETABS to build the analysis model: with U1 linear, ETABS 20.0.0
            // answered 1 to CreateAnalysisModel, with NONLIN "Yes" K (its axial stiffness) it built (probe on Ehab's PC,
            // 2026-12-14). The Engine holds only the effective stiffness, so that is the axial stiffness too.
            if (dof == "U1" && ke is not null && !rest.Contains("NONLIN") && types.GetValueOrDefault(name, "").Equals("FRICTION ISOLATOR", StringComparison.OrdinalIgnoreCase))
                words.AddRange(["NONLIN", Quote("Yes"), "K", ke]);
            return "  " + Line([.. words, .. rest]);
        }
    }

    public static void DeleteLink(StructuralModel m, string name)
    {
        if (!Links(m).Exists(x => x.Name == name)) throw new ArgumentException($"There is no link property '{name}'.");
        foreach (var r in m.Passthrough.Where(r => r.Heading == LinkHeading))
            r.Lines.RemoveAll(l => Tokenize(l) is { Count: >= 2 } t && t[0] == "LINKPROP" && Unquote(t[1]) == name);
        m.Passthrough.RemoveAll(r => r.Heading == LinkHeading && r.Lines.Count == 0);
        // A link read from SAP2000's own rows (a .SDB or .s2k model) goes from those rows too: left there, a deleted link
        // stayed in the tables and was never deleted from the file (define_link delete on P01, 0.4.115 rerun 2026-12-14).
        if (m.DefinitionTables is { } t)
            foreach (var key in t.Keys.Where(k => k.StartsWith("Link Property Definitions ", StringComparison.OrdinalIgnoreCase)).ToList())
            {
                t[key].RemoveAll(r => r.GetValueOrDefault("Link") == name);
                if (t[key].Count == 0) t.Remove(key);
            }
    }

    // ---- frame hinges ----

    public const string HingeHeading = "FRAME HINGE ASSIGNMENTS";

    /// <summary>The degrees of freedom of an auto hinge, as Assign > Frame > Hinges offers them (the program picks the
    /// hinge from the code's tables for the member's section and kind).</summary>
    public static readonly string[] HingeDofs = ["M3", "M2", "P", "V2", "V3", "T", "P-M2-M3", "P-M3", "M3-V2"];
    /// <summary>The two SAP2000 has besides: its own export of a frame with such a hinge names them (NPQ8 A2, 2026-12-31).</summary>
    public static readonly string[] MoreSapHingeDofs = ["P-M2", "M2-M3"];

    /// <summary>One hinge on a frame: where along it (0 to 1 of its length) and its degrees of freedom.</summary>
    public sealed record HingeDef(double At, string Dof);

    /// <summary>Every hinge, by frame. The program cannot assign hinges by its API, so they go in by the file.</summary>
    public static List<(string Label, string Story, HingeDef Hinge)> Hinges(StructuralModel m)
    {
        var list = new List<(string, string, HingeDef)>();
        foreach (var line in m.Passthrough.Where(r => r.Heading == HingeHeading).SelectMany(r => r.Lines))
        {
            var t = Tokenize(line);
            if (t.Count < 7 || t[0] != "HINGEASSIGN") continue;
            string? dof = null; double? at = null;
            // The Modeler's form (AUTO "M3" RELDIST 0.05) and ETABS 23's own (DOF "PM2M3" ... RDISTANCE 0.05).
            for (var i = 3; i + 1 < t.Count; i++)
            {
                if (t[i] is "AUTO" or "DOF") { var d0 = Unquote(t[i + 1]); dof = HingeDofs.FirstOrDefault(h => h.Replace("-", "") == d0.Replace("-", "")) ?? d0; }
                else if (t[i] is "RELDIST" or "RDISTANCE" && TryNumber(t[i + 1], out var d)) at = d;
            }
            if (dof is not null && at is { } a) list.Add((Unquote(t[1]), Unquote(t[2]), new HingeDef(a, dof)));
        }
        return list;
    }

    public static List<HingeDef> HingesOf(StructuralModel m, string label, string story) =>
        Hinges(m).Where(h => h.Label == label && h.Story == story).Select(h => h.Hinge).ToList();

    public static void CheckHinges(IReadOnlyList<HingeDef> hinges)
    {
        foreach (var h in hinges)
        {
            if (!double.IsFinite(h.At) || h.At < 0 || h.At > 1) throw new ArgumentException("A hinge's relative distance is from 0 to 1 of the member's length.");
            if (!HingeDofs.Contains(h.Dof) && !MoreSapHingeDofs.Contains(h.Dof)) throw new ArgumentException($"A hinge is one of {string.Join(", ", HingeDofs)}, not '{h.Dof}'.");
        }
        if (hinges.GroupBy(h => (Math.Round(h.At, 6), h.Dof)).Any(g => g.Count() > 1)) throw new ArgumentException("Two of the hinges are the same, at the same place.");
    }

    /// <summary>Replaces the hinges of one frame (none takes them all off).</summary>
    public static void SetHinges(StructuralModel m, string label, string story, IReadOnlyList<HingeDef> hinges)
    {
        CheckHinges(hinges);
        bool Mine(string l) => Tokenize(l) is { Count: >= 3 } t && t[0] == "HINGEASSIGN" && Unquote(t[1]) == label && Unquote(t[2]) == story;
        var raw = m.Passthrough.Find(r => r.Heading == HingeHeading);
        if (raw is null)
        {
            if (hinges.Count == 0) return;
            m.Passthrough.Add(raw = new RawSection { Heading = HingeHeading, After = "LINE ASSIGNS" });
        }
        var at = raw.Lines.FindIndex(Mine);
        raw.Lines.RemoveAll(Mine);
        var lines = hinges.OrderBy(h => h.At).Select(h => "  " + Line(["HINGEASSIGN", Quote(label), Quote(story), "AUTO", Quote(h.Dof), "RELDIST", Number(h.At)])).ToList();
        raw.Lines.InsertRange(at < 0 ? raw.Lines.Count : Math.Min(at, raw.Lines.Count), lines);
        m.Passthrough.RemoveAll(r => r.Heading == HingeHeading && r.Lines.Count == 0);
    }

    /// <summary>The hinge lines of one frame as ETABS's own .e2k has them after the label and story (HINGEDISTRTYPE ...,
    /// AUTOHINGETYPE ... TABLEITEM ... DOF ... RDISTANCE ..., HYSTYPE ...), each kept word for word.</summary>
    public static List<string> HingeLinesOf(StructuralModel m, string label, string story) =>
        m.Passthrough.Where(r => r.Heading == HingeHeading).SelectMany(r => r.Lines)
            .Select(l => (l, t: Tokenize(l))).Where(x => x.t.Count >= 4 && x.t[0] == "HINGEASSIGN" && Unquote(x.t[1]) == label && Unquote(x.t[2]) == story)
            .Select(x => string.Join("  ", x.t.Skip(3))).ToList();

    /// <summary>Replaces the hinge lines of one frame with lines in ETABS's own form (Assign > Frame > Hinges as ETABS 23.2
    /// has it); none takes the frame's hinges off.</summary>
    public static void CheckHingeLines(IReadOnlyList<string> tails)
    {
        foreach (var t in tails)
        {
            var w = Tokenize(t);
            if (w.Count < 2 || w[0] is not ("HINGEDISTRTYPE" or "AUTOHINGETYPE" or "HINGEPROP" or "HYSTYPE" or "HINGELENGTH" or "INTEGRATIONTYPE" or "SPACINGTYPE")) throw new ArgumentException($"'{t}' is not a hinge line of ETABS's .e2k.");
        }
    }

    public static void SetHingeLines(StructuralModel m, string label, string story, IReadOnlyList<string> tails)
    {
        CheckHingeLines(tails);
        bool Mine(string l) => Tokenize(l) is { Count: >= 3 } t && t[0] == "HINGEASSIGN" && Unquote(t[1]) == label && Unquote(t[2]) == story;
        var raw = m.Passthrough.Find(r => r.Heading == HingeHeading);
        if (raw is null)
        {
            if (tails.Count == 0) return;
            m.Passthrough.Add(raw = new RawSection { Heading = HingeHeading, After = "LINE ASSIGNS" });
        }
        var at = raw.Lines.FindIndex(Mine);
        raw.Lines.RemoveAll(Mine);
        var lines = tails.Select(t => $"  HINGEASSIGN {Quote(label)}  {Quote(story)}  {t.Trim()}").ToList();
        raw.Lines.InsertRange(at < 0 ? raw.Lines.Count : Math.Min(at, raw.Lines.Count), lines);
        m.Passthrough.RemoveAll(r => r.Heading == HingeHeading && r.Lines.Count == 0);
    }

    private static void Name(string name, string what)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException($"Give the {what} a name.");
        if (name.Contains('"')) throw new ArgumentException("A name cannot have a double quote in it.");
    }
}
