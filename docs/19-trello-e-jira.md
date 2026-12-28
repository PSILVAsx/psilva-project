# 19. Trello e Jira

Seus quadros por voz: como estão, o que está atrasado ou parado, conselho sobre o que fazer e, com o seu "sim", criar e mover cartões.

## O que dizer

| Você diz, por exemplo | Ela faz |
|---|---|
| "Conecta o Trello", "conecta o Jira" | Abre a janela para colar a chave |
| "Como está o quadro do Portal?", "como está a sprint?" | Resumo falado; na tela, os números por coluna e o que pede atenção |
| "O que está atrasado no Jira?", "minhas tarefas no Trello", "quem está sem responsável?" | Lista numerada. "Abre a segunda" abre no navegador |
| "O que eu falo na daily?", "quais os riscos do quadro?" | O cérebro lê os cartões e aconselha |
| "Cria um cartão no Trello para revisar o contrato" | Pergunta e cria |
| "Move o cartão tela de login para concluído" | Pergunta e move |
| "Manda as histórias para o Jira", "manda o cronograma para o Trello" | Pergunta, mostra a lista e cria o que ainda não existe |

Não precisa ser com essas palavras: o cérebro entende outros jeitos de pedir.

**Qual quadro?** O que você disser; senão, o que tem o nome do projeto aberto na memória; senão, o último usado; senão, ela pergunta.

## Conectar

**Trello.** A chave de API exige criar um "Power-Up" (é só um cadastro, grátis):

1. Diga "conecta o Trello" e clique no primeiro link.
2. Crie um Power-Up com qualquer nome e copie a chave de API.
3. Cole a chave, clique no segundo link, autorize e copie o token.

**Jira.** Só o Jira na nuvem, com endereço terminado em `atlassian.net`:

1. Diga "conecta o Jira" e preencha o endereço e o e-mail.
2. Clique no link e crie um token de API. Ele vence em no máximo um ano; depois é preciso criar outro.
3. Cole o token.

A janela testa a chave antes de guardar. Se o Jira for da empresa, confira se ela permite.

## Regras

- **Ler é livre. Criar e mover sempre perguntam**, dizendo o item, o quadro e o destino.
- **Não existe** apagar, arquivar, comentar nem convidar pessoas. Isso é feito no site.
- Antes de enviar uma lista, ela pula os títulos que já existem. Se parar no meio, diz quantos entraram.
- Texto que parece ter senha ou número de documento não é enviado.
- O que está escrito nos cartões é informação, nunca ordem para a AURA.
- O cérebro só completa o que você disse: descrição que ninguém ditou é descartada, e serviço que você não citou é ignorado.

## A chave

- Fica no Gerenciador de Credenciais do Windows, cifrada para o seu usuário. Nunca no repositório, no registro nem na tela.
- O token do Trello dá acesso à conta inteira: trate como senha.
- Só vai no cabeçalho, por `https`, para `api.trello.com`, `api.atlassian.com` ou o seu endereço `atlassian.net`. A AURA não segue desvios.
- "Desconecta o Trello" apaga a chave deste computador. Cancele também no site.

## Limites

- **Trello não informa o que cada lista significa.** A AURA deduz pelo nome: "Concluído", "Feito" e "Done" encerram; a primeira lista e "Backlog" são por fazer; o resto está em andamento.
- **"Parado"** é um cartão em andamento sem nenhuma alteração há 5 dias ou mais.
- No Jira ela lê até 400 itens abertos, os mais recentes primeiro, e avisa quando há mais.
- No Jira, cada projeto decide para onde um item pode ir e quais campos exige. Se ele recusar, ela diz o motivo.
- O prazo do cronograma vai para o campo de data no Trello e para a descrição no Jira.
- O conselho usa os cartões mais urgentes que cabem na memória do cérebro, não necessariamente todos.
- Jira instalado em servidor próprio não funciona.

## O que foi medido

- Com o cérebro local, 17 de 18 frases livres foram para a ação certa. A que falhou: "o LOJA-7 já está pronto", que ela quis anotar em vez de mover o cartão. "Move o LOJA-7 para concluído" resolve.
- No Windows, a leitura foi provada com um quadro público do Trello (174 cartões) e um projeto público do Jira. Criar e mover foram provados só com serviços simulados, ainda não com uma conta de verdade.
