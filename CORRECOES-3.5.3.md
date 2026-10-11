# MacroTouch 3.5.3 — esperas no fluxo, o mapa que não esconde o que vem depois, o Avançado que rola

28/09/2026 · Claude · a partir do teste da 3.5.2 pelo Adriner e da ideia dele de esperar o jogo carregar depois de "Reiniciar". O desenho foi combinado no chat, com as sugestões aceitas ("Concordo com absolutamente tudo. Pode fazer tudo").

Pedidos:
- **E1.** Esperar antes de o macro começar, quando uma reação traz o fluxo de volta (o jogo carrega depois de "Reiniciar"). Configurável por macro; não vale no primeiro start, onde já vale a contagem das Configurações.
- **E2.** Esperar antes de a reação agir, depois de ver a tela. O padrão é 0 (na hora).
- **E3.** "Editar um macro só para o fluxo": o "Editar passos" já existia e pergunta antes de mudar um macro usado em outro lugar (todos ou uma cópia). As esperas ficam guardadas no fluxo, não no macro.
- **T.** Tirar da frase da reação as teclas do macro ("(teclas A, W e E)").
- **M1.** No mapa, com zoom, o que vem depois de uma reação sumia quando o cartão dela saía da vista pela esquerda.
- **M2.** Clicar num macro ou numa reação traz o que foi clicado para a vista, com a reação de onde ele vem.

Sugestões minhas, aceitas:
- o nome "Espera ao chegar";
- o relógio no mapa;
- a contagem na linha do Controle;
- o Avançado que rola quando não cabe (**S5** da 3.5.2);
- deixar a lista de macros do Avançado sem "Gravar um macro novo" (**U1** da 3.5.2 fica como está, por decisão dele).

## O que mudou

| # | Antes (3.5.2) | Agora (3.5.3) | Onde |
|---|---|---|---|
| E1 | Uma reação que manda voltar, recomeçar ou passar para um macro o começava na hora | **"Espera ao chegar"** no cartão do principal e de cada ramificação. Quando uma reação traz o fluxo para esse macro, ele espera antes do primeiro passo. Não vale no começo do fluxo, nem quando o macro repete sozinho, nem no "Continua". O "Só olhar" não tem espera. Vai de 0 a 60 s, em décimos (dá para digitar "2,5"). Fica guardada no fluxo. No mapa, o quadro do macro mostra um relógio e o tempo | `PlayerFlow.cs:96,105,381,946-976`, `MainForm.FlowRun.cs:377,534`, `Flow.cs:47,97,107,714`, `NodeCard.cs:27-34,46-52,76-85,99,126,160-174`, `FlowsPage.cs:218,482,530,880,898,934-956`, `FlowMap.cs:49,88,811-822` |
| E2 | Vista a tela, a reação agia na hora | **"Espera antes de agir"** no Avançado da reação. O que estava rodando para quando a tela é vista, como sempre; a reação espera e age. Sem ação, ela espera e segue o Depois. O padrão é 0. A frase da reação diz a espera quando há uma ("Espera 2 s, roda o …") | `PlayerFlow.cs:43,889-899`, `MainForm.FlowRun.cs:435`, `Flow.cs:577,635,696`, `ReactionForm.cs:79,131,174,378-387,447`, `ReactionCard.cs:286-289` |
| E* | — | **As duas esperas no motor:**<br>• cada quadro pode ter uma espera antes do primeiro passo (`LeadMs`);<br>• durante ela, a tela continua sendo olhada, e uma reação de cima (ou uma global) age e, ao acabar, o resto da espera continua;<br>• a linha do Controle conta os segundos ("Esperando 5 s para começar o …", "Esperando 2 s para agir: …") e volta a "Rodando";<br>• Pausar congela a espera, e Parar interrompe na hora;<br>• no "Ensaiar no jogo" as esperas valem igual (o mesmo motor) | `PlayerFlow.cs:273-274,474-491,717-744` |
| E-arq | — | **Um fluxo com alguma espera vai numa chave de arquivo nova** (`MainReactions2`), que a 3.5.0 a 3.5.2 não leem: lá ele aparece como "arquivo ilegível", em vez de rodar sem a espera. Sem espera, o arquivo sai como antes. A assinatura do ensaio inclui a espera antes de agir só quando ela existe, então os ensaios feitos na 3.5.2 continuam valendo | `Flow.cs:30-32,385-401,469-485,491-504,635` |
| T | "Roda o EVENTO FOGO - Reação 1 (teclas A, W e E) e …" | "Roda o EVENTO FOGO - Reação 1 e …". O rótulo das teclas não tinha outro uso e saiu do código | `ReactionCard.cs:284`, `Macro.cs` (removidos `KeysLabel`, `KeysLabelOf` e o cache deles) |
| M1 | O mapa só desenhava a linha de uma reação quando o cartão dela aparecia | O cartão e o resto da linha (o que faz, o que vem depois, a marca) são decididos cada um pelo seu pedaço | `FlowMap.cs:873-879` |
| M2 | O clique não mexia na vista (só o teclado trazia o item) | O clique traz o item inteiro e, se couber, a reação de onde ele vem (para um macro) ou a linha inteira (para uma reação). Quando não cabe tudo, o item clicado fica inteiro. O zoom não muda | `FlowMap.cs:410-435` |
| S5 | A 150% de escala, o Avançado de uma reação com macro passava da altura da tela (Cancelar e OK fora), desde a 3.5.1 | O meio do Avançado fica num `ScrollHost`, que rola quando não cabe. A linha da marca, Cancelar e OK fica fixa embaixo, e a janela nunca passa da tela | `ReactionForm.cs:81,227-238,249-253,399-413` |
| S6 | *(achado na busca)* A frase do Avançado com várias imagens dizia "Escolher na gravação refaz a reação com uma só", o que é falso desde a segunda compilação da 3.5.2 | "Trocar esta (no jogo ou da gravação) e Remover esta mudam só a que está à mostra." | `ReactionForm.cs:437` |
| S7 | *(achado na busca)* O LEIA-ME dizia que o zoom afasta "até 60%" (desde a 3.5 é 20%) e, na seção da 3.4, que o cartão diz as teclas | Corrigidos | `LEIA-ME.txt` |
| K | O campo numérico (`Stepper`) só mostrava inteiros | Com `Divisor`, `Decimals` e `Suffix`, mostra "2,5 s" e aceita "2,5", "2.5" ou "2,5 s". Os 11 campos que já existiam continuam iguais | `Kit.cs:1061-1129,1206,1227` |

