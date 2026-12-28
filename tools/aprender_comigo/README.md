# Aprender comigo · Revisão de partidas

Ferramenta experimental para comparar gravações locais de um mesmo mapa no PC. O relatório propõe um percurso e interrompe o encadeamento na primeira dúvida. Uma observação posterior continua disponível para revisão. Nenhum arquivo é importado pelo MacroTouch. O analisador não captura a tela, não controla mouse ou teclado e não usa serviços externos.

## Abrir uma análise

Abra `partidas.html` localmente. Em **Etapas**, escolha uma rodada, percorra o rascunho e selecione as fotos para ampliá-las. Em **Comparar rodadas**, clique no estado de uma etapa para investigar a diferença. **Ritmo de leitura** exibe a primeira imagem compatível com o recorte do preço e a primeira que também satisfaz as outras condições. Os tempos estão em minutos, segundos e milissegundos.

Na etapa **Defesa na entrada**, os círculos destacam a formação reconhecida. Em **Evolução das Star Fruits**, confira quais das cinco posições mostraram nível 5 e quais ainda têm um ponto de interrogação. A aba **Deslocamento** compara a mesma margem do caminho antes e durante a vitória. Quando a gravação inclui a votação seguinte, o painel também pode medir a pista após o reinício. Gere o relatório com `--com-fotos` para consultar os marcadores. Os arquivos HTML anteriores conservam a análise antiga.

| Indicação | Interpretação |
| --- | --- |
| Observado | O critério visual ou temporal descrito foi atendido no trecho. |
| Estimado | Há uma pista ou um horário reconstruído. A conclusão exige confirmação. |
| Pendente | Faltou evidência ou há mais de uma interpretação. |
| Bloqueado | A trajetória perdeu a oportunidade, encontrou conflito ou excedeu o prazo. |
| Isolado | O simulador já tinha parado antes desta etapa. As imagens continuam mostrando a partida que a pessoa jogou. |

O JSON `aprendizado.percursos` de versão 1 contém os mesmos resumos, referências numéricas das fotos, indicações de revisão e vínculos entre etapas. É um rascunho de estudo com `executavel=false`. Não é um arquivo de importação. A comparação de ritmos descarta amostras próximas, sem interpolar nem reproduzir o tempo de processamento do jogo.

O número de etapas varia por partida. A trilha separa painéis de unidades quando há outra decisão entre eles e identifica as repetições com sufixos como `geral-2` e `reforcos-2`. A última foto de cada etapa situa a observação no tempo. A sequência dos primeiros painéis de cada tipo ajuda a recuperar a ordem da estratégia, sem determinar quantas unidades foram compradas.

## Reproduzir com os dados locais

Use Python 3.10 ou superior com Pillow 9.1 ou superior em um ambiente separado do aplicativo. A referência de desenvolvimento usa Python 3.14 e Pillow 13. Os testes sintéticos independem das partidas pessoais. A simulação real depende das três gravações de calibração, que ficam fora do Git.

1. Mantenha cada JSON em `Macros`, com a pasta irmã `Gravações` contendo o índice e os JPEGs da sessão. Use os arquivos originais de PC, janela cliente 1366 × 705, em ordem de coleta. O perfil espera 314, 309 e 404 amostras, respectivamente. Os números de fotos de ensino aparecem em `visao.py`, `numeros.py`, `paineis.py` e `gerente.py`.
2. No PowerShell, nesta pasta, defina `$primeira`, `$segunda` e `$terceira` com os caminhos dos três macros. Use `$saida` para uma pasta nova com pai existente fora dos repositórios.
3. Para comparar outra gravação, defina também `$nova` e escolha uma pasta nova em `$outraSaida`. O leitor rejeita identificadores repetidos e duplicação exata da série de JPEGs. O desenho das regras de formação, rolagem e deslocamento já levou em conta a quarta partida. Para medir o desempenho fora desses exemplos, use uma nova coleta sem ajustar as regras.

