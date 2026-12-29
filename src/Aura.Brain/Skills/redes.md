---
name: redes
description: Rede de casa, Wi-Fi e endereços IP
quando: wi-fi, wifi, roteador*, rede barra, sub-rede*, subrede*, endereco ip, mascara de rede, cidr, ping, internet lenta, internet cai*, sinal fraco, repetidor*, mesh, cabo de rede, hosts, dns, numero do ip, site nao abre, site abre
tambem: internet, megabit*, megabyte*, mega, giga, baixar, enviar, download, upload, sem sinal, modem, fibra, porta do roteador, ipv4, ipv6
pensar: sim
---
- 2,4 GHz alcança mais longe e atravessa melhor as paredes, mas é mais lento e sofre interferência; 5 e 6 GHz são rápidos e de alcance curto. Longe do roteador, trocar para 2,4 GHz costuma ajudar; perto, prefira 5.
- Rápido perto e lento longe é cobertura: teste a outra faixa no lugar, suba e centralize o roteador, e só então pense em ponto de acesso ligado por cabo ou mesh. Repetidor sem fio perde velocidade.
- Abre pelo número do IP e não pelo nome: a conexão está boa e a falha é no DNS, que troca nome por número. Troque o servidor de DNS (1.1.1.1 ou 8.8.8.8), limpe com ipconfig /flushdns e reinicie o roteador.
- Wi-Fi conectado e nenhum site em nenhum aparelho: o mais comum é o modem ou o provedor sem sinal. Olhe as luzes, desligue modem e roteador por 30 segundos e abra 1.1.1.1 no navegador: se abre, é DNS; se não, ligue para o provedor.
- Lento também no cabo: o problema é o plano, o provedor ou o aparelho. Jogo travando é mais ping e perda do que velocidade.
- Prefixo /n ("rede barra n", "barra n"): n é a parte fixa, e sobram 32 - n bits, são 2^(32-n) endereços nessa rede, e para aparelhos ficam 2^(32-n) - 2 (saem rede e difusão). O roteador também ocupa um. Fale de uma rede só, a menos que peçam para dividir: cada divisão ao meio soma 1 ao prefixo (2 partes, n + 1; 8 partes, n + 3).
- O plano é vendido em megabit por segundo; navegador e programas mostram megabyte por segundo, que é 8 vezes maior: divida o plano por 8 antes de comparar. Tempo para baixar ou enviar, em segundos = megabits do arquivo / mega da velocidade.
