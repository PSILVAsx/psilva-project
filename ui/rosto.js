// O rosto da AURA: uma cabeça em 3D feita de linhas e pontos de luz (WebGL 2).
//
// Pisca, olha em volta, inclina a cabeça conforme o estado e mexe a boca com o som.
// A onda sobre os lábios é o nível de áudio de verdade (microfone ou fala).
// A malha vem de malha.js; cabelo, barba e partículas são criados aqui, ao abrir.
//
// Custo: em espera desenha poucos quadros por segundo; com a janela oculta, nenhum.
import { DADOS, CAMPOS, ESCALA, OLHOS } from './malha.js';

const V3 = '#version 300 es\nprecision highp float;\n';
// Da cabeça para a tela. O pescoço fica parado e só a cabeça gira.
const POSICAO = `
uniform mat3 uGira; uniform vec2 uCentro, uEsc; uniform float uT, uPx;
vec3 poe(vec3 p){ vec3 e = vec3(0., -1., -.55); return mix(p, uGira*(p - e) + e, smoothstep(-1.6, -.95, p.y)); }
vec4 naTela(vec3 p){ float k = 7.5/(7.5 - p.z); return vec4(uCentro + (p.xy*k*.77 + vec2(0., .075))*uEsc, -p.z*.18, 1.); }
float acaso(float x){ return fract(sin(x*127.1)*43758.5453); }`;

const MALHA_V = V3 + `
layout(location=0) in vec3 aPos; layout(location=1) in vec3 aNor; layout(location=2) in vec4 aMarca;
layout(location=3) in vec3 aPisca; layout(location=4) in vec3 aAbre; layout(location=5) in vec3 aSorri; layout(location=6) in vec3 aTesta;
uniform vec4 uGesto; uniform float uModo; out float vB; out float vFim; out float vS;` + POSICAO + `
void main(){
  vec3 p = aPos + aPisca*uGesto.x + aAbre*uGesto.y + aSorri*uGesto.z + aTesta*uGesto.w;
  // O tamanho da normal guarda o quanto a malha é aberta ali: onde é densa (lábios), brilha menos.
  float aberta = length(aNor); vec3 n = mix(aNor, uGira*aNor, smoothstep(-1.6, -.95, aPos.y))/aberta;
  float contorno = pow(1. - clamp(abs(n.z), 0., 1.), 2.1), lado = clamp(dot(n, normalize(vec3(-.55, .45, .5))), 0., 1.);
  // A luz passa devagar pelo rosto, de cima para baixo.
  float faixa = exp(-pow((aPos.y - 1.3 + mod(uT*.32, 4.2))*5., 2.));
  vB = .11 + 1.0*contorno + .60*aMarca.x + .18*pow(lado, 3.) + .28*faixa;
  vB *= (1. - .82*aMarca.z)*(1. - .35*aMarca.y)*aberta;
  vFim = smoothstep(-2.2, -1.1, aPos.y); vS = aMarca.w;
  if(uModo > .5) vFim *= mix(1., .55*step(acaso(aMarca.w*9.), smoothstep(-2.1, -1.0, aPos.y)), smoothstep(-.92, -1.15, aPos.y));
  if(uModo > 1.5) vB = (vB*1.1 + .16*aberta)*(.55 + 1.9*pow(acaso(aMarca.w*31.), 3.));
  gl_Position = naTela(poe(p));
  gl_PointSize = uPx*(1.9 + 2.2*pow(acaso(aMarca.w*77.), 7.) + .5*contorno);
}`;
const MALHA_F = V3 + `
in float vB; in float vFim; in float vS; uniform float uModo, uT, uBrilho; uniform vec3 uFrio, uLuz; out vec4 cor;
void main(){
  if(uModo < .5){ cor = vec4(uFrio*.012*vFim, .94*vFim); return; }      // miolo escuro: esconde o que está atrás
  float b = vB*vFim*uBrilho;
  if(uModo > 1.5){ vec2 c = gl_PointCoord - .5; b *= smoothstep(.5, .12, length(c))*(.8 + .2*sin(uT*2. + vS*60.)); cor = vec4(mix(uFrio, uLuz, clamp(b*.75, 0., 1.))*b*1.5, 0.); }
  else cor = vec4(mix(uFrio, uLuz, clamp(b*.45 - .1, 0., 1.))*b*.36, 0.);
}`;

