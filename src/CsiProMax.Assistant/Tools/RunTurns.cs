using System.Globalization;
using System.IO;
using System.Text.Json;
using CsiProMax.Host;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// One Run at a time for each program, over all Engine windows of this PC (Ahmed 2027-01-02: "model whatever we need but running is
/// just one by one ... for each program"). Modelling needs no licence, a Run does. A Run takes a ticket, a small file in
/// CsiProMax\Runs; it may start when no earlier ticket of its program is left. A ticket goes when the Run ends, is cancelled, or
/// its window is gone in any way, so the next one always gets its turn. ETABS, SAP2000 and SAFE each have their own line. // ETABS itself
/// </summary>
internal sealed class RunTurns : IDisposable
{
    /// <summary>Tests point it at a folder of their own.</summary>
    internal static string? FolderOverride { get; set; }
    private static string Folder => FolderOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CsiProMax", "Runs");

    /// <summary>Whether a process is still the one that took the ticket (tests give their own).</summary>
    internal static Func<int, long, bool> Alive { get; set; } = EngineWindows.Alive;

    internal sealed class Ticket
    {
        public long Number { get; set; }
        public int Pid { get; set; }
        public long Started { get; set; }
        public string Model { get; set; } = "";
    }

    private readonly string _program, _file;
    private readonly long _number;

    private RunTurns(string program, long number, string file) { _program = program; _number = number; _file = file; }

    /// <summary>A place at the end of the program's line. A folder that can't be written in never keeps a Run from starting: then there is no line.</summary>
    internal static RunTurns Take(string program, string model, int? pid = null)
    {
        var me = pid ?? Environment.ProcessId;
        using (EngineWindows.Turn("runs-" + program))
            try
            {
                Directory.CreateDirectory(Folder);
                var last = Left(program).Select(t => t.T.Number).DefaultIfEmpty(0).Max();
                var number = Math.Max(DateTime.UtcNow.Ticks, last + 1);
                var file = Path.Combine(Folder, $"{program}-{number.ToString(CultureInfo.InvariantCulture)}.json");
                File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(new Ticket { Number = number, Pid = me, Started = Program.Holder.Started(me)?.ToUniversalTime().Ticks ?? 0, Model = model }));
                File.Move(file + ".tmp", file); // whole, or not there
                return new(program, number, file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Program.NoteFrom("the line of Runs", ex); return new(program, 0, ""); }
    }

    /// <summary>The Runs before this one, the one going now first. None: it is this one's turn.</summary>
    internal List<Ticket> Before() => _file.Length == 0 ? [] : [.. Left(_program).Select(t => t.T).Where(t => t.Number < _number).OrderBy(t => t.Number)];

    /// <summary>What the waiting window says: which Run is going, its own place, and what happens to changes made meanwhile.</summary>
    internal static string Says(string program, IReadOnlyList<Ticket> before)
    {
        if (before.Count == 0) return "";
        string Name(Ticket t) => t.Model.Length > 0 ? Path.GetFileName(t.Model) : "a model never saved";
        var place = before.Count == 1 ? "It is the next one." : $"{before.Count - 1} more {(before.Count == 2 ? "is" : "are")} waiting before it ({string.Join(", ", before.Skip(1).Select(Name))}).";
        return $"Waiting for the {program} Run of {Name(before[0])} in another Engine window. {place} It starts by itself. You can go on modelling: it runs the model as it is when its turn comes.";
    }

    // ---- The names of the runs of models never saved ----
    private static readonly Dictionary<string, (string Name, FileStream? Lock)> Names = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The name a model never saved runs under: its title, and with a number after it when another open Engine window has a model never
    /// saved with that title. Two windows with "Untitled" ran in one folder otherwise, each over the other's results (2027-01-02). The
    /// name is this window's until it closes.
    /// </summary>
    internal static string NameFor(string title)
    {
        lock (Names)
        {
            if (Names.TryGetValue(title, out var had)) return had.Name;
            for (var i = 1; i < 1000; i++)
            {
                var name = i == 1 ? title : FormattableString.Invariant($"{title} {i}");
                if (Names.Values.Any(n => string.Equals(n.Name, name, StringComparison.OrdinalIgnoreCase))) continue;
                try
                {
                    Directory.CreateDirectory(Folder);
                    var file = Path.Combine(Folder, "name-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(name.ToUpperInvariant())))[..16] + ".lock");
                    Names[title] = (name, new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose));
                    return name;
                }
                catch (IOException ex) when (ex is not (DirectoryNotFoundException or PathTooLongException)) { } // another window's
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { break; }
            }
            Names[title] = (title, null);
            return title;
        }
    }

    /// <summary>Tests only: as if the window had closed.</summary>
    internal static void LetNamesGo() { lock (Names) { foreach (var n in Names.Values) n.Lock?.Dispose(); Names.Clear(); } }

    public void Dispose()
    {
        if (_file.Length == 0) return;
        try { File.Delete(_file); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Program.NoteFrom("the line of Runs", ex); }
    }

    private static List<(Ticket T, string File)> Left(string program)
    {
        var left = new List<(Ticket, string)>();
        try
        {
            if (!Directory.Exists(Folder)) return left;
            foreach (var file in Directory.GetFiles(Folder, program + "-*.json"))
            {
                Ticket? t = null;
                try { t = JsonSerializer.Deserialize<Ticket>(File.ReadAllText(file)); }
                catch (JsonException) { } // cut off by a power cut: no Run is behind it
                catch (FileNotFoundException) { continue; } // gone meanwhile: that Run is over
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Held for a moment by its writer: it still counts, by the number in its name.
                    if (long.TryParse(Path.GetFileNameWithoutExtension(file).AsSpan(program.Length + 1), out var n)) left.Add((new Ticket { Number = n }, file));
                    continue;
                }
                if (t is not null && Alive(t.Pid, t.Started)) { left.Add((t, file)); continue; }
                try { File.Delete(file); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return left;
    }
}
