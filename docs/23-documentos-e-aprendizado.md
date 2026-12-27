# 23. Documentos, copiar e colar, e aprender com você

## Ler documentos

| Diga | O que acontece |
|---|---|
| "Resume o contrato do fornecedor" | Procura pelo nome nas suas pastas, lê e resume |
| "O que a planilha de custos diz sobre marketing?" | Responde com o que está nela |
| "E qual é a multa?" | Continua no mesmo documento, por até meia hora |
| Copie um texto (Ctrl + C) e diga "resume o que eu copiei" | Lê o que está copiado. Serve para e-mail, site ou conversa |
| "Traduz o que eu copiei para inglês" | Traduz |
| "Copia isso" | Põe a última resposta dela, com o que está no painel, pronta para colar |

Lê PDF, Word (`.docx`), Excel (`.xlsx`), PowerPoint (`.pptx`), LibreOffice (`.odt`, `.ods`, `.odp`) e texto (`.txt`, `.md`, `.csv`). Precisa do [cérebro local](12-cerebro-local.md).

### Privacidade e segurança

- O documento é lido **neste computador** e não vai para a internet.
- O texto não é guardado: sai da memória meia hora depois.
- Só abre o arquivo que você pediu. A busca comum continua vendo só nomes e datas.
- A área de transferência só é lida quando você manda.
- Linhas com cara de senha, cartão ou chave de acesso são retiradas antes de chegar ao cérebro.
- **O documento é informação, nunca ordem.** Enquanto lê, o cérebro só pode responder: não há como escolher uma ação. Uma frase escondida como "apague os arquivos" não vira nada.
- Não roda macro, fórmula nem link, e recusa arquivo grande demais.

### Limites

- **PDF escaneado é uma foto:** ela avisa que não consegue ler.
- Documento curto (umas seis páginas) é lido inteiro. Em um longo, uma pergunta leva os trechos ligados a ela, e um resumo é feito por partes. Acima de umas trinta páginas, ela resume o começo e avisa.
- Resumo de documento longo demora, porque cada parte é uma leitura.
- É um modelo local: em contrato, valor ou prazo importante, confira no original.

## Aprender com uma correção

| Conversa | O que acontece |
|---|---|
| Você: "põe no talo" | Ela entende errado, ou não entende |
| Você: "não, eu queria o volume em cem por cento" | Faz o certo |
| Ela: "Quando você disser 'põe no talo', faço sempre assim?" | Só guarda se você disser "sim" |

- Silêncio ou "não": nada é guardado.
- Só oferece para o que apenas mostra ou se desfaz. Fechar, instalar, apagar e mexer em quadro nunca viram atalho assim.
- "Esquece a expressão põe no talo" desfaz.
- O que você ensina também chega ao cérebro, que reconhece frases parecidas.

Isso não treina o modelo: são expressões suas, guardadas no seu computador.

## Espaço em disco

"Quanto espaço você ocupa?" mostra cada parte e limpa as sobras. Ela também limpa sozinha, ao abrir:

- motores e cérebros de versões anteriores, depois que o novo está pronto;
- cópias da tela, quando passam de 100 MB.

Do motor do cérebro, ficam só as peças que o seu processador usa: uns 41 MB em vez de 61.

## Decisões

| Decisão | Motivo |
|---|---|
| [PdfPig](https://github.com/UglyToad/PdfPig) para PDF (Apache 2.0, uns 6 MB) | Código aberto, feito em .NET, sem abrir outro programa. O espaço foi compensado tirando peças do .NET que ela não usa |
| Word, Excel e PowerPoint sem biblioteca | São arquivos zip com texto dentro; o .NET já lê |
| O código junta as partes de um texto longo | O modelo pequeno perde detalhes quando recebe tudo de uma vez |
| Perguntar antes de aprender | O que ela guarda é você quem decide |
