using System.Text;
using CsiProMax.E2k;
using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Design > Lateral Bracing of a steel frame, a composite beam's construction and strength bracing and its additional sections with studs, in the
/// frame's own records of the .EDB. Their places are from ETABS Ultimate 23.2's own saves of rows put in through its tables, one save a table
/// (TB, 2026-12-31): until then the Engine kept them in the file's Comments and Log and put them in at its Run.
/// A list has one kind of distance: a number at its start says relative or absolute. A steel frame's places are always parts of its length.
/// </summary>
internal static class EdbBracing
{
    /// <summary>One brace or stud section: T, B or A for the flange (a space for studs), its place, its end for one along a length, and its studs.</summary>
    internal sealed record Part(char Flange, bool Absolute, double From, double? To, int Studs);

    /// <summary>Each table, whether its rows are along a length, and the end of its fields' names in the composite beam's record; null for a steel frame.</summary>
    internal static readonly (string Table, bool Along, string? Field)[] Lists =
    [
        ("Steel Frame Lateral Bracing - Point", false, null), ("Steel Frame Lateral Bracing - Uniform", true, null),
        ("Composite Beam Construction Bracing - Point", false, "PointsC"), ("Composite Beam Construction Bracing - Uniform", true, "PartsC"),
        ("Composite Beam Strength Bracing - Point", false, "Points"), ("Composite Beam Strength Bracing - Uniform", true, "Parts"),
        (DesignSelections.AddedStuds, true, "Studs"),
    ];

    internal static bool Has(string table) => Array.Exists(Lists, l => l.Table.Equals(table, StringComparison.OrdinalIgnoreCase));

    const string Flanges = "TBA";
    static readonly string[] Words = ["Top", "Bottom", "All"];

    /// <summary>An object's rows of one table; null when one of them is not a place along the frame.</summary>
    internal static List<Part>? Of(Assign? a, string table)
    {
        var along = Array.Find(Lists, l => l.Table == table).Along;
        var parts = new List<Part>();
        foreach (var r in a is null ? [] : AssignTables.Rows(a, table))
        {
            var absolute = (r.GetValueOrDefault("DistType") ?? "").StartsWith("Abs", StringComparison.OrdinalIgnoreCase);
            var dist = absolute ? "AbsDist" : "RelDist";
            var flange = table == DesignSelections.AddedStuds ? ' ' : Array.IndexOf(Words, r.GetValueOrDefault("Type") ?? "") is >= 0 and var w ? Flanges[w] : '?';
            double? to = null;
            if (flange == '?' || !E2kText.TryNumber(r.GetValueOrDefault(along ? dist + "S" : dist) ?? "", out var from)) return null;
            if (along) { if (!E2kText.TryNumber(r.GetValueOrDefault(dist + "E") ?? "", out var end)) return null; to = end; }
            parts.Add(new(flange, absolute, from, to, flange == ' ' && E2kText.TryNumber(r.GetValueOrDefault("NumStuds") ?? "", out var n) ? (int)n : 0));
        }
        return parts;
    }

    /// <summary>The same places. A distance the file has as a part of the length, or the other way round, is compared by its frame's length where that is told.</summary>
    internal static bool Same(List<Part> a, List<Part> b, double length = 0) => a.Count == b.Count && a.Zip(b).All(p => p.First.Flange == p.Second.Flange && p.First.Studs == p.Second.Studs
        && Near(p.First.From, p.First.Absolute, p.Second.From, p.Second.Absolute, length) && p.First.To is null == p.Second.To is null && Near(p.First.To ?? 0, p.First.Absolute, p.Second.To ?? 0, p.Second.Absolute, length));

    static bool Near(double a, bool aAbsolute, double b, bool bAbsolute, double length)
    {
        if (aAbsolute != bAbsolute) { if (length <= 0) return false; if (aAbsolute) a /= length; else b /= length; }
        return Math.Abs(a - b) <= 1e-6 * Math.Max(1, Math.Abs(a));
    }

