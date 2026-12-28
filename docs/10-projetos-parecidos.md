# 10. O que aprendemos com projetos parecidos

Leitura de código aberto feita em 26/12/2026. Nada foi executado, instalado ou copiado: aqui ficam ideias e a decisão sobre cada uma.

| Projeto | Licença | O que é |
|---|---|---|
| [ndunl075/Jarvis](https://github.com/ndunl075/Jarvis) (`e21ce95`) | MIT | Assistente local para Windows, em inglês |
| [codeWithNitish01/OpenUltron](https://github.com/codeWithNitish01/OpenUltron) (`223b9f9`) | Apache 2.0 | Assistente para Windows e Android, derivado do OpenJarvis |

## Aproveitar

| Ideia | De onde | Fase | Como fica na AURA |
|---|---|---|---|
| Obedecer só à voz do dono | OpenUltron, `voice_id.py` | 3 | Opcional. Assinatura da voz guardada só no PC e apagada por comando. Não substitui a confirmação: voz pode ser gravada |
| Frases muito curtas ("sim", "para") não bastam para reconhecer o dono | OpenUltron | 3 | Confirmações precisam de outra garantia além da assinatura |
| Modelo de linguagem sai da placa de vídeo quando ela dorme | Jarvis, `ollama_client.py` | 3 | Já era a regra para fala e voz; vale também para ele |
| Regras primeiro, modelo depois | Os dois | 3 | Confirma a decisão atual |
| Dois pedidos na mesma frase ("abre o Spotify e diz o clima") | Jarvis | 3 | Cada parte passa pela permissão separadamente |
| Clima pelo Open-Meteo, sem chave | Jarvis | 5 | Cidade dita por você. Sem descobrir o lugar pelo endereço de internet, como o Jarvis faz |
| Tirar senhas, códigos e cartões antes de guardar ou mostrar | OpenUltron | 4 | Filtro antes da memória |
| Rotinas ("quando eu disser *cinema*, volume 40 e abre a Netflix") | OpenUltron | 4 | Extensão do vocabulário; cada passo mantém sua permissão |
| Interromper falando só é confiável com fone | Jarvis | 2 | Confirma a decisão: só o nome interrompe |

## Não aproveitar

| O quê | Motivo |
|---|---|
| Voz padrão do OpenUltron | Vem da internet (Edge TTS, da Microsoft). O texto de cada resposta sairia do PC |
| Módulo de mineração de criptomoeda (`src/ultron/mining`) | O OpenUltron traz esse código. A leitura não procurou provar se ele liga sozinho; não faz parte do que a AURA precisa |
| Executar comandos e código escritos pelo modelo (`shell_exec`, `repl`) | Proibido pelas regras deste projeto |
| Piloto que clica na tela guiado por modelo na nuvem | Envia nomes de botões e às vezes imagens de janelas |
| Digitar na janela ativa e histórico da área de transferência | Podem expor senhas |
