# SAP2000 26.3 variation saves for the .sdb table reader (thread "Read and write SAP2000 26.3 files", 2026-12-04)

Why: the .sdb reader must give every field of SAP2000's own export. Many fields have the same value on every sample
file, so their bytes can't be told apart. One file per change, each one field different from 00-base, settles it.

Base: `C:\Users\amitwally\Downloads\New folder (9)\sap-edits\00-base.sdb` (kN, m).
Output: `C:\Users\amitwally\Downloads\New folder (9)\sap-vars\vNNN.sdb` and the `vNNN.$2k` SAP2000 writes beside it;
copy the folder to /mnt/project-files/pc-captures/sap-vars/ (the .sdb, .$2k and a log.txt only).

For each line below: open 00-base.sdb fresh, make the one change, File.Save("...\sap-vars\vNNN.sdb"), wait 2 s, and
check vNNN.$2k exists (if not, Save("") again, as the sap-edits README says). Write one log line per edit:
`vNNN OK` or `vNNN REFUSED <SAP2000's message>`. A refused edit is fine; just log it and go on.

How to change a field: the API's interactive table editing on the named table
(DatabaseTables.GetTableForEditingArray, change the field in the FIRST row, SetTableForEditingArray,
ApplyEditedTables(True, ...); log the import log if it reports an error). "OTHER" means any value other than the one
00-base has that SAP2000 accepts: for a choice field take the next item of its list (Edit > Interactive Database
Editing shows the list; or try the words in brackets). Numbers: use exactly the number given.
Lines marked API: use that API call instead.

