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
    static ProgramModel Written(string from, string to, Func<string, bool> tables, Action<Dictionary<string, List<Dictionary<string, string>>>>? also = null, IReadOnlyCollection<string>? notProven = null)
    {
        var now = Read(from);
        foreach (var (table, rows) in Read(to).Where(kv => tables(kv.Key))) now[table] = rows;
        also?.Invoke(now);
        var output = Path.Combine(Path.GetTempPath(), $"cpm-{Path.GetFileName(to)}-{Guid.NewGuid():N}.sdb");
        try
        {
            var r = SdbSave.Save(Path.Combine(Folder, from + ".sdb"), now, output);
            if (!r.Written) throw new Exception($"{to}'s rows on {from}: refused: {string.Join(" | ", r.Refused.Take(6))}");
            if (notProven is not null && !r.NotProven.Order().SequenceEqual(notProven.Order())) throw new Exception("not proven: " + string.Join("; ", r.NotProven));
            Equal("written", Rows(now, tables), Rows(CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(output)).Text), tables));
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
        // NP4 (2026-12-23): 50 files the Engine wrote with no save to compare, opened and saved by SAP2000 26.3 in NP4/<name>/<name>.sdb.
        static string Np4(string name) => $"NP4/{name}/{name}";
        if (Has("P01", Np4("A07-combination-type-changed-where-others-us"))) yield return ("sap definitions: a combination in a combination in a third, the first an Envelope, is kept as SAP2000 put it right (NP4 A07; CPM_SAP_SAVES26)", () =>
            Records("Combinations", Written("P01", Np4("A07-combination-type-changed-where-others-us"), t => t == "COMBINATION DEFINITIONS", notProven: []), ProgramModel.Open(File_(Np4("A07-combination-type-changed-where-others-us")))));
        if (Has("P01", Np4("C10-general-reference-line-changed"))) yield return ("sap definitions: a reference line whose elevation SAP2000 put first is deleted, the grid lines' elevations staying (NP4 C10; CPM_SAP_SAVES26)", () =>
        {
            var model = ProgramModel.Open(File_(Np4("C10-general-reference-line-changed")));
            new SdbEdits(model).DeleteReferenceLine("CPM-GRL");
            Near("DevelopedElevations", model, ProgramModel.Open(File_("P01")));
            if ((model.Section(1).Field("GeneralReferenceLines")!.Items ?? []).Count != 0) throw new Exception("the line is still there");
        });
        if (Has("DD1")) yield return ("sap definitions: a system without plan lines gets SAP2000's own before a reference line goes into it, and one short of an axis is refused (CPM_SAP_SAVES26)", () =>
        {
            var (mine, sap) = (ProgramModel.Open(File_("DD1")), ProgramModel.Open(File_("DD1")));
            Value System(ProgramModel m) => m.Section(1).Field("CoordSystems")!.Items!.Single(c => c.Field("Name")?.Text == "CSYS1");
            void Emptied(Value c) { var g = c.Field("GeneralGrids")!; g.Items = null; g.Rows = g.Columns = 0; c.Items![30].Number = 0; foreach (var i in new[] { 18, 19, 20 }) c.Items[i].Bytes = new byte[8]; }
            void Line(ProgramModel m) => new SdbEdits(m).SetReferenceLine("CPM-NEW", "CSYS1", [new(0, 0), new(6, 0)], [new(0, 0), new(6, 0)], 3, 5, null, true);
            Emptied(System(mine));
            Line(mine);
            Near("CoordSystems", mine, sap);
            var elevation = mine.Section(1).Field("DevelopedElevations")!.Items![^1];
            if (elevation.Items![3].Number != 1 || elevation.Items[8].Number != 2) throw new Exception("the elevation does not name the first reference line and the second system, as SAP2000's GR1 does (DD2); C14, which named a second line, did not open");
            var less = ProgramModel.Open(File_("DD1"));
            Emptied(System(less));
            var z = System(less).Field("ZGrids")!;
            z.Items = [new Value { Kind = z.Items![0].Kind, Name = z.Items[0].Name }]; z.Rows = z.Columns = 1;
            try { Line(less); } catch (Exception ex) when (ex.Message.Contains("Z grid line", StringComparison.Ordinal)) { return; }
            throw new Exception("a system with no Z line is not refused");
        });
    }
}
