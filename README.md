# MacroTouch

Aplicativo portátil de macros, autoclique e fluxos visuais para Windows. Versão em validação local: **3.5.22**. O manual de uso está em [LEIA-ME.txt](LEIA-ME.txt).

No modo PC, o aplicativo usa o mouse e o teclado reais. No BlueStacks, envia comandos ao Android por ADB.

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

Planos, estudos e relatórios de versões anteriores podem ser recuperados pelo histórico do Git. Os testes com números de versões no nome continuam protegendo comportamentos atuais.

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

Os grupos que fotografam a tela ou verificam foco global precisam do desktop ativo e do PC livre. Falhas desses grupos no desktop oculto não contam como aprovação. Não execute macros pessoais durante os ensaios.

A prova de foco e sobreposição da pílula é opcional:

```powershell
$env:MT_JANELA_3517_REAL = '1'
.\test.ps1 '3.5.17 Janela real'
Remove-Item Env:MT_JANELA_3517_REAL
```

Se o Windows recusar foreground, o opt-in adicional `MT_JANELA_3517_CLIQUE=1` mostra uma janela de teste e espera até 45 segundos por um clique manual. Remova as duas variáveis ao terminar.

O enquadramento assistido guarda fotos e pontos por macro/etapa, mostra um guia passivo e permite comparar manualmente duas fotos. Não gira a câmera nem modifica cliques; a comparação é diagnóstica. Não requer novo componente de visão. Os limites, resultados e próximos critérios estão em [docs/enquadramento.md](docs/enquadramento.md).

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

Este repositório é privado e não recebeu uma licença open source. Dependências de terceiros conservam suas próprias licenças.
