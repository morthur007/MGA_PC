# Grade compartilhada de Lambert · experimento Stock

Primeira parada do estudo. O projeto independente usa o Core do checkout e vincula PlanningJob e MgaLoc. Não faz parte da solução nem do plugin. Referência do produto em `dcf9102`. O protótipo fornecido pelo usuário é a base do cálculo da grade.

## Reprodução no Windows

Requer SDK do .NET, Python 3 de 64 bits e KSP Retooled instalado localmente. Defina a variável de ambiente `RET` com o caminho da instalação. O lançador executa o Mono em um novo processo Python por cenário, fora do jogo. A partir da raiz do repositório, execute

```powershell
dotnet build benchmarks/SharedGrid -c Release
python3 benchmarks/SharedGrid/run.py 32
python3 benchmarks/SharedGrid/run.py 64
python3 benchmarks/SharedGrid/run.py 96
python3 benchmarks/SharedGrid/run.py control
```

Atenção ao consumo de memória. Mesmo o passo mais grosso usa centenas de MiB e o passo mais fino exige vários GiB disponíveis para um processo. Os logs e CSVs ficam em `dist/grid430`. Cada execução substitui os logs dos cenários solicitados. Para analisar logs já existentes, execute `python3 benchmarks/SharedGrid/compare.py` com a pasta dos logs como argumento opcional.

## Escopo

- O snapshot Stock de `examples/snapshot-1.13.0-cd63866d342646da9f7558c489f81f9d.json` foi convertido em literais em Input.cs, como no benchmark anterior. A segunda época propaga a nave e os corpos por 2.160.000 s.
- O diretório reference contém as rotas convencionais (B) e ressonantes (G) da medição anterior sem prazo na fila de 430 sequências. Os nomes dos arquivos usam o deslocamento em relação à UT 202 s. As colunas trazem sequência, soma dos nós em m/s, razão, semente ressonante, lua e número de riscos. O gabarito não garante um ótimo global.
- Somente as ressonantes vêm da grade. As convencionais do gabarito entram inalteradas na comparação final. O objetivo de chegada é circular baixa, 15.000 km em Jool e automático em Moho e Duna. Começo em +120 s, margem, janela e duração automáticas. Quatro flybys no máximo, um único par, sem DSM.
- Passo P dividido por 32, 64 ou 96, com P igual ao período da origem. Após a janela de partida, a grade cobre o maior entre o período mais longo do catálogo elegível e dois períodos da origem mais duas escalas de transferência origem–destino. É uma heurística para Stock. O fechamento aplica o orçamento por sequência.
- Foram mantidos os seis estados por célula, os cortes experimentais de 3.000, 3.200 e 150 m/s e 0,12 rad, e o arredondamento do retorno na grade. Esses limites podem excluir boas rotas. O retorno é contínuo no fechamento. A profundidade conta as duas passagens.
- Até oito pares sequência/razão por custo aproximado. Cada um recebe seis sementes de 42 a 47 com o vetor inicial da grade, 64 gerações e até 12 candidatos por semente. O fechamento usa ResonantReturn.Close e exclui encontros incidentais com luas. Por sequência, mantém a melhor solução antes do freio e aplica o mesmo Polish do produto.
- O controle usa as sequências vencedoras conhecidas para Jool e Moho. Mantém a razão e as seis sementes, sem introduzir o vetor da grade. Os controles ficam fora do ranking.

## Medições

Cada amostra usa um trabalhador e não tem prazo. O tempo da grade inclui as efemérides, o cache Lambert e a programação dinâmica. O fechamento inclui a escolha do azimute, DifferentialEvolution.Top, fechamento e verificação de luas. O tempo do freio inclui a construção dos planos e é registrado separadamente. A classificação dos pares e a impressão da lista entre cronômetros não entram na soma. O limite de 5 s com oito trabalhadores pertence à fase posterior.

GC.GetTotalMemory(false) estima o heap gerenciado em pontos da expansão, no fim da grade e após cada fechamento. O pico adicional subtrai o heap inicial após coleta. O pico de memória residente do processo inteiro é PeakWorkingSetSize, lido pelo lançador do Mono. Não se deve somar as duas métricas.

O resumo registra o top 1 e a interseção dos cinco primeiros por sequência. Para contar uma solução exata também se exige mesma razão, semente ressonante e lua, com diferença de Δv inferior a 0,005 m/s. A coluna de diferença usa o vencedor da lista combinada menos o vencedor do gabarito. Valores negativos indicam ganho. O CSV de rotas acompanha a razão do gabarito por etapa, inclusive quando outra razão da mesma sequência foi encontrada.
