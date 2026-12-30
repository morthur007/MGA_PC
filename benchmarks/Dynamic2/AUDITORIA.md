# Busca dinâmica experimental • dev 5fc36b8

Os ZIPs usam as cópias isoladas em benchmarks/Dynamic2. O diff mostra a diferença acumulada para o produto, inclusive as alterações da busca dinâmica já aprovada. Nesta rodada foram alterados a apresentação do progresso, a coleta opcional e os auxiliares de medição e empacotamento. O contador de operações é gerado apenas em micro/. O algoritmo, as sementes e a física dos ZIPs continuam os da revisão aprovada.

## CPU

No ensaio longo anterior, 671,75 s de CPU em 696,80 s representam 0,96 processador ocupado em média. Com 12 trabalhadores foram 2.662,61 s de CPU em 251,34 s, ou 10,59 processadores. O consumo acumulado sobe 3,96 vezes porque o paralelismo efetivo cresceu 10,99 vezes e a duração caiu apenas 2,77 vezes. Isso descreve o efeito e não identifica uma causa de hardware.

Reprodução em PowerShell na pasta Dynamic2, com RET apontando para o Retooled, usando python3 micro.py e depois python3 instrument.py. Para novas amostras use uma cópia sem as pastas short e timed pois o executor reaproveita logs concluídos. Mono, Jool inicial, até dois flybys, intermediários Kerbin, Eve e Duna. Sete sequências convencionais e duas ressonantes, nove sequências únicas, 24 visitas nas fases, 32 tentativas. Não há cobertura B restante neste recorte. Não foi repetida a bateria completa.

|Trabalhadores|Parede s|CPU s|
|---|---|---|
|1|11,15 e 22,67|10,88 e 21,98|
|4|8,18|28,50|
|8|7,81|33,50|
|12|5,69 e 7,71|22,13 e 34,03|

Todas as execuções registraram 121.216 avaliações DE, 2.704 gerações efetivas, 1.720.633 entradas em LambertIzzo.Run, 144 chamadas Close, 123 MoonBrake.Solve e 10.889.353 KeplerPropagator.Propagate. Os contadores por thread são somados ao final. O número de trabalhadores não multiplicou as operações nesse recorte. O hash de todas as versões finais do ensaio completo anterior também coincidiu de 1 a 12 trabalhadores.

No ensaio separado timed, aquisição acumulada do lock de publicação e progresso (incluindo custo do relógio) em 1, 8 e 12 ficou em 0,24 / 0,25 / 2,34 ms. As tarefas de cálculo somaram 14,24 / 33,62 / 43,70 s de parede sobrepostas para 14,14 / 32,44 / 41,97 s de CPU do processo. GC geração zero registrou 79 / 77 / 72 coletas. O caminho de espera por redução de trabalhadores não foi acionado. A distribuição usa Interlocked e sincroniza no fim de cada Dispatch. Há barreiras entre as tentativas iniciais e entre fases. O recorte não ocupa 12 CPUs continuamente, pois algumas rodadas têm só quatro tarefas. Não há evidência de que a trava de publicação explique o excesso. O tempo por unidade de cálculo cresceu e variou até no teste serial. Não separei frequência, contenção de cache, GC, espera interna do runtime ou concorrência do sistema com contadores de hardware. A causa dos 3,96× continua parcialmente aberta. Ambiente i5-1335U, 12 lógicos, sem quota rígida detectada, nenhum teto novo.

## Consulta e IMGUI

O pico antigo media a leitura junto com composição de strings e possíveis pausas de escalonamento ou GC. A referência do ranking é volátil. A legenda PT/EN agora é preparada nas publicações e mudanças de progresso, com atualização ordinária espaçada em 200 ms. A idade exibida pode ficar defasada durante uma tentativa longa sem eventos. O leitor só escolhe uma das strings prontas. A lista de cartões fica em tarefa separada durante a entrada de resultados. Mudar ordenação, idioma ou filtros ainda pode invalidar cartões no fluxo manual. O desenho começa com seis cartões e cresce de seis em seis.

Teste de leitura com 4.096 referências sintéticas repetindo as sete rotas reais após a busca. São 100.000 leituras por teste e 32 construções de Board, após aquecimento. Unidades em ms.

|Consulta|P50|P95|P99|Máximo|
|---|---:|---:|---:|---:|
|Ranking|0,0001|0,0001|0,0001|0,0836|
|Legenda|0,0001|0,0001|0,0001|0,0495|
|Ambos|0,0001|0,0001|0,0001|0,0602|
|Formatar texto sintético|0,0037|0,0076|0,0093|1,9305|
|Reconstruir cartões e ordenar|38,75|53,67|64,34|64,34|

As leituras típicas estão no limite de resolução do relógio. A reconstrução custa dezenas de ms, mas a medição histórica de 58,35 ms não incluía Board. Não há evidência para atribuir o pico a essa reconstrução. Nos seis testes reduzidos durante busca o máximo combinado foi 0,0619 ms. Falta medir milhares de resultados reais sob pressão do GC, Layout, Repaint, F5/F9 e aplicação no jogo. O CSV captura o tempo dentro do OnGUI do mod, não a renderização total da Unity. A instrumentação opcional reserva até 30 mil amostras, grava fora da thread principal e acrescenta seu próprio custo. Use a mesma coleta na referência sem busca.

## Validação

324 testes passaram, verificação de 418 pares de localização e 398 referências, compilação Classic e Retooled com avisos como erros, conferência dos DLLs contra os builds, CRC dos ZIPs e git apply --check. Para empacotar execute python3 package-test.py após compilar cada alvo com -t:Rebuild -o exp/Classic ou -o exp/Retooled. Nenhum teste em jogo foi executado.
