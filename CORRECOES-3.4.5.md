# MacroTouch 3.4.5 — "Rodar um macro" pelo mouse, seleção na linha inteira, título "Macro"

27/09/2026 · Claude · a partir do retorno do Adriner depois de testar a 3.4.4 ("é isso aí mesmo"), com dois pedidos novos para o Avançado da reação.

- **"Rodar um macro" no cartão da reação não fazia nada.** A causa era a ordem dentro do seletor (`Segmented`), e não a página Fluxos. No clique do mouse, o seletor avisava a escolha, e o aviso abria a lista dos macros e dava o foco a ela. Só depois o seletor puxava o foco para si. A lista, ao perder o foco, fechava na mesma hora. Pelo teclado não havia esse "puxar o foco depois", e a lista ficava. É por isso que o teste antigo passava: ele escolhia pelo índice, que é o caminho do teclado.
- **A seleção pela metade** no menu das caixas de escolha vinha do próprio Windows. O menu era alargado até a largura da caixa (`MinimumSize`), mas cada linha continuava com a largura da opção mais longa. Numa reprodução fora do app, com uma caixa de 460 px, o menu tinha 460 px e as linhas 180 px, e o destaque parava em x=178. No app, a mutação MB1 mostra o mesmo: linha até 172 px num menu de 420.

## O que mudou

| # | Antes (3.4.4) | Agora (3.4.5) | Onde |
|---|---|---|---|
| R | Clicado com o mouse, "Rodar um macro" abria a lista dos macros e a fechava na mesma hora. Pelo teclado funcionava | O seletor puxa o foco **antes** de avisar a escolha, que é a ordem que o próprio WinForms usa. A lista abre e fica com o foco. A mesma ordem valeu para os outros 4 controles do kit que tinham o mesmo formato: abas, lista lateral, interruptor e número | `Kit.cs:659,949,1059-1060,1375`, `Shell.cs:525` |
| N | Num campo de número com − e +, se havia um número digitado na caixa, o clique em − ou + contava a partir do número antigo, e em seguida o digitado era gravado por cima. Resultado: o clique se perdia | Efeito da ordem nova (R): o digitado é gravado primeiro, e o − ou o + contam a partir dele. Digitou 50 e clicou em +, fica 51 | `Kit.cs:1059-1060` |
| S | No menu de uma caixa mais larga que as opções, o destaque do mouse cobria só a largura da opção mais longa | Depois de abrir, com o tamanho definitivo do menu (que segue a escala do monitor), cada linha vai até a borda. A folga é a mesma de um menu do tamanho das opções. O texto não sai do lugar | `Kit.cs:1253-1254,1264,1270-1284` |
| T | A lista de macros da reação não tinha título: só o "(escolha o macro)" de dentro dizia o que ela era | Título **"Macro"** à esquerda, na coluna de "Faz" e "Depois", com a mesma letra, a mesma cor e a mesma largura, na altura da lista. Ele aparece e some junto com a lista | `ReactionForm.cs:56,104,272-277,328` |

## Fechamento

