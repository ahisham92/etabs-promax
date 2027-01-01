using System.Globalization;
using CsiProMax.Assistant.Etabs;
using CsiProMax.ProgramFiles;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// SAP2000's table of its Plane-Stress and Plane-Strain areas, "Element Stresses - Area Planes", from the program's result files (<see cref="SolvedPlanes"/>;
/// Ahmed 2026-12-31: every result of a large model in seconds). Every value of six areas of four joints, even and uneven, with and without the bending modes,
/// is SAP2000 26.3's own (RS6, 2027-01-01). One of three joints has no rows, as SAP2000 itself has no stresses of it. Their joint forces are in a table they share with the shells, which comes from the program.
/// </summary>
internal static class EarlyPlanes
{
    internal const string Stresses = "Element Stresses - Area Planes";

    private static readonly string[] Fields = ["Area", "AreaElem", "Joint", "OutputCase", "CaseType", "StepType", "StepNum", "S11", "S22", "S33", "S12", "SMax", "SMin", "SAngle", "SVM"];

    /// <summary>
    /// The table with its combinations; null for a model without planes of four joints, or with one that is not worked out. A plane of three joints has no rows:
    /// SAP2000 26.3 has no stresses of one itself (its table stops with "Error in recovering Plane results" and its API answers 0 everywhere, RS5 and RS6,
    /// 2027-01-01), and that error takes the other planes' with it, which are given here. <see cref="Without"/> names them.
    /// </summary>
    internal static TableData? Make(SolvedResults solved, IReadOnlyList<string> cases, IReadOnlyDictionary<string, Combos.Def> defs, Func<bool>? stop = null)
    {
        var planes = solved.Members.Planes;
        var work = new SolvedPlanes(solved.Members);
        if (planes.Count == 0 || work.Why is not null || !planes.Any(p => p.Joints.Length == 4)) return null;
        var four = Enumerable.Range(0, planes.Count).Where(i => planes[i].Joints.Length == 4).ToList();
        var objects = SolvedResults.ObjectsOf(planes.Select(p => p.Name).ToList(), always: false);
        double force = solved.ForceScale, stress = force / (solved.LengthScale * solved.LengthScale);
        var rows = new List<string[]>();
        foreach (var name in cases)
        {
            if (stop?.Invoke() == true) return null;
            if (EarlySolids.Worked(solved, name, four.Count, 4 * SolvedPlanes.PerJoint, (i, u, f, v) => work.Work(four[i], u, f, v), k => k % SolvedPlanes.PerJoint < 4 ? stress : force, pull: (i, u, f, v) => work.Pull(four[i], u, f, v)) is not { } all) continue;
            var type = solved.TypeOf(name, EarlySolids.Ritz);
            foreach (var (step, number, values) in all)
            {
                if (rows.Count + 4L * four.Count > EarlySolids.Most) return null;
                for (var k0 = 0; k0 < four.Count; k0++)
                    for (var (i, c) = (four[k0], 0); c < 4; c++)
                        rows.Add([objects[i], planes[i].Name, solved.JointName(planes[i].Joints[c]), name, type, step, number,
                            .. Enumerable.Range(c * SolvedPlanes.PerJoint, 4).Select(k => values[k0][k].ToString("G10", CultureInfo.InvariantCulture))]);
            }
        }
        if (rows.Count == 0) return null;
        var data = new TableData([.. Fields.Take(11)], rows);
        if (defs.Count > 0) data = Combos.WithCombos(data, defs, [.. defs.Keys], [], Stresses);
        return new(Fields, [.. data.Rows.Select(r => (string[])[.. r, .. Principals(r)])]);
    }

    internal const string Forces = "Element Joint Forces - Areas";

    /// <summary>
    /// The planes' joint forces as a table of their own, of a model without shells: with shells they stand in the shells' table
    /// (<see cref="SolvedResults.WithPlanes"/>), unless they are asked for <paramref name="alone"/>. A load case that can't be worked out has no rows.
    /// </summary>
    internal static TableData? JointForces(SolvedResults solved, IReadOnlyList<string> cases, IReadOnlyDictionary<string, Combos.Def> defs, Func<bool>? stop = null, bool alone = false)
    {
        if (!solved.HasPlanes || !alone && solved.Members.Shells.Count > 0) return null;
        var rows = new List<string[]>();
        foreach (var name in cases)
        {
            if (stop?.Invoke() == true) return null;
            if (solved.PlaneForces(name) is not { } read) continue; // one that did not run, or comes with the program's own table
            if (rows.Count + read.Rows > EarlySolids.Most) return null;
            string[] T(string n) => read.Texts.First(t => t.Name == n).Values;
            double[] N(string n) => read.Numbers.First(t => t.Name == n).Values;
            string[] o = T("Obj"), e = T("Elm"), p = T("PointElm"), s = T("StepType"); var k = N("StepNum"); var f = new[] { "F1", "F2", "F3" }.Select(N).ToArray();
            var type = solved.TypeOf(name, EarlySolids.Ritz);
            for (var i = 0; i < read.Rows; i++)
                rows.Add([o[i], e[i], p[i], name, type, s[i] == "Single Value" ? "" : s[i], k[i] == 0 ? "" : k[i].ToString(CultureInfo.InvariantCulture), .. f.Select(v => EarlySolids.Text(v[i])), "0", "0", "0"]);
        }
        if (rows.Count == 0) return null;
        var data = new TableData(["Area", "AreaElem", "Joint", "OutputCase", "CaseType", "StepType", "StepNum", "F1", "F2", "F3", "M1", "M2", "M3"], rows);
        return defs.Count > 0 ? Combos.WithCombos(data, defs, [.. defs.Keys], [], Forces) : data;
    }

    /// <summary>The planes of three joints, which the table has no rows of, in a sentence; empty without any.</summary>
    internal static string Without(SolvedResults solved, CsiProgram program)
    {
        var three = solved.Members.Planes.Where(p => p.Joints.Length == 3).Select(p => p.Name).ToList();
        return three.Count == 0 ? "" : $"{Stresses}: {program.Name} itself gives no stresses of an area of three joints, so there are none for {string.Join(", ", three.Take(5))}{(three.Count > 5 ? $" and {three.Count - 5} more" : "")}.";
    }

    /// <summary>
    /// The largest and smallest of the three principal stresses (the one across the plane is S33), the angle from axis 1 to the largest, and the von Mises
    /// stress. The angle is 0 when S33 is the largest; all four are 0 in a spectrum and an envelope.
    /// </summary>
    private static string[] Principals(string[] row)
    {
        if (row[5] is "Max" or "Min") return ["0", "0", "0", "0"];
        var v = row[7..11].Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToArray();
        double middle = (v[0] + v[1]) / 2, half = (v[0] - v[1]) / 2, size = Math.Sqrt(half * half + v[3] * v[3]), high = middle + size, low = middle - size;
        var angle = high < v[2] ? 0 : Math.Atan2(v[3], half) * 90 / Math.PI;
        var mises = Math.Sqrt(((high - low) * (high - low) + (low - v[2]) * (low - v[2]) + (v[2] - high) * (v[2] - high)) / 2);
        return [EarlySolids.Text(Math.Max(high, v[2])), EarlySolids.Text(Math.Min(low, v[2])), EarlySolids.Text(angle), EarlySolids.Text(mises)];
    }
}
