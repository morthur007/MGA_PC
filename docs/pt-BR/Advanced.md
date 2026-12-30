[MGA_PC](../../README.pt-BR.md) · [English](../Advanced.md)

# Opções avançadas

## Cobertura e CPU

A busca progressiva começa com um grupo fixo e intercala novas sequências, aprofundamento, novas tentativas e manobras elegíveis. Não há limite de relógio. Quatro flybys em um sistema grande podem demorar muito. Para limitar a busca, desative a progressiva e informe milissegundos. Sequências ordenadas e o mapa de partidas diretas usam orçamentos próprios.

Automático usa até 75% dos processadores lógicos disponíveis e procura reservar dois. Econômico usa 25%, Equilibrado 50%, Desempenho deixa dois livres e Máximo usa todos. Personalizado respeita a disponibilidade. Todos usam pelo menos um. Se a física engasgar, reduza as threads ou teste prioridade abaixo da normal antes de repetir a busca.

## Geometria e esforço

- O padrão é dois flybys com várias sementes. Desative a exploração adicional para uma primeira busca mais leve. A lista ordenada fixa a sequência. Escolha vizinhos distintos, exceto por um par de flybys repetidos.
- Um retorno 1:1 reencontra o planeta em aproximadamente um ano dele. Um retorno 2:1 leva cerca de dois. São encontros separados. Reserve trechos para cada flyby, o destino e a lua de frenagem.
- Manobras em trânsito (DSM) começam desligadas. Rotas convencionais podem ter uma por perna. Uma ressonante progressiva admite uma antes, dentro ou depois do retorno. A queima interna pode mudar a energia orbital. O retorno balístico na sequência ordenada não usa DSM. Compare o total e o nó adicional.
- A janela de partida define quando sair. O voo máximo limita a viagem. Os dias seguem o calendário do jogo. Use os valores automáticos até ter uma data limite. Confira as margens em km.
- Inclinação livre preserva o plano natural. Para uma chegada equatorial, polar ou personalizada, escolha o sentido. A geometria pode limitar o ângulo possível. Compare o custo na correção ou captura. Se o freio lunar for incompatível, considere a captura direta.
