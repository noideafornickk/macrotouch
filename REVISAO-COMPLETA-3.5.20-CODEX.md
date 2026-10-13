# Revisão completa do MacroTouch 3.5.20

Revisão para Adriner e Claude, realizada em 12/10/2026. Os nomes de algumas rodadas usam 13/10 porque os registros são em UTC. Base Git: `b4267d3`, importação da 3.5.16; estado revisado: fontes da 3.5.20, incluindo as **57 entradas pendentes** que já estavam no working tree.

## Veredito

A base está bem organizada e reaproveita os componentes principais. Não encontrei um segundo motor ou uma versão simplificada escondida do seletor de macros. Contudo, **não fecharia esta versão como totalmente revisada e sem pendências**: confirmei seis defeitos de interface/integração, quatro P2 e dois P3, além de fragilidades na validação.

Nenhum dos seis demonstra perda de macros ou entrada física presa no jogo. São problemas de ações involuntárias, estado visual e conteúdo inacessível/cortado. Eu corrigiria esses pontos antes de fechar a rodada para distribuição mais ampla, sem redesenhar o app nem refatorar seu motor.

Esta foi uma revisão: **não alterei código de produção, testes existentes, configurações pessoais, instalação ou atalhos; não fiz commit nem publicação**. Foram acrescentados este relatório e ensaios diagnósticos na pasta ignorada `artifacts/`.

| ID | Prioridade | Achado |
| --- | --- | --- |
| R1 | P2 | O teclado visual mistura o estado das duas vagas e pode manter ou apagar uma tecla indevidamente. |
| R2 | P2 | Botões direito e do meio executam ações primárias em controles personalizados. |
| R3 | P2 | A lista de macros da captura sai da tela a 200%. |
| R4 | P2 | Atalhos longos sobrepõem o nome da vaga e escondem a tecla de parada no resumo. |
| R5 | P3 | A prévia da pílula corta seu início em janela estreita. |
| R6 | P3 | Biblioteca → Organizar ainda usa uma construção de menu fora do padrão compartilhado. |

P2 significa correção funcional/UX relevante; P3, inconsistência visual de menor impacto. As ocorrências da mesma causa foram agrupadas, não contadas como vários defeitos independentes.

## Escopo e provas

Foram examinados os diffs e arquivos novos das últimas rodadas, seus chamadores, componentes compartilhados, persistência afetada e as entregas 3.5.17 a 3.5.20. A revisão paralela cobriu layout/Controle, seletores e Biblioteca, teclado/pílula e suas tabelas de fechamento. O inventário tem 110 arquivos C# de produção e 92 arquivos C# de testes; isso não significa uma prova formal de cada linha.

Os critérios de interface foram reutilização, coerência entre entradas da mesma ação, hierarquia, acesso pelo teclado, conteúdo longo, área útil/DPI, ciclo de vida dos controles e custo de desenho. As sondas usaram componentes reais com dados sintéticos. Nenhum macro pessoal foi executado e nenhum comando foi enviado ao jogo.

### Resultado dos testes

