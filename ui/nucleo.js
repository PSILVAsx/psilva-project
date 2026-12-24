// Núcleo de energia da AURA.
// Um único shader em WebGL: coração incandescente, casca de plasma, véus de aurora
// e linhas de campo. O estado da assistente muda cor, ritmo e forma; o nível de
// áudio (microfone ou fala) deforma o campo em tempo real.
//
// Custo: em espera desenha poucos quadros por segundo em resolução reduzida; com a
// janela oculta não desenha nada (ver `ciclo`).

const VERTICE = `attribute vec2 p; void main(){ gl_Position = vec4(p, 0., 1.); }`;

const FRAGMENTO = `
precision highp float;
uniform vec2 uTela, uCentro;
uniform float uRaio, uT, uGiro, uNivel, uAbre, uTorcao, uPulso, uBrilho, uFio;
uniform vec3 uFrio, uQuente, uLuz;

vec3 mod289(vec3 x){ return x - floor(x/289.)*289.; }
vec4 mod289(vec4 x){ return x - floor(x/289.)*289.; }
vec4 perm(vec4 x){ return mod289((x*34.+1.)*x); }
float ruido(vec3 v){
  const vec2 C = vec2(1./6., 1./3.); const vec4 D = vec4(0., .5, 1., 2.);
  vec3 i = floor(v + dot(v, C.yyy)), x0 = v - i + dot(i, C.xxx);
  vec3 g = step(x0.yzx, x0.xyz), l = 1. - g;
  vec3 i1 = min(g.xyz, l.zxy), i2 = max(g.xyz, l.zxy);
  vec3 x1 = x0 - i1 + C.xxx, x2 = x0 - i2 + C.yyy, x3 = x0 - D.yyy;
  i = mod289(i);
  vec4 p = perm(perm(perm(i.z + vec4(0., i1.z, i2.z, 1.)) + i.y + vec4(0., i1.y, i2.y, 1.)) + i.x + vec4(0., i1.x, i2.x, 1.));
  vec3 ns = .142857142857*D.wyz - D.xzx;
  vec4 j = p - 49.*floor(p*ns.z*ns.z), x_ = floor(j*ns.z), y_ = floor(j - 7.*x_);
  vec4 x = x_*ns.x + ns.yyyy, y = y_*ns.x + ns.yyyy, h = 1. - abs(x) - abs(y);
  vec4 b0 = vec4(x.xy, y.xy), b1 = vec4(x.zw, y.zw);
  vec4 s0 = floor(b0)*2. + 1., s1 = floor(b1)*2. + 1., sh = -step(h, vec4(0.));
  vec4 a0 = b0.xzyw + s0.xzyw*sh.xxyy, a1 = b1.xzyw + s1.xzyw*sh.zzww;
  vec3 p0 = vec3(a0.xy, h.x), p1 = vec3(a0.zw, h.y), p2 = vec3(a1.xy, h.z), p3 = vec3(a1.zw, h.w);
  vec4 n = 1.79284291400159 - .85373472095314*vec4(dot(p0,p0), dot(p1,p1), dot(p2,p2), dot(p3,p3));
  p0 *= n.x; p1 *= n.y; p2 *= n.z; p3 *= n.w;
  vec4 m = max(.6 - vec4(dot(x0,x0), dot(x1,x1), dot(x2,x2), dot(x3,x3)), 0.); m *= m;
  return 42.*dot(m*m, vec4(dot(p0,x0), dot(p1,x1), dot(p2,x2), dot(p3,x3)));
}
// Ruído "em crista": concentra a energia em filamentos finos.
float fio(vec3 p, float corte){
  float a = 1. - abs(ruido(p)), b = 1. - abs(ruido(p*2.03 + 7.1));
  return pow(a, corte) + .5*pow(b, corte*1.3);
}
mat2 gira(float a){ float c = cos(a), s = sin(a); return mat2(c, -s, s, c); }
float acaso(vec2 p){ return fract(sin(dot(p, vec2(127.1, 311.7)))*43758.5453); }

void main(){
  vec2 p = (gl_FragCoord.xy - uCentro)/uRaio;
  float r = length(p), a = atan(p.y, p.x);
  vec3 cor = vec3(0.);

  // Onda da voz: a borda da casca cede ao som.
  float onda = uNivel*(.055*sin(a*5. + uT*3.1) + .04*sin(a*9. - uT*4.3) + .03*ruido(vec3(cos(a)*1.5, sin(a)*1.5, uT*1.6)));
  float R = 1. + onda + uPulso*.05;
  float q = r/R;

  // Casca de plasma: filamentos projetados numa esfera que gira.
  if(q < 1.){
    float z = sqrt(1. - q*q);
    vec3 n = vec3(p/R, z);
    n.xz = gira(uGiro)*n.xz; n.yz = gira(uGiro*.37 + .5)*n.yz;
    vec3 dobra = n*1.9 + .62*vec3(ruido(n*1.2 + uT*.10), ruido(n*1.2 + 9. - uT*.08), ruido(n*1.2 + 4.));
    dobra.xy = gira(uTorcao*n.z*1.8)*dobra.xy;
    float f = fio(dobra + vec3(0., 0., uT*.07), uFio);
    vec3 t = vec3(p/R, -z); t.xz = gira(uGiro)*t.xz; t.yz = gira(uGiro*.37 + .5)*t.yz;
    float fundo = fio(t*2.3 + 3., uFio*1.4), miolo = smoothstep(.95, .1, q);
    float suave = smoothstep(1., .955, q);        // a casca se dissolve, não termina
    float borda = pow(1. - z, 2.4)*suave;
    cor += mix(uFrio, uLuz, clamp(f*f*.42, 0., 1.))*f*f*(.30 + .95*borda + .55*miolo)*(.75 + .9*uNivel)*suave;
    cor += uFrio*fundo*.20*suave;
    cor += mix(uFrio, uQuente, .35 + .35*sin(a*2. + uT*.3))*borda*.80;
    cor += uFrio*miolo*.10;
  }

  // Coração.
  float pulsa = 1. + .10*sin(uT*1.7) + .9*uNivel + uPulso*.6;
  float coracao = exp(-r*r*(26./(pulsa*uAbre)));
  float halo = exp(-r*r*(5.2/uAbre));
  // Raios curtos que saem do coração e tremem com a voz.
  float raios = pow(.5 + .5*ruido(vec3(cos(a)*3.2, sin(a)*3.2, uT*.45)), 3.)*exp(-r*(5.2 - 2.*uNivel));
  cor += uLuz*coracao*2.1 + mix(uFrio, uLuz, .35)*halo*.50*pulsa + mix(uFrio, uLuz, .55)*raios*(.8 + 1.6*uNivel);

  // Véus de aurora: cortinas de luz que escapam da casca.
  float fora = max(r - .93*R, 0.);
  vec3 dir = vec3(cos(a), sin(a), 0.);
  float sopro = r*1.15 - uT*(.16 + .5*uNivel);
  float veu = fio(vec3(dir.xy*1.35, sopro*.55 + uTorcao*r*.6), 3.2);
  float raia = .5 + .5*ruido(vec3(dir.xy*7., uT*.22 + r*.35));
  float some = exp(-fora*(3.1 - 1.3*uNivel - .7*uPulso))*smoothstep(.80, 1.04, q);
  cor += mix(uFrio, uQuente, smoothstep(.0, .75, fora + .25*raia))*veu*(.30 + 1.05*raia)*some*.98;
  cor += uFrio*exp(-fora*2.2)*.15*smoothstep(.7, 1.05, q);
  cor += mix(uFrio, uLuz, .3)*exp(-abs(r - R)*(17. - 7.*uNivel))*.42*(.6 + .6*raia);   // anel de brilho macio

  // Linhas de campo: laços inclinados com um pulso de energia que os percorre.
  for(int i = 0; i < 5; i++){
    float k = float(i);
    vec2 o = gira(k*1.257 + uGiro*(.22 + .05*k) + uTorcao*.4*sin(uT*.3 + k))*p;
    float ax = 1.34 + .17*k + .10*sin(uT*.21 + k*2.) + .12*uNivel, ay = ax*(.20 + .115*k + .06*sin(uT*.17 + k));
    float d = abs(length(o/vec2(ax, ay)) - 1.)*min(ax, ay);
    d *= mix(.62, 1.6, clamp(abs(o.x)/ax, 0., 1.));
    float ang = atan(o.y/ay, o.x/ax);
    float passa = pow(.5 + .5*cos(ang - uT*(.42 + .11*k)*(1. + uTorcao) - k*2.1), 26.);
    float atras = (o.y > 0. && r < R) ? .10 : 1.;
    float trecho = pow(.5 + .5*cos(ang + uT*.09*(k - 2.) + k*1.7), 2.6);   // só um arco é visível por vez
    cor += (uFrio*.0034*trecho + uLuz*passa*(.25 + trecho)*.0052)/(d + .0030)*atras*(.55 + .5*uBrilho)*exp(-max(r - 1.7, 0.)*1.8);
  }

  // Poeira atraída pelo núcleo.
  vec2 g = vec2(a*7.6394, log(r + .02)*7.) + vec2(0., uT*(.10 + .25*uNivel));
  vec2 c = floor(g); float s = acaso(c);
  if(s > .80 && r > 1.02){
    vec2 f2 = fract(g) - .5 - .32*(vec2(acaso(c + 3.), acaso(c + 8.)) - .5);
    float tam = .0016 + .0022*acaso(c + 5.);
    cor += mix(uFrio, uLuz, s*.6)*tam/(dot(f2, f2) + .0016)*.55*(.5 + .5*sin(uT*1.3 + s*40.))*exp(-(r - 1.)*.75);
  }

  cor *= uBrilho;
  cor = 1. - exp(-cor*1.35);                       // compressão suave dos brancos
  cor += (acaso(gl_FragCoord.xy + fract(uT)) - .5)/255.;  // evita faixas no degradê
  float alfa = clamp(max(cor.r, max(cor.g, cor.b)), 0., 1.);
  gl_FragColor = vec4(cor, alfa);
}`;

