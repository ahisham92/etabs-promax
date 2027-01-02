using System.Buffers.Binary;
using System.Globalization;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

public sealed partial class SdbEdits
{
    /// <summary>A steel design overwrite's two blocks as SAP2000 26.3 kept them for Model-B's frames with nothing of the user's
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
    /// <summary>The same under AA 2015 and AA 2020, which SAP2000 fills in another way (DS02 and DS18).</summary>
    static readonly byte[] NewAluminumOverwriteAa = Convert.FromHexString(
        "000000000000000005000000010000000100000001000000000000000000F03F0000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000" +
        "00000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000F03F9B9C095EE0FEFF3F9B9C095EE0FEFF3F" +
        "000000000000F03F000000000000F03F333333333333EB3F333333333333EB3F000000000000F03F000000000000E03F52B81E85EB510040000000000000E03F52B81E85EB510040000000000000F03F0000000000000000000000000000000001000000" +
        "01000000010000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000F03F00000000" +
        "0000F03F00000000000000000000000002000000000000000000F03F335019FF3EE3EC3F0100000000000000000000000000000000000000000000000000F03F000000000000F03F000000000000F03F0000000000000000000000000000000000000000" +
        "0000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000010000000200000001000000000000000000F03F000000000000F03F00000000" +
        "0000F03F000000000000F03F000000000000F03F000000000000F03F");
    static readonly byte[] NewColdFormedOverwrite = Convert.FromHexString(
        "00000000000000000600000002000000010000000000000000005E400000000000005E4000000000008076400000000000006E400000000000006E4000000000000000000000000000000000000000000000000000000000000000000000000000000000" +
        "000000000000000000000000000000000000F03F000000000000F03F000000000000F03F9B9C095EE0FEFF3F9B9C095EE0FEFF3F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F" +
        "000000000000F03F010000000000000000000000000000000000000000000000000000000000000000000000000000000000F03F000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000" +
        "000000000000000000000000000000000000000000000000000000000000F03F000000000000F03F9B9C095EE0FEFF3F00000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000001000000" +
        "0000000000000000000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F000000000000F03F0100000000000000000000000000000000000000000000000000F03F000000000000F03F0000000000000000" +
        "0000F03F000000000000F03F0000000000000000000000000000000000000000020000000000000000000000000000000000F03F010000000100000002000000000000000000F03F00000000000000000000000000000000000000000000F03F02000000" +
        "02000000000000000000F03F000000000000000000000000000000000100000000000000000000000000000000000000000000000000000000000000000000000000000001000000");

    /// <summary>What a new record takes from the preferences, as SAP2000 did in every record of DS00 to DS94 (2026-12-24).</summary>
    static readonly Dictionary<string, (string Item, int Block, int At)[]> FromPreferences = new()
    {
        ["Steel"] = [("FrameType", 0, 60), ("Omega0", 0, 68), ("Omega", 0, 84), ("DLRat", 0, 148), ("SDLAndLLRat", 0, 156), ("LLRat", 0, 164), ("TotalRat", 0, 172), ("NetRat", 0, 180), ("SRatioLimit", 1, 659)],
        ["Concrete"] = [("TanTheta", 0, 124)],
        ["Aluminum"] = [("SRatioLimit", 0, 428), ("DCLimit", 0, 428)],
    };

    /// <summary>The blocks of a frame with nothing of the user's under this code: what one save of the kind has, with the preferences'
    /// values and the few numbers SAP2000 fills in another way for some codes.</summary>
    byte[][] FreshOverwrite(string kind, string code, (string Record, int Length) own) => FreshOverwrite(root, kind, code, own);

