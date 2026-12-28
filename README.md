# MacroTouch

Aplicativo portátil de macros, autoclique e fluxos visuais para Windows. Versão em desenvolvimento: **3.6.0**, com a interface refeita; falta rodar os testes. O manual de uso está em [LEIA-ME.txt](LEIA-ME.txt).

**O que mudou na 3.6.0.** O **Controle** mostra um macro de cada vez, com os passos por cima da foto do jogo e, ao lado, o que muda a execução. Em **Fluxos**, o mapa cresce para baixo, o painel mostra o item escolhido e **Ajustes** reúne o que vale para o fluxo inteiro; a **Prévia** percorre o caminho no próprio mapa. Uma reação nasce de uma foto, em três passos. A **Biblioteca** junta macros, autocliques e fluxos, com a Lixeira na mesma página. O formato dos macros e dos fluxos e as regras de execução e gravação continuam os mesmos. Os nomes que aparecem nas notas das versões anteriores, abaixo, são os daquela época; os atuais estão no manual.

Com o mapa em foco, **Ctrl+L** vai a uma etapa e **Ctrl+P** abre a prévia da seleção, sem comandos no jogo. Há um exemplo de partida em “Montar e rodar um fluxo” no manual. Antes de compartilhar um fluxo, confira as fotos das reações e as fotos do jogo: elas vão no pacote. Os dados dos testes no jogo ficam locais.

No modo PC, o aplicativo usa o mouse e o teclado reais. No BlueStacks, envia comandos ao Android por ADB.

Na 3.5.24, o lápis junto ao nome no Controle renomeia o macro da respectiva vaga, usando a mesma operação da Biblioteca para manter referências dos fluxos e preferências. Variação de posição e tempo começam em zero nas configurações novas; valores que a pessoa escolher continuam sendo preservados.

Na 3.5.25, **Como rodar > Preparação** oferece **Mostrar guia antes de rodar** por macro. O guia abre diretamente sobre o jogo e espera **Iniciar macro**, mantendo Imagem / Passos / Ambos. Foto inteira e marcadores usam o tamanho cliente gravado desde a primeira exibição. **Editar passos** reutiliza a edição visual existente; **Guardar/Trocar foto** abre um gestor simples e opcional. Fechar ou cancelar o guia não abre esse gestor. A captura inicial opcional em Janela permanece uma preferência separada; Fluxos não herdam confirmações interativas em suas etapas.

Na 3.5.26, o olho ao lado da tecla na pílula abre a preparação de um macro PC parado. **Janela > Guardar imagens ao gravar** estende a preferência anterior de captura: guarda a foto inicial e uma sequência durante a gravação original, reaproveitando o escritor e os limites de `RoundRecorder`. **Escolher na gravação** usa um seletor dedicado com miniaturas, horário e confirmação; **Capturar foto atual** continua secundário. A foto aceita é incorporada ao macro, independente do cache local. A janela completa segue a opção existente **Ficar por cima das outras janelas**; desativá-la mantém somente a pílula sobreposta.

## Estrutura

| Caminho | Conteúdo |
| --- | --- |
| `src/` | Aplicativo e componentes compartilhados de interface. |
| `tests/` | Testes de regressão, integração e compatibilidade de arquivos. |
| `tests/manual/` | Executor em desktop isolado e verificação do empacotamento. |
| `tools/` | Ferramentas de manutenção da marca. |
| `LEIA-ME.txt` | Manual distribuído junto do programa. |
| [IDEIAS.md](IDEIAS.md) | Lista aberta de melhorias futuras para avaliar. |
| [docs/enquadramento.md](docs/enquadramento.md) | Enquadramento assistido implementado, ensaios e critérios para futura automação da câmera. |
| `build.ps1`, `test.ps1`, `package.ps1` | Compilação, testes e geração do ZIP. |
| `app.manifest`, `MacroTouch.exe.config` | Identidade, permissões e escala do aplicativo. |
| `macrotouch-logo.png`, `macrotouch.ico` | Marca incorporada ao executável. |
| `artifacts/` | Saídas locais geradas; ignoradas pelo Git. |

Os testes com números de versões no nome continuam protegendo comportamentos atuais.

## Desenvolver

Requisitos: Windows, Windows PowerShell 5.1 e .NET Framework 4.8, incluindo o compilador `csc.exe` do sistema. Não é necessário instalar um SDK .NET moderno.

