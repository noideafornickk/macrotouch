# MacroTouch

Aplicativo portátil de macros, autoclique e fluxos visuais para Windows. Este repositório privado pertence a `noideafornickk` e guarda o código, os testes e a documentação de desenvolvimento. A versão atual é a **3.5.21**; a base importada foi a 3.5.16.

O aplicativo usa o mouse e o teclado reais no modo PC. No BlueStacks, os comandos são enviados ao Android por ADB. O manual de uso está em [LEIA-ME.txt](LEIA-ME.txt).

## Desenvolver

Requisitos: Windows, Windows PowerShell 5.1 e .NET Framework 4.8, incluindo o compilador `csc.exe` disponibilizado pelo sistema. Não é necessário instalar um SDK .NET moderno nem criar uma solução Visual Studio.

Na raiz do projeto:

```powershell
# Confere a compilação sem substituir um executável existente.
.\build.ps1 -Check

# Gera o executável de desenvolvimento na raiz.
.\build.ps1

# Executa os testes portáteis.
.\test.ps1

# Filtra grupos pelo nome; aceita mais de um filtro.
.\test.ps1 "3.5.17" "layout"

# Executa em desktop Windows isolado, sem mostrar as janelas dos testes.
.\tests\manual\Run-IsolatedTests.ps1

# Filtros opcionais e limite de tempo; logs ficam em artifacts/test-isolated-*.
.\tests\manual\Run-IsolatedTests.ps1 -Only '3.5.17', 'layout' -TimeoutSec 3600

# Gera um pacote estável em artifacts, sem dados pessoais ou câmera beta.
.\package.ps1

# Valida o processo de empacotamento em uma cópia temporária isolada.
.\tests\manual\PackageRepositoryChecks.ps1
```

Os testes de interface precisam de uma sessão Windows interativa. `Run-IsolatedTests.ps1` cria um desktop privado sem trocar a tela do usuário, preserva os códigos de erro e guarda stdout, stderr, resultados UTF-8 e `run.json` em `artifacts`. O launcher usa um Job Object para encerrar a árvore de processos ao terminar ou atingir o timeout. Não rode dois ensaios em paralelo na mesma cópia, pois ambos usam `tests/.bin`.

Os grupos que exigem foco ou fotos da tela real precisam de uma execução separada no desktop ativo, com o PC livre. Suas falhas no desktop escondido não são ocultadas nem consideradas aprovadas; também não demonstram, por si só, um defeito no jogo. Não execute os macros pessoais durante uma verificação automatizada.

A prova nativa de sobreposição da pílula é opt-in: sem a variável abaixo, ela registra `SKIP`. Com ela, o ensaio precisa obter foreground real para sua própria janela e verifica tanto o estilo topmost quanto a ordem relativa das janelas, sem iniciar macro ou mover o cursor. A recusa do Windows em conceder foreground é uma falha de preparação, não uma aprovação da política.

```powershell
# Apenas no desktop ativo, com o PC livre.
$env:MT_JANELA_3517_REAL = '1'
.\test.ps1 '3.5.17 Janela real'
Remove-Item Env:MT_JANELA_3517_REAL
```

Se o Windows não conceder foreground ao processo iniciado em segundo plano, use também `MT_JANELA_3517_CLIQUE=1`: uma pequena janela de ensaio aparece no alto à esquerda e espera até 45 segundos por um clique manual. O pin temporário desse aviso é retirado antes das afirmações nativas; a prova exige que a janela de ensaio já não seja topmost. A autorização de visibilidade vale apenas para esse aviso, nesse prazo e com os dois opt-ins, nunca para outras janelas de teste. Remova as duas variáveis ao terminar.

## Testes experimentais de câmera

O ajuste de câmera está pausado e não integra a distribuição estável. As imagens reais de calibração e o helper binário experimental ficaram no arquivo local original, fora do Git.

A suíte padrão mantém os testes puros de perfil, parser, segurança e cálculo. As duas fronteiras que exigem essas imagens/helper são identificadas como ignoradas, não como aprovadas. Para executar também essas fronteiras em uma máquina que possui o material original:

```powershell
.\test.ps1 -IncludeCameraFixtures -CameraFixturesRoot 'C:\caminho\do\arquivo-local-original'
```

