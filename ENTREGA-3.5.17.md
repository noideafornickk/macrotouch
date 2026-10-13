# MacroTouch 3.5.17 — Controle responsivo

Status: entregue localmente em 11/10/2026. Atalho atual aponta para a 3.5.17; 3.5.16 preservada com atalho próprio. Não publicada no GitHub.

## Escopo aprovado

O Controle participa da mesma maximização das demais páginas. A navegação não restaura uma janela ampliada; o tamanho pequeno continua disponível pelo botão da barra de título. A pílula de execução permanece uma apresentação separada, não outro motor.

Não foram alterados Player, PlayerFlow, Recorder, ADB, reconhecimento de imagens, formato dos macros/fluxos ou registro de atalhos. Não há publicação, push ou Release no GitHub nesta rodada.

## Layout e componentes

- Mesmos cartões de automações, automação selecionada, Rodar, Passos, Regravar, Trocar, resumo e painel Como rodar / Detalhes. Nenhuma cópia desses controles.
- Janela ampliada: espaço central limitado a 810 pixels de desenho; painel de 320; separação de 18. Sem painel, coluna principal limitada a 440.
- Com menos de 738 pixels de desenho disponíveis, o painel aberto passa para baixo. O espaço inteiro pode rolar; não se comprimem os controles até cortar seus nomes.
- Janela normal: mantém a geometria e a gaveta lateral anteriores. Maximizar/restaurar move os mesmos controles entre os contêineres de apresentação.
- Paleta, fontes, ícones, bordas, cartões, transparência e tratamento da imagem de fundo reutilizam o sistema visual existente. Não se adiciona uma camada HTML nem controles nativos de estilo diferente.
- Abrir/recolher o painel ampliado não muda os limites externos da janela. Recolher não restaura, não interrompe e não inicia execução.
- Em uma área estreita demais para o Controle com o trilho fixado, o trilho passa temporariamente a abrir sobre o conteúdo; a preferência salva não muda e o modo fixado volta quando há espaço. Em telas curtas, a navegação do trilho pode rolar com roda, teclado ou sua barra, mantendo cabeçalho e rodapé acessíveis.
- As preferências `FlowsWide`, `DrawerOpen`, `DrawerTab` e os valores de `OpenMode` são reutilizados; não se exige migração de arquivo. O nome interno legado `FlowsWide` continua, mas agora representa todas as páginas.

## Foco e sobreposição

A política nativa é `pílula || AlwaysOnTop`. Novas instalações não fixam a janela principal. Valores verdadeiros/falsos já salvos são preservados: não existe marcador que permita distinguir uma escolha explícita do padrão antigo. Na cópia pessoal desta entrega, a opção foi desligada conforme a correção aprovada; a versão anterior permaneceu intacta.

`Form.TopMost` não é usado para alterar a janela principal após sua criação: o setter do .NET Framework chama SetWindowPos sem NOACTIVATE. A política usa CreateParams na criação/recriação e SetWindowPos com NOMOVE, NOSIZE e NOACTIVATE nas alterações, na entrada e na saída da pílula. O estilo nativo, não o getter gerenciado de TopMost, é a fronteira testada.

Minimizar/restaurar pelo comando do Windows é validado separadamente. Deixar a janela acima de outros aplicativos não prova, por si só, o relato de um clique no próprio ícone da barra de tarefas ser ignorado.

## Texto de configurações

Janela > **Painel do Controle ao abrir**: Como deixei / Recolhido / Aberto. A descrição explicita que isso não altera a maximização. Mantém os mesmos valores internos last / compact / full.

Ficar por cima das outras janelas passa a ser descrito como uma opção da janela principal; a pílula continua acima do jogo independentemente dela.

## Validação

A rodada comparou a suíte do HEAD 3.5.16 em uma cópia isolada com a suíte nova. Não executou macros pessoais, enviou comandos ao Roblox nem moveu o cursor físico.

| Rodada | Resultado observado | Evidência local (relativa à raiz do repositório) |
| --- | --- | --- |
| Base 3.5.16, desktop privado | 687 passam, 3 falham por captura real indisponível, 2 opcionais de câmera ignorados | `artifacts/baseline-3.5.16-controle/source/artifacts/test-isolated-20261011-174541-2b0a427c/run.json` |
| Suíte final 3.5.17, desktop privado | 703 passam, as mesmas 3 fronteiras de captura real falham; 3 SKIP explícitos | `artifacts/test-isolated-20261011-185631-f4ebc420/run.json` |
| As três fronteiras de captura no desktop ativo | 3/3 passam | `artifacts/active-3.5.17-capture-final-source.log` |
| Pílula com foreground global real + fronteira da exceção manual do guard | 2/2 passam; o guard também integra a suíte privada | `artifacts/active-3.5.17-native-final-manual.log` |
| 16 grupos obrigatórios novos, repetição independente | 16/16 passam | `artifacts/control-rail-polish-20261011-155113-1cca8435/artifacts/test-isolated-20261011-185916-39d9b415/run.json` |
| QA visual dos controles reais | 1/1 passa; sete imagens geradas e inspecionadas | `artifacts/qa-final-3.5.17.log`; imagens em `artifacts/qa-final-3.5.17/controle-20261011-190152-abd9ce/` |
| Build de release e processo de pacote | build sem erros; quatro verificações de pacote passam | `build.ps1 -Check`; `tests/manual/PackageRepositoryChecks.ps1` |

