# MacroTouch 3.5.19 — Trocar organizado por fluxo

Status: entregue localmente em 12/10/2026 pelo Claude. O atalho `MacroTouch` aponta para a 3.5.19, e a 3.5.18 ficou intacta como volta segura. Sem commit e sem publicação no GitHub, como nas rodadas anteriores.

## Pedido aprovado

O usuário relatou que o "Trocar" do Controle listava todos os macros, inclusive os gravados para fluxos, e que o macro que ele sempre deixava ali tinha ido para o fim da lista. Pediu a organização da Biblioteca: macros soltos de um lado, fluxos do outro, e o fluxo abrindo para mostrar os macros dele, que podem ser escolhidos; sem isso, o fluxo fica fechado.

Antes de codar, o Claude estudou os dados reais da 3.5.18, sem alterar nada. A lista da tela do PC tinha 27 macros mais o fluxo "Evento fogo", que usa 8 deles. A pasta não tinha `automations.catalog.json`, então nenhum macro estava classificado como "do fluxo". Uns 12 macros pareciam rascunhos de fluxos que foram para a Lixeira ou que nunca foram ligados a um fluxo. A lista do emulador tinha só um macro.

A proposta, aprovada com "pode fazer tudo isso", tinha cinco pontos:

1. a ordem segue o que entrou na vaga por último, e não a data do arquivo;
2. o › (e →/← no teclado) abre e fecha o fluxo, e o nome do fluxo continua pondo o fluxo inteiro na vaga;
3. o macro da vaga aparece em cima, mesmo que um fluxo também o use;
4. os rascunhos soltos ficam a critério do usuário (Lixeira pela Biblioteca), e o Claude não apaga nada;
5. as listas da página Fluxos agrupam do mesmo jeito, com o fluxo em edição aberto.

Não mudaram: o motor (Player, fluxo, gravação, ADB, captura, reconhecimento), os formatos de macro e de fluxo e o catálogo da Biblioteca.

## Como foi feito (sem duplicar)

- **O que é "do fluxo":** o uso real, `Flow.MacroNames()` (o principal e os macros de todas as reações e ramificações). A biblioteca de fluxos já lia cada fluxo inteiro para montar a lista; agora guarda essa lista em `FlowEntry.Macros` e a passa em `LibraryEntry.FlowMacros`. A classificação do catálogo (3.5.11) não bastava, porque nenhum macro do usuário estava classificado. A regra da 3.5.11 de não esconder macro por inferência continua valendo: agrupar não esconde, o macro fica a um clique, dentro do fluxo.
- **A lista (`MacroPicker`):** uma linha de fluxo guarda as linhas dos macros dele (`Row.Parts`, na ordem do fluxo, o principal com a marca "principal"); cada macro de dentro sabe o seu fluxo (`Row.Group`). O desenho segue a Biblioteca: › fechado, ⌄ aberto, no fim da linha; os macros de dentro num fundo próprio, ligados ao fluxo por um fio. O › tem zona própria; o resto da linha escolhe o fluxo, como antes. Um fluxo que não pode ser escolhido naquela lista (`Heading`, ou cinza) abre com qualquer clique e com Enter. → abre, ← fecha e, de um macro de dentro, volta ao fluxo. Ao abrir, a lista cresce até cinco linhas a partir da borda de onde abriu, dentro da parte visível (`Room`), e os macros do fluxo vêm à vista com ele.
- **Quem aparece em cima:** os macros que nenhum fluxo da lista usa; o macro da vaga (menos quando já está dentro do fluxo aberto, onde não se repete); e o macro que a Biblioteca manda "Também mostrar em Macros".
- **Ordem:** primeiro o que está na vaga, depois o fluxo em edição (nas listas sobre um fluxo), os macros antes dos fluxos e, dentro de cada grupo, o que entrou na vaga por último. Os nunca usados vêm depois, do arquivo mais novo para o mais velho.
- **Ordem de uso:** `Settings.RecentMacros` e `Settings.RecentFlows` são gravadas como os caminhos das vagas: dentro de Macros, nunca absolutas, lidas sem aviso e com limite de 30. `PersistSlots` anota a vaga que passou a ter outra coisa (`NoteSlotUse`). Rodar o fluxo pela página Fluxos e esperar um macro novo para um fluxo não contam, porque nos dois casos a vaga é gravada como estava. Renomear na Biblioteca ou na página Fluxos mantém o lugar; ir para a Lixeira também (Restaurar volta com ele). Um settings antigo começa pelo que as vagas e as memórias por modo guardavam. "Trazer de outra versão" leva a ordem com os nomes daqui (`RebaseRecent`).
- **Onde a lista aparece:**
  - Trocar e "Escolher da Biblioteca": os fluxos que podem ir para a vaga guardam os seus macros; os que ainda não têm principal só os guardam e dizem "fluxo sem principal". A regra única de "pode ir para a vaga" é `FlowLibrary.Choosable`.
  - Página Fluxos (macro principal, macro da reação, macro da ramificação): `ResetPickerLabels` chama `MacroField.GroupUnder`, e todos os fluxos só guardam os seus, com o fluxo em edição aberto em cima.
  - Janelas sobre um fluxo (Avançado, gravação, captura) e o Depois do Avançado: recebem o fluxo (`MacroField.FlowPath`) pelos extras do Avançado e pelos pedidos de captura.
