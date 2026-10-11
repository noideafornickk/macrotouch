# MacroTouch 3.4.1 — correções da revisão da 3.4.0

27/09/2026 · Codex · fontes e testes locais, sem Git. Este documento complementa, não reescreve, `ENTREGA-3.4.md` nem os registros históricos do Claude.

## Resultado e decisões

Foram corrigidos R1–R10 da revisão, a execução de teclas em macro de PC sem vínculo, a limpeza do editor e os avisos da interface. Os testes reais encontraram e permitiram corrigir também roubo de foco em sete tipos de janela sobreposta. Os detalhes, buscas, cenários negativos e mutações estão nas evidências vinculadas abaixo.

Decisões conservadoras de comportamento:

- **Tecla no PC exige vínculo com o jogo.** Não se adota silenciosamente qualquer janela da frente. Macro legado só de mouse mantém seu comportamento.
- **Falha de soltura/reaperto interrompe o macro.** A aplicação mantém o registro das teclas cuja soltura não foi confirmada; não declara sucesso nem continua os cliques dependentes. Limpeza tem tentativas/orçamento limitados, sem laço infinito disputando o teclado do usuário.
- **O formato não ganhou mouse Down/Up.** Quando uma sobreposição entre mouse segurado/arrastado e teclas não cabe fielmente no formato, a gravação é recusada com motivo e preserva o macro anterior, inclusive seu arquivo. Os eventos brutos são apenas memória, até a próxima gravação ou encerramento; não são backup persistente recuperável pela interface.
- **Sem promessa universal de funcionamento.** SO, drivers, jogo e Android podem recusar entrada. Os testes controlados deste PC não equivalem a testar Roblox, Windows 11 ou Android 11/13.

## Fechamento dos defeitos de execução

Cada evidência de domínio contém comando de busca, todos os acertos classificados, testes negativos abertos e registro da reversão real. Os testes de mutação foram compilados em cópias isoladas; nenhum executável entregue recebeu um mutante.

| ID | Classe do defeito | Correção e fronteira verificada | Evidência |
|---|---|---|---|
| R1 | Esquecer propriedade antes da confirmação, ou confundir ACK ausente com ausência de down | Desktop/ADB mantêm pendência; falha impede próximo clique e nova rodada; limpeza parcial não apaga dívida nem troca serial | [Motor, R1 e M01–M05](tests/evidence/3.4.1/runtime.md), `src/PlayerKeys.cs:96,187,214`, `src/AdbKeys.cs:98,234` |
| R2 | Espera longa com tecla pressionada não verifica perda de foco/saúde | Busca de imagem tem checkpoint e recaptura; trajetos/glide verificam em fatias de até 25 ms e descontam pausa | [Motor, R2 e M06–M07](tests/evidence/3.4.1/runtime.md), `src/Player.cs:1330,1647` |
| R3 | Continuar ações dependentes mesmo após reaperto recusado | Pausa e retorno de reação abortam antes do clique seguinte | [Motor, R3 e M08–M09](tests/evidence/3.4.1/runtime.md), `src/PlayerKeys.cs:263`, `src/PlayerFlow.cs:202` |
| R4 | Cancelar na UI esperando a trava/transporte que se pretende cancelar | Cancelamento sinalizado sem lock/I/O; worker observa cancelamento, inclusive pipe/ACK bloqueados; orçamento total limitado | [Motor, R4 e M10](tests/evidence/3.4.1/runtime.md), `src/AdbKeys.cs:126,128,256` |
| R5 | Filtrar identificador declarado e enviar outro identificador físico | Filtro e modificadores usam scan/layout efetivos; pares usam identidade física | [Motor, R5 e M11–M12](tests/evidence/3.4.1/runtime.md), `src/KeyNames.cs:42,61`, `src/PlayerKeys.cs:163` |
| R6 | Colapsar intervalos concorrentes perde combinação/duração | Blocos Down/Up preservam combinações curtas, empates e duração de W ao redor de clique | [Gravador e duas mutações R6](tests/evidence/3.4.1/recorder.md), `src/Recorder.cs:1144,1232` |
| R7 | Deslocar só parte do bloco mistura relógios; aceitar sobreposição impossível de representar | Deslocamento mínimo comum, consumo de folga posterior; montagem impossível recusa e preserva dados anteriores | [Gravador e duas mutações R7](tests/evidence/3.4.1/recorder.md), `src/Recorder.cs:1183,1190`, `src/MainForm.cs:1477` |
| R8 | Editar ordem/identidade cria pares sobrepostos que o saneamento perde silenciosamente | Validação antes de mover/adicionar/trocar e nos dois caminhos de salvar; considera modificadores previamente segurados | [Editor, R8 e E01–E07/E10/E11](tests/evidence/3.4.1/editor.md), `src/EditorForm.Keys.cs:452,462,498`, `src/EditorForm.cs:1329,1347` |
| R9 | Altura fixa põe rodapé fora da área útil | Viewport rolável com rodapé fixo, limite da área útil e recálculo ao mudar DPI/primeira tecla/retornar do mapa | [Editor, R9 e E08/E09/E12](tests/evidence/3.4.1/editor.md), `src/EditorForm.Keys.cs:91,109` |
| R10 | Tratar solicitação de energia como aceita sem conferir retorno do Windows | Estado só muda com retorno válido; aviso e nova tentativa; liberação na thread dona, inclusive Dispose; aviso também na faixa compacta | [Testes de energia](tests/Power341Tests.cs), [busca e inventário](tests/evidence/3.4.1/searches-root.txt), P01–P04; `src/MainForm.Keys.cs:354–410` |

