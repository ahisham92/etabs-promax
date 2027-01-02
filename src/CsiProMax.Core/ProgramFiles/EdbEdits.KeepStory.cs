using System.Globalization;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>Story Data > Delete Story > Keep Existing Structure at Story, in ETABS 23.2's own file (ST2K and ST3K of script ST1,
/// 2026-12-23): no object's record goes or comes. The story and its level guide go and the story above takes its height; the
/// joints that were on it are on the story above, each on a new plan point; and the frames and areas with a corner there, or that run
/// past it, stand on bays of their own.</summary>
public sealed partial class EdbEdits
{
    /// <summary>A line or area label the kept structure needs: the objects that take it, its plan points by name, and how many stories
    /// below its own each of them is (a line's second is its top, 0).</summary>
    public sealed record KeptBay(string Label, IReadOnlyList<string> Objects, IReadOnlyList<string> Points, IReadOnlyList<int> Below);

    /// <param name="points">The plan points of the story's joints, by name, and each one's new point.</param>
    /// <param name="named">The Engine's plan points, for the names of the joints that stand alone.</param>
    public void KeepStory(string name, IReadOnlyDictionary<string, string> points, IReadOnlyList<CsiProMax.Model.PlanPoint> named, IReadOnlyList<KeptBay> lines, IReadOnlyList<KeptBay> areas)
    {
        var stories = Stories();
        if (IsSafe20 || !stories.All(s => Is(s, "Story", 3))) throw Refused("stories not of format 3, the one ST2K had");
        var k = stories.FindIndex(s => s.Field("Name")?.Text == name);
        if (k < 0) throw new InvalidDataException($"The model has no story {name}.");
        // The top story's structure goes to the story below it, its joints above that one (F03, 2026-12-31).
        var top = k == 0;
        if (top && stories.Count < 3) throw Refused($"deleting {name} and keeping its structure: the model has no other story");
        if (k == stories.Count - 1) throw Refused($"deleting {name}, the base");
        var number = k + 1; // counted from the top; the story above is k, and what is on the top one stays on 1
        var t = Model.Section(1).All("Tower").Single().Items!;
        var guides = t[8].Items ?? throw NoTemplate("the tower's level guides");
        var guide = guides.FirstOrDefault(g => g.Class == "Guide" && g.Field("Name")?.Text == name) ?? throw NoTemplate($"the level guide of {name}");
        var joints = List(ObjectsSection, JointList, "joints");
        var frames = List(ObjectsSection, FrameList, "frames");
        var shells = List(ObjectsSection, ShellList, "areas");
        foreach (var j in joints) if (!Is(j, "Joint", 8)) throw Refused($"joint {j.Items![JName].Text} of format {j.Format}");
        foreach (var f in frames) if (!Is(f, "Frame", 17)) throw Refused($"frame {f.Items![FName].Text} of format {f.Format}");
        foreach (var sh in shells) if (!Is(sh, "Shell", 30)) throw Refused($"area {sh.Items![SName].Text} of format {sh.Format}");
        foreach (var a in Model.Section(LoadsSection).All("AutoSeismicLoad")) { if (a.Format != 10) throw Refused($"an auto seismic load of format {a.Format}"); NoEccentricityList(a); }
        foreach (var a in Model.Section(LoadsSection).All("AutoWindLoad")) if (a.Format != 11) throw Refused($"an auto wind load of format {a.Format}");
        var height = stories[top ? 1 : k - 1].Field("Elevation")!.Double - stories[k].Field("Elevation")!.Double;

        // The joints on it: on the story above, each on the plan point made for it.
        var plan = List(BaysSection, PointNameList, "plan points");
        int At(string point) => plan.FindIndex(p => p.Field("Name")!.Text == point) is >= 0 and var i ? i + 1 : throw new InvalidDataException($"The model has no plan point {point}.");
        foreach (var (old, made) in points)
        {
            var from = plan[At(old) - 1];
            var (x, y, dz) = (from.Field("X")!.Double, from.Field("Y")!.Double, Math.Round(from.Field("DZ")!.Double + height, 9));
            if (plan.Find(p => p.Field("Name")!.Text == made) is { } there)
            {
                if (SamePlace(there.Field("X")!.Double, x) && SamePlace(there.Field("Y")!.Double, y) && SamePlace(there.Field("DZ")!.Double, dz)) continue;
                // A plan point the text file never shows (the run copy's 16 user joints on their own, points 41 and 396 to 788) has the name
                // the Engine found free: it takes the next free one, and stays where it is.
                var n = 1;
                while (points.Values.Contains(n.ToString(CultureInfo.InvariantCulture)) || named.Any(p => p.Name == n.ToString(CultureInfo.InvariantCulture)) || plan.Any(p => p.Field("Name")!.Text == n.ToString(CultureInfo.InvariantCulture))) n++;
                SetText(there.Field("Name")!, n.ToString(CultureInfo.InvariantCulture));
            }
            AppendPoint(plan, x, y, made, dz);
        }
        foreach (var j in joints.Where(j => j.Items![JStory].Number == number))
        {
            var old = (int)j.Items![JNumber].Number;
            if (points.TryGetValue(plan[old - 1].Field("Name")!.Text, out var made)) j.Items[JNumber].Number = At(made);
            else
            {
                // A joint with nothing on it (joint 4778 of the run copy), which the text file never shows: a plan point too, by
                // the name the Engine has for the place when it shows the joint.
                var (x, y, dz) = (plan[old - 1].Field("X")!.Double, plan[old - 1].Field("Y")!.Double, Math.Round(plan[old - 1].Field("DZ")!.Double + height, 9));
                var there = PointAt(plan, x, y, dz);
                var engine = named.FirstOrDefault(p => SamePlace(p.X, x) && SamePlace(p.Y, y) && SamePlace(p.Below, dz))?.Name;
                if (there is null)
                {
                    there = plan[AppendPoint(plan, x, y, engine is not null && plan.All(p => p.Field("Name")!.Text != engine) ? engine : PointName(plan), dz) - 1];
                    there.Items![11].Number = plan[old - 1].Items![11].Number; // the program's own mark: a diaphragm's centre is on such a point
                }
                j.Items[JNumber].Number = plan.IndexOf(there) + 1;
            }
            orphanPoints.Add(old);
        }

        // The bays: each label the kept structure needs, on the bay list of the objects that take it; a bay no object stands on goes.
        var lists = Model.Section(BaysSection).Items!;
        int LineList(Value f) => f.Field("Kind2")?.Number == NullLineKind2 ? NullLineBayList : f.Items![FKind].Number == BeamKind ? BeamBayList : (int)f.Items[8].Number;
        int AreaList(Value sh) => sh.Items![SBayList].Number == NullAreaBayKind ? NullAreaBayList : sh.Items[SOpening].Number != 0 ? OpeningBayList : sh.Items[SBayList].Number == WallBayKind ? WallBayList : FloorBayList;
        void Bays(IReadOnlyList<KeptBay> made, List<Value> all, Func<string, Value> find, Func<Value, int> listOf, int field, string cls)
        {
            var touched = new HashSet<(int List, Value Bay)>();
            foreach (var bay in made)
            {
                var records = bay.Objects.Select(find).ToList();
                var of = records.Select(listOf).Distinct().ToList();
                if (of.Count != 1 || lists.ElementAtOrDefault(of[0])?.Items is not { } bays) throw Refused($"label {bay.Label} for objects of {of.Count} kinds");
                var at = bays.FindIndex(b => b.Items![1].Text == bay.Label);
                if (at < 0)
                {
                    var like = bays[(int)records[0].Items![field].Number - 1];
                    if (!Is(like, cls, 1)) throw Refused($"label {like.Field("Name")?.Text} of format {like.Format}");
                    var fresh = Fresh(like);
                    SetText(fresh.Items![1], bay.Label);
                    if (cls == "LineBay")
                    {
                        (fresh.Field("PointI")!.Number, fresh.Field("PointJ")!.Number) = (At(bay.Points[0]), At(bay.Points[1]));
                        fresh.Items[6].Number = bay.Below[0];
                    }
                    else
                    {
                        var corners = fresh.Items[5].Items ?? [];
                        if (corners.Count != bay.Points.Count) throw Refused($"area {bay.Label} of {bay.Points.Count} corners on a bay of {corners.Count}");
                        var was = corners.Select(c => c.Number).ToList();
                        for (var c = 0; c < corners.Count; c++) corners[c].Number = At(bay.Points[c]);
                        if (fresh.Items[6].Items is { } below) for (var c = 0; c < below.Count && c < bay.Below.Count; c++) below[c].Number = bay.Below[c];
                        foreach (var end in new[] { "PanelPointI", "PanelPointJ" })
                            if (fresh.Field(end) is { Number: > 0 } panel && was.IndexOf(panel.Number) is >= 0 and var c) panel.Number = corners[c].Number;
                        // A level floor was in ST1 and a wall in F02 and F03: a sloping floor's bay goes by the same rule, which no save shows.
                        if (of[0] == FloorBayList && bay.Below.Any(b => b != 0)) NotProvenInEtabs($"sloping area {bay.Label}, kept from story {name}");
                    }
                    bays.Add(fresh);
                    at = bays.Count - 1;
                }
                foreach (var r in records)
                {
                    touched.Add((of[0], bays[(int)r.Items![field].Number - 1]));
                    r.Items[field].Number = at + 1;
                }
            }
            foreach (var (list, bay) in touched)
            {
                var (bays, at) = (lists[list].Items!, lists[list].Items!.IndexOf(bay) + 1);
                var here = all.Where(o => listOf(o) == list).ToList();
                if (here.Any(o => o.Items![field].Number == at)) continue;
                bays.RemoveAt(at - 1);
                foreach (var o in here) if (o.Items![field].Number > at) o.Items[field].Number--;
            }
        }
        Bays(lines, frames, FindFrame, LineList, FBay, "LineBay");
        Bays(areas, shells, FindArea, AreaList, SBay, "AreaBay");
        DropOrphanPoints(joints);

        // The story goes; what is counted from the top from here down is one less, what was on it the story above's.
        if (!top) SetDouble(stories[k - 1].Field("Height")!, Math.Round(stories[k - 1].Field("Height")!.Double + stories[k].Field("Height")!.Double, 9));
        var storyList = t[10].Items ?? throw NoTemplate("the tower's stories");
        storyList.Remove(stories[k]);
        foreach (var st in storyList) if (st.Items![2].Number == number) st.Items[2].Number = 0; else if (st.Items[2].Number > number) st.Items[2].Number--;
        guides.Remove(guide);
        t[6].Number--;
        t[7].Number = guides.Count;
        t[9].Number--;
        IEnumerable<Value> numbers = joints.Select(j => j.Items![JStory]).Concat(frames.Select(f => f.Items![FStory])).Concat(shells.Select(sh => sh.Items![SStory]));
        var others = TendonStories().Concat(GaugeStories()).Concat(StripStories()).Concat(WalkingStories())
            .Concat(Model.Section(DesignSection).All("WallOverwrite").Select(w => w.Field("StoryNumber")).OfType<Value>())
            .Concat(Model.Section(LoadsSection).All("AutoSeismicLoad").Select(a => a.Items![20])).Concat(Model.Section(LoadsSection).All("AutoWindLoad").Select(a => a.Items![11]))
            .Concat(SelectedStories()).ToList();
        // An auto load that starts at the story starts at the one below it, which takes its number (F21, 2026-12-31).
        foreach (var n in Model.Section(LoadsSection).All("AutoSeismicLoad").Select(a => a.Items![22]).Concat(Model.Section(LoadsSection).All("AutoWindLoad").Select(a => a.Items![13]))) if (n.Number > number) n.Number--;
        // Loads, strips, gauges and wall overwrites of the story are proven by F13 and F21; no save shows a tendon's.
        if (TendonStories().Any(n => n.Number == number)) NotProvenInEtabs($"a tendon of story {name} given to the story above it");
        // What stands on the top story then has the top story's mark, joints and frames, when a frame on it had: all of it in F02 and F21,
        // where some had, nothing in F13, where none did.
        static Value? Mark(Value x, int flags) => x.Items![flags].Items is { Count: > 0 } f ? f[0] : null;
        var (upperJoints, upperFrames) = (joints.Where(j => j.Items![JStory].Number <= 2).ToList(), frames.Where(f => f.Items![FStory].Number <= 2).ToList());
        if ((top || number == 2) && (upperFrames.Count == 0 || upperFrames.Any(f => f.Items![FStory].Number == 1 && Mark(f, 127) is { Number: 1 })))
            foreach (var mark in upperJoints.Select(j => Mark(j, 20)).Concat(upperFrames.Select(f => Mark(f, 127))).OfType<Value>()) mark.Number = 1;
        foreach (var n in numbers.Concat(others).ToList()) if (top ? n.Number > number : n.Number >= number) n.Number--;
        // Slab rebar counts its story from the bottom, the base 0: the kept story's place is the story above's now.
        foreach (var n in SlabRebars().Select(r => r.Items![2])) if (n.Number > stories.Count - number - (top ? 1 : 0)) n.Number--;
        Changed();
    }
}
