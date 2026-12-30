# Teste experimental de aplicação — dev 5fc36b8

Instale somente um ZIP em uma cópia de teste. Feche o jogo, mova a pasta GameData/MGA_PC anterior para fora de GameData e preserve os saves e PluginData. Extraia o arquivo na raiz da cópia. O ZIP Multi usa as variantes Classic e zRetooled do empacotador do projeto. Os ZIPs individuais são alternativas para testar um carregador isoladamente. Não misture as versões.

## Roteiro curto

1. Em Stock Classic com limite 6, parta da nave do save original. Use Kerbin → Eve → Kerbin → Kerbin → Jool, retorno 2:1 e Laythe, estacionamento a 15.000 km. Selecione durante a busca. Confira a identidade em select, refit e verified no KSP.log. A sonda pode revelar uma projeção insegura antes dos nós de Kerbin. Confira que os dois flybys recebem nós reais e confira o periastro de Jool depois do último. Exija pelo menos 206 km antes da mira, passagem segura em Laythe e captura somente com os encontros confirmados. Se o alerta persistir, não execute a cadeia.
2. Em OPM Retooled, limite 6, tente Kerbin → Eve → Kerbin → Jool → Jool → Plock, 1:1 e Karen, estacionamento a 150 km. Deixe o jogo avançar antes de aplicar. Se a fase da nave mudou e o freio não fechar, confira que os nós anteriores continuam intactos. Escolha Ressincronizar e aplicar. Confirme separadamente eventual substituição de nós. Confira mesma lua, ramo e semente, horários revisados, custo e segurança do periastro. Se não fechar, o alerta deve permanecer. Captura direta exige escolha explícita.
3. Faça F5/F9 e confira a seleção antes de repetir. Envie KSP.log e o dump imediatamente após cada falha, antes de outra tentativa. Os tempos abaixo pertencem às gravações, não são horários universais de teste.

## Evidências preservadas

Os originais permaneceram nas instalações. Caminhos das pastas em horário UTC

- <KSP_CLASSIC>\GameData\MGA_PC\PluginData\dumps\20261229-022255-3541890Z
- <KSP_OPM>\GameData\MGA_PC\PluginData\dumps\20261229-023029-3577721Z

Cada diagnóstico usa o KSP.log da própria instalação em 28/12/2026, hora local. Os fixtures possuem estados e constantes orbitais das respectivas instalações. A versão 2 do JSON é o esquema. Os arquivos antigos não incluem fase da publicação nem identificador imutável da candidata. Sementes não provam qual versão foi aplicada. Nesta revisão searchVersion e searchPhase acompanham a publicação e o refit e são opcionais nos saves antigos.

## Stock — Jool antes das duas correções

A seleção manual ocorreu às 23:22:13.127. Às 23:22:23.579 o KSP congelou UT 4794,341992. A partida em UT 12421208,242641 teve erro de vetor de 1,44e-12 m/s. Na saída de Kerbin a diferença de posição foi de 0,0000105 m. A correção em Eve foi 0,000002376 m/s. O solver tinha patchLimit 6 e maxTotalPatches 150.

A sonda de UT 21148460,297186 aumentou a lista de 6 para 12 trechos. A cadeia do log mostra Kerbin em UT 25455178,699 e 43861419,964 com ambas as transições ENCOUNTER → ESCAPE. Nenhum dos dois nós corretivos estava inserido. Jool apareceu em UT 67978739,054 com raio de periastro 6116456,115 m. Altitude 116456,115 m, atmosfera até 200000 m, piso 206000 m, alvo planetário 210000 m antes da mira lunar. A projeção penetrava a atmosfera de Jool, 89543,885 m abaixo do piso. Não era uma colisão com Kerbin nem uma lua incidental. A parada ocorreu antes de MoonAim. Não existe medição no jogo do periastro corrigido dessa tentativa.

O defeito de encadeamento foi avaliar a extrapolação além do próximo flyby pendente como se já contivesse sua correção. A sonda ainda verifica todas as entradas. Somente na inserção integral, para uma entrada posterior esperada na respectiva janela e com flyby real pendente, registra o risco provisório e deixa o nó anterior corrigir a saída. O próximo encontro, uma SOI inesperada, uma inserção avulsa e a nave já em voo continuam sujeitos à parada imediata. A remoção da sonda reconfirma o prefixo até o próximo impulso. O aplicador verifica os trechos reais em cada passo, antes da mira e no final. Uma projeção insegura não autoriza captura.

Às 23:22:36 houve outra aplicação que terminou por tempo de sondagem. Às 23:22:44 o refit de Laythe custava 764,005039 m/s contra máximo 416,131438. O dump às 23:22:55 contém dois nós e seis trechos, não os 12 da primeira tentativa. As datas do plano alinhado posterior são 12421250,711 / 16797139,890 / 25482519,303 / 43888708,230 / 69283158,803 s UT. Total 1412,822079 m/s, semente 47, ramo 0. Nave no dump em UT 4828,942, a 891277,301 m, e 0,0083, i 0,9759°. O plano parcial foi reconstruído com aligned, scheduled, seed e returnSolution. Na órbita prevista o freio reproduz 415,131438 m/s. A órbita do dump gera 764,002941 m/s e desloca a partida em −2768,21 s. Com ressincronização, o total foi 1412,840463 e o freio 415,131277 m/s. Esse replay não substitui o teste do solver real.

