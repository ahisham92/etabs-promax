using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A material's, a frame section's and a deck's Notes and a frame section's, slab's, wall's or deck's Color, which the Engine keeps in the forms'
/// table rows (the text file has no place for them; every-button test 2026-12-06: CPM-S355, CPM-W, CPM-DECK refused).
/// They are written into the definition's own record where ETABS 23.2 saved them (request 17, EdbEdits.DefinitionNotes),
/// left out of the forms' rows check, and read back from the written file.
/// </summary>
public static partial class EdbSave
{
    /// <summary>Every definition's notes and frame colour the Engine's rows give: (kind, name) to notes, name to colour.</summary>
    static (Dictionary<(string Kind, string Name), string> Notes, Dictionary<string, int> Colours) RowNotes(StructuralModel m)
    {
        var notes = new Dictionary<(string, string), string>();
        var colours = new Dictionary<string, int>(StringComparer.Ordinal);
        static string? Field(Dictionary<string, List<Dictionary<string, string>>>? t, string key) =>
            t?.Values.Where(rows => rows.Count == 1).Select(rows => rows[0].GetValueOrDefault(key)).FirstOrDefault(v => v is not null);
        foreach (var x in m.Materials) if (Field(x.Tables, "Notes") is { } n) notes[("material", x.Name)] = n;
        foreach (var x in m.ShellSections) if (Field(x.Tables, "Notes") is { } n) notes[("shell property", x.Name)] = n;
        foreach (var x in m.FrameSections)
        {
            if (Field(x.Tables, "Notes") is { } n) notes[("frame section", x.Name)] = n;
            if (Field(x.Tables, "Color") is { Length: > 0 } c && ColourNumber(c) is { } k) colours[x.Name] = k;
        }
        return (notes, colours);
    }

