using CsiProMax.Assistant.Tools;
using CsiProMax.CsiTables;

/// <summary>Access databases written and read without Access (2026-12-31). CPM_JET_OUT keeps the files written, for a check with another reader.</summary>
static class JetFileTests
{
    static void Check(bool condition, string what) { if (!condition) throw new Exception(what); }

    static List<JetTable> Sample(int tables, int rows) =>
    [
        new("Joint Coordinates", [new("Joint", JetType.Text), new("XorR", JetType.Double), new("Fixed", JetType.YesNo), new("Count", JetType.Long), new("Notes", JetType.Text), new("Made", JetType.Date)],
            Enumerable.Range(0, rows).Select(i => new object?[] { $"J{i}", i * 0.1, i % 3 == 0, i % 5 == 0 ? null : i, i % 7 == 0 ? null : i % 7 == 1 ? "é ☐ جسر" : "plain", new DateTime(2026, 12, 31, 12, 0, 0) }).ToList()),
        new("Comments, long", [new("Item", JetType.Text), new("Text", JetType.Text)], [["short", "a"], ["long", new string('x', 1000)], ["longer", string.Concat(Enumerable.Range(0, 3000).Select(i => i + " "))], ["none", null]]),
        new("No rows", [new("A.B", JetType.Text), new("a_b", JetType.Double)], []),
        .. Enumerable.Range(0, tables).Select(i => new JetTable($"Case - Static {i} - Load's (Assign) / é {i % 10}", [.. Enumerable.Range(0, 60).Select(c => new JetColumn("Quite a long name of a field, number " + c, c % 2 == 0 ? JetType.Text : JetType.Double))],
            [[.. Enumerable.Range(0, 60).Select(c => c % 2 == 0 ? (object?)$"T{i}-{c}" : c / 3.0)]])),
    ];

