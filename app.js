'use strict';

// ---------- Podaci ----------
const STORAGE_KEY = 'fm-odrzavanje-v1';

const STATUS = {
  prijavljeno: 'Prijavljeno',
  u_toku: 'U toku',
  ceka: 'Čeka deo / izvođača',
  zavrseno: 'Završeno',
};
const PRIORITET = { nizak: 'Nizak', srednji: 'Srednji', visok: 'Visok', hitan: 'Hitan' };
const PRIO_RANK = { hitan: 0, visok: 1, srednji: 2, nizak: 3 };
const TIP = { kvar: 'Kvar', preventiva: 'Preventiva', ostalo: 'Ostalo' };

let db = load();

function load() {
  try {
    const d = JSON.parse(localStorage.getItem(STORAGE_KEY));
    if (d && Array.isArray(d.nalozi) && Array.isArray(d.planovi)) return d;
  } catch (e) { /* prazno */ }
  return { nalozi: [], planovi: [], brojac: 0 };
}
function save() {
  localStorage.setItem(STORAGE_KEY, JSON.stringify(db));
  render();
  if (modelModule) modelModule.onDataChanged();
}
function newId() { return Date.now().toString(36) + Math.random().toString(36).slice(2, 7); }

// ---------- Datumi (lokalno vreme, format YYYY-MM-DD) ----------
function today() { return toISO(new Date()); }
function toISO(d) {
  const p = n => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())}`;
}
function addDays(iso, n) {
  const [y, m, d] = iso.split('-').map(Number);
  return toISO(new Date(y, m - 1, d + n));
}
function daysBetween(a, b) {
  const pa = a.split('-').map(Number), pb = b.split('-').map(Number);
  return Math.round((Date.UTC(pb[0], pb[1] - 1, pb[2]) - Date.UTC(pa[0], pa[1] - 1, pa[2])) / 86400000);
}
function fmt(iso) {
  if (!iso) return '';
  const [y, m, d] = iso.split('-');
  return `${d}.${m}.${y}.`;
}

// ---------- Pomoćne ----------
const $ = sel => document.querySelector(sel);
function esc(s) {
  return String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
}
function isLate(n) { return n.status !== 'zavrseno' && n.rok && n.rok < today(); }
function pmNext(p) { return p.poslednje ? addDays(p.poslednje, Number(p.interval)) : today(); }
function money(v) { return Number(v || 0).toLocaleString('sr-RS', { maximumFractionDigits: 2 }) + ' RSD'; }

// ---------- Prikaz ----------
let currentView = 'pregled';

function render() {
  renderStats();
  renderUrgent();
  renderDue();
  renderWorkOrders();
  renderPlans();
  renderDatalists();
}

function renderStats() {
  const otv = db.nalozi.filter(n => n.status !== 'zavrseno');
  const kasni = otv.filter(isLate).length;
  const hitni = otv.filter(n => n.prioritet === 'hitan').length;
  const pmKasni = db.planovi.filter(p => pmNext(p) < today()).length;
  const mesec = today().slice(0, 7);
  const zavrsenoMesec = db.nalozi.filter(n => n.status === 'zavrseno' && (n.zavrseno || '').startsWith(mesec));
  const trosakMesec = zavrsenoMesec.reduce((s, n) => s + Number(n.trosak || 0), 0);
  $('#stats').innerHTML = `
    <div class="stat"><b>${otv.length}</b><span>Otvoreni nalozi</span></div>
    <div class="stat ${hitni ? 'alert' : ''}"><b>${hitni}</b><span>Hitni</span></div>
    <div class="stat ${kasni ? 'alert' : ''}"><b>${kasni}</b><span>Kasni (prošao rok)</span></div>
    <div class="stat ${pmKasni ? 'alert' : ''}"><b>${pmKasni}</b><span>Preventiva kasni</span></div>
    <div class="stat"><b>${zavrsenoMesec.length}</b><span>Završeno ovog meseca</span></div>
    <div class="stat"><b style="font-size:1.2rem">${money(trosakMesec)}</b><span>Trošak ovog meseca</span></div>`;
}

function sortOrders(list) {
  return list.sort((a, b) =>
    (a.status === 'zavrseno') - (b.status === 'zavrseno') ||
    isLate(b) - isLate(a) ||
    PRIO_RANK[a.prioritet] - PRIO_RANK[b.prioritet] ||
    (a.rok || '9999').localeCompare(b.rok || '9999') ||
    b.kreirano.localeCompare(a.kreirano));
}

function woCard(n) {
  const late = isLate(n);
  return `<div class="card p-${n.prioritet} ${n.status === 'zavrseno' ? 'done' : ''}" data-wo="${n.id}">
    <div class="title">#${n.broj} ${esc(n.naslov)}</div>
    <div class="sub">${esc([n.lokacija, n.oprema].filter(Boolean).join(' · ')) || '&nbsp;'}</div>
    <div class="tags">
      <span class="tag s-${n.status}">${STATUS[n.status]}</span>
      <span class="tag">${TIP[n.tip]}</span>
      <span class="tag">${PRIORITET[n.prioritet]}</span>
      ${n.rok ? `<span class="tag ${late ? 'late' : ''}">Rok ${fmt(n.rok)}</span>` : ''}
      ${n.izvrsilac ? `<span class="tag">👤 ${esc(n.izvrsilac)}</span>` : ''}
      ${n.elementGuid ? '<span class="tag">🧊 Model</span>' : ''}
    </div>
  </div>`;
}

function renderUrgent() {
  const list = sortOrders(db.nalozi.filter(n => n.status !== 'zavrseno' && (isLate(n) || n.prioritet === 'hitan')));
  $('#urgent-list').innerHTML = list.length ? list.map(woCard).join('') : '<div class="empty">Nema hitnih ni zakasnelih naloga 👍</div>';
}

function renderDue() {
  const limit = addDays(today(), 7);
  const list = db.planovi.filter(p => pmNext(p) <= limit).sort((a, b) => pmNext(a).localeCompare(pmNext(b)));
  $('#due-list').innerHTML = list.length ? list.map(pmCard).join('') : '<div class="empty">Nema preventive u narednih 7 dana.</div>';
}

function renderWorkOrders() {
  const q = $('#search').value.trim().toLowerCase();
  const f = $('#filter-status').value;
  let list = db.nalozi.filter(n => {
    if (f === 'otvoreni' && n.status === 'zavrseno') return false;
    if (f && f !== 'otvoreni' && n.status !== f) return false;
    if (q) {
      const hay = [n.broj, n.naslov, n.opis, n.lokacija, n.oprema, n.izvrsilac, n.napomena].join(' ').toLowerCase();
      if (!hay.includes(q)) return false;
    }
    return true;
  });
  list = sortOrders(list);
  $('#wo-list').innerHTML = list.length ? list.map(woCard).join('')
    : `<div class="empty">${db.nalozi.length ? 'Nema naloga za ovaj filter.' : 'Još nema naloga. Dodaj prvi dugmetom +'}</div>`;
}

function pmCard(p) {
  const next = pmNext(p);
  const diff = daysBetween(today(), next);
  const cls = diff < 0 ? 'pm-late' : diff <= 7 ? 'pm-soon' : 'pm-ok';
  const when = !p.poslednje ? 'Nikad izvršeno' : diff < 0 ? `Kasni ${-diff} d` : diff === 0 ? 'Danas' : `Za ${diff} d`;
  return `<div class="card ${cls}" data-pm="${p.id}">
    <div class="title">${esc(p.naziv)}</div>
    <div class="sub">${esc([p.lokacija, p.oprema].filter(Boolean).join(' · ')) || '&nbsp;'}</div>
    <div class="tags">
      <span class="tag ${diff < 0 ? 'late' : ''}">${when}</span>
      <span class="tag">Sledeće ${fmt(next)}</span>
      <span class="tag">Svakih ${p.interval} d</span>
      ${p.poslednje ? `<span class="tag">Poslednje ${fmt(p.poslednje)}</span>` : ''}
    </div>
    <div class="card-actions">
      <button class="btn small" data-pm-done="${p.id}">✔ Izvršeno danas</button>
      <button class="btn small secondary" data-pm-wo="${p.id}">+ Napravi nalog</button>
    </div>
  </div>`;
}

function renderPlans() {
  const list = [...db.planovi].sort((a, b) => pmNext(a).localeCompare(pmNext(b)));
  $('#pm-list').innerHTML = list.length ? list.map(pmCard).join('')
    : '<div class="empty">Još nema preventivnih planova. Dodaj prvi dugmetom +</div>';
}

function renderDatalists() {
  const uniq = arr => [...new Set(arr.filter(Boolean))].sort((a, b) => a.localeCompare(b, 'sr'));
  const all = [...db.nalozi, ...db.planovi];
  const opts = arr => uniq(arr).map(v => `<option value="${esc(v)}">`).join('');
  $('#dl-lokacije').innerHTML = opts(all.map(x => x.lokacija));
  $('#dl-oprema').innerHTML = opts(all.map(x => x.oprema));
  $('#dl-izvrsioci').innerHTML = opts(db.nalozi.map(x => x.izvrsilac));
}

// ---------- Navigacija ----------
function showView(v) {
  currentView = v;
  document.querySelectorAll('.view').forEach(s => { s.hidden = s.id !== 'view-' + v; });
  document.querySelectorAll('.tabs button').forEach(b => b.classList.toggle('active', b.dataset.view === v));
  $('#fab').hidden = v === 'podesavanja' || v === 'model';
  document.body.classList.toggle('model-mode', v === 'model');
  window.scrollTo(0, 0);
  if (v === 'model') loadModelModule().then(m => m.onShown());
}

// 3D model se učitava tek kad se otvori tab "Model" (biblioteke su velike).
let modelModule = null;
let modelLoading = null;
function loadModelModule() {
  if (!modelLoading) {
    modelLoading = import('./model.js').then(m => { modelModule = m; m.init(); return m; })
      .catch(err => { modelLoading = null; alert('3D prikaz nije mogao da se učita: ' + err.message); throw err; });
  }
  return modelLoading;
}
function showInModel(guid) {
  showView('model');
  loadModelModule().then(m => m.selectByGuid(guid));
}
document.querySelectorAll('.tabs button').forEach(b => b.addEventListener('click', () => showView(b.dataset.view)));

$('#fab').addEventListener('click', () => {
  if (currentView === 'preventiva') openPlan();
  else openOrder();
});

// ---------- Radni nalog: forma ----------
const dlgWo = $('#dlg-wo');
const formWo = $('#form-wo');
let editingWo = null;

function openOrder(id, preset) {
  editingWo = id ? db.nalozi.find(n => n.id === id) : null;
  formWo.reset();
  const data = editingWo || preset || {};
  for (const el of formWo.elements) {
    if (el.name && data[el.name] !== undefined) el.value = data[el.name];
  }
  $('#wo-title').textContent = editingWo ? `Nalog #${editingWo.broj}` : 'Novi nalog';
  $('#wo-delete').hidden = !editingWo;
  updateLinkedElement();
  $('#wo-meta').textContent = editingWo
    ? `Kreirano ${fmt(editingWo.kreirano)}` + (editingWo.zavrseno ? ` · Završeno ${fmt(editingWo.zavrseno)}` : '')
    : '';
  dlgWo.showModal();
}

