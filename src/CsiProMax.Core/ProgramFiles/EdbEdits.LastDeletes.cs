using static CsiProMax.ProgramFiles.RecordLayouts;
namespace CsiProMax.ProgramFiles;

/// <summary>
/// Deleting a rebar size, a tendon section, a link property or a function, and renaming a function (every-option run of
/// 2026-12-15, options item 9). Each is one record of its own list that the writer adds at the end (AddRebarSize,
/// AddTendonProperty, AddLinearLink and AddNonlinearLink, SetUserFunction and SetCodedFunction) and that other records
/// name by its place: taking the last one out, when nothing names it, leaves the file the one before it was added, byte
/// for byte, as DeleteMaterial does at the end of its list (the tests add one and delete it again). No save of ETABS's
/// own deletes one of these, so one before the end of its list, whose later places would move, is refused by name.
/// The save plan checks that nothing in the Engine's model names it (EdbSave.LastDeletes).
/// </summary>
public sealed partial class EdbEdits
{
    public void DeleteRebarSize(string name)
    {
        var properties = Model.Section(PropertiesSection);
        var list = properties.Field("Rebars")?.Items ?? throw NoTemplate("the rebar size list");
        // A column names its bars by place and its text line gives their areas only, and a section designer section the text
        // does not say (Caltrans) names them too: the plan's look through the text misses both (2026-12-23).
        var at = list.FindIndex(b => b.Field("Name")?.Text == name) + 1;
        foreach (var s in properties.Field("FrameSections")?.Items ?? [])
            if (s.Field("Concrete") is { Class: "ConcreteProperties", Format: 6, Items: { Count: > 22 } c } && c[3].Number == 1 && s.Items![8].Number is RectangleShape or 9 or TrapezoidShape
                && new[] { 17, 18, 19 }.Any(k => c[k].Number == at)) throw Refused($"deleting rebar size {name}, which column section {s.Field("Name")?.Text} has");
        foreach (var sd in properties.Field("SDSections")?.Items ?? [])
            if (BarPlaces(sd).Contains(at)) throw Refused($"deleting rebar size {name}, which a shape of section designer section {sd.Field("Name")?.Text} has");
        RemoveLast(list, DefinitionAt(list, d => d.Field("Name")?.Text, name, "rebar size"), name, "rebar size", () =>
        {
            // One before the end: every later bar is one place lower where the Engine knows a bar is named by its place. No save of the
            // programs' own shows such a delete (the form test, 2027-01-02).
            foreach (var v in BarNumbers())
                if (Math.Abs(v.Number) == at) throw Refused($"deleting rebar size {name}, which a design preference or overwrite uses");
                else if (Math.Abs(v.Number) > at) v.Number -= Math.Sign(v.Number);
            if (Model.Section(1).All("RunArray").ToList() is [var run] && EdbModel.RunBytes(run) is { Length: >= 189 } now)
            {
                var fields = new RunFields(run.Items!.Skip(2));
                foreach (var k in new[] { 125, 137 }) if (BitConverter.ToInt32(now, k) is var b && b > at && b <= list.Count + 1) fields.Put(k, BitConverter.GetBytes(b - 1));
            }
            NotProven($"rebar size {name} deleted before the end of the list");
        });

        static IEnumerable<long> BarPlaces(Value v) => SdBarNumbers(v).Select(n => n.Number);
    }

    static IEnumerable<Value> SdBarNumbers(Value v) => v is { Class: "S_SDRebar", Items: { Count: > 1 } bar } ? [bar[1]] : (v.Items ?? []).SelectMany(SdBarNumbers);

