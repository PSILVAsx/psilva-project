# 16. Lembretes com hora

Você diz o quê e quando. Na hora, ela fala, mostra o rosto e deixa um aviso do Windows.

## O que dizer

| Você diz | Ela faz |
|---|---|
| "Me lembra de ligar para o João às três" | Marca e repete a hora que entendeu |
| "Me lembra da daily todo dia útil às nove" | Repete, pulando fim de semana e feriado nacional |
| "Me lembra toda sexta às quatro de mandar o relatório", "todo dia cinco às dez" | Repete por semana ou por mês |
| "Me lembra dez minutos antes da reunião das três" | Avisa às 14h50 |
| "Daqui a meia hora me avisa", "timer de dez minutos", "me acorda às seis" | Contagem e alarme |
| "Quais são meus lembretes?" | Mostra na tela, em ordem |
| "Muda o lembrete da daily para as dez" | Troca só a hora |
| "Cancela o lembrete do João", "cancela o primeiro lembrete" | Cancela aquele |
| "Cancela todos os lembretes" | Pergunta antes |
| "Adia dez minutos" (ou só "adia") | Logo depois de tocar. Não precisa chamar o nome |

Se faltar o dia ou a hora, ela pergunta. "Me lembra de ligar para a Ana": "Para quando?"

## Como ela entende a hora

- "Às três" é três da tarde; "às seis" é seis da tarde, menos em "me acorda às seis".
- De sete a onze, vale a próxima que vier: "às nove", dito às dez da manhã, é nove da noite. Dizendo outro dia ou uma repetição, é de manhã. Para não haver dúvida, diga "da manhã" ou "da noite".
- "Amanhã de manhã", sem hora, é nove; à tarde, catorze; à noite, vinte. Ela sempre repete o que marcou.

A conta é do programa (`src/Aura.Core/Reminders/When.cs`). O cérebro pode perceber que você quer um lembrete, mas o horário sai sempre da sua frase.

## Quando não dá para avisar na hora

| Situação | O que acontece |
|---|---|
| Ela está em segundo plano, com ou sem microfone | Avisa normalmente |
| Vocês estão conversando | Espera terminar a resposta e avisa em seguida |
| O computador estava dormindo ou desligado | Avisa assim que voltar, dizendo que atrasou |
| Ela foi desativada por completo | Não avisa. Antes de desligar, ela conta quantos lembretes há; os perdidos ela diz quando voltar |

Ela não acorda o computador. Para algo que não pode falhar, use também o celular.

## Consumo e privacidade

- Sem lembrete marcado, nada roda. Com algum, ela confere o relógio a cada 30 segundos.
- Ficam só no seu PC, em `aura.db`. O que toca ou é cancelado é apagado do arquivo.
- O aviso do Windows mostra o texto do lembrete, inclusive na tela bloqueada, se o seu Windows estiver configurado assim.
- Com a voz William, a frase do lembrete vai para a Microsoft virar som, como tudo o que ela fala.
- Senha, cartão e documento são recusados.

## Limites

- Não repete de hora em hora nem a cada quinze dias.
- Até 200 lembretes e dois anos para a frente.
- Ainda não lê a sua agenda. Isso é da fase 7.
