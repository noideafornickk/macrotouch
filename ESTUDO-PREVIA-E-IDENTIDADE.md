# MacroTouch revisão da prévia e da identidade visual

Análise de 07/10/2026 sobre a versão 3.5.12, para o usuário e uma futura implementação. A recomendação é mostrar uma decisão completa por trecho: o que está rodando, quais imagens podem aparecer, o que a reação faz e para onde o fluxo segue. A janela precisa seguir os mesmos padrões de saída e fundo dos outros diálogos do aplicativo.

Esta rodada produz uma proposta interativa e o desenho da correção. O executável, os fontes de produção e os fluxos pessoais não foram alterados. A análise dos problemas de janela se baseia no código; a reprodução nativa deve entrar na verificação da implementação.

## Problemas confirmados e soluções

| Achado | Evidência | Consequência e solução |
| --- | --- | --- |
| A prévia pode ser minimizada sem aparecer como janela própria na barra de tarefas | `src/FlowPreviewForm.cs:46` usa ShowInTaskbar=false; herda minimizar de `src/Ui/ChromeForm.cs:59` e `src/Ui/Kit.cs:1532` | A janela filha continua modal, mas sua recuperação fica pouco evidente. Usar a política de diálogo: fechar retorna ao Fluxo, sem minimização independente. |
| Só ocultar o botão minimizar seria uma correção incompleta | `src/Ui/ChromeForm.cs:69` acrescenta WS_MINIMIZEBOX a todas as janelas | A permissão de minimizar deve controlar também o estilo/comando nativo. Manter a janela principal e o visualizador de gravações minimizáveis. |
| Prévia e diagnóstico deixaram de usar o fundo ofuscado existente | Construtores de `src/FlowPreviewForm.cs:37` e `src/FlowDiagnosticForm.cs:25`; comparar `src/ReactionForm.cs:56` | Reutilizar Frosted e SmokesOwner, que já cuidam do fundo, da janela proprietária e da limpeza ao fechar. |
| A prévia não tem saída visível no rodapé | `src/FlowPreviewForm.cs:27` declara Anterior, Próximo, Voltar ao início e Ver outra rodada; Esc existe em `:210` | Adicionar Fechar prévia. Anterior continua voltando na navegação; Voltar ao início continua reiniciando a exploração. “Fechar” é mais preciso que “Cancelar” para uma exploração sem alterações pendentes. |
| Uma decisão está espalhada em cinco telas | `src/FlowPreviewSession.cs:13`, `:326` | Juntar macro, condições, ação e destino. Avançar deve mudar o trecho explorado, em vez de exigir cliques para revelar frases que cabem juntas. |
| Não há miniatura na escolha da reação | `src/FlowPreviewForm.cs:116`, `:215` | Mostrar o recorte salvo desde a lista de condições. Nome, imagem e consequência precisam aparecer juntos. |
| Diagnóstico apresenta texto diretamente sobre o fundo configurado | `src/FlowDiagnosticForm.cs:35`, `:101` | Criar cards para Configuração selecionada e Execução atual. Usar superfície estável sob o texto, mesmo com fotografia ou transparência personalizada. |

O diagnóstico não abre a página geral de Ajuda: é um formulário contextual próprio. A semelhança percebida vem da apresentação como um bloco de texto com pouca hierarquia. Ele pode conservar sua finalidade e ganhar uma apresentação mais clara.

## Prévia guiada proposta

O cabeçalho aparece uma vez: **Prévia · Evento fogo**. Uma indicação pequena informa que a exploração não executa comandos. Explicações técnicas extensas ficam recolhidas e aparecem no contexto em que ajudam a decidir.

O card **Agora** mostra o macro ou a espera atual, o modo de execução e a espera de chegada. Um resumo curto exibe os primeiros comandos; Ver todos os passos abre a lista completa. Os rótulos descrevem teclas, cliques e tempos gravados. Não se deduz que uma tecla anda ou que um clique compra apenas pelo nome do macro.

Ao lado, **Quando aparecer** mostra as reações com imagem, nome e consequência. Selecionar uma imagem expande três informações no mesmo lugar: Reconhece, Faz e Depois. **Seguir este caminho** promove o destino a Agora e apresenta suas condições. Em janelas estreitas, Agora fica acima das condições. As ramificações continuam disponíveis no mapa original.

Há duas organizações na proposta interativa:

- **Janela guiada:** mantém o acesso atual, com diálogo padronizado, fundo ofuscado, Fechar visível e sem minimizar separadamente. É a recomendação inicial: resolve o relato com a menor mudança de navegação e reaproveita o padrão existente.
- **Dentro de Fluxos:** alterna Mapa e Prévia na mesma página. É uma alternativa útil se o usuário preferir trabalhar por muito tempo na prévia e editar com frequência; exige definir a coexistência com seleção, rascunhos, mapa ampliado e atalhos da página.

O desenho usa os nomes e os recortes do Evento fogo atualmente salvo na pasta 3.5.12. Possui sete trechos e doze reações. As miniaturas são conversões de tamanho para a demonstração; a aplicação futura deve usar cache e permitir ampliar o recorte original.

## O exemplo real que precisa ficar explícito

No arquivo `Desktop\MacroTouch - versões\MacroTouch 3.5.12\Fluxos\Evento fogo.json`, o macro principal é `inicio.json`, configurado para executar uma vez. Seus comandos salvos são um clique, D e E. A espera de chegada do principal é de seis segundos, mas **não se aplica ao iniciar o fluxo**: só quando uma reação traz o fluxo de volta ao principal (`PlayerFlow.cs:110`, `:1316`). A prévia precisa distinguir essas entradas.

**Passo 1** faz duas coisas diferentes: executa **Colocar OFC** como resposta e depois entra em **Posi 1 OFC**, que tem espera de chegada de seis segundos e execução única. A interface deve mostrar essa sequência por inteiro. Executar Colocar OFC sozinho não descreve todo o caminho configurado.

**Reação 2** do início dá um clique e está configurada para continuar. Isso não reinicia o macro início: retoma o que foi interrompido; se a execução única já terminou, continua aguardando. Nenhuma configuração pessoal foi corrigida automaticamente com base na intenção narrada.

A prévia atual só oferece as reações depois de marcar o macro como concluído (`FlowPreviewSession.cs:326`). O motor também observa durante a execução (`PlayerFlow.cs:477`, `:527`, `:584`). O novo texto deve dizer “Executa uma vez e observa; ao terminar, continua aguardando”. Essa é uma limitação de representação da prévia, não evidência de que o motor deixou de observar.

## Regras de narrativa

| Configuração | Texto e comportamento na prévia |
| --- | --- |
| Macro de resposta | Mostra a execução temporária e depois o destino da reação. |
| Trocar de trecho | O destino torna-se o contexto atual ao avançar. |
| Continuar | Retoma o trecho; se uma execução única já terminou, permanece em espera. |
| Reiniciar | Recomeça o trecho atual, que pode não ser o início do fluxo. |
| Voltar | Identifica o ancestral escolhido e informa que ele recomeça do primeiro passo. |
| Parar | Encerra esse caminho depois da ação. |
| Reações gerais | Mostra seu alcance separadamente, respeitando ordem, exceções, própria ramificação e suspensão durante recuperação. |
| Recuperação | Expõe prazo sem progresso, imagem ensinada, confirmação e limites já configurados. |

A narrativa mostra um cenário escolhido. O avanço não afirma que uma captura real ocorreu, que o jogo aceitou a ação ou que uma próxima reação já está liberada. Rearmamento, liberação da imagem anterior e prioridade continuam sendo condições do motor. Esses detalhes podem ficar em uma seção recolhível, sem sobrecarregar a sequência principal.

## Editar durante a exploração

Recomendo **Editar reação** abrir o editor que já existe, selecionando exatamente aquele item. No modelo de janela, a prévia fecha para revelar o painel de edição e conserva um marcador de retorno. Aplicar permite voltar a uma prévia atualizada; Cancelar volta com os dados anteriores. O rascunho segue as regras atuais de aplicar, descartar ou continuar.

Já existem ChooseReaction, ChooseNode e DoEditReaction em `src/FlowsPage.cs:1914`, `:1353` e `:2670`. A prévia usa uma cópia da configuração (`src/FlowPreviewSession.cs:88`); depois de editar, deve criar uma nova cópia. Se o item ou caminho deixou de existir, retorna ao contexto válido mais próximo com uma mensagem curta. O histórico de navegação não pode continuar fingindo que percorreu o fluxo antigo depois de mudar suas ligações.

O protótipo permite mudar o nome de uma reação apenas na demonstração, para tornar esse retorno experimentável. Ele não grava no MacroTouch.

## Diagnóstico com leitura clara

