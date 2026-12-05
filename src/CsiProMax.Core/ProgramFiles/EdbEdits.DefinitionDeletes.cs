using static CsiProMax.ProgramFiles.RecordLayouts;
namespace CsiProMax.ProgramFiles;

/// <summary>
/// Deleting a definition (material, frame section, slab or wall property, load pattern, load case, combination) in
/// the .EDB without the program (Ahmed 2026-12-05: every button of the Engine writes the .EDB, the big test on his
/// run copy refused deleting shell property CPM-S170). Objects and other definitions name a definition by its place in
/// its list, counted from 1, so taking one out of the end of its list changes no other record: the file is then the
/// file before the definition was added, byte for byte (the tests add one and delete it again). A definition in the
/// middle of its list renumbers every later one everywhere it is named: that is written where ETABS 23.2's own save
/// of such a delete has been read (slab/wall properties, combinations; PC 2026-12-05, samples/deletes D4, D7b), and
/// refused by name for the rest rather than written wrong.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>Deletes a material no frame section or slab/wall property uses.</summary>
    public void DeleteMaterial(string name)
    {
        var list = Model.Section(PropertiesSection).Field("Materials")?.Items ?? throw NoTemplate("the material list");
        var at = DefinitionAt(list, d => d.Field("Name")?.Text, name, "material");
        // Where the reader finds a material named (EdbModel): a frame section's field 6 and its concrete bars' fields 1
        // and 2, a slab or wall property's field 3 and its deck's field 5, a tendon's material.
        foreach (var f in Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? [])
            if (f.Items is { Count: > 6 } fi && fi[6].Number == at
                || f.Field("Concrete")?.Items is { Count: > 2 } bars && (bars[1].Number == at || bars[2].Number == at))
                throw Refused($"deleting material {name}, which frame section {f.Field("Name")?.Text} uses");
        foreach (var s in Model.Section(PropertiesSection).Field("Shells")?.Items ?? [])
            if (s.Items is { Count: > 3 } si && si[3].Number == at || s.Field("Deck")?.Items is { Count: > 5 } deck && deck[5].Number == at)
                throw Refused($"deleting material {name}, which slab or wall property {s.Field("Name")?.Text} uses");
        foreach (var t in ItemsAt(PropertiesSection, 7))
            if (t.Field("Material")?.Number == at) throw Refused($"deleting material {name}, which tendon {t.Field("Name")?.Text} uses");
        RemoveLast(list, at, name, "material");
    }

    /// <summary>Deletes a frame section no frame uses.</summary>
    public void DeleteFrameSection(string name)
    {
        var list = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        var at = DefinitionAt(list, d => d.Field("Name")?.Text, name, "frame section");
        foreach (var f in List(ObjectsSection, FrameList, "frames"))
            if (f.Items is { Count: > FSection } fi && fi[FSection].Number == at) throw Refused($"deleting frame section {name}, which frame {fi[FName].Text} uses");
        RemoveLast(list, at, name, "frame section");
    }

    /// <summary>Deletes a slab or wall property no area uses.</summary>
    public void DeleteShellProperty(string name)
    {
        var list = Model.Section(PropertiesSection).Field("Shells")?.Items ?? throw NoTemplate("the slab and wall property list");
        var at = DefinitionAt(list, d => d.Field("Name")?.Text, name, "slab or wall property");
        foreach (var a in ItemsAt(ObjectsSection, ShellList))
            if (a.Items is { Count: > SProperty2 } ai && (ai[SProperty].Number == at || ai[SProperty2].Number == at))
                throw Refused($"deleting slab or wall property {name}, which area {ai[SName].Text} uses");
        // Before the end of the list: every area on a later property moves down one, both property fields (D4 of
        // 2026-12-05, ETABS 23.2 deleting Plank1, 4 of 5: the area on SLAB200 went from 5 to 4 in fields 27 and 29, nothing
        // else in the file changed).
        RemoveLast(list, at, name, "slab or wall property", () =>
        {
            foreach (var a in ItemsAt(ObjectsSection, ShellList))
                if (a.Items is { Count: > SProperty2 } ai)
                    foreach (var k in new[] { SProperty, SProperty2 })
                        if (ai[k].Number > at) ai[k].Number--;
        });
    }

    /// <summary>Deletes a load pattern no load case loads (delete its own linear static case first, as ETABS does).</summary>
    public void DeleteLoadPattern(string name)
    {
        var list = List(LoadsSection, LoadPatternList, "load patterns");
        var at = DefinitionAt(list, d => d.Items?[0].Text, name, "load pattern");
        foreach (var c in List(LoadsSection, LoadCaseList, "load cases"))
            if (c.Items is { Count: > 18 } ci && ci[18].Items is { } loads && loads.Any(l => l.Field("LoadType")?.Number == 1 && l.Field("LoadName")?.Number == at))
                throw Refused($"deleting load pattern {name}, which load case {ci[0].Text} still loads");
        RemoveLast(list, at, name, "load pattern");
    }

    /// <summary>Deletes a load case no combination takes.</summary>
    public void DeleteLoadCase(string name)
    {
        var list = List(LoadsSection, LoadCaseList, "load cases");
        var at = DefinitionAt(list, d => d.Items?[0].Text, name, "load case");
        foreach (var combo in ItemsAt(LoadsSection, ComboList))
            if (combo.Items is { Count: > 6 } ci && ci[6].Items is { } loads && loads.Any(l => l.Items is { Count: > 2 } li && li[1].Number == at && li[2].Number == -1))
                throw Refused($"deleting load case {name}, which combination {ci[0].Text} takes");
        if (list[at - 1].Field("CaseIndex") is { } index && index.Number != at - 1) throw NoTemplate("a load case whose index is its place in the list");
        RemoveLast(list, at, name, "load case");
    }

    /// <summary>Deletes a combination; when it was the only one the list is written as a model that never had one keeps it
    /// (no list at all, as <see cref="AddCombination"/> finds it).</summary>
    public void DeleteCombination(string name)
    {
        var items = Model.Section(LoadsSection).Items!;
        if (items.Count <= ComboList || items[ComboList].Kind is not (Kind.List or Kind.ListNoFlag)) throw NoTemplate("the list of combinations");
        var list = items[ComboList].Items ?? throw new InvalidDataException($"The model has no combination {name}.");
        var at = DefinitionAt(list, d => d.Items?[0].Text, name, "combination");
        // A combination's loads name a combination by its place when their kind is 1 (EdbModel's LOADCOMBO).
        foreach (var combo in list)
            foreach (var load in combo.Items is { Count: > 6 } ci && ci[6].Items is { } loads ? loads : new List<Value>())
                if (load.Field("Kind")?.Number == 1 && load.Field("Case")?.Number is { } place && place >= at)
                    throw Refused(place == at ? $"deleting combination {name}, which combination {combo.Items![0].Text} takes"
                        : $"deleting combination {name} while combination {combo.Items![0].Text} takes a later combination, whose place would move; ETABS's own save of that is not read yet"); // ETABS itself
        // Before the end of the list, with no combination taking a later one: the combination goes and nothing else
        // changes (D7b of 2026-12-05, ETABS 23.2 deleting C1 of C1, C2: only C1's record left the file).
        RemoveLast(list, at, name, "combination", () => { });
        if (list.Count == 0 && items[ComboList].Kind == Kind.List) items[ComboList].Items = null;
    }

    /// <summary>A list of a section, empty where the section keeps none.</summary>
    List<Value> ItemsAt(int section, int index) =>
        Model.Section(section).Items is { } items && index < items.Count && items[index].Items is { } list ? list : new List<Value>();

    /// <summary>The definition's place in its list, from 1.</summary>
    static int DefinitionAt(List<Value> list, Func<Value, string?> nameOf, string name, string kind)
    {
        var at = list.FindIndex(d => nameOf(d) == name) + 1;
        return at > 0 ? at : throw new InvalidDataException($"The model has no {kind} {name}.");
    }

    /// <summary>Takes the definition out of its list. One before the end is taken only where <paramref name="renumber"/>
    /// moves every later place it is named by, as ETABS's own save of such a delete showed.</summary>
    void RemoveLast(List<Value> list, int at, string name, string kind, Action? renumber = null)
    {
        if (at != list.Count && renumber is not null)
        {
            list.RemoveAt(at - 1);
            renumber();
            Changed();
            return;
        }
        if (at != list.Count)
            throw Refused($"deleting {kind} {name}, number {at} of {list.Count}: a delete before the end of the list renumbers every later {kind} wherever it is named, and ETABS's own save of that is not read yet"); // ETABS itself
        list.RemoveAt(at - 1);
        Changed();
    }
}
