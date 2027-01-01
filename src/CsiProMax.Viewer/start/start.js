// From Cobalt, by Joey (cubicrootofi), with the author's approval (Ahmed 2026-12-31).
// The Engine's page round this one sends { t: 'state', ... }: the recent models, the model to continue, the templates,
// the status and whether the page shows at startup. This page asks it to act with { t: 'new' | 'open' | 'import' |
// 'continue' | 'openPath' | 'show' | 'template' | 'pin' | 'remove' | 'try' | 'startup' | 'online' | 'docs' | 'close' | 'drop' }.
'use strict';
// The Engine's page this one is in; both come from the same local address.
const send = (m, files) => window.parent.stpAsk && window.parent.stpAsk(m, files);
const $ = id => document.getElementById(id);
let S = null; // the host's last state

// ---------- tabs ----------
document.querySelectorAll('.tab').forEach(b => b.addEventListener('click', () => showTab(b.dataset.tab)));
function showTab(name) {
  document.querySelectorAll('.tab').forEach(b => b.classList.toggle('active', b.dataset.tab === name));
  document.querySelectorAll('.pane').forEach(p => p.classList.toggle('active', p.id === 'pane-' + name));
}

// ---------- actions ----------
document.querySelectorAll('.action').forEach(b => b.addEventListener('click', () => send({ t: b.dataset.act })));
$('continueBtn').addEventListener('click', () => send({ t: 'continue' }));
$('showAtStartup').addEventListener('change', e => send({ t: 'startup', on: e.target.checked }));
$('online').addEventListener('change', e => send({ t: 'online', on: e.target.checked }));
$('openDocs').addEventListener('click', () => send({ t: 'docs' }));
$('closePage').addEventListener('click', () => send({ t: 'close' }));
$('search').addEventListener('input', () => renderCards());

// ---------- the host's state ----------
window.stpState = m => { S = m; render(); };
send({ t: 'ready' });

function render() {
  $('showAtStartup').checked = !!S.showAtStartup; $('online').checked = !!S.online;
  // the app's own New, Open and model file import icons in place of the drawn ones
  document.querySelectorAll('.action').forEach(b => {
    const src = S.icons && S.icons[b.dataset.act], old = b.querySelector('svg, img');
    if (!src || !old || (old.tagName === 'IMG' && old.src === src)) return;
    const img = document.createElement('img'); img.src = src; img.alt = '';
    old.replaceWith(img);
  });
  $('forProgram').textContent = 'for ' + S.program + ' models'; $('importKind').textContent = S.importKind;
  renderNews(); renderHandbook();
  const c = S.cont;
  $('continuePanel').hidden = !c;
  if (c) { $('continueName').textContent = c.name; $('continueView').textContent = c.view || c.folder; }
  renderChecks();
  renderMinis();
  renderCards();
  renderTemplates();
  renderStatus();
}

