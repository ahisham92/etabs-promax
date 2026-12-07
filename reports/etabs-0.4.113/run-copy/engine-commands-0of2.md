# Engine commands saved into the run copy's .EDB

| Tool | Outcome | Detail |
| --- | --- | --- |
| new_model | run copy | the run copy read in place of a new model |
| add_concrete | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB, and its analysis results cleared as ETABS does when a model is unlocked (44.1 s) |
| add_section | WRITTEN | Saved 4 change(s) into cpm-edbsave-commands-0.EDB (28.6 s) |
| add_section | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (28.7 s) |
| add_grids | WRITTEN | Saved 3 change(s) into cpm-edbsave-commands-0.EDB (28.3 s) |
| add_beams | WRITTEN | Saved 8 change(s) into cpm-edbsave-commands-0.EDB (28.4 s) |
| add_walls | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB, and its analysis results cleared as ETABS does when a model is unlocked (28.8 s) |
| set_section | WRITTEN | Saved 5 change(s) into cpm-edbsave-commands-0.EDB (28.6 s) |
| set_supports | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (28.0 s) |
| set_supports | FAILED | silent drop: the Engine model changed but nothing was written into the .EDB:  (15.9 s) |
| set_loads | WRITTEN | Saved 6 change(s) into cpm-edbsave-commands-0.EDB (29.2 s) |
| add_combination | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (28.8 s) |
| set_model_program | OTHER PROGRAM | changes only what the Modeler or SAP2000/SAFE hold (work planes, target program, SAP2000/SAFE extras), not ETABS data: tested in that program's run |
| set_model_program | OTHER PROGRAM | changes only what the Modeler or SAP2000/SAFE hold (work planes, target program, SAP2000/SAFE extras), not ETABS data: tested in that program's run |
| define_grids | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (29.4 s) |
| define_material | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (28.7 s) |
| define_frame_section | WRITTEN | Saved 4 change(s) into cpm-edbsave-commands-0.EDB (28.1 s) |
| define_shell_section | WRITTEN | Saved 4 change(s) into cpm-edbsave-commands-0.EDB (29.1 s) |
| define_load_pattern | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (28.9 s) |
| define_combination | WRITTEN | Saved 4 change(s) into cpm-edbsave-commands-0.EDB (28.8 s) |
| define_work_plane | OTHER PROGRAM | changes only what the Modeler or SAP2000/SAFE hold (work planes, target program, SAP2000/SAFE extras), not ETABS data: tested in that program's run |
| define_work_plane | OTHER PROGRAM | changes only what the Modeler or SAP2000/SAFE hold (work planes, target program, SAP2000/SAFE extras), not ETABS data: tested in that program's run |
| delete_definition | FAILED | silent drop: the Engine model changed but nothing was written into the .EDB:  (15.3 s) |
| delete_definition | WRITTEN | Saved 3 change(s) into cpm-edbsave-commands-0.EDB (28.2 s) |
| delete_definition | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (27.6 s) |
| delete_definition | OTHER PROGRAM | changes only what the Modeler or SAP2000/SAFE hold (work planes, target program, SAP2000/SAFE extras), not ETABS data: tested in that program's run |
| add_braces | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (27.5 s) |
| replicate_objects | WRITTEN | Saved 7 change(s) into cpm-edbsave-commands-0.EDB (30.7 s) |
| divide_frames | WRITTEN | Saved 10 change(s) into cpm-edbsave-commands-0.EDB (31.0 s) |
| join_frames | WRITTEN | Saved 6 change(s) into cpm-edbsave-commands-0.EDB (33.1 s) |
| align_joints | FAILED | silent drop: the Engine model changed but nothing was written into the .EDB: "name": "20953", / "x": 6.5, / "pointI": "20953", (14.7 s) |
| replicate_objects | FAILED | refused: Not saved into cpm-edbsave-commands-0.EDB: read back: only in the Engine: POINT "20953" 6.5 -322.2256; read back: only in the Engine: LINE "B667" BEAM "20953" "20951" 0; read back: only in the file: LINE "B667" BEAM "20951" "20949" 0. |
| tool merge_joints, Edit > Merge Joints | FAILED | check: ToolInputException: There is no joint 20956. |
| add_template | WRITTEN | Saved 32 change(s) into cpm-edbsave-commands-0.EDB (29.8 s) |
| add_template | WRITTEN | Saved 31 change(s) into cpm-edbsave-commands-0.EDB, and its analysis results cleared as ETABS does when a model is unlocked (28.2 s) |
| add_wall_openings | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB, and its analysis results cleared as ETABS does when a model is unlocked (28.7 s) |
| relabel_objects | FAILED | refused: Not saved into cpm-edbsave-commands-0.EDB: relabel 697 frames and 438 areas: Not changed without the program: frame label B38 on two bays after the relabel.; label 2 new objects with the labels the relabel freed: Not changed without the program: area label W260 on two bays after the relabel.. |
| add_areas_by_points | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (29.2 s) |
| define_frame_rebar | FAILED | refused: Not saved into cpm-edbsave-commands-0.EDB: joint 726 at LVL 02-TOC: floor meshing option (a joint the file has not got yet) is not written into the .EDB by the Engine yet; joint 725 at LVL 02-TOC: floor meshing option (a joint the file has not got yet) is not written into the .EDB by the Engine yet; joint 724 at LVL 02-TOC: floor meshing option (a joint the file has not got yet) is not written into the .EDB by the Engine yet; joint 723 at LVL 02-TOC: floor meshing option (a joint the file has not got yet) is not written into the .EDB by the Engine yet. |
| tool import_tables_excel reads the workbook back into the same model | FAILED | check: FieldCheckException: the workbook read back did not give the same model: "x": -100.18584999999999, became "x": -100.18585,, near "name": "20991", "x": -144.83585, "y": -60, "below": 0, "extra": [] }, { "name": "20992", |
| export_e2k (read back) | WRITTEN | the model's .e2k read back gives the same .e2k |
| set_lateral_load | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (31.4 s) |
| set_lateral_load | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB (30.7 s) |
| set_lateral_load | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB (29.1 s) |
| set_lateral_load | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB (29.6 s) |
| set_lateral_load | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB (28.3 s) |
| set_lateral_load | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB (29.0 s) |
| set_lateral_load | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB (28.5 s) |
| set_lateral_load | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB (29.7 s) |
| set_lateral_load | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (30.9 s) |
| set_lateral_load | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB (30.1 s) |
| set_lateral_load | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB (31.0 s) |
| set_lateral_load | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB (30.9 s) |
| set_lateral_load | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB (29.6 s) |
| set_lateral_load | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB (29.7 s) |
| set_lateral_load | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB (29.4 s) |
| set_lateral_load | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB (28.4 s) |
| set_lateral_load | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB (29.2 s) |
| set_lateral_load | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB (29.3 s) |
| set_lateral_load | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB (29.3 s) |
| set_lateral_load | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB (29.2 s) |
| set_lateral_load | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB (28.5 s) |
| set_lateral_load | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB (28.1 s) |
| set_lateral_load | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB (27.5 s) |
| set_lateral_load | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB (27.7 s) |
| set_lateral_load | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB (27.9 s) |
| set_lateral_load | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB (27.6 s) |
| set_lateral_load | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB (27.6 s) |
| set_lateral_load | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB (28.7 s) |
| set_lateral_load | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB (27.6 s) |
| set_lateral_load | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB (28.2 s) |
| delete_definition | WRITTEN | Saved 3 change(s) into cpm-edbsave-commands-0.EDB (28.3 s) |
| delete_definition | WRITTEN | Saved 3 change(s) into cpm-edbsave-commands-0.EDB (28.6 s) |
| define_function | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (27.6 s) |
| define_function | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (28.3 s) |
| define_function | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (28.7 s) |
| define_function | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (28.8 s) |
| define_load_case | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (29.6 s) |
| define_load_case | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (28.4 s) |
| define_pdelta | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (28.5 s) |
| set_load_cases_to_run | FAILED | silent drop: the Engine model changed but nothing was written into the .EDB:  (15.5 s) |
| assign_object_loads | WRITTEN | Saved 3 change(s) into cpm-edbsave-commands-0.EDB (28.6 s) |
| assign_shell_load_set | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (29.8 s) |
| define_material_data | WRITTEN | Saved 4 change(s) into cpm-edbsave-commands-0.EDB (32.1 s) |
| tool define_material_data | FAILED | check: FieldCheckException: CPM-S355 is not a steel with its table rows in the model |
| define_frame_shape | WRITTEN | Saved 5 change(s) into cpm-edbsave-commands-0.EDB (32.5 s) |
| define_frame_shape | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (28.5 s) |
| frame_section_to_sd | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (30.0 s) |
| add_load_pattern | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (29.3 s) |
| add_load_pattern | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (29.4 s) |
| define_load_case | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (29.8 s) |
| define_table_rows | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (28.8 s) |
| define_table_rows | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (30.5 s) |
| define_table_rows | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB (29.6 s) |
| define_table_rows | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB (29.7 s) |
| define_combination | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (28.6 s) |
| define_e2k_item | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (29.5 s) |
| define_combination | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (31.8 s) |
| define_e2k_item | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (30.7 s) |
| define_e2k_item | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (30.9 s) |
| set_live_load_reduction | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB (30.9 s) |
| set_live_load_reduction | FAILED | silent drop: the Engine model changed but nothing was written into the .EDB: "Method": "Code", / "Code": "ASCE7-10", / "DefaultMin": "Yes", (16.5 s) |
| define_table_rows | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB (44.6 s) |
| define_table_rows | WRITTEN | Saved 1 change(s) into cpm-edbsave-commands-0.EDB (45.8 s) |
| define_shell_type | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (45.9 s) |
| define_deck | WRITTEN | Saved 4 change(s) into cpm-edbsave-commands-0.EDB (47.4 s) |
| set_program_form | FAILED | refused: Not saved into cpm-edbsave-commands-0.EDB: a change to the Analysis Options - Active Degrees of Freedom rows (Yes) is not written into the .EDB by the Engine yet. |
| set_program_form | FAILED | refused: Not saved into cpm-edbsave-commands-0.EDB: a change to the Preferences - Tolerance rows (0.0013) is not written into the .EDB by the Engine yet. |
| set_program_form | FAILED | silent drop: the Engine model changed but nothing was written into the .EDB: "definitionTables": {}, (16.5 s) |
| define_spring | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (31.9 s) |
| assign_frame_data | WRITTEN | Saved 3 change(s) into cpm-edbsave-commands-0.EDB (29.8 s) |
| assign_frame_data | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (37.6 s) |
| assign_frame_data | WRITTEN | Saved 3 change(s) into cpm-edbsave-commands-0.EDB (40.9 s) |
| tool property_definitions, the beam's hinges | FAILED | check: FieldCheckException: the beam does not show its 3 hinges: [{"object":"B608@LVL 03-TOC","kind":"frame","section":"dummy","release_i":["M3"],"release_j":["M3"],"partial_fixity":{"M3I":5000,"M3J":5000},"angle":0,"cardinal":8,"offset_i":0,"offset_j":0,"rigid_zone":0,"modifiers":{"AMOD":1,"A2MOD":1,"A3MO... |
| assign_shell_data | WRITTEN | Saved 4 change(s) into cpm-edbsave-commands-0.EDB (41.5 s) |
| assign_shell_data | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (43.8 s) |
| assign_joint_data | WRITTEN | Saved 3 change(s) into cpm-edbsave-commands-0.EDB (41.2 s) |
| define_link | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (41.2 s) |
| assign_diaphragm_data | WRITTEN | Saved 3 change(s) into cpm-edbsave-commands-0.EDB (39.8 s) |
| assign_pier_spandrel_data | WRITTEN | Saved 3 change(s) into cpm-edbsave-commands-0.EDB (41.0 s) |
| define_group | WRITTEN | Saved 4 change(s) into cpm-edbsave-commands-0.EDB (41.8 s) |
| define_section_cut | WRITTEN | Saved 3 change(s) into cpm-edbsave-commands-0.EDB (43.4 s) |
| define_constraint | OTHER PROGRAM | changes only what the Modeler or SAP2000/SAFE hold (work planes, target program, SAP2000/SAFE extras), not ETABS data: tested in that program's run |
| define_constraint | OTHER PROGRAM | changes only what the Modeler or SAP2000/SAFE hold (work planes, target program, SAP2000/SAFE extras), not ETABS data: tested in that program's run |
| assign_joint_constraint | OTHER PROGRAM | changes only what the Modeler or SAP2000/SAFE hold (work planes, target program, SAP2000/SAFE extras), not ETABS data: tested in that program's run |
| define_lane | OTHER PROGRAM | changes only what the Modeler or SAP2000/SAFE hold (work planes, target program, SAP2000/SAFE extras), not ETABS data: tested in that program's run |
| define_vehicle | OTHER PROGRAM | changes only what the Modeler or SAP2000/SAFE hold (work planes, target program, SAP2000/SAFE extras), not ETABS data: tested in that program's run |
| define_vehicle | OTHER PROGRAM | changes only what the Modeler or SAP2000/SAFE hold (work planes, target program, SAP2000/SAFE extras), not ETABS data: tested in that program's run |
| define_vehicle_class | OTHER PROGRAM | changes only what the Modeler or SAP2000/SAFE hold (work planes, target program, SAP2000/SAFE extras), not ETABS data: tested in that program's run |
| define_moving_case | OTHER PROGRAM | changes only what the Modeler or SAP2000/SAFE hold (work planes, target program, SAP2000/SAFE extras), not ETABS data: tested in that program's run |
| set_model_program | OTHER PROGRAM | changes only what the Modeler or SAP2000/SAFE hold (work planes, target program, SAP2000/SAFE extras), not ETABS data: tested in that program's run |
| define_strip | WRITTEN | Saved 2 change(s) into cpm-edbsave-commands-0.EDB (41.2 s) |
| define_tendon_section | WRITTEN | Saved 3 change(s) into cpm-edbsave-commands-0.EDB (39.8 s) |
| add_load_pattern | WRITTEN | Saved 3 change(s) into cpm-edbsave-commands-0.EDB (39.9 s) |
| define_hyperstatic_case | WRITTEN | Saved 3 change(s) into cpm-edbsave-commands-0.EDB (41.1 s) |
| set_punching_overwrite | FAILED | refused: Not saved into cpm-edbsave-commands-0.EDB: the Engine's line PUNCHINGSHEAROVERWRITES "20996" "CPM-Roof" CHECK "Program Determined" LOCTYPE "Edge" PERIMETER "User Perimeter" EFFDEPTH "Auto" REINFTYPE "Stud Rails" REINFPAT "Radial" REINFFY 420000 REINFDIA 0.01 REINFSPCG 0.08 is not written into the .EDB yet; the Engine's line PUNCHINGSHEARPERIMETER "20996" "CPM-Roof" POINTNUM 1 X -0.3 Y -0.3 RADIUS 0 ISNULL "No" is not written into the .EDB yet; the Engine's line PUNCHINGSHEARPERIMETER "20996" "CPM-Roof" POINTNUM 2 X 0.3 Y -0.3 RADIUS 0 ISNULL "No" is not written into the .EDB yet; the Engine's line PUNCHINGSHEARPERIMETER "20996" "CPM-Roof" POINTNUM 3 X 0.3 Y 0.3 RADIUS 0 ISNULL "No" is not written into the .EDB yet; the Engine's line PUNCHINGSHEARPERIMETER "20996" "CPM-Roof" POINTNUM 4 X -0.3 Y 0.3 RADIUS 0 ISNULL "No" is not written into the .EDB yet. |
| set_slab_line_release | WRITTEN | Saved 3 change(s) into cpm-edbsave-commands-0.EDB (31.4 s) |
| tool set_slab_line_release says no to a null line on top of a beam | FAILED | check: FieldCheckException: it should have refused, and went through |
| define_material_data | WRITTEN | Saved 4 change(s) into cpm-edbsave-commands-0.EDB (30.9 s) |
| tool extra_definitions | FAILED | check: FieldCheckException: not all listed: {"constraint_types":["Body","Diaphragm","Plate","Rod","Beam","Equal","Local","Weld","Line"],"axes":["X","Y","Z","Auto"],"global_dofs":["UX","UY","UZ","RX","RY","RZ"],"local_dofs":["U1","U2","U3","R1","R2","R3"],"standard_vehicles":["HL-93K","HL-93M","HL-93S","HS2... |
| tool find_instabilities | FAILED | check: FieldCheckException: the model the test built should have no instability, and the stiffness check should run: [{"level":"error","check":"floating","message":"A part of the model (8 object(s): C376 on CPM-Roof, B661 on CPM-Roof, F695 on CPM-Roof, C377 on CPM-Roof, C378 on CPM-Roof, B659 on CPM-Roof a... |
| define_table_rows | WRITTEN | Saved 3 change(s) into cpm-edbsave-commands-0.EDB (32.8 s) |
| define_table_rows | WRITTEN | Saved 4 change(s) into cpm-edbsave-commands-0.EDB (31.1 s) |
| define_table_rows | WRITTEN | Saved 4 change(s) into cpm-edbsave-commands-0.EDB (31.3 s) |
| define_table_rows | WRITTEN | Saved 4 change(s) into cpm-edbsave-commands-0.EDB (30.7 s) |
| define_table_rows | WRITTEN | Saved 4 change(s) into cpm-edbsave-commands-0.EDB (31.4 s) |
| define_table_rows | WRITTEN | Saved 4 change(s) into cpm-edbsave-commands-0.EDB (33.1 s) |
| define_table_rows | WRITTEN | Saved 4 change(s) into cpm-edbsave-commands-0.EDB (32.0 s) |
| define_table_rows | WRITTEN | Saved 3 change(s) into cpm-edbsave-commands-0.EDB (30.3 s) |
| define_table_rows | WRITTEN | Saved 4 change(s) into cpm-edbsave-commands-0.EDB (30.1 s) |
| define_table_rows | WRITTEN | Saved 4 change(s) into cpm-edbsave-commands-0.EDB (29.5 s) |
| define_table_rows | WRITTEN | Saved 4 change(s) into cpm-edbsave-commands-0.EDB (30.3 s) |
| set_model_program | OTHER PROGRAM | changes only what the Modeler or SAP2000/SAFE hold (work planes, target program, SAP2000/SAFE extras), not ETABS data: tested in that program's run |
| define_table_rows | WRITTEN |  (0.0 s) |
| define_table_rows | WRITTEN |  (0.0 s) |
| define_table_rows | WRITTEN |  (0.0 s) |
| define_table_rows | WRITTEN |  (0.0 s) |
| set_model_program | OTHER PROGRAM | changes only what the Modeler or SAP2000/SAFE hold (work planes, target program, SAP2000/SAFE extras), not ETABS data: tested in that program's run |
| set_model_program | OTHER PROGRAM | changes only what the Modeler or SAP2000/SAFE hold (work planes, target program, SAP2000/SAFE extras), not ETABS data: tested in that program's run |
| define_table_rows | WRITTEN |  (0.0 s) |
| define_table_rows | WRITTEN |  (0.0 s) |
| define_table_rows | WRITTEN |  (0.0 s) |
| define_table_rows | WRITTEN |  (0.0 s) |
| define_table_rows | WRITTEN |  (0.0 s) |
| define_table_rows | WRITTEN |  (0.0 s) |
| define_table_rows | WRITTEN |  (0.0 s) |
| define_load_pattern | WRITTEN |  (0.0 s) |
| assign_sap_loads | WRITTEN |  (0.0 s) |
| assign_sap_loads | WRITTEN |  (0.0 s) |
| assign_sap_loads | WRITTEN |  (0.0 s) |
| assign_sap_loads | WRITTEN |  (0.0 s) |
| assign_sap_loads | WRITTEN |  (0.0 s) |
| assign_sap_loads | WRITTEN |  (0.0 s) |
| assign_sap_loads | WRITTEN |  (0.0 s) |
| assign_shell_data | WRITTEN |  (0.0 s) |
| assign_shell_data | WRITTEN |  (0.0 s) |
| assign_shell_data | WRITTEN |  (0.0 s) |
| assign_shell_data | WRITTEN |  (0.0 s) |
| assign_shell_data | WRITTEN |  (0.0 s) |
| reverse_objects | WRITTEN |  (0.0 s) |
| assign_frame_data | WRITTEN |  (0.0 s) |
| define_table_rows | WRITTEN |  (0.0 s) |
| the Engine draws a cable, tendon, links and a solid | FAILED | check: no bay of four joints with four above them was found |
| define_function | WRITTEN |  (0.0 s) |
| define_function | WRITTEN |  (0.0 s) |
| define_function | WRITTEN |  (0.0 s) |
| define_function | WRITTEN |  (0.0 s) |
| set_model_program | OTHER PROGRAM | changes only what the Modeler or SAP2000/SAFE hold (work planes, target program, SAP2000/SAFE extras), not ETABS data: tested in that program's run |
| set_model_program | OTHER PROGRAM | changes only what the Modeler or SAP2000/SAFE hold (work planes, target program, SAP2000/SAFE extras), not ETABS data: tested in that program's run |
| set_model_program | OTHER PROGRAM | changes only what the Modeler or SAP2000/SAFE hold (work planes, target program, SAP2000/SAFE extras), not ETABS data: tested in that program's run |
| set_model_program | OTHER PROGRAM | changes only what the Modeler or SAP2000/SAFE hold (work planes, target program, SAP2000/SAFE extras), not ETABS data: tested in that program's run |
| set_model_program | OTHER PROGRAM | changes only what the Modeler or SAP2000/SAFE hold (work planes, target program, SAP2000/SAFE extras), not ETABS data: tested in that program's run |
| tool export_tables_excel writes the model's tables | WRITTEN | export checked: {"saved":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/CPM field test tables.xlsx","tables":[{"name":"Tower and Base Story Definitions","rows":1},{"name":"Story Definitions","rows":9},{"name":"Grid Definitions - Grid Lines","rows":2},{"name":"Material Properties - Concrete Data","rows":3},{"na... |
| tool export_tables_excel writes SAP2000's own tables | WRITTEN | export checked: {"saved":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/CPM field test SAP2000 tables.xlsx","tables":[{"name":"Program Control","rows":1},{"name":"Active Degrees Of Freedom","rows":1},{"name":"Coordinate Systems","rows":1},{"name":"Grid Lines","rows":12},{"name":"Material Properties 01 - Genera... |
| tool import_tables_excel refuses a file that is not there | WRITTEN | export checked: refused as it should: There is no file /tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/no such workbook.xlsx. |
| tool export_e2k writes the .e2k in the units asked, the model unchanged | WRITTEN | export checked: {"saved":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/CPM export check.e2k","units":"N, mm, C"} |
| tool export_tables_file writes the tables as text | WRITTEN | export checked: {"saved":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/CPM export check tables.txt","tables":[{"name":"Tower and Base Story Definitions","rows":1},{"name":"Story Definitions","rows":9},{"name":"Grid Definitions - Grid Lines","rows":2},{"name":"Material Properties - Concrete Data","rows":3},{"n... |
| tool export_tables_file writes the tables as XML | WRITTEN | export checked: {"saved":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/CPM export check tables.xml","tables":[{"name":"Tower and Base Story Definitions","rows":1},{"name":"Story Definitions","rows":9},{"name":"Grid Definitions - Grid Lines","rows":2},{"name":"Material Properties - Concrete Data","rows":3},{"n... |
| tool write_export_file writes the page's geometry file | WRITTEN | export checked: {"saved":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/CPM export check.obj","bytes":32} |
| tool write_export_file says no to a file type it does not write | WRITTEN | export checked: refused as it should: write_export_file writes only .dxf, .dwg, .igs, .iges, .stl, .obj, .ifc, .sdnf, .stp, .step, .html, .htm, .mtl files, not .exe. |
| tool save_model_as | WRITTEN | export checked: {"file":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/cpm-field-test.e2k","e2k":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/cpm-field-test.e2k","modeler_file":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/cpm-field-test.cpme","program":"ETABS","errors":0,"warnings":350,"findings"... |
| tool save_model | WRITTEN | export checked: {"saved":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/cpm-field-test.e2k"} |
| tool save_safe_file | WRITTEN | export checked: {"file":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/cpm-field-test.f2k","story":"Tunnel ROOF","slabs":6,"beams":7,"columns":122,"walls":110,"supports":270,"strips":2,"loads":184,"notes":["The frame section CPM-PIPE (Steel Pipe) went in as a concrete rectangle of its depth and width; give it ... |
| tool save_safe_file with soil under the slabs, no grid strips | WRITTEN | export checked: {"file":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/cpm-field-test mat.f2k","story":"Tunnel ROOF","slabs":6,"beams":7,"columns":122,"walls":110,"supports":270,"strips":0,"loads":184,"notes":["The frame section CPM-PIPE (Steel Pipe) went in as a concrete rectangle of its depth and width; give... |
| tool save_model_s2k | WRITTEN | export checked: {"saved":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/cpm-field-test.s2k","joints":4773,"frames":1770,"areas":1082,"left_out":["Link property CPM-LINK (Rubber Isolator) goes across with its type only: set its stiffness and damping in SAP2000 (Define > Section Properties > Link/Support Propert... |
| tool open_model_file reads the .cpme back | WRITTEN | export checked: {"title":"MOD Template","program":"ETABS","file":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/cpm-field-test.e2k","stories":9,"grids":2,"frames":1770,"null_lines":2,"areas":1082,"openings":309,"frame_sections":43,"slab_and_wall_sections":32} |
| tool open_model_file reads the .e2k back | WRITTEN | export checked: {"title":"MOD Template","program":"ETABS","file":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/cpm-field-test.e2k","stories":9,"grids":2,"frames":1770,"null_lines":2,"areas":1082,"openings":309,"frame_sections":43,"slab_and_wall_sections":32} |
| tool open_model_file reads the .s2k back, the whole model | WRITTEN | export checked: {"title":"MOD Template","program":"SAP2000","file":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/cpm-field-test.e2k","stories":9,"grids":2,"frames":1770,"null_lines":2,"areas":1082,"openings":309,"frame_sections":43,"slab_and_wall_sections":33} |
| tool open_model_file reads the .f2k back, the whole model | WRITTEN | export checked: {"title":"MOD Template","program":"ETABS","file":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/cpm-field-test.e2k","stories":9,"grids":2,"frames":1770,"null_lines":2,"areas":1082,"openings":309,"frame_sections":43,"slab_and_wall_sections":32} |
| tool save_model_as writes a ETABS model as .cpme | WRITTEN | export checked: {"file":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/cpm-field-test etabs.e2k","e2k":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/cpm-field-test etabs.e2k","modeler_file":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/cpm-field-test etabs.cpme","program":"ETABS","errors":0,"warnin... |
| tool open_model_file opens the .cpme for ETABS | WRITTEN | export checked: {"title":"MOD Template","program":"ETABS","file":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/cpm-field-test etabs.e2k","stories":9,"grids":2,"frames":1770,"null_lines":2,"areas":1082,"openings":309,"frame_sections":43,"slab_and_wall_sections":32} |
| tool save_model_as writes a SAP2000 model as .cpms | WRITTEN | export checked: {"file":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/cpm-field-test sap2000.s2k","e2k":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/cpm-field-test sap2000.e2k","modeler_file":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/cpm-field-test sap2000.cpms","program":"SAP2000","errors":0... |
| tool open_model_file opens the .cpms for SAP2000 | WRITTEN | export checked: {"title":"MOD Template","program":"SAP2000","file":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/cpm-field-test sap2000.e2k","stories":9,"grids":2,"frames":1770,"null_lines":2,"areas":1082,"openings":309,"frame_sections":43,"slab_and_wall_sections":32} |
| tool save_model_as writes a SAFE model as .cpmf | WRITTEN | export checked: {"file":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/cpm-field-test safe.f2k","e2k":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/cpm-field-test safe.e2k","modeler_file":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/cpm-field-test safe.cpmf","program":"SAFE","errors":0,"warnings":... |
| tool open_model_file opens the .cpmf for SAFE | WRITTEN | export checked: {"title":"MOD Template","program":"SAFE","file":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/cpm-field-test safe.e2k","stories":9,"grids":2,"frames":1770,"null_lines":2,"areas":1082,"openings":309,"frame_sections":43,"slab_and_wall_sections":32} |
| tool open_model_file opens an old .cpm, for the program it holds | WRITTEN | export checked: {"title":"MOD Template","program":"SAP2000","file":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/cpm-field-test old.e2k","stories":9,"grids":2,"frames":1770,"null_lines":2,"areas":1082,"openings":309,"frame_sections":43,"slab_and_wall_sections":32} |
| tool save_model writes the new .cpms beside the old .cpm, and keeps the old file | WRITTEN | export checked: {"saved":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/cpm-field-test old.e2k"} |
| tool open_model_file opens the ETABS model again | WRITTEN | export checked: {"title":"MOD Template","program":"ETABS","file":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/cpm-field-test etabs.e2k","stories":9,"grids":2,"frames":1770,"null_lines":2,"areas":1082,"openings":309,"frame_sections":43,"slab_and_wall_sections":32} |
| tool open_model_file recognises a SAP2000 file in an ETABS window and asks first | WRITTEN | export checked: {"opened":false,"needs_choice":true,"path":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/cpm-field-test sap2000.cpms","file_program":"SAP2000","file_program_key":"sap2000","window_program":"ETABS","window_program_key":"etabs"} |
| tool open_model_file converts it to ETABS when the person says so | WRITTEN | export checked: {"title":"MOD Template","program":"ETABS","file":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/cpm-field-test sap2000.e2k","stories":9,"grids":2,"frames":1770,"null_lines":2,"areas":1082,"openings":309,"frame_sections":43,"slab_and_wall_sections":32,"converted_from":"SAP2000"} |
| tool open_model_file keeps the file's own program when the person says so | WRITTEN | export checked: {"title":"MOD Template","program":"SAP2000","file":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/cpm-field-test sap2000.e2k","stories":9,"grids":2,"frames":1770,"null_lines":2,"areas":1082,"openings":309,"frame_sections":43,"slab_and_wall_sections":32} |
| tool open_model_file opens the .e2k again for the steps after | WRITTEN | export checked: {"title":"MOD Template","program":"ETABS","file":"/tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/cpm-field-test.e2k","stories":9,"grids":2,"frames":1770,"null_lines":2,"areas":1082,"openings":309,"frame_sections":43,"slab_and_wall_sections":32} |
| tool open_model_file says no to a file that is not there | WRITTEN | export checked: refused as it should: There is no file at /tmp/cpm-commands-cc97c58d1aab497b9e515da81e7a44c7/no such file.e2k. |

Written 180, failed 20.
