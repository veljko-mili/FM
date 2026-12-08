// 3D model (IFC) – prikaz, stablo elemenata, svojstva i veza sa nalozima.
import * as THREE from 'three';
import { OrbitControls } from './vendor/OrbitControls.js';
import { mergeGeometries } from './vendor/BufferGeometryUtils.js';
import * as WebIFC from './vendor/web-ifc-api.js';

const $ = s => document.querySelector(s);
const esc = s => String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));

// ---------- Nazivi kategorija ----------
const KATEGORIJE = {
  IFCWALL: 'Zidovi', IFCWALLSTANDARDCASE: 'Zidovi', IFCCURTAINWALL: 'Fasade (zid-zavese)',
  IFCSLAB: 'Ploče', IFCROOF: 'Krov', IFCDOOR: 'Vrata', IFCWINDOW: 'Prozori',
  IFCCOLUMN: 'Stubovi', IFCBEAM: 'Grede', IFCMEMBER: 'Profili', IFCPLATE: 'Paneli',
  IFCSTAIR: 'Stepenice', IFCSTAIRFLIGHT: 'Stepenišni krakovi', IFCRAMP: 'Rampe', IFCRAILING: 'Ograde',
  IFCCOVERING: 'Obloge / plafoni', IFCFOOTING: 'Temelji', IFCPILE: 'Šipovi',
  IFCFURNISHINGELEMENT: 'Nameštaj', IFCFURNITURE: 'Nameštaj',
  IFCSPACE: 'Prostorije', IFCBUILDINGELEMENTPROXY: 'Generički elementi',
  IFCFLOWTERMINAL: 'Terminali instalacija', IFCFLOWSEGMENT: 'Segmenti instalacija', IFCFLOWFITTING: 'Fitinzi',
  IFCFLOWCONTROLLER: 'Ventili / regulatori', IFCFLOWMOVINGDEVICE: 'Pumpe / ventilatori',
  IFCENERGYCONVERSIONDEVICE: 'Uređaji (HVAC)', IFCDISTRIBUTIONCONTROLELEMENT: 'Senzori / kontrole',
  IFCDUCTSEGMENT: 'Kanali', IFCDUCTFITTING: 'Fitinzi kanala', IFCAIRTERMINAL: 'Anemostati / rešetke',
  IFCPIPESEGMENT: 'Cevi', IFCPIPEFITTING: 'Fitinzi cevi', IFCVALVE: 'Ventili', IFCPUMP: 'Pumpe', IFCFAN: 'Ventilatori',
  IFCSANITARYTERMINAL: 'Sanitarije', IFCLIGHTFIXTURE: 'Rasveta', IFCLAMP: 'Rasveta',
  IFCCABLECARRIERSEGMENT: 'Kablovski regali', IFCCABLESEGMENT: 'Kablovi', IFCELECTRICAPPLIANCE: 'Električni uređaji',
  IFCOUTLET: 'Utičnice', IFCSWITCHINGDEVICE: 'Prekidači', IFCDISTRIBUTIONBOARD: 'Razvodni ormani',
  IFCELECTRICDISTRIBUTIONBOARD: 'Razvodni ormani', IFCUNITARYEQUIPMENT: 'HVAC jedinice',
  IFCCHILLER: 'Čileri', IFCBOILER: 'Kotlovi', IFCAIRTOAIRHEATRECOVERY: 'Rekuperatori',
  IFCTRANSPORTELEMENT: 'Liftovi / transport', IFCSITE: 'Teren', IFCSHADINGDEVICE: 'Senila',
};
const PROSTORNI = new Set(['IFCPROJECT', 'IFCSITE', 'IFCBUILDING', 'IFCBUILDINGSTOREY', 'IFCSPACE']);
const SAKRIVENI_TIPOVI = new Set(['IFCSPACE', 'IFCOPENINGELEMENT']);
const VAN_STABLA = new Set(['IFCOPENINGELEMENT', 'IFCANNOTATION', 'IFCGRID']);
function kategorija(type) {
  return KATEGORIJE[type] || ('Ifc' + type.slice(3).toLowerCase().replace(/^./, c => c.toUpperCase()));
}

