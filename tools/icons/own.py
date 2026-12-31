"""The icons Cobalt has no picture for, drawn in its style with its own drawing helpers (icons.py, given as h).

SAP2000 and SAFE have commands ETABS lacks: cables, areas, solids, moving loads, constraints, foundations. Ahmed 2026-12-31:
"use his please all front end use Yousef", so these keep the same 20 px grid, colours and marks. Nothing here is copied from a
CSI program's own icons.
"""


def own(h):
    ink, line, f = h.INK, h.NEW_LINE, h.f
    text = lambda s, box, c='#FFFFFF': h.pixel_text(s, box, c)
    cable = lambda: (h.draped(2.5, 17.5, 4.5, 10) + h.joint(2.5, 4.5) + h.joint(17.5, 4.5))
    solid = lambda: h.iso_box(1.5, 7.5, 10.5, 10.5, 6.5, -6)
    area = lambda: (h.panel(2.5, 4.5, 14.5, 12) + h.corner_joints(2.5, 4.5, 14.5, 12))
    ball_and = lambda s: s
    cut_i = lambda: h.poly(h.i_shape(3, 2, 14, 16, tf=3, tw=3.2), 'url(#steel)', '#1F2938')
    truck = lambda: (f'  <path d="M1.5 6.5 H12 V14 H1.5 Z" fill="url(#mist)" stroke="{ink}"/>\n'
                     f'  <path d="M12 9 H15.5 L18.5 12 V14 H12 Z" fill="url(#etabs)" stroke="{ink}" stroke-linejoin="round"/>\n'
                     + ''.join(f'  <circle cx="{x}" cy="15" r="1.9" fill="url(#steel)" stroke="{ink}"/>\n' for x in (4.5, 8.5, 15.5)))
    lane = lambda: (h.poly([(6.5, 2), (12.5, 2), (18.5, 18), (0.5, 18)], 'url(#slate)', ink)
                    + '  <path d="M9.5 3 V5.5 M9.5 7.5 V11 M9.5 13 V17" stroke="#FFFFFF" stroke-width="1.5"/>\n')
    footing = lambda: (f'  <rect x="7.5" y="1.5" width="5" height="9.5" fill="url(#slate)" stroke="{ink}"/>\n'
                       f'  <rect x="2" y="11" width="16" height="4" fill="url(#mist)" stroke="{ink}"/>\n' + h.ground(1, 19, 15.8))
    strip_footing = lambda: h.iso_box(1.5, 13, 9, 4, 8, -8) + f'  <path d="M5.5 13 L13.5 5" stroke="{ink}" stroke-width="2.4"/>\n'
    tied = lambda: (f'  <path d="M4 15 L10 4.5 L16 15 Z" fill="#E3E9F1" stroke="{line}" stroke-width="1.4" stroke-dasharray="2.4 1.4"/>\n'
                    + h.click(4, 15, 2.1) + h.click(16, 15, 2.1) + h.click(10, 4.5, 2.1))
    pattern = lambda: (f'  <path d="M2.5 17.5 V13 L17.5 3 V17.5 Z" fill="url(#mist)" stroke="{ink}"/>\n'
                       + h.joint(2.5, 17.5) + h.joint(10, 17.5) + h.joint(17.5, 17.5))
    pushover = lambda word: (h.graph_axes() + h.curve('M2 17.5 L6 8 Q8 4.5 17.5 4')
                             + f'  <rect x="6" y="9.8" width="13.5" height="7" rx="1" fill="#3A5172"/>\n' + text(word, (6, 9.8, 13.5, 7)))
    contour = lambda: (h.panel(1.5, 3, 17, 14) + f'  <path d="M1.500 12 C6 7 9 16 18.500 9 V17 H1.500 Z" fill="url(#slate)" stroke="none"/>\n'
                       f'  <path d="M1.500 7.500 C7 3.500 10 11 18.500 5.500" fill="none" stroke="{line}" stroke-width="1.3"/>\n'
                       f'  <rect x="1.500" y="3" width="17" height="14" fill="none" stroke="{ink}"/>\n')
    bars_view = lambda: (h.graph_axes() + ''.join(h.panel(x, y, 3, 17 - y, 'url(#etabs)') for x, y in ((4, 11), (8.5, 7), (13, 3.5))))
    sun = (f'  <circle cx="10" cy="10" r="4" fill="url(#amber)" stroke="{ink}"/>\n'
           f'  <path d="M10 1.500 V4 M10 16 V18.500 M1.500 10 H4 M16 10 H18.500 M4 4 L5.800 5.800 M14.200 14.200 L16 16 M16 4 L14.200 5.800 M5.800 14.200 L4 16" stroke="{ink}" stroke-width="1.4" stroke-linecap="round"/>\n')
    moon = f'  <path d="M14.500 13.500 A7.500 7.500 0 1 1 9 2 A6 6 0 0 0 14.500 13.500 Z" fill="url(#steel)" stroke="{ink}"/>\n'
    keys = (f'  <rect x="1" y="5" width="18" height="10.500" rx="1.2" fill="url(#mist)" stroke="{ink}"/>\n'
            f'  <path d="M3.500 8 H5 M6.800 8 H8.300 M10.100 8 H11.600 M13.400 8 H16.500 M3.500 10.500 H6 M7.800 10.500 H9.300 M11.100 10.500 H12.600 M14.400 10.500 H16.500 M6 13 H14" stroke="{ink}" stroke-width="1.5"/>\n')
    mouse = (f'  <rect x="6" y="2" width="8.500" height="15.500" rx="4.200" fill="url(#mist)" stroke="{ink}"/>\n'
             f'  <path d="M6 8 H14.500 M10.250 2 V8" stroke="{ink}"/>\n  <rect x="9.300" y="3.800" width="1.900" height="3" rx="0.9" fill="url(#steel)"/>\n')
    panes = lambda n: ''.join(h.panel(x, y, w, t) + f'  <path d="M{f(x)} {f(y + 1)} H{f(x + w)}" stroke="{ink}" stroke-width="2"/>\n' for x, y, w, t in
                              {1: [(2, 3, 16, 14)], 2: [(1.5, 3, 8, 14), (10.5, 3, 8, 14)], 3: [(1.5, 3, 8, 14), (10.5, 3, 8, 6.5), (10.5, 10.5, 8, 6.5)],
                               4: [(1.5, 3, 8, 6.5), (10.5, 3, 8, 6.5), (1.5, 10.5, 8, 6.5), (10.5, 10.5, 8, 6.5)]}[n])
    swap = lambda: h.arrow_to(2, 7, 18, 7) + h.arrow_to(18, 14, 2, 14)
    strain = lambda: h.frame(3, 6.5, 17, 6.5) + h.line_arrow(3, 13, 17, 13, both=True, w=1.5)
    gravity = lambda: f'  <path d="M10 1.500 V6" stroke="{ink}" stroke-width="1.500"/>\n' + h.ball(10, 8, 4) + h.line_arrow(10, 12.5, 10, 19, w=1.8)
    pull = lambda: h.frame(5.5, 10, 14.5, 10) + h.line_arrow(4, 10, 0.5, 10, w=1.6) + h.line_arrow(16, 10, 19.5, 10, w=1.6)
    pressure = lambda: h.panel(12, 1.5, 5, 17, 'url(#slate)') + ''.join(h.line_arrow(2, y, 11.5, y, w=1.3) for y in (4, 8, 12, 16))
    water = lambda: (h.panel(1.5, 1.5, 17, 17) + ''.join(f'  <path d="M{x} {y} C{x + 2.4} {y + 3} {x + 2.4} {y + 5} {x} {y + 5} C{x - 2.4} {y + 5} {x - 2.4} {y + 3} {x} {y} Z" fill="url(#etabs)" stroke="{ink}" stroke-width="0.8"/>\n' for x, y in ((6, 3), (14, 5.5), (8.5, 11))))
    spin = lambda: h.panel(7, 6, 6, 8) + h.arc_arrow(10, 10, 7.6, -60, 200, w=1.8, head=3.6, spread=2.8)
    fire = (f'  <path d="M10 1.500 C11 5 16 7.500 16 12.500 A6 6 0 0 1 4 12.500 C4 9.500 6.500 8.500 7 6 C8.500 7 9.500 5 10 1.500 Z" fill="url(#red)" stroke="{ink}"/>\n'
            '  <path d="M10 10 C10.800 11.500 12.600 12.500 12.600 14.600 A2.600 2.600 0 0 1 7.400 14.600 C7.400 12.800 9.400 12 10 10 Z" fill="url(#amber)"/>\n')
    wave = lambda: f'  <path d="M1 9 C3 5 5 5 7 9 C9 13 11 13 13 9 C15 5 17 5 19 9 V18.500 H1 Z" fill="url(#mist)" stroke="{line}" stroke-width="1.4"/>\n'
    path_ = lambda: h.frame(3, 17, 8, 9) + h.frame(8, 9, 17, 4) + h.click(3, 17, 1.7) + h.click(8, 9, 1.7) + h.click(17, 4, 1.7)
    letter = lambda s: h.axes(4, 16, 13, 13, (9.5, 9.5)) + f'  <rect x="10" y="1" width="9" height="8" rx="1" fill="#3A5172"/>\n' + text(s, (10, 1, 9, 8))
    view = lambda s: (f'  <rect x="0.5" y="2.5" width="19" height="15" rx="1" fill="url(#paper)" stroke="{ink}"/>\n' + text(s, (1, 3, 18, 14), ink))
    eye = lambda b: (lambda: h.shown(b()))
    put = lambda b: (lambda: h.assign(b()))
    link = lambda: h._base(h.DEFINE, 'msDefineLinkSupportProperties')()
    fast = lambda b: h.shrink(b(), 0.3, 0.3, 0.7)
    schedule = lambda b: h.table_rows((2, 7, 12), x=1.5, w=11) + h.shrink(b(), 9.5, 9.5, 0.5)
    E = h.EMBLEM
    mark = lambda k, m: (lambda: h.shrink(k(), 0.3, 0.3, 0.68, 0.85) + h.MARK[m][0]())
    shell = lambda: h.iso_box(1.5, 7, 3, 12, 0, 0) + h.thin_slab(5, (6, -3.5), 1.5, 11, 3)
    return {
        'cable': cable, 'solid': solid, 'area': area, 'area-section': lambda: h.thin_slab(9.5, (6, -5.5), 1.5, 11, 5),
        'cable-assign': put(cable), 'solid-assign': put(solid), 'area-assign': put(area), 'cable-show': eye(cable), 'solid-show': eye(solid), 'area-show': eye(area),
        'cable-section': lambda: cable() + h.cog(10, 7.5, 4), 'solid-section': lambda: h.shrink(solid(), 0.3, 3.5, 0.8) + h.cog(15.5, 4.2, 3.8),
        'cable-pick': lambda: h.pick(cable()), 'cable-drop': lambda: h.pick(cable(), True), 'solid-pick': lambda: h.pick(solid()), 'solid-drop': lambda: h.pick(solid(), True),
        'area-pick': lambda: h.pick(area()), 'area-drop': lambda: h.pick(area(), True), 'tied-pick': lambda: h.pick(tied()), 'tied-drop': lambda: h.pick(tied(), True),
        'range-pick': lambda: h.pick(solid()), 'line-pick': lambda: h.pick(h.frame(3, 17, 11, 3) + h.frame(9, 17, 17, 3)), 'line-drop': lambda: h.pick(h.frame(3, 17, 11, 3) + h.frame(9, 17, 17, 3), True),
        'support-pick': lambda: h.pick(h.support(10, 6)), 'support-drop': lambda: h.pick(h.support(10, 6), True), 'support-show': lambda: h.support(10, 5), 'table-pick': lambda: h.pick(h.table_rows((2, 7, 12), x=2, w=15)),
        'link-frequency': lambda: h.shrink(link(), 0.3, 0.3, 0.68) + h.curve('M10 15 Q11.5 9 13 15 T16 15 T19 15', w=1.4),
        'truck': truck, 'trucks': lambda: h.shrink(truck(), 0, -2.5, 0.7) + h.shrink(truck(), 6, 6.5, 0.7), 'lane': lane, 'lane-show': eye(lane),
        'footing': footing, 'strip-footing': strip_footing, 'footings': lambda: h.shrink(footing(), 0, 0, 0.62) + h.shrink(footing(), 7.6, 7.2, 0.62),
        'constraint': tied, 'constraint-assign': put(tied), 'pattern': pattern, 'pattern-assign': put(pattern), 'coordinates': lambda: h.axes(4, 16, 14, 14, (10, 9)),
        'coordinates-x': lambda: letter('X'), 'coordinates-y': lambda: letter('Y'), 'coordinates-z': lambda: letter('Z'),
        'pushover-fd': lambda: pushover('F-D'.replace('-', '')), 'pushover-atc': lambda: pushover('ATC'), 'pushover-356': lambda: pushover('356'), 'pushover-440': lambda: pushover('440'), 'pushover-41': lambda: pushover('41'),
        'contour': contour, 'contour-shell': lambda: h.shrink(contour(), 0, 0, 0.8) + h.eye(14, 15.5, 10, 6.6), 'bars': bars_view, 'mode-shape': lambda: h.portal(0, h.LIGHT_GRID, True) + h.portal(3.5, line),
        'light': lambda: sun, 'dark': lambda: moon, 'keys': lambda: keys, 'mouse': lambda: mouse, 'panes-1': lambda: panes(1), 'panes-2': lambda: panes(2), 'panes-3': lambda: panes(3), 'panes-4': lambda: panes(4),
        'swap': swap, 'strain': strain, 'gravity': gravity, 'pull': pull, 'pressure': pressure, 'water': water, 'spin': spin, 'fireproof': lambda: fire, 'wave': wave, 'path': path_,
        'duplicate': lambda: h.panel(1.5, 1.5, 11, 11) + h.panel(6.5, 6.5, 11, 11, '#E3E9F1') + h.pointer(12.5, 8.8, 0.7), 'connect': lambda: h.frame(1.5, 10, 8.5, 10, False) + h.frame(11.5, 10, 18.5, 10, False) + h.click(10, 10, 2.4),
        'disconnect': lambda: h.frame(1.5, 10, 6.5, 10) + h.frame(13.5, 10, 18.5, 10) + f'  <path d="M10 3 V17" stroke="{line}" stroke-width="1.4" stroke-dasharray="2 1.4"/>\n',
        'curve-frame': lambda: f'  <path d="M2.500 16 Q3.500 4 17.500 4" fill="none" stroke="{ink}" stroke-width="1.8"/>\n' + h.joint(2.5, 16) + h.joint(17.5, 4) + h.cog(14, 14, 4),
        'trim': lambda: h.frame(1.5, 13, 12, 13) + f'  <path d="M12 13 H19" stroke="{line}" stroke-width="1.6" stroke-dasharray="2 1.4"/>\n  <path d="M15 3 V18" stroke="{ink}" stroke-width="1.6"/>\n',
        'solids-between': lambda: h.panel(1.5, 1.5, 5, 13) + h.shrink(solid(), 6.5, 5.5, 0.68), 'solid-faces': lambda: h.shrink(solid(), 0.3, 0.3, 0.75) + h.shrink(swap(), 9, 10, 0.55), 'solid-divide': lambda: h.iso_box(1.5, 7.5, 10.5, 10.5, 6.5, -6, 3) + f'  <path d="M6.700 7.500 V18" stroke="#5C6F8C" stroke-width="0.8"/>\n',
        'solid-spring': lambda: h.shrink(solid(), 3, 0, 0.6) + ''.join(h.spring(x, 11.5, 18, 1.4, 2) for x in (5.5, 10)) + h.ground(2, 15, 18), 'edge-ties': lambda: h.panel(1.5, 3, 8, 14) + h.panel(9.5, 3, 8, 14, '#E3E9F1') + ''.join(h.click(9.5, y, 1.5) for y in (3.5, 8, 12.5, 16.5)),
        'reference-line': lambda: f'  <path d="M2 17 L17 3" stroke="{line}" stroke-width="1.7" stroke-dasharray="4 1.4 1.2 1.4"/>\n' + h.cog(14.5, 14.5, 4), 'relabel': lambda: h.label_tag(1.5, 2.5, 13, 7) + h.turn_badge(),
        'influence': lambda: f'  <path d="M1.500 9 H18.500" stroke="{ink}" stroke-width="1.5"/>\n' + h.area('M1.5 9 Q6 -2 10 9 Q14 15 18.5 9 Z') + h.support(3.5, 9.5) + h.support(16.5, 9.5), 'virtual-work': lambda: h.frame(3, 16, 17, 16) + h.area('M3 15 Q10 0 17 15 Z'),
        'steps': lambda: h.table_rows((1.5, 5.5, 9.5, 13.5), x=1.5, w=11) + h.clock(), 'coverage': lambda: h.table_rows((2, 7, 12), x=1.5, w=11) + h.check_badge(), 'side-panel': lambda: h.panel(1.5, 2.5, 17, 15, '#FFFFFF') + h.panel(12.5, 2.5, 6, 15, 'url(#etabs)'), 'tooltip': lambda: h.pointer(2, 2, 0.9) + h.label_tag(8, 11, 11, 6.5),
        'solve-model': lambda: h.mesh() + h.play_badge(), 'plain-calculator': lambda: h.panel(4, 1.5, 12, 17, 'url(#slate)') + f'  <rect x="6" y="3.500" width="8" height="3.500" fill="#FFFFFF" stroke="{ink}" stroke-width="0.8"/>\n' + h.bars([(x, y) for x in (7, 10, 13) for y in (9.5, 12.5, 15.5)], 1), 'refresh-auto': lambda: h.arc_arrow(10, 10, 6, -40, 230) + h.play_badge(),
        'black-view': lambda: f'  <rect x="1.500" y="3" width="17" height="14" fill="#10161F" stroke="{ink}"/>\n  <path d="M5 14 V7 H15 V14" fill="none" stroke="#CBD7E6" stroke-width="1.4"/>\n', 'glass': lambda: h.shrink(solid(), 0, 1, 1).replace('url(#slate)', '#DCE5F0').replace('url(#mist)', '#F1F5FA'), 'extruded': lambda: h.iso_ibeam(1.5, 6.5, 9, 11, 8, -5),
        'three-d': lambda: view('3D'), 'two-d': lambda: view('2D'), 'view-xy': lambda: view('XY'), 'view-xz': lambda: view('XZ'), 'view-yz': lambda: view('YZ'), 'view-named': lambda: h.monitor() + h.label_tag(8.5, 11, 11, 6.5),
        'schedule-beam': lambda: schedule(E['steel']), 'schedule-column': lambda: schedule(E['concrete']), 'schedule-slab': lambda: schedule(E['slab']),
        'shell-design': shell, **{'shell-' + m: mark(shell, m) for m in ('pref', 'over', 'define', 'start', 'info', 'reset_over', 'delete')},
        'punching-show': mark(E['punch'], 'info'), 'design-any': mark(E['building'], 'start'), 'design-shown': mark(E['building'], 'info'), 'pier-show': mark(E['pier'], 'info'), 'spandrel-show': mark(E['spandrel'], 'info'),
        'wall-simplified': lambda: E['pier_section'](), 'wall-uniform': mark(E['pier_section'], 'define'), 'wall-general': mark(E['pier_section'], 'over'),
        **{'in-' + w.lower(): (lambda w=w, k=k: h.imported(w, k)) for w, k in FILES}, **{'out-' + w.lower(): (lambda w=w, k=k: h.exported(w, k)) for w, k in FILES},
    }


FILES = [('E2K', 'model'), ('S2K', 'model'), ('F2K', 'model'), ('FDB', 'model'), ('EDB', 'model'), ('CPMX', 'model'), ('TXT', 'table'), ('XML', 'table'), ('MDB', 'table'), ('XLS', 'table'), ('DXF', 'cad'), ('CIS2', 'cad'),
         ('IFC', 'cad'), ('STL', 'cad'), ('OBJ', 'cad'), ('WEB', 'cad'), ('P3D', 'cad'), ('EXR', 'cad'), ('SDNF', 'cad'), ('IGS', 'cad'), ('FWP', 'cad'), ('NAS', 'cad'), ('STD', 'cad'), ('SACS', 'cad'), ('SC3D', 'cad'), ('SAS', 'cad'), ('EMF', 'cad'), ('PDF', 'cad')]
