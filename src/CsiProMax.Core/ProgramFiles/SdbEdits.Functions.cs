using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>A code's response spectrum and a generated time history (Define > Functions), as SAP2000 26.3 saved them in Q1t
/// to Q1x and Q2 (2026-12-23): the record of a user function with the code's number after its type and the code's values at
/// their places (<see cref="SapFunctionRecords"/>). Only a User Periodic history has points, in the same list as a user function's.</summary>
public sealed partial class SdbEdits
{
    /// <summary>Adds a function of a code or a generated history from its table's first row and its points; with
    /// <paramref name="change"/> the model's function of that name becomes it, in its own place, so the load cases that
    /// use it stay as they are.</summary>
    public void SetCodedFunction(string name, SapFunctionRecords.Shape shape, IReadOnlyDictionary<string, string> row, double[] x, double[] y, double? damping, bool change = false)
    {
        if (!shape.HasPoints) (x, y) = ([], []);
        if (!change) AddFunction(name, TypeWord(shape.Type), x, y, damping, !shape.HasPoints);
        else ChangeFunction(name, shape.Type, x, y, damping, !shape.HasPoints);
        var f = List("Functions").First(r => r.Field("Name")?.Text == name);
        if (f.Items![3] is not { Kind: Kind.Int32 } code) throw Refused("a function record of a shape not seen");
        code.Number = shape.Code;
        foreach (var guess in SapFunctionRecords.Write(f, shape, row)) NotProven(guess);
    }

    /// <summary>What a time history matched to a spectrum keeps (every function's record has the part, mostly empty).</summary>
    static Value? MatchedPart(Value function) => function.Items?.Find(v => v?.Class == "THSCALING");

    internal const string MatchedTable = "FUNCTION - TIME HISTORY - MATCHED TO RESPONSE SPECTRUM";

