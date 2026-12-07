R26-null-line: fresh copy of R00, OpenFile 0, units kN_m_C; Story.GetElevation(LVL 02-TOC) 0 -> 11.4
  FrameObj.AddByCoord((990,990,11.4),(990,995,11.4), ref name, "None") 0 -> name '1722'; label L1 @ LVL 02-TOC; GetSection -> 'None'; points 4788, 4789
  File.Save R26-null-line.EDB 0; .$et True
R27-null-line-release: fresh copy of R26-null-line.EDB, OpenFile 0, units kN_m_C; null line unique 1722 = L1 @ LVL 02-TOC
  table 'Area Assignments - Slab Line Releases' ret 0, keys [Story,Label,UniqueName,ShearL,MomentL,ShearR,MomentR], names [Story,Label,UniqueName,Shear Left,Moment Left,Shear Right,Moment Right]
  before (0): UniqueName,Shear Left,Moment Left,Shear Right,Moment Right // 
  row sent [UniqueName,Shear Left,Moment Left,Shear Right,Moment Right] = [1722,Yes,Yes,No,No]
  Set 0, Apply 0 (fatal 0, errors 0, warnings 0) log: ********** DATABASE IMPORT DEFINITION DATA ********** | ETABS Version 23.2.0 Interactive Database Import | Import Type and Options:  Interactive Database Editing | Elements Deleted from DB:  Delete object from model | Other Items Deleted from DB:  Delete item from model | Elements with Same Name in Model and DB:  Replace object in model | Other Items with Same Name in Model and DB:  Replace item in model | Elements (Except Links) in the Same Location:  Allow duplicates in the same location | Link Elements in the Same Location:  Allow duplicates in the same location | Items With Same Name in a DB Table:  Overwrite previous item | Import started at | Import completed at 4:27:24 PM | ********** DATABASE IMPORT SUMMARY LOG ********** | Area Assignments - Slab Line Releases Table:  1 of 1 records successfully read | ********** DATABASE IMPORT DETAILED LOG **********
  after: UniqueName,Shear Left,Moment Left,Shear Right,Moment Right // 1722,Yes,Yes,No,No // 
  File.Save R27-null-line-release.EDB 0; .$et True
