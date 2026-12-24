# 6. Estratégia de monitoramento

**Nada vigia o PC em segundo plano nesta versão.** A leitura acontece na pergunta e os sensores são soltos após dois minutos. É o que mantém o consumo em espera baixo.

| Dado | Fonte | Observação |
|---|---|---|
| Uso de CPU e memória | API do Windows | Sempre disponível |
| Placa de vídeo | LibreHardwareMonitor | Uso, temperatura, memória |
| Temperatura da CPU | LibreHardwareMonitor | Ver abaixo |
| Ventoinhas | LibreHardwareMonitor | Só se a placa-mãe expõe |
| Saúde dos discos | Windows Storage (`MSFT_PhysicalDisk`) | Saudável, em risco ou sem leitura |
| Espaço | API do Windows | |
| Erros | Log de Eventos | Só os provedores de `IncidentClassifier`, sete dias |

## Sem leitura é dito, não escondido

Um sensor que não responde aparece como "sem leitura" e é falado no diagnóstico. A AURA não estima nem inventa valor.

**Temperatura do Ryzen.** O Windows não entrega esse dado sozinho. O LibreHardwareMonitor atual precisa do driver [PawnIO](https://pawnio.eu), que substituiu um driver antigo com falha de segurança, e costuma exigir administrador. A AURA não instala driver por conta própria: ela avisa que falta e segue com o resto. Instalar é decisão sua.

## Diagnóstico

`Diagnosis` cruza sensores, processos, discos e eventos. Cada achado tem **evidência** (número medido), **título** e **conselho**, em ordem de gravidade. Limites:

| Medida | Atenção | Crítico |
|---|---|---|
| Processador | 82 °C | 90 °C |
| Placa de vídeo | 80 °C | 88 °C |
| Memória em uso | 85% | 94% |
| Disco cheio | 88% | 95% |

Nenhum conselho é executado automaticamente.

## Próxima etapa: proatividade

Alertas ligados por você ("me avisa se passar de 85 graus") lerão sensores a cada 30 s ou mais, só enquanto houver alerta ativo, e nunca agirão sozinhos.
