# MacroTouch 3.5.20 — Teclado na tela

Status: entregue localmente em 12/10/2026 pelo Claude. O atalho `MacroTouch` aponta para a 3.5.20, e a 3.5.19 ficou intacta como volta segura. Sem commit e sem publicação no GitHub, como nas rodadas anteriores.

## Pedido aprovado

O usuário pediu três coisas sobre o teclado na tela:

1. mostrar o teclado e o mouse também nos macros normais do Controle, desligado de fábrica, com uma chave explícita e um link no estilo de "mudar em Teclas". No fluxo, ele vem ligado e não havia como desligar pelo próprio fluxo;
2. a borda verde não ficar permanente: acende no aperto, depois de soltar fica um pouco e some afinando, de forma discreta. Uma tecla repetida pelo macro naturalmente continua acesa;
3. a prévia da pílula na página Janela ser igual à pílula de verdade.

O estudo foi publicado como página (https://claude.ai/artifact/KBpea1b5cKD2TzFWCvK2bi) e aprovado com um ajuste: a borda devia durar "pela metade" e ficar mais fluida. A página foi atualizada com o tempo novo antes de codar: 0,45 s inteira depois de soltar, e 0,4 s sumindo, com a cor voltando ao cinza sem parar e a largura afinando no meio do caminho. Ao todo são 0,85 s, contra 1,5 s no estudo. Depois disso veio "pode implementar tudo já".

Não mudaram: o motor (Player, fluxo, gravação, ADB, captura, reconhecimento) e os formatos de macro, fluxo e catálogo.

## Como foi feito

- **Borda passageira (`KeysArt`):** saiu a marcação fixa (`_used`, `SetUsed`, `MarkUsed`). A borda de cada tecla e de cada lado do mouse sai de `Trail(soltouEm, apertada)`:
  - apertada: branca, com a largura cheia;
  - solta: verde por `TrailHoldMs` (450 ms), com o branco se misturando ao verde nos primeiros 200 ms;
  - depois: volta ao cinza em `TrailOutMs` (400 ms), a cor sem parar e a largura um pixel por vez.

  A largura cheia é `max(2, 0,09 × unidade)`, sempre em pixels inteiros, porque o desenho não pode ter borda suavizada sobre a cor-chave. `Animating` cobre os 0,85 s, então a repintura não para no meio e não deixa a borda congelada na tela. A mesma regra vale ao gravar, quando você joga, ao rodar e na prévia do teclado em Janela, porque todos usam o mesmo `KeysArt`.
- **Quando aparece (`ShowsKeys`, por vaga):**
  - fluxo, rodando ou ensaiando: pela chave "Ao rodar ou ensaiar um fluxo";
  - macro do Controle: pela nova "Ao rodar um macro" (`Settings.KeysOverlayMacro`, falsa de fábrica e falsa num settings antigo);
  - autoclique: nunca.

  O teclado aparece desde o começo da execução: um fluxo ou macro só de cliques mostra o mouse acendendo. Os eventos de tecla e de botão do motor chegam com o índice da vaga (`OnPlayKey(index, …)` e `OnPlayButton(index, …)`), e só acende a vaga cuja escolha está ligada. A troca preguiçosa da 3.4 saiu: ela trocava o teclado para o modo do macro no primeiro aperto, até no meio de uma rodada em que a pessoa joga. Nessa rodada, o teclado já lê as teclas sozinho.
- **Onde se escolhe:**
  - Janela tem três chaves: "Ao gravar", "Ao rodar ou ensaiar um fluxo" e "Ao rodar um macro";
  - o Como rodar do Controle tem a seção TECLADO NA TELA, logo abaixo de TECLAS DESTA VAGA. A chave muda de nome conforme a vaga (macros ou fluxos) e some no autoclique;
  - o Como rodar da página Fluxos tem a chave dos fluxos.

  Os dois blocos são o mesmo controle, `KeysOverlayChoice`, desenhado como os blocos ao lado (`KvBlock`). Todas as chaves gravam a mesma propriedade, salvam na hora e chamam `KeysOverlayChoiceChanged`, que mostra ou esconde o teclado de uma execução em andamento. O link "tamanho e lugar em Janela" abre a página já rolada até o Teclado na tela (`WindowPage.ShowKeyboard`).
- **A prévia da pílula:** as medidas da pílula estão num lugar só, `StripLayout`: tamanhos, pontos, botões, tecla, margens, linha do fluxo e cantos (22, 18 e 14). A pílula de verdade passou a ler dali (`LayoutCompactStrip`, `FillCompactLine`, `CompactSize`, linhas do fluxo). A prévia monta a mesma cena com `StripScene`: as vagas da pessoa (`IPageHost.StripSample`), a primeira rodando e a segunda esperando, as teclas ligadas e a linha que um fluxo mostra ao começar (o próprio `FlowRunTrack`). Ela usa as mesmas peças da pílula real: o desenho da linha do fluxo foi separado de `FlowStripLine` para servir aos dois, e o brilho do ponto, de `PulseDot`. A prévia cresce para caber a pílula.
- **Mesma classe:** a faixa desenhada na prévia do teclado também tinha medidas copiadas à mão (384×84, só uma vaga). Agora usa `StripLayout.Recording`, a medida que a faixa tem durante a gravação, mais alta com a 2ª vaga.

## Decisões do Claude (podem ser revistas)

- A borda passageira vale também ao gravar e quando você joga numa rodada, porque é o mesmo desenho. Antes, nesses modos não havia borda verde nenhuma.
- A nota do bloco no Controle e na página Fluxos não diz "ligada de fábrica" nem "desligada de fábrica", que estavam no estudo só para explicar o padrão.
- Quem já via o teclado ao rodar um macro com teclas precisa ligar "Ao rodar um macro". Isso está no LEIA-ME.

## Testes antigos ajustados ao comportamento novo

- `Keys34Tests` "teclado na tela: acende, apaga…": a tecla para de animar depois da borda (`TrailMs`), e não mais depois do branco. A marcação fixa saiu, e uma tecla nunca apertada não tem borda.
- `Keys34Tests` "página Janela": confere também a chave nova, desligada.
- `Keys34Tests` "ao rodar": reescrito para a regra nova do macro (só com "Ao rodar um macro", desde o começo, também só de cliques). Os fluxos, a 2ª vaga e o autoclique estão em `Keys3520Tests`.
- `Keyboard357Tests` "você joga": a ausência de borda nas teclas do principal agora é lida pela borda desenhada (`CapOutline`).
- `FakePageHost` e `OfflineFlowHost3512`: ganharam os três membros novos de `IPageHost`.

## Validação

Todas as rodadas foram no desktop privado (`tests/manual/Run-IsolatedTests.ps1`), sem macro pessoal, sem entrada no jogo e sem mover o cursor físico.

| Rodada | Resultado | Registro local (`artifacts/`, ignorado pelo Git) |
| --- | --- | --- |
| Grupos novos e antigos do teclado, 1ª vez | 18/19: a falha era do teste, que exigia a borda ainda visível a 1 ms do fim, quando a cor já arredonda para o cinza. Passou a conferir aos 0,80 s | `test-isolated-20261013-003211-31827e18` |
| A borda, de novo | 1/1 | `test-isolated-20261013-003249-d8bb8dc6` |
| Fotos de QA | teclado a 160%, a borda quadro a quadro, o Como rodar com macro e com fluxo, a Janela no teclado, a prévia e a pílula de verdade lado a lado | `test-isolated-20261013-003304-130dc969`; fotos em `C:\tmp\mt3520\qa` |
| Suíte inteira, 1ª | 737 passam; falham só as 3 de captura de tela real (iguais à base da 3.5.19); 3 SKIP | `test-isolated-20261013-003354-c3797d49` |
| Grupos afetados com o código final (3.5.20, teclado da 3.4 e da 3.5.7, prévias da 3.4.3, 3.5.8 e 3.5.9, que cobrem a pílula e a linha do fluxo) | 50/50 | `test-isolated-20261013-004435-29cb585b` |
| Mutações executadas numa cópia isolada (aplicar, conferir o texto mutado, compilar, rodar a fronteira, restaurar byte a byte) | 28 de 28 derrubaram o teste da fronteira | fora do repositório: `C:\tmp\mt3520\mutations-result.txt`, rodada de 00:47:35Z (a de 00:46:27Z não vale: a cópia não tinha a pasta `artifacts`, nada rodou, e o arquivo mutado foi restaurado e conferido) |
| Suíte inteira final (código e testes finais) | 738 de 744 passam; falham só as 3 de captura de tela real (iguais à base); 3 SKIP (2 da câmera pausada, 1 da pílula que exige o desktop ativo) | `test-isolated-20261013-005047-37f89d9c` |
| Fotos de QA com o código final (a faixa da prévia do teclado mais alta com duas vagas) | as mesmas fotos | `test-isolated-20261013-010258-f717f753`; fotos em `C:\tmp\mt3520\qa\final` |

## Tabela de fechamento

Os comandos e todos os acertos das buscas estão em `C:\tmp\mt3520\r1-buscas.txt`.

| # | Item | Status | Classe (1 frase) | Busca (comando · acertos · ação) | Teste na fronteira | Mutação (o que reverteu → quantos caíram) |
| --- | --- | --- | --- | --- | --- | --- |
| P1 | Teclado nos macros normais, desligado de fábrica | corrigido | o teclado podia aparecer numa execução, ou faltar nela, sem que a escolha daquele tipo de execução dissesse isso, quando a vaga roda macro, fluxo ou autoclique, ou quando cada vaga roda um tipo | `grep "_keysOverlayMode = \|Art.KeyDown\|Art.KeyUp\|Art.Button"` · 19 acertos · `SyncKeysOverlay` e `OnPlayKey`/`OnPlayButton` com a regra por vaga; gravação, você joga, ajuste e prévia da Janela ficaram como eram. `grep "KeyChanged\|ButtonChanged\|RaiseKey(\|RaiseButton("` · o motor só avisa pelos eventos ligados em `WireSlot` (agora com a vaga); o autoclique não avisa | fluxo só de cliques mostra desde o começo; ensaio e rodada em que o fluxo joga também; macro só com a sua chave (desligada de fábrica, nem uma tecla traz o teclado); só de cliques mostra o mouse; autoclique nunca; com fluxo numa vaga e macro na outra, só a vaga ligada acende tecla e mouse; na rodada em que você joga, as teclas do motor não trocam o modo | M6, M7, M8, M9, M10, M17 → todos caíram |
| P2 | Chave onde a execução é preparada, com o link | corrigido | a escolha podia ficar sem lugar no próprio fluxo (não havia como desligar por ele), ou divergir entre as telas, quando cada uma guardasse a sua | escritores das três escolhas: Janela (3 chaves), Controle (`SetSlotKeysOverlay`) e Fluxos (a chave do Como rodar) gravam a mesma propriedade de `Settings`, salvam e chamam `KeysOverlayChoiceChanged`; a Janela não precisa chamar, porque as páginas só abrem sem nada rodando | Controle: a chave do macro, e com fluxo a dos fluxos, sem mexer na outra; salva; ligar e desligar com o macro rodando mostra e esconde na hora; some no autoclique; fica entre Teclas desta vaga e a nota, sem corte; o link abre a Janela no teclado. Janela: três chaves, a de macro desligada e salva, e settings antigo sem a chave fica desligado. Fluxos: a mesma chave, salva, e o link | M11, M12, M13, M14, M15, M16, M25, M26, M27 → todos caíram |
| P3 | Borda verde passageira (pela metade e fluida) | corrigido | uma marca do teclado podia ficar na tela depois que o estado que a acendeu passou: as teclas do macro ficavam verdes a rodada inteira, e o quadro congelaria se a repintura parasse antes do fim | campos de estado do `KeysArt`: `_down`, `_upAt`, `_held`, `_left/_right` e o antigo `_used`, que saiu; `grep "Animating"` · 6 acertos (o teclado sobre o jogo e a prévia param de repintar quando ele cai) · cobre os 0,85 s; tecla presa sem soltar: `Clear()` ao esconder e ao trocar de modo (já existia) | sem aperto, nenhuma borda; apertada, branca; solta, branco virando verde e verde inteiro até 0,45 s; clareando e afinando até 0,85 s; nada depois disso, e a repintura para; repetida a cada 280 ms, não perde a borda; o mouse no lado clicado; ao gravar, igual; mais grossa a 160% com escala de 150%; nos pixels, o verde só em volta da tecla solta e do lado clicado | M1, M2, M3, M4, M5 → todos caíram |
| P4 | Prévia da pílula igual à de verdade | corrigido | a prévia de uma tela podia divergir da tela real quando as medidas e as peças eram copiadas à mão | `grep "\b290\b\|\b356\b\|\b384\b\|\b218\b\|\b258\b\|\b314\b\|\b252\b"` · 2 lugares da faixa: a prévia do teclado (384×84 fixa → `StripLayout.Recording`, com 1 ou 2 vagas) e `CompactSize` (→ `StripLayout`); os valores iniciais dos botões em `BuildStrip` ficaram, porque a disposição os sobrescreve antes de aparecer; `class *Preview` · 2: `WindowPreview` (refeita) e `KeysPreview` (faixa corrigida) | a pílula da prévia e a de verdade, nas mesmas vagas, têm o mesmo tamanho, cantos, pontos, botões, tecla (F13/F15), palavras e linha do fluxo, com uma vaga, duas vagas e duas vagas com fluxo; nos pixels, parar vermelho, voltar à janela, o Rodar apagado da vaga vazia e a tecla escrita onde a pílula os tem; a prévia cresce para caber; a faixa da prévia do teclado tem o tamanho da faixa gravando, com 1 e 2 vagas | M18, M19, M20, M21, M22, M23, M24, M28 → todos caíram |
| F1 | Testes antigos | corrigido | um teste antigo podia falhar por supor a regra velha, a borda fixa e o "macro com tecla mostra", que a 3.5.20 mudou de propósito | `grep "SetUsed\|IsUsed\|MarkUsed\|\"OnPlayKey\"\|KeysArt.FadeMs\|_keysPlay"` em `tests` · 4 testes · ajustados como na seção acima | os quatro passam com a regra nova | não se aplica: ajuste de teste; as regras novas têm as mutações de P1 a P3 |

Varredura das linhas novas, com a pergunta "esta correção funciona, e ela quebrou algo?":

- **O teste da borda era estrito demais** no último milissegundo: a cor já arredonda para o cinza antes dos 0,85 s. Passou a conferir aos 0,80 s e a repintura até o fim.
- **A mesma classe na prévia do teclado:** a faixa desenhada nela tinha a medida de uma vaga só. Foi corrigida e tem teste e mutação (M23, M28).
- **Pílula de verdade sem mudança visível:** as medidas só mudaram de lugar. A comparação da prévia com a pílula e os testes da 3.5.8 e da 3.5.9 (linha do fluxo, nome que alarga) passam.
- **Código morto removido:** `RunningUsesKeys`, `RunningSteps`, `SetUsed`, `MarkUsed`, `IsUsed` e o parâmetro `dotY`, que não era usado em `FillCompactLine`.

## Distribuição

- Instalação: `C:\Users\Administrador\Desktop\MacroTouch - versões\MacroTouch 3.5.20`, versão 3.5.20.0 no `FileVersion` e no manifesto.
- Atalho: `C:\Users\Administrador\Desktop\MacroTouch.lnk`, o único do MacroTouch na Área de Trabalho, agora com destino e diretório de trabalho na 3.5.20. A cópia do atalho anterior está em `C:\tmp\mt3520\deploy`.
- Retorno seguro: o `MacroTouch.exe` dentro de `MacroTouch - versões\MacroTouch 3.5.19`, sem atalho.
- ZIP: `MacroTouch - versões\zips\MacroTouch-3.5.20.zip`, feito pelo `package.ps1`, SHA-256 `8CE0528C465E08F14FC758F1E5FD5A8D2D9573D0028AB5EE68434F500C68B4D5`. A instalação foi extraída desse ZIP e conferida com o `MacroTouch.sha256.txt`:
  - `MacroTouch.exe`: `C2C6919B0B561FB65766400DB7FD34361B86861E6E40B40DB106514C63BC6AC2`;
  - `LEIA-ME.txt`: `930599C3F6E364786ACF7981FDD37A79593432901418E321F7C44E9BDE82E389`.
- Arquivos pessoais: os 467 da 3.5.19 foram copiados e conferidos byte a byte, e os 471 arquivos da 3.5.19 continuaram iguais.
  - Registro: `C:\tmp\mt3520\deploy\desktop-copy-3.5.20.clixml`.
  - Procedimento: `C:\tmp\mt3520\deploy-3520.ps1`, que recusa rodar com o MacroTouch aberto e nunca sobrescreve.
- O settings.json copiado é o da 3.5.19, que não tem a chave nova. Na primeira abertura, "Ao rodar um macro" vem desligada, e "Ao gravar" e "Ao rodar ou ensaiar um fluxo" ficam como estavam.
- `Qual é qual.txt` atualizado; o anterior está em `C:\tmp\mt3520\deploy\Qual-e-qual.antes.txt`.

## Limites

- **Ambiente:** as provas são do Windows 10, numa área de trabalho escondida, com o desenho lido em imagens e as janelas reais do teclado criadas, mas sem um jogo por baixo. O teclado sobre o Roblox do usuário não foi visto nesta rodada, porque nenhum macro pessoal foi rodado.
- **"Fluida":** o tempo e a forma são os aprovados, e o teclado repinta a 25 quadros por segundo (o mesmo temporizador de 40 ms de antes). Se ainda parecer travado, o próximo passo é encurtar o intervalo, com mais custo enquanto um macro roda.
- **A prévia da pílula** mostra a 1ª vaga rodando e a 2ª esperando, com 12 ciclos e 00:41 de exemplo. Ela não mostra outros estados, como pausado ou gravando.
- **Captura de tela real:** as três fronteiras dela continuam como na 3.5.19. O código não mudou, e elas falham no desktop escondido.
