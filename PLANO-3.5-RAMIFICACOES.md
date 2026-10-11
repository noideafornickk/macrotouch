# MacroTouch 3.5: ramificações no fluxo ("passa para outro macro")

27/09/2026 · Claude · plano para revisão do Adriner e do Codex, **antes de qualquer código**. Nada foi implementado. As referências `arquivo:linha` são da 3.4.5.

**Versão 2.1** (28/09): o Adriner aprovou a fatia 3 como proposta: gravar pela tela normal e voltar ao fluxo (seção 4). **Versão 2** (27/09 ~20h30): responde à primeira revisão do Codex (~20h05). Os 5 pontos e as 2 notas se confirmaram no código, e a seção 12 traz a conferência de cada um. Resumo do que mudou:
- **Teclas:** a troca de nó passa a soltar as teclas de forma explícita e conferida.
- **"Só olhar":** vira um tipo próprio de nó; um macro que sumiu não se confunde mais com ele.
- **Arquivo quebrado:** é recusado, e nunca consertado em silêncio.
- **Trava:** nova regra ao entrar num nó; e a global não é olhada dentro da ramificação que ela mesma abriu.
- **Macro do nó:** dá para criar e editar sem sair do fluxo.
- **Ensaio e gravação:** passam a saber em que nó o fluxo está.
- **Formato:** um leitor e um escritor únicos, e o limite de profundidade provado com teste.

## 1. O que muda para quem usa

Hoje o fluxo tem um macro principal que repete e reações que o interrompem: cada uma age uma vez e devolve o controle. Com esta mudança, uma reação pode **passar para outro macro**. Aí o fluxo sai do principal e esse outro macro passa a repetir. Enquanto isso, o fluxo olha só as reações dele (mais as que valem no fluxo todo), até uma delas mandar voltar, ir para outro macro ou parar. Tudo acontece no mesmo fluxo e no mesmo mapa, que cresce para a direita.

O exemplo do Adriner é um farm em que um chefão aparece a cada 25 fases:

```
Em todo o fluxo
  Desconectou → clica "Reconectar" → ▶ Reconectando (só olhar)
                                      └─ 1 Tela inicial → clica "Jogar" → ↩ volta ao Enel-Portal

Enel-Portal (principal, repete)
 ├─ 1 Tela do chefão → clica "Entrar" → ▶ Luta do boss (repete)
 │                                      ├─ 1 Boss derrotado → clica "Próxima fase" → ↩ volta ao Enel-Portal
 │                                      └─ 2 Derrota → clica "Tentar de novo" → recomeça a Luta do boss
 ├─ 2 Recompensa → clica "Pegar" → continua o Enel-Portal
 └─ 3 Sem energia → para o fluxo
```

## 2. Decisões

**Tomadas com o Adriner (27/09):**
1. **Um fluxo só.** O outro macro aparece à frente da reação, desenhado como o principal, e as reações dele saem para a direita. Nada de fluxo dentro de fluxo.
2. **O que é olhado.** Enquanto um macro de ramificação roda, o fluxo olha só as reações dele, mais as marcadas "vale no fluxo todo" (por exemplo, "desconectou").
3. **A volta.** Fica numa etiqueta "↩ <macro>" no fim da linha, sem nenhuma seta cruzando o mapa, e é sempre do começo.
4. **O "Depois" diz o que acontece, com o nome do macro:** "Continua o Enel-Portal", "Recomeça o Enel-Portal", "Passa para outro macro ▶", "Volta ao Enel-Portal ↩", "Para o fluxo". Isso resolve o "Do começo" de hoje, que não diz do começo de quê.
5. **"Só olhar".** Um nó sem macro fica disponível como opção. O fluxo olha a tela de tempos em tempos, não sem parar (seção 3, "Cadência"). Entre uma olhada e a tela seguinte, o macro de um nó continua agindo. Se isso fizer mal no jogo (por exemplo, nos segundos entre matar o boss e aparecer a tela de fim), uma reação passa para um nó "Só olhar".
6. **Sem limite prático de níveis.** O zoom desce além dos 60% de hoje.
7. **"Rodar um macro" continua** no "Faz", para ações rápidas que rodam uma vez e voltam (por exemplo, vender itens). "Passar para outro macro" é para um modo que repete até uma tela dizer que acabou.

**Aprovado pelo Adriner em 28/09 (recomendação do Codex e minha):**

8. **Criar e editar o macro sem sair do fluxo.** Vale para o macro de um nó e para o de "Rodar um macro". É a pergunta original do Adriner, sobre como montar e editar o macro de uma reação. "Gravar um novo" usa a tela de gravação normal e volta ao fluxo (seção 4, "Criar e editar o macro").