```
v001 ANALYSIS OPTIONS | Solver | Standard
v002 ANALYSIS OPTIONS | Solver | Multi-threaded
v003 ANALYSIS OPTIONS | SolverProc | OTHER (GUI Process)
v004 ANALYSIS OPTIONS | SolverProc | OTHER (Separate Process)
v005 ANALYSIS OPTIONS | Force32Bit | Yes
v006 ANALYSIS OPTIONS | StiffCase | DEAD          (API alt: Analyze.SetSolverOption_3(1,0,0,0,0,"DEAD"))
v007 ANALYSIS OPTIONS | HingeOpt | OTHER
v008 ANALYSIS OPTIONS | NumAThreads | 3
v009 ANALYSIS OPTIONS | MaxFileSize | 77
v010 ANALYSIS OPTIONS | NumDThreads | 5
v011 ANALYSIS OPTIONS | NumRThreads | 6
v012 ANALYSIS OPTIONS | UseMMFiles | OTHER
v013 ANALYSIS OPTIONS | AllowDiff | Yes
v014 ANALYSIS OPTIONS | GeomMod | OTHER
v020 AREA DESIGN PROCEDURES | DesignProc | OTHER (No Design)
v021 AREA SECTION PROPERTY DESIGN PARAMETERS | RebarMat | OTHER (a rebar material, e.g. A615Gr60 if listed)
v022 AREA SECTION PROPERTY DESIGN PARAMETERS | RebarOpt | OTHER
v023 AREA SECTION PROPERTIES | AreaType | OTHER (Plane)
v024 AREA SECTION PROPERTIES | DrillDOF | No
v025 AREA SECTION PROPERTIES | Type | Shell-Thick
v026 AREA SECTION PROPERTY - TIME DEPENDENT | TypeSize | OTHER   and AutoSFSize | 3 if allowed
v030 DATABASE FORMAT TYPES | UnitsCurr | No
v031 DATABASE FORMAT TYPES | OverrideE | Yes
v040 FRAME AUTO MESH ASSIGNMENTS | AutoMesh | No            (API alt: FrameObj.SetAutoMesh)
v041 FRAME AUTO MESH ASSIGNMENTS | AtJoints | No
v042 FRAME AUTO MESH ASSIGNMENTS | AtFrames | Yes
v043 FRAME AUTO MESH ASSIGNMENTS | NumSegments 4, MaxLength 1.25, MaxDegrees 17   (all three in one file)
v044 FRAME DESIGN PROCEDURES | DesignProc | OTHER (No Design)   (API alt: FrameObj.SetDesignProcedure)
v045 FRAME LOAD TRANSFER OPTIONS | Transfer | No
v046 FRAME OUTPUT STATION ASSIGNMENTS | AddAtElmInt | No
v047 FRAME OUTPUT STATION ASSIGNMENTS | AddAtPtLoad | No
v048 FRAME SECTION ASSIGNMENTS | AutoSelect | (API: PropFrame.SetAutoSelectSteel "AUTO1" with two steel sections, assign to frame 1)
v049 CONNECTIVITY - FRAME / FRAME LOADS - DISTRIBUTED | (API: FrameObj.SetLoadDistributed frame 31, pattern DEAD, MyType 1, Dir 10 (gravity), RelDist 0.2..0.7, 3 and 4 kN/m, CSys "Local", RelDist False (absolute))
v050 FRAME LOADS - DISTRIBUTED | (API: FrameObj.SetLoadDistributed frame 31, DEAD, MyType 2 (moment), Dir 2, 0..1, 1, 1, "GLOBAL", True)
v051 AREA LOADS - UNIFORM | (API: AreaObj.SetLoadUniform area 1, DEAD, 2.5, Dir 3, True, "Local")
v052 AREA SECTION ASSIGNMENTS | MatProp | (API: AreaObj.SetMaterialOverwrite("1", any other material of the model, e.g. A992Fy50))
v053 FRAME SECTION ASSIGNMENTS | MatProp | (API: FrameObj.SetMaterialOverwrite("2", any other material))
v060 LOAD CASE DEFINITIONS | RunCase | No (case DEAD)   (API alt: Analyze.SetRunCaseFlag("DEAD", False))
v061 LOAD CASE DEFINITIONS | DesTypeOpt | OTHER (User Specified) and DesignType | Live (case DEAD)
v062 LOAD CASE DEFINITIONS | DesActOpt | OTHER and DesignAct | OTHER (case DEAD)
v063 LOAD CASE DEFINITIONS | InitialCond | (API: add nonlinear static case NL1 (DEAD 1); add linear static case LS2 (DEAD 1) whose initial condition is NL1: LoadCases.StaticLinear.SetInitialCase("LS2","NL1"))
v064 CASE - MODAL 1 - GENERAL | MinNumModes 2, EigenShift 0.3, EigenCutoff 0.4, EigenTol 1E-07   (one file)
v065 CASE - MODAL 1 - GENERAL | AutoShift | No
v066 CASE - MODAL 1 - GENERAL | ModeType | Ritz   (API alt: LoadCases.ModalRitz.SetCase("MODAL"))
v070 COMBINATION DEFINITIONS | AutoDesign | Yes
v071 COMBINATION DEFINITIONS | SteelDesign | Strength   (API alt: DesignSteel.SetComboStrength("COMB1", True))
v072 COMBINATION DEFINITIONS | ConcDesign | Strength   (API alt: DesignConcrete.SetComboStrength("COMB1", True))
v073 COMBINATION DEFINITIONS | AlumDesign | OTHER   (API alt: DesignAluminum.SetComboStrength)
v074 COMBINATION DEFINITIONS | ColdDesign | OTHER   (API alt: DesignColdFormed.SetComboStrength)
v075 COMBINATION DEFINITIONS | SteelDesign | Deflection   (API alt: DesignSteel.SetComboDeflection("COMB1", True))
v080 COORDINATE SYSTEMS | (API: CoordSys.SetCoordSys("CSYS2", 1, 2, 3, 10, 20, 30))
v081 JOINT COORDINATES | SpecialJt | Yes   (API alt: PointObj.SetSpecialPoint("1", True))
v082 JOINT COORDINATES | (API: PointObj.AddCylindrical 5, 30, 2 -> new joint in cylindrical coordinates)
v083 JOINT COORDINATES | (API: PointObj.AddCartesian in coordinate system CSYS2 after CoordSys.SetCoordSys as v080)
v090 GROUPS 1 - DEFINITIONS | one file per flag, group ALL, each to the other value:
     v090 Selection, v091 SectionCut, v092 Steel, v093 Concrete, v094 Aluminum, v095 ColdFormed, v096 Stage,
     v097 Bridge, v098 AutoSeismic, v099 AutoWind, v100 SelDesSteel, v101 SelDesAlum, v102 SelDesCold, v103 MassWeight
     (API alt: GroupDef.SetGroup_1 with only that flag changed)
v110 MATERIAL PROPERTIES 03A - STEEL DATA | CoupModType | OTHER (material A992Fy50 if present, else the steel one)
v111 MATERIAL PROPERTIES 03B - CONCRETE DATA | CoupModType | OTHER (Von Mises), FAngle 11, DAngle 22 (4000Psi)
v112 MATERIAL PROPERTIES 03E - REBAR DATA | CoupModType | OTHER
v113 MATERIAL PROPERTIES 03J - COUPLED NONLINEAR VON MISES DATA | LinIsoHard | Yes
v114 ... same | LinKinHard | Yes
v115 ... same | NLIsoSaHard | Yes
v120 FRAME SECTION PROPERTIES 01 - GENERAL | add a steel I section (PropFrame.SetISection "ISEC" 0.3,0.15,0.01,0.007,0.15,0.01) then
     set its FilletRadius 0.012 if the table takes it; and on COL400: CGOffset3 0.01, CGOffset2 0.02 if editable
v121 FRAME SECTION PROPERTIES 02 - CONCRETE COLUMN | ReinfType | OTHER (Circular?) on COL400 (or API PropFrame.SetRebarColumn with Pattern 2)
v122 FRAME SECTION PROPERTIES 13 - TIME DEPENDENT | TypeSize | OTHER, AutoSFSize 3 (COL400)
v130 PROGRAM CONTROL | RegenHinge | No
v131 GRID LINES | (API: open 00-base, add a grid system via the Define Grid form or table "GRID LINES": one X line "A" at 0 with
     LineType Secondary, Visible No, BubbleLoc Start, BubbleSize 3.25, LineColor any not grey)
v140 FUNCTION - PLOT FUNCTIONS | add one plot function of another type (e.g. a joint displacement, joint 3, U1)
v150 PREFERENCES - STEEL DESIGN - AISC 360-16: one file per field, each to the next value in its list, or for a
     number: PatLLF 0.61, SRatioLimit 0.91, MaxIter 3, ImpFactor 1.25, SystemRho 1.3, SystemSds 0.41, SystemR 6.5,
     SystemCd 4.5, Omega0 2.5, NLCoeff 0.003, PhiB 0.81, PhiC 0.82, PhiTY 0.83, PhiTF 0.74, PhiV 0.84, PhiVRolledI 0.95,
     PhiVT 0.86, DLRat 121, SDLAndLLRat 122, LLRat 361, TotalRat 241, NetRat 242 (numbers may all go in one file v150).
     Choice fields, one file each from v151: THDesign, FrameType, SDC, SeisCode, SeisLoad, Provision, AMethod,
     SOMethod, SRMethod, PlugWeld, HSSWelding, HSSReduceT, CheckDefl.
     (API alt: DesignSteel.AISC360_16.SetPreference(item, value))
v170 PREFERENCES - CONCRETE DESIGN - ACI 318-19: numbers in one file: NumCurves 20, NumPoints 13, PatLLF 0.62,
     UFLimit 0.93, Rho 1.2, Sds 0.42, PhiT 0.88, PhiCTied 0.64, PhiCSpiral 0.73, PhiV 0.74, PhiVSeismic 0.58,
     PhiVJoint 0.83, TanTheta 1.1. Choice fields one file each from v171: THDesign, MinEccen, BCCDesign, IgnoreBPu,
     CTorsion, SeisCat.   (API alt: DesignConcrete.ACI318_19.SetPreference)
v180 PREFERENCES - ALUMINUM DESIGN - AA 2015: numbers in one file: SRatioLimit 0.92, LatFact 1.25, PhiTy 0.87,
     PhiTr 0.73, PhiC 0.86, PhiBo 0.85, PhiBr 0.72, PhiVo 0.84, PhiVr 0.71. Choice fields one file each from v181:
     THDesign, Provision, UseLatFact, Bridge, AMethod, SOMethod, SRMethod.
v190 PREFERENCES - COLD FORMED DESIGN - AISI-16: numbers in one file: SRatioLimit 0.92, LatFact 1.25, PhiTy 0.87,
     PhiTr 0.73, PhiC 0.84, PhiB 0.86, PhiBPipe 0.93, PhiV 0.94. Choice fields one file each from v191: THDesign,
     FrameType, SOMethod, Provision, UseLatFact.
v200 PREFERENCES - CONCRETE SHELL DESIGN - EUROCODE 2-2004: numbers in one file: GammaS 1.14, GammaC 1.45,
     AlphaCC 0.85, AlphaCT 0.95, CotTheta 1.2. Choice fields one file each from v201: Country, CrackCond, ShrDesMet,
     AddTenForce.
v210 OVERWRITES - CONCRETE DESIGN - ACI 318-19 (frame 1): numbers in one file: RLLF 0.6, XLMajor 0.91, XLMinor 0.92,
     XKMajor 1.1, XKMinor 1.2, CmMajor 0.71, CmMinor 0.72, DnsMajor 1.3, DnsMinor 1.4, DsMajor 1.5, DsMinor 1.6.
     Choice fields one file each from v211: DesignSect (another section), FrameType.
     (API alt: DesignConcrete.ACI318_19.SetOverwrite)
v220 AUTO COMBINATION OPTION DATA 01 - GENERAL | AutoGen | OTHER (Steel)
v221 OPTIONS - COLORS - DISPLAY | every colour field of the Screen row a different number, in table order: 1001, 1002,
     1003, ... (Points 1001, LinesFrame 1002, ...), Darkness 0.37; Printer row 2001, 2002, ..., Darkness 0.38;
     Color Printer row 3001, 3002, ..., Darkness 0.39 (all in one file)
v222 OPTIONS - COLORS - OUTPUT | the same way: every colour field a different number, Screen 1001..., Printer
     2001..., Color Printer 3001...; Transpare 0.21/0.22/0.23; RatioVal1-4 0.41/0.61/0.81/0.97 (Screen) (one file)
v230 AUTO WAVE 3 - WAVE CHARACTERISTICS - GENERAL | add wave WAVE2 with WaveType OTHER, KinFactor 0.9, WaveTheory OTHER
```

When done, message this thread back with the folder path and how many were OK / refused.
