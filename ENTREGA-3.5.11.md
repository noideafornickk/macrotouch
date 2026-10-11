# MacroTouch 3.5.11 — Fluxos independentes e painel contextual

Registro local para o usuário e para uma futura revisão pelo Claude. Esta é uma alteração do aplicativo Windows, não uma publicação nem apenas uma prévia HTML. O estudo da câmera permanece pausado.

Status: implementação, regressão e entrega concluídas em 05/10/2026. A navegação manual final no executável entregue não foi realizada: a ferramenta de acesso às janelas não conseguiu conectar. Esse limite é distinto dos testes e fotos dos controles de produção, que passaram.

## O que mudou

- O mapa mantém grid, imagens, setas e ramificações, com linhas e faixas mais compactas e sem espaço extra depois da última caixa.
- Um único painel recolhível fica ao lado do mapa quando há largura; abaixo dele nas janelas estreitas. Nunca cobre as ramificações nem obriga a abrir uma terceira janela gigante.
- **Como rodar** contém configurações do fluxo inteiro: destino, atalho, repetição, limite de tempo, limite de recuperações e gravações de rodada.
- **Detalhes** acompanha o item selecionado no mapa: macro inicial, macro de uma ramificação ou reação. O título e o resumo explicam esse contexto.
- **Avançado** usa o mesmo editor de reação da janela existente, agora dentro do painel, com rolagem própria e Aplicar/Cancelar fixos. Não há dois conjuntos de regras de edição.
- Recolher, alternar as abas ou ampliar o mapa preserva o rascunho e a vista. Trocar de item/página ou fechar o app pede Aplicar, Descartar rascunho ou Continuar editando. Aplicar confirma também um campo numérico ainda em digitação. Alteração externa do mesmo item é recusada, sem sobrescrever o arquivo ou perder o rascunho.
- Exportar e Lixeira são ícones explícitos com nomes acessíveis. Configurar abre/recolhe Como rodar. O antigo caminho “pôr na vaga” não aparece na interface de Fluxos.
- Um fluxo preparado e iniciado pela página Fluxos não substitui a escolha de macro/autoclique do Controle. Usa um dos Players existentes, não um terceiro motor. O emulador continua independente; duas execuções de PC não disputam simultaneamente o mouse.
- O atalho principal é contextual: com Fluxos preparado, inicia esse fluxo; voltando ao Controle, inicia a escolha do Controle. Durante a execução do fluxo, continua servindo para pará-lo, mesmo em outra página. Atalhos longos cedem espaço no botão quando necessário, mas continuam completos em Como rodar e no tooltip.
- A Biblioteca separa Todos, Macros, Autocliques e Fluxos. Um fluxo mostra seus componentes e abre o ponto correspondente no editor, sem executar nem trocar o Controle.
- Macros novos criados dentro de um fluxo podem ser classificados como componentes desse fluxo, sem mover arquivos. A classificação é reversível. Não se tenta adivinhar a origem de macros antigos: continuam visíveis na categoria Macros.

## Preservação e fronteiras corrigidas