**Decisões minhas, que podem ser contestadas:**
- as globais são olhadas antes das reações do nó;
- uma global não é olhada dentro da ramificação que ela mesma abriu (seção 3);
- a volta pode ir a qualquer macro do caminho de volta (o padrão é o principal);
- mudar o "Depois" de uma reação com ramificação pede confirmação e apaga a ramificação;
- o fluxo olha no máximo 12 reações de cada vez;
- um fluxo com ramificação fica ilegível para a 3.4.x;
- um arquivo com a estrutura quebrada é recusado, nunca consertado em silêncio.

## 3. Regras exatas

**Termos:**
- **Nó**: um macro que repete enquanto o fluxo está nele, ou um nó "Só olhar". O principal é o primeiro nó.
- **Reação do nó**: uma reação que pertence a um nó.
- **Reação global**: vale no fluxo todo e fica no grupo "Em todo o fluxo" do principal.
- **Nó atual**: aquele em que o fluxo está agora.
- **Ramificação de uma reação**: o nó para onde ela leva e tudo o que sai dele.

| Regra | Como fica |
|---|---|
| O que é olhado | A cada olhada, as globais, na ordem delas, e depois as do nó atual, na ordem delas. A primeira achada vence, como hoje. |
| Global na própria ramificação | Uma global não é olhada enquanto o fluxo está na ramificação dela. Sem essa regra, "Desconectou" com a tela parada reiniciaria "Reconectando" a cada 10 s. |
| Cadência | A tela é olhada de tempos em tempos, como hoje: a cada 300 ms no PC e 900 ms no emulador. Quando a última olhada demorou, o intervalo passa a ser o dobro dela, até 5 s (`MainForm.FlowRun.cs:67`, `PlayerFlow.cs:291,331`). |
| Interrupção | Como hoje (decisão do Estudo 16): durante a resposta de uma reação, só as reações acima dela interrompem, na ordem "globais, depois as do nó". |
| Continua o X | Quem foi interrompido segue do ponto em que parou: o macro do nó ou a resposta de outra reação. |
| Recomeça o X | Descarta o que foi interrompido; o macro do nó atual recomeça do primeiro passo. |
| Passa para Y ▶ | Descarta o que foi interrompido. Y vira o nó atual: o macro dele começa do primeiro passo e repete (ou nada roda, se Y for "Só olhar"). O fluxo passa a olhar as globais e as reações de Y. |
| Volta ao Z ↩ | Z é um macro do caminho de volta: o principal ou um nó intermediário. Descarta tudo; Z vira o nó atual e começa do primeiro passo. |
| Para o fluxo | Como hoje. |
| "Depois" das globais | Continua o que estava rodando · Volta ao principal ↩ · Passa para Y ▶ · Para o fluxo. Não há "Recomeça", porque seria ambíguo: recomeçar qual macro? |
| Só olhar | É um **tipo** de nó, escolhido de propósito: nada roda, e o fluxo só olha as reações dele e as globais. O motor já tem esse caminho (`PlayerFlow.cs:336-343`). Um nó de macro cujo macro sumiu **não** vira "Só olhar" (seção 5). |
| Teclas seguradas | Toda troca de nó ("passa para", "volta") e todo "recomeça" soltam, **antes de descartar**, as teclas de tudo o que é descartado, e conferem a soltura. Se uma tecla não soltar, a rodada para, com o motivo, como já acontece no fim de uma rodada (`Player.cs:2078`). Hoje só o topo novo solta as teclas do anterior (`PlayerFlow.cs:346`); num nó "Só olhar" não há topo novo, e a tecla ficaria apertada até o fim da rodada. |
| Trava (rearme) | Por reação, como hoje: depois de agir, ela só dispara de novo quando a imagem some, ou 10 s depois se a imagem não sumir (`PlayerFlow.cs:655-661`). **Novo: ao entrar num nó** ("passa para" ou "volta"), as reações dele que estavam travadas recomeçam os 10 s na entrada. Assim, voltar ao principal com a tela do chefão ainda à vista não a faz disparar na primeira olhada, nem quando a volta vem 30 s depois. Se a imagem continuar lá 10 s depois da volta, ela dispara (a tentativa de novo de hoje). |
| Repetir por tempo | Vale para a rodada inteira, em qualquer nó. O fluxo tem só "sem parar" e "por tempo" (`Flow.cs:24`); não existe "parar depois de N ciclos". |
| Ciclos | Só para exibir: contam as voltas do principal, como hoje. A linha de status passa a dizer em que nó o fluxo está ("na Luta do boss"). |
| Ensaio "o principal joga" | As trocas acontecem de verdade. |
| Ensaio "Eu jogo" | **Nada é enviado ao jogo, em nenhum nó:** nenhum macro é empilhado, nenhum clique e nenhuma tecla. Depois de "Certo, é esta", o fluxo segue a troca e passa a olhar as reações do nó certo. Hoje, nesse modo, a reação nem chega ao "Depois" (`PlayerFlow.cs:693-698`); isso muda. Depois de "Não é isso", o fluxo não troca de nó. |
| Gravar uma rodada | "O principal joga": o fluxo roda com as trocas e fotografa. "Você joga": nada muda. |

