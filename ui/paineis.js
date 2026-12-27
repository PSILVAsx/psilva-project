// Painéis: cada bloco é desenhado a partir de dados (nunca de HTML vindo de fora).
const NS = 'http://www.w3.org/2000/svg';
const el = (nome, classe, texto) => { const e = document.createElement(nome); if (classe) e.className = classe; if (texto != null) e.textContent = texto; return e; };
const sv = (nome, attrs = {}, texto) => { const e = document.createElementNS(NS, nome); for (const k in attrs) e.setAttribute(k, attrs[k]); if (texto != null) e.textContent = texto; return e; };
const TONS = ['#58b4ff', '#c08bff', '#6fe3b4', '#ffb95c'];
const POR_LADO = 3;

const BLOCOS = {
  number: b => { const d = el('div', 'numero'); const v = el('b', '', b.value); if (b.level) { d.dataset.nivel = b.level; v.style.color = 'var(--tom)'; } d.append(v, el('span', '', b.caption ?? '')); return d; },
  gauges: b => {
    const d = el('div', 'medidores');
    for (const g of b.items) {
      const m = el('div', 'medidor'), s = sv('svg', { viewBox: '0 0 88 88' }), c = 2*Math.PI*37, arco = c*.75;
      const pct = Math.min(100, Math.max(0, g.percent ?? 0));
      if (g.level) m.dataset.nivel = g.level;
      const base = { cx: 44, cy: 44, r: 37, transform: 'rotate(135 44 44)' };
      const v = sv('circle', { ...base, class: 'valor', 'stroke-dasharray': `${arco} ${c}`, 'stroke-dashoffset': arco });
      s.append(sv('circle', { ...base, class: 'trilho', 'stroke-dasharray': `${arco} ${c}` }), v, sv('text', { x: 44, y: 45 }, g.text));
      setTimeout(() => v.setAttribute('stroke-dashoffset', arco*(1 - pct/100)), 60);
      m.append(s, el('span', '', g.label)); d.append(m);
    }
    return d;
  },
  rows: b => {
    const u = el('ul', 'linhas');
    for (const r of b.items) { const l = el('li'); if (r.level) l.dataset.nivel = r.level; l.append(el('span', 'r', r.label), el('span', 'v', r.value ?? '')); if (r.detail) l.append(el('span', 'd', r.detail)); u.append(l); }
    return u;
  },
  series: b => {
    const d = el('div', 'serie'), W = 324, H = 120, s = sv('svg', { viewBox: `0 0 ${W} ${H}` });
    const todos = b.series.flatMap(x => x.points), lo = Math.min(...todos), hi = Math.max(...todos), folga = (hi - lo || 1)*.15;
    const a = lo - folga, z = hi + folga, x0 = 34, x1 = W - 52, y = v => 104 - (v - a)/(z - a)*92;
    for (const v of [lo, hi]) s.append(sv('line', { class: 'grade', x1: x0, x2: x1, y1: y(v), y2: y(v) }), sv('text', { class: 'eixo', x: x0 - 8, y: y(v) + 4, 'text-anchor': 'end' }, Math.round(v) + (b.unit ?? '')));
    const pontas = [];
    b.series.forEach((x, i) => {
      const n = x.points.length - 1 || 1;
      s.append(sv('path', { stroke: TONS[i], d: x.points.map((v, j) => `${j ? 'L' : 'M'}${(x0 + (x1 - x0)*j/n).toFixed(1)} ${y(v).toFixed(1)}`).join('') }));
      pontas.push({ y: y(x.points.at(-1)), i, nome: x.name });
    });
    pontas.sort((p, q) => p.y - q.y).forEach((p, k) => { if (k) p.y = Math.max(p.y, pontas[k - 1].y + 16); s.append(sv('text', { class: 'nome', fill: TONS[p.i], x: x1 + 8, y: p.y + 4 }, p.nome)); });
    (b.labels ?? []).forEach((t, i, v) => s.append(sv('text', { class: 'eixo', x: x0 + (x1 - x0)*i/(v.length - 1 || 1), y: 119, 'text-anchor': i === 0 ? 'start' : i === v.length - 1 ? 'end' : 'middle' }, t)));
    d.append(s); return d;
  },
  text: b => el('p', 'texto', b.text),
};