## Fechamento

| # | Achado | Status | Classe (1 frase) | Busca (comando · acertos · ação) | Teste na fronteira | Mutação (o que reverteu → quantos caíram) |
|---|---|---|---|---|---|---|
| E1 | Sem espera quando uma reação traz o fluxo de volta | **corrigido** | Um macro do fluxo pode começar antes de o jogo estar pronto quando uma reação traz o fluxo para ele sem espera. | C1. `grep -n 'EnterNode(\|NodeFrame(\|stack.Add(' src/PlayerFlow.cs`: 11. Recomeça, passa e volta (`PlayerFlow.cs:929,932,933`) entram por `EnterNode`, que agora dá a espera. O começo (`:389`) fica sem, de propósito. O "Eu jogo" (`:882-883`) não roda nada. O ciclo do próprio macro e o "Continua" não passam por `EnterNode` | "3.5.3 motor: espera ao chegar", com espera de 1,5 s no principal e 0,8 s na Luta. Na fronteira:<br>• recomeça: ≥ 1,45 s<br>• passa para: ≥ 0,78 s e < 1,45 s (é a espera do macro de destino)<br>• volta: ≥ 1,45 s<br>• o começo do fluxo: < 1 s<br>• entre os ciclos: < 0,6 s<br>• "Continua": < 0,7 s<br>• durante a espera, uma reação age no meio<br>• a linha diz "Esperando … para começar o Enel-Portal" e volta a "Rodando"<br>• Pausar congela (≥ 2,6 s ao todo)<br>• Parar no meio de uma espera de 60 s leva < 1,5 s<br>"3.5.3 rodada": as esperas do arquivo chegam à rodada que o app monta, e o Só olhar fica sem.<br>"3.5.3 cartão do macro": salva na hora, relógio no mapa, Só olhar sem, "2,45" vira 2,5 s, reaberto mostra o que ficou salvo, nada cortado a 100%, 125% e 150% (cartão largo e estreito) | W1–W4, W6, R1, R3, C1–C10: **17/17** caíram ([final](tests/evidence/3.5.3/mutacoes-final.txt)) |
| E2 | Sem espera entre ver a tela e agir | **corrigido** | Uma reação pode agir antes de a tela estar pronta quando não há espera entre ver e agir. | C2. `grep -n 'Acted(winner\|ApplyThen(' src/PlayerFlow.cs`: 6. "Fez" segue pelo quadro da resposta com a espera (`:889`), pelo quadro vazio da reação sem ação (`:896`) ou, sem espera, pelo Depois na hora (`:900`). "Não é isso" e "Eu jogo" não fazem nada | "3.5.3 motor: espera antes de agir":<br>• sonda: sem espera, age em < 0,5 s<br>• com 1 s: ≥ 0,95 s desde o último passo do principal, que para ao ver a tela<br>• a linha diz "… para agir: Aviso"<br>• a reação de cima age no meio da espera, e o Aviso depois<br>• sem ação, espera 0,7 s e passa para a Luta<br>• Parar numa espera de 60 s leva < 1,5 s<br>A espera do motor espera o motor dizer que o Aviso voltou a ser olhado, para não depender de corrida. "3.5.3 Avançado": salva, a frase diz "Espera 2 s, roda o …" e "… sem fazer nada", e reaberto mostra "1,5 s" | W5, W7, W8, R2, A1, A2, S1: **7/7** |
| Arq | Fluxo com espera numa versão antiga | **corrigido** | Um fluxo pode rodar sem as esperas quando é aberto numa versão que não as conhece. | C3. `grep -n 'new Reaction {\|new FlowNode {\|...' src/*.cs`: 10; e `grep -n 'DeserializeObject\|...\|\.ToJson()' src/*.cs`: 16. Todo caminho de fluxo (arquivo, pacote, importação, troca de nome, cópia) passa pelo leitor e pelo gravador únicos, ou por JSON inteiro. C4: a chave nova (`MainReactions2`) | "3.5.3 arquivo":<br>• cada espera (principal, reação, ramificação, fluxo simples) sai na chave nova e volta inteira<br>• sem espera, o arquivo sai como antes<br>• duas chaves ao mesmo tempo = danificado<br>• faixas: 60 s, décimos, nunca negativa, Só olhar sem<br>• a assinatura sem espera é a da 3.5.2 (605BAAF5AEE8BF94)<br>• mudar a espera pede um novo ensaio<br>• as cópias levam as esperas<br>Sonda com o **código de verdade da 3.5.2** ([resultado](tests/evidence/3.5.3/compat-352/resultado.txt)): os 3 com espera dão "null (não é um fluxo)" e "arquivo ilegível" na lista, os 2 sem espera abrem, e a reação conferida na 3.5.2 continua conferida na 3.5.3 | F1–F8: **8/8** |
| T | As teclas do macro na frase | **corrigido** | A frase da reação pode repetir o que a pessoa já sabe quando descreve o macro por dentro. | C5. O rótulo das teclas tinha um uso só (`ReactionCard.cs`): tirado, e `KeysLabel`/`KeysLabelOf` removidos. "(teclas do app)" é a linha das teclas do MacroTouch, outra coisa: fora. O LEIA-ME da 3.4 foi ajustado | "3.4: fluxo: o cartão da reação diz o macro que ela roda, sem as teclas dele (3.5.3)", com a sonda de que o macro aperta teclas (`HasKeys`) | S2: **1/1** |
| M1 | O que vem depois sumia com o cartão fora da vista | **corrigido** | Uma parte da linha de uma reação no mapa pode sumir quando a decisão de desenhar olha só outra parte. | C6. `grep -n 'IntersectsWith(' src/*.cs src/Ui/*.cs`: 11. Só `PaintRow` decidia várias partes por uma; os outros decidem cada peça pela própria | "3.5.3 mapa": cartão fora pela esquerda (sonda: `Right < 0`), e o que vem depois dele desenhado e na tela | P1: **1/1** |
| M2 | O clique não trazia o item para a vista | **corrigido** | O item escolhido no mapa pode ficar fora da vista quando a escolha não pede a vista. | C7. `grep -n 'Reveal(\|ZoomAt(\|_own = true' src/*.cs src/Ui/*.cs`: 16. O clique foi corrigido. O teclado já trazia o item e fica como estava. O resto é zoom ou arrasto | "3.5.3 mapa":<br>• macro cortado à direita: ele e a reação de onde vem entram inteiros, com o zoom mantido<br>• macro já inteiro com a reação cortada à esquerda: a reação entra e o macro fica<br>• zoom grande, em que os dois não cabem: o macro fica inteiro<br>• reação com o fim da linha para fora: a linha inteira entra | P2–P5: **4/4** |
| S5 | Avançado maior que a tela a 150% | **corrigido** | Uma janela que cresce até o conteúdo pode passar da tela quando a escala é alta. | C8. `grep -n 'ClientSize = new Size(.*, y'`: 7. Só o Avançado é alto o bastante; "Procurar este botão" passa a 150% (`Capture333Tests.cs:606`) | "3.5.3 Avançado", a 100%, 125% e 150%, com três imagens e macro:<br>• a janela nunca passa da tela<br>• a 100% o meio não rola; a 150% rola (sonda)<br>• o OK fica na janela<br>• rolado até o fim, o Depois aparece<br>• nada cortado<br>"3.5.2 trocar uma de várias" voltou a checar a janela inteira a 150% | A3: **1/1** |
| S6 | A frase das várias imagens dizia "com uma só" | **corrigido** | Um texto da tela pode afirmar o que o app não faz mais. | C9: a frase do Avançado, o LEIA-ME (zoom e teclas) | "3.5.3 Avançado": a frase nova, sem "uma só" | A4: **1/1** |
| S7 | LEIA-ME: zoom "até 60%" e teclas na frase | **corrigido** (texto) | a mesma do S6 | C9. `grep -n '20%\|60%' LEIA-ME.txt`: o "60%" saiu, e o piso bate com `FlowMap.cs:81` (`MinZoom = 0.2`); o trecho da 3.4 diz "dizia" | Conferido pelo mesmo comando depois da correção | Não se aplica: texto de documento, sem código a reverter |
| K | Campo numérico só com inteiros | **corrigido** | Um campo pode mostrar um valor diferente do salvo quando o arredondamento acontece só ao salvar. | C10. `grep -n 'Divisor = ' src/*.cs src/Ui/*.cs`: 2 (as duas esperas). Os outros campos não têm escala e ficam como antes | "3.5.3 cartão do macro": "2,5" vira 2.500 ms, "2,45 s" fica 2,5 s no campo e no arquivo, "0 s", "5 s". Os testes antigos dos campos passam na suíte | K1–K2: **2/2** |
| U1 | (3.5.2) A lista de macros do Avançado sem "Gravar um macro novo" | **não corrigido** | — | — | Decisão dele: fica como está, porque o cartão, ao lado, já tem | Não se aplica |
| N | (3.5.2) O nome que não ficou depois de gravar | **não verificado** | — | — | Continua não reproduzido; ele não o relatou de novo depois da 3.5.2 | Não se aplica |
| K3 | Três grupos de teclado | **não verificado** | — | — | Falharam nas duas rodadas finais da 3.5.3 (16:15 e 16:24); às 16:30 falharam igual no código da 3.5.2 e no da 3.5.3 ([3.5.2](tests/evidence/3.5.3/teclado-352-agora.txt), [3.5.3](tests/evidence/3.5.3/teclado-353-agora.txt)). Continuam oscilando também no código de antes (3.5.2); causa não achada | Não se aplica |
| V | Na tela dele, no Roblox de verdade e no Windows 11 | **não verificado** | — | — | As esperas e o mapa foram checados por medida e por tempo, com janelas de teste numa área de trabalho escondida | Não se aplica |