    internal static byte[][] FreshOverwrite(Value root, string kind, string code, (string Record, int Length) own)
    {
        bool Is(params string[] codes) => codes.Any(c => code.StartsWith(c, StringComparison.OrdinalIgnoreCase));
        byte[][] of = kind == "Aluminum" && Is("AA") ? [NewAluminumOverwriteAa] : OverwriteShape(kind).Fresh;
        var fresh = of.Select(x => (byte[])x.Clone()).ToArray();
        void Number(int block, int at, double v) => BinaryPrimitives.WriteDoubleLittleEndian(fresh[block].AsSpan(at), v);
        if (kind == "Steel" && Is("Chinese")) Number(0, 240, 0.9); // the net area ratio
        if (kind == "Concrete" && !Is("ACI", "AASHTO"))
        {
            // Metric codes: 25 mm and 1 mm where ACI and AASHTO have 1 inch, and 0.4 mm (DS09, DS12, DS67 to DS94).
            Number(0, 510, 0.025); Number(0, 774, 0.0004); Number(0, 810, 0.001);
            // The program's own frame type, by its number in the code's list (DS67, DS68, DS71, DS81).
            if ((Is("AS 3600-2018") ? 2 : Is("AS 3600", "Chinese") ? 3 : Is("Indian IRC") ? 4 : 1) is > 1 and var type) BinaryPrimitives.WriteInt32LittleEndian(fresh[0].AsSpan(8), type);
        }
        if (root.Field(own.Record) is not { } record || record.Items?.FirstOrDefault(x => x.Kind == Kind.Raw)?.Bytes is not { } preferences) return fresh;
        if (SdbOlderDesign.Missing(own.Record, record.Format, preferences.Length, own.Length) is { } gaps) preferences = SdbOlderDesign.Widened(preferences, gaps);
        if (preferences.Length != own.Length) return fresh;
        foreach (var (item, block, at) in FromPreferences.GetValueOrDefault(kind) ?? [])
            if (SapDesign.PlaceOf(kind, 'P', code, item) is not { } p) continue;
            else if (p.Type == 'D' && BitConverter.ToDouble(preferences, p.At) is > 0 and var v && SapDesign.Sane(v)) Number(block, at, v);
            else if (p.Type == 'W' && BitConverter.ToInt32(preferences, p.At) is > 0 and < 60 and var n) BinaryPrimitives.WriteInt32LittleEndian(fresh[block].AsSpan(at), n);
        return fresh;
    }

    /// <summary>The frame's design (its field 52), the record and its format, the raw blocks' places in it, where the first block has
    /// the frame's section, and the blocks of a frame with nothing of the user's.</summary>
    static (int Procedure, string Class, int Format, int[] Raws, int Section, byte[][] Fresh) OverwriteShape(string kind) => kind switch
    {
        "Steel" => (1, "S_SteelData", 11, [1, 13], 56, NewSteelOverwrite),
        "Concrete" => (2, "S_ConcreteData", 12, [0], 4, [NewConcreteOverwrite]),
        "Aluminum" => (7, "S_AluminumData", 8, [1], 8, [NewAluminumOverwrite]),
        _ => (8, "S_ColdFormedData", 7, [1], 8, [NewColdFormedOverwrite]),
    };

    /// <summary>A design overwrite's frame place, its raw blocks and their places in the record; null for a shape not learnt.</summary>
    internal static (long Frame, byte[][] Blocks, int[] At)? OverwriteBlocks(Value o) => o switch
    {
        { Format: 12, Items: [{ Kind: Kind.Raw, Bytes.Length: 830 } raw] } => (BinaryPrimitives.ReadInt32LittleEndian(raw.Bytes), [raw.Bytes], [0]),
        // The braces stand between the two blocks (SapBracing). The places were learnt from records without one, whose second block began 27 bytes before this one.
        { Format: 11, Items: [{ Kind: Kind.Int32 } frame, { Kind: Kind.Raw, Bytes.Length: 264 } first, .., { Kind: Kind.Raw, Bytes.Length: 838 } second] } => (frame.Number, [first.Bytes, [.. new byte[BeforeSecond], .. second.Bytes]], [1, 13]),
        // An older file saved again by SAP2000 26.3 has the two lists near the end empty (2026-12-31): what is before and after them is at the same places.
        { Format: 11, Items: [{ Kind: Kind.Int32 } frame, { Kind: Kind.Raw, Bytes.Length: 264 } first, .., { Kind: Kind.Raw, Bytes.Length: EmptyLists } second] } => (frame.Number, [first.Bytes, [.. new byte[BeforeSecond], .. second.Bytes[..BeforeLists], .. new byte[838 - EmptyLists], .. second.Bytes[BeforeLists..]]], [1, 13]),
        { Format: 8, Items: [{ Kind: Kind.Int32 } frame, { Kind: Kind.Raw, Bytes.Length: 628 } raw] } => (frame.Number, [raw.Bytes], [1]),
        { Format: 7, Items: [{ Kind: Kind.Int32 } frame, { Kind: Kind.Raw, Bytes.Length: 672 } raw] } => (frame.Number, [raw.Bytes], [1]),
        _ => null,
    };

