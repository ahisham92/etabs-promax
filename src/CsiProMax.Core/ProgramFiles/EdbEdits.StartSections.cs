using Kind = CsiProMax.ProgramFiles.RecordLayouts.Kind;
using Value = CsiProMax.ProgramFiles.Value;

namespace CsiProMax.ProgramFiles;

public sealed partial class EdbEdits
{
    /// <summary>ETABS's own ConcCol or ConcBm (Seeds/records-etabs.txt, ETABS 23.2's default model in inches) put in the file in its units, with the
    /// file's own materials: what a new concrete section is copied from in a file with no concrete rectangle (EdbSave.StartSections.cs).</summary>
    public void AddStartSection(string name, string material, double depth, double width, string key, IReadOnlyDictionary<string, string> bars)
    {
        var sections = Model.Section(PropertiesSection).Field("FrameSections") ?? throw NoTemplate("the frame section list");
        if (sections.Items is null) Model.Started(sections);
        var seed = Fresh(SeedRecord("FrameSection@19", key));
        // The concrete by its name where the file has it yet, else the first one added in this save.
        var materials = Model.Section(PropertiesSection).Field("Materials")!.Items!;
        var at = materials.FindIndex(m => m.Field("Name")?.Text == material) + 1;
        if (at == 0) at = materials.FindIndex(m => MaterialTypeAt(materials.IndexOf(m) + 1) == ConcreteType) + 1;
        if (at == 0) throw NoTemplate("a concrete material");
        seed.Items![FrameSectionMaterial].Number = at;
        foreach (var polygon in seed.Field("Polygons")?.Items ?? []) polygon.Items![0].Number = at;
        // Its other sizes in inches, which a rectangle has no use for.
        var inch = depth / seed.Items[12].Double;
        foreach (var k in new[] { 14, 15, 16, 18 }) SetDouble(seed.Items[k], seed.Items[k].Double * inch);
        // ETABS 20 and 21 (formats 14 and 15) have no list of a joist's loads before the concrete design parts: one byte, always 0.
        if (Model.WrittenFormat("FrameSection", 19) is <= 15 && seed.Items.FindIndex(v => v.Kind == Kind.List && v.Name == "JoistCapacities") is > 0 and var joist
            && seed.Items[joist - 1] is { Kind: Kind.List, Items: not null } loads && loads.Items.TrueForAll(v => v.Double == 0)) loads.Items = null;
        SetText(seed.Items[0], name + " ");
        sections.Items!.Add(seed);
        AddFrameSection(name, name + " ", depth, width);
        sections.Items.Remove(seed);
        SetConcreteRebar(name, bars);
        Changed();
    }
}
