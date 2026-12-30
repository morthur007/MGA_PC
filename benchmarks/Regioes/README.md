# Regiões • diagnóstico e cobertura convencional

Experimento em dev 5fc36b8. O diretório Corredor é o oráculo preservado. Nenhuma busca aqui muda a física do produto. O código da Etapa 2 não foi iniciado.

## Etapa 0

J5 corresponde ao quinto custo final do corredor anterior para cada cenário. Uma região competitiva neste diagnóstico é um prefixo datado visitado pela reconstrução com custo de ida mais H dentro do corte, antes da expansão do próximo corpo. A métrica inclui folhas e pode incluir prefixos que falham depois. Um estado é um par perna e profundidade. Primeiro calculo W com ângulo. Em seguida comparo H normal e H sem ângulo sobre as mesmas pernas. A reconstrução de ambas exige os ângulos exatos.

| Caso | J5 | Estados com → sem | Prefixos com → sem | Sequências com → sem | Caminhos completos com → sem |
|---|---:|---:|---:|---:|---:|
| Jool | 2620,15 | 1069 → 11518 | 5421 → 179818 | 11 → 11 | 2665 → 2665 |
| Jool +100 dias | 2673,77 | 1388 → 12639 | 7593 → 211662 | 14 → 14 | 3631 → 3631 |
| Neidon | 2964,85 | 507 → 4730 | 3302 → 28989 | 19 → 19 | 1489 → 1489 |

Nos horizontes antigos, a propagação do número mínimo de pernas nas duas direções antes de Lambert marcou 235.723 de 2.105.783 pernas em cada Stock e 2.638.910 de 10.459.691 em OPM. São descartes comprovados nessa relaxação temporal. O diagnóstico materializa também as pernas marcadas para preservar a comparação com o oráculo. A etapa seguinte aplica a triagem antes de resolver as transferências em horizontes distintos.

O aumento de 33,2×, 27,9× e 8,8× nos prefixos justifica reservar a alternativa de dois bytes por perna sobrevivente, um por extremidade com direção octaédrica 16×16. Essa alternativa não foi implementada nem medida.

Os arquivos .zero contêm os contadores e o replay das três antigas rejeições por LunarPolicy. A primeira entrou na região de influência de Mun ao sair de Kerbin, a segunda com a de Ike em Duna e a terceira com Ike e com Mun no retorno. Os registros informam corpo, índice do encontro (zero para partida) e UT. Entrada em SOI não implica impacto.

## Etapa 1

