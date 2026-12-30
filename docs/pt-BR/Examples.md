[MGA_PC](../../README.pt-BR.md) · [English](../Examples.md)

# Voos para experimentar

## Stock, Kerbin a Duna

Salve em órbita estável. Compare a rota direta da [primeira missão](QuickStart.md) com uma busca permitindo dois flybys. Mantenha a janela e o objetivo de chegada. Compare espera, duração, custo de ida e captura separadamente. A rota direta pode continuar sendo a melhor opção.

## OPM, Kerbin → Eve → Kerbin → Kerbin → Jool → Neidon

Voo exportado de uma build de desenvolvimento. Na UT 14153,60 s do dump, a órbita de Kerbin tinha semieixo maior de 749944,56 m, excentricidade 0,0287477 e inclinação de 15°. A busca permitia quatro flybys, várias sementes e DSM. A rota usou retorno 2:1 em Kerbin, seguido de DSM de 0,45408 m/s a caminho de Jool. Thatmo auxiliou a captura. A altitude circular pedida em Neidon era 15000 km.

| Evento | UT (s) | Δv previsto (m/s) |
|---|---:|---:|
| Partida | 13059193,26 | 1087,27525 |
| DSM | 57702239,69 | 0,45408 |
| Mira lunar | 426448613,42 | 14,62796 |
| Captura | 431790908,64 | 212,59614 |
| Circularização | 431850160,72 | <0,001 |

O plano salvo soma 1314,953475 m/s. O teste offline de ressincronização reproduziu 1314,953475 m/s com seis casas decimais. Para reproduzir a geometria exportada a partir do código, execute `dotnet test -c Release --filter NeidonThatmoAfterReturn`. Outra órbita, data ou versão do sistema pode mudar o resultado. Dimensione o combustível para a sua missão.
