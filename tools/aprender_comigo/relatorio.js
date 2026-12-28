"use strict";

const porId = id => document.getElementById(id);
const estados = new Map([
  ["observado", "Observado"], ["estimado", "Estimado"],
  ["pendente", "Pendente"], ["bloqueado", "Bloqueado"]
]);
const valor = (n, unidade = "") => Number.isFinite(n) ? n.toLocaleString("pt-BR") + unidade : "—";
const dois = n => String(n).padStart(2, "0");

function tempo(ms, preciso = false) {
  if (!Number.isInteger(ms) || ms < 0) return "—";
  const segundos = Math.floor(ms / 1000);
  const base = dois(Math.floor(segundos / 60)) + ":" + dois(segundos % 60);
  return preciso ? base + "," + String(ms % 1000).padStart(3, "0") : base;
}

function el(tag, classe, ...filhos) {
  const item = document.createElement(tag);
  if (classe) item.className = classe;
  item.append(...filhos);
  return item;
}

function botao(classe, texto, acao) {
  const b = el("button", classe, texto);
  b.type = "button";
  b.addEventListener("click", acao);
  return b;
}

function marcar(grupo, atual) {
  Array.from(grupo.children).forEach((b, i) => b.setAttribute("aria-pressed", String(atual === i)));
}

function selo(estado, vinculo) {
  const classe = estados.has(estado) ? estado : "ausente";
  const nome = estados.get(estado) || "Sem informação";
  return el("span", "selo " + classe, nome + (vinculo === "isolado" ? " · isolado" : ""));
}

function fonte(partida) {
  if (partida.originais === true) return "Horários originais";
  if (partida.originais === false) return "Horários estimados";
  return "Horários indisponíveis";
}

function imagem(src, legenda, centros, numerar = false) {
  const quadro = el("span", "quadro");
  const foto = el("img");
  foto.alt = legenda;
  foto.addEventListener("error", () => {
    const aviso = el("span", "aviso", "Foto ilegível no relatório.");
    const visor = quadro.closest(".comparador, .visor");
    if (visor) {
      visor.classList.remove("com-foto");
      visor.replaceChildren(aviso);
    } else {
      quadro.replaceWith(aviso);
    }
  });
  foto.src = "data:image/jpeg;base64," + src;
  quadro.append(foto);
  marcarCentros(quadro, centros, numerar);
  return quadro;
}

function ampliar(src, legenda, centros, numerar = false) {
  porId("legenda").textContent = legenda;
  porId("ampliada").replaceChildren(imagem(src, legenda, centros, numerar));
  porId("zoom").showModal();
}

function marcarCentros(foto, centros, numerar) {
  if (!centros?.length) return;
  const ns = "http://www.w3.org/2000/svg";
  const marcas = document.createElementNS(ns, "svg");
  marcas.setAttribute("viewBox", "0 0 1366 705");
  marcas.setAttribute("aria-hidden", "true");
  for (const [i, [x, y]] of centros.entries()) {
    const aro = document.createElementNS(ns, "circle");
    aro.setAttribute("cx", x);
    aro.setAttribute("cy", y);
    aro.setAttribute("r", numerar ? 7 : 23);
    marcas.append(aro);
    if (numerar) {
      const numero = document.createElementNS(ns, "text");
      numero.setAttribute("x", x);
      numero.setAttribute("y", y - 11);
      numero.textContent = i + 1;
      marcas.append(numero);
    }
  }
  foto.append(marcas);
}