- O Controle original é conservado por referência durante a sessão temporária de fluxo; salvar configurações nesse período não persiste o macro principal do fluxo na vaga antiga.
- Cancelamento durante uma consulta ao ADB rejeita respostas tardias. Falha antes de iniciar a thread de execução desfaz relógios, janelas, gravação incompleta e propriedade da sessão. Se a parada da thread não puder ser confirmada, os controles de parada permanecem disponíveis; não se devolve uma vaga sob input possivelmente ativo.
- Uma resposta ADB consumida sem iniciar o fluxo também devolve a sessão temporária. Os negativos cobrem gravação concorrente na fronteira, macro substituído e resposta antiga sobre um pedido novo, preservando o outro canal e as escolhas persistidas do Controle.
- As gerações de captura do Vigia são monotônicas na entrada e saída da sessão. Uma foto de uma rodada antiga não altera a saúde nem para a nova. A confirmação assíncrona verifica identidade, geração e execução antes de mudar qualquer indicador.
- Listas de macros que flutuam na janela principal continuam pertencendo ao editor. Recolher/trocar aba fecha a lista sem descartar os campos; Aplicar/Cancelar/trocar item descarta também essas listas e seus filtros de cliques.
- A apresentação deriva de intenção explícita, não de `Visible` efetivo de um ancestral ainda oculto. Abrir/retornar à página não perde controles nem a vista observada.
- Selecionar **Por tempo** mostra imediatamente o campo de minutos em Como rodar, sem depender do antigo modo de expansão da barra. Uma lista aberta numa página baixa reduz o número de linhas, preserva suas ações e mantém o cursor do teclado visível ao redimensionar; seus limites são conferidos contra o viewport, não contra o conteúdo rolável maior.
- Criar uma ramificação revela o novo destino e a ligação, sem trocar seleção/zoom. Simples edições e recolher/ampliar continuam preservando a vista. Repreencher um cartão sincroniza sua altura rolável em todos os caminhos, inclusive alternar Uma vez/Repete e as chaves de Também olha.
- O fundo responsivo usa a largura planejada da página durante o deslize do trilho: não estica com a largura transitória da janela. O teste antigo de pixels reprovou o cálculo transitório; a base 3.5.10 passou o mesmo grupo e a correção o faz passar mantendo o limite de largura nas escalas altas.
- Renomear para um nome desocupado limpa classificação antiga daquele destino antes de salvar. Se a escrita de um catálogo válido falhar, o destino não é criado nem as referências são trocadas. A Lixeira antiga continua preservada.
- Reutilizar um nome já apagado da Lixeira também não transfere a origem antiga ao novo macro. Copiar classificação sem origem limpa a metadata do destino, e uma falha real dessa limpeza recusa a movimentação antes de mover o JSON.
- Catálogo inválido expõe os macros, avisa e não é sobrescrito automaticamente. A classificação explícita fica em `automations.catalog.json`; o fluxo preparado em `Settings.PreparedFlow`, limitado a um nome de arquivo da pasta de fluxos.
- A Lixeira de macros recusa junções/links redirecionando a pasta ou o arquivo antes de listar, restaurar ou apagar. A interface explica a recusa; placeholders normais do OneDrive continuam aceitos pelo critério existente. O teste usa apenas junções temporárias e exige que os JSONs externos permaneçam intactos, além de verificar o caminho normal.

Os formatos de macros e fluxos não mudaram. `Player.cs`, `Recorder.cs` e `Adb.cs` não foram alterados nesta rodada. As alterações de execução estão no ciclo de vida/orquestração de MainForm, reaproveitando os motores e suas proteções. `CameraBetaShown` permanece falso e o pacote estável não inclui `camera-vision`.

## Mapa de arquivos

- Painel/draft/navegação: `src/FlowsPage.cs`, `src/ReactionEditor.cs`, `src/ReactionForm.cs`, `src/Ui/MacroField.cs`, `src/Ui/MacroPicker.cs` e `src/Pages.cs`.
- Mapa/cartões: `src/FlowMap.cs`, `src/NodeCard.cs` e `src/ReactionCard.cs`.
- Sessão independente, atalhos e cancelamento: `src/MainForm.FlowSession.cs`, `src/MainForm.cs`, `src/MainForm.Flows.cs`, `src/MainForm.FlowRun.cs`, `src/MainForm.FlowStart.cs`, `src/MainForm.FlowMacros.cs`, `src/MainForm.Recording.cs`, `src/MainForm.Rehearsal.cs`, `src/MainForm.Shell.cs` e `src/Config.cs`.
- Biblioteca e origem explícita: `src/AutomationCatalog.cs`, `src/OtherPages.cs`, `src/Library.cs` e `src/FlowLibrary.cs`.
- Versão/instruções: `src/Program.cs`, `app.manifest` e `LEIA-ME.txt`.
- Testes novos: `tests/FlowsVisual3511Tests.cs`, `tests/FlowLibraryGroupsTests.cs`, `tests/MacroTrashConfinement3511Tests.cs`, `tests/ReactionPickerLifecycleTests.cs`, `tests/FlowInspector3511Tests.cs` e `tests/FlowSession3511Tests.cs`, registrados em `tests/RegressionTests.cs`.
- Testes anteriores de UI foram adaptados à interface aprovada, preservando negativas de persistência, confirmação, prioridade, foco e restauração da vista. A compatibilidade privada com arquivos de vagas antigos continua testada, mas não reaparece como botão.

