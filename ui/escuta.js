// O fio de som aos pés da figura: só existe enquanto ela está ouvindo, e se mexe com a voz da pessoa.
export class Escuta {
  constructor(rosto) { this.rosto = rosto; this.svg = document.getElementById('escuta'); this.fio = this.svg.firstElementChild; this.alvo = this.v = this.t = 0; this.passa = this.passa.bind(this); }
  estado(nome) {
    const ouve = nome === 'listening' || nome === 'confirming'; if (ouve === this.ouve) return;
    this.ouve = ouve; this.svg.classList.toggle('on', ouve); this.alvo = 0; if (ouve) { cancelAnimationFrame(this.q); this.q = requestAnimationFrame(this.passa); }
  }
  som(v) { this.alvo = Math.min(1, v); }
  passa(agora) {
    if (!this.ouve && this.v < .02) return;                       // ninguém falando com ela: não gasta nada
    this.q = requestAnimationFrame(this.passa); if (agora - (this.antes ?? 0) < 32) return; this.antes = agora;
    this.v += ((this.ouve ? this.alvo : 0) - this.v)*.35; this.alvo *= .93; this.t += .22;
    const L = this.rosto.lugarAlvo, m = Math.min(innerWidth, innerHeight), cx = innerWidth*L.x, y = innerHeight*L.y + m*L.raio*.895, meia = m*L.raio*.62; let d = '';
    for (let i = 0; i <= 72; i++) { const u = i/36 - 1, janela = (1 - u*u)**2, h = janela*(1.5 + this.v*m*.05)*(Math.sin(u*15 + this.t) + .5*Math.sin(u*29 - this.t*1.6)); d += `${i ? 'L' : 'M'}${(cx + u*meia).toFixed(1)} ${(y + h).toFixed(1)}`; }
    this.fio.setAttribute('d', d);
  }
}