// Cada estado é uma "postura" do núcleo. Tudo é interpolado, nada salta.
const P = (frio, quente, luz, o) => ({ frio, quente, luz, ...o });
const POSTURAS = {
  standby:    P([.07,.22,.62], [.16,.20,.60], [.55,.74,1.], { giro:.05, abre:.62, torcao:.0, brilho:.50, fio:4.6, escala:.86, fps:20 }),
  activating: P([.10,.52,1.0], [.30,.86,1.0], [.94,1.,1.],  { giro:.60, abre:1.5, torcao:.2, brilho:1.2, fio:3.0, escala:1.05, fps:60 }),
  listening:  P([.06,.50,.98], [.12,.92,.86], [.86,1.,1.],  { giro:.16, abre:1.1, torcao:.0, brilho:1.0, fio:3.4, escala:1.0, fps:60 }),
  thinking:   P([.30,.24,1.0], [.74,.26,.98], [.90,.86,1.], { giro:.85, abre:.70, torcao:1.0, brilho:.92, fio:4.8, escala:.92, fps:60 }),
  executing:  P([.96,.42,.12], [1.0,.72,.26], [1.,.95,.82], { giro:.55, abre:.85, torcao:.45, brilho:.95, fio:4.0, escala:.97, fps:60 }),
  confirming: P([.98,.56,.16], [1.0,.34,.30], [1.,.94,.80], { giro:.08, abre:1.0, torcao:.0, brilho:.95, fio:3.4, escala:1.0, fps:60 }),
  speaking:   P([.10,.44,1.0], [.42,.52,1.0], [.94,.98,1.], { giro:.22, abre:1.15, torcao:.12, brilho:1.05, fio:3.2, escala:1.0, fps:60 }),
  error:      P([.90,.14,.18], [.98,.36,.18], [1.,.84,.80], { giro:.10, abre:.72, torcao:.3, brilho:.85, fio:4.4, escala:.94, fps:40 }),
};
const NUMEROS = ['giro','abre','torcao','brilho','fio','escala'];

