using System.Globalization;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Design > Steel Frame Design > View/Revise Preferences and Design > Shear Wall Design > View/Revise Pier Overwrites,
/// written from the form's table rows as ETABS 23.2 saved them (defs-J, 2026-12-05):
/// - steel: J01-steel-patllf (00-base, AISC 360-16, the table applied with PatLLF 0.75). The numbers of the table are the
///   named fields of SteelPreferences@15; their values in J01 and J05-resave are the table's and the .e2k's. ETABS gives
///   the record a new GUID. Words (MultiMethod, FrameType, SDC, DesProv and the rest) are refused: no save shows their codes.
/// - pier overwrites: J05-pier-llrf against J05-resave (the run copy, ACI 318-19, C1 at ST-00-GF-TOC LLRF 0.9). Applying the
///   table rewrote all 137 WallOverwrite records the same way: a new GUID as the name, the same fixed values in fields 5 to
///   91, and field 16 the live load reduction factor with its sign turned (-0.9 for C1, -0 for every other). Only LLRF is
///   proven; a table of a code the model does not use is taken and ignored by ETABS (J05's first try with ACI 318-08).
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>The steel preference table's numbers by the record's field names (SteelPreferences@15).</summary>
    public static readonly IReadOnlyDictionary<string, string> SteelPreferenceFields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["ImpFactor"] = "ImportanceFactor", ["Rho"] = "SystemRho", ["Sds"] = "SystemSDS", ["R"] = "SystemR", ["Omega0"] = "Omega0", ["Cd"] = "SystemCd",
        ["PhiBend"] = "PhiB", ["PhiComp"] = "PhiC", ["PhiTY"] = "PhiTY", ["PhiTF"] = "PhiTF", ["PhiShear"] = "PhiV", ["PhiShSWRI"] = "PhiVRolledI",
        ["PhiTors"] = "PhiTorsion", ["Beta"] = "Beta", ["BetaOmega"] = "BetaOmega",
        ["DLRat"] = "DLDeflectionLimit", ["SDLAndLLRat"] = "SLDeflectionLimit", ["LLRat"] = "LLDeflectionLimit", ["TotalRat"] = "TLDeflectionLimit",
        ["TotalCamber"] = "TLMCDeflectionLimit", ["PatLLF"] = "PatternLLF", ["DCLimit"] = "SRLimit", ["MaxIter"] = "MaxIteration",
    };

    public const string SteelPreferenceTable = "Steel Frame Design Preferences - ";
    public const string PierOverwriteTable = "Shear Wall Pier Design Overwrites - ", SpandrelOverwriteTable = "Shear Wall Spandrel Design Overwrites - ";

    /// <summary>The steel preference record's values from a row of the code's table; refused unless the file's code is that code.</summary>
    public void SetSteelPreferenceRow(string code, IReadOnlyDictionary<string, string> row)
    {
        var p = SteelPreference();
        if (p.Field("Code")!.Text != code) throw Refused($"steel preferences of {code} in a model whose steel code is {p.Field("Code")!.Text}");
        foreach (var (key, value) in row)
        {
            if (value.Length == 0) continue;
            if (!SteelPreferenceFields.TryGetValue(key, out var field)) throw Refused($"the steel preference {key} (only numbers are proven, J01)");
            if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) throw Refused($"the steel preference {key} {value}");
            var v = p.Field(field)!;
            if (v.Kind == Kind.Int32) { if (d != Math.Floor(d)) throw Refused($"the steel preference {key} {value}"); v.Number = (long)d; }
            else SetDouble(v, d);
        }
        // Fields 60 and 62 (no table holds them): 00-base has 0.9 and 0.85, and every file ETABS 23.2 saved after applying
        // this table has 0.85 and 0.9 (J01, H15a, H15b, I09; J05-resave and J05-pier-llrf too). Other values are unseen.
        var (f60, f62) = (p.Items![60], p.Items[62]);
        if (f60.Kind != Kind.Double || f62.Kind != Kind.Double || !((f60.Double, f62.Double) is (0.9, 0.85) or (0.85, 0.9)))
            throw Refused($"steel preferences whose fields 60 and 62 are {N(f60.Double)} and {N(f62.Double)} (only 0.9/0.85 and 0.85/0.9 are seen)");
        SetDouble(f60, 0.85);
        SetDouble(f62, 0.9);
        SetText(p.Field("Guid")!, Guid.NewGuid().ToString("D"));
        Changed();
    }

    /// <summary>The wall design code of the file (WallPreferences's Code).</summary>
    public string WallCode() => Model.Section(DesignSection).Items!.FirstOrDefault(v => v.Kind == Kind.Record && v.Class == "WallPreferences")?.Field("Code")?.Text ?? "";

    // Fields 5 to 91 of every WallOverwrite@10 after ETABS 23.2 applied the pier overwrite table (J05-pier-llrf); 16 is -LLRF. 82 is 0 in a file whose table was never applied.
    static readonly (int At, double Value)[] PierOverwriteApplied =
    [
        (5, 0), (6, 0), (7, 0), (8, 0), (9, 0), (10, 0), (11, 0), (12, 0), (13, 0), (14, 0), (18, 0), (19, 0), (20, 0), (21, 0), (22, 0), (25, 0),
        (54, 0), (55, 0), (60, 0), (61, 0), (66, 0), (67, 0), (68, 0), (73, 0), (74, 0), (75, 0), (78, 0), (79, 0), (80, 0), (81, 0),
        (82, 1), (83, 0), (84, 0), (85, 0), (86, -1), (87, 1), (88, 5), (89, 6.5), (91, -1),
    ];
    const int PierOverwriteLlrf = 16, PierOverwriteIsApplied = 82;

    /// <summary>A pier's or spandrel's design overwrites at a story: each item set to a user's value, or back to the program's when
    /// its value is null. A pier table ETABS has not applied yet is rewritten whole first, as ETABS 23.2 does it (J05: every pier
    /// record, at 0 where the user gave nothing); in one it has, only the items given change (WallOverwrites.cs).</summary>
    public void SetWallOverwrites(bool pier, string story, string label, IReadOnlyDictionary<string, string?> values)
    {
        var what = pier ? "pier" : "spandrel";
        var s = Stories().FindIndex(x => x.Field("Name")?.Text == story) + 1;
        var p = (Model.Section(DesignSection).Items![pier ? PierList : SpandrelList].Items ?? []).FindIndex(x => x.Field("Name")?.Text == label) + 1;
        if (s == 0 || p == 0) throw Refused($"a {what} design overwrite of {label} at {story}, which the file has no {what} label or story for");
        var list = pier ? PierOverwrites(Model.Section(DesignSection)) : SpandrelOverwrites(Model.Section(DesignSection));
        var w = list.Find(x => x.Field("StoryNumber")!.Number == s && x.Field(pier ? "PierNumber" : "SpandrelNumber")!.Number == p)
            ?? FirstWallOverwrite(pier, s, p) // EdbEdits.FirstWallOverwrites.cs
            ?? throw Refused($"a {what} design overwrite of {label} at {story}, where the {what} has no wall ETABS has worked it out from"); // ETABS itself
        if (pier) ApplyPierOverwrites(PierOverwrites(Model.Section(DesignSection))); else ApplySpandrelOverwrite(w);
        var type = pier ? Array.Find(EdbModel.WallOverwritesOf(true), x => x.Key == "PierSecType")!.Of(w)! : null;
        // The section type first: whether the bars and Design are the user's hangs on it. A bar given to a pier left to the program
        // makes it the user's Uniform one, as Model-C's are.
        foreach (var (key, value) in values.OrderBy(x => x.Key == "PierSecType" ? 0 : 1))
        {
            var item = Array.Find(EdbModel.WallOverwritesOf(pier), x => x.Key == key) ?? throw Refused($"the {what} design overwrite {key} (no save of ETABS's own shows its place)");
            var v = item.Of(w) ?? throw NoTemplate($"a {what} design overwrite of the shape ETABS 23.2 saved");
            if (item.Type == OverwriteType.PierSection) { SetPierSection(what, label, story, key, w, value); continue; }
            if (item.Type is OverwriteType.Choice or OverwriteType.Bar or OverwriteType.Material || EdbModel.GoesWithPierType(key))
            {
                SetWallPick(what, label, story, item, v, value, type);
                // With its section type gone back, a pier that was to be checked is designed again, as every pier nobody has overwritten: left at 0
                // ETABS kept it at CHECK (EX7, 2026-12-31). // ETABS itself
                if (key == "PierSecType" && value is null && w.Items![EdbModel.PierDesignCheck] is { Number: 0 } check) check.Number = -1;
                continue;
            }
            if (value is null)
            {
                // Yes and No with no user's value: 0, as J05's records after the table was applied; Check Compression Block's is No.
                if (item.Type == OverwriteType.YesNo) v.Number = EdbModel.NoIsOwn(key) ? -1 : 0; else if (item.Type == OverwriteType.Whole) v.Number = (long)item.Own; else SetDouble(v, EdbModel.WallOwn(item));
                NotProvenInEtabs($"{what} {label} at {story}: {key} back to the program's own");
            }
            else if (item.Type == OverwriteType.YesNo)
            {
                v.Number = value switch { "Yes" => -2, "No" => -1, _ => throw Refused($"the {what} design overwrite {key} {value}") };
                if (!item.Proven) NoSaveShows($"the {what} design overwrite {key}");
                else if (value == "No" && key is not ("CheckCompBlock" or "ProtectedZone" or "NonPlanar" or "NeglectConcTensStiff")) NotProvenInEtabs($"{what} {label} at {story}: {key} No");
            }
            else if (item.Type == OverwriteType.Whole)
            {
                if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n < 1 || key == "PNAStep" && n is < 5 or > 90 && key == "PNAStep") throw Refused($"the {what} design overwrite {key} {value}");
                v.Number = -n;
                if (!item.Proven) NoSaveShows($"the {what} design overwrite {key}");
            }
            else
            {
                if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) || d < 0 || key == "LLRF" && d > 1 || key == "PTMax" && d > 0.08) throw Refused($"the {what} design overwrite {key} {value}");
                SetDouble(v, -d);
                if (!item.Proven) NoSaveShows($"the {what} design overwrite {key}");
            }
        }
        if (type is { Number: -1 } && EdbModel.PierSectionsOf(w) is var (bottom, top) && (bottom >= 0 || top >= 0))
            throw Refused($"{what} {label} at {story} as a {EdbModel.GeneralPier} without its bottom and top pier sections");
        // The two sections are a general pier's alone: 0 in OV01, once ETABS had another section type for the pier.
        if (type is not null && Math.Abs(type.Number) != 1 && EdbModel.PierSectionsOf(w) is not (0, 0)) SetDouble(w.Items![EdbModel.PierSectionPair], 0);
        Changed();
    }

    /// <summary>A general pier's bottom or top pier section, by its place in the pier sections with the sign turned (OV00, 2026-12-24).</summary>
    void SetPierSection(string what, string label, string story, string key, Value w, string? value)
    {
        var (bottom, top) = EdbModel.PierSectionsOf(w);
        var at = value is null ? 0 : (Model.Section(PropertiesSection).Field("PierSections")?.Items ?? []).FindIndex(x => x.Field("Name")?.Text == value) + 1;
        if (value is not null && at == 0) throw Refused($"the {what} design overwrite {key} {value}, a pier section the file has not");
        if (value is not null && Array.Find(EdbModel.WallOverwritesOf(true), x => x.Key == "PierSecType")!.Of(w) is not { Number: -1 })
            throw Refused($"the {what} design overwrite {key} {value} of {label} at {story}, which is not a {EdbModel.GeneralPier}");
        if (key == "PierSecBot") bottom = -at; else top = -at;
        SetDouble(w.Items![EdbModel.PierSectionPair], BitConverter.Int64BitsToDouble((long)top << 32 | (uint)bottom));
    }

    /// <summary>An overwrite picked from a list (a ductility grade, a pier's section type, a bar size, Design or Check), or one that goes
    /// with a pier's section type: its place in the list with the sign turned, as every user's value (Model-C).</summary>
    void SetWallPick(string what, string label, string story, DesignOverwrite item, Value v, string? value, Value? type)
    {
        var key = item.Key;
        var grades = EdbModel.GradesOf(Model.Section(DesignSection).All("WallPreferences").FirstOrDefault()?.Field("Code")?.Text ?? "", item);
        if (key == "SDGrade")
        {
            // Under ACI 318-19 ETABS's own table took Grade I and gave Program Determined back (OW03, OW04).
            var code = Model.Section(DesignSection).All("WallPreferences").FirstOrDefault()?.Field("Code")?.Text ?? "";
            if (value is not null && grades == item.List && !code.Contains("Chinese", StringComparison.OrdinalIgnoreCase)) throw Refused($"the {what} design overwrite {key} {value} under {code}, where ETABS leaves it Program Determined"); // ETABS itself
        }
        if (value is null)
        {
            if (key == "PierSecType") v.Number = 3;
            else if (key == "DesignCheck") v.Number = type!.Number < 0 ? 0 : -1;
            else if (key is "SDGrade" or "SeisDesignGrade" or "Material") v.Number = 0;
            // Every pier has bars, a spacing and a cover: with the section type gone back to the program they are its own again.
            else if (type!.Number < 0) throw Refused($"{what} {label} at {story} without {key}, which every pier with a section type of its own has");
            NotProvenInEtabs($"{what} {label} at {story}: {key} back to the program's own");
            return;
        }
        if (item.Type == OverwriteType.Number)
        {
            if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) || d < 0) throw Refused($"the {what} design overwrite {key} {value}");
            SetDouble(v, -d);
        }
        else
        {
            var list = item.Type is OverwriteType.Bar or OverwriteType.Material ? (Model.Section(PropertiesSection).Field(item.Type == OverwriteType.Bar ? "Rebars" : "Materials")?.Items ?? []).Select(b => b.Field("Name")?.Text ?? "").ToList() : grades.ToList();
            var at = list.IndexOf(value) + 1;
            if (at == 0) throw Refused($"the {what} design overwrite {key} {value}, which is not in the list");
            // Check is 0: ETABS's own table put it there, and its .e2k says CHECK for it, DESIGN for -1 and -2 alike (SV-pier-check, 2026-12-31).
            v.Number = key == "DesignCheck" && value == "Check" ? 0 : -at;
            if (!item.Proven && grades == item.List) NoSaveShows($"the {what} design overwrite {key} {value}");
        }
        if (type is { Number: > 0 } && EdbModel.GoesWithPierType(key)) type.Number = -type.Number;
    }

    /// <summary>Every pier overwrite record as ETABS leaves it after its table is applied, unless all of them are already.</summary>
    static void ApplyPierOverwrites(List<Value> list)
    {
        if (list.Any(w => w.Format != 10 || w.Items!.Count < 92 || PierOverwriteApplied.Any(x => w.Items[x.At].Kind is not (Kind.Double or Kind.Int32)))) throw NoTemplate("pier design overwrites of format 10");
        foreach (var w in list.Where(w => w.Items![PierOverwriteIsApplied] is var applied && (applied.Kind == Kind.Int32 ? applied.Number : applied.Double) is not (1 or < 0))) // the user's own factor of a dual system is there too
        {
            SetText(w.Field("Name")!, Guid.NewGuid().ToString("D"));
            // A user's value in a file whose table was never applied stays (Model-C), and so does what a general section's pier has at 91 (OW03).
            foreach (var (at, value) in PierOverwriteApplied.Where(x => !(x.At == 91 && Math.Abs(w.Items![24].Number) == 1) && !EdbModel.IsUsersPierValue(w, x.At)))
                if (w.Items![at].Kind == Kind.Int32) w.Items[at].Number = (long)value; else SetDouble(w.Items[at], value);
            // The lists of a section the program worked out, its bars and its spacing go with it for a general pier (OW42 before, OW36 after).
            if (Math.Abs(w.Items![24].Number) == 1)
            {
                foreach (var k in new[] { 28, 29, 30, 69, 70, 71, 72 }) if (w.Items[k].Kind == Kind.Int32) w.Items[k].Number = Math.Min(w.Items[k].Number, 0); else if (w.Items[k].Double > 0) SetDouble(w.Items[k], 0);
                foreach (var v in w.Items.GetRange(31, 23).SelectMany(v => v.Kind == Kind.Group ? v.Items! : [v]).Where(v => v.Kind == Kind.List)) v.Items = null;
            }
            // The program's own Design, bars, spacing and cover go too (one pier before its table was applied and after: edits3/127 and 205).
            else foreach (var k in new[] { 15, 69, 70, 71, 72 }) if (w.Items[k].Kind == Kind.Int32) w.Items[k].Number = Math.Min(w.Items[k].Number, 0); else if (w.Items[k].Double > 0) SetDouble(w.Items[k], 0);
            if (w.Items![PierOverwriteLlrf].Double >= 0) SetDouble(w.Items[PierOverwriteLlrf], -0.0);
        }
    }

    /// <summary>A spandrel overwrite record of the program's own values (E1: no name, its lengths worked out) as ETABS leaves it
    /// after its table is applied (OW04, OW11 and OW18): a GUID, and 0 for each item until the user's value is put in.</summary>
    static void ApplySpandrelOverwrite(Value w)
    {
        if (w.Format != 4 || w.Items is not { Count: > 30 } f || w.Field("LLRF") is not { } llrf || w.Field("IgnorePu") is null) throw NoTemplate("spandrel design overwrites of format 4");
        if (Guid.TryParse(w.Field("Name")!.Text, out _)) return;
        var user = EdbModel.WallOverwritesOf(false).Select(x => x.Of(w)!).Any(v => v.Kind == Kind.Int32 ? v.Number < 0 : v.Double < 0);
        if (user) return;
        SetText(w.Field("Name")!, Guid.NewGuid().ToString("D"));
        for (var k = f.FindIndex(x => ReferenceEquals(x, w.Field("Colour"))) + 1; k < f.Count; k++)
            if (f[k].Kind == Kind.Int32) f[k].Number = 0; else if (f[k].Kind == Kind.Double) SetDouble(f[k], 0);
        var tail = SpandrelTail();
        f.RemoveRange(f.Count - tail.Count, tail.Count);
        f.AddRange(tail);
    }

    /// <summary>The end of a spandrel overwrite record once its table is applied, the same in OW04, OW11 and OW18.</summary>
    static List<Value> SpandrelTail()
    {
        static Value D(double d, string? name = null) { var v = new Value { Kind = Kind.Double, Name = name, Bytes = new byte[8] }; SetDouble(v, d); return v; }
        static Value I(int n, string? name = null) => new() { Kind = Kind.Int32, Name = name, Number = n };
        return [D(0), D(1, "DualSystemSMF"), D(0, "SMF"), I(0, "EnergyDisMem"), I(2), D(1), D(0.5), D(0.5)];
    }

    internal static List<Value> SpandrelOverwrites(Value section8) => section8.All("SpandrelOverwrite").Where(w => w.Format == 4).ToList();

    /// <summary>The concrete wall's pier overwrites: the WallOverwrite records of section 8's 2001 group (item 12; the
    /// masonry and steel walls' come after it, in the 2301 group).</summary>
    internal static List<Value> PierOverwrites(Value section8)
    {
        var o = new List<Value>();
        void Walk(Value v) { foreach (var x in v.Items ?? []) if (x.Kind == Kind.Record) { if (x.Class == "WallOverwrite") o.Add(x); } else Walk(x); }
        if (section8.Items is { Count: > 12 } d) Walk(d[12]);
        return o;
    }
}