O runner privado terminou com código 1: as três falhas de captura não foram suprimidas. Elas foram repetidas e aprovadas na tela real, com fontes de produção byte-idênticas às do repositório (107 arquivos, zero diferenças). O SKIP da prova nativa da pílula foi suprido pelo ensaio ativo; os outros dois SKIP são da câmera experimental pausada, não desta entrega. São 707 grupos distintos verificados no conjunto dessas rodadas, sem contar repetições ou a QA opcional. Não anunciar uma execução única de 709/709 nem aprovação das duas fronteiras de câmera.

As fronteiras novas incluem navegação e persistência, componentes únicos, painel aberto/fechado, trilho, duas vagas, PC/Emulador/Autoclique, DPI 100/125/150%, áreas úteis menores, rolagem, foco da pílula, sobreposição opt-in, handle recriado e minimizar/restaurar nativo.

As capturas de QA usam os controles reais do programa em uma janela de ensaio, não fotografias do desktop pessoal. A versão 0.0.0 que aparece no rodapé dessas imagens pertence ao runner de testes, que não compila Program.cs; o executável distribuído tem FileVersion e AssemblyVersion 3.5.17.0.

### Problemas encontrados e tratados durante a validação

- Trilho e seletor em área curta: a navegação do trilho ganhou viewport próprio; Trocar mede a interseção visível do Controle, não apenas sua altura lógica. Cenários estreitos a 150% também ativam o modo temporário do trilho sem alterar a preferência salva.
- A animação de largura do trilho podia desfazer uma rolagem manual. Agora largura preserva a posição; mudança de altura/DPI ainda revela seleção ou foco. O novo teste falha com o código anterior e com duas mutações independentes: tirar a guarda de seleção repetida ou tirar a revelação vertical. Cada uma derrubou um grupo na fronteira correspondente. Registro: `artifacts/control-rail-polish-20261011-155113-1cca8435/artifacts/MUTACOES-TRILHO-3.5.17.md`.
- Duas preparações antigas de teste dependiam de comportamento incidental. O anel da vaga preparava as dicas de teclado antes do primeiro foco, que reinicializava o estado do Windows; o teste de escolher janela deixava só Form.Opacity=0, mas entrar/sair da pílula restaurava a opacidade das configurações. Foram corrigidas as preparações, mantendo as asserções originais e o guard ativo. A/B e repetições estão em `artifacts/control-ui-diagnostic-20261011-focus/artifacts/`; o guard continua reprovando suas violações deliberadas.
- A promoção nativa de uma janela transparente em desktop privado não foi usada como prova de sobreposição real. A fronteira portátil afirma apenas foco ativo local, estado, tamanho e preferências; a prova opt-in exige foreground global, WS_EX_TOPMOST e ordem relativa acima da janela de ensaio. Não foi aplicado workaround de interceptação de mensagens ou reflexão na produção para fazer o ensaio privado passar.

### Limites da prova de foco

O Windows inicialmente recusou conceder foreground ao processo iniciado em segundo plano. Essas tentativas foram registradas como falhas de preparação, não como PASS. O modo manual usa `MT_JANELA_3517_REAL=1` e `MT_JANELA_3517_CLIQUE=1`: torna apenas um pequeno aviso visível por até 45 segundos. Retira seu pin temporário e afirma que a janela de ensaio já não é topmost antes de verificar a pílula.

A prova ativa passou em quatro combinações de pin/minimização, na entrada, em quatro mudanças de opacidade e na saída. A janela de ensaio pertence ao mesmo processo do runner: isso não é um teste de WM_HOTKEY físico contra o Roblox de outro processo, nem prova para todo estado possível do Windows. Minimizar pelo comando nativo foi verificado; o clique físico no ícone da barra de tarefas não foi automatizado.

## Windows 10 e 11

O destino continua .NET Framework 4.8, com o mesmo manifesto, nível asInvoker e configuração PerMonitorV2/PerMonitor. As APIs de janela usadas já existiam antes do Windows 10. Isso é uma verificação de compatibilidade da implementação, não um ensaio físico em Windows 11.

Não afirmar ausência absoluta de regressões, aprovação no Windows 11 real ou estabilidade de um fluxo pessoal durante a madrugada com base nestes ensaios de interface. O teste do amigo em Windows 11 e o fluxo completo no jogo permanecem verificações distintas.

## Distribuição

A versão é 3.5.17.0 em AssemblyVersion, FileVersion e manifesto. O ZIP portátil contém apenas MacroTouch.exe, MacroTouch.exe.config, LEIA-ME.txt e MacroTouch.sha256.txt, sem macros, capturas ou configurações pessoais.

