SAFE 20.1.0's own saves of one change each, made through SAFE's API (SAFEv1.dll) on Ehab's PC, 2026-12-14.
Base: safe20-RC-PN-asis.FDB, the ACI 318 RC-PN verification example that ships with SAFE 20, opened and saved
by SAFE 20.1 with no change. Each other file is the base plus one API call, then File.Save:

- line-spring.FDB:  PropLineSpring.SetLineSpringProp("CPM-LS1", U1 0, U2 0, U3 5710, R1 0, NonlinearOption2 0,
                    NonlinearOption3 0, color -1). Property only, not assigned to any line.
- frame-temp.FDB:   FrameObj.SetLoadTemperature("1", "Dead", MyType 1, Val 20, PatternName "", Replace true, Objects).
- group-add.FDB:    GroupDef.SetGroup("CPM-G2", color -1, all 11 "specified for" flags true).
- case-hyper.FDB:   LoadCases.HyperStatic.SetCase + SetBaseCase. SAFE writes HYPERSTATICSUPPORT field 16 = 0
                    ("Support0000000000000000"), where the Engine's model asks for Springs (1).

- line-spring2.FDB: PropLineSpring.SetLineSpringProp("CPM-LS2", U1 1001, U2 2002, U3 5710, R1 3003, 0, 0, color -1).
- tendon-prop.FDB:  PropTendon.SetProp("CPM-T1", "A416Gr270" (the base's own tendon material), ModelingOption 1,
                    Area 98.7, color -1).
- group-delete.FDB: GroupDef.Delete("PunchingCheck"), the base's only group besides All.

Made through SAFE's interactive database tables (DatabaseTables.GetTableForEditingCSVString, SetTableForEditingCSVString,
ApplyEditedTables, then File.Save). These files are about 178 KB where the API saves above are about 195 KB, so expect
some record besides the edited one to differ from the base too:

- group-rename.FDB:  Group Definitions row "PunchingCheck,Red,No,No,No,<GUID>" changed to "CPM-GR,..." (same GUID).
                     SAFE's import log says "Group PunchingCheck was deleted": through the table this is a delete plus
                     an add, not a rename, so check what happened to the group's assignments.
- strip-ov-*.FDB:    table "Concrete Slab Design Overwrites - Strip Based", row CSA5 (was
                     "CSA5,A,Column Strip,Yes,No,A615Gr60,From Preferences,,,1"), one field changed per file:
    strip-ov-type      Strip Design Type  Column Strip -> Middle Strip
    strip-ov-design    Design?            Yes -> No   (SAFE then shows Ignore PT? blank)
    strip-ov-ignorept  Ignore PT?         No -> Yes
    strip-ov-llrf      LLRF               1 -> 0.5

