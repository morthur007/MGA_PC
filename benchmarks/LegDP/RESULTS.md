# Portões experimentais • resultados

## 1 • erro angular em graus

| Amostra | n | <5° | sem raiz | P50 | P90 | P95 | P99 | máx. |
|---|---|---|---|---|---|---|---|---|
| Todos | 71 | 65 | 1 | 0.11 | 2.86 | 15.13 | 104.01 | 105.06 |
| Jool destino Stock | 7 | 7 | 0 | 0.02 | 0.39 | 0.52 | 0.63 | 0.65 |
| Stock | 52 | 47 | 1 | 0.10 | 2.75 | 14.54 | 63.03 | 105.06 |
| Duna 0 | 10 | 8 | 0 | 1.28 | 9.81 | 15.13 | 19.39 | 20.45 |
| Duna 2160000 | 13 | 10 | 1 | 0.13 | 19.10 | 58.83 | 95.81 | 105.06 |
| Jool 0 | 3 | 3 | 0 | 0.02 | 0.16 | 0.18 | 0.20 | 0.20 |
| Jool 2160000 | 4 | 4 | 0 | 0.11 | 0.52 | 0.59 | 0.64 | 0.65 |
| Moho 0 | 11 | 11 | 0 | 0.12 | 0.37 | 0.78 | 1.10 | 1.18 |
| Moho 2160000 | 11 | 11 | 0 | 0.05 | 0.21 | 0.88 | 1.41 | 1.54 |
| Opm 0 | 19 | 18 | 0 | 0.12 | 1.17 | 14.02 | 85.64 | 103.54 |
| 1:1 | 30 | 27 | 0 | 0.12 | 5.71 | 20.75 | 79.61 | 103.54 |
| 2:1 | 41 | 38 | 1 | 0.07 | 0.71 | 3.04 | 67.45 | 105.06 |
| Par em Jool | 16 | 13 | 0 | 0.71 | 20.72 | 42.01 | 92.45 | 105.06 |

## Casos fora do portão

| Caso | Sequência | m | erro | raiz bruta | excesso de curva¹ | Δcone | erro cone real | Δr angular |
|---|---|---|---|---|---|---|---|---|
| Duna 0 | Kerbin-Eve-Eve-Kerbin-Eve-Duna | 2 | 8.632518 | 8.632518 | -39.176530 | -2.994830 | 0.956152 | 0.13135 |
| Duna 0 | Kerbin-Jool-Jool-Duna | 1 | 20.449486 | 20.449486 | -23.255257 | -0.105298 | 20.433353 | 0.21875 |
| Duna 2160000 | Kerbin-Eve-Eve-Kerbin-Duna | 2 | Infinity | Infinity | Infinity | -9.486673 | 2.082740 | 0.49996 |
| Duna 2160000 | Kerbin-Jool-Jool-Duna | 1 | 21.000324 | 21.000324 | -23.337313 | -0.094595 | 20.989343 | 0.21098 |
| Duna 2160000 | Kerbin-Jool-Jool-Eeloo-Jool-Duna | 2 | 105.055728 | 20.714771 | 1.031691 | -1.504262 | 18.354015 | 0.10384 |
| Opm 0 | Kerbin-Sarnus-Sarnus-Neidon-Sarnus-Jool | 1 | 103.544163 | 5.361822 | 2.704734 | -0.140174 | 103.538845 | 0.02717 |

¹ Positivo indica violação de algum extremo de curva. Percentis consideram somente valores finitos. Ausências entram no denominador do portão.

## 2 • poder de corte por sequência

