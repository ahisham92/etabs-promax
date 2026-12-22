using System.Text.Json;
using System.Text.RegularExpressions;
using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Tendons the Engine drew (draw_tendon, TENDON and TENDONHL/VP/ASSIGN/LOAD lines) written into the .EDB as ETABS 23.2
/// keeps them (EdbEdits.SetTendon, learnt from W01/W02 of request W on Ahmed's run copy, 2026-12-06). A new tendon gets
/// joints at its points where the file has none, as W01's 4788 and 4789; a changed one is written over in place; a tendon
/// the Engine took away is deleted as ETABS 23.2 saved W06 (FINALSAVES2, EdbEdits.TendonDelete.cs).
/// </summary>
public static partial class EdbSave
{
    internal static readonly string[] TendonWords = ["TENDON", "TENDONHL", "TENDONSP", "TENDONVP", "TENDONASSIGN", "TENDONLOAD"];

    static string TendonKey(SlabDefs.Tendon t) => JsonSerializer.Serialize(t);

    static void TendonPlan(StructuralModel was, StructuralModel now, Func<string, string, string?> joint, Action<string, Action<EdbEdits>> Do, Action<string> No, bool safe20 = false)
    {
        var before = SlabDefs.Tendons(was).ToDictionary(t => (t.Name, t.Story), TendonKey);
        var after = SlabDefs.Tendons(now);
        foreach (var t in SlabDefs.Tendons(was).Where(t => !after.Exists(a => a.Name == t.Name && a.Story == t.Story)))
        {
            // A tendon deleted, as ETABS 23.2 saved W06 (EdbEdits.TendonDelete.cs).
            var (tn, ts) = (t.Name, t.Story);
            Do($"delete tendon {tn} at {ts}", e => e.DeleteTendon(tn, ts));
        }
        foreach (var t in after)
        {
            if (before.TryGetValue((t.Name, t.Story), out var key) && key == TendonKey(t)) continue;
            var label = $"tendon {t.Name} at {t.Story}";
            // SAFE 20.1: a tendon whose strands, jacking stress or losses alone changed is written in place, as SAFE 20.1
            // saved tendon-2 and tendon-loss (EdbEdits.SetSafe20TendonLoad); anything else about it goes the ETABS way below.
            if (safe20 && key is not null && SlabDefs.Tendons(was).Find(o => o.Name == t.Name && o.Story == t.Story) is { Jack: not null } old && t.Jack is { } jk && t.Loss is { } ls
                && TendonKey(old with { Strands = t.Strands, Jack = old.Jack with { Stress = jk.Stress }, Loss = ls }) == TendonKey(t))
            {
                var (tn, ts, n, st) = (t.Name, t.Story, t.Strands, jk.Stress);
                Do($"{label}: strands {n}, jacking {E2kText.Number(st)}, {ls.Method} losses", e => e.SetSafe20TendonLoad(tn, ts, n, st, ls));
                continue;
            }
            var si = now.StoryIndex(t.Story);
            if (si <= 0) { No($"{label} (not on a story above the base)"); continue; }
            var z = now.Elevation(si);
            if (Math.Abs(t.Datum - z) > 1e-9 * Math.Max(1, Math.Abs(z))) { No($"{label} at height {E2kText.Number(t.Datum)}, off its story's level {E2kText.Number(z)}"); continue; }
            if (safe20 && (key is not null ? $"{label} changed otherwise than in its strands, jacking stress and losses in SAFE 20.1's own file" : EdbEdits.Safe20TendonRefusal(now, t)) is { } why) { No(why); continue; }
            var points = t.Points.Select(now.Point).ToList();
            if (points.Any(p => p is null) || points.Count != t.Plan.Count) { No($"{label} (a point it names is not in the model)"); continue; }
            var tendon = t;
            // A tendon drawn with no jacking: ETABS 23.2 gives it its own (W07), the first prestress patterns and stresses
            // in kN and m; in other units those numbers are not known yet.
            if (t.Jack is null)
            {
                var transfer = now.LoadPatterns.Find(p => p.Type.Equals("Prestress-Transfer", StringComparison.OrdinalIgnoreCase))?.Name;
                var final = now.LoadPatterns.Find(p => p.Type.Equals("Prestress-Final", StringComparison.OrdinalIgnoreCase))?.Name;
                if (transfer is null || final is null) { No($"{label} with no jacking in a model with no prestress patterns"); continue; }
                if (!now.Units.Force.Equals("KN", StringComparison.OrdinalIgnoreCase) || !now.Units.Length.Equals("M", StringComparison.OrdinalIgnoreCase))
                { No($"{label} with no jacking in {now.Units.Force}, {now.Units.Length}; ETABS's own jacking is known in kN and m only (W07)"); continue; } // ETABS itself
                tendon = t with { Jack = new SlabDefs.TendonJack(transfer, final, 0, "J") };
            }
            var noJack = t.Jack is null;
            Do(safe20 ? $"draw {label}: {t.Section} x {t.Strands}" : $"{label}: {t.Section} x {t.Strands}", e =>
            {
                var joints = new List<string>();
                foreach (var p in points)
                {
                    var j = joint(p!.Name, tendon.Story) ?? e.JointAt(p.X, p.Y, z, p.Below);
                    if (j is null)
                    {
                        e.NewPointName = was.Point(p.Name) is null ? p.Name : null;
                        j = e.AddJoint(p.X, p.Y, z, dz: p.Below);
                        e.NewPointName = null;
                    }
                    joints.Add(j);
                }
                if (safe20) { e.DrawSafe20Tendon(tendon, joints); return; }
                e.SetTendon(tendon.Name, tendon.Story, joints, tendon.Datum, tendon.Spans, tendon.Section, tendon.Strands, tendon.Bonded, noJack ? null : tendon.Jack, tendon.Loss, tendon.Jack);
            });
        }
    }

