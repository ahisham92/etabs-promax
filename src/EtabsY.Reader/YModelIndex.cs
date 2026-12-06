namespace EtabsY;

/// <summary>A joint of the analysis model, in the order every joint result vector uses.</summary>
public sealed class YJoint
{
    public int Index { get; init; }          // 0-based position in result vectors
    public string Name { get; init; }        // analysis joint name (ETABS point unique name, or ~n for generated joints)
    public double X { get; init; }
    public double Y { get; init; }
    public double Z { get; init; }
    public override string ToString() => Name;
}

/// <summary>A frame element of the analysis model, in the order the frame result records use.</summary>
public sealed class YFrame
{
    public int Index { get; init; }          // 0-based position in frame result records
    public string Name { get; init; }        // analysis frame name (ETABS frame unique name, or ~n for mesh pieces)
    public int I { get; init; } = -1;        // 0-based joint index of end I, -1 when unknown
    public int J { get; init; } = -1;
    public double Length { get; init; }      // from the joint coordinates (clear length offsets are not applied)
    /// <summary>0-based index into <see cref="YModelIndex.Sections"/> of the section it is analysed with, -1 when unknown.</summary>
    public int Section { get; init; } = -1;
    /// <summary>
    /// The loads along it in the analysis, null when its record held no load list the reader recognised. They include
    /// what ETABS passed to it from the floors (a deck's weight and area loads, spread to the beams it rests on).
    /// </summary>
    public List<YFrameLoad> Loads { get; init; }
    public override string ToString() => Name;
}

/// <summary>A frame section as the analysis used it: properties in the model's units, before any modifiers.</summary>
public sealed class YSection
{
    public int Index { get; init; }          // 0-based
    public string Name { get; init; }
    /// <summary>The record's kind byte: 1 for the steel shapes and 2 for the concrete ones seen so far, 5 for ETABS's ~LineConstraint.</summary>
    public int Kind { get; init; }
    public double A { get; init; }
    public double As2 { get; init; }
    public double As3 { get; init; }
    public double J { get; init; }
    public double I22 { get; init; }
    public double I33 { get; init; }
    /// <summary>The section's eight property modifiers (area, As2, As3, J, I22, I33, mass, weight), or null when not found.</summary>
    public double[] Modifiers { get; init; }
    public override string ToString() => Name;
}

/// <summary>A load along an analysis frame, in the model's units.</summary>
public sealed class YFrameLoad
{
    /// <summary>Record tag: <see cref="SelfWeight"/> (Values = the multiplier) or <see cref="Distributed"/>.</summary>
    public int Tag { get; init; }
    public const int SelfWeight = 0x1773, Distributed = 0x1777;
    /// <summary>0-based index into <see cref="YModelIndex.LoadPatterns"/>.</summary>
    public int Pattern { get; init; }
    /// <summary>
    /// The direction code. Only 23 has been seen: global Z, with downward loads negative (a deck's weight, ETABS's own
    /// self-weight record with its multiplier -1).
    /// </summary>
    public int Direction { get; init; }
    /// <summary>Force per length at <see cref="At"/>, linear in between.</summary>
    public double[] Values { get; init; }
    /// <summary>Where the values apply, as fractions of the frame's length from its I joint.</summary>
    public double[] At { get; init; }
}

/// <summary>
/// The .Y_ file: the analysis model SAPFire solved, serialised as tagged records. Lists start with
/// int32 2001, int32 1, int32 2, byte 1, int32 count, then count × (int32 tag, int32 size, size bytes).
/// Joints are tag 0x2AF9, frames 0x1B59, shells 0x1B60, load patterns 0x1F41, frame sections 0x2329.
/// </summary>
public sealed class YModelIndex
{
    public const int TagJoint = 0x2AF9, TagFrame = 0x1B59, TagShell = 0x1B60, TagPattern = 0x1F41, TagSection = 0x2329;

    public List<YJoint> Joints { get; } = new();
    public List<YFrame> Frames { get; } = new();
    public List<YSection> Sections { get; } = new();
    public int ShellCount { get; private set; }
    public List<string> LoadPatterns { get; } = new();
    public List<string> Notes { get; } = new();

