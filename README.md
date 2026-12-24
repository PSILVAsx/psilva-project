# AURA

Assistente pessoal por voz para Windows. Roda no seu computador, sem nuvem e sem custo.

A tela começa vazia: só um rosto feito de luz, que pisca, olha em volta e fala mexendo a boca. Conforme você pergunta, os painéis nascem ao lado dele. Tudo por voz.

## Situação

Primeira fase pronta para teste: ouvir o nome, conversar em português e inglês e cuidar do computador. O que vem depois está no [roteiro](docs/08-roteiro.md).

## Instalar

1. Entre no GitHub, abra a [verificação mais recente](https://github.com/PSILVAsx/psilva-project/actions/workflows/windows.yml) com sinal verde e baixe **AURA**, no fim da página, em *Artifacts* (55 MB). Extraia em uma pasta sua, por exemplo `C:\Aura`.
2. Abra `Aura.exe`. O Windows pode avisar que o programa não é reconhecido, porque ele não tem assinatura digital paga.
3. Aceite baixar a escuta e a voz (299 MB, uma única vez).

Precisa de Windows 10 ou 11 de 64 bits, microfone e cerca de 500 MB livres.

Para ela abrir junto com o Windows: botão direito no ícone azul ao lado do relógio, "Iniciar com o Windows".

## O que dizer

Comece com **"Aura"**. Depois da resposta ela continua ouvindo por alguns segundos, sem repetir o nome.

| Você diz | Ela faz |
|---|---|
| "Como está o computador?" | Processador, memória, vídeo |
| "Como está a temperatura?" | Temperaturas e ventoinhas |
| "Quais processos pesam mais?" | Quem usa mais memória |
| "Como estão os discos?" | Espaço e saúde |
| "Houve algum erro no Windows?" | Erros dos últimos sete dias |
| "Faça um diagnóstico completo" | Junta tudo e aconselha |
| "Quando eu disser *raio x*, entenda *diagnóstico completo*" | Aprende a expressão |
| "Fecha o painel de discos", "Limpa a tela" | Tira da tela |
| "Fica pequena", "Tela cheia", "Se esconde" | Muda a janela |
| "Liga as legendas" | Mostra por escrito o que foi dito |
| "Cancela" | Para tudo |

Em inglês também: "Aura, how is my computer?"

## Privacidade

O áudio nunca é gravado nem sai do computador. A internet só é usada para baixar os modelos na primeira vez. Tudo o que ela guarda fica em `%LOCALAPPDATA%\Aura`.

## Para quem desenvolve

Precisa do .NET 10.

```bash
dotnet test tests/Aura.Core.Tests
```

```bash
dotnet test tests/Aura.Voice.Tests
```

```bash
dotnet publish src/Aura.App -c Release -r win-x64 --self-contained -o publicar
```

`Aura.exe --selftest pasta --modelos` verifica cada peça em um PC e grava um relatório.

| Documento | |
|---|---|
| [Arquitetura](docs/01-arquitetura.md) | [Armazenamento](docs/05-armazenamento.md) |
| [Comunicação](docs/02-comunicacao.md) | [Monitoramento](docs/06-monitoramento.md) |
| [Contratos](docs/03-contratos.md) | [Voz e nome](docs/07-voz.md) |
| [Permissões](docs/04-permissoes.md) | [Roteiro](docs/08-roteiro.md) |

Licenças do que ela usa: [TERCEIROS.md](TERCEIROS.md).
