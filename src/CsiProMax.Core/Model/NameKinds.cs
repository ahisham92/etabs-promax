namespace CsiProMax.Model;

/// <summary>The kinds of definition the clean-up and the renaming of many at once know by name (Ahmed 2026-12-30).</summary>
[Flags]
public enum NameKind
{
    None = 0, Material = 1, Frame = 2, Shell = 4, Tendon = 8, Cable = 16, Solid = 32, Pattern = 64, Case = 128, Combo = 256, Group = 512,
    Pier = 1024, Spandrel = 2048, Diaphragm = 4096, PointSpring = 8192, LineSpring = 16384, AreaSpring = 32768, Function = 65536,
}

/// <summary>
/// What kind of thing a place of the model names (<see cref="NamePlaces"/>): a beam's Section names a frame section, MATERIAL a
/// material, LoadPat a load pattern. Two definitions of other kinds may have one name (a column section and a wall section both
/// COL, on a real model), so the name alone does not say it. A place nobody here knows is answered with null: the clean-up then
/// keeps the definition, and a rename says it.
/// </summary>
public static class NameKinds
{
    const NameKind Section = NameKind.Frame | NameKind.Shell, Loads = NameKind.Case | NameKind.Combo;

    /// <summary>The kinds, by the word the commands use for them.</summary>
    public static readonly IReadOnlyDictionary<string, (NameKind Kind, string One, string Many)> Words = new Dictionary<string, (NameKind, string, string)>(StringComparer.OrdinalIgnoreCase)
    {
        ["material"] = (NameKind.Material, "material", "materials"),
        ["frame_section"] = (NameKind.Frame, "frame section", "frame sections"),
        ["shell_section"] = (NameKind.Shell, "slab, deck or wall section", "slab, deck and wall sections"),
        ["tendon_section"] = (NameKind.Tendon, "tendon section", "tendon sections"),
        ["cable_section"] = (NameKind.Cable, "cable section", "cable sections"),
        ["solid_property"] = (NameKind.Solid, "solid property", "solid properties"),
        ["load_pattern"] = (NameKind.Pattern, "load pattern", "load patterns"),
        ["load_case"] = (NameKind.Case, "load case", "load cases"),
        ["combination"] = (NameKind.Combo, "load combination", "load combinations"),
        ["group"] = (NameKind.Group, "group", "groups"),
        ["pier"] = (NameKind.Pier, "pier label", "pier labels"),
        ["spandrel"] = (NameKind.Spandrel, "spandrel label", "spandrel labels"),
        ["diaphragm"] = (NameKind.Diaphragm, "diaphragm", "diaphragms"),
        ["point_spring"] = (NameKind.PointSpring, "point spring", "point springs"),
        ["line_spring"] = (NameKind.LineSpring, "line spring", "line springs"),
        ["area_spring"] = (NameKind.AreaSpring, "area spring", "area springs"),
        ["function"] = (NameKind.Function, "function", "functions"),
    };

    /// <summary>The kinds a program has and whose names its own file takes: SAP2000 has no piers, diaphragm names or named springs, SAFE no
    /// piers, diaphragms or functions of its own (ToolPrograms), and cable sections and solid properties are SAP2000's.
    /// SAP2000's functions are renamed one at a time in their own form: its text has the first ones twice, and many at once lost them.</summary>
    public static NameKind For(string target) => target switch
    {
        ProgramOptions.Sap2000 => NameKind.Material | NameKind.Frame | NameKind.Shell | NameKind.Tendon | NameKind.Cable | NameKind.Solid | NameKind.Pattern | NameKind.Case | NameKind.Combo | NameKind.Group,
        ProgramOptions.Safe => NameKind.Material | NameKind.Frame | NameKind.Shell | NameKind.Tendon | NameKind.Pattern | NameKind.Case | NameKind.Combo | NameKind.Group | NameKind.PointSpring | NameKind.LineSpring | NameKind.AreaSpring,
        _ => NameKind.Material | NameKind.Frame | NameKind.Shell | NameKind.Tendon | NameKind.Pattern | NameKind.Case | NameKind.Combo | NameKind.Group | NameKind.Pier | NameKind.Spandrel | NameKind.Diaphragm | NameKind.PointSpring
            | NameKind.LineSpring | NameKind.AreaSpring | NameKind.Function,
    };

    public static string WordOf(NameKind kind) => Words.First(w => w.Value.Kind == kind).Key;