    internal static string Say(List<Part> parts) => parts.Count == 0 ? "none" : string.Join(", ", parts.Select(p => (p.Flange == ' ' ? $"{p.Studs} studs" : Words[Flanges.IndexOf(p.Flange)].ToLowerInvariant())
        + $" {E2kText.Number(p.From)}{(p.To is { } to ? " to " + E2kText.Number(to) : "")}"));

    static List<Dictionary<string, string>> Rows(IEnumerable<Part> parts) => [.. parts.Select(p =>
    {
        var r = new Dictionary<string, string>();
        var dist = p.Absolute ? "AbsDist" : "RelDist";
        if (p.Flange != ' ') r["Type"] = Words[Flanges.IndexOf(p.Flange)];
        r["DistType"] = dist;
        r[p.To is null ? dist : dist + "S"] = E2kText.Number(Math.Round(p.From, 9));
        if (p.To is { } to) r[dist + "E"] = E2kText.Number(Math.Round(to, 9));
        if (p.Flange == ' ') r["NumStuds"] = E2kText.Number(p.Studs);
        return r;
    })];

    /// <summary>The rows a frame's records hold, by table; a list in a way no save has shown is left out.</summary>
    /// <param name="length">The distance between the frame's ends: a steel frame's absolute distances are kept as parts of it.</param>
    internal static Dictionary<string, List<Dictionary<string, string>>> Read(Value frame, Value? beam, Func<double> length)
    {
        var o = new Dictionary<string, List<Dictionary<string, string>>>();
        foreach (var (table, along, field) in Lists)
        {
            var (record, first) = field is null ? (frame.Field("LateralBrace"), along ? 6 : 2) : (beam, 0);
            if (record?.Items is not { } f) continue;
            if (field is not null) first = f.FindIndex(v => v.Name == field) + 1;
            if (first < 1 || f.Count < first + 3 || f[first].Number is not (> 0 and var n)) continue;
            // The steel record's own number of each list stands after a byte for the points; the lengths have none.
            var absolute = field is null ? !along && f[1].Number == 1 : f[first - 1].Number == 1;
            List<Value> of = f[first + 1].Items ?? [], from = f[first + 2].Items ?? [], to = along ? f[first + 3].Items ?? [] : [];
            if (of.Count != n || from.Count != n || along && to.Count != n || field != "Studs" && of.Exists(v => v.Text is not ("T" or "B" or "A"))) continue;
            var by = field is null && absolute ? length() : 1;
            o[table] = Rows(Enumerable.Range(0, (int)n).Select(k => new Part(field == "Studs" ? ' ' : of[k].Text[0], absolute, from[k].Double * by, along ? to[k].Double * by : null, field == "Studs" ? (int)of[k].Number : 0)));
        }
        return o;
    }

    /// <summary>One kind of distance for a list: rows of both kinds go in as parts of the length.</summary>
    static List<Part> OneKind(IReadOnlyList<Part> parts, double length, bool relative)
    {
        if (!relative && (parts.All(p => p.Absolute) || !parts.Any(p => p.Absolute))) return [.. parts];
        return [.. parts.Select(p => p.Absolute ? p with { Absolute = false, From = Math.Min(p.From / length, 1), To = p.To is { } to ? Math.Min(to / length, 1) : null } : p)];
    }

    static Value Number(double d) => new() { Kind = Kind.Double, Bytes = BitConverter.GetBytes(d) };
    static Value Whole(long n) => new() { Kind = Kind.Int32, Number = n };
    static Value Word(string t) => new() { Kind = Kind.Text, Bytes = Encoding.UTF8.GetBytes(t) };

    static void Fill(Value list, IEnumerable<Value> of)
    {
        var items = of.ToList();
        (list.Items, list.Rows, list.Columns) = items.Count == 0 ? (null, 0, 0) : (items, 1, items.Count);
    }

