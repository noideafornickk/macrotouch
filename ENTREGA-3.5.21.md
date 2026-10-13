# MacroTouch 3.5.21 Correções da revisão de interface

Rodada de 13/10/2026, autorizada pelo usuário para corrigir a revisão completa da 3.5.20. As correções foram inicialmente entregues sem commit, push ou publicação, preservando as alterações anteriores do working tree. Em 13/10/2026, o usuário confirmou que seu teste visual estava funcional e autorizou o commit local das alterações acumuladas da 3.5.17 à 3.5.21. Os limites de validação registrados abaixo permanecem.

## O que mudou

- **Teclado na tela:** cada vaga conserva suas próprias teclas e botões. A luz só apaga quando ninguém mais segura aquela entrada. Parar, desligar a opção ou trocar a execução limpa apenas a contribuição correspondente; o temporizador deixa de animar depois que termina o efeito visual.
- **Mouse:** nove componentes agora exigem clique esquerdo para suas ações primárias. Direito/meio não escolhem macros, mudam opções, armam atalhos, arrastam a barra ou avançam a prévia. Teclado, menus de contexto e seleção contextual intencional foram preservados.
- **Seletor da captura:** usa `Room` e `FitHeight` do MacroPicker compartilhado e respeita a área útil. Continua possível chegar ao último item com roda/End/Enter e escolher Gravar um macro novo.
- **Controle amplo:** o badge opcional do atalho cede espaço ao nome da vaga. O resumo Como roda mede as teclas completas e usa o acesso compacto ao painel quando não cabe, em vez de esconder a tecla de parada.
- **Prévia da pílula:** apenas a representação é reduzida proporcionalmente quando falta espaço. A pílula real e sua configuração não mudam.
- **Biblioteca → Organizar:** usa `AppMenu`, incluindo fonte, margens, ícones, estados e tratamento de borda já existentes. Não há mais construção paralela de `ContextMenuStrip` nesse consumidor.

Não foram alterados Player, ADB, reconhecimento, formatos de macros/fluxos ou configurações persistidas. Os critérios de design-system e acessibilidade orientaram reaproveitamento, comportamento previsível de entrada, acesso por teclado e testes até 200%; esta rodada não é certificação WCAG nem teste com leitor de tela.

## Testes e limites

A integração direcionada passou **20/20 grupos**, incluindo os novos casos e gravação/restauração afetadas: [registro](artifacts/test-isolated-20261013-035030-c0c2a52b/run.json). As primeiras tentativas de compilação durante a integração dos subagentes e as duas fixtures de layout ainda incompletas não foram contadas como aprovações; o registro da rodada 18/20 permanece em `artifacts/test-isolated-20261013-034650-65ebd613`.

A suíte completa **no código final** terminou com **755 aprovados, 3 falhas de captura no desktop privado e 3 ignorados**, de 761 grupos: [registro final](artifacts/test-isolated-20261013-040419-d49d1aa5/run.json). Os **17 grupos novos** passaram. As três capturas foram aprovadas separadamente na tela ativa, como descrito abaixo; não se alterou o código entre essas provas. O resultado bruto isolado continua com saída 1, não foi reescrito como uma rodada inteiramente verde.

Combinando as fronteiras efetivamente executadas, há **758 grupos únicos aprovados**. Restam o teste de foreground da pílula, pendente a pedido do usuário, e duas fixtures opcionais da câmera pausada. Isso não significa 761/761 nem garante ausência de todo bug.

A primeira suíte integral, anterior ao último recálculo de altura R4, terminou com **754 aprovados, 3 falhas de captura no desktop privado e 3 ignorados**, de 760 grupos: [registro](artifacts/test-isolated-20261013-035152-bc9ea158/run.json). Nenhuma das falhas T1/T2 da revisão original reapareceu. Essa rodada não substitui a suíte final, que inclui também o teste novo de transição.

