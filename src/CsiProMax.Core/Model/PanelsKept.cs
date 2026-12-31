using System.Text.Json;
using System.Text.Json.Serialization;
using CsiProMax.E2k;

namespace CsiProMax.Model;

/// <summary>
/// Slab panels and support lines (PanelObjects) saved with the model, though no file we have shows how the program keeps
/// them (Ahmed 2026-12-23: build it now, check it later). Since 2026-12-24 they are in the program's own file too, in a
/// record that is a guess (EdbEdits.Panels.cs) and could stop the program opening it, so a copy of it without them is
/// kept (<see cref="CleanCopy"/>), and they stay in two places that can't harm it:
/// a small file beside the program's own (<see cref="FileFor"/>), read back when the model is opened in the Engine, and
/// lines of the .e2k that start with $, which ETABS takes as headings or comments. Every save says so by name, and
/// docs/NOT-PROVEN.md lists them. Since 2026-12-30 that is SAFE only: ETABS's own saves show its records, so its file alone holds them. A model with neither is written exactly as before, with no file beside it.
/// </summary>
public static class PanelsKept
{
    /// <summary>How a line of the .e2k that holds one starts, after its $.</summary>
    public const string Mark = "CSI ProMax ";

    /// <param name="Layer">A support line's layer when it is not A.</param>
    sealed record Kept(string Kind, string Name, string Story, double[][] Points, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Layer = null);

    static IEnumerable<(PanelObjects.Kind Kind, PanelObjects.Item Item)> Of(StructuralModel m) =>
        PanelObjects.Kinds.Where(k => k.Plan).SelectMany(k => PanelObjects.All(m, k).Select(o => (k, o)));

    /// <summary>The lines for the .e2k, just before its end: "$ CSI ProMax slab_panel "SP1" "Story1" X Y X Y ...", with a support line's "LAYER B" last when it is not on A.</summary>
    public static IEnumerable<string> Lines(StructuralModel m) => Of(m).Select(x =>
        $"$ {Mark}{x.Kind.Key} {E2kText.Quote(x.Item.Name)} {E2kText.Quote(x.Item.Story)} " + string.Join(" ", x.Item.Points.SelectMany(p => new[] { E2kText.Number(p[0]), E2kText.Number(p[1]) })) + (x.Item.Layer == "A" ? "" : $" LAYER {x.Item.Layer}"));

    /// <summary>ETABS's own sections of them (ULT4, 2026-12-30): name, story and plan points.</summary>
    static readonly (string Kind, string Heading, string Word)[] Sections = [("slab_panel", "SLAB PANEL CONNECTIVITIES", "SLABPANEL"), ("support_line", "SUPPORT LINE CONNECTIVITIES", "SUPPORTLINE")];

    /// <summary>
    /// The same objects in ETABS's own words, for an exported .e2k: it reads a slab panel from them (U8-text, 2026-12-31). It drops a support
    /// line, even one of its own text, so those are named too.
    /// </summary>
    public static void AddWords(StructuralModel m, List<RawSection> sections, List<string> leftOut)
    {
        if (m.Target is not ("etabs" or "")) return;
        var after = sections.Exists(s => s.Heading == "STRIP GEOMETRY") ? "STRIP GEOMETRY" : E2kSections.Areas;
        foreach (var (key, heading, word) in Sections)
        {
            var lines = new List<string>();
            foreach (var o in PanelObjects.All(m, PanelObjects.Of(key)))
            {
                var points = o.Points.Select(p => PanelObjectsText.PointOf(m, p, make: false)?.Point.Name).ToList();
                if (points.TrueForAll(p => p is not null)) lines.Add($"  {word} {E2kText.Quote(o.Name)}  {E2kText.Quote(o.Story)}  {string.Join("  ", points.Select(p => E2kText.Quote(p!)))}  ");
                if (key == "support_line" || points.Contains(null)) leftOut.Add($"{PanelObjects.Of(key).Word} {o.Name} on {o.Story}{(key == "support_line" ? ", which ETABS does not read from a text file" : "")}");
            }
            if (lines.Count == 0) continue;
            if (sections.FindIndex(s => s.Heading == heading) is >= 0 and var at) { sections[at] = new RawSection { Heading = heading, After = sections[at].After, Lines = [.. sections[at].Lines, .. lines] }; continue; }
            for (var i = 0; i < sections.Count; i++) // copies, the model's own sections stay as they are
                if (sections[i].After == after) sections[i] = new RawSection { Heading = sections[i].Heading, After = heading, Lines = sections[i].Lines };
            sections.Add(new RawSection { Heading = heading, After = after, Lines = lines });
            after = heading;
        }
    }

