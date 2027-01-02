using System.Globalization;
using System.Text.Json.Nodes;
using CsiProMax.Assistant.Tools;

namespace CsiProMax.Assistant.Etabs;

/// <summary>
/// The other sections of a steel member's auto select list with their ratios, as Acceptable Designs lists them in ETABS's interactive steel and composite forms (F103 of the full
/// test of 0.5.3; Ahmed 2027-01-02: what ETABS shows is to be there). ETABS's tables hold the chosen section only, so ETABS itself designs every member with each section of its
/// list, in the run copy and after all else is read, and its own summary table gives each ratio. Nothing is worked out here.
/// A member is kept only when the table names the section asked for in every design, and its own section gives back the values the Run's design gave. // ETABS itself
/// </summary>
internal static class AutoListDesigns
{
    internal const string Name = "Sections of the auto select lists";
    static readonly string[] Fields = ["UniqueName", "Design", "Section", "Ratio", "StudLayout", "BeamCamber"];

    /// <summary>A member: its list, and the section the Run's design gave it.</summary>
    internal sealed record Member(string Frame, string Own, IReadOnlyList<string> Sections);

    static int Code(object? answer) => Convert.ToInt32(answer, CultureInfo.InvariantCulture);

    /// <summary>Reads them; null when no member has a list, or with the reason in <paramref name="said"/> when it would take longer than <paramref name="most"/>.</summary>
    internal static JsonObject? Read(ICsiLink link, TimeSpan most, Func<bool> cancelled, List<string> said)
    {
        var rows = new JsonArray();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        foreach (var composite in new[] { false, true })
        {
            if (cancelled()) return null;
            var start = composite ? "Composite Beam Design Summary" : "Steel Frame Design Summary";
            if (link.Tables().FirstOrDefault(t => !t.Empty && t.Name.StartsWith(start, StringComparison.OrdinalIgnoreCase)) is not { } table) continue;
            var was = link.ReadTable(table.Key, null, null);
            if (At(was, "UniqueName") < 0 || At(was, "DesignSect") < 0 || Ratio(was) < 0) continue;
            var members = Members(link, was);
            if (members.Count == 0) continue;
            var rounds = members.Max(m => m.Sections.Count);
            if ((long)was.Rows.Count * rounds > 3_000)
            {
                said.Add($"Acceptable Designs lists the chosen section only: {was.Rows.Count:N0} members and lists of up to {rounds} sections are too many to design one section at a time.");
                continue;
            }
            try
            {
                foreach (var m in members) link.Raw("keep a member from choosing its section again", x => composite ? x.DesignCompositeBeam.SetAutoSelectNull(m.Frame) : x.DesignSteel.SetAutoSelectNull(m.Frame));
                var designs = new List<TableData>();
                for (var i = 0; i < rounds; i++)
                {
                    if (cancelled()) return null;
                    foreach (var m in members.Where(m => i < m.Sections.Count))
                        if (Code(link.Raw("set a design section", x => composite ? x.DesignCompositeBeam.SetDesignSection(m.Frame, m.Sections[i], false) : x.DesignSteel.SetDesignSection(m.Frame, m.Sections[i], false))) is not 0 and var no)
                            throw new EtabsException($"{link.Program.Name} answered {no} when {m.Sections[i]} was given to {m.Frame} for its design");
                    if (Code(link.Raw("design with the lists' sections", x => composite ? x.DesignCompositeBeam.StartDesign() : x.DesignSteel.StartDesign())) is not 0 and var not) throw new EtabsException($"{link.Program.Name} answered {not} when asked to design with the lists' sections");
                    PackSession.Forget(link); // a table read before is answered from what was kept
                    designs.Add(link.ReadTable(table.Key, null, null));
                    // The first design is each member's own section: when none gives its values back, the rest can't be trusted either.
                    if (i == 0 && !members.Exists(m => Same(was, designs[0], m))) { said.Add($"Acceptable Designs lists the chosen section only: designed again with its own section, {link.Program.Name} did not give the same values."); break; }
                    if (i + 1 < rounds && clock.Elapsed * ((double)rounds / (i + 1)) > most)
                    {
                        said.Add($"Acceptable Designs lists the chosen section only: designing with each of up to {rounds} sections would take {link.Program.Name} about {clock.Elapsed.TotalSeconds * rounds / (i + 1):0} s.");
                        break;
                    }
                }
                if (designs.Count == rounds) foreach (var r in Together(was, designs, members, composite, said)) rows.Add(r);
            }
            catch (Exception ex) when (ex is EtabsException or InvalidOperationException) { said.Add("Acceptable Designs lists the chosen section only: " + ex.Message); }
            finally { PackSession.Forget(link); }
        }
        return rows.Count == 0 ? null : new JsonObject { [Name] = new JsonObject { ["name"] = Name, ["fields"] = new JsonArray([.. Fields.Select(f => (JsonNode)f)]), ["rows"] = rows } };
    }

