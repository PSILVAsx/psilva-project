// O globo: satélite de longe, ruas e prédios de perto. Só é carregado quando alguém pede um lugar,
// e sai da memória (e da placa de vídeo) quando o mapa fecha ou a janela some.
const RUAS = 'https://tiles.openfreemap.org/styles/dark';
const SATELITE = 'https://tiles.maps.eox.at/wmts/1.0.0/s2cloudless-2024_3857/default/g/{z}/{y}/{x}.jpg';
const PERTO = 12.5;                       // daqui para dentro o satélite aberto (10 m por ponto) já não ajuda
const vazio = { type: 'FeatureCollection', features: [] };
const linha = c => ({ type: 'Feature', properties: {}, geometry: { type: 'LineString', coordinates: c } });
const calmo = matchMedia('(prefers-reduced-motion: reduce)').matches;

export class Mapa {
  constructor(aoMudar) {
    this.caixa = document.getElementById('mapa'); this.aoMudar = aoMudar; this.pinos = []; this.vez = 0;
    document.addEventListener('visibilitychange', () => { if (document.hidden) this.fecha(true); });
  }
  get aberto() { return !!this.mapa || !!this.abrindo; }

  async recebe(m) {
    if (m.action === 'close') return this.fecha();
    if (m.action !== 'show') { if (this.mapa) m.action === 'view' ? this.vista(m.view) : this.mapa.zoomTo(this.mapa.getZoom() + (m.by ?? 1), { duration: 900 }); return; }
    const vez = ++this.vez;
    try { await (this.abrindo ??= this.abre()); } catch (e) { this.erro = String(e); this.fecha(true); return; }
    if (vez === this.vez && this.mapa) this.mostra(m);
  }

  async abre() {
    document.body.classList.add('com-mapa'); this.aoMudar();
    if (!this.lib) {
      const css = Object.assign(document.createElement('link'), { rel: 'stylesheet', href: 'mapa/maplibre-gl.css' }); document.head.append(css);
      this.lib = await import('./mapa/maplibre-gl.mjs');
    }
    let base; try { const r = await fetch(RUAS); if (!r.ok) throw 0; base = await r.json(); } catch { base = { version: 8, sources: {}, layers: [] }; }   // sem as ruas, o satélite ainda serve
    if (!document.body.classList.contains('com-mapa')) throw new Error('fechado');
    const letra = base.layers.findIndex(l => l.type === 'symbol'), onde = letra < 0 ? base.layers.length : letra;
    this.chao = base.layers.filter(l => l.type !== 'symbol').map(l => l.id);
    base.sources.satelite = { type: 'raster', tiles: [SATELITE], tileSize: 256, maxzoom: 14, attribution: '<a href="https://s2maps.eu">Sentinel-2 cloudless</a> by EOX (Copernicus 2024)' };
    const extra = [{ id: 'satelite', type: 'raster', source: 'satelite', paint: { 'raster-saturation': -.12, 'raster-contrast': .08, 'raster-brightness-max': .92 } }];
    if (base.sources.openmaptiles) extra.push({ id: 'predios', type: 'fill-extrusion', source: 'openmaptiles', 'source-layer': 'building', minzoom: 14, paint: {
      'fill-extrusion-color': ['interpolate', ['linear'], ['coalesce', ['get', 'render_height'], 5], 0, '#12305c', 60, '#2f7fd0', 200, '#9ad4ff'], 'fill-extrusion-height': ['coalesce', ['get', 'render_height'], 5], 'fill-extrusion-base': ['coalesce', ['get', 'render_min_height'], 0], 'fill-extrusion-opacity': .72 } });
    base.layers.splice(onde, 0, ...extra);
    // Nomes claros, em português quando houver.
    for (const l of base.layers) if (l.type === 'symbol' && l.layout?.['text-field']) {
      if (JSON.stringify(l.layout['text-field']).includes('name')) l.layout['text-field'] = ['coalesce', ['get', 'name:pt'], ['get', 'name:latin'], ['get', 'name']];
      l.paint = { ...l.paint, 'text-color': '#dbe8ff', 'text-halo-color': 'rgba(3,5,13,.85)', 'text-halo-width': 1.4, 'text-opacity': .9 };
    }
    base.projection = { type: 'globe' }; base.sky = { 'atmosphere-blend': ['interpolate', ['linear'], ['zoom'], 0, 1, 5, 1, 7, 0] };
    const mapa = this.mapa = new this.lib.Map({ container: this.caixa.firstElementChild, style: base, center: [-48, -14], zoom: 1.4, interactive: false, attributionControl: false, fadeDuration: 200, maxPitch: 60, pixelRatio: Math.min(devicePixelRatio || 1, 1.5), maxTileCacheSize: 60 });
    mapa.addControl(new this.lib.AttributionControl({ compact: false }), 'bottom-right');
    mapa.on('error', e => { this.erro = e.error?.message ?? 'falha'; });
    await new Promise(ok => mapa.once('style.load', ok));
    if (this.mapa !== mapa) throw new Error('fechado');
    mapa.addSource('rota', { type: 'geojson', data: vazio }); mapa.addSource('tremores', { type: 'geojson', data: vazio });
    mapa.addLayer({ id: 'rota-luz', type: 'line', source: 'rota', layout: { 'line-cap': 'round', 'line-join': 'round' }, paint: { 'line-color': '#58b4ff', 'line-width': 16, 'line-blur': 14, 'line-opacity': .55 } });
    mapa.addLayer({ id: 'rota', type: 'line', source: 'rota', layout: { 'line-cap': 'round', 'line-join': 'round' }, paint: { 'line-color': '#d6ecff', 'line-width': 4 } });
    mapa.addLayer({ id: 'tremores', type: 'circle', source: 'tremores', paint: { 'circle-radius': ['interpolate', ['exponential', 1.7], ['get', 'm'], 4.5, 6, 8, 40], 'circle-color': ['step', ['get', 'm'], '#ffd27a', 5, '#ffb95c', 6, '#ff6d6a'], 'circle-opacity': .35, 'circle-stroke-width': 1.5, 'circle-stroke-color': ['step', ['get', 'm'], '#ffd27a', 5, '#ffb95c', 6, '#ff6d6a'] } });
    this.vista('satellite'); this.caixa.classList.add('pronto');
  }