export class Nucleo {
  constructor(tela) {
    this.tela = tela;
    this.gl = tela.getContext('webgl', { alpha: true, premultipliedAlpha: true, antialias: false, powerPreference: 'low-power' });
    this.alvo = POSTURAS.standby;
    this.agora = structuredClone(POSTURAS.standby);
    this.nivel = 0; this.nivelAlvo = 0; this.pulso = 0; this.fase = 0; this.t = 0;
    this.lugar = { x: .5, y: .5, raio: .2 }; this.lugarAlvo = { ...this.lugar };
    this.calmo = matchMedia('(prefers-reduced-motion: reduce)').matches;
    this.quadros = 0;
    if (!this.gl) { tela.classList.add('sem-webgl'); return; }
    this.monta();
    tela.addEventListener('webglcontextlost', e => { e.preventDefault(); this.perdido = true; });
    tela.addEventListener('webglcontextrestored', () => { this.perdido = false; this.monta(); });
    new ResizeObserver(() => this.redimensiona()).observe(tela);
    this.redimensiona();
    this.ultimo = performance.now();
    requestAnimationFrame(t => this.ciclo(t));
  }

  monta() {
    const gl = this.gl, sh = (tipo, fonte) => {
      const s = gl.createShader(tipo); gl.shaderSource(s, fonte); gl.compileShader(s);
      if (!gl.getShaderParameter(s, gl.COMPILE_STATUS)) throw new Error(gl.getShaderInfoLog(s));
      return s;
    };
    const pg = this.pg = gl.createProgram();
    gl.attachShader(pg, sh(gl.VERTEX_SHADER, VERTICE)); gl.attachShader(pg, sh(gl.FRAGMENT_SHADER, FRAGMENTO));
    gl.linkProgram(pg);
    if (!gl.getProgramParameter(pg, gl.LINK_STATUS)) throw new Error(gl.getProgramInfoLog(pg));
    gl.useProgram(pg);
    gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer());
    gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1,-1, 3,-1, -1,3]), gl.STATIC_DRAW);
    const l = gl.getAttribLocation(pg, 'p'); gl.enableVertexAttribArray(l); gl.vertexAttribPointer(l, 2, gl.FLOAT, false, 0, 0);
    this.u = Object.fromEntries(['Tela','Centro','Raio','T','Giro','Nivel','Abre','Torcao','Pulso','Brilho','Fio','Frio','Quente','Luz'].map(n => [n, gl.getUniformLocation(pg, 'u' + n)]));
  }

  estado(nome) {
    const nova = POSTURAS[nome]; if (!nova || nova === this.alvo) return;
    if (nome === 'activating') this.pulso = 1;
    this.alvo = nova;
  }
  som(v) { this.nivelAlvo = Math.min(1, Math.max(0, v)); }
  bate(f = .6) { this.pulso = Math.max(this.pulso, f); }
  // Posição em fração da tela; raio em fração do menor lado.
  posiciona(x, y, raio) { this.lugarAlvo = { x, y, raio }; }

  redimensiona() {
    const ativo = this.alvo !== POSTURAS.standby;
    // O núcleo é difuso: renderizar abaixo da resolução nativa não se nota e poupa GPU.
    const px = Math.min(devicePixelRatio || 1, 1.5)*(ativo ? .85 : .6);
    const w = Math.max(2, Math.round(this.tela.clientWidth*px)), h = Math.max(2, Math.round(this.tela.clientHeight*px));
    if (this.tela.width !== w || this.tela.height !== h) { this.tela.width = w; this.tela.height = h; }
  }

  ciclo(t) {
    requestAnimationFrame(x => this.ciclo(x));   // o navegador suspende isto com a janela oculta
    if (this.perdido) return;
    const passou = t - this.ultimo, fps = this.calmo ? 12 : this.alvo.fps;
    if (passou < 1000/fps - 2) return;
    this.ultimo = t;
    const dt = Math.min(.1, passou/1000), k = 1 - Math.exp(-dt*4.2), kn = 1 - Math.exp(-dt*(this.nivelAlvo > this.nivel ? 26 : 9));
    const A = this.agora, B = this.alvo;
    for (const n of NUMEROS) A[n] += (B[n] - A[n])*k;
    for (const c of ['frio','quente','luz']) for (let i = 0; i < 3; i++) A[c][i] += (B[c][i] - A[c][i])*k;
    for (const n of ['x','y','raio']) this.lugar[n] += (this.lugarAlvo[n] - this.lugar[n])*(1 - Math.exp(-dt*3.4));
    this.nivel += (this.nivelAlvo - this.nivel)*kn; this.nivelAlvo *= Math.exp(-dt*5);
    this.pulso *= Math.exp(-dt*2.6);
    this.t += dt*(this.calmo ? .3 : 1); this.fase += dt*A.giro*(this.calmo ? .3 : 1);
    this.redimensiona(); this.desenha(); this.quadros++;
  }

  desenha() {
    const { gl, u, agora: A, lugar: L } = this, w = this.tela.width, h = this.tela.height;
    gl.viewport(0, 0, w, h); gl.clearColor(0, 0, 0, 0); gl.clear(gl.COLOR_BUFFER_BIT);
    gl.uniform2f(u.Tela, w, h); gl.uniform2f(u.Centro, L.x*w, (1 - L.y)*h);
    gl.uniform1f(u.Raio, L.raio*Math.min(w, h)*A.escala);
    gl.uniform1f(u.T, this.t); gl.uniform1f(u.Giro, this.fase); gl.uniform1f(u.Nivel, this.nivel);
    gl.uniform1f(u.Abre, A.abre); gl.uniform1f(u.Torcao, A.torcao); gl.uniform1f(u.Pulso, this.pulso);
    gl.uniform1f(u.Brilho, A.brilho); gl.uniform1f(u.Fio, A.fio);
    gl.uniform3fv(u.Frio, A.frio); gl.uniform3fv(u.Quente, A.quente); gl.uniform3fv(u.Luz, A.luz);
    gl.drawArrays(gl.TRIANGLES, 0, 3);
  }
}
