// O rosto da AURA: milhares de partículas minúsculas de energia, soltas no vazio, que se juntam em uma máscara (WebGL 2).
//
// Não há superfície, contorno nem cor sólida: só pontos. Os traços existem porque mais pontos correm por ali.
// Ao falar, a voz sai da boca e atravessa o rosto: cada ponto se afasta conforme o volume de verdade (microfone ou fala).
// A forma é desenho próprio: sobrancelha em V, olhos inclinados, placas no rosto e boca em lâminas.
//
// Custo: em espera desenha poucos quadros por segundo; com a janela oculta, nenhum.
const V3 = '#version 300 es\nprecision highp float;\n';
// Grupos: 0 traço, 1 pele, 2 olho, 3 boca, 4 órbita, 5 fuga (pontos que se soltam da borda).
const PONTO_V = V3 + `
layout(location=0) in vec3 aPos; layout(location=1) in vec3 aVai; layout(location=2) in vec4 aD;
uniform vec2 uCentro, uEsc, uMira; uniform vec4 uGesto; uniform mat3 uGira; uniform float uT, uFase, uPx, uNivel, uPulso, uBrilho, uOlho, uAmbar, uFora, uNiveis[16]; uniform vec3 uFrio, uLuz, uQuente;
out vec3 vCor;
void main(){
  float s = aD.z, g = aD.w, h = fract(s*91.7), k = fract(s*413.3), b = aD.x, vida = 1.; vec3 p = aPos;
  // Quanto da voz já chegou aqui: ela nasce na boca e corre para a testa e o anel.
  float longe = min(length(p.xy - vec2(0., -.50))/1.75, .999)*14.99; int i = int(longe); float voz = mix(uNiveis[i], uNiveis[i + 1], fract(longe));
  if(g > 3.5 && g < 4.5){                                                                        // órbita
    float a = aVai.x + uFase*aVai.y, r = aVai.z*(1. + .03*uPulso) + voz*(.012 + .07*h*h*h); p = vec3(cos(a)*r, sin(a)*r, .10*sin(a*2. + s*6.));
    b *= mix(1., uFora, smoothstep(1.04, 1.10, aVai.z)); b *= .55 + .45*sin(a*3. + s*2. + uT*.2); p.xy /= .80;
  } else {
    vec3 n = normalize(vec3(p.xy*vec2(1.2, .8), .35 + p.z));
    if(g < .5){ float anda = fract(k + uFase*(.05 + .09*h)); p += aVai*(anda - .5); vida = smoothstep(0., .22, anda)*smoothstep(1., .78, anda); }   // corre pelo traço
    if(g > 1.5 && g < 2.5){ p.y += aVai.y*uGesto.x; p.xy += uMira*.35; b *= uOlho*(1. - .5*uGesto.x); }                                            // piscar achata o olho
    if(g > 4.5){ float anda = fract(k + uT*(.03 + .06*h)); p += aVai*anda*(1. + 1.5*uNivel) + .05*anda*vec3(sin(uT*.6 + s*40.), cos(uT*.5 + s*55.), 0.); vida = smoothstep(0., .1, anda)*pow(1. - anda, 1.6); }
    // Fala: o queixo desce, as lâminas da boca ondulam e o rosto inteiro vibra, uns poucos pontos bem mais que os outros.
    p.y -= uGesto.y*.34*smoothstep(-.47, -.58, aPos.y);
    if(g > 2.5 && g < 3.5) p.y += (aPos.y + .47)*(voz*(1.1 + .9*sin(aPos.x*41. - uT*11.)) - .25);
    float salto = h*h*h*h; p += n*(voz*(.010 + .17*salto) + uPulso*(.03 + .55*salto));
    p.xy += voz*(.006 + .022*salto)*vec2(sin(uT*17. + s*300.), cos(uT*15. + s*500.));
    // Parada, ela flutua: nenhum ponto fica quieto.
    p += (.0035 + .010*salto)*vec3(sin(uT*.9 + s*60.), cos(uT*.7 + s*83.), sin(uT*.5 + s*31.));
    float onda = exp(-pow((aPos.y - 1.6 + mod(uT*.30, 5.))*4., 2.)); b *= 1. + .8*onda;
    p = uGira*p;
  }
  float f = 7.5/(7.5 - p.z); vec2 lugar = p.xy*f*.80 + vec2(0., .035);
  gl_Position = vec4(uCentro + lugar*uEsc, 0., 1.);
  float tam = aD.y*uPx*(1. + .35*voz), cabe = max(tam, 1.6); gl_PointSize = cabe;                 // menor que um ponto da tela, ele perde luz em vez de sumir
  b *= vida*(tam*tam)/(cabe*cabe)*(.62 + .38*sin(uT*(1. + 2.*h) + s*200.))*(1. + 1.5*voz + .9*uPulso)*uBrilho;
  vCor = mix(mix(uFrio, uLuz, clamp(b*.55, 0., .85)), uQuente, step(.955, k)*clamp(uAmbar, 0., 1.)*.85)*b;
}`;
const PONTO_F = V3 + `in vec3 vCor; out vec4 cor; void main(){ vec2 q = gl_PointCoord*2. - 1.; cor = vec4(vCor*exp(-dot(q, q)*2.6)*step(dot(q, q), 1.), 0.); }`;
const TUDO_V = V3 + `layout(location=0) in vec2 aC; out vec2 v; void main(){ v = aC*.5 + .5; gl_Position = vec4(aC, 0., 1.); }`;
const BORRA_F = V3 + `in vec2 v; uniform sampler2D uTex; uniform vec2 uPasso; out vec4 cor;
void main(){ vec4 s = texture(uTex, v)*.227; vec2 a = uPasso*1.385, b = uPasso*3.231;
  s += (texture(uTex, v + a) + texture(uTex, v - a))*.316 + (texture(uTex, v + b) + texture(uTex, v - b))*.0703; cor = s; }`;
