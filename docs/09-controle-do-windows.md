# 9. Controle do Windows

Som, mídia, programas, janelas, arquivos, configurações e instalação, por voz. Código em `src/Aura.Core/Desktop` (regras, sem Windows) e `src/Aura.App/WindowsDesktop.cs` e `WindowsMedia.cs` (Windows).

## Como um pedido vira ação

```mermaid
flowchart LR
  a["Abre o Spotify"] --> b[Regra<br/>programs.open]
  b --> c[Executor<br/>valida e aplica a permissão]
  c --> d[Lista do menu Iniciar]
  d --> e[Comparador de nomes]
  e -- um claro --> f[Abre]
  e -- parecidos --> g[Pergunta qual]
  e -- nenhum --> h[Diz que não achou]
```

A fala nunca vira comando, caminho ou parâmetro. Ela só escolhe um item de uma lista que veio do Windows ou de uma lista fechada no código.

## Decisões

| Assunto | Decisão | Motivo |
|---|---|---|
| Volume | Volume geral do aparelho padrão | É o que a tecla de volume faz |
| Mídia | Controles de mídia do Windows, chamados direto | Sabe se está tocando, então "pausa" não vira "toca". O pacote oficial para .NET somaria uns 25 MB |
| Depois de pausar ou trocar | Só um som curto, sem falar | Falar por cima da música atrapalha |
| Programas | Só o que está no menu Iniciar, clássico ou da Loja | Lista confiável, com os nomes que você vê |
| Nome mal ouvido | Compara pelo som aproximado, não pela grafia | "Discorde" é o Discord. Na dúvida, ela diz que não achou em vez de arriscar |
| Mouse e teclado | Nunca são simulados. Ela fala direto com o Windows | Pedido seu em 27/12/2026: nada de cursor andando nem digitação aparecendo. Um teste procura essas chamadas no código e recusa |
| Janelas | Fechar pergunta; minimizar e maximizar, não | Fechar pode perder trabalho |
| Arquivos | Procura na hora, por nome, tipo e data, nas pastas pessoais | Sem índice, não gasta disco nem processador em segundo plano. O conteúdo só é lido quando você pede ([23](23-documentos-e-aprendizado.md)) |
| Abrir arquivo | Só tipos que mostram conteúdo | Um script chamado "gastos" não roda por engano |
| Instalar | WinGet, só o repositório oficial. O código do instalador é conferido pelo próprio WinGet | Nada é baixado de site achado na hora |

## Instalação, passo a passo

1. O nome ouvido é comparado com programas conhecidos só para corrigir a grafia.
2. Busca no repositório oficial do WinGet.
3. Consulta publicador e endereço do instalador. Se faltar um dos dois, recusa.
4. Lê em voz alta nome, publicador, origem e avisa que confirmar aceita a licença. Na tela aparece também o identificador do pacote.
5. Só um "sim" claro instala, e instala aquele identificador. Silêncio é não.
6. "Aura, cancela" interrompe. Se o instalador já tiver começado a copiar arquivos, pode sobrar algo.

## Medições

**Nomes de programas.** Quatro vozes sintéticas pediram até 45 programas, muitos com pronúncia bem abrasileirada, o caso difícil. O computador simulado tinha cerca de 100 programas:

| | Sem dica | Com dica |
|---|---|---|
| Programa certo | 96 de 133 | 100 de 133 |
| **Programa errado** | **0** | **0** |
| Não achou ou não entendeu | 37 | 33 |

Os mais comuns (Chrome, Spotify, Word, Excel, WhatsApp, Discord, Steam) acertam. Os que mais falham são siglas e nomes curtos: OBS, VLC, Zoom. Para um nome que ela sempre erra, ensine: "quando eu disser *jogo*, abre o Minecraft".

**Regras.** São interpretadas, não compiladas: a primeira frase caiu de 0,9 s para 1 ms, com 17 MB a menos de memória. Cada frase leva 0,3 ms.

## Prova em Windows

A cada envio, uma máquina com Windows Server 2025 do GitHub roda `Aura.exe --selftest prova --modelos --controle --instalar`. Cada passo parte da frase escrita, passa pelas mesmas regras e permissões da conversa e confere no Windows se aconteceu (`ControlTest.cs`).

| Passo | Resultado |
|---|---|
| Ler o menu Iniciar | 126 programas em 97 ms |
| Abrir, minimizar, trazer de volta e maximizar o Bloco de Notas | Conferido na janela |
| Fechar o Bloco de Notas | Com "não" continuou aberto; com "sim" fechou |
| Procurar um arquivo em Documentos | Achou em 128 ms |
| Abrir as configurações de som | Abriu |
| Consultar o WinGet e responder "não" | Leu nome, publicador e origem em 4,4 s; não instalou |
| Consultar o WinGet e responder "sim" | Instalou em 6,0 s; o WinGet confirma |
| Controlar uma página tocando som | Leu o título, pausou, continuou e passou para a próxima. Pedir "pausa" duas vezes não volta a tocar |
| Mudar o volume | **Não provado**: a máquina não tem aparelho de som |

Essa máquina também não tem microfone. Falta provar no seu PC: a sua voz dizendo os pedidos, o volume e a mídia dos programas que você usa.

## O que ainda não faz

Mover, renomear, apagar, desinstalar, atualizar programas, abrir sites. Sites entram na fase 5; os demais precisam de regras próprias de confirmação.
