# 24. Agenda, e-mail e Teams

Pedido em 27/12/2026: ligar a Aura ao Gmail, ao Outlook, às agendas e ao Teams. Um módulo por vez, sem custo.

| Módulo | O que liga | Como | Situação |
|---|---|---|---|
| **A. Agenda** | Google, Outlook e as reuniões do Teams | Endereço secreto da agenda, só de leitura | Pronto para testar no seu PC |
| **B. Gmail** | Ler e-mails | Senha de app do Google | Pronto para testar no seu PC |
| **C. Conta Microsoft** | E-mails do Outlook e conversas do Teams | Autorização na página da Microsoft, com um cadastro feito na conta da empresa | Pronto para testar; pode precisar da aprovação do TI |

## Agenda

Diga "conecta a minha agenda". Abre uma janela com os passos de cada serviço e um campo para colar o endereço.

- **Google:** Configurações, sua agenda, "Integrar agenda", "Endereço secreto no formato iCal".
- **Outlook e Teams:** Configurações, "Calendários compartilhados", "Publicar um calendário", "Pode ver todos os detalhes", link ICS. As reuniões do Teams moram na agenda do Outlook, então vêm junto. Em conta de empresa, a opção pode estar bloqueada.

| Você diz | Ela faz |
|---|---|
| "Como está minha agenda?", "Quais reuniões tenho amanhã?", "Mostra a agenda da semana" | Diz quantos compromissos há, qual vem primeiro e se dois batem de horário |
| "Qual é a próxima reunião?" | Diz qual é e quanto falta |
| "Entra na reunião" | Abre o Teams, Meet, Zoom ou Webex da reunião que está começando |
| "Tenho uma hora livre amanhã à tarde?" | O cérebro responde com os horários livres calculados pelo código |
| "O que eu tenho hoje?" | O resumo do dia passa a trazer a agenda |
| "Desconecta a agenda do Google" | Apaga o endereço do computador, depois do "sim" |

## Gmail

Diga "conecta o Gmail". A janela mostra os passos: ligar a verificação em duas etapas do Google, criar uma **senha de app** com o nome AURA e colar as 16 letras. Depois valem as mesmas frases de e-mail da tabela abaixo; se houver duas contas, elas vêm juntas.

- A senha de app não é a senha da sua conta: serve para um programa só, e você a apaga na página do Google quando quiser.
- Ela permitiria mexer em tudo na caixa. Por isso a Aura sempre abre a caixa em modo de leitura, em que o próprio servidor recusa apagar, mover ou marcar como lido.
- Fica no cofre do Windows. A Aura liga só na hora do pedido, baixa só o texto e deixa os anexos lá.
- Conta de empresa ou com proteção avançada pode não oferecer senha de app.
- Biblioteca MailKitLite (MIT), 1,9 MB com a dependência. A leitura foi provada contra um servidor de e-mail de verdade (Dovecot), com mensagens de exemplo.

## Conta da empresa: Outlook e Teams

Diga "conecta a conta da empresa". A janela mostra os passos:

