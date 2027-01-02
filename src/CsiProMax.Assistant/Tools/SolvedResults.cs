using System.Globalization;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Etabs;
using CsiProMax.ProgramFiles;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// A run's joint and member results given the moment the analysis ends, a load case at a time when it is shown: joint
/// displacements and reactions from the program's own result files (.Y), and frame and shell forces, stresses, strains
/// and joint forces worked out from those displacements with the program's own element records (.Y_), as the program
/// works them out itself each time it is asked (<see cref="SolvedFrames"/>, <see cref="SolvedShells"/>).
///
/// Why (Ahmed 2026-12-23): "you click run then it returns the results in no time as the one we had was extremely having
/// big times not needed". Handing his model's shell results over through the API takes 5 to 14 s a load case for each of
/// four tables, over an hour and 25 GB in all; worked out here a load case takes about 0.2 s, and nothing is written.
///
/// Nothing is taken on trust. Each call is set against the program's own numbers, row by row, for one load case of each
/// class it has (a plain one, one with temperature, one with steps, the modes). Until that is done the values are said to be not
/// proven yet; a call or class that differs is taken out and read from the program as before; up to
/// <see cref="MostRest"/> elements that differ are read from the program for every load case instead.
/// What cannot be worked out (spectra, histories, nonlinear cases, layered shells) stays with
/// the program, load case by load case.
///
/// Kept in the results folder as <see cref="FileName"/>, so the results show after the program is closed.
/// </summary>
internal sealed partial class SolvedResults
{
    internal const string FileName = "worked out.json";
    internal const string Plain = "plain", Heat = "temperature", Steps = "steps", ModesOf = "modes", Kept = "nonlinear";
    /// <summary>Raised when the way the results are worked out changes, so what an older version proved is proven again.</summary>
    private const int Version = 3;
    private const string Waiting = "waiting", Proven = "proven";

    /// <summary>The most elements of a call that are read from the program because they differ; more, and the whole call is.</summary>
    internal const int MostRest = 10;

    /// <summary>
    /// A shell element with a corner flatter than this (the sine of its angle) is read from the program from the start: its
    /// stiffness is so near to none that the last digits of the displacements show in its forces. On Ahmed's model 39 of
    /// 120,365 elements are, and every element that differed in any of his 108 load cases is one of them (2026-12-23).
    /// </summary>
    internal const double Flat = 1e-4;

    /// <summary>The largest difference, against the column's largest value, still taken as the same number.</summary>
    internal const double Same = 1e-6;

    /// <summary>The value fields of each call, in the API's order; the first ones are worked out, the others from them.</summary>
    internal static readonly IReadOnlyDictionary<string, (int Worked, string[] Names)> Fields = new Dictionary<string, (int, string[])>(StringComparer.Ordinal)
    {
        ["JointDispl"] = (6, ["U1", "U2", "U3", "R1", "R2", "R3"]),
        ["JointReact"] = (6, ["F1", "F2", "F3", "M1", "M2", "M3"]),
        [Soil] = (6, ["F1", "F2", "F3", "M1", "M2", "M3"]),
        ["FrameForce"] = (6, ["P", "V2", "V3", "T", "M2", "M3"]),
        ["FrameJointForce"] = (6, ["F1", "F2", "F3", "M1", "M2", "M3"]),
        ["AreaForceShell"] = (8, ["F11", "F22", "F12", "M11", "M22", "M12", "V13", "V23", "FMax", "FMin", "FAngle", "FVM", "MMax", "MMin", "MAngle", "VMax", "VAngle"]),
        ["AreaStressShell"] = (8, ["S11Top", "S22Top", "S12Top", "S11Bot", "S22Bot", "S12Bot", "S13Avg", "S23Avg", "SMaxTop", "SMinTop", "SAngleTop", "SVMTop", "SMaxBot", "SMinBot", "SAngleBot", "SVMBot", "SMaxAvg", "SAngleAvg"]),
        ["AreaStrainShell"] = (8, ["E11Top", "E22Top", "G12Top", "E11Bot", "E22Bot", "G12Bot", "G13Avg", "G23Avg", "EMaxTop", "EMinTop", "EAngleTop", "EVMTop", "EMaxBot", "EMinBot", "EAngleBot", "EVMBot", "GMaxAvg", "GAngleAvg"]),
        ["AreaJointForceShell"] = (6, ["F1", "F2", "F3", "M1", "M2", "M3"]),
    };

    /// <summary>
    /// Our own name for the reactions of the mesh's joints that stand on an area spring. ETABS's API does not list them, but its table of joint
    /// design reactions does, under the joint's label ("~277") and with no name: what the soil gives is the reaction of the joint ETABS makes
    /// under it (1,039 joints of the large building; every one of RS1N's, 2026-12-31).
    /// </summary>
    internal const string Soil = "JointReactSoil";

    private static bool IsReaction(string call) => call is "JointReact" or Soil;

    private static bool IsJoint(string call) => call.StartsWith("Joint", StringComparison.Ordinal);
    private static bool IsShell(string call) => call.StartsWith("Area", StringComparison.Ordinal);

    private readonly RunResults _y;
    private readonly SolvedMembers _m;
    private readonly string _folder;
    private readonly List<string> _cases;
    /// <summary>Each load case's patterns and factors; null when the program did not give them as plain patterns.</summary>
    private readonly Dictionary<string, List<(string Pattern, double Factor)>?> _loads;
    /// <summary>What one unit of the files' force and length is in the units the program gave its results in.</summary>
    private readonly double _force, _length;
    /// <summary>For each call served: each class with "waiting", "proven" or why it is not taken.</summary>
    private readonly Dictionary<string, Dictionary<string, string>> _calls = new(StringComparer.Ordinal);
    /// <summary>The elements of a call read from the program.</summary>
    private readonly Dictionary<string, List<string>> _rest = new(StringComparer.Ordinal);
    /// <summary>What the program's own values are multiplied by against its tables (its shell strains come a thousand times theirs).</summary>
    private readonly Dictionary<string, double> _times = new(StringComparer.Ordinal);
    /// <summary>What is said beside a call with elements that differ and could not be read from the program.</summary>
    private readonly Dictionary<string, string> _differ = new(StringComparer.Ordinal);
    /// <summary>The calls whose rows with steps go object by object (all of an object's largest, then its smallest), not element by element.</summary>
    private readonly HashSet<string> _byObject = new(StringComparer.Ordinal) { "FrameForce" };
    private readonly bool _heatFrames, _heatShells;
    private readonly HashSet<int> _heatFramePatterns = [], _heatShellPatterns = [], _pressedPatterns = [], _pointPatterns = [];
    private readonly Dictionary<string, int> _frameAt = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (SolvedFrames Frames, double[][]? Start, double[][]? Grown, double[]? On)> _starts = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _lock = new();
    private string _edb = "";
    /// <summary>The model file its result files stand beside.</summary>
    internal string ModelFile => _edb;
    /// <summary>Shown before the program has answered (<see cref="EarlyResults"/>): the rows are laid out from the model's own records, not from the program's.</summary>
    private bool _early;

    private readonly bool _hinged; // SAP2000's frames with hinges: elastic in a linear static load case, and not known in any other

    private SolvedResults(RunResults y, SolvedMembers m, string folder, IReadOnlyList<string> cases, Dictionary<string, List<(string, double)>?> loads, double force, double length)
    {
        _y = y; _m = m; _folder = folder; _sap = IsSap(y.BasePath + ".LOG"); _safe201 = Wrote(y.BasePath + ".LOG", "SAFE", " 20.1."); _cases = [.. cases]; _loads = loads; _force = force; _length = length;
        if (_sap) m.LetHinges();
        else m.LeaveAway(safe: Wrote(y.BasePath + ".LOG", "SAFE")); // what only SAP2000's own numbers have shown (RS17, 2027-01-01)
        _hinged = _sap && m.Frames.Any(f => f.Frame.Hinged);
        for (var k = 0; k < m.Frames.Count; k++)
        {
            _frameAt.TryAdd(m.Frames[k].Frame.Name, k);
            foreach (var l in m.Frames[k].Frame.Loads) if (l.Kind is SolvedMembers.LoadKind.Temperature or SolvedMembers.LoadKind.Strain or SolvedMembers.LoadKind.Strained) _heatFramePatterns.Add(l.Pattern); else if (l.Kind is SolvedMembers.LoadKind.Point or SolvedMembers.LoadKind.PointMoment) _pointPatterns.Add(l.Pattern);
        }
        foreach (var s in m.Shells) foreach (var l in s.Loads) if (l.Kind is SolvedMembers.LoadKind.Temperature or SolvedMembers.LoadKind.Strained) _heatShellPatterns.Add(l.Pattern); else if (l.Kind == SolvedMembers.LoadKind.Unknown) _pressedPatterns.Add(l.Pattern);
        _flat = m.Shells.Select(s => (s.Name, Sine: Corner(m, s.Joints))).Where(s => s.Sine < Flat).OrderBy(s => s.Sine).Select(s => s.Name).ToList();
        _way = (!_sap, ThickPlate.Ways[0]);
        _heatFrames = _heatFramePatterns.Count > 0; _heatShells = _heatShellPatterns.Count > 0;
    }

    /// <summary>Whether SAP2000 wrote the files: it has no tie between a wall's corner and the frame that ends at it, as ETABS has.</summary>
    private readonly bool _sap;

    private static bool IsSap(string log) => Wrote(log, "SAP2000");

    /// <summary>Whether SAFE 20.1 ran the files: the one whose own numbers are the ones worked out (Ehab's three models, 2026-12-24).</summary>
    private readonly bool _safe201;

