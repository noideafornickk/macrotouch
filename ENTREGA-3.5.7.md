# MacroTouch 3.5.7 — entrega e limites

## O que mudou

- Fluxos da **Tela do PC** podem ter um Vigia por etapa, optativo. Uma reação visual local com `Se travar > 0` define o prazo sem uma **nova reação visual**; o relógio desconta pausa, perda de foco e pergunta do ensaio. A reação só observa e passa para uma espera de recuperação.
- A espera de recuperação é ensinada pelo usuário: cada carta precisa de imagem; cada ação aceita no máximo um clique, sem macro, sem espera cega e sem variação aleatória do ponto. O motor exige duas observações, recaptura imediatamente antes de clicar e confere que a imagem permanece no local ensinado. Uma carta diferente, sem clique, confirma o retorno ao lobby/início e volta ao principal.
- Tela desconhecida no fim do prazo, falha de captura, prazo ou limite de recuperações excedido, duas tentativas sem avanço, ou foco perdido durante um clique de resultado incerto param o fluxo. Uma carta antiga ainda visível não libera automaticamente o próximo passo só porque passaram dez segundos. A tecla genérica de recuperação do Vigia antigo não disputa esse fluxo.
- A página de Fluxos ganhou `Limites`; um fluxo sem principal permite escolher PC/Emulador antes da gravação. A faixa da gravação encolheu. `Eu jogo` mostra o teclado realmente apertado, sem fingir que o principal está rodando. Os textos `Nada` e `Passa para uma espera` distinguem permanecer e sair da etapa; esperas vazias avisam que ficam paradas.
- O teclado na tela agora permite lugar livre, transparência e ajuste pré-gravação no jogo. Durante gravação/rodada é passivo; se o Windows não conseguir excluí-lo das fotos, fica oculto na gravação.

## Como preparar um fluxo de recuperação

1. No fluxo do PC, crie **em cada etapa que quiser proteger** uma reação local com imagem da tela travada; em Avançado, ponha `Se travar` no prazo escolhido. Use `Não clicar` e `Passa para uma espera`.
2. Na nova espera, ensine as telas que podem aparecer. Para um popup: uma imagem perto do local original, um clique marcado no X. Para variantes/posições diferentes, crie cartas separadas. Não use a busca `Em toda a tela` na recuperação.
3. Ensine outra carta com imagem distinta do lobby/início, `Não clicar` e `Volta para o principal`. Ajuste o tempo da recuperação e, em `Limites`, quantas recuperações a rodada admite.
4. Ensaie as cartas e o retorno no jogo antes de deixar a rodada sem supervisão. Uma configuração incompleta pode ser salva, mas o botão Rodar a recusa.

## O que isto **não** garante

Não há permissão visual **antes de cada clique normal** do macro. Um lobby inesperado ainda pode receber cliques durante o prazo de uma etapa. A recuperação não inventa ações e também não garante reconhecer toda variação visual do jogo. Exceções por caixa para uma reação global continuam pendentes; use reações locais quando a mesma imagem precisar de ação diferente em cada etapa. O plano de clique longo do mouse ficou fora desta entrega.

## Validação e instalação

- `test.ps1`: **465/465 grupos** passaram no Windows 10, incluindo os 28 da 3.5.7 e layout simulado a 100%, 125% e 150%.
- Testes negativos exercitam jitter de 30 px, foco perdido após envio parcial, imagem mudando durante a pergunta, captura pré-clique lenta, imagem deslocada e leitor antigo. O `Flow.FromJson` do executável real da **3.5.6** recusou o marcador de arquivo `MainReactions4` da 3.5.7.
- `package.ps1` compilou e conferiu o zip `MacroTouch-3.5.7.zip` (SHA-256: `DD804959DBA306A20A3E19801E0E24409C598AA9CF444BFC2B151FA6E4161EA7`).
- A pasta `Área de Trabalho\MacroTouch - versões\MacroTouch 3.5.7` recebeu cópia com SHA-256 conferido dos **570 arquivos pessoais** da 3.5.6. A 3.5.6 e seus arquivos não foram alterados. O atalho `MacroTouch 3.5 (nova)` aponta para a 3.5.7; `MacroTouch 3.5.6 (anterior)` é a volta segura.
- Ainda **não houve ensaio no fluxo real do Roblox nem teste em um Windows 11 real**. A suíte automatizada não substitui esses dois testes. Não afirmar proteção completa nem liberar uso noturno sem esse ensaio.
