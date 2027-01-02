using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A frame section the file has, changed in its form (Define > Frame Sections > Modify/Show), for ETABS and SAFE alike:
/// another shape, a steel section's sizes, its material, its stiffness modifiers and its notional size. The writer had only a
/// concrete rectangle's size and material (single-change test of 2026-12-23: a modifier alone was refused). A section of
/// another shape or size is planned as a new one under a passing name, by the same steps a new section takes, and then
/// takes the old one's place, so what uses it still finds it.
/// </summary>
public static partial class EdbSave
{
    const string NotionalWord = "NOTIONALUSERVALUE";

    /// <summary>A wall's automatic rigid zone in ETABS's own word (GP8, 2026-12-23): "Yes", or no word. SAFE's walls keep it in the
    /// same place: its own table has the field, and 23 walls of Ahmed's Model-A 061520 have it on.</summary>
    const string RigidZoneWord = "AUTORIGIDZONEAREA";

    /// <summary>A rectangle of ETABS made a beam or a column: its record is made anew from a section of that kind (SAFE turns its own, SetSafeSectionType).</summary>
    static bool OtherKind(StructuralModel was, StructuralModel now, string name, bool safe) =>
        !safe && DefineTables.Rebar(was, name)?.GetValueOrDefault("TYPE") is { } old && DefineTables.Rebar(now, name)?.GetValueOrDefault("TYPE") is { } made && old != made;

    static bool SafeOrRectangle(FrameSection now, FrameSection old, bool safe) =>
        old.Shape == "Concrete Rectangular" && now.Shape == "Concrete Rectangular" || safe && (SafeShape(now.Shape) || now.Shape == "Concrete Rectangular" && SafeShape(old.Shape));

    /// <summary>A section's own line without its notional size: its material, shape and sizes.</summary>
    internal static string SectionLine(FrameSection f)
    {
        if (f.Lines.Find(l => l.Count > 0 && l[0] == "MATERIAL" || l.Contains("SHAPE")) is not { } line) return "";
        var words = new List<string>();
        for (var i = 0; i + 1 < line.Count; i += 2) if (line[i] != NotionalWord) words.Add(line[i] + "=" + (E2kText.TryNumber(line[i + 1], out var v) ? N(v) : line[i + 1]));
        return string.Join(" ", words);
    }

    /// <summary>The notional size a form row asks for, put on the section's or slab's own line as the file words it: a user value
    /// is NOTIONALUSERVALUE, an automatic one is no word.</summary>
    static void NotionalFormWords(StructuralModel m)
    {
        foreach (var d in m.FrameSections.Cast<Definition>().Concat(m.ShellSections))
        {
            if (d.Lines.Count == 0 || d.Tables is null) continue;
            foreach (var row in d.Tables.Values.Where(rows => rows.Count == 1).Select(rows => rows[0]))
            {
                if (d is ShellSection { IsWall: true } && row.GetValueOrDefault("RigidZone") is ("Yes" or "No") and var zone)
                {
                    foreach (var l in d.Lines) if (l.IndexOf(RigidZoneWord) is >= 0 and var z) l.RemoveRange(z, 2);
                    if (zone == "Yes") d.Lines[0].AddRange([RigidZoneWord, E2kText.Quote("Yes")]);
                    row.Remove("RigidZone");
                }
                var type = row.GetValueOrDefault("NotSizeType");
                if (type is not ("User" or "Auto")) continue;
                var line = d.Lines.Find(l => l.Contains(NotionalWord)) ?? d.Lines[0];
                double value = 0;
                if (type == "User" && !E2kText.TryNumber(row.GetValueOrDefault("NotUserSize") ?? d.Get(NotionalWord), out value)) continue;
                if (line.IndexOf(NotionalWord) is >= 0 and var at) line.RemoveRange(at, 2);
                if (type == "User") line.AddRange([NotionalWord, E2kText.Number(value)]);
                row.Remove("NotSizeType"); row.Remove("NotUserSize");
            }
            foreach (var table in d.Tables.Where(t => t.Value.All(r => r.Count == 0)).Select(t => t.Key).ToList()) d.Tables.Remove(table);
            if (d.Tables.Count == 0) d.Tables = null;
        }
    }

    /// <summary>The automatic notional size's factor the forms' rows give: (frame section or slab, name) to value.</summary>
    static IEnumerable<(bool Frame, string Name, double Factor)> NotionalFactors(StructuralModel m) =>
        from d in m.FrameSections.Cast<Definition>().Concat(m.ShellSections)
        from rows in d.Tables?.Values.ToList() ?? []
        where rows.Count == 1 && rows[0].ContainsKey("NotAutoFact")
        let v = E2kText.TryNumber(rows[0]["NotAutoFact"], out var f) && f > 0 ? f : (double?)null
        where v is not null
        select (d is FrameSection, d.Name, v.Value);