- **Animação:** se um fluxo abre enquanto o Controle ainda desenrola a lista, a animação termina primeiro (`RowsChanging`), e só então a lista cresce.

## Decisões do Claude (podem ser revistas)

- A ordem de uso vale só no Trocar. Nas listas sobre um fluxo, continua a do arquivo mais novo, que é o que se procura ao montar um fluxo (com o fluxo em edição primeiro).
- A linha do fluxo diz "fluxo · N macros" (os desta lista) no lugar de "N reações".
- Um fluxo do outro tipo (por exemplo, um do PC na lista da vaga do emulador) não aparece, como antes.
- Na primeira abertura, a ordem começa pelas vagas e pelas memórias por modo. Assim o "macro antero" (emulador) e o "Enel-Portal" (PC) do usuário já começam em cima.

## Testes antigos ajustados ao comportamento novo

- `PickWithKeys` (FlowUiTests): ao andar com ↓ à procura de um macro, abre com → os fluxos fechados do caminho. No teste "3.5.9 Próximo passo", o "portal 2" agora fica dentro do fluxo "Fora da linha".
- `ReactionPickerLifecycleTests` (3.5.11): escolhe a primeira linha de macro, e não mais a linha 0, que agora é o fluxo em edição.

## Validação

Todas as rodadas foram no desktop privado (`tests/manual/Run-IsolatedTests.ps1`), sem macro pessoal, sem entrada no jogo e sem mover o cursor físico.

| Rodada | Resultado | Registro local (`artifacts/`, ignorado pelo Git) |
| --- | --- | --- |
| Os 10 grupos novos, 1ª vez | 10/10 | `test-isolated-20261012-195708-b96b1e74` |
| Suíte inteira, 1ª (antes dos ajustes) | 723 passam; 7 falham: as 3 de captura de tela real (iguais à base da 3.5.18), 2 da 3.5.9 (o "portal 2" agora mora num fluxo) e 2 da 3.5.11 (a linha 0 agora é o fluxo em edição); 3 SKIP | `test-isolated-20261012-200059-c58c7b95` |
| Depois dos ajustes: grupos da 3.5.19, da 3.5.9, da 3.5.11, das listas da 3.5.4 e do Trocar antigo | 29/29 | `test-isolated-20261012-201346-cac72603` |
| Os 12 grupos da 3.5.19 com o código final | 12/12 | `test-isolated-20261012-201521-9a1f00e1` |
| Mutações executadas numa cópia isolada (aplicar, conferir o texto mutado, compilar, rodar a fronteira, restaurar byte a byte) | 42 de 42 derrubaram o teste da fronteira | fora do repositório: `C:\tmp\mt3519\mutations-result.txt`, rodada de 20:24:25Z (a de 20:20:45Z não vale: o teste novo não compilava, e está anotado) |
| Fotos dos controles reais no tema do usuário (janela pequena, Controle ampliado a 1366×728, página Fluxos) | 5 imagens | `C:\tmp\mt3519\qa\trocar-20261012-195850` |
| Cópia da biblioteca real (Macros, Fluxos e settings da 3.5.18, teclas da cópia em F13–F15 e modo PC) | a lista abaixo e 2 fotos | `test-isolated-20261012-203045-0d604a52`; fotos em `C:\tmp\mt3519\real\fotos` |
| Suíte inteira final (código e testes finais) | 729 de 735 passam; falham só as 3 de captura de tela real (iguais à base); 3 SKIP (2 da câmera pausada, 1 da pílula que exige o desktop ativo) | `test-isolated-20261012-203111-0916fc8f` |

