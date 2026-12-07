# ETABS every-command test on release 0.4.113 (main 0492dbcb), 2026-12-07

Each check ended WRITTEN or FAILED. FAILED covers a refusal, a silent drop (the Engine model changed but nothing was written into the .EDB) and a failed field check. Reinforcement detailing is skipped. Rows marked OTHER PROGRAM (Modeler work planes, the target program, SAP2000/SAFE data) are not counted.

| Model | Command saves + exports | Option cases | Total |
| --- | --- | --- | --- |
| Run copy | 331 written, 29 failed | 35 written, 55 failed | 366 written, 84 failed (450) |
| Small sample 00-base | 348 written, 28 failed | 1 written, 90 failed | 349 written, 118 failed (467) |
| Both | | | 715 written, 202 failed (917) |

On the small sample, about 60 option cases failed for one cause (bug 1).

## Distinct bugs (38)

1. A save made while the model is shown in other display units (kN, m on an N, mm file) fails its read-back on materials (small: about 60 option cases).
2. Links (add, assign, reverse, divide, delete) are not written.
3. Dimension lines are not written.
4. Reference planes, reference points and developed elevations are not written. A general reference line is dropped silently.
5. Curved beams, floor edges and walls (set_curve) are not written.
6. User mesh (merge, explode, remove) is not written.
7. Live load reduction (None, Code, User, Stories, Curves) is dropped silently.
8. Steel connection preferences are dropped silently.
9. A new or changed mass source is not written.
10. Multistory spandrel, pier rename and delete, and section cut at a user location and its delete are not written.
11. Story changes (rename, master, similar, splice, colour) are not written.
12. frame_section_to_sd (copy and convert) is not written.
13. Groups: removing or replacing members, and a group made with its objects in the same save (wall stack), are not written.
14. Wall stack: a wall over an existing wall bay, or a label another bay has, is refused.
15. Null areas (cladding) on new corner joints are not written.
16. A diaphragm on joints is refused when the diaphragm is defined in the same save.
17. A quick area with section None is refused.
18. reverse_frames refuses a beam that carries a load along it. Reversing areas is dropped silently (run copy) or fails (small).
19. Reshaping a floor corner is dropped silently, reshaping a wall end fails its read-back, align_joints is dropped silently, and replicate_objects fails its read-back.
20. Pasting joint loads onto a joint that already has a load is not written.
21. convert_combo_to_nonlinear fails its read-back on floor areas (run copy).
22. set_program_form: changes to active DOF and tolerance are not written, and display colours are dropped silently.
23. Punching shear overwrites are not written.
24. set_load_cases_to_run, set_supports, delete_definition and define_grids are dropped silently (run copy).
25. relabel_objects is refused: after the relabel, frame label B38 is on two bays.
26. define_frame_rebar: the floor meshing option on new joints is not written.
27. import_tables_excel changes coordinates in the last digit (-100.18584999999999 becomes -100.18585).
28. merge_joints is dropped silently (small), and its check finds no joint 20956 (run copy).
29. define_table_rows: notional load and response spectrum case rows are dropped silently (small).
30. define_rebar_size: a new floor takes label F1, which another bay already has (small).
31. A nonprismatic section in a model in mm is not written (small).
32. A concrete beam LLRF overwrite is refused because there is no design record to copy (small).
33. Shell edge releases and joint panel zones are dropped silently (small).
34. A strip that a beam crosses is refused (small).
35. A delete in a model with design optimization targets is refused (small).
36. Field checks: define_material_data steel rows, beam hinges not shown, added mass not kept, set_slab_line_release accepts a null line on a beam, extra_definitions list, find_instabilities floating objects, model_quantities column count, compare_snapshots snapshot missing.
37. Run copy: the cable, tendon, links and solid step finds no bay of four joints with four above them.
38. Small option knock-ons from bug 1: no combination, load set or wall for later cases (wall openings, reverse areas, load paste index errors).

Raw rows: run-copy/ and small/ in this folder.
