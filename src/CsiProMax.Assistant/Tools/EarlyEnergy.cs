using System.Globalization;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Model;

namespace CsiProMax.Assistant.Tools;

/// <summary>
/// SAP2000's two tables of energy, made from the numbers its own result files keep of every step of a nonlinear static case (Ahmed 2027-01-01: every result line closed for 0.5.2):
/// equal to its tables on RS2N and RS15, SAP2000 26.3. A table is left to SAP2000 where a case has energy of a kind not met yet, spent in links or dampers.
/// </summary>
internal static class EarlyEnergy
{
    internal const string Total = "Total Energy Components", Groups = "Element Nonlinear Energy By Group";

    private static readonly string[] When = ["OutputCase", "CaseType", "StepType", "StepNum"];

    internal static List<(string Name, TableData Data)> Make(SolvedResults solved, StructuralModel model, IReadOnlyList<string> cases, IReadOnlyDictionary<string, Combos.Def> defs, Func<bool>? stop = null)
    {
        static string N(double v) => v == 0 ? "0" : v.ToString("G15", CultureInfo.InvariantCulture);
        List<string[]> total = [], ours = [], still = [], stillOurs = []; // the last two: a row of nothing for every other load case, which a combination with one needs
        var groups = GroupDefs.Groups(model).Where(g => !g.Name.Equals("ALL", StringComparison.OrdinalIgnoreCase)).Select(g => (g.Name, Areas: g.Members.Where(x => x.Type == "AREA").Select(x => (x.Label, x.Story)).ToHashSet())).Prepend(("ALL", [])).ToList();
        // (an area of SAP2000's has one name, its label, whatever story it lies in: RS24's group of a slab and solids)
        var names = model.AreaAssigns.GroupBy(a => a.UniqueName is { Length: > 0 } own ? own : a.Label).ToDictionary(g => g.Key, g => (g.First().Label, g.First().Story), StringComparer.Ordinal);
        var whose = SolvedResults.ObjectsOf(solved.Members.Shells.Select(s => s.Name).ToList(), always: false).Select(o => names.GetValueOrDefault(o.Trim(), (o.Trim(), ""))).ToArray();
        // (a solid or a plane spends nothing: a group of each kind of them alone is all 0 in SAP2000 26.3's own table. With planes in the model SAP2000 cannot read its own numbers of some groups,
        // says so in a box of its own and leaves them out, the whole model's too; they are here, and only where no shell spends anything either, which is all that was seen beside planes: RS24, RS26, 2027-01-01)
        bool planes = solved.Members.Planes.Count > 0, known = true;
        foreach (var name in cases)
        {
            if (stop?.Invoke() == true) return [];
            var type = solved.TypeOf(name, EarlySolids.Ritz);
            if (type == "LinModal") continue;
            if (type != "NonStatic")
            {
                foreach (var step in type == "LinRespSpec" ? ["Max"] : type is "LinStatic" ? [""] : new[] { "Max", "Min" })
                {
                    still.Add([name, type, step, "", .. Enumerable.Repeat("0", 7)]);
                    foreach (var (g, _) in groups) stillOurs.Add([g, name, type, step, "", "0", "0", "0", "0"]);
                }
                continue;
            }
            if (solved.EnergyOf(name, known) is not var (energy, shells)) return [];
            foreach (var (step, of) in energy.Count == 1 && energy[0].Last ? [("Last Step", (Func<IEnumerable<double>, double>)Enumerable.Last)] : new (string, Func<IEnumerable<double>, double>)[] { ("Max", Enumerable.Max), ("Min", Enumerable.Min) })
            {
                total.Add([name, type, step, "", .. Enumerable.Range(0, 7).Select(k => N(of(energy.Select(e => e.Seven[k]))))]);
                if (shells is null || planes && shells.Exists(v => v.Any(x => x != 0))) { known = false; continue; }
                foreach (var (g, areas) in groups)
                    ours.Add([g, name, type, step, "", "0", N(of(shells.Select(v => v.Where((_, k) => g == "ALL" || areas.Contains(whose[k])).Sum()))), "0", "0"]);
            }
        }
        if (total.Count == 0) return [];
        var made = new List<(string, TableData)>();
        // a combination's total energy is 0 whatever is in it
        string[] fields = [.. When, "Input", "Kinetic", "Potential", "ModalDamp", "LinkDampers", "LinkHystrtc", "Error"];
        var nothing = With(Total, new(fields, [.. total.Select(r => (string[])[.. r[..4], .. Enumerable.Repeat("0", 7)]), .. still]));
        made.Add((Total, new(fields, [.. total, .. nothing.Where(r => r[1] == "Combination")])));
        if (known)
            made.Add((Groups, new(["Group", .. When, "EnergyDamp", "EnergyHyst", "SuppEnergyDamp", "SuppEnergyHyst"], [.. With(Groups, new(["Group", .. When, "EnergyDamp", "EnergyHyst", "SuppEnergyDamp", "SuppEnergyHyst"], [.. ours, .. stillOurs])).Where(r => r[2] is "NonStatic" or "Combination")])));
        return made;

        IReadOnlyList<string[]> With(string name, TableData data) => defs.Count > 0 ? Combos.WithCombos(data, defs, [.. defs.Keys], [], name).Rows : data.Rows;
    }
}

internal sealed partial class SolvedResults
{
    /// <summary>
    /// A nonlinear static case's energy in the units shown, for the steps its tables show: in, moving, stored, and spent in modes, dampers and links, and what does not balance; and what each
    /// shell adds to the hysteretic one (null where that is not known). Null when the files have some of a kind not known yet.
    /// </summary>
    internal (List<(double[] Seven, bool Last)> Energy, List<double[]>? Shells)? EnergyOf(string loadCase, bool shells)
    {
        lock (_lock)
            try
            {
                if (_y.Case(loadCase) is not { } c || RowsOfNonlinear(c) is not (1 or 3) || _y.GetEnergy(c) is not { } all || all.Any(v => v[3..10].Any(x => x != 0))) return null;
                var last = RowsOfNonlinear(c) == 3;
                var steps = last ? [c.Steps - 1] : Enumerable.Range(0, c.Steps).ToArray();
                var by = ForceScale * LengthScale;
                List<double[]>? each = shells ? [] : null;
                foreach (var t in steps)
                {
                    if (!_y.LinksOnlyStore(c, t)) return null;
                    if (each is null || Members.Shells.Count == 0) { each?.Add([]); continue; }
                    if (_y.GetShellEnergy(c, t) is { } own && own.Length == Members.Shells.Count) each.Add([.. own.Select(v => v * by)]); else each = null;
                }
                return ([.. steps.Select(t => all[t]).Select(v => (new[] { by * (v[0] - v[10]), 0, by * v[2], 0, 0, 0, by * v[1] }, last))], each);
            }
            catch (IOException) { return null; }
            finally { _y.Dispose(); }
    }
}
