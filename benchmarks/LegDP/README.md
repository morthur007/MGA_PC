# LegDP • critérios prévios

Somente experimento, sem DSM. Portão 1 passa com ≥90% de erros circulares estritamente menores que 5°, incluindo ausências como falhas. Inspecionar todos os demais. Portão 2 exige zero L > J + 150 m/s entre os cinco melhores por caso e projeção ≤96 MiB. Ausência de L conta como infinito. Medir descartes sem mínimo e investigar diferenças grandes por replay independente. Não interromper o segundo teste se G falhar.

## Decisão

**Portão 1 aprovado na amostra.** 65/71 (91,55%) ficaram abaixo de 5°, sendo 47/52 Stock e 18/19 OPM. Todas as sementes voltaram ao custo de referência com desvio inferior a 0,005 m/s. Jool como destino Stock teve 7/7. Jool como corpo repetido teve 13/16. Avaliar G como semente adicional em ensaio separado, sem veto de viabilidade. Ver [diagnóstico por caso](G.md).

**Portão 2 reprovado por memória.** As 35 posições do top 5 satisfizeram L ≤ J + 150 e ficaram abaixo do corte J5 + 150 nos sete cenários. A ordem bruta difere. Por exemplo, na segunda data de Jool o vencedor está em 23º por L. Seria incorreto fechar só as cinco primeiras estimativas. Não avançar à substituição do motor com a representação atual.

O corte hipotético reteria 2.380 de 13.619 pares cenário–sequência. Dos 11.239 excluídos, só 4.982 têm L finito acima do corte. Outros 6.257 não têm caminho na grade. Não há prova de que possam ser descartados. Em 302 referências com J conhecido, 24 ficaram sem L e quatro excederam J + 150 com L finito. As 28 violações ficaram fora dos melhores cinco. A falta de um caminho na grade deve ser tratada como incerteza, especialmente em sequências longas. O tamanho do corte usa J5 conhecido a posteriori. Uma busca real ainda teria de obter esse incumbente.

Os três controles com maior diferença finita em Jool 0 baixaram J em 318,06, 1.731,07 e 1.435,97 m/s. Restaram 7.513,73 a 12.122,58 m/s entre replay e L. Parte do desvio é qualidade do gabarito. Não se demonstrou que o restante seja realizável. Os controles não substituem o gabarito nas estatísticas.

## Por que algumas sequências se perderam

Resultados de diagnostic.txt com a grade e ε nominais mantidos na comparação principal. As ampliações pontuais abaixo são controles separados.

- Stock, Kerbin → Jool → Jool → Duna. O replay exige 172,04 milhões de segundos na data inicial. A 120 milhões nem desativar o filtro angular produz caminho. A 240 milhões, L = 2.942,98 m/s já com 1°.
- Stock, Kerbin → Duna → Eeloo → Dres → Jool. O replay convencional reproduziu 8.546,04 m/s em 135,47 milhões de segundos. Aos 120 milhões, L é infinito com 1° e 5.795,44 m/s com 5°. Aos 240 milhões, L é 5.940,08 m/s com 1°.
- Stock, Kerbin → Jool → Eeloo → Jool → Duna. A trajetória original usa 80,65 e 80,70 milhões de segundos, dentro do orçamento. No primeiro cenário, 5° ainda não bastam. Ao retirar a restrição angular, surge L = 4.535,22 m/s. A grade antes de limitar a duração acumulada tinha caminhos mais longos. Há interação entre o filtro geométrico, a duração admissível e os predecessores retidos.
- OPM, Kerbin → Neidon → Sarnus → Sarnus → Jool. A trajetória de referência cabe no horizonte final. Com 1°, L = 3.675,27 contra J = 2.964,01. Com 5°, L cai a 2.845,33. A mudança de folga é suficiente para recuperar o limite neste exemplo.
- OPM, Kerbin → Sarnus → Sarnus → Plock → Sarnus → Jool. O replay usa 1.749,58 milhões de segundos. A 960 milhões, 1° e 5° falham. A 1.920 milhões e 1°, L = 3.014,40 contra J = 2.791,27. Ainda excede ε em 73,13 m/s. Ampliar o horizonte não resolve tudo.