    /// <summary>The names the model has of a kind, in its own order.</summary>
    public static List<string> Names(StructuralModel m, NameKind kind)
    {
        List<string> Lines(string heading, string word) => m.Passthrough.Where(r => r.Heading == heading).SelectMany(r => r.Lines).Select(E2k.E2kText.Tokenize)
            .Where(t => t.Count > 1 && t[0] == word).Select(t => E2k.E2kText.Unquote(t[1])).Distinct(StringComparer.Ordinal).ToList();
        return kind switch
        {
            NameKind.Material => m.Materials.Select(x => x.Name).ToList(),
            NameKind.Frame => m.FrameSections.Select(x => x.Name).ToList(),
            NameKind.Shell => m.ShellSections.Select(x => x.Name).ToList(),
            NameKind.Tendon => SlabDefs.TendonSectionList(m).Select(x => x.Name).ToList(),
            NameKind.Cable => m.Target == ProgramOptions.Sap2000 ? SapOtherObjects.Properties(m, "cable") : [],
            NameKind.Solid => m.Target == ProgramOptions.Sap2000 ? SapOtherObjects.Properties(m, "solid") : [],
            NameKind.Pattern => m.LoadPatterns.Select(x => x.Name).ToList(),
            NameKind.Case => m.LoadCases.Select(x => x.Name).ToList(),
            NameKind.Combo => m.Combos.Select(x => x.Name).ToList(),
            NameKind.Group => Lines("GROUPS", "GROUP"),
            NameKind.Pier => Lines("PIER/SPANDREL NAMES", "PIERNAME"),
            NameKind.Spandrel => Lines("PIER/SPANDREL NAMES", "SPANDRELNAME"),
            NameKind.Diaphragm => m.Diaphragms.Select(x => x.Name).ToList(),
            NameKind.PointSpring => PropertyDefs.Springs(m).Where(x => x.Kind == "point").Select(x => x.Name).ToList(),
            NameKind.LineSpring => PropertyDefs.Springs(m).Where(x => x.Kind == "line").Select(x => x.Name).ToList(),
            NameKind.AreaSpring => PropertyDefs.Springs(m).Where(x => x.Kind == "area").Select(x => x.Name).ToList(),
            NameKind.Function => AnalysisDefs.ListFunctions(m).Select(x => x.Name).Distinct(StringComparer.Ordinal).ToList(),
            _ => [],
        };
    }

    static bool Starts(string s, params string[] with) => Array.Exists(with, w => s.StartsWith(w, StringComparison.OrdinalIgnoreCase));
    static bool Has(string s, params string[] parts) => Array.Exists(parts, w => s.Contains(w, StringComparison.OrdinalIgnoreCase));

    /// <summary>What a place names: one kind, or more than one where the program's own word does not tell them apart (a load case or a
    /// combination); None for a word that is no definition's name (a type, a label, a note); null when it is not known.</summary>
    public static NameKind? At(NamePlaces.Place p)
    {
        if (p.Row is not null) return Row(p);
        if (p.At == 0) return Property(p);
        var line = p.Of;
        var type = line.IndexOf('.') is > 0 and var dot ? line[..dot] : "";
        if (type.Length > 0) return p.At < 0 ? NameKind.None : Word(p.Word, type, p); // a word with no quotes is a keyword or a joint
        return Raw(p);
    }

    /// <summary>True when a place is the definition itself: its name, the first word of its own lines, the key of its own rows.</summary>
    public static bool Own(NamePlaces.Place p, NameKind kind)
    {
        if (p.Row is { } row)
            return kind switch
            {
                NameKind.Material => p.Word is "Material" or "Name" && Starts(p.Of, "Material Prop"),
                NameKind.Frame => p.Word is "SectionName" or "Name" && Starts(p.Of, "Frame Section", "Section Designer", "SD Section", "Slender Concrete") && !Has(p.Of, "Assignment"),
                NameKind.Shell => p.Word is "Section" or "Name" && Starts(p.Of, "Area Section Prop", "Slab Prop", "Wall Prop", "Deck Prop", "Shell Prop"),
                NameKind.Tendon => p.Word is "TendonSect" or "Name" && Starts(p.Of, "Tendon Section Def", "Tendon Section Prop", "Tendon Prop"),
                NameKind.Cable => p.Word == "CableSect" && Starts(p.Of, "Cable Section Def"),
                NameKind.Solid => p.Word == "SolidProp" && Starts(p.Of, "Solid Property Def"),
                _ => false,
            };
        if (p.At == 0) return p.Word == "Name";
        return p.At == 1 && kind switch
        {
            NameKind.Frame => p.Of is "CONCRETESECTION" or "SDSECTION" or "AUTOSECTION" or "NONPRISMATICSECTION" or "FRAMESECTION",
            NameKind.Shell => p.Of is "SHELLPROP",
            NameKind.Tendon => p.Of is "TENDONSECTION",
            NameKind.Material => p.Of is "MATERIAL",
            _ => false,
        };
    }

