using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// A concrete frame section's Include Automatic Rigid Zone Area Over Column (Ahmed 2026-12-24: build it, do not wait for a save).
/// Its tables have the field RigidZone just before Column Drop Panel, and the section's record has a tick with no other name just before the
/// drop panel's, 0 in every file seen, as the field is No in all 500 rows of ETABS's own tables. So that tick is it, said to be
/// not proven until a save has one on.
/// </summary>
public static partial class EdbSave
{
    static bool RigidZoneShape(FrameSection f) => PropertyDefs.FrameExtraFields(f.Shape).Contains("RigidZone");

    static bool RigidZoneOn(FrameSection f) => f.Tables?.Values.Any(rows => rows.Count == 1 && rows[0].GetValueOrDefault("RigidZone") == "Yes") == true;

    /// <summary>The sections whose tick is not the file's: turned on, or off again.</summary>
    static IEnumerable<(string Name, bool On)> RigidZonesChanged(StructuralModel m, ProgramModel file) =>
        from f in m.FrameSections
        where RigidZoneShape(f)
        let ticked = RigidZoneOn(f)
        let held = EdbEdits.FrameRigidZoneOf(file, f.Name)
        where held is null ? ticked : held != ticked
        select (f.Name, ticked);

    static void RigidZonePlan(StructuralModel target, ProgramFile file, List<(string What, Action<EdbEdits> Step)> plan, List<string> edits)
    {
        foreach (var (name, on) in RigidZonesChanged(target, ProgramModel.Open(file)))
        {
            var what = $"frame section {name}: automatic rigid zone {(on ? "Yes" : "No")}{NotProvenMark}";
            plan.Add((what, e => e.SetFrameRigidZone(name, on)));
            edits.Add(what);
        }
    }

    // A new section starts as a copy of one of the file's, which may have it on (QL and QT beside the circle QC, 2026-12-31).
    static void NewRigidZonesOff(StructuralModel was, StructuralModel target, List<(string What, Action<EdbEdits> Step)> plan)
    {
        if (!was.FrameSections.Exists(RigidZoneOn)) return;
        foreach (var name in target.FrameSections.Where(f => RigidZoneShape(f) && !RigidZoneOn(f) && was.FrameSections.All(w => w.Name != f.Name)).Select(f => f.Name).ToList())
            plan.Add(($"frame section {name}: automatic rigid zone No", e => { if (e.FrameRigidZone(name) == true) e.SetFrameRigidZone(name, false); }));
    }

    static IEnumerable<string> RigidZoneDifferences(StructuralModel target, byte[] written) =>
        target.FrameSections.Exists(RigidZoneOn)
            ? RigidZonesChanged(target, ProgramModel.Open(ProgramFile.Read(written))).Select(x => $"frame section {x.Name}: the file's automatic rigid zone is not the Engine's {(x.On ? "Yes" : "No")}") : [];
}

public sealed partial class EdbEdits
{
    /// <summary>The tick before the drop panel's: SAFE's record names the drop panel, ETABS's has the same values in one block.</summary>
    internal static Value? RigidZoneTick(Value section)
    {
        if (section.Field("TimeDependent") is not { Items: { } t } time) return null;
        if (time.Field("DropPanel") is { } drop) return t.IndexOf(drop) is > 0 and var at ? t[at - 1] : null;
        return t.Count > 4 && t[4].Items is { Count: > 6 } block ? block[4] : null;
    }

    /// <summary>Whether a frame section has its automatic rigid zone on; null where the file has no such section or no place for it.</summary>
    internal static bool? FrameRigidZoneOf(ProgramModel model, string name) =>
        model.Section(PropertiesSection).Field("FrameSections")?.Items?.FirstOrDefault(s => s.Field("Name")?.Text == name) is { } s && RigidZoneTick(s) is { } tick ? tick.Number != 0 : null;

    internal bool? FrameRigidZone(string name) => FrameRigidZoneOf(Model, name);

    internal void SetFrameRigidZone(string name, bool on)
    {
        (RigidZoneTick(FrameSectionRecord(name)) ?? throw NoTemplate($"the automatic rigid zone of frame section {name}")).Number = on ? 1 : 0;
        Changed();
    }
}
