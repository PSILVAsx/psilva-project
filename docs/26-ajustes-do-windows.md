# 26. Ajustes do Windows por voz

Pedido em 27/12/2026: "quero que se eu pedir para ela configurar algo no PC, ela configure".

## O que dizer

| Você diz | Ela faz |
|---|---|
| "Ativa o modo escuro" | Tema dos programas e do Windows |
| "Coloca o monitor em 144 hertz", "a maior taxa que der" | Muda a taxa e espera um "pode manter". Sem resposta em 30 segundos, volta sozinha |
| "Não deixa a tela apagar", "faz o PC dormir depois de uma hora" | Tempos de energia, com o PC na tomada |
| "Alto desempenho", "economia de energia" | Plano de energia |
| "Tira a aceleração do mouse", "deixa o mouse mais rápido" | Mouse |
| "Mostra o final do nome dos arquivos", "mostra os arquivos ocultos" | Explorador de arquivos |
| "Tira a transparência", "ícones da barra à esquerda" | Aparência |
| "Configura o Windows para jogar", "deixa o Windows mais leve" | Vários ajustes de uma vez. Lê a lista e pede "sim" |
| "Volta o Windows como era" | Desfaz tudo o que ela mudou, mesmo depois de reiniciar |

Para o que não está na lista, ela explica o caminho e abre a página certa das configurações.

## Decisões

| Assunto | Escolha | Motivo |
|---|---|---|
| Quem decide o que pode mudar | Uma lista fechada de 14 ajustes, no código | O cérebro escolhe um item e um valor; não escreve comando nem chave de registro |
| Como muda | Chamadas próprias do Windows, só para o seu usuário, sem administrador | Sem cursor, sem digitação e sem janela |
| Conferência | Lê de novo depois de mudar | Ela só diz "pronto" se o Windows guardou |
| Valor de antes | Guardado na primeira mudança | Desfazer volta ao que era seu, e não a um padrão |
| Taxa da tela | Testada antes, e só fica com a sua confirmação | Uma taxa errada pode deixar a tela preta |
| Antivírus, firewall, registro livre, drivers | Fora da lista | Risco alto e difícil de desfazer |

"Para jogar" liga o modo de jogo, desliga a gravação do Windows em segundo plano e a aceleração do mouse, põe a energia em alto desempenho e a tela na maior taxa.

## Como foi testado

O servidor de testes do projeto, com Windows de verdade, muda e volta cada ajuste e confere o valor. A troca de taxa da tela só foi testada de forma simulada, porque lá não há monitor.
