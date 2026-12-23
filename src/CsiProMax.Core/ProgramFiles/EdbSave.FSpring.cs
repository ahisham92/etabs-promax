using CsiProMax.E2k;

namespace CsiProMax.ProgramFiles;

/// <summary>Line springs as the Engine's form writes them (every-option rerun 2026-12-16: LINESPRING "CPM-LS9"
/// STIFFNESSOPTION "USERDEFINED" U3 1000): the user-defined option is the only kind the file's linear spring holds, so
/// it is dropped before the words are read; any other option keeps the line unread, refused by name.</summary>
public static partial class EdbSave
{
    static List<string> LineSpringWords(List<string> w)
    {
        var at = w.IndexOf("STIFFNESSOPTION");
        if (at < 0) return w;
        if (at + 1 >= w.Count || E2kText.Unquote(w[at + 1]).ToUpperInvariant() != "USERDEFINED") return [];
        return [.. w.Take(at), .. w.Skip(at + 2)];
    }
}
