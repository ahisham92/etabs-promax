using System.Text;
using CsiProMax.Assistant;
using CsiProMax.Assistant.Etabs;
using CsiProMax.Assistant.Tools;

// The field test's own real-model step, on the files named only: ShortCheck <results folder> <model.sdb> [more models].
// The code under test is the app's, unchanged (RealModelField.One); this only chooses the models and writes the report.
internal static class ShortCheck
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length < 2) { Console.Error.WriteLine("ShortCheck <results folder> <model.sdb> [more models]"); return 2; }
        var folder = Path.GetFullPath(args[0]);
        Directory.CreateDirectory(folder);
        var program = CsiProMax.Assistant.Etabs.CsiProgram.Sap2000;
        var ctx = new FieldContext(program, folder, new OfflineEtabs()) { Progress = s => Console.WriteLine($"{DateTime.Now:HH:mm:ss} {s}") };
        ctx.Section("Real models, short check");
        EngineRun.CheckLoss = true; // as the field test does: the results are checked to have come back whole
        try
        {
            foreach (var model in args.Skip(1))
            {
                try { RealModelField.One(ctx, program, Path.GetFullPath(model)); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { ctx.Fail($"your model {Path.GetFileName(model)}: the check itself stopped", ex.ToString()); }
                Write(ctx, folder); // after each model, so a stopped run still leaves a report
            }
        }
        finally { EngineRun.CheckLoss = false; }
        return ctx.Steps.All(s => s.Ok) ? 0 : 1;
    }

    private static void Write(FieldContext ctx, string folder)
    {
        var steps = ctx.Steps.ToList();
        var text = new StringBuilder();
        text.AppendLine($"# SAP2000 short check: {steps.Count(s => s.Ok && !s.Skipped)} ok, {steps.Count(s => !s.Ok)} failed, {steps.Count(s => s.Skipped)} not tested").AppendLine();
        foreach (var s in steps)
            text.AppendLine($"### {(s.Skipped ? "not tested" : s.Ok ? "ok" : "FAIL")}: {s.Name} ({s.Seconds:0} s)").AppendLine().AppendLine(s.Full ?? s.Detail).AppendLine();
        File.WriteAllText(Path.Combine(folder, "report.md"), text.ToString());
    }
}