Na tela ativa autorizada, as três fronteiras de captura passaram, assim como um grupo vizinho incluído pelo filtro: [4 aprovações](artifacts/fix-validation-3521/active-final-results.log). O quinto grupo, de foreground global da pílula, falhou **na preparação**: `SetForegroundWindow` foi recusado e a janela de ensaio não recebeu foco. Não foi convertido em aprovação. O usuário escolheu **deixar esse teste pendente**, em vez de usar o modo com clique manual; não houve nova tentativa nem relaxamento das afirmações nativas.

`PackageRepositoryChecks.ps1` passou: quatro arquivos no ZIP, hashes, versão, logo e ícone; exclusão de dados pessoais/câmera; recusa de sobrescrita e de configuração malformada; fontes originais preservadas. [Registro](artifacts/fix-validation-3521/packaging-final.log).

Windows 11 físico, troca real entre monitores/DPI e uma partida longa não são comprovados pelos testes em Windows 10. As duas fixtures privadas da câmera permanecem opcionais; o estudo segue pausado.

As duas sugestões opcionais da revisão original — reiniciar a rolagem de passos ao trocar a identidade do macro e unificar ainda mais a geometria de StripScene — não foram incluídas como correções obrigatórias. Não houve nova mudança de navegação nem refatoração ampla do desenho nesta rodada.

## Tabela de fechamento

As buscas abaixo foram reexecutadas pelo agente principal. Os inventários completos dos componentes, exclusões deliberadas e logs de cada mutação estão nos registros locais vinculados. Mutações são reversões compiladas **em cópias isoladas**, nunca no aplicativo de uso nem no working tree compartilhado.

