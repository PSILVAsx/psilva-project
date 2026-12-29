# 2. Comunicação entre módulos

Dentro do processo, os módulos se falam por interfaces de C#: não há rede, porta aberta nem serviço.

| Interface | Quem usa | Quem implementa |
|---|---|---|
| `IEars` | Conversa | `Ears` (espera o nome, transcreve) |
| `IVoice` | Conversa | `Mouth` (fala, toca efeitos) |
| `IIntentInterpreter` | Conversa | `IntentRouter`; no futuro, também o modelo local |
| `ITool` | Executor | Cada ferramenta |
| `ISystemProbe` | Ferramentas do computador | `WindowsProbe` |
| `IVolumeControl`, `IMediaControl`, `IWindowControl`, `IOpener` | Ferramentas de controle | `WindowsVolume`, `WindowsMedia`, `WindowsWindows`, `Explorer` |
| `IProgramCatalog` | Abrir programas; dicas da escuta | `StartMenu` |
| `IPackageManager` | Instalação | `WinGet` |
| `IDisplay`, `IShell` | Conversa e ferramentas | `AuraWindow` |
| `IMicrophone`, `ISpeaker` | Voz | `WasapiMicrophone`, `WasapiSpeaker` |

`Composition` monta tudo e é o único lugar que conhece todas as peças.

## Aplicativo → tela

A tela recebe mensagens JSON e só desenha. Ela não executa nada no computador, não acessa a internet (bloqueada pela política da página) e nunca recebe HTML pronto.

| `type` | Campos | Efeito |
|---|---|---|
| `state` | `state` | Postura do rosto: `standby`, `activating`, `listening`, `thinking`, `executing`, `confirming`, `speaking`, `error` |
| `level` | `value` de 0 a 1 | A onda da voz segue o som |
| `caption` | `who`, `text`, `durationMs` | Legenda. Com `who: notice` (falha, download), aparece mesmo com as legendas desligadas |
| `panel` | `panel` | Cria ou atualiza um painel |
| `removePanel` | `id` | Tira um painel |
| `controls` | `muted` | A conversa está pronta; mostra os botões e se o microfone está desligado |
| `ear` | `value` | Volume do microfone em espera, no anel do botão de falar |
| `clear` | | Volta a ser só o rosto |
| `mode` | `full`, `window`, `compact` | Tamanho |
| `captions` | `on` | Liga ou desliga as legendas. Começam desligadas: a conversa é só por voz |

Da tela para o aplicativo há só `{"type":"ready"}` e `{"press":"nome"}`, um botão. O aplicativo aceita apenas os nomes de uma lista fechada (`AuraWindow.Buttons`), e as frases dos pedidos prontos estão nele, não na página.

## Ciclo da conversa

1. Espera: só o detector do nome.
2. "Aura": som de ativação, escuta aberta.
3. Fim da fala após um silêncio que depende da frase: 0,4 s em pedido conhecido ou pergunta inteira, 0,8 s no resto, 1,4 s se ela parou no meio ("marca uma reunião com a").
4. Texto → intenção → executor → resultado.
5. Resposta falada e, se houver dado, um painel novo na tela.
6. Escuta por mais 5 s sem exigir o nome de novo. Silêncio volta à espera.

Chamar "Aura" durante a fala interrompe a fala. Durante uma tarefa, "Aura, cancela" para a tarefa.
