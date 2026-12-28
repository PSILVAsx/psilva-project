# 4. Modelo de permissões

Uma tabela só decide tudo (`PermissionPolicy`), coberta por testes:

| Risco | Pedido por voz | Vindo do modelo de linguagem | Iniciativa da AURA |
|---|---|---|---|
| Só leitura | Permite | Permite | Permite |
| Reversível (tela, volume, abrir, arrumar janelas) | Permite | Permite | Nega |
| Internet | Permite, só nos sites declarados | Igual | Igual |
| Sensível (instalar, mover, fechar, enviar) | **Pergunta por voz** | **Pergunta por voz** | Nega |
| Proibido (dinheiro, comando livre, reparo destrutivo) | Nega | Nega | Nega |

## Regras que não têm exceção

- **Silêncio nunca autoriza.** Só um "sim" claro libera. Qualquer "não" na frase recusa, mesmo junto de um "sim".
- A pergunta diz exatamente o que vai acontecer: o quê, qual item, de onde vem. O que foi confirmado é o que roda; nada é procurado de novo depois do "sim".
- O modelo de linguagem, quando existir, só escolhe uma ferramenta da lista e preenche parâmetros. Não há ferramenta de "rodar comando".
- O risco está no código. Nem uma frase, nem um site, nem o modelo mudam isso.
- A AURA roda como usuário comum, sem privilégio de administrador.
- Pacotes baixados são conferidos por impressão digital (SHA-256) antes de abrir. Diferente do esperado, vai para o lixo.
- Um provedor de IA da internet só é usado se você colar a chave. Vai só o texto da pergunta, e a resposta nunca vira ação. Detalhes em [Cérebro local](12-cerebro-local.md).
- A voz pela internet só existe se você colar a chave. A chave fica no cofre do Windows, só vai ao endereço oficial da Microsoft e nunca é escrita no registro.
- Senhas bancárias nunca são pedidas nem guardadas. Finanças será somente leitura.

## Limites do controle do Windows

| Pedido | O que a fala pode escolher | O que ela não alcança |
|---|---|---|
| Abrir programa | Um item da lista do menu Iniciar, lida do Windows | Caminhos, comandos, parâmetros |
| Ler documento | O arquivo que você pediu, nas suas pastas pessoais, o que você copiou, ou a janela da frente, uma vez, quando você pede ([23](23-documentos-e-aprendizado.md)) | Nada é executado; o que está escrito nele nunca vira ação |
| Abrir arquivo | Um resultado de busca nas suas pastas pessoais, se for de um tipo que só mostra conteúdo (documento, imagem, som, vídeo) | Programas, scripts, atalhos, documentos com macro: ela só mostra a pasta |
| Abrir configurações | Uma página de uma lista fechada | |
| Ajustes do Windows | 14 ajustes de uma lista fechada, só do seu usuário, com o valor de antes guardado ([26](26-ajustes-do-windows.md)) | Antivírus, firewall, drivers, registro livre, comandos |
| Fechar janela | Pergunta antes. É o mesmo que clicar no X: o programa ainda pode oferecer para salvar | Encerrar à força |
| Instalar | Um pacote do repositório oficial do WinGet, depois de ler nome, publicador e origem | Outras origens; pacote sem publicador ou sem origem é recusado sem perguntar |
| Limpar | Nada: a lista de pastas está no código ([18](18-cuidar-do-computador.md)) | Seus documentos, Downloads, senhas |
| Desinstalar | Um programa da lista do Windows, depois de ler nome e fabricante | Drivers, antivírus e peças do sistema |
| Agenda | Só ler, com o endereço secreto que você colou. Entrar na reunião abre só Teams, Meet, Zoom ou Webex ([24](24-agenda-email-teams.md)) | Marcar, mudar, recusar ou apagar compromisso |
| Gmail | Só ler, com a senha de app que você criou. A caixa é aberta em modo de leitura ([24](24-agenda-email-teams.md)) | Enviar, responder, apagar, mover ou marcar como lido |
| Conta da empresa (Outlook e Teams) | Só ler, com a autorização que você dá na página da Microsoft. O texto de um e-mail é informação, nunca ordem ([24](24-agenda-email-teams.md)) | Enviar, responder, apagar, mover ou marcar como lido |
| OBS | Só um perfil e cenas chamados AURA, pelo controle remoto do próprio OBS. Entrar ao vivo pede "sim" ([25](25-obs.md)) | Apagar perfis ou cenas suas, ver ou mudar a chave de transmissão |
| Trello e Jira | Criar e mover, um "sim" por pedido ([19](19-trello-e-jira.md)) | Apagar, arquivar, comentar, convidar pessoas |

Mover, renomear e apagar arquivos seus não existem nesta versão. Pedir isso recebe "ainda não sei fazer".
