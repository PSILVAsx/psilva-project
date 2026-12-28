// Demonstração: a mesma tela do aplicativo, com pedidos e dados de exemplo. No Windows as mensagens vêm da conversa de verdade.
import { recebe } from './app.js';

const linhas = (...items) => ({ type: 'rows', items: items.map(([label, value, detail, level]) => ({ label, value, detail, level })) });
const painel = (id, title, blocks, source, updated) => () => ({ type: 'panel', panel: { id, title, blocks: typeof blocks === 'function' ? blocks() : blocks, source, updated } });
const dia = (name, min, max, rain, sky, detail) => ({ name, min, max, rain, sky, detail });
const CENAS = [
  { pede: 'Aura, como está o meu computador?', diz: 'Tudo tranquilo, só a memória está alta: oitenta e dois por cento.', mostra: painel('system', 'Computador', [
    { type: 'gauges', items: [{ label: 'Processador', percent: 31, text: '31%' }, { label: 'Memória', percent: 82, text: '82%', level: 'warn' }, { label: 'Vídeo', percent: 44, text: '44%' }] },
    linhas(['Temperatura da placa', '58 °C'], ['Disco C', '12 GB livres', null, 'critical'])], 'Sensores do Windows', '14:20') },
  { pede: 'E o tempo nesta semana?', diz: 'Faz vinte e quatro graus. Domingo e segunda pedem guarda-chuva.', mostra: painel('weather', 'Tempo em São Paulo', [{ type: 'number', value: '24°', caption: 'poucas nuvens, sensação de 25°' },
    { type: 'week', items: [dia('sexta', 18, 27, 5, 'clear', 'céu limpo'), dia('sábado', 19, 29, 10, 'clear', 'céu limpo'), dia('domingo', 17, 24, 70, 'rain', 'chuva'), dia('segunda', 15, 22, 80, 'storm', 'tempestade'), dia('terça', 16, 26, 20, 'cloud', 'nublado'), dia('quarta', 17, 28, 0, 'clear', 'céu limpo'), dia('quinta', 18, 28, 15, 'fog', 'neblina')] }], 'Exemplo', '14:20') },
  { limpa: true, pede: 'Limpa a tela e me dá as notícias.', diz: 'Separei três. Para abrir, diga: abre a segunda.', mostra: painel('news', 'Notícias do dia', [linhas(['1. Cidade abre inscrições para cursos gratuitos de tecnologia', null, 'Notícia de exemplo, há 2 horas'], ['2. Pesquisa mostra como equipes pequenas planejam o ano', null, 'Notícia de exemplo, há 3 horas'], ['3. Fim de semana deve ter chuva no litoral', null, 'Notícia de exemplo, há 5 horas'])]) },
  { pede: 'O que eu tenho para hoje?', diz: 'Dois compromissos pela frente. O próximo é às três da tarde.', mostra: painel('reminders', 'Lembretes', [{ type: 'agenda', now: 14.33, at: [9, 15, 18.5] }, linhas(['1. Ligar para o fornecedor', 'hoje 15:00'], ['2. Revisar o backlog com o time', 'hoje 18:30'])]) },
  { limpa: true, pede: 'Modo foco por vinte e cinco minutos no relatório.', diz: 'Foco no relatório. Eu aviso no fim.', mostra: painel('focus', 'Foco', () => [{ type: 'countdown', ends: Date.now() + 25*60000, minutes: 25, caption: 'relatório' }]) },
  { pede: 'Instala o VLC.', pergunta: 'Vou instalar o VLC, da VideoLAN, pelo repositório oficial. Posso?', diz: 'Instalando. Eu aviso quando terminar.', mostra: painel('install', 'Confirmar instalação', [linhas(['Programa', 'VLC media player'], ['Quem fez', 'VideoLAN'], ['Baixado de', 'get.videolan.org'])]) },
  { limpa: true, pede: 'Obrigado, pode descansar.', diz: 'Estou por aqui.' },
];

const toque = document.getElementById('toque'), dica = document.getElementById('dica');
let vez = 0, ocupada = false, som;
const espera = ms => new Promise(r => setTimeout(r, ms)), estado = state => recebe({ type: 'state', state });
const voz = ligada => { clearInterval(som); if (ligada) som = setInterval(() => recebe({ type: 'level', value: .25 + .6*Math.random()*Math.abs(Math.sin(performance.now()/260)) }), 50); else recebe({ type: 'level', value: 0 }); };
async function fala(quem, texto) {
  estado(quem === 'user' ? 'listening' : 'speaking'); const ms = 700 + texto.length*48;
  recebe({ type: 'caption', who: quem, text: texto, durationMs: ms }); voz(true); await espera(ms); voz(false);
}

// Na janela estreita a lista rola por cima do botão: o toque nela também avança.
document.getElementById('palco').addEventListener('click', () => toque.click());
toque.onclick = async () => {
  if (ocupada) return; ocupada = true; dica.classList.add('some');
  const c = CENAS[vez]; vez = (vez + 1) % CENAS.length;
  estado('activating'); await espera(300); await fala('user', c.pede);
  if (c.limpa) recebe({ type: 'clear' });
  estado('thinking'); await espera(700); if (c.mostra) recebe(c.mostra());
  if (c.pergunta) {
    recebe({ type: 'ask', question: c.pergunta, yes: 'sim', no: 'não' }); estado('confirming'); voz(true); await espera(3800); voz(false); await espera(300);
    recebe({ type: 'ask', answer: true }); recebe({ type: 'removePanel', id: 'install' }); await espera(800);
  }
  await fala('aura', c.diz); estado('standby'); ocupada = false;
  dica.textContent = 'Toque para o próximo pedido.'; await espera(3000); if (!ocupada) dica.classList.remove('some');
};
