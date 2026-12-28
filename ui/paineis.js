// As informações nascem da figura: sem caixas, presas a arcos no mesmo centro dos anéis dela.
// Cada bloco é desenhado a partir de dados (nunca de HTML vindo de fora).
const NS = 'http://www.w3.org/2000/svg';
const el = (nome, classe, texto) => { const e = document.createElement(nome); if (classe) e.className = classe; if (texto != null) e.textContent = texto; return e; };
const sv = (nome, attrs = {}, texto) => { const e = document.createElementNS(NS, nome); for (const k in attrs) e.setAttribute(k, attrs[k]); if (texto != null) e.textContent = texto; return e; };
const TONS = ['#8fdcff', '#4a9be0', '#6fe3b4', '#ffb95c'];
const POR_LADO = 3, VAO = 40;
const CEU = {
  clear: 'M12 7.5a4.5 4.5 0 1 0 0 9a4.5 4.5 0 1 0 0-9M12 2v2M12 20v2M2 12h2M20 12h2M5 5l1.4 1.4M17.6 17.6 19 19M5 19l1.4-1.4M17.6 6.4 19 5',
  cloud: 'M7 18a4 4 0 0 1 .3-8A5.5 5.5 0 0 1 18 11.500a3.3 3.3 0 0 1-.6 6.500z', fog: 'M4 8h16M6 12h12M4 16h16',
  rain: 'M7 14a3.6 3.6 0 0 1 .3-7A5.5 5.5 0 0 1 18 8a3 3 0 0 1-.6 6zM8 17.500l-1 3M12.5 17.500l-1 3M17 17.500l-1 3',
  storm: 'M7 14a3.6 3.6 0 0 1 .3-7A5.5 5.5 0 0 1 18 8a3 3 0 0 1-.6 6M13 12l-3 5h4l-3 5', snow: 'M12 3v18M4.2 7.500l15.6 9M19.8 7.500l-15.6 9',
};
const ponto = (cx, cy, r, a) => `${(cx + r*Math.cos(a)).toFixed(1)} ${(cy + r*Math.sin(a)).toFixed(1)}`;
const volta = (cx, cy, r, de, ate) => `M${ponto(cx, cy, r, de)}A${r} ${r} 0 ${ate - de > Math.PI ? 1 : 0} 1 ${ponto(cx, cy, r, ate)}`;

