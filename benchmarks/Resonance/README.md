# Estudo de retornos balísticos A → A

**Recomendação da fase 1 — seguir com restrições.** Priorizar sequências explícitas com um par interno. Manter a busca automática atual até que os retornos tenham orçamento próprio e o voo consiga distinguir os dois encontros e corrigir o segundo.

Este CLI é isolado do produto. O gerador usa o Core da árvore local e cria versões experimentais de DepthBudget, RouteSearcher e MgaProblem em `obj/study`. O trecho de construção das fronteiras vem de TrajectoryRefiner. O gerador depende da estrutura dessas fontes em `c6ce123`. Mudanças nos pontos de inserção exigem revisão. Nenhuma DLL experimental deve ser instalada no jogo.

## Reprodução

Na raiz, com Python 3 e SDK .NET 8, em PowerShell:

```powershell
$d = 'benchmarks/Resonance'
python3 "$d/build.py"
$cli = "$d/obj/study/bin/Release/net8.0/Study.dll"
foreach ($target in 'Jool','Moho') {
    dotnet $cli $target case 48
    dotnet $cli $target control 48
    dotnet $cli $target wide 48
}
dotnet $cli Jool duna 48
python3 "$d/build.py" --mono
$exe = "$d/obj/study/bin/Release/net472/Study.exe"
foreach ($mode in 'auto','append') {
    $(0..7 | ForEach-Object {
        if ($_ % 2 -eq 0) { 'Jool base 0'; "Jool $mode 0" }
        else { "Jool $mode 0"; 'Jool base 0' }
    }) | mono $exe
}
```

Sem argumentos, o CLI lê uma solicitação por linha até EOF. O comando mono usa um Mono instalado. As medições usaram o runtime Mono do Retooled fora do Unity, com o mesmo processo aquecido em cada série. Os tempos absolutos variam. O CLI escolhe o snapshot Stock `snapshot-1.13.0-cd63866d342646da9f7558c489f81f9d.json`, com vetor da nave e corpos originais, época de referência UT 202 s. Partida mínima em 120 s, janelas e margens automáticas, limite de seis encontros, sem DSM. Jool usa circular a 15.000 km de altitude e Moho a circular baixa automática.

## Experimento dirigido em .NET 8

Cada sequência usa sementes 42–89, 64 gerações e até 12 candidatos por semente. Em `case` as quatro razões alternam por semente. Em `wide` a busca convencional mantém a seleção de sequências e o ranking atuais, com 300 s de teto para concluir. Em `control` removemos apenas a segunda ocorrência do par. Em `duna` repetimos a melhor sequência convencional de Jool, testando o freio em todos os candidatos refinados sem encontro lunar incidental. A mesma janela, limite de tempo de voo e órbita final valem para as alternativas de cada destino. O custo é a soma dos módulos dos nós com a escolha lunar do produto. Os mínimos são observados, sem garantia de ótimo global.

| Sequência | Espera (s) | Voo (s) | Ida e flybys (m/s) | Captura direta (m/s) | Total escolhido (m/s) |
|---|---:|---:|---:|---:|---:|
| Kerbin → Duna → Kerbin → Jool | 5.364.386 | 43.090.672 | 1.392,07 | 1.760,68 | 1.792,25 com Laythe |
| Kerbin → Eve → Kerbin → Jool | 9.019.005 | 49.660.872 | 1.887,69 | 1.808,62 | 2.375,18 com Laythe |
| Kerbin → Eve → Kerbin → Kerbin → Jool | 12.499.062 | 58.282.938 | 995,02 | 1.779,08 | 1.412,84 com Laythe |
| Kerbin → Eve → Moho | 14.407.093 | 7.186.109 | 1.364,41 | 1.972,71 | 3.337,12 |
| Kerbin → Eve → Eve → Moho | 13.973.440 | 11.537.777 | 1.347,71 | 1.682,92 | 3.030,63 |

