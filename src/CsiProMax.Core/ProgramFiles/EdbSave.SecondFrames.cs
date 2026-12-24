using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

public static partial class EdbSave
{
    /// <summary>The further frames on a line that has one already (LineAssign.Seconds): a DXF line imported over a beam, as
    /// ETABS 23.2 saved it in FP1 (2026-12-14): one more frame record on the beam's own bay, story and joints, last in
    /// the list, with its own section, stations and insertion point. Refused by name until Ahmed asked for it (2026-12-23).</summary>
    static void SecondFrameSteps(StructuralModel was, StructuralModel now, EdbModel.ObjectNames names, Dictionary<(string, string), string> newFrames,
        Action<string, Action<EdbEdits>> Do, Action<string> No)
    {
        var before = was.LineAssigns.Where(a => a.Seconds is { Count: > 0 }).GroupBy(a => (a.Label, a.Story)).ToDictionary(g => g.Key, g => g.First().Seconds!);
        foreach (var a in now.LineAssigns)
        {
            var key = (a.Label, a.Story);
            var (had, has) = (before.GetValueOrDefault(key) ?? [], a.Seconds ?? []);
            if (had.Count == 0 && has.Count == 0) continue;
            var file = names.Seconds.GetValueOrDefault(key) ?? [];
            var label = $"second frame on {a.Label} at {a.Story}";
            if (file.Count != had.Count) { No($"{label} (the file's own do not match the Engine's)"); continue; }
            // Its words in any order, numbers by value: the file's reader and the Engine's import do not put them in the same order.
            static string Words(SecondFrame s) => string.Join(" ", s.Extra.SelectMany(l => l).Chunk(2).Select(w => w.Length == 2 && E2k.E2kText.TryNumber(w[1], out var v) ? w[0] + " " + E2k.E2kText.Number(v) : string.Join(" ", w)).Order(StringComparer.Ordinal));
            for (var k = 0; k < Math.Min(had.Count, has.Count); k++)
            {
                var (unique, section) = (file[k], has[k].Section);
                if (Words(had[k]) != Words(has[k])) No($"{label}: {Words(has[k])}, where the file has {Words(had[k])}");
                if (had[k].Section != section && section is { Length: > 0 }) Do($"{label}: section {section}", e => e.SetFrameSection(unique, section));
            }
            foreach (var gone in file.Skip(has.Count)) Do($"delete the {label}", e => e.DeleteFrame(gone));
            foreach (var s in has.Skip(had.Count))
            {
                if (s.Section is not { Length: > 0 } section || now.Line(a.Label) is null) { No($"new {label}"); continue; }
                var left = Rest(s.Extra, "MAXSTASPC", ["MINNUMSTA", "CARDINALPT", "AUTOMESH", "MESHATINTERSECTIONS", AssignTables.FloorMeshWord]);
                if (left.Length > 0) { No($"new {label}: {left}"); continue; }
                var (spacing, cardinal) = (Number(s.Extra, "MAXSTASPC"), (int)(Number(s.Extra, "CARDINALPT") ?? 10));
                // FP1 shows the beam; a column, a brace and a reversed beam are made the same way, and ETABS opened them
                // (NP01, 2026-12-23). ETABS keeps a second frame only until the file is opened and saved again: it then
                // took them out of NP01 and out of FP1, its own file, alike. The step says so.
                Do($"new {label}: {section} (ETABS drops a second frame on one line when it opens and saves the file again)", e => // ETABS itself
                {
                    var under = names.Frames.GetValueOrDefault(key) ?? newFrames.GetValueOrDefault(key) ?? throw new NotSupportedException($"a second frame on {a.Label} at {a.Story}, which the file does not have");
                    var made = e.AddSecondFrame(under, section);
                    NewFrameSpacing(e, made, spacing);
                    if (e.CardinalPointOf(made) != cardinal) e.SetDrawnCardinalPoint(made, cardinal);
                    if (Text(s.Extra, AssignTables.FloorMeshWord) is { } inMesh) e.SetFrameInFloorMesh(made, SaysYes(inMesh));
                });
            }
        }
    }
}
