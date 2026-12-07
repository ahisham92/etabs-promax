# CSI ProMax test data (0.4.113 failures)

Temporary branch for Ehab (public at Ahmed's request 2026-12-07; he deletes it when done). Client models: do not copy them anywhere else; Ahmed deletes this branch when the work is done.
Every save here was made by ETABS 23.2 or SAP2000 26.3 itself on Ahmed's PC (one change from a base model, unless the folder's README says otherwise). Engine-written files and ETABS re-saves of them were left out. Each folder has its own README.txt or proof.txt saying what each save holds; `.$et` / `.$2k` / `.e2k` beside a save are the program's text copy of the same model, so a diff of two text files shows exactly what one change wrote.

## Models (`models/`)
| File | What |
| --- | --- |
| `etabs-run-copy.EDB` | Ahmed's run copy (ETABS 23.2), the "run copy" in the ETABS report |
| `etabs-small-00-base.EDB` | small sample 00-base |
| `sap2000-pile-P01.sdb` | pile model P01 (SAP2000 26.3) |
| `sap2000-D19011-modelB-S00-26.sdb` | model B, D19011 saved by SAP2000 26.3 (S00-26) |
| `sap2000-D19011-original.sdb` | model B as received (SAP2000 20.0) |

## Test results (row level)
- `reports/etabs-0.4.113/`: ETABS every-command REPORT.md (38 bugs) and every raw row, run copy and small.
- `reports/sap2000-0.4.113/`: SAP2000 REPORT.md (14 bugs), buttons-p01/s00.txt, p01-cmd/s00-cmd.txt and per-command rows (cmd-p01, cmd-s00).
- `reports/sap2000-proof-117/`: earlier PC proof (117 .SDB opened clean, pile Run).
- `dumps/`: every editable table of the run copy (ETABS) and of SAP2000 models, as the program gives them.
- SAFE: use your own SAFE field test report. `safe/samples-notes/` lists the 12 SAFE sample files and versions.

## One-change saves
- ETABS: `etabs/saves/big-test-run-copy` (A assign, C cases, F functions, G grids, K combos, L loads/mass/codes, R edits on the run copy R01-R41, S stories, T steel, U materials/decks, V sections, W tendons/dampers, X reverse), `etabs/saves/samples` (small sample: edits, edits2, edits3, edits4, defs, defs-I..Q, deletes, joint-moves, llrf-punch, run-flags, strips, braces-first, analysis-options), `etabs/saves/edb-named-sets` (named releases/modifiers, hinges, springs, strips on the run copy), `etabs/saves/etabs-tables-b` (mesh, auto loads/stories, stress-strain curves, colours), `edb-writer-last3`, `edb-tendons`.
- SAP2000: `sap2000/saves/big-test/pile` and `/D19011` (P01..P19, S00.. on the two test models), `sap-cmd` C01-C17, `sap-cmd2` D01-D17, `sap-cmd3` E, `sap-cmd4` F (pattern/group deletes), `sap-kinds-am` (lanes, cables, solids, tendons, ref lines, links), `sap-kind-abcm`, `sap-kind-cd` (combo to nonlinear, ref lines), `sap-kind-fg` (joint moves, middle joint delete), `sap-tendon-shapes`, `sap-vars`, `sap-materials(-2)`, `sap-edits-2`, `sap-writer(-z)`, `sap2000-objects`; `sap2000/templates` = SAP2000 26.3 New Model templates.