function galeria(etapa, fotos, titulo) {
  const provas = etapa.evidencias;
  if (!provas.length) return el("p", "vazio", "Não há registros visuais associados a esta etapa.");
  const visor = el("div", "visor");
  const itens = el("div", "fotos");
  const nota = el("div", "leitura");
  nota.setAttribute("aria-live", "polite");
  nota.setAttribute("aria-atomic", "true");

  function abrir(i) {
    marcar(itens, i);
    const p = provas[i];
    const src = fotos?.[p.foto];
    const legenda = [titulo, etapa.titulo, "Foto " + valor(p.foto), tempo(p.t, true)].join(" · ");
    const marcadores = el("div", "medidas",
      el("span", "", "Foto ", el("b", "", valor(p.foto))),
      el("b", "", tempo(p.t, true)),
      el("span", "", "Saldo ", el("b", "", Number.isFinite(p.saldo) ? "$" + valor(p.saldo) : "—")),
      el("span", "", "Onda ", el("b", "", valor(p.onda))));
    if (Number.isInteger(p.nivel)) {
      marcadores.append(el("span", "", "Nível ", el("b", "", valor(p.nivel))));
    }
    if (p.linhas?.length) {
      for (const linha of p.linhas) {
        const rotulo = linha.indice ? "Posição " + linha.indice : "Linha visível";
        const leitura = linha.estrela && linha.nivel ? "Star Fruit · nível " + linha.nivel : "Não identificada";
        marcadores.append(el("span", "", rotulo + " · ", el("b", "", leitura)));
      }
    } else if (Array.isArray(p.niveisVisiveis)) {
      marcadores.append(el("span", "", "Níveis visíveis ", el("b", "", p.niveisVisiveis.join(" e "))));
    }
    nota.replaceChildren(marcadores, el("p", "", p.nota || "Sem observação adicional."));
    if (typeof src === "string" && src) {
      const b = botao("miniatura", imagem(src, legenda, p.centros), () => ampliar(src, legenda, p.centros));
      b.setAttribute("aria-label", "Ampliar " + legenda);
      b.append(el("span", "ampliar", "↗ Ampliar"));
      visor.replaceChildren(b);
    } else {
      visor.replaceChildren(el("p", "vazio", "Só a leitura desta foto foi incluída no relatório."));
    }
  }

  provas.forEach((p, i) => itens.append(botao("",
    "Foto " + valor(p.foto) + (fotos?.[p.foto] ? "" : " · só leitura"), () => abrir(i))));
  const destaque = ["defesa", "formacao-tardia"].includes(etapa.id) ? provas.findIndex(p => p.centros?.length)
    : etapa.id === "espera" && etapa.linhasMaximas?.length === 5 ? provas.length - 1 : 0;
  abrir(Math.max(0, destaque));
  return el("div", "galeria", visor, itens, nota);
}

function percurso(partida, fotos, inicio, lembrar) {
  if (!partida.etapas.length) return el("p", "vazio", "Nenhuma etapa disponível para esta partida.");
  const lista = el("div", "etapas");
  const painel = el("section", "painel");
  let indice = partida.etapas.findIndex(e => e.id === inicio);
  if (indice < 0 && inicio) {
    const categoria = inicio.replace(/-\d+$/, "");
    indice = partida.etapas.findIndex(e => e.id === categoria);
  }
  function selecionar(i) {
    marcar(lista, i);
    const e = partida.etapas[i];
    lembrar(e.id);
    const vinculo = e.vinculo === "pausa" ? "Primeira pausa do rascunho. Esta etapa precisa de confirmação."
      : e.vinculo === "isolado" ? "Leitura isolada. O rascunho parou em “" + partida.metas.primeiraPausa + "”."
      : "Acompanhado pelas imagens desde o início da rodada.";
    painel.replaceChildren(
      el("div", "linha", el("h2", "", e.titulo), selo(e.estado)),
      el("p", "resumo", e.resumo),
      ...(e.linhasMaximas ? [el("div", "medidas", "Posições no nível 5",
        ...[1, 2, 3, 4, 5].map(i => el("span", e.linhasMaximas.includes(i) ? "observado" : "",
          i + (e.linhasMaximas.includes(i) ? " ✓" : " · ?"))))] : []),
      el("p", "vinculo " + e.vinculo, vinculo),
      ...(e.esperaGravada ? [el("p", "resumo", "Pausa após o passo " + valor(e.esperaGravada.passo)
        + " · " + tempo(e.esperaGravada.ms, true) + ". Rever pela condição visual antes de substituir a espera.")] : []),
      galeria(e, fotos, partida.titulo),
      el("div", "criterio", el("b", "", "Critério da etapa"), el("p", "", e.criterio),
        ...(e.revisao ? [el("strong", "", e.revisao)] : [])));
    porId("anuncio").textContent = partida.titulo + " · " + e.titulo + ". " + e.resumo;
  }
  partida.etapas.forEach((e, i) => {
    const nome = el("span", "nome", el("b", "", e.titulo), selo(e.estado, e.vinculo));
    const ultima = e.evidencias[e.evidencias.length - 1];
    if (ultima) nome.append(el("small", "", "Última foto · " + tempo(ultima.t, true)));
    const b = botao("", el("span", "ordem", dois(i + 1)), () => selecionar(i));
    b.append(nome);
    lista.append(b);
  });
  selecionar(Math.max(0, indice));
  return el("div", "percurso", lista, painel);
}