// ---------- IndexedDB (čuvanje IFC fajla na uređaju) ----------
function idb() {
  return new Promise((res, rej) => {
    const r = indexedDB.open('fm-model', 1);
    r.onupgradeneeded = () => r.result.createObjectStore('files');
    r.onsuccess = () => res(r.result);
    r.onerror = () => rej(r.error);
  });
}
async function idbGet(key) {
  const d = await idb();
  return new Promise((res, rej) => {
    const r = d.transaction('files').objectStore('files').get(key);
    r.onsuccess = () => res(r.result); r.onerror = () => rej(r.error);
  });
}
async function idbPut(key, val) {
  const d = await idb();
  return new Promise((res, rej) => {
    const t = d.transaction('files', 'readwrite');
    t.objectStore('files').put(val, key);
    t.oncomplete = () => res(); t.onerror = () => rej(t.error);
  });
}
async function idbDelete(key) {
  const d = await idb();
  return new Promise((res, rej) => {
    const t = d.transaction('files', 'readwrite');
    t.objectStore('files').delete(key);
    t.oncomplete = () => res(); t.onerror = () => rej(t.error);
  });
}

// ---------- Stanje ----------
let ifc = null;            // WebIFC.IfcAPI
let modelID = null;
let renderer, scene, camera, controls;
const elements = new Map(); // expressID -> { id, guid, name, type, storey, meshes: [], baseMaterials: [] }
const byGuid = new Map();   // GlobalId -> expressID
let selectedId = null;
let modelName = '';

const MAT_SELECT = new THREE.MeshLambertMaterial({ color: 0x2f80ff, side: THREE.DoubleSide, depthTest: true });
const MAT_ALARM = {
  hitan: new THREE.MeshLambertMaterial({ color: 0xd32f2f, side: THREE.DoubleSide }),
  visok: new THREE.MeshLambertMaterial({ color: 0xef6c00, side: THREE.DoubleSide }),
  srednji: new THREE.MeshLambertMaterial({ color: 0xf2b705, side: THREE.DoubleSide }),
  nizak: new THREE.MeshLambertMaterial({ color: 0xf2b705, side: THREE.DoubleSide }),
};
const materialCache = new Map();
function materialFor(c) {
  const key = [c.x, c.y, c.z, c.w].map(v => v.toFixed(3)).join(',');
  let m = materialCache.get(key);
  if (!m) {
    m = new THREE.MeshLambertMaterial({
      color: new THREE.Color(c.x, c.y, c.z), side: THREE.DoubleSide,
      transparent: c.w < 0.99, opacity: c.w, depthWrite: c.w >= 0.99,
    });
    materialCache.set(key, m);
  }
  return m;
}

// ---------- Inicijalizacija ----------
let initPromise = null;
let markIfcReady;
const ifcReady = new Promise(r => { markIfcReady = r; });
export function init() {
  if (!initPromise) initPromise = doInit();
  return initPromise;
}

async function doInit() {
  setupScene();
  bindUi();
  ifc = new WebIFC.IfcAPI();
  ifc.SetWasmPath(new URL('./vendor/', import.meta.url).href, true);
  setStatus('Pokrećem IFC modul…');
  await ifc.Init(undefined, true);
  markIfcReady();
  const saved = await idbGet('current').catch(() => null);
  if (saved && saved.data) {
    await loadIfc(saved.data, saved.name);
  } else {
    setStatus('Učitaj IFC fajl eksportovan iz Revita.');
  }
}

function setupScene() {
  const canvas = $('#model-canvas');
  renderer = new THREE.WebGLRenderer({ canvas, antialias: true });
  renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
  scene = new THREE.Scene();
  scene.background = new THREE.Color(0xe9edf2);
  camera = new THREE.PerspectiveCamera(50, 1, 0.1, 5000);
  camera.position.set(20, 20, 20);
  controls = new OrbitControls(camera, canvas);
  controls.enableDamping = false;
  controls.addEventListener('change', requestRender);
  scene.add(new THREE.HemisphereLight(0xffffff, 0x8899aa, 2.2));
  const dir = new THREE.DirectionalLight(0xffffff, 1.4);
  dir.position.set(50, 100, 30);
  scene.add(dir);
  new ResizeObserver(resize).observe(canvas.parentElement);
  resize();
  setupPicking(canvas);
}

function resize() {
  const box = $('#model-canvas').parentElement;
  const w = box.clientWidth, h = box.clientHeight;
  if (!w || !h) return;
  renderer.setSize(w, h, false);
  camera.aspect = w / h;
  camera.updateProjectionMatrix();
  requestRender();
}

