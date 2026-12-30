# Arquivo de pesquisa do MGA_PC

A implementação de voo fica nos projetos da raiz. Estas pastas são estudos históricos. As árvores Dynamic e Dynamic2 incluem cópias do código necessárias para comparar algoritmos. Evite copiar o conteúdo para GameData. Alguns scripts recriam fontes instrumentadas e diretórios de trabalho. Execute em uma cópia de pesquisa separada.

- SharedGrid e LegDP estudam grade compartilhada, limites inferiores e gabaritos renovados. As épocas e sementes fazem parte dos dados.
- Corredor e Regioes exploram a cobertura das sequências convencionais. Os replays e as tabelas registram os casos de controle.
- Lunar2A, LunarAudit e LunarB investigam frenagem, custo e subdivisão. Consulte o README de cada pasta para gerar as fontes instrumentadas e rodar os ensaios. Dados frozen são referências de regressão.
- Dynamic guarda a primeira busca progressiva. Dynamic2 documenta a validação de aplicação, DSM antes, dentro e depois do retorno e a busca intercalada. Comece por MIX.md, B1.md e mix/convergencia.html. Os gráficos e os CSVs resumem execuções históricas.
- A variável RET dos scripts Mono aponta para uma instalação compatível local. Não use os caminhos de instalação das máquinas de origem. Os logs brutos, executáveis, dumps de diagnóstico e ZIPs de teste são gerados localmente. Para reprocessar contadores que leem logs, rode primeiro o ensaio correspondente.

O commit que adiciona este arquivo conserva os projetos da raiz em 5fc36b8, usados como controle antes da consolidação da RC1. Use esse commit em um worktree separado para os ensaios que referenciam o Core anterior. A RC1 não compila nem distribui estas pastas. B2, novas razões e a continuação do corredor permanecem fora da versão 1.0.
