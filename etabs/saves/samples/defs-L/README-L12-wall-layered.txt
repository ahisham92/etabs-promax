=== L12-wall-layered (fresh copy of deletes\00-base.EDB, kN_m_C) ===
OpenFile 0; SetPresentUnits(6) 0
ADD Wall Property Definitions - Specified: CPM-LAYW,Layered,4000Psi,0.202,No,Auto,1,,1,1,1,1,1,1,1,1,1,1,Cyan,,
ADD Wall Property Definitions - Layers: CPM-LAYW,Layer1,0,0.2,Shell,2,4000Psi,0,Directional,Nonlinear,Nonlinear,Nonlinear
ADD Wall Property Definitions - Layers: CPM-LAYW,Layer2,0.05,0.002,Membrane,1,A615Gr60,0,Directional,Nonlinear,Inactive,Inactive
SET Wall Property Definitions - Specified: 2 rows, Set 0
SET Wall Property Definitions - Layers: 2 rows, Set 0
resent unchanged: 
Apply 0 fatal 0 errors 0 warnings 0 log: Wall Property Definitions - Specified Table:  2 of 2 records successfully read / Wall Property Definitions - Layers Table:  2 of 2 records successfully read / Wall Property Definitions - Specified Table:  2 of 2 records successfully read / Wall Property Definitions - Layers Table:  2 of 2 records successfully read
File.Save 0, ExportFile .e2k 0
-- read back after save --
# Wall Property Definitions - Specified (get 0, 2 rows)
  Name,ModelType,Material,Thickness,RigidZone,NotSizeType,NotAutoFact,NotUserSize,f11Mod,f22Mod,f12Mod,m11Mod,m22Mod,m12Mod,v13Mod,v23Mod,MMod,WMod,Color,GUID,Notes
  CPM-LAYW,Layered,,,No,,,,1,1,1,1,1,1,1,1,1,1,Cyan,e6f7997a-4309-42bf-b5c3-3da9c6a3a6c7,
  Wall1,Shell-Thin,4000Psi,0.25,No,Auto,1,,1,1,1,1,1,1,1,1,1,1,Blue,e0fa8dc9-6479-4838-a725-f922d2beed6d,
# Wall Property Definitions - Layers (get 0, 2 rows)
  Name,LayerName,Distance,Thickness,ModelType,NumIntPts,Material,MatAng,Behavior,S11,S22,S12
  CPM-LAYW,Layer1,0,0.2,Shell,2,4000Psi,0,Directional,Nonlinear,Nonlinear,Nonlinear
  CPM-LAYW,Layer2,0.05,0.002,Membrane,1,A615Gr60,0,Directional,Nonlinear,Inactive,Inactive
# Area Section Property Definitions - Summary (get 0, 6 rows)
  Name,Type,AnalType,Material,TotalThick,DeckMat,DeckDepth
  CPM-LAYW,Wall,Layered,Not Applicable,0.2,,
  Deck1,Deck,Membrane,4000Psi,0.1625,A992Fy50,0.075
  Plank1,Slab,Membrane,4000Psi,0.2,,
  Slab1,Slab,Shell-Thin,4000Psi,0.2,,
  SLAB200,Slab,Shell-Thin,4000Psi,0.2,,
  Wall1,Wall,Shell-Thin,4000Psi,0.25,,
NOTE (PC operator): layer Modeling Type and Behavior chosen as in L10 (Layer1 Shell, Layer2 Membrane, Directional).
