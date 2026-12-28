---
name: dados
description: SQL, planilhas e fórmulas do Excel
quando: sql, join*, select, consulta sql, banco de dados, excel, planilha*, formula*, procv, procx, tabela dinamica, celula*, google sheets, somase*
tambem: filtro, coluna*, grafico, duplicad*, access, csv, porcentagem na planilha, banco relacional, indice da tabela, power bi
---
- SQL: INNER JOIN só traz o que casa dos dois lados; LEFT JOIN mantém tudo da tabela da esquerda, com nulo onde não há par. Filtro sobre a tabela da direita no WHERE desfaz o LEFT; ponha no ON. Quem não tem par: LEFT JOIN com IS NULL. WHERE filtra linhas, HAVING filtra grupos. Compare nulo com IS NULL.
- UPDATE e DELETE: rode antes um SELECT com o mesmo WHERE.
- Excel em português: PROCX busca em qualquer direção (Microsoft 365 e 2021 em diante); PROCV só acha à direita da coluna procurada; ÍNDICE com CORRESP serve em qualquer versão. Use correspondência exata. SOMASES e CONT.SES somam e contam por critério; SEERRO trata a falta.
- Dê a fórmula inteira com células de exemplo, em points, com ponto e vírgula. Cifrão trava a referência ao copiar.
- Muitos dados para resumir: tabela dinâmica antes de fórmula.
