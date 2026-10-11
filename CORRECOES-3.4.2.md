# MacroTouch 3.4.2 — correções da revisão da 3.4.1

27/09/2026 · Claude · a partir de `revisao-3.4.1/REVISAO-DO-CLAUDE.md` e da conferência do Codex (13h). O Codex confirmou A1, A2, A3 e A5 e concordou em corrigi-los numa 3.4.2, preservando as proteções existentes. A4 (recusa da gravação) **não mudou**, pela recomendação do Codex de não alterar tempos sozinho. Um rascunho recuperável da gravação recusada fica como melhoria separada, não feita.

## O que mudou

| # | Antes (3.4.1) | Agora (3.4.2) | Onde |
|---|---|---|---|
| A1 | No editor de um macro do Emulador, "Testar" uma tecla só funcionava uma vez por abertura, e não funcionava depois de testar um clique | Cada teste roda numa cópia própria da entrada do emulador (`AdbInput.ForOneTest`), sobre o mesmo ADB. O `Cancel` de uma rodada continua definitivo | `Player.cs:215`, `Player.cs:1907` |
| A2 | Na rodada comum, a busca de "Procurar este botão" perguntava a saúde a cada ≤ 25 ms e ignorava o intervalo (no emulador, 10 s; cada pergunta = `adb get-state`) | A busca pergunta no intervalo do chamador, com o mesmo relógio (`lastHealth`) das checagens por passo. No PC (intervalo 0), igual a antes | `Player.cs:1341` |
| A3 | Com tecla segurada, a pausa perguntava a saúde a cada 50 ms também no emulador (vinha da 3.4.0) | A pausa segue conferindo e atendendo o Parar, mas pergunta no intervalo do chamador, no mesmo relógio. Ressalva do Codex: sem tirar a checagem do emulador | `PlayerKeys.cs:310-336`, `Player.cs:1478` |
| A5 | Tecla recusada ao soltar: "Erro inesperado", e o detalhe não dizia que a nova tentativa soltou | Cada interrupção por tecla tem título próprio: "Parado: falha ao soltar tecla", "Parado: soltura de tecla não confirmada" e "Parado: tecla não apertou". Quando a limpeza solta a tecla, o fim diz "Na nova tentativa, W foi solta." | `PlayerKeys.cs:43-55,208-209`, `Player.cs:1495,1592,2113-2122`, `PlayerFlow.cs:219,482` |
| Texto | LEIA-ME: o Smart App Control "bloqueia todo programa sem assinatura" e "não dá para ligar sem reinstalar"; nada sobre Modern Standby | O LEIA-ME segue a FAQ atual da Microsoft: o serviço consulta primeiro, e dá para ligar sem reinstalar, salvo com os dados opcionais desligados. Ganhou a nota do Modern Standby: na bateria, até 5 min depois que a tela apaga. Ganhou "CORREÇÕES DA 3.4.2" | `LEIA-ME.txt` |

## Fechamento

| # | Achado | Status | Classe (1 frase) | Busca (comando · acertos · ação) | Teste na fronteira | Mutação (o que reverteu → quantos caíram) |
|---|---|---|---|---|---|---|
| A1 | Testar tecla do emulador só 1× por editor | **corrigido** | Um teste termina cancelando para sempre a entrada do emulador, e o editor reutiliza essa entrada nos testes seguintes. | `grep -n "new AdbInput(" src/*.cs`: 4. `MainForm.cs:2161` (uma por rodada), `MainForm.FlowRun.cs:251` (uma por fluxo), `MainForm.cs:4478` (o editor, a única reutilizada, agora protegida), `Player.cs:217` (a cópia nova). `grep -n "TestStep(" src/*.cs`: 1 chamador, `EditorForm.cs:1502`. `grep -n "_keysCancelled" src/*.cs`: 4, mantidos (protegem a rodada parada). `grep -n "\.Cancel();"` no motor: 6, todos em entrada de uma rodada só ou na cópia do teste | "3.4.2 A1" (2 grupos): tecla → tecla, clique → tecla e editor real com 2 Testar; o controle confere que o `Cancel` da rodada ainda recusa o `KeyDown` | M1 tirou a cópia → **2/2** grupos A1 caíram ("Falhou: a tecla não foi aceita.") |
| A2 | Busca no emulador pergunta a saúde sem parar | **corrigido** | Uma espera do motor pergunta `healthy()` sem respeitar o intervalo que o chamador escolheu porque, no emulador, cada pergunta abre um `adb.exe`. | `grep -n "healthy()" src/Player.cs src/PlayerKeys.cs src/PlayerFlow.cs`: 12, cada um classificado em [REVISAO-DO-CLAUDE.md](revisao-3.4.1/REVISAO-DO-CLAUDE.md). Corrigidos 2: `Player.cs:1341` (A2) e `PlayerKeys.cs:320` (A3). Os outros 10 já respeitam o intervalo, só rodam no PC (intervalo 0), são pontuais ou ficam na espera da pausa | "3.4.2 A2" (2 grupos). Intervalo de 10 s: ≤ 2 perguntas numa busca de 2 s e ≥ 7 fotos com saúde de 50 ms. Intervalo de 400 ms: a busca longa pausa em ≤ 750 ms depois da falha, sem clicar o "não achei" | M2 (pergunta a cada chamada) → **1/2** caiu, com 97 perguntas em 2 s. M2b (nunca pergunta) → **1/2** + "3.4.1 R2" caíram |
| A3 | Tecla segurada no emulador pergunta a saúde a cada 50 ms | **corrigido** | A mesma do A2. | A mesma busca do A2 | "3.4.2 A3" (2 grupos). Intervalo de 10 s: ≤ 2 perguntas em 2 s de W. Intervalo de 400 ms: W solto em ≤ 550 ms depois da falha, pausa, reaperto e fim "+W,-W,+W,-W". Parar numa tecla de 10 s: < 300 ms, W solto | M3 (pergunta a cada 50 ms) → **1/2** caiu, com 33 perguntas. M3b (nunca pergunta) → **1/2** + "3.4: motor: jogo sai da frente…" caíram |
| A5 | Aviso "Erro inesperado" na soltura | **corrigido** | Uma interrupção por tecla chega ao usuário como erro genérico, e o fim não distingue a falha inicial da limpeza que depois soltou. | `grep -n "KeyPlaybackException" src/*.cs`: 6 lançamentos, todos com título (`PlayerKeys.cs:117,127,157,209,287`, `PlayerFlow.cs:219`), e 3 laços com `catch` próprio (`Player.cs:1495,1592`, `PlayerFlow.cs:482`). `grep -n "Erro inesperado" src/*.cs`: 3, só no `catch` genérico | "3.4.2 A5" (1 grupo, 4 casos): recusa e depois solta (título e detalhe com os dois fatos); recusa sempre (pendente, sem "foi solta"); reaperto recusado ("Parado: tecla não apertou"); rodada seguinte parada na contagem não repete o aviso | M5a (título antigo) → caiu. M5b (sem a frase da limpeza) → caiu. M5c (não lembra a tecla) → caiu. M5d (aviso vaza para a rodada seguinte) → caiu |

