# MacroTouch 3.5.18 — Controle ampliado com layout próprio

Status: entregue localmente em 12/10/2026 pelo Claude. O atalho `MacroTouch` aponta para a 3.5.18; a 3.5.17 ficou intacta como volta segura. Não publicada no GitHub e sem commit, a pedido do usuário (o Git fica para quando a rodada do Controle fechar).

## Escopo aprovado

O usuário aprovou o estudo visual "MacroTouch: Controle ampliado" (canvas privado, 2ª rodada, versão 13) e pediu para implementar tudo com o julgamento do Claude, analisando o código antes, sem gambiarra e sem duplicação, e corrigindo o que aparecesse. O estudo tinha cinco telas (macro de PC com o painel aberto, painel recolhido, duas vagas com o emulador, autoclique, vaga vazia) e duas opções para o painel recolhido; a implementação segue a 2b, a recomendada no estudo: o resumo "Como roda" dentro do cartão.

Pedidos explícitos da 2ª rodada, todos implementados:

1. o ícone do jogo esmaecido no fundo do cartão, como na janela pequena;
2. Rodar e os três botões embaixo, com o ícone acima deles, na linha do nome;
3. as badges numa linha só;
4. a 2ª vaga do mesmo tamanho da 1ª (metade e metade).

Não mudaram: Player, PlayerFlow, Recorder, ADB, reconhecimento de imagens, captura de tela, formatos de macros e fluxos, `settings.json` e registro de atalhos.

## Como foi feito (sem duplicar)

A janela maximizada continua sendo um arranjo dos MESMOS controles da janela pequena, como na 3.5.17; não existe segunda superfície de execução.

- `MainForm.ControlWorkspace.cs`: decide entre o layout completo (o cartão precisa de 668 px de desenho, além das margens) e a coluna da 3.5.17, que continua para áreas estreitas. No layout completo, o cartão das vagas sobe para a área rolável e ocupa a largura inteira. O miolo (cartão e o que vai embaixo dele) e o painel ficam lado a lado quando cabem (668 + 20 + 320); senão, o painel vai para baixo do miolo e abre já à vista.
- Vagas: o mesmo `SlotRow`, desenhado como cartão (`CardStyle`): nome, "Tela do PC · [logo] Roblox", estado e a tecla da vaga. "+ 2ª vaga" virou `ActionCard`, o mesmo botão, que no ampliado vira um cartão tracejado. Remover e Fechar 2ª vaga vão para dentro do cartão da vaga escolhida.
- Cartão: o mesmo `HeroCard` com os mesmos rótulos e botões, em grade. A marca do jogo é a mesma (`BuildMark`), começando mais alto (`MarkTop`). Os botões de baixo usam `TileButton.Horizontal` e dividem a largura do Rodar pelo que o texto de cada um pede ("Ver no mapa" de um fluxo é mais comprido que "Passos"). O chip diz "Segue a janela do Roblox" (ou "Só no Roblox") quando há espaço. "Gravado em" é um `ChipLabel` novo.
- "O que ele faz": a MESMA tabela do editor (`StepList`), só leitura (`ReadOnly`), com colunas esticadas (`Stretch`) e em dois blocos sem o painel (`Columns`). A roda rola a tabela e, nas pontas, a página.
- Autoclique: quatro `KvBlock`, os blocos de Detalhes. A janela vem da mesma função de Detalhes (`KvWindowOf`).
- Vaga vazia: três `ActionCard` que chamam o que já existia: a lista de Trocar, o mesmo clique de Gravar (`RecordTileClicked`) e Modo > Autoclique (o próprio controle do painel, com todas as suas regras).
- "Como roda" no cartão: `RunSummaryBox`, com os nomes e ícones das linhas do painel e as palavras do resumo da janela pequena (`SummaryParts`, que agora alimenta os dois).
- Repetições removidas: a tecla de cada vaga num só lugar (`SlotPlayKey`), "Voltar ao fluxo" (`BackToFlowShown`), os cliques de Passos e de Gravar (`StepsTileClicked`, `RecordTileClicked`) e a comparação canônica de JSON, que só o histórico de edição tinha e agora é `JsonCanon`.
- Fundo do tema: os cartões novos (vagas, escolhas da vaga vazia, tabela de passos) pintam vidro sobre o fundo como os outros cartões (`Draw.FillCard`); no editor, a tabela continua sólida.

## Decisões do Claude (podem ser revistas)

