# Response spectrum curves that were wrong in released versions

CSI ProMax 0.4.35 to 0.4.119. Written 2026-12-23. The corrections are in 0.4.120.

Every curve was compared with the points ETABS 23.2 itself gives for the same function. "Low" means our value is under ETABS's, which is unsafe. The sizes are those of the functions compared; for the codes marked \* they also depend on your own Ss, S1, ag and soil.

## Which models to check

A model needs a check only if **a response spectrum function of a code below was made by CSI ProMax in an Engine model**, in one of two ways:

- **Assistant:** you asked the assistant for a code's spectrum. This goes for ETABS and SAP2000 models.
- **Form:** you used the Engine's own Define > Functions > Response Spectrum form on an ETABS model and saved it to .EDB.

These are **not** affected:

- functions made in ETABS's or SAP2000's own forms;
- functions made with the Engine's form in the open program, or in a SAP2000 model: only the graph on our form was wrong, because the program works the curve out itself;
- seismic load patterns the program calculates by a code.

## 1. Too low (unsafe)

| Code and soil | Periods | How far off | Made by | Versions |
| --- | --- | --- | --- | --- |
| **ASCE 7-10, ASCE 7-05, IBC 2006 to 2015**, site class B\* | short periods | 10% low | Assistant | 0.4.35 to 0.4.61 |
| the same, site class B\* | about 0.6 s and longer | 20% low | Assistant | 0.4.35 to 0.4.61 |
| **IS 1893:2016**, soil III | longer than 4 s | 0.6% low | Assistant and form | Assistant 0.4.35, form 0.4.74, to 0.4.119 |
| **NBCC 2005, NBCC 2010** | 4 s | 15% low | Assistant | 0.4.35 to 0.4.119 |
| the same | 5 s; 8 s; 10 s | 40 to 47%; 62 to 68%; about 90% low | Assistant | 0.4.35 to 0.4.119 |
| **Italian NTC 2008, NTC 2018**, horizontal\* | 0 s | 31 to 43% low | Assistant | 0.4.35 to 0.4.119 |
| the same, soils C, D, E\* | medium periods | 9 to 22% low | Assistant | 0.4.35 to 0.4.119 |
| the same, all soils\* | about 2.3 to 4 s | 10 to 37% low | Assistant | 0.4.35 to 0.4.119 |
| NTC 2008, NTC 2018, Design Vertical\* | longer than about 1.1 s | 8% low, growing to 93% low at 4 s | Form | 0.4.74 to 0.4.119 |
| KBC 2016, SB | short periods; 0.6 to 8 s; 10 s | 10%; 20%; 36% low | Assistant | 0.4.35 to 0.4.119 |
| KBC 2016, SE\* | short periods | 8% low | Assistant | 0.4.62 to 0.4.119 |
| KBC 2016, other soils\* | 8.5 to 10 s | up to 20% low | Assistant | 0.4.35 to 0.4.119 |
| KBC 2016, all soils | 6 to 10 s | 12 to 50% low | Form | 0.4.74 to 0.4.119 |
| KBC 2009, KBC 2016, SE\* | short periods | 10% low | Form | 0.4.74 to 0.4.119 |
| Eurocode 8-2004, country Singapore | short periods | up to 52% low | Form | 0.4.74 to 0.4.119 |
| Eurocode 8-2004, country Norway | up to 0.1 s | 8 to 21% low | Form | 0.4.74 to 0.4.119 |
| Eurocode 8-2004 and TCVN 9386, Vertical | about 1 s and longer | 10% low | Form | 0.4.74 to 0.4.119 |
| Chile NCh433 + DS61, soil 1 | all | 10% low | Form | 0.4.74 to 0.4.119 |
| Chile NCh2369, damping under 0.05 | short periods | 4% low (at R 5 and damping 0.03) | Form | 0.4.74 to 0.4.119 |
| the same, soil 3 | about 0.4 to 3 s | 2 to 38% low | Form | 0.4.74 to 0.4.119 |
| the same, soil 4 | 0.9 s and longer | 8 to 54% low | Form | 0.4.74 to 0.4.119 |
| Costa Rica 2010, soil S4 | up to 0.6 s; past 3 s | 8% low; up to 45% low | Form | 0.4.74 to 0.4.119 |
| Costa Rica 2010, soil S2 | longer than about 3 s | 7 to 23% low | Form | 0.4.74 to 0.4.119 |
| Dominican R-001, class 2 | all | 7% low | Form | 0.4.74 to 0.4.119 |
| NZS 4203, category C | 0.2 to 4 s | 4 to 20% low | Form | 0.4.74 to 0.4.119 |
| NZS 4203, category A | 0.5 to 0.7 s | 4 to 6% low | Form | 0.4.74 to 0.4.119 |
| SP 14.13330.2014, soils III and IV, seismicity 7 and 8 | all | 50 to 64% low | Form | 0.4.74 to 0.4.119 |
| Dominican R-001, near field, DCC | all | 73% low at 0 s, 33% low at 0.15 to 4 s | Form | 0.4.74 to 0.4.119 |
| Costa Rica 2010, other soils and ductilities than above | longer than about 3 s | 4 to 23% low | Form | 0.4.74 to 0.4.119 |
| Chinese GB 50011-2010, when the period factor PTDF is over 1 | at the end of the plateau (Tg) | up to 3% low | Form | 0.4.74 to 0.4.119 |
| Italian Ordinanza 3274, vertical, bridge | 0.05 s and longer | 4% low (at q = 1.04; more with a larger q) | Form | 0.4.74 to 0.4.119 |

