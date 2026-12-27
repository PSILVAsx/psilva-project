// O rosto da AURA: energia que se junta e sugere uma máscara, quase invisível e sem traço humano (WebGL 2).
//
// Um arco de luz no lugar do olhar, um fio que ondula com a voz e um ponto na testa.
// A onda é o nível de áudio de verdade (microfone ou fala).
// Não há modelo 3D em arquivo: a forma é um relevo suave, resolvido na placa de vídeo.
//
// Custo: em espera desenha poucos quadros por segundo; com a janela oculta, nenhum.
const V3 = '#version 300 es\nprecision highp float;\n';
// A máscara. Não há contorno desenhado: correntes de luz seguem um relevo invisível, e é o caminho delas que sugere a forma.
const CASCO_F = V3 + `
in vec2 v; uniform mat3 uGira; uniform vec4 uGesto; uniform vec2 uMira; uniform float uT, uFase, uNivel, uPulso, uFino, uBrilho, uOlho, uAmbar, uNiveis[16];
uniform vec3 uFrio, uLuz, uQuente; out vec4 cor;
float acaso(vec2 p){ p = fract(p*vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x*p.y); }
float bruma(vec2 p){ vec2 i = floor(p), f = fract(p); f = f*f*f*(f*(f*6. - 15.) + 10.);
  return mix(mix(acaso(i), acaso(i + vec2(1., 0.)), f.x), mix(acaso(i + vec2(0., 1.)), acaso(i + 1.), f.x), f.y); }
float nuvem(vec2 p){ return bruma(p)*.62 + bruma(p*2.07 + 7.3)*.38; }
// Meia largura da máscara em cada altura: testa redonda, maçãs largas, queixo que afina sem quina.
float largura(float y){ float t = clamp((y + 1.06)/2.10, 0., 1.); return 1.27*pow(t, .60)*pow(1. - t, .37); }
float forma(vec2 p){ return p.y > 1.03 || p.y < -1.05 ? 2. : abs(p.x)/max(largura(p.y), .001); }
float relevo(vec2 p){ float e = min(forma(p), 1.); return .62*sqrt(1. - e*e*.96) - .10*p.y*p.y; }
float seda(float d, float w){ return exp(-d*d/(w*w)); }
void main(){
  vec2 t0 = (v - vec2(0., .035))/.80; vec3 olho = transpose(uGira)*vec3(0., 0., 7.5), d = normalize(transpose(uGira)*vec3(t0, 0.) - olho);
  // Três passos bastam para achar o relevo: ele é suave.
  vec3 p = olho + d*((.35 - olho.z)/d.z); for(int i = 0; i < 3; i++) p = olho + d*((relevo(p.xy) - olho.z)/d.z);
  float x = abs(p.x), y = p.y, e = forma(p.xy), dentro = smoothstep(1.10, .93, e);
  // A névoa que move tudo. É a mesma nos dois lados, para a máscara continuar simétrica; só um sopro a desfaz.
  vec2 u = vec2(x, y); float t = uFase*.16, n1 = nuvem(u*2.1 + vec2(0., -t)), n2 = nuvem(u*3.4 + vec2(4.7 + n1*1.6, t*.7)), solto = nuvem(p.xy*1.5 + vec2(t*.5, 9.)) - .5;
  float vivo = smoothstep(.30, .78, nuvem(u*1.7 + vec2(n2*.8, -t*1.7)));                         // onde a corrente está acesa agora
  // Relevos do rosto, como declives e não como linhas: arco sobre o visor, maçãs, descida ao queixo.
  float arco = y - (.36 - .16*x*x), maca = y - (-.02 - .62*(x - .20)), queixo = e - .60;
  float desvio = .30*seda(arco, .16) + .24*seda(maca, .15)*smoothstep(.12, .34, x) - .26*seda(y + .46, .22)*seda(x, .30);
  float veio = e*6.5 + desvio*1.5 + (n1 - .5)*1.5 + solto*.7;
  // Correntes: névoa esticada ao longo do caminho, nunca uma linha inteira. Uma mais larga e uma fina por cima.
  float larga = smoothstep(.42, .95, bruma(vec2(veio*1.25, y*.85 - uFase*.10))), fina = smoothstep(.55, 1., bruma(vec2(veio*3.6 + 11., y*1.5 - uFase*.22)));
  float perto = smoothstep(.10, .85, e)*(1. - .35*smoothstep(.85, 1.05, e));                     // no meio quase nada: ali falam o visor e a voz
  vec3 c = uFrio*(larga*.14*(.35 + vivo) + fina*(.25 + larga)*.26*vivo)*perto*dentro;
  // A borda é uma aura larga que respira, mais densa de um lado e rala do outro.
  float pele = seda(e - .985 - .035*(n2 - .5), .075), sopro = exp(-max(e - .97, 0.)*7.)*smoothstep(.86, 1.0, e);
  c += uFrio*(pele*(.035 + .12*vivo) + sopro*.060*(.4 + n1))*smoothstep(-1.06, -.80, y)*smoothstep(1.04, .86, y);
  // Volume: luz fraca do alto, que dá corpo sem mostrar superfície.
  c += uFrio*(.018 + .040*seda(arco - .10, .24)*(1. - e*.5) + .040*seda(maca, .17)*smoothstep(.10, .40, x) + .020*n2)*dentro*dentro;
  // Faíscas que sobem pelas correntes.
  vec2 q = vec2(veio, y*5. - uFase*.55); float k = acaso(floor(q) + 3.1); vec2 qf = fract(q) - .5; c += uLuz*step(.93, k)*exp(-dot(qf*vec2(5., 7.), qf*vec2(5., 7.))*9.)*.22*perto*dentro*(.4 + uPulso + uNivel);
  float onda = exp(-pow((y - 1.5 + mod(uT*.30, 5.))*3.6, 2.)); c *= 1. + .9*onda + .8*uPulso + .20*uNivel;     // de tempos em tempos a energia passa por ela
  // Visor: um só arco de luz, que nasce do nada nas pontas. O foco se move: é para onde ela olha. Piscar o apaga por um instante.
  float foco = uMira.x*9., curva = y - (.175 + .10*x*x) - .010*(n1 - .5), some = smoothstep(.50, .04, x)*(1. - .85*uGesto.x), junto = exp(-pow((p.x - foco)*3.1, 2.));
  float corre = seda(p.x - .46*sin(uFase*.42), .12)*clamp(uAmbar - .5, 0., 1.)*.8;                // pensando, uma luz vai e volta
  c += (mix(uFrio, uLuz, .35 + .45*junto)*seda(curva, .0085 + uFino*.7 + .010*junto*clamp(uOlho, 0., 1.5))*(.30 + .75*junto + corre) + uFrio*seda(curva, .055)*(.16 + .20*junto) + uFrio*seda(curva, .17)*.055)*some*uOlho;
  // Voz: um fio que ondula. Em silêncio, só um brilho.
  float a = min(x/.29, 1.), cai = (1. - a*a)*(1. - a*a), av = a*12., nivel = mix(uNiveis[int(av)], uNiveis[int(av) + 1], fract(av)); float b = y + .485, alt = cai*nivel*.062;
  // Dois fios que se cruzam: lembra uma onda de som, e não uma boca.
  float w1 = b - alt*sin(p.x*38. - uT*8.), w2 = b + alt*sin(p.x*31. + uT*6.5), linhas = seda(w1, .0052 + uFino*.7) + seda(w2, .0052 + uFino*.7)*.55;
  c += (mix(uFrio, uLuz, .30 + .4*nivel)*linhas*(.10 + .62*nivel) + uFrio*seda(b, .045 + alt)*(.05 + .22*nivel))*cai;
  // Centro da testa: um ponto de luz difusa.
  vec2 h = vec2(p.x, y - .64); float pulsa = .72 + .28*sin(uT*1.3) + uPulso + uNivel*.5; c += (mix(uFrio, uLuz, .7)*exp(-dot(h, h)*1500.)*.55 + uFrio*exp(-length(h)*13.)*.20)*pulsa;
  cor = vec4(c*uBrilho, .22*dentro*dentro);                                                  // por trás dela o fundo ainda se adivinha
}`;

