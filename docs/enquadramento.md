# Enquadramento e referências visuais

Implementação e critérios de evolução, atualizados em 23/10/2026 para o MacroTouch 3.5.22.

## Corte implementado

Retomar o enquadramento em etapas: referência visual para reencontrar a vista, medição dos pontos importantes e, depois, correção automática de pequenos desvios. Para cliques de colocação no chão, comparar também a alternativa de adaptar os pontos à imagem atual. A prioridade continua sendo preparar a câmera antes do macro; não corrigir continuamente movimentos que o próprio macro pretende fazer.

Implementados nesta rodada: foto por macro/ocorrência, editor transacional com até 32 marcadores nomeados, guia transparente no PC e comparação manual entre duas fotos. O solver projeta pontos do mesmo plano e mostra erros de reservas/alvos; não participa da execução. A câmera automática permanece desativada. Os resultados históricos abaixo são registros consultados, não medições refeitas nesta rodada.

Para usar: **Controle > Detalhes > Guardar enquadramento**, ou selecione uma etapa em **Fluxos** e abra a mesma ação nos detalhes. Captura e guia exigem macro PC vinculado à área cliente e nenhuma execução/gravação em curso. Uma referência existente pode ser vista/removida mesmo sem vínculo. A comparação é um ensaio avançado, não reconhecimento automático.

O guia fecha ao perder foco, mudar PID/janela ou redimensionar o jogo. A imagem não é esticada; exige a mesma área cliente. Capturar novamente fecha o guia e torna as janelas próprias transparentes durante a foto, restaurando-as em `finally`. Não envia cliques, teclas ou movimentos; não lê memória do jogo.

Permanecem pendentes: captura automática ao iniciar gravação, pontos vinculados aos passos, reconhecimento automático de correspondências, giro/zoom automático e preparação ativa por etapa. A comparação atual usa marcações manuais temporárias e não salva uma autorização de execução. Não reativar a beta antiga como atalho para esses recursos.

O primeiro recurso pode ser útil mesmo que a automação posterior não atinja a precisão necessária: uma foto/guia permite lembrar o enquadramento sem depender da memória. A implementação ativa deve avançar somente com evidência nos alvos do macro.

## O que sabemos hoje

| Evidência | O que sustenta | O que não sustenta |
| --- | --- | --- |
| Laboratório histórico: propostas offline e pulsos supervisionados | Houve correção local em uma sessão e cenário específicos. | Validação completa do runtime da beta ou recuperação geral em qualquer partida, câmera ou computador. |
| Duas rotas ensinadas reconhecidas, mas com finais cerca de 61,8 px diferentes | Reconhecer o cenário e a continuidade do giro não equivale a chegar ao enquadramento desejado. | Que repetir um giro gravado sempre corrige a câmera. |
| Observação de 01/10: cenário reconhecido, desvio mediano de aproximadamente 39,22 px, nenhuma entrada enviada | Existia uma recusa quando a evidência de pose não bastava. | Diagnóstico de qual combinação de rotação, zoom ou posição causou o desvio. |
| Fotos reais com piso visível e muitos efeitos do personagem | Há material para investigar referências estáticas e o plano do chão. | Precisão de colocação das unidades ou resistência a todas as oclusões. |
| Testes atuais de formato, solver e guardas | Há contratos e infraestrutura reaproveitáveis. | Validação ao vivo da futura implementação ou funcionamento comprovado no Windows 11. |

A beta não pode simplesmente ser ligada. `src/CameraProfile.cs` exige `fixed1366x705-v1`, sete regiões e um retângulo específico de piso. `src/MainForm.Shell.cs` mantém `CameraBetaShown = false`. `src/MainForm.Camera.cs` e `src/MainForm.FlowRun.cs` restringem o recurso a macro isolado e recusam seu uso nos fluxos. Essas restrições pertencem ao contrato antigo e devem continuar válidas.

Não foi medida a margem real dos cliques de colocação. Os valores antigos de 2,5, 15 e 25 px atendiam decisões diferentes; nenhum deles é uma tolerância universal para colocar unidades.

## Experiência e evolução prevista

### 1. Guardar e reencontrar a vista

Adicionar um card recolhível **Enquadramento** nos detalhes do macro e da etapa do fluxo, usando os componentes visuais existentes. A configuração comum terá apenas:

- **Guardar referência**: captura a área interna do jogo e permite confirmar a imagem.
- **Mostrar guia no jogo**: sobrepõe a referência com transparência regulável; contornos das regiões escolhidas podem ser uma segunda apresentação.
- **Substituir** e **Remover referência**, com confirmação adequada quando necessário.

O guia mostra a imagem na posição gravada, mapeada à área cliente. Não a deformar automaticamente para encaixá-la na vista atual: isso esconderia justamente o desvio que a pessoa tenta corrigir. Projeção de pontos será outro modo, identificado como tal. Uma janela com tamanho/proporção incompatíveis precisa de aviso; esticar a imagem não comprova equivalência do enquadramento.