| Verificação | Resultado e registro |
| --- | --- |
| Compilação de produção e testes pela rotina normal | Concluída dentro da suíte isolada. Não substitui o executável instalado. |
| Suíte completa atual | **735 aprovados, 6 falhas e 3 ignorados, de 744 grupos**. [Registro completo](artifacts/test-isolated-20261013-023119-b334aa15/run.json). Não foi uma rodada verde. |
| Reexecução focalizada das falhas adicionais | **4/4 aprovados**, sem mudar fontes ou testes. Os filtros também incluíram o caso vizinho de regravação para fluxo. [Registro](artifacts/test-isolated-20261013-024422-0cbae196/run.json). Não apaga as falhas da rodada completa. |
| Entrada dos controles | Sonda em memória, sem janela exibida, confirmou esquerdo/direito/meio produzindo ações. [Fonte](artifacts/audit-ui-3520/PickerMouseProbe.cs). |
| Layout e atalhos | Sonda em desktop privado confirmou cortes e overflow. [Fonte](artifacts/layout-audit-3520/Probe.cs), [resultado](artifacts/layout-audit-3520/stdout.log). |
| Teclado e prévia | Sonda em desktop privado confirmou os dois casos de estado compartilhado e a posição horizontal negativa da prévia. [Fonte](artifacts/review-overlay-3520/OverlayRepro.cs), [resultado](artifacts/review-overlay-3520/stdout.log). |
| Desempenho do desenho | Sonda sintética sem captura/entrada, com 12/60/200 reações e 100/2.000/10.000 passos. [Fonte](artifacts/review-perf-3520/RenderProbe.cs), [medidas finais](artifacts/review-perf-3520/results.txt). |
| Higiene do diff | `git diff --check` sem erros. |

As seis falhas da suíte completa se dividem assim:

1. **Três fronteiras de captura real**, conhecidas nas execuções em desktop privado: Vigia com janela travada, exclusão das janelas do app da foto e Testar agora sem janelas por cima. Não foram convertidas em aprovação nem repetidas na tela ativa nesta rodada.
2. **Duas falhas do guard de visibilidade**, nos grupos de nome após gravar (3.5.2) e Regravar (3.5.4): janela de ensaio considerada visível por mais de 300 ms. Passaram na repetição focalizada. A causa exata dessa intermitência não foi isolada; não há prova de regressão da gravação por essas mensagens. Os testes restauram a opacidade após transições em `tests/Fixes352Tests.cs:892` e `tests/Fixes354Tests.cs:518`; o guard está em `tests/RegressionTests.cs:530–596`. Investigar o ciclo de exibição dessas fixtures sem desligar o guard global.
3. **Uma comparação frágil de JSON no teste de Lixeira**, detalhada em T1 abaixo. O próprio resultado da falha não mostra mudança de dados.

Os três ignorados são duas fixtures privadas do estudo de câmera pausado e o ensaio da pílula com foreground global, que requer desktop ativo. Windows 11 físico, monitores reais em DPI diferente e uma partida completa não foram validados nesta rodada. Os testes de API/estilo e DPI simulado não substituem essas provas.

A primeira tentativa da suíte nem chegou aos testes: o Windows PowerShell filho herdou caminhos de módulos do PowerShell 7 do ambiente e não encontrou `Get-FileHash`. A rodada válida acima foi iniciada com Windows PowerShell 5.1 e `PSModulePath` de seus módulos, só naquele processo. [Tentativa de preparação](artifacts/test-isolated-20261013-023036-8b4419b1/run.json). Nenhum script do projeto foi alterado para contornar isso.

## Achados e correções recomendadas

### R1 Estado do teclado visual sem separação por vaga

**Locais:** `src/MainForm.Keys.cs:272`, `:510`, `:521`; `src/KeysOverlay.cs:154`, `:165`.

**Cenário A:** um fluxo roda na vaga do PC e um macro na vaga do emulador, ambos mostrando teclado. O macro segura D ou um botão do mouse. Desligar a opção de teclado para macros mantém o overlay em modo `play`, porque o fluxo ainda o utiliza. A limpeza só acontece ao mudar de modo; o filtro de elegibilidade descarta também a soltura recebida da vaga agora desativada.

**Prova:** dez segundos depois, `key=True; mouse=True; animating=True; mode=play`. A indicação permanece acesa e a repintura continua trabalhando. **Não é uma tecla física presa no jogo.**

**Cenário B:** as duas vagas apertam W; uma solta W enquanto a outra continua segurando. O desenho apaga W. A coleção compartilhada de teclas não registra qual vaga ainda contribui para o aperto; o mouse também usa estado compartilhado.