- A tabela de passos é a do editor (com DURAÇÃO e PAUSA DEPOIS), não a do desenho ("espera 0,8 s"): a mesma tabela em dois lugares, sem um segundo jeito de descrever um passo.
- Rodar continua clicável com o BlueStacks fechado, como na janela pequena (ele espera o emulador responder). O estudo sugeria desligar; seria uma regra diferente só no ampliado.
- Sem "Usadas por último" na vaga vazia: duplicaria a lista de Trocar e as regras dela. "Escolher da Biblioteca" abre essa lista.
- O título da vaga vazia é o do app ("Vaga vazia"), e a linha de explicação do cartão é a da janela pequena (`lblInfo`).
- O painel ampliado tem 320 px (o da 3.5.17), para caber ao lado do cartão em mais telas.
- Onde o cartão não tem largura para três colunas, o resumo fica na linha ⚙ embaixo dele (a da janela pequena).

## Correções encontradas no caminho

- Comparação de JSON como texto: a suíte inteira derrubou "3.5 Avançado: o mesmo Depois…" com "Esta reação mudou durante a edição; nada foi sobrescrito.", recusa falsa já registrada na 3.5.16 (a ordem das chaves do `JavaScriptSerializer` muda dentro da mesma execução). Agora `JsonCanon` compara por valor nos seis lugares que comparavam texto: Fluxos (reação), editor da reação (alterações), biblioteca de fluxos, Trazer de outra versão (macro e fluxo) e importação da câmera. O histórico de edição passou a usar a mesma função.
- `SubLine`, a linha sob o nome do cartão nas duas janelas, não media o espaço do fim de "Tela do PC · ", e o nome do jogo encostava no ponto a 125%. O cartão da vaga usa a mesma correção (`Draw.KeepTrailingSpace`).
- Detalhes mostrava a tecla da 2ª vaga para um fluxo rodando pela página Fluxos naquele canal, que responde à 1ª tecla. Agora usa `SlotPlayKey`, como o Rodar.

## Validação

Todas as rodadas foram no desktop privado (`tests/manual/Run-IsolatedTests.ps1`), sem macro pessoal, sem entrada no jogo e sem mover o cursor físico.

| Rodada | Resultado | Registro local (`artifacts/`, ignorado pelo Git) |
| --- | --- | --- |
| Suíte inteira, 1ª (antes da correção do JSON) | 712 passam; 4 falham: as 3 de captura de tela real (iguais à 3.5.17) e "3.5 Avançado…" (a recusa falsa do JSON); 3 SKIP | `test-isolated-20261012-050613-34b9a826` |
| Suíte inteira, 2ª (com tudo, menos o ajuste dos botões) | 716 de 722 passam; falham só as 3 de captura de tela real; 3 SKIP (2 da câmera pausada, 1 da pílula que exige o desktop ativo) | `test-isolated-20261012-051836-292c0e92` |
| Depois do ajuste dos botões: os 14 grupos da 3.5.18, os 11 do Controle da 3.5.17 e "3.5 Avançado…" | 26/26 | `test-isolated-20261012-053200-d29c0a0e` |
| Fotos dos controles reais a 1366×728 e a 125%, no tema do usuário (Meia-noite, destaque ciano, fundo em degradê), comparadas com o estudo | 9 imagens | fora do repositório: `C:\tmp\mt3518\qa\controle-20261012-054555` |
| Mutações executadas numa cópia isolada (aplicar, conferir o texto mutado, compilar, rodar a fronteira, restaurar byte a byte) | 20 de 21 derrubaram o teste da fronteira; M19 não (ver F2) | `C:\tmp\mt3518\mutations-result.txt` |

As três falhas de captura de tela real são as mesmas da 3.5.17 no desktop escondido; o código de captura não mudou e elas não foram repetidas no desktop ativo nesta rodada. "3.5 Avançado…" passou nas três rodadas seguintes à correção, o que não prova a correção sozinho (a falha era rara); a prova é a da função `JsonCanon`, na tabela abaixo.

## Tabela de fechamento

Pedidos (P), extras do layout (E) e correções (F). "Mutação" diz o que foi revertido e quantos grupos caíram.

