---
name: dados
description: SQL, planilhas e fórmulas do Excel
quando: sql, consulta so, uma consulta, numa consulta, tabela no banco, join*, select, consulta sql, banco de dados, excel, planilha*, formula*, procv, procx, tabela dinamica, celula*, google sheets, somase*
tambem: filtro, coluna*, grafico, duplicad*, access, csv, porcentagem na planilha, banco relacional, indice da tabela, power bi
---
- SQL: INNER JOIN só traz o que casa dos dois lados; LEFT JOIN mantém tudo da tabela da esquerda, com nulo onde não há par. Filtro sobre a tabela da direita no WHERE desfaz o LEFT; ponha no ON. Quem não tem par: LEFT JOIN com IS NULL. WHERE filtra linhas, HAVING filtra grupos. Compare nulo com IS NULL. Valores repetidos: SELECT campo, COUNT(*) com GROUP BY campo HAVING COUNT(*) > 1.
- Total por mês, por pessoa ou por qualquer grupo: SELECT com SUM ou COUNT e GROUP BY no campo do grupo; no mês, agrupe por ano e mês juntos. Quem pede uma consulta quer o comando pronto, com nomes de exemplo.
- Linhas repetidas depois de um JOIN: a chave se repete num dos lados. Ache a chave repetida e resuma esse lado antes de juntar; DISTINCT só esconde.
- UPDATE e DELETE: rode antes um SELECT com o mesmo WHERE.
- Excel em português: PROCX(o que procuro; coluna onde procuro; coluna que devolve; "não achou") busca em qualquer direção, nesta ordem (Microsoft 365 e 2021 em diante); PROCV só acha à direita da coluna procurada; ÍNDICE com CORRESP serve em qualquer versão. Use correspondência exata. SOMASES soma por critério; SEERRO trata a falta. Contar quantos têm um valor: =CONT.SE(C:C;"atrasado"); com mais de um critério, CONT.SES.
- Dê a fórmula inteira com células de exemplo, em points, com ponto e vírgula. Cifrão trava a referência ao copiar.
- Cor que muda sozinha: Página Inicial, Formatação Condicional, Nova Regra, com fórmula, escolhendo a cor. Data vencida: =E(A2<>"";A2<HOJE()).
- Somar por mês numa coluna de datas: SOMASES com dois limites, ">="&DATA(2026;3;1) e "<"&DATA(2026;4;1); o nome do mês só casa se estiver escrito.
- Muitos dados para resumir: tabela dinâmica antes de fórmula.
