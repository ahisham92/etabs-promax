# SAP2000 26.3 variation saves, batch 4 (thread "Read and write SAP2000 26.3 files", 2026-12-04)

Batch 3 got pile-26 to 59 of 64 tables. The last 5 were refused through the API and the editable table list.
Ahmed asked what we do about them (15:31 Cairo). This batch tries SAP2000's own MENUS and FORMS instead, which may
allow what the API refused.

Method: as before. Start from a fresh 00-base.sdb, make one change, Save as sap-vars\yNNN.sdb, check the .$2k, and
log one line per id in log-y.txt. If SAP2000 offers no way, log "REFUSED" with the menu path tried. These are
reading-only captures: nothing is designed or run.

```
y001 Auto combinations: Define > Load Combinations > "Add Default Design Combos" (or wherever SAP2000 26.3 offers
     it), concrete frame design, defaults. Log the menu path and every option shown on the form.
y002 Same as y001 but change two options on that form (any two, e.g. include dead-only, or another design type).
     Log which. We want AUTO COMBINATION OPTION DATA 01 and 02 to change.
y003 Plot functions: Display > Show Plot Functions > Define Plot Functions (or the menu SAP2000 has), add one
     function of a type other than Energy, e.g. Joint Displacement on joint 1, component UX. Log type and fields.
y004 Same as y003 with a second, different type (e.g. Base Function / Base Shear, or Link / Frame force).
y005 Auto wave: Define > Load Patterns > the wave pattern > Modify Wave Load (or Define > Wave Characteristics),
     change Wave Type to User Defined, KinFactor 0.9, Wave Theory Stokes (or any values the form accepts). Log
     what was kept on read back.
y006 Load case AutoType: any action that makes SAP2000 create a load case on its own, so LOAD CASE DEFINITIONS
     AutoType is not "None". Try in turn and keep the first that works: y001's design combos (check whether new
     cases appear), a Wave load pattern with its auto case, a bridge/moving load auto case. Log the AutoType text.
```

Please message the thread back when copied.