    /// <summary>The section a place belongs to, when it is part of a section's definition: a material used only by a section nothing uses
    /// becomes free with it.</summary>
    public static (NameKind Kind, string Name)? User(NamePlaces.Place p)
    {
        if (p.Row is { } r)
        {
            string V(params string[] keys) => keys.Select(k => r.GetValueOrDefault(k)).FirstOrDefault(v => v is { Length: > 0 }) ?? "";
            if (Has(p.Of, "Assign", "Overwrite")) return null;
            if (Starts(p.Of, "Frame Section", "Section Designer", "SD Section")) return V("SectionName", "Name", "Section") is { Length: > 0 } f ? (NameKind.Frame, f) : null;
            if (p.Of == "Auto Select") return (NameKind.Frame, V("SectionName", "Name") is { Length: > 0 } a ? a : p.Owner);
            if (Starts(p.Of, "Area Section Prop", "Slab Prop", "Wall Prop", "Deck Prop", "Shell Prop")) return V("Section", "Name") is { Length: > 0 } s ? (NameKind.Shell, s) : null;
            if (Starts(p.Of, "Tendon Section Def", "Tendon Section Prop", "Tendon Prop")) return V("TendonSect", "Name") is { Length: > 0 } t ? (NameKind.Tendon, t) : null;
            if (Starts(p.Of, "Cable Section Def")) return V("CableSect") is { Length: > 0 } c ? (NameKind.Cable, c) : null;
            if (Starts(p.Of, "Solid Property Def")) return V("SolidProp") is { Length: > 0 } o ? (NameKind.Solid, o) : null;
            return null;
        }
        return p.Of switch
        {
            "FrameSection" or "FrameSection.Lines" => (NameKind.Frame, p.Owner),
            "ShellSection" or "ShellSection.Lines" => (NameKind.Shell, p.Owner),
            "CONCRETESECTION" or "SDSECTION" or "AUTOSECTION" or "NONPRISMATICSECTION" or "FRAMESECTION" => (NameKind.Frame, p.Owner),
            "SHELLPROP" => (NameKind.Shell, p.Owner),
            "TENDONSECTION" => (NameKind.Tendon, p.Owner),
            _ => null,
        };
    }

    static NameKind? Property(NamePlaces.Place p) => (p.Of, p.Word) switch
    {
        ("Material", "Name") => NameKind.Material,
        ("FrameSection", "Name") => NameKind.Frame,
        ("ShellSection", "Name") => NameKind.Shell,
        ("LoadPattern", "Name") => NameKind.Pattern,
        ("LoadCase", "Name") => NameKind.Case,
        ("LoadCombo", "Name") => NameKind.Combo,
        ("Diaphragm", "Name") => NameKind.Diaphragm,
        ("LineAssign" or "SecondFrame", "Section") => NameKind.Frame,
        ("AreaAssign", "Section") => NameKind.Shell,
        (_, "Diaphragm") => NameKind.Diaphragm,
        (_, "Name" or "Label" or "Story" or "Point" or "PointI" or "PointJ" or "Object" or "Type" or "Notes" or "Restraint" or "System" or "UniqueName" or "Direction" or "Title" or "Target" or "ProgramVersion" or "GridSystem") => NameKind.None,
        _ => null,
    };

    static bool IsMaterial(string word) => word is "REBARMAT" or "MATOVERWRITE" || word.EndsWith("MATERIAL", StringComparison.Ordinal) || word.EndsWith("MATERIALCOMP", StringComparison.Ordinal);

