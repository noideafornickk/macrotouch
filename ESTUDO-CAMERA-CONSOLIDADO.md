# Estudo da câmera do MacroTouch e plano de retomada

Registro consolidado por Codex em 1 de outubro de 2026, para o usuário e para revisão com o Claude. Projeto local: `C:\Users\Administrador\Documents\MacroTouch-redesenho`.

**Estado atual: estudo pausado por decisão do usuário.** A prioridade passou a ser configurar e validar o Fluxo real. Não iniciar captura, calibração, reprodução de giro, varredura de câmera ou novos testes no Roblox por causa deste documento. As autorizações das sessões anteriores não significam uma retomada automática. A retomada depende de nova orientação do usuário e de confirmar novamente o contexto do jogo.

Este arquivo reúne decisões, implementações, evidências positivas e negativas, limitações e propostas. Os relatos anteriores foram preservados. As expressões “não integrado” ou “não aprovado” nesses relatos descrevem a rodada e o componente daquela data; não devem ser copiadas como veredito global sem a distinção abaixo.

## Resumo para o usuário e o Claude

Conseguimos reproduzir um giro fixo em ensaios históricos e demonstrar uma correção pequena, local, com medições de imagens e movimentos supervisionados. Também entregamos uma beta separada com ajuste pequeno de câmera. Isso **não** demonstra um alinhador geral capaz de recuperar qualquer ângulo, outra posição do personagem ou outro zoom.

O giro ensinado em 01/10 é um registro novo. Foi capturado e validado estruturalmente, mas a vista após reiniciar não correspondeu à sua foto inicial. O teste parou na observação passiva: nenhum movimento, tecla ou passo de macro foi enviado. A reprodução desse novo giro ainda não ocorreu.

O usuário observou que um enquadramento aproximado talvez já seja suficiente para seu Fluxo atual. Essa é uma hipótese prática razoável a testar no Fluxo, não uma margem de segurança já medida. A prioridade agora não é perseguir erro visual mínimo: é descobrir o que os cliques realmente toleram e verificar o funcionamento do Fluxo acompanhado.

## Objetivo e decisões já alinhadas

O caso concreto é um mapa de tower defense no Roblox de PC. O personagem começa no spawn, com a câmera voltada para as casas. O usuário gira a câmera e a inclina para o chão/caminho; os cliques de posicionamento foram planejados nessa vista. No final do Fluxo, pode haver caminhada para outra parte do mapa, que deve ser tratada como outra situação, não como a mesma referência do spawn.

A intenção era associar ao macro uma referência do enquadramento e, antes de começar, verificar ou corrigir a câmera. O giro não deve ser simplesmente “sempre 180 graus”: reproduzir o mesmo movimento desde uma orientação inicial diferente pode acabar no lugar errado.

Decisões mantidas:

- Primeiro PC normal. A câmera estudada não foi habilitada para emulador.
- Visão local, sem depender de uma IA externa decidindo e inventando cliques.
- Não andar, alterar zoom ou iniciar partida automaticamente como parte do corretor de câmera.
- Preferir cenário fixo e detalhes do caminho/construções, evitando personagem, aura, efeitos e HUD.
- Outro jogador entrar não é motivo automático para parar; encobrir as referências pode impedir a comparação. Separar pessoas do cenário não foi resolvido genericamente.
- Na primeira beta, ajustar e depois esperar confirmação manual antes dos passos. O usuário aprovou expressamente essa segunda confirmação.
- Um componente local adicional e Windows 10/11 x64 foram aceitos. O tamanho final do auxiliar ficou em cerca de 54,24 MiB no disco, acima da estimativa inicial de 20–40 MB.
- Sem varredura de 360 graus silenciosa, retorno cego pelo inverso dos comandos ou afrouxamento de limiares só para aprovar um ensaio.
- A ideia de imagem congelada como mapa de edição havia sido adiada pelo usuário; os estudos de câmera não reativam aquela funcionalidade.

Verificar/ajustar **antes** do macro e **manter corrigindo durante** o macro são funcionalidades diferentes. A segunda não foi implementada nem validada neste estudo.

## O que existe em cada estágio

