# MacroTouch 3.4.0 — teclas junto com os cliques (Claude, 27/09/2026)

O que o Adriner aprovou no Estudo 22 (D1 a D7, botão direito, teclado na tela, PC acordado), implementado sobre
a 3.3.5. O LEIA-ME tem a seção "NOVIDADES DA 3.4" com tudo o que muda para quem usa.

## O que entrou

- **Gravação de um jogo (D1).** Tecla de gravar com o jogo na frente escolhe o jogo; pelo botão Gravar, o primeiro
  clique só escolhe. No emulador o jogo é o BlueStacks, e o clique que o traz para a frente também não entra.
- **Teclas com os cliques (D2, D3).** Gancho de teclado de baixo nível, só com o jogo na frente. Toque abaixo de
  0,2 s vira "Tecla" (50 ms ao rodar). Segurada sem nada no meio vira "Segurar W N s"; com algo no meio vira
  "Segura W" / "Solta W". Repetição do teclado não é tecla nova, e teclas já apertadas no início não contam.
- **Não entram:** as teclas do app (as registradas), a tecla Windows e as combinações do Windows (Alt+Tab,
  Alt+Esc, Alt+F4, Ctrl+Esc). Os modificadores apertados junto delas saem também. A faixa diz qual foi.
- **O jogo saiu da frente:** as teclas seguradas acabam ali, a gravação pausa e o tempo fora não conta. O clique
  que traz o jogo de volta não entra.
- **Botão direito (D6).** Clique e segurar gravados e tocados como o esquerdo (Tela do PC). Arrastar com o direito
  não entra (a câmera fica para depois). No emulador não entra (o Android não tem o botão).
- **Arquivo.** Macro com tecla ou botão direito grava os passos em `Actions` e deixa `Steps` vazio: uma versão
  antiga abre o macro vazio, em vez de tocar tecla como clique. Macro só de cliques segue no formato de sempre.
  `Segura` sem `Solta` ganha o `Solta` no fim; `Solta` sem `Segura` sai.
- **Ao rodar (D4, D5).**
  - Com tecla segurada, a pausa fica no tempo gravado: sem velocidade, sem variação, e o trajeto a 1x.
  - Na Tela do PC, a tecla vai por scan code e só com o jogo na frente.
  - Pausa (jogo fora da frente, emulador sem resposta, pergunta do ensaio): solta as teclas e, na volta, aperta de
    novo pelo que faltava.
  - Parar solta tudo.
  - Tecla do app num macro é pulada e dita: nem o "Segura" dela nem o "Solta" vão ao dispositivo.
- **Fluxos.** Reação no meio de um "Segura" do principal solta as teclas, reage e, com "Continua de onde parou",
  segura de novo o que faltava. O cartão da reação diz as teclas do macro que ela roda.
- **Emulador.** Tecla pelo teclado do próprio Android: uma shell persistente, `exec 3>` e `print -u3` em octal.
  Funciona com o BlueStacks atrás ou minimizado, junto com os toques.
- **Editor.**
  - Linha do tempo em cima (só em macro com tecla), clicável.
  - Tampinha da tecla na lista e a barra da cor da tecla ligando "Segura" e "Solta".
  - Painel da tecla: Trocar, Tocar/Segurar, e "Segura por", que move só o "Solta".
  - Par removido junto; o "Solta" nunca sobe acima do "Segura".
  - "+ Tecla" recusa as teclas do app e a Windows, com o motivo; com Shift/Ctrl/Alt vira Segura/Solta em volta.
  - Botão esquerdo/direito no passo de clique (Tela do PC).
  - Testar manda a tecla no emulador; na Tela do PC continua desligado, como para os cliques.
- **Teclado na tela (D7).**
  - ABNT2 inteiro + mouse: tecla branca enquanto apertada, apagando em 200 ms; tempo em cima ("W 3,2 s" /
    "W 7,4 de 10,0 s" / "solta · faltam"); borda verde nas teclas do macro.
  - Aparece ao gravar e ao rodar/ensaiar um macro com tecla.
  - Fora das fotos (WDA 0x11, janela de cor-chave), sem foco nem clique.
  - Janela > TECLADO NA TELA: ligar ao gravar, ligar ao rodar, tamanho 60–160% e 6 lugares, com prévia que acende
    com as teclas.
  - Se o Windows recusar deixá-lo fora das fotos, ele não aparece ao rodar.
- **PC acordado:** `ES_CONTINUOUS | ES_SYSTEM_REQUIRED` enquanto algo roda (a tela ainda apaga); devolvido ao
  parar e ao fechar.