    // The word before a name in a line of the program's text says what it names, whatever the line.
    static NameKind? Word(string word, string of, NamePlaces.Place p)
    {
        if (IsMaterial(word)) return NameKind.Material;
        switch (word)
        {
            case "STARTSEC" or "ENDSEC" or "TOPSECTION" or "BOTTOMSECTION" or "EMBEDDEDSECTION" or "ISECTION" or "FSECTION": return NameKind.Frame;
            case "AUTOSELECTWALLSECTION" or "AUTOSELECTWALLSTARTPROP" or "DROPPANEL": return NameKind.Shell;
            case "LC": return NameKind.Pattern;
            case "LOADPAT" or "TRANSFERLOADPAT" or "FINALLOADPAT" or "NOTIONALLOAD" or "BASELOADPAT": return NameKind.Pattern;
            case "LOADCASE" or "INITCOND" or "MODALCASE" or "USERMODALCASE" or "HYPERSTATICCASE" or "NONLINCASE": return of == "LoadCombo" ? Loads : NameKind.Case;
            case "LOADCOMBO" or "COMBO": return Loads;
            case "FUNC" or "STEADYSTATEFUNC": return NameKind.Function;
            case "GROUP" or "EXCLUDEDGROUP": return NameKind.Group;
            case "PIER": return NameKind.Pier;
            case "SPANDREL": return NameKind.Spandrel;
            case "DIAPHRAGM" or "DIAPH": return NameKind.Diaphragm;
            case "SPRINGPROP": return of.StartsWith("Point", StringComparison.Ordinal) ? NameKind.PointSpring : of.StartsWith("Area", StringComparison.Ordinal) ? NameKind.AreaSpring : NameKind.LineSpring;
            case "LOADNAME": return Neighbour(p, "LOADTYPE") is { } lt ? lt.Contains("Pattern", StringComparison.OrdinalIgnoreCase) || lt.Equals("Load", StringComparison.OrdinalIgnoreCase) || lt == "FORCE" ? NameKind.Pattern : lt.Contains("Case", StringComparison.OrdinalIgnoreCase) ? NameKind.Case : NameKind.None : null;
            case "OBJECTNAME": return Neighbour(p, "OBJECTTYPE") is { } kind ? kind.Equals("Group", StringComparison.OrdinalIgnoreCase) ? NameKind.Group : NameKind.None : null;
            case "TYPE" or "SHAPE" or "GRADE" or "STORY" or "LINE" or "AREA" or "POINT" or "LINK" or "NOTES" or "COLOR" or "FILE" or "LABEL" or "DESIGNTYPE" or "GUID" or "PROPTYPE" or "SLABTYPE" or "MODELINGTYPE" or "DECKTYPE"
                or "FUNCTYPE" or "HISTTYPE" or "SPECTYPE" or "LOADTYPE" or "OBJECTTYPE" or "OPERATION" or "STAGE" or "OUTPUTNAME" or "COORDSYS" or "UNIFLOADSET" or "HINGEPROP" or "LAYER" or "BARSIZE" or "SECTIONFILE" or "SECTINFILE" or "NAME"
                or "MODALCOMBO" or "DIRCOMBO" or "MODECOMBO" or "TIMEVAL" or "DIR" or "ANGLE" or "DAMPING" or "USERNAME" or "RESPONSEPOINT" or "PATTERN" or "COMBOTYPE": return NameKind.None;
        }
        // A list of names after one word (AUTOSELECTWALLSECTION "W1" "W2"): the word is further back.
        return null;
    }

    static string? Neighbour(NamePlaces.Place p, string key)
    {
        if (p.Line is not { } t) return null;
        var at = t.IndexOf(key);
        return at >= 0 && at + 1 < t.Count ? E2k.E2kText.Unquote(t[at + 1]) : null;
    }

