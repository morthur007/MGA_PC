# Busca dinâmica experimental

Base da dev em 5fc36b8. O código de voo e o Core sob esta pasta são cópias isoladas. Nenhuma dependência do corredor experimental, de LunarAudit ou de LunarB no motor. Os arquivos de LegDP fornecem apenas a montagem dos cenários e os catálogos congelados para o executável de medição. O script mono.py hospeda o Mono do Retooled. Não há instalação automática.

## Comportamento

A busca automática experimental usa a opção Busca sem limite de tempo. O modo anterior continua acessível ao desmarcá-la. O mapa e a sequência personalizada continuam com o tempo escolhido no controle original. As páginas Planejar e Inspecionar recebem novos resultados sem esperar o fim da busca. Parar mantém os resultados. Cancelar descarta a busca. Ao aplicar, o mod preserva a versão escolhida, inclusive uma opção manual de captura. O usuário só troca para uma versão melhor se a selecionar.

A chave da sequência concatena os nomes com seus comprimentos. Cada versão tem ainda fase, tentativa, semente e posição na enumeração determinística daquela sequência. A chave completa inclui a sequência e o escopo de uma busca. O custo é o total da trajetória após avaliar as luas elegíveis. As comparações de versões empatadas usam a ordem ordinal dos identificadores. Cada sequência pertence a um trabalhador por vez. Uma barreira fecha a fase antes da seleção da próxima. Não há corte por tempo, quantidade de rotas publicadas ou ausência de melhora. Os tamanhos das populações e dos conjuntos retornados por DifferentialEvolution.Top são os do solver de produção.

1. A usa DepthBudget com os mesmos parâmetros do produto, 32 gerações e as sementes de produção. Cada candidata válida recebe PlanningJob.Add e Polish antes da comparação. O controle original fazia essa comparação antes do freio.
2. B intercala uma convencional restante e uma ressonante, até esgotar as duas famílias. A convencional usa 16 gerações e semente 42. A ressonante usa uma tentativa por razão, 64 gerações como na fila original. O catálogo, os intermediários úteis, o destino terminal e a profundidade determinam os totais. Com orçamento manual, a versão final verifica também a duração mínima. O orçamento automático das ressonantes segue OrderedSearch.
3. C ordena as viáveis pelo custo publicado, com desempate pela sequência. Usa semente 46 e 48 gerações nas convencionais. Nas ressonantes viáveis completa as tentativas 2 a 31 da fila original, na numeração iniciada em zero.
4. D revisita as falhas, as rotas sem melhora em C e as de custo igual ou superior ao quinto. A estagnação observada é um indício de convergência prematura. As convencionais usam semente 47 e 96 gerações. As ressonantes que falharam têm primeiro as tentativas 2 e 3, seguidas pelas demais da fila original caso fechem. Em D todas as ressonantes selecionadas recebem duas tentativas adicionais de 96 gerações.

O primeiro custo de uma sequência não é tratado como melhora do melhor global se este já for inferior. Status usa as médias de tempo observado por profundidade e família na fase. Enquanto faltam amostras mostra Estimando. Não existe previsão de ganho futuro.

## Isolamento e validação

O fluxo sem prazo não arma CancellationTokenSource.CancelAfter. A versão de bancada final usa o mesmo token na avaliação e no Parallel.For. Halt fecha a publicação sob o mesmo bloqueio que protege a troca de versão e solicita o encerramento. O painel prepara os cartões fora da thread do jogo. O Layout aceita apenas uma preparação referente à própria sessão, à mesma seleção e ao mesmo idioma. A versão retida fica fora do ranking se houver uma nova versão da mesma sequência. As transições de save, nave e cena utilizam os pontos de cancelamento do produto. Uma sessão anterior ainda terminando impede o lançamento concorrente de outra.

As execuções completas foram feitas com os mesmos parâmetros, quatro flybys, oito trabalhadores, várias sementes, captura circular e o orçamento automático. Jool usa 15.000 km e os demais destinos usam a altitude automática. OPM usa Neidon. A segunda data de Jool desloca o catálogo em 2.160.000 s. Os números são de uma busca completa e um controle de 10 s por cenário. O controle é sensível à carga da máquina. Os tempos são de parede e incluem o registro de eventos. A CPU é tempo de processo acumulado. O pico incremental subtrai a memória residente no início do pico residente do processo, abrangendo o host e o Mono.

Nos arquivos de resultados, a primeira versão de cada sequência também gera uma linha. A marca firstWinner diz quando surgiu a sequência, e optimal quando chegou ao custo vencedor. O ranking compara o custo por posição. allProduct compara por identidade de sequência. rank.csv preserva as sequências dos cinco primeiros em cada marco. Os tempos de consulta da thread consumidora medem snapshot e status. Não incluem desenho IMGUI, montagem das órbitas do jogo, persistência ou custo por frame do KSP. O benchmark não substitui um teste real.

Após iniciar a bateria longa, o protótipo passou a publicar arrays ordenados por inserção imediata em vez de consolidar na consulta do leitor. A assistência lunar e os parâmetros dos cinco cenários são os mesmos. A inscrição do callback na ReturnQueue, o tratamento do token, a apresentação e os limites manuais também foram ajustados. Os números de parede da bateria não são uma nova medição integral desses ajustes. O teste de ciclo de vida usa a revisão final.