    /// <summary>A tendon line as the comparison holds it: ETABS 23.2 writes DATUMOFFSET 0 and MINCRADIUS 1 on every
    /// tendon the Engine draws and names a lone span "Right Cantilever" (W01, W02); the span's label is ETABS's own, not
    /// input, and the defaults are no difference.</summary>
    static string TendonNormal(string line) =>
        line.StartsWith("TENDON ", StringComparison.Ordinal) ? Regex.Replace(Regex.Replace(line, " DATUMOFFSET 0(?= |$)", ""), " MINCRADIUS 1(?= |$)", "")
        : line.StartsWith("TENDONVP ", StringComparison.Ordinal) ? Regex.Replace(line, " SPANLABEL (\"[^\"]*\"|\\S+)", "")
        : line;

    /// <summary>A file-only TENDONLOAD line of a tendon the Engine drew with no jacking: ETABS gives every tendon one
    /// (W07, J end, its own stresses), so the file holds it and the Engine does not.</summary>
    static bool TendonDefaultLoad(string line, StructuralModel m)
    {
        if (E2kText.Tokenize(line) is not ["TENDONLOAD", var n, var s, ..]) return false;
        var (name, story) = (E2kText.Unquote(n), E2kText.Unquote(s));
        return SlabDefs.Tendons(m).Any(t => t.Name == name && t.Story == story && t.Jack is null);
    }

    /// <summary>A file-only USERJOINT line of a joint a tendon of the Engine's model stands on: ETABS writes it for the
    /// tendon's points (POINTASSIGN "830" "LVL 02-TOC" USERJOINT "Yes" in W01); the Engine keeps the points as the
    /// tendon's.</summary>
    static bool TendonUserJoint(string line, StructuralModel m)
    {
        if (E2kText.Tokenize(line) is not ["POINTASSIGN", var p, var s, "USERJOINT", "\"Yes\""]) return false;
        var (point, story) = (E2kText.Unquote(p), E2kText.Unquote(s));
        return SlabDefs.Tendons(m).Any(t => t.Story == story && t.Points.Contains(point));
    }
}