    /// <summary>Puts every section that has to be made anew under its passing name in <paramref name="now"/>, the old one back in
    /// its place, for the plan of new sections to write it. The answer puts the model back.</summary>
    static (List<string> Names, Action Restore) SectionStandIns(StructuralModel was, StructuralModel now, bool safe)
    {
        var made = new List<string>();
        var (sections, texts) = (now.FrameSections.ToList(), now.Passthrough.Select(p => (Block: p, Lines: p.Lines.ToList())).ToList());
        // Asked before any section goes back to its old one: the steel inside an encased column counts too.
        var composites = sections.Where(f => was.FrameSections.Find(w => w.Name == f.Name) is { } old && CompositeChanged(was, now, f, old)).ToHashSet();
        foreach (var f in sections)
        {
            if (was.FrameSections.Find(w => w.Name == f.Name) is not { } old) continue;
            var kind = f.Shape == "Concrete Rectangular" && old.Shape == f.Shape && OtherKind(was, now, f.Name, safe);
            if (!kind && SafeOrRectangle(f, old, safe)) continue;
            // What a tee's or L's line does not say: its web at the tip, Ignore Flange and the Mirror ticks.
            kind |= !safe && f.Shape == old.Shape && SafeShape(f.Shape, safe) && SafeShapeLeft(was, now, f).Count > 0;
            kind |= composites.Contains(f);
            // A drawn section with other shapes in it: drawn anew in the old one's place (2026-12-30).
            kind |= !safe && f.Shape == "SD Section" && old.Shape == f.Shape && SdDrawnShapes(now, f, out _) is not null && !SectionDesigner.Lines(was, f.Name).Select(l => string.Join(" ", l)).SequenceEqual(SectionDesigner.Lines(now, f.Name).Select(l => string.Join(" ", l)));
            if (!kind && SectionLine(f) == SectionLine(old) || !kind && f.Shape == old.Shape && f.Material is { Length: > 0 } && SectionLine(f).Replace(f.Material, old.Material, StringComparison.Ordinal) == SectionLine(old)) continue;
            if (!kind && f.Shape == "SD Section" && old.Shape == "SD Section") continue;
            var passing = EdbEdits.Passing(f.Name);
            now.FrameSections[now.FrameSections.IndexOf(f)] = old;
            now.FrameSections.Add(new FrameSection { Name = passing, Lines = [.. f.Lines.Select(l => l.ToList())], Tables = f.Tables });
            foreach (var block in now.Passthrough)
            {
                bool Its(string l) => E2kText.Tokenize(l) is { Count: > 1 } t && t[0] is "CONCRETESECTION" or "SDSECTION" or "AUTOSECTION" && E2kText.Unquote(t[1]) == f.Name;
                var own = block.Lines.Where(Its).ToList();
                var theirs = was.Passthrough.Where(p => p.Heading == block.Heading).SelectMany(p => p.Lines).Where(Its).ToList();
                block.Lines.RemoveAll(l => Its(l));
                block.Lines.AddRange(theirs);
                block.Lines.AddRange(own.Select(l => l.Replace(E2kText.Quote(f.Name), E2kText.Quote(passing), StringComparison.Ordinal)));
            }
            made.Add(f.Name);
        }
        return (made, () =>
        {
            now.FrameSections.Clear(); now.FrameSections.AddRange(sections);
            foreach (var (block, lines) in texts) { block.Lines.Clear(); block.Lines.AddRange(lines); }
        });
    }

    /// <summary>After the plan: each section made anew takes its place right after the last step that makes it, and the passing
    /// names go from what is said.</summary>
    static void SectionsInPlace(IReadOnlyList<string> names, StructuralModel target, List<(string What, Action<EdbEdits> Step)> plan, List<string> edits, List<string> refused)
    {
        foreach (var name in names)
        {
            var passing = EdbEdits.Passing(name);
            string Said(string s) => s.Replace(passing, name, StringComparison.Ordinal);
            for (var i = 0; i < refused.Count; i++) refused[i] = Said(refused[i]);
            var last = plan.FindLastIndex(p => p.What.Contains(passing, StringComparison.Ordinal));
            if (last < 0) continue;
            for (var i = 0; i <= last; i++) plan[i] = (Said(plan[i].What), plan[i].Step);
            for (var i = 0; i < edits.Count; i++) edits[i] = Said(edits[i]);
            // A tee or L is ETABS's own record (TEEL's TL2 and TL4, 2026-12-23); what is not seen in one is said by its own step.
            var shape = target.FrameSections.Find(f => f.Name == name)?.Shape;
            var what = $"frame section {name}: made {shape}{(shape is "Concrete Tee" or "Concrete L" || shape is not null && EdbEdits.OwnShape(shape) > 0 ? "" : NotProvenMark)}";
            plan.Insert(last + 1, (what, e => e.PutSectionInPlace(name)));
            edits.Add(what);
        }
    }

