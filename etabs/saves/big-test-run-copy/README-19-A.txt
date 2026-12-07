Request 19 (A09-A11, "assignment rows"), ETABS 23.2, 2026-12-06 ~12:10 UTC. Each on a fresh copy of models/run-copy.EDB,
SetPresentUnits(6), API only (no table Apply), File.Save (ETABS writes the .$et itself). F32 @ LVL 02-TOC = area 2, D600,
slab material C 35MPa. (File named README-19-A because README-19.txt is the big-test thread's R38-R39.)

A09-area-material-overwrite: GetMaterialOverwrite before 'None'; SetMaterialOverwrite("2","C 50MPa",0) = 0; after 'C 50MPa'.
A10-area-local-axis-30: GetLocalAxes before 60 (already set in the run copy); SetLocalAxes("2",30,0) = 0; after 30, advanced False.
A11-auto-edge-constraint-no-api: GetEdgeConstraint before True; SetEdgeConstraint("2",false,0) = 0; after False.
All saves 0. .EDB sizes ~5.22 MB (API-only saves, no re-mesh).