| Estágio | O que existe | O que não se deve concluir |
| --- | --- | --- |
| Reprodução fixa histórica | Um giro ensinado foi reproduzido após confirmar a vista inicial. | Não recupera sozinho uma entrada arbitrária. |
| Correção local de laboratório | Fotos/calibração geraram propostas pequenas, executadas em ensaio supervisionado; houve retorno visual local. | Não comprova controle contínuo e autônomo do aplicativo. |
| Beta 3.6.0 entregue | Ajuste pequeno, opcional, de um macro avulso do PC, seguido de segunda confirmação. | Não inclui o novo giro completo, nem câmera em Fluxos. |
| Rota visual densa | Capturas sincronizadas, validação estrutural e comparadores de continuidade/cenário/pose. | Uma rota completa ou sobreposição entre fotos não autoriza reprodução. |
| Ensino simplificado de 01/10 | Raw Input temporizado, três fotos, ponto manual vinculado à foto e laboratório com portões de início/fim. | Não tem checkpoints visuais intermediários e ainda não passou no novo replay. |

O gravador normal do app não é uma gravação de vídeo/fotografias sincronizadas de todos os passos. `RoundRecording`, captura de rota e ensino passivo são ferramentas diferentes. Associá-las de forma genérica ao macro permanece trabalho futuro.

## Linha do tempo das evidências

Todas as pastas desta seção estão sob [tests/evidence/camera-probe](tests/evidence/camera-probe). Números de erro são medidas daquele comparador sobre aquelas imagens, não garantias universais de precisão.

### Fotografias e primeiro giro

Em 29/09, o usuário enviou duas vistas de entrada aparentemente repetidas e fotos da vista desejada. O acervo também contém fotografias e pequenos ensaios desse dia, mas não há relatório suficiente em cada pasta para atribuir uma convergência automática. A presença de outro jogador em sessões iniciais dificultou atribuir a origem de mudanças no jogo; os testes posteriores passaram a usar servidor privado.

O ensino `20260930-081237-teach-41ac37` terminou sem gesto válido, por perda de foco. O ensino seguinte, `20260930-081534-teach-8c3ad7`, contém um giro com soma relativa `(528,228)`. Houve um clique esquerdo físico inicial do usuário, excluído da reprodução. Não descrever o registro original inteiro como “sem qualquer outra entrada”.

Em `20260930-083959-replay-8dfa62`, o laboratório reproduziu 239 movimentos em 2.781 ms, confirmou a entrada e chegou à vista ensinada. A comparação inteira encontrou deslocamento `(0,0)` nas regiões estudadas. O relatório daquela rodada explicitamente não mediu erro subpixel. Fonte: [resultado do primeiro replay](tests/evidence/camera-probe/20260930-083959-replay-8dfa62/RESULTADO.md).

### Tentativas locais que foram interrompidas

Em 30/09, 15h39–15h45, um novo replay foi confirmado, mas a correção após um pequeno desvio não concluiu: faltou ponto de piso e depois uma referência independente deixou de ser aceita. Em 15h59, outra orientação foi recusada com zero pulsos. Em 16h, uma preparação supervisionada ajudou a retornar à entrada histórica; o replay posterior funcionou, mas dois exercícios de correção pararam por ambiguidade/coerência geométrica. Essa preparação não é localização autônoma.

Essas recusas revelaram dificuldades reais: ladrilhos repetidos, mudança de perspectiva entre piso e fachadas, referência frágil, animações sobre cenário, pouca resposta vertical e diagnóstico que podia reapresentar um erro antigo. O laboratório recebeu refinamentos de recorte, estabilidade, conjunto fixo de marcos, reservas independentes e diagnóstico. Não foram retiradas referências obrigatórias para transformar essas falhas em sucesso.

Fontes: [sessão das 15h39](tests/manual/CAMERA-RESULTADO-20260930-1539.md), [recalibração das 15h59](tests/manual/CAMERA-CALIBRACAO-20260930-1559.md), [ensaio das 16h](tests/manual/CAMERA-ENSAIO-20260930-1619.md).

### Captura de todo o caminho visual

`20260930-172859-route-d0fd8f` registrou 40 JPEGs, 430 movimentos, soma `(533,259)` e 11.302 ms. Três fotos independentes reconheceram seu destino. Porém, somente 35 dos 39 pares consecutivos tiveram apoio suficiente: a rota foi classificada como visualmente insuficiente e não foi reproduzida.