Com a cópia da biblioteca real, o Trocar da Tela do PC mostra o Enel-Portal (o da vaga) em cima, os 18 macros soltos e, no fim, "Evento fogo · fluxo · 8 macros", fechado. Aberto, o fluxo mostra inicio (principal), Colocar OFC, Posi 1 OFC, Portal 3 2, Portal 4 OFC, Portal 5 OFC, ultimo e Final! Posi. Antes eram 27 macros soltos e o fluxo no fim.

## Tabela de fechamento

Pedidos aprovados (P), extras do mesmo pedido (E) e ajustes de testes antigos (F). "Mutação" diz o que foi revertido e quantos grupos caíram, do total que o filtro rodou.

| # | Item | Status | Classe (1 frase) | Busca (comando · acertos · ação) | Teste na fronteira | Mutação (o que reverteu → quantos caíram) |
| --- | --- | --- | --- | --- | --- | --- |
| P1 | Ordem pelo que entrou na vaga | corrigido | a lista podia empurrar o macro de uso diário para baixo quando outros arquivos eram salvos depois dele (regravações para um fluxo) | `grep "PersistSlots()"` · 29 chamadas, um único lugar grava as vagas · `NoteSlotUse` ali; `grep "picker.Open\|_picker.Open"` · 6 aberturas · a ordem só no Trocar | um macro de arquivo mais novo, nunca usado, vem depois dos usados; a ordem volta ao reabrir e é gravada como as vagas | M6 sem a ordem de uso → 1 de 1; M41 Trocar sem a ordem → 1 de 1 |
| P2 | › abre e fecha; o nome escolhe | corrigido | o fluxo podia ser escolhido sem querer, ou não abrir, quando o clique, a seta e o Enter disputavam a mesma linha | `OnMouseDown`, `OnKeyDown`, `Choose`: os únicos caminhos de escolha da lista | o › abre sem escolher; o nome põe o fluxo; → abre; ← fecha e, de um macro de dentro, volta ao fluxo; Enter num macro de dentro põe só ele | M3 → 1 de 3; M4 → 2 de 4; M5 → 1 de 3 |
| P3 | Macro da vaga em cima | corrigido | o macro da vaga podia ficar escondido dentro de um fluxo, ou abaixo de outro, quando um fluxo o usa ou quando ele não é o último usado | `Organise`: o único lugar que decide o que fica em cima | o da vaga vem primeiro mesmo sem ser o último usado; o macro de fluxo na vaga fica em cima e volta para dentro depois de trocado | M7 → 2 de 6; M8 → 2 de 2 |
| P4 | Rascunhos soltos | não corrigido, por decisão | macros de fluxos que foram para a Lixeira ficam soltos, porque nenhum fluxo ativo os guarda | os 12 dos dados do usuário, listados no estudo | "fluxo na Lixeira não guarda nada": o macro dele fica solto | não se aplica: os arquivos são do usuário, e nada foi apagado |
| P5 | Página Fluxos e janelas | corrigido | as listas sobre um fluxo podiam continuar soltas quando abertas fora do Trocar | as 6 aberturas: Trocar; 3 da página (principal, reação, ramificação); `MacroField.Show` (Avançado, gravação, captura, Depois); "Seus fluxos", que só lista fluxos e fica como era | na página, este fluxo abre em cima, o outro só abre e o macro da reação não se repete; o Avançado da página, o Avançado, o Depois, a captura (pedido e barra) e a gravação recebem o fluxo | M22 a M29 e M39 → todos caíram |
| E1 | Agrupar pelo uso | corrigido | os macros de um fluxo podiam continuar soltos quando o catálogo não os marcou (todos os do usuário) | `AutomationCatalog.Annotate` (só os marcados) × `Flow.MacroNames` (o uso, já calculado ao ler o fluxo) | soltos em cima; os três do fluxo dentro dele, o principal primeiro; um de dentro vai sozinho para a vaga | M1 → 4 de 4; M2 → 1 de 1; M36 → 1 de 1 |
| E2 | Fluxo sem principal | corrigido | os macros de um fluxo em construção podiam poluir o Trocar quando o fluxo ainda não tinha principal | `FlowLibrary.Choosable`: a regra única de "pode ir para a vaga" | guarda os dois macros, diz "fluxo sem principal" e o nome só abre; um fluxo na Lixeira não guarda nada | M30 → 1 de 1; M31 → 1 de 1 |
| E3 | Fluxo que nada tem a ver com a lista | corrigido | a lista podia mostrar um fluxo de outro tipo quando ele usa o macro da outra vaga ou não tem macro do tipo dela | `Organise` e `OpenPicker` | um fluxo do PC não aparece na lista da 2ª vaga (emulador); um fluxo do emulador não aparece na lista de PC da página | M32 → 1 de 1; M42 → 1 de 1 |
| E4 | Fluxo cinza ainda abre | corrigido | os macros de um fluxo que não pode entrar podiam ficar fora de alcance quando ele fica cinza | `Stops`, `Choose`, `OnMouseDown` | na 2ª vaga, o fluxo cujo principal está na 1ª abre com o clique e com Enter, e não entra | M33 → 1 de 1; M34 → 2 de 2 |
| E5 | Crescer dentro da área | corrigido | a lista podia sair da parte visível, ou cobrir o botão, quando crescia ao abrir um fluxo | `Regrow`, `Room`: o Controle e a página dizem a sua área; as janelas usam a delas | cresce até 5 linhas; aberta em cima, cresce para cima; numa área curta, encolhe e rola; os macros vêm à vista com o fluxo; a área do Controle e a da página ficam dentro do visível | M19, M20, M21, M37, M38 → todos caíram |
| E6 | Abrir durante a animação | corrigido | a animação de abrir podia desfazer o crescimento quando um fluxo abria durante ela | `_pickerTween`, o único que anima a lista | aberto nos primeiros 170 ms, a lista termina de desenrolar e fica do tamanho certo | M35 → 1 de 1 |
| E7 | Ordem guardada | corrigido | a ordem podia apontar para fora de Macros, crescer sem limite ou perder o lugar quando o arquivo era antigo, editado à mão ou renomeado | `MakeStoredPathsPortable` e `ResolveStoredPaths` (os dos caminhos das vagas); `LibraryMoved` e `FlowMoved` (8 avisos de renomear e Lixeira) | o settings antigo começa pelas vagas; caminho fora de Macros, repetido e excesso saem sem aviso; gravada relativa; renomear macro e fluxo mantém o lugar; a Lixeira também | M12 a M17 → todos caíram |
| E8 | Só conta a vaga que mudou | corrigido | a ordem podia mudar sozinha quando o app reabre, roda um fluxo pela página ou espera um macro novo para um fluxo | `PersistSlots`: 29 chamadas, um só ponto | reabrir e salvar sem mudança não contam; a sessão do fluxo e a espera do macro novo não contam; pôr na vaga conta, para macro e para fluxo | M10, M11, M40 → todos caíram |
| E9 | Trazer de outra versão | corrigido | a ordem trazida podia apontar para outro macro de mesmo nome quando o trazido vem numerado | `CopySettings`: o único caminho do settings trazido | o numerado vem com o nome daqui; o que não veio sai sem virar falha | M18 → 1 de 1 |
| E10 | "Também mostrar em Macros" | corrigido | um macro que a Biblioteca manda mostrar em Macros podia sumir de cima quando um fluxo o usa | `Annotate` (`OriginFlowPath` e `VisibleInMacros`) | marcado: em cima e dentro; só organizado no fluxo: só dentro | M9 → 1 de 1 |
| F1 | Testes antigos | corrigido | um teste antigo podia falhar por supor a lista plana quando o macro mora num fluxo | `grep '"Choose", 0'` · 3 acertos (3.5.11) · a primeira linha de macro; `PickWithKeys` (testes da 3.5.9) · abre os fluxos do caminho | 3.5.9 Próximo passo, 3.5.9 a 125% e os dois 3.5.11 do painel voltam a passar | não se aplica: ajuste de teste; a lista que eles usam é provada por M22 a M24 |

