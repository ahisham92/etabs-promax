namespace CsiProMax.ProgramFiles;

/// <summary>
/// SAFE's definitions renamed in place (EdbSave.SafeRenames.cs): the Name of each record, and nothing else of it. All of
/// them at once, so two definitions can swap names. Every place in SAFE 20.1's and 22.7's files that uses one of these
/// definitions has its place in the list, not its name (looked for in every text of both real files, 2026-12-23), but for
/// the two materials the Autodesk exchange settings of SAFE 22.7 name, which follow.
/// </summary>
public sealed partial class EdbEdits
{
    internal void RenameDefinitions(IReadOnlyList<EdbSave.SafeRename> renames)
    {
        if (!IsSafe20 && !IsSafe227) throw Refused("renaming a definition in place in a file other than SAFE 20.1's or 22.7's");
        foreach (var kind in renames.GroupBy(r => r.Kind))
        {
            var list = kind.Key switch
            {
                "material" => PropertyList("Materials", "the material list"),
                "frame section" => PropertyList("FrameSections", "the frame section list"),
                "slab or wall property" => PropertyList("Shells", "the slab and wall property list"),
                "tendon section" => PropertyList("Tendons", "the tendon section list"),
                "point spring" => PropertyList("PointSprings", "the point spring list"),
                "line spring" => PropertyList("Unknown8", "the line spring list"),
                "area spring" => PropertyList("AreaSprings", "the area spring list"),
                "load pattern" => List(LoadsSection, LoadPatternList, "load patterns"),
                "load case" => List(LoadsSection, LoadCaseList, "load cases"),
                "combination" => List(LoadsSection, ComboList, "combinations"),
                _ => throw Refused($"renaming a {kind.Key}"),
            };
            var records = kind.Select(r => (r.From, r.To, Record: list.SingleOrDefault(x => x.Field("Name")?.Text == r.From) ?? throw new InvalidDataException($"The model has no {r.Kind} {r.From}."))).ToList();
            foreach (var (from, to, _) in records)
                if (string.IsNullOrWhiteSpace(to) || records.Count(r => string.Equals(r.To, to, StringComparison.OrdinalIgnoreCase)) > 1
                    || list.Any(x => string.Equals(x.Field("Name")?.Text, to, StringComparison.OrdinalIgnoreCase) && !records.Any(r => ReferenceEquals(r.Record, x))))
                    throw Refused($"renaming {kind.Key} {from} to {to}: that name is empty or another one has it");
            foreach (var (_, to, record) in records) SetText(record.Field("Name")!, to);
            if (kind.Key == "material")
                for (var s = 1; s <= Model.SectionCount; s++)
                    foreach (var exchange in Model.Section(s).All("AutoDeskModel"))
                        foreach (var word in new[] { "Material", "Concrete" })
                            if (exchange.Field(word) is { Kind: RecordLayouts.Kind.Text } named && records.Find(r => r.From == named.Text) is { Record: not null } hit) SetText(named, hit.To);
        }
        Changed();
    }
}