`20260930-175259-route-d6f169` registrou 82 JPEGs, 552 movimentos, soma `(589,301)` e 10.073 ms. Todos os 81 pares consecutivos se sobrepunham segundo o comparador. Isso demonstrou continuidade **dentro dessa captura**, não o mesmo enquadramento da primeira. O final ficou aproximadamente 61,8 px distante do primeiro alvo; nenhum dos 82 quadros foi aprovado como aquele destino. Seu volume foi 22.446.317 bytes; a primeira rota tinha 10.923.218 bytes.

As tentativas recusadas às 17h08, 17h18, 17h23 e 17h50 têm resumos de atraso, limite de bytes, falta de foto inicial fresca, perda de foco ou captura lenta. `complete=false` não é uma rota aproveitável. O sinal sonoro ter ocorrido também não significa que a gravação terminou com sucesso.

O experimento AKAZE/OpenCV recuperou correspondências em trechos nos quais recortes simples falhavam. Também mostrou que reconhecer o **mesmo mapa** pode acontecer com a **câmera errada**: muitos inliers e erro RANSAC baixo não demonstram a mesma pose. Fonte: [ensaio de rota visual](tests/manual/CAMERA-ROTA-20260930.md).

### Prova local positiva posterior

Em 30/09, 19h26–19h31, foram medidos separadamente `+3X`, `-3X`, `+6Y` e `-6Y`, com sete regiões e reservas nos dois sentidos. Os pares inversos voltaram à fotografia inicial. Fotos imediatamente após o input às vezes ainda mostravam a vista anterior; foi necessário observar depois da estabilização.

Em 19h37–19h39, o alvo da própria sessão foi fixado em `20260930-193136-target-dca740/frame-3.png`. Uma perturbação pequena foi feita. `CameraLocalController.py`, **offline**, recebeu fotos e calibração, mas não os comandos da perturbação; propôs `-3X` e depois `-6Y`. Esses movimentos foram executados em nudges supervisionados, com novas fotos entre etapas. O final `20260930-193926-target-9905d6/frame-3.png` teve sete regiões/reservas, mediana `(0,0)` e percentil 90 de 1 px.

É uma prova real e limitada de retorno local. Não é correto dizer que “nenhuma correção jamais funcionou”. Também não é correto chamá-la de recuperação geral integrada, nem transferir essa prova ao alvo antigo, a uma nova partida ou a cliques de posicionamento. Fonte: [estado da calibração e prova local posterior](tests/manual/CAMERA-CALIBRACAO-20260930.md).

### Integração pequena e estudo novo

Depois dessas rodadas, foi preparada e entregue a beta 3.6.0 separada. Ela contém o ajuste pequeno descrito na próxima seção, não a rota completa. Os fontes novos `CameraGestureRecorder` e `CameraAnchorMatcher` foram acrescentados depois e não constam no EXE dessa beta.

Em 01/10, 10h19, foi observado um novo giro físico do usuário. Em 10h57, o reset independente desse ensino foi recusado antes de qualquer reprodução. A rodada terminou com a decisão do usuário de pausar o estudo.

## Situação exata do último ensino

Pasta: [20261001-101929-gesture-c57907d1](tests/evidence/camera-probe/20261001-101929-gesture-c57907d1).

Arquivos preservados: `before.png`, `after-early.png`, `after.png`, `trace.csv`, `manifest.txt`, `capture.complete`, `analysis.json` e `safe-point.txt`.

- Área interna do jogo: 1366 × 705; origem de tela `(0,23)` na captura. Isso não é a resolução total de tela 1366 × 768.
- 388 pacotes; duração 7.234 ms; soma bruta `(571,259)`; viagem absoluta L1 de 914 unidades.
- Movimento observado entre 703 e 5.188 ms; cauda parada de aproximadamente 2.046 ms antes da soltura.
- Os quatro hashes de fotos/trace foram conferidos na rodada anterior. Completude estrutural não é aprovação de reprodução.
- As duas fotos finais ficaram estáveis: scores das seis regiões `100/100/100/100/100/96`; o auxiliar mediu sete regiões e movimento regional mediano máximo de aproximadamente 0,0438 px. Esse número não é garantia de que qualquer clique terá essa precisão.
- O usuário marcou `(911,325)` na foto inicial. O binding usa SHA-256 `63d11c71445fb81a936d1c30c1b5383604708a878a72d02837b228eab805e990`.
- O centro está junto à legenda do portal; o recorte de 32 × 32 ao redor cruza parte dessa legenda. A validação de detalhes/hash não prova que toda a região é piso seguro. Para um ensino futuro, preferir chão livre também no entorno.