  vista(v) {
    const sat = v === 'satellite'; this.atual = v;
    this.mapa.setLayoutProperty('satelite', 'visibility', sat ? 'visible' : 'none');
    for (const id of this.chao) this.mapa.setLayoutProperty(id, 'visibility', sat ? 'none' : 'visible');
    if (this.mapa.getLayer('predios')) this.mapa.setLayoutProperty('predios', 'visibility', sat ? 'none' : 'visible');
  }

  mostra(m) {
    const mapa = this.mapa; clearInterval(this.traco); mapa.stop();
    for (const p of this.pinos) p.remove(); this.pinos = (m.pins ?? []).map(p => this.pino(p));
    mapa.getSource('tremores').setData({ type: 'FeatureCollection', features: (m.quakes ?? []).map(q => ({ type: 'Feature', properties: { m: q[2] }, geometry: { type: 'Point', coordinates: [q[0], q[1]] } })) });
    mapa.getSource('rota').setData(vazio);
    const alvo = this.alvo(m), v = m.view ?? (alvo.zoom < PERTO ? 'satellite' : 'streets');
    // De longe o caminho é visto do espaço; a troca para ruas espera a chegada.
    const voo = calmo ? 0 : Math.min(5200, 1800 + 420*Math.abs(alvo.zoom - mapa.getZoom()));
    if (v === 'satellite') this.vista(v);
    mapa.once('moveend', () => { if (this.mapa !== mapa) return; if (this.atual !== v) this.vista(v); if (m.route) this.desenha(m.route); if (!m.pins && !m.quakes && !calmo) mapa.easeTo({ center: [alvo.center[0] + 50, alvo.center[1]], duration: 45000, easing: t => t }); });
    voo ? mapa.flyTo({ ...alvo, duration: voo, curve: 1.5, essential: true }) : mapa.jumpTo(alvo);
  }

  alvo(m) {
    const longe = { pitch: 0, bearing: 0, padding: { top: 0, bottom: 150, left: 0, right: 0 } }, cheio = { top: 0, bottom: 0, left: 0, right: 0 };   // o globo inteiro fica acima do rosto
    if (m.quakes) return { center: m.center, zoom: 1.9, ...longe };
    if (!m.pins) return { center: [-48, -14], zoom: 1.8, ...longe };
    this.mapa.setPadding(cheio);
    const pontos = m.route ?? (m.pins.length > 1 ? m.pins.map(p => [p.lon, p.lat]) : m.bounds ? [[m.bounds[0], m.bounds[1]], [m.bounds[2], m.bounds[3]]] : null);
    if (!pontos) return { center: m.center, zoom: 16, pitch: 52, bearing: -18 };
    const lon = pontos.map(p => p[0]), lat = pontos.map(p => p[1]), o = Math.min(...lon), l = Math.max(...lon);
    if (l - o > 170) return { center: m.center, zoom: 2.2, ...longe };                        // países que cruzam a linha da data
    const x = innerWidth > 1080 ? 400 : 60, c = this.mapa.cameraForBounds([[o, Math.min(...lat)], [l, Math.max(...lat)]], { padding: { left: Math.min(x, innerWidth*.28), right: Math.min(x, innerWidth*.28), top: 110, bottom: 190 }, maxZoom: 16 });
    return { center: c?.center ?? m.center, zoom: Math.max(1.6, c?.zoom ?? 10), pitch: m.route || (c?.zoom ?? 0) < 11 ? 0 : 40, bearing: 0 };
  }

  pino(p) {
    const e = document.createElement('div'); e.className = p.number ? 'pino' : 'pino centro';
    const b = document.createElement('b'), n = document.createElement('span'); b.textContent = p.number || ''; n.textContent = p.name; e.append(b, n);
    return new this.lib.Marker({ element: e, anchor: 'left', offset: [-13, 0] }).setLngLat([p.lon, p.lat]).addTo(this.mapa);
  }
  // A rota se acende da saída à chegada.
  desenha(r) {
    const fonte = this.mapa.getSource('rota'); if (calmo) { fonte.setData(linha(r)); return; }
    let i = 0; const passo = Math.max(1, Math.ceil(r.length/40));
    this.traco = setInterval(() => { i = Math.min(r.length, i + passo); if (i > 1) fonte.setData(linha(r.slice(0, i))); if (i >= r.length) clearInterval(this.traco); }, 34);
  }

  fecha(ja = false) {
    this.vez++; clearInterval(this.traco); const mapa = this.mapa; this.mapa = null; this.abrindo = null; this.pinos = [];
    this.caixa.classList.remove('pronto'); document.body.classList.remove('com-mapa'); this.aoMudar();
    if (mapa) ja ? mapa.remove() : setTimeout(() => mapa.remove(), 600);
  }
}