export class Paineis {
  constructor(rosto) {
    this.rosto = rosto; this.mapa = new Map(); this.compacto = false;
    this.lados = { e: document.getElementById('esquerda'), d: document.getElementById('direita') };
    this.fio = document.getElementById('filamentos');
    addEventListener('resize', () => this.arruma()); this.arruma();
  }
  get estreito() { return innerWidth <= 1080; }

  mostra(p) {
    const existe = this.mapa.get(p.id);
    if (existe) {                       // já está na tela: atualiza no lugar
      existe.replaceChildren(...this.conteudo(p));
      existe.classList.remove('novo-dado'); void existe.offsetWidth; existe.classList.add('novo-dado');
      this.mapa.delete(p.id); this.mapa.set(p.id, existe); this.arruma(); return;
    }
    const n = l => l.querySelectorAll('.painel:not(.sai)').length;
    if (this.mapa.size >= POR_LADO*2) this.remove(this.mapa.keys().next().value);
    const lado = n(this.lados.d) <= n(this.lados.e) ? this.lados.d : this.lados.e;
    const e = el('article', 'painel'); e.dataset.id = p.id; e.append(...this.conteudo(p));
    this.mapa.set(p.id, e);
    if (this.estreito) lado.prepend(e); else lado.append(e);
    this.arruma(); this.rosto.bate(.7);
    if (!this.estreito) this.liga(e, lado === this.lados.d);
    else document.getElementById('palco').scrollTo({ top: 0, behavior: 'smooth' });
    this.cabe(lado);
  }
  conteudo(p) {
    const f = [el('h2', '', p.title)];
    for (const b of p.blocks ?? []) { const r = BLOCOS[b.type]; if (r) { const x = r(b); x.classList.add('bloco'); f.push(x); } }
    if (p.source) f.push(el('p', 'origem', p.updated ? `${p.source}, ${p.updated}` : p.source));
    return f;
  }
  // Se a coluna passar da altura da tela, sai o painel mais antigo daquele lado.
  cabe(lado) {
    if (this.estreito) return;
    const vivos = [...lado.querySelectorAll('.painel:not(.sai)')], alto = vivos.reduce((s, e) => s + e.offsetHeight + 34, 0);
    if (alto > innerHeight - 60 && vivos.length > 1) { this.remove([...this.mapa.keys()].find(k => vivos.includes(this.mapa.get(k)))); this.cabe(lado); }
  }
  remove(id) {
    const e = this.mapa.get(id); if (!e) return;
    this.mapa.delete(id); e.classList.add('sai');
    setTimeout(() => { e.remove(); this.arruma(); }, 520); this.arruma();
  }
  limpa() { for (const id of [...this.mapa.keys()]) this.remove(id); }

  // O rosto fica sozinho e grande; recua um pouco quando há painéis.
  arruma() {
    const n = this.mapa.size, ultimo = [...this.mapa.values()].at(-1);
    document.body.classList.toggle('com-paineis', n > 0);
    for (const e of this.mapa.values()) e.classList.toggle('antigo', e !== ultimo && n > 2);
    const m = Math.min(innerWidth, innerHeight), livre = innerWidth/2 - document.getElementById('esquerda').offsetWidth - 70;   // vão entre as colunas
    if (document.body.classList.contains('compacto')) this.rosto.posiciona(.5, .385, .435, .25);
    else if (document.body.classList.contains('com-mapa') || document.body.classList.contains('com-diagrama')) this.rosto.posiciona(.5, .885, .105, 0);
    else if (this.estreito) this.rosto.posiciona(.5, n ? .23 : .46, n ? Math.min(.36, .20*innerHeight/m) : .42);
    else this.rosto.posiciona(.5, .49, n ? Math.min(.43, livre/m) : .455, n ? .1 : 1);
  }
  liga(e, direita) {
    requestAnimationFrame(() => {
      const L = this.rosto.lugarAlvo, m = Math.min(innerWidth, innerHeight), s = direita ? 1 : -1;
      const x0 = innerWidth*L.x + s*m*L.raio*.96, y0 = innerHeight*L.y, r = e.getBoundingClientRect(), x1 = innerWidth*L.x + s*(innerWidth*.5 - parseFloat(getComputedStyle(e.closest('#palco')).paddingRight) - r.width), y1 = r.top + r.height/2;
      const c = sv('path', { pathLength: 1, d: `M${x0} ${y0}C${x0 + s*90} ${y0} ${x1 - s*110} ${y1} ${x1} ${y1}` });
      this.fio.append(c); setTimeout(() => c.remove(), 1300);
    });
  }
}
