using static CsiProMax.ProgramFiles.RecordLayouts;
namespace CsiProMax.ProgramFiles;

/// <summary>
/// Walking vibrations, database table named sets and the auto construction sequence case, as ETABS 23.2 saved them in
/// batch H of 2026-12-05 (samples/defs H17-H19c): each record is made from its layout with the values ETABS wrote, the
/// fields whose meaning one save could not tell apart kept at the values every save showed.
/// </summary>
public sealed partial class EdbEdits
{
    const int WalkingList = 8, AutoConstructionRecord = 4;

    static Value Int(long n) => new() { Kind = Kind.Int32, Number = n };

    /// <summary>The place from 1 of a name in a section 6 list (load patterns 0, load cases 3, combinations 5).</summary>
    int PlaceIn(int list, string name, string what)
    {
        var items = Model.Section(LoadsSection).Items is { } s && list < s.Count ? s[list].Items : null;
        var at = items?.FindIndex(r => r.Field("Name")?.Text == name) ?? -1;
        return at >= 0 ? at + 1 : throw new InvalidDataException($"The model has no {what} {name}.");
    }

    /// <summary>A walking vibration definition (H17, H17b, H17c): story by its place from the top, a user modal case or
    /// the program's Ritz modes (2 a step, the only value saved), threshold User (4) with its value or Office (1).</summary>
    public void AddWalkingVibration(string name, string story, string? modalCase, double damping, double weight, double loadFactor, double frequency,
        double speed, double duration, string thresholdOption, double threshold, IReadOnlyList<(double X, double Y)> points, int ritzModes = 2)
    {
        var items = Model.Section(LoadsSection).Items ?? throw NoTemplate("the load section");
        if (items.Count <= WalkingList || items[WalkingList].Kind != Kind.List) throw NoTemplate("the walking vibration list");
        var list = items[WalkingList].Items ??= [];
        if (list.Any(r => r.Field("Name")?.Text == name)) throw Refused($"a second walking vibration named {name}");
        var stories = Stories();
        var place = stories.FindIndex(s => s.Field("Name")?.Text == story);
        if (place < 0) throw new InvalidDataException($"The model has no story {story}.");
        // The form's order: Offices, Dining, Rhythmic, User. ETABS's saves showed the first and the last.
        var option = thresholdOption switch { "User" => 4, "Office" or "Offices" => 1, "Dining" => 2, "Rhythmic" => 3, _ => throw Refused($"threshold option {thresholdOption}; ETABS's saves showed User and Office") };
        if (option is 2 or 3) NotProvenInEtabs($"the {thresholdOption} threshold of walking vibration {name}");
        if (points.Count < 2) throw Refused("a walking path of fewer than two points");
        var w = Blank("WalkingVibration", 3);
        var f = w.Items!;
        f[0].Number = 1;
        SetText(f[1], name);
        SetText(f[2], Guid.NewGuid().ToString("D"));
        f[4].Number = 65535; // Yellow, as ETABS gave H17 and H17b
        f[5].Number = 1;
        f[6].Number = place + 1;
        f[7].Number = ritzModes; // Ritz Modes per Step, the place the reader takes it from; ETABS's saves all held 2
        if (modalCase is null && ritzModes != 2) NotProvenInEtabs($"{ritzModes} Ritz modes per step of walking vibration {name}");
        f[8].Items = points.Select(p => DoubleValue(p.X)).ToList();
        f[9].Items = points.Select(p => DoubleValue(p.Y)).ToList();
        SetDoubles(f, (10, weight), (11, loadFactor), (12, frequency), (13, speed), (14, duration), (16, option == 4 ? threshold : 0.5), (21, damping));
        f[15].Number = option;
        f[17].Number = modalCase is null ? 1 : 0;
        f[18].Number = 2;
        f[19].Number = modalCase is null ? 0 : PlaceIn(3, modalCase, "load case");
        list.Add(w);
        Changed();
    }

