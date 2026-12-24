using System.Buffers.Binary;
using System.Globalization;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

public sealed partial class SdbEdits
{
    /// <summary>A steel design overwrite's two blocks as SAP2000 26.3 kept them for D19011's frames with nothing of the user's
    /// (NP5, 2026-12-24): what a frame with no overwrite yet starts from.</summary>
    static readonly byte[][] NewSteelOverwrite =
    [
        Convert.FromHexString("0000000000000000000000000000000000000000000000000000000000000000000000000000F03F000000000000F03F00000000000000000700000001000000010000000000000000000840000000000000F03F000000000000F03F0100000001000000" +
        "000000000000F03F000000000000F03F02000000010000000100000002000000010000000200000001000000010000000000000000005E400000000000005E4000000000008076400000000000006E400000000000006E40000000000000000000000000" +
        "00000000000000000000000000000000000000000000000000000000010000000000000000000000000000000000F03F000000000000F03F000000000000F03F010000000000000000000101000000000000000000000000000000000101000000"),
        Convert.FromHexString("010100000000000000000000000101000000000000000000000000000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F333333333333EB3F33" +
        "3333333333EB3F000000000000F03F00000000000000000000000000000000000000000000F03F000000000000F03F000000000000F03F000000000000F03F01000000000000000000F03F000000000000F03F000000000000F03F000000000000F03F66" +
        "6666666666F63F000000000000F03F000000000000F03F01000000010000000200000001000000000000000000F03FCDCCCCCCCCCCF43F000000000000F03F00000000008066400000000000004E400000000000C0724001000000010000000100000000" +
        "0000000000E03F000000000000E03F0000000000000000000000000000000001000000000000000000E03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F00" +
        "0000000000F03F000000000000F03F000000000000F03F000000000000000000000000000000000200000001000000000000000000000002000000000000000000000001000000010000000000000000000000000000000000F03F000000000000F03F00" +
        "00000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000F03F02000000000000000000000000" +
        "0000000000000000000000000000000000000000000000000000000000000001000000000000000000000000000000000000000000000000000000666666666666EE3F010F00000000000000000000000000000000000000000000000000000000000000" +
        "0000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000010A000000000000" +
        "0000000000000000000000000000000000000000000000000000000000000000000000000002000000000000000000000000000000000000000100000002000000"),
    ];

    /// <summary>An aluminum and a cold formed design overwrite's block as SAP2000 26.3 saved them with nothing of the user's (DS15 under
    /// EN 1999, DS03 under AISI-16, 2026-12-24), after the frame's place.</summary>
    static readonly byte[] NewAluminumOverwrite = Convert.FromHexString(
        "00000000000000000500000001000000010000000100000000000000000000800000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000" +
        "00000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000F03F9B9C095EE0FEFF3F9B9C095EE0FEFF3F" +
        "000000000000F03F000000000000F03F333333333333EB3F333333333333EB3F000000000000F03F000000000000E03F52B81E85EB510040000000000000E03F52B81E85EB510040000000000000F03F0000000000000080000000000000000000000000" +
        "00000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000F03F00000000" +
        "0000F03F00000000000000000000000002000000000000000000F03FE6913F1878EEEC3F0100000000000000000000000000000000000000000000000000F03F000000000000F03F00000000000000800000000000000080000000000000008000000000" +
        "00000080000000000000008000000000000000800000000000000080000000000000008000000000000000800000000000000080000000000000008000000000000000800000000000000000FFFFFFFF000000000000F03F000000000000F03F00000000" +
        "0000F03F000000000000F03F000000000000F03F000000000000F03F");
    static readonly byte[] NewColdFormedOverwrite = Convert.FromHexString(
        "00000000000000000600000002000000010000000000000000005E400000000000005E4000000000008076400000000000006E400000000000006E4000000000000000000000000000000000000000000000000000000000000000000000000000000000" +
        "000000000000000000000000000000000000F03F000000000000F03F000000000000F03F9B9C095EE0FEFF3F9B9C095EE0FEFF3F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F" +
        "000000000000F03F010000000000000000000000000000000000000000000000000000000000000000000000000000000000F03F000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000" +
        "000000000000000000000000000000000000000000000000000000000000F03F000000000000F03F9B9C095EE0FEFF3F00000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000001000000" +
        "0000000000000000000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F0100000000000000000000000000000000000000000000000000F03F000000000000F03F0000000000000000" +
        "0000F03F000000000000F03F0000000000000000000000000000000000000000020000000000000000000000000000000000F03F010000000100000002000000000000000000F03F00000000000000000000000000000000000000000000F03F02000000" +
        "02000000000000000000F03F000000000000000000000000000000000100000000000000000000000000000000000000000000000000000000000000000000000000000001000000");

