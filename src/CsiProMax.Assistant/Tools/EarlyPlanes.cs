using System.Globalization;
using CsiProMax.Assistant.Etabs;
using CsiProMax.ProgramFiles;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// SAP2000's table of its Plane-Stress and Plane-Strain areas, "Element Stresses - Area Planes", from the program's result files (<see cref="SolvedPlanes"/>;
/// Ahmed 2026-12-31: every result of a large model in seconds). Every value of six areas of four joints, even and uneven, with and without the bending modes,
/// is SAP2000 26.3's own (RS6, 2027-01-01). A model with one of three joints is left to the program whole: SAP2000 stops at it with "Error in recovering
/// Plane results" and gives no values to hold it against. Their joint forces are in a table they share with the shells, which comes from the program.
/// </summary>
internal static class EarlyPlanes
{
    internal const string Stresses = "Element Stresses - Area Planes";

    private static readonly string[] Fields = ["Area", "AreaElem", "Joint", "OutputCase", "CaseType", "StepType", "StepNum", "S11", "S22", "S33", "S12", "SMax", "SMin", "SAngle", "SVM"];

    /// <summary>The table with its combinations; null for a model without planes, or with one that is not worked out.</summary>
    internal static TableData? Make(SolvedResults solved, IReadOnlyList<string> cases, IReadOnlyDictionary<string, Combos.Def> defs, Func<bool>? stop = null)
    {
        var planes = solved.Members.Planes;
        var work = new SolvedPlanes(solved.Members);
        if (planes.Count == 0 || work.Why is not null || planes.Any(p => p.Joints.Length != 4)) return null;
        var objects = SolvedResults.ObjectsOf(planes.Select(p => p.Name).ToList(), always: false);
        double force = solved.ForceScale, stress = force / (solved.LengthScale * solved.LengthScale);
        var rows = new List<string[]>();
        foreach (var name in cases)
        {
            if (stop?.Invoke() == true) return null;
            if (EarlySolids.Worked(solved, name, planes.Count, 4 * SolvedPlanes.PerJoint, (i, u, f, v) => work.Work(i, u, f, v), k => k % SolvedPlanes.PerJoint < 4 ? stress : force) is not { } all) continue;
            var type = solved.IsModes(name) ? "LinModal" : solved.IsSpectrum(name) ? "LinRespSpec" : solved.HistoryOf(name) is not null ? "LinModHist" : "LinStatic";
            foreach (var (step, number, values) in all)
            {
                if (rows.Count + 4L * planes.Count > EarlySolids.Most) return null;
                for (var i = 0; i < planes.Count; i++)
                    for (var c = 0; c < 4; c++)
                        rows.Add([objects[i], planes[i].Name, solved.JointName(planes[i].Joints[c]), name, type, step, number,
                            .. Enumerable.Range(c * SolvedPlanes.PerJoint, 4).Select(k => values[i][k].ToString("G10", CultureInfo.InvariantCulture))]);
            }
        }
        if (rows.Count == 0) return null;
        var data = new TableData([.. Fields.Take(11)], rows);
        if (defs.Count > 0) data = Combos.WithCombos(data, defs, [.. defs.Keys], [], Stresses);
        return new(Fields, [.. data.Rows.Select(r => (string[])[.. r, .. Principals(r)])]);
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