const FIM_F = V3 + `in vec2 v; uniform sampler2D uTex, uPerto, uLonge; uniform float uT; out vec4 cor;
void main(){
  vec4 s = texture(uTex, v);
  vec3 c = s.rgb + texture(uPerto, v).rgb*.34 + texture(uLonge, v).rgb*.16;
  c = 1. - exp(-c*1.5);
  c += (fract(sin(dot(gl_FragCoord.xy + fract(uT), vec2(127.1, 311.7)))*43758.5453) - .5)/255.;
  cor = vec4(c, clamp(max(s.a, max(c.r, max(c.g, c.b))), 0., 1.));
}`;

// Cada estado é uma postura. Tudo é interpolado, nada salta.
const FRIO = [.05,.50,.86], LUZ = [.62,.95,1.], AMBAR = [1.,.50,.12];
const P = o => ({ frio: FRIO, luz: LUZ, quente: AMBAR, giro: 1, brilho: 1, olho: 1, ambar: .4, testa: 0, vira: 0, sobe: 0, tomba: 0, mira: 0, fps: 60, ...o });
const POSTURAS = {
  standby:    P({ giro: .5, brilho: 1.45, olho: 1.05, ambar: .15, fps: 24 }),
  activating: P({ giro: 3, brilho: 1.4, olho: 1.5, ambar: .8, testa: .45 }),
  listening:  P({ giro: 1.2, brilho: 1.3, olho: 1.35, testa: .28, tomba: .045, sobe: -.03 }),
  thinking:   P({ frio: [.10,.42,.95], giro: 4, brilho: 1.2, olho: 1.2, ambar: 1, vira: .10, sobe: .05, mira: 1 }),
  executing:  P({ giro: 3.5, brilho: 1.25, olho: 1.2, ambar: 1.3, vira: -.05 }),
  confirming: P({ giro: .8, brilho: 1.05, olho: 1.15, ambar: 1.4, testa: .35, tomba: -.03 }),
  speaking:   P({ giro: 1.6, brilho: 1.2, olho: 1.0 }),
  error:      P({ frio: [.80,.12,.16], luz: [1.,.80,.76], giro: .6, brilho: .85, olho: .9, testa: .3 }),
};
const NUMEROS = ['giro','brilho','olho','ambar','testa','vira','sobe','tomba','mira'];