## Varredura das linhas novas

Diff das 11 fontes mudadas contra a 3.5.2 (`C:\tmp\MacroTouch-fixes-3.5.3-20260928\before`), com a pergunta "esta correção funciona, e ela quebrou algo?".

- **Achados e corrigidos na varredura:**
  - o "Espera ao chegar" do principal era montado só na partida pelo PC e pelo emulador, fora da função que os testes alcançam; passou para dentro de `BuildRunTree` (`MainForm.FlowRun.cs:377`);
  - o `Stepper` mostraria "3,0 s" para um valor que arredonda para inteiro; agora arredonda antes de decidir (`Kit.cs:1103-1106`).
- **Achados pelos testes:** a corrida no teste da espera antes de agir. O teste mostrava a imagem de novo antes de o motor olhar a tela sem ela, e a reação continuava quieta (a regra de sempre). Agora ele espera o motor dizer que a reação está armada de novo. Com isso, os dois grupos de motor passaram 8 de 8 vezes.
- **Conferido, sem mudança:**
  - Uma reação de cima que manda recomeçar ou passar durante a espera de outra descarta a que esperava. É o mesmo que já acontece com a resposta interrompida de uma reação.
  - As barras do "Gravar uma rodada" e do "Ensaiar" só olham o estado do motor, não o texto, então "Esperando…" não muda nada nelas.
  - Um macro de "Passa para" trocado por "Só olhar" perde a espera ao salvar (o `Sanitize` zera a espera de todo "Só olhar").
  - O texto da espera no mapa é medido na mesma fonte em que é desenhado, que já inclui a escala de texto do app.