## Memória e próximos passos

Com horizonte inicial, a tabela e a travessia em profundidade usam menos memória que reter todos os prefixos. A projeção de armazenamento esparso mais tabela e quatro custos futuros chega a 115–119 MiB em Jool e 145–146 MiB em Duna, mesmo antes da fila. Em OPM o horizonte precisou crescer três vezes, e a tabela final por si só atingiu 458 MiB de heap incremental. A execução mede os blocos residentes, sem cache com descarte. O teto de 96 MiB foi tratado como critério de aprovação, não como limite de alocação do benchmark. A projeção não aplica o corte W + H, que exigiria o portão 3.

Antes de retestar o portão 2, recomendo blocos por faixa temporal sob demanda com limite de memória, recomputação de prefixos e controle separado de duração e custo para trajetórias com origens temporais diferentes. Medir de novo quantas referências desaparecem por horizonte e por curva antes de adotar poda definitiva. O tempo das junções é o da enumeração completa, não uma previsão do tempo com fila. Ver [resultados por cenário](RESULTS.md).

## Execução

Use no Windows o Mono de 64 bits do Retooled em processo separado. Na raiz do repositório, com RET apontando para a pasta do jogo, execute em PowerShell

```powershell
Set-Location benchmarks/LegDP
dotnet build Flight.csproj -c Release -warnaserror
# Opcional, para gerar novamente a referência OPM. Aguarde vários minutos.
'gold Jool 0 opm' | python3 mono.py bin/Release/net472/Flight.exe | Out-File -Encoding ascii reference/Opm.txt
python3 run.py phi grid
'retry Jool 0 stock Kerbin-Duna-Kerbin-Duna-Dres-Jool Kerbin-Duna-Dres-Duna-Dres-Jool Kerbin-Eve-Kerbin-Eve-Duna-Jool' | python3 mono.py bin/Release/net472/Flight.exe | Out-File -Encoding ascii replay.txt
python3 inspect_routes.py | Out-File -Encoding ascii diagnostic.txt
python3 analyze.py
```

O projeto compila como Flight para acessar o Core interno e vincula os dois arquivos KSP do estudo anterior. Não integra a solução do produto. O lançador mono.py e o catálogo Stock Input.cs são cópias do experimento SharedGrid. Opm.cs contém somente os estados orbitais e parâmetros físicos do snapshot 20261223-005147-8950105Z. Os rótulos 0 e 2160000 são deslocamentos em segundos desde o snapshot, com partida liberada 120 s depois. Jool usa a captura circular a 15.000 km do gabarito. OPM usa Jool como destino, com Sarnus, Urlum, Neidon e Plock no catálogo. Os números de OPM não representam todos os destinos externos.

Os seis arquivos Stock reproduzem o gabarito anterior. B identifica rotas convencionais devolvidas pela busca existente, G a vencedora de cada sequência ressonante que fechou. Em OPM a busca de referência usa o mesmo produto, com orçamento de tempo int.MaxValue e oito trabalhadores. A fila concluiu 1.672/1.672 sequências. A busca convencional do gabarito mantém DepthBudget. J só existe nas sequências devolvidas, não é ótimo global. J é a soma dos nós, após a seleção lunar. J5 é o quinto menor J por sequência.

## Medição