Durante a visualização, o guia não toma foco nem intercepta mouse/teclado. A pequena barra de controle fica fora da região útil sempre que possível. Edição de pontos acontece na foto estática dentro do editor. O guia fecha quando o jogo deixa de ser a janela alvo; a barra permite fechá-lo explicitamente. Atalho global próprio ainda não foi acrescentado.

Para macros novos, oferecer **Guardar enquadramento ao gravar**: escolher/vincular a janela, preparar a câmera, capturar uma imagem estável, emitir o sinal de início e então começar a gravação normal. Não fotografar dentro do hook de teclado/mouse nem chamar a imagem posterior ao primeiro movimento de referência inicial. Para macros existentes, guardar a referência explicitamente; ela não pode ser reconstruída com certeza só a partir dos cliques antigos.

### 2. Referências por etapa e pontos nomeados

No fluxo, o card pertence à ocorrência selecionada. Exemplo: **Spawn** antes do início e **Frente do portal 6** depois da caminhada. No mapa basta um indicador discreto; não criar uma nova árvore de configuração.

Oferecer pontos como **Unidade 1**, **Unidade 2** e **Botão iniciar**, com tipo explícito: posição fixa da janela, relativa à imagem ou relativa ao chão. Um botão de HUD não deve receber a transformação do chão. No primeiro corte, pontos nomeados podem servir apenas à edição: mover o ponto atualiza atomicamente os passos vinculados, mantendo a execução atual por coordenadas.

A prévia guiada pode mostrar a referência da etapa e os destinos previstos, deixando claro quando se trata de configuração estática ou medição real. Não apresentar uma simulação visual como prova de que o jogo aceitará a colocação.

### 3. Ajuste automático experimental

Quando as medições permitirem, acrescentar **Ajustar pequenos desvios**. Inicialmente o usuário deixa personagem, zoom e câmera próximos da referência; o aplicativo mede, aplica um movimento curto e verifica novamente. Ao terminar, mostra o resultado e espera confirmação antes de rodar, preservando a decisão já aprovada para a beta.

Uma câmera virada completamente para trás fica fora desse primeiro alcance. Nessa situação o guia auxilia a aproximação manual. Giro de 360°, busca ampla, zoom automático, recuperação da posição do personagem e estabilização contínua exigem estudos separados.

## Arquitetura e propriedade dos dados

`VisualReference` e `VisualReferencePoint` são os metadados assistivos implementados. `ReferenceProjection` recebe pares manuais e devolve diagnóstico; `ReferenceComparisonForm` apresenta a medição, sem ligação com o executor. A tabela abaixo mantém o contrato mais amplo previsto para a fase ativa.

| Elemento | Conteúdo e responsabilidade |
| --- | --- |
| Referência visual | ID e versão, imagem, dimensões originais, identidade do aplicativo, regiões incluídas/excluídas e sistema de coordenadas. Não concede permissão de movimento. |
| Contexto da etapa | Referência associada ao início, a `FlowNode.Id` ou à ocorrência de uma ação de reação. Inclui o modo escolhido: guia, ajuste obrigatório ou pontos adaptativos. |
| Ponto nomeado | ID estável, referência/contexto, tipo de coordenada, posição e, quando aplicável, região aceitável para o alvo. |
| Medição transitória | Referência e captura utilizadas, correspondências, modelo, área sustentada pelos pontos, validações locais e motivo de recusa. Não é salva como autorização portátil. |
| Autorização transitória | Janela/PID, geometria, documento/etapa, versões, geração da sessão e observação recente. Só vale naquele contexto e após as guardas necessárias. |

Uma referência padrão pode pertencer ao macro isolado. Dentro do fluxo, a referência pertence à ocorrência: alterar o spawn de um fluxo não pode alterar silenciosamente outro fluxo que utiliza o mesmo macro. **Usar referência do macro** deve copiar explicitamente os dados para a ocorrência; não criar herança dinâmica invisível. Ações de reação que rodam macros também precisam dessa propriedade, pois nem todas são nós do mapa.

Não reutilizar `Macro.Camera` para uma foto auxiliar. Hoje esse campo altera a compatibilidade e os requisitos de execução. Referência apenas assistiva deve ser metadado opcional; se estiver inválida, a visualização é recusada com diagnóstico, sem transformar um macro comum em outro tipo de execução. Já ajuste obrigatório ou clique adaptativo precisam de um novo formato protegido: versões antigas devem recusar a execução, não ignorar campos e clicar nas coordenadas antigas.

Reutilizar o princípio dos envelopes de `src/Macro.cs` e das versões/chaves de `src/Flow.cs`, preservando leitores e testes dos formatos anteriores. Proteger tanto o arquivo local quanto o pacote exportado. Referências inválidas não podem ser silenciosamente removidas quando constituem pré-requisito da execução.

