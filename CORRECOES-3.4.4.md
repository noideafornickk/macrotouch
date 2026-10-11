# MacroTouch 3.4.4 — fundo preso ao miolo, janelas por cima, Fechar na gravação

27/09/2026 · Claude · a partir do retorno do Adriner depois de testar a 3.4.3, e das propostas que ele aprovou ("concordo com tudo").

- **O pino que parecia ter sumido:** ele concluiu sozinho que foi um engano. A barra estava em "Só ícones", modo em que ela nunca abre, e por isso o botão de fixar não aparece nele (`Rail.cs:201,302`). Nada mudou.
- **Modal dentro da janela:** ele perguntou se não era melhor fazer as janelas de cima como um modal dentro da própria janela. Minha avaliação, que ele pediu, foi manter janelas separadas feitas para parecer um modal do app, por quatro motivos:
  - várias são maiores que a janela principal, que tem 456 px sem a gaveta;
  - algumas aparecem com o app na faixa ou atrás do jogo;
  - recriar à mão o bloqueio de mouse, teclado, Tab e Esc seria o "improviso" que ele não quer;
  - a gravação, a reação e os Passos precisam continuar sendo janelas.

  Na tela, o resultado é o mesmo: a janela de cima fica centralizada, com vidro fosco, e a de trás escurecida e desfocada.

## O que mudou

| # | Antes (3.4.3) | Agora (3.4.4) | Onde |
|---|---|---|---|
| F | A imagem de fundo era calculada para o tamanho da janela. Com a imagem quadrada dele: sem gaveta, 545 px de lado; com a gaveta aberta, 856 px (57% maior); com a barra fixada, 608 px. Ela "esticava" ao abrir a gaveta e ao fixar a barra | A imagem é calculada sempre para a janela sem gaveta e com a barra fechada, e fica presa ao conteúdo. Uma única tela de fundo cobre todas as larguras em volta dele. Além da foto, a imagem continua espelhada, e isso só aparece através dos painéis e do vidro. O miolo mostra a mesma imagem de antes, com no máximo 1 nível de arredondamento. Agora é um fundo só para a gaveta aberta e fechada; antes eram dois, o segundo preparado de antemão | `ChromeForm.cs:320-345,505-560,597-640`, `MainForm.Shell.cs:1122-1143` |
| G | Na tela da gravação, só o ✕ pequeno do canto e o Esc fechavam. Nada no painel dizia isso | Botão **Fechar** no pé do painel, ao lado de "Gravar de novo" quando os dois cabem, senão embaixo dele. Só aparece na tela da gravação; o recorte e os cliques já têm "Cancelar" | `RecordingViewer.cs:165,197,844,1003-1018` |
| J | As janelas que abrem por cima desenhavam a mesma imagem nítida atrás do texto, e a janela de trás continuava igual | As janelas de cima usam **vidro fosco**: a imagem desfocada forte e escurecida no mínimo 59% (tema escuro) ou clareada 55% (tema claro), seja qual for o "Escurecer". A janela de trás fica **escura e desfocada** enquanto alguma está aberta, com um fade de 150 ms. São 8 janelas: perguntas, "Gravar uma rodada"/"Ensaiar", reação, gravação, Passos, Procurar este botão, escolher tecla e o resultado do ensaio. As barras que ficam sobre o jogo não mudam | `ChromeForm.cs:427-500,585-596,649-845`, `MainForm.Shell.cs:1120` e o construtor de cada uma das 8 |

## Fechamento

