# 6. Estratégia de monitoramento

Fora da vigia abaixo, a leitura acontece na pergunta e os sensores são soltos após dois minutos.

## A vigia: ela avisa sozinha

Decidido em 28/12/2026, a partir dos vídeos que você separou. Uma leitura por minuto, só leitura, ligada de fábrica. `Sentry` fala apenas no limite **crítico** da tabela mais abaixo: uma placa a 80 °C num jogo é normal, e aviso à toa vira ruído.

| Situação | O que ela faz |
|---|---|
| Processador, placa, memória ou disco no crítico por 3 leituras seguidas | Avisa uma vez |
| Voltou abaixo do limite de atenção por 2 leituras | Diz que normalizou |
| Tela azul, desligamento inesperado, erro de disco, de hardware ou do driver de vídeo, novo | Avisa em até 15 minutos |
| O mesmo problema de novo | Só depois de 30 minutos; disco, uma vez por dia |

"Detalhes" mostra a medida de agora, quem mais pesa e o conselho. "Silencia os avisos por uma hora" cala. "Para de vigiar o computador" desliga de vez, e aí não há relógio nem leitura.

**Falta medir no seu PC:** com a vigia ligada, a biblioteca de sensores fica aberta. O custo em memória ainda não foi medido.

| Dado | Fonte | Observação |
|---|---|---|
| Uso de CPU e memória | API do Windows | Sempre disponível |
| Placa de vídeo | LibreHardwareMonitor | Uso, temperatura, memória |
| Temperatura da CPU | LibreHardwareMonitor | Ver abaixo |
| Ventoinhas | LibreHardwareMonitor | Só se a placa-mãe expõe |
| Saúde dos discos | Windows Storage (`MSFT_PhysicalDisk`) | Saudável, em risco ou sem leitura |
| Espaço | API do Windows | |
| Erros | Log de Eventos | Só os provedores de `IncidentClassifier`, sete dias |

## Sem leitura é dito, não escondido

Um sensor que não responde aparece como "sem leitura" e é falado no diagnóstico. A AURA não estima nem inventa valor.

**Temperatura do Ryzen.** O Windows não entrega esse dado sozinho. O LibreHardwareMonitor atual precisa do driver [PawnIO](https://pawnio.eu), que substituiu um driver antigo com falha de segurança, e costuma exigir administrador. A AURA não instala driver por conta própria: ela avisa que falta e segue com o resto. Instalar é decisão sua.

## Diagnóstico

`Diagnosis` cruza sensores, processos, discos e eventos. Cada achado tem **evidência** (número medido), **título** e **conselho**, em ordem de gravidade. Limites:

| Medida | Atenção | Crítico |
|---|---|---|
| Processador | 82 °C | 90 °C |
| Placa de vídeo | 80 °C | 88 °C |
| Memória em uso | 85% | 94% |
| Disco cheio | 88% | 95% |

Nenhum conselho é executado automaticamente.

## A Aura confere a si mesma

"Confere se está tudo funcionando" olha microfone, escuta, voz, cérebro, lembretes, internet, IA da internet, Gmail, conta da empresa, agendas, Trello e Jira. Nas contas faz a menor leitura possível, de verdade; no resto, confere se a peça está no lugar. O que não foi conectado aparece como desligado, e não como defeito. Sem internet, as contas nem são tentadas.

"O que falhou hoje?" lê o registro das últimas 24 horas e conta só o que deu erro ou demorou demais. "Não achei esse arquivo" é resposta, não falha.

Sozinha, ela confere as contas dez minutos depois de abrir e a cada seis horas. Só fala se uma conta passou a recusar o acesso, uma vez por conta, porque isso só você resolve. Queda de internet não vira aviso. O texto do erro nunca é falado nem mostrado, porque pode trazer endereço ou nome.

Não confere: se o microfone ouve bem (há "Testar microfones" no menu do ícone), o OBS e a chave das câmeras.

## Avisos com limite escolhido por você

"Me avisa se passar de 85 graus" lê os sensores a cada 30 segundos, só enquanto houver aviso ligado, e nunca age sozinho. Detalhes em [22](22-atas-e-foco.md).