| # | Achado | Status | Classe (1 frase) | Busca (comando · acertos · ação) | Teste na fronteira | Mutação (o que reverteu → quantos caíram) |
|---|---|---|---|---|---|---|
| R | "Rodar um macro", no cartão da reação, não fazia nada com o mouse | **corrigido** | Um controle do kit pode tomar de volta o foco que a escolha acabou de dar a outro lugar, e com isso fechar a lista flutuante que ela abriu, quando puxa o foco depois de avisar a escolha. | `grep -rn "Focus()" src`: 29 linhas. Cinco controles avisavam a escolha e só depois puxavam o foco: interruptor (`Kit.cs:659`), seletor (`:949`), número (`:1059-1060`), lista lateral (`:1375`, sem uso no app) e abas (`Shell.cs:525`). Os outros 9 já puxavam o foco antes: controle deslizante, caixa de escolha, botão, mapa, teclado na tela, lista da Biblioteca, cartões da rodada, lista de passos e campo de tecla. `grep -rn "SelectedIndexChanged +=\|CheckedChanged +=\|ValueChanged +=" src`: 54 avisos. Procurei nos corpos deles e nos 30 métodos que eles chamam por `Focus`, `Select()`, `ActiveControl`, `.Open(`, `ShowDialog`, `.Show(` e `Ask(`, com uma sonda positiva (`BeginRename`, que tem 1). Entre os avisos dos 5 controles, só `ReactionCard._act` → `FlowsPage.ChangeAct` → `MacroPicker.Open` manda o foco para fora. O `OnKey` (página Teclas) também move o foco, mas é aviso do campo de tecla, que já puxava o foco antes. Ação: os 5 puxam o foco antes | "3.4.5 foco: clicar": clique pelas mensagens do Windows nos 5, com um aviso que manda o foco para outra caixa. O foco fica lá (no número, pelo − e pelo +). Sem esse aviso, o foco fica em quem foi clicado. "3.4.5 foco: um seletor": a lista dos macros, aberta pelo clique, fica aberta e com o foco; um clique fora ainda a fecha, e o teclado ainda a abre. "3.3 página Fluxos": o clique do mouse em "Rodar um macro", no cartão real, deixa a lista aberta; Esc fecha sem mudar a reação | MA1–MA6: **6/6** caíram. A MA1 (a ordem da 3.4.4 no seletor) derruba os 3 grupos. No cartão real, a falha é a que ele viu: "não deixou a lista dos macros aberta (aberta: False)" |
| N | Num campo de número, o clique em − ou + se perdia quando havia um número digitado | **corrigido** | Um campo de número pode perder o clique em − ou + quando há um número digitado, porque o número digitado era gravado depois do clique, por cima dele. | A mesma busca do R. O número é o único controle do kit com uma caixa de digitar dentro que grava ao perder o foco e tem ações ao lado dela | "3.4.5 número": 50 digitado e + dá 51; 30 digitado e − dá 29. Enter guarda o digitado e Esc descarta | MA5 e MA6: **2/2** caíram, com "esperado 29, obtido 30" e "esperado 51, obtido 50", que é o comportamento da 3.4.4 |
| S | A seleção do mouse cobria só parte da linha no menu das caixas de escolha | **corrigido** | Uma lista de opções pode destacar só parte da linha sob o mouse quando a linha é mais estreita que a lista. | `grep -rn "ContextMenu\|ToolStrip\|MenuStrip\|DropDownItems\|ComboBox\|ListBox\|ListView" src`: só o menu da caixa de escolha (`Kit.cs`). `Theme.cs:196-203` só estiliza controles genéricos, e o app não cria nenhum. As listas que o app pinta já pintam a linha inteira: lista de macros (`MacroPicker.cs:446-451`), Biblioteca (`OtherPages.cs:771-778`), passos (`StepList.cs:167-176`) e lista lateral (`Kit.cs:1389-1399`). `grep -rn "new Dropdown" src`: 5 caixas, a da reação e 4 nas Configurações, todas corrigidas na própria caixa | "3.4.5 menu", nos temas Escuro e Claro, numa caixa larga (420 px, opções mais curtas) e numa estreita (90 px, opções mais longas). Toda linha acaba a até 3 px da borda do menu. O destaque vai da esquerda até a borda, e a linha sem o mouse não fica destacada. O texto começa no mesmo x nas duas caixas, e a linha clicada escolhe | MB1–MB2: **2/2** caíram ("a linha acaba em 172 num menu de 420") |
| T | A lista de macros da reação não tinha título | **corrigido** | Um campo de escolha pode ficar sem nome quando só o texto de dentro dele diz o que ele é. | `grep -rn "new Dropdown" src`: 5. As 4 das Configurações já têm título e descrição (`SettingsPages.cs:281,410,633,693`). Só a da reação não tinha | "3.4.5 reação": com Faz = Clicar, título e lista ficam escondidos. "Rodar um macro", clicado com o mouse, mostra os dois. O título diz "Macro", começa onde começam Faz e Depois e tem a mesma largura, letra e cor. Fica na altura da lista, cabe inteiro e não encosta em nada (checagem de cortes). Com Faz = Nada, os dois somem | MC1–MC5: **5/5** caíram |
| V | Como fica na tela dele | **não verificado** | — | — | Fotos com a imagem de fundo dele, o tema Meia-noite e os estilos visuais ligados, como no app: a reação com a lista de macros aberta e o mouse sobre uma linha. A composição do Windows não foi vista | Não se aplica. Falta ele olhar |

## Varredura das linhas novas

- **Achados nos meus testes antes da entrega:**
  1. Na primeira rodada, o teste do menu achou a seleção pintada de azul (181, 215, 243), a cor do sistema. O motivo é que o app liga os estilos visuais do Windows logo no início (`Program.cs:25`), e o executável de testes não liga. Sem eles, o Windows pinta a seleção com as cores dele, no mesmo lugar. O teste passou a medir até onde vai a cor que o menu usa na seleção. As fotos são tiradas com os estilos ligados (`MT_ESTILOS=1`), como no app.
  2. Na primeira rodada de mutações, a MA6 caiu pelo teste de foco, e nenhuma falha mostrou o + com número digitado (o grupo para na primeira falha). O número digitado virou um grupo próprio, e a MA5 e a MA6 rodam nos dois grupos.
  3. Na segunda rodada, a MA5 sobreviveu ao grupo de foco, porque ali o − só era clicado sem nada que mandasse o foco para fora. Entrou o − com o foco mandado para fora.
