namespace CsiProMax.ProgramFiles;

/// <summary>
/// The empty model each program saved of itself, for a model started new in the Engine (Ahmed 2026-12-07: "when I am
/// creating a model it does not save as edb sdb or fdb"). The writers only change a program file, so a new model is
/// written into a copy of the program's own save of the Engine's empty new model (Seeds/blank-*): every difference is
/// then an edit the writer proves, exactly as for a file opened from the program. The files are ETABS 23.2's and
/// SAP2000 26.3's own saves (pc-captures/engine-blank), never written from memory.
/// </summary>
public static class BlankFiles
{
    /// <summary>The program file's extension for a model's program ("etabs" or "", "sap2000", "safe").</summary>
    public static string Extension(string target) => target switch { "sap2000" => ".sdb", "safe" => ".fdb", _ => ".edb" };

    /// <summary>The program's own empty file for <paramref name="target"/>, or null when CSI ProMax has none yet.</summary>
    public static byte[]? For(string target)
    {
        var name = target switch { "sap2000" => "blank-sap2000.sdb", "safe" => "blank-safe.fdb", _ => "blank-etabs.edb" };
        using var stream = typeof(BlankFiles).Assembly.GetManifestResourceStream(name);
        if (stream is null) return null;
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
