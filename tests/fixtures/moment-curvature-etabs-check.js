// The Engine's moment-curvature curve against ETABS 23.2's own tables (MC1.EDB, read from Ahmed's PC on 2027-01-01): C7 a steel I in the concrete, C9 a concrete
// with a user curve, C10 Park's rebar; P 0 at 0 degrees and P -1000 kN at 30. "other": points ETABS took at half a step, or its last one, where its own search ends.
const fs = require("fs"), own = JSON.parse(fs.readFileSync(process.argv[2], "utf8")), tok = l => l.match(/"[^"]*"|\S+/g) || [], M = {};
for (const l of own.materials) { const t = tok(l), n = t[1].replace(/"/g, ""), m = M[n] = M[n] || {name: n, type: "", values: {}, texts: {}, tables: {"User Stress-Strain Curves": []}}, kv = {};
  for (let i = 2; i + 1 < t.length; i += 2) kv[t[i]] = t[i + 1].replace(/"/g, ""); if (kv.TYPE) m.type = kv.TYPE;
  if (kv.STRAIN != null) { m.tables["User Stress-Strain Curves"].push({Strain: String(kv.STRAIN * m.values.FC / m.values.E), Stress: String(kv.STRESS * m.values.FC)}); continue; }
  for (const k in kv) isNaN(kv[k]) ? m.texts[k] = kv[k] : m.values[k] = +kv[k]; }
sdMatTable = Object.values(M); const bars = [{name: "25", diameter: 25, area: 490.9}, {name: "10", diameter: 10, area: 78.5}]; let seen = 0;
for (const c of own.curves) { const sd = sdParse(own.sections.map(tok).filter(t => t[1] === `"${c.section}"`).map(t => t.slice(2).join(" "))), r = sdMomentCurvature(sd, c.section === "C9" ? "CUSER" : "4000Psi", bars, {f: "N", l: "mm"}, c.P * 1000, c.angle);
  if (!r.pts || r.pts.length !== c.M.length || r.unseen) throw new Error(`${c.section} ${c.P}: ${r.why || r.unseen || r.pts.length}`);
  r.pts.forEach((p, i) => { if (c.other.includes(i)) return; if (!(Math.abs(p.m / 1e6 - c.M[i]) < 0.45)) throw new Error(`${c.section} ${c.P} point ${i}: ${p.m / 1e6}, ETABS ${c.M[i]}`); seen++; }); }
if (seen < 105) throw new Error("only " + seen + " points compared");
// The other steel shapes, not seen in ETABS: their plates fill their outline, and an I made of a channel's and a plate's pieces gives the I's own curve.
globalThis.sdOpt = {disc: 11.25};
const size = p => Math.abs(p.reduce((a, v, i) => { const w = p[(i + 1) % p.length]; return a + v[0] * w[1] - w[0] * v[1]; }, 0) / 2);
const shape = (type, kv) => ({known: true, ext: true, type, main: ["MATERIAL", "\"A992Fy50\"", "SHAPETYPE", `"${type}"`, ...Object.entries({XC: 0, YC: 0, ROT: 30, ...kv}).flatMap(([k, v]) => [k, String(v)])], subs: [], raw: [], edges: [], corners: [], poly: []});
for (const [type, kv] of [["STEEL CHANNEL", {D: 250, B: 100, TF: 14, TW: 9}], ["STEEL TEE", {D: 250, B: 200, TF: 14, TW: 9}], ["STEEL ANGLE", {D: 150, B: 100, TF: 12, TW: 10}], ["STEEL TUBE", {D: 250, B: 250, TF: 10, TW: 10}], ["STEEL PIPE", {D: 250, T: 10}], ["ARC", {R: 200, T: 20, SA: 120, ROTN: 90}]]) {
  const s = shape(type, kv), whole = sdOutline(s).reduce((a, p) => a + size(p) * (p.hole ? -1 : 1), 0), parts = sdSteelPlates(s).reduce((a, p) => a + size(p), 0);
  if (!(whole > 0) || Math.abs(whole - parts) > 1e-6 * whole) throw new Error(`${type}: its plates have ${parts}, its outline ${whole}`);
}
const c7 = own.sections.map(tok).filter(t => t[1] === '"C7"').map(t => t.slice(2).join(" ")), curve = f => { const sd = sdParse(c7); f(sd); return sdMomentCurvature(sd, "4000Psi", bars, {f: "N", l: "mm"}, 0, 0); };
const isI = s => s.type === "STEEL I/WIDE FLANGE", bare = curve(sd => { sd.shapes = sd.shapes.filter(s => !isI(s)); }), withI = curve(() => { }), tube = curve(sd => { sd.shapes = sd.shapes.filter(s => !isI(s)).concat(shape("STEEL TUBE", {D: 250, B: 250, TF: 14, TW: 4.5, ROT: 0})); });
if (!tube.unseen || !tube.pts) throw new Error("a tube has no curve: " + tube.why);
// A tube with the I's flanges and its web in two halves bends as the I does at 0 degrees.
tube.pts.forEach((p, i) => { if (i < 15 && Math.abs(p.m - withI.pts[i].m) > 0.02 * withI.pts[i].m) throw new Error(`tube point ${i}: ${p.m / 1e6}, the I ${withI.pts[i].m / 1e6}, bare ${bare.pts[i].m / 1e6}`); });
console.log("ok");