const BLOCOS = {
  number: b => { const d = el('div', 'numero'); const v = el('b', '', b.value); if (b.level) d.dataset.nivel = b.level; d.append(v, el('span', '', b.caption ?? '')); return d; },
  // Anéis no mesmo centro, como os da figura. "antes" guarda o valor anterior: ao atualizar, o arco anda de um para o outro.
  gauges: (b, antes) => {
    const d = el('div', 'aneis'), um = b.items.length === 1, cx = um ? 92 : 222, cy = 92, s = sv('svg', { viewBox: um ? '0 0 184 184' : '0 0 316 184', role: 'img', 'aria-label': b.items.map(g => `${g.label} ${g.text}`).join(', ') });
    b.items.slice(0, 3).forEach((g, i) => {
      const r = 82 - i*23, k = sv('g'), pct = Math.min(100, Math.max(0, g.percent ?? 0)), de = -Math.PI/2, fim = um ? Math.PI*1.4999 : Math.PI, traco = volta(cx, cy, r, de, fim);
      if (g.level) k.dataset.nivel = g.level;
      const v = sv('path', { class: 'valor', d: traco, pathLength: 100, 'stroke-dasharray': '100 200', 'stroke-dashoffset': 100 - (antes?.get(g.label) ?? 0), 'data-nome': g.label, 'data-pct': pct });
      k.append(sv('path', { class: 'trilho', d: traco }), v); setTimeout(() => v.setAttribute('stroke-dashoffset', 100 - pct), 60);
      if (um) k.append(sv('text', { class: 'grande', x: cx, y: cy - 4 }, g.text), sv('text', { class: 'legenda-anel', x: cx, y: cy + 28 }, g.label));
      else { const t = sv('text', { class: 'nome-anel', x: cx - 12, y: cy - r + 5 }, g.label + ' '); t.append(sv('tspan', { class: 'forte' }, g.text)); k.append(t); }
      s.append(k);
    });
    d.append(s); return d;
  },
  // Os itens numerados podem ser escolhidos por voz ("abre a segunda"): o número vira o que mais aparece.
  rows: b => {
    const u = el('ul', 'linhas');
    for (const r of b.items) {
      const l = el('li'), n = /^(\d+)\. (.+)$/s.exec(r.label); if (r.level) l.dataset.nivel = r.level;
      if (n) { l.className = 'conta'; l.append(el('b', 'n', n[1])); }
      l.append(el('span', 'r', n ? n[2] : r.label)); if (r.value) l.append(el('span', 'v', r.value)); if (r.detail) l.append(el('span', 'd', r.detail)); u.append(l);
    }
    return u;
  },
  week: b => {
    const u = el('ul', 'semana'), lo = Math.min(...b.items.map(d => d.min)), hi = Math.max(...b.items.map(d => d.max)), vao = hi - lo || 1;
    for (const d of b.items) {
      const l = el('li'); l.title = d.detail; l.ariaLabel = `${d.name}: ${d.detail}, ${Math.round(d.min)}° a ${Math.round(d.max)}°`;
      const ceu = sv('svg', { viewBox: '0 0 24 24', class: 'ceu', 'aria-hidden': 'true' }); ceu.append(sv('path', { d: CEU[d.sky] ?? CEU.cloud }));
      const faixa = el('span', 'faixa'), luz = el('i'); luz.style.left = `${(d.min - lo)/vao*100}%`; luz.style.right = `${(hi - d.max)/vao*100}%`; faixa.append(luz);
      l.append(ceu, el('span', 'dia', d.name.replace('-feira', '')), el('span', 'min', `${Math.round(d.min)}°`), faixa, el('span', 'max', `${Math.round(d.max)}°`), el('span', d.rain >= 50 ? 'agua muita' : 'agua', d.rain >= 10 ? `${d.rain}%` : '')); u.append(l);
    }
    return u;
  },
  // O dia inteiro numa linha: o que já passou é poeira, o que falta é luz, e cada compromisso é um ponto.
  agenda: b => {
    const s = sv('svg', { viewBox: '0 0 320 46', class: 'agenda', 'aria-hidden': 'true' }), x = h => 4 + 312*Math.min(24, Math.max(0, h))/24, agora = b.now ?? 0;
    s.append(sv('path', { class: 'foi', d: `M4 20H${x(agora)}` }), sv('path', { class: 'vem', d: `M${x(agora)} 20H316` }));
    for (const h of [0, 6, 12, 18, 24]) s.append(sv('text', { x: x(h), y: 42, 'text-anchor': h === 0 ? 'start' : h === 24 ? 'end' : 'middle' }, `${h}h`));
    if (b.now != null) s.append(sv('path', { class: 'agora', d: `M${x(agora)} 8V32` }));
    for (const h of b.at) s.append(sv('circle', { cx: x(h), cy: 20, r: 5, class: b.now != null && h < b.now ? 'passou' : 'falta' }));
    return s;
  },
  countdown: (b, _, painel) => {
    const d = el('div', 'tempo'), s = sv('svg', { viewBox: '0 0 184 184', 'aria-hidden': 'true' }), riscos = [], n = 60, v = el('b'), u = el('span', 'unidade');
    for (let i = 0; i < n; i++) { const a = -Math.PI/2 + 2*Math.PI*i/n, r = sv('path', { d: `M${ponto(92, 92, 76, a)}L${ponto(92, 92, i % 5 ? 84 : 88, a)}` }); riscos.push(r); s.append(r); }
    const meio = el('div', 'meio'); meio.append(v, u); d.append(s, meio, el('p', '', b.caption));
    const conta = () => {
      const falta = Math.max(0, b.ends - Date.now()), min = falta/60000, acesos = Math.ceil(Math.min(1, min/b.minutes)*n);
      riscos.forEach((r, i) => r.classList.toggle('aceso', i >= n - acesos)); v.textContent = min > 1 ? Math.ceil(min) : Math.ceil(falta/1000); u.textContent = min > 1 ? 'min' : 's';
      if (falta <= 0) { clearInterval(relogio); setTimeout(() => d.isConnected && painel.acaba?.(), 4000); }
    };
    const relogio = setInterval(() => d.isConnected ? conta() : clearInterval(relogio), 1000); conta(); return d;
  },
  series: b => {
    const d = el('div', 'serie'), W = 324, H = 120, s = sv('svg', { viewBox: `0 0 ${W} ${H}` });
    const todos = b.series.flatMap(x => x.points); if (!todos.length) return d;
    const lo = Math.min(...todos), hi = Math.max(...todos), folga = (hi - lo || 1)*.15;
    const a = lo - folga, z = hi + folga, x0 = 34, x1 = W - 52, y = v => 104 - (v - a)/(z - a)*92;
    for (const v of new Set([lo, hi])) s.append(sv('line', { class: 'grade', x1: x0, x2: x1, y1: y(v), y2: y(v) }), sv('text', { class: 'eixo', x: x0 - 8, y: y(v) + 4, 'text-anchor': 'end' }, Math.round(v) + (b.unit ?? '')));
    const pontas = [];
    b.series.forEach((x, i) => {
      if (!x.points.length) return; const n = x.points.length - 1, cor = TONS[i % TONS.length], onde = j => x0 + (x1 - x0)*(n ? j/n : 1);
      s.append(sv('path', { stroke: cor, d: x.points.map((v, j) => `${j ? 'L' : 'M'}${onde(j).toFixed(1)} ${y(v).toFixed(1)}`).join('') }), sv('circle', { cx: x1, cy: y(x.points.at(-1)), r: 3, fill: cor }));
      pontas.push({ y: y(x.points.at(-1)), cor, nome: x.name });
    });
    pontas.sort((p, q) => p.y - q.y).forEach((p, k) => { if (k) p.y = Math.max(p.y, pontas[k - 1].y + 16); s.append(sv('text', { class: 'nome', fill: p.cor, x: x1 + 8, y: p.y + 4 }, p.nome)); });
    (b.labels ?? []).forEach((t, i, v) => s.append(sv('text', { class: 'eixo', x: x0 + (x1 - x0)*i/(v.length - 1 || 1), y: 119, 'text-anchor': i === 0 ? 'start' : i === v.length - 1 ? 'end' : 'middle' }, t)));
    d.append(s); return d;
  },
  // Câmera pública no tocador oficial. Começa sem som, e só o identificador vem de fora.
  live: b => {
    const d = el('div', 'camera'); if (!/^[\w-]{11}$/.test(b.id) || document.body.classList.contains('compacto')) return d;
    const f = Object.assign(document.createElement('iframe'), { title: b.name, allow: 'autoplay; encrypted-media', referrerPolicy: 'strict-origin-when-cross-origin' });
    f.setAttribute('sandbox', 'allow-scripts allow-same-origin allow-presentation allow-popups'); f.src = `https://www.youtube-nocookie.com/embed/${b.id}?autoplay=1&mute=1&playsinline=1&rel=0&origin=${encodeURIComponent(location.origin)}`;
    d.append(f); return d;
  },
  text: b => el('p', 'texto', b.text),
};