    /// <summary>A design overwrite of any version: the frame's place and the newest blocks. For an older record (SdbOlderDesign) they are worked out from its own
    /// values, and Stretches says where each is in it; null for a shape not learnt.</summary>
    internal static (long Frame, byte[][] Blocks, int[] At, List<SdbOlderDesign.Stretch>? Stretches)? OverwriteOf(string kind, Value o, byte[][] fresh)
    {
        if (OverwriteBlocks(o) is var (frame, blocks, at)) return (frame, blocks, at, null);
        if (!OlderOverwrite(kind, o) || SdbOlderDesign.Blocks(kind, o, fresh) is not { } worked) return null;
        return (o.Items![0].Number, worked, [], SdbOlderDesign.Stretches(kind, o));
    }

    /// <summary>The design section of every design overwrite: the frame's place, the bytes it stands in and where in them. It is the frame's
    /// own section's place while SAP2000 chooses it, and minus the place of one the user chose.</summary>
    List<(long Frame, Value Raw, int At)> OverwriteSections()
    {
        var all = new List<(long, Value, int)>();
        foreach (var kind in SapDesign.Kinds.Where(k => k.Overwrites.Length > 0))
            foreach (var o in Nested(root, kind.Overwrites)?.Items ?? [])
                if (OverwriteSectionOf(kind.Kind, o) is { } one) all.Add(one);
        return all;
    }

    /// <summary>Where one design overwrite, of any version, keeps its design section; null for a shape not learnt.</summary>
    static (long Frame, Value Raw, int At)? OverwriteSectionOf(string kind, Value o) =>
        OverwriteBlocks(o) is { } x ? (x.Frame, o.Items![x.At[0]], OverwriteShape(kind).Section)
        : OlderOverwrite(kind, o) ? (o.Items![0].Number, o.Items[1], kind == "Concrete" ? 0 : OverwriteShape(kind).Section) : null;

    static int OverwriteSection((long Frame, Value Raw, int At) o) => o.Raw.Kind == Kind.Int32 ? (int)o.Raw.Number : BinaryPrimitives.ReadInt32LittleEndian(o.Raw.Bytes.AsSpan(o.At));

    static void OverwriteSection((long Frame, Value Raw, int At) o, int place)
    {
        if (o.Raw.Kind == Kind.Int32) { o.Raw.Number = place; return; } // SAP2000 24.0.4 (format 9)
        o.Raw.Bytes = (byte[])o.Raw.Bytes.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(o.Raw.Bytes.AsSpan(o.At), place);
    }

    /// <summary>
    /// What a save of ours left in a file when it deleted unused frame sections before 0.5.0: the places of the sections moved, and the
    /// design sections of the frames' overwrites did not. SAP2000 26.3 opens such a file, says "Error cleaning Frame Section Arrays - Error
    /// No.9" at the analysis and analyses its frames with other sections, or none (C4: 1,980 piles without a section, 2027-01-01).
    /// </summary>
    /// <param name="Moved">How many frames' design sections stood on another section than their own: the right one is the frame's own, as SAP2000 saves it.</param>
    /// <param name="Lost">The frames whose design section the engineer chose, where the file names a place past the last section: it is the frame's own from now on.</param>
    /// <param name="Doubt">The frames whose design section the engineer chose, which may be another by now: left as it is.</param>
    public sealed record AstraySections(int Moved, IReadOnlyList<string> Lost, IReadOnlyList<string> Doubt)
    {
        /// <summary>In words, for the one who opens the file.</summary>
        public string Said(string file, string program) =>
            $"{file} was saved by CSI ProMax before 0.5.0 after a frame section was deleted or changed, and {Moved + Lost.Count:N0} frames' design sections were left on the wrong place. {program} can analyse such a file with wrong sections, "
            + $"so results {program} gave of this file before can't be trusted. The Engine has put them right in the model: Save to put it in the file, then run it again."
            + (Lost.Count > 0 ? $" The design section chosen for {Few(Lost)} can't be known any more, so {program} uses the member's own: choose it again." : "")
            + (Doubt.Count > 0 ? $" Please check the design section chosen for {Few(Doubt)}: it may have been another one." : "");

