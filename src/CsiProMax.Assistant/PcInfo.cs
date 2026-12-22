using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CsiProMax.Assistant.Etabs;

namespace CsiProMax.Assistant;

/// <summary>
/// What a CSI program's forms show about the PC itself, for the Engine's copies of those forms: its processor's cores
/// (Analyze > Advanced SAPFire Options, Design and Response Recovery Options) and the plug-ins in the program's own
/// settings file (Tools > Add/Show Plugins). A browser knows neither (Ahmed 2026-12-22: the forms that still differed).
/// </summary>
internal static class PcInfo
{
    /// <summary>One plug-in of a program's list; <paramref name="Found"/> is the form's Status: OK or Not Found; <paramref name="Own"/>: the program lists it itself.</summary>
    internal sealed record Listed(string Name, string MenuText, string Path, bool Found, bool Own = false);

    /// <summary>The Engine's page asks for this once, as it opens.</summary>
    internal static JsonObject Json(string program)
    {
        var (all, fast) = Cores();
        return new JsonObject
        {
            ["pid"] = Environment.ProcessId,
            ["cores"] = all,
            ["fastCores"] = fast,
            ["plugIns"] = new JsonArray(ProgramPlugIns(program).Select(p => (JsonNode)new JsonObject { ["name"] = p.Name, ["menu"] = p.MenuText, ["path"] = p.Path, ["found"] = p.Found, ["own"] = p.Own }).ToArray()),
        };
    }

    // ---- plug-ins ----

    /// <summary>
    /// The plug-ins of the newest version of the program that has a settings file on this PC, after the one the program
    /// lists itself: ETABS 23.2's Tools menu has BucklingFEM above CSI ProMax while its settings file names CSI ProMax only,
    /// and the tool's files are in the program's own folder (pc-captures/forms-1222/results/plugins.txt, 2026-12-22).
    /// </summary>
    internal static List<Listed> ProgramPlugIns(string program, string? settingsRoot = null, string? programsRoot = null)
    {
        try
        {
            var root = settingsRoot ?? ToolsMenu.SettingsRoot;
            if (!Directory.Exists(root)) return [];
            var (folder, newest) = Directory.GetDirectories(root)
                .Select(d => (Folder: d, Match: Regex.Match(Path.GetFileName(d), @"^" + Regex.Escape(program) + @" (\d+)$", RegexOptions.IgnoreCase)))
                .Where(x => x.Match.Success)
                .OrderByDescending(x => int.Parse(x.Match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture))
                .SelectMany(x => Directory.GetFiles(x.Folder, "*.ini"))
                .Select(f => (Folder: Path.GetFileName(Path.GetDirectoryName(f))!, Section: FieldTest.PlugInSection(File.ReadAllText(f, System.Text.Encoding.Latin1))))
                .FirstOrDefault(s => s.Section is not null);
            if (newest is null) return [];
            var list = Read(newest);
            var own = Path.Combine(programsRoot ?? CsiInstalls.Root, folder, "BucklingFEMTool", "BucklingFEM.dll");
            if (File.Exists(own) && list.All(p => !p.Name.Equals("BucklingFEM", StringComparison.OrdinalIgnoreCase))) list.Insert(0, new("BucklingFEM", "BucklingFEM", own, true, true));
            return list;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>A [PlugIn] section's plug-ins: each starts at its PlugInName line.</summary>
    internal static List<Listed> Read(string section)
    {
        var list = new List<Listed>();
        foreach (var line in section.Split('\n'))
        {
            var m = Regex.Match(line, @"^\s*PlugIn(Name|MenuText|Path)\w*\s*=\s*(.*?)\s*$", RegexOptions.IgnoreCase);
            if (!m.Success) continue;
            var value = m.Groups[2].Value;
            if (m.Groups[1].Value.Equals("Name", StringComparison.OrdinalIgnoreCase)) list.Add(new(value, value, "", false));
            else if (list.Count == 0) continue;
            else if (m.Groups[1].Value.Equals("Path", StringComparison.OrdinalIgnoreCase)) list[^1] = list[^1] with { Path = value, Found = File.Exists(value) };
            else list[^1] = list[^1] with { MenuText = value };
        }
        return list;
    }

    // ---- processor ----

    // ETABS 23.2 on an i7-12800H (6 fast cores and 8 others) shows 14 for analysis and 6 for design and response recovery.
    /// <summary>The PC's physical cores, and how many of them are its fast ones (all of them where they are alike).</summary>
    internal static (int All, int Fast) Cores()
    {
        if (!OperatingSystem.IsWindows()) return (Environment.ProcessorCount, Environment.ProcessorCount);
        try
        {
            uint length = 0;
            GetLogicalProcessorInformationEx(0, null, ref length);
            var buffer = new byte[length];
            if (length > 0 && GetLogicalProcessorInformationEx(0, buffer, ref length)) { var c = Cores(buffer.AsSpan(0, (int)length)); if (c.All > 0) return c; }
        }
        catch (EntryPointNotFoundException) { }
        return (Environment.ProcessorCount, Environment.ProcessorCount);
    }

    /// <summary>
    /// Windows's list of cores: one record a core, its size at byte 4 and its efficiency class at byte 9. The faster
    /// cores of a processor with two kinds have the higher class.
    /// </summary>
    internal static (int All, int Fast) Cores(ReadOnlySpan<byte> records)
    {
        var classes = new List<byte>();
        for (var at = 0; at + 10 <= records.Length;)
        {
            var size = BitConverter.ToInt32(records[(at + 4)..]);
            if (size < 10) break;
            if (BitConverter.ToInt32(records[at..]) == 0) classes.Add(records[at + 9]);
            at += size;
        }
        return (classes.Count, classes.Count == 0 ? 0 : classes.Count(c => c == classes.Max()));
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetLogicalProcessorInformationEx(int relationship, byte[]? buffer, ref uint length);
}
