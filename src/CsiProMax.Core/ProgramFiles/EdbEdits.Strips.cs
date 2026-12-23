namespace CsiProMax.ProgramFiles;

/// <summary>Design strips: their design type and design, and taking off a strip before others, as ETABS 23.2 saved them in
/// tonight's chain (2026-12-14). E2: CPM-ST2 made a Middle Strip (field 3: 1 Column, 2 Middle), CPM-ST3 Design No with
/// Ignore PT Yes (field 35: 1 to 0, nothing else of the record changed). E4: CPM-ST3, third of five strips, taken off:
/// the strips after it go down one in their joints' lists of connected objects (CPM-SA4 43/4 to 43/3), and its two
/// joints, which held nothing else, keep standing with no list (both lists absent, field 14 = 0).</summary>
public sealed partial class EdbEdits
{
    const int StripLayer = 2, StripDesignType = 3, StripJointsField = 6, StripDoDesign = 35, StripIgnorePT = 36;

    /// <summary>The design type (field 3: 0 No Design, 1 Column, 2 Middle), the design (field 35) and Ignore PT (field 36).
    /// S1 (2026-12-14): CPM-SA sent No Design and Design No, saved with fields 3 and 35 at 0; CPM-SB Column, Design Yes,
    /// Ignore PT Yes, field 36 = 1. A strip not designed keeps field 36 at 0 even when Ignore PT Yes was sent (E2 CPM-ST3).
    /// No Design with Design Yes no save showed.</summary>
    static void SetStripDesign(List<Value> f, string name, string designType, bool design, bool ignorePT = false)
    {
        if (f.Count <= StripIgnorePT || f[StripDesignType].Number is not (0 or 1 or 2) || f[StripDoDesign].Number is not (0 or 1) || f[StripIgnorePT].Number is not (0 or 1))
            throw Refused($"strip {name}, whose design fields no save showed");
        f[StripDesignType].Number = designType switch
        {
            "No Design" when !design => 0,
            "Column" => 1,
            "Middle" => 2,
            _ => throw Refused($"strip design type {designType}{(design ? " with Design Yes" : "")}; no save of the program's own shows it yet"),
        };
        f[StripDoDesign].Number = design ? 1 : 0;
        f[StripIgnorePT].Number = design && ignorePT ? 1 : 0;
    }