        static string Few(IReadOnlyList<string> names) => $"{(names.Count == 1 ? "frame" : "frames")} {string.Join(", ", names.Take(30))}{(names.Count > 30 ? $" and {names.Count - 30} more" : "")}";
    }

    /// <summary>The design sections astray in a SAP2000 file; null when there are none, as in every file SAP2000 saved itself.</summary>
    public static AstraySections? DesignSectionsAstray(ProgramFile file)
    {
        if (!file.Program.Equals("SAP2000", StringComparison.OrdinalIgnoreCase)) return null;
        var model = ProgramModel.ReadOnly(file);
        // only a file of the format the Engine writes can have them
        return model.Version != ProvenVersion || model.SectionCount != 1 ? null : new SdbEdits(model, null, mend: false).MendDesignSections(look: true);
    }

    /// <summary>Puts the design sections that are astray on their frames' own (with <paramref name="look"/>, only says which are).</summary>
    AstraySections? MendDesignSections(bool look = false)
    {
        var frames = root.Field("Frames")?.Items ?? [];
        var count = root.Field("FrameSections")?.Items?.Count ?? 0;
        int moved = 0;
        List<string> lost = [], chosen = [];
        var mends = new List<((long, Value, int) Of, int Place)>();
        foreach (var o in OverwriteSections())
        {
            if (o.Frame < 1 || o.Frame > frames.Count || frames[(int)o.Frame - 1].Items is not { } frame || frame[FSection].Number is not (>= 0 and var own) || own > count) continue;
            var of = OverwriteSection(o);
            if (of > 0 && of != own) { moved++; mends.Add((o, (int)own)); }
            else if (-of > count) { lost.Add(frame[FName].Text ?? ""); mends.Add((o, (int)own)); }
            else if (of < 0) chosen.Add(frame[FName].Text ?? "");
        }
        if (mends.Count == 0) return null;
        if (!look) foreach (var (o, place) in mends) OverwriteSection(o, place);
        return new(moved, lost, chosen);
    }

    const int BeforeSecond = 27, BeforeLists = 640, EmptyLists = 670;

    /// <summary>A block as the record keeps it: a steel one's first ends where the braces begin, its second starts after them.</summary>
    static byte[] BlockOf(string kind, int block, byte[] bytes) => kind != "Steel" ? bytes : block == 0 ? bytes[..264] : bytes[BeforeSecond..];

    /// <summary>A model with steel (or concrete, aluminum, cold formed) design overwrites has a record for every frame of that design (every
    /// real file of ours: 165 of 165 concrete and 16 of 16 steel frames of Model-B, 2,837 of 2,837 of the pile model, each of DR's). With one
    /// left out SAP2000 says "an indexing error in the Concrete Design Overwrites was detected and corrected" on opening, the same for steel,
    /// and drops what is there; its own save DS65-1 does it too (the Engine's files DOPN, 2026-12-24).
    /// SAP2000 marks a frame added through its API as concrete whatever its material, and corrects that when it opens the file
    /// (DSBASE and DS00-0): such a frame gets its own material's design first.</summary>
    bool EveryFrameOfTheDesign(string kind, Value holder, List<Value> frames, byte[][] fresh)
    {
        var (design, before) = (OverwriteShape(kind).Procedure, holder.Items!.Count);
        for (var n = 1; n <= frames.Count; n++)
        {
            var f = frames[n - 1].Items!;
            if (f[FMesh].Number > 0) continue;
            if (f[FOverwrite].Number == 2 && DesignOf(f[FSection].Number) is { } own) f[FOverwrite].Number = own;
            if (f[FOverwrite].Number == design) AddOverwrite(kind, holder, frames, n, fresh);
        }
        return holder.Items.Count > before;
    }

    /// <summary>True for a design overwrite as an older SAP2000 keeps it: the frame's place first, then the newest one's values, fewer of them.</summary>
    static bool OlderOverwrite(string kind, Value o) => o.Class == OverwriteShape(kind).Class && o.Format < OverwriteShape(kind).Format && o.Items is [{ Kind: Kind.Int32 }, _, ..];

