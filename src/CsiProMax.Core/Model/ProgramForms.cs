using System.Reflection;
using CsiProMax.E2k;
using static CsiProMax.E2k.E2kText;

namespace CsiProMax.Model;

/// <summary>One item of a program's form: the table field it is, and the name the program shows for it.</summary>
public sealed record FormField(string Key, string Label);

/// <summary>A design the Design menu has, with the tables of its preferences (one per code) and, for ETABS, where the
/// .e2k keeps its code.</summary>
public sealed record DesignKind(string Kind, string Name, string TablePrefix, string? E2kHeading = null, string? E2kKeyword = null);

/// <summary>
/// The program's own single-row forms the .e2k has no keyword for: a design's View/Revise Preferences (one table per
/// design code) and the Analyze menu's options (active degrees of freedom, SAPFire solver, mesh settings, hinges).
/// Their items are the program's own table fields, with the names the program shows (read from ETABS 23.2 and
/// SAP2000 26.3 on Ahmed's PC, field/table-keys). A value set in a form is a row of that table in
/// <see cref="StructuralModel.DefinitionTables"/>; an item left blank is the program's own default.
/// </summary>
public static class ProgramForms
{
    private static readonly Dictionary<string, Dictionary<string, List<FormField>>> Catalogs = new(StringComparer.Ordinal);

    /// <summary>The program's form tables (SAFE's are ETABS's, as SAFE 23 names its tables as ETABS does).</summary>
    public static IReadOnlyDictionary<string, List<FormField>> Catalog(string target) => Load(target == ProgramOptions.Sap2000 ? "forms-sap2000.txt" : "forms-etabs.txt");

    /// <summary>
    /// The design overwrite tables of each object (Design > ... > View/Revise Overwrites), with the program's items, by
    /// table, without the object's own key fields (ETABS's Story, Label, UniqueName; SAP2000's Frame).
    /// </summary>
    public static IReadOnlyDictionary<string, List<FormField>> OverwriteCatalog(string target) => Load(target == ProgramOptions.Sap2000 ? "overwrites-sap2000.txt" : "overwrites-etabs.txt");

    /// <summary>The overwrite table prefixes of a design (ETABS's concrete frames have one for beams, one for columns).</summary>
    private static string[] OverwritePrefixes(string target, string kind) => (target, kind) switch
    {
        (ProgramOptions.Sap2000, "steel") => ["Overwrites - Steel Design - "],
        (ProgramOptions.Sap2000, "concrete") => ["Overwrites - Concrete Design - "],
        (ProgramOptions.Sap2000, "aluminum") => ["Overwrites - Aluminum Design - "],
        (ProgramOptions.Sap2000, "cold_formed") => ["Overwrites - Cold Formed Design - "],
        (ProgramOptions.Sap2000, _) => [],
        (_, "steel") => ["Steel Frame Design Overwrites - "],
        (_, "concrete") => ["Concrete Beam Overwrites - ", "Concrete Column Overwrites - "],
        (_, "composite") => ["Composite Beam Design Overwrites - "],
        (_, "composite_column") => ["Composite Column Design Overwrites - "],
        (_, "joist") => ["Steel Joist Design Overwrites - "],
        (ProgramOptions.Etabs, "shell") => ["Concrete Shell Overwrites - "],
        (_, "shear_wall") => ["Shear Wall Pier Design Overwrites - ", "Shear Wall Spandrel Design Overwrites - "],
        _ => [],
    };

