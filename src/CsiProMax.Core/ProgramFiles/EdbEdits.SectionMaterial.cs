using static CsiProMax.ProgramFiles.RecordLayouts;
namespace CsiProMax.ProgramFiles;

/// <summary>
/// A section's material, for a new section in a material that has no section of its own yet (the Engine's add_section
/// right after add_concrete, every-command test on Ahmed's run copy 2026-12-05). A frame section keeps its material as
/// field 6 and a slab or wall property as field 3, both the material's place in the material list from 1 (as the reader,
/// EdbModel, reads them).
/// </summary>
public sealed partial class EdbEdits
{
    const int FrameSectionMaterial = 6, ShellPropertyMaterial = 3, ConcreteType = 2, RebarType = 6, TendonType = 7;

    /// <summary>The material's place in the list from 1, and its type (2 concrete).</summary>
    (int Number, long Type) MaterialOf(string material)
    {
        var materials = Model.Section(PropertiesSection).Field("Materials")?.Items ?? throw NoTemplate("the material list");
        var at = materials.FindIndex(m => m.Field("Name")?.Text == material);
        if (at < 0) throw new InvalidDataException($"The model has no material {material}.");
        return (at + 1, materials[at].Field("Type")?.Number ?? 0);
    }

    /// <summary>Gives a concrete frame section, or a slab or wall property, another concrete material.</summary>
    public void SetSectionMaterial(string section, string material, bool frame)
    {
        var (number, type) = MaterialOf(material);
        if (type != ConcreteType && !(frame && type == SteelType)) throw Refused($"section {section} in {material}, which is not a concrete{(frame ? " or a steel" : "; concrete sections are proven")}");
        var list = Model.Section(PropertiesSection).Field(frame ? "FrameSections" : "Shells")?.Items ?? throw NoTemplate(frame ? "the frame section list" : "the slab and wall property list");
        var record = list.FirstOrDefault(s => s.Field("Name")?.Text == section) ?? throw new InvalidDataException($"The model has no section {section}.");
        var field = record.Items![frame ? FrameSectionMaterial : ShellPropertyMaterial];
        var wasType = field.Number > 0 ? MaterialTypeAt((int)field.Number) : 0;
        if (wasType != type) throw Refused($"section {section}, whose material is not a {(type == SteelType ? "steel" : "concrete")}");
        field.Number = number;
        // SAFE 20.1 also names the material on the section's outline (field 0 of its polygon: 5 for CPM-C40 on CPM-B1,
        // Ehab 2026-12-06).
        if (frame && IsSafe20)
            foreach (var polygon in record.Field("Polygons")?.Items ?? []) polygon.Items![0].Number = number;
        Changed();
    }

    long MaterialTypeAt(int oneBased)
    {
        var materials = Model.Section(PropertiesSection).Field("Materials")!.Items!;
        return oneBased >= 1 && oneBased <= materials.Count ? materials[oneBased - 1].Field("Type")?.Number ?? 0 : 0;
    }
}
