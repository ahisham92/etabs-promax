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
    public void DeleteRebarSize(string name) =>
        DeleteLastOf(Model.Section(PropertiesSection).Field("Rebars")?.Items ?? throw NoTemplate("the rebar size list"), name, "rebar size");

    public void DeleteTendonSection(string name) => DeleteLastOf(PropertyList("Tendons", "the tendon section list"), name, "tendon section");

    public void DeleteLinkProperty(string name) => DeleteLastOf(PropertyList("Links", "the link property list"), name, "link property");

    public void DeleteFunction(string name) => DeleteLastOf(FunctionRecords(), name, "function");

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
