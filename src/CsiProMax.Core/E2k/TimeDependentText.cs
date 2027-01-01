using CsiProMax.Model;
using CsiProMax.ProgramFiles;
using static CsiProMax.E2k.E2kText;

namespace CsiProMax.E2k;

/// <summary>A concrete's Time Dependent Properties as lines of ETABS's text file, written and read. The words and their order are those of ETABS 23.2's own
/// .e2k of concretes of each code (TD1 and TD2, 2027-01-01). A value with no word there is named as left out, never guessed.</summary>
static class TimeDependentText
{
    /// <summary>A word, its field, whether it is quoted, and whether ETABS leaves it out at its starting value.</summary>
    sealed record Word(string Text, string Key, bool Quoted = false, bool OnlyChanged = false);

    static readonly Word Humidity = new("RELHUMIDITY", "RelHumid"), Start = new("SHRINKSTARTAGE", "ShrinkStart"), Cement = new("CEMENTTYPE", "CementType", true), Grade = new("LTWTCONCGRADE", "LtwtGrade", true),
        Creep = new("BASICCREEPCOEFF", "CreepCoeff"), Dry = new("BASICDRYINGSHRINKAGESTRAIN", "DryShrink");
    static readonly Word[] Australian = [new("COMPRESSIVESTRENGTHFACTORA", "CompFactA"), new("COMPRESSIVESTRENGTHFACTORB", "CompFactB"), Creep, new("ENVIRONMENT", "Environment", true), Dry];

    static readonly Dictionary<string, Word[]> Codes = new()
    {
        ["ACI 209R-92"] = [Humidity with { OnlyChanged = true }, Start with { OnlyChanged = true }, new("ACI209R92A", "A"), new("ACI209R92BETA", "Beta"), new("CURINGTYPE", "CuringType", true, true), new("SLUMP", "Slump"), new("FINEAGGREGATE", "FineAgg", false, true), new("AIRCONTENT", "AirContent", false, true), new("CEMENTCONTENT", "CementCont", false, true)],
        ["CEB-FIP 90"] = [new("CEMENTTYPECOEFF", "CementCoeff"), Humidity, new("SHRINKAGECOEFF", "BetaSC"), Start],
        ["CEB-FIP 2010"] = [Humidity with { OnlyChanged = true }, Start with { OnlyChanged = true }, Cement, Grade with { OnlyChanged = true }, new("LTWTDENSITY", "LtwtDensity")],
        ["Eurocode 2-2004"] = [Humidity, Start, Cement, Grade, new("LTWTDENSITYKGOVERM3", "LtwtDensity", false, true)],
        ["AS 3600-2009"] = Australian,
        ["AS 3600-2018"] = Australian,
        ["GL2000"] = [Humidity, Start, Cement, new("STRENGTHDEVELPARAM", "StrDevParam"), new("CORRECTIONTERM", "Correction")],
        ["NZS 3101-2006"] = [new("DELTAF", "DeltaF"), Cement, Humidity, Creep, new("AGGREGATETYPEFACTOR", "AggTypeFact"), Dry],
    };

    static readonly (string Flag, string FlagWord, string Factor, string FactorWord)[] Items =
        [("TimeE", "TIMEDEPENDENTE", "EFact", "MODULUSFACTOR"), ("TimeCreep", "TIMEDEPENDENTCREEP", "CreepFact", "CREEPFACTOR"), ("TimeShrink", "TIMEDEPENDENTSHRINKAGE", "ShrinkFact", "SHRINKAGEFACTOR")];

    /// <summary>The user curves: the table, the point's two words and fields, and the words of the scaling's a, b and ho on the first point's line.</summary>
    static readonly (string Table, (string Text, string Key)[] Point, string? Scale)[] Curves =
    [
        ("Time Dependence - User Stiffness", [("CONCRETESTIFFNESSAGE", "Age"), ("CONCRETESTIFFNESSMULTIPLIER", "Multiplier")], null),
        ("Time Dependence - User Creep", [("CONCRETECREEPAGEATLOADING", "AgeAtLoad"), ("CONCRETECREEPDAYS", "Days"), ("CONCRETECREEPCOEFF", "CreepCoeff")], "CONCRETECREEP"),
        ("Time Dependence - User Shrinkage", [("CONCRETESHRINKAGEAGE", "Age"), ("CONCRETESHRINKAGESTRAIN", "ShrinkStrn")], "CONCRETESHRINKAGE"),
    ];

