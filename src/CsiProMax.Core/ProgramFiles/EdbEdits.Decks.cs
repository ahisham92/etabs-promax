using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;
namespace CsiProMax.ProgramFiles;

/// <summary>
/// Deck properties of the three types, as ETABS 23.2 saved FS07-FS09 of pc-captures/tonight FINALSAVES (2026-12-16, on
/// VD02-spandrel): a new deck is Deck1's record (a filled deck) with its name, a new GUID, its type in field 1 of the
/// DeckInfo (1 filled, 2 unfilled, 3 solid slab) and the values the deck type uses. A value the type does not use keeps
/// Deck1's: the unfilled CPM-DK3 kept Deck1's slab material, slab depth and studs, the solid slab CPM-DK4 kept Deck1's
/// sheet material, ribs, shear thickness and unit weight. The deck sheet may be any material (FS07: CPM-DK2 with a
/// concrete sheet, 4000Psi, field 5 its place in the material list); the slab must be a concrete.
/// </summary>
public sealed partial class EdbEdits
{
    /// <summary>A deck as the .e2k gives it: the type (Filled, Unfilled or SolidSlab) and the values the type writes,
    /// null where the type has none.</summary>
    public sealed record DeckOfType(string Type, string? ConcreteMaterial, string? DeckMaterial, double? SlabDepth, double? RibDepth, double? RibWidthTop,
        double? RibWidthBottom, double? RibSpacing, double? ShearThickness, double? UnitWeight, double? StudDiameter, double? StudHeight, double? StudFu);

    /// <summary>The DeckInfo's type code for the .e2k's DECKTYPE, or 0 for one that is not known.</summary>
    public static int DeckTypeCode(string? type) => type switch { "Filled" => 1, "Unfilled" => 2, "SolidSlab" or "Solid Slab" => 3, _ => 0 };

    /// <summary>Adds a deck of any of the three types as a copy of a deck in the file (<paramref name="like"/>), given the
    /// values its type writes. A SAFE 22.7 file with none starts from ETABS's own Deck1 (Seeds/records-etabs.txt).</summary>
    public void AddDeckOfType(string name, string? like, DeckOfType v)
    {
        var code = DeckTypeCode(v.Type);
        if (code == 0) throw Refused($"deck {name} of type {v.Type}");
        var shells = Model.Section(PropertiesSection).Field("Shells")?.Items ?? throw NoTemplate("the slab and wall property list");
        if (shells.Any(s => s.Field("Name")?.Text == name)) throw Refused($"a second slab, deck or wall property named {name}");
        var sibling = like is null && IsSafe227 ? FirstDeck(shells) : shells.FirstOrDefault(s => s.Field("Name")?.Text == like) ?? throw new InvalidDataException($"The model has no deck property {like}.");
        // SAFE 20.1's decks are of format 8 with the same deck record (its RC-PN file's Deck1, a filled deck); a new one gets
        // 0 at field 43, which SAFE fills in, as in SAFE 20.1's own saves of a new slab and wall (Ahmed 2026-12-17).
        var safe20 = IsSafe20 && Is(sibling, "ShellProperty", 8);
        if (!Is(sibling, "ShellProperty", 10) && !safe20 || sibling.Items![4].Number != 2 || sibling.Field("Deck") is not { Items: { Count: > 18 } }) throw Refused($"a deck like {like}, which is not a deck of the proven format");
        var copy = Fresh(sibling);
        SetText(copy.Field("Name")!, name);
        PutDeck(copy, name, v);
        if (safe20) copy.Items![43].Number = 0;
        shells.Add(copy);
        Changed();
    }