## Roteiro em jogo após autorização

- Buscar Kerbin → Jool com quatro flybys. Inspecionar a primeira rota, esperar outra versão aparecer e confirmar que a partida e a captura visíveis não mudam. Selecionar a nova versão explicitamente.
- Escolher captura direta em uma rota com freio. Aplicar durante B ou D. Verificar que a cadeia corresponde à versão inspecionada. Conferir os avisos de encontros e de periastro em uma ressonante.
- Parar e manter resultados. Aguardar alguns segundos, conferir que não chegam rotas novas e iniciar outra busca. Cancelar e conferir que a lista daquela busca desaparece.
- Durante outra busca, alternar nave, fechar a janela, fazer F5/F9 e trocar de cena. Confirmar que uma busca antiga nunca escreve na nova lista. Verificar também o custo de salvar muitos planos e a fluidez da janela nas duas versões do KSP.

## Reprodução

Usar esta pasta em benchmarks/Dynamic junto dos catálogos irmãos e do checkout base. RET aponta para a instalação Retooled. Não executar stage.py sobre uma cópia sem os arquivos do experimento se a intenção for reproduzir a variante. Ele só preenche arquivos ausentes a partir da base. A classe parcial Study usa o mesmo construtor de entrada nos dois executáveis. O controle pode ser recompilado a partir da base com control.csproj. As pastas current e dynamic são preservadas por bench.py se o cenário já tem END. Use uma pasta de trabalho nova sem essas duas pastas para novos tempos.

```powershell
dotnet build control.csproj -c Release -warnaserror -p:NuGetAudit=false -o original
python3 bench.py current
dotnet build Bench.csproj -c Release -warnaserror -p:NuGetAudit=false -o build
python3 bench.py dynamic
python3 metrics.py
python3 report.py
"stress Jool 0 stock" | python3 mono.py build/Flight.exe
python3 release/check_ui.py
python3 TestSetup.py
dotnet test MGA_PC.Tests/MGA_PC.Tests.csproj -c Release -p:NuGetAudit=false
```

stress usa o catálogo Stock para as primeiras interrupções e um subconjunto de intermediários com Eve e Kerbin para exercitar todas as fases e repetir buscas completas. O tempo de parada vai da chamada de Halt ao retorno da tarefa externa depois de todos os Parallel.For. A marca late indica se a tarefa já havia terminado antes da solicitação. O stress também confere se os cartões têm o mesmo custo, se a seleção se mantém e se nenhuma publicação chega após a parada. O tempo de leitura medido em OBS inclui somente a consulta de versão e status. Os testes da cópia são montados por TestSetup.py a partir da árvore de produção, com as referências redirecionadas no diretório do experimento.

## Resultados da bateria em segundos

| Caso | Primeira | Cinco | Top 5 conv. | Todas conv. | Top 5 controle | Todas controle | Sequência vencedora | Melhor custo | Fim | Pico MiB | CPU s |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| duna | 0,14 | 0,162 | 3,028 | 5,537 | 44,068 | 44,068 | 0,14 | 0,308 | 129,755 | 22,141 | 993,188 |
| j0 | 0,201 | 0,345 | 4,554 | 7,757 | 71,922 | 77,573 | 69,906 | 71,922 | 164,44 | 24,672 | 1276,266 |
| j100 | 0,143 | 0,353 | 5,202 | 10,713 | 79,329 | 79,329 | 79,329 | 79,899 | 176,54 | 25,172 | 1362,438 |
| moho | 0,089 | 0,11 | 0,368 | 2,388 | 52,342 | 55,335 | 2,538 | 36,575 | 123,686 | 19,453 | 903,188 |
| opm | 0,129 | 0,197 | 4,328 | 7,811 | 11,408 | 738,038 | 11,408 | 368,709 | 2022,248 | 76,996 | 11630,359 |

Os 9.299 registros incluem a primeira publicação de 4.538 sequências nos cinco cenários. A classificação em cada uma das 25 posições é igual ou melhor que no controle. Todas as 196 sequências encontradas no controle foram preservadas ou melhoradas. O tempo de espera para reproduzir as ressonantes é a principal regressão inicial. A rodada de cobertura não reserva as 32 tentativas da fila antiga para as primeiras famílias. Em Jool a sequência vencedora só ficou viável na segunda chance.

Neidon teve duas lacunas de 71,24 e 350,89 s nas publicações, coincidentes com interrupções no ambiente. A tabela mostra o relógio bruto. Não se descontou o intervalo, pois o histórico por si só não distingue pausas de tentativas sem melhora. Os builds e outras tarefas da máquina também introduzem variação. No leitor da versão instrumentada houve um máximo de 48,65 ms em Neidon. A versão final separa ordenação e leitura. A experiência dentro do KSP, incluindo o custo de quadros e do coletor de lixo, continua pendente de validação.

O stress em processo único teve 10 interrupções com máximo de 10,2453 ms, sem publicação tardia. As duas execuções completas reduzidas produziram 8 sequências e 30 publicações cada, com identidade, versão e custo finais iguais. A memória gerenciada após coleta passou de 1.478.656 para 1.503.232 bytes nas duas conclusões. É uma observação curta, sem garantia de ausência de vazamentos numa sessão longa.
