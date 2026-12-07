SAP2000 26.3.0 materials batch 2, Ahmed's PC, 2026-12-04 ~19:00-19:05 Cairo (PC operator thread).
Each nNNN: sap-edits\00-base.sdb opened fresh (present units 6 = kN, m, C), the calls in REQUEST.md, File.Save(nNNN.sdb);
SAP2000 wrote nNNN.$2k each time (checked: every $2k holds its change, e.g. n004 Fy=355000, n012 Fy=380000, n003 UnitMass=8).
Every API return code and every Get result: log.txt. All calls returned 0. sap-materials-2.zip = everything.
A n001-n009 and B n010-n013: exactly as asked.
D n030-n037 (library, kN-m): New Zealand steel AS/NZS 1163:2016 Grade C350 -> AS/NZS1163-C350, concrete NZS 3101:2006
  f'c 30MPa -> NZS3101-30MPa, rebar AS/NZS 4671:2001 Grade 500E -> AS/NZS4671-G500E; Russia steel "СП 16.13330.2017 Табл. В.5
  (фасонный)" C245_(4...20mm) -> C245_(4...20mm), concrete "СП 63.13330.2018" B25 -> B25, rebar same standard A500 -> A500;
  Vietnam concrete TCVN 5574:2012 B25 -> B25, rebar CB400-V -> CB400-V. The Vietnam library has NO steel, so no Vietnam steel.
C n020-n027: the United States library has only 3 aluminum grades (6061 T6 already in sap-materials) and 2 cold formed
  (SQ Grade 33 already done), and Europe only one cold formed (S355-CF, already done). So C used what exists:
  n020 US ASTM Alloy 6063 T6 -> 6063T6; n021 US ASTM Alloy 5052 H34 -> 5052H34; n022 NZ AS/NZS 1664.1:1997 Alloy 6061-T6
  -> AS/NZS1664.1-6061-T6; n023 Russia "СП 128.13330.2016" АД1М -> АД1М (Cyrillic name);
  n024 US ASTM A653 SQ Grade 50 -> A653SQGr50; n025/n026 NZ AS 1397:2021 Grade G250/G300 -> AS1397-G250/-G300;
  n027 Russia "СП 260.1325800.2016" 220 -> 220.