export class Rosto {
  constructor(tela) {
    this.tela = tela;
    this.gl = tela.getContext('webgl2', { alpha: true, premultipliedAlpha: true, antialias: false, powerPreference: 'low-power' });
    this.alvo = POSTURAS.standby; this.agora = structuredClone(POSTURAS.standby);
    this.nivel = 0; this.nivelAlvo = 0; this.pulso = 0; this.fase = 0; this.t = 0; this.boca = 0;
    this.niveis = new Float32Array(16); this.relogio = 0;
    this.pisca = { v: 0, em: 2.5, t: -1 }; this.olhar = { x: 0, y: 0, ax: 0, ay: 0, em: 1 };
    this.lugar = { x: .5, y: .5, raio: .4, fora: 1 }; this.lugarAlvo = { ...this.lugar };
    this.calmo = matchMedia('(prefers-reduced-motion: reduce)').matches;
    this.quadros = 0;
    if (!this.gl) { tela.classList.add('sem-webgl'); return; }
    this.monta();
    tela.addEventListener('webglcontextlost', e => { e.preventDefault(); this.perdido = true; });
    tela.addEventListener('webglcontextrestored', () => { this.perdido = false; this.alvos = null; this.monta(); });
    new ResizeObserver(() => this.redimensiona()).observe(tela);
    this.redimensiona();
    this.ultimo = performance.now();
    requestAnimationFrame(t => this.ciclo(t));
  }

