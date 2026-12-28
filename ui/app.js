// Liga o núcleo e os painéis às mensagens do aplicativo (WebView2).
// Contrato em docs/03-contratos.md. A tela só recebe dados; não executa nada no computador.
import { Rosto } from './rosto.js';
import { Paineis } from './paineis.js';
import { Mapa } from './mapa.js';
import { Diagrama } from './diagrama.js';
import { Barra } from './barra.js';
import { Escuta } from './escuta.js';

const rosto = new Rosto(document.getElementById('rosto'));
const paineis = new Paineis(rosto);
const mapa = new Mapa(() => paineis.arruma());
const diagrama = new Diagrama(() => paineis.arruma());
const host = globalThis.chrome?.webview, barra = new Barra(nome => host?.postMessage({ press: nome }));
const escuta = new Escuta(rosto);
const ouvi = document.getElementById('ouvi'), disse = document.getElementById('disse');
let apaga, palavras, ate = 0;

function legenda({ who, text, durationMs }) {
  clearTimeout(apaga); clearInterval(palavras);
  if (who === 'user') { ouvi.textContent = text; ouvi.classList.toggle('on', !!text); disse.classList.remove('on'); return; }
  disse.classList.toggle('aviso', who === 'notice'); ate = who === 'notice' ? performance.now() + Math.max(4000, 75*(text ?? '').length) : 0;   // um aviso fica o tempo de ser lido
  const v = (text ?? '').split(/\s+/).filter(Boolean).map(t => { const s = document.createElement('span'); s.textContent = t; return s; });
  disse.replaceChildren(...v.flatMap((s, i) => i ? [' ', s] : [s])); disse.classList.toggle('on', v.length > 0);
  // As palavras acendem no ritmo da fala.
  let i = 0; const passo = Math.max(60, (durationMs || v.length*330)/Math.max(1, v.length));
  if (v.length) v[i++].classList.add('dita');
  palavras = setInterval(() => i < v.length ? v[i++].classList.add('dita') : clearInterval(palavras), passo);
}
function some(ms = 2600) { clearTimeout(apaga); ms = Math.max(ms, ate - performance.now()); apaga = setTimeout(() => { ouvi.classList.remove('on'); disse.classList.remove('on'); }, ms); }

const ACOES = {
  state: m => { rosto.estado(m.state); document.body.dataset.estado = m.state; escuta.estado(m.state); if (m.state === 'standby') some(); if (m.state === 'listening') some(1200); },
  level: m => { rosto.som(m.value); escuta.som(m.value); },
  caption: legenda,
  panel: m => paineis.mostra(m.panel),
  removePanel: m => paineis.remove(m.id),
  ask: m => paineis.pergunte(m),
  clear: () => { paineis.limpa(); mapa.fecha(); diagrama.fecha(); },
  // Um de cada vez: os dois ocupam a tela inteira.
  map: m => { if (m.action === 'show') diagrama.fecha(); mapa.recebe(m); },
  diagram: m => { if (m.action === 'show') mapa.fecha(); diagrama.recebe(m); },
  controls: m => barra.controles(m),
  ear: m => barra.ouve(m.value),
  mode: m => { document.body.dataset.modo = m.mode; document.body.classList.toggle('compacto', m.mode === 'compact'); if (m.mode === 'compact' || m.mode === 'hidden') paineis.remove('camera'); paineis.arruma(); },
  captions: m => document.body.classList.toggle('sem-legenda', !m.on),
};
globalThis.aura = { quadros: () => rosto.quadros, diagrama: () => ({ aberto: diagrama.aberto, pecas: diagrama.pecas.size, escala: diagrama.escala }), mapa: () => ({ aberto: !!mapa.mapa, carregado: !!mapa.mapa?.areTilesLoaded(), zoom: mapa.mapa?.getZoom(), parado: !mapa.mapa?.isMoving(), erro: mapa.erro }) };   // conferido pela prova automática
export function recebe(m) { ACOES[m?.type]?.(m); }

rosto.estado('standby'); document.body.dataset.estado = 'standby';
if (host) { host.addEventListener('message', e => recebe(e.data)); host.postMessage({ type: 'ready' }); }
