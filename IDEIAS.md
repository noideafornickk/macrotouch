# Ideias para melhorias do MacroTouch

Atualizado em 09/11/2026, com a preparação manual e escolha de fotos da 3.5.26 em validação local.

Lista aberta para consultar, discutir e ampliar ao longo do tempo. O corte assistivo de I08–I10 foi implementado; os demais itens continuam propostas. A automação da câmera está condicionada às provas de viabilidade. A direção é tornar os macros mais adaptáveis e confiáveis sem complicar a interface.

## Prioridade atual: enquadramento

O [estudo de enquadramento](docs/enquadramento.md) registra implementação, validação e fases seguintes. Já há foto de referência, guia passivo, marcadores nomeados e comparação manual entre duas fotos. O ajuste antigo continua fora da interface estável e nenhum movimento foi reativado.

### I08 Referência visual e pequenos ajustes da câmera

Implementado: guardar/substituir/remover a foto, captura inicial opcional e visualizador Imagem / Passos / Ambos no PC. **Mostrar guia antes de rodar** é uma escolha por macro, com ajuste manual e confirmação de início. Foto e passos ocupam a área gravada; editar reutiliza o editor existente, e trocar a foto é opcional. Na 3.5.26, o olho junto à tecla na pílula abre esse guia, e **Escolher na gravação** permite selecionar uma foto da gravação original quando **Janela > Guardar imagens ao gravar** estiver habilitado. A foto aceita fica no macro mesmo após a limpeza da sequência local. Macros antigos não ganham imagens retroativamente. Pendente: ajuste automático; o quadro mais repetido pode não corresponder ao início e não é escolhido automaticamente.

Guardar a vista desejada e mostrá-la como guia transparente no jogo. Primeiro isso ajuda a reencontrar o ângulo manualmente; depois testar correção automática de pequenos desvios, com personagem e zoom no contexto esperado. Medir o erro perto dos alvos antes de autorizar cliques, preservando confirmação humana na primeira versão ativa.

Não prometer recuperação de qualquer câmera, giro de 360°, zoom automático ou estabilização contínua. A beta antiga era específica de um cenário e tamanho de janela.

### I09 Pontos nomeados e possível adaptação ao chão

Implementado: nomes e coordenadas dos marcadores da foto, comparação diagnóstica manual com reservas e erros por alvo. Pendente: vínculos com passos e cliques adaptativos; os marcadores atuais não alteram o macro.

Nomear pontos como “Unidade 1” e editar de uma vez os passos vinculados. Primeiro garantir salvar/cancelar/desfazer do documento completo. Depois testar, somente desenhando marcadores, se é possível projetar esses pontos no chão da imagem atual.

Ponto do chão, botão de interface e coordenada fixa são modos diferentes. Adaptação depende de geometria e margem local verificadas; na falha, não clicar silenciosamente no ponto fixo antigo. É uma alternativa a avaliar, não um resultado já demonstrado.

### I10 Referências por etapa do fluxo

Implementado: referências independentes no início, nos nós e nas ações das reações, com salvamento/histórico/exportação. Pendente: preparação automática durante execução; hoje o guia é aberto manualmente.

Associar uma referência ao spawn e outra ao trecho depois de andar ou teleportar. A referência pertence à ocorrência do macro/reação naquele fluxo; não alterar outros usos do mesmo macro. Cada contexto exige preparação própria e invalida medições anteriores quando muda.

## Melhorias seguintes

### I01 Clique da reação acompanha a imagem

Oferecer dois modos: ponto fixo, como hoje, ou ponto relativo à imagem encontrada. Exemplo: se um cartão mudar de lugar, o clique acompanha o cartão.

O passo com **Procurar este botão** já possui esse comportamento; a proposta é estendê-lo aos cliques das reações. Preservar o modo atual nos fluxos existentes e definir o tratamento de imagens repetidas ou resultados ambíguos antes de permitir o clique.

Análise do código: o detector atual informa só o melhor candidato. O primeiro corte seguro precisa recusar imagens duplicadas, recapturar após atrasos/pausas e usar formato que leitores antigos rejeitem. Não foi incluído no lote assistivo, pois um simples offset sobre a detecção antiga não atende essas condições.

