# 1. Arquitetura geral

A AURA é **um único processo** no Windows. Quanto menos processos, menos memória parada e menos coisa para falhar. A exceção é o cérebro local, que abre à parte só enquanto pensa ([12](12-cerebro-local.md)).

```mermaid
flowchart LR
  mic[Microfone] --> ouvido[Aura.Voice<br/>nome, fala → texto]
  ouvido --> sessao[Aura.Core<br/>conversa]
  sessao --> intencao[Intenções<br/>regras PT e EN]
  intencao --> executor[Executor<br/>valida, permite, registra]
  sessao --> cerebro[Aura.Brain<br/>só o que as regras não entendem]
  cerebro --> executor
  executor --> ferramentas[Ferramentas<br/>computador, programas, arquivos, tela]
  sessao --> voz[Aura.Voice<br/>texto → fala]
  sessao --> tela[Tela<br/>rosto e painéis]
```

| Projeto | Responsabilidade | Conhece o Windows? |
|---|---|---|
| `src/Aura.Core` | Conversa, intenções, permissões, diagnóstico, banco local | Não |
| `src/Aura.Voice` | Nome "Aura", fala para texto, texto para fala | Não |
| `src/Aura.Brain` | Cérebro local: baixa, abre e fecha o motor, decide | Não |
| `src/Aura.App` | Microfone, alto-falante, sensores, janela, ícone | Sim |
| `ui/` | Rosto em 3D e painéis (HTML e WebGL locais) | Não |
| `tools/` | Geração dos sons e treino do nome; não vai para o usuário | Não |

Só `Aura.App` depende do Windows. Por isso quase tudo é testado sem um PC com Windows.

## Decisões

| Decisão | Motivo | O que foi descartado |
|---|---|---|
| .NET 10 (suporte longo) em um processo | Sensores, eventos, áudio e janela vêm prontos | Python + .NET: dois ambientes, mais disco e memória |
| WinForms + WebView2 | Menor que WPF; o WebView2 já vem no Windows 11 | Electron: mais de 200 MB só de navegador |
| Tela em WebGL local | O rosto são cerca de 50 mil partículas desenhadas na placa de vídeo, sem biblioteca externa nem modelo 3D. Em espera, 24 quadros por segundo; com a janela oculta, nenhum | Motores 3D |
| sherpa-onnx para ouvir e falar | Uma só biblioteca nativa para tudo | Whisper.cpp + Piper: duas, e pior em português (ver [07](07-voz.md)) |
| Regras antes de modelo de linguagem | Resposta imediata, previsível e sem ocupar a placa de vídeo | Mandar toda frase para um modelo |
| SQLite em arquivo único | Nada para instalar | Servidor de banco |

## Em espera

Ficam ativos só o microfone e o detector do nome. Fala, voz e sensores carregam no uso e saem da memória após minutos parados (`OnDemand`). Com a janela escondida, a tela é suspensa.

## Memória

| Situação | Memória | Onde foi medido |
|---|---|---|
| Só o detector do nome | 41 MB | Windows, máquina do GitHub |
| Conversa em português com a voz da internet | 218 MB: o inglês e a voz local só abrem se precisar | Idem |
| Português, inglês e voz carregados ao mesmo tempo | 713 MB, liberados após 3 minutos parada | Idem |

Falta medir com a janela aberta no seu PC. A tela usa o WebView2, que tem processos próprios.

## Tamanho em disco

| Parte | Tamanho |
|---|---|
| Aplicativo com o .NET incluído | 124 MB (eram 169 MB antes de retirar o que não é usado) |
| Entender português | 135 MB |
| Entender inglês | 136 MB |
| Voz (os dois idiomas) | 146 MB (eram 96 MB; o pacote novo não embola frases curtas) |
| **Total** | **cerca de 540 MB** |
| Cérebro local, opcional | 5,8 GB |

O aplicativo compactado para baixar tem cerca de 55 MB. Os modelos (343 MB de download) são baixados uma vez, na primeira abertura.
