# 24. Agenda, e-mail e Teams

Pedido em 27/12/2026: ligar a Aura ao Gmail, ao Outlook, às agendas e ao Teams. Um módulo por vez, sem custo.

| Módulo | O que liga | Como | Situação |
|---|---|---|---|
| **A. Agenda** | Google, Outlook e as reuniões do Teams | Endereço secreto da agenda, só de leitura | Pronto para testar no seu PC |
| **B. Gmail** | Ler e-mails; rascunho e envio só com o seu "sim" | Senha de app do Google | Próximo |
| **C. Conta Microsoft** | E-mails do Outlook e conversas do Teams | Autorização da Microsoft, com um cadastro gratuito seu | Depende do tipo da sua conta |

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

## Decisões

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
- Os testes usam agendas de exemplo. Falta provar com a sua.
