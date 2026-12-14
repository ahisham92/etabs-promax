using CsiProMax.ProgramFiles;
using static CsiProMax.ProgramFiles.RecordLayouts;

/// <summary>Loads taken off objects (EdbEdits.LoadRemoves, 0.4.115 every-command test): ETABS 23.2's own save of one load
/// added, with that load taken off by the writer, must give back the objects of the save before it, byte for byte. Needs
/// CPM_EDB_SAMPLES = the samples folder of edb-older-versions (series 2: 11/12 joint force, 17/18 area load, 35/36 frame
/// point load, 36/37 frame temperature).</summary>
static class EdbLoadRemoveTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }
    static ProgramModel Open(string path) => ProgramModel.Open(ProgramFile.Read(File.ReadAllBytes(path)));
    static string Dump(Value v) => v.Name is "Guid" ? "" : $"{v.Kind}:{v.Number}:{Convert.ToHexString(v.Bytes)}[{string.Join(",", (v.Items ?? []).Select(Dump))}]";
    static string Diff(Value x, Value y, string path = "")
    {
        if (x.Items is null || y.Items is null || x.Items.Count != y.Items.Count) return Dump(x) == Dump(y) ? "" : path;
        for (var i = 0; i < x.Items.Count; i++) if (Diff(x.Items[i], y.Items[i], path + "." + i) is { Length: > 0 } d) return d;
        return "";
    }

    public static IEnumerable<(string, Action)> All()
    {
        if (Environment.GetEnvironmentVariable("CPM_EDB_SAMPLES") is not { Length: > 0 } samples || !File.Exists(Path.Combine(samples, "edits2", "37-frame-temperature.EDB"))) yield break;
        string S(string name) => Path.Combine(samples, "edits2", name + ".EDB");
        void Back(string with, string before, Action<EdbEdits> off)
        {
            var m = Open(S(with));
            off(new EdbEdits(m));
            var ours = ProgramModel.Open(ProgramFile.Read(m.Write()));
            var theirs = Open(S(before));
            Check(Diff(ours.Section(4), theirs.Section(4)) == "", $"objects differ from ETABS's {before} at " + Diff(ours.Section(4), theirs.Section(4)));
        }
        yield return ("edb edits: a joint's force taken off is ETABS's save before it was added (12 to 11 of series 2)", () =>
            Back("12-joint-load", "11-restraint-pinned", e => e.RemoveJointForce("22", "Dead", [0, 0, -10000, 0, 0, 0])));
        yield return ("edb edits: an area's uniform load taken off is ETABS's save before it was added (18 to 17 of series 2)", () =>
            Back("18-area-load", "17-end-offsets", e => e.RemoveAreaUniformLoad("1", "Live", 6, -0.002)));
        yield return ("edb edits: a frame's point load taken off is ETABS's save before it was added (36 to 35 of series 2)", () =>
            Back("36-frame-point-load", "35-delete-joint28", e => e.RemoveFramePointLoad("31", "Live", 0.5, -20000, false, 6)));
        yield return ("edb edits: a frame's temperature taken off is ETABS's save before it was added (37 to 36 of series 2)", () =>
            Back("37-frame-temperature", "36-frame-point-load", e => e.RemoveFrameTemperatureLoad("31", "Dead", 20)));
        yield return ("edb edits: a load that is not there is not taken off, and a second force in another pattern goes in pattern order", () =>
        {
            var m = Open(S("12-joint-load"));
            var e = new EdbEdits(m);
            try { e.RemoveJointForce("22", "Live", [0, 0, -10000, 0, 0, 0]); throw new Exception("went through"); }
            catch (InvalidDataException ex) { Check(ex.Message.Contains("no joint 22's force in Live"), ex.Message); }
            e.AddJointForce("22", "Live", 1, 0, 0, 0, 0, 0);
            try { e.AddJointForce("22", "Dead", 1, 0, 0, 0, 0, 0); throw new Exception("went through"); }
            catch (InvalidDataException ex) { Check(ex.Message.Contains("second force"), ex.Message); }
            e.RemoveJointForce("22", "Dead", [0, 0, -10000, 0, 0, 0]);
            e.RemoveJointForce("22", "Live", [1, 0, 0, 0, 0, 0]);
            var ours = ProgramModel.Open(ProgramFile.Read(m.Write()));
            Check(Diff(ours.Section(4), Open(S("11-restraint-pinned")).Section(4)) == "", "the joint's two forces taken off do not give back 11");
        });
    }
}