// Sorteio fixo por painel: a poeira não pula de lugar a cada atualização.
const dado = nome => { let n = 7; for (const c of nome) n = (n*31 + c.charCodeAt(0)) >>> 0; return () => (n = (n*1664525 + 1013904223) >>> 0)/4294967296; };

export class Paineis {
  constructor(rosto) {
    this.rosto = rosto; this.mapa = new Map(); this.fios = new Map();
    this.lados = { e: document.getElementById('esquerda'), d: document.getElementById('direita') };
    this.tela = document.getElementById('filamentos'); this.pergunta = document.getElementById('pergunta');
    addEventListener('resize', () => this.arruma()); document.getElementById('palco').addEventListener('scroll', () => this.estreito && this.tece());
    // Vídeo tocando sem ninguém ver só gasta: some junto com a janela.
    document.addEventListener('visibilitychange', () => { if (document.hidden) this.remove('camera'); });
    document.fonts?.ready.then(() => this.arruma()); this.arruma();
  }
  get estreito() { return innerWidth <= 1080; }

  mostra(p) {
    const existe = this.mapa.get(p.id);
    if (existe) {                       // já está na tela: atualiza no lugar
      const antes = new Map([...existe.querySelectorAll('.valor')].map(v => [v.dataset.nome, +v.dataset.pct]));
      existe.replaceChildren(...this.conteudo(p, antes));
      existe.classList.remove('novo-dado'); void existe.offsetWidth; existe.classList.add('novo-dado');
      this.mapa.delete(p.id); this.mapa.set(p.id, existe); this.cabe(existe.parentElement); this.arruma(); return;
    }
    const n = l => l.querySelectorAll('.painel:not(.sai)').length;
    if (this.mapa.size >= POR_LADO*2) this.remove(this.mapa.keys().next().value);
    const lado = n(this.lados.d) <= n(this.lados.e) ? this.lados.d : this.lados.e;
    const e = el('article', 'painel'); e.dataset.id = p.id; e.append(...this.conteudo(p));
    this.mapa.set(p.id, e);
    if (this.estreito) lado.prepend(e); else lado.append(e);
    this.rosto.bate(.7); if (this.estreito) document.getElementById('palco').scrollTo({ top: 0, behavior: 'smooth' });
    this.cabe(lado); this.arruma();
  }
  conteudo(p, antes) {
    const f = [el('h2', '', p.title)], painel = { acaba: () => this.remove(p.id) };
    for (const b of p.blocks ?? []) { const r = BLOCOS[b.type]; if (r) { const x = r(b, antes, painel); x.classList.add('bloco'); f.push(x); } }
    if (p.source || p.updated) f.push(el('p', 'origem', [p.source, p.updated].filter(Boolean).join(', ')));
    return f;
  }
  // Se a coluna passar da altura da tela, sai o painel mais antigo daquele lado. Um só, grande demais, perde as últimas linhas e diz quantas.
  cabe(lado) {
    if (this.estreito || !lado) return;
    const vivos = [...lado.querySelectorAll('.painel:not(.sai)')], alto = vivos.reduce((s, e) => s + e.offsetHeight + VAO, 0), teto = innerHeight - 90;
    if (alto <= teto) return;
    if (vivos.length > 1) { this.remove([...this.mapa.keys()].find(k => vivos.includes(this.mapa.get(k)))); this.cabe(lado); return; }
    const linhas = [...vivos[0].querySelectorAll('.linhas > li')]; let fora = 0;
    while (linhas.length > 1 && vivos[0].offsetHeight + VAO > teto - 24) { linhas.pop().remove(); fora++; }
    if (fora) linhas[0].parentElement.after(el('p', 'resto', document.documentElement.lang === 'en' ? `and ${fora} more` : `e mais ${fora}`));
  }
  remove(id) {
    const e = this.mapa.get(id); if (!e) return;
    this.mapa.delete(id); e.classList.add('sai'); const fio = this.fios.get(e); this.fios.delete(e); fio?.classList.add('sai');
    setTimeout(() => { e.remove(); fio?.remove(); this.arruma(); }, 520); this.arruma();
  }
  limpa() { for (const id of [...this.mapa.keys()]) this.remove(id); }

