Request 17 (U01-U06), ETABS 23.2 on Ahmed's PC, 2026-12-06 ~11:50 UTC.
Base: copy of etabs-saves/run-copy/T02-steel-sections.EDB (saved as U00-work), units kN_m_C.
Each step: CancelTableEditing, GetTableForEditingArray, SetTableForEditingArray (all rows), ApplyEditedTables(true),
then File.Save(new path) + ExportFile .e2k. U01-U05 chain; U06 starts again from U04.

U01-mat-damping   "Material Properties - Damping Parameters" CPM-S355 ModalRatio 0.02
                  Set 0, Apply 0, 8/8 rows. Read back: CPM-S355|0.02|0|0
U02-mat-notes     "Material Properties - General" CPM-S355 Notes "CPM field test steel"
                  Set 0, Apply 0, 8/8 rows. Read back shows the notes.
U03-steel-fillet  "Frame Section Property Definitions - Steel I/Wide Flange" CPM-W FilletRad 0.012
                  1/1 row; read back 0.012. Checked: 37 frame sections remain (CPM-PIPE kept), 8 materials, steel data intact.
U04-steel-color-notes  same table, CPM-W Color Cyan (ALREADY Cyan in T02), Notes "field check".
                  Read back: ...|Cyan|01c95197...|field check
U05-deck-notes    "Deck Property Definitions": CPM-DECK copy of Deck1, Notes "field test".
                  NOTE: Deck1's deck material is "FY 550", not "C 50MPa" as the request said; the copy keeps FY 550.
                  Read back (4 rows): CPM-DECK|Filled|C 50MPa|FY 550|0.0875|0.075|0.175|0.125|0.3|0.001|0.1101246|0.019|0.15|400000|1x10|Blue|96350b20-ab0a-42d2-bf26-8d1c1f472f03|field test
                  (ETABS gave the new row a GUID; Apply's own log line was lost when the job was stopped, read back is good.)
U06-deck-nonotes  from U04: same CPM-DECK row, Notes blank. Apply done; call hit the 90 s stop, then saved separately:
                  File.Save 0, ExportFile 0. Read back: ...|Blue|0bdef48b-d6ef-4b67-b6ce-363d1339ea11| (empty notes)
Exports are .e2k (ETABS also wrote .$et for U01-U05 on the PC; not copied).
