# 2A • avaliação lunar sob demanda

Experimento isolado na dev 5fc36b8. O diretório frozen tem referências, planos, replays e hashes da Etapa 1. A cópia instrumentada do solver e de PlanningJob é gerada exclusivamente no benchmark. Não há alteração da fronteira de busca, compactação, cache de resultados ou integração. Os dados são do Mono embarcado no Retooled, oito trabalhadores, uma execução de controle e duas da cascata por cenário. Não representam medianas de cinco execuções.

## Controle

O Parallel.ForEach externo distribui candidatas. Cada PlanningJob local tem Workers=1 e avalia as luas em série. GetThreadTimes somado por chamada no trabalhador registrou até oito chamadas simultâneas. CPU por chamada inclui as luas de um plano inteiro. O tempo de parede não pode ser somado entre trabalhadores. A granularidade de CPU do Windows recomenda usar as somas, principalmente para luas de baixo custo.

| Cenário | Fila + local | CPU-ms/chamada | Laythe CPU s | Vall CPU s | Tylo CPU s | Thatmo CPU s |
|---|---:|---:|---:|---:|---:|---:|
| Jool | 813 + 373 | 107,50 | 48,67 | 39,11 | 39,66 | — |
| Jool +100 | 699 + 366 | 109,80 | 41,22 | 38,16 | 37,53 | — |
| Neidon | 568 + 2.501 | 41,05 | — | — | — | 125,84 |

A fila sozinha consumiu 16,65 / 15,05 / 3,62 s de parede na fase lunar. CPU média da fila 109,68 / 113,42 / 33,92 ms. Os tempos por lua em METER incluem a soma de CPU, soma de duração dos trabalhadores em ms e contagem das tentativas Try. Não contam o replay de controle.

### L0 observado sem alterar escolhas

O script profile.py reproduz, sobre os dados gravados antes da otimização, o limite Energy da Etapa 1 com velocidade de entrada refinada. A comparação paralela usa o incumbente disponível no começo de cada lote de 32 ou de cada nível local, sem olhar para o futuro. Nenhum J observado ficou abaixo desse limite. Essa verificação não é prova de admissibilidade em SOI finita.

| Cenário | Só sequência na fila | Sequência e J5 na fila | Local |
|---|---:|---:|---:|
| Jool | 49 | 60 | 0 |
| Jool +100 | 88 | 104 | 0 |
| Neidon | 200 | 388 | 144 |

Em ordem serial idealizada, só a sequência cortaria 50 / 88 / 203 na fila. Em Neidon, as 2.501 assinaturas locais são todas distintas. A chave usa os bits de posição e velocidade locais na última fronteira do plano, UT de entrada, época final, periapsis, apoapsis, GM e estacionamento. Contexto de catálogo, destino e margens são constantes por processo. O resultado de zero acertos vale para essa amostra. Não há arredondamento.

## Intervenção