**Configuração selecionada** mostra imagem, alcance, ação e destino. **Execução atual** mostra o estado e a observação da rodada correta. Quando parado, basta uma mensagem curta informando que as leituras aparecerão ao executar ou ensaiar. Registros anteriores permanecem separados e identificados como anteriores.

O texto deve ficar sobre cards de fundo estável. Informações técnicas, como horário da captura, prioridade e semelhança, entram como detalhes recolhíveis. O botão Fechar e Esc permanecem disponíveis. Durante execução no PC, continua valendo o comportamento existente de pausa por perda de foco; a apresentação não deve prometer execução contínua enquanto outra janela está em primeiro plano.

## Nova marca

Arquivo localizado: `C:\Users\Administrador\Downloads\Ícone M Neon em Vidro Futurista.png`. É um PNG quadrado de 1254 por 1254 pixels, com transparência nas bordas. A proposta já usa esse M como marca.

Na implementação, guardar uma cópia estável como `macrotouch-logo.png` e gerar o ICO com tamanhos apropriados para Windows. O desenho precisa ser conferido em 16, 20, 24, 32, 48 e 256 pixels, especialmente por causa do brilho e das margens. O original de Downloads pode permanecer intacto.

Aplicar a marca no executável, atalho, barra de tarefas, trilho e cabeçalhos que representam o MacroTouch. Os pontos atuais são `build.ps1:61`, `src/MainForm.Shell.cs:112`, `src/Ui/Rail.cs:424` e `src/Ui/Kit.cs:1638`. Centralizar o recurso e seu cache para evitar carregar o PNG grande a cada desenho.

Ícones de jogos, Play, Stop, Record, badges de Fluxo/Gravação e indicadores de estado conservam suas funções. `src/AppIcons.cs` trata dos jogos; os círculos de estado em `MainForm.Shell.cs:923` informam execução/gravação e não são a identidade do aplicativo.

## Ordem de implementação sugerida

1. Padronizar saída, fundo e minimização dos dois diálogos; integrar a marca.
2. Refazer a apresentação da prévia por trecho, com miniaturas e sequência ação/destino na mesma tela.
3. Acrescentar retorno ao editor existente e reconstrução da prévia após salvar.
4. Organizar o diagnóstico em cards e detalhes progressivos.

As verificações da implementação devem cobrir janela curta e escalas 100/125/150, fundo fotográfico, fechar por botão/X/Esc, minimização nativa, restauração do proprietário, seleção e rascunho preservados. Para a prévia, cobrir ação temporária versus destino, continuar durante/depois de macro único, retorno/reinício, arquivo alterado enquanto aberto e exclusões de reações gerais. Conferir que nenhuma navegação abre captura, inicia motor ou envia entrada. A inspeção do protótipo visual não substitui essas verificações da aplicação nativa.

Na aplicação, o diálogo deve caber na área útil do monitor, inclusive em 1366×768 com escala ampliada. Cabeçalho e saída permanecem acessíveis; conteúdo extenso rola dentro do corpo. Não aumentar a janela para acomodar um fluxo grande. A demonstração na conversa expande o conteúdo para leitura e não constitui uma medição de tamanho da janela nativa.

O teste antigo de estilo lista os formulários que verifica (`tests/Janela344Tests.cs:625`); os dois formulários da 3.5.12 ficaram fora dessa cobertura. Incluí-los evita repetir a mesma inconsistência em uma nova janela.

## Verificação desta proposta

O protótipo foi exercitado em navegador local: seleção de reação, avanço para Posi 1 OFC, retorno, edição de nome apenas na demonstração, diagnóstico e saída para o mapa. As duas alternativas foram verificadas em larguras de conteúdo de 1024, 736 e 320 pixels, sem transbordamento horizontal ou imagens ausentes. Foram inspecionadas capturas nos temas claro e escuro. A execução final não registrou erros JavaScript.

Também foram conferidas três afirmações da narrativa: a espera do principal só no retorno por reação, observação durante o macro e destino de arrastos. O passo 38 de Final! Posi conserva `(977, 607) → (965, 609)` no resumo. Esses são testes da proposta, não testes do executável.

Os arquivos da demonstração e seu registro `previa-study-inspection.json` ficam em `C:\Users\Administrador\.codex\visualizations\2026\09\18\01a0b201-9a9a-7203-ac15-e5c963f0c2bc`. O arquivo pessoal Evento fogo.json mantém SHA-256 `9667F06D979C694543954B13CF40331CC8CABABB9D77EDA1FFFB099D1D20CCC6`. Nenhum comando foi enviado ao jogo, e nada foi publicado na internet.