    public static IEnumerable<(string Name, Action Body)> All()
    {
        foreach (var accdb in new[] { false, true })
            foreach (var (tables, rows) in new[] { (3, 40), (400, 70000) })
                yield return ($"Access: {tables + 3} tables and {rows} rows come back from an {(accdb ? ".accdb" : ".mdb")} as they went in", () =>
                {
                    var given = Sample(tables, rows);
                    var bytes = JetFile.Write(given, accdb);
                    if (Environment.GetEnvironmentVariable("CPM_JET_OUT") is { Length: > 0 } folder) File.WriteAllBytes(Path.Combine(folder, $"t{tables}.{(accdb ? "accdb" : "mdb")}"), bytes);
                    var back = JetFile.Read(bytes).ToDictionary(t => t.Name);
                    Check(back.Count == given.Count, $"{back.Count} tables of {given.Count}");
                    foreach (var t in given)
                    {
                        var b = back[t.Name];
                        if (t.Name != "No rows") Check(b.Columns.Select(c => c.Name).SequenceEqual(t.Columns.Select(c => c.Name)), t.Name + ": other fields");
                        Check(b.Rows.Count == t.Rows.Count, $"{t.Name}: {b.Rows.Count} rows of {t.Rows.Count}");
                        for (var i = 0; i < t.Rows.Count; i++) Check(b.Rows[i].SequenceEqual(t.Rows[i]), $"{t.Name}, row {i}: {string.Join(" | ", b.Rows[i])}");
                    }
                    Check(string.Join(",", back["No rows"].Columns.Select(c => c.Name)) == "A_B,a_b 2", "a field's name with a point, and one twice: " + string.Join(",", back["No rows"].Columns.Select(c => c.Name)));
                });

        // SAP2000 26.3's own export of 2026-12-31: a field's kind goes by the field, not by the values it happens to hold.
        yield return ("Access: SAP2000's fields are the kinds its own export gives them", () =>
        {
            var made = FileMenuTools.ToAccess(
            [
                new("ANALYSIS OPTIONS", ["Solver", "NumAThreads", "MaxFileSize"], ["", "", ""], [["Advanced", "0", "0"]]),
                new("Coordinate Systems", ["Name", "Type", "X", "AboutZ"], ["", "", "", ""], [["1", "Cartesian", "0", "0"]]),
                new("Joint Restraint Assignments", ["Joint", "U1"], ["", ""], [["12", "Yes"]]),
                new("Joint Spring Assignments 1 - Uncoupled", ["Joint", "U1"], ["", ""], [["12", "5"]]),
                new("Connectivity - Area", ["Area", "NumJoints", "Joint1"], ["", "", ""], [["7", "4", "1"]]),
                new("Preferences - Steel Design - Aisc 360-16", ["THDesign", "MaxIter"], ["", ""], [["Envelopes", "1.5"]]),
            ], "sap2000");
            Check(string.Join(" / ", made.Select(t => string.Join(",", t.Columns.Select(c => c.Type)))) == "Text,Long,Long / Text,Text,Double,Double / Text,Text / Text,Double / Text,Long,Text / Text,Double",
                string.Join(" / ", made.Select(t => string.Join(",", t.Columns.Select(c => c.Type)))));
            Check(made[0].Rows[0][1] is 0 && made[1].Rows[0][0] is "1" && made[1].Rows[0][2] is 0.0 && made[5].Name.EndsWith("AISC 360-16") && made[0].Name == "Analysis Options", "a value or a name");
            // SAP2000's own export (CPM_SAP_X1): every table, every field, and what the Engine reads from it.
            if (Environment.GetEnvironmentVariable("CPM_SAP_X1") is not { Length: > 0 } file) return;
            var own = JetFile.Read(File.ReadAllBytes(file));
            var again = FileMenuTools.ToAccess(FileMenuTools.FromAccess(own).Select((t, i) => t with { Name = own[i].Name }), "sap2000");
            var other = own.Zip(again).SelectMany(p => p.First.Columns.Zip(p.Second.Columns).Where(c => c.First.Type != c.Second.Type).Select(c => $"{p.First.Name}.{c.First.Name} {c.First.Type} not {c.Second.Type}")).ToList();
            Check(other.Count == 0 && own.Count == again.Count, string.Join("; ", other));
            foreach (var (a, b) in own.Zip(again)) for (var i = 0; i < a.Rows.Count; i++) Check(a.Rows[i].Select(v => v is "" ? null : v).SequenceEqual(b.Rows[i]), $"{a.Name}, row {i}");
            if (Environment.GetEnvironmentVariable("CPM_JET_OUT") is { Length: > 0 } to) File.WriteAllBytes(Path.Combine(to, "X1-again.mdb"), JetFile.Write(again, true));
        });

        // SAP2000 stopped with Error 91 on every file of ours until 2026-12-31: Access finds a table by its name, and the names of its list are plain.
        yield return ("Access: the names in the list of tables are plain letters, two bytes each, as Access keeps them", () =>
        {
            foreach (var accdb in new[] { false, true })
            {
                var bytes = JetFile.Write([new("Joint Coordinates", [new("Joint", JetType.Text)], [["Joint Coordinates"]])], accdb);
                int Count(byte[] what) { var n = 0; for (var i = bytes.AsSpan().IndexOf(what); i >= 0;) { n++; var next = bytes.AsSpan(i + 1).IndexOf(what); i = next < 0 ? -1 : i + 1 + next; } return n; }
                Check(Count(System.Text.Encoding.Unicode.GetBytes("Joint Coordinates")) == 1, "the name in the list");
                Check(Count([0xFF, 0xFE, .. System.Text.Encoding.Latin1.GetBytes("Joint Coordinates")]) == 1, "only the table's own text is packed");
            }
        });

        yield return ("Access: a file that is no Access database is refused in words", () =>
        {
            try { JetFile.Read(new byte[20000]); } catch (InvalidDataException e) { Check(e.Message.Contains("no Microsoft Access database"), e.Message); return; }
            throw new Exception("it was read");
        });
    }
}
