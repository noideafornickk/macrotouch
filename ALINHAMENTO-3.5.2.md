# MacroTouch 3.5.2 — alinhamento depois do teste da 3.5.1

28/09/2026 · Claude · o que o Adriner viu no teste da 3.5.1, o que eu conferi no código e o que ficou decidido com ele. **Nada daqui está implementado.** Serve para o Codex estudar e contestar antes do código.

## O que o Codex ainda não viu

Pelas minhas anotações, o último código que ele viu foi a 3.4.1, que ele mesmo fez. Depois disso ele conferiu os achados da minha revisão da 3.4.1 e a primeira versão do plano 3.5.

| Versão | O que mudou | Arquivo |
|---|---|---|
| 3.4.2 | Correções da revisão da 3.4.1 (achados que ele confirmou) | `CORRECOES-3.4.2.md` |
| 3.4.3 | Página Janela | `CORRECOES-3.4.3.md` |
| 3.4.4 | Fundo preso ao miolo, janelas por cima, Fechar na gravação | `CORRECOES-3.4.4.md` |
| 3.4.5 | "Rodar um macro" pelo mouse, seleção na linha inteira, título "Macro" | `CORRECOES-3.4.5.md` |
| Plano 3.5 | Ramificações no fluxo, v2.1 (ele viu a v1) | `PLANO-3.5-RAMIFICACOES.md` |
| 3.5.0 | As ramificações, o plano inteiro | `ENTREGA-3.5.0.md` |
| 3.5.1 | Gravar e ensaiar pela tecla no jogo, passo "Ação", "Faz" → "Ação", nomes e colunas no mapa | `CORRECOES-3.5.1.md` |

## Decidido com o Adriner

| # | Problema | O que o código faz hoje (conferido) | Decisão |
|---|---|---|---|
| 1 | A gravação de macro às vezes não salva ("Gravação não salva") | Quando uma tecla aperta ou solta durante um clique segurado (450 ms ou mais, movendo menos de 12 px) ou durante um arrasto com o botão esquerdo, o app descarta a gravação inteira (`Recorder.cs:1184-1194`, `MainForm.cs:1496-1505`). O clique segurado e o arrasto são um passo só, com duração (`Recorder.cs:1102-1127`); o macro não tem como mudar uma tecla no meio dele. As teclas que se cruzam já viram "Segura" e "Solta", instantâneos (`Recorder.cs:1142-1170`), e por isso cabem juntas na linha do tempo. O arrasto com o botão direito (girar a câmera) fica fora de propósito (`Recorder.cs:877-887`). Na revisão da 3.4.1 isso foi o achado A4, mantido na época | Gravar o mouse como as teclas: "Segura o botão" e "Solta o botão", instantâneos, com o movimento entre eles, na mesma linha do tempo. Assim a recusa deixa de existir. Começa por um plano curto (abaixo) |
| 2 | Tecla rápida sai menor no macro | Uma tecla sozinha apertada por menos de 200 ms vira "Toca" (`Recorder.cs:1150-1155`), que o macro aperta por 50 ms (`Macro.cs:69`). Um passinho de 180 ms vira um de 50 ms | Toda tecla gravada com o tempo real ("Segura W por 180 ms"). "Tocar" fica só como escolha no editor. Entra no mesmo plano do item 1 |
| 3 | Só dá para escolher um macro que já existe | Só a lista das ramificações tem "Gravar um macro novo" no alto (`FlowsPage.cs:1109-1124`). Não têm: a do principal (`FlowsPage.cs:1002-1010`), a do "Rodar um macro" do cartão (`FlowsPage.cs:1213-1228`; o "Gravar um novo" do cartão só aparece com a Ação já em macro, `ReactionCard.cs:164`), a do passo Ação da gravação (`RecordingViewer.cs:1180-1194`) e a da captura (`CaptureTool.cs:745-768`) | "Gravar um macro novo" no alto das quatro, reaproveitando a lista das ramificações. No passo Ação, a opção salva a reação e grava pelo mesmo caminho do cartão (`FlowsPage.cs:1304`, `DoRecordForBranch("act", …)`). Um principal novo grava no modo em que o Controle está. O vínculo de hoje exige que o fluxo já tenha principal (`MainForm.FlowMacros.cs:218`), então o principal precisa de um caminho próprio |
| 4 | Não dá para editar nem gravar o principal pelo fluxo | Clicar no principal, no mapa, abre só a lista de troca (`FlowsPage.cs:205`). As ramificações abrem um cartão com Trocar o macro, Editar passos, Gravar um novo e Nova reação (`NodeCard.cs:20-25`) | O principal abre o mesmo cartão, com o que vale para ele: Trocar o macro (a lista de hoje), Editar passos, Gravar um novo e Nova reação. Remover não entra |
| 5 | O seletor da Ação é mais estreito que a lista de macros | O seletor fica na largura das três opções (`RecordingViewer.cs:1185-1186`, `CaptureTool.cs:751-752`), e a lista vai até o fim | A mesma largura. O seletor já tem `Stretch` (`Ui/Kit.cs:836`) |
| 6 | É preciso recortar duas vezes | Na tela de escolher a foto, o recorte já vem ligado (`PictureMarks.cs:18`), e nada o desliga nesse modo. "Criar reação com esta tela" apaga o retângulo desenhado (`RecordingViewer.cs:536-554`) | A primeira tela só escolhe a foto. O recorte começa em "Criar reação com esta tela" |
| 7 | Editor de passos: "Cancelar" cortado e números colados nas barras | Em "Trocar a tecla", a frase "Esc duas vezes cancela" tem caixa fixa de 150 px (x 18 a 168) e cobre o começo do "Cancelar" (x 130 a 242) (`KeyPickForm.cs:230-233`). A checagem de cortes dos testes acusa sobreposição, mas nenhum teste passa essa janela por ela. Na lista de passos, as barras das teclas seguradas, com o tracinho, chegam a 14 px, e o número começa em 12 px (`Ui/StepList.cs:35-36`, `Ui/StepList.cs:241-268`) | Corrigir os dois e passar todas as janelas pela checagem de cortes, a 100%, 125% e 150% |
| 8 | Remover a reação mostra um ícone genérico | A pergunta usa o ícone de foto com o nome (`FlowsPage.cs:1949-1959`), e é a única assim | Mostrar a imagem da reação, o nome e onde ela fica ("2ª do Enel-Portal") |
| 9 | "Mais uma imagem" parece não fazer nada | Soma uma imagem à mesma reação (até 4, `Flow.cs:18`), que age quando qualquer uma aparecer; a de antes continua. O cartão não mostra quantas imagens há (`ReactionCard.cs:163`), e nada é dito depois de somar (`FlowsPage.cs:1910-1914`). Só o Avançado diz (`ReactionForm.cs:368`) | Manter, no mesmo lugar do cartão. A foto mostra "1 de 2" e deixa ver cada uma; um aviso depois de somar; um nome mais claro, se couber. Fica separado de "Escolher na gravação" e "Capturar no jogo" porque esses dois trocam a imagem, e este soma |

