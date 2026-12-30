# Subdivisão local 2B

Experimento separado em benchmarks da dev, sem integração. O controle é LunarAudit/E1 a E5. Os arquivos de frozen são cópias inalteradas dos originais. A referência original antes dos cortes da 2A é Lunar2A/base. O relógio de parede mede fases no Mono do Retooled, oito trabalhadores, net472. Não comparar tempos da execução instrumentada com os tempos limpos.

## Auditoria 2B.0

A fila entrega uma única bacia à subdivisão, a primeira colocada já polida. O ponto central é reavaliado com o MoonBrake original. Cada um dos níveis 4 a 10 calcula o produto cartesiano dos deslocamentos −1, 0 e +1 em cada coordenada, exceto o centro, com amplitude do passo orbital dividida por 2 elevado ao nível. As variáveis são partida e durações. Não há Nelder–Mead adicional nos vizinhos. Cada nível termina antes de mover o centro. Por isso uma melhora muda o custo da primeira posição e nunca a identidade das cinco melhores sequências.

audit0/audit.csv inclui todas as 3.240 avaliações lunares da base. order conta avaliações lunares em ordem de publicação original, trial inclui os descartes anteriores, level e id identificam a região e o ponto. O centro de cada nível é a bacia. dims indica coordenadas alteradas, começando em 0 para partida. Essas contagens medem alterações conjuntas, sem atribuir causalidade a cada variável. originJ é o custo no centro e before o incumbente imediatamente anterior. Todos os custos estão em m/s. point é o modelo pontual, soi o resultado do refino, prefix as queimas antes da captura e J o total aplicado. deltaInter + deltaArrival = deltaJ. A parcela de chegada inclui captura, com ou sem assistência. deltaSaving separa a mudança na diferença entre SOI e J. rawInversion identifica uma melhora cujo custo SOI não superava o da vencedora anterior. Os tempos são por trabalhador em ms. pointMs faz parte de preMs. lambertMs atravessa as fases, incluindo o MoonBrake. As curvas em convergencia.svg usam o índice de avaliação, sem inferir a ordem de término paralela.

| Caso | Melhorias | Última | Restantes | Pior pontual que o centro | Inversões SOI |
|---|---:|---:|---:|---:|---:|
| Jool |10|355|18|6|3|
| Jool +100 |9|337|29|8|1|
| Neidon |7|2239|262|2|0|

| Caso | Ambos melhoram | Inter melhora | Só chegada melhora | Ambos pioram |
|---|---:|---:|---:|---:|
| Jool |10|15|124|224|
| Jool +100 |8|19|127|212|
| Neidon |12|119|344|2026|

Dessas 124, 127 e 344 com parcela interplanetária pior, respectivamente 2, 1 e 0 bateram o incumbente. Em Neidon, cinco melhorias mudam duas coordenadas, uma muda três e uma muda quatro. As sete avaliações são 680, 896, 908, 998, 1300, 1785 e 2239. A última altera as durações 3 e 4.

## 2B.1

prepare.py gera duas cópias locais para uma montagem experimental compilada com os outros arquivos do Core. O código de produção permanece intacto. O cache de arcos de MgaProblem usa início, duração e índice de perna dentro da mesma configuração. A implementação preserva Flyby.Radius, pois PrepareSearch normalmente selecionaria SearchRadius. O cache de flyby exige igualdade bit a bit dos dois vetores na mesma junção. Apenas a etapa pontual acessa esse workspace por trabalhador. O refino SOI recomeça sem resultados armazenados. A taxa de acerto pode variar com o agendamento. A comparação de todas as linhas TEST com a base inclui os pontos sem solução. O perfil contabiliza 1.680 → 912, 1.680 → 916 e 25.480 → 7.420 Lambert pontuais nas três instâncias. Só nas 2.501 candidatas de Neidon houve 837.880 Lambert pré-lunares fora da etapa pontual e 9.918.276 no freio. A redução no estágio pontual tem pouco peso.

## 2B.2 e 2B.3

A fila local separa e resolve os vizinhos unidimensionais, prioriza as combinações por custo SOI e variações observadas nos eixos, e atualiza o incumbente entre blocos determinísticos de 64. Estimativas nunca cortam pontos. A publicação segue os índices originais. Não há novo limite físico. A mesma grade requer 373, 366 e 2.461 avaliações completas, igual à 2A.1. Os 40 cortes de Neidon já existiam. As comparações isoladas reutilizam o ponto inicial da fila, sem recalcular a busca global.

