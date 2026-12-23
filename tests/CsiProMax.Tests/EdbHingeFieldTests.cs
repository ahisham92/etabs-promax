using System.Globalization;
using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>
/// Hinge definitions with a value of its own in every field, against ETABS 23.2's own saves of the same rows (GP9 of
/// 2026-12-23, made for the changes the Engine still refused: Ahmed 2026-12-23, every change to what the model has).
/// The rows ETABS was given are read from the script's own data file; a hinge whose rows ETABS refused in part is left out
/// by name, with ETABS's reason.
/// </summary>
static class EdbHingeFieldTests
{
    const string Data = "/mnt/project-files/pc-captures/tonight/sapsaves26/scripts/GP9-data.txt", Saves = "/mnt/project-files/pc-captures/tonight/results/GAPS", Later = "/mnt/project-files/pc-captures/tonight/sapsaves26/results/GAPS";

    static string Save(string name) => new[] { Saves, Later }.Select(f => Path.Combine(f, name, name + ".EDB")).FirstOrDefault(File.Exists) ?? "";

    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    /// <summary>The rows of the data file by hinge: name~table~key=value;...|key=value;...</summary>
    static Dictionary<string, (string Table, List<Dictionary<string, string>> Rows)> Given() => File.ReadAllLines(Data).Select(l => l.Split('~')).Where(p => p.Length == 3)
        .GroupBy(p => p[0]).ToDictionary(g => g.Key, g => (g.First()[1], g.First()[2].Split('|').Select(r => r.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(kv => kv.Split('=', 2)).ToDictionary(kv => kv[0], kv => kv[1])).ToList()));

    /// <summary>A row value given in kN and m as the file keeps it, in N and mm.</summary>
    static string InFile(string table, string key, string value)
    {
        if (table.Contains("Parametric"))
        {
            var bend = key.Contains("Bend", StringComparison.Ordinal);
            if (key.StartsWith("FSF", StringComparison.Ordinal)) return Times(bend ? 1e6 : 1e3);
            if (key.StartsWith("MRDSF", StringComparison.Ordinal)) return Times(bend ? 1 : 1e3);
            if (key.StartsWith("MCDSF", StringComparison.Ordinal)) return Times(bend ? 1e-3 : 1e3);
            return Times(key is "PU" or "PL" or "VU" or "VL" or "SSAbsLen" ? 1e3 : 1);
        }
        if (value.Length == 0) return value;
        if (value == "{mat}") return "4000Psi"; // the material the script put there
        if (table.Contains("Interacting"))
            return Times(key switch { "MRForce" or "CurveForce" or "AxialForce" or "PSF" or "SSAbsLen" => 1e3, "M2SF" or "M3SF" => 1e6, "UserSFCur" => 1e-3, _ => 1 });
        var turns = !(table.EndsWith("Axial P") || table.Contains("Shear"));
        double by = key switch
        {
            "FDPosForSF" or "FDNegForSF" => turns ? 1e6 : 1e3,
            "FDPosDispSF" or "FDNegDispSF" => turns ? 1 : 1e3,
            "SSPosDispSF" or "SSNegDispSF" => turns ? 1e-3 : 1,
            "SSPosForSF" or "SSNegForSF" => 1e-3,
            "ForcePos" or "ForceNeg" => turns ? 1e6 : 1e3,
            "SSAbsLen" or "Coord2" or "Coord3" => 1e3,
            "Area" => 1e6,
            _ => 1,
        };
        return Times(by);

        string Times(double by) => by == 1 ? value : (double.Parse(value, CultureInfo.InvariantCulture) * by).ToString("R", CultureInfo.InvariantCulture);
    }

    /// <summary>What does not apply to a symmetric hinge, which ETABS's form does not show and its table takes from the positive side:
    /// GP9a's YF was given 1.031 and 1.047 and kept 1.031 twice.</summary>
    static bool Applies(List<Dictionary<string, string>> rows, Dictionary<string, string> row, string key) =>
        rows[0].GetValueOrDefault("IsSymmetric") != "Yes" || !(key is "IONeg" or "LSNeg" or "CPNeg" || key.Contains("Neg", StringComparison.Ordinal) && key.EndsWith("SF", StringComparison.Ordinal) || key is "Point" or "Force" or "Displ" && row["Point"].EndsWith('-'));