- **Frase da velocidade** do Estudo 22; LEIA-ME 3.4 com o texto de energia do Windows 10/11.

Uma interpretação minha, a confirmar: o teclado na tela ao **rodar** aparece só quando o macro (ou uma reação) tem
tecla. Num macro só de cliques ele não traria informação e cobriria o jogo. Ao gravar, aparece sempre (com a
opção ligada).

## Tabela de fechamento (defeitos que eu mesmo achei durante o trabalho)

| # | Achado | Status | Classe (1 frase) | Busca (comando · acertos · ação) | Teste na fronteira | Mutação (o que reverteu → quantos caíram) |
|---|---|---|---|---|---|---|
| A1 | A suíte travou depois de um grupo que falhou no meio da gravação | corrigido | uma peça que a janela principal cria (temporizador, janela própria) pode seguir agindo depois que a janela é descartada sem fechar | `grep -n "new Timer\|new System.Windows.Forms.Timer\|new KeysOverlay\|new KeyPickForm\|new KeysPreview"` nos arquivos da 3.4 · 9 acertos · 3 corrigidos, soltos agora no `Disposed` (`_recordClock`, e `_keysOverlay`, criado em 2 lugares); 4 já soltos (`_frontTimer` em `StopHooks`, o `_tick` do teclado e o da prévia no `Dispose`, `KeyPickForm` com `using`); 2 fora da classe (o `_saveTimer` da página, que já existia, e a prévia, que é um controle da página e sai com ela) | "3.4: janela descartada no meio da gravação…" (relógio parado, teclado descartado, 600 ms sem exceção) | K35 (tira os dois `Dispose`) → 1 |
| A2 | Tecla do app pulada ainda mandava o "solta" | corrigido | o motor pode mandar ao dispositivo o "solta" de uma tecla que ele não apertou, quando a tecla foi pulada | `grep -n "ReleaseKey(" src/Player*.cs` · 6 acertos (5 chamadas + a definição) · o "Solta" e o toque só soltam o que foi apertado; pausa, fim e troca de reação soltam só o que está em `held`, onde a tecla pulada nunca entra | "3.4: motor: tecla do app num macro…" (Segura/Solta de tecla do app: nada enviado); no BlueStacks ao vivo, "solta" de tecla que não desceu não gerou evento | K17 → 1; K57 → 1 |
| A3 | Shift apertado antes da tecla Windows entrava na gravação | corrigido | um modificador segurado junto de uma combinação que não entra pode entrar sozinho na gravação | `grep -n "leftOut = true" src/Recorder.cs` · 3 ramos (tecla do app, tecla Windows, combinação do Windows) · os 3 tiram os modificadores agora (faltava o da Windows) | "3.4: gravador: tecla do app, tecla Windows e Alt+Tab…" com Shift+Windows+S | K07 → 2; K56 → 1 |
| A4 | A tecla da 2ª vaga contava como tecla do app sem a 2ª vaga, sem o gerenciador de teclas | corrigido | a lista das teclas do app pode incluir uma tecla que o Windows não reservou, quando ela existe na configuração mas não está registrada | `grep -n "PlayKey2" src/MainForm.Keys.cs` · 3 acertos (`IsAppKey`, `AppKeyRoleOf`, `LiveAppKeys`) · os 3 exigem a 2ª vaga | "3.4: faixa ao gravar" (`IsAppKey` antes do gerenciador existir) | K63 (`IsAppKey`) → 1; K29 (`LiveAppKeys`) → 0: equivalente, porque com a janela aberta o registro já exclui a tecla |
| A5 | Página Janela 2 px além da margem; no editor, controles escondidos ficavam no tamanho de 100% a 125% | corrigido | um controle posicionado só quando visível fica no tamanho de 100% quando a escala muda | releitura de todo `Bounds =` nas linhas novas de `EditorForm.Keys.cs` e `SettingsPages.cs` · linha do tempo, cartões e botão do mouse agora sempre posicionados; o título da seção com a largura do cartão | os grupos que já existiam: "layout sem cortes" (100% e 125%) e "editor… escala do Windows" | o próprio defeito: os 3 grupos caíram na 1ª rodada e passaram depois |
| A6 | O LEIA-ME afirmava uma saída que ninguém testou | corrigido | texto para o usuário pode afirmar um comportamento que ninguém verificou | releitura de cada frase nova do LEIA-ME contra o código · 3 ajustes: a saída removida, o aviso "não salve numa versão antiga" acrescentado, a frase dos modificadores que A3 tornou verdadeira | não se aplica (texto) | não se aplica (texto) |
| A7 | Objeto de teste `Adb` criado sem construtor ficou sem os campos novos | corrigido | um objeto de teste criado sem construtor pode não ter os campos novos de uma classe parcial | `grep -n "GetUninitializedObject" tests/*.cs` · 3 acertos · os 3 usam o ajudante `UninitializedAdb()`, que agora preenche o cadeado e a lista das teclas | "janela principal descartada…", "ADB: porta ocupada…" e "emulador: Rodar e Gravar…" passam | não se aplica (infraestrutura de teste) |
| A8 | O teste da faixa registrava Shift+S de verdade enquanto rodava | corrigido | um teste pode prender uma tecla do jogo de quem usa o PC, quando registra atalhos globais comuns | `grep -n "new Hotkey(" tests/Keys34Tests.cs` · 3 acertos · trocados por Ctrl+Shift+F9/F10/F11 | o grupo roda com as teclas novas | não se aplica (higiene de teste) |

