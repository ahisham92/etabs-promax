SAP2000 26.3 saves of D19011-KOB-SC-27020219 - Concrete + Steel Cantilver Rev 8.sdb (SAP2000 20.0.0), API only. 12/5/2026 9:06:32 AM
S00: OpenFile(fresh copy) 0 in 6 s
S00: File.Save S00-26.sdb 0 in 3.6 s, no change made
Dump: SetLoadPatternsSelectedForDisplay(91) 0; 73 non-empty editable tables of 1665 to sap-dump\D19011\ (index.txt), 0 failures, 6 s
S01: OpenFile(S00-26.sdb) 0 in 4 s
S01: File.Save S01-resaved.sdb 0 in 2.6 s, no change made
## Request 05 Part O (Engine's D19011 files, opened from work copies). 12/5/2026 9:39:45 AM
O1: OpenFile(E00-engine-unchanged copy) 1 in 0 s, model (Untitled)
O2: OpenFile(E01-engine-batch copy) 1 in 0 s, model (Untitled)
NOTE: the O1/O2 lines above (OpenFile 1 in 0 s) are void. The CSI ProMax link had switched to the ETABS window restarted at 09:15, so those calls went to ETABS (a control open of S00-26 returned 1 the same way). Part O and Part S will run once the link is back on SAP2000.
D01: OpenFile(copy of S00-26) 0; FrameObj.SetLoadDistributed("41","OW",1,10,0,1,5,5) = 0; File.Save D01.sdb = 0; .$2k written
D02: OpenFile(copy of S00-26) 0; PointObj.SetLoadForce("76","OW",[1,2,-3,0,0,0]) = 0; File.Save D02.sdb = 0; .$2k written
D03: OpenFile(copy of S00-26) 0; PointObj.SetRestraint("76",[T,T,T,F,F,F]) = 0; File.Save D03.sdb = 0; .$2k written
D04: OpenFile(copy of S00-26) 0; AreaObj.SetLocalAxes("10",30) = 0; File.Save D04.sdb = 0; .$2k written
D05: OpenFile(copy of S00-26) 0; FrameObj.SetInsertionPoint("41",8,False,True,[0,0,0],[0,0,0]) = 0; File.Save D05.sdb = 0; .$2k written
D06: OpenFile(copy of S00-26) 0; LoadCases.StaticLinear.SetLoads("OW",2,[Load,Load],[OW,LL],[1,0.5]) = 0; File.Save D06.sdb = 0; .$2k written
Part O (Engine files, copies in big-test\edits\sap-D19011\open-check): O1 OpenFile(E00) 0 in 3.5 s, 7458 points 185 frames 6673 areas, no notice; O2 OpenFile(E01) 0 in 3.5 s, no notice, dump sap-dump\D19011-E01 79 non-empty editable tables of 1350, 0 failures. Neither saved.
D07: OpenFile(copy of S00-26) 0; FrameObj.Delete("41") = 0; File.Save D07.sdb = 0; .$2k written
D08: OpenFile(copy of S00-26) 0; AreaObj.Delete("10") = 0; File.Save D08.sdb = 0; .$2k written
D09: OpenFile(copy of S00-26) 0; area 10 joint 1 = 147 at (14.514548000000001, 16.822151, 11.6): EditPoint.ChangeCoordinates_1("147", 14.614548000000001, 16.822151, 11.6), reads back (14.614548000000001, 16.822151, 11.6) = 0; File.Save D09.sdb = 0; .$2k written
D10: OpenFile(copy of S00-26) 0; frame 41 joint I = 76 at (10.8, 10.8, 0): EditPoint.ChangeCoordinates_1("76", 10.9, 10.8, 0), reads back (10.9, 10.8, 0) = 0; File.Save D10.sdb = 0; .$2k written
D11: OpenFile(copy of S00-26) 0; last frame with an unshared joint = 71 (joint 98 connected to it alone): FrameObj.Delete("71"), joint 98 still in point list: True = 0; File.Save D11.sdb = 0; .$2k written
D12: OpenFile(copy of S00-26) 0; first 4-joint area not at one Z = 10: AreaObj.SetLocalAxes("10", 45) = 0; File.Save D12.sdb = 0; .$2k written
