# Corredor convencional • rodada final

**Não integrar esta versão.** Jool falhou no critério de qualidade nas duas datas. Neidon superou a busca convencional longa nas cinco posições, mas passou de 30 s. Os picos incrementais excederam amplamente a meta de 96 MiB. Resultado experimental na dev 5fc36b8. A [primeira rodada](primeira-rodada.md) usava outro critério, agora retirado.

## Protocolo

Stock com captura circular a 15.000 km em Jool e OPM com altura automática em Neidon. A época é um deslocamento do snapshot. O horizonte de grade além da janela foi de 120 milhões de segundos em Stock e 500 milhões em OPM, como no protótipo para Neidon. Os orçamentos físicos são maiores. A ausência no corredor pode incluir limitações de horizonte.

A grade conserva até três partidas distintas por sequência, cada uma com o menor L daquela data. O aumento de ε de 150 até 1.200 em duplicações reaproveita cada tentativa anterior. O critério V* + ε ≥ J5 + 150 foi atingido nos três casos. O refino usa Nelder-Mead e SOI finita. Candidatas com encontro incidental são descartadas. Cada sobrevivente passa por Polish, incluindo freio lunar, antes de escolher o menor J por sequência. Não há critério de proximidade entre L e J.

A referência de Jool é o mínimo acumulado no LegDP. A de Neidon vem da busca longa do produto, que também completou 1.672 sequências ressonantes. Somente convencionais entram na comparação. A tolerância é de 5 m/s por posição. Valores negativos de diferença favorecem o corredor. Os 15 replays passaram em processo separado, refazendo o polimento e o freio a partir das datas da grade com erro absoluto no total até 0,00001 m/s. Isso verifica repetibilidade offline. Não houve teste em voo.

## Mono com oito trabalhadores

Uma execução por caso, sem força bruta. Tempos em segundos. Total inclui reconstrução e saída de diagnóstico, exclui inicialização do Mono, montagem do cenário e replay. A coluna freio inclui Polish inteiro. Pico é o maior conjunto residente do processo e incremento é o pico menos o residente inicial do lançador, em MiB. Não houve compactação da tabela.

| Caso | Tabela | H | W | Reconstrução | Refino | Freio | Total | Pico | Incremento |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Jool | 1,41 | 4,55 | 1,76 | 0,22 | 0,20 | 1,11 | 9,28 | 780 | 756 |
| Jool +100 dias | 1,39 | 4,58 | 1,75 | 0,28 | 0,28 | 1,62 | 9,92 | 776 | 752 |
| Neidon | 7,58 | 31,39 | 14,86 | 2,88 | 2,51 | 2,99 | 62,24 | 3.725 | 3.702 |

Jool reteve os dez casos do top 5 das duas datas. Aos 100 dias, Kerbin–Duna–Kerbin–Jool perdeu as três partidas por encontros incidentais. Em Neidon, Kerbin–Jool–Sarnus–Jool–Urlum–Neidon ficou fora e Kerbin–Jool–Sarnus–Jool–Neidon entrou, mas as três tentativas falharam na convergência. H e W juntos custaram 46,25 s. A otimização isolada do freio seria insuficiente.

## Jool-0

[Comparação por sequência](Jool-0-compare.csv) · [Tentativas](Jool-0.txt) · [Replay](Jool-0.replay)

| # | Referência | J | Corredor | J | Diferença em m/s |
|---|---|---:|---|---:|---:|
| 1 | Kerbin-Duna-Kerbin-Jool | 1790.81 | Kerbin-Duna-Kerbin-Jool | 1816.21 | +25.40 |
| 2 | Kerbin-Eve-Kerbin-Jool | 2366.17 | Kerbin-Eve-Kerbin-Eve-Kerbin-Jool | 2068.52 | -297.65 |
| 3 | Kerbin-Duna-Eve-Kerbin-Jool | 2409.39 | Kerbin-Eve-Kerbin-Eve-Jool | 2400.55 | -8.84 |
| 4 | Kerbin-Jool | 2482.56 | Kerbin-Eve-Kerbin-Jool | 2439.06 | -43.50 |
| 5 | Kerbin-Duna-Kerbin-Duna-Kerbin-Jool | 2563.14 | Kerbin-Jool | 2620.15 | +57.01 |

