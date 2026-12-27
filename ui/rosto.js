// O rosto da AURA: uma figura de energia, feita só de partículas minúsculas soltas no vazio, com anéis finos em volta (WebGL 2).
//
// Cabeça lisa com a borda acesa, olhos calmos, sem boca; pescoço e ombros são fios que se desfazem.
// Ao falar, a voz nasce onde seria a boca e atravessa a figura: cada ponto se afasta conforme o volume de verdade (microfone ou fala).
// Tudo é calculado aqui, sem imagem nem modelo 3D em arquivo.
//
// Custo: em espera desenha poucos quadros por segundo; com a janela oculta, nenhum.
const V3 = '#version 300 es\nprecision highp float;\n';
// A figura usa as medidas do anel de fora (raio 1, centro no nariz). ESCALA e SOBE a encaixam no círculo reservado na tela.
const ESCALA = '.80', SOBE = '.145';
// Grupos: 0 fio que corre, 1 pele, 2 olho, 3 voz, 5 fuga (pontos que se soltam).
const PONTO_V = V3 + `
layout(location=0) in vec3 aPos; layout(location=1) in vec3 aVai; layout(location=2) in vec4 aD;
uniform vec2 uCentro, uEsc, uMira; uniform vec4 uGesto; uniform mat3 uGira; uniform float uT, uFase, uPx, uNivel, uPulso, uBrilho, uOlho, uAmbar, uFora, uNiveis[16]; uniform vec3 uFrio, uLuz, uQuente;
out vec3 vCor;
void main(){
  float s = aD.z, g = aD.w, h = fract(s*91.7), k = fract(s*413.3), b = aD.x, vida = 1.; vec3 p = aPos;
  // Quanto da voz já chegou aqui: ela nasce na boca e corre para a testa e os ombros.
  float longe = min(length(p.xy - vec2(0., -.20))/1.05, .999)*14.99; int i = int(longe); float voz = mix(uNiveis[i], uNiveis[i + 1], fract(longe));
  vec3 n = normalize(vec3(p.xy - vec2(0., .10), .16 + p.z));
  if(g < .5){ float anda = fract(k + uFase*(.04 + .08*h)); p += aVai*(anda - .5); vida = smoothstep(0., .22, anda)*smoothstep(1., .78, anda); }
  if(g > 1.5 && g < 2.5){ p.y += aVai.y*uGesto.x; p.xy += uMira*.16*aVai.z; b *= uOlho*(1. - .45*uGesto.x); }                                      // piscar fecha a pálpebra; o olhar move a íris
  if(g > 2.5 && g < 3.5){ p.y += voz*.011*sin(p.x*95. - uT*11.)*max(0., 1. - p.x*p.x*75.); b *= smoothstep(.04, .35, voz); }                          // só existe enquanto há voz
  if(g > 4.5){ float anda = fract(k + uT*(.02 + .05*h)); p += aVai*anda*(1. + 1.2*uNivel) + .035*anda*vec3(sin(uT*.6 + s*40.), cos(uT*.5 + s*55.), 0.); vida = smoothstep(0., .08, anda)*pow(1. - anda, 1.4); }
  p.y -= uGesto.y*.10*smoothstep(-.12, -.32, aPos.y)*smoothstep(-.60, -.40, aPos.y);
  float salto = h*h*h*h, quieto = g > 1.5 && g < 2.5 ? .12 : 1.; p += n*quieto*(voz*(.005 + .12*salto) + uPulso*(.02 + .40*salto));
  p.xy += quieto*voz*(.003 + .014*salto)*vec2(sin(uT*17. + s*300.), cos(uT*15. + s*500.));
  p += quieto*(.0018 + .007*salto)*vec3(sin(uT*.9 + s*60.), cos(uT*.7 + s*83.), sin(uT*.5 + s*31.));                                              // parada, ela flutua
  float onda = exp(-pow((aPos.y - 1.2 + mod(uT*.24, 4.))*5., 2.)); b *= 1. + .7*onda;
  // Só a cabeça gira; o pescoço acompanha e os ombros quase não.
  vec3 c = p - vec3(0., .08, 0.); p = mix(p, uGira*c + vec3(0., .08, 0.), smoothstep(-.72, -.28, aPos.y));
  float f = 5./(5. - p.z); gl_Position = vec4(uCentro + (p.xy*f*${ESCALA} + vec2(0., ${SOBE}))*uEsc, 0., 1.);
  float tam = aD.y*uPx*(1. + .35*voz), cabe = max(tam, 1.6); gl_PointSize = cabe;                 // menor que um ponto da tela, ele perde luz em vez de sumir
  b *= vida*(tam*tam)/(cabe*cabe)*(.60 + .40*sin(uT*(1. + 2.*h) + s*200.))*(1. + 1.3*voz + .9*uPulso)*uBrilho;
  float quente = step(.965, k)*(g < .5 || g > 4.5 ? 1. : .3)*clamp(.45 + uAmbar, 0., 1.)*.8;
  vCor = mix(mix(uFrio, uLuz, clamp(b*.42, 0., .92)), uQuente, quente)*b;
}`;
const PONTO_F = V3 + `in vec3 vCor; out vec4 cor; void main(){ vec2 q = gl_PointCoord*2. - 1.; cor = vec4(vCor*exp(-dot(q, q)*2.6)*step(dot(q, q), 1.), 0.); }`;