1. **Só na primeira vez**, na [página de registros da Microsoft](https://entra.microsoft.com/#view/Microsoft_AAD_RegisteredApps/ApplicationsListBlade), crie um registro chamado AURA, só para a sua organização, com o redirecionamento "Cliente público/nativo" e o endereço `http://localhost`.
2. Cole na janela o **ID do aplicativo (cliente)** e o **ID do diretório (locatário)**. Eles são identificadores, não senhas.
3. Clique em Conectar e entre na página da Microsoft, no seu navegador. A Aura não vê a senha nem o código do celular.

| Você diz | Ela faz |
|---|---|
| "Tenho e-mail novo?", "Tem e-mail importante?", "Mostra meus e-mails de hoje" | Diz quantos são, fala os três primeiros e lista o resto |
| "Lê o segundo e-mail", "Resume o e-mail da Ana" | Lê o e-mail inteiro e o cérebro responde sobre ele. Dá para continuar perguntando |
| "Responde pra Ana que mando na sexta", "Escreve um e-mail cobrando o fornecedor" | O cérebro local escreve, e a página do Gmail ou do Outlook abre preenchida. **Quem confere e envia é você** |
| "Tem mensagem no Teams?", "O que a Marina falou no Teams?" | Mostra as conversas recentes, ou lê uma delas |
| "Como está minha agenda?" | Passa a incluir a agenda da empresa, sem precisar do endereço secreto |
| "Desconecta a conta da empresa" | Apaga o acesso deste computador, depois do "sim" |

**O que pode impedir.** Quem decide é a empresa. Ela pode não deixar você criar o registro, ou pedir aprovação do administrador para ler e-mails, agenda e conversas; nas regras recomendadas pela Microsoft, esses três acessos costumam pedir. Se aparecer "precisa de aprovação do administrador", o pedido é com o TI. A Aura não tenta contornar.

| Assunto | Decisão | Motivo |
|---|---|---|
| Entrada | Navegador da pessoa, código de autorização com PKCE, volta por uma porta sorteada neste computador | É o caminho para programas de computador, sem senha dentro da Aura |
| Permissões | `User.Read`, `Mail.Read`, `Calendars.Read` e, só se você marcar, `Chat.Read` | Sem permissão de escrever, nem um defeito da Aura conseguiria enviar ou apagar. O Teams é separado para um bloqueio não derrubar o resto |
| Chave de acesso | Cofre do Windows, em pedaços; nunca vai para o registro | Cada credencial do Windows guarda até 2560 bytes |
| Texto de e-mail e de conversa | Vai ao cérebro como documento: ele só responde, sem poder agir. Linhas com senha ou código são tiradas | Um e-mail pode trazer ordens escondidas |
| Voz | E-mail, conversa e agenda são falados pela voz do computador, mesmo com a William ligada. Dá para mudar no menu perto do relógio | A William é feita na internet: o texto falado iria para fora do computador |
| Escrever | Abre a página de escrever do próprio serviço, já preenchida. Texto longo vai pela área de transferência. A resposta abre como mensagem nova, fora da conversa original | Assim a Aura não precisa de permissão para enviar |
| Destinatário | Vem da sua caixa de entrada, nunca do cérebro nem do texto recebido. Sem endereço conhecido, o campo fica vazio | Um e-mail com ordem escondida não consegue desviar a resposta |
| O que foi lido | Só na memória; o e-mail aberto some em 30 minutos | Nada da empresa fica no disco |
| Identidade | Cadastro próprio; nunca o de outro programa | Fingir ser outro aplicativo seria contornar a autenticação |

## Decisões da agenda

| Assunto | Decisão | Motivo |
|---|---|---|
| Endereço secreto no lugar de entrar na conta | Só lê, não pede senha e é grátis | Entrar na conta exige cadastrar um aplicativo no Google e na Microsoft |
| O endereço vale como chave | Fica no cofre do Windows; nunca é falado, mostrado nem escrito no registro | Quem tem o endereço vê a agenda |
| Endereços aceitos | Só https, só do Google e do Outlook, só no formato de agenda. Um desvio para outro site é recusado | O segredo não pode ir parar em outro lugar |
| Compromissos | Só na memória, por três minutos | Nada da agenda fica no disco |
| Entrar na reunião | Só abre endereço de serviço conhecido | Um convite pode vir de um golpista |
| Repetições, exceções e fusos | Biblioteca Ical.Net (MIT), 0,75 MB com a dependência | Regra de repetição escrita à mão erra |

## Limites

- Ela ainda não marca, muda nem recusa compromissos: o endereço só permite ler.
- O Google e o Outlook podem demorar para refletir uma mudança recente nesse endereço.
- Convites que você recusou podem aparecer.
- Enviar, responder e fazer rascunho ainda não existem. Quando existirem, só com o seu "sim" a cada vez.
- Das conversas do Teams, ela lê as privadas e de grupo, não os canais das equipes. Traz as 30 mensagens mais recentes.
- Os testes usam contas de exemplo. Falta provar com a sua.