function ritmos(partida) {
  const bloco = el("section", "painel",
    el("h2", "", "Primeira compra em diferentes ritmos"),
    el("p", "resumo", "Cada intervalo pula fotos próximas demais. A análise confere depois se havia algum conflito nas fotos omitidas. Não há previsão da latência do jogo."));
  if (!partida.ritmos.length) bloco.append(el("p", "vazio", "Sem leituras para esta partida."));
  for (const r of partida.ritmos) {
    const rotulo = r.intervalo === 0 ? "Todas as fotos" : valor(r.intervalo, " ms");
    const preco = tempo(r.precoIsolado, true) + (r.descartouPreco ? " · descartado" : "");
    bloco.append(el("div", "ritmo", el("b", "", rotulo), selo(r.estado),
      el("div", "medidas", el("span", "", "Preço isolado ", el("b", "", preco)),
        el("span", "", "Condição completa ", el("b", "", tempo(r.proposta, true)))),
      el("p", "", r.resumo)));
  }
  return bloco;
}

function antecedencia(ms) {
  if (!Number.isFinite(ms)) return "Inconclusivo";
  if (ms === 0) return "Mesmo instante";
  return valor(Math.abs(ms), " ms") + (ms > 0 ? " antes" : " depois");
}

function comparar(sessoes, mostrar) {
  const tabela = el("table");
  tabela.append(el("caption", "", "Estratégias e medições"));
  const linha = el("tr", "", el("th", "", "Partida"));
  for (const s of sessoes) linha.append(el("th", "", s.titulo));
  tabela.append(el("thead", "", linha));
  const corpo = el("tbody");
  function medida(titulo, ler) {
    const tr = el("tr", "", el("th", "", titulo));
    tr.firstChild.scope = "row";
    for (const s of sessoes) tr.append(el("td", "", ler(s)));
    corpo.append(tr);
  }
  medida("Estratégia", s => s.estrategia);
  medida("Cronologia", fonte);
  medida("Primeira pausa do rascunho", s => s.metas.primeiraPausa || "—");
  medida("Fotos com saldo legível", s => valor(s.metas.saldosLidos) + " de " + valor(s.fotos));
  medida("Fotos com onda legível", s => valor(s.metas.ondasLidas) + " de " + valor(s.fotos));
  medida("Condição da primeira compra em relação ao clique", s => antecedencia(s.metas.antecedencia));
  medida("Aparições de Strongest", s => valor(s.metas.prioridades));
  medida("Sequências da tecla T", s => valor(s.metas.grupos));
  medida("Strongest logo após T", s => valor(s.metas.pares));
  medida("Ativações visíveis do Auto Upgrade geral", s => valor(s.metas.ativacoesGerais));
  medida("Pausa de evolução na gravação", s => tempo(s.etapas.find(e => e.id === "espera")?.esperaGravada?.ms, true));
  medida("Sinal de evolução antes da tecla 2", s => tempo(s.metas.antesDaBronze, true));
  medida("Posições distintas lidas no nível 5", s => {
    const indices = s.etapas.find(e => e.id === "espera")?.linhasMaximas;
    return indices?.length ? indices.length + " de 5" : "—";
  });
  medida("Espera final", s => tempo(s.metas.esperaFinal, true));
  medida("Lacunas", s => valor(s.lacunas));
  medida("Fotos ilegíveis", s => valor(s.falhas));
  const titulos = new Map();
  for (const s of sessoes) for (const e of s.etapas) if (!titulos.has(e.id)) titulos.set(e.id, e.titulo);
  for (const [id, nome] of titulos) {
    medida(id === "espera" ? "Evolução prioritária" : nome, s => {
      const etapa = s.etapas.find(e => e.id === id);
      if (!etapa) return "—";
      const celula = id === "espera" ? el("span", "", etapa.titulo, " ", selo(etapa.estado, etapa.vinculo)) : selo(etapa.estado, etapa.vinculo);
      const b = botao("atalho", celula, () => mostrar(s, id));
      b.setAttribute("aria-label", [s.titulo, etapa.titulo, b.textContent, "Ver etapa"].join(" · "));
      return b;
    });
  }
  tabela.append(corpo);
  const caixa = el("div", "comparacao", tabela);
  caixa.tabIndex = 0;
  caixa.setAttribute("role", "region");
  caixa.setAttribute("aria-label", "Comparação por partida");
  return el("section", "", el("p", "resumo",
    "Clique no estado de uma etapa para ver os detalhes. O traço indica ausência de dados. A mesma unidade pode aparecer várias vezes com o alvo Strongest."), caixa);
}

