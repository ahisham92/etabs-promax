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
[t, r] = rows("Diaphragm Center Of Mass Displacements", 2, x => x[0] === "Story3"); near(of("Diaph CM displ", 2)[1].pts.at(-1).v, 1000 * r[0][t.fields.indexOf("UY")], "centre of mass at step 2");
[t, r] = rows("Story Max Over Avg Displacements", 9, (x, f) => x[0] === "Story3" && x[f.indexOf("Direction")] === "X"); near(of("Max story displ", 9)[0].pts.at(-1).v, 1000 * r[0][t.fields.indexOf("Maximum")], "displacement of step 9");
yes(etrWallForceTables("pier").length === 2, "the piers' steps are in the diagram's tables");
// A story ETABS's table leaves out (next to no movement) has its point all the same, and the Base its 0: RS1P, Dead, picture displays-0102/b11-1 (F56, 2027-01-02).
P.tables["Story Max Over Avg Displacements"] = {name: "Story Max Over Avg Displacements", fields: ["Story", "OutputCase", "CaseType", "StepType", "StepNumber", "Direction", "Maximum", "Average", "Ratio"], rows: [["Story3", "Dead", "LinStatic", "", "", "Y", "0.002392", "0.001179", "2.029"], ["Story1", "Dead", "LinStatic", "", "", "X", "0.000047", "0.000022", "2.172"]]};
["a", "b", "c", "d"].forEach((n, i) => pointXyz.set(n, [0, 0, 3.5 * i]));
disp.set("Dead", new Map([["a", [0, 0, 0]], ["b", [0.000047, 0.000373, 0]], ["c", [-0.000056, 0.001274, 0]], ["d", [0.00005, 0.002392, 0]]]));
const line = k => etrStoryData({type: "Max story displ", case: "Dead", top: "Story3", bottom: "Base"}).series[k].pts.map(p => p.s + " " + +p.v.toFixed(6)).join(", ");
yes(line(0) === "Base 0, Story1 0.047, Story2 0.056, Story3 0.05", "Global X: " + line(0)); yes(line(1) === "Base 0, Story1 0.373, Story2 1.274, Story3 2.392", "Global Y: " + line(1));
disp.clear(); const lacks = etrStoryData({type: "Max story displ", case: "Dead", top: "Story3", bottom: "Base"}).lacks.join(", "); yes(lacks === "Story1 Y, Story2 X, Story2 Y, Story3 X", "without the joints' movements it says what is not there: " + lacks);