## Evidências

- **Suíte completa** numa área de trabalho escondida: **401/407** ([resultados](tests/evidence/3.5.3/suite-completa-resultados.txt)). Ela compilou às 16:24, depois da última mudança de fonte e de teste. As 6 falhas:
  - os 3 grupos de tela real de sempre;
  - os 3 grupos de teclado (K3).
- **Primeira rodada**, antes dos dois reforços de teste: suíte 401/407 com as mesmas 6 falhas ([resultados](tests/evidence/3.5.3/suite-completa-resultados-rodada1.txt)). Mutações 40/42 ([rodada 1](tests/evidence/3.5.3/mutacoes-rodada1.txt)). As duas que sobreviveram (C10 e P3) mostraram testes que não chegavam ao caso; os testes ganharam esses casos e as duas caem na rodada final.
- **Mutações:** **42/42** caíram na [rodada final](tests/evidence/3.5.3/mutacoes-final.txt), numa cópia idêntica às fontes finais (0 arquivos diferentes).
  - Cada mutação é aplicada, conferida no arquivo, compilada e rodada só nos grupos que devem pegá-la. Depois o arquivo volta byte a byte.
  - O arnês é [mutate353.js](tests/evidence/3.5.3/mutate353.js). As buscas R1 (C1–C10) estão em [buscas-r1.txt](tests/evidence/3.5.3/buscas-r1.txt).