let renderQueued = false;
function requestRender() {
  if (renderQueued) return;
  renderQueued = true;
  requestAnimationFrame(() => { renderQueued = false; renderer.render(scene, camera); });
}

function setStatus(t) { $('#model-status').textContent = t || ''; }

// ---------- Učitavanje IFC ----------
function clearModel() {
  for (const el of elements.values()) for (const m of el.meshes) { scene.remove(m); m.geometry.dispose(); }
  elements.clear(); byGuid.clear(); selectedId = null;
  if (modelID !== null) { ifc.CloseModel(modelID); modelID = null; }
  $('#model-tree').innerHTML = '';
  showProps(null);
}

const tick = () => new Promise(r => setTimeout(r, 0));

async function loadIfc(buffer, name) {
  clearModel();
  modelName = name || 'model.ifc';
  setStatus(`Učitavam ${modelName}…`);
  $('#model-empty').hidden = true;
  await tick();
  const t0 = performance.now();
  try {
    modelID = ifc.OpenModel(new Uint8Array(buffer), { COORDINATE_TO_ORIGIN: true });
  } catch (e) {
    setStatus('Greška: fajl nije ispravan IFC.');
    $('#model-empty').hidden = false;
    return;
  }

  // Geometrija: spajamo delove istog elementa iste boje u jedan mesh (manje draw-call-ova).
  const parts = new Map(); // expressID -> Map(materialKey -> {mat, geoms[]})
  ifc.StreamAllMeshes(modelID, mesh => {
    const id = mesh.expressID;
    let byMat = parts.get(id);
    if (!byMat) parts.set(id, byMat = new Map());
    const n = mesh.geometries.size();
    for (let i = 0; i < n; i++) {
      const pg = mesh.geometries.get(i);
      const g = ifc.GetGeometry(modelID, pg.geometryExpressID);
      const verts = ifc.GetVertexArray(g.GetVertexData(), g.GetVertexDataSize());
      const idx = ifc.GetIndexArray(g.GetIndexData(), g.GetIndexDataSize());
      g.delete();
      if (!idx.length) continue;
      const count = verts.length / 6;
      const pos = new Float32Array(count * 3), nor = new Float32Array(count * 3);
      for (let v = 0; v < count; v++) {
        pos[v * 3] = verts[v * 6]; pos[v * 3 + 1] = verts[v * 6 + 1]; pos[v * 3 + 2] = verts[v * 6 + 2];
        nor[v * 3] = verts[v * 6 + 3]; nor[v * 3 + 1] = verts[v * 6 + 4]; nor[v * 3 + 2] = verts[v * 6 + 5];
      }
      const geo = new THREE.BufferGeometry();
      geo.setAttribute('position', new THREE.BufferAttribute(pos, 3));
      geo.setAttribute('normal', new THREE.BufferAttribute(nor, 3));
      geo.setIndex(new THREE.BufferAttribute(new Uint32Array(idx), 1));
      geo.applyMatrix4(new THREE.Matrix4().fromArray(pg.flatTransformation));
      const mat = materialFor(pg.color);
      const key = mat.uuid;
      if (!byMat.has(key)) byMat.set(key, { mat, geoms: [] });
      byMat.get(key).geoms.push(geo);
    }
  });

  setStatus('Pravim stablo elemenata…');
  await tick();

  const info = id => {
    const line = ifc.GetLine(modelID, id);
    return {
      type: ifc.GetNameFromTypeCode(line.type).toUpperCase(),
      name: line.Name?.value || '',
      guid: line.GlobalId?.value || '',
      tag: line.Tag?.value || '',
    };
  };

  for (const [id, byMat] of parts) {
    const inf = info(id);
    const el = { id, ...inf, storey: '', meshes: [], baseMaterials: [] };
    for (const { mat, geoms } of byMat.values()) {
      const geo = geoms.length === 1 ? geoms[0] : mergeGeometries(geoms, false);
      if (geoms.length > 1) geoms.forEach(g => g.dispose());
      if (!geo) continue;
      const m = new THREE.Mesh(geo, mat);
      m.userData.expressID = id;
      m.visible = !SAKRIVENI_TIPOVI.has(inf.type);
      scene.add(m);
      el.meshes.push(m);
      el.baseMaterials.push(mat);
    }
    elements.set(id, el);
    if (el.guid) byGuid.set(el.guid, id);
  }

  await buildTree(info);
  fitView();
  recolor();
  const secs = ((performance.now() - t0) / 1000).toFixed(1);
  setStatus(`${modelName} · ${elements.size} elemenata · ${secs} s`);
  if (pendingGuid) { const g = pendingGuid; pendingGuid = null; selectByGuid(g); }
}