    /// <summary>The auto construction sequence case (H19, H19b, H19c), set on the one record every model has: geometric
    /// nonlinearity none or P-Delta, stories, excluded group All or none, used in design combos, patterns and factors.</summary>
    public void SetAutoConstruction(string name, bool pDelta, int stories, bool excludeAll, bool useInDesign, IReadOnlyList<(string Pattern, double Factor)> loads)
    {
        var items = Model.Section(LoadsSection).Items ?? throw NoTemplate("the load section");
        if (items.Count <= AutoConstructionRecord || items[AutoConstructionRecord] is not { Class: "AutoConstructionCaseFlags", Format: 2 } a) throw NoTemplate("the auto construction record of format 2");
        if (stories < 1 || loads.Count == 0) throw Refused("an auto construction case without stories or load patterns");
        var f = a.Items!;
        f[0].Number = 1;
        SetText(f[1], name);
        f[2].Number = pDelta ? 1 : 0;
        f[3].Number = stories;
        f[4].Number = excludeAll ? 1 : 0;
        f[5].Number = excludeAll ? 1 : 0;
        f[6].Number = useInDesign ? 1 : 0;
        f[7].Number = 0;
        f[8].Number = loads.Count;
        f[9].Items = loads.Select(l => Int(PlaceIn(0, l.Pattern, "load pattern"))).ToList();
        f[10].Items = loads.Select(l => DoubleValue(l.Factor)).ToList();
        Changed();
    }

    /// <summary>The options of a database table named set as its .e2k line gives them.</summary>
    public sealed record TableSetOptions(bool UserBaseReaction, double X, double Y, double Z, bool AllModes, int StartMode, int EndMode,
        bool AllBucklingModes, int StartBucklingMode, int EndBucklingMode, string Multistep, string NonlinearStatic, bool Unformatted, bool ExposeAll,
        string ModalHistory = "Envelopes", string DirectHistory = "Envelopes", string Combo = "Envelopes");

    /// <summary>A database table named set (H18, H18b, H18c): tables by key, cases, combos and patterns by their place;
    /// multistep Envelopes (1) or Stepped (2), nonlinear static Envelopes or Last Step (3), the other three Envelopes.</summary>
    public void AddTableSet(string name, IReadOnlyList<string> tables, IReadOnlyList<string> cases, IReadOnlyList<string> combos, IReadOnlyList<string> patterns, TableSetOptions o)
    {
        var sets = Model.Section(10).Field("TableSets") ?? throw NoTemplate("the table set list");
        var list = sets.Items ??= [];
        if (list.Any(r => r.Field("Name")?.Text == name)) throw Refused($"a second table set named {name}");
        // One numbering for the four step options, as the API's SetOutputOptionsForDisplay has it: 1 Envelopes, 2 step by step, 3 last step.
        int Step(string option, string word) => word switch { "Envelopes" => 1, "Stepped" => 2, "Last Step" => 3, _ => throw Refused($"{option} {word}; it is Envelopes, Stepped or Last Step") };
        var (modal, direct, combo) = (Step("modal history", o.ModalHistory), Step("direct history", o.DirectHistory), o.Combo switch { "Envelopes" => 1, "Multiple" => 2, _ => throw Refused($"load combinations {o.Combo}; it is Envelopes or Multiple") });
        var multistep = Step("multistep", o.Multistep);
        if (multistep == 3 || o.NonlinearStatic == "Stepped" || modal + direct + combo > 3) NotProvenInEtabs($"the step options of table set {name}");
        var nonlinear = Step("nonlinear static", o.NonlinearStatic);
        var t = Blank("S_DBTableNamedSet", 2);
        var f = t.Items!;
        f[0].Number = 1;
        SetText(f[1], name);
        f[2].Items = tables.Select(k => { var v = new Value { Kind = Kind.Text }; SetText(v, k); return v; }).ToList();
        f[3].Items = cases.Select(c => Int(PlaceIn(3, c, "load case"))).ToList();
        f[4].Items = combos.Select(c => Int(PlaceIn(5, c, "combination"))).ToList();
        f[5].Items = patterns.Select(p => Int(PlaceIn(0, p, "load pattern"))).ToList();
        f[6].Number = o.UserBaseReaction ? 1 : 0;
        f[7].Items = [DoubleValue(o.X), DoubleValue(o.Y), DoubleValue(o.Z)];
        f[8].Number = o.AllModes ? 1 : 0;
        f[9].Number = o.StartMode; f[10].Number = o.EndMode;
        f[11].Number = o.AllBucklingModes ? 1 : 0;
        f[12].Number = o.StartBucklingMode; f[13].Number = o.EndBucklingMode;
        (f[14].Number, f[15].Number, f[16].Number, f[17].Number, f[18].Number) = (modal, direct, nonlinear, combo, multistep);
        f[19].Number = o.Unformatted ? 1 : 0;
        f[20].Number = o.ExposeAll ? 1 : 0;
        SetText(f[21], Guid.NewGuid().ToString("D"));
        list.Add(t);
        Changed();
    }
}
