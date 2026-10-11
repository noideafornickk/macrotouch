# MacroTouch 3.5.7 — alinhamento depois do teste da 3.5.6

29/09/2026 · Claude · o que o Adriner viu testando a 3.5.6 (manhã de 29/09, montando o fluxo dos portais), o que eu conferi no código e nos arquivos dele (só leitura) e o que eu proponho. **Nada daqui está implementado, e o Adriner ainda não aprovou:** ele quer que o Codex estude e conteste antes do código. As linhas citadas são das fontes da 3.5.6 (`src/`; o exe instalado, `3BD79CE9…`, é o dessas fontes: IL 0/9.636).

## O que o Codex ainda não viu

Pelas minhas anotações, a última coisa que ele revisou foi o [ALINHAMENTO-3.5.2.md](ALINHAMENTO-3.5.2.md) (28/09, ~10h30), e os contratos dessa revisão entraram na 3.5.2. Nada do que veio depois foi mandado a ele (o Adriner pode ter mandado algo por conta própria). As anteriores (3.4.2 a 3.5.1) estão na tabela do começo daquele alinhamento; também não tiveram revisão própria.

| Versão | O que mudou | Arquivo | Provas (do arquivo) |
|---|---|---|---|
| 3.5.2 | Itens 3–9 do alinhamento, com os contratos dele: "Gravar um macro novo" nas listas do fluxo, o cartão do principal, o recorte uma vez só, cada imagem da reação | [CORRECOES-3.5.2.md](CORRECOES-3.5.2.md) | suíte 397/400, mutações 58/58, IL 0/9.258 |
| Plano | Mouse segurado junto com as teclas (Tela do PC), com os pontos da revisão dele. **Não implementado**: esperando o Adriner | [PLANO-MOUSE-SEGURADO.md](PLANO-MOUSE-SEGURADO.md) | — |
| 3.5.3 | Esperas no fluxo ("espera ao chegar" e "espera antes de agir"), o mapa que não esconde o que vem depois, o Avançado que rola | [CORRECOES-3.5.3.md](CORRECOES-3.5.3.md) | 401/407, 42/42, IL 0/9.328 |
| 3.5.4 | O Avançado na frente, Regravar, a lista do Trocar em todo lugar, "Espera a próxima reação" direto no Depois, a faixa da gravação no topo | [CORRECOES-3.5.4.md](CORRECOES-3.5.4.md) | 415/418, 48/48, IL 0/9.372 |
| 3.5.5 | O fluxo em linha, passo a passo: passos numerados, "+ Próximo passo", "Fim da linha", "Uma vez e espera", o passo seguinte que não age na tela de quem trouxe o fluxo | [CORRECOES-3.5.5.md](CORRECOES-3.5.5.md) | 423/429, 49/49, IL 0/9.497 |
| 3.5.6 | A gravação com saída (quadro de salvo, "Voltar ao fluxo"), os lugares de "onde a reação nova entra" à vista (com a "Reação extra, em todo o fluxo"), nada cortado nas opções e nos títulos | [CORRECOES-3.5.6.md](CORRECOES-3.5.6.md) | 434/437, 39/39, IL 0/9.636 |

Cada nota tem a tabela R1–R3 de fechamento, as buscas, as mutações e a varredura das linhas novas. Nas suítes, as 3 falhas de sempre são os grupos de tela real, que precisam da tela de verdade; na 3.5.3 e na 3.5.5 também caíram 3 grupos de teclado que oscilam (causa não achada; K3 da 3.5.5). Não verificado em nenhuma: o Roblox real com o fluxo rodando, a tela dele e o Windows 11 (Antero).

## O teste da 3.5.6

Ele montou o "Meu fluxo 5", o dos portais. O arquivo hoje (`Fluxos\Meu fluxo 5.json`, gravado às 08:55):

- Principal **inicio** ("Uma vez e espera") → **Passo 1** (clica) → **posicionamento 1** (repete) → **Passo 2** (a carta, clica) → **portal 2** (uma vez) → **Passo 3** (a carta) → **Portal 3** (uma vez) → **Passo 4** → **Portal 4** (repete) → **Passo 5** → **Portal 5** (repete, sem reações).
- Reações extras: "Reação 2" no posicionamento 1 (clica a carta; Depois "continue") e "Reação 2" no portal 2 (Ação "Nada"; Depois "Espera a próxima reação", para uma espera **vazia**, `na60456fff90`).
- Os passos 2 a 5 e as duas "Reação 2" usam a mesma foto da gravação (1:09, a carta).