**Correção:** registrar teclas e botões por vaga, agregar o desenho e retirar a contribuição de uma vaga ao desligar sua opção, parar ou trocar a execução. A soltura precisa consumir um aperto registrado mesmo que sua vaga tenha deixado de ser elegível. Apenas limpar tudo não basta: apagaria o estado legítimo da outra vaga.

**Teste que pega:** duas vagas habilitadas, apertos simultâneos da mesma tecla e solturas alternadas; depois, desativar uma preferência durante um aperto, mantendo a outra vaga ativa. Verificar o estado agregado e o fim da animação. O teste atual em `tests/Keys3520Tests.cs:397–403` solta a tecla antes de mudar a escolha, portanto não exercita a falha.

### R2 Ações primárias aceitam qualquer botão do mouse

**Local principal:** `src/Ui/MacroPicker.cs:694–725`.

**Cenário:** Controle → Trocar → botão direito numa linha troca o macro. Nas listas de Fluxos, escolhe o macro da reação. Sobre Novo macro, o direito ou o botão do meio dispara a ação de criação/preparação de gravação, em vez de ser ignorado. O handler não verifica `e.Button`.

A mesma condição está em componentes reutilizados:

| Componente | Local | Efeito observado com direito e meio |
| --- | --- | --- |
| MacroPicker | `src/Ui/MacroPicker.cs:694` | Emite escolha e pedido de novo macro. |
| Segmented | `src/Ui/Kit.cs:1043` | Muda a seleção; no seletor de velocidade isso persiste a configuração (`MainForm.Shell.cs:618`). |
| NavList | `src/Ui/Kit.cs:1530` | Muda a seleção. |
| TabStrip | `src/Ui/Shell.cs:558` | Troca de aba. |
| ScrollBarThin | `src/Ui/Shell.cs:1210` | Inicia alteração da rolagem. |
| HotkeyCapture | `src/Ui/HotkeyCapture.cs:49` | Arma a captura de uma nova tecla. |

**Correção:** exigir botão esquerdo nas ações primárias, seguindo os controles do app que já fazem essa distinção. Manter interação por teclado e eventuais ações de contexto deliberadas. Não aplicar uma troca cega a toda seleção de linha: selecionar uma linha com o direito pode ser intencional.

**Teste que pega:** esquerdo funciona; direito/meio não escolhem nem fecham a lista, não criam macro/autoclique, não persistem seleção e não armam captura de atalho. A sonda chama os handlers em memória, sem mover o mouse. O problema é anterior à 3.5.19, mas permanece na versão revisada.

### R3 Lista da captura excede a área útil a 200%

**Locais:** `src/Ui/MacroField.cs:114–124`; `src/CaptureTool.cs:236`, `:604–609`, `:831–833`.

**Cenário:** Capturar no jogo → recortar → Rodar macro → abrir a lista, com oito macros e a opção de gravar um novo. Área útil 1366×728, DPI simulado em 200%.

**Prova:** a barra passa de 1280×484 para 1280×788; o seletor tem 600×597, começa em Y=278 e termina em **Y=875**, fora da área útil. A preparação ficou contida a 100%, 125% e 150%; a falha demonstrada é a 200%.

**Causa:** `MacroField.Show` pede altura ao pai sem reduzir as linhas. `CaptureBar` adota `_listRoom` sem teto; `KeepOnScreen` só reposiciona. O `MacroPicker` já possui `FitHeight` e `Room`, usados em outros caminhos, mas essa fronteira não é aplicada aqui.

**Correção:** limitar a janela à área útil, posicionar a lista acima/abaixo conforme o espaço e usar o ajuste de altura do componente com rolagem para as opções restantes. Centralizar a regra no wrapper para beneficiar seus outros chamadores.

**Teste que pega:** imagem sintética, tela curta e DPI 200%; afirmar janela e seletor inteiros dentro da área útil, além de alcançar a última opção por teclado e roda. O teste antigo `tests/Fixes354Tests.cs:75` só confere o topo na janela curta, não que o rodapé da lista caiba.