Imagens acompanham o documento/pacote, sem depender da pasta de gravações ou de caminhos absolutos. Neste corte cada referência contém seu JPEG/base64; não há deduplicação nem redimensionamento. Essa representação preserva os caminhos existentes de clone, histórico e exportação. Compartilhamento de buffers/tabela por ID fica para uma otimização medida, sem alterar o formato prematuramente.

Limites aplicados: JPEG de 2 MiB, 4096 px por lado, 8 milhões de pixels, 32 pontos e nomes de até 80 caracteres. Cabeçalho/dimensões são conferidos antes do GDI. Permanecem 8 MiB por macro e 24 MiB por fluxo, contabilizando JSON/base64; excesso recusa salvar sem substituir o arquivo anterior. Não incorporar vídeos ou rotas inteiras. Uma foto inválida produz `VisualReferenceWarning`, separado dos avisos que recusam a execução comum. O editor permite substituí-la/removê-la, sem renderizá-la.

O histórico do fluxo já guarda snapshots completos e possui orçamento de 32 MiB. Medir seu custo com imagens; compartilhar buffers imutáveis ou rever a representação somente se houver necessidade demonstrada. O editor de passos, porém, salva e desfaz apenas `List<Step>` (`src/MainForm.cs`, `src/EditorForm.cs`). Antes dos pontos vinculados, mudar seu resultado para uma transação completa de passos, referências e vínculos. Cancelar, desfazer, copiar e salvar não podem produzir metadados órfãos. Usar IDs estáveis, não índices da lista.

## Reutilização e separação de responsabilidades

| Base atual | Aproveitamento e limite |
| --- | --- |
| `GameViews.cs`, `MainForm.Flows.cs`, `CleanGrab` | Seleção de janela e captura da área cliente. A entrada atual exige macro não vazio: preparar referência antes da gravação precisa de uma sessão baseada no alvo, sem enfraquecer as regras da captura de reações. |
| `CaptureTool.cs`, `Overlay.cs` | Estilo, desenho e edição de regiões/pontos. A captura de reação tem limites de recorte próprios; não reaproveitar esse fluxo como captura de cena inteira sem distinguir os propósitos. |
| `KeysOverlay.cs`, `Native.cs` | Janela passiva, passagem de clique e exclusão da captura. Confirmar a ausência do guia na imagem; se não funcionar, ocultar, esperar uma captura nova e só então medir. |
| `WindowGeometry.cs` | Coordenadas foto/cliente/tela, janela movida e DPI. Escala de janela não resolve perspectiva 3D. |
| `MainForm.Camera.cs` | Conceito de autorização ligada ao contexto, confirmação e cancelamento. Não retirar as restrições antigas para habilitar fluxos novos. |
| `CameraVisionController.cs`, auxiliar histórico | Parser, medições e controle local como referência de implementação. Substituir regiões fixas por dados ensinados e testar o novo contrato separadamente. |
| `FlowEditHistory.cs`, `FlowLibrary.cs`, prévia/diagnóstico | Histórico, compartilhamento e explicação do estado. Ampliar os caminhos existentes em vez de manter sistemas paralelos. |

Separar captura, estimativa visual, decisão de elegibilidade e envio de entrada. O auxiliar de visão recebe imagens/dados e devolve medições; não escolhe janelas nem envia comandos. O protótipo inicial deve funcionar com fotos salvas e sem dependência do executor de macros ou de `CameraPulseRuntime`. Não incluir opção oculta que habilite movimentos nesse protótipo.

## Experimento geométrico antes de automatizar

### Pergunta que o ensaio precisa responder

Com personagem no mesmo lugar, mesmo zoom e pequenas diferenças de câmera, conseguimos relacionar as imagens com erro suficientemente pequeno **perto de cada local de colocação**? E esse resultado se repete em novas entradas na partida?