O diretório precisa conter os arquivos esperados em `tests\evidence\camera-probe` e o helper com suas dependências em `tests\manual\camera-vision-helper\lib`. A ausência do material no modo opcional deve causar erro; não é substituída por dados inventados. Não adicione fotos de conta, capturas de conversa ou binários de dependências ao Git para contornar essa condição.

## Estrutura

- `src/`: fontes de produção, incluindo os componentes de interface.
- `tests/`: testes de regressão e verificações de portabilidade.
- `tests/manual/`: ferramentas selecionadas de verificação, não dados pessoais.
- `docs/`: orientações do repositório e de distribuição.
- Documentos `ENTREGA-*`, `CORRECOES-*`, `PLANO-*` e `ESTUDO-*` na raiz: histórico preservado. Os caminhos, hashes e resultados desses documentos descrevem as entregas da época, não provas de uma nova execução nesta cópia.
- Logo, ICO, `app.manifest` e `MacroTouch.exe.config`: entradas do build. O arquivo `.exe.config` não deve ser ignorado ou separado do programa distribuído.
- `artifacts/`: saídas locais ignoradas pelo Git.

Os caminhos das fontes e assets foram mantidos para não quebrar os scripts existentes. A importação preserva seus bytes; `.gitattributes` evita conversão automática de finais de linha.

O runner compila uma release temporária para os testes de importação e remove `tests/.bin` ao terminar. Ele não depende de um executável instalado, não inicia essa release e não substitui o programa usado no dia a dia.

## Documentos para a revisão atual

- [ENTREGA-3.5.21.md](ENTREGA-3.5.21.md): correções da revisão completa, testes de fronteira, mutações e limites de validação. O usuário confirmou seu teste visual e autorizou o commit em 13/10/2026.
- [REVISAO-COMPLETA-3.5.20-CODEX.md](REVISAO-COMPLETA-3.5.20-CODEX.md): diagnóstico original, preservado como registro do estado anterior às correções.
- [ENTREGA-3.5.20.md](ENTREGA-3.5.20.md): o teclado na tela (borda verde passageira, a escolha nova para macros, as chaves no Como rodar do Controle e da página Fluxos) e a prévia da pílula igual à pílula de verdade, com as validações, as mutações e os limites.
- [ENTREGA-3.5.19.md](ENTREGA-3.5.19.md): a entrega anterior (o Trocar organizado por fluxo e a ordem pelo que entrou na vaga por último).
- [ESTUDO-CONTROLE-E-LANCAMENTO.md](ESTUDO-CONTROLE-E-LANCAMENTO.md): a proposta do Controle ampliado, implementada na 3.5.18, e o estudo de assinatura, lojas e monetização, que segue só como estudo.
- [LEIA-ME.txt](LEIA-ME.txt): manual do usuário, com as correções da 3.5.21; acompanha o pacote `MacroTouch-3.5.21.zip`.

Os documentos da preparação da 3.5.16 e das entregas anteriores descrevem as rodadas históricas. As evidências em `artifacts` são locais e ignoradas pelo Git; seus links não tornam os logs ou as imagens parte de um clone remoto.

## Publicar uma versão

Use um tag correspondente à versão compilada, por exemplo `v3.5.21`, e anexe o ZIP do programa à Release. O pacote contém apenas `MacroTouch.exe`, `MacroTouch.exe.config`, `LEIA-ME.txt` e `MacroTouch.sha256.txt` na raiz do ZIP. O arquivo **Source code.zip** gerado pelo GitHub contém fontes e não substitui esse pacote.

Não publique a pasta em que você usa o aplicativo: ela contém macros, fluxos, gravações e configurações. Os arquivos pessoais permanecem locais. Mantenha também um backup independente; Git não guarda os dados ignorados.

Não foram concedidas permissões a colaboradores nesta preparação. Um convite futuro a um repositório pessoal privado concede escrita além de leitura; avalie isso antes de convidar alguém. Aplicativos OAuth ou GitHub Apps previamente autorizados na conta têm permissões próprias, separadas dos colaboradores.

## Limites

O build não possui assinatura Authenticode de uma autoridade pública. Hashes verificam integridade, não autoria nem ausência de comportamento indevido. Windows 11 físico e uma execução longa do fluxo real continuam exigindo validação no ambiente correspondente.

Não foi aplicada uma licença open source ao código do projeto. As dependências de terceiros conservam suas próprias licenças; mantenha seus avisos quando algum componente experimental for distribuído no futuro.