  // Uma pergunta de sim ou não fica no centro, aos pés da figura. Nada nela é clicável: a resposta é por voz.
  pergunte({ question, yes, no, answer }) {
    clearTimeout(this.fimPergunta); const q = this.pergunta, b = document.body;
    if (question) { q.replaceChildren(el('p', '', question), el('b', 'sim', yes), el('b', 'nao', no)); q.removeAttribute('data-resposta'); b.classList.add('perguntando'); this.arruma(); return; }
    if (answer != null) q.dataset.resposta = answer ? 'sim' : 'nao';
    this.fimPergunta = setTimeout(() => { b.classList.remove('perguntando'); this.arruma(); }, answer == null ? 0 : 700);
  }

  // A figura fica sozinha e grande; recua um pouco quando há informações.
  arruma() {
    const n = this.mapa.size, ultimo = [...this.mapa.values()].at(-1), b = document.body.classList, ask = b.contains('perguntando');
    b.toggle('com-paineis', n > 0);
    for (const e of this.mapa.values()) e.classList.toggle('antigo', e !== ultimo && n > 2);
    const m = Math.min(innerWidth, innerHeight), livre = innerWidth/2 - document.getElementById('esquerda').offsetWidth - 70;   // vão entre as colunas
    if (b.contains('compacto')) this.rosto.posiciona(.5, .385, .435, .25);
    else if (b.contains('com-mapa') || b.contains('com-diagrama')) this.rosto.posiciona(.5, .885, .105, 0);
    else if (this.estreito) this.rosto.posiciona(.5, n ? .23 : ask ? .38 : .46, n ? Math.min(.36, .20*innerHeight/m) : ask ? .36 : .42);
    else this.rosto.posiciona(.5, ask ? .43 : .49, Math.min(ask ? .37 : 1, n ? Math.min(.43, livre/m) : .455), n ? .1 : 1);
    cancelAnimationFrame(this.quadro); this.quadro = requestAnimationFrame(() => this.tece());
  }