A busca ampla avaliou 38 sequências em Jool e 27 em Moho, com 30 e 17 rotas respectivamente. O retorno via Eve foi escolhido para testar uma segunda deflexão antes de descer a Moho. A maior parte do ganho veio da captura. A economia de 379,41 m/s em Jool e 306,50 m/s em Moho custa 703 e 201 dias adicionais de voo de 6 h, respectivamente. A espera para partir também varia.

## Geometria e validação

A razão n:m representa n anos do planeta e m voltas da nave. A energia heliocêntrica fixa o semieixo em a_planeta × (n/m)^(2/3). A velocidade de saída relativa tem o mesmo módulo da entrada. A projeção na direção da velocidade do planeta vem da energia e o otimizador varia o azimute no cone restante. O ângulo de deflexão determina o periapsis admissível. Os tempos de voo são somados em segundos, mesmo quando uma coordenada do otimizador guarda o azimute.

Com extremos coincidentes, LambertIzzo.Solve retornou DegenerateGeometry para todas as razões. A propagação do modelo pontual voltou a menos de 0,06 mm do ponto inicial nas quatro soluções abaixo. Para SOIs finitas, o CLI resolve por Newton as velocidades assintóticas, tempos livres e continuidade das posições e velocidades. O trecho repetido usa um intervalo curto com a restrição de que o tempo restante seja m períodos da nave. A validação propaga de novo pelo tempo integral. O tempo entre periapsis muda frente ao modelo pontual, em −877 s e −1.050 s nos vencedores de Jool e Moho.

Lambert multivolta foi avaliado nos extremos finitos já ajustados, com maxRevs igual a m. Selecionamos por proximidade da velocidade de saída e verificamos a velocidade de chegada. É uma verificação independente do arco, sem busca global dos ramos Lambert. O número de revoluções completas entre SOIs pode ser menor que m.

| Destino | n:m | Candidatos aceitos | Melhor Δv (m/s) | Ramos | Revoluções do melhor ramo | Erro de V0 com zero voltas (m/s) |
|---|---|---:|---:|---:|---:|---:|
| Jool | 2:1 | 24 | 1.412,84 | 3 | 0 | < 1e-8 |
| Moho | 1:1 | 14 | 3.030,63 | 3 | 0 | < 1e-8 |
| Moho | 2:3 | 9 | 3.128,43 | 7 | 2 | 3.730,96 |
| Moho | 3:2 | 29 | 4.009,49 | 5 | 1 | 1.318,15 |

Cada razão teve 144 tentativas de refino por destino. As demais combinações não fecharam nesta amostra. Houve falhas de convergência, limites de tempo, encontros lunares e uma reentrada prematura em Kerbin. Os melhores ramos multivolta reproduziram as duas velocidades dentro de 1e-8 m/s.

O CLI exige menos de 1e-6 m/s por flyby, verifica o sentido das fronteiras, o piso de periapsis, o trânsito local completo e a propagação heliocêntrica com até 1 m e 1e-5 m/s de diferença. Aplica EncounterScanner, um teste adicional do periapsis solar do arco repetido e LunarPolicy.Scan. Nenhum encontro indesejado foi detectado nas soluções aceitas. O teste é numérico, sujeito à resolução das varreduras. O freio lunar intencional é selecionado depois.

- Kerbin, semente 63, periapsis a 637,73 e 144,03 km de altitude. Erro de posição do arco repetido de 1,69 mm.
- Eve, semente 82, periapsis a 8.555,17 e 477,26 km de altitude. Erro de 4,08 mm.

## Sensibilidade

[sensitivity.csv](sensitivity.csv) inclui o controle sem perturbação e ambos os sinais. Cada ensaio mantém o v∞ de entrada e perturba um parâmetro no primeiro encontro do par. O erro é a distância à posição de entrada nominal na mesma época, propagando a nave no referencial solar. A coluna rawPeAltM usa a entrada efetiva deslocada, localizada por bisseção. A TCM ideal ocorre 21.600 s após sair da SOI e ajusta o alvo na esfera para recuperar a época de entrada e o periapsis. Não faz parte do Δv nominal.

