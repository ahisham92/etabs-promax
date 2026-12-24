using System.Globalization;
using System.Reflection;

namespace CsiProMax.Model;

/// <summary>
/// Sizes of the programs' own section library (AISC14), for a model with no library file beside it (Ahmed 2026-12-24): the ones SAFE 20.1's
/// and ETABS 23.2's own files hold, with the auto select lists the programs put into a new model (Seeds/library-sizes.txt).
/// </summary>
public static class LibrarySizes
{
    /// <summary>An I of the library, its sizes in inches.</summary>
    public sealed record Size(string Name, double D, double B, double TF, double TW, double Fillet);

    static readonly Lazy<(Dictionary<string, Size> Sizes, List<(string Program, string Name, string Start, string[] Sizes)> Lists)> Read = new(() =>
    {
        var sizes = new Dictionary<string, Size>(StringComparer.OrdinalIgnoreCase);
        var lists = new List<(string, string, string, string[])>();
        using var text = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("library-sizes.txt")!);
        while (text.ReadLine() is { } line)
        {
            var t = line.Split('\t');
            double V(int k) => double.Parse(t[k], CultureInfo.InvariantCulture);
            if (t[0] == "size") sizes[t[1]] = new(t[1], V(2), V(3), V(4), V(5), V(6));
            else if (t[0] == "list") lists.Add((t[1], t[2], t[3], t[4].Split(',')));
        }
        return (sizes, lists);
    });

    public static Size? Find(string name) => Read.Value.Sizes.GetValueOrDefault(name.Trim());

    /// <summary>The program's own list of a new model (A-LatCol, A-LatBm), its sizes and the one it starts with.</summary>
    public static (string[] Sizes, string Start) List(string program, string name)
    {
        var all = Read.Value.Lists;
        var l = all.FirstOrDefault(x => x.Program == program && x.Name == name) is { Sizes: not null } own ? own : all.First(x => x.Name == name);
        return (l.Sizes, l.Start);
    }
}