### R4 Atalhos longos colidem com o conteúdo do Controle amplo

**Locais:** `src/Ui/SlotRow.cs:117–138`, `:164`; `src/Ui/Shell.cs:966–974`; `src/MainForm.ControlWorkspace.cs:39`, `:328`.

**Cenário:** usar o atalho válido **Ctrl + Shift + Alt + F12**. Em Controle 1000×728 com trilho fixado, o cartão de vaga de 366 px reserva 91 px para Remover. A cápsula de estado começa em X=70, enquanto o nome tem área mínima X=52..72: há sobreposição e perda da identificação do macro/jogo.

Em 1366×728, com Como rodar recolhido, o resumo usa largura fixa de 250 px. Sua linha Teclas precisa de **211 px e tem 140**; a segunda tecla, F5 para parada geral na fixture, fica fora do cartão. O atalho continua funcionando: o defeito é sua apresentação.

**Provas visuais:** [cartão da vaga](artifacts/layout-audit-3520/actual-slot.png) e [resumo](artifacts/layout-audit-3520/actual-summary.png). O próprio `RunSummaryBox.CutReport()` detecta o corte.

**Correção:** dimensionar pelo conteúdo real. No cartão, recolher ou resumir o atalho quando faltar espaço, preservando nome e ações, com o texto completo acessível. No resumo, permitir outra linha ou escolher a apresentação compacta alternativa; não desenhar a tecla de parada fora do cartão.

**Teste que pega:** matriz de atalhos curtos e longos, trilho fixado, painel aberto/recolhido e DPI. Verificar retângulos e pixels das partes desenhadas, não somente os Bounds do controle externo.

### R5 Prévia da pílula corta o começo em janela estreita

**Locais:** `src/SettingsPages.cs:1307`, `:1383`; `src/StripLayout.cs:146–155`.

**Cenário:** Janela em área 760×560, trilho fixado, duas vagas e nome longo válido para um fluxo. A prévia mede 520×117 e a cena mede 560×95. Ela é desenhada em **X=−54**; ponto de estado e início dos nomes desaparecem.

**Prova visual:** [prévia cortada](artifacts/review-overlay-3520/narrow-preview.png). A adaptação atual aumenta somente a altura. O teste `tests/Keys3520Tests.cs:642–643` também só afirma a altura.

**Correção:** reduzir proporcionalmente a representação dentro da prévia quando necessário, ou criar uma composição responsiva explícita. Não mudar a pílula real apenas para fazê-la caber no exemplo.

**Teste que pega:** nomes longos, duas vagas, viewport estreito e DPI 100/125/150%; validar início e fim da cena nos dois eixos.

### R6 Menu Organizar da Biblioteca não usa AppMenu

**Locais:** `src/OtherPages.cs:442–469`; componente existente em `src/Ui/AppMenu.cs:22`, `:40`, `:68`.

**Cenário:** Biblioteca → macro usado por um fluxo → Organizar. Esse caminho cria seu próprio `ContextMenuStrip` com `ToolStripProfessionalRenderer/MenuColors`, enquanto os menus de Fluxos e dos cartões passam por `AppMenu.Create/Add/Show`.

**Impacto:** fonte, espaçamento, destaque arredondado, ícones e tratamento de borda do Windows 11 não recebem a padronização comum. É exatamente um caso de caminho antigo fora do componente já lapidado, não um problema de execução do fluxo.

**Correção:** migrar a construção para `AppMenu`, mantendo callbacks, nomes dos itens, estado marcado e descarte. Testar macro organizado/compartilhado, aparência e efeito das escolhas, sem duplicar o renderer.

## Validação que ainda precisa ser ajustada

### T1 Teste de restauração compara ordem de propriedades JSON como conteúdo

**Local:** `tests/FlowLibraryGroupsTests.cs:216`; reserialização em `src/Library.cs:329–332` e `src/Macro.cs:698–708`.