```powershell
python -B simular.py "$primeira" "$segunda" "$terceira" --saida "$saida"
python -B simular.py "$primeira" "$segunda" "$terceira" --avaliar "$nova" --saida "$outraSaida" --com-fotos
```

Para uma rodada completa, use o comando acima mesmo que a gravação comece no Play Again anterior. Se a vitória dessa rodada ficar incompleta, o experimento deixa a medição pendente. Reserve `--avaliar "$nova" --trecho-curto` para uma captura à parte que começa no terreno logo antes da vitória. Só nesse modo o experimento usa o primeiro resultado anterior à votação. Uma defesa na partida seguinte impede a leitura curta.

O padrão gera o painel sem imagens. Com `--com-fotos`, o HTML incorpora JPEGs inteiros das etapas, até 12 MiB por gravação antes da codificação. O JSON não contém fotos nem uma sequência de comandos. Mantenha ambos privados e confira mensagens, notificações e nomes de jogadores antes de compartilhar imagens. A saída nunca sobrescreve uma pasta existente.

## Como interpretar as regras

- **Abertura** — esperar a votação e o início da onda. Propor ligar o Auto-skip uma única vez se estiver desligado. Preservar a seleção existente. Para a primeira Star Fruit, combinar seleção, contador zero, vantagem de pelo menos 10 pontos do verde sobre o vermelho e saldo de pelo menos 500 se for legível. O limiar de 85 é uma nota de semelhança. Não expressa uma probabilidade. Procurar a oportunidade por até 12 s e o painel da unidade por até 2,5 s, sem repetir a proposta. A comparação posterior com o clique exige horários originais vinculados aos passos em `MacroFrameTiming.Bind`.
- **Formação** — procurar cinco flores distintas na região da entrada. O miolo deve ter pelo menos cinco pixels escuros cercados nos quatro sentidos por pétalas da mesma flor, para excluir o piso exposto entre as pontas das setas. Exigir pelo menos 22 px entre centros e conferir a mesma disposição em duas imagens diferentes, com tolerância de 6 px e intervalo de até 1,5 s. Se houver oclusão, seleção ativa, uma sexta candidata ou mudança de formação, a confirmação precisa recomeçar. Se as cinco aparecerem só depois de outras unidades, a defesa inicial fica pendente e a formação posterior ganha sua própria etapa. O painel anterior a X e seu fechamento posterior ajudam a revisar a realocação. A venda continua dependendo da identificação da unidade.
- **Auto Upgrade geral** — registrar o primeiro estado ligado e cada mudança de desligado para ligado entre fotos consecutivas da mesma abertura do Manager. Uma leitura incerta, uma lacuna ou o fechamento do painel interrompe a comparação. A contagem inclui só as transições comprovadas. Um botão já verde ao reabrir a lista não prova outro clique.
- **Bronze cedo** — procurar a melhoria individual e cruzar o retrato com o nível atual, nome, colunas e botões de fim de evolução antes dos reforços. O número da próxima melhoria pode enganar.
- **Star Fruits primeiro** — acompanhar a posição da barra do Manager numa lista de cinco. Ler só os retratos inteiros e cruzar nome, imagem, nível e cadeado. A sequência 1–2, 3–4, 4–5 cobre cinco posições distintas. É preciso ver as cinco no nível 5 em uma única abertura de até 5 s, com a mesma formação, Auto geral ligado e saldo de pelo menos $6.019 para Bronze e Soulshard no momento da decisão. O índice é uma posição na lista. Uma troca de ordem invisível entre fotos pode enganar a leitura.
- **Tempo da escolha** — o observador procura primeiro o sinal nas fotos. A análise posterior exige horários originais e uma única tecla 2 entre o primeiro painel de Star Fruit e o painel da Bronze, depois do sinal. Uma seleção já em andamento encerra a busca. Se aparecerem só duas linhas no nível 5, saldo de pelo menos $40 mil sem queda por 800 ms ainda pode justificar uma revisão manual. Essa pista nunca confirma as cinco.
- **Prioridade e fim** — associar cada sequência de T a no máximo uma aparição posterior de Strongest em uma das duas unidades esperadas. Isso não identifica seis instâncias diferentes. O título da vitória precisa permanecer visível até uma foto posterior com Play Again. Se ambos aparecerem juntos na primeira leitura, a ordem fica pendente. O retorno ao mapa exige evidência separada.
- **Cronologia** — a primeira compra é conferida em todas as fotos até a confirmação do painel, mesmo nos ritmos que pulam amostras. Um painel incompatível interrompe a associação. A defesa entra na trilha quando a formação está confirmada, inclusive se o Auto tiver sido ligado antes.
- **Foco e gravação** — ao encontrar `BreakBefore`, o observador não une os trechos. Índices antigos sem a marca não permitem excluir uma pausa curta. A fila só conta em `Skipped` o segundo recusado que não foi recuperado. O perfil continua recusando índices com descartes registrados.
- **Limites** — lacunas acima de 1,5 s e fotos ilegíveis impedem comprovar continuidade. Uma leitura numérica ausente permanece desconhecida. A contagem de leituras indica cobertura, sem medir acurácia. A maior pausa de pelo menos 10 s na janela de evolução é mostrada para revisão. A espera final permanece separada. Nenhum tempo é alterado.