## 2. Too high (safe side, but still wrong)

| Code and soil | Periods | How far off | Made by | Versions |
| --- | --- | --- | --- | --- |
| ASCE 7-10, ASCE 7-05, IBC 2006 to 2015, site class C\* | short; longer | 20%; 8% high | Assistant | 0.4.35 to 0.4.61 |
| the same, site class D\* | longer than about 0.6 s | 13% high | Assistant | 0.4.35 to 0.4.61 |
| NBCC 2020 | 0.25 to 2.4 s; about 3 to 4 s | 2 to 16%; 30 to 40% high | Assistant | 0.4.35 to 0.4.119 |
| KBC 2016, SC\* | short periods | 9% high | Assistant | 0.4.35 to 0.4.119 |
| KBC 2016, SD\* and SE\* | about 0.8 to 8 s | 17%; 5 to 10% high | Assistant | 0.4.35 (SE 0.4.62) to 0.4.119 |
| NTC 2008, NTC 2018, vertical\* | 0 s only | 57% high | Form | 0.4.74 to 0.4.119 |
| Eurocode 8-2004, country Norway | 1.5 s | 85% high | Form | 0.4.74 to 0.4.119 |
| Eurocode 8-2004, country Portugal | short periods | 3 to 20% high | Form | 0.4.74 to 0.4.119 |
| Italian Ordinanza 3274, vertical, building | 0.05 s and longer | 44% high (at q = 1.04; low with q over 1.5) | Form | 0.4.74 to 0.4.119 |
| Ecuador NEC-SE-DS 2015, soil D | longer than 0.6 s | 5% high, growing to 280% high at 8 s | Form | 0.4.74 to 0.4.119 |
| SP 14.13330.2014, soil I, seismicity 8 and 9 (at 7 the code's is nought) | all | 100% high | Form | 0.4.74 to 0.4.119 |
| Costa Rica 2010, occupancy group A | short periods | 20% high | Form | 0.4.74 to 0.4.119 |
| Mexico CFE-93 and CFE-2008, zones C and D, soil II | all | 26 to 69% high | Form | 0.4.74 to 0.4.119 |
| the same codes and zones, soils I and III | up to 0.4 s | 4 to 37% high | Form | 0.4.74 to 0.4.119 |
| Costa Rica 2010, soils S2 and S3 | about 0.45 to 3 s | 5 to 33% high | Form | 0.4.74 to 0.4.119 |
| Chile NCh433 + DS61, soils 3 and 4 | short; soil 3 also past 3.5 s | up to 51%; up to 77% high | Form | 0.4.74 to 0.4.119 |
| Chile NCh2369, zone 1; zone 2 | short periods | 100%; 33% high | Form | 0.4.74 to 0.4.119 |
| NZS 4203, categories A and B | most | 2 to 18% high | Form | 0.4.74 to 0.4.119 |
| SI 413, soils S1 and S2, Z of 0.3 or more | 0.1 to 0.46 s | 25% high | Form | 0.4.74 to 0.4.119 |

## How to spot one

1. Open the model in ETABS or SAP2000 and go to Define > Functions > Response Spectrum.
2. Look for a function that should be a code's but is shown as **User Defined** (ETABS) or **User** (SAP2000), with a list of points and no code inputs. That is how CSI ProMax saved these.
3. If you typed the points yourself, or imported them, the function is not one of these.

## How to put it right

1. In the program, add a new response spectrum function of the code itself, with your own inputs.
2. Compare its points with the old function's at the periods of your model's main modes. If they agree, nothing is wrong.
3. If they do not, pick the new function in each response spectrum load case. Keep the scale factor only if the old points were in the same terms: for IS 1893 the program's own function already includes Z, I and R, and the assistant's points were Sa/g alone.
4. Run the model again and check the design again.

Updating CSI ProMax does not change a function that is already in a model.

## Limits of this check

- ASCE 7-16, ASCE 7-22, UBC 97, NBCC 2015 and IS 1893:2002 agree with ETABS as the assistant makes them.
- SAP2000 saves no points for a code's function, so its own curves were not compared.
- Codes not listed here agree with ETABS's functions, or could not be compared: the long periods of KDS 41 17 00, and SNiP KR 20-02 for soil I and vertical. NBCC 2015's form was within 1.5% (soils D and E at 5 and 10 s).
- ETABS itself changes two functions when a file is saved and opened again, also ones made by its own tables: Peru E.030 with an irregular structure (R is reduced by a quarter once more each time, seen in ETABS's own save) and NBCC 2015 (the value at 5 s becomes far too low). Check these two in the open model before a run.
- Eurocode 8-2004, vertical: ETABS's own plateau is 3.0/q, 20% above the code's design value of 2.5/q (EN 1998-1, 3.2.2.5). Our form had the code's value, so its points are 17% under ETABS's there, not under the code.
- Chile NCh2369, soil IV: ETABS's curve falls more slowly past 1.5 s (exponent 1.38) than the code value our form had (1.80), so our points are up to 47% under ETABS's at 6 s.
