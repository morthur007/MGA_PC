# Auditoria lunar 2A.1

Experimento na dev. Os geradores leem o produto sem alterar seus fontes. A referência permanece em frozen com SHA256. Os cenários usam oito trabalhadores, net472 e o Mono embarcado no Retooled. Os custos congelados têm a precisão completa dos replays.

## L0

O script profile.py da 2A conta candidatas por lote no arquivo base. Em Jool são 49 por sequência e 60 ao considerar também J5 (11 adicionais). Em Jool +100 são 88 e 104. Em Neidon, 200 e 388 na fila, 144 e 144 na subdivisão. Essas estimativas aplicam o limite da grade do traço. A cascata usa outro cálculo em Cascade.Bound para órbita circular. Ele contempla o raio finito da SOI, o movimento da lua, a variação do potencial, a velocidade de mira e a transferência final. Só elimina toda a avaliação quando nenhuma lua elegível pode competir. Por isso cortou 19, 50 e 208 (168 + 40). Em Jool restaram 794 + 373 avaliações de Laythe, 91 de Tylo e 15 de Vall. A soma de 1.273 conta pares candidata/lua.

## Perfil

profile.csv separa seed, scan e pattern. Não há fase independente de refino final. Cada rodada do pattern search refina o resultado. Os tempos em Seconds são acumulados dos trabalhadores com instrumentação detalhada. A cobertura é a razão desses tempos sobre o tempo dos trabalhadores, não uma amostra direta de ciclos da CPU. Propagation exclui as propagações que estão em Ephemeris. ValidateSeconds exclui os dois grupos anteriores. Success conta melhorias aceitas. As tentativas descartadas pelo custo não passam por toda a validação e não se pode declarar quantas dessas seriam fisicamente válidas. Turn agrupa as restrições de geometria da passagem e saída. Não há teste isolado de θ. Os campos lambert por motivo atribuem todas as chamadas de uma tentativa ao seu desfecho. O histograma inclui iterações do fallback.

A primeira varredura de cada data já compartilhava o estado da lua e o primeiro arco. Os cinco arcos seguintes mudam o ponto de chegada. A propagação e as efemérides dos testes de segurança predominam. Por isso a intervenção mantém Lambert e o solver de reserva intactos. A variante E move constantes e seno/cosseno para fora das repetições e adia a validação física dentro de cada conjunto fixo. A grade de 605 pontos é um conjunto. Cada uma das 25 rodadas de 6 pontos é outro. Os pontos só dependem da vencedora da rodada anterior. A fila local ordena por score e posição original e testa até encontrar o primeiro válido. Assim uma falha só elimina aquele ponto, e uma igualdade preserva a ordem original. Nenhuma mudança nas equações, limites de passe propulsado, grade ou resoluções. Sem MoonRegion. Nenhum teste usa o nome de uma lua para tomar decisões.

## Medições

A é a cascata anterior. B desliga L2 e usa ordem natural, mantendo o cálculo da tabela. C desliga L2 e mantém a previsão da ordem. D usa ordem natural e dispensa a tabela. E aplica a intervenção a C. runs.csv registra cada execução limpa em processo separado e medians.csv mostra o número de repetições. CPU é a soma dos tempos de thread medidos no escopo lunar, com resolução limitada de GetThreadTimes. As equivalentes dividem pelo custo médio de CPU da base 2A de cada cenário. lunar soma os lotes paralelos da fila e da subdivisão. rest é a diferença por execução. As medianas independentes podem não somar. O perfil detalhado e o contador de alocações são execuções separadas.

## Neidon

domains.txt documenta exclusões só para diagnóstico. O horizonte antigo de 500 milhões de segundos dá 7.809.591 pernas após a poda temporal, contra 10.459.691 antes dela no estudo antigo. A soma dos máximos por sequência leva o horizonte a 7.599.322.400 s. Há 64.634.256 pernas únicas e 104.130.121 contando camadas. Os 67.672.329 Lambert podem repetir pernas entre profundidades. A fronteira materializa 3.554.164 links (5,25% dos cálculos). Sem revisitas ficam 14.755.564 pernas. Sem Plock, 20.802.111. Limitando Plock a uma visita, 58.631.803. Sem Urlum, 44.298.181. Efeitos sobrepostos, sem soma direta.