### 34 sequências da referência fora do corredor

- 10. Kerbin-Eve-Kerbin-Duna-Jool (2811.81 m/s)
- 15. Kerbin-Duna-Kerbin-Duna-Jool (3113.57 m/s)
- 16. Kerbin-Duna-Eve-Duna-Jool (3116.34 m/s)
- 17. Kerbin-Duna-Eve-Kerbin-Eve-Jool (3495.31 m/s)
- 18. Kerbin-Eve-Eeloo-Jool (3707.24 m/s)
- 19. Kerbin-Eve-Eeloo-Eve-Kerbin-Jool (4026.21 m/s)
- 20. Kerbin-Eve-Duna-Jool (4055.70 m/s)
- 21. Kerbin-Eve-Duna-Eve-Duna-Jool (4089.51 m/s)
- 22. Kerbin-Eve-Duna-Eve-Kerbin-Jool (4144.29 m/s)
- 23. Kerbin-Duna-Eve-Kerbin-Duna-Jool (4253.62 m/s)
- 24. Kerbin-Duna-Eve-Duna-Kerbin-Jool (4338.15 m/s)
- 25. Kerbin-Eeloo-Dres-Jool (4461.11 m/s)
- 26. Kerbin-Duna-Eeloo-Jool (4604.05 m/s)
- 27. Kerbin-Dres-Duna-Jool (4983.34 m/s)
- 28. Kerbin-Duna-Kerbin-Eve-Kerbin-Jool (5051.03 m/s)
- 29. Kerbin-Duna-Moho-Jool (5666.44 m/s)
- 30. Kerbin-Duna-Eve-Duna-Dres-Jool (6628.60 m/s)
- 31. Kerbin-Duna-Moho-Kerbin-Eve-Jool (6908.10 m/s)
- 32. Kerbin-Dres-Eeloo-Jool (7452.69 m/s)
- 33. Kerbin-Duna-Dres-Kerbin-Dres-Jool (7846.08 m/s)
- 34. Kerbin-Dres-Duna-Dres-Jool (7877.56 m/s)
- 35. Kerbin-Dres-Jool (8140.82 m/s)
- 36. Kerbin-Duna-Kerbin-Duna-Moho-Jool (8325.45 m/s)
- 37. Kerbin-Duna-Eeloo-Dres-Jool (8417.62 m/s)
- 38. Kerbin-Moho-Eve-Jool (8536.38 m/s)
- 39. Kerbin-Eve-Kerbin-Eve-Duna-Jool (9313.74 m/s)
- 40. Kerbin-Duna-Kerbin-Eve-Duna-Jool (9338.67 m/s)
- 41. Kerbin-Duna-Moho-Duna-Eve-Jool (9602.74 m/s)
- 42. Kerbin-Moho-Kerbin-Jool (9734.31 m/s)
- 43. Kerbin-Eve-Dres-Jool (10329.75 m/s)
- 44. Kerbin-Moho-Jool (11126.20 m/s)
- 45. Kerbin-Duna-Moho-Kerbin-Duna-Jool (11126.27 m/s)
- 46. Kerbin-Duna-Dres-Duna-Dres-Jool (11575.37 m/s)
- 47. Kerbin-Duna-Kerbin-Duna-Dres-Jool (14360.09 m/s)

## Jool-2160000

[Comparação por sequência](Jool-2160000-compare.csv) · [Tentativas](Jool-2160000.txt) · [Replay](Jool-2160000.replay)