    /// <summary>
    /// The text names a library once, on the first section taken from it: with that section made its own shape or deleted, the next one of the
    /// library names it (W14X500 of RC-PN given W14X455's sizes, 2026-12-24).
    /// </summary>
    static void LibraryWords(StructuralModel before, StructuralModel target)
    {
        static bool Library(FrameSection f) => f.Shape is not ("SD Section" or "Auto Select" or "Nonprismatic") && PropertyDefs.Shape(f.Shape) is null && f.Get("D") is null;
        var from = new Dictionary<string, (string Shape, string File)>(StringComparer.Ordinal);
        var file = "";
        foreach (var f in before.FrameSections.Where(Library)) { file = f.Get("FILE") ?? file; from[f.Name] = (f.Shape, file); }
        if (before.FrameSections.Where(Library).All(f => target.FrameSections.Find(x => x.Name == f.Name) is { } x && x.Shape == f.Shape)) return;
        file = "";
        foreach (var f in target.FrameSections.Where(Library))
        {
            var own = from.TryGetValue(f.Name, out var had) && had.Shape == f.Shape ? had.File : f.Get("FILE") ?? file;
            foreach (var l in f.Lines) if (l.IndexOf("FILE") is >= 0 and var at && at + 1 < l.Count) l.RemoveRange(at, 2);
            if (own.Length > 0 && own != file && f.Lines.Find(l => l.Contains("SHAPE")) is { } line) line.InsertRange(line.IndexOf("SHAPE") + 2, ["FILE", E2kText.Quote(own)]);
            file = own;
        }
    }

    /// <summary>The steps for a section whose shape and sizes stay, and for the notional sizes of every section and slab.</summary>
    static void SectionChangePlan(StructuralModel was, StructuralModel now, bool safe, IReadOnlyList<string> madeAnew, ProgramFile file, List<(string What, Action<EdbEdits> Step)> plan, List<string> edits)
    {
        void Do(string what, Action<EdbEdits> step) { plan.Add((what, step)); edits.Add(what); }
        foreach (var f in now.FrameSections)
        {
            if (was.FrameSections.Find(w => w.Name == f.Name) is not { } old || madeAnew.Contains(f.Name)) continue;
            var (name, same) = (f.Name, SectionLine(f) == SectionLine(old));
            if (!same && !SafeOrRectangle(f, old, safe) && f.Shape == old.Shape && f.Material != old.Material)
                Do($"frame section {name}: material {f.Material}{NotProvenMark}", e => e.SetSectionMaterial(name, f.Material, frame: true));
            var (mods, had) = (FrameModifiers(f.Lines), FrameModifiers(old.Lines));
            // A rectangle given another size or material, and a SAFE section made another shape, have their modifiers from that step.
            if ((same || !SafeOrRectangle(f, old, safe)) && !mods.SequenceEqual(had)) Do($"frame section {name}: stiffness modifiers{NotProvenMark}", e => e.SetFrameSectionModifiers(name, mods));
        }
        foreach (var (d, frame) in now.FrameSections.Select(f => ((Definition)f, true)).Concat(now.ShellSections.Select(s => ((Definition)s, false))))
        {
            var old = frame ? was.FrameSections.Find(w => w.Name == d.Name) : (Definition?)was.ShellSections.Find(w => w.Name == d.Name);
            if (old is null || SameNumber(d.Number(NotionalWord), old.Number(NotionalWord)) && !(frame && (madeAnew.Contains(d.Name) || d.Number(NotionalWord) is not null && d.Get("SHAPE") != old.Get("SHAPE")))) continue;
            var (name, value) = (d.Name, d.Number(NotionalWord));
            Do($"{(frame ? "frame section" : "shell property")} {name}: notional size {(value is { } v ? N(v) : "automatic")}{NotProvenMark}", e => e.SetNotionalSize(name, frame, value));
        }
        foreach (var wall in now.ShellSections.Where(x => x.IsWall))
        {
            var (name, on) = (wall.Name, wall.Get(RigidZoneWord) == "Yes");
            if (on != (was.ShellSections.Find(w => w.Name == name)?.Get(RigidZoneWord) == "Yes")) Do($"wall property {name}: automatic rigid zone {(on ? "Yes" : "No")}", e => e.SetWallRigidZone(name, on));
        }
        var factors = NotionalFactors(now).ToList();
        if (factors.Count == 0) return;
        var opened = ProgramModel.Open(file);
        foreach (var (frame, name, factor) in factors)
            if (!SameNumber(EdbEdits.NotionalFactorOf(opened, name, frame), factor)) Do($"{(frame ? "frame section" : "shell property")} {name}: automatic notional size factor {N(factor)}{NotProvenMark}", e => e.SetNotionalFactor(name, frame, factor));
    }

    static IEnumerable<string> NotionalDifferences(StructuralModel target, byte[] written)
    {
        var factors = NotionalFactors(target).ToList();
        if (factors.Count == 0) yield break;
        var back = ProgramModel.Open(ProgramFile.Read(written));
        foreach (var (frame, name, factor) in factors)
            if (!SameNumber(EdbEdits.NotionalFactorOf(back, name, frame), factor)) yield return $"{(frame ? "frame section" : "shell property")} {name}: the file's notional size factor is not {N(factor)}";
    }
}
