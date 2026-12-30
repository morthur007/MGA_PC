# Validação do corredor convencional

Experimento isolado na dev em 5fc36b8. Stock, Jool, snapshot inicial, quatro flybys, captura circular a 15.000 km. Grade de 120 milhões de segundos além da janela, como no primeiro experimento LegDP. Esse horizonte local é menor que o orçamento físico total de 523,3 milhões de segundos. O teste não cobre todos os voos possíveis.

## Portões

1. H com BVH contra enumeração, tolerância de 0,01 m/s. Na grade reduzida, passo multiplicado por seis e todas as camadas recalculadas independentemente. Na grade normal, 400 instantes-corpo determinísticos, todas as entradas e quatro camadas, com a camada anterior da DP como entrada. Zero divergências em 236.984 e 467.144 comparações. A verificação mede a recorrência da grade relaxada. A legalidade de revisitas e a duração acumulada dependem da história e são conferidas na reconstrução e no MgaProblem.
2. Pare se três ou mais sequências tiverem |J − L| acima de 150 m/s e de 10% de L. Sete de doze planos finais excederam os dois critérios. Houve quatro encontros incidentais e duas falhas de convergência. O corredor usa o menor custo de grade reconstruído por sequência. Não houve busca em outras bacias.
3. A condição V* + ε ≥ J5 + 150 foi atingida por apenas 1,52 m/s em ε = 1.200. O segundo portão falhou nessa rodada. Não houve campanha de desempenho, outras datas ou OPM. O processo de validação inclui estruturas temporárias, dados em double e a força bruta. Os marcadores START/END do lançador são leituras brutas do processo em bytes.

## Leitura de replay.csv

Valores em m/s. Os vetores de tempo trazem partida seguida das durações em segundos. A soma das três parcelas reproduz J − L nos planos confirmados.

- junction_gap = same − L. O custo pontual mantém a chegada energética e as datas da grade, mas usa o raio real estimado do flyby.
- polish_SOI = raw − point. Variação conjunta de Nelder-Mead e refino de SOI com captura direta.
- arrival_gap = (direct − arrival) − (raw − J). Economia idealizada na grade menos economia efetiva após refino. Inclui a mudança de trajetória e de datas. Não isola a perda lunar em condições idênticas.

Os dados sugerem testar uma mudança isolada no próximo ciclo. Manter o limite energético na poda e comparar separadamente a economia prevista e a obtida no mesmo estado refinado antes de avaliar qualquer substituição do modelo.

## Reprodução

No Windows, a partir de benchmarks/Corredor, com RET apontando para o diretório do KSP Retooled e os arquivos de snapshot e inicialização de LegDP presentes, executar em PowerShell

```powershell
dotnet build Corridor.csproj -c Release -warnaserror -p:NuGetAudit=false
"small Jool 0 stock 120000000" | python3 mono.py bin/Release/net472/Flight.exe
"gate Jool 0 stock 120000000" | python3 mono.py bin/Release/net472/Flight.exe
```

A auditoria online do NuGet estava indisponível. O teste usou as dependências locais. O lançador grava o resultado do portão no texto da saída.