| # | Referência | J | Corredor | J | Diferença em m/s |
|---|---|---:|---|---:|---:|
| 1 | Kerbin-Duna-Kerbin-Jool | 1790.00 | Kerbin-Eve-Kerbin-Eve-Kerbin-Jool | 2245.51 | +455.52 |
| 2 | Kerbin-Eve-Kerbin-Jool | 2366.96 | Kerbin-Jool | 2620.08 | +253.11 |
| 3 | Kerbin-Duna-Eve-Kerbin-Jool | 2413.27 | Kerbin-Duna-Eve-Jool | 2626.93 | +213.66 |
| 4 | Kerbin-Eve-Kerbin-Eve-Jool | 2482.80 | Kerbin-Duna-Kerbin-Duna-Kerbin-Jool | 2658.94 | +176.14 |
| 5 | Kerbin-Jool | 2484.21 | Kerbin-Eve-Jool | 2673.77 | +189.57 |

### 32 sequências da referência fora do corredor

- 14. Kerbin-Duna-Kerbin-Duna-Jool (3088.81 m/s)
- 16. Kerbin-Eeloo-Jool (3413.94 m/s)
- 18. Kerbin-Duna-Eve-Kerbin-Eve-Jool (3620.04 m/s)
- 19. Kerbin-Eve-Eeloo-Jool (3696.73 m/s)
- 20. Kerbin-Eve-Duna-Jool (3977.09 m/s)
- 21. Kerbin-Eve-Duna-Eve-Kerbin-Jool (4119.25 m/s)
- 22. Kerbin-Eeloo-Dres-Jool (4453.10 m/s)
- 23. Kerbin-Duna-Eeloo-Jool (4599.72 m/s)
- 24. Kerbin-Duna-Eve-Duna-Kerbin-Jool (4646.60 m/s)
- 25. Kerbin-Duna-Kerbin-Eve-Duna-Jool (4655.71 m/s)
- 26. Kerbin-Duna-Eve-Kerbin-Duna-Jool (4814.59 m/s)
- 27. Kerbin-Dres-Duna-Jool (5004.37 m/s)
- 28. Kerbin-Duna-Kerbin-Eve-Kerbin-Jool (5160.06 m/s)
- 29. Kerbin-Eve-Dres-Jool (6153.61 m/s)
- 30. Kerbin-Moho-Jool (6203.19 m/s)
- 31. Kerbin-Moho-Kerbin-Jool (6212.17 m/s)
- 32. Kerbin-Duna-Eve-Duna-Dres-Jool (6683.53 m/s)
- 33. Kerbin-Duna-Moho-Kerbin-Duna-Jool (7437.73 m/s)
- 34. Kerbin-Dres-Eeloo-Jool (7452.48 m/s)
- 35. Kerbin-Duna-Dres-Kerbin-Dres-Jool (7850.88 m/s)
- 36. Kerbin-Duna-Dres-Kerbin-Duna-Jool (7870.32 m/s)
- 37. Kerbin-Dres-Duna-Dres-Jool (8051.86 m/s)
- 38. Kerbin-Eve-Kerbin-Eve-Duna-Jool (8503.51 m/s)
- 39. Kerbin-Dres-Jool (8682.05 m/s)
- 40. Kerbin-Moho-Eve-Jool (8884.46 m/s)
- 41. Kerbin-Duna-Eeloo-Dres-Jool (9292.40 m/s)
- 42. Kerbin-Duna-Dres-Eve-Kerbin-Jool (9875.53 m/s)
- 43. Kerbin-Duna-Moho-Eve-Kerbin-Jool (12873.27 m/s)
- 44. Kerbin-Duna-Dres-Kerbin-Eve-Jool (12893.35 m/s)
- 45. Kerbin-Duna-Dres-Duna-Eve-Jool (18152.24 m/s)
- 46. Kerbin-Duna-Kerbin-Duna-Dres-Jool (20656.16 m/s)
- 47. Kerbin-Duna-Dres-Duna-Dres-Jool (21940.48 m/s)

## Neidon-0

[Comparação por sequência](Neidon-0-compare.csv) · [Tentativas](Neidon-0.txt) · [Replay](Neidon-0.replay)