Execute na raiz do repositório:

```powershell
# Compila o aplicativo sem substituir um executável existente.
.\build.ps1 -Check

# Gera o executável de desenvolvimento na raiz.
.\build.ps1

# Executa os testes ou filtra grupos pelo nome.
.\test.ps1
.\test.ps1 "layout"

# Roda testes em desktop privado, sem trocar a tela do usuário.
.\tests\manual\Run-IsolatedTests.ps1 -Only 'layout' -TimeoutSec 3600

# Confere o empacotamento em uma cópia temporária.
.\tests\manual\PackageRepositoryChecks.ps1

# Gera artifacts\MacroTouch-<versão>.zip.
.\package.ps1
```

Use esta pasta como origem do desenvolvimento e mantenha a instalação de uso em uma pasta separada. O pacote não contém a biblioteca pessoal.

A ferramenta [tools/make-brand-assets.ps1](tools/make-brand-assets.ps1) recria o ICO a partir do PNG da raiz. Para gerar uma cópia sem substituir o ícone atual, informe `-OutputIco` com um caminho temporário.

## Validar

Comece pelos testes do domínio afetado e suas integrações. Execute uma validação por vez nesta cópia: os testes usam `tests/.bin` e removem sua própria pasta temporária ao terminar.

O executor isolado registra resultados em `artifacts/test-isolated-*`, preserva falhas e encerra seus próprios processos em caso de timeout. Os testes de importação usam uma release temporária real, compilada pelo próprio runner; não abrem o aplicativo instalado.

Validação da 3.6.0: até aqui, só leitura, compilação e fotos das telas num desktop separado, com dados fictícios. A suíte ainda não rodou; os testes do arranjo anterior foram adaptados e os novos têm “36” no nome.

Validação incremental da 3.5.26 em 09/11/2026: **54/54 grupos do domínio e consumidores passaram**, com três provas opcionais de desktop ignoradas (`artifacts/test-isolated-20261109-175639-7f6dbd07`). Após corrigir a distribuição vertical do seletor em telas baixas a 200%, a seleção final terminou **34/34, sem ignorados** (`artifacts/test-isolated-20261109-181157-c6b2ef4d`); os quatro cenários de empacotamento passaram. Nesta rodada foram solicitados somente testes leves; a suíte abrangente e novas provas de captura na tela real ficam para depois do teste manual do usuário. Evidências e limites em [docs/enquadramento.md](docs/enquadramento.md).

Validação anterior da 3.5.25 em 09/11/2026: suíte abrangente com 835 aprovados, três provas de fotografia reprovadas no desktop oculto e dez opcionais ignorados. As três provas foram reexecutadas no desktop ativo e passaram, dentro de uma seleção de 27/27. Após os dois ajustes finais de borda da interface, 115/115 grupos relacionados passaram; a última seleção, incluindo arquivo vazio com foto, terminou 22/22, com três provas de desktop ignoradas nessa execução isolada. Não se repetiu a suíte inteira para esses ajustes locais. Evidências e limites em [docs/enquadramento.md](docs/enquadramento.md).

Pacote atual local, sem commit: `artifacts/MacroTouch-3.5.26.zip`, SHA-256 `74454B91969F56037692C356549FE43A0B98C04141028B5DDEADA79F233CDC68`. O Defender não detectou ameaça na verificação desse arquivo (`artifacts/defender-3.5.26-20261109.txt`). O atalho da Área de Trabalho foi atualizado em lugar, substituindo só os quatro arquivos distribuídos; os 84 arquivos pessoais mantiveram seus hashes durante essa atualização. Registro e backup: `artifacts/desktop-update-20261109-8c9791aa`.

Os grupos que fotografam a tela ou verificam foco global precisam do desktop ativo e do PC livre. Falhas desses grupos no desktop oculto não contam como aprovação. Não execute macros pessoais durante os ensaios.

Validação local da 3.5.24 em 09/11/2026: 13/13 grupos novos e 88/88 do domínio e consumidores (Controle, renomeação, Biblioteca e configurações), com 1 prova antiga opcional de foreground ignorada. Registros: `artifacts/test-isolated-20261109-122359-4c9bc833` e `artifacts/test-isolated-20261109-122439-b8d8f0df`. A compilação inicial dos testes apontou duas chamadas de API incorretas nos testes novos, corrigidas antes dessas execuções; não foi contabilizada como teste executado. A suíte abrangente da 3.5.23 permanece registrada em [docs/enquadramento.md](docs/enquadramento.md); não foi reiniciada para este lote de interface e padrões.