## OPM — Plock e Karen

Rota selecionada às 23:29:54.504. Falhas às 23:29:59, 23:30:14 e 23:30:23 em SelectedRoute.Refit → Moon.Brake, antes de remover ou inserir nós. Dump às 23:30:29, UT 9179,700, zero nós, só a órbita inicial. Nave com a 749928,500 m, e 0,0284 e i 15°. Semente 44, ramo 0. Épocas originais em UT 10256077,001 / 16349590,979 / 34089946,343 / 78553094,732 / 183134620,791 / 732019731,075. Δv de 2155,807750 m/s. Limite de encontros 6.

A entrada original em Plock em UT 731169857,8031425 usa r = (−459017295,915, 383218344,281, −133882422,215) m e v = (539,333126, −450,701403, 157,363584) m/s. No mesmo referencial e com a órbita reconstruída da partida, o fechamento recuperou a entrada a 0,000031 s, 0,0000053 m e 8e-12 m/s. O freio reproduziu 446,747314 m/s. A tabela completa com vetores locais, manobras e parâmetros está em replay/result.txt no diagnóstico.

Propagando o estado de partida salvo de volta à época do dump, a diferença para a nave exportada é 351,242 m e 0,056222 m/s. Propagando a nave exportada até a partida fixa do plano, a diferença chega a 763174 m. A origem da alteração da órbita no jogo não consta do dump. A primeira divergência é anterior à lua. Ao sincronizar essa nova órbita o fechamento ressonante ainda tem sucesso, mas muda a partida em −371,539 s. A entrada em Plock passa a UT 730356944,608, diferença de −812913,195 s, 159847,238 m e 0,253084 m/s. O novo MoonBrake não encontra Karen. O limite original era 447,747314 m/s. Não foi demonstrada troca de versão, erro de eixo ou perda de parâmetros.

A opção de ressincronização ajusta a primeira duração com secante, preservando o horário planetário final a 1 ms, com até nove fechamentos, deslocamento até 3000 s e limites da perna original. Reavalia no catálogo atual, verifica ramo, encontros secundários e freio completo da mesma lua. Se não convergir, aumentar o custo além do limite ou perder a geometria, interrompe. A órbita exportada exigiu ajuste de −266,439536 s no primeiro encontro. Partida revista em UT 10255705,406304. Total 2155,668280 m/s.

|Parâmetro|Plano|Ressincronizado|
|---|---:|---:|
|Mira UT|731169977,803143|731169976,852404|
|Entrada Karen UT|732022247,994889|732022247,997517|
|Periastro Karen UT|732023478,796718|732023478,800564|
|Saída Karen UT|732024709,598546|732024709,603611|
|Captura Plock UT|732026675,860071|732026675,867219|
|Altitude Karen em m|14919,990|14919,990|
|Altitude Plock em m|23261,973|23262,390|
|Mira em m/s|5,809801|5,809793|
|Captura em m/s|440,937513|440,937191|
|Freio em m/s|446,747314|446,746984|

## Ciclo de vida e regressão

O produto anterior já continha CheckProbeEncounters e o recálculo integral do MoonBrake no refit. A comparação é de código, sem replay em jogo de um ZIP anterior. Na dinâmica, os trabalhadores fecham e refinam, fazem Polish e escolhem o freio antes de publicar. A revisão repete o refit apenas em candidatas competitivas com nave disponível, antes de adquirir a trava final. Rejeições registram motivo e deixam a versão anterior disponível. O teste compara identidade da lua, razão, ramo e semente. Não há alteração do DE.

Os snapshots substituem a lista e o painel copia as linhas superficialmente. Planos e arrays internos continuam compartilhados para leitura. Choose e o refit produzem planos separados, o seed e a solução usada por Close são clonados e a inserção trabalha com uma cópia da lista de nós. Não observei mutação do seed durante os replays. Isso não prova imutabilidade profunda. A seleção continua fixada por identidade da entrada. Os testes exercitam publicação inválida, alternativa válida, rejeição posterior, publicação concorrente durante refit, versão selecionada e freio. O teste de concorrência usa duas versões de mesma geometria e desempate por versão. A operação de aplicar no jogo permanece pendente.

A auditoria direcionada reexecutou as tentativas das cinco melhores de cada um dos seis cenários e sete controles adicionais, com e sem freio, convencionais e ressonantes. Foram 37/37 versões e custos reproduzidos a 0,00001 m/s. Houve 64 verificações de candidatas competitivas, mediana 11,34 ms e máximo 610,62 ms em uma convencional. Os tempos são individuais no Mono, não uma garantia de latência de interface ou interrupção. Não houve nova busca longa. A suíte NUnit offline passou 326/326 e os builds foram compilados com -warnaserror. Ainda é necessário medir no KSP a latência, a interrupção sob carga, a cadeia de nós e o custo após a troca real de órbita.
