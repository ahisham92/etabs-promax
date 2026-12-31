using CsiProMax.E2k;
using static CsiProMax.E2k.E2kText;

namespace CsiProMax.Model;

/// <summary>
/// ETABS 23.2's own .e2k words of the frame section shapes that went into a text as a stand-in until its own saves showed them (SHAPES, U07, NPZ8 and NPZ9 of
/// 2026-12-31): filled and encased composite columns, the concrete box, pipe, cross and precast I, the steel plate, cold formed shapes, cover plated, castellated and
/// cellular sections, a restrained brace and a joist of the user's own sizes. Read into the form's values and written from them.
/// </summary>
static class FrameShapeText
{
    // A shape's words after MATERIAL and SHAPE, in ETABS's order, and the form's field of each; a word with ? is there only when it has a value.
    static readonly Dictionary<string, (string Word, string Field)[]> Words = new(StringComparer.Ordinal)
    {
        ["Filled Steel Tube"] = [("D", "t3"), ("B", "t2"), ("TF", "tf"), ("TW", "tw"), ("R?", "CornerRad"), ("FILLMATERIAL", "FillMat")],
        ["Filled Steel Pipe"] = [("D", "t3"), ("T", "tw"), ("FILLMATERIAL", "FillMat")],
        ["Concrete Encasement Rectangle"] = [("D", "t3"), ("B", "t2"), ("ENCASEMENTMATERIAL", "EncaseMat")],
        ["Concrete Encasement Circle"] = [("D", "t3"), ("ENCASEMENTMATERIAL", "EncaseMat")],
        ["Concrete Box"] = [("D", "t3"), ("B", "t2"), ("TF", "tf"), ("TW", "tw")],
        ["Concrete Cross"] = [("D", "t3"), ("B", "t2"), ("TF", "tf"), ("TW", "tw")],
        ["Concrete Pipe"] = [("D", "t3"), ("T", "tw")],
        ["Steel Plate"] = [("D", "t3"), ("B", "t2")],
        ["Precast I"] = [("B1", "B1"), ("B2", "B2"), ("B3", "B3"), ("B4", "B4"), ("D1", "D1"), ("D2", "D2"), ("D3", "D3"), ("D4", "D4"), ("D5", "D5"), ("D6", "D6")],
        ["Cold Formed C"] = [("D", "t3"), ("B", "t2"), ("T", "tw"), ("RAD", "Radius"), ("LIP?", "LipDepth"), ("MIRROR2?", "MirrorAbt2")],
        ["Cold Formed Z"] = [("D", "t3"), ("B", "t2"), ("T", "tw"), ("RAD", "Radius"), ("LIP?", "LipDepth"), ("ANG", "AngleOfLip"), ("MIRROR2?", "MirrorAbt2")],
        ["Cold Formed Hat"] = [("D", "t3"), ("B", "t2"), ("T", "tw"), ("RAD", "Radius"), ("LIP?", "LipDepth")],
        ["Buckling Restrained Brace"] = [("D", "t3"), ("B", "t2")],
        ["BU I Cover Plate"] = [],
        ["Steel Castellated"] = [],
        ["Steel Cellular"] = [],
        ["Standard Joist Section"] = [],
        ["Custom Steel Joist"] = [],
    };

