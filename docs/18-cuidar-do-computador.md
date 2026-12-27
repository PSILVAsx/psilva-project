# 18. Cuidar do computador

Limpar o que não serve, remover programas e procurar o que é suspeito. Mostrar é livre; apagar sempre pede o seu "sim".

## O que dizer

| Você diz, por exemplo | Ela faz |
|---|---|
| "Otimiza o computador" | Mostra o que pesa em disco, memória e partida do Windows, e oferece a limpeza |
| "Limpa o computador" | Diz quanto achou e de quê, e pergunta antes de apagar |
| "Esvazia a lixeira" | Diz quantos itens há e pergunta |
| "Quais programas eu não uso?" | Lista os grandes parados há mais de três meses |
| "Desinstala o Discord" | Diz nome, fabricante e tamanho, e pergunta |
| "Tem algum programa suspeito?" | Vê se o antivírus está ativo e examina o que está aberto |
| "Procura vírus" | Roda a verificação rápida do Windows e avisa por voz quando terminar |

## O que a limpeza pode apagar

Só isto, e nada fora disto:

| Lugar | Condição |
|---|---|
| Pasta temporária do seu usuário | Arquivos parados há mais de 2 dias |
| Cache do Chrome, Edge, Brave e Firefox | Só com o navegador fechado |
| Relatórios de erro do Windows | Com mais de 2 dias |

- **Nunca entra** em Documentos, Imagens, Área de Trabalho, Downloads, senhas ou cookies.
- O cache da placa de vídeo fica de propósito: apagar faz os jogos engasgarem.
- Ela apaga exatamente os arquivos que achou antes da pergunta. O que mudou, está em uso ou virou atalho para outra pasta fica.
- Arquivos apagados pela limpeza não vão para a lixeira.

## Remover programas

Quem executa é o WinGet, da Microsoft. Ela não remove drivers, antivírus nem peças de que outros programas dependem (.NET, Visual C++, WebView2). O Windows pode pedir sua permissão na tela.

O tamanho é o que cada instalador informou. O último uso vem do que o Windows anota ao abrir pelo menu ou pela área de trabalho: jogos abertos por outro programa podem aparecer sem registro, e aí ela não os chama de abandonados.

## Suspeito não é vírus

Ela aponta três sinais: usar o nome de uma peça do Windows fora da pasta dele, rodar de pasta temporária sem assinatura de fabricante, e abrir com o Windows sem assinatura. Programas honestos e pequenos também podem ter esses sinais. Quem diz se é ameaça é o antivírus do Windows, consultado na hora, e quem remove é você, na Segurança do Windows.

## Limites

- Roda sem privilégio de administrador: não limpa a pasta temporária do Windows nem restos de atualização. Para isso use Configurações, Sistema, Armazenamento.
- Não encerra programas à força e não mexe no que abre com o Windows; ela mostra, e você decide.
- Não examina processos que o Windows protege.
