using static CsiProMax.ProgramFiles.RecordLayouts;

using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The assignments the Engine could not write until ETABS 23.2 saved one of each for it (AS1a to AS1c, 2026-12-23: each given,
/// changed and taken off): a frame's tension and compression limits, material overwrite, floor cracking and joint offsets in every
/// direction; an area's floor cracking, insertion point at the bottom, joint offsets and thickness at each corner; a joint's
/// temperature. ETABS's .e2k and tables of the same saves say what each number means. SAFE keeps the frames and areas in the same
/// records, so its files get the same changes, said to be not proven until SAFE has opened one.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>Where a frame's limits are in Frame@17 (eight places earlier before it): a flag for each, then the two numbers over
    /// eight bytes each. AS1a: 11 kN of tension on C10 (LIMITTENSION 11000), -22 kN on C11 (LIMITCOMPRESSION -22000).</summary>
    const int FTensionFlag = 77, FCompressionFlag = 78, FTensionLimit = 79, FCompressionLimit = 87, FMaterialOverwrite = 24, FMirror3 = 63;

    static double DoubleAt(Value record, int at) => BitConverter.ToDouble([.. record.Items!.GetRange(at, 8).Select(b => (byte)b.Number)]);

    static void PutDoubleAt(Value record, int at, double value)
    {
        var bytes = BitConverter.GetBytes(value);
        for (var k = 0; k < 8; k++) record.Items![at + k].Number = bytes[k];
    }

    static bool HoldsLimits(Value frame) => frame.Items is { } f && f.Count > FTensionFlag + 17 && f.Skip(LimitsAt(frame)).Take(18).All(v => v.Kind == Kind.Byte);
    static int LimitsAt(Value frame) => frame.Format <= 16 ? FTensionFlag - 8 : FTensionFlag;

    /// <summary>A frame's tension and compression limits, null where it has none.</summary>
    internal static (double? Tension, double? Compression) LimitsOf(Value frame) => !HoldsLimits(frame) ? (null, null)
        : LimitsAt(frame) is var at && frame.Items![at].Number == 1 ? (DoubleAt(frame, at + 2), frame.Items[at + 1].Number == 1 ? DoubleAt(frame, at + 10) : null)
        : (null, frame.Items![at + 1].Number == 1 ? DoubleAt(frame, at + 10) : null);

    /// <summary>Assign > Frame > Tension/Compression Limits: the tension 0 or more, the compression 0 or less, null for no limit.</summary>
    public void SetFrameLimits(string frame, double? tension, double? compression)
    {
        if (tension is < 0 or double.NaN || compression is > 0 or double.NaN) throw Refused($"limits of {tension} in tension and {compression} in compression (tension is 0 or more, compression 0 or less)");
        var record = FindFrame(frame);
        if (!HoldsLimits(record)) throw NoTemplate("the bytes of a frame's tension and compression limits");
        var at = LimitsAt(record);
        record.Items![at].Number = tension is null ? 0 : 1;
        record.Items[at + 1].Number = compression is null ? 0 : 1;
        PutDoubleAt(record, at + 2, tension ?? 0);
        PutDoubleAt(record, at + 10, compression ?? 0);
        NotProven($"tension and compression limits of frame {frame}");
        Changed();
    }

    /// <summary>The place (from 1) of the material a frame is given over its section's: the upper half of an eight-byte slot.</summary>
    internal static int FrameMaterialOf(Value frame) => frame.Items is { Count: > FMaterialOverwrite } f && f[FMaterialOverwrite].Kind == Kind.Double ? BitConverter.ToInt32(f[FMaterialOverwrite].Bytes, 4) : 0;

    /// <summary>Assign > Frame > Material Property Overwrite (AS1a: 4000Psi, the second material, as 2); null takes it off.</summary>
    public void SetFrameMaterialOverwrite(string frame, string? material)
    {
        var record = FindFrame(frame);
        if (record.Items![FMaterialOverwrite].Kind != Kind.Double) throw NoTemplate("a frame's material overwrite");
        var place = material is null ? 0 : OverwriteMaterial(material);
        var bytes = record.Items[FMaterialOverwrite].Bytes.ToArray();
        BitConverter.GetBytes(place).CopyTo(bytes, 4);
        record.Items[FMaterialOverwrite].Bytes = bytes;
        NotProven($"material overwrite of frame {frame}");
        Changed();
    }

    int OverwriteMaterial(string material)
    {
        var materials = Model.Section(PropertiesSection).Field("Materials")?.Items ?? throw NoTemplate("the material list");
        var place = materials.FindIndex(m => m.Field("Name")?.Text == material) + 1;
        return place > 0 ? place : throw new InvalidDataException($"The model has no material {material}.");
    }

    /// <summary>Whether a frame or an area is considered in floor cracking: a record of its own with 1 (AS1b).</summary>
    internal static bool CrackingOf(Value record) => record.Field("CrackedSection") is { Class: not null, Items: { Count: 2 } c } && c[1].Number == 1;

    /// <summary>Assign > Frame or Shell > Floor Cracking. An object that is not considered has no record, as ETABS leaves one told No.</summary>
    public void SetFloorCracking(string name, bool frame, bool consider)
    {
        var record = frame ? FindFrame(name) : FindArea(name);
        var field = record.Field("CrackedSection") ?? throw NoTemplate("an object's floor cracking record");
        if (CrackingOf(record) == consider) return;
        var at = record.Items!.IndexOf(field);
        if (consider)
        {
            var made = Blank(frame ? "FrameCrackSecBeam" : "ShellCrackSec", frame ? 2 : 3);
            SetText(made.Items![0], Guid.NewGuid().ToString("D"));
            made.Items[1].Number = 1;
            record.Items[at] = Named(made, field.Name);
            NotProven($"floor cracking of {(frame ? "frame" : "area")} {name}");
        }
        else
        {
            record.Items[at] = new Value { Kind = field.Kind, Name = field.Name };
            NoSaveShows($"floor cracking taken off {(frame ? "frame" : "area")} {name}");
        }
        Changed();
    }

    /// <summary>The six joint offsets of a frame, by the names of ETABS's table.</summary>
    internal static readonly string[] OffsetNames = ["XI", "YI", "ZI", "XJ", "YJ", "ZJ"];

    /// <summary>A frame's joint offsets (XI YI ZI XJ YJ ZJ) and whether they are in its own axes; null with none. The record keeps them as
    /// XI in two halves after a 2, then XJ, YI, YJ, ZI, ZJ and the system, 1 Global and -1 Local (AS1a: 11 12 13 21 22 23 on B24).</summary>
    internal static (double[] Offsets, bool Local)? FrameOffsetsOf(Value frame)
    {
        if (frame.Field("Offset") is not { Class: "FrameOffset", Items: { Count: 9 } o } || o[2].Items is not { Count: 3 } x) return null;
        var xi = BitConverter.ToDouble([.. BitConverter.GetBytes((int)x[1].Number), .. BitConverter.GetBytes((int)x[2].Number)]);
        double[] all = [xi, o[4].Double, o[6].Double, o[3].Double, o[5].Double, o[7].Double];
        return all.All(v => v == 0) ? null : (all, o[8].Number != 1);
    }

    /// <summary>Assign > Frame > Insertion Point beside the cardinal point: the mirrors about 2 and 3 and the joint offsets XI YI ZI
    /// XJ YJ ZJ in Global or the frame's own axes. All offsets 0 leave no record, as ETABS does (AS1b on B24).</summary>
    public void SetFrameInsertion(string frame, bool mirror2, bool mirror3, IReadOnlyList<double> offsets, bool local)
    {
        if (offsets.Count != 6 || offsets.Any(double.IsNaN)) throw Refused("joint offsets other than six numbers");
        var record = FrameRecord(frame);
        var f = record.Items!;
        var at2 = MirrorAt(record);
        if (f[at2].Kind is not (Kind.Byte or Kind.Int32) || f[at2 + 1].Kind is not (Kind.Byte or Kind.Int32)) throw NoTemplate("a frame's mirror fields");
        NotProvenIn227($"insertion point of frame {frame}");
        if (mirror3 || local || offsets[0] != 0 || offsets[1] != 0 || offsets[3] != 0 || offsets[4] != 0) NotProven($"mirror about 3 or joint offsets of frame {frame}");
        f[at2].Number = mirror2 ? 1 : 0;
        f[at2 + 1].Number = mirror3 ? 1 : 0;
        var at = FAt(FOffset);
        if (offsets.All(o => o == 0))
        {
            if (FrameOffsetsOf(record) is not null) f[at] = new Value { Kind = f[at].Kind, Name = f[at].Name };
        }
        else
        {
            var offset = Blank("FrameOffset", 1);
            var o = offset.Items!;
            o[0].Number = 1;
            o[1].Number = List(ObjectsSection, FrameList, "frames").IndexOf(record) + 1;
            var xi = BitConverter.GetBytes(offsets[0]);
            o[2].Items = [I32(2), I32(BitConverter.ToInt32(xi, 0)), I32(BitConverter.ToInt32(xi, 4))];
            foreach (var (place, k) in new[] { (3, 3), (4, 1), (5, 4), (6, 2), (7, 5) }) SetDouble(o[place], offsets[k]);
            o[8].Number = local ? -1 : 1;
            f[at] = Named(offset, f[at].Name);
        }
        Changed();
    }

    /// <summary>The stiffness of a frame transformed for its offsets from the centroid, or not: the flag before the mirrors.</summary>
    public void SetStiffnessTransform(string frame, bool on)
    {
        var record = FindFrame(frame);
        record.Items![MirrorAt(record) - 1].Number = on ? 1 : 0;
        NotProven($"stiffness transform of frame {frame}");
        Changed();
    }

    /// <summary>End length offsets back to automatic: the flag 1 and both lengths 0, the rigid zone factor left (AS1c on B29).</summary>
    public void AutomaticEndOffsets(string frame)
    {
        var record = FindFrame(frame);
        var auto = record.Field("AutoOffset")!;
        var at = record.Items!.IndexOf(auto) + 1;
        auto.Number = 1;
        if (record.Format == 17) for (var k = 0; k < 16; k++) record.Items[at + k].Number = 0;
        else
        {
            for (var k = 0; k < 8; k++) record.Items[at + k].Number = 0;
            SetDouble(record.Field("OffsetJ")!, 0);
        }
        CompositeUnbraced(record, 1);
        NotProven($"end offsets of frame {frame} back to automatic");
        Changed();
    }

    /// <summary>The user's own design procedure of a frame: its number with the sign turned, as the program keeps every other
    /// design overwrite of the user's; null for the program's own.</summary>
    internal static string? ProcedureOf(Value frame) => frame.Items is { Count: > FDesignProcedure } f && f[FDesignProcedure].Kind == Kind.Int32 && f[FDesignProcedure].Number < 0
        ? DesignSelections.EtabsProcedures.FirstOrDefault(p => p.Number == -f[FDesignProcedure].Number).Name : null;

    /// <summary>Design > Overwrite Frame Design Procedure. Program Determined goes back to the section's material: steel 1, concrete 2.</summary>
    public void SetDesignProcedure(string frame, string? procedure)
    {
        var f = FindFrame(frame).Items!;
        if (procedure is null)
        {
            var section = (int)f[FSection].Number;
            var material = section > 0 ? MaterialTypeAt((int)Model.Section(PropertiesSection).Field("FrameSections")!.Items![section - 1].Items![FrameSectionMaterial].Number) : 0;
            f[FDesignProcedure].Number = material == SteelType ? 1 : material == ConcreteType ? 2 : Math.Abs(f[FDesignProcedure].Number);
        }
        else f[FDesignProcedure].Number = -(DesignSelections.EtabsProcedures.FirstOrDefault(p => p.Name == procedure) is { Name: not null } known ? known.Number : throw Refused($"the design procedure {procedure}"));
        NotProvenInEtabs($"design procedure of frame {frame}");
        Changed();
    }

    /// <summary>Select Design Combinations: the list a combination is in for a design (0 none, 1 Strength, 2 Deflection), among the
    /// nine numbers its connection design is one of (<see cref="ConnectionCombo"/>; one number earlier in SAFE 20.1's record).</summary>
    public void SetCombinationDesign(string name, int place, int type)
    {
        var combo = Model.Section(LoadsSection).Items![ComboList].Items?.FirstOrDefault(c => c.Items![0].Text == name) ?? throw NoTemplate($"the combination {name}");
        var at = (combo.Format == 8 ? 15 : 16) + place;
        if (combo.Items!.Count <= at || combo.Items[at].Kind != Kind.Int32 || combo.Items[at].Number is not (>= 0 and <= 2)) throw NoTemplate($"the designs of combination {name}");
        combo.Items[at].Number = type;
        if (place is 1 or 3 or 4) NotProvenInEtabs($"combination {name} picked for the {(place == 1 ? "steel frame" : place == 3 ? "steel joist" : "composite column")} design");
        Changed();
    }

    /// <summary>Where a frame's self weight option starts: the four bytes after the rigid zone factor, just before the
    /// insertion point. 0 in every file we have, all of them Auto (the number is one Auto, Full Length, Clear Length would
    /// have in the order of the form), so another value is not proven.</summary>
    static int SelfWeightAt(Value frame) => frame.Field("AutoOffset") is { } auto ? frame.Items!.IndexOf(auto) + (frame.Format == 17 ? 25 : 18) : -1;

    /// <summary>The option as the record holds it: 0 Auto, 1 Full Length, 2 Clear Length; 0 when it is not as known.</summary>
    internal static int SelfWeightOf(Value frame) =>
        SelfWeightAt(frame) is var at and > 0 && frame.Items!.Skip(at).Take(4).ToList() is var b && b.TrueForAll(v => v.Kind == Kind.Byte) && b[0].Number is 1 or 2 && b.Skip(1).All(v => v.Number == 0) ? (int)b[0].Number : 0;

    /// <summary>Assign > Frame > End Length Offsets' Frame Self Weight Option.</summary>
    public void SetSelfWeightOption(string frame, int option)
    {
        if (option is < 0 or > 2) throw Refused($"self weight option {option}");
        var record = FindFrame(frame);
        var at = SelfWeightAt(record);
        if (at < 0 || record.Items!.Skip(at).Take(4).Any(v => v.Kind != Kind.Byte)) throw NoTemplate("a frame's self weight option");
        for (var k = 0; k < 4; k++) record.Items![at + k].Number = k == 0 ? option : 0;
        NotProvenInEtabs($"self weight option of frame {frame}");
        Changed();
    }

    /// <summary>The unbraced length ratios of a frame's composite beam design record (LMajor, LMinor and LTB, kept inside its auto mesh record): the
    /// clear part of its length, as ETABS wrote them with the end offsets (AS1a's B29: 0.8925 of 4 m with 0.21 and 0.22; 1 when automatic).
    /// Nothing for a frame with no such record.</summary>
    static void CompositeUnbraced(Value frame, double clear)
    {
        static Value? Inside(Value v) => v.Class == "c7ca06fe-8519-42d1-b95f-15cf00ffcf38" ? v : v.Items?.Select(Inside).FirstOrDefault(x => x is not null);
        if (frame.Field("AutoMesh") is not { } mesh || Inside(mesh) is not { } design) return;
        foreach (var ratio in new[] { "LMajor", "LMinor", "LTB" })
            if (design.Field(ratio) is { Kind: Kind.Double } v) SetDouble(v, clear);
    }

    /// <summary>An area's insertion point: -1 bottom, 0 middle, 1 top, and the stiffness transformed for it or not.</summary>
    public void SetAreaInsertion(string area, int point, bool transform)
    {
        if (point is < -1 or > 1) throw Refused($"area insertion point {point}");
        var shell = FindArea(area);
        var f = shell.Items!;
        var at = f.IndexOf(shell.Field("InsertionTop")!);
        f[at].Number = point;
        if (f[at + 3].Kind != Kind.Byte) throw NoTemplate("an area's stiffness transform");
        f[at + 3].Number = transform ? 1 : 0;
        if (point < 0 || transform) NotProven($"insertion point of area {area}");
        Changed();
    }

    /// <summary>The offsets of an area's corners (from 1), those that have any, and whether they are in its own axes: a record per corner with
    /// a flag and the three numbers, the system before the list (AS1a on F7: 1 Global; an area with none has -1).</summary>
    internal static (SortedDictionary<int, double[]> Offsets, bool Local) AreaOffsetsOf(Value shell)
    {
        var o = new SortedDictionary<int, double[]>();
        if (shell.Field("InsertionTop") is not { } top || shell.Items!.IndexOf(top) is var at && shell.Items.Count <= at + 2 || shell.Items[at + 2].Items is not { } corners) return (o, false);
        for (var k = 0; k < corners.Count; k++)
            if (corners[k] is { Class: "ShellJointOffset", Items: { Count: 4 } c } && c.Skip(1).Any(v => v.Double != 0)) o[k + 1] = [.. c.Skip(1).Select(v => v.Double)];
        return (o, shell.Items[at + 1].Number != 1);
    }

    /// <summary>Assign > Shell > Insertion Point's joint offsets, by corner from 1; the corners left out have none.</summary>
    public void SetAreaOffsets(string area, IReadOnlyDictionary<int, double[]> offsets, bool local)
    {
        var shell = FindArea(area);
        var f = shell.Items!;
        var at = f.IndexOf(shell.Field("InsertionTop")!);
        var n = (int)f[SNumPoints].Number;
        if (offsets.Any(o => o.Key < 1 || o.Key > n || o.Value.Length != 3)) throw Refused($"joint offsets at corner {string.Join(" ", offsets.Keys)} of area {area}, which has {n} corners");
        if (f[at + 2].Items is not { } corners || corners.Count != n || corners.Any(c => !Is(c, "ShellJointOffset", 2))) throw NoTemplate($"a joint offset record for each corner of area {area}");
        for (var k = 0; k < n; k++)
        {
            var given = offsets.GetValueOrDefault(k + 1);
            corners[k].Items![0].Number = given is null ? 0 : 1;
            for (var d = 0; d < 3; d++) SetDouble(corners[k].Items![d + 1], given?[d] ?? 0);
        }
        f[at + 1].Number = offsets.Count > 0 && !local ? 1 : -1;
        if (offsets.Count > 0 && local) NoSaveShows($"joint offsets in its own axes on area {area}");
        else NotProven($"joint offsets of area {area}");
        Changed();
    }

    /// <summary>The thickness given over the property's at each corner (from 1) of an area: 2 in a list of one, then a number a corner (AS1a on W1).</summary>
    internal static SortedDictionary<int, double> ThicknessesOf(Value shell)
    {
        var o = new SortedDictionary<int, double>();
        if (ThicknessAt(shell) is not { } at || shell.Format != Safe20Shell && shell.Items![at].Items is not [{ Number: not 0 }]) return o;
        var list = shell.Items![at + 1].Items ?? [];
        for (var k = 0; k < list.Count; k++) if (list[k].Double != 0) o[k + 1] = list[k].Double;
        return o;
    }

    // The kind stands before the numbers in ETABS's areas and SAFE 22.7's. SAFE 20.1's record has the numbers, one a corner and all 0
    // in every area seen, with no kind before them: there the numbers alone are written (2026-12-24, not proven).
    static int? ThicknessAt(Value shell) => shell.Class == "Shell" && shell.Field("LegMaterialValues") is { } values ? shell.Items!.IndexOf(values) - 1 : null;

    /// <summary>Assign > Shell > Thickness Overwrites, by corner from 1; none takes them off (AS1c: the 0 and the zeros of an area with none).</summary>
    public void SetAreaThicknesses(string area, IReadOnlyDictionary<int, double> thickness)
    {
        var shell = FindArea(area);
        var n = (int)shell.Items![SNumPoints].Number;
        if (thickness.Any(t => t.Key < 1 || t.Key > n || !(t.Value > 0))) throw Refused($"thickness overwrites {string.Join(" ", thickness)} on area {area}, which has {n} corners");
        if (ThicknessAt(shell) is not { } at || shell.Items[at + 1].Kind is not (Kind.List or Kind.ListNoFlag)) throw NoTemplate("an area's thickness overwrites");
        if (shell.Items[at].Items is [var kind]) kind.Number = thickness.Count > 0 ? 2 : 0;
        else if (shell.Format != Safe20Shell || shell.Items[at + 1].Items is not { } held || held.Count != n) throw NoTemplate("an area's thickness overwrites");
        shell.Items[at + 1].Items = [.. Enumerable.Range(1, n).Select(k => Dbl(thickness.GetValueOrDefault(k)))];
        NotProven($"thickness overwrites of area {area}");
        Changed();
    }

    /// <summary>A joint's temperatures: its third list of loads, after the forces and the ground displacements.</summary>
    internal const int JTemperatures = JDisplacements + 1;

    /// <summary>A new joint is a copy of another one, whose ground displacements, temperatures and added mass are not its own.</summary>
    static void NoAssignmentsOfCopiedJoint(Value joint)
    {
        if (joint.Format != 8 || joint.Items is not { } f || f.Count <= JTemperatures) return;
        foreach (var at in new[] { JDisplacements, JTemperatures }) if (f[at].Kind is Kind.List or Kind.ListNoFlag) f[at].Items = null;
        if (joint.Field("Mass") is { Class: not null } mass) f[f.IndexOf(mass)] = new Value { Kind = mass.Kind, Name = mass.Name };
    }

    /// <summary>Adds a temperature to a joint in a load pattern (Assign > Joint Loads > Temperature; AS1a: 10.5 in Dead on joint 253, and
    /// one in each of two patterns side by side on 254).</summary>
    public void AddJointTemperature(string joint, string pattern, double temperature)
    {
        var record = Find(List(ObjectsSection, JointList, "joints"), JName, joint, "joint", "Joint", 8);
        if (record.Field("TemperatureLoads") is not { Kind: Kind.List or Kind.ListNoFlag } loads) throw NoTemplate("a joint's list of temperatures");
        var load = Blank("JointTemperatureLoad", 2);
        load.Items![0].Number = 1;
        load.Field("LoadPattern")!.Number = PatternIndex(pattern);
        SetDouble(load.Field("T")!, temperature);
        SetText(load.Items[^1], Guid.NewGuid().ToString("D"));
        (loads.Items ??= []).Add(load);
        NotProven($"temperature on joint {joint}");
        Changed();
    }

    /// <summary>Takes a joint's temperature in a pattern off.</summary>
    public void RemoveJointTemperature(string joint, string pattern, double temperature)
    {
        var record = Find(List(ObjectsSection, JointList, "joints"), JName, joint, "joint", "Joint", 8);
        var p = PatternIndex(pattern);
        RemoveLoad(record.Field("TemperatureLoads") ?? throw NoTemplate("a joint's list of temperatures"), $"joint {joint}'s temperature in {pattern}",
            l => l.Class == "JointTemperatureLoad" && l.Field("LoadPattern")!.Number == p && Same(l.Field("T")!.Double, temperature));
        NotProven($"temperature on joint {joint}");
    }
}
