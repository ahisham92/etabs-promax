using CsiProMax.ProgramFiles;
static class ZProbe
{
    public static IEnumerable<(string, Action)> Tests()
    {
        if (Environment.GetEnvironmentVariable("CPM_ZPROBE") is not { Length: > 0 } d) yield break;
        yield return ("zprobe rel", () =>
        {
            var a = ProgramModel.Open(Path.Combine(d, "R00-resave-unchanged.EDB"));
            foreach (var n in new[] { "R30-release-m2m3-both", "R31-release-m2i", "R33-spandrel-beam" })
            {
                var b = ProgramModel.Open(Path.Combine(d, n + ".EDB"));
                var all = ProgramFileDiff.Of(a, b, new HashSet<int> { 9, 10, 11 }).ToList();
                Console.WriteLine($"{n}: {all.Count}");
                foreach (var g in all.GroupBy(x => x.Section + "/" + string.Join("/", x.Path.Split('/', StringSplitOptions.RemoveEmptyEntries).Take(2)))) Console.WriteLine($"  {g.Key}: {g.Count()}  e.g. {g.First().Path}: {g.First().Ours} | {g.First().Theirs}");
                foreach (var x in all.Where(x => x.Path.StartsWith("/1/710/") || x.Section == 8).Take(25)) Console.WriteLine($"    {x.Section}{x.Path}: {x.Ours} | {x.Theirs}");
            }
        });
    }
}
