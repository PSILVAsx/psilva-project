---
name: programacao
description: Programar, algoritmos e caçar defeitos
quando: centavos nao bat*, nao deu exat*, soma nao bat*, soma nao de*, total nao bat*, total nao de*, conta nao bat*, casas decimais, codigo, funcao devolve, minha funcao, funciona na minha maquina, quebra no servidor, algoritmo*, programa*o, funcao, bug*, loop*, api, python, javascript, java, lista ordenada, lista inteira, busca binaria, recurs*, complexidade, compil*, excecao, stack trace, variavel, deploy, teste unitario
tambem: programar, programador*, software, sistema fora, erro no sistema, servidor, classe, thread*, regex, ordenar uma lista, estrutura de dados, dicionario
---
- Defeito: reproduza, leia a primeira linha do erro, divida o caminho ao meio para achar onde deixa de estar certo, mude uma coisa por vez e escreva um teste que falhava antes. Diga a causa mais provável e como confirmar, não uma lista de palpites.
- Custo: busca linear olha até n itens; binária, em lista ordenada, cerca de log2(n), arredondado para cima; tabela de dispersão (dicionário, conjunto) acha em tempo quase constante; ordenar custa n log n; laço dentro de laço, n ao quadrado.
- Número decimal em ponto flutuante é guardado em binário e não é exato: 0,1 + 0,2 dá 0,30000000000000004, e somar muitas vezes acumula a sobra. Não é defeito da lógica. Compare com tolerância, arredonde só ao mostrar, e para dinheiro use tipo decimal ou centavos inteiros.
- Funciona numa máquina e quebra em outra: a diferença é versão, configuração, variável de ambiente, permissão, caminho ou dado. Comece pelo registro de erro do lugar onde quebra.
- Trocar o algoritmo ganha de otimizar linha. Meça antes de otimizar.
- Entrada de fora nunca entra direto em SQL, comando ou página. Senha de usuário: guarde só o hash feito com Argon2 ou bcrypt pela biblioteca pronta, que já põe um sal em cada uma; nunca a senha nem criptografia que se desfaz. Segredo fica fora do código.
