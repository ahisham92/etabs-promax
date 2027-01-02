using static CsiProMax.ProgramFiles.RecordLayouts;
namespace CsiProMax.ProgramFiles;

/// <summary>Rebar sizes (Define > Reinforcing Bar Sizes): each a RebarProperty of a GUID, a name, field 2 (1 on every
/// size of Ahmed's run copy), the area and the diameter, in the file's units (every-command test, 2026-12-05).</summary>
public sealed partial class EdbEdits
{
    public void AddRebarSize(string name, double area, double diameter)
    {
        var bars = Model.Section(PropertiesSection).Field("Rebars")?.Items ?? throw NoTemplate("the rebar size list");
        if (bars.Any(b => b.Field("Name")?.Text == name)) throw Refused($"a second rebar size named {name}");
        var like = bars.LastOrDefault(b => Is(b, "RebarProperty", 1)) ?? throw NoTemplate("a rebar size");
        if (area <= 0 || diameter <= 0) throw Refused($"a rebar size of area {N(area)} and diameter {N(diameter)}");
        var bar = Fresh(like);
        SetText(bar.Field("Name")!, name);
        SetText(bar.Field("Guid")!, Guid.NewGuid().ToString("D"));
        SetDouble(bar.Field("Area")!, area);
        SetDouble(bar.Field("Diameter")!, diameter);
        bars.Add(bar);
        Changed();
    }

    /// <summary>Gives a rebar size another name at its own place, so that everything that names it by its place keeps it.</summary>
    public void RenameRebarSize(string name, string newName)
    {
        var bars = Model.Section(PropertiesSection).Field("Rebars")?.Items ?? throw NoTemplate("the rebar size list");
        var bar = bars.FirstOrDefault(b => b.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The file has no rebar size {name}.");
        if (bars.Any(b => b.Field("Name")?.Text == newName)) throw Refused($"a second rebar size named {newName}");
        SetText(bar.Field("Name")!, newName);
        Changed();
    }

    /// <summary>Changes a rebar size's area and diameter: the two numbers of its own record. What was drawn or worked out with
    /// the old size (a column's drawn bars) follows it where the writer keeps it.</summary>
    public void SetRebarSize(string name, double area, double diameter)
    {
        var bars = Model.Section(PropertiesSection).Field("Rebars")?.Items ?? throw NoTemplate("the rebar size list");
        var bar = bars.FirstOrDefault(b => Is(b, "RebarProperty", 1) && b.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The file has no rebar size {name}.");
        if (area <= 0 || diameter <= 0) throw Refused($"a rebar size of area {N(area)} and diameter {N(diameter)}");
        SetDouble(bar.Field("Area")!, area);
        SetDouble(bar.Field("Diameter")!, diameter);
        Changed();
    }
}