R4 não promete soltura física instantânea: o botão Parar sinaliza imediatamente, a limpeza do teclado ADB ocorre no worker com orçamento de até 3 s por transporte/passagem. A abertura/envio down tem orçamento de até 12 s, cancelável. O único chamador produtivo de `CloseKeyShell` é `Adb.Dispose`; o fechamento enfileirado pressupõe que essa instância não será reaberta. A evidência do motor explicita esse contrato, sem alegar teste de reconnect inexistente.

### Integração e achados adicionais

| Classe | Fronteira/teste | Mutação real |
|---|---|---|
| Tecla sem autorização de janela | `Closure341Tests.TestUnboundKeys341`: macro salvo/carregado pela MainForm, recusa antes de adotar alvo; backend também recusa alvo zero | I01 e M13: 1 grupo caiu em cada |
| Recusa do gravador é mascarada ou perde o macro anterior | `TestImpossibleTake341`: montagem impossível, objeto/arquivo anterior idênticos, motivo completo na dica; dica antiga removida quando estado muda | I02/I03: 1 grupo caiu em cada |
| Energia falha invisivelmente na faixa compacta | `Power341Tests.TestPower341Compact`: uma/duas vagas, aviso completo na dica, Parar permanece visível | P04: 1 grupo caiu |
| Descarte sem Close ou exceção deixa recursos do editor vivos | Timer ativo, seis callbacks, owner afastado e picker com dependência lançando exceção | E13–E16: 1 grupo caiu em cada |
| Sessão de gravação de fluxo depende de FormClosing para limpar seus recursos | Dispose direto com timer/barra/escritor ativos, duas inscrições, foto sintética já escrita; fecha tudo e preserva vínculo com o fluxo | [RoundTake/RT01](tests/evidence/3.4.1/roundtake.md): antes falha, corrigido passa, remover chamada de limpeza derruba 1 grupo |
| Form não ativante usa setter gerenciado que ativa seu HWND na criação/reapresentação | Sete tipos reais, sem QuietForTests; primeiro Show, move/resize e Hide/Show; foco do alvo e estilos nativos verificados | [Duas mutações reais e inventário completo](tests/evidence/3.4.1/live.md): restaurar KeysOverlay antigo derruba 1/5; restaurar outros quatro arquivos derruba 1/6 grupo, com os seis tipos falhando |

Os sete tipos de janela são KeysOverlay, OverlayForm, InputShieldForm, FreezeView, TakeBar, RehearsalOverlay e RehearsalBar. CaptureBar e a paleta interativa do editor precisam de foco: foram preservadas. Não foi acrescentada uma compensação que rouba foco e o devolve depois.

## Evidência integrada e limites