    /// <summary>A record with nothing of the user's in an older file's own format. Each stretch of values of the older record is the start of the newest one's
    /// with the pieces its version lacks left out (SdbOlderDesign; until then the steel ones of 20 and 21 were filled as if none was missing, 2027-01-02). Without one SAP2000 26.3 says "an indexing error in the Steel Design Overwrites was detected and corrected" when it opens the file.</summary>
    static Value FreshOlderOverwrite(string kind, Value like, int frame, byte[][] fresh)
    {
        var one = Clone(like);
        var items = one.Items!;
        items[0].Number = frame;
        var (part, at) = (0, 0);
        var stretches = SdbOlderDesign.Stretches(kind, like) ?? throw NoTemplate($"a {kind.ToLowerInvariant()} design overwrite of format {like.Format}");
        for (var i = 1; i < items.Count; i++)
        {
            var v = items[i];
            if (v.Kind is Kind.List or Kind.ListNoFlag)
            {
                if (at > 0) (part, at) = (part + 1, 0);
                // The braces of a steel, aluminum or cold formed frame; the two lists of numbers near the end keep their length, all 0.
                if (kind != "Concrete" && !(part == 2 && kind == "Steel")) v.Items = null;
                else foreach (var n in v.Items ?? []) { n.Number = 0; n.Bytes = new byte[n.Bytes.Length]; }
                continue;
            }
            if (kind != "Concrete" && v.Kind != Kind.Raw)
            {
                if (at > 0) (part, at) = (part + 1, 0);
                v.Number = v.Name == "Braces" ? 1 : 0;
                continue;
            }
            var size = v.Kind == Kind.Raw ? v.Bytes.Length - v.Pad : v.Kind == Kind.Double ? 8 : v.Kind == Kind.Int32 ? 4 : 0;
            var bytes = new byte[size];
            foreach (var s in stretches.Where(s => s.Item == i)) fresh[s.Block].AsSpan(s.At, s.Length).CopyTo(bytes.AsSpan(s.Own));
            if (v.Kind == Kind.Int32) v.Number = BinaryPrimitives.ReadInt32LittleEndian(bytes); else v.Bytes = [.. bytes, .. new byte[v.Pad]];
            at += size;
        }
        return one;
    }

    /// <summary>Adds a record with nothing of the user's for the frame at this place of the model's list, at the end of the design's list.</summary>
    Value AddOverwrite(string kind, Value holder, List<Value> frames, int at, byte[][] fresh)
    {
        var shape = OverwriteShape(kind);
        var one = kind == "Concrete" && holder.Items!.Count > 0 ? Clone(holder.Items[^1]) : Blank(shape.Class, shape.Format);
        var (r, of) = (one.Items!, frames[at - 1].Items!);
        if (kind != "Concrete") r[0].Number = at;
        var made = fresh.Select(x => (byte[])x.Clone()).ToArray();
        if (holder.Items!.Count > 0 && OlderOverwrite(kind, holder.Items[^1]))
        {
            BinaryPrimitives.WriteInt32LittleEndian(made[0].AsSpan(shape.Section), (int)of[FSection].Number);
            holder.Items.Add(FreshOlderOverwrite(kind, holder.Items[^1], at, made));
            (of[FOverwrite].Number, of[FMesh].Number) = (shape.Procedure, holder.Items.Count);
            return holder.Items[^1];
        }
        if (kind == "Steel") SapBracing.Set(one, []);
        if (kind == "Concrete") BinaryPrimitives.WriteInt32LittleEndian(made[0], at);
        BinaryPrimitives.WriteInt32LittleEndian(made[0].AsSpan(shape.Section), (int)of[FSection].Number);
        for (var k = 0; k < made.Length; k++) r[shape.Raws[k]].Bytes = BlockOf(kind, k, made[k]);
        holder.Items!.Add(one);
        (of[FOverwrite].Number, of[FMesh].Number) = (shape.Procedure, holder.Items.Count);
        return one;
    }

