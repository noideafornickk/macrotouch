# MacroTouch Controle ampliado e lançamento público

Estudo de 11/10/2026 para o usuário e a revisão do Claude. A versão entregue continua sendo a 3.5.17. O novo desenho do Controle, o empacotamento MSIX e a monetização são propostas, não funcionalidades implementadas ou decisões de publicação.

## Implementação entregue na 3.5.17

O Controle mantém a maximização ao navegar entre páginas. O painel Como rodar / Detalhes é recolhível e passa para baixo quando falta largura. Os mesmos componentes atendem à janela compacta e à ampliada; o motor, os formatos, os atalhos e os dados pessoais não foram alterados por essa implementação.

A janela principal deixa de ser fixada sobre outros aplicativos por padrão. Preferências antigas são preservadas; somente a cópia pessoal nova desta entrega teve AlwaysOnTop desligado. A pílula mantém sua política de sobreposição sem pedir ativação da janela.

Os resultados completos e as limitações estão em [ENTREGA-3.5.17.md](ENTREGA-3.5.17.md). A suíte privada registrou 703 aprovações, três falhas de captura real e três SKIP. As três fronteiras de captura passaram no desktop ativo; a prova nativa da pílula passou separadamente. Isso não é uma execução única de 709/709. Windows 11 físico e uma execução longa do fluxo real continuam pendentes; a câmera experimental segue pausada.

## Proposta para o Controle ampliado

Implementada na 3.5.18, a partir do estudo visual aprovado pelo usuário em 11/10 (canvas "MacroTouch: Controle ampliado", com a sugestão 2b para o painel recolhido). O resultado, as decisões e as provas estão em [ENTREGA-3.5.18.md](ENTREGA-3.5.18.md); o texto abaixo é a proposta como foi escrita.

O desenho atual aproveita a maximização, mas ainda centraliza a composição compacta: `src/MainForm.ControlWorkspace.cs` limita a coluna sem painel a 440 pixels de desenho e o conjunto com painel a 810. O pedido é uma composição própria para desktop, preservando a janela pequena.

- Faixa superior com automações, destinos e estados; a segunda vaga ocupa espaço apenas quando existe.
- Cabeçalho horizontal com nome, janela e proteção; Rodar e seu atalho como ação principal. Editar passos, Regravar e Trocar ficam secundários.
- Área principal com resumo do macro e sequência curta dos comandos gravados, somente leitura. Não deduzir que um clique compra ou uma tecla anda: mostrar a ação real registrada.
- Painel lateral recolhível com configurações de execução; informações técnicas menos usadas em Detalhes.
- No autoclique, mostrar intervalo, botão e ponto de clique, sem uma lista de passos ou Regravar.
- Quando o painel fechar, a área principal usa melhor o espaço, em vez de voltar a um cartão estreito. Em áreas menores, os blocos empilham e rolam.

Reutilizar identidade visual, componentes e editor existentes. Não criar outro motor, editor duplicado, gráficos decorativos ou capturas do jogo apenas para preencher espaço. Mostrar claramente os estados sem macro, rodando, pausado e emulador indisponível. A visualização de duas vagas não deve sugerir duas execuções de PC disputando o mouse.

## Assinatura e confiança no Windows

O executável entregue retorna NotSigned. O manifesto usa asInvoker e uiAccess=false. O funcionamento atual usa APIs documentadas, não uma licença especial paga para controlar mouse e teclado. Assinatura digital, permissões de execução e licença comercial são assuntos distintos. Assinar não concede privilégios adicionais nem autorização de um jogo. [SendInput](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-sendinput).

Authenticode identifica o publicador e permite verificar alterações no arquivo. SmartScreen também considera reputação: uma distribuição direta nova pode receber aviso mesmo assinada. EV não garante confiança imediata. SHA-256 verifica integridade, não autoria ou ausência de malware. [Reputação do SmartScreen](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation).