function updateLinkedElement() {
  const guid = formWo.elements.elementGuid.value;
  $('#wo-element').hidden = !guid;
  $('#wo-element-name').textContent = formWo.elements.elementNaziv.value || guid;
}
$('#wo-element-show').addEventListener('click', () => {
  const guid = formWo.elements.elementGuid.value;
  dlgWo.close();
  if (guid) showInModel(guid);
});
$('#wo-element-unlink').addEventListener('click', () => {
  formWo.elements.elementGuid.value = '';
  formWo.elements.elementNaziv.value = '';
  updateLinkedElement();
});

formWo.addEventListener('submit', e => {
  const data = Object.fromEntries(new FormData(formWo));
  data.naslov = data.naslov.trim();
  if (!data.naslov) { e.preventDefault(); return; }
  if (editingWo) {
    const wasDone = editingWo.status === 'zavrseno';
    Object.assign(editingWo, data);
    if (!wasDone && data.status === 'zavrseno') editingWo.zavrseno = today();
    if (data.status !== 'zavrseno') delete editingWo.zavrseno;
  } else {
    db.brojac = (db.brojac || 0) + 1;
    const n = { id: newId(), broj: db.brojac, kreirano: today(), ...data };
    if (n.status === 'zavrseno') n.zavrseno = today();
    db.nalozi.push(n);
  }
  save();
});

