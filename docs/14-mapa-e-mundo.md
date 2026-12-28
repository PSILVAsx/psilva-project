# 14. Mapa e mundo

Um globo que aparece quando você pede e some quando termina. Tudo por voz, de graça e sem cadastro; só as câmeras dentro da tela pedem uma chave gratuita.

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
| "Mostra as câmeras de Copacabana", "abre a segunda", "fecha a câmera" | Voa até lá e mostra uma câmera pública ao vivo |
| "Conecta as câmeras" | Abre a janela da chave gratuita do YouTube |
| "Pesquisa sobre Marie Curie" | Lê a Wikipédia e responde; com o cérebro instalado, resume |
| "Fecha o mapa" | Fecha e devolve a memória |
| "Esquece onde eu moro" | Apaga o endereço |

## O que ele não faz

- **Não é ao vivo.** A imagem de satélite é uma montagem de 2024, em que cada ponto cobre 10 metros: dá para ver bairros, não pessoas nem carros.
- **Não localiza pessoas**, telefones nem veículos. Isso fica fora de propósito.
- **Não abre câmera privada** nem exposta por falha de segurança. Só mostra o que o próprio dono transmite no YouTube.
- **Não sabe do trânsito**, nem se um lugar está aberto agora.
- O mapa é feito por voluntários: um comércio pode faltar.

## Câmeras públicas

- **Sem chave:** ela abre no navegador as transmissões ao vivo do lugar.
- **Com a chave gratuita:** a câmera aparece ao lado do mapa, no tocador oficial, sem som no início. São [100 buscas por dia](https://developers.google.com/youtube/v3/determine_quota_cost); a mesma busca em 10 minutos não conta de novo.
- O título e o canal são os do YouTube. Ela não tem como conferir se a câmera está mesmo naquele lugar.
- O endereço de casa não vai para o YouTube: no lugar da rua, vai só a cidade.
- Ao esconder a janela ou passar para o pop-up, o vídeo fecha: tocar escondido é [proibido pelo YouTube](https://developers.google.com/youtube/terms/required-minimum-functionality) e gastaria à toa. O tocador nunca fica menor que 200 x 200 nem com algo por cima.
- A chave fica no cofre do Windows e vai só no cabeçalho, só para o Google. "Desconecta as câmeras" apaga.
- **Testado com respostas e vídeo simulados.** Falta provar com uma chave e no Windows.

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
| Câmeras | [YouTube Data API](https://developers.google.com/youtube/v3/docs/search/list) e tocador oficial | Grátis, com chave da pessoa |
| Desenho do globo | [MapLibre GL](https://github.com/maplibre/maplibre-gl-js) 6.23.1, guardado em `ui/mapa` | BSD de 3 cláusulas |

Se um dia a AURA for vendida, o satélite e a previsão do tempo precisam ser trocados ou pagos.

## Privacidade

- O endereço de casa fica no `config.json` do seu PC. Não vai para o cérebro, para o registro nem para o repositório.
- Para achar algo perto ou traçar uma rota, o ponto de partida precisa ir ao serviço de mapas. Para o tempo, vai arredondado em cerca de 1 km.
- Só os endereços da lista em `src/Aura.Core/World/Web.cs` e os dois das imagens do mapa, mais a busca e o tocador do YouTube, podem ser acessados. Há intervalo de 1 segundo entre consultas ao mesmo serviço e as respostas valem 10 minutos.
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
| [Windy Webcams](https://api.windy.com/webcams/docs) | No plano grátis, só imagem parada e pequena |
| Google Maps e Street View | Pedem chave e cartão |