    /// <summary>Adds or changes a time history matched to a spectrum, as SAP2000 26.3 keeps M1 and M2 (L418, 2026-12-31): a user
    /// history's points, code 8, and beside them the points once more with their time step and what was chosen on the form. The
    /// spectra SAP2000 draws on its form are its own work and are left empty.</summary>
    public void SetMatchedHistory(string name, IReadOnlyDictionary<string, string> row, double[] x, double[] y, bool change)
    {
        var step = x.Length > 1 ? x[1] - x[0] : 0;
        if (step <= 0 || Math.Abs(x[0]) > 1e-9 || x.Where((t, i) => Math.Abs(t - i * step) > 1e-6 * Math.Max(step, 1)).Any()) throw Refused($"matched time history {name}, whose points are not at equal steps from 0");
        string Said(string column) => row.TryGetValue(column, out var v) ? v.Trim() : "";
        long Word(string column, params (string Word, long Number)[] known) => known.Where(k => k.Word.Equals(Said(column), StringComparison.OrdinalIgnoreCase)).Select(k => (long?)k.Number).FirstOrDefault()
            ?? throw Refused($"matched time history {name} with {column} \"{Said(column)}\"");
        double Number(string column) => double.TryParse(Said(column), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : throw Refused($"matched time history {name} without its {column}");
        var functions = List("Functions");
        long Place(string column, int type)
        {
            if (Said(column) is "" || Said(column).Equals("Program Default", StringComparison.OrdinalIgnoreCase)) return -1;
            var at = functions.FindIndex(f => f.Field("Name")?.Text.Equals(Said(column), StringComparison.OrdinalIgnoreCase) == true && f.Field("Type")?.Number == type) + 1;
            return at > 0 ? at : throw new InvalidDataException($"The model has no function {Said(column)}, which the matched time history {name} uses.");
        }
        long method = Word("SpecMatchMethod", ("Frequency Domain", 1), ("Time Domain", 2)), range = Word("FreqRangeOption", ("Program Determined", 1), ("User Defined", 2)),
            targetUnits = Word("RSAccUnits", ("g Units", 3)), referenceUnits = Word("RefTHAccUnits", ("g Units", 3)), target = Place("TargetRS", 1), reference = Place("RefAccTH", 2);
        double recursions = Number("nRecur"), factor = Number("RecurFact"), low = range == 2 ? Number("FreqF1") : 0.01, high = range == 2 ? Number("FreqF2") : 100;
        if (change) ChangeFunction(name, 2, x, y, null); else AddFunction(name, "TH", x, y, null);
        var made = functions.First(r => r.Field("Name")?.Text == name);
        var part = MatchedPart(made) ?? throw NoTemplate("a time history with the matching part");
        made.Items![3].Number = 8;
        // M1 and M2 both have 0.005 at byte 12 of the bytes after the code; both have points 0.02 apart, so whether it follows the step is not known.
        if (made.Items[4] is not { Kind: Kind.Raw, Bytes.Length: 28 } after) throw NoTemplate("a time history of the shape SAP2000 26.3 saved");
        after.Bytes = (byte[])after.Bytes.Clone();
        BitConverter.GetBytes(0.005).CopyTo(after.Bytes, 12);
        // Byte 4 of the bytes after the damping is 1 in a user history and 0 in a matched one, as in every generated history.
        if (made.Items[6] is not { Kind: Kind.Raw, Bytes.Length: 66 } user) throw NoTemplate("a time history of the shape SAP2000 26.3 saved");
        user.Bytes = (byte[])user.Bytes.Clone();
        user.Bytes[4] = 0;
        foreach (var (field, n) in new[] { ("Method", method), ("Target", target), ("Reference", reference), ("NHistory", x.Length), ("Range", range), ("TargetUnits", targetUnits), ("ReferenceUnits", referenceUnits), ("Recursions", (long)recursions) })
            part.Field(field)!.Number = n;
        foreach (var (field, v) in new[] { ("Step", Math.Round(step, 9)), ("F1", low), ("F2", high), ("Factor", factor) }) SetDouble(part.Field(field)!, v);
        part.Field("History")!.Items = [.. y.Select(v => new Value { Kind = Kind.Double, Bytes = BitConverter.GetBytes(v) })];
    }

    static string TypeWord(int type) => FunctionTypes.First(t => t.Value == type).Key;

    /// <summary>Gives the model's function new points, as a user function of the same type. Another type is refused: load
    /// cases of that type use it.</summary>
    public void ChangeFunction(string name, int type, double[] x, double[] y, double? damping, bool noPoints = false)
    {
        if (x.Length != y.Length || (x.Length == 0 && !noPoints)) throw new ArgumentException("A function needs the same number of X and value points, at least one.");
        var functions = List("Functions");
        var f = functions.FirstOrDefault(r => r.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no function {name}.");
        if (!Is(f, "FUNCSHUNARRAY", 8) || f.Field("Type")?.Number != type) throw Refused($"function {name} as another type of function");
        // A matched time history made a user function lets go of its spectra and of the functions it was matched with.
        if (type == 2 && f.Items![3].Number == 8 && MatchedPart(f) is { } part)
        {
            var plain = functions.FirstOrDefault(r => Is(r, "FUNCSHUNARRAY", 8) && r.Items![3].Number != 8 && MatchedPart(r) is not null) ?? throw NoTemplate("a function without matching");
            f.Items[f.Items.IndexOf(part)] = Clone(MatchedPart(plain)!);
        }
        f.Items![3].Number = 1;
        if (damping is { } d) SetDouble(f.Field("DampingRatio")!, d);
        var place = functions.IndexOf(f) + 1;
        var points = List("TimeVaryings");
        var like = points.LastOrDefault(p => Is(p, "TVARRAY", 1));
        if (like is null && !noPoints) throw NoTemplate("a function point");
        var at = points.FindIndex(p => p.Field("Function")?.Number == place);
        points.RemoveAll(p => p.Field("Function")?.Number == place);
        if (at < 0 || at > points.Count) at = points.Count;
        points.InsertRange(at, x.Select((t, i) =>
        {
            var p = Clone(like!);
            p.Field("Function")!.Number = place;
            SetDouble(p.Field("X")!, t);
            SetDouble(p.Field("Value")!, y[i]);
            return p;
        }));
        Recount("TimeVaryings");
    }
}
