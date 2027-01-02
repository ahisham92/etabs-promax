// SAP2000 26.3's pushover points worked out from its run's own files (PushoverPack) against its own tables, two demands of each kind (RS2W, 2026-12-31: the frame does
// not yield): every number to the last printed digit. Then a perfectly straight curve (RS2X): its two spectral points at 10% damping, and no coefficient target.
const fs = require("fs"), g = 9.80665, own = JSON.parse(fs.readFileSync(process.argv[2], "utf8")).cases.PUSHX, T = {}; let t = null;
for (const l of fs.readFileSync(table, "utf8").split(/\r?\n/).filter(Boolean).map(l => l.split("\t"))) if (l[0] === "TABLE") t = T[l[1].replace("Pushover Results - ", "")] = []; else t.push(l);
const u = own.joints.J32.map(x => x[0]), S = {v: own.shear.map(x => Math.hypot(...x)), d: u.map(x => x + own.starts.J32[0]), u, sums: own.x, w: own.mass[0] * g, g};
// Half of the last printed digit, and a little more where SAP2000 cuts a long number instead of rounding it.
const same = (v, s, w) => { const e = Math.abs(v - +s) / 10 ** -(s.split(".")[1] || "").length; if (!(e < 0.75)) throw new Error(`${w}: ${v}, SAP2000 ${s}`); };
let seen = 0; const check = (kind, set, r) => { const [H, ...all] = T[kind], rows = all.filter(x => x[0].endsWith("-" + set)); if (!r.vals) throw new Error(`${kind} ${set}: no point`);
  H.forEach((f, i) => { if (f in r.vals && rows[0][i]) { same(r.vals[f], rows[0][i], `${kind} ${set} ${f}`); seen++; } if (r.rows && f in r.rows[0]) rows.forEach((x, k) => { if (x[i]) { same(r.rows[k][f], x[i], `${kind} ${set} step ${k} ${f}`); seen++; } }); }); };
for (const [set, a, b, c] of [["P1", 1.1, 0.64, 0.4], ["P2", 5, 4.5, 4]]) {
  check("FEMA356", set, rwnSapTarget(S, {fema: true, sa: T => Math.min(a, b / T), ts: b / a})); check("ASCE 41-13 NSP", set, rwnSapTarget(S, {sa: T => rwn7(T, a, b, 8) / rwnB(5), a: 60}));
  check("ATC40", set, rwnSapSpectral(S, {ca: c, cv: c, damp: 5, kind: "B"})); check("FEMA440 Equivalent Linearization", set, rwnSapSpectral(S, {ca: c, cv: c, damp: 5}));
}
if (seen < 700) throw new Error("only " + seen + " numbers compared");
const w = 906.097, x = Array.from({length: 41}, (_, i) => 0.45 * i / 40), L = {v: x.map(d => 1415.2 / 0.45 * d), d: x, u: x, sums: x.map(d => { const q = d / 1.261803, part = 0.843979 * w / g; return [part * q, part * q * q]; }), w, g};
for (const kind of ["A", undefined]) { const p = rwnSapSpectral(L, {ca: 0.4, cv: 0.4, damp: 10, kind}).vals; for (const [k, v] of [["PPtDispl", 0.091419], ["PPtShear", 287.501], ["PPtSD", 0.072451], ["PPtSA", 0.375953], ["PPtTeff", 0.880794], ["PPtBeff", 0.1]]) if (Math.abs(p[k] / v - 1) > 3e-5) throw new Error(`straight ${k} ${p[k]}, SAP2000 ${v}`); }
if (rwnSapSpectral(L, {ca: 4, cv: 4, damp: 5}).vals || rwnSapTarget(L, {sa: T => 0.64 / T, ts: 0.58, fema: true}).vals || rwnSapTarget(L, {sa: T => 0.64 / T, a: 60}).vals) throw new Error("a point on a straight curve");
// The frame that yields (RS2Z: braces with a compression limit), six demands of each kind with every digit of SAP2000's: types A, B and C, 5 and 10% damping, site classes C and D. Two targets
// lie where the curve is still straight: those are not given. One lies past its end, where SAP2000 names the last step and goes on with C0 alone (ASCE 41-13, P2).
const Z = JSON.parse(fs.readFileSync(table.replace("rs2w.txt", "rs2z.json"), "utf8")), F = {C: {0.25: 1.2, 1: 1, 2: 1, 5: 1}, D: {0.25: 1.6, 1: 1.1, 2: 1, 5: 1}}, V = {C: {0.4: 1.4}, D: {0.1: 2.4, 0.4: 1.6, 0.8: 1.5, 3: 1.5}}, none = []; let two = 0;
for (const {kind, name, p, at0, ...steps} of Z.sets) { const damp = 100 * (p.Beff ?? p.AddDamp), a = p.Ss * (F[p.SiteClass] || {})[+p.Ss], b = p.S1 * (V[p.SiteClass] || {})[+p.S1], [bs, b1] = damp > 7 ? [1.3, 1.2] : [1, 1];
  const r = kind === "FEMA356" ? rwnSapTarget(Z.S, {fema: true, sa: T => Math.min(a / bs, b / b1 / T), ts: b * bs / a / b1}) : kind.startsWith("ASCE") ? rwnSapTarget(Z.S, {sa: T => rwn7(T, a, b, 8) / rwnB(damp), a: rwnSite["41"][p.SiteClass]}) : rwnSapSpectral(Z.S, {ca: +p.Ca, cv: +p.Cv, damp, kind: p.StructType});
  const near = (v, w, f) => { if (f in v) { if (!(Math.abs(v[f] - w) <= 1e-7 * Math.max(1e-3, Math.abs(w)))) throw new Error(`yielding, ${kind} ${name} ${f}: ${v[f]}, SAP2000 ${w}`); two++; } };
  if (r.vals) for (const [f, w] of Object.entries(at0)) near(r.vals, w, f); else none.push(kind.slice(0, 4) + name);
  for (const [k, x] of Object.entries(steps)) for (const [f, w] of Object.entries(x)) near(r.rows[+k.slice(2)], w, f); }