| # | Item | Status | Classe (1 frase) | Busca (comando · acertos · ação) | Teste na fronteira | Mutação (o que reverteu → quantos caíram) |
| --- | --- | --- | --- | --- | --- | --- |
| P1 | Ícone do jogo no fundo do cartão ampliado | corrigido | o cartão ampliado podia perder a identidade do jogo quando o layout largo não desenhava a marca do compacto | `grep -n "Watermark\|MarkTop" src` · `HeroCard` (único que pinta a marca) e `SetWideKind` · a mesma marca nos dois layouts, só a altura muda | "cartão em grade": `MarkTop` −66 no ampliado e −46 no normal; nenhum controle no canto do ícone, com e sem o painel | M3: marca sem subir → 1 de 1 caiu |
| P2 | Rodar e os 3 botões embaixo do ícone | corrigido | os botões podiam cobrir o ícone quando ficavam no alto da coluna da direita | `LayoutHeroFull`, `LayoutHeroTilesFull` · único lugar que posiciona o cartão largo | Rodar abaixo do nome e à direita; botões deitados embaixo dele; canto livre | M2: Rodar no alto → 1 de 1 caiu |
| P3 | Estado e chips numa linha só | corrigido | as badges podiam quebrar linha quando a coluna do texto era estreita | `LayoutStatusRowFull` · "Gravado em" sai primeiro, depois o chip, nunca o estado | estado na altura do Rodar; chip e "Gravado em" no mesmo topo, à direita do estado; sem cortes a 100/125/150% | M4: "Gravado em" na 2ª linha → 1 de 1 caiu |
| P4 | 2ª vaga do mesmo tamanho da 1ª | corrigido | a 2ª vaga podia ficar menor, ou as ações das vagas sumirem, quando o cartão das vagas virava faixa sem cabeçalho | `LayoutSlotsStrip`, `RefreshSlotActions`, `SetWideKind` | metades iguais (±1 px) com uma e com duas vagas; Remover e Fechar 2ª vaga no cartão escolhido; o normal volta com linhas e cabeçalho | M1: 2ª vaga com meia largura → 1 de 1; M15: cartões no normal → 1 de 1; M17: ação no cabeçalho → 1 de 1 |
| E1 | O que ele faz (passos só leitura) | corrigido | a tabela podia virar um segundo editor, levar a página junto na roda ou esconder passos com largura sobrando | `grep -rn "StepList" src` · editor e Controle · o editor continua com uma coluna, seleção e tabela sólida | clique não escolhe nem toma o teclado; roda pela mensagem real rola a tabela e, no começo, a página; duas colunas sem o painel; larguras do editor iguais | M5 → 2 de 2; M6 → 2 de 2; M7 → 2 de 2; M8 → 1 de 1 |
| E2 | Como roda no cartão (2b) | corrigido | o painel recolhido podia não deixar caminho de volta quando o cartão não tinha o resumo | `DrawerOpener`, `SummaryInCard` · linha ⚙ quando não cabe | resumo com os nomes do painel e as palavras do resumo; "Mostrar Como rodar" reabre; a 1000 px aparece a linha ⚙ | M9: resumo nunca no cartão → 1 de 1 caiu |
| E3 | Autoclique | corrigido | a janela do autoclique podia ser dita de um jeito no cartão e de outro em Detalhes | `grep -n "Só roda no" src` · só `KvWindowOf` | os 4 quadros; janela igual a Detalhes (valor e nota); sem Regravar | M10: texto próprio → 1 de 1 caiu |
| E4 | Vaga vazia | corrigido | as três saídas podiam virar caminhos paralelos aos botões | os cartões chamam `OpenPicker`, `RecordTileClicked` e o `segWhere` | Biblioteca abre a lista dentro da vista; Autoclique passa pelo Modo; Gravar segue o Enabled do botão | M16: Autoclique sem ação → 1 de 1 caiu |
| E5 | Área estreita volta à coluna da 3.5.17 | corrigido | o layout largo podia cortar o cartão numa área sem a largura mínima | `LayoutControlWorkspace` | 760×560 a 100/125/150% e 1024×640 a 150%: título, vagas no miolo, nada do layout largo; matriz sem cortes | M12: sempre o layout largo → 1 de 1 caiu |
| E6 | Chip "Segue a janela do jogo" | corrigido | o chip podia dizer coisas diferentes do normal ao trocar de tamanho sem refazer o texto | `ShowScreenChip` (único texto do chip da tela) · `SetWideKind` refaz ao trocar | ampliado diz "Segue a janela do Roblox"; normal volta a "Roblox · L×A"; e volta de novo | M11: texto do normal no ampliado → 1 de 1 caiu |
| E7 | Painel empilhado aparece | corrigido | o painel aberto podia ficar fora da vista quando vai para baixo do miolo | `SetDrawer` (único lugar que abre e fecha) | a 125%, abrir deixa o topo do painel dentro da vista | M13: sem revelar → 1 de 1 caiu |
| E8 | Botões pelo tamanho do texto | corrigido | um texto mais longo ("Ver no mapa", "Diagnóstico") podia ser cortado quando os botões tinham terços iguais | `LayoutHeroTilesFull` (único) | fluxo na vaga: sem cortes | M21: terços iguais → 1 de 1 caiu |
| F1 | Espaço depois do "·" | corrigido | um texto montado em partes podia encostar no ponto quando a parte medida termina em espaço | `grep -n "Prefix\|WherePrefix" src` · `SubLine` e cartão da vaga · os dois usam `KeepTrailingSpace` | medida com o espaço maior que sem; fotos a 125% | M14: sem `KeepTrailingSpace` → 1 de 1 caiu |
| F2 | JSON comparado como texto | parcial | o app podia recusar uma edição ou importação válida quando a ordem das chaves mudava entre duas serializações | `grep` por `Serialize(...) ==`, `ToJson() ==`, `!= _original` e assinaturas em JSON · 6 pontos e o histórico · todos em `JsonCanon` | função: chaves trocadas ficam iguais; ordem de lista, valor e chave a mais contam. Pontos: igual e diferente | M18: sem ordenar as chaves → 1 de 1 caiu. M19: um ponto de volta ao texto → 0 de 2: a troca de ordem não se reproduz de propósito (20 tentativas com GC e busca por nome), então a fronteira nos pontos do app fica sem prova executada |
| F3 | Tecla de um fluxo rodando pela página Fluxos | parcial | Detalhes podia mostrar a tecla da 2ª vaga para um fluxo que usa a 1ª | `grep` pela expressão da tecla · 3 lugares viraram `SlotPlayKey` | vaga 1: cartão, Rodar, Detalhes e Como roda iguais. O caso do fluxo pela página Fluxos não foi exercitado | — |
| F4 | Link sobre os passos = botão do cartão | corrigido | o link podia abrir outra coisa que o botão | `StepsTileClicked` (único) | fluxo na vaga: "Ver no mapa" abre a página Fluxos | M20: link sem ação → 1 de 1 caiu |

