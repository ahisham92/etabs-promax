// SAP2000 26.3's pushover points worked out from its run's own files (PushoverPack) against its own tables, two demands of each kind (RS2W, 2026-12-31: the frame does
// not yield): every number to the last printed digit. Then a perfectly straight curve (RS2X): its two spectral points at 10% damping, and no coefficient target.
const fs = require("fs"), g = 9.80665, own = JSON.parse(fs.readFileSync(process.argv[2], "utf8")).cases.PUSHX, T = {}; let t = null;
for (const l of fs.readFileSync(table, "utf8").split(/\r?\n/).filter(Boolean).map(l => l.split("\t"))) if (l[0] === "TABLE") t = T[l[1].replace("Pushover Results - ", "")] = []; else t.push(l);
const u = own.joints.J32.map(x => x[0]), S = {v: own.shear.map(x => Math.hypot(...x)), d: u.map(x => x + own.starts.J32[0]), u, sums: own.x, w: own.mass[0] * g, g};
// Half of the last printed digit, and a little more where SAP2000 cuts a long number instead of rounding it.
const same = (v, s, w) => { const e = Math.abs(v - +s) / 10 ** -(s.split(".")[1] || "").length; if (!(e < 0.75)) throw new Error(`${w}: ${v}, SAP2000 ${s}`); };
let seen = 0; const check = (kind, set, r) => { const [H, ...all] = T[kind], rows = all.filter(x => x[0].endsWith("-" + set)); if (!r.vals) throw new Error(`${kind} ${set}: no point`);
  H.forEach((f, i) => { if (f in r.vals && rows[0][i]) { same(r.vals[f], rows[0][i], `${kind} ${set} ${f}`); seen++; } if (r.rows && f in r.rows[0]) rows.forEach((x, k) => { if (x[i]) { same(r.rows[k][f], x[i], `${kind} ${set} step ${k} ${f}`); seen++; } }); }); };
const B = [[25, 0.67], [45, 0.53]];
for (const [set, a, b, c] of [["P1", 1.1, 0.64, 0.4], ["P2", 5, 4.5, 4]]) {
  check("FEMA356", set, rwnSapTarget(S, {fema: true, sa: T => Math.min(a, b / T), ts: b / a})); check("ASCE 41-13 NSP", set, rwnSapTarget(S, {sa: T => rwn7(T, a, b, 8) / rwnB(5), a: 60}));
  check("ATC40", set, rwnSapSpectral(S, {ca: c, cv: c, damp: 5, kappa: B})); check("FEMA440 Equivalent Linearization", set, rwnSapSpectral(S, {ca: c, cv: c, damp: 5}));
}
if (seen < 700) throw new Error("only " + seen + " numbers compared");
const w = 906.097, x = Array.from({length: 41}, (_, i) => 0.45 * i / 40), L = {v: x.map(d => 1415.2 / 0.45 * d), d: x, u: x, sums: x.map(d => { const q = d / 1.261803, part = 0.843979 * w / g; return [part * q, part * q * q]; }), w, g};
for (const kappa of [[[16.25, 1], [45, 0.77]], undefined]) { const p = rwnSapSpectral(L, {ca: 0.4, cv: 0.4, damp: 10, kappa}).vals; for (const [k, v] of [["PPtDispl", 0.091419], ["PPtShear", 287.501], ["PPtSD", 0.072451], ["PPtSA", 0.375953], ["PPtTeff", 0.880794], ["PPtBeff", 0.1]]) if (Math.abs(p[k] / v - 1) > 3e-5) throw new Error(`straight ${k} ${p[k]}, SAP2000 ${v}`); }
if (rwnSapSpectral(L, {ca: 4, cv: 4, damp: 5}).vals || rwnSapTarget(L, {sa: T => 0.64 / T, ts: 0.58, fema: true}).vals || rwnSapTarget(L, {sa: T => 0.64 / T, a: 60}).vals) throw new Error("a point on a straight curve");
console.log("ok");
