namespace CsiProMax.ProgramFiles;

static partial class TowerEdits
{
    const int Joints = 0, Frames = 1, Shells = 2, PlanPoints = 0, WallBays = 6, FloorBays = 7; // lists of section 4 and of section 3

    /// <summary>The lowest of a tower's stories (top first) at or above a height; a joint above the top one goes with the top one.</summary>
    static (int Story, double Below) Hang(List<double> levels, double z)
    {
        var k = Math.Max(0, levels.FindLastIndex(e => e >= z - 1e-6));
        var below = Math.Round(levels[k] - z, 9);
        return (k + 1, Math.Abs(below) < 1e-9 ? 0 : below);
    }

    /// <summary>Whether an object of another tower stands on a joint of this one, as Assign leaves it.</summary>
    internal static bool Lends(ProgramModel model, string name) => Lent(model, name).Any();

    /// <summary>The towers whose objects stand on another tower's joints, and the towers those joints are of.</summary>
    internal static HashSet<string> Sharing(ProgramModel model)
    {
        var names = TowerRecords.TowersOf(model.Section(1)).Select(t => t.Field("Name")!.Text).ToList();
        return [.. names.SelectMany(n => Lent(model, n).SelectMany(x => new[] { n, names[x.Tower - 1] }))];
    }

    static IEnumerable<(Value Joint, int Tower)> Lent(ProgramModel model, string name)
    {
        var objects = model.Section(4).Items!;
        var from = Tower(model, name).At + 1;
        return (objects[Frames].Items ?? []).Select(f => (f, 5)).Concat((objects[Shells].Items ?? []).Select(a => (a, 6))).Where(x => x.Item1.Items![4].Number != from)
            .SelectMany(x => x.Item1.Items![x.Item2].Items!.Select(e => (Joint: objects[Joints].Items![(int)e.Number - 1], Tower: (int)x.Item1.Items[4].Number))).Where(x => x.Joint.Items![3].Number == from).DistinctBy(x => x.Joint).ToList();
    }

    /// <summary>Before a tower goes: its joints that another tower's objects stand on become that tower's, on the plan points those
    /// objects' bays have (C1 and C2 of refused-3, 2026-12-31: U3's T1 given up into T2). Returns the plan points they stood on.</summary>
    internal static List<string> GiveJoints(ProgramModel model, string name)
    {
        var towers = TowerRecords.TowersOf(model.Section(1));
        var points = model.Section(3).Items![PlanPoints].Items!;
        var stood = new HashSet<int>();
        foreach (var (joint, tower) in Lent(model, name))
        {
            var j = joint.Items!;
            var (story, below) = Hang([.. TowerRecords.StoriesOf(towers[tower - 1]).Select(s => s.Field("Elevation")!.Double)], j[9].Double);
            var at = points.FindIndex(p => Math.Abs(p.Field("X")!.Double - j[7].Double) < 1e-6 && Math.Abs(p.Field("Y")!.Double - j[8].Double) < 1e-6 && Math.Abs(p.Field("DZ")!.Double - below) < 1e-6);
            if (at < 0) throw new InvalidDataException($"Not changed without the program: deleting tower {name}, whose joint {j[0].Text} an object of another tower stands on.");
            stood.Add((int)j[1].Number);
            (j[1].Number, j[2].Number, j[3].Number) = (at + 1, story, tower);
        }
        List<string> left = [.. stood.Select(n => points[n - 1].Field("Name")!.Text)];
        new EdbEdits(model).DropPointsAlone(stood);
        return left;
    }

    /// <summary>Takes out those of these plan points that nothing stands on once the tower has gone: ETABS keeps none (C1).</summary>
    internal static void DropPoints(ProgramModel model, ICollection<string> names)
    {
        var points = model.Section(3).Items![PlanPoints].Items ?? [];
        new EdbEdits(model).DropPointsAlone([.. Enumerable.Range(1, points.Count).Where(n => names.Contains(points[n - 1].Field("Name")!.Text))]);
    }

