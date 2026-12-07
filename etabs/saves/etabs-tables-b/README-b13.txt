b13-autocodes, ETABS 23.2 on Ahmed's PC, 2026-12-04 ~21:30-22:05 Cairo. Each file is a copy of base\00-base.EDB (Base, Story1, Story2), units N, mm, C.
Method: LoadPatterns.Add(name, 5 Seismic / 6 Wind, 0, add case) then one row per code in its 'Load Pattern Definitions - Auto Seismic/Wind - <code>'
table (SetTableForEditingCSVString + ApplyEditedTables). Defaults were first read from scratch copies given a minimal row (Name, Is Auto Load No,
X Dir/X+Ecc Yes, Top Story2, Bottom Story1, wind exposure Diaphragms); ETABS filled the rest (defaults-seismic.txt, defaults-wind.txt).
Values: every number = default + a small step (0.001 / 0.01 / 1) so no value repeats within one file; blank numbers needed by a changed option
(User T, parapet height, user Cp...) got fresh values. Directions: X Dir No, X Dir Plus Ecc Yes, all others No (ETABS default: all Yes).
Options: switched to another value from a guessed list (Period Type User Defined, next site class, Yes/No flipped...). Where ETABS refused an option
(import log error) only that field was sent back at its default and the row re-applied; those are listed per pattern.
Each line: field: default -> sent -> what the saved file holds (read back after save). '!' = ETABS did not keep it as sent. Most '!' are dependent
fields ETABS blanks or recomputes (Ct when Period Type is User Defined; Fa/Fv/F02.. from site class; Soil/Z/Ca.. when Coefficient Option is User Defined).
Not in ETABS 23.2's table list, so not captured: any Egyptian, IBC or Saudi seismic code, and UBC 94. Skipped as already done: seismic ASCE 7-10,
Eurocode 8 2004, User Coefficient; wind ASCE 7-10, ASCE 7-16, Eurocode 1 2005. Not done: User Loads and Loads to Diaphragms/Stories tables.
Files: b13-N.EDB, b13-N.$et, b13-N.e2k, b13-N/ (every non-empty table as CSV + index.txt), b13-N-apply-log.txt (import log errors).

====================================================================================================
b13-1.EDB  patterns: S-ASCE716, S-ASCE722, S-UBC97, S-IS18932002, S-IS18932016, S-NBCC2005, S-NBCC2010, S-NBCC2015, S-NBCC2020, S-NBCC2025
====================================================================================================

S-ASCE716  (seismic ASCE 7-16)  apply: full
  X Dir?: Yes -> No -> No
  X Dir Minus Ecc?: Yes -> No -> No
  Y Dir?: Yes -> No -> No
  Y Dir Plus Ecc?: Yes -> No -> No
  Y Dir Minus Ecc?: Yes -> No -> No
  Ecc Ratio: 0.05 -> 0.051 -> 0.051
  Period Type: Program Calculated -> User Defined -> User Defined
  Ct and X: 0.028; 0.8 -> 0.02; 0.75 ->  !
  User T: (blank) -> 0.501 -> 0.501
  Ss: 2.29 -> 2.3 -> 2.3
  S1: 0.869 -> 0.87 -> 0.87
  TL: 8 -> 8.01 -> 8.01
  Site Class: B -> C -> C
  Fa: 0.9 -> 0.901 -> 1.2 !
  Fv: 0.8 -> 0.801 -> 1.4 !
  R: 8 -> 8.02 -> 8.02
  Omega: 3 -> 3.01 -> 3.01
  Cd: 5.5 -> 5.51 -> 5.51
  I: 1 -> 1.01 -> 1.01

S-ASCE722  (seismic ASCE 7-22)  apply: full
  X Dir?: Yes -> No -> No
  X Dir Minus Ecc?: Yes -> No -> No
  Y Dir?: Yes -> No -> No
  Y Dir Plus Ecc?: Yes -> No -> No
  Y Dir Minus Ecc?: Yes -> No -> No
  Ecc Ratio: 0.05 -> 0.052 -> 0.052
  Period Type: Program Calculated -> User Defined -> User Defined
  Ct and X: 0.028; 0.8 -> 0.02; 0.75 ->  !
  User T: (blank) -> 0.502 -> 0.502
  MethodType: Method 2 -> Method 1 -> Method 1
  Sds: 1.93 -> 1.94 -> 1.94
  Sd1: 1.45 -> 1.46 ->  !
  TL: 8 -> 8.03 ->  !
  Site Class: DEFAULT -> D ->  !
  S1: 0.869 -> 0.871 -> 0.871
  R: 8 -> 8.04 -> 8.04
  I: 1 -> 1.02 -> 1.02
  Omega: 3 -> 3.02 -> 3.02
  Cd: 5.5 -> 5.52 -> 5.52

S-UBC97  (seismic UBC 97)  apply: full
  X Dir?: Yes -> No -> No
  X Dir Minus Ecc?: Yes -> No -> No
  Y Dir?: Yes -> No -> No
  Y Dir Plus Ecc?: Yes -> No -> No
  Y Dir Minus Ecc?: Yes -> No -> No
  Ecc Ratio: 0.05 -> 0.053 -> 0.053
  Period Type: Program Calculated -> User Defined -> User Defined
  Ct: 0.035 -> 0.036 ->  !
  User T: (blank) -> 0.503 -> 0.503
  Coefficient Option: Per Code -> User Coefficients -> User Defined !
  Soil Type: SC -> SD ->  !
  Seismic Zone factor: 0.075 -> 0.076 ->  !
  Z: 0.4 -> 0.401 ->  !
  Ca: 0.4 -> 0.402 -> 0.402
  Cv: 0.56 -> 0.561 -> 0.561
  Near Source Option: Per Code -> User Defined ->  !
  Source Type: B -> A ->  !
  Source Distance: 15 -> 15.01 ->  !
  Na: 1 -> 1.03 -> 1.03
  Nv: 1 -> 1.04 -> 1.04
  I: 1 -> 1.05 -> 1.05
  R: 8.5 -> 8.51 -> 8.51

