# MacroTouch 3.5.13 entrega da prévia guiada

Entrega de 07/10/2026 para o usuário e a próxima revisão técnica. Implementa a organização aprovada no estudo `ESTUDO-PREVIA-E-IDENTIDADE.md`, na opção **Janela guiada**. A versão está na pasta `Desktop\MacroTouch - versões\MacroTouch 3.5.13`; o atalho **MacroTouch 3.5 (nova)** já aponta para ela.

## O que mudou

- **Prévia por trecho:** mostra Agora e as reações disponíveis desde o início, sem precisar fingir que o macro terminou. Cada alternativa tem miniatura, nome e consequência. Ao selecionar, Reconhece, Faz e Depois ficam juntos; Seguir este caminho avança um contexto. Anterior e Voltar ao início continuam sendo navegação, nunca comandos ao jogo.
- **Contexto fiel:** distingue macro temporário de resposta e macro de destino, executar uma vez e continuar aguardando, continuar versus reiniciar, retorno ao ancestral, reações gerais e recuperação. A espera de chegada do principal não é apresentada como espera inicial.
- **Edição reaproveitada:** Editar reação fecha a prévia e seleciona o item no editor existente. Voltar à prévia resolve o rascunho e relê o arquivo salvo. Aplicar entra no histórico já existente; Cancelar não grava. Se um ramo foi removido, desativado ou ficou incompleto, o retorno explica o contexto válido e não pula entradas impossíveis. Trocar de fluxo limpa o marcador.
- **Janela consistente:** Fechar prévia e Esc, fundo ofuscado e proprietário escurecido; não há minimização independente. A política também bloqueia o comando nativo de minimizar nesses dois diálogos, sem mudar a janela principal ou outros visualizadores.
- **Leitura e tamanho:** navegação fixa no rodapé, cards opacos mesmo sobre fotografia, corpo rolável, passos e imagem ampliada sob demanda. Os cards empilham em largura menor. A janela é limitada à área útil do monitor proprietário; miniaturas usam cache reduzido e imagens são descartadas ao trocar/fechar.
- **Diagnóstico:** cards separados para configuração salva, execução atual e registros anteriores, com recorte salvo, ação e destino, detalhes recolhíveis e Fechar diagnóstico. Falha no leitor não conserva score antigo; rodada encerrada e assinatura antiga não viram observação atual.
- **Identidade:** o M fornecido pelo usuário está no executável, trilho e cabeçalhos da marca. O PNG é incorporado; o app não depende da pasta Downloads. Os ícones de jogos e indicadores funcionais de gravar, rodar e parar foram preservados.

Não foram criados outro motor, editor paralelo, formato de arquivo ou mecanismo de câmera. O mapa e suas ramificações permanecem. A prévia não captura a tela, não executa macros e não afirma que o jogo aceitou uma ação.

## Verificação

| Verificação | Resultado e evidência local |
| --- | --- |
| Compilação do executável | `build.ps1 -Check` passou; build isolado da entrega também passou. |
| Suíte completa final | **636/636 grupos**, com estilos visuais de produção. `tests/evidence/3.5.13/full-02.txt`. São 39 grupos novos sobre a base de 597. |
| Grupo dirigido anterior à última rodada | **65/65**, `directed-07.txt`. A suíte completa posterior contém os ajustes finais. |
| Modelo guiado | 15 grupos novos e 11 legados; **7/7 mutações detectadas**. `model-check/mutation-results.json`. |
| Edição e retorno | 4 grupos; **3/3 mutações detectadas**, uma falha direta por mutação. `preview-return-check/return-mutation-results.json`. As asserções ficam fora do callback capturado pela aplicação. |
| Marca e janela | Baseline 3 grupos e **4/4 mutações detectadas**, uma falha por mutação. `brand-dialog-mutations/results.json`. |
| Diagnóstico | Baseline 6 grupos e **3/3 mutações detectadas**, uma falha por mutação. `diagnostic-mutations/results.json`. |
| Interface renderizada | Temas claro/escuro, escalas 100/125/150 simuladas, janela curta, nomes longos, recorte ampliado, Fechar/X/Esc, ausência de minimizar e descarte. PNGs em `screens/`. Foram inspecionadas imagens representativas das duas telas e dos dois temas. |
| Motor e dados | Comparação dos fontes em `source-comparison.json`: Player, PlayerFlow, Recorder, Adb, Flow, MainForm e AppIcons não foram alterados. |