A strip that nothing crosses (Ahmed's ask on #784), also through the tables. This pair has its own base:

- strip-nocross-base.FDB: the base with the four layer B strips (CSB5 to CSB8) deleted through the Strip Object
                          Connectivity table, then saved. Only CSA5 to CSA8 are left, all layer A and parallel.
- strip-nocross-type.FDB: strip-nocross-base opened, CSA5's Strip Design Type changed Column Strip -> Middle Strip
                          in the overwrites table, saved. Compare it with strip-nocross-base, not with the first base.

More strip design type saves through the tables (for #849):

- base-tablesave.FDB:         the base with the overwrites table applied unchanged, then saved. A table-saved baseline
                              for every strip-ov-* file above.
- strip-ov-type-a6.FDB:       the base, CSA6 Column Strip -> Middle Strip (crossing strips present).
- strip-ov-type-b5.FDB:       the base, CSB5 Column Strip -> Middle Strip (crossing strips present).
- strip-nocross-nodesign.FDB: strip-nocross-base, CSA5 Column Strip -> None. SAFE 20.1's table names the third design
                              type "None". It also took the text "No Design" with no error and read it back as "None".

A true rename from SAFE 20.1's window (2026-12-15):

- group-rename-form.FDB: the base opened in SAFE 20.1, Define > Group Definitions, PunchingCheck renamed to CPM-GR in
                         the list, OK, File > Save. Read back through SAFE's API: GUID fbe09c04-... and colour Red kept,
                         and the group still holds its 16 points and 16 lines. Compare it with safe20-RC-PN-asis.FDB.

Hyperstatic support (2026-12-15):

- case-hyper.FDB, read back through SAFE's own table "Load Case Definitions - Hyperstatic", is
  "CPM-HYP,CPM-PT,Springs,1,,,,,Program Determined": the API's default case (support field 0) is Springs.
- case-hyper-restraints.FDB: case-hyper.FDB with that row's Support Type changed to Restraints through the table
  (0 errors), read back "CPM-HYP,CPM-PT,Restraints,,Auto,,,,Program Determined" (Restraint Type Auto). A table save,
  so compare it with case-hyper.FDB knowing other records can differ too.

A middle group renamed in SAFE 20.1's window (2026-12-15, Ahmed's ask on #784):

- group-middle-base.FDB:   the base with group CPM-G9 added after PunchingCheck through the API
                           (GroupDef.SetGroup), saved by SAFE 20.1. Groups: All, PunchingCheck, CPM-G9.
- group-middle-rename.FDB: group-middle-base.FDB opened in SAFE 20.1, Define > Group Definitions, PunchingCheck (the
                           middle group) renamed to CPM-GR, OK, File > Save. Read back through the API: All, CPM-GR
                           (GUID fbe09c04-..., Red, its 16 points and 16 lines), CPM-G9 (GUID 800c8ce7-..., Cyan) as
                           before. Compare it with group-middle-base.FDB.

No .f2k beside them: not made tonight (the PC screen was locked).
SAFE 20.1's API has no group ChangeName and no design-strip overwrite call, hence the table edits above.

Six single changes made in SAFE 20.1.0's own window (2026-12-17, Ahmed's ask on #784). Each one: File > Open
safe20-RC-PN-asis.FDB (units kip, ft, F, as the base has them), the one change below, File > Save As the name given.
Nothing else was touched. Compare each with safe20-RC-PN-asis.FDB.

- mass-source.FDB: Define > Mass Source > Add New Mass Source. Name left as SAFE gave it, MsSrc2. Element Self Mass and
                   Additional Mass left ticked (SAFE's defaults), Specified Load Patterns ticked, Dead x 1 added; Include
                   Lateral Mass off and Include Vertical Mass on (defaults). OK. SAFE warned that self mass plus a
                   self-weight pattern may count the self mass twice; answered Yes. OK. Default Mass Source left MsSrc1.
- joint-mass.FDB:  Select > Select > Labels > Joint Labels, joint 1, Select, Close. Assign > Joint > Additional Mass.
                   SAFE 20.1's form has one field "Direction X, Y" (lb-s2/ft), no X alone: 1.5 entered there (the field
                   showed "01.5", the 0 was not cleared first). Direction Z 0, rotations 0, Replace Existing Masses
                   (default). OK.
- punching-ow.FDB: joint 1 selected as above. Design > Concrete Slab/Beam Design > View/Revise Slab Punching Check
                   Overwrites (greyed until a joint is selected). Location Type: Interior; the rest left at defaults
                   (Check Punching Shear Program Determined, Perimeter Auto, Effective Depth Auto, Openings Auto,
                   Reinforcement Allowed No). OK.
- strip-new.FDB:   Draw > Draw Design Strips with SAFE's defaults (Layer A, Column Strip, widths 72 in each side),
                   one strip from grid A to grid D midway between grids 2 and 3, Enter, Escape.
- tendon-new.FDB:  Draw > Draw Tendons with the base's own property Tendon1 (Layer A, offsets 0, Straight Line), one
                   tendon from grid A to grid D midway between grids 3 and 4, Enter, Escape.
- slab-rebar.FDB:  Draw > Draw Slab Rebar with SAFE's defaults (Layer A, #5, A615Gr60, width 24 in each side,
                   vertical offset -2 in, Total Number Bars 4), one bar region from grid B to grid C midway between
                   grids 1 and 2, Enter, Escape.

Read back through SAFE 20.1's API (2026-12-20; copies opened, units lb-in-F, GetTableForDisplayArray):
- mass-source.FDB  "Mass Source Definition": MsSrc2, IsDefault=No, IncLateral=No, IncVertical=Yes, LumpMass=Yes,
                   SourceSelf=Yes, SourceAdded=Yes, SourceLoads=Yes, Dead x 1. MsSrc1 as in the base (default).
- joint-mass.FDB   "Joint Assignments - Additional Mass": joint 1, MassXY=0.125 lb-s2/in (= 1.5 lb-s2/ft), MassZ 0,
                   MMIX/MMIY/MMIZ 0. The base has no row in this table.
- punching-ow.FDB  "Concrete Slab Design Overwrites - Punching Shear - General": joint 1 LocationType=Interior (base:
                   Auto); CheckPunchingShear Program Determined, Perimeter Auto, EffDepthType Auto, OpeningDef Auto,
                   RebarType None, as in the base. 32 rows in both.
- strip-new.FDB    "Strip Object Connectivity": 9 rows (base 8); the new CSA1, points 37 to 54, widths 72/72/72/72 in,
                   AutoWiden No, Layer A.
- tendon-new.FDB   "Tendon Object Connectivity": tendon 1 (the base has none), points 37 to 54, X 0 to 864 in at
                   Y 720 in, 3 spans of 288 in, Reverse Parabola, DatumOffset -10, Layer A. SAFE gave it its own
                   default profile.
- slab-rebar.FDB   "Slab Rebar Object Geometry": 1 row (the base has none): X1 288, Y1 138, X2 575.956, Y2 143.026 in,
                   VertOffset -2, WidthLeft/Right 24, Layer A. The end clicks snapped to slightly different Y, so the
                   bar runs 5.03 in out of level over its 288 in length.

Seven more single changes in SAFE 20.1.0's own window (2026-12-21, Ahmed's ask on #784), each from
safe20-RC-PN-asis.FDB, then File > Save As. Values below as read back through SAFE's API in Ton-m-C (SetPresentUnits),
given in t, kg, m and cm; what was typed in the form is in the base's own units (kip-ft-F, lb-in for the form fields).

- slab-rebar-b.FDB:       Draw > Draw Slab Rebar, Slab Rebar Layer changed A -> B, the rest SAFE's defaults (#5,
                          A615Gr60, 24 in = 61 cm each side, offset -2 in = -5.08 cm, Total Number Bars 4), one region
                          grid B to grid C between grids 1 and 2. Read back: Layer=B, #5, Total Bars 4,
                          X 7.315 -> 14.629 m, Y 3.505 -> 3.633 m (same not-quite-level line as slab-rebar.FDB).
