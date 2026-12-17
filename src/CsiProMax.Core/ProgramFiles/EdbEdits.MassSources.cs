using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Several mass sources (Define > Mass Source: Add New, Delete, Default), learnt from ETABS 23.2's own saves of tonight
/// (2026-12-14, pc-captures/tonight/results): E1 added CPM-MS3 with its mass centroid moved (field 12 on, the ratios in
/// fields 13 and 14: 0.031 and 0.047), E4 added MsSrc2 and made it the default (field 11: 1 on the default one, 0 on the
/// rest), E5 deleted it (MsSrc1 the default again). The list is section 1's item 5. The other fields are the reader's
/// (EdbModel.MassSource): 2 elements, 3 added mass, 4 loads, 5 the count, 6 the patterns from 1, 7 their factors, 8
/// lateral, 9 vertical, 10 lumped at stories.
/// </summary>
public sealed partial class EdbEdits
{
    List<Value> MassSources()
    {
        var item = Model.Section(1).Items is { Count: > 5 } s1 ? s1[5] : null;
        // SAFE 20.1 (file format 19.16) keeps one mass source, a single S_MassSource@4 record in that place, not a list
        // (safe20-RC-PN-asis.FDB: MsSrc1), the same record ETABS 23.2 keeps in its list: its values are set in place.
        if (OnlyMassSource(item)) return [item!];
        if (item is not { Kind: Kind.List or Kind.ListNoFlag }) throw NoTemplate("section 1's list of mass sources");
        return item.Items ??= [];
    }

    static bool OnlyMassSource(Value? item) => item is { Kind: not (Kind.List or Kind.ListNoFlag) } && Is(item, "S_MassSource", 4);

    bool HoldsOneMassSource => OnlyMassSource(Model.Section(1).Items is { Count: > 5 } s1 ? s1[5] : null);

    /// <summary>Sets one mass source by name: its switches, load patterns, moved centroid and whether it is the default
    /// (the others then are not).</summary>
    public void SetMassSourceNamed(string name, bool elements, bool addedMass, IReadOnlyList<(string Pattern, double Scale)> loads, bool lateral, bool vertical, bool lumped,
        bool move, double moveX, double moveY, bool isDefault)
    {
        var sources = MassSources();
        var source = sources.FirstOrDefault(s => s.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The file has no mass source {name}.");
        if (!Is(source, "S_MassSource", 4)) throw Refused($"mass source {name} of a format no save showed");
        var f = source.Items!;
        foreach (var (at, on) in new[] { (2, elements), (3, addedMass), (8, lateral), (9, vertical), (10, lumped), (12, move) }) f[at].Number = on ? 1 : 0;
        f[4].Number = loads.Count > 0 ? 1 : 0;
        f[5].Number = loads.Count;
        f[6].Items = loads.Count == 0 ? null : loads.Select(l => new Value { Kind = Kind.Int32, Number = PatternIndex(l.Pattern) }).ToList();
        f[7].Items = loads.Count == 0 ? null : loads.Select(l => DoubleValue(l.Scale)).ToList();
        // SAFE 20.1 keeps its ratios with the centroid not moved (MsSrc1: 0.05 and 0.05), so they stay as the file has them.
        if (move || !HoldsOneMassSource)
        {
            SetDouble(f[13], move ? moveX : 0);
            SetDouble(f[14], move ? moveY : 0);
        }
        if (isDefault) foreach (var s in sources) s.Items![11].Number = s == source ? 1 : 0;
        else f[11].Number = 0;
        Changed();
    }

    /// <summary>A new mass source at the end of the list, a copy of the first with its own name and GUID; its values are
    /// then set by <see cref="SetMassSourceNamed"/>.</summary>
    public void AddMassSource(string name)
    {
        if (HoldsOneMassSource) throw Refused($"a second mass source ({name}) in a file that keeps one, as SAFE 20.1's does");
        var sources = MassSources();
        if (sources.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second mass source named {name}");
        var like = sources.FirstOrDefault(s => Is(s, "S_MassSource", 4)) ?? throw NoTemplate("a mass source of format 4");
        var copy = Fresh(like);
        SetText(copy.Field("Name")!, name);
        copy.Items![11].Number = 0;
        sources.Add(copy);
        Changed();
    }

    /// <summary>Deletes a mass source that is not the default and that no load case takes its mass from.</summary>
    public void RemoveMassSource(string name)
    {
        var sources = MassSources();
        var at = sources.FindIndex(s => s.Field("Name")?.Text == name);
        if (at < 0) throw new InvalidDataException($"The file has no mass source {name}.");
        if (sources.Count == 1) throw Refused("deleting the only mass source");
        var guid = sources[at].Field("Guid")?.Text;
        if (guid is { Length: > 0 } && Model.Section(LoadsSection).All("LoadCase").Any(c => c.Items?.Any(v => v.Kind == Kind.Text && string.Equals(v.Text, guid, StringComparison.OrdinalIgnoreCase)) == true))
            throw Refused($"deleting mass source {name}, which a load case takes its mass from");
        var wasDefault = sources[at].Items![11].Number != 0;
        sources.RemoveAt(at);
        if (wasDefault) sources[0].Items![11].Number = 1;
        Changed();
    }
}