A base anterior à rodada está em `tests/evidence/3.5.11-before/`. Não há repositório git neste projeto. O diff somente leitura está em `tests/evidence/3.5.11/production.diff` e a relação com hashes em `source-changes.json`: 24 arquivos C# (3 novos, 21 modificados; nenhum removido). As evidências desta entrega ficam em `tests/evidence/3.5.11/`.

## Verificação

Compilação Windows com `build.ps1 -Check`: sem erros ou avisos na última execução. Os testes usam arquivos descartáveis, input simulado e janelas de teste; alguns grupos anteriores conferem foco nativo e capturas reais da área de trabalho. Isso não é um fluxo real do usuário executado no Roblox.

Resultados finais: **556/556 grupos de regressão passaram**, com saída 0 em `suite-verified-final.txt`: os 520 anteriores e 36 novos. A compilação `build-check-final.txt` passou sem avisos. Os 167 arquivos de código, testes e entradas de compilação em `validated-inputs.json` foram reconferidos após a suíte e a entrega, sem mudanças. Não interpretar saídas de rodadas interrompidas como aprovação total.

Registros iniciais foram preservados: expectativas da interface anterior, uma legenda de cabeçalho, preservação de viewport, popup aberto ao recolher, minutos ocultos, lista fora da vista e os casos novos de nome desocupado/atalho longo. Também houve falhas isoladas nos grupos anteriores de rearmamento/foco; passaram quando repetidos sozinhos e na suíte completa definitiva, sem relaxar suas assertivas. A saída final está identificada separadamente.

A rodada diagnóstica `suite-final-complete.txt` percorreu os 553 grupos do snapshot daquela hora: 539 passaram e 14 falharam. Não é a aprovação final. Identificou, além de expectativas antigas adaptadas à UI/sessão independente, os problemas de fork fora da vista, altura rolável do cartão, fundo durante deslize e resposta ADB consumida. Os três grupos de mapa/cartão passaram depois sem afrouxar assertivas (`layout-boundaries-current.txt`); o deslize e os fundos passaram 5/5 (`rail-responsive-fixed.txt`); runtime/estudos antigos e nova fronteira ADB passaram 13/13 (`runtime-ui-final-check/resultado.txt`). A suíte definitiva é `suite-verified-final.txt`, com o código final congelado em `validated-inputs.json`.

Mutações executadas: onze variantes de sessão/atalhos/persistência/rollback/destino/geração de captura/resposta ADB consumida, duas de catálogo, duas de descarte de pickers, duas de renome para nome desocupado e uma de Lixeira com nome reutilizado. São **18 variantes**: quinze derrubaram um grupo esperado cada; as três de nome reutilizado, dois grupos cada (21 falhas de grupos nas cópias mutadas). Registros: `runtime-mutations/resultados.json`, `library-mutations/results.json`, `picker-mutations/results.json`, `catalog-vacated-mutations/results.json` e `catalog-trash-mutation/results.json`. Três variantes iniciais de runtime também tiveram aviso de limpeza da cópia de teste; os registros não o escondem e não deixaram processo ativo. Não foram revertidas correções na produção.