// Anéis, marcas e a base: linhas finas de luz.
const ANEL_F = V3 + `
in vec2 v; uniform float uT, uFase, uNivel, uPulso, uFino, uBrilho, uAmbar, uFora, uNiveis[16]; uniform vec3 uFrio, uLuz, uQuente; out vec4 cor;
const float G = .0174532925;
float traco(float d, float w){ return smoothstep(w + uFino, w, abs(d))*w/(w + uFino*.35); }
// Ângulos em graus, a partir da direita, no sentido contrário ao do relógio. As pontas do arco se apagam aos poucos.
float arco(float r, float a, float R, float ini, float fim, float w, float giro){
  float t = mod(a - (ini + giro*uFase)*G, 6.2831853)/G; return traco(r - R, w)*smoothstep(0., 3., t)*smoothstep(fim, fim - 9., t); }
float passo(float a, float n, float cheio, float giro){ return smoothstep(cheio, cheio - .15, abs(fract((a/G - giro*uFase)/360.*n) - .5)*2.); }
float bloco(float r, float a, float R, float w, float ini, float fim){ float t = mod(a - ini*G, 6.2831853)/G; return smoothstep(w + uFino, w, abs(r - R))*step(t, fim); }
float acaso(float x){ return fract(sin(x*127.1)*43758.5453); }
float losango(vec2 p, vec2 o, float s){ p = abs(p - o); return traco(p.x + p.y - s, .0012) + smoothstep(s*.5 + uFino, s*.3, p.x + p.y)*.8; }
float seg(vec2 p, vec2 a, vec2 b){ vec2 q = p - a, d = b - a; return traco(length(q - d*clamp(dot(q, d)/dot(d, d), 0., 1.)), .0008); }
void main(){
  vec2 p = (v - vec2(0., ${SOBE}))/${ESCALA}; float r = length(p), a = atan(p.y, p.x), f = 0., forte = 0.;
  float voz = uNiveis[int(clamp(r*9., 0., 15.))], bate = 1. + .010*uNivel + .03*uPulso; float q = r/bate;
  // De fora para dentro.
  forte += arco(q, a, 1., 62., 38., .0011, 0.) + arco(q, a, 1., 108., 32., .0011, 0.);
  f += arco(q, a, 1., -52., 112., .0009, 0.)*.75 + arco(q, a, 1., 142., 90., .0009, 0.)*.75;
  f += arco(q, a, .945, 20., 42., .0009, .5)*.5 + arco(q, a, .945, 118., 50., .0009, .5)*.6;
  f += arco(q, a, .895, 24., 50., .0008, -.6)*.45 + arco(q, a, .895, 160., 62., .0008, -.6)*.45;
  f += bloco(q, a, .865, .011, 50., 34.)*passo(a, 420., .35, 0.)*.45 + bloco(q, a, .865, .011, 96., 34.)*passo(a, 420., .35, 0.)*.45;
  forte += arco(q, a, .835, -58., 296., .0011, 0.)*.75;
  f += arco(r, a, .800, -40., 130., .0008, .8)*.5 + arco(r, a, .800, 118., 116., .0008, .8)*.5;
  f += arco(r, a, .765, -56., 292., .0010, 0.)*.42;
  f += traco(r - .728, .0016)*passo(a, 230., .35, 1.2)*smoothstep(-.60, -.35, p.y)*.5;
  f += arco(r, a, .690, 128., 92., .0008, -1.)*.45 + arco(r, a, .690, -38., 84., .0008, -1.)*.45;
  forte += arco(r, a, .600, -47., 274., .0010, 0.)*.75;
  f += traco(r - .565, .0014)*passo(a, 190., .35, -1.)*step(.50, abs(p.x))*.45;
  // Códigos ao lado do rosto: barras que mudam com a voz.
  for(int i = 0; i < 4; i++){
    float k = float(i), R = i == 0 ? .625 : i == 1 ? .625 : i == 2 ? .705 : .915, ini = i == 0 ? -11. : i == 1 ? 171. : i == 2 ? 184. : 191., fim = i == 2 ? 17. : i == 3 ? 12. : 20.;
    float t = floor(a/G*1.0 + 720.), larg = .006 + .011*acaso(t + k*31.) + .010*voz; f += bloco(r, a, R, larg, ini, fim)*passo(a, 360., .45, 0.)*(.25 + .75*acaso(t*3.7 + floor(uT*1.5)*step(.8, acaso(t + floor(uT*1.5)))));
  }
  // Eixos: pontos na horizontal e um fio que desce do alto até a testa.
  f += traco(p.y, .0018)*step(.56, abs(p.x))*step(abs(p.x), 1.)*passo(abs(p.x)*G*360., 62., .4, 0.)*.6;
  f += traco(p.x, .0008)*smoothstep(.44, .60, p.y)*step(p.y, .92)*.40;
  f += losango(p, vec2(0., .925), .014) + losango(p, vec2(0., .84), .013)*.7 + losango(p, vec2(0., .59), .016) + losango(p, vec2(0., .335), .005)*.7;
  f += seg(vec2(abs(p.x), p.y), vec2(.012, .915), vec2(.068, .862))*.6 + seg(vec2(abs(p.x), p.y), vec2(.0, .80), vec2(.07, .772))*.3;
  vec2 e = vec2(abs(p.x), p.y); f += (losango(e, vec2(.573, 0.), .010) + losango(e, vec2(.67, 0.), .009) + losango(e, vec2(.842, 0.), .010) + losango(e, vec2(.968, 0.), .009))*.9;
  // Marcas que andam pelos anéis.
  for(int i = 0; i < 9; i++){
    float k = float(i), R = i < 3 ? 1.*bate : i < 5 ? .835*bate : i < 7 ? .765 : .60, t = (35. + k*38. + uFase*(mod(k, 2.) < 1. ? 2.2 : -1.7))*G; t = mod(t + 50.*G, 280.*G) - 50.*G;
    vec2 o = R*vec2(cos(t), sin(t)); float d = length(p - o), some = smoothstep(-50., -38., t/G)*smoothstep(230., 218., t/G);
    f += (mod(k, 3.) < 1. ? traco(d - .010, .0012) : mod(k, 3.) < 2. ? losango(p, o, .011) : smoothstep(.006 + uFino, .002, d))*some; forte += exp(-d*d*2600.)*.28*some;
  }
  f *= mix(1., uFora, smoothstep(.86, .90, r)*step(-.86, p.y));                                 // com painéis, as marcas de fora somem
  forte *= mix(1., uFora, smoothstep(.86, .90, r)*step(-.86, p.y));
  // Embaixo, os anéis passam atrás dos ombros e se apagam; no meio fica o rosto.
  float corpo = smoothstep(-.88, -.55, p.y); f *= corpo; forte *= corpo;
  // A base: elipses vistas de cima, abertas atrás.
  vec2 z = vec2(p.x, (p.y + .965)*2.45); float l = length(z), la = atan(z.y, z.x), frente = smoothstep(.10, -.10, z.y), chao = 0., ab = abs(p.x);
  chao += traco(l - .615, .0016)*.75 + traco(l - .575, .0012)*passo(la, 8., .72, .8)*.6 + traco(l - .535, .0014)*passo(la, 5., .86, -.6)*.7 + traco(l - .49, .0012)*.5 + traco(l - .45, .0014)*passo(la, 7., .80, .7)*.55 + traco(l - .41, .0012)*.35;
  chao += traco(l - .59, .0030)*passo(la, 200., .35, 0.)*.35; chao *= 1. + 1.2*uNiveis[int(clamp(l*20., 0., 15.))] + uPulso;
  float baixo = chao*frente*smoothstep(.02, .20, ab + .06);
  baixo += (seg(vec2(ab, p.y), vec2(0., -1.245), vec2(.13, -1.145)) + seg(vec2(ab, p.y), vec2(0., -1.215), vec2(.10, -1.145))*.6 + seg(vec2(ab, p.y), vec2(0., -1.18), vec2(.06, -1.14))*.35)*.8;
  baixo += traco(p.y + 1.30, .0010)*smoothstep(.55, .35, ab)*.8 + traco(p.y + 1.29, .0022)*step(.36, ab)*step(ab, .56)*passo(ab*G*360., 80., .4, 0.)*.6;
  forte += traco(p.y + 1.30, .0016)*exp(-ab*ab*60.)*(1. + 2.*uNivel);
  f += baixo;
  // Brilho horizontal na linha dos olhos.
  float olho = exp(-pow((p.y - .115)*170., 2.))*smoothstep(1.05, .30, ab)*smoothstep(.30, .42, ab)*.10;
  cor = vec4((uFrio*f*.95 + mix(uFrio, uLuz, .62)*forte + uFrio*olho)*uBrilho*(1. + .6*uPulso) + uQuente*uAmbar*forte*.10, 0.);
}`;
const TUDO_V = V3 + `layout(location=0) in vec2 aC; out vec2 v; void main(){ v = aC*.5 + .5; gl_Position = vec4(aC, 0., 1.); }`;
const RAIO_V = V3 + `layout(location=0) in vec2 aC; uniform vec2 uCentro, uEsc; out vec2 v; void main(){ v = aC*1.12; gl_Position = vec4(uCentro + v*uEsc, 0., 1.); }`;
const BORRA_F = V3 + `in vec2 v; uniform sampler2D uTex; uniform vec2 uPasso; out vec4 cor;
void main(){ vec4 s = texture(uTex, v)*.227; vec2 a = uPasso*1.385, b = uPasso*3.231;
  s += (texture(uTex, v + a) + texture(uTex, v - a))*.316 + (texture(uTex, v + b) + texture(uTex, v - b))*.0703; cor = s; }`;