## Em aberto (para o Codex olhar)

**A. O nome digitado depois de gravar não ficou.**
- Sintoma: depois de gravar um macro novo, o arquivo ficou com o nome automático "Tela do PC 28-09 09h18". Ele acha que clicou em "Salvar nome", mas não tem certeza.
- Evidência: a troca grava a cópia com o nome novo antes de apagar a antiga (`Library.cs:447-474`), e na pasta dele não há nenhum arquivo com outro nome. A troca nem começou.
- Onde olhar: `MainForm.cs:1056-1081` (`AskNameForNew` sai sem trocar com "Depois", Esc, campo vazio ou nome igual) e `Ui/ChoiceForm.cs` (Enter = botão da direita, "Salvar nome", linhas 65 e 132; o foco vai ao campo em `Shown`, linha 169).
- Contexto: nessa hora o app está compacto no canto, e as teclas do app ficam soltas enquanto o quadro está aberto (`MainForm.cs:1313-1314`), por isso o F6 não rodou.
- Hipóteses: clicou em "Depois" ou apertou Esc; ou o texto não entrou no campo (o quadro sem o foco do teclado, com o jogo na frente).

**B. O plano dos itens 1 e 2** (curto, para o Adriner aprovar antes do código):
- Como o editor mostra "Segura o botão" e "Solta o botão" e o movimento do mouse (a linha do tempo já tem a faixa "Mouse").
- Rodar no PC e no emulador (no emulador, o botão segurado é um dedo segurado na tela).
- Arquivo: uma versão antiga deve recusar o macro novo em vez de rodá-lo errado, como a 3.4 faz com fluxo com ramificação.
- O que acontece com os macros já gravados.
- Se girar a câmera (arrasto com o botão direito) passa a entrar. Hoje fica fora de propósito, e eu sugiro manter fora na primeira versão.

**C. Três grupos de teclado falham também no código da 3.5.0.** São "a lista Trocar", "o foco acompanha a página" e "nada some com o teclado dentro", com "de volta à janela… Button(\"ok\")". Às 08:47 de 28/09, com o PC parado e a sessão desbloqueada, falharam igual na 3.5.1 e na 3.5.0; a 3.5.0 tinha passado neles às ~05h. Não é efeito das mudanças da 3.5.1, porque falham igual sem elas. A causa não foi achada: pode ser o ambiente ou o próprio teste, que depende de o Windows devolver o foco com `Activate()` depois que outra janela o pegou (`tests/KeyboardTests.cs:307`, `:451`, `:534`). O Codex apontou na revisão de 28/09 que "só o ambiente" não está provado, e tem razão.