    // A joist's and a brace's own values, in blocks of their own after the concrete sections.
    static readonly (string Word, string Field)[] Joist = [("DESIGNTYPE", "DesignType"), ("DEPTH", "Depth"), ("UNITWT?", "UnitWeight"), ("ANALYSISI33", "AnalysisI33"), ("MOMCAP?", "MomentCap"), ("SHEARCAP?", "ShearCap"), ("MINSPAN?", "MinSpanLen"), ("MAXSPAN?", "MaxSpanLen")];
    // The own inelastic data of a brace, three lines after the word User (U-EY to U-TN of NPZ15, 2026-12-31): FYTENSION is said of an EPP one too, with its FU0.
    static readonly (string Word, string Field)[] BraceCurve = [("FDTYPE", "FDType"), ("ISSYMMETRIC", "Symmetric"), ("KO", "InitStiff"), ("KF", "FinalStiff"), ("FYTENSION", "TensFy"), ("FUOTENSION", "TensFu0"), ("FYCOMPRESSION?", "CompFy"), ("FUOCOMPRESSION?", "CompFu0"),
            ("DUTENSION?", "TensDu"), ("DXTENSION", "TensDx"), ("DUCOMPRESSION?", "CompDu"), ("DXCOMPRESSION?", "CompDx")],
        BraceLimits = [("TENSIONIO", "TensIO"), ("TENSIONLS", "TensLS"), ("TENSIONCP", "TensCP"), ("COMPRESSIONIO?", "CompIO"), ("COMPRESSIONLS?", "CompLS"), ("COMPRESSIONCP?", "CompCP")],
        BraceHardening = [("TENSIONHARDENINGFACTOR", "TensHF"), ("TENSIONMAXSTRAIN", "TensMaxDef"), ("TENSIONACCUMSTRAIN", "TensAccDef"), ("TENSIONSTRAINPROPORTION", "TensProDef"), ("COMPRESSIONHARDENINGFACTOR?", "CompHF"), ("COMPRESSIONMAXSTRAIN?", "CompMaxDef"),
            ("COMPRESSIONACCUMSTRAIN?", "CompAccDef"), ("COMPRESSIONSTRAINPROPORTION?", "CompProDef")];
    static readonly (string Word, string Field)[] Brace = [("BRBWEIGHT", "Weight"), ("AREAYIELDINGCORE", "AreaYC"), ("STIFFNESSELASTICSEGMENT", "StiffES"), ("LENGTHYIELDINGCORE", "LengthYC"), ("LENGTHELASTICSEGMENT", "LengthES")];

    // The lines of a section made of others, after all the sections: the first word of each, its words and their fields. The same word of a cellular one's hole twice, as ETABS writes it.
    static readonly (string Shape, string Line, (string Word, string Field)[] Words)[] Parts =
    [
        ("Concrete Encasement Rectangle", "FRAMESECTION", [("EMBEDDEDSECTION", "EmbedISect")]),
        ("Concrete Encasement Circle", "FRAMESECTION", [("EMBEDDEDSECTION", "EmbedISect")]),
        ("BU I Cover Plate", "BUILTUPISECTION", [("ISECTION", "ISection"), ("FYTOPFLANGE?", "FyTopFlange"), ("FYWEB?", "FyWeb"), ("FYBOTFLANGE?", "FyBotFlange")]), // the three yield values as ETABS 24.0.0 writes them
        ("BU I Cover Plate", "BUILTUPISECTION", [("TOPPLATEMATERIAL", "TPMaterial"), ("TOPPLATEWIDTH", "TPWidth"), ("TOPPLATETHICK", "TPThickness")]),
        ("BU I Cover Plate", "BUILTUPISECTION", [("BOTPLATEMATERIAL", "BPMaterial"), ("BOTPLATEWIDTH", "BPWidth"), ("BOTPLATETHICK", "BPThickness")]),
        ("Steel Castellated", "CASTELLATEDSECTION", [("TOPROOTSECTION", "TopRootISection"), ("BOTTOMROOTSECTION", "BottomRootISection"), ("HOLESPACING", "HoleSpacing"), ("HOLEWIDTH", "HoleWidth"), ("HOLEHEIGHT", "HoleHeight")]),
        ("Steel Cellular", "CELLULARSECTION", [("TOPROOTSECTION", "TopRootISection"), ("BOTTOMROOTSECTION", "BottomRootISection"), ("HOLESPACING", "HoleSpacing"), ("HOLEWIDTH", "HoleDiameter"), ("HOLEHEIGHT", "HoleDiameter")]),
        ("Custom Steel Joist", "CUSTOMSTEELJOIST", [("DEPTH", "Depth"), ("PANELLENGTH", "PanelWidth"), ("TRUSSTYPE", "TrussType"), ("TOPCHORDSECTION", "TopChord"), ("BOTTOMCHORDSECTION", "BottomChord"), ("JOISTWEBSECTION", "WebMembers")]), // F22
    ];

    static bool IsName(string field) => field is "DesignType" or "FDType" or "Symmetric" or "FillMat" or "EncaseMat" or "EmbedISect" or "ISection" or "TPMaterial" or "BPMaterial" or "TopRootISection" or "BottomRootISection" or "MirrorAbt2" or "TrussType" or "TopChord" or "BottomChord" or "WebMembers";