    /// <summary>Every number of the file that is a rebar size's place in its list: the columns' three, the Section Designer's bars, the slab
    /// design's preferred bar, the concrete frame design's, and the piers' and concrete frames' overwrites.</summary>
    List<Value> BarNumbers()
    {
        var properties = Model.Section(PropertiesSection);
        var found = new List<Value>();
        foreach (var s in properties.Field("FrameSections")?.Items ?? [])
            if (s.Field("Concrete") is { Class: "ConcreteProperties", Format: 6, Items: { Count: > 22 } c } && c[3].Number == 1) found.AddRange(new[] { 17, 18, 19 }.Select(k => c[k]));
        found.AddRange((properties.Field("SDSections")?.Items ?? []).SelectMany(SdBarNumbers));
        var design = Model.Section(DesignSection);
        if (design.Field("ConcreteSlab")?.Items is { } slab && slab.ElementAtOrDefault(IsSafe20 ? Safe20PreferredBar : 114) is { } preferred) found.Add(preferred);
        if (!IsSafe20)
            foreach (var (kind, items) in EdbModel.Preferences)
                if (EdbModel.PreferenceRecord(design, kind) is { } record)
                    found.AddRange(items.Where(p => p.How is EdbModel.Pref.Bar or EdbModel.Pref.BarPlace && p.At != EdbModel.NoPlace).Select(p => EdbModel.PreferenceField(design, record, p)).OfType<Value>());
        foreach (var w in design.All("WallOverwrite")) found.AddRange(EdbModel.WallOverwritesOf(true).Where(x => x.Type == OverwriteType.Bar).Select(x => x.Of(w)).OfType<Value>());
        foreach (var f in List(ObjectsSection, FrameList, "frames"))
            if (FrameDesign(f) is { } d) found.AddRange(EdbModel.OverwritesOf(BeamOverwriteTable).Where(x => x.Type == OverwriteType.Bar).Select(x => x.Of(d)).OfType<Value>());
        found.AddRange(ItemsAt(ObjectsSection, ShellList).SelectMany(WallHingeBarSizes));
        return [.. found.Where(v => v.Kind == Kind.Int32).Distinct()];
    }

    /// <summary>One before the end of its list goes too, and every tendon of a later one names a place one lower. ETABS 23.2 took the
    /// first of two off by itself when a plan brought its own (U29, 2026-12-31), with no tendon in the model; with one of a later
    /// section it is said not proven.</summary>
    public void DeleteTendonSection(string name)
    {
        var list = PropertyList("Tendons", "the tendon section list");
        var at = DefinitionAt(list, d => d.Field("Name")?.Text, name, "tendon section");
        if (IsSafe20 || IsSafe227) { RemoveLast(list, at, name, "tendon section"); return; }
        var uses = (Model.Section(ObjectsSection).Items is { Count: > EdbModel.TendonList } s4 ? s4[EdbModel.TendonList].Items ?? [] : []).Select(t => t.Field("Section")).OfType<Value>().ToList();
        if (uses.Exists(v => v.Number == at)) throw Refused($"deleting tendon section {name}, which a tendon uses");
        RemoveLast(list, at, name, "tendon section", () =>
        {
            foreach (var v in uses.Where(v => v.Number > at)) { v.Number--; NotProvenInEtabs($"tendon section {name} deleted before others in the list that tendons use"); }
        });
    }

    public void DeleteLinkProperty(string name) => DeleteLastOf(PropertyList("Links", "the link property list"), name, "link property");

    /// <summary>One before the end of its list brings the place of every later one down by one in the cases that name them (a
    /// spectrum's and a time history's loads, field 5), as ETABS does with a deleted pattern or material; no save of its own
    /// deleted a function, so that is said not proven.</summary>
    public void DeleteFunction(string name)
    {
        var list = FunctionRecords();
        var at = DefinitionAt(list, d => d.Field("Name")?.Text, name, "function");
        var uses = List(LoadsSection, LoadCaseList, "load cases").Where(c => c.Field("Type")!.Number is >= 8 and <= 12)
            .SelectMany(c => (c.Items![18].Items ?? []).Where(l => l.Items is { Count: > 5 }).Select(l => l.Items![5])).ToList();
        if (uses.Any(v => v.Number == at)) throw Refused($"deleting function {name}, which a load case uses");
        RemoveLast(list, at, name, "function", () =>
        {
            foreach (var v in uses.Where(v => v.Number > at)) v.Number--;
            NotProvenInEtabs($"function {name} deleted before others in the list");
        });
    }

    /// <summary>A function renamed (define_function with "was"): its record keeps its place, so every load case naming it by
    /// its place still does; only the name changes.</summary>
    public void RenameFunction(string from, string to)
    {
        var functions = FunctionRecords();
        if (functions.Any(f => f.Field("Name")?.Text == to)) throw Refused($"a second function named {to}");
        var record = functions.FirstOrDefault(f => f.Field("Name")?.Text == from) ?? throw new InvalidDataException($"The model has no function {from}.");
        SetText(record.Field("Name")!, to);
        Changed();
    }

    void DeleteLastOf(List<Value> list, string name, string kind)
    {
        var at = DefinitionAt(list, d => d.Field("Name")?.Text, name, kind);
        RemoveLast(list, at, name, kind);
    }
}
