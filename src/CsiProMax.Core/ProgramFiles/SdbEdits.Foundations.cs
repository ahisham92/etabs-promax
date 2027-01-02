using System.Buffers.Binary;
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
/// out. A property a drawn foundation has is refused by that foundation's name; beside other
/// drawn foundations the later properties' places move down (not proven by a save).</item>
/// </list>
/// </summary>
public sealed partial class SdbEdits
{
    /// <summary>ISO3x2 of sap2000-objects part 3 01_properties (SAP2000 26.3, 2026-12-04) byte for byte.</summary>
    const string IsolatedFootingRecord01 = "0118535F427269646765466F756E646174696F6E537072696E6702000000010649534F337832030000000000000001060000000200000002000000020000000200000002000000020000000106000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000F03F000000000000F03F012445787465726E616C456E746974794D616E616765722E63456E7469747957726170706572010000000649534F3378322434663930633865322D373762652D346632622D393636322D30316639613366313062633102000000010000002438313364323032302D663236612D346436312D616664342D61333066336232366165663001010000002545787465726E616C456E746974794D616E616765722E635265666572656E6365644974656D01000000010000000F7E4E6F7468696E67537472696E677E2434613837653439312D653861382D343738362D616165662D323562366230666339346566000019435369466F756E646174696F6E73207631204275696C6420300131010000000001ED0800003F786D6C2076657273696F6E3D22312E30223F3E0D0A093C43427269646765466F756E646174696F6E50726F70657274793E0D0A09093C4D79426173653E0D0A090909093C43466F756E646174696F6E50726F70657274793E0D0A09090909093C4D79426173653E0D0A090909090909093C4353757065724F626A65637450726F70657274793E0D0A09090909090909093C4D79426173653E0D0A090909090909090909093C43456E7469747950726F70657274793E0D0A09090909090909090909093C4D79426173653E0D0A090909090909090909090909093C43456E74697479426173653E0D0A09090909090909090909090909093C4E616D653E49534F3378323C2F4E616D653E0D0A09090909090909090909090909093C4D79475549443E34663930633865322D373762652D346632622D393636322D3031663961336631306263313C2F4D79475549443E0D0A09090909090909090909090909093C456E74697479547970653E466F756E646174696F6E50726F70657274793C2F456E74697479547970653E0D0A09090909090909090909090909093C56657273696F6E3E313C2F56657273696F6E3E0D0A090909090909090909090909093C2F43456E74697479426173653E0D0A09090909090909090909093C2F4D79426173653E0D0A09090909090909090909093C4D7953656C663E0D0A09090909090909090909093C2F4D7953656C663E0D0A090909090909090909093C2F43456E7469747950726F70657274793E0D0A09090909090909093C2F4D79426173653E0D0A09090909090909093C4D7953656C663E0D0A09090909090909093C2F4D7953656C663E0D0A090909090909093C2F4353757065724F626A65637450726F70657274793E0D0A09090909093C2F4D79426173653E0D0A09090909093C4D7953656C663E0D0A0909090909093C4E756D626572436F6E6E656374696F6E733E313C2F4E756D626572436F6E6E656374696F6E733E0D0A0909090909093C436F6E6E656374696F6E547970653E307C313C2F436F6E6E656374696F6E547970653E0D0A0909090909093C566572746963616C4F66667365743E302E333C2F566572746963616C4F66667365743E0D0A09090909093C2F4D7953656C663E0D0A0909090909093C54656D706C6174653E313C2F54656D706C6174653E0D0A090909093C2F43466F756E646174696F6E50726F70657274793E0D0A09093C2F4D79426173653E0D0A09093C4D7953656C663E0D0A0909093C54656D706C61746550726F70657274793E0D0A090909093C427269646765466F756E646174696F6E50726F70657274793E0D0A09090909093C436C61737356657273696F6E3E313C2F436C61737356657273696F6E3E0D0A09090909093C54656D706C617465547970653E49736F6C61746564466F6F74696E673C2F54656D706C617465547970653E0D0A09090909093C466F6F74696E674D6174657269616C475549443E34613837653439312D653861382D343738362D616165662D3235623662306663393465663C2F466F6F74696E674D6174657269616C475549443E0D0A09090909093C466F6F74696E674C65667443616E74696C657665723E303C2F466F6F74696E674C65667443616E74696C657665723E0D0A09090909093C466F6F74696E67526967687443616E74696C657665723E303C2F466F6F74696E67526967687443616E74696C657665723E0D0A09090909093C466F6F74696E674C783E333C2F466F6F74696E674C783E0D0A09090909093C466F6F74696E674C793E323C2F466F6F74696E674C793E0D0A09090909093C466F6F74696E6754683E302E363C2F466F6F74696E6754683E0D0A09090909093C4D6178696D756D4D65736853697A653E313C2F4D6178696D756D4D65736853697A653E0D0A09090909093C50696C654469616D657465723E303C2F50696C654469616D657465723E0D0A09090909093C50696C654C656E6774683E303C2F50696C654C656E6774683E0D0A09090909093C4E50696C6573583E303C2F4E50696C6573583E0D0A09090909093C4E50696C6573593E303C2F4E50696C6573593E0D0A09090909093C50696C6553706163696E67583E303C2F50696C6553706163696E67583E0D0A09090909093C50696C6553706163696E67593E303C2F50696C6553706163696E67593E0D0A09090909093C50696C654C656E67746841626F7665536F696C3E303C2F50696C654C656E67746841626F7665536F696C3E0D0A09090909093C50696C65426174746572416E676C65583E303C2F50696C65426174746572416E676C65583E0D0A09090909093C50696C65426174746572416E676C65593E303C2F50696C65426174746572416E676C65593E0D0A09090909093C50696C65426173654469616D657465723E303C2F50696C65426173654469616D657465723E0D0A09090909093C50696C65426173654C656E6774683E303C2F50696C65426173654C656E6774683E0D0A09090909093C50696C6557616C6C546869636B6E6573733E303C2F50696C6557616C6C546869636B6E6573733E0D0A09090909093C53686166744973486F6C6C6F773E46616C73653C2F53686166744973486F6C6C6F773E0D0A09090909093C4F76657268616E67583E303C2F4F76657268616E67583E0D0A09090909093C4F76657268616E67593E303C2F4F76657268616E67593E0D0A09090909093C537072696E673E2D317C2D317C2D317C2D317C307C303C2F537072696E673E0D0A09090909093C536F696C436F7665723E313C2F536F696C436F7665723E0D0A09090909093C417665726167654B733E32373030303C2F417665726167654B733E0D0A09090909093C4E4B5A6F6E65733E323C2F4E4B5A6F6E65733E0D0A09090909093C5573654173446566756C743E46616C73653C2F5573654173446566756C743E0D0A09090909093C4C61796572733E32353030302C322C302E317C33363030302C322C302E313C2F4C61796572733E0D0A090909093C2F427269646765466F756E646174696F6E50726F70657274793E0D0A0909093C2F54656D706C61746550726F70657274793E0D0A09093C2F4D7953656C663E0D0A093C2F43427269646765466F756E646174696F6E50726F70657274793E0D0A";