Na falha da suíte completa, esperado e obtido tinham 1.157 bytes. A decodificação e comparação estrutural dos próprios valores registrados encontrou **zero diferenças em 96 registros de estrutura, tipos, campos, valores e ordem das listas**. Só mudou a ordem de `Kind` e `X` nos passos 2–5.

`Restore` carrega e salva o macro, e o serializador pode mudar a ordem das propriedades. A assert byte a byte não é uma prova estável de preservação semântica nesse ponto. A repetição focalizada passou, mas a classificação se apoia na comparação do JSON da falha, não apenas na repetição.

**Correção proposta:** comparar JSON canônico somente na assert pós-Restore. Manter igualdade byte a byte em `:210` (ida à Lixeira, que move o arquivo) e `:217` (o fluxo não deve ser reescrito). Se a intenção do produto for preservar também a representação exata dos bytes ao restaurar sem renomear, isso precisa ser explicitado e implementado; não basta supor que reserialização garante bytes iguais.

As outras pendências de evidência estão nas tabelas abaixo: canonicalização nos chamadores, atalho de sessão de fluxo no canal 2 e espaçamento no cartão de vaga. **Não são automaticamente novos bugs do aplicativo.**

## Reutilização e desempenho

### O que está corretamente compartilhado

As seis aberturas do seletor atual foram conferidas: `MainForm.Shell.cs:2260`, `FlowsPage.cs:1781`, `:1813`, `:1948`, `:2085` e `Ui/MacroField.cs:114`. Isso inclui Trocar, Seus fluxos, principal, reação, próxima caixa e o wrapper de Avançado/Captura/Gravação/Depois. Não encontrei ComboBox ou lista simplificada substituindo o MacroPicker nesses caminhos.

O Controle amplo reorganiza a mesma árvore de controles; não há outro player. StepList é compartilhada com o editor, mas permanece somente leitura no Controle. KeysOverlayChoice é compartilhado entre Controle e Fluxos. StripLayout, FlowStripLine e PulseDot passaram a centralizar medidas/desenho. JsonCanon mantém ordem das listas e distingue valores diferentes.

OpenFileDialog, SaveFileDialog, FolderBrowserDialog e ColorDialog têm finalidade própria. Os MessageBox restantes estão no bootstrap/gestão de cópias e na contingência de encerramento (`MainForm.cs:885`). Não tratei o uso desses serviços do Windows como defeito por si só; trocar seletores de arquivos nativos apenas por estética acrescentaria manutenção e risco.

### Medidas e recomendações de desempenho

Na rodada final da sonda de desenho, após aquecimento, as medianas foram:

| Cena sintética | Tempo mediano de desenho |
| --- | --- |
| Mapa com 12 reações, visão geral / completa | 5,45 / 9,06 ms |
| Mapa com 200 reações, visão geral / completa | 15,99 / 25,16 ms |
| Tabela com 10.000 passos | 3,53 ms |

Foram 20 amostras por configuração; o p95 do mapa completo com 200 reações foi 41,11 ms. O primeiro desenho chegou a 98,42 ms nessa rodada. São medidas locais de controles com dados sintéticos, sem fotografias de jogo, não benchmark de uma partida nem promessa de FPS. As repetições variaram com a carga da máquina.

Não encontrei novo I/O pesado no timer por segundo do Controle: `RefreshWide` é chamado pelas atualizações, não pelo `ClockTick`. Os resultados não justificam reescrever o mapa ou a tabela nesta rodada. A otimização com defeito demonstrado é parar a animação indevida de R1. Antes de otimizações maiores, medir uma gravação/fluxo real grande com suas imagens.

Duas melhorias opcionais, sem classificar como bloqueadores:

- Ao trocar para outro macro, reiniciar a rolagem da tabela; hoje `ControlWorkspace.cs:450–451` chama `StepList.Reload`, que mantém a rolagem anterior quando ela ainda cabe. A sonda saiu de um macro rolado e abriu outro começando na linha 27. Preservar a posição faz sentido ao atualizar o mesmo macro, não necessariamente ao trocar sua identidade.
- StripScene ainda reproduz parte do cálculo de `FillCompactLine`/`RowNeed`. Os testes comparativos ajudam, mas compartilhar o cálculo geométrico no futuro reduziria deriva. Evitar uma refatoração grande antes de corrigir os casos concretos.

## Fechamento das entregas anteriores

As buscas foram reexecutadas e os testes e registros de mutação examinados. **Não reexecutei as mutações antigas**. Na 3.5.18 há 20 mutações mortas de 21, com M19 sobrevivente declarado; na rodada válida da 3.5.19, 42 de 42; na 3.5.20, 28 de 28, totalizando 34 grupos derrubados nos 28 `run.json` conferidos. Tentativas de preparação/compilação que não rodaram testes não foram contadas como mutação bem-sucedida.

Registros locais: `C:\tmp\mt3518\mutations-result.txt`, `C:\tmp\mt3519\mutations-result.txt` e `C:\tmp\mt3520\mutations-result.txt`, com seus scripts e buscas. Os caminhos de `artifacts/` e `C:\tmp` são locais, não conteúdo garantido do Git. Para uma revisão em outra máquina, esses registros precisarão acompanhar o handoff separadamente, sem incluir dados pessoais.

“Parcial documental” significa problema no fechamento da classe/busca, não um novo defeito funcional demonstrado. “Corrigido” nas tabelas abaixo se limita à fronteira descrita e à evidência examinada, não declara o componente inteiro livre de defeitos.

### Veredito da tabela de fechamento

