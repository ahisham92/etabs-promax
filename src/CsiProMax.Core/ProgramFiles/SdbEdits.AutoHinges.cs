using System.Buffers.Binary;
using System.IO.Compression;

namespace CsiProMax.ProgramFiles;

/// <summary>SAP2000's automatic frame hinges (Assign > Frame > Hinges, Auto) and the way a frame's hinges are spread along it, written as SAP2000 26.3
/// saved them (HA1 and HA2, 2026-12-24; <see cref="SdbAutoHinge"/>). Each hinge on a frame has a property SAP2000 generated for it. One with none is
/// not even in SAP2000's own export (NP6's ZH-A), and SAP2000 works a generated one out again when it makes its analysis model (NP6's ZHC-B): so the
/// Engine gives a new hinge the generated property SAP2000 made for one of the same kind, for SAP2000 to work out on its frame.</summary>
public sealed partial class SdbEdits
{
    /// <summary>The generated hinges of SAP2000's saves, by code, member and direction.</summary>
    static readonly Lazy<Dictionary<string, byte[]>> GeneratedHinges = new(() =>
    {
        const string seed = "hinges-sap2000.txt";
        using var stream = typeof(SdbEdits).Assembly.GetManifestResourceStream(seed) ?? throw new InvalidOperationException(seed + " is missing.");
        using var reader = new StreamReader(stream);
        var all = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var space = line.IndexOf(' ');
            using var gzip = new GZipStream(new MemoryStream(Convert.FromBase64String(line[(space + 1)..])), CompressionMode.Decompress);
            using var bytes = new MemoryStream();
            gzip.CopyTo(bytes);
            all[line[..space]] = bytes.ToArray();
        }
        return all;
    });

    /// <summary>True for a hinge record that names no property of the model: an automatic one.</summary>
    internal static bool IsAutoHinge(Value hinge) => hinge.Items?[0].Bytes is { Length: 56 } b && BinaryPrimitives.ReadInt32LittleEndian(b) == 0 && BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(8)) is 2 or 4 or 6;

    Value HingeAssignOf(string frame, out int place)
    {
        place = FramePlace(frame);
        var hinges = HingeList();
        if (hinges.Count != List("Frames").Count) throw NoTemplate("a hinge assignment for every frame");
        var assign = hinges[place - 1];
        if (!Is(assign, "S_FrameHingeAssign", 2)) throw Refused($"the hinges of frame {frame}, a record of a form no save shows");
        return assign;
    }

    static void SetSpread(Value assign, SdbHingeSpread spread)
    {
        assign.Field("DistType")!.Number = spread.Type;
        assign.Items![^1].Bytes = spread.Bytes();
    }

    /// <summary>Another way of spreading the hinges of a frame that has none: they come with the first hinge it is given.</summary>
    public void SetHingeSpread(string frame, SdbHingeSpread spread)
    {
        Unlocked();
        var assign = HingeAssignOf(frame, out _);
        if (assign.Field("Hinges")!.Items is { Count: > 0 }) throw Refused($"the hinge distribution of frame {frame}, whose hinges are given by a property");
        SetSpread(assign, spread);
    }

    /// <summary>Gives a frame its automatic hinges, in place of the automatic ones it has; none leaves it with none and the spread given.</summary>
    public void SetAutoHinges(string frame, SdbHingeSpread spread, IReadOnlyList<SdbAutoHinge> hinges)
    {
        Unlocked();
        var assign = HingeAssignOf(frame, out var place);
        ClearAuto(frame, assign);
        SetSpread(assign, spread);
        if (hinges.Count == 0) return;
        var record = List("Frames")[place - 1].Items!;
        var concrete = OnConcrete(place);
        var cases = List("LoadCases");
        var props = HingeProperties();
        int CaseAt(string name) => cases.FindIndex(c => c.Field("Name")?.Text == name) is >= 0 and var at ? at + 1 : throw new InvalidDataException($"The model has no load case {name}.");
        List<SdbAutoHinge> all = spread.Places(record[FLength].Double, hinges[0].At.Fibres) is { } places ? [.. places.Select(p => hinges[0] with { At = p })] : [.. hinges];
        if (!spread.Placed && hinges.Count > 1) throw Refused($"{hinges.Count} automatic hinges on frame {frame}, whose hinges the program places: it has one kind for them all");
        if (record[FCurved].Number != 0) NotProven($"an automatic hinge on the curved frame {frame}, written as on a straight one");
        var (items, results) = (new List<Value>(), new List<Value>());
        foreach (var h in all)
        {
            // SAP2000 keeps a steel hinge on a concrete section and the other way round (HA2c, 2026-12-24): whether its analysis takes it is its own check.
            if (h.OnConcrete is { } wants && wants != concrete) NotProven($"frame {frame}: a hinge for {(wants ? "concrete" : "steel")} on a section that is {(concrete ? "" : "not ")}of concrete, kept by SAP2000 but not analysed by it yet");
            if (h.At.Kind != 1 && !(h.At.Distance >= 0 && h.At.Distance <= record[FLength].Double)) throw Refused($"a hinge {h.At.Distance} from the end of frame {frame}, {record[FLength].Double} long");
            var name = frame + "H" + (items.Count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (props.Any(p => p.Field("Name")?.Text == name)) throw Refused($"a hinge on frame {frame}: the model has a hinge property {name} already");
            props.Add(GeneratedFor(name, h, place));
            items.Add(HingeRecord(assign, h.Bytes(CaseAt, props.Count), spread.Placed, frame));
            results.Add(Blank("S_FrameHingeResult", 3));
            if (h.Guessed() is { } guess) NotProven($"frame {frame}: {guess}, in the place beside the ones SAP2000's saves show");
        }
        Count(root.Field("BR")!.Field("HingeProperties")!);
        assign.Field("Generated")!.Number = items.Count;
        SetList(assign.Field("Hinges")!, items);
        SetList(assign.Field("Results")!, results);
        // Hinges the program places are of the frame's own kind, which its record keeps apart too.
        if (!spread.Placed)
        {
            var own = HingeRecord(assign, all[0].Bytes(CaseAt, 0), false, frame);
            var at = assign.Items!.FindIndex(v => v.Name == "Hinge");
            BinaryPrimitives.WriteDoubleLittleEndian(own.Items![0].Bytes.AsSpan(16), 0);
            BinaryPrimitives.WriteDoubleLittleEndian(own.Items[0].Bytes.AsSpan(24), 0);
            BinaryPrimitives.WriteInt32LittleEndian(own.Items[0].Bytes.AsSpan(32), 1);
            BinaryPrimitives.WriteInt32LittleEndian(own.Items[0].Bytes.AsSpan(36), 1);
            BinaryPrimitives.WriteDoubleLittleEndian(own.Items[0].Bytes.AsSpan(40), 0.1);
            assign.Items[at] = own;
        }
        if (spread.Type == 3 && (spread.ByNumber || spread.AtEnds || all.Count > 1)) NotProven($"frame {frame}: {all.Count} hinges equally spaced; SAP2000's saves have one in the middle of its frame, so look at their places in SAP2000");
        NotProven($"frame {frame}: its automatic hinge{(all.Count > 1 ? "s" : "")} as SAP2000's saves have {(all.Count > 1 ? "them" : "it")}; the strength shown is SAP2000's for another frame until it makes its analysis model, which works it out for this one");
    }

    static Value HingeRecord(Value assign, (byte[] Place, byte[] Asce17, byte[] Asce13, byte[] Fema, byte[] Caltrans) bytes, bool placed, string frame)
    {
        var own = assign.Field("Hinge");
        if (own?.Items is not { Count: 5 } || own.Class != "S_Hinge") throw NoTemplate($"frame {frame}'s own hinge");
        var made = Clone(own);
        if (!placed) BinaryPrimitives.WriteDoubleLittleEndian(bytes.Place.AsSpan(48), BinaryPrimitives.ReadInt32LittleEndian(bytes.Place.AsSpan(36)) == 2 ? BinaryPrimitives.ReadDoubleLittleEndian(bytes.Place.AsSpan(48)) : 1);
        foreach (var (value, b) in new[] { (made.Items![0], bytes.Place), (made.Field("ASCE4117")?.Items?[0], bytes.Asce17), (made.Field("ASCE4113")?.Items?[0], bytes.Asce13), (made.Field("FEMA356")?.Items?[0], bytes.Fema), (made.Field("Caltrans")?.Items?[0], bytes.Caltrans) })
        {
            if (value?.Bytes is null || value.Bytes.Length != b.Length) throw NoTemplate($"frame {frame}'s own hinge in SAP2000 26's form");
            value.Bytes = b;
        }
        return made;
    }

    Value GeneratedFor(string name, SdbAutoHinge h, int place)
    {
        var all = GeneratedHinges.Value;
        // A direction no save has for this member or code: the other code's, then the concrete column's; SAP2000 works out its own.
        var bytes = new[] { (h.Code, h.Kind), (6, h.Kind), (6, 2) }.Select(k => all.GetValueOrDefault($"{k.Item1}.{k.Item2}.{h.Direction}")).FirstOrDefault(b => b is not null) ?? throw NoTemplate("a generated hinge of its kind");
        bytes = (byte[])bytes.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(bytes.Length - 11), place);
        if (bytes.Length == 7410) bytes[602] = (byte)(h.Extrapolated ? 1 : 0); // the load kept past point E (HA1a and HA2a, 213H1)
        using var s = new MemoryStream();
        s.WriteByte(1); s.WriteByte(11); s.Write("S_HingeProp"u8); s.Write(BitConverter.GetBytes(3));
        s.WriteByte(0); // the name, set below
        s.Write(bytes);
        var made = Model.Layouts.ReadRecord(s.ToArray(), Model.Version);
        SetText(made.Field("Name")!, name);
        return made;
    }

    /// <summary>Takes every automatic hinge off a frame, with the ones SAP2000 generated for it.</summary>
    void ClearAuto(string frame, Value assign)
    {
        var held = assign.Field("Hinges")!.Items ?? [];
        if (held.Exists(h => !IsAutoHinge(h))) throw Refused($"changing the hinges of frame {frame}, which are not all automatic");
        if (held.Count == 0) return;
        var props = HingeProperties();
        foreach (var g in held.Select(h => BinaryPrimitives.ReadInt32LittleEndian(h.Items![0].Bytes.AsSpan(4))).Where(g => g > 0).OrderDescending().ToList())
        {
            if (g > props.Count || !IsGenerated(props[g - 1])) throw Refused($"changing the hinges of frame {frame}: a hinge generated for it is not in the list");
            props.RemoveAt(g - 1);
            HingePlaces(g, -1);
        }
        assign.Field("Generated")!.Number = 0;
        SetList(assign.Field("Hinges")!, []);
        SetList(assign.Field("Results")!, []);
        Count(root.Field("BR")!.Field("HingeProperties")!);
    }
}