- A rodada integrada intermediária passou **321/321 grupos**: [suite-complete.txt](tests/evidence/3.4.1/suite-complete.txt). Esse resultado precede os últimos ajustes de foco, aviso compacto e negativos adicionais; não é apresentado como execução integral do snapshot final.
- **Rodada final: 80/80 grupos**, incluindo os **38 grupos novos**, os 22 da 3.4.0, regressões de layout/captura e casos da 3.3.4: [suite-release-focused.txt](tests/evidence/3.4.1/suite-release-focused.txt). Incluem falhas de dependências, recusa de entrada, ausência de vínculo/segunda vaga, exceções e controles ocultos. Executada após todas as alterações funcionais. A seleção evitou os testes legados que ativam deliberadamente janelas; não é chamada de “suíte integral final”. O snapshot anterior de 37/37 permanece registrado em `suite-final-341.txt`.
- Entrada real controlada: **6/6 grupos**, em janelas próprias, com Player/DesktopInput de produção. W segurado com clique no meio; toque curto; perda de foco; Stop; teclado sobreposto; os seis outros tipos não ativantes. [Log e imagens](tests/evidence/3.4.1/live.md).
- Captura real do teclado: 0/60.582 pixels alterados com exclusão; **33.832 pixels alterados no controle positivo** ao desligar a exclusão; restaurá-la volta a excluir. Clique sobre pixel opaco atravessou o overlay e chegou só à janela de teste. Isso é evidência para a API usada neste Windows, não garantia sobre qualquer gravador/driver.
- Energia real: chamada aceita e liberada na mesma thread, [power-live.txt](tests/evidence/3.4.1/power-live.txt). `powercfg /requests` exigiu administrador; não elevamos nem alteramos o plano de energia. Não foi realizado teste de suspensão durante uma noite inteira.
- Ao constatar Roblox aberto, foram suspensos testes com entrada/ativação real. Nenhum harness permaneceu ativo; nenhum teste foi direcionado à conta do usuário.

**Não validado:** hook com teclado físico humano, resposta específica do Roblox a toque de 50 ms, Windows 11, Android 11/13, todos os layouts/DPI/drivers e longa duração em jogo real. SendInput de teste não valida gravação física: o Recorder ignora intencionalmente entrada injetada.

### Mutações — como interpretar

- Motor: 13 mutações de comportamento derrubam 1 grupo cada. M14, retirada do fechamento extra da BaseStream, sobreviveu porque o writer sintético também fecha a stream; não conta como prova exclusiva desse hardening. M06 inicialmente revelou um teste fraco, que foi fortalecido e novamente executado; o log anterior foi mantido.
- Editor: 18 execuções reprovam 1 grupo cada. E17 sobreviveu ao negativo antigo; E18 repete o defeito contra o novo teste de controles ocultos e reprova. Não contamos a sobrevivência como sucesso.
- Gravador: quatro mutações, com 7/9, 2/9, 2/9 e 2/9 grupos reprovados, respectivamente; contagens completas nos logs.
- Integração: [mutate-integration.ps1](tests/evidence/3.4.1/mutate-integration.ps1), **17 mutações** rejeitadas por assertiva. P01–P04, I01–I03, A01a/A01b/A02/A03/A04/A06/A06b/A07a/A07b/A08. Cada log registra o primeiro grupo que caiu, pois esse runner para na primeira falha; não é uma contagem de todas as falhas possíveis.
- Overlay: duas reversões reais compiladas, com os resultados discriminados acima. Os fontes produtivos não foram revertidos durante a verificação.
- A05 (margem da Janela): reverter a largura de `_keysHead` derrubou os dois grupos de layout, a 100% e 125%; restauração byte-exata voltou a passar 2/2. RT01 (RoundTake): retirar chamada de limpeza derrubou o negativo de Dispose; restaurado, 1/1 passou. Registros atuais, não reconstruções dos alegados testes históricos.

## Veredito da tabela de fechamento histórica

A tabela original A1–A8 é de outra rodada. A coluna do revisor abaixo distingue correção atual comprovada de registro histórico ausente. Buscas foram reexecutadas, não apenas aceitas do texto do autor.