    /// <summary>
    /// The overwrite tables of a design for a code, as the program names them (the code written as the table has it:
    /// "IS 11384:2022" is "IS 11384_2022"). ETABS's slab design (finite element based) has one table for every code.
    /// </summary>
    public static List<string> OverwriteTables(string target, string kind, string code)
    {
        var cat = kind == "shear_wall" && target != ProgramOptions.Sap2000 ? WallOverwriteCatalog() : OverwriteCatalog(target);
        if (target != ProgramOptions.Sap2000 && kind == "slab") return cat.ContainsKey(SlabOverwrites) ? [SlabOverwrites] : [];
        static string Norm(string x) => new(x.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
        // ETABS names the SJI 100-2020 joist overwrites "SJI-2020".
        if (kind == "joist" && Norm(code) == "sji1002020") code = "SJI-2020";
        var found = new List<string>();
        foreach (var prefix in OverwritePrefixes(target, kind))
            if ((cat.Keys.FirstOrDefault(k => k.Equals(prefix + code, StringComparison.OrdinalIgnoreCase))
                ?? cat.Keys.FirstOrDefault(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && Norm(k[prefix.Length..]) == Norm(code))
                // The preferences of BS 5950-1990 are "BS 5950-90" in ETABS's tables, its overwrites "BS 5950-1990" (OW40, 2026-12-24).
                ?? cat.Keys.FirstOrDefault(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && Norm(k[prefix.Length..]) == Norm(CodeInFile(target, code)))) is { } t) // ETABS itself
                found.Add(t);
        return found;
    }

    /// <summary>
    /// ETABS's shear wall design overwrites (Design > Shear Wall Design > View/Revise Pier/Spandrel Overwrites): a row per
    /// story of each pier or spandrel label, the label first (definition rows by label, not an object's).
    /// </summary>
    public static IReadOnlyDictionary<string, List<FormField>> WallOverwriteCatalog() => Load("wall-overwrites-etabs.txt");

    public static bool IsWallOverwrite(string table) => WallOverwriteCatalog().ContainsKey(table);

    public const string SlabOverwrites = "Concrete Slab Design Overwrites - Finite Element Based";

    /// <summary>The overwrite tables for the codes the model's designs have now.</summary>
    public static HashSet<string> CurrentOverwriteTables(StructuralModel m) =>
        Designs(m.Target).SelectMany(d => OverwriteTables(m.Target, d.Kind, Code(m, d.Kind) is { Length: > 0 } c ? c : Codes(m.Target, d.Kind).FirstOrDefault() ?? "")).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>True for a design overwrite table of either program.</summary>
    public static bool IsOverwrite(string table) => OverwriteCatalog(ProgramOptions.Etabs).ContainsKey(table) || OverwriteCatalog(ProgramOptions.Sap2000).ContainsKey(table);

    /// <summary>True for SAP2000's own overwrite tables (keyed by Frame).</summary>
    public static bool IsSapOverwrite(string table) => OverwriteCatalog(ProgramOptions.Sap2000).ContainsKey(table);

    private static IReadOnlyDictionary<string, List<FormField>> Load(string file)
    {
        lock (Catalogs)
        {
            if (Catalogs.TryGetValue(file, out var have)) return have;
            var map = new Dictionary<string, List<FormField>>(StringComparer.OrdinalIgnoreCase);
            using var stream = typeof(ProgramForms).Assembly.GetManifestResourceStream(file) ?? throw new InvalidOperationException("The forms list " + file + " is missing.");
            using var reader = new StreamReader(stream);
            while (reader.ReadLine() is { } line)
            {
                var at = line.IndexOf(" :: ", StringComparison.Ordinal);
                if (at <= 0) continue;
                map[line[..at]] = line[(at + 4)..].Split('|').Select(f => f.Split('=', 2)).Select(p => new FormField(p[0], p.Length > 1 ? p[1] : p[0])).ToList();
            }
            return Catalogs[file] = map;
        }
    }

    /// <summary>The designs of each program's Design menu, in its order.</summary>
    public static IReadOnlyList<DesignKind> Designs(string target) => target switch
    {
        ProgramOptions.Sap2000 =>
        [
            new("steel", "Steel Frame Design", "Preferences - Steel Design - "),
            new("concrete", "Concrete Frame Design", "Preferences - Concrete Design - "),
            new("aluminum", "Aluminum Frame Design", "Preferences - Aluminum Design - "),
            new("cold_formed", "Cold-Formed Steel Frame Design", "Preferences - Cold Formed Design - "),
            new("shell", "Concrete Shell Design", "Preferences - Concrete Shell Design - "),
        ],
        ProgramOptions.Safe => [new("slab", "Concrete Slab Design", "Concrete Slab Design Preferences - ", SlabDefs.SlabPreferences, "CONCRETESLABPREFERENCE")],
        _ =>
        [
            new("steel", "Steel Frame Design", "Steel Frame Design Preferences - ", "STEEL DESIGN PREFERENCES", "STEELPREFERENCE"),
            new("concrete", "Concrete Frame Design", "Concrete Frame Design Preferences - ", "CONCRETE DESIGN PREFERENCES", "CONCRETEPREFERENCE"),
            new("composite", "Composite Beam Design", "Composite Beam Design Preferences - ", "COMPOSITE DESIGN PREFERENCES", "COMPOSITEPREFERENCE"),
            new("composite_column", "Composite Column Design", "Composite Column Design Preferences - ", "COMPOSITE COLUMN DESIGN PREFERENCES", "COMPOSITECOLUMNPREFERENCE"),
            new("joist", "Steel Joist Design", "Steel Joist Design Preferences - "),
            new("shear_wall", "Shear Wall Design", "Shear Wall Design Preferences - ", "WALL DESIGN PREFERENCES", "WALLPREFERENCE"),
            new("slab", "Concrete Slab Design", "Concrete Slab Design Preferences - ", SlabDefs.SlabPreferences, "CONCRETESLABPREFERENCE"),
            new("shell", "Concrete Shell Design", "Concrete Shell Preferences - ", "CONCRETE SHELL DESIGN PREFERENCES", ShellWord),
        ],
    };

    /// <summary>ETABS designs concrete shells by one code, so neither its text nor its form names it (Ahmed 2026-12-30).</summary>
    internal const string ShellWord = "CONCRETESHELLPREFERENCE", EtabsShellCode = "Eurocode 2-2004"; // ETABS itself

    /// <summary>The Analyze menu's option forms of each program, as (menu item, table).</summary>
    public static IReadOnlyList<(string Item, string Table)> AnalysisForms(string target) => target switch
    {
        ProgramOptions.Sap2000 => [("Set Analysis Options...", "Analysis Options"), ("Set Active Degrees of Freedom...", "Active Degrees of Freedom")],
        // SAFE 20.1's (Ehab's pictures 2026-12-15, Analyze): the walls' mesh and the design and response recovery forms
        // too, tables SAFE keeps (tables-safe.txt) with ETABS's fields.
        ProgramOptions.Safe => [("Automatic Mesh Settings for Floors...", "Analysis Options - Automatic Mesh Settings for Floors"), ("Cracking Analysis Options...", "Analysis Options - Cracking Analysis Options"), ("Advanced SAPFire Options...", "Analysis Options - SAPFire Options"),
            ("Automatic Rectangular Mesh Settings for Walls...", "Analysis Options - Automatic Rectangular Mesh Options for Walls"), ("Advanced Design and Response Recovery Options...", "Analysis Options - Design and Response Recovery Options")],
        _ =>
        [
            ("Set Active Degrees of Freedom...", "Analysis Options - Active Degrees of Freedom"),
            ("Set Analysis Options: Nonlinear Hinges...", "Analysis Options - Analysis Model for Nonlinear Hinges"),
            ("Set Analysis Options: Design and Response Recovery...", "Analysis Options - Design and Response Recovery Options"),
            ("Automatic Mesh Settings for Floors...", "Analysis Options - Automatic Mesh Settings for Floors"),
            ("Automatic Rectangular Mesh Settings for Walls...", "Analysis Options - Automatic Rectangular Mesh Options for Walls"),
            ("Cracking Analysis Options...", "Analysis Options - Cracking Analysis Options"),
            ("Advanced SAPFire Options...", "Analysis Options - SAPFire Options"),
        ],
    };

    /// <summary>
    /// The Options menu's forms of each program (Ahmed 2026-11-27, every form): ETABS 23.2's Preferences
    /// (Dimensions/Tolerances, Graphics), Colors (Display, Output) and Miscellaneous Options; SAP2000 26.3's
    /// Preferences > Dimensions/Tolerances and Colors. SAFE has ETABS's. Group is the submenu the item is in.
    /// </summary>
    public static IReadOnlyList<(string Group, string Item, string Table)> OptionForms(string target) => target switch
    {
        ProgramOptions.Sap2000 =>
        [
            ("Preferences", "Dimensions/Tolerances...", "Preferences - Dimensional"),
            ("Colors", "Display...", "Options - Colors - Display"),
            ("Colors", "Output...", "Options - Colors - Output"),
        ],
        _ =>
        [
            ("Preferences", "Dimensions/Tolerances...", "Preferences - Tolerance"),
            ("Preferences", "Graphics...", "Preferences - Graphics"),
            ("Colors", "Display...", "Options - Colors - Display"),
            ("Colors", "Output...", "Options - Colors - Output"),
            ("", "Miscellaneous Options...", "Miscellaneous Options"),
        ],
    };

    /// <summary>True for an Options menu form that is the program's own setting (colours, start page...), not the model's:
    /// ETABS keeps those in its settings, so they stay with the model in CSI ProMax and are not put into ETABS's tables.</summary>
    public static bool IsProgramSetting(string table) =>
        table.StartsWith("Options - ", StringComparison.OrdinalIgnoreCase) || table.Equals("Miscellaneous Options", StringComparison.OrdinalIgnoreCase);

    /// <summary>True for a table of these forms (one row, no name to key it by).</summary>
    public static bool IsForm(string table) =>
        table.Contains("Design Preferences - ", StringComparison.OrdinalIgnoreCase) || table.StartsWith("Concrete Shell Preferences - ", StringComparison.OrdinalIgnoreCase) || table.StartsWith("Preferences - ", StringComparison.OrdinalIgnoreCase)
        || table.StartsWith("Analysis Options", StringComparison.OrdinalIgnoreCase) || table.Equals("Active Degrees of Freedom", StringComparison.OrdinalIgnoreCase)
        || IsProgramSetting(table);

    /// <summary>True when the program's own file or tables take this form's table (ETABS's tables for ETABS and SAFE).</summary>
    public static bool HasForm(string target, string table) => IsForm(table) && Catalog(target).ContainsKey(table);

    public static DesignKind Design(string target, string kind) =>
        Designs(target).FirstOrDefault(d => d.Kind == kind) ?? throw new ArgumentException($"There is no {kind} design here. The designs: {string.Join(", ", Designs(target).Select(d => d.Kind))}.");

    /// <summary>The codes a design has, as the program names them (its preference tables, one per code).</summary>
    public static List<string> Codes(string target, string kind)
    {
        var d = Design(target, kind);
        return Catalog(target).Keys.Where(t => t.StartsWith(d.TablePrefix, StringComparison.OrdinalIgnoreCase)).Select(t => t[d.TablePrefix.Length..]).OrderBy(c => c, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>The slab codes of SAFE's list that came with a later version than 20.1, and the version, by CSI's release notes
    /// (csiamerica.com, read 2026-12-23): CSA A23.3-19 in SAFE 20.3, ACI 318-25 in 23.0, KDS 14 20 00:2022 in 23.2. The 2023
    /// Eurocode came in ETABS 23.2, and SAFE's notes name none. // ETABS itself</summary>
    public static readonly (string Code, double Since)[] SafeCodesSince = [("CSA A233-19", 20.3), ("ACI 318-25", 23), ("Eurocode 2-2023", 23.2), ("KDS 14 20 00:2022", 23.2)];

    /// <summary>Codes ETABS 23.2 has tables for but not in its Design Code lists (pictures of the lists, 2026-12). It takes none of
    /// them: sent by table (PREFS2, 2026-12-24) or opened in an .EDB that names one (DS00 to DS27, 2026-12-31), it goes to its own
    /// default without a word, so the design would be to another code.</summary>
    static readonly Dictionary<string, string[]> EtabsCodesNotListed = new()
    {
        ["steel"] = ["Chinese 2010", "Chinese 2018", "SP 16-13330-2011"], ["concrete"] = ["Chinese 2010"], ["composite"] = ["Chinese 2010", "Chinese 2018", "CSA S16-09"],
        ["composite_column"] = ["Chinese 2010"], ["shear_wall"] = ["Chinese 2010"], ["slab"] = ["Chinese 2010", "Eurocode 2-2023"],
    };

    /// <summary>Codes SAP2000 26.3 has tables for but not in its Design Code lists (pictures of its preference forms, 2026-12-31): older editions, the Chinese codes and those of
    /// its sister CSiBridge. SAP2000 opens a file that names one under another code (DOPN, COD), so none is offered for a new choice.</summary>
    static readonly Dictionary<string, string[]> SapCodesNotListed = new()
    {
        ["steel"] = ["AASHTO-LRFD-2007", "AASHTO-LRFD-2020", "AISC-ASD01", "AISC-LRFD99", "BS5950 90", "CAN-CSA-S16-01", "Chinese 2010", "Chinese 2018", "CISC 95", "EUROCODE 3-1993", "Indian IS:800-1998", "Norsok N-004", "UBC97-ASD", "UBC97-LRFD"],
        ["concrete"] = ["AASHTO Concrete 07", "AASHTO LRFD 2012", "AASHTO LRFD 2014", "ACI 318-02", "ACI 318-05/IBC2003", "ACI 318-99", "AS 3600-01", "BS8110 89", "Chinese 2010", "CSA-A233-94", "EUROCODE 2-1992", "Eurocode 2-2023", "Hong Kong CP 2004",
            "Indian IRC 112-2020", "Italian DM 14-2-92", "Mexican RCDF 2001", "NZS 3101-95", "UBC97"],
        ["aluminum"] = ["AA-ASD 2000", "AA-LRFD 2000"],
    };

    /// <summary>The codes a design of this model can take: SAFE's list without what its version has not got yet, so none is offered that
    /// the save must refuse (Ahmed 2026-12-24 "so that everything is closed clearly"). The model's own code always stays.</summary>
    public static List<string> CodesFor(StructuralModel m, string kind)
    {
        var codes = Codes(m.Target, kind);
        if (m.Target != ProgramOptions.Safe && (m.Target == ProgramOptions.Sap2000 ? SapCodesNotListed : EtabsCodesNotListed).TryGetValue(kind, out var none)) { var has = Code(m, kind); return codes.Where(c => c == has || !none.Contains(c)).ToList(); }
        if (m.Target != ProgramOptions.Safe || kind != "slab") return codes;
        var (version, own) = (SafeVersionOf(m), Code(m, kind));
        return codes.Where(c => c == own || !SafeCodesSince.Any(x => x.Code == c && x.Since > version)).ToList();
    }

    /// <summary>SAFE's version of the model's file. SAFE 22.7 writes its file format, 23.01, before its version, and the model carries
    /// that one; a new model, which carries the plain 23.0.0, is saved into the empty SAFE 20.1 file the Engine has.</summary>
    static double SafeVersionOf(StructuralModel m)
    {
        if (m.ProgramVersion.Trim() == "23.01") return 22.7;
        if (m.OpenedFrom is null && m.ProgramVersion == new StructuralModel().ProgramVersion) return 20.1;
        var parts = m.ProgramVersion.Trim().Split('.');
        return E2kText.TryNumber(string.Join(".", parts.Take(2)), out var v) ? v : 20.1;
    }

    /// <summary>Says no to a code the model's version of SAFE has not got, before the model is changed.</summary>
    public static void NeedsCode(StructuralModel m, string kind, string code)
    {
        var known = Codes(m.Target, kind).FirstOrDefault(c => c.Equals(code.Trim(), StringComparison.OrdinalIgnoreCase));
        if (known is null || CodesFor(m, kind) is var codes && codes.Contains(known)) return;
        if (m.Target == ProgramOptions.Sap2000) throw new ArgumentException($"{Design(m.Target, kind).Name}: {known} is not in the Design Code list of SAP2000 26.3, which opens such a model under another code. The codes it has: {string.Join(", ", codes)}.");
        if (m.Target != ProgramOptions.Safe) throw new ArgumentException($"{Design(m.Target, kind).Name}: {known} is not in the Design Code list of ETABS 23.2, which changes it to its own default when it opens the model. The codes it has: {string.Join(", ", codes)}."); // ETABS itself
        throw new ArgumentException($"SAFE {E2kText.Number(SafeVersionOf(m))}, which this model is saved as, has no {known} for slabs: it came with a later version. The codes it has: {string.Join(", ", codes)}.");
    }

    /// <summary>The design codes chosen in the Modeler, by design kind (kept in the .cpm; for ETABS and SAFE also in the file).</summary>
    public const string CodesKept = "model|DESIGN CODES";

    /// <summary>The field of SAP2000's Program Control table that holds each design's code.</summary>
    public static readonly (string Kind, string Field)[] SapCodeFields = [("steel", "SteelCode"), ("concrete", "ConcCode"), ("aluminum", "AlumCode"), ("cold_formed", "ColdCode"), ("shell", "ConcSCode")];

    /// <summary>
    /// The codes ETABS's files and its Design Code lists write otherwise than its tables' names, which cannot hold every
    /// sign: "IS 456:2000" is the table "... - IS 456-2000". The names are those of ETABS 23.2's own lists (pictures of the
    /// seven Design Code lists, 2026-12). SP 16-13330-2011 is no longer in the list: it is spelled as its 2017 edition is.
    /// </summary>
    private static readonly Dictionary<string, string> EtabsFileCodes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["AS 4100-2020"] = "AS 4100:2020", ["EN 1993-1-1-2022"] = "EN 1993-1-1:2022", ["EN 1993-1-1-2005"] = "EN 1993-1-1:2005/A1:2014",
        ["IS 800-2007"] = "IS 800:2007", ["NZS 3404-1997"] = "NZS 3404:1997", ["SP 16-13330-2017"] = "SP 16.13330.2017", ["SP 16-13330-2011"] = "SP 16.13330.2011",
        ["CSA A233-14"] = "CSA A23.3-14", ["CSA A233-19"] = "CSA A23.3-19", ["CSA A233-24"] = "CSA A23.3-24", ["EN 1992-1-1-2023"] = "EN 1992-1-1:2023",
        ["IS 456-2000"] = "IS 456:2000", ["NZS 3101-2006"] = "NZS 3101:2006", ["Singapore CP 65-99"] = "Singapore CP 65:99", ["SP 63-13330-2012"] = "SP 63.13330.2012",
        ["TCVN 5574-2012"] = "TCVN 5574:2012", ["TCVN 5574-2018"] = "TCVN 5574:2018",
        ["BS 5950-90"] = "BS 5950-1990", ["IS 11384_2022"] = "IS 11384:2022", ["KDS 143180-2022"] = "KDS 14 31 80 : 2022",
    };

    /// <summary>A code as the program's file writes it. SAFE's lines keep the table's name; its file is written by EdbModel.Safe20CodeOf.</summary>
    public static string CodeInFile(string target, string code) => target is not (ProgramOptions.Sap2000 or ProgramOptions.Safe) && EtabsFileCodes.TryGetValue(code, out var f) ? f : code;

    /// <summary>The code of a design's own tables a name in the program's file stands for; the name itself when none does.</summary>
    public static string CodeOfFile(string target, string kind, string name) =>
        target is ProgramOptions.Sap2000 or ProgramOptions.Safe ? name : Codes(target, kind).FirstOrDefault(c => CodeInFile(target, c).Equals(name, StringComparison.OrdinalIgnoreCase)) ?? name;

    const string NewModelJoistCode = "SJI-2010";

    /// <summary>Whether the model says the joists' code itself (an .EDB's, or one picked), so that a save writes it.</summary>
    internal static bool SaysJoistCode(StructuralModel m) => m.Kept?.GetValueOrDefault(CodesKept)?.Find(r => r.GetValueOrDefault("Kind") == "joist")?.GetValueOrDefault("Code") is { Length: > 0 };

    /// <summary>The code of a design: chosen in the Modeler, else what the .e2k says, else "".</summary>
    public static string Code(StructuralModel m, string kind)
    {
        if (m.Kept?.GetValueOrDefault(CodesKept)?.Find(r => r.GetValueOrDefault("Kind") == kind)?.GetValueOrDefault("Code") is { Length: > 0 } kept) return kept;
        var d = Designs(m.Target).FirstOrDefault(x => x.Kind == kind);
        // ETABS's text has no line for the joists' code: a model that says none has the one ETABS 23.2's own new models have (00-base, 2027-01-01).
        if (kind == "joist" && d is not null && m.Target is not (ProgramOptions.Sap2000 or ProgramOptions.Safe)) return NewModelJoistCode;
        if (d?.E2kHeading is null) return "";
        if (d.E2kKeyword == ShellWord) return EtabsShellCode;
        return (m.Passthrough.Find(x => x.Heading == d.E2kHeading)?.Lines ?? []).Select(Tokenize).Where(t => t.Count > 0 && t[0] == d.E2kKeyword)
            .Select(t => Value(t, "CODE")).FirstOrDefault(c => c is not null) is { } inFile ? CodeOfFile(m.Target, kind, inFile) : "";
    }

    /// <summary>The code of ETABS's composite walls, on a tab of its own in the wall preferences.</summary>
    public const string CompositeWallCode = "AISC 360-22 Composite";

    /// <summary>What picking the composite walls' code comes to: the walls designed by it now, and what makes another wall one of them.</summary>
    public static string CompositeWallNote(StructuralModel m)
    {
        var sections = m.ShellSections.Where(s => s.IsWall && s.Get("MODELINGTYPE") == "Composite").Select(s => s.Name).ToHashSet();
        var walls = m.AreaAssigns.Count(a => a.Section is { } s && sections.Contains(s));
        var own = Code(m, "shear_wall");
        return $"Nothing had to change: {CompositeWallCode} is already the code of every wall with a composite section ({walls} wall{(walls == 1 ? "" : "s")} in this model), and the other walls stay on {(own.Length > 0 ? own : "their own code")}. "
            + "To design a wall by it, give the wall a composite section: define_shell_type with modeling Composite (its concrete, steel plates and ties), then assign it to the wall.";
    }

    /// <summary>Sets a design's code, refused unless the program has it.</summary>
    public static void SetCode(StructuralModel m, string kind, string code)
    {
        var d = Design(m.Target, kind);
        var codes = Codes(m.Target, kind);
        var known = codes.FirstOrDefault(c => c.Equals(code.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException($"{d.Name} has no code '{code}'. Its codes: {string.Join(", ", codes)}.");
        // ETABS keeps its composite walls' preferences by themselves, always by this code: picked for the walls, ETABS 23.2 kept
        // the concrete walls' code as it was (edits3 209). So picking it is no fault and changes nothing: CompositeWallNote says
        // which walls go by it and how another one does (Ahmed 2026-12-24).
        if (kind == "shear_wall" && known == CompositeWallCode || d.E2kKeyword == ShellWord) return;
        ProgramFiles.EdbModel.OverwritesFollowCode(m, kind, known);
        m.Kept ??= new(StringComparer.OrdinalIgnoreCase);
        var rows = m.Kept.TryGetValue(CodesKept, out var have) ? have : m.Kept[CodesKept] = [];
        rows.RemoveAll(r => r.GetValueOrDefault("Kind") == kind);
        rows.Add(new Dictionary<string, string> { ["Kind"] = kind, ["Code"] = known });
        if (d.E2kHeading is null) return;
        var inFile = CodeInFile(m.Target, known);
        // The .e2k keeps the code as CODE on the design's preference lines: changed there, or a line added for it.
        var s = m.Passthrough.Find(x => x.Heading == d.E2kHeading);
        if (s is null) { s = new RawSection { Heading = d.E2kHeading, After = E2kSections.IsKnown("LOAD COMBINATIONS") ? "LOAD COMBINATIONS" : "" }; m.Passthrough.Add(s); }
        var at = s.Lines.FindIndex(l => Tokenize(l) is { Count: > 0 } t && t[0] == d.E2kKeyword && t.Contains("CODE"));
        if (at < 0) { s.Lines.Insert(0, Line([d.E2kKeyword!, "CODE", Quote(inFile)])); return; }
        var tokens = Tokenize(s.Lines[at]);
        var i = tokens.IndexOf("CODE");
        if (i + 1 < tokens.Count) tokens[i + 1] = Quote(inFile); else tokens.Add(Quote(inFile));
        s.Lines[at] = "  " + string.Join("  ", tokens);
    }

    /// <summary>A form's items with the values set in the Modeler ("" = the program's default).</summary>
    public static List<(FormField Field, string Value)> Values(StructuralModel m, string table)
    {
        var fields = Fields(m.Target, table);
        var row = m.DefinitionTables?.GetValueOrDefault(table)?.FirstOrDefault() ?? [];
        // What an ETABS or SAFE file holds, where the engineer set nothing.
        var held = ProgramFiles.EdbModel.HeldValues(m, table);
        foreach (var (key, value) in ProgramFiles.EdbSave.HeldOptions(m, table)) held[key] = value;
        return fields.Select(f => (f, row.GetValueOrDefault(f.Key) ?? held.GetValueOrDefault(f.Key) ?? "")).ToList();
    }

    /// <summary>The fields of a design's form that the model's ETABS file holds a value for, and the items without a field.</summary>
    public static IEnumerable<string> HeldFields(StructuralModel m, string table) => ProgramFiles.EdbModel.HeldValues(m, table).Keys;
    public static Dictionary<string, string> HeldLabels(StructuralModel m, string kind) => ProgramFiles.EdbModel.HeldLabels(m, kind);

    public static List<FormField> Fields(string target, string table) =>
        IsForm(table) && Catalog(target).TryGetValue(table, out var fields)
            // SAFE's slab preferences have fewer items than ETABS's: SAFE's own table lists them (no pattern live load factor).
            ? target == ProgramOptions.Safe && table.StartsWith("Concrete Slab Design Preferences - ", StringComparison.OrdinalIgnoreCase) && SafeTables.All.TryGetValue(table, out var own)
                ? fields.Where(f => own.Any(o => o.Key.Equals(f.Key, StringComparison.OrdinalIgnoreCase))).ToList() : fields
            : throw new ArgumentException($"{(target == ProgramOptions.Sap2000 ? "SAP2000" : target == ProgramOptions.Safe ? "SAFE" : "ETABS")} has no form '{table}'.");

    /// <summary>
    /// Sets a form's values: each item by its field or by the name the program shows. A blank value goes back to the
    /// program's default. Checked whole before anything changes.
    /// </summary>
    public static void Set(StructuralModel m, string table, IReadOnlyDictionary<string, string> values)
    {
        var fields = Fields(m.Target, table);
        var full = Catalog(m.Target).Keys.First(k => k.Equals(table, StringComparison.OrdinalIgnoreCase));
        var row = new Dictionary<string, string>(m.DefinitionTables?.GetValueOrDefault(full)?.FirstOrDefault() ?? [], StringComparer.Ordinal);
        foreach (var (name, value) in values)
        {
            var f = fields.Find(x => x.Key.TrimEnd('?').Equals(name.TrimEnd('?'), StringComparison.OrdinalIgnoreCase)) ?? fields.Find(x => x.Label.Equals(name, StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException($"'{full}' has no item '{name}'. Its items: {string.Join(", ", fields.Select(x => x.Label))}.");
            if (value.Contains('"') || value.Contains('\n')) throw new ArgumentException($"The value of {f.Label} cannot hold quotes or line breaks.");
            if (value.Trim().Length == 0) row.Remove(f.Key); else row[f.Key] = value.Trim();
        }
        m.DefinitionTables ??= new(StringComparer.OrdinalIgnoreCase);
        // The form shows the first row; the colour tables have one for each device, and the printers' are kept (2026-12-31).
        var others = m.DefinitionTables.GetValueOrDefault(full)?.Skip(1).ToList() ?? [];
        if (row.Count == 0 && others.Count == 0) m.DefinitionTables.Remove(full);
        else m.DefinitionTables[full] = [row, .. others];
        // An item the model's own preference line has goes on it too, so the text the Engine writes says the same (2026-12-23).
        if (ProgramFiles.EdbModel.HeldWords(m, full, row) is { Kind.Length: > 0 } held) SetPreferenceItems(m, held.Kind, held.Items);
    }

    /// <summary>
    /// The preference items an ETABS design keeps in the .e2k (its preference lines are KEYWORD value pairs, e.g.
    /// STEELPREFERENCE  SRLIMIT 0.95), by keyword, values unquoted. Empty for a design the .e2k has no heading for.
    /// </summary>
    public static Dictionary<string, string> E2kPreferences(StructuralModel m, string kind)
    {
        var o = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var d = Designs(m.Target).FirstOrDefault(x => x.Kind == kind);
        if (d?.E2kHeading is null) return o;
        foreach (var t in (m.Passthrough.Find(x => x.Heading == d.E2kHeading)?.Lines ?? []).Select(Tokenize).Where(t => t.Count > 0 && t[0] == d.E2kKeyword))
            for (var i = 1; i + 1 < t.Count; i += 2) o[t[i]] = Unquote(t[i + 1]);
        if (d.E2kKeyword == ShellWord && o.Count > 0) o["CODE"] = EtabsShellCode;
        return o;
    }

    /// <summary>The preference items ETABS's form has that are in neither its table nor a known .e2k word (kept in the
    /// .cpm by design kind and item until their .e2k word is known).</summary>
    public const string PreferenceExtrasKept = "model|DESIGN PREFERENCE EXTRAS";

    /// <summary>Design menu data kept by object or name until ETABS's own words for it are pictured: Overwrite Frame Design
    /// Procedure (by frame), Lateral Bracing (by frame) and Define General Pier Sections (by section).</summary>
    public static readonly HashSet<string> ObjectKept = ["procedure", "bracing", "pier_sections"];

    public static Dictionary<string, string> PreferenceExtras(StructuralModel m, string kind)
    {
        var kept = (m.Kept?.GetValueOrDefault(PreferenceExtrasKept) ?? []).Where(r => r.GetValueOrDefault("Kind") == kind)
            .ToDictionary(r => r.GetValueOrDefault("Item") ?? "", r => r.GetValueOrDefault("Value") ?? "", StringComparer.OrdinalIgnoreCase);
        // The combinations, groups, procedures and pier sections ETABS's own text holds (Ahmed 2026-12-30). // ETABS itself
        foreach (var (item, value) in DesignChoices.Read(m, kind)) kept[item] = value;
        return kept;
    }

    /// <summary>
    /// Sets preference items of an ETABS design: "e2k:KEYWORD" changes that word on the design's .e2k preference lines
    /// (added on a line of its own when missing; a blank value removes it, the program's default); "kept:Item" keeps
    /// the value in the .cpm. Words are letters, digits and - % _ only.
    /// </summary>
    public static void SetPreferenceItems(StructuralModel m, string kind, IReadOnlyDictionary<string, string> values)
    {
        // ObjectKept kinds keep Design menu data by object or name (kept:<name>); every other kind is a design.
        var d = ObjectKept.Contains(kind) ? null : Design(m.Target, kind);
        foreach (var (key, raw) in values)
        {
            var value = raw.Trim();
            // A pier section's value is its material and the lines of its drawn shape (DesignChoices checks them).
            if (kind != "pier_sections" && (value.Contains('"') || value.Contains('\n'))) throw new ArgumentException($"The value of {key} cannot hold quotes or line breaks.");
            if (key.StartsWith("kept:", StringComparison.Ordinal))
            {
                var item = key[5..];
                // One an earlier version kept in the Engine alone goes as the model takes it.
                var taken = DesignChoices.Set(m, kind, item, value);
                m.Kept ??= new(StringComparer.OrdinalIgnoreCase);
                var rows = m.Kept.TryGetValue(PreferenceExtrasKept, out var have) ? have : m.Kept[PreferenceExtrasKept] = [];
                rows.RemoveAll(r => r.GetValueOrDefault("Kind") == kind && string.Equals(r.GetValueOrDefault("Item"), item, StringComparison.OrdinalIgnoreCase));
                if (value.Length > 0 && !taken) rows.Add(new Dictionary<string, string> { ["Kind"] = kind, ["Item"] = item, ["Value"] = value });
                if (rows.Count == 0) m.Kept.Remove(PreferenceExtrasKept);
                continue;
            }
            if (!key.StartsWith("e2k:", StringComparison.Ordinal)) throw new ArgumentException($"'{key}' is not an e2k: or kept: item.");
            var word = key[4..];
            if (d?.E2kHeading is null) throw new ArgumentException($"{d?.Name ?? kind} has no .e2k preference lines.");
            if (word.Length == 0 || !word.All(c => char.IsLetterOrDigit(c) || c is '-' or '%' or '_')) throw new ArgumentException($"'{word}' is not an .e2k word.");
            var s = m.Passthrough.Find(x => x.Heading == d.E2kHeading);
            if (s is null)
            {
                if (value.Length == 0) continue;
                s = new RawSection { Heading = d.E2kHeading, After = E2kSections.IsKnown("LOAD COMBINATIONS") ? "LOAD COMBINATIONS" : "" };
                m.Passthrough.Add(s);
            }
            var done = false;
            for (var li = 0; li < s.Lines.Count && !done; li++)
            {
                var t = Tokenize(s.Lines[li]);
                if (t.Count == 0 || t[0] != d.E2kKeyword) continue;
                for (var i = 1; i + 1 < t.Count; i += 2)
                {
                    if (!t[i].Equals(word, StringComparison.OrdinalIgnoreCase)) continue;
                    if (value.Length == 0) t.RemoveRange(i, 2); else t[i + 1] = IsQuoted(t[i + 1]) || !TryNumber(value, out _) ? Quote(value) : value;
                    if (t.Count <= 1) s.Lines.RemoveAt(li); else s.Lines[li] = "  " + string.Join("  ", t);
                    done = true;
                    break;
                }
            }
            if (!done && value.Length > 0) s.Lines.Add(Line([d.E2kKeyword!, word, TryNumber(value, out _) ? value : Quote(value)]));
            // An item the text had no line for is kept beside it with the file's value, which would win over the one just set (the PT
            // stresses of a concrete frame code, while User Defined Allowable PT Stresses was No: TS1, 2026-12-31).
            if (value.Length > 0) m.Kept?.GetValueOrDefault(ProgramFiles.EdbModel.PreferencesKept)?.Find(r => r.GetValueOrDefault("Kind") == kind)?.Remove(word);
        }
    }
}