As 9 mutações foram compiladas e rodadas numa cópia (`C:\tmp\mt342\proj`), uma de cada vez, com restauração byte a byte conferida. Os logs estão em `tests/evidence/3.4.2/mutacoes/` e o script em `tests/evidence/3.4.2/mutate342.js`.

## Varredura das linhas novas

- **Achado e corrigido nela:** o nome da tecla recusada só era limpo no começo da rodada seguinte. Uma rodada parada na contagem regressiva repetiria "Na nova tentativa, W foi solta." Agora o `Finish` consome o nome (`Player.cs:2122`). É o caso 4 do teste A5 e a mutação M5d.
- **Conferido:**
  - a cópia de teste mantém os limites de tela da entrada original;
  - o editor lê `KeyProblem` e `LastActionMs` do mesmo ADB, então os valores não mudam;
  - com intervalo 0 (o PC), a busca e a pausa perguntam exatamente como antes, e todos os testes antigos usam 0 e passam;
  - `lastHealth` é o mesmo nas checagens por passo, na busca e na pausa;
  - o `catch` específico vem antes do genérico nos 3 laços.

## Evidências

- **Suíte completa**, numa área de trabalho escondida (não toca a tela nem o foco): **329/332**. As 3 falhas são os grupos que fotografam a tela de verdade ("Vigia… foto preta", "faixa, contornos… (tela real)", "Testar agora… (tela real)"). Nessa área não existe tela composta. Eles precisam rodar com o PC livre, antes do fechamento. ([resultados](tests/evidence/3.4.2/suite-completa-resultados.txt))
- **Grupos novos:** 7/7 ([resultados](tests/evidence/3.4.2/grupos-3.4.2-resultados.txt)).
- **IL:** o exe do zip e o do projeto × fontes = 0 linhas diferentes. O controle aparece só no método mudado. Versão 3.4.2.0 ([IL](tests/evidence/3.4.2/il-exe-x-fontes.txt)).
- **Entrega:** `Desktop\MacroTouch - versões\MacroTouch 3.4.2`, com 107 arquivos pessoais conferidos por SHA-256. A 3.4.1 continua com os 111 arquivos intactos. O zip está na Área de Trabalho e em `zips`. O atalho "MacroTouch 3.4 (nova)" passou da 3.4.1 para a 3.4.2, e o atalho antigo foi guardado em `C:\tmp\MacroTouch-fixes-3.4.2-20260927`. O guia "Qual é qual.txt" foi atualizado, com backup. Detalhes em [deployment.json](tests/evidence/3.4.2/deployment.json).
- **Backup dos fontes antes das correções:** `C:\tmp\MacroTouch-fixes-3.4.2-20260927\before` (exe 3.4.1 `335DAA18…`).

SHA-256:

```text
MacroTouch.exe        2E8E6D728DA99A6AF186DF094B908D6E91459CFB8B91F390A4B1094D5D68C27F
MacroTouch-3.4.2.zip  6678506019F424657571B7D96AAF1F827DBFD48AC243CB52A1F165C7B925A36B
```

## Não verificado

- Os 3 grupos de tela real, até rodarem com o PC livre.
- BlueStacks real: os 50 ms de saúde "lenta" são custo simulado, não medição.
- Windows 11 real, Roblox, teclado físico e Android 11/13.