    record struct Rec(int Tag, int Size, long Payload);
    record ListInfo(long Offset, List<Rec> Recs);

    static readonly byte[] ListHeader = { 0xD1, 0x07, 0, 0, 1, 0, 0, 0, 2, 0, 0, 0, 1 };

    public static YModelIndex Load(string path)
    {
        var y = new YModelIndex();
        var b = File.ReadAllBytes(path);
        var lists = FindLists(b);
        ListInfo Find(int tag) => lists.FirstOrDefault(l => l.Recs.Count > 0 && l.Recs.All(r => r.Tag == tag));

        var jl = Find(TagJoint);
        if (jl == null) y.Notes.Add("No joint list (tag 0x2AF9) found in .Y_; joint names and coordinates are unknown.");
        else
            for (int k = 0; k < jl.Recs.Count; k++) y.Joints.Add(ParseJoint(b, jl.Recs[k], k, y.Notes));

        var sl = Find(TagSection);
        if (sl != null)
            for (int k = 0; k < sl.Recs.Count; k++) y.Sections.Add(ParseSection(b, sl.Recs[k], k, y.Notes));

        var fl = Find(TagFrame);
        if (fl != null)
            for (int k = 0; k < fl.Recs.Count; k++) y.Frames.Add(ParseFrame(b, fl.Recs[k], k, y.Joints, y.Sections.Count, y.Notes));

        y.ShellCount = Find(TagShell)?.Recs.Count ?? 0;

        var pl = Find(TagPattern);
        if (pl != null)
            for (int k = 0; k < pl.Recs.Count; k++)
            {
                // int32 1, int32 1, int32 1, int32 index (1-based), string name: the index-led string, as the first
                // pattern's index (1) followed by its name's padding would otherwise read as a one-space name
                var name = FirstString(b, pl.Recs[k], k);
                y.LoadPatterns.Add(name?.Trim() ?? ""); // in order, so a load's 1-based pattern number finds its name
            }
        return y;
    }

    static List<ListInfo> FindLists(byte[] b)
    {
        var res = new List<ListInfo>();
        var span = b.AsSpan();
        int pos = 0;
        while (true)
        {
            int i = span[pos..].IndexOf(ListHeader);
            if (i < 0) break;
            i += pos;
            pos = i + 1;
            if (!Bin.Has(b, i + 13, 4)) break;
            int count = Bin.I32(b, i + 13);
            if (count < 0 || count > 50_000_000) continue;
            long p = i + 17;
            var recs = new List<Rec>(Math.Min(count, 1 << 16));
            bool ok = true;
            for (int k = 0; k < count; k++)
            {
                if (!Bin.Has(b, p, 8)) { ok = false; break; }
                int tag = Bin.I32(b, p), size = Bin.I32(b, p + 4);
                if (size < 0 || !Bin.Has(b, p + 8, size)) { ok = false; break; }
                recs.Add(new Rec(tag, size, p + 8));
                p += 8 + size;
            }
            if (!ok) continue;
            res.Add(new ListInfo(i, recs));
            if (count > 0) pos = (int)p; // records may contain nested lists; we only need the outer ones
        }
        return res;
    }

    /// <summary>The record's name: the first UTF-16 string near its start, preferring one right after its 1-based index.</summary>
    static string FirstString(byte[] b, Rec r, int index, Func<long, bool> accept = null)
    {
        long lim = r.Payload + r.Size;
        string fallback = null;
        for (long o = r.Payload; o < Math.Min(lim, r.Payload + 48); o += 4)
        {
            // a name is never blank: an int32 1 before a padded name's first space would read as the string " "
            if (!Bin.TryUtf16(b, o, lim, out var s, out var next) || string.IsNullOrWhiteSpace(s)) continue;
            if (accept != null && !accept(next)) continue;
            if (index >= 0 && o - 4 >= r.Payload && Bin.I32(b, o - 4) == index + 1) return s;
            fallback ??= s;
        }
        return fallback;
    }