function deslocamento(partida, fotos) {
  const e = partida.experimento;
  const painel = el("section", "painel", el("div", "linha",
    el("h2", "", "Pontos da entrada após a vitória"), selo(e.estado)),
    el("p", "resumo", e.motivo));
  if (!e.evidencias.length) return painel;
  const botoes = el("div", "fotos");
  const visor = el("div", "comparador");
  const detalhe = el("p", "leitura");
  detalhe.setAttribute("aria-live", "polite");
  const movimentos = el("div", "medidas");
  function sentido(v, positivo, negativo) {
    return v === 0 ? "" : valor(Math.abs(v)) + " px " + (v > 0 ? positivo : negativo);
  }
  function trocar(i) {
    const prova = e.evidencias[i], src = fotos?.[prova.foto];
    marcar(botoes, i);
    const texto = "Foto " + prova.foto + " · " + tempo(prova.t, true) + " · " + prova.nota;
    detalhe.textContent = texto;
    visor.classList.toggle("com-foto", Boolean(src));
    if (!src) {
      visor.replaceChildren(el("p", "vazio", "Esta foto não foi incluída no relatório."));
      return;
    }
    const pontos = i <= 1 ? e.pontos.map(p => [p.x + i * p.dx, p.y + i * p.dy]) : [];
    const b = botao("miniatura", imagem(src, texto, pontos, true), () => ampliar(src, texto, pontos, true));
    b.setAttribute("aria-label", "Ampliar " + texto);
    visor.replaceChildren(b);
  }
  const nomes = ["Antes da vitória", "Com Play Again", "Votação", "Nova rodada · início", "Nova rodada · fim da leitura"];
  e.evidencias.forEach((prova, i) => botoes.append(botao("", nomes[i], () => trocar(i))));
  trocar(0);
  painel.append(el("div", "galeria", botoes, visor, detalhe));
  const vertical = v => sentido(v, "abaixo", "acima") || "sem mudança vertical";
  if (Number.isFinite(e.vertical)) {
    movimentos.append(el("span", "", "Pista na vitória · ", el("b", "", vertical(e.vertical))));
  }
  for (const [i, p] of e.pontos.entries()) {
    const mudanca = [sentido(p.dx, "à direita", "à esquerda"), sentido(p.dy, "abaixo", "acima")];
    movimentos.append(el("span", "", "Ponto " + (i + 1) + " · passo " + valor(p.passo) + " · ",
      el("b", "", mudanca.filter(Boolean).join(" e ") || "Sem deslocamento medido")));
  }
  const rodape = el("div", "criterio", movimentos);
  if (e.referencias.length || e.pista.length) {
    rodape.append(el("p", "", valor(e.referencias.length) + " de 3 referências do cenário e " +
      valor(e.pista.length) + " de 7 trechos da pista medidos."));
  }
  rodape.append(el("p", "", "Cada medida usa a foto anterior à vitória como base. "
    + (e.pontos.length ? "Os pontos numerados mostram plantios na margem esquerda e suas projeções durante a vitória. " : "")
    + "Ainda é preciso conferir o terreno, o preço e o limite de unidades antes de plantar."));
  if (e.reinicio?.verticais) {
    rodape.append(el("p", "", "Pista após a votação · primeira e última medidas · ", el("b", "", e.reinicio.verticais.map(vertical).join(" e "))));
  }
  painel.append(rodape, el("p", "resumo", e.reinicio?.motivo ||
    "Sem sequência suficiente após a vitória. Grave até a próxima votação e deixe o terreno livre por 5 s após ela fechar."));
  return painel;
}

