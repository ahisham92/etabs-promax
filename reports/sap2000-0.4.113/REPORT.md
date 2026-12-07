# SAP2000 every-command test on 0.4.113 (main 0492dbcb), 2026-12-06 22:55 to 2026-12-07 ~00:20 UTC
Models: pile P01.sdb, D19011 S00-26.sdb. Every check is WRITTEN or FAILED.

| Part | Checks | Written | Failed |
| --- | --- | --- | --- |
| Buttons, pile | 100 | 88 | 12 |
| Buttons, D19011 | 103 | 93 | 10 |
| Field steps, pile | 143 | 85 | 58 |
| Field steps, D19011 | 124 | 64 | 60 |
| Total | 470 | 330 | 140 |

## Distinct product bugs (116 failures)
1. set_lateral_load (seismic/wind code loads) silently dropped: 54 (24 pile, 30 D19011).
2. define_table_rows not written: linear link (dropped), rubber isolator, damper, frequency-dependent link, frame hinge (4 tables), joint pattern, solid property, plate shell section: 30 (15 each).
3. assign_sap_loads not written: joint ground displacement, frame gravity load, frame point moment: 6.
4. define_work_plane silently dropped: 4.
5. define_frame_section: TIME DEPENDENT row only in the Engine: 2.
6. define_rebar_size and import_tables_excel on the pile: diaphragm D1_CPM-ROOF joint assignments lost on read-back: 2.
7. relabel_objects silently dropped (pile field step): 1.
8. export_tables_excel: not every table goes to the workbook: 2.
9. save_model_s2k: the export check sees 0 frames and 0 areas: 2.
10. open_model_file right after a save: refused as "changed by someone else": 2.
11. define_lane not written (button, both models): 2.
12. draw_sap_object link after define_link: "no link property yet": 2.
13. add_links, quick_area_around_point, set_curve answer "ETABS's own" on SAP2000 (needs a PC check of what SAP2000 26.3 has): 6.
14. replace_floors on the pile picks frame 62 where floor 62 is meant (same label): 1.

## Noted gap (Ahmed 2026-12-06)
- Parabola and sloping tendons stay refused by name. The tendon-profile button call failed on its own arguments, so it did not reach the gap.

## Test-side failures, not product bugs (24)
- File commands that change nothing counted as checks: set_model_program, save_model, save_model_as, open_model_file (13 field steps).
- Inputs that do not fit: align_joints and merge_joints on the pile, relabel_objects buttons, tendon profile args (seg_types), user mesh slabs without a section (9 buttons).
- SAP2000 has no dimension lines or wall openings (hidden on SAP2000): 3 buttons.