    /// <summary>The slab, wall and deck colours the forms' rows give (2026-12-23: refused as rows with no place).</summary>
    static Dictionary<string, int> ShellColours(StructuralModel m)
    {
        var colours = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var x in m.ShellSections)
            if (x.Tables?.Values.Where(rows => rows.Count == 1).Select(rows => rows[0].GetValueOrDefault("Color")).FirstOrDefault(v => v is { Length: > 0 }) is { } c && ColourNumber(c) is { } k) colours[x.Name] = k;
        return colours;
    }

    static bool Safe20File(ProgramFile file) => file.Program.StartsWith("SAFE", StringComparison.Ordinal) && file.Version.Trim() == "19.16";

    /// <summary>The mirrored sections SAFE's file holds as a General section that stands for them: none in SAFE 20.1's, which has the ticks.</summary>
    static Dictionary<string, EdbEdits.StandIn> StandIns(StructuralModel m, bool safe20) => safe20 ? [] :
        m.FrameSections.Select(f => (f.Name, It: TeeOrEll(m, f) is { } it && (it.Mirror2 || it.Mirror3) ? it : null)).Where(x => x.It is not null).GroupBy(x => x.Name).ToDictionary(g => g.Key, g => g.First().It!, StringComparer.Ordinal);

    static int? ColourNumber(string name) => EdbModel.ColourNames.Where(kv => kv.Value.Equals(name, StringComparison.OrdinalIgnoreCase)).Select(kv => (int?)kv.Key).FirstOrDefault();

    /// <summary>A definition's tables without what RowNotes writes (Notes; a frame section's named Color), for the check
    /// of rows the text file has no place for.</summary>
    static Dictionary<string, List<Dictionary<string, string>>>? WithoutNotes(string kind, Dictionary<string, List<Dictionary<string, string>>>? tables, bool deck = true)
    {
        if (tables is null || kind is not ("material" or "frame section" or "shell property")) return tables;
        var copy = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (table, rows) in tables)
        {
            var left = rows.Select(r => rows.Count == 1
                ? r.Where(kv => kv.Key != "Notes" && !(kind != "material" && kv.Key == "NotAutoFact" && E2k.E2kText.TryNumber(kv.Value, out var factor) && factor > 0) && !(kind != "material" && kv.Key == "Color" && (kv.Value.Length == 0 || ColourNumber(kv.Value) is not null))
                    && !(kind == "frame section" && kv.Key == "FilletRad" && E2k.E2kText.TryNumber(kv.Value, out _))).ToDictionary(kv => kv.Key, kv => kv.Value)
                : r).Where(r => r.Count > 0).ToList();
            if (left.Count > 0) copy[table] = left;
        }
        return copy.Count > 0 ? copy : null;
    }

    /// <summary>The notes and colours that differ from the file's, as steps after the definitions are written.</summary>
    static void NotesPlan(StructuralModel target, ProgramFile file, List<(string What, Action<EdbEdits> Step)> plan, List<string> edits, List<string> refused)
    {
        var (notes, colours) = RowNotes(target);
        var fillets = RowFillets(target);
        // A fillet radius on a shape RowFillets does not write (a steel I with two different flanges, a tee, a channel, an
        // angle) was dropped with no word (fault hunt of 2026-12-23): it is said by name.
        var left = target.FrameSections.Where(f => !fillets.ContainsKey(f.Name)).Select(f => (f.Name, f.Shape, R: RowFillet(f))).Where(f => f.R is not null and not 0).ToList();
        var groupColours = GroupColours(target);
        var shells = ShellColours(target);
        var standIns = StandIns(target, Safe20File(file));
        if (notes.Count + colours.Count + fillets.Count + left.Count + groupColours.Count + shells.Count + standIns.Count == 0) return;
        var opened = ProgramModel.Open(file);
        // What a General section of SAFE's file stands for goes after the engineer's own notes, the Engine's or else the file's.
        foreach (var (name, it) in standIns)
            notes[("frame section", name)] = it.After(notes.GetValueOrDefault(("frame section", name)) ?? EdbEdits.StandIn.Own(EdbEdits.NotesOf(opened, "frame section", name) ?? ""));
        foreach (var (name, shape, r) in left)
            if (EdbEdits.FilletOf(opened, name) != r)
                refused.Add($"frame section {name}: a fillet radius of {N(r!.Value)} on this {shape}; it is written only on a steel I{(target.Target == ProgramOptions.Safe ? "" : " with two equal flanges")}");
        foreach (var (name, (d, b, tf, tw, bb, tfb, r)) in fillets.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            if (EdbEdits.FilletOf(opened, name) == r) continue;
            // SAFE 20.1's fillet is known from its own save (EdbEdits.Safe20Sections.cs, Ehab 2026-12-22).
            if (EdbEdits.IsSafe20File(opened))
            {
                if (EdbEdits.FilletOf(opened, name) is null && r == 0) continue;
                if (EdbEdits.Safe20FilletUnknown(d, b, tf, tw, r, bb, tfb) is { } why) { refused.Add($"frame section {name}: {why}"); continue; }
                var fillet = $"frame section {name}: fillet radius {N(r)}";
                plan.Add((fillet, e => e.SetSafe20Fillet(name, r, ModelUnits.LengthM(target.Units.Length) ?? 1)));
                edits.Add(fillet);
                continue;
            }
            var lengthM = ModelUnits.LengthM(target.Units.Length) ?? 1;
            if (r < 0 || r > (b - tw) / 2 || r > d / 2 - tf) { refused.Add($"frame section {name}: a fillet radius of {N(r)}, which does not fit between its web and flanges"); continue; }
            // ETABS's own values for the sizes it was seen to make; by the rules, and said to be not proven, for the others
            // (Ahmed 2026-12-23; refused by name from 2026-12-14 until then).
            var step = $"frame section {name}: fillet radius {N(r)}{(EdbEdits.FilletKnown(lengthM, d, b, tf, tw, r) ? "" : $" ({EdbEdits.FilletRefusal}){NotProvenMark}")}";
            plan.Add((step, e => e.SetSteelFillet(name, d, b, tf, tw, r, lengthM)));
            edits.Add(step);
        }
        foreach (var ((kind, name), text) in notes.OrderBy(x => x.Key.Kind, StringComparer.Ordinal).ThenBy(x => x.Key.Name, StringComparer.Ordinal))
        {
            if (EdbEdits.NotesOf(opened, kind, name) == text) continue;
            var what = $"{kind} {name}: notes \"{text}\"";
            plan.Add((what, e => e.SetDefinitionNotes(kind, name, text)));
            edits.Add(what);
        }
        foreach (var (name, colour) in colours.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            if (EdbEdits.FrameColourOf(opened, name) == colour) continue;
            var what = $"frame section {name}: colour {EdbModel.ColourNames[colour]}";
            plan.Add((what, e => e.SetFrameSectionColour(name, colour)));
            edits.Add(what);
        }
        // A group's colour stands in no line ETABS's text file has, so a changed one said "nothing was written" (single changes, 2026-12-23).
        foreach (var (name, colour) in groupColours.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            if (EdbEdits.GroupColourOf(opened, name) == colour) continue;
            var what = $"group {name}: colour {EdbModel.ColourNames[colour]}";
            plan.Add((what, e => e.SetGroupColour(name, colour)));
            edits.Add(what);
        }
        foreach (var (name, colour) in shells.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            if (EdbEdits.ShellColourOf(opened, name) == colour) continue;
            var what = $"shell property {name}: colour {EdbModel.ColourNames[colour]}";
            plan.Add((what, e => e.SetShellColour(name, colour)));
            edits.Add(what);
        }
    }

    /// <summary>Each group's colour the Engine's own line gives (GROUP "name" COLOR "Blue"); a group read from the file has none.</summary>
    static Dictionary<string, int> GroupColours(StructuralModel m)
    {
        var colours = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var t in m.Passthrough.Where(r => r.Heading == GroupDefs.Heading).SelectMany(r => r.Lines).Select(E2k.E2kText.Tokenize))
            if (t.Count >= 4 && t[0] == "GROUP" && t[2] == "COLOR" && E2k.E2kText.Unquote(t[3]) is var c && ColourNumber(c == "Gray" ? "Gray8Dark" : c) is { } k) colours[E2k.E2kText.Unquote(t[1])] = k;
        return colours;
    }

    /// <summary>The written notes and colours read back against the Engine's rows.</summary>
    static IEnumerable<string> NotesDifferences(StructuralModel target, byte[] written)
    {
        var (notes, colours) = RowNotes(target);
        var fillets = RowFillets(target);
        var groupColours = GroupColours(target);
        var shells = ShellColours(target);
        var standIns = StandIns(target, Safe20File(ProgramFile.Read(written)));
        if (notes.Count + colours.Count + fillets.Count + groupColours.Count + shells.Count + standIns.Count == 0) yield break;
        var back = ProgramModel.Open(ProgramFile.Read(written));
        foreach (var (name, colour) in shells)
            if (EdbEdits.ShellColourOf(back, name) is var got && got != colour) yield return $"shell property {name}: the file's colour is {got}, the Engine's {colour}";
        foreach (var (name, it) in standIns)
            if (EdbEdits.NotesOf(back, "frame section", name) is var got && got != it.After(notes.GetValueOrDefault(("frame section", name)) ?? EdbEdits.StandIn.Own(got ?? ""))) yield return $"frame section {name}: the file's notes are \"{got}\", which do not say it is a {it.Shape}";
        foreach (var name in standIns.Keys) notes.Remove(("frame section", name));
        foreach (var (name, f) in fillets)
            if (EdbEdits.FilletOf(back, name) is var got && got != f.R) yield return $"frame section {name}: the file's fillet radius is {got}, the Engine's {f.R}";
        foreach (var ((kind, name), text) in notes)
            if (EdbEdits.NotesOf(back, kind, name) is var got && got != text) yield return $"{kind} {name}: the file's notes are \"{got}\", the Engine's \"{text}\"";
        foreach (var (name, colour) in colours)
            if (EdbEdits.FrameColourOf(back, name) is var got && got != colour) yield return $"frame section {name}: the file's colour is {got}, the Engine's {colour}";
        foreach (var (name, colour) in groupColours)
            if (EdbEdits.GroupColourOf(back, name) is var got && got != colour) yield return $"group {name}: the file's colour is {got}, the Engine's {colour}";
    }

    /// <summary>A frame section's modifier line as the file reads back (every-button test 2026-12-06, CPM-W): only the
    /// modifiers other than 1, as ETABS's .e2k says them (define_frame_shape gives all eight).</summary>
    static void UnitModifiers(StructuralModel m)
    {
        foreach (var f in m.FrameSections)
        {
            foreach (var l in f.Lines.Where(l => l.Count > 1 && l.Count % 2 == 0 && Enumerable.Range(0, l.Count / 2).All(i => PropertyDefs.FrameModifiers.Contains(l[2 * i]))))
                for (var i = l.Count - 2; i >= 0; i -= 2)
                    if (E2k.E2kText.TryNumber(l[i + 1], out var v) && v == 1) l.RemoveRange(i, 2);
            f.Lines.RemoveAll(l => l.Count == 0);
        }
    }

    /// <summary>The fillet radius a frame section's row gives (FilletRad), or null.</summary>
    static double? RowFillet(FrameSection f) =>
        f.Tables?.Values.Where(rows => rows.Count == 1).Select(rows => rows[0].GetValueOrDefault("FilletRad")).FirstOrDefault(v => v is not null) is { } text && E2k.E2kText.TryNumber(text, out var r) ? r : null;

    /// <summary>A steel I's fillet radius from its row (FilletRad), with its sizes (equal flanges, as AddSteelSection writes;
    /// SAFE 20.1's also with two different ones, EdbEdits.SetSafe20Fillet).</summary>
    static Dictionary<string, (double D, double B, double Tf, double Tw, double Bb, double Tfb, double R)> RowFillets(StructuralModel m)
    {
        var found = new Dictionary<string, (double, double, double, double, double, double, double)>(StringComparer.Ordinal);
        foreach (var f in m.FrameSections.Where(f => f.Shape == "Steel I/Wide Flange"))
        {
            if (RowFillet(f) is not { } r) continue;
            if (f.Number("D") is not { } d || f.Number("B") is not { } b || f.Number("TF") is not { } tf || f.Number("TW") is not { } tw) continue;
            var (bb, tfb) = (f.Number("BB") ?? f.Number("BBOTTOM") ?? b, f.Number("TFB") ?? f.Number("TFBOTTOM") ?? tf);
            if (m.Target != ProgramOptions.Safe && (bb != b || tfb != tf)) continue;
            found[f.Name] = (d, b, tf, tw, bb, tfb, r);
        }
        return found;
    }
}