- Instalação: `C:\Users\Administrador\Desktop\MacroTouch - versões\MacroTouch 3.5.17`.
- Atalho: `C:\Users\Administrador\Desktop\MacroTouch.lnk`, o único do MacroTouch na Área de Trabalho desde a arrumação de 11/10 (era "MacroTouch 3.5 (nova)"), com destino e diretório de trabalho na nova instalação.
- Retorno seguro: o `MacroTouch.exe` dentro de `C:\Users\Administrador\Desktop\MacroTouch - versões\MacroTouch 3.5.16`, sem atalho (o atalho "(anterior)" saiu na arrumação de 11/10).
- ZIP para o amigo: `C:\Users\Administrador\Desktop\MacroTouch - versões\zips\MacroTouch-3.5.17.zip`, refeito em 11/10 com o manual revisado e o mesmo executável (ver a última seção).
- SHA-256 do ZIP: `A3FF20EFE9BCAAC0AC00A08BE73038056F1C238806590A9CBDC9F77722ECCA9A`. O primeiro pacote, com o manual da entrega, tinha `1BFEF609113BF9AB486270C460497D0A2461C01D6AB4547204B2791ED9A9CF8E` e continua em `artifacts/`.

Os 467 arquivos pessoais foram copiados e conferidos byte a byte antes de desligar AlwaysOnTop apenas em settings.json da nova cópia. A conferência final confirmou os outros dados iguais, os quatro arquivos distribuídos idênticos aos do ZIP e todos os 471 arquivos da 3.5.16 intactos. Registro local: `artifacts/desktop-copy-3.5.17.clixml`; procedimentos locais: `artifacts/Prepare-Desktop-3517.ps1` e `artifacts/Finish-Desktop-3517.ps1` (recusam sobrescrever destinos).

A cópia instalada anterior permanece como retorno seguro. Nenhum instalador é executado, nenhum conteúdo do usuário é apagado e a pasta histórica MacroTouch-redesenho não é alterada.

## Documentação posterior à entrega

O estudo [ESTUDO-CONTROLE-E-LANCAMENTO.md](ESTUDO-CONTROLE-E-LANCAMENTO.md) consolida a proposta futura de composição do Controle ampliado e as opções de lançamento, assinatura e monetização. Não altera a implementação nem os resultados desta entrega.

O README ganhou um índice de revisão; o manual fonte recebeu orientações de procedência sem desbloqueio automático ou desligamento das proteções e um aviso de uso em jogos sem generalizar suas regras. Na rodada documental, essas mudanças ainda não estavam no ZIP nem na instalação; foram incorporadas na arrumação de 11/10 (abaixo). Nenhuma nova execução de testes, assinatura, publicação ou versão foi feita nessa rodada documental.

## Arrumação da Área de Trabalho e novo pacote (11/10, Claude)

Feita a pedido do Adriner depois da revisão do Claude. Nenhum código, teste, macro ou configuração pessoal foi alterado; nada foi publicado, e a 3.5.17 continua sem commit no repositório, até fechar a próxima rodada do Controle.

- Na Área de Trabalho fica só `MacroTouch.lnk` (o antigo "MacroTouch 3.5 (nova)", renomeado), apontando para a 3.5.17. Os atalhos "MacroTouch 3.5.16 (anterior)" e "MacroTouch 2.9.16 (antiga)" e o ZIP solto foram para a Lixeira do Windows; há cópias em `C:\tmp\mt3517rev\area-de-trabalho-antes`.
- A 2.9.16 saiu de `Documentos\MacroTouch` e foi inteira para `MacroTouch - versões\MacroTouch 2.9.16`: 336 arquivos, numa renomeação no mesmo disco, sem atalho. O "Trazer de outra versão" continua a encontrá-la, porque procura nas pastas ao lado da versão aberta.
- Novo `zips\MacroTouch-3.5.17.zip`, montado do executável instalado, não recompilado (o build não é determinístico): o mesmo `MacroTouch.exe` (SHA-256 `F4983F2A5CC0B9846292E62F2117D4F2C6C06782A41397767071FE647D2544DB`), o mesmo `MacroTouch.exe.config`, o `LEIA-ME.txt` revisado (`4E7F3DB9005C40FD3213048E19069781E862A40A9F73386B36329517D9DF35E9`) e o `MacroTouch.sha256.txt` refeito. As quatro entradas foram conferidas byte a byte. A instalação recebeu o mesmo manual e o mesmo arquivo de hash: seus quatro arquivos são idênticos aos do ZIP.
- O `Qual é qual.txt` da pasta das versões foi atualizado (o anterior está na pasta de cópias).
- Revisão independente do Claude: a suíte inteira, numa cópia do repositório em desktop escondido, deu 709 grupos, o equivalente a 703 aprovados, as mesmas 3 falhas de captura real e os mesmos 3 SKIP. Os 4 grupos de importação só passaram depois de compilar a release na cópia, como o `Run-IsolatedTests.ps1` faz.