  monta() {
    const gl = this.gl;
    const programa = (v, f) => {
      const pg = gl.createProgram();
      for (const [tipo, fonte] of [[gl.VERTEX_SHADER, v], [gl.FRAGMENT_SHADER, f]]) {
        const s = gl.createShader(tipo); gl.shaderSource(s, fonte); gl.compileShader(s);
        if (!gl.getShaderParameter(s, gl.COMPILE_STATUS)) throw new Error(gl.getShaderInfoLog(s));
        gl.attachShader(pg, s);
      }
      gl.linkProgram(pg); if (!gl.getProgramParameter(pg, gl.LINK_STATUS)) throw new Error(gl.getProgramInfoLog(pg));
      const u = {}; for (let i = 0; i < gl.getProgramParameter(pg, gl.ACTIVE_UNIFORMS); i++) { const n = gl.getActiveUniform(pg, i).name.replace('[0]', ''); u[n] = gl.getUniformLocation(pg, n); }
      return { pg, u };
    };
    this.p = { ponto: programa(PONTO_V, PONTO_F), borra: programa(TUDO_V, BORRA_F), fim: programa(TUDO_V, FIM_F) };
    const vao = (dados, tamanhos) => {
      const a = gl.createVertexArray(); gl.bindVertexArray(a); gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer()); gl.bufferData(gl.ARRAY_BUFFER, dados, gl.STATIC_DRAW);
      const passo = tamanhos.reduce((s, x) => s + x, 0)*4; let o = 0;
      tamanhos.forEach((n, i) => { gl.enableVertexAttribArray(i); gl.vertexAttribPointer(i, n, gl.FLOAT, false, passo, o); o += n*4; });
      gl.bindVertexArray(null); return a;
    };
    const dados = particulas(); this.total = dados.length/10;
    this.g = { pontos: vao(dados, [3, 3, 4]), placa: vao(new Float32Array([-1,-1, 1,-1, -1,1, 1,1]), [2]) };
    this.meioFloat = !!gl.getExtension('EXT_color_buffer_float') || !!gl.getExtension('EXT_color_buffer_half_float');
  }

  estado(nome) {
    const nova = POSTURAS[nome]; if (!nova || nova === this.alvo) return;
    if (nome === 'activating') { this.pulso = 1; this.olhar.ax = this.olhar.ay = 0; this.olhar.em = 3; }
    this.alvo = nova;
  }
  som(v) { this.nivelAlvo = Math.min(1, Math.max(0, v)); }
  bate(f = .6) { this.pulso = Math.max(this.pulso, f*.6); }
  // Posição em fração da tela; raio do anel em fração do menor lado; fora: força das marcas além do anel.
  posiciona(x, y, raio, fora = 1) { this.lugarAlvo = { x, y, raio, fora }; }

  redimensiona() {
    const px = Math.min(devicePixelRatio || 1, 1.5), w = Math.max(2, Math.round(this.tela.clientWidth*px)), h = Math.max(2, Math.round(this.tela.clientHeight*px));
    if (this.tela.width !== w || this.tela.height !== h) { this.tela.width = w; this.tela.height = h; }
  }
  // Telas intermediárias: a cena com suavização, e duas cópias pequenas para o brilho.
  prepara(w, h) {
    const gl = this.gl, A = this.alvos; if (A?.w === w && A?.h === h) return A;
    if (A) { for (const x of A.lixo.t) gl.deleteTexture(x); for (const x of A.lixo.f) gl.deleteFramebuffer(x); for (const x of A.lixo.r) gl.deleteRenderbuffer(x); }
    const lixo = { t: [], f: [], r: [] }, [interno, tipo] = this.meioFloat ? [gl.RGBA16F, gl.HALF_FLOAT] : [gl.RGBA8, gl.UNSIGNED_BYTE];
    const tex = (w, h) => {
      const t = gl.createTexture(), f = gl.createFramebuffer(); lixo.t.push(t); lixo.f.push(f);
      gl.bindTexture(gl.TEXTURE_2D, t); gl.texImage2D(gl.TEXTURE_2D, 0, interno, w, h, 0, gl.RGBA, tipo, null);
      for (const [k, v] of [[gl.TEXTURE_MIN_FILTER, gl.LINEAR], [gl.TEXTURE_MAG_FILTER, gl.LINEAR], [gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE], [gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE]]) gl.texParameteri(gl.TEXTURE_2D, k, v);
      gl.bindFramebuffer(gl.FRAMEBUFFER, f); gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, t, 0);
      return { t, f, w, h };
    };
    const n = Math.min(4, gl.getParameter(gl.MAX_SAMPLES)), cena = gl.createFramebuffer(); lixo.f.push(cena); gl.bindFramebuffer(gl.FRAMEBUFFER, cena);
    { const [fmt, onde] = [interno, gl.COLOR_ATTACHMENT0];
      const r = gl.createRenderbuffer(); lixo.r.push(r); gl.bindRenderbuffer(gl.RENDERBUFFER, r);
      gl.renderbufferStorageMultisample(gl.RENDERBUFFER, n, fmt, w, h); gl.framebufferRenderbuffer(gl.FRAMEBUFFER, onde, gl.RENDERBUFFER, r);
    }
    const q = d => [Math.max(1, w/d | 0), Math.max(1, h/d | 0)];
    return this.alvos = { w, h, lixo, cena, limpa: tex(w, h), a: [tex(...q(3)), tex(...q(3))], b: [tex(...q(10)), tex(...q(10))] };
  }

  ciclo(t) {
    requestAnimationFrame(x => this.ciclo(x));   // o navegador suspende isto com a janela oculta
    if (this.perdido) return;
    const passou = t - this.ultimo, fps = this.calmo ? 12 : this.alvo.fps;
    if (passou < 1000/fps - 2) return;
    this.ultimo = t; this.anima(Math.min(.1, passou/1000)); this.redimensiona(); this.desenha(); this.quadros++;
  }

  anima(dt) {
    const A = this.agora, B = this.alvo, k = 1 - Math.exp(-dt*4), leve = this.calmo ? .3 : 1, vai = (de, para, v) => de + (para - de)*(1 - Math.exp(-dt*v));
    for (const n of NUMEROS) A[n] += (B[n] - A[n])*k;
    for (const c of ['frio','luz','quente']) A[c] = A[c].map((v, i) => v + (B[c][i] - v)*k);
    for (const n of ['x','y','raio','fora']) this.lugar[n] = vai(this.lugar[n], this.lugarAlvo[n], 3.4);
    this.nivel = vai(this.nivel, this.nivelAlvo, this.nivelAlvo > this.nivel ? 26 : 9); this.nivelAlvo *= Math.exp(-dt*5);
    this.pulso *= Math.exp(-dt*2.4); this.t += dt*leve; this.fase += dt*A.giro*leve;
    this.boca = vai(this.boca, B === POSTURAS.speaking ? Math.min(.24, this.nivel*.30) : 0, 16);
    // A voz nasce no meio e corre para as pontas.
    for (this.relogio += dt; this.relogio > .022; this.relogio -= .022) { this.niveis.copyWithin(1, 0); this.niveis[0] = this.nivel; }
    const p = this.pisca;
    if (p.t < 0 && (p.em -= dt) < 0) p.t = 0;
    if (p.t >= 0) { p.t += dt/(B === POSTURAS.standby ? .30 : .19); p.v = Math.sin(Math.min(1, p.t)*Math.PI)**.7; if (p.t >= 1) { p.t = -1; p.v = 0; p.em = Math.random() < .15 ? .2 : 2.4 + Math.random()*4.5; } }
    const o = this.olhar;
    if ((o.em -= dt) < 0) { const solto = B === POSTURAS.listening ? .3 : 1; o.ax = (Math.random() - .5)*.050*solto; o.ay = (Math.random() - .5)*.014*solto; o.em = .8 + Math.random()*3; }
    o.x = vai(o.x, o.ax + .020*A.mira, 22); o.y = vai(o.y, o.ay + .020*A.mira, 22);
  }

  desenha() {
    const { gl, p, g, agora: A, lugar: L, t } = this, w = this.tela.width, h = this.tela.height, S = this.prepara(w, h);
    const m = Math.min(w, h), R = L.raio*m, centro = [L.x*2 - 1, 1 - L.y*2], esc = [2*R/w, 2*R/h], px = Math.max(.8, R/430);
    // Balanço leve da cabeça; na fala, acompanha a voz.
    const j = this.calmo ? .3 : 1, gy = A.vira + j*(.055*Math.sin(t*.29) + .022*Math.sin(t*.83) + .02*this.boca*Math.sin(t*3.1)) + this.olhar.x*1.1;
    const gx = -A.sobe + j*(.022*Math.sin(t*.37 + 1) + .07*this.boca) - this.olhar.y*.8, gz = A.tomba + j*.012*Math.sin(t*.23 + 2);
    const gira = giro(gx, gy, gz), gesto = [this.pisca.v, this.boca, A.sorri, A.testa], brilho = (A.brilho*(1 + .7*this.pulso) + .12*this.nivel)*Math.min(1, Math.max(.5, (R/400)**.5));   // pequeno, as linhas se juntam
    const usa = (x, extra = {}) => {
      gl.useProgram(x.pg);
      for (const [n, v] of Object.entries({ uCentro: centro, uEsc: esc, uT: t, uPx: px, uGesto: gesto, uBrilho: brilho, uFrio: A.frio, uLuz: A.luz, uQuente: A.quente, uPulso: this.pulso, ...extra })) {
        const l = x.u[n]; if (l === undefined) continue;
        if (typeof v === 'number') gl.uniform1f(l, v); else if (v.length === 2) gl.uniform2fv(l, v); else if (v.length === 3) gl.uniform3fv(l, v); else if (v.length === 4) gl.uniform4fv(l, v); else gl.uniform1fv(l, v);
      }
      if (x.u.uGira) gl.uniformMatrix3fv(x.u.uGira, false, gira);
      if (x.u.uTex) { gl.uniform1i(x.u.uTex, 0); if (x.u.uPerto) { gl.uniform1i(x.u.uPerto, 1); gl.uniform1i(x.u.uLonge, 2); } }
      return x.u;
    };
    const placa = () => { gl.bindVertexArray(g.placa); gl.drawArrays(gl.TRIANGLE_STRIP, 0, 4); };
    gl.bindFramebuffer(gl.FRAMEBUFFER, S.cena); gl.viewport(0, 0, w, h); gl.clearColor(0, 0, 0, 0); gl.clear(gl.COLOR_BUFFER_BIT);
    gl.enable(gl.BLEND); gl.blendFunc(gl.ONE, gl.ONE);
    // Pequena, com todos os pontos ela viraria uma mancha: desenha só parte deles, e eles estão embaralhados.
    usa(p.ponto, { uFase: this.fase, uNivel: this.nivel, uOlho: A.olho*(1 + .5*this.pulso), uAmbar: A.ambar, uFora: L.fora, uMira: [this.olhar.x, this.olhar.y], uNiveis: this.niveis });
    gl.bindVertexArray(g.pontos); gl.drawArrays(gl.POINTS, 0, Math.round(this.total*Math.min(1, Math.max(.20, (R/400)**1.25))));

    // Brilho: duas cópias borradas somadas por cima.
    gl.disable(gl.BLEND); gl.bindFramebuffer(gl.READ_FRAMEBUFFER, S.cena); gl.bindFramebuffer(gl.DRAW_FRAMEBUFFER, S.limpa.f); gl.blitFramebuffer(0, 0, w, h, 0, 0, w, h, gl.COLOR_BUFFER_BIT, gl.NEAREST);
    const borra = (de, para, dx, dy) => { gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, de.t); gl.bindFramebuffer(gl.FRAMEBUFFER, para.f); gl.viewport(0, 0, para.w, para.h); usa(p.borra, { uPasso: [dx/para.w, dy/para.h] }); placa(); };
    borra(S.limpa, S.a[0], .6, 0); borra(S.a[0], S.a[1], 0, 1); borra(S.a[1], S.a[0], 1, 0);
    borra(S.a[0], S.b[0], .6, 0); borra(S.b[0], S.b[1], 0, 1.1); borra(S.b[1], S.b[0], 1.6, 0); borra(S.b[0], S.b[1], 0, 1.8);
    gl.bindFramebuffer(gl.FRAMEBUFFER, null); gl.viewport(0, 0, w, h);
    [S.limpa, S.a[0], S.b[1]].forEach((x, i) => { gl.activeTexture(gl.TEXTURE0 + i); gl.bindTexture(gl.TEXTURE_2D, x.t); });
    usa(p.fim); placa();
  }
}