| Caso | n | J5 | ≤J5 | ≤J5+150 | descartáveis | deles L infinito | violações top 5 | violações gerais | máx. voo top 5 de L (Ms) |
|---|---|---|---|---|---|---|---|---|---|
| Duna 0 | 1211 | 2556.54 | 69 | 100 | 1111 | 409 | 0 | 5 | 81.99 |
| Duna 2160000 | 1211 | 2290.51 | 24 | 39 | 1172 | 414 | 0 | 6 | 38.22 |
| Jool 0 | 1211 | 2713.93 | 242 | 275 | 936 | 330 | 0 | 1 | 69.3 |
| Jool 2160000 | 1211 | 2526.27 | 359 | 448 | 763 | 320 | 0 | 0 | 66.38 |
| Moho 0 | 1211 | 4719.26 | 174 | 183 | 1028 | 776 | 0 | 4 | 31.27 |
| Moho 2160000 | 1211 | 4478.78 | 195 | 208 | 1003 | 746 | 0 | 3 | 41.21 |
| Opm 0 | 6353 | 2552.42 | 927 | 1127 | 5226 | 3262 | 0 | 9 | 513.53 |
| Stock | 7266 | — | 1063 | 1253 | 6013 | 2995 | 0 | 19 | — |
| Geral | 13619 | — | 1990 | 2380 | 11239 | 6257 | 0 | 28 | — |

## J − L em m/s

| Caso | n | sem L | mín. | P5 | P25 | P50 | P75 | P95 | máx. |
|---|---|---|---|---|---|---|---|---|---|
| Duna 0 | 43 | 5 | 134.20 | 273.17 | 569.38 | 2008.79 | 4779.72 | 9560.59 | 10689.83 |
| Duna 2160000 | 46 | 6 | 143.36 | 280.93 | 798.15 | 1589.09 | 4920.84 | 9050.47 | 17518.88 |
| Jool 0 | 38 | 1 | -44.59 | 305.45 | 1217.51 | 3382.93 | 6207.52 | 9031.90 | 12440.64 |
| Jool 2160000 | 40 | 0 | 120.80 | 344.60 | 1146.95 | 2543.27 | 4975.68 | 12805.62 | 19858.00 |
| Moho 0 | 42 | 4 | 429.88 | 1174.86 | 2088.93 | 3378.90 | 4964.36 | 12354.32 | 20990.84 |
| Moho 2160000 | 41 | 3 | 475.72 | 867.77 | 2313.21 | 3324.14 | 4725.47 | 11408.83 | 12235.70 |
| Opm 0 | 52 | 5 | -3157.73 | -677.83 | 353.90 | 1146.10 | 2996.43 | 8176.63 | 13362.35 |
| Stock | 250 | 19 | -44.59 | 309.65 | 1272.36 | 2695.24 | 5194.82 | 11296.14 | 20990.84 |
| Total | 302 | 24 | -3157.73 | 230.96 | 1008.05 | 2373.55 | 4873.47 | 10777.33 | 20990.84 |

## Violações

