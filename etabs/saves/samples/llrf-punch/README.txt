N01 fresh 00-base copy (units kN_m_C), OpenFile=0; W14X500/W14X455 already in model
PropFrame.SetNonPrismatic(CPM-NP,2,[W14X500,W14X500],[W14X500,W14X455],len [1,1],MyType [1,1] (variable/relative),EI33 [2 parabolic,1 linear],EI22 [1,1],-1,'','')=0
read back: W14X500->W14X500 len 1 type 1 EI33 2 EI22 1 | W14X500->W14X455 len 1 type 1 EI33 1 EI22 1
GetTypeOAPI(CPM-NP)=14
N01 File.Save=0
ExportFile e2k=0
F01 fresh 00-base copy OpenFile=0; code ACI 318-19; frame unique 10 = label B1@Story1 (not B3); table had 0 rows before
keys UniqueName,DesignSect,FrameType,LLRF,LMajor,LMinor,Torsion,IgnorePu Set=0
Apply=0 fatal 0 err 5 warn 0 info 0 log: ********** DATABASE IMPORT DEFINITION DATA ********** |  | ETABS Version 23.2.0 Interactive Database Import | Import Type and Options:  Interactive Database Editing |      Elements Deleted from DB:  Delete object from model |      Other Items Deleted from DB:  Delete item from model |      Elements with Same Name in Model and DB:  Replace object in model |      Other Items with Same Name in Model and DB:  Replace item in model |      Elements (Except Links) in the Same Location:  Allow duplicates in the same location |      Link Elements in the Same Location:  Allow duplicates in the same location |      Items With Same Name in a DB Table:  Overwrite previous item |      Import Control for Errors:  Abort import after 20 errors |      Import Control for Warnings:  Abort import after 200 warnings |  | Import started at  |  | Import completed at 10:39:19 PM | Number of errors:  5 | Number of warnings:  0 | Number of informational messages:  0 |  |  | ********** DATABASE IMPORT SUMMARY LOG ********** |  | Concrete Beam Overwrites - ACI 318-19 Table:  1 of 1 records successfully read |  |  |  |  | ********** DATABASE IMPORT DETAILED LOG ********** |  |  | *** Error Message 1 *** | Table name:  CONCRETE BEAM OVERWRITES - ACI 318-19 | Field name:  FRAME TYPE | Record:  1 | Error reading field FrameType; field ignored and default values will be used |  | *** Error Message 2 *** | Table name:  CONCRETE BEAM OVERWRITES - ACI 318-19 | Field name:  UNBRACED LENGTH RATIO (MAJOR) | Record:  1 | Error reading field LMajor; field ignored and default values will be used |  | *** Error Message 3 *** | Table name:  CONCRETE BEAM OVERWRITES - ACI 318-19 | Field name:  UNBRACED LENGTH RATIO (MINOR) | Record:  1 | Error reading field LMinor; field ignored and default values will be used |  | *** Error Message 4 *** | Table name:  CONCRETE BEAM OVERWRITES - ACI 318-19 | Field name:  CONSIDER TORSION? | Record:  1 | Error reading field Torsion; field ignored and default values will be used |  | *** Error Message 5 *** | Table name:  CONCRETE BEAM OVERWRITES - ACI 318-19 | Field name:  IGNORE BENEFICIAL PU FOR BEAM DESIGN? | Record:  1 | Error reading field IgnorePu; field ignored and default values will be used |  | Concrete Beam Overwrites - ACI 318-19 Table:  1 of 1 records successfully read | 
readback UniqueName=31;DesignSect=Program Determined;FrameType=Program Determined;LLRF=0;LMajor=0;LMinor=0;Torsion=Program Determined;IgnorePu=Program Determined
readback UniqueName=32;DesignSect=Program Determined;FrameType=Program Determined;LLRF=0;LMajor=0;LMinor=0;Torsion=Program Determined;IgnorePu=Program Determined
readback UniqueName=33;DesignSect=Program Determined;FrameType=Program Determined;LLRF=0;LMajor=0;LMinor=0;Torsion=Program Determined;IgnorePu=Program Determined
readback UniqueName=34;DesignSect=Program Determined;FrameType=Program Determined;LLRF=0;LMajor=0;LMinor=0;Torsion=Program Determined;IgnorePu=Program Determined
readback UniqueName=35;DesignSect=Program Determined;FrameType=Program Determined;LLRF=0;LMajor=0;LMinor=0;Torsion=Program Determined;IgnorePu=Program Determined
readback UniqueName=36;DesignSect=Program Determined;FrameType=Program Determined;LLRF=0;LMajor=0;LMinor=0;Torsion=Program Determined;IgnorePu=Program Determined
readback UniqueName=37;DesignSect=Program Determined;FrameType=Program Determined;LLRF=0;LMajor=0;LMinor=0;Torsion=Program Determined;IgnorePu=Program Determined
readback UniqueName=38;DesignSect=Program Determined;FrameType=Program Determined;LLRF=0;LMajor=0;LMinor=0;Torsion=Program Determined;IgnorePu=Program Determined
readback UniqueName=39;DesignSect=Program Determined;FrameType=Program Determined;LLRF=0;LMajor=0;LMinor=0;Torsion=Program Determined;IgnorePu=Program Determined
readback UniqueName=40;DesignSect=Program Determined;FrameType=Program Determined;LLRF=0;LMajor=0;LMinor=0;Torsion=Program Determined;IgnorePu=Program Determined
readback UniqueName=41;DesignSect=Program Determined;FrameType=Program Determined;LLRF=0;LMajor=0;LMinor=0;Torsion=Program Determined;IgnorePu=Program Determined
readback UniqueName=42;DesignSect=Program Determined;FrameType=Program Determined;LLRF=0;LMajor=0;LMinor=0;Torsion=Program Determined;IgnorePu=Program Determined
readback UniqueName=10;DesignSect=Program Determined;FrameType=Program Determined;LLRF=0.8;LMajor=0;LMinor=0;Torsion=Program Determined;IgnorePu=Program Determined
readback UniqueName=11;DesignSect=Program Determined;FrameType=Program Determined;LLRF=0;LMajor=0;LMinor=0;Torsion=Program Determined;IgnorePu=Program Determined
readback UniqueName=12;DesignSect=Program Determined;FrameType=Program Determined;LLRF=0;LMajor=0;LMinor=0;Torsion=Program Determined;IgnorePu=Program Determined
readback UniqueName=13;DesignSect=Program Determined;FrameType=Program Determined;LLRF=0;LMajor=0;LMinor=0;Torsion=Program Determined;IgnorePu=Program Determined
readback UniqueName=14;DesignSect=Program Determined;FrameType=Program Determined;LLRF=0;LMajor=0;LMinor=0;Torsion=Program Determined;IgnorePu=Program Determined
readback UniqueName=15;DesignSect=Program Determined;FrameType=Program Determined;LLRF=0;LMajor=0;LMinor=0;Torsion=Program Determined;IgnorePu=Program Determined
readback UniqueName=16;DesignSect=Program Determined;FrameType=Program Determined;LLRF=0;LMajor=0;LMinor=0;Torsion=Program Determined;IgnorePu=Program Determined
readback UniqueName=17;DesignSect=Program Determined;FrameType=Program Determined;LLRF=0;LMajor=0;LMinor=0;Torsion=Program Determined;IgnorePu=Program Determined
readback UniqueName=18;DesignSect=Program Determined;FrameType=Program Determined;LLRF=0;LMajor=0;LMinor=0;Torsion=Program Determined;IgnorePu=Program Determined
readback UniqueName=19;DesignSect=Program Determined;FrameType=Program Determined;LLRF=0;LMajor=0;LMinor=0;Torsion=Program Determined;IgnorePu=Program Determined
readback UniqueName=20;DesignSect=Program Determined;FrameType=Program Determined;LLRF=0;LMajor=0;LMinor=0;Torsion=Program Determined;IgnorePu=Program Determined
readback UniqueName=21;DesignSect=Program Determined;FrameType=Program Determined;LLRF=0;LMajor=0;LMinor=0;Torsion=Program Determined;IgnorePu=Program Determined
F01 File.Save=0
ExportFile=0
