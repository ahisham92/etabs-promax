"""Writes the places and sizes of Cobalt's forms into viewer.html, between the "forms:" markers.

    python -I tools/forms/bring.py <cobalt-form-layouts.json>

The file holds, for each form of Cobalt (github.com/cubicrootofi/cobalt, by Joey, used with his approval; Ahmed 2027-01-01),
one line per box: kind | the line of the group it stands in | x | y | width | height | its words. jlFit() in viewer.html
matches them with our own form of the same title. Only titles our page has are kept. Joey's own program name is not among them.
"""
import json, pathlib, re, sys

PAGE = pathlib.Path(__file__).resolve().parents[2] / "src/CsiProMax.Viewer/viewer.html"
START, END = "// forms: start (tools/forms/bring.py writes this; do not edit by hand)\n", "// forms: end\n"


def norm(s):
    s = re.sub(r"&(?=\w)", "", s or "")
    return re.sub(r"\s*[:.…]+\s*$", "", re.sub(r"[\s\u00a0]+", " ", s)).strip().lower()


def main():
    page = PAGE.read_bytes().decode("utf-8")
    nl = "\r\n" if "\r\n" in page[:5000] else "\n"
    page = page.replace("\r\n", "\n")
    a, b = page.index(START) + len(START), page.index(END)
    words = norm(re.sub(r"[\s\u00a0]+", " ", page[:a] + page[b:]))
    out = {}
    for name, text in sorted(json.load(open(sys.argv[1], encoding="utf-8")).items()):
        head, *lines = text.split("\n")
        title, w, h = head.rsplit("|", 2)
        key = norm(title)
        if not key or key == "cobalt" or key not in words or not lines:
            continue
        if "undefined" in (w, h):  # his form takes its size from what stands in it: the farthest box and his margin of 12
            outer = [[int(float(v or 0)) for v in r[2:6]] for r in (l.split("|") for l in lines) if r[1] == ""]
            w, h = str(max(x + b for x, _, b, _ in outer) + 12), str(max(y + c for _, y, _, c in outer) + 12)
        out.setdefault(key, []).append("\n".join([w + "|" + h] + lines))
    rows = ",\n".join(json.dumps(k) + ": " + json.dumps(v, ensure_ascii=False, separators=(",", ":")).replace("</", "<\\/") for k, v in sorted(out.items()))
    page = page[:a] + "const joeyForms = {\n" + rows + "};\n" + page[b:]
    PAGE.write_bytes(page.replace("\n", nl).encode("utf-8"))
    print(len(out), "titles,", sum(map(len, out.values())), "forms,", len(rows) // 1024, "KB")


if __name__ == "__main__":
    main()