## 4. Tela

### Mapa ("O fluxo")
- **Largura:** o mapa cresce para a direita, e cada nível vira mais uma coluna (nó, reações, etiquetas). Hoje a largura é fixa em 760 (`FlowMap.cs:46`); passa a variar.
- **O nó** é desenhado como o principal: nome, "macro · N passos" e "repete até sair" ("repete até parar", no principal). Um nó "Só olhar" diz "só olha, nada roda".
- **A linha da reação** que passa para outro macro não termina numa etiqueta: uma seta a liga ao nó à frente.
- **A volta** é a etiqueta "↩ Enel-Portal". Nenhuma linha volta para a esquerda.
- **As globais** ficam num grupo no alto, "Em todo o fluxo", antes das reações do principal, porque são olhadas primeiro.
- **Números:** cada nó tem os seus (1, 2, 3...). ↑ e ↓ movem uma reação dentro do próprio nó, ou dentro do grupo global.
- **"+ Nova reação"** no pé de cada nó.
- **Zoom manual:** desce até 20%. Hoje para em 60% (`FlowMap.cs:50`), embora o "Ajustar" já desça até 20% (`FlowMap.cs:99`).
- **Desempenho:** o mapa desenha só o que está à vista, para um fluxo grande não deixá-lo lento.
- **Teclado:** ↑ e ↓ andam na ordem da tela, passando pelos nós.
- **Nó com problema** (macro que sumiu, "falta escolher o macro") é marcado no mapa como qualquer reação incompleta.

### Cartão da reação
- **"Depois" vira uma caixa de escolha:** o seletor de 3 opções não comporta 4 ou 5 com nomes. As opções dependem de onde a reação mora: no principal, numa ramificação ou no grupo global.
- **Escolher "Passa para outro macro ▶"** abre a lista de macros (a mesma do "Rodar um macro", só do mesmo tipo), com "Só olhar (nenhum macro)" e "Gravar um macro novo" no alto. O nó aparece no mapa na hora.
- **Mudar o "Depois" de uma reação que tem ramificação** pede confirmação, porque o macro e as reações dele saem do fluxo: "A Luta do boss e as 2 reações dela saem do fluxo."
- **A frase** diz tudo: "Clica no ponto marcado e passa para a Luta do boss, que repete até uma reação dela tirar o fluxo de lá."
- **O título** mostra o caminho: "Enel-Portal › Luta do boss · Reação 1".
- **Com "Faz = Rodar um macro":** ao lado do macro escolhido ficam "Editar passos" e "Gravar um novo" (ver "Criar e editar o macro").

### Cartão do nó (clicar no macro no mapa)
- Mostra o nome do macro, os passos e "repete até uma reação tirar o fluxo daqui".
- Ações: "Trocar" (a lista de macros), "Editar passos", "Gravar um novo", "Só olhar", "Nova reação para este macro" e "Remover a ramificação" (pede confirmação).
- Se nenhuma reação tira o fluxo dali, avisa: "o fluxo fica na Luta do boss até parar".

### Criar e editar o macro (nó e "Rodar um macro")
Hoje criar e editar um macro só funcionam pela vaga: o novo macro nasce na vaga (`NewMacro`, `MainForm.cs:955`), e o editor abre o macro da vaga selecionada (`OpenEditor`, `MainForm.cs:4391`, que usa `Sel` em `:4403-4405`). A proposta:
- **"Editar passos"** abre o editor sobre o **arquivo** do macro do nó (ou da reação), não sobre a vaga. O mesmo editor de hoje fica, com "Editar na tela" usando a janela do jogo do principal. Ao salvar, se o macro é usado noutro lugar (outros fluxos ou vagas), vale a pergunta que já existe (`AskSharedSave`, `MainForm.Flows.cs:342-367`):
  - "Salvar nos dois": o arquivo muda para todos;
  - "Salvar como cópia": um arquivo novo, e só este nó (ou reação) passa a apontar para ele.
  - Ao fechar, a página volta ao mesmo nó.
- **"Gravar um novo"** usa a gravação que já existe, na janela principal. O app põe um macro vazio do tipo do fluxo na vaga selecionada (como o `NewMacro` faz), e a pessoa grava e dá o nome. Ao salvar, o macro novo passa a ser o do nó (ou da reação), a vaga volta ao que tinha antes e o app volta à página Fluxos, no mesmo nó. Se a pessoa desistir, nada muda no fluxo, e a vaga também volta ao que tinha.
- **Criar o macro a partir das fotos da rodada fica fora:** as fotos não guardam as teclas nem os cliques.
- **Decidido com o Adriner (28/09):** a gravação acontece na tela de gravação normal, a da janela principal, e volta ao fluxo. Nada de tela nova. Para ficar claro que é para o fluxo:
  - **antes de gravar:** a linha de informação diz "Macro novo para o fluxo <fluxo>, <reação ou ramificação>. Aperte Gravar (<tecla>)." (hoje o `NewMacro` diz só "Aperte Gravar", `MainForm.cs:967`). Um botão "Voltar ao fluxo" desiste;
  - **o nome sugerido** vem do fluxo e da reação ("<fluxo> - <reação>"), e a pessoa pode trocar;
  - **depois de salvar**, a página Fluxos abre no mesmo nó, com a frase "<macro> gravado e ligado a esta ramificação. Ele também fica na Biblioteca.";
  - **conferência ao ligar:** o macro novo passa pelas mesmas regras da rodada (mesmo tipo do principal; no PC, o mesmo jogo, preso à área; `MainForm.FlowRun.cs:373-416`). Se não passar (gravado noutro jogo, por exemplo), a página diz o motivo, o macro fica na Biblioteca e o nó continua sem macro.