Varredura das linhas novas, com a pergunta "esta correção funciona, e ela quebrou algo?": a revisão encontrou e corrigiu uma repetição da fórmula da tecla no cartão da vaga, a cor do "Gravar um macro" que não seguia o tema, o texto do "+ 2ª vaga" cortado a 125% (agora some quando não cabe; a dica tem o texto) e o corte de "Ver no mapa" (E8, achado pelo teste do fluxo).

## Distribuição

- Instalação: `C:\Users\Administrador\Desktop\MacroTouch - versões\MacroTouch 3.5.18`, versão 3.5.18.0 no `FileVersion` e no manifesto.
- Atalho: `C:\Users\Administrador\Desktop\MacroTouch.lnk`, o único do MacroTouch na Área de Trabalho, agora com destino e diretório de trabalho na 3.5.18 (cópia do atalho anterior em `C:\tmp\mt3518\deploy`).
- Retorno seguro: o `MacroTouch.exe` dentro de `MacroTouch - versões\MacroTouch 3.5.17`, sem atalho.
- ZIP: `MacroTouch - versões\zips\MacroTouch-3.5.18.zip`, feito pelo `package.ps1`, SHA-256 `346F19BB9E4B83A66836CB72B5E59DF4EDF206F2208C7168E336B5CC862B6617`. A instalação foi extraída desse ZIP: `MacroTouch.exe` `D383A044745971DA2C6A6D28BF57748676709762A1C2CFFA9A9D7452E81B3678`, `LEIA-ME.txt` `057E7492B405C1BCE169E52B8B7917B09FBDF1620FC47F54F425BD4100319142`, conferidos com o `MacroTouch.sha256.txt`.
- Os 467 arquivos pessoais da 3.5.17 foram copiados e conferidos byte a byte; os 471 arquivos da 3.5.17 continuaram iguais. Registro: `C:\tmp\mt3518\deploy\desktop-copy-3.5.18.clixml`; procedimento: `C:\tmp\mt3518\deploy-3518.ps1` (recusa rodar com o MacroTouch aberto e nunca sobrescreve).
- `Qual é qual.txt` atualizado; o anterior está em `C:\tmp\mt3518\deploy`.

## Limites

- Jogo real, Windows 11 físico e telas reais de 125% e 150% não foram ensaiados; o DPI foi simulado e as fotos são dos controles reais numa janela de ensaio.
- O passo que está rodando não acende na tabela: o motor não informa o passo (não foi mudado).
- F2 e F3 ficam parciais, como dito na tabela.
- O código de captura não mudou; as três fronteiras de captura real não foram repetidas no desktop ativo nesta rodada.