// ---------- Stablo elemenata ----------
async function buildTree(info) {
  const root = await ifc.properties.getSpatialStructure(modelID, false);
  const levels = []; // {name, elevation, cats: Map(cat -> [ids])}
  const placed = new Set();

  function collect(node, out) {
    for (const ch of node.children || []) {
      const t = (ch.type || '').toUpperCase();
      if (!PROSTORNI.has(t) || t === 'IFCSPACE') {
        out.push(ch.expressID);
      }
      collect(ch, out);
    }
  }
  function walk(node) {
    const t = (node.type || '').toUpperCase();
    if (t === 'IFCBUILDINGSTOREY') {
      const line = ifc.GetLine(modelID, node.expressID);
      const name = line.Name?.value || line.LongName?.value || `Sprat ${node.expressID}`;
      const ids = [];
      collect(node, ids);
      levels.push({ name, elevation: Number(line.Elevation?.value ?? 0), ids });
      return;
    }
    for (const ch of node.children || []) walk(ch);
  }
  walk(root);
  levels.sort((a, b) => a.elevation - b.elevation);

  const groups = levels.map(l => {
    const cats = new Map();
    for (const id of l.ids) {
      if (placed.has(id)) continue;
      placed.add(id);
      let el = elements.get(id);
      if (!el) { // element bez geometrije – i dalje ga prikazujemo u stablu
        const inf = info(id);
        if (VAN_STABLA.has(inf.type)) continue;
        el = { id, ...inf, storey: '', meshes: [], baseMaterials: [] };
        elements.set(id, el);
        if (el.guid) byGuid.set(el.guid, id);
      }
      if (VAN_STABLA.has(el.type)) continue;
      el.storey = l.name;
      const c = kategorija(el.type);
      if (!cats.has(c)) cats.set(c, []);
      cats.get(c).push(el);
    }
    return { name: l.name, cats };
  });
  const rest = [...elements.values()].filter(e => !placed.has(e.id) && !VAN_STABLA.has(e.type));
  if (rest.length) {
    const cats = new Map();
    for (const el of rest) {
      const c = kategorija(el.type);
      if (!cats.has(c)) cats.set(c, []);
      cats.get(c).push(el);
    }
    groups.push({ name: 'Bez sprata', cats });
  }

  const html = groups.filter(g => g.cats.size).map(g => {
    const total = [...g.cats.values()].reduce((s, a) => s + a.length, 0);
    const cats = [...g.cats.entries()].sort((a, b) => a[0].localeCompare(b[0], 'sr')).map(([c, els]) => {
      els.sort((a, b) => a.name.localeCompare(b.name, 'sr', { numeric: true }));
      return `<details class="tree-cat"><summary>${esc(c)} <span class="cnt">${els.length}</span></summary>
        ${els.map(e => `<div class="tree-el" data-el="${e.id}">${esc(e.name || e.type)}</div>`).join('')}
      </details>`;
    }).join('');
    return `<details class="tree-level"><summary>🏢 ${esc(g.name)} <span class="cnt">${total}</span></summary>${cats}</details>`;
  }).join('');
  $('#model-tree').innerHTML = html || '<div class="empty">Model nema prostornu strukturu.</div>';
}

// ---------- Kamera ----------
function fitView(meshes) {
  const box = new THREE.Box3();
  const list = meshes || [...elements.values()].flatMap(e => e.meshes.filter(m => m.visible));
  for (const m of list) box.expandByObject(m);
  if (box.isEmpty()) return;
  const center = box.getCenter(new THREE.Vector3());
  const size = box.getSize(new THREE.Vector3()).length() || 1;
  const dirv = meshes
    ? camera.position.clone().sub(controls.target).normalize()
    : new THREE.Vector3(1, 0.8, 1).normalize();
  camera.near = Math.max(size / 1000, 0.01);
  camera.far = size * 50;
  camera.position.copy(center).addScaledVector(dirv, size * (meshes ? 1.6 : 1.1));
  camera.updateProjectionMatrix();
  controls.target.copy(center);
  controls.update();
  requestRender();
}

