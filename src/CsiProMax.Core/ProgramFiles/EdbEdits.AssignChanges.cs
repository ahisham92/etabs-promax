using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Changes of an assignment an object has already, or its going back to the program's default (single changes on 00-base,
/// Ahmed 2026-12-23). The places are the ones ETABS's saves of a first assignment show; where the way back was in none, the
/// save says "not proven" (docs/NOT-PROVEN.md).
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>A frame's auto mesh on or off, with a least number of segments or without (134 of series 3 gave beam 31 at
    /// least 4: flag at 3, number at 5; a beam with none holds 0 and 2 there).</summary>
    public void SetFrameAutoMesh(string frame, bool on, int? least)
    {
        if (least is < 1 or > 1000) throw Refused($"{least} mesh segments");
        var record = FindFrame(frame);
        var mesh = record.Items![FAt(FAutoMesh)];
        if (!Is(mesh, "S_FrameAutoMesh", 1)) throw NoTemplate($"frame {frame}'s auto mesh record");
        if ((mesh.Items![0].Number != 0) != on) NotProven($"auto mesh {(on ? "on" : "off")} on frame {frame}"); // ETABS's own: AS1a, AS1b
        mesh.Items[0].Number = on ? 1 : 0;
        if (on)
        {
            mesh.Items[3].Number = least is null ? 0 : 1;
            mesh.Items[5].Number = least ?? 2;
        }
        Changed();
    }

    // Two bytes of the frame's flags: whether its floor meshing option is given, and whether it is in the mesh, which is 1 in every frame.
    static int FloorMeshAt(Value frame) => frame.Format <= 16 ? 115 : 123;

    /// <summary>A frame's floor meshing option: in the floors' mesh, left out of it, or null when the program decides.</summary>
    internal static bool? InFloorMesh(Value frame) => frame.Items is { } f && f.Count > FloorMeshAt(frame) + 1 && f[FloorMeshAt(frame)].Number == 1 ? f[FloorMeshAt(frame) + 1].Number == 1 : null;

    /// <summary>
    /// Assign > Frame > Frame Floor Meshing Option (Ahmed 2026-12-24: "find a way for it"). The first byte is 1 on exactly the frames ETABS 23.2's own .e2k
    /// says FLOORMESH "Yes" of, in all 22 steel examples captured (PREFS2, OW00 to OW47), and 0 on every other frame of every save, SAFE's too. The second is 1 on all of them, and SAFE's own
    /// table says Include in Mesh of frames with 0 and 1 (RC-PN), so it is the choice itself. No save shows a frame left out.
    /// </summary>
    public void SetFrameInFloorMesh(string frame, bool? include)
    {
        var record = FindFrame(frame);
        var (f, at) = (record.Items!, FloorMeshAt(record));
        if (f[at].Kind != Kind.Byte || f[at + 1].Kind != Kind.Byte) throw NoTemplate($"frame {frame}'s floor meshing option");
        f[at].Number = include is null ? 0 : 1;
        f[at + 1].Number = include == false ? 0 : 1;
        if (include == true) NotProven($"frame {frame} included in the floor mesh"); else NoSaveShows($"frame {frame} {(include is null ? "back to the program's own choice of" : "left out of")} the floor mesh");
        Changed();
    }

    /// <summary>Where a frame's auto mesh cuts it: at joints on it (1), where it crosses others (2), and into pieces no longer than a
    /// length (4 the flag, 6 the length). AS1a (2026-12-23) shows each alone.</summary>
    public void SetFrameMeshAt(string frame, bool joints, bool crossings, double? longest)
    {
        if (longest is { } l && !(l > 0)) throw Refused($"a longest mesh length of {N(l)}");
        var mesh = FindFrame(frame).Items![FAt(FAutoMesh)];
        if (!Is(mesh, "S_FrameAutoMesh", 1)) throw NoTemplate($"frame {frame}'s auto mesh record");
        mesh.Items![1].Number = joints ? 1 : 0;
        mesh.Items[2].Number = crossings ? 1 : 0;
        mesh.Items[4].Number = longest is null ? 0 : 1;
        if (longest is { } length) SetDouble(mesh.Items[6], length);
        NotProven($"auto mesh options of frame {frame}");
        Changed();
    }

    /// <summary>A frame just drawn is made from one of the file's own, so it had that one's longest mesh length (1.2 m on Model-A) and the save
    /// was refused, as the Engine shows none for it (2026-12-23). The flag goes off and the length stays, as in SAFE 20.1's own
    /// new frames; a length the Engine gives is written after it.</summary>
    public string OwnMesh(string frame)
    {
        if (FindFrame(frame).Items![FAt(FAutoMesh)] is { Items.Count: > 6 } mesh && Is(mesh, "S_FrameAutoMesh", 1) && mesh.Items[4].Number != 0) { mesh.Items[4].Number = 0; Changed(); }
        // Nor the rigid zone factor that one has with its automatic lengths: the Engine's own is written after it.
        if (FindFrame(frame).Field("AutoOffset") is { Number: 1 }) SetAutomaticRigidZone(frame, 0);
        return frame;
    }

    /// <summary>A column's splice from the story data (1) or none (2), its height back to the one a column with none given has (AS1c).</summary>
    public void SetColumnSpliceOption(string frame, int option)
    {
        if (option is not (1 or 2)) throw Refused($"column splice option {option}");
        var record = FindFrame(frame);
        record.Field("ColumnSplice")!.Number = option;
        SetDouble(record.Field("ColumnSpliceHeight")!, List(ObjectsSection, FrameList, "frames").FirstOrDefault(f => f != record && f.Field("ColumnSplice")?.Number is 1 or 2)?.Field("ColumnSpliceHeight")?.Double ?? 0);
        Changed();
    }

    /// <summary>The user's rebar ratio for creep taken off a frame or a wall: the flag 0 and the ratio back to the program's 0.01 or
    /// 0.0025 (AS1c on C15 and W4).</summary>
    public void NoCreepRebarRatio(string name, bool frame)
    {
        var data = (frame ? FindFrame(name) : FindArea(name)).Field("RebarRatio");
        var (flag, list) = frame ? (5, 22) : (6, 31);
        if (data?.Items is not { } f || f.Count <= list || f[list].Items is not { Count: > 0 } ratios) throw NoTemplate($"the rebar ratio record of {name}");
        f[flag].Number = 0;
        SetDouble(ratios[0], frame ? 0.01 : 0.0025);
        NotProven($"rebar ratio for creep taken off {(frame ? "frame" : "area")} {name}");
        Changed();
    }

    /// <summary>A wall's mesh, whatever it had: into Nv x Nh pieces (125 of series 3), automatic (-2) or the default (0).</summary>
    public void ChangeWallMesh(string area, string? type, int? vertical, int? horizontal)
    {
        if (vertical is { } v && horizontal is { } h) { SetWallMesh(area, v, h); return; }
        var field = FindArea(area).Field("WallMesh") ?? throw NoTemplate("a wall's mesh option");
        if (type is not (null or "DEFAULT" or "AUTOMESH")) throw Refused($"wall mesh option {type}");
        field.Number = type == "AUTOMESH" ? -2 : 0;
        // Back to the default the pieces are 1 by 1, as a wall never given any has them (AS1c on W2).
        var shell = FindArea(area);
        if (type != "AUTOMESH") shell.Items![SWallMeshHorizontal].Number = shell.Items[SWallMeshVertical].Number = 1;
        NotProven($"mesh option changed on area {area}");
        Changed();
    }

    /// <summary>A floor's mesh into N1 x N2 pieces (tables-b b1: -3 with the two numbers).</summary>
    public void SetFloorMeshPieces(string area, int n1, int n2)
    {
        if (n1 is < 1 or > 1000 || n2 is < 1 or > 1000) throw Refused($"a floor mesh of {n1} x {n2}");
        var f = FloorMeshOf(area);
        f[SFloorMesh].Number = -3;
        f[46].Number = n1;
        f[47].Number = n2;
        Changed();
    }

    /// <summary>A floor cut at beams, walls and grid lines, with a largest size of its pieces or none (ao-1: -4, the ticks in
    /// fields 41 and 42, 1 in field 44 and the size in 45). The tick for grid lines is field 43 (AS1a on F21, MESHAT "GRIDS").</summary>
    public void SetFloorMeshCut(string area, bool beams, bool walls, bool grids, double? size)
    {
        if (size is <= 0) throw Refused($"a floor mesh of {size}");
        var f = FloorMeshOf(area);
        f[SFloorMesh].Number = -4;
        (f[41].Number, f[42].Number, f[43].Number, f[44].Number) = (beams ? 1 : 0, walls ? 1 : 0, grids ? 1 : 0, size is null ? 0 : 1);
        if (size is { } s) SetDouble(f[45], s);
        Changed();
    }

    /// <summary>Field 40 of a floor that only makes the rigid diaphragm and has mass. No save shows it: the program's form lists
    /// Default, Rigid Diaphragm and Mass Only, No Auto Meshing, Mesh Object Into and Auto Cookie Cut, saves have 0, -2, -3 and
    /// -4 for the others in that order, and -1 is the number between (a wall's own option counts down its form the same way).</summary>
    internal const int RigidFloorMesh = -1;

    /// <summary>A floor's mesh option Rigid Diaphragm and Mass Only (<see cref="RigidFloorMesh"/>).</summary>
    public void SetRigidFloorMesh(string area)
    {
        var f = FloorMeshOf(area);
        if (f[SKind].Number != FloorKind) throw Refused($"a floor mesh on area {area}, which is not a floor");
        f[SFloorMesh].Number = RigidFloorMesh;
        NotProven($"Rigid Diaphragm and Mass Only mesh of area {area}");
        Changed();
    }

    /// <summary>A floor's Add Restraints on Edge if Corners have Restraints: the byte after its wall mesh (tables-b b1 and b2 differ in it).</summary>
    public void SetFloorEdgeRestraints(string area, bool on)
    {
        var shell = FindArea(area);
        if (shell.Items![SEdgeRestraints].Kind != Kind.Byte) throw NoTemplate("a floor's added edge restraints");
        shell.Items[SEdgeRestraints].Number = on ? 1 : 0;
        Changed();
    }
    const int SEdgeRestraints = 52, SWallEdgeRestraints = 51;

    /// <summary>A wall's Add Restraints on Edge if Corners have Restraints: the byte before the floors' (AS1a's W3 has 0 and says No; the
    /// other walls of our files have 1).</summary>
    public void SetWallEdgeRestraints(string area, bool on)
    {
        var shell = FindArea(area);
        if (IsSafe20 || IsSafe227 || shell.Format < 28 || shell.Items![SWallEdgeRestraints].Kind != Kind.Byte) throw NoTemplate("a wall's added edge restraints");
        shell.Items[SWallEdgeRestraints].Number = on ? 1 : 0;
        NotProven($"restraints added on the edges of wall {area}");
        Changed();
    }

    /// <summary>A floor's fields for its mesh. A slab of SAFE's holds -2 in the wall mesh field whatever its own option is (RC-PN,
    /// Model-A), and is read as automatic by it; given an option of its own the field goes to 0, as ETABS's floors have it, so the
    /// option is the one that is read.</summary>
    List<Value> FloorMeshOf(string area)
    {
        var shell = FindArea(area);
        if (shell.Field("WallMesh") is { Number: -2 } wall) { wall.Number = 0; NotProven($"mesh option changed on area {area}"); }
        return shell.Items!;
    }

    /// <summary>A floor the file has given the program's default mesh or none (SetFloorMeshType, for a new floor).</summary>
    public void ChangeFloorMeshType(string area, string? type)
    {
        FloorMeshOf(area);
        SetFloorMeshType(area, type);
    }

    /// <summary>A diaphragm taken off an area: 0, as every area with none holds.</summary>
    public void NoAreaDiaphragm(string area)
    {
        FindArea(area).Field("Diaphragm")!.Number = 0;
        NotProven($"diaphragm taken off area {area}");
        Changed();
    }

    /// <summary>A joint's diaphragm given anew or taken off ("").</summary>
    public void ChangeJointDiaphragm(string joint, string diaphragm)
    {
        var slot = Find(List(ObjectsSection, JointList, "joints"), JName, joint, "joint", "Joint", 8).Items![JDiaphragm];
        if (slot.Kind != Kind.Double) throw NoTemplate("a joint's diaphragm slot");
        slot.Bytes = new byte[8];
        NoSaveShows($"diaphragm changed on joint {joint}");
        if (diaphragm.Length > 0) SetJointDiaphragm(joint, diaphragm); else Changed();
    }

    /// <summary>A pier label taken off an area: 0, and 0 for the number of its pier section three after it, as ETABS 23.2 did when a
    /// wall was set to None (IU4, 2026-12-24).</summary>
    public void NoAreaPier(string area)
    {
        var record = FindArea(area);
        var pier = record.Field("Pier")!;
        pier.Number = 0;
        record.Items![record.Items.IndexOf(pier) + 3].Number = 0;
        Changed();
    }

    /// <summary>A frame's pier or spandrel label given anew or taken off (""): its half of the sixth slot (R33, SP1).</summary>
    public void ChangeFrameLabel(string frame, string label, bool pier)
    {
        var record = FindFrame(frame);
        if (record.Items![LabelsAt(record)].Items is not { Count: 6 } slots || slots[FPierSlot].Kind != Kind.Double) throw NoTemplate("a frame's label list of six");
        var held = BitConverter.ToInt64(slots[FPierSlot].Bytes);
        slots[FPierSlot].Bytes = BitConverter.GetBytes(pier ? held & ~0xFFFFFFFFL : held & 0xFFFFFFFFL);
        NoSaveShows($"{(pier ? "pier" : "spandrel")} label changed on frame {frame}");
        if (label.Length == 0) Changed();
        else if (pier) SetFramePier(frame, label);
        else SetFrameSpandrel(frame, label);
    }

    /// <summary>A wall's spandrel label, by its place in the list ("" takes it off): the number after the pier's, the only
    /// one of a shell's labels left without a name. A wall that has or had one holds 2 after it; the third number is the label's own
    /// count on that story, 0 on a wall whose label is new (AS1a, AS1b on W6; GP10b's W1 and W3).</summary>
    public void SetAreaSpandrel(string area, string spandrel)
    {
        var record = FindArea(area);
        var index = 0;
        if (spandrel.Length > 0)
        {
            var list = Model.Section(DesignSection).Items is { Count: > SpandrelList } design ? design[SpandrelList].Items : null;
            index = (list ?? throw NoTemplate("the spandrel label list")).FindIndex(p => p.Field("Name")?.Text == spandrel) + 1;
            if (index == 0) throw new InvalidDataException($"The model has no spandrel label {spandrel}.");
        }
        var at = record.Items!.IndexOf(record.Field("Pier")!) + 1;
        record.Items[at].Number = index;
        record.Items[at + 1].Number = 2;
        record.Items[at + 3].Number = 0;
        NotProven($"spandrel label on area {area}");
        Changed();
    }

    /// <summary>Other values in the modifiers an object has: the list of its own record.</summary>
    static bool OverModifiers(Value? record, IReadOnlyList<double> modifiers)
    {
        if (record?.Class is null) return false;
        var list = record.Field("Values") ?? record.Items!.First(v => v.Items is { } l && l.Count == modifiers.Count && l.All(d => d.Kind == Kind.Double));
        list.Items = modifiers.Select(DoubleValue).ToList();
        return true;
    }
}
