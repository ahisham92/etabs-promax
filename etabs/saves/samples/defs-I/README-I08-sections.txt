=== I08-sections (fresh copy of 00-base.EDB, kN_m_C, DatabaseTables SetTableForEditingArray + ApplyEditedTables per table) ===
TABLE Section Cut Definitions | Name=CPM-SC | 1 row(s) sent
  Set 0 Apply 0 fatal 0 errors 0 warnings 0 log: Section Cut Definitions Table:  1 of 1 records successfully read / Section Cut Definitions Table:  1 of 1 records successfully read
TABLE Tendon Section Properties | Name=CPM-TEN | 1 row(s) sent
  Set 0 Apply 0 fatal 0 errors 0 warnings 0 log: Tendon Section Properties Table:  2 of 2 records successfully read / Tendon Section Properties Table:  2 of 2 records successfully read
File.Save 0, ExportFile .e2k 0
-- read back from ETABS after save --
# Section Cut Definitions
  Name,DefinedBy,Group,ResultType,ResultLoc,LocX,LocY,LocZ,RotAboutZ,RotAboutY,RotAboutX,AxisAngle,ElementSide,NumQuads,QuadNum,PointNum,QuadX,QuadY,QuadZ,GUID
  CPM-SC,Group,All,Analysis,Default,,,,0,0,0,,,,,,,,,666a11ef-21c6-4871-8876-3fd5fbaa3cb1
# Tendon Section Properties
  Name,Material,StrandArea,Color,GUID,Notes
  CPM-TEN,A416Gr270,0.0001,Gray8Dark,9ecfcfc9-5097-46c6-b114-89c77eb86219,