// ---------- Selekcija ----------
function setupPicking(canvas) {
  const ray = new THREE.Raycaster();
  let down = null;
  canvas.addEventListener('pointerdown', e => { down = { x: e.clientX, y: e.clientY }; });
  canvas.addEventListener('pointerup', e => {
    if (!down || Math.hypot(e.clientX - down.x, e.clientY - down.y) > 6) return;
    const r = canvas.getBoundingClientRect();
    const p = new THREE.Vector2(((e.clientX - r.left) / r.width) * 2 - 1, -((e.clientY - r.top) / r.height) * 2 + 1);
    ray.setFromCamera(p, camera);
    const visible = [...elements.values()].flatMap(el => el.meshes.filter(m => m.visible));
    const hit = ray.intersectObjects(visible, false)[0];
    select(hit ? hit.object.userData.expressID : null);
    if (hit) setPanel('props');
  });
}

function select(id, { zoom = false } = {}) {
  selectedId = id;
  recolor();
  document.querySelectorAll('.tree-el.sel').forEach(n => n.classList.remove('sel'));
  if (id != null) {
    const node = document.querySelector(`.tree-el[data-el="${id}"]`);
    if (node) {
      node.classList.add('sel');
      let p = node.parentElement;
      while (p && p.id !== 'model-tree') { if (p.tagName === 'DETAILS') p.open = true; p = p.parentElement; }
    }
    const el = elements.get(id);
    if (zoom && el && el.meshes.length) fitView(el.meshes);
  }
  showProps(id);
}

// Boje: izabrani element plavo, elementi sa otvorenim nalozima po prioritetu.
function openOrdersByGuid() {
  const map = new Map();
  const rank = { hitan: 0, visok: 1, srednji: 2, nizak: 3 };
  for (const n of window.FM.db().nalozi) {
    if (!n.elementGuid || n.status === 'zavrseno') continue;
    const cur = map.get(n.elementGuid);
    if (!cur || rank[n.prioritet] < rank[cur]) map.set(n.elementGuid, n.prioritet);
  }
  return map;
}

function recolor() {
  const alarms = openOrdersByGuid();
  for (const el of elements.values()) {
    const alarm = alarms.get(el.guid);
    el.meshes.forEach((m, i) => {
      m.material = el.id === selectedId ? MAT_SELECT : alarm ? MAT_ALARM[alarm] : el.baseMaterials[i];
      if (el.id === selectedId) m.visible = true;
      else if (SAKRIVENI_TIPOVI.has(el.type)) m.visible = false;
    });
  }
  requestRender();
}

// ---------- Svojstva ----------
function valueOf(p) {
  if (p == null) return '';
  if (typeof p !== 'object') return p;
  if ('value' in p) return p.value;
  return '';
}
function propValue(prop) {
  if (prop.NominalValue) return valueOf(prop.NominalValue);
  for (const k of Object.keys(prop)) {
    if (/Value$/.test(k) && prop[k] && k !== 'NominalValue') return valueOf(prop[k]);
  }
  if (prop.EnumerationValues) return prop.EnumerationValues.map(valueOf).join(', ');
  return '';
}
function fmtVal(v) {
  if (typeof v === 'number') return Number.isInteger(v) ? String(v) : String(Math.round(v * 1000) / 1000);
  if (v === true || v === 'T') return 'Da';
  if (v === false || v === 'F') return 'Ne';
  return String(v);
}