- Gate.cs reproduz a semente, confere o custo e lê as assíntotas da solução finita. A base é a de ResonantReturn.Cone no primeiro periapsis. O ângulo efetivo vem de atan2 das projeções de v∞ de saída. O cálculo de G usa p e q do fechamento para isolar o erro da aproximação. Procura mudanças de sinal a cada 0,05° com 46 bisseções e rejeita curvas que extrapolam o intervalo entre rmin e a SOI. Raízes tangentes sem troca de sinal podem escapar. O indicador usa a raiz admissível mais próxima, portanto é otimista para uma busca sem conhecimento de φ. A coluna errorActualCone altera somente cos α para o valor medido, como controle diagnóstico.
- Table.cs monta por par de corpos e chegada uma faixa de partidas, com acesso inverso pelo índice. O passo é P/N, incluindo o retorno inteiro. Guarda os dois vetores em 12 bytes e apenas p nos pontos internos. Reserva armazenamento independente para valores fora de int16. O erro usa a maior segunda diferença vizinha dividida por oito, com 1,5 de fator e mais 1 m/s para arredondamento vetorial. Acima de 100 m/s, insere o meio e subdivide até três níveis. Os subintervalos herdam o mínimo dos custos das pontas da célula original. O cone envolve as direções das pontas, inclui a barra de erro e 1° de folga. Essas escolhas são aproximações, sem prova de inclusão para todo o intervalo.
- Join.cs percorre a árvore em profundidade, compartilha a camada até concluir os filhos e libera então a referência. O estado da perna contém custo float32, índice do predecessor e índice da partida. Guarda uma camada balística adicional antes de um possível par e exige distância zero também depois do par. O teste composto usa a interseção analítica das calotas, sem exigir raiz de G na grade. O resultado toma o menor L das duas razões. Limites de duração por perna seguem MgaProblem, incluindo a extensão para corpo revisitado. No destino, testa a duração da missão pelo índice de partida herdado contra Arrival.Budget nas convencionais e OrderedSearch.Budget nas ressonantes. Sem fronteira de Pareto, um predecessor de custo maior com partida mais tardia pode ser perdido. O experimento calcula L, sem gerar candidatos polidos da grade. Não implementa H, fila nem cascata.
- A captura usa a energia da órbita pedida e o raio seguro do catálogo no denominador. Para cada lua massiva, o máximo analítico em w ocorre em sqrt(μ_lua/rp) limitado ao intervalo permitido. A alternativa direta também é avaliada.
- Cada caso usa processo novo, oito trabalhadores no máximo. Cronômetros independentes de tabela e junções. O pico do heap é amostrado pelo GC após cada bloco e prefixo, acima da base após coleta. RSS é o pico acumulado do processo Windows ao fim de cada fase, incluindo o Python e o Mono, medido por GetProcessMemoryInfo. Não se somam heap e RSS. DFS mede só os vetores de rótulos no caminho ativo. Todos soma todos os vetores alocados por prefixo, inclusive espaços vazios, se fossem retidos. A projeção esparsa inclui os dois tipos de camada e separa 1:1 de 2:1. Nem a projeção nem o heap representam o pico de uma fila implementada.
- As três tentativas adicionais usam as três maiores diferenças finitas de Jool na época inicial. Cada sequência recebe sementes 501–508, 96 gerações, até 12 candidatos por semente, refino finito, rejeição de encontros lunares incidentais e Polish. O melhor replay independente testa a qualidade de J, sem inferir a alcançabilidade de L.

## Artefatos

- RESULTS.md traz os percentis, os resultados por caso, a posição de cada referência na ordenação por L, as violações e o uso de memória.
- G.md documenta os seis desvios e uma proposta de teste separada.
- phi.csv contém as 71 comparações, com deslocamentos temporais em segundos e ângulos em graus. bounds.csv contém os 302 pares J e L conhecidos, inclusive os ausentes. A coluna duration é a duração do rótulo de menor custo, em segundos.
- grid-*.txt contém toda a enumeração, inclusive sequências sem gabarito. As linhas L registram sequência, custo em m/s, duração em segundos e razão vencedora (zero para convencional). Os arquivos das ampliações anteriores de OPM ficam em .log. Nas linhas MEM, os campos são fase, segundos, pico amostrado do heap incremental em bytes, pico acumulado do conjunto residente em bytes e heap incremental no fim da fase.
- replay.txt contém os controles com sementes novas. diagnostic.txt testa sequências fixas variando horizonte e folga de curva. A folga de 180° é um controle diagnóstico que desativa o teste angular e preserva a condição de velocidade e o domínio do cone. Esses controles ficam fora dos resultados do portão.
- Para a execução principal, run.py amplia o horizonte sempre que algum dos cinco menores L usar mais de 90% do tempo. Use um processo por vez ao medir tempo e memória. A projeção cobre uma representação explícita dos prefixos. A compactação ou a poda pela futura fila mudaria esses números, sem garantia de manter o ranking.
