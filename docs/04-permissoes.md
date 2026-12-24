# 4. Modelo de permissões

Uma tabela só decide tudo (`PermissionPolicy`), coberta por testes:

| Risco | Pedido por voz | Vindo do modelo de linguagem | Iniciativa da AURA |
|---|---|---|---|
| Só leitura | Permite | Permite | Permite |
| Reversível (tela, volume) | Permite | Permite | Nega |
| Internet | Permite, só nos sites declarados | Igual | Igual |
| Sensível (instalar, mover, fechar, enviar) | **Pergunta por voz** | **Pergunta por voz** | Nega |
| Proibido (dinheiro, comando livre, reparo destrutivo) | Nega | Nega | Nega |

## Regras que não têm exceção

- **Silêncio nunca autoriza.** Só um "sim" claro libera. Qualquer "não" na frase recusa, mesmo junto de um "sim".
- A pergunta diz exatamente o que vai acontecer: o quê, qual item, de onde vem.
- O modelo de linguagem, quando existir, só escolhe uma ferramenta da lista e preenche parâmetros. Não há ferramenta de "rodar comando".
- O risco está no código. Nem uma frase, nem um site, nem o modelo mudam isso.
- A AURA roda como usuário comum, sem privilégio de administrador.
- Pacotes baixados são conferidos por impressão digital (SHA-256) antes de abrir. Diferente do esperado, vai para o lixo.
- Senhas bancárias nunca são pedidas nem guardadas. Finanças será somente leitura.

Nesta versão nenhuma ferramenta é sensível. O mecanismo já existe e está testado, para que a primeira que precisar dele não tenha de inventá-lo.
