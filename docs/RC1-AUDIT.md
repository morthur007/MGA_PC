> Registro histórico da revisão anterior aos commits de transferência. Para reconstruir a candidata, consulte [HANDOFF.md](../HANDOFF.md).

# MGA_PC 1.0.0-rc.1 • revisão de lançamento

**Estado** — candidata para aprovação do autor. Base local dev 5fc36b8ebc8d688152220296d9ad9c04d8d6bf26. O patch contém 43 arquivos rastreados alterados e 37 novos, incluindo material de lançamento, sem pastas históricas de benchmark. Conferido com git apply --check sobre uma extração do HEAD. Sem commit, tag, envio ou instalação automática.

## Consolidação

Comparei as fontes de Core, KSP, CLI e testes da base com a cópia Dynamic2 aprovada. CLI não exigiu portabilidade. Core recebeu modelos, fechamento ressonante, reaplicação, reprodução, busca e assistência lunar da cópia. A matemática de B1 e os critérios de segurança foram preservados. O adaptador de voo recebeu o planejador progressivo, tabuleiro de resultados, trabalhadores, interface, persistência, sondas e sincronização. O modo com tempo continua disponível. O corredor e B2 ficaram fora.

A instrumentação de FPS não foi importada. Os rastros detalhados da comparação usam compilação condicional para testes. Os catálogos de regressão ficaram em MGA_PC.Tests/Fixtures. Não há dependência de benchmarks, NUnit ou Flight.exe nas DLLs distribuídas.

## Correções e revisão

- A identidade da versão agora é comparada mesmo com returnArc nulo. Antes, a precedência da expressão podia tratar planos distintos como a mesma rota na restauração.
- A escolha de busca temporizada agora é gravada por nave. Saves sem o novo campo usam a progressiva. A preferência de threads continua em PlayerPrefs. A restauração limita índices, ignora posições não finitas da janela e fornece valores para campos ausentes.
- Campos numéricos aceitam vírgula ou ponto decimal e rejeitam valores negativos, NaN e infinito nos campos não negativos. Verificação de janela, duração e orçamento antes de iniciar. A validação dos limites de TCM ocorre antes de encerrar a busca para aplicar. Custos não finitos não entram no ranking.
- A seleção de uma linha fora do intervalo é ignorada. A troca de modo de busca e do perfil de threads que revela um campo novo ocorre no próximo ciclo de layout. Uma busca nova reinicia a rolagem da lista. A escala máxima agora considera largura e altura. Identidade visual e três abas preservadas.
- A interface distingue retorno ressonante de retorno exclusivamente balístico. A opção DSM explica a manobra em trânsito, a exploração adicional sinaliza o custo e a falha de ajuste orienta o usuário a ressincronizar ou buscar outra rota. O diagnóstico original permanece nos logs.
- Eventos de carga, nave e prontidão usam inscrição protegida e remoção no encerramento. O cancelamento congela o quadro, o consumidor compara sessão, revisão e seleção, e falhas de tarefas substituídas são observadas. O teste de sessão interrompe uma busca após publicação e cancela uma segunda antes do início. Não há prova de ausência de toda condição de corrida.
- A leitura de resultados usa snapshots e montagem em segundo plano. A UI exibe inicialmente seis cartões, com expansão sob demanda. Ordenação e mudança de idioma podem invalidar os cartões. Uma lista totalmente expandida ainda custa proporcionalmente ao número de cartões exibidos. O histórico de nave em memória limita-se a 32 chaves. O tamanho dos resultados por nave e o custo de serializar milhares de rotas ainda precisam de medidas reais.
- Revisão dirigida por diferenças e pelos caminhos de risco. Sem auditoria formal de todas as interações do Unity. Não executei o KSP nesta etapa.

## Configurações recomendadas

Manter progressiva, quantidade automática de threads (75% com reserva de dois quando possível), até dois flybys, retornos elegíveis, várias sementes e freio lunar. São os padrões da cópia aprovada. O trabalhador mínimo é um. Escolher Econômico se a física perder fluidez. O grupo inicial mantém a oportunidade de retornar com baixo custo. A assistência lunar afeta o ranking real. Quatro flybys ampliam muito o catálogo.

DSM começa desligado pelo trabalho adicional. Mantenha a duração e a janela automáticas e a margem inicial de 10 km além do piso de segurança aplicável. Não reduza margens para reproduzir um exemplo. A busca temporizada começa em 10.000 ms em configurações novas. Preferências gravadas existentes prevalecem.

## Verificação

