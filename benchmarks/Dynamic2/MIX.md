# Busca intercalada • dev experimental

## Método

O controle B1 já emprestava uma tentativa C para líderes ressonantes durante a cobertura. O restante do aprofundamento, a recuperação e o DSM ressonante aguardavam barreiras globais. A primeira colocada do dump veio desse C antecipado.

A variante A mede o controle. B antecipa o trabalho das líderes. C intercala B/C/D/E em proporção 4/2/1/1 de tarefas elegíveis, com redistribuição de filas vazias e refinamento balístico X. A duração desigual das tarefas faz a fração de tempo divergir da fração de admissões. Lotes lógicos de 16 estabilizam as decisões e podem deixar trabalhadores esperando pelo item mais lento. O grupo inicial tem prioridade integral. Não houve especulação durante A porque o grupo ocupa o orçamento de concorrência e a entrada antecipada disputaria recursos.

A ordem das líderes é revista entre lotes. As tentativas obrigatórias conservam os pais da busca de referência. Um resultado opcional entra no ranking de publicação e não alimenta recursivamente a própria otimização. Um pai diferente depois do aprofundamento pode justificar outra tentativa E. A chave distingue versão, razão, ramo e perna. X usa 36 perturbações temporais por origem elegível. Há trabalho convencional DSM adicional nas líderes habilitadas. O controle e as variantes preservam as equações de voo.

## Leitura das medições

Uma execução Mono por combinação, quatro flybys, seis trabalhadores por cenário, dois processos simultâneos em doze processadores lógicos. Catálogos de benchmark em UT 0, múltiplas sementes e DSM ligados. Houve carga concorrente de testes e compilação. Os tempos são observações sob carga. A duração do grupo inicial variou mesmo com trabalho fixo. A coleta interrompe apenas o ensaio aos 300 s. O mod segue até esgotar o trabalho ou intervenção do jogador.

Em mix, convergencia.html contém as curvas por posição. comparison.csv traz amostras acumuladas, eventos publicados por categoria, CPU em segundos de processo e variação do heap gerenciado. events.csv detalha as publicações. milestones.csv traz o pico incremental de processo, marcos e duplicações. O primeiro DSM publicado inclui DSM convencional do grupo inicial. O ganho ressonante é registrado separadamente. As frações usam duração das unidades concluídas após A. O rastreamento SEED detalhado foi habilitado na variante C. As outras variantes não permitem contar repetições de E por esse campo. Os ensaios de 300 s não certificam o ranking final.

## Neidon no OPM

Originais preservados em Kerbal Space Program OPM/GameData/MGA_PC/PluginData/dumps. Sessões UTC de 29/12/2026. Os três planos registram Thatmo. A primeira busca tinha DSM e múltiplas sementes desligados. O benchmark usa outro catálogo e outros parâmetros. Nenhuma semente dos dumps foi injetada na busca.

| Pasta | Rota após Kerbin | Versão | Razão | Total m/s |
|---|---|---|---|---:|
|20261229-192516-0183654Z|Eve → Kerbin → Kerbin → Jool → Neidon|C.28.3118.0|2:1|1454,9817745571|
|20261229-192603-7006435Z|Eve → Eve → Kerbin → Jool → Neidon|C.14.1072.1|2:1|2046,8911810232|
|20261229-192614-5505773Z|Jool → Jool → Sarnus → Neidon|A.22.2096.1|1:1|2152,9519976940|

Primeira rota, ramo 0, semente 3118. Órbita inicial a = 749930,095 m, e = 0,0284116121, i = 15°. Épocas UT em segundos na ordem da sequência, 13071838,980 / 16760623,497 / 25469626,518 / 43875827,391 / 69143023,433 / 560433548,725. Saída de cerca de 1101,142 m/s, mira 11,622 m/s, captura 342,218 m/s. Periastro lunar a 45,066 km de altitude e estacionamento a 15000 km de altitude em Neidon.

SelectedRoute.Refit com ressincronização a partir do dump reproduziu as duas primeiras chegadas com diferença de época zero e custo dentro de 1e-6 m/s. Na terceira, o estado posterior retorna GateC.Neidon=NoSolution. Retropropagando nave e catálogo até UT 13925,820000209, a terceira fecha com diferença de 2,15 microssegundos na chegada e menos de 1e-8 m/s no custo. A sensibilidade à época permanece. Esse replay offline não executa o PatchedConicSolver. Ver mix/profile.log.

## Resultados a 300 s

O fim do grupo inicial teve exatamente as mesmas 45 versões e custos nas três variantes em cada destino. Primeira publicação de C em 0,23 s para Jool e 0,27 s para Neidon. A primeira melhoria X ocorreu a 67,19 e 55,91 s. O primeiro ganho publicado de DSM ressonante veio a 225,90 e 72,68 s. O controle não iniciou E na janela. Nenhuma repetição detectada em 888 e 1256 chaves de tentativas e nas 78 e 115 chaves E rastreadas em C. Destas últimas, 14 e 51 foram antecipadas. Houve 7 e 10 refinamentos X adicionais. A cobertura consumiu 35,2% e 46,8% do tempo de trabalho medido pós-A.

Jool passou de 1211 sequências cobertas no controle para 385 na variante C. A quinta posição piorou 42,61 m/s. Neidon passou de 1424 para 535 de 6353 e melhorou nas cinco posições. A parada levou 10,0 e 13,85 ms. Picos incrementais 29,35 e 33,25 MiB. Os testes reduzidos completos passaram com DSM ligado e desligado, incluindo equivalência entre um e quatro trabalhadores. Ainda falta validar o término dos cenários grandes e o voo. Manter experimental.