Smart App Control no Windows 11 pode bloquear um programa sem assinatura quando não consegue confirmar sua segurança; não há liberação individual equivalente a Executar assim mesmo. Não orientar usuários a desligar essa proteção ou o antivírus para usar a beta. [FAQ oficial](https://support.microsoft.com/en-us/windows/security/threat-malware-protection/smart-app-control-frequently-asked-questions).

## Canais de distribuição em estudo

| Canal | Utilidade para o MacroTouch | Condição importante |
| --- | --- | --- |
| Microsoft Store com MSIX | Primeiro canal oficial recomendado para estudar: pacote assinado pela loja, hospedagem e atualização sem infraestrutura própria. | Aprovação e compatibilidade do pacote precisam ser validadas. O novo cadastro individual é gratuito, com verificação de identidade. |
| Steam | Alternativa pelo público gamer e recursos de distribuição/comunidade. | Confirmar elegibilidade como software antes de investir. Steam Direct cobra US$ 100 por produto, recuperáveis após US$ 1.000 de receita bruta ajustada; não garante aprovação. |
| itch.io | Possível beta gratuita com contribuição opcional. | Não resolve a assinatura do EXE. Pagamentos têm taxas e condições fiscais/bancárias. |
| Site próprio | Maior controle da distribuição e venda. | Não é prioridade: acrescenta operação de pagamentos, atualizações e atendimento. |

Na Store, o benefício de assinatura automática vale para o pacote MSIX aprovado. Não assina gratuitamente um ZIP externo; no caminho de instalador MSI/EXE, o publicador precisa providenciar assinatura confiável. [Cadastro individual](https://learn.microsoft.com/pt-br/windows/apps/publish/whats-new-individual-developer), [Assinatura por canal](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/code-signing-options), [Steam Direct](https://partner.steamgames.com/steamdirect/?l=english), [Contribuição opcional no itch.io](https://itch.io/docs/general/about).

Há uma preparação concreta para MSIX: `src/Config.cs:291–293` guarda configurações e macro.json no diretório do executável. O pacote instalado é somente leitura. Planejar dados por usuário, migração, backup, atualização e comportamento ao desinstalar; validar gravação, captura, atalhos, hooks e ADB no pacote real. Não basta enviar o ZIP atual, mas não é necessário redesenhar o app em UWP. [Comportamento dos aplicativos empacotados](https://learn.microsoft.com/en-us/windows/msix/desktop/desktop-to-uwp-behind-the-scenes).

## Monetização proposta

Começar com beta gratuita e apoio opcional. Uma edição Apoiador e, mais tarde, Pro de compra única são possibilidades condicionadas à demanda e à definição de benefícios. Não retirar proteções essenciais da edição gratuita. O código pode continuar privado.

Adiar créditos, assinatura mensal, marketplace de fluxos e checkout próprio. Cobrança, direitos de acesso e suporte continuam exigindo implementação mesmo quando a plataforma processa o pagamento. Não há preço ou divisão de funcionalidades aprovados, nem garantia de receita. Taxas, câmbio e obrigações fiscais devem ser conferidos para o cadastro real.

Antes do lançamento, validar Windows 11 e fluxo longo, verificar direitos de logo/fundos/assets e preparar licença de uso, privacidade e contato de suporte. Assinatura ou loja não garantem ausência de punição em jogos: respeitar os termos da plataforma e da experiência. [Regras do Roblox](https://about.roblox.com/community-standards).

## Documentos e pontos para revisão do Claude

Começar por este estudo e [ENTREGA-3.5.17.md](ENTREGA-3.5.17.md); consultar [README.md](README.md), [LEIA-ME.txt](LEIA-ME.txt), `src/MainForm.ControlWorkspace.cs`, `src/MainForm.WindowPolicy.cs` e `tests/Controls3517Tests.cs`. As imagens de QA ficam em `artifacts/qa-final-3.5.17/`; os logs e resultados detalhados em artifacts são locais, ignorados pelo Git, e não estarão automaticamente em um clone remoto.

A revisão deve separar defeitos da implementação entregue de críticas às propostas. Priorizar a hierarquia visual do Controle ampliado, reutilização dos componentes, estados e duas vagas; conferir os limites das provas de foco/captura e a viabilidade de dados/MSIX. Uma revisão inicial somente leitura não deve executar macros pessoais, mover o mouse, publicar ou alterar contas. Os resultados anteriores não representam uma nova execução de testes nesta rodada documental.

## Atualização documental posterior ao pacote

O manual do repositório recebeu orientação de conferir procedência antes da execução, sem desbloqueio automático ou sugestão de desligar Smart App Control. O aviso sobre jogos deixou de afirmar uma proibição universal de macros. O README passou a apontar para a entrega e este estudo; os resultados históricos da 3.5.16 foram preservados.

Esses ajustes são documentais. Depois, na arrumação de 11/10, o pacote foi refeito com o manual revisado e o mesmo executável, e a Área de Trabalho ficou só com o atalho da versão atual (ver [ENTREGA-3.5.17.md](ENTREGA-3.5.17.md)). Não foi criada conta, certificado, checkout, assinatura comercial, pacote MSIX, publicação ou Release nesta rodada.