if (none.join() !== "FEMAP4,ASCEP4,ATC4P2,FEMAP2" || two < 365) throw new Error(`yielding: none for ${none}, ${two} numbers compared`);
// The family of demand spectra, read from its pictures of the same frame (the flat parts in g, and the 5% curve between 2 and 3 s), and the steps' Alpha and PF of its ATC-40 table.
const pic = (v, w, f) => { if (Math.abs(v - w) > 0.006) throw new Error(`family, ${f}: ${v}, its picture ${w}`); }, atc = rwnSapSpectral(Z.S, {ca: 0.4, cv: 0.4, damp: 5, kind: "B"}).rows, el = rwnSapSpectral(Z.S, {ca: 0.4, cv: 0.4, damp: 5}).rows;
[[5, 1], [10, 0.776], [15, 0.646], [20, 0.554]].forEach(([b, w]) => pic(rwnSapFamily(0.4, 0.4, b, 1, g)[1][1], w, "damping " + b)); [[1, 1], [1.5, 0.935], [2, 0.679], [2.5, 0.637]].forEach(([mu, w]) => { const {b, m} = rwnSapDuctile(el, mu, el[0].Teff, 5); pic(rwnSapFamily(0.4, 0.4, b, m, g)[1][1], w, "ductility " + mu); });
pic(rwnAt(rwnSapFamily(0.4, 0.4, 5, 1, g), 0.2418), 0.1704, "5% at 0.2418 m");
for (const [i, a, f] of [[0, 1, 1], [1, 0.879981, 1.2471], [3, 0.859752, 1.258215], [13, 0.7595, 1.263464]]) if (Math.abs(atc[i].Alpha - a) > 6e-7 || Math.abs(atc[i].PFPhi - f) > 6e-7) throw new Error(`step ${i}: ${atc[i].Alpha}, ${atc[i].PFPhi}`);
for (const [i, a] of [[0, 0], [3, 0.761126], [12, 0.081017]]) if (Math.abs(el[i].Alpha - a) > 6e-7) throw new Error(`step ${i}: ${el[i].Alpha}`);
// The options of the four forms against SAP2000's own tables of the same frame (REF6S and REF6T, 2027-01-01): dampings of 2 to 20%, every site class, own coefficients, an own behavior type,
// a spectrum function and soil-structure interaction, each through the parameters' own row; and the code's own numbers of FEMA 356's damping table.
const sets = JSON.parse(fs.readFileSync(table.replace("rs2w.txt", "ref6.json"), "utf8")), curve = [[0, 0.4], [0.1, 1], [0.6, 1], [1, 0.6], [2, 0.3], [4, 0.1]]; let many = 0;
const site = {A: [0.8, 0.8], B: [1, 1], C: [1, 1.4], D: [1.1, 1.6], E: [0.9, 2.4]}; // Fa and Fv at Ss 1 and S1 0.4, ASCE 7-10 Tables 11.4-1 and 11.4-2
for (const {kind, name, p, soil, fd, at, steps} of sets) { const [fa, fv] = site[p.SiteClass] || [], {o, why} = rwnSapAsk(kind, p, {g, ft: 3.280839895, spectrum: fa && p.DemandFrom !== "Function" ? {a: fa, b: 0.4 * fv, sa: T => rwn7(T, fa, 0.4 * fv, 8)} : null, fn: {points: curve, damping: fd}, soil}); if (why) throw new Error(`${kind} ${name}: ${why}`);
  const r = /ATC|440/.test(kind) ? rwnSapSpectral(Z.S, o) : rwnSapTarget(Z.S, o), eq = (v, w, f) => { if (v === undefined) return; if (!(Math.abs(v - w) <= 2e-7 * Math.max(1e-3, Math.abs(w)))) throw new Error(`options, ${kind} ${name} ${f}: ${v}, SAP2000 ${w}`); many++; }; if (!r.vals) throw new Error(`${kind} ${name}: no point`);
  for (const [f, w] of Object.entries(at)) eq(r.vals[f], w, f); for (const [k, x] of Object.entries(steps)) for (const [f, w] of Object.entries(x)) eq(r.rows[k][f], w, `${f} at step ${k}`); }
