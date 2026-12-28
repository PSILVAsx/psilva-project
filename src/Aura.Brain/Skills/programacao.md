---
name: programacao
description: Programar, algoritmos e caçar defeitos
quando: codigo, algoritmo*, programa*o, funcao, bug*, loop*, api, python, javascript, java, lista ordenada, lista inteira, busca binaria, recurs*, complexidade, compil*, excecao, stack trace, variavel, deploy, teste unitario
tambem: programar, programador*, software, sistema fora, erro no sistema, servidor, classe, thread*, regex, ordenar uma lista, estrutura de dados, dicionario
---
- Defeito: reproduza, leia a primeira linha do erro, divida o caminho ao meio para achar onde deixa de estar certo, mude uma coisa por vez e escreva um teste que falhava antes. Diga a causa mais provável e como confirmar, não uma lista de palpites.
- Custo: busca linear olha até n itens; binária, em lista ordenada, cerca de log2(n), arredondado para cima; tabela de dispersão (dicionário, conjunto) acha em tempo quase constante; ordenar custa n log n; laço dentro de laço, n ao quadrado.
- Trocar o algoritmo ganha de otimizar linha. Meça antes de otimizar.
- Entrada de fora nunca entra direto em SQL, comando ou página. Senha se guarda com hash próprio para senha, e segredo fica fora do código.
