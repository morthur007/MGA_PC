# G como gerador de sementes • proposta independente

É possível testar G no fechamento atual sem substituir a busca. A medida é retrospectiva. O ensaio conhece p e q da trajetória fechada e escolhe a raiz viável mais próxima de φ conhecido. Isso mede a cobertura possível. Ainda falta medir o acerto com assíntotas pontuais de candidatos não fechados.

## Diagnóstico das seis exceções

Todas as linhas abaixo partem de Kerbin. Os ângulos de controle usam o cone observado, mantendo p e q e trocando apenas cos α pelo produto da direção de saída com a velocidade planetária unitária. Esse dado só existe depois do fechamento. Não pode ser usado como entrada de produção.

| Caso | Sequência após Kerbin | Observação |
|---|---|---|
| Stock 0 | Eve → Eve → Kerbin → Eve → Duna | 2:1. O erro de 8,63° cai para 0,96° no controle. Uma diferença de 2,99° na abertura do cone explica a maior parte do erro. A raiz mais próxima satisfaz as curvas. |
| Stock 0 | Jool → Jool → Duna | 1:1. O erro de 20,45° permanece em 20,43° no controle. A abertura difere só 0,105° e a raiz satisfaz os limites. G no φ real vale 0,139, indicando erro de alinhamento mesmo com a geometria corrigida. |
| Stock +2160000 | Eve → Eve → Kerbin → Duna | 2:1. cos α pontual = 1,021967, fora do domínio. O valor observado é 0,986324 e o controle dá 2,08°. Cortar este caso por falta de cone perderia a própria vencedora de Duna. O G calculado com cone inválido não tem significado. |
| Stock +2160000 | Jool → Jool → Duna | 1:1. O erro de 21,00° ainda é 20,99° no controle. A abertura difere 0,095° e G vale 0,134 na solução. O mesmo efeito se repete em duas épocas, sem rejeição pela curva. |
| Stock +2160000 | Jool → Jool → Eeloo → Jool → Duna | 2:1. A raiz bruta a 20,71° viola um limite de curva em 1,03°. A admissível mais próxima fica a 105,06°. Com abertura observada a distância cai para 18,35°. Há simultaneamente erro do modelo e troca de raiz após o teste de curva. |
| OPM 0 | Sarnus → Sarnus → Neidon → Sarnus → Jool | 1:1. A raiz a 5,36° viola um extremo de curva em 2,70°. Só uma das quatro passa, a 103,54°. O controle continua em 103,54°. A rejeição da raiz próxima domina a discrepância. |

Para Jool → Jool → Duna, a mudança de direção de r entre as passagens é de cerca de 0,21°. Ela não equivale ao erro de azimute de 20°. Os dados isolam uma insuficiência da aproximação de primeira ordem, sem demonstrar uma causa única no modelo de SOI finita.

## Experimento futuro, sujeito a aprovação

1. Nos candidatos que hoje chegam a Close, extrair p, q e a base de Cone do modelo pontual. Enumerar as raízes nos arcos de curva. Quando houver empate, ordenar deterministicamente pela margem angular e distância circular à semente do DE.
2. Comparar em pares a semente atual e cada φ + π + 0,001 normalizado. Em ensaio separado, ligar a inicialização de coast pelo trânsito das duas SOIs para medir o efeito isolado de cada mudança. Preservar a tentativa original mesmo sem cone ou sem raiz. Não usar G como veto.
3. Medir taxa de fechamento por sequência/razão, custo final com luas, tempo até a primeira solução, tempo total e cobertura das seis exceções. A validação final continua a cargo de Close e do replay. Nenhuma alteração no fechamento atual faz parte desta entrega.
