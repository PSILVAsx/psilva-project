# Componentes de terceiros

| Componente | Uso | Licença |
|---|---|---|
| [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) 1.13.8 | Fala para texto, texto para fala | Apache 2.0; embute espeak-ng (GPL 3.0) |
| [ONNX Runtime](https://github.com/microsoft/onnxruntime) | Executa os modelos | MIT |
| [NVIDIA Parakeet TDT 110M](https://huggingface.co/nvidia/parakeet-tdt_ctc-110m) | Entender inglês | CC BY 4.0 |
| NVIDIA FastConformer Hybrid Large, português | Entender português | CC BY 4.0 nos modelos irmãos de outros idiomas; falta confirmar na página do modelo português |
| Supertonic 3 | Voz | Modelo OpenRAIL-M; código MIT |
| [Silero VAD](https://github.com/snakers4/silero-vad) | Percebe se alguém fala | MIT |
| Modelos de som do [openWakeWord](https://github.com/dscripka/openWakeWord) | Base do detector do nome | Tratados como CC BY-NC-SA 4.0: **uso não comercial** |
| [PdfPig](https://github.com/UglyToad/PdfPig) | Ler o texto de PDF | Apache 2.0 |
| [Ical.Net](https://github.com/ical-org/ical.net) e [NodaTime](https://github.com/nodatime/nodatime) | Entender a agenda | MIT; Apache 2.0 |
| [MailKitLite e MimeKitLite](https://github.com/jstedfast/MailKit) | Ler o Gmail | MIT |
| [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) | Sensores | MPL 2.0 |
| [NAudio](https://github.com/naudio/NAudio) | Microfone e alto-falante | MIT |
| Microsoft Edge WebView2 | Janela | Licença Microsoft |
| [llama.cpp](https://github.com/ggml-org/llama.cpp) | Motor do cérebro local, baixado à parte | MIT |
| [Qwen3.5 9B](https://huggingface.co/Qwen/Qwen3.5-9B), convertido por Unsloth | Modelo do cérebro local, baixado à parte | Apache 2.0 |
| [Azure Speech](https://azure.microsoft.com/pricing/details/speech/), voz William | Fala pela internet, opcional, com a conta da pessoa | Termos da Microsoft |
| SQLite, Microsoft.Data.Sqlite | Banco local | Domínio público; MIT |
| SharpZipLib | Extrai os modelos | MIT |
| Malha de cabeça do [MakeHuman](https://static.makehumancommunity.org/) e "Face Units" de Mika Suominen | O rosto da tela, com ajustes próprios | CC0 (domínio público) |
| Geologica | Letra da interface | OFL 1.1 |
| Google FLEURS (português) | Só para treinar e medir; não acompanha o aplicativo | CC BY 4.0 |
| Vozes [Piper](https://github.com/rhasspy/piper) | Só para treinar; não acompanham o aplicativo | Variam por voz; algumas CC BY-NC-SA 4.0 |

Pelas licenças acima, a AURA serve para **uso pessoal**. Vender ou distribuir comercialmente exige trocar a base do detector do nome e rever a parte GPL.

Os sons de ativação e inicialização foram sintetizados por código próprio (`tools/Aura.SoundForge`), sem amostras de terceiros.
