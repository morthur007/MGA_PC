# Jool • referência acumulada no Mono

Resultados por data em [0 s](0.md) e [+100 dias de Kerbin](2160000.md). O deslocamento é relativo ao snapshot Stock de Input.cs. A nave e os corpos avançam juntos. Captura circular a 15.000 km de altitude, partida a partir de 120 s, janela automática, quatro flybys no máximo, seis encontros permitidos, oito trabalhadores e sem DSM. J é a soma das normas das queimas no plano após Polish. Uma sequência ocupa uma posição, mesmo quando há soluções para duas razões.

## Amostra e parada

A união dos 30 menores J originais e dos 30 menores L tem 53 e 54 sequências. Incluí também as que chegaram aos 30 menores J com o acervo anterior, totalizando 55 e 59. Conservo resultados fora da amostra. Os registros .prior vêm das execuções anteriores do SharedGrid. A coluna Acervo inclui ainda replay.txt na primeira data. Os mínimos finais incluem os controles, mesmo com ganhos menores que 0,1 m/s.

Cada par usa a mesma semente a partir de 10001, alternando 1 e 2 períodos nas ressonantes. Em uma execução a população começa sem sugestão. Na outra, um indivíduo recebe as datas reconstruídas da grade LegDP. Se só há uma razão na grade, a outra reutiliza as durações adjacentes. Para o azimute inicial escolho o menor excesso de curva em passos de 1° e uso uma posição determinística se o cone falhar. O horizonte adicional de 240 milhões de segundos para gerar uma semente ausente não altera L da grade original.

Cada execução usa 96 gerações e até 12 candidatas. Aplico Refine ou Close, excluo encontros incidentais identificados por LunarPolicy e avalio o freio em cada sobrevivente. Essa comparação permite identificar oportunidades perdidas na seleção anterior ao freio. O experimento não tenta os deslocamentos de tempo usados no resgate de convencionais do produto. Os resultados originais continuam elegíveis.

Por sequência, exijo pelo menos três lotes de oito pares e dois lotes consecutivos sem ganho acumulado de 0,1 m/s desde a última atualização do marco. O marco começa no gabarito original com os replays disponíveis. O acervo do SharedGrid entra na comparação final. A ausência de fechamento após esses lotes continua inconclusiva. Trata-se de mínimos observados, sem garantia de ótimo ou de cobertura das 1.211 sequências.

## Dados e controles

- best.csv reúne os mínimos, método, L e posição. Em grid e cold, os dois números indicam semente e períodos. Em SharedGrid indicam resolução e semente, com a razão em .prior.
- runs.csv detalha as execuções pareadas. history.csv acompanha os recordes por lote. Os arquivos .log preservam as saídas individuais.
- controls.csv compara as sementes 42 a 45 e as vencedoras. A configuração curta usa 32 gerações e quatro candidatas nas convencionais ou 64 e doze nas ressonantes. A ampliada usa 96 e doze. As colunas com grade usam LegDP mesmo quando o melhor histórico veio do SharedGrid. O índice da candidata começa em 1.
- .baseline reproduz a seleção convencional. .live registra uma busca normal com orçamento de 10 s por data. A cobertura da fila varia com a carga da máquina. Um traço na tabela significa ausência de resultado naquele teste.
- O corte usa L da grade original e ε de 150 m/s. Infinito significa ausência de estado. Contar esses casos como descartes pode perder rotas viáveis.

## O que mudou em 5fc36b8

O top 1 manteve Kerbin–Eve–Kerbin–Kerbin–Jool nas duas datas. O recorde inicial veio do SharedGrid P/64. Aos 100 dias, o lote novo chegou a 1.405,609 m/s sem grade. O controle com a semente original 45, razão 2 e 64 gerações baixou para 1.403,694. Entre cinco candidatas seguras, a de menor custo antes do freio fechou em 1.440,787. A oitava da população final custava apenas 0,0314 m/s a mais antes do freio e ganhou 37,094 m/s no total. A diferença é reproduzível sem ampliar gerações ou trocar semente.

Na primeira data, Kerbin–Duna–Kerbin–Jool também perdeu oportunidades antes do freio. A execução original escolheu Tylo e 2.345,332 m/s. O controle da semente 43 a 32 gerações chegou a 1.801,275 via Laythe. O menor custo bruto no controle difere em 0,998 m/s do bruto original. Por isso não atribuo os 544,057 m/s inteiros a uma única causa. Dentro do próprio controle, escolher o menor custo bruto daria 1.838,445 m/s.

Entraram duas sequências em cada top 5. Kerbin–Eve–Kerbin–Eve–Eve–Jool entrou nas duas pelo SharedGrid P/96. As quatro sementes iniciais sem grade não produziram solução segura nem a 96 gerações. As outras entradas foram as seguintes.

- Data inicial, Kerbin–Eve–Kerbin–Kerbin–Duna–Jool. As quatro tentativas iniciais a 64 gerações não produziram rota segura. A 96 chegou a 1.753,961 m/s com as mesmas sementes. A semente 10032 com grade chegou a 1.697,251 a 64 e 1.694,353 a 96.
- Aos 100 dias, Kerbin–Eve–Eve–Duna–Eve–Jool. As quatro tentativas iniciais não fecharam a 64. A 96 chegaram a 4.135,133 m/s. A semente 10014 com grade fechou a 96 em 2.161,784 e falhou a 64. Outras sementes sem grade chegaram a 2.163,743.

A ReturnQueue só continua após quatro tentativas se já tiver resultado. Esse limite importa mesmo no gabarito que percorreu todas as 430 sequências. O controle de 10 s completou apenas 14/430 em cada data nesta máquina. Não dá para atribuir cada ausência ao relógio. As novas entradas mantêm os limites físicos do cenário.

O corte nominal por J5 + 150 passa de 936 para 1.082 descartes na data inicial e de 763 para 965 aos 100 dias. Reservar os infinitos para revisão deixa 752 e 645 descartes finitos, respectivamente. O caso conhecido Kerbin–Duna–Eeloo–Dres–Jool excedia o horizonte original de 120 milhões de segundos. Os dois top 5 sobreviveram ao corte.

## Reprodução no Windows

Extraia na pasta benchmarks de uma cópia do mesmo repositório. Para apenas conferir os pares, a parada e as tabelas, execute python3 renew/report.py all em LegDP. Para repetir as buscas use uma cópia limpa com apenas os scripts Python e os dois .prior na subpasta renew. A variável RET deve apontar para a instalação local do KSP Retooled.

```powershell
Set-Location benchmarks/LegDP
$env:PYTHONUTF8 = '1'
dotnet build Flight.csproj -c Release -warnaserror
python3 renew/prepare.py
python3 renew/dates.py
foreach ($t in 0,2160000) {
    "renew Jool $t stock" | python3 mono.py bin/Release/net472/Flight.exe
}
python3 renew/controls.py 0/probe 2160000/probe 0/baseline 2160000/baseline 0/current 2160000/current
python3 renew/report.py all
```
