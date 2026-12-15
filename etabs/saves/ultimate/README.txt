ETABS 20.0.0 saves (Ultimate C licence, by GetProgramInfo) on Ehab's PC, 2026-12-14, for #802.

How each was made: ETABS 20 started through its API, File.OpenFile on etabs/saves/samples/edits/00-base.e2k
(branch claude/project-thread-rhfg2i; N, mm, C), one change through the program's own tables (ApplyEditedTables,
0 errors, the row read back), then File.Save. A fresh import for each file. Point 23 is label 5 at Story2 there.

U1a-connection-type.EDB  Frame Assignments - Moment Frame Beam Connection Type: beam B1 at Story1 (unique name 10,
                         section BM300x500): a row added (the table had none): Type Reduced Beam Section, ConnLoc I-End Only,
                         RBSOption Program Default.
U2a-punching-edge.EDB    Concrete Slab Design Overwrites - Punching Shear - General, point 23: LocationType Auto -> Edge 1.
U2b-punching-user.EDB    Same table, point 23: Perimeter Auto -> Specified Perimeter, with 4 rows in
                         ... - Perimeter: (-400,-400) (400,-400) (400,400) (-400,400) mm, Radius 0, IsNull No.
U2c-punching-studs.EDB   Same table, point 23: RebarType None -> Stud Rails, Orthogonal, RebarFy 345, RebarDia 10,
                         RebarSpacing 100 (N, mm). Note: ETABS 20's own field descriptions swap these two
                         (RebarFy says "effective diameter", RebarDia says "yield stress"); the values went in by field
                         name and read back as written.

Not made:
- .e2k exports: the API's File.ExportFile is not in ETABS 20.0.0 (field test of main 8db3a65), and the PC was locked,
  so the menu export could not be used. Export them with File > Export > ETABS .e2k when needed.
- U1b (what the Design menu shows for steel connections): needs the window; the PC was locked. ETABS 20.0.0's table
  list has no Steel Connection Design preferences table.
- U3 one-joint link: link property CPM-K2 (Linear, U1 1000 N/mm) was made (SetLinear 0), but LinkObj.AddByPoint at
  point 14 (label 5, Story1) answered 1 with IsSingleJoint true (point 2 '' and '14'), and the Link Object Connectivity
  table import read 0 of 1 records (1 error). No link, so no file.

.e2k files beside each .EDB (2026-12-15): exported by ETABS Ultimate C 20.0.0 itself, File > Export > ETABS .e2k Text File, units N-mm-C.
The first line names the path on Ehab's PC where the export was written.
