using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

public sealed partial class EdbEdits
{
    /// <summary>Puts a frame section made under its passing name in the place of the one it stands for, under that one's name, GUID
    /// and colour (EdbSave.SectionChanges.cs), wherever in the list it stands: nothing names it by place yet.</summary>
    internal void PutSectionInPlace(string name)
    {
        var sections = Model.Section(PropertiesSection).Field("FrameSections")?.Items ?? throw NoTemplate("the frame section list");
        var made = sections.FirstOrDefault(s => s.Field("Name")?.Text == Passing(name)) ?? throw NoTemplate($"the changed frame section {name}");
        sections.Remove(made);
        sections.Add(made);
        var stood = sections.FirstOrDefault(s => s.Field("Name")?.Text == name);
        var colour = stood?.Field("Color")?.Number;
        var list = made.Field("Shape")?.Number == AutoSelectShape || stood?.Field("Shape")?.Number == AutoSelectShape;
        var (drawn, was) = (DrawingPlace(made), stood is null ? 0 : DrawingPlace(stood));
        PutInPlaceOf(sections, name, "frame section");
        // Its drawing has the section's name, and the one it had goes (a section made a drawn one, or drawn anew, read back as Shape13: 2026-12-30).
        if (Model.Section(PropertiesSection).Field("SDSections")?.Items is { } drawings)
        {
            if (drawn > 0 && drawn <= drawings.Count && drawings[drawn - 1].Field("Name") is { } label) SetText(label, name);
            if (was > 0 && was <= drawings.Count) RemoveDrawing(was);
        }
        if (colour is { } c && made.Field("Color") is { } own) own.Number = c;
        if (list) GiveSectionAgain(name);
        for (var k = 0; k < unproven.Count; k++) unproven[k] = unproven[k].Replace(Passing(name), name, StringComparison.Ordinal);
    }

    static List<Value>? NotionalOf(ProgramModel model, string name, bool frame) =>
        model.Section(PropertiesSection).Field(frame ? "FrameSections" : "Shells")?.Items?.FirstOrDefault(s => s.Field("Name")?.Text == name)?.Field("TimeDependent")?.Items is { Count: > 3 } t ? t : null;

    /// <summary>The factor on the automatic notional size: the number after the user's value, 1 in every file seen.</summary>
    internal static double? NotionalFactorOf(ProgramModel model, string name, bool frame) => NotionalOf(model, name, frame)?[2].Double;

    internal void SetNotionalFactor(string name, bool frame, double factor)
    {
        SetDouble((NotionalOf(Model, name, frame) ?? throw NoTemplate($"the notional size of {name}"))[2], factor);
        Changed();
    }

    /// <summary>A section's or slab's notional size: the user's value, or null for the program's own (the flag 0).</summary>
    internal void SetNotionalSize(string name, bool frame, double? value)
    {
        var t = NotionalOf(Model, name, frame) ?? throw NoTemplate($"the notional size of {name}");
        t[0].Number = value is null ? 0 : 1;
        // The user's own size is the fourth value; the second stays the program's automatic one (Z40 of NPZ, ETABS 23.2, 2026-12-31).
        if (value is { } v) SetDouble(t[3].Kind == Kind.Double ? t[3] : t[1], v);
        Changed();
    }
}
