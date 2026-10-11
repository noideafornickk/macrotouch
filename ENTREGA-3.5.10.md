# MacroTouch 3.5.10 UI e UX dos fluxos

Entrega do Codex para o usuário e para uma futura revisão pelo Claude. A mudança é no aplicativo Windows, não apenas na prévia HTML. O mapa continua sendo a navegação principal; a execução de macros e fluxos não foi redesenhada. O estudo da câmera permanece pausado.

## Comportamento implementado

- Um único painel de detalhes acima do mapa, sem cartão sobreposto às ramificações. Recolher mantém nome, resumo e seleção; selecionar outro item não reabre o painel.
- Ampliar mapa esconde os controles secundários. Voltar ao editor restaura os detalhes abertos ou fechados e conserva o zoom exibido e o ponto central observado, inclusive quando a vista vinha de Ajustar.
- Os mesmos controles de edição permanecem vivos ao recolher. Detalhes longos têm rolagem própria; Tab revela o controle focado. Trocar de item começa no topo dos detalhes, sem herdar a rolagem do anterior.
- Rodar fluxo e Ensaiar no jogo continuam explícitos e separados. Só pôr na vaga, Exportar e Lixeira ficam no menu Opções; abrir ou cancelar o menu não executa nem modifica o fluxo. A confirmação e a Lixeira existentes continuam valendo.
- As reações distinguem Quando, Fazer e Depois. As setas indicam prioridade. A espera do principal é nomeada como retorno ou reinício, e a da ramificação como entrada por reação; os valores e a execução dessas esperas não mudaram.
- Fim da linha mantém o texto inteiro, com quebra do grupo de botões quando falta largura. A altura medida e a posicionada usam o mesmo layout, evitando cortes e sobreposição.
- Mostrar no mapa revela a reação recusada mesmo depois de um arrasto para longe. Um arquivo ilegível sai do modo ampliado e mantém as opções seguras acessíveis, sem tentar consertar ou executar o arquivo.
- Voltar ao mesmo fluxo preserva também a vista quando a terceira linha de Limites se fecha. Selecionar um fluxo diferente começa com Ajustar e detalhes abertos.

Recolher, ampliar, selecionar e reposicionar o mapa são mudanças de apresentação: não regravam macros ou fluxos. Edições reais continuam sendo salvas pelo caminho existente. Em telas extremamente baixas ou com avisos longos, a página pode rolar; não há promessa de espaço infinito.

## Arquivos alterados

Produção: `src/FlowsPage.cs`, `src/FlowMap.cs`, `src/NodeCard.cs`, `src/ReactionCard.cs` e um ajuste de altura efetiva das páginas em `src/MainForm.Shell.cs`. Versão em `src/Program.cs` e `app.manifest`; instruções em `LEIA-ME.txt`.

Testes novos: `tests/FlowMapLayoutTests.cs`, `tests/DetailCopy3510Tests.cs` e `tests/FlowWorkspaceTests.cs`, registrados em `tests/RegressionTests.cs`. Os testes antigos das rotas de detalhes e do menu foram atualizados, mantendo as verificações de persistência, confirmação, prioridade e execução. O teste antigo que exigia a legenda Fim da linha não foi relaxado: o layout foi corrigido para fazê-lo passar.

Não houve alteração nesta rodada em Player, Recorder, ADB, reconhecimento visual, formatos, prioridades do motor, recuperação ou atalhos. `CameraBetaShown` continua falso. O pacote estável não inclui o componente experimental camera-vision.

## Validação

Os testes rodam com dados descartáveis em `tests/.bin`, input simulado e janelas de teste. Alguns grupos antigos usam fotos reais da área de trabalho e verificações nativas de foco; isso não equivale a rodar o fluxo real do usuário no Roblox.

- Compilação do executável Windows com `build.ps1 -Check`: sem erros.
- Bateria completa final, incluindo a preservação da vista ao fechar Limites: 520 de 520 grupos passaram (`tests/evidence/3.5.10/suite-final-saida.txt` e `suite-final-resultados.txt`). Uma bateria anterior também passou nos 520 grupos; os registros foram mantidos separados. Fontes e testes foram congelados por hash em `validated-source-inputs.json` e `validated-test-inputs.json`.
- Bateria direcionada final: 20 de 20 grupos passaram, incluindo os 19 grupos novos e o teste opcional com 200 reações e imagens.
- Fotos dos controles de produção geradas por DrawToBitmap em 100%, 125% e 150% simulados: 21 imagens em `tests/evidence/3.5.10/fotos`. Foram inspecionados detalhes abertos, rodapé rolado, painel recolhido, mapa ampliado, principal, ramificação e menu. Não são fotografias de uma execução real no Roblox.
- Quatro mutações em cópias isoladas falharam no grupo esperado, uma por variante: retirar a restauração do viewport; perder a preferência de detalhes ao voltar; reabrir os detalhes ao selecionar; retirar a restauração ao reler o mesmo fluxo com Limites aberto. A cópia de produção não foi usada para as mutações. Registro: `tests/evidence/3.5.10/mutacoes-resultados.json`, com os fontes modificados e saídas em `mutation-sandboxes`.

