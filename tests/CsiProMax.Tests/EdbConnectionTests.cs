using CsiProMax.ProgramFiles;

/// <summary>
/// Steel Connection Design preferences written into the .EDB (Ahmed 2026-12-23): the form's own defaults, in inches, are
/// what every place holds in a file in inches, and each place's 25 mm for the inch in a file in mm. That is the evidence
/// for the places; only the bolt spacing of U2 is proven (EdbLlrfTests).
/// </summary>
static class EdbConnectionTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    // The form's defaults as its pictures show them (field/reference-forms/etabs/Design/70-84).
    static readonly (string Item, string Value)[] Beam = [("Consider Eccentricity", "Yes"), ("Length, Leh", "1.5"), ("Length, Lev", "1.25"), ("Bolt Spacing, S", "3"), ("Pref. Number of Bolts, n", "4"),
        ("Length, a", "2.5"), ("Plate Offset, b", "0"), ("Bolt Size", "7/8"), ("Weld Material", "E70XX"), ("Weld Thickness, [1/16]D", "4"), ("Plate Thickness, T", "0.375"), ("Offset, Gt", "1"), ("Coping Depth, dct", "2"), ("Coping Depth, dcb", "2"), ("Offset, G", "0.5")];
    static readonly (string Item, string Value)[] Column = [("Bolt Column Gap, g", "3"), ("Length, Leh", "1.5"), ("Length, Lev", "1.25"), ("Bolt Spacing, S", "3"), ("Pref. Number of Bolts, n", "4"), ("Length, a", "2"),
        ("Bolt Size", "7/8"), ("Weld Material", "E70XX"), ("Weld Thickness, [1/16]D", "4"), ("Plate Thickness, T", "0.5"), ("Offset, G", "0.5")];
    static readonly (string Item, string Value)[] Footing = [("Plate Thickness, T", "1"), ("Min Width, Nmin", "10"), ("Min Height, Bmin", "10"), ("Anchor Rod Size", "1"), ("Embedment Length, hef", "20"), ("Width Increment, dN", "1"),
        ("Height Increment, dB", "1"), ("Max Width, Nmax", "100"), ("Max Height, Bmax", "100"), ("Offset, Leh", "2.5"), ("Offset, Lev", "2.5"), ("Offset, a", "2"), ("Offset, b", "2"), ("Bolts Clearance, c", "1.5"),
        ("Bolt Size", "7/8"), ("Weld Material", "E70XX"), ("Weld Thickness, [1/16]D", "6")];

    static IEnumerable<(string Group, string Item, string Value)> All0() =>
        new[] { "Partial Depth", "Partial Depth with Top", "Full Depth", "Horizontal" }.SelectMany(t => Beam.Select(r => ("Beam-Beam|" + t, r.Item, r.Value)))
        .Concat(new[] { "Shear Major", "Shear Minor", "Moment Major", "Moment Minor" }.SelectMany(t => Column.Select(r => ($"Beam-Column|Beam Column {t} Axis", r.Item, r.Value))))
        .Concat(Footing.Select(r => ("Column-Footing", r.Item, r.Value)))
        .Concat([("Beam-Column|Beam Column Shear Major Axis", "Consider Eccentricity", "Yes"), ("", "Design Code", "AISC 360-22"), ("Schedule", "Horizontal", "10"), ("Schedule", "Partial", "30")]);

    static List<string> Items(ProgramModel m) => m.Section(10).Field("AutoDB")!.Field("Model")!.Items!.Take(878)
        .Select((v, k) => $"{k} {v.Name} {(v.Name is "Guid" ? "" : v.Items is not null ? "list" : Convert.ToHexString(v.Bytes))}").ToList();

    public static IEnumerable<(string, Action)> All()
    {
        yield return ("edb connection preferences: what has no known place is named, not guessed", () =>
        {
            foreach (var (g, i, v) in All0()) Check(EdbEdits.ConnectionKnown(g, i, v), $"{g} {i} {v} not known");
            foreach (var (g, i, v) in new[] { ("Beam-Beam|Full Depth", "Bolt Types", "A490-SC Class B"), ("Beam-Column|Beam Column Shear Minor Axis", "Number of Bolt Column, N", "2 columns"), ("Column-Footing", "Anchor Rod Heads and Nuts", "Heavy Hex"), ("Schedule", "Default Mode", "Horizontal") })
                Check(EdbEdits.ConnectionKnown(g, i, v), $"{g} {i} {v} not known");
            foreach (var (g, i, v) in new[] { ("Beam-Column|Beam Column Moment Major Axis", "Number of Bolt Column, N", "2 columns"), ("Beam-Beam|Full Depth", "Bolt Types", "A326"), ("Beam-Beam|Full Depth", "Hole Types", "SSL"), ("Schedule", "Default Mode", "Deep") })
                Check(!EdbEdits.ConnectionKnown(g, i, v), $"{g} {i} {v} guessed");
        });

        const string w30Folder = "/mnt/project-files/pc-captures/tonight/results/NP1223/W30/";
        if (File.Exists(w30Folder + "W30e.EDB"))
            yield return ("edb connection preferences: ETABS's own W30 saves open with what was picked in its form, and W30-0 saved by us with the same picks is W30a (needs the capture)", () =>
            {
                static string Rows(CsiProMax.Model.StructuralModel m) => string.Join("; ", (m.Kept?.GetValueOrDefault("model|STEEL CONNECTION PREFERENCES") ?? []).Select(r => $"{r["Group"]} {r["Item"]}={r["Value"]}".Trim()));
                Check(Rows(EdbSave.Open(w30Folder + "W30-0.EDB")) == "", "W30-0 has " + Rows(EdbSave.Open(w30Folder + "W30-0.EDB")));
                var e = Rows(EdbSave.Open(w30Folder + "W30e.EDB"));
                Check(e == "Schedule Default Mode=Partial Depth; Beam-Beam|Partial Depth Bolt Types=A490-SC Class B; Beam-Beam|Partial Depth Hole Types=OVS; Beam-Beam|Horizontal Bolt Types=A325-X; Beam-Column|Beam Column Shear Major Axis Number of Bolt Column, N=2 columns; Column-Footing Anchor Rod Material [ASTM]=F1554 Gr 105; Column-Footing Anchor Rod Heads and Nuts=Heavy Square", e);
                var model = EdbSave.Open(w30Folder + "W30-0.EDB");
                model.Kept = EdbSave.Open(w30Folder + "W30a.EDB").Kept;
                var output = Path.Combine(Path.GetTempPath(), "cpm-w30a.EDB");
                var r = EdbSave.Save(w30Folder + "W30-0.EDB", model, output);
                Check(r.Written && EdbSave.NotProven(r.Edits).Count == 0, string.Join(" | ", r.Refused.Concat(r.Edits)));
                var (a, b) = (Items(ProgramModel.ReadOnly(ProgramFile.Read(output))), Items(ProgramModel.ReadOnly(ProgramFile.Read(w30Folder + "W30a.EDB"))));
                var off = a.Zip(b).Where(p => p.First != p.Second && !p.First.Contains("Guid")).Select(p => p.First + " / " + p.Second).ToList();
                File.Delete(output);
                Check(off.Count == 0, string.Join("; ", off.Take(8)));
            });

        // ETABS's own file in inches (its 23.2 save of an ETABS 2016 example): the form's defaults set on it change nothing.
        const string inches = "/mnt/project-files/edb-older-versions/older-pairs/etabs16.0-Example01-saved-23.2.EDB";
        const string cp1 = "/mnt/project-files/pc-captures/tonight/results/NP1223/CP1/CP1.EDB";
        if (File.Exists(cp1))
            yield return ("edb connection preferences: Beam-Beam Partial Depth reads as ETABS's form shows it, Length a 65 and Plate Thickness 12 where ETABS saved them (CP1, needs the capture)", () =>
            {
                var rows = EdbEdits.ConnectionRows(ProgramModel.Open(cp1), 0.001).Where(r => r.Group == "Beam-Beam|Partial Depth").ToDictionary(r => r.Item, r => r.Value);
                foreach (var (item, mm) in new[] { ("Length, a", 65), ("Plate Thickness, T", 12), ("Length, Leh", 37.5), ("Length, Lev", 31.3), ("Bolt Spacing, S", 75), ("Offset, Gt", 25), ("Offset, G", 12.5), ("Coping Depth, dct", 50), ("Plate Offset, b", 0) })
                    Check(Math.Abs(double.Parse(rows[item], System.Globalization.CultureInfo.InvariantCulture) * 25.4 - mm) < 1e-6, item + " " + rows[item]);
                Check(rows["Bolt Size"] == "M32" && rows["Bolt Types"] == "A325-N" && rows["Hole Types"] == "STD" && rows["Weld Material"] == "E70XX" && rows["Plate Material"] == "A992Fy50"
                    && rows["Pref. Number of Bolts, n"] == "5" && rows["Weld Thickness, [1/16]D"] == "5" && rows["Consider Eccentricity"] == "No", string.Join(" ; ", rows));
                Check(EdbEdits.ConnectionProven("Beam-Beam|Partial Depth", "Length, a") && !EdbEdits.ConnectionProven("Beam-Beam|Partial Depth", "Coping Depth, dcb") && !EdbEdits.ConnectionProven("Beam-Beam|Full Depth", "Length, a"), "what is proven");
            });

        if (File.Exists(inches))
            yield return ("edb connection preferences: the form's defaults are what ETABS's own file in inches holds at every place (needs the capture)", () =>
            {
                var m = ProgramModel.ReadOnly(ProgramFile.Read(inches));
                var was = Items(m);
                var edits = new EdbEdits(m);
                foreach (var (g, i, v) in All0()) edits.SetConnectionPreference(g, i, v, 0.0254);
                var off = was.Zip(Items(m)).Where(p => p.First != p.Second).Select(p => p.First + " / " + p.Second).ToList();
                Check(off.Count == 0, string.Join("; ", off.Take(8)));
            });

        if (File.Exists(inches))
            yield return ("edb connection preferences: the form opens on the file's own values (needs the capture)", () =>
            {
                var rows = EdbEdits.ConnectionRows(ProgramModel.ReadOnly(ProgramFile.Read(inches)), 0.0254).ToDictionary(r => (r.Group, r.Item), r => r.Value);
                foreach (var (g, i, v) in All0())
                    Check(rows.TryGetValue((g, i), out var is0) && (is0 == v || CsiProMax.E2k.E2kText.TryNumber(is0, out var x) && CsiProMax.E2k.E2kText.TryNumber(v, out var y) && Math.Abs(x - y) < 1e-7), $"{g} {i}: {is0} for {v}");
                const string changed = "/mnt/project-files/pc-captures/tonight/results/NP1223/W30/W30a.EDB";
                if (!File.Exists(changed)) return;
                var opened = EdbSave.Open(changed);
                opened.OpenedFrom = new CsiProMax.Model.OpenedFromFile { Path = changed };
                var link = new CsiProMax.Assistant.Etabs.OfflineEtabs(opened);
                var said = CsiProMax.Assistant.Tools.EtabsDesignTools.All.First(t => t.Name == "design_settings").Run(System.Text.Json.JsonSerializer.SerializeToElement(new { }), link)["connection"]!.AsArray();
                string? Of(string g, string i) => said.FirstOrDefault(r => (string?)r!["Group"] == g && (string?)r["Item"] == i)?["Value"]?.ToString();
                Check(Of("Beam-Beam|Partial Depth", "Bolt Types") == "A490-SC Class B" && Of("Beam-Beam|Partial Depth", "Hole Types") == "OVS" && Of("Schedule", "Default Mode") == "Full Depth" && Of("Column-Footing", "Anchor Rod Heads and Nuts") == "Heavy Square"
                    && Of("Beam-Column|Beam Column Shear Major Axis", "Number of Bolt Column, N") == "2 columns", said.ToJsonString());
                // Shown in other units, the form still reads the file's lengths in the file's own.
                var own = said.ToJsonString();
                link.ShowIn(new CsiProMax.Model.Units { Force = "KIP", Length = "FT", Temperature = "F" });
                said = CsiProMax.Assistant.Tools.EtabsDesignTools.All.First(t => t.Name == "design_settings").Run(System.Text.Json.JsonSerializer.SerializeToElement(new { }), link)["connection"]!.AsArray();
                Check(said.ToJsonString() == own, "in feet: " + said.ToJsonString());
            });

        // W30 of 2026-12-23: ETABS's own saves, each a few more changes of the form's lists on the one before.
        const string w30 = "/mnt/project-files/pc-captures/tonight/results/NP1223/W30/W30";
        if (File.Exists(w30 + "-0.EDB"))
        {
            yield return ("edb connection preferences: bolt and hole types, bolt columns, anchor rods and the schedule's mode are ETABS's own (needs the captures)", () =>
            {
                foreach (var (from, to, rows) in new (string, string, (string, string, string)[])[]
                {
                    ("-0", "a", [("Beam-Beam|Partial Depth", "Bolt Types", "A490-SC Class B"), ("Beam-Beam|Partial Depth", "Hole Types", "OVS"), ("Column-Footing", "Anchor Rod Material [ASTM]", "F1554 Gr 105"),
                        ("Column-Footing", "Anchor Rod Heads and Nuts", "Heavy Square"), ("Beam-Column|Beam Column Shear Major Axis", "Number of Bolt Column, N", "2 columns"), ("Schedule", "Default Mode", "Full Depth")]),
                    ("a", "b", [("Beam-Beam|Horizontal", "Bolt Types", "A325-X"), ("Schedule", "Default Mode", "Horizontal")]),
                    ("b", "c", [("Schedule", "Default Mode", "Partial Depth with Top")]), ("c", "d", [("Schedule", "Default Mode", "Partial Depth")]),
                })
                {
                    var m = ProgramModel.ReadOnly(ProgramFile.Read(w30 + from + ".EDB"));
                    var edits = new EdbEdits(m);
                    foreach (var (g, i, v) in rows) edits.SetConnectionPreference(g, i, v, 0.001);
                    // ETABS gives the schedules new GUIDs at each OK.
                    var off = Items(m).Zip(Items(ProgramModel.ReadOnly(ProgramFile.Read(w30 + to + ".EDB")))).Where(p => p.First != p.Second && !p.First.Contains("Guid")).Select(p => p.First + " / " + p.Second).ToList();
                    Check(off.Count == 0, $"W30{to}: " + string.Join("; ", off.Take(8)));
                }
            });

            yield return ("edb connection preferences: a combination picked for the connection design reads and is written as ETABS's own (needs the captures)", () =>
            {
                var theirs = EdbSave.Open(w30 + "e.EDB");
                var lines = theirs.Combos.Single(c => c.Name == "CONN1").Lines;
                Check(lines.Any(l => string.Join(" ", l) == "DESIGN \"Connection\" COMBOTYPE \"Strength\""), string.Join(" | ", lines.Select(l => string.Join(" ", l))));
                var output = Path.Combine(Path.GetTempPath(), "cpm-conn-combo.EDB");
                var model = EdbSave.Open(w30 + "d.EDB");
                model.Combos.Add(new CsiProMax.Model.LoadCombo { Name = "CONN1", Lines = [.. lines.Select(l => l.ToList())] });
                var r = EdbSave.Save(w30 + "d.EDB", model, output);
                Check(r.Written && r.Refused.Count == 0 && EdbSave.NotProven(r.Edits).Count == 0, "not written: " + string.Join(" | ", r.Refused));
                static string Combo(string file) => string.Join(" ", ProgramModel.ReadOnly(ProgramFile.Read(file)).Section(6).Items![5].Items!.Single(c => c.Items![0].Text == "CONN1").Items!.Select((v, k) => k == 1 || v.Items is not null ? "" : Convert.ToHexString(v.Bytes)));
                Check(Combo(output) == Combo(w30 + "e.EDB"), Combo(output) + "\n" + Combo(w30 + "e.EDB"));
                // Taken out again.
                var back = EdbSave.Open(output);
                back.Combos.Single(c => c.Name == "CONN1").Lines.RemoveAll(l => l[0] == "DESIGN");
                var r2 = EdbSave.Save(output, back, output + ".2.EDB");
                Check(r2.Written && r2.Edits.Count == 1 && !EdbSave.ConnectionDesign(EdbSave.Open(output + ".2.EDB").Combos.Single(c => c.Name == "CONN1")), string.Join("; ", r2.Edits));
                foreach (var f in new[] { output, output + ".2.EDB" }) File.Delete(f);
            });
        }

        const string small = "/tmp/models/etabs-small-00-base.EDB";
        if (File.Exists(small))
            yield return ("edb connection preferences: no row changes the record's version numbers, which ETABS refuses to open (needs the model)", () =>
            {
                // ETABS 23.2, 2026-12-23: "Error opening connection design data" when the number 4 places before a name went 1 -> 2.
                var m = ProgramModel.Open(small);
                static string Versions(ProgramModel m)
                {
                    var f = m.Section(10).Field("AutoDB")!.Field("Model")!.Items!;
                    return string.Join(" ", f.Select((v, k) => (v, k)).Where(x => x.v.Name == "ConnectionName").SelectMany(x => f.Skip(x.k - 4).Take(3)).Select(v => v.Number));
                }
                var was = Versions(m);
                var edits = new EdbEdits(m);
                foreach (var (g, i, v) in All0().Where(r => r.Group.Length > 0))
                    edits.SetConnectionPreference(g, i, CsiProMax.E2k.E2kText.TryNumber(v, out var n) ? CsiProMax.E2k.E2kText.Number(n + 1) : v == "Yes" ? "No" : v, 0.001);
                Check(Versions(m) == was, was + " -> " + Versions(m));
            });
        if (File.Exists(small))
            yield return ("edb connection preferences: a length set in one row is not rounded by the next row (needs the model)", () =>
            {
                var m = ProgramModel.Open(small);
                var edits = new EdbEdits(m);
                edits.SetConnectionPreference("Beam-Beam|Full Depth", "Plate Thickness, T", "0.3125", 0.001);
                edits.SetConnectionPreference("Beam-Beam|Full Depth", "Bolt Spacing, S", "4", 0.001);
                Check(EdbEdits.ConnectionHolds(m, "Beam-Beam|Full Depth", "Plate Thickness, T", "0.3125", 0.001), "a 7.9375 mm plate is not kept");
            });
        if (File.Exists(small))
            yield return ("edb connection preferences: every row is written, said as not proven, and changes its own place only (needs the model)", () =>
            {
                var output = Path.Combine(Path.GetTempPath(), "cpm-conn-all.EDB");
                var model = EdbSave.Open(small);
                model.Kept ??= new(StringComparer.OrdinalIgnoreCase);
                Dictionary<string, string> Row(string g, string i, string v) => new(StringComparer.Ordinal) { ["Group"] = g, ["Item"] = i, ["Value"] = v };
                model.Kept["model|STEEL CONNECTION PREFERENCES"] = [Row("", "Design Code", "AISC 360-16"), Row("Beam-Column|Beam Column Moment Minor Axis", "Length, a", "4"), Row("Column-Footing", "Pedestal Material", "4000Psi"), Row("Beam-Beam|Partial Depth", "Plate Material", "A992Fy50")];
                var r = EdbSave.Save(small, model, output);
                Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                // The two materials are what the file holds already: no change.
                Check(EdbSave.NotProven(r.Edits).Count == 1, string.Join("; ", r.Edits));
                var (a, b) = (Items(ProgramModel.ReadOnly(ProgramFile.Read(small))), Items(ProgramModel.ReadOnly(ProgramFile.Read(output))));
                var changed = a.Zip(b).Select((p, k) => (p, k)).Where(x => x.p.First != x.p.Second).Select(x => x.k).ToList();
                int[] expected = [420, 457, 501, 544, 587, 590, 709, 724, 751, 766, 793, 808, 835, 850];
                Check(changed.SequenceEqual(expected), "changed: " + string.Join(", ", changed));
                // Saved again with the same rows kept: nothing is written or named a second time.
                var again = EdbSave.Open(output);
                again.Kept = model.Kept;
                var r2 = EdbSave.Save(output, again, output + ".2.EDB");
                Check(r2.Edits.Count == 0, "named again: " + string.Join("; ", r2.Edits));
                File.Delete(output + ".2.EDB");
                File.Delete(output);
            });

        // sweep17mm.csv is in millimetres. sweep17m.csv was read in metres from a file that is N-mm inside, so ETABS worked its last 2,243 sizes out in
        // millimetres too (it goes by the file's own units, not the ones a value is read in): both are checked in the same N-mm model (2026-12-23),
        // every fifth one of the second file (all 2,243 agreed that day; the whole file takes three minutes). Its first 137 were made in a file in metres and are in the list as such.
        foreach (var (file, size, sizes, odd) in new[] { ("sweep17mm.csv", 1.0, 479, "IX001 IX002 IX003 IX004 IX011"), ("sweep17m.csv", 1000.0, 448, "") })
        {
            var sweep = "/mnt/project-files/pc-captures/tonight/results/SWEEP17/" + file;
            if (!File.Exists(small) || !File.Exists(sweep)) continue;
            yield return ($"edb steel sizes: {sizes} sizes of {file} are ETABS's own, but for {(odd == "" ? "none" : "five odd steel I shapes")} (needs the capture)", () =>
            {
                var output = Path.Combine(Path.GetTempPath(), "cpm-sweep17-" + file + ".EDB");
                string Mm(string metres) => (Math.Round(double.Parse(metres, System.Globalization.CultureInfo.InvariantCulture) * size, 6)).ToString("R", System.Globalization.CultureInfo.InvariantCulture);
                var rows = File.ReadLines(sweep).Skip(1).Select(l => l.Split(',')).Where((c, i) => c.Length > 20 && (size == 1 || i >= 137 && i % 5 == 0)).ToList();
                var model = EdbSave.Open(small);
                foreach (var c in rows)
                {
                    var steel = c[1] != "Trapezoid";
                    var shape = c[1] switch { "Angle" => "Steel Angle", "Trapezoid" => "Concrete Trapezoid", _ => "Steel I/Wide Flange" };
                    model.FrameSections.Add(new CsiProMax.Model.FrameSection
                    {
                        Name = "Q-" + c[0], Lines = [["MATERIAL", steel ? "\"A992Fy50\"" : "\"4000Psi\"", "SHAPE", $"\"{shape}\"", "D", Mm(c[2]), "B", Mm(c[3]), .. steel ? new[] { "TF", Mm(c[4]), "TW", Mm(c[5]) } : ["BB", Mm(c[4])]]],
                        Tables = c[1] == "IF" ? new(StringComparer.OrdinalIgnoreCase) { ["Frame Section Property Definitions - Steel I/Wide Flange"] = [new(StringComparer.OrdinalIgnoreCase) { ["FilletRad"] = Mm(c[6]) }] } : null,
                    });
                }
                var r = EdbSave.Save(small, model, output);
                Check(r.Written, "not written: " + string.Join(" | ", r.Refused.Take(5)));
                var sections = ProgramModel.ReadOnly(ProgramFile.Read(output)).Section(2).Field("FrameSections")!.Items!.ToDictionary(x => x.Field("Name")!.Text!);
                var off = new List<string>();
                foreach (var c in rows)
                    foreach (var (col, field, power, close) in new[] { (10, 33, 2, 1e-9), (11, 39, 2, 1e-9), (12, 40, 2, 1e-9), (13, 35, 4, 3e-9), (14, 37, 4, 1e-9), (15, 36, 4, 1e-9), (18, 46, 3, 1e-9), (19, 45, 3, 1e-9) })
                        if (Math.Abs(sections["Q-" + c[0]].Items![field].Double / (double.Parse(c[col], System.Globalization.CultureInfo.InvariantCulture) * Math.Pow(size, power)) - 1) > close) off.Add(c[0]);
                Check(rows.Count == sizes && string.Join(" ", off.Distinct()) == odd, $"{rows.Count} sizes, off: " + string.Join(" ", off.Distinct()));
                File.Delete(output);
            });
        }

        yield return ("edb steel sizes: the metre list holds ETABS's own sizes of SWEEP18, and not the six trapezoids whose plastic axis was not read", () =>
        {
            // 0.4 x 0.5 / 0.3 (BZ1092) with ETABS's own, 0.6 x 0.6 / 0.2 (BZ1113) left out.
            Check(EdbEdits.TrapezoidUnknown(0.4, 0.5, 0.3, 1) is null, "0.4 x 0.5 / 0.3 is not listed");
            Check(EdbEdits.TrapezoidUnknown(0.6, 0.6, 0.2, 1) is not null, "0.6 x 0.6 / 0.2 is listed without its plastic axis");
        });

        const string e9 = "/mnt/project-files/pc-captures/tonight/results/E9/E9.EDB";
        if (File.Exists(e9))
            yield return ("edb section designer: a file with a drawn reference line opens, its two points read (needs the capture)", () =>
            {
                // Refused whole until 2026-12-23: the record's last six bytes, all 0 on every other shape, are its count and points.
                var shapes = ProgramModel.ReadOnly(ProgramFile.Read(e9)).Section(2).All("S_SDRefObject").ToList();
                var line = shapes.Single(x => x.Field("NumPoints")!.Number == 2);
                Check(Math.Abs(line.Field("X")!.Items![1].Double + 343.875) < 1e-3 && Math.Abs(line.Field("Y")!.Items![1].Double + 331.77887) < 1e-3, "its second point");
                Check(EdbSave.Open(e9).FrameSections.Any(f => f.Name == "BM300x600" && f.Shape == "SD Section"), "BM300x600 is not read");
            });

        if (File.Exists(small))
            yield return ("edb steel sizes: odd sizes are written by the rules, said as not proven, and read back whole (needs the model)", () =>
            {
                var output = Path.Combine(Path.GetTempPath(), "cpm-odd-sizes.EDB");
                var model = EdbSave.Open(small);
                (string Name, string Shape, string Dims)[] odd =
                [
                    ("O-THIN", "Steel I/Wide Flange", "D 420 B 1000 TF 5 TW 20"), ("O-ANGLE2", "Steel Angle", "D 100 B 100 TF 10 TW 3.25"), ("O-ANGLE20", "Steel Angle", "D 22 B 22 TF 3 TW 3"),
                    ("O-TRAP", "Concrete Trapezoid", "D 600 B 300 BB 312"), ("O-TRAPWIDE", "Concrete Trapezoid", "D 300 B 900 BB 650"), ("O-PLAIN", "Steel I/Wide Flange", "D 500 B 200 TF 16 TW 10"),
                ];
                foreach (var (n, shape, dims) in odd)
                    model.FrameSections.Add(new CsiProMax.Model.FrameSection { Name = n, Lines = [["MATERIAL", shape.StartsWith("Steel", StringComparison.Ordinal) ? "\"A992Fy50\"" : "\"4000Psi\"", "SHAPE", $"\"{shape}\"", .. dims.Split(' ')]] });
                var r = EdbSave.Save(small, model, output);
                Check(r.Written, "not written: " + string.Join(" | ", r.Refused));
                var said = EdbSave.NotProven(r.Edits);
                Check(said.Count == 4 && !said.Any(x => x.Contains("O-PLAIN") || x.Contains("O-ANGLE2 ")), string.Join("; ", said));
                var sections = ProgramModel.ReadOnly(ProgramFile.Read(output)).Section(2).Field("FrameSections")!.Items!;
                foreach (var (n, _, _) in odd)
                {
                    var f = sections.Find(x => x.Field("Name")!.Text == n)!.Items!;
                    // Area, J, I33, I22, As2, As3 are all there; a shear area is under the area, J under the polar moment.
                    foreach (var k in new[] { 33, 35, 36, 37, 39, 40 }) Check(double.IsFinite(f[k].Double) && f[k].Double > 0, $"{n} field {k}: {f[k].Double}");
                    Check(f[39].Double < f[33].Double && f[40].Double < f[33].Double && f[35].Double < f[36].Double + f[37].Double, n + ": shear areas or J out of bounds");
                }
                File.Delete(output);
            });
    }
}