| # | Achado | Status | Classe (1 frase) | Busca (comando · acertos · ação) | Teste na fronteira | Mutação (o que reverteu → quantos caíram) |
|---|---|---|---|---|---|---|
| F | Abrir a gaveta (e fixar a barra) esticava a imagem sob o miolo | **corrigido** | O fundo pode mudar de escala sob o conteúdo quando a janela muda de largura por partes que quase não mostram a imagem (a gaveta, a barra fixada). | `grep -n "SetShellBounds(\|ClientSize = \|PlaceWindow(\|SlideWindow(\|SlideRail(" src/MainForm*.cs`: 10. `:106` é o tamanho inicial. `:1165` e `:2030` são a faixa, que tem imagem própria, de propósito. `:1213` e `:1256` (`ApplyLayout`, que chama `PlaceWindow`) cobrem toda troca de layout: página, 2ª vaga e volta da faixa trocam o conteúdo, e o fundo é refeito para o conteúdo novo, como antes; a gaveta e a barra não mexem mais nele. `:1296`, `:1937` e `:1939` são o deslize da gaveta, corrigido. `:1403` e `:1435` são o deslize da barra, corrigido | "3.4.4 fundo" (2 grupos), com imagem e com degradê. O miolo fica igual antes de abrir a gaveta, no meio do deslize (foto tirada dentro de um passo), aberta e fechada de novo. Ficam de fora a seta da linha da gaveta e a borda da janela, que mudam de propósito. A moldura é a janela sem a gaveta, e a imagem sob o miolo é a de antes (no máximo 1 nível). Sob a gaveta, além da foto, a imagem continua. Fixar e recolher: a foto que desliza é o miolo de antes nas duas pontas, e a página Aparência fica igual. A faixa tem a imagem dela. Mais os 2 grupos da 3.4.3: o fundo junto do conteúdo a cada passo, inclusive na borda da tela, onde agora ele anda com o miolo | MA1–MA7 e MA9: **8/8** caíram. MA8 (guardar só pelo tamanho) **sobreviveu** e é equivalente: miolo, página e faixa têm telas de tamanhos diferentes, então a moldura nunca desempata |
| G | A tela da gravação só fechava pelo ✕ e pelo Esc | **corrigido** | Uma tela de edição pode prender a pessoa quando a única saída é o ✕ do canto ou o Esc. | `grep -n '"Cancelar"\|"Fechar"\|"Voltar' src`, mais os modos de cada janela: Passos, Editar na tela, Procurar este botão, reação, captura, escolher tecla, "Gravar uma rodada", perguntas, resultado do ensaio, e o recorte, os cliques e o teste da gravação têm Cancelar ou Voltar. A única sem saída no painel era a tela da gravação. Aberta pela reação, ela abre direto no recorte (`BeginEdit`), que tem Cancelar: por isso o rótulo "Voltar à reação" saiu, ele nunca apareceria | "3.4.4 gravação": o botão aparece e se chama "Fechar", fica dentro da janela, embaixo dos outros e sem cobri-los, com o texto inteiro. Some no recorte (que tem Cancelar) e volta com ele. Clicado, fecha sem salvar nada e sem pedir outra gravação | MB1–MB3: **3/3** caíram |
| J1 | Janelas por cima difíceis de ler | **corrigido** | Uma janela aberta por cima pode ficar difícil de ler quando desenha a foto nítida do fundo atrás do texto. | `grep -n ": ChromeForm" src`: 13 classes. 8 abrem por cima de outra janela do app e agora têm as duas marcas: `ChoiceForm`, `RoundSheet`, `ReactionForm`, `RecordingViewer`, `EditorForm`, `StepFindForm`, `KeyPickForm` e `RehearsalResultForm`. 3 são barras sobre o jogo (`CaptureBar`, `TakeBar`, `RehearsalBar`) e ficaram sem mudança: não ficam sobre uma janela do app e têm texto curto. A outra é a janela principal | "3.4.4 janelas por cima": o vidro fosco fica com menos de 25% do detalhe da mesma janela sem ele, e o véu fica em 150 ou mais com o "Escurecer" em 11%. As 8 janelas foram conferidas uma a uma | MC1, MC2, MC3 e MC11: **4/4** caíram |
| J2 | A janela de trás competia com a de cima | **corrigido** | A janela de trás pode disputar a atenção com a de cima quando continua nítida e clara enquanto a de cima está aberta. | A mesma do J1. `grep -n "ShowDialog(" src`: as 8 abrem com dono (um `Form`), e nenhuma com `ShowDialog()` sem dono. Por isso a busca do dono pelo Windows (`GW_OWNER`) saiu: ela nunca rodava, como a mutação mostrou | Pelo caminho real (`ShowDialog`, fechada de dentro do laço) e por `Show`. A janela de trás escurece (brilho 0,54 do original; o limite é 0,8) e desfoca (detalhe 0,09; sem o desfoque seria 0,30; o limite é 0,18). O escuro cobre a janela toda, por cima de tudo. Com duas abertas, fica escura até a última fechar. Descartada sem fechar, o escuro sai. Na faixa, não escurece | MC4–MC10: **7/7** caíram |
| J3 | Como fica na tela dele | **não verificado** | — | — | As fotos de antes e depois foram geradas com a imagem dele. Mas `DrawToBitmap` pinta os filhos na ordem inversa, então a foto do "depois" usa a imagem da camada escura, que é o que a tela mostra depois do fade. A composição do Windows não foi vista | Não se aplica. Falta ele olhar |

## Varredura das linhas novas