S-IS18932002  (seismic IS 1893 2002)  apply: full
  X Dir?: Yes -> No -> No
  X Dir Minus Ecc?: Yes -> No -> No
  Y Dir?: Yes -> No -> No
  Y Dir Plus Ecc?: Yes -> No -> No
  Y Dir Minus Ecc?: Yes -> No -> No
  Ecc Ratio: 0.05 -> 0.054 -> 0.054
  Period Type: Program Calculated -> User Defined -> User Defined
  User T: (blank) -> 0.504 -> 0.504
  Z: 0.36 -> 0.361 -> 0.361
  Site Type: II -> III -> III
  I: 1 -> 1.06 -> 1.06
  R: 5 -> 5.01 -> 5.01

S-IS18932016  (seismic IS 1893 2016)  apply: full
  X Dir?: Yes -> No -> No
  X Dir Minus Ecc?: Yes -> No -> No
  Y Dir?: Yes -> No -> No
  Y Dir Plus Ecc?: Yes -> No -> No
  Y Dir Minus Ecc?: Yes -> No -> No
  Ecc Ratio: 0.05 -> 0.055 -> 0.055
  Period Type: Program Calculated -> User Defined -> User Defined
  User T: (blank) -> 0.505 -> 0.505
  Z: 0.36 -> 0.362 -> 0.362
  Site Type: II -> III -> III
  I: 1 -> 1.07 -> 1.07
  R: 5 -> 5.02 -> 5.02

S-NBCC2005  (seismic NBCC 2005)  apply: full
  X Dir?: Yes -> No -> No
  X Dir Minus Ecc?: Yes -> No -> No
  Y Dir?: Yes -> No -> No
  Y Dir Plus Ecc?: Yes -> No -> No
  Y Dir Minus Ecc?: Yes -> No -> No
  Ecc Ratio: 0.05 -> 0.056 -> 0.056
  Period Type: Program Calculated -> User Defined -> User Defined
  User T: (blank) -> 0.506 -> 0.506
  Structure Type: Steel Moment Frame -> Concrete Moment Frame -> Concrete Moment Frame
  PGA: 0.5 -> 0.507 -> 0.507
  Sa02: 1 -> 1.08 -> 1.08
  Sa05: 0.68 -> 0.681 -> 0.681
  Sa1: 0.34 -> 0.341 -> 0.341
  Sa2: 0.18 -> 0.181 -> 0.181
  Site Class: C -> D -> D
  Fa: 1 -> 1.09 -> 1.068 !
  Fv: 1 -> 1.1 -> 1.1589999999999998 !
  Ie: 1 -> 1.11 -> 1.11
  Mv: 1 -> 1.12 -> 1.12
  Rd: 5 -> 5.03 -> 5.03
  Ro: 1.5 -> 1.51 -> 1.51

S-NBCC2010  (seismic NBCC 2010)  apply: full
  X Dir?: Yes -> No -> No
  X Dir Minus Ecc?: Yes -> No -> No
  Y Dir?: Yes -> No -> No
  Y Dir Plus Ecc?: Yes -> No -> No
  Y Dir Minus Ecc?: Yes -> No -> No
  Ecc Ratio: 0.05 -> 0.057 -> 0.057
  Period Type: Program Calculated -> User Defined -> User Defined
  User T: (blank) -> 0.508 -> 0.508
  Structure Type: Steel Moment Frame -> Concrete Moment Frame -> Concrete Moment Frame
  PGA: 0.5 -> 0.509 -> 0.509
  Sa02: 1 -> 1.13 -> 1.13
  Sa05: 0.68 -> 0.682 -> 0.682
  Sa1: 0.34 -> 0.342 -> 0.342
  Sa2: 0.18 -> 0.182 -> 0.182
  Sa4: 0.1 -> 0.101 -> 0.101
  Site Class: C -> D -> D
  Fa: 1 -> 1.14 -> 1.048 !
  Fv: 1 -> 1.15 -> 1.158 !
  Ie: 1 -> 1.16 -> 1.16
  Mv: 1 -> 1.17 -> 1.17
  Rd: 5 -> 5.04 -> 5.04
  Ro: 1.5 -> 1.52 -> 1.52

S-NBCC2015  (seismic NBCC 2015)  apply: full
  X Dir?: Yes -> No -> No
  X Dir Minus Ecc?: Yes -> No -> No
  Y Dir?: Yes -> No -> No
  Y Dir Plus Ecc?: Yes -> No -> No
  Y Dir Minus Ecc?: Yes -> No -> No
  Ecc Ratio: 0.05 -> 0.058 -> 0.058
  Period Type: Program Calculated -> User Defined -> User Defined
  User T: (blank) -> 0.51 -> 0.51
  Structure Type: Steel Moment Frame -> Concrete Moment Frame -> Concrete Moment Frame
  PGA: 0.5 -> 0.511 -> 0.511
  Sa02: 1 -> 1.18 -> 1.18
  Sa05: 0.68 -> 0.683 -> 0.683
  Sa1: 0.34 -> 0.343 -> 0.343
  Sa2: 0.18 -> 0.183 -> 0.183
  Sa5: 0.025 -> 0.026 -> 0.026
  Sa10: 0.0083 -> 0.0093 -> 0.0093
  Site Class: C -> D -> D
  F02: 1 -> 1.19 -> 0.9 !
  F05: 1 -> 1.2 -> 1.1 !
  F1: 1 -> 1.21 -> 1.21
  F2: 1 -> 1.22 -> 1.27 !
  F5: 1 -> 1.23 -> 1.34 !
  F10: 1 -> 1.24 -> 1.31 !
  Ie: 1 -> 1.25 -> 1.25
  Mv: 1 -> 1.26 -> 1.26
  Rd: 5 -> 5.05 -> 5.05
  Ro: 1.5 -> 1.53 -> 1.53

S-NBCC2020  (seismic NBCC 2020)  apply: full
  X Dir?: Yes -> No -> No
  X Dir Minus Ecc?: Yes -> No -> No
  Y Dir?: Yes -> No -> No
  Y Dir Plus Ecc?: Yes -> No -> No
  Y Dir Minus Ecc?: Yes -> No -> No
  Ecc Ratio: 0.05 -> 0.059 -> 0.059
  Period Type: Program Calculated -> User Defined -> User Defined
  User T: (blank) -> 0.512 -> 0.512
  Structure Type: Steel Moment Frame -> Concrete Moment Frame -> Concrete Moment Frame
  Sa02: 1 -> 1.27 -> 1.27
  Sa05: 0.68 -> 0.684 -> 0.684
  Sa1: 0.34 -> 0.344 -> 0.344
  Sa2: 0.18 -> 0.184 -> 0.184
  Sa5: 0.025 -> 0.027 -> 0.027
  Sa10: 0.0083 -> 0.0103 -> 0.0103
  Ie: 1 -> 1.28 -> 1.28
  Mv: 1 -> 1.29 -> 1.29
  Rd: 5 -> 5.06 -> 5.06
  Ro: 1.5 -> 1.54 -> 1.54

