using System.Globalization;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// A large ETABS Run's pier and spandrel forces of each load case and step, kept in the results folder as numbers, so that the forces the walls are designed for
/// ("Design Forces - Piers", "Design Forces - Spandrels") are added up from them when the table is opened (<see cref="DesignForces"/>). ETABS took 65 s over the
/// piers' of the large building, 439,770 rows (fault F105, 2027-01-02). Held against its own for W78t, a model of 4 wall labels and 145 design combinations:
/// 1,170 rows of the pier and 1,560 of the spandrels, all the same.
/// </summary>
internal static class WallForcesKept
{
    private const string FileName = "wall forces.bin";
    private const int Form = 1;
    /// <summary>Between the story and the label in a name here.</summary>
    internal const char Of = '\u0004';
    private static readonly string[] Forces = ["P", "V2", "V3", "T", "M2", "M3"];

    /// <summary>"Design Forces - Piers" or "- Spandrels".</summary>
    internal static bool Is(string name) => ResultTools.Norm(name) is "designforcespiers" or "designforcesspandrels";

    /// <summary>The table the forces of a design table's members stand in.</summary>
    internal static string From(string kind) => kind + " Forces";

    /// <summary>The two places of a member, in the order of the table.</summary>
    internal static string[] Places(string kind) => kind == "Pier" ? ["Top", "Bottom"] : ["Left", "Right"];

    /// <summary>Keeps the load cases' rows of these kinds ("Pier", "Spandrel"); those kept, a kind whose table is not as known being left out.</summary>
    internal static List<string> Keep(string folder, string stamp, IEnumerable<string> kinds, Func<string, TableData?> table)
    {
        var kept = new List<string>();
        var of = new List<(string Kind, string Case, double Step, List<(string Name, int Place, string Type, double[] Values)> Rows)>();
        foreach (var kind in kinds)
        {
            var from = new List<(string, string, double, List<(string, int, string, double[])>)>();
            if (!Take(kind, false, from) || from.Count == 0) continue;
            Take(kind, true, from);
            of.AddRange(from);
            kept.Add(kind);
        }
        if (kept.Count == 0) return kept;
        using var w = new BinaryWriter(File.Create(Path.Combine(folder, FileName)));
        w.Write(Form); w.Write(stamp); w.Write(of.Count);
        foreach (var (kind, c, step, rows) in of)
        {
            w.Write(kind); w.Write(c); w.Write(step); w.Write(rows.Count);
            foreach (var (name, place, type, values) in rows) { w.Write(name); w.Write((byte)place); w.Write(type); foreach (var v in values) w.Write(v); }
        }
        return kept;

        bool Take(string kind, bool steps, List<(string, string, double, List<(string, int, string, double[])>)> to)
        {
            if (table(From(kind) + (steps ? " (Step by Step)" : "")) is not { } t) return false;
            var at = new[] { "Story", kind, "OutputCase", "CaseType", "StepType", "StepNumber", "Location" }.Concat(Forces).Select(f => t.Fields.ToList().IndexOf(f)).ToArray();
            if (at.Where((a, i) => a < 0 && i is not (4 or 5)).Any()) return false;
            var places = Places(kind);
            var by = new Dictionary<(string, double), List<(string, int, string, double[])>>();
            foreach (var r in t.Rows)
            {
                string V(int i) => at[i] < 0 ? "" : r[at[i]];
                if (V(3) == "Combination" || V(3).StartsWith("LinMod", StringComparison.Ordinal) && V(4) == "Mode") continue;
                var step = steps ? double.TryParse(V(5), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : -1 : -1; // a history's is its time
                var place = Array.IndexOf(places, V(6));
                if (place < 0 || steps && step < 0) return false;
                var values = new double[6];
                for (var k = 0; k < 6; k++) if (!double.TryParse(V(7 + k), NumberStyles.Float, CultureInfo.InvariantCulture, out values[k])) return false;
                if (!by.TryGetValue((V(2), step), out var l)) { by[(V(2), step)] = l = []; to.Add((kind, V(2), step, l)); }
                l.Add((V(0) + Of + V(1), place, steps ? "" : V(4), values));
            }
            return true;
        }
    }

    /// <summary>The forces kept of one kind: each load case's, and its steps' in order, in the form the frame forces are read in (<see cref="NumericResults.Read"/>).</summary>
    internal static (Dictionary<string, NumericResults.Read> Cases, Dictionary<string, List<NumericResults.Read>> Steps)? Load(string folder, string stamp, string kind)
    {
        var file = Path.Combine(folder, FileName);
        if (!File.Exists(file)) return null;
        using var r = new BinaryReader(File.OpenRead(file));
        if (r.ReadInt32() != Form || r.ReadString() != stamp) return null;
        var cases = new Dictionary<string, NumericResults.Read>(StringComparer.Ordinal);
        var steps = new Dictionary<string, List<(double Step, NumericResults.Read Read)>>(StringComparer.Ordinal);
        for (var left = r.ReadInt32(); left > 0; left--)
        {
            var (k, c, step, n) = (r.ReadString(), r.ReadString(), r.ReadDouble(), r.ReadInt32());
            var (names, types, place, values) = (new string[n], new string[n], new double[n], Forces.Select(_ => new double[n]).ToArray());
            for (var i = 0; i < n; i++)
            {
                names[i] = r.ReadString(); place[i] = r.ReadByte(); types[i] = r.ReadString();
                for (var f = 0; f < 6; f++) values[f][i] = r.ReadDouble();
            }
            if (k != kind) continue;
            var read = new NumericResults.Read { Rows = n, Texts = [("Obj", names), ("StepType", types)], Numbers = [("ObjSta", place), .. Forces.Select((f, i) => (f, values[i]))] };
            if (step < 0) cases[c] = read;
            else { if (!steps.TryGetValue(c, out var l)) steps[c] = l = []; l.Add((step, read)); }
        }
        return (cases, steps.ToDictionary(s => s.Key, s => s.Value.OrderBy(x => x.Step).Select(x => x.Read).ToList(), StringComparer.Ordinal));
    }
}
