ETABS 23.2.0 tables B capture, Ahmed's PC, 2026-12-04 ~18:55-19:00 Cairo (PC operator thread). Scratch copies only,
nothing analysed. Units N, mm, C (SetPresentUnits 9 returned 0) for every dump. Changes made by editing the named table
(SetTableForEditingCSVString + ApplyEditedTables: 0 errors, 0 warnings each); NLS1 by the API. Each item: <name>.EDB
(+ .$et), ETABS's own <name>.e2k (File.ExportFile), and <name>/ with every editable non-empty table + index.txt.
Full return codes, the rows sent and read back: log-b.txt. Form screenshots: *.jpg (taken after, nothing applied).

b0-base-creep.csv: "Frame Assignments - Rebar Ratio For Creep Analysis" from 00-base.EDB: header only (no rows).
b1-meshrestraint-yes / b2-meshrestraint-no (copies of 00-base.EDB; floor area unique name 1, label F1, Story2):
  Form "Shell Assignment - Floor Auto Mesh Options", box "Floor Meshing Options": Default / For Defining Rigid Diaphragm
  and Mass Only (...) / No Auto Meshing (Use Object as Structural Element) / Mesh Object Into [ ] by [ ] Elements (...) /
  Auto Cookie Cut Object into Structural Elements (+ 4 ticks), and a separate tick "Add Restraints on Edge if Corners
  have Restraints". Used: Mesh Object Into 4 by 3 (table Mesh N1 x N2, N1 4, N2 3), Add Restraints Yes (b1) / No (b2).
  .e2k: AREAASSIGN "F1" "Story2" ... OBJMESHTYPE "MESHN1XN2" MESHFLOORN1 4 MESHFLOORN2 3 ADDRESTRAINT "Yes"|"No".
  Base had Default + No (OBJMESHTYPE "DEFAULT" ADDRESTRAINT "No").
b3-creep-frame (copy of 00-base.EDB): frame unique name 31 = beam B1 Story2 (BM300x500), User Specified 0.0137.
  Menu wording: Assign > Frame > "Column/Brace Rebar Ratio for Creep Analysis..."; it opened for this beam too.
  Form "Frame Assignment - Rebar Ratio for Creep Analysis", box "Longitudinal Rebar Ratio": From Design / User Specified Ratio.
  Table row: 31,User Specified,0.0137. .e2k: LINEASSIGN "B1" "Story2" ... REBARRATIOUSER 0.0137 (nothing written for From Design).
b4-staged-initzero (copy of etabs-tables-a/tables-a-SC-A.EDB): SC-A was already "Unstressed"; saved as is.
  Form "Load Case Data", box "Initial Conditions": "Zero Initial Conditions - Start from Unstressed State" /
  "Continue from State at End of Nonlinear Case  (Loads at End of Case ARE Included)" + "Nonlinear Case" list.
  Table: Initial Condition "Unstressed", Nonlinear Case blank. .e2k: LOADCASE "SC-A" ... INITCOND "NONE".
b5-staged-initcase (copy of tables-a-SC-A.EDB): new Nonlinear Static NLS1 (LoadCases.StaticNonlinear.SetCase, load
  Dead SF 1, everything else ETABS defaults), then SC-A Initial Condition "Nonlinear Case", Nonlinear Case "NLS1".
  .e2k: LOADCASE "SC-A" ... INITCOND "NLS1"; NLS1 lines (INITCOND "NONE", MODALCASE "Modal", LOADCONTROL "Full",
  MONITOREDDISPL Joint 1 Story2 U1, RESULTSSAVED "Final", Iterative Events 200/50/24).
b6-recovery (copy of 00-base.EDB): table 0,0,Program Determined,No -> 3,5,Yes,Yes (read back the same).
  Form "Design and Response Recovery Options" (Analyze > Advanced Design and Response Recovery Options...):
  "Number of Threads for Design": Program Determined (shows 6) / User Specified [ ], Machine Override None;
  "Number of Threads for Response Recovery": same layout (shows 6); "Use Memory-mapped Files for Design and Recovery":
  Program Determined (shows Yes) / User Specified [ ], Machine Override None; "Allow Model Differences When Merging
  Results": tick "Allow Model Differences", Machine Override None. (Screenshot is of b5, i.e. defaults.)
  NOTE: ETABS writes NOTHING for these options into the .e2k: b6-recovery.e2k equals the base export apart from the
  header lines. They live only in the .EDB / the table.

Part 2, 2026-12-04 ~19:20-19:23 Cairo, same method (copies of 00-base.EDB, table edits, 0 errors/warnings, N-mm-C dumps,
etabs-tables-b2.zip = b7-b10 + log-b.txt). Forms not opened for these (table edits only).
b7-eigen: Modal 12,1,0,0,1E-09 -> Max Modes 15, Min Modes 2, Freq Shift 0.7, Cutoff Freq 0.3, Convergence Tol 1E-08
  (read back the same). .e2k: LOADCASE "Modal" MAXMODES 15 MINMODES 2 EIGENSHIFTFREQ 0.7 EIGENCUTOFF 0.3 EIGENTOL 1E-08.
