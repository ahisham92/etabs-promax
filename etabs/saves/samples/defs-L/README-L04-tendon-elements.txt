=== L04-tendon-elements (fresh copy of deletes\00-base.EDB, kN_m_C) OpenFile 0, SetPresentUnits(6) 0 ===
material used: A416Gr270
PropTendon.SetProp(CPM-TEN2, A416Gr270, ModelingOption 2 (Model as Elements), Area 0.0001, Color 0 (default), Notes '') = 0
GetProp before save = 0: Mat A416Gr270, ModelingOption 1, Area 0.0001, Color 0, Notes '', GUID 71b32032-6527-4b43-b812-6ab6c0453c71
File.Save 0, ExportFile .e2k 0
GetProp after save = 0: Mat A416Gr270, ModelingOption 1, Area 0.0001, Color 0, Notes '', GUID 71b32032-6527-4b43-b812-6ab6c0453c71
# Tendon Section Properties (get 0, 2 rows)
  Name,Material,StrandArea,Color,GUID,Notes
  CPM-TEN2,A416Gr270,0.0001,Black,71b32032-6527-4b43-b812-6ab6c0453c71,
  Tendon1,A416Gr270,9.870948E-05,Red,66484116-6c26-4646-b848-ea516eb880bf,
NOTE: PropTendon.SetProp with ModelingOption 2 (Model as Elements) returned 0 but GetProp reads back 1, before and after the save. The .e2k TENDONSECTION line has no modeling keyword. ETABS Plus 23.2 has no Tendon Sections item under Define > Section Properties (Frame/Slab/Deck/Wall/Rebar/Link/Hinges/Panel Zone only), so 'Model as Elements' cannot be saved on this PC. This file equals a Model-as-Loads save.
