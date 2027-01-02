using System.Buffers.Binary;
using static CsiProMax.ProgramFiles.RecordLayouts;
namespace CsiProMax.ProgramFiles;

/// <summary>Frame hinge properties (Define > Section Properties > Hinge Properties), from SAP2000 26.3's own save P9
/// (pc-captures/sap-forms/P9, 2026-12-14): CPM-H9, Deformation Controlled, Moment M3 with the Steel defaults (points -E to
/// E -0.2/-8, -0.2/-6, -1.25/-6, -1/0, 0/0, 1/0, 1.25/6, 0.2/6, 0.2/8, IO 2, LS 4, CP 6, symmetric, to zero beyond E,
/// yield moment and rotation used, absolute length 1, isotropic). The list of hinge properties is the 64th byte of the
/// bridge block (S_BR, empty 00 in P8). Only that hinge is written; any other values are refused by name. A hinge assigned
/// to frames makes SAP2000 add a generated hinge whose yield values come from the frame's section, not learnt yet.</summary>
public sealed partial class SdbEdits
{
    // CPM-H9's 7410 bytes after its name, given by their non-zero runs.
    static readonly (int At, string Hex)[] HingeM3Runs = [
        (0, "0600000002000000010d535f48696e67654e4c50726f70030000000900000001"), (37, "0101"), (45, "f03f"), (53, "f03f"), (61, "f03f"), (69, "f03f"),
        (77, "f03f00010000000101000000010e535f48696e676553534375727665010000000109"), (120, "20c0"), (128, "18c0"), (136, "18c0"), (145, "80"),
        (168, "1840"), (176, "1840"), (184, "204001090000009a9999999999c9bf9a9999999999c9bf"), (213, "f4bf"), (221, "f0bf"), (237, "f03f"),
        (245, "f43f9a9999999999c93f9a9999999999c93f0106"), (316, "0106"), (345, "0103"), (357, "40"), (364, "1040"), (372, "18400103"), (386, "c0"),
        (393, "10c0"), (401, "18c00103"), (414, "e03f9a9999999999e93f"), (430, "f03f0103"), (443, "e0bf9a9999999999e9bf"), (459, "f0bf01"),
        (466, "01000000010000000101"), (487, "0101"), (500, "01000000010000000101"), (521, "0101"), (534, "01000000010000000101"), (555, "0101"),
        (565, "80564001000000010000000101"), (589, "0101"), (606, "01"), (616, "f03f"), (624, "f03f"), (632, "f03f"), (640, "f0bf"),
        (650, "01244d6174657269616c50726f706572747948797374657265736973506172616d657465727301"), (698, "2440"),
        (706, "2440666666666666e63f666666666666e63f"), (732, "012042524248617264656e696e6748797374657265736973506172616d657465727301"), (776, "f03f"),
        (784, "3940"), (792, "4940"), (808, "f03f"), (816, "3940"), (824, "4940"), (834, "01"),
        (843, "011d446567726164696e6748797374657265736973506172616d657465727301"), (884, "f03f"), (892, "f03f"), (900, "f03f"), (908, "1440"), (916, "2440"),
        (932, "f03f"), (940, "f03f"), (948, "f03f"), (956, "1440"), (964, "2440"), (974, "01"),
        (991, "0111535f48696e6765496e745375726661636501000000ffffffff050000000b00000001000001074172726179344401000000010b00000001074172726179334401000000010500000001074172726179324401000000010300000001"),
        (1093, "f0bf"), (1111, "01074172726179324401000000010300000001"), (1139, "f0bf"), (1157, "01074172726179324401000000010300000001"), (1185, "f0bf"),
        (1203, "01074172726179324401000000010300000001"), (1231, "f0bf"), (1249, "01074172726179324401000000010300000001"), (1277, "f0bf"),
        (1295, "010741727261793344010000000105000000010741727261793244010000000103000000010000009a9999999999e9bf9a9999999999c93f"),
        (1359, "010741727261793244010000000103000000010000009a9999999999e9bf9f0ac2a5bca6c73f83875885e897b33f010741727261793244010000000103000000010000009a9999999999e9bf0b63ff51181ac23f0b63ff51181ac23f010741727261793244010000000103000000010000009a9999999999e9bf84875885e897b33f9f0ac2a5bca6c73f010741727261793244010000000103000000010000009a9999999999e9bf72c653eb093d6c3c9a9999999999c93f01074172726179334401000000010500000001074172726179324401000000010300000001000000333333333333e3bf9a9999999999d93f"),
        (1607, "01074172726179324401000000010300000001000000333333333333e3bf9f0ac2a5bca6d73f83875885e897c33f01074172726179324401000000010300000001000000333333333333e3bf0b63ff51181ad23f0b63ff51181ad23f01074172726179324401000000010300000001000000333333333333e3bf84875885e897c33f9f0ac2a5bca6d73f01074172726179324401000000010300000001000000333333333333e3bf72c653eb093d7c3c9a9999999999d93f01074172726179334401000000010500000001074172726179324401000000010300000001000000989999999999d9bf343333333333e33f"),
        (1855, "01074172726179324401000000010300000001000000989999999999d9bff787517c0dbde13f44cb04c8dc63cd3f01074172726179324401000000010300000001000000989999999999d9bf9014ff7a2427db3f9014ff7a2427db3f01074172726179324401000000010300000001000000989999999999d9bf45cb04c8dc63cd3ff787517c0dbde13f01074172726179324401000000010300000001000000989999999999d9bfd5d47e70c72d853c343333333333e33f01074172726179334401000000010500000001074172726179324401000000010300000001000000989999999999c9bf9a9999999999e93f"),
        (2103, "01074172726179324401000000010300000001000000989999999999c9bf9f0ac2a5bca6e73f83875885e897d33f01074172726179324401000000010300000001000000989999999999c9bf0b63ff51181ae23f0b63ff51181ae23f01074172726179324401000000010300000001000000989999999999c9bf84875885e897d33f9f0ac2a5bca6e73f01074172726179324401000000010300000001000000989999999999c9bf72c653eb093d8c3c9a9999999999e93f01074172726179334401000000010500000001074172726179324401000000010300000001"),
        (2341, "f03f"), (2351, "01074172726179324401000000010300000001"), (2381, "478d32cf6b90ed3f64a9aea6e27dd83f01074172726179324401000000010300000001"),
        (2427, "cd3b7f669ea0e63fcd3b7f669ea0e63f01074172726179324401000000010300000001"),
        (2473, "64a9aea6e27dd83f478d32cf6b90ed3f01074172726179324401000000010300000001"), (2519, "075c143326a6913c"),
        (2533, "f03f01074172726179334401000000010500000001074172726179324401000000010300000001000000a09999999999c93f9a9999999999e93f"),
        (2599, "01074172726179324401000000010300000001000000a09999999999c93f9f0ac2a5bca6e73f83875885e897d33f01074172726179324401000000010300000001000000a09999999999c93f0b63ff51181ae23f0b63ff51181ae23f01074172726179324401000000010300000001000000a09999999999c93f84875885e897d33f9f0ac2a5bca6e73f01074172726179324401000000010300000001000000a09999999999c93f72c653eb093d8c3c9a9999999999e93f010741727261793344010000000105000000010741727261793244010000000103000000010000009c9999999999d93f343333333333e33f"),
        (2847, "010741727261793244010000000103000000010000009c9999999999d93ff787517c0dbde13f44cb04c8dc63cd3f010741727261793244010000000103000000010000009c9999999999d93f9014ff7a2427db3f9014ff7a2427db3f010741727261793244010000000103000000010000009c9999999999d93f45cb04c8dc63cd3ff787517c0dbde13f010741727261793244010000000103000000010000009c9999999999d93fd5d47e70c72d853c343333333333e33f01074172726179334401000000010500000001074172726179324401000000010300000001000000343333333333e33f9a9999999999d93f"),
        (3095, "01074172726179324401000000010300000001000000343333333333e33f9f0ac2a5bca6d73f83875885e897c33f01074172726179324401000000010300000001000000343333333333e33f0b63ff51181ad23f0b63ff51181ad23f01074172726179324401000000010300000001000000343333333333e33f84875885e897c33f9f0ac2a5bca6d73f01074172726179324401000000010300000001000000343333333333e33f72c653eb093d7c3c9a9999999999d93f010741727261793344010000000105000000010741727261793244010000000103000000010000009a9999999999e93f9a9999999999c93f"),
        (3343, "010741727261793244010000000103000000010000009a9999999999e93f9f0ac2a5bca6c73f83875885e897b33f010741727261793244010000000103000000010000009a9999999999e93f0b63ff51181ac23f0b63ff51181ac23f010741727261793244010000000103000000010000009a9999999999e93f84875885e897b33f9f0ac2a5bca6c73f010741727261793244010000000103000000010000009a9999999999e93f72c653eb093d6c3c9a9999999999c93f01074172726179334401000000010500000001074172726179324401000000010300000001"),
        (3573, "f03f"), (3591, "01074172726179324401000000010300000001"), (3619, "f03f"), (3637, "01074172726179324401000000010300000001"), (3665, "f03f"),
        (3683, "01074172726179324401000000010300000001"), (3711, "f03f"), (3729, "01074172726179324401000000010300000001"), (3757, "f03f"), (3781, "f0bf"),
        (3805, "f03f"), (3829, "f03f"), (3837, "f03f"), (3845, "f03f02"),
        (3859, "0111535f48696e6765496e745375726661636501000000ffffffff010000000b00000001000101074172726179344401000000010b00000001074172726179334401000000010100000001074172726179324401000000010300000001"),
        (3961, "f0bf"), (3979, "010741727261793344010000000101000000010741727261793244010000000103000000010000009a9999999999e9bf9a9999999999c93f"),
        (4043, "01074172726179334401000000010100000001074172726179324401000000010300000001000000333333333333e3bf9a9999999999d93f"),
        (4107, "01074172726179334401000000010100000001074172726179324401000000010300000001000000989999999999d9bf343333333333e33f"),
        (4171, "01074172726179334401000000010100000001074172726179324401000000010300000001000000989999999999c9bf9a9999999999e93f"),
        (4235, "01074172726179334401000000010100000001074172726179324401000000010300000001"), (4289, "f03f"),
        (4299, "01074172726179334401000000010100000001074172726179324401000000010300000001000000a09999999999c93f9a9999999999e93f"),
        (4363, "010741727261793344010000000101000000010741727261793244010000000103000000010000009c9999999999d93f343333333333e33f"),
        (4427, "01074172726179334401000000010100000001074172726179324401000000010300000001000000343333333333e33f9a9999999999d93f"),
        (4491, "010741727261793344010000000101000000010741727261793244010000000103000000010000009a9999999999e93f9a9999999999c93f"),
        (4555, "01074172726179334401000000010100000001074172726179324401000000010300000001"), (4601, "f03f"), (4625, "f0bf"), (4649, "f03f"), (4673, "f03f"),
        (4681, "f03f"), (4689, "f03f02"),
        (4703, "0111535f48696e6765496e745375726661636501000000ffffffff010000000b00000001000101074172726179344401000000010b00000001074172726179334401000000010100000001074172726179324401000000010300000001"),
        (4805, "f0bf"), (4823, "010741727261793344010000000101000000010741727261793244010000000103000000010000009a9999999999e9bf"),
        (4879, "9a9999999999c93f01074172726179334401000000010100000001074172726179324401000000010300000001000000333333333333e3bf"),
        (4943, "9a9999999999d93f01074172726179334401000000010100000001074172726179324401000000010300000001000000989999999999d9bf"),
        (5007, "343333333333e33f01074172726179334401000000010100000001074172726179324401000000010300000001000000989999999999c9bf"),
        (5071, "9a9999999999e93f01074172726179334401000000010100000001074172726179324401000000010300000001"),
        (5141, "f03f01074172726179334401000000010100000001074172726179324401000000010300000001000000a09999999999c93f"),
        (5199, "9a9999999999e93f010741727261793344010000000101000000010741727261793244010000000103000000010000009c9999999999d93f"),
        (5263, "343333333333e33f01074172726179334401000000010100000001074172726179324401000000010300000001000000343333333333e33f"),
        (5327, "9a9999999999d93f010741727261793344010000000101000000010741727261793244010000000103000000010000009a9999999999e93f"),
        (5391, "9a9999999999c93f01074172726179334401000000010100000001074172726179324401000000010300000001"), (5445, "f03f"), (5469, "f0bf"), (5493, "f03f"),
        (5517, "f03f"), (5525, "f03f"), (5533, "f03f02"),
        (5547, "0111535f48696e6765496e745375726661636501000000ffffffff050000000100000001000001074172726179344401000000010100000001074172726179334401000000010500000001074172726179324401000000010300000001"),
        (5657, "f03f"), (5667, "01074172726179324401000000010300000001"), (5697, "468d32cf6b90ed3f63a9aea6e27dd83f01074172726179324401000000010300000001"),
        (5743, "cd3b7f669ea0e63fcd3b7f669ea0e63f01074172726179324401000000010300000001"),
        (5789, "64a9aea6e27dd83f468d32cf6b90ed3f01074172726179324401000000010300000001"), (5835, "075c143326a6913c"), (5849, "f03f"), (5857, "f0bf"),
        (5881, "f03f"), (5905, "f03f"), (5913, "f03f"), (5921, "f03f02"), (5935, "010c5459466962657248696e67650100000001"),
        (5967, "011c48696e6765506172616d6574726963504d324d33436f6e63726574650100000001"), (6008, "f03f"), (6016, "f03f"), (6024, "f03f"), (6032, "f03f"),
        (6040, "f03f"), (6048, "f03f"), (6056, "f03f"), (6064, "f03f"), (6073, "40"), (6081, "40"), (6089, "40"),
        (6097, "409a9999999999f13f666666666666f63f01"), (6125, "f83f333333333333d33f333333333333d33f"),
        (6149, "d03f333333333333f33f333333333333f33f333333333333f33f333333333333f33f"), (6189, "f83f"), (6197, "f83f"), (6205, "2240"), (6213, "2240"),
        (6221, "2240"), (6229, "2240"), (6237, "f83f"), (6249, "0840"), (6257, "1440"), (6265, "1c40"), (6273, "0840"), (6281, "1440"), (6289, "1c40"),
        (6297, "f03f"), (6305, "f03f"), (6313, "f03f"), (6321, "f03f"),
        (6329, "f03f010000005df04f68f26434404ac00cedc15010405df04f68f26434404ac00cedc1501040"), (6374, "40"), (6382, "40"), (6390, "40"), (6398, "40"),
        (6405, "1040"), (6413, "1040"), (6421, "1040"), (6429, "1040"), (6437, "1840"), (6445, "1840"), (6453, "1840"), (6461, "1840"),
        (6469, "f03f011948696e6765506172616d6574726963504d324d33537465656c0100000001"), (6509, "f03f"), (6517, "f03f"), (6525, "f03f"), (6533, "f03f01"),
        (6542, "f03f"), (6550, "f03f"), (6558, "f03f"), (6566, "f03f"), (6575, "40"), (6583, "40"), (6591, "40"),
        (6599, "409a9999999999f13f666666666666f63f01"), (6630, "e03f9a9999999999c93f"),
        (6646, "f83f333333333333e33f9a9999999999c93f333333333333e33f9a9999999999c93f333333333333f33f333333333333f33f333333333333f33f333333333333f33f"),
        (6718, "f83f"), (6726, "f83f9a9999999999f93f9a9999999999f93f"), (6750, "2240"), (6758, "2240"), (6766, "2240"), (6774, "2240"),
        (6782, "f83f9a9999999999f93f"), (6802, "0840"), (6810, "1440"), (6818, "1c40"), (6826, "0840"), (6834, "1440"), (6842, "1c40"), (6850, "f03f"),
        (6858, "f03f"), (6866, "f03f"), (6874, "f03f"), (6882, "f03f010000005df04f68f26434404ac00cedc1501040"), (6911, "40"), (6919, "40"), (6926, "1040"),
        (6934, "1040"), (6942, "1840"), (6950, "1840"), (6958, "f03f0110535f48696e676543757276654461746101"),
        (6983, "010e535f48696e676553534375727665010000000109"), (7014, "20c0"), (7022, "18c0"), (7030, "18c0"), (7062, "1840"), (7070, "1840"),
        (7078, "204001090000009a9999999999c9bf9a9999999999c9bf"), (7107, "f4bf"), (7115, "f0bf"), (7131, "f03f"),
        (7139, "f43f9a9999999999c93f9a9999999999c93f0106"), (7210, "0106"), (7239, "0103"), (7251, "40"), (7258, "1040"), (7266, "18400103"), (7280, "c0"),
        (7287, "10c0"), (7295, "18c00103"), (7308, "e03f9a9999999999e93f"), (7324, "f03f0103"), (7337, "e0bf9a9999999999e9bf"), (7353, "f0bf"), (7395, "01"),
        (7403, "01000000010001"),
    ];

