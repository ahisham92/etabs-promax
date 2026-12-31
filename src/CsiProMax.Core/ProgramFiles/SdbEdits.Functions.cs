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
