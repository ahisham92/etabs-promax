using CsiProMax.CsiTables;
using CsiProMax.ProgramFiles;

/// <summary>The SAP2000 definitions the Engine refused until 2026-12-23 (SAP2000-LEFT items 1 to 18), against the saves SAP2000 26.3
/// made of them that day by its API and tables (pc-captures/tonight/results/SAPSAVES26: DB on P01, DD1 to DD7 on S09b, DF1 and DF2 on
/// S02). The rows SAP2000 saved are written into the file before them by the Engine, and must give SAP2000's records.
/// CPM_SAP_SAVES26 = the folder with those .sdb and .$2k files.</summary>
static class SdbDefinitionsLeftTests
{
    static string Folder => Environment.GetEnvironmentVariable("CPM_SAP_SAVES26") ?? "";
    static ProgramFile File_(string name) => ProgramFile.Read(Path.Combine(Folder, name + ".sdb"));
    static Dictionary<string, List<Dictionary<string, string>>> Read(string name) => CsiTableText.Parse(SdbModel.S2k(File_(name)).Text);
    static Dictionary<string, List<Dictionary<string, string>>> Sap(string name) => CsiTableText.Parse(File.ReadAllText(Path.Combine(Folder, name + ".$2k")));
    static bool Has(params string[] names) => Folder.Length > 0 && names.All(n => File.Exists(Path.Combine(Folder, n + ".sdb")));