$('#wo-delete').addEventListener('click', () => {
  if (editingWo && confirm(`Obrisati nalog #${editingWo.broj}?`)) {
    db.nalozi = db.nalozi.filter(n => n.id !== editingWo.id);
    dlgWo.close();
    save();
  }
});

// ---------- Preventivni plan: forma ----------
const dlgPm = $('#dlg-pm');
const formPm = $('#form-pm');
let editingPm = null;

function openPlan(id) {
  editingPm = id ? db.planovi.find(p => p.id === id) : null;
  formPm.reset();
  if (editingPm) {
    for (const el of formPm.elements) {
      if (el.name && editingPm[el.name] !== undefined) el.value = editingPm[el.name];
    }
  }
  $('#pm-title').textContent = editingPm ? 'Izmena preventivnog plana' : 'Novi preventivni plan';
  $('#pm-delete').hidden = !editingPm;
  dlgPm.showModal();
}

formPm.addEventListener('submit', e => {
  const data = Object.fromEntries(new FormData(formPm));
  data.naziv = data.naziv.trim();
  data.interval = Math.max(1, parseInt(data.interval, 10) || 1);
  if (!data.naziv) { e.preventDefault(); return; }
  if (editingPm) Object.assign(editingPm, data);
  else db.planovi.push({ id: newId(), ...data });
  save();
});

