using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Definitions given other names (Rename Many in the Engine Commands, or one in its own form), as the first steps of a .SDB save (Ahmed
/// 2026-12-30). SAP2000 names a definition by its place in its list and holds the name once, so the name alone is written. Renaming
/// many at once was refused before: each was told by its rows, and a material, its sections and their loads name each other, so none was the same.
/// </summary>
public static partial class SdbSave
{
    static readonly (NameKind Kind, string Word, string List)[] DefinitionLists =
    [
        (NameKind.Material, "material", "Materials"), (NameKind.Frame, "frame section", "FrameSections"), (NameKind.Shell, "area section", "ShellSections"), (NameKind.Tendon, "tendon section", "TendonSections"), (NameKind.Cable, "cable section", "CableSections"),
        (NameKind.Solid, "solid property", "SolidProperties"), (NameKind.Pattern, "load pattern", "LoadPatterns"), (NameKind.Case, "load case", "LoadCases"), (NameKind.Combo, "combination", "Combinations"), (NameKind.Group, "group", "Groups"),
        (NameKind.Function, "function", "Functions"),
    ];

    /// <summary>A save whose change holds such names: they are written first, and then the rest into the file with them, as in an .EDB
    /// (EdbSave.DefinitionRenames.cs). Null when there is none, so the save goes on as it was.</summary>
    static Result? SaveRenamed(ProgramFile file, StructuralModel opened, string source, StructuralModel target, string output, byte[]? shapes)
    {
        var maps = ModelCompare.GivenNames(opened, target).Where(x => DefinitionLists.Any(l => l.Kind == x.Key)).ToDictionary(x => x.Key, x => x.Value);
        if (maps.Count == 0) return null;
        var (edits, title) = (new List<string>(), Path.GetFileNameWithoutExtension(source));
        byte[] bytes;
        IReadOnlyList<string> unproven;
        try
        {
            var model = ProgramModel.Open(file);
            var writer = new SdbEdits(model);
            foreach (var (kind, word, list) in DefinitionLists)
                foreach (var (from, to) in maps.GetValueOrDefault(kind) ?? [])
                {
                    edits.Add($"rename {word} {from} to {to}");
                    switch (kind)
                    {
                        case NameKind.Material: writer.RenameMaterial(from, to); break;
                        case NameKind.Pattern: writer.RenameLoadPattern(from, to); break;
                        case NameKind.Case: writer.RenameLoadCase(from, to); break;
                        case NameKind.Function: writer.RenameFunction(from, to); break;
                        default: writer.RenameInPlace(word, list, from, to); break;
                    }
                }
            edits.AddRange(writer.ClearResults().Select(line => "results cleared: " + line));
            (bytes, unproven) = (model.Write(), writer.Unproven);
        }
        // One the file does not take by its name alone is left to the rest of the save, which says what stops it.
        catch (Exception e) when (e is InvalidDataException or InvalidOperationException or ArgumentException or NotSupportedException or KeyNotFoundException) { return null; }

        var named = ProgramFile.Read(bytes);
        var back = Open(named, title);
        // The model keeps the file's own tables and is written as they are but for its changes: from here on, those of the file with the names.
        var wanted = ModelFile.FromJson(ModelFile.ToJson(target));
        wanted.Source = back.Source;
        if (ModelCompare.GivenNames(back, wanted).Count > 0) return null; // a name did not go in
        var rest = Save(named, back, Tables(back), source, wanted, output, shapes);
        if (rest.Refused.Count > 0) return rest with { Edits = [.. edits, .. rest.Edits] };
        if (!rest.Written)
        {
            // The names were the whole change, and the file with them read back as the Engine's model.
            var temp = output + ".writing";
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, output, overwrite: true);
            rest = rest with { Written = true, Saved = back };
        }
        return rest with { Edits = [.. edits, .. rest.Edits.Where(e => !edits.Contains(e))], NotProven = [.. unproven, .. rest.NotProven.Except(unproven)] };
    }
}