- slab-rebar-size.FDB:    as slab-rebar-b but Layer A and Rebar Size #5 -> #6. Read back: #6, Layer A, Total Bars 4.
- slab-rebar-spacing.FDB: as above, Layer A, #5, Specification Type Total Number Bars -> Max. Bar Spacing (SAFE's
                          default 12 in = 30.5 cm kept). Read back: BarNumType=Max Spacing, MaxSpacing 0.3048 m.
- area-mass.FDB:          Select > Labels > Shell Labels, shell 1 (the slab), Assign > Shell > Additional Mass, 1.5 in
                          the form's lb-s2/ft per ft2, Replace Existing Masses (default). Read back: shell 1
                          AddedMass 0.024 t-s2/m per m2 = 235.6 kg/m2. The base has no row.
- area-edge-release.FDB:  shell 1 selected, Assign > Shell > Edge Releases, Edge Releases Specified Edge-By-Edge,
                          Edge Number 1 (points 17, 18), Bending Moment About Edge (1) released, spring 0, OK. Read back:
                          EdgeNumber 1, PointLabels 17; 18, RBending=Yes, SBending=0, the other four No.
- tendon-2.FDB:           Draw > Draw Tendons as tendon-new.FDB (Tendon1, A to D at Y 18.288 m); tendon 1 selected
                          (Select > Labels > Tendon Labels); Assign > Tendon > Tendon Properties, Number of Strands 4
                          (the form opens showing 1 although the drawn tendon holds 2); Assign > Tendon Loads > Tendon
                          Loads, Jacking Stress 216000 -> 200000 psi (15,186 -> 14,061 kg/cm2), the rest as shown
                          (PT-TRANSFER, PT-FINAL, J-End). Read back: NumStrands 4, JackStress 140,614 t/m2
                          (tendon-new.FDB: 2 strands, 151,863 t/m2).
- tendon-loss.FDB:        tendon drawn and selected as above; Assign > Tendon Loads > Tendon Losses. SAFE's default
                          for a drawn tendon is Based on Fixed Stress Value (27000 / 13500 psi = 1,898 / 949 kg/cm2), not
                          a percentage. Changed to Based on Detailed Calculations with SAFE's own defaults kept:
                          curvature 0.15, wobble 0.012 /ft = 0.039 /m, anchorage slip 0.25 in = 0.635 cm, elastic
                          shortening 0, creep 5400 psi = 380 kg/cm2, shrinkage 5400 psi = 380 kg/cm2, relaxation
                          2700 psi = 190 kg/cm2. Read back: LossMethod=Detailed with those values; strands 2 and jacking
                          151,863 t/m2 as tendon-new.FDB.

First batch of Ahmed's one list on #784 (2026-12-22, section 1). SAFE 20.1.0's own window, each from
safe20-RC-PN-asis.FDB with the one change, no analysis, then File > Save As. Read back through SAFE's API in Ton-m-C.

