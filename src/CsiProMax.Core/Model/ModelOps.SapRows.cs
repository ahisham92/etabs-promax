using System.Globalization;

namespace CsiProMax.Model;

/// <summary>SAP2000's own rows of a frame (its automatic and user hinges, its end offsets) when it is divided, joined or reversed: they stand
/// beside the words ETABS has for the same things, so each goes to its place on the new frame as well. Found by comparing with SAP2000 26.3's own
/// divide and join of the same frames (N1 and N2 of refusals-sap, 2027-01-01): a joined beam's hinge at 0.1 of its half stands at 0.05, and a
/// part keeps the end offset of its own end only. SAP2000 takes the hinges of a divided frame off, so here they go too, and the
/// answer names the frames (LosesHinges).</summary>
public static partial class ModelOps
{
    const string OffsetRows = "Frame Offset Along Length Assignments";
    static bool HingeTable(string table) => table.StartsWith("Frame Hinge Assigns ", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether dividing the frame takes hinges off it, as SAP2000's own divide does (N1, 2027-01-01).</summary>
    public static bool LosesHinges(StructuralModel m, Obj o) => m.Target == ProgramOptions.Sap2000 && o.Line
        && (PropertyDefs.HingesOf(m, o.Label, o.Story).Count > 0 || m.LineAssigns.Exists(a => a.Label == o.Label && a.Story == o.Story && (a.Tables ?? []).Any(t => HingeTable(t.Key) && t.Value.Count > 0)));

    /// <summary>The end offsets in the frame's own row: 0 at an end that is not the whole frame's.</summary>
    static void RowOffsets(LineAssign a, bool first, bool last)
    {
        if (a.Tables?.GetValueOrDefault(OffsetRows) is not { } rows) return;
        a.Tables[OffsetRows] = [.. rows.Select(r => { var x = new Dictionary<string, string>(r, r.Comparer); if (!first && x.ContainsKey("LengthI")) x["LengthI"] = "0"; if (!last && x.ContainsKey("LengthJ")) x["LengthJ"] = "0"; return x; })];
    }

    /// <summary>The frame's rows turned end for end, as its releases are: its end offsets change ends and its hinges stand as far from the other end.</summary>
    static void TurnRows(LineAssign a)
    {
        if (a.Tables?.GetValueOrDefault(OffsetRows) is { } rows)
            a.Tables[OffsetRows] = [.. rows.Select(r => { var x = new Dictionary<string, string>(r, r.Comparer); if (r.TryGetValue("LengthI", out var i) && r.TryGetValue("LengthJ", out var j)) (x["LengthI"], x["LengthJ"]) = (j, i); return x; })];
        PlaceRows(a, (a, d => 1 - d));
    }

    /// <summary>The hinge rows of <paramref name="to"/>: those of each frame given, each at the place along the new frame its rule says, or left out
    /// where that is null.</summary>
    static void PlaceRows(LineAssign to, params (LineAssign From, Func<double, double?> Where)[] parts)
    {
        var made = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
        var heads = new Dictionary<string, List<Dictionary<string, string>>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (from, where) in parts)
            foreach (var (table, rows) in (from.Tables ?? []).Where(t => HingeTable(t.Key)))
                foreach (var r in rows)
                {
                    var x = new Dictionary<string, string>(r, r.Comparer);
                    // How the frame's hinges are given and its hinge overwrites: one row a frame, the first one's.
                    if (!r.ContainsKey("DistType") && !r.ContainsKey("RelDist")) { heads.TryAdd(table, [x]); continue; }
                    if (!r.GetValueOrDefault("DistType", "RelDist").Equals("RelDist", StringComparison.OrdinalIgnoreCase)
                        || !double.TryParse(r.GetValueOrDefault("RelDist"), NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
                        throw new ArgumentException($"{new Obj(true, from.Label, from.Story)} has a hinge whose place along it is not a relative distance: take it off first.");
                    if (where(d) is not { } at) continue;
                    x["RelDist"] = E2k.E2kText.Number(Math.Round(at, 12));
                    foreach (var gone in new[] { "AbsDist", "ActualRDist", "ActualDist" }) x.Remove(gone); // the program works these out
                    (made.TryGetValue(table, out var list) ? list : made[table] = []).Add(x);
                }
        foreach (var table in (to.Tables ?? []).Keys.Where(HingeTable).ToList()) to.Tables!.Remove(table);
        if (made.Count == 0) return;
        foreach (var (table, rows) in heads) (to.Tables ??= [])[table] = rows;
        foreach (var (table, rows) in made)
            (to.Tables ??= [])[table] = [.. rows.OrderBy(r => double.Parse(r["RelDist"], CultureInfo.InvariantCulture))];
    }
}