- **O macro criado no fluxo é um macro comum da Biblioteca.** Pode ser usado numa vaga ou noutro fluxo, como qualquer outro, porque o fluxo aponta para o macro e não o copia (decisão de 24/09). A Biblioteca já avisa antes de mandar para a Lixeira um macro usado por fluxo (`OtherPages.cs:289-297`), e, com os nós incluídos no `UsersOf`, o aviso passa a valer também para o macro de uma ramificação.

### Avançado da reação
- O mesmo "Depois".
- O interruptor "Vale no fluxo todo": ligado, a reação vai para o grupo global e sai do nó; desligado, volta para o principal.
- A troca é recusada se algum nó passar a olhar mais de 12 reações.

### Outros lugares que mudam
- **Etiquetas do mapa** (`FlowsPage.cs:1134-1137`), a **frase do cartão** (`ReactionCard.SayFor`) e a **linha de informação com o registro do dia** (`MainForm.cs:1716`): "… · passa para a Luta do boss", "… · volta ao Enel-Portal".
- **Ensaio:** as frases do "Certo, pode fazer" (`MainForm.Rehearsal.cs:546-564`) e as fichas da pilha (`:283`) passam a dizer o nó atual.
- **"Testar as reações na gravação"** (`RecordingViewer.cs:720-735`): testa as reações de todos os nós, agrupadas por nó. Hoje ele acusa "aparece junto com …; a de cima vence" entre quaisquer duas reações da lista (`:794-800`). Passa a acusar só entre reações olhadas juntas: as do mesmo nó e as globais que valem nele.
- **"Nova reação na gravação"** põe a reação no nó escolhido na página. Hoje a gravação só procura e acrescenta na lista de cima (`RecordingViewer.cs:680-690`).
- **"Nova reação no jogo"** (cabeçalho) põe a reação no nó escolhido.
- **O cabeçalho da página** ("5 reações") conta todas as reações.

## 5. Arquivo do fluxo

**A árvore fica aninhada no JSON:**
- `Reaction.Next = { Id, Kind, Macro, Reactions: [...] }` para "Passa para", com `Kind` = "macro" ou "watch" ("Só olhar"). O tipo é explícito: um `Macro` vazio **nunca** quer dizer "Só olhar".
- `Reaction.BackTo`: o Id do nó da volta ("" = o principal).
- `Reaction.Everywhere`: só nas reações do principal, porque é lá que o grupo global mora.
- `Then` ganha dois valores, "switch" e "back".

Por que aninhada: a forma do JSON já garante que é uma árvore, sem nó órfão nem ciclo, e a tela também é uma árvore.

**Profundidade:** o serializador tem `RecursionLimit = 100` (`Flow.cs:207`), contado em níveis de objetos e listas. A conta do pior caso fica perto de 64 níveis, abaixo de 100:
- o objeto do fluxo e a lista de reações do principal (2);
- 3 por nível da árvore (reação, `Next`, lista de reações), vezes 20 níveis (60);
- a lista de imagens e a imagem, na reação mais funda (2).

Isso não é suposto: é provado com teste exato (seção 9).

**Estrutura quebrada é recusada, nunca consertada.** O app nunca grava estes casos; eles só vêm de arquivo danificado ou editado à mão. Nesses casos o arquivo é tratado como danificado ("fluxo danificado: <motivo>"): não abre para rodar, e nada é reescrito. É a mesma regra que a importação de pacote já usa para dados inválidos (`FlowLibrary.cs:506-507`). Os casos:
- mais de 20 níveis;
- `BackTo` que não é um nó do caminho de volta;
- Id de nó repetido;
- `Next` numa reação que não é "switch", ou "switch" sem `Next`;
- `Kind` desconhecido;
- `Everywhere` fora do principal;
- mais de 60 nós ou mais de 200 reações.

Os ajustes pequenos que o `Sanitized()` já faz hoje (tamanho de texto, limites de imagem e de clique, `Flow.cs:50-76`) continuam como estão.