    // The members with an auto select list of more than one section, their own section first.
    static List<Member> Members(ICsiLink link, TableData table)
    {
        int frame = At(table, "UniqueName"), section = At(table, "DesignSect");
        var lists = new Dictionary<string, string[]>();
        var all = new List<Member>();
        foreach (var r in table.Rows.DistinctBy(r => r[frame]))
        {
            var list = (string)link.Raw("read a member's auto select list", m => { string own = "", auto = ""; return Code(m.FrameObj.GetSection(r[frame], ref own, ref auto)) == 0 ? auto ?? "" : ""; })!;
            if (list.Length == 0) continue;
            if (!lists.TryGetValue(list, out var sections))
                lists[list] = sections = (string[])link.Raw("read an auto select list", m =>
                {
                    int n = 0; string[] names = []; string start = "", notes = "", guid = "";
                    return Code(m.PropFrame.GetAutoSelectSteel(list, ref n, ref names, ref start, ref notes, ref guid)) == 0 ? (names ?? []).Take(n).ToArray() : Array.Empty<string>();
                })!;
            if (sections.Length > 1 && sections.Contains(r[section])) all.Add(new(r[frame], r[section], [r[section], .. sections.Where(s => s != r[section])]));
        }
        return all;
    }

    /// <summary>The rows of every member whose designs hold, in its list's order with its own section first.</summary>
    internal static List<JsonArray> Together(TableData was, IReadOnlyList<TableData> designs, IReadOnlyList<Member> members, bool composite, List<string> said)
    {
        var rows = new List<JsonArray>();
        var left = new List<string>();
        foreach (var m in members)
        {
            var own = m.Sections.Select((s, i) => (Section: s, Row: designs[i].Rows.FirstOrDefault(r => r[At(designs[i], "UniqueName")] == m.Frame), Table: designs[i])).ToList();
            if (!Same(was, designs[0], m) || own.Exists(x => x.Row is null || x.Row[At(x.Table, "DesignSect")] != x.Section)) { left.Add(m.Frame); continue; }
            foreach (var (s, r, t) in own)
                rows.Add([m.Frame, composite ? "composite" : "steel", s, r![Ratio(t)], At(t, "StudLayout") is >= 0 and var studs ? r[studs] : "", At(t, "BeamCamber") is >= 0 and var camber ? r[camber] : ""]);
        }
        if (left.Count > 0) said.Add($"Acceptable Designs lists the chosen section only for {left.Count} member{(left.Count == 1 ? "" : "s")} ({string.Join(", ", left.Take(6))}{(left.Count > 6 ? ", ..." : "")}): the designs with the other sections did not hold.");
        return rows;
    }

    static bool Same(TableData was, TableData now, Member m)
    {
        var a = was.Rows.FirstOrDefault(r => r[At(was, "UniqueName")] == m.Frame);
        var b = now.Rows.FirstOrDefault(r => r[At(now, "UniqueName")] == m.Frame);
        return a is not null && b is not null && was.Fields.SequenceEqual(now.Fields) && a[At(was, "DesignSect")] == m.Own && b[At(now, "DesignSect")] == m.Own && a[Ratio(was)] == b[Ratio(now)];
    }

    static int Ratio(TableData t) => Math.Max(At(t, "PMMRatio"), At(t, "OverallRatio"));
    static int At(TableData t, string name) { for (var i = 0; i < t.Fields.Count; i++) if (t.Fields[i].Equals(name, StringComparison.OrdinalIgnoreCase)) return i; return -1; }
}
