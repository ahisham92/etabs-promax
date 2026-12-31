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

        yield return ("Access: a file that is no Access database is refused in words", () =>
        {
            try { JetFile.Read(new byte[20000]); } catch (InvalidDataException e) { Check(e.Message.Contains("no Microsoft Access database"), e.Message); return; }
            throw new Exception("it was read");
        });
    }
}