| # | Referência | J | Corredor | J | Diferença em m/s |
|---|---|---:|---|---:|---:|
| 1 | Kerbin-Jool-Sarnus-Jool-Sarnus-Neidon | 2931.77 | Kerbin-Eve-Kerbin-Eve-Jool-Neidon | 2644.26 | -287.52 |
| 2 | Kerbin-Jool-Urlum-Neidon | 2966.06 | Kerbin-Duna-Eve-Jool-Urlum-Neidon | 2775.82 | -190.24 |
| 3 | Kerbin-Jool-Neidon | 2971.60 | Kerbin-Eve-Kerbin-Jool-Sarnus-Neidon | 2792.26 | -179.33 |
| 4 | Kerbin-Jool-Sarnus-Jool-Urlum-Neidon | 3019.20 | Kerbin-Duna-Eve-Jool-Neidon | 2816.38 | -202.82 |
| 5 | Kerbin-Jool-Sarnus-Jool-Neidon | 3023.91 | Kerbin-Jool-Sarnus-Jool-Sarnus-Neidon | 2964.85 | -59.07 |

### 21 sequências da referência fora do corredor

- 4. Kerbin-Jool-Sarnus-Jool-Urlum-Neidon (3019.20 m/s)
- 10. Kerbin-Jool-Sarnus-Urlum-Sarnus-Neidon (3126.60 m/s)
- 12. Kerbin-Jool-Sarnus-Urlum-Jool-Neidon (3186.74 m/s)
- 14. Kerbin-Jool-Sarnus-Urlum-Plock-Neidon (3226.17 m/s)
- 15. Kerbin-Jool-Plock-Neidon (3235.75 m/s)
- 19. Kerbin-Jool-Sarnus-Plock-Neidon (3277.41 m/s)
- 22. Kerbin-Jool-Sarnus-Urlum-Neidon (3413.50 m/s)
- 24. Kerbin-Jool-Urlum-Plock-Neidon (3430.12 m/s)
- 28. Kerbin-Plock-Neidon (4048.66 m/s)
- 29. Kerbin-Jool-Duna-Neidon (4156.84 m/s)
- 30. Kerbin-Duna-Jool-Sarnus-Neidon (4262.40 m/s)
- 33. Kerbin-Jool-Sarnus-Dres-Jool-Neidon (4544.60 m/s)
- 34. Kerbin-Eve-Neidon (4719.15 m/s)
- 35. Kerbin-Duna-Neidon (6115.45 m/s)
- 36. Kerbin-Dres-Jool-Neidon (7526.66 m/s)
- 37. Kerbin-Dres-Jool-Sarnus-Jool-Neidon (7535.25 m/s)
- 38. Kerbin-Dres-Sarnus-Neidon (7582.25 m/s)
- 39. Kerbin-Moho-Neidon (7861.56 m/s)
- 40. Kerbin-Dres-Sarnus-Jool-Neidon (7933.06 m/s)
- 41. Kerbin-Dres-Jool-Sarnus-Neidon (7965.62 m/s)
- 42. Kerbin-Dres-Neidon (8672.06 m/s)

## Reprodução

Na pasta benchmarks/Corredor em PowerShell com RET apontando para a instalação Retooled. Requer LegDP com os snapshots, Program.cs e os CSVs de referência em renew. O serviço online de auditoria do NuGet não respondeu na primeira rodada. A compilação local usa o cache sem a auditoria remota.

```powershell
dotnet build Corridor.csproj -c Release -warnaserror -p:NuGetAudit=false -o out
"gold Neidon 0 opm" | python3 mono.py out/Flight.exe | Set-Content -Encoding UTF8 neidongold.txt
python3 run.py
python3 compare.py
```

Os arquivos .replay usam as colunas FIELDS dos .txt. Os dois últimos campos são os vetores de partida e durações das pernas, em segundos, na grade e após Nelder-Mead. A classificação final usa os nós refinados, incluindo o freio. O arquivo neidongold.txt já contém a busca longa.
