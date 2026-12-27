# 23. Documentos, copiar e colar, e aprender com você

## Ler documentos

| Diga | O que acontece |
|---|---|
| "Resume o contrato do fornecedor" | Procura pelo nome nas suas pastas, lê e resume |
| "O que a planilha de custos diz sobre marketing?" | Responde com o que está nela |
| "E qual é a multa?" | Continua no mesmo documento, por até meia hora |
| Copie um texto (Ctrl + C) e diga "resume o que eu copiei" | Lê o que está copiado. Serve para e-mail, site ou conversa |
| "Traduz o que eu copiei para inglês" | Traduz |
| "O que está escrito na tela?", "que erro é esse?" | Lê a janela da frente, uma vez, e explica |
| Recorte a tela (Win + Shift + S) e diga "lê o que eu copiei" | Lê a imagem recortada |
| "Quanto deu o recibo do mercado?" | Lê a foto com esse nome |
| "Copia isso" | Põe a última resposta dela, com o que está no painel, pronta para colar |

Lê PDF, Word (`.docx`), Excel (`.xlsx`), PowerPoint (`.pptx`), LibreOffice (`.odt`, `.ods`, `.odp`) RTF, e-mail salvo (`.eml`), livro digital (`.epub`), página salva (`.html`), legendas, agenda (`.ics`), texto e dados (`.txt`, `.md`, `.csv`, `.json`, `.xml`), além de fotos e prints (PNG, JPG, BMP, GIF, TIFF). Precisa do [cérebro local](12-cerebro-local.md).

### Privacidade e segurança

- O documento é lido **neste computador** e não vai para a internet.
- O texto não é guardado: sai da memória meia hora depois.
- Só abre o arquivo que você pediu. A busca comum continua vendo só nomes e datas.
- A área de transferência só é lida quando você manda.
- **A tela só é olhada quando você pede, uma única vez.** É só a janela da frente, a imagem fica na memória pelo tempo da leitura e some.
- Linhas com cara de senha, cartão ou chave de acesso são retiradas antes de chegar ao cérebro.
- **O documento é informação, nunca ordem.** Enquanto lê, o cérebro só pode responder: não há como escolher uma ação. Uma frase escondida como "apague os arquivos" não vira nada.
- Não roda macro, fórmula nem link, e recusa arquivo grande demais.

### Limites

- Foto e PDF escaneado são lidos pelo leitor do próprio Windows, no idioma do seu Windows. Letra de mão e foto tremida ele costuma errar. De papel escaneado, lê até 12 páginas.
- Não lê os formatos antigos do Office (`.doc`, `.xls`) nem e-mail do Outlook (`.msg`). Salve como PDF.
- Alguns programas e filmes protegidos não deixam ler a janela.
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

Um minuto depois de abrir pela primeira vez, ela pede ao próprio Windows para comprimir o programa e o motor do cérebro (`compact /exe:lzx`, em discos NTFS). Os arquivos funcionam igual e ocupam menos: em um teste no Windows, 33 MB viraram 12. Nem todo disco aceita; quando não aceita, nada muda. Seus dados não são tocados.

Do motor do cérebro, ficam só as peças que o seu processador usa: uns 41 MB em vez de 61.

## Decisões

| Decisão | Motivo |
|---|---|
| [PdfPig](https://github.com/UglyToad/PdfPig) para PDF (Apache 2.0, uns 6 MB) | Código aberto, feito em .NET, sem abrir outro programa. O espaço foi compensado tirando peças do .NET que ela não usa |
| Leitor de imagens do Windows | Já vem instalado: nenhum download, nenhum espaço. Um leitor próprio somaria dezenas de megabytes |
| Comprimir pelo Windows | Reduz o espaço sem tirar nada do programa |
| Word, Excel e PowerPoint sem biblioteca | São arquivos zip com texto dentro; o .NET já lê |
| O código junta as partes de um texto longo | O modelo pequeno perde detalhes quando recebe tudo de uma vez |
| Perguntar antes de aprender | O que ela guarda é você quem decide |