`Before` é a última foto ociosa, renovada enquanto o gravador aguarda o botão direito. Não autentica “spawn padrão”: o usuário pode já estar num ângulo diferente ao armar o ensino. Isso explica uma possibilidade de início diferente, mas **não determina a causa exata** da diferença nesta sessão.

A observação independente está em [20261001-105711-gesture-observe-690a2692](tests/evidence/camera-probe/20261001-105711-gesture-observe-690a2692). Duas fotos foram classificadas como `Unknown`: nem início nem fim confirmados. A comparação offline reconheceu o cenário, mas recusou pose/reservas; deslocamento mediano de pontos estáticos de aproximadamente 39,22 px. A medição não distingue sozinha rotação, zoom e posição do personagem.

[evaluation.json](tests/evidence/camera-probe/20261001-105711-gesture-observe-690a2692/evaluation.json) registra `replayExecuted=false`, `mouseOrKeyboardInputSent=false` e `macroStarted=false`. A aprovação de um replay histórico não se transfere a este ensino novo. A próxima captura sugerida no chat **não foi iniciada** antes da pausa.

## Aplicativo entregue e fontes atuais

O projeto não tem Git. Fonte atual, EXE da raiz, beta e ferramentas de laboratório não são todos a mesma entrega.

| Artefato | Estado na consolidação |
| --- | --- |
| `MacroTouch.exe` na raiz do projeto | Continua 3.5.7.0, sem os componentes novos de câmera. |
| `C:\Users\Administrador\Desktop\MacroTouch - versões\MacroTouch 3.6.0 beta\MacroTouch.exe` (até 01/10 em `Desktop\MacroTouch 3.6 beta\MacroTouch`) | 3.6.0.0, com perfil/calibração pequena/segunda confirmação. Não inclui GestureRecorder, AnchorMatcher, seletor ou ReplayLab. |
| `C:\Users\Administrador\Desktop\MacroTouch - versões\zips\MacroTouch-3.6.0-beta.zip` (até 01/10 solto na Área de Trabalho) | Beta acima, auxiliar `camera-vision`, dependências, hashes e licenças. Não contém o laboratório nem as fotos pessoais do estudo. |
| `src` na raiz | Inclui a integração pequena e os componentes passivos posteriores. Sua mera presença não significa que a beta instalada foi atualizada. |
| `tests/manual` | Laboratório separado; alguns executáveis têm modos ativos. Não executá-los durante a pausa. |

SHA-256 conferidos nesta consolidação, sem executar os aplicativos:

```text
EXE raiz 3.5.7
93E777D3D6AA24A7BD5A367E64FD6CA8240C30D5A1D3F79E854C57453719EFA0

EXE beta 3.6.0 (MacroTouch - versões\MacroTouch 3.6.0 beta)
C0C958B8CCF98F90BE1FE1BD729E17E01B450BA7C1705EDEFBD3606354162FA6

ZIP beta 3.6.0 (MacroTouch - versões\zips)
E5681E6984875BA303B73EAD3CE852ED14069E82D9A0931B60A9460A2C3E27AE
```

A beta usa `CameraProfile` versão 1, JPEG de referência, ponto de piso e Jacobiana de sete regiões. Vale apenas para macro avulso do PC vinculado à janela, no layout testado 1366 × 705, mesmo mapa, posição e zoom. O controlador limita a vizinhança a 15 px, tenta até quatro correções pequenas e pede duas observações finais próximas de 2,5 px. Os valores são limites do modelo beta, não uma margem comprovada para o macro do usuário.

Primeiro Rodar ajusta e para. O usuário confere visualmente; um segundo Rodar, dentro do jogo em foco e em até 60 segundos, faz nova verificação e pode então iniciar os passos. Não há fallback silencioso para rodar com câmera desconhecida. A função de câmera não foi habilitada em Fluxos/reação, autoclique ou emulador.

