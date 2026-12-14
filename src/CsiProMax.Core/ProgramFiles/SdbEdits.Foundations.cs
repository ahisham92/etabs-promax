using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CsiProMax.Model;
using static CsiProMax.ProgramFiles.RecordLayouts;

namespace CsiProMax.ProgramFiles;

/// <summary>
/// SAP2000 foundation properties (Define > Foundation Properties) read from and written into the .SDB as SAP2000 26.3
/// saved them (sap2000-objects part 3, Ahmed's PC, 2026-12-04: 00_base3 has the two default properties, 01_properties the
/// same with ISO3x2, an Isolated Footing of Lx 3, Ly 2, T 0.6 and layer 1 Ks 25000, and STRIP3, a Combined Footing of
/// Ly 3, T 0.8, added by the form; pictures A1, A1b, B1). SAP2000's .$2k writes no rows of them, so the Engine keeps
/// them in its own table (<see cref="SapFoundations.PropertyTable"/>), and an .SDB save had lost them (0.4.115).
/// <list type="bullet">
/// <item>The properties are a list at byte 32 of the bridge settings record. Each is a record with the property's name
/// and a record of SAP2000's foundation component, which keeps the name, a GUID, the material's GUID and the values as
/// XML text: FootingLx, FootingLy, FootingTh, VerticalOffset (half the thickness: 0.5, 0.3, 0.4 in the saves), Layers
/// ("Ks,thickness,shear factor" per layer, "|" between).</item>
/// <item>A new property is a copy of ISO3x2's or STRIP3's own record (below) with the name, a new GUID, the material's
/// GUID and the values set, added at the end of the list, as 01_properties has them. Everything else in the file was
/// the same in the two saves (SAP2000 gave the two default properties new GUIDs on saving).</item>
/// <item>Only what the saves changed is written: the name, Lx and Ly, the thickness and the layers' Ks. A property whose
/// mesh size, soil cover, cantilevers, material, layer count, layer thickness or shear factor is not the form's default
/// is refused by name: no save shows where SAP2000 keeps those changed (AverageKs and NKZones, for one, stayed 27000 and
/// 2 when ISO3x2's Ks changed).</item>
/// <item>A delete takes the property's record out of the list: 00_base3 is 01_properties with ISO3x2 and STRIP3 taken
/// out. The last property, and a property of a model with foundations drawn (whose assemblies name properties), are
/// refused: no save shows either.</item>
/// </list>
/// </summary>
public sealed partial class SdbEdits
{
    /// <summary>ISO3x2 of sap2000-objects part 3 01_properties (SAP2000 26.3, 2026-12-04) byte for byte.</summary>
    const string IsolatedFootingRecord01 = "0118535F427269646765466F756E646174696F6E537072696E6702000000010649534F337832030000000000000001060000000200000002000000020000000200000002000000020000000106000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000F03F000000000000F03F012445787465726E616C456E746974794D616E616765722E63456E7469747957726170706572010000000649534F3378322434663930633865322D373762652D346632622D393636322D30316639613366313062633102000000010000002438313364323032302D663236612D346436312D616664342D61333066336232366165663001010000002545787465726E616C456E746974794D616E616765722E635265666572656E6365644974656D01000000010000000F7E4E6F7468696E67537472696E677E2434613837653439312D653861382D343738362D616165662D323562366230666339346566000019435369466F756E646174696F6E73207631204275696C6420300131010000000001ED0800003F786D6C2076657273696F6E3D22312E30223F3E0D0A093C43427269646765466F756E646174696F6E50726F70657274793E0D0A09093C4D79426173653E0D0A090909093C43466F756E646174696F6E50726F70657274793E0D0A09090909093C4D79426173653E0D0A090909090909093C4353757065724F626A65637450726F70657274793E0D0A09090909090909093C4D79426173653E0D0A090909090909090909093C43456E7469747950726F70657274793E0D0A09090909090909090909093C4D79426173653E0D0A090909090909090909090909093C43456E74697479426173653E0D0A09090909090909090909090909093C4E616D653E49534F3378323C2F4E616D653E0D0A09090909090909090909090909093C4D79475549443E34663930633865322D373762652D346632622D393636322D3031663961336631306263313C2F4D79475549443E0D0A09090909090909090909090909093C456E74697479547970653E466F756E646174696F6E50726F70657274793C2F456E74697479547970653E0D0A09090909090909090909090909093C56657273696F6E3E313C2F56657273696F6E3E0D0A090909090909090909090909093C2F43456E74697479426173653E0D0A09090909090909090909093C2F4D79426173653E0D0A09090909090909090909093C4D7953656C663E0D0A09090909090909090909093C2F4D7953656C663E0D0A090909090909090909093C2F43456E7469747950726F70657274793E0D0A09090909090909093C2F4D79426173653E0D0A09090909090909093C4D7953656C663E0D0A09090909090909093C2F4D7953656C663E0D0A090909090909093C2F4353757065724F626A65637450726F70657274793E0D0A09090909093C2F4D79426173653E0D0A09090909093C4D7953656C663E0D0A0909090909093C4E756D626572436F6E6E656374696F6E733E313C2F4E756D626572436F6E6E656374696F6E733E0D0A0909090909093C436F6E6E656374696F6E547970653E307C313C2F436F6E6E656374696F6E547970653E0D0A0909090909093C566572746963616C4F66667365743E302E333C2F566572746963616C4F66667365743E0D0A09090909093C2F4D7953656C663E0D0A0909090909093C54656D706C6174653E313C2F54656D706C6174653E0D0A090909093C2F43466F756E646174696F6E50726F70657274793E0D0A09093C2F4D79426173653E0D0A09093C4D7953656C663E0D0A0909093C54656D706C61746550726F70657274793E0D0A090909093C427269646765466F756E646174696F6E50726F70657274793E0D0A09090909093C436C61737356657273696F6E3E313C2F436C61737356657273696F6E3E0D0A09090909093C54656D706C617465547970653E49736F6C61746564466F6F74696E673C2F54656D706C617465547970653E0D0A09090909093C466F6F74696E674D6174657269616C475549443E34613837653439312D653861382D343738362D616165662D3235623662306663393465663C2F466F6F74696E674D6174657269616C475549443E0D0A09090909093C466F6F74696E674C65667443616E74696C657665723E303C2F466F6F74696E674C65667443616E74696C657665723E0D0A09090909093C466F6F74696E67526967687443616E74696C657665723E303C2F466F6F74696E67526967687443616E74696C657665723E0D0A09090909093C466F6F74696E674C783E333C2F466F6F74696E674C783E0D0A09090909093C466F6F74696E674C793E323C2F466F6F74696E674C793E0D0A09090909093C466F6F74696E6754683E302E363C2F466F6F74696E6754683E0D0A09090909093C4D6178696D756D4D65736853697A653E313C2F4D6178696D756D4D65736853697A653E0D0A09090909093C50696C654469616D657465723E303C2F50696C654469616D657465723E0D0A09090909093C50696C654C656E6774683E303C2F50696C654C656E6774683E0D0A09090909093C4E50696C6573583E303C2F4E50696C6573583E0D0A09090909093C4E50696C6573593E303C2F4E50696C6573593E0D0A09090909093C50696C6553706163696E67583E303C2F50696C6553706163696E67583E0D0A09090909093C50696C6553706163696E67593E303C2F50696C6553706163696E67593E0D0A09090909093C50696C654C656E67746841626F7665536F696C3E303C2F50696C654C656E67746841626F7665536F696C3E0D0A09090909093C50696C65426174746572416E676C65583E303C2F50696C65426174746572416E676C65583E0D0A09090909093C50696C65426174746572416E676C65593E303C2F50696C65426174746572416E676C65593E0D0A09090909093C50696C65426173654469616D657465723E303C2F50696C65426173654469616D657465723E0D0A09090909093C50696C65426173654C656E6774683E303C2F50696C65426173654C656E6774683E0D0A09090909093C50696C6557616C6C546869636B6E6573733E303C2F50696C6557616C6C546869636B6E6573733E0D0A09090909093C53686166744973486F6C6C6F773E46616C73653C2F53686166744973486F6C6C6F773E0D0A09090909093C4F76657268616E67583E303C2F4F76657268616E67583E0D0A09090909093C4F76657268616E67593E303C2F4F76657268616E67593E0D0A09090909093C537072696E673E2D317C2D317C2D317C2D317C307C303C2F537072696E673E0D0A09090909093C536F696C436F7665723E313C2F536F696C436F7665723E0D0A09090909093C417665726167654B733E32373030303C2F417665726167654B733E0D0A09090909093C4E4B5A6F6E65733E323C2F4E4B5A6F6E65733E0D0A09090909093C5573654173446566756C743E46616C73653C2F5573654173446566756C743E0D0A09090909093C4C61796572733E32353030302C322C302E317C33363030302C322C302E313C2F4C61796572733E0D0A090909093C2F427269646765466F756E646174696F6E50726F70657274793E0D0A0909093C2F54656D706C61746550726F70657274793E0D0A09093C2F4D7953656C663E0D0A093C2F43427269646765466F756E646174696F6E50726F70657274793E0D0A";

