using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

public static partial class EdbSave
{
    static bool SafeShape(string shape) => shape is "Concrete Tee" or "Concrete L" or "General";
    /// <summary>The shapes this file writes in a program's own file: ETABS keeps its General sections another way.</summary>
    static bool SafeShape(string shape, bool safe) => SafeShape(shape) && (safe || shape != "General");
    static double? Typed(IReadOnlyDictionary<string, string> row, string field) => E2kText.TryNumber(row.GetValueOrDefault(field), out var v) ? v : null;

    /// <summary>
    /// SAFE's Concrete Tee and General sections, new, or a section of the file given another shape or sizes
    /// (EdbEdits.SafeShapes.cs, Ahmed 2026-12-23); a mirrored one in SAFE 22.7 goes in as the General
    /// section that stands for it (EdbEdits.SafeStandIn.cs). ETABS's own Concrete Tee and L are written the same way: its record is
    /// SAFE 22.7's (2026-12-23); one of the file made a tee or L there is a new one put in its place (SectionStandIns). True when this has the section, so the other plans leave it.
    /// </summary>
    static bool SafeShapePlan(StructuralModel was, StructuralModel now, FrameSection f, Func<string, bool> outlined, Action<string, Action<EdbEdits>> Do, List<string> refused, bool safe)
    {
        var old = was.FrameSections.Find(w => w.Name == f.Name);
        var rectangle = f.Shape.Equals("Concrete Rectangular", StringComparison.OrdinalIgnoreCase);
        if (!SafeShape(f.Shape, safe) && !(old is not null && rectangle && SafeShape(old.Shape))) return false;
        var row = PropertyDefs.FrameExtras(f);
        if (old is not null && old.Shape == f.Shape && old.Material == f.Material && SafeShapeLeft(was, now, f).Count == 0) return true;
        // Its own record first (its rebar with it), then a concrete section of the same material, then any.
        bool Copied(FrameSection w) => (w.Shape.StartsWith("Concrete ", StringComparison.Ordinal)) && outlined(w.Name) && (!rectangle || w.Shape.Equals(f.Shape, StringComparison.OrdinalIgnoreCase));
        var like = was.FrameSections.Where(Copied).OrderBy(w => w.Name == f.Name ? 0 : w.Material == f.Material ? 1 : 2).FirstOrDefault()?.Name;
        void No(string why) => refused.Add($"frame section {f.Name} ({f.Shape}): {why}");
        if (like is null) { No("the file has no concrete section to copy"); return true; }
        var bars = DefineTables.Rebar(now, f.Name);
        var (name, material, mods) = (f.Name, f.Material, FrameModifiers(f.Lines));
        Action<EdbEdits, string> add; string size;
        if (f.Shape == "General")
        {
            if ((Typed(row, "Area") ?? 0) <= 0 || (Typed(row, "t3") ?? 0) <= 0 || (Typed(row, "t2") ?? 0) <= 0) { No("it needs a depth, a width and an area"); return true; }
            (add, size) = ((e, n) => e.AddSafeGeneral(n, like, material, row), "general section");
        }
        else
        {
            if (f.Number("D") is not { } d || f.Number("B") is not { } b) { No("its sizes"); return true; }
            if (rectangle) (add, size) = ((e, n) => { e.AddFrameSection(n, like, d, b); e.SetSectionMaterial(n, material, frame: true); }, $"rectangle {N(d)} x {N(b)}");
            else
            {
                if (f.Number("TF") is not { } tf || f.Number("TW") is not { } tw) { No("its sizes"); return true; }
                var tip = Typed(row, "twb") ?? tw;
                if (EdbEdits.TeeUnknown(f.Shape, d, b, tf, tw, tip) is { } unknown) { refused.Add($"frame section {name}: {unknown}"); return true; }
                if (TeeOrEll(now, f) is not { } it) { No("its sizes"); return true; }
                if (now.Materials.Find(x => x.Name == material) is not { IsConcrete: true }) { No($"its material {material} is not a concrete"); return true; }
                (add, size) = ((e, n) => e.AddSafeTee(n, like, material, it, ModelUnits.LengthM(was.Units.Length) ?? 0.0254), $"{(f.Shape == "Concrete L" ? "L" : "tee")} {N(d)} x {N(b)} x {N(tf)} x {N(tw)}");
            }
        }
        Do(old is null ? $"add {(safe ? "SAFE" : "frame")} section {name}: {size} like {like}" : $"SAFE section {name} made a {size}", e =>
        {
            if (old is null) add(e, name); else e.ReplaceFrameSection(name, n => add(e, n));
            e.SetFrameSectionModifiers(name, mods);
            if (old is not null && bars is not null) e.SetConcreteRebar(name, bars);
        });
        return true;
    }