Varredura das linhas novas, com a pergunta "esta correção funciona, e ela quebrou algo?":

- **Fluxo sem principal (E2):** os macros dele ficavam soltos no Trocar.
- **Fluxo do outro tipo (E3, M42):** um fluxo escolhível do outro tipo aparecia como linha que só abre.
- **Código morto:** duas linhas sem efeito em "Seus fluxos" foram removidas.
- **Repetição:** uma margem que repetia o padrão foi removida da caixa de macro.
- **Aviso do compilador:** `Room` virou propriedade (aviso CS1690).
- **Testes fracos:** dois testes de ordem passavam mesmo sem a regra (M6) e foram reforçados com um caso em que a ordem antiga e a nova divergem.

## Distribuição

- Instalação: `C:\Users\Administrador\Desktop\MacroTouch - versões\MacroTouch 3.5.19`, versão 3.5.19.0 no `FileVersion` e no manifesto.
- Atalho: `C:\Users\Administrador\Desktop\MacroTouch.lnk`, o único do MacroTouch na Área de Trabalho, agora com destino e diretório de trabalho na 3.5.19. A cópia do atalho anterior está em `C:\tmp\mt3519\deploy`.
- Retorno seguro: o `MacroTouch.exe` dentro de `MacroTouch - versões\MacroTouch 3.5.18`, sem atalho.
- ZIP: `MacroTouch - versões\zips\MacroTouch-3.5.19.zip`, feito pelo `package.ps1`, SHA-256 `DC8D9BBADF99ADE2C7BEC7B7EB1998F3500D84AD2C40DA34AFEAE69741D290B7`. A instalação foi extraída desse ZIP e conferida com o `MacroTouch.sha256.txt`:
  - `MacroTouch.exe`: `EB60A3CD1237CC4C1BD1138AD490774BCCA3EC73E31FD7BDAD567ED6E794B35D`;
  - `LEIA-ME.txt`: `1259D493A6CB1A2C09B5DCC25898D4FE58CE5443D3F529D46DBDF17B8D9B805A`.