## ETABS bug -> nearest saves (numbers as in reports/etabs-0.4.113/REPORT.md)
| Bug | Saves to start from |
| --- | --- |
| 1 display units | none needed: Engine-side, reproduce in the cloud test |
| 2 links | defs H01-H06, defs-I I01, defs-K K03 (link/damper defs); objects: none (see "no save") |
| 3 dimension lines | none |
| 4 reference planes/points, developed elevations, general ref line | none for ETABS (SAP2000 ref lines: sap-kind-abcm C1, sap-kind-cd R03/R04) |
| 5 curved beams/edges/walls | none |
| 6 user mesh | edits3 104/105/123/125 (auto mesh only) |
| 7 live load reduction | defs H16-rllf, defs-J J05-pier-llrf, llrf-punch F01 |
| 8 steel connection prefs | none |
| 9 mass source | big-test L01, L02, edits2 23-mass-source |
| 10 spandrel/pier/section cut | big-test SP1, R08, R33, edits3 127, defs-Q Q01-cut-group |
| 11 stories | big-test S01-S05, R16, edits2 33, edits4 405, etabs-tables-b b12 |
| 12 frame_section_to_sd | big-test V03, V03b |
| 13 groups | edits2 25-group-G1, defs-Q Q01 |
| 14/15 wall stack, null areas on new corners | big-test R14, R26, R27, R34, R35, R37, edits3 120 |
| 16 diaphragm defined in same save | big-test R06, R07, edits2 24 |
| 17 quick area section None | big-test R26 (null), R13 |
| 18 reverse frames/areas | big-test X01, X02 (frames); areas none |
| 19 reshape/align/replicate | joint-moves M00-M03, big-test R25-replicate-story, edits 06 |
| 20 joint load paste on loaded joint | edits2 12-joint-load |
| 21 combo to nonlinear | big-test N00, N01 |
| 22 active DOF/tolerance/colours | edits3 101, 102, 111, 113, 114, etabs-tables-b b14, b15, analysis-options ao-0..2 |
| 23 punching overwrites | none |
| 24 run flags, supports, delete_definition, grids | run-flags R00-R02, deletes/*, big-test G01-G05, edits2 11, 28 |
| 25 relabel | big-test R10-R12, R20-R24 (ETABS labels) |
| 26 frame rebar / floor meshing on new joints | big-test R24, edits3 123 |
| 27 import_tables_excel digits | none needed: number formatting |
| 28 merge_joints | none |
| 29 notional / RS case rows | defs-J J02, J02b, J02c, big-test C03, F01-F04 |
| 30 new floor label F1 | big-test R24, R38 |
| 31 nonprismatic in mm | llrf-punch N01, big-test V02, V02b |
| 32 beam LLRF overwrite | llrf-punch F01, big-test A03 |
| 33 shell edge releases, panel zones | none |
| 34 strip crossed by a beam | strips 501-507, edb-named-sets N06-N12, edits3 121, edits4 414 |
| 35 delete with design optimization targets | defs-J J03, J04, defs-L L07 |
| 36 field checks | big-test A04, A06, A07 (added mass), edits4 410 (hinges); others need no save |
| 37 cable/tendon/link/solid step | test input, no save needed |
| 38 knock-ons of 1 | fix 1 |

## SAP2000 bug -> nearest saves (reports/sap2000-0.4.113/REPORT.md)
| Bug | Saves |
| --- | --- |
| 1 set_lateral_load | sap-vars, sap-cmd C-series (see their README for the seismic/wind ones) |
| 2 define_table_rows (links, isolator, damper, hinge, joint pattern, solid prop, plate) | sap-kinds-am (links, solids), sap-cmd2 D-series, sap-vars |
| 3 ground displacement, gravity, point moment | sap-cmd / sap-cmd2 load saves |
| 4 work plane | none (Engine-only, should be hidden on SAP2000?) |
| 5 TIME DEPENDENT row | sap-materials, sap-materials-2 |
| 6 diaphragm joints lost on read-back | sap-writer-z, big-test pile P-series |
| 7 relabel | none |
| 8/9/10 export/open checks | test side, no save needed |
| 11 lane | sap-kinds-am L01/L02, sap-kind-abcm J1 |
| 12 link after define_link | sap-kinds-am |
| 13 links / quick area / curve on SAP2000 | none (SAP2000 26.3 has curved frames, quick area, links) |
| 14 replace_floors label | none needed: Engine-side |
| tendons (parabola/sloping) | sap-tendon-shapes P1-P3, S1-S2: allowed to stay refused by name |

## No save yet (leave refused by name, or prove from the nearest save)
ETABS: link objects, dimension lines, reference planes/points/developed elevations, curved objects, user mesh merge/explode/remove, steel connection prefs, punching overwrites, merge_joints, shell edge releases, panel zones, reversed areas. SAP2000: work planes, relabel, links/quick area/curves.