S-NBCC2025  (seismic NBCC 2025)  apply: full
  X Dir?: Yes -> No -> No
  X Dir Minus Ecc?: Yes -> No -> No
  Y Dir?: Yes -> No -> No
  Y Dir Plus Ecc?: Yes -> No -> No
  Y Dir Minus Ecc?: Yes -> No -> No
  Ecc Ratio: 0.05 -> 0.06 -> 0.06
  Period Type: Program Calculated -> User Defined -> User Defined
  User T: (blank) -> 0.513 -> 0.513
  Structure Type: Steel Moment Frame -> Concrete Moment Frame -> Concrete Moment Frame
  Sa02: 1 -> 1.3 -> 1.3
  Sa05: 0.68 -> 0.685 -> 0.685
  Sa1: 0.34 -> 0.345 -> 0.345
  Sa2: 0.18 -> 0.185 -> 0.185
  Sa5: 0.025 -> 0.028 -> 0.028
  Sa10: 0.0083 -> 0.0113 -> 0.0113
  Ie: 1 -> 1.31 -> 1.31
  Mv: 1 -> 1.32 -> 1.32
  Rd: 5 -> 5.07 -> 5.07
  Ro: 1.5 -> 1.55 -> 1.55
====================================================================================================
b13-2.EDB  patterns: S-NBCC95, S-AS11702007, S-AS11702024, S-ASCE702, S-ASCE705, S-Chinese2010, S-DominicanRepR001, S-ItalianNTC2008, S-ItalianNTC2018
====================================================================================================

S-NBCC95  (seismic NBCC 95)  apply: full
  X Dir?: Yes -> No -> No
  X Dir Minus Ecc?: Yes -> No -> No
  Y Dir?: Yes -> No -> No
  Y Dir Plus Ecc?: Yes -> No -> No
  Y Dir Minus Ecc?: Yes -> No -> No
  Ecc Ratio: 0.05 -> 0.051 -> 0.051
  Period Type: Program Calculated -> User Defined -> User Defined
  User T: (blank) -> 0.501 -> 0.501
  Structure Type: Moment Frame -> Other -> Other
  Ds: (blank) -> 1.01 -> 1.01
  Za: 4 -> 4.01 -> 4 !
  Zv: 4 -> 4.02 -> 4 !
  V Option: Based on Zv -> User Defined -> User Specified !
  I: 1 -> 1.02 -> 1.02
  F: 1.3 -> 1.31 -> 1.31
  R: 4 -> 4.03 -> 4.03

S-AS11702007  (seismic AS 1170 2007)  apply: full
  X Dir?: Yes -> No -> No
  X Dir Minus Ecc?: Yes -> No -> No
  Y Dir?: Yes -> No -> No
  Y Dir Plus Ecc?: Yes -> No -> No
  Y Dir Minus Ecc?: Yes -> No -> No
  Ecc Ratio: 0.05 -> 0.052 -> 0.052
  Period Type: Program Calculated -> User Defined -> User Defined
  kt: 0.075 -> 0.076 ->  !
  User T: (blank) -> 0.502 -> 0.502
  Site Class: C -> D -> D
  kp: 1.3 -> 1.32 -> 1.32
  Z: 0.09 -> 0.091 -> 0.091
  Sp: 0.77 -> 0.771 -> 0.771
  Ductility Factor: 2 -> 2.01 -> 2.01

S-AS11702024  (seismic AS 1170 2024)  apply: full
  X Dir?: Yes -> No -> No
  X Dir Minus Ecc?: Yes -> No -> No
  Y Dir?: Yes -> No -> No
  Y Dir Plus Ecc?: Yes -> No -> No
  Y Dir Minus Ecc?: Yes -> No -> No
  Ecc Ratio: 0.05 -> 0.053 -> 0.053
  Period Type: Program Calculated -> User Defined -> User Defined
  kt: 0.075 -> 0.077 ->  !
  User T: (blank) -> 0.503 -> 0.503
  Site Class: C -> D -> D
  kp: 1.3 -> 1.33 -> 1.33
  Z: 0.09 -> 0.092 -> 0.092
  Sp: 0.77 -> 0.772 -> 0.772
  Ductility Factor: 2 -> 2.02 -> 2.02

S-ASCE702  (seismic ASCE 7-02)  apply: full
  X Dir?: Yes -> No -> No
  X Dir Minus Ecc?: Yes -> No -> No
  Y Dir?: Yes -> No -> No
  Y Dir Plus Ecc?: Yes -> No -> No
  Y Dir Minus Ecc?: Yes -> No -> No
  Ecc Ratio: 0.05 -> 0.054 -> 0.054
  Period Type: Program Calculated -> User Defined -> User Defined
  Ct: 0.035 -> 0.036 ->  !
  User T: (blank) -> 0.504 -> 0.504
  Coefficient Option: Per Code -> User Coefficients -> User Defined !
  Site Class: C -> D ->  !
  Seismic Group: I -> II -> II
  Ss: 1 -> 1.03 -> 1.03
  S1: 0.4 -> 0.401 -> 0.401
  R: 8 -> 8.01 -> 8.01
  Fa: 1 -> 1.04 -> 1.04
  Fv: 1.4 -> 1.41 -> 1.41

S-ASCE705  (seismic ASCE 7-05)  apply: full
  X Dir?: Yes -> No -> No
  X Dir Minus Ecc?: Yes -> No -> No
  Y Dir?: Yes -> No -> No
  Y Dir Plus Ecc?: Yes -> No -> No
  Y Dir Minus Ecc?: Yes -> No -> No
  Ecc Ratio: 0.05 -> 0.055 -> 0.055
  Period Type: Program Calculated -> User Defined -> User Defined
  Ct and X: 0.028; 0.8 -> 0.02; 0.75 ->  !
  User T: (blank) -> 0.505 -> 0.505
  Ss: 2.29 -> 2.3 -> 2.3
  S1: 0.869 -> 0.87 -> 0.87
  TL: 8 -> 8.02 -> 8.02
  Site Class: B -> C -> C
  Fa: 1 -> 1.05 -> 1 !
  Fv: 1 -> 1.06 -> 1.3 !
  R: 8 -> 8.03 -> 8.03
  Omega: 3 -> 3.01 -> 3.01
  Cd: 5.5 -> 5.51 -> 5.51
  I: 1 -> 1.07 -> 1.07

