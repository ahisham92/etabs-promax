using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>Fields of a record taken as the bytes the file holds, for a value the layout splits over several of them (the run
/// options, SAFE's slab stress limits): a byte is found by its place and each field takes its share back. A text a model
/// first made in an older version holds there counts as one byte, as EdbModel.RunBytes counts it.</summary>
sealed class RunFields(IEnumerable<Value> fields)
{
    readonly List<Value> fields = [.. fields];

    static byte[] Of(Value v) => v.Kind == Kind.Text ? [0] : EdbModel.Bytes(v);

    public int Length => fields.Sum(v => Of(v).Length);

    /// <summary>Writes the bytes from this place on.</summary>
    public void Put(int at, byte[] with)
    {
        var start = 0;
        foreach (var v in fields)
        {
            var own = Of(v);
            var (from, to) = (Math.Max(at, start), Math.Min(at + with.Length, start + own.Length));
            if (from < to)
            {
                for (var i = from; i < to; i++) own[i - start] = with[i - at];
                switch (v.Kind)
                {
                    case Kind.Byte: v.Number = own[0]; break;
                    case Kind.Int32: v.Number = BitConverter.ToInt32(own, 0); break;
                    case Kind.Double or Kind.Raw: v.Bytes = own; break;
                    default: throw new NotSupportedException($"A {v.Kind} field cannot take part of a value.");
                }
            }
            start += own.Length;
        }
        if (at + with.Length > start) throw new InvalidDataException("The record is shorter than the place written to.");
    }
}