- Domains usa os limites de cada sequência de MgaProblem, incluindo revisitas, e restringe a soma pelo orçamento total. São 781 sequências em Stock e 4.681 em OPM. O horizonte máximo soma à janela aproximadamente 523,307 e 7.599,322 milhões de segundos, respectivamente. Reach propaga conectividade temporal em ambos os sentidos sem Lambert. A união de janelas por par e profundidade pode admitir caminhos impossíveis, verificados na recuperação.
- A representação ainda é vetorial. Para não materializar integralmente os horizontes maiores, a referência corrigida usa uma fronteira de predecessores por camada em vez de armazenar os vetores de todas as pernas. W de cada perna é o menor prefixo relaxado no grafo datado. A fila fixa o sufixo e divide regiões disjuntas pelo próximo predecessor até obter as escolhas completas. Não há truncamento por quantidade de candidatas, sequências ou tamanho da fila.
- Primeiro avalio bacias distintas. A chave usa sequência e épocas arredondadas em grupos de quatro passos do corpo. Vizinhas entram em uma segunda fila. Se houve encontro incidental na bacia, adio as outras tentativas e retiro da disputa aquelas cujo custo de grade excede J5. As demais seguem até J5 + 150. Essa margem é empírica. Os lotes determinísticos têm 32 tentativas e até oito trabalhadores. O teto inicial de construção por custo de grade é 2.750, 2.700 ou 3.150 m/s. O teste exige que ele cubra J5 + 150 ao fim de cada caso.
- A energia lunar usa o máximo global da expressão em w e a velocidade máxima da lua no periastro. O ranking usa Refine, a varredura de encontros incidentais e Polish em cada sobrevivente. O produto continua como juiz final. Os arquivos .full registram TRY, motivos de rejeição, primeiras classificadas BEST, uma fase local TEST e o BEST atualizado. O código não usa as soluções de referência para escolher sementes das buscas completas.
- A primeira posição foi a única que ficou acima das metas em Stock. Como teste isolado, a mesma regra de subdivisão local foi aplicada à vencedora dos três cenários. A partir dos tempos polidos, investigo vizinhos com deslocamentos −1, 0 e +1 por coordenada, em passos do respectivo corpo divididos por 2 elevado a 4 até 10. Cada nível parte do melhor resultado anterior. Não reexecuto Nelder-Mead nessa varredura. Refaço o refino físico e o freio. Essa fase é cara e explora só a vizinhança da vencedora.
- O campo continuous_lower nos CSVs de cobertura é um limite de segurança independente para segmentos sem certificado de variação. Vale zero quando não há prova, inclusive para duas pontas falhas. Ele não é a prioridade da fila discreta. A etapa não cobre continuamente os intervalos entre os pontos amostrados. Um encontro incidental observado não demonstra impossibilidade da região. Nenhuma garantia de ótimo contínuo foi usada para declarar sucesso.
- A enumeração independente nas grades induzidas por datas do top 5 antigo considera todas as recombinações permitidas entre os nós selecionados, sem limite de custo. É o único modo em que GridSearchExhausted pode ser verdadeiro. Nas instâncias de produção simuladas, permanecem falsos GridSearchExhausted e ContinuousBoundsCertified. Para os replays, cada vetor polido candidato volta a passar por Refine, validação e freio em um processo separado por cenário.

## Os 650 infinitos anteriores

Os CSVs de cobertura classificam todas as 1.211 sequências por data. As máscaras registram existência de datas que satisfazem o tempo, antes e depois da correção do horizonte. Para os retornos, os bits 1 e 2 indicam um e dois períodos. Só se verificou a duração dos retornos, sem implementar a aresta ressonante. A viabilidade física vem de soluções conhecidas. Um limite desconhecido não se torna infinito.

| Caso | Válida conhecida | Unknown com datas antigas | Unknown só com horizonte corrigido | Sem classificação |
|---|---:|---:|---:|---:|
| Jool | 1 | 253 | 76 | 0 |
| Jool +100 | 0 | 244 | 76 | 0 |

A testemunha é Kerbin–Duna–Eeloo–Dres–Jool, com 8.417,62 m/s no acervo. O experimento não afirma ter reencontrado essa rota cara na fila do top 5. Para os demais 649 casos permanece desconhecida a viabilidade física. Em particular, tempo suficiente na grade não prova viabilidade angular.

## Reprodução em PowerShell

Usar a pasta benchmarks/Regioes com RET apontando para a instalação KSP Retooled. O projeto usa os snapshots e o lançador base do LegDP. A compilação usa o cache local sem a auditoria online de pacotes. Nenhuma nova dependência.

```powershell
dotnet build Corridor.csproj -c Release -warnaserror -p:NuGetAudit=false -o out
python3 zero.py
python3 coverage.py out/Flight.exe
python3 fixtures.py out/Flight.exe
python3 baseline.py
python3 results.py
```

A saída ranking.csv compara os mínimos por posição das duas referências em precisão completa. O replay usa a tolerância de 0,00001 m/s. Os vetores ao final de cada linha são instantes relativos de partida seguidos por durações, antes e depois do polimento.

## Ajustes registrados para as etapas seguintes

Em H, inicializar com 65535, reservar zero para um limite válido e usar Radius[0] igual a zero. Calibrar o passo por corpo pela magnitude deslocada calculada como s² / (sqrt(s² + vesc²) + vesc). Consultar os bins entre qLo−1 e qHi+1 inclusive, com recorte nas extremidades. Usar preenchimento direto e globalMin antes de considerar uma árvore. Quando a largura da faixa atingir o menor tempo de voo, escrever em scratch e publicar após a barreira. Recalcular W por prefixo sob demanda. O crescimento da fila observado na Etapa 0 deve acompanhar qualquer medição escalar.