## Experimento de deslocamento

A comparação usa as fotos originais e fica fora da decisão do percurso. O painel usa como base a última foto livre antes da vitória. Para estimar o deslocamento local, compara a ponta do galho, a cruz e as pedras nos dois sentidos e exige concordância das bordas em pelo menos cinco de sete trechos da pista. Em caso de empate local, a posição central também precisa ser um dos melhores encaixes. Se faltar contraste ou se as referências divergirem, o resultado fica pendente. O limite de estudo é 8 px por eixo.

Os pontos numerados associam um passo gravado na margem esquerda à seleção de Star Fruit, ao painel posterior e à flor visível na formação e nas duas fotos comparadas. A projeção precisa de apoio da pista perto do ponto e de confirmação pela flor em até 3 px. A janela de resultado cobre parte do mapa. Não se extrapola o ajuste para os pontos escondidos, para botões ou para outra partida. Mesmo uma prévia verde exige conferir vagas e dinheiro. Uma prévia vermelha também pode ocorrer perto de outra planta.

Para investigar **persistência**, continue gravando após a vitória. Deixe Play Again visível por um ou dois segundos, clique e vote no nível 5. Mantenha o mesmo zoom e a câmera parada. Quando a votação fechar, deixe o mapa livre por cinco segundos antes de parar a gravação. Na coleta da rodada inteira, comece na votação ou no Play Again anterior, solte 1 antes do clique e mostre o topo, o meio e o fim do Manager em uma mesma abertura de até cinco segundos.

O experimento procura a votação e a primeira imagem livre em até 30 s desde o botão. Acompanha a pista por até 5 s a partir dessa imagem. Exige ao menos três leituras independentes cobrindo 2 s ou mais e variação vertical total de até 1 px. Uma transição ainda encoberta pode impedir a leitura da primeira imagem. Conflitos posteriores deixam a estimativa pendente. O painel mostra a primeira e a última medidas. Só várias transições consecutivas permitem investigar acúmulo. O deslocamento horizontal após a votação continua fora deste experimento.

## Validação pendente

Nas próximas coletas, conferir o reinício e uma sessão inédita. Quando as referências forem ajustadas, comparar novamente a formação inicial e a tardia, a ordem dos painéis e as ativações do Manager, as cinco posições na rolagem da quarta e a associação dos passos na vitória. Nenhum ritmo simulado reproduz integralmente o motor de Fluxos. O experimento mantém as posições originais e não responde por cliques no jogo.

Na passada final, os casos sintéticos desta pasta podem ser executados com `python -B -m unittest discover -s tests`. A revisão visual do HTML e a validação do aplicativo são etapas separadas.