Ele explicou que só o primeiro portal começa pela carta; dos seguintes em diante, ela aparece a qualquer hora, como um bônus. Então a carta tem de ser reação extra, e o passo de cada portal precisa de outra tela. Isso é do fluxo dele, e ele vai refazer; os itens 7, 9 e 10 vêm daí.

O que os registros dele mostram (`Macros\.observacao\`):
- 08:08 e 08:09: "Meu fluxo 2" e "Meu fluxo 3" criados, sem principal e sem gravação (as tentativas do item 1);
- 08:11: "Meu fluxo 4" (principal "Portal 1 -inicio", Tela do PC), gravação "você joga" de 0:25 (a faixa embaixo, item 2);
- 08:13:05: "macro novo Meu fluxo 5 - principal, o principal" (o item 1 funcionou);
- 08:13 e 08:16: duas gravações "você joga", de 1:05 e 4:30;
- 08:31 a 08:46: os macros novos inicio (o novo principal), posicionamento 1, portal 2, Portal 3, Portal 4 e Portal 5.

## Itens

A numeração é a do chat com ele. O 6 ele retirou (ver "Fora deste alinhamento").

### 1. "Gravar um macro novo" num fluxo sem principal pedia o BlueStacks e não deixava trocar de modo

- **O que ele viu:** num fluxo novo, "Gravar um macro novo" (o principal) recusava a gravação ("BlueStacks fechado · Abra o BlueStacks e o jogo, ou troque para Tela do PC"). Trocar para Tela do PC no seletor de modo não fazia nada. Minutos depois, funcionou "sozinho".
- **Causa (conferida):**
  - Um fluxo sem principal grava no tipo "da vaga" (`FlowsPage.cs:1653-1654`, `KindFromSlot = main == null`).
  - `RecordForFlow` tira esse tipo do macro da vaga selecionada ou, com a vaga vazia, de `_settings.Target` (`MainForm.FlowMacros.cs:69-71`), que nas configurações dele é `"emulator"`. Com duas vagas (`TwoSlots = true`), esse valor não é atualizado depois (`:98`).
  - A vaga recebe um macro vazio desse tipo (`PutBlankMacroInSlot`, `:97`). Gravar recusa porque o BlueStacks está fechado e manda trocar para Tela do PC (`MainForm.cs:1449-1452`).
  - Mas, enquanto o macro novo espera (`HeldForFlow`, `MainForm.FlowMacros.cs:45-49`), o seletor recusa a troca ("Modo do fluxo… o modo é o dele. Para trocar, use antes Voltar ao fluxo") e volta à posição (`MainForm.Shell.cs:618-624`, `:640-644`). As duas mensagens se contradizem, e a única saída era "Voltar ao fluxo".
  - Por que funcionou depois (inferência pelos arquivos, não reproduzida): às 08:11 a vaga tinha o "Portal 1 -inicio", de Tela do PC (`settings.json` hoje: `Slot1Path = Macros\Portal 1 -inicio.json`). Com ele na vaga, o tipo saiu "desktop" às 08:13.
- **Classe:** o macro novo de um fluxo sem principal pode ficar preso num tipo que a pessoa não escolheu, e a recusa manda trocar o que está travado.
- **Proposta:**
  - num fluxo sem principal (`KindFromSlot`), enquanto o macro novo espera e ainda está vazio, o seletor troca Tela do PC ↔ BlueStacks: o macro vazio da vaga troca de tipo, e `FlowRecordTarget.Desktop` acompanha. A troca passa pela mesma checagem da outra vaga (`CanSelectMode`, `MainForm.FlowMacros.cs:77`). Autoclique continua fora;
  - com principal, continua travado (o tipo é o do principal), e a recusa de gravar não manda trocar de modo: diz para abrir o BlueStacks, porque o fluxo é do emulador;
  - R1: procurar as outras recusas que mandam "trocar para Tela do PC" (`MainForm.cs:1441`, `:1452` e as do ADB) com o macro preso ao fluxo.

### 2. A faixa da gravação apareceu embaixo da tela uma vez

- **Causa (conferida):**
  - `RoundTake.Begin` põe a faixa embaixo quando os cliques do principal ficam mais no terço de cima do jogo (`MainForm.Recording.cs:766`; `BarPlacement.ClicksMostlyHigh`, `BarPlacement.cs:64-89`).
  - Faz isso também com "você joga" (`MainPlays` falso), quando o principal não clica em nada. A linha seguinte já trata esse caso para os cliques (`:767-769`), mas não para o lado.
  - Contas nos macros dele: o "Portal 1 -inicio" (principal do Meu fluxo 4) tem 1 clique, no alto (y 234 numa janela que começa em 23 e tem 705 de altura), e 3 teclas → embaixo. O "Meu fluxo 5 - principal" tem 18 cliques, todos no meio, e 24 teclas → em cima. Bate com o que ele viu: a gravação das 08:11 embaixo, as seguintes em cima. O principal atual do Meu fluxo 5, "inicio" (1 clique no alto, 2 teclas), também mandaria para baixo.
  - O ensaio tem a mesma linha (`MainForm.Rehearsal.cs:300`), também sem olhar `MainPlays` ("Eu jogo").
- **Classe:** uma faixa do app pode escolher o lado pelos cliques de um macro que não roda quando quem joga é a pessoa.
- **Proposta:** `_bottom = MainPlays && BarPlacement.ClicksMostlyHigh(main)` nos dois lugares; com a pessoa jogando, sempre no topo.

### 3. O teclado na tela ficava parado, com o WASD em verde

- **O que ele viu:** durante a gravação da rodada, WASD com borda verde fixa; nada acendia ao apertar tecla ou clicar.
- **Causa (conferida):**
  - `SyncKeysOverlay` (`MainForm.Keys.cs:237-258`) só usa o modo "gravação", que acende o que a pessoa aperta, quando um **macro** está sendo gravado (`_mode == Mode.Recording`, `:241`).
  - Na gravação de uma rodada o fluxo roda na vaga ("gravando, você joga": `MainForm.FlowRun.cs:298`), então o teclado cai no modo "rodando" (`:242`). Nesse modo ele marca de verde as teclas do macro da vaga, que é o principal (`SetUsed(RunningSteps())`, `:254`, `:270-276`), e só acende uma tecla quando o player a aperta (`OnPlayKey`/`OnPlayButton`, `:313-343`, ligados em `MainForm.cs:1741-1742`).
  - Com "você joga", o player não aperta nada (as caixas nem recebem os passos dos macros: `MainForm.FlowRun.cs:537`). O que a pessoa aperta só chega ao desenho pelos ganchos do gravador de macros (`_recorder.KeyLight`/`ButtonLight`, `MainForm.Keys.cs:107-121`), que não estão ligados numa gravação de rodada.
  - As teclas do "Meu fluxo 5 - principal" são A (9), D (8), W (5) e S (2): o "WASD verde".
  - O ensaio "Eu jogo" passa pelo mesmo caminho.
- **Classe:** o teclado na tela pode mostrar as teclas de um macro que não roda, e não as da pessoa, quando o fluxo roda com "você joga".
- **Proposta:** um terceiro modo, "a pessoa joga" (gravação de rodada e ensaio com "você joga"): sem o verde do principal, acendendo as teclas e os botões do mouse que a pessoa aperta. Continua valendo a regra de não aparecer quando o Windows não o deixa fora das fotos (`_keysOverlayInPhotos`, `MainForm.Keys.cs:231-234`, `:304-309`), porque numa gravação de rodada as fotos são o produto. Como acender: em aberto (C).

### 4. A faixa da gravação é grande demais

- **Hoje:** `TakeBar` com 600 px de largura (`TakeBar.cs:60`), foto de 112 × 60, botão de 34 de altura e margens de 10 (`:196-237`); a altura cresce com a nota.
- **Proposta:** o mesmo desenho uns 25% menor (largura ~450, foto ~84 × 45, espaços menores), passando pela checagem de cortes a 100, 125 e 150%.

### 5. Teclado na tela ajustável (pedido novo)

- **Pedido:** arrastar e deixar onde quiser; mudar o tamanho no próprio jogo, com uma alça bem pequena, salvo sozinho em Configurações; o canto de começo escolhido lá (padrão inferior esquerdo); transparência configurável. "Igual o chip de compactar."
- **Hoje:**
  - janela que deixa todo clique passar (`WS_EX_TRANSPARENT` e `HTTRANSPARENT`, `KeysOverlay.cs:701-709`, `:720-727`);
  - desenhada com cor-chave, e não com `UpdateLayeredWindow`, porque o Windows não deixa uma janela assim fora das fotos (comentário em `:670-673`);
  - opacidade fixa de 0,86 (`:693`) e fora das fotos (`TryExcludeFromCapture`, `:716`);
  - lugar: 6 posições (`Config.cs:273`, `:354`; padrão "bl", `:350`); tamanho 60–160% (`:272`, `:698`); os dois só nas Configurações;
  - o chip compacto, que ele citou, tem `Corner` = "stay" | "tl" | "tr" | "bl" | "br" e `CompactOpacity` 30–100 (`Config.cs:194-195`).
- **Proposta:**
  - uma alça pequena no canto do teclado, numa janela própria (não deixa o clique passar, fica fora das fotos, não pega o foco): arrastar move, e puxar muda o tamanho (60–160%, de 10 em 10);
  - lugar: as 6 posições mais "Onde eu deixar", como o `Corner` do chip. Arrastar escolhe essa opção e guarda o ponto; escolher uma posição volta a ela;
  - "Transparência" nas Configurações, 30–100% como a do chip (hoje fixa em 86%);
  - riscos da alça: em aberto (A).

### 7. Faltava "nada" no Depois

- **O que ele queria:** a carta como reação extra: clica e mais nada; o fluxo continua esperando o passo daquela caixa.
- **Causa (conferida):** isso já existe, é o "continue" (`ReactionCard.cs:249`: "Continua o <macro>"; numa espera, "Continua esperando"; numa global, "Continua o que estava rodando"). Ele não reconheceu pelo nome. A "Reação 2" do posicionamento 1, no arquivo dele, já está assim.
- **Classe:** uma escolha do Depois pode ser lida como outra quando o nome dela não diz se o fluxo fica na caixa ou sai dela.
- **Proposta:**
  - só o nome muda: "Nada (o portal 2 segue)"; numa espera, "Nada (continua esperando)"; numa global, "Nada (segue o que estava rodando)". Quando o nome do macro não couber, as outras palavras da 3.5.6 (`plain`, `ReactionCard.cs:245-248`): "Nada (o macro segue)", "Nada (o principal segue)";
  - R1: o mesmo em quem repete essas palavras: a linha do cartão (`ThenShort`, `ReactionCard.cs:279-293`), a frase (`SayFor`, `:297-334`), a pílula do mapa (`FlowsPage.ThenPill`, `FlowsPage.cs:685`), a linha do Controle (`MainForm.cs:1879-1882`) e o Avançado.

### 8. Tirar o "Nada" da Ação? (sugestão dele)

- **Hoje:** Ação = Clicar / Rodar um macro / Nada (`ReactionCard.cs:101`, `ReactionForm.cs:155`, `RecordingViewer.cs:291`, `CaptureTool.cs:223`); pílula "nada" no mapa (`FlowsPage.cs:2535`).
- **Minha posição:** manter, porque a reação que só muda o caminho, sem clicar, precisa dele ("quando aparecer a tela de derrota, para o fluxo"; "quando aparecer o chefão, passa para o macro da luta"). Para não confundir com o "Nada" novo do Depois:
  - renomear para "Não clicar" (pílula "sem clique");
  - o cartão avisa quando a reação não faz nada (Não clicar + Nada).
- Ele ainda não respondeu a isso.

### 9. "Espera a próxima reação" engana

- **Causa (conferida):**
  - No Depois, "Espera a próxima reação" (`ReactionCard.cs:258-261`) não quer dizer "continuar esperando aqui". Ele tira o fluxo da caixa e passa para uma espera nova, sem macro (`Then = "switch"` com `Next.Kind = "watch"`; `:273`).
  - No arquivo dele, a "Reação 2" do portal 2 está assim, apontando para uma espera vazia. Se ela agir, o fluxo entra na espera e não sai mais: nada roda lá, e não há reação para sair.
  - O motor aceita uma espera vazia (`MainForm.FlowRun.cs:517-521`), e o mapa não avisa: `Missing` só vale para caixa de macro sem macro (`FlowsPage.cs:582-595`).
- **Classe:** a mesma do 7.
- **Proposta:**
  - no Depois, renomear para "Passa para uma espera ▶" (como "Passa para outro macro ▶": o fluxo sai dali); a caixa no mapa continua "Espera a próxima reação";
  - a espera vazia ganha aviso no mapa e no cartão ("se o fluxo chegar aqui, fica parado");
  - R1: as palavras aparecem também em `FlowsPage.cs:585`, `:759`, `:809`, `:953`, `MainForm.FlowRun.cs:520`, `:526` ("Esperar a próxima reação") e `ReactionCard.cs:282`, `:321`;
  - recusar o "Iniciar" com uma espera vazia, não: o fim da linha em construção é uma espera vazia (3.5.5). Se o "Iniciar" avisa: em aberto (D).

### 10. "Reação extra, em todo o fluxo" não aparece nas caixas

- **O que ele esperava:** que ela aparecesse em todas as caixas, até nas criadas depois, e que desse para tirá-la de uma ("quero em 9 das 10").
- **Causa (conferida):**
  - Não é defeito do funcionamento. O motor olha as globais em toda caixa, antes das reações dela, menos na ramificação que a própria global abre (`PlayerFlow.cs:337-355`). Isso vale para as caixas criadas depois: as globais ficam na lista do principal, com `Everywhere = true`.
  - O mapa as desenha uma vez só, no leque do principal, com o título "Em todo o fluxo" (`FlowsPage.cs:503-505`, `FlowMap.cs:683-713`).
  - Não existe exceção por caixa.
- **Classe:** uma reação que vale no fluxo todo pode parecer valer só no principal quando o mapa a desenha uma vez só, no leque dele.
- **Proposta:**
  - cada caixa do mapa mostra, no alto do seu leque, uma linha fina por global: é a mesma reação, e clicar abre o cartão dela;
  - no cartão da global, "Onde ela vale": cada caixa ligada ou desligada; as caixas novas nascem ligadas. Onde ela estiver desligada, a linha fina aparece apagada, com "fora daqui";
  - arquivo: a lista das caixas onde ela **não** vale (ids; "" = principal). A assinatura do ensaio só muda quando a lista existe (como a espera da 3.5.3). Uma versão antiga tem de **recusar** o fluxo com exceção, senão rodaria a global onde ela foi desligada: chave nova, como `MainReactions2`/`MainReactions3`;
  - R1: todo lugar que calcula "onde uma global é olhada" respeita a exceção: `PlayerFlow.WatchedIn`, `RecordingViewer.WatchedTogether`/`GlobalIn` (`RecordingViewer.cs:1136-1150`), o teste na gravação, as contas de reações por caixa (`FlowsPage.cs:581`, `RecordingViewer.cs:607`, `Flow.cs:252`) e o mapa.
- **Caso real dele:** se a carta virar global e continuar sendo o Passo 2 do primeiro portal, no posicionamento 1 a global é olhada antes do passo e clica a carta que ele espera; o passo nunca age. Ele desligaria a global ali.

### 11. "Voltar ao fluxo" parece cancelar

- **Hoje:** o pé diz "Voltar ao fluxo" (neutro; `RecordingViewer.cs:261-264`), e o quadro de salvo também (destaque azul, com ✓; `:2045`). A reação já é salva no "Salvar" do fim (`FlowLibrary.SaveOver`, `:1068`): sair não descarta nada. Não existe botão verde (`IconButton.cs:8`: Neutral, Accent, Danger, Ghost, DangerOutline).
- **Proposta:** depois de salvar pelo menos uma reação nessa janela (`SavedCount > 0`, `:1076`), o pé e o quadro dizem "Concluir", verdes (papel novo, `Success`), com ✓. Antes disso, "Voltar ao fluxo", porque não há nada a concluir. Aberta da janela da reação, continua "Fechar".

### 12. A seta do passo até o próximo macro é comprida

- **Causa (conferida):**
  - Cada nível do mapa tem largura fixa, `CanvasW = 860` (`FlowMap.cs:84`), pensada para o Depois mais comprido. A caixa do nível seguinte começa em `NodeX + nível × 860` (`:315`), e a linha vai do fim das pílulas até ela (`:993-1012`).
  - Num passo com só "1 clique", a linha tem uns 300 px a 100%.
- **Proposta:** largura de cada nível pelo que as linhas dele pedem (cartão, pílulas, marca e uma seta mínima), com o mesmo teto de hoje; a seta fica curta. É a menor prioridade.

## Em aberto (para o Codex olhar)

**A. A alça do teclado na tela (item 5).**
- Tem de ficar fora das fotos, porque as reações e as gravações comparam fotos da tela: a mesma técnica do teclado (cor-chave e `TryExcludeFromCapture`). Onde o Windows não deixar, fica sem alça.
- Gravando um macro: clique numa janela do próprio app não entra no macro (`Recorder.cs:772-775`), e a alça é do app. Falta conferir o soltar do botão e o movimento do arrasto.
- Macro rodando na Tela do PC: o player recusa clicar num ponto cuja janela de cima não é a do jogo (`TargetOwnsPoint`, `Player.cs:268-288`). O teclado passa por isso porque deixa o clique passar; a alça não deixaria, e uma alça em cima de um clique do macro faria o macro parar.
- Minha proposta: a alça aparece só quando o app não clica no jogo (gravando um macro, ou gravação de rodada e ensaio com "você joga") e some com macro rodando na Tela do PC. No emulador, os toques vão pelo ADB e não passam por isso.
- O ponto guardado de "Onde eu deixar" tem de sobreviver a outra resolução ou outro monitor: guardar relativo à área da tela e voltar ao canto quando cair fora.

**B. A exceção da global no arquivo (item 10):** chave nova e recusa pelas versões antigas, como acima. Provar com o leitor real da 3.5.6, como a 3.5.5 fez com o da 3.5.4.

**C. Como acender o que a pessoa aperta (item 3).**
- (1) Ganchos de baixo nível, como o gravador de macros (`Recorder.cs`). Todo evento do teclado e do mouse passa pela thread da janela do app antes de chegar ao jogo. Se ela demorar (fotos, página aberta), o jogo sente atraso, e o Windows desliga o gancho que passa do tempo limite.
- (2) Consultar o estado das teclas e dos botões (`GetAsyncKeyState`) a cada ~30 ms, só para desenhar. Nada passa pela thread do app, então o jogo não sente atraso; um toque muito curto pode não acender.
- Minha recomendação é a (2), porque a pessoa está jogando durante a gravação.

**D. Espera vazia no "Iniciar" (item 9):** avisar ("o passo X leva a uma espera sem reação; se o fluxo chegar lá, fica parado") ou só mostrar no mapa?

**E. O nome "Nada" (item 7):** conferir se há caso em que ele diz menos do que acontece. O "continue" retoma o macro da caixa de onde parou; numa caixa "Uma vez e espera" que já acabou, continua esperando; numa caixa que repete, continua repetindo.

## Fora deste alinhamento

- **Item 6** (o primeiro passo pedir a gravação da rodada inteira confundiu): ele retirou e vai rever depois de configurar.
- "Meu fluxo 2" e "Meu fluxo 3" (vazios, das tentativas do item 1): são dele; não mexi.
- O plano do mouse: esperando ele.
- O nome depois de gravar (item A do alinhamento da 3.5.2): não reproduzido.

## Como conferi

- Código: `src/` da 3.5.6, relido em 29/09 para cada linha citada.
- Arquivos dele, só leitura, em `Desktop\MacroTouch - versões\MacroTouch 3.5.6\`: `settings.json`; `Fluxos\Meu fluxo 2.json` a `Meu fluxo 5.json`; `Macros\Portal 1 -inicio.json`, `Meu fluxo 5 - principal.json` e `inicio.json` (cliques e teclas contados pelo `KeyVk` de cada passo); `Macros\.observacao\Meu fluxo 4 2026-09-29.txt` e `Meu fluxo 5 2026-09-29.txt`.
- Nada foi compilado, rodado nem testado para este alinhamento (o MacroTouch dele estava aberto). O "por que funcionou depois" do item 1 é inferência pelos arquivos.