    /// <summary>Takes the ETABS lines of an object a comment line of the Engine's gave too out of a text just read, so that it is there once.</summary>
    internal static void DropWords(StructuralModel m)
    {
        foreach (var (key, heading, word) in Sections)
            if (m.Passthrough.Find(s => s.Heading == heading) is { } raw)
            {
                var have = PanelObjects.All(m, PanelObjects.Of(key)).Select(o => (o.Name, o.Story)).ToHashSet();
                raw.Lines.RemoveAll(l => E2kText.Tokenize(l) is { Count: > 2 } t && t[0] == word && have.Contains((E2kText.Unquote(t[1]), E2kText.Unquote(t[2]))));
                if (raw.Lines.Count > 0) continue;
                foreach (var next in m.Passthrough.Where(s => s.After == heading)) next.After = raw.After;
                m.Passthrough.Remove(raw);
            }
    }

    /// <summary>Puts one such line (without its $) into the model, whose stories are read already; false when it is not one.</summary>
    public static bool TakeLine(StructuralModel m, string line)
    {
        if (!line.StartsWith(Mark, StringComparison.Ordinal)) return false;
        var t = E2kText.Tokenize(line[Mark.Length..]);
        string? layer = null;
        if (t.Count > 2 && t[^2] == "LAYER") { layer = t[^1]; t = [.. t.Take(t.Count - 2)]; }
        if (t.Count < 5 || (t.Count - 3) % 2 != 0) return false;
        var numbers = new List<double>();
        foreach (var token in t.Skip(3)) if (E2kText.TryNumber(token, out var v)) numbers.Add(v); else return false;
        return Put(m, new Kept(t[0], E2kText.Unquote(t[1]), E2kText.Unquote(t[2]), numbers.Chunk(2).ToArray(), layer));
    }

    /// <summary>A working plane (Draw > Working Planes) in the same file: for a program whose file has no place for one. ETABS's has (EdbWorkPlanes, 2026-12-31).</summary>
    const string WorkPlaneKind = "work_plane";

    static bool Put(StructuralModel m, Kept k)
    {
        if (k.Kind == WorkPlaneKind)
        {
            if (k.Points.Length != 3 || k.Points.Any(p => p.Length != 3)) return false;
            m.WorkPlanes ??= [];
            m.WorkPlanes.RemoveAll(w => w.Name == k.Name);
            m.WorkPlanes.Add(new WorkPlane { Name = k.Name, Points = [.. k.Points] });
            return true;
        }
        try { PanelObjects.Set(m, PanelObjects.Kinds.First(x => x.Plan && x.Key == k.Kind), k.Name, k.Story, k.Points, "", 0, k.Layer); return true; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return false; } // a story the model no longer has
    }

    /// <summary>The Engine's own file beside the program's that holds them.</summary>
    public static string FileFor(string path) => path + ".panels.json";

    /// <summary>The copy of the program's file without them, which the program surely opens.</summary>
    public static string CleanCopy(string path) => Path.Combine(Path.GetDirectoryName(path) ?? "", $"{Path.GetFileNameWithoutExtension(path)} (no slab panels){Path.GetExtension(path)}");

    static string Json(StructuralModel m, bool inFile) => JsonSerializer.Serialize((inFile ? [] : Of(m)).Select(x => new Kept(x.Kind.Key, x.Item.Name, x.Item.Story, x.Item.Points.Select(p => new[] { p[0], p[1] }).ToArray(), x.Item.Layer == "A" ? null : x.Item.Layer))
        .Concat((inFile ? [] : m.WorkPlanes ?? []).Select(w => new Kept(WorkPlaneKind, w.Name, "", [.. w.Points]))));

    /// <summary>True when the file beside the program's says something else than the model, both in the same units.</summary>
    /// <param name="inFile">The program's own file keeps slab panels and support lines, and the working planes, as the program does (ETABS), so nothing is kept beside it.</param>
    public static bool Changed(StructuralModel m, string path, bool inFile = false) => Json(m, inFile) != (File.Exists(FileFor(path)) ? File.ReadAllText(FileFor(path)) : "[]");

    /// <summary>Writes the file beside the program's, or takes it away when the model has none. The points are in the units of <paramref name="m"/>, the file's own.</summary>
    public static void Write(StructuralModel m, string path, bool inFile = false)
    {
        var text = Json(m, inFile);
        if (text != "[]") File.WriteAllText(FileFor(path), text);
        else if (File.Exists(FileFor(path))) File.Delete(FileFor(path));
    }