- **Compatibilidade com a 3.5.2**, pelo código de verdade dela (as fontes guardadas antes da mudança): [compat-352](tests/evidence/3.5.3/compat-352/) (Write353, Read352, Write352, Read353, [resultado](tests/evidence/3.5.3/compat-352/resultado.txt)).
- **IL:** o exe do zip e o do projeto têm 0 linhas diferentes das fontes, num total de 9.328. O controle mostra 2 linhas diferentes, só em `KeysPreview.Animate`. Versão 3.5.3.0 ([IL](tests/evidence/3.5.3/il-exe-x-fontes.txt)).
- **Entrega:** `Desktop\MacroTouch - versões\MacroTouch 3.5.3`, com [deploy353.ps1](tests/manual/deploy353.ps1).
  - Uma cópia da 3.5.2 com os 130 arquivos pessoais conferidos por SHA-256. A 3.5.2 ficou intacta, com 134 arquivos.
  - O zip foi feito direto em `zips` (`CA217EBE…`). O exe é `EAE1D17B…`.
  - O atalho "MacroTouch 3.5 (nova)" passou da 3.5.2 para a 3.5.3; o antigo foi guardado em `C:\tmp\MacroTouch-fixes-3.5.3-20260928`.
  - O atalho da 2.9.16 não mudou, e a Área de Trabalho tem só esses dois.
  - O "Qual é qual.txt" foi atualizado, com backup, e agora avisa que um fluxo com espera não abre numa versão anterior ([deployment.json](tests/evidence/3.5.3/deployment.json)).
- **Backup dos fontes antes das mudanças:** `C:\tmp\MacroTouch-fixes-3.5.3-20260928\before`, que é a 3.5.2.

## Não verificado

- **No jogo de verdade:** as duas esperas com o Roblox (o "Reiniciar" do chefão, a volta com 3 a 5 s). Os testes usam janelas de jogo de teste numa área de trabalho escondida, com tempos medidos.
- **Na tela dele:** o relógio no mapa, a linha "Espera ao chegar" no cartão e o Avançado com rolagem. Foram checados por medida (cortes, sobreposição, posições), não vistos.
- **A roda do mouse rolando o meio do Avançado:** é o mesmo `ScrollHost` das páginas, mas o teste rola por código.
- **Os 3 grupos de teclado (K3):** a causa não foi achada.
- **Windows 11:** fica com o Antero.
- **Continuam pendentes da 3.5.2:** o nome depois de gravar (N) e o plano do mouse segurado (`PLANO-MOUSE-SEGURADO.md`, esperando a aprovação dele).
- **Revisão do Codex:** ainda não enviada. Quando for, mandar esta nota, a da 3.5.2, o alinhamento e o plano do mouse.