O passo extra é aditivo, sobre o vencedor final dos sete níveis. dates move uma data absoluta de cada vez com compensação da duração seguinte. phase move a chegada por frações dos períodos orbitais de todas as luas elegíveis. Ambas usam os sete níveis, os limites individuais de MgaProblem e o orçamento de voo. both é a união sem duplicatas. A configuração integrada mantém a seleção das luas, grade de 605 pontos, 25 rodadas e L2 desligado. Em Stock, a chegada 827,826 s mais tarde venceu nas duas datas. Em Neidon a partida 5.991,891 s mais tarde compensada pela primeira duração venceu, mantendo as datas seguintes nominais. A perturbação apenas lunar de −598,521 s chegou a 2.447,382 m/s.

O teste final chama o executável de controle da 2A.1 em modo replay, que usa a física original. Os casos reduzidos verificam a fila global contra força bruta. A subdivisão é verificada separadamente por enumeração e comparação dos pontos dos sete níveis. Os limites contínuos não são certificados.

Para a 2C fica registrada a investigação da união de intervalos condicionados ao prefixo, sufixo e revisitas antes de materializar pernas. Não houve alteração na cobertura de Plock, Urlum ou revisitas.

## Reprodução

Na pasta LunarB, definir RET com a instalação Retooled, com os diretórios irmãos do repositório presentes. As cópias de PlanningJob e MeasuredBrake são as já geradas pela 2A.1. Para regerá-las usar generate.py detail seguido por generate.py grouped. Usar uma pasta sem resultados E1 a E5 para novas execuções limpas.

```powershell
python3 prepare.py profile
dotnet build Corridor.csproj -c Release -warnaserror -p:NuGetAudit=false -p:DefineConstants=PROFILE -p:LocalProfile=true -o bin0
```

```powershell
$env:ALL_LOCAL="1"
python3 local.py audit0 bin0/Flight.exe
python3 audit.py audit0
python3 prepare.py profile reuse
dotnet build Corridor.csproj -c Release -warnaserror -p:NuGetAudit=false -p:DefineConstants=PROFILE -p:LocalProfile=true -o bin1
$env:LOCAL_VARIANT="order"
python3 local.py audit1 bin1/Flight.exe
python3 audit.py audit1
Remove-Item Env:ALL_LOCAL
python3 prepare.py reuse
dotnet build Corridor.csproj -c Release -warnaserror -p:NuGetAudit=false -o binB
python3 variants.py order phase dates both
python3 curves.py
python3 effects.py
```

O perfil audit1 foi medido antes da mudança da ordem. Para reproduzir o perfil incremental na mesma ordem, usar LocalProfile=true e LOCAL_VARIANT=order nos dois perfis. Os comandos do benchmark integrado estão em final.ps1 e podem ser executados individualmente. overview.py separa o lote lunar local da fila subtraindo os respectivos cronômetros de parede. A precisão dessa diferença é limitada pelo arredondamento dos registros da fila.

## Decisão

| Caso | Inicial 2A.1 | Final 2B | Chamadas completas locais 2A.1 → 2B | Parede local 2B | Mediana total 2B | Pior total 2B |
|---|---:|---:|---:|---:|---:|---:|
| Jool |1789,43198|1789,40634|373 → 454|4,36|26,86|27,04|
| Jool +100 |1789,75901|1789,67090|366 → 450|4,20|22,20|22,41|
| Neidon |2447,54464|2446,66605|2461 → 2534|23,32|67,73|95,65|

Cinco execuções por cenário. 15/15 posições iguais ou melhores, 15 replays com erro zero, 323 caminhos sem divergência, 649 Unknown preservados e hashes estáveis por cenário. Nenhuma meta de desempenho passou. O controle é histórico. O freio da fila principal de Jool, inalterado em contagem e método, passou de mediana 7,67 para 17,11 s. O ambiente variou e não se pode atribuir toda a diferença à nova intervenção. A contagem estrutural mostra que a fila local não eliminou chamadas adicionais e as novas sondagens aumentaram a carga. Preservar o controle 2A.1 e os novos resultados para regressão. Não integrar.
