# MacroTouch 3.3.5 — conferência da 3.3.4 e fechamento (Claude, 27/09/2026)

Base: a 3.3.4 do Codex (`CORRECOES-3.3.4.md`). A 3.3.5 muda uma decisão da 3.3.4: **um fluxo que chega sem
algum macro não é mais recusado inteiro**. Ele entra com aquela parte vazia, o app diz o que faltou e por quê, e
"Resolver agora" abre a lista para escolher um macro daqui. A trava da F2 continua: a parte que faltou nunca aponta
sozinha para um macro daqui com o mesmo nome. Pedido do Adriner: "não faz sentido parar tudo só porque um ou outro
está faltando... o problema é não avisar".

## Conferência da 3.3.4 (antes das mudanças)

- Suíte 261/261 nesta máquina; IL do exe 3.3.4 = fontes (0 diferenças em 7.596 linhas).
- Entrega conferida: atalho, 107 arquivos de dados idênticos aos da 3.3.3, zips idênticos.
- Mutações do Codex reexecutadas em cópias: todas caíram com os mesmos números.
- Mais 8 mutações minhas. F1b, F4a e F8b são equivalentes: o código tem duas camadas de proteção.
- Lacunas achadas:
  - F1d (passo interrompido pulado, em vez de refeito) não caía;
  - F2b (pacote com macro vazio ou autoclique) não caía.
- Resultados: `tests/evidence/3.3.5/conferencia-334-mutacoes.txt`.
- Custo real da F3 com as reações do Adriner (1366×705; recortes de 333×258, 308×235 e 185×85):
  - uma olhada do fluxo passou de 188 para 529 ms;
  - "Testar as reações na gravação" passou de 2,0 para 4,9 s;
  - as decisões foram idênticas.
  - O Adriner aceitou: a reação percebida em até ~1,6 s é suficiente. Bancada em `bench-f3.cs.txt`.

## Tabela de fechamento

| # | Achado | Status | Classe | Busca (comando · acertos · ação) | Teste na fronteira | Mutação (o que reverteu → quantos caíram) |
|---|---|---|---|---|---|---|
| N1 | Exportar gerava pacote que a importação da 3.3.4 recusava | corrigido | um fluxo que chega sem algum macro pode ser recusado inteiro ou ligar a parte que faltou a um macro daqui de mesmo nome, quando o arquivo ou a outra versão não traz esse macro utilizável | `ImportBundle\(\|CopyFlows\(\|Rebase\(\|RetargetAll\(\|ParseImported\(\|LoadImported\(\|AvailableFlowMacros\|\.MacroNames\(\)` em src · 19 acertos, 6 arquivos (FlowLibrary 4, Flow 1, FlowsPage 2, Importer 9, Macro 2, OtherPages 1) · pacote (`FlowLibrary`) e migração (`Importer.CopyFlows`) esvaziam e avisam; exportação avisa; vagas seguem só o trazido; `RetargetAll` já pulava vazio; importação de macro solto (`OtherPages:372`) não tem referências = fora da classe | 5 grupos de pacote/migração + página ("Resolver agora") + exportar→importar | N1a principal não esvaziado → 3; N1b reação → 3; N1c aceita vazio/autoclique → 1; N1d volta a recusar → 4; N1e "Resolver agora" mudo → 1; N1f/N1g migração não esvazia → 2 e 1; N1h resumo não avisa → 1; N1i texto antigo → 1 |
| T1 | "Refaz a busca, não pula o passo" sem prova na suíte | corrigido | teste com macro de um passo não distingue refazer de pular o passo interrompido | leitura dos 2 testes F1 da 3.3.4 (1 passo cada) | grupo novo com 2 passos: `C700,C23,C50` | passo pulado → 1 |
| T2 | "Pacote não aceita macro vazio/autoclique" sem prova | corrigido | o teste usava `"{}"`, que cai em outra trava | leitura do teste da 3.3.4 | grupo com os 6 motivos (ilegível ×2, vazio, autoclique, ação inválida, repetido) | aceita vazio e autoclique (N1c) → 1 |
| N2 | `app.manifest` ficou em 3.3.3.0 | corrigido | a versão declarada em dois lugares pode divergir quando só um é atualizado | `version=` no manifesto + `AssemblyVersion`/`AssemblyFileVersion` em `Program.cs` · 3 acertos · os três em 3.3.5.0, e o `build.ps1` passa a recusar diferença | `build.ps1 -Check` numa cópia intacta passa | manifesto de volta em 3.3.3.0 → o build para ("Versoes diferentes") |
| N3 | LEIA-ME dizia "ainda precisam de implementação" | corrigido | planejamento interno em texto para o usuário | busca pela frase no LEIA-ME · 0 acertos agora | não se aplica (texto) | não se aplica (texto) |

## Portões

- Suíte inteira: 264/265 grupos.
  - A falha foi "o que abre e fecha desliza e para no lugar", teste de animação com o PC em uso.
  - Ela não tem relação com o que mudou, e passou 3/3 sozinha.
  - Resultado final em `tests/evidence/3.3.5/suite-final.txt`.
- Grupos afetados: 54/54. Mutações da 3.3.5: 11/11 caíram, e a cópia sem mutação ficou verde 8/8
  (`mutacoes-335.txt`).
- Exe `0DF904F4…` 3.3.5.0: IL = fontes, 0 diferenças em 7.609 linhas, com controle só em `FlowLoop`.
  Zip `C819930A…` com 4 entradas iguais ao projeto.
- Entrega: pasta `MacroTouch - versões\MacroTouch 3.3.5` com os 107 arquivos de dados da 3.3.4 conferidos por hash
  (origem intacta). Atalho "MacroTouch 3.3 (nova)" → 3.3.5; o anterior foi guardado em
  `C:\tmp\MacroTouch-3.3.5-entrega`.

## Não verificado

- Uso real no jogo (nenhuma entrada real foi enviada).
- Windows 11.
- O texto da pergunta visto numa tela a 125% e 150%: a caixa é a mesma das outras perguntas, já testada nessas
  escalas, mas não com esta mensagem longa.
