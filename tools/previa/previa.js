// Demonstração: mesma tela do aplicativo, com perguntas, respostas e dados gravados.
// No Windows as mensagens vêm da voz de verdade; aqui vêm deste roteiro.
import { recebe } from './app.js';

const roteiro = await (await fetch('roteiro.json')).json();
const toque = document.getElementById('toque'), dica = document.getElementById('dica');
let audio, medidor, passo = -1, ocupada = false;

const espera = ms => new Promise(r => setTimeout(r, ms));
const estado = s => recebe({ type: 'state', state: s });

async function toca(arquivo, volume = 1, mostra = false) {
  try {
    const dados = await audio.decodeAudioData(await (await fetch(`sons/${arquivo}`)).arrayBuffer());
    const fonte = audio.createBufferSource(), ganho = audio.createGain(); fonte.buffer = dados; ganho.gain.value = volume;
    fonte.connect(ganho).connect(audio.destination);
    let quadro;
    if (mostra) {
      fonte.connect(medidor); const v = new Float32Array(medidor.fftSize);
      const mede = () => { medidor.getFloatTimeDomainData(v); let s = 0; for (const x of v) s += x*x; recebe({ type: 'level', value: Math.min(1, Math.max(0, (20*Math.log10(Math.sqrt(s/v.length) + 1e-6) + 52)/40)) }); quadro = requestAnimationFrame(mede); };
      mede();
    }
    const fim = new Promise(r => { fonte.onended = r; }); fonte.start();
    await Promise.race([fim, espera(dados.duration*1000 + 1500)]);
    cancelAnimationFrame(quadro); recebe({ type: 'level', value: 0 });
  } catch { await espera(1600); }          // sem som, a demonstração segue
}

async function avanca() {
  if (ocupada) return;
  ocupada = true; dica.classList.add('some');
  if (!audio) { audio = new AudioContext(); medidor = audio.createAnalyser(); medidor.fftSize = 1024; }
  audio.resume();
  if (passo < 0) {
    estado('activating'); toca('startup.wav', .8); await espera(1900);
    estado('speaking'); await toca('ola.mp3', 1, true);
  } else {
    const p = roteiro[passo];
    estado('activating'); toca('wake.wav', .7); await espera(350);
    estado('listening'); await toca(p.pergunta, 1, true);
    estado('thinking'); await espera(500);
    for (const m of p.mensagens) recebe(m);
    if (p.resposta) { estado('speaking'); await toca(p.resposta, 1, true); }
  }
  estado('standby'); passo = passo + 1 >= roteiro.length ? 0 : passo + 1; ocupada = false;
  dica.textContent = 'Toque para continuar.';
  await espera(1500); if (!ocupada && !document.body.classList.contains('com-paineis')) dica.classList.remove('some');
}
toque.addEventListener('click', avanca);