    static readonly (string Item, int Block, int At)[] FromSteelPreferences =
        [("Omega0", 0, 68), ("DLRat", 0, 148), ("SDLAndLLRat", 0, 156), ("LLRat", 0, 164), ("TotalRat", 0, 172), ("NetRat", 0, 180), ("SRatioLimit", 1, 659)];

    /// <summary>The frame's design (its field 52), the record and its format, the raw blocks' places in it, where the first block has
    /// the frame's section, and the blocks of a frame with nothing of the user's.</summary>
    static (int Procedure, string Class, int Format, int[] Raws, int Section, byte[][] Fresh) OverwriteShape(string kind) => kind switch
    {
        "Steel" => (1, "S_SteelData", 11, [1, 3], 56, NewSteelOverwrite),
        "Concrete" => (2, "S_ConcreteData", 12, [0], 4, [NewConcreteOverwrite]),
        "Aluminum" => (7, "S_AluminumData", 8, [1], 8, [NewAluminumOverwrite]),
        _ => (8, "S_ColdFormedData", 7, [1], 8, [NewColdFormedOverwrite]),
    };

    /// <summary>A design overwrite's frame place, its raw blocks and their places in the record; null for a shape not learnt.</summary>
    internal static (long Frame, byte[][] Blocks, int[] At)? OverwriteBlocks(Value o) => o switch
    {
        { Format: 12, Items: [{ Kind: Kind.Raw, Bytes.Length: 830 } raw] } => (BinaryPrimitives.ReadInt32LittleEndian(raw.Bytes), [raw.Bytes], [0]),
        { Format: 11, Items: [{ Kind: Kind.Int32 } frame, { Kind: Kind.Raw, Bytes.Length: 297 } first, _, { Kind: Kind.Raw, Bytes.Length: 865 } second] } => (frame.Number, [first.Bytes, second.Bytes], [1, 3]),
        { Format: 8, Items: [{ Kind: Kind.Int32 } frame, { Kind: Kind.Raw, Bytes.Length: 628 } raw] } => (frame.Number, [raw.Bytes], [1]),
        { Format: 7, Items: [{ Kind: Kind.Int32 } frame, { Kind: Kind.Raw, Bytes.Length: 672 } raw] } => (frame.Number, [raw.Bytes], [1]),
        _ => null,
    };