S-Chinese2010  (seismic Chinese 2010)  apply: full
  Ecc Ratio: 0.05 -> 0.056 -> 0.056
  Direction: X + Eccentricity -> X - Eccentricity -> X - Eccentricity
  Period Type: Program Calculated -> User Defined -> User Defined
  User T1: (blank) -> 0.601 -> 0.601
  AlphaMax: 0.16 -> 0.161 -> 0.161
  SI: 8 (0.20g) -> 8 (0.30g) -> 8 (0.30g)
  Damping Ratio: 0.05 -> 0.057 -> 0.057
  Tg: 0.4 -> 0.402 -> 0.402
  PTDF: 1 -> 1.08 ->  !
  Enhancement Factor: 1 -> 1.09 -> 1.09

S-DominicanRepR001  (seismic Dominican Rep R-001)  apply: full
  X Dir?: Yes -> No -> No
  X Dir Minus Ecc?: Yes -> No -> No
  Y Dir?: Yes -> No -> No
  Y Dir Plus Ecc?: Yes -> No -> No
  Y Dir Minus Ecc?: Yes -> No -> No
  Ecc Ratio: 0.05 -> 0.058 -> 0.058
  Period Type: Program Calculated -> User Defined -> User Defined
  User T: (blank) -> 0.506 -> 0.506
  Ss: 1.55 -> 1.56 -> 1.56
  S1: 0.75 -> 0.751 -> 0.751
  Fa: 1 -> 1.1 -> 1.1
  Fv: 1.3 -> 1.34 -> 1.34
  U: 1 -> 1.11 -> 1.11
  R: 5.5 -> 5.52 -> 5.52

S-ItalianNTC2008  (seismic Italian NTC 2008)  apply: full
  X Dir?: Yes -> No -> No
  X Dir Minus Ecc?: Yes -> No -> No
  Y Dir?: Yes -> No -> No
  Y Dir Plus Ecc?: Yes -> No -> No
  Y Dir Minus Ecc?: Yes -> No -> No
  Ecc Ratio: 0.05 -> 0.059 -> 0.059
  Period Type: Program Calculated -> User Defined -> User Defined
  C1: 0.05 -> 0.06 ->  !
  User T: (blank) -> 0.507 -> 0.507
  PGA: 0.1972 -> 0.1982 -> 0.1982
  F0: 2.4438 -> 2.4538 -> 2.4538
  TcStar: 0.3332 -> 0.3342 -> 0.3342
  Spectrum Type: Design Horizontal -> Elastic Horizontal -> Elastic Horizontal
  Soil Type: B -> C -> C
  Topography: T1 -> T2 -> T2
  h Over H Ratio: 1 -> 1.12 -> 1.12
  q: 1 -> 1.13 ->  !
  Lambda: 0.85 -> 0.851 -> 0.851

S-ItalianNTC2018  (seismic Italian NTC 2018)  apply: full
  X Dir?: Yes -> No -> No
  X Dir Minus Ecc?: Yes -> No -> No
  Y Dir?: Yes -> No -> No
  Y Dir Plus Ecc?: Yes -> No -> No
  Y Dir Minus Ecc?: Yes -> No -> No
  Ecc Ratio: 0.05 -> 0.061 -> 0.061
  Period Type: Program Calculated -> User Defined -> User Defined
  C1: 0.05 -> 0.062 ->  !
  User T: (blank) -> 0.508 -> 0.508
  PGA: 0.1972 -> 0.1992 -> 0.1992
  F0: 2.4438 -> 2.4638 -> 2.4638
  TcStar: 0.3332 -> 0.3352 -> 0.3352
  Spectrum Type: Design Horizontal -> Elastic Horizontal -> Elastic Horizontal
  Soil Type: B -> C -> C
  Topography: T1 -> T2 -> T2
  h Over H Ratio: 1 -> 1.14 -> 1.14
  q: 1 -> 1.15 ->  !
  Lambda: 0.85 -> 0.852 -> 0.852
====================================================================================================
b13-3.EDB  patterns: S-KBC2009, S-KBC2016, S-KDS4117002019, S-KDS4117002024, S-NEHRP97, S-NZS11702004, S-TCVN93862012, S-TSC2007, S-TSC2018
====================================================================================================

S-KBC2009  (seismic KBC 2009)  apply: full
  X Dir?: Yes -> No -> No
  X Dir Minus Ecc?: Yes -> No -> No
  Y Dir?: Yes -> No -> No
  Y Dir Plus Ecc?: Yes -> No -> No
  Y Dir Minus Ecc?: Yes -> No -> No
  Ecc Ratio: 0.05 -> 0.051 -> 0.051
  Period Type: Program Calculated -> User Defined -> User Defined
  Ct and X: 0.085; 0.75 -> 0.073; 0.75 ->  !
  User T: (blank) -> 0.501 -> 0.501
  Ss: 2.29 -> 2.3 -> 2.3
  S1: 0.869 -> 0.87 -> 0.87
  Site Class: SB -> SC -> SC
  R: 8 -> 8.01 -> 8.01
  Omega: 3 -> 3.01 -> 3.01
  Cd: 5.5 -> 5.51 -> 5.51
  I: 1 -> 1.01 -> 1.01

S-KBC2016  (seismic KBC 2016)  apply: full
  X Dir?: Yes -> No -> No
  X Dir Minus Ecc?: Yes -> No -> No
  Y Dir?: Yes -> No -> No
  Y Dir Plus Ecc?: Yes -> No -> No
  Y Dir Minus Ecc?: Yes -> No -> No
  Ecc Ratio: 0.05 -> 0.052 -> 0.052
  Period Type: Program Calculated -> User Defined -> User Defined
  Ct and X: 0.085; 0.75 -> 0.073; 0.75 ->  !
  User T: (blank) -> 0.502 -> 0.502
  Ss: 2.29 -> 2.31 -> 2.31
  S1: 0.869 -> 0.871 -> 0.871
  Depth To Rock: >= 20 m -> < 20 m -> < 20 m
  Site Class: SB -> SC -> SC
  R: 8 -> 8.02 -> 8.02
  Omega: 3 -> 3.02 -> 3.02
  Cd: 5.5 -> 5.52 -> 5.52
  I: 1 -> 1.02 -> 1.02

