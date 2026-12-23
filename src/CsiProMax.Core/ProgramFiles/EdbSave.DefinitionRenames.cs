using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A definition the model uses, given another name (define_material, define_frame_section, define_load_pattern... with
/// "was"). The save read it as one deleted and another added, and a definition in use is not deleted, so renaming any
/// section, material, load pattern or combination of a real model was refused; only one nothing stood on went in (Ahmed's
/// run copy and 00-base, 2026-12-23). The file names each by its place in its list and holds the name once, in its own
/// record (R08's pier label and S03's story, renamed by ETABS 23.2), so the name alone is written, first, and the rest of
/// the change is saved into that file as any other. No save of ETABS shows these kinds renamed: each is said not proven.
/// </summary>
public static partial class EdbSave
{
    internal readonly record struct DefinitionRename(string Kind, string From, string To);

    /// <summary>The definitions the Engine renamed: another name at the same place among the ones both have, with the same
    /// values, or one the file's model uses (which can't have been deleted and another put in its place).</summary>
    internal static List<DefinitionRename> DefinitionRenames(StructuralModel was, StructuralModel now, string wasText)
    {
        var found = new List<DefinitionRename>();
        var lines = new Lazy<List<List<string>>>(() => wasText.Split('\n').Select(E2kText.Tokenize).Where(t => t.Count > 2).ToList());
        static string Words(IEnumerable<List<string>> lines) => string.Join("\n", lines.Select(l => string.Join(" ", l)));
        void Kind(string kind, List<(string Name, string Words)> a, List<(string Name, string Words)> b)
        {
            var (had, has) = (a.Select(x => x.Name).ToHashSet(StringComparer.Ordinal), b.Select(x => x.Name).ToHashSet(StringComparer.Ordinal));
            for (int i = 0, j = 0; i < a.Count && j < b.Count;)
            {
                var (gone, come) = (!has.Contains(a[i].Name), !had.Contains(b[j].Name));
                if (gone && come)
                {
                    var (from, to) = (E2kText.Quote(a[i].Name), E2kText.Quote(b[j].Name));
                    // Named after its first word and own name anywhere in the file's text: in use. A group's own lines are its members.
                    if (a[i].Words.Replace(from, to) == b[j].Words || lines.Value.Any(t => t.Skip(2).Contains(from)))
                        found.Add(new(kind, a[i].Name, b[j].Name));
                    i++; j++;
                }
                else if (gone) i++;
                else if (come) j++;
                else if (a[i].Name == b[j].Name) { i++; j++; }
                else return; // another order: nothing is told by place
            }
        }
        Kind("material", was.Materials.Select(x => (x.Name, Words(x.Lines))).ToList(), now.Materials.Select(x => (x.Name, Words(x.Lines))).ToList());
        Kind("frame section", was.FrameSections.Select(x => (x.Name, Words(x.Lines))).ToList(), now.FrameSections.Select(x => (x.Name, Words(x.Lines))).ToList());
        Kind("slab or wall property", was.ShellSections.Select(x => (x.Name, Words(x.Lines))).ToList(), now.ShellSections.Select(x => (x.Name, Words(x.Lines))).ToList());
        Kind("load pattern", was.LoadPatterns.Select(x => (x.Name, x.Type + x.SelfWeight)).ToList(), now.LoadPatterns.Select(x => (x.Name, x.Type + x.SelfWeight)).ToList());
        Kind("load case", was.LoadCases.Select(x => (x.Name, Words(x.Lines))).ToList(), now.LoadCases.Select(x => (x.Name, Words(x.Lines))).ToList());
        Kind("combination", was.Combos.Select(x => (x.Name, Words(x.Lines))).ToList(), now.Combos.Select(x => (x.Name, Words(x.Lines))).ToList());
        static List<(string, string)> Groups(StructuralModel m) => GroupDefs.Groups(m).Select(g => (g.Name, string.Join(" ", g.Members))).ToList();
        Kind("group", Groups(was), Groups(now));
        foreach (var kind in new[] { "point", "line", "area" })
        {
            List<(string, string)> Springs(StructuralModel m) => PropertyDefs.Springs(m).Where(s => s.Kind == kind).Select(s => (s.Name, string.Join(" ", s.Values))).ToList();
            Kind(kind + " spring", Springs(was), Springs(now));
        }
        return found;
    }

    /// <summary>The file with those names written, and nothing else changed but its analysis results cleared; or the reason not to.</summary>
    static (byte[]? Bytes, List<string> Edits, string? Refused) WithDefinitionNames(ProgramFile file, List<DefinitionRename> renames)
    {
        var edits = new List<string>();
        try
        {
            var model = ProgramModel.Open(file);
            edits.AddRange(AnalysisResults.Clear(model).Select(line => "results cleared: " + line));
            edits.AddRange(AnalysisResults.ModelChanged(model).Select(line => "results cleared: " + line));
            var writer = new EdbEdits(model);
            foreach (var r in renames)
            {
                writer.RenameDefinition(r.Kind, r.From, r.To);
                edits.Add($"rename {r.Kind} {r.From} to {r.To}{NotProvenMark}");
            }
            return (model.Write(), edits, null);
        }
        catch (Exception e) when (e is InvalidDataException or InvalidOperationException or NotSupportedException) { return (null, edits, e.Message); }
    }

    /// <summary>A save whose change holds such renames: the names first, then the rest into the file with them. Null when
    /// there is none, so the save goes on as it was.</summary>
    static Result? SaveRenamed(ProgramFile file, string source, StructuralModel before, string beforeText, StructuralModel target, string output, byte[]? shapes)
    {
        if (!file.Program.StartsWith("ETABS", StringComparison.Ordinal)) return null; // ETABS itself
        var renames = DefinitionRenames(before, target, beforeText);
        if (renames.Count == 0) return null;
        var (bytes, edits, no) = WithDefinitionNames(file, renames);
        if (bytes is null) return new Result(false, edits, [no!]);
        var named = Path.Combine(Path.GetTempPath(), "cpm-names-" + Guid.NewGuid().ToString("N") + Path.GetExtension(source));
        try
        {
            File.WriteAllBytes(named, bytes);
            var rest = Save(named, target, output, shapes);
            if (rest.Refused.Count > 0) return rest with { Edits = [.. edits, .. rest.Edits] };
            if (!rest.Written)
            {
                // The names were the whole change, and the file with them read back as the Engine's model.
                var temp = output + ".writing";
                File.WriteAllBytes(temp, bytes);
                File.Move(temp, output, overwrite: true);
                rest = rest with { Written = true, Saved = EdbModel.Read(ProgramFile.Read(bytes)) };
                TakeColumnBars(rest.Saved, ColumnBarNames(ProgramModel.Open(ProgramFile.Read(bytes)).Section(2)));
            }
            return rest with { Edits = [.. edits, .. rest.Edits.Where(e => !edits.Contains(e))] };
        }
        finally { File.Delete(named); }
    }
}