Os caminhos de evidência da tabela, quando abreviados, são relativos a `tests/evidence/3.5.13/`. Mutações foram feitas em cópias isoladas, não revertendo arquivos de produção. Os 17 mutantes compilaram e foram rejeitados pelo teste correspondente; isso não prova ausência de todo defeito.

Registros intermediários foram conservados. A primeira suíte completa parou após 484 grupos porque um teste antigo exigia rolagem mesmo quando o conteúdo compactado já cabia. O teste agora expande um recorte real antes de exigir rolagem. Comparações de JSON em testes novos foram normalizadas com `HistoryJson`, preservando campos, valores e ordem de listas. A execução final completa é `full-02.txt`, não os registros intermediários.

## Entrega e preservação

`tests/manual/deploy3513.ps1` compilou em uma pasta isolada, congelou e reconferiu 106 entradas do build, montou o ZIP e verificou os hashes de cada entrada. Não usou o `package.ps1` antigo, que ainda inclui componentes da câmera beta.

- **465 arquivos pessoais** copiados e conferidos individualmente. Os **469 arquivos** da 3.5.12 ficaram intactos; a pasta nova contém os mesmos dados mais os quatro arquivos novos do programa.
- ZIP em `Desktop\MacroTouch - versões\zips\MacroTouch-3.5.13.zip`, com apenas EXE, configuração do EXE, LEIA-ME e hashes. Sem macros, fluxos, gravações ou componente de câmera.
- Apenas o atalho **MacroTouch 3.5 (nova)** foi atualizado, com backup. O atalho 2.9.16 e o executável da raiz dos fontes foram preservados.
- O logo original de Downloads permaneceu intacto. SHA-256 do PNG original e da cópia: `60A8A2478E1D127D3BD32890E156A4748016C94EE0CA956C4314D90B3609C512`.
- SHA-256 do EXE entregue: `111EFA117CC26F282774E055286814896F8953475A78884659ECC7E5F358617A`.
- SHA-256 do ZIP: `2DDAED8435839F2BACF5579C34DA715F1F9A2116487145A45BE209330FA59170`.

Inventários completos, destino e backup do atalho: `tests/evidence/3.5.13/deployment.json` e sua pasta de execução. O fluxo original Evento fogo conserva SHA-256 `9667F06D979C694543954B13CF40331CC8CABABB9D77EDA1FFFB099D1D20CCC6`.

## Limites e teste do usuário

A 3.5.13 foi aberta e sua árvore de acessibilidade mostrou a página Fluxos, Evento fogo e o acesso à nova prévia. A captura externa da janela falhou com `FrameArrived timed out` e `window capture timed out`; a tentativa de abrir a prévia por acessibilidade não prosseguiu por `coordinate input geometry is unavailable`. Portanto, a navegação manual na cópia entregue **não está validada ao vivo**. Não foi desativada nenhuma proteção de captura para contornar essa limitação. As verificações de layout/ownership foram realizadas nas janelas de teste da aplicação.

Windows 11 físico, múltiplos monitores físicos e uma rodada longa real de Roblox não foram testados nesta entrega. A prévia explica a configuração, mas não substitui ensaio de reconhecimento, foco, tempos e tolerância dos cliques no jogo. Nenhum macro pessoal foi executado e nenhum comando foi enviado ao Roblox.

Para conferir: abra **Fluxos → Prévia do fluxo**, selecione **Passo 1** e veja a resposta **Colocar OFC** separada do destino **Posi 1 OFC**. Explore Anterior e Seguir este caminho. Se quiser mudar algo, use Editar reação e depois Voltar à prévia. Fechar prévia retorna à página de Fluxos.