// Fios (cabelo, barba, sobrancelha) e pontos soltos.
const FIO_V = V3 + `
layout(location=0) in vec3 aPos; layout(location=1) in vec3 aNor; layout(location=2) in vec4 aD; layout(location=3) in vec3 aAbre;
uniform vec4 uGesto; uniform float uPonto, uSopro; out float vB; out float vS;` + POSICAO + `
void main(){
  float s = aD.z*6.2832, m = aD.y; vec3 p = aPos + aAbre*uGesto.y;
  p += m*vec3(sin(uT*.55 + s + p.y*2.6), cos(uT*.43 + s*1.7 + p.x*2.2), sin(uT*.37 + s*2.3))*(1. + uSopro);
  p += aNor*m*uSopro*1.6;
  float r = dot(aNor, aNor) > .01 ? pow(1. - abs((uGira*aNor).z), 1.6) : .4;
  vB = aD.x*(.45 + 1.1*r); vS = aD.z;
  gl_Position = naTela(poe(p)); gl_PointSize = uPx*aD.w*uPonto;
}`;
const FIO_F = V3 + `
in float vB; in float vS; uniform float uPonto, uT, uBrilho; uniform vec3 uFrio, uLuz; out vec4 cor;
void main(){ float b = vB*uBrilho;
  if(uPonto > 0.) b *= smoothstep(.5, .1, length(gl_PointCoord - .5))*(.65 + .35*sin(uT*1.6 + vS*90.));
  cor = vec4(mix(uFrio, uLuz, clamp(b*.6, 0., .9))*b, 0.); }`;

// Placas: olhos, brilho dos olhos e onda da voz. Presas à cabeça.
const PLACA_V = V3 + `
layout(location=0) in vec2 aC; uniform vec3 uOnde; uniform vec2 uTam; uniform float uBola; out vec2 v;` + POSICAO + `
void main(){ v = aC*uTam; float z = 0.;
  if(uBola > 0.){ v *= min(1., uBola/max(length(v), 1e-4)); z = sqrt(max(uBola*uBola - dot(v, v), 0.)); }   // globo do olho
  gl_Position = naTela(poe(uOnde + vec3(v, z))); }`;
