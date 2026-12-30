# Experimento isolado • busca dinâmica revisada

Trabalhe nesta pasta da dev. Os diretórios MGA_PC.Core e MGA_PC.KSP aqui são cópias experimentais. Os arquivos ligados de LegDP fornecem o catálogo e o estado da nave. Nenhum motor de grade ou corredor entra na busca.

## Como ler os resultados

Abra comparison.html localmente. A escolha de cenário e posição controla os dois gráficos e a tabela. Os controles do produto são pontos ao final da execução. Ambos têm orçamento de 10.000 ms. current é uma nova execução com o produto e prior10 usa os logs do controle anterior, com uma segunda execução independente para +200. old é a dinâmica anterior. Os arquivos brutos trazem os ambientes e as linhas de progresso e melhoria. O relógio mede desde o início do processo de busca. A latência da publicação até a tela fica fora.

* comparison.csv compara a fase A e o final por posição com os dois controles. cuts.csv registra custos e diferenças para o final revisado em cada posição. Uma marca posterior ao término usa o último estado conhecido.
* dynamic/history.csv registra cada publicação, dynamic/results.csv inclui os marcos de convergência e o pico incremental. dynamic/compare.csv compara o melhor custo por sequência com o controle atual. dynamic/phases.csv registra as durações das fases.
* first16.csv lista a ordem inicial de cada cenário. WORK contém a máscara hexadecimal acumulada de tentativas por sequência ressonante. CAND registra versões candidatas do primeiro grupo. ADVANCE identifica trabalho antecipado de C durante B. A letra da versão é a fase de origem do trabalho, a coluna de fase é a fase de publicação.
* audit.csv compara todas as sequências finais por versão e custo exato com a revisão antes de antecipar tentativas. poll.csv separa pico de leitura do snapshot e de leitura mais status. scale.csv registra CPU, ganho, eficiência e hash conferido contra oito trabalhadores. stress/stop.log mede interrupções até a saída real e verifica que nenhuma publicação tardia mudou a lista.
* KSP.md contém o roteiro manual ainda pendente. Nenhum número de console representa FPS.

## Estratégia

O produto gera sequências ressonantes por corpos úteis ordenados por semieixo e nome e duplica um intermediário por vez. A ordenação estável por ReturnQueue.Priority estima custo com velocidades de transferência e escape. O início usa o mesmo grupo de 16, sem tratamento especial para ganhadoras conhecidas. As convencionais de DepthBudget usam 32 gerações, quatro sementes de 42 a 45 em Multi, com 44 sequências nos cenários de quatro flybys. As ressonantes usam 64 gerações, pool 12 e os dois primeiros passes de duas tentativas. Só com fechamento válido passam às outras 28.

O produto deriva a semente do índice e do número de trabalhadores. Para reproduzir o controle de oito mesmo quando muda o número de trabalhadores físicos, a revisão usa oito índices lógicos fixos. As tentativas de 0 a 31 usam 42–49, 1066–1073, 2090–2097 e 3114–3121. A razão alterna com o índice e a rodada. A fase B intercala o restante dos dois grupos. Para cada quatro sequências cobertas pode iniciar uma tentativa de aprofundamento de uma ressonante já viável no top 5, usando até max(1, trabalhadores / 4) trabalhadores. O custo anterior à antecipação fica registrado para D. As novas tentativas são exatamente as que seriam feitas em C e não se repetem. O desempate usa custo, sequência e versão ordinal. A ordem cronológica das publicações pode mudar. A fase D usa 96 gerações e inclui falhas, estagnação e sequências a partir do quinto custo, além do grupo inicial ressonante.

O jogador escolhe a política em Avançado, com persistência local em PlayerPrefs. Para 12 lógicos, Automático usa 9, Econômico 3, Equilibrado 6, Desempenho 10 e Máximo 12. Personalizado respeita a disponibilidade detectada. O controle de concorrência não ajusta a carga por FPS. A busca tem um único orçamento de execução, com polimento serial por trabalhador. A leitura do ranking usa referência volátil. As cópias das fichas são montadas em uma tarefa de apresentação por vez e a atualização da janela é limitada a 5 Hz durante a busca.

## Medição

Windows, Core i5-1335U, 12 processadores lógicos disponíveis, sem quota rígida indicada pelo job de execução. Mono do Retooled, net472, quatro flybys, nave e catálogo congelados, circular a 15.000 km em Jool e automática nos demais. Dias de 21.600 s. Uma execução por condição, sem controle térmico. A carga do computador, outros testes e pausas da máquina afetam os tempos. A eficiência divide o ganho sobre um trabalhador pelo número solicitado. A memória de pico usa o máximo do working set menos o working set na entrada do host Mono. O heap gerenciado após coleta com o resultado vivo inclui estado compartilhado, objetos do runtime e retenção do pool. Não identifica sozinho a propriedade de cada alocação.

Em Jool, o registro de 1.407,613227 m/s em ../LegDP/renew/0.prior vem do SharedGrid de resolução 64 com inicialização vetorial e semente 45, razão 2. O controle sem essa inicialização no mesmo arquivo registra 1.478,478886 m/s, também reproduzido por A.3.45.0. A revisão vence com A.7.49.0, 1.408,734071 m/s. A diferença para o melhor registro é 1,120844 m/s. Usar o mesmo inteiro não reproduz uma população inicial diferente. A referência renovada também vence as posições seguintes. Não houve ajuste de sementes para compensar isso.

## Reproduzir no PowerShell

Execute sobre uma cópia limpa da pasta, sem os diretórios de logs de saída. Os scripts reaproveitam logs que terminam em END. Para repetir só a escala, remova os logs da escala na sua cópia, preservando dynamic/j0.log. O controle anterior depende de ../Dynamic e de seu build original.

```powershell
$env:RET = "<KSP_RETOOLED>"
dotnet build control.csproj -c Release -o baseline -warnaserror
dotnet build Bench.csproj -c Release -o finalrun -warnaserror
python3 controls.py
python3 runs.py
python3 verify.py
python3 metrics.py
python3 audit.py
python3 TestSetup.py
dotnet test MGA_PC.Tests/MGA_PC.Tests.csproj -c Release
python3 release/check_ui.py
dotnet build MGA_PC.KSP/MGA_PC.KSP.csproj -c Release -warnaserror -p:MgaTarget=Classic "-p:KSP_ROOT=$($env:RET.Replace(' retooled',''))"
dotnet build MGA_PC.KSP/MGA_PC.KSP.csproj -c Release -warnaserror -p:MgaTarget=Retooled "-p:KSP_ROOT=$env:RET"
```

Para repetir o controle sem antecipação use control-A.cs.txt no lugar da cópia de Dynamic.cs em outra pasta de teste. Guarde os seis logs em prelead/dynamic para audit.py. compare.py gera a comparação principal mesmo sem esse controle.
