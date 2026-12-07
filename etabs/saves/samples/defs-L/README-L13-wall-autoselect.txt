=== L13-wall-autoselect (fresh copy of deletes\00-base.EDB, kN_m_C) ===
OpenFile 0; SetPresentUnits(6) 0
ADD Wall Property Definitions - Specified: CPM-W250,Shell-Thin,4000Psi,0.25,No,Auto,1,,1,1,1,1,1,1,1,1,1,1,Magenta,,
ADD Wall Property Definitions - Auto Select List: CPM-WAS,Wall1,Wall1,Cyan,,
ADD Wall Property Definitions - Auto Select List: CPM-WAS,CPM-W250,,,,
SET Wall Property Definitions - Specified: 2 rows, Set 0
SET Wall Property Definitions - Auto Select List: 2 rows, Set 0
resent unchanged: 
Apply 0 fatal 0 errors 0 warnings 0 log: Wall Property Definitions - Specified Table:  2 of 2 records successfully read / Wall Property Definitions - Auto Select List Table:  2 of 2 records successfully read / Wall Property Definitions - Specified Table:  2 of 2 records successfully read / Wall Property Definitions - Auto Select List Table:  2 of 2 records successfully read
File.Save 0, ExportFile .e2k 0
-- read back after save --
# Wall Property Definitions - Specified (get 0, 2 rows)
  Name,ModelType,Material,Thickness,RigidZone,NotSizeType,NotAutoFact,NotUserSize,f11Mod,f22Mod,f12Mod,m11Mod,m22Mod,m12Mod,v13Mod,v23Mod,MMod,WMod,Color,GUID,Notes
  CPM-W250,Shell-Thin,4000Psi,0.25,No,Auto,1,,1,1,1,1,1,1,1,1,1,1,Magenta,aa1eefd2-0381-4096-a6ed-ea37e13dfed7,
  Wall1,Shell-Thin,4000Psi,0.25,No,Auto,1,,1,1,1,1,1,1,1,1,1,1,Blue,e0fa8dc9-6479-4838-a725-f922d2beed6d,
# Wall Property Definitions - Auto Select List (get 0, 2 rows)
  Name,IncludedPrp,StartProp,Color,GUID,Notes
  CPM-WAS,Wall1,Wall1,Gray8Dark,2892430a-ee44-4b06-86f3-13a5c1db9387,
  CPM-WAS,CPM-W250,,,,
# Area Section Property Definitions - Summary (get 0, 7 rows)
  Name,Type,AnalType,Material,TotalThick,DeckMat,DeckDepth
  CPM-W250,Wall,Shell-Thin,4000Psi,0.25,,
  CPM-WAS,Wall - Auto Select,Shell-Thin,4000Psi,0.25,,
  Deck1,Deck,Membrane,4000Psi,0.1625,A992Fy50,0.075
  Plank1,Slab,Membrane,4000Psi,0.2,,
  Slab1,Slab,Shell-Thin,4000Psi,0.2,,
  SLAB200,Slab,Shell-Thin,4000Psi,0.2,,
  Wall1,Wall,Shell-Thin,4000Psi,0.25,,
NOTE: CPM-WAS was sent with Color Cyan; ETABS reads it back as Gray8Dark.
