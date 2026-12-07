Big modelling test, capture 1. ETABS 23.2 window started through the API (PC locked). 12/5/2026 8:00:03 AM
1. source \MOD Template run\MOD Template run\FIXED 05-CHECK COLUMNS-00 1 (CSI ProMax run).EDB 5221227 bytes, modified 11/29/2026 10:01:23 AM; copied (read only) to models\run-copy.EDB
2. OpenFile(run-copy-work.EDB, a second copy) 0, model now run-copy-work.EDB; no message box (API, locked PC)
units kN-m-C
3. SetLoadPatternsSelectedForDisplay(151 patterns) 0
4. Dumped 105 non-empty editable tables (GetTableForEditingCSVString, ImportType >= 2) of 1007 tables to etabs-dump\run-copy\ with index.txt; 0 failures
5. Closed the copy without saving: InitializeNewModel 0, NewBlank 0 (the original and models\run-copy.EDB untouched)
5b. Real SAP2000 .sdb models in Downloads (test and capture files left out): Boat ramp 2x2_1000ss (170TK).sdb 98,696 B; cpm-live-bridge-test\models\sap\c1\Chiller Plant - R 16.sdb 68,775,422 B; c2\L-shape-right-RAFT-4.sdb 45,475,154 B; c3\Zamzam St. Rev 2.sdb 18,551,829 B; c4\3D -07-part-1-V.5.sdb 4,236,238 B; c5\D19011-KOB-SC-27020219 - Concrete + Steel Cantilver Rev 8.sdb 1,925,250 B; c6\PILE 1200 MM.sdb 1,414,030 B; STR\02 Steel\...\Building Model Jefaira Type A REV-final.sdb 281,155 B and Type B REV-01.sdb 222,957 B. Largest under 200 MB: Chiller Plant - R 16.sdb.
SAP2000 window held 501-resaved.sdb (a scratch name from a mistaken save earlier tonight; its file was deleted), replaced by the work copy
SAP2000 OpenFile(chiller-work.sdb) 1 in 193 s, model now chiller-work.sdb
Chiller Plant - R 16.sdb (2014) cannot be opened by SAP2000 26.3: OpenFile stopped on SAP2000's notice that v16 and older model files need the CSI knowledge-base procedure (answered No). Its copy stays in models\ unopened.
SAP2000 OpenFile(work copy of c4\3D -07-part-1-V.5.sdb, 4,236,238 B) 0 in 56 s
SAP2000 message on open (answered OK): 'An indexing error in the Concrete Design Overwrites was detected and corrected. Please check design overwrites.' SetLoadPatternsSelectedForDisplay(43) 0
Dumped 82 non-empty editable SAP2000 tables of 1645 to sap-dump\3D -07-part-1-V.5\ with index.txt; 0 failures. Closed without saving: InitializeNewModel 0, NewBlank 0. Model copied to models\3D -07-part-1-V.5.sdb.