async function showProps(id) {
  const box = $('#model-props');
  if (id == null || !elements.has(id)) {
    box.innerHTML = '<div class="empty">Dodirni element u modelu ili ga izaberi u stablu.</div>';
    return;
  }
  const el = elements.get(id);
  const orders = window.FM.db().nalozi.filter(n => n.elementGuid && n.elementGuid === el.guid);
  const ordersHtml = orders.length
    ? orders.map(n => `<div class="mini-order ${n.status === 'zavrseno' ? 'done' : ''}" data-wo="${n.id}">#${n.broj} ${esc(n.naslov)} <span class="tag s-${n.status}">${esc(window.FM.STATUS[n.status])}</span></div>`).join('')
    : '<div class="muted">Nema naloga za ovaj element.</div>';

  box.innerHTML = `
    <div class="props-head">
      <div class="title">${esc(el.name || el.type)}</div>
      <div class="sub">${esc(kategorija(el.type))}${el.storey ? ' · ' + esc(el.storey) : ''}</div>
      <div class="card-actions">
        <button class="btn small" id="btn-el-order">+ Prijavi kvar / nalog</button>
        <button class="btn small secondary" id="btn-el-zoom">🔍 Zumiraj</button>
      </div>
    </div>
    <h3>Nalozi</h3>${ordersHtml}
    <h3>Identifikacija</h3>
    <table class="props">
      <tr><th>IFC tip</th><td>${esc(el.type)}</td></tr>
      <tr><th>GlobalId</th><td>${esc(el.guid)}</td></tr>
      ${el.tag ? `<tr><th>Revit ID (Tag)</th><td>${esc(el.tag)}</td></tr>` : ''}
    </table>
    <div id="psets"><div class="muted">Učitavam svojstva…</div></div>`;

  $('#btn-el-order').onclick = () => window.FM.openOrder(null, {
    naslov: '', tip: 'kvar', lokacija: el.storey, oprema: el.name || kategorija(el.type),
    elementGuid: el.guid, elementNaziv: `${el.name || el.type} (${kategorija(el.type)})`,
  });
  $('#btn-el-zoom').onclick = () => el.meshes.length && fitView(el.meshes);

  try {
    const sets = await ifc.properties.getPropertySets(modelID, id, true, false);
    // Svojstva tipa (Revit "Type" parametri) – posebno, jer web-ifc puca kad tip nema setove.
    try {
      const types = await ifc.properties.getTypeProperties(modelID, id, true);
      for (const t of types || []) for (const ps of t.HasPropertySets || []) if (ps) sets.push(ps);
    } catch (e) { /* tip bez svojstava */ }
    if (selectedId !== id) return;
    const html = sets.map(s => {
      const props = s.HasProperties || s.Quantities || [];
      if (!props.length) return '';
      const rows = props.map(p => {
        const v = propValue(p);
        if (v === '' || v == null) return '';
        return `<tr><th>${esc(valueOf(p.Name))}</th><td>${esc(fmtVal(v))}</td></tr>`;
      }).join('');
      if (!rows) return '';
      return `<details class="pset" open><summary>${esc(valueOf(s.Name) || 'Svojstva')}</summary><table class="props">${rows}</table></details>`;
    }).join('');
    $('#psets').innerHTML = html || '<div class="muted">Element nema dodatnih svojstava.</div>';
  } catch (e) {
    $('#psets').innerHTML = '<div class="muted">Svojstva nisu mogla da se učitaju.</div>';
  }
}

// ---------- Javne funkcije (poziva ih app.js) ----------
let pendingGuid = null;
export async function selectByGuid(guid) {
  await init();
  const id = byGuid.get(guid);
  if (id == null) {
    if (modelID === null) pendingGuid = guid;
    else alert('Element nije pronađen u trenutno učitanom modelu.');
    return;
  }
  setPanel('props');
  select(id, { zoom: true });
}

export function onDataChanged() {
  if (!elements.size) return;
  recolor();
  if (selectedId != null) showProps(selectedId);
}

export function onShown() { resize(); }

// ---------- UI ----------
function setPanel(which) {
  document.querySelectorAll('.model-seg button').forEach(b => b.classList.toggle('active', b.dataset.panel === which));
  $('#model-tree').hidden = which !== 'tree';
  $('#model-props').hidden = which !== 'props';
}

function bindUi() {
  $('#ifc-file').disabled = false;
  $('#ifc-file').addEventListener('change', async e => {
    const f = e.target.files[0];
    e.target.value = '';
    if (!f) return;
    const buf = await f.arrayBuffer();
    await ifcReady;
    try { await idbPut('current', { name: f.name, data: buf, savedAt: Date.now() }); }
    catch (err) { console.warn('Model nije sačuvan na uređaju', err); }
    await loadIfc(buf, f.name);
  });
  $('#btn-model-fit').addEventListener('click', () => fitView());
  $('#btn-model-remove').addEventListener('click', async () => {
    if (!elements.size || !confirm('Ukloniti model sa uređaja? Nalozi ostaju sačuvani.')) return;
    clearModel();
    await idbDelete('current');
    requestRender();
    $('#model-empty').hidden = false;
    setStatus('Model uklonjen.');
  });
  document.querySelectorAll('.model-seg button').forEach(b => b.addEventListener('click', () => setPanel(b.dataset.panel)));
  $('#model-tree').addEventListener('click', e => {
    const n = e.target.closest('[data-el]');
    if (n) { select(Number(n.dataset.el), { zoom: true }); setPanel('props'); }
  });
  setPanel('tree');
  showProps(null);
}