$('#pm-delete').addEventListener('click', () => {
  if (editingPm && confirm(`Obrisati plan "${editingPm.naziv}"?`)) {
    db.planovi = db.planovi.filter(p => p.id !== editingPm.id);
    dlgPm.close();
    save();
  }
});

document.querySelectorAll('[data-close]').forEach(b => b.addEventListener('click', () => b.closest('dialog').close()));

// ---------- Klikovi na kartice ----------
document.addEventListener('click', e => {
  const done = e.target.closest('[data-pm-done]');
  if (done) {
    const p = db.planovi.find(x => x.id === done.dataset.pmDone);
    if (p && confirm(`Označiti "${p.naziv}" kao izvršeno danas?`)) { p.poslednje = today(); save(); }
    return;
  }
  const mk = e.target.closest('[data-pm-wo]');
  if (mk) {
    const p = db.planovi.find(x => x.id === mk.dataset.pmWo);
    if (p) openOrder(null, {
      naslov: p.naziv, tip: 'preventiva', lokacija: p.lokacija, oprema: p.oprema,
      opis: p.napomena, rok: pmNext(p) < today() ? today() : pmNext(p),
    });
    return;
  }
  const wo = e.target.closest('[data-wo]');
  if (wo) { openOrder(wo.dataset.wo); return; }
  const pm = e.target.closest('[data-pm]');
  if (pm) openPlan(pm.dataset.pm);
});

$('#search').addEventListener('input', renderWorkOrders);
$('#filter-status').addEventListener('change', renderWorkOrders);

// ---------- Backup ----------
$('#btn-export').addEventListener('click', () => {
  const blob = new Blob([JSON.stringify(db, null, 2)], { type: 'application/json' });
  const a = document.createElement('a');
  a.href = URL.createObjectURL(blob);
  a.download = `fm-odrzavanje-${today()}.json`;
  a.click();
  setTimeout(() => URL.revokeObjectURL(a.href), 1000);
});

$('#file-import').addEventListener('change', async e => {
  const file = e.target.files[0];
  e.target.value = '';
  if (!file) return;
  try {
    const d = JSON.parse(await file.text());
    if (!Array.isArray(d.nalozi) || !Array.isArray(d.planovi)) throw new Error('format');
    if (!confirm(`Uvoz zamenjuje trenutne podatke (${d.nalozi.length} naloga, ${d.planovi.length} planova). Nastaviti?`)) return;
    db = { nalozi: d.nalozi, planovi: d.planovi, brojac: d.brojac || d.nalozi.reduce((m, n) => Math.max(m, n.broj || 0), 0) };
    save();
    alert('Podaci su uvezeni.');
  } catch (err) {
    alert('Fajl nije ispravan backup.');
  }
});

$('#btn-clear').addEventListener('click', () => {
  if (confirm('Obrisati SVE naloge i planove? Ovo se ne može vratiti.') && confirm('Sigurno?')) {
    db = { nalozi: [], planovi: [], brojac: 0 };
    save();
  }
});

// ---------- Veza sa 3D modelom (model.js) ----------
window.FM = { db: () => db, openOrder, showInModel, STATUS };

// ---------- Start ----------
render();
showView('pregled');
