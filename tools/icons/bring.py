"""Brings Cobalt's icons into viewer.html in one go, instead of command by command (Ahmed 2026-12-31: "Create a script to transfer
his to ours for easiness of things"). The icons are Cobalt's own drawings, by Joey (cubicrootofi), used with the author's approval.

    python -I tools/icons/bring.py <folder of Cobalt's files> <menus.json> [--check]

menus.json is what tools/icons/menus.js writes: every menu command of the page, for the three programs. For each command the script takes the
icon Cobalt gives the same command (Ui/MenuIcons.cs), or the one rules.py names, or draws one with own.py. It writes only the icons
used, once each, under names made from the menu's words, and says which commands are left without one.
"""
import collections
import importlib.util
import json
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
PAGE = os.path.join(HERE, '..', '..', 'src', 'CsiProMax.Viewer', 'viewer.html')


def load(name, path):
    spec = importlib.util.spec_from_file_location(name, path)
    m = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(m)
    return m


def norm(s):
    """A label or path as the page looks it up (iconKey in viewer.html does the same)."""
    s = re.sub(r'<[^>]*>|\([^)]*\)|\.\.\.', '', s.lower().replace('\xa0', ' ').replace('&amp;', '&'))
    return re.sub(r'\s+', ' ', re.sub(r'\s*>\s*', '>', s)).strip()


def loose(s):
    s = re.sub(r'\b(etabs|sap2000|safe|cobalt) (?=database|text|\.e2k)', '', norm(s)).replace('view/revise ', '')
    return re.sub(r'[^a-z0-9>]+', ' ', s).strip()