function giro(x, y, z) {
  const [a, b, c, d, e, f] = [Math.cos(x), Math.sin(x), Math.cos(y), Math.sin(y), Math.cos(z), Math.sin(z)];
  return [c*e + d*b*f, a*f, -d*e + c*b*f,  -c*f + d*b*e, a*e, d*f + c*b*e,  d*a, -b, c*a];   // por colunas
}

// ---- A forma ----
// Meio rosto, espelhado. Cada traço: pontos do caminho, quantas partículas, brilho e quanto elas se espalham.
const TRACOS = [
  [[[.045,.150],[.17,.205],[.36,.330],[.545,.400]], 1700, 1.25, .006], [[[.0,.255],[.05,.262],[.19,.330],[.37,.450],[.515,.500]], 800, .70, .006],   // sobrancelha em V, em duas placas
  [[[.045,.150],[.060,.02],[.030,-.16]], 420, .80, .005], [[[.105,.02],[.130,-.11],[.085,-.235]], 460, .62, .005],                          // ponte entre os olhos: afunila, sem nariz
  [[[.105,.02],[.27,.045],[.43,.135],[.565,.170]], 800, .90, .006],                                                                                   // debaixo do olho
  [[[.43,.135],[.415,-.06],[.300,-.250],[.215,-.345]], 760, .80, .006], [[[.565,.170],[.545,-.10],[.440,-.330],[.355,-.420]], 820, .85, .006],         // maçãs: duas lâminas para a boca
  [[[.0,-.385],[.215,-.385],[.355,-.420],[.470,-.340]], 900, 1.05, .005], [[[.0,-.560],[.185,-.560],[.310,-.510],[.355,-.420]], 800, 1.05, .005],      // boca: fenda reta que sobe para a dobradiça
  ...[.030,.085,.140,.195,.250].map((x, k) => [[[x,-.395 - (k > 3 ? .012 : 0)],[x*.97,-.550 + (k > 3 ? .030 : 0)]], 210, .95, .003, 3]),             // grade da boca
  [[[.185,-.560],[.200,-.700],[.150,-.840],[.165,-.985]], 560, .75, .006], [[[.0,-.700],[.090,-.700],[.150,-.840]], 300, .60, .005],                  // queixo em placas
  [[[.310,-.510],[.330,-.660],[.270,-.850]], 420, .65, .006],
  [[[.050,.262],[.085,.52],[.075,.80],[.050,1.0]], 640, .65, .005], [[[.190,.330],[.270,.58],[.245,.80],[.165,.965]], 560, .52, .006],               // placas da testa
  [[[.370,.450],[.440,.62],[.400,.78]], 300, .45, .006],
  [[[.545,.400],[.612,.300],[.590,.03],[.545,-.10]], 620, .80, .006], [[[.515,.500],[.640,.440],[.665,.20],[.625,-.13],[.520,-.30]], 760, .62, .007],  // têmporas, viradas para trás
];
const OLHO = [[.115,.088],[.30,.175],[.475,.268],[.430,.190],[.270,.092]];
const LARGO = [[1.03,0],[1.02,.13],[.97,.27],[.86,.40],[.70,.495],[.50,.545],[.30,.570],[.05,.560],[-.15,.530],[-.34,.480],[-.52,.420],[-.70,.355],[-.86,.270],[-.985,.165],[-1.0,.10],[-1.0001,0]];
function largura(y) { for (let i = 1; i < LARGO.length; i++) { const [a, l] = LARGO[i - 1], [b, m] = LARGO[i]; if (y >= b) return l + (m - l)*Math.min(1, Math.max(0, (a - y)/(a - b))); } return 0; }
const morro = (d, w) => Math.exp(-d*d/(w*w));
// Fundura de cada ponto: olhos e boca para dentro, sobrancelha, nariz e maçãs para fora.
function fundura(x, y) {
  x = Math.abs(x); const e = Math.min(1, x/Math.max(.02, largura(Math.max(y, -.97))));
  return .56*Math.sqrt(1 - e*e*.94) - .13*y*y + .07*morro(y - (.17 + .45*x), .09) + .07*morro(x, .10)*morro(y + .05, .20) - .10*morro(x - .29, .15)*morro(y - .18, .07) + .05*morro(x - .36, .12)*morro(y + .02, .12) - .05*morro(y + .47, .07)*morro(x, .28);
}
const dentro = (x, y, f) => { let d = false; for (let i = 0, j = f.length - 1; i < f.length; j = i++) if ((f[i][1] > y) !== (f[j][1] > y) && x < (f[j][0] - f[i][0])*(y - f[i][1])/(f[j][1] - f[i][1]) + f[i][0]) d = !d; return d; };