    /// <summary>
    /// A SAFE 20.1 strip's design overwrites (S_PTStressCheckData of 39 fields): Design in field 29, Ignore PT in 30 and
    /// the LLRF in 31, as SAFE 20.1 saved CSA5 of its RC-PN example (Ehab's table saves strip-ov-design, -ignorept and
    /// -llrf, 2026-12-14: one field each, nothing else of the record changed). The design type is field 3 (0 None, 1
    /// Column, 2 Middle); crossing strips' station marks move with it (MoveCrossingMarks). A new layer is
    /// as strip-layer.FDB keeps it. None with crossing strips and a new rebar material are in no SAFE save: written as ETABS
    /// keeps them, and said to be not proven in SAFE.
    /// </summary>
    void SetSafe20StripOverwrites(List<Value> f, string name, bool layerB, double llrf, string rebarMaterial, string designType, bool design, bool ignorePT)
    {
        const int Design = 29, IgnorePT = 30, Llrf = 31;
        if (f.Count <= Llrf || f[StripLayer].Number is not (1 or 2) || f[StripDesignType].Number is not (0 or 1 or 2) || f[Design].Number is not (0 or 1) || f[IgnorePT].Number is not (0 or 1))
            throw Refused($"strip {name}, whose design fields no SAFE 20.1 save showed");
        if (f[StripLayer].Number != (layerB ? 2 : 1))
        {
            // RC-PN's own strips: layer A's two covers are 1.125 (0.75 and half a #6 bar), layer B's 1.875, one bar more, as ETABS's
            // are (SetStripOverwrites). The stations stay, which SAFE works again when it designs.
            var pref = Model.Section(8).Field("ConcreteSlab")?.Items;
            var bars = Model.Section(PropertiesSection).Field("Rebars")?.Items;
            if (pref is not { Count: > Safe20PreferredBar } || bars is null || pref[Safe20PreferredBar].Number is var bar && (bar < 1 || bar > bars.Count) || bars[(int)bar - 1].Field("Diameter") is not { } diameter)
                throw NoTemplate("the slab preferences' bar size");
            foreach (var k in new[] { 19, 20 }) SetDouble(f[k], f[k].Double + (layerB ? diameter.Double : -diameter.Double));
            f[StripLayer].Number = layerB ? 2 : 1;
            // SAFE 20.1's own save of CSA5 moved from A to B in its overwrites form (Ehab's strip-layer.FDB, 2026-12-23): the
            // layer, those two covers, and field 38, 1 on every strip of RC-PN, made 0. Nothing else of the strip changed.
            if (f.Count > 38) f[38].Number = 0;
        }
        var materials = Model.Section(PropertiesSection).Field("Materials")?.Items ?? throw NoTemplate("the material list");
        var material = materials.FindIndex(m => m.Field("Name")?.Text == rebarMaterial) + 1;
        if (material == 0) throw new InvalidDataException($"The file has no material {rebarMaterial}.");
        if (f[14].Number != material)
        {
            f[14].Number = material; // its place in the material list, as in ETABS's strips
            NotProvenIn227($"strip {name}'s rebar material");
        }
        var type = designType switch { "No Design" => 0, "Column" => 1, "Middle" => 2, _ => -1 };
        if (type < 0) throw Refused($"strip {name} made {designType} in SAFE 20.1's own file (no save shows it yet)");
        // A new design type with no strip of the other layer in the file (nothing crosses it) is field 3 alone, as Ehab's
        // strip-nocross saves showed (CSA5 Column to Middle, strip-nocross-type; Column to None, strip-nocross-nodesign,
        // which kept Design at 1: SAFE 20.1 calls No Design "None"). With strips of the other layer, Column to Middle
        // also moves the mark of the station where each of them crosses it, 7 to 6 (MoveCrossingMarks).
        var otherLayer = List(ObjectsSection, StripList, "strips").Any(x => x.Items is { Count: > StripLayer } g && g[StripLayer].Number is (1 or 2) && g[StripLayer].Number != f[StripLayer].Number);
        var was = (int)f[StripDesignType].Number;
        if (type != was && otherLayer)
        {
            // None among crossing strips, which no save shows: the marks stay as they are, and SAFE works them again when it designs.
            if (type == 0 || was == 0) NotProven($"strip {name} made {(type == 0 ? "None" : designType)} with strips crossing it");
            else MoveCrossingMarks(f, name, was, type);
        }
        f[StripDesignType].Number = type;
        f[Design].Number = design ? 1 : 0;
        f[IgnorePT].Number = design && ignorePT ? 1 : 0;
        SetDouble(f[Llrf], llrf);
        Changed();
    }

    /// <summary>The slab preferences' preferred bar in SAFE 20.1's record: 5, RC-PN's BarSize #6, right after the two covers.</summary>
    const int Safe20PreferredBar = 109;

    /// <summary>The stations of a SAFE 20.1 strip record (S_PTStressCheckData field 5, the segments; each segment's
    /// stations in its field 11).</summary>
    static IEnumerable<List<Value>> StripStationsOf(List<Value> f) =>
        (f[5].Items ?? []).SelectMany(g => g.Items is { Count: > 11 } gf ? gf[11].Items ?? [] : []).Select(st => st.Items!).Where(st => st is { Count: > 7 });

    /// <summary>
    /// A strip made Column or Middle in SAFE 20.1 with strips of the other layer crossing it: on each of those, the station
    /// where it meets this strip (the same X and Y as a crossing station of this strip, mark 6 or 7) carries the crossing
    /// strip's type in field 7, 7 for Column and 6 for Middle. Ehab's table saves against base-tablesave (2026-12-14):
    /// CSA5 Middle moved station 41 of CSB1-CSB4 (X 0..864, Y 864), CSA6 station 28 (Y 576), CSB5 station 2 of
    /// CSA1-CSA4 (X 0), each 7 to 6 and nothing else.
    /// </summary>
    void MoveCrossingMarks(List<Value> f, string name, int from, int to)
    {
        static int Mark(int type) => type == 1 ? 7 : 6;
        static bool Same(double a, double b) => Math.Abs(a - b) <= 1e-6 * Math.Max(1, Math.Abs(a));
        var own = StripStationsOf(f).Where(st => st[7].Number is 6 or 7).Select(st => (X: st[1].Double, Y: st[2].Double)).ToList();
        var hits = new List<List<Value>>();
        foreach (var other in List(ObjectsSection, StripList, "strips"))
        {
            if (other.Items is not { Count: > StripLayer } g || g[StripLayer].Number is not (1 or 2) || g[StripLayer].Number == f[StripLayer].Number) continue;
            hits.AddRange(StripStationsOf(g).Where(st => st[7].Number == Mark(from) && own.Any(p => Same(p.X, st[1].Double) && Same(p.Y, st[2].Double))));
        }
        // A strip drawn across others leaves theirs unmarked until SAFE designs (strip-new.FDB): what is marked moves.
        if (own.Count == 0 || hits.Count != own.Count) NotProvenIn227($"strip {name} made {(to == 1 ? "Column" : "Middle")} where the strips crossing it are not all marked");
        foreach (var st in hits) st[7].Number = Mark(to);
    }