    /// <summary>The last step of a save: a frame the Engine added, or gave another section or no overwrite, in a model with design overwrites gets
    /// its record too, or SAP2000 drops every frame's on opening (EveryFrameOfTheDesign). A model with none, and records of a shape not learnt, stay as they are.</summary>
    public void CompleteFrameOverwrites()
    {
        var frames = root.Field("Frames")?.Items;
        if (frames is null) return;
        OverwritesLeftBehind(frames);
        foreach (var kind in SapDesign.Kinds.Where(k => k.Overwrites.Length > 0))
            if (Nested(root, kind.Overwrites) is { Items: { Count: > 0 } list } holder && (OverwriteBlocks(list[^1]) is not null && list[^1].Format == OverwriteShape(kind.Kind).Format || OlderOverwrite(kind.Kind, list[^1]))
                && EveryFrameOfTheDesign(kind.Kind, holder, frames, FreshOverwrite(kind.Kind, root.Field(kind.Record)?.Field("Code")?.Text ?? "", (kind.Record, kind.Length))))
                Count(holder);
        MarkSteelOverwrites(root);
    }

    /// <summary>Takes out every design overwrite whose frame says it has none: that of a frame given no section, as the program does it. Kept, SAP2000 26.3
    /// stopped at "An indexing error in the Steel Design Overwrites was detected and corrected" on opening a 25.0 file whose beam had lost its section
    /// (the final test of 0.5.4, 2027-01-02). The places of the later ones move down by one in their frames.</summary>
    void OverwritesLeftBehind(List<Value> frames)
    {
        foreach (var kind in SapDesign.Kinds.Where(k => k.Overwrites.Length > 0))
        {
            if (Nested(root, kind.Overwrites) is not { Items: { Count: > 0 } list } holder) continue;
            var before = list.Count;
            for (var at = list.Count; at > 0; at--)
            {
                if (OverwriteSectionOf(kind.Kind, list[at - 1]) is not { Frame: > 0 } own || own.Frame > frames.Count || frames[(int)own.Frame - 1].Items![FMesh].Number != 0) continue;
                list.RemoveAt(at - 1);
                foreach (var f in frames)
                    if (f.Items![FOverwrite].Number == OverwriteShape(kind.Kind).Procedure && f.Items[FMesh].Number > at) f.Items[FMesh].Number--;
            }
            if (list.Count == before) continue;
            if (list.Count == 0) (holder.Items, holder.Rows, holder.Columns) = (null, 0, 0); else Count(holder);
        }
    }

    /// <summary>The last byte of the steel preferences says whether the model has steel overwrites: 1 in every save of SAP2000's with some, of any code, 0 in
    /// those with none (DS30, DS40, DS45, DS50, Model-B). With 0 SAP2000 opens the file without a message and leaves every steel overwrite out (the
    /// Engine's files of AISC 360-05, 360-16 and 360-22, 2026-12-31): only a model with some already kept them.</summary>
    public static void MarkSteelOverwrites(Value root)
    {
        if (root.Field("SteelPreferences")?.Items?.LastOrDefault(v => v.Kind == Kind.Raw) is not { Bytes.Length: > 1000 } block) return;
        var mark = (byte)(Nested(root, "SteelOverwrites") is { Items.Count: > 0 } ? 1 : 0);
        if (block.Bytes[^1] == mark) return;
        block.Bytes = (byte[])block.Bytes.Clone();
        block.Bytes[^1] = mark;
    }

    /// <summary>The design a frame of this section has from its material: 1 steel, 2 concrete, 7 aluminum, 8 cold formed (DS03 and DS15, 2026-12-24); null for another.</summary>
    long? DesignOf(long section)
    {
        var material = section > 0 ? Item(List("FrameSections"), (int)section, "frame section").Field("Material")?.Number ?? 0 : 0;
        return material <= 0 ? null : Item(List("Materials"), (int)material, "material").Field("Type")?.Number switch { 1 => 1, 2 => 2, 4 => 7, 5 => 8, _ => null };
    }