**Macro que falta não é "Só olhar":**
- **Nó de macro cujo arquivo foi apagado:** mantém o nome. A página marca "o <macro> não está na Biblioteca" e a rodada recusa começar, como hoje acontece com o macro de uma reação que sumiu (`MainForm.FlowRun.cs:378`).
- **Macro que não veio numa importação** (pacote ou outra versão): vem vazio e avisado, como hoje com o macro de uma reação (`FlowLibrary.cs:552-561`, `Importer.cs:383-388`). O nó continua de macro, "falta escolher o macro", e a rodada recusa até alguém escolher.
- **Macro renomeado:** a referência acompanha.

**Um leitor e um escritor únicos.** Hoje o fluxo é escrito e lido por caminhos diferentes:
- `Save` serializa por conta própria (`Flow.cs:152`), e `ToJson` também (`:203`);
- a exportação guarda o `ToJson` dentro do pacote (`FlowLibrary.cs:461`);
- a troca de nome de um macro reescreve os fluxos com `ToJson` (`:388`);
- a importação desserializa direto, sem passar pelo `FromJson` (`:535`);
- o "Trazer de outra versão" lê com `Load` e grava com `Save` (`Importer.cs:371,414,428`).

Tudo isso passa por **um** escritor e **um** leitor, que aplicam a regra de compatibilidade abaixo e a validação da estrutura.

**Compatibilidade para trás:** a 3.4.x leria um fluxo com ramificações como se fosse simples. Ela ignora os campos novos e troca "switch" por "continue" (`Flow.cs:369`). Rodaria errado, sem avisar, e o "Trazer de outra versão" de uma 3.4 copiaria o fluxo assim.

A proposta: um fluxo **sem** ramificação e sem global continua gravado como hoje. Um fluxo **com** ramificação grava as reações do principal sob outra chave, que a 3.4 não reconhece (ela exige "Reactions", `Flow.cs:198`). Assim a 3.4 diz "fluxo ilegível" em vez de rodar errado. A 3.5 lê os dois formatos.

**Todo lugar que hoje olha `Reactions` passa a percorrer a árvore:**
- `MacroNames`, `Uses`, `Retarget` e `RetargetAll` (`Flow.cs:85-129`) e as contagens (`:140-144`);
- a importação de pacote, que alinha as reações pela posição (`FlowLibrary.cs:544-561`);
- o "Trazer de outra versão" (`Importer.cs:383-388`);
- a montagem da rodada, o ensaio, a gravação e a página.

**Selo "conferida no ensaio"** (`Flow.cs:310-322`): hoje ele cobre imagem, onde procurar, tolerância, o "Faz" e os cliques, mas não o "Depois". Passa a cobrir também o destino ("passa para" com o tipo e o macro do nó; "volta" com o nó de volta) e o "Vale no fluxo todo". Esses campos só entram na assinatura quando saem do comportamento da 3.4 (switch, back, global). Assim, os selos dos fluxos de hoje continuam valendo.

## 6. Limites

- **12 de cada vez:** o fluxo olha no máximo 12 reações de cada vez (as globais mais as do nó). O custo de cada olhada fica o mesmo de hoje (`Flow.cs:17`). Na tela, o "+" de um nó cheio avisa, e ligar "Vale no fluxo todo" é recusado se algum nó passar de 12.
- **Teto contra arquivo absurdo ou editado à mão:** 20 níveis, 60 nós, 200 reações e os 24 MB de hoje. Passou disso, o arquivo é tratado como danificado (seção 5). Ninguém chega nisso usando o app.

## 7. Motor

- **`FlowRun`:** além da lista de reações, ganha um nó raiz, `FlowRunNode { Id, Kind, Name, Steps, Input, Speed, Reactions, Parent }`, e a lista das globais, cada uma com a sua ramificação.
- **`FlowLoop`:** guarda o nó atual. A lista olhada é "globais que não abriram a ramificação atual + reações do nó atual", e o `TopLimit` e os índices passam a valer nessa lista (`PlayerFlow.cs:614-621,643-662`).
- **Trava:** a memória (`FlowMemory`) passa a ser por reação da árvore toda, com um índice dado ao montar a rodada. Não depende mais da posição na lista olhada. Ao entrar num nó, as reações travadas dele recomeçam os 10 s (seção 3).
- **Troca de nó:** um único passo, usado por "switch", "back" e "restart":
  1. solta e confere as teclas de tudo o que é descartado; se falhar, a rodada para;
  2. descarta a pilha;
  3. troca o nó atual e recomeça a trava das reações dele;
  4. empilha o macro do nó do começo, ou nada, se o nó for "Só olhar".

  Esse passo sai do `ApplyThen` (`PlayerFlow.cs:731-741`), que ganha "switch" e "back".