function montar(sessoes, galerias) {
  const vistas = porId("vistas"), rodadas = porId("rodadas"), conteudo = porId("conteudo");
  let rodada = sessoes.length - 1, vista = 0, etapa;
  function atualizar() {
    marcar(vistas, vista);
    marcar(rodadas, rodada);
    conteudo.replaceChildren();
    if (vista === 1) {
      conteudo.append(comparar(sessoes, (s, id) => {
        rodada = sessoes.indexOf(s);
        vista = 0;
        etapa = id;
        atualizar();
        conteudo.querySelector('button[aria-pressed="true"]').focus();
      }));
      porId("anuncio").textContent = "Comparação entre as partidas.";
      return;
    }
    const s = sessoes[rodada];
    const avisos = [...s.alertas];
    if (s.lacunas || s.falhas) {
      const lacunas = valor(s.lacunas, s.lacunas === 1 ? " lacuna" : " lacunas");
      const falhas = valor(s.falhas, s.falhas === 1 ? " foto ilegível" : " fotos ilegíveis");
      avisos.unshift(lacunas + " e " + falhas + ". A cobertura desta partida é parcial.");
    }
    if (avisos.length) {
      const caixa = el("details", "aviso", el("summary", "", "Pontos de atenção · " + avisos.length),
        el("ul", "", ...avisos.map(texto => el("li", "", texto))));
      caixa.open = Boolean(s.lacunas || s.falhas);
      conteudo.append(caixa);
    }
    if (vista === 0) {
      conteudo.append(percurso(s, galerias[rodada], etapa, id => { etapa = id; }));
      // Ao trocar de rodada, revele a mesma etapa sem deslocar a página.
      const ativo = conteudo.querySelector('.etapas [aria-pressed="true"]');
      if (ativo) {
        const lista = ativo.parentElement;
        const alvo = ativo.getBoundingClientRect(), caixa = lista.getBoundingClientRect();
        if (alvo.bottom > caixa.bottom) lista.scrollTop = alvo.bottom - caixa.bottom + 8;
        if (alvo.right > caixa.right) lista.scrollLeft = alvo.right - caixa.right + 8;
      }
    } else if (vista === 2) {
      conteudo.append(ritmos(s));
      porId("anuncio").textContent = s.titulo + " · Ritmo de leitura da primeira compra.";
    } else {
      conteudo.append(deslocamento(s, galerias[rodada]));
      porId("anuncio").textContent = s.titulo + " · " + s.experimento.motivo;
    }
  }
  ["Etapas", "Comparar rodadas", "Ritmo de leitura", "Deslocamento"].forEach((nome, i) => {
    vistas.append(botao("", nome, () => { vista = i; atualizar(); }));
  });
  sessoes.forEach((s, i) => {
    const b = botao("", el("span", "linha", el("b", "", s.titulo), el("small", "", s.papel)), () => {
      rodada = i;
      if (vista === 1) vista = 0;
      atualizar();
    });
    b.append(el("strong", "", s.estrategia),
      el("small", "", [tempo(s.duracao), valor(s.fotos, " fotos"), valor(s.acoes, " ações"), fonte(s)].join(" · ")));
    rodadas.append(b);
  });
  porId("fechar").addEventListener("click", () => porId("zoom").close());
  porId("zoom").addEventListener("close", () => porId("ampliada").replaceChildren());
  atualizar();
}

try {
  const dados = JSON.parse(porId("dados").textContent);
  const fotos = JSON.parse(porId("fotos").textContent);
  if (dados.formato !== "aprendizado.percursos" || dados.versao !== 1 || dados.executavel !== false || !Array.isArray(dados.sessoes) ||
      !dados.sessoes.length || !Array.isArray(fotos)) throw new Error("Formato desconhecido");
  for (const s of dados.sessoes) {
    if (!Array.isArray(s.etapas) || !s.etapas.every(e => Array.isArray(e.evidencias) && e.evidencias.every(Boolean)) ||
        !Array.isArray(s.alertas) || !Array.isArray(s.ritmos) || !s.ritmos.every(Boolean) || !s.metas ||
        !s.experimento || !["evidencias", "pontos", "pista", "referencias"].every(k => Array.isArray(s.experimento[k]))) {
      throw new Error("Partida incompleta");
    }
  }
  montar(dados.sessoes, fotos);
} catch {
  porId("rodadas").replaceChildren();
  porId("vistas").replaceChildren();
  porId("conteudo").replaceChildren(el("p", "aviso", "Não foi possível abrir a simulação. Gere novamente o relatório com a mesma versão do analisador."));
}
