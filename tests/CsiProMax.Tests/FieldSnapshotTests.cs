/// <summary>
/// The field steps that put the model back after their checks tell the command test when they take the snapshot and
/// when they put it back (FieldContext.Snapshotting, PutBack), so the test keeps the .EDB of that moment and puts it back
/// with the model. Without it the next save had to undo every change the steps wrote, and the writer refused
/// define_rebar_size on 00-base and the run copy for the Draw and Edit steps' areas and joints (rerun 2026-12-15).
/// </summary>
static class FieldSnapshotTests
{
    public static IEnumerable<(string, Action)> All()
    {
        yield return ("field steps: each model put back is told to the command test, and each snapshot is taken after it", () =>
        {
            var root = SourceText.Root();
            var steps = File.ReadAllText(Path.Combine(root, "src", "CsiProMax.Assistant", "Field", "ModelerFieldSteps.cs"));
            var rollbacks = System.Text.RegularExpressions.Regex.Matches(steps, @"modeler\.Rollback\(").Count;
            var putBacks = System.Text.RegularExpressions.Regex.Matches(steps, @"modeler\.Rollback\([^;]*\);\s*ctx\.PutBack\?\.Invoke\(\);").Count;
            if (rollbacks == 0 || putBacks != rollbacks) throw new Exception($"{rollbacks} put-backs, {putBacks} told to the test");
            var snapshots = System.Text.RegularExpressions.Regex.Matches(steps, @"ctx\.Snapshotting\?\.Invoke\(\);\s*var before = CsiProMax\.Model\.ModelFile\.ToJson\(").Count;
            if (snapshots != rollbacks) throw new Exception($"{snapshots} snapshots told to the test, {rollbacks} put-backs");
            var test = File.ReadAllText(Path.Combine(root, "tests", "CsiProMax.Tests", "EdbSaveTests.cs"));
            if (!test.Contains("ctx.Snapshotting = ", StringComparison.Ordinal) || !test.Contains("ctx.PutBack = ", StringComparison.Ordinal)) throw new Exception("the command test does not keep the file with the snapshot");
        });
    }
}