    /// <summary>STRIP3 of the same save byte for byte.</summary>
    const string CombinedFootingRecord01 = "0118535F427269646765466F756E646174696F6E537072696E67020000000106535452495033030000000000000001060000000200000002000000020000000200000002000000020000000106000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000F03F000000000000F03F012445787465726E616C456E746974794D616E616765722E63456E746974795772617070657201000000065354524950332464383635353737622D616430382D343732632D396163392D39323239353462356633363702000000010000002438313364323032302D663236612D346436312D616664342D61333066336232366165663001010000002545787465726E616C456E746974794D616E616765722E635265666572656E6365644974656D01000000010000000F7E4E6F7468696E67537472696E677E2434613837653439312D653861382D343738362D616165662D323562366230666339346566000019435369466F756E646174696F6E73207631204275696C6420300131010000000001010900003F786D6C2076657273696F6E3D22312E30223F3E0D0A093C43427269646765466F756E646174696F6E50726F70657274793E0D0A09093C4D79426173653E0D0A090909093C43466F756E646174696F6E50726F70657274793E0D0A09090909093C4D79426173653E0D0A090909090909093C4353757065724F626A65637450726F70657274793E0D0A09090909090909093C4D79426173653E0D0A090909090909090909093C43456E7469747950726F70657274793E0D0A09090909090909090909093C4D79426173653E0D0A090909090909090909090909093C43456E74697479426173653E0D0A09090909090909090909090909093C4E616D653E5354524950333C2F4E616D653E0D0A09090909090909090909090909093C4D79475549443E64383635353737622D616430382D343732632D396163392D3932323935346235663336373C2F4D79475549443E0D0A09090909090909090909090909093C456E74697479547970653E466F756E646174696F6E50726F70657274793C2F456E74697479547970653E0D0A09090909090909090909090909093C56657273696F6E3E313C2F56657273696F6E3E0D0A090909090909090909090909093C2F43456E74697479426173653E0D0A09090909090909090909093C2F4D79426173653E0D0A09090909090909090909093C4D7953656C663E0D0A09090909090909090909093C2F4D7953656C663E0D0A090909090909090909093C2F43456E7469747950726F70657274793E0D0A09090909090909093C2F4D79426173653E0D0A09090909090909093C4D7953656C663E0D0A09090909090909093C2F4D7953656C663E0D0A090909090909093C2F4353757065724F626A65637450726F70657274793E0D0A09090909093C2F4D79426173653E0D0A09090909093C4D7953656C663E0D0A0909090909093C4E756D626572436F6E6E656374696F6E733E323C2F4E756D626572436F6E6E656374696F6E733E0D0A0909090909093C436F6E6E656374696F6E547970653E307C317C313C2F436F6E6E656374696F6E547970653E0D0A0909090909093C566572746963616C4F66667365743E302E343C2F566572746963616C4F66667365743E0D0A09090909093C2F4D7953656C663E0D0A0909090909093C54656D706C6174653E323C2F54656D706C6174653E0D0A090909093C2F43466F756E646174696F6E50726F70657274793E0D0A09093C2F4D79426173653E0D0A09093C4D7953656C663E0D0A0909093C54656D706C61746550726F70657274793E0D0A090909093C427269646765466F756E646174696F6E50726F70657274793E0D0A09090909093C436C61737356657273696F6E3E313C2F436C61737356657273696F6E3E0D0A09090909093C54656D706C617465547970653E436F6D62696E6564466F6F74696E673C2F54656D706C617465547970653E0D0A09090909093C466F6F74696E674D6174657269616C475549443E34613837653439312D653861382D343738362D616165662D3235623662306663393465663C2F466F6F74696E674D6174657269616C475549443E0D0A09090909093C466F6F74696E674C65667443616E74696C657665723E322E353C2F466F6F74696E674C65667443616E74696C657665723E0D0A09090909093C466F6F74696E67526967687443616E74696C657665723E322E353C2F466F6F74696E67526967687443616E74696C657665723E0D0A09090909093C466F6F74696E674C783E31303C2F466F6F74696E674C783E0D0A09090909093C466F6F74696E674C793E333C2F466F6F74696E674C793E0D0A09090909093C466F6F74696E6754683E302E383C2F466F6F74696E6754683E0D0A09090909093C4D6178696D756D4D65736853697A653E313C2F4D6178696D756D4D65736853697A653E0D0A09090909093C50696C654469616D657465723E303C2F50696C654469616D657465723E0D0A09090909093C50696C654C656E6774683E303C2F50696C654C656E6774683E0D0A09090909093C4E50696C6573583E303C2F4E50696C6573583E0D0A09090909093C4E50696C6573593E303C2F4E50696C6573593E0D0A09090909093C50696C6553706163696E67583E303C2F50696C6553706163696E67583E0D0A09090909093C50696C6553706163696E67593E303C2F50696C6553706163696E67593E0D0A09090909093C50696C654C656E67746841626F7665536F696C3E303C2F50696C654C656E67746841626F7665536F696C3E0D0A09090909093C50696C65426174746572416E676C65583E303C2F50696C65426174746572416E676C65583E0D0A09090909093C50696C65426174746572416E676C65593E303C2F50696C65426174746572416E676C65593E0D0A09090909093C50696C65426173654469616D657465723E303C2F50696C65426173654469616D657465723E0D0A09090909093C50696C65426173654C656E6774683E303C2F50696C65426173654C656E6774683E0D0A09090909093C50696C6557616C6C546869636B6E6573733E303C2F50696C6557616C6C546869636B6E6573733E0D0A09090909093C53686166744973486F6C6C6F773E46616C73653C2F53686166744973486F6C6C6F773E0D0A09090909093C4F76657268616E67583E303C2F4F76657268616E67583E0D0A09090909093C4F76657268616E67593E303C2F4F76657268616E67593E0D0A09090909093C537072696E673E2D317C2D317C2D317C2D317C307C303C2F537072696E673E0D0A09090909093C536F696C436F7665723E313C2F536F696C436F7665723E0D0A09090909093C417665726167654B733E32373030303C2F417665726167654B733E0D0A09090909093C4E4B5A6F6E65733E323C2F4E4B5A6F6E65733E0D0A09090909093C5573654173446566756C743E46616C73653C2F5573654173446566756C743E0D0A09090909093C4C61796572733E31383030302E3030303030303030303030342C322C302E317C33363030302C322C302E313C2F4C61796572733E0D0A090909093C2F427269646765466F756E646174696F6E50726F70657274793E0D0A0909093C2F54656D706C61746550726F70657274793E0D0A09093C2F4D7953656C663E0D0A093C2F43427269646765466F756E646174696F6E50726F70657274793E0D0A";