S-KDS4117002019  (seismic KDS 41 17 00:2019)  apply: applied on retry (TL 5.01 added to the row); ETABS always reports "Error reading field TL; field ignored" for KDS, and TL is not in the read-back table
  X Dir?: Yes -> No -> No
  X Dir Minus Ecc?: Yes -> No -> No
  Y Dir?: Yes -> No -> No
  Y Dir Plus Ecc?: Yes -> No -> No
  Y Dir Minus Ecc?: Yes -> No -> No
  Ecc Ratio: 0.05 -> 0.053 -> 0.053
  Period Type: Program Calculated -> User Defined -> User Defined
  Ct and X: 0.0466; 0.9 -> 0.0488; 0.75 ->  !
  User T: (blank) -> 0.503 -> 0.503
  Seismic Zone: I -> II -> II
  S: 1.55 -> 1.56 -> 1.56
  S-Wave Velocity: Yes -> No -> No
  Site Class: S2 -> S3 -> S3
  R: 8 -> 8.03 -> 8.03
  Omega: 3 -> 3.03 -> 3.03
  Cd: 5.5 -> 5.53 -> 5.53
  I: 1 -> 1.03 -> 1.03

S-KDS4117002024  (seismic KDS 41 17 00:2024)  apply: applied on retry (TL 5.02 added to the row); same TL error as KDS 2019
  X Dir?: Yes -> No -> No
  X Dir Minus Ecc?: Yes -> No -> No
  Y Dir?: Yes -> No -> No
  Y Dir Plus Ecc?: Yes -> No -> No
  Y Dir Minus Ecc?: Yes -> No -> No
  Ecc Ratio: 0.05 -> 0.054 -> 0.054
  Period Type: Program Calculated -> User Defined -> User Defined
  Ct and X: 0.0466; 0.9 -> 0.0488; 0.75 ->  !
  User T: (blank) -> 0.504 -> 0.504
  Seismic Zone: I -> II -> II
  S: 1.55 -> 1.57 -> 1.57
  S-Wave Velocity: Yes -> No -> No
  Site Class: S2 -> S3 -> S3
  R: 8 -> 8.04 -> 8.04
  Omega: 3 -> 3.04 -> 3.04
  Cd: 5.5 -> 5.54 -> 5.54
  I: 1 -> 1.04 -> 1.04

S-NEHRP97  (seismic NEHRP 97)  apply: full
  X Dir?: Yes -> No -> No
  X Dir Minus Ecc?: Yes -> No -> No
  Y Dir?: Yes -> No -> No
  Y Dir Plus Ecc?: Yes -> No -> No
  Y Dir Minus Ecc?: Yes -> No -> No
  Ecc Ratio: 0.05 -> 0.055 -> 0.055
  Period Type: Program Calculated -> User Defined -> User Defined
  Ct: 0.035 -> 0.036 ->  !
  User T: (blank) -> 0.505 -> 0.505
  Coefficient Option: Per Code -> User Coefficients -> User Defined !
  Site Class: C -> D ->  !
  Seismic Group: I -> II -> II
  Ss: 1 -> 1.05 -> 1.05
  S1: 0.4 -> 0.401 -> 0.401
  R: 8 -> 8.05 -> 8.05
  Fa: 1 -> 1.06 -> 1.06
  Fv: 1.4 -> 1.41 -> 1.41

S-NZS11702004  (seismic NZS 1170 2004)  apply: full
  X Dir?: Yes -> No -> No
  X Dir Minus Ecc?: Yes -> No -> No
  Y Dir?: Yes -> No -> No
  Y Dir Plus Ecc?: Yes -> No -> No
  Y Dir Minus Ecc?: Yes -> No -> No
  Ecc Ratio: 0.05 -> 0.056 -> 0.056
  Period Type: Program Calculated -> User Defined -> User Defined
  User T: (blank) -> 0.506 -> 0.506
  Site Subsoil Class: C -> D -> D
  Z: 0.4 -> 0.402 -> 0.402
  R: 1.3 -> 1.31 -> 1.31
  D: 20 -> 20.01 -> 20.01
  Sp: 0.7 -> 0.701 -> 0.701
  Ductility Factor: 3 -> 3.05 -> 3.05
  Consider Site Period: No -> Yes -> Yes
  Site Period: 1 -> 1.07 -> 1.07
  Consider Single Story Structure: No -> Yes -> Yes

S-TCVN93862012  (seismic TCVN 9386 2012)  apply: full
  X Dir?: Yes -> No -> No
  X Dir Minus Ecc?: Yes -> No -> No
  Y Dir?: Yes -> No -> No
  Y Dir Plus Ecc?: Yes -> No -> No
  Y Dir Minus Ecc?: Yes -> No -> No
  Ecc Ratio: 0.05 -> 0.057 -> 0.057
  Period Type: Program Calculated -> User Defined -> User Defined
  User T: (blank) -> 0.507 -> 0.507
  Ag: 0.4 -> 0.403 -> 0.403
  Ground Type: B -> C -> C
  q: 2 -> 2.01 -> 2.01
  Lambda: 1 -> 1.08 -> 1.08

S-TSC2007  (seismic TSC 2007)  apply: full
  X Dir?: Yes -> No -> No
  X Dir Minus Ecc?: Yes -> No -> No
  Y Dir?: Yes -> No -> No
  Y Dir Plus Ecc?: Yes -> No -> No
  Y Dir Minus Ecc?: Yes -> No -> No
  Ecc Ratio: 0.05 -> 0.058 -> 0.058
  Period Type: Program Calculated -> User Defined -> User Defined
  User T: (blank) -> 0.508 -> 0.508
  Seismic Zone: 1 -> 2 -> 2
  Site Class: Z2 -> Z3 -> Z3
  I: 1 -> 1.09 -> 1.09
  R: 8 -> 8.06 -> 8.06

