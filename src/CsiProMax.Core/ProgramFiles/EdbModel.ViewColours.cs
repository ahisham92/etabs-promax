using CsiProMax.Model;

namespace CsiProMax.ProgramFiles;

public static partial class EdbModel
{
    sealed partial class Writer
    {
        /// <summary>The colours the file gives its sections, slab and wall properties, materials, springs and groups, and those of the screen, the
        /// printer and the colour printer (Options > Graphics Colors > Display), for View by Colors of (2026-12-31).</summary>
        internal void PutViewColours(StructuralModel m)
        {
            var all = new ViewColours.OfFile();
            void Put(string kind, IEnumerable<Value> records)
            {
                foreach (var v in records)
                    if (v.Items is not null && v.Field("Name")?.Text is { Length: > 0 } name && v.Field("Color") is { } c) all.Names[(kind, name)] = ColourNames.TryGetValue((int)c.Number, out var word) ? word : N(c.Number);
            }
            Put(ViewColours.Materials, Records(s2, 0)); Put(ViewColours.Frames, Records(s2, 2)); Put(ViewColours.Shells, Records(s2, 8));
            foreach (var list in new[] { "PointSprings", "LineSprings", "AreaSprings" }) Put(ViewColours.Springs, s2.Field(list)?.Items ?? []);
            Put(ViewColours.Groups, AllRecords(s7).Where(r => r.Class == "Group"));
            all.Devices.AddRange(ColourRows(s1).Where(r => r.Table == "Options - Colors - Display").Select(r => r.Row));
            if (all.Names.Count + all.Devices.Count > 0) m.ColoursOfFile = all;
        }
    }
}