    /// <summary>The tables write Eurocode 2's grades "LC 20/22", the text file "LC20/22".</summary>
    static string GradeText(string code, string word) => code == "Eurocode 2-2004" ? word.Replace("LC ", "LC", StringComparison.Ordinal) : word;

    static string? StartOf(string code, string key) => EdbEdits.MaterialPlaces.FirstOrDefault(p => p.Table == "Time Dependence - " + code && p.Key == key) is { Start: { } v } p ? EdbEdits.MaterialTextOf(p, v) : null;

    /// <summary>A material's lines with its time dependent values, where the Engine has them as form values; the lines as they are where it has none.</summary>
    public static List<List<string>> Lines(StructuralModel model, Material m, List<string> leftOut)
    {
        if (!m.IsConcrete || m.Tables?.GetValueOrDefault("Concrete Data") is not [var row]) return m.Lines;
        var start = m.Lines.ToList();
        // A lightweight concrete of an .EDB: its words stand on f'c's line (TD-CEB). They were not written until now, so the text made it a normal one.
        var light = row.GetValueOrDefault("LtWtConc") == "Yes" || row.GetValueOrDefault("LtWtConc") is null && m.Lines.Any(l => l.Contains("LIGHTWEIGHT"));
        if (light && !m.Lines.Any(l => l.Contains("LIGHTWEIGHT")) && start.FindIndex(l => l.Count > 1 && l[0] == "FC") is >= 0 and var fc)
            start[fc] = [.. start[fc], "LIGHTWEIGHT", Quote("Yes"), .. row.GetValueOrDefault("LtWtFact") is { Length: > 0 } less ? new[] { "FCSFACTOR", less } : []];
        if (!Items.Any(i => row.GetValueOrDefault(i.Flag) == "Yes") || m.Lines.Any(l => l.Contains("TIMEDEPENDENTE") || l.Contains("TIMEDEPENDENTCREEP") || l.Contains("TIMEDEPENDENTSHRINKAGE"))) return start;
        var code = row.GetValueOrDefault("TimeType") is { Length: > 0 } t ? t : "CEB-FIP 90";
        if (EdbEdits.TimeCodeWord(code) is not { } codeWord) return start;
        var line = new List<string>();
        foreach (var (flag, flagWord, factor, factorWord) in Items)
        {
            if (row.GetValueOrDefault(flag) != "Yes") continue;
            line.AddRange([flagWord, Quote("Yes"), factorWord, row.GetValueOrDefault(factor) is { Length: > 0 } f ? f : "1"]);
            if (flag == "TimeCreep" && row.GetValueOrDefault("CreepType") == "Dirichlet Series") line.AddRange(["CREEPTYPE", Quote("Dirichlet"), "NUMBERCREEPTERMS", row.GetValueOrDefault("CreepTerms") is { Length: > 0 } n ? n : "10"]);
        }
        line.AddRange(["TIMEDEPCONCCODE", Quote(codeWord)]);
        var own = m.Tables.GetValueOrDefault("Time Dependence - " + code) is [var o] ? o : [];
        var written = new HashSet<string>();
        foreach (var w in Codes.GetValueOrDefault(code) ?? [])
        {
            written.Add(w.Key);
            if (own.GetValueOrDefault(w.Key) is not { Length: > 0 } v && (v = w.Key == "Slump" ? Number(model.FromMetres(0.06858)) : StartOf(code, w.Key)) is null || w.OnlyChanged && v == StartOf(code, w.Key)) continue;
            if (w.Key.StartsWith("Ltwt", StringComparison.Ordinal) && !light) continue;
            if (code == "ACI 209R-92" && w.Key is not ("A" or "Beta") && row.GetValueOrDefault("TimeCreep") != "Yes" && row.GetValueOrDefault("TimeShrink") != "Yes") continue;
            if (w.Key is "StrDevParam" or "Correction" && own.GetValueOrDefault("CementType") != "User Defined") continue;
            line.AddRange([w.Text, w.Quoted ? Quote(GradeText(code, v)) : v]);
        }
        foreach (var (key, v) in own)
            if (!written.Contains(key) && v.Length > 0 && v != StartOf(code, key)) leftOut.Add($"{key} {v} of material {m.Name}'s time dependence ({code})");
        var lines = start.Where(l => l.Count == 0 || l[0] != "TIMEDEPCONCCODE").ToList();
        lines.Insert(lines.FindIndex(l => l.Count > 0 && l[0] == "HYSTYPE") is >= 0 and var at ? at : lines.Count, line);
        if (code != "User") return lines;
        foreach (var (table, point, scale) in Curves)
            foreach (var (r, i) in (m.Tables.GetValueOrDefault(table) ?? []).Select((r, i) => (r, i)))
            {
                var words = point.Where(p => r.ContainsKey(p.Key)).SelectMany(p => new[] { p.Text, r[p.Key] }).ToList();
                if (i == 0 && scale is not null) words.AddRange(new[] { ("A", "A"), ("B", "B"), ("HO", "Ho") }.Where(s => r.ContainsKey(s.Item2)).SelectMany(s => new[] { scale + s.Item1, r[s.Item2] }));
                if (words.Count > 0) lines.Add(words);
            }
        return lines;
    }

