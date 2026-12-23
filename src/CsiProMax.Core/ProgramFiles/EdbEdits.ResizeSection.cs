using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

public sealed partial class EdbEdits
{
    /// <summary>
    /// Another size for a concrete rectangle the file has (a new SAFE model's ConcCol, 400 mm where SAFE's own is 18 in,
    /// Ahmed 2026-12-23). The record is the one a new section of that size gets (<see cref="AddFrameSection"/>), put in the
    /// old one's place under its name, GUID and colour, so every object, group and design record that points to the place
    /// still finds it. <paramref name="like"/> is the section itself, or another rectangle where the program has only
    /// rough values for it (<see cref="HasOutline"/>).
    /// </summary>
    public void ResizeFrameSection(string name, string like, double depth, double width)
    {
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        var at = sections.FindIndex(s => s.Field("Name")?.Text == name);
        if (at < 0) throw new InvalidDataException($"The model has no frame section {name}.");
        var stand = "CPM~" + name;
        AddFrameSection(stand, like, depth, width);
        var made = sections[^1];
        sections.RemoveAt(sections.Count - 1);
        var old = sections[at];
        SetText(made.Field("Name")!, name);
        if (old.Field("Guid") is { } id && made.Field("Guid") is { } mine) SetText(mine, id.Text);
        if (old.Field("Color") is { } colour) made.Field("Color")!.Number = colour.Number;
        sections[at] = made;
        Changed();
    }
}