S-TSC2018  (seismic TSC 2018)  apply: full
  X Dir?: Yes -> No -> No
  X Dir Minus Ecc?: Yes -> No -> No
  Y Dir?: Yes -> No -> No
  Y Dir Plus Ecc?: Yes -> No -> No
  Y Dir Minus Ecc?: Yes -> No -> No
  Ecc Ratio: 0.05 -> 0.059 -> 0.059
  Period Type: Program Calculated -> User Defined -> User Defined
  Ct and X: 0.10; 0.75 -> 0.08; 0.75 ->  !
  User T: (blank) -> 0.509 -> 0.509
  Ss: 2.29 -> 2.32 -> 2.32
  S1: 0.869 -> 0.872 -> 0.872
  TL: 8 -> 8.07 -> 8.07
  Site Class: ZB -> ZC -> ZC
  R: 8 -> 8.08 -> 8.08
  D: 3 -> 3.06 -> 3.06
  I: 1 -> 1.1 -> 1.1
====================================================================================================
b13-4.EDB  patterns: W-ASandNZS117022002, W-ASandNZS117022011, W-ASandNZS117022021, W-ASCE702, W-ASCE705, W-ASCE722, W-ASCE788, W-ASCE795, W-BS639995, W-Chinese2010, W-IndianIS8751987, W-IndianIS8752015, W-ItalianNTC2008
====================================================================================================

W-ASandNZS117022002  (wind AS and NZS 1170 2 2002)  apply: full
  Include Parapet: No -> Yes -> Yes
  Parapet Height: (blank) -> 1101 -> 1101
  Cp Windward: 0.8 -> 0.801 -> 0.801
  Cp Leeward: 0.5 -> 0.501 -> 0.501
  Ka: 1 -> 1.01 -> 1.01
  Kc: 1 -> 1.02 -> 1.02
  Kl: 1 -> 1.03 -> 1.03
  Kp: 1 -> 1.04 -> 1.04
  Wind Speed: 50 -> 50.01 -> 50.01
  Terrain Category: 3 -> 2 -> 2
  Md: 1 -> 1.05 -> 1.05
  Ms: 1 -> 1.06 -> 1.06
  Mt: 1 -> 1.07 -> 1.07
  Cdyn: 1 -> 1.08 -> 1.08
  Cyclone Region?: No -> Yes -> Yes

W-ASandNZS117022011  (wind AS and NZS 1170 2 2011)  apply: refined; reverted: Torsional Moment (Program Calculated refused)
  Include Parapet: No -> Yes -> Yes
  Parapet Height: (blank) -> 1102 -> 1102
  Cp Windward: 0.8 -> 0.802 -> 0.802
  Cp Leeward: 0.5 -> 0.502 -> 0.502
  Ka: 1 -> 1.09 -> 1.09
  Kc: 1 -> 1.1 -> 1.1
  Kl: 1 -> 1.11 -> 1.11
  Kp: 1 -> 1.12 -> 1.12
  Torsional Moment: None -> Program Calculated -> None !
  Wind Speed: 50 -> 50.02 -> 50.02
  Terrain Category: TC2 -> TC3 -> TC3
  Md: 1 -> 1.13 -> 1.13
  Ms: 1 -> 1.14 -> 1.14
  Mt: 1 -> 1.15 -> 1.15
  Cdyn: 1 -> 1.16 -> 1.16

W-ASandNZS117022021  (wind AS and NZS 1170 2 2021)  apply: refined; reverted: Torsional Moment (Program Calculated refused)
  Include Parapet: No -> Yes -> Yes
  Parapet Height: (blank) -> 1103 -> 1103
  Cp Windward: 0.8 -> 0.803 -> 0.803
  Cp Leeward: 0.5 -> 0.503 -> 0.503
  Ka: 1 -> 1.17 -> 1.17
  Kc: 1 -> 1.18 -> 1.18
  Kl: 1 -> 1.19 -> 1.19
  Kp: 1 -> 1.2 -> 1.2
  Torsional Moment: None -> Program Calculated -> None !
  Wind Speed: 50 -> 50.03 -> 50.03
  Terrain Category: TC2 -> TC3 -> TC3
  Md: 1 -> 1.21 -> 1.21
  Mc: 1 -> 1.22 -> 1.22
  Ms: 1 -> 1.23 -> 1.23
  Mt: 1 -> 1.24 -> 1.24
  Cdyn: 1 -> 1.25 -> 1.25

W-ASCE702  (wind ASCE 7-02)  apply: full
  Include Parapet: No -> Yes -> Yes
  Parapet Height: (blank) -> 1104 -> 1104
  User Cp?: No -> Yes -> Yes
  User Cpw: (blank) -> 0.811 -> 0.811
  User Cpl: (blank) -> 0.411 -> 0.411
  ASCE Case: 1 -> 2 -> 2
  e1 Ratio: 0.15 -> 0.151 -> 0.151
  e2 Ratio: 0.15 -> 0.152 -> 0.152
  Wind Speed: 85 -> 85.01 -> 85.01
  Exposure Type: B -> C -> C
  Importance: 1 -> 1.26 -> 1.26
  kzt: 1 -> 1.27 -> 1.27
  Gust Factor: 0.85 -> 0.851 -> 0.851
  Kd: 0.85 -> 0.852 -> 0.852

W-ASCE705  (wind ASCE 7-05)  apply: full
  Include Parapet: No -> Yes -> Yes
  Parapet Height: (blank) -> 1105 -> 1105
  User Cp?: No -> Yes -> Yes
  User Cpw: (blank) -> 0.812 -> 0.812
  User Cpl: (blank) -> 0.412 -> 0.412
  ASCE Case: 1 -> 2 -> 2
  e1 Ratio: 0.15 -> 0.153 -> 0.153
  e2 Ratio: 0.15 -> 0.154 -> 0.154
  Wind Speed: 85 -> 85.02 -> 85.02
  Exposure Type: C -> D -> D
  Importance: 1 -> 1.28 -> 1.28
  kzt: 1 -> 1.29 -> 1.29
  Gust Factor: 0.85 -> 0.853 -> 0.853
  Kd: 0.85 -> 0.854 -> 0.854