    static byte[] HingeM3Bytes()
    {
        var b = new byte[7410];
        foreach (var (at, hex) in HingeM3Runs) Convert.FromHexString(hex).CopyTo(b, at);
        return b;
    }

    /// <summary>True for a hinge property whose bytes after its name are P9's CPM-H9.</summary>
    // Two stresses of SAP2000's own, 200 and 40 kN, m, which it keeps in the model's force unit: the seed, from a Tonf, m model (S14b),
    // has 20.39 and 4.08, a kN, m model (Y1p, 2026-12-23) 200 and 40.
    static readonly (int At, double Value)[] HingeStresses = [(6335, 200), (6343, 40), (6351, 200), (6359, 40), (6888, 200), (6896, 40)];

    /// <summary>Puts a hinge's two own stresses in Tonf, m (<paramref name="tonf"/>, the seed's) or in kN, m.</summary>
    static void HingeUnits(byte[] b, bool tonf)
    {
        var seed = tonf ? HingeM3Bytes() : null;
        foreach (var (at, v) in HingeStresses)
            if (seed is null) BinaryPrimitives.WriteDoubleLittleEndian(b.AsSpan(at), v);
            else if (BinaryPrimitives.ReadDoubleLittleEndian(b.AsSpan(at)) == v) seed.AsSpan(at, 8).CopyTo(b.AsSpan(at));
    }