- slab-rebar-widths.FDB:    Draw > Draw Slab Rebar, Width Right 24 -> 36 in, the rest SAFE's defaults, the same line as
                            slab-rebar.FDB (grid B to C). Read back: WidthLeft 0.6096 m, WidthRight 0.9144 m.
- slab-rebar-spacing-2.FDB: the same bar, Specification Type Max. Bar Spacing, 12 -> 8 in. Read back: BarNumType=Max
                            Spacing, MaxSpacing 0.2032 m, TotalBars 6 (not typed; slab-rebar-spacing.FDB at 12 in has 4).
- sec-steel-i.FDB:          Define > Section Properties > Frame Sections > Add New Property, the Steel I picture. Name
                            FSec1, A992Fy50, form defaults: depth 18, flanges 10 x 1 top and bottom, web 0.5, Fillet
                            Radius 0 in. OK, OK.
- sec-steel-i-fillet.FDB:   the same section, Fillet Radius 0.5 in. Read back: FilletRad 0.0127 m.
- sec-trapezoid.FDB:        Add New Property, Section Shape Concrete Trapezoid. FSec1, 4000Psi, defaults 36 / top 24 /
                            bottom 18 in, Column Section. OK, OK.
- sec-circle.FDB:           Add New Property, Section Shape Concrete Circle. FSec1, 4000Psi, default diameter 36 in,
                            Column Section (Beam Section is greyed). OK, OK.
- slab-stiff.FDB:           Define > Section Properties > Slab Sections > Add New Property. Slab2, 4000Psi, Shell-Thin,
                            Type Stiff, default thickness 8 in. OK, OK.
- slab-waffle.FDB:          the same form, Type Waffle, defaults: overall depth 8, slab thickness 4, stem 6 top and 6
                            bottom, rib spacing 36 and 36 in. OK, OK. The Type list: Slab, Drop, Stiff, Ribbed, Waffle,
                            Mat, Footing.
- punch-edge.FDB:           joint 1 (Select > Select > Labels > Joint Labels), Design > Concrete Slab/Beam Design >
                            View/Revise Slab Punching Check Overwrites, Location Type Edge 1 (the list: Auto, Interior,
                            Edge 1-4, Corner 1-4), the rest default. OK.
- punch-corner.FDB:         joint 1, the same form, Location Type Corner 1, the rest default. OK.
                            Read back: LocationType=Corner 1.
- punch-check-no.FDB:       joint 1, the same form, Check Punching Shear No, the rest default. OK.
                            Read back: the Punching Shear - General table has 31 rows instead of 32, joint 1's row is gone.
- punch-check-yes:          not in SAFE 20.1. The Check Punching Shear list has only Program Determined and No.
- punch-perimeter.FDB:      joint 1, the same form, Perimeter = Specified Perimeter (the list: Auto, Specified Perimeter,
                            Specified Support/Load Size), Specify..., the form's own 4 points accepted as they came:
                            (-12,-12), (12,-12), (12,12), (-12,12) in, radius 0, Segment Is Null No. OK, OK.
                            Read back: Perimeter=Specified Perimeter and 4 rows in Punching Shear - Perimeter.
- punch-reinf.FDB:          joint 1, the same form, Reinforcement Allowed = Rebar Ties (the list: No, Rebar Ties,
                            Stud Rails), Reinforcement Pattern Orthogonal (the list: Orthogonal, Radial), the values
                            the form filled in left as they came: Fy 50000 lb/in2, Diameter 0.5 in, Spacing 3 in. OK.
- slab-pref.FDB:            Design > Concrete Slab/Beam Design > View/Revise Preferences, Factors tab, Phi Shear
                            0.75 to 0.7. OK. Typing in the cell opened the CSI Calculator, 0.7 accepted there.
- slab-pref-code.FDB:       the same form, only Design Code ACI 318-19 to ACI 318-14. OK. With 318-14 the Factors tab
                            loses its row "Increase Flexural Rebar For Enhanced Concrete She...".
- slab-pref-cover.FDB:      the same form, Min. Cover for Slabs tab, Clear Cover Top 0.75 to 1. OK.
- cracking.FDB:             Analyze > Cracking Analysis Options, Tension Reinforcing 0.0018 to 0.0025. OK.
                            Read back: MinTenRat=0.0025.
- sec-trapezoid-2.FDB:      Define > Section Properties > Frame Sections, Add New Property, Concrete Trapezoid,
                            Depth 30, Width Top 24, Width Bottom 12 in, name FSec1, the rest default. OK, OK.
  Note on the three slab-pref files: pressing OK in the preferences form also changes the Concrete Frame Design
  Preferences row against the base: Design4BCCR No to Yes, SDC B to D, PhiCompSpir 0.75 to 0.65. In slab-pref.FDB
  its PhiShrTor is 0.7 as well.
