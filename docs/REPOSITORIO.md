# Preparação do repositório do MacroTouch

O repositório pessoal privado `noideafornickk/macrotouch` começa com o estado 3.5.16 do projeto local. A pasta de uso e o arquivo histórico original permanecem fora do repositório e não são movidos ou apagados.

## Conteúdo preservado

As 105 fontes de produção e os assets de marca foram copiados sem mudança. O manual, os planos e os registros de entrega foram preservados como histórico. Executáveis da pasta antiga não foram importados como fontes.

## Preparação técnica

O empacotador foi alinhado à versão estável: quatro arquivos na raiz do ZIP, build isolado, verificação das entradas e dos hashes, sem câmera beta e sem arquivos pessoais. Seu destino padrão é a pasta ignorada `artifacts`.

Os testes de câmera dependentes de imagens pessoais e de um helper binário foram separados por opção explícita. Os testes puros continuam na execução padrão. Assim um clone limpo não precisa importar capturas de contas para compilar e testar o aplicativo estável, e testes não executados não são apresentados como aprovados.

Os testes de importação leem uma release compilada temporariamente pelo próprio runner, não o executável da Área de Trabalho nem um binário incluído no Git. A release é lida para verificar a identidade do aplicativo, sem ser executada, e seus arquivos são removidos com a pasta temporária dos testes.

## Dados que continuam locais

- Macros, fluxos, gravações, configurações e caches do usuário.
- Backups de fontes, diretórios de mutações e saídas de compilação.
- Fotos de calibração e dependências binárias do estudo de câmera.
- Evidências detalhadas armazenadas no arquivo de desenvolvimento anterior.

Os registros históricos podem mencionar nomes de teste, caminhos locais e hashes. Eles não incluem os arquivos pessoais aos quais se referem. Seus links para evidências locais não tornam essas evidências parte do repositório.

## Continuidade

Use esta pasta Git como origem das próximas alterações de código. Continue usando o aplicativo em sua pasta de distribuição independente, não dentro do repositório. Ao publicar uma versão, compile e teste, gere o pacote e crie um tag correspondente; mantenha os dados do usuário fora do ZIP e dos commits.

Não habilite publicação pública, site, convite de colaborador, integração externa ou automação de implantação sem uma decisão explícita do proprietário. A privacidade do repositório não substitui a conferência do conteúdo antes de cada envio.
