# Plano: mouse segurado junto com as teclas (Tela do PC)

28/09/2026 · Claude · para o Adriner aprovar e o Codex revisar. **Nada implementado.** Inclui os pontos da revisão do Codex de 28/09 (~10h30) sobre o `ALINHAMENTO-3.5.2.md`.

## O problema

Hoje o macro é uma lista lida de cima para baixo. As teclas cruzadas já viram dois passos instantâneos ("Segura W", "Solta W"), por isso cabem juntas na linha do tempo. O mouse ainda não: um clique segurado (450 ms ou mais) ou um arrasto é **um passo só**, com duração, e a lista fica parada nele. Quando uma tecla aperta ou solta no meio desse passo, não há lugar na lista para isso, e o app joga a gravação inteira fora (`Recorder.cs:1184-1194`).

Junto vem outro ponto: uma tecla sozinha apertada por menos de 200 ms vira "Toca" e é apertada por 50 ms (`Recorder.cs:1150-1155`, `Macro.cs:69`). O passinho sai menor que o de quem gravou.

## O que muda

1. **O mouse vira eventos, como as teclas.** "Segura o botão esquerdo (ou direito)" e "Solta o botão" são instantâneos. Entre os dois vão **movimentos com horário próprio**, na ordem do tempo, misturados com as teclas. Assim, "aperta o botão → solta o W → continua movendo → solta o botão" roda nessa ordem, sem esperar o arrasto acabar.
2. **Toda tecla com o tempo real** que foi segurada, com mínimo declarado de **50 ms**. Hoje o app já sobe para 50 ms o que for menor (`Macro.cs:563`, `Player.cs:1922`), e isso passa a ser dito no editor. "Tocar" continua como escolha no editor.
3. **A recusa da gravação deixa de existir.**
4. **Só na Tela do PC** nesta primeira versão. O emulador fica para depois de provar um jeito de segurar o toque no BlueStacks de verdade (veja "Emulador").
5. **Girar a câmera** (arrastar com o botão direito) continua fora da gravação, como hoje (`Recorder.cs:877-887`).

## Arquivo e versões antigas (ponto crítico do Codex)

- A 3.5.1 lê um passo de mouse de tipo desconhecido como clique, só com um aviso (`Macro.cs:495-499`). Um "Segura o botão" salvo no formato de hoje viraria clique numa versão antiga.
- Se os eventos novos forem só para um campo novo, a versão antiga abre o macro **vazio**, e salvar lá apaga o conteúdo.
- **Decisão:** um macro com eventos novos é gravado num formato que a versão antiga **recusa** ("arquivo ilegível"), como a 3.4 faz com fluxo com ramificação. A prova é feita com o leitor real da 3.5.1, compilado dos fontes guardados em `C:\tmp\MacroTouch-fixes-3.5.2-20260928\before`: ele tem de recusar o arquivo, e não abri-lo vazio nem com cliques.
- Um macro **sem** eventos novos continua no formato de hoje, legível pela 3.5.1.
- Um fluxo que usa um macro novo, aberto numa versão antiga, recusa rodar: a versão antiga não lê aquele macro.

## Rodar (PC)

- A entrada do PC já aperta, move e solta o botão esquerdo em separado (`DesktopInput`: `Press`, `Move`, `Release`, usados nos arrastos com caminho). O botão direito entra do mesmo jeito.
- **Botão segurado com a proteção das teclas:** pares válidos (todo "Segura" tem o seu "Solta"; o que ficar aberto é solto no fim) e soltura garantida ao parar, ao pausar, ao perder o foco, ao mover ou redimensionar a janela, e quando uma reação do fluxo age. A tecla de emergência solta tudo, como hoje.
- **Nunca reapertar o mouse sozinho** depois de uma pausa. As teclas hoje são reapertadas na volta (`PlayerKeys.cs:276-290`); o botão não pode, porque clicaria onde o cursor estiver.

## Gravar

- Quando uma tecla muda durante um clique segurado ou um arrasto, esse gesto é gravado como "Segura o botão", os movimentos e "Solta o botão", com os horários de verdade.
- Clique rápido, e segurado ou arrasto sem tecla no meio, continuam como hoje (veja a escolha 1).
- Toda tecla sai com o tempo real (item 2).

## Testes na fronteira

- **Versões antigas:** o leitor real da 3.5.1 recusa o macro novo. Não o abre vazio, nem com cliques.
- **Gravação:** W apertado, começa o arrasto, W solta no meio, fim do arrasto. Os eventos saem nessa ordem, com os horários, e nada é recusado.
- **Rodar,** com uma entrada falsa que registra as chamadas:
  - a ordem e os horários batem com a linha do tempo;
  - parar no meio de um botão segurado solta o botão;
  - pausar solta e **não reaperta** na volta;
  - perder o foco solta.
- **Teclas:** 30 ms vira 50 ms e é dito no editor; 180 ms fica 180 ms.
- **Editor:** os pares aparecem com a barra, e editar não deixa par quebrado.
- **Emulador:** um macro com eventos novos é recusado nele, com uma frase clara.

## Escolhas para o Adriner

| # | Pergunta | Recomendo |
|---|---|---|
| 1 | Usar os eventos novos só quando uma tecla cruza um clique segurado ou arrasto, ou sempre? | **Só quando cruza.** Os macros simples ficam como hoje, legíveis na 3.5.1, e o editor não enche de linhas. |
| 2 | Pausa no meio de um botão segurado: o que o macro faz na volta? | **Solta na pausa e, na volta, segue do passo depois do "Solta o botão", avisando** que aquele arrasto não foi refeito. A alternativa é parar o macro. |
| 3 | No editor, os movimentos entre "Segura" e "Solta" aparecem como? | **Uma linha resumida por trecho** ("Move · 12 pontos, 300 ms"), com o caminho desenhado em "Editar na tela" e na faixa "Mouse" da linha do tempo. A alternativa é uma linha por ponto. |

## Emulador (depois, com prova)

Conferido no espelho oficial do AOSP em 28/09:
- **Android 9:** não tem `input motionevent`. O toque aperta e solta no mesmo comando.
- **Android 10 e 11:** têm `input motionevent`, mas cada `input` abre uma máquina Java: cerca de 1 s por comando, mais de 6 s com o BlueStacks recém-aberto (já visto ao vivo).
- **Android 12 em diante:** o `input` chama o serviço do sistema (`cmd input`) e deve ser rápido. Não foi medido.
- **Outro caminho possível:** `sendevent`.

Antes do plano do emulador, uma sonda no BlueStacks dele: a versão do Android, o tempo real de `motionevent` DOWN/MOVE/UP e se o `sendevent` tem permissão. Sem essa prova, o emulador recusa macro com eventos novos.