const OLHO_F = V3 + `
in vec2 v; uniform float uT, uOlho, uHalo; uniform vec2 uMira; uniform vec3 uFrio, uLuz; out vec4 cor;
float h(vec2 p){ return fract(sin(dot(p, vec2(127.1, 311.7)))*43758.5453); }
void main(){
  if(uHalo > 0.){ float d = length(v*vec2(1., 1.25)); cor = vec4(uFrio*exp(-d*d*130.)*uHalo, 0.); return; }
  vec2 p = v - uMira; float r = length(p)/.066, a = atan(p.y, p.x);
  float fibra = pow(.5 + .5*sin(a*41. + 2.5*sin(a*7.) + r*3.), 1.6)*(.55 + .45*sin(a*17. + 1.7 + r*5.));
  float iris = smoothstep(1.0, .90, r)*smoothstep(.33, .46, r);
  vec3 c = uFrio*iris*(.12 + .45*(1. - r)) + mix(uFrio, uLuz, .55)*iris*fibra*.70;
  c += mix(uFrio, uLuz, .45)*exp(-pow((r - .97)*12., 2.))*.62;                     // borda da íris
  c += uLuz*exp(-pow((r - .42)*16., 2.))*.42;                                      // borda da pupila
  c += uLuz*exp(-r*r*42.)*1.5 + uFrio*exp(-r*r*9.)*.12;                            // luz no centro
  float fora = smoothstep(1.0, 1.15, r);
  c += uFrio*fora*(.055 + .22*step(.80, h(floor(v*300.)))*step(r, 1.9))*.8;        // branco do olho, em pontos
  c *= 1. - .65*smoothstep(.030, .075, v.y);                                       // sombra da pálpebra
  c += uLuz*exp(-dot(p - vec2(-.024, .022), p - vec2(-.024, .022))*16000.)*.9;     // reflexo
  cor = vec4(c*uOlho, 1.);
}`;
const ONDA_F = V3 + `
in vec2 v; uniform float uT, uFundo, uBrilho; uniform float uNiveis[16]; uniform vec3 uFrio, uLuz; out vec4 cor;
float h(float x){ return fract(sin(x*91.7)*43758.5453); }
void main(){
  float x = v.x, ax = abs(x), y = v.y; vec3 c = vec3(0.);
  const float L = .245, N = 27.;                                                   // meia largura e barras por lado
  float i = floor(x/L*N + .5), k = abs(i)/N;
  if(k <= 1.){
    float f = k*15., n0 = uNiveis[int(f)], n1 = uNiveis[min(int(f) + 1, 15)], nivel = mix(n0, n1, fract(f));
    float t = uT*9., q = floor(t), g = mix(h(i*3.1 + q), h(i*3.1 + q + 1.), smoothstep(0., 1., fract(t)));
    float env = pow(1. - k*k, .75)*(.45 + .55*abs(cos(k*8.5)));
    float A = .006 + env*(uFundo*(.35 + .65*h(i + 2.)) + nivel*(.25 + .95*g)*.19);
    float dx = abs(x/L*N - i), barra = smoothstep(.40, .16, dx), alto = smoothstep(A, A*.25, abs(y));
    c += mix(uFrio, uLuz, alto*.75)*barra*alto*1.25;
    c += uFrio*exp(-y*y/(A*A*2.2 + .0002))*env*.34;
  }
  float some = smoothstep(.98, .25, ax), ponto = ax > .27 ? smoothstep(.45, .2, abs(fract(ax*62.) - .5)) : 1.;
  c += mix(uFrio, uLuz, .5)*exp(-y*y*90000.)*some*ponto*.9;
  for(int j = 0; j < 3; j++){                                                      // fios finos que se abrem da boca
    float s = float(j) - 1., o = (.012 + .05*uNiveis[8])*sin(ax*(17. + s*5.) - uT*(2.2 + s*.6) + s*2.)*smoothstep(.2, .42, ax)*smoothstep(1., .55, ax);
    c += uFrio*exp(-pow((y - o)*420., 2.))*some*.30*step(.35, fract(ax*85. + s*.3));
  }
  cor = vec4(c*uBrilho, 0.);
}`;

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
const P = o => ({ frio: FRIO, luz: LUZ, quente: AMBAR, giro: 1, brilho: 1, olho: 1, ambar: .4, testa: 0, sorri: 0, fundo: .012, vira: 0, sobe: 0, tomba: 0, mira: 0, fps: 60, ...o });
const POSTURAS = {
  standby:    P({ giro: .5, brilho: .62, olho: .55, ambar: .15, fundo: .007, fps: 24 }),
  activating: P({ giro: 5, brilho: 1.35, olho: 1.5, ambar: .8, testa: .45 }),
  listening:  P({ giro: 1.2, brilho: 1.05, olho: 1.2, testa: .28, tomba: .045, sobe: -.03 }),
  thinking:   P({ frio: [.10,.42,.95], giro: 9, brilho: .95, olho: .95, ambar: 1, vira: .10, sobe: .05, mira: 1 }),
  executing:  P({ giro: 7, brilho: 1, olho: 1, ambar: 1.3, vira: -.05 }),
  confirming: P({ giro: .8, brilho: 1.05, olho: 1.15, ambar: 1.4, testa: .35, tomba: -.03 }),
  speaking:   P({ giro: 1.6, brilho: 1.1, olho: 1.1, sorri: .10 }),
  error:      P({ frio: [.80,.12,.16], luz: [1.,.80,.76], giro: .6, brilho: .85, olho: .9, testa: .3 }),
};
const NUMEROS = ['giro','brilho','olho','ambar','testa','sorri','fundo','vira','sobe','tomba','mira'];
const BOLA = (() => {                                                                 // disco em grade, vira meia esfera no shader
  const v = [0, 0], i = [], A = 28, R = 9;
  for (let r = 1; r <= R; r++) for (let a = 0; a < A; a++) { const t = a/A*Math.PI*2, d = Math.sin(r/R*Math.PI/2); v.push(Math.cos(t)*d, Math.sin(t)*d); }
  for (let r = 0; r < R; r++) for (let a = 0; a < A; a++) { const b = (a + 1)%A, p = (r, a) => r ? 1 + (r - 1)*A + a : 0; i.push(p(r, a), p(r + 1, a), p(r + 1, b)); if (r) i.push(p(r, a), p(r + 1, b), p(r, b)); }
  return { v: new Float32Array(v), i: new Uint16Array(i) };
})();
const DESENHO = 22, FIO = 13;                                                        // números por ponto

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
    this.modelo = criaModelo(); this.monta();
    tela.addEventListener('webglcontextlost', e => { e.preventDefault(); this.perdido = true; });
    tela.addEventListener('webglcontextrestored', () => { this.perdido = false; this.alvos = null; this.monta(); });
    new ResizeObserver(() => this.redimensiona()).observe(tela);
    this.redimensiona();
    this.ultimo = performance.now();
    requestAnimationFrame(t => this.ciclo(t));
  }

  monta() {
    const gl = this.gl, M = this.modelo;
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
    this.p = { malha: programa(MALHA_V, MALHA_F), fio: programa(FIO_V, FIO_F), olho: programa(PLACA_V, OLHO_F), onda: programa(PLACA_V, ONDA_F),
      anel: programa(RAIO_V, ANEL_F), borra: programa(TUDO_V, BORRA_F), fim: programa(TUDO_V, FIM_F) };
    const vao = (dados, tamanhos, indices) => {
      const a = gl.createVertexArray(); gl.bindVertexArray(a);
      gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer()); gl.bufferData(gl.ARRAY_BUFFER, dados, gl.STATIC_DRAW);
      const passo = tamanhos.reduce((s, x) => s + x, 0)*4; let o = 0;
      tamanhos.forEach((n, i) => { gl.enableVertexAttribArray(i); gl.vertexAttribPointer(i, n, gl.FLOAT, false, passo, o); o += n*4; });
      const ibo = (indices ?? []).map(x => { const b = gl.createBuffer(); gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, b); gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, x, gl.STATIC_DRAW); return b; });
      if (ibo.length) gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, ibo[0]); gl.bindVertexArray(null); return { a, ibo };
    };
    this.g = {
      malha: vao(M.pontos, [3, 3, 4, 3, 3, 3, 3], [M.faces, M.linhas]),
      fios: vao(M.fios, [3, 3, 4, 3], [M.fiosLinhas]), soltos: vao(M.soltos, [3, 3, 4, 3]),
      placa: vao(new Float32Array([-1,-1, 1,-1, -1,1, 1,1]), [2]), bola: vao(BOLA.v, [2], [BOLA.i]),
    };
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
    for (const [fmt, onde] of [[interno, gl.COLOR_ATTACHMENT0], [gl.DEPTH_COMPONENT24, gl.DEPTH_ATTACHMENT]]) {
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
    // A onda nasce no meio dos lábios e corre para os cantos.
    for (this.relogio += dt; this.relogio > .022; this.relogio -= .022) { this.niveis.copyWithin(1, 0); this.niveis[0] = this.nivel; }
    const p = this.pisca;
    if (p.t < 0 && (p.em -= dt) < 0) p.t = 0;
    if (p.t >= 0) { p.t += dt/(B === POSTURAS.standby ? .30 : .19); p.v = Math.sin(Math.min(1, p.t)*Math.PI)**.7; if (p.t >= 1) { p.t = -1; p.v = 0; p.em = Math.random() < .15 ? .2 : 2.4 + Math.random()*4.5; } }
    const o = this.olhar;
    if ((o.em -= dt) < 0) { const solto = B === POSTURAS.listening ? .3 : 1; o.ax = (Math.random() - .5)*.030*solto; o.ay = (Math.random() - .5)*.014*solto; o.em = .8 + Math.random()*3; }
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
    const placa = () => { gl.bindVertexArray(g.placa.a); gl.drawArrays(gl.TRIANGLE_STRIP, 0, 4); };
    gl.bindFramebuffer(gl.FRAMEBUFFER, S.cena); gl.viewport(0, 0, w, h); gl.clearColor(0, 0, 0, 0); gl.depthMask(true); gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT);
    gl.enable(gl.BLEND); gl.disable(gl.DEPTH_TEST); gl.blendFunc(gl.ONE, gl.ONE);
    usa(p.anel, { uFase: this.fase*2, uNivel: this.nivel, uFino: 1.1/R, uAmbar: A.ambar, uFora: L.fora }); placa();

    // Miolo escuro com profundidade: esconde as linhas de trás.
    gl.enable(gl.DEPTH_TEST); gl.depthFunc(gl.LEQUAL); gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA);
    const um = usa(p.malha, { uModo: 0 }); gl.bindVertexArray(g.malha.a);
    gl.enable(gl.POLYGON_OFFSET_FILL); gl.polygonOffset(1.5, 3); gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, g.malha.ibo[0]); gl.drawElements(gl.TRIANGLES, this.modelo.faces.length, gl.UNSIGNED_SHORT, 0); gl.disable(gl.POLYGON_OFFSET_FILL);
    // Olhos: atrás das pálpebras, por isso antes de travar a profundidade.
    for (const [x, y, z, r] of OLHOS) { usa(p.olho, { uOnde: [x, y, z], uTam: [r, r], uBola: r*.985, uMira: [this.olhar.x - Math.sign(x)*.003, this.olhar.y - .007], uOlho: A.olho*(1 + .5*this.pulso), uHalo: 0 }); gl.bindVertexArray(g.bola.a); gl.drawElements(gl.TRIANGLES, BOLA.i.length, gl.UNSIGNED_SHORT, 0); }
    gl.depthMask(false); gl.blendFunc(gl.ONE, gl.ONE);
    usa(p.malha, { uModo: 1 }); gl.bindVertexArray(g.malha.a); gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, g.malha.ibo[1]); gl.drawElements(gl.LINES, this.modelo.linhas.length, gl.UNSIGNED_SHORT, 0);
    gl.uniform1f(um.uModo, 2); gl.drawArrays(gl.POINTS, 0, this.modelo.n);
    const sopro = this.pulso*1.2 + this.nivel*.35, uf = usa(p.fio, { uPonto: 0, uSopro: sopro });
    gl.bindVertexArray(g.fios.a); gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, g.fios.ibo[0]); gl.drawElements(gl.LINES, this.modelo.fiosLinhas.length, gl.UNSIGNED_INT, 0);
    gl.uniform1f(uf.uPonto, 1); gl.bindVertexArray(g.soltos.a); gl.drawArrays(gl.POINTS, 0, this.modelo.soltos.length/FIO);
    gl.disable(gl.DEPTH_TEST);
    for (const [x, y, z, r] of OLHOS) { usa(p.olho, { uOnde: [x + this.olhar.x, y + this.olhar.y, z + r], uTam: [.24, .20], uBola: 0, uHalo: .16*A.olho*(1 - this.pisca.v*.85) }); placa(); }
    usa(p.onda, { uOnde: [0, -.655 - .10*this.boca, .30], uTam: [1, .20], uBola: 0, uFundo: A.fundo*(1 + .5*Math.sin(t*1.3)), uNiveis: this.niveis }); placa();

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