- **O modo "Eu jogo"** (`run.Main == null`) nunca empilha nada. Depois de "viu" confirmado, ele só troca o nó atual (itens 3 e 4 da troca, sem empilhar).
- **Eventos:** `FlowStack`, `FlowLooked` e `FlowActed` passam a dizer o nó atual, para o ensaio, o status e o registro.
- **Montagem da rodada** (`MainForm.FlowRun.cs:53-61,150-158,257-265`):
  - percorre a árvore;
  - valida o macro de cada nó como hoje valida o macro de uma reação (`MainForm.FlowRun.cs:373-416`): mesmo jogo, preso à área, janela no mesmo formato; no emulador, mesma resolução; nunca autoclique;
  - **recusa** a rodada se um nó de macro está sem macro ou com um macro que sumiu. Uma ramificação quebrada mudaria o caminho do fluxo inteiro, então não pode ser só deixada de fora;
  - deixa de fora as **reações** desligadas ou incompletas, como hoje, contando na árvore toda.
- **Ciclos:** só o quadro do principal soma ciclos. Hoje soma qualquer quadro que não é resposta de reação (`PlayerFlow.cs:363-365`), e com os nós isso incluiria os macros deles.

## 8. Fatias

1. Formato (leitor e escritor únicos, validação da estrutura, compatibilidade) e motor, sem tela, com os testes deles.
2. Mapa e página: nós, cartões, "Depois", globais, zoom.
3. Criar e editar o macro sem sair do fluxo: editor sobre o arquivo, "Gravar um novo" com volta, a pergunta de macro compartilhado.
4. Ensaio, gravação, textos e resumo.
5. Entrega da 3.5.0: suíte, mutações, IL e instalação numa pasta nova, como nas versões anteriores.

Ao fim de cada fatia, um resumo no formato de sempre para o Codex revisar.

## 9. Provas (fronteira e mutação de cada regra)

**Motor:**
- **Só o nó atual é olhado:** na Luta do boss, a imagem de uma reação do principal na tela não dispara. Sonda positiva: a mesma imagem dispara no principal. Mutação: olhar a árvore toda.
- **Globais em todo nó, e primeiro:** a global dispara na Luta do boss. Com a global e uma reação do nó na tela ao mesmo tempo, vence a global. Mutações: olhar as globais só no principal; olhar as globais depois das do nó.
- **Global fora da própria ramificação:** "Desconectou" com a tela parada não reinicia "Reconectando" em 30 s. Sonda positiva: ela dispara no principal. Mutação: olhar a global dentro da ramificação dela.
- **Passa para:** depois da resposta, o macro do nó roda do primeiro passo e repete (2 ciclos), sem que o principal rode um passo sequer. Mutação: não descartar a pilha.
- **Volta:** vai para o nó escolhido, do começo. Mutações: voltar "de onde parou"; voltar sempre ao principal.
- **Teclas:**
  - W segurado pelo principal, reação sem clique, "passa para Só olhar": W é solto antes de o fluxo começar a só olhar (a entrada simulada registra a soltura);
  - o mesmo com "volta" e com "recomeça";
  - uma soltura que falha para a rodada, com o motivo.

  Mutação: tirar a soltura explícita (deixar só o topo novo soltar).
- **Só olhar:** nenhum passo roda, e as reações do nó disparam.
- **Trava ao entrar:** o fluxo volta ao principal 5 s e 30 s depois do disparo, com a tela do chefão à vista. Nos dois casos, ela não dispara antes de sumir ou antes de 10 s da volta, e dispara se ainda estiver lá depois disso. Mutação: contar os 10 s do disparo.
- **Ensaio "Eu jogo":** atravessando 3 nós, 0 cliques e 0 teclas. Depois de "Certo, é esta", o fluxo passa a olhar as reações do nó; depois de "Não é isso", não troca. Mutações: empilhar o macro do nó nesse modo; não trocar de nó nesse modo.
- **Recusa:** um nó de macro sem macro, ou com um macro que sumiu, recusa a rodada, com o motivo. Mutação: deixar a ramificação de fora e rodar.
- **Ciclos:** só o principal conta.

**Arquivo:**
- Os fluxos da 3.4.5 abrem iguais (arquivos de referência), e os selos deles continuam valendo.
- Uma árvore de 3 níveis vai e volta do disco igual.
- **Profundidade exata:** 20 níveis, com imagens na reação mais funda, vão e voltam. O 21º faz o arquivo ser recusado como danificado. Mutação: limite do plano em 40, que passa do serializador.
- **Estrutura quebrada:** `BackTo` fora do caminho, id de nó repetido, `Kind` desconhecido e mais de 60 nós fazem o arquivo ser recusado, com os bytes do arquivo intactos. Mutação: reapontar `BackTo` ao principal em vez de recusar.
- **Macro que sumiu:** apagar o macro de um nó não o transforma em "Só olhar"; a página avisa. Mutação: tratar `Macro` vazio como "watch".
- **Leitor e escritor únicos:** em cada caminho (salvar, exportar, trocar o nome de um macro, importar pacote, trazer de outra versão), um fluxo com ramificação sai sem a chave "Reactions" e volta igual; um simples sai com ela. Mutação: um caminho escrevendo pelo serializador direto.
- **Selo:** mudar o destino ou o "Vale no fluxo todo" apaga o selo. Mudar entre "continua", "recomeça" e "para" não apaga, como hoje. Mutação: assinatura sem o destino.
- Renomear, apagar, importar e trazer de outra versão alcançam os nós. Mutação por ponto, por exemplo `Retarget` sem descer na árvore.

