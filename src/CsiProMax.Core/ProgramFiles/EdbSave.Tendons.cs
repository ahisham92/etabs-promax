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
        // The file's tendons as the story steps leave them, raised with their stories (EdbEdits.TendonAndRebarHeights).
        double Up(string story) => (was.StoryIndex(story), now.StoryIndex(story)) is var (a, b) && a >= 0 && b >= 0 && Math.Abs(now.Elevation(b) - was.Elevation(a)) is var by and > 1e-9 ? now.Elevation(b) - was.Elevation(a) : 0;
        var held = SlabDefs.Tendons(was).Select(t => SlabDefs.Raised(t, Up(t.Story))).ToList();
        var before = held.ToDictionary(t => (t.Name, t.Story), TendonKey);
        var after = SlabDefs.Tendons(now);
        foreach (var t in held.Where(t => !after.Exists(a => a.Name == t.Name && a.Story == t.Story)))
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
            if (safe20 && key is not null && held.Find(o => o.Name == t.Name && o.Story == t.Story) is { Jack: not null } old && t.Jack is { } jk && t.Loss is { } ls
                && TendonKey(old with { Strands = t.Strands, Jack = old.Jack with { Stress = jk.Stress }, Loss = ls, Layer = t.Layer }) == TendonKey(t))
            {
                var (tn, ts, n, st, layer) = (t.Name, t.Story, t.Strands, jk.Stress, t.Layer);
                Do($"{label}: strands {n}, jacking {E2kText.Number(st)}, {ls.Method} losses" + (layer == old.Layer ? "" : $", layer {layer}"), e => { e.SetSafe20TendonLoad(tn, ts, n, st, ls); e.SetSafe20TendonLayer(tn, ts, layer); });
                continue;
            }
            var si = now.StoryIndex(t.Story);
            if (si <= 0) { No($"{label} (not on a story above the base)"); continue; }
            var z = now.Elevation(si);
            if (Math.Abs(t.Datum - z) > 1e-9 * Math.Max(1, Math.Abs(z))) { No($"{label} at height {E2kText.Number(t.Datum)}, off its story's level {E2kText.Number(z)}"); continue; }
            var points = t.Points.Select(now.Point).ToList();
            if (points.Any(p => p is null) || points.Count != t.Plan.Count) { No($"{label} (a point it names is not in the model)"); continue; }
            var tendon = t;
            if (safe20)
            {
                // SAFE's own jacking when none is given: what its Draw Tendons gave tendon-new.FDB, in the file's units.
                if (t.Jack is null)
                {
                    var (tr, fi) = (now.LoadPatterns.Find(p => p.Type.Equals("Prestress-Transfer", StringComparison.OrdinalIgnoreCase))?.Name, now.LoadPatterns.Find(p => p.Type.Equals("Prestress-Final", StringComparison.OrdinalIgnoreCase))?.Name);
                    if (ModelUnits.ForceKn(now.Units.Force) is not { } kn || ModelUnits.LengthM(now.Units.Length) is not { } len) { No($"{label} with no jacking in {now.Units.Force}, {now.Units.Length}"); continue; }
                    // A model without both prestress patterns: the tendon with no load pattern, which reads back as one with no jacking, as in an .EDB (2027-01-02).
                    if (tr is null || fi is null) (tr, fi) = ("", "");
                    var psi = 0.0044482216152605 / kn / Math.Pow(0.0254 / len, 2);
                    tendon = t with { Jack = new SlabDefs.TendonJack(tr, fi, 216000 * psi, "J"), Loss = t.Loss ?? new SlabDefs.TendonLoss("Fixed", 27000 * psi, 13500 * psi) };
                }
                if (EdbEdits.Safe20TendonRefusal(now, tendon) is { } why) { No(why); continue; }
                var (depth, units, redrawn) = (SlabDefs.SlabThicknessAt(now, t.Story, t.Plan)!.Value, now.Units, key is not null);
                var unlike = t.Jack is null ? "with no jacking given" + (tendon.Jack!.TransferPattern.Length == 0 ? " (loads nothing until the model has both prestress patterns and the tendon its jacking)" : "") : redrawn ? "drawn again with other values" : EdbEdits.Safe20TendonUnlike(now, tendon);
                Do($"draw {label}: {t.Section} x {t.Strands}", e =>
                {
                    if (redrawn) e.DeleteTendon(tendon.Name, tendon.Story);
                    e.DrawSafe20Tendon(tendon, TendonJoints(e), units, depth, unlike);
                });
                continue;
            }
            // A tendon drawn with no jacking: ETABS 23.2 gives it its own (W07), the first prestress patterns and stresses
            // in kN and m, here turned into the file's units. A model without both prestress patterns (2026-12-23,
            // tendons from a .dxf floor plan) gets the same tendon with no load pattern, which reads back as one with no
            // jacking. No save shows either, so the step says so.
            var (noJack, unlikeW07) = (t.Jack is null, "");
            double? known = ModelUnits.LengthM(now.Units.Length) is { } fileM ? fileM * fileM / ModelUnits.ForceKn(now.Units.Force) : null;
            if (noJack && known is null) { No($"{label} with no jacking in {now.Units.Force}, {now.Units.Length}"); continue; }
            var stressUnit = known ?? 1;
            if (noJack)
            {
                var transfer = now.LoadPatterns.Find(p => p.Type.Equals("Prestress-Transfer", StringComparison.OrdinalIgnoreCase))?.Name;
                var final = now.LoadPatterns.Find(p => p.Type.Equals("Prestress-Final", StringComparison.OrdinalIgnoreCase))?.Name;
                if (transfer is not null && final is not null) tendon = t with { Jack = new SlabDefs.TendonJack(transfer, final, 0, "J") };
                else unlikeW07 = " (loads nothing until the model has a transfer and a final prestress pattern and the tendon is given its jacking)";
                if (stressUnit != 1) unlikeW07 += $" (the program's own jacking and losses, turned into {now.Units.Force}, {now.Units.Length})";
                // The stresses in N and mm are ETABS's own (V2, 2026-12-31). ETABS made the two patterns and their cases itself there: the Engine leaves that to the engineer.
                if (transfer is null || final is null) unlikeW07 += NotProvenMark;
            }
            Do($"{label}: {t.Section} x {t.Strands}{unlikeW07}", e => e.SetTendon(tendon.Name, tendon.Story, TendonJoints(e), tendon.Datum, tendon.Spans, tendon.Section, tendon.Strands, tendon.Bonded, noJack ? null : tendon.Jack, tendon.Loss, tendon.Jack, stressUnit, tendon.Layer, tendon.MinRadius ?? SlabDefs.DefaultMinRadius(now.Units), ModelUnits.LengthM(now.Units.Length) ?? 1, supportTypes: SlabDefs.SupportTypes(now, tendon.Name, tendon.Story)));

            List<string> TendonJoints(EdbEdits e)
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
                return joints;
            }
        }
    }

    /// <summary>A tendon line as the comparison holds it: ETABS 23.2 writes DATUMOFFSET 0 and a MINCRADIUS of 1 m on every
    /// tendon the Engine draws and names a lone span "Right Cantilever" (W01, W02); the span's label is ETABS's own, not
    /// input, and the defaults are no difference.</summary>
    static string TendonNormal(string line, Units units) =>
        line.StartsWith("TENDON ", StringComparison.Ordinal) ? Regex.Replace(Regex.Replace(line, " DATUMOFFSET 0(?= |$)", ""), " MINCRADIUS ([^ ]+)", r => E2k.E2kText.TryNumber(r.Groups[1].Value, out var v) && Math.Abs(v - SlabDefs.DefaultMinRadius(units)) < 1e-6 * v ? "" : r.Value)
        : line.StartsWith("TENDONVP ", StringComparison.Ordinal) ? Regex.Replace(line, " SPANLABEL (\"[^\"]*\"|\\S+)", "")
        // ETABS keeps a support's place to seven figures (0.15789473), the Engine's own to nine. What a support is (a column strip's line, a wall)
        // is the program's own finding too: 0.5.0 refused the save of every new tendon of two or more spans over it.
        : line.StartsWith("TENDONSP ", StringComparison.Ordinal) ? Regex.Replace(Regex.Replace(line, " SUPPORTTYPE (\"[^\"]*\"|\\S+)", ""), " RD ([^ ]+)", r => E2k.E2kText.TryNumber(r.Groups[1].Value, out var v) ? " RD " + E2kText.Number(Math.Round(v, 6)) : r.Value)
        : line;

    /// <summary>The jacking stress and fixed losses ETABS gives a tendon drawn with none, in a model's units: 216000, 27000 and
    /// 13500 psi in a U.S. model (its own etabs-PT-SL-v20.e2k example), and W07's 1488, 186 and 93 MPa in a metric one.</summary>
    public static (double Stress, double Stressing, double LongTerm)? DefaultJacking(Units units)
    {
        if (ModelUnits.ForceKn(units.Force) is not { } kn || ModelUnits.LengthM(units.Length) is not { } len) return null;
        var us = units.Force.Equals("LB", StringComparison.OrdinalIgnoreCase) || units.Force.Equals("KIP", StringComparison.OrdinalIgnoreCase);
        var k = (us ? 0.0044482216152605 / (0.0254 * 0.0254) : 1000) / kn * len * len; // one psi, or one MPa, in the model's units
        double In(double v) => Math.Round(v * k, 9);
        return us ? (In(216000), In(27000), In(13500)) : (In(1488), In(186), In(93));
    }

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