  // Cada informação encosta num arco com o mesmo centro dos anéis, e o texto acompanha a curva.
  tece() {
    const L = this.rosto.lugarAlvo, m = Math.min(innerWidth, innerHeight), cx = innerWidth*L.x, cy = innerHeight*L.y, anel = m*L.raio*.675;
    const livre = document.body.classList.contains('com-mapa') || document.body.classList.contains('com-diagrama') || document.body.classList.contains('compacto');
    this.tela.setAttribute('viewBox', `0 0 ${innerWidth} ${innerHeight}`);
    for (const e of this.mapa.values()) {
      let g = this.fios.get(e); const nova = !g; if (nova) { g = sv('g', { class: 'liga' }); this.fios.set(e, g); this.tela.append(g); }
      const partes = [...e.children].flatMap(x => x.matches('.linhas, .semana, .numero') ? [...x.children] : [x]);
      if (livre || this.estreito) { for (const x of partes) x.style.transform = ''; g.replaceChildren(); if (!livre) this.descida(g, e, cx, cy, m*L.raio, nova); continue; }
      const dir = e.parentElement === this.lados.d, s = dir ? 1 : -1, topo = e.offsetTop + e.offsetParent.getBoundingClientRect().top, alto = e.offsetHeight;
      const beira = dir ? e.offsetLeft + e.offsetParent.getBoundingClientRect().left : innerWidth - (e.offsetLeft + e.offsetWidth + e.offsetParent.getBoundingClientRect().left), R = Math.abs(beira - (dir ? cx : innerWidth - cx)) - 20;
      const recuo = y => { const dy = Math.min(Math.abs(y - cy), R*.86); return R - Math.sqrt(R*R - dy*dy); };
      for (const x of partes) x.style.transform = `translateX(${(-s*Math.min(recuo(topo + x.offsetTop), recuo(topo + x.offsetTop + x.offsetHeight))).toFixed(1)}px)`;
      this.arco(g, e.dataset.id, cx, cy, R, topo - 6, topo + alto + 6, s, anel, nova);
    }
  }
  arco(g, id, cx, cy, R, y0, y1, s, anel, nova) {
    const ang = y => Math.asin(Math.max(-.86, Math.min(.86, (y - cy)/R))), a0 = ang(y0), a1 = ang(y1), p = (r, a) => `${(cx + s*r*Math.cos(a)).toFixed(1)} ${(cy + r*Math.sin(a)).toFixed(1)}`;
    const no = ang(y0 + 22), sorte = dado(id); let po = '', brilho = '';
    // Poeira dos dois lados do arco, mais densa perto dele, e um rastro solto na direção da figura.
    for (let i = 0, n = Math.round(60 + (a1 - a0)*R*.7); i < n; i++) { const a = a0 - .05 + (a1 - a0 + .1)*sorte(), longe = (sorte() - .5)*(sorte()*46); if (i % 6) po += `M${p(R + longe, a)}h0`; else brilho += `M${p(R + longe*.4, a)}h0`; }
    for (let i = 0; i < 46; i++) { const t = sorte(), r = anel + (R - anel)*t; po += `M${p(r, no + (sorte() - .5)*.16*(1 - t*.7))}h0`; }
    const curva = `M${p(R, a0)}A${R} ${R} 0 0 ${s > 0 ? 1 : 0} ${p(R, a1)}`, fio = `M${p(anel, no*.72)}Q${p((anel + R)/2, no*.8)} ${p(R, no)}`;
    this.desenha(g, [['po', po], ['po forte', brilho], ['arco', curva], ['fio', fio]], p(R, no), nova);
  }
  // Janela estreita: a informação desce da base da figura.
  descida(g, e, cx, cy, raio, nova) {
    const r = e.getBoundingClientRect(), primeiro = e === [...this.mapa.values()].at(-1), y = r.top - 24, sorte = dado(e.dataset.id), meia = Math.min(r.width/2, 210); let po = '';
    if (!primeiro || y < cy + raio*.7) { g.replaceChildren(); return; }
    for (let i = 0; i < 120; i++) { const u = (sorte() - .5)*2; po += `M${(cx + u*meia).toFixed(1)} ${(y + 9*u*u + (sorte() - .5)*12).toFixed(1)}h0`; }
    this.desenha(g, [['po', po], ['arco', `M${cx - meia} ${y + 9}Q${cx} ${y - 9} ${cx + meia} ${y + 9}`]], `${cx} ${y}`, nova);
  }
  desenha(g, tracos, no, nova) {
    const [x, y] = no.split(' ');
    if (g.childElementCount !== tracos.length + 1) g.replaceChildren(...tracos.map(() => sv('path', { pathLength: 1 })), sv('circle', { class: 'no', r: 3.5 }));
    tracos.forEach(([c, d], i) => { const t = g.children[i]; t.setAttribute('class', c); t.setAttribute('d', d); if (c.startsWith('po')) t.removeAttribute('pathLength'); });
    g.lastChild.setAttribute('cx', x); g.lastChild.setAttribute('cy', y); if (nova) g.classList.add('nasce');
  }
}