| # | Estado | Classe do defeito | Busca e ação | Teste de fronteira | Mutação |
| --- | --- | --- | --- | --- | --- |
| R1 | Corrigido | Estado agregado sem identificar o produtor permite que uma soltura consuma outro aperto ou que um produtor inelegível deixe estado preso. | `rg -n 'Art\.(KeyDown\|KeyUp\|Button\|Clear)\|_art\.(KeyDown\|KeyUp\|Button\|Clear)\|ClearProducer\|SyncKeysProducer' src -g '*.cs'`; playback indexado, gravação/live/prévia mantêm produtor −1, limpeza global só ao esconder/trocar modo. Inventário em `fix-overlay-3521/RESULTADOS.txt`. | `TestKeysProducers3521` e `TestKeysProducerLifecycle3521`: duas vagas, mesma tecla/botão, pausa, soltura repetida, opção desligada durante aperto, parada, RunId, troca de modo e fim da animação. | Overlay M1–M5/M8: 6 reversões, 9 falhas esperadas. |
| R2 | Corrigido | Ações primárias despachadas em MouseDown sem distinguir o botão iniciador. | `rg -n 'override void OnMouseDown\|\.MouseDown \+=' src -g '*.cs'`: 32 overrides e 7 inscrições; 9 corrigidos, 19 já filtravam esquerdo, 4 usos contextuais/visuais intencionais mantidos; 7 inscrições já usam delegado com filtro. Inventário em `fixes-ui-3521/EVIDENCE.txt`. | Seis grupos em `Input3521Tests.cs`: negativos direito/meio e positivos esquerdo/teclado, lifecycle do observador, seletor aberto sem escolha. | Input M01–M09: 9 reversões, 1 grupo falha por reversão. |
| R3 | Corrigido | Janela proprietária aceita altura de lista sem teto e o wrapper não usa a rolagem/limites do componente comum. | `rg -n 'NeedsHeight\|FitHeight\(\|MacroField.Show' src`: 10 acertos inventariados em `EVIDENCIA-LAYOUT-3521.txt`; wrapper limita room/altura e CaptureBar impõe teto próprio; outros donos já limitavam. | `TestCaptureList3521`: 100/125/150/200%, janela curta, último item por roda e teclado, fechar devolve altura e Gravar novo permanece. | Layout M1/M2 retiram FitHeight/teto do dono: 1 grupo falha por reversão. |
| R4 | Corrigido | Medidas fixas ignoram o custo dos atalhos e a altura requerida quando o conteúdo muda de apresentação. | Busca de `KeyBoxWidth`, `PreferredSummaryWidth`, `SummaryWidth`, `SummaryLineShown`, `hadSummaryLine` e `SlotPlayKey` reexecutada; inventário em `EVIDENCIA-LAYOUT-3521.txt`. Badge condicional, resumo medido e fallback existente; recálculo de altura somente na transição. | `TestLongKeys3521`: nomes, remoção, atalho longo e DPI; `TestSummaryTransition3521`: SelectSlot real, curto→longo→curto, três linhas mínimas, altura e rolagem em 1210×520. | Layout M3/M4/M7 retiram badge condicional/largura medida/recálculo: 1 grupo falha por reversão. M7 reproduz altura 438 < 498. |
| R5 | Corrigido | Cena em tamanho natural é posicionada sem encaixe no viewport, produzindo coordenada negativa. | `rg -n 'PillBounds\|RenderPill\(' src -g '*.cs'`: cálculo e consumidor em WindowPreview; RenderPill mantém cena real. | `TestPillPreviewFit3521`: janela 760×560, duas vagas e nome longo; bounds, proporção e pixel do ponto inicial, não apenas helper. | Overlay M6/M7: 2 reversões, 1 grupo falha por reversão; M7 mantém o helper e quebra o consumidor. |
| R6 | Corrigido | Consumidor recria manualmente um menu e contorna o componente canônico. | `rg -n 'new ContextMenuStrip\|new ToolStripProfessionalRenderer\|AppMenu\.(Create\|Show\|Add)' src -g '*.cs'`: só AppMenu instancia ContextMenuStrip; Organizar migrado. Demais consumidores: Fluxos, NodeCard, ReactionCard e Dropdown. | `TestOrganizationMenu3521`: renderer, fonte, padding, ícone, nome acessível, check, ação, cancelamento sem gravação, reabrir/sair/descarte. | Input M10 restaura a implementação anterior: 1 grupo falha. |
| T1 | Corrigido no teste | Comparar bytes após reserialização confunde representação JSON com alteração de dados. | `FlowLibraryGroupsTests.cs`: comparação pós-Restore usa JSON canônico; ida à Lixeira e arquivo do fluxo continuam byte a byte. | `TestCatalogVacatedTrash` agora força ordem diferente antes de restaurar; `TestRestoreJsonBoundary3521` rejeita campo/valor/ordem de passos diferentes. | Validation V3 restaura assert binária: 1 falha. |
| T2 | Corrigido nas fixtures | A fixture só escondia a janela depois que a transição real já restaurara a opacidade e abrira uma pergunta modal. | `rg -n 'ConcealedMainForm3521\|TestNameAfterTake352\|TestRetake354' tests -g '*.cs'`: somente as duas fixtures afetadas usam cloak. O guard global permanece inalterado. | Transição real Enter/ExitCompact com Opacity=1 e 450 ms de espera; testes originais de nome e Regravar mantêm suas assertions. Não se afirma ensaio de recriação de handle. | Validation V4 retira cloak: 1 falha. |

## Provas das pendências anteriores