    /// <summary>The form values of a text file's own lines, so its form opens with them. The lines stay as they are.</summary>
    public static void Take(Material m)
    {
        foreach (var l in m.Lines.Where(l => l.Count > 1))
        {
            string? Of(string word) => l.IndexOf(word) is >= 0 and var i && i + 1 < l.Count ? l[i + 1].Trim('"') : null;
            if (m.IsConcrete && Of("LIGHTWEIGHT") == "Yes")
            {
                var row = Row(m, "Concrete Data");
                row["LtWtConc"] = "Yes";
                if (Of("FCSFACTOR") is { } less) row["LtWtFact"] = less;
            }
            if (l[0].StartsWith("TIMEDEPENDENT", StringComparison.Ordinal) && Of("TIMEDEPCONCCODE") is { } word && EdbEdits.TimeCodeName(word) is { } code)
            {
                var row = Row(m, "Concrete Data");
                row["TimeType"] = code;
                foreach (var (flag, flagWord, factor, factorWord) in Items)
                    if (Of(flagWord) == "Yes") { row[flag] = "Yes"; row[factor] = Of(factorWord) ?? "1"; }
                if (Of("CREEPTYPE") == "Dirichlet") { row["CreepType"] = "Dirichlet Series"; row["CreepTerms"] = Of("NUMBERCREEPTERMS") ?? "10"; }
                foreach (var w in Codes.GetValueOrDefault(code) ?? [])
                    if (Of(w.Text) is { } v) Row(m, "Time Dependence - " + code)[w.Key] = w.Key == "LtwtGrade" && code == "Eurocode 2-2004" ? v.Replace("LC", "LC ", StringComparison.Ordinal) : v;
            }
            else if (Array.Find(Curves, c => c.Point[0].Text == l[0]) is { Table: { } table } curve)
            {
                var all = m.Tables ??= new(StringComparer.OrdinalIgnoreCase);
                if (all.GetValueOrDefault(table) is not { } rows) all[table] = rows = [];
                var r = new Dictionary<string, string>();
                if (curve.Scale is not null)
                    foreach (var (s, k) in new[] { ("A", "A"), ("B", "B"), ("HO", "Ho") })
                    {
                        // The scaling stands on the first point's line only, and is every point's.
                        var v = Of(curve.Scale + s) ?? rows.FirstOrDefault()?.GetValueOrDefault(k);
                        if (v is not null) r[k] = v;
                    }
                foreach (var p in curve.Point) if (Of(p.Text) is { } v) r[p.Key] = v;
                rows.Add(r);
            }
        }
    }

    static Dictionary<string, string> Row(Material m, string table)
    {
        var all = m.Tables ??= new(StringComparer.OrdinalIgnoreCase);
        if (all.GetValueOrDefault(table) is not [var row]) all[table] = [row = []];
        return row;
    }
}