    /// <summary>Assign > Assign Objects to Tower as ETABS 23.2 saved it (U3 of 2026-12-31: beam B1 and column C1 of T1 given to T2). The
    /// object keeps its joints, which stay the first tower's with their supports and loads; only its tower, its story and its bay
    /// change. Its bay, under the label and on the points the
    /// Engine's model gives it, stands on plan points of the other tower's levels: the joint's place, and how far it is under the lowest
    /// story at or above it. A floor or a wall goes the same way, which no save shows yet.</summary>
    internal static void Assign(ProgramModel model, IReadOnlyDictionary<string, string> frames, IReadOnlyDictionary<string, string> areas, IReadOnlyList<CsiProMax.Model.PlanPoint> named, string to)
    {
        static InvalidDataException No(string what) => new($"Not changed without the program: {what} given to another tower.");
        var s1 = model.Section(1);
        var elevations = TowerRecords.TowersOf(s1).Select(t => TowerRecords.StoriesOf(t).Select(s => s.Field("Elevation")!.Double).ToList()).ToList(); // top first
        var target = Tower(model, to).At;
        var bays = model.Section(3).Items!;
        var objects = model.Section(4).Items!;
        var (joints, points) = (objects[Joints].Items!, bays[PlanPoints].Items!);
        static int ListOf(Value area) => area.Items![12].Number == 4 || area.Items[17].Number != 0 ? 8 : area.Items[11].Number == 1 || area.Items[11].Number == 2 && area.Items[12].Number == 1 ? WallBays : FloorBays; // as EdbEdits.DeleteAreaAnywhere's
        (int Story, double Below) At(double z) => Hang(elevations[target], z);

        var moving = new List<(Value Record, bool Area, int List, int Bay, List<int> Ends)>();
        foreach (var f in objects[Frames].Items ?? []) if (frames.ContainsKey(f.Items![1].Text)) moving.Add((f, false, (int)f.Items[8].Number, 2, f.Items[5].Items!.Select(e => (int)e.Number).ToList()));
        foreach (var a in objects[Shells].Items ?? [])
            if (areas.ContainsKey(a.Items![1].Text))
                moving.Add((a, true, ListOf(a) is var list and not 8 ? list : throw No($"area {a.Items[1].Text}, neither a wall nor a floor,"), 2, a.Items[6].Items!.Select(e => (int)e.Number).ToList()));
        if (moving.Count != frames.Count + areas.Count) throw No("an object the file does not have");

        // The plan points, one for each joint, found or made in the order the model has them.
        var places = new Dictionary<int, (int Point, int Story)>();
        int Named(int number)
        {
            var (j, below) = (joints[number - 1].Items!, At(joints[number - 1].Items![9].Double).Below);
            for (var i = 0; i < named.Count; i++) if (Math.Abs(named[i].X - j[7].Double) < 1e-6 && Math.Abs(named[i].Y - j[8].Double) < 1e-6 && Math.Abs(named[i].Below - below) < 1e-6) return i;
            throw No($"an object on joint {j[0].Text}, whose plan point is not found,");
        }
        foreach (var number in moving.SelectMany(x => x.Ends).Distinct().OrderBy(Named).ToList())
        {
            var joint = joints[number - 1];
            var old = points[(int)joint.Items![1].Number - 1];
            var (story, below) = At(joint.Items[9].Double);
            double x = old.Field("X")!.Double, y = old.Field("Y")!.Double;
            var at = points.FindIndex(p => p.Field("X")!.Double == x && p.Field("Y")!.Double == y && Math.Abs(p.Field("DZ")!.Double - below) < 1e-6);
            if (at < 0)
            {
                var made = old.Clone();
                EdbEdits.SetText(made.Field("Guid")!, Guid.NewGuid().ToString("D"));
                EdbEdits.SetText(made.Field("Name")!, named[Named(number)].Name);
                made.Field("DZ")!.Bytes = BitConverter.GetBytes(below);
                made.Field("Selected")!.Number = 0;
                at = points.Count;
                points.Add(made);
            }
            places[number] = (at + 1, story);
        }

        var left = new HashSet<(int List, Value Bay)>();
        var stood = new HashSet<int>();
        foreach (var (record, area, list, bayField, ends) in moving)
        {
            var of = bays[list].Items!;
            var r = record.Items!;
            var bay = of[(int)r[bayField].Number - 1];
            if (bay.Class is not ("LineBay" or "AreaBay") || bay.Format != 1 || (bay.Class == "AreaBay") != area) throw No($"{record.Class} {r[1].Text}, whose bay is not one known,");
            left.Add((list, bay));
            stood.UnionWith((area ? bay.Items![5].Items ?? [] : [bay.Items![4], bay.Items[5]]).Select(p => (int)p.Number));
            var top = ends.Min(e => places[e].Story);
            if (!area && places[ends[^1]].Story != top) throw No($"frame {r[1].Text}, which would stand upside down there,");
            var made = bay.Clone();
            var b = made.Items!;
            EdbEdits.SetText(b[0], Guid.NewGuid().ToString("D"));
            b[3].Number = 0;
            if (area)
            {
                if (b[5].Items?.Count != ends.Count || b[6].Items?.Count != ends.Count) throw No($"area {r[1].Text}, whose bay has other corners,");
                // The panel's own two points, where it has them, are corners too.
                foreach (var k in new[] { 7, 8 }) if (b[k].Number > 0) b[k].Number = b[5].Items!.FindIndex(p => p.Number == b[k].Number) is >= 0 and var c ? places[ends[c]].Point : throw No($"area {r[1].Text}, whose panel stands on other points,");
                for (var c = 0; c < ends.Count; c++) (b[5].Items![c].Number, b[6].Items![c].Number) = (places[ends[c]].Point, places[ends[c]].Story - top);
            }
            else (b[4].Number, b[5].Number, b[6].Number) = (places[ends[0]].Point, places[ends[^1]].Point, places[ends[0]].Story - top);
            bool Same(Value o) => o.Class == made.Class && (area
                ? o.Items![5].Items!.Select(p => p.Number).SequenceEqual(b[5].Items!.Select(p => p.Number)) && o.Items[6].Items!.Select(p => p.Number).SequenceEqual(b[6].Items!.Select(p => p.Number))
                : (o.Items![4].Number, o.Items[5].Number, o.Items[6].Number) == (b[4].Number, b[5].Number, b[6].Number));
            var place = of.FindIndex(Same);
            if (place < 0)
            {
                EdbEdits.SetText(b[1], (area ? areas : frames)[r[1].Text]);
                place = of.Count;
                of.Add(made);
            }
            (r[bayField].Number, r[3].Number, r[4].Number) = (place + 1, top, target + 1);
        }

        // The bays nothing stands on any more go, and the later ones move up.
        foreach (var list in moving.Select(x => x.List).Distinct().ToList())
        {
            var (of, area) = (bays[list].Items!, moving.First(x => x.List == list).Area);
            var users = (objects[area ? Shells : Frames].Items ?? []).Where(o => (area ? ListOf(o) : o.Items![8].Number) == list).ToList();
            for (var n = of.Count; n > 0; n--)
            {
                if (!left.Contains((list, of[n - 1])) || users.Exists(o => o.Items![2].Number == n)) continue;
                of.RemoveAt(n - 1);
                foreach (var o in users) if (o.Items![2].Number > n) o.Items[2].Number--;
            }
        }
        // So do the plan points only those bays stood on.
        new EdbEdits(model).DropPointsAlone(stood);
    }
}