    static NameKind? Raw(NamePlaces.Place p)
    {
        if (p.At == 1)
            switch (p.Of)
            {
                case "CONCRETESECTION" or "SDSECTION" or "AUTOSECTION" or "NONPRISMATICSECTION" or "FRAMESECTION": return NameKind.Frame;
                case "SHELLPROP": return NameKind.Shell;
                case "TENDONSECTION": return NameKind.Tendon;
                case "SEISMIC" or "WIND" or "WINDEXPOSURE" or "LOADPATTERN" or "WAVE": return NameKind.Pattern;
                case "LOADCASE": return NameKind.Case;
                case "COMBO": return NameKind.Combo;
                case "GROUP": return NameKind.Group;
                case "PIERNAME": return NameKind.Pier;
                case "SPANDRELNAME": return NameKind.Spandrel;
                case "FUNCTION": return NameKind.Function;
                case "POINTSPRING" or "POINTSPRINGPROP": return NameKind.PointSpring;
                case "LINESPRING" or "LINESPRINGPROP": return NameKind.LineSpring;
                case "AREASPRING" or "AREASPRINGPROP": return NameKind.AreaSpring;
                case "DIAPHRAGM": return NameKind.Diaphragm;
                // Lines of things with names of their own: load sets, cuts, mass sources, links, tendons, strips.
                case "SHELLUNIFORMLOADSET" or "SECTIONCUT" or "MASSSOURCE" or "MASSSOURCELOAD" or "LINKPROP" or "TENDON" or "TENDONASSIGN" or "TENDONLOAD" or "TENDONPROFILE" or "SLABSTRIP" or "SLABSTRIPDESIGNOVERWRITES" or "STRIP" or "HINGEPROP"
                    or "REBAR" or "REBARDEFINITION" or "PANELZONE" or "DBTABLESET" or "DBTABLESETLOADPATTERN" or "DBTABLESETLOADCASE" or "DBTABLESETCOMBO" or "PERFORMANCECHECK" or "STORY" or "LINELOAD" or "AREALOAD" or "POINTLOAD" or "TABLE": return NameKind.None;
            }
        if (p.At == 2)
            switch (p.Of)
            {
                case "MASSSOURCELOAD" or "DBTABLESETLOADPATTERN": return NameKind.Pattern;
                case "DBTABLESETLOADCASE": return NameKind.Case;
                case "DBTABLESETCOMBO": return NameKind.Combo;
            }
        // AUTOSECTION "list" "W14X22" "W14X26" ...: every word after the list's own name is a section.
        if (p.Of == "AUTOSECTION") return NameKind.Frame;
        if (p.Of == "PDELTA" && p.Word == "LOAD") return NameKind.Pattern;
        if (p.Of is "SEISMIC" or "WIND" && p.At == 6 && Neighbour(p, "USERLOAD") is not null) return NameKind.Diaphragm; // USERLOAD SET 1 "story" "diaphragm"
        if (p.Of is "SHELLPROP" && p.Line is { } t && t.IndexOf("AUTOSELECTWALLSECTION") is > 0 and var from && p.At > from) return NameKind.Shell;
        if (p.Of == "TENDONASSIGN" && p.Word == "PROPERTY") return NameKind.Tendon;
        if (p.Of is "GROUP" or "TENDON" or "STORY" or "SLABSTRIP" or "STRIP" or "SECTIONCUT" && p.Word != "GROUP" && Word(p.Word, "", p) is null) return NameKind.None;
        return Word(p.Word, "", p);
    }

