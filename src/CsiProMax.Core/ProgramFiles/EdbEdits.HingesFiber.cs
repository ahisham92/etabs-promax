using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// Fiber hinge definitions (Define > Hinge Properties, Fiber P-M3 and Fiber P-M2-M3), written from the form's rows as
/// ETABS 23.2 saved batch K (K02-hinges-interacting, 2026-12-05; K-*-B is K-*-A with one value x1.1): a copy of K02's
/// K-F3-A (degree of freedom 12) or K-F23-A (11) from Seeds/records-etabs.txt with, in its FiberHinge record, the count of
/// fibers and one FiberFiber per fiber (material's place in the material list from 1, area, coordinate 2, coordinate 3),
/// and for P-M2-M3 the relative hinge length in field 10 of the nonlinear record (K-F23-B). P-M3 keeps the seed's length
/// 1: its table has none. An absolute length is in the same field with field 11 at 0, and fibers from the frame's own section
/// are the FiberHinge record's first field 1 with no fibers (GP9f, 2026-12-23). K02 showed only fibers without a stress-strain curve of their own (ETABS dropped SSC1).
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>A fiber hinge: degree of freedom 12 (P-M3) or 11 (P-M2-M3), the length (P-M2-M3 only), the fibers, none when
    /// they come from the frame's own section.</summary>
    public sealed record FiberHinge(int Dof, double? Length, IReadOnlyList<(string Material, double Area, double Coord2, double Coord3)> Fibers, bool LengthAbsolute = false, bool FromSection = false);

    public void AddFiberHinge(string name, FiberHinge h)
    {
        if (h.Dof is not (11 or 12)) throw Refused("a fiber hinge other than P-M3 or P-M2-M3");
        if (h.Fibers.Count == 0 != h.FromSection) throw Refused(h.FromSection ? "fibers of its own on a hinge that takes them from the frame section" : "a fiber hinge without fibers");
        if (h.Dof == 11 != h.Length.HasValue) throw Refused("a length on a P-M3 fiber hinge, or none on a P-M2-M3 one");
        if (h.Dof == 12 && h.Fibers.Any(f => f.Coord3 != 0)) throw Refused("a coordinate 3 on a P-M3 fiber hinge");
        var section = Model.Section(LoadsSection).Items;
        if (section is null || section.Count <= HingePropertyList || section[HingePropertyList].Kind != Kind.List) throw NoTemplate("the hinge property list");
        var list = section[HingePropertyList];
        if (list.Items?.Any(x => x.Field("Name")?.Text == name) == true) throw Refused($"a second hinge property named {name}");
        var materials = h.Fibers.Select(f => MaterialOf(f.Material).Number).ToList();
        var hinge = Fresh(SeedRecord("HingeProperty@3", h.Dof.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        SetText(hinge.Field("Name")!, name);
        if (h.Length is { } length)
        {
            SetDouble(hinge.Field("Nonlinear")!.Items![10], length);
            hinge.Field("Nonlinear")!.Items![11].Number = h.LengthAbsolute ? 0 : 1;
        }
        var fh = hinge.Field("FiberHinge") ?? throw NoTemplate("a fiber hinge's fibers");
        var fibers = fh.Field("Fibers")?.Items is { Count: > 0 } seedFibers ? seedFibers : throw NoTemplate("a fiber hinge's fiber");
        var like = fibers[0];
        var written = new List<Value>();
        for (var i = 0; i < h.Fibers.Count; i++)
        {
            var fiber = like.Clone();
            fiber.Field("Material")!.Number = materials[i];
            SetDouble(fiber.Field("Area")!, h.Fibers[i].Area);
            SetDouble(fiber.Field("Coord2")!, h.Fibers[i].Coord2);
            SetDouble(fiber.Field("Coord3")!, h.Fibers[i].Coord3);
            written.Add(fiber);
        }
        fh.Items![0].Number = h.FromSection ? 1 : 0;
        fh.Field("Fibers")!.Items = written.Count == 0 ? null : written; // no list at all, as ETABS writes it (GP9f)
        fh.Field("NFibers")!.Number = written.Count;
        (list.Items ??= []).Add(hinge);
        Changed();
    }

    /// <summary>A material's name by its place in the material list from 1 (a fiber's material).</summary>
    internal static string? MaterialNameAt(ProgramModel model, long oneBased)
    {
        var materials = model.Section(PropertiesSection).Field("Materials")?.Items;
        return materials is not null && oneBased >= 1 && oneBased <= materials.Count ? materials[(int)oneBased - 1].Field("Name")?.Text : null;
    }
}