    static bool Bottom(string field) => field.StartsWith("BP", StringComparison.Ordinal);
    static bool Plate(string field) => field.StartsWith("TP", StringComparison.Ordinal) || Bottom(field);

    /// <summary>The words of these fields with the row's values, or null when one it needs is not given.</summary>
    static List<string>? Tokens((string Word, string Field)[] words, IReadOnlyDictionary<string, string> row)
    {
        var line = new List<string>();
        foreach (var (word, field) in words)
        {
            var (may, name) = (word[^1] == '?', word.TrimEnd('?'));
            var value = row.GetValueOrDefault(field) ?? "";
            if (IsName(field)) { if (may && value != "Yes") continue; if (value.Length == 0) return null; line.AddRange([name, Quote(value)]); continue; }
            if (!TryNumber(value, out var number)) { if (may && value.Length == 0) continue; return null; }
            // A brace whose other compression values are said says this one too when it is 0 (ETABS 24.0.0's text in Yousef's Cobalt, 2026-12-31).
            if (may && number == 0 && !(field == "CompProDef" && TryNumber(row.GetValueOrDefault("CompAccDef") ?? "", out var said) && said != 0)) continue;
            // ETABS writes a size without the last digits its own units leave: 1400, not 1399.9999999999998. // ETABS itself
            line.AddRange([name, Number(double.Parse(number.ToString("G12", System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture))]);
        }
        return line;
    }

    /// <summary>The section's first line in ETABS's own words, or null for another shape or one whose form is not filled in.</summary>
    public static List<string>? Line(FrameSection s, StructuralModel m)
    {
        if (!Words.TryGetValue(s.Shape, out var words)) return null;
        var row = PropertyDefs.FrameExtras(s);
        if (row.GetValueOrDefault("FromFile") == "Yes" || Tokens(words, row) is not { } sizes || PartLines(s, row) is null) return null;
        if (s.Shape == "Standard Joist Section" && Tokens(Joist, JoistRow(row)) is null) return null;
        // ETABS gives a section made of others the model's first concrete.
        var material = s.Material.Length > 0 ? s.Material : (m.Materials.Find(x => x.IsConcrete) ?? m.Materials.FirstOrDefault())?.Name;
        return material is null ? null : ["MATERIAL", Quote(material), "SHAPE", Quote(s.Shape), .. s.Shape == "Standard Joist Section" ? ["JOISTSHAPE", Quote("USER")] : sizes];
    }

    /// <summary>The program's table and text say Standard or Envelope where the form's list may say how the loads are given (EtabsDesignAtRun).</summary>
    static IReadOnlyDictionary<string, string> JoistRow(IReadOnlyDictionary<string, string> row) =>
        new Dictionary<string, string>(row.Where(v => FrameTableShapes.Keeps("Standard Joist Section", v.Key, row))) { ["DesignType"] = row.GetValueOrDefault("DesignType") is "Envelope" ? "Envelope" : "Standard" };

    // The three lines of a brace's own data, or null when a value is not given.
    static List<List<string>>? OwnBrace(IReadOnlyDictionary<string, string> given)
    {
        var row = new Dictionary<string, string>(given.Where(v => v.Value.Length > 0 && FrameTableShapes.Keeps("Buckling Restrained Brace", v.Key, given)));
        row.TryAdd("FDType", "EPP"); row.TryAdd("Symmetric", "Yes");
        if (row["FDType"] != "Trilinear") foreach (var side in new[] { "Tens", "Comp" }) if (row.TryGetValue(side + "Fu0", out var top)) row[side + "Fy"] = top;
        var lines = new[] { BraceCurve, BraceLimits, BraceHardening }.Select(w => Tokens(w, row)).ToList();
        return lines.Any(l => l is null) ? null : [.. lines.Select(l => l!)];
    }

    /// <summary>The blocks of the joists and the braces, each with its heading; only what the model's own text does not have.</summary>
    public static IEnumerable<(string Heading, List<List<string>> Lines)> Blocks(StructuralModel m)
    {
        IEnumerable<(FrameSection S, IReadOnlyDictionary<string, string> Row)> Of(string shape) => m.FrameSections.Where(s => s.Shape == shape).Select(s => (s, PropertyDefs.FrameExtras(s)));
        yield return ("USER STEEL JOIST SECTIONS", [.. Of("Standard Joist Section").Where(x => Tokens(Joist, JoistRow(x.Row)) is not null).Select(x => (List<string>)["JOISTSECTION", Quote(x.S.Name), .. Tokens(Joist, JoistRow(x.Row))!])]);
        yield return ("BUCKLING RESTRAINED BRACE SECTIONS", [.. Of("Buckling Restrained Brace").Where(x => Tokens(Brace, x.Row) is not null)
            .SelectMany(x => new List<string>[] { ["BRBSECTION", Quote(x.S.Name), .. Tokens(Brace, x.Row)!], ["BRBSECTION", Quote(x.S.Name), "INELASTICDATATYPE", Quote(OwnData(x.Row) is null ? "Default" : "User")] }.Concat((OwnData(x.Row) ?? []).Select(l => (List<string>)["BRBSECTION", Quote(x.S.Name), .. l])))]);
        static List<List<string>>? OwnData(IReadOnlyDictionary<string, string> row) => row.GetValueOrDefault("UserInElast") == "Yes" ? OwnBrace(row) : null;
    }

    /// <summary>The joists' and braces' blocks of a text just read put into their forms. A block with a word that is not known stays as it was read, and goes back so.</summary>
    public static void TakeBlocks(StructuralModel m)
    {
        foreach (var block in m.Passthrough.Where(p => p.Heading is "USER STEEL JOIST SECTIONS" or "BUCKLING RESTRAINED BRACE SECTIONS").ToList())
            if (block.Lines.Select(l => Tokenize(l)).ToList().TrueForAll(t => t.Count > 1 && Take(m, t[0], t.Skip(1).ToList()))) m.Passthrough.Remove(block);
    }

    /// <summary>What a section's form has that no text of ETABS's has shown a word for.</summary>
    public static IEnumerable<string> NotSaid(StructuralModel m)
    {
        foreach (var s in m.FrameSections)
            if (s.Shape == "Buckling Restrained Brace" && PropertyDefs.FrameExtras(s) is var brace && brace.GetValueOrDefault("UserInElast") == "Yes" && OwnBrace(brace) is null) yield return $"section {s.Name}: the brace's own inelastic data, which is not all given (ETABS's default goes in the text)"; // ETABS itself
            else if (s.Shape == "Standard Joist Section" && PropertyDefs.FrameExtras(s) is var row && new[] { "SpanLength", "TLCapacity", "LLDeflCap", "MomInertia" }.Where(k => TryNumber(row.GetValueOrDefault(k) ?? "", out var v) && v != 0).ToList() is { Count: > 0 } more)
                yield return $"section {s.Name}: the joist's {string.Join(", ", more)}";
    }

    /// <summary>Whether a line read has every one of these words with the same value, and others besides.</summary>
    public static bool SaysMore(List<string> read, List<string> own, string shape)
    {
        if (Row([("MATERIAL", ""), ("SHAPE", ""), ("JOISTSHAPE", ""), .. Words[shape]], read) is not null) return false;
        for (var i = 0; i + 1 < own.Count; i += 2)
            if (read.IndexOf(own[i]) is not (>= 0 and var at) || at + 1 >= read.Count || !(read[at + 1] == own[i + 1] || TryNumber(read[at + 1], out var x) && TryNumber(own[i + 1], out var y) && Math.Abs(x - y) <= 1e-9 * Math.Max(1, Math.Abs(x)))) return false;
        return true;
    }

    static List<List<string>>? PartLines(FrameSection s, IReadOnlyDictionary<string, string> row)
    {
        var lines = new List<List<string>>();
        foreach (var part in Parts.Where(p => p.Shape == s.Shape))
        {
            if (Plate(part.Words[0].Field) && row.GetValueOrDefault(Bottom(part.Words[0].Field) ? "IsBotPlate" : "IsTopPlate") != "Yes") continue;
            if (Tokens(part.Words, row) is not { } words) return null;
            lines.Add([part.Line, Quote(s.Name), .. words]);
        }
        return lines;
    }

    /// <summary>The lines that come after all the sections: what each of these is made of.</summary>
    public static IEnumerable<List<string>> After(StructuralModel m) => m.FrameSections.Where(s => Words.ContainsKey(s.Shape) && Line(s, m) is not null)
        .SelectMany(s => PartLines(s, PropertyDefs.FrameExtras(s)) ?? []);

    /// <summary>A line just read put into the form's values: a section's own line, or one that says what it is made of. False when it is none of these or has a word that is not known,
    /// and then it is kept as it is.</summary>
    public static bool Take(StructuralModel m, string first, List<string> rest)
    {
        if (rest.Count < 3 || m.FrameSections.Find(x => x.Name == Unquote(rest[0])) is not { } s) return false;
        if (first == "FRAMESECTION" && rest[1] != "EMBEDDEDSECTION")
        {
            var at = rest.IndexOf("SHAPE");
            if (at < 0 || at + 2 > rest.Count || !Words.TryGetValue(s.Shape, out var words) || words.Length == 0 || Row(words, Notional(rest.Skip(at + 2).ToList()).Own) is not { } sizes) return false;
            Put(s, sizes);
            return true;
        }
        foreach (var (line, words) in new[] { ("JOISTSECTION", Joist), ("BRBSECTION", Brace) })
            if (first == line && s.Shape == (line == "JOISTSECTION" ? "Standard Joist Section" : "Buckling Restrained Brace"))
            {
                if (first == "BRBSECTION" && rest is [_, "INELASTICDATATYPE", { } type]) { if (Unquote(type) is not ("Default" or "User")) return false; Put(s, new() { ["UserInElast"] = Unquote(type) == "User" ? "Yes" : "No" }); return true; }
                if (first == "BRBSECTION" && new[] { BraceCurve, BraceLimits, BraceHardening }.Select(w => Row(w, rest.Skip(1).ToList())).FirstOrDefault(r => r is not null) is { } data)
                {
                    if (data.GetValueOrDefault("FDType") is { } kind && kind != "Trilinear") { data.Remove("TensFy"); data.Remove("CompFy"); }
                    Put(s, data);
                    return true;
                }
                if (Row(words, rest.Skip(1).ToList()) is not { } own) return false;
                Put(s, own);
                return true;
            }
        foreach (var part in Parts.Where(p => p.Shape == s.Shape && p.Line == first && rest[1] == p.Words[0].Word))
            if (Row(part.Words, rest.Skip(1).ToList()) is { } values)
            {
                if (Plate(part.Words[0].Field)) values[Bottom(part.Words[0].Field) ? "IsBotPlate" : "IsTopPlate"] = "Yes";
                if (part.Words[0].Field == "ISection") { values["IsTopPlate"] = "No"; values["IsBotPlate"] = "No"; }
                Put(s, values);
                return true;
            }
        return false;
    }

    /// <summary>The words of a section's notional size taken off its line: they stand after the sizes of any concrete part, and have no field in the shape's own form. An encased
    /// circle with NOTIONALAUTOFACTOR 1.1 (ETABS 24.0.0's text, seen in Yousef's Cobalt, 2026-12-31) was not taken for the form and went out as a plain rectangle.</summary>
    static (List<string> Own, List<string> Words) Notional(List<string> line)
    {
        var (rest, words) = (new List<string>(), new List<string>());
        for (var i = 0; i < line.Count; i += 2) (line[i].StartsWith("NOTIONAL", StringComparison.Ordinal) ? words : rest).AddRange(line.Skip(i).Take(2));
        return (rest, words);
    }

    /// <summary>The notional size's words of the line a section was read from.</summary>
    public static List<string> NotionalWords(FrameSection s) => s.Lines.Find(l => l.IndexOf("SHAPE") is >= 0 and var at && at + 1 < l.Count && Unquote(l[at + 1]) == s.Shape) is { } line ? Notional(line.Skip(line.IndexOf("SHAPE") + 2).ToList()).Words : [];

    static Dictionary<string, string>? Row((string Word, string Field)[] words, List<string> line)
    {
        var row = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < line.Count; i += 2)
        {
            var known = words.FirstOrDefault(w => w.Word.TrimEnd('?') == line[i]);
            if (known.Word is null || i + 1 >= line.Count) return null;
            row[known.Field] = Unquote(line[i + 1]).Trim();
        }
        return row;
    }

    static void Put(FrameSection s, Dictionary<string, string> values)
    {
        var tables = s.Tables ??= new(StringComparer.OrdinalIgnoreCase);
        if (!tables.TryGetValue(s.Shape, out var rows) || rows.Count == 0) tables[s.Shape] = rows = [new()];
        foreach (var (k, v) in values) rows[0][k] = v;
    }
}