W-ASCE722  (wind ASCE 7-22)  apply: refined; reverted: ASCE Case (2x refused)
  Include Parapet: No -> Yes -> Yes
  Parapet Height: (blank) -> 1106 -> 1106
  User Cp?: No -> Yes -> Yes
  User Cpwx: (blank) -> 0.821 -> 0.821
  User Cplx: (blank) -> 0.421 -> 0.421
  User Cpwy: (blank) -> 0.831 -> 0.831
  User Cply: (blank) -> 0.431 -> 0.431
  ASCE Case: 1x -> 2x -> 1x !
  e1 Ratio: 0.15 -> 0.155 -> 0.155
  e2 Ratio: 0.15 -> 0.156 -> 0.156
  Wind Speed: 85 -> 85.03 -> 85.03
  Exposure Type: C -> D -> D
  Ground Elev Factor: 1 -> 1.3 -> 1.3
  kzt: 1 -> 1.31 -> 1.31
  Gust Factor: 0.85 -> 0.855 -> 0.855
  Kd: 0.85 -> 0.856 -> 0.856

W-ASCE788  (wind ASCE 7-88)  apply: full
  Include Parapet: No -> Yes -> Yes
  Parapet Height: (blank) -> 1107 -> 1107
  Cp Windward: 0.8 -> 0.804 -> 0.804
  Cp Leeward: 0.5 -> 0.504 -> 0.504
  Wind Speed: 85 -> 85.04 -> 85.04
  Exposure Type: B -> C -> C
  Importance: 1 -> 1.32 -> 1.32
  Gust Factor: 0.85 -> 0.857 -> 0.857

W-ASCE795  (wind ASCE 7-95)  apply: full
  Include Parapet: No -> Yes -> Yes
  Parapet Height: (blank) -> 1108 -> 1108
  Cp Windward: 0.8 -> 0.805 -> 0.805
  Cp Leeward: 0.5 -> 0.505 -> 0.505
  Wind Speed: 85 -> 85.05 -> 85.05
  Exposure Type: B -> C -> C
  Importance: 1 -> 1.33 -> 1.33
  kzt: 1 -> 1.34 -> 1.34
  Gust Factor: 0.85 -> 0.858 -> 0.858

W-BS639995  (wind BS 6399-95)  apply: full
  Include Parapet: No -> Yes -> Yes
  Parapet Height: (blank) -> 1109 -> 1109
  Cp Windward: 0.8 -> 0.806 -> 0.806
  Cp Leeward: 0.3 -> 0.301 -> 0.301
  Wind Speed: 30 -> 30.01 -> 30.01
  Ca: 1 -> 1.35 -> 1.35
  Cr: 0.25 -> 0.251 -> 0.251

W-Chinese2010  (wind Chinese 2010)  apply: refined; reverted: PhiZ Source (Simplified refused)
  Include Parapet: No -> Yes -> Yes
  Parapet Height: (blank) -> 1110 -> 1110
  Building Width: 0 -> 0.001 -> 0.001
  Us: 1 -> 1.36 -> 1.36
  Building Depth: (blank) -> 12001 -> 12001
  Across Wind?: No -> Yes -> Yes
  Corner Ratio: (blank) -> 0.101 -> 0.101
  Lateral Period: (blank) -> 0.701 -> 0.701
  Torsion Wind?: No -> Yes -> Yes
  Torsion Period: (blank) -> 0.601 -> 0.601
  Basic Pressure: 0.45 -> 0.451 -> 0.451
  Ground Roughness: B -> C -> C
  T1 Source: Modal Analysis -> User Defined -> User !
  User T1: (blank) -> 0.602 -> 0.602
  PhiZ Source: Modal Analysis -> Simplified -> Modal Analysis !
  Damping Ratio: 0.05 -> 0.051 -> 0.051

W-IndianIS8751987  (wind Indian IS 875 1987)  apply: full
  Include Parapet: No -> Yes -> Yes
  Parapet Height: (blank) -> 1111 -> 1111
  Cp Windward: 0.8 -> 0.807 -> 0.807
  Cp Leeward: 0.5 -> 0.506 -> 0.506
  Wind Speed: 50 -> 50.04 -> 50.04
  Terrain Category: 2 -> 3 -> 3
  Structure Class: B -> C -> C
  Risk Coefficient: 1 -> 1.37 -> 1.37
  Topography: 1 -> 1.38 -> 1.38

W-IndianIS8752015  (wind Indian IS 875 2015)  apply: full
  Include Parapet: No -> Yes -> Yes
  Parapet Height: (blank) -> 1112 -> 1112
  Cp Windward: 0.8 -> 0.808 -> 0.808
  Cp Leeward: 0.5 -> 0.507 -> 0.507
  Wind Speed: 50 -> 50.05 -> 50.05
  Terrain Category: 2 -> 3 -> 3
  Importance Factor: 1.00 -> 1.15 -> 1.15
  Risk Coefficient: 1 -> 1.39 -> 1.39
  Topography: 1 -> 1.4 -> 1.4

W-ItalianNTC2008  (wind Italian NTC 2008)  apply: full
  Include Parapet: No -> Yes -> Yes
  Parapet Height: (blank) -> 1113 -> 1113
  Cp Windward: 0.8 -> 0.809 -> 0.809
  Cp Leeward: 0.5 -> 0.508 -> 0.508
  Wind Velocity: 35 -> 35.01 -> 35.01
  Exposure Category: III -> IV -> IV
  ct: 1 -> 1.41 -> 1.41
  cd: 1 -> 1.42 -> 1.42
====================================================================================================
b13-5.EDB  patterns: W-ItalianNTC2018, W-KBC2016, W-Mexican, W-NBCC2005, W-NBCC2010, W-NBCC2015, W-NBCC2020, W-NBCC2025, W-NBCC95, W-TCVN27371995, W-TCVN27372023, W-TurkishTS49897
====================================================================================================

W-ItalianNTC2018  (wind Italian NTC 2018)  apply: full
  Include Parapet: No -> Yes -> Yes
  Parapet Height: (blank) -> 1101 -> 1101
  Cp Windward: 0.8 -> 0.801 -> 0.801
  Cp Leeward: 0.5 -> 0.501 -> 0.501
  Wind Velocity: 35 -> 35.01 -> 35.01
  Exposure Category: III -> IV -> IV
  ct: 1 -> 1.01 -> 1.01
  cd: 1 -> 1.02 -> 1.02