    /// <summary>A Concrete Tee or L with its form's values; null for any other section.</summary>
    static EdbEdits.StandIn? TeeOrEll(StructuralModel m, FrameSection f)
    {
        if (m.Target is not (ProgramOptions.Safe or ProgramOptions.Etabs) || f.Shape is not ("Concrete L" or "Concrete Tee")) return null;
        var row = PropertyDefs.FrameExtras(f);
        bool On(string field) => row.GetValueOrDefault(field) == "Yes";
        if (f.Number("D") is not { } d || f.Number("B") is not { } b || f.Number("TF") is not { } tf || f.Number("TW") is not { } tw) return null;
        return new(f.Shape, d, b, tf, tw, Typed(row, "twb") ?? tw, On("IgnoreFlangeArea"), f.Shape == "Concrete L" && On("MirrorAbt2"), On("MirrorAbt3"), DefineTables.Rebar(m, f.Name)?.GetValueOrDefault("TYPE") == "Column");
    }

    /// <summary>
    /// The rebar words the form left out of a SAFE tee or L, or of a section whose Section Type changed: the ones of the file's own beam or
    /// column, as SAFE copies them into a new section, so the file read back is the Engine's section. A General section has none.
    /// </summary>
    static void SafeShapeRebar(StructuralModel before, StructuralModel target, bool safe)
    {
        var others = before.FrameSections.Select(w => (w.Material, Words: DefineTables.Rebar(before, w.Name))).Where(w => w.Words is not null).ToList();
        foreach (var f in target.FrameSections.ToList())
        {
            var mine = DefineTables.Rebar(target, f.Name);
            // In ETABS also a rectangle the form gave no rebar, new or made from another shape: it was refused, as no section of the file is
            // like it. The other sections have theirs as before.
            var bare = !safe && mine is null && f.Shape == "Concrete Rectangular" && before.FrameSections.Find(b => b.Name == f.Name)?.Shape != f.Shape;
            if (!safe && !bare && !SafeShape(f.Shape, safe)) continue;
            if (f.Shape == "General")
            {
                if (mine is not null)
                    foreach (var s in target.Passthrough) s.Lines.RemoveAll(l => E2kText.Tokenize(l) is { Count: > 1 } t && t[0] == "CONCRETESECTION" && E2kText.Unquote(t[1]) == f.Name);
                continue;
            }
            var tee = f.Shape is "Concrete Tee" or "Concrete L";
            var was = before.FrameSections.Exists(b => b.Name == f.Name) ? DefineTables.Rebar(before, f.Name) : null;
            var type = mine?.GetValueOrDefault("TYPE") ?? (tee && PropertyDefs.FrameExtras(f).GetValueOrDefault("DesignType") == "Column" ? "Column" : "Beam");
            if (bare) type = was?.GetValueOrDefault("TYPE") ?? (PropertyDefs.FrameExtras(f).GetValueOrDefault("DesignType") is "Beam" or "Concrete Beam" ? "Beam" : "Column"); // a column, as ETABS's form comes
            if (!tee && !bare && (mine is null || was is null || was.GetValueOrDefault("TYPE") == type)) continue;
            if (target.Materials.Find(x => x.Name == f.Material) is not { IsConcrete: true }) continue; // refused by name in SafeShapePlan
            // Its own words, then the nearest section's of that type.
            // A ring of bars is a circle's: a rectangle given a round column's was refused on the run copy (2026-12-23).
            bool Fits(string kind, IReadOnlyDictionary<string, string> w) => w.GetValueOrDefault("TYPE") == kind && (f.Shape == "Concrete Circle" || w.GetValueOrDefault("PATTERN")?.StartsWith("C-", StringComparison.Ordinal) != true);
            if (bare && was is null && !others.Exists(w => Fits(type, w.Words!))) type = "Beam";
            var like = others.Where(w => Fits(type, w.Words!)).OrderBy(w => w.Material == f.Material ? 0 : 1).FirstOrDefault().Words;
            var words = new Dictionary<string, string>(StringComparer.Ordinal) { ["TYPE"] = type };
            void Fill(IReadOnlyDictionary<string, string>? from) { foreach (var (k, v) in from ?? new Dictionary<string, string>()) words.TryAdd(k, v); }
            Fill(mine);
            if (was?.GetValueOrDefault("TYPE") == type) Fill(was);
            Fill(like);
            if (type == "Beam" && (was ?? others.FirstOrDefault().Words) is { } column)
            {
                foreach (var key in new[] { "LONGBARMATERIAL", "CONFINEBARMATERIAL" }) if (column.GetValueOrDefault(key) is { } bar) words.TryAdd(key, bar);
                foreach (var key in new[] { "COVERTOP", "COVERBOTTOM" }) if (column.GetValueOrDefault("COVER") is { } cover) words.TryAdd(key, cover);
                foreach (var key in new[] { "ATI", "ABI", "ATJ", "ABJ" }) words.TryAdd(key, "0");
            }
            if (bare && words.Count == 1) continue; // no section of the file shows any
            if (mine is null || words.Count != mine.Count) DefineTables.SetRebar(target, f.Name, words);
        }
    }