    static NameKind? Row(NamePlaces.Place p)
    {
        var (table, f, r) = (p.Of, p.Word, p.Row!);
        string V(string key) => r.GetValueOrDefault(key) ?? "";
        if (f.EndsWith("Material", StringComparison.OrdinalIgnoreCase) || f.EndsWith("Mat", StringComparison.Ordinal) && f is not ("UseBSectMat" or "TimeDepMat") || Starts(f, "RebarMat") || f is "MatProp" or "MaterialSlb" or "MaterialDck" or "BPMaterial" or "TPMaterial" or "Pedestal Material") return NameKind.Material;
        if (f == "Value") return V("Item").EndsWith("Material", StringComparison.OrdinalIgnoreCase) ? NameKind.Material : V("Item").Length > 0 ? NameKind.None : null;
        switch (f)
        {
            case "SectionName" or "AnalSect" or "DesignSect" or "StartSect" or "EndSect" or "IncludedSec" or "ISection" or "TopRootISection" or "BottomRootISection" or "BottomTeeSection" or "EmbedISect" or "AutoSelect" or "GirderSect" or "BeamSect" or "BraceSect": return NameKind.Frame;
            case "Column Drop Panel Slab Property" or "ColumnDropPanelSlabProperty" or "StartProp" or "IncludedProp" or "SectProp": return NameKind.Shell;
            case "Section": return Starts(table, "Area", "Slab", "Wall", "Deck", "Shell") ? NameKind.Shell : Starts(table, "Frame", "Section Designer", "SD ", "Concrete", "Steel", "Column", "Beam", "Overwrites") ? NameKind.Frame : Section;
            case "TendonSect" or "TendonProp": return NameKind.Tendon;
            case "CableSect": return NameKind.Cable;
            case "SolidProp": return NameKind.Solid;
            case "LoadPat" or "LoadPattern" or "BasePattern" or "NotBasePat" or "RefLoadPat" or "TranLoadPat" or "FinLoadPat" or "LoadPatPos" or "LoadPatNeg": return NameKind.Pattern;
            case "LoadName" or "ItemName":
                var kind = f == "LoadName" ? V("LoadType") : V("ItemType");
                return kind.Contains("Case", StringComparison.OrdinalIgnoreCase) ? NameKind.Case : kind.StartsWith("Load", StringComparison.OrdinalIgnoreCase) ? NameKind.Pattern
                    : kind.Contains("Frame", StringComparison.OrdinalIgnoreCase) ? NameKind.Frame : kind.Contains("Shell", StringComparison.OrdinalIgnoreCase) || kind.Contains("Area", StringComparison.OrdinalIgnoreCase) ? NameKind.Shell
                    : kind.Contains("Accel", StringComparison.OrdinalIgnoreCase) ? NameKind.None : kind.Length == 0 && f == "LoadName" ? NameKind.Pattern : null;
            case "Case" or "NonlinCase" or "InitialCond" or "ModalCase" or "BaseCase" or "LoadCase" or "StaticCase" or "TargetCase" or "GravCase" or "StiffCase" or "SpecCase" or "ForceCase" or "DisplCase": return NameKind.Case;
            case "CaseName" or "LCName" or "RunCase" or "PCase" or "VCase" or "PandVCase" or "PAndVCase" or "PVCase" or "PCaseGrav" or "PCaseGravLt" or "OutputCase": return Loads;
            case "ComboName" or "Combo" or "LoadCombo": return NameKind.Combo;
            case "Function" or "RSFunc" or "PlotFunc" or "LoadFunc": return NameKind.Function;
            case "Group" or "GroupName" or "LoadGroup" or "SeisGroup" or "MeshGroup" or "AddGroup" or "FndGroup": return NameKind.Group;
            case "Pier" or "PierName" or "PierLabel": return NameKind.Pier;
            case "Spandrel" or "SpandName" or "SpandLabel" or "SpandrelLabel": return NameKind.Spandrel;
            case "Diaphragm" or "OverDiaph" or "Diaph": return NameKind.Diaphragm;
            case "ObjectName" or "ObjName": return V(f == "ObjectName" ? "ObjectType" : "ObjType").Equals("Group", StringComparison.OrdinalIgnoreCase) ? NameKind.Group : NameKind.None;
            case "SpringProp": return Starts(table, "Joint", "Point") ? NameKind.PointSpring : Starts(table, "Area", "Shell") ? NameKind.AreaSpring : NameKind.LineSpring;
            case "Name":
                return Starts(table, "Material Prop") ? NameKind.Material : Starts(table, "Frame Section", "Section Designer") || table.Contains("Frame Section Prop", StringComparison.OrdinalIgnoreCase) ? NameKind.Frame
                    : Has(table, "Slab Prop", "Wall Prop", "Deck Prop", "Area Section Prop") ? NameKind.Shell : Has(table, "Tendon Section", "Tendon Prop") ? NameKind.Tendon
                    : Starts(table, "Load Pattern Def") ? NameKind.Pattern : Has(table, "Load Case", "Modal Case", "Hyperstatic") ? NameKind.Case : Has(table, "Load Combination", "Combination Def") ? NameKind.Combo
                    : Starts(table, "Group") ? NameKind.Group : Starts(table, "Pier") ? NameKind.Pier : Starts(table, "Spandrel") ? NameKind.Spandrel : Starts(table, "Diaphragm") ? NameKind.Diaphragm
                    : Has(table, "Point Spring") ? NameKind.PointSpring : Has(table, "Line Spring") ? NameKind.LineSpring : Has(table, "Area Spring") ? NameKind.AreaSpring
                    : Has(table, "Function") ? NameKind.Function : NameKind.None;
        }
        // A type, a note, a label, a choice: not the name of a definition.
        if (f.EndsWith("Type", StringComparison.OrdinalIgnoreCase) || Starts(f, "Notes", "Color", "Label", "Unique", "GUID", "File", "SectInFile", "Shape", "Story", "Grade", "Joint", "Frame", "Area", "Element", "Text", "Item", "CoordSys", "Region", "Standard", "SymType", "Description")) return NameKind.None;
        return null;
    }
}
