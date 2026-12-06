using CsiProMax.E2k;
using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Floor vibration excitation sets in the .EDB, as ETABS 23.2 saved Q02 of batch Q (2026-12-06; Ahmed 2026-12-06: the
/// every-button test's set CPM-EX must save). Section 8 keeps them in a list just before the concrete shell preferences,
/// one FloorVibrationExcitationData@2 record each: name, excitation and response joints by their unique names, the
/// steady state function, a 1, the last frequency (a whole number), the damping coefficient, a 1, the modal case, a 1 and
/// a GUID. The .e2k says FLOORVIBRATIONEXCITATIONSET "CPM-EX" STORY "Story2" TYPE "Walking" EXCITATIONPOINT "5"
/// RESPONSEPOINT "1" MODALCASE "Modal" STEADYSTATEFUNC "UnifSS" HYSTERETICDAMPINGSTIFFNESSCOEF 0.05 LASTFREQUENCY 20.
/// Which of the three 1s is the type is not known from one save, so only Walking is written; any other type is named.
/// </summary>
public static class EdbFloorVibration
{
    public const string Heading = "FLOOR VIBRATION EXCITATION SET";
    public const string Key = "FLOORVIBRATIONEXCITATIONSET";
}

public sealed partial class EdbEdits
{
    /// <summary>Adds a Walking floor vibration excitation set as Q02 of batch Q: the joints by their unique names.</summary>
    public void AddFloorVibrationSet(string name, string excitationJoint, string responseJoint, string function, string modalCase, double damping, int lastFrequency)
    {
        var list = Model.Section(DesignSection).Field("FloorVibrationSets") ?? throw NoTemplate("the floor vibration excitation set list");
        list.Items ??= [];
        if (list.Items.Any(r => r.Field("Name")?.Text == name)) throw Refused($"a second floor vibration excitation set named {name}");
        PlaceIn(3, modalCase, "load case");
        if (!FunctionRecords().Any(r => r.Field("Name")?.Text == function)) throw new InvalidDataException($"The model has no function {function}.");
        var x = Blank("FloorVibrationExcitationData", 2);
        var f = x.Items!;
        SetText(f[0], name);
        SetText(f[1], excitationJoint);
        SetText(f[2], responseJoint);
        SetText(f[3], function);
        f[4].Number = 1;
        f[5].Number = lastFrequency;
        SetDoubles(f, (6, damping));
        f[7].Number = 1;
        SetText(f[8], modalCase);
        f[9].Number = 1;
        SetText(f[10], Guid.NewGuid().ToString("D"));
        list.Items.Add(x);
        Changed();
    }
}

public static partial class EdbSave
{
    /// <summary>New floor vibration excitation sets of Q02's shape are added; any other, a change or a delete is named.</summary>
    static void FloorVibrationPlan(StructuralModel was, StructuralModel now, Func<string, string, string?> joint, Action<string, Action<EdbEdits>> Do, Action<string> No)
    {
        static Dictionary<string, List<string>> Sets(StructuralModel m) => m.Passthrough.Where(x => x.Heading == EdbFloorVibration.Heading).SelectMany(x => x.Lines)
            .Select(E2kText.Tokenize).Where(t => t.Count > 1 && t[0] == EdbFloorVibration.Key).GroupBy(t => E2kText.Unquote(t[1])).ToDictionary(g => g.Key, g => g.SelectMany(t => t).ToList());
        var (a, b) = (Sets(was), Sets(now));
        foreach (var (name, t) in b)
        {
            if (a.TryGetValue(name, out var old)) { if (!old.SequenceEqual(t)) No($"changing floor vibration excitation set {name}"); continue; }
            var w = new Dictionary<string, string>(StringComparer.Ordinal);
            var odd = (t.Count - 2) % 2 != 0 || t.Count(x => x == EdbFloorVibration.Key) != 1;
            for (var i = 2; !odd && i + 1 < t.Count; i += 2) odd |= !w.TryAdd(t[i], E2kText.Unquote(t[i + 1]));
            string[] keys = ["STORY", "TYPE", "EXCITATIONPOINT", "RESPONSEPOINT", "MODALCASE", "STEADYSTATEFUNC", "HYSTERETICDAMPINGSTIFFNESSCOEF", "LASTFREQUENCY"];
            if (odd || w.Count != keys.Length || keys.Any(k => !w.ContainsKey(k)) || w["TYPE"] != "Walking"
                || !E2kText.TryNumber(w["HYSTERETICDAMPINGSTIFFNESSCOEF"], out var damping) || !E2kText.TryNumber(w["LASTFREQUENCY"], out var last) || last != Math.Round(last) || last < 1)
            {
                No($"floor vibration excitation set {name} ({string.Join(" ", t)}); ETABS's save (Q02 of batch Q) showed a Walking set with these words only");
                continue;
            }
            var (story, ep, rp) = (w["STORY"], w["EXCITATIONPOINT"], w["RESPONSEPOINT"]);
            var (function, modal) = (w["STEADYSTATEFUNC"], w["MODALCASE"]);
            Do($"add floor vibration excitation set {name}", e => e.AddFloorVibrationSet(name,
                joint(ep, story) ?? throw new InvalidDataException($"The model has no joint {ep} at {story}."),
                joint(rp, story) ?? throw new InvalidDataException($"The model has no joint {rp} at {story}."), function, modal, damping, (int)last));
        }
        foreach (var name in a.Keys.Where(n => !b.ContainsKey(n))) No($"deleting floor vibration excitation set {name}");
    }
}
