# MGA_PC • transferência da dev

## Ponto de retomada

A versão **1.0.0-rc.1** foi consolidada na raiz da dev. A candidata aguarda revisão pessoal do autor e testes nos dois jogos. Não existe autorização para lançar a 1.0.0 estável. O [relatório da RC1](docs/RC1-AUDIT.md) descreve a revisão anterior à transferência. Os [resultados de referência](benchmarks/Dynamic2/mix/rc1-initial.csv) comparam 45 rotas iniciais de Jool e 45 de Neidon com a Dynamic2 aprovada.

O código inclui busca progressiva e temporizada, cobertura convencional e ressonante, aprofundamento intercalado, novas tentativas e DSM antes, dentro ou depois do retorno (A, B1 e C). O ranking considera o freio lunar. A versão escolhida fica fixa. A aplicação usa o estado real dos trechos, nós de flyby, sondas temporárias, verificação de colisões e ressincronização. Foram preservados os casos de Laythe, Karen e Eve/Karen. A regressão de Neidon com Thatmo reproduz o plano de aproximadamente 1.315 m/s em condições específicas.

## Preparar outra máquina

Windows com Git, SDK .NET 8, Python 3 e acesso ao NuGet na primeira restauração. No ambiente de origem foram usados SDK 8.0.428 e Python 3.14.4. O Core tem destinos netstandard2.0 e net472. Os testes e a CLI usam net8.0. A compilação de voo usa net472 e os assemblies de referência do .NET Framework via NuGet. Os jogos só são necessários para os builds do plugin e para voar.

No PowerShell, escolha uma pasta nova e execute os comandos abaixo. Se o repositório já estiver clonado, use apenas fetch, switch e pull --ff-only após conferir as mudanças locais.

```powershell
git clone --branch dev https://github.com/morthur007/MGA_PC.git
Set-Location MGA_PC
git status -sb
git rev-parse HEAD
git rev-parse origin/dev
dotnet --version
python --version
dotnet restore MGA_PC.sln
dotnet test -c Release --no-restore
python release/check_ui.py
```

Use python3 ou py -3 se esse for o nome do interpretador. A referência da RC1 é de 342 testes aprovados. A checagem estática cobre 424 pares e encontra 399 chaves referenciadas. Para um replay curto use `dotnet test -c Release --filter NeidonThatmoAfterReturn`.

## Compilar e empacotar

Ajuste os dois caminhos em cada sessão do PowerShell. Aponte para a raiz das instalações licenciadas, contendo KSP_x64_Data. O nome da pasta não identifica o sistema planetário. Na máquina anterior a instalação chamada retooled rodava RSS e o OPM ficava em outra pasta.

```powershell
$env:KSP_CLASSIC = 'D:\Games\KSP-Classic'
$env:KSP_RETOOLED = 'D:\Games\KSP-Retooled'
$env:MGA_RELEASE_OUT = Join-Path $PWD 'dist\rc'
Test-Path "$env:KSP_CLASSIC/KSP_x64_Data/Managed/Assembly-CSharp.dll"
Test-Path "$env:KSP_RETOOLED/KSP_x64_Data/Managed/Assembly-CSharp.dll"
dotnet restore MGA_PC.KSP
python release/package.py --candidate --no-restore
Get-ChildItem $env:MGA_RELEASE_OUT
Get-FileHash "$env:MGA_RELEASE_OUT/*.zip" -Algorithm SHA256
Get-Content "$env:MGA_RELEASE_OUT/SHA256SUMS.txt"
```

As duas verificações de caminho devem retornar True. O script recompila Classic 1.12.5 e Retooled 1.13.0 com avisos como erros. Gera os ZIPs Multi, Classic e Retooled com o prefixo MGA_PC-1.0.0-rc.1. Compare cada hash com o manifesto da mesma execução. Datas dos ZIPs podem mudar. Os binários e instalações proprietários ficam fora do Git. Para testar, faça backup e instale manualmente um único pacote. Veja [BUILDING](docs/BUILDING.md) e [compatibilidade](docs/pt-BR/Compatibility.md).

## Pesquisa

Veja [PESQUISA](benchmarks/PESQUISA.md). Para recuperar o controle anterior sem tocar na dev atual, execute na raiz `git worktree add --detach ../MGA_PC-pesquisa d4ef465cd598584b4478a42c1c2bc1a067b54f73`. O worktree histórico precede a regra CRLF dos manifestos frozen. Confira esses manifestos na dev atual. Alguns ensaios históricos geram arquivos auxiliares antes do build. Os relatórios e replays necessários foram mantidos, os rastros brutos de tempo e as instalações não viajam no clone. Não regenere o produto copiando pastas de benchmark.

O corredor, a grade compartilhada e as variantes lunares são linhas de pesquisa isoladas. B2, novas ressonâncias e expansões matemáticas ficam fora deste ciclo. Concentre mudanças antes do lançamento nas regressões confirmadas.

## Próxima decisão

1. Execute o [checklist manual](release/notes/Checklist.md) em Classic e Retooled. Inclua Multi, versões individuais, saves anteriores e grandes, F5/F9, trocas de nave e cena, 1366×768, PT-BR e EN, estabilidade e aplicação durante a busca.
2. Refaça os voos de referência e confira a rota selecionada, DSM e freio no mapa. Registre screenshots reais, versões do jogo e resultados.
3. Revise [notas em inglês](release/notes/Release.md), [notas em português](release/notes/Release.pt-BR.md), [rascunho do fórum](release/notes/Forum.md), licenças, dados de atualização e cadastro externo do CKAN.
4. Só após aprovação explícita do autor promova a versão da candidata para estável. Coordene Directory.Build.props, os três .version, README, BUILDING, CHANGELOG e release/package.py. Refaça testes, pacotes, fonte correspondente e hashes antes de qualquer publicação.
