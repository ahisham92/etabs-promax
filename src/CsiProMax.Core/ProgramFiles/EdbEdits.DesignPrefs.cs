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
    public const string PierOverwriteTable = "Shear Wall Pier Design Overwrites - ";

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

    // Fields 5 to 91 of every WallOverwrite@10 after ETABS 23.2 applied the pier overwrite table (J05-pier-llrf); 16 is -LLRF.
    static readonly (int At, double Value)[] PierOverwriteApplied =
    [
        (5, 0), (6, 0), (7, 0), (8, 0), (9, 0), (10, 0), (11, 0), (12, 0), (13, 0), (14, 0), (18, 0), (19, 0), (20, 0), (21, 0), (22, 0), (25, 0),
        (54, 0), (55, 0), (60, 0), (61, 0), (66, 0), (67, 0), (68, 0), (73, 0), (74, 0), (75, 0), (78, 0), (79, 0), (80, 0), (81, 0),
        (82, 1), (83, 0), (84, 0), (85, 0), (86, -1), (87, 1), (88, 5), (89, 6.5), (91, -1),
    ];
    const int PierOverwriteLlrf = 16;

    /// <summary>The pier overwrite table of <paramref name="code"/> applied as ETABS 23.2 does (J05): every pier overwrite
    /// record rewritten, each LLRF from the rows by story and pier (0 for the rest). A table of another code changes nothing.</summary>
    public void SetPierOverwriteRows(string code, IReadOnlyList<IReadOnlyDictionary<string, string>> rows)
    {
        if (WallCode() != code) return;
        var list = PierOverwrites(Model);
        if (list.Count == 0 || list.Any(w => w.Format != 10)) throw NoTemplate("pier design overwrites of format 10");
        var stories = Stories();
        var piers = Model.Section(DesignSection).Items![PierList].Items ?? [];
        var llrf = new Dictionary<(long, long), double>();
        foreach (var r in rows)
        {
            if (r.FirstOrDefault(kv => kv.Value.Length > 0 && kv.Key is not ("Story" or "Pier" or "LLRF")) is { Key: { } other }) throw Refused($"the pier design overwrite {other} (only LLRF is proven, J05)");
            var s = stories.FindIndex(x => x.Field("Name")?.Text == r.GetValueOrDefault("Story"));
            var p = piers.FindIndex(x => x.Field("Name")?.Text == r.GetValueOrDefault("Pier"));
            if (s < 0 || p < 0) throw Refused($"a pier design overwrite of pier {r.GetValueOrDefault("Pier")} at {r.GetValueOrDefault("Story")}, which the file has no pier label or story for");
            var value = r.GetValueOrDefault("LLRF") ?? "";
            if (!double.TryParse(value.Length == 0 ? "0" : value, NumberStyles.Float, CultureInfo.InvariantCulture, out var f) || f < 0 || f > 1) throw Refused($"an LLRF of {value}");
            if (!list.Any(w => w.Field("StoryNumber")!.Number == s + 1 && w.Field("PierNumber")!.Number == p + 1)) throw Refused($"a pier design overwrite of {r.GetValueOrDefault("Pier")} at {r.GetValueOrDefault("Story")}, where the pier has no wall");
            llrf[(s + 1, p + 1)] = f;
        }
        foreach (var w in list)
        {
            if (w.Items!.Count < 92 || PierOverwriteApplied.Any(x => w.Items[x.At].Kind is not (Kind.Double or Kind.Int32))) throw NoTemplate("a pier design overwrite of the J05 shape");
            SetText(w.Field("Name")!, Guid.NewGuid().ToString("D"));
            foreach (var (at, value) in PierOverwriteApplied)
                if (w.Items[at].Kind == Kind.Int32) w.Items[at].Number = (long)value; else SetDouble(w.Items[at], value);
            SetDouble(w.Items[PierOverwriteLlrf], -llrf.GetValueOrDefault((w.Field("StoryNumber")!.Number, w.Field("PierNumber")!.Number)));
        }
        Changed();
    }

    /// <summary>The concrete wall's pier overwrites: the WallOverwrite records of section 8's 2001 group (item 12; the
    /// masonry and steel walls' come after it, in the 2301 group).</summary>
    static List<Value> PierOverwrites(ProgramModel m)
    {
        var o = new List<Value>();
        void Walk(Value v) { foreach (var x in v.Items ?? []) if (x.Kind == Kind.Record) { if (x.Class == "WallOverwrite") o.Add(x); } else Walk(x); }
        if (m.Section(DesignSection).Items is { Count: > 12 } d) Walk(d[12]);
        return o;
    }

    /// <summary>The LLRF the file keeps for a pier at a story (the field's sign turned), or null.</summary>
    public static double? PierOverwriteLlrfOf(ProgramModel file, string story, string pier)
    {
        var design = file.Section(DesignSection).Items!;
        var stories = new EdbEdits(file).Stories();
        var s = stories.FindIndex(x => x.Field("Name")?.Text == story);
        var p = (design[PierList].Items ?? []).FindIndex(x => x.Field("Name")?.Text == pier);
        var w = PierOverwrites(file).FirstOrDefault(v => v.Field("StoryNumber")!.Number == s + 1 && v.Field("PierNumber")!.Number == p + 1);
        return w is null ? null : -w.Items![PierOverwriteLlrf].Double;
    }
}
