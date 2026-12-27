# Primeiro teste no seu PC

Reserve uns 40 minutos; a maior parte é download. Você precisa de microfone, caixa de som e 12 GB livres no disco onde puser a Aura. Desses, uns 6 ficam ocupados; o resto é folga que ela exige para o Windows.

## 1. Instalar

1. Baixe **AURA** pela página de [instalação](../README.md#instalar), estando conectado ao GitHub.
2. Clique com o botão direito no arquivo baixado, **Extrair tudo**. Crie uma pasta `Aura` em **Documentos** ou em outro disco, como `D:\aura`, e escolha ela. Em outro disco, tudo fica lá, inclusive o cérebro. Não abra de dentro do ZIP.
3. Abra `Aura.exe` nessa pasta. Se o Windows disser "O Windows protegeu o computador", clique em **Mais informações** e **Executar assim mesmo**. Isso aparece porque o programa não tem assinatura digital paga.
4. Clique em **Baixar agora**: são 343 MB, da escuta e da voz.
5. Espere ela dizer "Estou pronto".

## 2. Primeira conversa

Fale normalmente, a uns 50 centímetros do microfone. Só a primeira frase precisa do nome.

| Diga | Deve acontecer |
|---|---|
| "Aura, como está o computador?" | Ela fala o estado e um painel aparece |
| "Volume em trinta" | O volume muda |
| "Abre a calculadora" | A calculadora abre |
| "Fecha a calculadora" | Ela **pergunta** antes; diga "sim" |
| "Limpa a tela" | Sobra só o rosto |
| "Vira pop-up" | Fica pequena no canto, com botões |

Se ela não responder ao nome, mexa o mouse sobre a janela e clique no **microfone azul**: vale como dizer "Aura". Se nem assim ela ouvir, abra o menu (três linhas) e **Testar microfones...**: fale e escolha o que se mexer.

## 3. Cérebro

Diga **"Aura, baixa o cérebro"** e confirme. São 5,8 GB, e o andamento aparece na tela. Quando terminar:

| Diga | Deve acontecer |
|---|---|
| "Aura, por que meu computador está lento?" | "Vou verificar", os painéis e uma conclusão |
| "E o que pesa mais depois do primeiro?" | Responde sem perder o assunto |
| "Meu time estoura a sprint toda vez, o que eu faço?" | Um conselho |
| "Me lembra de beber água daqui a dois minutos" | Avisa na hora |
| "Resume o meu dia" | Lembretes e notícias |
| "Começa a ata", fale umas frases, "Aura, encerra a ata" | Um resumo e um arquivo na pasta `Atas` |
| Copie um texto e diga "Aura, resume o que eu copiei" | Um resumo |
| "Resume o documento" e uma palavra do nome de um PDF seu | Acha, lê e resume |
| "Quanto espaço você ocupa?" | Cada parte, em gigabytes |
| "Modo foco por cinco minutos" | Avisa no fim |

## 4. Medir

1. Feche jogos e vídeos.
2. Clique com o botão direito no ícone azul ao lado do relógio, **Medir neste PC...**, e em **Começar**.
3. Siga as frases que aparecerem. Leva uns três minutos.
4. No fim, leia o relatório e clique em **Copiar relatório**. Cole na conversa.

O relatório tem as peças do computador, tempos, memória, o que ela entendeu das três frases do teste e as últimas linhas do registro. O nome de usuário do Windows é trocado antes. Ele não leva suas memórias, lembretes nem as respostas do cérebro, e não é enviado a lugar nenhum: só sai se você copiar.

## 5. Jogo aberto

Com o cérebro instalado, abra um jogo em tela cheia e jogue alguns minutos. Ela deve sair da placa de vídeo sozinha. Conte se notou queda de quadros.

## O que contar

- O relatório copiado.
- Qual frase ela não entendeu, e o que fez no lugar.
- O que pareceu lento ou esquisito, inclusive na voz.

## Se algo der errado

| Problema | O que fazer |
|---|---|
| Não ouve | Menu, **Testar microfones...**. Se nenhuma barra se mexer, use o botão dessa janela que abre a permissão do Windows |
| "Posso liberar a pasta?" | Ela foi criada como administrador. Clique em **Liberar a pasta** e em **Sim** na janela do Windows |
| "Acesso negado à pasta de destino" ao extrair | A raiz do disco pede permissão de administrador. Cancele e extraia dentro de **Documentos**. O tamanho que o aviso mostra é o do disco, não o da Aura |
| Não abre | Copie o texto do aviso. O registro é o `aura.log`, na [pasta de dados](05-armazenamento.md) |
| Quer parar | O **X** da janela encerra. **Desativar**, no menu, também impede que ela abra com o Windows |
| Quer remover tudo | Desative, apague a pasta `Aura` que você criou e a [pasta de dados](05-armazenamento.md) (ela também tem suas memórias e lembretes) |
