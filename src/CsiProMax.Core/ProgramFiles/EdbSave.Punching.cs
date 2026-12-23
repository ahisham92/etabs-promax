using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Punching shear overwrites (set_punching_overwrite; tonight's checklist 2026-12-14, 00-base and run copy), written into
/// the joint's own record as ETABS 23.2 Ultimate saved them (EdbEdits.Punching.cs: the punching-ultimate saves P0-P8 and
/// FS26 of pc-captures/tonight, and U1 of PR 846) and read back from it (EdbModel.Punching.cs). The plan compares each
/// point's lines in the two models and writes the point's whole overwrite, or takes it away (all at the defaults) when
/// the Engine deleted it. CHECK "Yes" is refused, as neither ETABS nor SAFE has
/// it (their help and lists: Program Determined and No). What no save of ETABS 23.2 shows stays refused by name: a bare "Edge" or "Corner" (ETABS keeps Edge 1 to 4 and Corner 1 to 4, and says which), and a point the file has no joint at.
/// </summary>
public static partial class EdbSave
{
    static bool IsPunchingWord(string word) => word is "PUNCHINGSHEAROVERWRITES" or "PUNCHINGSHEARPERIMETER" or "PUNCHINGSHEAROPENINGS";

    /// <summary>Takes away the Engine's overwrite lines that hold only the defaults (Program Determined, Auto, Auto, Auto,
    /// None): ETABS keeps no line for such a point (FS26's point 22, set back to Auto through its table, has none), so the
    /// file holds it as no overwrite at all.</summary>
    static void PunchingDefaults(StructuralModel m)
    {
        if (m.Passthrough.Find(s => s.Heading == SlabDefs.PunchingOverwrites) is not { } section) return;
        section.Lines.RemoveAll(l => E2kText.Tokenize(l) is { Count: 13 } t && t[0] == "PUNCHINGSHEAROVERWRITES"
            && !SlabDefs.PunchingHasOpenings(m, E2kText.Unquote(t[1]), E2kText.Unquote(t[2]))
            && string.Join(" ", t.Skip(3)) == "CHECK \"Program Determined\" LOCTYPE \"Auto\" PERIMETER \"Auto\" EFFDEPTH \"Auto\" REINFTYPE \"None\"");
    }

    /// <summary>Each point's punching lines (the overwrite, its perimeter corners and its openings), by point and story.</summary>
    static Dictionary<(string Point, string Story), string> PunchingLines(StructuralModel m)
    {
        var lines = new Dictionary<(string, string), string>();
        foreach (var heading in new[] { SlabDefs.PunchingOverwrites, SlabDefs.PunchingPerimeter, SlabDefs.PunchingOpenings })
            foreach (var line in m.Passthrough.Find(s => s.Heading == heading)?.Lines ?? [])
                if (E2kText.Tokenize(line) is { Count: > 2 } t && IsPunchingWord(t[0]))
                {
                    var key = (E2kText.Unquote(t[1]), E2kText.Unquote(t[2]));
                    lines[key] = lines.GetValueOrDefault(key, "") + string.Join(" ", t) + "\n";
                }
        return lines;
    }

    /// <summary>Why a point's overwrite cannot be written exactly, or null with the overwrite as the writer sets it.</summary>
    public static string? PunchingOf(SlabDefs.Punching? p, out EdbEdits.Punching edit)
    {
        edit = new EdbEdits.Punching(0, 0, null, 0, 0, 0, 0, 0);
        if (p is null) return null;
        var check = Array.IndexOf(EdbModel.PunchingChecks, p.Check);
        if (check < 0) return $"CHECK \"{p.Check}\": ETABS 23.2 and SAFE 20.1 have only Program Determined and No";
        var location = Array.IndexOf(EdbModel.PunchingLocations, p.Location);
        if (location < 0) return $"LOCTYPE \"{p.Location}\": ETABS 23.2 keeps Edge 1 to 4 and Corner 1 to 4, so say which one";
        var reinf = Array.IndexOf(EdbModel.PunchingReinforcements, p.Reinforcement);
        var pattern = Array.IndexOf(EdbModel.PunchingPatterns, p.Pattern);
        if (reinf < 0 || pattern < 0) return $"REINFTYPE \"{p.Reinforcement}\" REINFPAT \"{p.Pattern}\"";
        edit = new EdbEdits.Punching(check, location, p.Perimeter?.Select(k => new EdbEdits.PunchCorner(k[0], k[1], k.Length > 2 ? k[2] : 0, k.Length > 3 && k[3] != 0)).ToList(), reinf, pattern, p.Fy, p.Diameter, p.Spacing,
            p.Depth, p.Size is { } s ? (s[0], s[1], s[2]) : null,
            p.Openings?.Select(o => new EdbEdits.PunchOpening(o.Circle ? 1 : 0, o.X, o.Y, o.Circle ? 0 : o.Width, o.Circle ? 0 : o.Height, o.Circle ? 0 : o.Angle, o.Circle ? o.Width : 0)).ToList());
        return null;
    }

    /// <summary>Whether a frame, an area, a tendon or a joint of its own stands on the plan point at the story.</summary>
    static bool OnStory(StructuralModel m, string point, string story)
    {
        var lines = m.Lines.Where(l => l.PointI == point || l.PointJ == point).Select(l => l.Label).ToHashSet(StringComparer.Ordinal);
        var areas = m.Areas.Where(a => a.PointNames.Contains(point)).Select(a => a.Label).ToHashSet(StringComparer.Ordinal);
        return m.LineAssigns.Any(a => a.Story == story && lines.Contains(a.Label)) || m.AreaAssigns.Any(a => a.Story == story && areas.Contains(a.Label))
            || SlabDefs.Tendons(m).Any(t => t.Story == story && t.Points.Contains(point)) || m.PointAssigns.Any(a => a.Story == story && a.Point == point);
    }

    /// <summary>The points whose punching overwrite the Engine set, changed or deleted: each written or refused by name.
    /// The read-back proves the lines.</summary>
    static void PunchingPlan(StructuralModel was, StructuralModel now, Func<string, string, string?> joint, Action<string, Action<EdbEdits>> Do, Action<string, Action<EdbEdits>> First, Action<string> No)
    {
        var (before, after) = (PunchingLines(was), PunchingLines(now));
        var list = SlabDefs.PunchingList(now);
        foreach (var key in before.Keys.Union(after.Keys).Distinct())
        {
            if (before.GetValueOrDefault(key) == after.GetValueOrDefault(key)) continue;
            var (point, story) = key;
            var p = after.ContainsKey(key) ? list.Find(x => x.Point == point && x.Story == story) : null;
            var what = $"the punching shear overwrite at point {point} on {story}";
            if (after.ContainsKey(key) && p is null) { No(what + " (a perimeter without its overwrite line)"); continue; }
            if (PunchingOf(p, out var edit) is { } why) { No($"{what} ({why})"); continue; }
            if (joint(point, story) is not { } unique)
            {
                // A joint this same save draws (a tendon's end, a new floor's corner, a new column's top): found once it is
                // made (every-command run on the run copy, 2026-12-23: an overwrite at a new tendon's first point was refused
                // when both went into one save), and so is a floor's corner divided and put back whole (SAFE 22.7 file 2).
                if (p is null || now.Point(point) is not { } at || now.StoryIndex(story) is not (var k and >= 0) || !OnStory(now, point, story))
                { No(what + " (the file has no joint there)"); continue; }
                var z = now.Elevation(k);
                Do($"set {what}", e => e.SetPunching(joint(point, story) ?? e.JointAt(at.X, at.Y, z, at.Below) ?? throw new NotSupportedException($"point {point} at {story} was not made in this save"), edit));
                continue;
            }
            // One taken away goes before the objects' deletes: its joint may go with them, or with its whole story (2026-12-23).
            if (p is null) First($"take away {what}", e => e.SetPunching(unique, edit));
            else Do($"set {what}", e => e.SetPunching(unique, edit));
        }
    }
}
