CAPTURE REQUEST: joint patterns (ETABS 23.2), for the Engine's .EDB writer (targets-patterns, 2026-12-05)

Why: no ETABS save holds a joint pattern yet, and ETABS 23.2 has no table for Joint Pattern definitions (defs-I README),
so the writer cannot learn the record. Nothing is written until these saves exist.

Start each from a fresh copy of edits\00-base.EDB, kN_m_C. One change per file. After each: File > Save, File > Export >
.e2k, and a README with what was done and the read-back (Display > Show Tables: "Joint Pattern Definitions" if listed,
"Joint Pattern Assignments" / "Joint Assignments - Joint Patterns" if listed; otherwise the .e2k lines with PATTERN).

L01-jpat-define   Define > Joint Patterns > Add New Pattern Name: CPM-JPAT. Nothing assigned.
L02-jpat-two      As L01, then add a second name CPM-JPAT2 (two patterns, to see the list order).
L03-jpat-assign   As L01, then select joint 19 (label 1 at Story2) > Assign > Joint > Joint Patterns: pattern CPM-JPAT,
                  Constants A=0 B=0 C=1 D=3.25 (value 3.25 everywhere), Use all values, Replace.
L04-jpat-zplane   As L01, then select the 4 joints of Story1 > Assign > Joint > Joint Patterns: CPM-JPAT, A=0 B=0 C=-1
                  D=6 (value 6 - Z), Zero negative values, Replace.
L05-jpat-rename   As L01, then Define > Joint Patterns: modify CPM-JPAT's name to CPM-JPAT-B.
L06-jpat-delete   L02 resaved after Define > Joint Patterns > Delete Pattern CPM-JPAT (the first).

Also, if one save is quick to add: L07-disp-target-off  fresh 00-base, Design > Set Lateral Displacement Targets: Dead,
Story2, point 1, 0.05 m, Active unticked (J04 showed only an active target; the writer refuses Active=No until then).