    /// <summary>Whether the .LOG beside the files names a program, and a version of it, as the one that ran them.</summary>
    internal static bool Wrote(string log, string program, string version = "")
    {
        try { return File.Exists(log) && File.ReadLines(log).FirstOrDefault(l => l.Trim().Length > 0)?.Trim() is { } first && first.StartsWith(program, StringComparison.OrdinalIgnoreCase) && first.Contains(version, StringComparison.Ordinal); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>
    /// Whether a model file is SAFE's. SAFE runs on the same engine as ETABS and writes the same result files (its .Y of
    /// SAFE 23.1 reads as ETABS's). SAFE 20.1's are proven, on three analysed models of Ehab's (2026-12-24); no other
    /// version's are (Ahmed 2026-12-23: build it, "we will check later"; docs/NOT-PROVEN.md), so there each load case is
    /// a class of its own (<see cref="EachCase"/>).
    /// </summary>
    internal static bool IsSafe(string model) => Path.GetExtension(model).Equals(".fdb", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Whether every load case is set against the program's own numbers, not one of each kind: for a SAFE version until a
    /// model of it is proven, and for SAFE 20.1 on a model with something in it none of the proven ones has (tendons;
    /// <see cref="SolvedMembers.Unmet"/>). The first is checked before anything is shown, the others say they are not proven until theirs is, and
    /// one that differs sends the whole call back to the program.
    /// </summary>
    internal bool EachCase => IsSafe(_edb) && (!_safe201 || _m.Unmet.Count > 0 || _m.Assumed);

    /// <summary>With <see cref="EachCase"/>, the calls a load case was found the same for that has more than zeros in it.</summary>
    private readonly HashSet<string> _shown = new(StringComparer.Ordinal);

    /// <summary>
    /// Whether a call may be shown at all. With <see cref="EachCase"/> only once one load case of it was found the
    /// program's own, and not one of nothing but zeros: those are the same however they are worked out. What is shown while
    /// SAFE is still busy (<see cref="EarlyResults"/>) says that it is not proven, and gives way to what was held against SAFE.
    /// </summary>
    internal bool Shows(string call) { if (!EachCase || _early) return true; lock (_lock) return _shown.Contains(call); }

    /// <summary>How the shells are worked out where the evidence does not say: SAFE's own numbers choose (<see cref="Prove"/>).</summary>
    private (bool Ties, ThickPlate.Way Thick) _way;

    /// <summary>The flattest shell elements, the flattest first.</summary>
    internal bool Sap => _sap;
    private readonly List<string> _flat;

    /// <summary>The sine of a shell element's flattest corner (0 or 180 degrees give 0).</summary>
    private static double Corner(SolvedMembers m, int[] joints)
    {
        var least = 1.0;
        for (int i = 0, n = joints.Length; i < n; i++)
        {
            double Side(int to, int axis) => m.Xyz[3 * joints[to % n] + axis] - m.Xyz[3 * joints[i] + axis];
            double ax = Side(i + 1, 0), ay = Side(i + 1, 1), az = Side(i + 1, 2), bx = Side(i + n - 1, 0), by = Side(i + n - 1, 1), bz = Side(i + n - 1, 2);
            double cx = ay * bz - az * by, cy = az * bx - ax * bz, cz = ax * by - ay * bx, sides = Math.Sqrt((ax * ax + ay * ay + az * az) * (bx * bx + by * by + bz * bz));
            least = Math.Min(least, sides > 0 ? Math.Sqrt(cx * cx + cy * cy + cz * cz) / sides : 0);
        }
        return least;
    }

    // ---- made by the run, and read back by the Engine ----

    /// <summary>The run's: the analysed model's files read, with each load case's loads asked of the program; null with why.</summary>
    internal static SolvedResults? Make(ICsiLink link, string edb, string folder, IReadOnlyList<string> cases, out string? why)
    {
        var loads = new Dictionary<string, List<(string, double)>?>(StringComparer.Ordinal);
        foreach (var c in cases) loads[c] = LoadsOf(link, c);
        var info = link.Info();
        var made = Open(edb, folder, cases, loads, info.Force, info.Length, out why);
        made?.AskReleases(link);
        made?.AskNonlinear(link);
        return made;
    }

    /// <summary>The twelve end springs of each frame that has releases, by its name, in the files' own units (<see cref="SolvedMembers.Frame.Springs"/>).</summary>
    private Dictionary<string, double[]> _releases = new(StringComparer.Ordinal);

    /// <summary>How long the run asks the program for the releases of its frames; the elements not asked for by then stay with the program.</summary>
    internal static TimeSpan ReleaseTime { get; set; } = TimeSpan.FromSeconds(20);

    /// <summary>
    /// The end releases and partial fixity of the frames whose elements say they have some, asked of the program frame by
    /// frame: the analysis file's own way of writing them has not been seen (Ahmed 2026-12-30). Its three programs give them alike.
    /// </summary>
    private void AskReleases(ICsiLink link)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        // a piece "12-3" is of frame "12"; a frame that is not cut, with a dash in its own name, is asked for by it when there is no such frame
        foreach (var names in _m.Frames.Where(f => f.Frame.Let).GroupBy(f => f.Frame.Name.LastIndexOf('-') is > 0 and var dash ? f.Frame.Name[..dash] : f.Frame.Name, f => f.Frame.Name))
        {
            if (watch.Elapsed > ReleaseTime) break;
            JsonObject? Ask(string n) => CsiTools.Try(link, "read a frame's releases", "FrameObj.GetReleases", CsiTools.D(("Name", n)));
            JsonObject? got;
            var name = names.Key;
            try { got = Ask(name); if (got is null && names.Count() == 1 && names.First() != name) got = Ask(name = names.First()); }
            catch (Exception ex) when (ex is InvalidOperationException or System.Reflection.TargetInvocationException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { break; }
            if (got is null) continue;
            var springs = new double[12];
            var whole = true;
            for (var end = 0; end < 2 && whole; end++)
            {
                var let = CsiTools.Names(got, end == 0 ? "II" : "JJ");
                var stiff = (ApiCall.Value(got, end == 0 ? "StartValue" : "EndValue") as JsonArray ?? []).Select(ApiCall.Number).ToList();
                if (let.Count < 6 || stiff.Count < 6) { whole = false; break; }
                // a spring along the member is force over length, one about it force times length: into the files' units
                for (var k = 0; k < 6; k++) springs[6 * end + k] = !let[k].Equals("true", StringComparison.OrdinalIgnoreCase) ? double.PositiveInfinity : k < 3 ? stiff[k] * _length / _force : stiff[k] / (_force * _length);
            }
            if (whole) _releases[name] = springs;
        }
        if (_releases.Count > 0) _m.GiveReleases(n => _releases.GetValueOrDefault(n));
    }

    /// <summary>
    /// The same while the program is still busy after its analysis, so nothing is asked of it: the load cases, their loads
    /// and the units are the model's own (<see cref="EarlyResults"/>).
    /// </summary>
    internal static SolvedResults? Early(string edb, string folder, IReadOnlyList<string> cases, Dictionary<string, List<(string, double)>?> loads, string force, string length, out string? why)
    {
        var made = Open(edb, folder, cases, loads, force, length, out why);
        if (made is not null) made._early = true;
        return made;
    }

    internal static SolvedResults? Open(string edb, string folder, IReadOnlyList<string> cases, Dictionary<string, List<(string, double)>?> loads, string force, string length, out string? why)
    {
        var y = YJointResults.Open(edb, out why);
        if (y is null) return null;
        try
        {
            if (Size(y.Units.Force, Forces) is not { } f || Size(force, Forces) is not { } pf || Size(y.Units.Length, Lengths) is not { } l || Size(length, Lengths) is not { } pl)
            { why = $"units {y.Units.Force}, {y.Units.Length} and {force}, {length} are not known"; return null; }
            var m = y.Members;
            var made = new SolvedResults(y, m, folder, cases, loads, f == pf ? 1 : f / pf, l == pl ? 1 : l / pl) { _edb = edb };
            return made;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { why = ex.Message; return null; }
        finally { y.Dispose(); } // its files are opened again when a load case is read, so they are never held
    }

    private static readonly Dictionary<string, double> Forces = new(StringComparer.OrdinalIgnoreCase) { ["N"] = 1, ["kN"] = 1000, ["kgf"] = 9.80665, ["tonf"] = 9806.65, ["lb"] = 4.4482216152605, ["kip"] = 4448.2216152605 };
    private static readonly Dictionary<string, double> Lengths = new(StringComparer.OrdinalIgnoreCase) { ["m"] = 1, ["mm"] = 0.001, ["cm"] = 0.01, ["micron"] = 1e-6, ["in"] = 0.0254, ["inch"] = 0.0254, ["ft"] = 0.3048 };
    /// <summary>What one unit of the files' force and length is in the units shown; null for units not known.</summary>
    internal static (double Force, double Length)? Times(string force, string shownForce, string length, string shownLength) =>
        Size(force, Forces) is { } f && Size(shownForce, Forces) is { } sf && Size(length, Lengths) is { } l && Size(shownLength, Lengths) is { } sl ? (f == sf ? 1 : f / sf, l == sl ? 1 : l / sl) : null;

    /// <summary>What one unit of the result files' length is in the unit shown.</summary>
    internal static double? LengthOf(string edb, string shown)
    {
        using var y = YJointResults.Open(edb, out _);
        return y is null ? null : Times(y.Units.Force, y.Units.Force, y.Units.Length, shown)?.Length;
    }

    private static double? Size(string unit, Dictionary<string, double> of) => of.TryGetValue(unit.Trim(), out var v) ? v : null;

    /// <summary>A linear static case's load patterns and factors; null when it is another kind or loads something else (an acceleration).</summary>
    private static List<(string, double)>? LoadsOf(ICsiLink link, string loadCase)
    {
        JsonObject? got;
        try { got = CsiTools.Try(link, "read a case's loads", "LoadCases.StaticLinear.GetLoads", CsiTools.D(("Name", loadCase))); }
        catch (Exception ex) when (ex is InvalidOperationException or System.Reflection.TargetInvocationException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { return null; }
        if (got is null) return null;
        List<string> types = CsiTools.Names(got, "LoadType"), names = CsiTools.Names(got, "LoadName");
        var factors = (ApiCall.Value(got, "SF") as JsonArray ?? []).Select(ApiCall.Number).ToList();
        if (names.Count == 0 || types.Count != names.Count || factors.Count != names.Count || factors.Any(double.IsNaN) || types.Any(t => !t.Equals("Load", StringComparison.OrdinalIgnoreCase))) return null;
        return names.Zip(factors).ToList();
    }

    internal void Save()
    {
        lock (_lock)
        {
            var cases = new JsonObject();
            foreach (var (c, l) in _loads) cases[c] = l is null ? null : new JsonArray(l.Select(x => (JsonNode)new JsonArray(x.Pattern, x.Factor)).ToArray());
            var calls = new JsonObject();
            foreach (var (c, s) in _calls)
                calls[c] = new JsonObject
                {
                    ["classes"] = new JsonObject(s.Select(x => KeyValuePair.Create(x.Key, (JsonNode?)x.Value))),
                    ["rest"] = new JsonArray(_rest.GetValueOrDefault(c, []).Select(e => (JsonNode)e).ToArray()), ["settled"] = new JsonArray(_settled.GetValueOrDefault(c, []).Select(e => (JsonNode)e).ToArray()), ["by_object"] = _byObject.Contains(c), ["differ"] = _differ.GetValueOrDefault(c), ["times"] = _times.GetValueOrDefault(c, 1), ["shown"] = _shown.Contains(c),
                };
            var o = new JsonObject { ["version"] = Version, ["model"] = Path.GetFileName(_edb), ["force"] = _force, ["length"] = _length, ["cases"] = cases, ["calls"] = calls, ["ties"] = _way.Ties, ["thick"] = (int)_way.Thick, ["early"] = _early };
            // -1 for an end that is fixed: JSON has no word for endless
            if (_spectra.Count > 0) o["spectra"] = SpectraJson();
            if (_steps.Count > 0) o["histories"] = TimesJson();
            if (_stepLoads.Count > 0) o["step_loads"] = StepLoadsJson();
            if (_nonlinearRows != default) o["nonlinear_rows"] = new JsonArray(_nonlinearRows.Static, _nonlinearRows.Direct);
            if (_bendsKnown) o["bends"] = new JsonArray(_bends.Select(b => (JsonNode)b).ToArray());
            if (_releases.Count > 0) o["releases"] = new JsonObject(_releases.Select(x => KeyValuePair.Create(x.Key, (JsonNode?)new JsonArray(x.Value.Select(v => (JsonNode)(double.IsPositiveInfinity(v) ? -1 : v)).ToArray()))));
            var file = Path.Combine(_folder, FileName);
            File.WriteAllText(file + ".part", o.ToJsonString());
            NumericResults.MoveIn(file + ".part", file);
            _written = File.GetLastWriteTimeUtc(file);
            _of = this;
        }
    }

    // The folder shown last: opening the files of a large model takes about a second, a load case from them a fraction.
    private static SolvedResults? _of;
    private DateTime _written;
    private static readonly object Shown = new();

    /// <summary>What a results folder's calls are worked out from; null when it has none, or its files are gone.</summary>
    internal static SolvedResults? Of(string folder)
    {
        lock (Shown)
        {
            var file = Path.Combine(folder, FileName);
            try
            {
                if (!File.Exists(file)) return null;
                var at = File.GetLastWriteTimeUtc(file);
                if (_of is { } had && had._written == at && string.Equals(Path.GetFullPath(had._folder), Path.GetFullPath(folder), StringComparison.OrdinalIgnoreCase)) return had;
                var o = JsonNode.Parse(NumericResults.ReadShared(file))!;
                if (o["version"]?.GetValue<int>() != Version) return null;
                var loads = (o["cases"] as JsonObject ?? []).ToDictionary(c => c.Key, c => (c.Value as JsonArray)?.Select(x => (x![0]!.GetValue<string>(), x[1]!.GetValue<double>())).ToList(), StringComparer.Ordinal);
                // beside the results folder, where the run left the analysed copy
                var edb = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(folder))!, o["model"]!.GetValue<string>());
                if (Open(edb, folder, NumericResults.Index(folder)?.Cases.Where(loads.ContainsKey).ToList() ?? [.. loads.Keys], loads, "N", "m", out _) is not { } made) return null;
                made = new SolvedResults(made._y, made._m, folder, made._cases, loads, o["force"]!.GetValue<double>(), o["length"]!.GetValue<double>()) { _edb = edb, _written = at, _early = o["early"]?.GetValue<bool>() == true };
                made._way = (o["ties"]?.GetValue<bool>() ?? made._way.Ties, (ThickPlate.Way)(o["thick"]?.GetValue<int>() ?? 0));
                made.Give(SpectraFrom(o["spectra"] as JsonObject), TimesFrom(o["histories"] as JsonObject), StepLoadsFrom(o["step_loads"] as JsonObject), (o["bends"] as JsonArray)?.Select(b => b!.GetValue<string>()).ToList());
                if (o["nonlinear_rows"] is JsonArray { Count: 2 } rows) made._nonlinearRows = (rows[0]!.GetValue<int>(), rows[1]!.GetValue<int>());
                if (o["releases"] is JsonObject { Count: > 0 } releases)
                {
                    made._releases = releases.ToDictionary(x => x.Key, x => ((JsonArray)x.Value!).Select(v => v!.GetValue<double>() is var s && s < 0 ? double.PositiveInfinity : s).ToArray(), StringComparer.Ordinal);
                    made._m.GiveReleases(n => made._releases.GetValueOrDefault(n));
                }
                foreach (var (call, v) in o["calls"] as JsonObject ?? [])
                {
                    made._calls[call] = (v!["classes"] as JsonObject ?? []).ToDictionary(x => x.Key, x => x.Value!.GetValue<string>(), StringComparer.Ordinal);
                    if (v["rest"] is JsonArray { Count: > 0 } rest) made._rest[call] = rest.Select(x => x!.GetValue<string>()).ToList();
                    if (v["settled"] is JsonArray { Count: > 0 } settled) { made._settled[call] = settled.Select(x => x!.GetValue<string>()).ToList(); if (v["rest"] is not JsonArray { Count: > 0 }) made._rest.Remove(call); }
                    if (v["times"]?.GetValue<double>() is { } times && times != 1) made._times[call] = times;
                    if (v["differ"]?.GetValue<string>() is { } said) made._differ[call] = said;
                    if (v["shown"]?.GetValue<bool>() == true) made._shown.Add(call);
                    if (v["by_object"]?.GetValue<bool>() == true) made._byObject.Add(call); else made._byObject.Remove(call);
                }
                return _of = made;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException or NullReferenceException or FormatException) { return null; }
        }
    }

    // ---- what can be worked out ----

    /// <summary>
    /// The class a load case is checked by, for a call: its kind, and with <see cref="EachCase"/> its own name too; null
    /// when the call does not come this way for it. A frame's point loads make a class of their own: a load case
    /// without one says nothing of them.
    /// </summary>
    internal string? ClassOf(string call, string loadCase) => KindOf(call, loadCase) is not { } kind ? null : kind == ModesOf ? kind : EachCase || kind is Spectral or Historic or Kept ? $"{kind}: {loadCase}" : HasPoints(call, loadCase) ? kind + PointsOf : kind;

    internal const string PointsOf = " with point loads";

    private bool HasPoints(string call, string loadCase) => _pointPatterns.Count > 0 && call.StartsWith("Frame", StringComparison.Ordinal) && _y.Case(loadCase) is { } c
        && Enumerable.Range(0, c.Steps).Any(s => Factors(loadCase, c, s) is { } z && _pointPatterns.Any(p => z[p] != 0));

    /// <summary>What kind of load case it is for a call (plain, temperature, steps, modes); null when the call does not come this way for it.</summary>
    /// <summary>A linear static load case of one step; and the modes.</summary>
    internal bool OneStep(string loadCase) => _y.Case(loadCase) is { HasResults: true, Kind: RunCaseKind.LinearStatic, Steps: 1 };
    internal bool IsModes(string loadCase) => _y.Case(loadCase) is { HasResults: true, Kind: RunCaseKind.Modal };

    /// <summary>A linear static load case of several steps (a wind of 12 directions), whose steps are each in the files.</summary>
    internal bool IsSteps(string loadCase) => _y.Case(loadCase) is { HasResults: true, Kind: RunCaseKind.LinearMultiStep };

    private Dictionary<string, int>? _jointAt;

    /// <summary>A joint's place in what <see cref="EachStep"/> gives; -1 for none of that name.</summary>
    internal int JointAt(string name)
    {
        lock (_lock)
        {
            if (_jointAt is null) { _jointAt = new(StringComparer.Ordinal); for (var i = 0; i < _m.JointNames.Count; i++) _jointAt.TryAdd(_m.JointNames[i].Trim(), i); }
            return _jointAt.GetValueOrDefault(name, -1);
        }
    }

    /// <summary>Gives the joint displacements of each step of a load case in turn, by the joints' places, in the results' units.</summary>
    internal void EachStep(string loadCase, Action<double[][]> use)
    {
        var c = _y.Case(loadCase) ?? throw new IOException($"{loadCase} is not in the program's result files");
        try
        {
            for (var s = 0; s < c.Steps; s++)
            {
                var u = Joints("JointDispl", c, s);
                if (_length != 1) foreach (var j in u) for (var k = 0; k < 3; k++) j[k] *= _length;
                use(u);
            }
        }
        finally { lock (_lock) _y.Dispose(); }
    }

    /// <summary>The analysis model's floors, columns, braces and walls for the table of diaphragm forces: which element is of what is told by its object's name.</summary>
    internal DiaphragmForces Floors(IReadOnlySet<string> floors, IReadOnlySet<string> walls, IReadOnlySet<string> uprights, Func<string, bool>? level = null)
    {
        static HashSet<string> Of(IReadOnlyList<string> elements, bool always, IReadOnlySet<string> objects)
        {
            var named = ObjectsOf(elements, always);
            // the only piece of a frame can have a number behind its name too
            return Enumerable.Range(0, elements.Count).Where(i => objects.Contains(named[i].Trim()) || elements[i].LastIndexOf('-') is > 0 and var cut && objects.Contains(elements[i][..cut])).Select(i => elements[i]).ToHashSet(StringComparer.Ordinal);
        }
        var shells = _m.Shells.Select(x => x.Name).ToList();
        HashSet<string> onFloor = Of(shells, false, floors), onWall = Of(shells, false, walls), up = Of(_m.Frames.Select(f => f.Frame.Name).ToList(), _sap, uprights);
        return new DiaphragmForces(_m, onFloor.Contains, onWall.Contains, up.Contains, level is null ? null : j => level(j.Trim()));
    }

    /// <summary>A joint's name in the analysis model.</summary>
    internal string JointName(int at) => _m.JointNames[at].Trim();

    private const string FrameEnds = "FrameJointForce", ShellCorners = "AreaJointForceShell";

    /// <summary>
    /// Each step's (or mode's) forces at the floors' joints for one load case, as <see cref="DiaphragmForces.Work"/> gives them, in the results' units.
    /// Null when they were all given to <paramref name="use"/>; otherwise why the load case is left to the program. An element the
    /// program's own values are kept for has those.
    /// </summary>
    internal string? FloorForces(DiaphragmForces floors, string loadCase, int most, Action<int, double[]> use)
    {
        if (_y.Case(loadCase) is not { HasResults: true } c) return "it is not in the program's result files";
        foreach (var call in new[] { FrameEnds, ShellCorners })
            if ((call == FrameEnds ? floors.FrameNames : floors.WallNames).Count > 0 && !Has(call, loadCase)) return $"its {(call == FrameEnds ? "frame" : "wall")} forces are not worked out from the displacements";
        var modes = c.Kind == RunCaseKind.Modal;
        var at = _cases.IndexOf(loadCase);
        // the program's own values: each element's rows, the modes' one mode after the other
        var given = new Dictionary<(bool Wall, string Element), List<double[]>>();
        foreach (var (call, needed) in new[] { (FrameEnds, floors.FrameNames), (ShellCorners, floors.WallNames) })
            foreach (var (of, names) in new[] { (OddOf, Odd(call).ToList()), (RestOf, modes ? [] : Rest(call).ToList()) })
            {
                var wanted = names.Intersect(needed, StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);
                if (wanted.Count == 0) continue;
                if (c.Kind == RunCaseKind.LinearMultiStep) { if (of == OddOf) return $"{wanted.Count} of its elements are read from the program, which gives no step by itself"; continue; }
                if (at < 0 || !NumericResults.InFolder(_folder, call + of, at)) { if (of == OddOf) return $"{wanted.Count} of its elements are read from the program, and are not in"; continue; }
                var read = NumericResults.Load(_folder, call + of, at);
                var elm = read.Texts.First(t => t.Name == "Elm").Values;
                var f = Fields[call].Names.Select(n => read.Numbers.First(x => x.Name == n).Values).ToArray();
                for (var i = 0; i < read.Rows; i++)
                    if (wanted.Contains(elm[i].Trim()))
                    {
                        if (!given.TryGetValue((call == ShellCorners, elm[i].Trim()), out var rows)) given[(call == ShellCorners, elm[i].Trim())] = rows = [];
                        rows.Add(f.Select((v, k) => v[i] / Scale(call, k)).ToArray());
                    }
            }
        try
        {
            if (StartOf(c) is not { } from) return "the case it starts from is not in the result files";
            var shells = new SolvedShells(_m, _way.Ties, _way.Thick);
            for (var step = 0; step < Math.Min(c.Steps, most); step++)
            {
                var factors = modes ? new double[_m.Patterns.Count] : Factors(loadCase, c, step);
                if (factors is null) return "its loads are not known";
                if (!floors.Knows(factors)) return "a joint has a load of a kind not read yet";
                var u = Joints("JointDispl", c, step);
                bool Given(bool wall, string name, int count, Span<double> o)
                {
                    if (given.Count == 0 || !given.TryGetValue((wall, name), out var rows) || (step + 1) * count > rows.Count) return false;
                    for (var i = 0; i < count; i++) for (var k = 0; k < 6; k++) o[6 * i + k] = rows[step * count + i][k];
                    return true;
                }
                var v = floors.Work(factors,
                    (e, o) => Given(false, _m.Frames[e].Frame.Name.Trim(), 2, o) || from.Frames.Work(e, u, factors, default, default, o),
                    (e, o) => Given(true, _m.Shells[e].Name.Trim(), _m.Shells[e].Joints.Length, o) || shells.Joints(e, u, from.Start, factors, o, from.On), out var failed);
                if (v is null) return $"element {failed} could not be worked out";
                for (var i = 0; i < v.Length; i++) v[i] *= _force;
                use(step, v);
            }
            return null;
        }
        catch (IOException ex) { return ex.Message; }
        finally { lock (_lock) _y.Dispose(); }
    }

    internal string? KindOf(string call, string loadCase)
    {
        // SAP2000's own stresses and strains of a warmed layered shell are not those its forces come from: a history takes the shell's loads in another way (SolvedMembers.Shell.InHistory,
        // 2027-01-02), and a nonlinear case the warmth of layers it stretches differently in a way not found (RS18 and RS19, 26.3, 2027-01-01)
        if (call is "AreaStressShell" or "AreaStrainShell" && (_y.Case(loadCase)?.Code is 502 or 509 || !_sap && _y.Case(loadCase)?.Code is 505 or 506) && WarmedLayers is (true, var uneven) && (uneven || _y.Case(loadCase)?.Code != 502)) return null;
        if (IsShell(call) && Cracked(loadCase)) return null;
        if (_y.Case(loadCase) is { HasResults: true, Code: 502 or 509 }) return HasEverySteps(call, loadCase) ? Kept : null;
        // rigid in the modes too, and in what is made of them (RS6 and RS8, SAP2000 26.3, 2027-01-01)
        if (_hinged && !IsJoint(call) && !IsShell(call) && (Parts(loadCase)?.Modal ?? HistoryOf(loadCase)?.Modal ?? _y.Case(loadCase)) is not { Kind: RunCaseKind.LinearStatic or RunCaseKind.LinearMultiStep or RunCaseKind.Modal, From: "" }) return null;
        if (Parts(loadCase) is { } spectrum) return IsJoint(call) || StartOf(spectrum.Modal) is not null ? Spectral : null;
        // a nonlinear one's reactions have what its links give, which its modes do not, and its files do not keep how the ground moves
        // SAP2000's element joint forces of one also have the elements' own masses, pushed along (SolvedMasses.cs)
        if (HasOwnMass(call) && HistoryOf(loadCase) is { } own && !OwnMassKnown(own)) return null;
        if (!IsJoint(call) && HistoryOf(loadCase) is { } loaded && !LoadsKnown(call, loaded)) return null;
        if (IsJoint(call) && HistoryOf(loadCase) is { } carried && !MovesKnown(carried)) return null;
        if (HistoryOf(loadCase) is { } history) return IsReaction(call) ? history.Ground is not null && Pushed(_y, history) is not null && OnSupports(history) is not null ? Historic : null : IsJoint(call) || StartOf(history.Modal) is not null ? Historic : null;
        if (_y.Case(loadCase) is not { HasResults: true } c) return null;
        if (IsJoint(call)) return c.Kind switch
        {
            RunCaseKind.LinearStatic when c.Steps == 1 => Plain,
            RunCaseKind.LinearMultiStep => Steps,
            // the program's API gives the first mode only, so that is the one checked, for a SAFE version not proven too
            RunCaseKind.Modal => ModesOf,
            _ => null,
        };
        if (c.Kind == RunCaseKind.Modal) return StartOf(c) is not null ? ModesOf : null;
        if (c.Kind is not (RunCaseKind.LinearStatic or RunCaseKind.LinearMultiStep) || c.Kind == RunCaseKind.LinearStatic && c.Steps != 1) return null;
        for (var s = 0; s < c.Steps; s++) if (Factors(loadCase, c, s) is null) return null;
        if (StartOf(c) is null) return null;
        if (!_sap && Adrift(loadCase, c)) return null; // SAP2000's own numbers are ours there too (RS6, RS8 and RS10, 2027-01-01)
        // a load along a shell's own axes is in its displacements, but not in what is worked out for its joints' forces
        if (call == "AreaJointForceShell" && _pressedPatterns.Count > 0)
            for (var s = 0; s < c.Steps; s++) if (Factors(loadCase, c, s) is { } z && _pressedPatterns.Any(p => z[p] != 0)) return null;
        if (c.Kind == RunCaseKind.LinearMultiStep) return Steps;
        var hot = IsShell(call) ? _heatShellPatterns : _heatFramePatterns;
        return hot.Count > 0 && Factors(loadCase, c, 0) is { } f && hot.Any(p => f[p] != 0) ? Heat : Plain;
    }

    /// <summary>
    /// Whether a load case is modes that wait for the end: those of a frame or shell call, and a large model's joints. They
    /// are worked out from each mode's displacements, and set against the program last of all: ETABS did not come back from them on Ahmed's large model (timed run of
    /// 2026-12-23, FrameJointForce and AreaForceShell for Modal, 3 minutes each), and everything asked after them was lost.
    /// The joints' too on a large model: ETABS gave them at once before a design, and not in 3 minutes after the shear walls
    /// were designed, so that everything asked after them was lost twice (large-5 and large-6 of 2026-12-31). Asked joint by
    /// joint in that same window, ETABS gave all 4,787 joints' 30 modes in 55 seconds.
    /// </summary>
    internal bool MemberModes(string call, string loadCase) => (!IsJoint(call) || LargeJoints) && KindOf(call, loadCase) == ModesOf;

    /// <summary>Whether the model has so many joints that its modes are asked of the program for a few of them only.</summary>
    private bool LargeJoints => _m.JointNames.Count >= SampleFrom;

    /// <summary>Rows of one mode from which a call's modes are set against the program for a few elements, and how many of them.</summary>
    internal static int SampleFrom { get; set; } = 5_000;
    private const int SampleSize = 60;
    /// <summary>Rows of one load case from which the last check takes a wider sample (size of <see cref="Sample"/>) instead of every element.</summary>
    internal static int WideFrom { get; set; } = 200_000;

    /// <summary>
    /// The elements a large model's modes are set against the program for, spread evenly over all of them; empty for a
    /// model small enough to ask for every one. The elements read from the program for the load cases are left out.
    /// </summary>
    internal List<string> Sample(string call, int size = 0)
    {
        var elm = LayoutOf(call).Elm;
        if (IsJoint(call) ? !LargeJoints : elm.Length < SampleFrom) return [];
        List<string> rest;
        lock (_lock) rest = _rest.GetValueOrDefault(call, []);
        List<string> settled;
        lock (_lock) settled = _settled.GetValueOrDefault(call, []);
        var all = elm.Distinct(StringComparer.Ordinal).Except(rest).Except(settled).Except(Odd(call)).ToList();
        if (size > 0) return elm.Length < WideFrom || all.Count < 2 * size ? [] : Enumerable.Range(0, size).Select(i => all[(int)(((long)i * all.Count + all.Count / 2) / size)]).ToList();
        return all.Count <= SampleSize ? all : Enumerable.Range(0, SampleSize).Select(i => all[(int)((long)i * all.Count / SampleSize)]).ToList();
    }

    /// <summary>The most rows a call's modes are given in: a large model's shells have half a million rows a mode.</summary>
    internal static int MostModeRows { get; set; } = 4_000_000;

    /// <summary>How many of the modes a call's rows are given for: every one, or as many of the first as <see cref="MostModeRows"/> holds.</summary>
    private int ModesShown(string call, RunCase c) => IsJoint(call) ? c.Steps : Math.Clamp(MostModeRows / Math.Max(1, LayoutOf(call).Elm.Length), 1, c.Steps);

    /// <summary>Whether a call's rows for a load case are worked out here (proven, or still to be).</summary>
    internal bool Has(string call, string loadCase)
    {
        lock (_lock) return _calls.TryGetValue(call, out var classes) && ClassOf(call, loadCase) is { } k && classes.GetValueOrDefault(k) is Waiting or Proven;
    }

    /// <summary>What to say beside a load case's worked out rows: that they are not proven yet; null once they are.</summary>
    internal string? Unproven(string call, string loadCase, bool oneMode = false)
    {
        if (MemberModes(call, loadCase)) return UnprovenModes(call, loadCase, oneMode);
        return UnprovenOf(call, loadCase) is var said && OddLeft(call, loadCase) is { } left ? said is null ? left : said + "; " + left : said;
    }

    /// <summary>What to say beside one step of a load case of several: what is said of the load case, and the elements that have only its largest and smallest.</summary>
    internal string? UnprovenStep(string call, string loadCase)
    {
        var said = UnprovenOf(call, loadCase);
        lock (_lock) if (said is null && _rest.GetValueOrDefault(call) is { Count: > 0 } rest) said = $"{rest.Count} very flat element{(rest.Count == 1 ? "" : "s")} can differ from the program's in the last digits";
        var left = Odd(call) is { Count: > 0 } odd ? $"{odd.Count:N0} elements ({OddWhy(call)}) are not in it step by step, only with their largest and smallest values" : null;
        return said is null ? left : left is null ? said : said + "; " + left;
    }

    private string? UnprovenOf(string call, string loadCase)
    {
        lock (_lock)
        {
            if (_calls.TryGetValue(call, out var classes) && ClassOf(call, loadCase) is { } k && classes.GetValueOrDefault(k) == Waiting)
                return "not proven yet (worked out from the program's own displacements; the run sets it against the program's values next)";
            if (_differ.GetValueOrDefault(call) is { } said) return said;
            return _rest.GetValueOrDefault(call) is { Count: > 0 } rest && !HasRest(call) ? $"{rest.Count} very flat element{(rest.Count == 1 ? "" : "s")} not proven yet (the run reads them from the program next)" : null;
        }
    }

    /// <summary>What to say beside the modes of a frame or shell call: whether they are proven, the flat elements, and the modes left out.</summary>
    private string? UnprovenModes(string call, string loadCase, bool oneMode)
    {
        var said = new List<string>();
        lock (_lock)
        {
            if (_calls.TryGetValue(call, out var classes) && classes.GetValueOrDefault(ModesOf) == Waiting)
                said.Add("not proven (worked out from the modes' own displacements; the run asks the program for them last, and a large model's may not come back)");
            if (_rest.GetValueOrDefault(call) is { Count: > 0 } rest) said.Add($"{rest.Count} very flat element{(rest.Count == 1 ? "" : "s")} can differ from the program's in the last digits");
            var c = _y.Case(loadCase)!;
            if (!oneMode && ModesShown(call, c) is var shown && shown < c.Steps) said.Add($"the first {shown} of {c.Steps} modes, as the model is large; a later one is given when it is picked");
        }
        if (OddLeft(call, loadCase) is { } left) said.Add(left);
        return said.Count > 0 ? string.Join("; ", said) : null;
    }

    /// <summary>ETABS's three tables of the mesh, made from the analysis model read here (<see cref="MeshTables"/>); null with why when they can't be.</summary>
    internal Dictionary<string, TableData>? Mesh(IReadOnlyList<(string, double)> levels, TableData? areas, TableData? frames, TableData? joints, string? unit, out string? why) => MeshTables.Of(_m, _length, unit, levels, areas, frames, joints, out why);

    /// <summary>The calls served, those of a class at least.</summary>
    internal IReadOnlyList<string> Calls { get { lock (_lock) return _calls.Where(c => c.Value.Values.Any(v => v is Waiting or Proven)).Select(c => c.Key).ToList(); } }

    /// <summary>Takes a call when the model has nothing in it that is not worked out here; null, or why it stays with the program.</summary>
    internal string? Take(string call)
    {
        if (!Fields.ContainsKey(call)) return "not a call worked out here";
        lock (_lock) if (_calls.TryGetValue(call, out var had) && had.Values.Any(v => v is Waiting or Proven)) return null; // proven by an earlier run of this same analysis
        if (!IsJoint(call) && Odd(call) is var odd && (odd.Count > MostOdd * (IsShell(call) ? _m.Shells.Count : _m.Frames.Count) || IsShell(call) && _m.Shells.Any(s => s.Why is not null && s.Joints.Length == 0)))
        {
            var why = IsShell(call) ? _m.Shells.Select(s => WhyOf(call, s)).OfType<string>().GroupBy(w => w).OrderByDescending(g => g.Count()).FirstOrDefault() is { } a ? $"{a.Count():N0} shell elements: {a.Key}" : null
                : _m.Frames.Where(f => f.Frame.Why is not null).GroupBy(f => f.Frame.Why!).OrderByDescending(g => g.Count()).FirstOrDefault() is { } b ? $"{b.Count():N0} frame elements: {b.Key}" : null;
            if (why is not null) return why;
        }
        var classes = _cases.Select(c => ClassOf(call, c)).OfType<string>().Distinct().ToDictionary(k => k, _ => Waiting, StringComparer.Ordinal);
        if (classes.Count == 0) return "no load case of a kind worked out here";
        lock (_lock)
        {
            _calls[call] = classes;
            if (IsShell(call) && _flat.Count > 0) _rest[call] = [.. _flat];
        }
        return null;
    }

    // ---- the elements that are not worked out here ----

    /// <summary>The share of a call's elements that may be read from the program while the others are worked out; more, and the whole call is.</summary>
    internal const double MostOdd = 0.5;
    private const string OddOf = " of the other elements";
    private readonly Dictionary<string, HashSet<string>> _odd = [];

    /// <summary>
    /// The elements of a frame or shell call that are not worked out here (end releases, springs, layered shells): only
    /// they are read from the program, selected, in one call for many load cases, and every other element is worked
    /// out. Before 2026-12-30 one such element sent the whole call to the program (Ahmed: "check things for remaining results").
    /// </summary>
    internal IReadOnlySet<string> Odd(string call)
    {
        if (IsJoint(call)) return new HashSet<string>();
        lock (_lock)
        {
            var kind = IsShell(call) ? call : "";
            if (!_odd.TryGetValue(kind, out var odd))
                _odd[kind] = odd = (IsShell(call) ? _m.Shells.Where(s => WhyOf(call, s) is not null).Select(s => s.Name) : _m.Frames.Where(f => f.Frame.Why is not null).Select(f => f.Frame.Name)).ToHashSet(StringComparer.Ordinal);
            return odd;
        }
    }

    /// <summary>Why a shell is not worked out for a call. A layered one's forces, stresses and strains at its two faces are SAP2000's own (RS17 and RS18, 26.3, 2027-01-01).</summary>
    private string? WhyOf(string call, SolvedMembers.Shell s) => s.Why
        // a layer that goes along its material's curve, or is idle: SAP2000 Plus and Basic take it as a straight one in every case, nonlinear ones too (RS19, 2027-01-01);
        // what a higher licence makes of it in a nonlinear case was not seen
        ?? (Curves && _m.HasCurved(s) ? "layers along a curve or idle, in a nonlinear case of a licence above Plus" : null)
        ?? (call is "AreaStressShell" or "AreaStrainShell" && _ribs.TryGetValue(_m.ShellSections[s.Section].Name, out var axes) && (axes is null || !_sap && (_safe ??= Wrote(_y.BasePath + ".LOG", "SAFE")) == true) ? "a ribbed or waffle slab, whose stresses are not a plain shell's" : null)
        // (nothing says how one bends that no moment goes with: SAP2000 lists rotations' rest there, RS22's ZBa, 26.3, 2027-01-01)
        ?? (call == "AreaStrainShell" && _m.ShellSections[s.Section] is { Thick: true, Layered: false, Modifiers: [_, _, _, 0, 0, 0] } ? "a thick shell with no bending stiffness" : null);

    /// <summary>Whether SAFE wrote the results: its own stresses of a ribbed slab have not been seen.</summary>
    private bool? _safe;

    /// <summary>Whether a layered shell of the model is warmed, and one whose layers warmth stretches differently.</summary>
    private (bool Any, bool Uneven) WarmedLayers => _warmed ??= _m.Shells.Select(_m.WarmLayers).Aggregate((false, false), (a, b) => (a.Item1 || b.Warmed, a.Item2 || b.Uneven));
    private (bool, bool)? _warmed;

    /// <summary>Whether a layer can follow its material's curve in this run: one of its cases is nonlinear, and the licence that ran it, which its log names, is above Plus.</summary>
    private bool Curves => _curves ??= _cases.Any(c => _y.Case(c) is { Code: 502 or 509 }) && !Wrote(_y.BasePath + ".LOG", "SAP2000", " Plus ") && !Wrote(_y.BasePath + ".LOG", "SAP2000", " Basic ");
    private bool? _curves;

    /// <summary>What most of those elements have that is not worked out here, in words.</summary>
    internal string OddWhy(string call) =>
        (IsShell(call) ? _m.Shells.Select(s => WhyOf(call, s)) : _m.Frames.Select(f => f.Frame.Why)).OfType<string>().GroupBy(w => w).OrderByDescending(g => g.Count()).First().Key;

    /// <summary>The objects those elements are parts of, which are selected in the program.</summary>
    internal IReadOnlyList<string> OddObjects(string call)
    {
        var odd = Odd(call);
        var l = LayoutOf(call);
        return l.Parts.Where(p => odd.Contains(l.Elm[p.From])).Select(p => l.Obj[p.From]).Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>Whether the program's rows of those elements are in the folder for a load case, or there are none.</summary>
    internal bool HasOdd(string call, int at) => Odd(call).Count == 0 || at >= 0 && NumericResults.InFolder(_folder, call + OddOf, at);

    /// <summary>Keeps the program's rows of those elements for one load case; false when it did not give them all by name.</summary>
    internal bool KeepOdd(string call, int at, NumericResults.Read read)
    {
        var odd = Odd(call);
        if (read.Texts.FirstOrDefault(t => t.Name == "Elm").Values is not { } elm || Fields[call].Names.Any(n => read.Numbers.All(x => x.Name != n))) return false;
        var rows = Enumerable.Range(0, Math.Min(read.Rows, elm.Length)).Where(i => odd.Contains(elm[i].Trim())).ToList();
        if (rows.Select(i => elm[i].Trim()).Distinct(StringComparer.Ordinal).Count() != odd.Count) return false;
        var part = NumericResults.Pick(read, rows);
        var times = Times(call);
        var kept = new NumericResults.Read { Rows = part.Rows, Nonlinear = part.Nonlinear };
        kept.Texts.Add(("Elm", part.Texts.First(t => t.Name == "Elm").Values.Select(e => e.Trim()).ToArray()));
        foreach (var name in Fields[call].Names)
            kept.Numbers.Add((name, part.Numbers.First(n => n.Name == name).Values.Take(part.Rows).Select(v => times == 1 || name.Contains("Angle", StringComparison.Ordinal) ? v : v / times).ToArray()));
        // a modal case's: every mode of every element, each mode's rows together; else none is kept, as a part of them would look whole
        if (MemberModes(call, _cases[at]))
        {
            if (part.Numbers.FirstOrDefault(n => n.Name == "StepNum").Values is not { } step) return false;
            step = step.Take(part.Rows).ToArray();
            var have = Enumerable.Range(0, part.Rows).Select(i => (kept.Texts[0].Values[i], step[i])).Distinct().Count();
            if (have != odd.Count * _y.Case(_cases[at])!.Steps) return false;
            kept.Numbers.Add(("StepNum", step));
            kept = NumericResults.Pick(kept, Enumerable.Range(0, kept.Rows).OrderBy(i => step[i]).ToList());
        }
        NumericResults.Keep(_folder, call + OddOf, at, kept);
        return true;
    }

    /// <summary>What is said while those elements are left out of a load case's rows; null when they are in it.</summary>
    private string? OddLeft(string call, string loadCase) => IsJoint(call) || HasOdd(call, _cases.IndexOf(loadCase)) ? null
        : $"{Odd(call).Count:N0} elements are not in it ({OddWhy(call)}){(MemberModes(call, loadCase) ? "" : "; the run reads them from the program next")}";

    /// <summary>Rows without those elements'. Strains the program gives without names are held to the worked out rows, which are as many.</summary>
    private static NumericResults.Read Without(NumericResults.Read read, NumericResults.Read named, IReadOnlySet<string> odd)
    {
        if (odd.Count == 0) return read;
        var elm = read.Texts.FirstOrDefault(t => t.Name == "Elm").Values is { } own && own.Any(e => !string.IsNullOrEmpty(e)) ? own : named.Rows == read.Rows ? named.Texts.First(t => t.Name == "Elm").Values : null;
        return elm is null ? read : NumericResults.Pick(read, Enumerable.Range(0, read.Rows).Where(i => !odd.Contains(elm[i].Trim())).ToList());
    }

    private readonly Dictionary<string, bool> _adrift = new(StringComparer.Ordinal);

    /// <summary>
    /// Whether a part of the model that nothing holds has gone off in this load case: a joint is 100 times the model's size away or more. Forces are differences of
    /// such movements, so no two ways of taking them give the same number, and the program's own are shown (XM1WB, XM3SB and XM34SB of RX7L, which ETABS 23.2 moved
    /// 1E11 m and called unstable, 2027-01-01).
    /// </summary>
    private bool Adrift(string loadCase, RunCase c)
    {
        lock (_lock)
        {
            if (_adrift.TryGetValue(loadCase, out var had)) return had;
            double least = double.MaxValue, most = double.MinValue;
            foreach (var x in _m.Xyz) { least = Math.Min(least, x); most = Math.Max(most, x); }
            var far = 100 * (most - least);
            try { return _adrift[loadCase] = Enumerable.Range(0, c.Steps).Any(s => _y.GetDisplacements(c, s)?.Any(j => Math.Abs(j[0]) > far || Math.Abs(j[1]) > far || Math.Abs(j[2]) > far) == true); }
            finally { _y.Dispose(); }
        }
    }

    private readonly Dictionary<string, bool> _moves = new(StringComparer.Ordinal);

    /// <summary>Whether a load case moves any joint.</summary>
    internal bool Moves(string loadCase)
    {
        lock (_lock)
        {
            if (_moves.TryGetValue(loadCase, out var had)) return had;
            if (_spectra.ContainsKey(loadCase) || HistoryOf(loadCase) is not null) return true; // a class of its own, so there is no other to take
            var c = _y.Case(loadCase)!;
            try { return _moves[loadCase] = Enumerable.Range(0, c.Steps).Any(s => _y.GetDisplacements(c, s)?.Any(j => j.Any(x => x != 0)) == true); }
            finally { _y.Dispose(); }
        }
    }

    /// <summary>The load case each class of a call is checked on: the first of its class that moves the model.</summary>
    internal IEnumerable<(string Class, string Kind, int Case)> Checks(string call)
    {
        List<string> todo;
        lock (_lock) todo = _calls.TryGetValue(call, out var c) ? c.Where(x => x.Value == Waiting).Select(x => x.Key).ToList() : [];
        foreach (var k in todo)
        {
            var of = Enumerable.Range(0, _cases.Count).Where(i => ClassOf(call, _cases[i]) == k).ToList();
            // zeros are the same however they are worked out: a load case with nothing in it proves nothing of the others
            if (of.Count == 0) continue;
            var at = of.Count == 1 ? of[0] : of.FirstOrDefault(i => Moves(_cases[i]), of[0]);
            yield return (k, KindOf(call, _cases[at])!, at);
        }
    }

    /// <summary>A load case of each kind the call is worked out for, one that moves the model where there is one, as <see cref="Checks"/> takes them while they wait.</summary>
    internal List<string> OneOfEach(string call) => [.. _cases.Where(x => Has(call, x) && !MemberModes(call, x)).GroupBy(x => ClassOf(call, x), StringComparer.Ordinal).Select(g => g.FirstOrDefault(Moves, g.First()))];

    /// <summary>Whether a call has a plain load case worked out, which its rows are laid out from.</summary>
    internal bool HasPlain(string call) { lock (_lock) return _calls.TryGetValue(call, out var c) && _cases.Any(x => KindOf(call, x) == Plain && c.GetValueOrDefault(ClassOf(call, x)!) is Waiting or Proven); }

    /// <summary>
    /// The factor of each load pattern of the analysis model in one step of a load case; null when it cannot be told.
    /// A pattern with steps (a wind of 12 directions) is in the files as "Wind(1/12)" to "Wind(12/12)".
    /// </summary>
    private double[]? Factors(string loadCase, RunCase c, int step)
    {
        var stepped = _stepLoads.GetValueOrDefault(loadCase);
        if ((stepped is null ? _loads.GetValueOrDefault(loadCase) : LoadsAt(stepped, step)) is not { } loads) return null;
        var f = new double[_m.Patterns.Count];
        // the files keep 32 characters of a name: two that start alike cannot be told apart
        int Find(string name) { var hits = Enumerable.Range(0, _m.Patterns.Count).Where(i => string.Equals(_m.Patterns[i], name.Trim(), StringComparison.OrdinalIgnoreCase)).Take(2).ToList(); return hits.Count == 1 && name.Trim().Length <= 32 ? hits[0] : -1; }
        // a pattern of several steps of its own is there under other names: when it acts is not known, also where a range leaves it out
        if (stepped?.Exists(l => Find(l.Pattern) < 0) == true) return null;
        foreach (var (pattern, factor) in loads)
        {
            int at;
            if (c.Kind == RunCaseKind.LinearMultiStep && stepped is null)
            {
                if (loads.Count != 1) return null;
                at = Find(string.Create(CultureInfo.InvariantCulture, $"{pattern.Trim()}({step + 1}/{c.Steps})"));
            }
            else at = Find(pattern);
            if (at < 0) return null;
            f[at] += factor;
        }
        return f;
    }

    /// <summary>The frames with the axial forces of the P-delta case a load case starts from, and that case's displacements; null when it cannot be told.</summary>
    /// <remarks>Where P-delta begins only after other nonlinear cases, a frame is bent by what its axial force grew by since and a tie leans by what its joints moved since
    /// (Grown), while a shell is bent by all that the start moved: as the steps of that nonlinear case itself (case LPN of ES4, 2027-01-01).</remarks>
    private (SolvedFrames Frames, double[][]? Start, double[][]? Grown, double[]? On)? StartOf(RunCase c)
    {
        // The case's record in the .Y index: its name, then the case it starts from, 128 characters each.
        var from = c.From;
        lock (_lock)
        {
            if (_starts.TryGetValue(from, out var had)) return had;
            if (from.Length == 0) return _starts[from] = (new SolvedFrames(_m), null, null, null);
            if (_y.Case(from) is not { Kind: RunCaseKind.NonlinearStatic, HasResults: true } start || (_m.Frames.Count == 0 ? _bends.Contains(from + Far) : !_y.HasFrameForces(start))) return null;
            // without P-delta nothing it holds pulls sideways: the case is as one that starts from nothing (LU and MU of SAP2000 26.3's RS19, 2027-01-01)
            // only a case the model names and says so of: the program's own P-delta start is in no list, and where nothing was told every start pulls, as before
            if (_bendsKnown && _cases.FirstOrDefault(x => _y.Case(x) == start) is { } named && !_bends.Contains(named)) return _starts[from] = (new SolvedFrames(_m), null, null, null);
            var ends = _m.Frames.Count == 0 ? [] : _y.GetFrameEndForces(start, start.Steps - 1);
            var u = _y.GetDisplacements(start, start.Steps - 1);
            if (ends is null || u is null) return null;
            var on = _y.StepFactors(start)?[start.Steps - 1]; // its loads: what they put inside a frame or a shell is no pull of its ends
            var axial = SolvedFrames.Pulls(_m, ends, on);
            if (start.After.Length == 0) return _starts[from] = (new SolvedFrames(_m, axial) { Leant = true }, u, u, on);
            // one that goes on from another: only with P-delta of its own, and where its own steps are what the program kept
            if (NonlinearOf(c.From) is not { Geometric: true } goes || !MostAre(goes)) return null;
            if (goes.From is not { } before) return _starts[from] = (new SolvedFrames(_m, axial) { Leant = true }, u, u, on);
            return _starts[from] = (new SolvedFrames(_m, [.. axial.Select((a, k) => a - before.Axial[k])]) { Leant = true }, u, Since(u, before.Moved), on);
        }
    }

    // ---- the rows ----

    /// <summary>The rows of one value a call has, in the API's order: objects, elements, joints, and stations as the program lists them.</summary>
    private sealed class Layout
    {
        public string[] Obj = [], Elm = [], Point = [];
        public double[] ObjSta = [], ElmSta = [];
        /// <summary>Each element's rows: its place in the model's frames, shells or joints, its first row and their count.</summary>
        public List<(int At, int From, int Count)> Parts = [];
    }

    private readonly Dictionary<string, Layout> _layouts = new(StringComparer.Ordinal);

    /// <summary>
    /// A call's rows. The shells' are in the file's own order. The frames' and joints' come from the check case the
    /// program gave (its stations are its own choice), kept in the folder.
    /// </summary>
    private Layout LayoutOf(string call)
    {
        lock (_lock)
        {
            if (_layouts.TryGetValue(call, out var had)) return had;
            var l = new Layout();
            if (call == Soil)
            {
                foreach (var (joint, _) in (_grounds ??= Grounds()).Where(g => _m.JointNames[g.Joint].TrimStart().StartsWith('~'))) l.Parts.Add((joint, l.Parts.Count, 1));
                l.Obj = l.Elm = l.Parts.Select(p => _m.JointNames[p.At].Trim()).ToArray();
            }
            else if (IsShell(call))
            {
                var rows = _m.Shells.Sum(s => s.Joints.Length);
                l.Obj = new string[rows]; l.Elm = new string[rows]; l.Point = new string[rows];
                var r = 0;
                var objects = ObjectsOf(_m.Shells.Select(s => s.Name).ToList(), always: false);
                for (var k = 0; k < _m.Shells.Count; k++)
                {
                    var s = _m.Shells[k];
                    var obj = objects[k];
                    l.Parts.Add((k, r, s.Joints.Length));
                    foreach (var j in s.Joints) { l.Obj[r] = obj; l.Elm[r] = s.Name; l.Point[r++] = _m.JointNames[j]; }
                }
            }
            else if (_early && !Enumerable.Range(0, _cases.Count).Any(i => NumericResults.InFolder(_folder, call, i))) OwnLayout(call, l);
            else
            {
                // Only a linear static case of one step is plain. A nonlinear case's own kind asks for this layout, round and round, and that closed the program
                // after a Run of a model whose first such case came before a plain one (RMEC on the PC, 2027-01-01).
                var plain = Enumerable.Range(0, _cases.Count).FirstOrDefault(i => OneStep(_cases[i]) && NumericResults.InFolder(_folder, call, i) && KindOf(call, _cases[i]) == Plain, -1);
                if (plain < 0) throw new IOException($"the program's own rows of {call} are not in the results folder");
                var api = NumericResults.Load(_folder, call, plain);
                string[] T(string n) => api.Texts.FirstOrDefault(t => t.Name == n).Values ?? [];
                double[] N(string n) => api.Numbers.FirstOrDefault(t => t.Name == n).Values ?? [];
                l.Obj = T("Obj"); l.Elm = T("Elm"); l.Point = T("PointElm"); l.ObjSta = N("ObjSta"); l.ElmSta = N("ElmSta");
                if (IsJoint(call))
                {
                    var at = new Dictionary<string, int>(StringComparer.Ordinal);
                    for (var i = 0; i < _m.JointNames.Count; i++) at.TryAdd(_m.JointNames[i], i);
                    for (var i = 0; i < l.Elm.Length; i++) l.Parts.Add((at.TryGetValue(l.Elm[i].Trim(), out var j) ? j : throw new InvalidDataException($"joint {l.Elm[i]} is not in the analysis model"), i, 1));
                }
                else
                    for (var i = 0; i < l.Elm.Length;)
                    {
                        var to = i;
                        while (to < l.Elm.Length && l.Elm[to] == l.Elm[i]) to++;
                        l.Parts.Add((_frameAt.TryGetValue(l.Elm[i], out var f) ? f : throw new InvalidDataException($"frame element {l.Elm[i]} is not in the analysis model"), i, to - i));
                        i = to;
                    }
            }
            return _layouts[call] = l;
        }
    }

    /// <summary>
    /// The object each element is of. The program names the pieces of a meshed one "7-1", "7-2"; one that is not cut has the
    /// object's own name, which can have a dash in it ("RM-2L00", SAP2000 26.3, 2026-12-30). SAP2000 names a frame's element
    /// "7-1" even when it is the only one (<paramref name="always"/>).
    /// </summary>
    internal static string[] ObjectsOf(IReadOnlyList<string> elements, bool always)
    {
        static int Cut(string n) => n.LastIndexOf('-') is > 0 and var at && at + 1 < n.Length && n.AsSpan(at + 1).IndexOfAnyExceptInRange('0', '9') < 0 ? at : -1;
        var pieces = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var n in elements) if (Cut(n) is > 0 and var at) pieces[n[..at]] = pieces.GetValueOrDefault(n[..at]) + 1;
        return elements.Select(n => Cut(n) is > 0 and var at && (always || pieces[n[..at]] > 1) ? n[..at] : n).ToArray();
    }

    /// <summary>
    /// The joints' or frames' rows from the model's own records, as the program lays them out when nothing special is
    /// asked of it: the model's joints, then the mesh's; each frame element at its output segments, evenly between its
    /// end offsets (ETABS 23.2's own rows of m5 and SAP2000 26.3's of s5, every station: SolvedResultsTests). The stations
    /// ETABS adds under a point load are not in it; the program's own rows, which come next, have them.
    /// </summary>
    private void OwnLayout(string call, Layout l)
    {
        if (IsJoint(call))
        {
            static long Number(string n) => n.Length > 1 && n[0] == '~' && long.TryParse(n.AsSpan(1), out var v) ? v : long.MaxValue;
            var all = Enumerable.Range(0, _m.JointNames.Count).Select(i => (i, Name: _m.JointNames[i].Trim())).ToList();
            var order = all.Where(j => !j.Name.StartsWith('~')).Concat(all.Where(j => j.Name.StartsWith('~')).OrderBy(j => Number(j.Name)).ThenBy(j => j.i)).ToList();
            l.Obj = order.Select(j => j.Name.StartsWith('~') || j.Name.EndsWith("~Link", StringComparison.Ordinal) ? "" : j.Name).ToArray();
            l.Elm = order.Select(j => j.Name).ToArray();
            for (var r = 0; r < order.Count; r++) l.Parts.Add((order[r].i, r, 1));
            return;
        }
        var ends = call == "FrameJointForce";
        List<string> obj = [], elm = [], point = [];
        List<double> objSta = [], elmSta = [];
        var along = new Dictionary<string, double>(StringComparer.Ordinal);
        var objects = ObjectsOf(_m.Frames.Select(f => f.Frame.Name).ToList(), always: _sap);
        // A member is cut at its hinges, and the files have an end length there (1% of the column in RS1P); ETABS lists the forces at the cut itself
        var hinged = _y.Links?.Where(k => k.Hinge > 0).SelectMany(k => new[] { k.I, k.J }).ToHashSet() ?? [];
        for (var k = 0; k < _m.Frames.Count; k++)
        {
            var f = _m.Frames[k].Frame;
            var o = objects[k];
            double Side(int a) => _m.Xyz[3 * f.J + a] - _m.Xyz[3 * f.I + a];
            var length = Math.Sqrt(Side(0) * Side(0) + Side(1) * Side(1) + Side(2) * Side(2));
            double first = hinged.Contains(f.I) ? 0 : f.OffsetI, last = hinged.Contains(f.J) ? 0 : f.OffsetJ;
            var before = along.GetValueOrDefault(o);
            along[o] = before + length;
            var rows = ends ? 2 : f.Segments + 1;
            l.Parts.Add((k, elm.Count, rows));
            for (var s = 0; s < rows; s++)
            {
                obj.Add(o); elm.Add(f.Name);
                if (ends) { point.Add(_m.JointNames[s == 0 ? f.I : f.J]); continue; }
                var x = first + (length - first - last) * s / f.Segments;
                objSta.Add((before + x) * _length); elmSta.Add(x * _length);
            }
        }
        l.Obj = [.. obj]; l.Elm = [.. elm]; l.Point = [.. point]; l.ObjSta = [.. objSta]; l.ElmSta = [.. elmSta];
    }

    /// <summary>One load case's rows of one call, laid out as the program's API gives them. Throws when they cannot be worked out.</summary>
    internal NumericResults.Read Rows(string call, string loadCase) => Rows(call, loadCase, _byObject.Contains(call), withRest: true);

    /// <summary>One mode's rows of a modal case (1 for the first): the ones a large model's rows leave out are asked for this way.</summary>
    internal NumericResults.Read Mode(string call, string loadCase, int mode) => Rows(call, loadCase, _byObject.Contains(call), withRest: false, mode);

    /// <summary>How many modes a modal case has; 0 for another load case.</summary>
    internal int ModesOfCase(string loadCase) => _y.Case(loadCase) is { HasResults: true, Kind: RunCaseKind.Modal } c ? c.Steps : 0;

    /// <summary>How many steps a linear static load case of several has (a wind of 12 directions); 0 for another load case.</summary>
    internal int StepsOfCase(string loadCase) => HistoryOf(loadCase) is { } h ? h.Steps : IsSteps(loadCase) ? _y.Case(loadCase)!.Steps : 0;

    /// <summary>
    /// One step's rows of a load case of several (1 for the first), as a plain load case's: ETABS shows such a case step by step, and
    /// the Engine showed only its largest and smallest values since 2026-11-29, when reading the steps took too long (Ahmed
    /// 2026-12-31: "are they shown for all load cases and combinations and everything as etabs sap and safe").
    /// The elements that are not worked out here are left out, as the program is asked for the largest and smallest of them only.
    /// </summary>
    internal NumericResults.Read Step(string call, string loadCase, int step)
    {
        var c = _y.Case(loadCase) ?? throw new IOException($"{loadCase} is not in the program's result files");
        var l = LayoutOf(call);
        var (worked, names) = Fields[call];
        var rows = l.Elm.Length;
        var read = new NumericResults.Read();
        try
        {
            // each program's own word for it in its results
            var history = HistoryOf(loadCase);
            var values = history is null ? Work(call, loadCase, c, step - 1, l, worked, names.Length, kept: IsJoint(call) ? null : NonlinearOf(loadCase)) : Work(call, loadCase, history.Modal, 0, l, worked, names.Length, AtStep(call, history, step - 1));
            if (history is not null) foreach (var (on, of) in Besides(call, history, l, worked)) for (var k = 0; k < worked; k++) for (var i = 0; i < rows; i++) values[k][i] += of[step - 1] * on[k][i];
            Fill(read, call, l, rows, names, values,
                Enumerable.Repeat(!_sap ? "Step By Step" : history is null && c.Code != 509 ? "Step" : "Time", rows).ToArray(), Enumerable.Repeat(StepName(loadCase, step - 1), rows).ToArray());
            Principal.Work(call, read);
        }
        finally { lock (_lock) _y.Dispose(); }
        read.Texts.Insert(read.Texts.FindIndex(t => t.Name == "StepType"), ("LoadCase", Enumerable.Repeat(loadCase, rows).ToArray()));
        var odd = Odd(call);
        if (NonlinearAt(call, loadCase) is { Count: > 0 } left) odd = new HashSet<string>([.. odd, .. left], StringComparer.Ordinal);
        return odd.Count > 0 ? Without(read, read, odd) : read;
    }

    /// <summary>The analysis model, whose lengths are <see cref="LengthScale"/> of the units shown.</summary>
    internal SolvedMembers Members => _m;
    internal double LengthScale => _length;

    /// <summary>The same of its forces.</summary>
    internal double ForceScale => _force;
    internal IReadOnlyList<SolvedMembers.Link>? Links => _y.Links;

    /// <summary>Whether <see cref="EndForces"/> can be asked of a load case: a linear static one whose loads are known, or modes.</summary>
    internal bool HasEndForces(string loadCase) => KindOf("FrameJointForce", loadCase) is Plain or Heat or Steps or ModesOf;
    internal bool HasShellForces(string loadCase) => KindOf("AreaForceShell", loadCase) is Plain or Heat or Steps or ModesOf;

    /// <summary>
    /// The forces and moments some elements put on their joints, in the building's axes and the units shown: six for each joint, for the frames
    /// asked and then the shells, in one step of a load case (0 for the first). Null for an element that is not worked out.
    /// </summary>
    /// <param name="inside">The shells' own forces at their corners instead (<see cref="HasShellForces"/>): eight for each, in the element's axes.</param>
    internal double[]?[] EndForces(string loadCase, int step, IReadOnlyList<int> frames, IReadOnlyList<int> shells, bool inside = false)
    {
        var c = _y.Case(loadCase) ?? throw new IOException($"{loadCase} is not in the program's result files");
        try
        {
            var u = Joints("JointDispl", c, step);
            var factors = c.Kind == RunCaseKind.Modal ? new double[_m.Patterns.Count] : Factors(loadCase, c, step) ?? throw new IOException($"the loads of {loadCase} are not known");
            return EndForces(c, u, factors, frames, shells, inside: inside, pushed: c.Kind == RunCaseKind.Modal ? Pushed(c, frames, only: step) : null);
        }
        finally { lock (_lock) _y.Dispose(); }
    }

    private double[]?[] EndForces(RunCase c, double[][] u, double[] factors, IReadOnlyList<int> frames, IReadOnlyList<int> shells, (FrameWork Frames, ShellWork Shells)? state = null, bool inside = false, double[][]? pushed = null, Func<List<double[]>>? leant = null)
    {
        if (inside) return ShellForces(u, factors, shells);
        var made = new double[]?[frames.Count + shells.Count];
        {
            var loadCase = c.Name;
            var (framed, plates) = state ?? WorkOf(c);
            double force = _force, moment = _force * _length;
            var held = frames.Any(f => f >= _m.Frames.Count + _m.JointNames.Count);
            var tied = held && leant is null ? TiedFor(c) : [];
            var leaning = held ? leant?.Invoke() : null;
            Parallel.For(0, made.Length, i =>
            {
                var isFrame = i < frames.Count;
                if (isFrame && frames[i] - _m.Frames.Count - _m.JointNames.Count is >= 0 and var tie)
                {
                    // a tie's beam: its forces on its first end, the joint it holds and its last end
                    var on = leaning?[tie] ?? On(tied[tie].Joints, tied[tie].Pulls, u);
                    for (var r = 0; r < 18; r++) on[r] *= r % 6 < 3 ? force : moment;
                    made[i] = on;
                    return;
                }
                if (isFrame && frames[i] >= _m.Frames.Count)
                {
                    // a joint's own mass: what moving it takes, as an end that pulls back; at rest nothing, and not known in a case that moves with time
                    if (c.Kind is RunCaseKind.LinearStatic or RunCaseKind.LinearMultiStep or RunCaseKind.NonlinearStatic) made[i] = new double[6];
                    else if (pushed is not null) made[i] = pushed[i]!;
                    return;
                }
                var rows = new double[isFrame ? 12 : Math.Max(24, 6 * _m.Shells[shells[i - frames.Count]].Joints.Length)];
                if (!(isFrame ? framed(frames[i], u, factors, default, default, rows) : plates(shells[i - frames.Count], u, factors, rows))) return;
                for (var k = 0; k < rows.Length; k++) rows[k] *= k % 6 < 3 ? force : moment;
                made[i] = rows;
            });
        }
        return made;
    }

    private readonly List<(int[] Joints, Func<double[][]?, double[,]> Pulls)> _tied = [];
    private readonly Dictionary<string, List<(int[] Joints, double[,] Pulls)>> _tiedFrom = new(StringComparer.Ordinal);

    /// <summary>Keeps the beam that ties a joint to an edge's two ends (<see cref="Ties"/>), and gives the number its forces are asked by among the frames: past the last frame and a number for each joint.</summary>
    /// <param name="joints">The edge's first end, the joint and the edge's last end.</param>
    /// <param name="pulls">Its forces on the three from how the three are moved, in the file's units, by where the P-delta case a load case starts from moved the joints (null for none).</param>
    internal int TieBeam(int[] joints, Func<double[][]?, double[,]> pulls)
    {
        lock (_tied) { _tied.Add((joints, pulls)); return _m.Frames.Count + _m.JointNames.Count + _tied.Count - 1; }
    }

    /// <summary>The ties' beams as they pull in one load case, worked out once for all that start from the same P-delta case.</summary>
    private List<(int[] Joints, double[,] Pulls)> TiedFor(RunCase c)
    {
        var start = c.Kind == RunCaseKind.NonlinearStatic ? null : StartOf(c)?.Grown;
        lock (_tied)
        {
            var from = start is null ? "" : c.From;
            if (!_tiedFrom.TryGetValue(from, out var had)) _tiedFrom[from] = had = [];
            for (var i = had.Count; i < _tied.Count; i++) had.Add((_tied[i].Joints, _tied[i].Pulls(start)));
            return [.. had]; // another thread can be keeping more meanwhile
        }
    }

    /// <summary>A tie's forces on its three joints, in the file's units.</summary>
    private static double[] On(int[] joints, double[,] pulls, double[][] u)
    {
        var on = new double[18];
        for (var r = 0; r < 18; r++) for (var k = 0; k < 18; k++) on[r] += pulls[r, k] * u[joints[k / 6]][k % 6];
        return on;
    }

    /// <summary>
    /// The ties' forces at a step of a nonlinear case with P-delta: each leans by what its own pull grew by since P-delta began, as a frame does
    /// (ES3 and ES4, 2027-01-01: every step, where P-delta begins at once and where it begins after a case without it).
    /// </summary>
    private List<double[]> Leaning(double[][] u, double[][] now, double[][]? before)
    {
        var grown = before is null ? now : Since(now, before);
        lock (_tied) return [.. _tied.AsParallel().AsOrdered().Select(t => On(t.Joints, t.Pulls(grown), u))];
    }

    private static double[][] Since(double[][] now, double[][] before) => [.. now.Select((v, j) => v.Select((d, k) => d - before[j][k]).ToArray())];

    /// <summary>The joints that have a mass, by their place; null when the files do not say.</summary>
    internal bool[]? Massed
    {
        get
        {
            lock (_lock) { if (!_massesRead) { _masses = _y.Masses(); _massesRead = true; } }
            return _masses is not { } all ? null : [.. Enumerable.Range(0, _m.JointNames.Count).Select(j => all.AsSpan(6 * j, 6).ContainsAnyExcept(0.0))];
        }
    }
    private double[]? _masses; private bool _massesRead;

    /// <summary>
    /// The mass of the joints asked for (numbers past the last frame, <see cref="EndForces(string, int, IReadOnlyList{int}, IReadOnlyList{int}, bool)"/>)
    /// times how they are accelerated in a mode, or in modes put together: what moving them takes from the members there. Null when none is asked for or the files do not say.
    /// </summary>
    private double[][]? Pushed(RunCase modal, IReadOnlyList<int> frames, double[]? of = null, int only = 0)
    {
        if (!frames.Any(f => f >= _m.Frames.Count) || Massed is null || _masses is not { } mass) return null;
        List<RunMode>? modes;
        lock (_lock) modes = _y.GetModal(modal)?.Modes.ToList();
        if (modes is null) return null; // Ritz modes keep no eigenvalues where the others do
        of ??= [.. Enumerable.Range(0, only + 1).Select(m => m == only ? 1.0 : 0)];
        var moved = Shape("JointDispl", modal, [.. of.Select((f, m) => f * modes[m].Eigenvalue)]);
        return [.. frames.Select(f => f < _m.Frames.Count || f >= _m.Frames.Count + _m.JointNames.Count ? [] : Enumerable.Range(0, 6).Select(k => -mass[6 * (f - _m.Frames.Count) + k] * moved[f - _m.Frames.Count][k] * (k < 3 ? _force : _force * _length)).ToArray())];
    }

    private double[]?[] ShellForces(double[][] u, double[] factors, IReadOnlyList<int> shells)
    {
        var made = new double[]?[shells.Count];
        var work = new SolvedShells(_m, _way.Ties, _way.Thick);
        var scale = Enumerable.Range(0, 8).Select(k => Scale("AreaForceShell", k)).ToArray();
        Parallel.For(0, made.Length, i =>
        {
            var rows = new double[8 * _m.Shells[shells[i]].Joints.Length];
            if (!work.Work(shells[i], u, factors, rows)) return;
            for (var k = 0; k < rows.Length; k++) rows[k] *= scale[k % 8];
            made[i] = rows;
        });
        return made;
    }

    private NumericResults.Read Rows(string call, string loadCase, bool byObject, bool withRest, int mode = 0)
    {
        var c = _y.Case(loadCase) ?? throw new IOException($"{loadCase} is not in the program's result files");
        var l = LayoutOf(call);
        var (worked, names) = Fields[call];
        var rows = l.Elm.Length;
        var read = new NumericResults.Read { Nonlinear = c.Code is 502 or 509 };
        try
        {
            if (IsSpectrum(loadCase)) // the largest of each value on its own: no principal ones, as with an envelope
                Fill(read, call, l, rows, names, SpectrumOf(call, loadCase, l, worked, names.Length), Enumerable.Repeat("Max", rows).ToArray(), new double[rows]);
            else if (HistoryOf(loadCase) is { } history && HistoryRows(call, history, l, worked, names.Length) is var ends) Envelope(read, call, loadCase, l, names, ends.Max, ends.Min, byObject);
            else if (c.Kind == RunCaseKind.Modal && !IsJoint(call)) MemberModes(read, call, c, l, worked, names, byObject, mode);
            else if (c.Kind == RunCaseKind.Modal) Modes(read, call, c, l, names, mode);
            else if (c.Code is 502 or 509 && RowsOfNonlinear(c) == 3)
            {
                // its last step alone, which the program calls so and gives no number (RS2U, SAP2000 26.3, 2027-01-01)
                Fill(read, call, l, rows, names, Work(call, loadCase, c, c.Steps - 1, l, worked, names.Length, kept: IsJoint(call) ? null : NonlinearOf(loadCase)), Enumerable.Repeat("Last Step", rows).ToArray(), new double[rows]);
                Principal.Work(call, read);
            }
            else if (c.Kind == RunCaseKind.LinearMultiStep || c.Code is 502 or 509)
            {
                var bent = IsJoint(call) ? null : NonlinearOf(loadCase); // a nonlinear one: every step has its own state
                double[][]? max = null, min = null;
                for (var s = 0; s < c.Steps; s++)
                {
                    var v = Work(call, loadCase, c, s, l, worked, names.Length, kept: bent);
                    if (max is null) { max = v; min = v.Select(x => (double[])x.Clone()).ToArray(); continue; }
                    Parallel.For(0, worked, k =>
                    {
                        double[] a = max[k], b = min![k], x = v[k];
                        for (var i = 0; i < rows; i++) { if (x[i] > a[i]) a[i] = x[i]; if (x[i] < b[i]) b[i] = x[i]; }
                    });
                }
                // the program gives no principal values with an envelope: zeros, as its API does
                Envelope(read, call, loadCase, l, names, max!, min!, byObject);
            }
            else
            {
                var v = Work(call, loadCase, c, 0, l, worked, names.Length);
                Fill(read, call, l, rows, names, v, Enumerable.Repeat("Single Value", rows).ToArray(), new double[rows]);
                Principal.Work(call, read);
            }
        }
        finally { lock (_lock) _y.Dispose(); } // never while another load case is being read from the same files
        read.Texts.Insert(read.Texts.FindIndex(t => t.Name == "StepType"), ("LoadCase", Enumerable.Repeat(loadCase, read.Rows).ToArray()));
        var at = _cases.IndexOf(loadCase);
        if (withRest && Rest(call).Count > 0 && at >= 0 && NumericResults.InFolder(_folder, call + RestOf, at)) Put(read, NumericResults.Load(_folder, call + RestOf, at));
        // the elements that are not worked out: the program's own rows of them, or none while they are not read
        if ((withRest || mode > 0) && Odd(call) is { Count: > 0 } odd)
        {
            if (HasOdd(call, at) && NumericResults.Load(_folder, call + OddOf, at) is var theirs)
                Put(read, mode == 0 ? theirs : NumericResults.Pick(theirs, Enumerable.Range(0, theirs.Rows).Where(i => theirs.Numbers.First(n => n.Name == "StepNum").Values[i] == mode).ToList()));
            else read = Without(read, read, odd);
        }
        return read;
    }

    private const string RestOf = " from the program";

    private static void Fill(NumericResults.Read read, string call, Layout l, int rows, string[] names, double[][] v, string[] type, double[] num)
    {
        read.Rows = rows;
        read.Texts.Add(("Obj", l.Obj));
        read.Texts.Add(("Elm", l.Elm));
        if (l.Point.Length > 0) read.Texts.Add(("PointElm", l.Point));
        read.Texts.Add(("StepType", type));
        if (l.ObjSta.Length > 0) read.Numbers.Add(("ObjSta", l.ObjSta));
        if (l.ElmSta.Length > 0) read.Numbers.Add(("ElmSta", l.ElmSta));
        read.Numbers.Add(("StepNum", num));
        for (var k = 0; k < names.Length; k++) read.Numbers.Add((names[k], v[k]));
    }

    /// <summary>An envelope's rows: for each joint, shell element or frame object, its rows with the largest values, then those with the smallest.</summary>
    private static void Envelope(NumericResults.Read read, string call, string loadCase, Layout l, string[] names, double[][] max, double[][] min, bool byObject)
    {
        var n = l.Elm.Length;
        var from = new int[2 * n]; var small = new bool[2 * n];
        var key = byObject ? l.Obj : l.Elm;
        for (int i = 0, r = 0; i < n;)
        {
            var to = i + 1;
            if (!IsJoint(call)) while (to < n && key[to] == key[i]) to++;
            for (var k = i; k < to; k++) from[r++] = k;
            for (var k = i; k < to; k++) { small[r] = true; from[r++] = k; }
            i = to;
        }
        T[] Pick<T>(T[] a) { if (a.Length == 0) return a; var o = new T[2 * n]; for (var i = 0; i < o.Length; i++) o[i] = a[from[i]]; return o; }
        var laid = new Layout { Obj = Pick(l.Obj), Elm = Pick(l.Elm), Point = Pick(l.Point), ObjSta = Pick(l.ObjSta), ElmSta = Pick(l.ElmSta) };
        var v = new double[names.Length][];
        Parallel.For(0, names.Length, k => { var o = v[k] = new double[2 * n]; for (var i = 0; i < o.Length; i++) o[i] = small[i] ? min[k][from[i]] : max[k][from[i]]; });
        var type = new string[2 * n];
        for (var i = 0; i < type.Length; i++) type[i] = small[i] ? "Min" : "Max";
        Fill(read, call, laid, 2 * n, names, v, type, new double[2 * n]);
    }

    /// <summary>A modal case's frame or shell rows: each frame object's or shell element's rows of the first mode, then of the next, as the steps' go.</summary>
    private void MemberModes(NumericResults.Read read, string call, RunCase c, Layout l, int worked, string[] names, bool byObject, int only)
    {
        int n = l.Elm.Length, first = only > 0 ? only - 1 : 0, modes = only > 0 ? 1 : ModesShown(call, c);
        var from = new int[n * modes]; var type = new string[n * modes]; var num = new double[n * modes];
        var key = byObject ? l.Obj : l.Elm;
        for (int i = 0, r = 0; i < n;)
        {
            var to = i + 1;
            while (to < n && key[to] == key[i]) to++;
            for (var s = 0; s < modes; s++) for (var k = i; k < to; k++, r++) { from[r] = k; type[r] = "Mode"; num[r] = first + s + 1; }
            i = to;
        }
        T[] Pick<T>(T[] a) { if (a.Length == 0) return a; var o = new T[from.Length]; for (var i = 0; i < o.Length; i++) o[i] = a[from[i]]; return o; }
        var laid = new Layout { Obj = Pick(l.Obj), Elm = Pick(l.Elm), Point = Pick(l.Point), ObjSta = Pick(l.ObjSta), ElmSta = Pick(l.ElmSta) };
        var v = names.Select(_ => new double[from.Length]).ToArray();
        for (var s = 0; s < modes; s++)
        {
            var one = Work(call, c.Name, c, first + s, l, worked, names.Length);
            Parallel.For(0, worked, k => { for (var i = 0; i < from.Length; i++) if (num[i] == first + s + 1) v[k][i] = one[k][from[i]]; });
        }
        Fill(read, call, laid, from.Length, names, v, type, num);
        Principal.Work(call, read);
    }

    /// <summary>A modal case's joint rows: each joint's modes one after the other.</summary>
    private void Modes(NumericResults.Read read, string call, RunCase c, Layout l, string[] names, int only)
    {
        int n = l.Elm.Length, first = only > 0 ? only - 1 : 0, modes = only > 0 ? 1 : c.Steps;
        var v = names.Select(_ => new double[n * modes]).ToArray();
        var laid = new Layout { Obj = new string[n * modes], Elm = new string[n * modes] };
        var type = new string[n * modes]; var num = new double[n * modes];
        // One mode after another, each let go once it is in its rows: all of them together were 400 MB more on the large building (2027-01-02).
        for (var s = 0; s < modes; s++)
        {
            var all = Joints(call, c, first + s);
            for (int i = 0, r = s; i < n; i++, r += modes)
            {
                laid.Obj[r] = l.Obj[i]; laid.Elm[r] = l.Elm[i]; type[r] = "Mode"; num[r] = first + s + 1;
                var x = _m.Shown(l.Parts[i].At, all[l.Parts[i].At]);
                for (var k = 0; k < 6; k++) v[k][r] = x[k] * Scale(call, k);
            }
        }
        Fill(read, call, laid, n * modes, names, v, type, num);
    }

    private double[][] Joints(string call, RunCase c, int step)
    {
        double[]? read = null; double[][]? all = null;
        lock (_lock) { if (IsReaction(call)) all = _y.GetReactions(c, step); else read = _y.JointValues("Displ", c, step); }
        all ??= read is null ? throw new IOException($"{c.Name} is not whole in the program's result files") : RunResults.EachJoint(read);
        // with P-delta a spring under an area leans with its joint: where that is held sideways, half of what stands on it times the joint's turn is held there, which the
        // files do not have (RS2U's pushover, all 20 values, SAP2000 26.3, 2027-01-01); a joint that is not held moves for it, and its displacements have it (RS17's NP).
        // One that goes on from a case without P-delta starts already turned and moved: its joints keep what that start gives, which the files do not have either, the same in
        // every step but the start itself (RS27's NV, 1,008 values, 26.3, 2027-01-02)
        if (IsReaction(call) && _sap && _bends.Contains(c.Name) && !(step == 0 && Late(c)) && (_grounds ??= Grounds()).Count > 0)
        {
            double[]? moved, before = null; double[][]? stood = null;
            lock (_lock) { moved = _y.JointValues("Displ", c, step); if (Late(c)) { before = _y.JointValues("Displ", c, 0); stood = _y.GetReactions(c, 0); } }
            if (moved is not null)
                foreach (var (joint, ground) in _grounds)
                {
                    var along = Leaning(ground); var on = Along(all[ground], along);
                    var r = moved.AsSpan(6 * joint + 3, 3);
                    Span<double> more = [(r[1] * on[2] - r[2] * on[1]) / 2, (r[2] * on[0] - r[0] * on[2]) / 2, 0];
                    if (before is not null && stood is not null)
                    {
                        on = Along(stood[ground], along); r = before.AsSpan(6 * joint + 3, 3); var u = before.AsSpan(6 * joint, 3);
                        all[joint][3] += (on[1] * u[2] - on[2] * u[1]) / 2; all[joint][4] += (on[2] * u[0] - on[0] * u[2]) / 2; all[joint][5] += (on[0] * u[1] - on[1] * u[0]) / 2;
                        all[joint][2] += (r[0] * on[1] - r[1] * on[0]) / 2;
                        if (moved[6 * joint] != 0) all[joint][0] += (r[1] * on[2] - r[2] * on[1]) / 2;
                        if (moved[6 * joint + 1] != 0) all[joint][1] += (r[2] * on[0] - r[0] * on[2]) / 2;
                    }
                    for (var k = 0; k < 2; k++) if (moved[6 * joint + k] == 0) all[joint][k] += more[k];
                }
        }
        if (IsReaction(call)) foreach (var (joint, ground) in _grounds ??= Grounds()) for (var k = 0; k < 6; k++) { all[joint][k] += _sap && k > 2 ? -all[ground][k] : all[ground][k]; if (_sap) all[ground][k] = 0; } // SAP2000 lists the made one too, with nothing at it (RS2U, 2026-12-31)
        return all;
    }

    private List<(int Joint, int Ground)>? _grounds;
    private Dictionary<int, double[]>? _leaning;

    /// <summary>The way the spring under an area that ends at a joint the program made goes: its link's axis 1, upright when it is not known.</summary>
    private double[] Leaning(int ground)
    {
        if (_leaning is null) lock (_lock) _leaning = (_y.Links ?? []).Where(l => l.J >= 0 && l.Axes.Length == 9).SelectMany(l => new[] { (At: l.I, l.Axes), (At: l.J, l.Axes) }).GroupBy(x => x.At).ToDictionary(x => x.Key, x => x.First().Axes[..3]);
        return _leaning.GetValueOrDefault(ground, [0, 0, 1]);
    }

    /// <summary>The part of a force that goes along an axis.</summary>
    private static double[] Along(double[] force, double[] axis)
    {
        var much = force[0] * axis[0] + force[1] * axis[1] + force[2] * axis[2];
        return [much * axis[0], much * axis[1], much * axis[2]];
    }

    /// <summary>
    /// Whether what leans at the springs under areas in a case with P-delta is known: not for a joint of a frame or shell that moves sideways and is held from turning, nor in
    /// a case that goes on from one that went on itself from a case without P-delta (neither has been seen).
    /// </summary>
    private bool LeansAsKnown(string loadCase)
    {
        if (!_sap || !_bends.Contains(loadCase) || (_grounds ??= Grounds()).Count == 0) return true;
        if (_y.Case(loadCase) is not { } c) return false;
        for (RunCase? x = Late(c) ? null : _y.Case(c.After), last = c; x is not null && x != last; last = x, x = _y.Case(x.After)) if (Late(x)) return false;
        double[]? moved; lock (_lock) moved = _y.JointValues("Displ", c, c.Steps - 1);
        if (moved is null) return false;
        var turning = _m.Shells.SelectMany(s => s.Joints).Concat(_m.Frames.SelectMany(f => new[] { f.Frame.I, f.Frame.J })).ToHashSet();
        return !_grounds.Any(g => turning.Contains(g.Joint) && moved.AsSpan(6 * g.Joint, 6) is var m && (m[3] == 0 && m[1] != 0 || m[4] == 0 && m[0] != 0));
    }

    /// <summary>
    /// The joints that stand on an area spring, each with the joint the program makes under it ("~9" has "~9~Link", held
    /// still, with the soil between them). The files have the reaction at the made one; SAFE lists it at the joint
    /// itself (Ehab's soil model, SAFE 20.1, 2026-12-24).
    /// </summary>
    private List<(int Joint, int Ground)> Grounds()
    {
        const string made = "~Link";
        var at = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < _m.JointNames.Count; i++) at.TryAdd(_m.JointNames[i].Trim(), i);
        return at.Where(x => x.Key.EndsWith(made, StringComparison.Ordinal) && at.ContainsKey(x.Key[..^made.Length])).Select(x => (at[x.Key[..^made.Length]], x.Value)).ToList();
    }

    /// <summary>What a value field is multiplied by to be in the units the program gives its results in.</summary>
    private double Scale(string call, int k) => call switch
    {
        "JointDispl" => k < 3 ? _length : 1,
        "AreaForceShell" => k is >= 3 and < 6 ? _force : _force / _length,
        "AreaStressShell" => _force / _length / _length,
        "AreaStrainShell" => 1,
        _ => k < 3 ? _force : _force * _length,
    };

    /// <summary>The frames and shells of a linear case or of modes, with the axial forces of the P-delta case it starts from.</summary>
    private (FrameWork Frames, ShellWork Shells) WorkOf(RunCase c)
    {
        var (frames, start, _, on) = StartOf(c) ?? throw new IOException($"the case {c.Name} starts from is not in the result files");
        var shells = new SolvedShells(_m, _way.Ties, _way.Thick);
        return (frames.Work, (at, u, factors, rows) => shells.Joints(at, u, start, factors, rows, on));
    }

    /// <summary>One step of a load case: a column for each value field (those not worked out are left at 0).</summary>
    private double[][] Work(string call, string loadCase, RunCase c, int step, Layout l, int worked, int fields, double[][]? given = null, Nonlinear? kept = null, double[]? loads = null)
    {
        var rows = l.Elm.Length;
        var v = Enumerable.Range(0, fields).Select(_ => new double[rows]).ToArray();
        var scale = Enumerable.Range(0, worked).Select(k => Scale(call, k)).ToArray();
        var odd = Odd(call);
        if (l.Parts.Count == 0) return v; // a model with no floors or walls (or no frames) has no rows of that call (the PC check, 2026-12-30)
        var u = given ?? Joints(call, c, step);
        if (IsJoint(call))
        {
            foreach (var (at, r, _) in l.Parts) for (var k = 0; k < 6; k++) v[k][r] = u[at][k] * scale[k];
            OnOwnAxes(call, l, v);
            return v;
        }
        // a mode has no load on it: its forces are those of its own shape
        var factors = loads is not null ? loads : kept is not null ? kept.Factors[step] : c.Kind == RunCaseKind.Modal ? new double[_m.Patterns.Count] : Factors(loadCase, c, step) ?? throw new IOException($"the loads of {loadCase} are not known");
        var (frames, corners) = kept is not null ? StateOf(kept, step) : WorkOf(c);
        (double[] I, double[] J)[] ends = [];
        if (kept is { Differ.Count: > 0 } && call is "FrameForce" or "FrameJointForce") lock (_lock) ends = _y.GetFrameEndForces(c, step) ?? [];
        var shells = new SolvedShells(_m, _way.Ties, _way.Thick) { Nonlinear = kept is not null, History = _sap && call is "AreaStressShell" or "AreaStrainShell" && loads is not null };
        string? failed = null;
        Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(0, l.Parts.Count), range =>
        {
            Span<double> o = stackalloc double[32], stations = stackalloc double[64], many = default;
            for (var p = range.Item1; p < range.Item2; p++)
            {
                var (at, from, count) = l.Parts[p];
                if (odd.Count > 0 && odd.Contains(l.Elm[from])) continue; // read from the program
                bool ok;
                var into = o;
                switch (call)
                {
                    case "FrameForce":
                        var s = count <= 64 ? stations[..count] : new double[count];
                        for (var i = 0; i < count; i++) s[i] = l.ElmSta[from + i] / _length;
                        if (6 * count > into.Length) into = many.Length >= 6 * count ? many : many = new double[6 * count + 60];
                        if (ends.Length > 0 && kept!.Differ.Contains(at)) { if (!OfEnds(kept, ends[_m.Frames[at].Index], at, s, into, false)) continue; ok = true; break; }
                        ok = frames(at, u, factors, s, into, default);
                        break;
                    case "FrameJointForce" when ends.Length > 0 && kept!.Differ.Contains(at): ok = count == 2 && OfEnds(kept, ends[_m.Frames[at].Index], at, default, into, true); break;
                    case "FrameJointForce": ok = count == 2 && frames(at, u, factors, default, default, into); break;
                    case "AreaJointForceShell": ok = corners(at, u, factors, into); break;
                    case "AreaStressShell" or "AreaStrainShell" when _m.ShellSections[_m.Shells[at].Section].Layered: ok = shells.Faces(at, u, factors, into, call == "AreaStrainShell"); break;
                    default:
                        ok = call == "AreaStrainShell" && Idle(_m.ShellSections[_m.Shells[at].Section]) ? shells.Bare(at, u, factors, into) : shells.Work(at, u, factors, into);
                        if (ok && call == "AreaStrainShell") ThickStrain(at, into, count);
                        if (ok && call != "AreaForceShell") for (var i = 0; i < count; i++) Face(call, at, into.Slice(8 * i, 8));
                        break;
                }
                if (!ok) { failed = l.Elm[from]; return; }
                for (var i = 0; i < count; i++) for (var k = 0; k < worked; k++) v[k][from + i] = into[worked * i + k] * scale[k];
            }
        });
        if (failed is not null) throw new IOException($"element {failed} could not be worked out for {loadCase}");
        OnOwnAxes(call, l, v);
        return v;
    }

    /// <summary>Turns what is at a joint with axes of its own to them, as the program lists it: the joint's movements and reactions, and what each frame and shell takes from it.</summary>
    private void OnOwnAxes(string call, Layout l, double[][] v)
    {
        if (_m.JointAxes.Count == 0 || !IsJoint(call) && call is not ("FrameJointForce" or "AreaJointForceShell")) return;
        foreach (var (at, from, count) in l.Parts)
            for (var i = 0; i < count; i++)
            {
                var joint = IsJoint(call) ? at : call == "FrameJointForce" ? i == 0 ? _m.Frames[at].Frame.I : _m.Frames[at].Frame.J : _m.Shells[at].Joints[i];
                if (!_m.JointAxes.ContainsKey(joint)) continue;
                var own = _m.Shown(joint, [.. Enumerable.Range(0, 6).Select(k => v[k][from + i])]);
                for (var k = 0; k < 6; k++) v[k][from + i] = own[k];
            }
    }

    /// <summary>
    /// A shell corner's eight forces as stresses or strains at its two faces, and on average through it for the shears:
    /// stresses on the whole thickness, strains from the stiffness with its modifiers (ETABS 23.2, capture model m5, 2026-12-23). The
    /// moments and the shears go with the section's bending thickness when it has one of its own (SAP2000 26.3, TS2, 2026-12-24).
    /// </summary>
    private void Face(string call, int at, Span<double> o) =>
        Face(call, _m, _m.ShellSections[_m.Shells[at].Section], _ribs.GetValueOrDefault(_m.ShellSections[_m.Shells[at].Section].Name), o);

    /// <summary>The same for a section and how far down its bending axes are as shares of its thickness: the middle, but for a ribbed or waffle slab (<see cref="RibTops"/>).</summary>
    internal static void Face(string call, SolvedMembers m, SolvedMembers.ShellSection sec, (double One, double Two)? axes, Span<double> o)
    {
        var (top1, top2) = axes ?? (0.5, 0.5);
        double t = sec.Thickness, tb = sec.BendingThickness, f1 = o[0], f2 = o[1], f3 = o[2], m1 = o[3], m2 = o[4], m3 = o[5];
        if (call == "AreaStressShell")
        {
            double b = 6 / (tb * tb);
            o[0] = f1 / t - 2 * top1 * b * m1; o[1] = f2 / t - 2 * top2 * b * m2; o[2] = f3 / t - b * m3;
            o[3] = f1 / t + 2 * (1 - top1) * b * m1; o[4] = f2 / t + 2 * (1 - top2) * b * m2; o[5] = f3 / t + b * m3;
            o[6] /= tb; o[7] /= tb;
            return;
        }
        var mat = m.Materials[sec.Material];
        // (the forces of one with a modifier of 0 are given as if it had none)
        if (Idle(sec)) sec = sec with { Modifiers = [1, 1, 1, 1, 1, 1], Shear13 = 1, Shear23 = 1 };
        var (e1, e2, e3) = Strain(mat, sec.Modifiers, 0, t, f1, f2, f3);
        var (k1, k2, k3) = Strain(mat, sec.Modifiers, 3, tb * tb * tb / 12, m1, m2, m3);
        var h = tb / 2;
        o[0] = e1 - top1 * tb * k1; o[1] = e2 - top2 * tb * k2; o[2] = e3 - h * k3;
        o[3] = e1 + (1 - top1) * tb * k1; o[4] = e2 + (1 - top2) * tb * k2; o[5] = e3 + h * k3;
        if (mat.Across(sec.Shear13, sec.Shear23) is var (g13, g23, both) && both == 0) { o[6] *= 1.2 / (g13 * tb); o[7] *= 1.2 / (g23 * tb); return; }
        double v13 = o[6] * 1.2 / tb, v23 = o[7] * 1.2 / tb, held = g13 * g23 - both * both;
        o[6] = (g23 * v13 - both * v23) / held; o[7] = (g13 * v23 - both * v13) / held;
    }

    /// <summary>Whether some stiffness of a plain shell has a modifier of 0, so that its forces do not tell its strains. A membrane has no bending at all, and its strains are listed without one (WA5 of RS23).</summary>
    private static bool Idle(SolvedMembers.ShellSection sec) => !sec.Layered && !sec.Membrane && (sec.Modifiers.Contains(0) || sec.Shear13 == 0 || sec.Shear23 == 0);

    /// <summary>
    /// The strains in the plane of a thick shell, as SAP2000 26.3 gives them (s5-thick, 2026-12-24, every digit): the membrane forces
    /// it lists are taken to the corners from the points at 0.58, but the strains from the same points as if they lay at 0.88,
    /// where a thick shell's bending is worked out. So what changes across the element is 0.65 of the forces' own. With three
    /// corners the strains are simply those of the forces (TS2).
    /// </summary>
    private void ThickStrain(int at, Span<double> o, int corners)
    {
        if (corners != 4 || _m.ShellSections[_m.Shells[at].Section] is { Thick: false, Membrane: false }) return; // a membrane's too (SA5 of RS23, 2027-01-01)
        var near = Math.Sqrt(3.0 / 7);
        for (var a = 0; a < 3; a++)
        {
            double p = o[a], q = o[8 + a], r = o[16 + a], s = o[24 + a];
            double mean = (p + q + r + s) / 4, x = near * (q + r - p - s) / 4, y = near * (r + s - p - q) / 4, xy = near * near * (p + r - q - s) / 4;
            o[a] = mean - x - y + xy; o[8 + a] = mean + x - y - xy; o[16 + a] = mean + x + y + xy; o[24 + a] = mean - x + y - xy;
        }
    }

    private static (double, double, double) Strain(SolvedMembers.Material mat, double[] mods, int from, double size, double a, double b, double c)
    {
        if (mat.Strained(mods, from, size, a, b, c) is { } other) return other;
        double e = mat.E / (1 - mat.Nu * mat.Nu) * size, d1 = e * mods[from], d2 = e * mods[from + 1], d12 = e * mat.Nu * Math.Sqrt(mods[from] * mods[from + 1]), det = d1 * d2 - d12 * d12;
        return ((d2 * a - d12 * b) / det, (d1 * b - d12 * a) / det, c / (mat.G * size * mods[from + 2]));
    }

    // ---- the check against the program ----

    /// <summary>
    /// Sets one class of a call against the program's rows for its check case. Null when they are the same (or all but a
    /// few elements, which <see cref="Rest"/> then names); otherwise why not, and the class is no longer worked out here.
    /// </summary>
    /// <param name="only">The elements the program's rows are of, in their order (<see cref="Sample"/>); null for all.</param>
    internal string? Prove(string call, string kind, string loadCase, NumericResults.Read api, IReadOnlyList<string>? only = null)
    {
        string? why;
        double times = 1;
        List<string> off = [];
        var apart = "";
        if (EachCase && IsShell(call)) Choose(call, loadCase, api);
        try
        {
            var odd = Odd(call);
            var mine = Rows(call, loadCase, _byObject.Contains(call), withRest: false);
            (api, mine) = (Without(api, mine, odd), Without(mine, mine, odd));
            if (kind == ModesOf && _y.Case(loadCase) is { } modal && !IsJoint(call) && ModesShown(call, modal) is var first && first < modal.Steps)
                (api, mine) = LaterModes(call, loadCase, api, mine, first, only);
            // ETABS 23.2's API gives only the first mode unless its output options are changed: the modes it gave are compared
            if (only is not null)
            {
                // both in the order asked, a mode at a time: the program gives an element's modes together
                var order = only.Select((e, i) => (e, i)).ToDictionary(x => x.e, x => x.i, StringComparer.Ordinal);
                var elm = mine.Texts.First(t => t.Name == "Elm").Values;
                mine = NumericResults.Pick(mine, Enumerable.Range(0, mine.Rows).Where(i => order.ContainsKey(elm[i])).OrderBy(i => order[elm[i]]).ToList());
            }
            if (kind == ModesOf && api.Rows < mine.Rows)
            {
                double[] Mode(NumericResults.Read r) => r.Numbers.First(n => n.Name == "StepNum").Values;
                var given = Mode(api).Take(api.Rows).ToHashSet();
                var modes = Mode(mine);
                mine = NumericResults.Pick(mine, Enumerable.Range(0, mine.Rows).Where(i => given.Contains(modes[i])).ToList());
            }
            if (only is not null)
            {
                NumericResults.Read ByMode(NumericResults.Read r) { var step = r.Numbers.First(n => n.Name == "StepNum").Values; return NumericResults.Pick(r, Enumerable.Range(0, r.Rows).OrderBy(i => step[i]).ToList()); }
                (api, mine) = (ByMode(api), ByMode(mine));
            }
            var rounding = HeldBack(call, loadCase);
            why = Compare(api, mine, off, out times, rounding, kind == Spectral ? Sizes(call, loadCase) : null);
            // which way round an object's or element's largest and smallest go is the program's own choice
            if (why is not null && kind is Steps or Historic or Kept && !IsJoint(call))
            {
                off.Clear();
                var other = Rows(call, loadCase, !_byObject.Contains(call), withRest: false);
                if (Compare(api, Without(other, other, odd), off, out times, rounding) is null)
                {
                    why = null;
                    lock (_lock) if (!_byObject.Remove(call)) _byObject.Add(call);
                }
            }
            if (why is null && off.Count > 0) apart = Apart(api, mine, times);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or IndexOutOfRangeException or AggregateException) { why = (ex as AggregateException)?.InnerException?.Message ?? ex.Message; }
        lock (_lock)
        {
            if (why is null && off.Count > 0)
            {
                var had = _rest.GetValueOrDefault(call, []);
                var rest = had.Union(off).ToList();
                // the elements that differ are read for the load cases, not for the modes: another one sends the modes back
                if (IsJoint(call) || kind is ModesOf or Spectral or Historic or Kept && rest.Count > had.Count || rest.Count - (IsShell(call) ? _flat.Count : 0) > MostRest) why = $"{off.Count} elements differ ({string.Join(", ", off.Take(5))}{(off.Count > 5 ? ", ..." : "")}{apart})";
                else _rest[call] = rest;
            }
            // what a failed check, or one of nothing but zeros, leaves is not the size of the program's values
            if (why is null && (times != 1 || !_times.ContainsKey(call))) _times[call] = times;
            if (why is not null) _shown.Remove(call);
            else if (api.Numbers.Any(n => Fields[call].Names.Contains(n.Name) && !n.Name.Contains("Angle", StringComparison.Ordinal) && n.Values.Any(x => x != 0))) _shown.Add(call);
            if (_calls.TryGetValue(call, out var classes))
            {
                classes[ClassOf(call, loadCase)!] = why ?? Proven;
                // no model of the program is proven: one load case that differs says the others cannot be trusted either
                // the modes rest on the same stiffness: a frame or shell call that differs for a load case is not taken for them
                if (why is not null && kind is not (Spectral or Historic or Kept) && !IsJoint(call) && classes.ContainsKey(ModesOf)) classes[ModesOf] = why;
                // a spectrum, a time history or a nonlinear case says so of itself alone: what it adds to the others' stiffness is its own (a slab that cracks, 2027-01-01)
                if (EachCase && why is not null && kind is not (Spectral or Historic or Kept)) foreach (var k in classes.Keys.ToList()) classes[k] = why;
            }
        }
        return why;
    }

    /// <summary>The most modes after the first few of a large model that are worked out only to be set against the program's.</summary>
    private const int MostLater = 30;

    /// <summary>
    /// A large model's shells are given for the first few modes (<see cref="MostModeRows"/>), and a program whose output options ask for every
    /// mode gives them all: 30 against 8 on the large building, whose right rows were then taken off the results (Run of 2026-12-31). The later
    /// ones, which are given when they are picked, are worked out for the elements asked and compared as well; without a list, only those both have.
    /// </summary>
    private (NumericResults.Read Api, NumericResults.Read Mine) LaterModes(string call, string loadCase, NumericResults.Read api, NumericResults.Read mine, int first, IReadOnlyList<string>? only)
    {
        double[] Mode(NumericResults.Read r) => r.Numbers.First(n => n.Name == "StepNum").Values;
        NumericResults.Read Where(NumericResults.Read r, Func<int, bool> keep) => NumericResults.Pick(r, Enumerable.Range(0, r.Rows).Where(keep).ToList());
        var given = Mode(api);
        var later = given.Take(api.Rows).Where(m => m > first).Distinct().Order().ToList();
        if (later.Count == 0) return (api, mine);
        if (only is null) later = [];
        else if (later.Count > MostLater) later = Enumerable.Range(0, MostLater).Select(i => later[(int)((long)i * later.Count / MostLater)]).ToList();
        var kept = later.ToHashSet();
        api = Where(api, i => given[i] <= first || kept.Contains(given[i]));
        if (only is null) return (api, mine);
        var asked = only.ToHashSet(StringComparer.Ordinal);
        NumericResults.Read Asked(NumericResults.Read r) { var elm = r.Texts.First(t => t.Name == "Elm").Values; return Where(r, i => asked.Contains(elm[i])); }
        var odd = Odd(call);
        var parts = new List<NumericResults.Read> { Asked(mine) };
        foreach (var m in later) { var one = Rows(call, loadCase, _byObject.Contains(call), withRest: false, (int)m); parts.Add(Asked(Without(one, one, odd))); }
        var all = new NumericResults.Read { Rows = parts.Sum(p => p.Rows) };
        foreach (var (name, _) in mine.Texts) all.Texts.Add((name, parts.SelectMany(p => p.Texts.First(t => t.Name == name).Values.Take(p.Rows)).ToArray()));
        foreach (var (name, _) in mine.Numbers) all.Numbers.Add((name, parts.SelectMany(p => p.Numbers.First(t => t.Name == name).Values.Take(p.Rows)).ToArray()));
        return (api, all);
    }

    /// <summary>
    /// Takes the way of working out the shells that gives the program's own numbers for a load case, when the one in use
    /// does not: the ties at the walls' corners for the joint forces, and how a thick shell bends (<see cref="ThickPlate"/>).
    /// What a call already found the same rests on is left as it is (a load case of zeros says nothing of it).
    /// </summary>
    private void Choose(string call, string loadCase, NumericResults.Read api)
    {
        bool settled;
        lock (_lock) settled = _shown.Any(IsShell);
        var thick = !settled && _m.ShellSections.Any(s => s.Thick) ? ThickPlate.Ways : [_way.Thick];
        bool[] ties = call == "AreaJointForceShell" ? [_way.Ties, !_way.Ties] : [_way.Ties];
        if (Shows(call)) return;
        if (thick.Count * ties.Length < 2) return;
        var (best, least) = (_way, int.MaxValue);
        foreach (var way in from b in ties from t in thick select (b, t))
        {
            _way = way;
            List<string> off = [];
            var odd = Odd(call);
            try { if (Rows(call, loadCase, _byObject.Contains(call), withRest: false) is var mine && Compare(Without(api, mine, odd), Without(mine, mine, odd), off, out _, HeldBack(call, loadCase)) is null && off.Count < least) (best, least) = (way, off.Count); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or IndexOutOfRangeException or AggregateException) { }
            if (least == 0) break;
        }
        _way = best;
    }

    /// <summary>A call is given up: every class of it, with why.</summary>
    internal void Drop(string call, string why)
    {
        lock (_lock)
        {
            _shown.Remove(call);
            if (_calls.TryGetValue(call, out var classes)) foreach (var k in classes.Keys.ToList()) classes[k] = why;
        }
    }

    /// <summary>The elements of a call that differ, to be read from the program for every load case worked out.</summary>
    internal IReadOnlyList<string> Rest(string call) { lock (_lock) return [.. _rest.GetValueOrDefault(call, [])]; }

    /// <summary>How far a very flat element's values may be from the program's, of the largest beside them, to be shown as worked out.</summary>
    internal const double Close = 1e-5;
    private readonly Dictionary<string, List<string>> _settled = new(StringComparer.Ordinal);

    /// <summary>Very flat elements found to be the program's own closely enough: they are as the others from now on.</summary>
    internal void Settle(string call, IReadOnlyList<string> elements)
    {
        lock (_lock)
        {
            _settled[call] = [.. _settled.GetValueOrDefault(call, []).Union(elements)];
            if (_rest.GetValueOrDefault(call, []).Except(elements).ToList() is { Count: > 0 } left) _rest[call] = left; else _rest.Remove(call);
        }
    }

    /// <summary>The worked out rows of some elements.</summary>
    internal Dictionary<string, NumericResults.Read> Of(string call, string loadCase, IReadOnlyList<string> elements)
    {
        var all = Rows(call, loadCase, _byObject.Contains(call), withRest: false);
        var elm = all.Texts.First(t => t.Name == "Elm").Values;
        var wanted = elements.ToHashSet(StringComparer.Ordinal);
        return Enumerable.Range(0, all.Rows).Where(i => wanted.Contains(elm[i])).GroupBy(i => elm[i]).ToDictionary(g => g.Key, g => NumericResults.Pick(all, g.ToList()), StringComparer.Ordinal);
    }

    /// <summary>Whether two reads of one element have the same rows and values to <see cref="Close"/> of the largest of their kind (forces, moments, stresses). The directions
    /// of principal values are left out: where two are nearly one, they turn with the last digit.</summary>
    internal static bool Near(NumericResults.Read api, NumericResults.Read mine, double times)
    {
        if (api.Rows != mine.Rows || api.Rows == 0) return false;
        foreach (var kind in mine.Numbers.Where(n => !n.Name.Contains("Angle", StringComparison.Ordinal) && !n.Name.Contains("Step", StringComparison.Ordinal)).GroupBy(n => n.Name[0]))
        {
            var (most, off) = (0.0, 0.0);
            foreach (var (name, values) in kind)
            {
                if (api.Numbers.FirstOrDefault(n => n.Name == name).Values is not { } theirs) return false;
                for (var i = 0; i < api.Rows; i++) { var v = theirs[i] / times; if (!double.IsFinite(values[i])) return false; most = Math.Max(most, Math.Abs(v)); off = Math.Max(off, Math.Abs(v - values[i])); }
            }
            if (off > Close * most + 1e-9) return false;
        }
        return true;
    }

    /// <summary>Whether the elements that differ were read from the program already (or that was given up, and is said).</summary>
    internal bool HasRest(string call)
    {
        lock (_lock) if (_differ.ContainsKey(call)) return true;
        return _cases.Select((c, i) => (c, i)).FirstOrDefault(x => Has(call, x.c) && !MemberModes(call, x.c)) is { c: not null } first && NumericResults.InFolder(_folder, call + RestOf, first.i);
    }

    /// <summary>What the program's own values of a call are multiplied by against its tables: 1 until a check has shown otherwise.</summary>
    internal double Times(string call) { lock (_lock) return _times.GetValueOrDefault(call, 1); }

    /// <summary>Keeps the program's rows of the elements that differ, for one load case.</summary>
    internal void KeepRest(string call, int at, IReadOnlyList<(string Element, NumericResults.Read Rows)> parts)
    {
        var all = new NumericResults.Read { Rows = parts.Sum(p => p.Rows.Rows) };
        // each part is one element's, named here: ETABS gives the shell strains without their names
        all.Texts.Add(("Elm", parts.SelectMany(p => Enumerable.Repeat(p.Element, p.Rows.Rows)).ToArray()));
        var times = Times(call);
        foreach (var name in Fields[call].Names)
            all.Numbers.Add((name, parts.SelectMany(p => p.Rows.Numbers.First(n => n.Name == name).Values.Take(p.Rows.Rows).Select(v => name.Contains("Angle", StringComparison.Ordinal) ? v : v / times)).ToArray()));
        NumericResults.Keep(_folder, call + RestOf, at, all);
    }

    /// <summary>Elements that differ could not be read from the program: said beside the call's results.</summary>
    internal void Differ(string call, string said) { lock (_lock) _differ[call] = said; }

    /// <summary>
    /// The size below which a shell's values are rounding in a load case with a temperature: 12 digits below what the
    /// heat would give if nothing could move. A slab free to grow has next to no force left once the two are taken from
    /// each other, 1e-5 kN/m out of 1,300 on Ehab's soil model (SAFE 20.1, 2026-12-24), and its last digits are not the
    /// program's or ours to know. 0 for every other load case.
    /// </summary>
    private double HeldBack(string call, string loadCase)
    {
        if (!IsShell(call) || KindOf(call, loadCase) != Heat || _y.Case(loadCase) is not { } c || Factors(loadCase, c, 0) is not { } f) return 0;
        double most = 0;
        foreach (var s in _m.Shells)
        {
            if (s.Why is not null) continue;
            var sec = _m.ShellSections[s.Section]; var mat = _m.Materials[sec.Material];
            var strain = Math.Abs(mat.Alpha * s.Loads.Where(l => l.Kind == SolvedMembers.LoadKind.Temperature).Sum(l => f[l.Pattern] * l.Values.MaxBy(Math.Abs)));
            var stress = strain * mat.E / (1 - mat.Nu);
            most = Math.Max(most, call switch { "AreaStrainShell" => strain, "AreaStressShell" => stress, "AreaForceShell" => stress * sec.Thickness, _ => stress * sec.Thickness * Side(s) } * Math.Abs(Scale(call, 0)));
        }
        return 1e-12 * most;
    }

    /// <summary>The length between a shell element's first two joints.</summary>
    private double Side(SolvedMembers.Shell s)
    {
        double sum = 0;
        for (var a = 0; a < 3; a++) sum += Math.Pow(_m.Xyz[3 * s.Joints[0] + a] - _m.Xyz[3 * s.Joints[1] + a], 2);
        return Math.Sqrt(sum);
    }

    /// <summary>
    /// The program's rows against the ones worked out: the same names in the same order, and each value within
    /// <see cref="Same"/> of its column's largest. Null when they are, with the elements that differ in
    /// <paramref name="off"/>. The angles are not compared (where a value is nearly the same all round, its direction is
    /// rounding); they come from values that are. ETABS 23.2 gives the shell strains a thousand
    /// times its own strain table's: a factor of ten to some power over all of them is allowed for that call.
    /// </summary>
    /// <param name="rounding">A size below which a difference is rounding (<see cref="HeldBack"/>).</param>
    internal static string? Compare(NumericResults.Read api, NumericResults.Read mine, List<string> off, out double times, double rounding = 0, IReadOnlyDictionary<string, double>? sums = null)
    {
        times = 1;
        if (api.Rows != mine.Rows) return $"the program gave {api.Rows:N0} rows, {mine.Rows:N0} were worked out";
        if (api.Rows == 0) return "the program gave no rows";
        foreach (var (name, b) in mine.Texts)
        {
            if (name == "LoadCase") continue;
            var a = api.Texts.FirstOrDefault(t => t.Name == name).Values;
            // shell strains given without their names (none at all, or empty ones) are held row by row by their values
            if (name != "StepType" && mine.Numbers.Any(n => n.Name == "E11Top") && (a is null || a.All(string.IsNullOrEmpty))) continue;
            if (a is null || a.Length < api.Rows) return $"the program gave no {name}";
            for (var i = 0; i < api.Rows; i++)
            {
                string x = (a[i] ?? "").Trim(), y = b[i].Trim();
                if (x != y && !(name == "StepType" && (x.Length == 0 && y == "Single Value"))) return $"row {i + 1}: {name} '{x}' from the program, '{y}' worked out";
            }
        }
        var elm = mine.Texts.First(t => t.Name == "Elm").Values;
        var bad = new HashSet<string>(StringComparer.Ordinal);
        var columns = mine.Numbers.Where(n => n.Name != "StepNum" && !n.Name.Contains("Angle", StringComparison.Ordinal)).Select(n => (n.Name, B: n.Values, A: api.Numbers.FirstOrDefault(x => x.Name == n.Name).Values)).ToList();
        if (columns.FirstOrDefault(c => c.A is null).Name is { } none) return $"the program gave no {none}, but {string.Join(", ", api.Texts.Select(t => t.Name).Concat(api.Numbers.Select(n => n.Name)))}";
        var biggest = columns.Select(c => c.A.Max(Math.Abs)).ToList();
        var all = biggest.Max();
        if (columns.Any(c => c.Name == "E11Top") && all > 0)
        {
            var own = columns.Max(c => c.B.Max(Math.Abs));
            if (own > 0 && Math.Round(Math.Log10(all / own)) is var power && Math.Abs(all / own / Math.Pow(10, power) - 1) < 1e-3) times = Math.Pow(10, power);
        }
        for (var k = 0; k < columns.Count; k++)
        {
            var (_, b, a) = columns[k];
            // a column that is nothing but rounding (the torsion of a model with none) is held to the others' size
            var most = Math.Max(Math.Max(rounding, Same * (sums?.GetValueOrDefault(columns[k].Name) ?? 0)) * times, Math.Max(Same * biggest[k], 1e-9 * all));
            for (var i = 0; i < a.Length; i++) if (!(Math.Abs(a[i] - times * b[i]) <= most)) bad.Add(elm[i]);
        }
        off.AddRange(bad);
        return null;
    }

    /// <summary>
    /// The largest value of each column beside the one worked out for it: a run that says only which elements differ does not say
    /// whether they are in other units or wrong (large-11, 2027-01-01).
    /// </summary>
    internal static string Apart(NumericResults.Read api, NumericResults.Read mine, double times)
    {
        var said = new List<string>();
        foreach (var (name, own) in api.Numbers)
        {
            if (name == "StepNum" || mine.Numbers.FirstOrDefault(n => n.Name == name).Values is not { } b || b.Length < api.Rows || own.Length < api.Rows || api.Rows == 0) continue;
            var at = Enumerable.Range(0, api.Rows).MaxBy(i => Math.Abs(own[i]));
            if (own[at] != 0) said.Add(FormattableString.Invariant($"{name} {own[at]:G6}, worked out {times * b[at]:G6}"));
        }
        return said.Count == 0 ? "" : "; largest of each: " + string.Join("; ", said.Take(8));
    }

    /// <summary>The program's rows of a few elements put in place of the worked out ones.</summary>
    private static void Put(NumericResults.Read read, NumericResults.Read theirs)
    {
        var elm = read.Texts.First(t => t.Name == "Elm").Values;
        var their = theirs.Texts.FirstOrDefault(t => t.Name == "Elm").Values ?? [];
        var queue = Enumerable.Range(0, theirs.Rows).Where(i => i < their.Length).GroupBy(i => their[i]).ToDictionary(g => g.Key, g => new Queue<int>(g), StringComparer.Ordinal);
        var columns = read.Numbers.Where(n => n.Name is not ("ObjSta" or "ElmSta" or "StepNum")).Select(n => (n.Values, Theirs: theirs.Numbers.FirstOrDefault(x => x.Name == n.Name).Values)).Where(c => c.Theirs is not null).ToList();
        for (var i = 0; i < elm.Length; i++)
            if (queue.TryGetValue(elm[i], out var q) && q.Count > 0) { var from = q.Dequeue(); foreach (var (v, t) in columns) v[i] = t[from]; }
    }
}