O trecho de piso fixo da beta versão 1 é `Rectangle(960,460,36,41)`, auditado naquela vista final. Não reutilizar esse trecho como autorização no início de outro giro/cenário. O ponto `(911,325)` do laboratório novo não é um perfil v1 do aplicativo.

O macro de diagnóstico `tela rotação teste.json`, lido na consolidação, contém uma ação de segurar botão direito por 2.272 ms, velocidade 2, loop infinito e `Camera=null`. Seus dados de caminho não representam uma trilha Raw Input de giro suportada pelo player. Não executá-lo esperando validar o novo corretor: ele não substitui o ensino passivo nem contém perfil de câmera.

## Mapa de implementação e ferramentas

### Componentes no código do aplicativo

| Arquivo | Responsabilidade |
| --- | --- |
| [CameraProfile.cs](src/CameraProfile.cs) | Modelo v1, validação de janela/foto/Jacobiana/piso, clonagem. |
| [CameraVisionController.cs](src/CameraVisionController.cs) | Calibração local, comparação pelo auxiliar, ajuste pequeno e confirmação de pose. |
| [CameraPulseRuntime.cs](src/CameraPulseRuntime.cs) | Um gesto RMB limitado a 12 unidades e 1.200 ms, contexto conferido e soltura no `finally`. Não serve diretamente para giro de sete segundos. |
| [MainForm.Camera.cs](src/MainForm.Camera.cs) | Ensino beta, preparação, ticket de identidade/tempo, segunda confirmação e permissão de uso único. |
| [CameraAnchorMatcher.cs](src/CameraAnchorMatcher.cs) | Componente passivo posterior: seis regiões fixas, cinco coincidências mínimas; início/fim/desconhecido/ambíguo. Duas capturas independentes, estáveis e recentes. Sem autoridade para input. |
| [CameraGestureRecorder.cs](src/CameraGestureRecorder.cs) | Componente passivo posterior: Raw Input, fotos e um giro físico temporizado; máximo 15 s e viagem acumulada 3.500. Não envia entrada. |

Também ler `Macro.cs` para envelope/leitura/escrita/clonagem; `MainForm.cs`, `MainForm.FlowRun.cs`, `MainForm.Shell.cs`, `Library.cs` e `OtherPages.cs` para seleção, guardas de câmera, gravação, importação/exportação e UI. Os testes correspondentes ficam em `tests`.

### Laboratório preservado

| Grupo em `tests/manual` | Arquivos principais e finalidade |
| --- | --- |
| Fotografias e ensino histórico | `CameraProbe`, `CameraTeachProbe`, `CameraReplayProbe`: observação/ensino e replay fixo antigo. Alguns modos enviam entrada. |
| Marcos e estabilidade | `CameraVision`, `CameraEntryProfile`, `CameraStableCohort`, `CameraVisionDiagnose`, `CameraAnchorStudy`: comparadores e diagnóstico. |
| Controle local antigo | `CameraControlMath`, `CameraAlignmentLoop`, `CameraAlignProbe`, `CameraNudgeProbe`, `CameraPulse`: calibração/exercícios supervisionados. |
| Rota densa | `CameraRoutePlan`, `CameraRouteMatcher`, `CameraRoutePose`, `CameraRouteLab` e respectivos checks: estrutura, continuidade, cenário e pose. |
| Experimentos Python | `CameraFeatureExperiment.py`, `CameraPoseDiagnose.py`, `CameraLocalController.py`, `CameraLocalControllerChecks.py`: estudos offline, não dependência obrigatória do produto. |
| Margem de clique | `CameraClickMargin` e checks: cálculo condicionado a alvo/evidência local fornecidos; não descobre o alvo nem certifica um macro sozinho. |
| Ensino atual | `CameraGestureCaptureHost`, `CameraGestureEvidence`, `CameraGestureEvidenceChecks`: captura passiva e parser estrito de fotos/trace/hashes/completude. |
| Ponto manual | `CameraSafePointSelector`: marca na foto salva, vincula ao hash e não envia input ao jogo. |
| Novo replay supervisionado | `CameraGestureReplayLab`, `CameraGestureReplayObservation`, checks e [LEIA-ME](tests/manual/CameraGestureReplayLab-LEIA-ME.md): ferramentas separadas, ainda não integradas à UI entregue. |
| Auxiliar empacotado | `camera-vision` e `tests/manual/camera-vision-helper`: OpenCvSharp/OpenCV, medição de arquivos de imagem e licenças. O auxiliar não captura nem envia input; o controlador é outra camada. |

