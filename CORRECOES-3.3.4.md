# MacroTouch 3.3.4 — correções e fechamento

Data: 27/09/2026. Projeto: `C:\Users\Administrador\Documents\MacroTouch-redesenho`.
Base: revisão independente da 3.3.3 em `C:\tmp\MacroTouch-review-20260927\RELATORIO-CODEX-3.3.3.md`.

## Veredito

Os **oito defeitos F1–F8 foram corrigidos**, com testes de fronteira e mutações reais em cópias isoladas. Foi corrigida também a rota equivalente de F2 em “Trazer de outra versão”, incluindo as referências das vagas. A conferência cruzada encontrou e corrigiu, antes da entrega, uma regressão intermediária que apagava a seleção de autocliques migrados.

Resultado integrado final: **261/261 grupos passaram**, exit 0, no Windows 10 Pro 10.0.19045. São os 235 grupos anteriores e 26 novos. `build.ps1 -Check` e o build de distribuição passaram sem erros ou avisos. Os hashes dos 93 arquivos C# de produção/testes foram conferidos antes e depois da suíte e permaneceram idênticos.

Isso fecha os defeitos reproduzidos; **não é garantia de ausência de qualquer bug nem autorização técnica para deixar uma conta valiosa sem supervisão**. Não foi feita uma madrugada de teste no jogo real, nem execução em um Windows 11 físico. Os testes com nome “Windows 11” exercitam código/contratos nessa máquina Windows 10 e não substituem o teste naquele sistema.

## Entrega pronta

- O atalho **“MacroTouch 3.3 (nova)”** da Área de Trabalho agora aponta para `Desktop\MacroTouch - versões\MacroTouch 3.3.4\MacroTouch.exe`.
- A nova pasta recebeu uma cópia dos dados da 3.3.3: **107 arquivos pessoais**, com hashes idênticos. Os **111 arquivos da pasta antiga** foram reconferidos e permaneceram inalterados. A versão antiga continua disponível para voltar.
- ZIP para compartilhar: `C:\Users\Administrador\Desktop\MacroTouch-3.3.4.zip`. Há também uma cópia idêntica na pasta `MacroTouch - versões\zips`.
- O ZIP contém exatamente quatro arquivos: executável, configuração de runtime, LEIA-ME e hashes. **Não contém macros, fluxos, gravações nem settings pessoais.** O empacotador verificou o hash de cada entrada contra a origem.
- O aplicativo não foi iniciado automaticamente; nenhum clique, tecla ou comando ADB real foi enviado. Não foi necessário fechar um MacroTouch aberto.
- Backup dos fontes anteriores: `C:\tmp\MacroTouch-fixes-20260927\before`. O atalho anterior e o guia de versões anterior também foram preservados nessa pasta. A instalação antiga em `Documents\MacroTouch` não foi alterada.

SHA-256 do executável 3.3.4:

`F27C76E22423E5A8D39806ADC11DE5F76C5437EB34F96EEC01E8EBDCE1BA8A33`

SHA-256 do ZIP:

`DC8870060E5C53C86C8363876B6F7AA3811737CA8460A038AB9150E436D13CFD`

## Tabela de fechamento F1–F8

“Corrigido” é o status desta implementação nas fronteiras descritas, não uma revisão independente da própria entrega. Os documentos ligados contêm comandos, todos os acertos classificados, testes negativos e registros de mutação; não é necessário procurar evidências em uma conversa anterior.