- **3.5.18 F1:** SlotRow agora compartilha o mesmo prefixo preservado entre medição e pintura. A matriz `TestSlotPrefix3521` verifica o espaço depois do ponto, sem depender só de SubLine.
- **3.5.18 F2:** `TestReactionJsonOrder3521` prova dois consumidores reais: `FlowsPage.Same` e `ReactionEditor.Signature`. A reação sintética implementa IDictionary com o mesmo contrato JSON completo, em outra ordem. O teste exige texto diferente e valores iguais antes de invocar os métodos, e também rejeita mudança real de limiar e ordem de cliques. V1/V2 restauram comparação/assinatura textual e derrubam um grupo cada. Não é reprodução do cache aleatório de reflexão, nem nova prova dos outros cinco pontos de comparação.
- Os demais usos de JsonCanon continuam em `FlowEditHistory.cs:171`, `FlowLibrary.cs:806`, `Importer.cs:442,543` e `Macro.cs:1076,1081`. A busca os incluiu; a função canônica e comparações normais permanecem cobertas pelos testes anteriores, mas não receberam injeção nova de ordem de propriedades nesta rodada.
- **3.5.18 F3:** `TestFlowKeyChannel3521` prepara fluxo no canal 2 e exige F6; ao devolver a vaga ao macro simples, exige F8. Confere cartão, detalhes e resumo. Não inicia macro real.
- As classes documentais antigas ficam esclarecidas aqui, preservando as entregas históricas: **E1** é reutilização de um componente de edição em uma superfície de consulta sem contrato explícito de interação/apresentação (seleção, foco, roda e colunas); **E3** é duplicação da regra que apresenta o mesmo vínculo em dois cartões; **F4** é roteamento separado de entradas equivalentes de uma ação. O [inventário completo](artifacts/fix-validation-3521/closure-historical.txt) lista todos os consumidores relevantes, ações e exclusões, testes e registros de mutação existentes. O principal reexecutou as buscas. A busca de `Só roda no` inclui os textos contextuais de MainForm/OtherPages, além de KvWindowOf; não são novos bugs. `PersistSlots()` tem 29 ocorrências: 28 chamadas e uma declaração.

### Veredito da tabela de fechamento

| # | Status do autor | Status da revisão cruzada | Observação |
| --- | --- | --- | --- |
| R1 / R5 | Corrigido | Sem regressão concreta identificada | Métodos antigos de gravação/live mantidos; bitmaps temporários descartados; cache inclui tamanho e escala. |
| R2 / R6 | Corrigido | Conferido pelo principal | Busca completa e 10 mutações reais examinadas; usos contextuais não removidos indiscriminadamente. |
| R3 / R4 | Corrigido | Aprovado no escopo declarado | A revisão cruzada identificou a fronteira adicional de altura ao mudar o resumo. Corrigida em `MainForm.ControlWorkspace.cs:487–502`; nova revisão leu teste e mutação M7. DPI simulado e transição 1210×520, não teste físico de todos os monitores. |
| T1 / T2 | Corrigido | Aprovado na revisão cruzada | Nenhum guard desativado; mudança de conteúdo ainda falha; quatro mutações com asserts esperadas, não erros de compilação. |
| F2 anterior | Função verificada, chamadores não verificados | Dois chamadores agora verificados | Os outros consumidores não são promovidos a uma nova cobertura que não receberam. |
| E1 anterior | Corrigido | Documentação completada; verificado nas fronteiras ensaiadas | Duas instâncias de StepList, em `EditorForm.cs:202` e `MainForm.ControlWorkspace.cs:72`; M5–M8 antigas comprovam clique/foco/roda/colunas. Sem prova nova de teclado readonly/pixels. |
| E3 anterior | Corrigido | Omissões documentais sanadas; dois cartões vinculados verificados | `MainForm.cs:397` e `OtherPages.cs:304` agora inventariados como textos contextuais; M10 antiga cobre os dois KvBlock vinculados, não todos os textos nem o caso sem vínculo. |
| F4 anterior | Corrigido | Inventário completado; link de fluxo ocioso verificado | `ControlWorkspace.cs:89` e `MainForm.Shell.cs:314` usam o mesmo handler; M20 antiga prova o link para o mapa. Os demais ramos não recebem nova prova dinâmica. |

## Registros para outra revisão