const FIM_F = V3 + `in vec2 v; uniform sampler2D uTex, uPerto, uLonge; uniform float uT; out vec4 cor;
void main(){
  vec4 s = texture(uTex, v);
  vec3 c = s.rgb + texture(uPerto, v).rgb*.70 + texture(uLonge, v).rgb*.40;
  c = 1. - exp(-c*1.5);
  c += (fract(sin(dot(gl_FragCoord.xy + fract(uT), vec2(127.1, 311.7)))*43758.5453) - .5)/255.;
  cor = vec4(c, clamp(max(s.a, max(c.r, max(c.g, c.b))), 0., 1.));
}`;

// Cada estado é uma postura. Tudo é interpolado, nada salta.
const FRIO = [.05,.52,.90], LUZ = [.68,.96,1.], AMBAR = [1.,.50,.12];
const P = o => ({ frio: FRIO, luz: LUZ, quente: AMBAR, giro: 1, brilho: 1, olho: 1, ambar: .4, testa: 0, vira: 0, sobe: 0, tomba: 0, mira: 0, fps: 60, ...o });
const POSTURAS = {
  standby:    P({ giro: .5, brilho: 1.1, olho: .9, ambar: .15, fps: 24 }),
  activating: P({ giro: 3, brilho: 1.25, olho: 1.4, ambar: .8, testa: .45 }),
  listening:  P({ giro: 1.2, brilho: 1.12, olho: 1.2, testa: .28, tomba: .045, sobe: -.03 }),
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
    this.p = { ponto: programa(PONTO_V, PONTO_F), anel: programa(RAIO_V, ANEL_F), borra: programa(TUDO_V, BORRA_F), fim: programa(TUDO_V, FIM_F) };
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
    usa(p.anel, { uFase: this.fase, uNivel: this.nivel, uFino: 1.25/(R*.80), uAmbar: A.ambar, uFora: L.fora, uNiveis: this.niveis }); placa();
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
// Meia largura da cabeça em cada altura: alta e lisa, maçãs discretas e queixo afilado.
const LARGO = [[.675,0],[.665,.075],[.64,.135],[.59,.205],[.52,.262],[.43,.305],[.32,.332],[.20,.345],[.08,.342],[-.02,.328],[-.12,.297],[-.22,.243],[-.31,.172],[-.375,.108],[-.41,.055],[-.425,0]];
function largura(y) {
  if (y >= .675 || y <= -.425) return 0; let i = 1; while (y < LARGO[i][0]) i++;
  const P = n => LARGO[Math.min(LARGO.length - 1, Math.max(0, n))], [a, b, c, d] = [P(i - 2), P(i - 1), P(i), P(i + 1)], t = (b[0] - y)/(b[0] - c[0]);
  return Math.max(0, .5*(2*b[1] + (c[1] - a[1])*t + (2*a[1] - 5*b[1] + 4*c[1] - d[1])*t*t + (3*b[1] - a[1] - 3*c[1] + d[1])*t**3));
}
const morro = (d, w) => Math.exp(-d*d/(w*w));
function fundura(x, y) { x = Math.abs(x); const e = Math.min(1, x/Math.max(.02, largura(Math.min(.66, Math.max(-.41, y))))); return .34*Math.sqrt(1 - e*e) + .05*morro(x, .035)*morro(y + .02, .12) - .04*morro(x - .175, .08)*morro(y - .10, .04); }
// Pálpebras: u de 0 (canto de dentro) a 1 (canto de fora, mais alto).
const olho = u => { const meio = .086 + .034*u - .004*Math.sin(u*Math.PI), abre = Math.sin(Math.PI*u**.85)**.8; return [.092 + .178*u, meio + .019*abre + .004*u, meio - .017*abre]; };
const noOlho = (x, y) => { const u = (x - .092)/.178; if (u < 0 || u > 1) return false; const [, c, b] = olho(u); return y < c && y > b; };

function particulas() {
  const r = Math.random, sino = () => (r() + r() + r() - 1.5)/1.5, lado = () => r() < .5 ? -1 : 1, v = [];
  const poe = (x, y, z, vai, brilho, tam, grupo) => v.push([x, y, z, ...vai, brilho, tam, r(), grupo]);
  const tamanho = () => 1.35 + 1.9*r()**6;
  // Borda: o que mais brilha. Forte dos lados ao queixo; no alto ela se desfaz.
  for (let n = 0; n < 15000;) {
    const y = -.424 + 1.098*r(), forte = y < .30 ? 1 : Math.max(.10, 1 - (y - .30)*2.6); if (r() > forte) continue;
    const l = largura(y), dy = .004, dx = (largura(y + dy) - largura(y - dy))/(2*dy), c = Math.hypot(1, dx); if (r() > c/6 + .25) continue; n++;      // onde a curva deita, precisa de mais pontos
    const solto = r() < .52 ? sino()*.0065 : r() < .8 ? -Math.abs(sino())*.055*r() : Math.abs(sino())*.035*r(), s = lado(), nx = 1/c, ny = -dx/c, sobe = lado()*.03/c;
    poe(s*(l + nx*solto), y + ny*solto, .02 + .05*r(), [s*dx*sobe, sobe, 0], (Math.abs(solto) < .006 ? 1.75 : .9)*(.35 + .75*r())*(.35 + .65*forte), tamanho(), 0);
  }
  // Pele: fios verticais de pontos que seguem a curva da cabeça, e poeira entre eles. A testa fica quase vazia.
  for (let n = 0; n < 24000;) {
    const y = -.42 + 1.07*r(), fio = r() < .62, e = fio ? (Math.floor(r()*26) + .5 + .06*sino())/26 : r(), l = largura(y);
    // Os fios se abrem para contornar os olhos.
    let x = e*l; const perto = morro(x - .18, .12)*morro(y - .10, .075); if (noOlho(x, y)) continue;
    const vazio = morro(x, .20)*morro(y - .36, .20), luz = (.10 + .62*e**5 + .55*perto + .16*morro(y + .20, .22) + .10*morro(x, .05)*(y < .2))*(1 - .86*vazio); if (r() > luz) continue; n++;
    poe(lado()*x, y, fundura(x, y), fio ? [0, .035, 0] : [0, 0, 0], (.30 + .85*r()**2)*(1 + .6*perto), tamanho()*.92, fio ? 0 : 1);
  }
  // Olhos: pálpebras de luz, vazio por dentro e uns poucos reflexos na íris. O segundo número é quanto falta para fechar.
  for (let i = 0; i < 4200; i++) {
    const cima = r() < .66, u = r(), [x, c, b] = olho(u), s = lado(), longe = Math.abs(sino())**2*.028, meio = b + (c - b)*.12;
    const y = cima ? c + (r() < .55 ? sino()*.0022 : longe) : b - (r() < .5 ? -sino()*.002 : longe);
    poe(s*x, y, fundura(x, y) + .01, [0, cima ? (meio - c)*.92 : 0, 0], (longe > .006 && r() < .6 ? .45 : cima ? 1.35 : .8)*(.4 + .6*r()), tamanho()*.85, 2);
  }
  for (let i = 0; i < 900; i++) {
    const s = lado(), k = Math.floor(r()*4), x = .158 + k*.0125 + sino()*.0028, u = (x - .092)/.178, [, c, b] = olho(u), m = (c + b)/2, y = m + sino()*(.006 + .004*(k % 2)), z = s < 0 ? -1 : 1;
    poe(z*x, y, fundura(x, y) + .02, [0, 0, 1], 1.7*(.4 + .6*r()), 1.5, 2);
  }
  // Voz: uma linha de pontos que só aparece quando ela fala.
  for (let i = 0; i < 900; i++) { const x = sino()*.115; poe(x, -.205 + sino()*.003, fundura(x, -.205) + .01, [0, 0, 0], (.75 - 5*Math.abs(x))*(.3 + .7*r()), tamanho(), 3); }
  // Fios que correm por um caminho, do pescoço aos ombros. t de 0 a 1.
  const curva = (c, t) => { const n = c.length - 1, i = Math.min(n - 1, Math.floor(t*n)), f = t*n - i, P = k => c[Math.min(n, Math.max(0, k))]; return [0, 1].map(k => .5*(2*P(i)[k] + (P(i + 1)[k] - P(i - 1)[k])*f + (2*P(i - 1)[k] - 5*P(i)[k] + 4*P(i + 1)[k] - P(i + 2)[k])*f*f + (3*P(i)[k] - P(i - 1)[k] - 3*P(i + 1)[k] + P(i + 2)[k])*f**3)); };
  const FORA = [[.262,-.20],[.250,-.30],[.262,-.40],[.325,-.49],[.440,-.565],[.590,-.615],[.760,-.660],[.930,-.750]], DENTRO = [[.0,-.40],[.0,-.47],[.0,-.54],[.005,-.61],[.02,-.68],[.05,-.76],[.12,-.85],[.24,-.92]];
  for (let n = 0; n < 21000;) {
    // Faixa 0 é o contorno do ombro, 1 é o meio do peito. Perto do contorno há mais luz.
    const faixa = r() < .42 ? r()**3*.35 : Math.floor(r()*24)/24 + .012*sino(), t = r()**.85; if (faixa > 1 || faixa < 0) continue;
    const em = q => { const a = curva(FORA, Math.min(1, Math.max(0, q))), b = curva(DENTRO, Math.min(1, Math.max(0, q))); return [a[0] + (b[0] - a[0])*faixa, a[1] + (b[1] - a[1])*faixa]; };
    const [x, y] = em(t), [ax, ay] = em(t - .03), [bx, by] = em(t + .03); if (y > -.42 && x < largura(y) + .004) continue;                                   // atrás do queixo não aparece
    const some = Math.min(1, (1 - t)*2.6)*(1 - .45*faixa), peito = y < -.72 && x < .30 ? .45 : 1; if (r() > .15 + .85*some*peito) continue; n++;
    const s = lado(), solto = (.004 + .030*t*t)*(1 + 2*r()**6);
    poe(s*(x + sino()*solto), y + sino()*solto, -.05 - .05*t, [s*(bx - ax)*1.3, (by - ay)*1.3, 0], (.35 + .95*r()**1.5)*(.40 + .80*some)*peito, tamanho(), 0);
  }
  // Fuga: energia que se solta do alto e dos lados da cabeça, e dos ombros.
  for (let i = 0; i < 10000; i++) {
    const s = lado();
    if (r() < .72) { const y = -.05 + .72*r()**.8, l = largura(y), d = .05 + .30*r()**2.2, sobe = .25 + Math.max(0, y - .3)*1.6; poe(s*l*(.90 + .14*r()), y, -.05, [s*d*(.35 + l*2), d*sobe, -.1], .35 + 1.1*r()**2, tamanho(), 5); }
    else { const t = .25 + .75*r(), [x, y] = curva(FORA, t), d = .05 + .20*r()**2; poe(s*x, y, -.1, [s*d*.8, d*(r() - .65), 0], .18 + .6*r()**2, tamanho(), 5); }
  }
  // Poeira do vazio, e duas nuvens baixas ao lado da base.
  for (let i = 0; i < 1100; i++) { const a = r()*6.2832, d = .45 + .75*r(); poe(Math.cos(a)*d, Math.sin(a)*d*1.05 - .1, -.3 + .5*r(), [0, .03, 0], .10 + .8*r()**5, 1.4 + 2.6*r()**8, 1); }
  for (let i = 0; i < 1500; i++) { const x = .60 + sino()*.24; poe(lado()*x, -.955 + sino()*.055*(1 - Math.abs(x - .6)*2.5), 0, [.06*lado(), .01, 0], .15 + .5*r()**2, tamanho()*.9, 0); }
  for (let i = v.length - 1; i > 0; i--) { const j = r()*(i + 1) | 0; [v[i], v[j]] = [v[j], v[i]]; }
  return new Float32Array(v.flat());
}
