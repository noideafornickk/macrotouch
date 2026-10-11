# MacroTouch 3.5.12 — Prévia guiada, histórico e diagnóstico

Registro local da primeira etapa das melhorias aprovadas, em 07/10/2026. Não é publicação, serviço online ou reformulação do motor. O estudo da câmera continua pausado.

Status: implementação, regressão e entrega lado a lado concluídas em 07/10/2026. Não interpretar os logs iniciais como aprovação final. A navegação manual do executável final e a partida real não foram realizadas nesta rodada.

## Como usar e o que foi entregue

### Prévia sem abrir o jogo

Na página Fluxos, use **Prévia do fluxo**, ao lado de Ensaiar no jogo. Percorra o macro inicial, escolha qual imagem hipoteticamente apareceu, veja a reação, sua ação e o destino. Anterior retorna na navegação; Voltar ao início reinicia somente a prévia. A configuração original permanece intacta.

A prévia usa uma cópia do fluxo, os passos realmente salvos nos macros referenciados e os recortes de imagem já configurados. Explica esperas, repetição, reação global/local, retorno e ramificações. Não inventa uma imagem de tela inteira ou o resultado visual de um clique. Pontos sobre o recorte só aparecem quando pertencem à mesma referência de dimensões. Arquivo ausente, ilegível ou configuração incompleta aparece como indisponível, não como sucesso.

Não há controle do mouse, envio de tecla, captura do jogo, execução de Player, conexão ADB ou alteração de marca de ensaio pela prévia. A navegação não prova que uma imagem será reconhecida na partida. Cada escolha é uma ocorrência isolada: concorrência entre imagens, animações, interleavings e os tempos reais não são simulados. O ensaio real existente continua separado.

Há um limite de 64 posições na navegação. A validação dos PNGs da prévia é mais estrita que a do motor: imagem com tamanho diferente do declarado é recusada, enquanto o motor pode redimensioná-la. O aviso não significa necessariamente que o fluxo real falharia.

### Desfazer e refazer edições do fluxo

Os ícones de Desfazer e Refazer ficam no cabeçalho dos detalhes. Com o mapa ou esses botões em foco, Ctrl+Z desfaz; Ctrl+Y ou Ctrl+Shift+Z refaz. Campos de texto conservam seus atalhos próprios.

O histórico guarda o documento completo do fluxo antes/depois de edições salvas, incluindo ordem, IDs, imagens e evidências. Limite: 40 entradas e 32 MiB de snapshots de texto, compartilhados entre desfazer/refazer. Uma nova edição elimina o caminho de refazer; uma edição sem mudanças não. Uma edição maior que o limite é salva, mas reinicia o histórico com aviso.

É histórico **desta sessão de edição**, não versionamento persistente. Trocar/renomear fluxo ou detectar alteração externa reinicia o histórico. Não desfaz gravações nem alterações dos arquivos de macros compartilhados. Durante execução, restaurar edições fica desativado. Falha de persistência não consome a entrada nem altera o fluxo na memória. Uma comparação nova antes de gravar recusa um arquivo externo diferente; isso não é um lock entre processos.

### Diagnóstico contextual e da execução

O ícone de informação nos detalhes explica a configuração selecionada: em que trecho vale, impedimentos herdados do pai e configuração incompleta/desligada. Sem observação ativa, não inventa pontuação, detecção ou causa de falha.

Durante execução, amplie a pílula do Controle e use **Diagnóstico**, no lugar do antigo Ver no mapa. O painel acompanha observações publicadas pelo mesmo Player e pela mesma rodada. Mostra o nó atual, fase, momento da observação e resultados efetivamente medidos, distinguindo espera, prioridade, rearmamento, imagem ausente, captura falha, pausa e fim. Não faz uma captura extra nem decide ou envia ações. Outra rodada, canal, arquivo ou geração invalida o leitor antigo.

Na Tela do PC, abrir o painel pode tirar o foco do jogo e pausar o fluxo pela proteção que já existia; isso é informado no painel. Ao terminar, volte ao jogo. O diagnóstico não devolve foco automaticamente. A tecla de emergência e a tecla de parada da sessão continuam atendidas durante essa janela.

## Interface e consistência

A implementação segue o sistema visual nativo existente: ChromeForm, Card, ScrollHost, fontes/tokens do tema e papéis dos botões. Não há uma interface HTML paralela nem novo motor. O mapa, imagens, grid e forks continuam presentes. A prévia é uma ação neutra; Rodar fluxo permanece a ação primária. Os três ícones pequenos têm nomes acessíveis e tooltips, evitando outra fileira grande de botões.