function particulas() {
  const r = Math.random, sino = () => (r() + r() + r() - 1.5)/1.5, v = [];
  const poe = (x, y, z, vai, brilho, tam, grupo) => v.push([x, y, z, ...vai, brilho, tam, r(), grupo]);
  const tamanho = () => 1.5 + 1.5*r()**4;
  const lado = () => r() < .5 ? -1 : 1;
  // Um ponto qualquer do caminho e a direção dele ali, com as quinas levemente arredondadas.
  const caminho = (c, u) => {
    const t = [0]; for (let i = 1; i < c.length; i++) t.push(t[i - 1] + Math.hypot(c[i][0] - c[i - 1][0], c[i][1] - c[i - 1][1]));
    const em = d => { d = Math.min(t.at(-1), Math.max(0, d)); let i = 1; while (i < t.length - 1 && d > t[i]) i++; const k = (d - t[i - 1])/(t[i] - t[i - 1]); return [0, 1].map(n => c[i - 1][n] + (c[i][n] - c[i - 1][n])*k); };
    const d = u*t.at(-1), a = em(d - .03), b = em(d + .03), m = em(d); return [(a[0] + b[0] + 2*m[0])/4, (a[1] + b[1] + 2*m[1])/4, b[0] - a[0], b[1] - a[1]];
  };
  const traco = (c, n, brilho, solto, grupo = 0) => {
    for (let i = 0; i < n*2; i++) {
      const u = r(), [x, y, dx, dy] = caminho(c, u), s = lado(), longe = r() < .16 ? 5 : 1, px = x + sino()*solto*longe, py = y + sino()*solto*longe;
      poe(s*px, py, fundura(px, py) + .015, grupo ? [0, 0, 0] : [s*dx*1.5, dy*1.5, 0], brilho*(.35 + .65*r())*(longe > 1 ? .45 : 1), tamanho(), grupo);
    }
  };
  for (const [c, n, b, solto, g] of TRACOS) traco(c, n, b, solto, g);
  traco(LARGO.map(([y, l]) => [l, y]), 2100, .62, .010);
  // Olhos: os mais densos. O segundo número diz quanto falta para a linha do meio, para piscar.
  for (let n = 0; n < 2600;) {
    const x = .11 + .37*r(), y = .085 + .19*r(); if (!dentro(x, y, OLHO)) continue; n++;
    const meio = .088 + .47*Math.max(0, x - .115), borda = 1 - Math.min(1, Math.abs(y - meio)/.035); poe(lado()*x, y, fundura(x, y) + .02, [0, (meio - y)*.9, 0], .75 + 1.1*borda*r(), tamanho(), 2);
  }
  traco([...OLHO, OLHO[0]], 420, 1.2, .003, 2);
  // Pele: poucos pontos, mais juntos perto da borda e nos relevos. O resto é vazio.
  for (let n = 0; n < 12000;) {
    const y = -1.03 + 2.05*r(), l = largura(y), x = l*r(), e = x/Math.max(.01, l); if (l < .02 || dentro(x, y, OLHO) || Math.abs(y + .47) < .085 && x < .29) continue;
    const luz = .07 + .50*e**4 + .38*morro(y - (.24 + .42*x), .06) + .32*morro(y - (.02 - .85*(x - .28)), .10)*(x > .14) + .22*morro(x, .06)*(y > -.2) + .20*morro(y + .78, .10)*(x < .17); if (r() > luz) continue; n++;
    poe(lado()*x, y, fundura(x, y), [0, 0, 0], .26 + .42*r(), tamanho()*.9, 1);
  }
  // Fuga: energia que se desprende da borda e some no vazio.
  for (let i = 0; i < 2600; i++) { const y = -.98 + 1.98*r(), s = lado(), x = largura(y)*(.86 + .16*r()), d = .10 + .42*r()**2; poe(s*x, y, fundura(x, y)*.6, [s*d*(.5 + x), d*(.25*y + .25), -.25*d], .55*r() + .15, tamanho()*.9, 5); }
  // Órbitas: no lugar dos anéis, fios de poeira. Ângulo, velocidade e raio.
  for (const [raio, n, solto, vel, brilho] of [[1, 1900, .006, .020, .62], [.965, 420, .012, -.014, .34], [1.09, 420, .035, .010, .30], [1.28, 520, .16, -.006, .26]])
    for (let i = 0; i < n; i++) poe(0, .5, 0, [r()*6.2832, vel*(.6 + .8*r()), raio + sino()*solto], brilho*(.3 + .9*r()), tamanho(), 4);
  for (let i = v.length - 1; i > 0; i--) { const j = r()*(i + 1) | 0; [v[i], v[j]] = [v[j], v[i]]; }
  return new Float32Array(v.flat());
}