    /// <summary>Puts them back into a model just read from its file. Returns what was left out, in words, or "".</summary>
    public static string Read(StructuralModel m, string path, IReadOnlySet<string>? places = null)
    {
        if (!File.Exists(FileFor(path))) return "";
        try
        {
            var kept = JsonSerializer.Deserialize<List<Kept>>(File.ReadAllText(FileFor(path))) ?? [];
            // SAFE's guessed record has no place for the layer: the program's file gives the line, this one its layer.
            foreach (var row in m.Kept?.GetValueOrDefault(PanelObjects.Of("support_line").Kept) ?? [])
                if (kept.Find(k => k.Kind == "support_line" && k.Name == row.GetValueOrDefault("Name"))?.Layer is { } on && !row.ContainsKey("Layer")) row["Layer"] = on;
            // One an earlier version kept beside ETABS's file: the file's own of that name wins, another goes into it at the next save.
            kept.RemoveAll(k => k.Kind == WorkPlaneKind && m.WorkPlanes?.Exists(w => w.Name == k.Name) == true);
            var gone = kept
                .Where(k => !(places?.Contains(k.Kind) == true && k.Kind != WorkPlaneKind && PanelObjects.All(m, PanelObjects.Of(k.Kind)).Exists(o => o.Name == k.Name))) // the program's own wins
                .Where(k => !Put(m, k)).Select(k => k.Name).ToList();
            return gone.Count == 0 ? "" : $"Slab panels or support lines left out, as their story is not in the model any more: {string.Join(", ", gone)}.";
        }
        catch (Exception ex) when (ex is IOException or JsonException or NullReferenceException or ArgumentNullException) { return $"{Path.GetFileName(FileFor(path))}, which holds the model's slab panels and support lines, could not be read: {ex.Message}"; }
    }

    /// <summary>What a save says of them; "" with none.</summary>
    /// <param name="places">The kinds the program's own file has a place for (EdbEdits.PanelPlaces), so holds as a guess.</param>
    public static string Said(StructuralModel m, string path, IReadOnlySet<string>? places = null, bool inFile = false)
    {
        string Names(bool inFile) => string.Join("; ", Of(m).Where(x => (places?.Contains(x.Kind.Key) == true) == inFile).GroupBy(x => x.Kind.Word)
            .Select(g => $"{g.Key}{(g.Count() > 1 ? "s" : "")} {string.Join(", ", g.Take(4).Select(x => x.Item.Name))}{(g.Count() > 4 ? $" and {g.Count() - 4} more" : "")}"));
        var (guessed, left) = (inFile ? "" : Names(true), Names(false));
        var (file, beside) = (Path.GetFileName(path), Path.GetFileName(FileFor(path)));
        return (guessed.Length == 0 ? "" : $". In {file} as a guess: {guessed}. No save of the program shows how it keeps them, so it may refuse to open {file}: then open {Path.GetFileName(CleanCopy(path))}, the same model without them, saved beside it, and draw them there. The Engine keeps them in {beside} too, which must stay with the file")
            + (left.Length == 0 ? "" : $". Not in {file} itself: {left}. This file has no list for them, so the Engine keeps them beside it ({beside}, which must stay with it): draw them in the program before you rely on them there")
            + (inFile || m.WorkPlanes is not { Count: > 0 } planes ? "" : $". Working plane{(planes.Count > 1 ? "s" : "")} {string.Join(", ", planes.Take(4).Select(w => w.Name))}{(planes.Count > 4 ? $" and {planes.Count - 4} more" : "")} kept beside {file} ({beside}, which must stay with it): no save of the program shows a place for one");
    }

    /// <summary>ETABS 23.2's own table of slab panels, one row a corner (field/table-keys). There is no table of support lines.</summary>
    public const string PanelTable = "Slab Panel Geometry";

    /// <summary>A slab panel's rows of that table.</summary>
    public static List<Dictionary<string, string>> PanelRows(PanelObjects.Item o) => o.Points.Select((p, i) =>
    {
        var row = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["SlabPanel"] = o.Name, ["Story"] = o.Story, ["PointNum"] = (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["GlobalX"] = E2kText.Number(p[0]), ["GlobalY"] = E2kText.Number(p[1]),
        };
        if (i == 0) row["NumPoints"] = o.Points.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return row;
    }).ToList();
}