if (many < 800) throw new Error(`options: only ${many} numbers compared`); rwnFema356B(15).forEach((v, i) => { if (Math.abs(v - [1.55, 1.35][i]) > 1e-12) throw new Error("Table 1-6 " + v); });
// Curves that lose strength by heavy P-delta, one after gravity has moved the frame past its second step, and the straight part's dampings past ATC-40's own limits (RS28, 2027-01-01): eighty sets of every
// kind, the targets SAP2000 does not find (its search goes round) among them.
const R28 = JSON.parse(fs.readFileSync(table.replace("rs2w.txt", "rs28.json"), "utf8")), lost = []; let more = 0;
for (const {kind, case: of, name, p, fd, soil, at, steps} of R28.sets) { const tab = (t, v, x) => rwnAt(x.map((q, i) => [q, t[i]]), Math.min(x[4], Math.max(x[0], v))), own = p.Ss && p.DemandFrom !== "Function" ? [p.Ss * tab([1.6, 1.4, 1.2, 1.1, 1], +p.Ss, [0.25, 0.5, 0.75, 1, 1.25]), p.S1 * tab([2.4, 2, 1.8, 1.6, 1.5], +p.S1, [0.1, 0.2, 0.3, 0.4, 0.5])] : null; // site class D
  const {o, why} = rwnSapAsk(kind, p, {g, ft: 3.280839895, spectrum: own && {a: own[0], b: own[1], sa: T => rwn7(T, own[0], own[1], 8)}, fn: fd && {points: curve, damping: fd}, soil}); if (why) throw new Error(`${kind} ${name}: ${why}`);
  const r = /ATC|440/.test(kind) ? rwnSapSpectral(R28.S[of], o) : rwnSapTarget(R28.S[of], o), eq = (v, w, f) => { if (v === undefined) return; if (!(Math.abs(v - w) <= 1e-6 * Math.max(1e-3, Math.abs(w)))) throw new Error(`softening, ${kind} ${name} of ${of} ${f}: ${v}, SAP2000 ${w}`); more++; };
  if (!r.vals !== !at) throw new Error(`${kind} ${name} of ${of}: ${r.vals ? "a point SAP2000 does not find" : "no point"}`); if (!at) lost.push(kind.slice(0, 4) + name);
  for (const [f, w] of Object.entries(at || {})) eq(r.vals[f], w, f); for (const [k, x] of Object.entries(steps || {})) for (const [f, w] of Object.entries(x)) eq(r.rows[k][f], w, `${f} at step ${k}`); }
if (R28.sets.length !== 80 || lost.sort().join() !== "ASCEA3,ATC4A3,ATC4B3,ATC4C3,ATC4C3,ATC4C4,FEMAA3,FEMAA4,FEMAC3,FEMAC3" || more < 1500) throw new Error(`softening: ${R28.sets.length} sets, none for ${lost}, ${more} numbers`);
// Your own C2, C3 and Cm in FEMA 356, from the pictures of SAP2000's Calculated Items on the same frame (site class A, Ss 1, S1 0.4, 2027-01-02).
for (const [name, own, want] of [["C2", {UserC2: "Yes", C2: "1.3"}, {C0: 1.2681, C1: 1, C2: 1.3, C3: 1, Cm: 1, Sa: 0.7657, Alpha: 0.126, R: 1.6271, Vy: 423.2495, TDShear: 470.187, TDDispl: 0.054}],
  ["C3", {UserC3: "Yes", C3: "1.2"}, {C0: 1.2645, C1: 1, C2: 1, C3: 1, Cm: 1, Alpha: 0.2579, R: 1.7133, Vy: 401.9431, TDShear: 455.668, TDDispl: 0.042}],
  ["all three", {UserC2: "Yes", C2: "1.3", UserC3: "Yes", C3: "1.2", UserCm: "Yes", Cm: "0.9"}, {C0: 1.2679, C1: 1, C2: 1.2, C3: 1, Cm: 0.9, Alpha: 0.1465, R: 1.4785, Vy: 419.2008, TDShear: 465.387, TDDispl: 0.05}]]) {
  const {o, why, fresh} = rwnSapAsk("FEMA356", {Beff: "0.05", DemandFrom: "FEMA356", Ss: "1", S1: "0.4", SiteClass: "A", ...own}, {g, ft: 3.280839895, spectrum: {a: 0.8, b: 0.32, sa: T => rwn7(T, 0.8, 0.32, 8)}}), v = why ? {} : rwnSapTarget(Z.S, o).vals;
  for (const [f, w] of Object.entries(want)) if (!(Math.abs(v[f] - w) <= (/^TD/.test(f) ? 5.1e-4 : 5.1e-5)) || fresh.length) throw new Error(`own ${name}, ${f}: ${v[f]}, SAP2000 ${w}`); }
console.log("ok");