## Resultado da Etapa 1

Cada cenário rodou uma vez em processo próprio, Mono do Retooled com oito trabalhadores. Tempos em segundos. A fronteira inclui Lambert e junção vetorial. O tempo de fila inclui refino e freio das sementes discretas. A fase local inclui todos os seus próprios refinos e freios. A memória incremental é a diferença entre o pico residente do processo e o residente inicial do lançador.

| Caso | Temporal | Fronteira | Fila | Refino na fila | Freio na fila | Local | Total | Pico incremental MiB |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| j0 | 0.073 | 0.292 | 18.644 | 1.912 | 16.692 | 6.127 | 25.146 | 32.457 |
| j100 | 0.082 | 0.226 | 16.747 | 1.887 | 14.829 | 6.407 | 23.472 | 33.512 |
| neidon | 0.768 | 24.165 | 6.479 | 2.815 | 3.605 | 16.443 | 47.865 | 1080.500 |

As grades induzidas tiveram respectivamente 97, 77 e 149 trajetórias completas, com zero divergências de cobertura ou custo contra a enumeração direta. Nas grades completas os cinco primeiros foram reproduzidos com diferença zero em cada cenário.

| Caso | # | Sequência | Referência | Antes da subdivisão | Final | Diferença |
|---|---:|---|---:|---:|---:|---:|
| j0 | 1 | Kerbin-Duna-Kerbin-Jool | 1790.80897 | 1795.32337 | 1789.43198 | -1.37699 |
| j0 | 2 | Kerbin-Eve-Kerbin-Eve-Kerbin-Jool | 2068.52209 | 2063.48629 | 2063.48629 | -5.03580 |
| j0 | 3 | Kerbin-Eve-Kerbin-Eve-Jool | 2400.54603 | 2328.83777 | 2328.83777 | -71.70826 |
| j0 | 4 | Kerbin-Eve-Kerbin-Jool | 2439.05721 | 2372.02652 | 2372.02652 | -67.03069 |
| j0 | 5 | Kerbin-Duna-Eve-Kerbin-Jool | 2563.14407 | 2439.26323 | 2439.26323 | -123.88084 |
| j100 | 1 | Kerbin-Duna-Kerbin-Jool | 1789.99631 | 1795.85707 | 1789.75901 | -0.23730 |
| j100 | 2 | Kerbin-Eve-Kerbin-Eve-Kerbin-Jool | 2366.96416 | 2213.00044 | 2213.00044 | -153.96372 |
| j100 | 3 | Kerbin-Eve-Kerbin-Eve-Jool | 2413.27491 | 2363.54617 | 2363.54617 | -49.72874 |
| j100 | 4 | Kerbin-Eve-Kerbin-Jool | 2482.79685 | 2376.89433 | 2376.89433 | -105.90252 |
| j100 | 5 | Kerbin-Duna-Eve-Kerbin-Jool | 2484.20584 | 2412.97551 | 2412.97551 | -71.23033 |
| neidon | 1 | Kerbin-Eve-Kerbin-Eve-Jool-Neidon | 2644.25514 | 2454.41232 | 2447.54464 | -196.71050 |
| neidon | 2 | Kerbin-Eve-Kerbin-Jool-Sarnus-Neidon | 2775.81806 | 2624.50130 | 2624.50130 | -151.31676 |
| neidon | 3 | Kerbin-Eve-Kerbin-Jool-Neidon | 2792.26407 | 2718.94871 | 2718.94871 | -73.31536 |
| neidon | 4 | Kerbin-Duna-Eve-Jool-Neidon | 2816.38125 | 2748.48342 | 2748.48342 | -67.89784 |
| neidon | 5 | Kerbin-Duna-Eve-Jool-Urlum-Neidon | 2964.84504 | 2775.81806 | 2775.81806 | -189.02698 |