    /// <summary>Puts a composite beam's list into its record, all of one kind of distance.</summary>
    internal static void SetBeam(Value record, string field, IReadOnlyList<Part> parts, double length)
    {
        var f = record.Items!;
        var at = f.FindIndex(v => v.Name == field);
        var own = OneKind(parts, length, false);
        (f[at].Number, f[at + 1].Number) = (own.Count > 0 && own[0].Absolute ? 1 : 0, own.Count);
        Fill(f[at + 2], own.Select(p => field == "Studs" ? Whole(p.Studs) : Word(p.Flange.ToString())));
        Fill(f[at + 3], own.Select(p => Number(p.From)));
        if (field is not ("Points" or "PointsC")) Fill(f[at + 4], own.Select(p => Number(p.To!.Value)));
    }

    /// <summary>Puts a steel frame's points and lengths into its brace record (points at 2, lengths at 6) or, a byte apart, into its design record from "Number" on.</summary>
    internal static void SetSteel(List<Value> f, int points, int lengths, IReadOnlyList<Part> at, IReadOnlyList<Part> along, double length)
    {
        f[points - 1].Number = at.Count > 0 && at.All(p => p.Absolute) ? 1 : 0;
        foreach (var (first, own) in new[] { (points, OneKind(at, length, true)), (lengths, OneKind(along, length, true)) })
        {
            f[first].Number = own.Count;
            Fill(f[first + 1], own.Select(p => Word(p.Flange.ToString())));
            Fill(f[first + 2], own.Select(p => Number(p.From)));
            if (first == lengths) Fill(f[first + 3], own.Select(p => Number(p.To!.Value)));
        }
    }
}

public sealed partial class EdbEdits
{
    /// <summary>Gives a frame the bracing and stud sections it has in the Engine, all lists of the design at once (Ahmed 2026-12-31: the places ETABS itself used).</summary>
    internal void SetBracing(string frame, IReadOnlyDictionary<string, List<EdbBracing.Part>> lists)
    {
        var record = Find(List(ObjectsSection, FrameList, "frames"), FName, frame, "frame", "Frame", 17);
        var length = LengthOf(record);
        if (lists.Keys.Any(t => t.StartsWith("Steel", StringComparison.Ordinal)))
        {
            var (points, lengths) = (lists.GetValueOrDefault(EdbBracing.Lists[0].Table) ?? [], lists.GetValueOrDefault(EdbBracing.Lists[1].Table) ?? []);
            var at = record.Items!.FindIndex(v => v.Name == "LateralBrace");
            if (at < 0) throw NoTemplate($"frame {frame}'s lateral bracing");
            var none = points.Count + lengths.Count == 0;
            if (none) record.Items[at] = new() { Kind = record.Items[at].Kind, Name = "LateralBrace" };
            else
            {
                var brace = record.Items[at] = Named(Blank("FrameLateralBrace", 1), "LateralBrace");
                brace.Items![0].Number = 1;
                EdbBracing.SetSteel(brace.Items, 2, 6, points, lengths, length);
            }
            // The program's design of the frame, when it has one, holds them a second time.
            if (SteelDesignOf(record) is { } d && d.Items!.FindIndex(v => v.Name == "Braces") is > 0 and var mode)
            {
                d.Items[mode].Number = none ? 1 : 2;
                if (d.Items[mode + 1].Items is not { Count: >= 9 } held) throw NoTemplate($"frame {frame}'s lateral bracing in its steel design");
                EdbBracing.SetSteel(held, 1, 5, points, lengths, length);
            }
        }
        if (lists.Keys.Any(t => t.StartsWith("Composite", StringComparison.Ordinal)))
        {
            var beam = CompositeDesign(frame, record, false);
            foreach (var (table, _, field) in EdbBracing.Lists) if (field is not null && lists.TryGetValue(table, out var parts)) EdbBracing.SetBeam(beam, field, parts, length);
        }
        Changed();
    }
}
