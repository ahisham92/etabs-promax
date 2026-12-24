using System.Text.RegularExpressions;

namespace EtabsY;

/// <summary>
/// The .Y$$ text file: which data file holds which result ("Resp Displ .Y00", "State Frame .Y0A"...).
/// It differs between models (a model with shells puts shell forces in .Y09 and shifts the state files),
/// so the reader always goes through it rather than assuming file numbers.
/// </summary>
public sealed class YManifest
{
    public int Version { get; private set; }
    /// <summary>"Resp/Displ" → ".Y00" and so on.</summary>
    public Dictionary<string, string> Files { get; } = new(StringComparer.OrdinalIgnoreCase);
    public bool FromFile { get; private set; }

    public string Ext(string group, string result) => Files.TryGetValue(group + "/" + result, out var e) ? e : null;
    public string Displ => Ext("Resp", "Displ");
    public string React => Ext("Resp", "React");
    public string Frame => Ext("Resp", "Frame");
    public string Shell => Ext("Resp", "Shell");
    public string CaseData => Ext("Resp", "Case");

    static readonly Regex Line = new(@"^\s*(Resp|State)\s+(\S+)\s+(\.\S+)\s", RegexOptions.Compiled);
    // SAFE 20.1 writes the same as "RespType: React    ,  File: .Y04   ,  Records: 0" (Ehab's models, 2026-12-24).
    static readonly Regex OlderLine = new(@"^\s*(Resp|State)Type:\s*(\S+)\s*,\s*File:\s*(\.\S+)\s", RegexOptions.Compiled);
    static readonly Regex Ver = new(@"version:\s*(\d+)", RegexOptions.Compiled);

    public static YManifest Load(string path)
    {
        var m = new YManifest();
        if (File.Exists(path))
        {
            m.FromFile = true;
            foreach (var line in File.ReadAllLines(path, System.Text.Encoding.Latin1))
            {
                var v = Ver.Match(line);
                if (v.Success) m.Version = int.Parse(v.Groups[1].Value);
                var x = Line.Match(line) is { Success: true } now ? now : OlderLine.Match(line);
                if (x.Success) m.Files[x.Groups[1].Value + "/" + x.Groups[2].Value] = x.Groups[3].Value.ToUpperInvariant();
            }
        }
        if (m.Files.Count == 0)
        {
            // Layout seen in ETABS 22 when the manifest is missing: the common response files.
            m.Files["Resp/Case"] = ".Y05";
            m.Files["Resp/Displ"] = ".Y00";
            m.Files["Resp/React"] = ".Y03";
            m.Files["Resp/JFJoint"] = ".Y01";
            m.Files["Resp/JFSpring"] = ".Y02";
            m.Files["Resp/DisplTran"] = ".Y04";
            m.Files["Resp/Frame"] = ".Y08";
        }
        return m;
    }
}