### I02 Confirmar o resultado da ação

Permitir configurar o que comprova que uma ação funcionou: a carta desapareceu, a próxima tela apareceu ou outro estado visual foi reconhecido. Só então seguir pelo caminho configurado.

Se não houver confirmação, permitir novas tentativas com intervalo, prazo e quantidade limitados, seguidas de parada ou recuperação configurada. Não habilitar repetição indiscriminada de ações perigosas. O rearme comum atual, inclusive após dez segundos, não comprova que o jogo aceitou o clique.

### I03 Gravar a rodinha do mouse

Registrar e reproduzir rolagem para menus, listas e jogos que a utilizam. Definir o suporte no PC e no Emulador e a apresentação no editor. Isso não equivale a corrigir zoom ou câmera automaticamente.

## Expansões posteriores

### I04 Combinar condições

Permitir regras como “a barra do chefe apareceu e nenhum menu está cobrindo o jogo”, com opções simples como **Todas**, **Qualquer uma** e **Não apareceu**.

As variantes de imagem já aceitas por uma reação não substituem condições gerais combinadas. Avaliar condições visuais simultâneas sobre a mesma captura e definir como tratar captura indisponível, para não confundi-la com ausência da imagem.

### I05 Ler textos e números

Começar por reconhecimento local de texto em uma região escolhida, como “Victory”, “Retry” ou “Disconnected”. Depois avaliar condições numéricas, como dinheiro maior ou igual a 550.

Reconhecer uma imagem deslocada não exige OCR; a novidade é interpretar o texto. Leituras inválidas ou ambíguas devem ser tratadas como desconhecidas, não como zero. Números abreviados, idiomas, fontes e animações exigem validação própria.

### I06 Assistente para adaptar um fluxo importado

Guiar a conferência da janela, tamanho, proporção, referências visuais e pontos de clique antes de executar em outro computador. Reutilizar a importação e o ensaio existentes.

Coordenadas relativas e referências visuais podem ajudar, mas não garantem adaptação a qualquer resolução, mudança de layout, posição do personagem ou câmera 3D.

### I07 Melhorar a consulta ao histórico

Avaliar exportar um resumo com caminho percorrido, esperas, detecções e motivo de parada. Aproveitar diagnóstico e registros existentes, com limites de armazenamento e sem fotos por padrão, em vez de criar outro sistema paralelo.

## Recursos existentes que devemos aproveitar

- Prévia guiada, ensaio **Eu jogo** e testes nas fotos da gravação. Eles não simulam completamente o jogo nem comprovam todos os tempos e resultados das ações.
- Diagnóstico, registros e resultado da execução.
- Importação e exportação de macros e pacotes `.mtfluxo` com imagens e macros utilizados.
- Ramificações, variantes de imagem, macros nas reações e desfazer/refazer da edição do fluxo.

O manual atual fica em [LEIA-ME.txt](LEIA-ME.txt). Antes de implementar uma ideia, conferir novamente o comportamento existente para evitar duplicação.

## Fora do próximo lote sugerido

Integração com IA por MCP, scripts genéricos, agendamento, variáveis de uso geral e comunidade são possíveis expansões, não requisitos do MVP. Recuperação ampla de câmera e busca em 360° ficam fora do primeiro escopo de enquadramento. Publicação e monetização ficam para outra conversa.

## Referências para retomar o estudo

- [Macro Recorder — esperas por estado visual](https://www.macrorecorder.com/doc/wait/).
- [Power Automate — condições combinadas](https://learn.microsoft.com/en-us/power-automate/desktop-flows/how-to/logical-operations-conditional-statements).
- [Power Automate — reconhecimento de texto](https://learn.microsoft.com/en-us/power-automate/desktop-flows/actions-reference/ocr).
- [UI Vision — verificações e referências visuais](https://ui.vision/rpa/docs/visual-ui-testing).

## Como manter esta lista

Acrescentar novas ideias neste mesmo arquivo, com um identificador próprio, exemplo de uso e limites relevantes. Quando houver decisão ou implementação, atualizar o item e o manual correspondente; registrar versões antigas pelo histórico do Git, sem multiplicar relatórios.