    static long StringEnd(byte[] b, Rec r, int index)
    {
        long lim = r.Payload + r.Size;
        for (long o = r.Payload; o < Math.Min(lim, r.Payload + 48); o += 4)
            if (Bin.TryUtf16(b, o, lim, out var s, out var next) && !string.IsNullOrWhiteSpace(s) && o - 4 >= r.Payload && Bin.I32(b, o - 4) == index + 1)
                return next;
        for (long o = r.Payload; o < Math.Min(lim, r.Payload + 48); o += 4)
            if (Bin.TryUtf16(b, o, lim, out var s, out var next) && !string.IsNullOrWhiteSpace(s)) return next;
        return -1;
    }

    static YJoint ParseJoint(byte[] b, Rec r, int k, List<string> notes)
    {
        // payload: int32, int32, int32 index (1-based), string name, byte flag, int32 n (3), n doubles (X, Y, Z)
        string name = FirstString(b, r, k) ?? ("#" + (k + 1));
        long e = StringEnd(b, r, k);
        double x = double.NaN, y = double.NaN, z = double.NaN;
        long lim = r.Payload + r.Size;
        foreach (long skip in new long[] { 1, 0 })
        {
            long p = e + skip;
            if (e < 0 || !Bin.Has(b, p, 4) || p + 4 + 24 > lim) continue;
            if (Bin.I32(b, p) != 3) continue;
            x = Bin.F64(b, p + 4); y = Bin.F64(b, p + 12); z = Bin.F64(b, p + 20);
            break;
        }
        if (double.IsNaN(x) && notes.Count < 20) notes.Add($"Joint {name}: coordinates not found in its record.");
        return new YJoint { Index = k, Name = name, X = x, Y = y, Z = z };
    }

    static YFrame ParseFrame(byte[] b, Rec r, int k, List<YJoint> joints, int sections, List<string> notes)
    {
        // payload: int32 8, int32, int32, int32 index (1-based), string name, int32, int32, byte, int32 nJ (2), nJ × int32 joint (1-based),
        // int32 section (1-based), ..., then nested lists, one of them the frame's loads
        string name = FirstString(b, r, k) ?? ("#" + (k + 1));
        long e = StringEnd(b, r, k);
        long lim = r.Payload + r.Size;
        int ji = -1, jj = -1, sec = -1;
        long after = -1;
        bool Valid(int v) => v >= 1 && v <= joints.Count;
        if (e > 0)
        {
            // expected layout first, then a short scan for "2, I, J" in case a field was added
            long p = e + 9;
            if (Bin.Has(b, p, 12) && p + 12 <= lim && Bin.I32(b, p) == 2 && Valid(Bin.I32(b, p + 4)) && Valid(Bin.I32(b, p + 8)))
            { ji = Bin.I32(b, p + 4) - 1; jj = Bin.I32(b, p + 8) - 1; after = p + 12; }
            else
                for (long q = e; q < Math.Min(lim - 12, e + 40); q++)
                    if (Bin.I32(b, q) == 2 && Valid(Bin.I32(b, q + 4)) && Valid(Bin.I32(b, q + 8)) && Bin.I32(b, q + 4) != Bin.I32(b, q + 8))
                    { ji = Bin.I32(b, q + 4) - 1; jj = Bin.I32(b, q + 8) - 1; after = q + 12; break; }
        }
        if (after > 0 && Bin.Has(b, after, 4) && after + 4 <= lim && Bin.I32(b, after) is int s && s >= 1 && s <= sections) sec = s - 1;
        var loads = after > 0 ? ParseFrameLoads(b, after, lim) : null;
        double len = 0;
        if (ji >= 0 && jj >= 0)
        {
            var a = joints[ji]; var c = joints[jj];
            len = Math.Sqrt((a.X - c.X) * (a.X - c.X) + (a.Y - c.Y) * (a.Y - c.Y) + (a.Z - c.Z) * (a.Z - c.Z));
        }
        else if (notes.Count < 20) notes.Add($"Frame {name}: end joints not found in its record.");
        return new YFrame { Index = k, Name = name, I = ji, J = jj, Length = len, Section = sec, Loads = loads };
    }