const esc = s => String(s ?? '').replace(/[&<>"']/g, ch => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[ch]));

function when(iso) {
  const d = new Date(iso), now = new Date(), days = Math.floor((now - d) / 864e5);
  const time = d.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
  if (d.toDateString() === now.toDateString()) return 'Today, ' + time;
  if (days < 2 && new Date(now - 864e5).toDateString() === d.toDateString()) return 'Yesterday, ' + time;
  return d.toLocaleDateString([], { year: 'numeric', month: 'short', day: 'numeric' });
}

const ICON = {
  model: '<svg viewBox="0 0 64 64"><path d="M10 50V20l22-10 22 10v30L32 60z M10 20l22 10 22-10 M32 30v30 M10 35l22 10 22-10" fill="none" stroke="#3b5f9c" stroke-width="2"/></svg>',
  pin: '<svg viewBox="0 0 16 16"><path d="M5 1h6l-1 5 3 3H3l3-3z M8 9v6" fill="none" stroke="#333" stroke-width="1.3"/></svg>',
  pinned: '<svg viewBox="0 0 16 16"><path d="M5 1h6l-1 5 3 3H3l3-3z" fill="#3399ff" stroke="#3399ff" stroke-width="1.3"/><path d="M8 9v6" stroke="#3399ff" stroke-width="1.3"/></svg>',
  remove: '<svg viewBox="0 0 16 16"><path d="M3 3l10 10M13 3L3 13" stroke="#333" stroke-width="1.6"/></svg>',
  template: '<svg viewBox="0 0 64 64"><path d="M8 52h48M14 52V18M30 52V18M46 52V18M8 18h48M8 30h48M8 42h48" fill="none" stroke="#3b5f9c" stroke-width="2"/></svg>',
};

// ---------- Recent Models beside the news, two in a row, each with its picture over its name ----------
function renderMinis() {
  $('minis').innerHTML = (S.recent || []).map((r, k) => `<button class="mini${r.exists ? '' : ' missing'}" data-k="${k}" title="${esc(r.path)}${r.exists ? '' : ' (not found)'}">
      <span class="shot" ${r.thumb ? `style="background-image:url('${esc(r.thumb)}')"` : ''}></span><b>${esc(r.name)}</b></button>`).join('');
}
$('minis').addEventListener('click', e => { const b = e.target.closest('.mini'), r = b && S.recent[+b.dataset.k]; if (r && r.exists) send({ t: 'openPath', path: r.path }); });

// ---------- 1: recent models as cards ----------
function renderCards() {
  if (!S) return;
  const q = $('search').value.trim().toLowerCase();
  const all = S.recent || [];
  const list = all.filter(r => !q || (r.name + ' ' + r.folder).toLowerCase().includes(q));
  $('count').textContent = all.length ? (q ? `${list.length} of ${all.length}` : `${all.length} model${all.length === 1 ? '' : 's'}`) : '';
  $('empty').hidden = all.length > 0;
  $('cards').innerHTML = list.map((r, k) => {
    const stats = [r.program !== S.program ? r.program : null, r.stories ? `${r.stories} stor${r.stories === 1 ? 'y' : 'ies'}` : null,
      r.gridX && r.gridY ? `${r.gridX} × ${r.gridY} grid` : null,
      r.frames ? `${r.frames} frames` : null, r.shells ? `${r.shells} shells` : null].filter(Boolean).join(' · ');
    const badges = [
      r.pinned ? '<span class="badge pin">PINNED</span>' : '',
      !r.exists ? '<span class="badge gone">FILE NOT FOUND</span>' : '',
      r.analysed ? '<span class="badge ok">ANALYSED</span>' : '',
      r.warnings && r.warnings.length ? `<span class="badge warn">${r.warnings.length} WARNING${r.warnings.length === 1 ? '' : 'S'}</span>` : '',
    ].join('');
    const thumb = r.thumb ? `style="background-image:url('${esc(r.thumb)}')"` : '';
    return `<div class="card${r.exists ? '' : ' missing'}" data-k="${all.indexOf(r)}" title="${esc(r.path)}">
      <div class="thumb" ${thumb}>${r.thumb ? '' : ICON.model}</div>
      <div class="meta">
        <div class="name">${esc(r.name)}</div>
        <div class="folder">${esc(r.folder)}</div>
        <div class="when">${esc(when(r.used))}</div>
        ${stats ? `<div class="stats">${esc(stats)}</div>` : ''}
        ${badges ? `<div class="badges">${badges}</div>` : ''}
      </div>
      <div class="tools">
        <button data-do="pin" title="${r.pinned ? 'Unpin' : 'Pin to the list'}">${r.pinned ? ICON.pinned : ICON.pin}</button>
        <button data-do="remove" title="Remove from the list">${ICON.remove}</button>
      </div>
    </div>`;
  }).join('');
}
$('cards').addEventListener('click', e => {
  const card = e.target.closest('.card'); if (!card) return;
  const r = S.recent[+card.dataset.k]; if (!r) return;
  const act = e.target.closest('[data-do]');
  if (act) { e.stopPropagation(); send(act.dataset.do === 'pin' ? { t: 'pin', path: r.path, on: !r.pinned } : { t: 'remove', path: r.path }); return; }
  if (r.exists) send({ t: 'openPath', path: r.path });
});

// ---------- 5: what Check Model found in the last model ----------
function renderChecks() {
  const r = (S.recent || []).find(x => x.exists);
  const box = $('checks');
  if (!r || !r.warnings || !r.warnings.length) { box.hidden = true; return; }
  const shown = r.warnings.slice(0, 4);
  box.innerHTML = `<h4>${esc(r.name)}: Check Model found ${r.warnings.length} problem${r.warnings.length === 1 ? '' : 's'} when it was last checked</h4>
    <ul>${shown.map(w => `<li>${esc(w)}</li>`).join('')}${r.warnings.length > shown.length ? `<li>and ${r.warnings.length - shown.length} more</li>` : ''}</ul>
    <button id="showChecks">OPEN AND SHOW...</button>`;
  box.hidden = false;
  $('showChecks').addEventListener('click', () => send({ t: 'show', path: r.path }));
}

// ---------- 3: templates ----------
function renderTemplates() {
  $('templates').innerHTML = (S.templates || []).map(t => `<button class="tpl" data-id="${esc(t.id)}">
      <div class="pic" ${t.img ? `style="background-image:url('${t.img}')"` : ''}>${t.img ? '' : ICON.template}</div>
      <span>${esc(t.name)}</span></button>`).join('');
}
$('templates').addEventListener('click', e => { const b = e.target.closest('.tpl'); if (b) send({ t: 'template', id: b.dataset.id }); });

// ---------- 9: engine and display status ----------
function gpuName() {
  try {
    const gl = document.createElement('canvas').getContext('webgl2') || document.createElement('canvas').getContext('webgl');
    if (!gl) return null;
    const ext = gl.getExtension('WEBGL_debug_renderer_info');
    const name = ext ? gl.getParameter(ext.UNMASKED_RENDERER_WEBGL) : gl.getParameter(gl.RENDERER);
    // ANGLE wraps it: "ANGLE (AMD, AMD Radeon(TM) Graphics (0x0000164E) Direct3D11 vs_5_0 ps_5_0, D3D11)": the part
    // after the vendor, without the device id and the Direct3D details
    let s = String(name);
    const a = /^ANGLE \((.*)\)$/.exec(s);
    if (a) { const parts = a[1].split(', '); s = parts.length > 1 ? parts.slice(1, -1).join(', ') || parts[1] : parts[0]; }
    s = s.replace(/\s*\(0x[0-9a-f]+\)/i, '').replace(/\s+Direct3D.*$/i, '').trim();
    return s + (gl instanceof WebGL2RenderingContext ? ' (WebGL 2)' : ' (WebGL 1)');
  } catch { return null; }
}
const GPU = gpuName();
function renderStatus() {
  const e = S.engine || {};
  const row = (k, v, ok) => `<dt>${esc(k)}</dt><dd title="${esc(v)}">${ok === undefined ? '' : `<span class="dot ${ok ? 'ok' : 'bad'}"></span>`}${esc(v)}</dd>`;
  $('releaseNote').textContent = e.app ? 'CSI ProMax ' + e.app : '';
  $('status').innerHTML = [
    row('Processors', `${e.cpus} logical`),
    row('3-D view', GPU || 'no WebGL: drawn as lines only', !!GPU),
    row('WebView2', e.webview || 'not found', !!e.webview),
    row('CSI ProMax', e.app || ''),
  ].join('');
}

// ---------- 4: what's new, and the handbook ----------
// each item: date, title, text, and optionally try (a menu path the TRY IT link runs) and tryText
let newsDone = false;
function renderNews() {
  const items = S.news || []; if (newsDone) return; newsDone = true;
  $('news').innerHTML = items.map(n => `<article>
      <div class="when">
      <div class="date">${esc(new Date(n.date + 'T12:00').toLocaleDateString([], { year: 'numeric', month: 'short', day: 'numeric' }))}</div></div>
      <div><h4>${esc(n.title)}</h4><p>${esc(n.text)}</p>
      ${n.try ? `<button class="link" data-try="${esc(n.try)}">TRY IT: ${esc(n.tryText || n.try)}...</button>` : ''}</div>
    </article>`).join('');
  if (items.length) $('newsNote').textContent = 'Updated ' + new Date(items[0].date + 'T12:00').toLocaleDateString([], { month: 'short', day: 'numeric' });
}
// ---------- the handbook, kept in the app so it reads with no internet ----------
function renderHandbook() {
  const q = $('hbSearch').value.trim().toLowerCase(), keys = s => esc(s).replace(/\[([^\]]+)\]/g, '<kbd>$1</kbd>');
  const list = (S.handbook || []).filter(h => (!h.programs || h.programs.includes(S.programKey)) && (!q || (h.title + ' ' + h.text).toLowerCase().includes(q)));
  $('handbook').innerHTML = list.map(h => `<article><div><h4>${esc(h.title)}</h4><p>${keys(h.text)}</p>${h.try ? `<button class="link" data-try="${esc(h.try)}">SHOW ME: ${esc(h.tryText || h.try)}...</button>` : ''}</div></article>`).join('') || '<p class="empty">Nothing in the handbook has those words.</p>';
}
$('hbSearch').addEventListener('input', () => S && renderHandbook());
$('handbook').addEventListener('click', e => { const b = e.target.closest('[data-try]'); if (b) send({ t: 'try', menu: b.dataset.try }); });
$('news').addEventListener('click', e => {
  const b = e.target.closest('[data-try]'); if (b) send({ t: 'try', menu: b.dataset.try }); });

// ---------- 2: drop a model file anywhere ----------
let dragDepth = 0;
const isFile = e => e.dataTransfer && Array.from(e.dataTransfer.types || []).includes('Files');
window.addEventListener('dragenter', e => { if (!isFile(e)) return; e.preventDefault(); dragDepth++; $('drop').hidden = false; });
window.addEventListener('dragleave', e => { if (!isFile(e)) return; if (--dragDepth <= 0) { dragDepth = 0; $('drop').hidden = true; } });
window.addEventListener('dragover', e => { e.preventDefault(); if (e.dataTransfer) e.dataTransfer.dropEffect = 'copy'; });
window.addEventListener('drop', e => {
  e.preventDefault(); dragDepth = 0; $('drop').hidden = true;
  const files = e.dataTransfer && e.dataTransfer.files;
  if (files && files.length) send({ t: 'drop' }, files);
});