// ---- Modelo: abre a malha e faz crescer cabelo, sobrancelha, barba e partículas ----
function criaModelo() {
  const bruto = Uint8Array.from(atob(DADOS), c => c.charCodeAt(0)).buffer;
  const le = (nome, Tipo) => new Tipo(bruto, CAMPOS[nome][0], CAMPOS[nome][1]/Tipo.BYTES_PER_ELEMENT);
  const pos = le('pos', Int16Array), quad = le('quad', Uint16Array), marca = le('marca', Uint8Array), n = pos.length/3, D = DESENHO, T = new Float32Array(n*D);
  let semente = 20; const acaso = () => { semente = semente + 0x6D2B79F5 | 0; let t = Math.imul(semente ^ semente >>> 15, 1 | semente); t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t; return ((t ^ t >>> 14) >>> 0)/4294967296; };
  for (let i = 0; i < n; i++) { for (let c = 0; c < 3; c++) { T[i*D + c] = pos[i*3 + c]/ESCALA; T[i*D + 6 + c] = marca[i*3 + c]/255; } T[i*D + 9] = acaso(); }
  ['pisca', 'abre', 'sorri', 'testa'].forEach((k, m) => { const I = le(k + 'I', Uint16Array), d = le(k + 'D', Int16Array); I.forEach((v, i) => { for (let c = 0; c < 3; c++) T[v*D + 10 + m*3 + c] = d[i*3 + c]/ESCALA; }); });
  // Triângulos, arestas sem repetição e normais.
  const nf = quad.length/4, faces = new Uint16Array(nf*6), linhas = [], ja = new Set(), area = new Float32Array(nf);
  for (let f = 0; f < nf; f++) {
    const q = quad.subarray(f*4, f*4 + 4), v = i => [T[q[i]*D], T[q[i]*D + 1], T[q[i]*D + 2]], [a, b, c, d] = [v(0), v(1), v(2), v(3)];
    faces.set([q[0], q[1], q[2], q[0], q[2], q[3]], f*6);
    const e = c.map((x, i) => x - a[i]), g = d.map((x, i) => x - b[i]), N = [e[1]*g[2] - e[2]*g[1], e[2]*g[0] - e[0]*g[2], e[0]*g[1] - e[1]*g[0]];
    area[f] = Math.hypot(...N);
    for (let i = 0; i < 4; i++) {
      for (let k = 0; k < 3; k++) T[q[i]*D + 3 + k] += N[k];
      const [x, y] = [q[i], q[(i + 1)%4]].sort((x, y) => x - y), ch = x*65536 + y; if (x !== y && !ja.has(ch)) { ja.add(ch); linhas.push(x, y); }
    }
  }
  const vaoM = new Float32Array(n), vaoN = new Float32Array(n);
  for (let i = 0; i < linhas.length; i += 2) { const [a, b] = [linhas[i]*D, linhas[i + 1]*D], l = Math.hypot(T[a] - T[b], T[a + 1] - T[b + 1], T[a + 2] - T[b + 2]); for (const v of [linhas[i], linhas[i + 1]]) { vaoM[v] += l; vaoN[v]++; } }
  for (let i = 0; i < n; i++) { const o = i*D + 3, m = (Math.hypot(T[o], T[o + 1], T[o + 2]) || 1)/Math.min(1, Math.max(.2, vaoM[i]/vaoN[i]/.021)); for (let c = 0; c < 3; c++) T[o + c] /= m; }
  // Mais um ponto no meio de cada aresta: a pele fica pontilhada.
  const meios = new Float32Array(linhas.length/2*D);
  for (let i = 0; i < linhas.length; i += 2) { for (let k = 0; k < D; k++) meios[i/2*D + k] = (T[linhas[i]*D + k] + T[linhas[i + 1]*D + k])/2; meios[i/2*D + 9] = acaso(); }

  // Sorteia pontos da pele com um peso: devolve todos os números daquele ponto, interpolados.
  const sorteia = (quantos, peso) => {
    const soma = new Float64Array(nf); let s = 0;
    for (let f = 0; f < nf; f++) { let p = 0; for (let i = 0; i < 4; i++) p += peso(T.subarray(quad[f*4 + i]*D, quad[f*4 + i]*D + D)); soma[f] = s += p*area[f]; }
    return Array.from({ length: quantos }, () => {
      const x = acaso()*s; let a = 0, b = nf - 1; while (a < b) { const m = a + b >> 1; soma[m] < x ? a = m + 1 : b = m; }
      const u = acaso(), v = acaso(), w = [(1 - u)*(1 - v), u*(1 - v), u*v, (1 - u)*v], r = new Float32Array(D);
      for (let i = 0; i < 4; i++) for (let k = 0, o = quad[a*4 + i]*D; k < D; k++) r[k] += T[o + k]*w[i];
      const m = Math.hypot(r[3], r[4], r[5]) || 1; r[3] /= m; r[4] /= m; r[5] /= m;
      return r;
    });
  };
  const fios = [], ligas = [], soltos = [], some = (a, b, t) => { t = Math.min(1, Math.max(0, (t - a)/(b - a))); return t*t*(3 - 2*t); };
  const ponto = (lista, p, nor, brilho, mexe, s, tam, abre = [0, 0, 0]) => lista.push(...p, ...nor, brilho, mexe, s, tam, ...abre);
  const cresce = (r, passos, comprimento, brilho, tam, rumo) => {   // um fio: anda pela direção dada e vai apagando
    let p = [r[0], r[1], r[2]]; const s = acaso(), abre = [r[13], r[14], r[15]], nor = [r[3], r[4], r[5]].map(x => x*(tam.borda ?? 1)), ini = fios.length/FIO;
    for (let i = 0; i <= passos; i++) {
      const t = i/passos, b = brilho(t, p);
      ponto(fios, p, nor, b, tam.mexe*t*t, s, 1, abre); if (i) ligas.push(ini + i - 1, ini + i);
      if (acaso() < tam.pontos) ponto(soltos, p.map(x => x + (acaso() - .5)*.012), nor, b*tam.luz, tam.mexe*t*t, acaso(), 1.2 + 2.2*acaso()**4, abre);
      const d = rumo(p, t, s), m = Math.hypot(...d) || 1; p = p.map((x, k) => x + d[k]/m*comprimento/passos);
    }
  };
  const onda = (p, s) => [Math.sin(p[1]*4.1 + p[2]*2.3 + s*1.3), Math.sin(p[0]*3.7 + s*1.1 + 1.7), Math.sin(p[0]*2.9 + p[1]*3.3 + s)];

  // Cabelo de cima: mechas que nascem na testa, sobem e são penteadas para o lado, com volume.
  const C = [0, .18, -.62], E = [.70, .74, .86];                                       // elipse que imita o crânio
  const topo = v => v[8] > .2 ? v[8]*some(.44, .58, v[1])*some(-1.15, -.45, v[2]) : 0, guias = sorteia(150, topo).map(r => [r, acaso(), acaso(), acaso()]);
  for (const r of sorteia(2600, topo)) {
    const [g, a1, a2, a3] = guias.reduce((m, x) => { const d = Math.hypot(x[0][0] - r[0], x[0][1] - r[1], x[0][2] - r[2]); return d < m[0] ? [d, x] : m; }, [9])[1];
    const foge = a1 < .20 && acaso() < .75, alto = .10 + .17*a2 + .05*acaso(), L = foge ? 1.1 + .9*acaso() : .55 + .45*a3 + .25*acaso();
    const luz = (.050 + .12*a3*a3)*(.35 + 1.4*acaso()**2), dx = [r[0] - g[0], r[1] - g[1], r[2] - g[2]];
    cresce(r, foge ? 32 : 22, L, (t, p) => luz*(.22 + 1.05*some(-.75, -.05, p[2]))*(foge ? (1 - some(.30, 1, t))*.85 + .05 : 1 - some(.55, 1, t)*.92), { borda: 0, mexe: foge ? .05 : .008, pontos: foge ? .42 : .20, luz: foge ? 2.6 : 2.4 }, (p, t) => {
      const q = p.map((x, k) => (x - C[k])/E[k]), d = Math.hypot(...q), n = q.map((x, k) => x/E[k]), m = Math.hypot(...n), o = onda(p, a1*7), junta = 1.5*some(.05, .5, t)*(1 - t);
      const solta = foge ? some(.30, .75, t) : .62*some(.50, 1, t), quer = 1 + alto*some(0, .22, t) - d, up = quer*8*(1 - solta)*(quer < 0 ? 1 - some(.35, .65, t) : 1);
      return [.95 + n[0]/m*up + .30*o[0] - dx[0]*junta*2, .10 + .62*solta + n[1]/m*up + .34*o[1] + (t < .10 ? .8 : 0) - dx[1]*junta*2, -.38 + .3*solta + n[2]/m*up + .22*o[2] - dx[2]*junta*2];
    });
  }
  // Laterais curtas.
  for (const r of sorteia(3000, v => v[8] > .25 ? v[8]*(1 - some(.55, .8, v[1]))*some(-1.2, -.4, v[2]) : 0)) {
    const luz = .05 + .14*acaso()**2; cresce(r, 3, .05 + .08*acaso(), t => luz*(1 - .8*t), { mexe: .003, pontos: .45, luz: 4 }, () => [r[3]*.55, .35*r[4] + .25*(acaso() - .5) + .18, -.5]);
  }
  // Sobrancelhas.
  const sobra = v => { const x = Math.abs(v[0]), y = .150 + .065*some(.10, .34, x) - .055*some(.36, .50, x); return x > .085 && x < .49 && v[2] > -.4 ? Math.exp(-(((v[1] - y)/(.026 - .018*some(.25, .5, x)))**2)) : 0; };
  for (const r of sorteia(620, sobra)) { const l = Math.sign(r[0]), luz = .07 + .13*acaso(); cresce(r, 2, .035 + .035*acaso(), t => luz*(1 - .7*t), { borda: .5, mexe: .001, pontos: .30, luz: 2.2 }, () => [l*.9 + r[3]*.2, .42 - .7*some(.2, .45, Math.abs(r[0])), .35*r[5]]); }
  // Barba e bigode, bem discretos.
  for (const r of sorteia(5200, v => v[7] > .15 ? v[7] : 0)) {
    const luz = (.13 + .25*acaso()**2)*r[7]; cresce(r, 2, .022 + .034*acaso(), t => luz*(1 - .6*t), { borda: .55, mexe: .001, pontos: .40, luz: 2.0 }, () => [r[3]*.5 + r[0]*.25 + .2*(acaso() - .5), -.9 + .2*r[4], r[5]*.35]);
  }
  // Pele que se desfaz: contorno do rosto, pescoço e ombros viram pontos.
  for (const r of sorteia(9000, v => (.05 + .55*(1 - Math.abs(v[5]))**2 + 1.3*(1 - some(-1.25, -.9, v[1])))*(1 - .75*some(.9, 1.7, Math.abs(v[0]))))) {
    const baixo = 1 - some(-1.5, -.95, r[1]), d = (acaso()**3)*(.05 + .22*baixo), p = [0, 1, 2].map(k => r[k] + r[3 + k]*d + (acaso() - .5)*.10*baixo*acaso());
    ponto(soltos, p, [r[3], r[4], r[5]], (.28 + .9*acaso()**3)*(1 - .75*(1 - some(-2.3, -1.6, r[1])))*(1 - 1.4*Math.min(.5, d)), .004 + d*.18 + .012*baixo, acaso(), 1.7 + 2.8*acaso()**5, [r[13], r[14], r[15]]);
  }
  // Teia fina sobre pescoço e ombros.
  const teia = sorteia(520, v => (1 - some(-1.5, -1.05, v[1]))*(1 - some(.7, 1.5, Math.abs(v[0])))).map(r => [r[0]*1.02, r[1], r[2] + .02]);
  teia.forEach((a, i) => teia.map((b, j) => [Math.hypot(a[0] - b[0], a[1] - b[1], a[2] - b[2]), j]).filter(x => x[1] > i && x[0] < .22).sort((x, y) => x[0] - y[0]).slice(0, 3).forEach(([, j]) => {
    const o = fios.length/FIO; for (const p of [a, teia[j]]) ponto(fios, p, [0, 0, 0], .085*some(-2.3, -1.6, p[1]), .010, 0, 1); ligas.push(o, o + 1);
  }));
  // Poeira em volta.
  for (let i = 0; i < 650; i++) { const a = acaso()*6.2832, d = .75 + 1.35*acaso()**1.5; ponto(soltos, [Math.cos(a)*d, Math.sin(a)*d - .05, -.6 + acaso()*.9], [0, 0, 0], .15 + .8*acaso()**4, .05, acaso(), 1.5 + 2.4*acaso()**5); }

  const pontos = new Float32Array(T.length + meios.length); pontos.set(T); pontos.set(meios, T.length);
  return { n: pontos.length/D, pontos, faces, linhas: new Uint16Array(linhas), fios: new Float32Array(fios), fiosLinhas: new Uint32Array(ligas), soltos: new Float32Array(soltos) };
}
