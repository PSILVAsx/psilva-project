// Os botões da janela. Cada um só manda um nome; o aplicativo decide o que fazer com ele, a partir de uma lista fechada.
const T = {
  talk: 'M12 3a3 3 0 0 1 3 3v5a3 3 0 0 1-6 0V6a3 3 0 0 1 3-3ZM5.5 11a6.5 6.5 0 0 0 13 0M12 17.5V21',
  mic: 'M9 6a3 3 0 0 1 6 0v5M9 9v2a3 3 0 0 0 4.5 2.6M5.5 11a6.5 6.5 0 0 0 10 5.5M18.5 11a6.5 6.5 0 0 1-.7 3M12 17.5V21M4 3l16 18',
  compact: 'M3.5 5h17v14h-17zM12 12h6v4.5h-6z', window: 'M4 6h16v12H4zM4 9.5h16', full: 'M4 9V4h5M15 4h5v5M20 15v5h-5M9 20H4v-5',
  hidden: 'M12 4v10M8 10.5l4 4 4-4M5 19.5h14', menu: 'M5 7h14M5 12h14M5 17h14', minimize: 'M5 17h14', quit: 'M6 6l12 12M18 6 6 18',
};
const BOTOES = [['talk', 'Falar com a Aura'], ['mic', 'Desligar microfone'], ['compact', 'Virar pop-up'], ['window', 'Virar janela'], ['full', 'Tela cheia'], ['menu', 'Mais opções'], ['hidden', 'Segundo plano: some da tela e continua ouvindo'], ['minimize', 'Minimizar'], ['quit', 'Encerrar']];
const PEDIDOS = [['day', 'Meu dia'], ['news', 'Notícias'], ['pc', 'Computador']];

export class Barra {
  constructor(manda) {
    const faz = (lista, dentro) => lista.map(([nome, texto]) => { const b = document.createElement('button'); b.type = 'button'; b.dataset.faz = nome; b.onclick = () => { manda(nome); b.blur(); }; dentro(b, nome, texto); return b; });
    this.nav = document.getElementById('barra');
    this.nav.append(...faz(BOTOES, (b, nome, texto) => { b.title = texto; b.ariaLabel = texto; b.innerHTML = `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="${T[nome]}"/></svg>`; }));
    document.getElementById('pedidos').append(...faz(PEDIDOS, (b, nome, texto) => { b.textContent = texto; }));
    // Na janela e na tela cheia, os botões só existem enquanto o mouse se mexe.
    let some; const acorda = () => { document.body.classList.add('mexeu'); clearTimeout(some); some = setTimeout(() => document.body.classList.remove('mexeu'), 2600); };
    addEventListener('mousemove', acorda); addEventListener('focusin', acorda);
  }
  controles({ muted }) {
    document.body.classList.add('com-escuta'); document.body.classList.toggle('mudo', muted);
    const b = this.nav.querySelector('[data-faz=mic]'); b.title = b.ariaLabel = muted ? 'Ligar microfone' : 'Desligar microfone'; b.setAttribute('aria-pressed', muted);
  }
  ouve(v) { this.nav.style.setProperty('--som', v); }
}