| # | Status do autor | Status do revisor | Por que difere / fronteira (arquivo:linha) |
|---|---|---|---|
| A1 | corrigido | Corrigido; inventário ampliado e comprovado | Nos 29 fontes originais há **15**, não 9 criações relevantes. Busca em todo `src` encontra **27**, todos classificados em [roundtake.md](tests/evidence/3.4.1/roundtake.md). `MainForm.Shell.cs:170,176`, `EditorForm.cs:345`, `EditorForm.Keys.cs:552`; A01a/A01b/E13–E16 reprovam. RoundTake adicional foi reproduzido, corrigido e mutado (RT01). |
| A2 | corrigido | Corrigido e revalidado | `PlayerKeys.cs:127,214`, `Keys34Tests.cs:442`; A02 volta a enviar up de tecla do app nunca pressionada e reprova. |
| A3 | corrigido | Corrigido e revalidado | Três ramos de exclusão em `Recorder.cs:982,988,994`; negativo em `Keys34Tests.cs:217`; A03 faz reaparecer Shift residual e reprova. |
| A4 | corrigido | Corrigido e revalidado | Três usos PlayKey2 dependem de TwoSlots em `MainForm.Keys.cs:27,47,59`; negativo sem registro/segunda vaga em `Keys34Tests.cs:622`; A04 reprova. K29 histórico permanece sobrevivente equivalente, não prova positiva. |
| A5 | corrigido | Correção atual comprovada; histórico antigo não verificável | `EditorForm.Keys.cs:135,155,159`, `Editor341Tests.cs:412`: E18/E19 reprovam. Margem em `SettingsPages.cs:797`, negativo `FeedbackTests.cs:22`, mutação [A05](tests/evidence/3.4.1/A05-margin.md) derruba 2/2 grupos. O log histórico de “3 grupos caíram” não foi recuperado; nova evidência não o substitui retroativamente. |
| A6 | corrigido | Texto corrigido e limites explicitados | `Closure341Tests.cs:62`; A06 e A06b reprovam. Manual distingue tecla rápida isolada de combinação simultânea e não promete captura/soltura/energia infalíveis. Prova real da captura usa controle positivo. |
| A7 | corrigido | Corrigido e revalidado | Única criação sem construtor centralizada em `RegressionTests.cs:5086`; seis campos obrigatórios, 20 consumidores do helper. Negativo `Closure341Tests.cs:53`; A07a/A07b reprovam. |
| A8 | corrigido | Corrigido no fixture declarado | `Keys34Tests.cs:618` usa fábrica que valida antes de registrar; `Closure341Tests.cs:24,48` recusa Shift+S; A08 reprova antes de reservar o atalho global. |

Inventários completos: [integração](tests/evidence/3.4.1/searches-root.txt), [motor](tests/evidence/3.4.1/runtime.md), [editor](tests/evidence/3.4.1/editor.md), [gravador](tests/evidence/3.4.1/recorder.md), [foco](tests/evidence/3.4.1/live.md). Classes não são tratadas como uma única linha: chamadores, adaptações e caminhos de erro constam dos inventários.

## Entrega e preservação

- Atalho **MacroTouch 3.4 (nova)** aponta para `Desktop\MacroTouch - versões\MacroTouch 3.4.1\MacroTouch.exe`.
- **107 arquivos pessoais copiados e conferidos por SHA-256**; os **111 arquivos da 3.4.0 permaneceram idênticos**. A 3.3.5 também não foi alterada. Guia “Qual é qual.txt” atualizado, com backup.
- Zip na Área de Trabalho e em `MacroTouch - versões\zips`. Quatro arquivos apenas: exe, config, LEIA-ME e manifesto SHA-256; **nenhuma macro, configuração ou gravação pessoal** no zip.
- Backup inicial dos fontes e exe: `C:\tmp\MacroTouch-fixes-3.4.1-20260927\before`. Atalho anterior e guia também guardados nessa pasta-pai. Não foi usado instalador.
- [Registro da implantação](tests/evidence/3.4.1/deployment.json) e [hashes originais da 3.4.0](tests/evidence/3.4.1/previous-release-files.json).
- Conferência final: [final-delivery-check.json](tests/evidence/3.4.1/final-delivery-check.json), [manifesto dos fontes/testes/entradas de build](tests/evidence/3.4.1/final-source-inputs.json), [verificador reproduzível](tests/evidence/3.4.1/verify-delivery.ps1). Pacote recompilado após a última correção de RoundTake; o pacote intermediário foi arquivado apenas na pasta de backup.
- [Diff dos fontes 3.4.0 → 3.4.1](tests/evidence/3.4.1/diff-src-3.4.0-to-3.4.1.patch), gerado contra o backup anterior às correções.

SHA-256 finais:

```text
MacroTouch.exe       335DAA18493501AFE2571F19516BDB2A6A03EED709289E44005525483DA6E7D7
MacroTouch-3.4.1.zip  3C9124E135038B2C22472EA08B4277986AFE3C9DE054CF07DF4E293F2E7558F1
```

Uma falha inicial do verificador final foi da própria infraestrutura PowerShell: `ConvertFrom-Json` envolto em `@(...)` reteve o array como um item e produziu `Object[]` onde `Join-Path` exige texto. Corrigido o desempacotamento, o verificador repetiu todas as conferências e passou. Não era divergência de dados nem defeito do app; nenhum arquivo pessoal foi corrigido/reescrito para fazer o teste passar.

O relatório e as evidências são a trilha de revisão. Não confundir o executável do backup, o da 3.4.0 preservada e o da pasta 3.4.1 entregue.
