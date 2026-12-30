using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A definition the model uses, given another name (define_material, define_frame_section, define_load_pattern... with
/// "was"). The save read it as one deleted and another added, and a definition in use is not deleted, so renaming any
/// section, material, load pattern or combination of a real model was refused; only one nothing stood on went in (Ahmed's
/// run copy and 00-base, 2026-12-23). The file names each by its place in its list and holds the name once, in its own
/// record (R08's pier label and S03's story, renamed by ETABS 23.2), so the name alone is written, first, and the rest of
/// the change is saved into that file as any other. ETABS 23.2's own renames (RN1 and RN5 of 2026-12-23: a material, a frame
/// section, a slab, a load pattern, a load case, a combination, a group, a diaphragm and a line spring, each in use) changed
/// that name and nothing else; a point or area spring's is said not proven.
/// </summary>
public static partial class EdbSave
{
    /// <summary><paramref name="Grade"/>: a material whose grade was its name takes the new one as its grade too.</summary>
    internal readonly record struct DefinitionRename(string Kind, string From, string To, bool Grade = false);

    /// <summary>The definitions the Engine renamed: another name at the same place among the ones both have, with the same
    /// values, or one whose users now name the other. Only being used was not enough: seismic pattern CPM-EQ deleted and
    /// temperature pattern CPM-TEMP added before one save stand at the same place too (40 commands of the run copy in one
    /// save, 2026-12-23).</summary>
    internal static List<DefinitionRename> DefinitionRenames(StructuralModel was, StructuralModel now)
    {
        var found = new List<(DefinitionRename Rename, bool Same)>();
        static string Words(IEnumerable<List<string>> lines) => string.Join("\n", lines.Select(l => string.Join(" ", l)));
        // Word by word: the same, or the old name and the new. A library section's SHAPE is its old name and stays (W14X500 of 00-base), and
        // a case renamed alone still loads the pattern of its old name (2026-12-30).
        static bool SameBut(string a, string b, string from, string to)
        {
            if (a.Replace(from, to) == b) return true;
            var (p, q) = (E2kText.Tokenize(a.Replace('\n', ' ')), E2kText.Tokenize(b.Replace('\n', ' ')));
            // A number that went through other units and back is the same number (1.1699999999999998E-05 and 1.17E-05).
            static bool Number(string x, string y) => E2kText.TryNumber(x, out var u) && E2kText.TryNumber(y, out var v) && Math.Abs(u - v) <= 1e-12 * Math.Max(Math.Abs(u), Math.Abs(v));
            return p.Count == q.Count && !p.Where((w, i) => w != q[i] && !(w == from && q[i] == to) && !Number(w, q[i])).Any();
        }
        void Kind(string kind, List<(string Name, string Words)> a, List<(string Name, string Words)> b)
        {
            var (had, has) = (a.Select(x => x.Name).ToHashSet(StringComparer.Ordinal), b.Select(x => x.Name).ToHashSet(StringComparer.Ordinal));
            for (int i = 0, j = 0; i < a.Count && j < b.Count;)
            {
                var (gone, come) = (!has.Contains(a[i].Name), !had.Contains(b[j].Name));
                if (gone && come)
                {
                    var (from, to) = (E2kText.Quote(a[i].Name), E2kText.Quote(b[j].Name));
                    found.Add((new(kind, a[i].Name, b[j].Name, kind == "material" && now.Materials.Find(x => x.Name == b[j].Name)?.Get("GRADE") == b[j].Name), SameBut(a[i].Words, b[j].Words, from, to)));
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
        Kind("tendon section", SlabDefs.TendonSectionList(was).Select(t => (t.Name, t.Material + t.StrandArea)).ToList(), SlabDefs.TendonSectionList(now).Select(t => (t.Name, t.Material + t.StrandArea)).ToList());
        static List<(string, string)> Groups(StructuralModel m) => GroupDefs.Groups(m).Select(g => (g.Name, string.Join(" ", g.Members))).ToList();
        Kind("group", Groups(was), Groups(now));
        Kind("diaphragm", was.Diaphragms.Select(d => (d.Name, d.Type + string.Join(" ", d.Extra))).ToList(), now.Diaphragms.Select(d => (d.Name, d.Type + string.Join(" ", d.Extra))).ToList());
        foreach (var kind in new[] { "point", "line", "area" })
        {
            List<(string, string)> Springs(StructuralModel m) => PropertyDefs.Springs(m).Where(s => s.Kind == kind).Select(s => (s.Name, string.Join(" ", s.Values))).ToList();
            Kind(kind + " spring", Springs(was), Springs(now));
        }
        if (found.Count == 0) return [];
        // A user names it after the line's first word and own name; the same line stands in the Engine's text with the new
        // name (and any other definition of the line renamed in the same save, a section and its material).
        var (had, has) = (Lines(was), Lines(now).Select(l => string.Join(" ", l)).ToHashSet(StringComparer.Ordinal));
        var patterns = found.Where(f => f.Rename.Kind == "load pattern" && Follows(f.Rename, f.Same)).Select(f => (f.Rename.From, f.Rename.To)).ToHashSet();
        return [.. found.Where(f => f.Rename.Kind switch
        {
            "load pattern" => patterns.Contains((f.Rename.From, f.Rename.To)),
            // A pattern's own case goes with it: renamed when the pattern is, and otherwise deleted with it.
            "load case" when was.LoadPatterns.Exists(p => p.Name == f.Rename.From) && !now.LoadPatterns.Exists(p => p.Name == f.Rename.From) => patterns.Contains((f.Rename.From, f.Rename.To)),
            _ => f.Same || Follows(f.Rename, true),
        }).Select(f => f.Rename)];

        static List<List<string>> Lines(StructuralModel m) => E2kWriter.Write(m).Split('\n').Select(E2kText.Tokenize).Where(t => t.Count > 2).ToList();
        // A material's own line may say its name again as its grade: that is no user of it (define_material on 00-base).
        // A new pattern's own case loads it as the old one's did, so that case says nothing when the patterns are unlike.
        bool Follows(DefinitionRename r, bool ownCase)
        {
            var (from, to) = (E2kText.Quote(r.From), E2kText.Quote(r.To));
            var all = found.Select(f => f.Rename).Where(x => x.From != r.From).GroupBy(x => E2kText.Quote(x.From)).ToDictionary(g => g.Key, g => E2kText.Quote(g.First().To));
            return had.Where(t => t.Skip(2).Contains(from) && !(t[0] == "MATERIAL" && t[1] == from) && (ownCase || !(t[0] == "LOADCASE" && t[1] == from))).Any(t =>
                has.Contains(string.Join(" ", t.Select(w => w == from ? to : w))) || t[1] == from && has.Contains(string.Join(" ", t.Select((w, i) => i > 1 && w == from ? to : w))) || has.Contains(string.Join(" ", t.Select(w => w == from ? to : all.GetValueOrDefault(w, w)))));
        }
    }

    /// <summary>The file with those names written, and nothing else changed but its analysis results cleared; or the reason not to.</summary>
    static (byte[]? Bytes, List<string> Edits, string? Refused, IReadOnlyList<string> Unproven) WithDefinitionNames(ProgramFile file, List<DefinitionRename> renames)
    {
        var edits = new List<string>();
        try
        {
            var model = ProgramModel.Open(file);
            edits.AddRange(AnalysisResults.Clear(model).Select(line => "results cleared: " + line));
            edits.AddRange(AnalysisResults.ModelChanged(model).Select(line => "results cleared: " + line));
            var writer = new EdbEdits(model);
            writer.AboutToRename(renames.Select(r => r.From));
            foreach (var r in renames)
            {
                writer.RenameDefinition(r.Kind, r.From, r.To, r.Grade);
                edits.Add($"rename {r.Kind} {r.From} to {r.To}");
            }
            return (model.Write(), edits, null, writer.Unproven);
        }
        catch (Exception e) when (e is InvalidDataException or InvalidOperationException or NotSupportedException) { return (null, edits, e.Message, []); }
    }

    /// <summary>A save whose change holds such renames: the names first, then the rest into the file with them. Null when
    /// there is none, so the save goes on as it was.</summary>
    static Result? SaveRenamed(ProgramFile file, string source, StructuralModel before, StructuralModel target, string output, byte[]? shapes)
    {
        if (!file.Program.StartsWith("ETABS", StringComparison.Ordinal)) return null; // ETABS itself
        var renames = DefinitionRenames(before, target);
        if (renames.Count == 0) return null;
        var (bytes, edits, no, unproven) = WithDefinitionNames(file, renames);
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
            return rest with { Edits = [.. edits, .. rest.Edits.Where(e => !edits.Contains(e))], Unproven = [.. unproven, .. (rest.Unproven ?? []).Except(unproven)] };
        }
        finally { File.Delete(named); }
    }
}