    /// <summary>
    /// The frame's load list: a nested list (int32 count, then count × (int32 tag, int32 size, payload)) whose records
    /// are 0x1773 self weight (int32 1, int32 1, int32 pattern (1-based), int32 direction, int32, double multiplier) and
    /// 0x1777 distributed loads (int32 1, int32 1, int32 pattern, int32 direction, int32, int32 n, n doubles (force per
    /// length), int32 n, n doubles (fractions of the length)). Null when no such list is found.
    /// </summary>
    static List<YFrameLoad> ParseFrameLoads(byte[] b, long from, long lim)
    {
        static bool LoadTag(int t) => t >= 0x1770 && t <= 0x177F;
        for (long o = from; o + 12 <= lim; o++)
        {
            int n = Bin.I32(b, o);
            if (n < 1 || n > 100_000 || !LoadTag(Bin.I32(b, o + 4))) continue;
            // the whole chain must be load records that fit in the frame's record
            long p = o + 4;
            var list = new List<YFrameLoad>();
            bool ok = true;
            for (int k = 0; k < n && ok; k++)
            {
                if (p + 8 > lim) { ok = false; break; }
                int tag = Bin.I32(b, p), size = Bin.I32(b, p + 4);
                long q = p + 8;
                if (!LoadTag(tag) || size < 20 || q + size > lim) { ok = false; break; }
                int pat = Bin.I32(b, q + 8) - 1, dir = Bin.I32(b, q + 12);
                if (tag == YFrameLoad.SelfWeight && size >= 28)
                    list.Add(new YFrameLoad { Tag = tag, Pattern = pat, Direction = dir, Values = new[] { Bin.F64(b, q + 20) }, At = new[] { 0.0, 1.0 } });
                else if (tag == YFrameLoad.Distributed && size >= 28)
                {
                    int nv = Bin.I32(b, q + 20);
                    long pv = q + 24, pa = pv + 8L * Math.Max(nv, 0);
                    if (nv < 1 || nv > 1000 || pa + 4 > q + size || Bin.I32(b, pa) != nv || pa + 4 + 8L * nv > q + size) { ok = false; break; }
                    var v = new double[nv]; var at = new double[nv];
                    for (int i = 0; i < nv; i++) { v[i] = Bin.F64(b, pv + 8L * i); at[i] = Bin.F64(b, pa + 4 + 8L * i); }
                    list.Add(new YFrameLoad { Tag = tag, Pattern = pat, Direction = dir, Values = v, At = at });
                }
                else list.Add(new YFrameLoad { Tag = tag, Pattern = pat, Direction = dir, Values = Array.Empty<double>(), At = Array.Empty<double>() });
                p = q + size;
            }
            if (ok) return list;
        }
        return null;
    }

    static YSection ParseSection(byte[] b, Rec r, int k, List<string> notes)
    {
        // payload: int32 3, int32 1, int32 1, int32 1, int32 index (1-based), string name, then (from the name's end)
        // byte +5 the kind, doubles A +29, As2 +45, As3 +69, J +101, I22 +141, I33 +189, int32 8 +197 and the eight
        // modifiers from +201 (ETABS 22.7: every section of reading results 001 against its API's GetSectProps)
        string name = (FirstString(b, r, k) ?? ("#" + (k + 1))).Trim();
        long e = StringEnd(b, r, k);
        long lim = r.Payload + r.Size;
        if (e < 0 || e + 201 + 64 > lim)
        {
            if (notes.Count < 20) notes.Add($"Frame section {name}: its record is not laid out as expected; its properties are unknown.");
            return new YSection { Index = k, Name = name, Kind = -1, A = double.NaN, As2 = double.NaN, As3 = double.NaN, J = double.NaN, I22 = double.NaN, I33 = double.NaN };
        }
        double[] mods = null;
        if (Bin.I32(b, e + 197) == 8)
        {
            mods = new double[8];
            for (int i = 0; i < 8; i++) mods[i] = Bin.F64(b, e + 201 + 8 * i);
        }
        return new YSection
        {
            Index = k, Name = name, Kind = b[e + 5],
            A = Bin.F64(b, e + 29), As2 = Bin.F64(b, e + 45), As3 = Bin.F64(b, e + 69),
            J = Bin.F64(b, e + 101), I22 = Bin.F64(b, e + 141), I33 = Bin.F64(b, e + 189), Modifiers = mods,
        };
    }
}
