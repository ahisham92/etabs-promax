b16-autodefaults and b17-autoperiod, ETABS 23.2 on Ahmed's PC, 2026-12-04 ~22:30-23:00 Cairo.

b16-1..5: copies of base\00-base.EDB, same codes and pattern names as b13-1..5 (54 patterns). Each auto-load
table got ONLY the minimal row: Name, Is Auto Load=No, Top Story=Story2, Bottom Story=Story1, plus
X Dir?=Yes and X Dir Plus Ecc?=Yes (seismic) or Exposure Source=Diaphragms (wind); every other cell blank,
so ETABS fills its own defaults. Each pattern added first with LoadPatterns.Add (type 5 seismic, 6 wind).
Result: 0 errors for every code except KDS 41 17 00:2019 and :2024 ("Error reading field TL; field ignored
and default values will be used", the same TL error as b13; the rest of the row is kept).
b16-N-log.txt = per code: what was sent, any messages, and the full table readback (ETABS's defaults).

b17-1..3: copies of b16-1..3 (the seismic files). For each pattern the full b16 readback row was sent back
with only Period Type changed to "Approximate". Result per code is in b17-N-log.txt ("Period Type now: ...").
Codes where it is NOT Approximate afterwards:
  - NBCC 2005, 2010, 2015, 2020, 2025: 0 errors, but Period Type reads back "As Per Code" (Approximate not
    taken; no message).
  - Dominican Rep R-001, NZS 1170 2004, Chinese 2010: "Item Approximate not recognized; default value assumed"
    and ETABS then reads 0 of 1 records and DROPS the pattern's auto load entirely (table empty, auto code None).
    These rows were restored to their b16 values (Program Calculated) before saving, so b17 keeps all patterns.
    (Chinese 2010 has no X/Y Dir fields; its table uses "Direction".)
  Worth knowing for the writer: one unrecognised option value in an auto-load row makes ETABS discard the whole
  row, not just that cell.
Files: b16-N.EDB/.$et/.e2k/-log.txt, b17-N.EDB/.$et/.e2k/-log.txt (no table CSVs, as asked).