As imagens de layout são geradas com os controles de produção (`DrawToBitmap`), não com uma interface HTML paralela. A rodada `photos-final.txt` passou **4/4 grupos**, gerando 78 PNGs: 18 do painel, 21 do workspace, 3 da Biblioteca e 36 dos cartões. Cobrem 100%, 125% e 150% simulados, painel lateral/inferior, Como rodar, Avançado, detalhes recolhidos e mapa ampliado, com fontes escaladas após mostrar a janela de teste. A inspeção humana de capturas representativas não encontrou sobreposição nem cortes nas áreas visíveis; conteúdo abaixo da dobra exige rolagem. Não se afirma inspeção manual de todos os 78 arquivos nem que fotos comprovem foco, hover ou todas as ações. O tratamento visual segue os componentes/tokens do app: ações primárias destacadas, configuração global separada do item e informações secundárias com menor peso.

## Entrega e retorno

Entregue em `C:\Users\Administrador\Desktop\MacroTouch - versões\MacroTouch 3.5.11`. O atalho **MacroTouch 3.5 (nova)** abre essa versão. O script `tests/manual/deploy3511.ps1` compilou em saída isolada e copiou os **521 arquivos pessoais** da 3.5.10 para staging próprio, com comparação por SHA-256 antes de publicar a nova pasta por movimentação no mesmo volume que recusa destino já existente. Os **525 arquivos da 3.5.10** permaneceram intactos. Não houve instalador nem alteração do exe antigo da raiz do projeto. Somente o atalho novo foi atualizado, com cópia do anterior nas evidências; o da 2.9.16 ficou intacto. `Qual é qual.txt` foi atualizado após guardar sua cópia anterior.

O registro `deployment.json` identifica a saída, hashes, cópia do atalho, 96 entradas de compilação conferidas e contagens. `final-delivery-check.json` reconferiu os 525 arquivos antigos, os 521 pessoais copiados, os quatro arquivos de programa, os 167 inputs congelados, o zip e o destino do atalho: zero diferenças inesperadas. A versão entregue não chegou a ser aberta nesta checagem.

- Exe SHA-256: `8141E39609A1CE5B028A5413C31DC6B107D3A1BFC34BF027AF45AFAA8E94E921`.
- Zip: `C:\Users\Administrador\Desktop\MacroTouch - versões\zips\MacroTouch-3.5.11.zip`.
- Zip SHA-256: `0B1184C8957355C2342177FF36F114787AE22F9C8921DF6A6591DF54232E9BB2`.

O zip é limitado a quatro arquivos de programa: exe, config, LEIA-ME e lista de hashes. Não contém macros, fluxos, imagens, gravações ou catálogo pessoais.

As primitivas de entrega passaram 3/3 em fixtures isoladas (`deploy-primitives/results.json`): cópia de quatro arquivos, incluindo Hidden/System e pasta oculta, por SHA-256; recusa de destino já existente sem alterar qualquer árvore; publicação em destino livre mantendo fonte e destino externo intactos. Isso não substitui a conferência dos dados reais pelo próprio script de entrega.

Para voltar, feche a 3.5.11 e abra o exe da pasta `MacroTouch 3.5.10`. Cada versão guarda dados separados; alterações feitas na nova não reaparecem automaticamente na antiga. Não é necessário apagar pastas.

## Limites

Validação feita neste Windows 10. Escalas 125%/150% simuladas não equivalem a troca física entre monitores. Windows 11 físico, fluxo real completo no Roblox e execução ao vivo no BlueStacks não estão verificados nesta rodada. Os testes não garantem ausência de todo bug nem reconhecimento de todas as telas de um jogo. Não houve movimento de câmera nem execução dos macros pessoais.

A inspeção manual de abertura da versão entregue ficou **não verificada**. O Computer Use retornou `Computer Use native pipe is unavailable: failed to connect native pipe: O sistema não pode encontrar o arquivo especificado. (os error 2)` na chamada inicial, repetição após dois segundos e repetição após reinicializar a sessão JS. Não houve lançamento nem input de UI pela ferramenta; não se contornou a falha com outra automação. A conferência final de hashes, portanto, foi feita sem abrir o app. A suíte exercitou as janelas/controles de produção em fixtures, mas não substitui essa última navegação manual nem o ensaio real do fluxo do usuário.
