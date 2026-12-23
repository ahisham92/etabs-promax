using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A definition the file has, changed by making it anew (2026-12-23: 139 of 212 single changes were refused, most of them a
/// change to a load case, link, spring or section the model already had, for which the writer had only the step that adds one).
/// The writer adds the new one at the end of its list under a passing name; it then takes the old one's place, name and GUID.
/// Everything in the file names a definition by its place in the list, so whatever used the old one uses the new one.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>The passing name a changed definition is made under before it takes the old one's place.</summary>
    internal static string Passing(string name) => "CPM~" + name;

    /// <summary>Puts the last record of <paramref name="list"/>, made under <see cref="Passing"/>, in the place of <paramref name="name"/>.
    /// The caller says which words the new record lost, if the old one had any the writer does not set.</summary>
    internal void PutInPlaceOf(List<Value> list, string name, string kind)
    {
        var at = DefinitionAt(list, d => d.Field("Name")?.Text, name, kind) - 1;
        var (old, made) = (list[at], list[^1]);
        if (made == old || made.Field("Name")?.Text != Passing(name)) throw NoTemplate($"the changed {kind} {name} at the end of its list");
        SetText(made.Field("Name")!, name);
        if (old.Field("Guid") is { } guid && made.Field("Guid") is { } own && guid.Kind == own.Kind) { if (guid.Kind == Kind.Text) SetText(own, guid.Text); else own.Bytes = guid.Bytes is { } b ? [.. b] : own.Bytes; }
        list.RemoveAt(list.Count - 1);
        list[at] = made;
        Changed();
    }
}
