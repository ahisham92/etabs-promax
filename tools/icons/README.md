# The Engine's icons

The icons are Cobalt's own drawings, by Joey (cubicrootofi), used with the author's approval (Ahmed, 2026-12-31: "use his please all
front end use Yousef"). None is copied from a CSI program. `own.py` draws the ones Cobalt has no command for (cables, solids, moving
loads, foundations and the rest of SAP2000 and SAFE) in the same style.

After a new menu command, or a changed one:

```
node tools/icons/menus.js any-model.cpmx menus.json
python -I tools/icons/bring.py <folder with Cobalt's files> menus.json
```

The script gives each command Cobalt's icon for the same command, then what `rules.py` says, and names the commands left without one.
It writes the sheet and the two tables between the "icons: made by" marks in `viewer.html`; don't edit those by hand.