Uma homografia relaciona vistas de um plano; não representa genericamente objetos em diferentes profundidades. A câmera de terceira pessoa pode orbitar o personagem, deslocando também seu centro óptico. Portanto, o modelo global antigo que inclui telhados e paredes não deve virar automaticamente o modelo dos cliques no chão. Referências: [OpenCV sobre homografia](https://docs.opencv.org/4.x/d9/dab/tutorial_homography.html) e [geometria de múltiplas vistas do MIT](https://visionbook.mit.edu/homography.html).

Linhas dos caminhos ajudam quando possuem cantos e cruzamentos identificáveis. Um ladrilho repetido ou uma linha paralela isolada pode corresponder ao trecho errado. Excluir HUD, avatar, portais animados, unidades e superfícies de outra altura; uma calçada elevada pode ser outro plano.

### Primeiro ensaio, somente em imagens

1. Escolher duas fotos reais, delimitar o mesmo plano de chão e marcar correspondências manualmente. Começar com seis pontos de ajuste e quatro reservados, distribuídos perto das áreas de interesse; é um desenho inicial de experimento, não um requisito definitivo de produto.
2. Marcar os destinos verdadeiros e as regiões aceitáveis das unidades na segunda foto, sem utilizá-los para ajustar o modelo. Registrar também incerteza/discordância da marcação manual.
3. Estimar a transformação e desenhar os pontos previstos. Recusar pontos quase alinhados, pouca cobertura, extrapolação e soluções ambíguas. Quatro pares são o mínimo matemático, não validação: um encaixe perfeito nos mesmos quatro pontos não prova generalização. [OpenCV: correspondências e RANSAC](https://docs.opencv.org/4.x/d1/de0/tutorial_py_feature_homography.html).
4. Medir erro por alvo e por ponto reservado. Separar partidas/sessões para ajuste de limiares e avaliação final; não usar quadros vizinhos como se fossem tentativas independentes.
5. Se o modelo manual funcionar, comparar AKAZE, já utilizado no acervo, e ORB sobre os mesmos casos. Medir falsos aceites, casos recusados, cobertura dos alvos, latência e memória. Muitos matches não bastam.
6. Depois executar a projeção ao vivo, só desenhando os destinos. Só uma fase posterior poderá enviar cliques ou corrigir a câmera.

Se até as correspondências manuais produzirem destinos ruins, interromper a automação dessa hipótese e investigar plano incorreto, paralaxe, terreno ou referências inadequadas. Trocar o detector não resolve um modelo geométrico errado.

Separar três estados: **cenário reconhecido**, **transformação estimada** e **alvo utilizável**. Não mostrar “98% de confiança” como se a proporção de matches fosse probabilidade de acertar a unidade.

### Margem dos cliques

A distância do ponto previsto à borda da área aceitável deve comportar a incerteza local da projeção, marcação, arredondamento/DPI, variação de posição configurada e mudança entre captura e ação. A região aceitável desenhada na foto ainda precisa de confirmação no jogo. Não usar a mediana global do cenário como limite superior do erro de cada clique.

O calculador histórico `CameraClickMargin.cs` recebe limites de erro fornecidos pelo chamador; não os descobre. Também não é um certificado pronto para homografia. Para liberar execução, é necessário definir e validar um critério conservador por alvo, incluindo casos negativos. Percentis medidos são evidência empírica, não garantia para qualquer imagem futura.

## Duas evoluções possíveis após a medição

### A. Pequeno ajuste da câmera — prioridade

Calibrar a resposta visual a movimentos curtos horizontal/vertical na região ensinada, com o modo de câmera e zoom previstos. Medir depois de cada pulso, esperar a imagem estabilizar e decidir novamente. Limitar amplitude por pulso, deslocamento acumulado, número de tentativas e duração; fixar esses limites a partir dos ensaios, sem ampliar os limites antigos para transformar um pulso em giro longo.

Interromper diante de piora, oscilação, falta de sobreposição, mudança de foco/geometria/contexto, intervenção física ou ausência de evidência. Antes de cada pulso, conferir janela/PID, área de arraste, estado dos botões e parada de emergência. Após tentar pressionar o botão, garantir o caminho de soltura mesmo se o foco mudar; não restaurar o cursor após uma falha de contexto.

No final, recapturar e validar novamente os alvos. O fato de ter enviado o movimento calculado não confirma o resultado. A primeira versão ativa continua supervisionada, com confirmação antes de rodar.

### B. Adaptar somente os cliques do chão — alternativa condicionada

Se a câmera já permitir ver a região necessária, pode ser melhor manter a vista e projetar os pontos nomeados no piso atual. Aplicar somente aos passos que escolheram esse modo; não transformar teclado, HUD, arrastes ou todos os cliques de um macro indiscriminadamente.

Se um ponto adaptativo perder sua referência, não recorrer silenciosamente ao ponto fixo antigo. Recusar aquela preparação/ação com motivo claro. Uma homografia pode absorver também deslocamento do personagem: ela não prova que a caminhada gravada continuará correta.

Não combinar as duas correções automaticamente. Depois de mover a câmera, descartar a transformação anterior e obter outra captura. A comparação prática decidirá se o modo adaptativo traz benefício suficiente para entrar no produto; a referência e a medição são comuns às duas alternativas.

## Integração futura com a execução do fluxo

Cada etapa prepara seu próprio contexto antes do primeiro passo que depende dele. Caminhada, teleporte, rotação, zoom, troca de janela, mudança de geometria ou edição da referência invalidam a preparação anterior. Eventos conhecidos do aplicativo podem invalidar explicitamente; alterações externas exigem nova observação. Nem todo movimento do personagem ou mudança de zoom é distinguível só pelos pixels: mesmo spawn/zoom é uma precondição do primeiro experimento, não uma capacidade já comprovada de detecção.

Não ajustar enquanto há tecla/botão segurado ou um gesto em andamento. Para a primeira integração ativa, admitir somente fronteiras ociosas explícitas; casos com entrada segurada devem ser recusados. Incluir a ocorrência da reação quando esta executa um macro, não somente os nós principais.

Uma autorização não sobrevive à troca de etapa, versão da referência, macro, janela/PID, geração ou geometria. Revalidar a atualidade da captura antes de agir e descartar resultados atrasados de tarefas canceladas. Reutilizar a mesma foto antiga não comprova que a tela permaneceu igual; falha de captura é estado desconhecido.

Se o ajuste falhar, interromper movimentos e liberar entradas. A recuperação automática já configurada só pode ser utilizada se tiver contexto próprio validado ou ações que não dependam da câmera desconhecida. Não iniciar cegamente um macro de “voltar ao início” que depende da posição que acabou de ser recusada. Execução totalmente desacompanhada ficará para uma fase posterior à confirmação experimental.

## Desempenho, distribuição e privacidade

- O guia de imagem não precisa trazer o componente de visão. Contornos podem ser pré-calculados no salvamento, sem análise contínua da tela.
- Para a visão, reaproveitar inicialmente o empacotamento isolado e versionado do estudo: OpenCvSharp4/runtime slim `4.13.0.20260627`, após revalidação. O app é .NET Framework 4.8; a família atual OpenCvSharp5 exige .NET 8+. Não atualizar automaticamente para `latest`. [Projeto OpenCvSharp](https://github.com/shimat/opencvsharp), [pacote 4 utilizado](https://www.nuget.org/packages/OpenCvSharp4/4.13.0.20260627).
- O runtime histórico ocupa aproximadamente **54,24 MiB instalado**; a antiga estimativa de 20–40 MB não descreve esse artefato. Medir ZIP, tamanho instalado, dependências nativas e memória da nova distribuição. Preservar notices, versões e hashes.
- Primeira atuação visual: PC/Windows 10 e 11 de 64 bits. Não exigir mudança de plataforma do app inteiro apenas para o guia. Emulador e outras combinações são escopos separados.
- Uma análise por vez, fora da UI, descritores da referência em cache e fila de tamanho um, mantendo somente o pedido mais recente. Começar sob demanda; sem vídeo/GPU permanente. Descartar corretamente bitmaps e objetos nativos.
- Medir inicialização, p50/p95, memória máxima e repetição de sessões. Alvo inicial de UX: tentar análise em até cerca de 500 ms por quadro de 1366×705, sem declarar esse valor já alcançado. Medir o custo de iniciar o processo antes de optar por worker persistente; não abrir um processo a cada poucos milissegundos.
- Fotos e processamento locais, sem envio à internet. Ao exportar, informar que o pacote contém as referências visuais. Não exportar caminhos absolutos, PID, cache, calibração local ou autorizações de execução. Importação nunca ativa movimento automaticamente.

A exclusão de janelas da captura depende do caminho de captura e da versão do Windows. `WDA_EXCLUDEFROMCAPTURE` existe desde Windows 10 2004; testar de fato e usar ocultação/recaptura quando necessário. [Microsoft: SetWindowDisplayAffinity](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowdisplayaffinity).

## Ordem de implementação e condições para avançar

| Fase | Estado nesta versão | Entrega e condição para avançar |
| --- | --- | --- |
| 1 | Implementada; provas locais em Windows 10 | Referência por macro/ocorrência, captura e guia passivo. Guardar, substituir, cancelar e exportar/importar sem modificar execução; manter foco, passagem de clique e captura limpa. Validação física de Windows 11 continua pendente. |
| 2 | Parcial: marcadores sem vínculos | Pontos nomeados e edição transacional. Antes de vincular passos, garantir mover/inserir/reordenar/copiar/desfazer sem órfãos ou alterações ocultas em macros compartilhados. |
| 3 | Parcial: duas fotos e pares manuais | Projeção offline, depois ao vivo sem entrada. Falta medir erro nos alvos de sessões independentes, cobertura/latência/memória e reconhecimento automático. |
| 4 | Não implementada | Pequena correção supervisionada. Exige melhora real após pulsos, margens locais verificadas, cancelamento/foco/soltura testados e confirmação antes de rodar. |
| 5 | Não implementada | Preparação ativa por etapa e possíveis pontos adaptativos. Exige formatos protegidos, contexto invalidado corretamente, nenhum fallback a coordenadas antigas após recusa e execução longa acompanhada. |

O ensaio offline da fase 3 pode ser iniciado antes de terminar a fase 2, usando pontos de teste independentes do editor. Isso permite decidir a viabilidade sem construir antecipadamente toda a integração de execução.

### Validação mínima por domínio

- **Dados/edição:** imagem inválida ou excessiva, versão desconhecida, referências órfãs, cancelamento, undo/redo, macro compartilhado, cópia e importação/exportação. Leitor antigo deve recusar novos requisitos de execução; ignorar foto meramente assistiva não pode alterar inputs.
- **Visão:** piso repetido, regiões alinhadas/concentradas, alvo fora da área sustentada, outro nível de terreno, outro mapa/etapa, iluminação, efeitos, HUD/menu e outro jogador ocultando referências. Pouca evidência deve gerar recusa, não necessidade de impedir o amigo de entrar.
- **Contexto:** sessões novas, pequenos desvios nos dois eixos, mudança de zoom/posição, caminhada, teleporte, foco/PID/janela, resize, resultados atrasados e captura falha. Separar conjuntos por partida e reservar casos sem uso na escolha de limiares.
- **Desktop:** 100/125/150/200% de DPI, coordenadas negativas, troca entre monitores, exclusão/ocultação do overlay e restauração do estado de UI. Testes reais em Windows 10 e Windows 11; APIs semelhantes não substituem essa prova.
- **Atuação:** helper ausente/travado, botão físico já pressionado, emergência, cancelamento durante o gesto, Down recusado, falhas de soltura e mudança de foco após Down. Mutações direcionadas nas guardas devem derrubar as asserções correspondentes, sem contar erro de compilação/ambiente como prova.
- **Integração final:** macros comuns, autoclique, fluxos, reação que roda macro, gravação, prévia, importação, embalagem sem componente opcional e sessões repetidas. Rodar testes do domínio durante o trabalho e os gates abrangentes após estabilizar o lote.

Os testes atuais cobrem envelope, parser/solver e política/guardas da UI. A prova com imagens/helper externo é opcional no runner. Existem 14 grupos históricos de `CameraPulseRuntimeChecks.cs` fora do repo atual; adaptar e registrar os relevantes no executor normal antes da integração ativa. Um `SKIP` de fixture externa não valida a nova visão.

Com 16 GB de RAM, manter uma execução pesada por vez. Não carregar as centenas de imagens antigas de uma vez; selecionar pequeno conjunto representativo e aumentar conforme a pergunta do experimento. A implementação atual usa testes sintéticos e fixtures locais pequenas; não depende do helper histórico nem de novas bibliotecas.

## Outras melhorias, depois do primeiro marco da câmera

Os IDs e a lista viva permanecem em [IDEIAS.md](../IDEIAS.md). Não juntar tudo numa única alteração de motor.

| Ordem sugerida | Ideia | Dependência principal |
| --- | --- | --- |
| 1 | I01: clique da reação acompanha a imagem encontrada. | Reutilizar o comportamento relativo já existente em `StepFind`; preservar ponto fixo e recusar ambiguidade. |
| 2 | I02: confirmar resultado, tentar novamente e recuperar. | Distinguir confirmação, tentativa e nova ocorrência; limites e ações repetíveis explícitos. |
| 3 | I03: gravar/reproduzir rodinha do mouse. | Contrato de passos, editor, formato compatível e decisão de suporte por destino; não equivale a zoom automático. |
| 4 | I04: condições Todas/Qualquer/Não apareceu. | Mesma observação para condições simultâneas; indisponível diferente de ausente. |
| 5 | I06 e I07: assistente de importação e diagnóstico. | Usar referências e motivos de recusa das fases entregues; ampliar os componentes existentes. |
| 6 | I05: OCR local de texto, depois números. | Região explícita, biblioteca/empacotamento e corpus próprios; inválido não vira zero. |

I08, I09 e I10 registram respectivamente enquadramento assistido/pequena correção, pontos nomeados/adaptativos e referências por etapa. A intenção de implementar foi aprovada; os modos ativos continuam condicionados às provas acima. Publicação, monetização, MCP e busca de câmera em 360° não fazem parte deste lote.

## Onde retomar a evidência

### Validação da implementação assistiva

Código novo: `VisualReference.cs` (dados), `VisualReferenceForm.cs` (editor), `VisualReferenceOverlay.cs` (guia), `ReferenceProjection.cs` e `ReferenceComparisonForm.cs` (ensaio), com integração em `MainForm.VisualReference.cs` e `FlowsPage.VisualReference.cs`. O executor de macros não ganhou nenhuma chamada a esses componentes.

Os componentes reutilizam ChromeForm, tema, controles, rolagem e diálogos do sistema visual existente. As telas foram renderizadas e inspecionadas em escala simulada; a comparação mantém as fotos lado a lado quando há largura, com conteúdo rolável e fechamento sempre acessível.

Provas locais de 23/10/2026, Windows 10:

- Seleção de dados/UI/integração, histórico, beta antiga e Controle: **73 grupos passaram**, 1 fixture externa opcional ignorada (`artifacts/test-isolated-20261023-083255-61fc9094/run.json`).
- Seleção final do domínio, incluindo limites físicos de tela, restauração de opacidade e renderização: **26 passaram**, 2 provas de desktop real ignoradas nessa rodada isolada (`artifacts/test-isolated-20261023-084014-9349b1fd/run.json`).
- As duas provas de desktop foram executadas depois no desktop ativo, junto das duas determinísticas: **4/4 passaram** (`artifacts/reference-desktop-20261023.log`). Apenas janelas próprias do teste; nenhum movimento/clique/tecla no jogo. Verificados HWND real, foco, mudança de posição/tamanho, encerramento, estilos passivos e resposta de hit-test. Não equivale a uma partida completa nem a um teste de clique físico no jogo.
- Exclusão da foto: o mesmo caminho de captura usado pelo app viu o guia no controle positivo (diferença RGB média 229,4) e não o viu com a exclusão ativa (0,0). A captura do enquadramento também fecha o guia e torna as próprias janelas transparentes; a cortina foi testada em descarte, exceção e descarte de uma das janelas.
- Imagens sintéticas renderizadas em `artifacts/reference-qa/enquadramento-20261023-084037-5f836e`. A primeira tentativa de QA gerou imagens vazias; a infraestrutura foi corrigida e ganhou uma asserção que exige o conteúdo da foto, não só um arquivo PNG.

### Fechamento e regressões corrigidas

A suíte abrangente executou **782 grupos: 775 passaram e 7 falharam**, com mais 4 opcionais ignorados, em cerca de 15 minutos (`artifacts/test-isolated-20261023-084200-d2489b00/run.json`). Esse resultado inicial não foi tratado como aprovação. Os sete casos foram resolvidos ou repetidos na condição adequada:

- **Gaveta compacta:** o botão novo acrescentava altura e fazia Detalhes voltar a rolar. Enquadramento agora divide uma linha com o ícone da pasta, que conserva descrição acessível e dica. A revisão cruzada encontrou ainda a legenda calculada enquanto o painel estava oculto; a decisão passou para o layout visível, junto da largura. O teste verifica altura, ausência de sobreposição, largura do texto e nomes acessíveis.
- **Vocabulário:** os textos novos do fluxo usavam “etapa”, contrariando o padrão existente. Foram alinhados sem alterar o comportamento.
- **Três provas de captura:** Vigia, exclusão das janelas e Testar agora não obtêm a tela real no desktop privado. As três passaram no desktop ativo; suas falhas não foram suprimidas.
- **Fixture de macro compartilhado:** gravação/pílula e `HoverTick` restauravam a opacidade da janela de teste, que acabava acionando a proteção de visibilidade. Apenas essa fixture ganhou cloaking verificado, inclusive após recriação do handle. As transições, perguntas e a proteção global foram mantidas.
- **Animação da barra lateral:** a falha se repetiu no desktop ativo. Medição temporária mostrou `Changed(false)` consumindo 154,35 ms depois de iniciar uma animação de 140 ms; o probe de desenho consumia aproximadamente 3 ms (`artifacts/test-isolated-20261023-090201-fc287f62/stdout.log`). O salvamento durável agora ocorre antes de `ApplyRail`, como no botão de fixar. Não foram alterados flush, timeouts ou duração da animação. O novo teste exige essa ordem e mantém aviso/configuração em memória quando salvar falha. Toda instrumentação temporária foi removida.

Revalidações finais, sem executar duas baterias em paralelo:

- **58 passaram e 1 falhou** na seleção ativa de dados, editor, integração, desktop, Controle ampliado e regressões (`artifacts/reference-final-active-20261023.log`). A única falha restante era a animação descrita acima; os outros seis casos da suíte abrangente passaram.
- Após corrigir a animação, **4/4 passaram** nos seus três grupos e no da gaveta (`artifacts/test-isolated-20261023-090503-ce54424b`).
- Após as mutações e a restauração, **9/9 passaram** na seleção de animação, gaveta, configurações e seus consumidores (`artifacts/test-isolated-20261023-090625-0089af87`). Não houve outra execução integral: foram repetidos os grupos afetados pelo lote final, preservando os resultados dos domínios não alterados.
- Nomes acessíveis de todos os botões novos, inclusive Guardar/Substituir, foram conferidos. Uma primeira compilação dessa última seleção apontou um nome de propriedade incorreto no teste (`AccessibleObject`); corrigido para `AccessibilityObject` antes da rodada de 58 aprovações.
- QA visual final: `artifacts/reference-qa/enquadramento-20261023-085837-7770ad`, escalas simuladas 100/125/150/200%. Inspecionadas a referência a 100% e as fotos da comparação a 200%, incluindo rótulos dos marcadores corrigidos para acompanhar a escala.
- `tests/manual/PackageRepositoryChecks.ps1` passou: conteúdo exato de quatro arquivos, hashes/versão/ícone, ausência de dados pessoais, recusa de sobrescrita, falha de configuração malformada sem pacote residual e fontes originais preservadas.

Os dois testes opcionais do novo guia foram executados e passaram no desktop ativo. Permanecem não executados o corpus/helper histórico da beta automática e a prova opcional antiga de foreground da pílula; eles não são evidência de aprovação da câmera automática.

Pacote local para validação: `artifacts/MacroTouch-3.5.22.zip`, gerado pelo empacotador da raiz, sem copiar ou substituir a instalação de uso. SHA-256: `EED919FD1AF974F40E589B75B50FDBEE07EB9FC945A59AF76C9BE200F85D6829`. O pacote permanece local, sem publicação de Release. A validação visual pelo usuário continua pendente; o versionamento e o envio das fontes à `main` foram autorizados em 23/10/2026.

Mutações direcionadas, sempre uma por vez, com baseline verde e código restaurado depois:

| Proteção retirada temporariamente | Grupo que falhou | Resultado e registro |
| --- | --- | --- |
| Comparação canônica do fluxo ao salvar a referência | `enquadramento integrado: alteração externa` | 1 falha de asserção por sobrescrita; `artifacts/test-isolated-20261023-083642-663e5027` |
| Fechamento do guia quando o cliente muda de tamanho | `enquadramento UI: guia recusa` | 1 falha: resize proporcional aceito; `artifacts/test-isolated-20261023-083705-420bda87` |
| Exigência de pelo menos duas reservas independentes | `enquadramento: geometria` | 1 falha: reserva única aceita; `artifacts/test-isolated-20261023-083737-01393ee2` |
| Ordem de salvar antes de iniciar a animação, revertida ao comportamento anterior | `3.4.3 item 3: página salva antes da animação` | 1 falha de asserção: animação começou antes do fim do save; `artifacts/test-isolated-20261023-090604-60c9cf16` |
| Legenda vazia da pasta no layout que compartilha a linha com Enquadramento | `gaveta da 3ª rodada` | 1 falha de asserção: pasta compacta manteve legenda; `artifacts/test-isolated-20261023-090609-c864e74f` |

Os testes de persistência exercitam arquivos e exportação/importação reais em pastas descartáveis; os de integração editam a página real com host sem acesso ao runtime. Cancelar não reescreve o arquivo. Início, nó e ação da reação são independentes, entram no histórico e recusam alteração concorrente/execução iniciada durante o editor. Foto órfã continua disponível para remover após perder vínculo ou arquivo do macro. A comparação do macro isolado também usa `JsonCanon`, evitando falsas diferenças por ordem das propriedades.

Ainda não verificados: Windows 11 físico, troca real entre monitores com DPI diferente, margem de colocação no jogo e precisão em novas partidas. A comparação usa pontos manuais; os testes de geometria são sintéticos e não validam reconhecimento automático. Não houve giro de câmera nesta implementação.

Comandos para repetir, um por vez:

```powershell
.\tests\manual\Run-IsolatedTests.ps1 -Only @('referência visual', 'enquadramento', 'histórico do fluxo') -TimeoutSec 240
# Somente com desktop ativo e PC livre; não roda macros nem envia entrada.
$env:MT_REFERENCE_DESKTOP = '1'
.\test.ps1 'enquadramento desktop'
Remove-Item Env:MT_REFERENCE_DESKTOP
```

### Acervo anterior

O repositório atual é a fonte do aplicativo. O acervo abaixo é material histórico externo; não copiar executáveis ou pastas antigas por cima do código atual.

- Consolidado histórico no Git: `git show '1b0b28d^:ESTUDO-CAMERA-CONSOLIDADO.md'`.
- Raiz local do acervo: `C:\Users\Administrador\Documents\MacroTouch-redesenho`.
- Fotos/registros: `tests/evidence/camera-probe`; foram conferidas 74 pastas, 359 imagens e 422 arquivos. Esse volume não representa 74 validações independentes.
- Par inspecionado neste estudo: `20260930-192651-nudge-643f31/before.png` e `after-settled.png`. Pertence à calibração antiga, não ao conjunto independente de aprovação.
- Referência: `20260930-193136-target-dca740`; ensino: `20261001-101929-gesture-c57907d1`; observação recusada: `20261001-105711-gesture-observe-690a2692/evaluation.json`.
- Auxiliar e empacotamento: `tests/manual/camera-vision-helper`; contratos de margem e atuação: `tests/manual/CameraClickMargin.cs` e `CameraPulseRuntimeChecks.cs`.

Antes de implementar cada fase, conferir novamente os pontos de integração e registrar neste mesmo documento a decisão, a seleção de testes e a evidência nova. Manter imagens pessoais e binários fora do Git; usar o histórico para versões do estudo.
