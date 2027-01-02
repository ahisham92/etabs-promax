using System.Globalization;
using CsiProMax.E2k;
using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Design > Lateral Bracing of a SAP2000 steel frame. The braces are lists of their own in the middle of the frame's steel overwrites (S_SteelData@11), so a
/// record is as long as its braces make it, and once more in one list of the model: a model with one did not open in the Engine (model K1 saved by SAP2000 26.3, PC check 2026-12-30:
/// a point brace on the top flange at 0.4, bracing of the bottom flange from 0.2 to 0.7). Until then the two tables were kept beside the file.
/// </summary>
public static class SapBracing
{
    public const string Point = "FRAME DESIGN BRACING - POINT", Uniform = "FRAME DESIGN BRACING - UNIFORM";

    /// <summary>One brace: T or B for the flange, A for both (files of versions before 26, 2027-01-02), and its place along the frame as a part of its length; To only for bracing along a length.</summary>
    public sealed record Brace(char Flange, double From, double? To = null);

    // The record's items: 2 is 1 while the program works the bracing out and 2 once it is given; then a byte (0 in every save), the number of points and their
    // flanges and places; the same for the lengths. With none given each list has one empty item.
    const int Given = 2, PointByte = 3, Points = 4, UniformByte = 7, Lengths = 8;

    static bool Is(Value o) => o is { Class: "S_SteelData", Format: <= 11, Items: { Count: >= 14 } r } && r[Points + 1].Kind == Kind.List && r[Lengths + 1].Kind == Kind.List;

    /// <summary>The braces of a steel overwrite record; null, and why, when it holds them in a way no save has shown.</summary>
    public static (List<Brace>? Braces, string? Why) Of(Value record)
    {
        if (!Is(record) || record.Items![Given].Number != 2) return ([], null);
        if (record.Items[PointByte].Number != 0 || record.Items[UniformByte].Number != 0) return (null, "by a distance no save has shown");
        return Read(record.Items, Points, Lengths);
    }

    /// <summary>The frame's place and its braces from the model's own list, where SAP2000 keeps those of every frame; a frame of another design than steel has them
    /// there only (a concrete one, U01 of 2026-12-31).</summary>
    internal static (int Frame, List<Brace>? Braces, string? Why) OfList(Value record)
    {
        var (braces, why) = Read(record.Items!, 3, 7);
        return ((int)record.Items![1].Number, braces, why);
    }

    static (List<Brace>? Braces, string? Why) Read(List<Value> r, int points, int lengths)
    {
        var braces = new List<Brace>();
        foreach (var (n, at, along) in new[] { (r[points].Number, points + 1, false), (r[lengths].Number, lengths + 1, true) })
        {
            if (n == 0) continue;
            List<Value> flanges = r[at].Items ?? [], from = r[at + 1].Items ?? [], to = along ? r[at + 2].Items ?? [] : [];
            if (flanges.Count != n || from.Count != n || along && to.Count != n || flanges.Exists(f => f.Text is not ("T" or "B" or "A"))) return (null, "with a flange or a number no save has shown");
            for (var k = 0; k < n; k++) braces.Add(new(flanges[k].Text[0], from[k].Double, along ? to[k].Double : null));
        }
        return (braces, null);
    }

    /// <summary>Puts these braces in the record in place of those it has; with none it is as SAP2000 makes a new one.</summary>
    public static void Set(Value record, IReadOnlyList<Brace> braces)
    {
        if (!Is(record)) throw new InvalidDataException("The frame's steel overwrites are not of the shape SAP2000 26.3 saved.");
        var r = record.Items!;
        r[Given].Number = braces.Count > 0 ? 2 : 1;
        (r[PointByte].Number, r[UniformByte].Number) = (0, 0);
        Fill(r, Points, braces, false);
        Fill(r, Lengths, braces, true);
    }

    /// <summary>The model's own record of a frame's braces: 1, the frame's place, a byte, and the points and the lengths, three lists each (the points' third is empty).</summary>
    internal static Value OfModel(Value blank, int frame, IReadOnlyList<Brace> braces)
    {
        var r = blank.Items!;
        (r[0].Number, r[1].Number) = (1, frame);
        Fill(r, 3, braces, false);
        Fill(r, 7, braces, true);
        return blank;
    }

