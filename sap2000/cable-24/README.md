# One cable in SAP2000 24.0.0 (Ultimate)

Asked for by Ahmed on #802, made 2026-12-22.

**Is the cable there after opening the text file in a new SAP2000? Yes** (1 cable, section CAB1).

## How the files were made

Not drawn by hand. SAP2000 ran hidden and was driven through its API:

1. New blank model, units Tonf, m, C.
2. `CableObj.AddByCoord` from (0, 0, 10) to (20, 0, 10) m, property "Default". SAP2000 named the section CAB1 (A992Fy50, area 6.45 cm2).
3. Saved as `cable-new.sdb`.
4. `cable-new.s2k` is a copy of the `cable-new.$2k` SAP2000 wrote beside the .sdb, not the output of File > Export. `File.Save` with a .s2k name returned 0 but wrote no file.
5. `cable-new.s2k` was opened through the API in a new SAP2000. The import log text was not kept for this file.

## Why the field test's cable is lost

In `cpm-field-test.s2k` the cable and the tendon are both named `1`. Each row was opened in SAP2000 24.0.0:

| File opened | Cables | Tendons |
| --- | --- | --- |
| `cable-new.s2k` | 1 | not counted |
| `cable-new.s2k` with the field test's cable shape row | 1 | not counted |
| `cable-new.s2k` with a concrete cable material | 1 | not counted |
| `cable-new.s2k` without Cable Section Assignments | 1 (still CAB1) | not counted |
| the field test's file, unchanged | 0 | not counted |
| the field test's file, cable renamed from `1` to `CAB-A` | 1 (CPM-CAB) | 1 |

The rename touched 3 rows: CONNECTIVITY - CABLE, CABLE SECTION ASSIGNMENTS and CABLE SHAPE DATA. Nothing else changed.
The unchanged file's import log has the message "Tendon 1 already exists in database; earlier version has been overwritten".
With the rename, the log has no informational message; the 52 warnings and 1 error stay.
That error is on another table, TENDON SECTION DEFINITIONS: "Material CPM-C35 is not a tendon material; default value used".