b8-misc-all: Miscellaneous Options base Yes,Yes,Yes,No,No,Yes,No,No,(blank),No,Yes; sent every Yes/No flipped + Auto
  Save Yes, interval 7. Read back: all flipped EXCEPT "Architectural Dimensioning", which stayed No (refused silently,
  no error). Preferences - Graphics 8,3,1,4,Yes,Yes,No,10,70 -> 8,3,2,5,No,No,Yes,15,60 (read back the same).
  ETABS writes NOTHING for either table into the .e2k (b8 export = base export). After the dump and save, both tables
  were set back to the base values in the open ETABS (not saved), so Ahmed's ETABS keeps its own options.
b9-sapfire-cracking: SAPFire Advanced,Auto,(blank),0,0 -> sent Multithreaded, GUI Process, Number Parallel 3, 0, Max
  File Size 500; read back Multithreaded, GUI Process, Number Parallel BLANK (dropped: per the field's own description it
  only applies with the separate analysis process), 0, 500. Cracking: User and Designed,(blank x4),0.0018,0 -> Quick,
  top 16 @ 200, bottom 20 @ 250, 0.0018, 0 (read back the same; base rebar sizes 6..50 mm, no #5/#6). Nothing in the .e2k.
b10-allowdiff: Recovery 0,0,Program Determined,No -> 0,0,No,Yes (read back the same). Nothing in the .e2k.

b11-autoloads, 2026-12-04 ~20:25-20:30 Cairo. ONE copy of 00-base.EDB: LoadPatterns.Add (Quake/Wind, self weight 0,
add case) for SA710, SEC8, SUC, WA710, WA716, WEC1, WAREA, then one row each in the auto tables, one ApplyEditedTables:
0 errors, 0 warnings (b11-import-log.txt, b11-log.txt). Saved, .e2k exported, the saved file REOPENED and every
editable table dumped (N-mm-C, all 9 patterns selected; 86 tables, 0 fails) into b11-autoloads/.
FORMS NOT CAPTURED: the PC locked before the form step, so names below are ETABS's TABLE names, not form labels.
Values (sent = read back unless noted):
 SA710 (Auto Seismic - ASCE 7-10): ecc 0.051, Story2 -> Story1, Period "User Defined" T 0.83, Ss/S1 "User Defined"
   (zip code needs a lookup, so user values) Ss 1.11 S1 0.41, TL 12, Site Class D, R 6.5, Omega 2.75, Cd 4.25, I 1.5.
   ETABS filled Fa 1.056, Fv 1.59 itself. .e2k: PERIODTYPE "USER" USERT 0.83 OPTION USER R 6.5 OMEGA 2.75 CD 4.25 I 1.5
   SITECLASS "D" Ss 1.11 S1 0.41 TL 12, BOTTOMSTORY "Story1".
 SEC8 (Eurocode8 2004): ecc 0.052, Period "Approximate" Ct 0.065, Country Portugal, Ag 0.23, Spectrum Type 1, Ground D,
   q 3.3, Lambda 0.85. ETABS filled S 1.5814901666666665, Tb 0.1, Tc 0.8, Td 2, Beta 0.2 (Portugal type 1, ground D).
 SUC (User Coefficient): ecc 0.053, C 0.037, K 1.6. .e2k: SHEARCOEFF 0.037 HEIGHTEXPONENT 1.6.
 WA710 (Auto Wind - ASCE 7-10): Diaphragms, User Cp Yes 0.75/0.45, ASCE Case 2, e1 0.12, e2 0.17, 91 mph, B, kzt 1.07,
   gust 0.83, Kd 0.88. .e2k: WINDWARDCP 0.75 LEEWARDCP 0.45 ... CASE 2 E1 0.12 E2 0.17; WINDEXPOSURE "WA710" "SET" "1" ANGLE 0.
 WA716 (Auto Wind - ASCE 7-16): Diaphragms, User Cp No, Case 3, e1 0.13, e2 0.16, 103 mph, C, Ground Elev Factor (Ke) 0.93,
   kzt 1.04, gust 0.84, Kd 0.86. .e2k: USERCP "No" ... KE 0.93.
 WEC1 (Auto Wind - Eurocode1 2005): Diaphragms, Cp 0.7/0.4, Vb 31, terrain III, Co 1.15, K1 0.9, CsCd 0.95, Rho 1.2.
   .e2k: VB 31 TERRAIN "III" ORO 1.15 K11 0.9 CSCD 0.95 RHO 1.2.
 WAREA (Auto Wind - ASCE 7-10, Exposure Source "Shells"): 97 mph, D, kzt 1.03, gust 0.86, Kd 0.82. .e2k: EXPOSUREFROM "AREAS".
 The diaphragm exposure-width rows I sent (Auto, Story2, D1) do not come back in the tables (blank after Apply and after
 reopen); the .e2k keeps only WINDEXPOSURE ... "SET" "1" ANGLE 0.
