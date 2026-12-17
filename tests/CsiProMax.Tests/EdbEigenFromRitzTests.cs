using CsiProMax.ProgramFiles;

/// <summary>A Modal - Eigen case on a model whose only modal case is Ritz (every-option rerun 2026-12-16 on Ahmed's run copy:
/// define_load_case was, loads[].accel=U2/U3, loads[].angle and min_modes refused "nothing to copy for a Modal - Eigen
/// case"): the writer's record against ETABS 23.2's own save W04 (FINALSAVES2, the run copy with CPM-MOD, 12 to 1 modes,
/// added through the form). The run copy and W04 are on the project's share only; the record test runs everywhere.</summary>
static class EdbEigenFromRitzTests
{
    const string RunCopy = "/mnt/project-files/pc-captures/big-test/models/run-copy.EDB";
    const string W04 = "/mnt/project-files/pc-captures/tonight/results/FINALSAVES2/W04/W04.EDB";

    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static Value Int(string? name = null, long n = 0) => new() { Kind = RecordLayouts.Kind.Int32, Name = name, Number = n };
    static Value Dbl(double d) { var v = new Value { Kind = RecordLayouts.Kind.Double, Bytes = new byte[8] }; BitConverter.TryWriteBytes(v.Bytes, d); return v; }

    static List<(string Path, string Text)> Fields(Value v, string path = "")
    {
        var list = new List<(string, string)>();
        if (v.Items is null) { list.Add((path, v.Kind is RecordLayouts.Kind.Double or RecordLayouts.Kind.Text or RecordLayouts.Kind.Raw ? Convert.ToHexString(v.Bytes) : v.Number.ToString())); return list; }
        list.Add((path + "#", v.Items.Count.ToString()));
        for (var i = 0; i < v.Items.Count; i++) list.AddRange(Fields(v.Items[i], path + "/" + (v.Items[i].Name ?? i.ToString())));
        return list;
    }

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edb cases: a Modal - Eigen record made from a Ritz case takes type 6, no load vectors and the Eigen solution defaults (W04)", () =>
        {
            // A Ritz case's record as the reader gives it, the fields the change touches set as a Ritz case can hold them.
            var items = Enumerable.Range(0, 76).Select(_ => Int()).ToList();
            items[0] = new Value { Kind = RecordLayouts.Kind.Text, Name = "Name", Bytes = "Modal"u8.ToArray() };
            items[5] = Int("Type", 7);
            items[17] = Int("NLoads", 2);
            items[18] = new Value { Kind = RecordLayouts.Kind.List, Items = [Int(), Int()] };
            items[29] = new Value { Class = "SolutionControl", Format = 6, Items = [Int("MaxModes", 30), Int("MinModes", 1), Int(null, 3), Dbl(1E-05), Dbl(2), Dbl(5), Int(null, 0), Int()] };
            items[46] = new Value { Class = "HystereticDamping", Format = 1, Items = [Int(), Int("CaseKind", 0)] };
            var ritz = new Value { Class = "LoadCase", Format = 13, Items = items };
            var eigen = EdbEdits.EigenFromRitz([ritz]);
            var c = eigen.Items!;
            Check(c[5].Number == 6 && c[17].Number == 0 && c[18].Items is null, "type or loads");
            var s = c[29].Items!;
            Check(s[2].Number == 0 && s[3].Double == 1E-09 && s[4].Double == 0 && s[5].Double == 0 && s[6].Number == 1, "solution control");
            Check(c[46].Field("CaseKind")!.Number == 8, "case kind");
            Check(ritz.Items![5].Number == 7 && ritz.Items[18].Items!.Count == 2, "the Ritz case itself changed");
            try { EdbEdits.EigenFromRitz([]); throw new Exception("no Ritz case was not refused"); }
            catch (InvalidDataException) { }
        });

        if (!File.Exists(RunCopy) || !File.Exists(W04)) yield break;
        yield return ("edb cases: a Modal - Eigen case on the run copy (Ritz only) is written as ETABS 23.2 saved CPM-MOD (W04)", () =>
        {
            var model = ProgramModel.Open(RunCopy);
            new EdbEdits(model).AddModalEigenCase("CPM-MOD", 12, 1);
            model = ProgramModel.Open(ProgramFile.Read(model.Write()));
            var mine = model.Section(6).Items![3].Items!;
            var theirs = ProgramModel.Open(W04).Section(6).Items![3].Items!;
            Check(mine.Count == theirs.Count, $"{mine.Count} and {theirs.Count} cases");
            // Every field of the new case but its GUID; the other cases' run states are the results the save cleared.
            var a = Fields(mine[^1]).Where(f => f.Path != "/Guid").ToList();
            var b = Fields(theirs[^1]).Where(f => f.Path != "/Guid").ToList();
            var differ = a.Zip(b).Where(p => p.First != p.Second).Select(p => $"{p.First.Path}: {p.First.Text} | {p.Second.Text}").ToList();
            Check(a.Count == b.Count && differ.Count == 0, $"{a.Count} and {b.Count} fields; " + string.Join("; ", differ.Take(8)));
            // The Ritz case it was made from is unchanged.
            Check(Fields(mine[0]).SequenceEqual(Fields(ProgramModel.Open(RunCopy).Section(6).Items![3].Items![0])), "the Ritz case changed");
        });
    }
}
