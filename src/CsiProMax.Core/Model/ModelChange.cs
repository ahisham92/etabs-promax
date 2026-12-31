using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace CsiProMax.Model;

/// <summary>
/// What changed between two readings of a model, put onto the model that is open. SAP2000's Interactive Database edits
/// the tables of its own names (Ahmed 2026-12-31: what ETABS has, SAP2000 has too): the tables are read before and after
/// the edit, and only what is different between the two goes into the model, so anything the tables don't hold, or hold
/// in fewer decimals, stays exactly as it was.
/// </summary>
public static class ModelChange
{
    /// <summary>
    /// The edit put onto the model open. When joints or objects themselves changed (a joint moved, a frame taken out), the
    /// plan points the model keeps them on are numbered again, so the whole second reading is taken, as Import > Add to
    /// Existing Model does; any other edit changes only its own values.
    /// </summary>
    public static StructuralModel Edit(StructuralModel open, StructuralModel before, StructuralModel after)
    {
        var (o, b, a) = (Places(open), Places(before), Places(after));
        if (b == a)
        {
            try { return Apply(open, before, after); }
            catch (InvalidOperationException) { } // the model open holds it otherwise than its tables read back
        }
        after.Target = open.Target;
        // Saved onto the file it came from, as any other edit is; but where a joint moved, that file names it by its old
        // place, so the tables as edited are the base then (Edit > Footings and the import do the same).
        var (own, names) = (after.Source, Names(after));
        after.Source = open.Source;
        if (!Names(after).SetEquals(names)) after.Source = own;
        var copy = ModelFile.FromJson(ModelFile.ToJson(open)); // what SAP2000's tables do not have (work planes, dimension lines) stays
        SapFoundations.Take(copy, after);
        return copy;
    }

    /// <summary>The joints with their places and the objects with their joints, as the .s2k names them.</summary>
    private static HashSet<string> Names(StructuralModel m) =>
        CsiTables.CsiTableText.Parse(S2k.S2kWriter.Write(m).Text)
            .Where(t => t.Key.StartsWith("CONNECTIVITY - ", StringComparison.OrdinalIgnoreCase) || t.Key.Equals("JOINT COORDINATES", StringComparison.OrdinalIgnoreCase))
            .SelectMany(t => t.Value.Select(r => t.Key + "|" + string.Join("|", r.Where(c => Regex.IsMatch(c.Key, "^(Joint([IJ]|\\d+)?|Frame|Cable|Tendon|Area|Solid|Link|XorR|Y|Z)$")).Select(c => c.Key + "=" + c.Value).Order(StringComparer.Ordinal))))
            .ToHashSet(StringComparer.Ordinal);

    private static string Places(StructuralModel m) => string.Join("\n",
        m.Stories.Select(s => $"s {s.Name} {s.Height:G6}")
            .Concat(m.Points.Select(p => $"p {p.Name} {Math.Round(p.X, 4) + 0.0:0.####} {Math.Round(p.Y, 4) + 0.0:0.####} {Math.Round(p.Below, 4) + 0.0:0.####}"))
            .Concat(m.Lines.Select(l => $"l {l.Label} {l.Kind} {l.PointI} {l.PointJ} {l.StoriesBelowI}"))
            .Concat(m.Areas.Select(x => $"a {x.Label} {x.Kind} {string.Join(",", x.PointNames)} {string.Join(",", x.StoriesBelow)}")));

    private static StructuralModel Apply(StructuralModel open, StructuralModel before, StructuralModel after)
    {
        // The file the model came from stays the one it is saved onto; the tables' own text is no source of it.
        static JsonNode Of(StructuralModel m, bool keep) { var j = JsonNode.Parse(ModelFile.ToJson(m))!; if (!keep) j["model"]!.AsObject().Remove("source"); return j; }
        return ModelFile.FromJson(Merge(Of(open, true), Of(before, false), Of(after, false))!.ToJsonString());
    }

    internal static JsonNode? Merge(JsonNode? open, JsonNode? before, JsonNode? after)
    {
        if (JsonNode.DeepEquals(before, after)) return open?.DeepClone();
        if (open is JsonObject o && before is JsonObject b && after is JsonObject a)
        {
            var made = new JsonObject();
            foreach (var name in o.Select(p => p.Key).Concat(a.Select(p => p.Key)).Distinct(StringComparer.Ordinal))
            {
                if (JsonNode.DeepEquals(b[name], a[name])) { if (o.ContainsKey(name)) made[name] = o[name]?.DeepClone(); continue; }
                if (!a.ContainsKey(name)) continue;
                made[name] = Merge(o[name], b[name], a[name]);
            }
            return made;
        }
        if (open is JsonArray ol && before is JsonArray bl && after is JsonArray al) return List(ol, bl, al);
        return after?.DeepClone();
    }

    private static JsonArray List(JsonArray open, JsonArray before, JsonArray after)
    {
        // Named things one by one (a list where two have one name, as one label on two stories, goes the other way): a changed one keeps what the tables don't say about it.
        foreach (var key in (string[])["name", "label", "id"])
        {
            if (Named(open, key) is not { } o || Named(before, key) is not { } b || Named(after, key) is not { } a) continue;
            var made = new JsonArray();
            foreach (var (name, item) in o)
                if (a.TryGetValue(name, out var now)) made.Add(b.TryGetValue(name, out var was) ? Merge(item, was, now) : now.DeepClone());
                else if (!b.ContainsKey(name)) made.Add(item.DeepClone());
            foreach (var (name, item) in a) if (!o.ContainsKey(name)) made.Add(item.DeepClone());
            return made;
        }
        // The rest by what they hold: those gone from the tables go, those new in them come in at their place.
        var gone = Count(before); foreach (var x in Count(after)) gone[x.Key] = gone.GetValueOrDefault(x.Key) - x.Value;
        var list = open.Select(x => x?.DeepClone()).ToList();
        if (open.Count == before.Count && before.Count == after.Count) return new JsonArray(list.Select((x, i) => Merge(x, before[i], after[i])).ToArray());
        if (gone.Values.Where(n => n > 0).Sum() is var going && going > 0 && gone.Where(g => g.Value > 0).Any(g => list.Count(x => Text(x) == g.Key) < g.Value)) throw new InvalidOperationException("A row to take out is not in the list.");
        list.RemoveAll(x => { var t = Text(x); if (gone.GetValueOrDefault(t) <= 0) return false; gone[t]--; return true; });
        var extra = Count(after); foreach (var x in Count(before)) extra[x.Key] = extra.GetValueOrDefault(x.Key) - x.Value;
        for (var i = 0; i < after.Count; i++)
            if (extra.GetValueOrDefault(Text(after[i])) > 0) { extra[Text(after[i])]--; list.Insert(Math.Min(i, list.Count), after[i]?.DeepClone()); }
        return new JsonArray(list.ToArray());
    }

    private static string Text(JsonNode? x) => x?.ToJsonString() ?? "null";
    private static Dictionary<string, int> Count(JsonArray list) => list.GroupBy(Text).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);

    /// <summary>The list by name, in its order; null when an item has none or two have the same.</summary>
    private static Dictionary<string, JsonNode>? Named(JsonArray list, string key)
    {
        var made = new Dictionary<string, JsonNode>(StringComparer.Ordinal);
        foreach (var x in list)
            if (x is not JsonObject o || o[key] is not JsonValue v || !made.TryAdd(v.ToJsonString(), o)) return null;
        return made;
    }
}