O README histórico de `tests/manual/camera-vision-helper` ainda diz que o auxiliar não está integrado ao EXE/ZIP. Isso descreve a rodada inicial e está desatualizado frente à beta 3.6.0 real. Foi preservado como histórico; para o estado atual, usar este inventário e a seção de câmera do `LEIA-ME.txt`.

## Proteções e últimas mudanças do laboratório

O novo replay exige seu próprio par de fotos iniciais recentes e um recorte de 32 × 32 no ponto exato antes de mover o ponteiro. Depois de posicioná-lo, repete a prova imediatamente antes de pressionar o botão direito. Fixa HWND, PID, executável e área interna; cancela por perda de foco, entrada externa, botão/tecla inesperados, atraso ou prazo excedido. Não comprime movimentos atrasados para “recuperar” o tempo.

A soltura é tentada no `finally`, até três vezes, com leitura do estado do botão. Depois exige duas fotos novas do fim. Não restaura o ponteiro nem continua macro após uma falha. Esse laboratório tem apenas portões nos endpoints, não observação visual durante cada trecho do giro.

Na rodada posterior à observação recusada, os monitores de mouse/teclado/foco foram movidos para uma thread STA dedicada, sem captura/PNG/comparação. Prontidão exige primeiro sinal de vida; o limite é 300 ms. Antes dos guards, uma barreira postada exige ACK em 75 ms. Timeout/erro permanece cancelado. O descarte faz unhooks no thread proprietário e espera no máximo 1 s.

