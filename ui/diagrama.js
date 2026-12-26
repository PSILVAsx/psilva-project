// Diagrama: só desenha o que o programa já posicionou (src/Aura.Core/Diagrams). Nada aqui decide lugar nem lê texto como código.
const NS = 'http://www.w3.org/2000/svg';
const sv = (nome, attrs = {}, texto) => { const e = document.createElementNS(NS, nome); for (const k in attrs) if (attrs[k] != null) e.setAttribute(k, attrs[k]); if (texto != null) e.textContent = texto; return e; };
const LINHA = 22;

export class Diagrama {
  constructor(aoMudar) { this.caixa = document.getElementById('diagrama'); this.aoMudar = aoMudar; this.pecas = new Map(); addEventListener('resize', () => this.cabe()); }
  get aberto() { return !!this.cena; }

  recebe(m) { m.action === 'show' && m.scene ? this.mostra(m) : this.fecha(); }

  mostra(m) {
    clearTimeout(this.sumindo);
    if (!this.svg) {
      this.svg = sv('svg'); const seta = sv('marker', { id: 'seta', viewBox: '0 0 10 10', refX: 9, refY: 5, markerWidth: 9, markerHeight: 9, orient: 'auto', markerUnits: 'userSpaceOnUse' }); seta.append(sv('path', { d: 'M0 0L10 5L0 10z' }));
      const defs = sv('defs'); defs.append(seta); this.raias = sv('g'); this.fios = sv('g'); this.nos = sv('g'); this.svg.append(defs, this.raias, this.fios, this.nos);
      this.titulo = Object.assign(document.createElement('h1')); this.caixa.replaceChildren(this.titulo, this.svg);
    }
    document.body.classList.add('com-diagrama'); this.caixa.classList.add('pronto'); this.caixa.classList.toggle('rascunho', !!m.draft); this.aoMudar();
    this.titulo.textContent = m.title ?? ''; this.cena = m.scene; const vivos = new Set();

    this.raias.replaceChildren(...m.scene.bands.flatMap((b, i) => [sv('rect', { class: i % 2 ? 'raia par' : 'raia', x: 0, y: b.y, width: m.scene.w, height: b.h, rx: 14 }), sv('text', { class: 'quem', transform: `translate(24 ${b.y + b.h/2}) rotate(-90)` }, b.text)]));

    for (const n of m.scene.shapes) {
      vivos.add(n.key); let g = this.pecas.get(n.key);
      if (!g) { g = sv('g', { class: 'no nasce' }); this.pecas.set(n.key, g); this.nos.append(g); }
      const jeito = JSON.stringify([n.form, n.w, n.h, n.lines, n.number]);
      if (g.jeito !== jeito) { g.jeito = jeito; g.dataset.forma = n.form; g.replaceChildren(...this.no(n)); }
      g.style.transform = `translate(${n.x}px, ${n.y}px)`;
    }
    for (const w of m.scene.wires) {
      const chave = 'fio:' + w.key; vivos.add(chave); let g = this.pecas.get(chave);
      if (!g) { g = sv('g', { class: 'fio nasce' }); this.pecas.set(chave, g); this.fios.append(g); }
      g.replaceChildren(sv('path', { d: w.path, class: w.dashed ? 'tracejado' : null, 'marker-end': w.arrow ? 'url(#seta)' : null }), ...(w.label ? [sv('text', { x: w.labelX, y: w.labelY, 'text-anchor': w.anchor }, w.label)] : []));
    }
    for (const [k, g] of this.pecas) if (!vivos.has(k)) { this.pecas.delete(k); g.remove(); }
    this.cabe();
  }

  no(n) {
    if (n.form === 'label' || n.form === 'tick') {
      const c = n.form === 'tick', x = c ? n.w/2 : n.number ? 32 : 0, p = [sv('text', { class: 'solto', x, y: n.h/2 + 6, 'text-anchor': c ? 'middle' : 'start' }, n.lines[0])];
      if (n.number) p.push(sv('circle', { class: 'bola', cx: 13, cy: n.h/2, r: 12 }), sv('text', { class: 'numero-no', x: 13, y: n.h/2 + 4.5 }, n.number)); return p;
    }
    const { w, h } = n, meio = h/2, forma = n.form === 'question' || n.form === 'milestone' ? sv('polygon', { points: `0,${meio} ${w/2},0 ${w},${meio} ${w/2},${h}` })
      : n.form === 'start' || n.form === 'end' ? sv('circle', { cx: w/2, cy: meio, r: w/2 - 2 }) : sv('rect', { width: w, height: h, rx: ['root', 'branch', 'item'].includes(n.form) ? Math.min(22, h/2) : 12 });
    const texto = sv('text', { class: 'letra' }); n.lines.forEach((l, i) => texto.append(sv('tspan', { x: w/2, y: meio + (i - (n.lines.length - 1)/2)*LINHA + 6 }, l)));
    const partes = [forma, texto];
    if (n.number) { const q = n.form === 'question', x = q ? w/2 - 34 : 4, y = q ? 14 : 2; partes.push(sv('circle', { class: 'bola', cx: x, cy: y, r: 12 }), sv('text', { class: 'numero-no', x, y: y + 4.5 }, n.number)); }
    return partes;
  }

  // Enquadra tudo entre o título e o rosto, sem aumentar demais um desenho pequeno. Com painéis, deixa as colunas livres.
  cabe() {
    if (!this.cena) return;
    const { w, h } = this.cena, r = this.svg.getBoundingClientRect(), k = Math.min(1.35, r.width/(w + 40), r.height/(h + 40)); this.escala = k;
    const vw = r.width/k, vh = r.height/k; this.svg.setAttribute('viewBox', `${(w - vw)/2} ${(h - vh)/2} ${vw} ${vh}`);
  }

  fecha() {
    if (!this.cena) return;
    this.cena = null; document.body.classList.remove('com-diagrama'); this.caixa.classList.remove('pronto'); this.aoMudar();
    this.sumindo = setTimeout(() => { this.caixa.replaceChildren(); this.svg = null; this.pecas.clear(); }, 600);
  }
}
