using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Pier and spandrel labels renamed or deleted (Define > Pier Labels, Spandrel Labels; 0.4.113 every-option test, bug 10,
/// Ehab 2026-12-07). A label is a WallPier@3 or WallSpandrel@3 record (a GUID, the name, two flags) in section 8's lists 9
/// and 10, and every object that carries one keeps the label's 1-based place in that list, never its name (R08: wall 240
/// moved from C4 to BT-P by its Pier field alone; SP1 and R33: a beam's spandrel in the upper half of its label slot). So
/// a rename is the name field alone. A delete takes the record out and moves every later label's place down one, as ETABS 23.2 did
/// when it deleted spandrel S B before S C (GP10b, 2026-12-23).
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>Gives pier label <paramref name="from"/> the name <paramref name="to"/>; its objects keep its place.</summary>
    public void RenamePierLabel(string from, string to) => RenameLabel(PierList, "WallPier", "pier", from, to);

    /// <summary>Gives spandrel label <paramref name="from"/> the name <paramref name="to"/>; its objects keep its place.</summary>
    public void RenameSpandrelLabel(string from, string to) => RenameLabel(SpandrelList, "WallSpandrel", "spandrel", from, to);

    void RenameLabel(int at, string cls, string kind, string from, string to)
    {
        var list = LabelList(at, cls, kind);
        if (list.Any(p => p.Field("Name")?.Text == to)) throw Refused($"a second {kind} label named {to}");
        var record = list.Find(p => p.Field("Name")?.Text == from) ?? throw new InvalidDataException($"The model has no {kind} label {from}.");
        SetText(record.Field("Name")!, to);
        Changed();
    }

    /// <summary>Takes a pier label away (Ahmed 2026-12-24). An object that still has it is left with none, its design overwrites go,
    /// and every label after it moves up one place in the walls' Pier field, the frames' half of the label slot and the design's
    /// pier numbers, as ETABS did for a spandrel label (GP10b).</summary>
    public void DeletePierLabel(string name)
    {
        var list = LabelList(PierList, "WallPier", "pier");
        var place = list.FindIndex(p => p.Field("Name")?.Text == name) + 1;
        if (place == 0) throw new InvalidDataException($"The model has no pier label {name}.");
        // IU4 (2026-12-24): ETABS deleted a pier before others once its wall was at None; its overwrites went and the later piers'
        // took the place before. A frame that has one is in no save.
        var proven = true;
        TakeOverwrites("PierNumber", place);
        TakeSections(true, place); // EdbEdits.FirstWallOverwrites.cs
        foreach (var area in List(ObjectsSection, ShellList, "areas"))
            if (area.Field("Pier") is { } p) { if (p.Number == place) p.Number = 0; else if (p.Number > place) p.Number--; }
        foreach (var frame in List(ObjectsSection, FrameList, "frames"))
            if (frame.Items is { } f && f.Count > LabelsAt(frame) && f[LabelsAt(frame)].Items is { Count: 6 } slots && slots[FPierSlot].Kind == Kind.Double)
            {
                var both = BitConverter.ToInt64(slots[FPierSlot].Bytes);
                if ((both & 0xFFFFFFFF) is var at && at >= place) { BitConverter.GetBytes((both & ~0xFFFFFFFFL) | (at == place ? 0 : at - 1)).CopyTo(slots[FPierSlot].Bytes, 0); proven = false; }
            }
        if (!proven) NotProvenInEtabs($"pier label {name} deleted");
        if (!LeftAsNew(list, "pier label", name, "P1")) list.RemoveAt(place - 1);
        Changed();
    }

    /// <summary>Takes a spandrel label away (single changes, 2026-12-23). An object that still has it is left with none, and every label
    /// after it moves up one place in the walls' field 36, the beams' half of the label slot and the design's spandrel numbers, as
    /// ETABS's delete of a group before another moved its places (RN3). No save shows a wall with a spandrel label.</summary>
    public void DeleteSpandrelLabel(string name)
    {
        var list = LabelList(SpandrelList, "WallSpandrel", "spandrel");
        var place = list.FindIndex(p => p.Field("Name")?.Text == name) + 1;
        if (place == 0) throw new InvalidDataException($"The model has no spandrel label {name}.");
        long Moved(long at) => at == place ? 0 : at > place ? at - 1 : at;
        TakeOverwrites("SpandrelNumber", place);
        TakeSections(false, place);
        foreach (var area in List(ObjectsSection, ShellList, "areas")) area.Items![WallSpandrelLabel].Number = Moved(area.Items[WallSpandrelLabel].Number);
        foreach (var frame in List(ObjectsSection, FrameList, "frames"))
            if (frame.Items is { } f && f.Count > LabelsAt(frame) && f[LabelsAt(frame)].Items is { Count: 6 } slots && slots[FPierSlot].Kind == Kind.Double)
            {
                var both = BitConverter.ToInt64(slots[FPierSlot].Bytes);
                if (both >> 32 is var at and > 0) BitConverter.GetBytes((Moved(at) << 32) | (both & 0xFFFFFFFF)).CopyTo(slots[FPierSlot].Bytes, 0);
            }
        if (!LeftAsNew(list, "spandrel label", name, "S1")) list.RemoveAt(place - 1);
        NotProvenInEtabs($"spandrel label {name} deleted");
        Changed();
    }

    /// <summary>The only label or diaphragm of a model, once it is off everything (Ahmed 2026-12-24: every case closed). ETABS never has none: a
    /// model that uses no pier, spandrel or diaphragm still holds one P1, one S1 and one rigid D1 (over 200 saves), and it closed itself when
    /// its last ones were deleted (IU5). Its API can leave none (Z01 of NPZ, 2026-12-31), and a first one is written into such a file. So the record stays as that one, on nothing, and the save says so.</summary>
    bool LeftAsNew(List<Value> list, string kind, string name, string first)
    {
        if (list.Count != 1) return false;
        SetText(list[0].Field("Name")!, first);
        if (kind == "diaphragm") { list[0].Field("SemiRigid")!.Number = 0; list[0].Items![3].Number = 1; }
        else for (var k = 2; k < list[0].Items!.Count; k++) list[0].Items![k].Number = k == 2 ? 1 : 0;
        NoSaveShows($"the only {kind} {name} deleted: ETABS's forms always keep one, so {first} is left as in a new model, on nothing"); // ETABS itself
        return true;
    }

    /// <summary>The design records that name a pier or a spandrel label by its place.</summary>
    List<Value> Overwrites(string field) => Model.Section(DesignSection).All("SpandrelOverwrite").Concat(Model.Section(DesignSection).All("WallOverwrite")).Where(w => w.Field(field) is not null).ToList();

    /// <summary>The design overwrites of the label at a place go with it, and the later labels' take the place before.</summary>
    void TakeOverwrites(string field, long place)
    {
        var gone = Overwrites(field).Where(w => w.Field(field)!.Number == place && w.Class == (field == "PierNumber" ? "WallOverwrite" : "SpandrelOverwrite")).ToHashSet(ReferenceEqualityComparer.Instance);
        void Walk(Value v)
        {
            if (v.Items is not { } items) return;
            if (items.RemoveAll(gone.Contains) > 0 && v.Kind == Kind.List) { if (v.Rows > 1) v.Rows = items.Count; else v.Columns = items.Count; if (items.Count == 0) { v.Items = null; v.Rows = v.Columns = 0; } }
            foreach (var x in items) Walk(x);
        }
        if (gone.Count > 0) Walk(Model.Section(DesignSection));
        foreach (var n in Overwrites(field).Select(w => w.Field(field)!)) if (n.Number == place) n.Number = 0; else if (n.Number > place) n.Number--;
    }

    /// <summary>Makes spandrel label <paramref name="name"/> multistory or not (Define > Spandrel Labels; every-option
    /// test, E1 of 2026-12-14: ETABS 23.2 saved CPM-SP2 made multistory as field 3 of its record, -1, the program's True;
    /// every label not multistory in 00-base, SP1, R33 and 165 has 0). Nothing else in the file changed for it.</summary>
    public void SetSpandrelMultistory(string name, bool multistory)
    {
        var record = LabelList(SpandrelList, "WallSpandrel", "spandrel").Find(p => p.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no spandrel label {name}.");
        if (record.Items is not { Count: 4 } f || f[3].Kind != Kind.Int32) throw NoTemplate("a spandrel label's multistory switch (a whole number in field 3, as in E1)");
        f[3].Number = multistory ? -1 : 0;
        Changed();
    }

    /// <summary>The spandrel labels whose field 3 is not 0 (multistory, E1), from section 8.</summary>
    public static IEnumerable<string> MultistorySpandrels(Value designSection) =>
        designSection.Items is { Count: > SpandrelList } design && design[SpandrelList].Items is { } list
            ? list.Where(p => Is(p, "WallSpandrel", 3) && p.Items is { Count: 4 } f && f[3].Kind == Kind.Int32 && f[3].Number != 0).Select(p => p.Field("Name")!.Text)
            : [];

    List<Value> LabelList(int at, string cls, string kind) =>
        Model.Section(DesignSection).Items is { Count: > SpandrelList } design && design[at].Items is { } list && list.All(p => Is(p, cls, 3))
            ? list : throw NoTemplate($"the {kind} label list of format 3");
}