Textos explicativos usam labels temáticas com altura medida. Conteúdo grande tem rolagem; navegação/Fechar ficam fora da área rolável. Escolhas da prévia exigem seleção explícita. Esc fecha as janelas somente leitura. Estados sem fluxo, sem histórico, rodando, cancelamento de rascunho e erro de leitura/persistência têm comportamento próprio. As imagens de layout são fixtures, não fotografias de uma partida real.

## Escopo técnico

- Novos: `src/FlowPreviewSession.cs`, `FlowPreviewForm.cs`, `FlowEditHistory.cs`, `FlowDiagnostic.cs`, `FlowDiagnosticForm.cs`, `FlowsPage.Tools.cs` e `MainForm.FlowDiagnostics.cs`.
- Integração: `src/FlowsPage.cs`, `MainForm.FlowSession.cs`, `MainForm.Shell.cs`, `Pages.cs` e `PlayerFlow.cs`.
- Versão/instruções: `src/Program.cs`, `app.manifest` e `LEIA-ME.txt`.
- Testes: `tests/FlowPreviewTests.cs`, `FlowEditHistoryTests.cs`, `FlowDiagnosticTests.cs`, `FlowTools3512Tests.cs`, `FlowDiagnosticUi3512Tests.cs` e `FlowLiveDiagnostics3512Tests.cs`; registrados em `RegressionTests.cs`. FakePageHost de `SafeFixTests.cs` ganhou a consulta somente leitura necessária.

São 13 arquivos C# de produção diferentes da base: sete novos e seis modificados, nenhum removido. `Player.cs`, `Recorder.cs`, `Adb.cs`, os modelos/formato de macro e fluxo e o código da câmera não foram alterados. Os acréscimos de `PlayerFlow.cs` publicam observações junto das decisões existentes, sem mudar suas condições de input ou prioridade. Uma auditoria independente somente leitura também comparou esse diff e não encontrou bloqueador novo.

Base anterior: `tests/evidence/3.5.12-before/`. Diff local: `tests/evidence/3.5.12/production.diff`; hashes das fontes alteradas: `source-changes.json`. Não há repositório git neste projeto. `validated-inputs.json` congela 180 arquivos de código, testes e entradas de compilação.

## Verificação e evidências

Resultado definitivo: **597/597 grupos de regressão passaram**, saída 0 em `suite-verified-final.txt`: os 556 anteriores e os 41 novos. Os 41 novos também passaram juntos em `directed-verified.txt`; `build-check-final.txt` compilou o alvo Windows completo sem erros ou avisos. Os 180 inputs congelados foram reconferidos após a suíte, sem diferenças.

Dez mutações foram realmente executadas em cópias isoladas. Todas derrubaram o grupo esperado, uma falha registrada em cada execução fail-fast: snapshot mutável, Restart no nó errado, ponto em referência incompatível, layout dependente de ancestral oculto, autoridade Native na prévia, persistência recusada consumindo histórico, sobrescrita externa, captura falha não publicada, pai incompleto considerado elegível e sessão posterior aceita pelo leitor antigo. Fontes mutadas, filtros e logs estão em `tests/evidence/3.5.12/mutations/`; a tabela explicativa é `REGISTRO.md`.

O teste estrutural da prévia inspeciona IL de seus tipos, métodos, construtores e closures contra mecanismos proibidos. Não é um sandbox de segurança nem uma prova recursiva de toda biblioteca compartilhada. Os fixtures também verificam que navegar não chama captura/input/save ou marca o fluxo como ensaiado. O vigia de janelas da infraestrutura de testes, isoladamente, não intercepta input; essa distinção não foi omitida.

Foram gerados 24 PNGs com controles de produção: 12 layouts da página (460/600/740/988 em 100%/125%/150%), seis estados da prévia incluindo tema claro e escuro, e seis layouts do diagnóstico em janela normal/curta nas três escalas. Inspeção visual de exemplos de espera clara/escura, ação, mapa largo/estreito e diagnóstico não encontrou sobreposição ou corte fora da região rolável. Não houve inspeção humana de todos os PNGs. Escalas simuladas não equivalem a monitores físicos diferentes.