- [Revisão original da 3.5.20](REVISAO-COMPLETA-3.5.20-CODEX.md), mantida como histórico.
- [Overlay e prévia](artifacts/fix-overlay-3521/RESULTADOS.txt): 16/16 grupos no harness, 8/8 mutações detectadas, 11 falhas esperadas.
- [Entrada e menus](artifacts/fixes-ui-3521/EVIDENCE.txt): 6/6 grupos, 10/10 mutações detectadas, uma falha por mutação.
- [Layout](artifacts/layout-fixes-3521/EVIDENCIA-LAYOUT-3521.txt): 5/5 no código final e no snapshot das mutações, 7/7 reversões detectadas, uma falha por reversão. A rodada anterior de 31/31 cobriu 3.5.18/3.5.19/354 antes do ajuste adicional de transição.
- [Validação de JSON e fixtures](artifacts/fix-validation-3521/mutations.json): 4/4 mutações detectadas, uma falha cada. A primeira tentativa F2 com propriedade CLR escondida sobreviveu, foi descartada e substituída pela fronteira determinística acima; não foi contada como prova.
- [QA da prévia](artifacts/fix-overlay-3521/final/previa-estreita.png), [cartão](artifacts/layout-fixes-3521/pictures/slot-long-96.png) e [resumo](artifacts/layout-fixes-3521/pictures/summary-long-96.png).

Os registros em `artifacts/` são locais e ignorados pelo Git. Não acompanham automaticamente um clone. Não incluem necessidade de enviar macros ou capturas pessoais ao repositório para reproduzir os novos testes.

No conjunto final, **29/29 mutações detectadas**, com 32 grupos derrubados: 8 do overlay, 10 de entrada/menu, 7 de layout e 4 da validação. Esses números contam reversões compiladas e assertions específicas, não tentativas que falharam antes de executar testes.

## Entrega local e integridade

- O atalho **MacroTouch** da Área de Trabalho agora aponta para `Desktop\MacroTouch - versões\MacroTouch 3.5.21\MacroTouch.exe`. O aplicativo não foi iniciado automaticamente.
- Foram copiados **467 arquivos pessoais** da 3.5.20 (macros, fluxos, gravações e ajustes), comparando SHA-256 de cada destino. Os **471 arquivos da instalação anterior** foram conferidos novamente e permaneceram intactos. Nenhuma gravação ou macro pessoal foi executado pelos ensaios.
- O ZIP está em `Desktop\MacroTouch - versões\zips\MacroTouch-3.5.21.zip`, contendo somente os quatro arquivos de distribuição, sem dados pessoais.
- O guia `Qual é qual.txt` foi atualizado. Uma cópia anterior dele e do atalho foi preservada em `artifacts/fix-validation-3521/deployment/`.
- Os **214 arquivos de entrada** congelados para a validação final foram comparados por hash antes/depois; sem diferenças. O executável foi compilado dessas fontes pelo build normal, e o manifesto de hashes da distribuição foi conferido após extrair. Não se afirma identidade binária com outra compilação independente.
- Registro da cópia e hashes individuais: `artifacts/fix-validation-3521/deployment/delivery.clixml`. Ao encerrar a validação, `git diff --check` estava sem erros, HEAD era `b4267d3` e o índice estava sem alterações. Depois do teste visual, o usuário autorizou consolidar fontes, testes e documentação em um commit local; os artefatos e dados pessoais continuam ignorados pelo Git.

SHA-256 do ZIP: `9239F8B2B3B0B669F276903DBE6D3BBE9D5C20AD0E8FDD6383DE264DCB5D7E6B`.

SHA-256 do EXE: `BFF5C7380B7E363E00AB9E8067379F9469011ABEE74B668AAB41E96BEC10653C`.

**Veredito:** os seis defeitos R1–R6 estão corrigidos nas fronteiras demonstradas, sem nova regressão confirmada pela revisão cruzada e pelos testes executados. O usuário aprovou seu teste visual e autorizou o commit. Foreground nativo da pílula, Windows 11 físico, uma partida longa e os limites históricos de cobertura acima continuam explicitamente fora dessa aprovação.