Essas mudanças passaram em simulações, mas **a implementação nativa final não foi validada ao vivo**. Heartbeat/ACK não provam universalmente que cada hook continuou instalado; Windows pode remover hooks de baixo nível silenciosamente por timeout. A thread dedicada reduz o bloqueio causado pelo próprio ensaio. Fonte primária: [LowLevelMouseProc da Microsoft](https://learn.microsoft.com/en-us/windows/win32/winmsg/lowlevelmouseproc).

O seletor de ponto também recebeu um quadrado mostrando todo o recorte comparado, explicação de que ali será pressionado RMB numa reprodução e correção do desenho do marcador: `Control.Width/Height` podia sombrear as dimensões da imagem dentro do preview. O cálculo foi centralizado para alinhar marcador, recorte e coordenadas. O selftest passou; não foi feita nova inspeção visual nativa depois dessas mudanças. Nenhum ponto já salvo foi sobrescrito.

## Testes e limites da evidência

Esta consolidação foi feita com leitura e escrita de documentação. Não reexecutou suíte, build, hooks, captura ou replay. Os resultados abaixo são registros das rodadas anteriores e não uma nova certificação do aplicativo.

| Resultado registrado | Fronteira e limite |
| --- | --- |
| 89 checks do novo ReplayLab | Plataforma falsa/policy pura: recusa antes de input, identidade, capturas antigas/reutilizadas, ponto alterado, evento enfileirado, soltura/falha, atraso, endpoint, heartbeat e ACK. Não verifica o monitor nativo final no Roblox. |
| 6 grupos do parser de evidência | Arquivos/manifesto/trace/binding em dados offline. Não verifica significado de “piso seguro”. |
| Selftest do seletor | Formato, coordenadas e transformação de marcador/recorte, sem abrir janela. Não é validação visual de UI. |
| Checks do Recorder e AnchorMatcher | Testes em `tests/CameraGestureRecorderTests.cs` e `tests/CameraAnchorMatcherTests.cs`, incluindo recusas e identidade independente das capturas. Não fazem um giro real nem comprovam outro mapa. |
| 14 cenários de pose e 31 de margem | Registros offline descritos em `CAMERA-CALIBRACAO-20260930.md`; a margem depende de um alvo real marcado. Nenhum macro existente foi certificado. |
| 16 checks do controlador Python | Recusas e proposta local offline. Não equivale a player runtime autônomo. |
| Baterias históricas de marcos/rota | Há relatórios individuais e mutação registrada no ensaio das 16h. As rodadas se sobrepõem; não somar contagens como casos independentes. |

A conversa anterior também relatou 472/472 grupos na suíte geral, antes das últimas mudanças do laboratório; depois houve verificação filtrada do matcher. Não foi encontrado nesta consolidação um relatório persistido da bateria geral com esse total dentro de `tests/evidence`. Tratar esse número como registro da sessão, não como comprovante de que a beta entregue contém ou passou nos componentes posteriores.

O acervo contado por leitura nesta consolidação tem 74 pastas, 359 PNG/JPEG e 422 arquivos sob `camera-probe`. A coleção inclui duplicatas temporais, ângulos do mesmo spawn e imagens sintéticas. Tamanho do acervo não é cobertura independente de 359 situações.

Não há demonstração geral de negativos reais de outra fase/posição jogável equivalente em 1366 × 705. Loading, HUD isolado, telas pretas e oclusão/zoom sintéticos são úteis, mas não substituem esses negativos reais. Windows 11, outro zoom/posição/resolução/sensibilidade, muitas partidas e amigos passando pelas referências continuam sem validação geral.

## Lições e pontos ainda não resolvidos

1. **Cenário não é pose.** Muitos pontos casando ou baixo erro de transformação só demonstram que duas fotos podem estar relacionadas. O que importa para o macro é onde os alvos terminaram.
2. **Contagens físicas não são graus.** Raw Input e movimentos relativos de `SendInput` podem ter processamento/ganho diferentes. Os replays antigos funcionaram naquela configuração; não são calibração universal do novo trace. Fonte primária: [MOUSEINPUT da Microsoft](https://learn.microsoft.com/en-us/windows/win32/api/winuser/ns-winuser-mouseinput).
3. **Profundidades e perspectiva importam.** Piso, fachada e regiões de caminho podem deslocar de formas diferentes. Um vetor global pode esconder erro local relevante.
4. **Linhas do caminho ajudam, mas podem se repetir.** Usar encontros/cantos/detalhes distribuídos e verificações independentes. Uma homografia do piso não resolve sozinha posição do personagem, zoom e objetos fora desse plano.
5. **Estabilidade não é identidade.** Duas fotos podem ser estáveis e ainda mostrar o ângulo errado. Foto velha, objeto reutilizado ou marcador de arquivo completo não são prova nova.
6. **Ponto manual precisa de entorno livre.** Um detalhe em cima de texto ou objeto interativo pode casar bem e continuar sendo um local ruim para pressionar RMB.
7. **Sem validação de cliques, não há certificação de macro.** A tolerância exploratória de 25 px do medidor, a vizinhança de 15 px da beta e o limiar final de 2,5 px têm papéis diferentes. Nenhum foi derivado da margem real dos cliques deste Fluxo.
8. **Não confundir falha segura com feature pronta.** A última recusa demonstrou que não continuamos no contexto desconhecido; não demonstrou ajuste funcional do ensino novo.

## Plano de retomada proposto

Estas fases são propostas para discutir com o Claude, não autorização para implementá-las ou iniciar testes durante a pausa.

### Primeiro validar o Fluxo real

O usuário termina a configuração e testa acompanhado, com câmera ajustada manualmente. Registrar se o erro vem de reação/sequência/espera, de foco, de clique ou de enquadramento. Verificar se variações pequenas realmente causam falha e quais etapas/alvos são sensíveis. Não alterar agora o motor de Fluxos ou afrouxar guardas de câmera para acomodar a hipótese.

Se os alvos tiverem margem confortável, pode não valer implementar correção automática. Se for difícil repetir o ângulo, uma referência visual para ajuste manual pode ser uma opção de menor esforço; é uma proposta nova para avaliação, não funcionalidade entregue.

### Definir o menor objetivo que resolve o problema

Escolher explicitamente entre: verificar a vista sem mover; reproduzir giro ensinado a partir de entrada confirmada; corrigir apenas um pequeno desvio; ou pesquisar uma rota com vários checkpoints. Não combinar todas as metas de uma vez.

Fixar inicialmente mesmo spawn, zoom, janela e layout. A tolerância deve nascer dos alvos/margens reais, incluindo variação de clique configurada, incerteza visual e deformação local, não de um número escolhido para aprovar as fotos atuais. O cálculo experimental de margem é ponto de partida, não medição feita.

### Produzir evidência independente

Depois de nova orientação do usuário, ensinar uma vez partindo de uma entrada que realmente se repita; selecionar piso com o quadrado todo livre; testar o início após reiniciar; ensaiar só a câmera, sem passos de macro. Comparar o fim com a referência e medir desvios locais nos alvos. Se entrada ou fim forem desconhecidos, recusar sem tentativa cega.

Repetir em várias partidas e nos dois sentidos de desvio. Colher negativos reais de zoom, posição, etapa/mapa, popup, carregamento e oclusão por outro jogador. Medir tanto falso aceite quanto recusa excessiva e custo de processamento. Primeiro demonstrar repetibilidade básica; ângulos difíceis e 360 graus ficam depois, se ainda valerem o esforço.

### Integrar somente a modalidade validada

A proposta técnica mínima para o giro aprendido é uma variante versionada dentro de `Macro.Camera`: foto inicial, foto final, ponto inicial, duração e movimentos temporizados. Preservar o perfil v1 e usar novo marcador/envelope para impedir que leitor antigo execute passos desprotegidos. Manter limite final de arquivo de 8 MiB, clonagem profunda, leitura inválida recusada e escrita atômica. A rota densa de 22 MB não cabe simplesmente dentro desse limite; avaliar compressão/seleção/armazenamento e privacidade antes de escolher formato.

Não ampliar o `CameraPulseRuntime` pequeno para aceitar sete segundos: usar runtime próprio, com contexto, tempos, soltura, cancelamento e permissão separados. Preservar a segunda confirmação manual e a verificação final nova, associadas à mesma vaga/macro/janela. Tornar explícita a identidade `ready.Index == index` é uma melhoria sugerida para revisar nessa integração, não uma correção já feita.

O modo com apenas endpoints deve continuar rotulado como ensaio supervisionado. Para utilização mais autônoma, estudar checkpoints visuais por trecho e interrupção segura sem iniciar cliques quando houver divergência. Nenhuma modalidade deve habilitar câmera em Fluxos automaticamente por conter arquivos novos no projeto.

Antes de distribuir: regressões de v1/v2/envelope/importação/exportação/cópia, falhas em todas as fronteiras de RMB e foco, segunda confirmação, tamanho de arquivo, JPEG inválido, helper ausente, cancelamento real, testes nativos do monitor e Windows 10/11 x64. Uma suíte simulada passando não substitui a confirmação dessas fronteiras reais.

## Perguntas para discutir com o Claude

- Qual erro angular/visual realmente quebra os alvos deste Fluxo? A correção traz benefício mensurável ou só complexidade?
- É suficiente uma verificação ou guia visual manual, sem movimentar a câmera?
- A entrada é reproduzível em novas partidas com posição/zoom constantes? Como distinguir mudanças de spawn, câmera e zoom sem ler o estado interno do jogo?
- Quais marcos/cantos do caminho sobrevivem ao giro, efeitos e outro jogador sem confundir padrões repetidos?
- Vale continuar a abordagem por recortes, usar pontos locais/distribuídos ou combinar ambos? Como medir pose e erro nos alvos, não apenas identidade do mapa?
- Como validar e limitar Raw Input versus `SendInput` na configuração real, sem tratar contagens como ângulos?
- Qual modalidade e formato mínimos são compatíveis com arquivos antigos, limite de tamanho, privacidade e manutenção por uma pessoa?
- Quais testes reais faltam antes de chamar o modo de automático e quais limites ficarão explicitamente fora do suporte?

## Como retomar sem depender da memória do chat

Ler este arquivo primeiro. Depois ler os relatos históricos conforme a cronologia e o `CameraGestureReplayLab-LEIA-ME.md`. Inspecionar os fontes atuais e os hashes da entrega; não executar os comandos ativos dos relatos antigos apenas porque estão documentados.

O histórico de câmera está preservado. Nenhum macro, Fluxo, configuração ou executável foi alterado por esta consolidação; não houve teste novo no jogo. A consulta de processos no início desta rodada não encontrou as ferramentas manuais de câmera em execução. A beta instalada não foi desabilitada/desinstalada nem houve mudança de versão: esta é uma pausa de trabalho, não uma mutação do aplicativo.

Quando o usuário quiser voltar, obter nova orientação sobre a modalidade desejada e preparar uma sessão nova. As fotos, referências e permissões antigas não dispensam conferir novamente foco, janela, jogo, posição, zoom, ponto e estado do macro.