A rodada inicial acusou conflito de F7 com a 3.5.9 aberta, duas expectativas de interface antiga e a perda real da legenda Fim da linha. O app antigo foi fechado normalmente; as expectativas foram alinhadas ao comportamento aprovado; a legenda foi corrigida. Esses registros iniciais permanecem em evidence, separados dos resultados finais.

## Entrega e preservação

O script `tests/manual/deploy3510.ps1` prepara a compilação isolada, o zip com somente os quatro arquivos de programa, uma nova pasta 3.5.10 com cópia integral da 3.5.9, hashes de todos os arquivos pessoais e a atualização do único atalho novo com backup. Não escreve no executável antigo da raiz do projeto e não usa instalador.

Entrega concluída em 04/10/2026:

- Nova pasta: `C:\Users\Administrador\Desktop\MacroTouch - versões\MacroTouch 3.5.10`.
- Os 578 arquivos pessoais foram copiados e conferidos por SHA-256; os 582 arquivos da 3.5.9 permaneceram inalterados. A nova pasta tem 582 arquivos antes da primeira abertura.
- O atalho `MacroTouch 3.5 (nova)` aponta para a 3.5.10. O atalho da 2.9.16 não mudou. O atalho anterior está guardado em `tests/evidence/3.5.10/deploy-20261004-183134-2f1ba271`.
- Zip: `C:\Users\Administrador\Desktop\MacroTouch - versões\zips\MacroTouch-3.5.10.zip`. Foram verificadas as quatro entradas byte a byte por hash contra o build isolado: exe, config, LEIA-ME e lista de hashes. Nenhuma macro, fluxo ou gravação pessoal foi incluída.
- SHA-256 do exe: `27B9E9AA7BFC0BFFB2661AAA7418060E3C70565506181F57571A453A0EB815A5`.
- SHA-256 do zip: `1168A8D1423C89F197112519AECB6434BB9B6E5C0FA76A53288AEA83BFD0223D`.
- Foram conferidos os 93 arquivos de entrada do build. O exe da raiz do projeto continua sendo o antigo 3.5.9, deliberadamente preservado; o novo foi compilado em saída isolada. Para abrir a entrega, use o atalho novo ou o exe da pasta 3.5.10.
- `Qual é qual.txt` foi atualizado e a cópia anterior foi guardada em evidence. O registro completo da entrega está em `tests/evidence/3.5.10/deployment.json`.
- A 3.5.10 foi aberta e sua janela inicial foi lida pelo recurso de acessibilidade, sem executar macro. Depois da abertura, os 578 arquivos pessoais continuavam idênticos por hash; os 582 arquivos da versão anterior também. Versão, hash do exe, hash do zip e destino do atalho foram reconferidos.

Para voltar, feche a 3.5.10 e abra `MacroTouch.exe` dentro da pasta 3.5.9. Cada versão guarda seus próprios dados: alterações feitas na nova não reaparecem automaticamente na antiga. O retorno não exige apagar nenhuma pasta.

## Limites da verificação

Validação feita neste Windows 10. As escalas de 125% e 150% foram simuladas nos testes; Windows 11 físico e troca real entre monitores com escalas diferentes não foram verificados. Não foi executado um fluxo real do usuário do começo ao fim no Roblox, nem um teste ao vivo no BlueStacks nesta entrega. A suíte cobre esses motores com dependências simuladas, mas não elimina todo risco ou todo bug de campo.

A captura da janela real pela ferramenta de automação falhou com `window capture timed out: timed out waiting on channel`, inclusive após atualizar o alvo e repetir uma vez. Isso limita a inspeção final por captura nativa: a abertura foi confirmada por acessibilidade, enquanto a revisão visual dos estados de Fluxos se baseia nas 21 imagens dos controles de produção e nos testes descritos acima. Não foi usada uma captura alternativa para contornar a falha da ferramenta.