W-KBC2016  (wind KBC 2016)  apply: full
  Include Parapet: No -> Yes -> Yes
  Parapet Height: (blank) -> 1102 -> 1102
  Cp Windward: 0.8 -> 0.802 -> 0.802
  Cp Leeward: 0.5 -> 0.502 -> 0.502
  Wind Velocity: 35 -> 35.02 -> 35.02
  Exposure Category: C -> D -> D
  Gf: 1 -> 1.03 -> 1.03
  Kzt: 1 -> 1.04 -> 1.04
  Iw: 1 -> 1.05 -> 1.05

W-Mexican  (wind Mexican)  apply: full
  Include Parapet: No -> Yes -> Yes
  Parapet Height: (blank) -> 1103 -> 1103
  Cp Windward: 0.8 -> 0.803 -> 0.803
  Cp Leeward: 0.5 -> 0.503 -> 0.503
  Wind Velocity: 35 -> 35.03 -> 35.03

W-NBCC2005  (wind NBCC 2005)  apply: full
  Include Parapet: No -> Yes -> Yes
  Parapet Height: (blank) -> 1104 -> 1104
  Cp Windward: 0.8 -> 0.804 -> 0.804
  Cp Leeward: 0.5 -> 0.504 -> 0.504
  Velocity Pressure: 0.7 -> 0.701 -> 0.701
  Cg: 2 -> 2.01 -> 2.01
  Iw: 1 -> 1.06 -> 1.06
  Terrain Type: Open -> Rough -> Rough

W-NBCC2010  (wind NBCC 2010)  apply: full
  Include Parapet: No -> Yes -> Yes
  Parapet Height: (blank) -> 1105 -> 1105
  Cp Windward: 0.8 -> 0.805 -> 0.805
  Cp Leeward: 0.5 -> 0.505 -> 0.505
  Velocity Pressure: 0.7 -> 0.702 -> 0.702
  Cg: 2 -> 2.02 -> 2.02
  Iw: 1 -> 1.07 -> 1.07
  Terrain Type: Open -> Rough -> Rough

W-NBCC2015  (wind NBCC 2015)  apply: full
  Include Parapet: No -> Yes -> Yes
  Parapet Height: (blank) -> 1106 -> 1106
  Cp Windward: 0.8 -> 0.806 -> 0.806
  Cp Leeward: 0.5 -> 0.506 -> 0.506
  NBCC Case: 1 -> 2 -> 2
  e1 Ratio: 0.15 -> 0.151 -> 0.151
  e2 Ratio: 0.15 -> 0.152 -> 0.152
  q: 0.7 -> 0.703 -> 0.703
  Cg: 2 -> 2.03 -> 2.03
  Ct: 1 -> 1.08 -> 1.08
  Iw: 1 -> 1.09 -> 1.09
  Terrain Type: Open -> Rough -> Rough

W-NBCC2020  (wind NBCC 2020)  apply: full
  Include Parapet: No -> Yes -> Yes
  Parapet Height: (blank) -> 1107 -> 1107
  Cp Windward: 0.8 -> 0.807 -> 0.807
  Cp Leeward: 0.5 -> 0.507 -> 0.507
  NBCC Case: 1 -> 2 -> 2
  e1 Ratio: 0.15 -> 0.153 -> 0.153
  e2 Ratio: 0.15 -> 0.154 -> 0.154
  q: 0.7 -> 0.704 -> 0.704
  Cg: 2 -> 2.04 -> 2.04
  Ct: 1 -> 1.1 -> 1.1
  Iw: 1 -> 1.11 -> 1.11
  Terrain Type: Open -> Rough -> Rough

W-NBCC2025  (wind NBCC 2025)  apply: full
  Include Parapet: No -> Yes -> Yes
  Parapet Height: (blank) -> 1108 -> 1108
  Cp Windward: 0.8 -> 0.808 -> 0.808
  Cp Leeward: 0.5 -> 0.508 -> 0.508
  NBCC Case: 1 -> 2 -> 2
  e1 Ratio: 0.15 -> 0.155 -> 0.155
  e2 Ratio: 0.15 -> 0.156 -> 0.156
  q: 0.7 -> 0.705 -> 0.705
  Cg: 2 -> 2.05 -> 2.05
  Ct: 1 -> 1.12 -> 1.12
  Iw: 1 -> 1.13 -> 1.13
  Terrain Type: Open -> Rough -> Rough

W-NBCC95  (wind NBCC 95)  apply: full
  Include Parapet: No -> Yes -> Yes
  Parapet Height: (blank) -> 1109 -> 1109
  Cp Windward: 0.8 -> 0.809 -> 0.809
  Cp Leeward: 0.5 -> 0.509 -> 0.509
  Velocity Pressure: 0.7 -> 0.706 -> 0.706
  Cg: 2 -> 2.06 -> 2.06

W-TCVN27371995  (wind TCVN 2737 1995)  apply: full
  Include Parapet: No -> Yes -> Yes
  Parapet Height: (blank) -> 1110 -> 1110
  Cp Windward: 0.8 -> 0.81 -> 0.81
  Cp Leeward: 0.6 -> 0.601 -> 0.601
  Period Type: Program Calculated -> User Defined -> User Defined
  User T: (blank) -> 0.51 -> 0.51
  w0: 0.45 -> 0.451 -> 0.451
  Terrain Category: B -> C -> C
  kxi: 1.31 -> 1.32 -> 1.32
  Zeta: 0.44 -> 0.441 -> 0.441
  v: 0.6 -> 0.602 -> 0.602

W-TCVN27372023  (wind TCVN 2737 2023)  apply: full
  Include Parapet: No -> Yes -> Yes
  Parapet Height: (blank) -> 1111 -> 1111
  Cp Windward: 0.8 -> 0.811 -> 0.811
  Cp Leeward: 0.5 -> 0.511 -> 0.511
  W0: 0.45 -> 0.452 -> 0.452
  Terrain Category: C -> (kept, option not changed) -> C
  Gf: 0.85 -> 0.851 -> 0.851

W-TurkishTS49897  (wind Turkish TS 498-97)  apply: full
  Include Parapet: No -> Yes -> Yes
  Parapet Height: (blank) -> 1112 -> 1112
  Cp Windward: 0.8 -> 0.812 -> 0.812
  Cp Leeward: 0.5 -> 0.512 -> 0.512
  Wind Speed: 30 -> 30.01 -> 30.01
  Cr: 1 -> 1.14 -> 1.14
