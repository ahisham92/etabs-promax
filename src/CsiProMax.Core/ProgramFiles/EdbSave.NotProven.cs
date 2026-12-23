namespace CsiProMax.ProgramFiles;

/// <summary>
/// Steps no save of the program has confirmed yet, built from what its other saves, tables and text files show (Ahmed
/// 2026-12-23: "try to find solutions without saves"). They are written, never silently: the step says so in its own
/// words, and the save's message lists them, so the engineer opens the file in the program and looks at those first.
/// docs/NOT-PROVEN.md lists them; one leaves both once a save of the program shows the same record.
/// </summary>
public static partial class EdbSave
{
    public const string NotProvenMark = " [not proven]";

    /// <summary>The steps of a save that no save of the program has confirmed.</summary>
    public static List<string> NotProven(IEnumerable<string> edits) =>
        [.. edits.Where(e => e.EndsWith(NotProvenMark, StringComparison.Ordinal)).Select(e => e[..^NotProvenMark.Length])];

    /// <summary>A section size outside what ETABS was seen to follow: written by the same rules, with why it is not proven.</summary>
    static string SizeNotProven(string? why) => why is null ? "" : $" ({why}){NotProvenMark}";

    /// <summary>Every one of them, those that differ only in the object's name said once with all the names ("end offsets on
    /// frame 5, 7"): a long list is made short, but none is left out.</summary>
    internal static List<string> Grouped(IEnumerable<string> all) =>
        [.. all.Distinct().Select(e => OneObject.Match(e) is { Success: true } m ? (Head: m.Groups[1].Value, Name: m.Groups[2].Value, Tail: m.Groups[3].Value) : (Head: "", Name: e, Tail: ""))
            .GroupBy(e => e.Head.Length == 0 ? (e.Name, "") : (e.Head, e.Tail)).Select(g => $"{(g.First().Head.Length == 0 ? "" : g.First().Head + " ")}{string.Join(", ", g.Select(e => e.Name))}{g.First().Tail}")];

    static readonly System.Text.RegularExpressions.Regex OneObject = new(
        @"^((?:.*? )?(?:frame|area|joint|point|strip|column|beam|floor|tendon|rebar|null line)) (?!section |line |strip )(\S+)( .*)?$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>What a save says about them; "" when every step is proven.</summary>
    /// <param name="unproven">What the writer itself named (Result.Unproven, SAFE 20.1's file).</param>
    public static string NotProvenSaid(IEnumerable<string> edits, string program, IReadOnlyList<string>? unproven = null)
    {
        var all = NotProven(edits);
        all.AddRange((unproven ?? []).Except(all).ToList());
        return all.Count == 0 ? "" : $". Not proven: {string.Join("; ", Grouped(all))}. No save of {program} has confirmed how it keeps {(all.Count == 1 ? "this" : "these")}, so open the file in {program} and check {(all.Count == 1 ? "it" : "them")} before you rely on it";
    }
}