O perfil de alocação opcional em *.alloc registra bytes alocados por tipo, inclusive arrays substituídos. Os 3.554.164 Link alocam 488,09 MiB a 144 bytes por objeto. Node, listas iniciais e Node[] alocam 69,08 MiB. Os números de 495,85 e 69,80 eram estimativas. Entre os demais itens, Link[] das duas direções alocam 82,39 e 91,56 MiB, listas adicionais 23,15 MiB, dicionários 26,71 MiB, alcance temporal 13,29 MiB e o resto da preparação 8,17 MiB. O total alocado pode exceder o pico. Só as capacidades dos dois lados da camada 3 carregam 62,02 MiB de referências, fora cabeçalhos. Os 197,92 MiB residuais da amostra antiga incluem objetos aguardando coleta. Não há atribuição exata por tipo daquele instante sem snapshot simultâneo.

## Reprodução na raiz deste diretório com RET apontando para o Retooled

Em PowerShell, definir a variável RET, manter os diretórios irmãos do repositório e executar na ordem indicada. A DLL opcional de contagem de alocações só é usada por allocation.py. Para regenerá-la, usar gcc -shared -O2 allocation.c -o allocation.dll. O benchmark normal dispensa essa DLL. run.py reaproveita saídas concluídas, portanto usar uma cópia sem as pastas de resultados para repetir.

```powershell
python3 generate.py detail
dotnet build Corridor.csproj -c Release -warnaserror -p:NuGetAudit=false -o out
python3 run.py detail
python3 report_profile.py
python3 generate.py
dotnet build Corridor.csproj -c Release -warnaserror -p:NuGetAudit=false -o allocbin
$env:EXE="allocbin/Flight.exe"
python3 run.py A1 B1 C1 D1 C2 C3 C4 C5
python3 generate.py grouped
dotnet build Corridor.csproj -c Release -warnaserror -p:NuGetAudit=false -o finalbin
$env:EXE="finalbin/Flight.exe"
python3 run.py E1 E2 E3 E4 E5
$env:CASCADE="E"
New-Item -ItemType Directory -Force lazy
python3 fixtures.py finalbin/Flight.exe
python3 coverage.py finalbin/Flight.exe
python3 check.py
python3 summarize.py
```

## Resultado

C e E t?m cinco execu??es limpas por cen?rio. A, B e D s?o controles estruturais de uma execu??o cada. N?o inferir ganho de tempo entre esses tr?s a partir de uma ?nica execu??o. A pasta interrupted preserva os registros substitu?dos nas medi??es por interrup??o do ambiente (Neidon 389,77 s e Jool +100 1.062,14 s). A compara??o C versus E mede invariantes e valida??o por rodada juntas.

Medianas de E em segundos

| Caso | CPU lunar | Parede lunar | Restante | Total | Equivalentes |
|---|---:|---:|---:|---:|---:|
| Jool |40,59|9,32|3,25|12,57|377,60|
| Jool +100 |31,44|6,91|3,08|9,99|286,31|
| Neidon |77,48|11,88|36,83|48,71|1887,53|

O L2 dispensou zero varreduras. Em E, a CPU de Laythe ficou em 37,41 s contra 62,30 s em C. A meta de 12,13 s falhou. Encerrar a interven??o aqui e priorizar a redu??o de candidatas na 2B. As linhas TRY e TEST de E coincidem com C. Para o controle sem cascata, as diferen?as de custo se restringiram ?s candidatas dominadas nos limites dos respectivos lotes. A valida??o ? emp?rica e n?o certifica o ?timo cont?nuo.
