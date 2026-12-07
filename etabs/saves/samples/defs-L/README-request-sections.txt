Capture request (sections), 2026-12-05, for the .EDB writer (EdbSave). ETABS 23.2, units kN_m_C.
Start each item from a fresh copy of samples/edits/00-base.EDB. After each: File.Save, ExportFile .e2k, and a README
with the steps, return codes and the read-back (the item's database table rows, full precision). One option changed per item.

Why: solid properties, cable sections and SAP2000's "Area Section Properties" are SAP2000-only tables (ETABS 23.2 lists
none of them; the Engine never puts them in an ETABS model, ProgramOptions.HasDefinitionTable). ETABS's own area-section
tables the Engine keeps only as rows (DefineTables) have no ETABS save to learn the record from: layered slab and wall
properties and the wall auto select list. Slab (Slab/Drop/Ribbed, ShellThin/Thick), wall and deck properties are written
already (H11-H13, H20).

Table route as I08 (DatabaseTables SetTableForEditingArray + ApplyEditedTables), one table per item:
L10-slab-layered: 'Slab Property Definitions' add CPM-LAY1 (Modeling Type Layered, 4000Psi) and
  'Slab Property Definitions - Layers' two rows: Layer1 Distance 0 Thickness 0.2 Shell Material 4000Psi Angle 0
  Behavior Nonlinear (S11/S22/S12 Nonlinear), NumIntPts 2; Layer2 Distance 0.05 Thickness 0.002 Material A615Gr60
  Angle 0 S11 Nonlinear S22 Inactive S12 Inactive, NumIntPts 1. If the table route refuses, use Define > Slab
  Properties > Modify/Show Layer Definition instead and say so.
L11-slab-layered-angle: as L10 with Layer2 Material Angle 90 (one value changed).
L12-wall-layered: as L10 for 'Wall Property Definitions - Specified' CPM-LAYW + 'Wall Property Definitions - Layers'.
L13-wall-autoselect: 'Wall Property Definitions - Auto Select List' CPM-WAS with Included Property Wall1 and one other
  wall property of 00-base (or a new CPM-W250 0.25 m 4000Psi wall made first, saved as its own file L13a), Starting
  Property Wall1.
Read back each: the tables above plus 'Area Section Property Summary' if listed.