    static void Fill(List<Value> r, int at, IReadOnlyList<Brace> braces, bool along)
    {
        var own = braces.Where(b => b.To is not null == along).ToList();
        r[at].Number = own.Count;
        var none = braces.Count == 0;
        List(r[at + 1], none ? ["~NothingString~"] : own.Select(b => b.Flange.ToString()), t => { var v = new Value { Kind = Kind.Text, Bytes = [] }; SdbEdits.SetText(v, t); return v; });
        List(r[at + 2], none ? [0.0] : own.Select(b => b.From), Number);
        if (along) List(r[at + 3], none ? [0.0] : own.Select(b => b.To!.Value), Number);
        static Value Number(double d) => new() { Kind = Kind.Double, Bytes = BitConverter.GetBytes(d) };
        static void List<T>(Value list, IEnumerable<T> of, Func<T, Value> make)
        {
            var items = of.Select(make).ToList();
            (list.Items, list.Rows, list.Columns) = items.Count == 0 ? (null, 0, 0) : (items, 1, items.Count);
        }
    }

    /// <summary>Takes the bracing that has a place in the file out of the kept settings, by frame; the rest stays beside it. Rows by an absolute distance go in as the
    /// part of the frame's length SAP2000 says it is, and a brace of both flanges as one of each.</summary>
    public static (List<SapKept.Item> Left, Dictionary<string, List<Brace>> Braces) Split(List<SapKept.Item> kept, Dictionary<string, List<Dictionary<string, string>>> tables)
    {
        var braces = new Dictionary<string, List<Brace>>(StringComparer.Ordinal);
        var rows = kept.Where(k => k.Table is Point or Uniform).GroupBy(k => (k.Table, k.Object)).Select(g => (Items: g.ToList(), Frame: g.FirstOrDefault(k => k.Field == "Frame")?.Value ?? "")).ToList();
        var gone = new HashSet<SapKept.Item>();
        foreach (var frame in rows.GroupBy(r => r.Frame))
        {
            var length = new Lazy<double?>(() => LengthOf(tables, frame.Key));
            var each = frame.Select(r => One(r.Items, length)).ToList();
            if (each.Contains(null)) continue;
            braces[frame.Key] = [.. each.SelectMany(b => b!).Distinct()];
            gone.UnionWith(frame.SelectMany(r => r.Items));
        }
        return (kept.Where(k => !gone.Contains(k)).ToList(), braces);
    }

    static List<Brace>? One(List<SapKept.Item> row, Lazy<double?> length)
    {
        string At(string field) => row.Find(k => k.Field.Equals(field, StringComparison.OrdinalIgnoreCase))?.Value ?? "";
        var relative = DesignSelections.SapDistance(At("DistType")) switch { "RelDist" or "" => true, "AbsDist" => false, _ => (bool?)null };
        var along = row[0].Table == Uniform;
        double? Place(string end)
        {
            if (relative is not { } r || !E2kText.TryNumber(At((r ? "RelDist" : "AbsDist") + end), out var v)) return null;
            v = r ? v : length.Value is { } l && l > 0 ? v / l : -1;
            return v is >= 0 and <= 1.000001 ? Math.Min(v, 1) : null;
        }
        var flanges = At("Type") switch { "Top" => "T", "Bottom" => "B", "All" or "Both" => "TB", _ => "" };
        if (flanges.Length == 0 || Place(along ? "A" : "") is not { } from || (along ? Place("B") : 0) is not { } to) return null;
        return [.. flanges.Select(f => new Brace(f, from, along ? to : null))];
    }

    static Dictionary<string, string>? Row(Dictionary<string, List<Dictionary<string, string>>> tables, string table, string field, string? value) =>
        value is null ? null : tables.GetValueOrDefault(table)?.Find(r => r.GetValueOrDefault(field) == value);

