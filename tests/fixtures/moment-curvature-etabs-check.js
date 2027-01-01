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
console.log("ok");
