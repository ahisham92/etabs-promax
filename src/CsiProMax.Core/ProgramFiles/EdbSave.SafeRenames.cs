using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A definition renamed while something uses it, in SAFE 20.1's and 22.7's own file (a slab property or a column's
/// section renamed with "was" was refused as "delete shell property ..." on both programs' real files, 2026-12-23).
/// SAFE names a definition by its place in its list, so a rename is the record's Name alone, its GUID and place kept, as
/// SAFE 20.1's own Group Definitions form renamed a group (group-rename-form.FDB, 2026-12-15) and as ETABS's stories and
/// grid systems are renamed. The file is renamed first and the rest of the save starts from the renamed file, so a size
/// changed in the same save, or the old name given to a new definition, is an ordinary change after it; the read-back
/// proves the whole. No save of SAFE's own shows one of these renames, so the save says it is not proven.
/// </summary>
public static partial class EdbSave
{
    /// <summary>One definition renamed: its kind in the refusals' own words, the file's name and the Engine's.</summary>
    internal sealed record SafeRename(string Kind, string From, string To)
    {
        public string What => $"rename {Kind} {From} to {To}";
    }

    /// <summary>The definitions a SAFE file and the Engine have, by kind, in list order: the name and what it
    /// holds without its name.</summary>
    static IEnumerable<(string Kind, List<(string Name, string Holds)> List)> SafeDefinitions(StructuralModel m)
    {
        static string Said(IEnumerable<List<string>> lines) => string.Join("\n", lines.Select(l => string.Join(" ", l)));
        yield return ("material", [.. m.Materials.Select(x => (x.Name, x.Type + "\n" + Said(x.Lines)))]);
        yield return ("frame section", [.. m.FrameSections.Select(x => (x.Name, Said(x.Lines)))]);
        yield return ("slab or wall property", [.. m.ShellSections.Select(x => (x.Name, Said(x.Lines)))]);
        yield return ("load pattern", [.. m.LoadPatterns.Select(x => (x.Name, x.Type))]);
        yield return ("load case", [.. m.LoadCases.Select(x => (x.Name, AnalysisDefs.CaseType(x) ?? ""))]);
        yield return ("combination", [.. m.Combos.Select(x => (x.Name, Said(x.Lines)))]);
        yield return ("tendon section", [.. SlabDefs.TendonSectionList(m).Select(x => (x.Name, x.Material + " " + E2kText.Number(x.StrandArea)))]);
        foreach (var kind in new[] { "point", "line", "area" })
            yield return ($"{kind} spring", [.. PropertyDefs.Springs(m).Where(x => x.Kind == kind).Select(x => (x.Name, string.Join(" ", x.Values.OrderBy(v => v.Key, StringComparer.Ordinal).Select(v => v.Key + " " + E2kText.Number(v.Value)))))]);
    }

    /// <summary>The definitions the Engine renamed. A name only the file has and one only the Engine has are one renamed when
    /// they stand between the same neighbours, or when they are the only two of their kind (a tool that takes a property
    /// off and puts it at the end). A name another definition took over (two names swapped, the old name given to a new
    /// one) shows by the places: every other definition is where it was.</summary>
    static List<SafeRename> SafeRenames(StructuralModel was, StructuralModel now)
    {
        var found = new List<SafeRename>();
        foreach (var ((kind, a), (_, b)) in SafeDefinitions(was).Zip(SafeDefinitions(now)))
        {
            var (old, made) = (a.Select(x => x.Name).ToHashSet(StringComparer.Ordinal), b.Select(x => x.Name).ToHashSet(StringComparer.Ordinal));
            if (old.SetEquals(made) && a.Select(x => x.Name).SequenceEqual(b.Select(x => x.Name))) continue;
            // By place: each of the file's definitions still at its place under the name it had, or under another. Load patterns, cases
            // and combinations have an order the engineer sets, so there only a new name counts.
            var misplaced = b.Count < a.Count ? [] : Enumerable.Range(0, a.Count).Where(i => a[i].Name != b[i].Name).ToList();
            var ordered = kind is "load pattern" or "load case" or "combination";
            // A definition that still holds the same under its own name was not renamed: another one was put in before it
            // (a new tendon section above Tendon1 was saved as Tendon1 renamed and changed, 2026-12-23).
            bool Kept(int i) => a[i].Holds != b[i].Holds && b.Exists(x => x == a[i]);
            if (misplaced.Count > 0 && !misplaced.Exists(Kept) && misplaced.All(i => !old.Contains(b[i].Name) || !ordered && a[i].Holds == b[i].Holds))
            { found.AddRange(misplaced.Select(i => new SafeRename(kind, a[i].Name, b[i].Name))); continue; }
            var (gone, come) = (a.Where(x => !made.Contains(x.Name)).ToList(), b.Where(x => !old.Contains(x.Name)).ToList());
            if (gone.Count == 1 && come.Count == 1) { found.Add(new(kind, gone[0].Name, come[0].Name)); continue; }
            // Several gone or new: between the same two neighbours, one for one.
            Dictionary<string, List<string>> Between(List<(string Name, string Holds)> list, HashSet<string> other)
            {
                var (runs, last) = (new Dictionary<string, List<string>>(StringComparer.Ordinal), "");
                foreach (var (name, _) in list)
                    if (other.Contains(name)) last = name;
                    else (runs.TryGetValue(last, out var run) ? run : runs[last] = []).Add(name);
                return runs;
            }
            var after = Between(b, old);
            foreach (var (last, run) in Between(a, made))
                if (after.TryGetValue(last, out var names) && names.Count >= run.Count) found.AddRange(run.Zip(names, (f, t) => new SafeRename(kind, f, t)));
        }
        return found;
    }

    /// <summary>The save with SAFE's definitions renamed in place first. Only what is refused so goes the ordinary way (a definition
    /// taken off and another made of another kind); refused both ways, the refusal says which rename could not be written.</summary>
    static Result SaveWithRenames(ProgramFile file, StructuralModel target, string output, byte[]? shapes)
    {
        var read = EdbModel.E2kWithNames(file);
        var renames = SafeRenames(E2kReader.Read(read.Text), target);
        if (renames.Count == 0) return Save(file, target, output, shapes, [], read);
        var said = string.Join(", ", renames.Select(r => r.What));
        List<string> refused;
        try
        {
            var model = ProgramModel.Open(file);
            new EdbEdits(model).RenameDefinitions(renames);
            var inPlace = Save(ProgramFile.Read(model.Write()), target, output, shapes, renames);
            if (inPlace.Refused.Count == 0) return inPlace;
            refused = [$"{said}: a new name is written in place, but not together with the rest of this save, which is refused", .. inPlace.Refused];
        }
        catch (Exception e) when (e is InvalidDataException or InvalidOperationException or ArgumentException or NotSupportedException) { refused = [$"{said}: {e.Message}"]; }
        var ordinary = Save(file, target, output, shapes, [], read);
        return ordinary.Refused.Count == 0 ? ordinary : new Result(false, ordinary.Edits, refused);
    }
}
