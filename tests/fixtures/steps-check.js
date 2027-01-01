// Each step of a wind of 12 directions as a case of its own in the viewer (viewer.html: readCaseSteps, caseKey, readDrifts, the story response
// and the wall reactions), from the tables a run makes of ETABS's result files (SteppedResultsTests.cs).
P = {tables: JSON.parse(require("fs").readFileSync(process.argv[2], "utf8"))};
const near = (a, b, w) => { if (!(Math.abs(a - b) <= 1e-9 * Math.max(1, Math.abs(b)))) throw new Error(w + ": " + a + ", the table has " + b); }, yes = (v, w) => { if (!v) throw new Error(w); };
readCaseSteps();
yes(caseSteps.size === 18 && caseSteps.has("WA \u00B7 Step 12") && caseSteps.has("EQ \u00B7 Step 6") && !caseSteps.has("EQ1 \u00B7 Step 1"), "the steps known: " + [...caseSteps]);
const rows = (name, step, more) => { const t = P.tables[name + " (Step by Step)"], c = t.fields.indexOf("OutputCase"), n = t.fields.indexOf("StepNumber"); return [t, t.rows.filter(r => r[c] === "WA" && r[n] === String(step) && more(r, t.fields))]; };
readDrifts();
let [t, r] = rows("Story Drifts", 8, (x, f) => x[0] === "Story2" && x[f.indexOf("Direction")] === "Y"); near(drifts.get("WA \u00B7 Step 8").get("Y|Story2"), Math.abs(+r[0][t.fields.indexOf("Drift")]), "drift of step 8");
yes(!drifts.has("WA") && drifts.has("EQ1"), "the steps are not taken for the load case's own drift");
etrReadWallReactions(); [t, r] = rows("Integrated Wall Reactions", 3, () => true); near([...wallReacts.get("WA \u00B7 Step 3").values()][0][0], +r[0][t.fields.indexOf("FX")], "wall reaction of step 3");
yes(wallReacts.has("WA"), "the load case's largest is still there");
const of = (type, step) => etrStoryData({type, case: "WA \u00B7 Step " + step, top: "Story3", bottom: "Base", diaph: "SEMI"}).series;
[t, r] = rows("Story Forces", 5, (x, f) => x[0] === "Story1" && x[f.indexOf("Location")] === "Bottom"); near(of("Story shears", 5)[1].pts[0].v, +r[0][t.fields.indexOf("VY")], "shear of step 5");
[t, r] = rows("Diaphragm Center Of Mass Displacements", 2, x => x[0] === "Story3"); near(of("Diaph CM displ", 2)[1].pts.at(-1).v, +r[0][t.fields.indexOf("UY")], "centre of mass at step 2");
[t, r] = rows("Story Max Over Avg Displacements", 9, (x, f) => x[0] === "Story3" && x[f.indexOf("Direction")] === "X"); near(of("Max story displ", 9)[0].pts.at(-1).v, +r[0][t.fields.indexOf("Maximum")], "displacement of step 9");
yes(etrWallForceTables("pier").length === 2, "the piers' steps are in the diagram's tables");