    /// <summary>What ETABS keeps of an interacting hinge's value it was given: the moment at B is always 1, and the ends of a
    /// surface with symmetry have no moment. The Engine refuses another value there in words, so it never writes a lost one.</summary>
    static string Kept((string Table, List<Dictionary<string, string>> Rows) given, Dictionary<string, string> row, string key, string value)
    {
        if (!given.Table.Contains("Interacting")) return value;
        if (key == "Moment" && row.GetValueOrDefault("MRPoint") == "B") return "1";
        if (key is "M2OvSFFirst" or "M2OvSFLast" or "M3OvSFFirst" or "M3OvSFLast") return "0";
        var end = row.GetValueOrDefault("Point") is { } p && (p == "1" || p == given.Rows[0].GetValueOrDefault("NumPoints"));
        return end && key is "POverSF" or "M2OverSF" or "M3OverSF" && end ? "" : value;
    }

    static StructuralModel Model(string name, (string Table, List<Dictionary<string, string>> Rows) given) => new()
    {
        DefinitionTables = new(StringComparer.OrdinalIgnoreCase)
        {
            [given.Table] = given.Rows.Select(r => r.Where(kv => Applies(given.Rows, r, kv.Key)).ToDictionary(kv => kv.Key, kv => InFile(given.Table, kv.Key, Kept(given, r, kv.Key, kv.Value)))).Select(r => { r["Name"] = name; return r; }).ToList(),
        },
    };

    static void Leaves(Value v, string at, Dictionary<string, Value> into)
    {
        if (v.Items is { } items) for (var i = 0; i < items.Count; i++) Leaves(items[i], at + "." + (items[i].Name is { Length: > 0 } n ? n : i.ToString(CultureInfo.InvariantCulture)) + "[" + i.ToString(CultureInfo.InvariantCulture) + "]", into);
        else if (v.Name is not ("Guid" or "Name")) into[at] = v;
    }

    /// <summary>The first differences of two hinge records, their name and GUID aside.</summary>
    static List<string> Differences(Value ours, Value theirs)
    {
        Dictionary<string, Value> a = [], b = [];
        Leaves(ours, "", a); Leaves(theirs, "", b);
        static string Say(Value? v) => v is null ? "nothing" : v.Kind == Kind.Double ? v.Double.ToString("R", CultureInfo.InvariantCulture) : v.Kind == Kind.Text ? v.Text : v.Number.ToString(CultureInfo.InvariantCulture) + Convert.ToHexString(v.Bytes);
        // 0.00012 kN-m is 120.00000000000003 in ETABS's file: the last digits of its own conversion.
        static bool Same(Value? x, Value? y) => x is not null && y is not null && (Say(x) == Say(y) || x.Kind == Kind.Double && y.Kind == Kind.Double && Math.Abs(x.Double - y.Double) <= 1e-12 * Math.Abs(y.Double));
        return a.Keys.Union(b.Keys).Where(k => !Same(a.GetValueOrDefault(k), b.GetValueOrDefault(k))).Select(k => $"{k} {Say(a.GetValueOrDefault(k))}, ETABS {Say(b.GetValueOrDefault(k))}").ToList();
    }

    static List<Value> Hinges(ProgramModel m) => m.Section(6).Items![11].Items!;

    /// <summary>Every hinge of a save written by the Engine from the rows ETABS was given, and compared record by record.</summary>
    static void Compare(string save, IReadOnlyDictionary<string, string> leftOut, Func<StructuralModel, string, Action<EdbEdits>?> step)
    {
        var given = Given();
        var theirs = Hinges(ProgramModel.ReadOnly(ProgramFile.Read(File.ReadAllBytes(Save(save)))));
        var mine = ProgramModel.Open(Path.Combine(Saves, "GP0", "GP0.EDB"));
        var edits = new EdbEdits(mine);
        List<string> wrong = [], made = [];
        foreach (var name in theirs.Select(h => h.Field("Name")!.Text).Where(n => given.ContainsKey(n) && !leftOut.ContainsKey(n)))
            try { (step(Model(name, given[name]), name) ?? throw new Exception("no rows"))(edits); made.Add(name); }
            catch (Exception e) { wrong.Add($"{name}: {e.Message}"); }
        var back = Hinges(ProgramModel.Open(ProgramFile.Read(mine.Write())));
        foreach (var name in made)
            if (Differences(back.Single(h => h.Field("Name")!.Text == name), theirs.Single(h => h.Field("Name")!.Text == name)) is { Count: > 0 } d) wrong.Add($"{name}: {string.Join("; ", d.Take(12))}" + (d.Count > 12 ? $" and {d.Count - 12} more" : ""));
        Check(wrong.Count == 0, $"{wrong.Count} of {made.Count} differ\n        " + string.Join("\n        ", wrong));
        Check(made.Count > 0, "no hinge compared");
    }