    static double? LengthOf(Dictionary<string, List<Dictionary<string, string>>> tables, string frame)
    {
        if (Row(tables, "CONNECTIVITY - FRAME", "Frame", frame) is not { } ends || ends.GetValueOrDefault("IsCurved") == "Yes") return null;
        double[]? At(string end) => Row(tables, "JOINT COORDINATES", "Joint", ends.GetValueOrDefault(end)) is { } j && !(j.GetValueOrDefault("CoordType") ?? "").StartsWith("Cyl", StringComparison.OrdinalIgnoreCase)
            && new[] { ("GlobalX", "XorR"), ("GlobalY", "Y"), ("GlobalZ", "Z") }.Select(k => E2kText.TryNumber(j.GetValueOrDefault(k.Item1) ?? j.GetValueOrDefault(k.Item2) ?? "", out var v) ? v : double.NaN).ToArray() is var p && !p.Any(double.IsNaN) ? p : null;
        return At("JointI") is { } a && At("JointJ") is { } b ? Math.Sqrt(a.Zip(b).Sum(x => (x.First - x.Second) * (x.First - x.Second))) : null;
    }

    // A brace of both flanges is the same as one of each, which is how the Engine writes it.
    static bool Same(List<Brace> a, List<Brace> b) => Alike(Each(a), Each(b));
    static List<Brace> Each(List<Brace> braces) => [.. braces.SelectMany(b => b.Flange == 'A' ? new[] { b with { Flange = 'T' }, b with { Flange = 'B' } } : [b]).Distinct()];
    static bool Alike(List<Brace> a, List<Brace> b) => a.Count == b.Count && a.TrueForAll(x => b.Exists(y => x.Flange == y.Flange && Near(x.From, y.From) && x.To is null == y.To is null && Near(x.To ?? 0, y.To ?? 0)));
    static bool Near(double a, double b) => Math.Abs(a - b) <= 1e-9;

    static string Say(Brace b) => $"{(b.Flange == 'T' ? "top" : b.Flange == 'A' ? "both flanges" : "bottom")} {E2kText.Number(b.From)}{(b.To is { } to ? " to " + E2kText.Number(to) : "")}";

    /// <summary>The steps that bring the file's frames to these braces: only what differs.</summary>
    public static List<(string What, Action<SdbEdits> Step)> Steps(Dictionary<string, List<Brace>> was, Dictionary<string, List<Brace>> now, Func<string, bool> inModel)
    {
        var steps = new List<(string, Action<SdbEdits>)>();
        foreach (var frame in now.Keys.Union(was.Keys).Where(inModel))
        {
            var to = now.GetValueOrDefault(frame) ?? [];
            if (Same(was.GetValueOrDefault(frame) ?? [], to)) continue;
            steps.Add(($"frame {frame}'s lateral bracing: {(to.Count == 0 ? "left to the program" : string.Join(", ", to.Select(Say)))}", e => e.SetBracing(frame, to)));
        }
        return steps;
    }

    /// <summary>The rows of SAP2000's two tables for these braces of a frame.</summary>
    public static IEnumerable<(string Table, List<(string Field, string Value)> Row)> Rows(string frame, IReadOnlyList<Brace> braces) => braces.Select(b => (b.To is null ? Point : Uniform,
        new List<(string, string)> { ("Frame", frame), ("Type", b.Flange == 'T' ? "Top" : b.Flange == 'A' ? "All" : "Bottom"), ("DistType", "RelDist") }
            .Concat(b.To is { } to ? [("RelDistA", N(b.From)), ("RelDistB", N(to))] : new[] { ("RelDist", N(b.From)) }).ToList()));

    /// <summary>The bracing of these kept settings as the file holds it, in SAP2000's own words: what the Run asks SAP2000 for, and sends when it is not there.</summary>
    public static List<SapKept.Item> InWords(List<SapKept.Item> kept, Dictionary<string, List<Dictionary<string, string>>> tables)
    {
        var (left, braces) = Split(kept, tables);
        var rows = braces.SelectMany(b => Rows(b.Key, b.Value)).ToList();
        return [.. left, .. rows.SelectMany((r, n) => r.Row.Select(v => new SapKept.Item(r.Table, "#Frame", "brace " + (n + 1).ToString(CultureInfo.InvariantCulture), v.Field, v.Value)))];
    }

    static string N(double v) => v.ToString("R", CultureInfo.InvariantCulture);
}
