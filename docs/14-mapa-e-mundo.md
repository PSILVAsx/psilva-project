# 14. Mapa e mundo

Um globo que aparece quando você pede e some quando termina. Tudo por voz, de graça e sem cadastro.

## O que dizer

| Você diz | O que acontece |
|---|---|
| "Abre o mapa" ou "olho de Deus" | O globo visto do espaço, por satélite |
| "Onde fica Lisboa?" | Voa até o lugar |
| "Minha casa fica em Moema, São Paulo" | Guarda o seu ponto de partida, só no seu PC |
| "Tem farmácia perto de mim?" | Marca as mais próximas, numeradas |
| "Rota até o segundo", "quanto tempo leva até Campinas?" | Desenha o caminho de carro, com distância e tempo |
| "Modo satélite", "mostra as ruas", "aproxima", "afasta" | Muda a vista |
| "Vai chover amanhã?", "como está o tempo em Recife?" | Previsão |
| "Teve terremoto hoje?" | Os das últimas 24 horas, no globo |
| "Pesquisa sobre Marie Curie" | Lê a Wikipédia e responde; com o cérebro instalado, resume |
| "Fecha o mapa" | Fecha e devolve a memória |
| "Esquece onde eu moro" | Apaga o endereço |

## O que ele não faz

- **Não é ao vivo.** A imagem de satélite é uma montagem de 2024, em que cada ponto cobre 10 metros: dá para ver bairros, não pessoas nem carros.
- **Não localiza pessoas**, telefones nem veículos, e não abre câmeras. Isso fica fora de propósito.
- **Não sabe do trânsito**, nem se um lugar está aberto agora.
- O mapa é feito por voluntários: um comércio pode faltar.

## De onde vêm os dados

| Dado | Serviço | Regra de uso |
|---|---|---|
| Lugares | [Photon](https://github.com/komoot/photon), dados OpenStreetMap | Uso moderado; excesso é bloqueado |
| Rotas | [OSRM](https://github.com/Project-OSRM/osrm-backend/wiki/Api-usage-policy) | Uso moderado, identificado e com crédito |
| Ruas e prédios | [OpenFreeMap](https://openfreemap.org) | Livre, com crédito |
| Satélite | [Sentinel-2 cloudless, EOX](https://cloudless.eox.at/license-non-commercial) | Só uso não comercial, com crédito (CC BY-NC-SA 4.0) |
| Tempo | [Open-Meteo](https://open-meteo.com/en/terms) | Não comercial, menos de 10 mil consultas por dia |
| Terremotos | [USGS](https://earthquake.usgs.gov/earthquakes/feed/) | Público |
| Fatos | [Wikipédia](https://www.mediawiki.org/wiki/API:Etiquette) | CC BY-SA, com crédito |
| Desenho do globo | [MapLibre GL](https://github.com/maplibre/maplibre-gl-js) 6.23.1, guardado em `ui/mapa` | BSD de 3 cláusulas |

Se um dia a AURA for vendida, o satélite e a previsão do tempo precisam ser trocados ou pagos.

## Privacidade

- O endereço de casa fica no `config.json` do seu PC. Não vai para o cérebro, para o registro nem para o repositório.
- Para achar algo perto ou traçar uma rota, o ponto de partida precisa ir ao serviço de mapas. Para o tempo, vai arredondado em cerca de 1 km.
- Só os endereços da lista em `src/Aura.Core/World/Web.cs` e os dois das imagens do mapa podem ser acessados. Há intervalo de 1 segundo entre consultas ao mesmo serviço e as respostas valem 10 minutos.
- O cérebro que lê um texto da internet só pode falar. O formato não deixa um texto de fora virar ação.

## Peso

O globo ocupa 1,6 MB em disco e só é carregado no primeiro pedido. Ao fechar o mapa ou esconder a janela, ele sai da memória e da placa. As imagens guardadas usam até 32 MB de disco.

## O que foi pesquisado e recusado

| Opção | Por quê |
|---|---|
| Trocar C# por Rust ou Python | O tempo de resposta é do motor, que já é C++. Trocar a linguagem custaria refazer tudo sem acelerar as respostas |
| World Monitor, painel de situação mundial | Licença AGPL: copiar trechos obrigaria este projeto a adotá-la. Serviu de ideia |
| Overpass, para lugares próximos | Os mantenedores pedem para não usar como motor de aplicativos |
| Nominatim | O Photon já resolve, com regras mais simples |
| Google Maps e Street View | Pedem chave e cartão |