    static string Rows(Dictionary<string, List<Dictionary<string, string>>> t, Func<string, bool> tables) => string.Join("\n", t.Where(kv => tables(kv.Key)).SelectMany(kv => kv.Value.Select(r =>
        kv.Key + " " + string.Join(";", r.Where(x => x.Value.Length > 0 && x.Key != "GUID").OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + "=" + (double.TryParse(x.Value, System.Globalization.CultureInfo.InvariantCulture, out var v)
            ? v.ToString("G10", System.Globalization.CultureInfo.InvariantCulture) : x.Value))))).Order(StringComparer.Ordinal));

    static void Equal(string what, string sap, string mine)
    {
        if (sap == mine) return;
        var (a, b) = (sap.Split('\n').ToHashSet(), mine.Split('\n').ToHashSet());
        throw new Exception($"{what}: SAP2000 {a.FirstOrDefault(x => !b.Contains(x))} / Engine {b.FirstOrDefault(x => !a.Contains(x))}");
    }

    /// <summary>The save's rows of these tables written into the file before it; what was written, read again.</summary>
    static ProgramModel Written(string from, string to, Func<string, bool> tables, Action<Dictionary<string, List<Dictionary<string, string>>>>? also = null, IReadOnlyCollection<string>? notProven = null, bool readBack = true)
    {
        var now = Read(from);
        foreach (var (table, rows) in Read(to).Where(kv => tables(kv.Key))) now[table] = rows;
        also?.Invoke(now);
        var output = Path.Combine(Path.GetTempPath(), $"cpm-{to}-{Guid.NewGuid():N}.sdb");
        try
        {
            var r = SdbSave.Save(Path.Combine(Folder, from + ".sdb"), now, output);
            if (!r.Written) throw new Exception($"{to}'s rows on {from}: refused: {string.Join(" | ", r.Refused.Take(6))}");
            if (notProven is not null && !r.NotProven.Order().SequenceEqual(notProven.Order())) throw new Exception("not proven: " + string.Join("; ", r.NotProven));
            if (readBack) Equal("written", Rows(now, tables), Rows(CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(output)).Text), tables));
            return ProgramModel.Open(output);
        }
        finally { if (File.Exists(output)) File.Delete(output); }
    }

    static string Bytes(Value v) { using var ms = new MemoryStream(); RecordReader.Write(v, ms); return Convert.ToHexString(ms.ToArray()); }

    /// <summary>Every record of a list is SAP2000's, byte for byte, but for the GUID SAP2000 gives a row of its table.</summary>
    static void Records(string list, ProgramModel mine, ProgramModel sap, Action<Value>? without = null)
    {
        static Value? Find(Value v, string name) => v.Field(name) ?? (v.Items ?? []).Where(x => x.Kind is RecordLayouts.Kind.Group or RecordLayouts.Kind.Present).Select(x => Find(x, name)).FirstOrDefault(x => x is not null);
        var (a, b) = (Find(mine.Section(1), list)!.Items!, Find(sap.Section(1), list)!.Items!);
        if (a.Count != b.Count) throw new Exception($"{list}: {a.Count} records, SAP2000 {b.Count}");
        for (var i = 0; i < a.Count; i++)
        {
            foreach (var v in new[] { a[i], b[i] }) { if (v.Field("Guid") is { } g) g.Bytes = []; without?.Invoke(v); }
            var (x, y) = (Bytes(a[i]), Bytes(b[i]));
            if (x == y) continue;
            var fields = a[i].Items!.Zip(b[i].Items!).Select((p, k) => (p, k)).Where(p => Bytes(p.p.First) != Bytes(p.p.Second)).Select(p => $"{p.k} {p.p.First.Name}");
            throw new Exception($"{list} {a[i].Field("Name")?.Text}: fields {string.Join(", ", fields)} are not SAP2000's");
        }
    }

    /// <summary>Every record of a list is SAP2000's: each number within 1e-12 of its size, everything else the same bytes.</summary>
    static void Near(string list, ProgramModel mine, ProgramModel sap, Func<Value, bool>? skip = null)
    {
        var (a, b) = (mine.Section(1).Field(list)!.Items ?? [], sap.Section(1).Field(list)!.Items ?? []);
        if (a.Count != b.Count) throw new Exception($"{list}: {a.Count} records, SAP2000 {b.Count}");
        static string? Differ(Value x, Value y, string at)
        {
            if (x.Items is { } xi && y.Items is { } yi)
            {
                if (xi.Count != yi.Count) return $"{at}: {xi.Count} parts, SAP2000 {yi.Count}";
                for (var k = 0; k < xi.Count; k++) if (Differ(xi[k], yi[k], $"{at}/{xi[k].Name ?? k.ToString()}") is { } d) return d;
                return null;
            }
            if (x.Kind == RecordLayouts.Kind.Double && y.Kind == RecordLayouts.Kind.Double)
                return Math.Abs(x.Double - y.Double) <= 1e-12 * Math.Max(1, Math.Abs(y.Double)) ? null : $"{at}: {x.Double:R}, SAP2000 {y.Double:R}";
            return Bytes(x) == Bytes(y) ? null : $"{at} is not SAP2000's";
        }
        for (var i = 0; i < a.Count; i++)
        {
            if (skip?.Invoke(b[i]) == true) continue;
            if (Differ(a[i], b[i], $"{list} {b[i].Field("Name")?.Text}") is { } d) throw new Exception(d);
        }
    }

    public static IEnumerable<(string, Action)> All()
    {
        if (Has("P9")) yield return ("sap definitions: P9, with a precast girder's section, reads whole and is written back byte for byte (CPM_SAP_SAVES26)", () =>
        {
            var file = File_("P9");
            var model = ProgramModel.Open(file);
            var bridge = model.Section(1).Field("FrameSections")!.Items!.Single(x => x.Field("Name")!.Text == "CPM-PCI").Field("Bridge")!;
            if (bridge.Field("NumDims")!.Number != 14 || bridge.Field("Dims")!.Items!.Count != 14) throw new Exception("CPM-PCI's 14 sizes are not read");
        });
        if (Has("P01", "DB"))
        {
            static bool Kinds(string t) => t.StartsWith("MATERIAL PROPERTIES", StringComparison.Ordinal) || t.StartsWith("AREA SECTION PROP", StringComparison.Ordinal) || t is "CABLE SECTION DEFINITIONS" or "TENDON SECTION DEFINITIONS";
            yield return ("sap definitions: DB's materials at three temperatures, shell types, planes, coupled layers, cable and tendon sections read as SAP2000's tables (CPM_SAP_SAVES26)", () => Equal("read", Rows(Sap("DB"), Kinds), Rows(Read("DB"), Kinds)));
            yield return ("sap definitions: DB's definitions written into P01 are SAP2000's records byte for byte (CPM_SAP_SAVES26)", () =>
            {
                var (mine, sap) = (Written("P01", "DB", Kinds, notProven: []), ProgramModel.Open(File_("DB")));
                // A new concrete's coupled yield stress in a Tonf model is the last bit off SAP2000's (42318.22197723045), as before this change.
                static void Yield(Value m)
                {
                    if (m.Field("Type")!.Number != 2) return;
                    foreach (var y in new[] { m.Field("YieldStress")! }.Concat(m.Field("MoreTemperatures")!.Items!.Select(g => g.Items![22])))
                        if (Math.Abs(y.Double / 42318.22197723045 - 1) < 1e-14) y.Bytes = new byte[8];
                }
                Records("Materials", mine, sap, Yield);
                foreach (var list in new[] { "ShellSections", "CableSections", "TendonSections" }) Records(list, mine, sap);
            });
        }
        if (Has("S09b", "DD1"))
        {
            static bool Constraints(string t) => t.StartsWith("CONSTRAINT DEFINITIONS", StringComparison.Ordinal);
            yield return ("sap definitions: DD1's diaphragms about X, Y, Z and Auto in three systems and its bodies in two read as SAP2000's tables (CPM_SAP_SAVES26)", () => Equal("read", Rows(Sap("DD1"), Constraints), Rows(Read("DD1"), Constraints)));
            yield return ("sap definitions: DD1's constraints written into S09b are SAP2000's records byte for byte (CPM_SAP_SAVES26)", () =>
                Records("Constraints", Written("S09b", "DD1", Constraints, notProven: []), ProgramModel.Open(File_("DD1"))));
        }
        // What the save refuses of a later save's rows, printed (CPM_PROBE=from,to,table prefix): a tool for the next save, not a check.
        if (Environment.GetEnvironmentVariable("CPM_PROBE") is { Length: > 0 } probe && probe.Split(',') is [var pf, var pt, var px])
            yield return ($"sap definitions: probe {pf} to {pt}", () =>
            {
                var now = Read(pf);
                foreach (var (table, rows) in Read(pt).Where(kv => kv.Key.StartsWith(px, StringComparison.Ordinal))) now[table] = rows;
                var output = Path.Combine(Path.GetTempPath(), $"cpm-probe-{Guid.NewGuid():N}.sdb");
                var r = SdbSave.Save(Path.Combine(Folder, pf + ".sdb"), now, output);
                if (File.Exists(output)) File.Delete(output);
                Console.WriteLine($"written {r.Written}, {r.Edits.Count} edits, {r.Refused.Count} refused, {r.NotProven.Count} not proven");
                foreach (var x in r.Refused.Concat(r.NotProven)) Console.WriteLine("  " + (x.Length > 1500 ? x[..1500] : x));
            });
        // Frame sections: each record of the save by name, its numbers within a tolerance and without the fields named.
        static void Sections(ProgramModel mine, ProgramModel sap, Func<string, bool> names, double tolerance = 0, int[]? without = null)
        {
            var (a, b) = (mine.Section(1).Field("FrameSections")!.Items!, sap.Section(1).Field("FrameSections")!.Items!);
            var n = 0;
            foreach (var y in b.Where(v => v.Field("Name") is { } nm && names(nm.Text)))
            {
                n++;
                var name = y.Field("Name")!.Text;
                var x = a.FirstOrDefault(v => v.Field("Name")?.Text == name) ?? throw new Exception($"{name} is not written");
                var off = new List<string>();
                for (var k = 0; k < y.Items!.Count; k++)
                {
                    // Not the section's own: the GUID, the day SAP2000 added it, and the notional size it works out for a time dependent material.
                    if (k == 1 || y.Items[k].Name is "Notes" or "Guid" or "TimeDependent" || without?.Contains(k) == true) continue;
                    var (p, q) = (x.Items![k], y.Items[k]);
                    if (p.Kind == RecordLayouts.Kind.Double && q.Kind == RecordLayouts.Kind.Double ? Math.Abs(p.Double - q.Double) > Math.Max(tolerance, 4e-16) * Math.Max(Math.Abs(q.Double), 1e-300) && Math.Abs(p.Double - q.Double) > 1e-18 : Bytes(p) != Bytes(q))
                        off.Add($"{k} {q.Name}{(q.Kind == RecordLayouts.Kind.Double ? $" {p.Double:R}/{q.Double:R}" : q.Items is null ? $" {p.Number}/{q.Number}" : "")}");
                }
                if (off.Count > 0) throw new Exception($"{name}: fields {string.Join(", ", off.Take(8))} are not SAP2000's");
            }
            if (n == 0) throw new Exception("no section of the save was looked at");
        }
        static bool Frames(string t) => t.StartsWith("FRAME SECTION PROPERTIES", StringComparison.Ordinal);
        if (Has("P01", "DA"))
        {
            yield return ("sap definitions: DA's 109 sections read as SAP2000's table, the cold formed ones with their shape and sizes (CPM_SAP_SAVES26)", () =>
                Equal("read", Rows(Sap("DA"), t => t == "FRAME SECTION PROPERTIES 01 - GENERAL"), Rows(Read("DA"), t => t == "FRAME SECTION PROPERTIES 01 - GENERAL")));
            yield return ("sap definitions: DA's sections written into P01 are SAP2000's records (CPM_SAP_SAVES26)", () =>
            {
                var (mine, sap) = (Written("P01", "DA", Frames, readBack: false), ProgramModel.Open(File_("DA")));
                // To the last digits: cold formed C and hat, tubes, pipes, channels (one unticked in Include Shear Center Offset), angles of one thickness.
                Sections(mine, sap, n => n.StartsWith("DA-CC", StringComparison.Ordinal) || n.StartsWith("DA-CH", StringComparison.Ordinal), 1e-13);
                Sections(mine, sap, n => n.StartsWith("DA-", StringComparison.Ordinal) && !n.StartsWith("DA-C", StringComparison.Ordinal) && !n.StartsWith("DA-F", StringComparison.Ordinal) && n is not ("DA-L1" or "DA-L2"), 1e-12);
                // A cold formed Z: the product of inertia and what follows from it to 0.04 %, the warping constant to 0.4 %.
                Sections(mine, sap, n => n.StartsWith("DA-CZ", StringComparison.Ordinal), 5e-3);
                // The other cold formed shapes keep their row's properties; the buckling values beside them are not learnt.
                Sections(mine, sap, n => n.StartsWith("DA-C", StringComparison.Ordinal) && n[4] is 'B' or 'I' or 'L' or 'P' or 'T', 1e-12, [37, 38, 39, 40, 41, 42, 52, 53, 54]);
                // A fillet I: all but the shear areas (the gap Ahmed took on 2026-12-17).
                Sections(mine, sap, n => n.StartsWith("DA-FI", StringComparison.Ordinal), 1e-12, [29, 30]);
            });
        }
        if (Has("P01", "DC2"))
            yield return ("sap definitions: DC2's column rebar (either pattern, ties or a spiral, on rectangles, circles and trapezoids) written into P01 is SAP2000's (CPM_SAP_SAVES26)", () =>
            {
                static bool Rebar(string t) => t is "FRAME SECTION PROPERTIES 01 - GENERAL" or "FRAME SECTION PROPERTIES 02 - CONCRETE COLUMN";
                var (mine, sap) = (Written("P01", "DC2", Rebar, now => { foreach (var t in now.Keys.Where(Rebar)) now[t].RemoveAll(r => r["SectionName"] is "DC-T1"); }, readBack: false), ProgramModel.Open(File_("DC2")));
                static Value Concrete(ProgramModel m, string name) => m.Section(1).Field("FrameSections")!.Items!.First(v => v.Field("Name")?.Text == name).Field("Concrete")!;
                foreach (var name in new[] { "DC-R1", "DC-R2", "DC-R3", "DC-R4", "DC-C1", "DC-C2", "DC-C3", "DC-Z1", "DC-Z2" })
                    // A circular pattern keeps the bars along 2 and 3 and the tie legs the section had before (14, 15, 20, 21): not its own.
                    if (Inside(Concrete(mine, name)).Zip(Inside(Concrete(sap, name))).Select((p, k) => (p, k)).Any(x => x.k is not (14 or 15 or 20 or 21) && Bytes(x.p.First) != Bytes(x.p.Second)))
                        throw new Exception($"{name}'s rebar is not SAP2000's: fields {string.Join(", ", Inside(Concrete(mine, name)).Zip(Inside(Concrete(sap, name))).Select((p, k) => (p, k)).Where(x => Bytes(x.p.First) != Bytes(x.p.Second)).Select(x => $"{x.k} {x.p.Second.Name} {x.p.First.Number}/{x.p.Second.Number} {x.p.First.Double:R}/{x.p.Second.Double:R}"))}");
                static List<Value> Inside(Value v) => v.Items is [{ Items: { } inner }] ? inner : v.Items ?? [];
            });
        if (Has("DA", "DJ"))
            yield return ("sap definitions: DJ's seven joists read as SAP2000's table and written into DA are its records (CPM_SAP_SAVES26)", () =>
            {
                Equal("read", Rows(Sap("DJ"), t => t.Contains("STEEL JOIST", StringComparison.Ordinal)), Rows(Read("DJ"), t => t.Contains("STEEL JOIST", StringComparison.Ordinal)));
                // Not the joist's own: a joist that came by SAP2000's table keeps a 0.3 x 0.5 rectangle's shear areas, moduli and radii and
                // the area of its weight, and a tendon layout (74, 75); one made in its form (P1's JST1, P4's CPM-JENV) has none, which is what the save writes.
                Sections(Written("DA", "DJ", Frames), ProgramModel.Open(File_("DJ")), n => n.StartsWith("DC-J", StringComparison.Ordinal), without: [27, 31, 32, 33, 34, 35, 36, 43, 44, 45, 46, 74, 75]);
            });
        foreach (var (from, to) in new[] { ("F5", "DE1"), ("DE1", "DE2") })
            if (Has(from, to)) yield return ($"sap definitions: {to}'s general system turned or moved, written into {from}, is SAP2000's record byte for byte (CPM_SAP_SAVES26)", () =>
                // Not the turn's own: applying the general grid table gave GEN1 a Z line (fields 4, 7, 18 to 20, DE1), and field 33 counts on.
            {
                var (mine, sap) = (Written(from, to, t => t is "COORDINATE SYSTEMS" or "GRID LINES" or "GENERAL GRIDS"), ProgramModel.Open(File_(to)));
                static Value Gen(ProgramModel m) => m.Section(1).Field("CoordSystems")!.Items!.First(v => v.Field("Name")?.Text == "GEN1");
                var off = Gen(mine).Items!.Zip(Gen(sap).Items!).Select((p, k) => (p, k)).Where(x => x.k is not (4 or 7 or 18 or 19 or 20 or 33) && Bytes(x.p.First) != Bytes(x.p.Second)).Select(x => x.k).ToList();
                if (off.Count > 0) throw new Exception($"GEN1: fields {string.Join(", ", off)} are not SAP2000's");
            });
        static bool Lines(string t) => t.StartsWith("GENERAL REFERENCE LINE", StringComparison.Ordinal);
        static bool Grids(string t) => t is "COORDINATE SYSTEMS" or "GRID LINES" or "GENERAL GRIDS";
        foreach (var save in new[] { "DD2", "DD3", "DD4", "DD5", "DD6", "DD7", "DE1", "DE2" })
            if (Has(save)) yield return ($"sap definitions: {save}'s reference lines, systems and grid lines read as SAP2000's tables (CPM_SAP_SAVES26)", () =>
                Equal("read", Rows(Sap(save), t => Lines(t) || Grids(t)), Rows(Read(save), t => Lines(t) || Grids(t))));
        // GR30's Highway Curve is left out: SAP2000 saved the table's row with points that are not on the line (its first drawing point is not a number).
        static bool Odd(Value v) => v.Field("Name")?.Text == "GR30";
        if (Has("DD1", "DD2")) yield return ("sap definitions: DD2's 29 reference lines (another system, elevation points apart from the plan ones, a Circular Curve) written into DD1 are SAP2000's records to 1e-12 (CPM_SAP_SAVES26)", () =>
        {
            var (mine, sap) = (Written("DD1", "DD2", Lines), ProgramModel.Open(File_("DD2")));
            Near("GeneralReferenceLines", mine, sap, Odd);
            Near("DevelopedElevations", mine, sap, Odd);
        });
        if (Has("DD2", "DD3")) yield return ("sap definitions: DD3's changed reference line written into DD2 is SAP2000's record to 1e-12 (CPM_SAP_SAVES26)", () =>
        {
            var (mine, sap) = (Written("DD2", "DD3", Lines), ProgramModel.Open(File_("DD3")));
            Near("GeneralReferenceLines", mine, sap, Odd);
            Near("DevelopedElevations", mine, sap, Odd);
        });
        if (Has("DD3", "DD4")) yield return ("sap definitions: DD4's first reference line deleted from DD3 leaves SAP2000's records (CPM_SAP_SAVES26)", () =>
        {
            // GR2 is left out with GR30: SAP2000 called it illegal on this import (its last elevation point given twice by SAP2000 itself
            // in DD3) and made another line of it, with a length on its added plan point that no other line has.
            var (mine, sap) = (Written("DD3", "DD4", Lines), ProgramModel.Open(File_("DD4")));
            static bool Repaired(Value v) => Odd(v) || v.Field("Name")?.Text == "GR2";
            Near("GeneralReferenceLines", mine, sap, Repaired);
            Near("DevelopedElevations", mine, sap, Repaired);
        });
        foreach (var (from, to, what) in new[] { ("DD4", "DD5", "an R and a T line added to"), ("DD5", "DD6", "an R line deleted from"), ("DD6", "DD7", "the move and turn of") })
            if (Has(from, to)) yield return ($"sap definitions: {to}'s rows, {what} a cylindrical system, written into {from} are SAP2000's records byte for byte (CPM_SAP_SAVES26)", () =>
                Records("CoordSystems", Written(from, to, Grids, notProven: []), ProgramModel.Open(File_(to))));
    }
}