- sec-trapezoid-3.FDB:      Frame Sections, Add New Property, Concrete Trapezoid, Depth 24, Width Top 20, Width Bottom 18
                            (left as it came), name FSec1. OK, OK. The form gave Display Color blue this time.
- sec-circle-2.FDB:         the same, Concrete Circle, Diameter 12 in. OK, OK.
- sec-steel-i-2.FDB:        the same, Steel I/Wide Flange (A992Fy50). The form came with Total Depth 18, Top Flange
                            10 x 1, Web 0.5, Bottom Flange 10 x 1, Fillet 0. Typed: Bottom Flange Width 14, Bottom Flange
                            Thickness 1.5. Modify/Show Notes: "field check", OK. OK, OK.
- slab-rebar-spacing-3.FDB: Draw > Slab Rebar, Specification Type Max. Bar Spacing, Max. Bar Spacing 7 in, the rest as
                            it came (#5, A615Gr60, widths 24 and 24, offset -2, layer A), two clicks in the B-C bay,
                            Enter, Esc. Read back: TotalBars=7 (48 in / 7 in), ends (7.3152, 3.5052) and
                            (14.6293, 3.6329) m, so the second click did not land at the same Y as the first.
- strip-layer.FDB:          strip CSA5 (Select > Select > Labels > Strip Labels), Design > Concrete Slab/Beam Design >
                            View/Revise Slab Flexural Design Overwrites > Strip Based, Strip Layer A to B. OK.
                            The Strip Layer list: None, A, B.
- strip-none-crossed:       not in SAFE 20.1. The Strip Design Type list has only Column Strip and Middle Strip.
                            (None is a choice of Strip Layer, not of Strip Design Type.)
- strip-rebar:              not possible on this model: the Rebar Material list offers only A615Gr60.
- tendon-layer-b.FDB:       Draw > Tendons, Tendon Layer B in Properties of Object (the list: Other, A, B), the rest as
                            it came (Tendon1, offsets 0, Straight Line), two clicks from grid A to grid D, Enter, Esc.
- last-values-1.FDB:        six changes on RC-PN in SAFE's own window, no run (Ahmed's list on #784, 23 December):
                            1. DROP: Concrete Rectangular 36 x 24 (as it came), Drop Panel/Column Capital Dimensions, only
                               Include Automatic Drop Panel Over Column: 2-Axis 101, 3-Axis 103, Slab Property COL.
                            2. CAP: the same section, only Include Automatic Column Capital: 41, 43, Height 13.
                            3. TEE1: Concrete Tee, sizes as they came, Beam Section, Design Property Data: Flange Dimensions
                               User Specified, Flange Width 47, Slab depth 7. TEE2: Automatic from Slab Property.
                            4. Load case CRACK: Nonlinear Static, Dead x 1, Floor Cracking Analysis: Cracked (Long Term),
                               parameters from Material Properties, Age 777, Aging Coefficient 0.77, Tolerance 0.006,
                               Maximum Iterations 33.
                            5. Draw > Draw Beam/Column/Brace Objects > Draw Beam/Column/Brace, TEE1, near B2 to near C2.
                               It is frame 17, from (282, 288) to (570, 288): each end is 6 in left of the column centre.
                               Design > Concrete Slab/Beam Design > View/Revise Beam Design Overwrites: Specified to Center
                               of Steel, Top Cover 2.1, Bottom Cover 2.3, Reduced Live Load Factor 0.83, Ignore PT ticked.
                            6. Analyze > Advanced Modeling Options: only Add Rigid Diaphragm Constraint ticked.
- last-values-2.FDB:        file 1 plus Ignore Vertical Offsets in Non P/T Models ticked in the same form.
- safe20-not-proven-saved.FDB: Ahmed's safe20-not-proven.FDB opened in SAFE 20.1.0 and saved under this name, nothing
                            changed, no run. Done through SAFE's API (OpenFile, File.Save, both 0), not File > Save As.
- safe20-sections-l-tee.FDB: three concrete frame sections on RC-PN, made through SAFE 20.1's API with SAFE hidden, not in
                            its window; saved with File.Save, no run. All 4000Psi, 30 x 30, flange 8, web 8 and 8 in.
                            L-none: SetConcreteL, both mirrors off. L-m2: SetConcreteL, only MirrorAbout2 on.
                            T-m3: SetConcreteTee, MirrorAbout3 on. SAFE made all three with DesignType=Column.
                            L-default (the form with nothing changed) is not in this file; it needs SAFE's own form.