    /// <summary>The model is in kN, m (6 in StartUp), not Tonf, m (12).</summary>
    bool InKn => root.Field("StartUp")?.Items?[0].Number == 6;

    internal static bool IsSeedHingeM3(Value h) => h.Items?[^1].Bytes is { } b && b.AsSpan().SequenceEqual(HingeM3Bytes());

    List<Value> HingeProperties()
    {
        var br = root.Field("BR") ?? throw NoTemplate("the hinge properties' place");
        var list = br.Field("HingeProperties") ?? throw NoTemplate("the hinge properties' place");
        if (list.Items is null) { list.Items = []; list.Columns = 0; list.Rows = 1; }
        return list.Items;
    }

    /// <summary>True for a hinge SAP2000 generated for a frame from the property the frame was given (2 near the end of its record; P12, Y1a).</summary>
    static bool IsGenerated(Value h) => Generated(h);

    /// <summary>The 56 bytes of every hinge on a frame: the place of the property it was given, then of the hinge generated from it.</summary>
    List<byte[]> HingesOnFrames() => root.Field("BR")!.Items!.Any(v => v.Field("FrameHinges") is not null)
        ? [.. HingeList().SelectMany(a => a.Field("Hinges")?.Items ?? []).Select(x => x.Items?[0].Bytes is { Length: 56 } b ? b : throw Refused("a change to the hinge properties of a model with a hinge on a frame of a form no save shows"))] : [];

