// O rosto da AURA: uma máscara facetada de luz, sem traço humano (WebGL 2).
//
// Um visor com uma linha de luz, uma onda para a voz e um núcleo na testa.
// A onda é o nível de áudio de verdade (microfone ou fala).
// Não há modelo 3D em arquivo: a forma é um punhado de planos, resolvidos na placa de vídeo.
//
// Custo: em espera desenha poucos quadros por segundo; com a janela oculta, nenhum.
const V3 = '#version 300 es\nprecision highp float;\n';
const EIXO = 'const vec3 EIXO = vec3(0., -.25, -.1);\n';

// A máscara. Cada plano tem direção e distância; os de lado valem para os dois lados.
const CASCO_F = V3 + EIXO + `
in vec2 v; uniform mat3 uGira; uniform vec4 uGesto; uniform vec2 uMira; uniform float uT, uFase, uNivel, uPulso, uFino, uBrilho, uOlho, uAmbar, uNiveis[16];
uniform vec3 uFrio, uLuz, uQuente; out vec4 cor;
const int N = 14;
const vec4 PLANO[N] = vec4[N](
  vec4(0., .06, 1., .640), vec4(.60, .05, .80, .735), vec4(1., .10, .02, .700), vec4(0., .66, .75, .905), vec4(.50, .60, .62, .930), vec4(.78, .62, -.05, .900), vec4(0., 1., -.12, .985),
  vec4(0., -.24, .97, .690), vec4(.60, -.40, .69, .800), vec4(.90, -.42, .05, .765), vec4(0., -.78, .62, .915), vec4(.60, -.76, .25, .960), vec4(0., -1., .05, .93), vec4(0., 0., -1., .80));
float acaso(vec2 p){ return fract(sin(dot(p, vec2(127.1, 311.7)))*43758.5453); }
float linha(float d, float w){ return smoothstep(w + uFino*1.3, w, abs(d)); }
float caixa(vec2 p, vec2 b, float r){ vec2 q = abs(p) - b + r; return length(max(q, 0.)) + min(max(q.x, q.y), 0.) - r; }
void main(){
  vec2 t0 = (v - vec2(0., .055))/.77; vec3 olho = vec3(0., 0., 7.5), raio = normalize(vec3(t0, 0.) - olho);
  vec3 o = transpose(uGira)*(olho - EIXO) + EIXO, d = transpose(uGira)*raio;
  float entra = -1e9, sai = 1e9; vec3 n = vec3(0.); float qual = 0.;
  for(int i = 0; i < N; i++) for(float s = -1.; s < 2.; s += 2.){
    if(s > 0. && PLANO[i].x == 0.) continue;
    vec3 m = PLANO[i].xyz*vec3(s, 1., 1.); float k = length(m); m /= k; float a = dot(m, d), b = PLANO[i].w - dot(m, o), t = b/a;
    if(a < 0.){ if(t > entra){ entra = t; n = m; qual = float(i); } } else sai = min(sai, t);
  }
  vec3 c = vec3(0.);
  if(entra > sai){
    // Fora da máscara: três divisas de luz flutuam onde seria o pescoço.
    vec2 q = t0 - vec2(0.); float x = abs(q.x);
    for(int i = 0; i < 3; i++){ float k = float(i), larg = .30 - .075*k, y = q.y + 1.09 + .085*k - x*.30; c += uFrio*linha(y, .0035)*step(x, larg)*(.75 - .2*k)*(.7 + .3*sin(uT*1.6 - k*1.1) + uNivel); }
    cor = vec4(c*uBrilho, 0.); return;
  }
  vec3 p = o + d*entra; float x = abs(p.x), y = p.y;
  // Distância até a dobra mais próxima da placa.
  float dobra = 9.;
  for(int i = 0; i < N; i++) for(float s = -1.; s < 2.; s += 2.){
    if(s > 0. && PLANO[i].x == 0.) continue;
    vec3 m = PLANO[i].xyz*vec3(s, 1., 1.); float k = length(m); m /= k; float co = dot(m, n); if(co > .999) continue;
    dobra = min(dobra, (PLANO[i].w - dot(m, p))/sqrt(1. - co*co));
  }
  float frente = -dot(n, d), luz = max(0., dot(uGira*n, normalize(vec3(-.45, .65, .6)))), borda = pow(1. - frente, 2.4);
  vec3 metal = uFrio*(.018 + .10*luz*luz + .30*borda)*(.85 + .30*acaso(vec2(qual, 3.)));
  float faixa = exp(-pow((y - 1.4 + mod(uT*.36, 4.2))*6., 2.));                       // luz que varre as placas
  metal += uFrio*faixa*.10; c = metal;
  c += mix(uFrio, uLuz, .45)*linha(dobra, .0018)*(.50 + .55*luz + .7*faixa + .6*uPulso);  // dobras
  c += uFrio*exp(-dobra*26.)*.10;
  c += uFrio*linha(dobra - .038, .0008)*.20;                                         // encaixe por dentro da dobra
  bool face = p.z > 0.;
  // Visor: uma faixa de vidro que contorna a frente.
  float alto = .335 - .085*x, baixo = .035 + .10*x + .0, dv = face ? max(max(y - alto, baixo - y), x - .63) : 9.;
  // Trilhas de circuito, com pulsos que correm. Não entram no visor nem na voz.
  vec2 u = vec2(abs(n.x) > .7 ? p.z : x, y)*vec2(1., 1.); float col = floor(u.x*17.), gap = acaso(vec2(col, floor(u.y*3.2 + acaso(vec2(col, 1.))*3.)));
  float trilha = linha((fract(u.x*17.) - .5)/17., .0008)*step(.60, gap)*smoothstep(.03, .07, dobra)*smoothstep(.03, .07, dv);
  if(face) trilha *= smoothstep(.28, .34, max(x, abs(y + .50)*1.5));
  c += uFrio*trilha*(.26 + 1.7*pow(.5 + .5*sin(u.y*7. - uFase*.9 + col*2.1), 14.));
  if(dv < 0.){
    float vidro = smoothstep(0., .05, -dv); c = uFrio*.012 + uFrio*.05*pow(max(0., dot(reflect(d, n), normalize(vec3(-.3, .5, .8)))), 6.);
    c += uFrio*.030*step(.5, fract(y*62.))*vidro;                                   // linhas do painel
    float corre = exp(-pow((p.x - .55*sin(uFase*.42))*7., 2.))*clamp(uAmbar - .5, 0., 1.); c += uLuz*corre*.22*vidro;   // pensando, uma luz vai e volta
    // Uma linha só, de ponta a ponta, com um foco que se move: é para onde ela olha. Piscar a apaga por um instante.
    float foco = uMira.x*9., e = y - .185 + .035*x, perto = exp(-pow((p.x - foco)*5.2, 2.)), abre = (.0045 + .017*clamp(uOlho, 0., 1.6)*perto)*(1. - .85*uGesto.x);
    float b = max(abs(e) - abre, x - .50), aceso = uOlho*(.45 + 1.9*perto)*(1. - .6*uGesto.x);
    c += mix(uFrio, uLuz, .35 + .5*perto)*smoothstep(uFino*1.6, -uFino, b)*aceso + uFrio*(exp(-max(b, 0.)*30.)*.30 + exp(-max(b, 0.)*8.)*.12)*aceso*vidro;
    c += uFrio*linha(fract(p.x*16. + .5) - .5, .02)*step(abs(e + .055), .008)*step(x, .46)*.5;      // régua sob a linha
  }
  c += mix(uFrio, uLuz, .55)*linha(dv, .0022)*(.75 + .5*uPulso) + uFrio*exp(-max(dv, 0.)*34.)*.16*step(0., dv);
  if(face){
    // Voz: um losango de barras finas, que em silêncio vira um traço.
    float k = clamp(floor(p.x/.030 + .5), -8., 8.), i = abs(k), cai = 1. - i/9., nivel = uNiveis[int(i)]*cai, h = .0035 + .150*nivel*cai, b = caixa(vec2(p.x - k*.030, y + .50), vec2(.0055, h), .0035);
    c += mix(uFrio, uLuz, .30 + .6*nivel)*smoothstep(uFino*1.5, -uFino, b)*(.35 + .4*cai + 1.4*nivel) + uFrio*exp(-max(b, 0.)*46.)*(.04 + .45*nivel);
    // Núcleo da testa.
    vec2 q = vec2(p.x, y - .60); float hex = max(abs(q.x)*.866 + abs(q.y)*.5, abs(q.y)) , pulsa = .75 + .25*sin(uT*1.5) + uPulso + uNivel*.6;
    c += mix(uFrio, uLuz, .5)*linha(hex - .070, .0020)*.8 + uFrio*linha(hex - .095, .0008)*.45;
    c += mix(uFrio, uLuz, .8)*smoothstep(.034 + uFino, .034 - uFino, hex)*pulsa*.95 + uFrio*exp(-hex*17.)*.42*pulsa;
    c += uFrio*linha(p.x, .0010)*(step(.70, y) + step(y, .50)*step(.355, y))*.7;
  }
  float cheio = smoothstep(0., .10, sai - entra); cor = vec4(c*uBrilho*cheio, .96*cheio);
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
  f += traco(r - .835, .0006)*.42;
  f += traco(r - .775, .0008)*pica(a, 84., .62, 2.5)*.42;
  f += traco(r - .700, .0012)*pica(a, 170., .40, -2.)*.36;
  f += arco(rr, a, 1.066, 3., 36., .0009, 1.2)*.55;
  f += traco(r - 1.23, .0004)*.13 + arco(r, a, 1.52, 100., 170., .0004, .5)*.09;
  f += arco(r, a, .803, 12., 24., .009, 0.)*pica(a, 200., .42, 0.)*.42;
  f += arco(r, a, .885, 196., 52., .0016, 3.)*pica(a, 210., .40, 3.)*.5;
  f += traco(v.y, .0006)*step(.79, abs(v.x))*step(abs(v.x), 1.285)*(abs(v.x) > 1.03 ? pica(v.x*G*360., 40., .5, 0.) : 1.)*.45;
  f += traco(v.x, .0004)*step(.62, abs(v.y))*step(abs(v.y), 1.)*.20;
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