**Tela:**
- As colunas não se sobrepõem (checagem de cortes).
- O nó é desenhado como o principal, e o nó "Só olhar" diz que só olha.
- A etiqueta de volta aparece no fim da linha, e o grupo global vem primeiro.
- O zoom desce até 20%, e o "Ajustar" enquadra 3 níveis.
- "Passa para outro macro", escolhido **com o mouse**, abre a lista e cria o nó (a lição da 3.4.5: testar pelo caminho do mouse, não só pelo índice).
- Mudar o "Depois" de uma reação com ramificação pede confirmação.
- Subir e descer ficam dentro do nó.
- **"Testar as reações na gravação":**
  - fotos com "Recompensa" (principal) e "Boss derrotado" (Luta do boss) juntas não acusam conflito;
  - duas reações do mesmo nó acusam;
  - uma global e uma do nó acusam.

  Mutação: comparar a lista toda.
- **Editar e gravar pelo nó:**
  - editar passos salva no arquivo do nó e volta ao nó;
  - um macro usado noutro fluxo pergunta "nos dois / como cópia";
  - a cópia passa a ser o macro só deste nó;
  - gravar um novo liga o macro ao nó, e a vaga volta ao que tinha;
  - desistir não muda o fluxo nem a vaga.

  Mutações: o editor abrindo a vaga em vez do arquivo; a cópia sem religar o nó.

Todas as mutações são executadas, e o fechamento traz a tabela R1–R3.

## 10. Fora desta versão

- **Reação que vale só em alguns macros:** fica "um nó ou todos". Quem precisar duplica a reação.
- **Voltar para um macro de outro galho:** a volta só vai aos macros do caminho de volta.
- **"Recomeça" nas globais.**
- **"Se nada acontecer em N minutos".**
- **Fluxo dentro de fluxo.**
- **Criar o macro a partir das fotos da rodada:** as fotos não guardam teclas nem cliques.

## 11. O que o Codex deve olhar nesta volta

1. **A troca de nó como passo único** (soltar e conferir, descartar, trocar, recomeçar a trava, empilhar), e se "restart" deve usar o mesmo passo.
2. **A trava ao entrar num nó** e a global fora da própria ramificação: fecham os casos de disparo repetido na mesma tela?
3. **Recusar em vez de consertar:** a lista de casos da seção 5 está completa? E a diferença entre nó quebrado (a rodada recusa) e reação incompleta (fica de fora, como hoje) faz sentido?
4. **O leitor e escritor únicos:** falta algum caminho?
5. **O selo:** cobrir destino e escopo só quando saem do comportamento da 3.4 é aceitável?
6. **Criar e editar pelo nó:** o editor sobre o arquivo e a gravação pela janela principal, com volta ao mesmo nó.

## 12. Revisão 1 do Codex (27/09 ~20h05): conferência

Todos os pontos se confirmaram no código (leitura, sem executar nada). Nada foi implementado; por isso nenhum achado está "corrigido". A correção está no plano, mas a prova na fronteira só existe depois do código: **"não verificado"**, pela regra R3.

