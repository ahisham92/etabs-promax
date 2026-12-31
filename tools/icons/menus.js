// Writes every menu command of the page, for the three programs, to a file that bring.py reads.
//   node tools/icons/menus.js <a review pack .cpmx, any model> <menus.json>
const {chromium} = require("playwright"), fs = require("fs"), path = require("path");
(async () => {
  const [pack, out] = process.argv.slice(2), page = path.join(__dirname, "../../src/CsiProMax.Viewer/viewer.html"), b = await chromium.launch(), said = {};
  await Promise.all(["etabs", "sap2000", "safe"].map(async name => {
    const p = await b.newPage(); await p.goto("file://" + page); await p.setInputFiles("#file", pack); await p.waitForTimeout(2500);
    said[name] = await p.evaluate(name => {
      window.cpmLive = true; program = name; document.documentElement.dataset.program = name; buildBars();
      const out = [], walk = (list, at) => { for (const i of list || []) if (i) { const sub = Array.isArray(i[1]); out.push([at, i[0], sub ? ">" : String(i[1])]); if (sub) walk(i[1], at + ">" + i[0]); } };
      const m = menus(); for (const k in m) walk(m[k], k); return {out};
    }, name);
  }));
  fs.writeFileSync(out, JSON.stringify({etabs: said.etabs, sap2000: said.sap2000, safe: said.safe})); await b.close();
})();
