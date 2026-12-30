using CsiProMax.E2k;
using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Named Assignment Sets (Define > Named Assignment Sets: frame modifiers, frame releases, shell modifiers) added, changed and
/// deleted; and the words of a form's OK put as the file has them, so that pressing OK on an unchanged form is no change
/// (what every form's OK sends saved one by one, Ahmed 2026-12-30).
/// </summary>
public static partial class EdbSave
{
    static readonly string[] NamedFrameWords = ["PROPMODA", "PROPMODA2", "PROPMODA3", "PROPMODT", "PROPMODI22", "PROPMODI33", "PROPMODM", "PROPMODW"];
    static readonly string[] NamedShellWords = ["PROPMODF11", "PROPMODF22", "PROPMODF12", "PROPMODM11", "PROPMODM22", "PROPMODM12", "PROPMODV13", "PROPMODV23", "PROPMODM", "PROPMODW"];

    static void NamedSetPlan(StructuralModel was, StructuralModel now, List<string> lineDiffs, HashSet<string> taken, Action<string, Action<EdbEdits>> Do)
    {
        static Dictionary<string, List<List<string>>> Sets(StructuralModel m, string word) =>
            Lines(m).Keys.Where(l => l.StartsWith(word + " ", StringComparison.Ordinal)).Select(l => E2kText.Tokenize(l)).Where(t => t.Count > 1).GroupBy(t => E2kText.Unquote(t[1])).ToDictionary(g => g.Key, g => g.ToList());
        foreach (var (word, kind) in new[] { ("NAMEDFMODIFIER", EdbEdits.NamedKind.FrameModifier), ("NAMEDSHMODIFIER", EdbEdits.NamedKind.ShellModifier), ("NAMEDFRELEASE", EdbEdits.NamedKind.FrameRelease) })
        {
            var (a, b) = (Sets(was, word), Sets(now, word));
            void Take(string name) => taken.UnionWith(lineDiffs.Where(d => d.Split(": ", 2)[1] is var l && (l == $"{word} {E2kText.Quote(name)}" || l.StartsWith($"{word} {E2kText.Quote(name)} ", StringComparison.Ordinal))));
            foreach (var (name, lines) in b)
            {
                static string Said(List<List<string>> l) => string.Join("|", l.Select(t => string.Join(" ", t)).OrderBy(x => x, StringComparer.Ordinal));
                var changed = a.TryGetValue(name, out var old);
                if (changed && Said(old!) == Said(lines)) continue;
                var pairs = lines.SelectMany(t => Enumerable.Range(0, (t.Count - 2) / 2).Select(k => (Word: t[2 + 2 * k], Value: t[3 + 2 * k]))).ToList();
                Action<EdbEdits> add;
                if (kind == EdbEdits.NamedKind.FrameRelease)
                {
                    var release = E2kText.Unquote(pairs.Find(p => p.Word == "RELEASE").Value ?? "");
                    if (lines.Any(t => t.Count % 2 != 0) || pairs.Any(p => p.Word != "RELEASE" && !(p.Word.EndsWith("SPRING", StringComparison.Ordinal) && E2kText.TryNumber(p.Value, out _)))) continue; // the comparison names it
                    var springs = pairs.Where(p => p.Word != "RELEASE").GroupBy(p => p.Word[..^6]).ToDictionary(g => g.Key, g => E2kText.TryNumber(g.Last().Value, out var k) ? k : 0);
                    add = e => e.AddNamedFrameRelease(name, release, springs);
                }
                else
                {
                    var words = kind == EdbEdits.NamedKind.FrameModifier ? NamedFrameWords : NamedShellWords;
                    if (lines.Any(t => t.Count % 2 != 0) || pairs.Any(p => !words.Contains(p.Word) || !E2kText.TryNumber(p.Value, out _))) continue;
                    var values = words.Select(k => pairs.FindLast(p => p.Word == k).Value is { } v && E2kText.TryNumber(v, out var n) ? n : 1).ToList();
                    add = kind == EdbEdits.NamedKind.FrameModifier ? e => e.AddNamedFrameModifier(name, values) : e => e.AddNamedShellModifier(name, values);
                }
                Do($"{(changed ? "change" : "add")} {EdbEdits.NamedWord(kind)} {name}", changed ? e => e.ChangeNamed(kind, name, add) : add);
                Take(name);
            }
            foreach (var name in a.Keys.Where(k => !b.ContainsKey(k)))
            {
                Do($"delete {EdbEdits.NamedWord(kind)} {name}", e => e.DeleteNamed(kind, name));
                Take(name);
            }
        }
    }