    /// <summary>Sets some of a frame's steel, concrete, aluminum or cold formed design overwrites, of any code: each number, the design section's place and a
    /// choice is kept as minus itself when the user set it, and as the program's own when not (SdbModel.FrameOverwrites). A frame with
    /// no record gets one, as a new frame of Model-B does (N01 to N04). The places are SapDesign's; an item none of them shows is refused by name.</summary>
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
        var fresh = FreshOverwrite(kind, code, (own.Record, own.Length));
        foreach (var (field, text) in set)
        {
            var item = items.FirstOrDefault(i => i.Name.Equals(field, StringComparison.OrdinalIgnoreCase));
            if (item is null || SapDesign.PlaceOf(kind, 'O', code, item.Name) is not { } p) throw Refused($"frame {frame}'s {kind.ToLowerInvariant()} design overwrite {field} {text} under {code} (no save shows where SAP2000 keeps it)");
            var free = text.Length == 0 || text.StartsWith("Prog", StringComparison.OrdinalIgnoreCase)
                || SapDesign.OwnWord(kind, item.Name, 1) is { } own1 && text.Equals(own1, StringComparison.OrdinalIgnoreCase) && !SapDesign.Words(kind, 'O', code, item.Name).Contains(own1);
            var b = new byte[p.Type is 'D' or 'U' ? 8 : 4];
            if (p.Type is 'D' or 'U')
            {
                double v = 0;
                if (!free && (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out v) || v < 0 && p.Type == 'D')) throw Refused($"frame {frame}'s {kind.ToLowerInvariant()} design overwrite {field} {text}");
                // The number SAP2000 shows for its own is no value of the user's.
                if (SapDesign.ShowsOwnNumber(kind, code, item.Name) && v == Math.Abs(BinaryPrimitives.ReadDoubleLittleEndian(fresh[p.Block].AsSpan(p.At)))) v = 0;
                BinaryPrimitives.WriteDoubleLittleEndian(b, p.Type == 'U' ? v : v > 0 ? -v : Math.Abs(BinaryPrimitives.ReadDoubleLittleEndian(fresh[p.Block].AsSpan(p.At))));
            }
            else if (p.Type == 'B')
            {
                // A bar: minus its place in the model's list of rebar sizes; left to the program, what the record starts with.
                var bar = free ? 0 : List("RebarSizes").FindIndex(s => string.Equals(s.Field("Name")?.Text, text, StringComparison.OrdinalIgnoreCase)) + 1;
                if (!free && bar == 0) throw new InvalidDataException($"The model has no rebar size {text}.");
                BinaryPrimitives.WriteInt32LittleEndian(b, free ? BinaryPrimitives.ReadInt32LittleEndian(fresh[p.Block].AsSpan(p.At)) : -bar);
            }
            else
            {
                var words = SapDesign.Words(kind, 'O', code, item.Name);
                var n = free ? p.Type == 'S' ? (int)f[FSection].Number : BinaryPrimitives.ReadInt32LittleEndian(fresh[p.Block].AsSpan(p.At))
                    : p.Type == 'S' ? -(List("FrameSections").FindIndex(s => s.Field("Name")?.Text == text) + 1) : -(Array.FindIndex(words, w => w.Equals(text, StringComparison.OrdinalIgnoreCase)) + 1);
                if (n == 0 || p.Type == 'W' && text.Length == 0 && !free) throw p.Type == 'S' ? new InvalidDataException($"The model has no frame section {text}.") : Refused($"frame {frame}'s {kind.ToLowerInvariant()} design overwrite {field} {text}: {code} has {string.Join(", ", words.Where(w => w.Length > 0))}");
                BinaryPrimitives.WriteInt32LittleEndian(b, n);
            }
            changes.Add((p, b));
            // SAP2000 keeps IRC 112's minor curvature factor at two places and reads the second (DS81, 2026-12-24).
            if (kind == "Concrete" && item.Name == "KcMinor" && p.At == 718) changes.Add((p with { At = 710 }, b));
        }
        var record = holder?.Items?.Find(o => OverwriteBlocks(o) is { } x ? x.Frame == place : OlderOverwrite(kind, o) && o.Items![0].Number == place);
        if (record is null)
        {
            // Field 52 is the frame's design (1 steel, 2 concrete, 7 aluminum, 8 cold formed, 9 none), 53 its place in that design's list.
            if (f[FMesh].Number > 0 && f[FOverwrite].Number != shape.Procedure) throw Refused($"frame {frame}'s {kind.ToLowerInvariant()} design overwrites: the frame has overwrites of another design");
            if (holder is null)
            {
                // The list sits, present or not, after the design's preferences (Model-B has the steel one, P01 has none).
                var present = PlacesAfter(own.Record).FirstOrDefault() ?? throw NoTemplate($"the {kind.ToLowerInvariant()} design overwrites");
                present.Items = [holder = new Value { Kind = steel ? Kind.ListNoFlag : Kind.List, Name = own.Overwrites, Items = [] }];
                // SAP2000 has opened 30 files with a first concrete overwrite, 7 with aluminum and cold formed ones (2026-12-24) and 28 with steel ones (2026-12-31).
            }
            holder.Items ??= [];
            record = AddOverwrite(kind, holder, frames, place, fresh);
            EveryFrameOfTheDesign(kind, holder, frames, fresh);
            Count(holder);
            if (steel) MarkSteelOverwrites(root);
        }
        if (OverwriteBlocks(record) is null && OlderOverwrite(kind, record))
        {
            // An older version's record keeps its own shape; a value its version has no place for can't be kept in its file.
            foreach (var (p, bytes) in changes)
                if (!SdbOlderDesign.Write(kind, record, p.Block, p.At, bytes) && !bytes.AsSpan().SequenceEqual(fresh[p.Block].AsSpan(p.At, bytes.Length)))
                    throw Refused($"frame {frame}'s {kind.ToLowerInvariant()} design overwrite {items.FirstOrDefault(i => SapDesign.PlaceOf(kind, 'O', code, i.Name) is { } q && q.Block == p.Block && q.At == p.At)?.Name}: the SAP2000 version of this file has no such value");
            return;
        }
        var blocks = OverwriteBlocks(record) ?? throw NoTemplate($"a {kind.ToLowerInvariant()} design overwrite of the shape SAP2000 26.3 saved");
        foreach (var group in changes.GroupBy(c => c.At.Block))
        {
            var b = (byte[])blocks.Blocks[group.Key].Clone();
            foreach (var (p, bytes) in group) bytes.CopyTo(b, p.At);
            var raw = record.Items![blocks.At[group.Key]];
            var kept = BlockOf(kind, group.Key, b);
            // The lists that were empty stay so.
            raw.Bytes = steel && raw.Bytes!.Length == EmptyLists ? [.. kept[..BeforeLists], .. kept[^(EmptyLists - BeforeLists)..]] : kept;
        }
        var unseen = set.Where(s => !SapDesign.Shown(kind, 'O', code, s.Key, s.Value) && !s.Value.StartsWith("Prog", StringComparison.OrdinalIgnoreCase)).Select(s => s.Key).ToList();
        if (unseen.Count > 0) NotProven($"{kind.ToLowerInvariant()} design overwrite {string.Join(", ", unseen)}");
    }
    /// <summary>Gives a frame these braces in place of those it has; a steel frame with no design overwrites gets its record first. A frame of another design has
    /// its braces in the model's list only, as SAP2000 saves a concrete one (U01 of 2026-12-31).</summary>
    internal void SetBracing(string frame, IReadOnlyList<SapBracing.Brace> braces)
    {
        Unlocked();
        var place = List("Frames").FindIndex(x => x.Items![0].Text == frame) + 1;
        var its = List("Frames")[place - 1].Items!;
        if ((its[FOverwrite].Number == 2 ? DesignOf(its[FSection].Number) : its[FOverwrite].Number) == 1) SetFrameOverwrites("Steel", frame, new Dictionary<string, string>());
        if (Nested(root, "SteelOverwrites")?.Items?.Exists(o => OverwriteBlocks(o) is { } x && x.Frame == place || OlderOverwrite("Steel", o) && o.Items![0].Number == place) == true)
            SapBracing.Set(Nested(root, "SteelOverwrites")!.Items!.First(o => OverwriteBlocks(o) is { } x ? x.Frame == place : o.Items![0].Number == place), braces);
        // SAP2000 keeps the same braces a second time, in one list for the model (K1, 2026-12-30).
        var list = root.Field("BR")?.Field("LateralBraces") ?? throw NoTemplate("the model's list of lateral braces");
        list.Items ??= [];
        var at = list.Items.FindIndex(b => b.Field("Frame")!.Number == place);
        if (at >= 0) list.Items.RemoveAt(at);
        if (braces.Count > 0) list.Items.Insert(at >= 0 ? at : list.Items.Count, SapBracing.OfModel(Blank("TYFLateralBrace", 1), place, braces));
        if (list.Items.Count > 0) Count(list); else (list.Items, list.Rows, list.Columns) = (null, 0, 0);
    }
}