| Perturbação | Erro máximo em Kerbin | TCM máxima | Erro máximo em Eve | TCM máxima |
|---|---:|---:|---:|---:|
| Periapsis ±100 m | 8.399 km | 0,0716 m/s | 97,47 km | 0,0059 m/s |
| Azimute do plano de encontro ±0,01° | 4.642 km | 0,0957 m/s | 39,69 km | 0,0593 m/s |
| Época ±1 s | 194,89 km | 0,0358 m/s | 49,37 km | 0,0314 m/s |

Em Kerbin, −1 s levou o segundo periapsis a 10,05 km de altitude, dentro da atmosfera. A TCM recuperou o periapsis com erro de até 0,06 m nas doze perturbações, mas a velocidade de chegada ainda diferiu em até 0,156 m/s. Não foi revalidado o restante da cadeia perturbada. Uma queima tão pequena exige confirmar precisão de execução, reavaliação do alvo e segurança de todos os trechos seguintes em jogo.

## Busca automática em Mono

[mono.csv](mono.csv) registra sete execuções após o aquecimento por modo, intercaladas com o controle local, oito trabalhadores, sementes 42–45, 32 gerações, até quatro candidatos por semente e 10 s de orçamento. Mesmo cenário do perfil de Jool, três flybys. Medianas em ms. m1 e m2 acumulam tempo dos trabalhadores. moon está em m3.

| Série e modo | seq | m1 | m2 | m3 | moon | total | Sequências | Rotas |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| 1 base | 0,26 | 7.442 | 5.759 | 499 | 499 | 2.287 | 38 | 29 |
| 1 auto | 0,35 | 7.202 | 4.973 | 465 | 464 | 2.128 | 38 | 24 |
| 2 base | 0,28 | 8.255 | 6.330 | 540 | 539 | 2.522 | 38 | 29 |
| 2 append | 0,54 | 10.049 | 6.632 | 543 | 542 | 2.738 | 47 | 29 |

Todas terminaram abaixo de 2,76 s, incluindo o freio. A base reproduziu 528.685 avaliações e 87 pares lunares. Nenhuma das nove sequências repetidas gerou rota no orçamento curto. Em auto houve 542.710 avaliações e 72 pares lunares. O ganho aparente ocorre com perda de cobertura. Ficaram de fora as sequências de Kerbin a Jool via Eve/Eeloo, Dres/Duna/Dres, Duna/Eeloo/Dres, Dres/Kerbin e Dres/Eve. Em append houve 671.369 avaliações e 87 pares, com as mesmas 29 sequências retornadas e custo adicional de 8,6% contra sua base. Não há evidência de benefício automático neste cenário.

## Requisitos antes de integrar

1. Busca — aceitar um par interno explícito, validar a razão e o orçamento real. A heurística de energia para corpos iguais pode deslocar alternativas. Separar o orçamento de exploração ressonante e medir quantas soluções sobrevivem por razão.
2. Refino — preservar razão, ramo, orientação e continuidade balística no refit. A seleção por menor custo de uma solução Lambert isolada pode trocar a família. Validar arcos completos e buscar retornos prematuros inclusive entre amostras.
3. Voo — distinguir ocorrências pelo índice, UT e saída intermediária da SOI. Testar FlybyRefit, LiveTarget e NodeChain quando não há impulso no periapsis. Verificar se a TCM é executável e se o restante da cadeia continua seguro. O plano de Jool requer quatro encontros, cinco com Laythe. Moho requer três. CONIC_PATCH_LIMIT = 3 não cobre o primeiro caso. O produto limita a contagem a seis e a visibilidade real dos patches precisa ser confirmada.
4. Salvamento — versionar o significado das coordenadas da semente, registrar razão, ramo, tempos ajustados, índices e fase do encontro. Reconstruir com SelectedRoute sem interpretar azimute como segundos. Preservar saves antigos.
5. Jogo — comparar no Classic e Retooled os patches com limites 3 e 6, UT e altitude dos dois periapsis, ausência de nós espúrios, correção após escape, quicksave/quickload entre encontros e chegada com e sem freio. O CLI não testa precisão de motores, estabilidade em warp nem reconstrução de patches pelo KSP.