| # | Status do autor | Status do revisor | Por que difere ou evidência de manutenção do status |
| --- | --- | --- | --- |
| 3.5.18 P1 | corrigido | corrigido na geometria declarada | `tests/Controls3518Tests.cs:157` verifica altura/canto livre; M3 derruba 1. Não é uma assert dos pixels do ícone. |
| 3.5.18 P2 | corrigido | corrigido | Mesmo teste verifica Rodar e botões; M2 derruba 1. |
| 3.5.18 P3 | corrigido | corrigido | Linha de estado/chips e matriz em `tests/Controls3518Tests.cs:407`; M4 derruba 1. |
| 3.5.18 P4 | corrigido | corrigido nas metades e ações | `tests/Controls3518Tests.cs:114`, M1/M15/M17. Não estender a conclusão ao conteúdo inteiro do cartão: R4 demonstra corte em `src/Ui/SlotRow.cs:117–164`. |
| 3.5.18 E1 | corrigido | parcial documental | Comportamento coberto por `tests/Controls3518Tests.cs:221`, `:498`, M5–M8. A classe em `ENTREGA-3.5.18.md:71` enumera sintomas, não a condição estrutural; reformular e completar a busca de classe. |
| 3.5.18 E2 | corrigido | parcial | Retorno do painel funciona (`tests/Controls3518Tests.cs:285`, M9); resumo corta atalhos válidos em `src/Ui/Shell.cs:966–974` — R4. |
| 3.5.18 E3 | corrigido | parcial | Busca “Só roda no” não se restringe a KvWindowOf: também `src/MainForm.cs:397` e `src/OtherPages.cs:304`, omitidos da entrega. São textos contextuais, sem divergência funcional demonstrada; a classe também deve nomear a duplicação da regra de apresentação, não só o sintoma. M10 cobre os dois cartões. |
| 3.5.18 E4 | corrigido | corrigido no escopo | Handlers compartilhados em `src/MainForm.ControlWorkspace.cs:89–92`; teste `Controls3518Tests.cs:372`, M16. Igualdade do Enabled não é ensaio de gravação real. |
| 3.5.18 E5 | corrigido | corrigido na matriz | `tests/Controls3518Tests.cs:407–474`, M12. A matriz de fallback não cobre atalhos longos. |
| 3.5.18 E6 | corrigido | corrigido | `src/MainForm.Shell.cs:844`, `src/MainForm.ControlWorkspace.cs:211`; teste `Controls3518Tests.cs:478`, M11. |
| 3.5.18 E7 | corrigido | corrigido | `src/MainForm.Shell.cs:2331`; teste `Controls3518Tests.cs:562`, M13. |
| 3.5.18 E8 | corrigido | corrigido | `src/MainForm.ControlWorkspace.cs:336`; teste `Controls3518Tests.cs:642`, M21. |
| 3.5.18 F1 | corrigido | não verificado para todo o escopo | `tests/Controls3518Tests.cs:592` cobre Draw/SubLine; M14 só reverte `Ui/Shell.cs:412`. Não prova as duas chamadas em `Ui/SlotRow.cs:121`, `:169`. Código plausível, falta prova do cartão. |
| 3.5.18 F2 | parcial | não verificado nos chamadores; função verificada | `Controls3518Tests.cs:605` e M18 provam canonicalização. M19 restaura comparação textual de Fluxos e derruba 0/2. Oito linhas de uso de JsonCanon conferidas, correspondentes às comparações do app e histórico; falta forçar a mudança de ordem na fronteira do chamador. |
| 3.5.18 F3 | parcial | não verificado | `Controls3518Tests.cs:539` só cobre vaga 1; falta sessão de fluxo no canal 2. Coluna Mutação ausente em `ENTREGA-3.5.18.md:81`. |
| 3.5.18 F4 | corrigido | parcial documental | Handler comum em `ControlWorkspace.cs:88` e `MainForm.Shell.cs:314`, `:362`; teste `Controls3518Tests.cs:642`, M20. A classe em `ENTREGA-3.5.18.md:82` repete o sintoma; documentar divergência entre entradas da mesma ação e a busca de handlers equivalentes. |
| 3.5.19 P1 | corrigido | corrigido | Ordem por uso confrontada com arquivo mais novo em `tests/Trocar3519Tests.cs:265`; `MainForm.cs:4507`, `MainForm.Shell.cs:2259`; M6/M41. |
| 3.5.19 P2 | corrigido | parcial | Esquerdo/seta/Enter cobertos em `Trocar3519Tests.cs:202`, M3–M5. Direito/meio também executam escolha em `MacroPicker.cs:694` — R2, legado não fechado pela classe ampla de escolha involuntária. |
| 3.5.19 P3 | corrigido | corrigido | `MacroPicker.cs:439`, `:459`; testes `Trocar3519Tests.cs:265`, `:402`; M7/M8. |
| 3.5.19 P4 | não corrigido, por decisão | mantido | Macros de fluxo na Lixeira ficam disponíveis; teste `Trocar3519Tests.cs:518`. Não é permissão para apagar rascunhos. |
| 3.5.19 P5 | corrigido | corrigido no agrupamento/contexto | Seis aberturas conferidas; testes `Trocar3519Tests.cs:691`, `:760`, M22–M29/M39. Geometria tem a pendência E5. |
| 3.5.19 E1 | corrigido | corrigido | `FlowLibrary.cs:87`, `Flow.cs:382`, `MacroPicker.cs:401`; teste `Trocar3519Tests.cs:154`, M1/M2/M36. |
| 3.5.19 E2 | corrigido | corrigido | `FlowLibrary.cs:114`, `MainForm.Shell.cs:2255`; teste `Trocar3519Tests.cs:518`, M30/M31. |
| 3.5.19 E3 | corrigido | corrigido | Filtros de grupos elegíveis; testes `Trocar3519Tests.cs:457`, `:691`, M32/M42. |
| 3.5.19 E4 | corrigido | corrigido | `MacroPicker.cs:183`, `:250`; teste `Trocar3519Tests.cs:457` exige expandir sem selecionar fluxo indisponível; M33/M34. |
| 3.5.19 E5 | corrigido | parcial | `MacroField.cs:114–124` e `CaptureTool.cs:831` permitem overflow em 200% — R3. `Trocar3519Tests.cs:566` e M19–M21/M37/M38 não exercitam essa fronteira. |
| 3.5.19 E6 | corrigido | corrigido | `MainForm.Shell.cs:329`, teste `Trocar3519Tests.cs:641`, M35. |
| 3.5.19 E7 | corrigido | corrigido | Caminhos, limite, antigos, rename e Lixeira em `Config.cs:546`, `:560`, `:584`, `:612`; teste `Trocar3519Tests.cs:339`, M12–M17. |
| 3.5.19 E8 | corrigido | corrigido | Sessão emprestada/espera/persistência sem mudança em `MainForm.cs:4452`, `:4507`; teste `Trocar3519Tests.cs:402`, M10/M11/M40. |
| 3.5.19 E9 | corrigido | corrigido | Conflito renomeado e ausente em `Importer.cs:601`, `:629`; teste `Trocar3519Tests.cs:876`, M18. |
| 3.5.19 E10 | corrigido | corrigido | `MacroPicker.cs:440`; teste `Trocar3519Tests.cs:457` compara marcado e apenas organizado; M9. |
| 3.5.19 F1 | corrigido | corrigido como ajuste de testes | `ReactionPickerLifecycleTests.cs:97`, `:102`, `:128` e `FlowUiTests.cs:784`; M22–M24 provam o agrupamento de produção, não uma mutação específica do teste. |
| 3.5.20 P1 | corrigido | parcial | Elegibilidade inicial por vaga funciona; soltura descartada e estado sem produtor em `MainForm.Keys.cs:510`, `:521`, `KeysOverlay.cs:154`, `:165` — R1. |
| 3.5.20 P2 | corrigido | parcial | Controle compartilhado, persistência e link corretos; mudança durante aperto não retira a contribuição da vaga (`MainForm.Keys.cs:272`, `:530`) — mesmo R1. |
| 3.5.20 P3 | corrigido | corrigido no desenho | Tempos, decaimento, mouse e término de Trail cobertos por negativos/mutações. A entrada que nunca é solta é defeito de integração P1. |
| 3.5.20 P4 | corrigido | parcial | Medidas/peças compartilhadas comprovadas; `SettingsPages.cs:1383` permite X negativo e `Keys3520Tests.cs:642–643` só verifica altura — R5. |
| 3.5.20 F1 | corrigido | corrigido como adaptação de testes | Quatro testes antigos lidos, compatíveis com a regra nova. Mutações de P1–P3, inclusive M7/M14, atingem comportamentos correspondentes; não é prova adicional independente do runtime. |

Correção editorial adicional da 3.5.19: a busca por `PersistSlots()` tem 29 ocorrências, **28 chamadas e uma declaração**, não 29 chamadas. Isso não muda o resultado dos testes, mas deve ser descrito corretamente no fechamento.

## Ordem sugerida para a próxima rodada

1. Corrigir R1 e R2 com os testes negativos antes de alterar apresentação.
2. Corrigir R3/R4 com testes de espaço disponível, DPI e textos/atalhos longos; depois R5 e a migração pequena de R6.
3. Corrigir T1 sem enfraquecer os testes que realmente exigem bytes intactos; investigar a intermitência dos dois guards.
4. Completar as provas pendentes e atualizar as tabelas de fechamento com buscas, fronteiras e mutações reais.
5. Repetir a suíte e separar uma rodada de tela ativa e Windows 11 real antes de afirmar validação completa da distribuição.

A recomendação é uma rodada curta e focada de correções, não outra reformulação geral de layout. A maior parte da base atual pode e deve ser preservada.