| # | Achado | Status | Classe (1 frase) | Busca (comando · acertos · ação) | Teste na fronteira | Mutação |
|---|---|---|---|---|---|---|
| C1 | Tecla presa ao entrar em "Só olhar" | não verificado | Uma tecla segurada pode ficar apertada quando o quadro que a segura é descartado sem que outro quadro assuma o topo. | `grep -n "SyncHeld(\|ReleaseAllHeld()" PlayerFlow.cs Player*.cs`: a soltura por troca de topo só existe em `PlayerFlow.cs:346`, e `ReleaseAllHeld` só no fim de resposta (`:362`) e no fim da rodada (`Player.cs:2078`). Quadros descartados: "restart" (`:737`; hoje seguro, porque um quadro novo assume o topo) e os novos "switch" e "back". Ação: passo único de troca, que solta e confere antes de descartar | Planejado (seção 9, "Teclas"). Não executado: não há código | Planejada: tirar a soltura explícita. Não executada |
| C2 | Macro vazio = "Só olhar"; conserto silencioso do arquivo | não verificado | Um erro de configuração pode virar comportamento válido quando o formato usa o mesmo valor vazio para os dois casos, ou quando a leitura conserta o arquivo em silêncio. | No plano v1: `Macro` vazio (só olhar × sumiu), `BackTo` inválido reapontado ao principal, níveis cortados, ids trocados. No código: `Flow.Load` saneia sem avisar (`Flow.cs:50-76`); a importação recusa com `ValidationWarning` (`FlowLibrary.cs:506-507`); macro de reação que sumiu recusa a rodada (`MainForm.FlowRun.cs:378`). Ação: `Kind` explícito; nó quebrado recusa a rodada; estrutura quebrada recusa o arquivo | Planejado (seção 9, "Recusa", "Estrutura quebrada", "Macro que sumiu") | Planejadas: `Macro` vazio como "watch"; `BackTo` reapontado |
| C3 | A trava de 10 s não cobre a volta depois de 10 s | não verificado | Uma reação pode disparar de novo na mesma tela quando a trava conta desde o disparo e o fluxo passa mais que isso fora do nó dela. | `grep -n "Armed\[" PlayerFlow.cs`: a trava só é avaliada em `:655-661`, contando desde `ActedAt` (`:671`). Na mesma classe, achado meu: a global que abre uma ramificação continua olhada dentro dela e a reinicia a cada 10 s. Ação: a trava recomeça ao entrar no nó; a global não é olhada na própria ramificação | Planejado (seção 9, "Trava ao entrar", "Global fora da própria ramificação") | Planejadas: contar do disparo; olhar a global na própria ramificação |
| C4 | Configurar o macro ficou pela metade | não verificado | O fluxo pode apontar para um macro que a pessoa não consegue criar nem editar dali quando os únicos caminhos de edição passam pela vaga. | `grep -n "void NewMacro\|void OpenEditor\|AskSharedSave\|NewMacroRequested" *.cs`: criar (`MainForm.cs:955`), editar (`:4391`, abre a vaga, `:4403-4405`), a pergunta de compartilhado (`MainForm.Flows.cs:342-367`) e "gravar novo" da lista (`MainForm.Shell.cs:333`): todos pela vaga. Ação: fatia 3 (editor sobre o arquivo, gravar com volta) | Planejado (seção 9, "Editar e gravar pelo nó") | Planejadas: editor na vaga; cópia sem religar |
| C5 | Ensaio e gravação sem nó; selo; "Eu jogo" | não verificado | Ferramentas que tratam as reações como uma lista só podem acusar conflito entre reações que nunca são olhadas juntas, e o selo pode sobreviver a uma mudança de destino. | Leitores da lista única: teste da gravação (`RecordingViewer.cs:720-735`, conflito em `:794-800`), criação pela gravação (`:680-690`), ensaio (`MainForm.Rehearsal.cs:283,546-564`), montagem (`MainForm.FlowRun.cs:53-61`), contagens (`Flow.cs:140-144`), alinhamento da importação (`FlowLibrary.cs:544-561`), outra versão (`Importer.cs:383-388`), linha de informação (`MainForm.cs:1716`). A assinatura não cobre destino nem escopo (`Flow.cs:310-322`). Ação: seções 4, 5 e 7 | Planejado (seção 9, "Testar as reações na gravação", "Selo", "Ensaio Eu jogo") | Planejadas: comparar a lista toda; assinatura sem destino; empilhar no "Eu jogo" |
| C6 | Formato por caminhos diferentes | não verificado | Um formato protegido numa leitura ou escrita pode vazar por outra quando nem todos os caminhos passam pelo mesmo leitor e escritor. | `grep -n "\.ToJson()\|Serialize(this)\|Deserialize<Flow>\|\.Save(" *.cs` (fluxos): escritores em `Flow.cs:152,203`, `FlowLibrary.cs:388,461` e `Importer.cs:414`; leitores em `Flow.cs:193-201`, `FlowLibrary.cs:535` (direto, sem `FromJson`) e `Importer.cs:371,428`. Ação: um leitor e um escritor únicos | Planejado (seção 9, "Leitor e escritor únicos") | Planejada: um caminho escrevendo direto |
| C7 | Limite de profundidade não provado | não verificado | O limite de níveis da árvore pode não caber no limite de recursão do serializador quando cada nível gasta mais de um nível de objeto. | Conta da seção 5: cerca de 64 níveis para 20 nós aninhados, com `RecursionLimit = 100` (`Flow.cs:207`). Ação: teste exato em 20 e 21 | Planejado (seção 9, "Profundidade exata") | Planejada: limite do plano em 40 |
| N1 | Não existe "parar depois de N ciclos" | corrigido | Um texto do plano pode sugerir um comportamento que o código não tem quando fala de ciclos sem dizer que são só para exibir. | `Flow.cs:24` e `:54`: só "infinite" e "time". No plano, "Ciclos" e "Repetir por tempo" (seção 3). Ação: texto explícito | Conferido na linha do código (só texto; nada executável mudou) | Não se aplica: nada executável mudou |
| N2 | A tela é olhada de tempos em tempos; os 5 s podem importar | corrigido | Um texto pode passar a ideia de que o fluxo olha sem parar quando cita só a cadência, sem dizer que o macro age entre as olhadas. | `PlayerFlow.cs:291,328-331` (cadência) e a decisão 5. Ação: texto na decisão 5 e na "Cadência"; ao Adriner, já dito na conversa | Conferido na linha do código (só texto) | Não se aplica: nada executável mudou |