Mutações direcionadas: reativar 20% no construtor derrubou 1 asserção de configuração nova (`artifacts/test-isolated-20261109-122701-7fa5e49a`); ligar o lápis da segunda vaga à primeira derrubou 1 asserção de vaga/arquivo (`artifacts/test-isolated-20261109-122706-185331aa`). Após restaurar as duas mudanças, 13/13 passaram (`artifacts/test-isolated-20261109-122803-e66ab39e`). QA dos dois formatos em 100/125/150/200%: `artifacts/controle-3.5.24-qa`, com verificação de conteúdo e inspeção visual. O empacotamento aprovou seus quatro cenários e o ZIP foi verificado pelo Defender sem detecção, com definições 1.463.199.0.

Pacote local para teste, sem commit: `artifacts/MacroTouch-3.5.24.zip`, SHA-256 `FFFEF7CF14A57DDD632F83C5A9448F41ABF509B944B5F9F2E24E3108C0E20BE4`. O atalho existente foi atualizado em lugar, substituindo só os quatro arquivos da distribuição; os outros 81 arquivos foram conferidos por hash e preservados, incluindo a foto inicial ativada e as variações em zero. Registro e backup: `artifacts/desktop-update-20261109-e6e39287`.

A prova de foco e sobreposição da pílula é opcional:

```powershell
$env:MT_JANELA_3517_REAL = '1'
.\test.ps1 '3.5.17 Janela real'
Remove-Item Env:MT_JANELA_3517_REAL
```

Se o Windows recusar foreground, o opt-in adicional `MT_JANELA_3517_CLIQUE=1` mostra uma janela de teste e espera até 45 segundos por um clique manual. Remova as duas variáveis ao terminar.

O enquadramento assistido reúne **Imagem / Passos / Ambos** em **Preparar macro**, com guia passivo, opacidade da foto e navegação pelos passos. **Janela > Guardar imagens ao gravar** fotografa o início antes de aceitar ações e sinaliza quando começar; fica desligada por padrão. A espera entre a última ação e a tecla de encerrar é preservada na pausa final. A comparação manual avançada das ocorrências de Fluxos continua diagnóstica. Os limites e resultados estão em [docs/enquadramento.md](docs/enquadramento.md).

O ajuste automático antigo permanece desativado, com seu contrato preservado. O teste histórico que exige imagens/helper externos registra `SKIP` por padrão; para executá-lo:

```powershell
.\test.ps1 -IncludeCameraFixtures -CameraFixturesRoot 'C:\caminho\das-fixtures'
```

Esse diretório precisa conter `tests/evidence/camera-probe` e `tests/manual/camera-vision-helper/lib/CameraVisionHelper.exe`. O modo opcional falha se o material não existir. Capturas pessoais e dependências binárias continuam fora do Git.

## Distribuir

`package.ps1` compila em uma pasta temporária, valida os hashes e gera um ZIP com quatro arquivos na raiz:

- `MacroTouch.exe`
- `MacroTouch.exe.config`
- `LEIA-ME.txt`
- `MacroTouch.sha256.txt`

O destinatário deve extrair tudo na mesma pasta. Mantenha o `.exe.config` junto do executável: ele configura o suporte a DPI.

O empacotador recusa sobrescrever um ZIP existente. Para uma Release no GitHub, use uma tag correspondente à versão compilada e anexe o ZIP do programa. O `Source code.zip` do GitHub contém fontes, não o aplicativo pronto.

## Dados e limites

Macros, fluxos, gravações, ajustes, caches, executáveis, ZIPs e evidências locais são ignorados pelo Git. Não distribua a pasta de uso inteira. Mantenha backup independente dos arquivos pessoais.

O executável não possui assinatura Authenticode de uma autoridade pública. Os hashes verificam integridade, não autoria. Testes locais e DPI simulado não substituem uma execução em Windows 11 físico ou uma partida longa.

O código está publicado para consulta, mas ainda não tem uma licença open source. Dependências de terceiros conservam suas próprias licenças.