// Poeira de luz em volta.
const PO_V = V3 + `
layout(location=0) in vec3 aPos; layout(location=1) in vec3 aD; uniform vec2 uCentro, uEsc; uniform float uT, uPx, uSopro; out float vB; out float vS;
void main(){
  float s = aD.z*6.2832; vec3 p = aPos*(1. + .10*uSopro) + .05*vec3(sin(uT*.55 + s), cos(uT*.43 + s*1.7), 0.);
  vB = aD.x; vS = aD.z; gl_Position = vec4(uCentro + (p.xy*7.5/(7.5 - p.z)*.77 + vec2(0., .055))*uEsc, 0., 1.); gl_PointSize = uPx*aD.y;
}`;
const PO_F = V3 + `
in float vB; in float vS; uniform float uT, uBrilho; uniform vec3 uFrio, uLuz; out vec4 cor;
void main(){ float b = vB*uBrilho*smoothstep(.5, .1, length(gl_PointCoord - .5))*(.7 + .3*sin(uT*1.7 + vS*50.)); cor = vec4(mix(uFrio, uLuz, clamp(b, 0., 1.))*b, 0.); }`;

// Anéis e marcas em volta.
const ANEL_F = V3 + `
in vec2 v; uniform float uT, uFase, uNivel, uPulso, uFino, uBrilho, uAmbar, uFora; uniform vec3 uFrio, uLuz, uQuente; out vec4 cor;
const float G = .0174532925;
float traco(float d, float w){ return smoothstep(w + uFino, w, abs(d)); }
float arco(float r, float a, float R, float ini, float fim, float w, float giro){
  float t = mod(a - (ini + giro*uFase)*G, 6.2831853); return traco(r - R, w)*step(t, fim*G); }
float pica(float a, float n, float cheio, float giro){ return smoothstep(cheio, cheio - .12, abs(fract((a/G - giro*uFase)/360.*n) - .5)*2.); }
float seg(vec2 p, vec2 a, vec2 b){ vec2 q = p - a, d = b - a; return traco(length(q - d*clamp(dot(q, d)/dot(d, d), 0., 1.)), .0004); }
float mais(vec2 p, vec2 o){ p = abs(p - o); return traco(min(p.x, p.y), .0005)*step(max(p.x, p.y), .013); }
void main(){
  float r = length(v), a = atan(v.y, v.x), sobe = 1. + .012*uNivel + .03*uPulso; vec3 c = vec3(0.);
  float rr = r/sobe, forte = arco(rr, a, 1., -57., 294., .0021, 0.);
  c += mix(uFrio, uLuz, .60)*forte*(.85 + .8*uNivel + uPulso);
  float f = 0.;
  f += arco(rr, a, .974, 95., 14., .019, 0.)*.30;
  f += arco(rr, a, .958, 62., 46., .0009, 1.)*.55 + arco(rr, a, .958, 158., 74., .0009, -1.5)*.5;
  f += arco(r, a, .905, -52., 206., .0006, -2.)*.36;
  f += traco(r - .835, .0006)*.30;
  f += traco(r - .775, .0008)*pica(a, 84., .62, 2.5)*.26;
  f += traco(r - .700, .0012)*pica(a, 170., .40, -2.)*.16;
  f += arco(rr, a, 1.066, 3., 36., .0009, 1.2)*.55;
  f += traco(r - 1.23, .0004)*.13 + arco(r, a, 1.52, 100., 170., .0004, .5)*.09;
  f += arco(r, a, .803, 12., 24., .009, 0.)*pica(a, 200., .42, 0.)*.42;
  f += arco(r, a, .885, 196., 52., .0016, 3.)*pica(a, 210., .40, 3.)*.5;
  f += traco(v.y, .0006)*step(.79, abs(v.x))*step(abs(v.x), 1.285)*(abs(v.x) > 1.03 ? pica(v.x*G*360., 40., .5, 0.) : 1.)*.45;
  f += traco(v.x, .0004)*step(.86, abs(v.y))*step(abs(v.y), 1.)*.20;
  f += (mais(v, vec2(-1.285, 0.)) + mais(v, vec2(1.285, 0.)) + mais(v, vec2(-1.09, .098)) + mais(v, vec2(1.07, -.066)))*.8;
  f += (seg(v, vec2(-1.17, .375), vec2(-.56, .135)) + seg(v, vec2(.55, .165), vec2(.89, .352)))*.42;
  f += (seg(v, vec2(.73, -.392), vec2(1.13, -.535)) + seg(v, vec2(-.73, -.392), vec2(-1.26, -.49)))*.26;
  f *= mix(1., uFora, smoothstep(1.02, 1.05, r));                                  // com painéis, as marcas de fora somem
  c += uFrio*f;
  // Pontos quentes: três correm pelo anel, os outros marcam as ligações.
  for(int i = 0; i < 9; i++){
    float k = float(i), g = 0.; vec2 o;
    if(i < 3){ float t = (i == 0 ? 159. : i == 1 ? 210.5 : -31.) + 5.*sin(uT*.13 + k*2.) + uFase*(i == 1 ? -1.2 : 1.6)*uAmbar;
      t = -57. + 294.*abs(mod((t + 57.)/294., 2.) - 1.); t = 180. - t; o = sobe*vec2(cos(t*G), sin(t*G)); g = 1.; }
    else o = i == 3 ? vec2(-.73, -.392) : i == 4 ? vec2(.73, -.392) : i == 5 ? vec2(-.80, -.455) : i == 6 ? vec2(-.885, -.25) : i == 7 ? vec2(.945, .04) : vec2(.785, .205);
    float d = length(v - o), p = .75 + .25*sin(uT*(1.1 + .2*k) + k*2.4);
    c += mix(uQuente, vec3(1.), .55)*smoothstep(mix(.0055, .0085, g) + uFino, .001, d)*p*1.5;
    c += uQuente*(exp(-d*d*mix(3400., 1500., g))*mix(.45, .75, g) + .0005*g/(d*d + .0025))*p*(.6 + .6*uAmbar);
  }
  cor = vec4(c*uBrilho*smoothstep(1.75, 1.3, r), 0.);
}`;
const TUDO_V = V3 + `layout(location=0) in vec2 aC; out vec2 v; void main(){ v = aC*.5 + .5; gl_Position = vec4(aC, 0., 1.); }`;
const RAIO_V = V3 + `layout(location=0) in vec2 aC; uniform vec2 uCentro, uEsc; out vec2 v; void main(){ v = aC*1.75; gl_Position = vec4(uCentro + v*uEsc, 0., 1.); }`;
const BORRA_F = V3 + `in vec2 v; uniform sampler2D uTex; uniform vec2 uPasso; out vec4 cor;
void main(){ vec4 s = texture(uTex, v)*.227; vec2 a = uPasso*1.385, b = uPasso*3.231;
  s += (texture(uTex, v + a) + texture(uTex, v - a))*.316 + (texture(uTex, v + b) + texture(uTex, v - b))*.0703; cor = s; }`;