- Para um plano refinado, o limite superior de chegada é o menor de J5 e do incumbente da sequência, menos as manobras anteriores. A fase local compara com o centro validado antes da rodada. Um corte por lua não impede a captura direta. Uma candidata que já não pode entrar no ranking pode ficar com resultado parcial ou Bound. Nunca interpretar esse resultado como custo ótimo daquela candidata.
- O envelope analítico de energia original é mantido como diagnóstico. Para os cortes, Cascade.Bound inclui o termo de velocidade na SOI finita, deslocamento da lua durante a passagem e variação de potencial planetário. O limite não depende da trajetória da busca local. A meia passagem hiperbólica tem duração até raiz(2) vezes o raio de SOI dividido pela velocidade na fronteira, obtido da segunda derivada do quadrado do raio. A variação da velocidade lunar é limitada pela aceleração no periastro vezes o tempo de passagem. A diferença de potencial usa os dois extremos com folga radial. O limite monetiza energia pela velocidade máxima no periapsis baixo e deixa 1 m/s de folga numérica.
- Há também um piso geométrico de chegada circular. A órbita que retorna da lua alcança pelo menos R, o periastro orbital da lua menos a SOI e 10 m. Para periapsis p entre a órbita final e R, a velocidade inicial em p é pelo menos a da elipse de apoapsis R. A transferência até a órbita baixa cobra duas queimas. Em cada um de 128 intervalos uso separadamente o menor termo positivo e o maior termo subtraído. Para p maior que R, a segunda queima sozinha fornece o piso. Uso o máximo dos dois limites com margem. Os cortes são específicos do modelo testado, uma assistência e chegada circular sem mudança de plano. Os testes empíricos não certificam outros regimes.
- L1 usa uma tabela de 64 células de longitude relativa em torno da data nominal da lua. A chave de proximidade também considera velocidade, declinação e azimute. A ordem usa o custo das sementes próximas. Só há publicação de sementes validadas após o lote e em ordem determinística. O caso limits mantém os cortes e desliga as pistas de fase e as sementes.
- L2 tenta o instante relativo, ângulo e razão de periapsis de uma solução anterior e seis vizinhos. O resultado local nunca elimina a busca completa sem certificado. Mesmo quando bate o limite, o melhor custo da lua pode continuar desconhecido. Toda tentativa L2 desta rodada voltou a L3 com o estado do otimizador reiniciado. O corte entre luas usa somente o resultado completo de uma lua anterior ou o teto validado do lote.
- Em Jool, 1.226 de 1.234 e 1.066 de 1.072 tentativas quentes não bateram upper. Em Neidon foram 2.850 de 2.852. As demais 8, 6 e 2 também precisaram da varredura completa. A primeira previsão de lua acertou 1.058/1.145 e 934/994 entre resultados assistidos com pista disponível. A fase não reduziu o número de varreduras comparada ao controle limits. Em Neidon a única lua elegível torna trivial a ordenação.

| Caso | Planos cortados | Luas evitadas depois de entrar no solver | Por melhoria interna | Varreduras por lua antes → depois | Equivalentes CPU |
|---|---:|---:|---:|---:|---:|
| Jool | 19 | 2.228 | 35 | 3.558 → 1.273 | 500,1 |
| Jool +100 | 50 | 1.926 | 28 | 3.195 → 1.119 | 396,9 |
| Neidon | 208 | 0 | 0 | 3.069 → 2.861 | 2.495,4 |

Equivalentes = CPU acumulada do solver após os cortes dividida pela CPU média por plano do controle. A métrica inclui L2 e as luas tentadas na fila e na fase local, exclui o replay. Por contagem de Try normalizada, os dois casos Stock também falham, com 428 e 376. A meta de 150 não foi atingida. A consolidação do limite e da assinatura fora do solver entra no tempo fim a fim.

| Caso | Controle total | Cascata 1 | Cascata 2 | Freio da fila antes → depois (1) | Local antes → depois (1) |
|---|---:|---:|---:|---:|---:|
| Jool | 25,23 | 14,22 | 14,31 | 16,65 → 9,05 | 6,30 → 2,79 |
| Jool +100 | 23,17 | 11,59 | 11,69 | 15,05 → 6,87 | 5,83 → 2,41 |
| Neidon | 51,52 | 44,38 | 55,83 | 3,62 → 3,10 | 20,07 → 15,83 |

A coluna local inclui todo o refino. O custo da fronteira de Neidon oscilou entre 21,74 e 27,89 s sem mudança de algoritmo. Não há evidência de ganho estável em Neidon. A CPU das avaliações de Laythe na primeira data permaneceu perto de 50 s acumulados entre os trabalhadores e passou a dominar o custo.

## Perfil separado da fronteira de Neidon

Em front.txt o relógio amostra todas as 67.672.329 resoluções. O tempo de trabalhador é rateado pela duração real da região paralela, separando estimativas de Lambert 12,96 s, junção e cálculo de magnitudes 7,61 s, inserção e criação de registros 0,56 s e demais operações paralelas 0,66 s. A coordenação externa ocupou 0,90 s, total 22,68 s. Cinco ciclos do coletor registrados pelo profiler nativo do Mono somaram 0,383 s entre eventos 0 e 5, já incluídos nas outras parcelas. Não somar GC outra vez. A conta é uma aproximação de tempo de parede, não tempo exclusivo de CPU por função. O controle instrumentado independente sem marcar cada chamada de Lambert levou 23,99 s.