    /// <summary>Puts a deck's type and the values its type uses on a deck's record; a value it does not use stays.</summary>
    void PutDeck(Value copy, string name, DeckOfType v)
    {
        var code = DeckTypeCode(v.Type);
        if (code == 0) throw Refused($"deck {name} of type {v.Type}");
        bool concreteUsed = code != 2, deckUsed = code != 3;
        if (concreteUsed && (v.ConcreteMaterial is null || v.SlabDepth is null || v.StudDiameter is null || v.StudHeight is null || v.StudFu is null)) throw Refused($"deck {name} without its slab values");
        if (deckUsed && (v.DeckMaterial is null || new[] { v.RibDepth, v.RibWidthTop, v.RibWidthBottom, v.RibSpacing, v.ShearThickness, v.UnitWeight }.Any(x => x is null))) throw Refused($"deck {name} without its deck sheet values");
        var concrete = 0;
        if (concreteUsed)
        {
            var (c, type) = MaterialOf(v.ConcreteMaterial!);
            if (type != ConcreteType) throw Refused($"deck {name} with slab material {v.ConcreteMaterial}, which is not a concrete");
            if (!(v.SlabDepth > 0)) throw Refused($"deck {name} with a slab depth of 0 or less");
            concrete = c;
        }
        var sheet = deckUsed ? MaterialOf(v.DeckMaterial!).Number : 0;
        if (deckUsed && new[] { v.RibDepth, v.RibWidthTop, v.RibWidthBottom, v.RibSpacing, v.ShearThickness }.Any(x => !(x > 0))) throw Refused($"deck {name} with a size of 0 or less");
        var deck = copy.Field("Deck")!;
        var d = deck.Items!;
        d[1].Number = code;
        if (concreteUsed)
        {
            copy.Items![ShellPropertyMaterial].Number = concrete;
            SetDouble(d[6], v.SlabDepth!.Value);
            SetDouble(deck.Field("StudDiameter")!, v.StudDiameter!.Value);
            SetDouble(deck.Field("StudHeight")!, v.StudHeight!.Value);
            SetDouble(deck.Field("StudFu")!, v.StudFu!.Value);
        }
        if (deckUsed)
        {
            d[5].Number = sheet;
            foreach (var (k, x) in new[] { (7, v.ShearThickness), (8, v.RibDepth), (9, v.RibWidthTop), (10, v.RibWidthBottom), (11, v.RibSpacing), (18, v.UnitWeight) }) SetDouble(d[k], x!.Value);
        }
    }

    /// <summary>ETABS's own Deck1 as the first deck of a SAFE 22.7 file: the seed is in lb and in, so its lengths, stresses and
    /// weights are put in this file's units, and its materials, which are places in that model's list, are ones of this file
    /// (a value the deck's type does not use stays as it is here).</summary>
    Value FirstDeck(List<Value> shells)
    {
        var copy = SeedRecord("ShellProperty@10", "deck");
        var units = Model.Section(1).Items![1].Items!;
        static string Word(string[] list, long n) => n > 0 && n < list.Length ? list[n] : throw Refused("a first deck in a file whose units are not known");
        var (from, to) = (new Units { Force = "LB", Length = "IN" }, new Units { Force = Word(EdbModel.ForceUnits, units[2].Number), Length = Word(EdbModel.LengthUnits, units[1].Number) });
        void Scale(Value record, ModelUnits.Dim dim, params int[] fields)
        {
            foreach (var k in fields) SetDouble(record.Items![k], ModelUnits.Round(record.Items[k].Double * ModelUnits.Factor(dim, from, to)));
        }
        var deck = copy.Field("Deck")!;
        Scale(copy, ModelUnits.Dim.Len, 27, 28, 29, 30, 31, 32, 34, 35, 36, 41);
        Scale(deck, ModelUnits.Dim.Len, 6, 7, 8, 9, 10, 11, 14, 15, 16);
        Scale(deck, ModelUnits.Dim.Stress, 12, 17, 18); // 18 is the sheet's weight per area, force / length2 as a stress is
        // The composite wall values no deck uses: as this file's own slabs and walls have them, with their materials.
        if (shells.FirstOrDefault(s => Is(s, "ShellProperty", 10))?.Items![50] is { Class: "CompositeWallData" } own) copy.Items![50] = Fresh(own);
        var materials = Model.Section(PropertiesSection).Field("Materials")?.Items ?? throw NoTemplate("the material list");
        int First(long type) => materials.FindIndex(m => m.Field("Type")?.Number == type) + 1;
        var (concrete, steel) = (First(ConcreteType), First(SteelType));
        if (Math.Max(concrete, steel) == 0) throw NoTemplate("a concrete or steel material for a deck");
        copy.Items![ShellPropertyMaterial].Number = concrete > 0 ? concrete : steel;
        deck.Items![5].Number = steel > 0 ? steel : concrete; // a sheet may be a concrete (FS07)
        return copy;
    }
}