| Caso | rank | sequência | J | L | J − L |
|---|---|---|---|---|---|
| Duna 0 | 11 | Kerbin-Jool-Jool-Duna | 3401.91 | inf | -inf |
| Duna 0 | 22 | Kerbin-Jool-Dres-Jool-Jool-Duna | 4966.55 | inf | -inf |
| Duna 0 | 24 | Kerbin-Jool-Eeloo-Jool-Duna | 5773.43 | inf | -inf |
| Duna 0 | 29 | Kerbin-Jool-Eeloo-Jool-Jool-Duna | 6608.79 | inf | -inf |
| Duna 0 | 43 | Kerbin-Dres-Eve-Jool-Jool-Duna | 14668.44 | inf | -inf |
| Duna 2160000 | 11 | Kerbin-Jool-Jool-Duna | 3337.85 | inf | -inf |
| Duna 2160000 | 15 | Kerbin-Jool-Jool-Eeloo-Jool-Duna | 3535.64 | inf | -inf |
| Duna 2160000 | 17 | Kerbin-Jool-Jool-Eve-Duna | 3635.44 | inf | -inf |
| Duna 2160000 | 31 | Kerbin-Jool-Eeloo-Jool-Duna | 5776.27 | inf | -inf |
| Duna 2160000 | 34 | Kerbin-Dres-Kerbin-Jool-Jool-Duna | 6749.47 | inf | -inf |
| Duna 2160000 | 38 | Kerbin-Jool-Jool-Eve-Jool-Duna | 9278.49 | inf | -inf |
| Jool 0 | 27 | Kerbin-Duna-Eeloo-Dres-Jool | 8546.04 | inf | -inf |
| Moho 0 | 24 | Kerbin-Jool-Jool-Kerbin-Moho | 7776.51 | inf | -inf |
| Moho 0 | 35 | Kerbin-Dres-Kerbin-Jool-Jool-Moho | 12758.75 | inf | -inf |
| Moho 0 | 36 | Kerbin-Dres-Eve-Jool-Jool-Moho | 12951.85 | inf | -inf |
| Moho 0 | 38 | Kerbin-Jool-Jool-Kerbin-Jool-Moho | 14889.21 | inf | -inf |
| Moho 2160000 | 33 | Kerbin-Dres-Eve-Jool-Jool-Moho | 11585.42 | inf | -inf |
| Moho 2160000 | 36 | Kerbin-Jool-Jool-Kerbin-Jool-Moho | 13456.74 | inf | -inf |
| Moho 2160000 | 39 | Kerbin-Dres-Kerbin-Jool-Jool-Moho | 15611.8 | inf | -inf |
| Opm 0 | 9 | Kerbin-Sarnus-Sarnus-Plock-Sarnus-Jool | 2791.27 | inf | -inf |
| Opm 0 | 10 | Kerbin-Sarnus-Sarnus-Neidon-Jool | 2792.66 | 3392.49 | -599.83 |
| Opm 0 | 17 | Kerbin-Neidon-Sarnus-Sarnus-Jool | 2964.01 | 3675.27 | -711.25 |
| Opm 0 | 19 | Kerbin-Sarnus-Urlum-Urlum-Neidon-Jool | 3067.19 | inf | -inf |
| Opm 0 | 23 | Kerbin-Sarnus-Sarnus-Neidon-Sarnus-Jool | 3156.05 | 4425.53 | -1269.48 |
| Opm 0 | 24 | Kerbin-Plock-Sarnus-Sarnus-Neidon-Jool | 3182.62 | inf | -inf |
| Opm 0 | 29 | Kerbin-Sarnus-Sarnus-Neidon-Urlum-Jool | 3354.47 | 6512.2 | -3157.73 |
| Opm 0 | 37 | Kerbin-Neidon-Plock-Urlum-Urlum-Jool | 4698.31 | inf | -inf |
| Opm 0 | 40 | Kerbin-Sarnus-Sarnus-Plock-Urlum-Jool | 5683.47 | inf | -inf |

## Mono • segundos e MiB

| Caso | pernas | extras | tabela s | junção s | heap tabela | heap total | RSS tabela | RSS total | base RSS | DFS | todos | esparso¹ | projeção² |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Duna 0 | 2076155 | 709615 | 1.65 | 23.05 | 59.18 | 76.08 | 95.61 | 112.75 | 23.57 | 4.85 | 364.39 | 78.88 | 146.03 |
| Duna 2160000 | 2076155 | 706164 | 1.47 | 22.32 | 59.17 | 91.09 | 96.45 | 129.88 | 23.48 | 4.91 | 361.81 | 78.12 | 145.24 |
| Jool 0 | 2105783 | 698255 | 1.42 | 12.39 | 59.36 | 75.57 | 94.85 | 112.41 | 23.48 | 3.03 | 247.67 | 47.34 | 115.42 |
| Jool 2160000 | 2105783 | 693645 | 1.47 | 13.5 | 59.21 | 75.54 | 95.7 | 112.75 | 23.51 | 3.11 | 264.43 | 51.04 | 119.09 |
| Moho 0 | 944270 | 415472 | 0.97 | 11.09 | 32.2 | 44.52 | 68.6 | 81.1 | 23.46 | 1.54 | 119.35 | 27.57 | 58.53 |
| Moho 2160000 | 944270 | 411638 | 0.95 | 11.08 | 33.18 | 44.51 | 68.25 | 80.71 | 23.46 | 1.66 | 123.68 | 28.47 | 59.42 |
| Opm 0 | 19278850 | 6100062 | 14.54 | 193.09 | 458.04 | 630.75 | 505.16 | 685.08 | 23.79 | 28.83 | 4640.41 | 909.74 | 1528.32 |

¹ Todos os rótulos vivos com 8 bytes de estado + 2 de índice. ² Carga da tabela compactada + esparso + quatro H float32, antes de metadados e fila. Sem implementar H.

## Ampliações OPM • segundos e MiB