    /// <summary>A SAFE 20.1 strip can be taken off when no strip of the other layer carries a mark (6 or 7) at a station where
    /// this one crosses it: Ehab's strip-new.FDB (issue 784, 2026-12-17) added CSA1 across four strips and changed nothing of
    /// theirs, so taking it off is the base file again. What SAFE does with a mark left by a strip that goes no save shows.</summary>
    void CheckSafe20StripUncrossed(Value strip, string name)
    {
        static bool Same(double a, double b) => Math.Abs(a - b) <= 1e-6 * Math.Max(1, Math.Abs(a));
        var own = StripStationsOf(strip.Items!).Where(st => st[7].Number is 6 or 7).Select(st => (X: st[1].Double, Y: st[2].Double)).ToList();
        foreach (var other in List(ObjectsSection, StripList, "strips").Where(o => o != strip && o.Items is { Count: > StripLayer } g && g[StripLayer].Number != strip.Items![StripLayer].Number))
            if (StripStationsOf(other.Items!).Any(st => st[7].Number is 6 or 7 && own.Any(p => Same(p.X, st[1].Double) && Same(p.Y, st[2].Double))))
                NotProven($"strip {name} taken off while others are marked where they cross it");
    }

    /// <summary>A joint's link to strip number <paramref name="number"/> taken off; a joint left with nothing has no lists
    /// (E4: CPM-SA3 and CPM-SB3).</summary>
    void DisconnectStrip(Value joint, int number)
    {
        var (types, numbers) = Connections(joint);
        var at = types.Items?.FindIndex(t => t.Number == StripObject) ?? -1;
        while (at >= 0 && at < types.Items!.Count && !(types.Items[at].Number == StripObject && numbers.Items![at].Number == number)) at++;
        if (at < 0 || at >= types.Items!.Count || numbers.Items is null || numbers.Items.Count != types.Items.Count)
            throw new InvalidDataException($"Joint {joint.Items![JName].Text} does not list strip {number}.");
        types.Items.RemoveAt(at);
        numbers.Items.RemoveAt(at);
        if (types.Items.Count == 0) { types.Items = null; numbers.Items = null; }
        joint.Items![JConnected].Number = types.Items?.Count ?? 0;
    }

    /// <summary>After strip number <paramref name="removed"/> went, each later strip's joints name it one lower.</summary>
    void RenumberStrips(List<Value> joints, int removed)
    {
        var strips = List(ObjectsSection, StripList, "strips");
        for (var k = removed - 1; k < strips.Count; k++)
        {
            var (was, now) = (k + 2, k + 1);
            foreach (var j in strips[k].Items![StripJointsField].Items ?? [])
            {
                if (j.Number < 1 || j.Number > joints.Count) throw new InvalidDataException($"Strip {strips[k].Field("Name")?.Text} stands on joint {j.Number}, which the file has not.");
                var (types, numbers) = Connections(joints[(int)j.Number - 1]);
                var at = types.Items?.FindIndex(t => t.Number == StripObject) ?? -1;
                while (at >= 0 && at < types.Items!.Count && !(types.Items[at].Number == StripObject && numbers.Items![at].Number == was)) at++;
                if (at < 0 || at >= types.Items!.Count) throw new InvalidDataException($"Joint {joints[(int)j.Number - 1].Items![JName].Text} does not list strip {was}.");
                numbers.Items![at].Number = now;
            }
        }
    }
}