## Provas

- **Suíte inteira:** 287 grupos, 286 OK (`tests/evidence/3.4/suite-final.txt`). A falha foi "teclado: nada some com
  o teclado dentro", um teste de foco com o Adriner usando o PC; sozinho passou 3 de 3 (`foco-repetido-3x.txt`).
- **22 grupos novos da 3.4** (`tests/Keys34Tests.cs`): arquivo, gravador (4), motor (3), Tela do PC, emulador,
  teclado na tela (2), faixa, editor (2), página Janela, PC acordado, cartão do fluxo, janela descartada, fluxo com
  reação no meio da tecla segurada e a prévia. Relógio, processo e janela da frente são falsos nos grupos do
  gravador: nenhum grupo instala o gancho de teclado de verdade nem lê o teclado real.
- **Mutações:**
  - lote 1: 54 mutações, 52 caíram (`mutacoes-lote1.txt`). Sobreviveram duas:
    - K03, o clique que escolhe o jogo entrar: há duas guardas; tiradas as duas (K03b, lote 2), caiu;
    - K29, equivalente (ver A4).
  - lote 2: 7/7 (`mutacoes-lote2.txt`); lote 3: 1/1 (`mutacoes-lote3.txt`).
  - Toda mutação conferiu o texto mutado no arquivo antes de rodar e restaurou o arquivo byte a byte.
- **BlueStacks ao vivo** (Pie64, Android 9, janela minimizada, tela inicial; sem abrir o Roblox), com o código do
  app (`bluestacks-ao-vivo.txt`):
  - F12 e Shift desceram e subiram uma vez cada em `/dev/input/event2`;
  - Shift segurado 305 ms para 300 pedidos;
  - a "solta" de uma tecla que não desceu não gerou evento;
  - a primeira tecla da rodada leva ~0,5 s, porque abre a shell; as seguintes vão na hora.
- **Build de release:** 0 avisos.
- **IL do exe entregue = fontes:** 0 diferenças em 8.335 linhas, no zip e na pasta. O controle apareceu só em
  `Player.ExecuteKey` (`il-exe-x-fontes.txt`).

## Entrega

- `Desktop\MacroTouch - versões\MacroTouch 3.4.0`:
  - os 4 arquivos do programa;
  - os 107 arquivos de dados da 3.3.5, copiados e conferidos por SHA-256 (a 3.3.5 ficou intacta).
- Zip `MacroTouch-3.4.0.zip` na Área de Trabalho e em `zips`, SHA-256 `C2669519…`; exe `0686BC7A…` (3.4.0.0).
- Atalho novo "MacroTouch 3.4 (nova)" → 3.4.0. O antigo "MacroTouch 3.3 (nova)" virou "MacroTouch 3.3.5
  (anterior)", ainda apontando para a 3.3.5, como volta enquanto a 3.4 não passa pelo teste no jogo. Cópia do
  atalho antigo em `C:\tmp\MacroTouch-3.4-entrega`.

## Não verificado (o teste final pede o PC livre)

- Tecla de verdade no Roblox do PC: `SendInput` por scan code, W segurado com um clique no meio, e o toque de
  50 ms ser lido pelo jogo.
- O gancho de teclado de verdade gravando no Roblox (os grupos usam o gravador com entradas simuladas).
- O teclado na tela fora de uma foto de verdade da tela. Provado só que o Windows aceitou a afinidade 0x11.
  Também não foi visto: o clique atravessando ele de fato, e a aparência a 100% e em outra escala.
- Windows 11; Android 11/13 no BlueStacks; o efeito real do pedido de PC acordado (a suspensão depois de horas).