| Horizonte (Ms) | maior voo no top 5 de L (Ms) | tabela s | junção s | pico incremental RSS | pico de heap | prefixos DFS | todos | sobrevivem ≤J5+150 |
|---|---|---|---|---|---|---|---|---|
| 120 | 114.51 | 0.99 | 11.94 | 89.44 | 75.53 | 3.73 | 257.47 | 317 |
| 240 | 238.59 | 3.43 | 27.54 | 167.16 | 151.43 | 6.92 | 576.0 | 535 |
| 480 | 477.35 | 6.66 | 63.73 | 375.03 | 353.05 | 15.61 | 1559.6 | 1009 |
| 960 | 513.53 | 14.54 | 193.09 | 661.2 | 630.75 | 28.83 | 4640.41 | 1127 |

## Replays independentes • Jool 0 em m/s

| Sequência | L | J | replay | ganho | replay − L | semente | residual |
|---|---|---|---|---|---|---|---|
| Kerbin-Duna-Kerbin-Duna-Dres-Jool | 2237.5 | 14678.14 | 14360.09 | 318.06 | 12122.58 | 505 | 9.5e-10 |
| Kerbin-Duna-Dres-Duna-Dres-Jool | 3945.77 | 13306.44 | 11575.37 | 1731.07 | 7629.6 | 505 | 8.86e-10 |
| Kerbin-Eve-Kerbin-Eve-Duna-Jool | 1800.01 | 10749.72 | 9313.74 | 1435.97 | 7513.73 | 503 | 4.1e-10 |

## Top 5 do gabarito por cenário • m/s

| Caso | posição | sequência | J | L | J − L | posição por L |
|---|---|---|---|---|---|---|
| Duna 0 | 1 | Kerbin-Duna | 1555.09 | 1420.9 | 134.2 | 1 |
| Duna 0 | 2 | Kerbin-Eve-Kerbin-Kerbin-Duna | 2071.7 | 1816.48 | 255.22 | 6 |
| Duna 0 | 3 | Kerbin-Eve-Kerbin-Duna | 2163.58 | 1867.42 | 296.16 | 8 |
| Duna 0 | 4 | Kerbin-Eve-Eve-Duna | 2458.9 | 1966.67 | 492.23 | 12 |
| Duna 0 | 5 | Kerbin-Eve-Eve-Kerbin-Eve-Duna | 2556.54 | 2102.58 | 453.97 | 19 |
| Duna 2160000 | 1 | Kerbin-Duna | 1565.02 | 1421.66 | 143.36 | 1 |
| Duna 2160000 | 2 | Kerbin-Eve-Eve-Kerbin-Duna | 1909.25 | 1722.11 | 187.14 | 2 |
| Duna 2160000 | 3 | Kerbin-Eve-Kerbin-Kerbin-Duna | 2074.31 | 1775.91 | 298.41 | 3 |
| Duna 2160000 | 4 | Kerbin-Eve-Kerbin-Duna | 2163.63 | 1877.77 | 285.86 | 4 |
| Duna 2160000 | 5 | Kerbin-Eve-Kerbin-Kerbin-Eve-Duna | 2290.51 | 1915.38 | 375.13 | 5 |
| Jool 0 | 1 | Kerbin-Eve-Kerbin-Kerbin-Jool | 1439.67 | 1283.39 | 156.28 | 1 |
| Jool 0 | 2 | Kerbin-Eve-Eve-Kerbin-Jool | 1951.22 | 1467.76 | 483.47 | 15 |
| Jool 0 | 3 | Kerbin-Duna-Kerbin-Jool | 2345.33 | 1335.35 | 1009.98 | 3 |
| Jool 0 | 4 | Kerbin-Jool | 2621.86 | 2279.12 | 342.74 | 154 |
| Jool 0 | 5 | Kerbin-Duna-Eve-Jool | 2713.93 | 1399.81 | 1314.13 | 10 |
| Jool 2160000 | 1 | Kerbin-Eve-Kerbin-Kerbin-Jool | 1440.79 | 1319.99 | 120.8 | 23 |
| Jool 2160000 | 2 | Kerbin-Duna-Kerbin-Jool | 1826.28 | 1248.98 | 577.3 | 10 |
| Jool 2160000 | 3 | Kerbin-Eve-Eve-Kerbin-Jool | 2221.49 | 1314.35 | 907.14 | 22 |
| Jool 2160000 | 4 | Kerbin-Jool | 2484.21 | 2271.05 | 213.16 | 213 |
| Jool 2160000 | 5 | Kerbin-Eve-Kerbin-Jool | 2526.27 | 1809.4 | 716.86 | 119 |
| Moho 0 | 1 | Kerbin-Eve-Eve-Moho | 2820.18 | 2390.31 | 429.88 | 2 |
| Moho 0 | 2 | Kerbin-Eve-Moho | 3337.27 | 2659.94 | 677.34 | 11 |
| Moho 0 | 3 | Kerbin-Duna-Eve-Eve-Moho | 4375.22 | 2605.48 | 1769.74 | 6 |
| Moho 0 | 4 | Kerbin-Eve-Duna-Eve-Eve-Moho | 4587.08 | 2475.01 | 2112.07 | 4 |
| Moho 0 | 5 | Kerbin-Eve-Kerbin-Eve-Moho | 4719.26 | 2815.33 | 1903.93 | 15 |
| Moho 2160000 | 1 | Kerbin-Eve-Eve-Moho | 2842.17 | 2366.45 | 475.72 | 8 |
| Moho 2160000 | 2 | Kerbin-Eve-Moho | 3337.14 | 2649.89 | 687.24 | 25 |
| Moho 2160000 | 3 | Kerbin-Duna-Kerbin-Eve-Moho | 4358.2 | 2219.62 | 2138.58 | 5 |
| Moho 2160000 | 4 | Kerbin-Moho | 4426.09 | 3526.47 | 899.62 | 86 |
| Moho 2160000 | 5 | Kerbin-Eve-Kerbin-Eve-Moho | 4478.78 | 2878.15 | 1600.63 | 31 |
| Opm 0 | 1 | Kerbin-Eve-Kerbin-Kerbin-Jool | 1692.54 | 1350.91 | 341.63 | 1 |
| Opm 0 | 2 | Kerbin-Duna-Kerbin-Jool | 2177.1 | 1606.89 | 570.21 | 84 |
| Opm 0 | 3 | Kerbin-Eve-Eve-Duna-Eve-Jool | 2334.34 | 1680.34 | 654.0 | 175 |
| Opm 0 | 4 | Kerbin-Jool | 2430.83 | 2283.5 | 147.33 | 824 |
| Opm 0 | 5 | Kerbin-Duna-Eve-Kerbin-Jool | 2552.42 | 1656.5 | 895.92 | 143 |