const FIM_F = V3 + `in vec2 v; uniform sampler2D uTex, uPerto, uLonge; uniform vec2 uCentro, uEsc; uniform float uT, uBrilho, uPulso; uniform vec3 uFrio; out vec4 cor;
void main(){
  vec4 s = texture(uTex, v); vec2 p = (v*2. - 1. - uCentro)/uEsc;
  vec3 c = s.rgb + texture(uPerto, v).rgb*.55 + texture(uLonge, v).rgb*.75;
  c += uFrio*(exp(-dot(p, p)*1.15)*.050 + exp(-pow(length(p) - 1., 2.)*26.)*.018)*(uBrilho + uPulso);
  c = 1. - exp(-c*1.5);
  c += (fract(sin(dot(gl_FragCoord.xy + fract(uT), vec2(127.1, 311.7)))*43758.5453) - .5)/255.;
  cor = vec4(c, clamp(max(s.a, max(c.r, max(c.g, c.b))), 0., 1.));
}`;

// Cada estado é uma postura. Tudo é interpolado, nada salta.
const FRIO = [.05,.50,.86], LUZ = [.62,.95,1.], AMBAR = [1.,.50,.12];
const P = o => ({ frio: FRIO, luz: LUZ, quente: AMBAR, giro: 1, brilho: 1, olho: 1, ambar: .4, testa: 0, vira: 0, sobe: 0, tomba: 0, mira: 0, fps: 60, ...o });
const POSTURAS = {
  standby:    P({ giro: .5, brilho: .62, olho: .55, ambar: .15, fps: 24 }),
  activating: P({ giro: 5, brilho: 1.35, olho: 1.5, ambar: .8, testa: .45 }),
  listening:  P({ giro: 1.2, brilho: 1.05, olho: 1.2, testa: .28, tomba: .045, sobe: -.03 }),
  thinking:   P({ frio: [.10,.42,.95], giro: 9, brilho: .95, olho: .95, ambar: 1, vira: .10, sobe: .05, mira: 1 }),
  executing:  P({ giro: 7, brilho: 1, olho: 1, ambar: 1.3, vira: -.05 }),
  confirming: P({ giro: .8, brilho: 1.05, olho: 1.15, ambar: 1.4, testa: .35, tomba: -.03 }),
  speaking:   P({ giro: 1.6, brilho: 1.1, olho: 1.1 }),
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
    this.p = { casco: programa(RAIO_V, CASCO_F), po: programa(PO_V, PO_F), anel: programa(RAIO_V, ANEL_F), borra: programa(TUDO_V, BORRA_F), fim: programa(TUDO_V, FIM_F) };
    const vao = (dados, tamanhos) => {
      const a = gl.createVertexArray(); gl.bindVertexArray(a); gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer()); gl.bufferData(gl.ARRAY_BUFFER, dados, gl.STATIC_DRAW);
      const passo = tamanhos.reduce((s, x) => s + x, 0)*4; let o = 0;
      tamanhos.forEach((n, i) => { gl.enableVertexAttribArray(i); gl.vertexAttribPointer(i, n, gl.FLOAT, false, passo, o); o += n*4; });
      gl.bindVertexArray(null); return a;
    };
    this.g = { po: vao(poeira(), [3, 3]), placa: vao(new Float32Array([-1,-1, 1,-1, -1,1, 1,1]), [2]) };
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
    usa(p.anel, { uFase: this.fase*2, uNivel: this.nivel, uFino: 1.1/R, uAmbar: A.ambar, uFora: L.fora }); placa();

    usa(p.po, { uSopro: this.pulso*1.2 + this.nivel*.35 }); gl.bindVertexArray(g.po); gl.drawArrays(gl.POINTS, 0, POEIRA);
    gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA);                                      // a máscara cobre o que está atrás
    usa(p.casco, { uFase: this.fase, uNivel: this.nivel, uFino: 1.1/R, uOlho: A.olho*(1 + .5*this.pulso), uAmbar: A.ambar, uMira: [this.olhar.x, this.olhar.y], uNiveis: this.niveis }); placa();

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

const POEIRA = 900;
function poeira() {
  const v = [], r = Math.random;
  for (let i = 0; i < POEIRA; i++) { const a = r()*6.2832, d = .8 + 1.3*r()**1.5; v.push(Math.cos(a)*d, Math.sin(a)*d, -.6 + r()*.9, .15 + .8*r()**4, 1.5 + 2.4*r()**5, r()); }
  return new Float32Array(v);
}