    // The values of a section's form the file does not have; a value the form did not give is SAFE's own, and General's is then 0.
    static List<string> SafeShapeLeft(StructuralModel file, StructuralModel m, FrameSection f)
    {
        if (file.FrameSections.Find(w => w.Name == f.Name) is not { } there || there.Shape != f.Shape) return [f.Shape];
        var (a, b) = (PropertyDefs.FrameExtras(there), PropertyDefs.FrameExtras(f));
        static bool Same(double x, double y) => Math.Abs(x - y) <= 1e-9 * Math.Max(Math.Abs(x), Math.Abs(y));
        if (f.Shape == "General") return [.. EdbEdits.GeneralFields.Where(g => !Same(Typed(a, g.Field) ?? 0, Typed(b, g.Field) ?? 0)).Select(g => g.Field)];
        return [.. new[] { "D", "B", "TF", "TW" }.Where(k => !Same(there.Number(k) ?? 0, f.Number(k) ?? 0)), .. Same(Typed(a, "twb") ?? there.Number("TW") ?? 0, Typed(b, "twb") ?? f.Number("TW") ?? 0) ? Array.Empty<string>() : ["twb"], .. (a.GetValueOrDefault("IgnoreFlangeArea") == "Yes") == (b.GetValueOrDefault("IgnoreFlangeArea") == "Yes") ? Array.Empty<string>() : ["IgnoreFlangeArea"],
            .. new[] { "MirrorAbt2", "MirrorAbt3" }.Where(k => (a.GetValueOrDefault(k) == "Yes") != (b.GetValueOrDefault(k) == "Yes") && !(k == "MirrorAbt2" && f.Shape == "Concrete Tee"))];
    }

    /// <summary>What a file just written lacks of them: their text says less than the forms do.</summary>
    static IEnumerable<string> SafeShapesReadBack(StructuralModel back, StructuralModel target, bool safe) =>
        target.FrameSections.Where(f => SafeShape(f.Shape, safe)).Select(f => (f.Name, Left: SafeShapeLeft(back, target, f))).Where(x => x.Left.Count > 0).Select(x => $"read back: frame section {x.Name}'s {string.Join(", ", x.Left)}");

    /// <summary>The values of a SAFE tee's, L's or General section's form that SafeShapePlan writes or refuses, taken off its row.</summary>
    static Dictionary<string, List<Dictionary<string, string>>>? WithoutSafeShapes(StructuralModel m, FrameSection s, Dictionary<string, List<Dictionary<string, string>>>? tables)
    {
        var safe = m.Target == ProgramOptions.Safe;
        bool Ours(string shape) => SafeShape(shape, safe);
        if (!safe && m.Target != ProgramOptions.Etabs || tables is null || !tables.Keys.Any(Ours)) return tables;
        // The row of a shape the section no longer has goes with that shape.
        tables = tables.Where(t => !Ours(t.Key) || t.Key == s.Shape).ToDictionary(t => t.Key, t => t.Value, StringComparer.OrdinalIgnoreCase);
        if (tables.GetValueOrDefault(s.Shape) is not [var row]) return tables.Count > 0 ? tables : null;
        if (!Ours(s.Shape)) return tables;
        var type = DefineTables.Rebar(m, s.Name)?.GetValueOrDefault("TYPE") ?? "Beam";
        var left = row.Where(kv => kv.Value.Length > 0 && kv.Key is not ("t3" or "t2" or "tf" or "tw" or "twb" or "IgnoreFlangeArea" or "MirrorAbt2" or "MirrorAbt3") && !(kv.Key == "DesignType" && kv.Value == type)
            && !(s.Shape == "General" && EdbEdits.GeneralFields.Any(g => g.Field == kv.Key))).ToDictionary(kv => kv.Key, kv => kv.Value);
        var copy = new Dictionary<string, List<Dictionary<string, string>>>(tables, StringComparer.OrdinalIgnoreCase);
        if (left.Count == 0) copy.Remove(s.Shape); else copy[s.Shape] = [left];
        return copy.Count > 0 ? copy : null;
    }
}