## Descarte e falhas por família

| Caso | tipo | total | ≤J5 | ≤J5+150 | acima finito | sem L | gabarito | falhas J+150 |
|---|---|---|---|---|---|---|---|---|
| Duna 0 | convencional | 781 | 47 | 71 | 547 | 163 | 33 | 1 |
| Duna 0 | ressonante | 430 | 22 | 29 | 155 | 246 | 10 | 4 |
| Duna 2160000 | convencional | 781 | 13 | 23 | 586 | 172 | 33 | 1 |
| Duna 2160000 | ressonante | 430 | 11 | 16 | 172 | 242 | 13 | 5 |
| Jool 0 | convencional | 781 | 182 | 207 | 489 | 85 | 35 | 1 |
| Jool 0 | ressonante | 430 | 60 | 68 | 117 | 245 | 3 | 0 |
| Jool 2160000 | convencional | 781 | 275 | 345 | 353 | 83 | 36 | 0 |
| Jool 2160000 | ressonante | 430 | 84 | 103 | 90 | 237 | 4 | 0 |
| Moho 0 | convencional | 781 | 87 | 92 | 147 | 542 | 31 | 0 |
| Moho 0 | ressonante | 430 | 87 | 91 | 105 | 234 | 11 | 4 |
| Moho 2160000 | convencional | 781 | 99 | 110 | 131 | 540 | 30 | 0 |
| Moho 2160000 | ressonante | 430 | 96 | 98 | 126 | 206 | 11 | 3 |
| Opm 0 | convencional | 4681 | 778 | 956 | 1471 | 2254 | 33 | 0 |
| Opm 0 | ressonante | 1672 | 149 | 171 | 493 | 1008 | 19 | 9 |
