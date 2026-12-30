# MGA_PC experimental — ressincronização em OPM

Feche o jogo. Faça backup da pasta GameData/MGA_PC e dos saves. Mova a versão anterior para fora de GameData e extraia um único ZIP na raiz do jogo. Multi usa os dois carregadores do projeto.

1. Retome o save OPM em torno de Kerbin. Use limite de encontros 6, estacionamento a 150 km em Plock, freio em Karen, sequência Kerbin → Eve → Eve → Kerbin → Jool → Plock e retorno 2:1. A versão observada na busca automática foi B.1.43.0, semente 43.
2. Aplique. Se a órbita mudou e o freio falhar, escolha Ressincronizar e aplicar. Confira no KSP.log a versão, a linha verified e os encontros reais. Se a aplicação não chegar ao fim, não execute os nós parciais. Faça um dump imediatamente, sem repetir a aplicação antes, e guarde o log.
3. Confirme as duas passagens por Eve, Kerbin, Jool, a entrada em Plock, o periastro em Karen e a circularização. O resultado offline é uma previsão. A confirmação dos trechos depende do KSP.

## Evidências

Instalação Kerbal Space Program OPM, GameData/MGA_PC/PluginData/dumps/20261229-131413-8601613Z. KSP.log de 29/12/2026, hora local 10:13:49. O primeiro refit perdeu o freio, depois a ressincronização falhou antes da inserção. A mesma versão B.1.43.0, fase B, semente 43, ramo 0 chegou às duas tentativas. O dump registrou zero nós e uma órbita inicial.

O filtro Moon.Sync exigia erro absoluto de chegada abaixo de 0,001 s. O primeiro erro era −1951452,841447 s. As últimas estimativas oscilaram em torno da raiz. A última foi −0,001382232 s após nove iterações. Não se chegou à revalidação lunar dessa tentativa. A secante anterior recalculava sua inclinação usando dois resíduos muito próximos, sensíveis à resolução do fechamento de SOI finita.

A revisão conserva a inclinação estimada quando a diferença de resíduos é pequena, mantém extremos de sinais opostos e usa o ponto médio quando a secante sai do intervalo ou repete o instante. O teto local passou para 18 fechamentos apenas na ressincronização explícita. Permanecem a tolerância de 1 ms, o limite de ajuste de 3000 s, o ramo, o freio completo e as verificações físicas e de custo. Em caso de falha a mensagem explica a sincronização e o log passa a registrar também r e v da nave no instante congelado.

O estado salvo em UT 9100,160 é 24,46 s posterior ao congelamento em UT 9075,700. Retropropagar esse estado não reproduz exatamente a nave real no instante da tentativa. Na época nominal ambas as DLLs convergiram offline. Em UT 9081,200 a DLL anterior falhou com erro de +1,007795 ms. A revisada convergiu em oito iterações com −0,618815 ms. Foram comparados 40 instantes espaçados em 0,5 s e o dump original no Mono do Retooled. Resultado anterior 40/41 e revisado 41/41. A comparação usa as mesmas entradas em ambas as DLLs. Não houve nova busca global.

Para repetir, execute python3 eve-replay.py na pasta Dynamic2 com RET apontando para a raiz Retooled. O script compara a DLL do ZIP Multi de aplicacao/ com exp/Retooled. Os arquivos eveCheck/before.log e after.log contêm a varredura. O teste ReturnApplicability usa o fixture ReturnEveSync.json e o replay completo com parâmetros lunares está em replay/eve.txt. Os arquivos originais do jogo foram apenas lidos.