def main(folder, menus, check):
    h = load('icons', os.path.join(folder, 'tools', 'IconRender', 'icons.py'))
    # Letters and figures their pixel fonts lack.
    h.GLYPHS3.update({'U': '101101101101111', 'V': '101101101101010', 'W': '101101111111101', 'Y': '101101010010010', 'Z': '111001010100111', '0': '111101101101111', '1': '010110010010111', '4': '101101111001001', '5': '111100111001111', '6': '111100111101111'})
    h.GLYPHS5.update({'V': '10001 10001 10001 10001 10001 01010 00100', 'W': '10001 10001 10001 10101 10101 11011 10001', 'Y': '10001 10001 01010 00100 00100 00100 00100', 'Z': '11111 00001 00010 00100 01000 10000 11111',
                      '0': '01110 10001 10011 10101 11001 10001 01110', '1': '00100 01100 00100 00100 00100 00100 01110', '4': '00010 00110 01010 10010 11111 00010 00010', '5': '11111 10000 11110 00001 00001 10001 01110', '6': '01110 10000 11110 10001 10001 10001 01110'})
    own = load('own', os.path.join(HERE, 'own.py')).own(h)
    rules = load('rules', os.path.join(HERE, 'rules.py'))
    # Cobalt's list: "File/Open..." => "name".
    theirs, leaf = {}, collections.defaultdict(collections.Counter)
    for p, i in re.findall(r'"([^"\n]+/[^"\n]+)"\s*=>\s*"(\w+)"', open(os.path.join(folder, 'Ui', 'MenuIcons.cs'), encoding='utf-8').read()):
        parts = [loose(x) for x in re.split(r'(?<=[^/])/(?=[A-Z.0-9])', p)]
        theirs.setdefault(' '.join(parts), i)
        leaf[parts[0], parts[-1]][i] += 1
        leaf[parts[0], ' '.join(parts[1:])][i] += 1

    def find(key):
        for rx, i in rules.RULES:
            if re.search(rx, key):
                return i
        parts = [loose(x) for x in key.split('>')]
        got = theirs.get(' '.join(parts)) or (leaf.get((parts[0], parts[-1])) or collections.Counter()).most_common(1)
        if got:
            return got if isinstance(got, str) else got[0][0]
        return next((i for rx, i in rules.LATER if re.search(rx, key)), None)

    icon, bare = {}, collections.defaultdict(list)
    said = json.load(open(menus, encoding='utf-8'))
    for program, m in said.items():
        for path, label, _ in m['out']:
            key = norm(path + '>' + label)
            icon[key] = icon.get(key) or find(key)
            if not icon[key]:
                bare[program].append(key)

    # Names made from the menu's words, not from the program's inner ones.
    names, bodies = {}, {}

    def name_of(i):
        if i in names:
            return names[i]
        if i[0] == '+':
            n, body = 'x-' + i[1:].lower().replace('_', '-'), own[i[1:]]()
        else:
            text = open(os.path.join(folder, 'Resources', 'Icons', i + '.svg'), encoding='utf-8').read()
            said_ = re.sub(r'\s+', ' ', re.search(r'<!--\s*\w+:\s*(.*?)-->', text, re.S)[1])
            n = re.sub(r'[^a-z0-9]+', '-', said_.split(': ')[0].lower()).strip('-')[:60].strip('-')
            # Only the drawing: the project folder adds a record of the file itself (<metadata>), which holds for the whole file alone.
            body = re.sub(r'<!--.*?-->|<metadata>.*?</metadata>|<defs>.*?</defs>|</?svg[^>]*>', '', text, flags=re.S)
            clip = ''.join(re.findall(r'<clipPath.*?</clipPath>', text, re.S))
            body = clip + body
        base, k = n, 2
        while n in bodies:
            n, k = f'{base}-{k}', k + 1
        body = re.sub(r' data-(?:text|box)="[^"]*"', '', body)
        body = re.sub(r'(url\(#|\bid=")', r'\1ci-', re.sub(r'\s*\n\s*', '', body))
        names[i], bodies[n] = n, body.strip()
        return n

    bars = {k: name_of(i) for k, i in rules.BARS.items()}
    full = {k: name_of(i) for k, i in sorted(icon.items()) if i}
    # The shortest key that is still right: the command alone, the menu and the command, or its whole path.
    by1, by2 = collections.defaultdict(set), collections.defaultdict(set)
    for k, n in full.items():
        by1[k.split('>')[-1]].add(n)
        by2[k.split('>')[0] + '>' + k.split('>')[-1]].add(n)
    table = {}
    for k, n in full.items():
        one, two = k.split('>')[-1], k.split('>')[0] + '>' + k.split('>')[-1]
        table[one if len(by1[one]) == 1 else two if len(by2[two]) == 1 else k] = n
    defs = ''.join(re.sub(r'\bid="', 'id="ci-', d) for d in h.DEFS.values())
    symbols = '\n'.join(f'<symbol id="i-{n}" viewBox="0 0 20 20">{b}</symbol>' for n, b in sorted(bodies.items()))
    sheet = f'<svg id="iconSheet" width="0" height="0" aria-hidden="true"><defs>{defs}</defs>\n{symbols}\n</svg>'
    by_icon = collections.defaultdict(list)
    for k, n in table.items():
        by_icon[n].append(k)
    lines = ',\n  '.join(json.dumps(n) + ': ' + json.dumps('|'.join(sorted(v)), ensure_ascii=False) for n, v in sorted(by_icon.items()))
    # The larger pictures, each with its own colours: the names inside one are its own, so two on one form don't mix.
    pictures = {}
    for k, i in rules.PICTURES.items():
        t = open(os.path.join(folder, 'Resources', 'Templates', 'svg', i + '.svg'), encoding='utf-8').read()
        t = re.sub(r'\s*\n\s*', '', re.sub(r'<!--.*?-->|<metadata>.*?</metadata>| (?:width|height)="[^"]*"(?=[^<]*viewBox)| xmlns:\w+="[^"]*"', '', t, flags=re.S))
        n = 'cp' + str(len(pictures))
        pictures[k] = re.sub(r'(url\(#|\bid="|href="#)', lambda m: m[1] + n + '-', t).strip()
    script = 'const iconBars = ' + json.dumps(bars) + ';\nconst iconMenus = {\n  ' + lines + '\n};\nconst iconPictures = {\n  ' + ',\n  '.join(json.dumps(k) + ': ' + json.dumps(t) for k, t in pictures.items()) + '\n};'
    page = open(PAGE, encoding='utf-8', newline='').read()
    new = page
    for tag, a, b, text in (('sheet', '<!-- icons: made by tools/icons/bring.py -->', '<!-- icons end -->', sheet), ('table', '// icons: made by tools/icons/bring.py', '// icons end', script)):
        i, j = new.index(a) + len(a), new.index(b)
        new = new[:i] + '\n' + text + '\n' + new[j:]
    for p in said:
        n = len(said[p]['out'])
        print(f'{p}: {n - len(bare[p])} of {n} menu commands have an icon' + (': none for ' + '; '.join(bare[p]) if bare[p] else ''))
    print(f'{len(bodies)} icons ({sum(1 for i in names if i[0] == "+")} drawn by own.py), {len(symbols) // 1024} KB, {len(pictures)} larger pictures; unused of own.py: {sorted(set(own) - {i[1:] for i in names if i[0] == "+"})}')
    if check:
        return 0 if new == page else 'viewer.html is not what the script writes'
    open(PAGE, 'w', encoding='utf-8', newline='').write(new)


if __name__ == '__main__':
    sys.exit(main(sys.argv[1], sys.argv[2], '--check' in sys.argv))
