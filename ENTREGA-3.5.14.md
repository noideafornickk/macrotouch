# Entrega do MacroTouch 3.5.14

A 3.5.14 corrige a navegação entre configuração geral e edição de itens nos Fluxos, preenche o grupo FAZER, alinha os interruptores do editor e destaca os ícones de lixeira. O motor e os formatos de macros e fluxos permanecem iguais aos da 3.5.13. A entrega foi concluída em 7 de outubro de 2026.

## Onde abrir e como voltar

O atalho **MacroTouch 3.5 (nova)** da Área de Trabalho abre `Desktop\MacroTouch - versões\MacroTouch 3.5.14\MacroTouch.exe`. A cópia não foi aberta automaticamente; o usuário pode conferir seu tema e seu fluxo pelo atalho.

O pacote para compartilhar está em `Desktop\MacroTouch - versões\zips\MacroTouch-3.5.14.zip`. Ele contém somente os quatro arquivos do programa, sem macros, fluxos, configurações ou gravações pessoais.

Os 465 arquivos pessoais da 3.5.13 foram copiados e conferidos por SHA-256. Os 469 arquivos da pasta anterior permanecem intactos. Para voltar, abra o executável dentro de `MacroTouch 3.5.13`; cada versão continua guardando suas próprias alterações. O atalho antigo da 2.9.16 e o executável da raiz do projeto também foram preservados.

## Comportamento da interface

- **Configurar fluxo** abre as opções gerais, com nome acessível e dica explícitos. A largura do botão acompanha o texto completo.
- Selecionar reação, macro inicial ou macro de ramificação mostra **Detalhes** do item. Selecionar novamente o mesmo item também sai de Como rodar. O painel recolhido permanece recolhido, o mapa ampliado permanece ampliado e a vista do mapa é preservada.
- Um rascunho existente não é sobrescrito ao selecionar o mesmo item. Ao trocar de item, a proteção de aplicar, descartar ou continuar editando permanece; recusar a troca conserva a seleção e a aba anteriores.
- **FAZER** preenche a largura disponível, incluindo a área clicável de todas as opções. Em espaços pequenos, somente as legendas são abreviadas; a quantidade de cliques, o macro escolhido e as ações permanecem iguais.
- No painel estreito do editor, **Ligada** fica à esquerda e **Vale no fluxo todo** à direita, com legendas completas. No largo, Nome e interruptores mantêm sua linha, com o último interruptor alinhado à direita.
- Ícones de lixeira usam a cor de perigo do tema sem mudar o texto, o papel do botão ou suas confirmações. Desativados ficam atenuados. Em botão vermelho preenchido, o ícone continua branco para manter contraste.
- Medir a altura de um cartão para outra largura não altera suas legendas, destinos ou dimensões atuais.
- O executável incorpora o ícone M ampliado aproximadamente 12%, já aprovado na rodada anterior. A imagem original e o símbolo usado dentro do app permanecem intactos.

## Fechamento das correções

As buscas abaixo foram executadas no projeto atual. Os números M1 a M6 apontam para reversões reais em cópias isoladas, não para alterações nas fontes originais.