- Arquivos pessoais: os 467 da 3.5.18 foram copiados e conferidos byte a byte, e os 471 arquivos da 3.5.18 continuaram iguais.
  - Registro: `C:\tmp\mt3519\deploy\desktop-copy-3.5.19.clixml`.
  - Procedimento: `C:\tmp\mt3519\deploy-3519.ps1`, que recusa rodar com o MacroTouch aberto e nunca sobrescreve.
- O settings.json copiado é o da 3.5.18. Na primeira abertura, a ordem de uso começa pelo que as vagas lembram.
- `Qual é qual.txt` atualizado; o anterior está em `C:\tmp\mt3519\deploy\Qual-e-qual.antes.txt`.

## Limites

- **Ambiente:** as provas são do Windows 10, com mensagens de teclado e mouse simuladas numa área de trabalho escondida. O mouse físico, a janela real na frente e o Windows 11 não foram ensaiados.
- **Dados reais:** a biblioteca real foi vista numa cópia; a pasta da 3.5.18 não foi alterada. O jogo não foi ensaiado. O motor não mudou, mas um fluxo real não rodou nesta rodada.
- **Ordem de uso:** começa agora. Fora o que as vagas já lembravam, os macros usados antes não têm histórico e seguem a data do arquivo até serem postos na vaga.
- **"Também mostrar em Macros":** só existe para os macros que a Biblioteca classificou, os gravados de dentro de um fluxo. Um macro antigo que um fluxo usa fica dentro do fluxo, e em cima só quando está na vaga.
- **Captura de tela real:** as três fronteiras dela continuam como na 3.5.18. O código não mudou, e elas falham no desktop escondido.