| # | Status | Classe do defeito e correção | Busca e ação por acerto | Testes de fronteira | Mutação real |
|---|---|---|---|---|---|
| F1 | Corrigido | Espera de reconhecimento retinha controle do agendador e consumia resultado/fallback obsoleto. Busca agora cede a reação, pausa e foco antes de consumir o resultado. `src/Player.cs:842`, `src/PlayerFlow.cs:241`. | [Runtime: F1](tests/evidence/3.3.4/runtime.md): ResolveFind/FindTarget/checkpoint/Questions, 23 acertos. Macro comum preservado; fluxo propaga checkpoint. | Reação stop/prioritária durante Find, pausa/foco durante captura, ensaio negado; zero fallback da busca interrompida e imagem nova ao retomar. | Remover checkpoint da chamada: **3 grupos falham**. |
| F2 | Corrigido | Referência recebida resolvia nome local sem comprovar identidade. Pacote valida todas as dependências antes de escrever; migração só associa itens comprovadamente trazidos. `src/FlowLibrary.cs:477`, `src/Importer.cs:343`. | [Armazenamento](tests/evidence/3.3.4/storage.md) + [migração](tests/evidence/3.3.4/migration.md): ImportBundle/ParseImported e mapas/rebase; inventários completos. | Principal/resposta ausentes, vazios, ilegíveis, ações inválidas, versão incompatível, origem bloqueada, homônimos locais; colisões/reimportação; vagas e autocliques válidos preservados. | Desativar guards do pacote: **2 falham**. Restaurar Importer 3.3.3: **2 falham**. Rejeitar novamente autoclique no mapa das vagas: **1 falha**, 2 controles passam. |
| F3 | Corrigido | Eleição em cinza descartava informação necessária à decisão final em cor. Eleição/refinamento agora comparam canais de cor. `src/ImageFind.cs:398`. | [Visual: F3](tests/evidence/3.3.4/visual.md): GrayNcc/TopPlaces/ColorNcc/CoarseCost; 10 acertos, nenhum GrayNcc. | Nove/dez distratores de luminância igual, alvo exato coexistente, busca perto/inteira, coarse/full, 16 alinhamentos e ausência. | Restaurar ImageFind anterior: **2 falham**; controle de custo passa. |
| F4 | Corrigido | Resultado assíncrono não estava vinculado à revisão e vida útil da seleção. Mudança invalida imediatamente e toda entrega revalida identidade. `src/RecordingViewer.cs:504`, `:514`. | [Visual: F4](tests/evidence/3.3.4/visual.md): geração/debounce/seleção/Post, todos os acertos classificados. | 24 fotos reais de teste, progresso e conclusão retidos e entregues depois de editar recorte/foto/arrastar/cancelar/descartar; Próximo não aprova revisão nova. | Restaurar viewer anterior mantendo só gancho de entrega: **4 falham**; cancelamento já seguro permanece verde. |
| F5 | Corrigido | Identidade anterior removida antes de atualizar dependências, com falhas ocultas. Retarget central antes de exclusão, snapshots/rollback e preservação explícita. `src/Library.cs:462`, `src/FlowLibrary.cs:364`. | [Armazenamento](tests/evidence/3.3.4/storage.md): RetargetMacro/MacroLibrary.Rename, todos os chamadores e referências. | Fluxo readonly, bloqueado ou ilegível; falha na segunda escrita; rollback impossível; exclusão tardia negada; principal/resposta/Lixeira. | Retirar retarget de Rename: **4 falham**. Retirar restauração do rollback: **2 falham**. |
| F6 | Corrigido | Checagem positiva de saúde era tratada como recuperação e invalidava o prazo visual. Apenas recuperação efetiva força nova observação. `src/PlayerFlow.cs:287`. | [Runtime: F6](tests/evidence/3.3.4/runtime.md): nextCheck/EnsureHealthy/healthPending, 11 acertos. | Watchdog=true, healthIntervalMs=0 como no PC real, saúde positiva e cadência longa; perda/recuperação separada exige captura nova. | Reset incondicional: **1 falha**. |
| F7 | Corrigido | Gesto da reação consumia velocidade global do principal. Execução recebe velocidade do frame ativo. `src/PlayerFlow.cs:365`, `src/Player.cs:1510`. | [Runtime: F7](tests/evidence/3.3.4/runtime.md): Execute/ResponseSpeed/frame.Speed/s.Speed, 12 acertos. | Principal 1×, reação com arrasto 400 ms em 4× e 0,5×; tempo entre pressionar/soltar. | Voltar a s.Speed: **1 falha**. |
| F8 | Corrigido | Agendador representava pausa, mas não os movimentos que a ocupavam. Caminho/tempo/índice pertencem ao frame interrompível. `src/PlayerFlow.cs:433`, `:495`. | [Runtime: F8](tests/evidence/3.3.4/runtime.md): WalkPath/Glide/PrepareFlowTravel/WaitFlowFrame/Travel, 26 acertos. | Equivalência de ordem/tempo com macro comum, opção desligada, reação e perda de foco durante trajeto, parada segura. | Desativar agendamento dos movimentos: **2 falham**. |

