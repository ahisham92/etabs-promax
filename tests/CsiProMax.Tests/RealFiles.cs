/// <summary>Real models kept outside the public repo. Their own names say which project they are of, so a test finds one
/// by the part of its name that does not (Ahmed 2026-12-30: no project names in the repo).</summary>
internal static class RealFiles
{
    /// <summary>The file of this pattern in the folder, or in one of the folders in it; "" when there is none.</summary>
    public static string Find(string folder, string pattern) =>
        !Directory.Exists(folder) ? ""
        : new[] { folder }.Concat(Directory.GetDirectories(folder).Order(StringComparer.Ordinal))
            .SelectMany(d => Directory.GetFiles(d, pattern).Order(StringComparer.Ordinal)).FirstOrDefault() ?? "";
}
