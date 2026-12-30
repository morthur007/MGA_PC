[MGA_PC](../../README.pt-BR.md) · [English](../Technical.md)

# Como a solução chega ao mapa

O Core trabalha com um retrato da hierarquia de corpos e de seus estados orbitais. Avalia transferências, geometria dos flybys e partida da órbita de estacionamento. As candidatas do modelo pontual passam por refino com esferas de influência (SOI) finitas. Uma passagem insegura, um retorno que não fecha ou uma lua no caminho podem invalidar a solução.

A busca progressiva começa com rotas convencionais e um grupo de ressonantes. Depois intercala cobertura, aprofundamento, recuperação e tentativas com DSM. As filas compartilham as threads disponíveis. Quando todas têm trabalho, a proporção pretendida de tarefas é 4:2:1:1. O tempo por tarefa varia. A sequência tem identidade própria e cada trajetória tem uma versão. As melhorias passam pela avaliação de chegada e verificações de reprodução antes da publicação.

Um retorno 1:1 ou 2:1 tem dois encontros distintos com o mesmo corpo. Uma DSM interna divide o retorno em um arco propagado e outro calculado para alcançar o reencontro. O plano guarda o ramo e os tempos. O custo da manobra entra no total. Cobrir todas as sequências não comprova o ótimo global.

Na aplicação, o mod lê os trechos do KSP após cada nó. Correções em flybys podem ser minúsculas. Encontros ausentes podem exigir sondas temporárias. A captura depende do encontro confirmado. Impulsos instantâneos, precisão orbital e empuxo finito limitam a concordância em voo. Veja os [exemplos](Examples.md).