Logs anteriores estão preservados. Detectaram um cálculo de layout baseado em Visible de pai oculto, o tile de diagnóstico desativado após sair de um Controle vazio e uma comparação de teste que dependia da ordem das propriedades JSON. Os dois problemas de produção foram corrigidos; o teste JSON passou a comparar independentemente todos os valores, preservando a ordem dos arrays e as negativas de imagens/evidências/prioridade. Nenhuma assertiva de dados foi retirada. Uma captura de diagnóstico unshown gerava PNG vazio; o fixture de fotos agora mostra a janela fora da área visível antes de renderizar, sem fingir validação visual de imagem vazia.

## Entrega e retorno

Entregue em `C:\Users\Administrador\Desktop\MacroTouch - versões\MacroTouch 3.5.12`. O atalho **MacroTouch 3.5 (nova)** agora aponta para essa versão. `tests/manual/deploy3512.ps1` compilou em saída isolada, copiou os **465 arquivos pessoais atuais** da 3.5.11 e conferiu todos por SHA-256 antes de publicar a nova pasta. Os **469 arquivos da 3.5.11** permaneceram intactos. Estas são as contagens medidas nesta rodada, não as contagens históricas da entrega anterior.

O zip contém somente exe, config, LEIA-ME e lista de hashes: não contém macros, fluxos, imagens, gravações ou catálogo pessoais. Não houve instalador, alteração do exe antigo da raiz do projeto ou remoção de versões antigas. Apenas o atalho novo foi atualizado, com backup nas evidências; o da 2.9.16 ficou intacto. `Qual é qual.txt` foi atualizado após guardar sua cópia anterior.

- Exe SHA-256: `D5B31B245CC42758D69E0E1B241923D0734B227DF14EF17C58C5D75B35F321F0`.
- Zip: `C:\Users\Administrador\Desktop\MacroTouch - versões\zips\MacroTouch-3.5.12.zip`.
- Zip SHA-256: `8FD4091DA13CC77FA0DCFB44B1AD073036313E55DE98330944A76DC6705683BC`.

`tests/evidence/3.5.12/deployment.json` registra a saída, hashes, 103 entradas de compilação verificadas, contagens, destino do atalho e seu backup. Para voltar, feche a 3.5.12 e abra o exe na pasta 3.5.11. Os dados são separados: mudanças realizadas depois na nova versão não reaparecem automaticamente na antiga. Não é necessário apagar nenhuma pasta.

A conferência posterior `final-delivery-check.json` comparou novamente os 469 arquivos antigos, os 465 pessoais copiados, os quatro arquivos de programa com o build isolado, o hash do zip, o destino do atalho e os 180 inputs testados: **zero diferenças inesperadas**. O exe da raiz do projeto permaneceu com seu hash anterior. Essa checagem não abriu a versão entregue.

## Próximas etapas, não incluídas na 3.5.12

Esta rodada entrega a primeira fatia segura, não todas as sugestões de produto de uma vez:

1. Importação guiada/adaptação: mostrar dependências e incompatibilidades, escolher janela/resolução, conferir pontos e permitir ensaio seguro antes de confiar num fluxo importado. Não prometer adaptação automática universal de um jogo.
2. Versões persistentes e recuperação de arquivos: retenção/exportação e restauração entre sessões, com regras claras para macros compartilhados. O Undo desta versão não substitui esse recurso.
3. Parâmetros nomeados reutilizáveis: tempos, opções e valores comuns com validação; reduzir configuração repetida sem acrescentar linguagem de script arbitrária.
4. Novas condições visuais, regiões/máscaras e eventualmente OCR: estudo separado de custo, falso positivo e compatibilidade. Não relaxar portões de segurança do motor para conseguir uma demonstração.

Comunidade, pagamentos e serviços online precisam de escopo e análise de importação/moderação próprios; nada foi publicado nem ligado à internet nesta etapa. A câmera permanece pausada, conforme `ESTUDO-CAMERA-CONSOLIDADO.md`, e não entra no pacote estável.

## Limites da validação

Validação neste Windows 10, com arquivos temporários, input simulado e controles/janelas de produção em fixtures. Alguns grupos antigos usam foco nativo e captura real da área de trabalho. Isso não é um fluxo pessoal completo executado no Roblox. Nenhum macro pessoal foi rodado, nem houve movimento da câmera ou teste ao vivo no BlueStacks nesta rodada.

Windows 11 físico, fluxo real longo do usuário e navegação manual do exe final não foram verificados nesta rodada. A bateria e os hashes não garantem ausência de todo bug nem reconhecimento de toda tela de jogo. A prévia é ferramenta de entendimento, não certificação de segurança para deixar uma conta sem supervisão.