    static readonly Dictionary<string, string> FootingTypes = new(StringComparer.Ordinal) { ["IsolatedFooting"] = "Isolated Footing", ["CombinedFooting"] = "Combined Footing" };

    /// <summary>The model's foundation properties as the Engine's rows (<see cref="SapFoundations.PropertyFields"/>), or
    /// null when the file has no list of them. A property of a type the Engine does not draw is left out.</summary>
    public static List<Dictionary<string, string>>? FoundationRows(Value root)
    {
        if (root.Field("BridgeMisc")?.Field("FoundationProperties") is not { Items: { } list }) return null;
        var materials = root.Field("Materials")?.Items ?? [];
        var rows = new List<Dictionary<string, string>>();
        foreach (var p in list)
        {
            if (!Is(p, "S_BridgeFoundationSpring", 2) || p.Field("Entity")?.Field("Xml") is not { Items: { } bytes }) continue;
            var xml = Encoding.UTF8.GetString(bytes.Select(b => (byte)b.Number).ToArray());
            if (!FootingTypes.TryGetValue(Tag(xml, "TemplateType") ?? "", out var type)) continue;
            var guid = Tag(xml, "FootingMaterialGUID") ?? "";
            var row = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Name"] = p.Field("Name")!.Text,
                ["Type"] = type,
                ["Material"] = materials.FirstOrDefault(m => m.Field("Guid")?.Text.Equals(guid, StringComparison.OrdinalIgnoreCase) == true)?.Field("Name")?.Text ?? "",
            };
            if (type == "Isolated Footing") row["Lx"] = Tag(xml, "FootingLx") ?? "";
            row["Ly"] = Tag(xml, "FootingLy") ?? "";
            if (type == "Combined Footing") { row["L1"] = Tag(xml, "FootingLeftCantilever") ?? ""; row["L2"] = Tag(xml, "FootingRightCantilever") ?? ""; }
            row["T"] = Tag(xml, "FootingTh") ?? "";
            row["MeshSize"] = Tag(xml, "MaximumMeshSize") ?? "";
            row["SoilCover"] = Tag(xml, "SoilCover") ?? "";
            // SAP2000 keeps "Ks,thickness,shear factor"; the Engine's row "thickness,Ks,shear factor".
            row["Layers"] = string.Join(";", (Tag(xml, "Layers") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Split(',')).Select(v => v.Length == 3 ? $"{v[1]},{v[0]},{v[2]}" : string.Join(",", v)));
            rows.Add(row);
        }
        return rows;
    }

    /// <summary>Why a foundation property row cannot be written as SAP2000 26.3 saves it, or null when it can: only the
    /// fields the part 3 saves changed may differ from the form's defaults.</summary>
    public static string? FoundationRefusal(IReadOnlyDictionary<string, string> row)
    {
        var name = row.GetValueOrDefault("Name") ?? "";
        var type = row.GetValueOrDefault("Type") ?? "";
        if (type is not ("Isolated Footing" or "Combined Footing")) return $"foundation property {name} of type {type}: the SAP2000 26.3 saves show Isolated Footing and Combined Footing only";
        const string saves = "the SAP2000 26.3 saves (sap2000-objects part 3 01_properties) keep the form's default";
        string Need(string what) => $"foundation property {name} with {what}: {saves}; a SAP2000 26.3 save of a property with it changed is needed";
        var dflt = SapFoundations.Default(type);
        foreach (var f in type == "Isolated Footing" ? new[] { "Lx", "Ly", "T" } : ["Ly", "T"])
            if (!(Num(row.GetValueOrDefault(f)) > 0)) return $"foundation property {name}: {f} is more than 0";
        foreach (var (f, words) in new[] { ("MeshSize", "Max Mesh Size"), ("SoilCover", "Soil Cover"), ("L1", "Left Cantilever L1"), ("L2", "Right Cantilever L2") })
            if (dflt.TryGetValue(f, out var d) && !Same(Num(row.GetValueOrDefault(f) ?? d), Num(d)))
                return Need($"{words} {row.GetValueOrDefault(f)} (default {d})");
        if (!(row.GetValueOrDefault("Material") ?? dflt["Material"]).Equals(dflt["Material"], StringComparison.OrdinalIgnoreCase))
            return Need($"material {row["Material"]} (default {dflt["Material"]})");
        var layers = Layers(row.GetValueOrDefault("Layers") ?? dflt["Layers"]);
        var given = Layers(dflt["Layers"]);
        if (layers.Count != given.Count) return Need($"{layers.Count} soil layers (default {given.Count})");
        for (var i = 0; i < layers.Count; i++)
        {
            if (layers[i].Length != 3 || !(layers[i][1] > 0)) return $"foundation property {name}: each soil layer is thickness, Ks, shear factor, with Ks more than 0";
            if (!Same(layers[i][0], given[i][0])) return Need($"layer {i + 1} {N(layers[i][0])} thick (default {N(given[i][0])})");
            if (!Same(layers[i][2], given[i][2])) return Need($"layer {i + 1} shear factor {N(layers[i][2])} (default {N(given[i][2])})");
        }
        return null;
    }

    /// <summary>Two rows of one property with the same values (numbers to 1e-9 of their size, the layers one by one).</summary>
    public static bool SameFoundation(IReadOnlyDictionary<string, string> a, IReadOnlyDictionary<string, string> b)
    {
        foreach (var k in a.Keys.Union(b.Keys))
        {
            string x = a.GetValueOrDefault(k) ?? "", y = b.GetValueOrDefault(k) ?? "";
            if (k == "Layers")
            {
                var (p, q) = (Layers(x), Layers(y));
                if (p.Count != q.Count || p.Zip(q).Any(t => t.First.Length != t.Second.Length || t.First.Zip(t.Second).Any(u => !Same(u.First, u.Second)))) return false;
            }
            else if (!(x.Equals(y, StringComparison.OrdinalIgnoreCase) || Same(Num(x), Num(y)))) return false;
        }
        return true;
    }

    /// <summary>Adds a foundation property, as Define > Foundation Properties > Add New Foundation does (01_properties).</summary>
    public void AddFoundationProperty(IReadOnlyDictionary<string, string> row)
    {
        Unlocked();
        if (FoundationRefusal(row) is { } why) throw Refused(why);
        var name = row["Name"].Trim();
        var holder = root.Field("BridgeMisc") is { } misc && Is(misc, "S_BridgeMiscParameters", 4) ? misc.Field("FoundationProperties") : null;
        if (holder?.Items is not { } list)
            throw Refused($"foundation property {name} in a model with no foundation property yet; a SAP2000 26.3 save of the first property defined in a model with none is needed (part 1 02a's .sdb was not kept)");
        if (name.Length == 0) throw new ArgumentException("A foundation property has a name.");
        if (list.Any(p => p.Field("Name")?.Text.Equals(name, StringComparison.OrdinalIgnoreCase) == true)) throw new InvalidDataException($"The model already has a foundation property {name}.");
        // The material's GUID is in two places; the record also keeps a 1 before it, which is 4000Psi's place in part 3's
        // material list as well: a model where it is another place is refused rather than guessed.
        var materials = List("Materials");
        var material = SapFoundations.Default(row["Type"])["Material"];
        var at = materials.FindIndex(m => m.Field("Name")?.Text.Equals(material, StringComparison.OrdinalIgnoreCase) == true);
        if (at != 1) throw Refused($"foundation property {name} in a model whose {material} is {(at < 0 ? "missing" : $"material {at + 1}")}; in the saves it is the second material, and the record keeps a 1 no save explains");
        var matGuid = materials[at].Field("Guid")?.Text ?? "";
        if (!Guid.TryParse(matGuid, out _)) throw Refused($"foundation property {name}: material {material} has no GUID (a file of SAP2000 24 or older)");
        var iso = row["Type"] == "Isolated Footing";
        var p = Model.Layouts.ReadRecord(Convert.FromHexString(iso ? IsolatedFootingRecord01 : CombinedFootingRecord01), Model.Version);
        if (!Is(p, "S_BridgeFoundationSpring", 2) || p.Field("Entity") is not { } entity || entity.Field("Xml") is not { Items: { } bytes } xmlList) throw NoTemplate("a foundation property");
        var guid = Guid.NewGuid().ToString("D");
        SetText(p.Field("Name")!, name);
        SetText(entity.Field("Name")!, name);
        SetText(entity.Field("Guid")!, guid);
        SetText(entity.Field("References")!.Items![0].Field("Guid")!, matGuid);
        var xml = Encoding.UTF8.GetString(bytes.Select(b => (byte)b.Number).ToArray());
        var t = Num(row["T"]);
        xml = SetTag(xml, "Name", System.Security.SecurityElement.Escape(name));
        xml = SetTag(xml, "MyGUID", guid);
        xml = SetTag(xml, "FootingMaterialGUID", matGuid);
        xml = SetTag(xml, "VerticalOffset", N(t / 2));
        if (iso) xml = SetTag(xml, "FootingLx", N(Num(row["Lx"])));
        xml = SetTag(xml, "FootingLy", N(Num(row["Ly"])));
        xml = SetTag(xml, "FootingTh", N(t));
        // Each layer "Ks,thickness,shear factor"; a Ks equal to the record's keeps SAP2000's own text (18000.000000000004).
        var seed = (Tag(xml, "Layers") ?? "").Split('|');
        var layers = Layers(row.GetValueOrDefault("Layers") ?? SapFoundations.Default(row["Type"])["Layers"]);
        xml = SetTag(xml, "Layers", string.Join("|", layers.Select((l, i) =>
        {
            var had = i < seed.Length ? seed[i].Split(',') : [];
            var ks = had.Length == 3 && Same(Num(had[0]), l[1]) ? had[0] : N(l[1]);
            return $"{ks},{N(l[0])},{N(l[2])}";
        })));
        xmlList.Items = Encoding.UTF8.GetBytes(xml).Select(b => new Value { Kind = Kind.Byte, Number = b }).ToList();
        Count(xmlList);
        list.Add(p);
        Count(holder);
    }

    /// <summary>Deletes a foundation property, as Define > Foundation Properties > Delete Property does (00_base3 is
    /// 01_properties with ISO3x2 and STRIP3 deleted).</summary>
    public void DeleteFoundationProperty(string name)
    {
        Unlocked();
        var holder = root.Field("BridgeMisc")?.Field("FoundationProperties");
        var list = holder?.Items ?? throw new InvalidDataException($"The model has no foundation property {name}.");
        var p = list.FirstOrDefault(x => x.Field("Name")?.Text == name) ?? throw new InvalidDataException($"The model has no foundation property {name}.");
        if (root.Field("FoundationAssemblies")?.Items is { Count: > 0 })
            throw Refused($"deleting foundation property {name} in a model with foundations drawn; a SAP2000 26.3 save of a property deleted beside drawn foundations is needed");
        if (list.Count == 1) throw Refused($"deleting foundation property {name}, the model's last; a SAP2000 26.3 save of the list emptied is needed");
        list.Remove(p);
        Count(holder!);
    }

    static string? Tag(string xml, string tag) => Regex.Match(xml, $"<{tag}>([^<]*)</{tag}>") is { Success: true } m ? m.Groups[1].Value : null;

    static string SetTag(string xml, string tag, string value)
    {
        var m = Regex.Match(xml, $"<{tag}>[^<]*</{tag}>");
        if (!m.Success) throw NoTemplate($"the foundation property's {tag}");
        return xml[..m.Index] + $"<{tag}>{value}</{tag}>" + xml[(m.Index + m.Length)..];
    }

    static double Num(string? v) => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : double.NaN;

    static bool Same(double a, double b) => a == b || Math.Abs(a - b) <= 1e-9 * Math.Max(1, Math.Max(Math.Abs(a), Math.Abs(b)));

    /// <summary>The Engine's layers text, "thickness,Ks,shear factor" per layer with ";" between.</summary>
    static List<double[]> Layers(string text) => text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(l => l.Split(',').Select(Num).ToArray()).ToList();
}
