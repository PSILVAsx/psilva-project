# 25. OBS por voz

Pedido em 27/12/2026: "se eu pedir para ela configurar meu OBS, ela configure".

## Ligar, uma vez só

Diga "conecta o OBS". A janela mostra os passos: no OBS, menu **Ferramentas → Configurações do servidor WebSocket**, ative o servidor, clique em **Mostrar informações de conexão**, copie a senha e cole na janela da Aura.

## O que dizer

| Você diz | Ela faz |
|---|---|
| "Configura o meu OBS", "deixa o OBS pronto pra live na Twitch", "configura bem leve" | Escolhe imagem, quadros, codificador e bitrate para a sua placa; cria as cenas Jogo e Tela; põe som e microfone com três filtros de voz |
| "Volta o meu OBS como era" | Retorna ao perfil e às cenas que você tinha |
| "Grava a tela", "pausa a gravação", "para a gravação da tela" | Controla a gravação e diz onde o arquivo ficou |
| "Salva o clipe" | Guarda os últimos 30 segundos |
| "Entra ao vivo", "encerra a live" | Pergunta antes, sempre |
| "Vai pra cena da tela", "corta meu microfone na live" | Troca a cena, silencia ou ajusta o som |
| "Por que minha live está travando?" | Lê os números do OBS e diz se é placa de vídeo, codificador ou internet |

## Decisões

| Assunto | Escolha | Motivo |
|---|---|---|
| Como ela mexe | Controle remoto oficial do OBS (obs-websocket 5, já vem no OBS 28 ou mais novo), só neste computador | Não usa cursor nem teclado, e o OBS responde se deu certo |
| Onde ela mexe | Em um perfil e uma coleção de cenas novos, chamados AURA | O que você já tinha não é alterado |
| Quem escolhe os números | Regras no código, e não o cérebro | Um número inventado estraga uma gravação inteira |
| Codificador | O da placa de vídeo (NVENC na NVIDIA); sem placa, processador em 720p a 30 quadros | Quase não tira desempenho do jogo |
| Bitrate | Twitch: até 6000 kbps. YouTube em 1080p60: 9000 kbps | A Twitch recomenda até 6 Mbps; o resto depende da sua internet de envio |
| Conta da Twitch ou do YouTube | Ela não vê nem mexe. Você entra pelo próprio OBS | A chave de transmissão é como uma senha |
| Durante gravação ou live | Recusa mudar a configuração | Cortaria a gravação |

## Como foi testado

Contra um OBS 30.0.2 de verdade, no Linux: configurar, gravar (o arquivo saiu em H.264, 1280×720, com som), salvar clipe, limpar o microfone, trocar cena, voltar à configuração antiga e configurar de novo. O teste real achou dois problemas que o simulado não mostrava: uma coleção de cenas nova nasce sem som, e o clipe ligado impede a troca de imagem.

Ainda não testado, por só existir no Windows: captura de jogo, câmera e o codificador da NVIDIA.

Repetir: abrir um OBS com a senha `senha-de-teste` e rodar `AURA_OBS=4455 dotnet test --filter ObsTests`.
