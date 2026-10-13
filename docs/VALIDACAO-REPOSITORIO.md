# Validação da preparação do repositório

Em 11 de outubro de 2026, a versão 3.5.16 foi preparada para o repositório pessoal privado `noideafornickk/macrotouch`. A preparação altera documentação, empacotamento e infraestrutura de testes, não o código de produção do aplicativo.

Este registro descreve essa preparação histórica. Para as verificações posteriores e o estado atual, consulte [ENTREGA-3.5.21.md](../ENTREGA-3.5.21.md); a primeira rodada após a importação está em [ENTREGA-3.5.17.md](../ENTREGA-3.5.17.md). As pendências e os resultados abaixo não devem ser lidos como o resultado da rodada mais recente.

## Integridade e privacidade

- As 105 fontes de produção foram comparadas por SHA-256 com o projeto original: nenhuma diferença.
- O Git contém fontes, testes, assets da marca e documentação. Macros, fluxos, gravações, configurações pessoais, capturas, evidências locais, executáveis, DLLs e ZIPs ficaram fora do índice.
- A busca de padrões comuns de tokens e chaves privadas não encontrou correspondências. Essa busca não equivale a uma auditoria de todos os comportamentos ou segredos possíveis.
- A conferência da API do GitHub mostrou proprietário do tipo `User`, visibilidade `private` e apenas `noideafornickk` como colaborador direto. Convites pendentes, webhooks e deploy keys: zero. GitHub Pages não está habilitado.
- Nenhuma integração ou permissão foi adicionada à Pataspet. A enumeração de GitHub Apps da conta foi recusada pela API com HTTP 403; autorizações OAuth/Apps preexistentes não foram auditadas nem revogadas.

Os documentos históricos preservados podem mencionar nomes, caminhos locais e hashes. Os arquivos pessoais referenciados por eles não estão no Git.

## Verificações executadas

| Verificação | Resultado |
| --- | --- |
| `build.ps1 -Check` na cópia do repositório | Compilação aprovada, sem substituir o aplicativo de uso |
| `PackageRepositoryChecks.ps1` | Aprovado em duas execuções: quatro entradas, hashes, versão, logo, ícone, exclusão de dados pessoais, recusa de sobrescrita e configuração malformada |
| `package.ps1` | Pacote gerado em `artifacts`, sem câmera beta ou arquivos pessoais |
| Exportação limpa apenas do índice Git | Compilação aprovada, sem helper binário ou imagens de calibração |
| Grupos de portabilidade, parser e importação nessa exportação | 6 aprovados, 2 grupos de câmera ignorados explicitamente |
| Argumentos inválidos do opt-in de câmera | 6 fronteiras recusadas antes de compilar |
| Restauração das variáveis de ambiente do runner | Valores anteriores restaurados; pasta `.bin` removida ao terminar |
| Launcher em desktop isolado | Compilou e executou os grupos sem trocar o desktop do usuário |

O teste de portabilidade usa o executável real compilado pelo próprio `build.ps1`. Não substitui sua identidade por metadados inventados e não inicia esse executável. Os testes existentes de importação conservam suas assertions; as fixtures pessoais da câmera não foram copiadas nem substituídas por imagens artificiais.

## Resultado da varredura completa

A primeira varredura em desktop isolado executou 690 grupos: **680 aprovados, 10 com falha e 2 grupos opcionais ignorados**, além dos executados. Não houve uma rodada completamente verde.

Quatro falhas eram da infraestrutura anterior: os testes de importação esperavam um executável instalado na raiz do projeto. O runner foi ajustado para compilar uma release temporária em `tests/.bin`, e esses quatro grupos foram reexecutados com sucesso na exportação limpa. A suíte completa não foi repetida depois desse ajuste; a validação final desse trecho foi direcionada aos grupos afetados.

Os seis grupos restantes não foram confirmados no desktop ativo:

- `teclado: a lista Trocar`
- `teclado: o foco acompanha a página`
- `teclado: nada some com o teclado dentro`
- `revisão 3.1: Vigia na área do jogo, jogo travado, foto preta, pontos pretos`
- `3.2: faixa, contornos e janela do app fora da imagem que o fluxo compara (tela real)`
- `3.2: Testar agora olha o jogo sem as janelas do app por cima (tela real)`

As falhas ocorreram nas verificações de foco ou captura em um desktop que nunca foi exibido. Isso limita a rodada: não comprova que o aplicativo esteja defeituoso, mas também não permite declarar esses grupos aprovados. Uma execução separada com o PC livre continua pendente.

## Limites da preparação

Não foi executado macro pessoal, teste no Roblox ou ensaio físico em Windows 11. O caminho de timeout do novo launcher foi revisado, mas não exercitado dinamicamente. O estudo de câmera permanece pausado, com dois testes dependentes de imagens/helper acessíveis apenas por opt-in externo.

A pasta original do projeto e a distribuição usada na Área de Trabalho não foram movidas, apagadas ou substituídas. O ZIP original da 3.5.16 permanece com SHA-256 `C6D391D8EA1BA24152865CC2A859AC02EAA77BC5049C3C09E85A0B64E4140495`.