O pico incremental completo do controle ficou em 1.079,66 MiB. O processo isolado da fronteira chegou a 818,39 MiB residentes incluindo o runtime. A amostra máxima do heap gerenciado ao fim das camadas foi 763,57 MiB. A diferença de heap com 200 mil objetos mantidos vivos estimou 146,29 B por Link, ou 495,85 MiB para os 3.554.164 registros criados ao longo das cinco camadas. Para 348.281 nós com listas vazias, aproximadamente 210,15 B por nó ou 69,80 MiB. São estimativas de alocação, o conjunto vivo muda entre camadas. A camada 3 teve 3.978.548 e 4.150.484 posições de referência nas listas de saída e destino, aproximadamente 62 MiB juntas. O restante inclui dicionários, outras listas, referências, objetos já descartados, folga do heap e runtime. Não atribuir a diferença entre o pico final e o heap da fronteira exclusivamente às pernas. GetAllocatedBytesForCurrentThread retornou zero neste Mono, por isso não foi usado para dimensionar objetos.

Após aplicar os horizontes corrigidos e unir intervalos por camada, Stock tem 3.901.163 pernas temporais únicas e 6.841.758 ocorrências por profundidade. Neidon tem 64.634.256 únicas e 104.130.121 ocorrências. Nem todas recebem Lambert. Uma tabela densa a 8 bytes consumiria 29,76 e 493,12 MiB. Os registros seletivos de Neidon a 8 bytes custariam 27,12 MiB antes de toda a estrutura de recuperação.

## Verificação e próximos limites

check.py confere os hashes congelados, o top 5 em bytes, o replay independente pelo solver de produção, a igualdade das tentativas ordenadas entre duas execuções, as coberturas em bytes e as três enumerações independentes. A comparação candidato a candidato detectou 113, 123 e 208 custos alterados ou omitidos. Todos estavam acima do teto vigente, inclusive usando o custo do controle completo. Zero divergências nas 323 trajetórias das grades reduzidas, onde desativei apenas o corte por ranking para exigir comparação de todas as folhas, mantendo o corte interno entre luas. Os 649 Unknown continuam com limite zero. Nenhuma quantização foi introduzida.

A etapa 2B fica suspensa. Para a futura 2C, usar Half com u_lo e v_lo, maxTurnUpper arredondado para cima e minAngle para baixo. Calcular raio conservador por célula 16×16 incluindo as dobras. Se exceder 2× os prefixos, comparar 32 azimutes e 8 elevações concentradas na eclíptica antes de testar 12 bits. Nenhum desses testes foi executado nesta etapa.

## Reprodução

Na pasta benchmarks/Lunar2A, definir RET para a instalação Retooled. Precisa dos arquivos de LegDP e Corredor incluídos no pacote e do código do repositório em 5fc36b8. O GCC é usado apenas no perfil opcional de GC. A compilação usa o cache de dependências local.

```powershell
python3 generate.py
dotnet build Corridor.csproj -c Release -warnaserror -p:NuGetAudit=false -o out
$env:CASCADE='base'
python3 bench.py base
python3 profile.py
$env:CASCADE='lazy'
python3 bench.py lazy
python3 bench.py repeat
python3 fixtures.py out/Flight.exe
python3 coverage.py out/Flight.exe
python3 check.py
$env:CASCADE='limits'
python3 bench.py limits j0 j100
"size Neidon 0 opm" | python3 mono.py out/Flight.exe
"count Jool 0 stock" | python3 mono.py out/Flight.exe
"count Neidon 0 opm" | python3 mono.py out/Flight.exe
gcc -shared -O2 gcprobe.c -o gcprobe.dll
$env:FRONT='1'
$env:PROBE='1'
"audit Neidon 0 opm 3150" | python3 mono.py out/Flight.exe | Set-Content -Encoding UTF8 front.txt
```