- **Conferido:**
  - A ordem nova é a do próprio WinForms: nos controles que tratam o mouse por conta própria, ele dá o foco antes de chamar `OnMouseDown`.
  - Tirando o cartão da reação, nenhum aviso move o foco. Para esses, a única mudança é que o campo que tinha o foco termina antes do aviso. Foi isso que corrigiu o número digitado.
  - As linhas do menu são alargadas depois que ele abre, já no tamanho definitivo, que segue a escala do monitor. Numa caixa mais estreita que as opções, nada muda.
  - Na caixa de digitar do número, Enter continua guardando e Esc continua descartando.
  - Um clique fora continua fechando a lista dos macros, e o teclado continua abrindo.
  - O título só aparece junto com a lista. A janela da reação não muda de altura por causa dele, porque ele usa a linha que a lista já ocupava.

## Evidências

- **Suíte completa** numa área de trabalho escondida: **346/349** ([resultados](tests/evidence/3.4.5/suite-completa-resultados.txt)). Ela compilou às 18:38:38, depois da última mudança de fonte (18:08:18, a versão) e de teste (18:26:35). As 3 falhas são os mesmos grupos de tela real das versões anteriores:
  - revisão 3.1: Vigia na área do jogo, jogo travado, foto preta, pontos pretos;
  - 3.2: faixa, contornos e janela do app fora da imagem que o fluxo compara (tela real);
  - 3.2: Testar agora olha o jogo sem as janelas do app por cima (tela real).
- **Mutações:** 13/13 caíram ([resultado final](tests/evidence/3.4.5/mutacoes-final.txt)). Linhas de grupo em que uma mutação sobreviveu: 0. As duas rodadas anteriores estão em `mutacoes-resultado.txt` e `mutacoes-resultado-2.txt`.
- **Fotos** com a imagem de fundo dele, o tema Meia-noite e os estilos visuais ligados ([pasta](tests/evidence/3.4.5/fotos/)):
  - a reação com a lista de macros aberta e o mouse sobre "Farm PC";
  - o bloco "O que faz" de perto.
- **IL:** o exe do zip e o do projeto têm 0 linhas diferentes das fontes, num total de 8.532. O controle mostra 2 linhas diferentes, só em `KeysPreview.Animate`. Versão 3.4.5.0 ([IL](tests/evidence/3.4.5/il-exe-x-fontes.txt)).
- **Entrega:** `Desktop\MacroTouch - versões\MacroTouch 3.4.5`.
  - Tem os 108 arquivos pessoais da 3.4.4, conferidos por SHA-256.
  - A 3.4.4 continua com os 112 arquivos intactos.
  - O zip está na Área de Trabalho e em `zips`.
  - O atalho "MacroTouch 3.4 (nova)" passou da 3.4.4 para a 3.4.5. O antigo foi guardado em `C:\tmp\MacroTouch-fixes-3.4.5-20260927`.
  - O guia "Qual é qual.txt" foi atualizado, com backup.
  - Detalhes em [deployment.json](tests/evidence/3.4.5/deployment.json) e no script [deploy345.ps1](tests/manual/deploy345.ps1).
- **Backup dos fontes antes das mudanças:** `C:\tmp\MacroTouch-fixes-3.4.5-20260927\before`, que é a 3.4.4.

SHA-256:

```text
MacroTouch.exe        A74EDDC8B2D1450E59BAA4447A377C62B4CCAAB43B0F8458114FC6DC673748C5
MacroTouch-3.4.5.zip  6004ABBFEDDE8572D44F9410C6BE7AF1B267BE33167E58C92C535DDFF4DF4422
```

## Não verificado

- **Como fica na tela dele:** o menu com a seleção na linha inteira e o título "Macro". As fotos mostram o que o app pinta com o visual dele, mas não a composição do Windows ([fotos](tests/evidence/3.4.5/fotos/)).
- **Pendentes de antes:** os 3 grupos de tela real (3.4.2), o Roblox real e o Windows 11. A 3.4.4 ele já viu na tela dele e aprovou: "gostei muito de como que tá a nova tela... com a primeira ficando ofuscada".