- **Achados nos meus testes antes da entrega:**
  1. O caminho novo reamostrava a própria foto: 1,1% dos pontos do miolo diferiam mais de 3 níveis do visual da 3.4.3. Agora a foto é desenhada exatamente como antes, e o espelho só pinta fora dela. Resultado: no máximo 1 nível, o arredondamento do próprio GDI+. A mutação MA9 cobre isso.
  2. A primeira foto do "depois" mostrava a janela de trás normal. Não era um defeito do app: `DrawToBitmap` pinta os filhos na ordem inversa, e a camada escura, que fica em cima, saía por baixo. A foto passou a usar a imagem da camada.
  3. Três mutações sobreviveram na primeira rodada, e cada uma mostrou um teste fraco:
     - MA4: a checagem da continuação olhava a área da gaveta inteira, e os 44 px iniciais ainda são a própria foto. Agora olha só a metade de fora.
     - MC10: o limite de desfoque (60%) passava só com a cópia reduzida. Medi 0,09 com o desfoque e 0,30 sem ele, e o limite passou a 0,18.
     - MC12: o teste abria as janelas com `Show`, e o app abre com `ShowDialog`. Entrou o caminho real, e com ele se viu que a busca do dono pelo Windows nunca rodava. Ela saiu.
- **Ajustes da 3.4.3:**
  - O deslocamento manual do fundo (`BackdropShift`) deixou de existir, porque o fundo segue a coluna do conteúdo em cada passo.
  - Os testes da 3.4.3 passaram a conferir "fundo junto do conteúdo". Na borda da tela, ele agora anda com o miolo; antes ficava parado enquanto o miolo andava sobre ele.
  - O `Prewarm` saiu: preparava o fundo do outro estado da gaveta, e agora um só serve aos dois.
- **Conferido:**
  - As 8 janelas ligam o vidro fosco no construtor, antes de qualquer fundo ser feito.
  - O escuro conta as janelas empilhadas, sai também no descarte sem fechar e não entra na faixa nem com a janela minimizada.
  - Se a janela de trás crescer enquanto está escura (uma escala trocada), a sobra é pintada de escuro, sem lixo.
  - O LEIA-ME não afirma que a gaveta ficou mais leve: com o fundo preparado de antemão, a 3.4.3 também não o refazia ao abrir.

## Evidências

- **Suíte completa** numa área de trabalho escondida: **340/343**. As 3 falhas são os mesmos grupos de tela real das versões anteriores ([resultados](tests/evidence/3.4.4/suite-completa-resultados.txt)). Ela compilou às 17:06:56, depois da última mudança de fonte (17:03:53) e de teste (17:02:41).
- **Grupos 3.4.3 e 3.4.4:** 11/11 ([resultados](tests/evidence/3.4.4/grupos-3.4.3-e-3.4.4-resultados.txt)).
- **Mutações:** 22/23 caíram; a MA8 é equivalente ([resultado final](tests/evidence/3.4.4/mutacoes-final.txt)). A primeira rodada e a repetição das 4 sobreviventes estão em `mutacoes-resultado.txt` e `mutacoes-resultado-2.txt`.
- **Fotos** com a imagem de fundo dele ([pasta](tests/evidence/3.4.4/fotos/)):
  - "Gravar uma rodada" antes e depois;
  - o miolo com a gaveta fechada e aberta;
  - a janela com a gaveta aberta.
- **IL:** o exe do zip e o do projeto × fontes = 0 linhas diferentes em 8.530. O controle aparece só em `KeysPreview.Animate`. Versão 3.4.4.0 ([IL](tests/evidence/3.4.4/il-exe-x-fontes.txt)).
- **Entrega:** `Desktop\MacroTouch - versões\MacroTouch 3.4.4`.
  - Tem os 108 arquivos pessoais da 3.4.3, conferidos por SHA-256.
  - A 3.4.3 continua com os 112 arquivos intactos.
  - O zip está na Área de Trabalho e em `zips`.
  - O atalho "MacroTouch 3.4 (nova)" passou da 3.4.3 para a 3.4.4; o antigo foi guardado em `C:\tmp\MacroTouch-fixes-3.4.4-20260927`.
  - O guia "Qual é qual.txt" foi atualizado, com backup.
  - Detalhes em [deployment.json](tests/evidence/3.4.4/deployment.json) e no script [deploy344.ps1](tests/manual/deploy344.ps1).
- **Backup dos fontes antes das mudanças:** `C:\tmp\MacroTouch-fixes-3.4.4-20260927\before`, que é a 3.4.3.

SHA-256:

```text
MacroTouch.exe        29879DA2C0AB1B3C9AA34BD98C080BF75CB4EDBFF9890116C0F80DC00D464556
MacroTouch-3.4.4.zip  6A469E60A3F124B0DB40B1387067A4AE45FB10EEFB724B5F322C1518CDFD8C85
```

## Não verificado

- **Como fica na tela dele:** o vidro fosco, o escurecimento com fade e a gaveta sem esticar. As fotos de antes e depois foram geradas com a imagem de fundo dele e mostram o que o app pinta, mas não a composição do Windows ([fotos](tests/evidence/3.4.4/fotos/)).
- **Pendentes de antes:** a faixa "carregando" ao rolar e o deslize na tela real (3.4.3), os 3 grupos de tela real (3.4.2), o Roblox e o Windows 11.