    /// <summary>A hinge property came (+1) or went (-1) at a 1-based place: the hinges on frames keep theirs (Y1c, Y1d and Y1e, 2026-12-23).</summary>
    void HingePlaces(int from, int by)
    {
        foreach (var b in HingesOnFrames())
            foreach (var k in new[] { 0, 4 })
                if (BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(k)) is var at && at >= from) BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(k), at + by);
    }

    /// <summary>A frame at a place from 1 goes: the hinges SAP2000 generated for it go with it, and those of the later frames name their
    /// frame by its new place (a generated hinge ends with its frame's place, P12 and Y1a). No save shows a frame with a hinge deleted.</summary>
    void GeneratedHingesAfter(string frame, int place, Value assign)
    {
        if (root.Field("BR")?.Field("HingeProperties")?.Items is not { Count: > 0 } list) return;
        static Span<byte> FrameOf(Value h) => h.Items![^1].Bytes.AsSpan(h.Items[^1].Bytes.Length - 11, 4);
        foreach (var x in assign.Field("Hinges")?.Items ?? [])
        {
            if (x.Items?[0].Bytes is not { Length: 56 } b) throw Refused($"deleting frame {frame}, whose hinge is of a form no save shows");
            var own = BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(4));
            NotProven($"frame {frame} deleted with its hinge");
            if (own < 1 || own > list.Count || !Generated(list[own - 1])) continue;
            list.RemoveAt(own - 1);
            HingePlaces(own + 1, -1);
        }
        foreach (var h in list.Where(Generated))
            if (BinaryPrimitives.ReadInt32LittleEndian(FrameOf(h)) is var at && at > place) BinaryPrimitives.WriteInt32LittleEndian(FrameOf(h), at - 1);
        Count(root.Field("BR")!.Field("HingeProperties")!);
    }

    /// <summary>Adds a Moment M3 hinge property with SAP2000's Steel defaults (P9's CPM-H9) after the others, before the hinges generated
    /// for frames (Y1d, 2026-12-23: CPM-H10B after CPM-H10 and before CPM-F1H1).</summary>
    public void AddDefaultHingeM3(string name)
    {
        Unlocked();
        var list = HingeProperties();
        if (list.Any(h => h.Field("Name")?.Text.Equals(name, StringComparison.OrdinalIgnoreCase) == true))
            throw new InvalidDataException($"The model already has a hinge property {name}.");
        var cls = System.Text.Encoding.ASCII.GetBytes("S_HingeProp");
        using var s = new MemoryStream();
        s.WriteByte(1); s.WriteByte((byte)cls.Length); s.Write(cls); s.Write(BitConverter.GetBytes(3));
        s.WriteByte(0); // the name, set below
        s.Write(HingeM3Bytes());
        var h = Model.Layouts.ReadRecord(s.ToArray(), ProvenVersion);
        SetText(h.Field("Name")!, name);
        if (InKn) HingeUnits(h.Items![^1].Bytes, false);
        var place = list.FindLastIndex(x => !IsGenerated(x)) + 1;
        HingePlaces(place + 1, 1);
        list.Insert(place, h);
        Count(root.Field("BR")!.Field("HingeProperties")!);
    }

    /// <summary>Takes out a hinge property that no frame uses; the later ones move up (X3d of X3c, 2026-12-22: HA, before HB), and
    /// the hinges on frames keep their properties and generated hinges by their new places (Y1c and Y1e, 2026-12-23).</summary>
    public void DeleteHingeProperty(string name)
    {
        Unlocked();
        var list = HingeProperties();
        var p = list.FindIndex(h => h.Field("Name")?.Text == name);
        if (p < 0) throw new InvalidDataException($"The file has no hinge property {name}.");
        if (ReadHingeM3(list[p]) is null && KindOf(list[p]) is null && ReadHingeRows(list[p], List("Materials")) is null) throw Refused($"deleting hinge property {name}, of a type SAP2000 was not seen to save");
        if (IsGenerated(list[p]) || HingesOnFrames().Any(b => BinaryPrimitives.ReadInt32LittleEndian(b) == p + 1)) throw Refused($"deleting hinge property {name}, which a frame has");
        list.RemoveAt(p);
        HingePlaces(p + 1, -1);
        Count(root.Field("BR")!.Field("HingeProperties")!);
    }

    /// <summary>Assigns a hinge property as SAP2000's Assign > Frame > Hinges does with User Defined and a relative distance
    /// (P12, pc-captures/sap-forms 2026-12-14: CPM-H10 at 0.05 on the steel I frames CPM-F1 to CPM-F9 of P01). SAP2000 adds
    /// one S_Hinge to the frame's hinge record, with the hinge it generates for the frame, and generates that hinge at the
    /// end of the list of hinge properties: the property's record named frame + "H1", its yield moment and rotation used
    /// (bytes 37 and 38 of the record 0) and given, and three whole numbers at its end (1, 2 and the frame's place from 1; every hinge has 1, a frame's second and third too, C2g 2026-12-23).
    /// The generated values fit all 9 P12 frames to the last bit: moment SF = EffFy Z33 (the material's expected yield
    /// stress, 1.1 Fy for A992), rotation SF = M L / ((6 E) I33), L the frame's length, the same on both sides.
    /// A property whose scale factors are given gives them to the generated hinge as they are, on a section of any kind (Y1a,
    /// 2026-12-23: H1 on a concrete rectangle); one that uses the yield values needs a steel I frame, as SAP2000 itself deletes such a
    /// hinge on a concrete section with no bars ("Error in regenerating hinges", Y1a's first try).</summary>
    public void AssignUserHinge(string frame, string hinge, double relativeDistance) => AssignUserHinge(frame, hinge, new HingeAt(1, relativeDistance), byCall: true);

    /// <summary>Where a user hinge is on its frame and what it is given there (NQ1, 2026-12-23): 1 at a relative distance, 2 at a distance from the I-end
    /// offset and 3 from the J-end's; a hinge length of its own in place of the property's (1 none, 2 absolute, 3 relative); its fibres' response saved.</summary>
    public sealed record HingeAt(int Kind, double Distance, int Over = 1, double Length = 0, bool Fibres = true);

    /// <summary>The kinds of place and of hinge length in SAP2000's words, by their numbers in the file.</summary>
    internal static readonly string[] HingeEnds = ["", "RelDist", "IEndOffset", "JEndOffset"], HingeLengths = ["", "None", "AbsLen", "RelLen"];

    /// <summary>A hinge's place as its record on a frame has it.</summary>
    public static HingeAt PlaceOf(Value hinge)
    {
        var b = hinge.Items![0].Bytes;
        var (kind, over) = (BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(32)), BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(36)));
        double At(int k) => BinaryPrimitives.ReadDoubleLittleEndian(b.AsSpan(k));
        var last = hinge.Items![^1];
        while (last.Items is { Count: > 0 } inside) last = inside[^1];
        return new(kind, At(kind == 1 ? 16 : 24), over, over == 3 ? At(40) : over == 2 ? At(48) : 0, last.Bytes is { Length: > 0 } tail ? tail[^1] != 0 : last.Number != 0);
    }

    /// <summary>The same, at a place of any kind.</summary>
    /// <param name="byCall">As SAP2000's API assigns it (P12); otherwise as its table does (NL1 to NQ4, NPQ8, NPQ10). They differ in three numbers of the record.</param>
    public void AssignUserHinge(string frame, string hinge, HingeAt at, bool byCall = false)
    {
        Unlocked();
        var relativeDistance = at.Kind == 1 ? at.Distance : 0;
        var frames = List("Frames");
        var record = Find(frames, FName, frame, "frame", "S_LINEOBJECTS", 4);
        var place = frames.IndexOf(record) + 1;
        var f = record.Items!;
        if (relativeDistance is < 0 or > 1) throw Refused($"a hinge at relative distance {relativeDistance} on frame {frame}");
        if (at.Kind != 1 && !(at.Distance >= 0 && at.Distance <= f[FLength].Double)) throw Refused($"a hinge {at.Distance} from the end of frame {frame}, {f[FLength].Double} long");
        if (at.Over != 1 && !(at.Length > 0)) throw Refused($"a hinge length of {at.Length} on frame {frame}");
        var props = HingeProperties();
        var prop = props.FirstOrDefault(h => h.Field("Name")?.Text == hinge) ?? throw new InvalidDataException($"The model has no hinge property {hinge}.");
        if (Generated(prop)) throw Refused($"hinge {hinge} on frame {frame}: it is one SAP2000 made for a frame");
        var given = ReadHingeM3(prop);
        var hinges = HingeList();
        if (hinges.Count != frames.Count) throw NoTemplate("a hinge assignment for every frame");
        var assign = hinges[place - 1];
        var had = assign.Field("Hinges")!.Items?.Count ?? 0;
        // A frame's second hinge and later ones: generated names H2, H3 go on from the first's (C2g, 2026-12-23: two on B2, three on B3),
        // and the frame keeps one S_Hinge and one result per hinge, in the order they were given.
        if (!Is(assign, "S_FrameHingeAssign", 2) || (had == 0 ? assign.Field("DistType")!.Number is not (0 or 1) : assign.Field("DistType")!.Number != 5 || assign.Field("Results")!.Items?.Count != had))
            throw Refused($"a hinge on frame {frame}, whose hinges are not user defined");
        // The generated hinge: the property's record, renamed, its yield values given.
        var generated = Clone(prop);
        var name = frame + "H" + (had + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (props.Any(h => h.Field("Name")?.Text == name)) throw Refused($"a hinge on frame {frame}: the model has a hinge property {name} already");
        SetText(generated.Field("Name")!, name);
        if (given is not null) PutHingeM3(generated.Items![^1].Bytes, ForFrame(at.Over == 1 ? given : given with { Relative = at.Over == 3, Length = at.Length }, record, frame, null, MayNotDrop(assign)));
        else
        {
            // Force controlled, interacting, fibre and parametric (NL4b and NL6, 2026-12-23).
            if (MayNotDrop(assign)) throw Refused($"hinge {hinge} on frame {frame}, whose hinges may not drop load: only a deformation controlled hinge of one direction was seen so (HO3)");
            generated.Items![^1].Bytes = MadeForFrame(prop.Items![^1].Bytes, hinge, record, frame, at);
        }
        PlaceUserHinge(assign, generated, props.IndexOf(prop) + 1, place, at, byCall && given is { YieldForce: true, YieldDispl: true });
    }

    /// <summary>Takes every user hinge off a frame, with the hinges generated for it, before the ones it has now are assigned again
    /// (one of several moved, changed or removed in Assign > Frame > Hinges, form check 2026-12-23). A frame left with none is as the
    /// frames of the file that never had one: SAP2000's default distribution.</summary>
    public void ClearUserHinges(string frame)
    {
        Unlocked();
        var frames = List("Frames");
        var hinges = HingeList();
        if (hinges.Count != frames.Count) throw NoTemplate("a hinge assignment for every frame");
        var assign = hinges[frames.IndexOf(Find(frames, FName, frame, "frame", "S_LINEOBJECTS", 4))];
        if (!Is(assign, "S_FrameHingeAssign", 2) || assign.Field("DistType")!.Number != 5 || assign.Field("Hinges")!.Items is not { Count: > 0 } held)
            throw Refused($"changing the hinges of frame {frame}, whose hinges are not user defined");
        var generated = held.Select(h => (int)BinaryPrimitives.ReadInt32LittleEndian(h.Items![0].Bytes.AsSpan(4))).OrderDescending().ToList();
        var props = HingeProperties();
        if (generated.Any(g => g < 1 || g > props.Count || !IsGenerated(props[g - 1]))) throw Refused($"changing the hinges of frame {frame}: a hinge generated for it is not in the list");
        assign.Field("DistType")!.Number = 1;
        assign.Field("Generated")!.Number = 0;
        SetList(assign.Field("Hinges")!, []);
        SetList(assign.Field("Results")!, []);
        foreach (var g in generated)
        {
            props.RemoveAt(g - 1);
            HingePlaces(g, -1);
        }
        Count(root.Field("BR")!.Field("HingeProperties")!);
        // SAP2000 26.3 writes one moved, changed or deleted the same way (T01 of 2026-12-31).
    }

    /// <summary>A property's fields as the hinge generated from it on a frame has them: its own scale factors, or, where it uses the yield
    /// values, those the hinge has already (<paramref name="had"/>, Y1d) or the ones SAP2000 works out of a steel I section (P12).</summary>
    HingeM3 ForFrame(HingeM3 given, Value record, string frame, (HingeM3 Property, HingeM3 Generated)? had, bool noDrop)
    {
        if (noDrop) return WithoutDrop(ForFrame(given, record, frame, had, false));
        // Every direction is made the same way (NL4b, 2026-12-23: P, V2, V3, T and M2 with values given).
        // A curvature of its own is one over the hinge's length too: 0.0123 on 0.25 m is a rotation of 0.003075 (NPQ10C H6, 2026-12-31).
        if (given.Curvature && !given.YieldDispl)
        {
            var over = given.Relative ? given.Length * record.Items![FLength].Double : given.Length;
            given = given with { Curvature = false, Relative = false, Length = 1, DisplSF = given.DisplSF * over, NegDisplSF = given.NegDisplSF * over };
        }
        if (!given.YieldForce && !given.YieldDispl) return given;
        if (had is { } h && h.Property.YieldForce == given.YieldForce && h.Property.YieldDispl == given.YieldDispl && h.Property.Curvature == given.Curvature
            && !(given.Curvature && given.YieldDispl))
            return given with { YieldForce = false, YieldDispl = false, ForceSF = given.YieldForce ? h.Generated.ForceSF : given.ForceSF, NegForceSF = given.YieldForce ? h.Generated.NegForceSF : given.NegForceSF,
                DisplSF = given.YieldDispl ? h.Generated.DisplSF : given.DisplSF, NegDisplSF = given.YieldDispl ? h.Generated.NegDisplSF : given.NegDisplSF };
        var (force, negative, displ, negativeDispl) = YieldIn(given.Direction, SteelOf(record, frame), frame);
        if (given.Curvature && given.YieldDispl)
        {
            // The yield curvature M / (E I) over the hinge's length: the hinge SAP2000 26.3 generates is one of rotation,
            // of length 1 (0.1 m long on frames of 3 and 5 m: NPQ8 H3b; 0.25 m and 0.08 of the frame: NPQ10C H6, 2026-12-31).
            var y = SteelOf(record, frame);
            var length = given.Relative ? given.Length * y.Length : given.Length;
            (displ, negativeDispl) = ((given.Direction == 5 ? y.Curvature2 : y.Curvature3) * length, null);
        }
        if (given.Curvature && given.YieldDispl) given = given with { Curvature = false, Relative = false, Length = 1 };
        return given with { YieldForce = false, YieldDispl = false, ForceSF = given.YieldForce ? force : given.ForceSF, NegForceSF = given.YieldForce ? negative : given.NegForceSF,
            DisplSF = given.YieldDispl ? displ : given.DisplSF, NegDisplSF = given.YieldDispl ? negativeDispl : given.NegDisplSF };
    }

    /// <summary>A frame's hinge overwrite "no load drop" (HO3 and HO5, 2026-12-23).</summary>
    static bool MayNotDrop(Value assign) => assign.Field("Overwrites")?.Items is { Count: 5 } over && over[3].Number != 0;

    /// <summary>The hinge SAP2000 generates for a frame whose hinges may not drop load: on each side points D and E are never under the point
    /// before them, and the curve goes on past E (HO3 against Y1a, NL2b against NL1b: an E above C stays, N-HI). The property itself stays as it
    /// is, and so do the displacements.</summary>
    static HingeM3 WithoutDrop(HingeM3 h)
    {
        var f = (double[])h.Force.Clone();
        HoldForce(f);
        return h with { Force = f, Extrapolated = true };
    }

    static void HoldForce(double[] f)
    {
        f[1] = Math.Min(f[1], f[2]); f[0] = Math.Min(f[0], f[1]);
        f[7] = Math.Max(f[7], f[6]); f[8] = Math.Max(f[8], f[7]);
    }

    /// <summary>A generated hinge of any kind made again after "no load drop" changed, from its property (NL1b to NL7, 2026-12-23): every force and
    /// angle has its curve as in <see cref="WithoutDrop"/>, a force controlled hinge does not drop load, a parametric steel one loses no strength
    /// (its curves are not used and stay), and a fibre hinge stays as it is.</summary>
    byte[] DropChanged(Value property, Value generated, bool noDrop, string frame)
    {
        const int force = HForce - 105, extrapolated = 0, drops = 40, steelLoss = 122, concreteLoss = 121; // places in a curve, after the groups, and in the parametric records
        if (generated.Items![^1].Bytes[0] is 11 or 12) return generated.Items[^1].Bytes;
        if (HingeBody.Read(property.Items![^1].Bytes) is not { } from || HingeBody.Read(generated.Items[^1].Bytes) is not { } made || from.Type != made.Type)
            throw Refused($"\"no load drop\" changed on frame {frame}, whose hinge {property.Field("Name")?.Text} is not of a kind SAP2000 was seen to save");
        if (made.Type is 13 or 14)
        {
            if (made.Type == 13) { made.Concrete[concreteLoss] = noDrop ? (byte)0 : from.Concrete[concreteLoss]; }
            else HingeBody.Put(made.Steel, steelLoss, noDrop ? 0 : HingeBody.Int(from.Steel, steelLoss));
        }
        else
            for (var c = 0; c < made.Curves.Count; c++)
            {
                double[] f = [.. Enumerable.Range(0, 9).Select(i => HingeBody.Dbl(noDrop ? made.Curves[c] : from.Curves[CurveOf(from, made, c)], force + 8 * i))];
                if (noDrop) HoldForce(f);
                for (var i = 0; i < 9; i++) HingeBody.Put(made.Curves[c], force + 8 * i, f[i]);
            }
        // The property's curve that a generated hinge's came from. A symmetric interacting hinge is generated with the angles its property leaves out:
        // 180 has 0's curve and 270 has 90's (NL6's ZI-MMU and ZI-PMM, two angles made four; ZI-PM3U, one made two).
        int CurveOf(HingeBody p, HingeBody g, int c)
        {
            if (p.Curves.Count == 1) return 0;
            if (p.Curves.Count == g.Curves.Count) return c;
            var (has, asks) = (p.Groups[p.Group], g.Groups[g.Group]);
            if (asks.Angles.Count > 0 && has.Axial.Count == asks.Axial.Count && has.Axial.Count * has.Angles.Count == p.Curves.Count && asks.Axial.Count * asks.Angles.Count == g.Curves.Count)
            {
                var angle = asks.Angles[c % asks.Angles.Count] % 180;
                var at = has.Angles.IndexOf(angle);
                if (at < 0) at = has.Angles.IndexOf(180 - angle); // SAP2000 does the same for an angle of 40 (NPQ8 D2, 2026-12-31)
                if (at >= 0) return c / asks.Angles.Count * has.Angles.Count + at;
            }
            throw Refused($"\"no load drop\" taken off frame {frame}: the curves of hinge {property.Field("Name")?.Text} are not those of the hinge generated for it");
        }
        made.AfterGroups[extrapolated] = noDrop ? (byte)1 : from.AfterGroups[extrapolated];
        made.AfterGroups[drops] = noDrop ? (byte)0 : from.AfterGroups[drops];
        return made.Bytes();
    }

    /// <summary>A straight steel frame's section, its material's expected yield stress and its E. SAP2000 works the same values out for every steel
    /// shape (NQ3, 2026-12-23: tube, pipe, channel, tee, angle, rectangle and circle; P12: I).</summary>
    (Value Section, double Fye, double E) SteelSectionOf(Value record, string frame)
    {
        var f = record.Items!;
        var sections = List("FrameSections");
        var sp = (int)f[FSection].Number;
        if (sp < 1 || sp > sections.Count) throw Refused($"a hinge on frame {frame}, which has no section");
        var section = sections[sp - 1];
        // SAP2000 26.3 itself deletes a hinge with yield values from a General section ("Error in regenerating hinges", NPQ8 H4, 2026-12-31), and from a
        // cold formed C (17) or Z (19) (NPQ10B H4).
        if (section.Field("Shape")?.Number is 10 or 17 or 19) throw Refused($"a hinge with yield values on frame {frame} of the {(section.Field("Shape")!.Number == 10 ? "General" : "cold formed")} section {section.Field("Name")?.Text}, which SAP2000 itself deletes; give the hinge its own scale factors");
        // A double channel (11) is as the rest (NPQ8 H4, 2026-12-31), and SAP2000 kept the hinges the Engine gave a drawn section (13), a cold
        // formed Hat (22) and a built up I with cover plates (23) as written (NPQ14 G1).
        if (section.Field("Shape")?.Number is not (>= 1 and <= 4 or >= 6 and <= 9 or 11 or 13 or 22 or 23)) NotProven($"a hinge on frame {frame} of section {section.Field("Name")?.Text}, a shape whose yield values no save shows");
        var materials = List("Materials");
        var mp = (int)section.Field("Material")!.Number;
        if (mp < 1 || mp > materials.Count) throw NoTemplate("the section's material");
        var material = materials[mp - 1];
        var steel = material.Field("Steel");
        var temps = material.Field("Temperatures")?.Items;
        if (steel?.Items is null || temps is not { Count: 1 }) throw Refused($"a hinge on frame {frame}: its section's material {material.Field("Name")?.Text} is not a steel of one temperature");
        var fye = steel.Field("EffFy")!.Double;
        var e = temps[0].Field("E")!.Items![0].Double;
        if (fye <= 0 || e <= 0 || f[FLength].Double <= 0) throw Refused($"a hinge on frame {frame}: its yield values come out 0");
        return (section, fye, e);
    }

    /// <summary>True for a frame, by its place from 1, whose section's material is a concrete.</summary>
    bool OnConcrete(int place)
    {
        var sections = List("FrameSections"); var materials = List("Materials");
        return List("Frames")[place - 1].Items![FSection].Number is >= 1 and var s && s <= sections.Count && sections[(int)s - 1].Field("Material")?.Number is >= 1 and var m && m <= materials.Count
            && materials[(int)m - 1].Field("Type")!.Number == 2; // a steel's record can hold the concrete part too (P12)
    }

    void PlaceUserHinge(Value assign, Value generated, int property, int place, HingeAt at, bool byCall)
    {
        var props = HingeProperties();
        var g = generated.Items![^1].Bytes;
        // From the record's end: 7391, 7395 and 7399 of a hinge of one direction, further in one with a surface.
        BinaryPrimitives.WriteInt32LittleEndian(g.AsSpan(g.Length - 19), 1);
        BinaryPrimitives.WriteInt32LittleEndian(g.AsSpan(g.Length - 15), 2);
        BinaryPrimitives.WriteInt32LittleEndian(g.AsSpan(g.Length - 11), place);
        props.Add(generated);
        Count(root.Field("BR")!.Field("HingeProperties")!);

        // The frame's record: user defined (5), generated (1), one S_Hinge (P12's, with the generated hinge's place and the
        // distance) and one S_FrameHingeResult of 0s.
        var item = Model.Layouts.ReadRecord(UserHingeBytes(), ProvenVersion);
        var x = item.Items![0].Bytes;
        if (!Is(item, "S_Hinge", 8) || x.Length != 56) throw NoTemplate("the user hinge record's 56 bytes");
        BinaryPrimitives.WriteInt32LittleEndian(x.AsSpan(0), property);
        BinaryPrimitives.WriteInt32LittleEndian(x.AsSpan(4), props.Count);
        // 0 and 1 where P12's, of yield values and assigned by the API, have 6 and 0.3.
        if (!byCall) { BinaryPrimitives.WriteInt32LittleEndian(x.AsSpan(8), 0); BinaryPrimitives.WriteDoubleLittleEndian(x.AsSpan(48), 1); }
        BinaryPrimitives.WriteDoubleLittleEndian(x.AsSpan(16), at.Kind == 1 ? at.Distance : 0);
        BinaryPrimitives.WriteDoubleLittleEndian(x.AsSpan(24), at.Kind == 1 ? 0 : at.Distance);
        // SAP2000's tables take the end but not the distance from it (NQ1: 0.7 given, 0 kept), so no save has one.
        BinaryPrimitives.WriteInt32LittleEndian(x.AsSpan(32), at.Kind);
        BinaryPrimitives.WriteInt32LittleEndian(x.AsSpan(36), at.Over);
        if (at.Over == 3) BinaryPrimitives.WriteDoubleLittleEndian(x.AsSpan(40), at.Length);
        if (at.Over == 2) BinaryPrimitives.WriteDoubleLittleEndian(x.AsSpan(48), at.Length);
        // Save Individual Fiber Response is the record's last byte.
        var last = item.Items![^1];
        while (last.Items is { Count: > 0 } inside) last = inside[^1];
        if (last.Bytes is { Length: > 0 } tail) (last.Bytes = (byte[])tail.Clone())[^1] = (byte)(at.Fibres ? 1 : 0); else last.Number = at.Fibres ? 1 : 0;
        // 1 on P12's steel frames, 2 on its concrete ones and on every frame given its hinge by the table (NL1 to NQ4).
        if ((!byCall || OnConcrete(place)) && item.Field("ASCE4113")?.Items?[0].Bytes is { Length: 162 } asce) asce[113] = 2;
        assign.Field("DistType")!.Number = 5;
        assign.Field("Generated")!.Number = (assign.Field("Hinges")!.Items?.Count ?? 0) + 1;
        SetList(assign.Field("Hinges")!, [.. assign.Field("Hinges")!.Items ?? [], item]);
        var result = Blank("S_FrameHingeResult", 3);
        SetList(assign.Field("Results")!, [.. assign.Field("Results")!.Items ?? [], result]);
    }

    // A frame's hinge record as every frame of P01, P15b and Model-B has it: DistType 1, no hinges, and after the absolute
    // hinge length (0.3) the bytes 0.1, 00 01, 1, 1.2, 5 and 0. P19e (pc-captures/sap-forms/P19, 2026-12-16) shows this is
    // the Nonlinear Beam Column distribution with IsHgeLenRel No.
    internal const double DefaultHingeLength = 0.3;
    const string DefaultHingeTail = "9A9999999999B93F000100000001000000333333333333F33F0500000000";

    /// <summary>The absolute hinge length when the record is SAP2000's default (Nonlinear Beam Column, not relative), or null.</summary>
    internal static double? NonlinearBeamColumnLength(Value assign) =>
        assign.Field("DistType")?.Number == 1 && assign.Field("Hinges")?.Items is not { Count: > 0 } && assign.Items?[^1].Bytes is { Length: 38 } x
            && Convert.ToHexString(x.AsSpan(8)) == DefaultHingeTail ? BitConverter.ToDouble(x, 0) : null;

    /// <summary>A frame's hinge overwrites (Assign > Frame > Hinge Overwrites), each value where SAP2000 26.3 put it in HO1 to HO5 (2026-12-23): whether the
    /// frame is divided at its hinges, the relative length there, whether a hinge length overwrite is used instead, and the limiting negative stiffness
    /// ratio. A null keeps the file's. When the hinges may no longer drop load, or may again, the frame's generated hinges are made again from their
    /// properties (HO3).</summary>
    public void SetHingeOverwrites(string frame, bool divide, double? length, bool? useOverwrite, bool noDrop, double? ratio)
    {
        Unlocked();
        var frames = List("Frames");
        var hinges = HingeList();
        if (hinges.Count != frames.Count) throw NoTemplate("a hinge assignment for every frame");
        var assign = hinges[frames.IndexOf(Find(frames, FName, frame, "frame", "S_LINEOBJECTS", 4))];
        if (assign.Field("Overwrites")?.Items is not { Count: 5 } over) throw NoTemplate("a frame's hinge overwrites");
        if (assign.Field("Hinges")?.Items is not { Count: > 0 }) throw Refused($"hinge overwrites on frame {frame}, which has no hinge");
        if (length is { } l && !(l is > 0 and <= 1)) throw Refused($"a relative length of {l} at the hinges of frame {frame}");
        if (ratio is { } r && !(r is > 0 and <= 1)) throw Refused($"a limiting negative stiffness ratio of {r} on frame {frame}");
        if (noDrop != MayNotDrop(assign))
        {
            var list = HingeProperties();
            var again = new List<(Value Hinge, byte[] Bytes)>();
            foreach (var b in assign.Field("Hinges")!.Items!.Select(h => h.Items![0].Bytes))
            {
                var (property, generated) = (BinaryPrimitives.ReadInt32LittleEndian(b), BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(4)));
                if (generated == 0) continue; // SAP2000 generated none for this frame (W14a2's concrete frames)
                var own = Item(list, generated, "generated hinge");
                again.Add((own, DropChanged(Item(list, property, "hinge property"), own, noDrop, frame)));
            }
            foreach (var (h, bytes) in again) h.Items![^1].Bytes = bytes;
            over[3].Number = noDrop ? 1 : 0;
        }
        over[0].Number = divide ? 1 : 0;
        if (length is { } len) SetDouble(over[1], len);
        if (useOverwrite is { } use) over[2].Number = use ? 1 : 0;
        if (ratio is { } neg) SetDouble(over[4], neg);
    }

    /// <summary>Assign > Frame > Hinges' Hinge Distribution Type as SAP2000 26.3 saved it in P19e from P15b: Nonlinear Beam
    /// Column, IsHgeLenRel No and an absolute hinge length (0.085 on frame 213) changes only the record's first double, the
    /// absolute length (0.3 before). Only a frame whose record is that default kind is written; any other is refused.</summary>
    public void SetHingeLengthAbsolute(string frame, double length)
    {
        Unlocked();
        var frames = List("Frames");
        var record = Find(frames, FName, frame, "frame", "S_LINEOBJECTS", 4);
        var hinges = HingeList();
        if (hinges.Count != frames.Count) throw NoTemplate("a hinge assignment for every frame");
        var assign = hinges[frames.IndexOf(record)];
        if (!Is(assign, "S_FrameHingeAssign", 2) || NonlinearBeamColumnLength(assign) is null)
            throw Refused($"the hinge distribution of frame {frame}: its hinge record is not the Nonlinear Beam Column default P19e changed");
        if (!(length > 0) || !double.IsFinite(length)) throw Refused($"a hinge length of {length} on frame {frame}");
        var x = (byte[])assign.Items![^1].Bytes!.Clone(); // a copy: a new frame's record may share its bytes with another's
        BinaryPrimitives.WriteDoubleLittleEndian(x, length);
        assign.Items[^1].Bytes = x;
    }

    // The S_Hinge SAP2000 put in CPM-F1's hinge record in P12 (765 bytes from its 01 and class name), by its non-zero runs:
    // 1, the hinge's place (2, CPM-F1H1), M3 (6), relative distance 0.05 at byte 29, then 1, 1, 0.1 and 0.3 and its ASCE 41,
    // FEMA 356 and Caltrans parts. Only the place and the distance change from frame to frame (CPM-F1 to CPM-F9).
    static readonly (int At, string Hex)[] UserHingeRuns = [(0, "0107535f48696e676508000000010000000200000006"), (29, "9a9999999999a93f"), (45, "01000000010000009a9999999999b93f333333333333d33f010d48696e67654153434534313137010000000300000002"), (162, "59c0"), (170, "5940"), (178, "5940"), (184, "9a9999999999b93f"), (201, "01"), (209, "7b14ae47e17a843f"), (247, "59c0"), (259, "5940"), (267, "59409a9999999999c93f9a9999999999c93f"), (295, "e03f010000000100000001"), (310, "9a9999999999b93f"), (328, "1040010d48696e67654153434534313133010000000300000002"), (423, "59c0"), (431, "5940"), (439, "5940"), (445, "9a9999999999b93f"), (462, "01"), (470, "7b14ae47e17a843f010000000100000001"), (491, "9a9999999999b93f"), (509, "1040010e535f48696e676546454d413335360100000003"), (539, "02"), (609, "59c0"), (617, "5940"), (625, "5940"), (631, "9a9999999999b93f00100000000b"), (656, "010f535f48696e676543616c7472616e7302"), (687, "f03f01"), (729, "100000000b00000001"), (764, "01")];

    static byte[] UserHingeBytes()
    {
        var b = new byte[765];
        foreach (var (at, hex) in UserHingeRuns) Convert.FromHexString(hex).CopyTo(b, at);
        return b;
    }

    static void SetList(Value list, List<Value> items)
    {
        list.Items = items;
        list.Rows = 1;
        list.Columns = items.Count;
    }
}