- dotnet test -c Release --no-restore, NUnit e VSTest, 342 aprovados, 0 falhas, 58,09 s. Todos os 334 anteriores foram mantidos. Uma execução inicial não conectou o testhost no sandbox. A suíte padrão passou fora do isolamento, inclusive na repetição final.
- check_ui.py passou com 424 pares e 399 chaves distintas referenciadas pela checagem. Esse teste não valida largura, naturalidade de toda mensagem dinâmica ou recorte visual.
- Regressões de aplicação passaram para Laythe, Karen e Eve/Karen. Os testes ArcFixture exercitam o arco interno e DsmReturn cobre pernas convencionais. Em Laythe, o custo passou de 1412,822079 para 1410,456135 m/s com DSM anterior ao retorno. Em Karen, permaneceu o controle de 2155,807750 m/s. Neidon verifica uma DSM posterior ao retorno.
- No cenário reduzido de Jool, com e sem DSM, uma e quatro threads produziram ranking, versões e tarefas iguais até o fim. Sem DSM, custo 3702,499940 m/s em 745 e 399 ms. Com DSM, 3696,764407 m/s em 1709 e 662 ms. O controle sequencial com duas threads obteve 3700,145966 m/s com DSM. Estes tempos são amostras individuais.
- Em Mono, com quatro flybys, DSM e múltiplas sementes, seis trabalhadores e UT de referência dos catálogos, comparei o fim do grupo inicial com os logs da variante intercalada aprovada. Jool 45/45 em 61,96 s, Neidon 45/45 em 68,84 s, com os mesmos custos e versões, inclusive fora do top 5. Registros anteriores 65,46 e 55,75 s sob outra carga. Neidon foi 13,09 s mais lento nesta execução. A carga concorrente, incluindo compilação, e uma única amostra impedem atribuir a diferença à consolidação. A comparação usou o Core compilado e o adaptador de busca com rastreamento de teste. Não mediu FPS e não repetiu o fim de todas as sequências grandes.

## Neidon

Instalação Kerbal Space Program OPM, GameData/MGA_PC/PluginData/dumps/20261229-195729-2522902Z. O dump mais recente de outra rota registra 1494,25 m/s. Os originais foram preservados. Regressão ReturnNeidon.json, sem dependência da instalação. Kerbin → Eve → Kerbin → Kerbin → Jool → Neidon. Versão E.2.3.2095.15.C.21.2095.1, semente 2095, ramo 0, razão 2:1. Partida UT 13059193,261 s. DSM depois do segundo encontro com Kerbin a caminho de Jool, 0,454076 m/s. Freio em Thatmo e circular a 15000 km. Plano 1314,9534753909256 m/s, ressincronização offline 1314,9534748188976 m/s. Diferença absoluta 0,000000572028 m/s. Condições e queimas no manual. O dump confirma inserção de nós pelo build anterior. A RC ainda requer validação no mapa.

## Distribuição e riscos pendentes

Classic e Retooled compilados com -warnaserror, zero avisos e erros. CLR 1.0.0.0, versão informativa 1.0.0-rc.1. Core referencia mscorlib, System e System.Core. O plugin referencia o Core, assemblies de plataforma, Assembly-CSharp e módulos Unity, incluindo UICommonModule na variante Retooled. Sem referência netstandard. O Multi contém um núcleo e as duas variantes distintas do plugin. Os binários conferem byte a byte com as variantes individuais. Os atributos de carregamento diferenciam 1.12 e 1.13. Apenas o jogo confirma a seleção correta.

CRC, SHA-256, conteúdo permitido, caminhos locais e links dos manuais verificados. Os pacotes individuais declaram a versão correspondente. Multi cobre ambas. Os metadados numéricos são 1.0.0.0 e o sufixo está em PRERELEASE. Clientes podem considerar só a parte numérica. Não disponibilizar esses metadados no canal estável até aprovação. Não há manifesto CKAN local para publicar. Revisar o cadastro externo MGAPC antes do lançamento.

Cabeçalhos MPL verificados nas fontes de runtime. Os avisos preservam a referência matemática a Izzo e a procedência documentada de PyKEP/kep3. Não houve comparação independente linha a linha com a revisão externa. Não há bibliotecas ou arte de terceiros incluídas. Antes de distribuir, disponibilizar o código correspondente à versão aprovada e revisar as obrigações de licença.

A próxima decisão depende do roteiro manual, incluindo carregamento, estabilidade de F5/F9, consumo de memória, controles, idiomas, telas menores e precisão das trajetórias em voo. Nenhuma instalação foi alterada.