| Achado | Status | Classe do defeito e busca | Teste na fronteira | Mutação registrada |
| --- | --- | --- | --- | --- |
| A1 | Corrigido | A seleção de um item não sincronizava a aba que apresenta seus detalhes. `rg -n -e 'private void ChooseMain' -e 'private void ChooseNode' -e 'private void ChooseReaction' -e 'ShowSelectedItemDetails' src/FlowsPage.cs`: os três caminhos chamam o helper depois das guardas de rascunho; helper em `src/FlowsPage.cs:1462`. | `FlowSelection3514Tests.cs`: configurar antes de selecionar reação/início/ramificação, mesmo item, painel recolhido, mapa ampliado e rascunho recusado; sem executar nem salvar arquivos. | M1 remove a troca de aba do helper: 5 grupos caem. |
| A2 | Corrigido | Nome sem escopo e largura fixa do comando geral. `rg -n -e '_configure' -e 'confW' src/FlowsPage.cs`: declaração, dica e largura natural corrigidas em `:56`, `:207` e `:3240`; handler continua abrindo Como rodar. | `TestFlowConfigureLayout3514`: nome visível/acessível, sem cortes nem sobreposição em quatro larguras e 100/125/150%. | M2 retorna apenas a legenda para Configurar: 1 grupo cai. |
| A3 | Corrigido | O seletor usava largura natural em vez do espaço disponível. `rg -n -e '_act.Bounds' -e 'Segmented _act' src/ReactionCard.cs src/ReactionEditor.cs`: os dois layouts de ReactionCard recebem largura completa e Fill; os dois layouts do editor já tinham largura disponível. `ReactionCard.cs:63`, `:444`, `:521`. | `TestReactionActionFill3514` e `TestReactionActionClick3514`: painéis estreitos/largos, dez cliques, opções e área antes vazia, sem modificar modelo nem disparar edição durante layout. | M3 retira Fill e retorna os dois bounds à largura natural: 2 grupos caem. |
| A4 | Corrigido | O segundo interruptor era posicionado pelo início da legenda, não pela borda direita. `rg -n -e '_everywhere.Bounds' -e 'stateCaptionH' src/ReactionEditor.cs`: os dois layouts agora alinham a borda direita; o estreito mede a legenda em `:487`. | `TestReactionToggleEnds3514`: estreitar, alargar e estreitar novamente, 100/125/150%, sem sobreposição, corte ou mudança de estado/rascunho. | M4 retorna a posição estreita ao início da legenda: 1 grupo cai. |
| A5 | Corrigido | A tinta do ícone destrutivo era acoplada à cor genérica do texto. `rg -n 'Icons\.Trash' src -g '*.cs'`: todas as ações usam IconButton diretamente ou por ChoiceForm; a pintura central em `IconButton.cs:147` cobre todas. O símbolo do cabeçalho de confirmação já tinha cor de alerta. | `TrashIcons3514Tests.cs`: pintura real em bitmap, temas, seis papéis, hover/pressionado/desativado, troca Trash/Pasta e pixels fora do ícone preservados. | M5 retira a tinta específica do ícone: 3 grupos caem. |
| A6 | Corrigido | Uma medição de altura alterava a apresentação atual do cartão. `rg -n -e 'FullHeightAt' -e 'LayNarrow' -e 'FitThen' -e 'if \(place\)' src/ReactionCard.cs`: legendas, FitWidth, tooltip e FitThen agora só mudam ao posicionar; medição estreita usa place=false. | `TestReactionActionMeasure3514`: medir uma largura diferente conserva bounds, legendas, destinos, ação e ausência de callbacks. | M6 volta a alterar legendas durante a medição: 1 grupo cai. |

## Validação

- **650/650 grupos** na suíte completa, incluindo os **14 novos**, com exit 0: `tests/evidence/3.5.14/full.txt`.
- **14/14 novos grupos** com capturas habilitadas: `tests/evidence/3.5.14/targeted-02.txt`. Foram produzidas e conferidas imagens dos controles nativos e da página; os testes simulam 100/125/150% e diversas larguras. Fotos em `tests/evidence/3.5.14/photos/`.
- `build.ps1 -Check` compilou o alvo winexe completo sem erro: `tests/evidence/3.5.14/build-check.txt`.
- Revisão independente e **6/6 mutações detectadas**, todas compilando. Controle isolado 14/14; JSON, comandos e logs em `tests/evidence/3.5.14/mutations/ui-20261007-01/`.
- Comparação por hash dos 100 arquivos-fonte: 95 inalterados; somente `FlowsPage.cs`, `ReactionCard.cs`, `ReactionEditor.cs`, `IconButton.cs` e a versão em `Program.cs` mudaram. `Player.cs`, `PlayerFlow.cs`, `Recorder.cs`, `Adb.cs`, `AdbKeys.cs` e `Flow.cs` estão intactos. Registro: `source-integrity.json`.
- Entrega isolada recompilada com 106 entradas de build conferidas antes e depois, comparação de todos os arquivos pessoais, quatro entradas do zip verificadas contra o build e atalho verificado: `tests/evidence/3.5.14/deployment.json`.

Ambiente: Windows 10 Pro, build 19045. Os testes de interface usam janelas e dados de ensaio; as imagens não são fotos da partida do usuário. Windows 11 físico e uma execução prolongada do fluxo real do Roblox continuam dependendo de validação nesses ambientes. Esta entrega não afirma garantia de ausência de todo bug nem reconhecimento de todas as cenas pelo Vigia. O estudo da câmera continua pausado.

## Integridade da entrega

Executável SHA-256: `901510CCBB258E6FE15365EDBDC852BEB78EB43D9DF8EF8F8406BF14BC32CF14`.

Zip SHA-256: `8A49DAFB9914BA40F821E37825EEBEAE508CCD425F8DF8FCD8DE318160E59811`.

O backup das fontes anteriores está em `tests/evidence/3.5.14-before/src/`. O atalho anterior e o inventário completo da 3.5.13 ficam no diretório de entrega indicado em `deployment.json`. Nenhum arquivo pessoal foi apagado.