    /// <summary>A number a form shows rounded (E 199947.9788, a bar's 0.2 in2) is the file's own (199947.978795958,
    /// 0.200000002980232) when nothing else on the line differs: a form's OK then changes only what was typed. The two are
    /// the same to 6 parts in 10^8, single precision, which is how SAFE and ETABS keep a bar's area.</summary>
    static void NumbersAsInFile(StructuralModel before, StructuralModel target)
    {
        static bool Close(string a, string b) => E2kText.TryNumber(a, out var x) && E2kText.TryNumber(b, out var y) && Math.Abs(x - y) <= 6e-8 * Math.Abs(y);
        static bool Same(List<string> now, List<string> file) => now.Count == file.Count && Enumerable.Range(0, now.Count).All(i => now[i] == file[i] || !now[i].StartsWith('"') && !file[i].StartsWith('"') && Close(now[i], file[i]));
        void Definitions<T>(List<T> was, List<T> now) where T : Definition
        {
            var held = was.GroupBy(d => d.Name).ToDictionary(g => g.Key, g => g.First().Lines);
            foreach (var d in now)
                if (held.TryGetValue(d.Name, out var file))
                    for (var i = 0; i < d.Lines.Count; i++)
                        if (d.Lines[i] is var line && !file.Exists(f => f.SequenceEqual(line)) && file.Find(f => Same(line, f)) is { } own) d.Lines[i] = [.. own];
        }
        Definitions(before.Materials, target.Materials);
        Definitions(before.FrameSections, target.FrameSections);
        Definitions(before.ShellSections, target.ShellSections);
        foreach (var section in target.Passthrough)
        {
            if (before.Passthrough.Find(x => x.Heading == section.Heading) is not { } file) continue;
            var own = file.Lines.ToHashSet(StringComparer.Ordinal);
            if (section.Lines.TrueForAll(own.Contains)) continue;
            var byStart = file.Lines.Select(l => (Line: l, Words: E2kText.Tokenize(l))).Where(l => l.Words.Count > 1).ToLookup(l => l.Words[0] + " " + l.Words[1]);
            for (var i = 0; i < section.Lines.Count; i++)
                if (!own.Contains(section.Lines[i]) && E2kText.Tokenize(section.Lines[i]) is { Count: > 1 } words && byStart[words[0] + " " + words[1]].FirstOrDefault(l => Same(words, l.Words)).Line is { } same)
                    section.Lines[i] = same;
        }
    }

    /// <summary>A table set of all modes says no first and last mode, as ETABS writes it (H18).</summary>
    static void TableSetWords(StructuralModel m)
    {
        foreach (var lines in LinesUnder(m, "DATABASE TABLE NAMED SETS"))
            for (var i = 0; i < lines.Count; i++)
            {
                if (E2kText.Tokenize(lines[i]) is not ["DBTABLESET", _, .., _] t) continue;
                var drop = new List<string>();
                if (E2kText.Value(t, "ISALLMODES") == "Yes") drop.AddRange(["STARTMODE", "ENDMODE"]);
                if (E2kText.Value(t, "ISALLBUCKLINGMODES") == "Yes") drop.AddRange(["STARTBUCKLINGMODE", "ENDBUCKLINGMODE"]);
                if (!drop.Exists(t.Contains)) continue;
                foreach (var word in drop) if (t.IndexOf(word) is > 0 and var at) t.RemoveRange(at, Math.Min(2, t.Count - at));
                lines[i] = "  " + E2kText.Line([.. t]);
            }
    }
}