    /// <summary>CPM-FOOT of P7 (SAP2000 26.3, pc-captures/sap-forms 2026-12-14), the first property of P01 (Tonf, m), byte for byte.</summary>
    const string FirstIsolatedFootingP7 = "0118535F427269646765466F756E646174696F6E537072696E6702000000010843504D2D464F4F54030000000000000001060000000200000002000000020000000200000002000000020000000106000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000F03F000000000000F03F012445787465726E616C456E746974794D616E616765722E63456E7469747957726170706572010000000843504D2D464F4F542434666461633038662D356464322D343665642D613332612D32326664323861643032353202000000010000002438313364323032302D663236612D346436312D616664342D61333066336232366165663001010000002545787465726E616C456E746974794D616E616765722E635265666572656E6365644974656D01000000010000000F7E4E6F7468696E67537472696E677E2435386165303938352D363266322D343862642D383761332D626461656239303865663834000019435369466F756E646174696F6E73207631204275696C6420300131010000000001000900003F786D6C2076657273696F6E3D22312E30223F3E0D0A093C43427269646765466F756E646174696F6E50726F70657274793E0D0A09093C4D79426173653E0D0A090909093C43466F756E646174696F6E50726F70657274793E0D0A09090909093C4D79426173653E0D0A090909090909093C4353757065724F626A65637450726F70657274793E0D0A09090909090909093C4D79426173653E0D0A090909090909090909093C43456E7469747950726F70657274793E0D0A09090909090909090909093C4D79426173653E0D0A090909090909090909090909093C43456E74697479426173653E0D0A09090909090909090909090909093C4E616D653E43504D2D464F4F543C2F4E616D653E0D0A09090909090909090909090909093C4D79475549443E34666461633038662D356464322D343665642D613332612D3232666432386164303235323C2F4D79475549443E0D0A09090909090909090909090909093C456E74697479547970653E466F756E646174696F6E50726F70657274793C2F456E74697479547970653E0D0A09090909090909090909090909093C56657273696F6E3E313C2F56657273696F6E3E0D0A090909090909090909090909093C2F43456E74697479426173653E0D0A09090909090909090909093C2F4D79426173653E0D0A09090909090909090909093C4D7953656C663E0D0A09090909090909090909093C2F4D7953656C663E0D0A090909090909090909093C2F43456E7469747950726F70657274793E0D0A09090909090909093C2F4D79426173653E0D0A09090909090909093C4D7953656C663E0D0A09090909090909093C2F4D7953656C663E0D0A090909090909093C2F4353757065724F626A65637450726F70657274793E0D0A09090909093C2F4D79426173653E0D0A09090909093C4D7953656C663E0D0A0909090909093C4E756D626572436F6E6E656374696F6E733E313C2F4E756D626572436F6E6E656374696F6E733E0D0A0909090909093C436F6E6E656374696F6E547970653E307C313C2F436F6E6E656374696F6E547970653E0D0A0909090909093C566572746963616C4F66667365743E302E333C2F566572746963616C4F66667365743E0D0A09090909093C2F4D7953656C663E0D0A0909090909093C54656D706C6174653E313C2F54656D706C6174653E0D0A090909093C2F43466F756E646174696F6E50726F70657274793E0D0A09093C2F4D79426173653E0D0A09093C4D7953656C663E0D0A0909093C54656D706C61746550726F70657274793E0D0A090909093C427269646765466F756E646174696F6E50726F70657274793E0D0A09090909093C436C61737356657273696F6E3E313C2F436C61737356657273696F6E3E0D0A09090909093C54656D706C617465547970653E49736F6C61746564466F6F74696E673C2F54656D706C617465547970653E0D0A09090909093C466F6F74696E674D6174657269616C475549443E35386165303938352D363266322D343862642D383761332D6264616562393038656638343C2F466F6F74696E674D6174657269616C475549443E0D0A09090909093C466F6F74696E674C65667443616E74696C657665723E303C2F466F6F74696E674C65667443616E74696C657665723E0D0A09090909093C466F6F74696E67526967687443616E74696C657665723E303C2F466F6F74696E67526967687443616E74696C657665723E0D0A09090909093C466F6F74696E674C783E323C2F466F6F74696E674C783E0D0A09090909093C466F6F74696E674C793E323C2F466F6F74696E674C793E0D0A09090909093C466F6F74696E6754683E302E363C2F466F6F74696E6754683E0D0A09090909093C4D6178696D756D4D65736853697A653E313C2F4D6178696D756D4D65736853697A653E0D0A09090909093C50696C654469616D657465723E303C2F50696C654469616D657465723E0D0A09090909093C50696C654C656E6774683E303C2F50696C654C656E6774683E0D0A09090909093C4E50696C6573583E303C2F4E50696C6573583E0D0A09090909093C4E50696C6573593E303C2F4E50696C6573593E0D0A09090909093C50696C6553706163696E67583E303C2F50696C6553706163696E67583E0D0A09090909093C50696C6553706163696E67593E303C2F50696C6553706163696E67593E0D0A09090909093C50696C654C656E67746841626F7665536F696C3E303C2F50696C654C656E67746841626F7665536F696C3E0D0A09090909093C50696C65426174746572416E676C65583E303C2F50696C65426174746572416E676C65583E0D0A09090909093C50696C65426174746572416E676C65593E303C2F50696C65426174746572416E676C65593E0D0A09090909093C50696C65426173654469616D657465723E303C2F50696C65426173654469616D657465723E0D0A09090909093C50696C65426173654C656E6774683E303C2F50696C65426173654C656E6774683E0D0A09090909093C50696C6557616C6C546869636B6E6573733E303C2F50696C6557616C6C546869636B6E6573733E0D0A09090909093C53686166744973486F6C6C6F773E46616C73653C2F53686166744973486F6C6C6F773E0D0A09090909093C4F76657268616E67583E303C2F4F76657268616E67583E0D0A09090909093C4F76657268616E67593E303C2F4F76657268616E67593E0D0A09090909093C537072696E673E2D317C2D317C2D317C2D317C307C303C2F537072696E673E0D0A09090909093C536F696C436F7665723E313C2F536F696C436F7665723E0D0A09090909093C417665726167654B733E323735332E31393C2F417665726167654B733E0D0A09090909093C4E4B5A6F6E65733E323C2F4E4B5A6F6E65733E0D0A09090909093C5573654173446566756C743E46616C73653C2F5573654173446566756C743E0D0A09090909093C4C61796572733E313833352E343630303030303030303030332C322C302E317C333637302E39322C322C302E313C2F4C61796572733E0D0A090909093C2F427269646765466F756E646174696F6E50726F70657274793E0D0A0909093C2F54656D706C61746550726F70657274793E0D0A09093C2F4D7953656C663E0D0A093C2F43427269646765466F756E646174696F6E50726F70657274793E0D0A";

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
        var (length, stiff) = FoundationUnits(root);
        string Si(string? v, double by) => double.IsNaN(Num(v)) ? v ?? "" : N(double.Parse((Num(v) / by).ToString("G12", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture));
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
            if (type == "Isolated Footing") row["Lx"] = Si(Tag(xml, "FootingLx"), length);
            row["Ly"] = Si(Tag(xml, "FootingLy"), length);
            if (type == "Combined Footing") { row["L1"] = Si(Tag(xml, "FootingLeftCantilever"), length); row["L2"] = Si(Tag(xml, "FootingRightCantilever"), length); }
            row["T"] = Si(Tag(xml, "FootingTh"), length);
            row["MeshSize"] = Si(Tag(xml, "MaximumMeshSize"), length);
            row["SoilCover"] = Si(Tag(xml, "SoilCover"), length);
            // SAP2000 keeps "Ks,thickness,shear factor"; the Engine's row "thickness,Ks,shear factor".
            row["Layers"] = string.Join(";", (Tag(xml, "Layers") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Split(',')).Select(v => v.Length == 3 ? $"{Si(v[1], length)},{Si(v[0], stiff)},{v[2]}" : string.Join(",", v)));
            rows.Add(row);
        }
        return rows;
    }

    /// <summary>A metre and a kN/m3 in the file's units. SAP2000 keeps a foundation property in the model's units and the Engine in m and kN, so up to 0.5.1 the Ks of
    /// a model in Tonf read 9.8 times too small (found 2027-01-01). P7: 18000 kN/m3 is 1835.46 in Tonf and m, so a kN is 0.10197 Tonf to SAP2000.</summary>
    static (double Length, double Stiffness) FoundationUnits(Value root)
    {
        var words = (SdbModel.Units.GetValueOrDefault(root.Field("StartUp")?.Items?[0].Number ?? 0) ?? "KN, m, C").Split(',');
        var metre = words[1].Trim() switch { "in" => 1 / 0.0254, "ft" => 1 / 0.3048, "mm" => 1000, "cm" => 100, _ => 1.0 };
        var kn = words[0].Trim().ToUpperInvariant() switch { "LB" => 1 / 0.0044482216152605, "KIP" => 1 / 4.4482216152605, "N" => 1000, "KGF" => 101.97, "TONF" => 0.10197, _ => 1 };
        return (metre, kn / (metre * metre * metre));
    }

    /// <summary>Why a foundation property row cannot be written as SAP2000 26.3 saves it, or null when it can: only the
    /// fields the part 3 saves changed may differ from the form's defaults.</summary>
    public static string? FoundationRefusal(IReadOnlyDictionary<string, string> row, string? secondMaterial = null)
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
        // The material: any of the model's (P22a, 2026-12-17: CPM-FOOT3 on CPM-C30, P01's seventh material, differs from
        // P7's CPM-FOOT on 35/45, the second, by the material's GUID alone); AddFoundationProperty checks it is there.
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
        var second = List("Materials") is { Count: > 1 } mats ? mats[1].Field("Name")?.Text : null;
        if (FoundationRefusal(row, second) is { } why) throw Refused(why);
        var name = row["Name"].Trim();
        var holder = root.Field("BridgeMisc") is { } misc && Is(misc, "S_BridgeMiscParameters", 4) ? misc.Field("FoundationProperties") : null;
        // The first property of a model with none (P7, pc-captures/sap-forms 2026-12-14: CPM-FOOT, Isolated Footing Lx 2,
        // Ly 2, T 0.6, the first of P01, units Tonf, m): the list made and P7's own record as the copy, its Ks in Tonf/m³.
        var first = holder is not null && holder.Items is null;
        if (first)
        {
            if (row["Type"] != "Isolated Footing") throw Refused($"foundation property {name}: the first property of a model is in the saves only as an Isolated Footing (P7)");
            holder!.Items = []; holder.Columns = 0; holder.Rows = 1;
        }
        if (holder?.Items is not { } list)
            throw Refused($"foundation property {name} in a model with no foundation property list");
        if (name.Length == 0) throw new ArgumentException("A foundation property has a name.");
        if (list.Any(p => p.Field("Name")?.Text.Equals(name, StringComparison.OrdinalIgnoreCase) == true)) throw new InvalidDataException($"The model already has a foundation property {name}.");
        // The material's GUID is in two places (the entity's reference and the XML's FootingMaterialGUID).
        var materials = List("Materials");
        var material = row.GetValueOrDefault("Material") is { Length: > 0 } given ? given : SapFoundations.Default(row["Type"])["Material"];
        var at = materials.FindIndex(m => m.Field("Name")?.Text.Equals(material, StringComparison.OrdinalIgnoreCase) == true);
        // The reference's leading 1 is not the material's place: P22a's footing on the seventh material keeps it 1 too.
        if (at < 0) throw new InvalidDataException($"The model has no material {material} for foundation property {name}.");
        var matGuid = materials[at].Field("Guid")?.Text ?? "";
        if (!Guid.TryParse(matGuid, out _))
        {
            // A material of a model begun in an older SAP2000 has no id of its own yet: given one, as SAP2000 gives each new material.
            matGuid = Guid.NewGuid().ToString("D");
            SetText(materials[at].Field("Guid") ?? throw NoTemplate("a material's id"), matGuid);
        }
        var iso = row["Type"] == "Isolated Footing";
        var p = Model.Layouts.ReadRecord(Convert.FromHexString(first ? FirstIsolatedFootingP7 : iso ? IsolatedFootingRecord01 : CombinedFootingRecord01), ProvenVersion);
        if (!Is(p, "S_BridgeFoundationSpring", 2) || p.Field("Entity") is not { } entity || entity.Field("Xml") is not { Items: { } bytes } xmlList) throw NoTemplate("a foundation property");
        var guid = Guid.NewGuid().ToString("D");
        SetText(p.Field("Name")!, name);
        SetText(entity.Field("Name")!, name);
        SetText(entity.Field("Guid")!, guid);
        SetText(entity.Field("References")!.Items![0].Field("Guid")!, matGuid);
        var xml = Encoding.UTF8.GetString(bytes.Select(b => (byte)b.Number).ToArray());
        var (length, stiff) = FoundationUnits(root);
        if (length != 1 || stiff != 1 && !first) NotProven($"foundation property {name} in {SdbModel.Units.GetValueOrDefault(UnitsNow)}");
        var t = Num(row["T"]) * length;
        // The values the form's defaults stand for, in the model's units, and the average of them (27000 kN/m3; it stayed so when a Ks was changed).
        xml = SetTag(xml, "AverageKs", N(27000 * stiff));
        foreach (var tag in new[] { "MaximumMeshSize", "SoilCover" }) xml = SetTag(xml, tag, N(length));
        if (!iso) foreach (var tag in new[] { "FootingLeftCantilever", "FootingRightCantilever", "FootingLx" }) xml = SetTag(xml, tag, N(Num(Tag(xml, tag)) * length));
        xml = SetTag(xml, "Name", System.Security.SecurityElement.Escape(name));
        xml = SetTag(xml, "MyGUID", guid);
        xml = SetTag(xml, "FootingMaterialGUID", matGuid);
        xml = SetTag(xml, "VerticalOffset", N(t / 2));
        if (iso) xml = SetTag(xml, "FootingLx", N(Num(row["Lx"]) * length));
        xml = SetTag(xml, "FootingLy", N(Num(row["Ly"]) * length));
        xml = SetTag(xml, "FootingTh", N(t));
        // Each layer "Ks,thickness,shear factor"; a Ks equal to the record's keeps SAP2000's own text (18000.000000000004).
        var seed = (Tag(xml, "Layers") ?? "").Split('|');
        var layers = Layers(row.GetValueOrDefault("Layers") ?? SapFoundations.Default(row["Type"])["Layers"]);
        xml = SetTag(xml, "Layers", string.Join("|", layers.Select((l, i) =>
        {
            var had = i < seed.Length ? seed[i].Split(',') : [];
            var ks = had.Length == 3 && Same(Num(had[0]), l[1] * stiff) ? had[0] : N(l[1] * stiff);
            return $"{ks},{N(l[0] * length)},{N(l[2])}";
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
        // A foundation drawn names its property by place from 1 (sap2000-objects part 3 02-04: 3 ISO3x2, 1 Isolated Footing,
        // 4 STRIP3), so the places after this one move down, as SAP2000 does with every other list a delete shortens.
        var place = list.IndexOf(p) + 1;
        var drawn = root.Field("FoundationAssemblies")?.Items ?? [];
        if (drawn.FirstOrDefault(a => a.Field("Property")!.Number == place) is { } user)
            throw Refused($"deleting foundation property {name}, which the drawn foundation {user.Field("Name")!.Text} has; delete that foundation first");
        foreach (var a in drawn) if (a.Field("Property")!.Number > place) a.Field("Property")!.Number--;
        // The same delete in SAP2000 26.3 with foundations drawn gave this record (NPQ12 F4, 2026-12-31).
        list.Remove(p);
        // The last one gone: SAP2000 writes no list at all, as in a model that never had one (S12b, SAP2000 26.3, Ahmed's PC
        // 2026-12-22: P22a with CPM-FOOT3, its only footing, deleted; nothing else in the file differs).
        if (list.Count == 0) { holder!.Items = null; holder.Rows = 0; holder.Columns = 0; }
        else Count(holder!);
    }

    /// <summary>After an object goes from its place (1 joint, 2 frame, 3 area, 7 link): a foundation drawn lists the objects it
    /// made by kind and place, and the joints it was drawn at (sap2000-objects part 3 02-04), so the places after it move
    /// down. An object of the foundation itself keeps its entry with place 0, and so does a foundation whose every object is deleted (NPQ12 F3,
    /// 2026-12-31).</summary>
    void FoundationsAfter(int kind, long place)
    {
        if (root.Field("FoundationAssemblies") is not { Items: { Count: > 0 } drawn }) return;
        for (var k = drawn.Count - 1; k >= 0; k--)
        {
            var a = drawn[k];
            var (kinds, places, joints) = (a.Field("Kinds")!, a.Field("Places")!, a.Field("Joints")!);
            for (var i = (kinds.Items?.Count ?? 0) - 1; i >= 0; i--)
            {
                if (kinds.Items![i].Number != kind) continue;
                if (places.Items![i].Number > place) places.Items[i].Number--;
                else if (places.Items[i].Number == place)
                {
                    places.Items[i].Number = 0; // SAP2000 leaves its entry, with no place (NPQ8 F1-found-3, 2026-12-31)
                }
            }
            if (kind == JointObject && joints.Items is { } at)
            {
                at.RemoveAll(j => j.Number == place);
                foreach (var j in at) if (j.Number > place) j.Number--;
                a.Field("NumJoints")!.Number = at.Count;
                Count(joints);
            }
            a.Field("NumObjects")!.Number = kinds.Items?.Count ?? 0;
            Count(kinds);
            Count(places);
        }
    }

    /// <summary>The foundations drawn, as the Engine's own rows (SapFoundationAssemblies): SAP2000's text file has none.</summary>
    public static List<Dictionary<string, string>> FoundationAssemblies(Value root)
    {
        var rows = new List<Dictionary<string, string>>();
        var properties = FoundationRows(root) ?? [];
        var names = root.Field("BridgeMisc")?.Field("FoundationProperties")?.Items ?? [];
        foreach (var a in root.Field("FoundationAssemblies")?.Items ?? [])
        {
            string Name(string list, long place) => root.Field(list)?.Items is { } all && place >= 1 && place <= all.Count ? all[(int)place - 1].Field("Name")?.Text ?? "" : "";
            var place = a.Field("Property")!.Number;
            var property = place >= 1 && place <= names.Count ? names[(int)place - 1].Field("Name")!.Text : "";
            var (kinds, places) = (a.Field("Kinds")!.Items ?? [], a.Field("Places")!.Items ?? []);
            var row = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Name"] = a.Field("Name")!.Text, ["Property"] = property, ["Type"] = properties.Find(p => p["Name"] == property)?["Type"] ?? "",
                ["Rotation"] = a.Field("Angle")!.Double.ToString("R", CultureInfo.InvariantCulture),
                ["Points"] = string.Join('\t', (a.Field("Joints")!.Items ?? []).Select(j => Name("Points", j.Number))),
            };
            foreach (var (number, field, list) in SapFoundationAssemblies.Kinds)
                row[field] = string.Join('\t', kinds.Select((k, i) => (k.Number, i)).Where(k => k.Number == number).Select(k => Name(list, places[k.i].Number)));
            rows.Add(row);
        }
        return rows;
    }

    /// <summary>FNASM1 of sap2000-objects part 3 02 (SAP2000 26.3, 2026-12-04) byte for byte.</summary>
    const string FoundationAssembly01 = "0116535F464F554E444154494F4E415353454D424C49455301000000010006464E41534D3101000000010100000005000000000000000000000000030000002E000000012E00000001000000010000000100000001000000010000000100000001000000010000000100000001000000010000000100000001000000010000000100000001000000010000000100000001000000010000000100000001000000010000000100000001000000020000000200000002000000020000000300000003000000030000000300000003000000030000000300000003000000030000000300000003000000030000000300000003000000030000000300000007000000012E0000001100000012000000130000001400000015000000160000001700000018000000190000001A0000001B0000001C0000001D0000001E0000001F000000200000002100000022000000230000002400000025000000260000002700000028000000290000000B0000000C0000000D0000000E000000030000000400000005000000060000000700000008000000090000000A0000000B0000000C0000000D0000000E0000000F00000010000000110000001200000005000000";

    Value? Assembly(string name) => root.Field("FoundationAssemblies")?.Items?.Find(a => a.Field("Name")!.Text == name);

    public void RenameFoundation(string name, string to)
    {
        Unlocked();
        SetText((Assembly(name) ?? throw new InvalidDataException($"The model has no foundation assembly {name}.")).Field("Name")!, to);
    }

    /// <summary>Define > Foundation Assemblies > Unlink: the record goes, its objects stay and its links are any other link
    /// (their last bytes 0, as links 1 to 4 of sap2000-objects part 3). One already gone with its objects is left alone.</summary>
    public void UnlinkFoundation(string name)
    {
        Unlocked();
        if (root.Field("FoundationAssemblies") is not { Items: { } drawn } field || Assembly(name) is not { } a) return;
        var place = drawn.IndexOf(a) + 1;
        drawn.RemoveAt(place - 1);
        foreach (var tail in FoundationLinks())
            if (BitConverter.ToInt32(tail, FoundationOfLink) is var of && of == place) tail.AsSpan(FoundationOfLink - 4).Clear();
            else if (of > place) BinaryPrimitives.WriteInt32LittleEndian(tail.AsSpan(FoundationOfLink), of - 1);
        if (drawn.Count == 0) { field.Items = null; field.Rows = field.Columns = 0; }
        else Count(field);
    }

    IEnumerable<byte[]> FoundationLinks() => (root.Field("Links")?.Items ?? []).Select(l => l.Items![^1]).Where(t => t is { Kind: Kind.Raw, Bytes.Length: 53 } && BitConverter.ToInt32(t.Bytes, FoundationOfLink - 4) == 2).Select(t => t.Bytes);

    /// <summary>A foundation drawn, once its objects are in the file: the record SAP2000 26.3 writes for it (FNASM1 to FNASM3 of
    /// sap2000-objects part 3 02 to 04: a 1 for a strip, the property and every object by place, and its links say whose they are).</summary>
    public void AddFoundationAssembly(IReadOnlyDictionary<string, string> row)
    {
        Unlocked();
        var name = row["Name"];
        var field = root.Field("FoundationAssemblies") ?? throw new InvalidDataException("This version of SAP2000 keeps no foundation assemblies");
        if (Assembly(name) is not null) throw new InvalidDataException($"The model already has a foundation assembly {name}.");
        long Place(string list, string thing)
        {
            var at = root.Field(list)?.Items?.FindIndex(x => x.Field("Name")?.Text == thing) ?? -1;
            return at >= 0 ? at + 1 : throw new InvalidDataException($"foundation {name}: {thing} is not in the file");
        }
        var property = root.Field("BridgeMisc")?.Field("FoundationProperties")?.Items?.FindIndex(p => p.Field("Name")?.Text == row["Property"]) ?? -1;
        if (property < 0) throw new InvalidDataException($"foundation {name}: there is no foundation property {row["Property"]}");
        static Value Int(long n) => new() { Kind = Kind.Int32, Number = n };
        var points = SapFoundationAssemblies.Names(row, "Points").Select(p => Place("Points", p)).ToList();
        var objects = SapFoundationAssemblies.Kinds.SelectMany(k => SapFoundationAssemblies.Names(row, k.Field).Select(o => (k.Number, At: Place(k.List, o)))).ToList();
        var a = Model.Layouts.ReadRecord(Convert.FromHexString(FoundationAssembly01), ProvenVersion);
        SetText(a.Field("Name")!, name);
        a.Field("NumJoints")!.Number = points.Count;
        void Fill(string list, IEnumerable<long> values) { var f = a.Field(list)!; f.Items = values.Select(Int).ToList(); Count(f); }
        Fill("Joints", points);
        a.Field("Intermediate")!.Number = row.GetValueOrDefault("Type") == "Combined Footing" ? 1 : 0;
        SetDouble(a.Field("Angle")!, double.Parse(row.GetValueOrDefault("Rotation") is { Length: > 0 } r ? r : "0", CultureInfo.InvariantCulture));
        a.Field("Property")!.Number = property + 1;
        a.Field("NumObjects")!.Number = objects.Count;
        Fill("Kinds", objects.Select(o => o.Number));
        Fill("Places", objects.Select(o => o.At));
        (field.Items ??= []).Add(a);
        Count(field);
        foreach (var (_, at) in objects.Where(o => o.Number == 7))
            if (root.Field("Links")!.Items![(int)at - 1].Items![^1] is { Kind: Kind.Raw, Bytes.Length: 53 } tail)
            {
                BinaryPrimitives.WriteInt32LittleEndian(tail.Bytes.AsSpan(FoundationOfLink - 4), 2);
                BinaryPrimitives.WriteInt32LittleEndian(tail.Bytes.AsSpan(FoundationOfLink), field.Items.Count);
            }
    }

    /// <summary>Where a link's last 53 bytes keep the place of the foundation that made it.</summary>
    const int FoundationOfLink = 49;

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
