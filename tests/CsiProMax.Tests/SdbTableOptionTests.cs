using System.Globalization;
using CsiProMax.CsiTables;
using CsiProMax.ProgramFiles;
using Rows = System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<System.Collections.Generic.Dictionary<string, string>>>;

/// <summary>SAP2000 items the Engine's tools do not make but a model's own tables can hold (advanced local axes, a joint in another
/// coordinate system, several temperatures on one frame, a changed grid system): each is written into a real .SDB and read back
/// (Ahmed 2026-12-23: no way for things you can't do). CPM_SAP_BUTTONS = the .SDB files, as the every-option test has them.</summary>
static class SdbTableOptionTests
{
    static Rows Of(string sdb) => CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(sdb)).Text);
    static List<Dictionary<string, string>> T(Rows t, string table) { if (!t.TryGetValue(table, out var rows)) t[table] = rows = []; return rows; }
    static Dictionary<string, string> R(string text) => CsiTableText.Parse("TABLE:  \"X\"\n   " + text + "\n")["X"][0];
    static string S(Dictionary<string, string> r, string key) => r.GetValueOrDefault(key) ?? "";
    static double D(string s) => double.Parse(s, CultureInfo.InvariantCulture);
    static void Check(bool good, string what) { if (!good) throw new Exception(what); }

    /// <summary>One change of the tables after another, each saved into the file the one before gave; the last file's tables, and what the saves said is not proven.</summary>
    static (Rows Tables, List<string> NotProven) Steps(string sdb, params Action<Rows>[] steps)
    {
        var (file, said) = (sdb, new List<string>());
        var made = new List<string>();
        try
        {
            foreach (var step in steps)
            {
                var now = Of(file);
                step(now);
                var to = Path.Combine(Path.GetTempPath(), $"cpm-option-{Guid.NewGuid():N}.sdb");
                made.Add(to);
                var r = SdbSave.Save(file, now, to);
                Check(r.Saved is not null && File.Exists(to), $"step {made.Count} not saved: {string.Join(" | ", r.Refused.DefaultIfEmpty("nothing to write"))}");
                said.AddRange(r.NotProven);
                file = to;
            }
            return (Of(file), said);
        }
        finally { foreach (var f in made) File.Delete(f); }
    }

    /// <summary>The first frame and the first area with an angle and advanced local axes, and a joint of each.</summary>
    static Rows WithAxes(Rows now, out string frame, out string area, out string joint, out string corner)
    {
        var f = T(now, Frames)[0]; (frame, joint) = (S(f, "Frame"), S(f, "JointI"));
        var a = T(now, Areas)[0]; (area, corner) = (S(a, "Area"), S(a, "Joint1"));
        foreach (var (kind, name, table) in new[] { ("Frame", frame, "FRAME"), ("Area", area, "AREA") })
        {
            var one = T(now, table + " LOCAL AXES ASSIGNMENTS 1 - TYPICAL");
            one.RemoveAll(r => S(r, kind) == name);
            one.Add(R($"{kind}={name}   Angle=15   AdvanceAxes=Yes"));
            T(now, table + " LOCAL AXES ASSIGNMENTS 2 - ADVANCED").Add(R($"{kind}={name}   LocalPlane={(kind == "Frame" ? "12" : "31")}   PlOption1=\"Coord Dir\"   PlCoordSys=GLOBAL   CoordDir1=Y   CoordDir2=Z   PlVecJt1=None   PlVecJt2=None   PlVecX=0   PlVecY=0   PlVecZ=0"));
        }
        return now;
    }

    const string Points = "JOINT COORDINATES", Frames = "CONNECTIVITY - FRAME", Areas = "CONNECTIVITY - AREA";

    public static IEnumerable<(string Name, Action Body)> All()
    {
        foreach (var sdb in (Environment.GetEnvironmentVariable("CPM_SAP_BUTTONS") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries))
            foreach (var (name, body) in Options(sdb)) yield return ($"SDB table option: {name} on {Path.GetFileName(sdb)}", body);
    }

    static IEnumerable<(string, Action)> Options(string sdb)
    {
        yield return ("a frame and an area with advanced local axes, then their joint moved", () =>
        {
            string frame, area, joint, corner;
            Rows made = [];
            // Moved in the record itself: SAP2000 works the axes out again, and the assignment stays as it is.
            var file = Path.Combine(Path.GetTempPath(), $"cpm-option-{Guid.NewGuid():N}.sdb");
            Rows moved;
            try
            {
                Check(SdbSave.Save(sdb, WithAxes(Of(sdb), out frame, out area, out joint, out corner), file).Saved is not null, "the axes are not saved");
                made = Of(file);
                var model = ProgramModel.Open(file);
                var edit = new SdbEdits(model);
                edit.ClearResults();
                foreach (var name in new[] { joint, corner }.Distinct()) edit.MoveJoint(name, 0.25, 0, 0);
                moved = CsiTableText.Parse(SdbModel.S2k(ProgramFile.Read(model.Write())).Text);
            }
            finally { File.Delete(file); }
            foreach (var t in new[] { made, moved })
            foreach (var (kind, name, table) in new[] { ("Frame", frame, "FRAME"), ("Area", area, "AREA") })
            {
                var row = T(t, table + " LOCAL AXES ASSIGNMENTS 2 - ADVANCED").Find(r => S(r, kind) == name);
                Check(row is not null && S(row, "PlOption1") == "Coord Dir" && S(row, "CoordDir1") == "Y", $"{kind} {name}'s advanced axes are lost");
                Check(S(T(t, table + " LOCAL AXES ASSIGNMENTS 1 - TYPICAL").Find(r => S(r, kind) == name)!, "Angle") == "15", $"{kind} {name}'s angle is lost");
            }
        });
        yield return ("two temperatures on one frame, then one of them deleted", () =>
        {
            const string table = "FRAME LOADS - TEMPERATURE";
            string frame = "", pattern = "";
            var (t, _) = Steps(sdb, now =>
            {
                (frame, pattern) = (S(T(now, Frames)[0], "Frame"), S(T(now, "LOAD PATTERN DEFINITIONS")[0], "LoadPat"));
                foreach (var degrees in new[] { 20, 35 }) T(now, table).Add(R($"Frame={frame}   LoadPat={pattern}   Type=Temperature   Temp={degrees}   JtPattern=None"));
            }, now => Check(T(now, table).RemoveAll(r => S(r, "Frame") == frame && S(r, "LoadPat") == pattern && S(r, "Temp") == "20") == 1, "the first temperature is not in the file"));
            Check(T(t, table).Where(r => S(r, "Frame") == frame && S(r, "LoadPat") == pattern).Select(r => S(r, "Temp")).ToList() is ["35"], "35 is not what is left");
        });
        yield return ("a coordinate system added, turned, and a joint given in it", () =>
        {
            var joint = "";
            var (t, _) = Steps(sdb, now =>
            {
                T(now, "COORDINATE SYSTEMS").Add(R("Name=CPM-CS   Type=Cartesian   X=10   Y=20   Z=0   AboutZ=0   AboutY=0   AboutX=0"));
                T(now, "GRID LINES").Add(R("CoordSys=CPM-CS   AxisDir=X   GridID=A   XRYZCoord=0   LineType=Primary   LineColor=Gray8Dark   Visible=Yes   BubbleLoc=End"));
            }, now =>
            {
                T(now, "COORDINATE SYSTEMS").Find(r => S(r, "Name") == "CPM-CS")!["AboutZ"] = "90";
            }, now =>
            {
                // A joint of no frame with an end offset, which SAP2000 works out again when the frame's length changes.
                var ends = T(now, "FRAME OFFSET ALONG LENGTH ASSIGNMENTS").Select(r => S(r, "Frame")).ToHashSet();
                var held = T(now, Frames).Where(f => ends.Contains(S(f, "Frame"))).SelectMany(f => new[] { S(f, "JointI"), S(f, "JointJ") }).ToHashSet();
                var p = T(now, Points).Find(r => !held.Contains(S(r, "Joint"))) ?? T(now, Points)[0];
                joint = S(p, "Joint");
                // 3 along the turned system's X is 3 along the global Y: (10, 23).
                p["CoordSys"] = "CPM-CS"; p["XorR"] = "3"; p["Y"] = "0"; p.Remove("GlobalX"); p.Remove("GlobalY"); p.Remove("GlobalZ");
            });
            var at = T(t, Points).Find(r => S(r, "Joint") == joint)!;
// SAP2000 keeps a joint in the system it was given in (C2i).
            Check(S(at, "CoordSys") == "CPM-CS" && Math.Abs(D(S(at, "XorR")) - 3) < 1e-6 && Math.Abs(D(S(at, "Y"))) < 1e-6, $"joint {joint} is at {S(at, "XorR")}, {S(at, "Y")} of {S(at, "CoordSys")}");
            Check(S(T(t, "COORDINATE SYSTEMS").Find(r => S(r, "Name") == "CPM-CS")!, "AboutZ") == "90", "the system is not turned");
        });
        yield return ("a floor vibration set that is not Active, then Active", () =>
        {
            const string table = "FLOOR VIBRATION EXCITATION SETS";
            var (t, said) = Steps(sdb, now =>
            {
                var (joints, modal) = (T(now, Points), T(now, "LOAD CASE DEFINITIONS").Find(r => S(r, "Type") == "LinModal")!);
                T(now, table).Add(R($"Name=CPM-FV   Type=Walking   Ejoint={S(joints[0], "Joint")}   Rjoint={S(joints[1], "Joint")}   ModalCase={S(modal, "Case")}   Damping=0.05   LastFreq=20"));
            }, now => T(now, table)[0]["Function"] = "UNIFSS");
            Check(said.Any(s => s.Contains("not Active", StringComparison.Ordinal)), "the save does not say it is not proven");
            Check(S(T(t, table)[0], "Function") == "UNIFSS", "the set is not Active again");
        });
    }
}
