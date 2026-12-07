=== L11-slab-layered-angle (fresh copy of deletes\00-base.EDB, kN_m_C) ===
OpenFile 0; SetPresentUnits(6) 0
ADD Slab Property Definitions: CPM-LAY1,Layered,Slab,4000Psi,,0.202,,,,,,Auto,1,,1,1,1,1,1,1,1,1,1,1,Cyan,,
ADD Slab Property Definitions - Layers: CPM-LAY1,Layer1,0,0.2,Shell,2,4000Psi,0,Directional,Nonlinear,Nonlinear,Nonlinear
ADD Slab Property Definitions - Layers: CPM-LAY1,Layer2,0.05,0.002,Membrane,1,A615Gr60,90,Directional,Nonlinear,Inactive,Inactive
SET Slab Property Definitions: 4 rows, Set 0
SET Slab Property Definitions - Layers: 2 rows, Set 0
resent unchanged: 
Apply 0 fatal 0 errors 0 warnings 0 log: Slab Property Definitions Table:  4 of 4 records successfully read / Slab Property Definitions - Layers Table:  2 of 2 records successfully read / Slab Property Definitions Table:  4 of 4 records successfully read / Slab Property Definitions - Layers Table:  2 of 2 records successfully read
File.Save 0, ExportFile .e2k 0
-- read back after save --
# Slab Property Definitions (get 0, 4 rows)
  Name,ModelType,PropType,Material,Depth,Thickness,WidthTop,WidthBot,RibSpacing1,RibSpacing2,OneWayLoad,NotSizeType,NotAutoFact,NotUserSize,f11Mod,f22Mod,f12Mod,m11Mod,m22Mod,m12Mod,v13Mod,v23Mod,MMod,WMod,Color,GUID,Notes
  CPM-LAY1,Layered,,,,,,,,,,,,,1,1,1,1,1,1,1,1,1,1,Cyan,1db794da-abb3-44c5-9c84-2119ca4e6e1c,
  Plank1,Membrane,Slab,4000Psi,,0.2,,,,,Yes,Auto,1,,1,1,1,1,1,1,1,1,1,1,Green,edb237e1-2d2e-4950-8f5e-8596ad2f9623,
  Slab1,Shell-Thin,Slab,4000Psi,,0.2,,,,,,Auto,1,,1,1,1,1,1,1,1,1,1,1,Yellow,fdcf5761-d6d2-4a77-ad0c-7b75f09842f2,
  SLAB200,Shell-Thin,Slab,4000Psi,,0.2,,,,,,Auto,1,,1,1,1,1,1,1,1,1,1,1,Red,4a31acc6-1de5-4e1e-8b51-99cc16761560,
# Slab Property Definitions - Layers (get 0, 2 rows)
  Name,LayerName,Distance,Thickness,ModelType,NumIntPts,Material,MatAng,Behavior,S11,S22,S12
  CPM-LAY1,Layer1,0,0.2,Shell,2,4000Psi,0,Directional,Nonlinear,Nonlinear,Nonlinear
  CPM-LAY1,Layer2,0.05,0.002,Membrane,1,A615Gr60,90,Directional,Nonlinear,Inactive,Inactive
# Area Section Property Definitions - Summary (get 0, 6 rows)
  Name,Type,AnalType,Material,TotalThick,DeckMat,DeckDepth
  CPM-LAY1,Slab,Layered,Not Applicable,0.2,,
  Deck1,Deck,Membrane,4000Psi,0.1625,A992Fy50,0.075
  Plank1,Slab,Membrane,4000Psi,0.2,,
  Slab1,Slab,Shell-Thin,4000Psi,0.2,,
  SLAB200,Slab,Shell-Thin,4000Psi,0.2,,
  Wall1,Wall,Shell-Thin,4000Psi,0.25,,
NOTE (PC operator): the spec did not give the layers' Modeling Type or Material Behavior; I used Layer1 ModelType Shell, Layer2 Membrane, Behavior Directional. Slab row sent Thickness 0.202; ETABS reads the slab row back with Material/Thickness empty and the Summary total 0.2 (Layer1 only).