    public static IEnumerable<(string, Action)> All()
    {
        if (!File.Exists(Data) || !File.Exists(Path.Combine(Saves, "GP0", "GP0.EDB"))) yield break;
        if (File.Exists(Path.Combine(Saves, "GP9a", "GP9a.EDB")))
            yield return ("edb hinge fields: hinges of one component with a value of its own in every field are ETABS's own (GP9a)", () =>
            {
                const string factor = "ETABS skipped the row: a degrading factor above 1", word = "ETABS skipped the row: a word that is not its own";
                // With no row for the added point ETABS's table keeps the one of its own new hinge (1.125 at 3), whatever the curve; the
                // Engine keeps the half-way point of the hinge's own curve, which ETABS keeps when no point is added.
                const string point = "no row for the added points";
                Compare("GP9a", new Dictionary<string, string>
                {
                    ["P UNSYM"] = factor, ["P BCCD"] = factor, ["P DEG"] = factor, ["P CURVN"] = factor, ["P EXTRA"] = word, ["V2 EXTRA"] = word, ["T EXTRA"] = word, ["M3 EXTRA"] = word, ["T CURV"] = word, ["T CURVA"] = word,
                    ["P BC0"] = point, ["V2 BC0"] = point, ["T BC0"] = point, ["M3 BC0"] = point,
                }, (m, name) => EdbSave.HingeFromRows(m, name, out var why) is { } h ? e => e.AddUserHinge(name, h) : throw new Exception(why));
            });
        if (Save("GP9b").Length > 0)
            yield return ("edb hinge fields: parametric hinges with a value of its own in every field are ETABS's own (GP9b)", () =>
                Compare("GP9b", new Dictionary<string, string>(), (m, name) =>
                {
                    // ETABS took no energy degradation factor above 1 and kept its own 1 (its log of GP9b); the script gave some of 1.02 and more.
                    foreach (var r in m.DefinitionTables!.Values.SelectMany(x => x)) foreach (var k in r.Keys.Where(k => k.EndsWith("Energy", StringComparison.Ordinal)).ToList()) r[k] = "1";
                    return EdbSave.ParametricHingeFromRows(m, name, out var why) is { } h ? e => e.AddParametricHinge(name, h) : throw new Exception(why);
                }));
        const string skipped = "ETABS skipped the rows of the surface's points", unknown = "ETABS skipped the row: a word that is not its own";
        foreach (var (save, what, leftOut) in new[]
        {
            ("GP9c", "M2M3 and PM2", new Dictionary<string, string> { ["MM EXTRA"] = unknown, ["MM S0"] = unknown, ["PM2 S0"] = unknown, ["PM2 USURF"] = skipped, ["PM2 USURF7"] = skipped }),
            ("GP9d", "PM2M3", new Dictionary<string, string> { ["PMM S0"] = unknown, ["PMM CIRC"] = skipped, ["PMM W2"] = skipped }),
        })
            if (Save(save).Length > 0)
                yield return ($"edb hinge fields: interacting {what} hinges, each option and value of the form, are ETABS's own ({save})", () =>
                    Compare(save, leftOut, (m, name) => EdbSave.InteractingHingeFromRows(m, name, out var why) is { } h ? e => e.AddInteractingHinge(name, h) : throw new Exception(why)));
        if (Save("GP9e").Length > 0)
            yield return ("edb hinge fields: force controlled hinges, each option and value of the form, are ETABS's own (GP9e)", () =>
                Compare("GP9e", new Dictionary<string, string> { ["FI CIRC"] = skipped },
                    (m, name) => EdbSave.ForceControlledFromRows(m, name, out var why) is { } h ? e => e.AddForceControlledHinge(name, h) : throw new Exception(why)));
        if (Save("GP9f").Length > 0)
            yield return ("edb hinge fields: fiber hinges with a relative and an absolute length and with the section's own fibers are ETABS's own (GP9f)", () =>
                Compare("GP9f", new Dictionary<string, string>(),
                    (m, name) => EdbSave.FiberHingeFromRows(m, name, out var why) is { } h ? e => e.AddFiberHinge(name, h) : throw new Exception(why)));
    }
}
