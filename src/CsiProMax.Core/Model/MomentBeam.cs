using CsiProMax.E2k;

namespace CsiProMax.Model;

/// <summary>
/// A beam's Moment Frame Beam Connection Type (Assign > Frame), as ETABS 23.2 saved all its kinds on 2026-12-31 (capture B1: the
/// .EDB, the .e2k and the table of eleven beams): a Reduced Beam Section by the program's defaults, by factors or by lengths, or
/// one of the five SidePlates, at both ends or at one. The row of ETABS's table says all of it and is what the Engine keeps; the
/// .e2k's words (SPECMOMENTBEAM) leave out the end and the SidePlate's kind, so they are written beside the row, and a file that
/// has only them is read as Both Ends and the form's first SidePlate.
/// </summary>
/// <param name="SidePlate">A SidePlate; else a Reduced Beam Section.</param>
/// <param name="Option">Reduced Beam Section: 1 Program Default, 2 User Factors, 3 User Dimensions.</param>
/// <param name="Values">x1, x2, x3 (factors), or a, b, c (lengths).</param>
/// <param name="Plate">The place, from 1, in <see cref="Plates"/>.</param>
/// <param name="Ends">1 the I end only, 2 the J end only, 3 both.</param>
public sealed record MomentBeam(bool SidePlate, int Option, (double A, double B, double C) Values, int Plate, int Ends)
{
    public const string Table = "Frame Assignments - Moment Frame Beam Connection Type";
    public static readonly string[] Plates = ["PLUS SMF (R=8)", "MF (R=3)", "PLUS OMF (R=3.5)", "PLUS IMF (R=4.5)", "Welded SMF (R=8)"];
    public static readonly string[] Words = ["SPECMOMENTBEAM", "RBSTYPE", "X1FACTOR", "X2FACTOR", "X3FACTOR", "RBSA", "RBSB", "RBSC"];
    /// <summary>The program's own factors, which every record that has none of the user's holds.</summary>
    public static readonly (double A, double B, double C) Defaults = (0.625, 0.75, 0.2);
    static readonly string[] EndNames = ["I-End Only", "J-End Only", "Both Ends"], Options = ["Program Default", "User Factors", "User Dimensions"];

    /// <summary>A row's type, or null when the row says none ETABS has. Rows of an Engine before 2026-12-31 said User Ratios
    /// and User Absolute, the lengths in x1 to x3.</summary>
    public static MomentBeam? Of(IReadOnlyDictionary<string, string>? row)
    {
        string V(string k) => (row?.FirstOrDefault(kv => kv.Key.Equals(k, StringComparison.OrdinalIgnoreCase)).Value ?? "").Trim();
        bool Is(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);
        var ends = V("ConnLoc") is { Length: > 0 } where ? Array.FindIndex(EndNames, n => Is(n, where)) + 1 : 3;
        if (ends == 0) return null;
        if (Is(V("Type"), "Sideplate"))
        {
            var plate = V("SidePlOpt") is { Length: > 0 } kind ? Array.FindIndex(Plates, p => Is(p, kind)) + 1 : 1;
            return plate == 0 ? null : new(true, 1, Defaults, plate, ends);
        }
        if (!Is(V("Type"), "Reduced Beam Section")) return null;
        var said = V("RBSOption");
        if (said.Length == 0 || Is(said, Options[0])) return new(false, 1, Defaults, 1, ends);
        var lengths = Is(said, Options[2]) || Is(said, "User Absolute");
        if (!lengths && !Is(said, Options[1]) && !Is(said, "User Ratios")) return null;
        double? Number(string own, string old) => E2kText.TryNumber(V(own).Length > 0 ? V(own) : V(old), out var v) && v > 0 ? v : null;
        var (a, b, c) = lengths ? (Number("a", "x1"), Number("b", "x2"), Number("c", "x3")) : (Number("x1", "x1"), Number("x2", "x2"), Number("x3", "x3"));
        return a is { } x && b is { } y && c is { } z ? new(false, lengths ? 3 : 2, (x, y, z), 1, ends) : null;
    }

    /// <summary>What a frame has: its row, or the words of a file that has no row.</summary>
    public static MomentBeam? Of(Assign? a)
    {
        if (a?.Tables?.GetValueOrDefault(Table) is [var row, ..]) return Of(row);
        string? W(string k) => a is null ? null : PropertyDefs.Value(a.Extra, k) is { } v ? E2kText.Unquote(v) : null;
        if (W("SPECMOMENTBEAM") is not { } type) return null;
        if (type.Equals("SIDEPLATE", StringComparison.OrdinalIgnoreCase)) return new(true, 1, Defaults, 1, 3);
        if (!type.Equals("RBS", StringComparison.OrdinalIgnoreCase)) return null;
        double N(string k) => E2kText.TryNumber(W(k) ?? "", out var v) ? v : 0;
        return (W("RBSTYPE") ?? "").ToUpperInvariant() switch
        {
            "USERFACTORS" => new(false, 2, (N("X1FACTOR"), N("X2FACTOR"), N("X3FACTOR")), 1, 3),
            "USERLENGTHS" => new(false, 3, (N("RBSA"), N("RBSB"), N("RBSC")), 1, 3),
            _ => new(false, 1, Defaults, 1, 3),
        };
    }

    /// <summary>The row in ETABS's own words, its empty fields left out.</summary>
    public Dictionary<string, string> Row()
    {
        var row = new Dictionary<string, string>(StringComparer.Ordinal) { ["Type"] = SidePlate ? "Sideplate" : "Reduced Beam Section", ["ConnLoc"] = EndNames[Ends - 1] };
        if (SidePlate) { row["SidePlOpt"] = Plates[Plate - 1]; return row; }
        row["RBSOption"] = Options[Option - 1];
        if (Option > 1) foreach (var (key, v) in (Option == 2 ? new[] { "x1", "x2", "x3" } : ["a", "b", "c"]).Zip([Values.A, Values.B, Values.C])) row[key] = E2kText.Number(v);
        return row;
    }

    /// <summary>Puts the .e2k's words of the frame's row in place of any it had; a row ETABS has no such type for has none.</summary>
    public static void PutWords(Assign a)
    {
        var type = Of(a);
        foreach (var w in Words) PropertyDefs.Put(a.Extra, w, null);
        if (type is null) return;
        // On one line, as ETABS writes them: a RBSTYPE on a line of its own is not its form.
        List<string> line = ["SPECMOMENTBEAM", E2kText.Quote(type.SidePlate ? "SIDEPLATE" : "RBS")];
        if (!type.SidePlate) line.AddRange(["RBSTYPE", E2kText.Quote(type.Option switch { 2 => "USERFACTORS", 3 => "USERLENGTHS", _ => "PROGCALC" })]);
        if (type.Option > 1) foreach (var (w, v) in (type.Option == 2 ? new[] { "X1FACTOR", "X2FACTOR", "X3FACTOR" } : ["RBSA", "RBSB", "RBSC"]).Zip([type.Values.A, type.Values.B, type.Values.C])) line.AddRange([w, E2kText.Number(v)]);
        a.Extra.Add(line);
    }
}