As mutações foram compilações/execuções reais em snapshots, nunca reversões em produção. Algumas ocorreram antes de acrescentar controles adicionais: armazenamento tinha sete grupos nas mutações e oito no final; migração tinha dois antes do novo caso de autoclique e três no final. Os denominadores e a primeira tentativa inválida de filtro do runtime estão explicitados nos documentos. Não se conta execução 0/0 como prova.

## Decisões conservadoras tomadas

1. **Busca interrompida não termina em fallback.** Depois de reação/pausa/perda de foco/pergunta de ensaio, um passo ainda não executado refaz a busca com imagem nova e orçamento completo. O fallback configurado continua existindo para uma busca válida que realmente termine sem encontrar o alvo.
2. **Importação incompleta é recusada.** Não se adivinha qual macro local substitui a dependência. Dados ilegíveis trazidos de uma versão antiga podem permanecer como arquivos recuperáveis, mas não habilitam um fluxo. Autocliques continuam restauráveis nas vagas; não viram dependências de fluxos.
3. **Renomeação com falha preserva nomes necessários.** Pode deixar os dois macros e mostrar uma explicação. Fluxo ilegível pode impedir renomear, porque não é possível provar que não depende daquele macro. Isso é intencional; não apagar uma cópia protetora sem resolver as referências indicadas.
4. **Sem mudança de formato de passos nem novas APIs de sistema.** Não foram adicionados teclado, bloqueio de suspensão, IA ou Guardião fail-closed nesta entrega. Não era necessário redesenhar a UI para corrigir os oito bugs.

## Ressalvas e próximo alinhamento

- **Desempenho visual:** candidatos exatos ficaram mais rápidos nas medições comparadas. Ausência/escurecimento exige mais CPU: no teste comparável isolado, três imagens em 1080p passaram de cerca de 86 ms para 125–132 ms na tela inteira, e de 16–18 ms para 38–40 ms perto. Na suíte final houve variação natural (cerca de 131–136 ms na tela inteira). A cadência do PC foi corrigida, mas não se afirma ganho líquido de CPU/FPS no jogo real. Busca coarse continua aproximada.
- **Fluxos não são proteção universal:** falha de captura ainda pode resultar em nenhuma reação reconhecida e continuidade do principal. Mudar isso para bloquear todo clique é uma decisão de produto separada; não foi alterado silenciosamente. O LEIA-ME explicita o limite.
- **Gravação de teclado fica para outra etapa:** antes de implementar, alinhar teclas seguradas durante reações/retomada, combinações simultâneas e formato que versões antigas recusem com segurança. A proposta de impedir suspensão também permanece separada. Nada disso impediu concluir as correções atuais.
- **Validação manual restante:** ensaio curto e supervisionado dos seus fluxos no jogo real, incluindo busca com reação intermediária, hover/caminho e perda de foco; repetir no Windows 11 do seu amigo. A versão foi preparada mantendo .NET Framework 4.8 e o suporte existente aos dois sistemas, mas só Windows 10 foi executado aqui.

## Evidência reproduzível

- [Log completo final — 261/261](tests/evidence/3.3.4/suite-final.log).
- [Manifesto SHA-256 dos 93 fontes/testes](tests/evidence/3.3.4/sources.sha256.txt); conferido antes/depois da suíte.
- [Registro da entrega e preservação de dados](tests/evidence/3.3.4/deployment.log).
- [Buscas gerais](tests/evidence/3.3.4/searches.txt); para Importer, usar a [saída final complementar](tests/evidence/3.3.4/migration-search-final.txt), posterior à correção de autoclique.
- [Runtime e mutações](tests/evidence/3.3.4/runtime.md), [armazenamento](tests/evidence/3.3.4/storage.md), [reconhecimento/viewer](tests/evidence/3.3.4/visual.md), [migração](tests/evidence/3.3.4/migration.md).
- [Adendo E1–E3 da tabela anterior](tests/evidence/3.3.4/closure-333-addendum.md): buscas completas e mutações históricas conferidas; originais publicados preservados. As três pendências documentais ficam fechadas nas fronteiras declaradas.

Para repetir a validação na pasta do projeto: `powershell -NoProfile -ExecutionPolicy Bypass -File .\test.ps1` e `powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Check`. Não rodar duas suítes simultaneamente na mesma pasta: compartilham a saída temporária `tests\.bin`.