    /// <summary>Sets some of a frame's steel, concrete, aluminum or cold formed design overwrites, of any code: each number, the design section's place and a
    /// choice is kept as minus itself when the user set it, and as the program's own when not (SdbModel.FrameOverwrites). A frame with
    /// no record gets one, as a new frame of D19011 does (N01 to N04). The places are SapDesign's; an item none of them shows is refused by name.</summary>
    /// <param name="kind">Steel, Concrete, Aluminum or Cold Formed.</param>
    public void SetFrameOverwrites(string kind, string frame, IReadOnlyDictionary<string, string> set)
    {
        Unlocked();
        var own = SapDesign.Kinds.FirstOrDefault(k => k.Kind == kind && k.Overwrites.Length > 0);
        if (own.Kind is null) throw Refused($"frame {frame}'s {kind.ToLowerInvariant()} design overwrites (no SAP2000 file of ours has one)");
        var steel = kind == "Steel";
        var shape = OverwriteShape(kind);
        var code = root.Field(own.Record)?.Field("Code")?.Text ?? "";
        var items = SapDesign.Items(kind, 'O', code);
        var frames = List("Frames");
        var place = frames.FindIndex(x => x.Items![0].Text == frame) + 1;
        if (place == 0) throw new InvalidDataException($"The model has no frame {frame}.");
        var f = frames[place - 1].Items!;
        var holder = Nested(root, own.Overwrites);
        // The values are worked out before the record is made, so a refusal leaves the file as it was.
        var changes = new List<(SapDesign.Place At, byte[] Bytes)>();
        // A new record takes these from the preferences, as SAP2000 did in all of DS00's and DS01's records (2026-12-24).
        var fresh = shape.Fresh.Select(x => (byte[])x.Clone()).ToArray();
        if (Array.Find(root.Field(own.Record)?.Items?.ToArray() ?? [], x => x.Kind == Kind.Raw)?.Bytes is { } preferences && preferences.Length == own.Length)
            foreach (var (item, block, at) in steel ? FromSteelPreferences : kind == "Concrete" ? [("TanTheta", 0, 124)] : [])
                if (SapDesign.PlaceOf(kind, 'P', code, item) is { Type: 'D' } p && BitConverter.ToDouble(preferences, p.At) is > 0 and var v && SapDesign.Sane(v)) BinaryPrimitives.WriteDoubleLittleEndian(fresh[block].AsSpan(at), v);
        foreach (var (field, text) in set)
        {
            var item = items.FirstOrDefault(i => i.Name.Equals(field, StringComparison.OrdinalIgnoreCase));
            if (item is null || SapDesign.PlaceOf(kind, 'O', code, item.Name) is not { } p) throw Refused($"frame {frame}'s {kind.ToLowerInvariant()} design overwrite {field} {text} under {code} (no save shows where SAP2000 keeps it)");
            var free = text.Length == 0 || text.StartsWith("Prog", StringComparison.OrdinalIgnoreCase);
            var b = new byte[p.Type == 'D' ? 8 : 4];
            if (p.Type == 'D')
            {
                double v = 0;
                if (!free && (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out v) || v < 0)) throw Refused($"frame {frame}'s {kind.ToLowerInvariant()} design overwrite {field} {text}");
                BinaryPrimitives.WriteDoubleLittleEndian(b, v > 0 ? -v : Math.Abs(BinaryPrimitives.ReadDoubleLittleEndian(fresh[p.Block].AsSpan(p.At))));
            }
            else
            {
                var words = SapDesign.Words(kind, 'O', code, item.Name);
                var n = free ? p.Type == 'S' ? (int)f[FSection].Number : BinaryPrimitives.ReadInt32LittleEndian(fresh[p.Block].AsSpan(p.At))
                    : p.Type == 'S' ? -(List("FrameSections").FindIndex(s => s.Field("Name")?.Text == text) + 1) : -(Array.FindIndex(words, w => w.Equals(text, StringComparison.OrdinalIgnoreCase)) + 1);
                if (n == 0) throw p.Type == 'S' ? new InvalidDataException($"The model has no frame section {text}.") : Refused($"frame {frame}'s {kind.ToLowerInvariant()} design overwrite {field} {text}: {code} has {string.Join(", ", words)}");
                BinaryPrimitives.WriteInt32LittleEndian(b, n);
            }
            changes.Add((p, b));
        }
        var record = holder?.Items?.Find(o => OverwriteBlocks(o) is { } x && x.Frame == place);
        if (record is null)
        {
            // Field 52 is the frame's design (1 steel, 2 concrete, 7 aluminum, 8 cold formed, 9 none), 53 its place in that design's list.
            if (f[FMesh].Number > 0 && f[FOverwrite].Number != shape.Procedure) throw Refused($"frame {frame}'s {kind.ToLowerInvariant()} design overwrites: the frame has overwrites of another design");
            if (holder is null)
            {
                // The list sits, present or not, in the version block after the design's preferences (D19011 has the steel one, P01 has none).
                var at = root.Items!.FindIndex(x => x.Name == own.Record);
                var present = root.Items.Skip(at + 1).TakeWhile(x => x.Name is null or "").SelectMany(x => x.Items ?? []).FirstOrDefault(x => x.Kind == Kind.Present) ?? throw NoTemplate($"the {kind.ToLowerInvariant()} design overwrites");
                present.Items = [holder = new Value { Kind = steel ? Kind.ListNoFlag : Kind.List, Name = own.Overwrites, Items = [] }];
            }
            holder.Items ??= [];
            record = kind == "Concrete" && holder.Items.Count > 0 ? Clone(holder.Items[^1]) : Blank(shape.Class, shape.Format);
            var r = record.Items!;
            if (kind != "Concrete") r[0].Number = place;
            if (steel) SetText(r[2], "");
            var made = fresh.Select(x => (byte[])x.Clone()).ToArray();
            if (kind == "Concrete") BinaryPrimitives.WriteInt32LittleEndian(made[0], place);
            BinaryPrimitives.WriteInt32LittleEndian(made[0].AsSpan(shape.Section), (int)f[FSection].Number);
            for (var k = 0; k < made.Length; k++) r[shape.Raws[k]].Bytes = made[k];
            holder.Items.Add(record);
            Count(holder);
            (f[FOverwrite].Number, f[FMesh].Number) = (shape.Procedure, holder.Items.Count);
        }
        var blocks = OverwriteBlocks(record) ?? throw NoTemplate($"a {kind.ToLowerInvariant()} design overwrite of the shape SAP2000 26.3 saved");
        foreach (var group in changes.GroupBy(c => c.At.Block))
        {
            var b = (byte[])blocks.Blocks[group.Key].Clone();
            foreach (var (p, bytes) in group) bytes.CopyTo(b, p.At);
            record.Items![blocks.At[group.Key]].Bytes = b;
        }
        NotProven($"{kind.ToLowerInvariant()} design overwrite {string.Join(", ", set.Keys)}");
    }
}
