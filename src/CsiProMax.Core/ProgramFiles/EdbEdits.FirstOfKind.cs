using CsiProMax.Model;
using Kind = CsiProMax.ProgramFiles.RecordLayouts.Kind;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// The first column and the first support of a file that has none (Ahmed 2026-12-31: "Before publishing fix the etabs edits refused and safe
/// edits refused"). A new record is a copy of one of the file's own; with none there, it is made from the nearest one the file has, with the
/// values that the programs' own saves show to be different, and nothing else:
/// - a joint at the base holds the record JointRestraint 1 (1, 0, six directions, 33 for the pinned one a new joint gets) and field 20 at
///   0, 1 and zeros. It is the same in every save we hold: SAFE 20.1 (RC-PN), 22.7, 23.1 and ETABS 23.2;
/// - a column and a beam of one file differ in the kind (1 and 5), field 8 (1), field 11 (7), the angle and local axes, and the output stations
///   (3, not by spacing), beside what every new frame is given (SAFE 20.1's RC-PN with SAFE's own beams 17 to 22, and SAFE 22.7's models).
/// SAFE itself has not opened a file with either yet (docs/NOT-PROVEN.md).
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>The file's own length unit in metres.</summary>
    double LengthM => ModelUnits.LengthM(EdbModel.LengthUnits.ElementAtOrDefault((int)Model.Section(1).Items![1].Items![1].Number) ?? "") ?? throw NoTemplate("the file's length unit");

    /// <summary>A list with nothing in it is kept by SAFE as none at all: started, for the first record that goes in.</summary>
    void StartList(int section, int index) { if (IsSafeFile && Model.Section(section).Items is { } items && index < items.Count && items[index].Kind is (Kind.List or Kind.ListNoFlag)) items[index].Items ??= []; }

    ProgramModel? safeStart;
    bool safeStartRead;

    /// <summary>The start file SAFE 20.1 saved itself, which ships with the Engine, for a file of that same version.</summary>
    ProgramModel? SafeStart
    {
        get
        {
            if (safeStartRead) return safeStart;
            safeStartRead = true;
            if (IsSafe20 && BlankFiles.For(ProgramOptions.Safe) is { } bytes && ProgramModel.Open(ProgramFile.Read(bytes)) is var start && start.Version == Model.Version) safeStart = start;
            return safeStart;
        }
    }

    /// <summary>A joint of the file with no support that something stands on, for a copy; null with none.</summary>
    static Value? FreeJoint(List<Value> joints) => joints.LastOrDefault(j => Is(j, "Joint", 8) && j.Items![JRestraint] is { Class: null, Kind: Kind.Record } && j.Items[20].Items is { Count: 10 }
        && Connections(j) is { Types.Items: { Count: > 0 } types, Numbers.Items: { } numbers } && types.Count == numbers.Count
        && Enumerable.Range(39, 8).Concat([13, 28]).All(k => j.Items[k] is { Class: null, Items: null, Number: 0 } v && (v.Kind != Kind.Double || v.Double == 0)));

    /// <summary>One of the file's free joints made the joint of a column alone: at the base with a support, above it free.</summary>
    Value? JointOfColumnAlone(List<Value> joints, bool atBase)
    {
        if (FreeJoint(joints) is not { } like) return null;
        var joint = like.Clone();
        var f = joint.Items!;
        f[JConnected].Number = 1;
        f[JUserJoint].Number = 0;
        for (var k = 0; k < 10; k++) f[20].Items![k].Number = k == 1 || k == 0 && !atBase ? 1 : 0;
        var (types, numbers) = Connections(joint);
        types.Items!.RemoveRange(1, types.Items.Count - 1);
        numbers.Items!.RemoveRange(1, numbers.Items.Count - 1);
        types.Items[0].Number = FrameObject;
        if (!atBase) return joint;
        var support = Blank("JointRestraint", 1);
        if (support.Items is not { Count: 4 } r || r[2].Kind != Kind.List) return null;
        r[0].Number = 1;
        r[2].Items = [.. Enumerable.Range(0, 6).Select(k => new Value { Kind = Kind.Byte, Number = k < 3 ? 1 : 0 })];
        r[3].Number = 33;
        f[JRestraint] = new Value { Kind = Kind.Record, Name = f[JRestraint].Name, Class = support.Class, Format = support.Format, Items = r };
        NotProven("the first support of a file that had none, made from the record SAFE and ETABS save");
        return joint;
    }

    /// <summary>One of SAFE's beams made a column with nothing assigned; for a SAFE 20.1 file with no beam, the start file's column, its
    /// lengths in this file's unit. Null where neither is there.</summary>
    Value? FirstColumn(List<Value> frames, int format)
    {
        if (!IsSafeFile) return null;
        var beam = frames.LastOrDefault(b => Is(b, "Frame", format) && b.Items![FKind].Number == BeamKind && b.Items[FCurve].Class == "CurveData" && b.Items[FJoints].Items?.Count == 2
            && b.Items[FSection].Number > 0 && b.Items[FModifier - (IsSafe20 ? 8 : 0)].Class is null && b.Items[FAxes].Items is { Count: 9 } && b.Field("AutoMesh") is { Class: "S_FrameAutoMesh" });
        if (beam is not null)
        {
            var column = Fresh(beam);
            var f = column.Items!;
            f[FKind].Number = ColumnKind;
            f[FKind + 1].Number = 1;
            f[FDesignProcedure].Number = NoDesign;
            SetDouble(f[12], 0);
            SetDouble(f[FAngle], 0);
            foreach (var (value, k) in new double[] { 0, 1, 0, 0, 0, 1, 1, 0, 0 }.Select((v, k) => (v, k))) SetDouble(f[FAxes].Items![k], value);
            f[FStations].Number = f[FMinStations].Number = 3;
            f[FStationsByLength].Number = 0;
            foreach (var k in LoadListsAt(column)) f[k].Items = null;
            if (column.Field("TemperatureLoads") is { } warmth) warmth.Items = null;
            // The beam's own design, which SAFE 20.3 and 22.7 keep beside its mesh; a column of theirs has none there.
            if (column.Field("AutoMesh")!.Items is { Count: > 11 } mesh20 && mesh20[11] is { Kind: Kind.GuidRecord, Items: not null } design)
                mesh20[11] = new Value { Kind = design.Kind, Name = design.Name, Class = "~NothingObject~" };
            NotProven("the first column of a file that had none, made from one of its beams");
            return column;
        }
        var own = SafeStart?.Section(ObjectsSection).Items![FrameList].Items!.LastOrDefault(c => Is(c, "Frame", format) && c.Items![FKind].Number == ColumnKind);
        if (own is null) return null;
        var first = Fresh(own);
        // The start file is in inches: 24, 48 and 3 inches there are 500, 1000 and 76.2 mm in SAFE's own metric files.
        var inches = Math.Abs(LengthM - 0.0254) < 1e-9 || Math.Abs(LengthM - 0.3048) < 1e-9;
        double L(double inch, double metre) => inches ? inch * (0.0254 / LengthM) : metre / LengthM;
        SetDouble(first.Field("MaxStaSpacing")!, L(24, 0.5));
        SetDouble(first.Field("ColumnSpliceHeight")!, L(48, 1));
        var mesh = first.Field("AutoMesh")!.Items!;
        SetDouble(mesh[6], L(48, 1)); SetDouble(mesh[8], L(3, 0.0762)); SetDouble(mesh[9], L(3, 0.0762));
        NotProven("the first column of a file that had none, made from a column of SAFE 20.1's own example");
        return first;
    }

    /// <summary>The line of a first column: one of a beam's made to stand on one point (SAFE 20.1's saves show the two alike but for that).</summary>
    Value? FirstColumnBay()
    {
        if (!IsSafeFile) return null;
        var bay = ((Model.Section(BaysSection).Items![BeamBayList].Items ?? []).LastOrDefault(b => Is(b, "LineBay", 1)) ?? SafeStart?.Section(BaysSection).Items![ColumnBayList].Items!.LastOrDefault(b => Is(b, "LineBay", 1)))?.Clone();
        if (bay is not null) bay.Items![6].Number = 1;
        return bay;
    }
}
